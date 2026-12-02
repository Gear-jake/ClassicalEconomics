using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EconomyMod.Core.Cabinet;
using EconomyMod.Core.Treasury;
using EconomyMod.Core.Unrest;
using EconomyMod.Models;

namespace EconomyMod.Core.Trust
{
    /// <summary>
    /// 【信任度线 · 内核】国王对宰相（玩家）的信任：0~100 的单一标量 + 五档门槛 + 年度涨跌 + 王命状态机。
    /// 设计稿：docs/royal-trust-design.md（§1 数值 / §2 十二条约 / §3 王命 / §4 门控 / §5 罢相 / §6 存档）。
    ///
    /// 三条设计纪律（照做，否则会和既有系统打架）：
    ///   1. **只读别人的、只写自己的**：收支读 NationEngine.LastIncome/LastExpense、金库读 NationTreasury、
    ///      稳定度读 StabilityEngine、民怨读 CabinetPressure、战争读 World.world.wars；
    ///      绝不替这些系统改数值（要做门控就让调用方来查 TrustGate）。
    ///   2. **总开关关闭 = 完全旧行为**：RoyalTrustEnabled=false 时 RunYear 直接返回、Delta 是空操作、
    ///      所有门控返回无限制（见各属性里 !Enabled 的分支）。这样兼容模式/关功能都不会突然"变严格"。
    ///   3. **年度入口幂等**：同一年重复调用只跑一次（年戳 _lastRunYear），年界由 AnnualDispatcher 驱动。
    ///
    /// 接线状态：本类**不含任何 UI**，也不自己注册存档节/年度阶段（按分工由 Lead 接线）。
    /// 需要接的三处：EconomyModMain 的 Reset 序列 + SaveEnvelope.Register(new TrustEngine.SaveSection())
    /// + AnnualStages.Register(new DelegateStage("RoyalTrust", 190, () => TrustEngine.Enabled, y => TrustEngine.RunYear(y)))。
    /// </summary>
    public static class TrustEngine
    {
        // ===== 数值常量（设计稿 §1）=====

        /// <summary>信任下限。</summary>
        public const int ScoreMin = 0;
        /// <summary>信任上限。</summary>
        public const int ScoreMax = 100;
        /// <summary>初值（标准难度 50；难度不改变初值，只改变涨跌倍率）。</summary>
        public const int InitialScore = 50;
        /// <summary>档位数量（疑相/冷淡/平常/倚重/心腹）。</summary>
        public const int TierCount = 5;
        /// <summary>罢相后的冷却年数（设计稿 §5：复用认领冷却的思路；真正落地由接线方决定）。</summary>
        public const int CoolDownYearsAfterDismissal = 30;
        /// <summary>40~59 档宣战需二次确认时扣的信任（设计稿 §4）。</summary>
        public const int WarTrustCost = 5;
        /// <summary>心腹档"劝谏"一次花掉的信任（设计稿 §1：花 15 让国王采纳一次）。</summary>
        public const int AdviseTrustCost = 15;
        /// <summary>请求延期的额外年数（struct.Delay 会加这么长；改这里就同时改了王命手感）。</summary>
        public const int DirectiveDelayExtraYears = 3;

        // ===== 档位表（下标即 TierIndex，0 低 4 高）=====
        // 档位门槛：用数组而不是 if-链，是为了让 UI 的"下一档还差多少"能直接算（TierFloorOf）。
        private static readonly int[] TierFloorByIndex = { 0, 20, 40, 60, 80 };
        private static readonly string[] TierNameByIndex = { "疑相", "冷淡", "平常", "倚重", "心腹" };
        private static readonly string[] TierKeyByIndex =
        {
            "trust_tier_suspect", "trust_tier_cold", "trust_tier_normal", "trust_tier_rely", "trust_tier_confidant",
        };
        // 税率上限（设计稿 §4：40/30/15%）。心腹与倚重同为 40%，差别体现在劝谏与国策槽。
        private static readonly float[] TaxCapByIndex = { 0.15f, 0.15f, 0.30f, 0.40f, 0.40f };

        // ===== 难度倍率（设计稿 §1 表：宽松 / 标准 / 严厉）=====
        private static readonly float[] UpMultiplierByDifficulty = { 1.5f, 1.0f, 0.7f };
        private static readonly float[] DownMultiplierByDifficulty = { 0.6f, 1.0f, 1.4f };
        // 罢相阈值（设计稿：<=10 / <=19 / <=25）
        private static readonly int[] DismissThresholdByDifficulty = { 10, 19, 25 };
        // 王命期限修正（宽松 +5 年 / 标准 0 / 严厉 -3 年）
        private static readonly int[] TermBonusByDifficulty = { 5, 0, -3 };

        // ===== 王命节奏（调参点，全部集中在这里，免得散落到方法体里）=====
        private const int DirectiveBaseTermYears = 5;    // 标准难度的王命期限
        private const int DirectiveMinTermYears = 3;     // 期限下限：严厉难度也不能短到无法完成
        private const int DirectiveGapMin = 8;           // 两条王命之间最少隔几年（设计稿：8~12 年）
        private const int DirectiveGapMax = 12;
        private const int DirectiveGapBonusLoose = 2;    // 宽松：间隔更长（王命更稀）
        private const int DirectiveGapBonusHarsh = -2;   // 严厉：间隔更短
        private const int DirectiveGapFloor = 5;         // 严厉也不许年年下旨
        private const int SeenWarsCapacity = 4096;       // 已结算战争 id 上限（长局防涨）

        // ===== 权威状态（存档节 SaveSection 序列化的就是这些）=====
        private static int _score = InitialScore;
        private static RoyalDirective _directive = default(RoyalDirective);
        private static int _nextDirectiveYear;
        private static int _consecutiveSurplus;
        private static int _lastStability = -1;          // -1 = 还没有上年读数（首年不比同比）
        private static int _lastRunYear;
        private static bool _dismissalPending;
        private static RoyalDirectiveReward _pendingReward = RoyalDirectiveReward.None;

        // ===== 年度观察窗口（纯内存，不落盘：丢档最多重算一次"丢城/战争"，不影响数值正确性）=====
        private static readonly HashSet<long> _cityIdsNow = new HashSet<long>();
        private static readonly HashSet<long> _cityIdsPrev = new HashSet<long>();
        private static readonly HashSet<long> _seenWars = new HashSet<long>();
        private static bool _hasCitySnapshot;

        // ===== 探针缓存（UI 每帧读 Check 时避免反复全图扫描）=====
        private static int _pactStampYear = int.MinValue;
        private static int _pactCached;

        // ===== 门面 =====

        /// <summary>总开关：UnrestConfig.RoyalTrustEnabled。关掉时本类等于不存在（设计稿 §1 末段）。</summary>
        public static bool Enabled
        {
            get
            {
                try
                {
                    var cfg = UnrestConfig.Instance;
                    return cfg != null && cfg.RoyalTrustEnabled;
                }
                catch (Exception) { return false; }
            }
        }

        /// <summary>难度档（0 宽松 / 1 标准 / 2 严厉）；越界一律按标准处理。</summary>
        public static int Difficulty
        {
            get
            {
                try
                {
                    var cfg = UnrestConfig.Instance;
                    if (cfg == null) return 1;
                    int d = cfg.RoyalTrustDifficulty;
                    if (d < 0) return 0;
                    if (d > 2) return 2;
                    return d;
                }
                catch (Exception) { return 1; }
            }
        }

        /// <summary>当前信任值（0~100）。总开关关闭时仍返回存档里的值，便于 UI 灰显而不是跳成 0。</summary>
        public static int Score { get { return _score; } }

        /// <summary>档位下标：0 疑相 / 1 冷淡 / 2 平常 / 3 倚重 / 4 心腹。</summary>
        public static int TierIndex
        {
            get
            {
                int tier = 0;
                for (int i = TierCount - 1; i >= 0; i--)
                {
                    if (_score >= TierFloorByIndex[i]) { tier = i; break; }
                }
                return tier;
            }
        }

        /// <summary>档位中文名（设计稿 §1 的五个名字；UI 直接显示用）。
        /// 注意：这是**唯一的中文文案**来源，若要接本地化请改读 <see cref="TierKey"/>。</summary>
        public static string TierName { get { return TierNameByIndex[TierIndex]; } }

        /// <summary>档位的本地化键（trust_tier_*），留给 UI 做多语言。</summary>
        public static string TierKey { get { return TierKeyByIndex[TierIndex]; } }

        /// <summary>当前生效中的王命（副本，只读展示；改状态请走 AcceptDirective 等）。</summary>
        public static RoyalDirective Directive { get { return _directive; } }

        /// <summary>下一条王命的预定年份（0 = 尚未排定；UI 可用于"下旨年份：第 N 年"）。</summary>
        public static int NextDirectiveYear { get { return _nextDirectiveYear; } }

        /// <summary>最近一次真正跑过年度结算的年份（诊断/幂等用）。</summary>
        public static int LastRunYear { get { return _lastRunYear; } }

        /// <summary>罢相是否已触发（设计稿 §5）。真正的"强退扮演 + 30 年冷却"由接线方读这个标志后执行。</summary>
        public static bool DismissalPending { get { return Enabled && _dismissalPending; } }

        /// <summary>
        /// 罢相状态的**方法形态**查询（接线方/UI 用；与 <see cref="DismissalPending"/> 同源，不会各自漂移）。
        /// 为什么需要两个入口：属性适合组合表达式，方法适合"每帧问一次"的旧版 UI 调用习惯，
        /// 两者都只是读标志 —— 本内核**不做退扮演**，执行（ExitRoleplay + 30 年冷却）留给 UI/接线方。
        /// </summary>
        public static bool IsDismissalPending()
        {
            return DismissalPending;
        }

        /// <summary>当前难度下的罢相阈值（UI 提示"低于多少会被罢相"）。</summary>
        public static int DismissThreshold { get { return DismissThresholdByDifficulty[Difficulty]; } }

        /// <summary>待领取的王命奖励（设计稿 §3 的一次性奖励；消费后清零）。</summary>
        public static RoyalDirectiveReward PendingReward { get { return _pendingReward; } }

        // ===== 涨跌 =====

        /// <summary>
        /// 信任涨跌（设计稿 §2 全部十二条规则的**唯一入口**）。
        ///
        /// 为什么把倍率放在这里而不是每个调用点：难度是全局口径，散到 12 条规则里必然有一条漏乘；
        /// 而且 clamp 只有一处才保证 UI 永远读不到越界值。
        /// 四舍五入用 AwayFromZero：+3 x1.5 = 4.5 必须涨 5（否则宽松难度白给），-4 x1.4 同理取 -6。
        /// </summary>
        public static void Delta(int amount, string reason)
        {
            try
            {
                if (!Enabled) return;                 // 总开关关闭：完全旧行为（不计算、不落盘）
                if (amount == 0) return;

                int diff = Difficulty;
                float mul = amount > 0 ? UpMultiplierByDifficulty[diff] : DownMultiplierByDifficulty[diff];
                int delta = (int)Math.Round(amount * (double)mul, MidpointRounding.AwayFromZero);
                if (delta == 0) delta = amount > 0 ? 1 : -1;   // 倍率吃成 0 时至少动 1，避免"点了没反应"

                int before = _score;
                int after = before + delta;
                if (after < ScoreMin) after = ScoreMin;
                if (after > ScoreMax) after = ScoreMax;
                if (after == before) return;

                int tierBefore = TierIndexOf(before);
                _score = after;
                int tierAfter = TierIndexOf(after);
                try
                {
                    RuntimeLog.Log("[信任] " + before + " -> " + after + " (" + (delta > 0 ? "+" : "") + delta
                        + " " + (reason == null ? "-" : reason) + ")"
                        + (tierBefore != tierAfter ? " 档位 " + TierNameByIndex[tierBefore] + " -> " + TierNameByIndex[tierAfter] : string.Empty));
                }
                catch (Exception) { }
            }
            catch (Exception) { }
        }

        /// <summary>花信任（劝谏/二次确认宣战等）：不足返回 false 且**不扣款**（不产生部分扣减）。</summary>
        public static bool TrySpendTrust(int amount, string reason)
        {
            try
            {
                if (!Enabled) return false;           // 关闭时"信任"不存在，不能让 UI 误以为花成功
                if (amount <= 0) return true;
                if (_score < amount) return false;
                Delta(-amount, reason);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>重置到开局态（新世界/新地图/热重载；由 EconomyModMain 的 Reset 序列调用）。</summary>
        public static void Reset()
        {
            try
            {
                _score = InitialScore;
                _directive = default(RoyalDirective);
                _nextDirectiveYear = 0;
                _consecutiveSurplus = 0;
                _lastStability = -1;
                _lastRunYear = 0;
                _dismissalPending = false;
                _pendingReward = RoyalDirectiveReward.None;
                _cityIdsNow.Clear();
                _cityIdsPrev.Clear();
                _seenWars.Clear();
                _hasCitySnapshot = false;
                _pactStampYear = int.MinValue;
                _pactCached = 0;
            }
            catch (Exception) { }
        }

        // ===== 门控（设计稿 §4；UI 与 gate-hooks 只查这两个区块，不要再自己算档位）=====

        /// <summary>
        /// 是否允许"加税"动作，并给出该档位的税率上限（0~1 的比例）。
        ///
        /// 为什么返回两个值：UI 需要"上限"画滑条刻度，门控需要"能不能按"决定按钮禁用。
        /// 两个语义分开才不会出现"上限 15% 但按钮仍可点"的自相矛盾。
        /// 关闭总开关时上限返回 1.0（无限制）—— 门控在 !Enabled 时必须放行。
        /// </summary>
        public static bool CanRaiseTax(out float maxRate)
        {
            maxRate = 1f;
            try
            {
                if (!Enabled) return true;
                int tier = TierIndex;
                maxRate = TaxCapByIndex[tier];
                // 疑相档：下限 15% 是"现役上限参考"，但任何**加税动作**都要国王首肯 => 一律拒绝
                return tier >= 1;
            }
            catch (Exception) { maxRate = 1f; return true; }
        }

        /// <summary>能否宣战（设计稿 §4：&lt;40 直接禁用；40~59 需二次确认并 -5）。</summary>
        public static bool CanDeclareWar
        {
            get
            {
                if (!Enabled) return true;
                return _score >= 40;
            }
        }

        /// <summary>宣战是否需要二次确认（40~59 档）。</summary>
        public static bool WarNeedsConfirmation
        {
            get
            {
                if (!Enabled) return false;
                return _score >= 40 && _score < 60;
            }
        }

        /// <summary>律条颁布是否需要国王批准（设计稿 §4：&lt;40 时费用 x1.5）。</summary>
        public static bool IsLawApprovalNeeded
        {
            get
            {
                if (!Enabled) return false;
                return _score < 40;
            }
        }

        /// <summary>颁布律条的费用倍率（1.0 正常 / 1.5 需批准）。</summary>
        public static float LawCostMultiplier { get { return IsLawApprovalNeeded ? 1.5f : 1f; } }

        /// <summary>额外国策槽（设计稿 §1：心腹档 +1）。</summary>
        public static int ExtraPolicySlots
        {
            get
            {
                if (!Enabled) return 0;
                return _score >= 80 ? 1 : 0;
            }
        }

        /// <summary>能否请求紧急拨款（设计稿 §1/§4：&gt;=60 可借，需还）。</summary>
        public static bool CanRequestEmergencyFunds
        {
            get
            {
                if (!Enabled) return true;
                return _score >= 60;
            }
        }

        /// <summary>能否"劝谏"（心腹档专属，花 15 信任让国王采纳一次）。</summary>
        public static bool CanAdvise
        {
            get
            {
                if (!Enabled) return false;
                return _score >= 80 && _score >= AdviseTrustCost;
            }
        }

        // ===== 王命操作（UI 三按钮的落地口；信任扣减集中在这里）=====

        /// <summary>接旨。返回 false = 当前没有王命。</summary>
        public static bool AcceptDirective()
        {
            try
            {
                if (!_directive.Active) return false;
                _directive.Accept();
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>请求延期（-5 信任，最多一次；每次延期推迟 DirectiveDelayExtraYears 年）。</summary>
        public static bool DelayDirective()
        {
            try
            {
                if (!_directive.Active) return false;
                if (!_directive.Delay()) return false;
                Delta(-5, "directive_delay");
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>拒绝王命（-15 信任），随后重排下一条。</summary>
        public static bool DeclineDirective()
        {
            try
            {
                if (!_directive.Active) return false;
                _directive.Decline();
                Delta(-15, "directive_decline");
                _nextDirectiveYear = _lastRunYear > 0 ? _lastRunYear + RollDirectiveGap(_lastRunYear) : 0;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>取走待领取奖励（取走即清零，防止同一奖励被领两次）。</summary>
        public static bool ConsumeReward(out RoyalDirectiveReward reward)
        {
            reward = _pendingReward;
            if (reward == RoyalDirectiveReward.None) return false;
            _pendingReward = RoyalDirectiveReward.None;
            return true;
        }

        /// <summary>清掉罢相标志（接线方执行完"强退扮演 + 冷却"后调用；本类不自己退扮演）。</summary>
        public static void ClearDismissal()
        {
            _dismissalPending = false;
        }

        // ===== 年度入口 =====

        /// <summary>
        /// 年度结算（由 AnnualDispatcher/AnnualStages 驱动；**本类不自己注册**）。
        /// 幂等：同一年重复调用只跑一次。任何一步抛异常都只丢弃那一步（外层 try 兜底）。
        /// </summary>
        public static void RunYear(int year)
        {
            try
            {
                if (!Enabled) return;
                // 幂等年戳：注意 year 可能是 0（原版纪年从 0 起），所以必须判 "跑过没有" 而不是只比值
                if (_lastRunYear != 0 && year == _lastRunYear) return;

                var kingdom = CurrentKingdom();
                if (kingdom == null) return;          // 未认领/已灭国：信任只对"本国"存在
                _lastRunYear = year;

                // ── 观察量（全部只读；读不到就给中性值，绝不因缺对象跳过整年）──
                long income = 0L, expense = 0L, treasury = 0L;
                try { income = NationEngine.LastIncome; expense = NationEngine.LastExpense; } catch (Exception) { }
                try { treasury = NationTreasury.Instance.Balance; } catch (Exception) { }

                int stability = 100;
                int pressure = 0;
                try { stability = StabilityEngine.GetKingdomStability(kingdom.data.id); } catch (Exception) { }
                try { pressure = CabinetPressure.Get(kingdom); } catch (Exception) { }

                bool treasuryShort = expense > 0L && treasury < expense;   // 国库见底
                bool pressureCritical = pressure > 80;

                // 规则 1~3：国库盈余 / 赤字 / 见底
                long net = income - expense;
                if (net > 0L)
                {
                    _consecutiveSurplus++;
                    // 设计稿：连续 3 年盈余 x2 —— 用"第 3 年起翻倍"实现，鼓励长期财政纪律
                    Delta(_consecutiveSurplus >= 3 ? 6 : 3, _consecutiveSurplus >= 3 ? "surplus_streak" : "surplus");
                }
                else if (net < 0L)
                {
                    _consecutiveSurplus = 0;
                    Delta(-4, "deficit");
                }
                if (treasuryShort) Delta(-8, "treasury_empty");

                // 规则 4：稳定度同比 +5
                if (_lastStability >= 0 && stability - _lastStability >= 5) Delta(4, "stability_up");
                _lastStability = stability;

                // 规则 5：民怨高企
                if (pressure > 60) Delta(-6, "pressure_high");

                // 规则 6~7：战争结果 / 丢城（同一年只罚一次 -12，避免"战败 + 丢城"双罚）
                bool warDefeat = false;
                try { warDefeat = ApplyWarResults(kingdom); } catch (Exception) { }
                bool cityLost = false;
                try { cityLost = ApplyCitySnapshot(kingdom); } catch (Exception) { }
                if (!warDefeat && cityLost) Delta(-12, "city_lost");

                // 规则 11~12：性格不合 / 性格相合
                var temperament = ReadTemperament(kingdom);
                try { ApplyTemperamentRules(kingdom, temperament); } catch (Exception) { }

                // 规则 8~10 + §3：王命生命周期
                try { ApplyDirectiveRules(year, kingdom, temperament); } catch (Exception) { }

                // §5：罢相（只置标志，退扮演由接线方执行）
                try { ApplyDismissalCheck(treasuryShort, cityLost || warDefeat, pressureCritical); } catch (Exception) { }
            }
            catch (Exception)
            {
                // 模组纪律：年度路径绝不允许把异常抛回游戏
            }
        }

        // ===== 规则实现（全部 private，入口只有 RunYear）=====

        /// <summary>规则 6~7：扫"已分胜负且我方参战"的战争，按胜负记 +12/-12。返回 true = 本年记过一次战败。</summary>
        private static bool ApplyWarResults(Kingdom me)
        {
            var wars = World.world != null ? World.world.wars : null;
            if (wars == null || wars.list == null) return false;
            var list = wars.list;
            bool defeatBooked = false;
            for (int i = 0; i < list.Count; i++)
            {
                var war = list[i];
                if (war == null) continue;

                WarWinner winner = WarWinner.Nobody;
                try { if (war.data != null) winner = war.data.winner; } catch (Exception) { }
                if (winner == WarWinner.Nobody) continue;          // 还没分胜负
                if (!InvolvedIn(war, me)) continue;

                long key = WarKey(war);
                if (key != 0L && _seenWars.Contains(key)) continue;
                if (key != 0L && _seenWars.Count < SeenWarsCapacity) _seenWars.Add(key);

                if (winner == WarWinner.Peace) continue;           // 白和：无功无过

                bool attacker = IsAttacker(war, me);
                bool defender = IsDefender(war, me);
                bool won = (winner == WarWinner.Attackers && attacker) || (winner == WarWinner.Defenders && defender);
                bool lost = (winner == WarWinner.Attackers && defender) || (winner == WarWinner.Defenders && attacker);

                if (won) Delta(12, "war_won");
                else if (lost) { Delta(-12, "war_lost"); defeatBooked = true; }
            }
            return defeatBooked;
        }

        /// <summary>规则 7 的"丢城"：与上年快照比对本国城市 id 集合。返回 true = 有城市离我。</summary>
        private static bool ApplyCitySnapshot(Kingdom me)
        {
            bool lost = false;
            try
            {
                _cityIdsNow.Clear();
                var cities = me.cities;
                if (cities != null)
                {
                    for (int i = 0; i < cities.Count; i++)
                    {
                        var city = cities[i];
                        if (city == null || city.data == null) continue;
                        bool rekt = false;
                        try { rekt = city.isRekt(); } catch (Exception) { }
                        if (rekt) continue;
                        _cityIdsNow.Add(city.data.id);
                    }
                }

                if (_hasCitySnapshot)
                {
                    foreach (var id in _cityIdsPrev)
                    {
                        if (!_cityIdsNow.Contains(id)) { lost = true; break; }
                    }
                }

                _cityIdsPrev.Clear();
                foreach (var id in _cityIdsNow) _cityIdsPrev.Add(id);
                _hasCitySnapshot = true;
            }
            catch (Exception) { }
            return lost;
        }

        /// <summary>规则 11~12：贪婪王厌恶济贫/庆典；诚实王（且无贪腐）得小赏。</summary>
        private static void ApplyTemperamentRules(Kingdom kingdom, RoyalTemperament temperament)
        {
            if (temperament == RoyalTemperament.Greedy && DidCharityThisYear(kingdom, _lastRunYear))
                Delta(-3, "greedy_charity");

            // 诚实王且当年无贪腐：RulerEngine 的国库截留只发生在"贪婪/欺诈"身上，
            // 所以"诚实且不带这两个 trait"等价于"本年没有截留事件"（近似判据，已在设计外注明）。
            if (temperament == RoyalTemperament.Honest && !KingHasTrait(kingdom, "greedy") && !KingHasTrait(kingdom, "deceitful"))
                Delta(2, "honest_clean");
        }

        /// <summary>规则 8~10：王命下发/判定/结算。完成 +20（+奖励），超期 -20（严厉再罚款 5% 国库）。</summary>
        private static void ApplyDirectiveRules(int year, Kingdom kingdom, RoyalTemperament temperament)
        {
            if (_directive.Active)
            {
                RoyalDirectiveOutcome outcome = _directive.Check(year);
                if (outcome == RoyalDirectiveOutcome.Completed)
                {
                    Delta(20, "directive_done");
                    GrantDirectiveReward(kingdom, temperament);
                    try { RuntimeLog.Log("[信任] 第 " + year + " 年王命完成：" + RoyalDirective.LogName(_directive.Kind)); } catch (Exception) { }
                    _directive.Clear();
                    _nextDirectiveYear = NextDirectiveYearOf(year, kingdom);
                }
                else if (outcome == RoyalDirectiveOutcome.Expired)
                {
                    Delta(-20, "directive_expired");
                    if (Difficulty >= 2) FineTreasury(0.05f);      // 严厉难度：额外罚金 5% 国库
                    try { RuntimeLog.Log("[信任] 第 " + year + " 年王命超期：" + RoyalDirective.LogName(_directive.Kind)); } catch (Exception) { }
                    _directive.Clear();
                    _nextDirectiveYear = NextDirectiveYearOf(year, kingdom);
                }
                return;                                               // 一年只结算一条，不再下发新的
            }

            if (_nextDirectiveYear <= 0)                              // 首年：先排定，不当年就下旨
            {
                _nextDirectiveYear = NextDirectiveYearOf(year, kingdom);
                return;
            }
            if (year < _nextDirectiveYear) return;

            _directive = RoyalDirective.Issue(year, temperament);
            if (_directive.Active)
            {
                try
                {
                    RuntimeLog.Log("[信任] 第 " + year + " 年国王下旨：" + RoyalDirective.LogName(_directive.Kind)
                        + " 目标=" + _directive.TargetValue + " 期限=" + _directive.DeadlineYear);
                }
                catch (Exception) { }
            }
            else
            {
                // 今年没条件下旨（例如好战王没有可战目标）：顺延，别年年来试
                _nextDirectiveYear = NextDirectiveYearOf(year, kingdom);
            }
        }

        /// <summary>§5 罢相：信任到阈值 且 本年出现任一恶化事件（国库见底/丢城/民怨>80）。</summary>
        private static void ApplyDismissalCheck(bool treasuryShort, bool landEvent, bool pressureCritical)
        {
            if (_dismissalPending) return;
            if (_score > DismissThreshold) return;
            if (!treasuryShort && !landEvent && !pressureCritical) return;
            _dismissalPending = true;
            try { RuntimeLog.Log("[信任] 罢相触发：信任=" + _score + " 阈值=" + DismissThreshold); } catch (Exception) { }
        }

        /// <summary>
        /// 王命奖励（设计稿 §3）。真金类必须守恒：先把额度从本国居民征上来（真实转移），再进金库，
        /// 绝不直接 NationEngine.AddTreasury —— 那是凭空造钱，年度审计会当场抓到。
        /// 稳定度/国策槽当前没有可信的写入通道（StabilityEngine 是纯派生、国策槽是信任派生），
        /// 所以只挂 PendingReward 标志，交给接线方按自己的历史记录去兑现。
        /// </summary>
        private static void GrantDirectiveReward(Kingdom kingdom, RoyalTemperament temperament)
        {
            switch (temperament)
            {
                case RoyalTemperament.Greedy:
                case RoyalTemperament.Wise:
                    _pendingReward = RoyalDirectiveReward.Treasury;
                    try
                    {
                        long income = NationEngine.LastIncome;
                        long target = income > 0L ? income / 200L : 50L;      // 年收入 0.5%，保底 50
                        if (target <= 0L) break;
                        long got = NationEngine.CollectFromResidents(kingdom, target);
                        if (got > 0L) NationEngine.AddTreasury(got);
                    }
                    catch (Exception) { }
                    break;

                case RoyalTemperament.Ambitious:
                    _pendingReward = RoyalDirectiveReward.Stability;
                    break;

                default:
                    _pendingReward = RoyalDirectiveReward.PolicySlot;
                    break;
            }
        }

        /// <summary>严厉难度的王命罚金：按比例从本国金库真扣（走 NationTreasury seam，不是直接改字段）。</summary>
        private static void FineTreasury(float ratio)
        {
            try
            {
                long balance = NationTreasury.Instance.Balance;
                if (balance <= 0L) return;
                long fine = (long)(balance * ratio);
                if (fine <= 0L) fine = 1L;
                NationTreasury.Instance.TrySpend(fine, "trust_directive_fine");
            }
            catch (Exception) { }
        }

        // ===== 只读探针（RoyalDirective.Check/Issue 用；UI 也可读）=====

        /// <summary>本国金库余额（读 NationTreasury seam；未认领 = 0）。</summary>
        public static long TreasuryNow()
        {
            try { return NationTreasury.Instance.Balance; } catch (Exception) { return 0L; }
        }

        /// <summary>本国稳定度（StabilityEngine；缺对象回退 100，与原版一致）。</summary>
        public static int StabilityNow()
        {
            try
            {
                var k = CurrentKingdom();
                if (k == null || k.data == null) return 100;
                return StabilityEngine.GetKingdomStability(k.data.id);
            }
            catch (Exception) { return 100; }
        }

        /// <summary>本国民怨压力（CabinetPressure；缺对象 = 0）。</summary>
        public static int PressureNow()
        {
            try { return CabinetPressure.Get(CurrentKingdom()); } catch (Exception) { return 0; }
        }

        /// <summary>本年国库净额（收入 - 支出）。</summary>
        public static long AnnualNetNow()
        {
            try { return NationEngine.LastIncome - NationEngine.LastExpense; } catch (Exception) { return 0L; }
        }

        /// <summary>
        /// 通商协定数（睿智王命判据）。
        /// 为什么按年缓存：UI 每帧读 Check 的话，这里每帧都会全图扫一遍王国；
        /// 用 _lastRunYear 做年戳，保证一年最多一次（跨年必然失效，不会读到旧值）。
        /// </summary>
        public static int PactCount()
        {
            try
            {
                if (_pactStampYear == _lastRunYear) return _pactCached;
                int count = 0;
                var world = World.world;
                var kingdoms = world != null ? world.kingdoms : null;
                var list = kingdoms != null ? kingdoms.list : null;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var k = list[i];
                        if (k == null || k.data == null) continue;
                        try
                        {
                            if (NationDiplomacy.PactTier(k.data.id) >= 0) count++;
                        }
                        catch (Exception) { }
                    }
                }
                _pactStampYear = _lastRunYear;
                _pactCached = count;
                return count;
            }
            catch (Exception) { return 0; }
        }

        /// <summary>某城现在是否归本国（夺城王命的完成判据；异常一律 false）。</summary>
        public static bool CityOwnedByMe(long cityId)
        {
            try
            {
                if (cityId == 0L) return false;
                var me = CurrentKingdom();
                if (me == null || me.data == null) return false;
                var city = FindCityById(cityId);
                if (city == null || city.data == null) return false;
                var owner = GameHelpers.GetKingdomOfCity(city);
                return owner != null && owner.data != null && owner.data.id == me.data.id;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 好战王的目标城：优先"正与我交战的国家的城市"。
        /// 
        /// 说明（近似）：本工程没有任何可靠的"接壤"查询入口（City 的邻接集合与原版邻接关系都没被现有代码用到），
        /// 与其凭猜测反射一套邻接判定，不如退化成"交战国的城市"——语义上是"正在打的仗"，
        /// 玩家体感仍然成立；若要严格接壤，由接线方替换本方法即可（其余逻辑不依赖具体选法）。
        /// </summary>
        public static long PickTargetCityId()
        {
            try
            {
                var me = CurrentKingdom();
                if (me == null) return 0L;
                var wars = World.world != null ? World.world.wars : null;
                var list = wars != null ? wars.list : null;
                if (list == null) return 0L;
                for (int i = 0; i < list.Count; i++)
                {
                    var war = list[i];
                    if (war == null) continue;
                    if (IsEnded(war)) continue;
                    var foe = OpponentOf(war, me);
                    if (foe == null) continue;
                    long cid = FirstCityIdOf(foe);
                    if (cid != 0L) return cid;
                }
            }
            catch (Exception) { }
            return 0L;
        }

        /// <summary>本年度的王命期限（标准 5 年；宽松 +5 / 严厉 -3；下限 3 年）。</summary>
        public static int DirectiveTermYears(int year)
        {
            int term = DirectiveBaseTermYears + TermBonusByDifficulty[Difficulty];
            if (term < DirectiveMinTermYears) term = DirectiveMinTermYears;
            return term;
        }

        /// <summary>读在位国王的性格档（原版 traits；无国王/异常 = Neutral）。</summary>
        public static RoyalTemperament ReadTemperament(Kingdom kingdom)
        {
            try
            {
                if (kingdom == null) return RoyalTemperament.Neutral;
                // 顺序照设计稿 §3 的模板表：贪婪 -> 好战 -> 仁厚 -> 睿智（同一国王多 trait 时取先命中的）
                if (KingHasTrait(kingdom, "greedy")) return RoyalTemperament.Greedy;
                if (KingHasTrait(kingdom, "ambitious") || KingHasTrait(kingdom, "aggressive")) return RoyalTemperament.Ambitious;
                if (KingHasTrait(kingdom, "honest") || KingHasTrait(kingdom, "content")) return RoyalTemperament.Honest;
                if (KingHasTrait(kingdom, "wise")) return RoyalTemperament.Wise;
            }
            catch (Exception) { }
            return RoyalTemperament.Neutral;
        }

        // ===== 内部工具 =====

        /// <summary>本国 Kingdom（未认领/已灭国 = null）。</summary>
        private static Kingdom CurrentKingdom()
        {
            try
            {
                long id = NationEngine.NationKingdomId;
                if (id == 0L) return null;
                var k = GameHelpers.FindKingdom(id);
                if (k == null || k.data == null) return null;
                return k;
            }
            catch (Exception) { return null; }
        }

        private static int TierIndexOf(int score)
        {
            for (int i = TierCount - 1; i >= 0; i--)
            {
                if (score >= TierFloorByIndex[i]) return i;
            }
            return 0;
        }

        /// <summary>原版 trait 读取（RulerEngine 内部也是这一条路径；这里不复制它的画像缓存，避免失效不同步）。</summary>
        private static bool KingHasTrait(Kingdom kingdom, string traitId)
        {
            try
            {
                if (kingdom == null) return false;
                var king = kingdom.king;
                return king != null && king.hasTrait(traitId);
            }
            catch (Exception) { return false; }
        }

        /// <summary>本年是否做过济贫/庆典（贪婪王扣分的判据）。
        /// 判据来自 NationEngine 的冷却基准：上次施行的年份 = ReadyYear - 冷却年数。</summary>
        private static bool DidCharityThisYear(Kingdom kingdom, int year)
        {
            try
            {
                if (NationEngine.GetPolicyTier(NationEngine.PolicyKind.PoorRelief) >= 0) return true;   // 持续济贫政策
                // 冷却基准初值是 int.MinValue（从未用过）——先判 > 0 再做减法，避免 int 溢出绕成"今年刚做过"
                int reliefReady = NationEngine.ReliefReadyYear;
                if (reliefReady > 0 && reliefReady - NationEngine.ReliefCooldownYears == year) return true;
                int festivalReady = NationEngine.FestivalReadyYear;
                if (festivalReady > 0 && festivalReady - NationEngine.FestivalCooldownYears == year) return true;
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>下一条王命年份：间隔 8~12 年 + 难度修正；用确定性散列代替 Random，保证读档后节奏不跳变。</summary>
        private static int NextDirectiveYearOf(int year, Kingdom kingdom)
        {
            long id = 0L;
            try { if (kingdom != null && kingdom.data != null) id = kingdom.data.id; } catch (Exception) { }
            return year + RollDirectiveGap(year, id);
        }

        private static int RollDirectiveGap(int year) { return RollDirectiveGap(year, 0L); }

        private static int RollDirectiveGap(int year, long kingdomId)
        {
            unchecked
            {
                int h = (int)(kingdomId * 2654435761L) ^ (year * 40503) ^ 0x5f3;
                h &= 0x7fffffff;
                int gap = DirectiveGapMin + (h % (DirectiveGapMax - DirectiveGapMin + 1));
                int diff = Difficulty;
                if (diff == 0) gap += DirectiveGapBonusLoose;
                else if (diff == 2) gap += DirectiveGapBonusHarsh;
                if (gap < DirectiveGapFloor) gap = DirectiveGapFloor;
                return gap;
            }
        }

        private static bool IsEnded(War war)
        {
            try
            {
                if (war == null) return true;
                if (war.hasEnded()) return true;
                if (war.data != null && war.data.winner != WarWinner.Nobody) return true;
            }
            catch (Exception) { }
            return false;
        }

        private static bool InvolvedIn(War war, Kingdom me)
        {
            try { return war != null && war.hasKingdom(me); } catch (Exception) { return false; }
        }

        private static bool IsAttacker(War war, Kingdom me)
        {
            try { return war != null && war.isAttacker(me); } catch (Exception) { return false; }
        }

        private static bool IsDefender(War war, Kingdom me)
        {
            try { return war != null && war.isDefender(me); } catch (Exception) { return false; }
        }

        /// <summary>战争里的对手（不依赖 War 的攻守方向 API：只问"这场仗还有哪些王国"）。</summary>
        private static Kingdom OpponentOf(War war, Kingdom me)
        {
            try
            {
                var world = World.world;
                var kingdoms = world != null ? world.kingdoms : null;
                var list = kingdoms != null ? kingdoms.list : null;
                if (list == null || me == null || me.data == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    var k = list[i];
                    if (k == null || k.data == null) continue;
                    if (k.data.id == me.data.id) continue;
                    if (InvolvedIn(war, k)) return k;
                }
            }
            catch (Exception) { }
            return null;
        }

        private static long FirstCityIdOf(Kingdom k)
        {
            try
            {
                var cities = k.cities;
                if (cities == null) return 0L;
                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || city.data == null) continue;
                    bool rekt = false;
                    try { rekt = city.isRekt(); } catch (Exception) { }
                    if (rekt) continue;
                    return city.data.id;
                }
            }
            catch (Exception) { }
            return 0L;
        }

        /// <summary>按 id 找城（不依赖 World.world.cities 的集合 API：只用 kingdoms -> cities，稳定可查）。</summary>
        private static City FindCityById(long cityId)
        {
            try
            {
                var world = World.world;
                var kingdoms = world != null ? world.kingdoms : null;
                var list = kingdoms != null ? kingdoms.list : null;
                if (list == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    var k = list[i];
                    if (k == null || k.cities == null) continue;
                    var cities = k.cities;
                    for (int c = 0; c < cities.Count; c++)
                    {
                        var city = cities[c];
                        if (city == null || city.data == null) continue;
                        if (city.data.id == cityId) return city;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// 战争唯一键：优先读 WarData.id（字段/属性/ getID 三种形态试探），拿不到再退化为对象哈希。
        /// 为什么要键：同一条"我方获胜"的战争会连续若干年留在 wars.list 里，不按键去重会年年 +12。
        /// </summary>
        private static long WarKey(War war)
        {
            try
            {
                object data = war.data;
                if (data != null)
                {
                    var type = data.GetType();
                    var field = type.GetField("id");
                    if (field != null)
                    {
                        object value = field.GetValue(data);
                        if (value != null) return Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    }
                    var property = type.GetProperty("id");
                    if (property != null)
                    {
                        object value = property.GetValue(data, null);
                        if (value != null) return Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    }
                    var getter = type.GetMethod("getID", Type.EmptyTypes);
                    if (getter != null)
                    {
                        object value = getter.Invoke(data, null);
                        if (value != null) return Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    }
                }
            }
            catch (Exception) { }
            try { return (long)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(war); } catch (Exception) { return 0L; }
        }

        // ===== 存档节（设计稿 §6：rb_trust，版本 1）=====

        /// <summary>
        /// 存档节：信任只存"标量 + 王命 + 计数器"，一条分号串足够（设计稿允许位掩码/分号串）。
        ///
        /// 为什么把上次稳定度、连续盈余、上次运行年也存进去：不存的话读档后第一年会把
        /// "同比 +5" 与 "连续 3 年盈余" 全部重置 —— 玩家读档就能薅一次 +4/+6，属于可反复套利的口子。
        ///
        /// 键值已收口到 <c>SaveSchema.RoyalTrust</c>：本类不再出现 rb_ 字面量，
        /// 门禁 Test-SaveSchema 的"字面量收口"因此可以常绿（键值仍冻结，改它 = 老档信任值静默回落 50）。
        /// </summary>
        internal sealed class SaveSection : EconomyMod.Core.Save.ISaveSection
        {
            // 字面量只能留在 SaveSchema（门禁规则 2）；这里只做别名，读代码时不必再跳文件核对
            private const string SaveKey = SaveSchema.RoyalTrust;

            public string Key { get { return SaveKey; } }
            public int Version { get { return 1; } }

            public string Serialize()
            {
                var sb = new StringBuilder(96);
                sb.Append(_score.ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(((int)_directive.Kind).ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(_directive.TargetValue.ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(_directive.DeadlineYear.ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(_directive.Accepted ? "1" : "0").Append(';');
                sb.Append(_directive.Delayed ? "1" : "0").Append(';');
                sb.Append(_directive.TargetCityId.ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(_nextDirectiveYear.ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(_consecutiveSurplus.ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(_lastStability.ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(_dismissalPending ? "1" : "0").Append(';');
                sb.Append(_lastRunYear.ToString(CultureInfo.InvariantCulture)).Append(';');
                sb.Append(((int)_pendingReward).ToString(CultureInfo.InvariantCulture));
                return sb.ToString();
            }

            public void Deserialize(string raw)
            {
                try
                {
                    if (string.IsNullOrEmpty(raw))
                    {
                        TrustEngine.Reset();          // 空串 = 本档没有信任数据（旧档/新局）
                        return;
                    }
                    string[] parts = raw.Split(';');
                    if (parts.Length < 1) { TrustEngine.Reset(); return; }

                    int score = ParseInt(parts, 0, InitialScore);
                    var directive = default(RoyalDirective);
                    directive.Kind = (RoyalDirectiveKind)ParseInt(parts, 1, 0);
                    directive.TargetValue = ParseLong(parts, 2, 0L);
                    directive.DeadlineYear = ParseInt(parts, 3, 0);
                    directive.Accepted = ParseInt(parts, 4, 0) != 0;
                    directive.Delayed = ParseInt(parts, 5, 0) != 0;
                    directive.TargetCityId = ParseLong(parts, 6, 0L);

                    // 先写临时量再整体提交：坏档解析到一半抛异常时，不会留下"半条王命"
                    _score = ClampScore(score);
                    _directive = directive;
                    _nextDirectiveYear = ParseInt(parts, 7, 0);
                    _consecutiveSurplus = ParseInt(parts, 8, 0);
                    _lastStability = ParseInt(parts, 9, -1);
                    _dismissalPending = ParseInt(parts, 10, 0) != 0;
                    _lastRunYear = ParseInt(parts, 11, 0);
                    int reward = ParseInt(parts, 12, 0);
                    _pendingReward = reward >= (int)RoyalDirectiveReward.None && reward <= (int)RoyalDirectiveReward.PolicySlot
                        ? (RoyalDirectiveReward)reward
                        : RoyalDirectiveReward.None;

                    // 观察窗口不落盘：读档后重新建立快照（否则会拿上一局的城 id 比"丢城"）
                    _cityIdsNow.Clear();
                    _cityIdsPrev.Clear();
                    _seenWars.Clear();
                    _hasCitySnapshot = false;
                    _pactStampYear = int.MinValue;
                    _pactCached = 0;
                }
                catch (Exception)
                {
                    TrustEngine.Reset();
                }
            }

            private static int ParseInt(string[] parts, int index, int fallback)
            {
                if (parts == null || index < 0 || index >= parts.Length) return fallback;
                int value;
                return int.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
            }

            private static long ParseLong(string[] parts, int index, long fallback)
            {
                if (parts == null || index < 0 || index >= parts.Length) return fallback;
                long value;
                return long.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
            }

            private static int ClampScore(int score)
            {
                if (score < ScoreMin) return ScoreMin;
                if (score > ScoreMax) return ScoreMax;
                return score;
            }
        }
    }
}

using System.Collections.Generic;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;
using EconomyMod.Services;

namespace EconomyMod.Core
{
    /// <summary>
    /// 中央银行家（v0.95 玩家参与度）：国家绑定 + 王室财政金库 + 持续政策/一次性法令 + 政绩记录。
    /// 玩家认领一个王国作为"本国"，所有动作经金库真实金币支付（全程守恒：城市仓库 → 金库 → 国民/消耗），
    /// 本国仍照常受 AI 引擎治理，玩家动作是叠加层不是接管。
    /// 年度管线在 Banking 之后、Snapshot 之前执行 RunAnnual（既有阶段相对顺序不变）。
    /// 金库只在年度阶段与玩家操作时变更（主线程）；后台统计不接触任何 NationEngine 状态。
    /// </summary>
    public static class NationEngine
    {
        // ===== 档位（少/中/大 = ×1/×2/×4）=====
        public const int TierCount = 3;
        public static float TierMult(int tier)
        {
            return tier <= 0 ? 1f : tier == 1 ? 2f : 4f;
        }

        /// <summary>持续政策类型。</summary>
        public enum PolicyKind { TaxCut = 0, TaxUp, PoorRelief, Propaganda, TradePact, Tariff }
        public const int PolicyKindCount = 6;

        /// <summary>建筑类型（世界内经济建筑）。</summary>
        public enum BuildingKind { Market = 0, Granary }
        private const int BuildingKindCount = 2;
        public const float MarketTaxBaseBonus = 0.10f; // 市场所在城市居民税基 +10%/座（v1.3.0 改义：原贸易容量加成随贸易模拟移除）
        public const float GranaryLossFactor = 0.7f; // 粮仓所在城市灾害财富蒸发 ×0.7

        private const int MaxSlots = 5;
        /// <summary>换国冷却（年）。选择器窗口要把它显示给玩家，故为 internal 常量。</summary>
        internal const int SwitchCooldownYears = 10;
        internal const int RecordCapacity = 50;

        // ===== 绑定状态 =====
        internal static long _nationKingdomId;   // 0 = 未认领
        internal static string _nationName;
        internal static int _lastSwitchYear = int.MinValue;

        /// <summary>【B3 修复】是否**曾经**认领过（跨 Unbind / 退出扮演**保留**）。
        /// 用途：换国冷却必须按"上次认领年份"判定，不能靠 <see cref="_nationKingdomId"/> != 0 ——
        /// 否则退出扮演或国家灭亡后绑定被清空，冷却随之归零，玩家可无限反复认领，
        /// 每次都白拿「城市仓库 20% + 居民财富 0.5%」当启动资金（可反复套利）。
        /// 只在 <see cref="Reset"/>（新世界/新游戏/热重载）里清回 false。</summary>
        internal static bool _hasEverClaimed;
        /// <summary>【2026-11-30】认领前的时间流速 id，退出扮演时还原。</summary>
        private static string _speedBeforeClaim;

        // ===== 金库 =====
        /// <summary>【1-A · D1-C】原 W1（v0.95「中央银行家」的旁支钱包）—— **已降级，不再权威**。
        ///
        /// 权威钱包 = W2 <see cref="KingdomTreasury"/>（认领国那本账，随档走、与经济循环同一条流水）。
        /// 本字段只在两种情形下仍被读写：
        ///   ① <c>econ_rework_enabled == false</c>：王国金库层被镜像承诺冻结（<c>KingdomTreasury</c> 的
        ///      Deposit/Withdraw 第一行就 return），此时沿用旧钱包 —— 否则"关掉经济重构 ⇒ 国家扮演整个残废"，
        ///      等于把 nation_play_enabled 绑死在经济重构总开关上；
        ///   ② <c>NationSave</c> 的存档兼容读写（<c>rb_nat_treasury</c> 键；把老档余额并进 W2 的迁移由 1-B 处理）。
        ///
        /// 经济重构开启时本字段**不参与任何权威判定**：读走 <see cref="Treasury"/> 属性（→ W2），
        /// 写只可能来自 <c>NationSave.Restore</c>。判断入口唯一：<see cref="UseKingdomWallet"/>。</summary>
        internal static long _treasury;
        internal static long _lastIncome;   // 上一期金库总收入（税负+政策收入）
        internal static long _lastExpense;  // 上一期金库总支出

        // ===== 持续政策槽位 =====
        internal class PolicySlot
        {
            public PolicyKind Kind;
            public int Tier;
            public int StartYear;
            public long TotalSpent; // 累计净支出（收入型政策为负值计入）
        }
        internal static readonly List<PolicySlot> _slots = new List<PolicySlot>(MaxSlots);

        // ===== 一次性法令冷却（年）=====
        internal static int _reliefReadyYear = int.MinValue;
        internal static int _festivalReadyYear = int.MinValue;
        public const int ReliefCooldownYears = 5;
        public const int FestivalCooldownYears = 3;
        public const int BuildCooldownYears = 10;

        // ===== 世界建筑（cityId → kind；仅年度阶段主线程写，后台只读且时序不重叠）=====
        internal static readonly Dictionary<long, int> _cityBuildings = new Dictionary<long, int>();
        private static readonly Dictionary<long, int> _buildReadyYear = new Dictionary<long, int>();

        // ===== 政绩记录（环形，UI 读取）=====
        public class NationRecord
        {
            public int Year;
            public string Key;       // 本地化键（policy/decree 名）
            public long Amount;      // 金额（正=支出，负=收入）
            public float GiniBefore, AvgBefore;
            public float GiniAfter, AvgAfter; // 下一年 RunAnnual 回填
            public bool Closed;
        }
        internal static readonly NationRecord[] _records = new NationRecord[RecordCapacity];
        internal static int _recordHead;
        internal static int _recordCount;

        // ===== 复用缓冲（年度路径，避免年度内重复分配）=====
        private static readonly List<Actor> _actorPool = new List<Actor>(256);
        private static readonly List<City> _cityPool = new List<City>(32);

        // ===== 绑定 =====

        public static long NationKingdomId => _nationKingdomId;
        public static string NationName => _nationName;
        // 【2026-10-24 用户口径】帝盒有国库 ⇒ 兼容模式下"我们的国库"就是帝盒那本账（事件花费/可负担判定都读它）。
        public static long Treasury
        {
            get
            {
                try
                {
                    if (Compat.CompatMode.Active)
                    {
                        var _kT = GameHelpers.FindKingdom(NationKingdomId);
                        long _bal;
                        if (_kT != null && Compat.Capabilities.Treasury.TryKingdom(_kT, out _bal)) return _bal;
                    }
                }
                catch (System.Exception) { }
                // 【1-A】非 compat：权威钱包 = W2 王国金库（认领国那本账）。
                //   未认领 ⇒ 0（没有"大臣私库"这回事了）；总开关关闭 ⇒ W2 被冻结，退回旧钱包（见 _treasury 注释）。
                if (_nationKingdomId == 0) return 0L;
                if (!UseKingdomWallet()) return _treasury;
                var k = GameHelpers.FindKingdom(_nationKingdomId);
                return k != null ? KingdomTreasury.Get(k) : 0L;
            }
        }

        /// <summary>【1-A】金库权威判定（**唯一入口**）：true = 玩家的钱在 W2 王国金库；
        /// false = 总开关关闭（W2 按镜像承诺拒写），沿用旧 W1 钱包。
        /// 依据只有 <c>econ_rework_enabled</c>：<c>KingdomTreasury</c> 的读写闸就是它（不看 treasury_enabled）。</summary>
        private static bool UseKingdomWallet()
        {
            var cfg = UnrestConfig.Instance;
            return cfg != null && cfg.EconReworkEnabled;
        }

        public static long LastIncome => _lastIncome;
        public static long LastExpense => _lastExpense;
        public static int LastSwitchYear => _lastSwitchYear;
        public static int ReliefReadyYear => _reliefReadyYear;
        public static int FestivalReadyYear => _festivalReadyYear;

        /// <summary>认领（或切换到）一个王国。切换有冷却；从新国家城市仓库转入 20% 金币作为启动资金。</summary>
        public static bool Claim(Kingdom kingdom, int currentYear, out string noteKey)
        {
            noteKey = null;
            if (kingdom == null || kingdom.data == null) return false;
            if (UnrestConfig.Instance == null || !UnrestConfig.Instance.NationPlayEnabled) return false;
            // 【B3 修复】冷却按"上次认领年份"判定，与"当前是否绑定"解耦：
            //   用 long 差值避免 currentYear - int.MinValue 的 int 溢出（未认领过时 _lastSwitchYear == int.MinValue）。
            if (_hasEverClaimed && (long)currentYear - _lastSwitchYear < SwitchCooldownYears) return false;

            long newId = kingdom.data.id;
            if (newId == _nationKingdomId) return false;

            long oldId = _nationKingdomId;   // 【1-A】换国搬账需要旧国 id（下面立刻会被覆盖）
            // 旧国家解绑（保留金库余额——钱随大臣走，认领新国家时作为启动资金的一部分带入）。
            // 【1-A】W1 时代"钱随大臣走"靠一个全局字段就够了；W2 是**每国一本账**，
            //   所以必须显式搬账（旧国 Withdraw 全额 → 新国 Deposit），否则换国就等于把国库丢在旧国。
            _nationKingdomId = newId;
            _nationName = GameHelpers.SafeKingdomName(kingdom);
            _lastSwitchYear = currentYear;
            _hasEverClaimed = true;   // 【B3 修复】冷却基准点：认领过就受冷却约束，退出扮演也不清
            _slots.Clear();
            _reliefReadyYear = currentYear; // 换国后法令冷却重新起算
            _festivalReadyYear = currentYear;

            // 启动资金：城市仓库金币 20% + 开国拨款（从居民财富征 0.5%）——
            // 城市仓库往往为空（金币主要在居民口袋），只抽仓库会出现金库 0 动不了的局面。
            long start = 0;
            var cities = SnapshotCities(kingdom, _cityPool);
            for (int i = 0; i < cities.Count; i++)
            {
                var c = cities[i];
                if (c == null) continue;
                try
                {
                    long gold = c.getResourcesAmount("gold");
                    long take = gold * 20 / 100;
                    if (take > 0)
                    {
                        c.takeResource("gold", (int)System.Math.Min(take, int.MaxValue));
                        start += take;
                    }
                }
                catch (System.Exception) { }
            }
            // 开国拨款：人口×人均×0.5%（从居民征收，守恒；无居民可征则为 0）
            var stats0 = NationStats();
            long grant = (long)(System.Math.Max(1, stats0?.ActorCount ?? 0) * System.Math.Max(0f, stats0?.AvgWealth ?? 0f) * 0.005f);
            start += CollectFromResidents(kingdom, grant);

            // 【1-A】换国搬账：把旧国国库余额搬到新国（真转账，W2→W2，守恒）。
            //   副作用（已知并接受）：旧国账上会多一笔 Outflow，可能让 AI 旧国当年
            //   `NationDebt.RunKingdom` 的"本期用钱"变大而多发一点国债 —— 换国是低频玩家动作，可接受。
            //   ⚠️ 兼容模式**不搬**：那时玩家的钱在帝盒国库（`AddTreasury` 会桥接过去），
            //   而 W2 在 compat 下不参与年度结算（EconRework 阶段被 SkipInCompat 跳过），
            //   去动 W2 只会搬一笔"本不该存在"的钱。
            long carried = 0L;
            if (UseKingdomWallet() && !Compat.CompatMode.Active && oldId != 0L && oldId != newId)
            {
                var oldKingdom = GameHelpers.FindKingdom(oldId);
                if (oldKingdom != null)
                {
                    long oldBalance = KingdomTreasury.Get(oldKingdom);
                    if (oldBalance > 0L)
                        carried = KingdomTreasury.Withdraw(oldKingdom, oldBalance, FlowKind.Salary, "nation_switch_carry");
                }
            }

            // 【1-A】唯一入账入口：经济重构开启 → 落 W2 新国金库（真入账，走 MoneyFlow）；关闭 → 旧钱包。
            AddTreasury(start + carried);

            long balanceAfterClaim = Treasury;   // 读权威钱包（不再直接读 _treasury）
            // 【2026-11-30 用户要求】开始扮演后把时间流速切到 2 速
            try
            {
                if (string.IsNullOrEmpty(_speedBeforeClaim))
                    _speedBeforeClaim = Config.time_scale_asset != null ? Config.time_scale_asset.id : "x1";
                Config.setWorldSpeed("x2", false);
            }
            catch (System.Exception) { }

            EventStreamService.Record(EventStreamService.TypeNationClaim, _nationName, balanceAfterClaim > int.MaxValue ? int.MaxValue : (int)balanceAfterClaim);
            GameHelpers.NotifyLocalized("toast_nation_claim", _nationName, FormatGold(balanceAfterClaim));
            AddRecord(currentYear, "nation_claim", start); // 记录实际转入的启动资金
            noteKey = "nation_claim";
            return true;
        }

        /// <summary>国家灭亡/世界失效/退出扮演时自动解绑。
        /// 【1-A】W2 是**国家那本账**：解绑**不动**它（钱留在该王国里，之后重新认领同一国会再看到），
        /// 只清旧钱包 <see cref="_treasury"/>（防止老档遗留值在总开关被关掉后突然复活）。
        /// 对玩家视角而言 `Treasury` 仍恒 0，所以 locale `cabinet_leave_hint`「退出后金库清零」不改也说得通；
        /// 但"这笔钱被销毁"已不成立 —— 若文案想强调"钱留国中"，属 1-C/1-D 的范围。</summary>
        public static void Unbind(string reasonKey)
        {
            if (_nationKingdomId == 0) return;
            string name = _nationName;
            _nationKingdomId = 0;
            _nationName = null;
            _slots.Clear();
            _cityBuildings.Clear();
            _buildReadyYear.Clear();
            _treasury = 0;
            _lastIncome = 0;
            _lastExpense = 0;
            // 【2026-11-30】退出扮演时还原认领前的时间流速
            try
            {
                if (!string.IsNullOrEmpty(_speedBeforeClaim)) Config.setWorldSpeed(_speedBeforeClaim, false);
                _speedBeforeClaim = null;
            }
            catch (System.Exception) { }

            GameHelpers.NotifyLocalized(reasonKey, name);
        }

        /// <summary>世界重置/换地图时全量清空。</summary>
        public static void Reset()
        {
            _nationKingdomId = 0;
            _nationName = null;
            _lastSwitchYear = int.MinValue;
            _hasEverClaimed = false;   // 【B3 修复】新世界/热重载才重置"曾认领过"标记（Unbind 不清）
            _treasury = 0;
            _lastIncome = 0;
            _lastExpense = 0;
            _slots.Clear();
            _cityBuildings.Clear();
            _buildReadyYear.Clear();
            _reliefReadyYear = int.MinValue;
            _festivalReadyYear = int.MinValue;
            _recordHead = 0;
            _recordCount = 0;
            for (int i = 0; i < RecordCapacity; i++) _records[i] = null;
            _nativeBuildId = null;
            _nativeBuildName = null;
            NationDiplomacy.Reset();
        }

        // ===== 持续政策 =====

        /// <summary>当前槽位占用（UI 显示 N/M）。</summary>
        public static int SlotCount => _slots.Count;

        /// <summary>查询某政策是否启用（返回槽位档位；未启用返回 -1）。</summary>
        public static int GetPolicyTier(PolicyKind kind)
        {
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].Kind == kind) return _slots[i].Tier;
            return -1;
        }

        /// <summary>只读槽位快照（UI 用；返回内部引用列表，仅主线程 UI 调用）。</summary>



        /// <summary>启用（或改档）持续政策：占一个槽位；改档按改制约收费（一档年费）。</summary>
        public static bool EnablePolicy(PolicyKind kind, int tier, int currentYear)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.NationPlayEnabled || _nationKingdomId == 0) return false;
            if (tier < 0 || tier >= TierCount) return false;
            if (AnnualPipeline.IsSettling) return false; // 结算期禁止操作（防并发污染周期状态）

            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].Kind != kind) continue;
                if (_slots[i].Tier == tier) return false; // 原档重复启用
                // 改档：付一档年费作改制约
                long reformFee = (long)PolicyAnnualCost(kind, _slots[i].Tier);
                if (!TryPay(reformFee)) { GameHelpers.NotifyLocalized("toast_nation_poor_treasury"); return false; }
                _slots[i].Tier = tier;
                _slots[i].TotalSpent += reformFee;
                ApplyPolicySideState(kind, tier);
                EventStreamService.Record(EventStreamService.TypeNationPolicy, _nationName, tier + 1);
                GameHelpers.NotifyLocalized("toast_nation_policy_on", PolicyName(kind), _nationName, tier + 1);
                return true;
            }

            if (_slots.Count >= cfg.PolicySlots) { GameHelpers.NotifyLocalized("toast_nation_no_slot", cfg.PolicySlots); return false; }

            // 新启用：预扣首年年费
            long firstYear = (long)PolicyAnnualCost(kind, tier);
            if (firstYear > 0 && !TryPay(firstYear)) { GameHelpers.NotifyLocalized("toast_nation_poor_treasury"); return false; }
            _slots.Add(new PolicySlot { Kind = kind, Tier = tier, StartYear = currentYear, TotalSpent = firstYear });
            ApplyPolicySideState(kind, tier);
            AddRecord(currentYear, PolicyKey(kind), firstYear);
            EventStreamService.Record(EventStreamService.TypeNationPolicy, _nationName, tier + 1);
            GameHelpers.NotifyLocalized("toast_nation_policy_on", PolicyName(kind), _nationName, tier + 1);
            return true;
        }

        /// <summary>取消政策（免费，特质随之移除）。</summary>
        public static bool DisablePolicy(PolicyKind kind)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].Kind != kind) continue;
                _slots.RemoveAt(i);
                RemovePolicySideState(kind);
                EventStreamService.Record(EventStreamService.TypeNationPolicy, _nationName, 0);
                GameHelpers.NotifyLocalized("toast_nation_policy_off", PolicyName(kind), _nationName);
                return true;
            }
            return false;
        }

        public static string PolicyKey(PolicyKind kind)
        {
            switch (kind)
            {
                case PolicyKind.TaxCut: return "nation_policy_taxcut";
                case PolicyKind.TaxUp: return "nation_policy_taxup";
                case PolicyKind.PoorRelief: return "nation_policy_poorrelief";
                case PolicyKind.Propaganda: return "nation_policy_propaganda";
                case PolicyKind.TradePact: return "nation_policy_tradepact";
                default: return "nation_policy_tariff";
            }
        }

        public static string PolicyName(PolicyKind kind)
        {
            return Services.LocalizationService.Get(PolicyKey(kind));
        }

        /// <summary>政策年费（档位基准；收入型政策返回的是收入基准，由调用方按方向处理）。</summary>
        public static float PolicyAnnualCost(PolicyKind kind, int tier)
        {
            float mult = TierMult(tier);
            var stats = NationStats();
            float gdp = stats?.GDP ?? 0f;
            float pop = stats?.ActorCount ?? 0;
            float avg = stats?.AvgWealth ?? 0f;
            switch (kind)
            {
                case PolicyKind.TaxCut: return gdp * 0.005f * mult;
                case PolicyKind.TaxUp: return gdp * 0.005f * mult;    // 收入
                case PolicyKind.PoorRelief: return pop * avg * 0.001f * mult;
                case PolicyKind.Propaganda: return pop * 0.02f * mult;
                case PolicyKind.TradePact: return gdp * 0.003f * mult;
                default: return gdp * 0.004f * mult;                   // 关税：收入
            }
        }

        // ===== 信任门控（gate-hooks · docs/royal-trust-design.md §4）=====
        // 分工边界：本块**只给查询与钳制**，不画 UI、也不改信任值。
        // 税率滑条的"量程 + 禁用态"与律条的"实际扣款额"都从这里取，
        // 这样全模组只有一处上限口径 —— 不会出现"上限 15% 但按钮还能点 / 提示 300 实扣 450"的自相矛盾。

        /// <summary>税率量程的硬上限（经济口径 50%）。UI 里原来的 <c>Mathf.Clamp(..., 0f, 0.5f)</c> 就是它。</summary>
        internal const float TaxRateCeiling = 0.5f;

        /// <summary>
        /// 本档允许的最高税率 = min(<see cref="TaxRateCeiling"/>, 信任档上限)，0~1 比例。
        /// 总开关关闭 / 信任线未启用 → 0.5（= 完全旧行为）。
        /// 注意疑相档：<c>TrustEngine.CanRaiseTax</c> 返回 false，但 out 里仍是 0.15 ——
        /// 这里只取"上限"，"根本不许加"由 <c>TaxHikeAllowed</c> 单独表达，两件事不能压成一个数
        /// （否则要么量程错、要么按钮态错）。
        /// </summary>
        internal static float TaxRateCap()
        {
            float cap = TaxRateCeiling;
            try
            {
                float trustCap;
                Core.Trust.TrustEngine.CanRaiseTax(out trustCap);
                if (trustCap > 0f && trustCap < cap) cap = trustCap;
            }
            catch (System.Exception) { }            // 门控自己出错 ⇒ 退回经济口径：不能让滑条凭空锁死
            return cap;
        }

        /// <summary>是否允许"加税"动作（疑相档 false；总开关关闭恒 true）。</summary>
        internal static bool TaxHikeAllowed
        {
            get
            {
                try
                {
                    float ignored;
                    return Core.Trust.TrustEngine.CanRaiseTax(out ignored);
                }
                catch (System.Exception) { return true; }   // fail-open：查询失败也要让玩家能调税
            }
        }

        /// <summary>
        /// 税率的**唯一钳制口径**。UI 的 AdjustNationTax / AdjustCityTax 应改一行：
        /// <c>next = NationEngine.ClampTaxRate(cur, cur + delta)</c>，替换原来的
        /// <c>Mathf.Clamp(cur + delta, 0f, 0.5f)</c> —— 新上限就是 min(0.5f, 档位上限)。
        ///
        /// 为什么还要比较 <paramref name="current"/>：疑相档"不许加税"必须是按钮禁用之外的**第二道闸**，
        /// UI 万一漏了禁用，引擎侧也不让税率偷跑（只许降不许升）。
        ///
        /// 没有"只钳上限"的单参重载是故意的：<c>CityEconomy.ClampTaxRate(float)</c> 已经存在
        /// （那是逐城滑条的 [0, 0.6] 量程帽），同名同签名分居两类极易接错线 —— 需要量程请直接读
        /// <see cref="TaxRateCap"/>（调用方若某一侧量程更窄，自己再取一次 min）。
        /// </summary>
        internal static float ClampTaxRate(float current, float desired)
        {
            float cap = TaxRateCap();
            float next = desired;
            if (next < 0f) next = 0f;
            else if (next > cap) next = cap;
            if (!TaxHikeAllowed && next > current) next = current > 0f ? current : 0f;
            return next;
        }

        /// <summary>
        /// 律条（成文法）颁布费用 = LawEngine 基准 300 金 × 信任倍率（信任 &lt; 40 时 ×1.5，设计稿 §4）。
        ///
        /// 为什么放在 NationEngine 而不是 LawEngine：加价必须落在**实际扣款额**上，
        /// 而 <c>LawEngine.Enact</c> 是"扣款 + 生效"一体的，且 LawEngine 不在本线可改范围（分工边界）。
        /// 所以这里先给出唯一权威算法，后续 LawEngine 侧只需改两行：
        ///   ① 扣款：<c>TrySpend(EnactCost, "law_enact")</c> → <c>TrySpend(NationEngine.LawEnactCost(), "law_enact")</c>；
        ///   ② 失败提示：提示串里的 <c>EnactCost</c> 也换成它（否则"需 300 金"与实际扣 450 不一致）。
        /// 基准直接读 <c>LawEngine.EnactCost</c>（const，编译期内联）：不复制魔法数字，两边就不会漂移。
        /// </summary>
        internal static long LawEnactCost()
        {
            long baseCost = Core.Nation.LawEngine.EnactCost;
            try
            {
                float mul = Core.Trust.TrustGate.LawCostMultiplier;   // 1.0 正常 / 1.5 需国王批准
                if (mul <= 0f) return baseCost;
                long cost = (long)System.Math.Round(baseCost * (double)mul, System.MidpointRounding.AwayFromZero);
                return cost < baseCost ? baseCost : cost;             // 加价只向上取，绝不低于基准
            }
            catch (System.Exception) { return baseCost; }
        }

        /// <summary>政策的世界侧状态（王国税率特质）。启用时施加，取消/清空时移除。</summary>
        private static void ApplyPolicySideState(PolicyKind kind, int tier)
        {
            if (!TaxTraitsWritable()) return;   // 兼容模式：政策照切，但不往原版王国挂税率特质
            var k = GameHelpers.FindKingdom(_nationKingdomId);
            if (k == null) return;
            if (kind == PolicyKind.TaxCut) SetTaxTrait(k, "tax_rate_local_low", true);
            else if (kind == PolicyKind.TaxUp) SetTaxTrait(k, "tax_rate_local_high", true);
        }

        private static void RemovePolicySideState(PolicyKind kind)
        {
            if (!TaxTraitsWritable()) return;   // 兼容模式：也不撤（别去动帝盒自己挂的那两个税率特质）
            var k = GameHelpers.FindKingdom(_nationKingdomId);
            if (k == null) return;
            if (kind == PolicyKind.TaxCut) SetTaxTrait(k, "tax_rate_local_low", false);
            else if (kind == PolicyKind.TaxUp) SetTaxTrait(k, "tax_rate_local_high", false);
        }

        /// <summary>
        /// 【兼容模式 · 帝盒 · 政策侧让位】原版税率特质（<c>tax_rate_local_low</c> / <c>tax_rate_local_high</c>）
        /// 在兼容模式下**不再由我们写** —— 帝盒用自己的税率体系，我们挂上去只会互相打架。
        /// 政策本身仍可切换（扮演层保留，政策槽位/年费/记录照旧），只是不再往原版王国挂或撤这两个特质。
        /// 撤销也要停：帝盒可能正靠这两个特质表达它自己的税率，我们去撤等于替他做决定。
        /// </summary>
        private static bool TaxTraitsWritable()
        {
            return !Compat.CompatMode.Active;
        }

        /// <summary>幂等开关王国税率特质（与经济周期调制器的特质通道一致）。</summary>
        private static void SetTaxTrait(Kingdom k, string traitId, bool add)
        {
            try
            {
                if (add) { if (!k.hasTrait(traitId)) k.addTrait(traitId, true); }
                else { if (k.hasTrait(traitId)) k.removeTrait(traitId); }
            }
            catch (System.Exception) { }
        }

        // ===== 一次性法令 =====

        /// <summary>紧急救济：大额转移给最穷 20% 国民（守恒），冷却 5 年。</summary>
        public static bool TryEmergencyRelief(int currentYear)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.NationPlayEnabled || _nationKingdomId == 0) return false;
            if (AnnualPipeline.IsSettling) return false;
            if (currentYear < _reliefReadyYear) { GameHelpers.NotifyLocalized("toast_nation_cooldown"); return false; }
            var stats = NationStats();
            var kingdom = GameHelpers.FindKingdom(_nationKingdomId);
            if (stats == null || kingdom == null || kingdom.units == null) return false;

            long cost = (long)(stats.ActorCount * stats.AvgWealth * 0.02f);
            if (cost <= 0) return false;
            if (!TryPay(cost)) { GameHelpers.NotifyLocalized("toast_nation_poor_treasury"); return false; }

            // 最穷 20%（按财富升序取前 20%）
            var units = SnapshotActors(kingdom, _actorPool);
            if (units.Count == 0) { AddTreasury(cost); return false; } // 无国民可领，退回金库（【1-A】唯一入口）
            var poor = _poorPool;
            poor.Clear();
            for (int i = 0; i < units.Count; i++)
            {
                float w;
                if (GameHelpers.TryGetWealth(units[i], out w)) poor.Add(units[i]);
            }
            poor.Sort((a, b) => WealthOf(a).CompareTo(WealthOf(b)));
            int count = System.Math.Max(1, poor.Count * 20 / 100);
            long per = cost / count;
            long given = 0;
            for (int i = 0; i < count && i < poor.Count; i++)
            {
                long share = per + (i == 0 ? cost - per * count : 0); // 余数补第一个，精确守恒
                if (share > 0) { GameHelpers.AddPositiveMoney(poor[i], share); given += share; }
            }
            if (given < cost) AddTreasury(cost - given); // 未能发出部分退回金库（【1-A】唯一入口）

            _reliefReadyYear = currentYear + ReliefCooldownYears;
            AddRecord(currentYear, "nation_decree_relief", given);
            EventStreamService.Record(EventStreamService.TypeNationRelief, _nationName, given > int.MaxValue ? int.MaxValue : (int)given);
            GameHelpers.NotifyLocalized("toast_nation_relief", _nationName, FormatGold(given));
            return true;
        }

        /// <summary>国庆庆典：清除本国动荡特质与积累 + 庆典消耗与红包，冷却 3 年。</summary>
        public static bool TryFestival(int currentYear)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.NationPlayEnabled || _nationKingdomId == 0) return false;
            if (AnnualPipeline.IsSettling) return false;
            if (currentYear < _festivalReadyYear) { GameHelpers.NotifyLocalized("toast_nation_cooldown"); return false; }
            var kingdom = GameHelpers.FindKingdom(_nationKingdomId);
            if (kingdom == null) return false;
            var stats = NationStats();

            long cost = (long)(System.Math.Max(1, stats?.ActorCount ?? 0) * 0.5f);
            if (!TryPay(cost)) { GameHelpers.NotifyLocalized("toast_nation_poor_treasury"); return false; }

            // 资金去向：50% 庆典消耗回流城市仓库（消费真实入账），50% 红包均分国民
            long toCities = cost / 2;
            var cities = SnapshotCities(kingdom, _cityPool);
            long deposited = 0;
            for (int i = 0; i < cities.Count && toCities - deposited > 0; i++)
            {
                long give = (toCities - deposited) / (cities.Count - i) + ((toCities - deposited) % (cities.Count - i) == 0 ? 0 : 1);
                if (give <= 0) break;
                try { if (!Compat.CompatMode.Active) cities[i].addResourcesToRandomStockpile("gold", (int)System.Math.Min(give, int.MaxValue)); deposited += give; }
                catch (System.Exception) { }
            }
            long gifts = cost - deposited;
            var units = SnapshotActors(kingdom, _actorPool);
            if (units.Count > 0)
            {
                long per = gifts / units.Count;
                long given = 0;
                for (int i = 0; i < units.Count; i++)
                {
                    long share = per + (i == 0 ? gifts - per * units.Count : 0);
                    if (share > 0) { GameHelpers.AddPositiveMoney(units[i], share); given += share; }
                }
                if (given < gifts)
                {
                    // 未能发出部分回流城市仓库（守恒兜底）
                    if (cities.Count > 0)
                        try { if (!Compat.CompatMode.Active) cities[0].addResourcesToRandomStockpile("gold", (int)System.Math.Min(gifts - given, int.MaxValue)); } catch (System.Exception) { }
                }
            }
            else
            {
                if (cities.Count > 0)
                    try { if (!Compat.CompatMode.Active) cities[0].addResourcesToRandomStockpile("gold", (int)System.Math.Min(gifts, int.MaxValue)); } catch (System.Exception) { }
            }

            if (UnrestEngine.TryFestivalClear(kingdom))
            {
                // 动荡已清除（含特质）；若在暴动战争中则不强制停战（战争由收复战争机制管理）
            }

            _festivalReadyYear = currentYear + FestivalCooldownYears;
            AddRecord(currentYear, "nation_decree_festival", cost);
            EventStreamService.Record(EventStreamService.TypeNationFestival, _nationName, cost > int.MaxValue ? int.MaxValue : (int)cost);
            GameHelpers.NotifyLocalized("toast_nation_festival", _nationName, FormatGold(cost));
            return true;
        }

        // ===== 世界建筑 =====

        /// <summary>市场建筑记录查询（v1.3.0 改义：每座市场使该国居民税基 +10%，仅主线程年度税负路径使用）。</summary>
        public static bool IsMarketCity(long cityId) { return _nationKingdomId != 0 && _cityBuildings.TryGetValue(cityId, out int k) && k == (int)BuildingKind.Market; }
        public static bool IsGranaryCity(long cityId) { return _nationKingdomId != 0 && _cityBuildings.TryGetValue(cityId, out int k) && k == (int)BuildingKind.Granary; }

        /// <summary>兴建建筑（本国城市，同类每城一座，按城市 10 年冷却）。</summary>
        public static bool TryBuild(Kingdom kingdom, City city, BuildingKind kind, int currentYear)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.NationPlayEnabled || _nationKingdomId == 0) return false;
            if (AnnualPipeline.IsSettling) return false;
            if (kingdom == null || city == null || kingdom.data == null) return false;
            if (kingdom.data.id != _nationKingdomId) return false;
            long cityId;
            try { cityId = city.id; } catch (System.Exception) { return false; }
            if (_cityBuildings.ContainsKey(cityId)) { GameHelpers.NotifyLocalized("toast_nation_built_already"); return false; }
            int ready;
            if (_buildReadyYear.TryGetValue(cityId, out ready) && currentYear < ready) { GameHelpers.NotifyLocalized("toast_nation_cooldown"); return false; }

            var stats = NationStats();
            float avg = stats?.AvgWealth ?? 0f;
            // 城市人口估算：王国人口 / 城市数（City 无公开人口读取，改用均值口径，费用仍随规模缩放）
            var cities0 = SnapshotCities(kingdom, _cityPool);
            int pop = cities0.Count > 0 ? System.Math.Max(1, (stats?.ActorCount ?? 0) / cities0.Count) : 1;

            // 【B5 修复】资产解析提到扣费**之前**：原版缺该建筑资产时（粮仓恒缺，见 ResolveGranaryAsset）
            //   直接 fail-closed 返回，不再"先扣钱再退回"——净额虽为 0，但会让金库数字闪一下，
            //   也绕过了 TryPay 的"余额不足"判定（钱不够时先报错的是资产缺失，误导玩家）。
            var asset = ResolveBuildingAsset(kind);
            if (asset == null)
            {
                GameHelpers.NotifyLocalized("toast_nation_build_unavailable");
                return false;
            }

            long cost = (long)(System.Math.Max(1, pop) * System.Math.Max(1f, avg) * (kind == BuildingKind.Market ? 1.5f : 1.2f));
            if (!TryPay(cost)) { GameHelpers.NotifyLocalized("toast_nation_poor_treasury"); return false; }

            var building = PlaceBuilding(city, asset, kingdom);
            if (building == null)
            {
                AddTreasury(cost); // 工程失败退回（资金不消失；【1-A】唯一入口）
                GameHelpers.NotifyLocalized("toast_nation_build_failed");
                return false;
            }

            _cityBuildings[cityId] = (int)kind;
            _buildReadyYear[cityId] = currentYear + BuildCooldownYears;
            AddRecord(currentYear, kind == BuildingKind.Market ? "nation_build_market" : "nation_build_granary", cost);
            EventStreamService.Record(EventStreamService.TypeNationBuild, _nationName, cost > int.MaxValue ? int.MaxValue : (int)cost);
            GameHelpers.NotifyLocalized("toast_nation_built", _nationName, FormatGold(cost));
            return true;
        }

        /// <summary>灾害/战争掠夺摧毁建筑（无赔偿——风险真实）。返回是否摧毁了东西。</summary>
        public static bool DestroyCityBuildings(long cityId, string reasonKey)
        {
            if (_cityBuildings.Remove(cityId))
            {
                GameHelpers.NotifyLocalized(reasonKey, _nationName);
                return true;
            }
            return false;
        }

        /// <summary>战争掠夺后：摧毁该王国全部建筑（掠夺者不给赔偿）。</summary>
        public static void OnKingdomPlundered(long kingdomId)
        {
            if (_nationKingdomId == 0 || kingdomId != _nationKingdomId) return;
            var k = GameHelpers.FindKingdom(kingdomId);
            if (k == null) return;
            var cities = SnapshotCities(k, _cityPool);
            var ids = _plunderedIds;
            ids.Clear();
            for (int i = 0; i < cities.Count; i++)
            {
                try { ids.Add(cities[i].id); } catch (System.Exception) { }
            }
            for (int i = 0; i < ids.Count; i++) DestroyCityBuildings(ids[i], "toast_nation_destroyed_war");
        }

        private static readonly List<long> _plunderedIds = new List<long>(16);

        // ===== 【B5 修复】原版真实建筑 id 清单（裸 id "market"/"granary" 在原版**不存在**）=====
        // 取证方法：把反编译 `decomp\base\BuildingLibrary.cs` 全部 187 个 clone("id", "模板") 首参列出来核对。
        //   · 市场类真实 id 只有 4 个（按种族分），type 都是 "type_market"：
        //       market_human(:1397) / market_orc(:1606) / market_elf(:1722) / market_dwarf(:1837)
        //   · **本体没有任何粮仓/仓廪类建筑**：187 个 id 里没有 granary / warehouse / silo / barn / depot；
        //     20 个 t.type 值里没有 type_granary（只有 type_stockpile 这一类存储语义）；
        //     唯一的存储类真实资产是 stockpile / stockpile_fireproof / stockpile_acidproof
        //     （BuildingLibrary.cs:858/875/877，is_stockpile=true、storage=true），
        //     而那是**原版每城自动生成的资源堆场**，不是可建的粮仓。
        private static readonly string[] MarketIdCandidates =
        {
            "market_human",   // 人类最常见，优先
            "market_orc",
            "market_elf",
            "market_dwarf",
        };

        /// <summary>市场 id 前缀：已知 4 个 id 都命中，作为"原版改名/加种族"时的兜底扫描条件。</summary>
        private const string MarketIdPrefix = "market";

        private static bool _marketUnavailableLogged;
        private static bool _granaryUnavailableLogged;

        /// <summary>市场类建筑是否可用（供 UI/诊断判断按钮该不该亮；不改任何行为）。</summary>
        public static bool MarketBuildAvailable { get { return ResolveBuildingAsset(BuildingKind.Market) != null; } }

        /// <summary>【B5】仓廪类建筑是否可用：本体无该资产 ⇒ 恒 false（fail-closed）。</summary>
        public static bool GranaryBuildAvailable { get { return ResolveBuildingAsset(BuildingKind.Granary) != null; } }

        private static BuildingAsset ResolveBuildingAsset(BuildingKind kind)
        {
            return kind == BuildingKind.Market ? ResolveMarketAsset() : ResolveGranaryAsset();
        }

        /// <summary>按 id 取建筑资产：先用 <c>has</c> 判存在再取，避免 <c>get</c> 把不存在的 id 记进原版 _not_found 集合。</summary>
        private static BuildingAsset GetBuildingAssetOrNull(string assetId)
        {
            if (string.IsNullOrEmpty(assetId)) return null;
            try
            {
                var lib = AssetManager.buildings;
                if (lib == null) return null;
                return lib.has(assetId) ? lib.get(assetId) : null;
            }
            catch (System.Exception) { return null; }
        }

        /// <summary>市场：先按 4 个真实 id 命中（人类优先），再退回"按前缀扫描全表"兜底。</summary>
        private static BuildingAsset ResolveMarketAsset()
        {
            for (int i = 0; i < MarketIdCandidates.Length; i++)
            {
                var known = GetBuildingAssetOrNull(MarketIdCandidates[i]);
                if (known != null) return known;
            }
            try
            {
                var lib = AssetManager.buildings;
                var list = lib != null ? lib.list : null;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var a = list[i];
                        if (a == null || string.IsNullOrEmpty(a.id)) continue;
                        if (a.id.StartsWith(MarketIdPrefix, System.StringComparison.Ordinal)) return a;
                    }
                }
            }
            catch (System.Exception) { }

            if (!_marketUnavailableLogged)
            {
                _marketUnavailableLogged = true;
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 兴建建筑：AssetManager.buildings 里找不到任何 market* 资产"
                    + "（期望 market_human/orc/elf/dwarf），「市场」一项 fail-closed：建不了、费用全额退回。");
            }
            return null;
        }

        /// <summary>【B5】仓廪：本体没有粮仓类建筑 ⇒ 恒 null（fail-closed），只打一条一次性说明。
        /// 刻意**不**退回 stockpile：那是原版每城自动生成的资源堆场，手动再放一个会与原版仓储逻辑重叠，
        /// 也与 <see cref="GranaryLossFactor"/>（灾害财富蒸发 ×0.7）的语义不符。</summary>
        private static BuildingAsset ResolveGranaryAsset()
        {
            if (!_granaryUnavailableLogged)
            {
                _granaryUnavailableLogged = true;
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 兴建建筑：原版没有粮仓/仓廪类建筑资产"
                    + "（BuildingLibrary 的 187 个 clone id 里无 granary/warehouse/silo/barn/depot，"
                    + "20 个 t.type 里无 type_granary）⇒「粮仓」一项 fail-closed：一律返回不可建、费用全额退回，"
                    + "粮仓减损系数（GranaryLossFactor）因此不会生效。"
                    + "最接近的存储类真实资产是 stockpile / stockpile_fireproof / stockpile_acidproof"
                    + "（type_stockpile，原版每城自动生成），如需启用请人工决定是否复用。");
            }
            return null;
        }

        /// <summary>在城市地块放置建筑：统一走 GameHelpers.PlaceNativeBuilding（真实 5 参签名）。</summary>
        private static Building PlaceBuilding(City city, BuildingAsset asset, Kingdom kingdom)
        {
            try
            {
                WorldTile tile = city.getTile(false);
                if (tile == null) return null;
                return GameHelpers.PlaceNativeBuilding(asset, tile, kingdom);
            }
            catch (System.Exception) { return null; }
        }

        // ===== 年度管线（Banking 之后、Snapshot 之前）=====

        /// <summary>年度结算：国家存续校验 → 金库税负收入 → 持续政策扣费/收入与效果 → 回填政绩记录。</summary>
        public static void RunAnnual(int year)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.NationPlayEnabled) return;
            if (_nationKingdomId == 0) return;

            // 1. 国家存续校验（灭亡自动解绑）
            var kingdom = GameHelpers.FindKingdom(_nationKingdomId);
            if (kingdom == null)
            {
                Unbind("toast_nation_unbind");
                return;
            }

            long income = 0;
            long expense = 0;
            var stats = NationStats();

            // 2. 金库税负 = 城市仓库×配置比例 + 居民税（人口×人均×0.1%）；
            //    总上限 = 人口×人均×0.1（居民税保证城市仓库为空时国库仍有收入）
            var cities = SnapshotCities(kingdom, _cityPool);
            long ratio = System.Math.Max(1, System.Math.Min(20, cfg.TreasuryIncomeRatio));
            long cap = (long)((stats?.ActorCount ?? 0) * (stats?.AvgWealth ?? 0f) * 0.1f);
            for (int i = 0; i < cities.Count; i++)
            {
                var c = cities[i];
                if (c == null) continue;
                try
                {
                    long gold = c.getResourcesAmount("gold");
                    long take = gold * ratio / 100;
                    if (cap > 0 && income + take > cap) take = cap - income;
                    if (take <= 0) continue;
                    // 【兼容模式 H · 2026-10-23】城库「金库税负」= 我们的机制从城市仓库**真扣金币**
                    //   （这是第 4 处直写城库；380-415 那 3 处 P1 已让位，这处漏了）⇒ 兼容模式下不扣。
                    if (!Compat.CompatMode.Active) c.takeResource("gold", (int)System.Math.Min(take, int.MaxValue));
                    income += take;
                }
                catch (System.Exception) { }
            }
            // 居民税：人口×人均×0.1%（受总上限约束；仓库已征满则居民税为 0）。
            // 铸币政策：居民税 +8%/档；市场建筑：每座居民税基 +10%（v1.3.0 改义）
            int mintTier = GetPolicyTier(PolicyKind.TradePact);
            float residentMult = 1f + (mintTier >= 0 ? 0.08f * (mintTier + 1) : 0f);
            int marketCount = 0;
            foreach (var kv in _cityBuildings)
                if (kv.Value == (int)BuildingKind.Market) marketCount++;
            residentMult += MarketTaxBaseBonus * marketCount;
            long residentTarget = (long)((stats?.ActorCount ?? 0) * (stats?.AvgWealth ?? 0f) * 0.001f * residentMult);
            long remaining = cap > 0 ? System.Math.Max(0, cap - income) : residentTarget;
            long residentIncome = CollectFromResidents(kingdom, System.Math.Min(residentTarget, remaining));
            income += residentIncome;
            // 【兼容模式 H】金库余额也不许入账：否则上面「没真扣」的收入会变成我们自己的可用余额，
            //   玩家侧国家操作（扶贫/庆典/政策）一旦 TryPay 通过就会给国民**凭空造钱**。
            // 【1-A】唯一入账入口：compat 桥接（→帝盒国库）/ W2 王国金库 / 总开关关闭时的旧钱包，都在 AddTreasury 里选，
            //   调用点不再自己判断 CompatMode（这也是"W1 出账/入账只走一个入口"的落点）。
            AddTreasury(income);

            // 3. 持续政策：扣费/收税 + 效果
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                var slot = _slots[i];
                float costF = PolicyAnnualCost(slot.Kind, slot.Tier);
                if (slot.Kind == PolicyKind.TaxUp)
                {
                    // 加税充实：从本国居民征收（真实转移，守恒）
                    long target = (long)costF;
                    long collected = CollectFromResidents(kingdom, target);
                    income += collected;
                    AddTreasury(collected);            // 【1-A】唯一入账入口（原 _treasury += collected）
                    slot.TotalSpent -= collected;
                    continue;
                }
                if (slot.Kind == PolicyKind.Tariff)
                {
                    // 专卖：从本国居民征收消费税进金库（真实转移，守恒；v1.3.0 改义自关税）
                    long target = (long)costF;
                    long collected = CollectFromResidents(kingdom, target);
                    income += collected;
                    AddTreasury(collected);            // 【1-A】唯一入账入口（原 _treasury += collected）
                    slot.TotalSpent -= collected;
                    continue;
                }

                long fee = (long)costF;
                if (fee > 0 && !TryPay(fee))
                {
                    // 金库不足：政策自动暂停（横幅通知），不取消槽位（余额够时下年自动恢复）
                    GameHelpers.NotifyLocalized("toast_nation_policy_suspended", PolicyName(slot.Kind));
                    RemovePolicySideState(slot.Kind);
                    continue;
                }
                expense += fee;
                slot.TotalSpent += fee;

                // 【B4 修复】扣费成功即**补挂世界侧状态**（税率特质）。
                //   上面暂停分支用 RemovePolicySideState 撤掉了 trait，但把 trait 挂回去的
                //   ApplyPolicySideState 原先只在 EnablePolicy 里调 —— 于是"暂停 → 金库回血 → 继续扣年费"
                //   之后效果永久失效（UI 仍显示已启用）。这里每年扣费成功后幂等重挂一次（内部 hasTrait 判重，
                //   重复调用零副作用），扣费与效果从此同生同死。
                ApplyPolicySideState(slot.Kind, slot.Tier);

                if (slot.Kind == PolicyKind.PoorRelief && fee > 0)
                    DistributeToPoor(kingdom, fee, stats);
            }

            // 4. 回填上一年记录的"事后指标"
            for (int i = 0; i < _recordCount; i++)
            {
                var r = _records[(_recordHead - 1 - i + RecordCapacity) % RecordCapacity];
                if (r == null || r.Closed) continue;
                r.GiniAfter = stats?.GiniCoefficient ?? r.GiniBefore;
                r.AvgAfter = stats?.AvgWealth ?? r.AvgBefore;
                r.Closed = true;
            }

            // 统治者性格：贪婪/欺诈王侵蚀国库收入进国王私囊（议会制衡；诚实王分文不取）
            // 【兼容模式 H】已确认是**真金币入口**（国王私囊 addMoney）⇒ 兼容模式下抽成归零，一行都不进。
            long skim = Compat.CompatMode.Active ? 0L : RulerEngine.TreasurySkim(_nationKingdomId, income);
            if (skim > 0 && TryPay(skim))
            {
                var king = kingdom.king;
                if (king != null && king.isAlive())
                {
                    // king.addMoney 只收 int：long 钳制（与其他长金额路径同模式）
                    int skimInt = skim > int.MaxValue ? int.MaxValue : (int)skim;
                    bool added = false;
                    try { king.addMoney(skimInt); added = true; } catch (System.Exception) { }
                    if (added) AddRecord(year, "ruler_skim", skim);
                    else AddTreasury(skim);      // 【1-A】抽成失败退款走唯一入口
                }
                else
                {
                    AddTreasury(skim); // 国王不在位，退回金库（【1-A】唯一入口）
                }
            }

            // 【2026-11-30】律条修正：税制类律条按乘数调整年度收入
            // 【架构③】引擎不再直接认识 LawEngine：只问财政修正聚合器
            try { income = (long)(income * EconomyMod.Core.Nation.FiscalModifiers.TaxMul); } catch (System.Exception) { }
            _lastIncome = income;
            // 【2026-11-30】支出取"政策年费"与"金库真实出账"的较大值：
            // 后者覆盖建造/诏令/赠礼/律条等一次性支出，避免面板长期显示 -0。
            long realExpense = 0L;
            try { realExpense = EconomyMod.Core.Treasury.NationTreasury.AnnualExpense; } catch (System.Exception) { }
            _lastExpense = realExpense > expense ? realExpense : expense;
            try { EconomyMod.Core.Treasury.NationTreasury.ResetAnnualCounters(); } catch (System.Exception) { }
            // 【2026-11-30】记入年度序列，供经济页折线使用
            try { EconomyMod.Core.Nation.EconHistory.Record(year, income, expense); } catch (System.Exception) { }
            // 【W3-A 2026-11-12】商业税（BankEngine.LastCommerceTax）随银行系统整体删除，不再记这条政绩。
            NationDiplomacy.RunAnnual(year); // 双边经济协定年费（金库不足自动解除）
        }

        /// <summary>从本国居民征收金币（关税/加税口径；真实转移，上限为居民财富的 10%）。</summary>
        internal static long CollectFromResidents(Kingdom kingdom, long target)
        {
            // 【兼容模式 H】向国民真扣金币（居民税/加税/专卖）⇒ 让位给帝盒的税收体系，兼容模式下不征收。
            if (Compat.CompatMode.Active) return 0L;
            if (target <= 0 || kingdom == null || kingdom.units == null) return 0L;
            var units = SnapshotActors(kingdom, _actorPool);
            if (units.Count == 0) return 0L;
            long cap = 0;
            for (int i = 0; i < units.Count; i++)
            {
                float w;
                if (GameHelpers.TryGetWealth(units[i], out w)) cap += (long)System.Math.Max(0f, w);
            }
            cap = cap / 10; // 居民总财富 10% 上限，防止征收致贫
            long amount = System.Math.Min(target, cap);
            if (amount <= 0) return 0L;
            return GameHelpers.DeductCoins(units, amount);
        }

        /// <summary>把钱分给本国贫困线（人均×0.8）以下国民（余数补第一人，精确守恒）。</summary>
        internal static void DistributeToPoor(Kingdom kingdom, long amount, EconomyMod.Models.KingdomStats stats)
        {
            // 【兼容模式 H】扶贫发放 = 我们给国民**发真金币**（AddPositiveMoney）⇒ 兼容模式下不发放。
            // 【2026-10-24】兼容模式：入账进帝盒国库。
            // 【兼容模式 D】给国民发真金币 = 我们的机制在动钱 ⇒ 让位（帝盒有其自己的再分配）。
            if (Compat.CompatMode.Active) return;
            if (amount <= 0 || kingdom == null || kingdom.units == null) return;
            float line = (stats?.AvgWealth ?? 0f) * 0.8f;
            var units = SnapshotActors(kingdom, _actorPool);
            var poor = _poorPool;
            poor.Clear();
            for (int i = 0; i < units.Count; i++)
            {
                float w;
                if (GameHelpers.TryGetWealth(units[i], out w) && w < line) poor.Add(units[i]);
            }
            if (poor.Count == 0) return; // 无穷人可领：钱留在金库（下期再试）
            long per = amount / poor.Count;
            for (int i = 0; i < poor.Count; i++)
            {
                long share = per + (i == 0 ? amount - per * poor.Count : 0);
                if (share > 0) GameHelpers.AddPositiveMoney(poor[i], share);
            }
        }

        /// <summary>金库扣款（公开给外交模块用）；不足返回 false（不部分扣款）。
        /// 金额为负数时按**退款**处理（外交赠礼未发出部分的退回），退款是真入账、不是空操作。</summary>
        public static bool TrySpend(long amount)
        {
            // 【兼容模式 A · 2026-10-23】用户裁定：帝盒有的都让位 ⇒ 认领国的金库支出在兼容模式下停用
            //   （金库税负/政策支出/国债/专营/皇庄全部由帝盒负责，我们只做界面与叙事）。
            // 【2026-10-24】帝盒有国库 ⇒ 兼容模式改扣帝盒那本账（不再直接停）。
            // 【B2 修复】负数（退款）在兼容模式下也必须**真退回帝盒那本账**：
            //   原实现把负数塞给 TrySpendKingdomTreasury，它第一行 `pAmount <= 0 ⇒ return false`
            //   （CompatMetrics.cs:353）⇒ 赠礼失败的钱在两本账里都不见了。
            // 【兼容架构 · 2026-11-15】改走国库端口：钱在谁账上由 Integration.Treasury 决定，
            //   再接新模组只需在 Core\Integration\ 里加一个适配器，这里不再出现任何 CompatMetrics 直连。
            var _port = Core.Integration.Integration.Treasury;
            if (_port.External)
            {
                var _kk = GameHelpers.FindKingdom(NationKingdomId);
                if (_kk == null) return false;
                long _af;
                if (amount < 0L)
                {
                    long refund = NegateAmountSafe(amount);
                    return refund > 0L && _port.TryAdd(_kk, refund, out _af);
                }
                return _port.TrySpend(_kk, amount, out _af);
            }
            return TryPay(amount);
        }

        /// <summary>金库入账（**唯一入口**：公开给外交模块 / 政策 / 退款 / 启动资金用）。
        /// 【1-A】三选一在此处完成，调用点不再各自判断：
        ///   ① compat → 帝盒国库（reflect 桥）；
        ///   ② 经济重构开启 → W2 王国金库（<c>KingdomTreasury.Deposit</c>，带 FlowKind，进 MoneyFlow 流水）；
        ///   ③ 总开关关闭 / 未认领 / 国家已消失 → 旧 W1 钱包（饱和加法，不销毁钱）。</summary>
        public static void AddTreasury(long amount)
        {
            if (amount <= 0L) return;   // 只进不出（退款由调用方传正数）

            // 【兼容架构 · 2026-11-15】外部账本由端口决定：接新模组只加适配器，这里不再出现 CompatMetrics。
            var _portA = Core.Integration.Integration.Treasury;
            if (_portA.External)
            {
                var _kkA = GameHelpers.FindKingdom(NationKingdomId);
                long _afA;
                if (_kkA != null) _portA.TryAdd(_kkA, amount, out _afA);
                return;
            }

            if (!UseKingdomWallet() || _nationKingdomId == 0L)
            {
                _treasury = SaturatedAdd(_treasury, amount);   // ③ 旧钱包兜底
                return;
            }
            var kingdom = GameHelpers.FindKingdom(_nationKingdomId);
            if (kingdom == null)
            {
                // 国家已消失但绑定还没被 RunAnnual 解掉：钱不能凭空消失 ⇒ 落旧钱包（与原 W1 行为一致）
                _treasury = SaturatedAdd(_treasury, amount);
                return;
            }
            // ② W2 真入账。FlowKind.Tax = "国库税收类流入"（KingdomTreasury 默认口径也是 Tax）；
            //   不新增 FlowKind —— 新增要同步 MoneyFlow 的 3 处 switch（Record/Aggregate/AggregateWorld），留给后续。
            KingdomTreasury.Deposit(kingdom, amount, FlowKind.Tax, "nation_income");
        }

        /// <summary>金库扣款（**唯一出口**）；不足返回 false（不部分扣款）。
        /// <paramref name="amount"/> &lt; 0 = 退款（转 <see cref="AddTreasury"/> 真入账）。
        /// 【1-A】经济重构开启 → 从 W2 王国金库 Withdraw（带 FlowKind）；关闭 → 旧 W1 钱包。</summary>
        private static bool TryPay(long amount)
        {
            if (amount == 0L) return true;
            if (amount < 0L)
            {
                // 【B2 修复】原实现是 `if (amount <= 0) return true;` —— 负数等于**静默空操作**，
                //   而 NationDiplomacy 正是在赠礼发不出去时用 TrySpend(-GiftAmount) 退款
                //   （NationDiplomacy.cs:355-356）。结果：扣款成功、退款被吞 ⇒ 金币凭空消失。
                //   现在负数走 AddTreasury（唯一入账入口）：W2 入账 / 旧钱包饱和加法，绝不回绕成负余额。
                long refund = NegateAmountSafe(amount);
                if (refund > 0L) AddTreasury(refund);
                return true;
            }

            if (!UseKingdomWallet() || _nationKingdomId == 0L)
            {
                // ③ 旧钱包兜底（总开关关闭 / 未认领）：保持 v0.95 语义逐字不变 ——
                //   这行同时是 tools\Test-NationPlay.ps1:51 的锚点（"不部分扣款"）。
                if (_treasury < amount) return false;
                _treasury -= amount;
                return true;
            }

            var kingdom = GameHelpers.FindKingdom(_nationKingdomId);
            if (kingdom == null) return false;
            // 不部分扣款：先按总额判余额（KingdomTreasury.Withdraw 本身会"有多少付多少"，
            // 那是给 F5 进贡这类"记 shortfall"的路径用的，玩家操作不允许半付）。
            if (KingdomTreasury.Get(kingdom) < amount) return false;
            // FlowKind.Salary = "国库流出"口径（与 F4 城主工资同桶；不新增 kind，原因见 AddTreasury）。
            long paid = KingdomTreasury.Withdraw(kingdom, amount, FlowKind.Salary, "nation_spend");
            if (paid >= amount) return true;
            // 理论不可达（上面的余额判定与 Withdraw 之间没有其它写入）：真出现部分扣款就退回差额，
            // 绝不让钱卡在中间；语义仍然是"不部分扣款"。
            if (paid > 0L) AddTreasury(paid);
            return false;
        }

        /// <summary>饱和加法：<c>a + b</c> 溢出时钳到 long.MaxValue（绝不回绕成负数）。</summary>
        private static long SaturatedAdd(long a, long b)
        {
            if (b <= 0L) return a;
            return a > long.MaxValue - b ? long.MaxValue : a + b;
        }

        /// <summary>安全取反：<c>-long.MinValue</c> 会溢出回 int64 最小值，钳到 long.MaxValue 兜底
        /// （退款额不可能达到该量级，这里只是防御算术未定义行为）。</summary>
        private static long NegateAmountSafe(long amount)
        {
            return amount == long.MinValue ? long.MaxValue : -amount;
        }

        /// <summary>本国的当前统计快照（无统计或未认领时为 null；外交模块复用）。</summary>
        public static EconomyMod.Models.KingdomStats NationStats()
        {
            EconomyMod.Models.KingdomStats ks;
            return EconomyEngine.KingdomStats.TryGetValue(_nationKingdomId, out ks) ? ks : null;
        }

        // ===== 政策查询 =====

        /// <summary>宣传：本国动荡积累暂停。</summary>
        public static bool PropagandaActive(long kingdomId)
        {
            if (_nationKingdomId == 0 || kingdomId != _nationKingdomId) return false;
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].Kind == PolicyKind.Propaganda) return true;
            return false;
        }

        // ===== 政绩记录 =====

        private static void AddRecord(int year, string key, long amount)
        {
            var stats = NationStats();
            var r = new NationRecord
            {
                Year = year,
                Key = key,
                Amount = amount,
                GiniBefore = stats?.GiniCoefficient ?? 0f,
                AvgBefore = stats?.AvgWealth ?? 0f
            };
            _records[_recordHead] = r;
            _recordHead = (_recordHead + 1) % RecordCapacity;
            if (_recordCount < RecordCapacity) _recordCount++;
        }

        /// <summary>最近 count 条记录（时间正序；返回复用缓冲，仅 UI 主线程调用）。</summary>
        public static IReadOnlyList<NationRecord> GetRecentRecords(int count)
        {
            var list = new List<NationRecord>(System.Math.Min(count, _recordCount));
            for (int i = _recordCount - 1; i >= 0 && list.Count < count; i--)
                list.Add(_records[(_recordHead - 1 - i + RecordCapacity) % RecordCapacity]);
            list.Reverse();
            return list;
        }

        // ===== 工具 =====

        public static string FormatGold(long amount)
        {
            return amount.ToString("N0");
        }

        private static float WealthOf(Actor a)
        {
            float w;
            return GameHelpers.TryGetWealth(a, out w) ? w : 0f;
        }

        private static List<Actor> SnapshotActors(Kingdom kingdom, List<Actor> pool)
        {
            pool.Clear();
            try
            {
                if (kingdom.units != null)
                    foreach (var a in kingdom.units)
                        if (a != null && a.isAlive()) pool.Add(a);
            }
            catch (System.Exception) { }
            return pool;
        }

        internal static List<City> SnapshotCities(Kingdom kingdom, List<City> pool)
        {
            pool.Clear();
            try
            {
                var cities = kingdom.getCities();
                if (cities != null)
                    foreach (City c in cities)
                        if (c != null) pool.Add(c);
            }
            catch (System.Exception) { }
            return pool;
        }

        private static readonly List<Actor> _poorPool = new List<Actor>(64);        // ===== 原版建筑放置（RulerBox BuildingPlacementTool 模式）：建设页选建筑 →
        // ===== 鼠标点击地图（本国领土、非海洋）→ 金库扣费 → World.world.buildings.addBuilding。
        // ===== 右键取消；放置成功可继续放置（连续建造），再次右键退出。

        private static string _nativeBuildId;
        private static string _nativeBuildName;

        /// <summary>是否处于原版建筑放置模式。</summary>
        public static bool IsNativePlacing => _nativeBuildId != null;

        /// <summary>当前放置中的建筑名（UI 提示用）。</summary>
        public static string NativeBuildName => _nativeBuildName;

        /// <summary>按建筑资产解析金库费用：gold 成本 + 资源成本折半，保底 100 金币。</summary>
        public static long NativeFee(BuildingAsset asset)
        {
            if (asset == null || asset.cost == null) return 100L;
            var c = asset.cost;
            long fee = c.gold + (c.wood + c.stone + c.common_metals) / 2;
            // 【W3-A 2026-11-12】法典建筑费乘数（原 LawEngine.GetMods(...).BuildCost）随法典系统删除 ⇒ 不缩放。
            return System.Math.Max(100L, fee);
        }

        /// <summary>进入放置模式；建筑不存在或未认领时返回 false（fail-closed）。</summary>
        public static bool BeginNativePlacement(string assetId, string displayName)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.NationPlayEnabled || _nationKingdomId == 0) return false;
            if (AnnualPipeline.IsSettling) return false;
            BuildingAsset asset = null;
            try { asset = AssetManager.buildings.get(assetId); } catch (System.Exception) { }
            if (asset == null)
            {
                GameHelpers.NotifyLocalized("toast_nation_build_unavailable", displayName != null ? displayName : assetId);
                return false;
            }
            _nativeBuildId = assetId;
            _nativeBuildName = assetId;
            GameHelpers.NotifyLocalized("toast_nation_place_mode", displayName != null ? displayName : assetId);
            return true;
        }

        /// <summary>取消放置模式。</summary>
        public static void CancelNativePlacement()
        {
            _nativeBuildId = null;
            _nativeBuildName = null;
        }

        /// <summary>每帧由 EconomyTickRunner 调用：右键取消；左键（非 UI 上）尝试放置。</summary>
        public static void TickNativePlacement()
        {
            if (!IsNativePlacing) return;
            if (World.world == null) { CancelNativePlacement(); return; }

            try
            {
                if (UnityEngine.Input.GetMouseButtonDown(1))
                {
                    CancelNativePlacement();
                    GameHelpers.NotifyLocalized("toast_nation_place_cancelled");
                    return;
                }
                if (!UnityEngine.Input.GetMouseButtonDown(0)) return;
                if (UnityEngine.EventSystems.EventSystem.current != null
                    && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
                    return; // 点在 UI 上不放

                var tile = World.world.getMouseTilePos();
                if (tile == null) return;

                BuildingAsset asset = null;
                try { asset = AssetManager.buildings.get(_nativeBuildId); } catch (System.Exception) { }
                if (asset == null) { CancelNativePlacement(); return; }

                // 【2026-10-17 用户反馈】港口/渔港是**水上建筑**（原版 `can_be_placed_on_liquid`），
                // 原来这里一律拒绝 ocean/liquid 瓦片 ⇒ 这两类建筑永远放不下去。
                // 现在按建筑自己的原版标记分流：水上建筑必须放在海上，陆地建筑必须放在陆地。
                bool needsLiquid = asset.can_be_placed_on_liquid;
                bool tileLiquid = tile.Type != null && (tile.Type.ocean || tile.Type.liquid);
                if (tileLiquid && !needsLiquid)
                {
                    GameHelpers.NotifyLocalized("toast_nation_place_land");
                    return;
                }
                if (!tileLiquid && needsLiquid)
                {
                    GameHelpers.NotifyLocalized("toast_nation_place_water");
                    return;
                }

                // 领地校验：陆地瓦片看自己的 zone；海上瓦片没有 zone ⇒ 退化为"找相邻陆地上的本国城市"
                var city = tile.zone != null ? tile.zone.city : null;
                if (city == null && tileLiquid) city = OwnedCityNear(tile);
                var kingdom = city != null ? GameHelpers.GetKingdomOfCity(city) : null;
                if (kingdom == null || kingdom.data == null || kingdom.data.id != _nationKingdomId)
                {
                    GameHelpers.NotifyLocalized("toast_nation_place_territory");
                    return;
                }

                long fee = NativeFee(asset);
                if (!TrySpend(fee))
                {
                    GameHelpers.NotifyLocalized("toast_nation_poor_treasury");
                    return;
                }

                if (!NativeAddBuildingTried(asset, tile))
                {
                    // 【1-A】退款走唯一入账入口：compat 下会退回帝盒那本账（原实现直写 _treasury =
                    //   帝盒扣款、我们入账 ⇒ 净造一份钱，A 线报告 A-10），W2 下退回王国金库。
                    AddTreasury(fee);
                    GameHelpers.NotifyLocalized("toast_nation_build_failed");
                    return;
                }
                AddRecord(SafeYearNow(), "nation_build_native", fee);
                EventStreamService.Record(EventStreamService.TypeNationBuild, _nationName,
                    fee > int.MaxValue ? int.MaxValue : (int)fee);
                GameHelpers.NotifyLocalized("toast_nation_built", _nationName, FormatGold(fee));
                // 连续放置：不退出模式（右键结束）
            }
            catch (System.Exception) { CancelNativePlacement(); }
        }

        /// <summary>
        /// 【2026-10-17】海上瓦片没有 zone ⇒ 找 8 邻格里的陆地城市，用来判定"这片海是不是本国的"。
        /// 只在放置水上建筑（港口/渔港）时用到。
        /// </summary>
        private static City OwnedCityNear(WorldTile tile)
        {
            try
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var n = World.world.GetTile(tile.x + dx, tile.y + dy);
                        if (n == null || n.zone == null || n.zone.city == null) continue;
                        return n.zone.city;
                    }
                }
            }
            catch (System.Exception) { }
            return null;
        }

        /// <summary>原版建筑放置：统一走 GameHelpers.PlaceNativeBuilding（真实 5 参签名，结果校验）。</summary>
        private static bool NativeAddBuildingTried(BuildingAsset asset, WorldTile tile)
        {
            var kingdom = GameHelpers.FindKingdom(_nationKingdomId);
            return GameHelpers.PlaceNativeBuilding(asset, tile, kingdom) != null;
        }

        private static int SafeYearNow()
        {
            try { return EconomyModMain.GetCurrentGameYear(); } catch (System.Exception) { return 0; }
        }
    }
}
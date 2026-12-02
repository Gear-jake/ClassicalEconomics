using EconomyMod.Models;
using EconomyMod.Services;
using NeoModLoader.api.attributes;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>经济周期阶段。</summary>
    public enum EconomyPhase
    {
        Boom,       // 繁荣
        Recession,  // 衰退
        Depression, // 萧条
        Recovery    // 复苏
    }

    /// <summary>
    /// 经济周期调制器（Phase 4）。
    /// 在原生税收系统之上叠加周期调制，不替代原生流转：
    /// 1. 四阶段状态机（繁荣/衰退/萧条/复苏），阶段持续时长与是否转移**由全球贫富差距（基尼指数）决定**：
    ///    - 基尼 ≥ 危险线：经济失衡（繁荣破裂转衰退、衰退转萧条）
    ///    - 基尼 ≤ 健康线：财富均等（萧条/复苏转繁荣）
    ///    - 基尼须连续 N 期越线才转移（防抖，节奏可配置）；
    /// 2. 繁荣期信用扩张（按 GDP 比例向全体文明注入硬币）+ 泡沫累积，破裂时蒸发硬币；
    /// 3. 动态修改王国税率特质：繁荣低税率刺激、衰退/萧条/复苏恢复默认（萧条不再主动集中财富，
    ///    避免"基尼高→萧条→更集中→基尼更高"死循环，基尼回落交由累进税等再分配机制）。
    /// </summary>
    public static class EconomyCycleModulator
    {
        // ===== 阶段状态（供 UI 读取）=====

        /// <summary>当前经济阶段。</summary>
        public static EconomyPhase CurrentPhase { get; private set; } = EconomyPhase.Boom;

        /// <summary>当前阶段已持续期数。</summary>
        public static int PhaseDuration { get; private set; }

        /// <summary>繁荣期累积泡沫值（= 累计注入量 × 泡沫系数）。</summary>
        public static float BubbleValue { get; private set; }

        /// <summary>本期 GDP 增长率（仅展示用，不再作为阶段转移判据）。</summary>
        public static float GrowthRate { get; private set; }

        /// <summary>当前价格指数 CPI（= 货币供给 / 总产出×流通速度，1.0=基准）。</summary>
        public static float CurrentCPI { get; private set; } = 1f;

        /// <summary>当前货币供给 M（繁荣注金+/泡沫蒸发- 追踪，仅供本类内部计算 CPI）。</summary>
        internal static float MoneySupply;

        /// <summary>玩家手动设置经济阶段（立即生效，重置持续期与泡沫值，并应用对应政策）。</summary>
        public static void SetPhaseManual(EconomyPhase phase)
        {
            if (phase == CurrentPhase) return;
            CurrentPhase = phase;
            PhaseDuration = 1;
            BubbleValue = 0f;
            _highGiniStreak = 0;
            _lowGiniStreak = 0;
            string logName;
            switch (phase)
            {
                case EconomyPhase.Boom:       logName = "经济繁荣"; break;
                case EconomyPhase.Recession:  logName = "经济衰退"; break;
                case EconomyPhase.Depression: logName = "经济萧条"; break;
                default:                      logName = "经济复苏"; break;
            }
            GameHelpers.Log($"[ClassicalEconomics] 玩家手动切换经济阶段 → {logName}");
            // 【兼容模式 H · 2026-10-23】ApplyPhasePolicies 会**立刻真跑**该阶段的货币政策
            //   （繁荣期向全体文明注币 / 衰退萧条期按比例蒸发硬币）—— 侧栏那个按钮等于手动造钱/销毁钱。
            //   年度链（AnnualPipeline.CycleModulator 阶段）已让位，这条 UI 直通链原先漏了：
            //   兼容模式下只切**显示用阶段标签**，一分钱都不动。
            if (Core.Compat.CompatMode.Active) return;
            try { ApplyPhasePolicies(UnrestConfig.Instance); }
            catch (System.Exception) { }
        }

        // ===== 内部状态 =====

        private static float _prevGDP;
        /// <summary>【2026-10-17】上一个繁荣年度的**实际**注入额（泡沫阈值按它换算"能撑多少年"）。</summary>
        private static float _lastBoomStimulus;
        private static bool _initialized;   // 首期无上期数据，跳过阶段判定
        private static int _highGiniStreak; // 基尼 ≥ 危险线的连续期数
        private static int _lowGiniStreak;  // 基尼 ≤ 健康线的连续期数

        // 游戏原生王国税率特质 id（高税率/高供奉已不再使用，避免基尼集中死循环，见类注释）
        private const string TaxLocalLow = "tax_rate_local_low";       // 低税率 20%
        private const string TaxLocalHigh = "tax_rate_local_high";     // 高税率（财政政策可能添加）

        // 调制范围：只对财富前 N 的王国施加税率特质，避免干扰小国
        private const int ModulateKingdoms = 5;

        /// <summary>世界重置（新地图/新游戏）时清空周期状态。</summary>
        public static void Reset()
        {
            CurrentPhase = EconomyPhase.Boom;
            PhaseDuration = 0;
            BubbleValue = 0f;
            GrowthRate = 0f;
            _prevGDP = 0f;
            _lastBoomStimulus = 0f;
            _initialized = false;
            _highGiniStreak = 0;
            _lowGiniStreak = 0;
            MoneySupply = 0f;
            CurrentCPI = 1f;
        }

        /// <summary>
        /// 每个采集周期调用一次（在 EconomyEngine.Recalculate() 之后）。
        /// 顺序：更新增长率与基尼趋势 → 阶段转移（基尼驱动）→ 执行该阶段政策（注入/泡沫/税率）。
        /// </summary>
        [Hotfixable]
        public static void Evaluate()
        {
            var cfg = UnrestConfig.Instance;
            if (!cfg.CycleEnabled) return;

            float gdp = EconomyEngine.GlobalGDP;
            if (!_initialized)
            {
                _initialized = true;
                _prevGDP = gdp;
                GrowthRate = 0f;
                MoneySupply = gdp;
                CurrentCPI = 1f;
                return; // 首期仅记录基线
            }

            GrowthRate = _prevGDP > 0f ? (gdp - _prevGDP) / _prevGDP : 0f;
            _prevGDP = gdp;

            // 基尼趋势：越危险线/健康线分别累积连续期数，中间区间清零
            float gini = EconomyEngine.GiniCoefficient;
            if (gini >= cfg.CycleGiniHigh) { _highGiniStreak++; _lowGiniStreak = 0; }
            else if (gini <= cfg.CycleGiniLow) { _lowGiniStreak++; _highGiniStreak = 0; }
            else { _highGiniStreak = 0; _lowGiniStreak = 0; }

            PhaseDuration++;

            // 以本期实际财富同步货币供给，再叠加/扣除本期政策效果。
            MoneySupply = gdp;
            AdvancePhase(cfg);
            // 计算价格指数 CPI = 货币供给 / (总产出 × 流通速度)
            float production = EconomyEngine.TotalProduction;
            float velocity = cfg.MoneyVelocity;
            CurrentCPI = production > 0f && velocity > 0f ? MoneySupply / (production * velocity) : 1f;
            ApplyPhasePolicies(cfg);
        }

        // ===== 阶段转移（由全球贫富差距决定）=====

        [Hotfixable]
        private static void AdvancePhase(UnrestConfig cfg)
        {
            // 【2026-10-16 用户要求】阶段最短年限硬下限：不足 CycleMinDuration 年**一律不切阶段**。
            // 原因：原先切阶段的头号条件是"连续 N 年同向基尼"（默认 N=2），于是阶段可以只持续 2 年。
            // 现在周期切换必须先熬满最短年限；泡沫破裂（危机爆发）不受此限，它不是"周期切换"。
            bool maySwitch = PhaseDuration >= cfg.CycleMinDuration;

            switch (CurrentPhase)
            {
                case EconomyPhase.Boom:
                    // 繁荣结束：贫富差距越危险线持续 N 期（泡沫破裂）、泡沫超阈值、或繁荣超绝对上限
                    // 阈值平滑动态缩放（v2.0.5）：固定绝对值 -> 大图繁荣极短、小图繁荣极长；
                    // 改为 BubbleThreshold 与 GDP 的调和比例——两种世界规模下繁荣期长度趋同，
                    // 出现经济增长点时总量能连续复利上涨而不被瞬时阈值打断。
                    // 【2026-10-17 实机修复】原来小世界走 `gdp * 0.1f`（GDP 222 ⇒ 阈值 22 金），
                    // 而繁荣期一年的实际泡沫累积就有几十~几百金 ⇒ 阈值第一年就被越过，
                    // **繁荣只持续 1 年**（实机日志：第 116 年进繁荣、第 117 年就衰退；色带上几乎看不见绿色）。
                    //
                    // 现在把阈值换成**与年累积同单位**的口径：
                    //   年泡沫 ≈ 上年实际注入额 × 泡沫系数
                    //   阈值   = max(配置绝对阈值, 年泡沫 × 繁荣上限年数)
                    // ⇒ 正常速率下泡沫正好"撑满繁荣上限"才可能破（繁荣不会再被秒杀）；
                    //    只有**通胀加速**（CPI>1 的额外泡沫项）才会让它提前破裂 —— 泡沫破裂因此重新变成
                    //    "过热才会爆"的危机，而不是"每次进繁荣必秒爆"的固定计时器。
                    float gdp = EconomyEngine.GlobalGDP;
                    float yearBubble = Mathf.Max(1f, _lastBoomStimulus) * cfg.BoomBubbleFactor;
                    float bubbleThreshold = Mathf.Max(cfg.BubbleThreshold, yearBubble * cfg.BoomMaxDuration);
                    bool bubbleExceeded = bubbleThreshold > 0f && BubbleValue >= bubbleThreshold;
                    if (bubbleExceeded ||
                        (maySwitch && (_highGiniStreak >= cfg.CycleGiniPeriods ||
                                       PhaseDuration > cfg.BoomMaxDuration)))
                    {
                        TriggerBubbleBurst();
                        SetPhase(EconomyPhase.Recession, "经济衰退");
                    }
                    break;

                case EconomyPhase.Recession:
                    // 衰退 → 萧条：贫富差距仍高，或持续超过衰退最大期数；
                    // 衰退 → 复苏：贫富差距回落到健康线
                    if (maySwitch && (_highGiniStreak >= cfg.CycleGiniPeriods ||
                                      PhaseDuration > cfg.RecessionMaxDuration))
                        SetPhase(EconomyPhase.Depression, "经济萧条");
                    else if (_lowGiniStreak >= cfg.CycleGiniPeriods)
                        SetPhase(EconomyPhase.Recovery, "经济复苏");
                    break;

                case EconomyPhase.Depression:
                    // 萧条持续到贫富差距回落到健康线以下，或超过萧条最大期数（强制回暖）
                    if (maySwitch && (_lowGiniStreak >= cfg.CycleGiniPeriods ||
                                      PhaseDuration > cfg.DepressionMaxDuration))
                        SetPhase(EconomyPhase.Recovery, "经济复苏");
                    break;

                case EconomyPhase.Recovery:
                    // 复苏：贫富差距保持健康线以下持续 N 期 → 繁荣；超期强制回暖为繁荣
                    if (maySwitch && (_lowGiniStreak >= cfg.CycleGiniPeriods ||
                                      PhaseDuration > cfg.RecoveryMaxDuration))
                        SetPhase(EconomyPhase.Boom, "经济繁荣");
                    break;
            }
        }

        private static void SetPhase(EconomyPhase next, string logName)
        {
            if (next == CurrentPhase) return;
            // 【2026-10-17】先记下"上一阶段持续了多少年"再清零 —— 原来先清零后打印，
            // 导致实机日志里恒为"上一阶段持续 1 年"，无法核对阶段时长。
            int lastedYears = PhaseDuration;
            CurrentPhase = next;
            PhaseDuration = 1;
            BubbleValue = 0f;
            // 重置基尼连续期数：否则切阶段后旧 streak 立即满足下一跳条件，造成阶段双跳（M1 修复）
            _highGiniStreak = 0;
            _lowGiniStreak = 0;
            // 【2026-10-17】日志带上"第 N 年"与"本阶段持续了多少年"：
            // 用户在实机核对"四种阶段是否接近 50 年"时，需要能从日志直接读出阶段时长
            //（原先只有贫富差距/增长率，无法算时长）。
            int nowYear = 0;
            try { nowYear = EconomyModMain.GetCurrentGameYear(); } catch (System.Exception) { }
            GameHelpers.Log($"[ClassicalEconomics] 经济周期 → {logName}（第 {nowYear} 年，上一阶段持续 {lastedYears} 年，贫富差距 {EconomyEngine.GiniCoefficient:F2}，增长率 {GrowthRate.ToString("+0.0%;-0.0%")}，人均 {EconomyEngine.AvgWealth:F1}）");
        }

        // ===== 阶段政策 =====

        private static void ApplyPhasePolicies(UnrestConfig cfg)
        {
            switch (CurrentPhase)
            {
                case EconomyPhase.Boom:
                    ApplyBoomPolicy(cfg);
                    break;
                case EconomyPhase.Recession:
                    ApplyDefaultTaxPolicy(); // 衰退：恢复默认税率（原生 50%）
                    ApplyDeflationDrag(cfg.RecessionShrinkPerYear, "衰退");
                    break;
                case EconomyPhase.Depression:
                    ApplyDefaultTaxPolicy(); // 萧条：不再加高税率集中财富（避免"基尼高→萧条→更集中→基尼更高"死循环，配合累进税让基尼可回落）
                    ApplyDeflationDrag(cfg.DepressionShrinkPerYear, "萧条");
                    break;
                case EconomyPhase.Recovery:
                    ApplyDefaultTaxPolicy(); // 复苏：恢复默认税率（不再抽水，收入乘数略低于常态）
                    break;
            }
        }

        /// <summary>
        /// 【2026-10-16】阶段收入乘数：劳动工资按当前阶段缩放（萧条腰斩、衰退缩两成、复苏略低、繁荣略高）。
        /// 这是"衰退期财富不再按原速增长"的关键之一；另一半是 ApplyDeflationDrag 的持续抽水。
        /// </summary>
        public static float IncomeMultiplier()
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null) return 1f;
            switch (CurrentPhase)
            {
                case EconomyPhase.Boom:       return cfg.PhaseIncomeBoom;
                case EconomyPhase.Recession:  return cfg.PhaseIncomeRecession;
                case EconomyPhase.Depression: return cfg.PhaseIncomeDepression;
                case EconomyPhase.Recovery:   return cfg.PhaseIncomeRecovery;
                default:                      return 1f;
            }
        }

        /// <summary>
        /// 【2026-10-16】衰退/萧条期的**持续通缩抽水**：对全体文明硬币按比例蒸发（与泡沫破裂同性质的
        /// 货币销毁通道），让"衰落"真的持续下行，而不是"崩一次就按原速涨回去"。
        /// 与泡沫破裂的区别：它是**每一年**的小额抽水，不是一次性暴跌。
        /// 小额持有者不设保底（≥10 金才至少扣 1），避免最穷者被按 100% 比例蒸发。
        /// </summary>
        private static void ApplyDeflationDrag(float pRatio, string pPhaseName)
        {
            if (pRatio <= 0f) return;
            var actors = DataCollector.AllCivPool;
            if (actors == null) return;
            long total = 0L;
            int hit = 0;
            foreach (var actor in actors)
            {
                if (actor == null || !actor.isAlive()) continue;
                // 【性能】AllCivPool 在 DataCollector 里已只收文明单位：这里不再重复判定（isAlive 仍保留）。
                int coins = Mathf.Max(0, Mathf.RoundToInt(actor.money));
                if (coins <= 0) continue;
                int evap = Mathf.RoundToInt(coins * pRatio);
                if (evap < 1 && coins >= 10) evap = 1;
                if (evap <= 0) continue;
                try { actor.addMoney(-evap); total += evap; hit++; } catch (System.Exception) { }
            }
            // 【补账 2026-11-30】通缩抽水同样是「钱退出流通」：actor.addMoney(-evap) 绕过 LedgerTransfer，
            // 年度审计的销毁侧收不到 ⇒ 期末必然比「期初+铸币−销毁」少 total。
            // 逐人抽水没有单一王国上下文，按**全局总额**补记一条；只记已经成功扣掉的 total（抛异常的人没进 total），
            // 且抽水本身不经过任何金库封装 ⇒ 不存在与既有流水重复计账。
            if (total > 0) EconomyMod.Core.Treasury.LedgerTransfer.RecordSink(total, "deflation:" + pPhaseName);
            if (total > 0 && UnrestConfig.Instance != null && UnrestConfig.Instance.LogToWorldLog)
                GameHelpers.Log($"[ClassicalEconomics] {pPhaseName}期通缩抽水 蒸发{total} 覆盖{hit}人");
        }

        /// <summary>繁荣期：向全体文明注入硬币（信用扩张）+ 泡沫累积 + 低税率刺激。</summary>
        [Hotfixable]
        private static void ApplyBoomPolicy(UnrestConfig cfg)
        {
            // 1. 信用扩张：按 GDP 比例折算成人均注入，均匀发给全体文明
            // 【2026-10-17 实机修复】原来这里用 `Mathf.Max(1, 人均额)` 保底，把"意图注入"放大成
            // "至少每人 1 金"：GDP 222、文明 513 人时意图只有 3 金（1.5%），保底后却真注入 513 金
            // ——**154 倍的凭空造钱**，同时把泡沫值一年顶到阈值以上（繁荣秒爆）。
            // 现在：人均向下取整；**不足 1 金/人就本年不注资**（经济太小，刺激额确实分不到每人 1 金），
            // 绝不放大。宁可"小经济无刺激"，也不许凭空多造钱。
            float stimulus = EconomyEngine.GlobalGDP * cfg.BoomStimulusRatio;
            int perActor = EconomyEngine.AliveActorCount > 0
                ? (int)Mathf.Floor(stimulus / EconomyEngine.AliveActorCount)
                : 0;
            float actualStimulus = 0f;
            if (perActor > 0)
            {
                int count = InjectCoinsToAllCiv(perActor);
                actualStimulus = (float)count * perActor;
                if (count > 0)
                    GameHelpers.Log($"[ClassicalEconomics] 繁荣期刺激 人均+{perActor} 覆盖{count}人");
            }
            else if (UnrestConfig.Instance != null && UnrestConfig.Instance.LogToWorldLog)
            {
                GameHelpers.Log($"[ClassicalEconomics] 繁荣期刺激跳过：人均不足 1 金（意图 {stimulus:F1} 金 / {EconomyEngine.AliveActorCount} 人）");
            }
            _lastBoomStimulus = actualStimulus;   // 供泡沫阈值换算"还能撑几年"

            // 货币供给追踪：按实际成功注入额增加 M
            MoneySupply += actualStimulus;

            // 2. 泡沫累积：注入规模 × 泡沫系数 + 通胀加速（CPI>1 时泡沫累积更快）
            float inflationBoost = CurrentCPI > 1f ? (CurrentCPI - 1f) * cfg.InflationBubbleBoost * actualStimulus : 0f;
            BubbleValue += actualStimulus * cfg.BoomBubbleFactor + inflationBoost;

            // 3. 低税率刺激消费（繁荣期政策）
            ApplyTaxPolicy(true);
        }

        /// <summary>泡沫破裂：全体文明硬币按比例蒸发（最多 50%），推日志并清零泡沫。
        /// 单遍遍历同时完成蒸发与 WorldLog 事件选人（原 PushBubbleEvent 独立遍历已合并）。</summary>
        private static void TriggerBubbleBurst()
        {
            float gdp = EconomyEngine.GlobalGDP;
            float crashRatio = gdp > 0f ? Mathf.Min(BubbleValue / gdp, 0.8f) : 0f; // 破灭蒸发上限 v2.0.4 从 50% 收紧到 80%（破灭更彻底，抑制高位滞胀）
            int victims = 0;
            float totalEvaporated = 0f;
            Actor bubbleVictim = null;
            var actors = DataCollector.AllCivPool;
            if (actors != null)
            {
                foreach (var actor in actors)
                {
                    if (actor == null || !actor.isAlive()) continue;
                    // 【性能】AllCivPool 在 DataCollector 里已只收文明单位：这里不再重复判定（isAlive 仍保留）。
                    if (bubbleVictim == null) bubbleVictim = actor;
                    if (crashRatio <= 0.01f) continue;
                    int coins = Mathf.Max(0, Mathf.RoundToInt(actor.money));
                    if (coins <= 0) continue;
                    try
                    {
                        // M9：保底 1 金币仅对持有 ≥10 金币者生效；小额持有者按比例（可能为 0），
                        // 避免最穷者被 1 金币保底按 100% 比例蒸发（比富人受害更重）。
                        int evap = Mathf.RoundToInt(coins * crashRatio);
                        if (evap < 1 && coins >= 10) evap = 1;
                        actor.addMoney(-evap);
                        victims++;
                        totalEvaporated += evap;
                    }
                    catch (System.Exception) { }
                }
            }

            // 货币供给追踪：蒸发减少 M（通缩压力，下期 CPI 下降）
            // M2：钳制下限为 0，避免蒸发（含 M9 保底取整）导致 MoneySupply 变负
            MoneySupply = Mathf.Max(0f, MoneySupply - totalEvaporated);

            GameHelpers.Log($"[ClassicalEconomics] 经济泡沫破裂！蒸发比例 {crashRatio.ToString("P0")}，波及 {victims} 人（泡沫值 {BubbleValue:F0}，CPI 将下降）");
            GameHelpers.NotifyLocalized("toast_bubble_burst", crashRatio.ToString("P0"), victims);
            EventStreamService.Record(EventStreamService.TypeBubbleBurst, "", Mathf.RoundToInt(crashRatio * 100f));
            try { if (bubbleVictim != null) WorldLog.logFavMurder(bubbleVictim, null); } catch (System.Exception) { }
            BubbleValue = 0f;
        }

        /// <summary>衰退/复苏/萧条期：清除全部税率特质，回到原生默认 50%（萧条不主动集中财富）。</summary>
        private static void ApplyDefaultTaxPolicy()
        {
            ApplyTaxPolicy(false);
        }

        /// <summary>对财富前 N 的王国统一设置低税率特质（先移除旧的再添加新的，幂等）。</summary>
        private static void ApplyTaxPolicy(bool localLow)
        {
            foreach (var kingdom in GameHelpers.KingdomSnapshot())
            {
                if (kingdom == null) continue;
                try
                {
                    SetTrait(kingdom, TaxLocalHigh, false);
                    if (!localLow) SetTrait(kingdom, TaxLocalLow, false);
                }
                catch (System.Exception) { }
            }
            if (!localLow)
            {
                return;
            }

            var top = EconomyEngine.TopKingdoms(ModulateKingdoms);
            foreach (var stats in top)
            {
                if (stats.KingdomId == 0) continue; // 跳过"无王国"桶
                var kingdom = GameHelpers.FindKingdom(stats.KingdomId);
                if (kingdom == null) continue;
                try
                {
                    SetTrait(kingdom, TaxLocalLow, localLow);
                }
                catch (System.Exception) { }
            }
        }

        private static void SetTrait(Kingdom kingdom, string traitId, bool on)
        {
            bool has = kingdom.hasTrait(traitId);
            if (on && !has) kingdom.addTrait(traitId, true);
            else if (!on && has) kingdom.removeTrait(traitId);
        }

        /// <summary>向全体存活开智文明单位注入 coinsPerActor 枚硬币，返回受影响的单位数。</summary>
        private static int InjectCoinsToAllCiv(int coinsPerActor)
        {
            var actors = DataCollector.AllCivPool;
            if (actors == null) return 0;
            int count = 0;
            foreach (var actor in actors)
            {
                if (actor == null || !actor.isAlive()) continue;
                // 【性能】AllCivPool 在 DataCollector 里已只收文明单位：这里不再重复判定（isAlive 仍保留）。
                try { actor.addMoney(coinsPerActor); count++; }
                catch (System.Exception) { }
            }
            return count;
        }
    }
}

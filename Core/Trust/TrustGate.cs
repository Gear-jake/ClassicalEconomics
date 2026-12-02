using System;

namespace EconomyMod.Core.Trust
{
    /// <summary>
    /// 【信任度线 · 门控查询层】**只查不写、不做 UI**：给税率滑条、外交宣战、律条颁布、国策槽、紧急拨款
    /// 这一圈调用方一个稳定的窄接口。
    ///
    /// 为什么要多包一层而不是让大家直接调 TrustEngine：
    ///   · gate-hooks 只需要"能不能 + 上限多少"，不该知道档位表、难度倍率、王命状态机；
    ///   · 门控是**性能敏感**的（税率滑条每帧重绘、宣战按钮每次开面板都会问），
    ///     这里全部是 O(1) 的字段读，不扫世界、不分配；
    ///   · 将来若要给门控加"劝谏成功则临时放行"之类的记忆，只改这一层，不动内核。
    ///
    /// 纪律：
    ///   1. 不产生任何副作用（包括不扣信任）—— 要扣信任请显式调 <see cref="PayWarCost"/> 这类方法；
    ///   2. 总开关关闭（RoyalTrustEnabled=false）时**全部放行**，这样兼容模式与关功能都是"完全旧行为"；
    ///   3. 返回给 UI 的文案一律是**本地化键**（trust_deny_*），不在这一层拼中文。
    /// </summary>
    public static class TrustGate
    {
        /// <summary>紧急拨款的保底额度（金）：小国年收入很低时也要借得到一点，否则功能形同虚设。</summary>
        public const long EmergencyFundsBaseGold = 500L;

        /// <summary>紧急拨款额度 = 上年收入 x 这个倍数（需还，具体债务手续由 CityBond 那条线落地）。</summary>
        public const float EmergencyFundsIncomeRatio = 2f;

        // ===== 税率（全国/逐城）=====

        /// <summary>
        /// 税率门控：<paramref name="maxRate"/> 是该档位允许的上限（0~1 比例），返回值表示"能否执行加税动作"。
        /// 调用方应当这样组合：<c>sliderMax = Mathf.Min(现有量程, maxRate)</c>，按钮 disabled = !TaxAllowed。
        /// </summary>
        public static bool TaxAllowed(out float maxRate)
        {
            return TrustEngine.CanRaiseTax(out maxRate);
        }

        /// <summary>税率上限（只读快照；不想用 out 参数的调用方用这个）。</summary>
        public static float TaxMaxRate
        {
            get
            {
                float maxRate;
                TrustEngine.CanRaiseTax(out maxRate);
                return maxRate;
            }
        }

        // ===== 宣战 =====

        /// <summary>能否宣战（信任 &lt; 40 直接禁用）。</summary>
        public static bool WarAllowed { get { return TrustEngine.CanDeclareWar; } }

        /// <summary>40~59 档：需要二次确认。</summary>
        public static bool WarNeedsConfirm { get { return TrustEngine.WarNeedsConfirmation; } }

        /// <summary>二次确认宣战要付的信任代价（40~59 档生效）。</summary>
        public static int WarTrustCost { get { return TrustEngine.WarTrustCost; } }

        /// <summary>
        /// 真正执行一次"二次确认宣战"的信任扣减（-5）。返回 false = 信任不足或功能关闭。
        /// 为什么扣减不在 WarAllowed 里做：查询与副作用必须分开，否则 UI 每绘一帧就扣一次。
        /// </summary>
        public static bool PayWarCost()
        {
            if (!TrustEngine.WarNeedsConfirmation) return true;    // 不需要确认 = 不收费
            return TrustEngine.TrySpendTrust(TrustEngine.WarTrustCost, "war_confirm");
        }

        // ===== 律条 =====

        /// <summary>律条颁布是否需要国王批准（信任 &lt; 40）。</summary>
        public static bool LawNeedsApproval { get { return TrustEngine.IsLawApprovalNeeded; } }

        /// <summary>颁布律条的费用倍率（1.0 正常 / 1.5 需批准）。调用方：<c>cost = (long)(baseCost * LawCostMultiplier)</c>。</summary>
        public static float LawCostMultiplier { get { return TrustEngine.LawCostMultiplier; } }

        // ===== 国策槽 / 紧急拨款 =====

        /// <summary>额外国策槽（心腹档 +1）。调用方：<c>maxSlots = 基础槽 + ExtraPolicySlots</c>。</summary>
        public static int ExtraPolicySlots { get { return TrustEngine.ExtraPolicySlots; } }

        /// <summary>能否请求紧急拨款（信任 &gt;= 60）。</summary>
        public static bool EmergencyFundsAllowed { get { return TrustEngine.CanRequestEmergencyFunds; } }

        /// <summary>
        /// 紧急拨款额度（金）：上年收入 x2，保底 EmergencyFundsBaseGold。
        /// 恒 &gt;= 0；不允许时返回 0（UI 拿它显示"可借 0"比显示负数安全）。
        /// </summary>
        public static long EmergencyFundsAmount()
        {
            try
            {
                if (!EmergencyFundsAllowed) return 0L;
                long income = NationEngine.LastIncome;
                if (income < 0L) income = 0L;
                long amount = (long)(income * EmergencyFundsIncomeRatio);
                if (amount < EmergencyFundsBaseGold) amount = EmergencyFundsBaseGold;
                return amount;
            }
            catch (Exception) { return 0L; }
        }

        // ===== 诊断 / 提示 =====

        /// <summary>
        /// 某个系统"被拒绝"时该给 UI 的本地化键（允许时返回 null）。
        /// 只回键不回中文，是因为这一层被 UI 与门控共用，文案应当由 UI 侧 LocalizationService 决定。
        /// </summary>
        public static string DenyKey(string system)
        {
            try
            {
                if (system == "tax")
                {
                    float ignored;
                    return TaxAllowed(out ignored) ? null : "trust_deny_tax";
                }
                if (system == "war") return WarAllowed ? null : "trust_deny_war";
                if (system == "law") return LawNeedsApproval ? "trust_law_needs_approval" : null;
                if (system == "funds") return EmergencyFundsAllowed ? null : "trust_deny_funds";
                if (system == "advise") return TrustEngine.CanAdvise ? null : "trust_deny_advise";
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// 一行诊断（只进 runtime.log / 排查用，纯 ASCII 键值，不做本地化）。
        /// 例：trust=50 tier=2 war=1 taxCap=0.30 slots=0 funds=1 directive=none
        /// </summary>
        public static string HealthLine()
        {
            try
            {
                float maxRate;
                bool canTax = TaxAllowed(out maxRate);
                var d = TrustEngine.Directive;
                return "trust=" + TrustEngine.Score
                    + " tier=" + TrustEngine.TierIndex
                    + " enabled=" + (TrustEngine.Enabled ? 1 : 0)
                    + " diff=" + TrustEngine.Difficulty
                    + " canTax=" + (canTax ? 1 : 0)
                    + " taxCap=" + maxRate.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + " war=" + (WarAllowed ? 1 : 0)
                    + " law=" + (LawNeedsApproval ? 1 : 0)
                    + " slots=" + ExtraPolicySlots
                    + " funds=" + (EmergencyFundsAllowed ? 1 : 0)
                    + " directive=" + (d.Active ? ((int)d.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture) : "none");
            }
            catch (Exception) { return "trust=? (unavailable)"; }
        }
    }
}

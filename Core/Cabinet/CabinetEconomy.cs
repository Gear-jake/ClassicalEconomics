using EconomyMod.Core.Data;
using EconomyMod.Core.Market;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;

namespace EconomyMod.Core.Cabinet
{
    /// <summary>
    /// 【R5.0 只读镜像】内阁经济线的"本应是多少" —— **只算、只记、一个钱都不许动**。
    ///
    /// 纪律（00-总纲 §三「先只读镜像、再接管」）：
    ///   · 本文件**禁止出现任何写游戏状态的调用**（Deposit / Withdraw / set / addMoney / takeResource…），
    ///     `tools/Test-CabinetEconomy.ps1` 会逐条断言并带变异自证；
    ///   · 每个机制一个 <c>Mirror*</c> 方法，返回"如果接管会怎样"的数字，供 verbose 日志与后续步骤对齐；
    ///   · R5.1–R5.4 接管时，把这里的计算**原样搬进**真结算，避免"镜像一套、接管另一套"。
    ///
    /// 两个机制（详见 docs/计划书/R5-内阁经济线.md）：
    ///   R5.2 专营令 —— 该特产成交额的拆账预览（卖方实收 / 国库抽成）
    ///   R5.3 执行度 —— E 公式（控制力 × 稳定度，钳 [min,1]）
    ///
    /// 【D6 · 2026-11-12 用户裁定「古典时代国债/皇店没有这个概念」】R5.1 国债与 R5.4 皇店
    /// （王室专营）已整体移除：`NationDebt.cs` / `RoyalVenture.cs` 删档，本镜像随之只保留
    /// 「古典合法」的两项（榷令＝专营令、政策执行度）。
    /// </summary>
    internal static class CabinetEconomy
    {
        /// <summary>镜像结果（值类型：零分配，日志用）。</summary>
        internal struct MirrorRow
        {
            internal long KingdomId;
            internal long Treasury;
            internal string MonopolyId;          // R5.2 专营特产（空 = 未启用）
            internal long MonopolySplit;         // R5.2 该特产本年成交额中"会改道国库"的部分（预览）
            internal float Enforcement;          // R5.3 执行度 E ∈ [enforce_min, 1]
            internal int Pressure;               // R5.x 民怨压力（接管后来自存档键）
        }

        // ── 【R5.0b】参数一律走配置键（五处同步：json / UnrestConfig / ConfigCallbacks / 6 语言 / 门禁表）──
        // 兜底常量只在配置实例取不到时用（值 = 配置键默认值），保证"配置没加载"也不会崩。
        private const float FallbackMonopolyRate = 0.15f;    // monopoly_rate
        private const float FallbackEnforceMin = 0.35f;      // enforce_min
        private const float FallbackEnforceControlW = 0.65f; // enforce_control_w
        private const float FallbackEnforceStabW = 0.35f;    // enforce_stability_w
        private const float FallbackPressureFull = 100f;     // pressure_full

        private static float MonopolyRate() { var c = UnrestConfig.Instance; return c != null ? c.MonopolyRate : FallbackMonopolyRate; }
        private static float PressureFull() { var c = UnrestConfig.Instance; float v = c != null ? c.PressureFull : FallbackPressureFull; return v > 1f ? v : FallbackPressureFull; }

        /// <summary>R5.3 执行度：E = clamp(min + w1·control + w2·stability, min, 1)（参数全走配置）。</summary>
        internal static float Enforcement(float control, int pressure)
        {
            // 【R5.3】与引擎**共用同一份公式**（PolicyEnforcement）：镜像预览与真实生效值不许漂移
            return PolicyEnforcement.Effective(control, pressure);
        }

        /// <summary>R5.2 拆账：从成交额 m 里切出归国库的部分（卖方实收 = m - 返回值）。</summary>
        internal static long MonopolyCut(long tradeAmount, bool monopolyOn)
        {
            if (!monopolyOn || tradeAmount <= 0) return 0L;
            long cut = (long)(tradeAmount * MonopolyRate());
            if (cut < 0L) cut = 0L;
            if (cut > tradeAmount) cut = tradeAmount;
            return cut;
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        /// <summary>
        /// 【W4①·按需镜像】默认 <c>false</c> ⇒ <see cref="MirrorAll"/> **零成本早退**。
        ///
        /// 为什么默认关：年度链里那次调用实测吃掉 <b>55ms/年</b>，而**没有任何消费者**——
        /// 内阁「经济线」页（`UI/CabinetWindow.EconomyLinePage.cs`）是直接读
        /// `NationMonopoly.Of` / `PolicyEnforcement.OfId` / `CabinetPressure.Get` 的，
        /// 全仓除了 `MirrorAll` 自己没有任何地方读 `MirrorRow`。
        /// 为一行 verbose 日志每年算一遍全王国镜像，是纯浪费。
        ///
        /// 需要诊断/将来做"镜像页"时：把它置 true（或直接调用 <see cref="MirrorOne"/> 算单国）。
        /// 年度调用点保留（<c>Test-CabinetEconomy</c> 钉住接线），只是变一次布尔判断。
        /// </summary>
        internal static bool MirrorOnDemand { get; set; }   // 默认 false（auto-property，不触发 CS0649）

        /// <summary>
        /// 对每个王国算一遍镜像行（**纯读**）。
        /// 调用方：<see cref="Core.Treasury.AnnualEconomy.RunYear"/> 的 CabinetMirror 阶段
        /// （受 <see cref="MirrorOnDemand"/> 门控，默认不跑）。
        /// </summary>
        internal static void MirrorAll(bool log)
        {
            if (!MirrorOnDemand) return;      // 【W4①】默认零成本早退（见 MirrorOnDemand 注释）
            var worlds = World.world;
            if (worlds == null || worlds.kingdoms == null) return;
            var kingdoms = GameHelpers.KingdomSnapshot();
            for (int i = 0; i < kingdoms.Count; i++)
            {
                var k = kingdoms[i];
                if (k == null || k.data == null) continue;
                MirrorRow row = MirrorOne(k);
                if (!log) continue;

                // verbose：每个王国一行（只在 log_worldlog 打开时产生字符串）
                UnityEngine.Debug.Log("[经济][R5] 内阁镜像 王国=" + k.data.id
                    + " 国库=" + row.Treasury
                    + " 专营=" + (string.IsNullOrEmpty(row.MonopolyId) ? "无" : row.MonopolyId)
                    + " 可改道=" + row.MonopolySplit
                    + " 执行度=" + row.Enforcement.ToString("F2")
                    + " 民怨=" + row.Pressure);
            }
        }

        /// <summary>单个王国的镜像行（纯读：不写任何容器）。</summary>
        internal static MirrorRow MirrorOne(Kingdom k)
        {
            var row = new MirrorRow();
            if (k == null || k.data == null) return row;
            row.KingdomId = k.data.id;
            row.Treasury = KingdomTreasury.Get(k);
            // 【兼容模式 2026-10-23】帝盒启用时，我们的国库是让位状态 ⇒ 面板上的「王室金库」恒 0，
            //   而帝盒自己的王国面板显示「国库资金」数百。用户口径：显示层读它们的数 ⇒ 改读它自己的王国金库余额。
            try
            {
                if (Compat.CompatMode.Active)
                {
                    long ecTreasury;
                    if (Compat.CompatMetrics.TryKingdomTreasury(k, out ecTreasury)) row.Treasury = ecTreasury;
                }
            }
            catch (System.Exception) { }

            // 本期"需要用钱"曾是 R5.1 国债的输入；国债已移除 ⇒ 不再需要 periodUse 聚合。
            // 民怨在接管前没有存档来源 ⇒ 镜像恒 0（接管后从存档键读）
            row.Pressure = 0;

            // 专营（R5.2）：镜像期从存档键读真实专营令（纯读）；"可改道额度"按本年贸易流水预估
            row.MonopolyId = NationMonopoly.Of(k);
            try
            {
                var flow = MoneyFlow.Aggregate(k);
                bool on = !string.IsNullOrEmpty(row.MonopolyId) && NationMonopoly.Enabled();
                row.MonopolySplit = MonopolyCut(flow.TradeIn, monopolyOn: on);
            }
            catch (System.Exception) { }

            // 执行度：用本国城市控制力均值（无城市 ⇒ 用最低值 0.05，安全侧）
            float ctrl = AverageControl(k);
            row.Enforcement = Enforcement(ctrl, row.Pressure);

            return row;
        }

        /// <summary>本国城市控制力均值（与引擎共用 PolicyEnforcement 的实现，避免两份口径）。</summary>
        private static float AverageControl(Kingdom k)
        {
            return PolicyEnforcement.AverageControl(k);
        }

        /// <summary>特产种类数（R5.2 专营令可选范围；纯读，供 UI 列表用）。</summary>
        internal static int SpecialtyCount()
        {
            try { return SpecialtyCatalog.Count; }
            catch (System.Exception) { return 0; }
        }
    }
}

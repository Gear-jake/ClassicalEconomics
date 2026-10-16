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
    /// 四个机制（详见 docs/计划书/R5-内阁经济线.md）：
    ///   R5.1 国债   —— 国库缺口 need / 应付利息 PreviewInterest
    ///   R5.2 专营令 —— 该特产成交额的拆账预览（卖方实收 / 国库抽成）
    ///   R5.3 执行度 —— E 公式（控制力 × 稳定度，钳 [min,1]）
    ///   R5.4 皇店   —— 本年可投入预算 PreviewRoyalBudget
    /// </summary>
    internal static class CabinetEconomy
    {
        /// <summary>镜像结果（值类型：零分配，日志用）。</summary>
        internal struct MirrorRow
        {
            internal long KingdomId;
            internal long Treasury;
            internal long DebtNeed;              // R5.1 国库缺口（正数 = 需要举债）
            internal long DebtStock;             // R5.1 已有债务（接管后来自存档键）
            internal long InterestDue;           // R5.1 本年应付利息
            internal string MonopolyId;          // R5.2 专营特产（空 = 未启用）
            internal long MonopolySplit;         // R5.2 该特产本年成交额中"会改道国库"的部分（预览）
            internal float Enforcement;          // R5.3 执行度 E ∈ [enforce_min, 1]
            internal long RoyalBudget;           // R5.4 皇店本年可投入
            internal int Pressure;               // R5.x 民怨压力（接管后来自存档键）
        }

        // ── 【R5.0b】参数一律走配置键（18 个新键五处同步：json / UnrestConfig / ConfigCallbacks / 6 语言 / 门禁表）──
        // 兜底常量只在配置实例取不到时用（值 = 配置键默认值），保证"配置没加载"也不会崩。
        private const float FallbackDebtRate = 0.06f;        // nation_debt_rate
        private const float FallbackMonopolyRate = 0.15f;    // monopoly_rate
        private const float FallbackEnforceMin = 0.35f;      // enforce_min
        private const float FallbackEnforceControlW = 0.65f; // enforce_control_w
        private const float FallbackEnforceStabW = 0.35f;    // enforce_stability_w
        private const float FallbackPressureFull = 100f;     // pressure_full
        private const float FallbackRoyalShare = 0.25f;      // royal_venture_share

        private static float DebtRate() { var c = UnrestConfig.Instance; return c != null ? c.NationDebtRate : FallbackDebtRate; }
        private static float MonopolyRate() { var c = UnrestConfig.Instance; return c != null ? c.MonopolyRate : FallbackMonopolyRate; }
        private static float RoyalShare() { var c = UnrestConfig.Instance; return c != null ? c.RoyalVentureShare : FallbackRoyalShare; }
        private static float PressureFull() { var c = UnrestConfig.Instance; float v = c != null ? c.PressureFull : FallbackPressureFull; return v > 1f ? v : FallbackPressureFull; }

        /// <summary>R5.3 执行度：E = clamp(min + w1·control + w2·stability, min, 1)（参数全走配置）。</summary>
        internal static float Enforcement(float control, int pressure)
        {
            var cfg = UnrestConfig.Instance;
            float min = cfg != null ? cfg.EnforceMin : FallbackEnforceMin;
            float wControl = cfg != null ? cfg.EnforceControlW : FallbackEnforceControlW;
            float wStab = cfg != null ? cfg.EnforceStabilityW : FallbackEnforceStabW;
            float stability = 1f - Clamp01(pressure / PressureFull());
            float e = min + wControl * Clamp01(control) + wStab * stability;
            if (e < min) return min;
            if (e > 1f) return 1f;
            return e;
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

        /// <summary>R5.1 缺口：本期需要用钱（内帑已付 + 政策成本）减去国库余额，负数归零。</summary>
        internal static long DebtNeed(long treasury, long periodUse)
        {
            long need = periodUse - treasury;
            return need > 0L ? need : 0L;
        }

        /// <summary>R5.1 本年应付利息。</summary>
        internal static long InterestDue(long debtStock)
        {
            if (debtStock <= 0L) return 0L;
            return (long)(debtStock * DebtRate());
        }

        /// <summary>R5.4 皇店预算：国库 × share。</summary>
        internal static long RoyalBudget(long treasury)
        {
            if (treasury <= 0L) return 0L;
            return (long)(treasury * RoyalShare());
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        /// <summary>
        /// 对每个王国算一遍镜像行（**纯读**）。
        /// 调用方：<see cref="Core.Treasury.AnnualEconomy.RunYear"/> 的 CabinetMirror 阶段。
        /// </summary>
        internal static void MirrorAll(bool log)
        {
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
                    + " 缺口=" + row.DebtNeed
                    + " 债务=" + row.DebtStock
                    + " 应付息=" + row.InterestDue
                    + " 专营=" + (string.IsNullOrEmpty(row.MonopolyId) ? "无" : row.MonopolyId)
                    + " 可改道=" + row.MonopolySplit
                    + " 执行度=" + row.Enforcement.ToString("F2")
                    + " 皇店预算=" + row.RoyalBudget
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

            // 本期"需要用钱"：本年国库流出（内帑 + 工资等已在 R1 记进流水）+ 政策成本留待 R5.1 接入
            long periodUse = 0L;
            try
            {
                var flow = MoneyFlow.Aggregate(k);
                periodUse = flow.Outflow;
            }
            catch (System.Exception) { }
            row.DebtNeed = DebtNeed(row.Treasury, periodUse);

            // 债务/民怨在接管前没有存档来源 ⇒ 镜像恒 0（R5.1/R5.x 接管后从存档键读）
            row.DebtStock = 0L;
            row.InterestDue = InterestDue(row.DebtStock);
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

            row.RoyalBudget = RoyalBudget(row.Treasury);
            return row;
        }

        /// <summary>本国城市控制力均值（纯读；无城市返回 0.05 = 控制力下界）。</summary>
        private static float AverageControl(Kingdom k)
        {
            try
            {
                var cities = k.cities;
                if (cities == null || cities.Count == 0) return 0.05f;
                float sum = 0f;
                int n = 0;
                for (int i = 0; i < cities.Count; i++)
                {
                    var c = cities[i];
                    if (c == null || c.data == null) continue;
                    var d = CityEconomy.Of(c);
                    if (d == null) continue;
                    sum += d.Control;
                    n++;
                }
                return n > 0 ? sum / n : 0.05f;
            }
            catch (System.Exception)
            {
                return 0.05f;
            }
        }

        /// <summary>特产种类数（R5.2 专营令可选范围；纯读，供 UI 列表用）。</summary>
        internal static int SpecialtyCount()
        {
            try { return SpecialtyCatalog.Count; }
            catch (System.Exception) { return 0; }
        }
    }
}

using System;
namespace EconomyMod.Core.Trade
{
    /// <summary>
    /// 【Wave5 · 接缝空壳 · 线 P3「贸易政策」】贸易的政策面：关税与禁运（纯查询式，按王国对现算，不落存档）。闭环的另一半在 TradeWar.cs。
    ///
    /// **本壳供后续功能线填充，勿在此实现业务逻辑。** 接缝已替这条线准备好：
    ///   · 年度入口 <see cref="Core.NewSystems.AnnualDispatcher.RunYear"/>（挂在 AnnualEconomy.RunYear，**不新增 AnnualStage**）；
    ///   · 每帧入口 <see cref="Core.NewSystems.AnnualDispatcher.Poll"/>（仅 Caravan 用）；
    ///   · 过账唯一入口 <see cref="Core.Treasury.LedgerTransfer.Transfer"/>（守恒：付=收，缺口不补差）；
    ///   · 开关 <see cref="Models.UnrestConfig.TradePolicyEnabled"/>；换局清理由 AnnualDispatcher.Reset 调 <see cref="Reset"/>。
    ///
    /// 填写纪律：只改本文件 · 钱一律走 LedgerTransfer · 同一年重复调用返回（幂等）· 异常内吞 · 数值进 UnrestConfig。
    /// </summary>
    internal static class TradePolicy
    {
        /// <summary>模块键（诊断/计数用，稳定标识，不许改）。</summary>
        internal const string ModuleKey = "trade_policy";

        /// <summary>本模块开关（内部调参，不进设置界面）。</summary>
        internal static bool Enabled
        {
            get { return Models.UnrestConfig.Instance.TradePolicyEnabled; }
        }

        /// <summary>年度入口（空壳：门控后直接返回，不改变任何行为）。</summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) return;
            // TODO：可选年度钩子：若关税需要按年重算/缓存，在这里做；纯查询实现可以整段删掉（只删本文件的 RunYear 与调度器里那一行）。
        }

        /// <summary>
        /// 【C3 2026-11-19 实装】该国对外关税百分比：
        ///   施行禁运 → 100；施行航海法案 → 15；其余 → 5。
        /// 政策状态本来就存在 SeaTrade 里（rb_seatrade_policy），这里只做查询。
        /// </summary>
        internal static int GetTariffPercent(Kingdom k)
        {
            if (!Enabled || k == null || k.data == null) return 0;
            try
            {
                if (SeaTrade.HasPolicy(k, SeaTrade.PolicyEmbargo)) return 100;
                if (SeaTrade.HasPolicy(k, SeaTrade.PolicyNavigationAct)) return 15;
                return 5;
            }
            catch (Exception) { return 0; }
        }

        /// <summary>from 国是否对 to 国禁运：施行禁运且不是同盟/同一国。</summary>
        internal static bool IsEmbargoed(Kingdom from, Kingdom to)
        {
            if (!Enabled || from == null || to == null || from.data == null || to.data == null) return false;
            if (from == to) return false;
            try
            {
                if (!SeaTrade.HasPolicy(from, SeaTrade.PolicyEmbargo)) return false;
                var a = from.getAlliance();
                var b = to.getAlliance();
                if (a != null && b != null && a == b) return false;   // 同盟间不禁运
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>换局 / 新地图 / 热重载：清空本模块状态（空壳无状态可清）。</summary>
        internal static void Reset()
        {
        }
    }
}

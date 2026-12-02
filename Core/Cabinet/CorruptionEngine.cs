namespace EconomyMod.Core.Cabinet
{
    /// <summary>
    /// 【Wave5 · 接缝空壳 · 线 P2a「贪污」】贪污 = 已有流动点上的截留比例（市长从城账划走 / 国王从国库划走）。现成雏形 RulerEngine.TreasurySkim 已在扣「贪婪 10% / 欺诈 5%」，但钱蒸发了 ⇒ 改成走 LedgerTransfer 进国王个人账户。
    ///
    /// **本壳供后续功能线填充，勿在此实现业务逻辑。** 接缝已替这条线准备好：
    ///   · 年度入口 <see cref="Core.NewSystems.AnnualDispatcher.RunYear"/>（挂在 AnnualEconomy.RunYear，**不新增 AnnualStage**）；
    ///   · 每帧入口 <see cref="Core.NewSystems.AnnualDispatcher.Poll"/>（仅 Caravan 用）；
    ///   · 过账唯一入口 <see cref="Core.Treasury.LedgerTransfer.Transfer"/>（守恒：付=收，缺口不补差）；
    ///   · 开关 <see cref="Models.UnrestConfig.CorruptionEnabled"/>；换局清理由 AnnualDispatcher.Reset 调 <see cref="Reset"/>。
    ///
    /// 填写纪律：只改本文件 · 钱一律走 LedgerTransfer · 同一年重复调用返回（幂等）· 异常内吞 · 数值进 UnrestConfig。
    /// </summary>
    internal static class CorruptionEngine
    {
        /// <summary>模块键（诊断/计数用，稳定标识，不许改）。</summary>
        internal const string ModuleKey = "corruption";

        /// <summary>本模块开关（内部调参，不进设置界面）。</summary>
        internal static bool Enabled
        {
            get { return Models.UnrestConfig.Instance.CorruptionEnabled; }
        }

        /// <summary>年度入口（空壳：门控后直接返回，不改变任何行为）。</summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) return;
            // TODO：按 CorruptionMayorRate / CorruptionKingRate 算截留额，经 LedgerTransfer.Transfer 从城库/国库转到对应个人钱包。
        }

        /// <summary>本年截留总额（ diagnóstico / 内阁展示用；空壳恒 0）。</summary>
        internal static long EmbezzledThisYear
        {
            get { return 0L; }
        }

        /// <summary>换局 / 新地图 / 热重载：清空本模块状态（空壳无状态可清）。</summary>
        internal static void Reset()
        {
        }
    }
}

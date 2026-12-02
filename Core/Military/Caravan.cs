namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【Wave5 · 接缝空壳 · 线 P4「商队」】商队：往返制（A→B→A 循环）+ 全图上限（ CaravanPerKingdom / CaravanGlobalMax ），地图标志风格对齐国王/市长/军队（参考 NameplateGdp 与 PatchArmyLabel 的做法）。
    ///
    /// **本壳供后续功能线填充，勿在此实现业务逻辑。** 接缝已替这条线准备好：
    ///   · 年度入口 <see cref="Core.NewSystems.AnnualDispatcher.RunYear"/>（挂在 AnnualEconomy.RunYear，**不新增 AnnualStage**）；
    ///   · 每帧入口 <see cref="Core.NewSystems.AnnualDispatcher.Poll"/>（仅 Caravan 用）；
    ///   · 过账唯一入口 <see cref="Core.Treasury.LedgerTransfer.Transfer"/>（守恒：付=收，缺口不补差）；
    ///   · 开关 <see cref="Models.UnrestConfig.CaravanEnabled"/>；换局清理由 AnnualDispatcher.Reset 调 <see cref="Reset"/>。
    ///
    /// 填写纪律：只改本文件 · 钱一律走 LedgerTransfer · 同一年重复调用返回（幂等）· 异常内吞 · 数值进 UnrestConfig。
    /// </summary>
    internal static class Caravan
    {
        /// <summary>模块键（诊断/计数用，稳定标识，不许改）。</summary>
        internal const string ModuleKey = "caravan";

        /// <summary>本模块开关（内部调参，不进设置界面）。</summary>
        internal static bool Enabled
        {
            get { return Models.UnrestConfig.Instance.CaravanEnabled; }
        }

        /// <summary>年度入口（空壳：门控后直接返回，不改变任何行为）。</summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) return;
            // 【2026-11-16】已接线：生成陆商单位（原版单位资产 clone + 原版寻路）
            try { Trade.MerchantUnits.SpawnYear(year); } catch (System.Exception) { }
        }

        /// <summary>每帧轻量轮询（移动/到站结算）。**必须内含早退**，常态开销接近零。</summary>
        internal static void Poll()
        {
            if (!Enabled) return;
            try { Trade.MerchantUnits.Poll(); } catch (System.Exception) { }
        }

        /// <summary>换局 / 新地图 / 热重载：清空本模块状态（空壳无状态可清）。</summary>
        internal static void Reset()
        {
            try { Trade.MerchantUnits.Reset(); } catch (System.Exception) { }
        }
    }
}

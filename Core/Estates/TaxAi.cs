namespace EconomyMod.Core.Estates
{
    /// <summary>
    /// 【Wave5 · 接缝空壳 · 线 P0「AI 逐城税率」】AI 国家每年的逐城税率决策（对标经济新生 EstateEngine.RunKingAi：国库档位 + 民安 + 民怨 + 控制力 + 城富 → clamp ±3，贵族×2/市民×3/平民×1/士兵×1，0~0.60，平民保底 0.10，玩家国跳过）。没有阶层满意度表 ⇒ 用 Actor.getHappiness() 按阶层求人均替代。
    ///
    /// **本壳供后续功能线填充，勿在此实现业务逻辑。** 接缝已替这条线准备好：
    ///   · 年度入口 <see cref="Core.NewSystems.AnnualDispatcher.RunYear"/>（挂在 AnnualEconomy.RunYear，**不新增 AnnualStage**）；
    ///   · 每帧入口 <see cref="Core.NewSystems.AnnualDispatcher.Poll"/>（仅 Caravan 用）；
    ///   · 过账唯一入口 <see cref="Core.Treasury.LedgerTransfer.Transfer"/>（守恒：付=收，缺口不补差）；
    ///   · 开关 <see cref="Models.UnrestConfig.TaxAiEnabled"/>；换局清理由 AnnualDispatcher.Reset 调 <see cref="Reset"/>。
    ///
    /// 填写纪律：只改本文件 · 钱一律走 LedgerTransfer · 同一年重复调用返回（幂等）· 异常内吞 · 数值进 UnrestConfig。
    /// </summary>
    internal static class TaxAi
    {
        /// <summary>模块键（诊断/计数用，稳定标识，不许改）。</summary>
        internal const string ModuleKey = "tax_ai";

        /// <summary>本模块开关（内部调参，不进设置界面）。</summary>
        internal static bool Enabled
        {
            get { return Models.UnrestConfig.Instance.TaxAiEnabled; }
        }

        /// <summary>年度入口（空壳：门控后直接返回，不改变任何行为）。</summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) return;
            // TODO：按城 × 阶层算 AI 税率调整量，写 CityTreasury.SetTaxRate；钱不在这里动（税流由 PatchTaxFlow 结算）。
        }

        /// <summary>换局 / 新地图 / 热重载：清空本模块状态（空壳无状态可清）。</summary>
        internal static void Reset()
        {
        }
    }
}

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

        /// <summary>
        /// 年度入口（门控后直接返回，不改变任何行为）。
        ///
        /// 【2026-12-12 · 冲突裁决 · 让位】AW3（春秋）的 `core/lineage/CorruptionService` 在城市经济服务里
        /// 已经在扣它的腐败（输入就是它自己的 TAX_VALUE + gold/pop）。我们若再扣一遍，玩家同一笔税被扣两次，
        /// 而且它的输入是我们投影过去的数 ⇒ 两套腐败分互相追随。裁决：<see cref="Core.Compat.ConflictRules.YieldCorruption"/>
        /// 为真时本引擎**整年返回 0**（截留额恒 0），日志只打一次。
        /// </summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) return;
            if (Core.Compat.ConflictRules.YieldCorruption)
            {
                Core.Compat.ConflictRules.NoteOnce("corruption_yield_aw3", "[让位] AW3 在场 ⇒ 我们的腐败扣款停用");
                return;   // 本年截留额 = 0（并发的 EmbezzledThisYear 也恒 0）
            }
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

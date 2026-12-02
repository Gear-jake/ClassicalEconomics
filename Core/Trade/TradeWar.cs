using System;
namespace EconomyMod.Core.Trade
{
    /// <summary>
    /// 【Wave5 · 接缝空壳 · 线 P3「贸易战」】贸易的战面：被课高关税 → 累积敌意 → 提关税反制 → 禁运 → 贸易战当宣战理由。挂点为 NationDiplomacy.DeclareWar / StartWarBetween（只挂宣战理由，不改外交主流程）。
    ///
    /// **本壳供后续功能线填充，勿在此实现业务逻辑。** 接缝已替这条线准备好：
    ///   · 年度入口 <see cref="Core.NewSystems.AnnualDispatcher.RunYear"/>（挂在 AnnualEconomy.RunYear，**不新增 AnnualStage**）；
    ///   · 每帧入口 <see cref="Core.NewSystems.AnnualDispatcher.Poll"/>（仅 Caravan 用）；
    ///   · 过账唯一入口 <see cref="Core.Treasury.LedgerTransfer.Transfer"/>（守恒：付=收，缺口不补差）；
    ///   · 开关 <see cref="Models.UnrestConfig.TradeWarEnabled"/>；换局清理由 AnnualDispatcher.Reset 调 <see cref="Reset"/>。
    ///
    /// 填写纪律：只改本文件 · 钱一律走 LedgerTransfer · 同一年重复调用返回（幂等）· 异常内吞 · 数值进 UnrestConfig。
    /// </summary>
    internal static class TradeWar
    {
        /// <summary>模块键（诊断/计数用，稳定标识，不许改）。</summary>
        internal const string ModuleKey = "trade_war";

        /// <summary>本模块开关（内部调参，不进设置界面）。</summary>
        internal static bool Enabled
        {
            get { return Models.UnrestConfig.Instance.TradeWarEnabled; }
        }

        /// <summary>年度入口（空壳：门控后直接返回，不改变任何行为）。</summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) return;
            // TODO：按王国对算敌意累积与升级（关税战→禁运→贸易战），结果经 TradePolicy.IsEmbargoed 对外生效，并在宣战理由处对接。
        }

        /// <summary>
        /// 【C3 2026-11-19 实装】两国是否处于贸易战：
        ///   ①正在交战（存在未分胜负的战争且双方都参与）→ 是；
        ///   ②任一方对另一方禁运 → 是。
        /// 纯查询，不落存档。
        /// </summary>
        internal static bool IsTradeWar(Kingdom a, Kingdom b)
        {
            if (!Enabled || a == null || b == null || a.data == null || b.data == null || a == b) return false;
            try
            {
                if (AtWar(a, b)) return true;
                if (TradePolicy.IsEmbargoed(a, b) || TradePolicy.IsEmbargoed(b, a)) return true;
                return false;
            }
            catch (Exception) { return false; }
        }

        private static bool AtWar(Kingdom a, Kingdom b)
        {
            try
            {
                var wars = World.world != null ? World.world.wars : null;
                if (wars == null || wars.list == null) return false;
                for (int i = 0; i < wars.list.Count; i++)
                {
                    var w = wars.list[i];
                    if (w == null || w.data == null) continue;
                    if (w.data.winner != WarWinner.Nobody) continue;
                    if (w.hasKingdom(a) && w.hasKingdom(b)) return true;
                }
                return false;
            }
            catch (Exception) { return false; }
        }

        /// <summary>换局 / 新地图 / 热重载：清空本模块状态（空壳无状态可清）。</summary>
        internal static void Reset()
        {
        }
    }
}

using System;

namespace EconomyMod.Core.NewSystems
{
    /// <summary>把既有模块的 RunYear 包成阶段（架构⑥）。只转发，不含业务。</summary>
    internal sealed class DelegateStage : IAnnualStage
    {
        private readonly string _id;
        private readonly int _order;
        private readonly Func<bool> _enabled;
        private readonly Action<int> _run;

        internal DelegateStage(string id, int order, Func<bool> enabled, Action<int> run)
        {
            _id = id;
            _order = order;
            _enabled = enabled;
            _run = run;
        }

        public string Id { get { return _id; } }
        public int Order { get { return _order; } }
        public bool Enabled { get { return _enabled == null || _enabled(); } }
        public void Run(YearContext ctx) { _run(ctx.Year); }
    }

    /// <summary>阶段登记表：启动时一次注册（顺序即 Order）。</summary>
    internal static class AnnualStageTable
    {
        private static bool _registered;

        internal static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            try
            {
                // 60 海运、70 城邦公债、80 物价、90 税AI、100 贪腐、110 稳定、120 贸易政策、130 贸易战、140 船只收缴、150 商队
                AnnualStages.Register(new DelegateStage("SeaTrade", 60, () => Trade.SeaTrade.Enabled, y => Trade.SeaTrade.RunYear(y)));
                AnnualStages.Register(new DelegateStage("CityBond", 70, () => EconomyMod.Core.Finance.CityBond.Count > 0, y => EconomyMod.Core.Finance.CityBond.RunYear(y)));
                AnnualStages.Register(new DelegateStage("PriceLevel", 80, () => EconomyMod.Core.Market.PriceLevel.Enabled, y => EconomyMod.Core.Market.PriceLevel.RunYear(y)));
                AnnualStages.Register(new DelegateStage("TaxAi", 90, () => Estates.TaxAi.Enabled, y => Estates.TaxAi.RunYear(y)));
                AnnualStages.Register(new DelegateStage("Corruption", 100, () => Cabinet.CorruptionEngine.Enabled, y => Cabinet.CorruptionEngine.RunYear(y)));
                AnnualStages.Register(new DelegateStage("Stability", 110, () => Unrest.StabilityEngine.Enabled, y => Unrest.StabilityEngine.RunYear(y)));
                AnnualStages.Register(new DelegateStage("TradePolicy", 120, () => Trade.TradePolicy.Enabled, y => Trade.TradePolicy.RunYear(y)));
                AnnualStages.Register(new DelegateStage("TradeWar", 130, () => Trade.TradeWar.Enabled, y => Trade.TradeWar.RunYear(y)));
                AnnualStages.Register(new DelegateStage("BoatLoot", 140, () => true, y => Military.BoatLootSweep.RunYear(y)));
                AnnualStages.Register(new DelegateStage("Caravan", 150, () => Military.Caravan.Enabled, y => Military.Caravan.RunYear(y)));
                // 【2026-11-30】世界大事播报（灭国/城陷/国王去世，只记新闻、不产生抉择）
                AnnualStages.Register(new News.WorldNewsWatcher());
                // 【2026-11-30 信任度】国王信任：年度涨跌 + 王命状态机。
                //   Order=190 排在所有经济/外交阶段之后：信任要读的是**今年已经结算完**的收支与稳定度，
                //   提前跑会永远比经济慢一年（去年数据），而且王命判定要用本年国库。
                //   Enabled 走 TrustEngine.Enabled（内部已读 UnrestConfig.RoyalTrustEnabled），关掉时整段跳过。
                AnnualStages.Register(new DelegateStage("RoyalTrust", 190, () => Trust.TrustEngine.Enabled, y => Trust.TrustEngine.RunYear(y)));
            }
            catch (Exception) { }
        }
    }
}

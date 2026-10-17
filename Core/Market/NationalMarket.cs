using System;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Core.Cabinet;
using EconomyMod.Core.Data;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core.Market
{
    /// <summary>
    /// 【R4】国家市场：国内的城际特产流通与**城市金库结算**（计划书 §四）。
    ///
    /// 枚举方式（已核实，不猜）：<b>自上而下</b>遍历王国再取 <c>Kingdom.cities</c>
    /// （<c>Kingdom.cities</c> 是 public，R3 的 ControlEngine.ComputeKingdom 同款用法）；
    /// 注意 <c>City.kingdom</c> 是 internal，程序集访问不到，**禁止**从城市反查王国。
    ///
    /// 其余已核实 API：
    /// - 金库：<see cref="CityTreasury.Withdraw"/>/<see cref="CityTreasury.Deposit"/>（带 FlowKind 与原因）；
    /// - 流水：<see cref="MoneyFlow.Record"/>（NanoObject 两端 + FlowKind.Trade，已接入聚合）；
    /// - 原料：原版 <c>City.getResourcesAmount(id)</c> / <c>City.takeResource(id,n)</c>；
    /// - 人口：<c>City.units.Count</c>；
    /// - 特产库存：计划书 §三 授权的备选路线 —— 不进资源系统，只做城市侧计数
    ///   （<see cref="CityEconomyData.SpecialtyStock"/>；资源实体化留待扩展层）。
    ///
    /// 只做国内贸易（计划书 §十 禁忌：不跨王国）；不做商队实体，纯抽象结算；每步 try/catch。
    /// </summary>
    internal static class NationalMarket
    {
        /// <summary>本年度成交笔数（诊断用）。</summary>
        internal static int LastYearTrades;
        /// <summary>本年度成交金额（诊断用；守恒断言买卖两侧都等于它）。</summary>
        internal static long LastYearVolume;

        /// <summary>【R5.2】本年经专营令改道进国库的成交额（拆账额，非新钱）。</summary>
        internal static long LastYearMonopolyCut;

        /// <summary>【R5.4】本年皇店售出总额（国库进款）。</summary>
        internal static long LastYearRoyalSales;

        // 池化（零分配）
        private static readonly List<City> _supply = new List<City>(64);
        private static readonly List<City> _demand = new List<City>(64);
        private static readonly List<City> _cities = new List<City>(256);
        private static readonly Dictionary<string, List<City>> _bySpecialty = new Dictionary<string, List<City>>(16);

        /// <summary>年度入口：先分配（城市侧）与产出，再结算城际贸易。由 AnnualEconomy 的 NationalTrade 阶段调用。</summary>
        internal static void RunYear(int year)
        {
            LastYearTrades = 0;
            LastYearVolume = 0;
            LastYearMonopolyCut = 0;
            LastYearRoyalSales = 0;
            try
            {
                var world = World.world;
                if (world == null || world.cities == null) return;
                var all = world.cities.list;
                if (all == null || all.Count == 0) return;

                int assigned = AssignSpecialties(all);
                PerfCounters.AddCount("specialty.assigned", assigned);
                Produce(all);
                { int tot = 0; for (int ci = 0; ci < all.Count; ci++) { var cc = all[ci]; if (cc != null) tot += CityEconomy.Of(cc).SpecialtyStock; } PerfCounters.NotePeak("specialty.stockTotal", tot); }
                Settle();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[经济][R4] NationalMarket.RunYear 异常: " + e.Message);
            }
        }

        /// <summary>
        /// 特产分配（计划书 §二）：对还没有特产的城市，按所在 biome **确定性**选定一个并写入存档键。
        /// 只对未分配的城市做（幂等）；未匹配到任何 biome 关键词的城市保持无特产，并（verbose 时）
        /// 打一行日志暴露真实 biome id，便于后续收紧关键词表。
        /// </summary>
        internal static int AssignSpecialties(List<City> cities)
        {
            int assigned = 0;
            bool log = UnrestConfig.Instance.LogToWorldLog;
            for (int i = 0; i < cities.Count; i++)
            {
                var city = cities[i];
                if (city == null) continue;
                try
                {
                    if (!string.IsNullOrEmpty(CityEconomy.GetSpecialty(city))) continue;
                    var tile = city.getTile();
                    var biome = tile != null ? tile.getBiome() : null;
                    string biomeId = biome != null ? biome.id : null;
                    var def = SpecialtyCatalog.MatchByBiomeId(biomeId);
                    if (def == null)
                    {
                        if (log && !string.IsNullOrEmpty(biomeId)) Debug.Log("[经济][R4] 未匹配 biome: " + biomeId);
                        continue;
                    }
                    CityEconomy.SetSpecialty(city, def.Id);
                    assigned++;
                }
                catch (Exception) { }
            }
            return assigned;
        }
        /// <summary>年度产出（计划书 §二）：产出 = 基数 × (1 + 人口/200) × 控制力；加工类先扣原料，不足按比例减产。</summary>
        private static void Produce(List<City> cities)
        {
            for (int i = 0; i < cities.Count; i++)
            {
                var city = cities[i];
                if (city == null) continue;
                try
                {
                    var def = SpecialtyCatalog.Lookup(CityEconomy.GetSpecialty(city));
                    if (def == null) continue;

                    int pop = city.units != null ? city.units.Count : 0;
                    float control = CityEconomy.Of(city).Control;
                    int want = SpecialtyCatalog.OutputOf(def, pop, control);
                    if (want <= 0) continue;

                    if (def.IsProcessed)
                    {
                        int limit = want;
                        for (int k = 0; k < def.InputResources.Length; k++)
                        {
                            int need = def.InputAmounts[k];
                            if (need <= 0) continue;
                            int possible = SafeAmount(city, def.InputResources[k]) / need;
                            if (possible < limit) limit = possible;
                        }
                        if (limit <= 0) continue;                       // 原料不足 → 本年不产
                        for (int k = 0; k < def.InputResources.Length; k++)
                        {
                            int need = def.InputAmounts[k];
                            if (need <= 0) continue;
                            try { city.takeResource(def.InputResources[k], need * limit); } catch (Exception) { }
                        }
                        want = limit;
                    }

                    CityEconomy.Of(city).SpecialtyStock += want;
                    PerfCounters.AddCount("specialty.produced", want);
                }
                catch (Exception) { }
            }
        }

        /// <summary>逐王国结算（计划书 §四）：每城每年至多 national_trade_max_per_city 单；买方出账 == 卖方进账。</summary>
        private static void Settle()
        {
            int perCity = UnrestConfig.Instance.NationalTradeMaxPerCity;
            if (perCity < 1) perCity = 1;
            float factor = UnrestConfig.Instance.SpecialtyScarcityFactor;
            float maxMult = UnrestConfig.Instance.SpecialtyPriceMax;

            List<Kingdom> kingdoms;
            try { kingdoms = GameHelpers.KingdomSnapshot(); } catch (Exception) { return; }
            if (kingdoms == null) return;

            for (int k = 0; k < kingdoms.Count; k++)
            {
                var kingdom = kingdoms[k];
                if (kingdom == null) continue;
                try
                {
                    var cities = kingdom.cities;                        // public（已核实）
                    if (cities == null || cities.Count < 2) continue;
                    SettleKingdom(kingdom, cities, perCity, factor, maxMult);
                }
                catch (Exception) { }
            }
        }

        private static void SettleKingdom(Kingdom kingdom, List<City> group, int perCity, float factor, float maxMult)
        {
            // 供给：有特产且库存 > 0 的城，按特产 id 归类
            _bySpecialty.Clear();
            for (int i = 0; i < group.Count; i++)
            {
                var c = group[i];
                if (c == null) continue;
                if (CityEconomy.Of(c).SpecialtyStock <= 0) continue;
                string id = CityEconomy.GetSpecialty(c);
                if (string.IsNullOrEmpty(id)) continue;
                List<City> list;
                if (!_bySpecialty.TryGetValue(id, out list)) { list = new List<City>(8); _bySpecialty[id] = list; }
                list.Add(c);
            }
            if (_bySpecialty.Count == 0) return;

            int tradesLeft = perCity * group.Count;                     // 每城每年单数上限（全王国额度）
            foreach (var kv in _bySpecialty)
            {
                var def = SpecialtyCatalog.Lookup(kv.Key);
                if (def == null) continue;
                _supply.Clear();
                _supply.AddRange(kv.Value);

                // 需求：同王国里不产该特产的城
                _demand.Clear();
                for (int i = 0; i < group.Count; i++)
                {
                    var c = group[i];
                    if (c == null) continue;
                    if (string.Equals(CityEconomy.GetSpecialty(c), kv.Key, StringComparison.Ordinal)) continue;
                    _demand.Add(c);
                }
                if (_demand.Count == 0) continue;                        // 无买家 → 库存累积（次年稀缺度自然下降 → 价降）

                float mult = SpecialtyCatalog.ScarcityMultiplier(_demand.Count, _supply.Count, factor, maxMult);
                int price = SpecialtyCatalog.PriceOf(def, mult);
                if (price <= 0) continue;

                // ── 【R5.4 王室专营】皇店（国库的钱买的货）是**优先卖家**：先卖皇店的，再轮到城市卖家 ──
                if (RoyalVenture.HasStockFor(kingdom, def.Id))
                {
                    for (int d = 0; d < _demand.Count; d++)
                    {
                        if (tradesLeft <= 0) return;
                        var rBuyer = _demand[d];
                        if (rBuyer == null) continue;
                        float rControl = CityEconomy.Of(rBuyer).Control;
                        long royalPaid = RoyalVenture.SellOnce(kingdom, def.Id, rBuyer, price, rControl);
                        if (royalPaid <= 0L) continue;                      // 买方没钱 ⇒ 换下一买家
                        LastYearRoyalSales += royalPaid;
                        LastYearTrades++;
                        LastYearVolume += royalPaid;
                        tradesLeft--;
                        break;                                              // 每城每年一单
                    }
                }

                for (int s = 0; s < _supply.Count; s++)
                {
                    var seller = _supply[s];
                    if (seller == null) continue;
                    var sData = CityEconomy.Of(seller);
                    if (sData.SpecialtyStock <= 0) continue;

                    int qty = sData.SpecialtyStock / 2;                  // 计划书：量 = 库存×0.5（不足 1 则清空）
                    if (qty < 1) qty = sData.SpecialtyStock;

                    for (int d = 0; d < _demand.Count; d++)
                    {
                        if (tradesLeft <= 0) return;
                        var buyer = _demand[d];
                        if (buyer == null || buyer == seller) continue;

                        float bControl = CityEconomy.Of(buyer).Control;
                        if (bControl < 0f) bControl = 0f;
                        if (bControl > 1f) bControl = 1f;
                        long amount = (long)Math.Round(qty * (double)price * bControl);   // 边城购买力打折
                        if (amount <= 0) continue;

                        int paid = CityTreasury.Withdraw(buyer, amount, FlowKind.Trade, "特产:" + kv.Key);
                        if (paid <= 0) continue;                         // 买方没钱 → 换下一买家

                        // ── 【R5.2 专营令】拆同一笔钱（不是新造）：卖方少收、国库抽成 ──
                        // 守恒铁律：Withdraw(买方, paid) == Deposit(卖方, paid-cut) + Deposit(国库, cut)
                        // 两笔存入各自用"余额差"复核；对不上就把差额退回买方（绝不凭空造钱/销钱）。
                        // 王国对象由 RunYear 传入（工程明令：City.kingdom 是 internal，禁止从城市反查王国）
                        bool monopolyOn = NationMonopoly.IsActiveFor(kingdom, def.Id);
                        long cut = NationMonopoly.CutOf(paid, monopolyOn);
                        long toSeller = paid - cut;

                        int got = CityTreasury.Deposit(seller, (int)toSeller, FlowKind.Trade, "特产:" + kv.Key);
                        if (got != toSeller)
                        {
                            // 极不可能（Deposit 只受 int 上限约束）；差额退回买方以保持守恒
                            try { CityTreasury.Deposit(buyer, (int)(toSeller - got), FlowKind.Trade, "特产:退款"); } catch (Exception) { }
                        }
                        if (cut > 0L)
                        {
                            long gotK = KingdomTreasury.Deposit(kingdom, cut, FlowKind.Monopoly, "专营:" + kv.Key);
                            if (gotK != cut)
                            {
                                // 国库实收不足（例如金额上限）⇒ 差额退回买方，守恒不破
                                try { CityTreasury.Deposit(buyer, (int)(cut - gotK), FlowKind.Monopoly, "专营:退款"); } catch (Exception) { }
                            }
                            try { MoneyFlow.Record(buyer, kingdom, cut, FlowKind.Monopoly, def.Id); } catch (Exception) { }
                            // 与民争利 ⇒ 生产城所在国每年民怨上升（每城每年一次，走共同通道）
                            try { CabinetPressure.Add(kingdom, (int)Math.Round(NationMonopoly.PressurePerCity())); } catch (Exception) { }
                            LastYearMonopolyCut += cut;
                        }

                        sData.SpecialtyStock -= qty;
                        CityEconomy.Of(buyer).SpecialtyStock += qty;
                        try { MoneyFlow.Record(buyer, seller, toSeller, FlowKind.Trade, def.Id); } catch (Exception) { }

                        LastYearTrades++;
                        LastYearVolume += paid;
                        tradesLeft--;
                        break;                                           // 每城每年一单
                    }
                }
            }
        }

        private static int SafeAmount(City city, string resourceId)
        {
            try { return city.getResourcesAmount(resourceId); } catch (Exception) { return 0; }
        }

        /// <summary>世界卸载/重载时清空池化数据（避免跨存档残留）；由世界清理路径调用。</summary>
        internal static void ClearWorldReferences()
        {
            _supply.Clear();
            _demand.Clear();
            _cities.Clear();
            _bySpecialty.Clear();
            LastYearTrades = 0;
            LastYearVolume = 0;
            LastYearMonopolyCut = 0;
            LastYearRoyalSales = 0;
        }
    }
}

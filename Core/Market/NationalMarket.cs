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

        // ── 【2026-10-17 特产分配修复】池化容器（年度调用，零分配） ──
        /// <summary>当前分配规则版本：旧存档（版本落后）会被重算一次。</summary>
        internal const int SpecialtyAssignmentVersion = 2;

        /// <summary>采样半径：以城市中心为原点取 (2r+1)² 格做 biome 直方图（5 ⇒ 11×11=121 格）。</summary>
        internal const int SampleRadius = 5;

        /// <summary>biome id → 采样格数（当前城市）。</summary>
        private static readonly Dictionary<string, int> _hist = new Dictionary<string, int>(16, StringComparer.Ordinal);
        /// <summary>特产 id → 本王国已分配城数（多样性上限用）。</summary>
        private static readonly Dictionary<string, int> _assignedCount = new Dictionary<string, int>(16, StringComparer.Ordinal);
        /// <summary>因多样性上限被排除的特产下标。</summary>
        private static readonly HashSet<int> _banned = new HashSet<int>();
        /// <summary>已经报过"未登记 biome"的 id（每个只报一次）。</summary>
        private static readonly HashSet<string> _loggedUnknown = new HashSet<string>(StringComparer.Ordinal);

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

                // 【道路连接 ①】年度刷新一次"每城路岛"缓存（只读原版 road_island，O(城数)，此后全年读字典）
                try { Core.Control.RoadLink.ComputeAll(); } catch (Exception) { }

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
        /// 特产分配（计划书 §二 + 2026-10-17 修复）。
        ///
        /// 规则：
        ///   ① **周边地形直方图**：以城市中心为原点采样 <see cref="SampleRadius"/> 格半径内的 biome，
        ///      按"该 biome 出现次数"给 8 种特产打分，取分最高者（同分取目录靠前者 ⇒ 确定性）。
        ///      只看中心那一格是实机 bug 的根源（中心多落在默认地面 ⇒ 全图城市同一种特产）。
        ///   ② **王国多样性上限**：同一种特产最多分给 <c>max(1, 城数/3)</c> 座城；到上限就退到次优，
        ///      保证供需两端都有货（否则 10 城全产麦酒 ⇒ 其余 7 种供给 0、一笔贸易都做不成）。
        ///   ③ **一次性迁移**：旧规则（关键词 + 单格）已经写进存档的分配会按新规则重算一次，
        ///      版本标记写在 <see cref="SaveSchema.CitySpecialtyVersion"/>；重算时**清掉旧库存**
        ///      （那是按错误规则攒出来的、且没有买家的死库存）。
        ///   ④ 未登记 biome（游戏新增 / 事件地形）只在 verbose 下**每个 id 打一次**日志，不再刷屏。
        /// </summary>
        internal static int AssignSpecialties(List<City> cities)
        {
            int assigned = 0;
            bool log = UnrestConfig.Instance.LogToWorldLog;
            _assignedCount.Clear();
            _banned.Clear();

            // 先统计"已经确定下来的"分配（待迁移的城市不参与计数，避免自己把自己顶到上限）
            for (int i = 0; i < cities.Count; i++)
            {
                var c = cities[i];
                if (c == null) continue;
                if (NeedsAssign(c)) continue;
                string id = CityEconomy.GetSpecialty(c);
                if (!string.IsNullOrEmpty(id)) BumpCount(id);
            }

            int cap = DiversityCap(cities.Count);
            for (int i = 0; i < cities.Count; i++)
            {
                var city = cities[i];
                if (city == null) continue;
                try
                {
                    if (!NeedsAssign(city)) continue;

                    SampleBiomeHistogram(city, SampleRadius);
                    if (_hist.Count == 0) continue;

                    // 多样性上限：把已达上限的特产排除掉再选
                    _banned.Clear();
                    for (int d = 0; d < SpecialtyCatalog.Count; d++)
                    {
                        var dd = SpecialtyCatalog.At(d);
                        if (dd == null) continue;
                        if (CountOf(dd.Id) >= cap) _banned.Add(d);
                    }

                    int score;
                    var def = SpecialtyCatalog.PickByHistogram(_hist, _banned, out score);
                    if (def == null)
                    {
                        // 全被上限挡住 ⇒ 放开上限，至少给一个（保证城市有产业）
                        def = SpecialtyCatalog.PickByHistogram(_hist, null, out score);
                    }
                    if (def == null)
                    {
                        LogUnknownBiome(city, log);
                        continue;
                    }

                    string old = CityEconomy.GetSpecialty(city);
                    if (!string.Equals(old, def.Id, StringComparison.Ordinal))
                    {
                        var data = CityEconomy.Of(city);
                        if (data != null) data.SpecialtyStock = 0;   // 旧规则攒下的死库存作废
                        CityEconomy.SetSpecialty(city, def.Id);
                    }
                    CityEconomy.SetSpecialtyVersion(city, SpecialtyAssignmentVersion);
                    BumpCount(def.Id);
                    assigned++;

                    if (log) Debug.Log("[经济][R4] 特产分配: " + GameHelpers.SafeCityName(city)
                        + " → " + def.Id + "（地形得分 " + score + "，上限 " + cap + "）");
                }
                catch (Exception) { }
            }
            return assigned;
        }

        /// <summary>该城是否需要（重新）分配：没有特产，或特产是旧规则写的（版本号落后）。</summary>
        private static bool NeedsAssign(City city)
        {
            if (city == null) return false;
            if (string.IsNullOrEmpty(CityEconomy.GetSpecialty(city))) return true;
            return CityEconomy.GetSpecialtyVersion(city) < SpecialtyAssignmentVersion;
        }

        /// <summary>多样性上限：每种特产最多分给约 1/3 的城（至少 1 座）。</summary>
        internal static int DiversityCap(int cityCount)
        {
            if (cityCount <= 0) return 1;
            int cap = (cityCount + 2) / 3;
            return cap < 1 ? 1 : cap;
        }

        private static void BumpCount(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            int n;
            _assignedCount.TryGetValue(id, out n);
            _assignedCount[id] = n + 1;
        }

        private static int CountOf(string id)
        {
            int n;
            if (string.IsNullOrEmpty(id) || !_assignedCount.TryGetValue(id, out n)) return 0;
            return n;
        }

        /// <summary>采样城市周边 biome 直方图（半径内所有格；池化字典，零分配）。</summary>
        private static void SampleBiomeHistogram(City city, int radius)
        {
            _hist.Clear();
            var world = World.world;
            if (world == null) return;
            var center = city.getTile();
            if (center == null) return;

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    WorldTile t;
                    try { t = world.GetTile(center.x + dx, center.y + dy); }
                    catch (Exception) { continue; }
                    if (t == null) continue;
                    BiomeAsset biome;
                    try { biome = t.getBiome(); }
                    catch (Exception) { continue; }
                    if (biome == null || string.IsNullOrEmpty(biome.id)) continue;
                    int n;
                    _hist.TryGetValue(biome.id, out n);
                    _hist[biome.id] = n + 1;
                }
            }
        }

        /// <summary>未登记 biome 只报一次（每个 id），避免每年刷屏。</summary>
        private static void LogUnknownBiome(City city, bool log)
        {
            if (!log) return;
            var center = city.getTile();
            var biome = center != null ? center.getBiome() : null;
            string id = biome != null ? biome.id : null;
            if (string.IsNullOrEmpty(id)) return;
            if (!_loggedUnknown.Add(id)) return;
            Debug.Log("[经济][R4] 未匹配 biome: " + id + "（目录未登记，该城无特产；已登记清单见 SpecialtyCatalog）");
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
                        long amount = (long)Math.Round(qty * (double)price * bControl
                            * Core.Control.RoadLink.TradeFactor(seller, buyer));   // 【道路①】运力因子（同路岛 1.0 / 无路 0.80）：只缩放成交额，守恒结构不变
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
            _hist.Clear();
            _assignedCount.Clear();
            _banned.Clear();
            _loggedUnknown.Clear();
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

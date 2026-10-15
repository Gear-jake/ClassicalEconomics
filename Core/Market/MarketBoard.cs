using System;
using System.Collections.Generic;
using EconomyMod.Core.Data;
using EconomyMod.Core.Estates;
using EconomyMod.Models;

namespace EconomyMod.Core.Market
{
    /// <summary>单个特产在某王国里的行情快照（只读；UI 展示用）。</summary>
    internal struct SpecialtyQuote
    {
        /// <summary>特产 id（<c>beer</c> 等）。</summary>
        internal string Id;
        /// <summary>本地化名键（<c>specialty_beer</c>）。</summary>
        internal string NameKey;
        /// <summary>基准价（目录内常量）。</summary>
        internal int BasePrice;
        /// <summary>王国价 = 基准价 × 稀缺倍数。口径与 <c>NationalMarket.SettleKingdom</c> 完全一致。</summary>
        internal int Price;
        /// <summary>稀缺倍数（已钳制到 [1, specialty_price_max]）。</summary>
        internal float Scarcity;
        /// <summary>王国内"有库存的供给城"数（与结算口径一致）。</summary>
        internal int SupplyCities;
        /// <summary>王国内"不产该特产的买家城"数。</summary>
        internal int DemandCities;
        /// <summary>王国总库存（本城之外的也算）。</summary>
        internal int KingdomStock;
        /// <summary>加工类（吃原版原料）。</summary>
        internal bool IsProcessed;
    }

    /// <summary>单城本地市场的只读快照（食物口径 + 该城特产）。</summary>
    internal struct CityQuote
    {
        /// <summary>食物供给（<c>countFoodTotal</c>；0 已被 SupplyFloor 兜底）。</summary>
        internal float Supply;
        /// <summary>食物需求（阶层加权，退化为人均）。</summary>
        internal float Demand;
        /// <summary>本地食物价（缓存的平滑值；未定价 = 0）。</summary>
        internal float Price;
        /// <summary>食物库存原值（未兜底，展示用）。</summary>
        internal int FoodStock;
        /// <summary>满足率（0~1；需求 ≤ 0 时记 1）。</summary>
        internal float MeetRate;
    }

    /// <summary>单城阶层/税基/财富的只读快照。</summary>
    internal struct CityEstateQuote
    {
        /// <summary>4 阶层人口（未分类时为 null）。</summary>
        internal int[] Pop;
        /// <summary>人口合计（阶层数据缺失时退回原版人口）。</summary>
        internal int TotalPop;
        /// <summary>税基 = Σ(阶层人口 × 该阶层应税能力) × 控制力。</summary>
        internal long TaxBase;
        /// <summary>市场价值口径财富 = 特产库存×王国价 + 食物库存×本地价 + 金币库存。</summary>
        internal long Wealth;
        /// <summary>控制力（0~1）。</summary>
        internal float Control;
    }

    /// <summary>
    /// 【§6.1】城市侧面板 / 王国面板的**只读数据源**。
    ///
    /// 纪律（与 <see cref="LocalMarket"/> 同款「镜像」承诺）：
    ///   · 本类**只读游戏状态**，一个写调用都没有（不改库存、不动金库、不写存档）；
    ///   · 全部计算复用既有引擎口径 —— 食物供需取 <see cref="LocalMarket"/>，
    ///     特产定价取 <see cref="SpecialtyCatalog"/> 的同一公式与同一 config 参数，
    ///     因此面板上的数字与年度结算里的数字**是同一套**；
    ///   · 自上而下遍历 <c>Kingdom.cities</c>（public）；**禁止**从城市反查王国
    ///     （<c>City.kingdom</c> 是 internal，程序集访问不到）。
    ///
    /// 行数上限沿用「经济重生」的口径（<see cref="MaxRows"/> = 24），当前目录只有 8 种特产 + 食物，
    /// 但排序/截断逻辑按 24 行写成，扩目录时不用改 UI。
    /// </summary>
    internal static class MarketBoard
    {
        /// <summary>市场表行数上限（照「经济重生」口径：最多 24 行，按需求降序）。</summary>
        internal const int MaxRows = 24;

        // 池化：面板刷新频繁，避免每次刷新分配
        //   · _board 只给 PriceOf 内部用（调用方拿不到，避免"遍历中被覆盖"）；
        //   · _cities 是本类内部的城市暂存，每次查询重建。
        private static readonly List<SpecialtyQuote> _board = new List<SpecialtyQuote>(16);
        private static readonly List<City> _cities = new List<City>(256);

        /// <summary>本类持有的池化数据在世界卸载时清空（避免跨存档残留）。</summary>
        internal static void ClearWorldReferences()
        {
            _board.Clear();
            _cities.Clear();
        }

        /// <summary>
        /// 王国特产行情板（只读；按需求城数降序，最多 <see cref="MaxRows"/> 行）写入 <paramref name="into"/>。
        /// **必须由调用方提供目标 List**（而不是返回共享缓冲）——否则
        /// <see cref="PriceOf"/> 内部再取一次行情就会把正在遍历的缓冲覆盖掉。
        /// </summary>
        internal static void KingdomBoard(long kingdomId, List<SpecialtyQuote> into)
        {
            if (into == null) return;
            into.Clear();
            _cities.Clear();
            try
            {
                var cfg = UnrestConfig.Instance;
                if (cfg == null) return;

                var kingdom = GameHelpers.FindKingdom(kingdomId);
                if (kingdom == null) return;

                var cities = kingdom.cities;                       // public（已核实）
                if (cities == null || cities.Count == 0) return;
                for (int i = 0; i < cities.Count; i++)
                {
                    var c = cities[i];
                    if (c == null || c.data == null) continue;
                    _cities.Add(c);
                }
                if (_cities.Count == 0) return;

                float factor = cfg.SpecialtyScarcityFactor;
                float maxMult = cfg.SpecialtyPriceMax;

                for (int d = 0; d < SpecialtyCatalog.Count; d++)
                {
                    var def = SpecialtyCatalog.At(d);
                    if (def == null) continue;

                    int supply = 0, demand = 0, stock = 0;
                    for (int i = 0; i < _cities.Count; i++)
                    {
                        var c = _cities[i];
                        string id;
                        try { id = CityEconomy.GetSpecialty(c); } catch (Exception) { continue; }
                        bool same = string.Equals(id, def.Id, StringComparison.Ordinal);
                        int s = 0;
                        try { s = CityEconomy.Of(c).SpecialtyStock; } catch (Exception) { }
                        if (same)
                        {
                            stock += s;
                            if (s > 0) supply++;                  // 与结算口径一致：有库存才算供给城
                        }
                        else
                        {
                            demand++;                              // 不产该特产的城 = 潜在买家
                        }
                    }

                    float mult = SpecialtyCatalog.ScarcityMultiplier(demand, supply, factor, maxMult);
                    into.Add(new SpecialtyQuote
                    {
                        Id = def.Id,
                        NameKey = def.NameKey,
                        BasePrice = def.BasePrice,
                        Price = SpecialtyCatalog.PriceOf(def, mult),
                        Scarcity = mult,
                        SupplyCities = supply,
                        DemandCities = demand,
                        KingdomStock = stock,
                        IsProcessed = def.IsProcessed,
                    });
                }

                // 需求降序（同需求：供给少的排前，让"稀缺"浮上来）；再按 id 保证确定性
                into.Sort((a, b) =>
                {
                    int r = b.DemandCities.CompareTo(a.DemandCities);
                    if (r != 0) return r;
                    r = a.SupplyCities.CompareTo(b.SupplyCities);
                    if (r != 0) return r;
                    return string.CompareOrdinal(a.Id, b.Id);
                });
                if (into.Count > MaxRows) into.RemoveRange(MaxRows, into.Count - MaxRows);
            }
            catch (Exception)
            {
                // 面板绝不因数据异常炸游戏
            }
        }

        /// <summary>某特产的王国价（找不到返回 0）。只读；逐次线性查找，8 条目录下足够便宜。</summary>
        internal static int PriceOf(long kingdomId, string specialtyId)
        {
            if (string.IsNullOrEmpty(specialtyId)) return 0;
            KingdomBoard(kingdomId, _board);
            for (int i = 0; i < _board.Count; i++)
            {
                if (string.Equals(_board[i].Id, specialtyId, StringComparison.Ordinal)) return _board[i].Price;
            }
            return 0;
        }

        /// <summary>单城本地食物市场快照（只读；复用 LocalMarket 的同一套供需口径）。</summary>
        internal static CityQuote CityMarket(City city)
        {
            var q = new CityQuote();
            try
            {
                if (city == null) return q;
                var cfg = UnrestConfig.Instance;
                if (cfg == null) return q;

                q.Supply = LocalMarket.SupplyOf(city);
                q.Demand = LocalMarket.DemandOf(city, cfg);

                float raw = 0f;
                try { raw = city.countFoodTotal(); } catch (Exception) { }
                q.FoodStock = raw > 0f ? (int)raw : 0;

                var data = CityEconomy.Of(city);
                q.Price = data != null ? data.LocalPriceFood : 0f;

                q.MeetRate = q.Demand <= 0f ? 1f : q.Supply / q.Demand;
                if (q.MeetRate > 1f) q.MeetRate = 1f;
                if (q.MeetRate < 0f) q.MeetRate = 0f;
            }
            catch (Exception)
            {
            }
            return q;
        }

        /// <summary>单城阶层 / 税基 / 财富快照（只读）。</summary>
        internal static CityEstateQuote CityEstates(City city)
        {
            var q = new CityEstateQuote();
            try
            {
                if (city == null) return q;
                var data = CityEconomy.Of(city);
                q.Pop = data != null ? data.EstatePop : null;
                q.Control = Control.ControlEngine.ControlOf(city);

                if (q.Pop != null && q.Pop.Length >= EstateProfile.Count)
                {
                    long baseTax = 0;
                    int total = 0;
                    for (int i = 0; i < EstateProfile.Count; i++)
                    {
                        int n = q.Pop[i] > 0 ? q.Pop[i] : 0;
                        total += n;
                        baseTax += (long)n * EstateProfile.CapacityOf(i);
                    }
                    q.TotalPop = total;
                    q.TaxBase = (long)(baseTax * q.Control);
                }
                else
                {
                    int people = 0;
                    try { people = city.getPopulationPeople(); } catch (Exception) { }
                    q.TotalPop = people > 0 ? people : 0;
                    // 未分类（阶层关闭 / 首年）：按平民应税能力估算，保证面板不空
                    q.TaxBase = (long)(q.TotalPop * (long)EstateProfile.CapacityOf(EstateProfile.Commoner) * q.Control);
                }

                q.Wealth = CityWealth(city);
            }
            catch (Exception)
            {
            }
            return q;
        }

        /// <summary>
        /// 市场价值口径财富：特产库存 × 王国价 + 食物库存 × 本地价 + 金币库存。
        /// 计划书 §5.2 的原文是「Σ(城市仓库各资源 × 该区该资源价格)」——
        /// 我们**只有**特产价与本地食物价两套价格表，所以其余原版资源（木材/石头等）暂不计价；
        /// 金币按面值 1:1 计入。这条口径差异已在 docs/patches.md 与本类注释里写明。
        /// </summary>
        private static long CityWealth(City city)
        {
            long wealth = 0;
            try
            {
                var kingdom = GameHelpers.GetKingdomOfCity(city);
                long kid = kingdom != null && kingdom.data != null ? kingdom.data.id : 0;

                int gold = 0;
                try { gold = city.getResourcesAmount("gold"); } catch (Exception) { }
                if (gold > 0) wealth += gold;

                float food = 0f;
                try { food = city.countFoodTotal(); } catch (Exception) { }
                var data = CityEconomy.Of(city);
                if (food > 0f && data != null && data.LocalPriceFood > 0f)
                    wealth += (long)(food * data.LocalPriceFood);

                int stock = data != null ? data.SpecialtyStock : 0;
                if (stock > 0)
                {
                    string id = null;
                    try { id = CityEconomy.GetSpecialty(city); } catch (Exception) { }
                    int price = kid != 0 ? PriceOf(kid, id) : 0;
                    if (price <= 0)
                    {
                        var def = SpecialtyCatalog.Lookup(id);
                        if (def != null) price = def.BasePrice;   // 找不到王国行情时退回基准价
                    }
                    if (price > 0) wealth += (long)stock * price;
                }
            }
            catch (Exception)
            {
            }
            return wealth;
        }
    }
}

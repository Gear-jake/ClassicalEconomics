using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Market
{
    /// <summary>
    /// 【R4】特产目录：每个特产 = 一条产业链条目（id / 显示键 / 产地 biome / 基准价 / 输入原料 / 年产量基数）。
    /// 首版 8 种（计划书 §一）；扩到 24 种只需加条目，不改代码。
    ///
    /// 本文件**只做纯数据与纯逻辑**，不触碰任何游戏 API：
    /// - biome 由调用方（城市侧）采样后传入 <see cref="PickByHistogram"/>；
    /// - 库存增减、金库结算、存档读写都在 <c>NationalMarket</c> / 城市侧完成。
    /// 这样目录本身可以被门禁完全覆盖（确定性、唯一性、价格公式），不必依赖实机。
    /// </summary>
    internal sealed class SpecialtyDef
    {
        internal readonly string Id;
        /// <summary>本地化键（六语言里必须有同名条目 + Description）。</summary>
        internal readonly string NameKey;
        /// <summary>产地 biome id（**精确匹配**，小写；空数组 = 任何地形都不给该特产）。</summary>
        internal readonly string[] BiomeIds;
        /// <summary>基准价（国家市场定价的基数）。</summary>
        internal readonly int BasePrice;
        /// <summary>加工类输入：资源 id（空数组 = 自然类，不吃原料）。</summary>
        internal readonly string[] InputResources;
        /// <summary>加工类每产出一个成品所需的原料数量（与 <see cref="InputResources"/> 等长）。</summary>
        internal readonly int[] InputAmounts;
        /// <summary>年产量基数（计划书 §二：实际产出还要乘人口与控制力）。</summary>
        internal readonly int OutputBasePerYear;

        internal bool IsProcessed => InputResources.Length > 0;

        internal SpecialtyDef(string id, string nameKey, string[] biomeIds, int basePrice,
                              string[] inputResources, int[] inputAmounts, int outputBasePerYear)
        {
            Id = id ?? "";
            NameKey = nameKey ?? "";
            BiomeIds = biomeIds ?? new string[0];
            BasePrice = basePrice;
            InputResources = inputResources ?? new string[0];
            InputAmounts = inputAmounts ?? new int[0];
            OutputBasePerYear = outputBasePerYear;
        }
    }

    /// <summary>
    /// 【R4】特产目录与纯函数（确定性匹配 / 稀缺定价 / 产出）。
    /// 单位约定：<c>population</c> 为人头、<c>control</c> 为 0~1 的控制力、返回值一律取整。
    /// </summary>
    internal static class SpecialtyCatalog
    {
        /// <summary>城市特产的存档键（R0 已留位）。**字面量只许出现在 Core/SaveSchema.cs**，
        /// 这里引用常量（Test-SaveSchema / Test-EconReworkSchema 会断言"存档键字面量不得外泄"）。</summary>
        internal const string CityCustomDataKey = SaveSchema.CitySpecialty;

        /// <summary>自然类：不吃原料。</summary>
        private static readonly string[] NoInput = new string[0];
        private static readonly int[] NoAmount = new int[0];

        /// <summary>
        /// 首版 8 种（顺序即匹配优先级：同分时取靠前者）。
        ///
        /// 【2026-10-17 修复】原先用"关键词包含匹配"（`id.Contains("grass")` 等），实机暴露两个致命问题：
        ///   ① 关键词表对不上真实 biome —— 原版**没有 `biome_forest`**，温带森林是
        ///      `biome_maple/birch/lemon/pumpkin`，于是这些城市一个特产都拿不到
        ///      （日志里刷 `未匹配 biome: biome_maple`）；
        ///   ② `grass` 这类词过宽 —— 城市中心多落在默认地面 `biome_grass`，于是**能匹配的全是麦酒**，
        ///      一个王国 10 座城全产麦酒 ⇒ 其余 7 种供给城 0、需求城拉满、城际贸易一笔都做不成。
        /// 现在改为**精确 biome id 表**（id 取自反编译工程里的字面量清单），并配合
        /// `NationalMarket` 的"城市周边地形直方图 + 王国多样性上限"决定归属。
        /// </summary>
        private static readonly SpecialtyDef[] Defs =
        {
            // 加工类（inputs 非空）
            new SpecialtyDef("beer",     "specialty_beer",     new[] { "biome_grass", "biome_clover" },                        8,  new[] { "wheat" },         new[] { 2 }, 14),
            new SpecialtyDef("pottery",  "specialty_pottery",  new[] { "biome_swamp", "biome_low_swamp_animations" },          10, new[] { "clay" },          new[] { 2 }, 12),
            new SpecialtyDef("ironware", "specialty_ironware", new[] { "biome_hill", "biome_rocklands", "biome_crystal" },    15, new[] { "common_metals" }, new[] { 1 }, 10),
            new SpecialtyDef("textile",  "specialty_textile",  new[] { "biome_maple", "biome_birch", "biome_lemon",
                                                                     "biome_pumpkin", "biome_garlic", "biome_mapple" },    12, new[] { "cotton" },        new[] { 2 }, 12),
            // 自然类（inputs 为空）
            new SpecialtyDef("honey",    "specialty_honey",    new[] { "biome_flower", "biome_enchanted",
                                                                     "biome_enchanted_sparks" },                       6,  NoInput, NoAmount, 16),
            new SpecialtyDef("herbs",    "specialty_herbs",    new[] { "biome_jungle", "biome_mushroom" },                14, NoInput, NoAmount, 12),
            new SpecialtyDef("fur",      "specialty_fur",      new[] { "biome_permafrost", "biome_wasteland" },           12, NoInput, NoAmount, 12),
            new SpecialtyDef("spice",    "specialty_spice",    new[] { "biome_desert", "biome_sand", "biome_savanna" },    20, NoInput, NoAmount, 10),
        };

        /// <summary>
        /// 已知但**刻意不给特产**的原版 biome：全是事件/异常地形（糖果地、腐化、地狱、悖论、
        /// 奇点、肿瘤、生物质、天界、赛博砖、图书馆、种子）。
        /// 这份清单的唯一作用是：让"游戏新增了 biome 而目录没跟上"这件事**能被门禁发现**
        /// （未登记 ≠ 未匹配；未登记会在门禁里直接报红）。
        /// </summary>
        internal static readonly string[] AnomalyBiomes =
        {
            "biome_biomass", "biome_candy", "biome_celestial", "biome_corrupted", "biome_cybertile",
            "biome_infernal", "biome_inferno_fires", "biome_inferno_tile_low_animations",
            "biome_library", "biome_paradox", "biome_seed", "biome_singularity",
            "biome_singularity_tile_animations", "biome_tumor",
        };

        /// <summary>biome id → 特产下标（精确匹配，构建一次）。</summary>
        private static readonly Dictionary<string, int> _biomeToDef = BuildBiomeIndex();
        private static readonly HashSet<string> _anomalySet = BuildAnomalySet();

        private static Dictionary<string, int> BuildBiomeIndex()
        {
            var map = new Dictionary<string, int>(64, StringComparer.Ordinal);
            for (int i = 0; i < Defs.Length; i++)
            {
                var ids = Defs[i].BiomeIds;
                for (int b = 0; b < ids.Length; b++)
                {
                    if (!string.IsNullOrEmpty(ids[b])) map[ids[b]] = i;
                }
            }
            return map;
        }

        private static HashSet<string> BuildAnomalySet()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < AnomalyBiomes.Length; i++) set.Add(AnomalyBiomes[i]);
            return set;
        }

        internal static int Count => Defs.Length;

        internal static SpecialtyDef At(int index)
        {
            if (index < 0 || index >= Defs.Length) return null;
            return Defs[index];
        }

        internal static SpecialtyDef Lookup(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Defs.Length; i++)
            {
                if (string.Equals(Defs[i].Id, id, StringComparison.Ordinal)) return Defs[i];
            }
            return null;
        }

        /// <summary>该 biome 是否被目录登记（有特产或明确列为异常地形）。</summary>
        internal static bool IsKnownBiome(string biomeId)
        {
            if (string.IsNullOrEmpty(biomeId)) return false;
            return _biomeToDef.ContainsKey(biomeId) || _anomalySet.Contains(biomeId);
        }

        /// <summary>精确 biome id → 特产（未登记 / 异常地形返回 null）。确定性：同 id 永远同结果。</summary>
        internal static SpecialtyDef MatchByBiomeId(string biomeId)
        {
            if (string.IsNullOrEmpty(biomeId)) return null;
            int idx;
            if (_biomeToDef.TryGetValue(biomeId, out idx)) return Defs[idx];
            return null;
        }

        /// <summary>
        /// 【2026-10-17】按**城市周边地形直方图**选特产：每个特产的得分 = 其产地 biome 在采样里的出现次数，
        /// 取分最高者（同分取目录靠前者 ⇒ 确定性）。
        ///
        /// 为什么不是"只看城市中心那一格"：城市中心几乎总在默认地面上，单格采样会把整张图的城市
        /// 判成同一种特产（实机 bug）。采样周边 N 格拿到的是"这座城市坐落在什么地貌里"。
        /// </summary>
        /// <param name="histogram">biome id → 采样格数（调用方保证非空）</param>
        /// <param name="bannedByCap">因多样性上限被排除的特产下标集合（可为 null）</param>
        /// <param name="scoreOfBest">返回最高得分（诊断用）</param>
        internal static SpecialtyDef PickByHistogram(IEnumerable<KeyValuePair<string, int>> histogram,
                                                     HashSet<int> bannedByCap, out int scoreOfBest)
        {
            scoreOfBest = 0;
            if (histogram == null) return null;

            var scores = new int[Defs.Length];
            foreach (var kv in histogram)
            {
                if (kv.Value <= 0 || string.IsNullOrEmpty(kv.Key)) continue;
                int idx;
                if (!_biomeToDef.TryGetValue(kv.Key, out idx)) continue;
                scores[idx] += kv.Value;
            }

            int best = -1;
            for (int i = 0; i < scores.Length; i++)
            {
                if (scores[i] <= 0) continue;
                if (bannedByCap != null && bannedByCap.Contains(i)) continue;
                if (best < 0 || scores[i] > scores[best]) best = i;
            }
            if (best < 0) return null;
            scoreOfBest = scores[best];
            return Defs[best];
        }

        /// <summary>按目录顺序取第一个与城市地形标签相交的特产；都不匹配返回 null（无特产城市）。</summary>
        internal static SpecialtyDef MatchByTags(IList<string> cityBiomeTags)
        {
            if (cityBiomeTags == null || cityBiomeTags.Count == 0) return null;
            for (int i = 0; i < Defs.Length; i++)
            {
                var ids = Defs[i].BiomeIds;
                for (int t = 0; t < ids.Length; t++)
                {
                    for (int c = 0; c < cityBiomeTags.Count; c++)
                    {
                        var got = cityBiomeTags[c];
                        if (got == null) continue;
                        if (string.Equals(ids[t], got, StringComparison.OrdinalIgnoreCase)) return Defs[i];
                    }
                }
            }
            return null;
        }

        /// <summary>全部特产的 id（诊断/日志用，避免调用方自己拼字符串）。</summary>
        internal static string IdsOfAll()
        {
            var sb = new System.Text.StringBuilder(64);
            for (int i = 0; i < Defs.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Defs[i].Id);
            }
            return sb.ToString();
        }

        /// <summary>目录里登记过的全部 biome id（门禁用它核对"游戏 biome 清单是否都登记过"）。</summary>
        internal static string[] MappedBiomeIds()
        {
            var list = new List<string>(64);
            for (int i = 0; i < Defs.Length; i++)
            {
                var ids = Defs[i].BiomeIds;
                for (int b = 0; b < ids.Length; b++) list.Add(ids[b]);
            }
            return list.ToArray();
        }

        /// <summary>计划书 §二：产出 = 基数 × (1 + 人口/200) × 控制力（取整，至少 0）。</summary>
        internal static int OutputOf(SpecialtyDef def, int population, float control)
        {
            if (def == null) return 0;
            if (population < 0) population = 0;
            if (control < 0f) control = 0f;
            if (control > 1f) control = 1f;
            float v = def.OutputBasePerYear * (1f + population / 200f) * control;
            if (v <= 0f) return 0;
            return (int)Math.Round(v);
        }

        /// <summary>
        /// 计划书 §四：稀缺溢价 = (需求城数 / max(1, 供给城数) − 1) × 系数，钳制到 [1.0, 上限]。
        /// 无买家（需求 0）⇒ 1.0（原价）；供给 0 时按需求计算（避免除零）。
        /// </summary>
        internal static float ScarcityMultiplier(int demandCities, int supplyCities, float factor, float maxMult)
        {
            if (demandCities <= 0) return 1f;
            if (supplyCities < 1) supplyCities = 1;
            if (factor < 0f) factor = 0f;
            if (maxMult < 1f) maxMult = 1f;
            float scarcity = ((float)demandCities / supplyCities - 1f) * factor;
            float mult = 1f + scarcity;
            if (mult < 1f) mult = 1f;
            if (mult > maxMult) mult = maxMult;
            return mult;
        }

        /// <summary>国家价 = 基准价 × 稀缺倍数（取整，至少 1）。</summary>
        internal static int PriceOf(SpecialtyDef def, float scarcityMultiplier)
        {
            if (def == null) return 0;
            float p = def.BasePrice * (scarcityMultiplier <= 0f ? 1f : scarcityMultiplier);
            int v = (int)Math.Round(p);
            return v < 1 ? 1 : v;
        }
    }
}

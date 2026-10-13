using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Market
{
    /// <summary>
    /// 【R4】特产目录：每个特产 = 一条产业链条目（id / 显示键 / biome 标签 / 基准价 / 输入原料 / 年产量基数）。
    /// 首版 8 种（计划书 §一）；扩到 24 种只需加条目，不改代码。
    ///
    /// 本文件**只做纯数据与纯逻辑**，不触碰任何游戏 API：
    /// - biome 标签由调用方（城市侧）读取后传入 <see cref="MatchByTags"/>；
    /// - 库存增减、金库结算、存档读写都在 <c>NationalMarket</c> / 城市侧完成。
    /// 这样目录本身可以被门禁完全覆盖（确定性、唯一性、价格公式），不必依赖实机。
    /// </summary>
    internal sealed class SpecialtyDef
    {
        internal readonly string Id;
        /// <summary>本地化键（六语言里必须有同名条目 + Description）。</summary>
        internal readonly string NameKey;
        /// <summary>可匹配的 biome 标签（小写；空数组 = 任何地形都不给该特产）。</summary>
        internal readonly string[] BiomeTags;
        /// <summary>基准价（国家市场定价的基数）。</summary>
        internal readonly int BasePrice;
        /// <summary>加工类输入：资源 id（空数组 = 自然类，不吃原料）。</summary>
        internal readonly string[] InputResources;
        /// <summary>加工类每产出一个成品所需的原料数量（与 <see cref="InputResources"/> 等长）。</summary>
        internal readonly int[] InputAmounts;
        /// <summary>年产量基数（计划书 §二：实际产出还要乘人口与控制力）。</summary>
        internal readonly int OutputBasePerYear;

        internal bool IsProcessed => InputResources.Length > 0;

        internal SpecialtyDef(string id, string nameKey, string[] biomeTags, int basePrice,
                              string[] inputResources, int[] inputAmounts, int outputBasePerYear)
        {
            Id = id ?? "";
            NameKey = nameKey ?? "";
            BiomeTags = biomeTags ?? new string[0];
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
        /// <summary>城市特产的存档键（R0 已在 <c>CityEconomyData</c> 留位，随档保存）。</summary>
        /// <summary>城市特产的存档键（R0 已留位）。**字面量只许出现在 Core/SaveSchema.cs**，
        /// 这里引用常量（Test-SaveSchema / Test-EconReworkSchema 会断言"存档键字面量不得外泄"）。</summary>
        internal const string CityCustomDataKey = SaveSchema.CitySpecialty;

        /// <summary>自然类：不吃原料。</summary>
        private static readonly string[] NoInput = new string[0];
        private static readonly int[] NoAmount = new int[0];

        /// <summary>首版 8 种（顺序即匹配优先级：同地形多命中时取靠前者）。</summary>
        private static readonly SpecialtyDef[] Defs =
        {
            // 加工类（inputs 非空）
            new SpecialtyDef("beer",     "specialty_beer",     new[] { "grassland", "farm", "plains" },        8,  new[] { "wheat" },         new[] { 2 }, 14),
            new SpecialtyDef("pottery",  "specialty_pottery",  new[] { "river", "clay", "wetland" },          10, new[] { "clay" },          new[] { 2 }, 12),
            new SpecialtyDef("ironware", "specialty_ironware", new[] { "mountain", "hills", "mining" },       15, new[] { "common_metals" }, new[] { 1 }, 10),
            new SpecialtyDef("textile",  "specialty_textile",  new[] { "temperate", "forest", "woodland" },   12, new[] { "cotton" },        new[] { 2 }, 12),
            // 自然类（inputs 为空）
            new SpecialtyDef("honey",    "specialty_honey",    new[] { "forest", "flowers", "woodland" },      6,  NoInput, NoAmount, 16),
            new SpecialtyDef("herbs",    "specialty_herbs",    new[] { "jungle", "swamp", "wetland" },        14,  NoInput, NoAmount, 12),
            new SpecialtyDef("fur",      "specialty_fur",      new[] { "taiga", "cold", "tundra" },           12,  NoInput, NoAmount, 12),
            new SpecialtyDef("spice",    "specialty_spice",    new[] { "tropical", "desert_edge", "savanna" }, 20, NoInput, NoAmount, 10),
        };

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

        /// <summary>
        /// 确定性匹配：按目录顺序取第一个与城市地形标签相交的特产；都不匹配返回 null（无特产城市）。
        /// 同城同地形永远得到同一结果（门禁断言这一条）。
        /// </summary>
        internal static SpecialtyDef MatchByTags(IList<string> cityBiomeTags)
        {
            if (cityBiomeTags == null || cityBiomeTags.Count == 0) return null;
            for (int i = 0; i < Defs.Length; i++)
            {
                var tags = Defs[i].BiomeTags;
                for (int t = 0; t < tags.Length; t++)
                {
                    for (int c = 0; c < cityBiomeTags.Count; c++)
                    {
                        var got = cityBiomeTags[c];
                        if (got == null) continue;
                        if (string.Equals(tags[t], got, StringComparison.OrdinalIgnoreCase)) return Defs[i];
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// 【R4】按**原版 biome id** 确定性匹配（计划书 §二）。
        /// 原版 biome id 不是字面量注册（反编译里查不到权威清单），因此这里用关键词包含匹配：
        /// 关键词表按目录顺序命中即返回 —— 同 biome 永远得到同一特产；未命中返回 null（无特产城市）。
        /// 实机跑一次后看日志里的 <c>[经济][R4] 未匹配 biome</c> 行即可拿到真实 id 再收紧关键词。
        /// </summary>
        private static readonly string[][] BiomeKeywords =
        {
            new[] { "grass", "plain", "farm", "field", "meadow" },              // beer 麦酒（草原/农田）
            new[] { "river", "clay", "wet", "marsh", "lake", "shallow" },       // pottery 陶器（河边/黏土）
            new[] { "mountain", "hill", "rock", "cave", "crystal", "ore" },     // ironware 铁器（山地/矿）
            new[] { "temperate", "forest", "wood", "bush" },                    // textile 织物（温和/森林）
            new[] { "flower", "garden", "enchanted" },                          // honey 蜜（花丛）
            new[] { "jungle", "swamp", "poison", "mushroom" },                  // herbs 药材（丛林/沼泽）
            new[] { "taiga", "cold", "tundra", "ice", "snow" },                 // fur 毛皮（寒带/针叶）
            new[] { "desert", "sand", "savanna", "tropic", "palm" },            // spice 香料（热带/沙漠）
        };

        internal static SpecialtyDef MatchByBiomeId(string biomeId)
        {
            if (string.IsNullOrEmpty(biomeId)) return null;
            string id = biomeId.ToLowerInvariant();
            for (int i = 0; i < Defs.Length && i < BiomeKeywords.Length; i++)
            {
                var keys = BiomeKeywords[i];
                for (int k = 0; k < keys.Length; k++)
                {
                    if (id.Contains(keys[k])) return Defs[i];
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

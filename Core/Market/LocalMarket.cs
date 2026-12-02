using System;
using EconomyMod.Core.Data;
using EconomyMod.Core.Estates;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core.Market
{
    /// <summary>
    /// 【R3 · 本地市场】每城供需定价（年度批处理 + 缓存）。
    ///
    /// 模型（照搬经济新生已验证公式，`MarketEngine.cs:7-30` 口径）：
    /// <code>
    /// price_raw = 基准价 × clamp((需求 / 供给) ^ 弹性, 下限, 上限)
    /// price_new = 旧值权重 × price_old + (1 - 旧值权重) × price_raw
    /// </code>
    ///
    /// · **供给** = 本城食物存量 <see cref="City.countFoodTotal"/>；为 0 时按 <see cref="SupplyFloor"/> 兜底（防除零）。
    /// · **需求** = 本城各阶层人口 × 阶层需求加权（贵族 1.5 / 市民 1.2 / 平民·士兵 1.0，全部来自 config）。
    ///   阶层数据来自 R2 的 <see cref="CityEconomyData.EstatePop"/>；未分类（estates 关）时退化为"人口 × 基础需求"。
    /// · **频率**：每年每城一次，结果缓存进 <see cref="CityEconomyData.LocalPriceFood"/>。
    ///
    /// 【镜像纪律】本类**只写自己模块的 CityEconomyData**，不碰任何游戏状态；
    /// 定价结果在 <c>market_takeover=false</c>（默认）时**不参与结算** —— 消费仍按原版价，
    /// 这是 R3 第一步（只读镜像）的硬约束：价格曲线没经实机观察前不许接管。
    /// </summary>
    internal static class LocalMarket
    {
        /// <summary>供给兜底：库存为 0 时按 0.5 计，避免除零与价格爆炸。</summary>
        internal const float SupplyFloor = 0.5f;

        /// <summary>年度批处理：给所有存活城市定价。<b>受 <c>market_enabled</c> + 总开关门控</b>。</summary>
        /// <returns>是否真的算了（false = 被开关挡下或世界未就绪）。</returns>
        internal static bool ComputeAll()
        {
            var cfg = UnrestConfig.Instance;
            if (!cfg.EconReworkEnabled || !cfg.MarketEnabled) return false;

            try
            {
                var world = World.world;
                if (world == null || world.cities == null || world.cities.Count == 0) return false;

                var cities = world.cities.list;
                for (int i = 0; i < cities.Count; i++)
                {
                    try { ComputeCity(cities[i], cfg); }
                    catch (Exception) { /* 单城失败不影响其它城 */ }
                }

                LogPrices(cities, cfg);
                return true;
            }
            catch (Exception e)
            {
                // 绝不炸游戏（总纲硬规则）
                Debug.LogWarning("[经济] 市场定价异常: " + e.Message);
                return false;
            }
        }

        /// <summary>给单城定价并写入缓存（含平滑）。</summary>
        private static void ComputeCity(City city, UnrestConfig cfg)
        {
            if (city == null || city.data == null) return;
            if (!city.isAlive()) return;

            var data = CityEconomy.Of(city);
            if (data == null) return;

            float supply = SupplyOf(city);
            float demand = DemandOf(city, cfg);

            float raw = cfg.MarketFoodBaseCost * Mathf.Clamp(
                Mathf.Pow(demand / supply, cfg.MarketElasticity),
                cfg.MarketPriceMin > 0f ? cfg.MarketPriceMin : 0.05f,
                cfg.MarketPriceMax > 0f ? cfg.MarketPriceMax : 1f);

            // 平滑：旧值权重来自 config（默认 0.7），首次定价（旧值 0）直接用原值
            float old = data.LocalPriceFood;
            float smooth = cfg.MarketSmoothOld;
            if (smooth < 0f) smooth = 0f;
            if (smooth > 0.95f) smooth = 0.95f;

            data.LocalPriceFood = old > 0f ? smooth * old + (1f - smooth) * raw : raw;
        }

        /// <summary>本城食物供给（库存；0 走兜底）。**只读**，UI 面板（MarketBoard）直接复用同一口径。</summary>
        internal static float SupplyOf(City city)
        {
            float supply = 0f;
            try { supply = city.countFoodTotal(); } catch (Exception) { }
            return supply < SupplyFloor ? SupplyFloor : supply;
        }

        /// <summary>本城食物需求（按阶层加权；未分类时退化为人均需求）。**只读**，UI 面板复用同一口径。</summary>
        internal static float DemandOf(City city, UnrestConfig cfg)
        {
            float baseDemand = cfg.MarketDemandFoodBase;
            if (baseDemand < 0f) baseDemand = 0f;

            var data = CityEconomy.Of(city);
            var pop = data != null ? data.EstatePop : null;
            if (pop != null && pop.Length >= EstateProfile.Count)
            {
                float weighted = pop[EstateProfile.Noble] * cfg.MarketDemandNoble
                    + pop[EstateProfile.Burgher] * cfg.MarketDemandBurgher
                    + pop[EstateProfile.Commoner] * cfg.MarketDemandCommoner
                    + pop[EstateProfile.Soldier] * cfg.MarketDemandSoldier;
                if (weighted > 0f) return weighted * baseDemand;
            }

            // 未分类（estates 关闭 / 首年）→ 人人等量需求
            int people = 0;
            try { people = city.getPopulationPeople(); } catch (Exception) { }
            if (people < 0) people = 0;
            return people * baseDemand;
        }

        /// <summary>取整市价（≥1）—— 供接管结算与展示使用；未定价时返回 0（调用方据此走原版）。</summary>
        internal static int LocalPriceInt(City city)
        {
            try
            {
                var data = CityEconomy.Of(city);
                if (data == null || data.LocalPriceFood <= 0f) return 0;
                int price = Mathf.RoundToInt(data.LocalPriceFood);
                return price < 1 ? 1 : price;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>verbose 价格曲线证据：一行汇总 + 逐城明细（R3 镜像期验收依据）。</summary>
        private static void LogPrices(System.Collections.Generic.List<City> cities, UnrestConfig cfg)
        {
            if (!cfg.LogToWorldLog) return;

            try
            {
                int n = 0;
                float sum = 0f, min = float.MaxValue, max = 0f;
                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || city.data == null || !city.isAlive()) continue;
                    var data = CityEconomy.Of(city);
                    if (data == null || data.LocalPriceFood <= 0f) continue;
                    n++;
                    sum += data.LocalPriceFood;
                    if (data.LocalPriceFood < min) min = data.LocalPriceFood;
                    if (data.LocalPriceFood > max) max = data.LocalPriceFood;
                }
                if (n == 0) return;

                Debug.Log("[经济] 市价 年=" + EconomyMod.EconomyModMain.GetCurrentGameYear()
                    + " 城市=" + n
                    + " 均值=" + (sum / n).ToString("F2")
                    + " 最低=" + min.ToString("F2")
                    + " 最高=" + max.ToString("F2"));

                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || city.data == null || !city.isAlive()) continue;
                    var data = CityEconomy.Of(city);
                    if (data == null || data.LocalPriceFood <= 0f) continue;
                    Core.LogGate.V("[经济] 市价 城=" + GameHelpers.SafeCityName(city)
                        + " 供给=" + SupplyOf(city).ToString("F0")
                        + " 需求=" + DemandOf(city, cfg).ToString("F0")
                        + " 价格=" + data.LocalPriceFood.ToString("F2"));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[经济] 市价日志异常: " + e.Message);
            }
        }
    }
}

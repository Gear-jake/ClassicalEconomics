using System;
using EconomyMod.Models;

namespace EconomyMod.Core.Market
{
    /// <summary>
    /// 【2026-11-27】物价水平（价格革命的最小实现）。
    ///
    /// 历史锚点：16 世纪美洲白银大量流入欧洲，货币总量翻数倍而产出增长有限，
    /// 物价整体上抬 2–3 倍——这就是"价格革命"。我们原来只有 8 种特产有价格，
    /// 金银本身没有购买力概念，所以那种历史现象在游戏里根本表达不出来。
    ///
    /// 做法（保守、可回退）：
    ///   · 货币存量 M = 全体存活 Actor 的钱 + 城库 + 国库 + 玩家库（与审计同口径）；
    ///   · 年产值 Y = 本年城市税收流入合计 + 特产库存估值；
    ///   · 指数 = clamp(M / max(Y,1), 0.5, 3.0)，再做一次指数平滑（每年只挪 20%），
    ///     避免一次性把特产价格拉爆；
    ///   · 指数 1.0 = 基准；>1 卖得更贵（通胀），<1 更便宜（通缩）。
    ///
    /// 只影响**特产结算价**，不动税率与工资本身（税率口径另有 PatchTaxFlow，改动风险大）。
    /// 开关见 UnrestConfig.PriceLevelEnabled（默认开）。
    /// </summary>
    internal static class PriceLevel
    {
        private const float SmoothingWeight = 0.2f;
        private const float MinIndex = 0.5f;
        private const float MaxIndex = 3.0f;

        /// <summary>当前物价指数（1.0 = 基准）。</summary>
        internal static float Index { get; private set; } = 1f;

        /// <summary>上一年货币存量（诊断用）。</summary>
        internal static long MoneyStock { get; private set; }

        /// <summary>上一年年产值（诊断用）。</summary>
        internal static long AnnualOutput { get; private set; }

        /// <summary>物价指数百分比（面板/日志用）。</summary>
        internal static int IndexPercent { get { return (int)Math.Round(Index * 100.0); } }

        internal static bool Enabled
        {
            get
            {
                var cfg = UnrestConfig.Instance;
                return cfg != null && cfg.PriceLevelEnabled;
            }
        }

        /// <summary>年度结算：算 M 与 Y，更新平滑后的指数。</summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) { Index = 1f; return; }
            try
            {
                long stock = MeasureMoneyStock();
                long output = MeasureAnnualOutput();
                MoneyStock = stock;
                AnnualOutput = output;
                if (stock <= 0L || output <= 0L) return;

                float raw = stock / (float)Math.Max(1L, output);
                // 基准点：一个"正常"经济里 M 大约等于 1 年的产值；偏离就是通胀/通缩
                float target = Clamp(raw, MinIndex, MaxIndex);
                Index = Index + (target - Index) * SmoothingWeight;
                Index = Clamp(Index, MinIndex, MaxIndex);
            }
            catch (Exception) { }
        }

        /// <summary>把基础价换算成本年实际价（四舍五入，至少 1）。</summary>
        internal static int Apply(int basePrice)
        {
            if (basePrice <= 0) return basePrice;
            int v = (int)Math.Round(basePrice * Index);
            return v < 1 ? 1 : v;
        }

        internal static void Reset()
        {
            Index = 1f;
            MoneyStock = 0L;
            AnnualOutput = 0L;
        }

        private static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        private static long MeasureMoneyStock()
        {
            long total = 0L;
            var world = World.world;
            if (world == null) return 0L;
            try
            {
                var actors = world.units != null ? world.units.units_only_alive : null;
                if (actors != null)
                    for (int i = 0; i < actors.Count; i++)
                    {
                        var a = actors[i];
                        if (a != null && a.data != null) total += a.money;
                    }
            }
            catch (Exception) { }
            try
            {
                if (world.cities != null)
                    for (int i = 0; i < world.cities.list.Count; i++)
                    {
                        var c = world.cities.list[i];
                        if (c != null && c.data != null) total += Treasury.CityTreasury.Get(c);
                    }
            }
            catch (Exception) { }
            try
            {
                if (world.kingdoms != null)
                    for (int i = 0; i < world.kingdoms.list.Count; i++)
                    {
                        var k = world.kingdoms.list[i];
                        if (k != null && k.data != null) total += Treasury.KingdomTreasury.Get(k);
                    }
            }
            catch (Exception) { }
            try { total += NationEngine.Treasury; } catch (Exception) { }
            return total;
        }

        private static long MeasureAnnualOutput()
        {
            long output = 0L;
            var world = World.world;
            if (world == null) return 0L;
            try
            {
                if (world.cities != null)
                    for (int i = 0; i < world.cities.list.Count; i++)
                    {
                        var c = world.cities.list[i];
                        if (c == null || c.data == null) continue;
                        output += Treasury.CityTreasury.AnnualTaxInflow(c);
                        // 特产库存按基准价估值（不按通胀后价，避免自我强化）
                        string id = Data.CityEconomy.GetSpecialty(c);
                        if (!string.IsNullOrEmpty(id))
                        {
                            var def = SpecialtyCatalog.Lookup(id);
                            if (def != null) output += (long)Data.CityEconomy.Of(c).SpecialtyStock * def.BasePrice;
                        }
                    }
            }
            catch (Exception) { }
            return output;
        }
    }
}

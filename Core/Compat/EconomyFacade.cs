using System;
using System.Text;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-04 · 兼容 W-A】我方经济数据的**对外只读门面**。
    ///
    /// 目的：让 Worldfall 的 3D HUD、以及其它模组的桥接层，有一个稳定的读入口，
    /// 不必各自反射深挖 Core 内部。**只读**——任何写操作必须走 Core/Treasury 的账本入口，
    /// 不在门面里造第二套写路径（守恒纪律）。
    ///
    /// 所有访问器都必须"取不到就返回安全值"，绝不抛：外部模组在场时调用频率很高。
    /// </summary>
    internal static class EconomyFacade
    {
        /// <summary>王国国库（我方 W2 账本口径）。</summary>
        internal static long TreasuryOf(Kingdom pKingdom)
        {
            try { return pKingdom == null ? 0L : Core.Treasury.KingdomTreasury.Get(pKingdom); }
            catch (Exception) { return 0L; }
        }

        /// <summary>首都四个阶层的平均税率（0..1）；无首都或无数据返回 -1（调用方据此显示"—"）。</summary>
        internal static float AvgTaxRate(Kingdom pKingdom)
        {
            try
            {
                if (pKingdom == null) return -1f;
                City capital = pKingdom.capital;
                if (capital == null) return -1f;
                float sum = 0f; int n = 0;
                for (int estate = 0; estate < 4; estate++)
                {
                    float r = Data.CityEconomy.TaxRateOf(capital, estate, pKingdom);
                    if (r < 0f) continue;
                    sum += r; n++;
                }
                return n == 0 ? -1f : sum / n;
            }
            catch (Exception) { return -1f; }
        }

        /// <summary>城市数；取不到返回 0。</summary>
        internal static int Cities(Kingdom pKingdom)
        {
            try { return pKingdom == null ? 0 : pKingdom.countCities(); } catch (Exception) { return 0; }
        }

        /// <summary>国库 + 平均税率的一行摘要（3D HUD / 调试面板可直接用）。</summary>
        internal static string Line(Kingdom pKingdom)
        {
            if (pKingdom == null) return "无国家";
            try
            {
                var sb = new StringBuilder(64);
                sb.Append("国库 ").Append(TreasuryOf(pKingdom).ToString("N0"));
                float rate = AvgTaxRate(pKingdom);
                sb.Append(" · 税率 ").Append(rate < 0f ? "—" : (rate * 100f).ToString("0.0") + "%");
                sb.Append(" · 城市 ").Append(Cities(pKingdom));
                return sb.ToString();
            }
            catch (Exception) { return "—"; }
        }
    }
}
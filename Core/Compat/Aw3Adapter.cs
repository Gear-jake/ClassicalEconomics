using System;
using System.Reflection;
using EconomyMod.Core.Estates;
using EconomyMod.Models;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-04 · 兼容 W-A / AW3 税源桥】把春秋（AncientWarfare3）的**税收仪表**接到我方税收口径上。
    ///
    /// 为什么需要这一层：AW3 自身没有经济系统，它的**腐败 / 贡金 / 宗藩**三条链唯一的输入就是
    /// CityEconomyService.GetTaxContribution(Kingdom) 与
    /// TryGetLatestCachedTaxContribution(Kingdom, out float) —— 那六个数只是它自己按
    /// 「人口 × 0.12」算出来、写进 SQLite 的年度标量。所以只要替换这两个方法的返回值，
    /// AW3 那三条链就会自动按**我方**的税率与人口重算，不必（也不该）改它那 2020 个 .cs 的任何一行。
    ///
    /// 挂载方式：**反射 + Harmony postfix**，不用 [HarmonyPatch] 注解。
    /// 原因：AW3 的 CityEconomyService 是 internal 类型，我们编译期引用不到；注解式补丁需要
    /// 编译期可见的目标方法，反射式在这里是唯一可行路径（与 <see cref="DujTreasuryHook"/> 同款）。
    /// 反射纪律沿用本仓兼容层：只遍历 AppDomain.CurrentDomain.GetAssemblies() 并用
    /// Type 上的按全名查找，**不**主动加载第三方程序集、**不**按字符串从第三方类型名取类型（门禁锁死）。
    ///
    /// 失败模式：AW3 缺席 / 改版 / 签名变化 ⇒ 只打一行「[AW3] 税源桥跳过：…」，**绝不让本模组崩**；
    /// 两条入口只挂上一条也算「已安装」，另一条在日志里点名。
    ///
    /// 只读承诺：税源只读 CityEconomy.Of(city) / TaxRateOf / PriceLevel.Index / 人口，
    /// **不碰** <see cref="Treasury.LedgerTransfer"/>、不写金库、不记流水 —— 这一层是「给 AW3 看的口径」，
    /// 不是第二个结算器；在这里动账会让五本账的守恒门禁直接失效。
    ///
    /// 调用方：Core/PatchInstaller 首帧登记一处（与 DujTreasuryHook 同款）。没登记时本类只是死代码。
    /// </summary>
    internal static class Aw3Adapter
    {
        // Harmony id 命名与其它 compat hook 一致：com.classicaleconomics.子系统。
        private const string HarmonyId = "com.classicaleconomics.aw3.taxbridge";

        /// <summary>AW3 的税源服务（Code/core/policy/CityEconomyService.cs，internal static 类）。</summary>
        private const string ServiceTypeName = "AncientWarfare3.core.policy.CityEconomyService";

        /// <summary>入口一：public static float GetTaxContribution(Kingdom pKingdom)。</summary>
        private const string MethodTax = "GetTaxContribution";

        /// <summary>入口二：public static bool TryGetLatestCachedTaxContribution(Kingdom pKingdom, out float pTaxValue)。</summary>
        private const string MethodCachedTax = "TryGetLatestCachedTaxContribution";

        /// <summary>
        /// 人均名义税额，刻意取 AW3 自己 tax = pop * 0.12f 的同量级。
        /// 为什么必须同量级：它那三条链的阈值是按这个数量级调的（例如 MajorTaxThreshold = 25
        /// 决定要不要写编年史条目），换成我方金库口径（几百上千）会让腐败率与贡金一次性爆表。
        /// </summary>
        private const float PerCapitaTax = 0.12f;

        /// <summary>物价指数对税源的乘数下限（通缩时城税收不会掉穿底线）。</summary>
        private const float PriceFactorMin = 0.85f;

        /// <summary>物价指数对税源的乘数上限（通胀不会把税源吹爆，AW3 的阈值才安全）。</summary>
        private const float PriceFactorMax = 1.35f;

        /// <summary>特产库存加分封顶单位数。</summary>
        private const int StockBonusCap = 40;

        /// <summary>每单位库存的加分（0.5%），封顶 +20%。</summary>
        private const float StockBonusPerUnit = 0.005f;

        private static bool _installed;

        /// <summary>AW3 是否在场：沿用逐模组谓词，不另造探测（口径只有一份）。</summary>
        internal static bool Present
        {
            get { try { return ModFlags.Aw3; } catch (System.Exception) { return false; } }
        }

        /// <summary>两条入口是否已挂上（诊断用）。</summary>
        internal static bool Installed { get { return _installed; } }

        /// <summary>
        /// 首帧调用一次：给 AW3 的两条税源入口挂 postfix。**幂等**（重复调用直接返回），
        /// **不抛**（任何失败都收敛成一行日志）。
        /// </summary>
        internal static void TryInstall()
        {
            if (_installed) return;
            try
            {
                if (!Present)
                {
                    Report("[AW3] 税源桥跳过：未检测到春秋 AW3（程序集扫描未命中）");
                    return;
                }

                Type service = FindType(ServiceTypeName);
                if (service == null)
                {
                    Report("[AW3] 税源桥跳过：找不到 " + ServiceTypeName + "（AW3 改版或尚未加载）");
                    return;
                }

                // 参数类型写死：AccessTools.Method(type, name) 只按名字取，AW3 改版后可能取到别的方法；
                // 写死类型取不到时再退回按名字取，两条都失败才算"没有这个入口"。
                MethodInfo tax = FindMethod(service, MethodTax, new[] { typeof(Kingdom) });
                MethodInfo cached = FindMethod(service, MethodCachedTax,
                    new[] { typeof(Kingdom), typeof(float).MakeByRefType() });

                var harmony = new Harmony(HarmonyId);
                int ok = 0;
                string failed = "";

                if (tax == null) failed += "GetTaxContribution 未找到;";
                else
                {
                    try
                    {
                        harmony.Patch(tax, postfix: new HarmonyMethod(typeof(Aw3Adapter), nameof(TaxPostfix)));
                        ok++;
                    }
                    catch (System.Exception e)
                    {
                        failed += "GetTaxContribution 挂载失败(" + e.Message + ");";
                    }
                }

                if (cached == null) failed += "TryGetLatestCachedTaxContribution 未找到;";
                else
                {
                    try
                    {
                        harmony.Patch(cached, postfix: new HarmonyMethod(typeof(Aw3Adapter), nameof(CachedTaxPostfix)));
                        ok++;
                    }
                    catch (System.Exception e)
                    {
                        failed += "TryGetLatestCachedTaxContribution 挂载失败(" + e.Message + ");";
                    }
                }

                if (ok == 0)
                {
                    Report("[AW3] 税源桥跳过：两条税源入口都没挂上（" + failed + "）");
                    return;
                }

                _installed = true;
                Report("[AW3] 税源桥已安装：接管 " + ok + "/2 条税源入口（税源=逐城"
                    + EstateProfile.Count + " 阶层税率×人口×" + PerCapitaTax
                    + "，物价夹 [" + PriceFactorMin + "," + PriceFactorMax + "]）"
                    + (string.IsNullOrEmpty(failed) ? "" : "；未挂：" + failed));
            }
            catch (System.Exception e)
            {
                // 走到这里说明连反射都没通（例如枚举 AppDomain 被拒）：只报告，不抛。
                Report("[AW3] 税源桥跳过：安装过程异常（" + e.Message + "）");
            }
        }

        /// <summary>
        /// GetTaxContribution 的 Postfix：直接用我方贡献覆盖 AW3 从 SQLite 汇总来的 tax_value。
        /// </summary>
        private static void TaxPostfix(Kingdom pKingdom, ref float __result)
        {
            try
            {
                float value;
                if (!TryContribution(pKingdom, out value)) return;   // 算不出来就保持 AW3 原值
                __result = value;
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// TryGetLatestCachedTaxContribution 的 Postfix。
        /// 为什么连 __result 一起改成 true：这个方法在 AW3 里的语义是「本年缓存可用吗」，
        /// 我方口径是**现算**的（没有缓存陈旧问题），有值就算可用；
        /// 只改 out 值而不改返回值，调用方会以为没数、直接跳过整段结算。
        /// </summary>
        private static void CachedTaxPostfix(Kingdom pKingdom, ref bool __result, ref float pTaxValue)
        {
            try
            {
                float value;
                if (!TryContribution(pKingdom, out value)) return;
                pTaxValue = value;
                __result = true;
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 我方「该王国本年税收贡献」：Σ 各城（人口 × 人均常数 × 相对税率 × 物价修正 × 库存加分）。
        /// 纯读：只查表与读字段，不写任何账、不改任何状态。返回 false = 没有可信数据，调用方保持 AW3 原值。
        /// </summary>
        private static bool TryContribution(Kingdom pKingdom, out float pValue)
        {
            pValue = 0f;

            // 我方经济重构关闭时让位：那时我们没有「自己的税收口径」，
            // 硬接管只会把 AW3 的仪表钉成一个常数，比不接管更糟。
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.EconReworkEnabled) return false;

            if (pKingdom == null || pKingdom.data == null) return false;
            try { if (pKingdom.isRekt()) return false; } catch (System.Exception) { return false; }

            var cities = pKingdom.cities;
            if (cities == null || cities.Count == 0) return false;

            float price = PriceFactor();
            float sum = 0f;
            for (int i = 0; i < cities.Count; i++)
            {
                City city = cities[i];
                if (city == null || city.data == null) continue;
                // 只算真正属于这个王国的城：被占领/叛乱中的城 city.kingdom 会指向别处，
                // 算进来等于把别国的税记到本国头上，AW3 的贡金基数会凭空变大。
                try
                {
                    if (city.kingdom != pKingdom || city.isRekt()) continue;
                }
                catch (System.Exception) { continue; }

                int population = 0;
                try { population = city.getPopulationPeople(); } catch (System.Exception) { }
                if (population <= 0) continue;

                float rate = WeightedTaxRate(city, pKingdom);
                float level = rate / Data.CityEconomy.VanillaDefaultTaxRate;   // 1.0 = 原版 50% 税率
                if (!(level > 0f)) continue;                                   // 免税 / NaN 的城不贡献

                float stockBonus = StockBonus(city);
                sum += population * PerCapitaTax * level * price * stockBonus;
            }

            if (float.IsNaN(sum) || float.IsInfinity(sum)) return false;
            pValue = sum < 0f ? 0f : sum;
            return true;
        }

        /// <summary>
        /// 该城 4 阶层的加权税率。权重优先用 CityEconomyData.EstatePop（R2 分类后才有），
        /// 没分类时退化成各阶层等权 —— 为什么不直接取 kingdom.getTaxRateLocal()：
        /// 逐城滑条是玩家亲手动的那一层，AW3 该看到的是「这座城实际被征了多少」，不是全国平均值。
        /// </summary>
        private static float WeightedTaxRate(City pCity, Kingdom pKingdom)
        {
            int[] estatePop = null;
            try
            {
                var data = Data.CityEconomy.Of(pCity);
                if (data != null) estatePop = data.EstatePop;
            }
            catch (System.Exception) { }

            float weighted = 0f;
            float weight = 0f;
            for (int estate = 0; estate < EstateProfile.Count; estate++)
            {
                float w = 1f;
                if (estatePop != null && estatePop.Length > estate && estatePop[estate] > 0)
                    w = estatePop[estate];

                float rate = Data.CityEconomy.VanillaDefaultTaxRate;
                try { rate = Data.CityEconomy.TaxRateOf(pCity, estate, pKingdom); }
                catch (System.Exception) { }

                weighted += rate * w;
                weight += w;
            }
            return weight > 0f ? weighted / weight : Data.CityEconomy.VanillaDefaultTaxRate;
        }

        /// <summary>
        /// 物价乘数：直接读 <see cref="Market.PriceLevel.Index"/>（1.0 = 基准）并夹进上下限。
        /// 为什么不整段换算：物价指数是「货币存量 / 年产值」的比值，年际波动本来就大，
        /// 让它全额传导进 AW3 的税源会让贡金金额一年一跳，掩盖真正要看的税率变化。
        /// </summary>
        private static float PriceFactor()
        {
            float index = 1f;
            try { index = Market.PriceLevel.Index; } catch (System.Exception) { }
            if (!(index > 0f)) return 1f;                     // 0 / NaN ⇒ 中性，不修正
            if (index < PriceFactorMin) return PriceFactorMin;
            if (index > PriceFactorMax) return PriceFactorMax;
            return index;
        }

        /// <summary>特产库存加分：库存多 ⇒ 商税基数更实在。封顶 +20%，免得一座囤货城盖过全国。</summary>
        private static float StockBonus(City pCity)
        {
            try
            {
                var data = Data.CityEconomy.Of(pCity);
                if (data == null || data.SpecialtyStock <= 0) return 1f;
                int units = data.SpecialtyStock > StockBonusCap ? StockBonusCap : data.SpecialtyStock;
                return 1f + units * StockBonusPerUnit;
            }
            catch (System.Exception) { return 1f; }
        }

        /// <summary>按全名找类型（只遍历已加载程序集，不 Load、不抛）。</summary>
        private static Type FindType(string pFullName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly asm = asms[i];
                    if (asm == null || asm.IsDynamic) continue;
                    try
                    {
                        Type t = asm.GetType(pFullName, false);
                        if (t != null) return t;
                    }
                    catch (System.Exception) { }
                }
            }
            catch (System.Exception) { }
            return null;
        }

        /// <summary>先按精确参数类型找，取不到再按名字退让（应对 AW3 改版后的重载变化）。</summary>
        private static MethodInfo FindMethod(Type pType, string pName, Type[] pParamTypes)
        {
            if (pType == null || string.IsNullOrEmpty(pName)) return null;
            try
            {
                MethodInfo exact = AccessTools.Method(pType, pName, pParamTypes);
                if (exact != null) return exact;
            }
            catch (System.Exception) { }
            try { return AccessTools.Method(pType, pName); }
            catch (System.Exception) { return null; }
        }

        /// <summary>
        /// 同一条结论同时写 runtime.log 与 Unity 日志：验收读的是 Mods/古典经济学/runtime.log，
        /// 而其它兼容 hook 一直走 Debug.Log —— 两边都写，省得排查时怀疑「到底打没打」。
        /// </summary>
        private static void Report(string pLine)
        {
            try { RuntimeLog.Log(pLine); } catch (System.Exception) { }
            try { Debug.Log(pLine); } catch (System.Exception) { }
        }
    }
}

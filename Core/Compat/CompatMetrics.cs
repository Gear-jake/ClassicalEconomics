using System;
using System.Collections.Generic;
using System.Reflection;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-10-22 · 兼容模式 P2】把第三方模组**自己的**经济数据读进来，填我们现有的显示结构。
    ///
    /// ## 为什么需要（实机症状）
    /// 帝盒把人口**虚拟化**了：原版 `Kingdom.getPopulationTotal()` 只数"实体小人"，
    /// 于是面板出现「世界里 462 人 / 我们只算出 5 人 ⇒ GDP 5、人均 0.8、基尼 0.833」这种自相矛盾的数字。
    /// 用户口径：「这些模组有自己的阶层，gdp，财富占比，特产等等，**读这些模组自己的**」⇒ 这里就是那个读取层。
    ///
    /// ## 纪律
    /// · **只用反射**：不引用第三方程序集、不 `Assembly.Load`、不补三方 Harmony（帝盒 README 明令禁止给它的前缀再打补丁）；
    /// · **逐项 fail-soft**：每个成员独立 try/catch，拿不到就返回 false，调用方保持原值（绝不写 0 冒充数据）；
    /// · **会话内缓存**：`MethodInfo` 只在第一次解析，之后常数级；
    /// · **不抛异常**：任何异常一律当"没有该能力"。
    ///
    /// ## 已核实的三方接口（见 docs/分析-帝盒EmpireCraft经济系统.md §4）
    /// · 人口（含虚拟人口）：`EmpireCraft.Scripts.GeneralSystems.CityPopulationSystem.GetTotal(City)` → float
    /// · 城市收入（它自己的年化值）：`CityPopulationData.last_income`（经 `CityExtension.GetOrCreate(City,bool)` 取）
    /// · 国家金库：`KingdomExtension.GetTreasuryBalance(Kingdom)` → long
    /// · 行政控制力：`AdministrativeControlSystem.Get(City)` → float（0~1）
    /// </summary>
    internal static class CompatMetrics
    {
        private const string EcPopulationType = "EmpireCraft.Scripts.GeneralSystems.CityPopulationSystem";
        private const string EcControlType = "EmpireCraft.Scripts.GeneralSystems.AdministrativeControlSystem";
        private const string EcKingdomExtType = "EmpireCraft.Scripts.GameClassExtensions.KingdomExtension";
        private const string EcCityExtType = "EmpireCraft.Scripts.GameClassExtensions.CityExtension";
        private const string EcMarketType = "EmpireCraft.Scripts.GeneralSystems.MarketSystem";
        private const string EcTreasuryType = "EmpireCraft.Scripts.GeneralSystems.TreasurySystem";

        private static bool _resolved;      // 只有**全部成功**才算 settled；失败允许重试
        private static float _nextRetryAt;  // 失败重试节流（秒，基于 Time.unscaledTime）
        private static string _diag = "";
        private static string _lastOverride = "";
        private static bool _probeRefreshed;   // 首次成功覆盖后刷新探针一次   // 诊断：最后看到多少程序集/是否见到帝盒程序集
        private static MethodInfo _mCityTotal;      // GetTotal(City) → float
        private static MethodInfo _mControlGet;     // Get(City) → float
        private static MethodInfo _mTreasury;       // GetTreasuryBalance(Kingdom) → long
        private static MethodInfo _mReport;         // TreasurySystem.Report(Kingdom) → TreasuryReport
        private static MethodInfo _mCityTreasury;   // CityExtension.GetTreasuryBalance(City) → long
        private static MethodInfo _mGetEmpire;      // Kingdom.GetEmpire() → Empire（帝国榜用）
        private static MethodInfo _mSubMoney;       // KingdomExtension.SubMoney(Kingdom,int)
        private static MethodInfo _mAddMoney;       // KingdomExtension.AddMoney(Kingdom,int)
        private static MethodInfo _mGetOrCreate;    // CityExtension.GetOrCreate(City,bool) → CityExtraData（城市收入用）

        /// <summary>是否已经成功解析到至少一项帝盒能力（供日志/诊断）。</summary>
        internal static bool AnyAvailable
        {
            get { Resolve(); return _mCityTotal != null || _mControlGet != null || _mTreasury != null; }
        }

        /// <summary>在已加载程序集里按**全名**找类型（不 Load、不 GetType(string) 的静态入口）。</summary>
        /// <summary>按**简单类型名**兜底扫（帝盒是源码模组，程序集名带中文/改过，namespace 也可能变）。</summary>
        private static Type FindTypeBySimpleName(string pSimpleName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Type[] ts;
                    try { ts = asms[i].GetTypes(); } catch (Exception) { continue; }
                    for (int k = 0; k < ts.Length; k++)
                    {
                        if (ts[k] != null && ts[k].Name == pSimpleName) return ts[k];
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        private static Type FindType(string pFullName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    try
                    {
                        Type t = asms[i].GetType(pFullName, false);
                        if (t != null) return t;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// 【2026-10-24】帝盒程序集是否**已在运行时加载**（供 `CompatMode` 的启用判据用）。
        /// 为什么不用「DLL 文件存在」：`StreamingAssets\mods\NML\CompiledMods\` 里帝盒的 DLL
        /// 在停用后**仍留盘**（实测 `长明火_CHM_EMPIRECRAFT_帝国盒子_.dll` 就在），文件判据会假阳。
        /// ⚠️ 这里刻意**不调用 `Resolve()`**：判据要极轻，不能被完整反射解析拖慢（`Active` 在补丁里是热点读）。
        /// 命中一次即由调用方缓存，故此处每次扫一遍可接受；失败一律当"不在"。
        /// </summary>
        private static int _presenceGeneration;
        private static int _lastPresenceGeneration = -1;
        private static bool _present;

        static CompatMetrics()
        {
            AppDomain.CurrentDomain.AssemblyLoad += (_, __) =>
                System.Threading.Interlocked.Increment(ref _presenceGeneration);
        }

        internal static bool Present()
        {
            int generation = System.Threading.Volatile.Read(ref _presenceGeneration);
            if (_lastPresenceGeneration == generation) return _present;
            try
            {
                _present = FindType(EcKingdomExtType) != null || FindType(EcCityExtType) != null ||
                    FindType(EcPopulationType) != null || FindTypeBySimpleName("KingdomExtension") != null;
                _lastPresenceGeneration = generation;
                return _present;
            }
            catch (Exception) { return false; }
        }

        private static void Resolve()
        {
            if (_resolved) return;
            // ⚠️【实机 2026-10-22】不能"失败即永久缓存"：模组加载顺序不一定（我们的 OnModLoad 可能早于帝盒），
            //   第一次解析时帝盒程序集还没进 AppDomain ⇒ 永远「缺」。改为失败可重试（2 秒节流）。
            float now = Time.unscaledTime;
            if (now < _nextRetryAt) return;
            _nextRetryAt = now + 2f;
            try
            {
                Type pop = FindType(EcPopulationType) ?? FindTypeBySimpleName("CityPopulationSystem");
                if (pop != null && _mCityTotal == null)
                {
                    try { _mCityTotal = pop.GetMethod("GetTotal", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City) }, null); }
                    catch (Exception) { }
                }
                Type ctl = FindType(EcControlType) ?? FindTypeBySimpleName("AdministrativeControlSystem");
                if (ctl != null && _mControlGet == null)
                {
                    try { _mControlGet = ctl.GetMethod("Get", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City) }, null); }
                    catch (Exception) { }
                }
                Type cext = FindType(EcCityExtType) ?? FindTypeBySimpleName("CityExtension");
                if (cext != null && _mGetOrCreate == null)
                {
                    try { _mGetOrCreate = cext.GetMethod("GetOrCreate", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), typeof(bool) }, null); }
                    catch (Exception) { }
                }
                if (cext != null && _mCityTreasury == null)
                {
                    try { _mCityTreasury = cext.GetMethod("GetTreasuryBalance", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City) }, null); }
                    catch (Exception) { }
                }
                Type kex2 = FindType(EcKingdomExtType) ?? FindTypeBySimpleName("KingdomExtension");
                if (kex2 != null)
                {
                    try { if (_mSubMoney == null) _mSubMoney = kex2.GetMethod("SubMoney", BindingFlags.Public | BindingFlags.Static); } catch (Exception) { }
                    try { if (_mAddMoney == null) _mAddMoney = kex2.GetMethod("AddMoney", BindingFlags.Public | BindingFlags.Static); } catch (Exception) { }
                }
                if (kex2 != null && _mGetEmpire == null)
                {
                    try { _mGetEmpire = kex2.GetMethod("GetEmpire", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null); }
                    catch (Exception) { }
                }
                if (_mGetEmpire == null)
                {
                    // 兜底：帝盒的 EmpireManager（按简单名扫，可能叫 GetEmpire/Of/EmpireOf）
                    Type em = FindTypeBySimpleName("EmpireManager");
                    if (em != null)
                    {
                        foreach (string cand in new[] { "GetEmpire", "Of", "EmpireOf", "GetEmpireOf" })
                        {
                            try { _mGetEmpire = em.GetMethod(cand, BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null); }
                            catch (Exception) { }
                            if (_mGetEmpire != null) break;
                        }
                    }
                }
                Type tsu = FindType(EcTreasuryType) ?? FindTypeBySimpleName("TreasurySystem");
                if (tsu != null && _mReport == null)
                {
                    try { _mReport = tsu.GetMethod("Report", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null); }
                    catch (Exception) { }
                }
                Type kext = FindType(EcKingdomExtType) ?? FindTypeBySimpleName("KingdomExtension");
                if (kext != null && _mTreasury == null)
                {
                    try { _mTreasury = kext.GetMethod("GetTreasuryBalance", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null); }
                    catch (Exception) { }
                }
                if (_mCityTotal != null && _mControlGet != null && _mTreasury != null) _resolved = true;
                try
                {
                    Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                    int ecAsm = 0;
                    for (int i = 0; i < asms.Length; i++)
                    {
                        string n = null;
                        try { n = asms[i].GetName() != null ? asms[i].GetName().Name : null; } catch (Exception) { }
                        if (n != null && (n.IndexOf("EmpireCraft", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("EMPIRECRAFT", StringComparison.OrdinalIgnoreCase) >= 0)) ecAsm++;
                    }
                    _diag = "程序集=" + asms.Length + " 帝盒程序集=" + ecAsm;
                }
                catch (Exception) { }
            }
            catch (Exception) { }
        }


        /// <summary>
        /// 【P2 主体 · 2026-10-23】**整格换口径**：兼容模式下把面板的 GDP / 人均 / 人口换成帝盒的数。
        ///
        /// 为什么必须整格换：我们的 `GDP = Σ 实体小人财富`，帝盒把人口虚拟化后实体只有几个人
        /// （实测世界 18924 人、我们只算出 GDP 567）。补分母救不了分子 ⇒ 直接读它的总账。
        ///
        /// 口径（用户 Q1 = ①）：GDP ← 它的**年收入**（`TreasurySystem.Report(kingdom).income`）；
        /// 人口 ← `CityPopulationSystem.GetTotal(city)` 求和；人均 ← 两者相除。
        /// **不做派生产出**：不累加 `last_income`、不算 GDP 代理。任一项拿不到 ⇒ **保持原值**（绝不写 0 冒充）。
        /// </summary>
        /// <summary>
        /// 【帝国榜 · 2026-10-23】读帝盒的帝国级金币：`EmpireCraft.Scripts.Layer.Empire.CurrentMoney`
        /// （`Layer/Empire.cs:103` = `CoreKingdom.GetMoney()`），名称取 `data.name`，成员数取 `kingdoms_list.Count`。
        /// 用户裁定：帝国榜的 GDP 列就用 `CurrentMoney`（现成、与帝盒自己的面板同源，不做派生）。
        /// </summary>
        internal static bool TryKingdomEmpire(Kingdom pKingdom, out string pName, out long pMoney, out int pMembers)
        {
            pName = null; pMoney = 0L; pMembers = 0;
            if (pKingdom == null) return false;
            try
            {
                Resolve();
                object empire = null;
                if (_mGetEmpire != null) empire = _mGetEmpire.Invoke(null, new object[] { pKingdom });
                if (empire == null) return false;
                object nm = ReadObj(empire, "data");
                if (nm != null) { object nameV = ReadObj(nm, "name"); pName = nameV as string; }
                object moneyV = ReadObj(empire, "CurrentMoney");
                if (moneyV != null) pMoney = Convert.ToInt64(moneyV);
                object listV = ReadObj(empire, "kingdoms_list");
                var list = listV as System.Collections.IList;
                if (list != null) pMembers = list.Count;
                return pName != null || pMoney != 0L;
            }
            catch (Exception) { return false; }
        }

        private static object ReadObj(object pObj, string pName)
        {
            try
            {
                Type t = pObj.GetType();
                System.Reflection.PropertyInfo pi = t.GetProperty(pName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (pi != null) return pi.GetValue(pObj, null);
                System.Reflection.FieldInfo fi = t.GetField(pName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (fi != null) return fi.GetValue(pObj);
            }
            catch (Exception) { }
            return null;
        }
        /// <summary>
        /// 【F · 2026-10-23】城市收入 = 帝盒 `CityPopulationData.last_income`（它自己的年化收入）。
        /// 路径：`CityExtension.GetOrCreate(city, true)` → 字段 `population` → 字段 `last_income`。
        /// 拿不到 ⇒ false（调用方保持原值）。
        /// </summary>
        internal static bool TryCityIncome(City pCity, out long pValue)
        {
            pValue = 0L;
            if (pCity == null) return false;
            try
            {
                Resolve();
                if (_mGetOrCreate == null) return false;
                object ext = _mGetOrCreate.Invoke(null, new object[] { pCity, true });
                if (ext == null) return false;
                object pop = ReadObj(ext, "population");
                if (pop == null) return false;
                object inc = ReadObj(pop, "last_income");
                if (inc == null) return false;
                pValue = Convert.ToInt64(Convert.ToSingle(inc));
                return pValue > 0L;
            }
            catch (Exception) { return false; }
        }
        // ── 帝盒市场（帝国级四商品：食物/木材/石头/金属）────────────────────────
        // 帝盒 `MarketSystem`：`Goods = {Food, Wood, Stone, Metal}`、`Stock(City,Good)`、
        // `Capacity(City)`、`Price(City,Good)`。**它没有我们那 24 种商品**，所以兼容模式下
        // 市场区只展示这四种（帝国级流通由帝盒 Settle 负责），我们自己的行情表隐藏。
        private static MethodInfo _mStock, _mCap, _mPrice;
        private static object[] _goodsEnum;
        private static float _marketRetryAt;               // 失败重试节流（秒，基于 Time.unscaledTime）
        private static string _marketDiag = "未探测";       // 诊断：市场反射解析到哪一步（Describe/探针一眼看清）

        private static void ResolveMarket()
        {
            if (_mPrice != null) return;
            // 同主 Resolve：加载顺序不保证（我们的 OnModLoad 可能早于帝盒）⇒ 失败**允许重试**，但必须节流，
            // 否则面板每次刷新都会把全部程序集的类型扫两遍（FindTypeBySimpleName 是 O(全部类型)，实机会卡）。
            float now = Time.unscaledTime;
            if (now < _marketRetryAt) return;
            _marketRetryAt = now + 2f;
            try
            {
                Type ms = FindType(EcMarketType) ?? FindTypeBySimpleName("MarketSystem");
                if (ms == null) { _marketDiag = "缺：找不到 MarketSystem 类型"; return; }
                Type goodT = null;
                try
                {
                    FieldInfo gf = ms.GetField("Goods", BindingFlags.Public | BindingFlags.Static);
                    if (gf == null) { _marketDiag = "缺：MarketSystem.Goods 字段没找到"; return; }
                    Array arr = gf.GetValue(null) as Array;
                    if (arr == null || arr.Length == 0) { _marketDiag = "缺：MarketSystem.Goods 为空"; return; }
                    // ⚠️ `Good` 是 MarketSystem 的**嵌套枚举**（全名 `MarketSystem+Good`，已核对其源码
                    //    MarketSystem.cs:24），所以商品类型只能从 `Goods` 的**元素类型**取，绝不能写 typeof(object)。
                    goodT = arr.GetType().GetElementType();
                    _goodsEnum = new object[arr.Length];
                    for (int i = 0; i < arr.Length; i++) _goodsEnum[i] = arr.GetValue(i);
                }
                catch (Exception e) { _marketDiag = "缺：读 Goods 异常 " + e.GetType().Name; return; }
                if (goodT == null) { _marketDiag = "缺：Goods 元素类型读不出"; return; }
                // 三个方法的签名（已核对其源码 MarketSystem.cs:54 / :83 / :204）：
                //   Stock(City, Good) / Capacity(City) / Price(City, Good)
                try { _mStock = ms.GetMethod("Stock", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), goodT }, null); } catch (Exception) { }
                try { _mCap = ms.GetMethod("Capacity", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City) }, null); } catch (Exception) { }
                try { _mPrice = ms.GetMethod("Price", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), goodT }, null); } catch (Exception) { }
                _marketDiag = _mPrice != null
                    ? ("OK 商品=" + _goodsEnum.Length + " 方法[Stock=" + (_mStock != null ? "OK" : "缺")
                       + " Capacity=" + (_mCap != null ? "OK" : "缺") + " Price=OK]")
                    : ("缺：Price 方法没找到（参数 City," + goodT.Name + "）");
            }
            catch (Exception e) { _marketDiag = "缺：探测异常 " + e.GetType().Name; }
        }

        /// <summary>帝盒四商品名（食物/木材/石头/金属），拿不到返回 0。</summary>
        internal static int MarketGoodCount { get { ResolveMarket(); return _goodsEnum != null ? _goodsEnum.Length : 0; } }

        /// <summary>某城某商品的{库存, 容量, 价格}（帝盒口径）。</summary>
        internal static bool TryMarketSlot(City pCity, int pIndex, out int pStock, out int pCap, out float pPrice)
        {
            pStock = 0; pCap = 0; pPrice = 0f;
            if (pCity == null) return false;
            try
            {
                ResolveMarket();
                if (_mPrice == null || _goodsEnum == null || pIndex < 0 || pIndex >= _goodsEnum.Length) return false;
                pPrice = Convert.ToSingle(_mPrice.Invoke(null, new[] { (object)pCity, _goodsEnum[pIndex] }));
                if (_mStock != null) pStock = Convert.ToInt32(_mStock.Invoke(null, new[] { (object)pCity, _goodsEnum[pIndex] }));
                if (_mCap != null) pCap = Convert.ToInt32(_mCap.Invoke(null, new object[] { pCity }));
                return true;
            }
            catch (Exception) { return false; }
        }
        /// <summary>帝盒王国国库写入口：`KingdomExtension.SubMoney/AddMoney`（long，1:1 金币）。失败不半扣。</summary>
        internal static bool TrySpendKingdomTreasury(Kingdom pKingdom, long pAmount, out long pAfter)
        {
            pAfter = 0L;
            if (pKingdom == null || pAmount <= 0L) return false;
            try
            {
                Resolve();
                long now;
                if (!TryKingdomTreasury(pKingdom, out now)) return false;
                if (now < pAmount) return false;
                if (_mSubMoney == null) return false;
                _mSubMoney.Invoke(null, new object[] { pKingdom, (int)System.Math.Min(pAmount, int.MaxValue) });
                TryKingdomTreasury(pKingdom, out pAfter);
                return true;
            }
            catch (Exception) { return false; }
        }

        internal static bool TryAddKingdomTreasury(Kingdom pKingdom, long pAmount, out long pAfter)
        {
            pAfter = 0L;
            if (pKingdom == null || pAmount <= 0L) return false;
            try
            {
                Resolve();
                if (_mAddMoney == null) return false;
                _mAddMoney.Invoke(null, new object[] { pKingdom, (int)System.Math.Min(pAmount, int.MaxValue) });
                TryKingdomTreasury(pKingdom, out pAfter);
                return true;
            }
            catch (Exception) { return false; }
        }
        // ── 帝盒「民间账本」读写口（事件层：向国民征税 / 济贫发放）────────────────────
        // 已核对其源码（**装在这台机器上的那一版**，逐行读过，不是猜的）：
        //   · 民间**真钱**：`EnterpriseSystem.cs:66-91`
        //       `Cash(CityPopulationData)`        → long（`civilian_wallet_reserve.cash`）
        //       `CashIn(CityPopulationData,long)` → void（进民间现金）
        //       `TakeCash(CityPopulationData,long)` → long（实扣，扣不到返回 0）
        //       `TaxableCash(City, CityPopulationData)` → long（每户底线以上部分的一半 = 可征税现金）
        //     ⚠️ 它自己的注释写死：「private_savings 仍是民间资产估值(含存货)，**不再收真钱，也不凭空兑成钱**」
        //        ⇒ 我们**绝不**把 `Savings()` 的估值当现金搬进国库（那就是凭空造钱）。
        //   · 民间**资产估值**（含存货，非现金）：`PopulationEconomySystem.cs:390-489`
        //       `Savings(City, CityPopulationData)` → float（-1 = 未建账，调用即懒建账）
        //       `AddSavings(City, CityPopulationData, float)` → void
        //     只用于**只读诊断/上报**，不做任何金钱转移的载体。
        //   · 取账本对象：`CityPopulationSystem.cs:458 Get(City)` → `CityPopulationData`
        //   · 征税入账（它自己的税收管道，含控制力/流失/腐败/央地分成）：`TreasurySystem.cs:264 CollectResidentTax(City,int,TreasuryCategory)`
        // 纪律同本文件：只反射、逐项 fail-soft、拿不到就返回 false（调用方保持跳过，绝不回退去动我们的钱）。
        private const string EcEnterpriseType = "EmpireCraft.Scripts.GeneralSystems.EnterpriseSystem";
        private const string EcPopEconomyType = "EmpireCraft.Scripts.GeneralSystems.PopulationEconomySystem";
        private const string EcTreasuryCategoryType = "EmpireCraft.Scripts.GeneralSystems.TreasuryCategory";

        private static MethodInfo _mPopData;         // CityPopulationSystem.Get(City) → CityPopulationData
        private static MethodInfo _mEcCash;          // EnterpriseSystem.Cash(data) → long
        private static MethodInfo _mEcCashIn;        // EnterpriseSystem.CashIn(data, long)
        private static MethodInfo _mEcTakeCash;      // EnterpriseSystem.TakeCash(data, long) → long
        private static MethodInfo _mEcTaxableCash;   // EnterpriseSystem.TaxableCash(City, data) → long
        private static MethodInfo _mEcSavings;       // PopulationEconomySystem.Savings(City, data) → float
        private static MethodInfo _mEcResidentTax;   // TreasurySystem.CollectResidentTax(City, int, TreasuryCategory)
        private static object _ecResidentTaxCat;     // TreasuryCategory.ResidentTax（枚举值，反射来的）
        private static bool _residentResolved;       // 民间账本这一组是否已齐（缺任何一项都算没齐）
        private static float _residentRetryAt;       // 失败重试节流（秒，与 Resolve/ResolveMarket 同款）
        private static string _residentDiag = "未探测";
        // 分配用的复用缓冲（只在事件执行/面板刷新这种低频路径上用，不接年度热路径）
        private static readonly List<City> _ecCityPool = new List<City>(32);
        private static readonly List<long> _ecWeightPool = new List<long>(32);

        private static void ResolveResident()
        {
            if (_residentResolved) return;
            float now = Time.unscaledTime;
            if (now < _residentRetryAt) return;
            _residentRetryAt = now + 2f;
            try
            {
                Type ps = FindType(EcPopulationType) ?? FindTypeBySimpleName("CityPopulationSystem");
                if (ps != null && _mPopData == null)
                {
                    try { _mPopData = ps.GetMethod("Get", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City) }, null); }
                    catch (Exception) { }
                }
                Type dataT = _mPopData != null ? _mPopData.ReturnType : FindTypeBySimpleName("CityPopulationData");
                Type ent = FindType(EcEnterpriseType) ?? FindTypeBySimpleName("EnterpriseSystem");
                if (ent != null && dataT != null)
                {
                    try { if (_mEcCash == null) _mEcCash = ent.GetMethod("Cash", BindingFlags.Public | BindingFlags.Static, null, new[] { dataT }, null); } catch (Exception) { }
                    try { if (_mEcCashIn == null) _mEcCashIn = ent.GetMethod("CashIn", BindingFlags.Public | BindingFlags.Static, null, new[] { dataT, typeof(long) }, null); } catch (Exception) { }
                    try { if (_mEcTakeCash == null) _mEcTakeCash = ent.GetMethod("TakeCash", BindingFlags.Public | BindingFlags.Static, null, new[] { dataT, typeof(long) }, null); } catch (Exception) { }
                    try { if (_mEcTaxableCash == null) _mEcTaxableCash = ent.GetMethod("TaxableCash", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), dataT }, null); } catch (Exception) { }
                }
                Type pe = FindType(EcPopEconomyType) ?? FindTypeBySimpleName("PopulationEconomySystem");
                if (pe != null && dataT != null && _mEcSavings == null)
                {
                    try { _mEcSavings = pe.GetMethod("Savings", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), dataT }, null); } catch (Exception) { }
                }
                Type tsu = FindType(EcTreasuryType) ?? FindTypeBySimpleName("TreasurySystem");
                Type catT = FindType(EcTreasuryCategoryType) ?? FindTypeBySimpleName("TreasuryCategory");
                if (tsu != null && catT != null)
                {
                    try { if (_mEcResidentTax == null) _mEcResidentTax = tsu.GetMethod("CollectResidentTax", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), typeof(int), catT }, null); } catch (Exception) { }
                    try { if (_ecResidentTaxCat == null) _ecResidentTaxCat = Enum.Parse(catT, "ResidentTax"); } catch (Exception) { }
                }
                _residentResolved = _mPopData != null && _mEcCash != null && _mEcCashIn != null
                    && _mEcTakeCash != null && _mEcTaxableCash != null && _mEcResidentTax != null && _ecResidentTaxCat != null;
                _residentDiag = _residentResolved
                    ? "OK[Cash/CashIn/TakeCash/TaxableCash/CollectResidentTax/Savings=" + (_mEcSavings != null ? "OK" : "缺") + "]"
                    : ("缺[账本=" + (_mPopData != null ? "OK" : "缺") + " 现金=" + (_mEcCash != null ? "OK" : "缺")
                       + " 可税=" + (_mEcTaxableCash != null ? "OK" : "缺") + " 扣现=" + (_mEcTakeCash != null ? "OK" : "缺")
                       + " 补现=" + (_mEcCashIn != null ? "OK" : "缺") + " 征税=" + (_mEcResidentTax != null ? "OK" : "缺")
                       + " 类目=" + (_ecResidentTaxCat != null ? "OK" : "缺") + "]");
            }
            catch (Exception e) { _residentDiag = "异常 " + e.GetType().Name; }
        }

        /// <summary>town 的帝盒账本对象（`CityPopulationSystem.Get`）；拿不到 ⇒ null。**会懒建空账**（帝盒自身语义）。</summary>
        private static object EcDataOf(City pCity)
        {
            if (pCity == null || _mPopData == null) return null;
            try { return _mPopData.Invoke(null, new object[] { pCity }); }
            catch (Exception) { return null; }
        }

        /// <summary>单城**民间真钱现金**（帝盒 `EnterpriseSystem.Cash` = `civilian_wallet_reserve.cash`）。</summary>
        internal static bool TryCityResidentCash(City pCity, out long pValue)
        {
            pValue = 0L;
            if (pCity == null) return false;
            try
            {
                ResolveResident();
                if (_mEcCash == null) return false;
                object data = EcDataOf(pCity);
                if (data == null) return false;
                pValue = Convert.ToInt64(_mEcCash.Invoke(null, new[] { data }));
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 单城**民间资产估值**（帝盒 `PopulationEconomySystem.Savings`，含存货、**不是现金**）。
        /// 只给诊断/上报看 —— 它的注释禁止把它当现金搬动（见本段头注释）。
        /// </summary>
        internal static bool TryCityResidentSavings(City pCity, out long pValue)
        {
            pValue = 0L;
            if (pCity == null) return false;
            try
            {
                ResolveResident();
                if (_mEcSavings == null) return false;
                object data = EcDataOf(pCity);
                if (data == null) return false;
                pValue = (long)Convert.ToSingle(_mEcSavings.Invoke(null, new[] { (object)pCity, data }));
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>全国**民间真钱现金**合计（各城 `Cash` 求和；求和只是汇总，不改口径）。</summary>
        internal static bool TryKingdomResidentCash(Kingdom pKingdom, out long pValue)
        {
            pValue = 0L;
            if (pKingdom == null) return false;
            try
            {
                ResolveResident();
                if (_mEcCash == null) return false;
                var cities = pKingdom.cities;
                if (cities == null || cities.Count == 0) return false;
                long sum = 0L;
                bool any = false;
                for (int i = 0; i < cities.Count; i++)
                {
                    City c = null;
                    try { c = cities[i]; } catch (Exception) { continue; }
                    if (c == null) continue;
                    object data = EcDataOf(c);
                    if (data == null) continue;
                    try { sum += Convert.ToInt64(_mEcCash.Invoke(null, new[] { data })); any = true; }
                    catch (Exception) { }
                }
                if (!any) return false;
                pValue = sum;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 【事件层 A2 · 向国民征税】帝盒口径的**真钱**转移：民间现金 → 帝盒城市税收管道。
        ///
        /// 逐城：`taxable = TaxableCash(city)`（每户底线以上部分的一半）→ `take = taxable × ratio`
        ///       → `TakeCash(data, take)`（实扣，扣不到返回 0）→ `CollectResidentTax(city, taken)`
        ///       （它自己的征管：控制力打折 / 税基流失 / 腐败漏损 / 央地分成都在里面，照它的规矩走）。
        /// 入账失败 ⇒ 把已扣的钱 `CashIn` 退回民间现金（**绝不凭空消失**）。
        /// 拿不到账本 / 无可税现金 ⇒ 返回 false，调用方保持"跳过"（不回退我们的 CollectFromResidents）。
        /// </summary>
        internal static bool TryCollectResidentTax(Kingdom pKingdom, float pRatio, out long pCollected)
        {
            pCollected = 0L;
            if (pKingdom == null || pRatio <= 0f) return false;
            try
            {
                ResolveResident();
                // 逐项判定本操作真正需要的成员（缺谁就跳过谁，不让一处缺失连带废掉另一件事）
                if (_mPopData == null || _mEcTaxableCash == null || _mEcTakeCash == null
                    || _mEcResidentTax == null || _ecResidentTaxCat == null) return false;
                var cities = pKingdom.cities;
                if (cities == null || cities.Count == 0) return false;
                long total = 0L;
                bool anyBase = false;
                for (int i = 0; i < cities.Count; i++)
                {
                    City c = null;
                    try { c = cities[i]; } catch (Exception) { continue; }
                    if (c == null || c.data == null) continue;
                    try
                    {
                        object data = EcDataOf(c);
                        if (data == null) continue;
                        long taxable = Convert.ToInt64(_mEcTaxableCash.Invoke(null, new[] { (object)c, data }));
                        if (taxable <= 0L) continue;
                        anyBase = true;
                        long want = (long)(taxable * (double)pRatio);
                        if (want <= 0L) continue;
                        if (want > taxable) want = taxable;
                        long taken = Convert.ToInt64(_mEcTakeCash.Invoke(null, new[] { data, (object)want }));
                        if (taken <= 0L) continue;
                        try
                        {
                            _mEcResidentTax.Invoke(null, new object[] { c, (int)System.Math.Min(taken, int.MaxValue), _ecResidentTaxCat });
                        }
                        catch (Exception)
                        {
                            // 入账失败：钱已经从居民手里扣走 ⇒ 原额退回民间现金，绝不吞掉
                            try { _mEcCashIn.Invoke(null, new[] { data, (object)taken }); } catch (Exception) { }
                            continue;
                        }
                        total += taken;
                    }
                    catch (Exception) { }
                }
                pCollected = total;
                return anyBase || total > 0L;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 【事件层 A2 · 济贫发放】帝盒口径的**真钱**转移：帝盒王国国库 → 各城民间现金。
        ///
        /// 顺序刻意是「先验余额 → 再从国库扣 → 再逐城进民间现金」：
        ///   · 余额不足 / 写口缺失 ⇒ 返回 false，**一分不动**（不半扣）；
        ///   · 逐城权重 = 该城**平民桶**人口（`TryCityClassBuckets` 的 common）；读不到平民桶就退化为总人口；
        ///   · 某城补不进去（反射失败）⇒ 该份额留在手里，最后**退回国库**（`AddMoney`），不凭空消失。
        /// 拿不到账本 ⇒ 返回 false，调用方保持"跳过"（不回退我们的 TrySpend/DistributeToPoor）。
        /// </summary>
        internal static bool TryRelieveResidents(Kingdom pKingdom, long pAmount, out long pGiven)
        {
            pGiven = 0L;
            if (pKingdom == null || pAmount <= 0L) return false;
            try
            {
                ResolveResident();
                if (_mPopData == null || _mEcCashIn == null) return false;
                Resolve();
                if (_mSubMoney == null || _mAddMoney == null) return false;
                long balance;
                if (!TryKingdomTreasury(pKingdom, out balance) || balance < pAmount) return false;
                var cities = pKingdom.cities;
                if (cities == null || cities.Count == 0) return false;

                // 1) 先收权重（平民桶优先，退化为总人口）；顺带算出总权重
                _ecCityPool.Clear();
                _ecWeightPool.Clear();
                long weightSum = 0L;
                for (int i = 0; i < cities.Count; i++)
                {
                    City c = null;
                    try { c = cities[i]; } catch (Exception) { continue; }
                    if (c == null || c.data == null) continue;
                    if (EcDataOf(c) == null) continue;      // 该城在帝盒那边没有账本 ⇒ 不参与分配（钱不发给没有账的人）
                    long w = 0L;
                    float common, noble, soldier, citizen;
                    if (TryCityClassBuckets(c, out noble, out soldier, out citizen, out common) && common > 0f)
                        w = (long)common;
                    else
                    {
                        float pop;
                        if (TryCityPopulation(c, out pop) && pop > 0f) w = (long)pop;
                    }
                    if (w <= 0L) continue;
                    _ecCityPool.Add(c);
                    _ecWeightPool.Add(w);
                    weightSum += w;
                }
                if (_ecCityPool.Count == 0 || weightSum <= 0L) return false;

                // 2) 从帝盒国库扣（扣之前已验过余额）
                try { _mSubMoney.Invoke(null, new object[] { pKingdom, (int)System.Math.Min(pAmount, int.MaxValue) }); }
                catch (Exception) { return false; }

                // 3) 逐城进民间现金；余数给最后一个城，发不出去的退回国库
                long left = pAmount;
                for (int i = 0; i < _ecCityPool.Count && left > 0L; i++)
                {
                    long share = (i == _ecCityPool.Count - 1) ? left : (long)((double)pAmount * _ecWeightPool[i] / weightSum);
                    if (share <= 0L) continue;
                    if (share > left) share = left;
                    try
                    {
                        object data = EcDataOf(_ecCityPool[i]);
                        if (data == null) continue;
                        _mEcCashIn.Invoke(null, new[] { data, (object)share });
                        left -= share;
                        pGiven += share;
                    }
                    catch (Exception) { }
                }
                if (left > 0L)
                {
                    try { _mAddMoney.Invoke(null, new object[] { pKingdom, (int)System.Math.Min(left, int.MaxValue) }); } catch (Exception) { }
                }
                return pGiven > 0L;
            }
            catch (Exception) { return false; }
        }

        /// <summary>上一次兼容覆盖的中间结果（供日志/探针诊断）。</summary>
        internal static string LastOverride() { return _lastOverride; }

        internal static void OverrideKingdoms(Dictionary<long, KingdomStats> pStats)
        {
            _lastOverride = "entry stats=" + (pStats != null ? pStats.Count.ToString() : "null") + " active=" + (Core.Compat.CompatMode.Active ? "1" : "0");
            if (pStats == null || pStats.Count == 0) { _lastOverride += " ⇒ 早退：无王国统计"; return; }
            Resolve();
            if (_mReport == null) { _lastOverride += " ⇒ Report=缺"; return; }
            int ov = 0; long sumIn = 0L; string sample = ""; int seen = 0;
            try
            {
                if (World.world == null || World.world.kingdoms == null) { _lastOverride += " ⇒ 世界/王国列表为空"; return; }
                foreach (var k in World.world.kingdoms)
                {
                    if (k == null || k.data == null) continue;
                    seen++;
                    KingdomStats st;
                    if (!pStats.TryGetValue(k.data.id, out st) || st == null) continue;
                    long income, expense, balance;
                    if (!TryKingdomFiscal(k, out income, out expense, out balance)) continue;
                    // 【实测 2026-10-23】帝盒 `TreasurySystem.Report` 在我们的调用时机返回**全 0**（它的 Enabled 闸），
                    //   所以收入为 0 时回落到它的**金库余额**（KingdomExtension.GetTreasuryBalance，同样是它自己的数）。
                    long treasury = 0L;
                    bool hasTreasury = TryKingdomTreasury(k, out treasury);
                    if (income <= 0 && hasTreasury && treasury > 0) income = treasury;
                    if (income <= 0) continue;
                    st.GDP = income;                       // 面板「GDP」位 = 它的年收入（口径见 docs）
                    ov++; sumIn += income;
                    if (sample.Length < 120) sample += k.data.name + ":" + income + "(t=" + (hasTreasury ? treasury.ToString() : "-") + ") ";
                    float pop;
                    if (TryKingdomPopulation(k, out pop) && pop > 0.5f)
                    {
                        st.Population = (int)pop;
                        st.AvgWealth = income / pop;       // 两个数都来自它
                    }
                }
                _lastOverride = "王國=" + seen + " 覆盖=" + ov + " 收入和=" + sumIn + " 样本=[" + sample.Trim() + "]";
                // 【2026-10-24】启动瞬间帝盒程序集还没加载 ⇒ 探针里"反射全缺"是假象。首次成功覆盖后刷新一次探针，
                //   让 compat_probe.txt 反映**真实运行态**（含 市场=/民间账本= 的解析结果）。
                if (ov > 0 && !_probeRefreshed)
                {
                    _probeRefreshed = true;
                    try { Core.Compat.CompatMode.WriteProbe(); } catch (Exception) { }
                }
            }
            catch (Exception e) { _lastOverride += " ⇒ 异常:" + e.GetType().Name; }
        }
        /// <summary>城的金库余额（帝盒 `CityExtraData.Money` 口径）。</summary>
        internal static bool TryCityTreasury(City pCity, out long pValue)
        {
            pValue = 0L;
            if (pCity == null) return false;
            try
            {
                Resolve();
                if (_mCityTreasury == null) return false;
                object r = _mCityTreasury.Invoke(null, new object[] { pCity });
                if (r == null) return false;
                pValue = Convert.ToInt64(r);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>国家总账：收入 / 支出 / 经营余额（帝盒 `TreasurySystem.Report(kingdom)`）。</summary>
        internal static bool TryKingdomFiscal(Kingdom pKingdom, out long pIncome, out long pExpense, out long pBalance)
        {
            pIncome = 0L; pExpense = 0L; pBalance = 0L;
            if (pKingdom == null) return false;
            try
            {
                Resolve();
                if (_mReport == null) return false;
                object r = _mReport.Invoke(null, new object[] { pKingdom });
                if (r == null) return false;
                pIncome = ReadLong(r, "income");
                pExpense = ReadLong(r, "expense");
                pBalance = ReadLong(r, "operating_balance");
                return true;
            }
            catch (Exception) { return false; }
        }

        private static long ReadLong(object pObj, string pField)
        {
            try
            {
                Type t = pObj.GetType();
                FieldInfo f = t.GetField(pField, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (f != null) return Convert.ToInt64(f.GetValue(pObj));
                PropertyInfo pi = t.GetProperty(pField, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (pi != null) return Convert.ToInt64(pi.GetValue(pObj, null));
            }
            catch (Exception) { }
            return 0L;
        }
        /// <summary>单城人口（**含帝盒的虚拟人口**）。拿不到 ⇒ false（调用方保持原值）。</summary>
        internal static bool TryCityPopulation(City pCity, out float pValue)
        {
            pValue = 0f;
            if (pCity == null) return false;
            try
            {
                Resolve();
                if (_mCityTotal == null) return false;
                object r = _mCityTotal.Invoke(null, new object[] { pCity });
                if (r == null) return false;
                pValue = Convert.ToSingle(r);
                return pValue > 0f;
            }
            catch (Exception) { return false; }
        }

        /// <summary>全国人口 = 各城人口求和（城级是帝盒口径，求和只是汇总，不改变口径）。</summary>
        internal static bool TryKingdomPopulation(Kingdom pKingdom, out float pValue)
        {
            pValue = 0f;
            if (pKingdom == null) return false;
            try
            {
                Resolve();
                if (_mCityTotal == null) return false;
                var cities = pKingdom.cities;
                if (cities == null || cities.Count == 0) return false;
                float sum = 0f;
                bool any = false;
                for (int i = 0; i < cities.Count; i++)
                {
                    City c = null;
                    try { c = cities[i]; } catch (Exception) { continue; }
                    if (c == null) continue;
                    float v;
                    if (TryCityPopulation(c, out v)) { sum += v; any = true; }
                }
                if (!any) return false;
                pValue = sum;
                return sum > 0f;
            }
            catch (Exception) { return false; }
        }

        /// <summary>城的行政控制力 0~1（帝盒口径；我们只用来上色）。</summary>
        internal static bool TryCityControl(City pCity, out float pValue)
        {
            pValue = 0f;
            if (pCity == null) return false;
            try
            {
                Resolve();
                if (_mControlGet == null) return false;
                object r = _mControlGet.Invoke(null, new object[] { pCity });
                if (r == null) return false;
                pValue = Convert.ToSingle(r);
                return true;
            }
            catch (Exception) { return false; }
        }

        // ── 帝盒 12 阶层 → 我们面板的 4 桶 ───────────────────────────────────────
        // 枚举位置（**已核实其源码** `EC/Scripts/GeneralSystems/ClassSystem.cs:5-18`，声明顺序即值、0 起）：
        //   Labour(0) Peasant(1) Merchant(2) Army(3) Officer(4) Noble(5)
        //   Landlord(6) Citizen(7) Slave(8) SlaveOwner(9) Guoren(10) Yeren(11)
        // 数据载体（已核实 `EC/Scripts/Data/CityPopulationData.cs:34` / `:13-26`、
        // `GameClassExtensions/CityExtension.cs:217`）：
        //   `CityExtraData.population`（字段）→ `CityPopulationData.groups`（`List<PopGroup>`）
        //   → 每组 `social_class`（`SocialClass` 字段）+ `size`（float，**含虚拟人口**）+ `named`（实体数）
        //
        // ## 为什么这样并桶（用户裁定，不许自己发挥）
        // 我们面板只有 4 桶（贵族/士兵/市民/平民），帝盒有 12 阶层。按**所有权与职能**归并：
        //   贵族 ← Noble + Landlord + SlaveOwner —— 三者都是"有产食利"的一端（领主、地主、奴隶主），
        //          在我们那套 4 阶层里对应 `estate_name_noble` 这一格；
        //   士兵 ← Army + Officer                 —— 武装力量本体 + 其军官，对应 `estate_name_soldier`；
        //   市民 ← Merchant + Citizen             —— 工商与城居者，对应 `estate_name_burgher`；
        //   平民 ← Labour + Peasant + Guoren + Yeren + Slave —— 出力者（工人、农民、国人/野人、奴隶），
        //          对应 `estate_name_commoner`；`Guoren`/`Yeren` 归平民与帝盒自己的 `IsPeasantry` 一致
        //          （`ClassSystem.cs:28-29`：`Peasant | Guoren | Yeren`）。
        // 12 桶全覆盖、无遗漏、不重不漏（5+2+2+5 = 12）。
        //
        // 映射先按**枚举名字**认（它若将来调整声明顺序也不会错档），名字认不出再按 0 起下标兜底。
        // 返回 0=贵族 1=士兵 2=市民 3=平民；-1=不认识（该组跳过，不硬塞）。
        private static int EcClassBucketOf(string pName, int pIndex)
        {
            if (!string.IsNullOrEmpty(pName))
            {
                switch (pName)
                {
                    case "Noble": case "Landlord": case "SlaveOwner": return 0;
                    case "Army": case "Officer": return 1;
                    case "Merchant": case "Citizen": return 2;
                    case "Labour": case "Peasant": case "Guoren": case "Yeren": case "Slave": return 3;
                }
            }
            switch (pIndex)
            {
                case 0: case 1: case 8: case 10: case 11: return 3;   // Labour Peasant Slave Guoren Yeren
                case 2: case 7: return 2;                             // Merchant Citizen
                case 3: case 4: return 1;                             // Army Officer
                case 5: case 6: case 9: return 0;                     // Noble Landlord SlaveOwner
            }
            return -1;
        }

        /// <summary>
        /// 城的 4 桶阶层人口（**帝盒口径，含虚拟人口**）。拿不到 ⇒ false（调用方保持今天的输出）。
        ///
        /// 路径：`CityExtension.GetOrCreate(city, true)` → 字段 `population` → 字段 `groups`（`IList`）
        ///      → 每组 `social_class` / `size`。
        /// ⚠️ `GetOrCreate` 的第二参数固定传 `true`（= 只查不建，查不到返回 null）：面板是**只读**的，
        ///    绝不能因为"打开面板"就在帝盒那边把城市数据建出来。同 `TryCityIncome` 的现有写法。
        /// ⚠️ 有 `groups` 但四桶合计为 0 ⇒ 当"没数据"返回 false（0 人与"读不到"是两件事）。
        /// </summary>
        internal static bool TryCityClassBuckets(City pCity, out float pNoble, out float pSoldier, out float pCitizen, out float pCommon)
        {
            pNoble = 0f; pSoldier = 0f; pCitizen = 0f; pCommon = 0f;
            if (pCity == null) return false;
            try
            {
                Resolve();
                if (_mGetOrCreate == null) return false;
                object ext = _mGetOrCreate.Invoke(null, new object[] { pCity, true });
                if (ext == null) return false;
                object pop = ReadObj(ext, "population");
                if (pop == null) return false;
                var groups = ReadObj(pop, "groups") as System.Collections.IList;
                if (groups == null || groups.Count == 0) return false;

                float noble = 0f, soldier = 0f, citizen = 0f, common = 0f;
                for (int i = 0; i < groups.Count; i++)
                {
                    // 逐项 fail-soft：这一组读不动就跳过这一组，不让一组坏数据毁掉整块
                    try
                    {
                        object g = groups[i];
                        if (g == null) continue;
                        object clsV = ReadObj(g, "social_class");
                        object sizeV = ReadObj(g, "size");
                        if (clsV == null || sizeV == null) continue;
                        int idx = -1;
                        string name = null;
                        try { name = clsV.ToString(); } catch (Exception) { }
                        try { idx = Convert.ToInt32(clsV); } catch (Exception) { idx = -1; }
                        float size = Convert.ToSingle(sizeV);
                        if (size <= 0f) continue;
                        switch (EcClassBucketOf(name, idx))
                        {
                            case 0: noble += size; break;
                            case 1: soldier += size; break;
                            case 2: citizen += size; break;
                            case 3: common += size; break;
                        }
                    }
                    catch (Exception) { }
                }
                float total = noble + soldier + citizen + common;
                if (total <= 0f) return false;
                pNoble = noble; pSoldier = soldier; pCitizen = citizen; pCommon = common;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>国家金库余额（帝盒自建的 long 账本，不是原版 gold）。</summary>
        internal static bool TryKingdomTreasury(Kingdom pKingdom, out long pValue)
        {
            pValue = 0L;
            if (pKingdom == null) return false;
            try
            {
                Resolve();
                if (_mTreasury == null) return false;
                object r = _mTreasury.Invoke(null, new object[] { pKingdom });
                if (r == null) return false;
                pValue = Convert.ToInt64(r);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>启动/年度日志用：一行说清解析到了哪几项（排障时不用猜）。</summary>
        internal static string Describe()
        {
            // 【2026-10-24 用户要求「没有帝国盒子就不要检测和显示帝盒相关的东西」】
            //   下面这些项**全是帝盒读取器**（人口/控制力/金库/民间账本/四商品市场）。
            //   没装帝盒时一行都不报，免得玩家在探针/设置窗口里看到一堆与自己无关的「缺」。
            if (!Core.Compat.CompatMode.EcDetected) return "";
            Resolve();
            ResolveMarket();
            ResolveResident();
            return (_diag.Length > 0 ? (_diag + "；") : "") + (_lastOverride.Length > 0 ? (_lastOverride + "；") : "") + "人口=" + (_mCityTotal != null ? "OK" : "缺")
                 + " 控制力=" + (_mControlGet != null ? "OK" : "缺")
                 + " 金库=" + (_mTreasury != null ? "OK" : "缺")
                 // 【2026-10-24】民间账本单独报：事件层「征税 / 济贫」能不能走帝盒，全看这一项
                 + " 民间账本=" + _residentDiag
                 // 【2026-10-23】市场单独报：实机「帝盒四商品块没出现」时，一行就能看出卡在哪一步
                 //（找不到类型 / Goods 字段 / Price 方法），不用再靠猜。
                 + " 市场=" + (_marketDiag.Length > 0 ? _marketDiag : "未探测");
        }
    }
}

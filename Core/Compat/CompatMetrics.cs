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
        private static string _lastOverride = "";   // 诊断：最后看到多少程序集/是否见到帝盒程序集
        private static MethodInfo _mCityTotal;      // GetTotal(City) → float
        private static MethodInfo _mControlGet;     // Get(City) → float
        private static MethodInfo _mTreasury;       // GetTreasuryBalance(Kingdom) → long
        private static MethodInfo _mReport;         // TreasurySystem.Report(Kingdom) → TreasuryReport
        private static MethodInfo _mCityTreasury;   // CityExtension.GetTreasuryBalance(City) → long
        private static MethodInfo _mGetEmpire;      // Kingdom.GetEmpire() → Empire（帝国榜用）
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

        private static void ResolveMarket()
        {
            if (_mPrice != null) return;
            try
            {
                Type ms = FindType(EcMarketType) ?? FindTypeBySimpleName("MarketSystem");
                if (ms == null) return;
                Type goodT = null;
                try
                {
                    var gf = ms.GetField("Goods", BindingFlags.Public | BindingFlags.Static);
                    if (gf != null)
                    {
                        var arr = gf.GetValue(null) as Array;
                        if (arr != null && arr.Length > 0)
                        {
                            goodT = arr.GetType().GetElementType();
                            _goodsEnum = new object[arr.Length];
                            for (int i = 0; i < arr.Length; i++) _goodsEnum[i] = arr.GetValue(i);
                        }
                    }
                }
                catch (Exception) { }
                if (goodT == null) return;
                try { _mStock = ms.GetMethod("Stock", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), goodT }, null); } catch (Exception) { }
                try { _mCap = ms.GetMethod("Capacity", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City) }, null); } catch (Exception) { }
                try { _mPrice = ms.GetMethod("Price", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), goodT }, null); } catch (Exception) { }
            }
            catch (Exception) { }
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
            Resolve();
            return (_diag.Length > 0 ? (_diag + "；") : "") + (_lastOverride.Length > 0 ? (_lastOverride + "；") : "") + "人口=" + (_mCityTotal != null ? "OK" : "缺")
                 + " 控制力=" + (_mControlGet != null ? "OK" : "缺")
                 + " 金库=" + (_mTreasury != null ? "OK" : "缺");
        }
    }
}

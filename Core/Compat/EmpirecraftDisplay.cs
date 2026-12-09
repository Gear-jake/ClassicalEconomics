using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-09 · 帝盒展示口径层】屏幕上能被看见的每个数，只允许有一个口径。
    ///
    /// 帝盒（EMPIRECRAFT）在场、且它那套口径真的成立时，UI 从这里取数；否则退回我们自己的算法。
    /// 所有帝盒访问一律**反射 + try/catch + 单点日志**，任何一步失败只打一行
    /// 「[帝盒] xxx 读取失败，回退自算：原因」并返回 false（UI 显示「—」或退回自算），绝不抛、绝不用 0 冒充。
    ///
    /// 为什么必须反射：帝盒是源码模组，编译进它自己的程序集，编译期拿不到类型；
    /// 它的 README 也明令禁止别的模组给它打补丁（我们只读，不 Harmony）。
    ///
    /// ## 三个谓词（文档 §4）各自真的挡什么
    /// 逐行核过帝盒源码后，它们并不是「任一为假就全空」，各挡一块；照字面一把全拦会把明明有效的数
    /// 打成「—」，那是另一种误导。所以按下表落地：
    ///   · <c>AbstractPopulationEnabled</c>（无小人模式 = empirecraft_law_no_commoners）
    ///     = 背景人口的总闸。为假时人口组只是实体镜像，市场整段不跑
    ///     （<c>CommodityMarketSystem.MarketOf</c> 取不到 ⇒ <c>PriceLevel</c> 恒 1.0）。
    ///     ⇒ 挡【12 阶层人口组】与【物价指数】。
    ///   · <c>occupied_mode</c>（empirecraft_law_switch_occupy_mode）= 军团系统总闸（<c>CorpsSystem.Enabled</c>）。
    ///     ⇒ 挡【军团数据】（本次不接军团展示，谓词仍在这里备好）。
    ///   · <c>PURE_MAP_MODE</c>（纯净地图）= 它强制打开上面两条，本身**不**让帝盒数据变空，
    ///     但会让**我们自己的实体扫描**（units）变空。⇒ 挡我们自己的实体口径（4 阶层扫单位，在 UI 侧判）。
    ///   · 财政账本与城级稳定另有一道帝盒自己的闸：<c>TreasurySystem.Enabled(kingdom)</c>
    ///     （<c>!IS_CLEAR &amp;&amp; 有世界 &amp;&amp; 未灭亡 &amp;&amp; 非荒原 &amp;&amp; 未被近代战争托管</c>）。
    ///     它才是 <c>Report</c> 返回全 0、<c>CityStabilitySystem.State</c> 返回 null 的真正原因。
    ///     ⇒ 账本 / 稳定判它。
    ///
    /// ## 文档点名但「不可读」因而跳过（不猜、不硬凑）
    ///   · 国级稳定度：帝盒只有城级 <c>Effective(City)</c>，<c>FrontCollapse.AverageStability</c> 是 private
    ///     ⇒ 本类按**城等权平均**自算（不加权：帝盒人口本身要谓词门控，拿它当权重等于再套一层口径）。
    ///   · 国级基尼 / 在途商队 / 法令效果数值：帝盒无对应，保持我方口径，不在本类范围。
    /// </summary>
    internal static class EmpirecraftDisplay
    {
        /// <summary>「读不到」的统一占位。**不要用 0 代替**：0 会读成「真的是零」。</summary>
        internal const string Dash = "—";

        // ── 帝盒类型全名（来自帝盒源码的 namespace；simple name 兜底它改命名空间的情况）──
        private const string TypeTreasury   = "EmpireCraft.Scripts.GeneralSystems.TreasurySystem";
        private const string TypeMarket     = "EmpireCraft.Scripts.GeneralSystems.CommodityMarketSystem";
        private const string TypeStability  = "EmpireCraft.Scripts.GeneralSystems.CityStabilitySystem";
        private const string TypePopulation = "EmpireCraft.Scripts.GeneralSystems.CityPopulationSystem";
        private const string TypeLawLibrary = "EmpireCraft.Scripts.GameLibrary.EmpireCraftWorldLawLibrary";
        private const string TypePureMap    = "EmpireCraft.Scripts.GeneralSystems.PureMapMode";
        private const string TypeCityExt    = "EmpireCraft.Scripts.GameClassExtensions.CityExtension";
        private const string TypeKingdomExt = "EmpireCraft.Scripts.GameClassExtensions.KingdomExtension";

        /// <summary>占领模式法则字段（EmpireCraftWorldLawLibrary.cs:22）。</summary>
        private const string LawOccupy = "empirecraft_law_switch_occupy_mode";

        /// <summary>帝盒 12 阶层个数（ClassSystem.cs:5-18，声明顺序即值、0 起）。</summary>
        internal const int ClassCount = 12;

        /// <summary>12 阶层的枚举名（认名字，不认下标：帝盒将来调整声明顺序也不会错档）。</summary>
        private static readonly string[] ClassNames =
        {
            "Labour", "Peasant", "Merchant", "Army", "Officer", "Noble",
            "Landlord", "Citizen", "Slave", "SlaveOwner", "Guoren", "Yeren",
        };

        /// <summary>12 阶层对应的本地化键（六语齐备；键集合与 Locales/*.json 一一对应）。</summary>
        private static readonly string[] ClassKeys =
        {
            "ec_class_labour", "ec_class_peasant", "ec_class_merchant", "ec_class_army", "ec_class_officer", "ec_class_noble",
            "ec_class_landlord", "ec_class_citizen", "ec_class_slave", "ec_class_slaveowner", "ec_class_guoren", "ec_class_yeren",
        };

        // ── 反射缓存 ─────────────────────────────────────────────────────────
        private static bool _resolved;
        private static int _nextResolveAt;
        private static MethodInfo _mReport;              // TreasurySystem.Report(Kingdom)
        private static MethodInfo _mTreasuryEnabled;     // TreasurySystem.Enabled(Kingdom)
        private static FieldInfo _fReportIncome;         // TreasuryReport.income
        private static FieldInfo _fReportExpense;        // TreasuryReport.expense
        private static MethodInfo _mPriceLevel;          // CommodityMarketSystem.PriceLevel(Kingdom)
        private static PropertyInfo _pMarketReady;       // CommodityMarketSystem.Ready
        private static MethodInfo _mEffective;           // CityStabilitySystem.Effective(City)
        private static PropertyInfo _pAbstractPop;       // CityPopulationSystem.AbstractPopulationEnabled
        private static PropertyInfo _pPureMap;           // PureMapMode.Enabled
        private static FieldInfo _fOccupyLaw;            // EmpireCraftWorldLawLibrary.empirecraft_law_switch_occupy_mode
        private static MethodInfo _mLawEnabled;          // WorldLawAsset.isEnabled()
        private static MethodInfo _mCityExtGet;          // CityExtension.GetOrCreate(City, bool)
        private static MethodInfo _mTaxRate;             // KingdomExtension.GetTaxRate(Kingdom)

        private static readonly Dictionary<string, string> _lastWhy = new Dictionary<string, string>();

        /// <summary>帝盒是否在场：沿用既有的逐模组谓词（口径只有一份，不另造探测）。</summary>
        internal static bool Present
        {
            get { try { return EmpirecraftAdapter.Present; } catch (Exception) { return false; } }
        }

        // ── 谓词（文档 §4）──────────────────────────────────────────────────

        /// <summary>无小人模式是否开着。为假 ⇒ 人口组只是实体镜像、市场整段不跑。</summary>
        internal static bool AbstractPopulationOn(out string pWhy)
        {
            pWhy = null;
            if (!Present) { pWhy = "帝盒不在场"; return false; }
            Ensure();
            if (_pAbstractPop == null) { pWhy = "CityPopulationSystem.AbstractPopulationEnabled 读不到"; return false; }
            try
            {
                object v = _pAbstractPop.GetValue(null, null);
                bool on = (v is bool) && (bool)v;
                if (!on) pWhy = "无小人模式（empirecraft_law_no_commoners）未启用，背景人口与市场为空";
                return on;
            }
            catch (Exception) { pWhy = "AbstractPopulationEnabled 调用失败"; return false; }
        }

        /// <summary>占领模式是否开着。为假 ⇒ 军团系统整段不跑（本次不接军团展示，谓词备好）。</summary>
        internal static bool OccupyModeOn(out string pWhy)
        {
            pWhy = null;
            if (!Present) { pWhy = "帝盒不在场"; return false; }
            Ensure();
            if (_fOccupyLaw == null) { pWhy = "EmpireCraftWorldLawLibrary 里没有 " + LawOccupy; return false; }
            try
            {
                object law = _fOccupyLaw.GetValue(null);
                if (law == null) { pWhy = "占领模式法则未注册（世界法则库还没建）"; return false; }
                if (_mLawEnabled == null)
                {
                    _mLawEnabled = law.GetType().GetMethod("isEnabled", BindingFlags.Public | BindingFlags.Instance);
                }
                if (_mLawEnabled == null) { pWhy = "WorldLawAsset.isEnabled 读不到"; return false; }
                object v = _mLawEnabled.Invoke(law, null);
                bool on = (v is bool) && (bool)v;
                if (!on) pWhy = "占领模式（empirecraft_law_switch_occupy_mode）未启用，军团数据为空";
                return on;
            }
            catch (Exception) { pWhy = "占领模式法则调用失败"; return false; }
        }

        /// <summary>纯净地图模式是否开着。为假/为真都不影响帝盒数据，它只让我们自己的实体扫描变空。</summary>
        internal static bool PureMapModeOn(out string pWhy)
        {
            pWhy = null;
            if (!Present) { pWhy = "帝盒不在场"; return false; }
            Ensure();
            if (_pPureMap == null) { pWhy = "PureMapMode.Enabled 读不到"; return false; }
            try
            {
                object v = _pPureMap.GetValue(null, null);
                bool on = (v is bool) && (bool)v;
                if (on) pWhy = "纯净地图模式：地图上没有实体小人，任何遍历 units 的统计都会是空";
                return on;
            }
            catch (Exception) { pWhy = "PureMapMode.Enabled 调用失败"; return false; }
        }

        // ── 账本（净收入 / 支出 / 支出占比）─────────────────────────────────

        /// <summary>
        /// 帝盒的王国账本（12 个月滚动窗口）：<c>TreasurySystem.Report(kingdom).income / .expense</c>。
        /// 内部划转单列 <c>transfer_in/out</c>，不进收入，所以净额就是 income - expense。
        /// 账本未启用（灭世/荒原/近代战争托管）时 <c>Report</c> 返回全 0——**0 不等于没钱**，故先判 Enabled。
        /// </summary>
        internal static bool TryTreasury(Kingdom pKingdom, out long pIncome, out long pExpense)
        {
            pIncome = 0L; pExpense = 0L;
            if (!Present) return false;
            if (pKingdom == null) return false;
            Ensure();
            if (_mReport == null || _fReportIncome == null || _fReportExpense == null)
            {
                Note("净收入", "TreasurySystem.Report / TreasuryReport.income 读不到");
                return false;
            }
            try
            {
                if (_mTreasuryEnabled != null)
                {
                    object en = _mTreasuryEnabled.Invoke(null, new object[] { pKingdom });
                    if (!(en is bool) || !(bool)en)
                    {
                        Note("净收入", "帝盒财政账本未启用（灭世/荒原/近代战争托管），本账为空");
                        return false;
                    }
                }
                object rep = _mReport.Invoke(null, new object[] { pKingdom });
                if (rep == null) { Note("净收入", "TreasurySystem.Report 返回空"); return false; }
                pIncome = Convert.ToInt64(_fReportIncome.GetValue(rep));
                pExpense = Convert.ToInt64(_fReportExpense.GetValue(rep));
                return true;
            }
            catch (Exception)
            {
                Note("净收入", "TreasurySystem.Report 调用失败");
                return false;
            }
        }

        // ── 物价 ────────────────────────────────────────────────────────────

        /// <summary>
        /// 帝盒物价水平：<c>CommodityMarketSystem.PriceLevel(kingdom)</c>，1.0 = 照底价（四类商品按需求额加权）。
        /// 市场没跑起来时它恒返回 1.0（假值），所以先判无小人模式与 <c>Ready</c>。
        /// </summary>
        internal static bool TryPriceLevel(Kingdom pKingdom, out float pLevel)
        {
            pLevel = 1f;
            if (!Present) return false;
            if (pKingdom == null) return false;
            string why;
            if (!AbstractPopulationOn(out why)) { Note("物价指数", why); return false; }
            Ensure();
            if (_mPriceLevel == null) { Note("物价指数", "CommodityMarketSystem.PriceLevel 读不到"); return false; }
            try
            {
                if (_pMarketReady != null)
                {
                    object r = _pMarketReady.GetValue(null, null);
                    if (!(r is bool) || !(bool)r) { Note("物价指数", "商品市场尚未就绪，PriceLevel 恒为 1.0"); return false; }
                }
                object v = _mPriceLevel.Invoke(null, new object[] { pKingdom });
                if (v == null) { Note("物价指数", "PriceLevel 返回空"); return false; }
                float lv = Convert.ToSingle(v);
                if (lv <= 0f) { Note("物价指数", "PriceLevel 返回非正数"); return false; }
                pLevel = lv;
                return true;
            }
            catch (Exception)
            {
                Note("物价指数", "CommodityMarketSystem.PriceLevel 调用失败");
                return false;
            }
        }

        // ── 稳定 ────────────────────────────────────────────────────────────

        /// <summary>
        /// 国级稳定：帝盒没有国级聚合（<c>FrontCollapse.AverageStability</c> 是 private），
        /// 这里取认领国所有**存活城**的 <c>CityStabilitySystem.Effective</c> 做**等权平均**。
        /// 城级 0 是帝盒「这条没建账」的返回（State 为空即 0），所以全为 0 时按「读不到」处理。
        /// </summary>
        internal static bool TryNationalStability(Kingdom pKingdom, out float pValue)
        {
            pValue = 0f;
            if (!Present) return false;
            if (pKingdom == null) return false;
            Ensure();
            if (_mEffective == null) { Note("稳定", "CityStabilitySystem.Effective 读不到"); return false; }
            try
            {
                if (_mTreasuryEnabled != null)
                {
                    object en = _mTreasuryEnabled.Invoke(null, new object[] { pKingdom });
                    if (!(en is bool) || !(bool)en)
                    {
                        Note("稳定", "帝盒城稳定未建账（财政账本未启用），城级 Effective 恒为 0");
                        return false;
                    }
                }
                int n = 0;
                float sum = 0f;
                if (pKingdom.cities != null)
                    for (int i = 0; i < pKingdom.cities.Count; i++)
                    {
                        City c = pKingdom.cities[i];
                        if (c == null || c.isRekt()) continue;
                        object v = _mEffective.Invoke(null, new object[] { c });
                        if (v == null) continue;
                        sum += Convert.ToSingle(v);
                        n++;
                    }
                if (n == 0) { Note("稳定", "认领国没有可读的城市"); return false; }
                if (sum <= 0f) { Note("稳定", "城级稳定度全为 0（城稳定未建账）"); return false; }
                pValue = sum / n;
                return true;
            }
            catch (Exception)
            {
                Note("稳定", "CityStabilitySystem.Effective 调用失败");
                return false;
            }
        }

        /// <summary>单城稳定（逐城列表用）。0 = 帝盒「未建账」，按读不到处理。</summary>
        internal static bool TryCityStability(City pCity, out float pValue)
        {
            pValue = 0f;
            if (!Present) return false;
            if (pCity == null) return false;
            Ensure();
            if (_mEffective == null) return false;
            try
            {
                object v = _mEffective.Invoke(null, new object[] { pCity });
                if (v == null) return false;
                float f = Convert.ToSingle(v);
                if (f <= 0f) return false;
                pValue = f;
                return true;
            }
            catch (Exception)
            {
                Note("城稳定度", "CityStabilitySystem.Effective 调用失败");
                return false;
            }
        }

        // ── 12 阶层人口 ─────────────────────────────────────────────────────

        /// <summary>12 阶层里第 i 档的本地化键（i 越界返回 null）。</summary>
        internal static string ClassKey(int pIndex)
        {
            if (pIndex < 0 || pIndex >= ClassKeys.Length) return null;
            return ClassKeys[pIndex];
        }

        /// <summary>
        /// 认领国 12 阶层人口（**含背景人口**）：逐城读 <c>CityExtension.GetOrCreate(city, true)</c>
        /// （第二个参数固定 true = 只查不建，面板只读，绝不因打开面板就在帝盒那边建账）
        /// → 字段 <c>population</c> → <c>groups</c> → 每组 <c>social_class</c> / <c>size</c>。
        /// 无小人模式为假时人口组只是实体镜像，按 P3 纪律返回 false（UI 显示「—」）。
        /// </summary>
        internal static bool TryClassPopulation(Kingdom pKingdom, out float[] pSizes, out float pTotal)
        {
            pSizes = null; pTotal = 0f;
            if (!Present) return false;
            if (pKingdom == null) return false;
            string why;
            if (!AbstractPopulationOn(out why)) { Note("12 阶层", why); return false; }
            Ensure();
            if (_mCityExtGet == null) { Note("12 阶层", "CityExtension.GetOrCreate 读不到"); return false; }
            try
            {
                float[] sizes = new float[ClassCount];
                float total = 0f;
                if (pKingdom.cities != null)
                    for (int i = 0; i < pKingdom.cities.Count; i++)
                    {
                        City c = pKingdom.cities[i];
                        if (c == null || c.isRekt()) continue;
                        object ext = null;
                        try { ext = _mCityExtGet.Invoke(null, new object[] { c, true }); } catch (Exception) { }
                        if (ext == null) continue;
                        object popData = ReadObj(ext, "population");
                        if (popData == null) continue;
                        IList groups = ReadObj(popData, "groups") as IList;
                        if (groups == null || groups.Count == 0) continue;
                        for (int g = 0; g < groups.Count; g++)
                        {
                            // 逐项 fail-soft：这一组读不动就跳过这一组，不让一组坏数据毁掉整块
                            try
                            {
                                object grp = groups[g];
                                if (grp == null) continue;
                                object clsV = ReadObj(grp, "social_class");
                                object sizeV = ReadObj(grp, "size");
                                if (clsV == null || sizeV == null) continue;
                                float size = Convert.ToSingle(sizeV);
                                if (size <= 0f) continue;
                                string name = null;
                                int raw = -1;
                                try { name = clsV.ToString(); } catch (Exception) { }
                                try { raw = Convert.ToInt32(clsV); } catch (Exception) { raw = -1; }
                                int idx = ClassIndexOf(name, raw);
                                if (idx < 0) continue;
                                sizes[idx] += size;
                                total += size;
                            }
                            catch (Exception) { }
                        }
                    }
                if (total <= 0f) { Note("12 阶层", "帝盒人口组为空（人口库未建账）"); return false; }
                pSizes = sizes;
                pTotal = total;
                return true;
            }
            catch (Exception)
            {
                Note("12 阶层", "帝盒人口组读取失败");
                return false;
            }
        }

        /// <summary>帝盒国级税率（0~1，一国一档：帝国基准 + 政体档位，游牧再乘系数）。</summary>
        internal static bool TryTaxRate(Kingdom pKingdom, out double pRate)
        {
            pRate = 0d;
            if (!Present || pKingdom == null) return false;
            Ensure();
            if (_mTaxRate == null) return false;
            try
            {
                object v = _mTaxRate.Invoke(null, new object[] { pKingdom });
                if (v == null) return false;
                pRate = Convert.ToDouble(v);
                return true;
            }
            catch (Exception)
            {
                Note("税率", "KingdomExtension.GetTaxRate 调用失败");
                return false;
            }
        }

        // ── 我方真实口径（不是帝盒，但同为「同名两套数」的统一入口）──────────

        /// <summary>
        /// 真实人口：Σ <c>city.getPopulationPeople()</c>（原版方法已被帝盒 Prefix 改写为「实体 + 背景人数」）。
        /// <c>kingdom.units.Count</c> 是**纯实体**，只给「军队/在场单位」格用，不当人口。
        /// </summary>
        internal static int RealPopulation(Kingdom pKingdom)
        {
            if (pKingdom == null) return 0;
            int n = 0;
            try
            {
                if (pKingdom.cities != null)
                    for (int i = 0; i < pKingdom.cities.Count; i++)
                    {
                        City c = pKingdom.cities[i];
                        if (c == null) continue;
                        try { n += c.getPopulationPeople(); } catch (Exception) { }
                    }
            }
            catch (Exception) { }
            return n;
        }

        /// <summary>
        /// 真实领土：Σ <c>city.zones.Count</c>（真实地块数）。
        /// 旧口径 <c>城市数 × 8</c> 是估算，已删——它是「同名两套数」的源头之一。
        /// </summary>
        internal static int TileCount(Kingdom pKingdom)
        {
            if (pKingdom == null) return 0;
            int n = 0;
            try
            {
                if (pKingdom.cities != null)
                    for (int i = 0; i < pKingdom.cities.Count; i++)
                    {
                        City c = pKingdom.cities[i];
                        if (c == null || c.zones == null) continue;
                        try { n += c.zones.Count; } catch (Exception) { }
                    }
            }
            catch (Exception) { }
            return n;
        }

        // ── 内部 ────────────────────────────────────────────────────────────

        /// <summary>日志：同一原因只打一次（换因才再打），避免每帧刷屏。</summary>
        private static void Note(string pWhat, string pWhy)
        {
            try
            {
                if (string.IsNullOrEmpty(pWhy)) return;
                if (pWhy == "帝盒不在场") return;
                string prev;
                if (_lastWhy.TryGetValue(pWhat, out prev) && prev == pWhy) return;
                _lastWhy[pWhat] = pWhy;
                RuntimeLog.Log("[帝盒] " + pWhat + " 读取失败，回退自算：" + pWhy);
            }
            catch (Exception) { }
        }

        private static void Ensure()
        {
            if (_resolved) return;
            int now = Environment.TickCount;
            if (_nextResolveAt != 0 && now - _nextResolveAt < 0) return;
            _nextResolveAt = now + 3000;
            try
            {
                Type t = FindType(TypeTreasury, "TreasurySystem");
                if (t != null)
                {
                    if (_mReport == null)
                        _mReport = t.GetMethod("Report", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                    if (_mTreasuryEnabled == null)
                        _mTreasuryEnabled = t.GetMethod("Enabled", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                    if (_mReport != null && _fReportIncome == null)
                    {
                        Type rt = _mReport.ReturnType;
                        if (rt != null)
                        {
                            _fReportIncome = rt.GetField("income", BindingFlags.Public | BindingFlags.Instance);
                            _fReportExpense = rt.GetField("expense", BindingFlags.Public | BindingFlags.Instance);
                        }
                    }
                }

                t = FindType(TypeMarket, "CommodityMarketSystem");
                if (t != null)
                {
                    if (_mPriceLevel == null)
                        _mPriceLevel = t.GetMethod("PriceLevel", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                    if (_pMarketReady == null)
                        _pMarketReady = t.GetProperty("Ready", BindingFlags.Public | BindingFlags.Static);
                }

                t = FindType(TypeStability, "CityStabilitySystem");
                if (t != null && _mEffective == null)
                    _mEffective = t.GetMethod("Effective", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City) }, null);

                t = FindType(TypePopulation, "CityPopulationSystem");
                if (t != null && _pAbstractPop == null)
                    _pAbstractPop = t.GetProperty("AbstractPopulationEnabled", BindingFlags.Public | BindingFlags.Static);

                t = FindType(TypeLawLibrary, "EmpireCraftWorldLawLibrary");
                if (t != null && _fOccupyLaw == null)
                    _fOccupyLaw = t.GetField(LawOccupy, BindingFlags.Public | BindingFlags.Static);

                t = FindType(TypePureMap, "PureMapMode");
                if (t != null && _pPureMap == null)
                    _pPureMap = t.GetProperty("Enabled", BindingFlags.Public | BindingFlags.Static);

                t = FindType(TypeCityExt, "CityExtension");
                if (t != null && _mCityExtGet == null)
                    _mCityExtGet = t.GetMethod("GetOrCreate", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(City), typeof(bool) }, null);

                t = FindType(TypeKingdomExt, "KingdomExtension");
                if (t != null && _mTaxRate == null)
                    _mTaxRate = t.GetMethod("GetTaxRate", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);

                _resolved = _mReport != null || _mPriceLevel != null || _mEffective != null;
            }
            catch (Exception) { }
        }

        private static Type FindType(string pFullName, string pSimpleName)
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
                if (string.IsNullOrEmpty(pSimpleName)) return null;
                for (int i = 0; i < asms.Length; i++)
                {
                    try
                    {
                        Type[] ts = asms[i].GetTypes();
                        if (ts == null) continue;
                        for (int j = 0; j < ts.Length; j++)
                            if (ts[j] != null && ts[j].Name == pSimpleName) return ts[j];
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>按名字认 12 阶层（名字认不出再按 0 起下标兜底）；都不认得返回 -1（该组跳过，不硬塞）。</summary>
        private static int ClassIndexOf(string pName, int pRaw)
        {
            if (!string.IsNullOrEmpty(pName))
            {
                for (int i = 0; i < ClassNames.Length; i++)
                    if (string.Equals(ClassNames[i], pName, StringComparison.Ordinal)) return i;
            }
            return (pRaw >= 0 && pRaw < ClassCount) ? pRaw : -1;
        }

        /// <summary>读字段（先 public，再非 public），读不到再读同名属性；都没有返回 null。</summary>
        private static object ReadObj(object pObj, string pName)
        {
            if (pObj == null || string.IsNullOrEmpty(pName)) return null;
            try
            {
                Type t = pObj.GetType();
                FieldInfo f = t.GetField(pName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(pObj);
                PropertyInfo p = t.GetProperty(pName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (p != null) return p.GetValue(pObj, null);
            }
            catch (Exception) { }
            return null;
        }
    }
}

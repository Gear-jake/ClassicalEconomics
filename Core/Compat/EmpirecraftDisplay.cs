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
        /// <summary>帝盒军团系统（「军」= 兵力数字，不进原版 world.armies）。</summary>
        private const string TypeCorps      = "EmpireCraft.Scripts.GeneralSystems.CorpsSystem";
        /// <summary>帝盒的商品名本地化入口（GoodName → LM "commodity_&lt;id&gt;"，不算自造翻译）。</summary>
        private const string TypeLedger     = "EmpireCraft.Scripts.GeneralSystems.DiplomacyLedger";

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
        // ── 2026-12-10 新增：军团 / 账本明细 / 商品 / 建筑 ──
        private static PropertyInfo _pCorpsEnabled;      // CorpsSystem.Enabled
        private static MethodInfo _mCorpsOf;             // CorpsSystem.Of(Kingdom) → List<CorpsData>
        private static MethodInfo _mCorpsName;           // CorpsSystem.Name(CorpsData)
        private static MethodInfo _mShortStrength;       // CorpsSystem.ShortStrength(float)
        private static FieldInfo _fCorpsStrength;        // CorpsData.strength
        private static FieldInfo _fCorpsFull;            // CorpsData.full
        private static FieldInfo _fCorpsTask;            // CorpsData.task
        private static FieldInfo _fCorpsLegions;         // CorpsData.legions
        private static MethodInfo _mGetEmpire;           // KingdomExtension.GetEmpire(Kingdom)
        private static MethodInfo _mMonthlyFlows;        // TreasurySystem.MonthlyFlows(Kingdom)
        private static FieldInfo _fReportMonths;         // TreasuryReport.months
        private static PropertyInfo _pAllGoods;          // CommodityMarketSystem.AllGoods
        private static MethodInfo _mMarketOf;            // CommodityMarketSystem.MarketOf(Kingdom)
        private static MethodInfo _mBasePrice;           // CommodityMarketSystem.BasePrice(string)
        private static MethodInfo _mGoodName;            // DiplomacyLedger.GoodName(CommodityConfig)
        private static bool _extraResolved;
        private static readonly Dictionary<long, string> _treasurySig = new Dictionary<long, string>(8);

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
            int months;
            return TryTreasuryReport(pKingdom, out pIncome, out pExpense, out months, null, null);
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

        // ── 账本（明细 / 逐月流水 / 国库本金）──────────────────────────────

        /// <summary>帝盒账本里的一条「科目 + 金额」（科目名 = 帝盒 TreasuryCategory 名）。</summary>
        internal struct EcMoney
        {
            internal string Key;
            internal long Amount;
        }

        /// <summary>帝盒账本的一个月度桶（近 12 个月，months_ago = 0 是本月）。</summary>
        internal sealed class EcFlow
        {
            internal int MonthsAgo;
            internal int Month;
            internal bool HasData;
            internal long In;
            internal long Out;
        }

        /// <summary>
        /// 帝盒的王国账本全量：TreasurySystem.Report(kingdom) 的 income / expense / months，
        /// 外加按科目拆开的 sources（ResidentTax / LandTax / Military / Administration …，已按金额降序）。
        /// 内部划转单列（InternalTransfer）不进 income，所以净额就是 income - expense。
        /// 账本未启用（灭世/荒原/近代战争托管）时 Report 返回全 0 —— 0 不等于没钱，故先判 Enabled。
        /// 每次读到都会打一行原始值（见 LogTreasuryRaw），实机核对只靠它。
        /// </summary>
        internal static bool TryTreasuryReport(Kingdom pKingdom, out long pIncome, out long pExpense, out int pMonths,
            List<EcMoney> pIncomeSources, List<EcMoney> pExpenseSources)
        {
            pIncome = 0L; pExpense = 0L; pMonths = 0;
            if (pIncomeSources != null) pIncomeSources.Clear();
            if (pExpenseSources != null) pExpenseSources.Clear();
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
                if (_fReportMonths != null)
                {
                    object mv = _fReportMonths.GetValue(rep);
                    if (mv != null) pMonths = Convert.ToInt32(mv);
                }
                FillSources(ReadObj(rep, "income_sources") as IDictionary, pIncomeSources);
                FillSources(ReadObj(rep, "expense_sources") as IDictionary, pExpenseSources);
                LogTreasuryRaw(pKingdom, pIncome, pExpense, pMonths);
                return true;
            }
            catch (Exception)
            {
                Note("净收入", "TreasurySystem.Report 调用失败");
                return false;
            }
        }

        /// <summary>
        /// 帝盒国库本金（它自己面板上那个数）：KingdomExtension.Money。
        /// 走 EmpirecraftAdapter.TreasuryOf 的只读分支（isSave:true）——帝盒的 GetTreasuryBalance
        /// 会「取不到就新建」，那是写，这里不碰。
        /// </summary>
        internal static bool TryTreasuryBalance(Kingdom pKingdom, out long pBalance)
        {
            pBalance = 0L;
            if (!Present || pKingdom == null) return false;
            try
            {
                long v = EmpirecraftAdapter.TreasuryOf(pKingdom);
                if (v == EmpirecraftAdapter.Unknown) return false;
                pBalance = v;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 帝盒的逐月流水（近 12 个月，从 11 个月前排到本月）：TreasurySystem.MonthlyFlows(kingdom)。
        /// 这是帝盒自己的历史序列，不用我们采样 —— 财政折线直接画它，X 轴标「帝盒口径」。
        /// </summary>
        internal static bool TryMonthlyFlows(Kingdom pKingdom, List<EcFlow> pFlows)
        {
            if (pFlows != null) pFlows.Clear();
            if (!Present || pKingdom == null) return false;
            Ensure();
            if (_mMonthlyFlows == null) { Note("财政折线", "TreasurySystem.MonthlyFlows 读不到"); return false; }
            try
            {
                object raw = _mMonthlyFlows.Invoke(null, new object[] { pKingdom });
                IList list = raw as IList;
                if (list == null) { Note("财政折线", "MonthlyFlows 返回空"); return false; }
                for (int i = 0; i < list.Count; i++)
                {
                    object m = list[i];
                    if (m == null || pFlows == null) continue;
                    var item = new EcFlow();
                    object ago = ReadObj(m, "months_ago");
                    if (ago != null) item.MonthsAgo = Convert.ToInt32(ago);
                    object month = ReadObj(m, "month");
                    if (month != null) item.Month = Convert.ToInt32(month);
                    object has = ReadObj(m, "has_data");
                    item.HasData = has is bool && (bool)has;
                    object inV = ReadObj(m, "In");
                    if (inV != null) item.In = Convert.ToInt64(inV);
                    object outV = ReadObj(m, "Out");
                    if (outV != null) item.Out = Convert.ToInt64(outV);
                    pFlows.Add(item);
                }
                return true;
            }
            catch (Exception)
            {
                Note("财政折线", "MonthlyFlows 调用失败");
                return false;
            }
        }

        // ── 军团 ────────────────────────────────────────────────────────────
        // 帝盒在「无小人 + 占领」模式下把征召兵合编成「军」：兵力只是数字，地图上最多一名统领实体，
        // 完全不进 World.world.armies。所以读 kingdom.armies.Count 只会看到原版残留的那一两支
        //（实机「军队 1」就是从这里来的）。权威来源是 CorpsSystem.Of(kingdom) → KingdomExtraData.corps。
        // 帝国口径与帝盒自己的军事页同源：EmpireWindow.Military.cs:57-93 = realms.SelectMany(CorpsSystem.Of)。

        /// <summary>一支帝盒「军」的只读快照（值全部来自帝盒自己的字段与格式化函数）。</summary>
        internal sealed class EcCorps
        {
            internal string Owner;        // 帝国合计时标明属于哪一国；单国口径为空
            internal string Name;         // CorpsSystem.Name：帝盒自己的番号文案
            internal string Strength;     // 「现有/满编」，用 CorpsSystem.ShortStrength
            internal string Task;         // reserve / march / attack / defend / retreat
            internal float StrengthRaw;
            internal float FullRaw;
            internal int Legions;
        }

        /// <summary>
        /// 帝盒军团（帝国口径）：pCount = 军团数，pStrength / pFull = 兵力合计 / 满编合计。
        ///
        /// 返回 true 表示「帝盒军团系统正在接管军务」—— 此时原版 armies 的数一律不可信，
        /// 即使军团为 0 也要按 0 显示（不要退回 kingdom.armies.Count，那正是「显示 1」的老毛病）；
        /// 返回 false 才轮到调用方回退我们的老口径。
        /// </summary>
        internal static bool TryCorps(Kingdom pKingdom, List<EcCorps> pList, out int pCount, out float pStrength, out float pFull)
        {
            pCount = 0; pStrength = 0f; pFull = 0f;
            if (pList != null) pList.Clear();
            if (!Present || pKingdom == null) return false;
            Ensure();
            if (_pCorpsEnabled == null || _mCorpsOf == null)
            {
                Note("军团", "CorpsSystem.Enabled / Of 读不到");
                return false;
            }
            try
            {
                object en = _pCorpsEnabled.GetValue(null, null);
                if (!(en is bool) || !(bool)en)
                {
                    Note("军团", "帝盒军团系统未启用（无小人模式或占领模式未开），军务仍走原版");
                    return false;
                }
            }
            catch (Exception)
            {
                Note("军团", "CorpsSystem.Enabled 调用失败");
                return false;
            }
            try
            {
                List<Kingdom> realms = EmpireRealms(pKingdom);
                bool multi = realms.Count > 1;
                for (int r = 0; r < realms.Count; r++)
                {
                    Kingdom realm = realms[r];
                    if (realm == null) continue;
                    IList list = null;
                    try { list = _mCorpsOf.Invoke(null, new object[] { realm }) as IList; } catch (Exception) { }
                    if (list == null) continue;
                    string owner = null;
                    if (multi) { try { owner = realm.name; } catch (Exception) { } }
                    for (int i = 0; i < list.Count; i++)
                    {
                        object corps = list[i];
                        if (corps == null) continue;
                        float st = ReadFloat(corps, _fCorpsStrength);
                        float fu = ReadFloat(corps, _fCorpsFull);
                        pCount++;
                        pStrength += st;
                        pFull += fu;
                        if (pList != null && pList.Count < 64)
                        {
                            var item = new EcCorps();
                            item.Owner = owner;
                            item.Name = CallStr(_mCorpsName, corps);
                            item.Strength = ShortPair(st, fu);
                            item.Task = ReadStr(corps, _fCorpsTask);
                            item.StrengthRaw = st;
                            item.FullRaw = fu;
                            item.Legions = (int)ReadFloat(corps, _fCorpsLegions);
                            pList.Add(item);
                        }
                    }
                }
                if (pCount == 0) Note("军团", "帝盒军团列表为空（兵额还没折算成军），按 0 显示而不是退回原版 armies");
                return true;
            }
            catch (Exception)
            {
                Note("军团", "帝盒军团列表读取失败");
                return false;
            }
        }

        /// <summary>
        /// 本次口径覆盖哪些王国：本国是帝国核心时按帝盒军事页的规矩合计整个帝国的成员
        ///（EmpireWindow.Military.cs:57 realms = _empire.kingdoms_list），否则只算本国。
        /// </summary>
        private static List<Kingdom> EmpireRealms(Kingdom pKingdom)
        {
            var realms = new List<Kingdom>(8);
            if (pKingdom == null) return realms;
            realms.Add(pKingdom);
            try
            {
                object empire = null;
                if (_mGetEmpire != null) empire = _mGetEmpire.Invoke(null, new object[] { pKingdom });
                if (empire == null) return realms;
                object core = ReadObj(empire, "CoreKingdom");
                if (!ReferenceEquals(core, pKingdom)) return realms;   // 不是帝国核心：只算本国
                IList list = ReadObj(empire, "kingdoms_list") as IList;
                if (list == null) return realms;
                for (int i = 0; i < list.Count; i++)
                {
                    Kingdom kk = list[i] as Kingdom;
                    if (kk == null || ReferenceEquals(kk, pKingdom)) continue;
                    try { if (kk.isRekt()) continue; } catch (Exception) { }
                    if (!realms.Contains(kk)) realms.Add(kk);
                }
            }
            catch (Exception) { }
            return realms;
        }

        // ── 商品（帝盒的商品市场）──────────────────────────────────────────

        /// <summary>帝盒的一种商品（名称走帝盒自己的本地化，不自造翻译）。</summary>
        internal sealed class EcGood
        {
            internal string Id;
            internal string Tier;
            internal string Name;
            internal float Price;        // 本地市场现价；市场还没跑起来时 = 底价
            internal float BasePrice;
            internal bool Live;          // true = 市场现价，false = 照底价
        }

        /// <summary>
        /// 帝盒的商品清单：CommodityMarketSystem.AllGoods（Commodities.json 的表），
        /// 名称 DiplomacyLedger.GoodName(good) → LM.Get("commodity_&lt;id&gt;")，
        /// 价格优先取本国市场的现价（MarketOf(kingdom).price[id]），取不到用表里的底价。
        /// 返回 true = 商品表可读（即使为空）：此时我们的 8 种特产一律不显示，避免又出现两套商品。
        /// </summary>
        internal static bool TryGoods(Kingdom pKingdom, List<EcGood> pOut)
        {
            if (pOut != null) pOut.Clear();
            if (!Present || pKingdom == null) return false;
            Ensure();
            if (_pAllGoods == null) { Note("商品", "CommodityMarketSystem.AllGoods 读不到"); return false; }
            IDictionary live = null;
            try
            {
                if (_mMarketOf != null)
                {
                    object market = _mMarketOf.Invoke(null, new object[] { pKingdom });
                    if (market != null) live = ReadObj(market, "price") as IDictionary;
                }
            }
            catch (Exception) { }
            try
            {
                object goods = _pAllGoods.GetValue(null, null);
                IEnumerable seq = goods as IEnumerable;
                if (seq == null) { Note("商品", "AllGoods 返回空（商品表未加载）"); return false; }
                Type goodType = null;
                foreach (object good in seq)
                {
                    if (good == null || pOut == null) break;
                    if (pOut.Count >= 48) break;
                    if (goodType == null) goodType = good.GetType();
                    var item = new EcGood();
                    item.Id = ReadStr(good, FieldOf(goodType, "id"));
                    if (string.IsNullOrEmpty(item.Id)) continue;
                    item.Tier = ReadStr(good, FieldOf(goodType, "tier"));
                    item.BasePrice = ReadFloat(good, FieldOf(goodType, "price"));
                    if (item.BasePrice <= 0f && _mBasePrice != null)
                    {
                        // 表里的 price 读不到时退回帝盒自己的 BasePrice(good)（同一个数，另一条读法）
                        try
                        {
                            object bp = _mBasePrice.Invoke(null, new object[] { item.Id });
                            if (bp != null) item.BasePrice = Convert.ToSingle(bp);
                        }
                        catch (Exception) { }
                    }
                    item.Name = CallStr(_mGoodName, good);
                    if (string.IsNullOrEmpty(item.Name)) item.Name = item.Id;
                    item.Price = item.BasePrice;
                    if (live != null && live.Contains(item.Id))
                    {
                        object v = live[item.Id];
                        if (v != null)
                        {
                            float f = Convert.ToSingle(v);
                            if (f > 0f) { item.Price = f; item.Live = true; }
                        }
                    }
                    pOut.Add(item);
                }
                return true;
            }
            catch (Exception)
            {
                Note("商品", "帝盒商品表读取失败");
                return false;
            }
        }

        // ── 建筑 ────────────────────────────────────────────────────────────

        /// <summary>
        /// 建筑是不是已经交给帝盒包办：无小人模式下帝盒按月自动施工
        ///（CityConstructionSystem.Settle → Advance / StartNext 自己挑地皮、盖房、拆荒屋、修路），
        /// 玩家再点原版建筑等于在它背后插队，两边都会乱。
        /// </summary>
        internal static bool BuildingsManagedByEmpire(out string pWhy)
        {
            pWhy = null;
            if (!Present) return false;
            return AbstractPopulationOn(out pWhy);
        }

        /// <summary>
        /// 城里的原版建筑存量。帝盒没有公开的「该城已有建筑」列表（CityConstructionSystem 全篇都是
        /// 直接遍历原版 city.buildings），所以这里读同一个字段：口径与帝盒一致，也不额外反射。
        /// </summary>
        internal static bool TryCityBuildings(City pCity, out int pTotal)
        {
            pTotal = 0;
            if (pCity == null) return false;
            try
            {
                var list = pCity.buildings;
                if (list == null) return true;
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null) pTotal++;
                return true;
            }
            catch (Exception)
            {
                Note("建筑", "city.buildings 读取失败");
                return false;
            }
        }

        // ── 新成员的定位（与 Ensure 同一节流；帝盒类型全部在同一个程序集里，一次通吃）──

        private static void EnsureExtra()
        {
            if (_extraResolved) return;
            try
            {
                Type t = FindType(TypeCorps, "CorpsSystem");
                if (t != null)
                {
                    if (_pCorpsEnabled == null) _pCorpsEnabled = t.GetProperty("Enabled", BindingFlags.Public | BindingFlags.Static);
                    if (_mCorpsOf == null) _mCorpsOf = t.GetMethod("Of", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                    if (_mShortStrength == null) _mShortStrength = t.GetMethod("ShortStrength", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(float) }, null);
                    Type cd = _mCorpsOf != null ? ElementTypeOf(_mCorpsOf.ReturnType) : null;
                    if (cd != null)
                    {
                        // 按参数类型精确取 Name(CorpsData)：只写名字的 GetMethod 在有重载时会抛 AmbiguousMatch
                        if (_mCorpsName == null) _mCorpsName = t.GetMethod("Name", BindingFlags.Public | BindingFlags.Static, null, new[] { cd }, null);
                        if (_fCorpsStrength == null) _fCorpsStrength = FieldOf(cd, "strength");
                        if (_fCorpsFull == null) _fCorpsFull = FieldOf(cd, "full");
                        if (_fCorpsTask == null) _fCorpsTask = FieldOf(cd, "task");
                        if (_fCorpsLegions == null) _fCorpsLegions = FieldOf(cd, "legions");
                    }
                }
                t = FindType(TypeMarket, "CommodityMarketSystem");
                if (t != null)
                {
                    if (_pAllGoods == null) _pAllGoods = t.GetProperty("AllGoods", BindingFlags.Public | BindingFlags.Static);
                    if (_mMarketOf == null) _mMarketOf = t.GetMethod("MarketOf", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                    if (_mBasePrice == null) _mBasePrice = t.GetMethod("BasePrice", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                }
                t = FindType(TypeTreasury, "TreasurySystem");
                if (t != null)
                {
                    if (_mMonthlyFlows == null) _mMonthlyFlows = t.GetMethod("MonthlyFlows", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                    if (_fReportMonths == null && _mReport != null) _fReportMonths = FieldOf(_mReport.ReturnType, "months");
                }
                t = FindType(TypeLedger, "DiplomacyLedger");
                if (t != null && _mGoodName == null) _mGoodName = t.GetMethod("GoodName", BindingFlags.Public | BindingFlags.Static);
                t = FindType(TypeKingdomExt, "KingdomExtension");
                if (t != null && _mGetEmpire == null) _mGetEmpire = t.GetMethod("GetEmpire", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                _extraResolved = _pCorpsEnabled != null && _pAllGoods != null && _mMonthlyFlows != null;
            }
            catch (Exception) { }
        }

        /// <summary>实机核对专用：把帝盒 Report 的原始值写进 runtime.log（同一国家的同一组值只打一次）。</summary>
        private static void LogTreasuryRaw(Kingdom pKingdom, long pIncome, long pExpense, int pMonths)
        {
            try
            {
                long id = 0L;
                try { id = pKingdom.id; } catch (Exception) { }
                long bal;
                bool hasBal = TryTreasuryBalance(pKingdom, out bal);
                string sig = pIncome + "|" + pExpense + "|" + pMonths + "|" + (hasBal ? bal : long.MinValue);
                string prev;
                if (_treasurySig.TryGetValue(id, out prev) && prev == sig) return;
                _treasurySig[id] = sig;
                RuntimeLog.Log("[帝盒] 账本原始值 income=" + pIncome + " expense=" + pExpense
                    + " balance=" + (hasBal ? bal.ToString() : "读不到")
                    + " months=" + pMonths
                    + (pMonths == 0 ? "（账本还没开张：TreasuryData.started<0，Report 恒空）" : ""));
            }
            catch (Exception) { }
        }

        private static void FillSources(IDictionary pSrc, List<EcMoney> pOut)
        {
            if (pSrc == null || pOut == null) return;
            try
            {
                foreach (DictionaryEntry e in pSrc)
                {
                    string key = e.Key as string;
                    if (string.IsNullOrEmpty(key) || e.Value == null) continue;
                    long amount;
                    try { amount = Convert.ToInt64(e.Value); } catch (Exception) { continue; }
                    if (amount <= 0) continue;
                    var item = new EcMoney();
                    item.Key = key;
                    item.Amount = amount;
                    pOut.Add(item);
                }
                pOut.Sort(CompareMoney);
            }
            catch (Exception) { }
        }

        private static int CompareMoney(EcMoney a, EcMoney b) { return b.Amount.CompareTo(a.Amount); }

        private static Type ElementTypeOf(Type pType)
        {
            if (pType == null) return null;
            try
            {
                if (!pType.IsGenericType) return null;
                Type[] args = pType.GetGenericArguments();
                return args != null && args.Length > 0 ? args[0] : null;
            }
            catch (Exception) { return null; }
        }

        private static FieldInfo FieldOf(Type pType, string pName)
        {
            if (pType == null || string.IsNullOrEmpty(pName)) return null;
            try { return pType.GetField(pName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic); }
            catch (Exception) { return null; }
        }

        private static float ReadFloat(object pObj, FieldInfo pField)
        {
            if (pObj == null || pField == null) return 0f;
            try { object v = pField.GetValue(pObj); return v == null ? 0f : Convert.ToSingle(v); }
            catch (Exception) { return 0f; }
        }

        private static string ReadStr(object pObj, FieldInfo pField)
        {
            if (pObj == null || pField == null) return null;
            try { return pField.GetValue(pObj) as string; } catch (Exception) { return null; }
        }

        private static string CallStr(MethodInfo pMethod, object pArg)
        {
            if (pMethod == null || pArg == null) return null;
            try { return pMethod.Invoke(null, new object[] { pArg }) as string; } catch (Exception) { return null; }
        }

        /// <summary>「现有/满编」：两个数都用帝盒自己的 ShortStrength，量纲与它军事页一致。</summary>
        private static string ShortPair(float pStrength, float pFull)
        {
            return ShortStrengthText(pStrength) + "/" + ShortStrengthText(pFull);
        }

        internal static string ShortStrengthText(float pPeople)
        {
            try
            {
                if (_mShortStrength != null)
                {
                    string s = _mShortStrength.Invoke(null, new object[] { pPeople }) as string;
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            catch (Exception) { }
            return ((long)Math.Round((double)pPeople)).ToString();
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

                EnsureExtra();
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

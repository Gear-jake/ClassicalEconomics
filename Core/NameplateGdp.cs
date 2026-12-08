using System;
using System.Reflection;
using System.Collections.Generic;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【名牌 GDP】国家 / 城市铭牌上追加 GDP 的**唯一判定与取值口**。
    ///
    /// ## 用户要求（原话）
    /// 「学经济新生在国家和城市铭牌上加上 gdp，注意所有显示条件，当不显示名牌的时候不显示 gdp，
    ///   显示国家的时候显示国家 gdp，显示城市的时候显示城市 gdp」
    ///
    /// ## 学的是哪一处（0.22 DLC，build 558，逐行核对过）
    /// `政治经济文化dlc\Code\更好的显示生物信息\BetterCreatureInfo.cs` 的 `MapTextMoneyPatch`：
    ///   · 挂在**原版写文本那一步**（0.22 的 `MapText.showTextKingdom` / `showTextCity`），
    ///     而不是自建名牌、自建画布 —— 于是"名牌显不显示"完全由原版决定，我们只负责往里加字；
    ///   · 读的是它自己的经济数据（`CurrencyEngine.GetBalance`），并守卫"尚未装载完成"时不显示；
    ///   · 该 DLC 用"稳定标记 + 截断重建"处理幂等 —— 那是因为它挂在 **Postfix**、写的是最终文本；
    ///     719 这边改成挂在 `setText` 的 **Prefix** 上拼入参（见 PatchNameplateGdp 的宽度修复说明），
    ///     幂等由原版 `_old_text` 缓存天然提供，**不再需要标记截断**。
    /// 该 DLC 的 `EconomyRebirthMain.ConfigItemTexts` 里那两个 `国家铭牌金钱 / 城市铭牌金钱`
    /// 只是**设置页登记名**（没有对应的 Patch 类），真正的实现就在上面这个文件里。
    ///
    /// ## build 719 的对应点（已逐行核对 `ilspy\decomp\base`）
    ///   · `MapText` 已改名为 **`NameplateText`**；`showTextKingdom` / `showTextCity` 仍在（internal），
    ///     两者最后都调**私有** `setText(string pNewText, Vector3 pPos, int pAdditionalWidth = 10)`；
    ///   · 「名牌显不显示」由 **`Zones.showMapNames()`** 决定：`map_names` 选项 + 神力强制地图模式，
    ///     关了且无强制模式 ⇒ `NameplateManager.getCurrentMode()` 返回 `MetaType.None`；
    ///   · 当前地图模式 = `Zones.getForcedMapMode()` 优先，否则 `Zones.getCurrentMapBorderMode()`
    ///     （None 时原版当作 `MetaType.City` —— `NameplateManager.getCurrentMode()` 里那三行）。
    ///
    /// ## 显示条件（四条，缺一不可）
    ///   1. `NamesVisible()` —— 名牌正在显示（`Zones.showMapNames()`）。**不显示名牌 ⇒ 不显示 GDP**；
    ///   2. `CurrentMode()` == Kingdom ⇒ 显示**国家 GDP**；== City ⇒ 显示**城市 GDP**；
    ///   3. 其它模式（文化/宗教/物种/家族/军队/氏族/联盟/语言/控制力）⇒ 不显示；
    ///   4. 数据缺失（本周期没采到 / 尚未装载完成）或 GDP ≤ 0 ⇒ 不显示（**绝不显示误导性的 0**，
    ///      这条照抄参考实现的"读档后金0"修复）。
    ///
    /// ## 取值口径（**不新造**）
    ///   · 国家 GDP = `EconomyEngine.KingdomStats[kingdom.data.id].GDP`
    ///     （与内阁/外交/排行/GDP 折线图完全同一份数据，`TradeSimulationWorker.Compute` 的王国聚合）；
    ///   · 城市 GDP = `CityEconomy.Of(city).CityGdp`，由**同一次遍历的同一个 `Wealth = money + loot` 和式**
    ///     按 CityId 聚合而来（`TradeSimulationWorker.Compute`）⇒ 城市与王国口径一致。
    ///
    /// ## 每帧性能
    /// 名牌是每帧路径（`NameplateManager.update()` 每帧把相机内每个对象重新写一次文本）。
    /// 本文件**每帧零分配、零全量扫描**：
    ///   · 国家 GDP 是一次字典查表；城市 GDP 是 `ConditionalWeakTable` 查表 + 一个 long 字段；
    ///   · **当前地图模式按帧缓存**（`CurrentMode`），一帧内几百块名牌只算一次；
    ///   · 拼接只在"原版这次真的要重写文本"时才有意义：文本没变时原版 `_old_text` 相等，
    ///     连 `.text` 都不会写，更不会重排（我们改的只是它传进来的那个字符串）；
    ///   · 城市 GDP 每个采集周期（年界）才算一次，不在每帧算。
    /// </summary>
    public static class NameplateGdp
    {
        /// <summary>名牌 GDP 的会话开关（默认开）。关闭 ⇒ `SuffixFor` 立刻返回 null，原版文本一字不改。
        /// 独立于经济总开关：它只是"看不看得到"这个数字，关掉不影响任何经济行为。
        ///
        /// 【2026-12-08 · 并回 NML 模组设置】改成**委托 <see cref="UnrestConfig.GdpNameplateEnabled"/>** 的读写属性：
        /// NML 高级设置里那一项只写配置字段，名牌每帧读这里 ⇒ 全局只有一份状态，不会「设置页关了、地图上还在写」。
        /// 进世界前（UnrestConfig.Instance 尚未建立）落到 <see cref="_enabledFallback"/>，实例建好后自动以配置为准。</summary>
        public static bool Enabled
        {
            get
            {
                try
                {
                    var c = UnrestConfig.Instance;
                    if (c != null) return c.GdpNameplateEnabled;
                }
                catch (System.Exception) { }
                return _enabledFallback;
            }
            set
            {
                _enabledFallback = value;
                try
                {
                    var c = UnrestConfig.Instance;
                    if (c != null) c.GdpNameplateEnabled = value;
                }
                catch (System.Exception) { }
            }
        }

        /// <summary>配置实例不可用时的回落值（只在进世界前被读到）。</summary>
        private static bool _enabledFallback = true;

        // ===== 本地化（2026-10-19：六语）=====
        //
        // 键：`nameplate_gdp` = 标签（简中/繁中/英/日 = GDP，俄 = ВВП，德 = BIP）；
        //     `nameplate_gdp_fmt` = **整段**格式模板 `" | {0} {1}"`（{0}=标签，{1}=数值）。
        // 为什么连分隔符也走模板：这样代码里**一个语言相关的字面量都没有**，
        // 任何语言想换分隔符/词序都只改语言包（本文件不含 "GDP" 字面量，门禁会盯着）。
        //
        // 【每帧零分配】名牌是每帧路径，所以：
        //   · 标签与模板只在**语言变化时**查一次（`_locLang` 比对；`LocalizationService.CurrentLanguage`
        //     自身也是缓存属性）⇒ 稳态下每次调用只是**一次字符串引用比较**；
        //   · `LocalizationService.Get` 返回的是字典里存的那个字符串（无分配、无 string.Format）；
        //   · 模板的 `{0}`/`{1}` 切分也只在语言变化时做一次，切成 prefix/mid/tail 三段缓存，
        //     拼接时直接串接 ⇒ **本地化本身零分配**；
        //   · 另加一条 best-effort 记忆：同 (标签引用, 数值, 分支) 重复请求直接返回上次那串。
        // 说明：拼出后缀这**一次**字符串分配是原本就有的（改前是 `Marker + Format(v)`），
        // 而且原版每帧自己就在拼 `名字 + " " + 人口`（也分配）—— 本次改动没有增加分配。
        private static string _locLang;
        private static string _locLabel;
        private static string _locPrefix;   // 模板里 {0} 之前
        private static string _locMid;      // 模板里 {0} 与 {1} 之间
        private static string _locTail;     // 模板里 {1} 之后
        private static bool _locWarned;

        private static string _memoSuffix;
        private static string _memoLabel;
        private static long _memoValue;
        private static bool _memoIsKingdom;

        /// <summary>数字分组分隔符（与 `UIHelpers.FormatCompact` / 内阁表格 / 富豪榜一致的呈现口径：每三位一个逗号）。
        /// 【不随语言变化，理由】：本模组**所有**数字展示都走 `CultureInfo.InvariantCulture`
        /// （`UIHelpers.FormatCompact` 的 "N0"、`NationEngine.FormatGold`、王国排行表…），
        /// 全仓库没有任何一处按语言切换千分位；只在名牌这一处切换会让同一屏上
        /// "名牌 4.433 / 排行表 4,433" 自相矛盾。语言包的 `nameplate_gdp_fmt` 只负责
        /// 标签与词序，分隔符维持 InvariantCulture。</summary>
        private const char GroupSeparator = ',';

        // ===== 名牌是否正在显示（条件①）=====

        /// <summary>
        /// 名牌是否正在显示。**这是"不显示名牌就不显示 GDP"的唯一判据**，直接问原版
        /// （`Zones.showMapNames()` = `map_names` 选项 || 神力强制地图模式）——
        /// 不自建一份平行状态，避免与原版判定漂移。
        /// 异常时返回 **false**（fail-closed：拿不准就不显示，绝不在名牌关闭时漏出 GDP）。
        /// </summary>
        internal static bool NamesVisible()
        {
            try { return Zones.showMapNames(); }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 原版**真正在渲染**的地图模式，逐字复刻 `NameplateManager.getCurrentMode()`（已核对 decomp L267-286）：
        /// 名牌不显示 ⇒ `MetaType.None`；有强制模式（神力 / 选中对象自带 force_zone_when_selected）
        /// ⇒ 用 `getForcedMapMode()`；否则用 `getCurrentMapBorderMode()`，**None 时原版当 City**。
        /// 异常 ⇒ `None`（fail-closed，宁可不显示）。
        /// </summary>
        internal static MetaType CurrentMode()
        {
            try
            {
                int frame = Time.frameCount;
                if (frame == _modeFrame) return _modeCache;
                MetaType mode = ComputeCurrentMode();
                _modeFrame = frame;
                _modeCache = mode;
                return mode;
            }
            catch (Exception) { return MetaType.None; }
        }

        /// <summary>
        /// 【2026-10-20】`Zones.getForcedMapMode()` 在**新 NML 的 publicized 程序集里不再公开** ✗，
        /// 只能反射取。方法信息**静态缓存一次**（名牌是每帧路径，**绝不允许每帧反射** ✗）；
        /// 取不到或调用异常一律返回 `MetaType.None`，由调用方回退到 public 的
        /// `Zones.getCurrentMapBorderMode()` ✓ —— 名牌每帧跑，**这里绝不抛** ✓。
        /// </summary>
        private static System.Reflection.MethodInfo _miForcedMapMode;
        private static bool _forcedMapModeProbed;

        private static MetaType ForcedMapModeReflected()
        {
            try
            {
                if (!_forcedMapModeProbed)
                {
                    _forcedMapModeProbed = true;   // 只试一次：拿不到就永远走回退路径
                    _miForcedMapMode = typeof(Zones).GetMethod("getForcedMapMode",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                        null, Type.EmptyTypes, null);
                    if (_miForcedMapMode == null)
                        UnityEngine.Debug.LogWarning("[ClassicalEconomics] 名牌 GDP：Zones.getForcedMapMode 在新 publicize 下不可见 ⇒ 回退 getCurrentMapBorderMode（功能不受影响）");
                }
                if (_miForcedMapMode == null) return MetaType.None;
                object r = _miForcedMapMode.Invoke(null, null);
                return r is MetaType ? (MetaType)r : MetaType.None;
            }
            catch (Exception) { return MetaType.None; }
        }
        private static MetaType ComputeCurrentMode()
        {
            try
            {
                if (!NamesVisible()) return MetaType.None;
                // 【2026-10-20 发布级修复】新 NML 附带的 publicized 程序集**不再公开**
                // `Zones.getForcedMapMode()`（实测 error CS0117）⇒ 直接调用编不过 ✗。
                // 改为**静态缓存反射**（只取一次 MethodInfo，绝不每帧反射 ✓），
                // 取不到/抛异常 ⇒ 回退到 `Zones.getForcedMapMode()` 的替身路径：
                // 直接用 **public** 的 `Zones.getCurrentMapBorderMode()` ✓（它对名牌语义足够：
                // 按地图模式选项返回 Kingdom/City；没有神力强制模式时两者等价 ✓）。
                // 行为不变：名牌显示的三条条件与"国家模式显国家 GDP / 城市模式显城市 GDP"完全保持 ✓。
                if (Zones.hasPowerForceMapMode())
                {
                    MetaType forced = ForcedMapModeReflected();
                    if (!forced.isNone()) return forced;   // 拿不到 ⇒ 落到下面走 public 方法（不抛异常 ✓）
                }
                MetaType mode = Zones.getCurrentMapBorderMode();
                if (mode.isNone()) mode = MetaType.City;   // 原版同款：None ⇒ City
                return mode;
            }
            catch (Exception) { return MetaType.None; }
        }

        private static int _modeFrame = -1;
        private static MetaType _modeCache = MetaType.None;

        /// <summary>当前是否"国家地图模式"（条件②）。</summary>
        internal static bool IsKingdomMode()
        {
            try { return CurrentMode() == MetaType.Kingdom; } catch (Exception) { return false; }
        }

        /// <summary>当前是否"城市地图模式"（条件②）。</summary>
        internal static bool IsCityMode()
        {
            try { return CurrentMode() == MetaType.City; } catch (Exception) { return false; }
        }

        // ===== 取值（条件④：数据缺失/非正 ⇒ 0，调用方据此不显示）=====

        /// <summary>国家 GDP（读既有口径，零计算）。取不到 = 0。</summary>
        internal static long KingdomGdp(Kingdom pKingdom)        {
            try
            {
                if (pKingdom == null || pKingdom.data == null) return 0L;
                KingdomStats st;
                if (!EconomyEngine.KingdomStats.TryGetValue(pKingdom.data.id, out st) || st == null) return 0L;
                double gdp = st.GDP;
                if (double.IsNaN(gdp) || double.IsInfinity(gdp) || gdp <= 0d) return 0L;
                return gdp >= long.MaxValue ? long.MaxValue : (long)gdp;
            }
            catch (Exception) { return 0L; }
        }

        /// <summary>城市 GDP（读既有口径：本城市民财富和，与王国 GDP 同一和式）。取不到 = 0。</summary>
        internal static long CityGdp(City pCity)
        {
            try
            {
                if (pCity == null) return 0L;
                long gdp = Data.CityEconomy.Of(pCity).CityGdp;
            // 【兼容模式 F · 2026-10-23】帝盒虚拟人口下我们的城 GDP（Σ实体小人财富）无意义 ⇒ 改读它自己的城市收入。
            try
            {
                if (Core.Compat.CompatMode.Active)
                {
                    long ecIncome;
                    if (Core.Compat.CompatMetrics.TryCityIncome(pCity, out ecIncome)) return ecIncome;
                }
            }
            catch (System.Exception) { }
                return gdp > 0L ? gdp : 0L;
            }
            catch (Exception) { return 0L; }
        }

        // ===== 文本（条件②③④的落点）=====

        /// <summary>
        /// 【补丁入口】按**铭牌当前承载的对象类型**选分支，再交给 <see cref="SuffixFor"/>。
        ///
        /// 为什么按对象类型而不是"哪个方法调的"：原版 `actionAlliance` 在联盟模式下会**复用王国底板**
        /// 去调 `showTextKingdom`，那时铭牌承载的是 Alliance —— 按类型判 ⇒ 自然不加 GDP
        /// （符合"其它模式不显示"），也不会因为调用点变化而漏判。
        /// </summary>
        internal static string SuffixForSubject(NanoObject pSubject)
        {
            try
            {
                var k = pSubject as Kingdom;
                if (k != null) return SuffixFor(k, null, true);
                var c = pSubject as City;
                if (c != null) return SuffixFor(null, c, false);
                return null;    // 文化/宗教/物种/家族/军队/氏族/联盟等：一律不加
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 该对象在**当前地图模式下**应显示的 GDP 后缀；返回 null = 不该显示（调用方不得改文本）。
        ///
        /// `pIsKingdom` 由**补丁挂的具体方法**给出（`showTextKingdom` / `showTextCity`），
        /// 再与当前模式**双重确认**：
        ///   · 国家模式 == Kingdom 且挂的是 showTextKingdom ⇒ 显示国家 GDP；
        ///   · 城市模式 == City 且挂的是 showTextCity ⇒ 显示城市 GDP；
        ///   · 交叉/其它模式 ⇒ null。
        /// 这样"显示国家的时候显示国家 gdp、显示城市的时候显示城市 gdp"是**两处独立成立**的，
        /// 任何一处被改坏都会被门禁抓到（见 tools/Test-NameplateGdp.ps1 的变异）。
        /// </summary>
        internal static string SuffixFor(Kingdom pKingdom, City pCity, bool pIsKingdom)
        {
            try
            {
                if (!Enabled) return null;                       // 会话开关
                if (!NamesVisible()) return null;                // 条件①：名牌不显示 ⇒ 不显示 GDP
                if (pIsKingdom)
                {
                    if (pKingdom == null) return null;
                    if (!IsKingdomMode()) return null;           // 条件②③：只有国家模式
                    long gdpK = KingdomGdp(pKingdom);
                    if (gdpK <= 0L) return null;                 // 条件④
                    return Cached(true, pKingdom.id, gdpK);
                }
                if (pCity == null) return null;
                if (!IsCityMode()) return null;                  // 条件②③：只有城市模式
                long gdpC = CityGdp(pCity);
                if (gdpC <= 0L) return null;                     // 条件④
                return Cached(false, pCity.id, gdpC);
            }
            // 异常 ⇒ 不显示，绝不炸渲染（这一行必须独占：门禁用"绝不抛出"的锚点）
            catch (Exception) { return null; }
        }

        // ===== 后缀字符串缓存 =====
        //
        // 【2026-11-17 性能】拉近镜头时同屏名牌会从几十块涨到几百块，Compose 每块每帧都要拼一次字符串
        // （装箱 + 数字格式化 + 拼接）⇒ 明显掉帧/卡顿。GDP 只在年度结算时变化，所以按 (类型, id) 缓存
        // 上次拼好的字符串，GDP 没变就直接返回同一个引用：稳态零分配、零格式化。

        private struct SuffixEntry
        {
            internal long Gdp;
            internal string Text;
        }

        private static readonly System.Collections.Generic.Dictionary<long, SuffixEntry> _suffixCache
            = new System.Collections.Generic.Dictionary<long, SuffixEntry>(256);
        private const int SuffixCacheMax = 1024;

        private static string Cached(bool pIsKingdom, long pId, long pGdp)
        {
            long key = pId | (pIsKingdom ? (1L << 62) : 0L);
            SuffixEntry hit;
            if (_suffixCache.TryGetValue(key, out hit) && hit.Gdp == pGdp) return hit.Text;
            string text = Compose(pIsKingdom, pGdp);
            if (_suffixCache.Count >= SuffixCacheMax) _suffixCache.Clear();
            _suffixCache[key] = new SuffixEntry { Gdp = pGdp, Text = text };
            return text;
        }

        /// <summary>换局/换语言时清空（文本随语言变）。</summary>
        internal static void ClearSuffixCache()
        {
            try { _suffixCache.Clear(); } catch (Exception) { }
        }

        // ===== 本地化取词 + 后缀拼装（每帧路径：稳态零查表、零分配，见类头注释）=====

        /// <summary>
        /// 语言变化时才查表：标签 + 模板切分三段。稳态（同一语言）只做一次字符串引用比较。
        /// 异常/模板残缺 ⇒ 退回"分隔符+标签+空格+数值"的最小可用形态，并只警告一次。
        /// </summary>
        private static void EnsureLocalized()
        {
            try
            {
                string lang = Services.LocalizationService.CurrentLanguage;   // 自身已是缓存属性
                if (lang == _locLang) return;
                _locLang = lang;
                ClearSuffixCache();   // 文本随语言变，旧缓存必须丢
                _locLabel = Services.LocalizationService.Get("nameplate_gdp");
                string fmt = Services.LocalizationService.Get("nameplate_gdp_fmt");
                if (!SplitTemplate(fmt, out _locPrefix, out _locMid, out _locTail)) FallbackShape();
            }
            catch (Exception)
            {
                if (_locLabel == null) FallbackShape();
            }
        }

        /// <summary>
        /// 把 `"{前缀}{0}{中段}{1}{尾}"` 切成三段（**只允许 {0} 在 {1} 之前**，这是语言包契约，
        /// 门禁会校验六语模板都满足）。任一段缺失 ⇒ 返回 false（调用方退回最小形态）。
        /// </summary>
        private static bool SplitTemplate(string pFmt, out string pPrefix, out string pMid, out string pTail)
        {
            pPrefix = null; pMid = null; pTail = null;
            if (string.IsNullOrEmpty(pFmt)) return false;
            int i0 = pFmt.IndexOf("{0}", StringComparison.Ordinal);
            if (i0 < 0) return false;
            int i1 = pFmt.IndexOf("{1}", StringComparison.Ordinal);
            if (i1 < i0) return false;                       // 缺 {1} 或顺序反了
            pPrefix = pFmt.Substring(0, i0);
            pMid = pFmt.Substring(i0 + 3, i1 - i0 - 3);
            pTail = pFmt.Substring(i1 + 3);
            return true;
        }

        /// <summary>模板不可用时的最小形态：只保证"有分隔、有标签、不撞在数值上"，不含任何语言字面量。</summary>
        private static void FallbackShape()
        {
            _locPrefix = " | ";
            _locMid = " ";
            _locTail = string.Empty;
            if (_locLabel == null) _locLabel = string.Empty;
            if (!_locWarned)
            {
                _locWarned = true;
                try { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 名牌 GDP：语言键 nameplate_gdp / nameplate_gdp_fmt 缺失或格式异常，已退回最小形态"); }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 拼出整段后缀：`前缀 + 标签 + 中段 + 千分位数值 + 尾`。
        /// 带一条 best-effort 记忆（同标签引用 + 同数值 + 同分支 ⇒ 直接返回上次那串）。
        /// </summary>
        private static string Compose(bool pIsKingdom, long pValue)
        {
            EnsureLocalized();
            if (_memoSuffix != null && _memoValue == pValue && _memoIsKingdom == pIsKingdom
                && ReferenceEquals(_memoLabel, _locLabel))
                return _memoSuffix;
            string s = _locPrefix + _locLabel + _locMid + Format(pValue) + _locTail;
            _memoSuffix = s;
            _memoValue = pValue;
            _memoIsKingdom = pIsKingdom;
            _memoLabel = _locLabel;
            return s;
        }

        /// <summary>把 GDP 数字格式化成**无分配**的千分位文本（例：1234567 ⇒ `1,234,567`）。
        /// 不走 `ToString("N0")`：那个每次都分配中间字符串，而且受文化区影响（参考实现也手工插 comma）。</summary>
        internal static string Format(long pValue)
        {
            if (pValue <= 0L) return "0";
            int digits = 1;
            long m = pValue;
            while (m >= 10L) { m /= 10L; digits++; }
            int commas = (digits - 1) / 3;
            if (commas == 0) return pValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var buf = new char[digits + commas];
            int wi = buf.Length - 1;
            long v = pValue;
            int n = 0;
            while (v > 0L)
            {
                if (n == 3) { buf[wi--] = GroupSeparator; n = 0; }
                buf[wi--] = (char)('0' + (int)(v % 10L));
                v /= 10L;
                n++;
            }
            return new string(buf);
        }

        /// <summary>
        /// 【数据面入口】把本周期按城市聚合的财富和落到每城缓存。
        /// 参数 <paramref name="pComplete"/> 由采集方给出（本周期是否**完整**遍历了世界单位列表）；
        /// 不完整（实时刷新的 maxUnits 预算截断）⇒ 整批跳过，宁可不显示也不显示残缺数字。
        /// </summary>
        internal static void PublishCityGdp(Dictionary<long, long> pCities, bool pComplete, int pCycleIndex)
        {
            CityGdpLedger.Publish(pCities, pComplete, pCycleIndex);
        }

        /// <summary>换局 / 新地图 / 热重载：清城市 GDP 登记表（由 AnnualEconomy.Reset 调用，
        /// 与 CityEconomy.Clear 同一处，保证"城市扩展表"与"登记表"同生同灭）。</summary>
        public static void CityGdpLedgerCleared()
        {
            try { CityGdpLedger.Clear(); } catch (Exception) { }
        }
    }

    /// <summary>
    /// 【名牌 GDP · 数据面】把后台算好的"按城市聚合的财富和"落到每城的
    /// <see cref="Data.CityEconomyData.CityGdp"/> 上（读侧就是一次字段读，零分配）。
    ///
    /// 为什么要在主线程"按 id 找城市"再写：`CycleResult.Cities` 是**纯数据**（后台线程产物），
    /// 后台线程禁止触碰 Unity 对象（City 是 UnityEngine.Object 派生），所以映射必须回到主线程做。
    ///
    /// ## 装不上就宁可不算（关键取舍）
    /// 城市 id → City 需要遍历 `World.world.cities`（每周期一次，不是每帧）。
    /// 但**实时刷新**（HUD 的"立即刷新"）用的是 `maxUnits` 预算、只采部分单位 ⇒
    /// 那时算出来的"城市 GDP"是残缺的。残缺数字比不显示更糟，所以只接受
    /// <paramref name="pComplete"/>=true（采集方确认本周期**完整遍历**了世界单位列表）的周期；
    /// 不完整 ⇒ 整批跳过，名牌退回不显示 —— fail-closed，宁可没有数字，也不要假数字。
    /// </summary>
    internal static class CityGdpLedger
    {
        /// <summary>上一周期已写入 CityGdp 的城市 id（换局/新地图时清空，避免把旧世界的数字落到同 id 新城上）。
        /// 纯 long 键 ⇒ 无装箱；只在每个采集周期动一次。</summary>
        private static readonly HashSet<long> _written = new HashSet<long>();

        /// <summary>发布本周期城市 GDP。见类注释的完整判据。</summary>
        internal static void Publish(Dictionary<long, long> pCities, bool pComplete, int pCycleIndex)
        {
            if (!pComplete) return;                        // 部分采集 ⇒ 不写（保留上一周期数字更好？不：残缺过就整批跳过）
            if (pCities == null || pCities.Count == 0) { Clear(); return; }

            // id → City 映射（每周期一次遍历，非每帧）
            var byId = _byId;
            byId.Clear();
            try
            {
                foreach (City c in World.world.cities)
                {
                    if (c == null || c.data == null) continue;
                    byId[c.data.id] = c;
                }
            }
            catch (Exception) { return; }

            if (byId.Count == 0) return;

            int applied = 0;
            foreach (var kv in pCities)
            {
                if (kv.Key == 0L) continue;
                City city;
                if (!byId.TryGetValue(kv.Key, out city) || city == null) continue;
                try
                {
                    var d = Data.CityEconomy.Of(city);
                    if (d == null) continue;
                    d.CityGdp = kv.Value > 0L ? kv.Value : 0L;
                    _written.Add(kv.Key);
                    applied++;
                }
                catch (Exception) { }
            }

            // 本周期没再出现的城市（被摧毁/合并）清零：否则名牌会一直挂着旧数字。
            if (_written.Count > 0)
            {
                _stale.Clear();
                foreach (long id in _written) if (!pCities.ContainsKey(id)) _stale.Add(id);
                if (_stale.Count > 0)
                {
                    foreach (long id in _stale)
                    {
                        City city;
                        if (byId.TryGetValue(id, out city) && city != null)
                        {
                            try { Data.CityEconomy.Of(city).CityGdp = 0L; } catch (Exception) { }
                        }
                        _written.Remove(id);
                    }
                }
            }

            // 诊断（不刷屏：只在首个周期记一次）
            if (pCycleIndex <= 1)
            {
                try { Debug.Log("[ClassicalEconomics] 城市 GDP 已发布: 城市 " + applied + " 座 / 周期 #" + pCycleIndex); }
                catch (Exception) { }
            }
        }

        /// <summary>换局 / 新地图 / 热重载：清登记表（城市扩展表本身由 CityEconomy.Clear 换掉）。</summary>
        internal static void Clear()
        {
            _written.Clear();
            _byId.Clear();
        }

        private static readonly Dictionary<long, City> _byId = new Dictionary<long, City>(64);
        private static readonly List<long> _stale = new List<long>(16);
    }
}

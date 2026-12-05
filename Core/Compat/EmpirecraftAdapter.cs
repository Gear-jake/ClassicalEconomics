using System;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-05 · 兼容 W-A / 帝盒国库只读适配器】把帝国盒子（EMPIRECRAFT）的**自建国库**读出来，
    /// 供我方面板/日志并排显示，免得同屏两份国库却互不可见（帝盒自己的账与我们 KingdomTreasury、
    /// 原版 gold 三者毫无关系）。
    ///
    /// 为什么必须反射而不是引用：帝盒是源码模组，编译进它自己的程序集（名字还可能是
    /// 「长明火_CHM_EMPIRECRAFT_帝国盒子_」这种），我们编译期拿不到类型；且它的 README 明令禁止
    /// 别的模组给它打补丁。反射 + 只读访问是该模式下唯一可行的接法（与 Aw3Adapter 同款纪律）。
    ///
    /// 真实的账在哪儿（2026-12-05 逐行核过帝盒源码，不是猜的）：
    ///   · 字段：KingdomExtension.cs:440 —— public long Money = 0；
    ///     （同处 441 的 TreasuryData treasury 只是明细流水，本金就是 Money）
    ///   · 方法：KingdomExtension.cs:2055 —— GetTreasuryBalance(this Kingdom) => k.isRekt() ? 0L : k.GetOrCreate().Money
    ///   · 读取链：ExtensionManager&lt;Kingdom, KingdomExtension&gt;.GetOrCreate(Kingdom, isSave)
    ///     （ExtensionManager.cs:16，**全局命名空间**里的泛型类，不在 EmpireCraft 命名空间下）
    ///
    /// 为什么读 isSave:true 那一支而不是 GetTreasuryBalance：后者内部走 GetOrCreate(k) 的
    /// 「不存在就新建」分支（ConditionalWeakTable.GetOrCreateValue），会在帝盒的扩展表里凭空
    /// 造一条记录——那是写。本适配器承诺只读，所以只走 isSave:true（纯 TryGetValue，取不到返回 null），
    /// 拿不到就报「未知」（long.MinValue），**绝不拿 0 冒充真空库**。
    ///
    /// 无小人模式谓词（帝盒的「无小人模式」是一条世界法则，默认开）：
    ///   · EmpireCraftWorldLawLibrary.cs:30 / :202 —— 静态字段 empirecraft_law_no_commoners（WorldLawAsset，default_state=true）
    ///   · 读法：EmpireCraftWorldLawLibrary.empirecraft_law_no_commoners?.isEnabled() == true
    ///     （帝盒自己的 CityPopulationSystem.cs:423 AbstractPopulationEnabled 就是这个写法）
    ///
    /// 失败模式：帝盒缺席 / 改版 / 名字变了 ⇒ 只打一行「[帝盒] 适配器跳过：…」，绝不抛、绝不崩。
    /// 调用方：Core/PatchInstaller 首帧登记一处（与其它 compat hook 同款）；没登记时本类只是死代码。
    /// </summary>
    internal static class EmpirecraftAdapter
    {
        /// <summary>「未知」哨兵：帝盒没给这个国家建过账、或根本读不到。**不要用 0 代替**——0 是真空库。</summary>
        internal const long Unknown = long.MinValue;

        /// <summary>帝盒的国家扩展数据（long Money 就在这里）。</summary>
        private const string KingdomExtTypeName = "EmpireCraft.Scripts.GameClassExtensions.KingdomExtension";

        /// <summary>帝盒的世界法则库（无小人模式那条法则挂在它的静态字段上）。</summary>
        private const string LawLibraryTypeName = "EmpireCraft.Scripts.GameLibrary.EmpireCraftWorldLawLibrary";

        /// <summary>无小人模式法则字段名（EmpireCraftWorldLawLibrary.cs:30）。</summary>
        private const string NoCommonersLawField = "empirecraft_law_no_commoners";

        /// <summary>国库本金字段名（KingdomExtension.cs:440）。</summary>
        private const string MoneyFieldName = "Money";

        /// <summary>国库读取方法名（KingdomExtension.cs:2055）。只作可达性探测，见类注释。</summary>
        private const string BalanceMethodName = "GetTreasuryBalance";

        /// <summary>帝盒的扩展表管理器（全局命名空间，泛型类 ExtensionManager&lt;TKey,TData&gt;）。</summary>
        private const string ManagerTypeName = "ExtensionManager`2";

        /// <summary>扩展表取数方法名（ExtensionManager.cs:16）。</summary>
        private const string ManagerMethodName = "GetOrCreate";

        private static bool _installed;        // 已成功接入
        private static float _nextInstallAt;   // 未接入时的重试节流（秒）：我们可能先于帝盒加载
        private static string _lastSkipReason = ""; // 上一次的跳过原因（同因不重复打，换因才再打）
        private static bool _resolved;         // 类型/成员已定位（类型一旦可见就不会变，命中即永久缓存）
        private static float _nextRetryAt;     // 定位失败的重试节流（秒，Time.unscaledTime）

        private static Type _kingdomExtType;
        private static MethodInfo _mExtensionReadOnly;   // ExtensionManager&lt;Kingdom,KingdomExtension&gt;.GetOrCreate(Kingdom,bool)
        private static FieldInfo _fMoney;                // KingdomExtension.Money
        private static MethodInfo _mBalance;             // KingdomExtension.GetTreasuryBalance(Kingdom)
        private static FieldInfo _fNoCommonersLaw;       // EmpireCraftWorldLawLibrary.empirecraft_law_no_commoners
        private static MethodInfo _mLawEnabled;          // WorldLawAsset.isEnabled()
        private static int _readPoints;                  // 已定位的国库读取点个数（字段 + 方法），只用于安装日志
        private static string _lastReason = "";          // 最近一次定位失败的原因（给跳过日志用）

        /// <summary>帝盒是否在场：沿用逐模组谓词，不另造探测（口径只有一份）。</summary>
        internal static bool Present
        {
            get { try { return ModFlags.Empirecraft; } catch (System.Exception) { return false; } }
        }

        /// <summary>是否已接入（诊断用）。</summary>
        internal static bool Installed { get { return _installed; } }

        /// <summary>
        /// 帝盒的国家国库（它自己的口径：KingdomExtension.Money）。
        /// 取不到返回 <see cref="Unknown"/>（long.MinValue）——**不是 0**，0 会被上层当成真空库。
        /// rekt（已灭亡）的国家按帝盒 GetTreasuryBalance 的语义给 0：它自己也这么读，不必为此动它的表。
        /// </summary>
        internal static long TreasuryOf(Kingdom pKingdom)
        {
            try
            {
                if (pKingdom == null) return Unknown;
                if (!Present) return Unknown;
                Resolve();
                if (_fMoney == null || _mExtensionReadOnly == null) return Unknown;

                if (pKingdom.isRekt()) return 0L;

                // isSave:true = 只查不建（ExtensionManager.GetOrCreate 的只读分支，取不到返回 null）。
                object ext = _mExtensionReadOnly.Invoke(null, new object[] { pKingdom, true });
                if (ext == null) return Unknown;   // 帝盒还没给这个国家建过账 ⇒ 未知

                object raw = _fMoney.GetValue(ext);
                if (raw == null) return Unknown;
                return Convert.ToInt64(raw);
            }
            catch (System.Exception) { return Unknown; }
        }

        /// <summary>无小人模式是否开着（world law empirecraft_law_no_commoners）。读不到返回 false。</summary>
        internal static bool NoAgentModeOn()
        {
            try
            {
                if (!Present) return false;
                Resolve();
                if (_fNoCommonersLaw == null || _mLawEnabled == null) return false;

                object law = _fNoCommonersLaw.GetValue(null);
                if (law == null) return false;

                object value = _mLawEnabled.Invoke(law, null);
                // 不写 is bool 模式匹配：本仓历史语言版本不统一，类型比较对 csc 版本无要求。
                if (value == null || value.GetType() != typeof(bool)) return false;
                return (bool)value;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>模式是否可读（区分「有小人」与「读不到」：都返回 false 的 NoAgentModeOn 分不出这两种）。</summary>
        internal static bool ModeReadable
        {
            get
            {
                try
                {
                    if (!Present) return false;
                    Resolve();
                    if (_fNoCommonersLaw == null || _mLawEnabled == null) return false;
                    // 字段与方法都在，且法则资产已注册（世界未就绪时是 null，此时算「读不到」）。
                    if (_fNoCommonersLaw.GetValue(null) == null) return false;
                    return true;
                }
                catch (System.Exception) { return false; }
            }
        }

        /// <summary>
        /// 一行摘要，形如「帝盒国库 1,234 · 模式=无小人」。国库取不到时整行给「帝盒：未接入」，
        /// 不给半行数据——上层拿去做面板拼装时，缺数字比缺半个口径更安全。
        /// </summary>
        internal static string Line(Kingdom pKingdom)
        {
            try
            {
                long money = TreasuryOf(pKingdom);
                if (money == Unknown) return "帝盒：未接入";

                var sb = new StringBuilder(48);
                sb.Append("帝盒国库 ").Append(money.ToString("N0"));
                sb.Append(" · 模式=");
                sb.Append(ModeReadable ? (NoAgentModeOn() ? "无小人" : "有小人") : "不可读");
                return sb.ToString();
            }
            catch (System.Exception) { return "帝盒：未接入"; }
        }

        /// <summary>
        /// 首帧调用一次：定位帝盒的国库字段/方法与无小人模式法则，打一行「已接入 / 跳过」。
        /// **幂等**（成功过一次直接返回）、**不抛**（任何失败都收敛成一行日志，缺模组/改版都只是打日志）。
        /// </summary>
        internal static void TryInstall()
        {
            if (_installed) return;
            try
            {
                // 为什么失败也允许重试：我们的首帧登记可能早于帝盒的程序集进入 AppDomain
                //（CompatMetrics 2026-10-22 的实机教训：失败即永久缓存会把帝盒永远判成「缺」）。
                if (Time.unscaledTime < _nextInstallAt) return;
                _nextInstallAt = Time.unscaledTime + 2f;

                if (!Present)
                {
                    Skip("未检测到帝国盒子（程序集扫描未命中）");
                    return;
                }

                Resolve();
                if (_kingdomExtType == null)
                {
                    Skip(string.IsNullOrEmpty(_lastReason) ? "找不到帝盒的国家扩展类型（改版或尚未加载）" : _lastReason);
                    return;
                }
                if (_fMoney == null)
                {
                    Skip("找不到 KingdomExtension.Money（帝盒改版，国库字段已改名）");
                    return;
                }
                if (_mExtensionReadOnly == null)
                {
                    Skip("找不到扩展表只读取数入口 ExtensionManager" + ManagerTypeName
                        + ".GetOrCreate(Kingdom,bool)（帝盒改版）");
                    return;
                }

                _installed = true;
                Report("[帝盒] 适配器已接入：国库=" + _readPoints + "个字段 模式=" + (ModeReadable ? "可读" : "不可读"));
            }
            catch (System.Exception e)
            {
                // 走到这里说明连反射都没通（例如枚举 AppDomain 被拒）：只报告，不抛。
                Skip("安装过程异常（" + e.Message + "）");
            }
        }

        /// <summary>
        /// 定位帝盒的类型与成员。失败**不永久缓存**（我们可能先于帝盒加载），按 2 秒节流重试；
        /// 成功则永久缓存——类型一旦进 AppDomain 就不会变。
        /// </summary>
        private static void Resolve()
        {
            if (_resolved) return;
            try
            {
                if (Time.unscaledTime < _nextRetryAt) return;
                _nextRetryAt = Time.unscaledTime + 2f;

                Type ext = FindType(KingdomExtTypeName);
                if (ext == null)
                {
                    _lastReason = "找不到 " + KingdomExtTypeName + "（帝盒改版或尚未加载）";
                    return;
                }

                _fMoney = FindFieldAny(ext, MoneyFieldName, typeof(long));

                // 读取方法只作可达性探测：它内部会 GetOrCreate(k) 建记录，我们不调用它（只读承诺）。
                try
                {
                    _mBalance = ext.GetMethod(BalanceMethodName,
                        BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                }
                catch (System.Exception) { _mBalance = null; }

                _mExtensionReadOnly = FindReadOnlyExtensionGetter(ext);
                _readPoints = (_fMoney != null ? 1 : 0) + (_mBalance != null ? 1 : 0);

                // 无小人模式法则：库类型 + 静态字段 + WorldLawAsset.isEnabled()
                Type lawLib = FindType(LawLibraryTypeName);
                if (lawLib != null)
                {
                    try
                    {
                        _fNoCommonersLaw = lawLib.GetField(NoCommonersLawField,
                            BindingFlags.Public | BindingFlags.Static | BindingFlags.NonPublic);
                    }
                    catch (System.Exception) { _fNoCommonersLaw = null; }

                    if (_fNoCommonersLaw != null)
                    {
                        try
                        {
                            _mLawEnabled = _fNoCommonersLaw.FieldType.GetMethod("isEnabled",
                                BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                        }
                        catch (System.Exception) { _mLawEnabled = null; }
                    }
                }

                _kingdomExtType = ext;
                _resolved = true;
                _lastReason = "";
            }
            catch (System.Exception e) { _lastReason = "定位异常（" + e.Message + "）"; }
        }

        /// <summary>
        /// 取「只读那一支」：ExtensionManager&lt;Kingdom, 帝盒王国扩展&gt;.GetOrCreate(Kingdom, isSave)。
        /// 为什么绕这一层而不是直接反射字段：扩展实例挂在 ConditionalWeakTable 上，没有公开的 Getter，
        /// 只有这个泛型静态方法是公开入口；isSave:true 分支是纯 TryGetValue（帝盒 ExtensionManager.cs:20-30）。
        /// </summary>
        private static MethodInfo FindReadOnlyExtensionGetter(Type pExtType)
        {
            try
            {
                Assembly asm = pExtType.Assembly;
                if (asm == null) return null;

                Type open = asm.GetType(ManagerTypeName, false);
                if (open == null)
                {
                    // 兜底：按名字扫一遍（帝盒改过命名空间/拼写时仍能命中）
                    Type[] all;
                    try { all = asm.GetTypes(); } catch (System.Exception) { return null; }
                    for (int i = 0; i < all.Length; i++)
                    {
                        Type t = all[i];
                        if (t != null && t.Name == ManagerTypeName) { open = t; break; }
                    }
                }
                if (open == null || !open.IsGenericTypeDefinition) return null;
                if (open.GetGenericArguments().Length != 2) return null;

                Type closed = open.MakeGenericType(typeof(Kingdom), pExtType);
                if (closed == null) return null;

                return closed.GetMethod(ManagerMethodName,
                    BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(Kingdom), typeof(bool) }, null);
            }
            catch (System.Exception) { return null; }
        }

        /// <summary>先按声明查找，再沿基类往上找（Mono/Gateway 型数据类常把字段放在基类）。</summary>
        private static FieldInfo FindFieldAny(Type pType, string pName, Type pFieldType)
        {
            try
            {
                Type t = pType;
                while (t != null)
                {
                    FieldInfo f = t.GetField(pName,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                    if (f != null && (pFieldType == null || f.FieldType == pFieldType)) return f;
                    t = t.BaseType;
                }
            }
            catch (System.Exception) { }
            return null;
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

        /// <summary>
        /// 同因跳过只打一次：本类可能在画面里被反复 Ask，不该每帧刷同一行；
        /// 换了原因（例如帝盒后来加载上了、或又改版了）才再打一行。
        /// </summary>
        private static void Skip(string pReason)
        {
            if (pReason == _lastSkipReason) return;
            _lastSkipReason = pReason;
            Report("[帝盒] 适配器跳过：" + pReason);
        }

        /// <summary>
        /// 同一条结论同时写 runtime.log 与 Unity 日志：验收读的是 Mods/古典经济学/runtime.log，
        /// 而其它兼容 hook 一直走 Debug.Log —— 两边都写，省得排查时怀疑"到底打没打"。
        /// </summary>
        private static void Report(string pLine)
        {
            try { RuntimeLog.Log(pLine); } catch (System.Exception) { }
            try { Debug.Log(pLine); } catch (System.Exception) { }
        }
    }
}

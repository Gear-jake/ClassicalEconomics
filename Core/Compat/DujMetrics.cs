using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-10-25 · S2】外交大修（Diplomacy Overhaul **0.11.0**）只读/薄写反射层。
    ///
    /// ## 为什么需要它
    /// 我们没有它的编译期引用（不 `Assembly.Load`、不 `Type.GetType("第三方")`），只能反射。
    /// 它的**政策/国库/账本/附庸/天命/政体**几乎全是 `public static`，所以成本很低；
    /// 这些数据用来做两件事：
    ///   ① **法典页**（`UI/CabinetWindow.Pages.cs` 的 `BuildLawPage`）在 S2 下整页换成它的 12 条政策并可调节；
    ///   ② 王国侧栏 / 城市面板 / 跨年趋势图的增量显示（它的政治数据 + 我们的经济图表 = 互补，不重复）。
    ///
    /// ## 0.11.0 实测契约（全部 `[已核实]`，源码见 `第三方源码\外交大修\Code`）
    /// · `Policies.All` : `List<Policy>`；`Policy{id,tab,axis,count,active,shown,proposable}`
    ///   + `Get(Kingdom)` / `Set(Kingdom,int)` / `CanPropose(Kingdom)` / `OptionName(Kingdom,int)` / `OptionKey(int)`
    /// · `Parliament.Enact(Kingdom, Bill{policy,option,player})` ← **它自己「锁定并立即生效」走的同一个入口**
    /// · `Parliament.Locked/SetLocked(Kingdom, Policy)` / `Clans(Kingdom)` / `TotalSeats(List)` / `RulingClan(Kingdom)`
    /// · `Treasury.Get(Kingdom)` / `Unpaid(City)` / `Penalty(Actor)`
    /// · `Ledger.LastYear(Kingdom, Flow)` / `ThisYear(Kingdom, Flow)` / `LastYear(City)` / `HasLastYear(Kingdom)`
    ///   `Flow` 在 0.11.0 是 **10 类**（新增 `Works` 营建）
    /// · `Vassals.GetOverlord/IsVassal/GetVassals/HasVassals/Root/SameBloc/Power(Kingdom)`
    /// · `Cycle.Get(Kingdom)` / `Mandate(Kingdom)` / `DamagePercent(Kingdom)`
    /// · `Government.Form(Kingdom)` / `IsRepublic(Kingdom)` / `CityLoyalty(City)`
    /// · `Orders.EnsureWar(attacker, target)` → `null` 表示开战成功，否则是失败原因的本地化 key
    ///
    /// ## 纪律
    /// · **每项独立 try**，缺一个就那一行显示破折号，绝不整块消失；
    /// · 类型/成员句柄**缓存**；解析失败 **2 秒后重试**（它的程序集加载可能晚于我们）；
    /// · **只读为主**；唯一的写入口是 `TryEnact` / `TrySetLocked`，都是它自己给玩家的官方路径；
    /// · 门禁 `tools/Test-DujYield.ps1` 断言：不 `Assembly.Load`、不 `Type.GetType(第三方)`、失败必须 fail-soft。
    /// </summary>
    internal static class DujMetrics
    {
        private const BindingFlags SF = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        private const BindingFlags IF = BindingFlags.Public | BindingFlags.Instance;
        private const float RetrySeconds = 2f;

        // 类型全名（0.11.0 命名空间统一是 DiplomacyOverhaul）
        private const string TPolicies = "DiplomacyOverhaul.Policies";
        private const string TPolicy = "DiplomacyOverhaul.Policy";
        private const string TParliament = "DiplomacyOverhaul.Parliament";
        private const string TBill = "DiplomacyOverhaul.Bill";
        private const string TTreasury = "DiplomacyOverhaul.Treasury";
        private const string TLedger = "DiplomacyOverhaul.Ledger";
        private const string TVassals = "DiplomacyOverhaul.Vassals";
        private const string TCycle = "DiplomacyOverhaul.Cycle";
        private const string TGov = "DiplomacyOverhaul.Government";
        private const string TSettings = "DiplomacyOverhaul.Settings";

        private static bool _resolved;
        private static float _nextRetryAt;
        private static string _diag = "未探测";

        // 类型
        private static Type _tPolicies, _tPolicy, _tParliament, _tBill, _tTreasury, _tLedger, _tVassals, _tCycle, _tGov, _tSettings, _tFlow;

        // Policies
        private static FieldInfo _fAll;
        private static MethodInfo _mPoliciesGet, _mPoliciesValue;
        // Policy 实例成员
        private static FieldInfo _fId, _fTab, _fCount, _fActive, _fShown;
        private static MethodInfo _mPGet, _mPSet, _mPCanPropose, _mPOptionName, _mPOptionKey;
        // Parliament
        private static MethodInfo _mEnact, _mLocked, _mSetLocked, _mClans, _mTotalSeats, _mRuling;
        // Treasury / Ledger
        private static MethodInfo _mTGet, _mTUnpaid, _mTPenalty;
        private static MethodInfo _mLHas, _mLLastK, _mLLastCity, _mLThisK;
        // Vassals / Cycle / Government / Settings
        private static MethodInfo _mVOverlord, _mVIsVassal, _mVList, _mVHas, _mVRoot;
        private static MethodInfo _mCycleGet, _mMandate, _mDamage;
        private static MethodInfo _mGovForm, _mGovRepublic, _mCityLoyalty;
        private static PropertyInfo _pParliamentEnabled, _pMilitaryEnabled, _pBuildingsEnabled;

        /// <summary>政策行（给 UI 用；纯数据，不含反射对象以外的依赖）。</summary>
        internal struct PolicyRow
        {
            public object Handle;      // 它自己的 Policy 实例
            public string Id;
            public int Tab;            // 0 内政 / 1 军事 / 2 外交
            public int Count;
            public int Current;
            public bool Active;        // false = 界面摆出来但不能点
            public bool Shown;         // 该国是否该显示（例：附庸不显示「领地制度」）
            public bool CanPropose;
            public bool Locked;
            public string[] Options;   // 每档的本地化 key（OptionName，已处理共和国变体）
        }

        internal static bool Ready { get { Resolve(); return _fAll != null && _mPGet != null; } }

        internal static string Describe() { Resolve(); return _diag; }

        // ───────────────────────── 解析 ─────────────────────────

        private static Type FindType(string pFullName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly asm = asms[i];
                    if (asm == null || asm.IsDynamic) continue;
                    try { Type t = asm.GetType(pFullName, false); if (t != null) return t; }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return null;
        }

        private static MethodInfo M(Type t, string name, BindingFlags f, params Type[] sig)
        {
            if (t == null) return null;
            try { return sig == null || sig.Length == 0 ? t.GetMethod(name, f) : t.GetMethod(name, f, null, sig, null); }
            catch (Exception) { return null; }
        }

        private static FieldInfo F(Type t, string name, BindingFlags f)
        {
            if (t == null) return null;
            try { return t.GetField(name, f); } catch (Exception) { return null; }
        }

        private static void Resolve()
        {
            if (_resolved) return;
            if (_nextRetryAt > 0f && Time.realtimeSinceStartup < _nextRetryAt) return;
            _resolved = true;
            try { ResolveCore(); }
            catch (Exception e)
            {
                _diag = "解析异常：" + e.GetType().Name;
                _resolved = false;
            }
            if (_fAll != null) return;
            _resolved = false;
            _nextRetryAt = Time.realtimeSinceStartup + RetrySeconds;
        }

        private static void ResolveCore()
        {
            _tPolicies = FindType(TPolicies);
            _tPolicy = FindType(TPolicy);
            _tParliament = FindType(TParliament);
            _tBill = FindType(TBill);
            _tTreasury = FindType(TTreasury);
            _tLedger = FindType(TLedger);
            _tVassals = FindType(TVassals);
            _tCycle = FindType(TCycle);
            _tGov = FindType(TGov);
            _tSettings = FindType(TSettings);
            _tFlow = _tLedger != null ? _tLedger.GetNestedType("Flow", BindingFlags.Public) : null;

            _fAll = F(_tPolicies, "All", SF);
            _mPoliciesGet = M(_tPolicies, "Get", SF, typeof(string));
            _mPoliciesValue = M(_tPolicies, "Value", SF, typeof(Kingdom), typeof(string));

            _fId = F(_tPolicy, "id", IF);
            _fTab = F(_tPolicy, "tab", IF);
            _fCount = F(_tPolicy, "count", IF);
            _fActive = F(_tPolicy, "active", IF);
            _fShown = F(_tPolicy, "shown", IF);
            _mPGet = M(_tPolicy, "Get", IF, typeof(Kingdom));
            _mPSet = M(_tPolicy, "Set", IF, typeof(Kingdom), typeof(int));
            _mPCanPropose = M(_tPolicy, "CanPropose", IF, typeof(Kingdom));
            _mPOptionName = M(_tPolicy, "OptionName", IF, typeof(Kingdom), typeof(int));
            _mPOptionKey = M(_tPolicy, "OptionKey", IF, typeof(int));

            _mEnact = M(_tParliament, "Enact", SF, typeof(Kingdom), _tBill);
            _mLocked = M(_tParliament, "Locked", SF, typeof(Kingdom), _tPolicy);
            _mSetLocked = M(_tParliament, "SetLocked", SF, typeof(Kingdom), _tPolicy, typeof(bool));
            _mClans = M(_tParliament, "Clans", SF, typeof(Kingdom));
            _mRuling = M(_tParliament, "RulingClan", SF, typeof(Kingdom));
            if (_mClans != null) _mTotalSeats = M(_tParliament, "TotalSeats", SF, _mClans.ReturnType);

            _mTGet = M(_tTreasury, "Get", SF, typeof(Kingdom));
            _mTUnpaid = M(_tTreasury, "Unpaid", SF, typeof(City));
            _mTPenalty = M(_tTreasury, "Penalty", SF, typeof(Actor));

            _mLHas = M(_tLedger, "HasLastYear", SF, typeof(Kingdom));
            _mLLastCity = M(_tLedger, "LastYear", SF, typeof(City));
            if (_tFlow != null)
            {
                _mLLastK = M(_tLedger, "LastYear", SF, typeof(Kingdom), _tFlow);
                _mLThisK = M(_tLedger, "ThisYear", SF, typeof(Kingdom), _tFlow);
            }

            _mVOverlord = M(_tVassals, "GetOverlord", SF, typeof(Kingdom));
            _mVIsVassal = M(_tVassals, "IsVassal", SF, typeof(Kingdom));
            _mVList = M(_tVassals, "GetVassals", SF, typeof(Kingdom));
            _mVHas = M(_tVassals, "HasVassals", SF, typeof(Kingdom));
            _mVRoot = M(_tVassals, "Root", SF, typeof(Kingdom));

            _mCycleGet = M(_tCycle, "Get", SF, typeof(Kingdom));
            _mMandate = M(_tCycle, "Mandate", SF, typeof(Kingdom));
            _mDamage = M(_tCycle, "DamagePercent", SF, typeof(Kingdom));

            _mGovForm = M(_tGov, "Form", SF, typeof(Kingdom));
            _mGovRepublic = M(_tGov, "IsRepublic", SF, typeof(Kingdom));
            _mCityLoyalty = M(_tGov, "CityLoyalty", SF, typeof(City));

            if (_tSettings != null)
            {
                try
                {
                    _pParliamentEnabled = _tSettings.GetProperty("ParliamentEnabled", SF);
                    _pMilitaryEnabled = _tSettings.GetProperty("MilitaryEnabled", SF);
                    _pBuildingsEnabled = _tSettings.GetProperty("BuildingsEnabled", SF);
                }
                catch (Exception) { }
            }

            _diag = "政策=" + (_fAll != null ? "OK" : "缺")
                 + " 入法=" + (_mEnact != null ? "OK" : "缺")
                 + " 国库=" + (_mTGet != null ? "OK" : "缺")
                 + " 账本=" + (_mLLastK != null ? "OK" : "缺")
                 + " 附庸=" + (_mVOverlord != null ? "OK" : "缺")
                 + " 天命=" + (_mCycleGet != null ? "OK" : "缺")
                 + " 政体=" + (_mGovForm != null ? "OK" : "缺");
        }

        // ───────────────────────── 开关 ─────────────────────────

        private static bool ReadSwitch(PropertyInfo p, bool pDefault)
        {
            if (p == null) return pDefault;
            try { object v = p.GetValue(null, null); return v is bool ? (bool)v : pDefault; }
            catch (Exception) { return pDefault; }
        }

        internal static bool ParliamentEnabled { get { Resolve(); return ReadSwitch(_pParliamentEnabled, false); } }
        internal static bool MilitaryEnabled { get { Resolve(); return ReadSwitch(_pMilitaryEnabled, false); } }
        internal static bool BuildingsEnabled { get { Resolve(); return ReadSwitch(_pBuildingsEnabled, false); } }

        // ───────────────────────── 政策 ─────────────────────────

        /// <summary>列出该国所有政策（含每档的显示名 key）。失败返回 false，into 保持不变。</summary>
        internal static bool TryPolicies(Kingdom pKingdom, List<PolicyRow> into, out string pError)
        {
            pError = null;
            Resolve();
            if (into == null) { pError = "no-list"; return false; }
            if (pKingdom == null) { pError = "no-kingdom"; return false; }
            if (_fAll == null || _mPGet == null) { pError = "未解析"; return false; }
            try
            {
                var all = _fAll.GetValue(null) as IList;
                if (all == null) { pError = "All 为空"; return false; }
                var rows = new List<PolicyRow>(all.Count);
                for (int i = 0; i < all.Count; i++)
                {
                    object pol = all[i];
                    if (pol == null) continue;
                    if (!Shown(pol, pKingdom)) continue;
                    var row = new PolicyRow
                    {
                        Handle = pol,
                        Id = _fId != null ? (_fId.GetValue(pol) as string) : null,
                        Tab = IntOf(_fTab, pol),
                        Count = Mathf.Max(1, IntOf(_fCount, pol)),
                        Current = CallInt(_mPGet, pol, pKingdom),
                        Active = _fActive == null || BoolOf(_fActive, pol),
                        Shown = true,
                        CanPropose = SafeBool(_mPCanPropose, pol, pKingdom),
                        Locked = IsLocked(pKingdom, pol),
                    };
                    row.Options = new string[row.Count];
                    for (int o = 0; o < row.Count; o++)
                    {
                        string key = null;
                        try { key = _mPOptionName != null ? (_mPOptionName.Invoke(pol, new object[] { pKingdom, o }) as string) : null; }
                        catch (Exception) { }
                        if (string.IsNullOrEmpty(key) && _mPOptionKey != null)
                        {
                            try { key = _mPOptionKey.Invoke(pol, new object[] { o }) as string; } catch (Exception) { }
                        }
                        row.Options[o] = key ?? (row.Id + "_" + o);
                    }
                    rows.Add(row);
                }
                into.Clear();
                into.AddRange(rows);
                return true;
            }
            catch (Exception e) { pError = e.GetType().Name; return false; }
        }

        private static bool Shown(object pPolicy, Kingdom pKingdom)
        {
            if (_fShown == null) return true;
            try
            {
                Delegate d = _fShown.GetValue(pPolicy) as Delegate;
                if (d == null) return true;
                object r = d.DynamicInvoke(new object[] { pKingdom });
                return r is bool ? (bool)r : true;
            }
            catch (Exception) { return true; }
        }

        /// <summary>改一档 —— 走它自己「锁定并立即生效」用的同一个入口 `Parliament.Enact(kingdom, Bill{policy, option, player:true})`。</summary>
        internal static bool TryEnact(Kingdom pKingdom, object pPolicy, int pOption)
        {
            Resolve();
            if (pKingdom == null || pPolicy == null || _mEnact == null || _tBill == null) return false;
            try
            {
                object bill = Activator.CreateInstance(_tBill);
                if (bill == null) return false;
                SetField(bill, "policy", pPolicy);
                SetField(bill, "option", pOption);
                SetField(bill, "player", true);
                _mEnact.Invoke(null, new object[] { pKingdom, bill });
                return true;
            }
            catch (Exception) { return false; }
        }

        private static void SetField(object pTarget, string pName, object pValue)
        {
            FieldInfo f = F(pTarget.GetType(), pName, IF);
            if (f != null) f.SetValue(pTarget, pValue);
        }

        internal static bool IsLocked(Kingdom pKingdom, object pPolicy)
        {
            if (_mLocked == null || pKingdom == null || pPolicy == null) return false;
            try { object r = _mLocked.Invoke(null, new object[] { pKingdom, pPolicy }); return r is bool && (bool)r; }
            catch (Exception) { return false; }
        }

        internal static bool TrySetLocked(Kingdom pKingdom, object pPolicy, bool pLocked)
        {
            Resolve();
            if (_mSetLocked == null || pKingdom == null || pPolicy == null) return false;
            try { _mSetLocked.Invoke(null, new object[] { pKingdom, pPolicy, pLocked }); return true; }
            catch (Exception) { return false; }
        }

        /// <summary>议会抬头：议席总数 + 执政家族名。任一取不到就给 0 / null。</summary>
        internal static bool TryParliamentHead(Kingdom pKingdom, out int pSeats, out string pRuling)
        {
            Resolve();
            pSeats = 0; pRuling = null;
            if (pKingdom == null) return false;
            bool any = false;
            try
            {
                if (_mClans != null && _mTotalSeats != null)
                {
                    object clans = _mClans.Invoke(null, new object[] { pKingdom });
                    if (clans != null)
                    {
                        object n = _mTotalSeats.Invoke(null, new object[] { clans });
                        if (n != null) { pSeats = Convert.ToInt32(n); any = true; }
                    }
                }
            }
            catch (Exception) { }
            try
            {
                if (_mRuling != null)
                {
                    object clan = _mRuling.Invoke(null, new object[] { pKingdom });
                    if (clan != null)
                    {
                        FieldInfo fn = F(clan.GetType(), "name", IF);
                        pRuling = fn != null ? (fn.GetValue(clan) as string) : null;
                        any = true;
                    }
                }
            }
            catch (Exception) { }
            return any;
        }

        // ───────────────────────── 国库 / 账本 ─────────────────────────

        internal static bool TryTreasury(Kingdom pKingdom, out int pValue)
        {
            pValue = 0;
            Resolve();
            if (_mTGet == null || pKingdom == null) return false;
            try { object r = _mTGet.Invoke(null, new object[] { pKingdom }); pValue = r == null ? 0 : Convert.ToInt32(r); return true; }
            catch (Exception) { return false; }
        }

        internal static bool TryCityUnpaid(City pCity, out bool pUnpaid, out float pPenalty)
        {
            pUnpaid = false; pPenalty = 0f;
            Resolve();
            if (pCity == null) return false;
            bool any = false;
            try { if (_mTUnpaid != null) { pUnpaid = (bool)_mTUnpaid.Invoke(null, new object[] { pCity }); any = true; } } catch (Exception) { }
            try { if (_mTPenalty != null) { pPenalty = Convert.ToSingle(_mTPenalty.Invoke(null, new object[] { pCity })); any = true; } } catch (Exception) { }
            return any;
        }

        /// <summary>账本：`pFlow` 是它 `Ledger.Flow` 的序号（0..9，0.11.0 共 10 类）。</summary>
        /// <summary>【2026-12-13 用户要求】外交大修的附庸列表：Vassals.GetVassals(Kingdom)。读不到返回 false（附庸系统未启用/版本不符）。</summary>
        /// <summary>【2026-12-13 用户要求】外交大修的宗主链顶：Vassals.Root(Kingdom)。不是附庸则返回自身。</summary>
        internal static Kingdom TryRoot(Kingdom pKingdom)
        {
            if (pKingdom == null) return null;
            try { Resolve(); } catch (System.Exception) { }
            if (_mVRoot == null) return null;
            try { return _mVRoot.Invoke(null, new object[] { pKingdom }) as Kingdom; }
            catch (System.Exception) { return null; }
        }

        internal static bool TryVassals(Kingdom pKingdom, List<Kingdom> pInto, out string pError)
        {
            pError = null;
            if (pInto != null) pInto.Clear();
            if (pKingdom == null) { pError = "kingdom-null"; return false; }
            try { Resolve(); } catch (System.Exception) { }
            if (_mVList == null) { pError = "vassals-api-missing"; return false; }
            try
            {
                var raw = _mVList.Invoke(null, new object[] { pKingdom });
                var seq = raw as System.Collections.IEnumerable;
                if (seq == null) { pError = "vassals-return-null"; return false; }
                if (pInto != null)
                {
                    foreach (var o in seq)
                    {
                        var v = o as Kingdom;
                        if (v != null && !v.isRekt()) pInto.Add(v);
                    }
                }
                return true;
            }
            catch (System.Exception e) { pError = e.GetType().Name; return false; }
        }

        internal static bool TryLedger(Kingdom pKingdom, int pFlow, bool pThisYear, out int pValue)
        {
            pValue = 0;
            Resolve();
            MethodInfo m = pThisYear ? _mLThisK : _mLLastK;
            if (m == null || _tFlow == null || pKingdom == null) return false;
            try
            {
                object flow = Enum.ToObject(_tFlow, pFlow);
                object r = m.Invoke(null, new object[] { pKingdom, flow });
                pValue = r == null ? 0 : Convert.ToInt32(r);
                return true;
            }
            catch (Exception) { return false; }
        }

        internal static bool TryLedgerReady(Kingdom pKingdom)
        {
            Resolve();
            if (_mLHas == null || pKingdom == null) return false;
            try { object r = _mLHas.Invoke(null, new object[] { pKingdom }); return r is bool && (bool)r; }
            catch (Exception) { return false; }
        }

        internal static bool TryCityLedgerLastYear(City pCity, out int pValue)
        {
            pValue = 0;
            Resolve();
            if (_mLLastCity == null || pCity == null) return false;
            try { object r = _mLLastCity.Invoke(null, new object[] { pCity }); pValue = r == null ? 0 : Convert.ToInt32(r); return true; }
            catch (Exception) { return false; }
        }

        /// <summary>`Ledger.Flow` 有多少类（0.11.0 = 10）。</summary>
        internal static int FlowCount
        {
            get
            {
                Resolve();
                if (_tFlow == null) return 0;
                try { return Enum.GetValues(_tFlow).Length; } catch (Exception) { return 0; }
            }
        }

        // ───────────────────────── 附庸 / 天命 / 政体 ─────────────────────────

        internal static bool TryVassalOf(Kingdom pKingdom, out Kingdom pLord, out bool pHasVassals, out Kingdom pRoot)
        {
            pLord = null; pHasVassals = false; pRoot = null;
            Resolve();
            if (pKingdom == null) return false;
            bool any = false;
            try { if (_mVOverlord != null) { pLord = _mVOverlord.Invoke(null, new object[] { pKingdom }) as Kingdom; any = true; } } catch (Exception) { }
            try { if (_mVHas != null) { pHasVassals = (bool)_mVHas.Invoke(null, new object[] { pKingdom }); any = true; } } catch (Exception) { }
            try { if (_mVRoot != null) { pRoot = _mVRoot.Invoke(null, new object[] { pKingdom }) as Kingdom; any = true; } } catch (Exception) { }
            return any;
        }

        internal static bool TryVassalCount(Kingdom pKingdom, out int pCount)
        {
            pCount = 0;
            Resolve();
            if (_mVList == null || pKingdom == null) return false;
            try
            {
                object list = _mVList.Invoke(null, new object[] { pKingdom });
                var il = list as IList;
                pCount = il != null ? il.Count : 0;
                return true;
            }
            catch (Exception) { return false; }
        }

        internal static bool TryCycle(Kingdom pKingdom, out int pPhase, out float pMandate, out int pDamage)
        {
            pPhase = 0; pMandate = 0f; pDamage = 0;
            Resolve();
            if (pKingdom == null) return false;
            bool any = false;
            try { if (_mCycleGet != null) { object r = _mCycleGet.Invoke(null, new object[] { pKingdom }); pPhase = r == null ? 0 : Convert.ToInt32(r); any = true; } } catch (Exception) { }
            try { if (_mMandate != null) { pMandate = Convert.ToSingle(_mMandate.Invoke(null, new object[] { pKingdom })); any = true; } } catch (Exception) { }
            try { if (_mDamage != null) { pDamage = Convert.ToInt32(_mDamage.Invoke(null, new object[] { pKingdom })); any = true; } } catch (Exception) { }
            return any;
        }

        internal static bool TryGovernment(Kingdom pKingdom, out int pForm, out bool pRepublic)
        {
            pForm = 0; pRepublic = false;
            Resolve();
            if (pKingdom == null) return false;
            bool any = false;
            try { if (_mGovForm != null) { object r = _mGovForm.Invoke(null, new object[] { pKingdom }); pForm = r == null ? 0 : Convert.ToInt32(r); any = true; } } catch (Exception) { }
            try { if (_mGovRepublic != null) { pRepublic = (bool)_mGovRepublic.Invoke(null, new object[] { pKingdom }); any = true; } } catch (Exception) { }
            return any;
        }

        internal static bool TryCityLoyalty(City pCity, out int pValue)
        {
            pValue = 0;
            Resolve();
            if (_mCityLoyalty == null || pCity == null) return false;
            try { pValue = Convert.ToInt32(_mCityLoyalty.Invoke(null, new object[] { pCity })); return true; }
            catch (Exception) { return false; }
        }

        // ───────────────────────── 小工具 ─────────────────────────

        private static int IntOf(FieldInfo f, object pTarget)
        {
            if (f == null || pTarget == null) return 0;
            try { object v = f.GetValue(pTarget); return v == null ? 0 : Convert.ToInt32(v); } catch (Exception) { return 0; }
        }

        private static bool BoolOf(FieldInfo f, object pTarget)
        {
            if (f == null || pTarget == null) return true;
            try { object v = f.GetValue(pTarget); return !(v is bool) || (bool)v; } catch (Exception) { return true; }
        }

        private static int CallInt(MethodInfo m, object pTarget, object pArg)
        {
            if (m == null || pTarget == null) return 0;
            try { object r = m.Invoke(pTarget, new object[] { pArg }); return r == null ? 0 : Convert.ToInt32(r); } catch (Exception) { return 0; }
        }

        private static bool SafeBool(MethodInfo m, object pTarget, object pArg)
        {
            if (m == null || pTarget == null) return false;
            try { object r = m.Invoke(pTarget, new object[] { pArg }); return r is bool && (bool)r; } catch (Exception) { return false; }
        }

        /// <summary>会话/读档切换时清掉（类型句柄可留，解析状态重置即可）。</summary>
        internal static void Reset()
        {
            _resolved = false;
            _nextRetryAt = 0f;
            _diag = "未探测";
        }
    }
}

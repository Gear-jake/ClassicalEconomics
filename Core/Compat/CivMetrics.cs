using System;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-05 · 兼容 W-B】Civilizations（Agriche 0.0.4 / Workshop 3824063532）**只读**数据桥。
    ///
    /// ## 为什么需要它
    /// Civilizations 把「时代演化 / 政体阶段 / 稳定度 / 货币」全存在**它自己的** per-kingdom 存档键里
    /// （civ_era_* / civ_stab / civ_stage / civ_cur_*），原版 Kingdom 上一个字段都没有。
    /// 我们的面板/HUD 想显示「这个国家走到哪个时代、稳不稳、货币贬没贬」，只能读它的读数。
    ///
    /// ## 已核实契约（对方源码 Code/*.cs，全部类型 internal ⇒ 只能反射）
    /// · Civilizations.Research：Era(Kingdom)→int、Has(Kingdom,string)→bool、HasFeature(Kingdom,string)→bool、
    ///   HasUnlock(Kingdom,string)→bool、Level(Kingdom,string)→int、Progress(Kingdom)→float、Cap(Kingdom)→int
    /// · Civilizations.Politics：Stability(Kingdom)→float（0.02..0.98，无数据 0.6）、
    ///   Stage(Kingdom)→string（tribe/village/town/city_state/kingdom/empire/nation）、StageIndex(Kingdom)→int
    /// · Civilizations.Currency：Has(Kingdom)→bool、Rate(Kingdom)→float、Inflation(Kingdom)→float、
    ///   Name(Kingdom)→string、Symbol(Kingdom)→string
    /// · Civilizations.Db：EraName(int)→string（本地化时代名；注意它内部对未加载的 Eras 表会越界，
    ///   所以这里必须整体包 try）
    /// · Civilizations.Txt：T(string)→string（政体阶段本地化键是 civ_stage_&lt;stage&gt;）
    ///
    /// ## 纪律
    /// · 只读：不调它任何写入口（Learn/SetRoute/AddStability/Create 一律不碰）。
    /// · 已知的「看起来在写」：Research.Era/State 内部会把自己的惰性缓存回写 civ_era_floor，
    ///   并在版本不匹配时跑 Legacy.RebuildTechs —— 那是它自己读路径的语义（它的 UI 也这么读），
    ///   不是我们在改它的账本。
    /// · 唯一带小分配的是 Has 的未命中分支（它自己的 HasFeature 里会拼 "feat:"+id）；
    ///   EraOf/StabilityOf/Line 的取数路径不额外分配。
    /// · 不 Assembly.Load、不 Type.GetType("Civilizations…")：只遍历已加载程序集按**全名**找类型。
    /// · 成员句柄缓存成**委托**（Delegate.CreateDelegate），命中路径**零分配**；
    ///   委托建不出来才退回缓存的 MethodInfo.Invoke（复用参数缓冲，仅异常路径）。
    /// · 每项独立 try，**永不抛**：取不到返回安全值 —— EraOf→-1、Has→false、StabilityOf→-1。
    /// · 解析失败 2 秒后重试（它的程序集可能晚于我们加载）。
    /// </summary>
    internal static class CivMetrics
    {
        private const BindingFlags SF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const float RetrySeconds = 2f;

        private const string TResearch = "Civilizations.Research";
        private const string TPolitics = "Civilizations.Politics";
        private const string TCurrency = "Civilizations.Currency";
        private const string TDb = "Civilizations.Db";
        private const string TTxt = "Civilizations.Txt";

        private static bool _resolved;
        private static float _nextRetryAt;
        private static int _count;
        private static string _items = "";
        private static string _diag = "未探测";
        private static bool _okLogged;
        private static bool _failLogged;

        // 类型
        private static Type _tResearch, _tPolitics, _tCurrency, _tDb, _tTxt;

        // 委托（命中即零分配）
        private static Func<Kingdom, int> _fEra;
        private static Func<int, string> _fEraName;
        private static Func<Kingdom, string, bool> _fHas;
        private static Func<Kingdom, string, bool> _fHasFeature;
        private static Func<Kingdom, float> _fStability;
        private static Func<Kingdom, string> _fStage;
        private static Func<Kingdom, bool> _fCurHas;
        private static Func<Kingdom, float> _fCurRate;
        private static Func<Kingdom, float> _fCurInfl;
        private static Func<Kingdom, string> _fCurName;
        private static Func<string, string> _fTxt;

        // 兜底：同一批成员缓存 MethodInfo
        private static MethodInfo _mEra, _mEraName, _mHas, _mHasFeature, _mStability, _mStage;
        private static MethodInfo _mCurHas, _mCurRate, _mCurInfl, _mCurName, _mTxt;

        // 复用参数缓冲（兜底路径用；调用后立刻置空，不长期持有 Kingdom 引用）
        private static readonly object[] _arg1 = new object[1];
        private static readonly object[] _arg2 = new object[2];
        private static readonly StringBuilder _sb = new StringBuilder(96);

        // 阶段/时代名是低频变化量：按上一次的值缓存，避免每帧拼 "civ_stage_" + id
        private static string _cachedStageId = "";
        private static string _cachedStageName = "";
        private static int _cachedEra = -2;
        private static string _cachedEraName = "";

        // ───────────────────────── 对外只读面 ─────────────────────────

        /// <summary>Civilizations 是否在场（判据复用 ModFlags，不另扫程序集）。</summary>
        internal static bool Present
        {
            get { try { return ModFlags.Civilizations; } catch (Exception) { return false; } }
        }

        /// <summary>该国时代阶段序号（它的 Research.Era）；**-1 = 取不到**，不当 0 冒充「石器时代」。</summary>
        internal static int EraOf(Kingdom pKingdom)
        {
            if (pKingdom == null) return -1;
            Resolve();
            try
            {
                if (_fEra != null) return _fEra(pKingdom);
                if (_mEra != null) return InvokeInt1(_mEra, pKingdom, -1);
            }
            catch (Exception) { }
            return -1;
        }

        /// <summary>该国是否已解锁某科技 id（也接受特性 id，走它的 HasFeature）。取不到一律 false。</summary>
        internal static bool Has(Kingdom pKingdom, string pId)
        {
            if (pKingdom == null || string.IsNullOrEmpty(pId)) return false;
            Resolve();
            if (_fHas != null)
            {
                try { if (_fHas(pKingdom, pId)) return true; } catch (Exception) { }
            }
            else if (_mHas != null)
            {
                try { if (InvokeBool2(_mHas, pKingdom, pId)) return true; } catch (Exception) { }
            }
            if (_fHasFeature != null)
            {
                try { return _fHasFeature(pKingdom, pId); } catch (Exception) { }
            }
            else if (_mHasFeature != null)
            {
                try { return InvokeBool2(_mHasFeature, pKingdom, pId); } catch (Exception) { }
            }
            return false;
        }

        /// <summary>该国稳定度 0..1（它的 Politics.Stability）；**-1 = 取不到**（面板据此显示「—」）。</summary>
        internal static float StabilityOf(Kingdom pKingdom)
        {
            if (pKingdom == null) return -1f;
            Resolve();
            try
            {
                if (_fStability != null) return _fStability(pKingdom);
                if (_mStability != null) return InvokeFloat1(_mStability, pKingdom, -1f);
            }
            catch (Exception) { }
            return -1f;
        }

        /// <summary>一行摘要：<c>青铜时代 · 稳定 62% · 王国 · 货币 里拉 通胀 3.2%</c>（面板/HUD 直接用）。</summary>
        internal static string Line(Kingdom pKingdom)
        {
            if (pKingdom == null) return "—";
            Resolve();
            if (_count == 0) return Present ? "Civ 桥未接入" : "—";
            try
            {
                _sb.Length = 0;
                int era = EraOf(pKingdom);
                _sb.Append(era >= 0 ? EraNameOf(era) : "时代?");
                float stab = StabilityOf(pKingdom);
                if (stab >= 0f)
                {
                    _sb.Append(" · 稳定 ").Append((int)(stab * 100f + 0.5f)).Append('%');
                }
                string stage = StageNameOf(pKingdom);
                if (!string.IsNullOrEmpty(stage)) _sb.Append(" · ").Append(stage);
                AppendCurrency(pKingdom);
                return _sb.ToString();
            }
            catch (Exception) { return "—"; }
        }

        // ───────────────────────── 解析（一次，失败 2 秒重试） ─────────────────────────

        private static void Resolve()
        {
            if (_resolved) return;
            try
            {
                if (_nextRetryAt > 0f && Time.realtimeSinceStartup < _nextRetryAt) return;
                ResolveCore();
            }
            catch (Exception e)
            {
                _diag = "解析异常：" + e.GetType().Name;
                _count = 0;
            }
            _resolved = _count > 0;
            if (!_resolved)
            {
                try { _nextRetryAt = Time.realtimeSinceStartup + RetrySeconds; }
                catch (Exception) { _nextRetryAt = 0f; }
            }
            InstallLog();
        }

        private static void ResolveCore()
        {
            _tResearch = FindType(TResearch);
            _tPolitics = FindType(TPolitics);
            _tCurrency = FindType(TCurrency);
            _tDb = FindType(TDb);
            _tTxt = FindType(TTxt);

            _mEra = M(_tResearch, "Era", typeof(Kingdom));
            _fEra = Bind<Func<Kingdom, int>>(_mEra);
            _mEraName = M(_tDb, "EraName", typeof(int));
            _fEraName = Bind<Func<int, string>>(_mEraName);
            _mHas = M(_tResearch, "Has", typeof(Kingdom), typeof(string));
            _fHas = Bind<Func<Kingdom, string, bool>>(_mHas);
            _mHasFeature = M(_tResearch, "HasFeature", typeof(Kingdom), typeof(string));
            _fHasFeature = Bind<Func<Kingdom, string, bool>>(_mHasFeature);
            _mStability = M(_tPolitics, "Stability", typeof(Kingdom));
            _fStability = Bind<Func<Kingdom, float>>(_mStability);
            _mStage = M(_tPolitics, "Stage", typeof(Kingdom));
            _fStage = Bind<Func<Kingdom, string>>(_mStage);
            _mCurHas = M(_tCurrency, "Has", typeof(Kingdom));
            _fCurHas = Bind<Func<Kingdom, bool>>(_mCurHas);
            _mCurRate = M(_tCurrency, "Rate", typeof(Kingdom));
            _fCurRate = Bind<Func<Kingdom, float>>(_mCurRate);
            _mCurInfl = M(_tCurrency, "Inflation", typeof(Kingdom));
            _fCurInfl = Bind<Func<Kingdom, float>>(_mCurInfl);
            _mCurName = M(_tCurrency, "Name", typeof(Kingdom));
            _fCurName = Bind<Func<Kingdom, string>>(_mCurName);
            _mTxt = M(_tTxt, "T", typeof(string));
            _fTxt = Bind<Func<string, string>>(_mTxt);

            int n = 0;
            var names = new StringBuilder(72);
            if (Ok(_fEra, _mEra)) AddItem(names, "时代", ref n);
            if (Ok(_fEraName, _mEraName)) AddItem(names, "时代名", ref n);
            if (Ok(_fHas, _mHas)) AddItem(names, "科技", ref n);
            if (Ok(_fHasFeature, _mHasFeature)) AddItem(names, "特性", ref n);
            if (Ok(_fStability, _mStability)) AddItem(names, "稳定度", ref n);
            if (Ok(_fStage, _mStage)) AddItem(names, "政体", ref n);
            if (Ok(_fCurHas, _mCurHas)) AddItem(names, "货币", ref n);
            if (Ok(_fCurRate, _mCurRate)) AddItem(names, "汇率", ref n);
            if (Ok(_fCurInfl, _mCurInfl)) AddItem(names, "通胀", ref n);
            if (Ok(_fCurName, _mCurName)) AddItem(names, "货币名", ref n);

            _count = n;
            _items = names.ToString();
            _diag = "Research=" + (_tResearch != null ? "有" : "缺")
                  + " Politics=" + (_tPolitics != null ? "有" : "缺")
                  + " Currency=" + (_tCurrency != null ? "有" : "缺")
                  + " Db=" + (_tDb != null ? "有" : "缺");
        }

        /// <summary>先按签名取 MethodInfo，再尝试绑成强类型委托（零分配）；签名对不上就留 null。</summary>
        private static T Bind<T>(MethodInfo pMethod) where T : class
        {
            if (pMethod == null) return null;
            try { return Delegate.CreateDelegate(typeof(T), pMethod) as T; }
            catch (Exception) { return null; }
        }

        private static bool Ok<T>(T pDelegate, MethodInfo pMethod) where T : class
        {
            return pDelegate != null || pMethod != null;
        }

        private static void AddItem(StringBuilder pNames, string pName, ref int pCount)
        {
            if (pCount > 0) pNames.Append('、');
            pNames.Append(pName);
            pCount++;
        }

        private static Type FindType(string pFullName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly asm = asms[i];
                    if (asm == null) continue;
                    try
                    {
                        if (asm.IsDynamic) continue;
                        Type t = asm.GetType(pFullName, false);
                        if (t != null) return t;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return null;
        }

        private static MethodInfo M(Type pType, string pName, params Type[] pSignature)
        {
            if (pType == null) return null;
            try { return pType.GetMethod(pName, SF, null, pSignature, null); }
            catch (Exception) { return null; }
        }

        // ───────────────────────── 兜底调用（只在委托缺失时走） ─────────────────────────

        private static int InvokeInt1(MethodInfo pMethod, Kingdom pKingdom, int pDefault)
        {
            try
            {
                _arg1[0] = pKingdom;
                object v = pMethod.Invoke(null, _arg1);
                return v is int ? (int)v : pDefault;
            }
            finally { _arg1[0] = null; }
        }

        private static float InvokeFloat1(MethodInfo pMethod, Kingdom pKingdom, float pDefault)
        {
            try
            {
                _arg1[0] = pKingdom;
                object v = pMethod.Invoke(null, _arg1);
                return v is float ? (float)v : pDefault;
            }
            finally { _arg1[0] = null; }
        }

        private static string InvokeStr1(MethodInfo pMethod, Kingdom pKingdom)
        {
            try
            {
                _arg1[0] = pKingdom;
                object v = pMethod.Invoke(null, _arg1);
                return v as string;
            }
            finally { _arg1[0] = null; }
        }

        private static bool InvokeBool1(MethodInfo pMethod, Kingdom pKingdom)
        {
            try
            {
                _arg1[0] = pKingdom;
                object v = pMethod.Invoke(null, _arg1);
                return v is bool && (bool)v;
            }
            finally { _arg1[0] = null; }
        }

        private static bool InvokeBool2(MethodInfo pMethod, Kingdom pKingdom, string pId)
        {
            try
            {
                _arg2[0] = pKingdom;
                _arg2[1] = pId;
                object v = pMethod.Invoke(null, _arg2);
                return v is bool && (bool)v;
            }
            finally { _arg2[0] = null; _arg2[1] = null; }
        }

        // ───────────────────────── 显示辅助（都走缓存，不每帧拼字符串） ─────────────────────────

        private static string EraNameOf(int pEra)
        {
            if (pEra == _cachedEra) return _cachedEraName;
            string name = null;
            try
            {
                if (_fEraName != null) name = _fEraName(pEra);
                else if (_mEraName != null)
                {
                    _arg1[0] = pEra;
                    object v = _mEraName.Invoke(null, _arg1);
                    _arg1[0] = null;
                    name = v as string;
                }
            }
            catch (Exception) { name = null; }
            // 取不到就返回临时兜底值，**不写缓存** —— 等它自己的 D 表/本地化就绪后下次再问
            if (string.IsNullOrEmpty(name)) return "时代" + pEra;
            _cachedEra = pEra;
            _cachedEraName = name;
            return name;
        }

        private static string StageOf(Kingdom pKingdom)
        {
            try
            {
                if (_fStage != null) return _fStage(pKingdom);
                if (_mStage != null) return InvokeStr1(_mStage, pKingdom);
            }
            catch (Exception) { }
            return null;
        }

        private static string StageNameOf(Kingdom pKingdom)
        {
            string id = StageOf(pKingdom);
            if (string.IsNullOrEmpty(id)) return "";
            if (id == _cachedStageId) return _cachedStageName;
            string name = null;
            try
            {
                string key = "civ_stage_" + id;
                if (_fTxt != null) name = _fTxt(key);
                else if (_mTxt != null)
                {
                    _arg1[0] = key;
                    object v = _mTxt.Invoke(null, _arg1);
                    _arg1[0] = null;
                    name = v as string;
                }
            }
            catch (Exception) { name = null; }
            // Txt.T 缺键时原样返回 key，别把 civ_stage_xxx 显示给玩家
            if (string.IsNullOrEmpty(name) || name.StartsWith("civ_stage_", StringComparison.Ordinal)) name = id;
            _cachedStageId = id;
            _cachedStageName = name;
            return name;
        }

        private static void AppendCurrency(Kingdom pKingdom)
        {
            bool has = false;
            try
            {
                if (_fCurHas != null) has = _fCurHas(pKingdom);
                else if (_mCurHas != null) has = InvokeBool1(_mCurHas, pKingdom);
            }
            catch (Exception) { has = false; }
            if (!has) return;

            string name = null;
            try
            {
                if (_fCurName != null) name = _fCurName(pKingdom);
                else if (_mCurName != null) name = InvokeStr1(_mCurName, pKingdom);
            }
            catch (Exception) { name = null; }
            if (!string.IsNullOrEmpty(name)) _sb.Append(" · 货币 ").Append(name);

            float infl = 0f;
            try
            {
                if (_fCurInfl != null) infl = _fCurInfl(pKingdom);
                else if (_mCurInfl != null) infl = InvokeFloat1(_mCurInfl, pKingdom, 0f);
            }
            catch (Exception) { infl = 0f; }
            if (infl > 0.0005f)
            {
                _sb.Append(" 通胀 ").Append((((int)(infl * 1000f)) / 10f).ToString("0.0")).Append('%');
            }
        }

        // ───────────────────────── 安装期探针 / 日志 ─────────────────────────

        /// <summary>场景加载后探一次：Civ 在场就立刻打接入清单，不等第一个面板来取数。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallProbe()
        {
            ProbeNow();
        }

        /// <summary>
        /// 【2026-12-05 由 lead 补】显式探针入口：源码式模组加载很早，
        /// `[RuntimeInitializeOnLoadMethod]` 不保证被 Unity 调用（NML 编译出来的程序集不一定走那条路径），
        /// 所以由 EconomyModMain 启动时再显式调一次，避免数据桥静默不初始化。
        /// </summary>
        internal static void ProbeNow()
        {
            try { Resolve(); InstallLog(); } catch (System.Exception) { }
        }

        private static void InstallLog()
        {
            try
            {
                if (_count > 0)
                {
                    if (_okLogged) return;
                    _okLogged = true;
                    _failLogged = true;
                    Log("[Civ] 数据桥：已接入 " + _count + " 项（" + _items + "）");
                    return;
                }
                if (_failLogged) return;
                _failLogged = true;
                Log("[Civ] 数据桥：未接入（" + FailReason() + "）");
            }
            catch (Exception) { }
        }

        private static string FailReason()
        {
            if (!Present) return "Civilizations 不在场";
            if (_diag.StartsWith("解析异常", StringComparison.Ordinal)) return _diag;
            return "在场但类型/成员未对上（" + _diag + "）";
        }

        private static void Log(string pMessage)
        {
            // RuntimeLog.Init 幂等；万一探针比 OnModLoad 更早跑，这里先支起来，
            // 保证「已接入/未接入」这一行确实落进 runtime.log（实机验收只看这个文件）。
            try { RuntimeLog.Init(); } catch (Exception) { }
            try { RuntimeLog.Log(pMessage); } catch (Exception) { }
            try { Debug.Log(pMessage); } catch (Exception) { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using EconomyMod.Core.Compat;

namespace EconomyMod.Core.Nation
{
    /// <summary>
    /// 【2026-12-08 · 法令页兼容接口 · 数据层】当前法律到底由谁掌着。
    ///   · Ours        = 本模组 16 条律条（LawEngine，可颁布/废除，受槽位与互斥约束）
    ///   · Empirecraft = 帝盒 EMPIRECRAFT 的 WorldLawLibrary（它的世界法则，可切换）
    ///   · Diplomacy   = 外交大修的 Policies/Bill/Government（**只读展示**，改档在它自己窗口里）
    /// 优先级：帝盒 &gt; 外交大修 &gt; 本模组。任一兼容源在场但读不到 ⇒ 降级回本模组，绝不空页、绝不崩。
    ///
    /// 纪律（与 Core/Compat 同口径）：
    ///   · 第三方类型**只反射**，不 Assembly.Load、不写死它的类型名去 GetType 外部程序集；
    ///   · 每项独立 try/catch，读不到就是读不到，不抛给调用方；
    ///   · 对外唯一的写口：帝盒法则走它自己的 WorldLawAsset.toggle(bool)（等价玩家在法则页点一下）；
    ///     外交大修的 Toggle 一律返回 false（只读）。
    ///
    /// UI 只认 0..Count-1：NameOf / EffectOf / StateOf / IsActive / CanToggle / Toggle。
    /// </summary>
    internal enum LawSourceKind
    {
        Ours = 0,
        Empirecraft = 1,
        Diplomacy = 2,
    }

    /// <summary>一行法律。**界面不关心后面是谁**，只画这六个字段。</summary>
    internal struct LawRow
    {
        internal string Name;      // 已本地化
        internal string Effect;    // 已本地化：我们的 16 条是效果串；帝盒是它的描述（可能为空）；外交是所属页签
        internal string State;     // 已本地化：「开 / 关 / 第 2/3 档 / 在施行 / 未施行」
        internal bool Active;      // 在施行 / 开着 / 档位 &gt; 0
        internal bool CanToggle;   // false = 只读（外交大修、帝盒锁死的法则、读不到状态的行）
        internal Action Toggle;    // 便捷入口；等价 LawSource.Toggle(本行下标)
    }

    internal static class LawSource
    {
        private static readonly List<LawRow> _rows = new List<LawRow>();
        private static LawSourceKind _kind = LawSourceKind.Ours;
        private static bool _built;
        private static string _failNoteKey = string.Empty;
        private static string _diag = "未探测";

        // 帝盒法则库类型的缓存（找不到时 2 秒内不重扫；与 ModFlags 同口径）
        private static Type _ecLibType;
        private static float _ecLibNextAt;

        private const string EcLawLibraryFullName = "EmpireCraft.Scripts.GameLibrary.EmpireCraftWorldLawLibrary";
        private const string EcLawLibraryShortName = "EmpireCraftWorldLawLibrary";
        private const int EcLawCap = 48;

        // ───────────────────────── 对外只读面 ─────────────────────────

        /// <summary>当前法律来源（未 Refresh 过就懒建一次）。</summary>
        internal static LawSourceKind Current { get { Ensure(); return _kind; } }

        /// <summary>行数。UI 遍历 0..Count-1。</summary>
        internal static int Count { get { Ensure(); return _rows.Count; } }

        internal static string NameOf(int pIndex) { Ensure(); return FieldOf(pIndex, 0); }
        internal static string EffectOf(int pIndex) { Ensure(); return FieldOf(pIndex, 1); }
        internal static string StateOf(int pIndex) { Ensure(); return FieldOf(pIndex, 2); }

        internal static bool IsActive(int pIndex)
        {
            Ensure();
            if (pIndex < 0 || pIndex >= _rows.Count) return false;
            return _rows[pIndex].Active;
        }

        internal static bool CanToggle(int pIndex)
        {
            Ensure();
            if (pIndex < 0 || pIndex >= _rows.Count) return false;
            return _rows[pIndex].CanToggle;
        }

        /// <summary>切换一行（最好调用 TryToggle 以便把失败原因显示给玩家）。</summary>
        internal static void Toggle(int pIndex)
        {
            string k, a;
            if (TryToggle(pIndex, out k, out a)) return;
            if (!string.IsNullOrEmpty(k))
            {
                try { RuntimeLog.Error("[法律] 切换失败：" + k + (string.IsNullOrEmpty(a) ? string.Empty : "/" + a)); }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 切换一行。失败时 pFailKey 是**本地化键**（law_fail_gold / law_slots_full / law_conflict_fmt），
        /// pFailArg 是它的参数（互斥时 = 对方律条的 NameKey）。只读来源（外交大修）直接返回 false 且不给键。
        /// </summary>
        internal static bool TryToggle(int pIndex, out string pFailKey, out string pFailArg)
        {
            pFailKey = null;
            pFailArg = null;
            try
            {
                Ensure();
                if (pIndex < 0 || pIndex >= _rows.Count) return false;
                if (!_rows[pIndex].CanToggle) return false;

                if (_kind == LawSourceKind.Ours)
                {
                    LawEngine.Law law;
                    if (!IsOurs(pIndex, out law)) return false;
                    if (LawEngine.IsActive(law)) { LawEngine.Repeal(law); return true; }
                    string rk, ra;
                    if (!LawEngine.CanEnact(law, out rk, out ra)) { pFailKey = rk; pFailArg = ra; return false; }
                    if (LawEngine.Enact(law) != null) { pFailKey = "law_fail_gold"; return false; }
                    return true;
                }

                if (_kind == LawSourceKind.Empirecraft)
                {
                    Action act = _rows[pIndex].Toggle;
                    if (act == null) return false;
                    act();
                    return true;
                }

                return false;   // 外交大修：只读
            }
            catch (Exception e)
            {
                try { RuntimeLog.Error("[法律] 切换异常：" + e.GetType().Name); } catch (Exception) { }
                return false;
            }
        }

        /// <summary>本模组的行 → 回它的律条枚举（UI 想额外显示「花费/互斥/槽位」时用）；非本模组来源返回 false。</summary>
        internal static bool IsOurs(int pIndex, out LawEngine.Law pLaw)
        {
            pLaw = LawEngine.Law.Mercantilism;
            try
            {
                Ensure();
                if (_kind != LawSourceKind.Ours) return false;
                if (pIndex < 0 || pIndex >= _oursIndex.Count) return false;
                pLaw = _oursIndex[pIndex];
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>快照副本（**不要在遍历时改它**；要刷新走 Refresh）。</summary>
        internal static List<LawRow> List()
        {
            Ensure();
            return new List<LawRow>(_rows);
        }

        /// <summary>来源名 / 段落标题 / 说明 / 降级说明 —— 四把本地化键，UI 直接 L() 即可（都可能是空串）。</summary>
        internal static string SourceNameKey { get { return _kind == LawSourceKind.Empirecraft ? "law_src_ec" : (_kind == LawSourceKind.Diplomacy ? "law_src_duj" : "law_src_ours"); } }
        internal static string HeaderKey { get { return _kind == LawSourceKind.Empirecraft ? "law_ec_header" : (_kind == LawSourceKind.Diplomacy ? "law_duj_header" : "law_own_header"); } }
        internal static string NoteKey { get { return _kind == LawSourceKind.Empirecraft ? "law_ec_note" : (_kind == LawSourceKind.Diplomacy ? "law_duj_note" : string.Empty); } }
        internal static string FailNoteKey { get { return _failNoteKey; } }
        internal static string Diagnose() { return _diag; }

        // ───────────────────────── 建表 ─────────────────────────

        private static List<LawEngine.Law> _oursIndex = new List<LawEngine.Law>();

        private static void Ensure() { if (!_built) Refresh(); }

        /// <summary>重建快照（王国有变动/换了国家/切了来源都该调一次；幂等且不抛）。</summary>
        internal static void Refresh() { Refresh(ResolveKingdom()); }

        internal static void Refresh(Kingdom pKingdom)
        {
            try
            {
                _rows.Clear();
                _oursIndex.Clear();
                _failNoteKey = string.Empty;
                _kind = LawSourceKind.Ours;

                // ① 帝盒：它有自己的世界法则就整页交给它
                List<WorldLawAsset> ec = null;
                bool ecPresent = false;
                try { ecPresent = CompatMode.EcDetected; } catch (Exception) { ecPresent = false; }
                if (ecPresent)
                {
                    try { ec = EmpirecraftLaws(); } catch (Exception) { ec = null; }
                    if (ec != null && ec.Count > 0)
                    {
                        _kind = LawSourceKind.Empirecraft;
                        BuildEmpirecraft(ec);
                        _diag = "帝盒法则 " + _rows.Count + " 条";
                        _built = true;
                        return;
                    }
                    _failNoteKey = "law_src_ec_fail";
                }

                // ② 外交大修：它管法律与政体，我们只列它的政策档位（只读）
                bool dujPresent = false;
                try { dujPresent = CompatMode.DujDetected; } catch (Exception) { dujPresent = false; }
                if (dujPresent)
                {
                    var rows = new List<DujMetrics.PolicyRow>();
                    string err = null;
                    bool ok = false;
                    try { ok = DujMetrics.TryPolicies(pKingdom, rows, out err); }
                    catch (Exception) { ok = false; err = "exception"; }
                    if (ok && rows.Count > 0)
                    {
                        _kind = LawSourceKind.Diplomacy;
                        BuildDiplomacy(rows);
                        _failNoteKey = string.Empty;   // 外交大修接住了 ⇒ 帝盒那条降级说明不该再挂着
                        _diag = "外交大修政策 " + _rows.Count + " 条";
                        _built = true;
                        return;
                    }
                    _failNoteKey = "law_src_duj_fail";
                    _diag = "外交大修政策读不到：" + (err == null ? "空" : err);
                }

                // ③ 都不在（或都读不到）⇒ 本模组 16 条
                _kind = LawSourceKind.Ours;
                BuildOurs();
                _diag = "本模组律条 " + _rows.Count + " 条";
                _built = true;
            }
            catch (Exception e)
            {
                // 兜底：连建表都炸了，至少给回本模组 16 条
                try
                {
                    _rows.Clear();
                    _oursIndex.Clear();
                    _kind = LawSourceKind.Ours;
                    BuildOurs();
                    _diag = "建表异常 " + e.GetType().Name + "，已退回本模组";
                }
                catch (Exception) { }
                _built = true;
            }
        }

        private static void BuildOurs()
        {
            for (int c = 0; c < LawEngine.CategoryCount; c++)
            {
                LawEngine.Law[] laws = LawEngine.LawsByCategory[c];
                if (laws == null) continue;
                for (int i = 0; i < laws.Length; i++)
                {
                    LawEngine.Law law = laws[i];
                    bool on = LawEngine.IsActive(law);
                    var row = new LawRow();
                    row.Name = Text(LawEngine.NameKey(law));
                    row.Effect = Text(LawEngine.EffectKey(law));
                    row.State = Text(on ? "law_state_active" : "law_state_idle");
                    row.Active = on;
                    row.CanToggle = true;
                    int idx = _rows.Count;
                    row.Toggle = () => { Toggle(idx); };
                    _rows.Add(row);
                    _oursIndex.Add(law);
                }
            }
        }

        private static void BuildEmpirecraft(List<WorldLawAsset> pLaws)
        {
            for (int i = 0; i < pLaws.Count; i++)
            {
                WorldLawAsset law = pLaws[i];
                if (law == null) continue;
                bool on;
                bool known = EcState(law, out on);
                bool locked = false;
                try { locked = on && !law.can_turn_off; } catch (Exception) { locked = false; }

                var row = new LawRow();
                row.Name = EcName(law);
                row.Effect = EcDescription(law);
                row.State = known ? Text(on ? "law_ec_on" : "law_ec_off") : Text("law_ec_unknown");
                row.Active = known && on;
                row.CanToggle = known && !locked;
                WorldLawAsset asset = law;
                bool want = !on;
                row.Toggle = () => { EcToggle(asset, want); };
                _rows.Add(row);
            }
        }

        private static void BuildDiplomacy(List<DujMetrics.PolicyRow> pRows)
        {
            for (int tab = 0; tab < 3; tab++)
            {
                for (int i = 0; i < pRows.Count; i++)
                {
                    DujMetrics.PolicyRow p = pRows[i];
                    if (p.Tab != tab) continue;
                    int tier = p.Current;
                    if (tier < 0) tier = 0;
                    if (tier > p.Count - 1) tier = p.Count - 1;
                    string nm = (p.Options != null && tier >= 0 && tier < p.Options.Length)
                        ? Text(p.Options[tier]) : Text("law_duj_none");
                    var row = new LawRow();
                    row.Name = nm;
                    row.Effect = Text("law_duj_tab_" + tab);
                    row.State = p.Active ? TextF("law_duj_tier_fmt", tier + 1, p.Count) : Text("law_duj_inactive");
                    row.Active = p.Active;
                    row.CanToggle = false;   // 只读：改档在它的议会窗口里
                    row.Toggle = null;
                    _rows.Add(row);
                }
            }
        }

        // ───────────────────────── 帝盒反射 ─────────────────────────

        private static Type EcLibraryType()
        {
            try
            {
                if (_ecLibType != null) return _ecLibType;
                float now = UnityEngine.Time.unscaledTime;
                if (now < _ecLibNextAt) return null;
                _ecLibNextAt = now + 2f;
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Type t = null;
                    try { t = asms[i].GetType(EcLawLibraryFullName, false); } catch (Exception) { }
                    if (t != null) { _ecLibType = t; return t; }
                }
                for (int i = 0; i < asms.Length; i++)
                {
                    Type[] ts = null;
                    try { ts = asms[i].GetTypes(); } catch (Exception) { continue; }
                    if (ts == null) continue;
                    for (int k = 0; k < ts.Length; k++)
                    {
                        Type t = ts[k];
                        if (t == null || t.Name != EcLawLibraryShortName) continue;
                        _ecLibType = t;
                        return t;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>枚举帝盒法则库的静态法则字段（空表 = 读不到）。按显示名排序，两次进页面顺序一致。</summary>
        private static List<WorldLawAsset> EmpirecraftLaws()
        {
            var list = new List<WorldLawAsset>();
            try
            {
                Type lib = EcLibraryType();
                if (lib == null) return list;
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy;
                FieldInfo[] fs = lib.GetFields(flags);
                for (int i = 0; i < fs.Length && list.Count < EcLawCap; i++)
                {
                    FieldInfo f = fs[i];
                    if (f == null) continue;
                    bool looksLaw = false;
                    try { looksLaw = typeof(WorldLawAsset).IsAssignableFrom(f.FieldType); } catch (Exception) { looksLaw = false; }
                    if (!looksLaw)
                    {
                        // 有的版本把法则字段声明成基类/接口，退一步按名字认（避免整块读空）
                        try { looksLaw = f.Name != null && f.Name.IndexOf("law", StringComparison.OrdinalIgnoreCase) >= 0; }
                        catch (Exception) { looksLaw = false; }
                    }
                    if (!looksLaw) continue;
                    object v = null;
                    try { v = f.GetValue(null); } catch (Exception) { continue; }
                    var law = v as WorldLawAsset;
                    if (law != null) list.Add(law);
                }
            }
            catch (Exception) { }
            try { list.Sort((a, b) => string.CompareOrdinal(EcName(a), EcName(b))); } catch (Exception) { }
            return list;
        }

        private static string EcName(WorldLawAsset pLaw)
        {
            try
            {
                string n = pLaw.getTranslatedName();
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch (Exception) { }
            try { if (!string.IsNullOrEmpty(pLaw.id)) return pLaw.id; } catch (Exception) { }
            return Text("law_ec_unnamed");
        }

        private static string EcDescription(WorldLawAsset pLaw)
        {
            try
            {
                string d = pLaw.getTranslatedDescription();
                if (!string.IsNullOrEmpty(d)) return d;
            }
            catch (Exception) { }
            return string.Empty;
        }

        /// <summary>
        /// 帝盒法则开/关：先 isEnabledRaw()（直查 World.world.world_laws.dict，不吃 _cached_enabled 的陈旧值），
        /// 世界未建立/选项字典缺这条时它抛异常 ⇒ 退 isEnabled()（纯读缓存，不抛）。
        /// </summary>
        private static bool EcState(WorldLawAsset pLaw, out bool pOn)
        {
            pOn = false;
            if (pLaw == null) return false;
            try { pOn = pLaw.isEnabledRaw(); return true; } catch (Exception) { }
            try { pOn = pLaw.isEnabled(); return true; } catch (Exception) { }
            return false;
        }

        /// <summary>切一条帝盒法则（唯一写入口；失败只打一行日志）。</summary>
        private static void EcToggle(WorldLawAsset pLaw, bool pWant)
        {
            try
            {
                if (pLaw == null) return;
                pLaw.toggle(pWant);
                RuntimeLog.Log("[法律] 帝盒法则切换：" + EcName(pLaw) + " -> " + (pWant ? "开" : "关"));
            }
            catch (Exception e)
            {
                try { RuntimeLog.Error("[法律] 帝盒法则切换失败：" + e.GetType().Name); } catch (Exception) { }
            }
        }

        // ───────────────────────── 杂项 ─────────────────────────

        private static Kingdom ResolveKingdom()
        {
            try
            {
                long id = NationEngine.NationKingdomId;
                if (id == 0L) return null;
                var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (list == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    Kingdom k = list[i];
                    if (k != null && k.id == id) return k;
                }
            }
            catch (Exception) { }
            return null;
        }

        private static string FieldOf(int pIndex, int pWhich)
        {
            try
            {
                if (pIndex < 0 || pIndex >= _rows.Count) return string.Empty;
                LawRow r = _rows[pIndex];
                if (pWhich == 0) return r.Name == null ? string.Empty : r.Name;
                if (pWhich == 1) return r.Effect == null ? string.Empty : r.Effect;
                return r.State == null ? string.Empty : r.State;
            }
            catch (Exception) { return string.Empty; }
        }

        private static string Text(string pKey)
        {
            try { return Services.LocalizationService.Get(pKey); } catch (Exception) { return pKey; }
        }

        private static string TextF(string pKey, params object[] pArgs)
        {
            try { return string.Format(Text(pKey), pArgs); } catch (Exception) { return pKey; }
        }
    }
}

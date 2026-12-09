using System;
using System.Collections.Generic;
using System.Reflection;
using EconomyMod.Core.Compat;

namespace EconomyMod.Core.Nation
{
    /// <summary>
    /// 【2026-12-09 · 法令页兼容接口 · 数据层】当前法律到底由谁掌着。
    ///   · Ours        = 本模组 16 条律条（LawEngine，可颁布/废除，受槽位与互斥约束）
    ///   · Empirecraft = 帝盒 EMPIRECRAFT 里**这个国家自己的法**：帝国的宪法条款 + 已施行制度（只读）
    ///   · Diplomacy   = 外交大修的政策/法案/政体（**只读展示**，改档在它自己窗口里）
    /// 优先级：帝盒 &gt; 外交大修 &gt; 本模组。任一兼容源在场但读不到 ⇒ 降级到一行只读占位，绝不空页、绝不崩。
    ///
    /// 【2026-12-09 纠正】以前这里读的是 EmpireCraftWorldLawLibrary 的静态 *WorldLawAsset（二十人 / 五十人 /
    /// 允许后宫 / 允许社交 / 允许骷髅 / 先收法理 …），那是帝盒的**世界法则**——全局设置，不是任何一国的法。
    /// 用户原话：「这是世界法则，不要显示这个啊，要显示国家法律啊，帝盒接手的那个地方，你要显示的是帝盒
    /// **单个国家**的法律啊」。
    /// 现在整段改读**宪法**（Scripts/Data/ConstitutionData.cs 的 ConstitutionClauses：国体 / 权力中心 / 元首产生 /
    /// 选举权 / 政党制度 / 央地关系 / 经济 / 政教 / 紧急状态 / 修宪 / 意识形态强度 / 言论 / 民族 / 文官 / 耕地 /
    /// 粮食 / 任期 …）与**已施行制度**（CultureInstitutionState.enacted_node_ids）。宪法挂在帝盒自己的 Empire 上，
    /// 不是原版 Kingdom，所以先走 Kingdom → Empire（帝盒扩展方法 GetEmpire / GetTakenAllianceEmpire）。
    ///
    /// 纪律（与 Core/Compat 同口径）：
    ///   · 帝盒类型**只反射**，不 Assembly.Load、不写死它的类型名去 GetType 外部程序集；
    ///   · 每项独立 try/catch，读不到就是读不到，不抛给调用方；
    ///   · 对外**零写口**：宪法是别人的法，本页只展示（CanToggle 恒 false，Toggle 空实现）。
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
        internal string Effect;    // 已本地化：我们的 16 条是效果串；帝盒宪法是**条款现值**（制度行是「已施行」）；外交是所属页签
        internal string State;     // 已本地化：「开 / 关 / 第 2/3 档 / 在施行 / 未施行」
        internal bool Active;      // 在施行 / 开着 / 档位 &gt; 0
        internal bool CanToggle;   // false = 只读（外交大修的政策、帝盒的宪法与制度、读不到的行——别人家的法我们不改）
        internal Action Toggle;    // 便捷入口；等价 LawSource.Toggle(本行下标)
    }

    internal static class LawSource
    {
        private static readonly List<LawRow> _rows = new List<LawRow>();
        private static LawSourceKind _kind = LawSourceKind.Ours;
        private static bool _built;
        private static string _failNoteKey = string.Empty;
        private static string _diag = "未探测";

        // 帝盒宪法接口的缓存：类型/方法都只解析一次，失败的类型 2 秒内不重扫（与 ModFlags 同口径）
        private static readonly EcProbe _ecConProbe = new EcProbe();        // …GeneralSystems.ConstitutionSystem
        private static readonly EcProbe _ecCultureSvcProbe = new EcProbe(); // …GeneralSystems.CultureService（只取文化 id）
        private static readonly EcProbe _ecInstProbe = new EcProbe();       // …GeneralSystems.InstitutionSystem
        private static readonly EcProbe _ecRegistryProbe = new EcProbe();   // …GeneralSystems.InstitutionDefinitionRegistry
        private static readonly EcProbe _ecKingdomProbe = new EcProbe();    // …GameClassExtensions.KingdomExtension
        private static readonly EcBinding _ecGetClauses = new EcBinding();          // GetClauses(Empire) → ConstitutionClauses
        private static readonly EcBinding _ecValueText = new EcBinding();           // ValueText(row, value) → 本地化值
        private static readonly EcBinding _ecGetPrimaryCulture = new EcBinding();   // GetPrimaryCulture(Empire) → 文化 id
        private static readonly EcBinding _ecEmpireCulture = new EcBinding();       // CultureService.GetEmpireDefaultCulture(Empire)
        private static readonly EcBinding _ecRegistryGet = new EcBinding();         // InstitutionDefinitionRegistry.Get(id)
        private static readonly EcBinding _ecGetEmpire = new EcBinding();           // Kingdom.GetEmpire()
        private static readonly EcBinding _ecGetTakenEmpire = new EcBinding();      // Kingdom.GetTakenAllianceEmpire()
        private static FieldInfo _ecEnactedField;      // CultureInstitutionState.enacted_node_ids
        private static FieldInfo _ecNodeNameKeyField;  // InstitutionNodeConfig.name_key
        private static bool _ecEnactedBound;
        private static bool _ecNodeNameKeyBound;
        private static FieldInfo _ecCultureStatesField; // InstitutionSystem._cultureStates（私有静态字典，只读直取）
        private static bool _ecStatesFieldBound;
        private static string[] _ecRowCache;           // ConstitutionSystem.EditableRows / ClauseNames

        private const string EcConstitutionFullName = "EmpireCraft.Scripts.GeneralSystems.ConstitutionSystem";
        private const string EcConstitutionShortName = "ConstitutionSystem";
        private const string EcCultureSvcFullName = "EmpireCraft.Scripts.GeneralSystems.CultureService";
        private const string EcCultureSvcShortName = "CultureService";
        private const string EcInstitutionFullName = "EmpireCraft.Scripts.GeneralSystems.InstitutionSystem";
        private const string EcInstitutionShortName = "InstitutionSystem";
        private const string EcRegistryFullName = "EmpireCraft.Scripts.GeneralSystems.InstitutionDefinitionRegistry";
        private const string EcRegistryShortName = "InstitutionDefinitionRegistry";
        private const string EcKingdomExtFullName = "EmpireCraft.Scripts.GameClassExtensions.KingdomExtension";
        private const string EcKingdomExtShortName = "KingdomExtension";
        private const int EcClauseCap = 40;        // 条款行上限（现在 19 行；留余量给帝盒以后加条款）
        private const int EcInstitutionCap = 36;   // 制度行上限（一页最多列这么多，更多去它的制度页看）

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

                // ① 帝盒：读**这个国家自己的法**（帝国的宪法条款 + 已施行制度），只读展示。
                //    读不到帝国/宪法 ⇒ 一行占位说明，**绝不退回世界法则**（那是全局设置，不是一国的法）。
                bool ecPresent = false;
                try { ecPresent = CompatMode.EcDetected; } catch (Exception) { ecPresent = false; }
                if (ecPresent)
                {
                    _kind = LawSourceKind.Empirecraft;
                    string why = null;
                    int added = 0;
                    try { added = BuildEcConstitution(pKingdom, out why); }
                    catch (Exception e) { added = 0; why = "exception:" + e.GetType().Name; }
                    if (added == 0) AddEcPlaceholder(why);
                    _diag = "帝盒宪法 " + _rows.Count + " 行" +
                            (string.IsNullOrEmpty(why) ? string.Empty : "（降级：" + why + "）");
                    _built = true;
                    return;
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
                        _failNoteKey = string.Empty;   // 外交大修接住了 ⇒ 不留任何降级说明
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

        // ───────────────────────── 帝盒宪法（该国之法，只读） ─────────────────────────

        /// <summary>
        /// 建帝盒宪法页的行：先宪法条款（条款名 ‖ 现值），再已施行制度。
        /// 返回 0 表示没建出任何行，pWhy 给降级原因（no-api / no-empire / no-constitution / empty）。
        /// **不写任何东西**：宪法是别人的法，本页只展示。
        /// </summary>
        private static int BuildEcConstitution(Kingdom pKingdom, out string pWhy)
        {
            pWhy = null;
            if (!EnsureEcConstitution()) { pWhy = "no-api"; return 0; }

            object empire = EcEmpireOf(pKingdom);
            if (empire == null) { pWhy = "no-empire"; return 0; }

            object clauses = null;
            try
            {
                MethodInfo m = EcMethod(_ecGetClauses, _ecConProbe.Cached, "GetClauses", 1, false);
                if (m == null) { pWhy = "no-api"; return 0; }
                clauses = m.Invoke(null, new object[] { empire });
            }
            catch (Exception) { clauses = null; }
            if (clauses == null) { pWhy = "no-constitution"; return 0; }

            int added = 0;
            List<string> rows = EcClauseRows();
            Type clauseType = clauses.GetType();
            for (int i = 0; i < rows.Count && added < EcClauseCap; i++)
            {
                string raw = EcClauseRaw(clauseType, clauses, rows[i]);
                if (string.IsNullOrEmpty(raw)) continue;
                var row = new LawRow();
                row.Name = EcClauseLabel(rows[i]);
                row.Effect = EcClauseValue(rows[i], raw);
                row.State = string.Empty;
                row.Active = true;
                row.CanToggle = false;      // 只展示：不在这里改别人的宪法
                row.Toggle = null;
                _rows.Add(row);
                added++;
            }
            added += BuildEcInstitutions(empire);
            if (added == 0) pWhy = "empty";
            return added;
        }

        /// <summary>读不到宪法时的一行占位（绝不退回世界法则，也绝不空页）。</summary>
        private static void AddEcPlaceholder(string pWhy)
        {
            bool api = !(pWhy == "no-empire" || pWhy == "no-constitution");
            var row = new LawRow();
            row.Name = Text(api ? "law_ec_no_api" : "law_ec_no_empire");
            row.Effect = string.Empty;
            row.State = Text(api ? "law_ec_no_api_hint" : "law_ec_no_hint");
            row.Active = false;
            row.CanToggle = false;
            row.Toggle = null;
            _rows.Add(row);
        }

        /// <summary>
        /// 条款行名：优先帝盒自己的 EditableRows（它宪法页的编辑顺序），退 ClauseNames，再退条款对象的字段顺序。
        /// 行名同时是本地化键后缀（constitution_clause_&lt;row&gt;）与它 ValueText 的入参。
        /// </summary>
        private static List<string> EcClauseRows()
        {
            var list = new List<string>();
            try
            {
                if (_ecRowCache == null)
                {
                    string[] arr = EcStaticStrings(_ecConProbe.Cached, "EditableRows");
                    if (arr == null || arr.Length == 0) arr = EcStaticStrings(_ecConProbe.Cached, "ClauseNames");
                    _ecRowCache = arr;
                }
                if (_ecRowCache != null)
                {
                    for (int i = 0; i < _ecRowCache.Length && list.Count < EcClauseCap; i++)
                    {
                        string row = _ecRowCache[i];
                        if (string.IsNullOrEmpty(row) || list.Contains(row)) continue;
                        list.Add(row);
                    }
                }
                if (list.Count > 0) return list;
                Type ct = EcClausesType();
                if (ct == null) return list;
                FieldInfo[] fs = ct.GetFields(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < fs.Length && list.Count < EcClauseCap; i++)
                {
                    if (fs[i] == null || fs[i].FieldType == typeof(bool)) continue;   // term_rescaled 只是记账用
                    list.Add(fs[i].Name);
                }
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>一条条款的存档值：枚举取名字，其余取 InvariantCulture 字符串（任期/连任是数字）。</summary>
        private static string EcClauseRaw(Type pClauseType, object pClauses, string pRow)
        {
            try
            {
                FieldInfo f = pClauseType.GetField(pRow, BindingFlags.Public | BindingFlags.Instance);
                if (f == null) return null;
                object v = f.GetValue(pClauses);
                if (v == null) return null;
                if (f.FieldType.IsEnum) return v.ToString();
                return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception) { return null; }
        }

        /// <summary>条款名：复用帝盒 Locales 的 constitution_clause_&lt;row&gt;；没有这个键就直接显示字段名，不瞎译。</summary>
        private static string EcClauseLabel(string pRow)
        {
            string s = EcText("constitution_clause_" + pRow);
            return string.IsNullOrEmpty(s) ? pRow : s;
        }

        /// <summary>
        /// 条款现值：① 帝盒的 constitution_&lt;row&gt;_&lt;值&gt; 文案；② 帝盒自己的 ValueText（任期/国体理念由它自己格式化）；
        /// ③ 都读不到 ⇒ 原始英文枚举名（Republic），宁可看英文也不瞎译。
        /// </summary>
        private static string EcClauseValue(string pRow, string pRaw)
        {
            string key = "constitution_" + pRow + "_" + pRaw;
            string direct = EcText(key);
            if (!string.IsNullOrEmpty(direct)) return direct;
            string viaApi = EcValueText(pRow, pRaw);
            if (!string.IsNullOrEmpty(viaApi) && viaApi != key) return viaApi;
            return pRaw;
        }

        /// <summary>
        /// 已在施行的制度也列在宪法后面（帝盒的制度按文化共享，帝国按主导文化取）。
        /// 读不到就**显示一行「制度数据不可读」**，绝不为了凑数据去建 state（见 EcInstitutionStateReadOnly）。
        /// </summary>
        private static int BuildEcInstitutions(object pEmpire)
        {
            object state = EcInstitutionStateReadOnly(pEmpire);
            if (state == null) return AddEcInstitutionsUnreadable();   // 读不到就明说，不建 state

            var names = new List<string>();
            try
            {
                FieldInfo f = EcEnactedField(state.GetType());
                if (f == null) return AddEcInstitutionsUnreadable();
                System.Collections.IEnumerable ids = f.GetValue(state) as System.Collections.IEnumerable;
                if (ids == null) return AddEcInstitutionsUnreadable();
                foreach (object o in ids)
                {
                    if (names.Count >= EcInstitutionCap) break;
                    string id = o as string;
                    if (string.IsNullOrEmpty(id)) continue;
                    string name = EcInstitutionName(id);
                    if (string.IsNullOrEmpty(name) || names.Contains(name)) continue;
                    names.Add(name);
                }
            }
            catch (Exception) { return AddEcInstitutionsUnreadable(); }

            try { names.Sort(StringComparer.Ordinal); } catch (Exception) { }   // 两次进页面顺序一致
            int added = 0;
            for (int i = 0; i < names.Count; i++)
            {
                var row = new LawRow();
                row.Name = names[i];
                row.Effect = Text("law_ec_inst_on");
                row.State = string.Empty;
                row.Active = true;
                row.CanToggle = false;
                row.Toggle = null;
                _rows.Add(row);
                added++;
            }
            return added;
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

        // ───────────────────────── 帝盒反射（版本会变，全部 try/catch） ─────────────────────────

        /// <summary>类型探测缓存：找到就一直用；找不到在 NextAt 之前不再扫程序集。</summary>
        private sealed class EcProbe
        {
            internal Type Cached;
            internal float NextAt;
        }

        /// <summary>静态方法绑定缓存：绑过一次就不再 GetMethods（没找到也算绑过，免得每帧重扫）。</summary>
        private sealed class EcBinding
        {
            internal MethodInfo Method;
            internal bool Bound;
        }

        /// <summary>按全名找类型，找不到再按短名扫一遍（帝盒换了命名空间也认得出）。</summary>
        private static Type EcType(EcProbe pProbe, string pFull, string pShort)
        {
            try
            {
                if (pProbe == null) return null;
                if (pProbe.Cached != null) return pProbe.Cached;
                float now = UnityEngine.Time.unscaledTime;
                if (now < pProbe.NextAt) return null;
                pProbe.NextAt = now + 2f;
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Type t = null;
                    try { t = asms[i].GetType(pFull, false); } catch (Exception) { }
                    if (t != null) { pProbe.Cached = t; return t; }
                }
                for (int i = 0; i < asms.Length; i++)
                {
                    Type[] ts = null;
                    try { ts = asms[i].GetTypes(); } catch (Exception) { continue; }
                    if (ts == null) continue;
                    for (int k = 0; k < ts.Length; k++)
                    {
                        Type t = ts[k];
                        if (t == null || t.Name != pShort) continue;
                        pProbe.Cached = t;
                        return t;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// 绑一个静态方法：按名字 + 参数个数认（帝盒加/改重载也不会绑错）；pPreferString 时只认首参为 string 的那个
        /// （InstitutionDefinitionRegistry.Get / ValueText 这类都有同参数个数的兄弟重载）。绑定只做一次。
        /// </summary>
        private static MethodInfo EcMethod(EcBinding pBinding, Type pType, string pName, int pArgs, bool pPreferString)
        {
            try
            {
                if (pBinding == null) return null;
                if (pBinding.Bound) return pBinding.Method;
                if (pType == null) return null;    // 类型还没解析出来：这次不绑，下次再试
                MethodInfo found = null;
                MethodInfo[] ms = pType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                for (int i = 0; i < ms.Length; i++)
                {
                    MethodInfo m = ms[i];
                    if (m == null || m.Name != pName) continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps == null || ps.Length != pArgs) continue;
                    if (pPreferString && pArgs > 0 && ps[0].ParameterType != typeof(string)) continue;
                    found = m;
                    break;
                }
                pBinding.Method = found;
                pBinding.Bound = true;
                return found;
            }
            catch (Exception) { return null; }
        }

        private static string[] EcStaticStrings(Type pType, string pField)
        {
            try
            {
                if (pType == null) return null;
                FieldInfo f = pType.GetField(pField, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                return f == null ? null : f.GetValue(null) as string[];
            }
            catch (Exception) { return null; }
        }

        private static Type EcClausesType()
        {
            try { return _ecGetClauses.Method == null ? null : _ecGetClauses.Method.ReturnType; }
            catch (Exception) { return null; }
        }

        /// <summary>帝盒宪法系统在不在、能不能拿条款（任一步不行就降级，绝不抛）。</summary>
        private static bool EnsureEcConstitution()
        {
            try
            {
                Type con = EcType(_ecConProbe, EcConstitutionFullName, EcConstitutionShortName);
                if (con == null) return false;
                return EcMethod(_ecGetClauses, con, "GetClauses", 1, false) != null;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// Kingdom → 帝盒 Empire：先看是不是帝国直辖成员（GetEmpire），再看是不是朝贡/藩属（GetTakenAllianceEmpire）。
        /// 宪法挂在 Empire 上、不是原版 Kingdom，这两步是整页的前提；都拿不到就当作「还没建国/成宪」。
        /// </summary>
        private static object EcEmpireOf(Kingdom pKingdom)
        {
            if (pKingdom == null) return null;
            object empire = EcKingdomExtension(_ecGetEmpire, "GetEmpire", pKingdom);
            if (empire != null) return empire;
            return EcKingdomExtension(_ecGetTakenEmpire, "GetTakenAllianceEmpire", pKingdom);
        }

        private static object EcKingdomExtension(EcBinding pBinding, string pName, Kingdom pKingdom)
        {
            try
            {
                if (!pBinding.Bound)
                {
                    Type ext = EcType(_ecKingdomProbe, EcKingdomExtFullName, EcKingdomExtShortName);
                    if (ext == null) return null;    // 类型还没解析出来：这次不绑，下次再试
                    MethodInfo found = null;
                    MethodInfo[] ms = ext.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    for (int i = 0; i < ms.Length; i++)
                    {
                        MethodInfo m = ms[i];
                        if (m == null || m.Name != pName) continue;
                        ParameterInfo[] ps = m.GetParameters();
                        if (ps == null || ps.Length != 1) continue;
                        found = m;
                        break;
                    }
                    pBinding.Method = found;
                    pBinding.Bound = true;
                }
                if (pBinding.Method == null) return null;
                return pBinding.Method.Invoke(null, new object[] { pKingdom });
            }
            catch (Exception) { return null; }
        }

        private static FieldInfo EcEnactedField(Type pStateType)
        {
            if (_ecEnactedBound) return _ecEnactedField;
            if (pStateType == null) return null;
            try { _ecEnactedField = pStateType.GetField("enacted_node_ids", BindingFlags.Public | BindingFlags.Instance); }
            catch (Exception) { _ecEnactedField = null; }
            _ecEnactedBound = true;
            return _ecEnactedField;
        }

        private static FieldInfo EcNodeNameKeyField(Type pNodeType)
        {
            if (_ecNodeNameKeyBound) return _ecNodeNameKeyField;
            if (pNodeType == null) return null;
            try { _ecNodeNameKeyField = pNodeType.GetField("name_key", BindingFlags.Public | BindingFlags.Instance); }
            catch (Exception) { _ecNodeNameKeyField = null; }
            _ecNodeNameKeyBound = true;
            return _ecNodeNameKeyField;
        }

        /// <summary>
        /// 只读取帝国主导文化**此刻已有**的制度态。拿不到返回 null（调用方显示「制度数据不可读」）。
        ///
        /// 【只读纪律】本页只读；**任何 GetOrCreate* 一律不许调用**——InstitutionSystem.GetOrCreateCultureState
        /// 会补根节点、做旧线折算，ConstitutionalEconomySystem.GetCultureConstitution 内部也是它；这些都是
        /// 写世界状态（进存档）的，玩家看一眼面板不该改动别人的世界。
        /// 纯读路径：① 文化 id 走 InstitutionSystem.GetPrimaryCulture(Empire)，退 CultureService.GetEmpireDefaultCulture(Empire)；
        ///           ② 反射直取 InstitutionSystem 的私有静态 _cultureStates 字典，只 Contains / 取索引，不插入。
        /// </summary>
        private static object EcInstitutionStateReadOnly(object pEmpire)
        {
            if (pEmpire == null) return null;
            try
            {
                Type inst = EcType(_ecInstProbe, EcInstitutionFullName, EcInstitutionShortName);
                if (inst == null) return null;
                string culture = EcPrimaryCulture(inst, pEmpire);
                if (string.IsNullOrEmpty(culture)) return null;
                System.Collections.IDictionary states = EcCultureStates(inst);
                if (states == null || !states.Contains(culture)) return null;   // 没有就是没有，绝不新建
                return states[culture];
            }
            catch (Exception) { return null; }
        }

        /// <summary>帝国主导文化的文化 id（全只读；两条来源都失败就 null）。</summary>
        private static string EcPrimaryCulture(Type pInstType, object pEmpire)
        {
            try
            {
                MethodInfo m = EcMethod(_ecGetPrimaryCulture, pInstType, "GetPrimaryCulture", 1, false);
                if (m != null)
                {
                    string c = m.Invoke(null, new object[] { pEmpire }) as string;
                    if (!string.IsNullOrEmpty(c)) return c;
                }
            }
            catch (Exception) { }
            try
            {
                Type svc = EcType(_ecCultureSvcProbe, EcCultureSvcFullName, EcCultureSvcShortName);
                MethodInfo m = EcMethod(_ecEmpireCulture, svc, "GetEmpireDefaultCulture", 1, false);
                if (m != null) return m.Invoke(null, new object[] { pEmpire }) as string;
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>InstitutionSystem 的私有静态 _cultureStates 字典：只当 IDictionary 读，绝不经它插入条目。</summary>
        private static System.Collections.IDictionary EcCultureStates(Type pInstType)
        {
            try
            {
                if (!_ecStatesFieldBound)
                {
                    if (pInstType == null) return null;
                    _ecCultureStatesField = pInstType.GetField("_cultureStates",
                        BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                    _ecStatesFieldBound = true;
                }
                if (_ecCultureStatesField == null) return null;
                return _ecCultureStatesField.GetValue(null) as System.Collections.IDictionary;
            }
            catch (Exception) { return null; }
        }

        /// <summary>制度区读不到时的那一行（只说明，不写状态）。</summary>
        private static int AddEcInstitutionsUnreadable()
        {
            var row = new LawRow();
            row.Name = Text("law_ec_inst_none");
            row.Effect = string.Empty;
            row.State = Text("law_ec_inst_none_hint");
            row.Active = false;
            row.CanToggle = false;
            row.Toggle = null;
            _rows.Add(row);
            return 1;
        }

        /// <summary>制度节点的显示名：name_key 走帝盒自己的 Locales；读不到就显示节点 id。</summary>
        private static string EcInstitutionName(string pId)
        {
            try
            {
                Type reg = EcType(_ecRegistryProbe, EcRegistryFullName, EcRegistryShortName);
                MethodInfo m = EcMethod(_ecRegistryGet, reg, "Get", 1, true);
                if (m != null)
                {
                    object node = m.Invoke(null, new object[] { pId });
                    if (node != null)
                    {
                        FieldInfo f = EcNodeNameKeyField(node.GetType());
                        if (f != null)
                        {
                            string name = EcText(f.GetValue(node) as string);
                            if (!string.IsNullOrEmpty(name)) return name;
                        }
                    }
                }
            }
            catch (Exception) { }
            return pId;
        }

        /// <summary>条款现值的本地化（帝盒的 ValueText：任期两行、国体理念由它自己一套格式化）。</summary>
        private static string EcValueText(string pRow, string pRaw)
        {
            try
            {
                MethodInfo m = EcMethod(_ecValueText, _ecConProbe.Cached, "ValueText", 2, true);
                if (m == null) return null;
                return m.Invoke(null, new object[] { pRow, pRaw }) as string;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 读帝盒（NML 全局表）的本地化文案：帝盒的 Locales 与我们一起进 LM，所以它的键直接查得到。
        /// 缺键/坏键返回 null，由调用方退英文枚举名——不自己翻 15 个枚举 × 6 语。
        /// </summary>
        private static string EcText(string pKey)
        {
            if (string.IsNullOrEmpty(pKey)) return null;
            try
            {
                string s = NeoModLoader.General.LM.Get(pKey);
                if (string.IsNullOrEmpty(s) || s == pKey) return null;
                if (s.IndexOf("missing", StringComparison.OrdinalIgnoreCase) >= 0) return null;
                return s;
            }
            catch (Exception) { return null; }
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

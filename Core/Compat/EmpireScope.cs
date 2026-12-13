using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EconomyMod.Models;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-10 · 扮演范围（仅本国 / 整个帝国）】
    ///
    /// 需求原话：「为啥只能扮演一个小政权，不能扮演帝国本身吗」。
    /// 帝盒（EMPIRECRAFT）里 <c>Empire</c> 是上层容器，一个帝国含多个 <c>Kingdom</c>（成员王国）。
    /// 我们的认领主体（NationEngine.NationKingdomId）永远是**一个 Kingdom** —— 它是所有经济逻辑的锚点，
    /// 本类不去动它，只加一层「统计 / 操作范围」：
    ///   · 范围 = 仅本国（PlayScope=0）：<see cref="Realms"/> 只有本国，所有聚合退化成一个元素，
    ///     数值与原实现逐位相同；帝盒不在场时也固定走这一支（非帝盒玩家行为零变化）。
    ///   · 范围 = 整个帝国（PlayScope=1，且帝盒在场、成员数 &gt; 1）：<c>Realms</c> = 帝国全部成员王国（含本国），
    ///     展示按 Σ / 加权，操作按逐国循环。
    ///
    /// 成员枚举只读，两条路（先 A 后 B）：
    ///   A（优先）扫 <c>World.world.kingdoms.list</c>，凡是 <c>KingdomExtension.GetEmpire(kk)</c> 指回
    ///     同一个帝国对象的，就是成员。这条路只依赖「帝盒自己认谁是这个帝国的成员」，不依赖它内部
    ///     容器的字段名 —— 它改版把 kingdoms_list 改名也不影响。
    ///   B（兜底）读 <c>Empire.kingdoms_list</c>（帝盒军事页 EmpireWindow.Military.cs:57 用的就是它）；
    ///     仅当 A 数出来 ≤1 个（反射被拒 / 帝盒只维护容器不维护 Kingdom 侧索引）时用它补齐。
    ///
    /// 纪律：外部类型全反射 + 每次调用 try/catch；读不到就当作「不是帝国」，绝不抛、绝不用 0 冒充。
    /// </summary>
    internal static class EmpireScope
    {
        /// <summary>配置值：0 = 仅本国。</summary>
        internal const int ScopeLocal = 0;
        /// <summary>配置值：1 = 整个帝国。</summary>
        internal const int ScopeEmpire = 1;

        private const string KingdomExtFullName = "EmpireCraft.Scripts.GameClassExtensions.KingdomExtension";
        private const string KingdomExtShortName = "KingdomExtension";

        /// <summary>成员缓存有效期（秒）：建国 / 吞并 / 灭国这些事一秒钟内不会变两次，面板是 0.5s 刷一次。</summary>
        private const float CacheSeconds = 1f;

        private static bool _probed;
        private static float _nextProbeAt;
        private static MethodInfo _mGetEmpire;   // KingdomExtension.GetEmpire(Kingdom) → Empire
        private static FieldInfo _fMembers;      // Empire.kingdoms_list
        private static FieldInfo _fCore;         // Empire.CoreKingdom

        /// <summary>本次生效的统计/操作范围（Active 时是帝国全员，否则只有本国）。</summary>
        private static readonly List<Kingdom> _realms = new List<Kingdom>(16);
        /// <summary>该国所属帝国的成员（不管当前模式是什么，用来判断「能不能切到帝国」）。</summary>
        private static readonly List<Kingdom> _empireMembers = new List<Kingdom>(16);
        private static Kingdom _cachedFor;
        private static float _cachedAt = -1000f;
        private static int _empireCount;

        // ── 开关 ────────────────────────────────────────────────────────────

        /// <summary>配置里的扮演范围（0/1）。读不到按 0。</summary>
        internal static int Mode
        {
            get
            {
                try
                {
                    var cfg = UnrestConfig.Instance;
                    if (cfg == null) return ScopeLocal;
                    return cfg.PlayScope >= 1 ? ScopeEmpire : ScopeLocal;
                }
                catch (Exception) { return ScopeLocal; }
            }
        }

        /// <summary>帝盒是否在场（沿用逐模组谓词，口径只有一份）。</summary>
        internal static bool Present
        {
            // 【2026-12-13 用户要求】帝盒的 Empire 与外交大修的附庸树都算「大集合」，任一家在场即可切帝国模式。
            get { try { return ModFlags.Empirecraft || ModFlags.Diplomacy; } catch (Exception) { return false; } }
        }

        /// <summary>
        /// 当前是否真的按「整个帝国」办事：配置=1 **且** 帝盒在场 **且** 该国的帝国成员 &gt; 1。
        /// 三个条件缺一即 false —— 帝盒不在场 / 不是帝国成员时，所有帝国分支都不执行，行为与改造前完全一致。
        /// </summary>
        internal static bool ActiveFor(Kingdom pKingdom)
        {
            try
            {
                if (Mode != ScopeEmpire) return false;
                if (!Present) return false;
                Rebuild(pKingdom);
                return _empireCount > 1;
            }
            catch (Exception) { return false; }
        }

        /// <summary>该国所属帝国的成员王国数（含本国）。读不到 / 帝盒不在场 / 不是帝国成员 = 1。</summary>
        internal static int EmpireMemberCount(Kingdom pKingdom)
        {
            try { Rebuild(pKingdom); return _empireCount; } catch (Exception) { return 1; }
        }

        /// <summary>
        /// 不能切到帝国的原因（本地化键）；可用时返回 null。
        /// UI 用它给设置项置灰并写原因 —— 别让玩家以为「勾了却没反应」。
        /// </summary>
        internal static string UnavailableKey(Kingdom pKingdom)
        {
            try
            {
                if (!Present) return "scope_hint_no_empirecraft";
                return EmpireMemberCount(pKingdom) > 1 ? null : "scope_hint_single";
            }
            catch (Exception) { return "scope_hint_no_empirecraft"; }
        }

        // ── 成员集合 ────────────────────────────────────────────────────────

        /// <summary>
        /// 本次生效的范围：Active 时是帝国全员（含本国），否则只有本国。
        /// 返回的是内部缓存列表，调用方**只许读**（不要 Add/Clear/Remove）。
        /// </summary>
        internal static List<Kingdom> Realms(Kingdom pKingdom)
        {
            Rebuild(pKingdom);
            return _realms;
        }

        /// <summary>生效范围里的王国数（1 = 仅本国）。</summary>
        internal static int RealmCount(Kingdom pKingdom)
        {
            Rebuild(pKingdom);
            return _realms.Count;
        }

        /// <summary>范围被重置（新世界 / 读档 / 热重载）：下次询问重新枚举。</summary>
        internal static void Reset()
        {
            _cachedFor = null;
            _cachedAt = -1000f;
            _realms.Clear();
            _empireMembers.Clear();
            _empireCount = 0;
        }

        /// <summary>缓存 + 失效判断的唯一入口。</summary>
        private static void Rebuild(Kingdom pKingdom)
        {
            float now = 0f;
            try { now = UnityEngine.Time.unscaledTime; } catch (Exception) { now = 0f; }

            if (ReferenceEquals(pKingdom, _cachedFor) && now - _cachedAt < CacheSeconds) return;
            if (now < _cachedAt) { /* 时间回绕（场景切换）⇒ 强制重建 */ }

            _cachedFor = pKingdom;
            _cachedAt = now;
            _realms.Clear();
            _empireMembers.Clear();
            _empireCount = 1;
            if (pKingdom == null) return;

            _realms.Add(pKingdom);
            if (!Present) return;
            // 外交大修在场但帝盒不在（或帝盒没枚举出成员）⇒ 用它的附庸树当「帝国」
            if (!ModFlags.Empirecraft)
            {
                FillFromDiplomacy(pKingdom);
                return;
            }

            try
            {
                object empire = EmpireOf(pKingdom);
                if (empire == null) return;   // 不是帝国成员（独立国）⇒ 只剩本国

                _empireMembers.Add(pKingdom);
                int hits = ScanMembers(empire);          // 路线 A：Kingdom 侧索引（优先）
                if (hits <= 1) hits = ReadMemberList(empire);   // 路线 B：帝国容器兜底

                if (_empireMembers.Count <= 0) _empireMembers.Add(pKingdom);
                _empireCount = _empireMembers.Count;

                if (Mode == ScopeEmpire && _empireCount > 1)
                {
                    _realms.Clear();
                    _realms.AddRange(_empireMembers);
                }
            }
            catch (Exception)
            {
                // 枚举失败 ⇒ 保持「只有本国」，与改造前一致
                _realms.Clear();
                _realms.Add(pKingdom);
                _empireMembers.Clear();
                _empireMembers.Add(pKingdom);
                _empireCount = 1;
            }
        }

        /// <summary>
        /// 外交大修的「帝国」= 附庸树：本国 + 宗主 + 本国附庸 + 宗主其它附庸。
        /// 全部反射（DujMetrics），任何一步读不到就保持单国。
        /// </summary>
        private static void FillFromDiplomacy(Kingdom pKingdom)
        {
            try
            {
                if (!ModFlags.Diplomacy) return;
                var members = new List<Kingdom>(8);
                members.Add(pKingdom);
                var rootK = Core.Compat.DujMetrics.TryRoot(pKingdom);
                if (rootK != null && rootK != pKingdom && !rootK.isRekt()) members.Add(rootK);
                string err;
                var vs = new List<Kingdom>(8);
                if (Core.Compat.DujMetrics.TryVassals(pKingdom, vs, out err))
                    for (int i = 0; i < vs.Count; i++) if (vs[i] != null && !members.Contains(vs[i])) members.Add(vs[i]);
                if (rootK != null && rootK != pKingdom)
                {
                    var rv = new List<Kingdom>(8);
                    if (Core.Compat.DujMetrics.TryVassals(rootK, rv, out err))
                        for (int i = 0; i < rv.Count; i++) if (rv[i] != null && !members.Contains(rv[i])) members.Add(rv[i]);
                }
                _empireCount = members.Count;
                if (Mode == ScopeEmpire && members.Count > 1)
                {
                    _realms.Clear();
                    _realms.AddRange(members);
                }
            }
            catch (Exception) { }
        }

        // ── 聚合（不 Active 时等价于单国原口径）──────────────────────────────

        /// <summary>人口：Σ <c>city.getPopulationPeople()</c>（含背景人口，该原版方法已被帝盒改写）。</summary>
        internal static int Population(Kingdom pKingdom)
        {
            var realms = Realms(pKingdom);
            int n = 0;
            for (int i = 0; i < realms.Count; i++)
            {
                try { n += EmpirecraftDisplay.RealPopulation(realms[i]); } catch (Exception) { }
            }
            return n;
        }

        /// <summary>城市数：Σ <c>countCities()</c>。</summary>
        internal static int Cities(Kingdom pKingdom)
        {
            var realms = Realms(pKingdom);
            int n = 0;
            for (int i = 0; i < realms.Count; i++)
            {
                try { if (realms[i] != null) n += realms[i].countCities(); } catch (Exception) { }
            }
            return n;
        }

        /// <summary>城市上限：Σ <c>getMaxCities()</c>。</summary>
        internal static int MaxCities(Kingdom pKingdom)
        {
            var realms = Realms(pKingdom);
            int n = 0;
            for (int i = 0; i < realms.Count; i++)
            {
                try { if (realms[i] != null) n += realms[i].getMaxCities(); } catch (Exception) { }
            }
            return n;
        }

        /// <summary>领土：Σ <c>city.zones.Count</c>（真实地块数，不是城市数估算）。</summary>
        internal static int Tiles(Kingdom pKingdom)
        {
            var realms = Realms(pKingdom);
            int n = 0;
            for (int i = 0; i < realms.Count; i++)
            {
                try { n += EmpirecraftDisplay.TileCount(realms[i]); } catch (Exception) { }
            }
            return n;
        }

        /// <summary>兵力上限：Σ <c>countWarriorsMax()</c>（帝盒军团读不到时的兜底口径）。</summary>
        internal static int ArmyCap(Kingdom pKingdom)
        {
            var realms = Realms(pKingdom);
            int n = 0;
            for (int i = 0; i < realms.Count; i++)
            {
                try { if (realms[i] != null) n += realms[i].countWarriorsMax(); } catch (Exception) { }
            }
            return n;
        }

        /// <summary>
        /// 帝盒军团合计：本国是帝国核心时，帝盒自己的 <c>TryCorps</c> 就已经合计整个帝国
        ///（EmpirecraftDisplay.EmpireRealms 按 CoreKingdom 判），所以这里优先直接用核心王国的结果，
        /// 只有拿不到核心时才逐国相加 —— 否则核心那一份会被重复计入。
        /// </summary>
        internal static bool TryCorps(Kingdom pKingdom, out int pCount, out float pStrength, out float pFull)
        {
            pCount = 0; pStrength = 0f; pFull = 0f;
            if (!ActiveFor(pKingdom)) return EmpirecraftDisplay.TryCorps(pKingdom, null, out pCount, out pStrength, out pFull);

            Kingdom core = CoreOf(pKingdom);
            if (core != null) return EmpirecraftDisplay.TryCorps(core, null, out pCount, out pStrength, out pFull);

            var realms = Realms(pKingdom);
            bool any = false;
            for (int i = 0; i < realms.Count; i++)
            {
                int c; float s, f;
                if (!EmpirecraftDisplay.TryCorps(realms[i], null, out c, out s, out f)) continue;
                any = true;
                pCount += c; pStrength += s; pFull += f;
            }
            return any;
        }

        /// <summary>
        /// 国级稳定度：口径 = **成员王国等权平均**（每个成员王国算一票）。
        /// 为什么等权：帝盒的国家级稳定本身就是「该国各城 Effective 的等权平均」（见 TryNationalStability），
        /// 再拿人口当权重等于套第二层口径；等权可以一句话说清，也不会因为某国人口大就吞掉小国的崩盘信号。
        /// 一个成员的稳定都读不到时返回 false（UI 显示「—」或退回我们自己的 StabilityEngine）。
        /// </summary>
        internal static bool TryStability(Kingdom pKingdom, out float pValue)
        {
            pValue = 0f;
            var realms = Realms(pKingdom);
            int n = 0;
            float sum = 0f;
            for (int i = 0; i < realms.Count; i++)
            {
                float v;
                if (!EmpirecraftDisplay.TryNationalStability(realms[i], out v)) continue;
                sum += v;
                n++;
            }
            if (n == 0) return false;
            pValue = sum / n;
            return true;
        }

        /// <summary>账本合计：成员王国各自 12 个月窗口的 income/expense 相加（帝盒账本只有王国级）。</summary>
        internal static bool TryLedger(Kingdom pKingdom, out long pIncome, out long pExpense)
        {
            pIncome = 0L; pExpense = 0L;
            var realms = Realms(pKingdom);
            bool any = false;
            for (int i = 0; i < realms.Count; i++)
            {
                long inc, exp;
                if (!EmpirecraftDisplay.TryTreasury(realms[i], out inc, out exp)) continue;
                any = true;
                pIncome += inc; pExpense += exp;
            }
            return any;
        }

        /// <summary>
        /// 帝国级金库：帝盒 <c>Empire.CurrentMoney</c>（Layer/Empire.cs:103 = CoreKingdom.GetMoney()，
        /// 与它帝国榜 / 帝国页同源）。这是「帝国口径」的现成数，不做 Σ 派生。
        /// 读不到返回 false，调用方保留自己原来的数（NationEngine.Treasury）。
        /// </summary>
        internal static bool TryEmpireTreasury(Kingdom pKingdom, out long pMoney)
        {
            pMoney = 0L;
            if (!ActiveFor(pKingdom)) return false;
            try
            {
                string name;
                int members;
                long money;
                if (!CompatMetrics.TryKingdomEmpire(pKingdom, out name, out money, out members)) return false;
                // 0 一律按「读不到」处理：CompatMetrics 在 CurrentMoney 字段读空时也返回 true（默认 0），
                // 让它冒充「帝国金库真的是 0」比显示我方国库更误导。真穷到 0 时退回我方口径不影响判断。
                if (money <= 0L) return false;
                pMoney = money;
                return true;
            }
            catch (Exception) { return false; }
        }

        // ── 反射 ────────────────────────────────────────────────────────────

        private static void Probe()
        {
            if (_probed) return;
            float now = 0f;
            try { now = UnityEngine.Time.unscaledTime; } catch (Exception) { now = 0f; }
            if (now < _nextProbeAt && _mGetEmpire != null) return;
            _nextProbeAt = now + 2f;   // 失败不永久缓存：我们可能先于帝盒加载

            try
            {
                Type ext = FindType(KingdomExtFullName) ?? FindTypeBySimpleName(KingdomExtShortName);
                if (ext == null) return;
                _mGetEmpire = ext.GetMethod("GetEmpire",
                    BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Kingdom) }, null);
                _fMembers = null;
                _fCore = null;
                _probed = _mGetEmpire != null;
            }
            catch (Exception) { }
        }

        /// <summary>Kingdom → 帝盒 Empire（只读调用扩展方法）。拿不到返回 null。</summary>
        private static object EmpireOf(Kingdom pKingdom)
        {
            Probe();
            if (_mGetEmpire == null) return null;
            try { return _mGetEmpire.Invoke(null, new object[] { pKingdom }); }
            catch (Exception) { return null; }
        }

        /// <summary>路线 A：扫王国表，GetEmpire(kk) 与本国指向同一个帝国对象的都算成员。返回命中数。</summary>
        private static int ScanMembers(object pEmpire)
        {
            if (_mGetEmpire == null || pEmpire == null) return 0;
            var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
            if (list == null) return 0;

            int hits = 0;
            for (int i = 0; i < list.Count; i++)
            {
                Kingdom kk = null;
                try { kk = list[i]; } catch (Exception) { continue; }
                if (kk == null) continue;
                try { if (kk.isRekt()) continue; } catch (Exception) { }

                object e = null;
                try { e = _mGetEmpire.Invoke(null, new object[] { kk }); } catch (Exception) { e = null; }
                if (!ReferenceEquals(e, pEmpire)) continue;

                hits++;
                if (!_empireMembers.Contains(kk)) _empireMembers.Add(kk);
            }
            return hits;
        }

        /// <summary>路线 B：读帝国容器的 <c>kingdoms_list</c>（只读，不建表）。返回成员数。</summary>
        private static int ReadMemberList(object pEmpire)
        {
            if (pEmpire == null) return 0;
            try
            {
                if (_fMembers == null)
                {
                    Type et = pEmpire.GetType();
                    _fMembers = FieldOf(et, "kingdoms_list");
                    _fCore = FieldOf(et, "CoreKingdom");
                }
            }
            catch (Exception) { }

            IList list = null;
            try { if (_fMembers != null) list = _fMembers.GetValue(pEmpire) as IList; }
            catch (Exception) { list = null; }
            if (list == null) return _empireMembers.Count;

            for (int i = 0; i < list.Count; i++)
            {
                Kingdom kk = null;
                try { kk = list[i] as Kingdom; } catch (Exception) { continue; }
                if (kk == null) continue;
                try { if (kk.isRekt()) continue; } catch (Exception) { }
                if (!_empireMembers.Contains(kk)) _empireMembers.Add(kk);
            }
            return _empireMembers.Count;
        }

        /// <summary>帝国核心王国（帝国自己的「本体国」）。拿不到返回 null。</summary>
        private static Kingdom CoreOf(Kingdom pKingdom)
        {
            try
            {
                object empire = EmpireOf(pKingdom);
                if (empire == null) return null;
                if (_fCore == null) _fCore = FieldOf(empire.GetType(), "CoreKingdom");
                if (_fCore == null) return null;
                object core = _fCore.GetValue(empire);
                return core as Kingdom;
            }
            catch (Exception) { return null; }
        }

        /// <summary>字段查找：先看本类型，再沿基类往上（帝盒数据类常把字段放基类）。</summary>
        private static FieldInfo FieldOf(Type pType, string pName)
        {
            try
            {
                Type t = pType;
                while (t != null)
                {
                    FieldInfo f = t.GetField(pName,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                    if (f != null) return f;
                    t = t.BaseType;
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
                    Assembly asm = asms[i];
                    if (asm == null || asm.IsDynamic) continue;
                    try
                    {
                        Type t = asm.GetType(pFullName, false);
                        if (t != null) return t;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>按简单名兜底（帝盒改命名空间时仍能命中）。</summary>
        private static Type FindTypeBySimpleName(string pSimpleName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly asm = asms[i];
                    if (asm == null || asm.IsDynamic) continue;
                    Type[] all;
                    try { all = asm.GetTypes(); } catch (Exception) { continue; }
                    for (int j = 0; j < all.Length; j++)
                    {
                        Type t = all[j];
                        if (t != null && t.Name == pSimpleName) return t;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }
    }
}

using System;
using System.Collections.Generic;
using EconomyMod.Models;
using EconomyMod.UI;

namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【2026-10-18】军队编号与命名（"第 N 军 · 长安军"）。
    ///
    /// 用户需求：像"经济新生"那样把军队**显示编号和军队名**，军队名 = 城市名 + "军"。
    ///
    /// 做法分两层：
    ///   ① **改名**（写游戏状态）：把原版"&lt;王国名&gt; 罗马数字"的军队名改成"&lt;城市名&gt;军"，
    ///      并置 `data.custom_name = true` —— 原版 <c>Army.generateName</c> 见到 custom_name
    ///      就提前返回，因此我们的名字不会被原版再覆盖（也不会随王国改名被冲掉）。
    ///   ② **编号**（纯只读）：同王国内按军队创建顺序（`data.id` 升序）编号"第 N 军"，
    ///      只用于本模组面板显示 —— 不写进游戏名（免得原版 UI 里出现奇怪的名字）。
    ///
    /// 门控：`EconReworkEnabled &amp;&amp; NationPlayEnabled`（"中央治国"模式）。
    /// 关掉国家经营 ⇒ 本类**一个写调用都不做**（改名是唯一的写路径，且幂等：名字相同就不写）。
    ///
    /// 纪律：
    ///   · 不新增 Harmony、不碰原版窗口；
    ///   · 全部容器池化（年度调用，零分配）；
    ///   · 世界卸载 / 换图时由 <see cref="ClearWorldReferences"/> 清空缓存。
    /// </summary>
    internal static class ArmyRegistry
    {
        /// <summary>军队编号缓存：army.data.id → 第 N 军（每年重算一次）。</summary>
        private static readonly Dictionary<long, int> _ordinal = new Dictionary<long, int>(64);
        /// <summary>按王国分组的临时容器（编号用）。</summary>
        private static readonly Dictionary<long, List<Army>> _byKingdom = new Dictionary<long, List<Army>>(16);
        /// <summary>查询用缓冲（调用方拿到的是拷贝，避免遍历中被覆盖）。</summary>
        private static readonly List<Army> _buffer = new List<Army>(64);
        /// <summary>军队名后缀（六语言里都有 army_suffix；中文即"军"）。</summary>
        private static string Suffix()
        {
            string s;
            try { s = UIHelpers.L("army_suffix"); } catch (Exception) { s = null; }
            if (string.IsNullOrEmpty(s) || s == "army_suffix") s = "军";
            return s;
        }

        /// <summary>门控：总开关 + 国家经营。关掉时本类不写任何游戏状态。</summary>
        internal static bool Enabled()
        {
            var c = UnrestConfig.Instance;
            return c != null && c.EconReworkEnabled && c.NationPlayEnabled;
        }

        /// <summary>年度入口：先重算编号，再按编号/城市改名（幂等）。返回本次改名数（诊断用）。</summary>
        internal static int RunYear()
        {
            _ordinal.Clear();
            _byKingdom.Clear();
            if (!Enabled()) return 0;

            var armies = Armies();
            if (armies == null || armies.Count == 0) return 0;

            // ① 按王国分组（无王国的军队单独成组，用 id_kingdom = -1）
            for (int i = 0; i < armies.Count; i++)
            {
                var a = armies[i];
                if (a == null || a.data == null) continue;
                long kid = a.data.id_kingdom;
                List<Army> group;
                if (!_byKingdom.TryGetValue(kid, out group))
                {
                    group = new List<Army>(8);
                    _byKingdom[kid] = group;
                }
                group.Add(a);
            }

            // ② 组内按创建顺序编号（稳定、确定性；同 id 永远同号）
            int renamed = 0;
            foreach (var kv in _byKingdom)
            {
                var group = kv.Value;
                group.Sort(CompareByCreation);
                for (int i = 0; i < group.Count; i++)
                {
                    var a = group[i];
                    _ordinal[a.data.id] = i + 1;
                }
            }

            // ③ 改名：<城市>军（无城则 <王国>军；都没有就保持原版名）
            string suffix = Suffix();
            for (int i = 0; i < armies.Count; i++)
            {
                var a = armies[i];
                if (a == null || a.data == null) continue;
                try
                {
                    string want = DesiredName(a, suffix);
                    if (string.IsNullOrEmpty(want)) continue;
                    if (string.Equals(a.data.name, want, StringComparison.Ordinal)) continue;
                    a.setName(want);
                    a.data.custom_name = true;   // 让原版 generateName 不再覆盖
                    renamed++;
                }
                catch (Exception) { }
            }

            // 诊断行（verbose 时）：让"军队有没有被编号/改名"在日志里可见
            try
            {
                if (UnrestConfig.Instance.LogToWorldLog)
                {
                    UnityEngine.Debug.Log("[经济][军队] 编号/命名完成：共 " + armies.Count + " 支，本次改名 " + renamed + " 支");
                }
            }
            catch (Exception) { }
            return renamed;
        }

        private static int CompareByCreation(Army x, Army y)
        {
            long ix = (x != null && x.data != null) ? x.data.id : 0L;
            long iy = (y != null && y.data != null) ? y.data.id : 0L;
            return ix.CompareTo(iy);
        }

        /// <summary>期望的军队名：&lt;城市名&gt;军 → 退化为 &lt;王国名&gt;军 → 无（保持原版）。</summary>
        internal static string DesiredName(Army a, string suffix)
        {
            if (a == null) return null;
            var city = SafeCity(a);
            if (city != null)
            {
                string cn = SafeCityName(city);
                if (!string.IsNullOrEmpty(cn)) return cn + suffix;
            }
            var k = SafeKingdom(a);
            if (k != null)
            {
                string kn = GameHelpers.SafeKingdomName(k);
                if (!string.IsNullOrEmpty(kn)) return kn + suffix;
            }
            return null;
        }

        /// <summary>该军队的编号（同王国内按创建顺序，从 1 开始）；未编号返回 0。</summary>
        internal static int OrdinalOf(Army a)
        {
            if (a == null || a.data == null) return 0;
            int n;
            if (_ordinal.TryGetValue(a.data.id, out n)) return n;
            return 0;
        }

        /// <summary>面板显示名：`第 3 军 · 长安军`（编号缺失时只显示名字）。</summary>
        internal static string LabelOf(Army a)
        {
            if (a == null) return "";
            string name = null;
            try { name = a.data != null ? a.data.name : null; } catch (Exception) { }
            if (string.IsNullOrEmpty(name)) name = UIHelpers.L("army_unnamed");
            int n = OrdinalOf(a);
            if (n <= 0) return name;
            return UIHelpers.Lf("army_label_fmt", n, name);
        }

        /// <summary>本城驻军（按编号升序）。调用方拿到的列表是**拷贝**。</summary>
        internal static void CollectCity(long cityId, List<Army> into)
        {
            if (into == null) return;
            into.Clear();
            if (cityId == 0L) return;
            var armies = Armies();
            if (armies == null) return;
            for (int i = 0; i < armies.Count; i++)
            {
                var a = armies[i];
                if (a == null || a.data == null) continue;
                if (a.data.id_city != cityId) continue;
                into.Add(a);
            }
            into.Sort(CompareByOrdinal);
        }

        /// <summary>本国全部军队（按编号升序）。调用方拿到的列表是**拷贝**。</summary>
        internal static void CollectKingdom(long kingdomId, List<Army> into)
        {
            if (into == null) return;
            into.Clear();
            var armies = Armies();
            if (armies == null) return;
            for (int i = 0; i < armies.Count; i++)
            {
                var a = armies[i];
                if (a == null || a.data == null) continue;
                if (a.data.id_kingdom != kingdomId) continue;
                into.Add(a);
            }
            into.Sort(CompareByOrdinal);
        }

        private static int CompareByOrdinal(Army x, Army y)
        {
            int ox = OrdinalOf(x), oy = OrdinalOf(y);
            if (ox != oy) return ox.CompareTo(oy);
            long ix = (x != null && x.data != null) ? x.data.id : 0L;
            long iy = (y != null && y.data != null) ? y.data.id : 0L;
            return ix.CompareTo(iy);
        }

        /// <summary>该军队的兵力（近战 + 远程，读原版计数）。</summary>
        internal static int StrengthOf(Army a)
        {
            if (a == null) return 0;
            int melee = 0, range = 0;
            try { melee = a.countMelee(); } catch (Exception) { }
            try { range = a.countRange(); } catch (Exception) { }
            int total = melee + range;
            return total < 0 ? 0 : total;
        }

        internal static int MeleeOf(Army a)
        {
            if (a == null) return 0;
            try { return a.countMelee(); } catch (Exception) { return 0; }
        }

        internal static int RangeOf(Army a)
        {
            if (a == null) return 0;
            try { return a.countRange(); } catch (Exception) { return 0; }
        }

        /// <summary>队长名（无队长返回 null）。</summary>
        internal static string CaptainOf(Army a)
        {
            if (a == null) return null;
            try
            {
                var cap = a.getCaptain();
                if (cap == null) return null;
                return GameHelpers.SafeName(cap);
            }
            catch (Exception) { return null; }
        }

        /// <summary>原版军队列表（池化拷贝；不可用时返回空列表）。</summary>
        internal static List<Army> Armies()
        {
            _buffer.Clear();
            try
            {
                var world = World.world;
                if (world == null || world.armies == null) return _buffer;
                var list = world.armies.list;
                if (list == null) return _buffer;
                for (int i = 0; i < list.Count; i++)
                {
                    var a = list[i];
                    if (a != null && a.data != null) _buffer.Add(a);
                }
            }
            catch (Exception) { }
            return _buffer;
        }

        private static City SafeCity(Army a)
        {
            try { return a.hasCity() ? a.getCity() : null; } catch (Exception) { return null; }
        }

        private static Kingdom SafeKingdom(Army a)
        {
            try { return a.hasKingdom() ? a.getKingdom() : null; } catch (Exception) { return null; }
        }

        private static string SafeCityName(City c)
        {
            try { return GameHelpers.SafeCityName(c); } catch (Exception) { return null; }
        }

        /// <summary>世界卸载 / 换图：清掉编号缓存（军队对象本身由原版回收）。</summary>
        internal static void ClearWorldReferences()
        {
            _ordinal.Clear();
            _byKingdom.Clear();
            _buffer.Clear();
        }
    }
}

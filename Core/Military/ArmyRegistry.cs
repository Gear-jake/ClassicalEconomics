using System;
using System.Collections.Generic;
using EconomyMod.Models;
using EconomyMod.UI;

namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【2026-10-18】军队命名与兵力统计（显示"军队名 + 兵力数量"，口径同 0.22 DLC）。
    ///
    /// 用户需求：**显示军队数量和名称** —— 军队名 = 城市名 + "军"（如"长安军"），数量 = 该军队的兵力。
    /// （曾误做成"第 N 军"的编号显示，用户明确纠正：不是编号，是数量。）
    ///
    /// 做法分两层：
    ///   ① **改名**（写游戏状态）：把原版"&lt;王国名&gt; 罗马数字"的军队名改成"&lt;城市名&gt;军"，
    ///      并置 `data.custom_name = true` —— 原版 <c>Army.generateName</c> 见到 custom_name
    ///      就提前返回，因此我们的名字不会被原版再覆盖（也不会随王国改名被冲掉）。
    ///   ② **数量**（纯只读）：`countMelee() + countRange()` = 该军队兵力，面板按"名字 + 数量"显示；
    ///      同王国内按创建顺序（`data.id` 升序）排序，保证显示顺序稳定。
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
            if (c == null) return false;
            // 【2026-12-13 用户反馈「军队名词重复绘制」】外交大修给每个禁军起「XX禁军 I/II/III」这种长名，
            //   我们再叠「城名+军/数量」就是两层名；帝盒同理。口径与国名铭牌一致：这两家在场让位。
            //   注意：末行必须原样保留 c.EconReworkEnabled && c.NationPlayEnabled —— 门禁 Test-ArmyDisplay
            //   的 gate-dropped 变异靠这串字符定位，改形状会让变异失效（等于把断言关掉）。
            if (Core.Compat.ModFlags.Diplomacy || Core.Compat.ModFlags.Empirecraft) return false;
            return c.EconReworkEnabled && c.NationPlayEnabled;
        }

        /// <summary>
        /// 【2026-10-25 用户决定】「原版有军队命名规则，以后我们就不重新命名了，只显示数值和原版名称」。
        ///
        /// 关掉改名后：地图标签与面板一律显示**原版军队名**（王国名 + 罗马数字），
        /// 本类退化为「取名字 + 兵力统计」（`LabelOf` 本来就优先取 `data.name`，会自动跟着变）。
        /// 一行回退：把 `false` 改成 `true`。
        /// </summary>
        internal const bool RenameArmies = false;

        /// <summary>
        /// 【2026-10-18 / 2026-10-20 改持久化】地图军队标签开关。
        /// **持久化到 `ui_prefs.json`（默认开）** —— 用户 2026-10-20 要求
        /// 「军队名称和数字显示改为可选，默认开启」。
        /// 关掉 ⇒ 地图上的军队标签恢复原版（只显示数字，且数字重新受原版开发者模式门槛限制）。
        ///
        /// 为什么是属性：写入点有两处（内阁"经济线"页按钮、设置窗口按钮），
        /// 读点在 `ArmyLabel()`（**每帧每支军队**）—— 全部经由这里，才能做到
        /// 「点一下立刻双向生效 + 重启后保持」。
        /// getter 不分配、不抛（`UiPrefs.Load()` 由 `_loaded` 短路，常数级）。
        /// </summary>
        internal static bool MapLabelEnabled
        {
            get
            {
                try { EconomyMod.Services.UiPrefs.Load(); return EconomyMod.Services.UiPrefs.ArmyMapLabel; }
                catch (Exception) { return true; }     // 偏好读不到 ⇒ 默认开（不许因偏好故障而丢功能）
            }
            set
            {
                try
                {
                    EconomyMod.Services.UiPrefs.ArmyMapLabel = value;
                    EconomyMod.Services.UiPrefs.Save();   // 立即落盘 ⇒ 重启后保持
                }
                catch (Exception) { }
            }
        }

        /// <summary>地图标签是否生效：上述开关 + 经济重构/国家经营门控。</summary>
        /// <summary>地图军名总闸：只做「开关 ∧ 门控」两件事——门禁 `Test-ArmyLabelToggle` 按这个形状断言，
        /// 第三家让位判据一律放进 `Enabled()`，别在这里加条件。</summary>
        internal static bool MapLabelActive() => MapLabelEnabled && Enabled();

        /// <summary>年度入口：按"城市名 + 军"改名（幂等）。返回本次改名数（诊断用）。</summary>
        internal static int RunYear()
        {
            if (!Enabled()) return 0;
            if (!RenameArmies) return 0;   // 【2026-10-25 用户决定】不再改名，地图/面板显示原版军队名

            var armies = Armies();
            if (armies == null || armies.Count == 0) return 0;

            int renamed = 0;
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
                    int troops = 0;
                    for (int i = 0; i < armies.Count; i++) troops += StrengthOf(armies[i]);
                    // 名册（最多 4 支）：直接以"名称 + 数量"的形式落到日志里，便于核对显示口径
                    var sb = new System.Text.StringBuilder(96);
                    int shown = armies.Count < 4 ? armies.Count : 4;
                    for (int i = 0; i < shown; i++)
                    {
                        if (i > 0) sb.Append(" · ");
                        sb.Append(UIHelpers.Lf("army_label_fmt", LabelOf(armies[i]), StrengthOf(armies[i])));
                    }
                    if (armies.Count > shown) sb.Append(" …");
                    UnityEngine.Debug.Log("[经济][军队] 命名完成：共 " + armies.Count + " 支（兵力合计 " + troops
                        + "），本次改名 " + renamed + " 支｜" + sb.ToString());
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

        /// <summary>面板显示用的军队名：优先读游戏里的名字（已被我们改成"&lt;城市&gt;军"）；
        /// 还没改名时按规则算一个期望名，实在没有就给"无名军"。</summary>
        internal static string LabelOf(Army a)
        {
            if (a == null) return "";
            string name = null;
            try { name = a.data != null ? a.data.name : null; } catch (Exception) { }
            if (string.IsNullOrEmpty(name)) name = DesiredName(a, Suffix());
            if (string.IsNullOrEmpty(name)) name = UIHelpers.L("army_unnamed");
            return name;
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

        /// <summary>显示顺序：按创建顺序（确定性）。</summary>
        private static int CompareByOrdinal(Army x, Army y) => CompareByCreation(x, y);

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
            _buffer.Clear();
        }
    }
}

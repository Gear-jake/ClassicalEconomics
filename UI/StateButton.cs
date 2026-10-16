using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【状态按钮】把工具栏上的**开关型**按钮做成"能看出当前状态"的按钮（2026-10-16 用户要求）。
    ///
    /// 需求原文：「这种开关按钮做成状态按钮，开启的时候显示绿色，不开启的不显示绿色，
    /// 不要做成普通按钮，也不要做成权能按钮。」
    ///
    /// 做法：
    ///   · 按钮仍然是工具栏上的**点击型**按钮（不是权能/不是需要选中再点地图的 GodPower）；
    ///   · 状态仍在：每个被登记的按钮配一个"当前是否开启"的取值函数（状态源的唯一真源）；
    ///   · 开启 ⇒ 图标染成绿色；关闭 ⇒ 恢复原色（白色）。
    ///
    /// 为什么不用原版 ToggleIcon：那套只服务于 `godPower.toggle_name` 的**权能**按钮
    ///（`PowerButton.checkToggleIcon` → `option_asset.isActive()`），而用户明确要求"不要权能按钮"。
    ///
    /// 刷新时机（避免每帧写 UI）：
    ///   ① 点击按钮之后（调用方负责）；
    ///   ② 任何悬浮窗显隐变化之后（<see cref="FloatingWindow"/> 的 Toggle/Show/Hide 统一回调本类）；
    ///   ③ 世界就绪 / 退出世界 / 语言切换（调用方负责）。
    /// </summary>
    internal static class StateButton
    {
        /// <summary>开启态颜色（绿）。用原版配色体系里的正绿，和 HUD 的"正向"色一致。</summary>
        internal static readonly Color OnColor = new Color(0.35f, 0.92f, 0.42f, 1f);
        /// <summary>关闭态颜色（原色：白 ⇒ 图标保持它本来的颜色）。</summary>
        internal static readonly Color OffColor = new Color(1f, 1f, 1f, 1f);

        private sealed class Entry
        {
            internal PowerButton Button;
            internal System.Func<bool> IsOn;
            internal bool LastApplied;
            internal bool HasApplied;
        }

        private static readonly List<Entry> _entries = new List<Entry>(8);

        /// <summary>已登记的按钮数（诊断/门禁用）。</summary>
        internal static int RegisteredCount { get { return _entries.Count; } }

        /// <summary>
        /// 登记一个状态按钮：<paramref name="pIsOn"/> 是"当前是否开启"的**唯一真源**
        ///（例如城市面板按钮传的是 CitySidePanel.AutoMode）。
        /// </summary>
        internal static void Mark(PowerButton pButton, System.Func<bool> pIsOn)
        {
            if (pButton == null || pIsOn == null) return;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Button == pButton) { _entries[i].IsOn = pIsOn; Apply(_entries[i]); return; }
            }
            var e = new Entry { Button = pButton, IsOn = pIsOn, HasApplied = false };
            _entries.Add(e);
            Apply(e);
        }

        /// <summary>刷新全部状态按钮（状态变化后调用；状态没变则不写 UI）。</summary>
        internal static void Refresh()
        {
            for (int i = 0; i < _entries.Count; i++) Apply(_entries[i]);
        }

        /// <summary>世界卸载 / 重新初始化：清空登记（按钮对象随 Tab 一起没了）。</summary>
        internal static void Clear()
        {
            _entries.Clear();
        }

        private static void Apply(Entry pEntry)
        {
            if (pEntry == null || pEntry.Button == null) return;
            bool on;
            try { on = pEntry.IsOn(); }
            catch (System.Exception) { on = false; }
            if (pEntry.HasApplied && pEntry.LastApplied == on) return;   // 状态没变 ⇒ 不碰 UI
            try
            {
                var icon = pEntry.Button.icon;
                if (icon != null) icon.color = on ? OnColor : OffColor;
                pEntry.LastApplied = on;
                pEntry.HasApplied = true;
            }
            catch (System.Exception) { }
        }
    }
}

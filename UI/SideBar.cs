using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Models;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【W6 · 2026-10-18】屏幕**右侧竖列按钮条**（「文3 风格」，用户 2026-10-16 提出）。
    ///
    /// ## 用户原话（契约来源）
    /// 「把现在分散的入口（工具栏图标 + HUD + 各悬浮窗）收敛成屏幕右侧的一条竖列按钮条」：
    ///   1. 第一次点某按钮 ⇒ 打开对应面板；**再点同一个** ⇒ 收回（toggle）；
    ///   2. 已打开 A 时点 B ⇒ **直接切换**成 B（不叠加、不留 A、不用先关 A）；
    ///   3. 竖列贴**屏幕右侧**（原工具栏在左侧）。
    ///
    /// ## 契约（门禁化，见 tools/Test-SideBar.ps1）
    ///   · 同一时刻**至多一个**面板可见（互斥）；
    ///   · 按钮高亮 = 当前打开的面板；关闭后取消高亮（含用 X / Esc 关掉时）；
    ///   · 键盘/工具栏与侧栏点击等价 —— 全部走**同一条** <see cref="TogglePanel"/> 路径；
    ///   · 面板可见状态由**一个**入口维护：本类的 <see cref="_current"/> 是唯一状态源，
    ///     禁止各面板各自记 `_visible` 后互相不知道（<see cref="NotifyClosed"/> 负责回流）。
    ///
    /// ## 不在 W6 范围
    /// 城市面板 / 王国面板 —— 它们**跟随原版窗口自动出现**（用户 2026-10-16 拍板），
    /// 不是"点按钮打开"的那种，硬塞进侧栏会与"跟随原版窗口"这条契约冲突。
    /// </summary>
    internal enum SideBarPanel
    {
        None = 0,
        Hud = 1,
        Cabinet = 2,
        RichList = 3,
        Events = 4,
        NationPick = 5,
    }

    internal static class SideBar
    {
        /// <summary>竖列顺序（自上而下）。</summary>
        private static readonly SideBarPanel[] Order =
        {
            SideBarPanel.Hud, SideBarPanel.Cabinet, SideBarPanel.RichList,
            SideBarPanel.Events, SideBarPanel.NationPick,
        };

        /// <summary>本地化键（按钮短标签）。</summary>
        private static readonly string[] LabelKeys =
        {
            "sidebar_hud", "sidebar_cabinet", "sidebar_rich", "sidebar_events", "sidebar_nation",
        };

        /// <summary>唯一状态源：当前打开的面板（None = 全关）。</summary>
        private static SideBarPanel _current = SideBarPanel.None;

        /// <summary>切换中标志：切换期间面板的 Hide() 回流不得改写状态（防递归/防状态抖动）。</summary>
        private static bool _switching;

        private static RectTransform _root;
        private static Font _font;
        private static float _builtScale = -1f;
        private static readonly Dictionary<SideBarPanel, Image> _bg = new Dictionary<SideBarPanel, Image>();

        private const float ButtonW = 74f;
        private const float ButtonH = 26f;
        private const float ButtonGap = 4f;
        private const float RightMargin = 6f;

        internal static SideBarPanel Current { get { return _current; } }

        /// <summary>当前打开的面板（供诊断/门禁）。</summary>
        internal static int PanelCount { get { return Order.Length; } }

        internal static SideBarPanel PanelAt(int pIndex)
        {
            if (pIndex < 0 || pIndex >= Order.Length) return SideBarPanel.None;
            return Order[pIndex];
        }

        // ───────────────────────── 构建 ─────────────────────────

        /// <summary>幂等构建；ui_scale 变化时重建。由 EconomyUI 在首帧与设置变更后调用。</summary>
        internal static void EnsureBuilt()
        {
            try
            {
                float scale = UnrestConfig.Instance != null ? UnrestConfig.Instance.UiScale : 1.2f;
                scale = Mathf.Clamp(scale, 0.8f, 1.6f);
                if (_root != null && Mathf.Abs(_builtScale - scale) < 0.001f) return;
                Build(scale);
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏构建失败（不影响其余 UI）: " + e.Message);
            }
        }

        private static void Build(float pScale)
        {
            _font = LocalizedTextManager.current_font;
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            if (_root != null) { UnityEngine.Object.Destroy(_root.gameObject); _root = null; }
            _bg.Clear();

            var go = new GameObject("EconomySideBar", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            UIHelpers.SetupCanvas(canvas, 32500f);          // 高于所有自建窗口（HUD 32000 级）
            _root = go.GetComponent<RectTransform>();
            _root.SetParent(null, false);

            float h = ButtonH * pScale;
            float w = ButtonW * pScale;
            float gap = ButtonGap * pScale;
            float total = Order.Length * h + (Order.Length - 1) * gap;

            for (int i = 0; i < Order.Length; i++)
            {
                SideBarPanel id = Order[i];
                var btn = UIHelpers.CreateButton(UIHelpers.L(LabelKeys[i]), _root, w, h, _font,
                    UIStyles.PanelBg, Fs(11f, pScale));
                // 点击与键盘走**同一条**路径：只调 TogglePanel，禁止在按钮里直接调面板的 Toggle
                btn.onClick.AddListener(() => TogglePanel(id));
                var rt = btn.GetComponent<RectTransform>();
                // 贴屏幕右侧、垂直居中：anchor/pivot 都在右中，y 从中心向上排
                rt.anchorMin = new Vector2(1f, 0.5f);
                rt.anchorMax = new Vector2(1f, 0.5f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.anchoredPosition = new Vector2(-RightMargin, total * 0.5f - h * 0.5f - i * (h + gap));
                var img = btn.GetComponent<Image>();
                if (img != null) _bg[id] = img;
            }
            _builtScale = pScale;
            RefreshHighlight();
            UnityEngine.Debug.Log("[ClassicalEconomics] W6 侧栏已构建：右侧竖列 " + Order.Length + " 项（互斥 + toggle + 高亮）");
        }

        private static float Fs(float size, float scale) { return size * scale; }

        // ───────────────────────── 状态机（唯一入口） ─────────────────────────

        /// <summary>
        /// **唯一**的开关入口：点击 / 键盘 / 工具栏按钮全部走这里（禁止两套逻辑）。
        /// 语义：点已打开的面板 ⇒ 收回；点别的面板 ⇒ 直接切换（先关旧的，不叠加）。
        /// </summary>
        internal static void TogglePanel(SideBarPanel pId)
        {
            if (pId == SideBarPanel.None) { HideAll(); return; }
            if (_current == pId) { HideAll(); return; }     // 再点同一个 ⇒ 收回
            ShowPanel(pId);                                 // 点别的 ⇒ 切换
        }

        /// <summary>打开指定面板（互斥：先关掉其余全部）。</summary>
        internal static void ShowPanel(SideBarPanel pId)
        {
            if (pId == SideBarPanel.None) { HideAll(); return; }
            _switching = true;
            try
            {
                HideAllInternal();
                var w = WindowOf(pId);
                if (w != null)
                {
                    w.Show();
                    _current = w.IsVisible ? pId : SideBarPanel.None;
                }
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏打开面板失败: " + e.Message);
                _current = SideBarPanel.None;
            }
            finally
            {
                _switching = false;
                RefreshHighlight();
            }
        }

        /// <summary>全部收回。</summary>
        internal static void HideAll()
        {
            _switching = true;
            try { HideAllInternal(); }
            finally { _switching = false; RefreshHighlight(); }
        }

        private static void HideAllInternal()
        {
            for (int i = 0; i < Order.Length; i++)
            {
                var w = WindowOf(Order[i]);
                if (w != null && w.IsVisible) w.Hide();
            }
            _current = SideBarPanel.None;
        }

        /// <summary>
        /// 面板自己关了（X 按钮 / Esc / 世界卸载）⇒ 回流状态与高亮。
        /// 由 <see cref="FloatingWindow.Hide"/> 调用；切换期间（<see cref="_switching"/>）不响应。
        /// </summary>
        internal static void NotifyClosed(FloatingWindow pWindow)
        {
            if (_switching || pWindow == null) return;
            var id = IdOf(pWindow);
            if (id == SideBarPanel.None) return;
            if (_current == id)
            {
                _current = SideBarPanel.None;
                RefreshHighlight();
            }
        }

        /// <summary>该面板当前是否"由侧栏打开且可见"（状态按钮/门禁的唯一判据）。</summary>
        internal static bool IsOpen(SideBarPanel pId)
        {
            if (_current != pId) return false;
            var w = WindowOf(pId);
            return w != null && w.IsVisible;
        }

        // ───────────────────────── 映射与高亮 ─────────────────────────

        internal static SideBarPanel IdOf(FloatingWindow pWindow)
        {
            if (pWindow == null) return SideBarPanel.None;
            if (pWindow is EconomyHUD) return SideBarPanel.Hud;
            if (pWindow is CabinetWindow) return SideBarPanel.Cabinet;
            if (pWindow is RichListWindow) return SideBarPanel.RichList;
            if (pWindow is EventWindow) return SideBarPanel.Events;
            if (pWindow is NationPickWindow) return SideBarPanel.NationPick;
            return SideBarPanel.None;
        }

        private static FloatingWindow WindowOf(SideBarPanel pId)
        {
            switch (pId)
            {
                case SideBarPanel.Hud: return EconomyHUD.Instance;
                case SideBarPanel.Cabinet: return CabinetWindow.Instance;
                case SideBarPanel.RichList: return RichListWindow.Instance;
                case SideBarPanel.Events: return EventWindow.Instance;
                case SideBarPanel.NationPick: return NationPickWindow.Instance;
                default: return null;
            }
        }

        /// <summary>高亮 = 当前打开的面板（绿）；其余原色。状态没变也照写（成本极低且避免漏刷）。</summary>
        internal static void RefreshHighlight()
        {
            for (int i = 0; i < Order.Length; i++)
            {
                Image img;
                if (!_bg.TryGetValue(Order[i], out img) || img == null) continue;
                img.color = IsOpen(Order[i]) ? StateButton.OnColor : StateButton.OffColor;
            }
        }

        /// <summary>世界卸载 / UI 重建：清状态与按钮引用（不销毁面板本身，面板各自管生命周期）。</summary>
        internal static void Clear()
        {
            _current = SideBarPanel.None;
            _bg.Clear();
            if (_root != null) { UnityEngine.Object.Destroy(_root.gameObject); _root = null; }
            _builtScale = -1f;
        }
    }
}

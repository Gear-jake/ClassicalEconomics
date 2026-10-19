using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using EconomyMod.Core;
using EconomyMod.Models;
using EconomyMod.Services;

namespace EconomyMod.UI
{
    /// <summary>侧栏可打开的面板（互斥状态机的取值域）。</summary>
    internal enum SideBarPanel
    {
        None = 0,
        Hud = 1,
        Cabinet = 2,
        RichList = 3,
        Events = 4,
        NationPick = 5,
        Settings = 6,
    }

    /// <summary>侧栏条目类型：面板（互斥+高亮）/ 动作（点一次就完）/ 开关（高亮=开）。</summary>
    internal enum SideBarKind { Panel, Action, Switch }

    /// <summary>
    /// 【W6.2 · 2026-10-18】屏幕右侧竖列按钮条 v2。
    ///
    /// ## 用户 2026-10-18 的选定（原话）
    ///   · 「效果不错，有点小，而且没有动画，我是想适配手机和电脑的，同时减少 tab 内的按钮」
    ///   · 尺寸：**1-C 图标化大按钮（40px 图标 + 文字）**
    ///   · 动画：**2-B 切换面板交叉淡入** + **2-D 侧栏滑入**
    ///   · 形态：**3-B 可折叠**（收起成细条 + 箭头，**手机默认收起**）
    ///   · tab：**只留权能和模组设置，其他都放入侧栏**
    ///   · 附加：**分组 + 细分隔线**、**长按显示说明**（手机没有 hover）
    ///   · 手机：模组已实测可直接在手机上跑（只需响应式 + 触控，无需额外加载器工作）
    ///
    /// ## 契约（门禁化，见 tools/Test-SideBar.ps1）
    ///   · 同一时刻**至多一个**面板可见（互斥）；点已开的面板 ⇒ 收回；点别的 ⇒ 直接切换；
    ///   · 高亮 = 当前打开的面板 / 开关为开；关闭（含 X / Esc）后取消高亮；
    ///   · 键盘 / tab / 侧栏点击**全部**走 <see cref="TogglePanel"/> 这一条路径；
    ///   · 可见状态由 <see cref="_current"/> 一个入口维护；
    ///   · 尺寸按屏分级（手机 120×48 / 桌面 96×40，图标 40 / 32），并叠加 `ui_scale` 与安全区；
    ///   · 动画只走 <see cref="UIFx"/>（可关；关掉立刻落终态）。
    ///
    /// ## 不在范围
    /// 城市面板 / 王国面板本身（跟随原版窗口自动出现，用户 2026-10-16 拍板）—— 它们在侧栏里只作为**开关**出现。
    /// </summary>
    internal static class SideBar
    {
        // ───────────────────────── 条目定义 ─────────────────────────

        private sealed class Entry
        {
            internal string Id;
            internal string Icon;          // "vanilla:ui/Icons/xxx" 或 mod Icons/ 下的名字
            internal string LabelKey;
            internal string DescKey;
            internal int Group;            // 0 面板 / 1 国家 / 2 系统
            internal SideBarKind Kind;
            internal SideBarPanel Panel;
            internal Action Fire;
            internal Func<bool> IsOn;
            internal Func<bool> Visible;   // 玩法关掉时隐藏该条目（不留死入口）
        }

        // 分组用细分隔线表达（用户选定「分组 + 细分隔线」）；组名进长按说明，不占竖列空间。

        private static List<Entry> _entries;

        private static List<Entry> Entries()
        {
            if (_entries != null) return _entries;
            _entries = new List<Entry>
            {
                // ① 面板类
                new Entry { Id = "hud", Icon = "vanilla:ui/Icons/iconResPie", LabelKey = "sidebar_hud",
                    DescKey = "sidebar_hud_desc", Group = 0, Kind = SideBarKind.Panel, Panel = SideBarPanel.Hud },
                new Entry { Id = "cabinet", Icon = "vanilla:ui/Icons/iconKings", LabelKey = "sidebar_cabinet",
                    DescKey = "sidebar_cabinet_desc", Group = 0, Kind = SideBarKind.Panel, Panel = SideBarPanel.Cabinet },
                new Entry { Id = "richlist", Icon = "vanilla:ui/Icons/iconCrown", LabelKey = "sidebar_rich",
                    DescKey = "sidebar_rich_desc", Group = 0, Kind = SideBarKind.Panel, Panel = SideBarPanel.RichList },
                new Entry { Id = "events", Icon = "vanilla:ui/Icons/iconPlotList", LabelKey = "sidebar_events",
                    DescKey = "sidebar_events_desc", Group = 0, Kind = SideBarKind.Panel, Panel = SideBarPanel.Events },
                // 【2026-10-18 用户要求】控制力地图：开关型（开=地图上按控制力着色 + 图例）
                new Entry { Id = "controlmap", Icon = "controlmap", LabelKey = "sidebar_controlmap",
                    DescKey = "sidebar_controlmap_desc", Group = 0, Kind = SideBarKind.Switch,
                    Fire = () => ControlMapMode.Toggle(), IsOn = () => ControlMapMode.IsOn },

                // ② 国家类
                new Entry { Id = "nation", Icon = "vanilla:ui/Icons/iconKingdomList", LabelKey = "sidebar_nation",
                    DescKey = "sidebar_nation_desc", Group = 1, Kind = SideBarKind.Panel, Panel = SideBarPanel.NationPick,
                    Visible = () => UnrestConfig.Instance == null || UnrestConfig.Instance.NationPlayEnabled },
                new Entry { Id = "citypanel", Icon = "vanilla:ui/Icons/iconCity", LabelKey = "sidebar_city_panel",
                    DescKey = "sidebar_city_panel_desc", Group = 1, Kind = SideBarKind.Switch,
                    Fire = () => CitySidePanel.ToggleAuto(), IsOn = () => CitySidePanel.AutoMode },
                new Entry { Id = "kingdompanel", Icon = "vanilla:ui/Icons/iconKingdom", LabelKey = "sidebar_kingdom_panel",
                    DescKey = "sidebar_kingdom_panel_desc", Group = 1, Kind = SideBarKind.Switch,
                    Fire = () => KingdomSidePanel.ToggleAuto(), IsOn = () => KingdomSidePanel.AutoMode },

                // ③ 系统类（原 tab 上的按钮全部搬到这里 —— 用户：tab 只留权能和模组设置）
                new Entry { Id = "collect", Icon = "vanilla:ui/Icons/iconTax", LabelKey = "sidebar_collect",
                    DescKey = "sidebar_collect_desc", Group = 2, Kind = SideBarKind.Action,
                    Fire = () => EconomyModMain.ManualCollect() },
                new Entry { Id = "phase", Icon = "vanilla:ui/Icons/iconPlay", LabelKey = "sidebar_phase",
                    DescKey = "sidebar_phase_desc", Group = 2, Kind = SideBarKind.Action, Fire = CyclePhase },
                new Entry { Id = "clear", Icon = "trash", LabelKey = "sidebar_clear",
                    DescKey = "sidebar_clear_desc", Group = 2, Kind = SideBarKind.Action,
                    Fire = () => { HistoryService.ClearHistory(); EconomyUI.RefreshOverview(true); } },
                new Entry { Id = "reset", Icon = "reset", LabelKey = "sidebar_reset",
                    DescKey = "sidebar_reset_desc", Group = 2, Kind = SideBarKind.Action,
                    Fire = () => EconomyHUD.Instance?.ResetLayout() },
                new Entry { Id = "settings", Icon = "settings", LabelKey = "sidebar_settings",
                    DescKey = "sidebar_settings_desc", Group = 2, Kind = SideBarKind.Panel, Panel = SideBarPanel.Settings },
            };
            return _entries;
        }

        private static void CyclePhase()
        {
            EconomyPhase next;
            switch (EconomyCycleModulator.CurrentPhase)
            {
                case EconomyPhase.Boom: next = EconomyPhase.Recession; break;
                case EconomyPhase.Recession: next = EconomyPhase.Depression; break;
                case EconomyPhase.Depression: next = EconomyPhase.Recovery; break;
                default: next = EconomyPhase.Boom; break;
            }
            EconomyCycleModulator.SetPhaseManual(next);
            EconomyUI.RefreshOverview(true);
        }

        // ───────────────────────── 状态（唯一来源） ─────────────────────────

        private static SideBarPanel _current = SideBarPanel.None;
        private static bool _switching;
        private static bool _collapsed;

        internal static SideBarPanel Current { get { return _current; } }
        internal static int PanelCount { get { return Entries().Count; } }
        internal static bool Collapsed { get { return _collapsed; } }

        // ───────────────────────── 构建 ─────────────────────────

        private static RectTransform _root;      // 画布根
        private static RectTransform _bar;       // 竖列容器（滑动动画作用于它）
        private static Font _font;
        private static float _builtScale = -1f;
        private static int _builtTier = -1;
        private static readonly Dictionary<string, Image> _bg = new Dictionary<string, Image>();
        private static readonly Dictionary<string, Text> _label = new Dictionary<string, Text>();
        private static readonly Dictionary<string, Button> _btn = new Dictionary<string, Button>();
        private static bool _settling;
        private static GameObject _strip;        // 收起态：右边缘细条
        private static Image _stripArrow;
        private static GameObject _collapseBtn;   // 展开态顶部的「收回」箭头（用户 2026-10-18：只有打开箭头、没法回收）
        private static RectTransform _tip;       // 长按说明气泡
        private static Text _tipText;

        private const float PhoneButtonW = 120f, PhoneButtonH = 48f, PhoneIcon = 40f, PhoneLabel = 14f, PhoneGap = 6f;
        private const float DeskButtonW = 96f, DeskButtonH = 40f, DeskIcon = 32f, DeskLabel = 12f, DeskGap = 5f;
        private const float PadX = 6f, PadY = 8f;
        private const float StripW = 14f;

        /// <summary>屏分级：手机（高 DPI）/ 桌面。用户要求同时适配两端。</summary>
        internal static bool IsPhoneTier()
        {
            try
            {
                if (Screen.dpi >= 250f) return true;                      // 手机/平板：DPI 判定最稳
                if (Screen.dpi <= 0f) return Mathf.Min(Screen.width, Screen.height) < 900;
                return false;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>安全区右内缩（刘海/圆角屏），换算到画布坐标。</summary>
        private static float SafeRightInset()
        {
            try
            {
                var sa = Screen.safeArea;
                float rightGap = Mathf.Max(0f, Screen.width - (sa.x + sa.width));
                if (rightGap <= 1f) return 0f;
                float scale = Screen.height > 0 ? (1080f / Screen.height) : 1f;
                return Mathf.Clamp(rightGap * scale, 0f, 120f);
            }
            catch (System.Exception) { return 0f; }
        }

        internal static void EnsureBuilt()
        {
            try
            {
                float scale = UnrestConfig.Instance != null ? UnrestConfig.Instance.UiScale : 1.2f;
                scale = Mathf.Clamp(scale, 0.8f, 1.6f);
                int tier = IsPhoneTier() ? 1 : 0;
                if (_root != null && Mathf.Abs(_builtScale - scale) < 0.001f && _builtTier == tier) return;
                Build(scale, tier);
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏构建失败（不影响其余 UI）: " + e.Message);
            }
        }

        /// <summary>
        /// 【2026-10-19 修·切语言后侧栏还是旧语言】侧栏按钮的文案只在 <see cref="Build"/> 里写过一次
        /// （`txt.text = UIHelpers.L(pEntry.LabelKey)`），而 `Build` 只在"缩放/档位变化"或首次构建时跑 ——
        /// 于是游戏语言一变，HUD/内阁/事件窗都换成新语言了，**侧栏还留着旧语言**（实机复现：俄语会话下侧栏仍是中文）。
        ///
        /// 这里按入口表把已有 Text 逐个重写：不重建 GameObject、不动布局/图标/回调，
        /// 因此不会闪、不会丢状态，成本也只是 N 次字典查表（N = 侧栏条目数，≈13）。
        /// 长按说明气泡不用管：<see cref="ShowTip"/> 每次显示时才取词，本来就是新语言。
        /// </summary>
        internal static void Relocalize()
        {
            try
            {
                if (_root == null) return;                 // 没构建过就无需刷新（下次构建自然是新语言）
                var entries = Entries();
                for (int i = 0; i < entries.Count; i++)
                {
                    Text t;
                    if (_label.TryGetValue(entries[i].Id, out t) && t != null)
                        t.text = UIHelpers.L(entries[i].LabelKey);
                }
                if (_collapseBtn != null)
                {
                    var ct = _collapseBtn.GetComponentInChildren<Text>();
                    if (ct != null) ct.text = UIHelpers.L("sidebar_collapse");
                }
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏本地化刷新失败（不影响功能）: " + e.Message);
            }
        }

        private static void Build(float pScale, int pTier)
        {
            _font = LocalizedTextManager.current_font;
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            if (_root != null) { UnityEngine.Object.Destroy(_root.gameObject); _root = null; }
            _bg.Clear(); _label.Clear(); _btn.Clear();

            var go = new GameObject("EconomySideBar", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            UIHelpers.SetupCanvas(go.GetComponent<Canvas>(), 32500f);
            _root = go.GetComponent<RectTransform>();
            _root.SetParent(null, false);

            bool phone = pTier == 1;
            float bw = (phone ? PhoneButtonW : DeskButtonW) * pScale;
            float bh = (phone ? PhoneButtonH : DeskButtonH) * pScale;
            float icon = (phone ? PhoneIcon : DeskIcon) * pScale;
            float label = (phone ? PhoneLabel : DeskLabel) * pScale;
            float gap = (phone ? PhoneGap : DeskGap) * pScale;
            float padY = PadY * pScale;
            float padX = PadX * pScale;
            float inset = SafeRightInset();

            var entries = new List<Entry>();
            for (int i = 0; i < Entries().Count; i++)
            {
                var e0 = Entries()[i];
                bool vis = true;
                try { if (e0.Visible != null) vis = e0.Visible(); } catch (System.Exception) { vis = true; }
                if (vis) entries.Add(e0);
            }
            float collapseH = 22f * pScale;   // 顶部「收回」箭头那一行
            float total = padY * 2f + collapseH + gap;
            int lastGroup = -1;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Group != lastGroup) { total += gap + 7f * pScale + gap; lastGroup = entries[i].Group; }
                total += bh + gap;
            }
            total -= gap;

            var barGo = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            _bar = barGo.GetComponent<RectTransform>();
            _bar.SetParent(_root, false);
            _bar.anchorMin = new Vector2(1f, 0.5f);
            _bar.anchorMax = new Vector2(1f, 0.5f);
            _bar.pivot = new Vector2(1f, 0.5f);
            _bar.sizeDelta = new Vector2(bw + padX * 2f, total);
            _bar.anchoredPosition = new Vector2(-(6f + inset), 0f);
            var barBg = barGo.GetComponent<Image>();
            barBg.color = new Color(0.03f, 0.04f, 0.07f, phone ? 0.55f : 0.42f);   // 手机更实一点，保证可读
            barBg.raycastTarget = false;

            // 【2026-10-18 修·用户截图"有些重合了"】条目必须从顶部「收回」按钮**下方**开始排：
            // 背景板顶部先被 collapseH 占掉，再留 padY 边距与一个 gap，否则两者重叠 (collapseH − padY)。
            float y = total * 0.5f - padY - collapseH - gap;
            lastGroup = -1;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.Group != lastGroup)
                {
                    if (lastGroup >= 0)
                    {
                        y -= gap;
                        var divGo = new GameObject("Div_" + e.Group, typeof(RectTransform), typeof(Image));
                        var drt = divGo.GetComponent<RectTransform>();
                        drt.SetParent(_bar, false);
                        drt.anchorMin = new Vector2(0.5f, 0.5f);
                        drt.anchorMax = new Vector2(0.5f, 0.5f);
                        drt.pivot = new Vector2(0.5f, 0.5f);
                        drt.sizeDelta = new Vector2(bw * 0.8f, 1.5f);
                        drt.anchoredPosition = new Vector2(0f, y - 3f * pScale);
                        var dimg = divGo.GetComponent<Image>();
                        dimg.color = UIStyles.DividerGold;
                        dimg.raycastTarget = false;
                        y -= 7f * pScale + gap;
                    }
                    lastGroup = e.Group;
                }
                // 【2026-10-18 修】y 是这一行的**顶边**：按钮锚点是中心，所以要减半个高度。
                // 原先直接把 y 当中心用 ⇒ 首行顶边比背景板上沿高出 (bh/2 − padY)（桌面档约 38px），
                // 实机表现为「按钮戳出侧栏背景板」（用户截图：略微错位）。
                BuildEntryButton(e, bw, bh, icon, label, pScale, y - bh * 0.5f);
                y -= bh + gap;
            }

            BuildCollapseButton(bw, collapseH, pScale);
            BuildStrip(bh, pScale, inset);
            BuildTip(pScale);

            _builtScale = pScale;
            _builtTier = pTier;
            _collapsed = UiPrefs.ResolveStartCollapsed(phone);
            ApplyCollapsed(true);
            UnityEngine.Debug.Log("[ClassicalEconomics] W6 侧栏 v2 已构建：" + entries.Count + " 项 / "
                + (phone ? "手机档" : "桌面档") + " / 图标化大按钮 / 可折叠 / 动画=" + (UIFx.AnimationsEnabled ? "开" : "关"));
        }

        private static void BuildEntryButton(Entry pEntry, float bw, float bh, float iconSize, float labelSize, float scale, float y)
        {
            var btn = UIHelpers.CreateButton(string.Empty, _bar, bw, bh, _font, UIStyles.CardBg, labelSize);
            var rt = btn.GetComponent<RectTransform>();
            // 【2026-10-18】横向不写死尺寸：左右各留 padX 跟随背景板内宽 ⇒ 结构上不可能偏心。
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(PadX * scale, y - bh * 0.5f);
            rt.offsetMax = new Vector2(-PadX * scale, y + bh * 0.5f);
            _bg[pEntry.Id] = btn.GetComponent<Image>();
            _btn[pEntry.Id] = btn;

            // 图标（原版 Resources 或 mod Icons/；取不到就只显示文字，功能不受影响）
            var spr = SideBarIcon.Get(pEntry.Icon);
            if (spr != null)
            {
                var icoGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                var irt = icoGo.GetComponent<RectTransform>();
                irt.SetParent(btn.transform, false);
                irt.anchorMin = new Vector2(0f, 0.5f);
                irt.anchorMax = new Vector2(0f, 0.5f);
                irt.pivot = new Vector2(0f, 0.5f);
                irt.sizeDelta = new Vector2(iconSize, iconSize);
                irt.anchoredPosition = new Vector2(6f * scale, 0f);
                var img = icoGo.GetComponent<Image>();
                img.sprite = spr;
                img.preserveAspect = true;
                img.raycastTarget = false;
            }

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var trt = txtGo.GetComponent<RectTransform>();
            trt.SetParent(btn.transform, false);
            trt.anchorMin = new Vector2(0f, 0f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.offsetMin = new Vector2(iconSize + 10f * scale, 0f);
            trt.offsetMax = new Vector2(-6f * scale, 0f);
            var txt = txtGo.GetComponent<Text>();
            txt.text = UIHelpers.L(pEntry.LabelKey);
            txt.font = _font;
            txt.fontSize = Mathf.RoundToInt(labelSize);
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;   // 长语言（俄/德）不换行
            txt.raycastTarget = false;
            _label[pEntry.Id] = txt;

            var fx = btn.gameObject.AddComponent<SideBarButtonFx>();
            fx.Bind(pEntry.Id, pEntry.DescKey);
            btn.onClick.AddListener(() => OnEntryClicked(pEntry));
        }

        /// <summary>
        /// 展开态顶部的「收回」箭头：点它把侧栏收到右边缘细条。
        /// 用户 2026-10-18 反馈「无法点击回收箭头，只有打开箭头」—— 收起态有展开箭头，
        /// 展开态却只能进设置窗口点「立即收起/展开」，这条补上对称的入口。
        /// </summary>
        private static void BuildCollapseButton(float bw, float h, float scale)
        {
            var go = new GameObject("CollapseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_bar, false);
            rt.anchorMin = new Vector2(0f, 1f);        // 贴背景板顶部，横向跟随内宽
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            float top = 8f * scale;                     // 与背景板顶边留出边距
            rt.offsetMin = new Vector2(PadX * scale, -top - h);
            rt.offsetMax = new Vector2(-PadX * scale, -top);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.08f, 0.09f, 0.14f, 0.9f);
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => SetCollapsed(true));
            _collapseBtn = go;

            var arrow = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
            var art = arrow.GetComponent<RectTransform>();
            art.SetParent(go.transform, false);
            art.anchorMin = new Vector2(1f, 0.5f);     // 箭头靠右（指向右 = 收回方向）
            art.anchorMax = new Vector2(1f, 0.5f);
            art.pivot = new Vector2(1f, 0.5f);
            art.sizeDelta = new Vector2(10f * scale, 14f * scale);
            art.anchoredPosition = new Vector2(-4f * scale, 0f);
            var aimg = arrow.GetComponent<Image>();
            aimg.sprite = SideBarIcon.Get("chevron_right");
            aimg.preserveAspect = true;
            aimg.raycastTarget = false;

            var txt = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var trt = txt.GetComponent<RectTransform>();
            trt.SetParent(go.transform, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f * scale, 0f);
            trt.offsetMax = new Vector2(-18f * scale, 0f);
            var label = txt.GetComponent<Text>();
            label.text = UIHelpers.L("sidebar_collapse");
            label.font = _font;
            label.fontSize = Mathf.RoundToInt(10f * scale);
            label.color = UIStyles.TextSecondary;
            label.alignment = TextAnchor.MiddleRight;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.raycastTarget = false;
        }

        private static void BuildStrip(float bh, float scale, float inset)
        {
            var go = new GameObject("Strip", typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_root, false);
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(StripW * scale, bh * 3f);
            rt.anchoredPosition = new Vector2(-(6f + inset), 0f);   // 【2026-10-18】与背景板同偏移，收起/展开不跳
            var img = go.GetComponent<Image>();
            img.color = new Color(0.06f, 0.07f, 0.11f, 0.85f);
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => SetCollapsed(false));
            _strip = go;

            var arrow = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
            var art = arrow.GetComponent<RectTransform>();
            art.SetParent(go.transform, false);
            art.anchorMin = new Vector2(0.5f, 0.5f);
            art.anchorMax = new Vector2(0.5f, 0.5f);
            art.pivot = new Vector2(0.5f, 0.5f);
            art.sizeDelta = new Vector2(10f * scale, 16f * scale);
            var aimg = arrow.GetComponent<Image>();
            aimg.sprite = SideBarIcon.Get("chevron");
            aimg.preserveAspect = true;
            aimg.raycastTarget = false;
            _stripArrow = aimg;
        }

        private static void BuildTip(float scale)
        {
            var go = new GameObject("Tip", typeof(RectTransform), typeof(Image));
            _tip = go.GetComponent<RectTransform>();
            _tip.SetParent(_root, false);
            _tip.anchorMin = new Vector2(1f, 0.5f);
            _tip.anchorMax = new Vector2(1f, 0.5f);
            _tip.pivot = new Vector2(1f, 0.5f);
            _tip.sizeDelta = new Vector2(220f * scale, 56f * scale);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.05f, 0.06f, 0.1f, 0.96f);
            bg.raycastTarget = false;

            var t = new GameObject("TipText", typeof(RectTransform), typeof(Text));
            var trt = t.GetComponent<RectTransform>();
            trt.SetParent(go.transform, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 6f); trt.offsetMax = new Vector2(-8f, -6f);
            _tipText = t.GetComponent<Text>();
            _tipText.font = _font;
            _tipText.fontSize = Mathf.RoundToInt(11f * scale);
            _tipText.color = UIStyles.TextSecondary;
            _tipText.alignment = TextAnchor.MiddleLeft;
            _tipText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _tipText.verticalOverflow = VerticalWrapMode.Overflow;
            _tipText.raycastTarget = false;
            go.SetActive(false);
        }

        // ───────────────────────── 折叠 ─────────────────────────

        /// <summary>收起/展开（用户：可折叠，手机默认收起）。</summary>
        internal static void SetCollapsed(bool pCollapsed)
        {
            if (_collapsed == pCollapsed) return;
            _collapsed = pCollapsed;
            UiPrefs.SideBarCollapsed = pCollapsed;
            UiPrefs.Save();
            ApplyCollapsed(false);
        }

        internal static void ToggleCollapsed() { SetCollapsed(!_collapsed); }

        private static void ApplyCollapsed(bool instant)
        {
            if (_bar == null) return;
            if (_strip != null) _strip.SetActive(_collapsed);
            if (_collapseBtn != null) _collapseBtn.SetActive(!_collapsed);   // 展开态才需要「收回」箭头
            var entries = Entries();
            for (int i = 0; i < entries.Count; i++)
            {
                Image img;
                if (_bg.TryGetValue(entries[i].Id, out img) && img != null)
                    img.transform.parent.gameObject.SetActive(!_collapsed);
            }
            if (_stripArrow != null) _stripArrow.sprite = SideBarIcon.Get(_collapsed ? "chevron" : "chevron_right");
            float targetX = _collapsed ? (_bar.sizeDelta.x - StripW) : 0f;
            float fromX = _bar.anchoredPosition.x;
            if (instant || !UIFx.AnimationsEnabled) _bar.anchoredPosition = new Vector2(targetX, _bar.anchoredPosition.y);
            else UIFx.SlideX(_bar, fromX, targetX);
            RefreshHighlight();
        }

        // ───────────────────────── 点击与长按 ─────────────────────────

        private static void OnEntryClicked(Entry pEntry)
        {
            try
            {
                if (SideBarButtonFx.ConsumeLongPress(pEntry.Id)) return;   // 长按只看说明，不触发动作
                // 年度结算在途时禁用「立即采集/切换阶段」（与旧 tab 按钮同一条不变量）
                if (_settling && (pEntry.Id == "collect" || pEntry.Id == "phase")) return;
                if (pEntry.Kind == SideBarKind.Panel) TogglePanel(pEntry.Panel);
                else if (pEntry.Fire != null) pEntry.Fire();
                StateButton.Refresh();
                RefreshHighlight();
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏条目点击失败(" + pEntry.Id + "): " + e.Message);
            }
        }

        /// <summary>长按/悬停显示说明（手机没有 hover）。由 <see cref="SideBarButtonFx"/> 调用。</summary>
        internal static void ShowTip(string pDescKey, RectTransform pButton)
        {
            try
            {
                if (_tip == null || _tipText == null) return;
                _tipText.text = UIHelpers.L(pDescKey);
                float y = _bar != null ? _bar.anchoredPosition.y : 0f;
                if (pButton != null) y += pButton.anchoredPosition.y;
                float x = _bar != null ? -(_bar.sizeDelta.x + 8f) : -220f;
                _tip.anchoredPosition = new Vector2(x, y);
                _tip.gameObject.SetActive(true);
            }
            catch (System.Exception) { }
        }

        internal static void HideTip()
        {
            try { if (_tip != null) _tip.gameObject.SetActive(false); } catch (System.Exception) { }
        }

        // ───────────────────────── 状态机（唯一入口） ─────────────────────────

        internal static void TogglePanel(SideBarPanel pId)
        {
            if (pId == SideBarPanel.None) { HideAll(); return; }
            if (_current == pId) { HideAll(); return; }     // 再点同一个 ⇒ 收回
            ShowPanel(pId);                                 // 点别的 ⇒ 切换
        }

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

        internal static void HideAll()
        {
            _switching = true;
            try { HideAllInternal(); }
            finally { _switching = false; RefreshHighlight(); }
        }

        private static void HideAllInternal()
        {
            for (int p = 1; p <= 6; p++)
            {
                var w = WindowOf((SideBarPanel)p);
                if (w != null && w.IsVisible) w.Hide();
            }
            _current = SideBarPanel.None;
        }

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
            if (pWindow is SettingsWindow) return SideBarPanel.Settings;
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
                case SideBarPanel.Settings: return SettingsWindow.Instance;
                default: return null;
            }
        }

        /// <summary>高亮：面板 = 当前打开；开关 = 当前为开；动作 = 不高亮。</summary>
        internal static void RefreshHighlight()
        {
            var entries = Entries();
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                Image img;
                if (!_bg.TryGetValue(e.Id, out img) || img == null) continue;
                bool on = false;
                if (e.Kind == SideBarKind.Panel) on = IsOpen(e.Panel);
                else if (e.Kind == SideBarKind.Switch)
                {
                    try { on = e.IsOn != null && e.IsOn(); } catch (System.Exception) { on = false; }
                }
                Color c = on ? StateButton.OnColor : StateButton.OffColor;
                c.a = on ? 0.95f : 0.85f;
                img.color = c;
            }
        }

        /// <summary>年度结算在途：禁用「立即采集/切换阶段」（原 tab 按钮的行为，搬到侧栏后不变量不变）。</summary>
        internal static void SetSettling(bool pSettling)
        {
            _settling = pSettling;
            string[] ids = { "collect", "phase" };
            for (int i = 0; i < ids.Length; i++)
            {
                Button b;
                if (_btn.TryGetValue(ids[i], out b) && b != null) b.interactable = !pSettling;
            }
        }

        internal static void Clear()
        {
            _current = SideBarPanel.None;
            _collapsed = false;
            _bg.Clear(); _label.Clear(); _btn.Clear();
            if (_root != null) { UnityEngine.Object.Destroy(_root.gameObject); _root = null; }
            _bar = null; _strip = null; _tip = null; _tipText = null; _stripArrow = null; _collapseBtn = null;
            _builtScale = -1f; _builtTier = -1;
        }
    }

    /// <summary>侧栏图标解析：`vanilla:` 前缀走原版 Resources，其余走 mod 的 Icons/ 目录。</summary>
    internal static class SideBarIcon
    {
        private static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        private static readonly HashSet<string> _failed = new HashSet<string>();

        internal static Sprite Get(string pName)
        {
            if (string.IsNullOrEmpty(pName)) return null;
            Sprite s;
            if (_cache.TryGetValue(pName, out s)) return s;
            if (_failed.Contains(pName)) return null;
            try
            {
                if (pName.StartsWith("vanilla:", StringComparison.Ordinal))
                {
                    string path = pName.Substring("vanilla:".Length);
                    // 原版资源目录大小写在游戏源码里两种写法都出现过 → 逐个候选试，避免大小写踩空
                    string[] candidates = { path, path.ToLowerInvariant(), SwapIconCase(path) };
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        if (string.IsNullOrEmpty(candidates[i])) continue;
                        s = SpriteTextureLoader.getSprite(candidates[i]);
                        if (s != null) { _cache[pName] = s; return s; }
                    }
                    _failed.Add(pName);
                    UnityEngine.Debug.LogWarning("[ClassicalEconomics] 原版图标未取到（该按钮只显示文字）: " + path);
                    return null;
                }
                s = IconLoader.Get(pName);
                if (s != null) { _cache[pName] = s; return s; }
                _failed.Add(pName);
                return null;
            }
            catch (System.Exception) { _failed.Add(pName); return null; }
        }

        private static string SwapIconCase(string pPath)
        {
            try
            {
                if (pPath.Contains("/Icons/")) return pPath.Replace("/Icons/", "/icons/");
                if (pPath.Contains("/icons/")) return pPath.Replace("/icons/", "/Icons/");
                return null;
            }
            catch (System.Exception) { return null; }
        }
    }

    /// <summary>
    /// 侧栏按钮的指针反馈 + **长按显示说明**（用户要求：手机没有 hover）。
    /// 长按 0.6s 弹出说明气泡；长按触发后**抑制这次点击**（只读说明，不误触动作）。
    /// </summary>
    internal sealed class SideBarButtonFx : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerEnterHandler
    {
        private const float LongPressSeconds = 0.6f;
        private static readonly HashSet<string> _longPressed = new HashSet<string>();

        private string _id;
        private string _descKey;
        private float _downAt = -1f;
        private bool _fired;

        internal void Bind(string pId, string pDescKey) { _id = pId; _descKey = pDescKey; }

        /// <summary>取走「这次点击来自长按」的标记（取走即清，不影响下一次点击）。</summary>
        internal static bool ConsumeLongPress(string pId)
        {
            if (pId == null) return false;
            bool was = _longPressed.Contains(pId);
            if (was) _longPressed.Remove(pId);
            return was;
        }

        public void OnPointerDown(PointerEventData pEvent)
        {
            _downAt = Time.unscaledTime;
            _fired = false;
        }

        public void OnPointerEnter(PointerEventData pEvent)
        {
            if (!SideBar.IsPhoneTier()) SideBar.ShowTip(_descKey, transform as RectTransform);   // 桌面 hover 也显示
        }

        public void OnPointerExit(PointerEventData pEvent)
        {
            _downAt = -1f;
            SideBar.HideTip();
        }

        public void OnPointerUp(PointerEventData pEvent)
        {
            if (_downAt > 0f && !_fired && (Time.unscaledTime - _downAt) >= LongPressSeconds)
                _longPressed.Add(_id);           // 抑制紧随其后的 onClick
            _downAt = -1f;
        }

        private void Update()
        {
            if (_downAt <= 0f || _fired) return;
            if ((Time.unscaledTime - _downAt) < LongPressSeconds) return;
            _fired = true;
            _longPressed.Add(_id);               // 手指不动也要抑制这次点击
            SideBar.ShowTip(_descKey, transform as RectTransform);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using EconomyMod.Core;
using EconomyMod.Core.Nation;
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

    /// <summary>侧栏条目类型：面板（面板类互斥 / 常驻类可并存，两者都高亮）/ 动作（点一次就完）/ 开关（高亮=开）。</summary>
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
    ///   · **面板类**（内阁 cabinet / 富豪榜 richlist / 事件流 events / 国家选择 nation / 设置 settings）
    ///     同一时刻**至多一个**可见；点已开的面板 ⇒ 收回；点别的 ⇒ 直接切换；
    ///   · **常驻类**（HUD hud / 城市面板 citypanel / 王国面板 kingdompanel / 控制力图例 controlmap）
    ///     **不参与互斥**：可以和任意面板同时存在；开关它不影响其它常驻类与当前面板；
    ///     ——【2-B 2026-11 · 用户第 7 条需求「那就允许并存」】原先全互斥 ⇒ 「看数据(HUD)」与
    ///     「下命令(内阁)」不能并存，对扮演国家领导人是致命的；
    ///   · 常驻类的开合写进 `Services\UiPrefs.cs`（ui_prefs.json），读档/重启后按偏好恢复；
    ///   · 高亮 = 当前打开的面板 / 常驻类可见 / 开关为开；关闭（含 X / Esc）后取消高亮；
    ///   · 键盘 / tab / 侧栏点击**全部**走 <see cref="TogglePanel"/> 这一条路径；
    ///   · 面板类的可见状态由 <see cref="_current"/> 一个入口维护；常驻类以**窗口自身可见性**为准。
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
            /// <summary>【0-E】不可用谓词：返回**原因 locale 键**（非空 = 该条目当前不可用，置灰且不响应点击）；
            /// null = 可用。与 <see cref="Visible"/> 分工：Visible 是"这个入口该不该出现"，
            /// BlockedReasonKey 是"出现了但现在点不了，为什么"（长按说明会把原因显示出来）。</summary>
            internal Func<string> BlockedReasonKey;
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
                // 【2026-11-29 用户要求】「内阁」按钮删除：新内阁直接从王国面板进入，不再占侧栏一格。
                new Entry { Id = "richlist", Icon = "vanilla:ui/Icons/iconCrown", LabelKey = "sidebar_rich",
                    DescKey = "sidebar_rich_desc", Group = 0, Kind = SideBarKind.Panel, Panel = SideBarPanel.RichList },
                new Entry { Id = "events", Icon = "vanilla:ui/Icons/iconPlotList", LabelKey = "sidebar_events",
                    DescKey = "sidebar_events_desc", Group = 0, Kind = SideBarKind.Panel, Panel = SideBarPanel.Events },
                // 【2026-10-18 用户要求】控制力地图：开关型（开=地图上按控制力着色 + 图例）
                new Entry { Id = "controlmap", Icon = "controlmap", LabelKey = "sidebar_controlmap",
                    DescKey = "sidebar_controlmap_desc", Group = 0, Kind = SideBarKind.Switch,
                    Fire = () => ControlMapMode.Toggle(), IsOn = () => ControlMapMode.IsOn,
                    // 【0-E / 0-C 交接】控制力未启用时本条目不只要 toast，还要**外观置灰且点不动**：
                    // 谓词直接复用 ControlMapMode.IsAllowed（与 SetOn 内的门控同源，不会两套口径）。
                    BlockedReasonKey = () =>
                    {
                        string r = null;
                        return ControlMapMode.IsAllowed(out r)
                            ? null
                            : (string.IsNullOrEmpty(r) ? "controlmap_disabled" : r);
                    } },

                // ② 国家类
                new Entry { Id = "nation", Icon = "vanilla:ui/Icons/iconKingdomList", LabelKey = "sidebar_nation",
                    DescKey = "sidebar_nation_desc", Group = 1, Kind = SideBarKind.Panel, Panel = SideBarPanel.NationPick,
                    // 【2026-11-30 用户要求】点这个按钮进入"点选国家"模式，不再弹选择框
                    Fire = () => NationPickMode.Toggle(),
                    Visible = () => UnrestConfig.Instance == null || UnrestConfig.Instance.NationPlayEnabled },
                new Entry { Id = "citypanel", Icon = "vanilla:ui/Icons/iconCity", LabelKey = "sidebar_city_panel",
                    DescKey = "sidebar_city_panel_desc", Group = 1, Kind = SideBarKind.Switch,
                    // 【2-B】常驻类开关：开合立刻落盘（读档/重启后恢复），且**只影响它自己**
                    Fire = () =>
                    {
                        CitySidePanel.ToggleAuto();
                        UiPrefs.CityPanelAuto = CitySidePanel.AutoMode;
                        UiPrefs.Save();
                    },
                    IsOn = () => CitySidePanel.AutoMode },
                // 【2026-11-29 用户要求】「王国面板」开关按钮删除（原版窗口自己会出现，按钮多余）。
                new Entry { Id = "kingdompanel_disabled", Icon = "vanilla:ui/Icons/iconKingdom", LabelKey = "sidebar_kingdom_panel",
                    DescKey = "sidebar_kingdom_panel_desc", Group = 1, Kind = SideBarKind.Switch, Visible = () => false,
                    Fire = () =>
                    {
                        if (ScrollWindow.isCurrentWindow("kingdom"))
                        {
                            var current = ScrollWindow.getCurrentWindow();
                            if (current != null) current.setActive(false, "right", "right", false, false);
                        }
                        else if (SelectedMetas.selected_kingdom != null) ScrollWindow.showWindow("kingdom");

                    },
                    IsOn = () => ScrollWindow.isCurrentWindow("kingdom") },

                // ③ 系统类（原 tab 上的按钮全部搬到这里 —— 用户：tab 只留权能和模组设置）
                // 【0-E】四个系统动作全部改走 NationCommand（统一命令门 + 回执）；
                //        结算期不再是"点了什么都不发生"，而是给一句本地化原因。
                new Entry { Id = "collect", Icon = "vanilla:ui/Icons/iconTax", LabelKey = "sidebar_collect",
                    DescKey = "sidebar_collect_desc", Group = 2, Kind = SideBarKind.Action,
                    Fire = () => NationCommand.Try(NationAction.ManualCollect),
                    BlockedReasonKey = SettlingBlocked },
                new Entry { Id = "phase", Icon = "vanilla:ui/Icons/iconPlay", LabelKey = "sidebar_phase",
                    DescKey = "sidebar_phase_desc", Group = 2, Kind = SideBarKind.Action,
                    Fire = () => { if (NationCommand.Try(NationAction.CyclePhase).Ok) EconomyUI.RefreshOverview(true); },
                    BlockedReasonKey = SettlingBlocked },
                new Entry { Id = "clear", Icon = "trash", LabelKey = "sidebar_clear",
                    DescKey = "sidebar_clear_desc", Group = 2, Kind = SideBarKind.Action,
                    Fire = () =>
                    {
                        if (NationCommand.Try(NationAction.ClearHistory).Ok) EconomyUI.RefreshOverview(true);
                    } },
                new Entry { Id = "reset", Icon = "reset", LabelKey = "sidebar_reset",
                    DescKey = "sidebar_reset_desc", Group = 2, Kind = SideBarKind.Action,
                    // 纯 UI 动作（无引擎状态、无失败模式）⇒ 有意**不**经过命令门（门只收口会改游戏状态的动作）
                    Fire = () => EconomyHUD.Instance?.ResetLayout() },
                new Entry { Id = "settings", Icon = "settings", LabelKey = "sidebar_settings",
                    DescKey = "sidebar_settings_desc", Group = 2, Kind = SideBarKind.Panel, Panel = SideBarPanel.Settings },
            };
            return _entries;
        }

        /// <summary>【0-E】结算期不可用谓词（collect / phase 共用）：返回原因键或 null。
        /// 与 <see cref="SetSettling"/> 的按钮禁用**同源**（都读 <see cref="_settling"/>），
        /// 但这里让"为什么点不动"能通过长按说明显示出来。</summary>
        private static string SettlingBlocked()
        {
            return _settling ? "settling_marker" : null;
        }

        /// <summary>【0-E】条目当前是否可用（不可用时按钮置灰且不响应点击）。</summary>
        private static bool EntryAvailable(Entry pEntry)
        {
            if (pEntry == null || pEntry.BlockedReasonKey == null) return true;
            try { return string.IsNullOrEmpty(pEntry.BlockedReasonKey()); } catch (System.Exception) { return true; }
        }

        /// <summary>【0-E】条目不可用的原因键（可用时 null）。</summary>
        private static string BlockedReason(Entry pEntry)
        {
            if (pEntry == null || pEntry.BlockedReasonKey == null) return null;
            try { return pEntry.BlockedReasonKey(); } catch (System.Exception) { return null; }
        }

        /// <summary>按 Id 找条目（长按说明需要据此判断"这条现在为什么点不动"）。</summary>
        private static Entry EntryOf(string pId)
        {
            if (string.IsNullOrEmpty(pId)) return null;
            var entries = Entries();
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].Id, pId, StringComparison.Ordinal)) return entries[i];
            }
            return null;
        }

        // ───────────────────────── 状态（唯一来源） ─────────────────────────

        /// <summary>
        /// 面板类（**互斥**）：同一时刻至多一个可见。
        /// 【2-B 2026-11 · 用户第 7 条「那就允许并存」】这把"互斥"从"全部面板"收窄到**这一类**：
        /// 内阁/富豪榜/事件流/国家选择/设置都是"占满一块屏幕、彼此抢注意力"的大窗，同时开没有意义；
        /// 而 HUD/城市面板/王国面板/控制力图例是"贴边常驻"的信息层，必须能与它们并存。
        /// </summary>
        private static readonly SideBarPanel[] ExclusivePanels =
        {
            SideBarPanel.Cabinet, SideBarPanel.RichList, SideBarPanel.Events,
            SideBarPanel.NationPick, SideBarPanel.Settings,
        };

        /// <summary>
        /// 常驻类（**可并存**）：不参与互斥，可以与任意面板/任意其它常驻类同时可见。
        /// 开关它只影响它自己（门禁断言：关一个常驻类不得顺手关掉面板类或别的常驻类）。
        /// </summary>
        private static readonly SideBarPanel[] ResidentPanels =
        {
            SideBarPanel.Hud,
        };

        /// <summary>面板类独占状态（唯一来源）：None = 没有面板类可见。</summary>
        private static SideBarPanel _current = SideBarPanel.None;
        private static bool _switching;
        private static bool _collapsed;
        /// <summary>常驻类偏好恢复的重入保护（SyncResidentPrefs 里会 Show/Hide 窗口，
        /// 而 Hide 会回调 NotifyClosed → RefreshHighlight → SyncResidentPrefs，必须挡一层）。</summary>
        private static bool _syncingResidents;

        internal static SideBarPanel Current { get { return _current; } }

        /// <summary>该面板是否属于**面板类**（互斥集合）。</summary>
        internal static bool IsExclusive(SideBarPanel pId)
        {
            for (int i = 0; i < ExclusivePanels.Length; i++)
                if (ExclusivePanels[i] == pId) return true;
            return false;
        }

        /// <summary>该面板是否属于**常驻类**（不参与互斥，可与任意面板并存）。</summary>
        internal static bool IsResident(SideBarPanel pId)
        {
            for (int i = 0; i < ResidentPanels.Length; i++)
                if (ResidentPanels[i] == pId) return true;
            return false;
        }
        internal static int PanelCount { get { return Entries().Count; } }
        internal static bool Collapsed { get { return _collapsed; } }
        /// <summary>
        /// 滚动内容的当前 y（画布单位）：条目按钮用它判断"按下期间列表有没有被滑走"
        /// （滑走了 ⇒ 抬手不算点击，见 <see cref="SideBarButtonFx"/>）。只读一个 float，无分配。
        /// </summary>
        internal static float ContentY() { return _bar != null ? _bar.anchoredPosition.y : 0f; }

        // ───────────────────────── 构建 ─────────────────────────

        private static RectTransform _root;      // 画布根
        private static RectTransform _bar;       // 条目容器（滚动内容）
        private static Font _font;
        private static float _builtScale = -1f;
        private static int _builtTier = -1;
        // ── 【2026-10-19 用户：「侧边栏对于手机还是小，可以再加个滚动条吗，这样 ui 大小就可以
        //      继续增加而不用担心按键被放在框外了」】竖直滚动（视口 + 滚动条）──
        private static RectTransform _scrollRoot;  // 视口：ScrollRect + RectMask2D（收起滑动作用在它身上）
        private static Scrollbar _scrollbar;
        private static GameObject _scrollbarGo;
        private static bool _scrollNeeded;         // 内容高于视口 ⇒ 显示滚动条（**构建时算一次**，不每帧算）
        private static float _builtCanvasH = -1f;  // 画布高度（窗口/分辨率变化 ⇒ 重建，手机转屏也走这条）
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
        /// <summary>视口上下各留的边距（侧栏不贴屏幕边：手机圆角/刘海与系统手势条都在这条带里）。</summary>
        private const float VerticalMargin = 12f;
        /// <summary>滚动条宽度 / 它离面板右内缘的距离。</summary>
        private const float ScrollbarW = 8f, ScrollbarPad = 3f;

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
                // 上限随 ui_scale 提到 3.0（2026-10-19 用户要求）；放大后条目超出视口也能滚到
                scale = Mathf.Clamp(scale, 0.8f, 3.0f);
                int tier = IsPhoneTier() ? 1 : 0;
                float canvasH = CanvasHeight();
                // 【2026-10-19】可视高度也进构建键：视口高按画布高度算上限，窗口缩放/手机转屏
                // 都会改变它；不等它，滚动条会在"换个可视高度"之后仍然按旧高度算（条目就又跑出框）。
                if (_root != null && Mathf.Abs(_builtScale - scale) < 0.001f && _builtTier == tier
                    && Mathf.Abs(_builtCanvasH - canvasH) < 1f) return;
                Build(scale, tier);
                // 【2-B】构建完成后按偏好恢复常驻类（HUD 可见性 / 两块侧面板的自动跟随）
                SyncResidentPrefs();
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏构建失败（不影响其余 UI）: " + e.Message);
            }
        }

        /// <summary>
        /// 画布高度（**布局单位**，即屏幕上真正放得下的高度）：滚动视口的高度上限由它决定。
        ///
        /// 【2026-10-19 修·ui_scale=3.0 下侧栏比屏幕还高】不能读 `canvas.scaleFactor` / 画布 rect：
        /// `Build()` **每次重建都会新建画布**，而 CanvasScaler 是在它自己的 Update（下一帧）才落值的 ——
        /// 构建那一帧读到的永远是"未缩放"状态。实机 [UnitDiag]：
        ///   `Screen=2560x1459 dpi=192 canvasScaleFactor=1 rect=2560x1459 localScale=1`
        /// 而真实缩放因子是 **1.342**（同一份实测两处独立印证：布局单位 135 的行距在屏幕上占 181 px、
        /// 钉顶的「收回」行算 93 单位却落在屏幕上方 125 px；1.342 也正是本分辨率下 CanvasScaler 公式的值）。
        /// 只信 rect ⇒ `available` 高估 1.34 倍 ⇒ 夹过之后面板仍超屏：实机「收回」行 y=-0.086（屏幕上方外）、
        /// 最底部条目 y=1.014（下方外），滚到底也点不到。
        ///
        /// 所以这里**按 CanvasScaler 自己的配置复算**（ScaleWithScreenSize + match / Expand / Shrink +
        /// 手工 scaleFactor，与 CanvasScaler.Handle 同一套公式，参考分辨率直接从组件上读、不写死）。
        /// 只在构建一个批次里调用，不进帧循环。
        /// </summary>
        private static float CanvasHeight()
        {
            try
            {
                float sf = 1f;
                var sc = _root != null ? _root.GetComponent<CanvasScaler>() : null;
                if (sc != null && sc.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize
                    && Screen.width > 0 && Screen.height > 0)
                {
                    float refW = Mathf.Max(1f, sc.referenceResolution.x);
                    float refH = Mathf.Max(1f, sc.referenceResolution.y);
                    float logW = Mathf.Log((float)Screen.width / refW, 2f);
                    float logH = Mathf.Log((float)Screen.height / refH, 2f);
                    float k;
                    if (sc.screenMatchMode == CanvasScaler.ScreenMatchMode.Expand) k = Mathf.Min(logW, logH);
                    else if (sc.screenMatchMode == CanvasScaler.ScreenMatchMode.Shrink) k = Mathf.Max(logW, logH);
                    else k = Mathf.Lerp(logW, logH, sc.matchWidthOrHeight);
                    sf = Mathf.Pow(2f, k) * (sc.scaleFactor > 0.01f ? sc.scaleFactor : 1f);
                }
                else if (sc != null && sc.scaleFactor > 0.01f)
                {
                    sf = sc.scaleFactor;                      // ConstantPixelSize 等模式：用组件上的值
                }
                float units = Screen.height / (sf > 0.01f ? sf : 1f);
                return units > 1f ? units : 1080f;
            }
            catch (System.Exception) { return 1080f; }
        }

        // 【2026-10-19 架构改造】原来的 `Relocalize()`（切语言后手工把每个 Label 的 text 重写一遍）
        // **已删除**：侧栏文案现在由**原版 `LocalizedText` 组件**拥有 —— 见 `BuildEntryButton` 里的
        // `UIHelpers.AttachLocalized(txt, pEntry.LabelKey)`。切语言时
        // `PatchLocalizedTextRefresh`（挂在 `LocalizedTextManager.setLanguage` 的 Postfix）会在
        // 游戏重建语言表之后的**同一帧**重注入我们的键并调 `updateTexts()`，
        // 由游戏自己的流程把文案刷成新语言 ⇒ 不再需要每处记着挂刷新钩子（上次漏掉侧栏就是这类坑）。
        // 长按说明气泡（ShowTip）本来每次显示时才取词，无需处理。

        private static void Build(float pScale, int pTier)
        {
            _font = LocalizedTextManager.current_font;
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            if (_root != null) { UnityEngine.Object.Destroy(_root.gameObject); _root = null; }
            _bg.Clear(); _label.Clear(); _btn.Clear();

            var go = new GameObject("EconomySideBar", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            UIHelpers.SetupCanvas(go.GetComponent<Canvas>(), 32500f);
            try { go.AddComponent<KingdomAutoOpen>(); } catch (System.Exception) { }   // 单击王国即开面板
            _root = go.GetComponent<RectTransform>();
            _root.SetParent(null, false);
            // 【单位诊断·2026-10-19】ui_scale=3.0 实机看到"布局单位 135 的行距在屏幕上占 181 px"
            // （≈1.342 倍 = 本分辨率下 CanvasScaler 公式值），但**同一帧**读 `canvas.scaleFactor` 却是 1、
            // rect 却是屏幕像素 —— 因为 Build() 每次新建画布、CanvasScaler 下一帧才落值。
            // 夹取公式因此改为"按 scaler 配置复算"（见 CanvasHeight）；这行日志留作实机核对。
            try
            {
                var cv0 = go.GetComponent<Canvas>();
                UnityEngine.Debug.Log("[ClassicalEconomics][UnitDiag] Screen=" + Screen.width + "x" + Screen.height
                    + " dpi=" + Screen.dpi.ToString("0.#")
                    + " canvasScaleFactor=" + (cv0 != null ? cv0.scaleFactor.ToString("0.####") : "?")
                    + " rect=" + _root.rect.width.ToString("0.#") + "x" + _root.rect.height.ToString("0.#")
                    + " localScale=" + _root.localScale.y.ToString("0.####")
                    + " ⇒ 复算布局高=" + CanvasHeight().ToString("0.#"));
            }
            catch (System.Exception) { }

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

            // ── 视口（竖直滚动容器）────────────────────────────────────────────
            // 【2026-10-19】内容高于可视高度时只显示一屏 + 滚动条，而不是把条目甩到屏幕外：
            //   · 视口高 = min(内容高, 画布高 − 上下边距) ⇒ 条目永远落在屏幕内（可达、可点）；
            //   · 内容（Bar）保持"完整内容高度"，ScrollRect 只挪它的 y ⇒ 原有的手写 y 布局一行没改；
            //   · 滚动条可见性 = `_scrollNeeded`，**在构建时算一次**（内容高度构建时就定了），
            //     所以侧栏没有任何每帧布局回调（门禁 resident-sidebar-must-not-recompute-every-frame）。
            float verticalMargin = VerticalMargin * pScale;
            float available = CanvasHeight() - 2f * verticalMargin;
            float viewH = Mathf.Min(total, available);
            _scrollNeeded = total > viewH + 0.5f;

            var viewGo = new GameObject("ScrollRoot", typeof(RectTransform), typeof(Image),
                typeof(ScrollRect), typeof(RectMask2D));
            _scrollRoot = viewGo.GetComponent<RectTransform>();
            _scrollRoot.SetParent(_root, false);
            _scrollRoot.anchorMin = new Vector2(1f, 0.5f);
            _scrollRoot.anchorMax = new Vector2(1f, 0.5f);
            _scrollRoot.pivot = new Vector2(1f, 0.5f);
            _scrollRoot.sizeDelta = new Vector2(bw + padX * 2f, viewH);
            _scrollRoot.anchoredPosition = new Vector2(-(6f + inset), 0f);   // 与收起细条同一偏移，收起/展开不跳
            // 这张图只当"滚轮命中区"：α=1/255（肉眼不可见，但 raycastTarget 有效 —— α=0 在 Unity 里
            // 仍然是有效命中，可见性只影响观感）。指针落在侧栏上时滚轮滚侧栏，不再去缩放地图。
            var viewImg = viewGo.GetComponent<Image>();
            viewImg.color = new Color(0f, 0f, 0f, 1f / 255f);
            viewImg.raycastTarget = true;

            var barGo = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            _bar = barGo.GetComponent<RectTransform>();
            _bar.SetParent(_scrollRoot, false);
            _bar.anchorMin = new Vector2(0f, 1f);      // 内容：横向铺满视口，纵向 = 完整内容高度
            _bar.anchorMax = new Vector2(1f, 1f);
            _bar.pivot = new Vector2(0.5f, 1f);
            _bar.sizeDelta = new Vector2(0f, total);   // 内容高度**唯一来源**：与 _scrollNeeded 同一个 total
            _bar.anchoredPosition = Vector2.zero;      // 顶部对齐 ⇒ 打开时就在最上面一条
            var barBg = barGo.GetComponent<Image>();
            barBg.color = new Color(0.03f, 0.04f, 0.07f, phone ? 0.55f : 0.42f);   // 手机更实一点，保证可读
            barBg.raycastTarget = false;

            var sr = viewGo.GetComponent<ScrollRect>();
            sr.content = _bar;
            sr.viewport = _scrollRoot;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;   // 不许拖出界 ⇒ 条目不会被"拖丢"在框外
            sr.inertia = true;
            sr.scrollSensitivity = 30f * pScale;                 // UI 越大，一格滚得越多（手指/滚轮同一口）
            BuildScrollbar(pScale, collapseH + gap);
            sr.verticalScrollbar = _scrollbar;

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
            _builtCanvasH = CanvasHeight();
            _collapsed = UiPrefs.ResolveStartCollapsed(phone);
            ApplyCollapsed(true);
            UnityEngine.Debug.Log("[ClassicalEconomics] W6 侧栏 v2 已构建：" + entries.Count + " 项 / "
                + (phone ? "手机档" : "桌面档") + " / 缩放=" + pScale.ToString("0.##") + " / 图标化大按钮 / 可折叠 / 动画=" + (UIFx.AnimationsEnabled ? "开" : "关")
                + " / 画布高=" + CanvasHeight().ToString("0.#") + " 内容高=" + total.ToString("0.#") + " 视口高=" + viewH.ToString("0.#")
                + (_scrollNeeded ? " ⇒ 可滚动" : " ⇒ 一屏放得下") + " / 滚动条=" + (_scrollNeeded ? "显示" : "隐藏")
                + " / 滚动条素材=" + SideBarScrollSkin.Describe());
        }

        /// <summary>
        /// 竖直滚动条：贴在视口**右内缘**、浮在内容之上（和本体窗口一样不占内容宽度），
        /// 轨道从"顶部收回按钮那一行"之下开始 —— 否则滚动条会盖住收回箭头的右半边。
        ///
        /// 外观优先取本体窗口预制体里的滚动条素材（<see cref="SideBarScrollSkin"/>）；
        /// 取不到才回退成与侧栏底板同一族的扁平深色块（侧栏本身就是扁平深色，不引入新风格）。
        /// 不需要滚动时整条 `SetActive(false)` ⇒ **不占位**（原版 ScrollWindow 的习惯：
        /// 内容不满一屏就把滚动条收起来，见 ScrollWindow.toggleScrollbar）。
        /// 轨道不接收点击（按钮的整块区域仍然可点），只有把手可拖 —— 触屏拖滚动条走这里。
        /// </summary>
        private static void BuildScrollbar(float scale, float topInset)
        {
            float w = ScrollbarW * scale;
            float pad = ScrollbarPad * scale;
            var go = new GameObject("Scrollbar Vertical", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            _scrollbarGo = go;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_scrollRoot, false);
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.offsetMin = new Vector2(-(w + pad), pad);
            rt.offsetMax = new Vector2(-pad, -(topInset + pad));
            var track = go.GetComponent<Image>();
            track.color = SideBarScrollSkin.TrackColor;
            track.raycastTarget = false;                 // 轨道不吃点击：条目整块区域仍可点

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            var hrt = handleGo.GetComponent<RectTransform>();
            hrt.SetParent(go.transform, false);
            hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero; hrt.offsetMax = Vector2.zero;
            var handle = handleGo.GetComponent<Image>();
            Sprite h = SideBarScrollSkin.HandleSprite;
            if (h != null)
            {
                handle.sprite = h;
                // 本体素材自带 border 就按 9-slice 拉伸（手柄会随"内容/视口"比例变长短）
                handle.type = h.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            }
            handle.color = SideBarScrollSkin.HandleColor;
            handle.raycastTarget = true;                 // 把手可拖（触屏/鼠标都能拖）

            var sc = go.GetComponent<Scrollbar>();
            sc.direction = Scrollbar.Direction.BottomToTop;   // 值 1 = 顶部（与 ScrollRect 的归一化位置一致）
            sc.handleRect = hrt;
            sc.targetGraphic = handle;
            sc.transition = Selectable.Transition.None;       // 别让 Selectable 的状态色盖掉本体素材的颜色
            _scrollbar = sc;
            go.SetActive(_scrollNeeded && !_collapsed);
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
            // 【2026-10-19 架构改造】静态 key 文案交给原版 LocalizedText 组件（切语言由游戏流程刷新）；
            // 组件挂不上（异常）才退回自己取词写 text 的兜底。
            if (!UIHelpers.AttachLocalized(txt, pEntry.LabelKey))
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
            // 【0-E】建好即应用一次"可用性"（不可用条目从一开始就是灰的，不用等下一次高亮刷新）
            ApplyAvailability(pEntry, btn, _bg[pEntry.Id]);
        }

        /// <summary>
        /// 展开态顶部的「收回」箭头：点它把侧栏收到右边缘细条。
        /// 用户 2026-10-18 反馈「无法点击回收箭头，只有打开箭头」—— 收起态有展开箭头，
        /// 展开态却只能进设置窗口点「立即收起/展开」，这条补上对称的入口。
        ///
        /// 【2026-10-19 滚动改造】父级是**视口**而不是内容条：条目会滚动，但「收回」必须一直在。
        /// 内容条顶部本来就为它留了 collapseH（见 Build 里的 y 起点），滚到中段时条目从它**下面**穿过。
        /// </summary>
        private static void BuildCollapseButton(float bw, float h, float scale)
        {
            var go = new GameObject("CollapseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_scrollRoot, false);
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
            if (!UIHelpers.AttachLocalized(label, "sidebar_collapse"))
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
            if (_scrollRoot == null) return;
            if (_strip != null) _strip.SetActive(_collapsed);
            if (_collapseBtn != null) _collapseBtn.SetActive(!_collapsed);   // 展开态才需要「收回」箭头
            // 收起态只剩右边缘细条 ⇒ 滚动条一并收起（不需要滚动时也不显示：内容不满一屏就不占位）
            if (_scrollbarGo != null) _scrollbarGo.SetActive(_scrollNeeded && !_collapsed);
            var entries = Entries();
            for (int i = 0; i < entries.Count; i++)
            {
                Image img;
                if (_bg.TryGetValue(entries[i].Id, out img) && img != null)
                    img.transform.parent.gameObject.SetActive(!_collapsed);
            }
            if (_stripArrow != null) _stripArrow.sprite = SideBarIcon.Get(_collapsed ? "chevron" : "chevron_right");
            float targetX = _collapsed ? (_scrollRoot.sizeDelta.x - StripW) : 0f;
            float fromX = _scrollRoot.anchoredPosition.x;
            if (instant || !UIFx.AnimationsEnabled) _scrollRoot.anchoredPosition = new Vector2(targetX, _scrollRoot.anchoredPosition.y);
            else UIFx.SlideX(_scrollRoot, fromX, targetX);
            RefreshHighlight();
        }

        // ───────────────────────── 点击与长按 ─────────────────────────

        private static void OnEntryClicked(Entry pEntry)
        {
            try
            {
                if (SideBarButtonFx.ConsumeLongPress(pEntry.Id)) return;   // 长按只看说明，不触发动作
                if (SideBarButtonFx.ConsumeDrag(pEntry.Id)) return;        // 拖动滚动（触屏滑/滚轮）不误触条目
                // 【0-E】结算期的"collect/phase 特判"已删除：规则并入 NationCommand 统一命令门，
                //   被拒时会给一句本地化原因（旧实现在这里静默 return，玩家以为按钮坏了）。
                //   按钮本身也会因为 BlockedReasonKey 置灰而点不动，这里再兜一层。
                if (!EntryAvailable(pEntry))
                {
                    string why = BlockedReason(pEntry);
                    if (!string.IsNullOrEmpty(why)) GameHelpers.NotifyLocalized(why);
                    return;
                }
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

        /// <summary>
        /// 长按/悬停显示说明（手机没有 hover）。由 <see cref="SideBarButtonFx"/> 调用。
        ///
        /// 【2026-10-19 滚动改造】气泡位置改成取按钮在**画布里的真实坐标**：
        /// 内容会滚动、父级也从"屏幕右侧居中"换成了"视口内的内容条"，继续按
        /// `_bar.anchoredPosition.y + 按钮相对位置` 相加会算错（滚过之后气泡跑到别处）。
        /// 再夹一次屏幕上下边界（条目贴边时气泡不跑出屏幕）。显示时才计算，不是每帧。
        /// </summary>
        internal static void ShowTip(string pDescKey, RectTransform pButton)
        {
            try
            {
                if (_tip == null || _tipText == null) return;
                // 【0-E】条目不可用时，长按说明改为显示**原因**（玩家能问出"为什么这条是灰的"）。
                // 说明键与条目一一对应：先按 DescKey 反查条目，再取 BlockedReasonKey。
                string tipKey = pDescKey;
                var entries = Entries();
                for (int i = 0; i < entries.Count; i++)
                {
                    if (!string.Equals(entries[i].DescKey, pDescKey, StringComparison.Ordinal)) continue;
                    string why = BlockedReason(entries[i]);
                    if (!string.IsNullOrEmpty(why)) tipKey = why;
                    break;
                }
                _tipText.text = UIHelpers.L(tipKey);
                float y = 0f;
                if (pButton != null && _root != null)
                    y = _root.InverseTransformPoint(pButton.TransformPoint(pButton.rect.center)).y;
                float half = _tip.sizeDelta.y * 0.5f;
                float canvasH = CanvasHeight();
                y = Mathf.Clamp(y, -canvasH * 0.5f + half + 4f, canvasH * 0.5f - half - 4f);
                float x = _scrollRoot != null ? -(_scrollRoot.sizeDelta.x + 8f) : -220f;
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
            if (IsResident(pId)) { ToggleResident(pId); return; }   // 常驻类：只动它自己，绝不动其它窗口
            if (_current == pId) { HideExclusive(); return; }       // 面板类：再点同一个 ⇒ 收回
            ShowPanel(pId);                                         // 面板类：点别的 ⇒ 切换
        }

        internal static void ShowPanel(SideBarPanel pId)
        {
            if (pId == SideBarPanel.None) { HideAll(); return; }
            _switching = true;
            try
            {
                if (IsResident(pId))
                {
                    // 常驻类：**只显示它自己** —— 不隐藏面板类，也不隐藏别的常驻类（可并存）
                    ShowResident(pId);
                }
                else if (IsExclusive(pId))
                {
                    HideExclusiveInternal();   // 面板类互斥：先收掉其它面板类（常驻类一概不动）
                    var w = WindowOf(pId);
                    if (w != null)
                    {
                        w.Show();
                        _current = w.IsVisible ? pId : SideBarPanel.None;
                    }
                }
                // 既不在常驻集合也不在互斥集合的 id ⇒ 什么都不做（fail-closed：
                // 新增 SideBarPanel 时忘了登记集合，表现是"点了没反应"，而不是悄悄挤掉别的面板）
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

        // ── 常驻类：显示 / 隐藏 / 切换（每个动作只动自己 + 立刻写偏好）──

        private static void ShowResident(SideBarPanel pId)
        {
            var w = WindowOf(pId);
            if (w == null) return;
            if (!w.IsVisible) w.Show();
            PersistResident(pId, true);
        }

        private static void HideResident(SideBarPanel pId)
        {
            var w = WindowOf(pId);
            if (w != null && w.IsVisible) w.Hide();
            PersistResident(pId, false);
        }

        private static void ToggleResident(SideBarPanel pId)
        {
            var w = WindowOf(pId);
            if (w == null) return;
            if (w.IsVisible) HideResident(pId);
            else ShowResident(pId);
        }

        /// <summary>常驻类开合立刻落盘（ui_prefs.json）⇒ 读档 / 重开游戏后按偏好恢复。</summary>
        private static void PersistResident(SideBarPanel pId, bool pOn)
        {
            try
            {
                if (pId == SideBarPanel.Hud) UiPrefs.ResidentHud = pOn;
                UiPrefs.Save();
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 把"上次常开"的常驻类恢复到当前世界（幂等：只在内存偏好与真实可见性不一致时才动手）。
        ///
        /// 调用点：<see cref="EnsureBuilt"/> 之后 + <see cref="RefreshHighlight"/> 入口。
        /// 为什么要不止一次：`EconomyModMain` 进世界时会**强制展开一次 HUD**（历史行为，不在本轮
        /// 写作用域内），若玩家偏好是"关着"，只恢复一次会被它盖掉；这里保持幂等复查，下一次刷新就纠回来。
        /// </summary>
        internal static void SyncResidentPrefs()
        {
            if (_syncingResidents) return;
            _syncingResidents = true;
            try
            {
                UiPrefs.Load();
                if (World.world != null)
                {
                    var hud = EconomyHUD.Instance;
                    if (hud != null && UiPrefs.ResidentHud != hud.IsVisible)
                    {
                        if (UiPrefs.ResidentHud) hud.Show();
                        else hud.Hide();
                    }
                }
                if (UiPrefs.CityPanelAuto != CitySidePanel.AutoMode) CitySidePanel.ToggleAuto();
                if (UiPrefs.KingdomPanelAuto != KingdomSidePanel.AutoMode) KingdomSidePanel.ToggleAuto();
            }
            catch (System.Exception) { }
            finally { _syncingResidents = false; }
        }

        /// <summary>收回**面板类**（常驻类一概不动）—— 面板类"再点同一个即收回"走这里。</summary>
        internal static void HideExclusive()
        {
            _switching = true;
            try { HideExclusiveInternal(); }
            finally { _switching = false; RefreshHighlight(); }
        }

        /// <summary>收回全部（面板类 + 常驻类）。只服务"点 None"这类全关语义。</summary>
        internal static void HideAll()
        {
            _switching = true;
            try { HideAllInternal(); }
            finally { _switching = false; RefreshHighlight(); }
        }

        private static void HideAllInternal()
        {
            HideExclusiveInternal();
            HideResidentsInternal();
        }

        /// <summary>只关面板类；`_current` 的唯一写入点就在这条路径上。</summary>
        private static void HideExclusiveInternal()
        {
            for (int i = 0; i < ExclusivePanels.Length; i++)
            {
                var w = WindowOf(ExclusivePanels[i]);
                if (w != null && w.IsVisible) w.Hide();
            }
            _current = SideBarPanel.None;
        }

        /// <summary>只关常驻类。**不得**触碰面板类（门禁断言两条 hide 路径不交叉）。</summary>
        private static void HideResidentsInternal()
        {
            for (int i = 0; i < ResidentPanels.Length; i++)
            {
                var w = WindowOf(ResidentPanels[i]);
                if (w != null && w.IsVisible) w.Hide();
            }
        }

        internal static void NotifyClosed(FloatingWindow pWindow)
        {
            if (_switching || pWindow == null) return;
            var id = IdOf(pWindow);
            if (id == SideBarPanel.None) return;
            if (IsResident(id))
            {
                // 常驻类被玩家自己关掉（X / Esc）⇒ 记住"不再常开"；其它窗口一个都不动
                PersistResident(id, false);
                RefreshHighlight();
                return;
            }
            if (_current == id)
            {
                _current = SideBarPanel.None;
                RefreshHighlight();
            }
        }

        /// <summary>
        /// 是否"打开中"（高亮 / StateButton 都用它）。
        /// · 面板类：看 <see cref="_current"/>，并复核窗口可见性（动画在途时状态与可见性可能短暂不同步）；
        /// · 常驻类：**只看窗口自身可见性** —— 它本来就不在互斥状态里，硬套 `_current` 会永远不高亮。
        /// </summary>
        internal static bool IsOpen(SideBarPanel pId)
        {
            if (pId == SideBarPanel.None) return false;
            var w = WindowOf(pId);
            bool visible = w != null && w.IsVisible;
            if (IsResident(pId)) return visible;
            return _current == pId && visible;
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
                case SideBarPanel.Cabinet: return null;   // 旧内阁已停用（改左上角信息栏）
                case SideBarPanel.RichList: return RichListWindow.Instance;
                case SideBarPanel.Events: return EventWindow.Instance;
                case SideBarPanel.NationPick: return NationPickWindow.Instance;
                case SideBarPanel.Settings: return SettingsWindow.Instance;
                default: return null;
            }
        }

        /// <summary>高亮：面板 = 当前打开（面板类看互斥状态、常驻类看窗口可见性）；开关 = 当前为开；动作 = 不高亮。
        /// 不可用条目在此一并置灰。入口先做一次常驻类偏好兜底（幂等，见 <see cref="SyncResidentPrefs"/>）。</summary>
        internal static void RefreshHighlight()
        {
            SyncResidentPrefs();   // 【2-B】常驻类偏好兜底：只在内存偏好与真实可见性不一致时动手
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
                // 【0-E】可用性一并刷新（不可用 ⇒ 置灰 + interactable=false，点不动）
                Button btn;
                if (_btn.TryGetValue(e.Id, out btn)) ApplyAvailability(e, btn, img);
            }
        }

        /// <summary>【0-E】把"可用性"落到按钮上：不可用 ⇒ 变暗 + 不接收点击。
        /// 谓词与长按说明同源（<see cref="BlockedReason"/>），所以灰掉时玩家能问出原因。</summary>
        private static void ApplyAvailability(Entry pEntry, Button pButton, Image pBackground)
        {
            if (pEntry == null || pButton == null) return;
            bool available = EntryAvailable(pEntry);
            pButton.interactable = available;
            if (!available && pBackground != null)
            {
                // 暗灰：与高亮色同源（只降饱和与亮度），不引入新配色
                var c = pBackground.color;
                pBackground.color = new Color(c.r * 0.55f, c.g * 0.55f, c.b * 0.55f, 0.6f);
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
            // 【0-E】同一状态也要反映到"可用性谓词"上：置灰 + 长按说明能说出原因（settling_marker）。
            RefreshHighlight();
        }

        internal static void Clear()
        {
            _current = SideBarPanel.None;
            _collapsed = false;
            _bg.Clear(); _label.Clear(); _btn.Clear();
            if (_root != null) { UnityEngine.Object.Destroy(_root.gameObject); _root = null; }
            _bar = null; _strip = null; _tip = null; _tipText = null; _stripArrow = null; _collapseBtn = null;
            _scrollRoot = null; _scrollbar = null; _scrollbarGo = null;
            _scrollNeeded = false; _builtCanvasH = -1f;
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
    /// 【W6.3 · 2026-10-19】侧栏滚动条素材：优先从**本体窗口预制体**的 Scrollbar 上抽
    /// 轨道 / 把手 的 Sprite 与颜色（UI 风格规范：一切视觉元素取自游戏本体，不自绘），
    /// 抽不到才回退成侧栏本来就在用的扁平深色块（侧栏底板/按钮本来就是扁平色块，
    /// 不算"自造一套皮肤"）。
    ///
    /// 与 <c>VanillaSkin</c> 同一纪律：**只读预制体资源上的组件，从不 Instantiate**
    /// （`Instantiate(prefab, parent, false)` 的第三个参数是 instantiateInWorldSpace，
    /// 不是"是否激活" —— 会激活本体窗口的 Awake/OnEnable，实测 41 次空引用 + 可能暂停游戏）。
    /// 探测只做一次（静态缓存），失败后不再重试，任何异常都只是"用兜底色"。
    /// </summary>
    internal static class SideBarScrollSkin
    {
        private static bool _probed;
        private static Sprite _track;
        private static Sprite _handle;
        private static Color _trackColor = new Color(0.03f, 0.04f, 0.07f, 0.55f);   // 与侧栏底板同族
        private static Color _handleColor = new Color(0.62f, 0.64f, 0.70f, 0.85f);
        private static string _source = "自绘兜底";

        /// <summary>轨道 Sprite；不可用返回 null（用兜底纯色）。</summary>
        internal static Sprite TrackSprite { get { Probe(); return _track; } }
        /// <summary>把手 Sprite；不可用返回 null（用兜底纯色）。</summary>
        internal static Sprite HandleSprite { get { Probe(); return _handle; } }
        internal static Color TrackColor { get { Probe(); return _trackColor; } }
        internal static Color HandleColor { get { Probe(); return _handleColor; } }
        /// <summary>素材来源（进构建日志，便于实机核对到底抽没抽到）。</summary>
        internal static string Describe() { Probe(); return _source; }

        private static void Probe()
        {
            if (_probed) return;
            _probed = true;
            try
            {
                // 与 VanillaSkin 同一个模板窗口（标准列表型窗口，本体滚动条就在这里）
                var prefab = Resources.Load("windows/kingdom", typeof(GameObject)) as GameObject;
                if (prefab == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 滚动条素材：windows/kingdom 未找到（用兜底纯色）");
                    return;
                }
                var bars = prefab.GetComponentsInChildren<Scrollbar>(true);
                var sbDiag = new System.Text.StringBuilder();
                sbDiag.Append("[ClassicalEconomics][ScrollSkinDiag] windows/kingdom 的 Scrollbar 候选 ")
                      .Append(bars.Length).Append(" 个:");
                // 【择优必须挑竖的那条】本体 windows/kingdom 里**横竖各一条**（实机日志实测：
                //   [Scrollbar Horizontal] dir=LeftToRight track=Background（白底不透明）handle=UISprite（白）
                //   [Scrollbar Vertical]   dir=BottomToTop track=ScrollBar_BG（α=0）handle=ScrollBar_Handle_gray
                //                          handleColor=RGBA(0.906,0.325,0.251)=#E75340 —— 正是 ScrollWindow
                //                          在"需要滚动"时给滚动条补的那个色）。
                //   随手取第一条 ⇒ 拿横条的素材去画竖条，观感就是错的（第一版实机日志就是这么暴露的）。
                // 两趟：第 0 趟只要竖条；一条竖的都没有，第 1 趟才退而用横条（保底"至少有本体素材"）。
                for (int pass = 0; pass < 2 && _handle == null; pass++)
                {
                    for (int i = 0; i < bars.Length; i++)
                    {
                        var sc = bars[i];
                        if (sc == null) continue;
                        var own = sc.GetComponent<Image>();
                        Sprite ownSprite = own != null ? own.sprite : null;
                        Sprite handleSprite = null;
                        Color handleColor = Color.white;
                        if (sc.handleRect != null)
                        {
                            var hi = sc.handleRect.GetComponent<Image>();
                            if (hi == null) hi = sc.handleRect.GetComponentInChildren<Image>(true);
                            if (hi != null) { handleSprite = hi.sprite; handleColor = hi.color; }
                        }
                        bool vertical = sc.direction == Scrollbar.Direction.BottomToTop
                            || (sc.gameObject.name.IndexOf("Vertical", StringComparison.OrdinalIgnoreCase) >= 0);
                        if (pass == 0)
                        {
                            sbDiag.Append(" | [").Append(sc.gameObject.name).Append("] dir=").Append(sc.direction)
                                  .Append(" size=").Append(sc.size.ToString("0.##"))
                                  .Append(" track=").Append(ownSprite != null ? ownSprite.name : "(null)")
                                  .Append(" trackColor=").Append(own != null ? own.color.ToString() : "(null)")
                                  .Append(" handle=").Append(sc.handleRect != null ? sc.handleRect.name : "(null)")
                                  .Append("/").Append(handleSprite != null ? handleSprite.name : "(null)")
                                  .Append(" handleColor=").Append(handleColor);
                        }
                        if (handleSprite == null) continue;
                        if (pass == 0 && !vertical) continue;
                        _handle = handleSprite;                      // 面板的把手：本体素材（含本体颜色）
                        _handleColor = handleColor;
                        if (own != null) { _track = ownSprite; _trackColor = own.color; }
                        _source = "本体 windows/kingdom · " + sc.gameObject.name;
                        break;
                    }
                }
                Debug.Log(sbDiag.ToString());
                Debug.Log("[ClassicalEconomics] 侧栏滚动条素材: track=" + (_track != null ? _track.name : "(null)")
                    + " handle=" + (_handle != null ? _handle.name : "(null)") + " src=" + _source);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 滚动条素材抽取失败（用兜底纯色）: " + e.Message);
            }
        }
    }

    /// <summary>
    /// 侧栏按钮的指针反馈 + **长按显示说明**（用户要求：手机没有 hover）。
    /// 长按 0.6s 弹出说明气泡；长按触发后**抑制这次点击**（只读说明，不误触动作）。
    ///
    /// 【2026-10-19 滚动改造】多一条抑制：按下后**滚动内容移动了** ⇒ 这次是"在滑列表"
    /// （触屏上单指滑动侧栏就是滚动的唯一手势），抬手不再当成点击 —— 否则滑一下列表就会
    /// 顺手打开/触发某个条目。判据是内容位移、不是指针位移（见 <see cref="Update"/> 里的说明），
    /// 只在按下期间读一个 float，不存在每帧重算布局。
    /// </summary>
    internal sealed class SideBarButtonFx : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerEnterHandler
    {
        private const float LongPressSeconds = 0.6f;
        private static readonly HashSet<string> _longPressed = new HashSet<string>();
        private static readonly HashSet<string> _dragged = new HashSet<string>();

        private string _id;
        private string _descKey;
        private float _downAt = -1f;
        private bool _fired;
        private float _downContentY;
        private bool _moved;

        internal void Bind(string pId, string pDescKey) { _id = pId; _descKey = pDescKey; }

        /// <summary>取走「这次点击来自长按」的标记（取走即清，不影响下一次点击）。</summary>
        internal static bool ConsumeLongPress(string pId)
        {
            if (pId == null) return false;
            bool was = _longPressed.Contains(pId);
            if (was) _longPressed.Remove(pId);
            return was;
        }

        /// <summary>取走「这次点击其实是滚动拖动」的标记（取走即清）。</summary>
        internal static bool ConsumeDrag(string pId)
        {
            if (pId == null) return false;
            bool was = _dragged.Contains(pId);
            if (was) _dragged.Remove(pId);
            return was;
        }

        public void OnPointerDown(PointerEventData pEvent)
        {
            _downAt = Time.unscaledTime;
            _downContentY = SideBar.ContentY();
            _moved = false;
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
            if (_moved)
            {
                _dragged.Add(_id);               // 这次是滚动，不是点击（抬手时抑制 onClick）
            }
            else if (_downAt > 0f && !_fired && (Time.unscaledTime - _downAt) >= LongPressSeconds)
            {
                _longPressed.Add(_id);           // 抑制紧随其后的 onClick
            }
            _downAt = -1f;
            _moved = false;
        }

        private void Update()
        {
            if (_downAt <= 0f || _fired) return;
            // 按下期间**滚动内容真的动了** ⇒ 这次是"在滑列表"：取消长按说明（不然一边滑一边弹气泡），
            // 抬手时也不点这个条目（否则滑一下列表就顺手打开/触发滑到手指下的那一条）。
            // 判据用"内容位移"而不是"指针位移"：指针位移在合成/自动化输入下与真实光标不一致（会误判），
            // 而且"内容没动"时不抑制点击 ⇒ 不改变侧栏原本的点击手感（Unity Button 也不会因位移取消点击）。
            if (!_moved && Mathf.Abs(SideBar.ContentY() - _downContentY) > 1f) _moved = true;
            if (_moved) return;
            if ((Time.unscaledTime - _downAt) < LongPressSeconds) return;
            _fired = true;
            _longPressed.Add(_id);               // 手指不动也要抑制这次点击
            SideBar.ShowTip(_descKey, transform as RectTransform);
        }
    }
}

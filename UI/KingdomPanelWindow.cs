using System;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Treasury = EconomyMod.Core.Treasury;
using Cabinet = EconomyMod.Core.Cabinet;
using Market = EconomyMod.Core.Market;
using Data = EconomyMod.Core.Data;
using Industry = EconomyMod.Core.Industry;
using Integration = EconomyMod.Core.Integration;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-15 v3 · 按近代战争的做法重写】自绘横版王国面板。
    ///
    /// 布局纪律照抄近代战争 `PoliticsWidgets.Place(rect, x, y, w, h)`：
    ///   **不用 Unity 的 LayoutGroup**（嵌套布局组在实机里会被父级 childControl* 覆盖 ⇒ 错位），
    ///   而是在一个固定尺寸的 Page 里**逐个控件绝对定位**（anchor/pivot = 左上，anchoredPosition = (x, -y)）。
    ///   所有尺寸过一次 ()（跟 ui_scale），配色走 WideKit token。
    ///
    /// 结构：Page(宽 = 窗口内宽) → 头部（盾徽/国名输入/座右铭输入/国王实时头像/国王名·年龄）
    ///        → 六格数据 → 左侧竖排导航 + 右侧三栏内容（每栏独立排）。
    /// 扩展方式：加分区 = NavKeys 加一项 + BuildXxx 里多排几行；加一栏 = Columns(n)。
    /// 零 Harmony、零原版窗口驱动（关系行跳转除外，那是玩家显式点击）。
    /// </summary>
    public partial class KingdomPanelWindow : FloatingWindow, IRowCanvas
    {
        private static KingdomPanelWindow _instance;
        public static KingdomPanelWindow Instance { get { return _instance; } }

        /// <summary>【2026-12-07】游戏切语言时被 <c>OnGameLanguageChanged</c> 调用，重建面板文案。</summary>
        internal static void RefreshAllTexts()
        {
            try { if (_instance != null) _instance.RefreshNow(); } catch (Exception) { }
        }

        private const float NavW = 150f;
        private const float ColGap = 14f;
        private const float RowH = 28f;
        private const float HeadH = 62f;
        // 数据格区：1 行 = 46（8 格）；窄面板（单列档）拆成 2 行 × 4 格 = 86 —— 窄了就减格数，不缩字
        private const float TilesRowH = 40f;
        private float _tilesH = 46f;
        private int _pageColumns = 3;   // **正文分栏**档位（3/2/1），RefreshNow 按面板可用宽算出
        // 【2026-12-08 · 统计区】判据与正文分栏解耦：只看「8 格的最小宽是否放得下」——
        //   8 × TilesMinW + 7 × TileGap <= 可用设计宽 ⇒ 单行 8 格；否则 2 × 4（每格更宽，绝不挤）。
        private const float TilesMinW = 92f;   // 单格最小宽（图标 22 + 文本区）
        private const float TileGap = 6f;      // 格间距（旧实现每格 w-6 硬减，等于没有间距）
        private int _tilesPerRow = 8;          // 每行格数（8 / 4）：RefreshNow 定，BuildTiles 只读
        private int _tilesRows = 1;            // 统计区行数（1 / 2）
        private string _tilesLogSig;           // 诊断日志去重签名

        // 科技页随科技树整块移除（与其他模组冲突），分页恢复到 7 个
        private static readonly string[] NavKeys = { "kp_tab_overview", "kp_tab_econ", "kp_tab_city", "kp_tab_pop", "kp_tab_policy", "kp_tab_military", "kp_tab_diplo_war" };
        private int _tab;
        private int _rowStripe;

        private long _shownId;
        private float _nextPoll;
        private int _hideVanillaFrames;
        private long _lastTarget;
        private float _suppressUntil;   // 「原版」按钮：这段时间内不抢原版窗口
        private float _suppressShowUntil;   // 跳去原版窗口后，这段时间内不要自动弹回来
        private float _lastDiag;
        private GameObject _dim;   // 景深：面板后面的全屏暗层（原版 ScrollWindow 也有 dimmer）
        private const float PollInterval = 0.25f;

        private Actor _kingActor;
        private Image _kingAvatar;
        private float _avatarNext;
        private const float AvatarInterval = 0.08f;
        private bool _hosted;
        private ScrollWindow _nativeHost;
        private KingdomPanelHost _hostController;
        private Texture2D _territoryMapTexture;
        private Sprite _territoryMapSprite;
        private long _territoryCacheKey;
        private int _mapMode;   // 0=政治 1=人口 2=城市
        private bool _customChromeBuilt;
        private GameObject _cardBg;
        private float _cardTop;
        private int _cardSibling;
        private bool _cardOpen;

        private static readonly Color Gold = WideKit.Gold;
        private static readonly Color Cyan = WideKit.Cyan;
        private static readonly Color Value = WideKit.Value;
        private static readonly Color Soft = WideKit.Soft;
        private static readonly Color Muted = WideKit.Muted;
        private static readonly Color SepColor = WideKit.DividerGold;
        private static readonly Color NavOn = new Color32(39, 69, 73, 248);
        private static readonly Color NavOff = new Color32(17, 31, 37, 236);

        // 排版游标
        private Transform _page;
        private float _pageW;
        private float _y;          // 当前栏内的 y（绝对）
        private float _colX;       // 当前栏的 x
        private float _colW;
        private float _maxBottom;   // 用于算页面高度

        // ===== 【2026-12-08 · A 方案】本页自己的竖向滚动 + 固定页签栏 =====
        private RectTransform _pageView;      // 滚动视口（RectMask2D）：只有它裁剪与滚动
        private RectTransform _pageContent;   // 滚动内容：高度 = 页面**视觉**高度（设计稿 × ui_scale）
        private ScrollRect _pageScroll;       // 竖向、Clamped
        private RectTransform _navRail;       // 左侧页签栏：挂在面板根上、不进滚动内容 ⇒ 固定不滚
        private readonly List<GameObject> _navRailItems = new List<GameObject>();
        private float _pageScale = 1.2f;      // 页内设计稿 → 画布单位倍率（= ui_scale）
        private float _navPitch = 32f;        // 页签行距（可压缩，判定标准见 BuildNavRail）
        private int _navVisible = NavKeys.Length;   // 实测可见页签数（写日志用）
        private float _contentUnitH;          // 内容高（画布单位）
        private float _viewUnitH;             // 可视高（画布单位）
        private bool _scrollOn;               // 内容高 > 可视高 ⇒ 需要滚动
        // 【2026-12-08 · 滚动条可见】条宽 ≥ 6 画布单位才看得见；条必须 Permanent 常显
        private const float ScrollBarW = 10f;
        private Scrollbar _pageBar;           // 接在 _pageScroll.verticalScrollbar 上的条
        private Image _pageBarTrack;
        private Image _pageBarHandle;
        private int _lastScrollTab = -1;
        private float _lastScrollH = -1f;

        protected override string WindowName { get { return "EconomyKingdomPanel"; } }
        protected override float SortingOrder { get { return 10004f; } }
        protected override string TitleKey { get { return "kingdom_panel_title"; } }
        // 【实机验证 2026-11-15】靠右锚点在不同画布宽度下会把面板推到屏幕外（右栏被裁）；改为**居中**，最稳。
        protected override Vector2 AnchorMin { get { return new Vector2(0.5f, 0.5f); } }
        protected override Vector2 AnchorMax { get { return new Vector2(0.5f, 0.5f); } }
        protected override Vector2 Pivot { get { return new Vector2(0.5f, 0.5f); } }
        protected override Vector2 AnchoredPosition { get { return _hosted && _hostController != null ? _hostController.HostedPosition : new Vector2(0f, 0f); } }
        protected override Vector2 Size { get { return _hosted && _hostController != null ? _hostController.HostedSize : new Vector2(980f, 680f); } }
        protected override Color BgColor { get { return FrameDeep; } }
        protected override bool UseVanillaSkin { get { return false; } }
        // 自绘底板（原版风格、512px 高细节、40px 九宫边）
        protected override Sprite CustomPanelSprite { get { return PanelPlate(); } }

        private static Sprite PanelPlate()
        {
            // 【2026-11-28】换成重画的 v3：五层铜框 + 内双缝 + 四角护角铆钉（44px 九宫边）。
            // v2 在大面板上会显得"一片平板"，实机用户反馈"底板好简陋"。
            try { return UIArt.Get("kingdom_plate_v3", 44); }
            catch (Exception) { return null; }
        }
        protected override float Padding { get { return 16f; } }
        protected override Color TitleColor
        {
            get
            {
                try { if (VanillaSkin.PanelSprite != null) return VanillaSkin.TitleColor; } catch (Exception) { }
                return new Color32(226, 196, 130, 255);
            }
        }
        protected override float TitleFontSize
        {
            get
            {
                try { if (VanillaSkin.PanelSprite != null && VanillaSkin.TitleSize > 1f) return VanillaSkin.TitleSize; } catch (Exception) { }
                return 15f;
            }
        }
        protected override float TitleLineHeight { get { return 26f; } }
        protected override RectTransform DragTarget => _hosted && _nativeHost != null ? (_nativeHost.transform as RectTransform) : base.DragTarget;
        protected override bool AllowResizeHandles => !_hosted;

        /// <summary>
        /// 托管窗口比普通悬浮窗大得多，套皮后再被别的路径改成 Simple/纯色时会变成"板块"。
        /// 这里每次都把面板根图钉回「原版 9-slice + 白色」，保证边框一定在。
        /// </summary>
        private void ForceVanillaFrame()
        {
            try
            {
                var img = _panelRect != null ? _panelRect.GetComponent<Image>() : null;
                if (img == null) return;
                var own = PanelPlate();
                if (own != null)
                {
                    // 自绘底板优先：钉回 9-slice，别让其它路径改回纯色
                    if (img.sprite != own) img.sprite = own;
                    if (img.type != Image.Type.Sliced) img.type = Image.Type.Sliced;
                    img.color = Color.white;
                    if (!Mathf.Approximately(img.pixelsPerUnitMultiplier, 1f)) img.pixelsPerUnitMultiplier = 1f;
                    return;
                }
                var sp = VanillaSkin.PanelSprite;
                if (sp == null) return;
                if (img.sprite != sp) img.sprite = sp;
                if (img.type != Image.Type.Sliced) img.type = Image.Type.Sliced;
                img.color = Color.white;
                float mult = VanillaSkin.PanelBorderMultiplier;
                if (mult > 0f && !Mathf.Approximately(img.pixelsPerUnitMultiplier, mult)) img.pixelsPerUnitMultiplier = mult;
            }
            catch (Exception) { }
        }

        /// <summary>原版皮肤：抽取失败时退回自绘铜框，画面不会变成空白窗口。</summary>
        private void TryApplyVanillaSkin()
        {
            try
            {
                if (VanillaSkin.PanelSprite != null) return;   // base.BuildPanel 里已套上
                BuildClassicalChrome();
            }
            catch (Exception) { BuildClassicalChrome(); }
        }

        /// <summary>基础窗口建好之后再拼外框（仅在原版皮肤不可用时作为兜底）。</summary>
        protected override void BuildPanel()
        {
            base.BuildPanel();
            // 底板用自绘贴图；万一素材缺失才退回原版皮肤/铜框，绝不出现"平板"。
            if (PanelPlate() == null) TryApplyVanillaSkin();
            // 【架构④】外框走 IFrameSkin seam（默认实现=现有铜带画法，行为不变）
            var frameSkin = FrameSkins.Current ?? BronzeFrameSkin.Instance;
            frameSkin.Draw(this);
            try
            {
                var plate = PanelPlate();
                var rootImg = _panelRect != null ? _panelRect.GetComponent<Image>() : null;
                Debug.Log("[ClassicalEconomics] 面板底板 plate=" + (plate != null ? (plate.rect.width + "x" + plate.rect.height) : "null")
                    + " img=" + (rootImg != null && rootImg.sprite != null ? (rootImg.sprite.name + "/" + rootImg.type) : "none"));
            }
            catch (Exception) { }
            TightenContentTop();
            // 关闭键用原版那颗（KingdomPanelHost.PositionNativeClose 把它搬进框里），
            // 自建的那颗必须藏掉：它只会隐藏我们的面板，不会收原版窗口/景深。
            if (_closeButton != null) _closeButton.gameObject.SetActive(false);
        }

        /// <summary>标题横线以下的空白收掉：内容区顶部只留标题高度 + 8。</summary>
        private void TightenContentTop()
        {
            if (!_customChromeBuilt) return;   // 原版皮肤下沿用基类算好的标题带避让
            if (_content == null) return;
            var crt = _content.GetComponent<RectTransform>();
            if (crt == null) return;
            float top = Padding + Fs(TitleLineHeight) + Fs(8f);
            crt.offsetMax = new Vector2(crt.offsetMax.x, -top);
        }

        public static void Create()
        {
            // The original ScrollWindow remains the host; this installs lifecycle callbacks only.
            KingdomPanelHost.Install();
        }

        internal static KingdomPanelWindow CreateHosted(ScrollWindow owner, KingdomPanelHost host)
        {
            if (owner == null) return null;
            if (_instance != null && _instance._hosted && _instance._nativeHost == owner) return _instance;
            if (_instance != null)
            {
                try { if (_instance.gameObject != null) Destroy(_instance.gameObject); } catch (Exception) { }
                _instance = null;
            }
            _instance = CreateHostedWindow<KingdomPanelWindow>("CEKingdomPanelHosted", owner.transform,
                panel => { panel._hosted = true; panel._nativeHost = owner; panel._hostController = host; });
            return _instance;
        }

        internal void SetNativeVisible(bool visible)
        {
            if (!_hosted) return;
            _visible = visible;
            if (_panelRect != null && _hostController != null)
            {
                _panelRect.sizeDelta = _hostController.HostedSize;
                _panelRect.anchoredPosition = _hostController.HostedPosition;
            }
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(visible);
                if (_dim != null) _dim.SetActive(visible && !_hosted);
                if (visible)
                {
                    if (UseVanillaSkin) ApplyVanillaSkin();
                    ForceVanillaFrame();   // 托管窗口尺寸变化大，9-slice 可能被上一次的 Simple 覆盖回去
                    _shownId = ResolveTargetId(); _lastTarget = _shownId; RefreshNow();
                }
            }
        }

        internal void SetHostedFrame(Vector2 size, Vector2 position)
        {
            if (!_hosted || _panelRect == null) return;
            if (Mathf.Abs(_panelRect.sizeDelta.x - size.x) < 0.5f && Mathf.Abs(_panelRect.sizeDelta.y - size.y) < 0.5f &&
                Mathf.Abs(_panelRect.anchoredPosition.x - position.x) < 0.5f && Mathf.Abs(_panelRect.anchoredPosition.y - position.y) < 0.5f) return;
            _panelRect.sizeDelta = size; _panelRect.anchoredPosition = position;
            if (_visible) RefreshNow();
        }

        internal void OnNativeHostDestroyed()
        {
            if (_instance == this) _instance = null;
            _visible = false; _hosted = false; _nativeHost = null; _hostController = null;
            ReleaseTerritoryMap();
        }

        private void ReleaseTerritoryMap()
        {
            if (_territoryMapSprite != null) { Destroy(_territoryMapSprite); _territoryMapSprite = null; }
            if (_territoryMapTexture != null) { Destroy(_territoryMapTexture); _territoryMapTexture = null; }
        }

        private void OnDestroy()
        {
            ReleaseTerritoryMap();
            if (_instance == this) _instance = null;
        }

        public override void Show()
        {
            if (!_hosted) { base.Show(); return; }
            if (_nativeHost != null && ScrollWindow.isCurrentWindow(_nativeHost.screen_id)) SetNativeVisible(true);
            else if (_nativeHost != null) ScrollWindow.showWindow(_nativeHost.screen_id);
        }

        public override void Hide()
        {
            if (!_hosted) { base.Hide(); return; }
            if (_hostController != null) _hostController.CloseFromPanel();
            else SetNativeVisible(false);
        }

        public override void Toggle()
        {
            if (!_hosted) { base.Toggle(); return; }
            if (_visible) Hide(); else Show();
        }

        private void Update()
        {
            if (_hosted)
            {
                if (_nativeHost == null || !ScrollWindow.isCurrentWindow(_nativeHost.screen_id))
                {
                    if (_visible) SetNativeVisible(false);
                    return;
                }
            }
            else
            {
                try { var old = KingdomSidePanel.Instance; if (old != null && old.IsVisible) old.Hide(); }
                catch (Exception) { }
                if (_visible && ScrollWindow.getCurrentWindow() != null && Time.unscaledTime > _suppressUntil
                    && !Core.UIPanelGate.Suppressed) HideVanillaWindows();
            }
            bool showDim = _visible && !_hosted;
            if (_dim != null && _dim.activeSelf != showDim) _dim.SetActive(showDim);
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;
            Sync();
            PumpKingAvatar();
        }

        private void PumpKingAvatar()
        {
            if (_kingAvatar == null) return;
            if (Time.unscaledTime < _avatarNext) return;
            _avatarNext = Time.unscaledTime + AvatarInterval;
            try
            {
                if (_kingActor == null) return;
                SpriteAnimation anim = null;
                try { anim = _kingActor.getSpriteAnimation(); } catch (Exception) { }
                if (anim == null) return;
                var sp = anim.getCurrentGraphics();
                if (sp != null) _kingAvatar.sprite = sp;
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 触发口径改成**只认选中对象**（不再读原版窗口开合）：
        /// 近代战争的做法是「开自己的窗口 = 独占屏幕」，它每次 Open 都先 `ScrollWindow.hideAllEvent()`。
        /// 我们也一样：选中一个王国 ⇒ 收起原版窗口（避免两个窗口叠在一起互相遮挡/闪烁）⇒ 只显示本面板。
        /// 玩家清空选择（点空地）⇒ 本面板收起。
        /// </summary>
        private void Sync()
        {
            try
            {
                if (_panelRoot == null) return;
                if (_hosted)
                {
                    if (_nativeHost == null || !ScrollWindow.isCurrentWindow(_nativeHost.screen_id))
                    {
                        if (_visible) SetNativeVisible(false);
                        return;
                    }
                    long hostedTarget = ResolveTargetId();
                    if (hostedTarget != _shownId)
                    {
                        _shownId = hostedTarget;
                        _lastTarget = hostedTarget;
                        _tab = 0;
                        RefreshNow();
                    }
                    return;
                }
                long target = ResolveTargetId();

                // 【2026-11-15 实机修】只在**选择变化**时自动打开：
                // 之前写成"只要不可见就 Show()"，于是按 X 关掉后下一帧又被拉起来（这就是"关不掉"）。
                // 现在：用户按 X ⇒ 保持关闭，直到他换选国家（或清空后重选、或双击重开原版窗口）。
                if (Time.unscaledTime < _suppressShowUntil) return;
            if (target != _lastTarget)
                {
                    _lastTarget = target;
                    _shownId = target;
                    if (target == 0L)
                    {
                        if (_visible) Hide();
                        return;
                    }
                    HideVanillaWindows();
                    try { var cp = CityPanelWindow.Instance; if (cp != null && cp.IsVisible) cp.Hide(); } catch (Exception) { }
                    Show();
                    _hideVanillaFrames = 3;   // 原版窗口常在点击的同一帧才打开，多收几帧
                    return;
                }

                if (_hideVanillaFrames > 0)
                {
                    _hideVanillaFrames--;
                    HideVanillaWindows();
                }

                if (target == 0L)
                {
                    if (_visible) Hide();
                    return;
                }

                // 用户按 X 关掉后：再双击同一个国家（原版窗口被拉起）⇒ 我们重新接管显示
                if (!_visible && ScrollWindow.getCurrentWindow() != null && Time.unscaledTime > _suppressUntil)
                {
                    HideVanillaWindows();
                    Show();
                    _hideVanillaFrames = 3;
                    return;
                }

                if (_visible && target != _shownId)
                {
                    _shownId = target;
                    HideVanillaWindows();
                    RefreshNow();
                }
            }
            catch (Exception) { }
        }

        /// <summary>收起原版窗口（与近代战争 Open 前的 hideAllEvent 同语义；不暂停、不销毁）。</summary>
        private static void HideVanillaWindows()
        {
            try { ScrollWindow.hideAllEvent(false); }
            catch (Exception) { }
        }

        private static long ResolveTargetId()
        {
            try
            {
                var k = SelectedMetas.selected_kingdom;
                if (k != null && k.data != null) return k.data.id;
            }
            catch (Exception) { }
            return 0L;
        }

        public override void OnWorldUnavailable()
        {
            if (_hosted) SetNativeVisible(false);
            base.OnWorldUnavailable();
            _shownId = 0;
            ReleaseTerritoryMap();
        }

        // ===== 重建 =====

        public override void RefreshNow()
        {
            if (_panelRoot == null) return;
            // 不做时间节流：Show()/切页/改名都可能需要立刻重建；闪烁的真正来源是旧页面未销毁与旧窗口未退役，两者已修。
            ClearContent();
            if (_hosted)
            {
                if (_dim != null) _dim.SetActive(false);
            }
            else EnsureDim();
            _kingAvatar = null;
            _kingActor = null;

            long kid = _shownId != 0L ? _shownId : ResolveTargetId();
            var k = kid != 0L ? GameHelpers.FindKingdom(kid) : null;
            if (k == null)
            {
                AddLine(UIHelpers.L("kingdom_panel_no_kingdom"), Gold, 13f);
                AddLine(UIHelpers.L("kingdom_panel_hint"), Muted, 11f);
                return;
            }

            // 页面宽度以**真实 RectTransform 宽度**换算回设计稿单位：ui_scale 小时 Size.x 会比实际画布宽，
            // 直接用 Size.x 会导致右栏（含蓝色关系值）被裁到面板外。
            float canvasW = 0f;
            try { canvasW = _panelRect.rect.width; } catch (Exception) { }
            float uiScale = Mathf.Max(0.5f, Fs(1f));   // 只跟模组设置里的 ui_scale；面板宽度不再参与字号
            float availableDesignW = Mathf.Max(1f, canvasW / uiScale - Padding * 2f - 18f);

            // 【2026-12-08 窄面板改法：窄了就减列数，绝不缩字】
            // 旧链路（已废）：pageScale = availableDesignW / 1040 ⇒ localScale = uiScale × pageScale，
            //   于是面板越窄整页等比缩小：宿主 700 画布单位时 pageScale ≈ 0.49，15 设计稿字号实际只有 ≈8.8px。
            // 新链路：localScale = uiScale（pageScale 恒为 1），页面宽度直接等于可用设计宽，
            //   字号只跟 Fs() 走 ⇒ 同样 700 宿主下正文 = 15 × 1.2 = 18px，与面板宽窄无关。
            // 列数分档（阈值判的就是 availableDesignW，与下面 BeginColumns 的 count 同源）：
            //   availableDesignW >= 960 → 3 列；700–959 → 2 列；< 700 → 1 列；
            //   列宽 = (contentW − ColGap × (N−1)) / N，由 BeginColumns 统一算，调用点不自己算宽度。
            // 实机预期（uiScale = 1.2 默认）：
            //   窄面板：宿主 700 画布单位 ⇒ availableDesignW ≈ 533 ⇒ **单列**，正文 18px（旧实现 8.8px，糊成一团）；
            //   宽面板：宿主 1400 画布单位 ⇒ availableDesignW ≈ 1117 ⇒ **三列**，正文同样 18px。
            // 单列后页面必然变长，这交给本页自己的滚动（KpPageView 视口 + KpPageContent 撑高，见 EnsurePageScroll），
            // 不用缩字、也不在本页里再套一层横向滚动来兜。
            int pageColumns = availableDesignW >= 960f ? 3 : (availableDesignW >= 700f ? 2 : 1);
            _pageColumns = pageColumns;   // 只决定**正文分栏**，统计区行数不再跟它走（见下）
            // 【2026-12-08 修复 · 统计区被压成 2×4】判据从「pageColumns」换成「8 格放不放得下」：
            //   旧实现在 2 列档（<960）时仍一行画 8 格 —— 每格宽 = _pageW/8，格子被压到 1/8 面板宽；
            //   宽面板因此永远只看到挤在一起的 8 格，窄面板又被硬拆成 2×4。现在只看数据格自己的最小宽。
            // 8 格放得下就单行（每格至少 TilesMinW，间距 TileGap），放不下才 2 行 × 4 格 ——
            // 行数一旦确定就写进字段，BuildTiles 只读不重算（否则页签栏 navY 会压到统计区上）。
            _tilesPerRow = TilesFitsSingleRow(availableDesignW) ? 8 : 4;
            _tilesRows = 8 / _tilesPerRow;
            _tilesH = _tilesRows * TilesRowH + 6f;   // 单行 = 46（与旧常量一致），双行 = 86
            LogTilesLayout(availableDesignW, pageColumns);   // 实机核对：可用设计宽 / 列数 / 统计区行数 / 滚动条
            float navY0 = HeadH + _tilesH;

            EnsurePageScroll();   // A 方案：本页自己的 ScrollRect 视口（宿主不参与本页滚动，见方法注释）
            // 【A + B 兜底】页内倍率：正常 = ui_scale；只有「头部 + 数据格 + 7 个页签」在当前视口放不下时
            //   才按比例收缩（req 的 B「压缩回可视高度」的自校准版，见 ResolvePageScale）。
            _pageScale = ResolvePageScale(uiScale, navY0 + NavKeys.Length * 32f + 16f);
            // 页面宽度按**收缩后**的倍率换算：缩放变小 ⇒ 设计稿可用宽变大，页面仍然铺满视口（不会两边留黑）
            float availableScaledW = Mathf.Max(1f, canvasW / _pageScale - Padding * 2f - 18f);
            // 极端窄面板（连「导航 150 + 缝 14 + 正文 320」都放不下）的兜底下限：宁可让页面比视口宽一点点，
            // 也不把正文压成 100 多单位宽的一根线。
            _pageW = Mathf.Max(availableScaledW, NavW + ColGap + 320f);
            var pageGo = new GameObject("KpPage", typeof(RectTransform));
            // 页面挂在**滚动内容**里（不是基类那条 VLG 内容）；视口万一没建起来就退回基类内容，绝不让刷新抛异常
            Transform pageParent = _pageContent != null ? (Transform)_pageContent : (_content != null ? _content.transform : (Transform)_panelRect);
            pageGo.transform.SetParent(pageParent, false);
            var prt = pageGo.GetComponent<RectTransform>();
            prt.anchorMin = prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0f, 1f);
            prt.anchoredPosition = new Vector2(0f, 0f);
            // 【2026-12-08 双重缩放修复】页面自身 localScale = 页内倍率，若 sizeDelta 再乘一次同一倍率，
            //   视觉高 = 设计高 × 倍率²，而滚动内容只按 × 倍率算高度 ⇒ 末段永远滚不出来。
            //   这里 sizeDelta 只写**设计稿尺寸**，视觉高度交给 localScale；滚动内容高度另算（ApplyPageScroll）。
            prt.sizeDelta = new Vector2(_pageW, 400f);
            pageGo.transform.localScale = Vector3.one * _pageScale;   // = ui_scale（放不下时按比例收缩，见 ResolvePageScale）
            var ple0 = pageGo.AddComponent<LayoutElement>();
            ple0.preferredWidth = _pageW;
            ple0.preferredHeight = 400f * _pageScale;
            _page = pageGo.transform;
            _lines.Add(pageGo);   // 必须登记：FloatingWindow.ClearContent 只回收 _lines 里的对象，否则每次刷新都留一层旧页面（实机表现为「后面的面板不消失」）

            BuildHeader(k);
            BuildTiles(k);

            // v5 内置页签：外部模块入口只作为跳转按钮，不成为扩展内容页。
            float navY = HeadH + _tilesH;
            // 【2026-12-08 · A 方案】页签从页内搬到 _navRail（挂在面板根上、不在滚动内容里）⇒ 页签栏固定不滚；
            //   竖向起点仍是 navY（头部 + 数据格之下），行距由可视高度自适应（见 BuildNavRail 的判定标准）。
            float navPitch = BuildNavRail(navY, _pageScale);
            float navHeight = NavKeys.Length * navPitch;
            // 导航与正文之间的一道细竖线：给左栏和正文分出层次
            var navRule = MakeImage(_page, NavW + ColGap * 0.5f, navY, 1f, Mathf.Max(80f, navHeight + 40f),
                new Color(0.72f, 0.58f, 0.34f, 0.30f));
            navRule.GetComponent<Image>().raycastTarget = false;

            EconomyMod.Services.UiPrefs.Load();
            var moduleLinks = EconomyMod.Services.UiPrefs.KingdomPanelLinksEnabled
                ? KingdomPanelActionRegistry.GetAvailable(k) : new KingdomPanelAction[0];
            float moduleY = navY + navHeight + 12f;
            if (moduleLinks.Length > 0)
            {
                Text(_page, 0f, moduleY, NavW, 18f, "模组面板", 9f, Muted, TextAnchor.MiddleLeft);
                moduleY += 18f;
                for (int i = 0; i < moduleLinks.Length && i < 8; i++)
                {
                    var action = moduleLinks[i];
                    string ownerId = action.OwnerId;
                    string actionId = action.Id;
                    var targetKingdom = k;
                    MakeButton(_page, action.Label + "  →", NavOff, 0f, moduleY, NavW, 27f,
                        () => KingdomPanelActionRegistry.TryOpen(ownerId, actionId, targetKingdom));
                    moduleY += 30f;
                }
            }

            float contentX = NavW + ColGap;
            float contentW = _pageW - contentX;
            // 列数走分档结果（3/2/1）：窄了就减列，不缩字。单列时本页的 UseColumn(1)/UseColumn(2)
            // 会因越界直接返回（UseColumn 自带边界保护），后两栏内容顺次叠在第一栏下方，
            // 页面变长由外层 ScrollRect 滚动承担 —— 这正是「不可以用缩字兜窄面板」的落点。
            BeginColumns(contentX, contentW, pageColumns, navY);
            switch (_tab)
            {
                case 1: BuildEconomy(k); break;
                case 2: BuildCities(k); break;
                case 3: BuildPopulation(k); break;
                case 4: BuildPolicy(k); break;
                case 5: BuildMilitary(k); break;
                case 6: BuildDiplomacy(k); break;
                // case 7（科技）已移除
                default: BuildOverview(k); break;
            }
            CloseCard();   // 卡片收口：本页最后一节也要撑开底板
            float navBottom = navY + navHeight + 66f;
            float moduleBottom = moduleLinks.Length > 0 ? moduleY + 8f : navBottom;
            float pageH = Mathf.Max(_maxBottom + 48f, Mathf.Max(navBottom, moduleBottom));
            prt.sizeDelta = new Vector2(_pageW, pageH);   // 设计稿尺寸；视觉高度由 localScale 承担
            ApplyPageScroll(pageH, _pageScale);           // 滚动内容高度 / 复位 / 记录实测值
            var ple = pageGo.GetComponent<LayoutElement>();
            if (ple == null) ple = pageGo.AddComponent<LayoutElement>();
            ple.preferredWidth = _pageW;
            ple.preferredHeight = pageH * _pageScale;
            ple.minHeight = pageH * _pageScale;
            ple.flexibleHeight = 0f;
            EnsurePageHeight(pageH * _pageScale);
            if (Time.unscaledTime - _lastDiag > 5f)
            {
                _lastDiag = Time.unscaledTime;
                // 实机核对口径（Mods/古典经济学/runtime.log）：
                //   页签可见=n/7 —— **判定标准：宿主窗口 1080p、ui_scale=1.0 时 n 必须为 7**；
                //   内容高 / 可视高都是画布单位（内容高 = 页面视觉高 = 设计稿高 × ui_scale）。
                try
                {
                    RuntimeLog.Log(string.Format("[王国面板] 页签可见={0}/7 内容高={1:F0} 可视高={2:F0} 滚动={3}",
                        _navVisible, _contentUnitH, _viewUnitH, _scrollOn ? "开" : "关"));
                    RuntimeLog.Log(string.Format("[王国面板] 可用宽={0:F0} 列数={1} 字号基准={2:F0} 页签行距={3:F0} 页高={4:F0} 页内倍率={5:F2}",
                        availableDesignW, pageColumns, Fs(15f), _navPitch, pageH, _pageScale));
                }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 内容超出窗口可视高度时，把**滚动内容**撑到页面视觉高度（滚动范围与画面同源，末端不会再滚不出来）。
        /// 基类那条 _content 已不承载本页内容（页面挂在 _pageContent 下），这里只做兼容保持。
        /// </summary>
        private void EnsurePageHeight(float pageH)
        {
            try
            {
                if (_pageContent != null && _pageContent.sizeDelta.y < pageH)
                    _pageContent.sizeDelta = new Vector2(_pageContent.sizeDelta.x, pageH);
                if (_content != null)
                {
                    var crt = _content.GetComponent<RectTransform>();
                    if (crt != null && crt.sizeDelta.y < pageH) crt.sizeDelta = new Vector2(crt.sizeDelta.x, pageH);
                }
            }
            catch (Exception) { }
        }

        // ════════════════════════════════════════════════════════════════════════
        // 【2026-12-08 · 王国面板内容被裁的修法 A】本页自己的竖向滚动 + 固定页签栏
        //
        // 为什么不复用基类 UIHelpers.CreateScrollContent 那条：
        //   ① 它用 Mask（模板图 α=1/255 写 stencil）裁剪；本窗口是**嵌套 Canvas**（CreateHostedWindow），
        //      stencil 与父级原版窗口的遮罩叠加时不可靠，实机表现是「明明内容更高，却整块被裁掉」；
        //   ② 它的内容区是 VerticalLayoutGroup + ContentSizeFitter，而本页是**绝对定位**（Page 一个子物体），
        //      CSF 只认 LayoutElement 的数字，与 localScale 的视觉高度对不上 ⇒ 滚动范围偏短，滚不到底。
        //   所以这里自建：视口(RectMask2D + ScrollRect, Clamped) → 内容(KpPageContent, 手工设高) →
        //     Page(设计稿坐标 + localScale=页内倍率)。
        //   内容高度 = 页面视觉高度（ApplyPageScroll），这是 ContentSizeFitter(vertical=PreferredSize) 的等价物：
        //   本页没有 VLG 子集，CSF 单独挂着只会读到自身 sizeDelta（空操作），所以直接写高度、结果可预测。
        //
        // 宿主冲突核查（req 里 B 方案的前提）：KingdomPanelHost 只把原版 ScrollWindow 当挂载点，
        //   原版 Tabs / 原生内容都被 SetActive(false) 或 α=0 收掉，宿主**不参与**本页滚动；
        //   本页嵌套 Canvas 自带 GraphicRaycaster，滚轮/拖拽由本层 ScrollRect 接住。⇒ 不需要退到 B。
        //
        // 判定标准（实机按 runtime.log 的「页签可见=n/7」核对）：
        //   宿主窗口 1080p、ui_scale=1.0 时，左栏 7 个页签必须全部可见；
        //   任何缩放档位下若「头部 + 数据格 + 7 × 32 设计稿行距」放不进可视高度，先压页签行距
        //   （32 → 最低 18），仍放不下就把页签栏整体上移贴视口底 ⇒ 页签恒为 7/7
        //   （代价是它与头部/数据格重叠，只有极端 ui_scale 才会触发）。
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>视口顶部避让：与 TightenContentTop / 基类 BelowTitleOffset 同源，只是给「自己的视口」用。</summary>
        private float ContentTopInset()
        {
            try
            {
                if (_customChromeBuilt) return Padding + Fs(TitleLineHeight) + Fs(8f);
                return BelowTitleOffset;
            }
            catch (Exception) { return 48f; }
        }

        /// <summary>
        /// 页内设计稿 → 画布单位的倍率（页签「全部可见」这条硬指标的自校准入口）。
        /// 正常情况 = ui_scale（不缩字）；只有「头部 + 数据格 + 7 × 32 页签行距 + 16 留白」在**当前视口**里
        /// 放不下时，才按比例收缩 —— 这就是 req 的 B「压缩回可视高度」，只是把写死的 22/20/18 换成按需算：
        ///   宿主可视高 239 画布单位、需要 388 设计稿单位 ⇒ 0.62；
        ///   宿主可视高 713（1080p、ui_scale=1.0 的宽面板）⇒ 需要 348 ⇒ 不收缩（1.00）。
        /// 下限 0.62：再小说明宿主本身就装不下，改由页签栏压行距 / 上移兜底，实数写进 runtime.log 便于复核。
        /// </summary>
        private float ResolvePageScale(float uiScale, float needDesignH)
        {
            try
            {
                float viewUnits = _pageView != null ? _pageView.rect.height : 0f;
                if (viewUnits < 40f) viewUnits = Mathf.Max(120f, Size.y - ContentTopInset() - Padding);
                float needScale = viewUnits / Mathf.Max(1f, needDesignH);
                float floor = Mathf.Min(0.62f, uiScale);
                return Mathf.Clamp(Mathf.Min(uiScale, needScale), floor, uiScale);
            }
            catch (Exception) { return uiScale; }
        }

        private void ApplyViewInset(float topInset)
        {
            if (_pageView == null) return;
            _pageView.anchorMin = Vector2.zero;
            _pageView.anchorMax = Vector2.one;
            _pageView.offsetMin = new Vector2(Padding, Padding);
            _pageView.offsetMax = new Vector2(-Padding, -topInset);
        }

        /// <summary>幂等：建好（并复核内缩）本页的滚动视口；已存在则只重算内缩。</summary>
        private void EnsurePageScroll()
        {
            try
            {
                float topInset = ContentTopInset();
                if (_pageView != null && _pageContent != null && _pageScroll != null)
                {
                    ApplyViewInset(topInset);
                    EnsurePageScrollbar();   // 自愈：条被销毁/被 AutoHide 关掉，这里重建回常显
                    return;
                }
                if (_panelRect == null) return;

                var viewGo = new GameObject("KpPageView", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(RectMask2D));
                viewGo.transform.SetParent(_panelRect, false);
                _pageView = viewGo.GetComponent<RectTransform>();
                var vimg = viewGo.GetComponent<Image>();
                vimg.sprite = null;
                vimg.type = Image.Type.Simple;
                // α=1/255：肉眼看不见，但滚轮/拖拽一定打得中（与外交页那个视口同口径）
                vimg.color = new Color(0f, 0f, 0f, 1f / 255f);
                vimg.raycastTarget = true;
                ApplyViewInset(topInset);

                var contentGo = new GameObject("KpPageContent", typeof(RectTransform));
                _pageContent = contentGo.GetComponent<RectTransform>();
                _pageContent.SetParent(_pageView, false);
                _pageContent.anchorMin = new Vector2(0f, 1f);
                _pageContent.anchorMax = new Vector2(1f, 1f);
                _pageContent.pivot = new Vector2(0.5f, 1f);
                _pageContent.anchoredPosition = Vector2.zero;
                _pageContent.sizeDelta = new Vector2(0f, 0f);

                _pageScroll = viewGo.GetComponent<ScrollRect>();
                _pageScroll.content = _pageContent;
                _pageScroll.viewport = _pageView;
                _pageScroll.horizontal = false;
                _pageScroll.vertical = true;
                _pageScroll.movementType = ScrollRect.MovementType.Clamped;   // 不许拖出界
                _pageScroll.inertia = true;
                _pageScroll.decelerationRate = 0.12f;
                _pageScroll.scrollSensitivity = 60f;   // 一格 ≈ 3–4 行正文（ApplyPageScroll 里按页内倍率复核）

                BuildPageScrollbar();
                EnsurePageScrollbar();

                // 基类那条 ScrollRect 已被本页接管：它里面没有内容，留着会抢滚轮/拖拽
                try
                {
                    var baseScroll = _content != null ? _content.transform.parent : null;
                    if (baseScroll != null)
                    {
                        var bsr = baseScroll.GetComponent<ScrollRect>();
                        if (bsr != null) { bsr.vertical = false; bsr.horizontal = false; bsr.enabled = false; }
                        var bimg = baseScroll.GetComponent<Image>();
                        if (bimg != null) bimg.raycastTarget = false;
                    }
                }
                catch (Exception) { }
            }
            catch (Exception) { }
        }

        /// <summary>右侧细滚动条（纯色块，不依赖贴图）：给玩家「这里能滚」的可视凭据。</summary>
        private void BuildPageScrollbar()
        {
            try
            {
                if (_pageScroll == null || _pageView == null) return;
                var barGo = new GameObject("KpScrollBar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
                barGo.transform.SetParent(_pageView, false);
                var brt = barGo.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(1f, 0f);
                brt.anchorMax = new Vector2(1f, 1f);
                brt.pivot = new Vector2(1f, 0.5f);
                brt.offsetMin = new Vector2(-(ScrollBarW + 2f), 2f);   // 宽 = 10 画布单位（≥6 才看得见）
                brt.offsetMax = new Vector2(-2f, -2f);
                var bimg = barGo.GetComponent<Image>();
                bimg.sprite = null;
                bimg.type = Image.Type.Simple;
                bimg.color = new Color(0.08f, 0.07f, 0.05f, 0.35f);   // 轨道：深色 35%（旧值 5% 白，实机等于没有）
                bimg.raycastTarget = true;

                var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
                handleGo.transform.SetParent(barGo.transform, false);
                var hrt = handleGo.GetComponent<RectTransform>();
                hrt.anchorMin = Vector2.zero;
                hrt.anchorMax = Vector2.one;
                hrt.offsetMin = Vector2.zero;
                hrt.offsetMax = Vector2.zero;
                var himg = handleGo.GetComponent<Image>();
                himg.sprite = null;
                himg.type = Image.Type.Simple;
                himg.color = new Color(0.90f, 0.72f, 0.38f, 0.95f);   // handle：亮铜金 95%（旧值 55% 太淡）
                himg.raycastTarget = true;    // 手柄要能拖（旧值 false ⇒ 只能靠滚轮，且看起来像死的）

                var sb = barGo.GetComponent<Scrollbar>();
                sb.targetGraphic = bimg;
                sb.handleRect = hrt;
                sb.direction = Scrollbar.Direction.BottomToTop;
                sb.size = 0.5f;
                sb.value = 1f;
                sb.interactable = true;
                _pageBar = sb;
                _pageBarTrack = bimg;
                _pageBarHandle = himg;
                _pageScroll.verticalScrollbar = sb;
                // Permanent：AutoHide 会在「换算出的滚动量」为 0 的那一帧把整条 SetActive(false)，
                // 而本页内容高是手动写的，ScrollRect 偶尔先算到 0 ⇒ 条一闪就没。常显最稳。
                _pageScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
                EnsurePageScrollbar();
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 幂等复核（每次进 EnsurePageScroll / 换页 / 重建都跑）：条必须存在、常显、画在内容之上、且接在 ScrollRect 上。
        /// 条被销毁或被打回 AutoHide 隐藏时能自愈 —— 这是「看不到滚动条」的兜底。
        /// </summary>
        private void EnsurePageScrollbar()
        {
            try
            {
                if (_pageScroll == null || _pageView == null) return;
                if (_pageBar == null || _pageBar.gameObject == null)
                {
                    var found = _pageView.Find("KpScrollBar");
                    _pageBar = found != null ? found.GetComponent<Scrollbar>() : null;
                }
                if (_pageBar == null) BuildPageScrollbar();
                if (_pageBar == null) return;
                _pageBar.gameObject.SetActive(true);
                _pageBar.enabled = true;
                _pageBar.transform.SetAsLastSibling();   // 内容之后画 ⇒ 不被页面盖住
                // 对比色每次复核：任何重建路径都不会把条退回旧版的 5% 白 / 55% 淡金
                if (_pageBarTrack != null) _pageBarTrack.color = new Color(0.08f, 0.07f, 0.05f, 0.35f);
                if (_pageBarHandle != null) _pageBarHandle.color = new Color(0.90f, 0.72f, 0.38f, 0.95f);
                if (_pageScroll.verticalScrollbar != _pageBar) _pageScroll.verticalScrollbar = _pageBar;
                if (_pageScroll.verticalScrollbarVisibility != ScrollRect.ScrollbarVisibility.Permanent)
                    _pageScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            }
            catch (Exception) { }
        }

        private void ClearNavRail()
        {
            try
            {
                for (int i = 0; i < _navRailItems.Count; i++)
                    if (_navRailItems[i] != null) Destroy(_navRailItems[i]);
                _navRailItems.Clear();
                if (_navRail != null) { Destroy(_navRail.gameObject); _navRail = null; }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 左栏页签（固定不滚）。返回实际行距（设计稿单位），供页面高度/模块入口落点复用。
        /// 判定标准见文件内 A 方案注释：1080p + ui_scale=1.0 时 7 个页签必须全见；放不下就压行距，
        /// 压到 18 仍放不下才把整栏上移贴视口底（保证「7/7」这条硬指标）。
        /// </summary>
        private float BuildNavRail(float navY, float pageScale)
        {
            try
            {
                ClearNavRail();
                if (_panelRect == null) return 32f;
                float scale = Mathf.Max(0.4f, pageScale);
                float viewH = _pageView != null ? _pageView.rect.height : 0f;
                if (viewH < 40f) viewH = Mathf.Max(120f, Size.y - ContentTopInset() - Padding);
                int n = NavKeys.Length;

                float target = 32f;
                float fit = (viewH / scale - navY) / Mathf.Max(1, n);
                float pitch = Mathf.Clamp(Mathf.Min(target, fit), 18f, target);
                float railH = n * pitch;
                float topUnits = navY * scale;
                float maxTop = Mathf.Max(0f, viewH - railH * scale);
                if (topUnits > maxTop) topUnits = maxTop;   // 仍放不下 ⇒ 整栏上移，宁可压住头部也不丢页签

                var railGo = new GameObject("KpNavRail", typeof(RectTransform));
                railGo.transform.SetParent(_panelRect, false);
                var rrt = railGo.GetComponent<RectTransform>();
                rrt.anchorMin = rrt.anchorMax = new Vector2(0f, 1f);
                rrt.pivot = new Vector2(0f, 1f);
                rrt.sizeDelta = new Vector2(NavW, railH);
                rrt.anchoredPosition = new Vector2(Padding, -(ContentTopInset() + topUnits));
                railGo.transform.localScale = Vector3.one * scale;
                var rbg = railGo.AddComponent<Image>();
                rbg.sprite = null;
                rbg.type = Image.Type.Simple;
                rbg.color = BodyColorC;    // 与面板底盘同色：滚上去的内容不会从页签缝里透出来
                rbg.raycastTarget = false;
                _navRail = rrt;

                float itemH = Mathf.Max(16f, pitch - 2f);
                for (int i = 0; i < n; i++)
                {
                    int idx = i;
                    var item = NavItemTo(_navRail, i * pitch, itemH, UIHelpers.L(NavKeys[i]), i == _tab,
                        () => { _tab = idx; RefreshNow(); });
                    if (item != null) _navRailItems.Add(item);
                }
                _navPitch = pitch;
                _navVisible = Mathf.Clamp(
                    Mathf.FloorToInt((viewH - topUnits) / Mathf.Max(1f, pitch * scale) + 0.02f), 0, n);
                return pitch;
            }
            catch (Exception) { return 32f; }
        }

        /// <summary>
        /// 设定滚动内容高度（= 页面**视觉**高度）、复核滚动参数、换页时复位到顶部，并记录实机核对用的三个数。
        /// 关键：内容高必须等于 pageH × 页内倍率（与 localScale 的视觉高度同源），否则末段永远滚不出来。
        /// </summary>
        private void ApplyPageScroll(float pageH, float pageScale)
        {
            try
            {
                float scale = Mathf.Max(0.4f, pageScale);
                float pageUnits = Mathf.Max(0f, pageH) * scale;
                if (_pageContent != null)
                    _pageContent.sizeDelta = new Vector2(0f, pageUnits);
                float viewUnits = _pageView != null ? _pageView.rect.height : 0f;
                if (_pageScroll != null)
                {
                    _pageScroll.vertical = true;
                    _pageScroll.movementType = ScrollRect.MovementType.Clamped;
                    _pageScroll.scrollSensitivity = 60f * scale;
                    _scrollOn = pageUnits > viewUnits + 0.5f;
                    // 只有换页 / 内容高度变了才回顶部：按钮触发的重建不该把玩家的滚动位置弹回去
                    if (_tab != _lastScrollTab || Mathf.Abs(pageUnits - _lastScrollH) > 1f)
                    {
                        _lastScrollTab = _tab;
                        _lastScrollH = pageUnits;
                        try { _pageScroll.verticalNormalizedPosition = 1f; } catch (Exception) { }
                    }
                }
                _contentUnitH = pageUnits;
                _viewUnitH = viewUnits;
                EnsurePageScrollbar();   // 换页/重建后复核：条必须在、常显、画在最上层
                if (_pageScroll != null) _pageScroll.enabled = true;
            }
            catch (Exception) { }
        }

        /// <summary>景深：面板背后铺一层半透明黑，让内容从世界里浮出来（原版窗口同款 dimmer）。</summary>
        private void EnsureDim()
        {
            try
            {
                if (_dim == null)
                {
                    var go = new GameObject("KpDim", typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(transform, false);   // 挂在窗口 Canvas 根上
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
                    var img = go.GetComponent<Image>();
                    img.color = new Color(0f, 0f, 0f, 0.32f);
                    img.raycastTarget = false;
                    go.transform.SetSiblingIndex(0);           // 排到面板后面
                    _dim = go;
                }
                _dim.SetActive(true);
            }
            catch (Exception) { }
        }

        /// <summary>底部国家切换条（原版窗口 < 6/7 大理国 柴国 > 那条）。</summary>
        private void BuildSwitchBar(float pageH)
        {
            try
            {
                int count = 0, index = -1;
                string prevName = "-", nextName = "-";
                var list = new List<Kingdom>();
                try
                {
                    var all = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                    if (all != null)
                        for (int i = 0; i < all.Count; i++)
                        {
                            var kk = all[i];
                            if (kk == null || kk.isRekt() || kk.data == null) continue;
                            list.Add(kk);
                            if (kk.data.id == _shownId) index = list.Count - 1;
                        }
                }
                catch (Exception) { }

                count = list.Count;
                if (count <= 1) return;
                if (index < 0) index = 0;
                if (count > 1)
                {
                    prevName = GameHelpers.SafeKingdomName(list[(index - 1 + count) % count]);
                    nextName = GameHelpers.SafeKingdomName(list[(index + 1) % count]);
                }

                float y = pageH - 40f;
                float w = _pageW / 3f;
                MakeButton(_page, "< " + prevName, NavOff, 0f, y, w, 30f, () => SwitchKingdom(-1));
                Text(_page, w, y, w, 30f, (index + 1) + " / " + count, 12f, Value, TextAnchor.MiddleCenter);
                MakeButton(_page, nextName + " >", NavOff, w * 2f, y, w, 30f, () => SwitchKingdom(1));
            }
            catch (Exception) { }
        }

        private static void SwitchKingdom(int dir)
        {
            try
            {
                var all = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (all == null) return;
                var list = new List<Kingdom>();
                long cur = 0L;
                try { cur = SelectedMetas.selected_kingdom != null ? SelectedMetas.selected_kingdom.data.id : 0L; } catch (Exception) { }
                int index = -1;
                for (int i = 0; i < all.Count; i++)
                {
                    var kk = all[i];
                    if (kk == null || kk.isRekt() || kk.data == null) continue;
                    list.Add(kk);
                    if (kk.data.id == cur) index = list.Count - 1;
                }
                if (list.Count == 0) return;
                if (index < 0) index = 0;
                int next = (index + dir % list.Count + list.Count) % list.Count;
                SelectedMetas.selected_kingdom = list[next];
            }
            catch (Exception) { }
        }

        // ===== 列排版 =====

        private float[] _colXs;
        private float[] _colYs;
        private int _colIndex;

        private void BeginColumns(float x, float width, int count, float top)
        {
            _colXs = new float[count];
            _colYs = new float[count];
            float colW = (width - ColGap * (count - 1)) / count;
            for (int i = 0; i < count; i++) { _colXs[i] = x + i * (colW + ColGap); _colYs[i] = top; }
            _colW = colW;
            _colIndex = 0;
            _colX = _colXs[0];
            _y = _colYs[0];
            _maxBottom = top;
        }

        private void UseColumn(int index)
        {
            CloseCard();
            if (_colXs == null || index < 0 || index >= _colXs.Length) return;
            _colIndex = index;
            _colX = _colXs[index];
            // 回到该栏上次停的位置（之前每次重置到顶部 ⇒ 城市列表所有行画在同一行，实机文字重合）
            _y = _colYs != null && index < _colYs.Length ? _colYs[index] : HeadH + _tilesH;
        }

        // ===== 头部 / 数据格 =====

        private void BuildHeader(Kingdom k)
        {
            // 盾徽
            var shield = MakeImage(_page, 0f, 0f, (46f), (46f), new Color(0.18f, 0.20f, 0.24f, 0.9f));
            var simg = shield.GetComponent<Image>();
            try
            {
                var icon = k.getSpriteIcon();
                if (icon == null) icon = SpriteTextureLoader.getSprite("ui/Icons/iconKingdom");   // 兜底，避免左上角黑块
                if (icon != null) { simg.sprite = icon; simg.preserveAspect = true; simg.color = Color.white; }   // 【修】MakeImage 的暗底会把精灵染黑
            }
            catch (Exception) { }

            Color nameColor = Gold;
            try { if (k.getColor() != null) nameColor = k.getColor().getColorText(); } catch (Exception) { }

            // 国名（可编辑）/ 座右铭（可编辑）
            // 宽度按页面比例算：设计稿从 820 放宽到 1040 后，写死 330 会让右侧空出一大块。
            // 窄面板：名字框下限从 260 收到 160，给右侧「收藏 / 内阁」两个按钮（≈100 宽）留出位置，
            // 否则国王名会压到按钮底下；宽面板算下来仍是 0.34 × 页宽，与改动前完全一致。
            float nameW = Mathf.Clamp(_pageW * 0.34f, 160f, 460f);
            MakeInput(_page, 54f, 0f, nameW, (26f), Safe(() => k.data.name), 16f, new Color32(246, 232, 196, 255),
                (txt) => RenameKingdom(k, txt));
            MakeInput(_page, 54f, 30f, nameW, (22f), Safe(() => k.getMotto()), 12f, new Color32(150, 168, 172, 255),
                (txt) => { try { k.data.motto = txt; } catch (Exception) { } });
            float portraitX = 54f + nameW + 16f;

            // 国王实时头像（国色外框）
            // 【2026-11-15 实机修】国王头像不再是白框：用游戏自带的动画头像预置体
            //   ui/AvatarLoaderFramed + UnitAvatarLoader.load(actor)（近代战争 PoliticsWidgets.Portrait、
            //   帝盒 UIHelper.LoadAvatar 都是这个调用方式），由预置体自己播动画。
            _kingActor = k.king;
            try
            {
                if (k.king != null)
                {
                    var holder = new GameObject("KpKingPortrait", typeof(RectTransform));
                    holder.transform.SetParent(_page, false);
                    Place(holder, portraitX, 0f, (46f), (46f));
                    var prefab = Resources.Load<UnitAvatarLoader>("ui/AvatarLoaderFramed");
                    if (prefab != null)
                    {
                        var portrait = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
                        var prt2 = portrait.GetComponent<RectTransform>();
                        if (prt2 != null)
                        {
                            prt2.anchorMin = prt2.anchorMax = prt2.pivot = new Vector2(0.5f, 0.5f);
                            prt2.anchoredPosition = Vector2.zero;
                        }
                        portrait.load(k.king);
                        portrait.transform.localScale *= (Fs(1f) * 46f) / 40f;
                        foreach (var gr in portrait.GetComponentsInChildren<Graphic>(true)) gr.raycastTarget = false;
                    }
                }
            }
            catch (Exception) { }

            try
            {
                string star = k.isFavorite() ? "★" : "☆";
                MakeButton(_page, star, NavOff, Mathf.Max(300f, _pageW - 46f), 0f, (34f), (30f), () =>
                {
                    try { k.setFavorite(!k.isFavorite()); } catch (Exception) { }
                    RefreshNow();
                });
            }
            catch (Exception) { }

            // 【2026-12-05 用户提问「原版按钮在哪」】我们这套面板是把原版王国窗口**替换掉**的，
            //   所以挂在原版窗口上的入口按钮根本不会出现（那套注入只对原版窗口有效）。
            //   这里在自己的标题栏补一个「内阁」入口，永远可达，不依赖任何外部模组。
            try
            {
                MakeButton(_page, "内阁", NavOff, Mathf.Max(300f, _pageW - 92f), 0f, 42f, (30f), () =>
                {
                    try { UI.CabinetRailWindow.Open(); } catch (Exception) { }
                });
            }
            catch (Exception) { }

            float kingX = portraitX + 56f;
            float kingW = Mathf.Clamp(_pageW - kingX - 100f, 120f, 320f);   // 100 = 右侧「收藏/内阁」按钮区预留
            Text(_page, kingX, 0f, kingW, (22f), Safe(() => k.king != null ? k.king.getName() : "-"),
                14f, Value, TextAnchor.MiddleLeft);
            Text(_page, kingX, 24f, kingW, (20f),
                Safe(() => k.king != null ? ("年龄 " + k.king.getAge() + " · 点击查看") : "-"), 11f, Muted, TextAnchor.MiddleLeft);
            if (k.king != null)
            {
                // 【2026-11-18 手感修】热区从「只有名字」扩到「头像 + 名字」整块
                var khit = MakeImage(_page, portraitX - 4f, 0f, 52f + kingW, 46f, new Color(1f, 1f, 1f, 0.02f));
                // 【修】MakeImage 默认 raycastTarget=false，直接加 Button 收不到点击
                var khitImg = khit.GetComponent<Image>();
                if (khitImg != null) khitImg.raycastTarget = true;
                var kbtn = khit.AddComponent<Button>();
                kbtn.targetGraphic = khitImg;
                var king = k.king;
                // 用户反馈「点击查看无法跳转」：不再走我们自己的 Hide+重开流程，
                // 直接照原版：SelectedUnit.select + showWindow("unit", skipAnimation)。
                kbtn.onClick.AddListener(() => { try { OpenVanillaUnitWindow(king); } catch (Exception) { } });
                ObjTip(khit, k.king, "unit");
            }
        }

        private void BuildTiles(Kingdom k)
        {
            // 行数**只认 RefreshNow 算好的 _tilesPerRow**（判据：8 × TilesMinW + 7 × TileGap <= 可用设计宽）。
            int perRow = _tilesPerRow > 0 ? _tilesPerRow : 8;
            int rows = (8 + perRow - 1) / perRow;
            float w = (_pageW - TileGap * (perRow - 1)) / (float)perRow;   // 间距折进来，不再 w-6
            _tilesH = rows * TilesRowH + 6f;   // 单行 = 46（与旧常量一致），双行 = 86
            string[] names = { "人口", "军队", "编制", "城市", "上限", "领土", "幸福", "富足" };
            string[] TileIcons =
            {
                "ui/Icons/iconPopulation", "ui/Icons/iconArmy", "ui/Icons/iconArmyList", "ui/Icons/iconCity",
                "ui/Icons/iconVillages", "ui/Icons/iconKingdom", "ui/Icons/iconHappiness_3", "ui/Icons/iconResPie"
            };
            string[] tips =
            {
                "本国总人口（含儿童与非战斗人员）",
                "当前在役兵力",
                "兵员编制上限（超过会被裁撤）",
                "本国城市数量",
                "可拥有的城市上限",
                "控制的土地格数",
                "居民幸福度均值（0-100，来自原版每个单位的 happiness 比率）",
                "各城食物储备合计（原版 city.getTotalFood）"
            };
            string[] vals =
            {
                // 【2026-12-09 · P2】人口统一走「Σ getPopulationPeople」（含背景人口）；
                //   kingdom.units.Count 是纯实体，只允许出现在「军队/在场单位」格。
                Safe(() => EconomyMod.Core.Compat.EmpirecraftDisplay.RealPopulation(k).ToString()),
                Safe(() => k.countTotalWarriors().ToString()),
                Safe(() => k.countWarriorsMax().ToString()),
                Safe(() => k.countCities().ToString()),
                Safe(() => k.getMaxCities().ToString()),
                Safe(() => TileCountOf(k).ToString()),
                HappinessOf(k),
                AbundanceOf(k)
            };
            for (int i = 0; i < 8; i++)
            {
                int row = i / perRow, col = i % perRow;
                float y = (HeadH + 2f) + row * TilesRowH;
                float x = col * (w + TileGap);
                var cell = MakeImage(_page, x, y, w, (38f), new Color(1f, 1f, 1f, 0.035f));
                cell.GetComponent<Image>().raycastTarget = false;
                var cellRule = MakeImage(cell.transform, 0f, (37f), w, 1f, new Color(0.72f, 0.58f, 0.34f, 0.30f));
                cellRule.GetComponent<Image>().raycastTarget = false;
                // 文本区让开左侧图标（图标 22 宽 + 6 边距 = 30）：窄格下数字才不会压在图标上
                float tx = 30f, tw = Mathf.Max(24f, w - 34f);
                Text(cell.transform, tx, 3f, tw, (14f), names[i], 12f, Muted, TextAnchor.MiddleCenter);
                Text(cell.transform, tx, (17f), tw, (20f), vals[i], 20f, Gold, TextAnchor.MiddleCenter);
                Tip(cell, names[i], tips[i]);
                try
                {
                    var ico = new GameObject("KpTileIcon", typeof(RectTransform), typeof(Image));
                    ico.transform.SetParent(cell.transform, false);
                    var irt = ico.GetComponent<RectTransform>();
                    irt.anchorMin = irt.anchorMax = new Vector2(0f, 0.5f);
                    irt.pivot = new Vector2(0f, 0.5f);
                    irt.anchoredPosition = new Vector2(6f, 0f);
                    irt.sizeDelta = new Vector2(22f, 22f);
                    var sp = SpriteTextureLoader.getSprite(TileIcons[i]);
                    var iimg2 = ico.GetComponent<Image>();
                    if (sp != null) { iimg2.sprite = sp; iimg2.preserveAspect = true; iimg2.raycastTarget = false; }
                    else iimg2.enabled = false;
                }
                catch (Exception) { }
            }
        }

        /// <summary>统计区判据：8 格 + 7 个间距能否在可用设计宽内并排放下。放不下才走 2 行 × 4 格。</summary>
        private static bool TilesFitsSingleRow(float availableW)
        {
            return 8f * TilesMinW + 7f * TileGap <= availableW;
        }

        /// <summary>
        /// 实机核对日志（同签名只打一次，不随 RefreshNow 刷屏）：
        ///   [王国面板] 可用设计宽=… 列数=… 统计区=1行/2行 …
        /// 尾巴那一串滚动条实测串用来一次分清「没建条 / 没接上 / 太细 / 太透明 / 被 AutoHide 关掉」。
        /// </summary>
        private void LogTilesLayout(float availableDesignW, int pageColumns)
        {
            try
            {
                int barOn = _pageBar != null && _pageBar.gameObject.activeSelf ? 1 : 0;
                string sig = Mathf.RoundToInt(availableDesignW) + "|" + pageColumns + "|" + _tilesPerRow + "|" + barOn;
                if (sig == _tilesLogSig) return;
                _tilesLogSig = sig;
                RuntimeLog.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[王国面板] 可用设计宽={0:F0} 列数={1} 统计区={2}行 单行格数={3} 单行需求宽={4:F0} 滚动条={5}",
                    availableDesignW, pageColumns, _tilesRows, _tilesPerRow,
                    8f * TilesMinW + 7f * TileGap, ScrollbarDiag()));
            }
            catch (Exception) { }
        }

        /// <summary>滚动条诊断串：一眼分辨「没条 / 没接上 / 太细 / 太透明 / 被关掉」。</summary>
        private string ScrollbarDiag()
        {
            try
            {
                if (_pageScroll == null) return "无ScrollRect";
                if (_pageBar == null) return "未建";
                float bw = -1f, ha = -1f, ta = -1f;
                try { var brt2 = _pageBar.GetComponent<RectTransform>(); if (brt2 != null) bw = brt2.rect.width; } catch (Exception) { }
                if (_pageBarHandle != null) ha = _pageBarHandle.color.a;
                if (_pageBarTrack != null) ta = _pageBarTrack.color.a;
                string hook = _pageScroll.verticalScrollbar == _pageBar ? "已接" : "未接";
                return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0}(w={1:F0},handleα={2:F2},trackα={3:F2},size={4:F2},active={5})",
                    hook, bw, ha, ta, _pageBar.size, _pageBar.gameObject.activeSelf ? 1 : 0);
            }
            catch (Exception) { return "诊断异常"; }
        }

        // ===== 分区 =====

        private void BuildOverview(Kingdom k)
        {
            UseColumn(0);
            Header("原版国家元数据");
            Row("建国年份", Safe(() => k.getFoundedDate()));
            LinkRow("首都", Safe(() => k.capital != null ? GameHelpers.SafeCityName(k.capital) : "-"), () => JumpCity(k), k.capital, "city");
            Row("主体种族", Safe(() => k.getFounderSpecies() != null ? k.getFounderSpecies().id : "-"));
            LinkRow("氏族", Safe(() => k.king != null && k.king.clan != null ? k.king.clan.data.name : "-"), () => JumpClan(k), k.king != null ? k.king.clan : null, "clan");
            LinkRow("文化", Safe(() => k.culture != null ? k.culture.name : "-"), () => JumpCulture(k), k.culture, "culture");
            LinkRow("语言", Safe(() => k.language != null ? k.language.name : "-"), () => JumpLanguage(k), k.language, "language");
            LinkRow("宗教", Safe(() => k.religion != null ? k.religion.name : "-"), () => JumpReligion(k), k.religion, "religion");
            Row("主亚种", Safe(() => k.getMainSubspecies() != null ? k.getMainSubspecies().name : "-"));
            LinkRow("联盟", Safe(() => k.getAlliance() != null ? k.getAlliance().data.name : "未加入"), () => JumpAlliance(k), k.getAlliance(), "alliance");

            UseColumn(1);
            Header("整个连通国土");
            BuildTerritoryMap(k);
            Row("城市", (k.cities != null ? k.cities.Count : 0).ToString("0") + " 座", Gold);
            Row("原版地块区", k.countZones().ToString("0"));
            Row("陆地区块", TerritoryGroundTiles(k).ToString("0") + " 格");
            LinkRow("核心城市", Safe(() => k.capital != null ? GameHelpers.SafeCityName(k.capital) : "-"), () => JumpCity(k), k.capital, "city");

            UseColumn(2);
            Header("原版统治者");
            LinkRow("国王", KingOf(k), () => JumpActor(k.king), k.king, "unit");
            Row("年龄", Safe(() => k.king != null ? k.king.getAge().ToString() : "-"));
            Row("性格", Safe(() => k.king != null && k.king.s_personality != null ? k.king.s_personality.getTranslatedName() : "-"));
            Row("在位年", Safe(() => Date.getYearsSince(k.data.timestamp_king_rule).ToString()));
            Row("领袖财富", Safe(() => (k.king != null ? k.king.money : 0).ToString("0")), Gold);
            Sep();
            Header("国家指标");
            Row("国库", TreasuryOf(k).ToString("0") + " 金", Gold);
            // 【2026-12-05 帝盒兼容】它有自己的 long 国库，与我们这套互不可见；
            //   帝盒在场时把它的读数并排显示，避免玩家看到"两个国库"却不知道哪个算数。
            try
            {
                if (EconomyMod.Core.Compat.ModFlags.Empirecraft)
                {
                    long ec = EconomyMod.Core.Compat.EmpirecraftAdapter.TreasuryOf(k);
                    string txt = (ec == EconomyMod.Core.Compat.EmpirecraftAdapter.Unknown) ? "—（读不到）" : ec.ToString("0") + " 金";
                    Row("帝盒国库", txt, Gold);
                }
            }
            catch (Exception) { }

            // 【2026-12-05 Civilizations 兼容】它是完整玩法层（时代/政体/稳定度），
            //   我们自己的科技线已删除，所以这些读数直接从它的只读桥取来展示，不再另造一套。
            try
            {
                if (EconomyMod.Core.Compat.ModFlags.Civilizations)
                {
                    string civ = EconomyMod.Core.Compat.CivMetrics.Line(k);
                    if (!string.IsNullOrEmpty(civ)) Row("文明", civ, Value);
                }
            }
            catch (Exception) { }
            Row("GDP", Safe(() =>
            {
                KingdomStats stats;
                return EconomyEngine.KingdomStats.TryGetValue(k.id, out stats) && stats != null ? stats.GDP.ToString("0") : "-";
            }), Cyan);
            Row("人均财富", WealthOf(k));
            Row("贫富差距", GiniOf(k));
            // 【2026-12-09】稳定改走统一入口（帝盒优先），不再各页各算一套。
            Row("稳定度", StabilityOf(k).ToString(), Cyan);
        }


        private void BuildTerritoryMap(Kingdom k)
        {
            // 小图尺寸跟国土长宽比走：不要用固定 118 高 + preserveAspect（那会把图缩在框里、
            // 或按错误的框定尺寸画出去，看起来就是"错位、看不全"）。
            int spanX = 1, spanY = 1;
            try
            {
                int mnx = int.MaxValue, mxx = int.MinValue, mny = int.MaxValue, mxy = int.MinValue;
                for (int ci = 0; ci < k.cities.Count; ci++)
                {
                    var city = k.cities[ci];
                    if (city == null || city.zones == null) continue;
                    for (int zi = 0; zi < city.zones.Count; zi++)
                    {
                        var z = city.zones[zi];
                        if (z == null) continue;
                        if (z.x < mnx) mnx = z.x; if (z.x > mxx) mxx = z.x;
                        if (z.y < mny) mny = z.y; if (z.y > mxy) mxy = z.y;
                    }
                }
                if (mnx != int.MaxValue) { spanX = Mathf.Max(1, mxx - mnx + 1); spanY = Mathf.Max(1, mxy - mny + 1); }
            }
            catch (Exception) { }
            float aspect = spanY / (float)spanX;
            const int mapW = 256;
            int mapH = Mathf.Clamp(Mathf.RoundToInt(mapW * aspect), 64, 256);
            float boxH = Mathf.Clamp(_colW * aspect, 80f, 150f);
            // 模式切换（照文明时代2 的地图模式思路）：政治 / 人口 / 地形。按钮本身走页内统一配色。
            string[] modes = { "政治", "人口", "城市" };
            float bw = Mathf.Min(62f, _colW / 3f - 4f);
            for (int mi = 0; mi < modes.Length; mi++)
            {
                int mode = mi;
                MapModeButton(_colX + mi * (bw + 4f), _y, bw, 20f, modes[mi], _mapMode == mi,
                    () => { _mapMode = mode; _territoryCacheKey = 0L; RefreshNow(); });
            }
            _y += 24f;
            var go = MakeImage(_page, _colX, _y, _colW, boxH, new Color(0.045f, 0.086f, 0.104f, 1f));
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            // 【架构④】走渲染 seam（默认实现 = 本窗口高精度画法，行为不变）
                var sprite = TerritoryRenderers.Render(k, mapW, mapH);
            // preserveAspect 关掉：底图尺寸已经按国土比例生成，再让它自适应只会偏。
            if (sprite != null) { img.sprite = sprite; img.type = Image.Type.Simple; img.color = Color.white; img.preserveAspect = false; }
            // 一圈细边框，让小图看起来是一块插图而不是贴图
            MakeImage(go.transform, 0f, 0f, _colW, 1f, new Color(0.72f, 0.58f, 0.34f, 0.45f)).GetComponent<Image>().raycastTarget = false;
            MakeImage(go.transform, 0f, boxH - 1f, _colW, 1f, new Color(0.72f, 0.58f, 0.34f, 0.45f)).GetComponent<Image>().raycastTarget = false;
            // 图例：直接告诉玩家这一层在画什么，三种模式的图例完全不同
            float ly = _y + boxH + 3f;
            if (_mapMode == 0)
            {
                LegendChip(0f, ly, new Color32(198, 158, 92, 255), "本国");
                LegendChip(_colW * 0.32f, ly, new Color32(58, 64, 74, 255), "他国");
                LegendChip(_colW * 0.64f, ly, new Color32(22, 46, 58, 255), "海洋");
            }
            else if (_mapMode == 1)
            {
                LegendChip(0f, ly, new Color32(64, 104, 130, 255), "<10");
                LegendChip(_colW * 0.20f, ly, new Color32(96, 160, 150, 255), "10+");
                LegendChip(_colW * 0.40f, ly, new Color32(214, 200, 96, 255), "25+");
                LegendChip(_colW * 0.60f, ly, new Color32(232, 150, 66, 255), "60+");
                LegendChip(_colW * 0.80f, ly, new Color32(226, 88, 74, 255), "120+");
            }
            else
            {
                LegendChip(0f, ly, new Color32(228, 234, 238, 255), "城市");
                LegendChip(_colW * 0.40f, ly, new Color32(246, 208, 118, 255), "首都");
                LegendChip(_colW * 0.72f, ly, new Color32(34, 52, 60, 255), "本国境");
            }
            _y = ly + 14f;
            AdvanceBottom();
        }

        /// <summary>
        /// 国土小图：**逐地块**采样（TileZone.tiles 里的每个 WorldTile），
        /// 而不是每块只点一个像素（旧写法的结果是一堆散点，看起来像噪点而不是国土）。
        /// 先铺海，再按地块填色，然后只给「与海相邻」的地块描一圈深色海岸线，最后标出首都。
        /// </summary>
        /// <summary>
        /// 国土小图 v2：照近代战争 BattleMiniMap.MiniTerrain 的做法——
        /// **底板是真实地形色**（tile.getColor() 再压向面板色），国土只是在地形上叠一层本国色，
        /// 而不是把地图画成一堆抽象方块/点阵。国界用深线勾出，首都单独标。
        /// </summary>
        /// <summary>把一块 tile 范围采样到 width×height 的归属掩码里，返回实际画到的像素包围盒。</summary>
        /// <summary>
        /// 国土小图（平滑边界版）。
        ///
        /// 旧版逐格填色 ⇒ 边界是 32px 方块台阶，用户实机反馈"这里变成平滑边界"。
        /// 现在的做法：先在 SS 倍分辨率上填满地块（得到硬边掩码与地形色），
        /// 再按面积平均降采样到目标尺寸 ⇒ 边界变成抗锯齿的平滑过渡；
        /// 最后沿覆盖率 0.2–0.8 的过渡带压一道半透明深色轮廓，看着像手绘国界。
        /// 仍然只在数据变化时重建（缓存 key 不变）。
        /// </summary>
        /// <summary>在局部 zone 网格里查一个坐标的归属（越界/未知返回 0）。</summary>
        private static long LookupZoneGrid(long[] grid, int gw, int gh, int gx0, int gy0, int x, int y)
        {
            int lx = x - gx0, ly = y - gy0;
            if (lx < 0 || lx >= gw || ly < 0 || ly >= gh) return 0L;
            long id = grid[ly * gw + lx];
            return id < 0L ? 0L : id;
        }

        /// <summary>覆盖率盒滤波（可分离两遍），用来把地块台阶糊成平滑边界。</summary>
        private static float[] BlurCoverage(float[] src, int w, int h, int passes, int radius = 1)
        {
            var a = (float[])src.Clone();
            var b = new float[a.Length];
            for (int pass = 0; pass < passes; pass++)
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float sum = 0f; int n = 0;
                        for (int dy = -radius; dy <= radius; dy++)
                            for (int dx = -radius; dx <= radius; dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx < 0 || xx >= w || yy < 0 || yy >= h) continue;
                                sum += a[yy * w + xx]; n++;
                            }
                        b[y * w + x] = n > 0 ? sum / n : a[y * w + x];
                    }
                var t = a; a = b; b = t;
            }
            return a;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            if (edge1 <= edge0) return x < edge0 ? 0f : 1f;
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// 国土小图（与世界地图同一套平滑几何）。
        ///
        /// 之前几版都在"按地块填色"上做文章（超采样、模糊），边界仍是台阶——因为源头是地块。
        /// 现在直接复用世界地图的平滑采样器 CityBorderGeometry.Sample：
        /// 它对每个坐标做二次 B 样条投票 + 有界域扰动，得到的是**平滑后的归属**，
        /// 大图上的曲线边界就是这么来的。小图每个像素再取 3×3 子采样，边缘自然抗锯齿。
        /// </summary>
        /// <summary>供渲染 seam 调用（架构④）：外部通过 TerritoryRenderers 调到本窗口的高精度实现。</summary>
        internal Sprite RenderTerritory(Kingdom k, int width, int height) { return CreateKingdomMapSprite(k, width, height); }

        private Sprite CreateKingdomMapSprite(Kingdom k, int width, int height)
        {
            if (k == null || k.cities == null || width < 16 || height < 16) return null;

            var tiles = new List<WorldTile>(4096);
            var ownZones = new HashSet<long>();
            var zoneCity = new Dictionary<long, long>();   // zone → city（用来画城市分界线）
            var cityPop = new Dictionary<long, int>();     // city → 人口（人口模式配色）
            var cityCap = new HashSet<long>();             // 首都城市 id
            var capitalZones = new HashSet<long>();
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            int zoneCount = 0;
            for (int ci = 0; ci < k.cities.Count; ci++)
            {
                var city = k.cities[ci];
                if (city == null || city.zones == null) continue;
                bool isCap = city == k.capital;
                for (int zi = 0; zi < city.zones.Count; zi++)
                {
                    var zone = city.zones[zi];
                    if (zone == null) continue;
                    zoneCount++;
                    ownZones.Add(zone.id);
                    try { zoneCity[zone.id] = city.data != null ? city.data.id : 0L; } catch (Exception) { }
                    try
                    {
                        long cid0 = city.data != null ? city.data.id : 0L;
                        if (cid0 != 0L && !cityPop.ContainsKey(cid0))
                        {
                            cityPop[cid0] = city.getPopulationPeople();
                            if (isCap) cityCap.Add(cid0);
                        }
                    }
                    catch (Exception) { }
                    if (isCap) capitalZones.Add(zone.id);
                    WorldTile[] zt = null;
                    try { zt = zone.tiles; } catch (Exception) { }
                    if (zt == null) continue;
                    for (int ti = 0; ti < zt.Length; ti++)
                    {
                        var t = zt[ti];
                        if (t == null) continue;
                        tiles.Add(t);
                        if (t.x < minX) minX = t.x; if (t.x > maxX) maxX = t.x;
                        if (t.y < minY) minY = t.y; if (t.y > maxY) maxY = t.y;
                    }
                }
            }
            if (zoneCount == 0 || tiles.Count == 0 || minX == int.MaxValue) return null;

            long key = (k.id * 1000003L) ^ (zoneCount * 1031L) ^ (tiles.Count * 31L)
                ^ ((k.capital != null ? k.capital.id : 0L) * 7919L) ^ (_mapMode * 131L);
            if (_territoryCacheKey == key && _territoryMapSprite != null) return _territoryMapSprite;
            _territoryCacheKey = key;
            if (_territoryMapSprite != null) Destroy(_territoryMapSprite);
            if (_territoryMapTexture != null) Destroy(_territoryMapTexture);

            // 局部归辖区网格（外扩 3 格，交给采样器做域扰动）
            int pad = 3;
            int gx0 = minX - pad, gy0 = minY - pad;
            int gw = (maxX + pad) - gx0 + 1, gh = (maxY + pad) - gy0 + 1;
            var zoneGrid = new long[gw * gh];
            for (int i = 0; i < zoneGrid.Length; i++) zoneGrid[i] = -1;
            for (int ci2 = 0; ci2 < k.cities.Count; ci2++)
            {
                var city2 = k.cities[ci2];
                if (city2 == null || city2.zones == null) continue;
                for (int zi2 = 0; zi2 < city2.zones.Count; zi2++)
                {
                    var zone2 = city2.zones[zi2];
                    if (zone2 == null) continue;
                    WorldTile[] zt2 = null;
                    try { zt2 = zone2.tiles; } catch (Exception) { }
                    if (zt2 == null) continue;
                    for (int ti2 = 0; ti2 < zt2.Length; ti2++)
                    {
                        var t2 = zt2[ti2];
                        if (t2 == null) continue;
                        int lx = t2.x - gx0, ly = t2.y - gy0;
                        if (lx < 0 || lx >= gw || ly < 0 || ly >= gh) continue;
                        zoneGrid[ly * gw + lx] = zone2.id;
                    }
                }
            }
            // 【2026-11-29 修复空白】CityBorderGeometry.Sample 内部把坐标除以 ZoneSize 再回调 zoneAt，
            // 也就是回调拿到的是**zone 格坐标**（1 格 = 8 地块）。我们原来按地块索引去查，
            // 命中率为 0 ⇒ 整张图空白。这里两种约定都试：先按地块查，查不到再按 zone 格 ×8 反查。
            Func<int, int, long> zoneAt = (zx, zy) =>
            {
                long direct = LookupZoneGrid(zoneGrid, gw, gh, gx0, gy0, zx, zy);
                if (direct > 0L) return direct;
                return LookupZoneGrid(zoneGrid, gw, gh, gx0, gy0, zx * 8, zy * 8);
            };

            var panel = new Color32(20, 38, 46, 255);
            Color32 ownCol = new Color32(198, 158, 92, 255);
            try { if (k.getColor() != null) { Color c0 = k.getColor().getColorMain32(); c0.a = 1f; ownCol = c0; } } catch (Exception) { }
            var otherCol = new Color32(46, 58, 54, 255);
            var capCol = new Color32(255, 214, 92, 255);
            var borderInk = new Color32(10, 18, 22, 255);

            int spanX = Mathf.Max(1, maxX - minX + 1), spanY = Mathf.Max(1, maxY - minY + 1);
            // 【2026-11-29 用户反馈"地图有点扁"】调用方给的是固定宽高，国土的宽高比不一定匹配。
            // 这里按国土实际比例收缩一遍，保证纹理不被拉扁（宁可有留白，也不变形）。
            float wantAspect = spanX / (float)spanY;
            float haveAspect = width / (float)height;
            if (haveAspect > wantAspect)
            {
                width = Mathf.Max(32, Mathf.RoundToInt(height * wantAspect));
            }
            else
            {
                height = Mathf.Max(32, Mathf.RoundToInt(width / wantAspect));
            }
            int SS = 3;   // 每像素 3×3 子采样（曲线 + 抗锯齿）
            var pixels = new Color32[width * height];
            var cityKey = new long[width * height];        // 每个像素归哪个城（0 = 非本国）
            var covArr = new float[width * height];
            float fx = spanX / (float)width, fy = spanY / (float)height;

            bool anyHit = false;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int ownHit = 0, capHit = 0, otherHit = 0, total2 = 0;
                    long cityVote = 0L; int cityVoteCount = 0;
                    var votes = new Dictionary<long, int>(4);
                    for (int sy = 0; sy < SS; sy++)
                    {
                        for (int sx = 0; sx < SS; sx++)
                        {
                            float wx = minX + (x + (sx + 0.5f) / SS) * fx;
                            float wy = minY + (y + (sy + 0.5f) / SS) * fy;
                            long id = 0L;
                            try { id = EconomyMod.Core.Map.CityBorderGeometry.Sample(Mathf.RoundToInt(wx), Mathf.RoundToInt(wy), zoneAt); } catch (Exception) { }
                            total2++;
                            if (id != 0L && ownZones.Contains(id))
                            {
                                ownHit++;
                                if (capitalZones.Contains(id)) capHit++;
                                long cid = 0L;
                                if (zoneCity.TryGetValue(id, out cid) && cid != 0L)
                                {
                                    int cnt;
                                    votes.TryGetValue(cid, out cnt);
                                    votes[cid] = cnt + 1;
                                    if (cnt + 1 > cityVoteCount) { cityVoteCount = cnt + 1; cityVote = cid; }
                                }
                            }
                            else if (id != 0L) otherHit++;
                        }
                    }
                    float cov = ownHit / (float)Mathf.Max(1, total2);
                    if (ownHit > 0 || otherHit > 0) anyHit = true;
                    covArr[y * width + x] = cov;
                    cityKey[y * width + x] = cityVote;
                    float oth = otherHit / (float)Mathf.Max(1, total2);
                    // 【2026-11-29 用户反馈"颜色好像不太对"】三种模式的取色必须与图例逐项一致：
                    //   政治 = 本国国色 / 他国灰蓝 / 海洋深蓝；
                    //   人口 = 按该城人口分 5 档（<10 / 10+ / 25+ / 60+ / 120+）；
                    //   城市 = 灰白城市 + 金色首都 + 深色国境。
                    Color32 col;
                    Color32 otherC = new Color32(58, 64, 74, 255);
                    Color32 seaC = panel;
                    if (_mapMode == 0)
                    {
                        Color32 ownC = capHit > 0 && cov > 0.5f ? Color32.Lerp(ownCol, capCol, 0.45f) : ownCol;
                        col = Color32.Lerp(seaC, otherC, Mathf.Clamp01(oth));
                        col = Color32.Lerp(col, ownC, Mathf.Clamp01(cov));
                    }
                    else if (_mapMode == 1)
                    {
                        int popV = 0;
                        if (cityVote != 0L) cityPop.TryGetValue(cityVote, out popV);
                        Color32 popC;
                        if (popV < 10) popC = new Color32(64, 104, 130, 255);
                        else if (popV < 25) popC = new Color32(96, 160, 150, 255);
                        else if (popV < 60) popC = new Color32(214, 200, 96, 255);
                        else if (popV < 120) popC = new Color32(232, 150, 66, 255);
                        else popC = new Color32(226, 88, 74, 255);
                        col = Color32.Lerp(seaC, otherC, Mathf.Clamp01(oth));
                        col = Color32.Lerp(col, popC, Mathf.Clamp01(cov));
                    }
                    else
                    {
                        Color32 cityC = new Color32(228, 234, 238, 255);
                        if (cityVote != 0L && cityCap.Contains(cityVote)) cityC = new Color32(246, 208, 118, 255);
                        col = Color32.Lerp(seaC, otherC, Mathf.Clamp01(oth));
                        col = Color32.Lerp(col, cityC, Mathf.Clamp01(cov));
                    }
                    // 过渡像素压深色 => 曲线轮廓（与世界地图同一观感）
                    float edge = 1f - Mathf.Abs(cov - 0.5f) * 2f;
                    if (cov > 0.08f && cov < 0.92f) col = Color32.Lerp(col, borderInk, edge * 0.75f);
                    else if (oth > 0.08f && oth < 0.92f && cov < 0.5f) col = Color32.Lerp(col, borderInk, (1f - Mathf.Abs(oth - 0.5f) * 2f) * 0.45f);
                    pixels[y * width + x] = col;
                }
            }

            // 【2026-11-29 用户反馈"城市分界线没了"】同一国的城市之间要看得见界线：
            // 相邻像素归属不同城市、且两边都算本国 ⇒ 压一道深色。
            for (int y4 = 0; y4 < height; y4++)
            {
                for (int x4 = 0; x4 < width; x4++)
                {
                    int i4 = y4 * width + x4;
                    if (covArr[i4] < 0.45f || cityKey[i4] == 0L) continue;
                    long mine = cityKey[i4];
                    bool edge = false;
                    if (x4 + 1 < width && covArr[i4 + 1] >= 0.45f && cityKey[i4 + 1] != 0L && cityKey[i4 + 1] != mine) edge = true;
                    if (!edge && y4 + 1 < height && covArr[i4 + width] >= 0.45f && cityKey[i4 + width] != 0L && cityKey[i4 + width] != mine) edge = true;
                    if (edge) pixels[i4] = Color32.Lerp(pixels[i4], borderInk, 0.75f);
                }
            }

            // 兜底：如果几何采样一条都没命中（版本差异/坐标约定变化），退回"按地块填色"，
            // 保证国土图永远有内容，不会变成一块空白。
            if (!anyHit)
            {
                int spanX2 = Mathf.Max(1, maxX - minX + 1), spanY2 = Mathf.Max(1, maxY - minY + 1);
                float fbx = (width - 1) / (float)spanX2, fby = (height - 1) / (float)spanY2;
                int cw3 = Mathf.Max(1, Mathf.CeilToInt(fbx)), ch3 = Mathf.Max(1, Mathf.CeilToInt(fby));
                for (int i = 0; i < pixels.Length; i++) pixels[i] = panel;
                for (int ti3 = 0; ti3 < tiles.Count; ti3++)
                {
                    var t3 = tiles[ti3];
                    if (t3 == null) continue;
                    bool cap3 = false;
                    try { cap3 = t3.zone != null && t3.zone.city != null && t3.zone.city == k.capital; } catch (Exception) { }
                    Color32 c3 = cap3 ? Color32.Lerp(ownCol, capCol, 0.5f) : ownCol;
                    int px3 = Mathf.Clamp((int)((t3.x - minX) * fbx), 0, width - 1);
                    int py3 = Mathf.Clamp((int)((t3.y - minY) * fby), 0, height - 1);
                    for (int dy3 = 0; dy3 < ch3; dy3++)
                        for (int dx3 = 0; dx3 < cw3; dx3++)
                        {
                            int x3 = px3 + dx3, y3 = py3 + dy3;
                            if (x3 >= width || y3 >= height) continue;
                            pixels[y3 * width + x3] = c3;
                        }
                }
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 国土图几何采样未命中，已回退为地块填色（请把这条日志发我）");
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            _territoryMapTexture = texture;
            _territoryMapSprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
            LogGate.V("[国土图] 平滑几何版 mode=" + _mapMode + " 地块=" + tiles.Count + " zone=" + zoneCount);
            return _territoryMapSprite;
        }


        private Sprite CreateTerritorySprite(Kingdom k, int width, int height)
        {
            if (k == null || k.cities == null || width < 16 || height < 16) return null;

            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            int zoneCount = 0;
            for (int ci = 0; ci < k.cities.Count; ci++)
            {
                var city = k.cities[ci];
                if (city == null || city.zones == null) continue;
                for (int zi = 0; zi < city.zones.Count; zi++)
                {
                    var zone = city.zones[zi];
                    if (zone == null) continue;
                    zoneCount++;
                    if (zone.x < minX) minX = zone.x; if (zone.x > maxX) maxX = zone.x;
                    if (zone.y < minY) minY = zone.y; if (zone.y > maxY) maxY = zone.y;
                }
            }
            if (zoneCount == 0 || minX == int.MaxValue || maxX < minX || maxY < minY) return null;

            // 缓存：同一王国、城市/地块数量没变就复用上一张图。
            // 面板每 0.25s 会走一次 Sync，这个函数要建 256x152 纹理并扫格子，不能每次都重来。
            long key = (k.id * 1000003L) ^ (zoneCount * 1031L) ^ ((k.capital != null ? k.capital.id : 0L) * 7919L) ^ (_mapMode * 131L);
            if (_territoryCacheKey == key && _territoryMapSprite != null) return _territoryMapSprite;
            _territoryCacheKey = key;
            if (_territoryMapSprite != null) Destroy(_territoryMapSprite);
            if (_territoryMapTexture != null) Destroy(_territoryMapTexture);

            int spanX = Math.Max(1, maxX - minX + 1), spanY = Math.Max(1, maxY - minY + 1);
            const int pad = 5;
            float sx = (width - pad * 2f) / spanX, sy = (height - pad * 2f) / spanY;
            // 逐个地块向地图确认归属：zone.tiles 在不同版本里内容不一（可能只给边界块），
            // 直接用 MapBox.GetTile 判定「这一格是不是本国城市」，结果才是一块完整国土。

            // 0 = 海，1 = 普通领土，2 = 首都所在城。
            // 逐格向地图确认归属（tile.zone.city 是否属于本国），这样画出来的是连续国土而不是散点。
            var owned = new HashSet<City>();
            for (int ci = 0; ci < k.cities.Count; ci++) if (k.cities[ci] != null) owned.Add(k.cities[ci]);
            var owner = new byte[width * height];
            var popIntensity = new byte[width * height];
            var otherPal = new byte[width * height];
            var otherIndex = new List<Kingdom>();
            int stepX = Mathf.Max(1, Mathf.CeilToInt(spanX / (float)Mathf.Max(1, width - pad * 2)));
            int stepY = Mathf.Max(1, Mathf.CeilToInt(spanY / (float)Mathf.Max(1, height - pad * 2)));
            int step = Mathf.Clamp(Mathf.Max(stepX, stepY), 1, 4);
            for (int ty = minY; ty <= maxY; ty += step)
            {
                for (int tx = minX; tx <= maxX; tx += step)
                {
                    var tile = MapBox.instance != null ? MapBox.instance.GetTile(tx, ty) : null;
                    var zone = tile != null ? tile.zone : null;
                    var city = zone != null ? zone.city : null;
                    if (city == null) continue;
                    bool mine = owned.Contains(city);
                    if (!mine)
                    {
                        // 记下这一格属于哪个王国，稍后按各自的国色画，邻国才分得清
                        Kingdom owner0 = null;
                        try { owner0 = city.kingdom; } catch (Exception) { }
                        if (owner0 != null && owner0 != k)
                        {
                            int oi = otherIndex.IndexOf(owner0);
                            if (oi < 0 && otherIndex.Count < 200) { otherIndex.Add(owner0); oi = otherIndex.Count - 1; }
                            if (tile != null)
                            {
                                int qx = pad + (int)((tx - minX) * sx), qy = pad + (int)((ty - minY) * sy);
                                int qblock = Mathf.Clamp(step, 1, 4);
                                for (int by2 = 0; by2 < qblock; by2++)
                                    for (int bx2 = 0; bx2 < qblock; bx2++)
                                    {
                                        int xx = qx + bx2, yy = qy + by2;
                                        if (xx < 0 || xx >= width || yy < 0 || yy >= height) continue;
                                        otherPal[yy * width + xx] = (byte)(oi + 1);
                                    }
                            }
                        }
                    }
                    if (!mine)
                    {
                        try { mine = city.kingdom == k; } catch (Exception) { }
                    }
                    byte mark = mine ? (byte)(city == k.capital ? 2 : 1) : (byte)3;
                    int px = pad + (int)((tx - minX) * sx);
                    int py = pad + (int)((ty - minY) * sy);
                    byte pop = 0;
                    if (mine)
                    {
                        try { pop = (byte)Mathf.Clamp(city.getPopulationPeople() / 2, 0, 255); } catch (Exception) { }
                    }
                    int block = Mathf.Max(1, step);
                    for (int by = 0; by < block; by++)
                        for (int bx = 0; bx < block; bx++)
                        {
                            int x = px + bx, y = py + by;
                            if (x < 0 || x >= width || y < 0 || y >= height) continue;
                            int index = y * width + x;
                            if (owner[index] < mark) owner[index] = mark;
                            if (pop > popIntensity[index]) popIntensity[index] = pop;
                        }
                }
            }
            // 兜底：逐格查询有时拿不到归属（城市引用/版本差异），一片空白比散点更糟。
            // 这时退回「按 zone 锚点打点」，至少能看出国土轮廓。
            int painted = 0;
            for (int i = 0; i < owner.Length; i++) if (owner[i] != 0) painted++;
            if (painted < (width * height) / 200)
            {
                for (int ci = 0; ci < k.cities.Count; ci++)
                {
                    var city = k.cities[ci];
                    if (city == null || city.zones == null) continue;
                    byte mark = (byte)(city == k.capital ? 2 : 1);
                    for (int zi = 0; zi < city.zones.Count; zi++)
                    {
                        var zone = city.zones[zi];
                        if (zone == null) continue;
                        int px = pad + (int)((zone.x - minX) * sx);
                        int py = pad + (int)((zone.y - minY) * sy);
                        for (int dy = 0; dy < 2; dy++)
                            for (int dx = 0; dx < 2; dx++)
                            {
                                int x = px + dx, y = py + dy;
                                if (x < 0 || x >= width || y < 0 || y >= height) continue;
                                int index = y * width + x;
                                if (owner[index] < mark) owner[index] = mark;
                            }
                    }
                }
            }

            // 收边：把只被对角相邻的孤立点补上，避免出现漏针
            for (int y = 1; y < height - 1; y++)
                for (int x = 1; x < width - 1; x++)
                {
                    int i = y * width + x;
                    if (owner[i] != 0) continue;
                    int n = (owner[i - 1] != 0 ? 1 : 0) + (owner[i + 1] != 0 ? 1 : 0)
                          + (owner[i - width] != 0 ? 1 : 0) + (owner[i + width] != 0 ? 1 : 0);
                    if (n >= 3) owner[i] = 1;
                }

            var seaTop = new Color32(22, 46, 58, 255);
            var seaBottom = new Color32(9, 22, 30, 255);
            var coast = new Color32(16, 32, 38, 255);
            var capital = new Color32(240, 202, 110, 255);
            // 本国色（取王国旗帜色），拿不到就用铜金
            Color32 own = new Color32(198, 158, 92, 255);
            try { if (k.getColor() != null) { Color c = k.getColor().getColorMain32(); c.a = 1f; own = c; } } catch (Exception) { }
            var ownBright = (Color32)(Color.Lerp(own, Color.white, 0.35f));
            var otherBase = new Color32(52, 58, 66, 255);
            // 他国调色板：各自按国色压暗，邻国之间能分清
            var otherPalette = new Color32[Mathf.Max(1, otherIndex.Count)];
            for (int oi = 0; oi < otherIndex.Count; oi++)
            {
                Color32 oc = otherBase;
                try { if (otherIndex[oi].getColor() != null) { Color cc = otherIndex[oi].getColor().getColorMain32(); oc = (Color32)(Color.Lerp(cc, Color.gray, 0.45f)); oc.a = 255; } } catch (Exception) { }
                otherPalette[oi] = oc;
            }

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float t = y / (float)Mathf.Max(1, height - 1);
                var sea = Color32.Lerp(seaTop, seaBottom, t);
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    byte mk = owner[i];
                    if (mk == 0) { pixels[i] = sea; continue; }
                    if (_mapMode == 0)   // 政治：本国亮色，他国灰蓝
                    {
                        if (mk == 3)
                        {
                            int pi = otherPal[i] - 1;
                            pixels[i] = pi >= 0 && pi < otherPalette.Length ? otherPalette[pi] : otherBase;
                        }
                        else pixels[i] = mk == 2 ? ownBright : own;
                    }
                    else if (_mapMode == 1)   // 人口：本国按人口强度上色
                    {
                        if (mk == 3) { int pj = otherPal[i] - 1; pixels[i] = pj >= 0 && pj < otherPalette.Length ? otherPalette[pj] : otherBase; continue; }
                        float t2 = popIntensity[i] / 255f;
                        pixels[i] = Color32.Lerp(new Color32(34, 58, 68, 255), new Color32(238, 176, 84, 255), Mathf.Clamp01(t2));
                    }
                    else   // 城市：底色压暗，城市点另画
                    {
                        pixels[i] = mk == 3 ? new Color32(44, 50, 58, 255) : new Color32(30, 54, 62, 255);
                    }
                }
            }

            // 海岸线：只描陆地与海相接的那一圈，内部保持干净
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    if (owner[i] == 0) continue;
                    byte me = owner[i];
                    byte n1 = owner[i - 1], n2 = owner[i + 1], n3 = owner[i - width], n4 = owner[i + width];
                    bool seaEdge = x == 0 || y == 0 || x == width - 1 || y == height - 1
                        || n1 == 0 || n2 == 0 || n3 == 0 || n4 == 0;
                    // 本国与他国接壤处再压一道深线，国界比海岸线更硬
                    bool realmEdge = (me <= 2) != (n1 <= 2) || (me <= 2) != (n2 <= 2) || (me <= 2) != (n3 <= 2) || (me <= 2) != (n4 <= 2);
                    if (seaEdge) pixels[i] = coast;
                    else if (realmEdge) pixels[i] = new Color32(12, 20, 26, 255);
                }
            }

            // 城市模式：把每座城画成一个点（大小按人口），首都用金色
            if (_mapMode == 2)
            {
                for (int ci = 0; ci < k.cities.Count; ci++)
                {
                    var city = k.cities[ci];
                    if (city == null || city.zones == null || city.zones.Count == 0) continue;
                    int ax = 0, ay = 0, an = 0;
                    for (int zi = 0; zi < city.zones.Count; zi++)
                    {
                        var z = city.zones[zi];
                        if (z == null) continue;
                        ax += z.x; ay += z.y; an++;
                    }
                    if (an == 0) continue;
                    int px = pad + (int)(((ax / (float)an) - minX) * sx);
                    int py = pad + (int)(((ay / (float)an) - minY) * sy);
                    int pop2 = 10;
                    try { pop2 = city.getPopulationPeople(); } catch (Exception) { }
                    int rad = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(Mathf.Max(1, pop2)) * 0.35f), 1, 4);
                    var dot = city == k.capital ? capital : new Color32(226, 232, 236, 255);
                    for (int dy = -rad; dy <= rad; dy++)
                        for (int dx = -rad; dx <= rad; dx++)
                        {
                            if (dx * dx + dy * dy > rad * rad) continue;
                            int x = px + dx, y = py + dy;
                            if (x < 0 || x >= width || y < 0 || y >= height) continue;
                            pixels[y * width + x] = dot;
                        }
                }
            }

            // 首都：一个亮点 + 深色描边，位置取首都城的地块重心
            if (k.capital != null && _mapMode != 2)
            {
                int cx = 0, cy = 0, n = 0;
                for (int zi = 0; zi < k.capital.zones.Count; zi++)
                {
                    var zone = k.capital.zones[zi];
                    if (zone == null) continue;
                    cx += zone.x; cy += zone.y; n++;
                }
                if (n > 0)
                {
                    int px = pad + (int)(((cx / (float)n) - minX) * sx);
                    int py = pad + (int)(((cy / (float)n) - minY) * sy);
                    for (int dy = -3; dy <= 3; dy++)
                        for (int dx = -3; dx <= 3; dx++)
                        {
                            int x = px + dx, y = py + dy;
                            if (x < 0 || x >= width || y < 0 || y >= height) continue;
                            int d = dx * dx + dy * dy;
                            if (d > 9) continue;
                            pixels[y * width + x] = d > 4 ? new Color32(30, 30, 22, 255) : capital;
                        }
                }
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            _territoryMapTexture = texture;
            _territoryMapSprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
            return _territoryMapSprite;
        }

        private static long TerritoryGroundTiles(Kingdom k)
        {
            long total = 0L;
            if (k == null || k.cities == null) return total;
            for (int ci = 0; ci < k.cities.Count; ci++)
            {
                var city = k.cities[ci];
                if (city == null || city.zones == null) continue;
                for (int zi = 0; zi < city.zones.Count; zi++)
                    if (city.zones[zi] != null) total += Math.Max(0, city.zones[zi].tiles_with_ground);
            }
            return total;
        }


        /// <summary>商队口径：陆/海在途、本年到达与损耗、港口城数量——让玩家能在面板里核对这套系统真的在跑。</summary>
        private void BuildCaravanBlock(Kingdom k)
        {
            Header("商队 · 陆运与海运");
            Row("陆商在途", EconomyMod.Core.Trade.MerchantUnits.LandActive + " 支");
            Row("海商在途", EconomyMod.Core.Trade.MerchantUnits.SeaActive + " 艘");
            Row("本年到达", EconomyMod.Core.Trade.MerchantUnits.ArrivalsThisYear + " 次", Cyan);
            Row("本年途中损耗", EconomyMod.Core.Trade.MerchantUnits.LostThisYear + " 金", Muted);
            int ports = 0;
            try { ports = EconomyMod.Core.Trade.SeaTrade.PortsOf(k); } catch (Exception) { }
            Row("本国港口城", ports + " 座");
            int globalMax = 12;
            try { if (UnrestConfig.Instance != null) globalMax = Mathf.Max(1, UnrestConfig.Instance.CaravanGlobalMax); } catch (Exception) { }   // 配 0=不限 时不能当分母
            Row("全图上限", EconomyMod.Core.Trade.MerchantUnits.Count + " / " + globalMax, Muted);
        }

        private void BuildEconomy(Kingdom k)
        {
            Header(UIHelpers.L("kp_tab_econ"));
            BuildCaravanBlock(k);
            Sep();
            bool ext = false;
            try { ext = Core.Compat.CompatMode.Active; } catch (Exception) { }
            Row("王室金库", TreasuryOf(k).ToString("0") + " 金", Gold);
            Row("税链", ext ? "外部接管（外交大修/帝盒）" : "本模组", ext ? Muted : Cyan);
            Row("上年收支", FlowOf(k), Cyan);
            Row("财富 / 人口", WealthOf(k));
            Row("贫富差距", GiniOf(k));

            UseColumn(1);
            Header("工厂");
            Row("金属工场", FactoryCount(k, Industry.FactoryKind.MetalWorks) + " 座");
            Row("装备工场", FactoryCount(k, Industry.FactoryKind.Armory) + " 座");
            Row("食品加工厂", FactoryCount(k, Industry.FactoryKind.FoodPlant) + " 座");

            UseColumn(2);
            Header("合计");
            Row("税基加成", (FactoryTaxBonus(k) * 100f).ToString("F1") + "%");
            Row("商业政策", PolicyCount(k));
        }



        private void BuildPolicy(Kingdom k)
        {
            bool playerNation = k != null && k.data != null && NationEngine.NationKingdomId == k.data.id;
            UseColumn(0);
            Header("国家持续政策");
            if (!playerNation) Lines("国家持续政策仅对当前认领国家可操作");
            else Row("政策槽位", NationEngine.SlotCount + " / " + (UnrestConfig.Instance != null ? UnrestConfig.Instance.PolicySlots : 0));
            for (int i = 0; i < NationEngine.PolicyKindCount; i++)
            {
                var kind = (NationEngine.PolicyKind)i;
                int tier = playerNation ? NationEngine.GetPolicyTier(kind) : -1;
                string state = tier >= 0 ? ("第 " + (tier + 1) + " 档") : (playerNation ? "未启用" : "仅玩家国");
                string fee = playerNation ? ((long)NationEngine.PolicyAnnualCost(kind, Math.Max(0, tier))).ToString("0") + " / 年" : "";
                Row(NationEngine.PolicyName(kind), state + (fee.Length > 0 ? " · " + fee : ""), tier >= 0 ? Cyan : Muted);
                if (playerNation)
                {
                    int nextTier = tier < 0 ? 0 : Math.Min(NationEngine.TierCount - 1, tier + 1);
                    bool canChange = tier < NationEngine.TierCount - 1;
                    string button = tier < 0 ? "启用" : (canChange ? "升档" : "停用");
                    MakeButton(_page, button, tier >= 0 ? NavOn : NavOff, _colX, _y, _colW * 0.42f, 24f, () =>
                    {
                        if (tier >= NationEngine.TierCount - 1)
                            EconomyMod.Core.Nation.NationCommand.Try(EconomyMod.Core.Nation.NationAction.PolicyDisable,
                                new EconomyMod.Core.Nation.NationCommandArgs { PolicyKind = kind });
                        else
                            EconomyMod.Core.Nation.NationCommand.Try(EconomyMod.Core.Nation.NationAction.PolicyEnable,
                                new EconomyMod.Core.Nation.NationCommandArgs { PolicyKind = kind, Tier = nextTier });
                        RefreshNow();
                    });
                    _y += 28f; AdvanceBottom();
                }
                Sep();
            }

            UseColumn(1);
            // 科技政策已随科技树整块移除
            Row("国家稳定度", StabilityOf(k).ToString(), Cyan);
            if (playerNation && UnrestConfig.Instance != null && UnrestConfig.Instance.CorruptionEnabled)
                Row("本年挪用总额（全局）", EconomyMod.Core.Cabinet.CorruptionEngine.EmbezzledThisYear.ToString("0"), Muted);

            UseColumn(2);
            Header("一次性法令");
            bool decreeAvailable = playerNation && UnrestConfig.Instance != null && UnrestConfig.Instance.NationPlayEnabled;
            MakeButton(_page, "紧急赈济", decreeAvailable ? NavOn : NavOff, _colX, _y, _colW, 30f, () =>
            {
                if (!decreeAvailable) return;
                EconomyMod.Core.Nation.NationCommand.Try(EconomyMod.Core.Nation.NationAction.DecreeRelief);
                RefreshNow();
            });
            _y += 34f; AdvanceBottom();
            MakeButton(_page, "国庆庆典", decreeAvailable ? NavOn : NavOff, _colX, _y, _colW, 30f, () =>
            {
                if (!decreeAvailable) return;
                EconomyMod.Core.Nation.NationCommand.Try(EconomyMod.Core.Nation.NationAction.DecreeFestival);
                RefreshNow();
            });
            _y += 34f; AdvanceBottom();
            Lines(playerNation ? "法令冷却与金库检查由命令门执行。" : "需先认领国家才能执行法令。");
        }

        /// <summary>IRowCanvas 实现：显式转发到窗口现有绘制助手（架构④）。</summary>
        void IRowCanvas.UseColumn(int index) { UseColumn(index); }
        void IRowCanvas.Header(string text) { Header(text); }
        void IRowCanvas.Lines(string text) { Lines(text); }
        void IRowCanvas.LinkRow(string label, string value, Action onClick, object obj, string kind)
        {
            if (onClick == null && obj is City c) onClick = () => JumpCity(c);
            LinkRow(label, value, onClick, obj, kind);
        }

        private void BuildCities(Kingdom k)
        {
            // 【架构④】行渲染搬到 RowsProviders（默认实现 CitiesRowsProvider，逻辑与原版一致）
            var provider = RowsProviders.For("cities");
            if (provider != null) { provider.Build(this, k); return; }
        }


        private void BuildPopulation(Kingdom k)
        {
            Header("人口金字塔（年龄 × 性别）");
            int[] bins = new int[10];
            int male = 0, female = 0;
            try
            {
                if (k.units != null)
                {
                    for (int i = 0; i < k.units.Count; i++)
                    {
                        var a = k.units[i];
                        if (a == null) continue;
                        int age = 0;
                        try { age = a.getAge(); } catch (Exception) { }
                        int b = age / 10;
                        if (b < 0) b = 0; if (b > 9) b = 9;
                        bins[b]++;
                        bool isMale = true;
                        try { isMale = a.isSexMale(); } catch (Exception) { }
                        if (isMale) male++; else female++;
                    }
                }
            }
            catch (Exception) { }

            // 原版那种金字塔：中间龄段标签，左边男、右边女，条长按人数比例（不再用字符块拼）
            var maleBins = new int[10];
            var femaleBins = new int[10];
            try
            {
                if (k.units != null)
                {
                    for (int i = 0; i < k.units.Count; i++)
                    {
                        var a = k.units[i];
                        if (a == null) continue;
                        int age = 0; try { age = a.getAge(); } catch (Exception) { }
                        int b = Mathf.Clamp(age / 10, 0, 9);
                        bool isMale = true; try { isMale = a.isSexMale(); } catch (Exception) { }
                        if (isMale) maleBins[b]++; else femaleBins[b]++;
                    }
                }
            }
            catch (Exception) { }
            int peak = 1;
            for (int i = 0; i < 10; i++) { if (maleBins[i] > peak) peak = maleBins[i]; if (femaleBins[i] > peak) peak = femaleBins[i]; }
            var maleCol = new Color32(96, 148, 200, 255);
            var femaleCol = new Color32(200, 126, 152, 255);
            const float bandH = 13f, bandGap = 2f, centerW = 54f, numW = 38f;
            float barMax = Mathf.Max(20f, _colW * 0.5f - centerW * 0.5f - numW - 6f);
            for (int bi = 9; bi >= 0; bi--)
            {
                float by = _y;
                Text(_page, _colX + _colW * 0.5f - centerW * 0.5f, by, centerW, bandH,
                    (bi * 10) + "-" + (bi * 10 + 9), 10f, Muted, TextAnchor.MiddleCenter);
                float mw = barMax * maleBins[bi] / (float)peak;
                float fw = barMax * femaleBins[bi] / (float)peak;
                if (mw > 1f)
                {
                    var mb = MakeImage(_page, _colX + numW + (barMax - mw), by + 1.5f, mw, bandH - 3f, maleCol);
                    mb.GetComponent<Image>().raycastTarget = false;
                }
                if (fw > 1f)
                {
                    var fb = MakeImage(_page, _colX + _colW - numW - barMax, by + 1.5f, fw, bandH - 3f, femaleCol);
                    fb.GetComponent<Image>().raycastTarget = false;
                }
                Text(_page, _colX, by, numW - 4f, bandH, maleBins[bi] > 0 ? maleBins[bi].ToString("0") : "", 9f, maleCol, TextAnchor.MiddleRight);
                Text(_page, _colX + _colW - numW + 4f, by, numW - 4f, bandH, femaleBins[bi] > 0 ? femaleBins[bi].ToString("0") : "", 9f, femaleCol, TextAnchor.MiddleLeft);
                _y += bandH + bandGap;
            }
            AdvanceBottom();
            Sep();

            UseColumn(1);
            Header("性别");
            Row("男", male.ToString("0"));
            Row("女", female.ToString("0"));
            Sep();
            Row("合计", (male + female).ToString("0"), Gold);
        }

        /// <summary>
        /// 【2026-11-17】趋势页改成**任意王国**的 GDP 柱状图（原来借用的卡片只认"玩家扮演的国家"，
        /// 普通王国永远返回 null ⇒ 页面显示"暂无历史"）。数据源仍是 HistoryService 的年度快照。
        /// </summary>
        /// <summary>大数字缩写：19690 → 19.7k（轴刻度用，避免挤爆 62px 边距）。</summary>
        private static string Compact(long v)
        {
            if (v >= 1000000L) return (v / 1000000f).ToString("F1") + "m";
            if (v >= 10000L) return (v / 1000f).ToString("F1") + "k";
            return v.ToString("0");
        }




        // ===== 行/构件（绝对定位） =====

        /// <summary>
        /// 分节标题 = 一张卡片的开头（照帝国盒子：BeginCard → 指标/表格行 → 卡片随内容长高）。
        /// 卡片底板在开头先占位，EndCard 时再按实际高度撑开并压到本卡内容下面。
        /// </summary>
        private void Header(string text)
        {
            CloseCard();
            _rowStripe = 0;
            _cardTop = _y;
            _cardBg = MakeImage(_page, _colX - 5f, _y - 5f, _colW + 10f, 12f, new Color(1f, 1f, 1f, 0.045f));
            _cardBg.GetComponent<Image>().raycastTarget = false;
            _cardSibling = _cardBg.transform.GetSiblingIndex();
            _cardOpen = true;

            float tx = _colX + 3f;
            var ico = IcoFor(text);
            if (ico != null)
            {
                var ib = MakeImage(_page, _colX + 3f, _y + 3f, 15f, 15f, Color.white);
                var ii = ib.GetComponent<Image>();
                ii.sprite = ico; ii.preserveAspect = true; ii.raycastTarget = false;
                tx += 21f;
            }
            // 卡片顶部高光，让每节有"卡片"而不是平面
            var gloss = MakeImage(_page, _colX - 5f, _y - 5f, _colW + 10f, 1f, new Color(0.82f, 0.70f, 0.44f, 0.55f));
            gloss.GetComponent<Image>().raycastTarget = false;

            Text(_page, tx, _y, _colX + _colW - tx, (22f), text, 16f, Gold, TextAnchor.MiddleLeft);
            _y += (23f);
            var rule = MakeImage(_page, _colX, _y, _colW, 1f, new Color(0.72f, 0.58f, 0.34f, 0.45f));
            rule.GetComponent<Image>().raycastTarget = false;
            _y += (5f);
            AdvanceBottom();
        }

        /// <summary>
        /// 地图模式按钮：选中=金色描边 + 铜色底 + 亮字，未选中=极淡底 + 灰字。
        /// 原版页签贴图在这个尺寸下选中/未选中几乎一样，用户看不出当前模式，所以自绘。
        /// </summary>
        private void MapModeButton(float x, float y, float w, float h, string label, bool active, Action onClick)
        {
            var go = new GameObject("KpMapMode", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_page, false);
            var img = go.GetComponent<Image>();
            img.color = active ? new Color32(104, 84, 44, 235) : new Color(1f, 1f, 1f, 0.05f);
            Place(go, x, y, w, h);
            if (active)
            {
                var outline = MakeImage(go.transform, 0f, 0f, w, h, new Color(0f, 0f, 0f, 0f));
                outline.GetComponent<Image>().raycastTarget = false;
                // 四条 1px 金边
                MakeImage(go.transform, 0f, 0f, w, 1f, new Color32(226, 196, 130, 255)).GetComponent<Image>().raycastTarget = false;
                MakeImage(go.transform, 0f, h - 1f, w, 1f, new Color32(226, 196, 130, 255)).GetComponent<Image>().raycastTarget = false;
                MakeImage(go.transform, 0f, 0f, 1f, h, new Color32(226, 196, 130, 255)).GetComponent<Image>().raycastTarget = false;
                MakeImage(go.transform, w - 1f, 0f, 1f, h, new Color32(226, 196, 130, 255)).GetComponent<Image>().raycastTarget = false;
            }
            Text(go.transform, 0f, 0f, w, h, label, 12f,
                active ? new Color32(250, 238, 198, 255) : new Color32(158, 168, 156, 255), TextAnchor.MiddleCenter);
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } });
        }

        /// <summary>图例小块：一个 8×8 色块 + 一段说明。</summary>
        private void LegendChip(float x, float y, Color32 color, string label)
        {
            var box = MakeImage(_page, _colX + x, y + 2f, 8f, 8f, color);
            box.GetComponent<Image>().raycastTarget = false;
            Text(_page, _colX + x + 11f, y, Mathf.Max(40f, _colW * 0.28f), 12f, label, 10f, Muted, TextAnchor.MiddleLeft);
        }

        /// <summary>结束当前卡片：按内容高度撑开底板，并压到本节所有内容之下。</summary>
        private void CloseCard()
        {
            if (!_cardOpen || _cardBg == null) { _cardOpen = false; _cardBg = null; return; }
            try
            {
                float h = Mathf.Max(26f, _y - _cardTop + 6f);
                var rt = _cardBg.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(_colW + 10f, h);
                _cardBg.transform.SetSiblingIndex(_cardSibling);
            }
            catch (Exception) { }
            _cardOpen = false;
            _cardBg = null;
        }

        private void Sep()
        {
            var go = MakeImage(_page, _colX, _y + (3f), _colW, (1f), SepColor);
            _y += (8f);
            AdvanceBottom();
        }

        private void Row(string label, string value, Color? valueColor = null)
        {
            Stripe();
            // 长数值（如「长柄武器 2 · 近战武器 2」）会越过自己的矩形压到左边的标签上。
            // 先把标签列收到 44%，再按可用宽度自动缩字号 / 截断加省略号。
            // 【文本统一】标签列只留 44%，剩余交给数值列；两边各自收口，数值只会缩字/截断，压不到标签上。
            float labelX = _colX;
            var ico = IcoFor(label);
            if (ico != null)
            {
                var ib = MakeImage(_page, _colX, _y + ((RowH) - 14f) * 0.5f, 14f, 14f, Color.white);
                var ii = ib.GetComponent<Image>();
                ii.sprite = ico; ii.preserveAspect = true; ii.raycastTarget = false;
                labelX += 19f;
            }
            // 【文本统一】一行两段走 TextLayout.PairRowAt：标签/数值靠锚点分列，
            // 数值列宽写死 56%，标签右边界 = 行右 − 数值列宽 − 8px ⇒ 只会缩字/截断，压不到标签上。
            float avail = _colW - (labelX - _colX);
            float valueW = Mathf.Min(_colW * 0.56f, Mathf.Max(24f, avail - 8f));
            TextLayout.PairRowAt((RectTransform)_page, labelX, _y, avail, RowH, label, value,
                FontOrNull(), 15f, 15f, Soft, valueColor ?? Value, valueW);
            _y += (RowH);
            AdvanceBottom();
        }

        /// <summary>
        /// 数值列自适应：先用 15 号，放不下换 12.5 号，仍然放不下就按估算字数截断加省略号。
        /// 估算口径：中文/全角按 1 个字号宽，英文数字按 0.62；宁可截断也不能压到左边标签上。
        /// </summary>
        private static string FitValue(string value, float width, out float size)
        {
            size = 15f;
            if (string.IsNullOrEmpty(value)) return "-";
            int room = Mathf.Max(3, Mathf.FloorToInt(width / 14.5f));
            if (value.Length <= room) return value;
            size = 12.5f;
            room = Mathf.Max(3, Mathf.FloorToInt(width / 11.5f));
            if (value.Length <= room) return value;
            return value.Substring(0, Mathf.Max(1, room - 1)) + "…";
        }

        private static readonly System.Collections.Generic.Dictionary<string, Sprite> _icoCache =
            new System.Collections.Generic.Dictionary<string, Sprite>();

        /// <summary>
        /// 行首小图标：全部用游戏自带图标（ui/Icons/*），按标签关键字挑一个；取不到返回 null，
        /// 行里只显示文字，绝不画白框。
        /// </summary>
        private static Sprite IcoFor(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string path = null;
            if (label.Contains("人口")) path = "ui/Icons/iconPopulation";
            else if (label.Contains("军队") || label.Contains("编制") || label.Contains("兵种") || label.Contains("战绩") || label.Contains("军团")) path = "ui/Icons/iconArmy";
            else if (label.Contains("首都") || label.Contains("城市") || label.Contains("核心城市")) path = "ui/Icons/iconCity";
            else if (label.Contains("国王") || label.Contains("年龄") || label.Contains("性格") || label.Contains("在位") || label.Contains("联盟") || label.Contains("主亚种") || label.Contains("氏族")) path = "ui/Icons/iconKingdom";
            else if (label.Contains("国库") || label.Contains("GDP") || label.Contains("财富") || label.Contains("贫富") || label.Contains("富足") || label.Contains("特产")) path = "ui/Icons/iconResPie";
            else if (label.Contains("稳定") || label.Contains("压力") || label.Contains("反抗") || label.Contains("镇压")) path = "ui/Icons/iconSuppress";
            else if (label.Contains("幸福")) path = "ui/Icons/iconHappiness_3";
            else if (label.Contains("建国") || label.Contains("年份") || label.Contains("时代")) path = "ui/Icons/iconEraFlourish";
            else if (label.Contains("文化") || label.Contains("语言") || label.Contains("宗教")) path = "ui/Icons/iconVillages";
            else if (label.Contains("领土") || label.Contains("地块") || label.Contains("陆地")) path = "ui/Icons/iconVillages";
            if (path == null) return null;
            Sprite cached;
            if (_icoCache.TryGetValue(path, out cached)) return cached;
            Sprite sp = null;
            try { sp = SpriteTextureLoader.getSprite(path); } catch (Exception) { }
            _icoCache[path] = sp;
            return sp;
        }

        /// <summary>斑马行：隔行铺一层几乎看不见的浅色，长表格读起来不会串行（原版窗口的表格就是这么做的）。</summary>
        private void Stripe()
        {
            if ((_rowStripe++ & 1) == 1) return;
            var band = MakeImage(_page, _colX, _y, _colW, (RowH), new Color(1f, 1f, 1f, 0.03f));
            band.GetComponent<Image>().raycastTarget = false;
        }

        private void LinkRow(string label, string value, Action onClick, object obj = null, string kind = null)
        {
            var hit = MakeImage(_page, _colX, _y, _colW, (RowH), new Color(1f, 1f, 1f, 0.02f));
            // 【修·关键】MakeImage 默认 raycastTarget=false ⇒ 之前所有可跳转行其实都点不动
            var hitImg = hit.GetComponent<Image>();
            if (hitImg != null) hitImg.raycastTarget = true;
            var btn = hit.AddComponent<Button>();
            btn.targetGraphic = hitImg;
            btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } });
            // 【文本统一】可跳转行与 Row 同口径：标签/数值各自收口，青色数值同样缩字/截断。
            float linkLabelW = _colW * 0.44f, linkValueW = _colW - linkLabelW;
            float linkSize = 15f;
            string linkShown = value ?? string.Empty;
            Text(_page, _colX, _y, linkLabelW, (RowH), label, 15f, Soft, TextAnchor.MiddleLeft);
            Text(_page, _colX + linkLabelW, _y, linkValueW, (RowH), linkShown, linkSize, Cyan, TextAnchor.MiddleRight);
            if (obj != null && !string.IsNullOrEmpty(kind)) ObjTip(hit, obj, kind);
            _y += (RowH);
            AdvanceBottom();
        }

        private void Lines(string text)
        {
            Text(_page, _colX, _y, _colW, (20f), text, 13f, Muted, TextAnchor.UpperLeft);
            _y += (19f);
            AdvanceBottom();
        }

        private void AdvanceBottom()
        {
            if (_colYs != null && _colIndex >= 0 && _colIndex < _colYs.Length) _colYs[_colIndex] = _y;
            if (_y > _maxBottom) _maxBottom = _y;
        }

        /// <summary>套本体 9-slice 精灵（皮肤唯一来源 VanillaSkin，不自绘）。</summary>
        private static void ApplyVanillaSprite(Image img, Sprite sp)
        {
            if (img == null || sp == null) return;
            img.sprite = sp;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = WideKit.VanillaBorderMultiplier;
            img.color = Color.white;
        }

        /// <summary>照近代战争 PoliticsWidgets.Place 的做法：左上锚点 + 绝对坐标；**这里统一乘 ()**，
        /// 所以所有调用点都传「未缩放」的设计稿坐标（1080×720 稿），自身再被 ui_scale 缩放。</summary>
        private void Place(GameObject go, float x, float y, float w, float h)
        {
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) return;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2((x), -(y));
            rt.sizeDelta = new Vector2((w), (h));
        }

        private GameObject MakeImage(Transform parent, float x, float y, float w, float h, Color color)
        {
            var go = new GameObject("KpImg", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            Place(go, x, y, w, h);
            return go;
        }

        private GameObject Text(Transform parent, float x, float y, float w, float h, string text,
            float size, Color color, TextAnchor anchor)
        {
            var go = new GameObject("KpText", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = text;
            t.fontSize = Mathf.RoundToInt((size));
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            try { t.font = LocalizedTextManager.current_font; } catch (Exception) { }
            Place(go, x, y, w, h);
            // 【文本统一】绝对定位的文本也收口：按设计宽 w 缩字 → 再超就截断加省略号，
            // 结构上画不出自己的矩形（原来 Overflow 会直接压到邻居身上）。
            try { TextLayout.FitSingle(t, Fs(w)); } catch (Exception) { }
            return go;
        }

        /// <summary>当前本地化字体（取不到就交给 Text 用默认字体，绝不抛）。</summary>
        private static Font FontOrNull()
        {
            try { return LocalizedTextManager.current_font; } catch (Exception) { return null; }
        }

        /// <summary>左侧竖排导航（兼容入口：页内 30 高）。</summary>
        private void NavItem(float y, string label, bool active, Action onClick)
        {
            NavItemTo(_page, y, 30f, label, active, onClick);
        }

        /// <summary>
        /// 左侧竖排导航：选中项用铜金左标 + 深青底，未选中是极淡底 + 暗青左标。
        /// 【2026-12-08】加 parent / 行高参数：页签栏已挂在固定的 _navRail 上（不随内容滚动），
        ///   行距与行高由 BuildNavRail 按可视高度算出，压行距时不缩字号（15 号在 16–30 高里都放得下）。
        /// </summary>
        private GameObject NavItemTo(Transform parent, float y, float h, string label, bool active, Action onClick)
        {
            try
            {
                if (parent == null) parent = _page;
                float itemH = Mathf.Max(14f, h);
                var go = new GameObject("KpNav", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(parent, false);
                var img = go.GetComponent<Image>();
                // 原版页签材质：选中=tab_on、未选中=tab_off（和原版窗口完全同一张图）
                bool skinned = false;
                try
                {
                    var sp = active ? VanillaSkin.TabOnSprite : VanillaSkin.TabOffSprite;
                    if (sp != null)
                    {
                        img.sprite = sp;
                        img.type = Image.Type.Sliced;
                        img.pixelsPerUnitMultiplier = WideKit.VanillaBorderMultiplier;
                        img.color = Color.white;
                        skinned = true;
                    }
                }
                catch (Exception) { }
                if (!skinned) img.color = active ? new Color32(31, 64, 62, 245) : new Color(1f, 1f, 1f, 0.014f);
                Place(go, 0f, y, NavW, itemH);
                if (!skinned)
                {
                    float accentH = Mathf.Max(8f, itemH - 6f);
                    var accentLegacy = MakeImage(go.transform, 0f, 3f, 3f, accentH,
                        active ? new Color32(226, 192, 122, 255) : new Color32(60, 96, 100, 210));
                    accentLegacy.GetComponent<Image>().raycastTarget = false;
                }
                Text(go.transform, 12f, 0f, NavW - 16f, itemH, label, 15f,
                    active ? new Color32(246, 230, 190, 255) : new Color32(158, 176, 180, 255),
                    TextAnchor.MiddleLeft);
                var btn = go.GetComponent<Button>();
                btn.targetGraphic = img;
                btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } });
                return go;
            }
            catch (Exception) { return null; }
        }

        private GameObject MakeButton(Transform parent, string label, Color bg, float x, float y, float w, float h, Action onClick)
        {
            var go = new GameObject("KpBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var bimg = go.GetComponent<Image>();
            bimg.color = bg;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bimg;
            btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } });
            Place(go, x, y, w, h);
            // 本体页签贴图会把颜色强制刷白（选中态其实一直没显示出来），改用自绘铜色底线
            var rim = MakeImage(go.transform, 0f, h - 1f, w, 1f, new Color(0.72f, 0.58f, 0.34f, 0.35f));
            rim.GetComponent<Image>().raycastTarget = false;
            Text(go.transform, 8f, 0f, w - 10f, h, label, 13f, new Color32(216, 226, 228, 255), TextAnchor.MiddleLeft);
            return go;
        }

        private GameObject MakeInput(Transform parent, float x, float y, float w, float h, string value,
            float size, Color color, Action<string> onEnd)
        {
            var go = new GameObject("KpInput", typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            var iimg = go.GetComponent<Image>();
            iimg.color = new Color32(9, 24, 30, 230);
            Place(go, x, y, w, h);
            var under = MakeImage(go.transform, 0f, h - 1f, w, 1f, new Color(0.72f, 0.58f, 0.34f, 0.65f));
            under.GetComponent<Image>().raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            var t = textGo.GetComponent<Text>();
            t.supportRichText = false;
            t.color = color;
            t.fontSize = Mathf.RoundToInt((size));
            t.alignment = TextAnchor.MiddleLeft;
            try { t.font = LocalizedTextManager.current_font; } catch (Exception) { }
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 1f); trt.offsetMax = new Vector2(-6f, -1f);

            var input = go.GetComponent<InputField>();
            input.targetGraphic = go.GetComponent<Image>();
            input.textComponent = t;
            input.lineType = InputField.LineType.SingleLine;
            input.text = value ?? "";
            input.onEndEdit.AddListener(s => { try { onEnd(s); } catch (Exception) { } RefreshNow(); });
            return go;
        }

        /// <summary>幸福：本国居民 happiness 比率均值 ×100（原版顶部蛋糕格的口径近似）。</summary>
        private static string HappinessOf(Kingdom k)
        {
            try
            {
                if (k.units == null || k.units.Count == 0) return "-";
                float sum = 0f; int n = 0;
                for (int i = 0; i < k.units.Count; i++)
                {
                    var a = k.units[i];
                    if (a == null) continue;
                    try { sum += a.getHappinessRatio(); n++; } catch (Exception) { }
                }
                return n > 0 ? (sum / n * 100f).ToString("F0") : "-";
            }
            catch (Exception) { return "-"; }
        }

        /// <summary>富足：本国各城食物总量合计（原版顶部树叶格的口径近似）。</summary>
        private static string AbundanceOf(Kingdom k)
        {
            try
            {
                long sum = 0;
                if (k.cities != null)
                    for (int i = 0; i < k.cities.Count; i++)
                    {
                        var c = k.cities[i];
                        if (c == null) continue;
                        try { sum += c.getTotalFood(); } catch (Exception) { }
                    }
                return sum.ToString("0");
            }
            catch (Exception) { return "-"; }
        }

        /// <summary>政务：命运（时代/民怨/稳定）+ 税制（逐城四阶层）+ 法律（政策）。这是"我们自己做的"版本。</summary>
        private void BuildGov(Kingdom k)
        {
            Header("命运");
            Row("研究点", 0.ToString("0"));
            Row("民怨", Cabinet.CabinetPressure.Get(k).ToString("0"));
            // 【C3 2026-11-19】稳定系统已实装
            int kStab = StabilityOf(k);
            Row("稳定", kStab + " / 100", kStab >= 70 ? Cyan : (kStab >= 40 ? WideKit.Orange : WideKit.Red));

            UseColumn(1);
            Header("税制（各城四阶层）");
            int cities = 0; float sumN = 0f, sumB = 0f, sumC = 0f, sumS = 0f;
            try
            {
                if (k.cities != null)
                    for (int i = 0; i < k.cities.Count; i++)
                    {
                        var c = k.cities[i];
                        if (c == null) continue;
                        cities++;
                        sumN += Data.CityEconomy.TaxRateOf(c, (int)Core.Estates.EstateSet.Noble, k);
                        sumS += Data.CityEconomy.TaxRateOf(c, (int)Core.Estates.EstateSet.Soldier, k);
                        sumB += Data.CityEconomy.TaxRateOf(c, (int)Core.Estates.EstateSet.Merchant, k);
                        sumC += Data.CityEconomy.TaxRateOf(c, (int)Core.Estates.EstateSet.Peasant, k);
                    }
            }
            catch (Exception) { }
            if (cities > 0)
            {
                Row("贵族", (sumN / cities * 100f).ToString("F0") + "%");
                Row("士兵", (sumS / cities * 100f).ToString("F0") + "%");
                Row("市民", (sumB / cities * 100f).ToString("F0") + "%");
                Row("平民", (sumC / cities * 100f).ToString("F0") + "%");
                Sep();
                MakeButton(_page, "全体 -1%", new Color(0.24f, 0.27f, 0.32f, 0.95f), _colX, _y, _colW * 0.48f, (24f), () => ShiftTax(k, -0.01f));
                MakeButton(_page, "全体 +1%", new Color(0.24f, 0.27f, 0.32f, 0.95f), _colX + _colW * 0.52f, _y, _colW * 0.48f, (24f), () => ShiftTax(k, 0.01f));
                _y += (28f);
                AdvanceBottom();
            }
            else Lines("本国暂无城市");

            UseColumn(2);
            Header("宗教");
            LinkRow("国教", Safe(() => k.getReligion() != null ? k.getReligion().name : "-"),
                () => JumpReligion(k), k.getReligion(), "religion");
            Row("神殿", Core.Faith.ReligionEngine.TemplesOf(k) + " 座");
            Row("凝聚力", Core.Faith.ReligionEngine.CohesionOf(k) + " / 100", Cyan);
            Row("教义", FaithText(k), WideKit.Orange);
            Row("少数派", Safe(() => (Core.Faith.ReligionEngine.MinorityShareOf(k) * 100f).ToString("F0") + "%"));
            Row("藏书", BooksOf(k) + " 本", Cyan);
            Row("书位", BookSlotsOf(k) + " 个");
            MakeButton(_page, Core.Faith.ReligionEngine.HasPolicy(k, Core.Faith.ReligionEngine.PolicyTolerance) ? "宽容：开" : "宽容：关",
                Core.Faith.ReligionEngine.HasPolicy(k, Core.Faith.ReligionEngine.PolicyTolerance) ? NavOn : NavOff,
                _colX, _y, _colW * 0.48f, 24f, () =>
                {
                    Core.Faith.ReligionEngine.SetPolicy(k, Core.Faith.ReligionEngine.PolicyTolerance);
                    RefreshNow();
                });
            MakeButton(_page, Core.Faith.ReligionEngine.HasPolicy(k, Core.Faith.ReligionEngine.PolicyPersecution) ? "迫害：开" : "迫害：关",
                Core.Faith.ReligionEngine.HasPolicy(k, Core.Faith.ReligionEngine.PolicyPersecution) ? NavOn : NavOff,
                _colX + _colW * 0.52f, _y, _colW * 0.48f, 24f, () =>
                {
                    Core.Faith.ReligionEngine.SetPolicy(k, Core.Faith.ReligionEngine.PolicyPersecution);
                    RefreshNow();
                });
            _y += 28f;
            AdvanceBottom();
            Header("法律");
            for (int i = 0; i < 4; i++)
            {
            }
        }

        /// <summary>全国四阶层税率同步加减（千分点精度，夹在 [0,60%]）。</summary>
        private static void ShiftTax(Kingdom k, float delta)
        {
            try
            {
                if (k.cities == null) return;
                for (int i = 0; i < k.cities.Count; i++)
                {
                    var c = k.cities[i];
                    if (c == null) continue;
                    for (int e = 0; e < 4; e++)
                    {
                        float rate = Data.CityEconomy.TaxRateOf(c, e, k);
                        Data.CityEconomy.SetTaxRate(c, e, Data.CityEconomy.ClampTaxRate(rate + delta));
                    }
                }
            }
            catch (Exception) { }
        }

        // ===== 原版 Tooltip 接入（近代战争 UiTheme.Hint 的同一套：TooltipAsset + Tooltip.show）=====

        internal const string HintType = "ce_ui_hint";
        private static bool _hintRegistered;

        public static void EnsureHintAssetPublic() { EnsureHintAsset(); }

        private static void EnsureHintAsset()
        {
            if (_hintRegistered) return;
            _hintRegistered = true;
            try
            {
                if (!AssetManager.tooltips.has(HintType))
                {
                    AssetManager.tooltips.add(new TooltipAsset
                    {
                        id = HintType,
                        callback = (tip, type, data) =>
                        {
                            try { UiHint.SetText(tip.name, data.tip_name); } catch (Exception) { }
                            try { tip.setDescription(data.tip_description); } catch (Exception) { }
                        }
                    });
                }
            }
            catch (Exception) { }
        }

        /// <summary>给控件挂「鼠标悬停显示说明」——走游戏自带的 Tooltip 系统（不自己画提示框）。</summary>
        /// <summary>对象提示：走原版 Tooltip（TooltipData 里带 city/kingdom/... 引用），显示原版对象卡片。</summary>
        private static void ObjTip(GameObject go, object obj, string kind)
        {
            // 【2026-11-18 手感修】原来的自建悬浮提示会显示「unit / 点击可打开该对象」这种占位文案，
            // 明显不如原版卡片。这里只保留「可点击」这一件事，不再挂自建 tooltip。
            if (go == null) return;
            try
            {
                var g = go.GetComponent<Graphic>();
                if (g != null) g.raycastTarget = true;
            }
            catch (Exception) { }
        }

        private static void Tip(GameObject go, string title, string body)
        {
            if (go == null) return;
            try
            {
                EnsureHintAsset();
                var hint = go.GetComponent<CeHint>();
                if (hint == null) hint = go.AddComponent<CeHint>();
                hint.Title = title;
                hint.Body = body;
                var g = go.GetComponent<Graphic>();
                if (g == null) g = go.GetComponentInChildren<Graphic>();
                if (g != null) g.raycastTarget = true;
            }
            catch (Exception) { }
        }

        private static string EstSeaIncome(Kingdom k)
        {
            try
            {
                var cfg = Models.UnrestConfig.Instance;
                if (cfg == null || !cfg.SeaTradeEnabled) return "0 金";
                int routes = Core.Trade.SeaTrade.RoutesOf(k);
                if (routes <= 0) return "0 金";
                float bonus = 1f;
                try { bonus = 0f; } catch (Exception) { }
                if (bonus <= 0f) bonus = 1f;
                long income = (long)Math.Round(Math.Max(1, cfg.SeaTradeRouteIncome) * bonus) * routes;
                return income.ToString("0") + " 金";
            }
            catch (Exception) { return "-"; }
        }

        private static int WarsOf(Kingdom k)
        {
            int n = 0;
            try
            {
                if (k == null || World.world == null || World.world.wars == null) return 0;
                var list = World.world.wars.list;
                for (int i = 0; i < list.Count; i++)
                {
                    var w = list[i];
                    if (w == null || w.isRekt()) continue;
                    bool hit = false;
                    try
                    {
                        if (w.data != null && w.data.winner != WarWinner.Nobody) continue;   // 已结束
                        hit = w.hasKingdom(k);
                    }
                    catch (Exception) { }
                    if (hit) n++;
                }
            }
            catch (Exception) { }
            return n;
        }

        private static int AlliesOf(Kingdom k)
        {
            int n = 0;
            try
            {
                var a = k != null ? k.getAlliance() : null;
                if (a == null) return 0;
                var all = World.world.kingdoms.list;
                for (int i = 0; i < all.Count; i++)
                {
                    var kk = all[i];
                    if (kk == null || kk.isRekt() || kk == k) continue;
                    try { if (kk.getAlliance() == a) n++; } catch (Exception) { }
                }
            }
            catch (Exception) { }
            return n;
        }

        private static int TradeWarsOf(Kingdom k)
        {
            int n = 0;
            try
            {
                var all = World.world.kingdoms.list;
                for (int i = 0; i < all.Count; i++)
                {
                    var kk = all[i];
                    if (kk == null || kk.isRekt() || kk == k) continue;
                    try { if (Core.Trade.TradeWar.IsTradeWar(k, kk)) n++; } catch (Exception) { }
                }
            }
            catch (Exception) { }
            return n;
        }

        /// <summary>外交分区：战争 / 联盟 / 对其余王国的关系（原版 hasKingdom、Alliance.kingdoms_list）</summary>


        // ===== 数据 =====

        private static long TreasuryOf(Kingdom k)
        {
            try { long v; if (Integration.Integration.Treasury.TryRead(k, out v)) return v; } catch (Exception) { }
            return 0L;
        }

        private static string FlowOf(Kingdom k)
        {
            try
            {
                var f = Treasury.MoneyFlow.Aggregate(k);
                return "+" + f.Inflow.ToString("0") + " / −" + f.Outflow.ToString("0");
            }
            catch (Exception) { return "-"; }
        }

        private static string WealthOf(Kingdom k)
        {
            try
            {
                KingdomStats st;
                if (EconomyEngine.KingdomStats.TryGetValue(k.id, out st) && st != null)
                    return "人均 " + st.AvgWealth.ToString("F1") + " · " + st.ActorCount.ToString("0") + " 人";
            }
            catch (Exception) { }
            return "-";
        }

        private static string GiniOf(Kingdom k)
        {
            try
            {
                KingdomStats st;
                if (EconomyEngine.KingdomStats.TryGetValue(k.id, out st) && st != null) return st.GiniCoefficient.ToString("F3");
            }
            catch (Exception) { }
            return "-";
        }

        private static string KingOf(Kingdom k)
        {
            try
            {
                if (k.king == null) return "-";
                string n = k.king.getName();
                int age = 0;
                try { age = k.king.getAge(); } catch (Exception) { }
                return age > 0 ? (n + "（" + age + "）") : n;
            }
            catch (Exception) { return "-"; }
        }

        /// <summary>
        /// 【2026-12-09】国级稳定：帝盒在场读认领国各城 CityStabilitySystem.Effective 的**等权平均**；
        /// 帝盒不在场退回我们自己的 StabilityEngine。同一个词在全模组只给一个数。
        /// </summary>
        private static int StabilityOf(Kingdom k)
        {
            if (k == null) return 0;
            float v;
            if (EconomyMod.Core.Compat.EmpirecraftDisplay.TryNationalStability(k, out v)) return Mathf.RoundToInt(v);
            try { return EconomyMod.Core.Unrest.StabilityEngine.GetKingdomStability(k.id); } catch (Exception) { return 0; }
        }

        private static int TileCountOf(Kingdom k)
        {
            int n = 0;
            try
            {
                if (k.cities != null)
                    for (int i = 0; i < k.cities.Count; i++)
                    {
                        var c = k.cities[i];
                        if (c == null || c.zones == null) continue;
                        n += c.zones.Count;
                    }
            }
            catch (Exception) { }
            return n;
        }

        private static int FactoryCount(Kingdom k, Industry.FactoryKind kind)
        {
            int n = 0;
            try
            {
                if (k.cities != null)
                    for (int i = 0; i < k.cities.Count; i++)
                        if (k.cities[i] != null && Industry.Factory.Has(k.cities[i], kind)) n++;
            }
            catch (Exception) { }
            return n;
        }

        private static float FactoryTaxBonus(Kingdom k)
        {
            float sum = 0f;
            try
            {
                if (k.cities != null)
                    for (int i = 0; i < k.cities.Count; i++)
                        if (k.cities[i] != null) sum += Industry.Factory.TaxBaseBonusOf(k.cities[i]);
            }
            catch (Exception) { }
            return sum;
        }

        /// <summary>该国宗教当前挂的古典教义（中文名，取不到就显示 id）。</summary>
        private static string FaithText(Kingdom k)
        {
            try
            {
                var r = k != null ? k.getReligion() : null;
                if (r == null) return "-";
                var names = new List<string>();
                string[] all = Core.Faith.ReligionTraits.All;
                for (int i = 0; i < all.Length; i++)
                {
                    bool has = false;
                    try { has = r.hasTrait(all[i]); } catch (Exception) { }
                    if (!has) continue;
                    string loc = UIHelpers.L("religion_trait_" + all[i]);
                    names.Add(string.IsNullOrEmpty(loc) || loc == ("religion_trait_" + all[i]) ? all[i] : loc);
                }
                return names.Count > 0 ? string.Join("·", names.ToArray()) : "无";
            }
            catch (Exception) { return "-"; }
        }

        /// <summary>全国藏书总数（原版 City.countBooks 累加；只展示，不接科技点）。</summary>
        /// <summary>全国书位总数（带 book_slots 的建筑累加）。</summary>
        /// <summary>文化分区：宗教（国教/教义/凝聚力/少数派）与书籍（藏书/书位）合并展示。</summary>


        private static int BookSlotsOf(Kingdom k)
        {
            int n = 0;
            try
            {
                if (k == null || k.cities == null) return 0;
                for (int i = 0; i < k.cities.Count; i++)
                {
                    var c = k.cities[i];
                    if (c == null || c.buildings == null) continue;
                    for (int b = 0; b < c.buildings.Count; b++)
                    {
                        var bd = c.buildings[b];
                        if (bd == null || bd.asset == null) continue;
                        n += Math.Max(0, bd.asset.book_slots);
                    }
                }
            }
            catch (Exception) { }
            return n;
        }

        private static int BooksOf(Kingdom k)
        {
            int n = 0;
            try
            {
                if (k == null || k.cities == null) return 0;
                for (int i = 0; i < k.cities.Count; i++)
                {
                    var c = k.cities[i];
                    if (c == null) continue;
                    try { n += c.countBooks(); } catch (Exception) { }
                }
            }
            catch (Exception) { }
            return n;
        }

        private static string PolicyCount(Kingdom k)
        {
            int on = 0;
            return on + " / 4";
        }

        // ===== 改名 / 跳转 =====

        /// <summary>打开原版人物窗口（原版入口 ActionLibrary.openUnitWindow；先压制自动收起）。</summary>
        /// <summary>
        /// 打开原版人物窗口。优先用原版入口 ActionLibrary.openUnitWindow；
        /// 任何异常再走「同一条路的手工版」（SelectedUnit.select + showWindow("unit")），
        /// 保证点国王/城主一定能进人物界面。
        /// </summary>
        /// <summary>原版打开人物窗口的方式（选中 + 打开 unit 窗口，跳过动画），不先拆掉自己的窗口。</summary>
        private static void OpenVanillaUnitWindow(Actor a)
        {
            if (a == null) return;
            try { SelectedUnit.select(a); } catch (Exception) { }
            try { ScrollWindow.showWindow("unit", pSkipAnimation: true); } catch (Exception) { }
        }

        private void JumpActor(Actor a)
        {
            if (a == null) { Debug.Log("[ClassicalEconomics] 人物跳转：目标为空"); return; }
            _suppressUntil = Time.unscaledTime + 8f;
            _suppressShowUntil = Time.unscaledTime + 8f;
            Core.UIPanelGate.Suppress(8f);
            try { Hide(); } catch (Exception) { }
            try
            {
                ActionLibrary.openUnitWindow(a);
                Debug.Log("[ClassicalEconomics] 人物跳转：已打开 " + (a.getName() ?? "?"));
                return;
            }
            catch (Exception e1)
            {
                Debug.LogWarning("[ClassicalEconomics] openUnitWindow 失败，走手工路径: " + e1.Message);
            }
            try
            {
                // 照参考实现（近代战争 PersonLocator）：select 后 showWindow(..., pSkipAnimation: true)
                SelectedUnit.select(a);
                ScrollWindow.showWindow("unit", pSkipAnimation: true);
            }
            catch (Exception e2)
            {
                Debug.LogWarning("[ClassicalEconomics] 人物跳转失败: " + e2.Message);
            }
        }


        private static void RenameKingdom(Kingdom k, string input)
        {
            try
            {
                if (k == null || k.isRekt() || string.IsNullOrWhiteSpace(input)) return;
                string name = input.Trim();
                if (name == k.data.name) return;

                k.data.custom_name = true;
                k.setName(name);
                long id = k.getID();
                foreach (var war in World.world.wars)
                    if (!war.isRekt() && war.data.started_by_kingdom_id == id) war.data.started_by_kingdom_name = name;
                foreach (var a in World.world.alliances)
                    if (!a.isRekt() && a.data.founder_kingdom_id == id) a.data.founder_kingdom_name = name;
                foreach (var r in World.world.religions)
                    if (!r.isRekt() && r.data.creator_kingdom_id == id) r.data.creator_kingdom_name = name;
                foreach (var c in World.world.cultures)
                    if (!c.isRekt() && c.data.creator_kingdom_id == id) c.data.creator_kingdom_name = name;
                foreach (var cl in World.world.clans)
                    if (!cl.isRekt() && cl.data.founder_kingdom_id == id) cl.data.founder_kingdom_name = name;
                foreach (var l in World.world.languages)
                    if (!l.isRekt() && l.data.creator_kingdom_id == id) l.data.creator_kingdom_name = name;
                foreach (var f in World.world.families)
                    if (!f.isRekt() && f.data.founder_kingdom_id == id) f.data.founder_kingdom_name = name;
                foreach (var b in World.world.books)
                    if (!b.isRekt() && b.data.author_kingdom_id == id) b.data.author_kingdom_name = name;
                foreach (var it in World.world.items)
                    if (!it.isRekt() && it.data.creator_kingdom_id == id) it.data.from = name;
                foreach (var army in World.world.armies)
                    if (!army.isRekt() && army.getKingdom() == k) army.onKingdomNameChange();
            }
            catch (Exception) { }
        }

        private static void JumpCity(Kingdom k)
        {
            try { if (k != null && k.capital != null) JumpCity(k.capital); }
            catch (Exception) { }
        }

        private static void JumpCity(City city)
        {
            try { if (city != null && !city.isRekt()) { SelectedMetas.selected_city = city; ScrollWindow.showWindow("city"); } }
            catch (Exception) { }
        }

        private void JumpArmy(Army army)
        {
            try { if (army != null && !army.isRekt()) { SelectedMetas.selected_army = army; ScrollWindow.showWindow("army"); } }
            catch (Exception) { }
        }

        private void JumpKingdom(Kingdom kingdom)
        {
            try { if (kingdom != null && !kingdom.isRekt()) { SelectedMetas.selected_kingdom = kingdom; ScrollWindow.showWindow("kingdom"); } }
            catch (Exception) { }
        }

        private static void JumpClan(Kingdom k)
        {
            try { var c = k != null && k.king != null ? k.king.clan : null; if (c != null) { SelectedMetas.selected_clan = c; ScrollWindow.showWindow("clan"); } }
            catch (Exception) { }
        }

        private static void JumpCulture(Kingdom k)
        {
            try { if (k != null && k.culture != null) { SelectedMetas.selected_culture = k.culture; ScrollWindow.showWindow("culture"); } }
            catch (Exception) { }
        }

        private static void JumpReligion(Kingdom k)
        {
            try { if (k != null && k.religion != null) { SelectedMetas.selected_religion = k.religion; ScrollWindow.showWindow("religion"); } }
            catch (Exception) { }
        }

        private static void JumpLanguage(Kingdom k)
        {
            try { if (k != null && k.language != null) { SelectedMetas.selected_language = k.language; ScrollWindow.showWindow("language"); } }
            catch (Exception) { }
        }

        private static void JumpAlliance(Kingdom k)
        {
            try { var a = k != null ? k.getAlliance() : null; if (a != null) { SelectedMetas.selected_alliance = a; ScrollWindow.showWindow("alliance"); } }
            catch (Exception) { }
        }

        private static string Safe(Func<string> f)
        {
            try { return f(); } catch (Exception) { return "-"; }
        }
    }
}

namespace EconomyMod.UI
{
    /// <summary>近代战争 UiTheme.UiHint 同款：悬停调原版 Tooltip.show 显示标题与说明。</summary>
    public class CeHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string Title;
        public string Body;

        public void OnPointerEnter(PointerEventData e)
        {
            try
            {
                Tooltip.show(gameObject, KingdomPanelWindow.HintType,
                    new TooltipData { tip_name = Title ?? "", tip_description = Body ?? "" });
            }
            catch (System.Exception) { }
        }

        public void OnPointerExit(PointerEventData e)
        {
            try { Tooltip.hideTooltip(); } catch (System.Exception) { }
        }

        private void OnDisable()
        {
            try { if (Tooltip.isShowingFor(gameObject)) Tooltip.hideTooltip(); } catch (System.Exception) { }
        }
    }

    internal static class UiHint
    {
        internal static void SetText(object target, string value)
        {
            try
            {
                var t = target as UnityEngine.UI.Text;
                if (t != null) { t.text = value ?? ""; return; }
                var go = target as GameObject;
                if (go != null)
                {
                    var tt = go.GetComponent<UnityEngine.UI.Text>();
                    if (tt != null) tt.text = value ?? "";
                }
            }
            catch (System.Exception) { }
        }
    }
}

namespace EconomyMod.UI
{
    /// <summary>对象提示：调原版 Tooltip.show(type, TooltipData) 显示对象卡片（与近代战争/本体一致，不自绘）。</summary>
    public class CeObjHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public object Target;
        public string Kind;

        public void OnPointerEnter(PointerEventData e)
        {
            try
            {
                var data = new TooltipData();
                switch (Kind)
                {
                    case "city": data.city = Target as City; break;
                    case "kingdom": data.kingdom = Target as Kingdom; break;
                    case "culture": data.culture = Target as Culture; break;
                    case "religion": data.religion = Target as Religion; break;
                    case "language": data.language = Target as Language; break;
                    case "clan": data.clan = Target as Clan; break;
                    case "alliance": data.alliance = Target as Alliance; break;
                    case "unit": data.actor = Target as Actor; break;
                    case "subspecies": data.subspecies = Target as Subspecies; break;
                }
                if (AssetManager.tooltips != null && AssetManager.tooltips.has(Kind))
                {
                    Tooltip.show(gameObject, Kind, data);
                }
                else
                {
                    Tooltip.show(gameObject, KingdomPanelWindow.HintType,
                        new TooltipData { tip_name = Kind, tip_description = "点击可打开该对象" });
                }
            }
            catch (System.Exception) { }
        }

        public void OnPointerExit(PointerEventData e)
        {
            try { Tooltip.hideTooltip(); } catch (System.Exception) { }
        }

        private void OnDisable()
        {
            try { if (Tooltip.isShowingFor(gameObject)) Tooltip.hideTooltip(); } catch (System.Exception) { }
        }
    }
}

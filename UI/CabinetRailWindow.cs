using System;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Core;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 按用户参考图】左侧竖条（维多利亚 3 风格）：
    ///   · 一条**实心竖带**（深墨绿底 + 1px 金边），不是透明块；
    ///   · 沿右边沿**凸出圆形按钮**（圆按钮一半在带内、一半悬在外面）；
    ///   · 每个圆里是原版图标，圆下方一行小字标签；
    ///   · 选中：圆环变亮金、底变暖色；未选：暗金环 + 深底。
    /// 点一项打开对应纸本页，再点收起。
    /// </summary>
    public sealed class CabinetRailWindow : FloatingWindow
    {
        private const float StripW = 64f;
        private const float ItemGap = 72f;
        private const float Circle = 44f;
        private const float PadTop = 14f;
        private const float RailH = PadTop * 2f + ItemGap * 6f;

        private static CabinetRailWindow _instance;

        protected override string WindowName { get { return "CabinetRail"; } }
        protected override float SortingOrder { get { return 10005f; } }
        protected override string TitleKey { get { return "cabinet_title"; } }
        protected override Vector2 AnchorMin { get { return new Vector2(0f, 1f); } }
        protected override Vector2 AnchorMax { get { return new Vector2(0f, 1f); } }
        protected override Vector2 Pivot { get { return new Vector2(0f, 1f); } }
        /// <summary>侧栏实际宽度（竖带 + 右侧凸出的圆按钮）：纸本页排默认位置时要接在它右边。</summary>
        internal const float Width = StripW + 14f;

        /// <summary>
        /// 【2026-12-01】新默认位置：贴左边 x=13；顶部让过信息栏的**缩放后实际高度**再加 20 间距。
        /// 为什么按实际高度而不是写死 168/350：信息栏可等比缩放，写死必然要么压住信息栏、要么留一大段空洞。
        /// </summary>
        internal static Vector2 DefaultPos
        {
            get
            {
                try { return new Vector2(13f, -(16f + CabinetV6Window.ScaledHeight + 20f)); }
                catch (Exception) { return new Vector2(13f, -260f); }
            }
        }

        /// <summary>位置：优先用玩家上次拖到的点（RailX/RailY），没设过才用 DefaultPos。</summary>
        protected override Vector2 AnchoredPosition
        {
            get
            {
                try
                {
                    EconomyMod.Services.UiPrefs.Load();
                    if (EconomyMod.Services.UiPrefs.HasRailPos)
                        return new Vector2(EconomyMod.Services.UiPrefs.RailX, EconomyMod.Services.UiPrefs.RailY);
                }
                catch (Exception) { }
                return DefaultPos;
            }
        }
        protected override Vector2 Size { get { return new Vector2(Width, RailH); } }
        protected override Color BgColor { get { return new Color(0f, 0f, 0f, 0f); } }
        protected override bool UseVanillaSkin { get { return false; } }
        protected override RectTransform DragTarget { get { return _panelRect; } }
        protected override bool AllowResizeHandles { get { return false; } }

        private static readonly Color Gold = new Color32(226, 196, 130, 255);
        private static readonly Color GoldDim = new Color32(138, 108, 60, 255);
        private static readonly Color StripBg = new Color32(46, 58, 52, 255);
        private static readonly Color StripBg2 = new Color32(38, 48, 43, 255);
        private static readonly Color CircleOff = new Color32(30, 38, 34, 255);
        private static readonly Color CircleOn = new Color32(86, 68, 36, 255);

        internal static readonly string[] Pages = { "御前", "仓库", "经济", "法令", "军队", "外交" };
        private static readonly string[] NavIcons =
        {
            // 只用在本模组信息栏里已验证存在的图标（iconCoins 不存在，之前"经济"那格是空的）
            "ui/Icons/iconKings", "ui/Icons/iconCity", "ui/Icons/iconResPie",
            "ui/Icons/iconPlotList", "ui/Icons/iconArmy", "ui/Icons/iconKingdomList",
        };

        private readonly GameObject[] _items = new GameObject[6];
        private readonly Image[] _rings = new Image[6];
        private readonly Image[] _fills = new Image[6];
        private readonly Image[] _icons = new Image[6];
        private readonly Text[] _labels = new Text[6];

        internal static void Open()
        {
            try
            {
                if (_instance == null) _instance = CreateWindow<CabinetRailWindow>("CabinetRail");
                _instance.Show();
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏打开失败：" + e.Message); }
        }

        internal static void CloseIfOpen()
        {
            try { if (_instance != null) _instance.Hide(); } catch (Exception) { }
        }

        protected override void Awake() { base.Awake(); _instance = this; }

        public override void Show()
        {
            bool was = _visible;
            base.Show();
            if (!was && _panelRect != null) UIFx.SlideX(_panelRect, -StripW - 40f, _restingX);
            ApplyUiScale();
            RefreshNow();
        }

        public override void RefreshNow() { ApplyUiScale(); SyncSelection(); }

        // 【2026-12-01】位置记忆：拖动中不写盘，停手 0.5s 后一次性落盘
        private Vector2 _posKnown;
        private bool _posReady;
        private float _posSettleAt;

        private void TrackWindowPosition()
        {
            try
            {
                if (_panelRect == null) return;
                var now = _panelRect.anchoredPosition;
                if (!_posReady) { _posReady = true; _posKnown = now; return; }
                if (Vector2.Distance(now, _posKnown) < 0.5f)
                {
                    if (_posSettleAt > 0f && Time.realtimeSinceStartup >= _posSettleAt)
                    {
                        _posSettleAt = 0f;
                        CaptureRestingX();   // 滑入动画终点跟着更新，否则下次 Show 又滑回旧位置
                        // 只有真的变了才写盘：滑入动画每次结束也会走到这里，位置没变就不必动 ui_prefs
                        bool moved = !Mathf.Approximately(EconomyMod.Services.UiPrefs.RailX, now.x)
                            || !Mathf.Approximately(EconomyMod.Services.UiPrefs.RailY, now.y);
                        EconomyMod.Services.UiPrefs.RailX = now.x;
                        EconomyMod.Services.UiPrefs.RailY = now.y;
                        if (moved) EconomyMod.Services.UiPrefs.Save();
                    }
                    return;
                }
                _posKnown = now;
                _posSettleAt = Time.realtimeSinceStartup + 0.5f;
            }
            catch (Exception) { }
        }

        private void Update()
        {
            if (!_visible || _panelRect == null) return;
            TrackWindowPosition();
        }

        /// <summary>
        /// 侧栏实际缩放（唯一来源）。为什么单独暴露：纸本页算默认 x 要乘上它，
        /// 否则侧栏放大后纸本页会压在侧栏上（两边各写一套系数迟早分叉）。
        /// </summary>
        internal static float ScaleNow
        {
            get
            {
                try { float ui = WideKit.UiScale; return ui < 0.5f ? 1f : ui; }
                catch (Exception) { return 1f; }
            }
        }

        /// <summary>【2026-11-30】跟随模组设置里的界面缩放（用户反馈"功能栏没法放大"）。</summary>
        private void ApplyUiScale()
        {
            if (_panelRect == null) return;
            float ui = ScaleNow;
            _panelRect.localScale = new Vector3(ui, ui, 1f);
        }

        protected override void BuildPanel()
        {
            base.BuildPanel();
            try
            {
                var body = _panelRect.GetComponent<Image>();
                if (body != null) { body.sprite = null; body.type = Image.Type.Simple; body.color = new Color(0f, 0f, 0f, 0f); }

                // 【2026-11-30 用户要求】功能栏不提供关闭：隐藏基类标题与关闭按钮（原来和图标重叠还容易误触）
                try { if (_titleText != null) _titleText.gameObject.SetActive(false); } catch (Exception) { }
                try { if (_closeButton != null) _closeButton.gameObject.SetActive(false); } catch (Exception) { }

                // 实心竖带
                var strip = Img(0f, 0f, StripW, RailH, StripBg);
                Img(0f, 0f, StripW, RailH * 0.5f, new Color(1f, 1f, 1f, 0.03f));
                // 1px 金边（四条线拼，避开 Sliced）
                Img(0f, 0f, StripW, 1f, GoldDim);
                Img(0f, RailH - 1f, StripW, 1f, GoldDim);
                Img(0f, 0f, 1f, RailH, GoldDim);
                Img(StripW - 1f, 0f, 1f, RailH, GoldDim);

                for (int i = 0; i < Pages.Length; i++)
                {
                    int idx = i;
                    float cy = PadTop + i * ItemGap;
                    // 【2026-11-30 用户反馈"按钮脱节，往回来一点"】只让圆凸出竖带 8px
                    // （原来圆心在带内 6px 处，圆半径 22 ⇒ 凸出 16px，看着像飘在外面）
                    float cx = StripW + 8f - Circle;
                    var ring = Img(cx, cy, Circle, Circle, Gold, CircleSprite());
                    _rings[i] = ring.GetComponent<Image>();

                    var fill = Img(cx + 3f, cy + 3f, Circle - 6f, Circle - 6f, CircleOff, CircleSprite());
                    _fills[i] = fill.GetComponent<Image>();
                    // 【2026-11-30 修"点按钮没反应"】Img() 默认 raycastTarget=false，
                    // Button 收不到点击 ⇒ 纸本页永远打不开。这里必须打开射线。
                    _fills[i].raycastTarget = true;

                    var btn = fill.gameObject.AddComponent<Button>();
                    btn.targetGraphic = fill.GetComponent<Image>();
                    btn.onClick.AddListener(() => Toggle(idx));

                    var icoGo = new GameObject("ico", typeof(RectTransform), typeof(Image));
                    icoGo.transform.SetParent(_panelRect, false);
                    var irt = icoGo.GetComponent<RectTransform>();
                    irt.anchorMin = irt.anchorMax = new Vector2(0f, 1f);
                    irt.pivot = new Vector2(0f, 1f);
                    irt.anchoredPosition = new Vector2(cx + 11f, -(cy + 11f));
                    irt.sizeDelta = new Vector2(22f, 22f);
                    var ico = icoGo.GetComponent<Image>();
                    ico.raycastTarget = false;
                    try
                    {
                        var sp = SpriteTextureLoader.getSprite(NavIcons[i]);
                        if (sp != null) { ico.sprite = sp; ico.preserveAspect = true; }
                        else ico.enabled = false;
                    }
                    catch (Exception) { ico.enabled = false; }
                    _icons[i] = ico;

                    var label = UIHelpers.CreateText(Pages[i], _panelRect, 9f, Gold, _gameFont, 12f);
                    var lrt = label.GetComponent<RectTransform>();
                    lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
                    lrt.pivot = new Vector2(0f, 1f);
                    lrt.anchoredPosition = new Vector2(2f, -(cy + Circle - 4f));
                    lrt.sizeDelta = new Vector2(StripW - 4f, 12f);
                    var lt = label.GetComponent<Text>();
                    lt.alignment = TextAnchor.MiddleCenter;
                    _labels[i] = lt;

                    _items[i] = ring.gameObject;
                }
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏版式失败：" + e.Message); }
        }

        private void Toggle(int page)
        {
            try { Core.RuntimeLog.Log("[内阁] 点侧栏第 " + page + " 项：" + Pages[page]); } catch (Exception) { }
            if (CabinetPaperWindow.IsOpen && CabinetPaperWindow.CurrentPage == page) CabinetPaperWindow.CloseIfOpen();
            else CabinetPaperWindow.OpenPage(page);
            SyncSelection();
        }

        private void SyncSelection()
        {
            int cur = CabinetPaperWindow.IsOpen ? CabinetPaperWindow.CurrentPage : -1;
            for (int i = 0; i < Pages.Length; i++)
            {
                bool on = i == cur;
                if (_rings[i] != null) _rings[i].color = on ? new Color32(246, 214, 140, 255) : GoldDim;
                if (_fills[i] != null) _fills[i].color = on ? CircleOn : CircleOff;
                if (_labels[i] != null) _labels[i].color = on ? new Color32(246, 226, 176, 255) : Gold;
                if (_icons[i] != null) _icons[i].color = on ? Color.white : new Color(0.82f, 0.78f, 0.68f, 1f);
            }
        }

        private RectTransform Img(float x, float y, float w, float h, Color color, Sprite sprite = null)
        {
            var go = new GameObject("img", typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_panelRect, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            if (sprite != null) { img.sprite = sprite; img.type = Image.Type.Simple; }
            return rt;
        }

        private static Sprite _circle;
        private static Sprite CircleSprite()
        {
            if (_circle != null) return _circle;
            try { _circle = UIArt.Get("minimap_dot_8", 0); } catch (Exception) { }
            return _circle;
        }

        internal static Kingdom CurrentKingdom()
        {
            try
            {
                long id = NationEngine.NationKingdomId;
                if (id == 0L) return null;
                var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (list == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    var k = list[i];
                    if (k != null && k.id == id) return k;
                }
            }
            catch (Exception) { }
            return null;
        }
    }
}

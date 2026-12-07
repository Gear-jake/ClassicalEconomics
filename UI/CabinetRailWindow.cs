using System;
using System.Collections;
using System.Collections.Generic;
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
        /// <summary>侧栏实际宽度（竖带 + 右侧凸出的圆按钮）—— 已含界面缩放，调用方不要再乘一次。</summary>
        internal static float Width { get { return Fs(StripW + 14f); } }

        private readonly List<GameObject> _spawned = new List<GameObject>();
        private float _builtScale = -1f;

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
        protected override Vector2 Size { get { return new Vector2(Width, Fs(RailH)); } }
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
            // 先按当前比例建几何，再滑入（滑入终点按实际宽度算）
            EnsureScale();
            base.Show();     // 内部 RefreshNow()；滑入动画改由 PlayShowAnimation 接管（不再与基类各滑一次）
        }

        // ===== 【拟真化 · 2026-12-08】侧栏展开 / 收起 =====

        private Coroutine _slideCo;
        private bool _sliding;

        /// <summary>
        /// 展开：0.15s ease-out 滑入。为什么自己写而不用 UIFx.SlideX：
        /// UIFx 用的 SmoothStep（两头慢中间快），侧栏要的是"一冲到位"的 ease-out（1-(1-t)^3）；
        /// 而且必须**在到位那一刻**才恢复射线（要求：滑入过程中不响应点击）。
        /// </summary>
        protected override void PlayShowAnimation()
        {
            try { SlideTo(-StripW - 40f, _restingX, true, null); }
            catch (Exception) { SetInteractive(true); }
        }

        /// <summary>收起：同样的 0.15s ease-out 反向；到位才把面板 SetActive(false)。</summary>
        protected override void PlayHideAnimation(Action onHidden)
        {
            try { SlideTo(_restingX, -StripW - 40f, false, onHidden); }
            catch (Exception) { if (onHidden != null) onHidden(); }
        }

        private void SlideTo(float from, float to, bool show, Action onDone)
        {
            if (_panelRect == null)
            {
                SetInteractive(true);
                if (onDone != null) onDone();
                return;
            }
            StopSlide();
            float y = _panelRect.anchoredPosition.y;
            if (!UIFx.AnimationsEnabled)
            {
                // 关动画：直接落位，但**收起后**要把位置复位到停靠点，下次展开才从正确位置出发
                _panelRect.anchoredPosition = new Vector2(show ? to : _restingX, y);
                SetInteractive(true);
                if (onDone != null) onDone();
                return;
            }
            SetInteractive(false);        // 滑入/滑出期间不吃点击
            _sliding = true;
            _slideCo = StartCoroutine(SlideCo(from, to, y, show, onDone));
        }

        private IEnumerator SlideCo(float from, float to, float y, bool show, Action onDone)
        {
            const float dur = 0.15f;
            float t = 0f;
            if (_panelRect != null) _panelRect.anchoredPosition = new Vector2(from, y);
            while (t < dur)
            {
                if (_panelRect == null) { _sliding = false; SetInteractive(true); yield break; }
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / dur);
                k = 1f - Mathf.Pow(1f - k, 3f);                     // ease-out：起手快、收尾稳
                _panelRect.anchoredPosition = new Vector2(Mathf.Lerp(from, to, k), y);
                yield return null;
            }
            _slideCo = null;
            _sliding = false;
            if (_panelRect != null) _panelRect.anchoredPosition = new Vector2(show ? to : _restingX, y);
            _posReady = false;                                      // 位置记忆从终点重新采样，别把中间点写盘
            SetInteractive(true);                                   // 到位才恢复点击
            if (onDone != null) { try { onDone(); } catch (Exception) { } }
        }

        private void StopSlide()
        {
            try { if (_slideCo != null) { StopCoroutine(_slideCo); _slideCo = null; } }
            catch (Exception) { }
            _sliding = false;
        }

        /// <summary>滑入滑出期间关掉整窗射线：CanvasGroup 一关，子按钮全部收不到点击。</summary>
        private void SetInteractive(bool on)
        {
            try
            {
                if (_canvasGroup != null)
                {
                    _canvasGroup.interactable = on;
                    _canvasGroup.blocksRaycasts = on;
                }
            }
            catch (Exception) { }
        }

        public override void RefreshNow() { EnsureScale(); SyncSelection(); }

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
            if (_sliding) return;     // 【拟真化】滑入/滑出途中不采样位置，否则中间点会被当成"停手"写进 ui_prefs
            TrackWindowPosition();
        }

        /// <summary>
        /// 【缩放统一 · 2026-12-08】侧栏缩放口径 = <see cref="UIStyles.Scale"/>（= WideKit.Fs(1f)，已钳过）。
        /// 保留这个名字只为兼容旧调用点。
        /// </summary>
        internal static float ScaleNow { get { return UIStyles.Scale; } }

        /// <summary>
        /// 比例变了就重建侧栏几何（侧栏只有 6 个按钮，重建代价可忽略）。
        /// **不再用 localScale 承担缩放**：localScale 恒为 1 且只服务于动画，
        /// 否则 1.0 缩放下会被再乘一次，出现"一边大一边小"。
        /// </summary>
        private void EnsureScale()
        {
            try
            {
                if (_panelRect == null) return;
                _panelRect.localScale = Vector3.one;
                if (!Mathf.Approximately(_builtScale, UIStyles.Scale)) BuildRail();
            }
            catch (Exception) { }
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

                BuildRail();
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 侧栏版式失败：" + e.Message); }
        }

        /// <summary>
        /// 建（或按新比例重建）侧栏几何。所有尺寸走 Img() 的设计单位口径（内部乘 Fs），
        /// 图标/文字这类不走 Img() 的显式尺寸也逐个乘 Fs —— 缩放口径只有一处。
        /// </summary>
        private void BuildRail()
        {
            ClearRail();
            if (_panelRect == null) return;
            _builtScale = UIStyles.Scale;
            _panelRect.sizeDelta = new Vector2(Width, Fs(RailH));

            // 【拟真化】竖带改成原版圆角九宫格两层叠边（外描边金 + 内纸面墨绿），四角是圆的。
            var strip = Img(0f, 0f, StripW, RailH, new Color(0f, 0f, 0f, 0f));
            _spawned.Add(strip.gameObject);
            UIStyles.AddRoundedFrame(strip, GoldDim, StripBg, Mathf.Max(1f, Fs(1.5f)), Fs(8f));

            for (int i = 0; i < Pages.Length; i++)
            {
                int idx = i;
                float cy = PadTop + i * ItemGap;
                // 只让圆凸出竖带 8px（原来圆心在带内 6px 处，圆半径 22 ⇒ 凸出 16px，看着像飘在外面）
                float cx = StripW + 8f - Circle;
                var ring = Img(cx, cy, Circle, Circle, Gold, CircleSprite());
                _rings[i] = ring.GetComponent<Image>();
                _spawned.Add(ring.gameObject);

                var fill = Img(cx + 3f, cy + 3f, Circle - 6f, Circle - 6f, CircleOff, CircleSprite());
                _fills[i] = fill.GetComponent<Image>();
                _spawned.Add(fill.gameObject);
                // Img() 默认 raycastTarget=false，Button 收不到点击 ⇒ 纸本页永远打不开。这里必须打开射线。
                _fills[i].raycastTarget = true;

                var btn = fill.gameObject.AddComponent<Button>();
                btn.targetGraphic = fill.GetComponent<Image>();
                // 【拟真化】悬停亮 8% / 按下暗 12% + 按下回弹 0.96→1.0（与纸本页按钮同一套）
                AttachButtonFeedback(btn);
                btn.onClick.AddListener(() => Toggle(idx));

                var icoGo = new GameObject("ico", typeof(RectTransform), typeof(Image));
                icoGo.transform.SetParent(_panelRect, false);
                var irt = icoGo.GetComponent<RectTransform>();
                irt.anchorMin = irt.anchorMax = new Vector2(0f, 1f);
                irt.pivot = new Vector2(0f, 1f);
                irt.anchoredPosition = new Vector2(Fs(cx + 11f), -Fs(cy + 11f));
                irt.sizeDelta = new Vector2(Fs(22f), Fs(22f));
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
                _spawned.Add(icoGo);

                var label = UIHelpers.CreateText(Pages[i], _panelRect, Fs(9f), Gold, _gameFont, Fs(12f));
                var lrt = label.GetComponent<RectTransform>();
                lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
                lrt.pivot = new Vector2(0f, 1f);
                lrt.anchoredPosition = new Vector2(Fs(2f), -Fs(cy + Circle - 4f));
                lrt.sizeDelta = new Vector2(Fs(StripW - 4f), Fs(12f));
                var lt = label.GetComponent<Text>();
                lt.alignment = TextAnchor.MiddleCenter;
                _labels[i] = lt;
                _spawned.Add(label);

                _items[i] = ring.gameObject;
            }
        }

        /// <summary>销毁上一次建的几何（重建时用；销毁后引用置空，避免回调打到旧对象）。</summary>
        private void ClearRail()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                var go = _spawned[i];
                if (go == null) continue;
                go.SetActive(false);
                Destroy(go);
            }
            _spawned.Clear();
            for (int i = 0; i < _items.Length; i++) { _items[i] = null; _rings[i] = null; _fills[i] = null; _icons[i] = null; _labels[i] = null; }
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
            // 【缩放统一】设计单位 → 实际像素（与纸本页同一口径）
            rt.anchoredPosition = new Vector2(Fs(x), -Fs(y));
            rt.sizeDelta = new Vector2(Fs(w), Mathf.Max(1f, Fs(h)));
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

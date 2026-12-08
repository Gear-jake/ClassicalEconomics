using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 悬浮窗公共基类：非模态窗口骨架（Canvas + 可拖拽标题栏 + 四边缩放 + 关闭按钮 + 滚动内容区）。
    /// EconomyHUD / EventWindow / RichListWindow 共用，消除三份重复实现。
    /// </summary>
    public abstract class FloatingWindow : MonoBehaviour
    {
        // ===== 子类配置（必须提供）=====
        protected abstract string WindowName { get; }        // GameObject 名（如 "EconomyHUD"）
        protected abstract float SortingOrder { get; }
        protected abstract string TitleKey { get; }          // UIHelpers.L 的键
        protected abstract Vector2 AnchorMin { get; }
        protected abstract Vector2 AnchorMax { get; }
        protected abstract Vector2 Pivot { get; }
        protected abstract Vector2 AnchoredPosition { get; }
        protected abstract Vector2 Size { get; }
        protected abstract Color BgColor { get; }
        protected virtual float Padding => 14f;
        protected virtual float TitleFontSize => 15f;
        protected virtual float TitleLineHeight => 26f;

        /// <summary>本体皮肤下「标题栏带」的高度 = 窗口顶部边框厚度；自绘皮肤为 0。
        ///   · 标题应**居中在这条带子里**（而不是被推到带子下方）；
        ///   · 带子之后才是页签/正文内容区。
        /// 实机两次反馈"标题位置不对"，根因都是把"内容避让量"错加到了标题上。</summary>
        protected float TitleBand => UseVanillaSkin ? VanillaSkin.TopInset : 0f;

        /// <summary>标题垂直位置（CreateWindowTitle 的 padding 参数，向下为正）。
        /// 本体皮肤：在标题栏带内垂直居中；自绘皮肤：沿用 Padding。</summary>
        protected virtual float TitleTopOffset
        {
            get
            {
                float band = TitleBand;
                if (band <= 1f) return Padding;
                return Mathf.Max(2f, (band - Fs(TitleLineHeight)) * 0.5f);
            }
        }

        /// <summary>标题栏带之后的第一个内容 y 偏移（页签/正文的起点）。
        /// 本体皮肤取「带高 + 6」，自绘皮肤沿用原来的 Padding + 32。</summary>
        protected float BelowTitleOffset => Mathf.Max(Padding + 32f, TitleBand + 6f);

        /// <summary>【W2 PoC】是否套用本体窗口皮肤（底板/关闭按钮取自游戏自带窗口预制体）。
        /// 与本体窗口的区别：我们仍是自建 Canvas 悬浮窗，**不注册为 ScrollWindow，因此不会暂停游戏**。</summary>
        protected virtual bool UseVanillaSkin => false;

        /// <summary>子类可返回自带底图（9-slice）。非 null 时**优先于**本体皮肤与自绘圆角。
        /// 用途：报纸风等非本体风格的窗口（素材见 GameResources/ui/panels/）。</summary>
        protected virtual Sprite CustomPanelSprite => null;

        /// <summary>标题文字颜色（子类可覆盖，如报纸风用墨色/暗红）。</summary>
        protected virtual Color TitleColor => UIStyles.Gold;

        /// <summary>标题下划线颜色（自绘皮肤下才绘制；子类可覆盖）。</summary>
        protected virtual Color TitleRuleColor => UIStyles.AccentGold;
        protected virtual RectTransform DragTarget => _panelRect;
        protected virtual bool AllowResizeHandles => true;

        /// <summary>本体皮肤下内容的顶部避让量（0 = 自绘皮肤不避让）。</summary>
        protected float SkinTopInset  => UseVanillaSkin ? VanillaSkin.TopInset  : 0f;
        /// <summary>本体皮肤下内容的左右避让量。</summary>
        protected float SkinSideInset => UseVanillaSkin ? VanillaSkin.SideInset : 0f;
        /// <summary>本体皮肤下内容的底部避让量。</summary>
        protected float SkinBottomInset => UseVanillaSkin ? VanillaSkin.BottomInset : 0f;

        // ===== 共享状态（子类可直接访问）=====
        protected GameObject _panelRoot;
        protected RectTransform _panelRect;
        protected GameObject _content;
        protected CanvasGroup _canvasGroup;   // 【W6.2】动画用
        protected float _restingX;             // 【2026-10-18】面板停靠位置（滑入滑出的终点/起点，与动画状态无关）
        protected readonly List<GameObject> _lines = new List<GameObject>();
        /// <summary>【W4-UI 池化 / P5 分桶】回收行对象，避免每次刷新销毁重建（原实现每年销毁重建约 250 个 GO）。
        /// 【P5】池改为按行键分桶（键 = GameObject.name，即 "Line"/"Divider"/滑条行名这类现有行标识）：
        ///   旧实现取行是「池内线性扫描 + List.RemoveAt」，重建 N 行就是 O(N^2)；
        ///   现在归还/取用/摘除都是 O(1)，所有窗口共用的这条路径降为 O(N)。
        ///   匹配语义与旧的 `go.name == name` 逐字一致，不引入第二套键。</summary>
        protected readonly LinePool _linePool = new LinePool();
        private const int LinePoolCap = 512;
        protected Font _gameFont;
        protected bool _visible;
        protected Text _titleText;
        protected Button _closeButton;
        private float _contentTopInset;
        private float _skinInset;
        private float _skinInsetSide;
        protected static T CreateWindow<T>(string goName) where T : FloatingWindow
        {
            var go = new GameObject(goName, typeof(RectTransform), typeof(Canvas),
                                      typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(go);
            return go.AddComponent<T>();
        }

        /// <summary>Creates a Canvas child of an existing native window; it is not registered as another ScrollWindow.</summary>
        protected static T CreateHostedWindow<T>(string goName, Transform host, System.Action<T> configure) where T : FloatingWindow
        {
            if (host == null) return null;
            var go = new GameObject(goName, typeof(RectTransform));
            go.SetActive(false);
            go.transform.SetParent(host, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            go.AddComponent<CanvasScaler>();
            go.AddComponent<GraphicRaycaster>();
            var view = go.AddComponent<T>();
            if (configure != null) configure(view);
            go.SetActive(true);
            return view;
        }

        public virtual void Toggle()
        {
            bool was = _visible;
            _visible = !_visible;
            if (_visible) RefreshNow();
            if (_panelRoot != null) _panelRoot.SetActive(_visible);
            if (_visible) UIFx.SlideInFromRight(_panelRect, _restingX); else SlideOutThenHide();
            OnVisibilityChanged(_visible);
            try { StateButton.Refresh(); } catch (System.Exception) { }
            NotifyPauseCoordinator(was, _visible);
        }

        public virtual void Show()
        {
            bool was = _visible;
            _visible = true;
            if (_panelRoot != null) { _panelRoot.SetActive(true); if (UseVanillaSkin) ApplyVanillaSkin(); RefreshNow(); }
            PlayShowAnimation();   // 【拟真化】滑入抽成钩子：子类可换起止点 / 时长 / 缓动，基类不再写死
            OnVisibilityChanged(true);
            try { StateButton.Refresh(); } catch (System.Exception) { }   // 状态按钮：显隐变了就刷新绿/原色
            NotifyPauseCoordinator(was, true);
        }

        public virtual void Hide()
        {
            bool was = _visible;
            _visible = false;
            // 【W6】面板自己关了（X / Esc / 世界卸载）⇒ 通知侧栏清高亮。
            // 侧栏切换期间（_switching）本调用不响应，避免"切换 → Hide 回流 → 状态抖动"。
            UI.SideBar.NotifyClosed(this);
            SlideOutThenHide();                         // 【2026-10-18】向右滑出后隐藏（回调复查 _visible，避免快速开关打架）
            OnVisibilityChanged(false);
            try { StateButton.Refresh(); } catch (System.Exception) { }   // 状态按钮：显隐变了就刷新绿/原色
            NotifyPauseCoordinator(was, false);
            // 【W3-B②】关窗时给一行命中率自证（自上次报告后无动静 ⇒ 一行都不打；深度诊断开关打开才输出）
            VanillaSkin.ReportSkinStats();
        }

        /// <summary>【W2.8】仅在**可见性真正发生变化**时通知暂停协调器：
        /// 重复 Show()/Hide() 不得把计数打歪（否则会出现"窗口关了游戏还停着"）。</summary>
        private static void NotifyPauseCoordinator(bool wasVisible, bool nowVisible)
        {
            if (wasVisible == nowVisible) return;
            UIPauseCoordinator.SetVisible(nowVisible);
        }

        /// <summary>
        /// 【2026-10-18】向右滑出后隐藏：回调里复查 _visible —— 若期间又被 Show()，就不要再关掉
        /// （快速连点同一个按钮时，滑出动画还在跑就又滑入，不能让它把刚打开的面板关掉）。
        /// </summary>
        private void SlideOutThenHide()
        {
            var root = _panelRoot;
            PlayHideAnimation(() =>
            {
                try { if (!_visible && root != null) root.SetActive(false); } catch (System.Exception) { }
            });
        }

        // ===== 【拟真化 · 2026-12-08】动画钩子 + 数值滚动 =====

        /// <summary>面板打开的滑入动画。子类可重写（侧栏 / 纸本页各有各的起止点与时长）。</summary>
        protected virtual void PlayShowAnimation()
        {
            try { UIFx.SlideInFromRight(_panelRect, _restingX); } catch (System.Exception) { }
        }

        /// <summary>面板关闭的滑出动画；跑完**必须**调用 pOnHidden（否则窗口永远不会 SetActive(false)）。</summary>
        protected virtual void PlayHideAnimation(System.Action pOnHidden)
        {
            try { UIFx.SlideOutToRight(_panelRect, _restingX, pOnHidden); }
            catch (System.Exception) { if (pOnHidden != null) pOnHidden(); }
        }

        // 数值滚动：key → 上次显示的值（跨 Rebuild 存活，换页重建后仍能与旧值接上）
        private readonly Dictionary<string, long> _numCache = new Dictionary<string, long>(System.StringComparer.Ordinal);
        private readonly List<Coroutine> _numCos = new List<Coroutine>();

        /// <summary>
        /// 数值滚动（默认 0.3s）：把 pText 从 pFrom 滚到 pTo。
        /// 只在数值真的变化时由调用方触发；文本只在**整数值变了**才重写，不做每帧无意义的赋值。
        /// </summary>
        protected void AnimateNumber(Text pText, long pFrom, long pTo, float pDuration = 0.3f)
        {
            try
            {
                if (pText == null) return;
                if (!UIFx.AnimationsEnabled || pFrom == pTo || pDuration <= 0.001f)
                {
                    pText.text = pTo.ToString("0");
                    return;
                }
                var co = StartCoroutine(AnimateNumberCo(pText, pFrom, pTo, pDuration));
                if (co != null)
                {
                    _numCos.Add(co);
                    if (_numCos.Count > 64) PruneNumCos();
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>按 key 记旧值：同一 key 第二次出现且数值变了才滚；首次出现直接写终值（不闪）。</summary>
        protected void AnimateNumber(Text pText, string pKey, long pTo, float pDuration = 0.3f)
        {
            try
            {
                if (pText == null) return;
                long prev = 0L;   // 短路求值时 out 不会赋值，必须先给初值（CS0165）
                bool has = pKey != null && _numCache.TryGetValue(pKey, out prev);
                if (pKey != null) _numCache[pKey] = pTo;
                if (!has || prev == pTo) { pText.text = pTo.ToString("0"); return; }
                AnimateNumber(pText, prev, pTo, pDuration);
            }
            catch (System.Exception) { }
        }

        private System.Collections.IEnumerator AnimateNumberCo(Text pText, long pFrom, long pTo, float pDuration)
        {
            float t = 0f;
            long shown = pFrom;
            while (t < pDuration)
            {
                if (pText == null) yield break;                       // 行被重建销毁 ⇒ 立刻收手
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / pDuration));
                long v = pFrom + (long)System.Math.Round((pTo - pFrom) * (double)k);
                if (v != shown) { shown = v; pText.text = v.ToString("0"); }
                yield return null;
            }
            try { if (pText != null) pText.text = pTo.ToString("0"); } catch (System.Exception) { }
        }

        private void PruneNumCos()
        {
            for (int i = _numCos.Count - 1; i >= 0; i--)
                if (_numCos[i] == null) _numCos.RemoveAt(i);
            if (_numCos.Count > 32) _numCos.RemoveRange(0, _numCos.Count - 32);
        }

        /// <summary>停掉所有数值滚动（窗口关闭 / 整页重建前调用，避免回调打到已销毁的 Text）。</summary>
        protected void StopNumberAnimations(bool pClearCache = false)
        {
            for (int i = 0; i < _numCos.Count; i++)
            {
                var co = _numCos[i];
                if (co == null) continue;
                try { StopCoroutine(co); } catch (System.Exception) { }
            }
            _numCos.Clear();
            if (pClearCache) _numCache.Clear();
        }

        /// <summary>
        /// 按钮的"悬停亮 8% / 按下暗 12% / 禁用降饱和 + 40% 透明"配色，外加按下回弹缩放。
        /// 用 uGUI 自带的 ColorTint（Button.colors）而不是每帧自写插值：零额外开销、零对象分配。
        /// </summary>
        protected static void AttachButtonFeedback(Button pButton)
        {
            try
            {
                if (pButton == null) return;
                pButton.transition = Selectable.Transition.ColorTint;
                var colors = pButton.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
                colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
                colors.selectedColor = Color.white;
                colors.disabledColor = new Color(0.78f, 0.78f, 0.78f, 0.6f);
                colors.fadeDuration = 0.08f;
                colors.colorMultiplier = 1f;
                pButton.colors = colors;
                if (pButton.GetComponent<ButtonPressFx>() == null)
                    pButton.gameObject.AddComponent<ButtonPressFx>();
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 【2026-10-18】记住面板的**停靠位置**（设计位置）。
        /// 滑入/滑出都以它为准 —— 不能读"当前位置"：收回动画没跑完时用户又点开，
        /// 当前位置在半途/屏幕外，拿它当终点会把面板滑到错地方。
        /// 窗口自己改过位置（如 HUD 复位）后必须重新调用本方法。
        /// </summary>
        protected void CaptureRestingX()
        {
            try { if (_panelRect != null) _restingX = _panelRect.anchoredPosition.x; }
            catch (System.Exception) { }
        }

        /// <summary>可见性变化钩子：子类在此挂遮罩/随窗资源（关闭按钮走基类 Hide，必须经此钩子）。</summary>
        protected virtual void OnVisibilityChanged(bool visible) { }

        public bool IsVisible => _visible;

        /// <summary>世界退出时隐藏窗口并销毁动态内容，释放按钮委托及其捕获对象。</summary>
        public virtual void OnWorldUnavailable()
        {
            Hide();
            ClearContent();
            // 【W2.8】世界退出是"最后一道保险"：无条件归还由本模组造成的暂停，
            // 不依赖计数是否归零（Hide 已减过计数，此处幂等）。
            UIPauseCoordinator.ResetAll();
        }

        protected virtual void Awake()
        {
            _gameFont = LocalizedTextManager.current_font;
            if (_gameFont == null) _gameFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            BuildPanel();
            _panelRoot.SetActive(false);
        }

        /// <summary>UI 整体缩放（设置页 ui_scale，0.8~3.0，默认 1.2；上限 2026-10-19 由 1.6 提到 3.0）：
        /// 全部悬浮窗字体/行高统一乘此系数。</summary>
        /// <remarks>
        /// 【2-A 收编】钳制范围与默认值的唯一出处已改到 <see cref="WideKit.Fs"/> /
        /// <see cref="WideKit.UiScale"/> / <see cref="WideKit.ClampUiScale"/>。
        /// 此前这四个字面量（1.2 / 0.8 / 3.0）在本文件、SideBar、EconomyHUD、SettingsWindow、
        /// EventChoiceWindow 各写一遍，且 `KingdomWindowIntegration.cs:319` 还漏成了 1.6。
        /// 保留本方法只是为了让 149 处子类调用点 `Fs(...)` 不动。
        /// </remarks>
        protected static float Fs(float size) => WideKit.Fs(size);

        /// <summary>
        /// 【表格/图表用】内容区可用宽度（面板宽 − 两侧 padding − 内缩）。
        /// 表格的列宽按它分配，这样窗口尺寸或 ui_scale 变化时表格依旧铺满且不会溢出。
        /// </summary>
        protected float ContentWidth
        {
            get
            {
                try { return Mathf.Max(200f, _panelRect.rect.width - Padding * 2f - 16f); }
                catch (System.Exception) { return 240f; }
            }
        }

        protected virtual void BuildPanel()
        {
            var canvas = GetComponent<Canvas>();
            UIHelpers.SetupCanvas(canvas, SortingOrder);
            _panelRect = UIHelpers.CreatePanelRoot(transform, WindowName + "Panel",
                AnchorMin, AnchorMax, Pivot, AnchoredPosition, Size, BgColor);
            _panelRoot = _panelRect.gameObject;
            _canvasGroup = _panelRoot.GetComponent<CanvasGroup>();
            if (_canvasGroup == null) _canvasGroup = _panelRoot.AddComponent<CanvasGroup>();
            CaptureRestingX();
            // 优先级：自定义底图（报纸风等） > 本体皮肤 > 自绘圆角
            var customPanel = CustomPanelSprite;
            if (customPanel != null)
            {
                var cimg = _panelRoot.GetComponent<Image>();
                if (cimg != null)
                {
                    cimg.sprite = customPanel;
                    cimg.type = Image.Type.Sliced;
                    cimg.color = Color.white;
                    cimg.pixelsPerUnitMultiplier = 1f;   // 自带素材按原生像素渲染（ppu=100 与本画布一致）
                }
            }
            else if (UseVanillaSkin) ApplyVanillaSkin();
            UIHelpers.CreateDragArea(_panelRect, DragTarget ?? _panelRect, Padding + 36);
            _titleText = UIHelpers.CreateWindowTitle(_panelRect, UIHelpers.L(TitleKey), _gameFont,
                // 标题位置**只用 TitleTopOffset**（它已包含标题栏带的对齐）；
                // 绝不能再加 SkinTopInset —— 那是给内容避让用的，加到标题上会把标题推到带子下面。
                TitleColor, Fs(TitleFontSize), TitleTopOffset, Fs(TitleLineHeight));
            // 标题栏金色下划线（装饰）—— 本体皮肤下本体已有标题栏，不再自绘（否则线会跑出框外）
            // 【2026-10-19 架构改造·**已回退**】曾把标题交给原版 `LocalizedText` 组件
            // （`AttachLocalized(_titleText, TitleKey)`）。**实机回归**：切到德语后 HUD 正文全德文
            // （`Übersicht / Zyklus #1 / Boom / Blase 0`）、侧栏也全德文，**但窗口标题停在中文
            // `古典经济学`**；而改造前同一操作标题是正确的（对照 `C1-half.png` 的 `Klassische Ökonomie`）。
            // ⇒ 该站点的组件路径**不跟随**（原因待查：疑似注入时机与 `getText` 缺键回退叠加）。
            // 按 Lead 的"不要为了架构收敛冒险"原则，**回退到已验证的手工路径** ——
            // 标题仍由 `RefreshAllTexts()` 里那句 `UIHelpers.L(TitleKey)` 重写（见本文件下方），
            // 与 9 个窗口标题的既有行为一致。详见 docs/patches.md §13 的"回退"行。
            if (_titleText != null) _titleText.text = UIHelpers.L(TitleKey);
            if (!UseVanillaSkin && customPanel == null)
            {
            var titleLine = new GameObject("TitleUnderline", typeof(RectTransform), typeof(Image));
            titleLine.transform.SetParent(_panelRect, false);
            var tlRt = titleLine.GetComponent<RectTransform>();
            tlRt.anchorMin = new Vector2(0, 1); tlRt.anchorMax = new Vector2(1, 1);
            tlRt.pivot = new Vector2(0.5f, 1);
            tlRt.anchoredPosition = new Vector2(0, -(Padding + Fs(TitleLineHeight)));
            tlRt.sizeDelta = new Vector2(-Padding * 2, 1.5f);
            titleLine.GetComponent<Image>().color = TitleRuleColor;
            titleLine.GetComponent<Image>().raycastTarget = false;
            }
            // 面板内边框（细金描边）—— 本体皮肤下由本体边框自带，不再叠加
            if (!UseVanillaSkin && customPanel == null) UIHelpers.CreateInnerBorder(_panelRect, UIStyles.InnerBorder, 1.5f);
            if (AllowResizeHandles) UIHelpers.CreateResizeHandles(_panelRect, OnPanelResized);
            _closeButton = UIHelpers.CreateCloseButton(_panelRect, _gameFont, Hide);
            // 本体皮肤：关闭按钮需避让厚边框（实测原位置会落在边框之外）
            if (UseVanillaSkin && _closeButton != null)
            {
                var crt = _closeButton.GetComponent<RectTransform>();
                // 关闭按钮落在标题栏带内：横向避让边框，纵向与标题居中对齐
                if (crt != null) crt.anchoredPosition -= new Vector2(SkinSideInset, Mathf.Max(0f, (TitleBand - 26f) * 0.5f));
            }
            // 【实机反馈修正】左右不再额外避让：原先每边多占 ~43，内容只剩窗口宽度的一半（用户反馈"太小"）。
            // 本体边框的左右已由 Padding 覆盖，只有顶部标题栏必须避让。
            _contentTopInset = BelowTitleOffset;
            _content = UIHelpers.CreateScrollContent(_panelRect, Padding, _contentTopInset, UseVanillaSkin || customPanel != null, SkinBottomInset).gameObject;
        }

        /// <summary>
        /// 语言切换后刷新窗口文本。基类重写标题（BuildPanel 仅在启动时执行一次，
        /// 标题不会随 RefreshNow 重建）；子类重写时先调 base 再刷各自的按钮/内容。
        /// </summary>
        public virtual void RefreshAllTexts()
        {
            // 【2026-10-19 架构改造·已回退】标题一度改由 `LocalizedText` 组件拥有，
            // 但实机切语言后标题不跟随（详见 BuildPanel 处的注释与 docs/patches.md §13）
            // ⇒ 恢复为"手工重写标题"这条**已验证**路径。
            if (_titleText != null) _titleText.text = UIHelpers.L(TitleKey);
        }

        // ===== 【W3-B②】9-slice 应用缓存（**static**：跨面板实例、跨关闭重开、跨语言重建存活）=====
        // 用户实测的抱怨是"每次**开合**都在重绘 9-slice 边框"：Show() 每次都无条件调 ApplyVanillaSkin，
        // 而边框换算（border × refPPU ÷ (spritePPU × multiplier)）与 Image 赋值对同一套
        // (面板宽, 面板高, uiScale, 画布 referencePPU) 是完全确定的 ⇒ 同键第二次必须**零重算、零赋值**。
        private struct SkinCache
        {
            internal bool Valid;
            internal float W, H, Scale, RefPpu;
            internal Sprite Sprite;
            internal Image.Type Type;
            internal float Multiplier;
            internal float InsetTop, InsetSide;
        }
        private static SkinCache _skinCache;

        // 每个面板实例记住"上次应用时的签名"（实例重建后从 NaN 重新走一次 miss，之后全程命中）
        private float _skinSigW = float.NaN;
        private float _skinSigH = float.NaN;
        private float _skinSigScale = float.NaN;
        /// <summary>关闭按钮图标是否也套过了。BuildPanel 里 ApplyVanillaSkin 早于 `_closeButton` 创建，
        /// 所以"底板已对"不等于"整窗已完成"—— 短路必须等它也为真，否则关闭按钮会永远停在默认图标。</summary>
        private bool _skinCloseApplied;

        /// <summary>套用本体窗口皮肤：底板 9-slice + 关闭按钮图标。
        /// 任一元素取不到就沿用原外观 —— 皮肤是纯装饰，不得影响可用性。
        /// 【W3-B②】带签名短路：同 (宽,高,uiScale,refPPU) 且 Image 已是目标状态 ⇒ 立即 return，
        /// 连 <c>Image.type/sprite/pixelsPerUnitMultiplier</c> 的赋值都不做。</summary>
        protected void ApplyVanillaSkin()
        {
            try
            {
                if (_panelRoot == null) return;

                var scaler = GetComponent<CanvasScaler>();
                float refPpu = (scaler != null && scaler.referencePixelsPerUnit > 0f)
                    ? scaler.referencePixelsPerUnit : 100f;
                float w = Size.x;
                float h = Size.y;
                float scale = Fs(1f);          // = WideKit.UiScale（钳过）

                var img = _panelRoot.GetComponent<Image>();

                // ── ① 实例级短路：上次就是这套签名，且 Image 与关闭按钮都已是目标状态 ⇒ 直接命中 ──
                if (img != null
                    && w == _skinSigW && h == _skinSigH && scale == _skinSigScale
                    && _skinCloseApplied
                    && _skinCache.Valid
                    && img.sprite == _skinCache.Sprite
                    && img.type == _skinCache.Type
                    && Mathf.Approximately(img.pixelsPerUnitMultiplier, _skinCache.Multiplier))
                {
                    VanillaSkin.NoteSkinHit();
                    return;
                }

                // ── ② 换算缓存：同键直接复用，不做任何除法/乘法 ──
                bool cacheHit = _skinCache.Valid
                    && w == _skinCache.W && h == _skinCache.H
                    && scale == _skinCache.Scale && refPpu == _skinCache.RefPpu;
                if (!cacheHit)
                {
                    var bg = VanillaSkin.PanelSprite;
                    if (bg == null) return;                 // 素材缺失 ⇒ 保持原外观（与旧行为一致）
                    // 【关键修正】本体 UI 精灵的 pixelsPerUnit = 1（我们自绘的是 100），
                    // 而本 Canvas 用默认 referencePixelsPerUnit = 100 —— 不补偿的话
                    // 9-slice 边框会被放大 100 倍（6px 边框 → 600px）。
                    // 补偿公式：pixelsPerUnitMultiplier = referencePPU / spritePPU；
                    // 边框厚度按实机视觉对比定在 WideKit.VanillaBorderMultiplier（const 20f，非每次现算）。
                    float spritePpu = Mathf.Max(1f, bg.pixelsPerUnit);
                    float multiplier = VanillaSkin.PanelBorderMultiplier;
                    // 有效边框厚度（UI 单位）= 精灵边框 × refPPU ÷ (精灵PPU × multiplier)
                    float insetTop = 0f, insetSide = 0f;
                    if (multiplier > 0f)
                    {
                        insetTop = VanillaSkin.PanelBorder.w * refPpu / (spritePpu * multiplier);
                        insetSide = VanillaSkin.PanelBorder.x * refPpu / (spritePpu * multiplier);
                    }
                    _skinCache.Valid = true;
                    _skinCache.W = w; _skinCache.H = h; _skinCache.Scale = scale; _skinCache.RefPpu = refPpu;
                    _skinCache.Sprite = bg;
                    _skinCache.Type = VanillaSkin.PanelType;
                    _skinCache.Multiplier = multiplier;
                    _skinCache.InsetTop = insetTop;
                    _skinCache.InsetSide = insetSide;
                }

                // ── ③ 应用（只有签名变化时才走到这里）──
                if (img != null && _skinCache.Sprite != null)
                {
                    if (img.sprite != _skinCache.Sprite) img.sprite = _skinCache.Sprite;
                    if (img.type != _skinCache.Type) img.type = _skinCache.Type;
                    img.color = Color.white;
                    img.pixelsPerUnitMultiplier = _skinCache.Multiplier;
                }
                _skinInset = _skinCache.InsetTop;
                _skinInsetSide = _skinCache.InsetSide;

                var close = VanillaSkin.CloseSprite;
                bool closeOk = false;
                if (close == null) closeOk = true;              // 无素材 ⇒ 无事可做，视为已完成
                else if (_closeButton == null) closeOk = false; // BuildPanel 期间按钮还没建出来
                else
                {
                    var ci = _closeButton.GetComponentInChildren<Image>();
                    if (ci != null)
                    {
                        if (ci.sprite != close) { ci.sprite = close; ci.color = Color.white; }
                        closeOk = true;
                    }
                }
                _skinCloseApplied = closeOk;

                _skinSigW = w; _skinSigH = h; _skinSigScale = scale;
                VanillaSkin.NoteSkinApplied();
                // 只在真的重算时打一行，且只在深度诊断开关打开时（否则每次开面板都刷一行日志）
                if (Core.PerfDiagnostics.IsEnabled)
                {
                    Debug.Log(string.Format("[ClassicalEconomics][SkinApply] 面板 {0}x{1} 原生边框 {2} → multiplier {3:F1}（缓存 miss，已重算）",
                        (int)w, (int)h, VanillaSkin.PanelBorder, _skinCache.Multiplier));
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>【布局修复·通用】是否按内容自适应窗口高度。
        /// 默认关：长列表窗口（事件流/HUD/内阁）应保持固定高度 + 滚动；
        /// 短卡片窗口（富豪榜 Top10 / 抉择事件）开启后**一次性完整显示**，不出现"最后一行被框裁掉"。</summary>
        protected virtual bool AutoFitHeight => false;
        protected virtual float MinAutoHeight => 240f;
        protected virtual float MaxAutoHeight => 880f;

        /// <summary>按当前内容高度自适应窗口高度（在 RefreshNow 末尾调用，且仅当 AutoFitHeight 为真）。</summary>
        protected void FitPanelToContent()
        {
            if (!AutoFitHeight) return;
            try
            {
                if (_content == null || _panelRect == null) return;
                var crt = _content.GetComponent<RectTransform>();
                if (crt == null) return;
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(crt);
                // 窗口总高 = 内容高 + 顶部起点 + 底部内边距 + **底部边框避让**
                // （最初漏了 SkinBottomInset，窗口矮了约 55 -> 最后一行被框裁掉）
                float want = Mathf.Clamp(
                    crt.rect.height + _contentTopInset + Padding + SkinBottomInset,
                    MinAutoHeight, MaxAutoHeight);
                if (Mathf.Abs(_panelRect.sizeDelta.y - want) > 1f)
                    _panelRect.sizeDelta = new Vector2(_panelRect.sizeDelta.x, want);
            }
            catch (System.Exception) { }
        }

        /// <summary>缩放结束后回调（子类可重写以重建自适应内容）。</summary>
        protected virtual void OnPanelResized() { }

        /// <summary>重建内容（打开/刷新时调用；子类实现具体列表构建）。</summary>
        public abstract void RefreshNow();

        protected virtual void ClearContent()
        {
            // 【W4-UI 池化】改为回收复用，不再 Destroy。
            // 注意：VerticalLayoutGroup 按 sibling index 排序，复用时必须 SetAsLastSibling 复位顺序。
            // 【P5】容量不够时先清一次池里的引擎残骸（每次重建只清一次，不逐行扫池）：
            // 与旧实现「取行时顺手 RemoveAt 残骸」的容量口径等价。
            if (_linePool.Count + _lines.Count > LinePoolCap) _linePool.PruneNulls();
            for (int i = 0; i < _lines.Count; i++)
            {
                var go = _lines[i];
                if (go == null) continue;
                if (_linePool.Count < LinePoolCap)
                {
                    go.SetActive(false);
                    _linePool.Add(go);
                }
                else
                {
                    PerfCounters.AddUiDestroyed(1);
                    Destroy(go);
                }
            }
            _lines.Clear();
        }

        /// <summary>按行键从池中取一个行对象（桶内 LIFO，O(1)）；该键没有可用对象则返回 null。</summary>
        private GameObject RentLine(string name) => _linePool.Take(name);

        protected void AddLine(string text, Color color, float size)
        {
            var go = RentLine("Line");
            if (go != null)
            {
                go.SetActive(true);
                go.transform.SetAsLastSibling();   // 复位布局顺序
                var tx = go.GetComponent<Text>();
                if (tx != null) { tx.text = text; tx.color = color; tx.font = _gameFont; }
                var rt = go.GetComponent<RectTransform>();
                if (rt != null) rt.sizeDelta = new Vector2(0, Fs(22f));
            }
            else
            {
                go = UIHelpers.CreateText(text, _content.transform, Fs(size), color, _gameFont, Fs(22f), "Line");
                PerfCounters.AddUiCreated(1);
            }
            // 【文本统一 · 关键】池化行复用必须**先复位字号基线**再收口：
            // 上一次缩过的字号会留在对象身上，导致"点开一次缩一次、再也回不去"（实机现象）。
            var lineTxt = go.GetComponent<Text>();
            if (lineTxt != null)
            {
                TextLayout.ResetBaseline(lineTxt, Fs(size));
                // 说明行允许换行：行高按换行后的真实高度撑开（短文案就是一行，长文案不会被裁掉、也不会压下一行）
                TextLayout.WrapRow(go, lineTxt, Fs(22f));
            }
            _lines.Add(go);
        }

        protected void AddDivider(Color color)
        {
            var go = RentLine("Divider");
            if (go != null)
            {
                go.SetActive(true);
                go.transform.SetAsLastSibling();
                var img = go.GetComponent<Image>();
                if (img != null) img.color = color;
            }
            else
            {
                go = UIHelpers.CreateDivider(_content.transform, color);
                go.name = "Divider";
                PerfCounters.AddUiCreated(1);
            }
            _lines.Add(go);
        }

        /// <summary>
        /// 【P5】按行键分桶的行对象池。
        /// · 桶键 = GameObject.name（沿用现有行标识："Line" / "Divider" / "TaxRateSliderRow0" …），
        ///   与旧实现 `go.name == name` 的匹配语义逐字对应，不新造键；
        /// · 每桶是 Stack：取行 O(1)，且保持旧实现「从表尾往前扫、取最后一个同名对象」的 LIFO 顺序；
        /// · _keyOf 是「对象 → 桶键」反查表，让子类的 `_linePool.Remove(go)`（CitySidePanel 认领自己的滑条行）同样 O(1)；
        /// · Count = 全局在池对象数，LinePoolCap 的溢出丢弃口径与旧 List 实现完全一致。
        /// </summary>
        protected sealed class LinePool
        {
            private const int BucketInit = 32;
            private const int BucketDepth = 4;

            private readonly Dictionary<string, Stack<GameObject>> _buckets =
                new Dictionary<string, Stack<GameObject>>(BucketInit, System.StringComparer.Ordinal);
            private readonly Dictionary<GameObject, string> _keyOf =
                new Dictionary<GameObject, string>(BucketInit * 2);
            private readonly List<GameObject> _scratch = new List<GameObject>(BucketDepth);
            private readonly List<string> _keys = new List<string>(BucketInit);

            /// <summary>在池对象总数（跨全部桶）。</summary>
            public int Count { get { return _keyOf.Count; } }

            /// <summary>归还一行，键取对象入池时的名字。已在池里的对象不重复入池——否则同一行会被租两次，表现为重复行。</summary>
            public void Add(GameObject go)
            {
                if (go == null) return;
                if (_keyOf.ContainsKey(go)) return;
                string key = go.name;
                if (key == null) key = string.Empty;
                Stack<GameObject> bucket;
                if (!_buckets.TryGetValue(key, out bucket))
                {
                    bucket = new Stack<GameObject>(BucketDepth);
                    _buckets.Add(key, bucket);
                }
                bucket.Push(go);
                _keyOf[go] = key;
            }

            /// <summary>按行键取一行（桶内 LIFO，O(1)）；取不到返回 null。已被引擎销毁的残骸顺手剔掉。</summary>
            public GameObject Take(string key)
            {
                if (key == null) key = string.Empty;
                Stack<GameObject> bucket;
                if (!_buckets.TryGetValue(key, out bucket)) return null;
                while (bucket.Count > 0)
                {
                    var go = bucket.Pop();
                    _keyOf.Remove(go);
                    if (go != null) return go;
                }
                _buckets.Remove(key);
                return null;
            }

            /// <summary>把对象从池里摘掉（不销毁、不激活）：池里没有它返回 false。</summary>
            public bool Remove(GameObject go)
            {
                if (ReferenceEquals(go, null)) return false;
                string key;
                if (!_keyOf.TryGetValue(go, out key)) return false;
                Stack<GameObject> bucket;
                if (_buckets.TryGetValue(key, out bucket) && bucket.Count > 0)
                {
                    // 栈只能从顶取：整体倒出来、跳过目标、再按原序压回。
                    // 同键深度通常 = 1（滑条行按索引各自一桶），代价可忽略。
                    _scratch.Clear();
                    while (bucket.Count > 0)
                    {
                        var cur = bucket.Pop();
                        if (ReferenceEquals(cur, go)) break;
                        _scratch.Add(cur);
                    }
                    while (bucket.Count > 0) _scratch.Add(bucket.Pop());
                    for (int i = _scratch.Count - 1; i >= 0; i--) bucket.Push(_scratch[i]);
                    if (bucket.Count == 0) _buckets.Remove(key);
                }
                _keyOf.Remove(go);
                return true;
            }

            /// <summary>清掉池里已被引擎销毁的残骸（只改池内记账，不碰存活对象）。</summary>
            public void PruneNulls()
            {
                if (_keyOf.Count == 0) return;
                _keys.Clear();
                foreach (var kv in _buckets) _keys.Add(kv.Key);
                for (int k = 0; k < _keys.Count; k++)
                {
                    string key = _keys[k];
                    Stack<GameObject> bucket;
                    if (!_buckets.TryGetValue(key, out bucket)) continue;
                    _scratch.Clear();
                    while (bucket.Count > 0)
                    {
                        var go = bucket.Pop();
                        _keyOf.Remove(go);            // 先全部销账，存活的再按原序登记回来
                        if (go != null) _scratch.Add(go);
                    }
                    for (int i = _scratch.Count - 1; i >= 0; i--)
                    {
                        bucket.Push(_scratch[i]);
                        _keyOf[_scratch[i]] = key;
                    }
                    if (bucket.Count == 0) _buckets.Remove(key);
                }
            }
        }
    }

    /// <summary>
    /// 按钮"按下回弹"：PointerDown 立刻缩到 0.96，再在 0.08s 内 SmoothStep 回到 1.0。
    /// 独立组件而不是塞进窗口 Update：只有真的被按过的按钮才跑，跑完自动停（_t 置负）。
    /// 只改自身 localScale —— LayoutGroup 只吃 rect 不吃 scale，所以不会触发任何重排。
    /// </summary>
    public sealed class ButtonPressFx : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private const float PressScale = 0.96f;
        private const float PressDuration = 0.08f;

        private RectTransform _rt;
        private float _t = -1f;

        private void Awake()
        {
            _rt = transform as RectTransform;
            if (_rt == null) _rt = GetComponent<RectTransform>();
        }

        public void OnPointerDown(PointerEventData pEvent)
        {
            if (_rt == null) _rt = transform as RectTransform;
            if (_rt == null) return;
            _rt.localScale = new Vector3(PressScale, PressScale, 1f);
            _t = 0f;
        }

        public void OnPointerUp(PointerEventData pEvent) { if (_t < 0f && _rt != null) _rt.localScale = Vector3.one; }

        public void OnPointerExit(PointerEventData pEvent) { if (_t < 0f && _rt != null) _rt.localScale = Vector3.one; }

        private void Update()
        {
            if (_t < 0f) return;
            _t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_t / PressDuration));
            if (_rt != null)
            {
                float s = Mathf.Lerp(PressScale, 1f, k);
                _rt.localScale = new Vector3(s, s, 1f);
            }
            if (_t >= PressDuration) { _t = -1f; if (_rt != null) _rt.localScale = Vector3.one; }
        }
    }
}

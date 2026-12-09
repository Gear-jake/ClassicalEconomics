using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>Attaches the redesigned view to the original kingdom ScrollWindow lifecycle.</summary>
    internal sealed class KingdomPanelHost : MonoBehaviour
    {
        private const string NativeWindowId = "kingdom";
        private const string HostedWindowName = "CEKingdomPanelHosted";
        private readonly System.Collections.Generic.List<CanvasGroup> _nativeChildGroups = new System.Collections.Generic.List<CanvasGroup>();
        private readonly System.Collections.Generic.List<float> _nativeChildAlphas = new System.Collections.Generic.List<float>();
        private RectTransform _nativeClose;   // 原版窗口自带关闭键（近代战争的做法：复用、只挪位置）
        private Image _nativeRootImage;
        private bool _nativeRootImageWasEnabled;
        private const float HorizontalExpandFactor = 2.4f;   // 原版框约 733px，×2.4 ≈ 1760px（屏宽约 69%）
        // 【2026-11-25】用户要求：面板要做到「红框」那种大小（约屏宽 88%、屏高 80%），
        // 原版窗口本身只有屏宽 72%/原框高度，所以宽高两个上限都放宽，并允许高度超过原版框。
        private const float HeightExpandFactor = 1.12f;

        private const float MaxViewportWidthRatio = 0.78f;
        private const float MaxViewportHeightRatio = 0.72f;
        private static bool _installed;
        private static KingdomPanelHost _active;

        private ScrollWindow _scroll;
        private KingdomPanelWindow _panel;
        private RectTransform _windowRect;
        private RectTransform _backgroundRect;
        private Image _backgroundImage;
        private GameObject _tabs;
        private GameObject _content;
        private Vector2 _windowSize;
        private Vector2 _backgroundSizeDelta;
        private Vector2 _backgroundFrameSize;
        private CanvasGroup _backgroundGroup;
        private float _backgroundGroupAlpha;
        private bool _backgroundGroupInteractable;
        private bool _backgroundGroupBlocksRaycasts;
        private bool _backgroundGroupAdded;
        private bool _backgroundImageEnabled;
        private bool _tabsActive;
        private bool _contentActive;
        private bool _captured;
        private int _lastScreenWidth = -1;
        private int _lastScreenHeight = -1;
        internal Vector2 HostedSize { get; private set; }
        internal Vector2 HostedPosition { get; private set; }
        private Rect _nativeFrameScreenRect;

        /// <summary>【2026-12-06】被兼容策略停用（大型模组在场时）。其他代码可据此跳过与宿主相关的操作。</summary>
        internal static bool Suspended { get; private set; }

        private static bool _suspendLogged;

        /// <summary>
        /// 【2026-12-09 实机修复】Install() 只在启动时判一次；帝盒/近代战争这类**晚于我们加载**的模组，
        /// 那时 ModFlags 还是 false ⇒ 我们照常装面板；等 ModFlags 两秒后扫到了，却没有任何地方重判，
        /// 玩家看到的仍是「我们的王国面板 + 它的地图」同时在场（用户截图）。这里做成可随时降级。
        /// </summary>
        internal static void SuspendNow()
        {
            if (Suspended) return;
            Suspended = true;
            try { if (_active != null) { _active.SetPanelVisible(false); _active.RestoreNativeLayout(); } } catch (System.Exception) { }
            if (!_suspendLogged)
            {
                _suspendLogged = true;
                try { Core.RuntimeLog.Log("[面板] 运行期检测到重排国家窗口的大型模组 ⇒ 中止我们的王国面板，退回原版面板"); } catch (System.Exception) { }
            }
        }

        internal static void Install()
        {
            // 【2026-12-06 用户拍板口径】大型模组在场 ⇒ 我们的王国面板**整个停用**，
            //   不注册原生窗口回调、不 Attach 宿主，原版面板原样显示；
            //   我们自己的东西继续通过**附加面板**（内阁侧栏 CabinetRailWindow / 财政走势 / 事件流）提供。
            //   理由：我们的王国面板是寄宿重排，和它们改同一块界面必然互相踩。
            if (Core.Compat.ModFlags.BigModReworksKingdomWindow)
            {
                Suspended = true;
                if (!_suspendLogged)
                {
                    _suspendLogged = true;
                    Core.RuntimeLog.Log("[面板] 检测到重排国家窗口的大型模组 ⇒ 王国面板整体停用，改用原版面板 + 附加面板（内阁侧栏/财政走势/事件流）");
                }
                return;
            }
            KingdomPanelLegacyAdapters.RegisterKnownAdapters();
            if (!_installed)
            {
                ScrollWindow.addCallbackShow(OnNativeShow);
                ScrollWindow.addCallbackHide(OnNativeHide);
                _installed = true;
            }
            var current = ScrollWindow.getCurrentWindow();
            if (current != null && current.screen_id == NativeWindowId) Attach(current);
        }

        private static void OnNativeShow(string screenId)
        {
            if (screenId != NativeWindowId) return;
            if (Core.Compat.ModFlags.BigModReworksKingdomWindow) { SuspendNow(); return; }
            KingdomPanelLegacyAdapters.RegisterKnownAdapters();
            var current = ScrollWindow.getCurrentWindow();
            if (current != null && current.screen_id == NativeWindowId) Attach(current);
        }

        private static void OnNativeHide(string screenId)
        {
            if (screenId == NativeWindowId && _active != null) _active.SetPanelVisible(false);
        }

        private static void Attach(ScrollWindow scroll)
        {
            if (scroll == null) return;
            if (Core.Compat.ModFlags.BigModReworksKingdomWindow) { SuspendNow(); return; }
            var host = scroll.GetComponent<KingdomPanelHost>();
            if (host == null) host = scroll.gameObject.AddComponent<KingdomPanelHost>();
            host.Bind(scroll);
        }

        private void Bind(ScrollWindow scroll)
        {
            if (_scroll != scroll)
            {
                RestoreNativeLayout();
                _scroll = scroll;
                CaptureNativeLayout();
            }
            _active = this;
            ApplyNativeLayout();
            if (_panel == null) _panel = KingdomPanelWindow.CreateHosted(_scroll, this);
            if (_panel != null)
            {
                ReflowHostedFrame();
                _panel.SetNativeVisible(true);
            }
        }

        private void CaptureNativeLayout()
        {
            if (_captured || _scroll == null) return;
            _captured = true;
            _windowRect = _scroll.transform as RectTransform;
            if (_windowRect != null) _windowSize = _windowRect.sizeDelta;
            var bg = _scroll.transform.childCount > 0 ? _scroll.transform.GetChild(0) as RectTransform : null;
            _backgroundRect = bg;
            if (_backgroundRect != null)
            {
                Canvas.ForceUpdateCanvases();
                _backgroundSizeDelta = _backgroundRect.sizeDelta;
                _backgroundFrameSize = _backgroundRect.rect.size;
                _backgroundImage = _backgroundRect.GetComponent<Image>();
                _backgroundGroup = _backgroundRect.GetComponent<CanvasGroup>();
                if (_backgroundGroup == null)
                {
                    _backgroundGroup = _backgroundRect.gameObject.AddComponent<CanvasGroup>();
                    _backgroundGroupAdded = true;
                }
                _backgroundGroupAlpha = _backgroundGroup.alpha;
                _backgroundGroupInteractable = _backgroundGroup.interactable;
                _backgroundGroupBlocksRaycasts = _backgroundGroup.blocksRaycasts;
                _backgroundImageEnabled = _backgroundImage != null && _backgroundImage.enabled;
                var tabs = _backgroundRect.Find("Tabs");
                if (tabs != null) { _tabs = tabs.gameObject; _tabsActive = _tabs.activeSelf; }
            }
            // 近代战争 KingdomOverviewLayout：window.transform.Find("CloseBackground") 后 Place 到自己框里。
            // 复用它自己的 Button.onClick ⇒ 关闭走原版流程，景深与底部国家条会一起收掉。
            var close = _scroll.transform.Find("CloseBackground") as RectTransform;
            if (close != null) _nativeClose = close;
            if (_scroll.transform_content != null)
            {
                _content = _scroll.transform_content.gameObject;
                _contentActive = _content.activeSelf;
            }
        }

        private void ApplyNativeLayout()
        {
            Canvas.ForceUpdateCanvases();
            if (_backgroundRect != null) _backgroundFrameSize = _backgroundRect.rect.size;
            _nativeFrameScreenRect = MeasureNativeFrameScreenRect();
            float frameWidth = _nativeFrameScreenRect.width > 1f ? _nativeFrameScreenRect.width : Screen.width;
            float frameHeight = _nativeFrameScreenRect.height > 1f ? _nativeFrameScreenRect.height : Screen.height * 0.72f;
            float widthPixels = Mathf.Min(frameWidth * HorizontalExpandFactor, Screen.width * MaxViewportWidthRatio);
            float heightPixels = Mathf.Min(frameHeight * HeightExpandFactor, Screen.height * MaxViewportHeightRatio);
            float scale = Mathf.Max(0.01f, WideKit.ScaleFactor());
            HostedSize = new Vector2(widthPixels / scale, heightPixels / scale);
            HostedPosition = new Vector2((_nativeFrameScreenRect.center.x - Screen.width * 0.5f) / scale,
                (_nativeFrameScreenRect.center.y - Screen.height * 0.5f) / scale);
            _lastScreenWidth = Screen.width; _lastScreenHeight = Screen.height;
            if (_windowRect != null) _windowRect.sizeDelta = _windowSize;
            if (_backgroundGroup != null)
            {
                _backgroundGroup.alpha = 0f;
                _backgroundGroup.interactable = false;
                _backgroundGroup.blocksRaycasts = false;
            }
            if (_backgroundImage != null) _backgroundImage.enabled = false;
            if (_tabs != null) _tabs.SetActive(false);
            if (_content != null) _content.SetActive(false);
            HideRemainingNativeChildren();
            HideNativeRootImage();
            PositionNativeClose();
        }

        /// <summary>
        /// 把原版关闭键搬进我们的框（右上角内侧）。它仍是原版那个 Button，
        /// 所以点它等于点原版窗口的关闭键：窗口、景深、底部国家条一起消失。
        /// </summary>
        private void PositionNativeClose()
        {
            if (_nativeClose == null) return;
            try
            {
                float halfW = HostedSize.x * 0.5f, halfH = HostedSize.y * 0.5f;
                Vector2 topRight = HostedPosition + new Vector2(halfW, halfH);
                _nativeClose.anchorMin = _nativeClose.anchorMax = new Vector2(0.5f, 0.5f);
                _nativeClose.pivot = new Vector2(0.5f, 0.5f);
                // 用户要求：关闭键放到面板右上边缘**外**，别压在框里
                _nativeClose.anchoredPosition = topRight + new Vector2(10f, 10f);
                _nativeClose.sizeDelta = new Vector2(34f, 34f);
                _nativeClose.SetAsLastSibling();
                _nativeClose.gameObject.SetActive(true);
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 【2026-11-24 实机】原版窗口除了 Background 之外还有标题栏、底部压条等子物体，
        /// 它们会从我们这层铜框的边缘露出来，形成"两个框叠在一起"的丑相。
        /// 这里把除托管面板之外的**所有**直接子物体也用 CanvasGroup 淡出（可逆），只剩我们自己的一层外框。
        /// </summary>
        private void HideRemainingNativeChildren()
        {
            if (_scroll == null) return;
            var root = _scroll.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (child == null) continue;
                if (child.name == HostedWindowName) continue;
                if (_nativeClose != null && child == _nativeClose) continue;   // 关闭键保留，下面单独定位
                var existing = child.GetComponent<CanvasGroup>();
                if (existing == null)
                {
                    existing = child.gameObject.AddComponent<CanvasGroup>();
                    _nativeChildGroups.Add(existing);
                    _nativeChildAlphas.Add(existing.alpha);
                }
                else if (!_nativeChildGroups.Contains(existing))
                {
                    _nativeChildGroups.Add(existing);
                    _nativeChildAlphas.Add(existing.alpha);
                }
                existing.alpha = 0f;
                existing.interactable = false;
                existing.blocksRaycasts = false;
            }
        }

        private void RestoreNativeChildren()
        {
            for (int i = 0; i < _nativeChildGroups.Count; i++)
            {
                var g = _nativeChildGroups[i];
                if (g == null) continue;
                g.alpha = _nativeChildAlphas[i];
                g.interactable = true;
                g.blocksRaycasts = true;
            }
            _nativeChildGroups.Clear();
            _nativeChildAlphas.Clear();
        }

        private Rect MeasureNativeFrameScreenRect()
        {
            var parentCanvas = _scroll != null ? _scroll.GetComponentInParent<Canvas>() : null;
            Camera camera = parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? parentCanvas.worldCamera : null;
            Rect bounds = new Rect(); bool found = false;
            IncludeNativeRectOnScreen(_backgroundRect, camera, ref bounds, ref found);
            if (_scroll != null)
            {
                IncludeNativeRectOnScreen(_scroll.transform_scrollRect, camera, ref bounds, ref found);
                IncludeNativeRectOnScreen(_scroll.transform_viewport, camera, ref bounds, ref found);
            }
            return found ? bounds : new Rect(0f, 0f, Screen.width, Screen.height);
        }

        private static void IncludeNativeRectOnScreen(RectTransform rect, Camera camera, ref Rect bounds, ref bool found)
        {
            if (rect == null || !rect.gameObject.activeInHierarchy) return;
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                minX = Mathf.Min(minX, p.x); minY = Mathf.Min(minY, p.y);
                maxX = Mathf.Max(maxX, p.x); maxY = Mathf.Max(maxY, p.y);
            }
            if (maxX - minX < 1f || maxY - minY < 1f) return;
            var item = Rect.MinMaxRect(minX, minY, maxX, maxY);
            if (!found) { bounds = item; found = true; }
            else bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, item.xMin), Mathf.Min(bounds.yMin, item.yMin),
                Mathf.Max(bounds.xMax, item.xMax), Mathf.Max(bounds.yMax, item.yMax));
        }

        private void ReflowHostedFrame()
        {
            if (_panel == null) return;
            Canvas.ForceUpdateCanvases();
            var canvasRect = _panel.transform as RectTransform;
            var canvas = _panel.GetComponent<Canvas>();
            if (canvasRect != null)
            {
                Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                float widthPixels = Mathf.Min(_nativeFrameScreenRect.width * HorizontalExpandFactor, Screen.width * MaxViewportWidthRatio);
                float heightPixels = Mathf.Min(_nativeFrameScreenRect.height * HeightExpandFactor, Screen.height * MaxViewportHeightRatio);
                Vector2 center = _nativeFrameScreenRect.center;
                var bottomLeft = new Vector2(center.x - widthPixels * 0.5f, center.y - heightPixels * 0.5f);
                var topRight = new Vector2(center.x + widthPixels * 0.5f, center.y + heightPixels * 0.5f);
                Vector2 localBottomLeft, localTopRight;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, bottomLeft, camera, out localBottomLeft) &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, topRight, camera, out localTopRight))
                {
                    HostedSize = new Vector2(Mathf.Abs(localTopRight.x - localBottomLeft.x), Mathf.Abs(localTopRight.y - localBottomLeft.y));
                    HostedPosition = (localBottomLeft + localTopRight) * 0.5f;
                }
            }
            _panel.SetHostedFrame(HostedSize, HostedPosition);
            PositionNativeClose();
        }

        private void Update()
        {
            if (_scroll == null || !_captured) return;
            if (_lastScreenWidth == Screen.width && _lastScreenHeight == Screen.height) return;
            ApplyNativeLayout();
            ReflowHostedFrame();
        }

        /// <summary>
        /// 【2026-11-26】关闭必须走游戏自己的收窗流程：只把自己的面板藏起来的话，
        /// 原版那层景深（dimmer）和装饰会留在后面，就是用户看到的「退出后残留一堆王冠」。
        /// ScrollWindow.hideAllEvent 会一并清窗口历史、景深与暂停锁，和原版关窗同一条路径。
        /// </summary>
        internal void CloseFromPanel()
        {
            SetPanelVisible(false);
            try
            {
                if (_scroll != null && ScrollWindow.isCurrentWindow(NativeWindowId))
                    _scroll.setActive(false, "right", "right", false, false);
            }
            catch (System.Exception) { }
            try { ScrollWindow.hideAllEvent(false); }
            catch (System.Exception) { }
        }

        private void SetPanelVisible(bool visible)
        {
            if (_panel != null) _panel.SetNativeVisible(visible);
        }

        /// <summary>
        /// 原版窗口**自己这个 GameObject** 上还挂着一张羊皮纸底图（不是子物体），
        /// 只淡出子物体会让它从新面板边缘露出一大条棕色，看起来像两个框。
        /// 这里连同它一起关掉，关闭时按原状态恢复。
        /// </summary>
        private void HideNativeRootImage()
        {
            if (_scroll == null) return;
            if (_nativeRootImage == null)
            {
                _nativeRootImage = _scroll.GetComponent<Image>();
                if (_nativeRootImage != null) _nativeRootImageWasEnabled = _nativeRootImage.enabled;
            }
            if (_nativeRootImage != null) _nativeRootImage.enabled = false;
        }

        private void RestoreNativeBackground()
        {
            RestoreNativeChildren();
            if (_nativeRootImage != null) _nativeRootImage.enabled = _nativeRootImageWasEnabled;
            if (_backgroundGroup != null)
            {
                _backgroundGroup.alpha = _backgroundGroupAlpha;
                _backgroundGroup.interactable = _backgroundGroupInteractable;
                _backgroundGroup.blocksRaycasts = _backgroundGroupBlocksRaycasts;
            }
            if (_backgroundImage != null) _backgroundImage.enabled = _backgroundImageEnabled;
            if (_tabs != null) _tabs.SetActive(_tabsActive);
            if (_content != null) _content.SetActive(_contentActive);
        }

        private void RestoreNativeLayout()
        {
            if (!_captured) return;
            if (_windowRect != null) _windowRect.sizeDelta = _windowSize;
            if (_backgroundRect != null) _backgroundRect.sizeDelta = _backgroundSizeDelta;
            RestoreNativeBackground();
            if (_backgroundGroupAdded && _backgroundGroup != null)
            {
                Destroy(_backgroundGroup);
                _backgroundGroup = null; _backgroundGroupAdded = false;
            }
            _captured = false;
        }

        private void OnDestroy()
        {
            RestoreNativeLayout();
            if (_panel != null) _panel.OnNativeHostDestroyed();
            if (_active == this) _active = null;
            _scroll = null;
            _panel = null;
        }
    }
}

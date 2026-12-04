using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Core.Trade;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-29 v3】商队路线叠加层（照世界经济 EconTradeVisuals 的思路）。
    ///
    /// 这一版修两件事：
    ///   1) 不再"开窗就整层隐藏"——选中一个单位也会被判成开窗，导致路线全消失；
    ///      改为把 Canvas 压到 order=5（地图之上、所有 UI 之下），窗口自己的不透明底自然遮住它。
    ///   2) 每条路线在**当前位置**画一个商队标记（18px），让"是谁在走"一眼看见。
    /// 陆路=红，海路=紫；虚线 14px 实 + 6px 空。
    /// </summary>
    internal sealed class CaravanRouteOverlay : MonoBehaviour
    {
        private static CaravanRouteOverlay _instance;
        private static readonly List<MerchantUnits.Route> _routes = new List<MerchantUnits.Route>(64);
        private static readonly List<System.Collections.Generic.List<Vector3>> _poly = new System.Collections.Generic.List<System.Collections.Generic.List<Vector3>>(32);

        private static readonly Color LandColor = new Color(0.92f, 0.24f, 0.22f, 0.75f);
        private static readonly Color SeaColor = new Color(0.66f, 0.36f, 0.92f, 0.78f);
        private const float LineWidth = 2f;

        private Canvas _canvas;
        private RectTransform _root;
        private readonly List<RectTransform> _lines = new List<RectTransform>(64);
        private readonly List<Image> _images = new List<Image>(64);
        private readonly List<GameObject> _markers = new List<GameObject>(32);
        private Sprite _markerSprite;
        private bool _markerTried;
        private Sprite _seaMarkerSprite;
        private bool _seaMarkerTried;

        internal static void Ensure()
        {
            if (_instance != null) return;
            try
            {
                var go = new GameObject("CeCaravanRoutes");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<CaravanRouteOverlay>();
                _instance.Build();
            }
            catch (Exception) { }
        }

        private void Build()
        {
            try
            {
                var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasGo.transform.SetParent(transform, false);
                _canvas = canvasGo.GetComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 5;
                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;
                _root = canvasGo.GetComponent<RectTransform>();
                _root.anchorMin = Vector2.zero;
                _root.anchorMax = Vector2.one;
                _root.offsetMin = Vector2.zero;
                _root.offsetMax = Vector2.zero;
            }
            catch (Exception) { }
        }

        private Sprite MarkerSprite()
        {
            if (_markerTried) return _markerSprite;
            _markerTried = true;
            try { _markerSprite = UIArt.Get("caravan_marker", 0); } catch (Exception) { }
            return _markerSprite;
        }

        /// <summary>【2026-12-02】海商标记（单桅商船）。取不到就回落到陆商标记，不显示空块。</summary>
        private Sprite SeaMarkerSprite()
        {
            if (_seaMarkerTried) return _seaMarkerSprite != null ? _seaMarkerSprite : _markerSprite;
            _seaMarkerTried = true;
            try { _seaMarkerSprite = UIArt.Get("caravan_marker_sea", 0); } catch (Exception) { }
            return _seaMarkerSprite != null ? _seaMarkerSprite : _markerSprite;
        }

        private void LateUpdate()
        {
            try
            {
                if (_root == null) return;
                var cam = Camera.main;
            if (cam == null) return;

            // 【2026-12-03 用户反馈】标记与虚线原来是写死的 20px / 2px，不随地图缩放变化，
            //   放大地图时商队图标反而显得极小。这里按「一格在世界里占多少屏幕像素」换算：
            //   默认视距下 ppu≈14 ⇒ 标记约 20px（与原来一致），放大时随之变大、缩小时随之变小。
            float ppu = 14f;
            try
            {
                Vector3 o = cam.WorldToScreenPoint(Vector3.zero);
                Vector3 u = cam.WorldToScreenPoint(new Vector3(1f, 0f, 0f));
                float d = Mathf.Abs(u.x - o.x);
                if (d > 0.01f) ppu = d;
            }
            catch (Exception) { }
            float markSize = Mathf.Clamp(ppu * 2.4f, 16f, 72f);   // 【2026-12-04 用户要求】图标再大点：1.4→2.4 倍，上限 48→72
            float lineW = Mathf.Clamp(ppu * 0.16f, 1f, 5f);
                if (cam == null) return;

                // 【2026-11-30】改画 A* 折线（世界经济就是把寻路结果直接画出来），不再画两点直线
                MerchantUnits.CollectPolylines(_poly);
                MerchantUnits.CollectRoutes(_routes);
                int needLines = Mathf.Min(400, _routes.Count * 24);
                SyncPool(needLines);
                SyncMarkers(_routes.Count);
                if (_routes.Count == 0)
                {
                    // 【2026-12-02 · 实机修】没有在途商队时必须把线/标记全部藏掉。
                    //   原实现在这里直接 return，跳过了下面的回收循环 ⇒ 最后一批商队结算后，
                    //   标记永远钉在屏幕上（截图里海上那些孤立金币标记就是这么来的）。
                    HideAllVisuals();
                    return;
                }

                int used = 0;
                for (int i = 0; i < _routes.Count; i++)
                {
                    var r = _routes[i];
                    var col = r.Sea ? SeaColor : LandColor;

                    // 【2026-11-30】按 A* 折线画：逐段（相邻两个航点之间）画虚线，
                    // 这样地图上看到的就是真实寻路路径，不是两点直线。
                    var poly = (i < _poly.Count) ? _poly[i] : null;
                    if (poly != null && poly.Count >= 2)
                    {
                        for (int s = 0; s < poly.Count - 1 && used < _lines.Count; s++)
                        {
                            Vector3 wa = cam.WorldToScreenPoint(poly[s]);
                            Vector3 wb = cam.WorldToScreenPoint(poly[s + 1]);
                            if (wa.z < 0f || wb.z < 0f) continue;
                            Vector2 q1 = new Vector2(wa.x, wa.y);
                            Vector2 q2 = new Vector2(wb.x, wb.y);
                            Vector2 dseg = q2 - q1;
                            float segTotal = dseg.magnitude;
                            if (segTotal < 2f) continue;
                            float ang = Mathf.Atan2(dseg.y, dseg.x) * Mathf.Rad2Deg;
                            Vector2 sdir = dseg / segTotal;
                            for (float t = 0f; t < segTotal && used < _lines.Count; t += 18f)
                            {
                                float dash = Mathf.Min(12f, segTotal - t);
                                if (dash <= 1f) break;
                                var seg = _lines[used];
                                var simg = _images[used];
                                seg.anchorMin = seg.anchorMax = Vector2.zero;
                                seg.pivot = new Vector2(0f, 0.5f);
                                seg.anchoredPosition = q1 + sdir * t;
                                seg.sizeDelta = new Vector2(dash, lineW);
                                seg.localEulerAngles = new Vector3(0f, 0f, ang);
                                simg.color = col;
                                seg.gameObject.SetActive(true);
                                used++;
                            }
                        }
                    }

                    Vector3 a = cam.WorldToScreenPoint(r.From);
                    if (a.z < 0f) continue;
                    Vector2 p1 = new Vector2(a.x, a.y);

                    if (i < _markers.Count)
                    {
                        var mk = _markers[i];
                        if (mk != null)
                        {
                            var mrt = mk.GetComponent<RectTransform>();
                            mrt.anchorMin = mrt.anchorMax = Vector2.zero;
                            mrt.pivot = new Vector2(0.5f, 0.5f);
                            mrt.anchoredPosition = p1;
                            mrt.sizeDelta = new Vector2(markSize, markSize);
                            var mimg = mk.GetComponent<Image>();
                            var sp = r.Sea ? SeaMarkerSprite() : MarkerSprite();
                            if (sp != null) { mimg.sprite = sp; mimg.preserveAspect = true; mimg.color = Color.white; }
                            else mimg.color = col;
                            mk.SetActive(true);
                        }
                    }
                }

                for (int i = used; i < _lines.Count; i++)
                    if (_lines[i] != null && _lines[i].gameObject.activeSelf) _lines[i].gameObject.SetActive(false);
                for (int i = _routes.Count; i < _markers.Count; i++)
                    if (_markers[i] != null && _markers[i].activeSelf) _markers[i].SetActive(false);
            }
            catch (Exception) { }
        }

        /// <summary>把全部虚线与标记藏起来（没有在途商队时调用）。</summary>
        private void HideAllVisuals()
        {
            for (int i = 0; i < _lines.Count; i++)
                if (_lines[i] != null && _lines[i].gameObject.activeSelf) _lines[i].gameObject.SetActive(false);
            for (int i = 0; i < _markers.Count; i++)
                if (_markers[i] != null && _markers[i].activeSelf) _markers[i].SetActive(false);
        }

        private void SyncPool(int need)
        {
            while (_lines.Count < need)
            {
                var go = new GameObject("Line", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_root, false);
                var img = go.GetComponent<Image>();
                img.raycastTarget = false;
                img.color = LandColor;
                _lines.Add(go.GetComponent<RectTransform>());
                _images.Add(img);
            }
            for (int i = need; i < _lines.Count; i++)
                if (_lines[i] != null && _lines[i].gameObject.activeSelf) _lines[i].gameObject.SetActive(false);
        }

        private void SyncMarkers(int need)
        {
            while (_markers.Count < need)
            {
                var go = new GameObject("Marker", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_root, false);
                var img = go.GetComponent<Image>();
                img.raycastTarget = false;
                go.SetActive(false);
                _markers.Add(go);
            }
        }
    }
}
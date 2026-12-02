using System;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 用户要求】扮演的国家覆灭时，显示一个大大的「国家已灭亡」，然后退出扮演。
    /// 独立 Canvas（order 20000，压在所有窗口之上），4 秒淡出。
    /// </summary>
    internal sealed class NationDeathBanner : MonoBehaviour
    {
        private static NationDeathBanner _instance;

        internal static void Show(string kingdomName)
        {
            try
            {
                if (_instance == null)
                {
                    var go = new GameObject("CeNationDeathBanner");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<NationDeathBanner>();
                    _instance.Build();
                }
                _instance.ShowInternal(kingdomName);
            }
            catch (Exception) { }
        }

        private Canvas _canvas;
        private CanvasGroup _group;
        private Text _title;
        private Text _sub;
        private float _hideAt;

        private void Build()
        {
            try
            {
                var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasGo.transform.SetParent(transform, false);
                _canvas = canvasGo.GetComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 20000;
                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;
                var root = canvasGo.GetComponent<RectTransform>();
                root.anchorMin = Vector2.zero;
                root.anchorMax = Vector2.one;
                root.offsetMin = Vector2.zero;
                root.offsetMax = Vector2.zero;

                var bgGo = new GameObject("bg", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(root, false);
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;
                var bg = bgGo.GetComponent<Image>();
                bg.color = new Color(0f, 0f, 0f, 0.72f);
                bg.raycastTarget = false;

                var font = LocalizedTextManager.current_font;
                if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

                var tGo = new GameObject("title", typeof(RectTransform), typeof(Text));
                tGo.transform.SetParent(root, false);
                var trt = tGo.GetComponent<RectTransform>();
                trt.anchorMin = new Vector2(0f, 0.5f);
                trt.anchorMax = new Vector2(1f, 0.5f);
                trt.pivot = new Vector2(0.5f, 0.5f);
                trt.sizeDelta = new Vector2(0f, 140f);
                trt.anchoredPosition = new Vector2(0f, 40f);
                _title = tGo.GetComponent<Text>();
                _title.font = font;
                _title.fontSize = 84;
                _title.fontStyle = FontStyle.Bold;
                _title.alignment = TextAnchor.MiddleCenter;
                _title.color = new Color32(206, 72, 62, 255);
                _title.text = "国家已灭亡";

                var sGo = new GameObject("sub", typeof(RectTransform), typeof(Text));
                sGo.transform.SetParent(root, false);
                var srt = sGo.GetComponent<RectTransform>();
                srt.anchorMin = new Vector2(0f, 0.5f);
                srt.anchorMax = new Vector2(1f, 0.5f);
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.sizeDelta = new Vector2(0f, 60f);
                srt.anchoredPosition = new Vector2(0f, -60f);
                _sub = sGo.GetComponent<Text>();
                _sub.font = font;
                _sub.fontSize = 26;
                _sub.alignment = TextAnchor.MiddleCenter;
                _sub.color = new Color32(232, 224, 204, 255);

                _group = canvasGo.AddComponent<CanvasGroup>();
                _group.alpha = 0f;
                _group.blocksRaycasts = false;
                canvasGo.SetActive(false);
            }
            catch (Exception) { }
        }

        private void ShowInternal(string name)
        {
            if (_group == null) return;
            _group.gameObject.SetActive(true);
            _group.alpha = 1f;
            _sub.text = string.IsNullOrEmpty(name) ? "扮演结束，可重新认领其他国家" : (name + " 已覆灭 · 扮演结束");
            _hideAt = Time.realtimeSinceStartup + 4f;
        }

        private void Update()
        {
            if (_group == null || !_group.gameObject.activeSelf) return;
            float left = _hideAt - Time.realtimeSinceStartup;
            if (left <= 0f)
            {
                _group.gameObject.SetActive(false);
                return;
            }
            if (left < 1f) _group.alpha = Mathf.Clamp01(left);
        }
    }
}

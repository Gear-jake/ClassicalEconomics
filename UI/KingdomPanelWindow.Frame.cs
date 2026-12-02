using System;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-29】显式面板外框。
    ///
    /// 为什么不用 9-slice：托管画布（原版 ScrollWindow 里的子窗口）上 Image.Sliced 的边框
    /// 不可靠——实测外框会被算成 1–2px 发丝线，看起来"没有大边框"。
    /// 这里改成用子物体一层层拼：近黑外缘 → 铜带 → 内高光 → 金线 → 内暗缝 + 四角护角铆钉。
    /// 全部锚点定位，窗口尺寸变化时自动跟随；全部 raycastTarget=false，不挡点击。
    /// </summary>
    public partial class KingdomPanelWindow
    {
        private static readonly Color FrameInkC   = new Color32(10, 12, 10, 255);    // 最外深线
        private static readonly Color FrameBronzeC = new Color32(96, 78, 46, 255);   // 铜带主色
        private static readonly Color FrameHiC     = new Color32(176, 138, 82, 255); // 铜带高光
        private static readonly Color FrameGoldC   = new Color32(198, 158, 92, 255); // 金线
        private static readonly Color FrameSeamC   = new Color32(16, 20, 16, 255);   // 内暗缝
        private static readonly Color BodyColorC   = new Color32(46, 56, 47, 255);   // 内板底色

        /// <summary>把面板本体改成纯色，并用子物体拼出厚边框。</summary>
        /// <summary>架构④：外框绘制的真实实现（由 IFrameSkin 的默认实现调用）。</summary>
        internal void DrawBronzeFrame() { BuildExplicitFrame(); }

        private void BuildExplicitFrame()
        {
            if (_panelRect == null) return;
            try
            {
                var body = _panelRect.GetComponent<Image>();
                if (body != null)
                {
                    body.sprite = null;
                    body.type = Image.Type.Simple;
                    body.color = BodyColorC;
                }
                FrameBand("FrameInk_T", 0f, 2f, true, false, FrameInkC);
                FrameBand("FrameInk_B", 0f, 2f, false, false, FrameInkC);
                FrameBand("FrameInk_L", 0f, 2f, false, true, FrameInkC);
                FrameBand("FrameInk_R", 0f, 2f, false, false, FrameInkC);

                FrameBand("FrameBronze_T", 2f, 10f, true, false, FrameBronzeC);
                FrameBand("FrameBronze_B", 2f, 10f, false, false, FrameBronzeC);
                FrameBand("FrameBronze_L", 2f, 10f, false, true, FrameBronzeC);
                FrameBand("FrameBronze_R", 2f, 10f, false, false, FrameBronzeC);

                FrameBand("FrameHi_T", 10f, 11f, true, false, FrameHiC);
                FrameBand("FrameHi_L", 10f, 11f, false, true, FrameHiC);

                FrameBand("FrameGold_T", 11f, 12f, true, false, FrameGoldC);
                FrameBand("FrameGold_B", 11f, 12f, false, false, FrameGoldC);
                FrameBand("FrameGold_L", 11f, 12f, false, true, FrameGoldC);
                FrameBand("FrameGold_R", 11f, 12f, false, false, FrameGoldC);

                FrameBand("FrameSeam_T", 12f, 13f, true, false, FrameSeamC);
                FrameBand("FrameSeam_B", 12f, 13f, false, false, FrameSeamC);
                FrameBand("FrameSeam_L", 12f, 13f, false, true, FrameSeamC);
                FrameBand("FrameSeam_R", 12f, 13f, false, false, FrameSeamC);

                // 四角护角（L 形）与铆钉
                FrameCorner("FrameCorner_TL", true, true);
                FrameCorner("FrameCorner_TR", false, true);
                FrameCorner("FrameCorner_BL", true, false);
                FrameCorner("FrameCorner_BR", false, false);

                // 全部压到内容之下
                for (int i = 0; i < 32 && i < _panelRect.childCount; i++)
                {
                    var c = _panelRect.GetChild(i);
                    if (c != null && c.name.StartsWith("Frame")) c.SetSiblingIndex(i);
                }
            }
            catch (Exception) { }
        }

        /// <summary>一条边带：从窗口边沿 inset0 到 inset1 的纯色矩形。</summary>
        private void FrameBand(string name, float inset0, float inset1, bool top, bool leftSide = false, Color? color = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_panelRect, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.color = color ?? FrameBronzeC;
            if (top)
            {
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.offsetMin = new Vector2(inset0, -inset1);
                rt.offsetMax = new Vector2(-inset0, -inset0);
            }
            else if (leftSide)
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.offsetMin = new Vector2(inset0, inset0);
                rt.offsetMax = new Vector2(inset1, -inset0);
            }
            else if (name.EndsWith("_B"))
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.offsetMin = new Vector2(inset0, inset0);
                rt.offsetMax = new Vector2(-inset0, inset1);
            }
            else
            {
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.offsetMin = new Vector2(-inset1, inset0);
                rt.offsetMax = new Vector2(-inset0, -inset0);
            }
        }

        /// <summary>角上的 L 形护角 + 铆钉。</summary>
        private void FrameCorner(string name, bool left, bool top)
        {
            const float S = 34f;
            var root = new GameObject(name, typeof(RectTransform));
            var rt = root.GetComponent<RectTransform>();
            rt.SetParent(_panelRect, false);
            rt.anchorMin = rt.anchorMax = new Vector2(left ? 0f : 1f, top ? 1f : 0f);
            rt.pivot = new Vector2(left ? 0f : 1f, top ? 1f : 0f);
            rt.sizeDelta = new Vector2(S, S);
            rt.anchoredPosition = new Vector2(left ? 6f : -6f, top ? -6f : 6f);

            var h = new GameObject("h", typeof(RectTransform), typeof(Image));
            h.transform.SetParent(rt, false);
            var hrt = h.GetComponent<RectTransform>();
            hrt.anchorMin = new Vector2(0f, top ? 1f : 0f);
            hrt.anchorMax = new Vector2(1f, top ? 1f : 0f);
            hrt.pivot = new Vector2(0.5f, top ? 1f : 0f);
            hrt.sizeDelta = new Vector2(0f, 3f);
            hrt.anchoredPosition = Vector2.zero;
            var hi = h.GetComponent<Image>(); hi.raycastTarget = false; hi.color = FrameGoldC;

            var v = new GameObject("v", typeof(RectTransform), typeof(Image));
            v.transform.SetParent(rt, false);
            var vrt = v.GetComponent<RectTransform>();
            vrt.anchorMin = new Vector2(left ? 0f : 1f, 0f);
            vrt.anchorMax = new Vector2(left ? 0f : 1f, 1f);
            vrt.pivot = new Vector2(left ? 0f : 1f, 0.5f);
            vrt.sizeDelta = new Vector2(3f, 0f);
            vrt.anchoredPosition = Vector2.zero;
            var vi = v.GetComponent<Image>(); vi.raycastTarget = false; vi.color = FrameGoldC;

            var dot = new GameObject("dot", typeof(RectTransform), typeof(Image));
            dot.transform.SetParent(rt, false);
            var drt = dot.GetComponent<RectTransform>();
            drt.anchorMin = drt.anchorMax = new Vector2(left ? 0f : 1f, top ? 1f : 0f);
            drt.pivot = new Vector2(0.5f, 0.5f);
            drt.sizeDelta = new Vector2(7f, 7f);
            drt.anchoredPosition = new Vector2(left ? 6f : -6f, top ? -6f : 6f);
            var di = dot.GetComponent<Image>(); di.raycastTarget = false; di.color = new Color32(246, 232, 182, 255);
        }
    }
}

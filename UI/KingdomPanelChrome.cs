using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-24 实机重做】王国面板的"青铜石厅"外框。
    ///
    /// 上一次是把 384x256 的图交给 Image.Sliced 拉伸，实机**边框根本没画出来**（截图上从海面直接切到青石面），
    /// 只剩中间那块底色。整块面板看起来就是一块纯色板 —— 用户判定"丑"。
    /// 这次改成**显式拼装**：底板 / 双层铜线 / 四角徽记 / 标题横线 / 底部压条全部是独立 RectTransform，
    /// 位置锚在面板四边，窗口怎么拉伸都不会丢；不再依赖任何九宫切片。
    /// </summary>
    public partial class KingdomPanelWindow
    {
        private static readonly Color FrameDeep   = new Color32(44, 32, 21, 255);   // 外圈深铜
        private static readonly Color FrameBronze = new Color32(126, 92, 48, 255);   // 铜身
        private static readonly Color FrameGold   = new Color32(214, 176, 104, 255); // 亮金线
        private static readonly Color FrameShadow = new Color32(5, 14, 18, 190);     // 内阴影
        private static readonly Color FrameBevel  = new Color32(245, 226, 178, 96);  // 外侧高光
        private static readonly Color PlateFallback = new Color32(19, 36, 43, 255);

        private readonly List<GameObject> _chrome = new List<GameObject>();
        private Sprite _plateArt;
        private Sprite _cornerArt;

        private Sprite PlateArt()
        {
            if (_plateArt == null) { try { _plateArt = UIArt.Get("kingdom_panel_plate", 0); } catch (System.Exception) { } }
            return _plateArt;
        }

        private Sprite CornerArt()
        {
            if (_cornerArt == null) { try { _cornerArt = UIArt.Get("kingdom_corner_sprig", 0); } catch (System.Exception) { } }
            return _cornerArt;
        }

        private void BuildClassicalChrome()
        {
            _customChromeBuilt = true;
            if (_panelRect == null) return;
            _chrome.Clear();

            // 1) 面板根 = 深铜外框（没有精灵，纯色打底）
            var root = _panelRect.GetComponent<Image>();
            if (root != null)
            {
                root.sprite = null;
                root.type = Image.Type.Simple;
                root.color = FrameDeep;
                root.raycastTarget = false;
            }

            // 2) 青石阅读面（内缩 6，四边留出铜框宽度）
            var plate = NewChrome("KpPlate");
            var prt = plate.GetComponent<RectTransform>();
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
            prt.offsetMin = new Vector2(6f, 6f); prt.offsetMax = new Vector2(-6f, -6f);
            var pimg = plate.GetComponent<Image>();
            var art = PlateArt();
            if (art != null) { pimg.sprite = art; pimg.type = Image.Type.Simple; pimg.color = Color.white; }
            else pimg.color = PlateFallback;
            pimg.raycastTarget = false;

            // 3) 铜框：外高光 / 铜身 / 亮金内线 / 内阴影 —— 四层叠出厚度
            Ring("KpBevel", 2f, 1f, FrameBevel);
            Ring("KpBronze", 3f, 2f, FrameBronze);
            Ring("KpGold", 5f, 1f, FrameGold);
            Ring("KpShadow", 7f, 1f, FrameShadow);

            // 4) 四角徽记（自己画的铜环+叶枝），镜像贴到四个角
            Corner("KpCornerTL");
            Corner("KpCornerTR");
            Corner("KpCornerBL");
            Corner("KpCornerBR");

            // 5) 标题横线（左右各一枚菱形）
            float ruleY = Padding + Fs(TitleLineHeight) + 4f;
            HLine("KpTitleRule", ruleY, 30f, 1f, new Color32(214, 176, 104, 150), false);
            Diamond("KpTitleDia", ruleY + 0.5f, 4f, new Color32(226, 192, 122, 210), false);

            // 6) 底部压条：让面板下缘有"铭版底座"的收束感，而不是一片空黑
            HLine("KpFootRule", 14f, 30f, 1f, new Color32(214, 176, 104, 90), true);
            Diamond("KpFootDiaA", 12f, 3f, new Color32(198, 162, 96, 150), true);
            Diamond("KpFootDiaB", 12f, 3f, new Color32(198, 162, 96, 150), true, -46f);
            Diamond("KpFootDiaC", 12f, 3f, new Color32(198, 162, 96, 150), true, 46f);

            // 7) 把外框压到最底层（底板 -> 铜线 -> 角饰），内容/标题/关闭键仍在上面
            for (int i = 0; i < _chrome.Count; i++)
            {
                if (_chrome[i] != null) _chrome[i].transform.SetSiblingIndex(i);
            }
        }

        private GameObject NewChrome(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_panelRect, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            _chrome.Add(go);
            return go;
        }

        /// <summary>一圈矩形描边（四条独立细条，永不依赖九宫切片）。</summary>
        private void Ring(string name, float inset, float thickness, Color color)
        {
            Bar(name + "T", inset, thickness, true, false, color);
            Bar(name + "B", inset, thickness, true, true, color);
            Bar(name + "L", inset, thickness, false, false, color);
            Bar(name + "R", inset, thickness, false, true, color);
        }

        private void Bar(string name, float inset, float thickness, bool horizontal, bool far, Color color)
        {
            var go = NewChrome(name);
            var rt = go.GetComponent<RectTransform>();
            var img = go.GetComponent<Image>();
            img.color = color;
            if (horizontal)
            {
                rt.anchorMin = new Vector2(0f, far ? 0f : 1f);
                rt.anchorMax = new Vector2(1f, far ? 0f : 1f);
                rt.pivot = new Vector2(0.5f, far ? 0f : 1f);
                rt.anchoredPosition = new Vector2(0f, far ? inset : -inset);
                rt.sizeDelta = new Vector2(-inset * 2f, thickness);
            }
            else
            {
                rt.anchorMin = new Vector2(far ? 1f : 0f, 0f);
                rt.anchorMax = new Vector2(far ? 1f : 0f, 1f);
                rt.pivot = new Vector2(far ? 1f : 0f, 0.5f);
                rt.anchoredPosition = new Vector2(far ? -inset : inset, 0f);
                rt.sizeDelta = new Vector2(thickness, -inset * 2f);
            }
        }

        private void HLine(string name, float y, float pad, float height, Color color, bool fromBottom)
        {
            var go = NewChrome(name);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, fromBottom ? 0f : 1f);
            rt.anchorMax = new Vector2(1f, fromBottom ? 0f : 1f);
            rt.pivot = new Vector2(0.5f, fromBottom ? 1f : 0f);
            rt.anchoredPosition = new Vector2(0f, fromBottom ? y : -y);
            rt.sizeDelta = new Vector2(-pad * 2f, height);
            go.GetComponent<Image>().color = color;
        }

        private void Diamond(string name, float y, float size, Color color, bool fromBottom, float xOffset = 0f)
        {
            var go = NewChrome(name);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, fromBottom ? 0f : 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(xOffset, fromBottom ? y : -y);
            rt.sizeDelta = new Vector2(size, size);
            rt.localEulerAngles = new Vector3(0f, 0f, 45f);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        /// <summary>
        /// 四角徽记：图案本身是**中心对称的八角玫瑰**，四个角共用同一张图、不需要任何翻转。
        /// （之前用 localScale 负值镜像，锚点/轴心一叠加就把右上角那枚甩到框外了。）
        /// </summary>
        private void Corner(string name)
        {
            var go = NewChrome(name);
            var rt = go.GetComponent<RectTransform>();
            bool right = name.EndsWith("R", System.StringComparison.Ordinal);
            bool top = name.IndexOf('T') > 0;
            rt.anchorMin = rt.anchorMax = new Vector2(right ? 1f : 0f, top ? 1f : 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            // 18px + 内缩 10：给右上角的原版关闭键让位，两者不再叠在一起
            rt.sizeDelta = new Vector2(18f, 18f);
            rt.anchoredPosition = new Vector2(right ? -10f : 10f, top ? -10f : 10f);
            var img = go.GetComponent<Image>();
            var art = CornerArt();
            if (art != null) { img.sprite = art; img.color = Color.white; img.preserveAspect = true; }
            else { img.enabled = false; }
            img.raycastTarget = false;
        }
    }
}

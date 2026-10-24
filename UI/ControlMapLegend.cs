using System;
using EconomyMod.Core;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-10-18】控制力地图的图例（左上角小面板，只在地图模式开启时存在）。
    /// 颜色与地图**共用** <see cref="ControlMapMode.ColorFor"/> ⇒ 不可能出现"图例与地图不一致"。
    /// 画布配方与侧栏/HUD 一致（`UIHelpers.SetupCanvas`）。
    /// </summary>
    internal static class ControlMapLegend
    {
        private static GameObject _canvas;
        private static GameObject _root;

        internal static void Show()
        {
            try
            {
                if (_root != null) return;
                if (_canvas == null)
                {
                    _canvas = new GameObject("EconomyControlMapLegend", typeof(RectTransform),
                        typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                    UIHelpers.SetupCanvas(_canvas.GetComponent<Canvas>(), 32000f);
                    _canvas.GetComponent<RectTransform>().SetParent(null, false);
                }
                var font = LocalizedTextManager.current_font;
                if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

                var panel = UIHelpers.CreatePanelRoot(_canvas.transform, "ControlMapLegend",
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(12f, -12f), new Vector2(214f, 108f), UIStyles.PanelBg);
                if (panel == null) return;

                var title = UIHelpers.CreateText(UIHelpers.L("controlmap_title"), panel, 13f,
                    UIStyles.AccentGold, font, 20f, "LegendTitle");
                if (title != null)
                {
                    var trt = title.GetComponent<RectTransform>();
                    trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f);
                    trt.pivot = new Vector2(0.5f, 1f);
                    trt.offsetMin = new Vector2(10f, -26f); trt.offsetMax = new Vector2(-10f, -6f);
                    var ttx = title.GetComponent<Text>(); if (ttx != null) ttx.alignment = TextAnchor.MiddleLeft;
                }

                string[] keys = { "controlmap_low", "controlmap_mid", "controlmap_high" };
                // 【2026-10-24】每 2% 一档 ⇒ 图例给出 0/20/40/60/80/100% 六个锚点（颜色仍与地图同源 ColorFor）
                float[] vals = { 0.0f, 0.2f, 0.4f, 0.6f, 0.8f, 1.0f };
                // 【2026-10-24 修】原来按 keys.Length(3) 循环 ⇒ 新增的 6 个锚点只画出 3 行。
                //   改为按 vals.Length 循环；行文案 = 百分比 + 分区词（0/20% 低、40/60% 中、80/100% 高）。
                for (int i = 0; i < vals.Length; i++)
                {
                    var chip = new GameObject("Chip" + i, typeof(RectTransform), typeof(Image));
                    var crt = chip.GetComponent<RectTransform>();
                    crt.SetParent(panel, false);
                    crt.anchorMin = new Vector2(0f, 1f); crt.anchorMax = new Vector2(0f, 1f);
                    crt.pivot = new Vector2(0f, 1f);
                    crt.sizeDelta = new Vector2(14f, 14f);
                    crt.anchoredPosition = new Vector2(12f, -34f - i * 22f);
                    chip.GetComponent<Image>().color = ControlMapMode.ColorFor(vals[i]);

                    // 行文案：百分比 + 分区词（i<2 低 / i<4 中 / 其余 高），6 行都带具体百分比
                    int zone = i < 2 ? 0 : (i < 4 ? 1 : 2);
                    string rowText = (vals[i] * 100f).ToString("F0") + "%  " + UIHelpers.L(keys[zone]);
                    var label = UIHelpers.CreateText(rowText, panel, 12f,
                        UIStyles.TextSecondary, font, 18f, "ChipLabel" + i);
                    if (label != null)
                    {
                        var lrt = label.GetComponent<RectTransform>();
                        lrt.anchorMin = new Vector2(0f, 1f); lrt.anchorMax = new Vector2(1f, 1f);
                        lrt.pivot = new Vector2(0f, 1f);
                        lrt.offsetMin = new Vector2(34f, -34f - i * 22f - 16f);
                        lrt.offsetMax = new Vector2(-10f, -34f - i * 22f);
                        var ltx = label.GetComponent<Text>(); if (ltx != null) ltx.alignment = TextAnchor.MiddleLeft;
                    }
                }
                _root = panel.gameObject;
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图图例创建失败: " + e.Message); } catch (Exception) { }
            }
        }

        internal static void Hide()
        {
            try { if (_root != null) UnityEngine.Object.Destroy(_root); } catch (Exception) { }
            _root = null;
        }

        /// <summary>
        /// 【2026-10-19】切语言后用新语言重建图例（标题 + 三档标签都是 `L(key)` 取词，
        /// 但只在 <see cref="Show"/> 里写过一次；`Show` 有 `_root != null` 早退，语言变化不会重跑）。
        /// 只在图例**正显示**时重建：先 Hide 再 Show，不动画布本体，也不影响控制力地图本身。
        /// </summary>
        internal static void Relocalize()
        {
            try
            {
                if (_root == null) return;      // 未显示 ⇒ 下次 Show 自然是新语言
                Hide();
                Show();
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图图例本地化刷新失败（不影响功能）: " + e.Message); } catch (Exception) { }
            }
        }
    }
}

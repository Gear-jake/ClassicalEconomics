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
                    // 【2026-10-19 架构改造】图例标题/三档标签都是**静态 key** ⇒ 交给原版
                    // `LocalizedText` 组件（切语言由游戏流程刷新），`Relocalize()` 已删除。
                    // 组件挂不上时才退回自己取词（兜底，见 patches.md §13）。
                    var ttx = title.GetComponent<Text>();
                    if (!UIHelpers.AttachLocalized(ttx, "controlmap_title") && ttx != null)
                        ttx.text = UIHelpers.L("controlmap_title");
                    var trt = title.GetComponent<RectTransform>();
                    trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f);
                    trt.pivot = new Vector2(0.5f, 1f);
                    trt.offsetMin = new Vector2(10f, -26f); trt.offsetMax = new Vector2(-10f, -6f);
                    if (ttx != null) ttx.alignment = TextAnchor.MiddleLeft;
                }

                string[] keys = { "controlmap_low", "controlmap_mid", "controlmap_high" };
                float[] vals = { 0.25f, 0.60f, 0.90f };
                for (int i = 0; i < keys.Length; i++)
                {
                    var chip = new GameObject("Chip" + i, typeof(RectTransform), typeof(Image));
                    var crt = chip.GetComponent<RectTransform>();
                    crt.SetParent(panel, false);
                    crt.anchorMin = new Vector2(0f, 1f); crt.anchorMax = new Vector2(0f, 1f);
                    crt.pivot = new Vector2(0f, 1f);
                    crt.sizeDelta = new Vector2(14f, 14f);
                    crt.anchoredPosition = new Vector2(12f, -34f - i * 22f);
                    chip.GetComponent<Image>().color = ControlMapMode.ColorFor(vals[i]);

                    var label = UIHelpers.CreateText(UIHelpers.L(keys[i]), panel, 12f,
                        UIStyles.TextSecondary, font, 18f, "ChipLabel" + i);
                    if (label != null)
                    {
                        var ltx = label.GetComponent<Text>();
                        // 静态 key ⇒ 组件驱动（同上）
                        if (!UIHelpers.AttachLocalized(ltx, keys[i]) && ltx != null)
                            ltx.text = UIHelpers.L(keys[i]);
                        var lrt = label.GetComponent<RectTransform>();
                        lrt.anchorMin = new Vector2(0f, 1f); lrt.anchorMax = new Vector2(1f, 1f);
                        lrt.pivot = new Vector2(0f, 1f);
                        lrt.offsetMin = new Vector2(34f, -34f - i * 22f - 16f);
                        lrt.offsetMax = new Vector2(-10f, -34f - i * 22f);
                        if (ltx != null) ltx.alignment = TextAnchor.MiddleLeft;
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

        // 【2026-10-19 架构改造】原来的 `Relocalize()`（切语言后 Hide+Show 整块重建图例）
        // **已删除**：标题与三档标签现在都是**静态 key**，已交给原版 `LocalizedText` 组件
        // （见 `Show` 里的 `UIHelpers.AttachLocalized`）⇒ 由游戏切语言流程刷新，
        // 不再需要"重建图例"这种绕路（重建还有副作用：会闪一下、并打断地图模式的交互）。
    }
}

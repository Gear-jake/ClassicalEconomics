using System;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Core.Data;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-10-18 用户要求】控制力地图 —— 把每座城市当前的**控制力**画在地图上。
    ///
    /// 用户原话：「再加个经济重生的控制力地图」。
    ///
    /// 实现要点（先把机制查清再写，不猜 API）：
    ///   · 原版地图图层（`FireLayer`/`WorldLayer`…）都是**场景里预建好的组件**，
    ///     `MapBox._map_layers` 是私有 List，运行时加不进去 ⇒ 我们自己建一层覆盖纹理；
    ///   · 纹理走原版同一套池：`Texture2DStorage.getSprite(MapBox.width, MapBox.height)`
    ///     —— 它每次从池里取**独立**的纹理实例（不会与 `WorldLayer` 抢像素）；
    ///   · 摆放不猜：`World.world.GetComponentInChildren<WorldLayer>()`（**公开类**）
    ///     取到原版世界图层，复制它的 sortingLayer / sortingOrder+1 / transform ⇒
    ///     与地形严丝合缝地贴在同一位置、同一朝向下（全程**不需要反射**）；
    ///   · 像素索引与原地形一致：`World.world.tiles_list`（公开数组）→ `tile.zone.city`
    ///     → `CityEconomy.Of(city).Control` → `pixels[tile.tile_id]`；
    ///   · **不修改任何原版对象**（不碰 world_layer 的像素、不改城市/王国颜色、不打补丁）。
    ///
    /// 性能纪律：只在本层**开启**时刷新，且一年最多一次（`RefreshIfOn` 由年度刷新调用）；
    ///   清像素只清上次画过的下标（`_drawn`），不做整图 26 万次清空。
    ///
    /// 门控：受 `control_enabled` + `econ_rework_enabled` 约束 —— 关掉控制力时拒绝开启并提示，
    ///   因为此时缓存值是默认 1.0，画出来是"全绿假图"。
    /// </summary>
    internal static class ControlMapOverlay
    {
        /// <summary>覆盖层 GameObject 名（便于在层级里辨认；也用于自检日志）。</summary>
        private const string LayerName = "EconomyControlMap";

        /// <summary>低 / 中 / 高 三档色（图例与像素都用同一组，避免"图例与地图不一致"）。</summary>
        internal static readonly Color Low = new Color(0.90f, 0.25f, 0.20f);
        internal static readonly Color Mid = new Color(0.95f, 0.78f, 0.25f);
        internal static readonly Color High = new Color(0.35f, 0.85f, 0.42f);

        /// <summary>覆盖层不透明度：留出地形纹理，避免"整片色块盖住地图"。</summary>
        private const byte Alpha = 165;

        /// <summary>低/中分界与中/高分界（控制力 0.05~1.0）。</summary>
        private const float LowMidCut = 0.45f;
        private const float MidHighCut = 0.75f;

        private static GameObject _root;
        private static SpriteRenderer _sr;
        private static Texture2D _tex;
        private static Color32[] _pixels;
        private static int _texW;
        private static int _texH;
        private static readonly List<int> _drawn = new List<int>(4096);
        private static bool _on;
        private static int _lastYear = int.MinValue;

        private static GameObject _legendRoot;

        /// <summary>覆盖层是否开启（侧栏开关按钮的高亮状态源）。</summary>
        internal static bool IsOn => _on;

        /// <summary>侧栏开关入口。</summary>
        internal static void Toggle() { SetOn(!_on); }

        internal static void SetOn(bool pOn)
        {
            if (pOn && !IsAllowed(out string reason))
            {
                _on = false;
                try { GameHelpers.NotifyLocalized(reason); } catch (Exception) { }
                return;
            }
            _on = pOn;
            // 持久化：点一次就长期生效（重启/读档后自动恢复）
            try { EconomyMod.Services.UiPrefs.ControlMapOn = _on; EconomyMod.Services.UiPrefs.Save(); } catch (Exception) { }
            if (_on)
            {
                Refresh();
                BuildLegend();
            }
            else
            {
                HideLayer();
                DestroyLegend();
            }
            try { Debug.Log("[ClassicalEconomics] 控制力地图: " + (_on ? "已开启" : "已关闭")); } catch (Exception) { }
        }

        /// <summary>门控：控制力没算过就别画（否则画的是默认 1.0 的全绿假图）。</summary>
        private static bool IsAllowed(out string pReasonKey)
        {
            pReasonKey = "controlmap_disabled";
            try
            {
                var cfg = UnrestConfig.Instance;
                if (cfg == null) return true;                 // 配置未就绪：不挡（首帧竞态）
                if (!cfg.EconReworkEnabled) return false;
                if (!cfg.ControlEnabled) return false;
                return true;
            }
            catch (Exception) { return true; }
        }

        /// <summary>
        /// 世界就绪时按偏好恢复：`ui_prefs.json` 里记着"上次是开着的"就自动打开。
        /// 这样玩家点一次就够了，不必每局重新点。
        /// </summary>
        internal static void RestoreFromPrefs()
        {
            try
            {
                EconomyMod.Services.UiPrefs.Load();
                if (EconomyMod.Services.UiPrefs.ControlMapOn) SetOn(true);
            }
            catch (Exception) { }
        }

        /// <summary>年度刷新钩子：只在开启时刷新，且一年最多一次。</summary>
        internal static void RefreshIfOn()
        {
            if (!_on) return;
            int year = 0;
            try { year = EconomyModMain.GetCurrentGameYear(); } catch (Exception) { }
            if (year == _lastYear) return;
            _lastYear = year;
            Refresh();
        }

        /// <summary>按当前控制力重画覆盖层像素。</summary>
        internal static void Refresh()
        {
            if (!EnsureLayer()) return;
            try
            {
                // 只清上次画过的像素（不做整图清空：512×512 是 26 万次赋值，没必要）
                var clear = new Color32(0, 0, 0, 0);
                for (int i = 0; i < _drawn.Count; i++) _pixels[_drawn[i]] = clear;
                _drawn.Clear();

                if (World.world == null) { Apply(); return; }

                // 遍历方式：`MapBox.tiles_list` 是 **internal**（模组编译期访问不到，已核实），
                // 所以走**公开**访问器 `MapBox.GetTile(x, y)` 双层循环 —— 行为等价，且不依赖反射。
                int painted = 0;
                int w = MapBox.width, h = MapBox.height;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                    WorldTile tile;
                    try { tile = World.world.GetTile(x, y); } catch (Exception) { continue; }
                    if (tile == null) continue;
                    TileZone zone;
                    try { zone = tile.zone; } catch (Exception) { continue; }
                    if (zone == null) continue;
                    City city;
                    try { city = zone.city; } catch (Exception) { continue; }
                    if (city == null) continue;

                    float control;
                    try { control = CityEconomy.Of(city).Control; } catch (Exception) { continue; }

                    int idx;
                    try { idx = tile.tile_id; } catch (Exception) { continue; }
                    if (idx < 0 || idx >= _pixels.Length) continue;

                    _pixels[idx] = ColorFor(control);
                    _drawn.Add(idx);
                    painted++;
                    }
                }
                Apply();
                try { Debug.Log("[ClassicalEconomics] 控制力地图已刷新：着色 " + painted + " 格"); } catch (Exception) { }
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图刷新失败: " + e.Message); } catch (Exception) { }
            }
        }

        /// <summary>控制力 → 颜色（低红 / 中黄 / 高绿；与图例同一函数）。</summary>
        internal static Color ColorFor(float pControl)
        {
            float c = pControl;
            if (c < LowMidCut)
            {
                float t = Mathf.InverseLerp(0.05f, LowMidCut, Mathf.Clamp(c, 0.05f, LowMidCut));
                return Color.Lerp(Low, Mid, t);
            }
            float t2 = Mathf.InverseLerp(LowMidCut, MidHighCut, Mathf.Clamp(c, LowMidCut, MidHighCut));
            return Color.Lerp(Mid, High, t2);
        }

        private static Color32 ColorFor(float pControl, bool pOpaque)
        {
            var c = ColorFor(pControl);
            byte a = pOpaque ? (byte)255 : Alpha;
            return new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), a);
        }

        private static void Apply()
        {
            if (_tex == null || _pixels == null) return;
            try
            {
                _tex.SetPixels32(_pixels);
                _tex.Apply(false);
            }
            catch (Exception) { }
        }

        /// <summary>建（或在地图尺寸变化后重建）覆盖层。返回是否可用。</summary>
        private static bool EnsureLayer()
        {
            try
            {
                if (World.world == null) return false;
                if (MapBox.width <= 0 || MapBox.height <= 0) return false;
                if (_root != null && _texW == MapBox.width && _texH == MapBox.height) return true;

                DestroyLayer();

                // 原版世界图层：公开类，直接取组件（不用反射）
                var wl = World.world.GetComponentInChildren<WorldLayer>();
                var wsr = wl != null ? wl.GetComponent<SpriteRenderer>() : null;
                if (wsr == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 控制力地图：找不到原版 WorldLayer，覆盖层未创建");
                    return false;
                }

                var go = new GameObject(LayerName);
                _sr = go.AddComponent<SpriteRenderer>();
                // 自建纹理 + Sprite：原版 `Texture2DStorage.getSprite` 是 **internal**，模组编译期访问不到
                // （已核实），所以按它在游戏内部的同款写法自建（点过滤、pivot(0,0)、PPU=1 ⇒ 1 格 = 1 像素）。
                _tex = new Texture2D(MapBox.width, MapBox.height, TextureFormat.RGBA32, false);
                _tex.filterMode = FilterMode.Point;
                _tex.name = "EconomyControlMapTex";
                _sr.sprite = Sprite.Create(_tex, new Rect(0f, 0f, MapBox.width, MapBox.height), new Vector2(0f, 0f), 1f);
                // 【2026-10-18 修·实机"并没有图层"】原版**地形是 Unity Tilemap**（`TilemapExtended`：
                // `TilemapRenderer.sortingOrder = render_z`），而世界图层只是个背景层 ——
                // 实测按"世界图层 +1"排出来的层整个在地形**之下**（日志显示像素已画 26944 格，但看不见）。
                // 改为**按地形瓦片的实际最大排序 +1**（同一 sorting layer），不再猜：
                //   遍历 MapBox 下所有 TilemapRenderer，取最大 sortingOrder 与它所在 layer。
                string layerName = null;
                int order = int.MinValue;
                try
                {
                    // 用基类 Renderer + 类型名字符串过滤：`TilemapRenderer` 在 UnityEngine.TilemapModule
                    // 程序集里，模组没引用它（引用会报 CS1069）—— 走 Renderer 就不必加编译引用。
                    var maps = World.world.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < maps.Length; i++)
                    {
                        var m = maps[i];
                        if (m == null) continue;
                        if (m.GetType().Name != "TilemapRenderer") continue;   // 只要地形瓦片
                        if (m.sortingOrder > order) { order = m.sortingOrder; layerName = m.sortingLayerName; }
                    }
                }
                catch (Exception) { }
                if (layerName == null || order == int.MinValue)
                {
                    layerName = wsr.sortingLayerName;      // 兜底：退回到世界图层的排序层
                    order = wsr.sortingOrder;
                }
                _sr.sortingLayerName = layerName;
                _sr.sortingOrder = order + 1;              // 压在所有地形瓦片之上
                Debug.Log("[ClassicalEconomics] 控制力地图：排序层=" + layerName + " 顺序=" + (order + 1) +
                          "（地形最大=" + order + "，世界图层=" + wsr.sortingOrder + "）");
                go.transform.SetParent(wsr.transform.parent, false);
                go.transform.position = wsr.transform.position;                          // 不猜摆放：复制原地形图层
                go.transform.rotation = wsr.transform.rotation;
                go.transform.localScale = wsr.transform.localScale;

                _texW = MapBox.width;
                _texH = MapBox.height;
                _pixels = new Color32[_texW * _texH];
                _drawn.Clear();
                _root = go;
                return true;
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图：覆盖层创建失败 " + e.Message); } catch (Exception) { }
                return false;
            }
        }

        private static void HideLayer()
        {
            try { if (_sr != null) _sr.enabled = false; } catch (Exception) { }
        }

        private static void DestroyLayer()
        {
            try
            {
                if (_sr != null && _sr.sprite != null) UnityEngine.Object.Destroy(_sr.sprite);
                if (_tex != null) UnityEngine.Object.Destroy(_tex);   // 自建 ⇒ 自己销毁
            }
            catch (Exception) { }
            try { if (_root != null) UnityEngine.Object.Destroy(_root); } catch (Exception) { }
            _root = null; _sr = null; _tex = null; _pixels = null; _texW = 0; _texH = 0;
            _drawn.Clear();
        }

        /// <summary>世界卸载 / 新地图：整层销毁（不持有旧世界引用）。</summary>
        internal static void Clear()
        {
            _on = false;
            _lastYear = int.MinValue;
            DestroyLayer();
            DestroyLegend();
        }

        // ───────────────────────── 图例（地图开启时才有） ─────────────────────────

        private static GameObject _legendCanvas;

        private static void BuildLegend()
        {
            try
            {
                if (_legendRoot != null) return;
                if (_legendCanvas == null)
                {
                    // 画布配方与侧栏/HUD 一致（UIHelpers.SetupCanvas 收的是已有 Canvas 组件）
                    _legendCanvas = new GameObject("EconomyControlMapLegend", typeof(RectTransform),
                        typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                    UIHelpers.SetupCanvas(_legendCanvas.GetComponent<Canvas>(), 32000f);
                    _legendCanvas.GetComponent<RectTransform>().SetParent(null, false);
                }
                var font = LocalizedTextManager.current_font;
                if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

                var panel = UIHelpers.CreatePanelRoot(_legendCanvas.transform, "ControlMapLegend",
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
                    chip.GetComponent<Image>().color = ColorFor(vals[i]);

                    var label = UIHelpers.CreateText(UIHelpers.L(keys[i]), panel, 12f,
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
                _legendRoot = panel.gameObject;
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图图例创建失败: " + e.Message); } catch (Exception) { }
            }
        }

        private static void DestroyLegend()
        {
            try { if (_legendRoot != null) UnityEngine.Object.Destroy(_legendRoot); } catch (Exception) { }
            _legendRoot = null;
        }
    }
}
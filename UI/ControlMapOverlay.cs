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

        /// <summary>【AW3 配方】项目里专给地图覆盖用的排序层名。</summary>
        private const string OverlayLayerName = "MapOverlay";

        /// <summary>覆盖层在 MapOverlay 层内的顺序：远低于 AW3 标签（899+），只求盖住地形。</summary>
        private static int OverlayOrder = 100;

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
        /// <summary>【2026-10-18 重做】暂存缓冲：每帧先画在这里，只有画出东西才与 `_pixels` 交换并上传。</summary>
        private static Color32[] _scratch;
        private static int _texW;
        private static int _texH;
        private static readonly List<int> _drawn = new List<int>(4096);
        private static readonly List<int> _scratchDrawn = new List<int>(4096);
        private static bool _on;
        private static int _lastYear = int.MinValue;

        private static GameObject _legendRoot;

        /// <summary>覆盖层是否开启（侧栏开关按钮的高亮状态源）。</summary>
        internal static bool IsOn => _on;

        /// <summary>侧栏开关入口。</summary>
        internal static void Toggle() { SetOn(!_on); }

        internal static void SetOn(bool pOn)
        {
            try { Debug.Log("[ClassicalEconomics] 控制力地图 SetOn(" + pOn + ")"); } catch (Exception) { }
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
                try { Debug.Log("[ClassicalEconomics] 控制力地图 Refresh 完成，层=" + (_root != null)); } catch (Exception) { }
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
                Debug.Log("[ClassicalEconomics] 控制力地图恢复：偏好 ControlMapOn=" +
                          EconomyMod.Services.UiPrefs.ControlMapOn + " World=" + (World.world != null) +
                          " 尺寸=" + MapBox.width + "x" + MapBox.height);
                if (EconomyMod.Services.UiPrefs.ControlMapOn) SetOn(true);
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图恢复异常: " + e); } catch (Exception) { }
            }
        }

        /// <summary>
        /// 年度刷新钩子：只在开启时刷新，且一年最多一次。
        /// 【2026-10-18 实机】例外：上一次**一格都没画**（世界刚就绪时 zone→city 链接还没建立，
        /// 或者刚开局还没有城市）⇒ 间隔 ≥2 秒就重试，直到画出东西为止 —— 否则要等到下一年才出图。
        /// 重试只在"确实什么都没画出来"时发生，且有 2 秒下限，不会变成每帧刷新。
        /// </summary>
        internal static void RefreshIfOn()
        {
            if (!_on) return;
            int year = 0;
            try { year = EconomyModMain.GetCurrentGameYear(); } catch (Exception) { }
            if (year == _lastYear)
            {
                if (_lastPainted > 0) return;
                if (_emptyRetries >= MaxEmptyRetries) return;   // 上限：空世界不无限每 2 秒扫全图
                if (Time.unscaledTime - _lastAttemptTime < 2f) return;
            }
            _lastYear = year;
            _lastAttemptTime = Time.unscaledTime;
            Refresh();
        }

        /// <summary>上次刷新实际着色的格数（0 = 世界还没有可画的城市）。</summary>
        private static int _lastPainted = -1;

        /// <summary>"画不出东西"的重试次数上限（约 2 分钟；之后退回一年一次）。</summary>
        private const int MaxEmptyRetries = 60;

        /// <summary>连续画不出东西的次数（画出东西即清零）。</summary>
        private static int _emptyRetries;

        /// <summary>上次尝试刷新的时刻（unscaledTime），用于"画不出来时限速重试"。</summary>
        private static float _lastAttemptTime;

        /// <summary>
        /// 【2026-10-18 重做】按当前控制力重画覆盖层像素 —— **双缓冲 + 成功才提交**。
        ///
        /// 为什么重做：上一版是"先清掉上次画过的像素、再重新画"，而某些帧**画不出任何东西**
        /// （年度结算中 / 新世界还没有城市 / 读档过渡 / zone→city 链接尚未建立），
        /// 于是"清完没画" ⇒ 地图一闪一闪（用户反馈"一会有地图一会没有"）。
        ///
        /// 现在的纪律：
        ///   1. 在**暂存缓冲**上完整画一帧（屏幕上的纹理全程不动）；
        ///   2. 只有 `painted > 0` 才**交换缓冲并整体上传**（原子提交，不会出现半张图）；
        ///   3. `painted == 0` ⇒ **保持上一帧**，绝不清屏（宁可显示旧数据，也不闪）。
        /// </summary>
        internal static void Refresh()
        {
            if (!EnsureLayer()) return;
            try
            {
                int w = MapBox.width, h = MapBox.height;
                if (_pixels == null || _pixels.Length != w * h ||
                    _scratch == null || _scratch.Length != _pixels.Length)
                {
                    // 换地图/尺寸变化：重建缓冲与纹理（旧缓冲作废）
                    RebuildBuffers(w, h);
                    if (!EnsureLayer()) return;
                }
                if (World.world == null) return;   // 【关键】保持上一帧，不清屏

                System.Array.Clear(_scratch, 0, _scratch.Length);
                _scratchDrawn.Clear();

                int seen, withZone, withCity, badIdx;
                string firstErr;
                int painted = PaintTerritory(_scratch, _scratchDrawn,
                    out seen, out withZone, out withCity, out badIdx, out firstErr);

                // 兜底：新世界"世界就绪"那一刻 `TileZone.city` 链接还没建立（实测有 city 的格 = 0）
                // ⇒ 改走**城市中心画圆**（遍历 World.world.cities，完全不依赖 zone 链接）。
                int discPainted = 0, discCities = 0;
                if (withCity == 0)
                {
                    discPainted = PaintCityDiscs(_scratch, _scratchDrawn, out discCities);
                    painted += discPainted;
                }

                if (painted <= 0)
                {
                    // 本帧没有可画的数据 ⇒ 保留上一帧画面（这就是"不闪"的关键）
                    _lastPainted = 0;
                    _emptyRetries++;
                    try
                    {
                        Debug.Log("[ClassicalEconomics] 控制力地图：本帧无可画数据（看到 " + seen +
                                  " 格 / 有 zone " + withZone + " / 有 city " + withCity +
                                  " / 城 " + discCities + "），保持上一帧画面");
                    }
                    catch (Exception) { }
                    return;
                }

                // ── 原子提交 ──
                var old = _pixels; _pixels = _scratch; _scratch = old;
                _drawn.Clear();
                _drawn.AddRange(_scratchDrawn);
                _tex.SetPixels32(_pixels);
                _tex.Apply(false);
                _lastPainted = painted;
                _emptyRetries = 0;
                try
                {
                    Debug.Log("[ClassicalEconomics] 控制力地图已刷新：着色 " + painted + " 格；看到 " + seen +
                              " 格 / 有 zone " + withZone + " / 有 city " + withCity + " / 下标越界 " + badIdx +
                              "；首错=" + (firstErr ?? "无") + "；兜底画圆=" + discPainted + " 格/" + discCities + " 城");
                }
                catch (Exception) { }
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图刷新失败: " + e.Message); } catch (Exception) { }
            }
        }

        /// <summary>把一帧画进给定缓冲（不动屏幕纹理）。返回着色格数。</summary>
        private static int PaintTerritory(Color32[] pBuf, List<int> pDrawn,
            out int pSeen, out int pWithZone, out int pWithCity, out int pBadIdx, out string pFirstErr)
        {
            int painted = 0;
            pSeen = 0; pWithZone = 0; pWithCity = 0; pBadIdx = 0;
            pFirstErr = null;
            // 遍历方式：`MapBox.tiles_list` 是 **internal**（模组编译期访问不到，已核实），
            // 所以走**公开**访问器 `MapBox.GetTile(x, y)` 双层循环 —— 行为等价，且不依赖反射。
            int w = MapBox.width, h = MapBox.height;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    WorldTile tile;
                    try { tile = World.world.GetTile(x, y); }
                    catch (Exception e) { if (pFirstErr == null) pFirstErr = "GetTile:" + e.Message; continue; }
                    if (tile == null) continue;
                    pSeen++;
                    TileZone zone;
                    try { zone = tile.zone; }
                    catch (Exception e) { if (pFirstErr == null) pFirstErr = "zone:" + e.Message; continue; }
                    if (zone == null) continue;
                    pWithZone++;
                    City city;
                    try { city = zone.city; }
                    catch (Exception e) { if (pFirstErr == null) pFirstErr = "city:" + e.Message; continue; }
                    if (city == null) continue;
                    pWithCity++;

                    float control;
                    try { control = CityEconomy.Of(city).Control; }
                    catch (Exception e) { if (pFirstErr == null) pFirstErr = "control:" + e.Message; continue; }

                    int idx;
                    try { idx = tile.tile_id; }
                    catch (Exception e) { if (pFirstErr == null) pFirstErr = "tile_id:" + e.Message; continue; }
                    if (idx < 0 || idx >= pBuf.Length) { pBadIdx++; continue; }

                    pBuf[idx] = ColorFor(control);
                    pDrawn.Add(idx);
                    painted++;
                }
            }
            return painted;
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

        /// <summary>
        /// 【2026-10-18 兜底】按**城市中心画圆**上色，完全不依赖 `TileZone.city` 链接。
        /// 为什么需要：新世界"世界就绪"锚点触发时，zone→city 链接尚未建立（实测有 city 的格 = 0），
        /// 走 zone 路径会画出 0 格（"开关有反应但地图没变化"）。
        /// 半径：`countZones()`（公开）开方 × 1.6，钳在 4~40 —— 大城圈大、小城圈小，读图直觉一致。
        /// 索引：不猜 `WorldTile.x/y`，直接用 `tile_id` 反算（`tiles_list` 就是按 x + y*width 建的）。
        /// </summary>
        private static int PaintCityDiscs(Color32[] pBuf, List<int> pDrawn, out int pCityCount)
        {
            int painted = 0;
            pCityCount = 0;
            try
            {
                var cities = World.world.cities;
                if (cities == null) return 0;
                int w = MapBox.width, h = MapBox.height;
                foreach (City city in cities)
                {
                    if (city == null) continue;
                    WorldTile center = null;
                    try { center = city.getTile(); } catch (Exception) { }
                    if (center == null) continue;
                    pCityCount++;
                    float control;
                    try { control = CityEconomy.Of(city).Control; } catch (Exception) { continue; }
                    Color32 col = ColorFor(control);
                    int zones = 1;
                    try { zones = city.countZones(); } catch (Exception) { }
                    int radius = (int)Mathf.Clamp(Mathf.Sqrt(zones) * 1.6f, 4f, 40f);
                    int centerIdx;
                    try { centerIdx = center.tile_id; } catch (Exception) { continue; }
                    int cx = centerIdx % w, cy = centerIdx / w;
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        int yy = cy + dy;
                        if (yy < 0 || yy >= h) continue;
                        for (int dx = -radius; dx <= radius; dx++)
                        {
                            if (dx * dx + dy * dy > radius * radius) continue;
                            int xx = cx + dx;
                            if (xx < 0 || xx >= w) continue;
                            int idx = yy * w + xx;
                            if (idx < 0 || idx >= pBuf.Length) continue;
                            if (pBuf[idx].a == 0) pDrawn.Add(idx);   // 同一格只记一次
                            pBuf[idx] = col;
                            painted++;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图兜底画圆失败: " + e.Message); } catch (Exception) { }
            }
            return painted;
        }

        private static Color32 ColorFor(float pControl, bool pOpaque)
        {
            var c = ColorFor(pControl);
            byte a = pOpaque ? (byte)255 : Alpha;
            return new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), a);
        }

        /// <summary>建（或在地图尺寸变化后重建）覆盖层。返回是否可用。</summary>
        /// <summary>
        /// 【2026-10-18 重做】重建像素缓冲（换地图/尺寸变化时调用）。
        /// 两个缓冲同尺寸：`_pixels` 是当前显示内容，`_scratch` 是下一帧的暂存区。
        /// </summary>
        private static void RebuildBuffers(int pW, int pH)
        {
            _texW = pW;
            _texH = pH;
            _pixels = new Color32[pW * pH];
            _scratch = new Color32[pW * pH];
            _drawn.Clear();
            _scratchDrawn.Clear();
            _lastPainted = -1;
            _emptyRetries = 0;
        }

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
                // 【2026-10-18 第二次修·学习 AW3 的做法】AW3（AncientWarfare3.0）的地图模式标签层
                // （Code/core/policy/HierarchicalVassalMapModeLabelLayer.cs）给出两条关键配方：
                //   ① 根节点挂到 `World.world.transform`（不是世界图层的父级），位置走世界坐标；
                //   ② 排序层用项目里**专为地图覆盖**准备的那一层：`SortingLayer.NameToID("MapOverlay")`
                //      （AW3 的城市标签就在这层，顺序 899/900/901）。
                // 第一次修（按地形瓦片最大排序 +1）虽然数值上压过了地形，但仍看不到 —— 说明"同一
                // sorting layer 内比大小"不足以跨层取胜，必须换到 MapOverlay 这一层。
                int layerId = SortingLayer.NameToID(OverlayLayerName);
                if (layerId == 0 && wsr != null)
                {
                    // 兜底：项目里没有 MapOverlay 时，退回地形瓦片所在层并压到最大之上
                    int maxOrder = int.MinValue;
                    try
                    {
                        var maps = World.world.GetComponentsInChildren<Renderer>(true);
                        for (int i = 0; i < maps.Length; i++)
                        {
                            var m = maps[i];
                            if (m == null || m.GetType().Name != "TilemapRenderer") continue;
                            if (m.sortingOrder > maxOrder) { maxOrder = m.sortingOrder; layerId = m.sortingLayerID; }
                        }
                    }
                    catch (Exception) { }
                    if (maxOrder != int.MinValue) OverlayOrder = maxOrder + 1;
                }
                _sr.sortingLayerID = layerId;
                _sr.sortingOrder = OverlayOrder;
                LogSortingLayers(layerId, wsr);
                // 【AW3 配方】挂到 World.world（MapBox）下，位置用局部坐标 —— 与"复制世界图层世界坐标"
                // 等价，但和 AW3 一致，避免父级链上还有缩放/旋转时出偏差。
                go.transform.SetParent(World.world.transform, false);
                go.transform.localPosition = wsr.transform.localPosition;
                go.transform.localRotation = wsr.transform.localRotation;
                go.transform.localScale = wsr.transform.localScale;

                RebuildBuffers(MapBox.width, MapBox.height);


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

        /// <summary>把项目里的排序层清单打一次日志（排查"看不见"时最有用的一手信息）。</summary>
        private static void LogSortingLayers(int pChosenId, SpriteRenderer pWorld)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                var layers = SortingLayer.layers;
                for (int i = 0; i < layers.Length; i++)
                    sb.Append(layers[i].name).Append('=').Append(layers[i].id).Append(' ');
                Debug.Log("[ClassicalEconomics] 控制力地图：排序层=MapOverlay(" + pChosenId + ") 顺序=" + OverlayOrder +
                          "；世界图层=" + (pWorld != null ? pWorld.sortingLayerName + "/" + pWorld.sortingOrder : "?") +
                          "；项目排序层清单: " + sb);
            }
            catch (Exception) { }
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
            _root = null; _sr = null; _tex = null; _pixels = null; _scratch = null; _texW = 0; _texH = 0;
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

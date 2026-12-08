using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Map
{
    /// <summary>
    /// 地图铭牌（国家 / 联盟 / 城市）—— 2026-11-19 重写版。
    ///
    /// 设计要点（都是踩过坑的结论）：
    ///  1. **字距靠实测**：初始化时用一串探针字符量出「当前字体在缩放 1.0 时单字前进量」，
    ///     之后 spacing = 实测前进量 × 字号。任何「字号×固定系数」的估算都会在换字体/放大字号后压字。
    ///  2. **标签避让用矩形**：包围盒直接取主 TextMesh 的 Renderer.bounds（真实渲染尺寸），
    ///     圆形半径盖不住长条文字。
    ///  3. **每块领土一个名字**：王国/联盟按岛屿分组，各自算中心与方向（飞地不会挤在一起）。
    ///  4. **短名横排**：≤3 字或领地很扁时横排不旋转；长名沿领地主方向做二次贝塞尔弧形排布。
    ///  5. 字号由**模组设置**控制：hoi4_label_scale / hoi4_label_city_scale。
    /// </summary>
    internal static class Hoi4Labels
    {
        private const float MinCityScale = 1.15f;   // 【2026-11-20】城名字号下限：玩家要看得清
        private const float MinCityPixels = 14f;
        private const float MaxCityScale = 10f;

        private sealed class Glyph
        {
            internal GameObject Root;
            internal TextMesh Main;
            internal TextMesh[] Outline;
        }

        private sealed class Label
        {
            internal GameObject Holder;
            internal readonly List<Glyph> Glyphs = new List<Glyph>();
            internal Item LastItem;
            internal bool LastSimple;
            internal float LastScale;
            internal int LastPixelBucket;
            internal List<Bounds> TerritoryBounds;
        }

        private sealed class Item
        {
            internal string Key;
            internal string Text;
            internal Color Color;
            internal Kingdom Territory;
            internal bool IsCity;
            internal bool HasTerritoryExtent;
            internal Vector2 TerritoryMin, TerritoryMax;
            internal int TerritorySampleCount;
            internal double TerritorySumX, TerritorySumY, TerritorySumXX, TerritorySumYY, TerritorySumXY;
            internal readonly List<Vector2> Points = new List<Vector2>(32);
        }

        // ===== 状态 =====
        private static readonly Dictionary<string, Label> _labels = new Dictionary<string, Label>(128);
        private static readonly List<Vector4> _rects = new List<Vector4>(128);   // 已放置：cx, cy, halfW, halfH
        private static readonly List<float> _glyphW = new List<float>(32);
        private static readonly List<KeyValuePair<int, City>> _citySort = new List<KeyValuePair<int, City>>(256);
        private static Transform _holder;
        private static Font _font;
        private static int _topLayer;
        private static float _nextPoll;
        private static string _lastSig = "";
        private static float _nextFullRefresh;
        private static object _labelWorld;
        private static readonly HashSet<string> _drawnKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<string> _staleKeys = new List<string>();
        private static bool _ready;
        private static List<Item> _pendingItems;
        private static int _pendingIndex;
        private static float _pendingScale;
        private static string _pendingMode;
        private static int _layoutFrame = -1;
        private const int LabelsPerFrame = 4;
        private static readonly long LayoutBudget = Math.Max(1L, System.Diagnostics.Stopwatch.Frequency / 500L);

        /// <summary>实测「缩放 1.0 时单字前进量」（世界单位）。探针字符用中文字形，避免拉丁字宽偏小。</summary>
        private static float _advance = 0.5f;

        // ===== 对外 API（其他模块已在用，签名保持不变）=====
        internal static bool Enabled
        {
            get
            {
                // 【2026-12-08】钢铁图志（Steel Atlas）自带 HOI4 风格浮动国名 ⇒ 我们让位，避免两套国名叠字
                if (Core.Compat.ModFlags.SteelAtlas) return false;
                try { var c = Models.UnrestConfig.Instance; return c == null || c.Hoi4LabelsEnabled; }
                catch (Exception) { return true; }
            }
        }

        internal static float ScaleOf()
        {
            float v = 1f;
            try { var c = Models.UnrestConfig.Instance; if (c != null && c.Hoi4LabelScale > 0f) v = c.Hoi4LabelScale; } catch (Exception) { }
            return Mathf.Clamp(v, 0.5f, 8f);   // 【2026-11-19】用户会设到 5 倍，别钳在 3
        }

        internal static float CityScale
        {
            get
            {
                float v = 0.42f;
                try { var c = Models.UnrestConfig.Instance; if (c != null && c.Hoi4LabelCityScale > 0f) v = c.Hoi4LabelCityScale; } catch (Exception) { }
                return Mathf.Clamp(v, 0.2f, 4f);
            }
        }

        internal static string ScaleText { get { return ScaleOf().ToString("F1") + "×"; } }

        internal static string FontName
        {
            get { return _font != null ? _font.name : "默认"; }
        }

        internal static void ApplyScales()
        {
            Reset();
            _ready = false;
            Init();
            Core.RuntimeLog.Log("铭牌：字号 " + ScaleText + " / 城市 " + CityScale.ToString("F2") + "×");
        }

        internal static void CycleFont()
        {
            try
            {
                var c = Models.UnrestConfig.Instance;
                if (c == null) return;
                var fonts = new List<Font>();
                _fontList(fonts, out var fontsOut, out var namesOut);
                if (fontsOut.Count == 0) return;
                fonts = fontsOut;
                c.Hoi4LabelFontIndex = (Mathf.Clamp(c.Hoi4LabelFontIndex, 0, fonts.Count - 1) + 1) % fonts.Count;
                Reset(); _ready = false; Init();
                Core.RuntimeLog.Log("铭牌字体 → " + FontName);
            }
            catch (Exception) { }
        }

        internal static bool SuppressVanillaNameplates
        {
            get
            {
                try
                {
                    if (!Enabled) return false;
                    string m = CurrentMode();
                    return m == "kingdom" || m == "city" || m == "alliance";
                }
                catch (Exception) { return false; }
            }
        }

        internal static string CurrentMode()
        {
            try
            {
                var currentWorld = World.world;
                if (currentWorld == null || !Zones.showMapBorders()) return "other";
                // 和原版底图使用同一选择结果，包含工具强制图层的优先级。
                var asset = currentWorld.getCachedMapMetaAsset();
                if (asset == null) return "other";
                if (asset.map_mode == MetaType.Alliance) return "alliance";
                if (asset.map_mode == MetaType.City) return "city";
                if (asset.map_mode == MetaType.Kingdom) return "kingdom";
            }
            catch (Exception) { }
            return "other";
        }

        // ===== 主体 =====
        internal static void Poll()
        {
            try
            {
                if (_pendingItems != null)
                {
                    if (CanContinueLayout())
                    {
                        DrainTimedLayout();
                        return;
                    }
                    CancelLayout();
                    if (_holder != null) SetActive(_holder.gameObject, false);
                    _lastSig = "";
                    _nextPoll = 0f;
                }
                if (Time.unscaledTime < _nextPoll) return;
                _nextPoll = Time.unscaledTime + 0.35f;
                var currentWorld = World.world?.map_stats;
                if (!ReferenceEquals(_labelWorld, currentWorld))
                {
                    Reset();
                    _labelWorld = currentWorld;
                }
                if (currentWorld == null || SmoothLoader.isLoading() || !Enabled || Compat.FirstPersonProbe.InFirstPersonMode())
                {
                    HideAll();
                    _lastSig = "";
                    return;
                }
                if (!_ready) Init();
                if (_holder == null) return;

                string mode = CurrentMode();
                if (!_holder.gameObject.activeSelf) _lastSig = "";
                SetActive(_holder.gameObject, true);
                bool zoomedIn = mode == "kingdom" && KingdomZoomedIn();
                string sig = mode + "|" + Signature(zoomedIn);
                if (mode == "city") sig += "|" + CityPixelScaleBucket();
                // 改名、易主和飞地变化可能不改变实体数量；即使镜头不动也定期对账。
                if (sig == _lastSig && Time.unscaledTime < _nextFullRefresh) return;
                _drawnKeys.Clear();
                _rects.Clear();
                // 【2026-11-20 用户要求】我们显示铭牌时**关闭原版铭牌**，避免两套名字互相叠压。
                // 做法照 HOI4 Country Names：直接把玩家配置里的 map_names 置 false 并保存一次。
                try
                {
                    if (PlayerConfig.optionBoolEnabled("map_names"))
                    {
                        PlayerConfig.setOptionBool("map_names", false);
                        PlayerConfig.saveData();
                    }
                }
                catch (Exception) { }
                // 【2026-11-20 照原版】王国图层拉近到生物级别时收起国名；显式选择联盟图层时仍显示联盟名。
                _pendingMode = mode;
                if (mode == "kingdom" && !zoomedIn) GatherTimed("KingdomLabelsGather", SyncKingdoms);
                else if (mode == "alliance") GatherTimed("AllianceLabelsGather", SyncAlliances);
                else if (mode == "city") GatherTimed("CityLabelsGather", SyncCities);
                else
                {
                    HideAll();
                    _lastSig = sig;
                    _nextFullRefresh = Time.unscaledTime + 2f;
                    return;
                }
                // 采集与字形工作分开，不叠在同一帧。
                _lastSig = sig;
                _nextFullRefresh = Time.unscaledTime + 2f;
            }
            catch (Exception)
            {
                CancelLayout();
                if (_holder != null) SetActive(_holder.gameObject, false);
                _lastSig = "";
            }
        }

        private static bool KingdomZoomedIn() => MoveCamera.instance?.main_camera != null &&
            MoveCamera.instance.main_camera.orthographicSize <= 18f;

        private static int CityPixelScaleBucket()
        {
            var camera = MoveCamera.instance?.main_camera;
            if (camera == null || !camera.orthographic || camera.pixelHeight <= 0 || camera.orthographicSize <= 0f)
                return int.MinValue;
            float unitsPerPixel = 2f * camera.orthographicSize / camera.pixelHeight;
            return Mathf.CeilToInt(8f * Mathf.Log(unitsPerPixel, 2f));
        }

        private static string Signature(bool zoomedIn)
        {
            try
            {
                int k = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list.Count : 0;
                int c = World.world != null && World.world.cities != null ? World.world.cities.list.Count : 0;
                // Layout uses world coordinates. Camera motion changes visibility only at the kingdom zoom threshold.
                return k + "/" + c + "/" + zoomedIn + "/" + Core.PerfSwitches.On("label_simple", false) +
                    "/" + PlayerConfig.optionBoolEnabled("map_modes_nameplates");
            }
            catch (Exception) { return "0"; }
        }

        // ---------- 国家层 ----------

        /// <summary>【2026-11-20 学原版】名字有两种显示模式，跟随原版开关 map_modes_nameplates：
        ///   true  = 全名（原样显示，如「邬国」「轸国渤海国条约」）；
        ///   false = 简化名（去掉末尾的国/王国/帝国/联邦等后缀，只留核心词）。</summary>
        internal static string DisplayName(string full)
        {
            if (string.IsNullOrEmpty(full)) return full;
            bool fullMode = true;
            try { fullMode = PlayerConfig.optionBoolEnabled("map_modes_nameplates"); } catch (Exception) { }
            if (fullMode) return full;
            string[] tails = { "王国", "帝国", "联邦", "共和国", "大公国", "公国", "汗国", "盟约", "条约", "联盟" };
            for (int i = 0; i < tails.Length; i++)
                if (full.EndsWith(tails[i]) && full.Length > tails[i].Length + 1) return full.Substring(0, full.Length - tails[i].Length);
            if (full.EndsWith("国") && full.Length > 2) return full.Substring(0, full.Length - 1);
            return full;
        }

        private static void SyncKingdoms()
        {
            var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
            if (list == null) return;
            var items = new List<Item>(64);
            for (int i = 0; i < list.Count; i++)
            {
                var k = list[i];
                if (k == null || k.data == null || k.isRekt()) continue;
                // 【2026-11-20 外交大修兼容】附庸国不显示名字，避免压住宗主国
                try { if (Compat.VassalProbe.IsVassal(k)) continue; } catch (Exception) { }
                string name = SafeName(k);
                if (string.IsNullOrEmpty(name)) continue;
                CollectClusters(items, "K" + k.id, DisplayName(name), SafeColor(k), k.cities, k);
            }
            DrawItems(items, 1f);
        }

        // ---------- 联盟层（联盟名 + 未结盟国名）----------
        private static void SyncAlliances()
        {
            var items = new List<Item>(64);
            var kingdoms = World.world?.kingdoms?.list;
            if (kingdoms == null) return;
            var memberCities = new Dictionary<Alliance, List<City>>();
            foreach (var kingdom in kingdoms)
            {
                if (kingdom?.data == null || kingdom.isRekt()) continue;
                var alliance = kingdom.getAlliance();
                if (alliance?.data != null && !alliance.isRekt())
                {
                    if (!memberCities.TryGetValue(alliance, out var cities))
                        memberCities.Add(alliance, cities = new List<City>());
                    if (kingdom.cities != null)
                        foreach (var city in kingdom.cities)
                            if (city?.data != null && !city.isRekt() && city.kingdom == kingdom) cities.Add(city);
                    continue;
                }
                string name = SafeName(kingdom);
                if (!string.IsNullOrEmpty(name))
                    CollectClusters(items, "A:kingdom:" + kingdom.id, name, SafeColor(kingdom), kingdom.cities, kingdom);
            }
            foreach (var pair in memberCities)
            {
                var alliance = pair.Key;
                string name = alliance.name;
                if (!string.IsNullOrEmpty(name))
                    CollectClusters(items, "A:alliance:" + alliance.id, name, SafeColor(alliance), pair.Value);
            }
            DrawItems(items, 1f);
        }

        /// <summary>把一个实体的城市按岛屿分成若干簇，每簇一条标签（各算中心与方向）。</summary>
        /// <summary>照 HOI4 的做法：把实体所有城市坐标做 BFS 连通聚类（阈值 18 格），
        /// 每一簇一张标签。比「按岛屿分组」更准：同一岛上被切断的飞地也会分开。</summary>
        /// <summary>
        /// 【2026-11-20 修「同一个国家名字重复出现」】按**领土连通性**分簇，而不是按城市中心距离：
        /// 原来用 BFS(18 格) 判连通，但城市间距常大于 18 格 ⇒ 同一块国土被拆成很多簇 ⇒ 名字重复十几遍。
        /// 正确做法：两个城市只要「有一对相邻 zone」就算连通（真正的领土相连）。
        /// </summary>
        private static void CollectClusters(List<Item> items, string prefix, string text, Color color, List<City> cities, Kingdom territory = null)
        {
            if (cities == null || cities.Count == 0) return;
            int n = cities.Count;
            var pts = new Vector2[n];
            var valid = new bool[n];
            var zoneToCity = new Dictionary<int, int>(1024);
            for (int i = 0; i < n; i++)
            {
                var c = cities[i];
                var t = c != null ? c.getTile() : null;
                if (t == null) continue;
                pts[i] = new Vector2(t.posV3.x, t.posV3.y);
                valid[i] = true;
                if (c.zones == null) continue;
                for (int z = 0; z < c.zones.Count; z++)
                {
                    var zn = c.zones[z];
                    if (zn != null) zoneToCity[zn.id] = i;
                }
            }

            // 城市邻接表：靠 zone 相邻建立
            var adj = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                if (!valid[i]) continue;
                var set = new HashSet<int>();
                var c = cities[i];
                if (c.zones != null)
                    for (int z = 0; z < c.zones.Count; z++)
                    {
                        var zn = c.zones[z];
                        if (zn == null || zn.neighbours_all == null) continue;
                        for (int k = 0; k < zn.neighbours_all.Length; k++)
                        {
                            var nb = zn.neighbours_all[k];
                            if (nb == null) continue;
                            int other;
                            if (zoneToCity.TryGetValue(nb.id, out other) && other != i && valid[other]) set.Add(other);
                        }
                    }
                adj[i] = new List<int>(set);
            }

            var visited = new bool[n];
            int clusterIndex = 0;
            for (int i = 0; i < n; i++)
            {
                if (!valid[i] || visited[i]) continue;
                var item = new Item { Key = prefix + "#" + (clusterIndex++), Text = text, Color = color, Territory = territory };
                var queue = new Queue<int>();
                queue.Enqueue(i); visited[i] = true;
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    item.Points.Add(pts[cur]);
                    if (territory != null && cities[cur].zones != null)
                        foreach (var zone in cities[cur].zones)
                        {
                            var tile = zone?.centerTile;
                            if (tile == null || zone.city?.kingdom != territory || zone.tiles_with_ground == 0) continue;
                            var point = new Vector2(tile.posV3.x, tile.posV3.y);
                            int landTiles = zone.tiles_with_ground;
                            item.TerritorySampleCount += landTiles;
                            item.TerritorySumX += point.x * (double)landTiles;
                            item.TerritorySumY += point.y * (double)landTiles;
                            item.TerritorySumXX += (double)point.x * point.x * landTiles;
                            item.TerritorySumYY += (double)point.y * point.y * landTiles;
                            item.TerritorySumXY += (double)point.x * point.y * landTiles;
                            item.TerritoryMin = item.HasTerritoryExtent ? Vector2.Min(item.TerritoryMin, point) : point;
                            item.TerritoryMax = item.HasTerritoryExtent ? Vector2.Max(item.TerritoryMax, point) : point;
                            item.HasTerritoryExtent = true;
                        }
                    var list = adj[cur];
                    if (list == null) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int nx = list[k];
                        if (visited[nx]) continue;
                        visited[nx] = true; queue.Enqueue(nx);
                    }
                }
                items.Add(item);
            }
        }

        // ---------- 城市层 ----------
        private static void SyncCities()
        {
            var list = World.world != null && World.world.cities != null ? World.world.cities.list : null;
            if (list == null) return;
            _citySort.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null || c.data == null || c.isRekt()) continue;
                int pop = 0;
                try { pop = c.getPopulationPeople(); } catch (Exception) { }
                _citySort.Add(new KeyValuePair<int, City>(pop, c));
            }
            _citySort.Sort((a, b) => b.Key.CompareTo(a.Key));
            int limit = _citySort.Count;   // 所有城池都显示
            var items = new List<Item>(limit);
            for (int i = 0; i < limit; i++)
            {
                var c = _citySort[i].Value;
                var t = c != null ? c.getTile() : null;
                if (t == null) continue;
                string name = null;
                try { name = c.name; } catch (Exception) { }
                if (string.IsNullOrEmpty(name)) continue;
                var item = new Item { Key = "C" + c.data.id, Text = name, Color = SafeColor(c), IsCity = true };
                item.Points.Add(new Vector2(t.posV3.x, t.posV3.y + 1.1f));
                try
                {
                    if (c.zones != null)
                        for (int z = 0; z < c.zones.Count && item.Points.Count < 40; z++)
                        {
                            var zn = c.zones[z];
                            if (zn == null || zn.tiles == null) continue;
                            foreach (var t2 in zn.tiles) { if (t2 == null) continue; item.Points.Add(new Vector2(t2.posV3.x, t2.posV3.y)); if (item.Points.Count >= 40) break; }
                        }
                }
                catch (Exception) { }
                items.Add(item);
            }
            DrawItems(items, CityScale);
        }

        // ---------- 统一绘制 ----------
        private static void DrawItems(List<Item> items, float scaleMul)
        {
            items.Sort((a, b) => b.Points.Count.CompareTo(a.Points.Count));
            _pendingItems = items;
            _pendingIndex = 0;
            _pendingScale = scaleMul;
            HideOtherModes(_pendingMode);
        }

        private static void HideOtherModes(string mode)
        {
            if (mode != "kingdom") HidePrefix("K");
            if (mode != "alliance") HidePrefix("A");
            if (mode != "city") HidePrefix("C");
        }

        private static bool CanContinueLayout()
        {
            if (!ReferenceEquals(_labelWorld, World.world?.map_stats) || SmoothLoader.isLoading() ||
                !Enabled || CurrentMode() != _pendingMode || Compat.FirstPersonProbe.InFirstPersonMode()) return false;
            return _pendingMode != "kingdom" || !KingdomZoomedIn();
        }

        private static void GatherTimed(string section, Action gather)
        {
            long stamp = PerfSections.Begin();
            try { gather(); }
            finally { PerfSections.End(section, stamp); }
        }

        private static void DrainTimedLayout()
        {
            long stamp = PerfSections.Begin();
            try { DrainLayout(); }
            finally { PerfSections.End("LabelsLayout", stamp); }
        }

        private static int _reusedLayouts;
        private static int _rebuiltLayouts;
        private static float _nextReuseLog;

        private static void DrainLayout()
        {
            if (_layoutFrame == Time.frameCount) return;
            _layoutFrame = Time.frameCount;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            int processed = 0;
            while (_pendingIndex < _pendingItems.Count && processed < LabelsPerFrame)
            {
                DrawItem(_pendingItems[_pendingIndex++], _pendingScale);
                processed++;
                if (System.Diagnostics.Stopwatch.GetTimestamp() - start >= LayoutBudget) break;
            }
            if (_pendingIndex < _pendingItems.Count) return;
            PruneStaleLabels(_pendingMode == "kingdom" ? "K" : _pendingMode == "alliance" ? "A" : "C");
            if (Core.PerfSwitches.On("fpslog", false) && _reusedLayouts > 0 && Time.unscaledTime >= _nextReuseLog)
            {
                Core.RuntimeLog.Log($"性能·铭牌复用：图层={_pendingMode} 复用={_reusedLayouts} 重排={_rebuiltLayouts}");
                _nextReuseLog = Time.unscaledTime + 10f;
                _reusedLayouts = _rebuiltLayouts = 0;
            }
            CancelLayout();
        }

        private static void DrawItem(Item item, float scaleMul)
        {
            if (item.Points.Count == 0) return;
            bool simple = Core.PerfSwitches.On("label_simple", false);
            float scale = scaleMul * ScaleOf();
            int pixelBucket = item.IsCity ? CityPixelScaleBucket() : int.MinValue;
            _drawnKeys.Add(item.Key);
            if (_labels.TryGetValue(item.Key, out var label) && CanReuseLayout(label, item, simple, scale, pixelBucket))
            {
                _reusedLayouts++;
                SetActive(label.Holder, true);
                return;
            }

            _rebuiltLayouts++;
            label = Ensure(item.Key, item.Text.Length);
            if (label == null) return;
            label.LastItem = null;
            label.TerritoryBounds?.Clear();
            // 【2026-12-02】放不下就逐级缩小重排（原来是一次不成直接隐藏）。
            // 大图国名放大后偶尔会压到边境，这样能退到一个刚好放得下的字号，而不是整块消失。
            bool fits = false;
            Vector4 rect = default(Vector4);
            float tryMul = scaleMul;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                fits = Lay(label, item, tryMul, out rect) &&
                       (item.Territory == null || FitKingdomLabel(label, item, ref rect));
                if (fits) break;
                tryMul *= 0.75f;
            }
            if (fits)
            {
                label.LastItem = item;
                label.LastSimple = simple;
                label.LastScale = scale;
                label.LastPixelBucket = pixelBucket;
            }
            SetActive(label.Holder, fits);
        }

        private static bool CanReuseLayout(Label label, Item item, bool simple, float scale, int pixelBucket)
        {
            var last = label.LastItem;
            if (last == null || last.IsCity != item.IsCity || last.Territory != item.Territory ||
                last.Text != item.Text || !last.Color.Equals(item.Color) || label.LastSimple != simple ||
                last.HasTerritoryExtent != item.HasTerritoryExtent || !last.TerritoryMin.Equals(item.TerritoryMin) ||
                !last.TerritoryMax.Equals(item.TerritoryMax) || last.TerritorySampleCount != item.TerritorySampleCount ||
                last.TerritorySumX != item.TerritorySumX || last.TerritorySumY != item.TerritorySumY ||
                last.TerritorySumXX != item.TerritorySumXX || last.TerritorySumYY != item.TerritorySumYY ||
                last.TerritorySumXY != item.TerritorySumXY ||
                label.LastScale != scale || label.LastPixelBucket != pixelBucket || last.Points.Count != item.Points.Count)
                return false;
            for (int i = 0; i < item.Points.Count; i++)
                if (!last.Points[i].Equals(item.Points[i])) return false;
            if (item.Territory == null) return true;

            // Ownership and terrain may change without moving any city center.
            var world = World.world;
            var bounds = label.TerritoryBounds;
            if (world?.tiles_map == null || bounds == null || bounds.Count == 0) return false;
            int checksLeft = 8192;
            foreach (var glyph in bounds)
                if (!BoundsInsideKingdom(world, item.Territory, glyph.min, glyph.max, ref checksLeft)) return false;
            return true;
        }

        private static void CancelLayout()
        {
            _pendingItems = null;
            _pendingIndex = 0;
        }

        /// <summary>
        /// 照 HOI4 Country Names 的 ApplyCurvedTransform 逐行移植：
        /// 点集（领土地格）→ PCA 主方向 → 二次贝塞尔弧 → 按弧长均分排字，
        /// 字号 = (字距 × 0.72 / 1.55) × 用户倍率，钳在 [0.10, 2.5]（城市可用更大上限）。
        /// 不做矩形避让、不做缩小躲闪 —— 字跟着自己的形状走，天然待在自己境内。
        /// </summary>
        private static bool Lay(Label label, Item item, float scaleMul, out Vector4 rect)
        {
            rect = default(Vector4);
            var pts = item.Points;
            int len = Mathf.Min(item.Text.Length, label.Glyphs.Count);
            if (len <= 0 || pts.Count == 0) return false;

            Vector2 center = Vector2.zero;
            float xx = 0, yy = 0, xy = 0;
            if (item.HasTerritoryExtent && item.TerritorySampleCount > 0)
            {
                // Center and principal direction follow the connected land component, not city anchors.
                double count = item.TerritorySampleCount;
                double meanX = item.TerritorySumX / count, meanY = item.TerritorySumY / count;
                center = new Vector2((float)meanX, (float)meanY);
                xx = (float)Math.Max(0d, item.TerritorySumXX - item.TerritorySumX * meanX);
                yy = (float)Math.Max(0d, item.TerritorySumYY - item.TerritorySumY * meanY);
                xy = (float)(item.TerritorySumXY - item.TerritorySumX * meanY);
            }
            else
            {
                for (int i = 0; i < pts.Count; i++) center += pts[i];
                center /= pts.Count;
                for (int i = 0; i < pts.Count; i++)
                {
                    float dx = pts[i].x - center.x, dy = pts[i].y - center.y;
                    xx += dx * dx; yy += dy * dy; xy += dx * dy;
                }
            }
            float rad = 0.5f * Mathf.Atan2(2f * xy, xx - yy);
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            if (dir.x < 0f) dir = -dir;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            float minP = float.MaxValue, maxP = float.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                float pr = Vector2.Dot(pts[i] - center, dir);
                if (pr < minP) minP = pr;
                if (pr > maxP) maxP = pr;
            }
            float span = Mathf.Max(4f, maxP - minP);
            // 【2026-12-02 · 大图国名过小】原来 here 是「按字数封顶」：短名最多只能占到 len*16，
            // 于是「赵」「夏」这种 1~2 字国名在大领土上也只给到几十像素的跨度，字号被死死压小。
            // 改为：要么按字数给的跨度，要么领土跨度的 85%，取大者（真正的越界由 FitKingdomLabel 逐字验收）。
            float maxSpanForShort = Mathf.Max(len * 16f, span * 0.85f);
            float effectiveSpan = Mathf.Min(span, maxSpanForShort);
            // 固定上限也放宽：原来 10/12 是「小地图」时代的值，大地图上等同于不给放大。
            float maxScale = scaleMul < 1f ? 24f : 30f;
            if (item.HasTerritoryExtent)
            {
                // Native zones are eight tiles wide. Project the component extent onto the reading axis.
                if (Mathf.Abs(dir.y) > Mathf.Abs(dir.x)) dir = new Vector2(dir.y, -dir.x);
                if (dir.x < 0f) dir = -dir;
                perp = new Vector2(-dir.y, dir.x);
                Vector2 extent = item.TerritoryMax - item.TerritoryMin + new Vector2(8f, 8f);
                effectiveSpan = Mathf.Abs(dir.x) * extent.x + Mathf.Abs(dir.y) * extent.y;
                // Candidate height hint, not a substitute for checking glyphs against the actual land.
                maxScale = Mathf.Min(effectiveSpan, Mathf.Min(extent.x, extent.y) * 0.92f) / Mathf.Max(.12f, _advance);   // 0.8 → 0.92：短边能用的比例放宽
            }

            float midPerpSum = 0f; int midCount = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                float pr = Vector2.Dot(pts[i] - center, dir);
                if (Mathf.Abs(pr) < span * 0.25f) { midPerpSum += Vector2.Dot(pts[i] - center, perp); midCount++; }
            }
            float rawBend = midCount > 0 ? (midPerpSum / midCount) * 1.1f : 0f;
            float bend = Mathf.Clamp(rawBend, -effectiveSpan * 0.25f, effectiveSpan * 0.25f);

            float halfText = effectiveSpan * 0.40f;
            Vector2 p0 = center - dir * halfText - perp * (bend * 0.3f);
            Vector2 p2 = center + dir * halfText - perp * (bend * 0.3f);
            Vector2 p1 = center + perp * bend;

            float curveLen = Vector2.Distance(p0, p1) * 0.5f + Vector2.Distance(p1, p2) * 0.5f + Vector2.Distance(p0, p2) * 0.5f;
            float slotPerChar = len > 1 ? curveLen / (len - 1) : curveLen * 0.6f;
            float userScaleMult = scaleMul * ScaleOf();
            float sc = Mathf.Clamp((slotPerChar * 0.72f) / 1.55f * userScaleMult, 0.10f, maxScale);   // 上限放宽，倍率说了算

            // 【用户口径】国名与城市名一律**横排正立**（从左到右读），不再跟着弧线旋转；
            // 位置仍以领土中心为基准，字距仍用 HOI4 的 slotPerChar 公式推导，所以不会互相压字。
            // 【2026-11-20 学帝盒】「简化铭牌」模式：整串字用一个 TextMesh 直接画（不逐字弧形），
            // 帝盒用一个神威开关切换（SIMPLE_NAMEPLATE_SWITCH），我们对应 perf.txt 的 label_simple=1。
            if (Core.PerfSwitches.On("label_simple", false))
            {
                float fitW = Mathf.Max(2f, effectiveSpan * 0.92f);
                float sSc = Mathf.Max(MinCityScale, Mathf.Clamp(fitW / Mathf.Max(1f, item.Text.Length) * 1.15f, 0.25f, item.HasTerritoryExtent ? maxScale : 6f) * scaleMul * ScaleOf());
                var g0 = label.Glyphs[0];
                if (g0.Main != null)
                {
                    if (g0.Main.text != item.Text) g0.Main.text = item.Text;
                    g0.Main.color = item.Color;
                    g0.Main.fontSize = 64;
                }
                var oCol = OutlineFor(item.Color);
                for (int o = 0; o < g0.Outline.Length; o++)
                {
                    var om = g0.Outline[o];
                    if (om == null) continue;
                    if (om.text != item.Text) om.text = item.Text;
                    om.color = oCol;
                }
                for (int i = 1; i < label.Glyphs.Count; i++)
                {
                    var gi = label.Glyphs[i];
                    if (gi.Root != null && gi.Root.activeSelf) gi.Root.SetActive(false);
                }
                g0.Root.transform.position = new Vector3(center.x, center.y, 0f);
                g0.Root.transform.rotation = Quaternion.identity;
                g0.Root.transform.localScale = new Vector3(sSc, sSc, 1f);
                if (item.IsCity) ApplyCityReadability(label, 1, center, sSc);
                rect = new Vector4(center.x, center.y, fitW * 0.5f, sSc);
                return true;
            }

            var outCol = OutlineFor(item.Color);
            // 【2026-11-19 关键】字距必须跟着用户倍率一起放大：
            // 字号 sc = slotPerChar*0.72/1.55*userScaleMult，若字距仍用 slotPerChar，
            // 用户把倍率调大后字会互相压住（实测 3~5 倍就是这样）。
            float spacing = slotPerChar * userScaleMult;
            // 【照 HOI4】① 整串宽度不得超出领地跨度（这是「名字不出境」的真正保证）；
            // ② 逐字沿主方向二次贝塞尔摆放并跟切线旋转（不做横平竖直）。
            float totalW = (len - 1) * spacing;
            float maxW = Mathf.Max(2f, effectiveSpan * 0.92f);
            if (totalW > maxW && totalW > 0.01f)
            {
                float k = maxW / totalW;
                spacing *= k; sc *= k; totalW = maxW;
            }
            // 【2026-11-20 关键修】城市名**强制横排**：城名只有 2~4 个字，若沿 PCA 主轴走，
            // 主轴一旦是竖直的就会变成竖排（玩家要歪头看）。国名仍走弧线。
            // 【2026-11-20 用户口径】汉字要「横着」= 跟着弧线旋转（HOI4 那种），城市名也一样；
            // 不再强制水平正立（那会让字看起来是竖着摞的）。
            // 【2026-11-20 用户口径】汉字要横着读：主方向强制取「更接近水平」的那条轴，
            // 这样字沿接近水平的弧线排开（略微弯曲），不会竖着摞。
            if (Mathf.Abs(dir.y) > Mathf.Abs(dir.x)) { dir = new Vector2(dir.y, -dir.x); perp = new Vector2(-dir.y, dir.x); }
            // 【2026-11-20 修「名字倒过来」】方向必须朝右（x>0），否则字符从右往左排、读起来是反的
            if (dir.x < 0f) { dir = new Vector2(-dir.x, -dir.y); perp = new Vector2(-perp.x, -perp.y); }
            // 【2026-11-20 修「城市名全反了」】城市名一律水平直排（不跟曲线、不旋转），
            // 曲线旋转在局部切线朝左时会读成反的；国名继续用弧线。
            bool isCity = item.IsCity;
            float halfText2 = Mathf.Max(totalW * 0.5f, spacing * 0.5f);
            Vector2 q0 = center - dir * halfText2 - perp * (bend * 0.3f);
            Vector2 q2 = center + dir * halfText2 - perp * (bend * 0.3f);
            Vector2 q1 = center + perp * bend;
            for (int i = 0; i < len; i++)
            {
                var g = label.Glyphs[i];
                string letter = item.Text[i].ToString();
                if (g.Main != null) { if (g.Main.text != letter) g.Main.text = letter; g.Main.color = item.Color; }
                for (int o = 0; o < g.Outline.Length; o++)
                {
                    var om = g.Outline[o];
                    if (om == null) continue;
                    if (om.text != letter) om.text = letter;
                    om.color = outCol;
                }
                if (isCity)
                {
                    float xpos = center.x + (i - (len - 1) * 0.5f) * spacing;
                    g.Root.transform.position = new Vector3(xpos, center.y, 0f);
                    g.Root.transform.rotation = Quaternion.identity;
                }
                else
                {
                    float t = len == 1 ? 0.5f : (float)i / (len - 1);
                    Vector2 pos = (1 - t) * (1 - t) * q0 + 2 * (1 - t) * t * q1 + t * t * q2;
                    Vector2 tang = 2 * (1 - t) * (q1 - q0) + 2 * t * (q2 - q1);
                    // 【2026-11-20 用户口径】字要「正着，稍微有点斜」，不能躺下：
                    // 主方向已强制接近水平，这里再把单字倾角钳在 ±22° 内，避免出现 90° 躺倒。
                    float deg = Mathf.Atan2(tang.y, tang.x) * Mathf.Rad2Deg;
                    if (deg > 90f) deg -= 180f; else if (deg < -90f) deg += 180f;
                    deg = Mathf.Clamp(deg, -22f, 22f);
                    g.Root.transform.position = new Vector3(pos.x, pos.y, 0f);
                    g.Root.transform.rotation = Quaternion.Euler(0f, 0f, deg);
                }
                g.Root.transform.localScale = new Vector3(sc, sc, 1f);
            }
            if (isCity) ApplyCityReadability(label, len, center, sc);
            rect = new Vector4(center.x, center.y, halfText + sc, Mathf.Abs(bend) + sc);
            return true;
        }



        private static void ApplyCityReadability(Label label, int count, Vector2 center, float scale)
        {
            _glyphW.Clear();
            float maxHeight = 0f;
            float width = 0f;
            for (int i = 0; i < count; i++)
            {
                var glyph = label.Glyphs[i];
                var renderer = glyph.Main != null ? glyph.Main.GetComponent<Renderer>() : null;
                var size = renderer != null ? renderer.bounds.size : Vector3.zero;
                maxHeight = Mathf.Max(maxHeight, size.y);
                float advance = Mathf.Max(size.x, string.IsNullOrWhiteSpace(glyph.Main?.text) ? _advance * scale : 0f);
                _glyphW.Add(advance);
                width += advance;
            }

            int bucket = CityPixelScaleBucket();
            float minHeight = bucket == int.MinValue ? 0f : MinCityPixels * Mathf.Pow(2f, bucket / 8f);
            float readableScale = Mathf.Max(MinCityScale, scale);
            if (maxHeight > 0.001f) readableScale = Mathf.Max(readableScale, scale * minHeight / maxHeight);
            readableScale = Mathf.Clamp(readableScale, MinCityScale, MaxCityScale);
            float ratio = readableScale / scale;
            // Outline copies extend 0.07 units either side at unit scale.
            float gap = 0.20f * readableScale;
            float left = center.x - (width * ratio + (count - 1) * gap) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float advance = _glyphW[i] * ratio;
                var transform = label.Glyphs[i].Root.transform;
                transform.position = new Vector3(left + advance * 0.5f, center.y, 0f);
                transform.localScale = new Vector3(readableScale, readableScale, 1f);
                left += advance + gap;
            }
        }

        private static readonly List<Bounds> _glyphBounds = new List<Bounds>(32);
        private static readonly List<Glyph> _fitGlyphs = new List<Glyph>(32);
        private static readonly float[] FitScales = { 1f, .8f, .6f, .45f, .3f, .2f, .14f, .10f, .07f, .05f, .025f, .0125f };

        // Keep the curve and glyph spacing coupled. Test every touched tile of each
        // glyph (including its outline), not just the center or territory span.
        private static bool FitKingdomLabel(Label label, Item item, ref Vector4 rect)
        {
            _glyphBounds.Clear();
            _fitGlyphs.Clear();
            foreach (var glyph in label.Glyphs)
            {
                if (!glyph.Root.activeSelf || glyph.Main == null || string.IsNullOrWhiteSpace(glyph.Main.text)) continue;
                var renderer = glyph.Main.GetComponent<Renderer>();
                if (renderer == null) return false;
                Bounds bounds = renderer.bounds;
                foreach (var outline in glyph.Outline)
                {
                    var outlineRenderer = outline != null ? outline.GetComponent<Renderer>() : null;
                    if (outlineRenderer != null) bounds.Encapsulate(outlineRenderer.bounds);
                }
                _fitGlyphs.Add(glyph);
                _glyphBounds.Add(bounds);
            }
            if (_fitGlyphs.Count == 0) return false;
            var origin = new Vector2(rect.x, rect.y);
            var world = World.world;
            if (world?.tiles_map == null) return false;
            int checksLeft = 8192;
            // Try the same size at several anchors before shrinking to the next candidate.
            // The extent midpoint gives wide, fully owned regions a centered candidate even
            // when their city centers are clustered to one side.
            Vector2 midpoint = (item.TerritoryMin + item.TerritoryMax) * 0.5f;
            int firstAnchor = item.HasTerritoryExtent && !midpoint.Equals(origin) ? -2 : -1;
            foreach (float scale in FitScales)
            {
                for (int attempt = firstAnchor; attempt < Math.Min(item.Points.Count, 4); attempt++)
                {
                    Vector2 anchor = attempt == -2 ? midpoint : attempt == -1 ? origin : item.Points[attempt];
                    if (!FitsTileCheckBudget(anchor, origin, scale, checksLeft)) continue;
                    bool fits = true;
                    foreach (var bounds in _glyphBounds)
                    {
                        var min = anchor + ((Vector2)bounds.min - origin) * scale;
                        var max = anchor + ((Vector2)bounds.max - origin) * scale;
                        if (!BoundsInsideKingdom(world, item.Territory, min, max, ref checksLeft)) { fits = false; break; }
                    }
                    if (!fits) continue;
                    foreach (var glyph in _fitGlyphs)
                    {
                        var transform = glyph.Root.transform;
                        Vector3 pos = transform.position;
                        Vector2 xy = anchor + (new Vector2(pos.x, pos.y) - origin) * scale;
                        transform.position = new Vector3(xy.x, xy.y, pos.z);
                        var size = transform.localScale;
                        transform.localScale = new Vector3(size.x * scale, size.y * scale, size.z);
                    }
                    if (label.TerritoryBounds == null) label.TerritoryBounds = new List<Bounds>(_glyphBounds.Count);
                    foreach (var bounds in _glyphBounds)
                    {
                        Vector2 min = anchor + ((Vector2)bounds.min - origin) * scale;
                        Vector2 max = anchor + ((Vector2)bounds.max - origin) * scale;
                        var fitted = new Bounds();
                        fitted.SetMinMax(min, max);
                        label.TerritoryBounds.Add(fitted);
                    }
                    rect = new Vector4(anchor.x, anchor.y, rect.z * scale, rect.w * scale);
                    return true;
                }
            }
            return false;
        }

        private static bool FitsTileCheckBudget(Vector2 anchor, Vector2 origin, float scale, int remaining)
        {
            foreach (var glyph in _glyphBounds)
            {
                Vector2 min = anchor + ((Vector2)glyph.min - origin) * scale;
                Vector2 max = anchor + ((Vector2)glyph.max - origin) * scale;
                int width = Mathf.FloorToInt(max.x + .5f) - Mathf.FloorToInt(min.x + .5f) + 1;
                int height = Mathf.FloorToInt(max.y + .5f) - Mathf.FloorToInt(min.y + .5f) + 1;
                long tiles = (long)width * height;
                if (tiles > remaining) return false;
                remaining -= (int)tiles;
            }
            return true;
        }

        private static bool BoundsInsideKingdom(MapBox world, Kingdom kingdom, Vector2 min, Vector2 max, ref int checksLeft)
        {
            // build719 WorldTile positions are integer tile centers.
            int x0 = Mathf.FloorToInt(min.x + .5f), x1 = Mathf.FloorToInt(max.x + .5f);
            int y0 = Mathf.FloorToInt(min.y + .5f), y1 = Mathf.FloorToInt(max.y + .5f);
            if (x0 < 0 || y0 < 0 || x1 >= MapBox.width || y1 >= MapBox.height) return false;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    if (checksLeft-- <= 0) return false;
                    var tile = world.GetTileSimple(x, y);
                    if (tile?.zone?.city?.kingdom != kingdom) return false;
                    var type = tile.main_type ?? tile.Type;
                    if (type == null || type.ocean || type.liquid && !type.lava) return false;
                }
            return true;
        }

        // ---------- 对象与字体 ----------
        private static void Init()
        {
            if (_ready) return;
            _ready = true;
            try { if (SortingLayer.layers != null && SortingLayer.layers.Length > 0) _topLayer = SortingLayer.layers[SortingLayer.layers.Length - 1].id; } catch (Exception) { }
            _font = PickFont();
            if (_holder == null)
            {
                var go = new GameObject("CeHoi4Labels");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _holder = go.transform;
            }
            MeasureAdvance();
        }

        private static Font PickFont()
        {
            try
            {
                int idx = 0;
                try { var c = Models.UnrestConfig.Instance; if (c != null) idx = c.Hoi4LabelFontIndex; } catch (Exception) { }
                if (idx <= 0)
                {
                    var gameFont = LocalizedTextManager.current_font;
                    if (gameFont != null) return gameFont;
                }
                var list = new List<Font>();
                _fontList(list, out var fonts, out _);
                if (fonts.Count > 0) return fonts[Mathf.Clamp(idx, 0, fonts.Count - 1)];
                return LocalizedTextManager.current_font;
            }
            catch (Exception) { return LocalizedTextManager.current_font; }
        }

        /// <summary>字体清单：游戏自带（Resources/Fonts）+ 已加载字体 + 系统字体。</summary>
        private static void _fontList(List<Font> fonts, out List<Font> outFonts, out List<string> outNames)
        {
            fonts.Clear();
            var names = new List<string>();
            try { var gf = LocalizedTextManager.current_font; if (gf != null) { fonts.Add(gf); names.Add("游戏字体"); } } catch (Exception) { }
            try
            {
                var arr = Resources.LoadAll<Font>("Fonts");
                if (arr != null) for (int i = 0; i < arr.Length; i++) { var f = arr[i]; if (f != null && !fonts.Contains(f)) { fonts.Add(f); names.Add(string.IsNullOrEmpty(f.name) ? "字体" + fonts.Count : f.name); } }
            }
            catch (Exception) { }
            try
            {
                var all = Resources.FindObjectsOfTypeAll<Font>();
                if (all != null) for (int i = 0; i < all.Length && fonts.Count < 16; i++) { var f = all[i]; if (f != null && !fonts.Contains(f)) { fonts.Add(f); names.Add(string.IsNullOrEmpty(f.name) ? "字体" + fonts.Count : f.name); } }
            }
            catch (Exception) { }
            string[] os = { "Microsoft YaHei", "SimHei", "KaiTi", "SimSun", "Arial" };
            string[] osCn = { "微软雅黑", "黑体", "楷体", "宋体", "Arial" };
            for (int i = 0; i < os.Length; i++)
            {
                try
                {
                    var f = Font.CreateDynamicFontFromOSFont(os[i], 96);
                    if (f != null) { fonts.Add(f); names.Add(osCn[i]); }
                }
                catch (Exception) { }
            }
            outFonts = fonts;
            outNames = names;
        }

        /// <summary>用探针字符串量出「缩放 1.0、当前字体」下单字前进量（含中文字形）。</summary>
        private static void MeasureAdvance()
        {
            GameObject probe = null;
            try
            {
                probe = new GameObject("CeLabelProbe");
                probe.transform.SetParent(_holder, false);
                var tm = probe.AddComponent<TextMesh>();
                if (_font != null) tm.font = _font;
                tm.fontSize = 64;
                tm.characterSize = 0.25f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.text = "国国国国国国国国";
                var r = probe.GetComponent<Renderer>();
                float w = r != null ? r.bounds.size.x : 0f;
                if (w > 0.001f) _advance = Mathf.Max(0.12f, w / 8f);
            }
            catch (Exception) { }
            finally
            {
                try { if (probe != null) UnityEngine.Object.Destroy(probe); } catch (Exception) { }
            }
        }

        private static Label Ensure(string key, int len)
        {
            Label label;
            if (!_labels.TryGetValue(key, out label))
            {
                label = new Label();
                label.Holder = new GameObject("CeLbl_" + key);
                label.Holder.transform.SetParent(_holder, false);
                _labels[key] = label;
            }
            while (label.Glyphs.Count < len) label.Glyphs.Add(NewGlyph(label.Holder.transform));
            for (int i = 0; i < label.Glyphs.Count; i++) SetActive(label.Glyphs[i].Root, i < len);
            return label;
        }

        private static Glyph NewGlyph(Transform parent)
        {
            var root = new GameObject("G");
            root.transform.SetParent(parent, false);
            var mainGo = new GameObject("M");
            mainGo.transform.SetParent(root.transform, false);
            var g = new Glyph { Root = root, Main = NewTM(mainGo, 32765), Outline = new TextMesh[4] };
            float off = 0.07f;
            Vector3[] ofs = { new Vector3(-off, off, .01f), new Vector3(off, off, .01f), new Vector3(-off, -off, .01f), new Vector3(off, -off, .01f) };
            for (int i = 0; i < 4; i++)
            {
                var o = new GameObject("O" + i);
                o.transform.SetParent(root.transform, false);
                o.transform.localPosition = ofs[i];
                g.Outline[i] = NewTM(o, 32760);
            }
            return g;
        }

        private static TextMesh NewTM(GameObject go, int order)
        {
            var tm = go.AddComponent<TextMesh>();
            if (_font != null) tm.font = _font;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 64;
            tm.characterSize = 0.25f;
            tm.fontStyle = FontStyle.Bold;
            tm.color = Color.white;
            var r = go.GetComponent<MeshRenderer>();
            if (r != null)
            {
                if (_font != null) r.sharedMaterial = _font.material;
                r.sortingLayerID = _topLayer;
                r.sortingOrder = order;
            }
            return tm;
        }

        private static void SetActive(GameObject go, bool on)
        {
            try { if (go != null && go.activeSelf != on) go.SetActive(on); } catch (Exception) { }
        }

        private static void PruneStaleLabels(string activePrefix)
        {
            _staleKeys.Clear();
            foreach (var pair in _labels)
            {
                if (_drawnKeys.Contains(pair.Key)) continue;
                SetActive(pair.Value.Holder, false);
                if (!pair.Key.StartsWith(activePrefix, StringComparison.Ordinal)) continue;
                UnityEngine.Object.Destroy(pair.Value.Holder);
                _staleKeys.Add(pair.Key);
            }
            foreach (var key in _staleKeys) _labels.Remove(key);
            _staleKeys.Clear();
        }

        private static void HidePrefix(string prefix)
        {
            foreach (var kv in _labels) if (kv.Key.StartsWith(prefix, StringComparison.Ordinal)) SetActive(kv.Value.Holder, false);
        }

        private static void HideAll() { HidePrefix("K"); HidePrefix("A"); HidePrefix("C"); }

        private static string SafeName(Kingdom k) { try { return k.name; } catch (Exception) { return null; } }

        private static Color SafeColor(Kingdom k)
        {
            try { var c = k.getColor(); return c != null ? c.getColorText() : Color.white; } catch (Exception) { return Color.white; }
        }

        private static Color SafeColor(Alliance a)
        {
            try
            {
                var c = a.getColor();
                if (c != null) return c.getColorText();
            }
            catch (Exception) { }
            // 【2026-11-20】联盟没有自己的颜色时，用第一个成员国的颜色（原来是灰白）
            try
            {
                var ks = a.kingdoms_list;
                if (ks != null)
                    for (int i = 0; i < ks.Count; i++)
                    {
                        var k = ks[i];
                        if (k != null && k.getColor() != null) return k.getColor().getColorText();
                    }
            }
            catch (Exception) { }
            return Color.white;
        }

        private static Color SafeColor(City c)
        {
            try { var k = c.kingdom; if (k != null) return SafeColor(k); } catch (Exception) { }
            return new Color(0.95f, 0.94f, 0.88f, 1f);
        }

        private static Color OutlineFor(Color fill)
        {
            // 【用户口径 2026-11-19】描边一律黑边，不做明暗自适应
            return new Color(0f, 0f, 0f, 0.92f);
        }

        internal static void Reset()
        {
            CancelLayout();
            foreach (var kv in _labels) { try { UnityEngine.Object.Destroy(kv.Value.Holder); } catch (Exception) { } }
            _labels.Clear();
            _drawnKeys.Clear();
            _staleKeys.Clear();
            _lastSig = "";
            _nextFullRefresh = 0f;
            _reusedLayouts = _rebuiltLayouts = 0;
            _nextReuseLog = 0f;
        }
    }
}

using System;
using System.Collections.Generic;
using HarmonyLib;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;

namespace EconomyMod.Core.Map
{
    // 城市和王国图层的基础平滑。
    [HarmonyPatch]
    internal static class CityBorderMap
    {
        private sealed class Palette
        {
            internal City City; internal Kingdom Kingdom;
            internal Alliance Alliance;
            internal Color32 KingdomLine;
            internal Color32 Inside, Edge, Internal, Rim;
            internal Color32 Highlight, RenderedHighlight;
            internal float HighlightUntil;
            internal readonly HashSet<int> Zones = new HashSet<int>();
        }

        private static readonly List<Palette> colors = new List<Palette>();
        private static readonly Dictionary<long, int> index = new Dictionary<long, int>();
        private static readonly HashSet<int> reshape = new HashSet<int>(), repaint = new HashSet<int>();
        private static readonly Dictionary<int, int[]> zoneOwners = new Dictionary<int, int[]>();
        private static readonly List<int> shapeUsedScratch = new List<int>(8);
        private static readonly int[] EmptyOwners = Array.Empty<int>();
        private static readonly Dictionary<int, int[]> singleOwners = new Dictionary<int, int[]>();
        private static ZoneCalculator calculator;
        private static TileZone[,] map;
        private static object world;
        private static int[] owner = Array.Empty<int>();
        private static bool[] water = Array.Empty<bool>();
        private static long[] source = Array.Empty<long>();
        private static long[] visualSource = Array.Empty<long>();
        private static Dictionary<int, long> occupation = new Dictionary<int, long>();
        private static Dictionary<int, long> nextOccupation = new Dictionary<int, long>();
        private static readonly Dictionary<City, CapturePlan> capturePlans = new Dictionary<City, CapturePlan>();
        private static readonly List<City> expiredPlans = new List<City>();
        private static readonly Queue<TileZone> captureWave = new Queue<TileZone>();
        private static readonly HashSet<int> visitedCapture = new HashSet<int>();
        private static int ownershipRevision;
        private static float captureAt;

        private sealed class CapturePlan
        {
            internal Kingdom Attacker;
            internal int Revision = -1;
            internal bool Used;
            internal readonly List<int> Order = new List<int>();
        }
        private static MetaTypeAsset layer;
        private static bool whole = true;
        private static bool hasPublished;
        private static object failedWorld;
        private static Color32[] staging = Array.Empty<Color32>();
        private static Color32[] targetPixels;
        private static bool[] publishedZones = Array.Empty<bool>();
        private static readonly HashSet<int> visibleShapes = new HashSet<int>();
        private static readonly HashSet<int> stagedZones = new HashSet<int>();
        private static float scanAt, paintAt, paletteAt;
        private static int layerOption = -1, lastDrawFrame = -1;
        private static readonly Func<int, int, long> getZone = ZoneAt;
        internal static int GeometryBuilds { get; private set; }
        internal static int PaintPasses { get; private set; }
        internal static bool Active => calculator != null && layer == calculator._mode_asset && Handles(layer) && ReferenceEquals(world, World.world?.map_stats);

        // 按实际耗时分配工作；空地快路径可多做，复杂轮廓到时即停。
        private const int ShapeMaxPerFrame = 96;
        // 同时限制一次提交间隔内的累积量，避免多帧上色积成一次大拷贝。
        private const int MaxStagedZones = 256;
        private const double ShapeMilliseconds = 1.25;
        private const double PaintMilliseconds = 1.5;
        private static readonly List<int> _drain = new List<int>(ShapeMaxPerFrame);

        private static long BudgetDeadline(double milliseconds) =>
            Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * (milliseconds / 1000.0));

        private static bool Handles(MetaTypeAsset asset) => asset != null &&
            (asset == MetaTypeLibrary.alliance ||
             (asset.map_mode == MetaType.City || asset.map_mode == MetaType.Kingdom) &&
             asset.getZoneOptionState() == 0 && !asset.isMetaZoneOptionSelectedFluid());

        [HarmonyPrefix, HarmonyPatch(typeof(ZoneCalculator), nameof(ZoneCalculator.redrawZones))]
        private static bool Draw(ZoneCalculator __instance) => !CanRender(__instance);

        // Only this renderer publishes political pixels while it owns the layer.
        [HarmonyPrefix, HarmonyPatch(typeof(ZoneCalculator), "applyMetaColorsToZone")]
        private static bool NativePaint(ZoneCalculator __instance) { NotePaint(); return !CanRender(__instance); }

        [HarmonyPrefix, HarmonyPatch(typeof(ZoneCalculator), "applyMetaColorsToZoneFull")]
        private static bool NativeFullPaint(ZoneCalculator __instance) => !CanRender(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(QuantumSpriteLibrary), nameof(QuantumSpriteLibrary.drawCapturingZones))]
        private static bool NativeOccupation() => !CanRender(World.world?.zone_calculator);

        private static int _switchFrame = -1;
        private static bool _renderEnabled;

        // 【2026-12-05 · 帝国盒子兼容】它也在 applyMetaColorsToZone 上打前缀；Harmony 是先到先得，
        //   先返回 false 的那家赢、另一家静默失效。这里数执行次数，帝盒在场且 60 秒零执行就告警，
        //   不再出现「平滑边境开了没反应」的黑箱。
        private static long _paintCount;
        private static float _paintWatch;
        private static bool _paintWarned;

        private static bool MapYieldOnce()
        {
            if (!MapYielded) return false;
            if (!_mapYieldLogged)
            {
                _mapYieldLogged = true;
                Core.RuntimeLog.Log("[地图] 大型模组在场 ⇒ 平滑边境整体让位（不再接管 ZoneCalculator）");
            }
            return true;
        }

        private static void NotePaint()
        {
            try { _paintCount++; if (_paintWarned) _paintWarned = false; }
            catch (System.Exception) { }
        }

        /// <summary>【2026-12-05 审查·M-5】换局重置绘制计数。</summary>
        internal static void ResetCounters()
        {
            _paintCount = 0;
            _paintWatch = 0f;
            _paintWarned = false;
        }

        internal static void Heartbeat(float pDelta)
        {
            if (_paintWarned) return;
            try
            {
                if (!Compat.ModFlags.Empirecraft) return;   // 只在帝盒在场时判
                if (_paintCount > 0) { _paintWarned = true; return; }
                _paintWatch += pDelta;
                if (_paintWatch < 60f) return;
                _paintWarned = true;
                Core.RuntimeLog.Log("[地图][警告] 帝盒在场且 60 秒内 applyMetaColorsToZone 前缀一次都没执行 —— 平滑边境被它的同名前缀压掉（Harmony 先到先得）。");
            }
            catch (System.Exception) { }
        }

        private static bool RenderEnabled()
        {
            int frame = Time.frameCount;
            if (_switchFrame != frame)
            {
                _switchFrame = frame;
                _renderEnabled = PerfSwitches.On("enabled");
            }
            return _renderEnabled;
        }

        /// <summary>
        /// 【2026-12-07 用户裁定：地图整体让步】春秋 / 帝盒 / 外交大修都在同一批 ZoneCalculator 方法上打补丁
        /// （帝盒 7 处、AW3 2 处、外交 2 处）。它们的地图是各自玩法的载体，我们的平滑边境只是观感 ——
        /// 三家任一场时我们**整体让位**，一行都不接管，原版/它们的地图原样运行。
        /// </summary>
        private static bool MapYielded
        {
            get { return Core.Compat.ModFlags.Aw3 || Core.Compat.ModFlags.Empirecraft || Core.Compat.ModFlags.Diplomacy || Core.Compat.ModFlags.SteelAtlas; }
        }

        private static bool _mapYieldLogged;

        private static bool CanRender(ZoneCalculator calc) => !MapYieldOnce() && calc != null && calc.pixels != null && RenderEnabled() &&
            calc.map != null && World.world?.map_stats != null && World.world.zone_camera != null &&
            !ReferenceEquals(failedWorld, World.world.map_stats) && Handles(calc._mode_asset);

        // 原版先刷新 ZoneCamera，再更新地图模式。这条入口独立于经济更新和 redrawZones 节流。
        [HarmonyPostfix, HarmonyPatch(typeof(ZoneCalculator), nameof(ZoneCalculator.updateAnimationsAndSelections))]
        private static void Tick(ZoneCalculator __instance)
        {
            if (!CanRender(__instance)) { layer = null; hasPublished = false; return; }
            if (lastDrawFrame == Time.frameCount) return;
            lastDrawFrame = Time.frameCount;
            long mapStamp = FrameStallProbe.Begin();
            try { Step(__instance); }
            catch (Exception e)
            {
                failedWorld = World.world?.map_stats;
                __instance.setRendererEnabled(true);
                ReportFault(e);
            }
            finally { FrameStallProbe.End(mapStamp, 1); }
        }

        private static void Step(ZoneCalculator calc)
        {
            Ensure(calc);
            int option = calc._mode_asset.getZoneOptionState();
            if (layer != calc._mode_asset || layerOption != option)
            {
                layer = calc._mode_asset;
                layerOption = option;
                foreach (var palette in colors) palette.HighlightUntil = 0f;
                Array.Clear(staging, 0, staging.Length);
                Array.Clear(publishedZones, 0, publishedZones.Length);
                stagedZones.Clear();
                whole = true;
                paintAt = paletteAt = captureAt = 0;
            }

            var visible = World.world.zone_camera.getVisibleZones();
            if (Time.unscaledTime >= scanAt)
            {
                scanAt = Time.unscaledTime + .15f;
                Scan();
            }
            if (stagedZones.Count == 0 && Time.unscaledTime >= captureAt)
            {
                captureAt = Time.unscaledTime + .10f;
                UpdateCaptureFronts();
            }

            // 优先准备有领土的可见块及其描边邻域，不让大片空地挡住首屏。
            visibleShapes.Clear();
            _drain.Clear();
            foreach (var zone in visible)
            {
                if (zone == null) continue;
                if (whole || !publishedZones[zone.id] && !stagedZones.Contains(zone.id)) repaint.Add(zone.id);
                if (source[zone.id] != 0) QueueViewShape(zone);
            }
            whole = false;
            if (!hasPublished) calc.setRendererEnabled(false);

            if (_drain.Count < ShapeMaxPerFrame)
                foreach (var zone in visible)
                    if (zone != null) QueueViewShape(zone);
            long shapeDeadline = BudgetDeadline(ShapeMilliseconds);
            int shaped = 0;
            foreach (int id in _drain)
            {
                Shape(calc.getZoneByID(id));
                reshape.Remove(id);
                visibleShapes.Remove(id);
                shaped++;
                if (Stopwatch.GetTimestamp() >= shapeDeadline) break;
            }

            if (shaped != 0 || stagedZones.Count == 0 && Time.unscaledTime >= paletteAt)
            {
                paletteAt = Time.unscaledTime + .07f;
                Palettes();
            }

            int painted = 0;
            long paintDeadline = BudgetDeadline(PaintMilliseconds);
            foreach (var zone in visible)
            {
                if (zone == null || !repaint.Contains(zone.id)) continue;
                if (stagedZones.Count >= MaxStagedZones || (painted != 0 && Stopwatch.GetTimestamp() >= paintDeadline)) break;
                if (!IsShapeReady(zone)) continue;
                Paint(zone);
                repaint.Remove(zone.id);
                stagedZones.Add(zone.id);
                painted++;
            }
            if (stagedZones.Count != 0 && Time.unscaledTime >= paintAt)
            {
                int committed = 0;
                foreach (int id in stagedZones)
                {
                    var zone = calc.getZoneByID(id);
                    if (zone == null) continue;
                    // 领地可能在暂存和提交之间变化。保留旧像素，等这个块重新就绪。
                    if (!IsShapeReady(zone))
                    {
                        repaint.Add(id);
                        continue;
                    }
                    // 首次接管清掉可能残留的原版像素；后续只替换已完成的块。
                    if (committed++ == 0 && !hasPublished) Array.Clear(calculator.pixels, 0, calculator.pixels.Length);
                    foreach (var tile in zone.tiles)
                    {
                        int t = tile.data.tile_id;
                        calculator.pixels[t] = staging[t];
                    }
                    if (zoneOwners.TryGetValue(id, out var owners) && owners.Length != 0) calc.drawEnd(zone);
                    else calc._current_drawn_zones.Remove(zone);
                    publishedZones[id] = true;
                }
                stagedZones.Clear();
                if (committed == 0) { DiagIfDue(); return; }
                long uploadStamp = PerfSections.Begin();
                calculator.setDirty();
                calculator.updatePixels();
                PerfSections.End("BorderTextureUpload", uploadStamp);
                calculator._dirty = false;
                hasPublished = true;
                paintAt = Time.unscaledTime + .07f;
                if (++PaintPasses == 1)
                    Core.RuntimeLog.Log("城市边界基础版：首次发布 layer=" + layer.map_mode + " 视区=" + visible.Count);
                calc.setRendererEnabled(true);
            }
            DiagIfDue();
        }

        private static void QueueViewShape(TileZone zone)
        {
            QueueShape(zone.id);
            if (zone.neighbours_all == null) return;
            foreach (var neighbor in zone.neighbours_all)
                if (neighbor != null) QueueShape(neighbor.id);
        }

        private static void QueueShape(int id)
        {
            if (reshape.Contains(id) && visibleShapes.Add(id) && _drain.Count < ShapeMaxPerFrame) _drain.Add(id);
        }

        private static bool IsShapeReady(TileZone zone)
        {
            if (reshape.Contains(zone.id)) return false;
            if (zone.neighbours_all != null)
                foreach (var neighbor in zone.neighbours_all)
                    if (neighbor != null && reshape.Contains(neighbor.id)) return false;
            return true;
        }

        private static void Ensure(ZoneCalculator calc)
        {
            if(ReferenceEquals(calculator,calc)&&ReferenceEquals(map,calc.map)&&ReferenceEquals(world,World.world.map_stats)&&ReferenceEquals(targetPixels,calc.pixels))return;
            calculator=calc;map=calc.map;world=World.world.map_stats;targetPixels=calc.pixels;
            owner=new int[calc.pixels.Length];water=new bool[owner.Length];source=new long[calc.zones.Count];
            visualSource = new long[source.Length];
            occupation.Clear();
            nextOccupation.Clear();
            capturePlans.Clear();
            ownershipRevision = 0;
            hasPublished = false;
            staging = new Color32[calc.pixels.Length];
            publishedZones = new bool[calc.zones.Count];
            colors.Clear();colors.Add(new Palette());index.Clear();zoneOwners.Clear();reshape.Clear();repaint.Clear();
            layer=null;whole=true;scanAt=paintAt=0;GeometryBuilds=PaintPasses=0;
            foreach(var zone in calc.zones){visualSource[zone.id] = source[zone.id] = Source(zone);reshape.Add(zone.id);}
        }

        private static long Source(TileZone zone)=>zone?.city?.data!=null&&zone.city.isAlive()?zone.city.id:0;
        private static long ZoneAt(int x,int y)=>x<0||y<0||x>=map.GetLength(0)||y>=map.GetLength(1)?0:visualSource[map[x,y].id];

        private static int IndexOf(long id)
        {
            if(id==0)return 0;
            if(index.TryGetValue(id,out int result))return result;
            if (id < 0)
            {
                Kingdom attacker = World.world.kingdoms.get(-id);
                if (attacker?.data == null) return 0;
                result = colors.Count;
                colors.Add(new Palette { Kingdom = attacker });
                index[id] = result;
                return result;
            }
            City city=World.world.cities.get(id);if(city?.data==null||!city.isAlive())return 0;
            result=colors.Count;colors.Add(new Palette{City=city});index[id]=result;return result;
        }

        private static void Scan()
        {
            foreach(var zone in calculator.zones)
            {
                long id=Source(zone);if(source[zone.id]==id)continue;
                source[zone.id] = id;
                occupation.Remove(zone.id);
                ownershipRevision++;
                SetVisualOwner(zone, id);
            }
        }

        private static void SetVisualOwner(TileZone zone, long key)
        {
            if (visualSource[zone.id] == key) return;
            visualSource[zone.id] = key;
            int reach = CityBorderGeometry.Reach;
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    var changed = calculator.getZone(zone.x + dx, zone.y + dy);
                    if (changed != null) reshape.Add(changed.id);
                }
        }

        private static void UpdateCaptureFronts()
        {
            foreach (var plan in capturePlans.Values) plan.Used = false;
            nextOccupation.Clear();
            foreach (City city in World.world.cities)
            {
                if (city?.data == null || !city.isAlive() || !city.hasZones()) continue;
                var attacker = city.being_captured_by;
                int ticks = city.last_visual_capture_ticks;
                if (ticks <= 0 || attacker?.data == null || !attacker.isAlive() || attacker == city.kingdom || attacker.id <= 0) continue;
                if (!capturePlans.TryGetValue(city, out var plan))
                    capturePlans.Add(city, plan = new CapturePlan());
                if (plan.Attacker != attacker || plan.Revision != ownershipRevision)
                    BuildCapturePlan(city, attacker, plan);
                plan.Used = true;
                int count = plan.Order.Count * Math.Min(ticks, 100) / 100;
                for (int i = 0; i < count; i++) nextOccupation[plan.Order[i]] = -attacker.id;
            }
            foreach (var pair in occupation)
                if (!nextOccupation.ContainsKey(pair.Key))
                    SetVisualOwner(calculator.getZoneByID(pair.Key), source[pair.Key]);
            foreach (var pair in nextOccupation)
                SetVisualOwner(calculator.getZoneByID(pair.Key), pair.Value);
            var previous = occupation;
            occupation = nextOccupation;
            nextOccupation = previous;
            expiredPlans.Clear();
            foreach (var pair in capturePlans)
                if (!pair.Value.Used) expiredPlans.Add(pair.Key);
            foreach (var city in expiredPlans) capturePlans.Remove(city);
        }

        private static void BuildCapturePlan(City city, Kingdom attacker, CapturePlan plan)
        {
            plan.Attacker = attacker;
            plan.Revision = ownershipRevision;
            plan.Order.Clear();
            captureWave.Clear();
            visitedCapture.Clear();
            // 如 Smooth Borders，从与攻方接壤的边界向城内传播；不接壤时用城心。
            foreach (var zone in city.zones)
            {
                if (zone == null || zone.city != city || zone.neighbours == null) continue;
                foreach (var neighbor in zone.neighbours)
                    if (neighbor?.city?.data != null && neighbor.city.kingdom == attacker)
                    {
                        EnqueueCapture(zone, city);
                        break;
                    }
            }
            if (captureWave.Count == 0) EnqueueCapture(city.getTile()?.zone, city);
            DrainCaptureWave(city, plan);
            // 飞地未必连通，最后再逐片加入。
            foreach (var zone in city.zones)
            {
                EnqueueCapture(zone, city);
                DrainCaptureWave(city, plan);
            }
        }

        private static void EnqueueCapture(TileZone zone, City city)
        {
            if (zone != null && zone.city == city && (uint)zone.id < (uint)source.Length && visitedCapture.Add(zone.id))
                captureWave.Enqueue(zone);
        }

        private static void DrainCaptureWave(City city, CapturePlan plan)
        {
            while (captureWave.Count != 0)
            {
                var zone = captureWave.Dequeue();
                plan.Order.Add(zone.id);
                if (zone.neighbours == null) continue;
                foreach (var neighbor in zone.neighbours) EnqueueCapture(neighbor, city);
            }
        }

        private static void Shape(TileZone zone)
        {
            if(zone==null)return;
            if(zoneOwners.TryGetValue(zone.id,out var old))foreach(int id in old)colors[id].Zones.Remove(zone.id);
            long uniform=visualSource[zone.id];bool same=true;
            for(int dy=-2;dy<=2&&same;dy++)for(int dx=-2;dx<=2;dx++)if(ZoneAt(zone.x+dx,zone.y+dy)!=uniform){same=false;break;}
            shapeUsedScratch.Clear();
            int uniformColor=same?IndexOf(uniform):0;
            if(same&&uniformColor==0)
            {
                foreach(WorldTile tile in zone.tiles){int t=tile.data.tile_id;water[t]=IsWater(tile);owner[t]=0;}
                zoneOwners[zone.id]=EmptyOwners;
            }
            else if(same)
            {
                bool anyLand=false;
                foreach(WorldTile tile in zone.tiles)
                {
                    int t=tile.data.tile_id;bool w=IsWater(tile);water[t]=w;
                    int c=w?0:uniformColor;owner[t]=c;if(c>0)anyLand=true;
                }
                if(anyLand)
                {
                    if(!singleOwners.TryGetValue(uniformColor,out var single)){single=new[]{uniformColor};singleOwners[uniformColor]=single;}
                    zoneOwners[zone.id]=single;colors[uniformColor].Zones.Add(zone.id);
                }
                else zoneOwners[zone.id]=EmptyOwners;
            }
            else
            {
                foreach(WorldTile tile in zone.tiles)
                {
                    int t=tile.data.tile_id;water[t]=IsWater(tile);
                    int c=water[t]?0:IndexOf(CityBorderGeometry.Sample(tile.x,tile.y,getZone));owner[t]=c;
                    if(c>0&&!shapeUsedScratch.Contains(c))shapeUsedScratch.Add(c);
                }
                if(shapeUsedScratch.Count==0)zoneOwners[zone.id]=EmptyOwners;
                else if(shapeUsedScratch.Count==1)
                {
                    int c=shapeUsedScratch[0];
                    if(!singleOwners.TryGetValue(c,out var single)){single=new[]{c};singleOwners[c]=single;}
                    zoneOwners[zone.id]=single;colors[c].Zones.Add(zone.id);
                }
                else
                {
                    var owned=shapeUsedScratch.ToArray();zoneOwners[zone.id]=owned;
                    foreach(int c in owned)colors[c].Zones.Add(zone.id);
                }
            }
            InvalidateStagedShape(zone.id);
            if (zone.neighbours_all != null)
                foreach (var neighbor in zone.neighbours_all)
                    if (neighbor != null) InvalidateStagedShape(neighbor.id);
            GeometryBuilds++;
        }

        private static void InvalidateStagedShape(int id)
        {
            stagedZones.Remove(id);
            repaint.Add(id);
        }

        private static void Palettes()
        {
            bool cities = layer.map_mode == MetaType.City;
            bool alliances = layer == MetaTypeLibrary.alliance;
            for(int i=1;i<colors.Count;i++)
            {
                Palette entry=colors[i];
                City city=entry.City;
                Kingdom country = city == null ? entry.Kingdom : city.data != null ? city.kingdom : null;
                Alliance alliance = alliances && country?.data != null ? country.getAlliance() : null;
                if (alliance?.data == null || !alliance.isAlive()) alliance = null;
                Color32 fill=calculator._color_clear,edge=calculator._color_clear,internalEdge=calculator._color_clear,rim=calculator._color_clear;
                Color32 kingdomLine = calculator._color_clear;
                if (country?.data != null && (city == null || city.data != null && city.isAlive() && city.hasZones()))
                {
                    IMetaObject meta = alliance != null ? (IMetaObject)alliance :
                        (cities || alliances) && city != null ? (IMetaObject)city : country;
                    ColorAsset color=meta!=null?meta.getColor():null;
                    if(color==null)continue;
                    fill=calculator._cached_should_be_clear_color?calculator._color_clear:color.getColorBorderInsideAlpha32();
                    edge=color.getColorMainSecond32();
                    if(cities&&city!=null&&!calculator._cached_should_be_clear_color)
                    {
                        ColorAsset national=country.getColor();
                        if(national==null)continue;
                        Color32 basis=national.getColorBorderInsideAlpha32();
                        float shade=Shades[(int)(unchecked((ulong)(city.id*2654435761L))%(ulong)Shades.Length)];
                        fill=new Color32((byte)Mathf.Clamp(basis.r*shade,0,255),(byte)Mathf.Clamp(basis.g*shade,0,255),(byte)Mathf.Clamp(basis.b*shade,0,255),basis.a);
                        edge=national.getColorMainSecond32();
                    }
                    if (city != null)
                    {
                        TileZone anchor = city.getTile()?.zone;
                        if (anchor?.city != city) anchor = city.zones[0];
                        var selectionLayer = alliances && alliance == null ? MetaTypeLibrary.city : layer;
                        calculator.checkFadeAndSelectionColors(anchor, ref fill, ref edge, 0, meta, selectionLayer, meta.isFavorite());
                    }
                    bool bright=fill.r*.2126f+fill.g*.7152f+fill.b*.0722f>=80;
                    Color32 ink=bright?new Color32(16,23,29,255):new Color32(235,233,214,255);
                    internalEdge=Color32.Lerp(ink,edge,.12f);internalEdge.a=210;
                    rim=Color32.Lerp(fill,edge,.22f);rim.a=(byte)Mathf.Min(255,fill.a+60);
                    edge=Color32.Lerp(ink,edge,.06f);edge.a=250;
                    if (alliances)
                    {
                        kingdomLine = Color32.Lerp(fill, edge, .48f);
                        kingdomLine.a = 205;
                    }
                }
                Color32 highlight = Time.unscaledTime < entry.HighlightUntil ? entry.Highlight : default;
                if(entry.Kingdom!=country||entry.Alliance!=alliance||!Equal(kingdomLine,entry.KingdomLine)||!Equal(highlight,entry.RenderedHighlight)||!Equal(fill,entry.Inside)||!Equal(edge,entry.Edge)||!Equal(internalEdge,entry.Internal)||!Equal(rim,entry.Rim))
                {
                    entry.RenderedHighlight = highlight;
                    entry.Alliance = alliance;
                    entry.KingdomLine = kingdomLine;
                    entry.Kingdom=country;entry.Inside=fill;entry.Edge=edge;entry.Internal=internalEdge;entry.Rim=rim;
                    foreach (int id in entry.Zones)
                    {
                        repaint.Add(id);
                        var neighbors = calculator.getZoneByID(id)?.neighbours_all;
                        if (neighbors == null) continue;
                        foreach (var adjacent in neighbors)
                            if (adjacent != null) repaint.Add(adjacent.id);
                    }
                }
            }
        }

        private static bool Equal(Color32 a,Color32 b)=>a.r==b.r&&a.g==b.g&&a.b==b.b&&a.a==b.a;
        private static bool IsWater(WorldTile tile)
        {
            var type=tile.main_type??tile.Type;
            return type==null||type.ocean||type.liquid&&!type.lava;
        }

        private static void Paint(TileZone zone)
        {
            if(zone==null)return;
            int cachedC=0;Palette cachedEntry=null;
            foreach(WorldTile tile in zone.tiles)
            {
                int t=tile.data.tile_id,c=owner[t];Color32 result=calculator._color_clear;
                if(c>0)
                {
                    Palette entry=c==cachedC?cachedEntry:(cachedEntry=colors[cachedC=c]);
                    result=entry.Inside;
                    int edge = EdgeOf(c, entry, tile);
                    if (edge == 3) result = entry.Edge;
                    else if (edge == 2) result = entry.KingdomLine;
                    else if (edge == 1 && ((tile.x + tile.y) & 2) == 0) result = entry.Internal;
                    else if (edge == 1 || Rim(c, entry, tile)) result = entry.Rim;
                    var highlight = entry.RenderedHighlight;
                    if (highlight.a != 0)
                    {
                        byte alpha = result.a;
                        result = Color32.Lerp(result, highlight, highlight.a / 255f);
                        result.a = Math.Max(alpha, highlight.a);
                    }
                }
                staging[t] = result;
            }
        }

        private static readonly float[] Shades={1f,.84f,1.12f,.92f,1.05f};
        private static bool Rim(int current,Palette a,WorldTile tile)=>Outer(current,a,tile.tile_up)||Outer(current,a,tile.tile_down)||Outer(current,a,tile.tile_left)||Outer(current,a,tile.tile_right);
        private static bool Outer(int current,Palette a,WorldTile tile)
        {
            if(tile==null)return false;int t=tile.data.tile_id;if(owner[t]!=current)return false;
            return EdgeOf(current, a, tile) == 3;
        }

        private static int EdgeOf(int current, Palette palette, WorldTile tile)
        {
            return Math.Max(Math.Max(EdgeTo(current, palette, tile.tile_up), EdgeTo(current, palette, tile.tile_down)),
                Math.Max(EdgeTo(current, palette, tile.tile_left), EdgeTo(current, palette, tile.tile_right)));
        }

        private static int EdgeTo(int current, Palette a, WorldTile tile)
        {
            if (tile == null) return 3;
            int t = tile.data.tile_id;
            if (water[t] || owner[t] == current) return 0;
            int other = owner[t];
            if (other == 0) return 3;
            var b = colors[other];
            if (a.Kingdom != null && a.Kingdom == b.Kingdom)
                return a.City?.data != null && b.City?.data != null && a.City.id < b.City.id ? 1 : 0;
            if (a.Alliance != null && a.Alliance == b.Alliance && a.Kingdom?.data != null && b.Kingdom?.data != null)
                return a.Kingdom.id < b.Kingdom.id ? 2 : 0;
            return 3;
        }

        internal static City CityAt(WorldTile tile)
        {
            if(!Active||tile==null||tile.data.tile_id>=owner.Length)return null;
            return colors[owner[tile.data.tile_id]].City ?? tile.zone?.city;
        }

        // 原版决定要高亮的城市和颜色。仅在接管的政治图层拦截方形精灵。
        [HarmonyPrefix, HarmonyPatch(typeof(QuantumSpriteLibrary), nameof(QuantumSpriteLibrary.colorZones),
            new[] { typeof(QuantumSpriteAsset), typeof(List<TileZone>), typeof(Color) })]
        private static bool HighlightList(QuantumSpriteAsset pAsset, List<TileZone> pZones, Color pColor)
        {
            if (!HandlesHighlight(pAsset)) return true;
            for (int i = 0; i < pZones.Count; i++)
                RecordHighlight(pZones[i], pColor);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(QuantumSpriteLibrary), nameof(QuantumSpriteLibrary.colorZones),
            new[] { typeof(QuantumSpriteAsset), typeof(ListPool<TileZone>), typeof(Color) })]
        private static bool HighlightPooled(QuantumSpriteAsset pAsset, ListPool<TileZone> pZones, Color pColor)
        {
            if (!HandlesHighlight(pAsset)) return true;
            for (int i = 0; i < pZones.Count; i++)
                RecordHighlight(pZones[i], pColor);
            return false;
        }

        private static bool HandlesHighlight(QuantumSpriteAsset asset)
        {
            var currentWorld = World.world;
            return (asset?.id == "highlight_cursor_zones" || asset?.id == "selected_kingdom" || asset?.id == "whisper_of_war") &&
                Handles(currentWorld?.getCachedMapMetaAsset()) && CanRender(currentWorld?.zone_calculator);
        }

        private static void RecordHighlight(TileZone zone, Color color)
        {
            if (zone?.visible != true || !ReferenceEquals(world, World.world?.map_stats) ||
                !index.TryGetValue(Source(zone), out int paletteIndex)) return;
            var palette = colors[paletteIndex];
            palette.Highlight = color;
            palette.HighlightUntil = Time.unscaledTime + .15f;
        }

        // 悬停改变原版选中对象时会清像素；保留已发布纹理，原版仍重置绘制登记，后缀仍排队重绘。
        [HarmonyPrefix, HarmonyPatch(typeof(ZoneCalculator), "drawZoneClear")]
        private static bool NativeClear(ZoneCalculator __instance) => !(hasPublished &&
            ReferenceEquals(calculator, __instance) && ReferenceEquals(map, __instance.map) &&
            ReferenceEquals(world, World.world?.map_stats) && CanRender(__instance) &&
            Handles(World.world.getCachedMapMetaAsset()) && Zones.showMapBorders());

        [HarmonyPostfix,HarmonyPatch(typeof(ZoneCalculator),nameof(ZoneCalculator.clearCurrentDrawnZones))]
        private static void Cleared(){whole=true;}

        [HarmonyPrefix,HarmonyPatch(typeof(ActionLibrary),nameof(ActionLibrary.inspectCity))]
        private static bool Inspect(WorldTile pTile,ref bool __result)
        {
            if(!Active||layer?.map_mode!=MetaType.City||pTile==null)return true;
            City city=CityAt(pTile);__result=city!=null;
            if(city!=null){SelectedMetas.selected_city=city;ScrollWindow.showWindow("city");}
            return false;
        }

        private static float _diagAt;
        private static bool _faultLogged;
        private static void DiagIfDue()
        {
            if(Time.unscaledTime<_diagAt)return;
            _diagAt=Time.unscaledTime+60f;
            try
            {
                Core.RuntimeLog.Log("城市边界基础版：layer="+(layer!=null?layer.map_mode.ToString():"null")
                    +" zones="+(calculator!=null&&calculator.zones!=null?calculator.zones.Count:0)
                    +" 色板="+colors.Count+" 待重建="+reshape.Count+" 脏块="+repaint.Count
                    +" 几何="+GeometryBuilds+" 上传="+PaintPasses+" 视区待采样="+visibleShapes.Count+" 待发布="+stagedZones.Count+" 围攻="+capturePlans.Count+" 推进块="+occupation.Count);
            }
            catch(Exception){}
        }
        private static void ReportFault(Exception e)
        {
            if(_faultLogged)return;
            _faultLogged=true;
            try{Core.RuntimeLog.Log("城市边界：发布异常 "+e.GetType().Name+": "+e.Message);}catch(Exception){}
        }
    }
}

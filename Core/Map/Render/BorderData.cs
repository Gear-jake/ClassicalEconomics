using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Map.Render
{
    /// <summary>
    /// 【采集层】块级归属 + 边界块逐格采样。
    ///
    /// 【2026-11-20 三修】前两版都不对：
    ///   · 全员采样 ⇒ 生成地图时每帧 3.6 万次调用，卡死；
    ///   · 只每 2 秒采样 64 块 ⇒ 不平滑（远处边界一直是方块）。
    /// 近代战争真正的做法是**增量**：把需要重采样的边界块放进队列，每帧只做一小批。
    ///   · 块级归属：代际一变立刻重算（1024 次数组写，便宜）；
    ///   · 逐格采样：队列 + 每帧预算（默认 12 块 ≈ 7000 次采样，约 1~2ms）；
    ///   · 采样结果按格缓存，未轮到的块暂时用块级颜色（渐进变平滑，不卡）。
    /// </summary>
    internal static class BorderData
    {
        private const int SamplePerFrame = 12;
        private const int SamplePerFrameFirstRun = 32;

        private static long[] _zoneKey = Array.Empty<long>();
        private static readonly Dictionary<int, long> _tileOverride = new Dictionary<int, long>(32768);
        private static readonly Queue<int> _queue = new Queue<int>(2048);
        private static readonly HashSet<int> _queued = new HashSet<int>();
        private static ZoneCalculator _calc;
        private static MetaType _mode;
        private static int _lastGen = int.MinValue;
        private static int _frames;

        internal static MetaType Mode { get { return _mode; } }

        internal static bool Ready(ZoneCalculator calc)
        {
            if (calc == null || calc.pixels == null) return false;

            int gen = Generation(calc);
            if (calc != _calc || gen != _lastGen)
            {
                _calc = calc;
                _mode = calc._mode_asset != null ? calc._mode_asset.map_mode : MetaType.City;
                _lastGen = gen;
                if (_zoneKey.Length != calc.zones.Count) _zoneKey = new long[calc.zones.Count];
                for (int i = 0; i < calc.zones.Count; i++)
                {
                    var z = calc.zones[i];
                    _zoneKey[z.id] = z.city != null ? KeyOf(z) : 0L;
                }
                EnqueueBorderZones(calc);
                _frames = 0;
            }

            // 每帧做一小批采样（增量，不会尖峰）
            int budget = _frames < 3 ? SamplePerFrameFirstRun : SamplePerFrame;
            _frames++;
            while (budget-- > 0 && _queue.Count > 0)
            {
                int zid = _queue.Dequeue();
                _queued.Remove(zid);
                var z = calc.getZoneByID(zid);
                if (z == null) continue;
                SampleZone(z);
            }
            return true;
        }

        private static void EnqueueBorderZones(ZoneCalculator calc)
        {
            for (int i = 0; i < calc.zones.Count; i++)
            {
                var z = calc.zones[i];
                if (!z.visible) continue;
                if (!IsBorder(z, _zoneKey[z.id])) continue;
                if (_queued.Add(z.id)) _queue.Enqueue(z.id);
            }
        }

        internal static long ZoneKey(int zoneId)
        {
            return zoneId >= 0 && zoneId < _zoneKey.Length ? _zoneKey[zoneId] : 0L;
        }

        internal static long TileKey(int tileId, long baseKey)
        {
            long ov;
            if (_tileOverride.TryGetValue(tileId, out ov) && ov != 0L) return ov;
            return baseKey;
        }

        private static bool IsBorder(TileZone z, long mine)
        {
            var nb = z.neighbours_all;
            if (nb == null) return false;
            for (int k = 0; k < nb.Length; k++)
            {
                var n = nb[k];
                if (n != null && _zoneKey[n.id] != mine) return true;
            }
            return false;
        }

        private static void SampleZone(TileZone z)
        {
            var tiles = z.tiles;
            if (tiles == null) return;
            for (int t = 0; t < tiles.Length; t++)
            {
                var tile = tiles[t];
                if (tile == null) continue;
                int id = tile.data.tile_id;
                if (id < 0) continue;
                long sampled = CityBorderGeometry.Sample(tile.x, tile.y, ZoneKeyAt);
                _tileOverride[id] = sampled;
            }
        }

        private static long ZoneKeyAt(int zx, int zy)
        {
            try
            {
                var z = _calc != null ? _calc.getZone(zx, zy) : null;
                if (z == null || z.city == null) return 0L;
                return KeyOf(z);
            }
            catch (Exception) { return 0L; }
        }

        internal static long KeyOf(TileZone z)
        {
            try
            {
                var city = z.city;
                if (city == null || city.data == null) return 0L;
                if (_mode == MetaType.City) return city.id;
                if (_mode == MetaType.Alliance)
                {
                    var al = city.getAlliance();
                    if (al != null) return 1000000000L + al.id;
                    var k0 = city.kingdom;
                    return k0 != null ? 2000000000L + k0.id : 0L;
                }
                var k = city.kingdom;
                return k != null ? k.id : 0L;
            }
            catch (Exception) { return 0L; }
        }

        private static int Generation(ZoneCalculator calc)
        {
            unchecked
            {
                int g = calc.zones.Count;
                try
                {
                    if (World.world != null)
                    {
                        if (World.world.cities != null) g = g * 31 + World.world.cities.list.Count;
                        if (World.world.kingdoms != null) g = g * 31 + World.world.kingdoms.list.Count;
                        if (World.world.alliances != null) g = g * 31 + World.world.alliances.list.Count;
                    }
                }
                catch (Exception) { }
                return g;
            }
        }
    }
}

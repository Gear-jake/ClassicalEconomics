using System;
using UnityEngine;

namespace EconomyMod.Core.Map.Render
{
    /// <summary>【输出层】唯一写 pixels 的地方；按格现算颜色（色板缓存 O(1)）。
    /// 禁止在这里调用 setDirty()：原版每帧对每块调用本钩子，会变成上千次整张纹理上传。</summary>
    internal static class BorderOutput
    {
        internal static void FillZone(ZoneCalculator calc, TileZone z)
        {
            if (calc == null || z == null || calc.pixels == null) return;
            var tiles = z.tiles;
            if (tiles == null) return;
            var px = calc.pixels;
            Color32 clear = calc._color_clear;
            long baseKey = BorderData.ZoneKey(z.id);
            for (int t = 0; t < tiles.Length; t++)
            {
                var tile = tiles[t];
                if (tile == null) continue;
                int id = tile.data.tile_id;
                if (id < 0 || id >= px.Length) continue;
                if (BorderPainter.IsWater(tile)) { px[id] = clear; continue; }
                long key = BorderData.TileKey(id, baseKey);
                px[id] = key != 0L ? BorderPainter.FillOf(key, clear, BorderData.Mode) : clear;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Map.Render
{
    /// <summary>【绘制层】归属键 → 颜色（带缓存）；纯计算，不接触原版对象、不写像素。</summary>
    internal static class BorderPainter
    {
        private static readonly Dictionary<long, Color32> _fill = new Dictionary<long, Color32>(512);

        internal static Color32 FillOf(long key, Color32 clear, MetaType mode)
        {
            Color32 c;
            if (_fill.TryGetValue(key, out c)) return c;
            c = clear;
            try
            {
                ColorAsset asset = null;
                if (key >= 2000000000L)
                {
                    var k = World.world.kingdoms.get(key - 2000000000L);
                    if (k != null && k.data != null) asset = k.getColor();
                }
                else if (key >= 1000000000L)
                {
                    var a = World.world.alliances.get(key - 1000000000L);
                    if (a != null && a.data != null) asset = a.getColor();
                }
                else
                {
                    var city = World.world.cities.get(key);
                    if (city != null && city.data != null)
                    {
                        if (mode == MetaType.City) asset = city.getColor();
                        else if (city.kingdom != null) asset = city.kingdom.getColor();
                    }
                }
                if (asset != null) c = asset.getColorBorderInsideAlpha32();
            }
            catch (Exception) { }
            _fill[key] = c;
            return c;
        }

        /// <summary>颜色缓存随世界变化清空（由年/换局触发）。</summary>
        internal static void ClearCache() { _fill.Clear(); }

        internal static bool IsWater(WorldTile tile)
        {
            try
            {
                var type = tile.main_type ?? tile.Type;
                return type == null || type.ocean || (type.liquid && !type.lava);
            }
            catch (Exception) { return false; }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 用户要求】御前页要一块"国家地图"。
    /// 不依赖 KingdomPanelWindow 的实例（它是托管在原生窗口里的），这里自己做一张小图：
    /// 扫王国城市包围盒内的地块，按"地块属于哪个城市"上色，首都用亮色，海洋/外国留空。
    /// 结果按（王国, 年份, 尺寸）缓存，翻页/刷新不会重复扫图。
    /// </summary>
    internal static class TerritoryPreview
    {
        private static Sprite _cache;
        private static long _cacheKey;

        internal static Sprite Build(Kingdom k, int width, int height)
        {
            if (k == null || k.cities == null || k.cities.Count == 0) return null;

            // 【2026-12-03 · 实机修「第一次打开是糊的」】
            //   御前小地图按 190×120 建图，而托管面板走的是 256 宽高精度版；
            //   第一次打开时 KingdomPanelWindow 还没创建，只能落到这份低分辨率采样上，
            //   表现就是一块块糊色块，开过国家面板后命中高精度渲染器才变清楚。
            //   这里把内部采样倍率抬到至少 256 宽（等比），再让 Image 用 Point 缩回 190 宽，
            //   两条路径的观感就一致了。
            // 【2026-12-05 审查·M-3】把请求尺寸量化到 8px 网格：缓存 Key 含 w/h，
            //   面板尺寸小幅抖动时会反复 Destroy/重建贴图；量化后命中率显著提高。
            if (width > 8) width = (width / 8) * 8;
            if (height > 8) height = (height / 8) * 8;

            if (width > 0 && height > 0 && width < 256)
            {
                int mul = Mathf.CeilToInt(256f / width);
                if (mul > 1) { width *= mul; height *= mul; }
            }
            int year = 0;
            try { year = Date.getCurrentYear(); } catch (Exception) { }
            long key = ((long)k.id * 1000003L) ^ ((long)year * 7919L) ^ ((long)width << 20) ^ height;
            if (_cache != null && _cacheKey == key) return _cache;

            try
            {
                int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
                var cities = new List<City>(8);
                var colors = new List<Color>(8);
                // 【2026-12-13 用户要求】国土图要把「帝国的行省」算进来：
                //   帝盒在场且开了帝国模式 ⇒ 全部成员国；外交大修在场 ⇒ 本国 + 附庸。
                var realms = new List<Kingdom>(4);
                realms.Add(k);
                try
                {
                    if (Core.Compat.EmpireScope.ActiveFor(k))
                        foreach (var rk0 in Core.Compat.EmpireScope.Realms(k))
                            if (rk0 != null && rk0 != k && !realms.Contains(rk0)) realms.Add(rk0);
                }
                catch (Exception) { }
                try
                {
                    var vs = new List<Kingdom>(4);
                    string verr;
                    if (Core.Compat.DujMetrics.TryVassals(k, vs, out verr))
                        foreach (var vk in vs) if (vk != null && !realms.Contains(vk)) realms.Add(vk);
                }
                catch (Exception) { }
                for (int ri = 0; ri < realms.Count; ri++)
                {
                var rk = realms[ri];
                if (rk == null || rk.cities == null) continue;
                for (int i = 0; i < rk.cities.Count; i++)
                {
                    var c = rk.cities[i];
                    if (c == null || c.isRekt()) continue;
                    var t = c.getTile(false);
                    if (t == null) continue;
                    cities.Add(c);
                    Color col = new Color(0.55f, 0.62f, 0.45f, 1f);
                    try
                    {
                        var ca = c.kingdom != null ? c.kingdom.getColor() : null;
                        if (ca != null) col = ca.getColorMain();
                        if (c.isCapitalCity()) col = Color.Lerp(col, new Color(1f, 0.86f, 0.42f, 1f), 0.45f);
                    }
                    catch (Exception) { }
                    colors.Add(col);
                    if (t.x < minX) minX = t.x;
                    if (t.x > maxX) maxX = t.x;
                    if (t.y < minY) minY = t.y;
                    if (t.y > maxY) maxY = t.y;
                }
                }
                if (cities.Count == 0) return null;

                int bw = maxX - minX + 1, bh = maxY - minY + 1;
                if (bw < 4 || bh < 4) return null;

                var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
                tex.filterMode = FilterMode.Point;
                var px = new Color32[width * height];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 0);

                var map = MapBox.instance;

                // 【2026-12-05 · A5 长宽比修正】原来固定把城市包围盒铺满整个 190×120 画布，
                //   长条国家会被横向拉扁（用户反馈「糊/失真」的一半原因在此）。
                //   现在按包围盒真实比例居中铺一块（letterbox），空白留透明 —— 比例守恒，不再拉伸。
                float mapAspect = (float)bw / bh;
                float canvasAspect = (float)width / height;
                int drawW = width, drawH = height;
                if (mapAspect > canvasAspect) { drawH = Mathf.Max(1, Mathf.RoundToInt(width / mapAspect)); }
                else { drawW = Mathf.Max(1, Mathf.RoundToInt(height * mapAspect)); }
                int offX = Mathf.Max(0, (width - drawW) / 2);
                int offY = Mathf.Max(0, (height - drawH) / 2);

                for (int py = 0; py < drawH; py++)
                {
                    int ty = minY + (int)((float)py / drawH * bh);
                    for (int pxi = 0; pxi < drawW; pxi++)
                    {
                        int tx = minX + (int)((float)pxi / drawW * bw);
                        WorldTile tile = null;
                        try { tile = map.GetTile(tx, ty); } catch (Exception) { }
                        if (tile == null || tile.zone == null) continue;
                        var city = tile.zone.city;
                        if (city == null) continue;
                        Color col;
                        if (!TryColorOf(city, cities, colors, out col)) continue;
                        px[(py + offY) * width + (pxi + offX)] = col;
                    }
                }

                tex.SetPixels32(px);
                tex.Apply(false, false);
                if (_cache != null) { try { UnityEngine.Object.Destroy(_cache); } catch (Exception) { } }
                _cache = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
                _cacheKey = key;
                return _cache;
            }
            catch (Exception) { return null; }
        }

        private static bool TryColorOf(City city, List<City> cities, List<Color> colors, out Color col)
        {
            col = default(Color);
            for (int i = 0; i < cities.Count; i++)
            {
                if (cities[i] == city) { col = colors[i]; return true; }
            }
            return false;
        }
    }
}

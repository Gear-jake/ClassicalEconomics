using System;
using System.Collections.Generic;
using EconomyMod.Core.Data;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core.Control
{
    /// <summary>
    /// 【R2 · 城市控制力】EU5 式「离首都越远、统治越弱」模型。
    ///
    /// 【口径变更 · 用户已拍板】原计划书写的是「BFS 跳数衰减」，实机验证后**改为到首都的格距衰减**：
    ///   BFS 在同岛 80 格邻接阈值下，几乎所有城市彼此都是「1 跳」→ 整张图一个颜色，梯度根本看不出来
    ///   （经济新生 <c>EstateEngine.ComputeCityProximity</c> 里为此专门改过，注释留在源码里）。
    ///   本工程直接采用已验证的**距离衰减**：
    ///
    ///     proximity = clamp(100 − dist_to_capital × decay_per_tile, 0, 100)
    ///     control   = clamp(proximity × 0.0075 + base + modifiers, 0.05, 1.0)
    ///
    /// 【修正项现状】计划书的「忠诚 ±0.05 / 驻军 ±0.05 / 动乱 −0.05」三项：
    ///   0.51 的 <c>CityData</c> / <c>BaseObjectData</c> 上**不存在** loyalty / unrest / garrison 字段
    ///   （已逐文件核实），所以三项修正恒为 0，只走 proximity 主项。
    ///   等原版提供可读字段（或本工程自己采集）再接 —— 不编造字段名。
    ///
    /// 性能纪律：每年每国算一次；结果缓存进 <see cref="CityEconomyData.Control"/>，
    ///   <see cref="EconomyMod.Core.Treasury.TreasuryEngine.ControlOf"/> 逐城读取（R1 已接好，本次自然生效）。
    ///   全程 try/catch，任何异常只记日志。
    /// </summary>
    internal static class ControlEngine
    {
        /// <summary>控制力钳制下限（跳到不可达/极远城市也不会归零）。</summary>
        internal const float MinControl = 0.05f;

        /// <summary>控制力钳制上限（首都恒 1.0）。</summary>
        internal const float MaxControl = 1.0f;

        /// <summary>proximity → control 的斜率（proximity 100 → +0.75）。</summary>
        internal const float ProximitySlope = 0.0075f;

        /// <summary>最近一次批量计算的游戏年（缓存键：同一年不重算）。</summary>
        private static int _lastYear = int.MinValue;

        /// <summary>年度批处理：算出每国每城的控制力。<b>受 <c>control_enabled</c> 门控。</b></summary>
        /// <returns>是否真的算了（false = 被开关挡下或没有可算的城市）。</returns>
        internal static bool ComputeAll()
        {
            var cfg = UnrestConfig.Instance;
            if (!cfg.EconReworkEnabled || !cfg.ControlEnabled) return false;

            try
            {
                if (World.world == null || World.world.kingdoms == null) return false;
                if (World.world.cities == null || World.world.cities.Count == 0) return false;

                int year = EconomyMod.EconomyModMain.GetCurrentGameYear();
                // 缓存键含年号：同一年内重复调用直接跳过（年度路径一年只走一次）
                if (year == _lastYear) return true;
                _lastYear = year;

                var kingdoms = GameHelpers.KingdomSnapshot();
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null) continue;
                    try { ComputeKingdom(k, cfg); }
                    catch (Exception) { /* 单国失败不影响其它国 */ }
                }

                if (cfg.LogToWorldLog) LogSnapshot(cfg);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[经济] 控制力计算异常: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// 算一国：首都恒 1.0；其余城市按到首都的格距衰减。
        /// 读不到首都 tile 的城市保持 <see cref="CityEconomyData.Control"/> 原值（R0 起为 1.0 = 中性）。
        /// </summary>
        private static void ComputeKingdom(Kingdom kingdom, UnrestConfig cfg)
        {
            var cities = kingdom.cities;
            if (cities == null || cities.Count == 0) return;

            WorldTile capitalTile = null;
            try
            {
                if (kingdom.capital != null) capitalTile = kingdom.capital.getTile();
            }
            catch (Exception) { }

            for (int i = 0; i < cities.Count; i++)
            {
                try
                {
                    City c = cities[i];
                    if (c == null || c.data == null) continue;
                    if (!c.isAlive()) continue;

                    // 首都恒 1.0（EU5 口径）
                    if (c == kingdom.capital)
                    {
                        SetControl(c, MaxControl);
                        continue;
                    }

                    if (capitalTile == null) continue;   // 读不到首都 → 保持中性 1.0

                    WorldTile t = null;
                    try { t = c.getTile(); } catch (Exception) { }
                    if (t == null) continue;

                    float dist = 0f;
                    try { dist = Toolbox.DistTile(t, capitalTile); } catch (Exception) { }

                    SetControl(c, ControlFromDistance(dist, cfg));
                }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 核心公式（门禁 <c>Test-ControlEngine</c> 对这段做源码断言）：
        ///   proximity = clamp(100 − dist × decay, 0, 100)
        ///   control   = clamp(proximity × 0.0075 + base, 0.05, 1.0)
        /// </summary>
        internal static float ControlFromDistance(float dist, UnrestConfig cfg)
        {
            if (cfg == null) return MaxControl;
            if (dist < 0f) dist = 0f;

            float decay = cfg.ControlDecayPerTile;
            if (decay < 0f) decay = 0f;

            float proximity = 100f - dist * decay;
            if (proximity > 100f) proximity = 100f;
            if (proximity < 0f) proximity = 0f;

            float control = proximity * ProximitySlope + cfg.ControlBase;
            if (control > MaxControl) control = MaxControl;
            if (control < MinControl) control = MinControl;
            return control;
        }

        private static void SetControl(City c, float v)
        {
            var data = CityEconomy.Of(c);
            if (data == null) return;
            data.Control = v;
        }

        /// <summary>verbose 诊断行：城市控制力分布（实机验收证据）。</summary>
        private static void LogSnapshot(UnrestConfig cfg)
        {
            try
            {
                var cities = World.world.cities.list;
                if (cities == null) return;
                int n = 0;
                float sum = 0f, min = 1f, max = 0f;
                for (int i = 0; i < cities.Count; i++)
                {
                    var d = CityEconomy.Of(cities[i]);
                    if (d == null) continue;
                    n++;
                    sum += d.Control;
                    if (d.Control < min) min = d.Control;
                    if (d.Control > max) max = d.Control;
                }
                if (n == 0) return;
                Debug.Log("[经济] 控制力 年=" + EconomyMod.EconomyModMain.GetCurrentGameYear()
                    + " 城市=" + n
                    + " 均值=" + (sum / n).ToString("F2")
                    + " 最低=" + min.ToString("F2")
                    + " 最高=" + max.ToString("F2"));
            }
            catch (Exception) { }
        }

        /// <summary>读某城当前控制力（未算过 = 1.0 中性值，越界一律按 1.0 处理）。</summary>
        internal static float ControlOf(City city)
        {
            try
            {
                var data = CityEconomy.Of(city);
                float c = data != null ? data.Control : MaxControl;
                if (c <= 0f || c > MaxControl) return MaxControl;
                return c;
            }
            catch (Exception)
            {
                return MaxControl;
            }
        }

        /// <summary>世界卸载 / 新地图 / 总开关关闭：清空年度缓存（下一局重新算）。</summary>
        internal static void Reset()
        {
            _lastYear = int.MinValue;
        }
    }
}

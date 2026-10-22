using System;
using System.Collections.Generic;
using EconomyMod.Core.Compat;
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
    ///
    /// 【2026-10-19 · 衰减曲线放缓 · 用户：「不要下限62%，而是放缓控制力衰减，
    ///  让大地图相聚千格的城市不至于跌的太狠」】
    ///
    /// ## 旧曲线的问题（实机量化，46 城那局）
    /// 旧式是**线性 + 半径截断**：`proximity = clamp(100 − dist × decay, 0, 100)`，`decay = 1.0/格`
    /// ⇒ 超过 **100 格**就恒为 0 ⇒ 全部城市压到地板 `ControlBase = 0.20`：
    ///   622 条进贡样本里 **388 条 = 0.20（62% 撞地板）**；配色上就是"首都一圈绿、其余一大片同色红橙"
    ///   —— 用户看到的"只有首都周围一圈、其余全低"就是它，**不是**相邻性坏了（本类从不读边界）。
    /// 大地图（相距上千格）下这个问题是**结构性**的：线性截断必然把远端焊死在地板上。
    ///
    /// ## 新曲线：指数衰减，永不归零
    ///
    ///     control = base + (1 − base) × exp(−dist / λ)
    ///     λ       = 100 / ControlDecayPerTile        ← 由现有配置项派生（不新增设置项）
    ///
    /// 性质（门禁逐条断言，见 tools/Test-ControlEngine.ps1）：
    ///   · **首都 = 1.0**（dist=0 ⇒ base + (1−base) = 1 ✓）；
    ///   · **严格单调递减**（exp 单调，λ>0 ✓）；**永不饱和**（exp>0 ⇒ control 恒 > base ✓）；
    ///   · **中段有值**：`ControlDecayPerTile = 1.0` ⇒ λ=100 格，于是
    ///       dist=100 ⇒ 0.20+0.80×0.368 = **0.49**；dist=300 ⇒ **0.24**；dist=1000 ⇒ **0.20**（趋近但严格大于）
    ///     —— 千格之外不再"焊死在地板上"，远端仍是一个有意义的低值而不是硬地板；
    ///   · 近端陡、远端缓（指数尾巴长）⇒ 首都周边层次清楚，远方仍有梯度 ✓。
    ///
    /// ## ⚠️ 口径声明（请勿当缺陷"修"掉）
    /// · 控制力是**相对本国/本图的连续量**，不再有"超过某半径就一刀切"的截断；
    /// · λ 由 `ControlDecayPerTile` 派生：调大该值 ⇒ λ 变小 ⇒ 衰减更快（语义与旧配置一致，仍是"每格衰减强度"）；
    /// · 仍然**不读任何相邻性**（纯 `Toolbox.DistTile` 欧氏格距）、确定性（无随机）、缓存沿用年键。
    /// </summary>
    internal static class ControlEngine
    {
        /// <summary>控制力钳制下限（指数曲线恒 &gt; base，此值只作极端兜底）。</summary>
        internal const float MinControl = 0.05f;

        /// <summary>控制力钳制上限（首都恒 1.0）。</summary>
        internal const float MaxControl = 1.0f;

        /// <summary>
        /// 【旧式遗留常量】proximity → control 的斜率。
        /// 【2026-10-19】线性公式已换成指数曲线，本常量**不再参与计算**，保留仅为兼容可能的外部引用/门禁锚点。
        /// </summary>
        internal const float ProximitySlope = 0.0075f;

        /// <summary>
        /// 指数衰减的**参照尺度**：λ 由"本国最远城市距离"锚定，使最远城市恰好落在
        /// <see cref="TargetFarthest"/>（默认 0.50）上 ⇒ 无论地图多大，梯度都**铺满本国疆域**且远端有中段值。
        /// 再除以 <c>ControlDecayPerTile</c>：该配置越大 ⇒ λ 越小 ⇒ 衰减越快（语义与旧配置一致）。
        /// </summary>
        internal const float ExpScaleTiles = 100f;

        /// <summary>最远城市的目标控制力（中段值，&gt; base 0.20 且 &gt; 验收线 0.40）。</summary>
        internal const float TargetFarthest = 0.50f;

        /// <summary>跨度下限（格）：防止"只有一座城"或极紧凑小国把 λ 压到 0 ⇒ 近邻城市瞬间跌到 base。</summary>
        internal const float MinSpanTiles = 50f;

        /// <summary>最近一次批量计算的游戏年（缓存键：同一年不重算）。</summary>
        private static int _lastYear = int.MinValue;

        /// <summary>年度批处理：算出每国每城的控制力。<b>受 <c>control_enabled</c> 门控。</b></summary>
        /// <returns>是否真的算了（false = 被开关挡下或没有可算的城市）。</returns>
        internal static bool ComputeAll()
        {
            // 【兼容模式 P1-c · 2026-10-22】用户口径：「帝盒自己有控制力之类的东西，我们自己只显示颜色等」。
            //   ⇒ 兼容模式下**不再计算/写入我们自己的控制力模型**（`CityEconomyData.Control` 保持中性 1.0，
            //   显示层由后续 CompatMetrics 从帝盒 `AdministrativeControlSystem.Get(city)` 填充颜色）。
            if (CompatMode.Active) return false;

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

                // 【道路连接 ②③】年度先刷新每城"路岛"缓存（只读；含 Frontiers 弱检测）。
                //   顺序：本方法在 AnnualEconomy 里**先于** NationalMarket.RunYear 执行 ⇒
                //   必须在这里也填一次（年键短路 ⇒ 贸易侧再调是空操作）。
                try { RoadLink.ComputeAll(); } catch (Exception) { }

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
        /// 算一国：首都恒 1.0；其余城市按到首都的格距**指数衰减**（见类注释）。
        /// 读不到首都 tile 的城市保持 <see cref="CityEconomyData.Control"/> 原值（R0 起为 1.0 = 中性）。
        ///
        /// 【2026-10-19】先扫一遍求本国最远城市距离（同一批遍历，零额外开销），
        /// 用它把 λ 锚定成"最远城市 ≈ <see cref="TargetFarthest"/>" ⇒ 梯度铺满本国疆域。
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

            // 第 1 遍：本国最远城市距离（决定 λ）
            float maxDist = 0f;
            if (capitalTile != null)
            {
                for (int i = 0; i < cities.Count; i++)
                {
                    try
                    {
                        City c = cities[i];
                        if (c == null || c.data == null) continue;
                        if (!c.isAlive() || c == kingdom.capital) continue;
                        WorldTile t = null;
                        try { t = c.getTile(); } catch (Exception) { }
                        if (t == null) continue;
                        float d = 0f;
                        try { d = Toolbox.DistTile(t, capitalTile); } catch (Exception) { }
                        if (d > maxDist) maxDist = d;
                    }
                    catch (Exception) { }
                }
            }
            float lambda = LambdaTiles(maxDist, cfg);

            // 第 2 遍：逐城落值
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

                    // 【道路连接 ②】有路通首都 ⇒ +RoadLink.ControlBonus；无路 ⇒ +0。
                    //   加成一律走 WithBonus(...) 的**统一封顶**（投入+建筑+道路 ≤ RoadLink.BonusCapTotal）
                    float roadBonus = 0f;
                    try { roadBonus = RoadLink.ControlBonusFor(c); } catch (Exception) { roadBonus = 0f; }
                    SetControl(c, WithBonus(ControlFromDistance(dist, lambda, cfg), roadBonus));
                }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 指数尺度 λ：让**最远城市**恰好落在 <see cref="TargetFarthest"/>。
        ///
        ///     base + (1 − base) · exp(−span / λ) = TargetFarthest
        ///   ⇒ λ = span / ln( (1 − base) / (TargetFarthest − base) )
        ///
        /// 再按配置缩放：λ /= ControlDecayPerTile（该值越大 ⇒ λ 越小 ⇒ 衰减越快，语义与旧配置一致）。
        /// span 取 max(实际最远距离, <see cref="MinSpanTiles"/>) 防止小国把 λ 压到 0。
        /// 分母非法（TargetFarthest ≤ base 等）时退化为 span/1，绝不产生 0/∞/NaN。
        ///
        /// 性质（门禁逐条断言）：首都=1.0；严格单调递减；**永不饱和**（恒 &gt; base）；
        /// 任意跨度（含 1000 格）下最远城市都 ≈ TargetFarthest（0.50 ≥ 验收线 0.40）。
        /// </summary>
        internal static float LambdaTiles(float span, UnrestConfig cfg)
        {
            float baseControl = cfg != null ? cfg.ControlBase : 0.20f;
            if (baseControl < 0f) baseControl = 0f;
            if (baseControl > MaxControl) baseControl = MaxControl;

            float s = span > MinSpanTiles ? span : MinSpanTiles;
            if (s < 0.0001f) s = 0.0001f;

            // λ = s / ln((1-base)/(target-base))；target 必须严格大于 base 才可解
            float target = TargetFarthest;
            if (target <= baseControl + 0.0001f) target = baseControl + 0.0001f;
            if (target >= MaxControl) target = MaxControl - 0.0001f;

            float ratio = (MaxControl - baseControl) / (target - baseControl);
            float k = (float)Math.Log(ratio);            // ratio > 1 ⇒ k > 0
            if (k < 0.0001f) k = 0.0001f;

            float lambda = s / k;

            // 配置缩放：decay 越大衰减越快
            float decayCfg = cfg != null ? cfg.ControlDecayPerTile : 1f;
            if (decayCfg < 0.0001f) decayCfg = 0.0001f;
            lambda = lambda / decayCfg;

            if (lambda < 0.0001f) lambda = 0.0001f;
            if (float.IsNaN(lambda) || float.IsInfinity(lambda)) lambda = s;
            return lambda;
        }

        /// <summary>
        /// 核心公式（门禁 <c>Test-ControlEngine</c> 对这段做源码断言）：
        ///
        ///     control = base + (1 − base) × exp(−dist / λ)
        ///
        /// · `dist = 0`（首都）⇒ 恰为 1.0；
        /// · `dist → ∞` ⇒ 趋近 `base` 但**严格大于**（指数尾巴永不为 0）⇒ 千格之外不撞硬地板；
        /// · λ 由 <see cref="LambdaTiles"/> 给出（= ExpScaleTiles / ControlDecayPerTile）；
        /// · 严格单调递减（exp 单调，λ &gt; 0）；纯距离函数，不读相邻性，无随机。
        /// </summary>
        internal static float ControlFromDistance(float dist, float lambda, UnrestConfig cfg)
        {
            if (cfg == null) return MaxControl;
            if (dist < 0f) dist = 0f;
            if (lambda < 0.0001f) lambda = 0.0001f;

            float baseControl = cfg.ControlBase;
            if (baseControl < 0f) baseControl = 0f;
            if (baseControl > MaxControl) baseControl = MaxControl;

            // 指数衰减：控制力从 1.0 平滑收敛到 base，永不归零、永不硬截断
            float control = baseControl + (MaxControl - baseControl) * (float)Math.Exp(-dist / lambda);

            if (control > MaxControl) control = MaxControl;
            if (control < MinControl) control = MinControl;
            return control;
        }

        /// <summary>
        /// **统一加成入口**（门禁 <c>Test-RoadLink</c> 对本段做源码断言）。
        ///
        ///     final = clamp(距离值 + bonus, MinControl, MaxControl)，且 bonus ≤ RoadLink.BonusCapTotal
        ///
        /// 设计约束：
        /// · **只有一个封顶**（`投入 + 建筑 + 道路 ≤ 0.60`），不另开上限；
        /// · 首都仍走 <see cref="MaxControl"/>（1.0）⇒ 首都永远是唯一满值；
        /// · **没有加成时与纯距离曲线逐位一致** ⇒「无加成时远端可以到 0」的语义不被本函数破坏；
        /// · bonus 为 NaN/∞ 一律当 0，绝不让加成污染控制力。
        /// </summary>
        internal static float WithBonus(float distControl, float bonus)
        {
            if (float.IsNaN(bonus) || float.IsInfinity(bonus)) bonus = 0f;
            if (bonus < 0f) bonus = 0f;
            if (bonus > RoadLink.BonusCapTotal) bonus = RoadLink.BonusCapTotal;

            float v = distControl + bonus;
            if (v > MaxControl) v = MaxControl;
            if (v < MinControl) v = MinControl;
            return v;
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
                int n = 0, atFloor = 0;
                float sum = 0f, min = 1f, max = 0f;
                float floor = cfg != null ? cfg.ControlBase : 0.20f;
                for (int i = 0; i < cities.Count; i++)
                {
                    var d = CityEconomy.Of(cities[i]);
                    if (d == null) continue;
                    n++;
                    sum += d.Control;
                    if (d.Control < min) min = d.Control;
                    if (d.Control > max) max = d.Control;
                    if (d.Control <= floor + 0.0001f) atFloor++;   // 撞地板计数（半径是否够长的直接证据）
                }
                if (n == 0) return;
                // 【2026-10-19 半径自适应】把"撞地板占比"也打出来：改动前 62%，改动后应显著下降。
                Debug.Log("[经济] 控制力 年=" + EconomyMod.EconomyModMain.GetCurrentGameYear()
                    + " 城市=" + n
                    + " 均值=" + (sum / n).ToString("F2")
                    + " 最低=" + min.ToString("F2")
                    + " 最高=" + max.ToString("F2")
                    + " 撞地板=" + atFloor + "/" + n
                    + "(" + (n > 0 ? Mathf.RoundToInt(100f * atFloor / n) : 0) + "%)"
                    + " 半径配置=" + (cfg != null && cfg.ControlDecayPerTile > 0.0001f
                        ? (100f / cfg.ControlDecayPerTile).ToString("0") : "∞") + "格");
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

using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Control
{
    /// <summary>
    /// 【道路连接 ① · 城际贸易运力因子 · 只读】
    ///
    /// 把原版**已经存在**的道路连通性读进本模组，供 <c>NationalMarket</c> 的城际成交额使用：
    /// 买卖两城在**同一个路岛** ⇒ 因子 1.0；否则 ⇒ <see cref="NoRoadTradeFactor"/>（0.80）。
    ///
    /// ## 只读纪律（门禁 tools/Test-RoadLink.ps1 断言）
    /// **2.3.1 起口径变更**：本类自身**仍然只读**（不铺 tile）；但**同目录的
    /// <see cref="RoadBuilder"/> 会在「未检测到 Frontiers」时**负责铺路**。
    /// ⇒ 铺 tile 的调用只允许出现在 `RoadBuilder.cs` 内、且只允许出现在
    /// 「未检测到 Frontiers」闸之后（`MapAction.createRoadTile(` / `MapAction.terraformTile(`
    /// 各仅一处）；其它文件出现即越界。
    /// **`MapAction.makeRoadBetween(` 与 `.addRoads(` 仍然全仓库禁用**
    /// （原版那条 API 有 ≤20 格硬上限，远城会被静默丢弃 ⇒ 无法替代 Frontiers）。
    ///
    /// ## 原版口径（0.51.2 已核实）
    /// · 路是逐 tile 的 <c>top_type = road</c>；连通分量挂在 <c>WorldTile.road_island</c>（<c>TileIsland</c>）；
    /// · <c>TileIsland.id</c>（public readonly int）可只读 ⇒ **两城是否连通 = 代表路砖的 road_island.id 相等**；
    /// · 代表路砖：先试城心 <c>city.getTile()</c>，再试城内建筑的**门砖**（原版 <c>RoadGenerator</c> 修路
    ///   正是从 <c>building.door_tile</c> 起算，故门砖通常已是路砖），最后试建筑占位砖；
    /// · 任一环拿不到 ⇒ 该城按「无路」处理（id 记 0）。**两个 0 不构成连通**。
    ///
    /// ## 缓存纪律
    /// 年度算一次 <c>Dictionary&lt;long,int&gt;</c>（cityId → road_island.id，0 = 无路），全年只读字典；
    /// 复杂度 **O(城市数)**，**没有全图 tile 扫描**，也**不在每帧/每次刷新里调用**。
    /// 不新增存档键（纯派生量，年年重算）。
    /// </summary>
    internal static class RoadLink
    {
        /// <summary>无路时的城际贸易运力因子（同路岛 = 1.0）。内部常量：不新增对外设置项。</summary>
        internal const float NoRoadTradeFactor = 0.80f;

        /// <summary>「有路通首都」的控制力加成（并入统一封顶 <see cref="BonusCapTotal"/>）。内部常量。</summary>
        internal const float ControlBonus = 0.05f;

        /// <summary>
        /// **统一加成封顶**：`投入 + 建筑 + 道路` 三项合计不得超过此值（**只此一个上限**，不许另开）。
        /// 首都仍是唯一的 1.0；**没有任何加成时，远端城市仍可到 0**（本封顶不引入地板）。
        /// </summary>
        internal const float BonusCapTotal = 0.60f;

        /// <summary>cityId → road_island.id（0 = 无路）。年度填充，全年只读。</summary>
        private static readonly Dictionary<long, int> _cityIsland = new Dictionary<long, int>();

        private static int _lastYear = int.MinValue;

        /// <summary>
        /// 弱检测结果：本会话是否发现 Frontiers。
        /// **它决定我们铺不铺路**（true ⇒ <see cref="RoadBuilder"/> 整套不跑、一条 tile 都不碰；
        /// false ⇒ 由我们兜底铺路）。日志与城市面板文案也据此切换。
        /// </summary>
        internal static bool FrontiersDetected { get; private set; }

        private static bool _frontierProbed;

        /// <summary>
        /// 【D1 必修】类型初始化时**立刻**探测一次。
        /// 原因：<see cref="RoadBuilder.Tick"/> 由每帧 <c>Update()</c> 驱动，而
        /// <see cref="ComputeAll"/> 只在**年度**入口跑且有年键早退 ⇒ 若只在 ComputeAll 里探测，
        /// 「读档 → 第一次跨年」这段窗口里 <see cref="FrontiersDetected"/> 恒为 false，
        /// 装了 Frontiers 的玩家会被我们抢先铺路（违反「检测到 ⇒ 一条 tile 都不碰」）。
        /// 静态构造发生在**首次访问本类型任何成员之前**，`Tick()` 的第一行闸因此才可靠。
        /// </summary>
        static RoadLink()
        {
            try { ProbeFrontiersOnce(); } catch (Exception) { }
        }

        /// <summary>本年诊断：有路城数 / 总城数（实机证据用）。</summary>
        internal static int RoadCities { get; private set; }

        internal static int TotalCities { get; private set; }

        /// <summary>
        /// 年度批处理：刷新每城的路岛缓存。由 <c>NationalMarket.RunYear</c> 在每年开头调用一次
        /// （与贸易同生命周期 ⇒ 不受控制力开关影响）。
        /// </summary>
        /// <returns>是否真的算了（false = 没有可读的城市）。</returns>
        internal static bool ComputeAll()
        {
            try
            {
                if (World.world == null || World.world.cities == null) return false;
                var cities = World.world.cities.list;
                if (cities == null || cities.Count == 0) return false;

                int year = EconomyMod.EconomyModMain.GetCurrentGameYear();
                if (year == _lastYear) return true;      // 同一年不重算

                ProbeFrontiersOnce();

                _cityIsland.Clear();
                int withRoad = 0, total = 0;
                for (int i = 0; i < cities.Count; i++)
                {
                    City c = null;
                    try { c = cities[i]; } catch (Exception) { }
                    if (c == null || c.data == null) continue;
                    try { if (!c.isAlive()) continue; } catch (Exception) { continue; }

                    long id = 0L;
                    try { id = c.data.id; } catch (Exception) { id = 0L; }
                    if (id == 0L) continue;

                    int island = 0;
                    try { island = IslandOf(c); } catch (Exception) { island = 0; }
                    _cityIsland[id] = island;

                    total++;
                    if (island > 0) withRoad++;
                }

                _lastYear = year;
                RoadCities = withRoad;
                TotalCities = total;

                // 两种模式的年度统计行（②③ 之后：未装 Frontiers 时由 RoadBuilder 兜底铺路）
                if (FrontiersDetected)
                {
                    Debug.Log("[ClassicalEconomics] 道路：检测到 Frontiers（由它负责铺路），本模组不铺路"
                        + "；有路城数=" + withRoad + "/" + total);
                }
                else
                {
                    // 本年增量（取完即清零；原件 Survey 口径：Laid/Bridged/Planned/NoWay/Felled）
                    int laid = 0, bridged = 0, planned = 0, noWay = 0, felled = 0;
                    try { RoadBuilder.TakeYearly(out laid, out bridged, out planned, out noWay, out felled); } catch (Exception) { }
                    int pending = total - withRoad;
                    if (pending < 0) pending = 0;
                    Debug.Log("[ClassicalEconomics] 道路：未检测到 Frontiers，本模组负责铺路（本年新建 "
                        + laid + " 格，填沙 " + bridged + " 格，砍树/矿 " + felled + " 处，已规划路线 "
                        + planned + " 条，无路可走 " + noWay + " 次，剩余 " + pending + " 城待连）"
                        + "；有路城数=" + withRoad + "/" + total);
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[经济] 道路连通性计算异常: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// 城际贸易运力因子：两城在同一路岛 ⇒ 1.0，否则 <see cref="NoRoadTradeFactor"/>。
        /// 任何异常/取不到值 ⇒ 返回 1.0（中性）⇒ **绝不影响守恒**。
        /// </summary>
        internal static float TradeFactor(City pA, City pB)
        {
            try
            {
                if (pA == null || pB == null) return 1f;
                int a = CachedIsland(pA);
                int b = CachedIsland(pB);
                // 0 = 无路：两个"无路"**不**构成连通
                if (a > 0 && b > 0 && a == b) return 1f;
                return NoRoadTradeFactor;
            }
            catch (Exception) { return 1f; }
        }

        /// <summary>读缓存；缓存未命中（如当年新建城）才回退到即时读取一次（仍只读）。</summary>
        private static int CachedIsland(City pCity)
        {
            try
            {
                long id = 0L;
                try { id = pCity.data.id; } catch (Exception) { id = 0L; }
                if (id != 0L)
                {
                    int cached;
                    if (_cityIsland.TryGetValue(id, out cached)) return cached;
                }
                return IslandOf(pCity);
            }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// 【道路连接 ②】控制力加成：该城**有路通本国首都** ⇒ <see cref="ControlBonus"/>，否则 0。
        /// 首都自身视为「通」。加成最终由 <c>ControlEngine.WithBonus</c> 并入统一封顶。
        /// </summary>
        internal static float ControlBonusFor(City pCity)
        {
            try
            {
                if (pCity == null) return 0f;
                return HasRoadToCapital(pCity) ? ControlBonus : 0f;
            }
            catch (Exception) { return 0f; }
        }

        /// <summary>该城是否与本国首都在同一路岛（面板显示 / 诊断用）。</summary>
        internal static bool HasRoadToCapital(City pCity)
        {
            try
            {
                if (pCity == null || pCity.data == null) return false;
                Kingdom k = null;
                try { k = pCity.kingdom; } catch (Exception) { }
                if (k == null || k.capital == null) return false;
                if (k.capital == pCity) return true;          // 首都自身视为"通"
                int a = CachedIsland(pCity);
                int b = CachedIsland(k.capital);
                return a > 0 && b > 0 && a == b;              // 两个 0 不构成连通
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 【道路连接 ③】Frontiers **弱检测**（只在文件层探测，**不 using 它的命名空间、不反射它的类型**）。
        ///
        /// **判据 = `mod.json` 存在**（NML 的启用约定：`mod.json.close` = 已安装但**被禁用**）。
        /// ⇒ "装了但关掉" 必须判为**未启用**，由我们兜底铺路（这正是用户 21:34 的状态）。
        /// 旧写法"`mod.json` 或 `Frontiers.dll`"会把禁用态误判为启用 ⇒ 我们既不铺、它也不铺（双输）。
        ///
        /// 同时扫两个根（NML 的两处安装位置都可能）：
        ///   `<game>\Mods\<name>\mod.json`
        ///   `<game>\worldbox_Data\StreamingAssets\mods\<name>\mod.json`
        ///
        /// 检测失败（任何异常）一律当「未启用」。只探测一次，避免每年读盘。
        /// </summary>
        private static void ProbeFrontiersOnce()
        {
            if (_frontierProbed) return;
            _frontierProbed = true;
            bool found = false;
            string hitPath = "";
            try
            {
                string gameRoot = null;
                try { gameRoot = System.IO.Path.GetDirectoryName(Application.dataPath); } catch (Exception) { }
                if (!string.IsNullOrEmpty(gameRoot))
                {
                    string[] roots = new string[]
                    {
                        System.IO.Path.Combine(gameRoot, "Mods"),
                        System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.Combine(gameRoot, "worldbox_Data"), "StreamingAssets"), "mods")
                    };
                    for (int i = 0; i < roots.Length; i++)
                    {
                        if (string.IsNullOrEmpty(roots[i])) continue;
                        string modJson = System.IO.Path.Combine(System.IO.Path.Combine(roots[i], "Frontiers"), "mod.json");
                        if (System.IO.File.Exists(modJson)) { found = true; hitPath = modJson; break; }
                    }
                    if (!found) hitPath = System.IO.Path.Combine(roots[0], System.IO.Path.Combine("Frontiers", "mod.json"));
                }
            }
            catch (Exception) { found = false; }

            FrontiersDetected = found;
            if (found)
            {
                // 判据写进日志，便于实机核对（Lead 要求：说清看的是哪条路径）
                Debug.Log("[ClassicalEconomics] 道路：检测到 Frontiers 已启用（由它负责铺路），本模组不铺路；判据="
                    + hitPath);
            }
            else
            {
                // 未检测到（含"装了但被禁用"）⇒ 由本模组兜底铺路（RoadBuilder 负责）。
                // 年度统计行由 RoadLink.ComputeAll 给出（本年新建/填沙/砍伐/规划/无路可走/待连）。
                Debug.Log("[ClassicalEconomics] 道路：未检测到 Frontiers 已启用（本模组负责铺路）；判据=找不到 "
                    + hitPath);
            }
        }

        /// <summary>
        /// 取一城的「路岛 id」：城心 → 建筑门砖 → 建筑占位砖，逐级尝试；都拿不到返回 0。
        /// 全程**只读** <c>road_island</c>，不改任何状态。
        /// </summary>
        private static int IslandOf(City pCity)
        {
            // 1) 城心
            try
            {
                var center = pCity.getTile();
                int v = IslandOfTile(center);
                if (v > 0) return v;
            }
            catch (Exception) { }

            // 2) 门砖（原版修路起点）；3) 占位砖
            try
            {
                var buildings = pCity.buildings;
                if (buildings == null) return 0;
                for (int i = 0; i < buildings.Count; i++)
                {
                    Building b = null;
                    try { b = buildings[i]; } catch (Exception) { continue; }
                    if (b == null) continue;

                    try
                    {
                        int v = IslandOfTile(b.door_tile);
                        if (v > 0) return v;
                    }
                    catch (Exception) { }

                    try
                    {
                        var tiles = b.tiles;
                        if (tiles == null) continue;
                        for (int j = 0; j < tiles.Count; j++)
                        {
                            int v = IslandOfTile(tiles[j]);
                            if (v > 0) return v;
                        }
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return 0;
        }

        /// <summary>读单块砖的路岛 id（0 = 不是路砖 / 不在任何路岛）。</summary>
        private static int IslandOfTile(WorldTile pTile)
        {
            try
            {
                if (pTile == null) return 0;
                var island = pTile.road_island;
                if (island == null) return 0;
                return island.id;
            }
            catch (Exception) { return 0; }
        }

        /// <summary>世界卸载 / 新地图：清空年度缓存。</summary>
        internal static void Reset()
        {
            _lastYear = int.MinValue;
            _cityIsland.Clear();
            RoadCities = 0;
            TotalCities = 0;
            try { RoadBuilder.Reset(); } catch (Exception) { }
        }    }
}

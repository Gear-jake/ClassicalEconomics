using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Control
{
    /// <summary>
    /// 【道路连接 · 兜底建路】**逐行照抄** Frontiers 的 `Roads` 建路系统。
    ///
    /// 原件溯源（可复核）：`&lt;game&gt;\Mods\Frontiers\Frontiers.dll`（502KB 预编译）反编译到
    /// `E:\code\new\工程\_refs\frontiers-decomp\Frontiers\`（33 个 .cs，仓库外）；
    /// `Walls.cs` 内 `internal static class Roads` = 原件；驱动 `UpdatePostfix` / `VisitNext`；
    /// `IsFellable` / `Fell` 见下方各自注释。逐行对照表见 `docs/设计-道路连接.md`。
    ///
    /// ## 唯一的不同（用户要求，不算加机制）
    /// 只有「未检测到 Frontiers」时才运行整套：`Tick()` 第一行 `if (RoadLink.FrontiersDetected) return;`。
    /// 检测到（含"装了但被禁用"，见 `RoadLink` 的 `mod.json` 判据）⇒ 整套不跑、一条 tile 都不碰。
    ///
    /// ## 照抄要点（每条都被 tools/Test-RoadLink.ps1 逐值断言）
    /// · **驱动**（原件 `UpdatePostfix`）：carry 累加器 `_carry += pElapsed × 城数`，
    ///   `while (_carry >= 1 && _frameVisits < 48)` 每帧最多 48 次访问，`_carry` 上限 = 城数；
    ///   `VisitNext` = `_cursor = (_cursor + 1) % count` 轮转 ⇒ **每城约 1 次/秒**。
    /// · **驱动闸**：`world == null || world.isPaused() || world.cities == null || world.tiles_list == null` → return；
    ///   **世界身份键 = `world.map_stats`**（变了就 `ClearAll()`）。
    /// · **时钟**：一律 `World.world.getCurWorldTime()`（游戏时间，暂停/倍速天然正确）。
    /// · **Visit 闸**：`!capital.isCapitalCity() || kingdom == null || capital.isInDanger()` → return
    ///   （原件还有 `!Settings.Roads || !CoreMode`，那是它自家开关，我们没有对应项 ⇒ 跳过并注明）。
    /// · **A\***：`Margin 24` / 5 槽涉水 ≤ `MaxBridge 4` / `MaxCells 2e6` / `MaxPops 4e5` /
    ///   代价 路0.4·田3·建筑1.5·浅水4·其它1 / **`Heur = 0.4 × 曼哈顿`**（原件原样）。
    /// · **Door**：城门朝对方（我们的等价物：建筑门砖中最近对方城心者）→ **回落 `c.getTile(false)`**。
    /// · **Lay**：每次 ≤ `PerVisit 6` 格；遇水先填沙（`Bridged++`）；**先砍后铺**（`Fell` → `createRoadTile`）。
    /// · **计数**：`Laid / Bridged / Planned / NoWay / Felled` 五个，照原件 `Survey()` 口径。
    ///
    /// ## 跳过（原件有、我们不适用，理由在此）
    /// · `_painting`：它自家城墙重入锁（我们没有城墙系统）；
    /// · `Visit(city, Plan, now)` 的 `Plan` 参数：对 Roads 无用；
    /// · `Settings.Roads` / `CoreMode`：它自家设置开关。
    /// </summary>
    internal static class RoadBuilder
    {
        // ── 照抄常量（原件 Walls.cs:1213-1223）────────────────────────────────
        internal const int MaxBridge = 4;
        internal const int PerVisit = 6;
        internal const int Margin = 24;
        internal const double PlanEvery = 20.0;
        internal const double Relay = 600.0;

        /// <summary>每帧最多访问次数（原件 `_frameVisits &lt; 48`）。</summary>
        internal const int MaxVisitsPerFrame = 48;

        /// <summary>A* 单元数上限（原件字面量 2000000）。</summary>
        internal const int MaxCells = 2000000;

        /// <summary>A* 弹出节点数上限（原件字面量 400000）。</summary>
        internal const int MaxPops = 400000;

        /// <summary>涉水状态槽位数（原件 * 5 + run）。</summary>
        internal const int WaterRuns = 5;

        // ── 代价表（原件 StepCost）───────────────────────────────────────────
        internal const float CostRoad = 0.4f;
        internal const float CostField = 3f;
        internal const float CostBuilding = 1.5f;
        internal const float CostWater = 4f;
        internal const float CostPlain = 1f;

        /// <summary>启发式系数（原件 `Heur` = 0.4 × 曼哈顿）。</summary>
        internal const float HeurFactor = 0.4f;

        /// <summary>路线簿记（照抄原件 `Route`）。纯内存派生，不写存档键。</summary>
        private sealed class Route
        {
            public long From;
            public long To;
            public List<WorldTile> Path;
            public int Next;
            public int Fails;
            public double At;
            public bool Done;
            public bool Failed;
            public bool NoWay;
        }

        private static readonly Dictionary<long, Route> _routes = new Dictionary<long, Route>();
        private static readonly Dictionary<long, double> _planAt = new Dictionary<long, double>();

        private static float[] _cost = new float[0];
        private static int[] _came = new int[0];
        private static readonly List<long> _heap = new List<long>();
        private static readonly List<float> _heapF = new List<float>();

        // ── 驱动状态（照抄原件 UpdatePostfix）────────────────────────────────
        private static float _carry;
        private static int _cursor;
        private static int _frame = -1;
        private static int _frameVisits;

        /// <summary>世界身份键（原件用 `world.map_stats` 引用比较）。</summary>
        private static MapStats _worldStats;

        // ── 计数（照抄原件 Survey 口径）──────────────────────────────────────
        internal static int Laid { get; private set; }
        internal static int Bridged { get; private set; }
        internal static int Planned { get; private set; }
        internal static int NoWay { get; private set; }
        internal static int Felled { get; private set; }

        /// <summary>每帧入口（由 <c>EconomyModMain.Update()</c> 调用）。</summary>
        internal static void Tick()
        {
            // ★ 我们唯一的不同：检测到 Frontiers（含被禁用）⇒ 整套不跑、一条 tile 都不碰
            if (RoadLink.FrontiersDetected) return;

            try
            {
                MapBox world = World.world;
                // 原件闸：world 空 / 暂停 / 无城 / 无 tile 表 ⇒ return（暂停时不推进 = 与原版世界逻辑等价）
                if (world == null || world.isPaused() || world.cities == null || world.tiles_list == null) return;

                // 世界身份键：变了就清空簿记（原件做法；同时解决跨局 WorldTile 泄漏）
                if (world.map_stats != _worldStats)
                {
                    _worldStats = world.map_stats;
                    ClearAll();
                }

                if (Time.frameCount != _frame)
                {
                    _frame = Time.frameCount;
                    _frameVisits = 0;
                }

                var list = world.cities.list;
                if (list == null || list.Count == 0) return;

                // 原件：_carry += pElapsed * (float)list.Count / 1f;   ⇒ 每城约 1 次/秒
                _carry += Time.deltaTime * (float)list.Count;
                double now = world.getCurWorldTime();
                while (_carry >= 1f && _frameVisits < MaxVisitsPerFrame)
                {
                    _carry -= 1f;
                    _frameVisits++;
                    VisitNext(list, now);
                }
                if (_carry > (float)list.Count) _carry = list.Count;
            }
            catch (Exception) { }
        }

        /// <summary>原件 `VisitNext`：轮转游标，一次只访问一座城。</summary>
        private static void VisitNext(List<City> cities, double now)
        {
            if (cities.Count == 0) return;
            _cursor = (_cursor + 1) % cities.Count;
            City city = cities[_cursor];
            if (city == null) return;
            Visit(city, now);
        }

        /// <summary>清空簿记（原件 `ClearAll` 只清 routes + planAt）。</summary>
        internal static void ClearAll()
        {
            _routes.Clear();
            _planAt.Clear();
        }

        /// <summary>世界卸载 / 新地图：连驱动状态与计数一起归零。</summary>
        internal static void Reset()
        {
            ClearAll();
            _carry = 0f;
            _cursor = 0;
            _frame = -1;
            _frameVisits = 0;
            _worldStats = null;
            Laid = 0;
            Bridged = 0;
            Planned = 0;
            NoWay = 0;
            Felled = 0;
        }

        /// <summary>年度取增量并清零（日志口径必须是「本年」，不能是累计）。</summary>
        internal static void TakeYearly(out int laid, out int bridged, out int planned, out int noWay, out int felled)
        {
            laid = Laid; bridged = Bridged; planned = Planned; noWay = NoWay; felled = Felled;
            Laid = 0; Bridged = 0; Planned = 0; NoWay = 0; Felled = 0;
        }

        /// <summary>原件 `Visit(City capital, Plan plan, double now)`（`Plan` 对 Roads 无用，跳过）。</summary>
        private static void Visit(City capital, double now)
        {
            if (capital == null || capital.data == null) return;

            bool isCapital = false;
            try { isCapital = capital.isCapitalCity(); } catch (Exception) { }
            // 原件：!Settings.Roads || !CoreMode || !capital.isCapitalCity() || kingdom == null || isInDanger()
            if (!isCapital) return;
            Kingdom kingdom = null;
            try { kingdom = capital.kingdom; } catch (Exception) { }
            if (kingdom == null) return;
            bool inDanger = false;
            try { inDanger = capital.isInDanger(); } catch (Exception) { }
            if (inDanger) return;                         // 首都被围不打路（原件闸）

            // 已有路线未铺完 ⇒ 继续铺（每次 ≤ PerVisit 格）
            foreach (var r in _routes.Values)
            {
                if (r.From != capital.data.id || r.Done || r.Failed || r.Path == null) continue;
                City target = null;
                try { target = World.world.cities.get(r.To); } catch (Exception) { }
                if (target != null && target.isAlive() && target.kingdom == capital.kingdom)
                {
                    Lay(r, capital);
                    return;
                }
                r.Failed = true;
            }

            // 重规划节流（原件原样，含它自己的时钟回绕保护）
            double at;
            if (_planAt.TryGetValue(capital.data.id, out at) && now < at && now >= at - 40.0) return;
            _planAt[capital.data.id] = now + PlanEvery;

            // 同国最近的、还没有路的活城
            City best = null;
            float bestSqr = float.MaxValue;
            var cities = kingdom.cities;
            if (cities == null) return;
            for (int i = 0; i < cities.Count; i++)
            {
                City c = null;
                try { c = cities[i]; } catch (Exception) { continue; }
                if (c == null || c == capital || c.data == null) continue;
                if (!c.isAlive()) continue;
                if (c.getTile(false) == null) continue;

                Route old;
                if (_routes.TryGetValue(c.data.id, out old) && old.From == capital.data.id)
                {
                    if (!old.Done && !old.Failed) continue;
                    // 失败退避：600s × 2^(Fails-1)，上限 ×32（原件 Mathf.Clamp(Fails-1,0,5)）
                    int shift = old.Fails - 1;
                    if (shift < 0) shift = 0;
                    if (shift > 5) shift = 5;
                    double wait = old.NoWay ? (Relay * (double)(1 << shift)) : Relay;
                    if (now - old.At < wait && now >= old.At) continue;
                }

                Vector2 d = c.city_center - capital.city_center;
                float sqr = d.sqrMagnitude;
                if (sqr < bestSqr) { bestSqr = sqr; best = c; }
            }
            if (best == null) return;

            WorldTile from = Door(capital, best.city_center);
            WorldTile to = Door(best, capital.city_center);

            int fails = 0;
            Route prev;
            if (_routes.TryGetValue(best.data.id, out prev) && prev.From == capital.data.id && prev.NoWay)
                fails = prev.Fails;

            var route = new Route { From = capital.data.id, To = best.data.id, At = now, Fails = fails };
            _routes[best.data.id] = route;

            if (from == null || to == null) { route.Failed = true; NoWay++; return; }

            route.Path = Find(from, to);
            if (route.Path == null)
            {
                route.Failed = true;
                route.NoWay = true;
                route.Fails++;
                NoWay++;
            }
            else
            {
                Planned++;
            }
        }

        /// <summary>
        /// 原件 `Door(City c, Vector2 toward)`：优先"朝对方那侧的城门"。
        /// ⚠️ 等价替换：原件用它自建的城墙/城门系统（`GatesOf` + 门 `Outward`）；我们没有城墙系统，
        /// 故取「该城建筑的门砖中、位置最靠近 toward 的那块」。
        /// **尾部照原件回落 `c.getTile(false)`**（没有可用门砖的城也能规划）。
        /// </summary>
        private static WorldTile Door(City c, Vector2 toward)
        {
            try
            {
                WorldTile best = null;
                float bestSqr = float.MaxValue;
                var buildings = c.buildings;
                if (buildings != null)
                {
                    for (int i = 0; i < buildings.Count; i++)
                    {
                        Building b = null;
                        try { b = buildings[i]; } catch (Exception) { continue; }
                        if (b == null) continue;
                        WorldTile t = null;
                        try { t = b.door_tile; } catch (Exception) { continue; }
                        if (t == null) continue;
                        if (t.Type.block) continue;
                        if (t.main_type != null && t.main_type.liquid) continue;

                        Vector2 d = new Vector2((float)t.x, (float)t.y) - toward;
                        float sqr = d.sqrMagnitude;
                        if (sqr < bestSqr) { bestSqr = sqr; best = t; }
                    }
                }
                if (best != null) return best;
                return c.getTile(false);                  // 原件回落
            }
            catch (Exception)
            {
                try { return c.getTile(false); } catch (Exception) { return null; }
            }
        }

        /// <summary>原件 `Lay(Route r, City capital)`：每次 ≤ PerVisit 格；遇水填沙；先砍后铺。</summary>
        private static void Lay(Route r, City capital)
        {
            int budget = PerVisit;
            try
            {
                while (budget > 0 && r.Next < r.Path.Count)
                {
                    WorldTile t = r.Path[r.Next++];
                    if (t == null) continue;

                    if (t.main_type != null && t.main_type.liquid)
                    {
                        if (HasPeople(t)) { r.Next--; break; }
                        MapAction.terraformTile(t, TileLibrary.sand, null, TerraformLibrary.draw, false);
                        Bridged++;
                    }

                    if (!t.Type.road && !t.Type.block
                        && (t.building == null || t.building.asset == null || IsFellableTile(t)))
                    {
                        if (t.building != null && IsFellableTile(t)) FellTile(t, capital);
                        MapAction.createRoadTile(t);
                        Laid++;
                        budget--;
                    }
                }
            }
            catch (Exception) { r.Failed = true; }

            if (r.Next >= r.Path.Count)
            {
                r.Done = true;
                r.At = World.world.getCurWorldTime();      // 原件：世界时间
                r.Path = null;
            }
        }

        /// <summary>原件 `Find`：tile 级 A\*（5 槽涉水状态 + 代价表 + 双上限）。</summary>
        private static List<WorldTile> Find(WorldTile from, WorldTile goal)
        {
            int x0 = Math.Max(0, Math.Min(from.x, goal.x) - Margin);
            int y0 = Math.Max(0, Math.Min(from.y, goal.y) - Margin);
            int x1 = Math.Min(MapBox.width - 1, Math.Max(from.x, goal.x) + Margin);
            int y1 = Math.Min(MapBox.height - 1, Math.Max(from.y, goal.y) + Margin);
            int w = x1 - x0 + 1;
            int h = y1 - y0 + 1;
            int cells = w * h * WaterRuns;                // 原件：× 5（涉水槽）
            if (cells > MaxCells) return null;

            if (_cost.Length < cells)
            {
                _cost = new float[cells];
                _came = new int[cells];
            }
            for (int i = 0; i < cells; i++) { _cost[i] = float.MaxValue; _came[i] = -1; }

            _heap.Clear();
            _heapF.Clear();
            int start = Index(from.x, from.y, 0, x0, y0, w);
            _cost[start] = 0f;
            Push(start, Heur(from.x, from.y, goal));

            int goalIdx = -1;
            int pops = 0;
            while (_heap.Count > 0 && pops++ < MaxPops)
            {
                int cur = Pop();
                int run = cur % WaterRuns;
                int flat = cur / WaterRuns;
                int cx = flat % w + x0;
                int cy = flat / w + y0;
                if (cx == goal.x && cy == goal.y) { goalIdx = cur; break; }

                float curCost = _cost[cur];
                WorldTile tile = World.world.GetTile(cx, cy);
                if (tile == null) continue;

                WorldTile[] nb = tile.neighbours;
                for (int i = 0; i < nb.Length; i++)
                {
                    WorldTile v = nb[i];
                    if (v == null || v.x < x0 || v.x > x1 || v.y < y0 || v.y > y1) continue;

                    bool isGoal = v == goal;
                    bool isWater;
                    float step = isGoal ? 1f : StepCost(v, out isWater);
                    if (step < 0f) continue;

                    bool liquid = !isGoal && v.main_type != null && v.main_type.liquid;
                    int nextRun = liquid ? (run + 1) : 0;
                    if (nextRun > MaxBridge) continue;

                    int idx = Index(v.x, v.y, nextRun, x0, y0, w);
                    float nc = curCost + step;
                    if (nc >= _cost[idx]) continue;
                    _cost[idx] = nc;
                    _came[idx] = cur;
                    Push(idx, nc + Heur(v.x, v.y, goal));
                }
            }
            if (goalIdx < 0) return null;

            var path = new List<WorldTile>();
            for (int i = goalIdx; i >= 0; i = _came[i])
            {
                int flat = i / WaterRuns;
                path.Add(World.world.GetTile(flat % w + x0, flat / w + y0));
                if (i == start) break;
            }
            path.Reverse();
            return path;
        }

        private static int Index(int x, int y, int run, int x0, int y0, int w)
        {
            return ((y - y0) * w + (x - x0)) * WaterRuns + run;
        }

        /// <summary>原件 `StepCost`：分支顺序与数值逐一照抄。</summary>
        private static float StepCost(WorldTile t, out bool water)
        {
            water = false;
            if (t.Type.lava || (t.Type.block && !t.Type.wall)) return -1f;
            if (t.Type.wall) return -1f;
            if (t.main_type != null && t.main_type.liquid)
            {
                if (t.main_type != TileLibrary.shallow_waters && t.main_type != TileLibrary.close_ocean) return -1f;
                water = true;
                return CostWater;
            }
            if (t.building != null && t.building.asset != null && !IsFellableTile(t)) return -1f;
            if (t.Type.road) return CostRoad;
            if (t.top_type != null && t.top_type == TopTileLibrary.field) return CostField;
            if (t.building != null) return CostBuilding;
            return CostPlain;
        }

        /// <summary>原件 `Heur`：**0.4 × 曼哈顿**（照抄原件，别改成 1.0）。</summary>
        private static float Heur(int x, int y, WorldTile goal)
        {
            return HeurFactor * (float)(Math.Abs(goal.x - x) + Math.Abs(goal.y - y));
        }

        /// <summary>原件 `HasPeople`：水里有人就不填沙（`r.Next--; break;`）。</summary>
        private static bool HasPeople(WorldTile t)
        {
            try { return t.hasUnits(); } catch (Exception) { return false; }
        }

        /// <summary>
        /// 原件 `IsFellableTile → IsFellable`：判据是 **`asset.building_type` 落在 1..7**
        /// （Tree=1, Fruits=2, Hives=3, Poops=4, Wheat=5, Plant=6, Mineral=7；
        ///  None=0 / Nature=8 / Mob=9 / Creep=10 / Civ=11 都不算）。
        /// </summary>
        private static bool IsFellableTile(WorldTile t)
        {
            try
            {
                if (t == null) return false;
                Building b = t.building;
                if (b == null || b.asset == null) return false;
                int type = (int)b.asset.building_type;
                return type >= 1 && type <= 7;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 原件 `Fell`：`isRemoved()/isOnRemove()` 双保险 → `startDestroyBuilding()`；
        /// 树(Tree=1) 给 1 木材、矿(Mineral=7) 给 1 石头；`Felled++`。
        /// </summary>
        private static bool FellTile(WorldTile t, City city)
        {
            try
            {
                if (!IsFellableTile(t)) return false;
                if (city == null) return false;
                Building b = t.building;
                if (b == null) return false;
                if (b.isRemoved() || b.isOnRemove()) return false;

                int type = (int)b.asset.building_type;
                b.startDestroyBuilding();
                // 【兼容模式 H · 2026-10-23】伐木/采矿顺手给城市仓库 +1 wood/stone 是**资源写入**
                //   ⇒ 帝盒自己有木材/石头/金属市场，兼容模式下这一处让位（不闸铺路本身：
                //   铺路是 tile 写入、不是经济；Frontiers 那条既有闸保持原样）。
                if (!Core.Compat.CompatMode.Active)
                {
                    if (type == 1) city.addResourcesToRandomStockpile("wood", 1);
                    else if (type == 7) city.addResourcesToRandomStockpile("stone", 1);
                }
                Felled++;
                return true;
            }
            catch (Exception) { return false; }
        }

        // ── 最小堆（原件 Push/Pop 语义）──────────────────────────────────────
        private static void Push(int idx, float f)
        {
            _heap.Add(idx);
            _heapF.Add(f);
            int i = _heap.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (_heapF[p] <= _heapF[i]) break;
                Swap(p, i);
                i = p;
            }
        }

        private static int Pop()
        {
            int top = (int)_heap[0];
            int last = _heap.Count - 1;
            Swap(0, last);
            _heap.RemoveAt(last);
            _heapF.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;
                if (l < _heap.Count && _heapF[l] < _heapF[m]) m = l;
                if (r < _heap.Count && _heapF[r] < _heapF[m]) m = r;
                if (m == i) break;
                Swap(i, m);
                i = m;
            }
            return top;
        }

        private static void Swap(int a, int b)
        {
            long ti = _heap[a]; _heap[a] = _heap[b]; _heap[b] = ti;
            float tf = _heapF[a]; _heapF[a] = _heapF[b]; _heapF[b] = tf;
        }
    }
}

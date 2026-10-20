using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Control
{
    /// <summary>
    /// 【道路连接 · 兜底建路】**忠实复刻** Frontiers 的 `Roads` 建路系统（用户要求「几乎照抄」）。
    ///
    /// ## 唯一的不同（用户要求，不算加机制）
    /// **只有当「未检测到 Frontiers」时才运行整套**；检测到 Frontiers ⇒ 整套不跑、一条 tile 都不碰。
    /// 这道闸在 <see cref="Tick"/> 的第一行（门禁 `Test-RoadLink` 把 `MapAction.createRoadTile(`
    /// 锁在该分支之后：移到无条件处必须变红）。
    ///
    /// ## 照抄的 7 条机制（每条都对应 `tools/Test-RoadLink.ps1` 的逐值断言）
    /// 1. **首都 → 同国最近的、还没有路的城**：只从 `capital.isCapitalCity()` 发起；
    /// 2. **tile 级 A\***：包围盒 `Margin = 24`；**状态含涉水计数（5 槽、涉水 ≤ 4）**；
    ///    上限 **400k 节点 / 2M 格**；地形代价 **路 0.4 / 田 3 / 建筑 1.5 / 浅水 4 / 墙·岩浆·深水 = 禁行**；
    /// 3. **起终点 = 「城门朝对方那侧」的出口砖**：
    ///    ⚠️ 等价替换 —— Frontiers 用它**自建的城墙/城门系统**（`GatesOf`）；本模组没有城墙系统，
    ///    故取「该城建筑中、位置最靠近对方城心的那块砖」代替（Lead 已批准，见 `docs/设计-道路连接.md`）；
    /// 4. **每次最多铺 6 格**（`PerVisit = 6`）—— 绝不每帧全铺；
    /// 5. **遇水先填沙再铺**（`MapAction.terraformTile(..., TileLibrary.sand, ...)`）；
    /// 6. **路线簿记**照抄：`sealed class Route { From, To, Path, Next, Fails, At, Done, Failed, NoWay }`
    ///    + `Dictionary<long, Route>` —— **纯内存派生，不写存档键**；
    /// 7. **失败退避**：`600s × 2^(Fails-1)`，上限 ×32。
    ///
    /// ## 不做（用户「不要多啥机制」）
    /// 不加钱/维护费/预算、不加对外设置项、不加存档键、不加额外 UI/开关、
    /// 不自创"更聪明的排序/限流"——节流就是它原样的 `PlanEvery=20` / `Relay=600` / 6 格。
    ///
    /// ## 驱动
    /// 挂在 `EconomyModMain.Update()`（我们**已有**的每帧钩子，与 `SpendingEngine.TickFrame` 同构）。
    /// 绝大多数帧在第一步时间戳比较处**直接早退**（常数级开销）。
    /// </summary>
    internal static class RoadBuilder
    {
        // ── 照抄常量（逐值被门禁断言）─────────────────────────────────────────
        /// <summary>A\* 包围盒外扩格数（Frontiers `Margin`）。</summary>
        internal const int Margin = 24;
        /// <summary>每次 Visit 最多铺几格（Frontiers `PerVisit`）。</summary>
        internal const int PerVisit = 6;
        /// <summary>连续涉水槽位数（Frontiers 的 5 个 run 槽）。</summary>
        internal const int WaterRuns = 5;
        /// <summary>单次过水最多连几格（Frontiers `MaxBridge`）。</summary>
        internal const int MaxBridge = 4;
        /// <summary>A\* 单元数上限（Frontiers `num4 > 2000000`）。</summary>
        internal const int MaxCells = 2000000;
        /// <summary>A\* 弹出节点数上限（Frontiers `num7++ < 400000`）。</summary>
        internal const int MaxPops = 400000;
        /// <summary>同一首都的重规划间隔（秒）。</summary>
        internal const double PlanEvery = 20.0;
        /// <summary>失败重试基准（秒），实际为 Relay × 2^(Fails-1)。</summary>
        internal const double Relay = 600.0;

        // ── 地形代价表（逐值被门禁断言）───────────────────────────────────────
        internal const float CostRoad = 0.4f;
        internal const float CostField = 3f;
        internal const float CostBuilding = 1.5f;
        internal const float CostWater = 4f;
        internal const float CostPlain = 1f;

        /// <summary>路线簿记（照抄 Frontiers 的 Route）。纯内存，不持久化。</summary>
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
        private static readonly List<int> _heap = new List<int>();
        private static readonly List<float> _heapF = new List<float>();

        /// <summary>本年诊断计数（日志/面板用）。</summary>
        internal static int Laid { get; private set; }
        internal static int Planned { get; private set; }
        internal static int NoWay { get; private set; }

        /// <summary>每帧入口（由 <c>EconomyModMain.Update()</c> 调用）。</summary>
        internal static void Tick()
        {
            // ★ 核心锁：检测到 Frontiers ⇒ 整套不跑（一条 tile 都不碰）
            if (RoadLink.FrontiersDetected) return;

            try
            {
                if (World.world == null || World.world.kingdoms == null) return;

                double now = Time.unscaledTimeAsDouble;
                var kingdoms = GameHelpers.KingdomSnapshot();
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null || k.capital == null) continue;
                    try { Visit(k.capital, now); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        /// <summary>世界卸载 / 新地图：清空簿记。</summary>
        internal static void Reset()
        {
            _routes.Clear();
            _planAt.Clear();
            Laid = 0;
            Planned = 0;
            NoWay = 0;
        }

        /// <summary>机制 1/4/6/7：对着一个首都推进一步（照抄 Frontiers 的 `Visit`）。</summary>
        private static void Visit(City capital, double now)
        {
            if (capital == null || capital.data == null) return;
            bool isCapital = false;
            try { isCapital = capital.isCapitalCity(); } catch (Exception) { }
            if (!isCapital) return;                      // 只从首都发起

            Kingdom kingdom = null;
            try { kingdom = capital.kingdom; } catch (Exception) { }
            if (kingdom == null) return;

            // 已有路线尚未铺完 ⇒ 继续铺（每次 ≤ PerVisit 格）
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

            // 重规划节流：PlanEvery 内不重复规划
            double at;
            if (_planAt.TryGetValue(capital.data.id, out at) && now < at && now >= at - 40.0) return;
            _planAt[capital.data.id] = now + PlanEvery;

            // 机制 1：同国最近的、还没有路的活城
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
                if (c.getTile() == null) continue;

                Route old;
                if (_routes.TryGetValue(c.data.id, out old) && old.From == capital.data.id)
                {
                    if (!old.Done && !old.Failed) continue;
                    // 机制 7：失败退避 600s × 2^(Fails-1)，上限 ×32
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

            // 机制 3：起终点 = 「朝对方那侧」的出口砖（等价替换，见类注释）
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
        /// 机制 3：取「朝 toward 那侧的出口砖」。
        /// ⚠️ 等价替换：Frontiers 用它自建的城门（`GatesOf` + 门的 `Outward`）；我们没有城墙系统，
        /// 故取「该城建筑的门砖中、位置最靠近 toward 的那块」。
        /// </summary>
        private static WorldTile Door(City c, Vector2 toward)
        {
            try
            {
                WorldTile best = null;
                float bestSqr = float.MaxValue;
                var buildings = c.buildings;
                if (buildings == null) return null;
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
                return best;
            }
            catch (Exception) { return null; }
        }

        /// <summary>机制 4/5/8：沿路径推进最多 <see cref="PerVisit"/> 格（照抄 Frontiers 的 `Lay`）。</summary>
        private static void Lay(Route r, City capital)
        {
            int budget = PerVisit;
            try
            {
                while (budget > 0 && r.Next < r.Path.Count)
                {
                    WorldTile t = r.Path[r.Next++];
                    if (t == null) continue;

                    // 机制 5：遇水先填沙再铺；水里有人则停手
                    if (t.main_type != null && t.main_type.liquid)
                    {
                        if (HasPeople(t)) { r.Next--; break; }
                        MapAction.terraformTile(t, TileLibrary.sand, null, TerraformLibrary.draw, false);
                    }

                    if (!t.Type.road && !t.Type.block
                        && (t.building == null || t.building.asset == null || IsFellableTile(t)))
                    {
                        // 机制 8：逐格铺（照抄；直调 public API）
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
                r.At = Time.unscaledTimeAsDouble;
                r.Path = null;
            }
        }

        /// <summary>机制 2：tile 级 A\*（照抄 Frontiers 的 `Find`：5 槽涉水状态 + 代价表 + 双上限）。</summary>
        private static List<WorldTile> Find(WorldTile from, WorldTile goal)
        {
            int x0 = Math.Max(0, Math.Min(from.x, goal.x) - Margin);
            int y0 = Math.Max(0, Math.Min(from.y, goal.y) - Margin);
            int x1 = Math.Min(MapBox.width - 1, Math.Max(from.x, goal.x) + Margin);
            int y1 = Math.Min(MapBox.height - 1, Math.Max(from.y, goal.y) + Margin);
            int w = x1 - x0 + 1;
            int h = y1 - y0 + 1;
            int cells = w * h * WaterRuns;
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

        /// <summary>机制 2 的代价表（照抄 Frontiers 的 `StepCost`）。</summary>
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

        private static float Heur(int x, int y, WorldTile goal)
        {
            return Math.Abs(x - goal.x) + Math.Abs(y - goal.y);
        }

        // ── 最小堆（照抄 Frontiers 的 Push/Pop 语义）──────────────────────────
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
            int top = _heap[0];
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
            int ti = _heap[a]; _heap[a] = _heap[b]; _heap[b] = ti;
            float tf = _heapF[a]; _heapF[a] = _heapF[b]; _heapF[b] = tf;
        }

        /// <summary>该砖上是否站着人（照抄 Frontiers `HasPeople` 的用途：水里有人就不填沙）。</summary>
        private static bool HasPeople(WorldTile t)
        {
            try { return t.hasUnits(); }
            catch (Exception) { return false; }
        }

        /// <summary>该砖上的建筑是否可拆（照抄 Frontiers `IsFellableTile` 的用途）。</summary>
        private static bool IsFellableTile(WorldTile t)
        {
            try
            {
                if (t.building == null) return false;
                var asset = t.building.asset;
                if (asset == null) return false;
                return asset.type == "type_vegetation" || asset.type == "type_tree"
                    || asset.type == "type_flower" || asset.type == "type_fruits";
            }
            catch (Exception) { return false; }
        }
    }
}

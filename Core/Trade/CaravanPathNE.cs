using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Trade
{
    /// <summary>
    /// 【逐行对照 NationalEconomy · Code/EconCaravan.cs 的陆路寻路】—— 每个函数头都标了 NE 原文行号，
    /// 方便日后 NE 升级时按行 diff。
    ///
    /// 对标清单（NE 行号全部指 EconCaravan.cs）：
    ///   · 方向表 / 对角代价 .................. NE:92-94
    ///   · 单帧 A* 预算 ...................... NE:117-133（TryConsumeLandAStarBudget）
    ///   · 城市对缓存 + 6 年过期 ............. NE:111-116、NE:1655-1656
    ///   · HasLandRouteCached ................ NE:1658-1691
    ///   · IsWalkableLandTile ................ NE:1693-1699
    ///   · IsSafeWideLandTile ................ NE:1701-1716
    ///   · FindWalkableLandNear .............. NE:1718-1743
    ///   · PickTightConvoyTile ............... NE:1745-1757
    ///   · ComputeLandAStar / ComputeGridAStar  NE:2340-2343、NE:2421-2609
    ///   · Heuristic ......................... NE:2611-2616
    ///   · LandTileCost ...................... NE:2626-2647
    ///   · 海路 A* / 水面判据 ................ 【2026-12-02 新增】NE:2295-2419 的等价物（自写，见文末）
    ///   · SimplifyWaypoints ................. NE:2706-2729
    ///   · BuildLandWaypoints ................ NE:2193-2280（在 CaravanEngine.cs，这里只提供零件）
    ///   · GetTileAt ......................... NE:2282-2292（在 CaravanEngine.cs）
    ///
    /// 与 NE 的**有意偏离**（全部有注释说明，不是手滑）：
    ///   1) 负缓存自愈：NE 在 A* 返回 null 时无条件写 _landReachCache[key]=false 并保留 6 个游戏年
    ///      （NE:2236-2237）。我们区分「权威失败（真的没路）」与「非权威失败（端点没落地 / 世界未就绪 /
    ///      起终点同格 / 迭代上限 / 预算耗尽）」，只有权威失败才写负缓存；读到非权威负缓存会丢弃重算。
    ///      —— 这就是「NE-失败 reason=无陆路 天长→义鹿 reason=cached-unreachable」的修法。
    ///   2) 起终点落在同一个 2x2 粗网格格子里时（NE:2439 直接 return null），
    ///      A* 仍按 NE 原样返回 null 并给出 reason=same-cell，由 BuildLandWaypoints 合成两点直连，
    ///      避免「两座挨着的本国城市永远不可达」。
    ///   3) 诊断：新增 LandDiag，把 expand 次数与失败原因带出来，供 CaravanEngine 打每对城市 1 条的日志。
    ///   4) 海路：【2026-12-02 起移植】NE 的水路部分（NE:2295-2419）没有逐行照抄，
    ///      改为按陆路骨架自写水面 A*（ComputeSeaAStar，逐格搜索 + 同一套堆/惰性删除）：
    ///      NE 的水路是给「船单位」做逐帧微操的（SampleWaterCellCost / CanWaterStepDirect 带朝向与吃水），
    ///      我们只需要一条画在叠加层上的航迹，不需要单位级微操。未移植项见 ComputeSeaAStar 注释。
    /// </summary>
    internal static class CaravanPathNE
    {
        // ═══════════════════ 单帧 A* 预算（NE:117-133）═══════════════════

        /// <summary>NE:118 private const int MaxLandAStarPerFrame = 8;</summary>
        internal const int MaxLandAStarPerFrame = 32;   // 【2026-12-02】8 → 32：商队数量翻倍后，单帧寻路额度必须跟上，否则大量商队算不出折线（表现为「没画出来」）

        // NE:119-120 同样是 static 字段：预算里用 Time.frameCount 做帧边界，
        // 所以这是「整个进程全局每帧 8 次」，不是 per-system、也不是 per-caravan。
        // 十几支商队同帧各算一次，第 9 支开始就会拿到 false（要等到下一帧）。
        private static int _budgetFrame = -1;
        private static int _budgetUsed;

        /// <summary>NE:122-133 TryConsumeLandAStarBudget：全局每帧 8 次额度，帧号变了就重置计数。</summary>
        internal static bool TryConsumeBudget()
        {
            try
            {
                int f = Time.frameCount;                      // NE:124
                if (_budgetFrame != f)                        // NE:125-129
                {
                    _budgetFrame = f;
                    _budgetUsed = 0;
                }
                if (_budgetUsed >= MaxLandAStarPerFrame) return false;   // NE:130
                _budgetUsed++;                               // NE:131
                return true;
            }
            catch (Exception) { return true; }   // 连帧号都拿不到：宁可慢一帧，也不能把商队永久卡死
        }

        // ═══════════════════ 城市对缓存（NE:111-116 / NE:1655-1656）═══════════════════

        /// <summary>NE:116 private const int PathCacheRefreshYears = 6;</summary>
        private const int PathCacheRefreshYears = 6;

        private static readonly Dictionary<long, bool> _landReach = new Dictionary<long, bool>(128);   // NE:1655
        /// <summary>新增：这条负缓存是不是「权威失败（真的没路）」。NE 没有这一位，见文件头偏离说明 1。</summary>
        private static readonly Dictionary<long, bool> _landReachAuthoritative = new Dictionary<long, bool>(128);
        private static readonly Dictionary<long, List<Vector3>> _landPath = new Dictionary<long, List<Vector3>>(128);   // NE:112
        private static int _cacheYear = int.MinValue;   // NE:1656 _landCacheYear = -1

        /// <summary>NE:1670-1673 的无向 pairKey：小 id 在前，正反两向共用一个键。</summary>
        internal static long PairKey(City pA, City pB, out bool pForward)
        {
            long idA = CityId(pA);
            long idB = CityId(pB);
            pForward = idA < idB;                                          // NE:1672
            return pForward ? idA * 1000003L + idB : idB * 1000003L + idA; // NE:1673
        }

        private static long CityId(City pCity)
        {
            try { if (pCity != null && pCity.data != null) return pCity.data.id; } catch (Exception) { }
            return 0L;
        }

        /// <summary>
        /// NE:1661-1668 的年份过期：差 6 年、或年份回退（读档/换世界）就整体作废。
        /// NE 从 World.world.map_stats.year 读年份；那是 internal，我们由 CaravanEngine.SpawnYear 喂进来。
        /// </summary>
        internal static void NoteYear(int pYear)
        {
            if (_cacheYear == int.MinValue) { _cacheYear = pYear; return; }   // 首次调用：只对表，不清缓存
            if (pYear < _cacheYear || pYear - _cacheYear >= PathCacheRefreshYears)   // NE:1663
            {
                _cacheYear = pYear;
                _landReach.Clear();                                            // NE:1666
                _landPath.Clear();                                             // NE:1667
                _landReachAuthoritative.Clear();
            }
        }

        internal static void ResetCache()
        {
            _landReach.Clear();
            _landPath.Clear();
            _landReachAuthoritative.Clear();
            _cacheYear = int.MinValue;
            // 【2026-12-02】换局时把水面 A* 的工作数组放掉：它按 w*h 开，大地图能占几 MB
            _seaG = null;
            _seaF = null;
            _seaParent = null;
            _seaStamp = null;
            _seaHeap = null;
        }

        internal static bool TryCachedReach(long pKey, out bool pReachable)
        {
            return _landReach.TryGetValue(pKey, out pReachable);
        }

        /// <summary>这条负缓存是否权威（真没路）。非权威的会在调用侧被丢掉重算。</summary>
        internal static bool IsReachAuthoritative(long pKey)
        {
            bool auth;
            return _landReachAuthoritative.TryGetValue(pKey, out auth) && auth;
        }

        /// <summary>丢弃一对城市的全部缓存（负缓存自愈 / 地形大改后局部重算用）。</summary>
        internal static void ClearPair(long pKey)
        {
            _landReach.Remove(pKey);
            _landPath.Remove(pKey);
            _landReachAuthoritative.Remove(pKey);
        }

        /// <summary>
        /// NE:2237 的写入点。pAuthoritative=false 表示「这次失败不说明真的没路」，
        /// 我们仍然记下来供本帧复用，但下一次读到时会被清掉重算（见文件头偏离说明 1）。
        /// </summary>
        internal static void PutReach(long pKey, bool pReachable, bool pAuthoritative)
        {
            _landReach[pKey] = pReachable;
            if (pReachable) _landReachAuthoritative.Remove(pKey);
            else _landReachAuthoritative[pKey] = pAuthoritative;
        }

        /// <summary>NE:2219-2230 的取法：缓存里只存 小id→大id 的那一向，取用时按方向重排。</summary>
        internal static bool TryCachedPath(long pKey, bool pForward, out List<Vector3> pPath)
        {
            pPath = null;
            List<Vector3> cached;
            if (!_landPath.TryGetValue(pKey, out cached) || cached == null || cached.Count < 2) return false;
            pPath = new List<Vector3>(cached.Count);
            if (pForward)
            {
                for (int i = 0; i < cached.Count; i++) pPath.Add(cached[i]);        // NE:2224
            }
            else
            {
                for (int i = cached.Count - 1; i >= 0; i--) pPath.Add(cached[i]);   // NE:2228
            }
            return true;
        }

        /// <summary>NE:2240-2242：存入前若方向相反要翻过来，保证缓存里永远是 小id→大id。</summary>
        internal static void PutPath(long pKey, List<Vector3> pRaw, bool pForward)
        {
            if (pRaw == null) return;
            List<Vector3> store = new List<Vector3>(pRaw);
            if (!pForward) store.Reverse();
            _landPath[pKey] = store;
        }

        /// <summary>
        /// NE:1658-1691 HasLandRouteCached：按城市对查「陆路是否可达」，不可达也缓存。
        /// 预算耗尽时（NE:1679-1680）返回 false 且**不写负缓存** —— 留待后续补算。
        /// 我们当前的出发流程不直接调用它（BuildLandWaypoints 自己就是权威计算点），
        /// 保留它是为了让这一层与 NE 的接口一一对应，未来接「出发前预筛」时直接可用。
        /// </summary>
        internal static bool HasLandRouteCached(City pFrom, City pTo, WorldTile pFromTile, WorldTile pToTile)
        {
            if (pFrom == null || pTo == null || pFromTile == null || pToTile == null) return false;   // NE:1660

            bool forward;
            long key = PairKey(pFrom, pTo, out forward);

            bool cached;
            if (_landReach.TryGetValue(key, out cached)) return cached;      // NE:1675-1676

            if (!TryConsumeBudget()) return false;                          // NE:1679-1680

            LandDiag diag;
            List<Vector3> path = ComputeLandAStar(pFromTile, pToTile, out diag);   // NE:1682
            bool ok = path != null && path.Count >= 2;                             // NE:1683
            PutReach(key, ok, IsAuthoritativeFailure(diag));                       // NE:1684
            if (ok) PutPath(key, path, forward);                                   // NE:1687-1688
            return ok;
        }

        // ═══════════════════ 地形判定（NE:1693-1757）═══════════════════

        private static readonly int[] CardDx = { 1, -1, 0, 0 };              // NE:90
        private static readonly int[] CardDy = { 0, 0, 1, -1 };              // NE:91
        private static readonly int[] AStarDx = { 1, -1, 0, 0, 1, 1, -1, -1 };        // NE:92
        private static readonly int[] AStarDy = { 0, 0, 1, -1, 1, -1, 1, -1 };        // NE:93
        private static readonly float[] AStarCost = { 1f, 1f, 1f, 1f, 1.414f, 1.414f, 1.414f, 1.414f };  // NE:94

        /// <summary>
        /// NE:1693-1699 IsWalkableLandTile：
        ///   lava / mountains / summit / wall / block → 不可走；
        ///   ocean / liquid → 不可走；
        ///   其余只有 ground / road 才算可走（也就是「既不是山也不是水」还不够，必须是地皮或路）。
        /// </summary>
        internal static bool IsWalkableLandTile(WorldTile pTile)
        {
            if (pTile == null || pTile.Type == null) return false;                                        // NE:1695
            if (pTile.Type.lava || pTile.Type.mountains || pTile.Type.summit || pTile.Type.wall || pTile.Type.block) return false;   // NE:1696
            if (pTile.Type.ocean || pTile.Type.liquid) return false;                                      // NE:1697
            return pTile.Type.ground || pTile.Type.road;                                                  // NE:1698
        }

        /// <summary>
        /// NE:1701-1716 IsSafeWideLandTile：可走还不够，**四邻**不能是山 / 雪峰 / 岩浆 / 城墙。
        /// 目的：别让航点贴着悬崖边走（贴边走一步就被卡住）。
        /// </summary>
        internal static bool IsSafeWideLandTile(WorldTile pTile)
        {
            if (!IsWalkableLandTile(pTile) || World.world == null) return false;   // NE:1703
            int w = MapBox.width;                                                  // NE:1704
            int h = MapBox.height;                                                 // NE:1705
            for (int i = 0; i < 4; i++)                                            // NE:1706-1714
            {
                int nx = pTile.x + CardDx[i];
                int ny = pTile.y + CardDy[i];
                if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                WorldTile nb = World.world.GetTileSimple(nx, ny);
                if (nb != null && nb.Type != null && (nb.Type.mountains || nb.Type.summit || nb.Type.lava || nb.Type.wall))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// NE:1718-1743 FindWalkableLandNear：
        ///   · 中心本来就「安全可走」→ 直接用中心；
        ///   · 否则从 r=1 到 r=pMaxRadius 逐圈（只扫**环边**，不重复扫内部）找安全可走格；
        ///   · 一圈里都没有安全格就记下第一个「可走但窄」的格子做兜底（NE:1738）；
        ///   · 全都没有才返回 null（NE:1742）。
        /// 注意 NE:1725：中心若可走但窄，兜底**从中心本身开始**，不是从邻居开始。
        /// </summary>
        internal static WorldTile FindWalkableLandNear(WorldTile pCenter, int pMaxRadius)
        {
            if (pCenter == null || World.world == null) return null;        // NE:1720
            if (IsSafeWideLandTile(pCenter)) return pCenter;                // NE:1721

            int w = MapBox.width;                                           // NE:1723
            int h = MapBox.height;                                          // NE:1724
            WorldTile fallbackWalkable = IsWalkableLandTile(pCenter) ? pCenter : null;   // NE:1725
            for (int r = 1; r <= pMaxRadius; r++)                            // NE:1726
            {
                for (int dx = -r; dx <= r; dx++)                             // NE:1728
                {
                    for (int dy = -r; dy <= r; dy++)                         // NE:1730
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue; // NE:1732 只扫环边
                        int nx = pCenter.x + dx;
                        int ny = pCenter.y + dy;
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;  // NE:1735
                        WorldTile t = World.world.GetTileSimple(nx, ny);
                        if (IsSafeWideLandTile(t)) return t;                  // NE:1737
                        if (fallbackWalkable == null && IsWalkableLandTile(t)) fallbackWalkable = t;   // NE:1738
                    }
                }
            }
            return fallbackWalkable;                                        // NE:1742
        }

        /// <summary>
        /// 队列槽位拉回阈值（格）：队员离自己的槽位超过这么远，才允许被位移护栏拉回**一次**（每航次）。
        /// 数值沿用 NE 的 9 格；2026-12-01「单位瞬移」之后，它在 CaravanEngine.TryGuardedPlace 里
        /// 是**上限判据**，不再是 NE 那种「随手贴回队列」。
        /// </summary>
        internal const float ConvoySnapDist = 9.0f;

        /// <summary>
        /// NE:1745-1757 PickTightConvoyTile：第 0 人贴身落地，其余按 8 格环形槽位错开出生。
        /// 槽位表就是 NE:1751-1752 的 dxs/dys（西北 → 北 → 东北 → 东 → 东南 → 南 → 西南 → 西）。
        /// </summary>
        internal static WorldTile PickTightConvoyTile(WorldTile pAnchor, int pIndex)
        {
            if (pAnchor == null || World.world == null) return null;        // NE:1747
            if (pIndex <= 0) return FindWalkableLandNear(pAnchor, 3) ?? pAnchor;   // NE:1748

            int slot = (pIndex - 1) % 8;                                     // NE:1750
            int[] dxs = { -1, 0, 1, 1, 1, 0, -1, -1 };                       // NE:1751
            int[] dys = { -1, -1, -1, 0, 1, 1, 1, 0 };                       // NE:1752
            int nx = Mathf.Clamp(pAnchor.x + dxs[slot], 0, MapBox.width - 1);    // NE:1753
            int ny = Mathf.Clamp(pAnchor.y + dys[slot], 0, MapBox.height - 1);   // NE:1754
            WorldTile cand = World.world.GetTileSimple(nx, ny);              // NE:1755
            return IsWalkableLandTile(cand) ? cand : (FindWalkableLandNear(pAnchor, 2) ?? pAnchor);   // NE:1756
        }

        // ═══════════════════ A*（NE:2340-2609）═══════════════════

        private static float[] _astarG;        // NE:2345
        private static float[] _astarF;        // NE:2346
        private static int[] _astarParent;     // NE:2347
        private static int[] _astarStamp;      // NE:2348
        private static float[] _astarCellCost; // NE:2349
        private static int[] _astarCostStamp;  // NE:2350
        private static int[] _astarHeap;       // NE:2352
        private static int _astarRunId;        // NE:2353

        /// <summary>一次 A* 的诊断结果（NE 没有这个结构，是我们为「分清三种失败原因」加的）。</summary>
        internal sealed class LandDiag
        {
            internal string reason = "unknown";
            internal int expanded;          // 主循环迭代次数（约等于展开格数）
            internal int sx, sy, gx, gy;    // 起终点所在的粗网格坐标
            internal int startX, startY, goalX, goalY;   // 起终点的地块坐标
            internal bool walkableStart;    // 起点格（兜底后的起锚点）是否可走
            internal bool walkableGoal;
            internal bool sameCell;         // 起终点落在同一个 2x2 格
        }

        /// <summary>
        /// NE:2611-2616 Heuristic：八向移动的标准对角距离，octile = max + 0.414*min。
        /// 乘 1.15（见 NE:2573）是有意的「轻微高估」，让搜索更贪心、少展开，代价是可能不是最短路。
        /// </summary>
        private static float Heuristic(int pX1, int pY1, int pX2, int pY2)
        {
            int dx = pX1 > pX2 ? pX1 - pX2 : pX2 - pX1;
            int dy = pY1 > pY2 ? pY1 - pY2 : pY2 - pY1;
            return dx > dy ? (dx + 0.414f * dy) : (dy + 0.414f * dx);
        }

        /// <summary>
        /// NE:2626-2647 LandTileCost：
        ///   · 本格 lava/mountains/summit/wall/block → 999（禁行）；
        ///   · 本格 ocean/liquid → 999（禁行）；
        ///   · **四邻**里只要有 mountains/summit/lava → 999（避免贴雪山悬崖边角切过，NE:2634-2642）；
        ///   · 道路 0.65、丘陵(rocks) 2.8、其余 1.0。
        /// 注意：这里查的是「格中心那个地块」的邻居，pX/pY 传进来的是格中心坐标（NE:2547-2550）。
        /// </summary>
        private static float LandTileCost(WorldTile pTile, int pX, int pY, int pMapW, int pMapH)
        {
            if (pTile == null || pTile.Type == null) return 999f;                                         // NE:2628
            if (pTile.Type.lava || pTile.Type.mountains || pTile.Type.summit || pTile.Type.wall || pTile.Type.block) return 999f;   // NE:2630
            if (pTile.Type.ocean || pTile.Type.liquid) return 999f;                                       // NE:2631

            for (int i = 0; i < 4; i++)                                                                   // NE:2634-2642
            {
                int nx = pX + CardDx[i];
                int ny = pY + CardDy[i];
                if (nx < 0 || nx >= pMapW || ny < 0 || ny >= pMapH) continue;
                WorldTile nb = World.world.GetTileSimple(nx, ny);
                if (nb != null && nb.Type != null && (nb.Type.mountains || nb.Type.summit || nb.Type.lava))
                    return 999f;
            }

            if (pTile.Type.road) return 0.65f;      // NE:2644
            if (pTile.Type.rocks) return 2.8f;      // NE:2645 丘陵贵 ⇒ 优先平原/海岸/道路
            return 1.0f;                            // NE:2646
        }

        /// <summary>NE:2340-2343 ComputeLandAStar —— 纯陆地，ComputeGridAStar(pWaterOnly:false)。</summary>
        internal static List<Vector3> ComputeLandAStar(WorldTile pStart, WorldTile pGoal)
        {
            LandDiag diag;
            return ComputeLandAStar(pStart, pGoal, out diag);
        }

        /// <summary>失败原因是否「权威」（说明真的没路，可以写进负缓存）。</summary>
        internal static bool IsAuthoritativeFailure(LandDiag pDiag)
        {
            if (pDiag == null) return false;
            return pDiag.reason == "no-path";
        }

        /// <summary>
        /// NE:2421-2609 ComputeGridAStar（陆路版，pWaterOnly 恒 false）：
        ///   2 格粗网格 + 二叉最小堆 + 惰性删除（closedMark = -runId）+ 单格地形代价在一次搜索内只算一次。
        /// 与原版逐行一致；额外的 out diag 只做观测，不改搜索行为。
        /// </summary>
        internal static List<Vector3> ComputeLandAStar(WorldTile pStart, WorldTile pGoal, out LandDiag pDiag)
        {
            LandDiag diag = new LandDiag();
            pDiag = diag;
            if (pStart != null) { diag.startX = pStart.x; diag.startY = pStart.y; diag.walkableStart = IsWalkableLandTile(pStart); }
            if (pGoal != null) { diag.goalX = pGoal.x; diag.goalY = pGoal.y; diag.walkableGoal = IsWalkableLandTile(pGoal); }

            if (pStart == null || pGoal == null || World.world == null) { diag.reason = "null-endpoint"; return null; }   // NE:2423

            const int Step = 2;                                  // NE:2425
            int w = MapBox.width;                                // NE:2426
            int h = MapBox.height;                               // NE:2427
            if (w <= 0 || h <= 0) { diag.reason = "map-size"; return null; }   // NE:2428

            int gw = (w + Step - 1) / Step;                      // NE:2430
            int gh = (h + Step - 1) / Step;                      // NE:2431
            int totalCells = gw * gh;                            // NE:2432
            if (totalCells <= 0) { diag.reason = "map-size"; return null; }    // NE:2433

            int sx = Mathf.Clamp(pStart.x / Step, 0, gw - 1);    // NE:2435
            int sy = Mathf.Clamp(pStart.y / Step, 0, gh - 1);    // NE:2436
            int gx = Mathf.Clamp(pGoal.x / Step, 0, gw - 1);     // NE:2437
            int gy = Mathf.Clamp(pGoal.y / Step, 0, gh - 1);     // NE:2438
            diag.sx = sx; diag.sy = sy; diag.gx = gx; diag.gy = gy;

            // NE:2439 起终点同格直接返回 null。
            // 我们照抄这个返回值（A* 无从谈「路径」），但打上 same-cell 标记，
            // 让 BuildLandWaypoints 合成两点直连 —— 否则两座挨着的城市会互相判「不可达」。
            if (sx == gx && sy == gy) { diag.sameCell = true; diag.reason = "same-cell"; return null; }

            if (_astarG == null || _astarG.Length < totalCells)  // NE:2441-2451
            {
                _astarG = new float[totalCells];
                _astarF = new float[totalCells];
                _astarParent = new int[totalCells];
                _astarStamp = new int[totalCells];
                _astarCellCost = new float[totalCells];
                _astarCostStamp = new int[totalCells];
                _astarHeap = new int[totalCells * 4];
            }

            _astarRunId++;                                       // NE:2453
            int runId = _astarRunId;
            int closedMark = -runId;                             // NE:2455

            int startIdx = sy * gw + sx;                         // NE:2457
            int goalIdx = gy * gw + gx;                          // NE:2458

            _astarStamp[startIdx] = runId;                       // NE:2460-2463
            _astarG[startIdx] = 0f;
            _astarF[startIdx] = Heuristic(sx, sy, gx, gy);
            _astarParent[startIdx] = -1;

            int heapCount = 0;                                   // NE:2467-2468
            _astarHeap[heapCount++] = startIdx;

            int iterations = 0;                                  // NE:2472
            bool reached = false;                                // NE:2473
            // NE:2475-2477：陆运 maxIterations = min(25000, max(10000, totalCells / 3))
            int maxIterations = Math.Min(25000, Math.Max(10000, totalCells / 3));

            while (heapCount > 0 && iterations++ < maxIterations)   // NE:2479
            {
                int current = _astarHeap[0];                          // NE:2481
                heapCount--;
                if (heapCount > 0)                                    // NE:2483-2500 堆下沉
                {
                    int last = _astarHeap[heapCount];
                    int pos = 0;
                    float lastF = _astarF[last];
                    while (true)
                    {
                        int left = (pos << 1) + 1;
                        if (left >= heapCount) break;
                        int right = left + 1;
                        int smallest = (right < heapCount && _astarF[_astarHeap[right]] < _astarF[_astarHeap[left]])
                            ? right : left;
                        if (_astarF[_astarHeap[smallest]] >= lastF) break;
                        _astarHeap[pos] = _astarHeap[smallest];
                        pos = smallest;
                    }
                    _astarHeap[pos] = last;
                }

                if (_astarStamp[current] == closedMark) continue;      // NE:2502-2503 惰性删除
                _astarStamp[current] = closedMark;

                if (current == goalIdx)                                // NE:2505-2509
                {
                    reached = true;
                    break;
                }

                int cx = current % gw;                                // NE:2511-2513
                int cy = current / gw;
                float curG = _astarG[current];

                for (int dir = 0; dir < 8; dir++)                      // NE:2518
                {
                    int nx = cx + AStarDx[dir];
                    int ny = cy + AStarDy[dir];
                    if (nx < 0 || nx >= gw || ny < 0 || ny >= gh) continue;   // NE:2522

                    int nIdx = ny * gw + nx;                          // NE:2524
                    if (_astarStamp[nIdx] == closedMark) continue;     // NE:2525

                    // NE:2527-2554 单格地形代价缓存
                    float terrainMult;
                    if (nIdx == goalIdx)
                    {
                        terrainMult = 1.0f;                           // NE:2529-2532 终点放宽（城市格常被建筑/城墙盖住）
                    }
                    else if (_astarCostStamp[nIdx] == runId)
                    {
                        terrainMult = _astarCellCost[nIdx];           // NE:2533-2536
                    }
                    else
                    {
                        int wx = Math.Min(w - 1, nx * Step + Step / 2);   // NE:2547
                        int wy = Math.Min(h - 1, ny * Step + Step / 2);   // NE:2548
                        WorldTile tile = World.world.GetTileSimple(wx, wy);
                        terrainMult = LandTileCost(tile, wx, wy, w, h);   // NE:2550
                        _astarCellCost[nIdx] = terrainMult;
                        _astarCostStamp[nIdx] = runId;
                    }
                    if (terrainMult >= 999f) continue;                 // NE:2555

                    float tentativeG = curG + AStarCost[dir] * terrainMult;   // NE:2566 对角 ×1.414
                    if (_astarStamp[nIdx] != runId || tentativeG < _astarG[nIdx])   // NE:2567
                    {
                        if (heapCount >= _astarHeap.Length) continue;  // NE:2569
                        _astarStamp[nIdx] = runId;
                        _astarParent[nIdx] = current;
                        _astarG[nIdx] = tentativeG;
                        float nf = tentativeG + Heuristic(nx, ny, gx, gy) * 1.15f;   // NE:2573
                        _astarF[nIdx] = nf;

                        int ins = heapCount++;                          // NE:2576-2585 堆上浮
                        while (ins > 0)
                        {
                            int p = (ins - 1) >> 1;
                            int pNode = _astarHeap[p];
                            if (_astarF[pNode] <= nf) break;
                            _astarHeap[ins] = pNode;
                            ins = p;
                        }
                        _astarHeap[ins] = nIdx;
                    }
                }
            }

            diag.expanded = iterations;

            // NE:2590-2591 没真正到达目标格就返回 null，绝不从山脚拉直线硬穿雪山。
            if (!reached)
            {
                // 迭代上限用尽 vs 堆自然空（真封死）：只有后者是「真的没路」
                diag.reason = iterations >= maxIterations ? "iter-cap" : "no-path";
                return null;
            }

            List<Vector3> result = new List<Vector3>(64);          // NE:2593-2608 回溯
            int trace = goalIdx;
            int safety = 0;
            while (trace != startIdx && trace >= 0 && safety++ < 4000)
            {
                int gxT = trace % gw;
                int gyT = trace / gw;
                // 陆路：恒取格中心 (Step/2 = 1)；海路才按 _astarWaterSub 取角（NE:2600-2601）
                int tx = Math.Min(w - 1, gxT * Step + Step / 2);
                int ty = Math.Min(h - 1, gyT * Step + Step / 2);
                result.Add(new Vector3(tx, ty, 0f));
                trace = _astarParent[trace];
            }
            result.Reverse();
            diag.reason = "ok";
            return result;
        }

        // ═══════════════════ 海路（2026-12-02 · C 海运）═══════════════════

        /// <summary>
        /// 水面格判据：ocean 或 liquid（海洋 / 河流 / 湖泊）可走，lava 一定不可走。
        /// 与 IsWalkableLandTile 恰好相反：陆地版把 ocean/liquid 判成不可走（NE:1697），
        /// 海路版把非水面判成不可走。两套判据不许混用（混了就会「船在山上跑」或「商队在海上跑」）。
        /// </summary>
        internal static bool IsWalkableWaterTile(WorldTile pTile)
        {
            if (pTile == null || pTile.Type == null) return false;
            if (pTile.Type.lava) return false;
            return pTile.Type.ocean || pTile.Type.liquid;
        }

        /// <summary>
        /// 城市附近的**海岸水格**：中心本身是海就用中心，否则从 r=1 逐圈只扫**环边**找下水点。
        /// 优先级：**先要海格（Type.ocean）**，一圈圈扫完都没有海格才退而取河湖格 ——
        /// 否则贴着一口小池塘/一段内陆河的城会被判成港城，A* 却根本走不到海，白占名额。
        /// 找不到返回 null —— 调用侧必须**放弃这条海路**，绝不许退化成两点直线。
        /// </summary>
        internal static WorldTile FindWaterTileNear(WorldTile pCenter, int pMaxRadius)
        {
            if (pCenter == null || World.world == null) return null;
            if (IsOceanTile(pCenter)) return pCenter;

            int w = MapBox.width;
            int h = MapBox.height;
            WorldTile liquidFallback = IsWalkableWaterTile(pCenter) ? pCenter : null;

            for (int r = 1; r <= pMaxRadius; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;   // 只扫环边
                        int nx = pCenter.x + dx;
                        int ny = pCenter.y + dy;
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                        WorldTile t = World.world.GetTileSimple(nx, ny);
                        if (IsOceanTile(t)) return t;                         // 海格优先
                        if (liquidFallback == null && IsWalkableWaterTile(t)) liquidFallback = t;
                    }
                }
            }
            return liquidFallback;
        }

        /// <summary>这一格是不是海（不含河流湖泊；lava 不算）。</summary>
        internal static bool IsOceanTile(WorldTile pTile)
        {
            if (pTile == null || pTile.Type == null) return false;
            if (pTile.Type.lava) return false;
            return pTile.Type.ocean;
        }

        // 水面 A* 的工作数组（与陆路的 _astar* 分开：陆路按 2x2 粗网格开，海路按 w*h 开，
        // 混用会互相把对方撑爆/覆盖。ResetCache 会释放它们。）
        private static float[] _seaG;
        private static float[] _seaF;
        private static int[] _seaParent;
        private static int[] _seaStamp;
        private static int[] _seaHeap;
        private static int _seaRunId;

        /// <summary>
        /// 海路 A*（水面版）：**逐格**搜索（Step=1），不是陆路那种 2x2 粗网格。
        /// 为什么不粗化：水面常有 1 格宽的窄海峡与河口，2x2 粗化会把整条航路判死；
        /// 代价是数组按 w*h 开（512x512 约 5MB，进图后常驻，ResetCache 释放）。
        ///
        /// 骨架与陆路版一致：二叉最小堆 + 惰性删除（closedMark = -runId）+ 迭代上限。
        /// 可走 = IsWalkableWaterTile；代价 = 海洋 1.0 / 河流湖泊 1.6（浅水与逆流更慢）。
        /// 对角步额外要求「两个正交邻格里至少一侧是水」：不许从两块陆地仅以角相接的缝里擦过去
        /// （那种走法画到地图上等于穿地）。
        ///
        /// 未移植的 NE 能力（NE:2295-2419）：SampleWaterCellCost（按朝向/吃水的单位级代价场）、
        /// CanWaterStepDirect（船体宽度与转向约束）、以及给船单位用的逐帧微操——我们只画航迹，不驱动单位。
        /// 单帧额度与陆路共用 TryConsumeBudget（调用侧先扣），海路不会把陆路饿死。
        /// 失败语义沿用陆路：只有 no-path 算权威失败（可写负缓存），iter-cap / 端点问题都算非权威。
        /// </summary>
        internal static List<Vector3> ComputeSeaAStar(WorldTile pStart, WorldTile pGoal, out LandDiag pDiag)
        {
            LandDiag diag = new LandDiag();
            pDiag = diag;
            if (pStart != null) { diag.startX = pStart.x; diag.startY = pStart.y; diag.walkableStart = IsWalkableWaterTile(pStart); }
            if (pGoal != null) { diag.goalX = pGoal.x; diag.goalY = pGoal.y; diag.walkableGoal = IsWalkableWaterTile(pGoal); }

            if (pStart == null || pGoal == null || World.world == null) { diag.reason = "null-endpoint"; return null; }
            if (!IsWalkableWaterTile(pStart) || !IsWalkableWaterTile(pGoal)) { diag.reason = "no-water-endpoint"; return null; }

            int w = MapBox.width;
            int h = MapBox.height;
            if (w <= 0 || h <= 0) { diag.reason = "map-size"; return null; }
            int total = w * h;
            if (total <= 0) { diag.reason = "map-size"; return null; }

            int startIdx = pStart.y * w + pStart.x;
            int goalIdx = pGoal.y * w + pGoal.x;
            diag.sx = pStart.x; diag.sy = pStart.y; diag.gx = pGoal.x; diag.gy = pGoal.y;

            if (startIdx == goalIdx) { diag.sameCell = true; diag.reason = "same-cell"; return null; }

            if (_seaG == null || _seaG.Length < total)
            {
                _seaG = new float[total];
                _seaF = new float[total];
                _seaParent = new int[total];
                _seaStamp = new int[total];
                _seaHeap = new int[total + (total >> 1)];
            }

            _seaRunId++;
            int runId = _seaRunId;
            int closedMark = -runId;

            _seaStamp[startIdx] = runId;
            _seaG[startIdx] = 0f;
            _seaF[startIdx] = Heuristic(pStart.x, pStart.y, pGoal.x, pGoal.y);
            _seaParent[startIdx] = -1;

            int heapCount = 0;
            _seaHeap[heapCount++] = startIdx;

            int iterations = 0;
            bool reached = false;
            int maxIterations = Math.Min(60000, Math.Max(12000, total / 8));

            while (heapCount > 0 && iterations++ < maxIterations)
            {
                int current = _seaHeap[0];
                heapCount--;
                if (heapCount > 0)
                {
                    // 堆下沉（与陆路版同构）
                    int last = _seaHeap[heapCount];
                    int pos = 0;
                    float lastF = _seaF[last];
                    while (true)
                    {
                        int left = (pos << 1) + 1;
                        if (left >= heapCount) break;
                        int right = left + 1;
                        int smallest = (right < heapCount && _seaF[_seaHeap[right]] < _seaF[_seaHeap[left]])
                            ? right : left;
                        if (_seaF[_seaHeap[smallest]] >= lastF) break;
                        _seaHeap[pos] = _seaHeap[smallest];
                        pos = smallest;
                    }
                    _seaHeap[pos] = last;
                }

                if (_seaStamp[current] == closedMark) continue;   // 惰性删除
                _seaStamp[current] = closedMark;

                if (current == goalIdx) { reached = true; break; }

                int cx = current % w;
                int cy = current / w;
                float curG = _seaG[current];

                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cx + AStarDx[dir];
                    int ny = cy + AStarDy[dir];
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;

                    int nIdx = ny * w + nx;
                    if (_seaStamp[nIdx] == closedMark) continue;

                    WorldTile tile = World.world.GetTileSimple(nx, ny);
                    if (!IsWalkableWaterTile(tile)) continue;

                    if (dir >= 4)
                    {
                        // 对角：两块陆地只以角相接的缝不许钻（否则航迹视觉上是穿地）
                        WorldTile sideX = World.world.GetTileSimple(nx, cy);
                        WorldTile sideY = World.world.GetTileSimple(cx, ny);
                        if (!IsWalkableWaterTile(sideX) && !IsWalkableWaterTile(sideY)) continue;
                    }

                    float terrain = tile.Type.ocean ? 1.0f : 1.6f;   // 海洋快、河湖慢
                    float tentativeG = curG + AStarCost[dir] * terrain;
                    if (_seaStamp[nIdx] != runId || tentativeG < _seaG[nIdx])
                    {
                        if (heapCount >= _seaHeap.Length) continue;
                        _seaStamp[nIdx] = runId;
                        _seaParent[nIdx] = current;
                        _seaG[nIdx] = tentativeG;
                        float nf = tentativeG + Heuristic(nx, ny, pGoal.x, pGoal.y) * 1.15f;
                        _seaF[nIdx] = nf;

                        int ins = heapCount++;
                        while (ins > 0)
                        {
                            int p = (ins - 1) >> 1;
                            int pNode = _seaHeap[p];
                            if (_seaF[pNode] <= nf) break;
                            _seaHeap[ins] = pNode;
                            ins = p;
                        }
                        _seaHeap[ins] = nIdx;
                    }
                }
            }

            diag.expanded = iterations;

            if (!reached)
            {
                diag.reason = iterations >= maxIterations ? "iter-cap" : "no-path";
                return null;
            }

            List<Vector3> result = new List<Vector3>(64);
            int trace = goalIdx;
            int safety = 0;
            while (trace != startIdx && trace >= 0 && safety++ < 20000)
            {
                int tx = trace % w;
                int ty = trace / w;
                result.Add(new Vector3(tx, ty, 0f));
                trace = _seaParent[trace];
            }
            result.Reverse();
            diag.reason = "ok";
            return result;
        }

        /// <summary>
        /// NE:2706-2729 SimplifyWaypoints：
        ///   第一遍按最小间距抽稀（首尾必留），第二遍若还超过 pMaxNodes 就等距重采样。
        /// NE 的调用点是 NE:2256 SimplifyWaypoints(pts, 2.6f, 96)。
        /// </summary>
        internal static List<Vector3> SimplifyWaypoints(List<Vector3> pRaw, float pMinDist, int pMaxNodes)
        {
            if (pRaw == null || pRaw.Count <= 2) return pRaw;                        // NE:2708

            List<Vector3> filtered = new List<Vector3>(pRaw.Count);
            filtered.Add(pRaw[0]);                                                   // NE:2711
            for (int i = 1; i < pRaw.Count - 1; i++)                                 // NE:2712
            {
                Vector3 prev = filtered[filtered.Count - 1];
                if (Toolbox.Dist(prev.x, prev.y, pRaw[i].x, pRaw[i].y) >= pMinDist)  // NE:2715
                    filtered.Add(pRaw[i]);
            }
            filtered.Add(pRaw[pRaw.Count - 1]);                                      // NE:2718

            if (filtered.Count <= pMaxNodes) return filtered;                        // NE:2720

            List<Vector3> sampled = new List<Vector3>(pMaxNodes);                    // NE:2722-2728
            sampled.Add(filtered[0]);
            double stride = (double)(filtered.Count - 1) / (pMaxNodes - 1);
            for (int i = 1; i < pMaxNodes - 1; i++)
                sampled.Add(filtered[(int)Math.Round(i * stride)]);
            sampled.Add(filtered[filtered.Count - 1]);
            return sampled;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using EconomyMod.Models;
using EconomyMod.Core.Treasury;
using EconomyMod.Core.Market;

namespace EconomyMod.Core.Trade
{
    /// <summary>
    /// 【2026-12-01 · 虚拟商贸】商队**不再生成任何原版单位**。
    ///
    /// 用户明确要求把「真实单位跑商队」整段删掉（决策见任务书）：
    ///   · 不再 spawnNewUnit / setKingdom / setCity / setProfession，不再驱动原版单位走路；
    ///   · 不再有 AI 护栏依赖（PatchCaravanAiGuard 已改为空实现）、不再有反射挪格子（TryGuardedPlace 已删）；
    ///   · 不再换皮肤、不再发装备（CarryVisualEnabled 恒 false，只为 PatchCaravanStateSkin 的早退编译保留）。
    ///
    /// 现在商队 = 一条**时间轴上的数据**（Trip）：出发时算一趟的时长与货量，
    /// 到期那一刻在账本与库存上结算，路线折线只用来给叠加层画线 + 画位置标记。
    ///
    /// 守恒纪律（与五条线接缝一致）：
    ///   · 货：出发城特产库存 -qty → 到达城特产库存 +qty（端到端，不凭空造货）；
    ///   · 钱：LedgerTransfer.Transfer(City,to → City,from, profit, Trade, "caravan_virtual")，
    ///         profit = qty × 特产现价 × 0.9（10% 视作途中损耗），且不超过到达城城库余额；
    ///   · 结算后 Trip 立即销毁（不再掉头 ⇒ 不存在「来回跑」刷钱），下一年由年度撮合重新生成。
    ///
    /// 路线折线：每 Trip 只算一次并缓存在 Trip 上（CaravanPathNE 的 A* + 简化），
    /// 算不出来就**不画**（绝不退化成两点直线），见 <see cref="CollectPolylines"/>。
    /// </summary>
    internal static class CaravanEngine
    {
        // ═══════════════════════ 常量 ═══════════════════════

        /// <summary>虚拟商队的「速度」：地块距离 / 8 = 秒数（拍板值，不许自行调成像素速度）。</summary>
        private const float TilesPerSecond = 8f;
        private const float MinDurationSec = 3f;
        private const float MaxDurationSec = 12f;

        /// <summary>单趟货量上限（qty = min(20, 出发城特产库存/2)）。</summary>
        private const int MaxQty = 20;

        /// <summary>成交价系数：0.9（其余 10% 记作途中损耗，与旧 Implementation 的陆运 9/10 一致）。</summary>
        private const float PriceFactor = 0.9f;

        /// <summary>配置下限（沿用 UnrestConfig，但至少 3 支/国、12 支全图）。</summary>
        private const int MinPerKingdom = 3;
        private const int MinGlobal = 12;

        /// <summary>折线最多尝试次数：只在**预算耗尽**这种非结论性失败时重试，成功的折线永不再算。</summary>
        private const int MaxRouteTries = 3;
        private const double RouteRetryRealSec = 0.5;

        // ═══════════════════════ Trip ═══════════════════════

        /// <summary>
        /// 一趟在途虚拟商队。**全部字段都是数据**：没有任何 Actor / WorldTile 引用被驱动。
        /// 前 8 个字段是任务书冻结的形状，后面是引擎内部缓存（不参与任何逻辑门）。
        /// </summary>
        internal sealed class Trip
        {
            internal long FromCityId;
            internal long ToCityId;
            internal bool Sea;              // 恒 false（没有海路资产；字段保留给门面 IsSeaAt）
            internal float DepartedAt;      // 出发时的世界时间（秒）
            internal float DurationSec;     // clamp(距离/8, 3, 12)
            internal string Cargo;          // 特产 id（出发城特产，空则 "goods"）
            internal int Qty;               // 发货量 min(20, 库存/2)
            internal bool Settled;

            // ── 引擎内部（不属于规格形状，但每 Trip 只写一次）──
            internal City FromCity;         // 缓存引用：每帧校验存活，销毁即弃
            internal City ToCity;
            internal Kingdom Seller;        // 每国计数用（不依赖 City.kingdom 字段）
            internal List<Vector3> Route;   // 折线缓存（整条，只算一次）
            internal float[] SegLen;        // 分段长度（算折线时顺带算好，插值 O(n) 不再开方）
            internal float TotalLen;
            internal int RouteTries;        // 折线尝试次数（成功即止，上限 MaxRouteTries）
            internal double NextRouteTry;   // 下次重试的真实时间
            internal int Year;
        }

        // ═══════════════════════ 状态 ═══════════════════════

        private static readonly List<Trip> _trips = new List<Trip>(32);
        private static readonly HashSet<long> _dispatchedPairs = new HashSet<long>();

        internal static int ArrivalsThisYear;
        internal static int LostThisYear;

        private static float _lastNow;
        private static int _staggerSlot;

        // ── 对外门面（面板 / 叠加层 / 年度管线都在用，名字不许改）──

        internal static int LandActive { get { return _trips.Count; } }   // 全是陆路（虚拟）
        internal static int SeaActive { get { return 0; } }               // 没有海上商船
        internal static int Count { get { return _trips.Count; } }

        /// <summary>
        /// 换皮肤总开关：**恒 false**。
        /// 只为 PatchCaravanStateSkin 的 early-return 还能编译而保留 —— 虚拟商贸没有单位可换装。
        /// </summary>
        internal static bool CarryVisualEnabled { get { return false; } }

        // ═══════════════════════ 年度生成 ═══════════════════════

        /// <summary>
        /// 年度撮合：每国至少 3 支、全图至少 12 支（配置下限），**同城市对去重**（同向/反向在途都不再派）。
        /// 目的地默认本国城；只有已签通商协定的伙伴国才允许跨国（NationDiplomacy.HasTradeAccess）。
        /// </summary>
        /// <summary>【2026-12-02 · 半年商运】当前已派过的那半个年度：year*2 + (month&gt;=6 ? 1 : 0)。</summary>
        private static int _lastRound = -1;
        /// <summary>计数器归属年份：到达/损耗是"本年"口径，跨半个年度不重置。</summary>
        private static int _counterYear = -1;
        private static float _roundTimer;

        /// <summary>
        /// 【2026-12-02 · 半年商运】每 0.5 秒检查一次游戏月份：跨过半年度就派一轮。
        /// 用户反馈「商人好少、只有每年开始才有、一年没过一半就都到了」⇒ 频次翻倍为半年一次。
        /// 与年度钩子共用同一道闸（<see cref="_lastRound"/>），不会同一年派两遍同样的轮次。
        /// </summary>
        internal static void TickDispatch()
        {
            _roundTimer += Time.deltaTime;
            if (_roundTimer < 0.5f) return;
            _roundTimer = 0f;
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.CaravanEnabled) return;
            int year, month;
            try { year = Date.getCurrentYear(); month = Date.getCurrentMonth(); }
            catch (Exception) { return; }
            int round = year * 2 + (month >= 6 ? 1 : 0);
            if (round == _lastRound) return;
            _lastRound = round;
            SpawnRound(year);
        }

        /// <summary>年度钩子（Caravan.cs）仍然保留：折算成当年第一个半年度，与 TickDispatch 共用同一道闸。</summary>
        internal static void SpawnYear(int year)
        {
            int round = year * 2;
            if (round == _lastRound) return;
            _lastRound = round;
            SpawnRound(year);
        }

        private static void SpawnRound(int year)
        {
            try
            {
                if (year != _counterYear) { _counterYear = year; ArrivalsThisYear = 0; LostThisYear = 0; }
                _dispatchedPairs.Clear();
                CaravanPathNE.NoteYear(year);   // 路径缓存按年份过期

                var cfg = UnrestConfig.Instance;
                if (cfg == null || !cfg.CaravanEnabled) return;

                int per = Math.Max(MinPerKingdom, cfg.CaravanPerKingdom);
                int global = Math.Max(MinGlobal, cfg.CaravanGlobalMax);

                var kingdoms = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (kingdoms == null) return;

                _staggerSlot++;
                for (int i = 0; i < kingdoms.Count && _trips.Count < global; i++)
                {
                    var k = kingdoms[i];
                    if (!UsableKingdom(k)) continue;

                    int mine = TripsOfKingdom(k);
                    int guard = 0;
                    while (mine < per && _trips.Count < global && guard++ < 32)
                    {
                        if (!TryDispatchFor(k, year)) break;   // 没有可用城市对 ⇒ 本国已排满
                        mine++;
                    }
                }
            }
            catch (Exception) { }
        }

        /// <summary>海运：没有船，保持空实现（门面要求存在）。</summary>
        internal static void SpawnSeaYear(int year) { }

        /// <summary>给一个国家派一趟：先挑国内城市对，逢 4 年给一次通商伙伴的机会。</summary>
        private static bool TryDispatchFor(Kingdom pKingdom, int pYear)
        {
            City from = null;
            City to = null;
            if (!TryPickDomesticPair(pKingdom, out from, out to)) return false;

            if (pYear % 4 == 0)
            {
                City partner = PickPartnerCity(pKingdom, from);
                if (partner != null && !InFlight(CityId(from), CityId(partner))) to = partner;
            }
            return Dispatch(pKingdom, from, to, pYear);
        }

        /// <summary>国内城市对：起点按 _staggerSlot 轮转，跳过在途对（双向都算）。</summary>
        private static bool TryPickDomesticPair(Kingdom pKingdom, out City pFrom, out City pTo)
        {
            pFrom = null;
            pTo = null;
            var cities = pKingdom.cities;
            int n = cities != null ? cities.Count : 0;
            if (n < 2) return false;

            for (int a = 0; a < n; a++)
            {
                var ca = cities[(a + _staggerSlot) % n];
                if (!UsableCity(ca)) continue;
                for (int b = 1; b < n; b++)
                {
                    var cb = cities[(a + _staggerSlot + b) % n];
                    if (!UsableCity(cb) || ReferenceEquals(cb, ca)) continue;
                    if (InFlight(CityId(ca), CityId(cb))) continue;   // 同城市对去重
                    pFrom = ca;
                    pTo = cb;
                    return true;
                }
            }
            return false;
        }

        /// <summary>找一座「已签通商协定」的伙伴国城市（没有协定就返回 null ⇒ 只走国内）。</summary>
        private static City PickPartnerCity(Kingdom pSelf, City pExcludeFrom)
        {
            try
            {
                var kingdoms = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (kingdoms == null || pSelf == null) return null;
                long exclude = CityId(pExcludeFrom);
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (!UsableKingdom(k) || ReferenceEquals(k, pSelf)) continue;
                    if (k.data == null || !NationDiplomacy.HasTradeAccess(k.data.id)) continue;
                    var cities = k.cities;
                    if (cities == null) continue;
                    for (int c = 0; c < cities.Count; c++)
                    {
                        var city = cities[c];
                        if (!UsableCity(city)) continue;
                        if (CityId(city) == exclude) continue;
                        return city;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// 发货：算时长与货量、登记 Trip、算一次折线、打一条「虚拟发货」日志。
        /// **库存不足（特产库存为 0 或 /2 后不足 1）就不发货**，不登记 Trip。
        /// </summary>
        private static bool Dispatch(Kingdom pSeller, City pFrom, City pTo, int pYear)
        {
            if (!UsableCity(pFrom) || !UsableCity(pTo)) return false;

            long a = CityId(pFrom);
            long b = CityId(pTo);
            if (a == 0L || b == 0L || a == b) return false;
            if (_dispatchedPairs.Contains(PairKey(a, b))) return false;   // 本年同一对只发一次
            if (InFlight(a, b)) return false;                             // 跨年残留的在途同样去重

            WorldTile fromTile = TileOf(pFrom);
            WorldTile toTile = TileOf(pTo);
            if (fromTile == null || toTile == null) return false;

            int stock = 0;
            try
            {
                var sData = EconomyMod.Core.Data.CityEconomy.Of(pFrom);
                if (sData != null) stock = sData.SpecialtyStock;
            }
            catch (Exception) { }
            if (stock <= 0) return false;                 // 库存不足则不发货

            int qty = stock / 2;
            if (qty > MaxQty) qty = MaxQty;
            if (qty < 1) return false;

            string cargo = null;
            try { cargo = EconomyMod.Core.Data.CityEconomy.GetSpecialty(pFrom); } catch (Exception) { }
            if (string.IsNullOrEmpty(cargo)) cargo = "goods";

            float dist = 0f;
            try { dist = Toolbox.Dist(fromTile.x, fromTile.y, toTile.x, toTile.y); } catch (Exception) { }
            float dur = dist / TilesPerSecond;
            if (dur < MinDurationSec) dur = MinDurationSec;
            else if (dur > MaxDurationSec) dur = MaxDurationSec;

            Trip trip = new Trip
            {
                FromCityId = a,
                ToCityId = b,
                Sea = false,
                DepartedAt = NowWorld(),
                DurationSec = dur,
                Cargo = cargo,
                Qty = qty,
                Settled = false,
                FromCity = pFrom,
                ToCity = pTo,
                Seller = pSeller,
                Year = pYear
            };
            _trips.Add(trip);
            _dispatchedPairs.Add(PairKey(a, b));

            BuildRoute(trip);   // 每 Trip 只算一次（失败也不影响结算，只是不画）

            try
            {
                RuntimeLog.Log("[商贸] 虚拟发货 " + NameOf(pFrom) + "→" + NameOf(pTo)
                    + " 货=" + cargo + " 数量=" + qty + " 预计=" + dur.ToString("0.0") + " 秒");
            }
            catch (Exception) { }
            return true;
        }

        // ═══════════════════════ 每帧 ═══════════════════════

        /// <summary>门面别名（年度管线调 Poll）。</summary>
        internal static void Poll() { Tick(); }

        /// <summary>
        /// 每帧 Tick：先补算缺折线的 Trip（受 A* 帧预算约束），再判到期结算。
        /// 到期判据就是 <c>now - DepartedAt &gt;= DurationSec</c>，结算后立即移除（不掉头、不返程）。
        /// </summary>
        internal static void Tick()
        {
            try
            {
                if (World.world == null) return;
                float now = NowWorld();

                // 读档 / 换世界会让世界时间回退 ⇒ 在途全是旧世界的，直接丢
                if (_lastNow > 0f && now + 0.5f < _lastNow) ClearTrips();
                _lastNow = now;

                if (_trips.Count == 0) return;

                for (int i = _trips.Count - 1; i >= 0; i--)
                {
                    Trip t = _trips[i];
                    if (t == null) { _trips.RemoveAt(i); continue; }
                    try
                    {
                        if (!UsableCity(t.FromCity) || !UsableCity(t.ToCity)) { _trips.RemoveAt(i); continue; }

                        if (!t.Settled && now - t.DepartedAt >= t.DurationSec)
                        {
                            Settle(t);
                            _trips.RemoveAt(i);   // 结算即结束：不返航、不二次结算
                            continue;
                        }

                        if (t.Route == null || t.Route.Count < 2) TryRebuildRoute(t);
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 到站结算：货走库存、钱走 LedgerTransfer（到达城 → 出发城）。
        /// profit = qty × 特产现价 × 0.9，且不超过到达城城库余额；余额为 0 则钱不动、货照走（记损耗）。
        /// </summary>
        private static void Settle(Trip pTrip)
        {
            pTrip.Settled = true;
            City from = pTrip.FromCity;
            City to = pTrip.ToCity;
            if (!UsableCity(from) || !UsableCity(to)) return;

            int moved = 0;
            long paid = 0L;
            long loss = 0L;
            try
            {
                var sData = EconomyMod.Core.Data.CityEconomy.Of(from);
                var dData = EconomyMod.Core.Data.CityEconomy.Of(to);
                if (sData == null || dData == null) return;

                int take = Math.Min(pTrip.Qty, sData.SpecialtyStock);
                if (take > 0)
                {
                    sData.SpecialtyStock -= take;
                    dData.SpecialtyStock += take;
                    moved = take;

                    int unitPrice = 0;
                    var def = SpecialtyCatalog.Lookup(pTrip.Cargo);
                    if (def != null) unitPrice = PriceLevel.Apply(def.BasePrice);

                    if (unitPrice > 0)
                    {
                        long want = (long)Math.Round(take * (double)unitPrice * PriceFactor);
                        loss = (long)Math.Round(take * (double)unitPrice * (1.0 - PriceFactor));
                        int gold = 0;
                        try { gold = CityTreasury.Get(to); } catch (Exception) { }
                        if (gold > 0 && want > gold) want = gold;     // 不得超过到达城城库余额
                        if (want > 0L)
                        {
                            paid = LedgerTransfer.Transfer(LedgerKind.City, to, LedgerKind.City, from,
                                                           want, FlowKind.Trade, "caravan_virtual");
                        }
                    }
                }
            }
            catch (Exception) { }

            ArrivalsThisYear++;
            if (loss > 0L && loss < int.MaxValue) LostThisYear += (int)loss;

            try
            {
                RuntimeLog.Log("[商贸] 到站结算 " + NameOf(from) + "→" + NameOf(to)
                    + " 款=" + paid + (moved > 0 ? " 货=" + moved : " 货=0（库存耗尽）"));
            }
            catch (Exception) { }
        }

        /// <summary>读档/换世界：只丢在途（计数与路径缓存由 Reset 统一清）。</summary>
        private static void ClearTrips()
        {
            _trips.Clear();
            _dispatchedPairs.Clear();
        }

        // ═══════════════════════ 折线（每 Trip 只算一次） ═══════════════════════

        /// <summary>
        /// 只在「还没有折线」时尝试：成功即缓存、永不再算；失败的尝试计入 RouteTries（上限 3 次）。
        /// A* 帧预算耗尽**不计次数**（那不是结论，CaravanPathNE.TryConsumeBudget 是全局每帧 8 次），
        /// 下一帧再来 —— 一年同时派十几支时，折线会自然摊到相邻几帧。
        /// </summary>
        private static void TryRebuildRoute(Trip pTrip)
        {
            if (pTrip.RouteTries >= MaxRouteTries) return;
            double nowReal = NowReal();
            if (nowReal < pTrip.NextRouteTry) return;
            pTrip.NextRouteTry = nowReal + RouteRetryRealSec;
            BuildRoute(pTrip);
        }

        /// <summary>
        /// 算一条折线并缓存到 Trip 上：A*（CaravanPathNE.ComputeLandAStar）→ 两端各贴一个可行走锚点 →
        /// SimplifyWaypoints(2.6f, 96) 简化。**算失败就保持 Route = null ⇒ 叠加层不画**（绝不画直线）。
        /// </summary>
        private static void BuildRoute(Trip pTrip)
        {
            if (pTrip.Route != null && pTrip.Route.Count >= 2) return;

            WorldTile fromTile = TileOf(pTrip.FromCity);
            WorldTile toTile = TileOf(pTrip.ToCity);
            if (fromTile == null || toTile == null) { FailRoute(pTrip); return; }

            WorldTile startAnchor = CaravanPathNE.FindWalkableLandNear(fromTile, 5);
            WorldTile endAnchor = CaravanPathNE.FindWalkableLandNear(toTile, 5);
            if (startAnchor == null) startAnchor = fromTile;
            if (endAnchor == null) endAnchor = toTile;

            if (!CaravanPathNE.TryConsumeBudget()) return;   // 预算耗尽：不算失败、不记次数，下一帧再来

            pTrip.RouteTries++;

            List<Vector3> raw = null;
            try
            {
                CaravanPathNE.LandDiag diag = null;
                raw = CaravanPathNE.ComputeLandAStar(startAnchor, endAnchor, out diag);
            }
            catch (Exception) { raw = null; }

            if (raw == null || raw.Count < 2) { FailRoute(pTrip); return; }

            List<Vector3> pts = new List<Vector3>(raw.Count + 2);
            pts.Add(startAnchor.posV3);
            for (int i = 0; i < raw.Count; i++) pts.Add(raw[i]);
            pts.Add(endAnchor.posV3);

            List<Vector3> simplified = null;
            try { simplified = CaravanPathNE.SimplifyWaypoints(pts, 2.6f, 96); } catch (Exception) { }
            if (simplified == null || simplified.Count < 2) { FailRoute(pTrip); return; }

            // 分段长度一次算好：位置插值不再每帧开方
            int n = simplified.Count;
            float[] seg = new float[n - 1];
            float total = 0f;
            for (int i = 0; i < n - 1; i++)
            {
                float d = 0f;
                try { d = Toolbox.Dist(simplified[i].x, simplified[i].y, simplified[i + 1].x, simplified[i + 1].y); }
                catch (Exception) { d = 0f; }
                seg[i] = d;
                total += d;
            }

            pTrip.Route = simplified;
            pTrip.SegLen = seg;
            pTrip.TotalLen = total;
        }

        /// <summary>折线失败：达到尝试上限才记日志（预算类失败不刷屏），并把 Route 保持为 null ⇒ 不画。</summary>
        private static void FailRoute(Trip pTrip)
        {
            if (pTrip.RouteTries < MaxRouteTries) return;
            try
            {
                RuntimeLog.Log("[商贸] 折线失败 " + NameOf(pTrip.FromCity) + "→" + NameOf(pTrip.ToCity));
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 按进度在折线上插值取点（0 → 起点，1 → 终点）。**只用于画位置标记**，不驱动任何单位。
        /// </summary>
        private static Vector3 PointOnRoute(Trip pTrip, float pNow)
        {
            List<Vector3> r = pTrip.Route;
            if (r == null || r.Count == 0) return Vector3.zero;
            if (r.Count == 1) return r[0];

            float p = 0f;
            if (pTrip.DurationSec > 0.01f) p = (pNow - pTrip.DepartedAt) / pTrip.DurationSec;
            if (p < 0f) p = 0f; else if (p > 1f) p = 1f;

            float total = pTrip.TotalLen;
            if (total <= 0.001f) return r[0];

            float want = total * p;
            float acc = 0f;
            float[] seg = pTrip.SegLen;
            for (int i = 0; i < r.Count - 1; i++)
            {
                float d = seg != null && i < seg.Length ? seg[i] : 0f;
                if (d <= 0.0001f) continue;
                if (acc + d >= want)
                {
                    float k = (want - acc) / d;
                    if (k < 0f) k = 0f; else if (k > 1f) k = 1f;
                    return Vector3.Lerp(r[i], r[i + 1], k);
                }
                acc += d;
            }
            return r[r.Count - 1];
        }

        /// <summary>是否可画：有折线且至少两节点。CollectPolylines / CollectRoutes 的过滤条件必须一致（下标要对齐）。</summary>
        private static bool Drawable(Trip pTrip)
        {
            return pTrip != null && pTrip.Route != null && pTrip.Route.Count >= 2;
        }

        // ═══════════════════════ 门面（叠加层 / 面板用） ═══════════════════════

        /// <summary>
        /// 路线叠加层：输出**真实折线**（A* 结果，缓存在 Trip 上）。没有折线的 Trip 直接跳过 ——
        /// 绝不退化成「出发城 → 目的地」两点直线（那正是截图里「直线跨水」的来源）。
        /// 列表是只读引用，调用方不许改内容。
        /// </summary>
        internal static void CollectPolylines(List<List<Vector3>> into)
        {
            if (into == null) return;
            into.Clear();
            for (int i = 0; i < _trips.Count; i++)
            {
                Trip t = _trips[i];
                if (!Drawable(t)) continue;
                into.Add(t.Route);
            }
        }

        /// <summary>
        /// 与 <see cref="CollectPolylines"/> **同序同集合**（下标一一对应）。
        /// From = 折线上按进度插值出来的当前位置（只给标记用），To = 折线终点，Sea 恒 false。
        /// </summary>
        internal static void CollectRoutes(List<MerchantUnits.Route> into)
        {
            if (into == null) return;
            into.Clear();
            float now = NowWorld();
            for (int i = 0; i < _trips.Count; i++)
            {
                Trip t = _trips[i];
                if (!Drawable(t)) continue;
                into.Add(new MerchantUnits.Route
                {
                    From = PointOnRoute(t, now),
                    To = t.Route[t.Route.Count - 1],
                    Sea = t.Sea
                });
            }
        }

        /// <summary>没有海上商船，恒 false（面板按它选「跟商船 / 跟商队」文案）。</summary>
        internal static bool IsSeaAt(int index)
        {
            if (index < 0 || index >= _trips.Count) return false;
            Trip t = _trips[index];
            return t != null && t.Sea;
        }

        /// <summary>视角跟到某支虚拟商队的**当前位置**（折线插值点）。</summary>
        internal static void Focus(int index)
        {
            try
            {
                if (index < 0 || index >= _trips.Count) return;
                Trip t = _trips[index];
                if (!Drawable(t)) return;

                Vector3 pos = PointOnRoute(t, NowWorld());
                var mv = MapBox.instance != null && MapBox.instance.camera != null
                    ? MapBox.instance.camera.GetComponent<MoveCamera>() : null;
                if (mv != null) mv.focusOn(pos);
            }
            catch (Exception) { }
        }

        /// <summary>换局 / 新地图 / 热重载：清空在途与缓存（年度管线会调）。</summary>
        internal static void Reset()
        {
            try
            {
                ClearTrips();
                CaravanUnits.Clear();          // 旧实现遗留的注册表，保留调用语义（现恒为空）
                CaravanPathNE.ResetCache();
            }
            catch (Exception) { }
            _staggerSlot = 0;
            _lastRound = -1;      // 【2026-12-02】换局后重新从"当前半年度"起算
            _counterYear = -1;
            _roundTimer = 0f;
            _lastNow = 0f;
            ArrivalsThisYear = 0;
            LostThisYear = 0;
        }

        // ═══════════════════════ 小工具 ═══════════════════════

        private static float NowWorld()
        {
            try { if (World.world != null) return (float)World.world.getCurWorldTime(); } catch (Exception) { }
            return Time.time;
        }

        private static double NowReal()
        {
            try { return Time.realtimeSinceStartup; } catch (Exception) { return 0.0; }
        }

        private static WorldTile TileOf(City pCity)
        {
            if (pCity == null) return null;
            try { return pCity.getTile(false); } catch (Exception) { return null; }
        }

        private static long CityId(City pCity)
        {
            try { if (pCity != null && pCity.data != null) return pCity.data.id; } catch (Exception) { }
            return 0L;
        }

        private static long PairKey(long a, long b)
        {
            long lo = a < b ? a : b;
            long hi = a < b ? b : a;
            return lo * 1000003L + hi;      // 双向同键：同向/反向都算同一对
        }

        private static string NameOf(City pCity)
        {
            if (pCity == null) return "?";
            try { return pCity.name; } catch (Exception) { return "?"; }
        }

        private static bool UsableCity(City pCity)
        {
            if (pCity == null) return false;
            try { return !pCity.isRekt() && pCity.data != null; } catch (Exception) { return false; }
        }

        private static bool UsableKingdom(Kingdom pKingdom)
        {
            if (pKingdom == null) return false;
            try { return !pKingdom.isRekt() && pKingdom.cities != null && pKingdom.cities.Count >= 2; }
            catch (Exception) { return false; }
        }

        /// <summary>同城市对是否已有一趟在途（**双向都算**，任务书要求去重）。</summary>
        private static bool InFlight(long a, long b)
        {
            if (a == 0L || b == 0L) return false;
            for (int i = 0; i < _trips.Count; i++)
            {
                Trip t = _trips[i];
                if (t == null) continue;
                if ((t.FromCityId == a && t.ToCityId == b) || (t.FromCityId == b && t.ToCityId == a)) return true;
            }
            return false;
        }

        private static int TripsOfKingdom(Kingdom pKingdom)
        {
            int n = 0;
            for (int i = 0; i < _trips.Count; i++)
            {
                Trip t = _trips[i];
                if (t != null && ReferenceEquals(t.Seller, pKingdom)) n++;
            }
            return n;
        }
    }

    /// <summary>
    /// 【2026-12-01 · 已停用】原「在途商队单位注册表」。
    ///
    /// 虚拟商贸不再生成任何原版单位，所以这里永远是空的；
    /// 保留同名 API 只是为了让**不许改的文件**（Core/Military/ArmyCommands.cs 的「商队驮夫不征」、
    /// Core/Patches/PatchCaravanStateSkin.cs 的换皮肤早退）继续编译 —— 它们读到的恒为 false。
    /// </summary>
    internal static class CaravanUnits
    {
        internal static void Add(Actor a) { }
        internal static void Remove(Actor a) { }
        internal static bool IsCaravan(Actor a) { return false; }
        internal static bool IsCarrying(Actor a) { return false; }
        internal static void SetCarrying(Actor a, bool on) { }
        internal static void Clear() { }
    }
}

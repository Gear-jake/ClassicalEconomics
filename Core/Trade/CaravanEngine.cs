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
    /// 路线折线：每 Trip 只算一次并缓存在 Trip 上（陆路 = CaravanPathNE 的 A* + 简化；
    /// 【2026-12-02】海路 = 水面 A*（CaravanPathNE.ComputeSeaAStar，逐格；陆地是船的障碍，必须绕），
    /// 算不出来就**不画**（绝不退化成「出发城 → 目的地」的穿山跨陆直线），见 <see cref="CollectPolylines"/>。
    /// </summary>
    internal static class CaravanEngine
    {
        // ═══════════════════════ 常量 ═══════════════════════

        /// <summary>虚拟商队的「速度」：地块距离 / 8 = 秒数（拍板值，不许自行调成像素速度）。</summary>
        // 【2026-12-02 · 速度口径】单趟耗时 = 路线格数 ÷ 速度（真实秒），所以**长短路线自然拉开**：
        //   40 格 ≈ 20 秒、10 格 ≈ 5 秒。夹逼只留一个很宽的护栏（防止 0 距离/极端地图）。
        // 速度可在 UnrestConfig.CaravanSpeed / SeaCaravanSpeed 里调；<=0 时回落这里。
        internal const float DefaultLandSpeed = 2.0f;    // 格 / 真实秒
        internal const float DefaultSeaSpeed = 3.0f;
        // 【2026-12-02 · 口径定稿】时长单位 = **世界秒**（World.getCurWorldTime）：
        //   世界时间随游戏倍速缩放 ⇒ 5 速下同一趟的屏幕上耗时是 1 速的 1/5，符合「速度与游戏内速度绑定」。
        //   参考尺度：本档 1 个游戏年 ≈ 20 世界秒（5 速下约 4 真实秒）。
        private const float MinDurationSec = 5f;
        private const float MaxDurationSec = 120f;

        /// <summary>
        /// 【2026-12-02 · C 海运】海路「速度」：地块距离 / 12 = 秒数，夹 6~30 秒。
        /// 分母比陆运大（海面直航快 1.5 倍），但时长上下限都抬高一档 —— 装船、出港、靠岸要时间，
        /// 不能让近在咫尺的两座港城 3 秒就到。（水面也要绕陆地，时长不必额外补贴绕行。）
        /// </summary>
        private const float SeaMinDurationSec = 6f;
        private const float SeaMaxDurationSec = 150f;

        /// <summary>找下水点的搜索半径（格）：城地块外圈 r≤6 内找不到水格就不算港城。</summary>
        private const int SeaAnchorRadius = 6;

        /// <summary>单趟货量上限（qty = min(20, 出发城特产库存/2)）。</summary>
        private const int MaxQty = 20;

        /// <summary>成交价系数：0.9（其余 10% 记作途中损耗，与旧 Implementation 的陆运 9/10 一致）。</summary>
        private const float PriceFactor = 0.9f;

        /// <summary>配置下限（沿用 UnrestConfig，但至少 3 支/国、12 支全图）。上限本身见 <see cref="GlobalCap"/>。</summary>
        private const int MinPerKingdom = 3;
        private const int MinGlobal = 12;

        /// <summary>
        /// 【2026-12-02 · A 错峰发车】两趟之间的放行间隔（秒，真实时间）。
        /// 取 2.0：正好落在建议区间 1.5~3 的中段 ——
        ///   · 比 1.5 慢，玩家才看得清「陆续出发」而不是一簇；也才看得出路线叠加层在动；
        ///   · 比 3 快，一国 3 支 × 十几个国（全图上限 48）几十秒内能放完，不会拖成「一整年都派不齐」；
        /// 且 2 秒 > 最短陆运时长 3 秒的一半，队列推进节奏与到站节奏不会撞在一起（不会同一帧派完又收完）。
        /// </summary>
        // 【2026-12-02 · 实机修】实测一个游戏年只有约 4 真实秒 ⇒ 半年度轮次每 2 秒一次。
        // 放行间隔必须明显短于轮次，否则「队列刚填好就被下一轮清掉」，一趟都派不出去。
        private const float DispatchIntervalSec = 0.2f;   // 【2026-12-02】0.75 → 0.2：放行更快，商队在场面上的总数随之翻倍

        /// <summary>
        /// 【2026-12-07 · 全图贸易】终点采样次数上限：每次配对最多随机试 24 座全图城市。
        /// 323 座城两两配对是 5 万对，全扫会卡帧；24 次采样在「敌对国只占少数」时命中率接近 100%，
        /// 24 次全不中 ⇒ 本年这一趟放弃（计入 <see cref="_statSampleFails"/>，不重试、不做第二圈全扫）。
        /// </summary>
        private const int DestSampleTries = 24;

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
            internal bool Sea;              // 【2026-12-02】true = 海路（SpawnSeaYear 派、BuildSeaRoute 画、叠加层紫色）
            internal float DepartedAt;      // 出发时的世界时间（秒）
            internal float DurationSec;     // 陆路 clamp(距离/8, 3, 12)；海路 clamp(距离/12, 6, 30)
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

        /// <summary>【2026-12-02 · C 海运】海路同城市对去重（与陆路的 <see cref="_dispatchedPairs"/> 分开）：
        /// 同一对城可以既有陆商又有海船，但同一类航线只留一趟。按年重置（SpawnSeaYear 开头清）。</summary>
        private static readonly HashSet<long> _seaPairs = new HashSet<long>();

        /// <summary>【2026-12-02 · A 错峰发车】排程队列里的一项：某国还剩几趟额度（Sea=走海路分支）。</summary>
        private sealed class StaggerJob
        {
            internal Kingdom Kingdom;
            internal int Remaining;
            internal int Year;
            internal bool Sea;
        }

        /// <summary>陆路排程队列（每国一项，额度递减；放完一趟挪到队尾 ⇒ 各国轮流出发）。</summary>
        private static readonly List<StaggerJob> _landQueue = new List<StaggerJob>(16);

        /// <summary>海路排程队列（年度排一次，每国 1 趟）。</summary>
        private static readonly List<StaggerJob> _seaQueue = new List<StaggerJob>(16);

        /// <summary>错峰放行计时器（秒，真实时间）。</summary>
        private static float _pumpTimer;

        internal static int ArrivalsThisYear;
        internal static int LostThisYear;

        private static float _lastNow;
        private static int _staggerSlot;

        // ── 【2026-12-07 · 全图贸易】本轮统计：一轮 = 一个半年度的派发过程 ──
        //   收尾（派发队列排空 / 下一轮开始）打一行「[商队] 全图贸易：本轮派发 N 条（跨 M 国，敌对跳过 K 次）」，
        //   便于实机核对全图贸易真的跑起来了。计数器只在内存里，不进存档。
        private static bool _statOpen;
        private static int _statDispatched;
        private static int _statEnemySkips;
        private static int _statSampleFails;
        private static readonly HashSet<long> _statForeign = new HashSet<long>();
        /// <summary>「已启用」只打一次，不随轮次刷屏（换局 Reset 后重新打）。</summary>
        private static bool _announcedAllMap;

        /// <summary>
        /// 终点采样用的 xorshift32 种子：**故意不用 UnityEngine.Random** ——
        /// 那会消耗原版全局随机流，等于让模组的商队配对影响原版事件/战斗的随机结果。
        /// 每轮（SpawnRound）按年份与轮转起点重播种子 ⇒ 同一年同一轮的采样可复现。
        /// </summary>
        private static uint _sampleSeed = 0x9E3779B9u;

        // ── 对外门面（面板 / 叠加层 / 年度管线都在用，名字不许改）──

        internal static int LandActive { get { return CountOf(false); } }   // 只数陆路
        internal static int SeaActive { get { return CountOf(true); } }     // 只数海路（SpawnSeaYear 派出去的真航次）
        internal static int Count { get { return _trips.Count; } }

        /// <summary>
        /// 换皮肤总开关：**恒 false**。
        /// 只为 PatchCaravanStateSkin 的 early-return 还能编译而保留 —— 虚拟商贸没有单位可换装。
        /// </summary>
        internal static bool CarryVisualEnabled { get { return false; } }

        // ═══════════════════════ 年度生成 ═══════════════════════

        /// <summary>
        /// 年度撮合：每国至少 3 支、全图至少 12 支（配置下限），**同城市对去重**（同向/反向在途都不再派）。
        /// 【2026-12-07 · 全图贸易】目的地改为**全图随机采样**（跨国优先、同国兜底），只有**敌对国**被跳过；
        /// 已签通商协定（NationDiplomacy.HasTradeAccess）的伙伴国仍然优先，但不再是跨国的前提。
        /// </summary>
        /// <summary>【2026-12-02 · 半年商运】当前已派过的那半个年度：year*2 + (month&gt;=6 ? 1 : 0)。</summary>
        private static int _lastRound = -1;
        /// <summary>计数器归属年份：到达/损耗是"本年"口径，跨半个年度不重置。</summary>
        private static int _counterYear = -1;
        /// <summary>半年度闸门的轮询计时器（每 0.5 秒看一次月份）。</summary>
        private static float _roundTimer;

        /// <summary>
        /// 【2026-12-02 · 半年商运 + 错峰发车】每帧两件事：
        ///   ① 每 0.5 秒看一次游戏月份：跨过半年度就**排程**一轮（只填队列，不当场派完）；
        ///   ② 队列非空时每 <see cref="DispatchIntervalSec"/> 秒放行一趟（<see cref="PumpOne"/>）。
        /// 于是半个年度里的商队是「陆续出发」的：不再是开局一瞬全部上路、
        /// 一年没过一半地图就空了（那正是「商人好少」的观感来源）。
        /// 与年度钩子共用同一道闸（<see cref="_lastRound"/>），同一年不会排两遍同样的轮次。
        /// </summary>
        internal static void TickDispatch()
        {
            // 【2026-12-12 · 冲突裁决 · 让位】Civilizations 的 PlanTrip/Deliver 是**实体商队**：选货扣出发城库存、
            //   到货直接 takeResource(gold)。我们在同一城对上再搬一次 = 同一批货被搬两次，我方 MoneyFlow 还会
            //   多出一笔无法归因的金币流出。裁决：它在场时我们的派发整段跳过（只保留在途航次的收尾）。
            if (Core.Compat.ConflictRules.YieldCaravan)
            {
                Core.Compat.ConflictRules.NoteOnce("caravan_yield_civ", "[让位] Civilizations 在场 ⇒ 我们的商队派发停用（搬货交给它的实体商队）");
                return;
            }

            float dt = Time.deltaTime;

            // ① 半年度闸门（每 0.5 秒判一次，不逐帧读 Date）
            _roundTimer += dt;
            if (_roundTimer >= 0.5f)
            {
                _roundTimer = 0f;
                TryOpenRound();
            }

            // ② 错峰放行：没有排队就零开销（顺手把本轮汇总日志收尾）
            if (_landQueue.Count == 0 && _seaQueue.Count == 0) { _pumpTimer = 0f; FlushRoundStats(); return; }
            _pumpTimer += dt;
            if (_pumpTimer < DispatchIntervalSec) return;
            _pumpTimer = 0f;
            PumpOne();
        }

        /// <summary>半年度闸门：跨轮次才排程（year*2 + 上半年0/下半年1）。</summary>
        private static void TryOpenRound()
        {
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

        /// <summary>
        /// 年度钩子（Caravan.cs）仍然保留：折算成当年第一个半年度，与 TickDispatch 共用同一道闸。
        /// 【2026-12-02 · A】判据由 <c>==</c> 收紧为 <c>&lt;=</c>：本年任何一轮（含下半年轮）已经排过就不再排 ——
        /// 否则年度钩子在半年轮刚排完队列时会把队列清空重排，错峰节奏被打断（幂等优先）。
        /// </summary>
        internal static void SpawnYear(int year)
        {
            int round = year * 2;
            if (round <= _lastRound) return;
            _lastRound = round;
            SpawnRound(year);
        }

        /// <summary>
        /// 【A 错峰发车】排程一轮：只把「还有额度可用」的国家填进队列（额度 = per − 本国在途），
        /// **不在这里 Dispatch**。<see cref="_dispatchedPairs"/> 仍是每轮开头清一次 ⇒
        /// 「同一城市对一轮只派一趟」的去重语义不变，只是派发时点被摊到了后续几秒里。
        /// </summary>
        private static void SpawnRound(int year)
        {
            try
            {
                // 【2026-12-12 · 冲突裁决】排程入口同样闸住：年度钩子 Caravan.SpawnYear / 半年轮都从这里进，
                //   只闸 TickDispatch 的话年度钩子仍会往队列里填（队列不清空就会一直攒着，纯浪费）。
                if (Core.Compat.ConflictRules.YieldCaravan) return;

                if (year != _counterYear) { _counterYear = year; ArrivalsThisYear = 0; LostThisYear = 0; }
                _dispatchedPairs.Clear();
                CaravanPathNE.NoteYear(year);   // 路径缓存按年份过期

                _landQueue.Clear();
                // 【2026-12-02 · 实机修】不要在这里清零 _pumpTimer：实测一个游戏年只有约 4 真实秒、
                // 半年度轮次每 2 秒就来一次，清零放行计时器会让它永远攒不到 DispatchIntervalSec，
                // 队列被反复清空却一趟都派不出去（日志里一条「虚拟发货」都没有）。
                _staggerSlot++;                 // 起点轮转：每轮从不同的城开始挑，避免总派同一条线

                // 【2026-12-07 · 全图贸易】上一轮没能自然收尾（被全局上限清空 / 换季）就先补一行汇总，
                // 再开本轮的统计窗与采样种子 —— 保证「一轮一行」不丢、也不重复。
                FlushRoundStats();
                _statOpen = true;
                _statDispatched = 0;
                _statEnemySkips = 0;
                _statSampleFails = 0;
                _statForeign.Clear();
                _sampleSeed = (uint)(year * 2654435761u + (uint)_staggerSlot * 40503u + 0x9E3779B9u);
                if (_sampleSeed == 0u) _sampleSeed = 0x1u;
                if (!_announcedAllMap)
                {
                    _announcedAllMap = true;
                    try
                    {
                        RuntimeLog.Log("[商队] 全图贸易：已启用（起点取本国城、终点全图随机采样 "
                            + DestSampleTries + " 次/趟；敌对国跳过；已签通商协定的伙伴国优先）");
                    }
                    catch (Exception) { }
                }

                var cfg = UnrestConfig.Instance;
                if (cfg == null || !cfg.CaravanEnabled) return;

                int per = Math.Max(MinPerKingdom, cfg.CaravanPerKingdom);

                var kingdoms = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (kingdoms == null) return;

                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (!UsableKingdom(k)) continue;
                    int quota = per - TripsOfKingdom(k);      // 上一轮还在途的算进配额
                    if (quota <= 0) continue;
                    _landQueue.Add(new StaggerJob { Kingdom = k, Remaining = quota, Year = year, Sea = false });
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 【C 海运】年度排程：每国最多 1 趟海路，入同一个错峰泵（陆路队列放完才轮到海路）。
        /// 端点必须是「能出海的城」（<see cref="IsSeaPort"/>）；凑不出两座港城的国家不排队。
        /// 海路 Trip.Sea=true，结算与陆路完全同一条路径（<see cref="Dispatch"/> → <see cref="Settle"/>），
        /// 不另开账、不改结算公式。
        /// </summary>
        internal static void SpawnSeaYear(int year)
        {
            try
            {
                var cfg = UnrestConfig.Instance;
                if (cfg == null || !cfg.CaravanEnabled) return;

                _seaQueue.Clear();
                _seaPairs.Clear();                 // 海路去重按年重置：同一年同一对港城只派一趟
                _seaPortCache.Clear();              // 港城判定按年重算（城址/填海会变）

                var kingdoms = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (kingdoms == null) return;

                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (!UsableKingdom(k)) continue;
                    // 【2026-12-07 · 全图贸易】只要有 1 座港城就能出海（终点在全图，不再要求国内凑两座）
                    if (!HasAnySeaPort(k)) continue;
                    _seaQueue.Add(new StaggerJob { Kingdom = k, Remaining = 3, Year = year, Sea = true });   // 【2026-12-02】1 → 3：海商也多几趟
                }
            }
            catch (Exception) { }
        }

        /// <summary>【A】陆/海交替放行的偏好位（一轮陆、一轮海）。</summary>
        private static bool _preferSea;

        /// <summary>
        /// 【A】放行一趟：陆路与海路**交替**放行。
        /// 全局上限**每放行前都复查** —— 队列里预留的名额不会越过上限。
        ///
        /// 【2026-12-02 · 实机修】原来写的是「陆路队列放完才轮海路」。但陆路每半年度都会重填，
        /// 而陆路排程本身就可能超过半个年度（3 支/国 × 多国 × 2 秒/趟），海路队列**永远轮不到**，
        /// 表现就是玩家「一只海商都看不见」。改成交替后，两种商队按同一节奏出现。
        /// </summary>
        private static void PumpOne()
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.CaravanEnabled) { _landQueue.Clear(); _seaQueue.Clear(); return; }

            int global = GlobalCap(cfg);
            if (_trips.Count >= global) { _landQueue.Clear(); _seaQueue.Clear(); return; }

            bool hasLand = _landQueue.Count > 0;
            bool hasSea = _seaQueue.Count > 0;
            if (!hasLand && !hasSea) return;

            bool doSea = hasSea && (!hasLand || _preferSea);
            _preferSea = !doSea;                 // 下一趟换另一种，保证两边都推进
            if (doSea) PumpQueue(_seaQueue, global);
            else PumpQueue(_landQueue, global);
        }

        /// <summary>
        /// 队列轮转：取队首的国家派一趟；成功且还有额度就挪到队尾（各国轮流放行，不会先把一国抽干）。
        /// 失败（城市对用尽 / 库存为 0 / 无港城）⇒ 该国本轮淘汰，不再占队列。
        /// </summary>
        private static void PumpQueue(List<StaggerJob> pQueue, int pGlobal)
        {
            StaggerJob job = pQueue[0];
            pQueue.RemoveAt(0);
            if (job == null || job.Kingdom == null || job.Remaining <= 0) return;
            if (_trips.Count >= pGlobal) { pQueue.Clear(); return; }

            bool ok = job.Sea ? DispatchSea(job.Kingdom, job.Year) : TryDispatchFor(job.Kingdom, job.Year);
            if (!ok) return;

            job.Remaining--;
            if (job.Remaining > 0) pQueue.Add(job);
        }

        /// <summary>
        /// 【B 取消硬上限】全局上限的解释：
        ///   · &lt;= 0 ⇒ **不限**（int.MaxValue，玩家想铺满就铺满）；
        ///   · 1 .. MinGlobal-1 ⇒ 抬到 MinGlobal（12 支的下限不许被配置破掉）；
        ///   · 其余照填。
        /// 旧实现是 Math.Max(MinGlobal, cfg.CaravanGlobalMax)：<=0 会被静默抬成 12，等于「关不掉也不放大」。
        /// </summary>
        private static int GlobalCap(UnrestConfig pCfg)
        {
            int v = pCfg != null ? pCfg.CaravanGlobalMax : MinGlobal;
            if (v <= 0) return int.MaxValue;
            if (v < MinGlobal) v = MinGlobal;
            return v;
        }

        /// <summary>
        /// 【2026-12-07 · 全图贸易】给一个国家派一趟陆路：起点本国、终点全图。
        /// 逢 4 年先让「已签通商协定」的伙伴国插队（协定优先），插不上就用采样出来的终点。
        /// </summary>
        private static bool TryDispatchFor(Kingdom pKingdom, int pYear)
        {
            City from;
            City to;
            if (!TryPickGlobalPair(pKingdom, false, out from, out to)) return false;

            if (pYear % 4 == 0)
            {
                City partner = PickPartnerCity(pKingdom, from);
                // 伙伴国只做「优先」不做「唯一」：换成伙伴城之前必须先过敌对判据与去重，
                // 否则撞上一个本年已派/在途的伙伴城会把整趟作废（旧实现在这里直接丢配额）。
                if (partner != null
                    && !IsEnemyPair(pKingdom, partner.kingdom)
                    && PairFree(false, CityId(from), CityId(partner)))
                {
                    to = partner;
                }
            }
            return Dispatch(pKingdom, from, to, pYear, false);
        }

        /// <summary>
        /// 【2026-12-07 · 全图贸易】全图配对（陆路 / 海路同一套）：起点固定本国一座可用城，
        /// 终点从**全图任意城**里做**有界随机采样**（<see cref="DestSampleTries"/> 次）。
        ///
        /// 采样规则：
        ///   · 跨国优先：命中「可用 + 非同国 + 敌对判据放行 + 本年这一对还没派过」的外国城就立刻用；
        ///   · 同国兜底：采样里撞到本国城先记下，24 次都没撞到外国城才用它（不必强求跨国）；
        ///   · 敌对国（<see cref="IsEnemyPair"/>）与本年已派/在途的对**跳过并计数**，继续采下一个；
        ///   · 24 次全不中 ⇒ 本年这一趟放弃（<see cref="_statSampleFails"/> +1），绝不做第二圈全扫。
        /// </summary>
        private static bool TryPickGlobalPair(Kingdom pKingdom, bool pSea, out City pFrom, out City pTo)
        {
            pFrom = null;
            pTo = null;
            try
            {
                pFrom = PickOriginCity(pKingdom, pSea);
                if (pFrom == null) return false;
                long ia = CityId(pFrom);
                if (ia == 0L) return false;

                var world = World.world;
                var cities = world != null && world.cities != null ? world.cities.list : null;
                int n = cities != null ? cities.Count : 0;
                if (n < 2) return false;

                City sameKingdom = null;
                for (int t = 0; t < DestSampleTries; t++)
                {
                    var c = cities[(int)(NextSample() % (uint)n)];
                    if (!UsableCity(c) || ReferenceEquals(c, pFrom)) continue;
                    if (pSea && !IsSeaPort(c)) continue;          // 海路终点也必须是港城
                    long ib = CityId(c);
                    if (ib == 0L || ib == ia) continue;
                    if (!PairFree(pSea, ia, ib)) continue;        // 本年已派 / 在途（双向同键）
                    if (IsEnemyPair(pKingdom, c.kingdom)) { _statEnemySkips++; continue; }

                    if (c.kingdom != null && !ReferenceEquals(c.kingdom, pKingdom))
                    {
                        pTo = c;                                  // 跨国优先，命中即用
                        return true;
                    }
                    if (sameKingdom == null) sameKingdom = c;      // 同国兜底，继续找跨国的
                }

                if (sameKingdom != null) { pTo = sameKingdom; return true; }
                _statSampleFails++;
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>
        /// 【2026-12-07 · 全图贸易】起点：本国按 <see cref="_staggerSlot"/> 轮转的第一座可用城
        /// （海路还要求是港城）。起点留在本国，是为了「每个国家都派得出车」。
        /// </summary>
        private static City PickOriginCity(Kingdom pKingdom, bool pSea)
        {
            var cities = pKingdom != null ? pKingdom.cities : null;
            int n = cities != null ? cities.Count : 0;
            if (n <= 0) return null;
            for (int i = 0; i < n; i++)
            {
                var c = cities[(i + _staggerSlot) % n];
                if (!UsableCity(c)) continue;
                if (CityId(c) == 0L) continue;
                if (pSea && !IsSeaPort(c)) continue;
                return c;
            }
            return null;
        }

        /// <summary>找一座「已签通商协定」的伙伴国城市（没有协定就返回 null ⇒ 用全图采样出来的终点）。</summary>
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

        // ═══════════════════════ 海运（2026-12-02 · C） ═══════════════════════

        /// <summary>
        /// 【C · 2026-12-07 全图贸易】给一个国家派一趟海路：起点本国港城、终点全图任意港城（敌对跳过）。
        /// 逢 4 年同样让通商伙伴的海外港插队。**不再有「国内港对优先 / 全图兜底」两级** ——
        /// 统一走 <see cref="TryPickGlobalPair"/>，海陆只差一个「两端都要是港城」的端点条件。
        /// </summary>
        private static bool DispatchSea(Kingdom pKingdom, int pYear)
        {
            City from;
            City to;
            if (!TryPickGlobalPair(pKingdom, true, out from, out to)) return false;

            if (pYear % 4 == 0)
            {
                City partner = PickPartnerSeaCity(pKingdom, from);
                if (partner != null
                    && !IsEnemyPair(pKingdom, partner.kingdom)
                    && PairFree(true, CityId(from), CityId(partner)))
                {
                    to = partner;
                }
            }
            return Dispatch(pKingdom, from, to, pYear, true);
        }

        /// <summary>伙伴国的一座港城（没有通商协定 / 对方没有港城就返回 null ⇒ 用全图采样出来的终点）。</summary>
        private static City PickPartnerSeaCity(Kingdom pSelf, City pExcludeFrom)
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
                        if (!UsableCity(city) || !IsSeaPort(city)) continue;
                        long id = CityId(city);
                        if (id == 0L || id == exclude) continue;
                        return city;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// 【C】港城判定缓存（城 id → 能不能出海）。一城要扫约 120 格，全图采样的每趟又要对 24 座城反复判，
        /// 不缓存的话「凑不出航线」的国家会在一帧里做上万次 GetTileSimple ⇒ 卡帧。
        /// 年度排程（SpawnSeaYear）与换局（Reset）各清一次：城址与地形一年内不会变。
        /// </summary>
        private static readonly Dictionary<long, bool> _seaPortCache = new Dictionary<long, bool>(64);

        /// <summary>
        /// 【C · 海运】一座城能不能出海 —— 全模块唯一的「能出海」判据（引擎里所有海路分支都走它）。
        ///
        /// 反编译查证（decomp/base）：**City 上没有任何 hasAccessToOcean / isPort 之类的现成 API**
        /// （City.cs 里与海有关的只有 recalculateCityTile 判 Type.ocean 来挑城地块，以及 buildings_dict_type）；
        /// 现成的海域判据都在别的类型上：
        ///   · TileTypeBase.ocean（TileTypeBase.cs:142，public bool）—— 直接读 WorldTile.Type.ocean；
        ///   · BaseSimObject.isInWater()（BaseSimObject.cs:326，internal，模组调不到）；
        ///   · OceanHelper.goodForNewDock(WorldTile)（tools/OceanHelper.cs:9，港口选址，不等于「城能出海」）。
        /// 所以按「城所在地块外圈能不能找到可走水格」判：
        ///   ① 城地块本身是水，或 r ≤ SeaAnchorRadius 的环边上有水（海岸城，最常见）；
        ///   ② 城里有 type_docks 码头且码头落在水面上（城地块被建筑/堤岸占住时仍算港城）。
        /// 判据与寻路共用 CaravanPathNE.FindWaterTileNear，保证「判成港城」⇔「一定能拿到下水点」。
        /// buildings_dict_type 是 public（City.cs:26），Building.current_tile 是 public（BaseSimObject.cs:10）。
        /// </summary>
        internal static bool IsSeaPort(City pCity)
        {
            long id = CityId(pCity);
            if (id == 0L) return false;

            bool cached;
            if (_seaPortCache.TryGetValue(id, out cached)) return cached;

            bool ok = ComputeSeaPort(pCity);
            _seaPortCache[id] = ok;
            return ok;
        }

        /// <summary>真正的判定（不查缓存）：城地块外圈找可走水格，或城里码头落在水面上。</summary>
        private static bool ComputeSeaPort(City pCity)
        {
            WorldTile t = TileOf(pCity);
            if (t == null) return false;

            WorldTile anchor = null;
            try { anchor = CaravanPathNE.FindWaterTileNear(t, SeaAnchorRadius); } catch (Exception) { }
            if (anchor != null) return true;

            try
            {
                List<Building> docks;
                if (pCity.buildings_dict_type.TryGetValue("type_docks", out docks) && docks != null)
                {
                    for (int i = 0; i < docks.Count; i++)
                    {
                        var b = docks[i];
                        if (b != null && CaravanPathNE.IsWalkableWaterTile(b.current_tile)) return true;
                    }
                }
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>
        /// 【2026-12-07 · 全图贸易】这个国家有没有海路可走：**至少一座能出海的城**即可。
        /// 旧口径要求「国内两座港城」（终点只能在国内），全图配对后终点在国外，本国一座港城就够 ——
        /// 否则大量只有一座沿海城的国家永远派不出海商（与「贸易线会很多」的目标相反）。
        /// </summary>
        private static bool HasAnySeaPort(Kingdom pKingdom)
        {
            var cities = pKingdom != null ? pKingdom.cities : null;
            int n = cities != null ? cities.Count : 0;
            for (int i = 0; i < n; i++)
            {
                if (!UsableCity(cities[i])) continue;
                if (IsSeaPort(cities[i])) return true;
            }
            return false;
        }

        /// <summary>
        /// 发货（陆路 / 海路共用）：算时长与货量、登记 Trip、算一次折线、打一条「虚拟发货」日志。
        /// **库存不足（特产库存为 0 或 /2 后不足 1）就不发货**，不登记 Trip。
        /// 去重：陆路走 _dispatchedPairs + InFlight；海路走 _seaPairs + SeaInFlight。
        /// 时长：陆路 clamp(距离/8, 3, 12)；海路 clamp(距离/12, 6, 30)。
        /// 折线：陆路 A*；海路水面 A*（陆地是障碍，海路同样要绕）。
        /// </summary>
        private static bool Dispatch(Kingdom pSeller, City pFrom, City pTo, int pYear, bool pSea)
        {
            if (!UsableCity(pFrom) || !UsableCity(pTo)) return false;

            long a = CityId(pFrom);
            long b = CityId(pTo);
            if (a == 0L || b == 0L || a == b) return false;

            if (pSea)
            {
                // 海运端点必须是港城（陆路城市不能凭空下水）
                if (!IsSeaPort(pFrom) || !IsSeaPort(pTo)) return false;
                if (_seaPairs.Contains(PairKey(a, b))) return false;   // 本年同一对港城只发一趟海路
                if (SeaInFlight(a, b)) return false;                   // 跨年残留在途的同样去重
            }
            else
            {
                if (_dispatchedPairs.Contains(PairKey(a, b))) return false;   // 本年同一对只发一次
                if (InFlight(a, b)) return false;                             // 跨年残留的在途同样去重
            }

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

            // 【2026-12-02】时长 = 距离 ÷ 速度：同一条速度下，路越长时间越久（不再是固定几秒）。
            var speedCfg = UnrestConfig.Instance;
            float speed = pSea
                ? (speedCfg != null && speedCfg.SeaCaravanSpeed > 0.1f ? speedCfg.SeaCaravanSpeed : DefaultSeaSpeed)
                : (speedCfg != null && speedCfg.CaravanSpeed > 0.1f ? speedCfg.CaravanSpeed : DefaultLandSpeed);
            float dur;
            if (pSea)
            {
                dur = dist / speed;
                if (dur < SeaMinDurationSec) dur = SeaMinDurationSec;
                else if (dur > SeaMaxDurationSec) dur = SeaMaxDurationSec;
            }
            else
            {
                dur = dist / speed;
                if (dur < MinDurationSec) dur = MinDurationSec;
                else if (dur > MaxDurationSec) dur = MaxDurationSec;
            }

            Trip trip = new Trip
            {
                FromCityId = a,
                ToCityId = b,
                Sea = pSea,
                DepartedAt = NowWorld(),         // 世界秒：与游戏倍速绑定（5 速比 1 速快 5 倍）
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
            if (pSea) _seaPairs.Add(PairKey(a, b));
            else _dispatchedPairs.Add(PairKey(a, b));

            // 【2026-12-07 · 全图贸易】本轮统计（收尾一行汇总，见 FlushRoundStats）
            _statDispatched++;
            try
            {
                var destKingdom = pTo != null ? pTo.kingdom : null;
                if (destKingdom != null && pSeller != null && !ReferenceEquals(destKingdom, pSeller))
                {
                    long kid = destKingdom.data != null ? destKingdom.data.id : 0L;
                    if (kid != 0L) _statForeign.Add(kid);      // 「跨 M 国」= 本轮吃进的外国目的地国数
                }
            }
            catch (Exception) { }

            // 每 Trip 只算一次折线（失败也不影响结算，只是不画）
            if (pSea) BuildSeaRoute(trip);
            else BuildRoute(trip);

            try
            {
                RuntimeLog.Log("[商贸] " + (pSea ? "海路发货 " : "虚拟发货 ")
                    + NameOf(pFrom) + "→" + NameOf(pTo)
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
                float now = NowWorld();         // 世界秒：倍速越高走得越快（用户要求「速度与游戏内速度绑定」）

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

                        // 【2026-12-02 · 方案 A】货款先由**到达城城库**付，城库不够由**到达城的王国国库**补。
                        // 实测 74% 的到站「款=0」，因为大多数城的城库是 0 —— 结果出发城白送货、目的地白拿，
                        // 等于所有贸易收益单向补贴给目的地。买家本质上是那个王国，所以国库该兜。
                        long remain = want;
                        int cityGold = 0;
                        try { cityGold = CityTreasury.Get(to); } catch (Exception) { }
                        if (cityGold > 0L && remain > 0L)
                        {
                            long takeCity = remain < cityGold ? remain : cityGold;
                            long got = LedgerTransfer.Transfer(LedgerKind.City, to, LedgerKind.City, from,
                                                               takeCity, FlowKind.Trade, "caravan_virtual");
                            paid += got;
                            remain -= got;
                        }
                        if (remain > 0L)
                        {
                            var buyerKingdom = to.kingdom;
                            if (buyerKingdom != null && buyerKingdom.data != null)
                            {
                                long got = LedgerTransfer.Transfer(LedgerKind.Kingdom, buyerKingdom, LedgerKind.City, from,
                                                                   remain, FlowKind.Trade, "caravan_virtual_kingdom");
                                paid += got;
                            }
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
            // 海路只能算海路折线：拿陆地 A* 去补海路会把紫色海线画成陆上走线
            if (pTrip.Sea) BuildSeaRoute(pTrip);
            else BuildRoute(pTrip);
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

            if (!AssignRoute(pTrip, simplified)) FailRoute(pTrip);
        }

        /// <summary>
        /// 【C 海运】海路折线：两端各取一个**下水点**（城市地块外圈的可走水格），
        /// 再跑 **水面 A***（CaravanPathNE.ComputeSeaAStar，逐格）→ SimplifyWaypoints(2.6, 96)。
        /// 陆地是船的障碍，所以海路也必须寻路 —— 两点直线会跨岛、穿岬角，航迹画到陆地上就是错的。
        /// 只有真的算出 ≥2 点的折线才写进 Trip；算不出来就**不画**（与陆路同策略，
        /// 绝不退化成「出发城 → 目的地」直线）。单帧额度与陆路共用 CaravanPathNE.TryConsumeBudget。
        /// </summary>
        private static void BuildSeaRoute(Trip pTrip)
        {
            if (pTrip.Route != null && pTrip.Route.Count >= 2) return;

            WorldTile startAnchor = FindSeaAnchor(pTrip.FromCity);
            WorldTile endAnchor = FindSeaAnchor(pTrip.ToCity);
            if (startAnchor == null || endAnchor == null) { FailRoute(pTrip); return; }
            if (ReferenceEquals(startAnchor, endAnchor)) { FailRoute(pTrip); return; }   // 同一格下水 ⇒ 不算航线

            if (!CaravanPathNE.TryConsumeBudget()) return;   // 预算耗尽：不算失败、不记次数，下一帧再来

            pTrip.RouteTries++;

            List<Vector3> raw = null;
            try
            {
                CaravanPathNE.LandDiag diag = null;
                raw = CaravanPathNE.ComputeSeaAStar(startAnchor, endAnchor, out diag);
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

            if (!AssignRoute(pTrip, simplified)) FailRoute(pTrip);
        }

        /// <summary>城往水上的下水点（城地块外圈 r≤SeaAnchorRadius 的可走水格；否则看码头建筑落点）。</summary>
        private static WorldTile FindSeaAnchor(City pCity)
        {
            WorldTile t = TileOf(pCity);
            if (t == null) return null;

            WorldTile anchor = null;
            try { anchor = CaravanPathNE.FindWaterTileNear(t, SeaAnchorRadius); } catch (Exception) { }
            if (anchor != null) return anchor;

            try
            {
                List<Building> docks;
                if (pCity.buildings_dict_type.TryGetValue("type_docks", out docks) && docks != null)
                {
                    for (int i = 0; i < docks.Count; i++)
                    {
                        var b = docks[i];
                        if (b != null && CaravanPathNE.IsWalkableWaterTile(b.current_tile)) return b.current_tile;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// 把折线写进 Trip 并**一次算好分段长度**（位置插值不再每帧开方）。
        /// 陆路与海路共用，保证 PointOnRoute 的插值口径只有一套。
        /// </summary>
        private static bool AssignRoute(Trip pTrip, List<Vector3> pPoints)
        {
            if (pTrip == null || pPoints == null || pPoints.Count < 2) return false;

            int n = pPoints.Count;
            float[] seg = new float[n - 1];
            float total = 0f;
            for (int i = 0; i < n - 1; i++)
            {
                float d = 0f;
                try { d = Toolbox.Dist(pPoints[i].x, pPoints[i].y, pPoints[i + 1].x, pPoints[i + 1].y); }
                catch (Exception) { d = 0f; }
                seg[i] = d;
                total += d;
            }

            pTrip.Route = pPoints;
            pTrip.SegLen = seg;
            pTrip.TotalLen = total;
            return true;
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
        /// From = 折线上按进度插值出来的当前位置（只给标记用），To = 折线终点，Sea 取 Trip.Sea（陆/海两种颜色）。
        /// </summary>
        internal static void CollectRoutes(List<MerchantUnits.Route> into)
        {
            if (into == null) return;
            into.Clear();
            float now = NowWorld();         // 世界秒：倍速越高走得越快（用户要求「速度与游戏内速度绑定」）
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

        /// <summary>这一趟是不是海路（面板按它选「跟商船 / 跟商队」文案）。下标口径与 Count/CollectRoutes 相同。</summary>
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
            _statOpen = false;          // 【2026-12-07】换局：上一轮的统计窗直接丢弃，不跨局补日志
            _statDispatched = 0;
            _statEnemySkips = 0;
            _statSampleFails = 0;
            _statForeign.Clear();
            _announcedAllMap = false;   // 新地图重新打一次「已启用」
            _lastRound = -1;      // 【2026-12-02】换局后重新从"当前半年度"起算
            _counterYear = -1;
            _roundTimer = 0f;
            _pumpTimer = 0f;
            _lastNow = 0f;
            ArrivalsThisYear = 0;
            LostThisYear = 0;
            try
            {
                _landQueue.Clear();   // 错峰队列必须跟着在途一起清，否则旧世界的国家引用会被下一帧派出去
                _seaQueue.Clear();
                _seaPairs.Clear();
                _seaPortCache.Clear();
            }
            catch (Exception) { }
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
            // 【2026-12-07 · 全图贸易】>= 2 放宽到 >= 1：旧口径要求本国凑得出「两座城」才排队，
            // 全图配对后终点在国外，一座城也派得出去；否则小国永远没有商队（与「贸易线会很多」相反）。
            try { return !pKingdom.isRekt() && pKingdom.cities != null && pKingdom.cities.Count >= 1; }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 【2026-12-07 · 全图贸易】敌对判据：原版 <c>Kingdom.isEnemy(Kingdom)</c>
        /// （decomp/base/Kingdom.cs:387，public）。**注意它对 null 返回 true**（Kingdom.cs:389-392），
        /// 所以两边都先判空再用；同一个国家返回 false（不作对，同国兜底才成立）。
        /// </summary>
        private static bool IsEnemyPair(Kingdom a, Kingdom b)
        {
            if (a == null || b == null) return false;
            try { return a.isEnemy(b); } catch (Exception) { return false; }
        }

        /// <summary>
        /// 【2026-12-07 · 全图贸易】这一对城在本类航线里是否还空着：
        /// 陆路 = <see cref="_dispatchedPairs"/> + <see cref="InFlight"/>；海路 = <see cref="_seaPairs"/> + <see cref="SeaInFlight"/>。
        /// 键用 <see cref="PairKey"/> ⇒ 同向/反向算同一对（任务要求「同一年同一对城双向只派一趟」）。
        /// </summary>
        private static bool PairFree(bool pSea, long a, long b)
        {
            if (a == 0L || b == 0L || a == b) return false;
            long key = PairKey(a, b);
            if (pSea) return !_seaPairs.Contains(key) && !SeaInFlight(a, b);
            return !_dispatchedPairs.Contains(key) && !InFlight(a, b);
        }

        /// <summary>终点采样用的 xorshift32（确定性；不碰 UnityEngine.Random 的全局随机流）。</summary>
        private static uint NextSample()
        {
            uint x = _sampleSeed;
            if (x == 0u) x = 0x9E3779B9u;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _sampleSeed = x;
            return x;
        }

        /// <summary>
        /// 【2026-12-07 · 全图贸易】本轮收尾：一行汇总，便于实机核对全图贸易是否真的跑起来了。
        /// 只在「派发队列排空」或「下一轮开始时」打一次（<see cref="_statOpen"/> 闸住），不会每帧刷屏。
        /// </summary>
        private static void FlushRoundStats()
        {
            if (!_statOpen) return;
            _statOpen = false;
            try
            {
                RuntimeLog.Log("[商队] 全图贸易：本轮派发 " + _statDispatched
                    + " 条（跨 " + _statForeign.Count + " 国，敌对跳过 " + _statEnemySkips + " 次"
                    + (_statSampleFails > 0 ? "，采样落空 " + _statSampleFails + " 次" : "") + "）");
            }
            catch (Exception) { }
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

        /// <summary>按「陆 / 海」分口径数在途（LandActive / SeaActive 的唯一实现，避免两处各写一遍）。</summary>
        private static int CountOf(bool pSea)
        {
            int n = 0;
            for (int i = 0; i < _trips.Count; i++)
            {
                Trip t = _trips[i];
                if (t != null && t.Sea == pSea) n++;
            }
            return n;
        }

        /// <summary>同一对城是否已有一趟**海路**在途（双向都算）。陆路去重仍是 <see cref="InFlight"/>。</summary>
        private static bool SeaInFlight(long a, long b)
        {
            if (a == 0L || b == 0L) return false;
            for (int i = 0; i < _trips.Count; i++)
            {
                Trip t = _trips[i];
                if (t == null || !t.Sea) continue;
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

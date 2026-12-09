using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core.Treasury
{
    /// <summary>
    /// 【R0 · 年度入口】经济重构自己的年度结算入口。
    ///
    /// 与既有 `AnnualPipeline` 的关系（R0 刻意不并线）：
    ///   · `AnnualPipeline` 挂在 CE 自己的年份驱动器（EconomyTickRunner.Update → 后台采集 → 分帧阶段机）上；
    ///   · 本入口挂在**原版年度钩子** `MapBox.updateObjectAge` 的 postfix 上（`MapStats.updateWorldTime`
    ///     年号变化时调用，每年恰好一次）；
    ///   · R0 保持两条年度路径**并行且互不干扰**；是否并入 `AnnualPipeline` 新阶段由 R1 定稿。
    ///
    /// R0 只做三件事，且**不改任何数值**（只读镜像承诺）：
    ///   1. 门槛：总开关 / 世界就绪 / ≥1 城市；
    ///   2. 逐王国读金库余额并汇总（只读，复用静态快照，零分配）；
    ///   3. verbose 时打一行只读快照日志，然后推进 MoneyFlow 的年界。
    ///
    /// 【R1 起】本入口多了一步**受门槛保护的写入**：调用 <see cref="TreasuryEngine.Settle"/>
    /// 做年度金库结算（进贡 / 城主工资 / 国王内帑）。它排在年界滚动之前，且两个开关任一关闭时
    /// `Settle` 第一行就返回 —— 所以"开关关 = 纯原版"的镜像承诺依然成立。
    /// </summary>
    internal static class AnnualEconomy
    {
        /// <summary>
        /// 【幂等年戳】最近一次**真正执行过结算**的游戏年。
        /// 用途不是诊断 —— 是防止"一年结算两遍"：本模块有**两条**年度触发链
        /// （① 原版年界 <c>MapBox.updateObjectAge</c> → postfix → <see cref="OnYear"/>；
        /// ② CE 管线 <c>EconRework</c> 阶段 → <see cref="RunYear"/>），
        /// 只要有一条活着就该结算一次、且**至多**一次 —— 重复结算会让城主工资被扣两遍、
        /// 让 MoneyFlow 的年度流水被提前清空。
        /// </summary>
        internal static int LastYear { get; private set; }

        /// <summary>【P8】由 <see cref="Core.AnnualPipeline"/> 在 EconRework 阶段置位：本次 RunYear 只跑到
        /// 阶段组入口（BeginYear），12 个 NewSystems 阶段由管线逐帧推进，年尾由 <see cref="RunYearFinish"/> 收口。
        /// 年界钩子（<see cref="OnYear"/>）路径恒为 false ⇒ 一帧跑完，与改动前逐字一致。</summary>
        internal static bool SliceStagesForPipeline;

        /// <summary>本年是否还欠一段年尾（遗产日志收口 + MoneyFlow 年界）；幂等收口的唯一凭据。</summary>
        private static bool _tailPending;

        /// <summary>本次结算的游戏年（RunYearPrologue 落，RunYear 主体用）。</summary>
        private static int _runningYear;

        /// <summary>
        /// 年度入口（由 <see cref="Patches.PatchAnnualEconomy"/> 的 postfix 调用）。
        /// **第一行必须是总开关门槛** —— 总开关关闭时本方法立刻返回，
        /// 新路径一步都不进入（镜像门禁 Test-EconMirror 对这一点做源码断言）。
        /// </summary>
        internal static void OnYear()
        {
            if (!UnrestConfig.Instance.EconReworkEnabled) return;

            try
            {
                RunYear("年界钩子");
            }
            catch (System.Exception e)
            {
                // 绝不炸游戏：任何异常只记日志（总纲硬规则）
                Debug.LogWarning("[经济] 年度结算异常: " + e);
            }
        }

        /// <summary>
        /// 年度主体。**带总开关门槛 + 幂等年戳**，所以无论从哪条触发链进来都安全：
        ///   · 门槛：任何调用方忘了门控也不会破坏镜像承诺（<see cref="OnYear"/> 与
        ///     <c>AnnualPipeline.EconRework</c> 阶段各还有一道，三层保险）；
        ///   · 年戳：同一年第二次进来直接返回 —— 这就是"两条触发链并存但一年只结算一次"的实现。
        ///
        /// 【为什么保留两条触发链】2026-10-12 曾判断"年界 postfix 不执行"，事后查明那次实机
        /// 是在**镜像态**（总开关关闭）下跑的，观察到的正是设计中的"关闭＝静默"；年界 postfix
        /// 有 31 个年度快照的实测记录，管线阶段也有 16 阶段 × 276 次的实测记录 —— 两条都活着。
        /// 与其猜哪条会失效，不如让它们都保留：任一条活着即结算，年戳保证不会重复。
        /// 触发者标签只进 verbose 日志，用来在实机里看清是**谁**在干活。
        /// </summary>
        internal static void RunYear(string pTrigger)
        {
            if (!RunYearPrologue(pTrigger)) return;   // 门槛 + 年戳 + 前置段（控制力→…→军队命名）

            // 【接缝】新系统年度入口（AI税率 / 贪污 / 稳定度 / 贸易政策·战 / 商队）
            // 位置契约：本年度一切钱流已结算完、MoneyFlow.OnYearBoundary() 之前 ⇒ 模块本年的流水仍算本年。
            // 严禁新增 AnnualStage（Test-StagedPipeline 用正则冻结了枚举顺序）。
            // 【P8】管线驱动时只开组（BeginYear），12 个阶段由 AnnualPipeline 逐帧推进；
            //   年尾（遗产日志 + MoneyFlow 年界）延后到 RunYearFinish。年界钩子路径照旧一帧跑完。
            long subNewSys = PerfCounters.BeginSub();
            _tailPending = true;   // 从这一刻起"本年欠一段年尾"：Finish 或 Abort 收，且只收一次
            try
            {
                if (SliceStagesForPipeline) Core.NewSystems.AnnualDispatcher.BeginYear(_runningYear);
                else Core.NewSystems.AnnualDispatcher.RunYear(_runningYear);
            }
            catch (System.Exception) { }
            PerfCounters.EndSub("NewSystems", subNewSys);

            // 阶段组还没跑完 ⇒ 尾段由管线（AnnualPipeline）在组完成时接上；否则当场收尾。
            if (SliceStagesForPipeline && Core.NewSystems.AnnualDispatcher.GroupActive) return;
            RunYearFinish();
        }

        /// <summary>
        /// 年尾收口：遗产日志聚合 + MoneyFlow 年界滚动（**顺序与改动前逐字一致**）。
        ///
        /// **幂等**：只有 RunYear 真的"欠着"年尾时才执行一次 —— 管线在阶段组跑完后调用，
        /// <c>AnnualPipeline.Abort()</c>（世界卸载 / 年份回退两条路径都走它）也补一次，重复调用只读一个布尔。
        /// 于是"SeaTrade / CityBond 经 LedgerTransfer 记的流水必须在同一年、下一次 RunYear 之前被年界清掉"
        /// 这条硬约束在切片路径上依然成立。
        /// </summary>
        internal static void RunYearFinish()
        {
            if (!_tailPending) return;
            if (Core.NewSystems.AnnualDispatcher.GroupActive) return;   // 阶段组没跑完 ⇒ 年界不许先清（等管线收口）
            _tailPending = false;

            // 【W3-B①】遗产日志年度收口：一条聚合行替代"每死一人一行"。
            // 位置：本年度一切钱流已结算完、年界滚动之前（计数只在本年内累加，滚动后归零语义一致）。
            // 只做"取计数 + 最多一次 Debug.Log"，开关走 log_worldlog；关掉时零字符串分配。
            try { Core.InheritanceEngine.FlushAnnualEstateLog(); }
            catch (System.Exception) { /* 日志收口失败绝不影响年度结算 */ }

            // 【2026-12-10 · 帝盒账本回灌】位置契约：本年度一切钱流已结算完、MoneyFlow 年界**之前**
            //（年界一滚，本年流水就没了，喂账也就没料可喂）。只写帝盒的分类账，不动它的钱、
            // 不碰它的结算逻辑；帝盒缺席 / 开关关闭 / 反射失败时自动降级成一行日志。
            try { EconomyMod.Core.Compat.EmpirecraftLedgerFeed.FeedYear(_runningYear); }
            catch (System.Exception) { /* 回灌失败绝不影响年度结算与年界滚动 */ }

            MoneyFlow.OnYearBoundary();
        }

        /// <summary>
        /// 年度前置段（门槛 + 年戳 + 控制力 / 阶层 / 市价 / 金库结算 / 内阁 / 国家市场 / 军队命名）。
        /// 返回 false = 本年不该跑（开关关 / 世界未就绪 / 年戳已用）；true = 阶段块该跑。
        /// </summary>
        private static bool RunYearPrologue(string pTrigger)
        {
            if (!UnrestConfig.Instance.EconReworkEnabled) return false;

            var world = World.world;
            if (world == null || world.kingdoms == null || world.cities == null) return false;
            if (world.cities.Count < 1) return false;   // 无城市 = 还没成局，不做快照

            // 【P8】阶段组在途 ⇒ 上一年的年度链还没走完：本次跨年触发让位（不落年戳），
            //   等管线把组推完并由 RunYearFinish 收掉年尾后，新一年的结算仍会照常发生。
            if (Core.NewSystems.AnnualDispatcher.GroupActive) return false;

            int year = EconomyMod.EconomyModMain.GetCurrentGameYear();
            // 【幂等】先落年戳再干活：本年是"至多一次"语义 —— 中途异常也不重试，
            // 因为重试可能把已经发出去的工资再发一遍（钱只许转移一次）。
            if (year > 0 && year == LastYear) return false;
            LastYear = year;
            _runningYear = year;

            if (UnrestConfig.Instance.LogToWorldLog)
            {
                Debug.Log("[经济] 年度结算触发 年=" + year + " 触发者=" + pTrigger);
            }

            // 【R2 前置】先算控制力与阶层（每年一次，纯计算 + 写 CityEconomyData），
            // 否则下面的 Settle 会读到 R0 起就存在的 1.0 占位值，进贡打折不会生效。
            // 两个开关任一关闭时各自第一行即返回（镜像承诺不受影响）。
            long subControl = PerfCounters.BeginSub();
            bool controlComputed = Core.Control.ControlEngine.ComputeAll();
            PerfCounters.EndSub("Control", subControl);

            // 【性能】隔年重算：阶层分布变化很慢，N 年一次对玩法无可感差异（N=1 即旧行为）。
            long subEstates = PerfCounters.BeginSub();
            int estatesEvery = UnrestConfig.Instance.EstatesRecomputeYears;
            if (estatesEvery < 1) estatesEvery = 1;
            if (year <= 0 || (year % estatesEvery) == 0) Core.Estates.EstateClassifier.ClassifyAll();
            PerfCounters.EndSub("Estates", subEstates);

            // 【R3】本地市场定价（年度一次，只写 CityEconomyData.LocalPriceFood）：
            //   必须排在 Settle 之前（本年度消费按新价结算），且**只算价不改结算** ——
            //   market_takeover=true 时才由 PatchFoodPayment 的接管前缀按市价收费（镜像期恒 false）。
            // 【性能】隔年重算：市价本就有平滑，N 年一次近似等效（N=1 即旧行为）。
            long subMarket = PerfCounters.BeginSub();
            int marketEvery = UnrestConfig.Instance.MarketRecomputeYears;
            if (marketEvery < 1) marketEvery = 1;
            if (year <= 0 || ((year + marketEvery / 2) % marketEvery) == 0) Core.Market.LocalMarket.ComputeAll();   // 错开半周期：避免与 Estates 同年叠加（锯齿卡顿）
            PerfCounters.EndSub("Market", subMarket);

            // 【R1】年度金库结算：F5 进贡（城库→国库）/ F4 城主工资（城库→城主）/ F6 国王内帑（国库→国王）。
            // 必须排在 MoneyFlow.OnYearBoundary() **之前** —— 内帑基数是"本年国库流入"的流水聚合，
            // 年界一滚动就归零了。两个开关任一关闭时 Settle 第一行即返回（镜像）。
            long subTreasury = PerfCounters.BeginSub();
            TreasuryEngine.Settle(controlComputed);
            PerfCounters.EndSub("Treasury", subTreasury);

            if (UnrestConfig.Instance.LogToWorldLog)
            {
                int kingdomCount = 0;
                long treasuryTotal = 0L;
                // 复用静态快照缓冲：零分配，且避免"边遍历边被原版改集合"抛异常
                var kingdoms = GameHelpers.KingdomSnapshot();
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null) continue;
                    kingdomCount++;
                    treasuryTotal += KingdomTreasury.Get(k);   // 纯读
                }

                // 玩家可读的一行只读快照（verbose 才打；关闭时零字符串分配）
                Debug.Log("[经济] 年度只读快照 年=" + year
                    + " 王国=" + kingdomCount
                    + " 城市=" + world.cities.Count
                    + " 国库合计=" + treasuryTotal);

                // 【R1】本年流动汇总：六条流动逐项可见 —— 税(F3) / 消费(F7,F8) / 遗产(F13)
                // / 进贡(F5) / 工资(F4) / 内帑(F6)。这是"实机 verbose 流动日志"的验收证据行。
                long subFlow = PerfCounters.BeginSub();
                var flow = MoneyFlow.AggregateWorld();
                PerfCounters.EndSub("MoneyFlowAggregate", subFlow);
                Debug.Log("[经济] 本年流动 条数=" + flow.EntryCount
                    + " 税=" + flow.TaxIn
                    + " 消费=" + flow.ConsumptionOut
                    + " 遗产=" + flow.InheritanceIn
                    + " 进贡=" + flow.TributeIn
                    + " 工资=" + flow.SalaryOut
                    + " 内帑=" + flow.PrivyPurseOut);

                // 【R2】控制力分布的 verbose 证据行在 ControlEngine.ComputeAll() 里打（计算完当场打，
                // 那是"真算过"的证据）。此处**刻意不重复打** —— 2026-10-12 实机里曾一年出现两行一模一样的
                // `[经济] 控制力 年=…`（一行来自 ControlEngine、一行来自本快照块），既刷屏又容易让人误判成
                // "年度跑了两次"。诊断行只留一份。
            }

            // 【R5.x 民怨衰减】每个王国压力每年自然回落（专营令等加的压在别的阶段加）
            long subPressure = PerfCounters.BeginSub();
            try { Core.Cabinet.CabinetPressure.DecayAll(); }
            catch (System.Exception) { }
            PerfCounters.EndSub("CabinetPressure", subPressure);

            // 【R5.0 只读镜像】内阁经济线：专营可改道额 · 执行度 · 民怨。
            // 本阶段**一个钱都不动**（只算 + 只在 verbose 打行）。
            // 受总开关门控（本方法第一行已返回）⇒ 关掉 ≡ 纯原版。
            long subCabinet = PerfCounters.BeginSub();
            try
            {
                Core.Cabinet.CabinetEconomy.MirrorAll(UnrestConfig.Instance.LogToWorldLog);
            }
            catch (System.Exception) { /* 镜像失败绝不影响年度结算 */ }
            PerfCounters.EndSub("CabinetMirror", subCabinet);

            // 年界滚动放在最后：本年度聚合已经读完，旧流水到此作废（有界缓存语义）
            // 【R4】国家市场：特产城际流通与城市金库结算。位置：TreasuryEngine.Settle 之后（金库基数已定）、
            // MoneyFlow.OnYearBoundary() 之前（本年流水才计入本年界）。受 specialty_enabled 门控 ⇒ 关掉 ≡ 纯原版。
            if (UnrestConfig.Instance.SpecialtyEnabled)
            {
                long subTrade = PerfCounters.BeginSub();
                Core.Market.NationalMarket.RunYear(year);
                PerfCounters.EndSub("NationalTrade", subTrade);
                PerfCounters.AddCount("specialty.trades", Core.Market.NationalMarket.LastYearTrades);
                PerfCounters.NotePeak("specialty.volume", (int)System.Math.Min(int.MaxValue, Core.Market.NationalMarket.LastYearVolume));
            }
            // 【2026-10-18】军队编号与命名（"第 N 军 · 长安军"）：每年重算一次编号并幂等改名。
            // 受 EconReworkEnabled && NationPlayEnabled 门控 ⇒ 关掉国家经营时一个写调用都不做。
            long subArmy = PerfCounters.BeginSub();
            try { PerfCounters.AddCount("army.renamed", Core.Military.ArmyRegistry.RunYear()); }
            catch (System.Exception) { /* 军队命名失败绝不影响年度结算 */ }
            PerfCounters.EndSub("ArmyNaming", subArmy);

            // 阶段块（12 个 NewSystems 阶段）与年尾在 RunYear / RunYearFinish（P8）：前置段到此交回。
            return true;
        }

        /// <summary>世界卸载 / 新地图 / 热重载：清空本模块的年度状态。</summary>
        internal static void Reset()
        {
            LastYear = 0;
            _runningYear = 0;
            _tailPending = false;   // 世界已失效：年尾义务由同帧的 Abort / 下一行 MoneyFlow.Clear() 兜住，不再延后
            MoneyFlow.Clear();
            Data.CityEconomy.Clear();
            // 【名牌 GDP】城市 GDP 登记表随世界一起清（城市扩展表已被上一行整体换掉，
            // 若不清登记表，下一局同 id 的新城会被误当成"已写过"而漏清旧数字）
            NameplateGdp.CityGdpLedgerCleared();
            // 【R2】两个引擎的年度缓存也要清（否则新世界沿用旧世界的年号缓存会跳过首年计算）
            Core.Control.ControlEngine.Reset();
            Core.Estates.EstateClassifier.Reset();
            // 【2026-10-18】军队编号缓存随世界一起清（军队对象本身由原版回收）
            Core.Military.ArmyRegistry.ClearWorldReferences();
            Core.Patches.PatchArmyLabel.ClearWorldReferences();   // 【2026-10-26】军队标签缓存随世界清
        }
    }
}

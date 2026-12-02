using System.Collections.Generic;
using System.Diagnostics;
using EconomyMod.Core.Compat;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 年度收尾分帧状态机（计划任务 7）：
    /// 后台周期统计消费后启动，评估/效果按帧预算推进，全部阶段完成才写快照/刷 UI。
    /// 帧预算 FrameBudgetMs（默认 4ms/帧）；整个收尾窗口 CycleWindowMs（默认 2000ms），
    /// 超窗口先延窗至 5000ms 硬上限，仍超时按 消费→银行→其他 削减（税收永不削减）。
    /// </summary>
    /// <summary>
    /// 年度收尾阶段序列。<b>成员之间不得插入任何注释</b> —— <c>Test-StagedPipeline</c> 与
    /// <c>Test-DecisionEvents</c> 用单一正则锁定阶段顺序（如
    /// <c>enum AnnualStage {[^}]*Events, EconRework, Snapshot, Done</c>），
    /// 成员之间的文本（含行注释与块注释）都会打断该连续匹配。
    ///
    /// 【架构变更 · 2026-10-12】新增 <c>EconRework</c>：R0/R1/R2 的年度路径
    /// （控制力 → 阶层 → 金库结算 → 只读镜像 → MoneyFlow 年界滚动）原挂在 Harmony postfix
    /// <c>PatchAnnualEconomy</c> 上，实机验证该 postfix 在 0.51 + NML 现场编译下
    /// **装上了但不执行**，导致 [经济] 日志 0 行、R0/R1/R2 年度路径整体静默失效。
    /// 现改挂本管线 —— 由 <c>EconomyTickRunner.Update → FinishCycle()</c> 驱动，
    /// 是实机已验证可跑的年度链。
    ///
    /// 位置契约：必须在 <c>Snapshot</c> 之前，否则 MoneyFlow 年界滚动会先于金库结算发生，
    /// 内帑基数（国库本年流入）被清零，F6 内帑永远算出 0。
    /// </summary>
    public enum AnnualStage
    {
        WealthTax,
        CycleModulator,
        Unrest,
        Policy,
        KingdomMonitor,
        SocialCrisis,
        Population,
        Spending,
        EraEvaluate,
        EraTick,
        Disaster,
        Banking,
        Bank,
        Nation,
        Events,
        EconRework,
        Snapshot,
        Done,
    }

    /// <summary>年度收尾管线：帧预算驱动的阶段状态机。</summary>
    public static class AnnualPipeline
    {
        private const long HardWindowMs = 5000L; // 窗口延窗硬上限（先延窗 ≤5s，再削减）

        private static AnnualStage _cursor = AnnualStage.Done;
        private static int _year;
        private static long _windowStartTicks;
        private static bool _windowExtended;
        private static bool _reduced;

        /// <summary>收尾是否在途（还有阶段未完成）。</summary>
        public static bool IsSettling => _cursor != AnnualStage.Done;

        /// <summary>
        /// 启动年度收尾：后台统计已消费（TryConsume 成功），从富豪税阶段开始分帧推进。
        /// </summary>
        public static void Start(int year)
        {
            _year = year;
            _cursor = AnnualStage.WealthTax;
            _windowStartTicks = Stopwatch.GetTimestamp();
            _windowExtended = false;
            _reduced = false;
            GameHelpers.InvalidateKingdomSnapshot();
            PerfDiagnostics.BeginYear(year);
            PerfCounters.BeginYear(year);
        }

        /// <summary>
        /// 中止在途收尾（世界失效/年份回退）：清空状态，避免旧世界数据污染下一周期。
        /// </summary>
        public static void Abort()
        {
            _cursor = AnnualStage.Done;
            _year = 0;
            _windowStartTicks = 0L;
            _windowExtended = false;
            _reduced = false;
            // 【P8】阶段组在途时被中止（世界卸载 / 年份回退两条路径都调本方法）：先丢弃组，
            //   再补一次年尾收口 —— 保证 SeaTrade/CityBond 经 LedgerTransfer 记的流水在同一年、
            //   下一次 RunYear 之前一定被 MoneyFlow 年界清掉。RunYearFinish 幂等：没有欠着年尾时只是一次布尔判断。
            try { NewSystems.AnnualDispatcher.AbortGroup(); } catch (System.Exception) { }
            try { Treasury.AnnualEconomy.RunYearFinish(); } catch (System.Exception) { }
        }

        /// <summary>
        /// 每帧推进一次：先处理窗口超时（延窗→削减），再在帧预算内执行阶段。
            // 【P7·2026-12-02】快照与 UI 已拆成两段：数据在本帧 Snapshot 阶段提交，UI 重建由 EconomyModMain.FlushSnapshotUi
            //   在后续帧逐格推进。本阶段仍保证「所有 NewSystems 阶段完成后才进 Snapshot」。
        /// </summary>
        public static void Tick()
        {
            if (_cursor == AnnualStage.Done) return;

            var cfg = UnrestConfig.Instance;
            long totalMs = ElapsedMs(_windowStartTicks);
            // 超窗口先延窗（≤5000ms 硬上限）；仍超时按 消费→银行→其他 削减，税收永不削减
            if (totalMs > cfg.CycleWindowMs && !_windowExtended)
            {
                _windowExtended = true;
                UnityEngine.Debug.LogWarning($"[ClassicalEconomics] 年度收尾超过窗口 {cfg.CycleWindowMs}ms，已延窗至 {HardWindowMs}ms 硬上限");
            }
            if (totalMs > HardWindowMs && !_reduced)
            {
                _reduced = true;
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 年度收尾超过硬上限，按 消费→银行→其他 削减（税收永不削减）");
            }

            long frameStart = Stopwatch.GetTimestamp();
            int budgetMs = cfg.FrameBudgetMs > 0 ? cfg.FrameBudgetMs : 1;
            // 【W4.6 · 2026-10-18】**取消 Snapshot 的帧预算豁免**：所有阶段一律受 budgetMs 约束。
            //   原先 Snapshot 被豁免（`_cursor != AnnualStage.Snapshot && ...`），导致"收尾帧"可以远超预算
            //   （实测 Snapshot 单阶段 ~2.9ms，叠在前面阶段之后整帧可能 >4ms）。
            //   代价是必须补一条**活性保底**：预算在一帧内耗尽时至少推进一个阶段，
            //   否则光标不动、年度收尾永远完不成（表现为年度卡住 / 快照与 UI 永不刷新）。
            //   做法：用 ranAny 记录本帧是否已推进过阶段 —— 第一个阶段无条件跑，之后才看预算。
            bool ranAny = false;
            while (_cursor != AnnualStage.Done)
            {
                if (ranAny && ElapsedMs(frameStart) >= budgetMs)
                    break; // 帧预算耗尽，剩余阶段下一帧继续
                long stageStart = PerfCounters.IsEnabled ? Stopwatch.GetTimestamp() : 0L;
                PerfCounters.NoteContext(PerfCounters.IsEnabled ? "stage:" + _cursor : null);
                PerfDiagnostics.BeginStage();
                long traceStart = FrameStallProbe.Begin();
                bool stay = false;   // 【P8】本阶段是否"停在原地"（EconRework 阶段组未完成时不前进）
                try { stay = RunStage(_cursor); }
                finally
                {
                    if (traceStart != 0)
                        FrameStallProbe.Section(_cursor.ToString(),
                            (Stopwatch.GetTimestamp() - traceStart) * 1000d / Stopwatch.Frequency);
                }
                PerfDiagnostics.EndStage(PerfDiagnostics.IsEnabled ? _cursor.ToString() : null);
                PerfCounters.EndStage(stageStart, budgetMs);
                PerfCounters.NoteContext("idle");   // 观测修正：阶段结束后复位，避免慢帧被算到上一阶段头上
                ranAny = true;   // 【W4.6】本帧已推进过阶段 ⇒ 活性保证
                if (!stay) _cursor = (AnnualStage)((int)_cursor + 1);   // 【P8】阶段组未完成 ⇒ 停在本阶段，下一帧/本帧下一轮继续
            }
            if (_cursor == AnnualStage.Done)
            {
                PerfDiagnostics.EndYear();
                PerfCounters.EndYear();
            }
        }

        /// <summary>
        /// 【兼容模式 P1-a】要跳过的年度阶段 = **纯写钱/纯造钱**的干预机制。
        /// 纪律：本清单**只许放"我们的经济干预"**，不许放事件层/扮演层阶段。
        /// （Events / Nation / Unrest / Policy / SocialCrisis / KingdomMonitor / Era* / Snapshot /
        ///   Population / CycleModulator 属于后续批次，见 docs/设计-兼容模式-只留事件与扮演.md §2）
        /// 门禁 tools/Test-CompatMode.ps1 逐条断言：列出的必须在这里，没列的必须不在。
        /// </summary>
        private static bool SkipInCompat(AnnualStage stage)
        {
            switch (stage)
            {
                case AnnualStage.WealthTax:
                case AnnualStage.Spending:
                case AnnualStage.Disaster:
                case AnnualStage.Banking:
                case AnnualStage.Bank:
                case AnnualStage.CycleModulator:   // 周期（注币/蒸发/情绪）—— 不许我们造周期
                case AnnualStage.Population:       // 人口产出 —— 归第三方
                case AnnualStage.EconRework:
                    return true;
                default:
                    return false;
            }
        }

        private static readonly HashSet<AnnualStage> _compatSkipLogged = new HashSet<AnnualStage>();

        /// <summary>每个阶段只在日志里报一次（避免每年刷屏）。</summary>
        private static void LogCompatSkip(AnnualStage stage)
        {
            try
            {
                if (!_compatSkipLogged.Add(stage)) return;
                UnityEngine.Debug.Log("[ClassicalEconomics] 兼容模式：跳过年度阶段 " + stage + "（我们的经济干预让位给第三方）");
            }
            catch (System.Exception) { }
        }
        private static bool RunStage(AnnualStage stage)
        {
            // 【兼容模式 P1-a · 2026-10-22】与「帝盒/外交大修/近代战争」共存时让位：
            //   这些阶段是**纯写钱/纯造钱**的干预机制（富豪税、消费批次、灾害蒸发、银行、商业税、金库结算）。
            //   用户口径：「除玩家手段外，会干涉经济周期运转的我们的机制全部禁用」。
            //   ⚠️ 只在 CompatMode.Active 时跳过；未开启兼容时**一行都不变**（P0 起就由门禁锁死这条）。
            if (CompatMode.Active && SkipInCompat(stage))
            {
                LogCompatSkip(stage);
                return false;   // 早退即可：Tick 在 RunStage 之后按返回值推进 _cursor，顺序契约不变
            }
            switch (stage)
            {
                case AnnualStage.WealthTax:
                    // 年度富豪税（依赖本周期全球人均，须在统计消费后）
                    DataCollector.ApplyWealthTax();
                    break;
                case AnnualStage.CycleModulator:
                    EconomyCycleModulator.Evaluate();
                    break;
                case AnnualStage.Unrest:
                    UnrestEngine.Evaluate();
                    break;
                case AnnualStage.Policy:
                    PolicyEngine.Evaluate(); // 高基尼王国尝试贫富调节政策（失败则统治者退位/死亡）
                    break;
                case AnnualStage.KingdomMonitor:
                    KingdomMonitorEngine.Evaluate(); // 王位继承监测（新王即位事件）
                    break;
                case AnnualStage.SocialCrisis:
                    SocialCrisisEngine.Evaluate();
                    break;
                case AnnualStage.Population:
                    PopulationEngine.Evaluate();
                    break;
                case AnnualStage.Spending:
                    if (!_reduced) SpendingEngine.RunOncePerYear(); // 超预算兜底削减：先砍消费
                    break;
                case AnnualStage.EraEvaluate:
                    // 时代事件：先自动评估触发（含花钱触发的状态），再同步国民特质与到期移除
                    EraEngine.Evaluate();
                    break;
                case AnnualStage.EraTick:
                    EraEngine.Tick(_year);
                    break;
                case AnnualStage.Disaster:
                    // 灾害经济冲击：检测城市人口骤降，施加财富蒸发（火山矿产加成）
                    DisasterEngine.Evaluate();
                    break;
                // 【W3-A 2026-11-12】Banking / Bank 两个阶段随银行系统整体删除（用户：「银行完全删掉」）。
                //   AnnualStage 里仍保留这两个枚举值（Test-StagedPipeline 逐字冻结阶段顺序，删值会红），
                //   但 RunStage 不再处理它们 —— 落到 default 分支即无操作，游标照常推进。
                case AnnualStage.Nation:
                    // 中央银行家：金库税负 + 持续政策 + 政绩记录回填（财政路径，不参与削减）
                    NationEngine.RunAnnual(_year);
                    // 【W3-A 2026-11-12】法典（LawEngine.RunAnnual）随法典系统整体删除。
                    // 富国强兵：经济优势→国民战斗加成（小国打大国；档位变化才遍历国民）
                    NationPowerEngine.Evaluate();
                    break;
                case AnnualStage.Events:
                    // 抉择事件：到期结算 + 条件抽签（O(K×E)，无分配；弹窗延后到快照尾）
                    DecisionEvents.EvaluateYear(_year);
                    break;
                case AnnualStage.EconRework:
                    // 【P8 · 2026-12-02】原来是"一帧跑完 12 个 NewSystems 阶段"，现在改成
                    //   首次进入只开组、之后每帧推进一个阶段（详见 RunEconReworkStage）。
                    return RunEconReworkStage();
                case AnnualStage.Snapshot:
                    // 全部经济阶段完成后才写快照/刷 UI（唯一完成钩子）
                    EconomyMod.EconomyModMain.WriteCycleSnapshot(_year);
                    break;
            }
            return false;   // 除 EconRework 外，所有阶段都是"跑完即前进"
        }

        /// <summary>
        /// 【P8 · 2026-12-02】EconRework = NewSystems 阶段组（12 个，Order 60→200）。
        ///
        /// 改动前：本阶段调 <c>AnnualEconomy.RunYear</c> → <c>AnnualDispatcher</c> → <c>AnnualStages.RunAll</c>，
        /// 12 个阶段在同一帧里一次跑完，完全绕过 4ms 帧预算。
        /// 改动后：首次进入只开组（BeginYear），之后每帧推进一个阶段，阶段之间回到 Tick 的 while
        /// 循环顶部重新检查预算 —— 12 个阶段与其它阶段共用同一个 FrameBudgetMs。
        /// 全部完成才收年尾（遗产日志 + MoneyFlow 年界）并允许游标前进到 Snapshot（DataCollector 依赖该顺序）。
        ///
        /// 顺序/门控/逐阶段异常隔离逐字未变：仍然只由 AnnualStages 的 Order 排序与 RunAll 同款 try/catch 决定。
        /// 返回 true = 本帧停在本阶段（阶段组未完成）。
        /// </summary>
        private static bool RunEconReworkStage()
        {
            if (NewSystems.AnnualDispatcher.GroupActive)
            {
                if (NewSystems.AnnualDispatcher.StepGroup()) return true;   // 组未完成 ⇒ 游标不前进
                FinishStageGroupYear();                                          // 组完成 ⇒ 收年尾，允许进 Snapshot
                return false;
            }

            // 首次进入：切片模式下 RunYear 只跑到阶段组入口（BeginYear），尾段留给 FinishStageGroupYear。
            Core.Treasury.AnnualEconomy.SliceStagesForPipeline = true;
            try
            {
                if (UnrestConfig.Instance.EconReworkEnabled)
                    Treasury.AnnualEconomy.RunYear("管线阶段");
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[经济] 年度结算异常: " + e);
            }
            finally
            {
                Core.Treasury.AnnualEconomy.SliceStagesForPipeline = false;
            }

            // 组已开 ⇒ 本帧停住；否则照旧前进（兼容模式 / 无城市 / 年戳已被年界钩子用掉）。
            return NewSystems.AnnualDispatcher.GroupActive;
        }

        /// <summary>阶段组全部完成后的年尾（遗产日志 + MoneyFlow 年界），语义与 RunYear 尾段逐字一致。</summary>
        private static void FinishStageGroupYear()
        {
            try { Treasury.AnnualEconomy.RunYearFinish(); }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("[经济] 年度结算异常: " + e); }
        }

        private static long ElapsedMs(long startTicks)
        {
            return (Stopwatch.GetTimestamp() - startTicks) * 1000L / Stopwatch.Frequency;
        }
    }
}

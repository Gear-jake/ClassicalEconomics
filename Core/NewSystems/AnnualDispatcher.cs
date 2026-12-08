using EconomyMod.Core.Treasury;

namespace EconomyMod.Core.NewSystems
{
    /// <summary>
    /// 【Wave5 · 接缝冻结】新系统的年度调度器 —— **五条线共用的唯一挂载点**（照 HANDOFF-接缝冻结 §3②）。
    ///
    /// 为什么需要它：<c>AnnualStage</c> 的顺序被门禁正则锁死（<c>Test-StagedPipeline</c>），
    /// 新增阶段要让 Lead 复核并改锚点；而本轮要同时开五条线，如果每条线都去改管线，
    /// 五个人会在同一个枚举上打架。做法：**借一条现成的年度路径**（<c>AnnualEconomy.RunYear</c>，
    /// 由原版年界 postfix 与 <c>EconRework</c> 阶段两条触发链驱动、已有幂等年戳），
    /// 在它内部挂一处 <see cref="RunYear"/>，六个模块由本类按**固定顺序**逐个调度。
    ///
    /// 三条纪律（本类替五条线兜住）：
    ///   1. **不用新增 AnnualStage**：位置在 <c>MoneyFlow.OnYearBoundary()</c> 之前 ——
    ///      模块本年的流水仍算本年；
    ///   2. **逐模块 try/catch**：任一模块抛异常只让**它自己**本年失效，
    ///      绝不连坐其它模块、绝不让年度结算失败；
    ///   3. **每个模块自己门控**：模块开关缺省值与空壳都不产生任何行为（接缝期零行为变化）。
    ///
    /// 【P8 · 2026-12-02】两种执行粒度，语义逐字一致、只有"什么时候跑"不同：
    ///   · <see cref="RunYear"/> —— 一帧跑完（年界钩子 <c>AnnualEconomy.OnYear</c> 等非管线调用方走这条）；
    ///   · <see cref="BeginYear"/> + <see cref="StepGroup"/> —— 管线驱动，一次跑一个阶段，
    ///     由 <c>AnnualPipeline</c> 的 4ms 帧预算逐帧推进（顺序仍只由 Order 决定：60→200）。
    ///
    /// 顺序契约（依赖关系决定，**不许随意调整**）：
    ///   TaxAi（税率决策） → CorruptionEngine（在税流上截留） → StabilityEngine（读税负与贪腐的压力）
    ///   → TradePolicy（关税/禁运，纯查询 + 可选年度钩子） → TradeWar（敌意累积/宣战理由） → Caravan（商队生成）
    ///
    /// 五条线 ↔ 六个空壳：
    ///   线 P0 = <see cref="Core.Estates.TaxAi"/> ｜ 线 P2a = <see cref="Core.Cabinet.CorruptionEngine"/>
    ///   线 P2b = <see cref="Core.Unrest.StabilityEngine"/> ｜ 线 P3 = <see cref="Core.Trade.TradePolicy"/> + <see cref="Core.Trade.TradeWar"/>
    ///   线 P4 = <see cref="Core.Military.Caravan"/>
    /// </summary>
    internal static class AnnualDispatcher
    {
        /// <summary>最近一次真正调度过的游戏年（0 = 还没跑过）。</summary>
        internal static int LastYear { get; private set; }

        /// <summary>最近一次调度里**处于开启态**的模块数（诊断：判断年度链是否活着）。</summary>
        internal static int LastEnabledModules { get; private set; }

        /// <summary>本局累计调度次数。</summary>
        internal static int Runs { get; private set; }

        /// <summary>在途阶段组所属的游戏年（0 = 没有在途组）。</summary>
        private static int _groupYear;

        /// <summary>阶段组是否在途（管线据此停在 EconRework，全部阶段完成才允许进 Snapshot）。</summary>
        internal static bool GroupActive { get { return _groupYear != 0 && AnnualStages.GroupActive; } }

        /// <summary>年度入口（由 <see cref="Treasury.AnnualEconomy.RunYear"/> 调用）。任何情况下都不抛异常。</summary>
        internal static void RunYear(int year)
        {
            try
            {
                RunYearOneShot(year);
            }
            catch (System.Exception)
            {
                // 新系统绝不许把年度结算带下去（与 AnnualEconomy 同一条纪律）
            }
        }

        /// <summary>
        /// 【P8】管线切片入口：只做门槛 / 年戳 / LedgerTransfer 归零 / 登记表 + 开组。
        /// 12 个阶段不在这里跑 —— 由 <see cref="StepGroup"/> 每次推进一个，共享管线的帧预算。
        /// </summary>
        internal static void BeginYear(int year)
        {
            try
            {
                if (!Prepare(year)) return;
                _groupYear = year;
                AnnualStages.BeginGroup(new YearContext { Year = year, StartedMs = 0L });
            }
            catch (System.Exception)
            {
                AbortGroup();
            }
        }

        /// <summary>
        /// 【P8】推进一个阶段；返回 true = 还有剩余阶段（管线必须继续停在本阶段）。
        /// 组内最后一个阶段跑完时**当场收口**：健康行 / 失败行 / 计数与一帧跑完路径逐字一致。
        /// </summary>
        internal static bool StepGroup()
        {
            try
            {
                if (_groupYear == 0 || !AnnualStages.GroupActive) return false;
                long sub = PerfCounters.BeginSub();
                bool remaining = AnnualStages.StepGroup();
                PerfCounters.EndSub("NewSystems", sub);
                if (remaining) return true;
                FinishGroup();
                return false;
            }
            catch (System.Exception)
            {
                // 收口本身失败也绝不许把管线带下去（阶段异常已在 AnnualStages 里隔离）
                FinishGroup();
                return false;
            }
        }

        /// <summary>丢弃在途阶段组（世界失效 / 年份回退 / 换局）；年尾由 AnnualEconomy 收口。</summary>
        internal static void AbortGroup()
        {
            AnnualStages.AbortGroup();
            _groupYear = 0;
        }

        /// <summary>一帧跑完（原语义，逐字保留）：门槛 + 年戳 + 归零 + 全阶段 + 收口。</summary>
        private static void RunYearOneShot(int year)
        {
            if (!Prepare(year)) return;

            long sub = PerfCounters.BeginSub();

            var ctx = new YearContext { Year = year, StartedMs = 0L };
            int enabledCount;
            int failedStages = AnnualStages.RunAll(ctx, out enabledCount);

            Report(failedStages);
            PerfCounters.EndSub("NewSystems", sub);
            PerfCounters.AddCount("newsystems.modules", enabledCount);
            NoteYear(year, enabledCount);
        }

        /// <summary>组内最后一个阶段已完成：关组、打与一帧跑完路径同格式的日志、记年戳。</summary>
        private static void FinishGroup()
        {
            if (_groupYear == 0) return;
            int year = _groupYear;
            _groupYear = 0;

            int enabledCount;
            int failedStages = AnnualStages.EndGroup(out enabledCount);
            AnnualStages.LogFailures(failedStages);   // 与 RunAll 同一行文本、同一顺序
            Report(failedStages);
            PerfCounters.AddCount("newsystems.modules", enabledCount);
            NoteYear(year, enabledCount);
        }

        private static bool Prepare(int year)
        {
            if (!Models.UnrestConfig.Instance.EconReworkEnabled) return false;

            var world = World.world;
            if (world == null || world.kingdoms == null) return false;
            if (world.kingdoms.Count < 1) return false;   // 还没成局
            if (year == LastYear) return false;           // 第二道幂等（第一道在 AnnualEconomy 的年戳）
            if (_groupYear != 0) return false;            // 组已在途：同一年不许两条链并行

            // 本年是"经 LedgerTransfer 过账"的计量起点
            LedgerTransfer.ResetAnnual();

            // 【架构⑥】阶段改成显式登记表：顺序由 Order 表达，逐阶段计时与异常隔离在 AnnualStages 里
            AnnualStageTable.EnsureRegistered();
            return true;
        }

        private static void Report(int failedStages)
        {
            try { RuntimeLog.Debug("[年度阶段] " + AnnualStages.HealthLine()); } catch (System.Exception) { }
            if (failedStages > 0) { try { RuntimeLog.Warn("[年度阶段] 失败 " + failedStages + " 个"); } catch (System.Exception) { } }
        }

        private static void NoteYear(int year, int enabled)
        {
            LastYear = year;
            LastEnabledModules = enabled;
            Runs++;
        }

        /// <summary>
        /// 每帧轻量轮询（目前只有商队用）。**必须内含早退**：模块关着时开销 = 一次布尔判断。
        /// 由 EconomyModMain 的每帧 tick 末尾调用（try/catch 兜住，Update 里不许抛）。
        /// </summary>
        internal static void Poll()
        {
            try
            {
                if (Military.Caravan.Enabled) Military.Caravan.Poll();
            }
            catch (System.Exception)
            {
            }
        }

        /// <summary>换局 / 新地图 / 热重载：清空调度器与六个模块的年度状态。</summary>
        internal static void Reset()
        {
            // 【2026-12-05 审查·M-5】换局把兼容层里所有“粘住上一局”的静态状态清掉。
            try { Core.Compat.WfHud.ResetState(); } catch (System.Exception) { }
            try { Core.Patches.PatchTaxFlow.ResetCounters(); } catch (System.Exception) { }
            try { Core.Map.CityBorderMap.ResetCounters(); } catch (System.Exception) { }

            AbortGroup();
            LastYear = 0;
            LastEnabledModules = 0;
            Runs = 0;
            LedgerTransfer.ResetAnnual();
            // 【2026-11-26】科技线已移除。
            Estates.TaxAi.Reset();
            Cabinet.CorruptionEngine.Reset();
            Unrest.StabilityEngine.Reset();
            Trade.TradePolicy.Reset();
            Trade.TradeWar.Reset();
            Military.Caravan.Reset();
        }
    }
}

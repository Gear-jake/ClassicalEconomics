using System;
using System.Collections.Generic;

namespace EconomyMod.Core.NewSystems
{
    /// <summary>本年共享上下文（架构⑥）：阶段之间只通过它传值，不再靠静态字段互相偷看。</summary>
    internal sealed class YearContext
    {
        internal int Year;
        internal long StartedMs;
    }

    /// <summary>
    /// 年度阶段 interface。Order 决定执行顺序（小的先跑）；
    /// Enabled 是门控（模块关掉时整段跳过，不进入 Run）。
    /// </summary>
    internal interface IAnnualStage
    {
        string Id { get; }
        int Order { get; }
        bool Enabled { get; }
        void Run(YearContext ctx);
    }

    /// <summary>
    /// 阶段表：登记 + 按 Order 执行 + 逐阶段计时/异常隔离 + 一行健康摘要。
    /// 新模块只要 new 一个实现并 Register，不再改 AnnualDispatcher 的主流程。
    /// </summary>
    internal static class AnnualStages
    {
        private sealed class Entry
        {
            internal IAnnualStage Stage;
            internal bool Ran;
            internal bool Failed;
            internal long ElapsedMs;
        }

        private static readonly List<Entry> _entries = new List<Entry>(16);
        private static bool _sorted;

        internal static void Register(IAnnualStage stage)
        {
            if (stage == null) return;
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].Stage.Id == stage.Id) return;
            _entries.Add(new Entry { Stage = stage });
            _sorted = false;
        }

        private static void EnsureSorted()
        {
            if (_sorted) return;
            _entries.Sort((a, b) => a.Stage.Order.CompareTo(b.Stage.Order));
            _sorted = true;
        }

        internal static int RunAll(YearContext ctx, out int enabledCount)
        {
            EnsureSorted();
            _groupActive = false;   // 一帧跑完路径接管本年：丢弃任何残留组状态（同年两条链不会并行）
            enabledCount = 0;
            int failed = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                bool on = false;
                try { on = e.Stage.Enabled; } catch (Exception) { on = false; }
                if (!on) { e.Ran = false; continue; }
                enabledCount++;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    e.Stage.Run(ctx);
                    e.Ran = true;
                    e.Failed = false;
                }
                catch (Exception) { e.Failed = true; failed++; }
                sw.Stop();
                e.ElapsedMs = sw.ElapsedMilliseconds;
            }
            LogFailures(failed);
            return failed;
        }

        /// <summary>失败清单只打一行（与切片路径共用同一行文本 —— 两种执行粒度不许漂移出两种日志）。</summary>
        internal static void LogFailures(int failed)
        {
            if (failed <= 0) return;
            var bad = new List<string>(4);
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].Failed && bad.Count < 5) bad.Add(_entries[i].Stage.Id);
            try { RuntimeLog.Error("[年度阶段] " + failed + " 个阶段抛异常：" + string.Join(",", bad.ToArray())); } catch (Exception) { }
        }

        // ===== 【P8 · 2026-12-02】跨帧阶段组 =====
        //   登记表、Order 排序、Enabled 门控、逐阶段 try/catch 全部沿用上面同一份实现，
        //   区别只有"执行粒度"：RunAll 一帧跑完，本组一次跑一个阶段，由 AnnualPipeline 按帧预算推进。
        //   顺序契约不变：仍然只由 Order 决定（60→200），不重排、不合并、不拆阶段内部逻辑。
        private static int _groupCursor;
        private static bool _groupActive;
        private static YearContext _groupCtx;
        private static int _groupEnabled;
        private static int _groupFailed;

        /// <summary>阶段组是否在途（在途时管线必须停在 EconRework，不许提前进 Snapshot）。</summary>
        internal static bool GroupActive { get { return _groupActive; } }

        /// <summary>开跑本年阶段组：只置状态，不执行任何阶段。</summary>
        internal static void BeginGroup(YearContext ctx)
        {
            EnsureSorted();
            _groupCtx = ctx;
            _groupCursor = 0;
            _groupEnabled = 0;
            _groupFailed = 0;
            _groupActive = true;
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                e.Ran = false;
                e.Failed = false;
                e.ElapsedMs = 0L;
            }
        }

        /// <summary>
        /// 推进**一个**阶段（关掉的模块顺手跳过，不占帧、不占预算）；返回 true = 还有剩余阶段。
        /// 逐阶段语义与 <see cref="RunAll"/> 逐字一致：Enabled 抛异常按关闭处理，
        /// Run 抛异常只记 Failed 并继续（绝不连坐其它阶段、绝不把年度带下去）。
        /// </summary>
        internal static bool StepGroup()
        {
            if (!_groupActive) return false;
            while (_groupCursor < _entries.Count)
            {
                var e = _entries[_groupCursor];
                _groupCursor++;
                bool on = false;
                try { on = e.Stage.Enabled; } catch (Exception) { on = false; }
                if (!on) { e.Ran = false; continue; }
                _groupEnabled++;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    e.Stage.Run(_groupCtx);
                    e.Ran = true;
                    e.Failed = false;
                }
                catch (Exception) { e.Failed = true; _groupFailed++; }
                sw.Stop();
                e.ElapsedMs = sw.ElapsedMilliseconds;
                return _groupCursor < _entries.Count;
            }
            _groupActive = false;
            return false;
        }

        /// <summary>收口本年阶段组：关闭并交出（失败数 / 开启数）。</summary>
        internal static int EndGroup(out int enabledCount)
        {
            _groupActive = false;
            enabledCount = _groupEnabled;
            return _groupFailed;
        }

        /// <summary>丢弃在途阶段组（世界失效 / 年份回退 / 换局）：不打日志、不改统计。</summary>
        internal static void AbortGroup()
        {
            _groupActive = false;
            _groupCursor = 0;
            _groupCtx = null;
            _groupEnabled = 0;
            _groupFailed = 0;
        }

        internal static string HealthLine()
        {
            EnsureSorted();
            var parts = new List<string>(_entries.Count);
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                parts.Add(e.Stage.Id + (e.Failed ? "(FAIL)" : e.Ran ? ("(" + e.ElapsedMs + "ms)") : "(-)"));
            }
            return parts.Count == 0 ? "无阶段" : string.Join(" · ", parts.ToArray());
        }

        internal static int Count { get { return _entries.Count; } }
    }
}

using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 波次 0 性能采集台（W0-B）：帧耗时分位数 + 热点计数 + JSON 落盘 + 黄金行为哈希。
    ///
    /// 设计约束（与优化方案的硬约束一致）：
    /// 1. 复用 PerfDiagnostics.IsEnabled 同一个配置开关（perf_diagnostics_enabled），**零新增配置项**；
    /// 2. 关闭时每个入口只做一次布尔判断即返回，零字符串格式化、零分配、零 Stopwatch 读取；
    /// 3. 只用 GC.GetTotalMemory(false) 采样托管内存，从不强制回收，也从不修改回收器设置；
    /// 4. 本文件独立于 PerfDiagnostics.cs，避免破坏 Test-PerfDiagnostics 的三处 mutation 锚点。
    ///
    /// 落盘位置：模组程序集所在目录（WorldBox/Mods/EconomyMod/），文件名 perf-capture.json 与 perf-parity.json。
    /// </summary>
    public static class PerfCounters
    {
        private const int FrameRingCapacity = 1024;
        private const string CaptureFileName = "perf-capture.json";
        private const string ParityFileName = "perf-parity.json";

        private static readonly float[] _frameMs = new float[FrameRingCapacity];
        private static readonly float[] _frameSort = new float[FrameRingCapacity];
        private static readonly StringBuilder _sb = new StringBuilder(2048);

        private static int _frameHead;
        private static int _frameCount;

        /// <summary>【本次新增】模组自身每帧主线程耗时（ms）环形缓冲：直接回答"模组是不是卡顿元凶"。</summary>
        private static readonly float[] _modFrameMs = new float[FrameRingCapacity];
        private static int _modFrameHead;
        private static int _modFrameCount;
        private static double _modFrameTotalMs;
        private static long _modSlow1, _modSlow5, _modSlow16, _modSlow33;   // 超过 1/5/16/33ms 的帧数

        private static long _year;
        private static long _yearStartTicks;
        private static long _yearStartBytes;

        private static long _findEquipTargetCalls;
        private static long _findEquipTargetUnits;
        private static long _fullActorScans;
        private static long _fullActorScanUnits;
        private static long _uiGoCreated;
        private static long _uiGoDestroyed;
        private static long _finishCycleCalls;
        private static long _yearTotalMs;
        private static long _yearTotalBytes;
        private static int _overBudgetStages;
        private static bool _pendingWrite;   // EndYear 已写、待下一年开始时用最终计数覆盖

        /// <summary>是否启用（与 PerfDiagnostics 共用开关，默认关闭）。</summary>
        public static bool IsEnabled => PerfDiagnostics.IsEnabled;

        /// <summary>年度采集开始：清零全部计数器并重置帧环形缓冲。</summary>
        public static void BeginYear(int year)
        {
            if (!IsEnabled) return;
            // 【仪器修复·1】上一年"最终"数据在此刻才写盘：
            // EndYear 之后仍有 FinishCycle/MarkFinishCycle 等自增，原先在 EndYear 写会永远是 0。
            if (_pendingWrite)
            {
                WriteCapture();
                WriteParity();
                _pendingWrite = false;
            }
            _year = year;
            _yearStartTicks = Stopwatch.GetTimestamp();
            _yearStartBytes = GC.GetTotalMemory(false);
            // 【仪器修复·2】帧统计**不再清零**：年度管线常在同一帧内跑完，
            // 清零后紧接着写盘 → FrameCount 恒为 0（实测踩到）。改用环形缓冲，
            // 报告"最近 1024 帧"，这才是看卡顿该看的东西。
            _findEquipTargetCalls = 0L;
            _findEquipTargetUnits = 0L;
            _fullActorScans = 0L;
            _fullActorScanUnits = 0L;
            _uiGoCreated = 0L;
            _uiGoDestroyed = 0L;
            _finishCycleCalls = 0L;
            _overBudgetStages = 0;
            // 【W4·仪器修复】子阶段耗时**必须按年清零**（这个清零点原先漏了）：
            //   `_subMs` 只增不清 ⇒ 报表里的 SubStagesMs 是**整会话累计值**，
            //   实测 `Year=259` 的 "CabinetMirror 55ms / Market 66ms / Spending.Apply 82ms"
            //   其实摊到每年只有 0.2~0.3ms，会把人骗去优化根本不热的地方。
            //   清零点放在 `_pendingWrite` 写盘**之后**：写盘用的正是刚结束那年的数据。
            _subMs.Clear();
        }

        /// <summary>年度采集结束：写入 perf-capture.json 与 perf-parity.json（各一次/年）。</summary>
        public static void EndYear()
        {
            if (!IsEnabled) return;
            _yearTotalMs = ElapsedMs(_yearStartTicks);
            _yearTotalBytes = GC.GetTotalMemory(false) - _yearStartBytes;
            // 【仪器修复·3】这里**只置标志、不写盘**：
            // EndYear 之后 BeginYear 才清零计数器，若在此处写会用"上一年的旧值"。
            // 而若在此处写、又在 BeginYear 写，则 EndYear 这次（读到已清零的 0）会覆盖掉
            // BeginYear 写下的正确值 —— 实测 FinishCycleCalls 恒为 0 就是这么来的。
            // 代价：最后一年要等下一次 BeginYear 才落盘（可接受）。
            _pendingWrite = true;
        }

        /// <summary>每帧采样一次帧耗时（毫秒）。关闭时仅一次布尔判断。</summary>
        public static void SampleFrame(float deltaTime)
        {
            _curGameFrameMs = deltaTime * 1000f;   // 【探针】游戏帧墙钟时间
            if (_curGameFrameMs > 33f) _gameFramesOver33++;
            if (!IsEnabled) return;
            float ms = deltaTime * 1000f;
            _frameMs[_frameHead] = ms;
            _frameHead = (_frameHead + 1) % FrameRingCapacity;
            if (_frameCount < FrameRingCapacity) _frameCount++;
        }

        // 【P2-bis 重帧归因】模组帧 >16ms 时记下"当时在干什么"（阶段名 / 全量扫描 / 空转）。
        private const float SlowCtxMs = 16f;
        private static string _frameCtx = "idle";
        private static readonly System.Collections.Generic.Dictionary<string, int> _slowCtx
            = new System.Collections.Generic.Dictionary<string, int>(16);
        // 【性能 P2-2】GC 证据：慢帧是不是 GC 停顿造成的（ModFrame 是墙钟时间，GC 会算进来）。
        // 【性能·卡顿归属探针】最慢 5 帧：墙钟(游戏帧) / 我们自己算的 / 上下文 / 三重 GC 回收次数
        private const int WorstFrameSlots = 5;
        private static readonly float[] _wfGameMs = new float[WorstFrameSlots];
        private static readonly float[] _wfOurMs = new float[WorstFrameSlots];
        private static readonly string[] _wfCtx = new string[WorstFrameSlots];
        private static readonly int[] _wfG0 = new int[WorstFrameSlots];
        private static readonly int[] _wfG1 = new int[WorstFrameSlots];
        private static readonly int[] _wfG2 = new int[WorstFrameSlots];
        private static readonly int[] _wfStage = new int[WorstFrameSlots];   // >=0 年度阶段序号；-1 未知；-2 DataCollector 全扫；-3 继承全扫；-4 idle
        private static int _lastG0 = -1;
        private static int _lastG1 = -1;
        private static long _framesOver33;
        private static long _gameFramesOver33;
        private static float _curGameFrameMs;
        private static int _lastGc2 = -1;

        /// <summary>采集文件路径（游戏根目录，与既有采集同处）。</summary>
        private static string WorstFramesPath
        {
            get { try { return System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath, "..", "perf-capture.json")); } catch (System.Exception) { return "perf-capture.json"; } }
        }
        private static long _gc2Frames;          // 期间发生 Gen2 回收的帧数
        private static float _gc2FrameMaxMs;     // 这些帧里最慢的一帧
        private static long _noGcSlowFrames;     // 未发生 GC 但仍 >33ms 的帧（那就是真计算）
        private static string _worstCtx = "";
        private static float _worstCtxMs;

        // 【P2-bis 子阶段】把 EconRework 这类"大阶段"内部再切开，定位耗时/分配归属。
        // 加法式：不动 PerfDiagnostics 的既有阶段语义（避免破坏 Test-PerfDiagnostics / Test-StagedPipeline）。
        private static readonly System.Collections.Generic.Dictionary<string, double> _subMs
            = new System.Collections.Generic.Dictionary<string, double>(8);

        // 【P2-bis】事件计数与峰值：用于回答"批量发生"类问题（一次窗口里死多少人）。
        private static readonly System.Collections.Generic.Dictionary<string, long> _counters
            = new System.Collections.Generic.Dictionary<string, long>(8);
        private static readonly System.Collections.Generic.Dictionary<string, long> _peaks
            = new System.Collections.Generic.Dictionary<string, long>(8);

        /// <summary>累加一个事件计数（关闭时零开销）。</summary>
        public static void AddCount(string name, int n)
        {
            if (!IsEnabled || name == null) return;
            long cur; _counters.TryGetValue(name, out cur);
            _counters[name] = cur + n;
        }

        /// <summary>记录一个峰值（如单个窗口内的死亡数）。</summary>
        public static void NotePeak(string name, int n)
        {
            if (!IsEnabled || name == null) return;
            long cur; _peaks.TryGetValue(name, out cur);
            if (n > cur) _peaks[name] = n;
        }

        /// <summary>开始一个子阶段计时；诊断关闭时返回 0（EndSub 见到 0 直接返回）。</summary>
        public static long BeginSub()
        {
            return IsEnabled ? Stopwatch.GetTimestamp() : 0L;
        }

        /// <summary>结束一个子阶段计时并累加。</summary>
        public static void EndSub(string name, long startTicks)
        {
            if (!IsEnabled || startTicks == 0L || name == null) return;
            double ms = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
            double cur; _subMs.TryGetValue(name, out cur);
            _subMs[name] = cur + ms;
        }

        /// <summary>标记当前正在跑的粗粒度工作（阶段名/全量扫描）。关闭时只写一个字段，不分配。</summary>
        public static void NoteContext(string label)
        {
            if (!IsEnabled) return;
            if (label != null) _frameCtx = label;
        }

        /// <summary>采样模组自身一次 Update 的主线程耗时（ms）。关闭时零开销。</summary>
        public static void SampleModFrame(float ms)
        {
            if (!IsEnabled) return;
            _modFrameMs[_modFrameHead] = ms;
            _modFrameHead = (_modFrameHead + 1) % FrameRingCapacity;
            if (_modFrameCount < FrameRingCapacity) _modFrameCount++;
            _modFrameTotalMs += ms;
            if (ms > 1f) _modSlow1++;
            if (ms > 5f) _modSlow5++;
            if (ms > 16f) _modSlow16++;
            if (ms > 33f) _modSlow33++;
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
            if (_lastG0 < 0) { _lastG0 = g0; _lastG1 = g1; }
            if (_curGameFrameMs > 33f) _framesOver33++;
            // 最慢帧明细：墙钟 = 游戏帧，自己 = ms，差额 = 引擎/GC 停顿；三重回收次数用于确认 GC 假说
            for (int wi = 0; wi < WorstFrameSlots; wi++)
            {
                if (_curGameFrameMs <= _wfGameMs[wi]) continue;
                for (int wj = WorstFrameSlots - 1; wj > wi; wj--)
                {
                    _wfGameMs[wj] = _wfGameMs[wj - 1]; _wfOurMs[wj] = _wfOurMs[wj - 1];
                    _wfCtx[wj] = _wfCtx[wj - 1]; _wfG0[wj] = _wfG0[wj - 1];
                    _wfG1[wj] = _wfG1[wj - 1]; _wfG2[wj] = _wfG2[wj - 1];
                }
                _wfGameMs[wi] = _curGameFrameMs; _wfOurMs[wi] = ms;
                _wfCtx[wi] = _frameCtx ?? "";
                _wfG0[wi] = g0 - _lastG0; _wfG1[wi] = g1 - _lastG1; _wfG2[wi] = gc2 - _lastGc2;
                _wfStage[wi] = ContextId();
                break;
            }
            _lastG0 = g0; _lastG1 = g1;
            if (_lastGc2 < 0) _lastGc2 = gc2;
            if (gc2 > _lastGc2)
            {
                _gc2Frames++;
                if (ms > _gc2FrameMaxMs) _gc2FrameMaxMs = ms;
            }
            else if (ms > 33f) _noGcSlowFrames++;
            _lastGc2 = gc2;

            if (ms > SlowCtxMs)
            {
                int n; _slowCtx.TryGetValue(_frameCtx, out n); _slowCtx[_frameCtx] = n + 1;
                if (ms > _worstCtxMs) { _worstCtxMs = ms; _worstCtx = _frameCtx; }
            }
        }

        /// <summary>供外部包装计时用（返回**亚毫秒精度**浮点 ms）。
        /// 整数毫秒会把 <1ms 全部截断成 0，导致 p50/p95 双双为 0、丢掉全部分辨率（实测踩到）。</summary>
        public static float ElapsedMsPrecise(long startTicks)
        {
            return (float)((Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency);
        }

        /// <summary>记录一次装备目标寻址（W2-B 验收：调用次数与累计扫描单位数）。</summary>
        public static void AddFindEquipTarget(int unitsScanned)
        {
            if (!IsEnabled) return;
            _findEquipTargetCalls++;
            _findEquipTargetUnits += unitsScanned;
        }

        /// <summary>记录一次全量 actor 扫描（W2-A 验收：每年应从 6~8 次降到 1 次）。</summary>
        public static void MarkFullActorScan(int units)
        {
            if (!IsEnabled) return;
            _fullActorScans++;
            _fullActorScanUnits += units;
        }

        /// <summary>记录 UI 创建的对象数（W4 验收：应降到 0）。</summary>
        public static void AddUiCreated(int count)
        {
            if (!IsEnabled) return;
            _uiGoCreated += count;
        }

        /// <summary>记录 UI 销毁的对象数（W4 验收：应降到 0）。</summary>
        public static void AddUiDestroyed(int count)
        {
            if (!IsEnabled) return;
            _uiGoDestroyed += count;
        }

        /// <summary>记录年度收尾完成次数（W3-A 验收：必须恰好 1 次/年）。</summary>
        public static void MarkFinishCycle()
        {
            if (!IsEnabled) return;
            _finishCycleCalls++;
        }

        /// <summary>
        /// 阶段结束：阶段耗时超过帧预算时累计（W2-E 验收）。
        /// 由 AnnualPipeline 传入阶段起点与当帧预算，避免在 PerfDiagnostics 内部追加逻辑。
        /// </summary>
        public static void EndStage(long startTicks, int budgetMs)
        {
            if (!IsEnabled) return;
            if (ElapsedMs(startTicks) > budgetMs) _overBudgetStages++;
        }

        // ===== 落盘 =====

        private static void WriteCapture()
        {
            try
            {
                float p50 = 0f, p95 = 0f, max = 0f;
                ComputeFrameStats(out p50, out p95, out max);
                _sb.Length = 0;
                _sb.Append("{\n  \"Schema\": \"perf-capture/1\",\n");
                AppendLong("Year", _year, ",");
                AppendLong("YearTotalMs", _yearTotalMs, ",");
                AppendLong("YearTotalBytes", _yearTotalBytes, ",");
                AppendInt("OverBudgetStages", _overBudgetStages, ",");
                AppendLong("FrameCount", _frameCount, ",");
                AppendFloat("FrameP50Ms", p50, ",");
                AppendFloat("FrameP95Ms", p95, ",");
                AppendFloat("FrameMaxMs", max, ",");
                float mp50 = 0f, mp95 = 0f, mmax = 0f;
                ComputeModFrameStats(out mp50, out mp95, out mmax);
                AppendFloat("ModFrameP50Ms", mp50, ",");
                AppendFloat("ModFrameP95Ms", mp95, ",");
                AppendFloat("ModFrameMaxMs", mmax, ",");
                AppendFloat("ModFrameAvgMs", _modFrameCount > 0 ? (float)(_modFrameTotalMs / _modFrameCount) : 0f, ",");
                AppendLong("ModFrameSamples", _modFrameCount, ",");
                AppendLong("ModSlow1", _modSlow1, ",");
                AppendLong("ModSlow5", _modSlow5, ",");
                AppendLong("ModSlow16", _modSlow16, ",");
                AppendLong("ModSlow33", _modSlow33, ",");
                AppendLong("FindEquipTargetCalls", _findEquipTargetCalls, ",");
                AppendLong("FindEquipTargetUnits", _findEquipTargetUnits, ",");
                AppendLong("FullActorScans", _fullActorScans, ",");
                AppendLong("FullActorScanUnits", _fullActorScanUnits, ",");
                AppendLong("UiGoCreated", _uiGoCreated, ",");
                AppendLong("UiGoDestroyed", _uiGoDestroyed, ",");
                AppendLong("FinishCycleCalls", _finishCycleCalls, ",");
                AppendLong("FramesOver33", _framesOver33, ",");
                AppendVolume();
                AppendLong("GameFramesOver33", _gameFramesOver33, ",");
                for (int wi = 0; wi < WorstFrameSlots; wi++)
                {
                    string sfx = (wi + 1).ToString();
                    AppendFloat("Worst" + sfx + "GameMs", _wfGameMs[wi], ",");
                    AppendFloat("Worst" + sfx + "OurMs", _wfOurMs[wi], ",");
                    AppendFloat("Worst" + sfx + "StallMs", _wfGameMs[wi] - _wfOurMs[wi], ",");
                    AppendLong("Worst" + sfx + "GC0", _wfG0[wi], ",");
                    AppendLong("Worst" + sfx + "GC1", _wfG1[wi], ",");
                    AppendLong("Worst" + sfx + "GC2", _wfG2[wi], ",");
                    AppendLong("Worst" + sfx + "Stage", _wfStage[wi], ",");
                }
                AppendLong("Gc2Frames", _gc2Frames, ",");
                AppendFloat("Gc2FrameMaxMs", _gc2FrameMaxMs, ",");
                AppendLong("NoGcSlowFrames33", _noGcSlowFrames, ",");
                AppendCounters();
                AppendSubStages();
                AppendSlowContexts();
                AppendStages();
                _sb.Append("\n}\n");
                Write(OutputPath(CaptureFileName), _sb.ToString());
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[PerfCounters] capture write failed: " + e.Message);
            }
        }

        /// <summary>【P2-bis】事件计数与峰值。</summary>
        /// <summary>
        /// 【探针·体量与 GC 模式】用**已核实**的入口统计世界体量，并用反射探测 Unity 增量 GC：
        /// - 单位：World.world.units.units_only_alive（DataCollector 同款）
        /// - 城市：World.world.cities.list（LocalMarket 同款）
        /// - 王国：GameHelpers.KingdomSnapshot()（ControlEngine 同款）
        /// - GC：UnityEngine.Scripting.GarbageCollector.isIncremental / GCMode（反射；类型缺失则报 -1）
        /// 目的：把"2GB 托管堆到底是谁的"从定性变定量，并判定能否用增量回收把整代停顿摊到多帧。
        /// </summary>
        /// <summary>【探针】把当前上下文折成一个整数身份（零分配、零字符串比较开销按前缀判定）：
        /// >=0 年度阶段序号（stage:N）；-2 DataCollector 全扫；-3 继承全扫；-4 idle；-1 其他/未知。</summary>
        private static int ContextId()
        {
            var c = _frameCtx;
            if (string.IsNullOrEmpty(c)) return -1;
            if (c.Length > 6 && c[0] == 's' && c[1] == 't' && c[2] == 'a' && c[3] == 'g' && c[4] == 'e' && c[5] == ':')
            {
                int v = 0, i = 6;
                for (; i < c.Length; i++)
                {
                    char ch = c[i];
                    if (ch < '0' || ch > '9') break;
                    v = v * 10 + (ch - '0');
                }
                return i > 6 ? v : -1;
            }
            if (c == "idle") return -4;
            if (c.Length > 8 && c[0] == 'f') return c.Length > 20 ? -3 : -2;   // fullscan:Inheritance / fullscan:DataCollector
            return -1;
        }
        private static void AppendVolume()
        {
            long units = -1, cities = -1, kingdoms = -1;
            try
            {
                var w = World.world;
                if (w != null)
                {
                    if (w.units != null && w.units.units_only_alive != null) units = w.units.units_only_alive.Count;
                    if (w.cities != null && w.cities.list != null) cities = w.cities.list.Count;
                }
                var ks = GameHelpers.KingdomSnapshot();
                if (ks != null) kingdoms = ks.Count;
            }
            catch (System.Exception) { }

            long managedMb = -1, incremental = -1, gcMode = -1, incrementalNs = -1;
            try { managedMb = GC.GetTotalMemory(false) / (1024 * 1024); } catch (System.Exception) { }
            try
            {
                var t = System.Type.GetType("UnityEngine.Scripting.GarbageCollector, UnityEngine.CoreModule");
                if (t != null)
                {
                    var pi = t.GetProperty("isIncremental", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (pi != null) incremental = ((bool)pi.GetValue(null, null)) ? 1 : 0;
                    var pm = t.GetProperty("GCMode", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (pm != null) gcMode = System.Convert.ToInt64(pm.GetValue(null, null));
                    var pn = t.GetProperty("incrementalTimeSliceNanoseconds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (pn != null) incrementalNs = System.Convert.ToInt64(pn.GetValue(null, null));
                }
            }
            catch (System.Exception) { }

            AppendLong("EntUnits", units, ",");
            AppendLong("EntCities", cities, ",");
            AppendLong("EntKingdoms", kingdoms, ",");
            AppendLong("ManagedHeapMB", managedMb, ",");
            AppendLong("GcIsIncremental", incremental, ",");   // -1=类型缺失 0=否 1=是
            AppendLong("GcMode", gcMode, ",");                 // 0=Disabled? 1=Enabled? 由 UnityEngine 定义
            AppendLong("GcIncrementalSliceNs", incrementalNs, ",");
        }

        private static void AppendCounters()
        {
            _sb.Append("  \"Counters\": {");
            bool f1 = true;
            foreach (var kv in _counters)
            {
                if (!f1) _sb.Append(',');
                f1 = false;
                _sb.Append('"').Append(kv.Key).Append("\": ").Append(kv.Value);
            }
            _sb.Append("},\n  \"Peaks\": {");
            bool f2 = true;
            foreach (var kv in _peaks)
            {
                if (!f2) _sb.Append(',');
                f2 = false;
                _sb.Append('"').Append(kv.Key).Append("\": ").Append(kv.Value);
            }
            _sb.Append("},\n");
        }

        /// <summary>【P2-bis】子阶段累计耗时（毫秒，采集窗口内累加）。</summary>
        private static void AppendSubStages()
        {
            _sb.Append("  \"SubStagesMs\": {");
            bool firstSub = true;
            foreach (var kv in _subMs)
            {
                if (!firstSub) _sb.Append(',');
                firstSub = false;
                _sb.Append('"').Append(kv.Key).Append("\": ")
                   .Append(kv.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            }
            _sb.Append("},\n");
        }

        /// <summary>【P2-bis】重帧上下文分布（模组帧 >16ms 时"当时在干什么"）。</summary>
        private static void AppendSlowContexts()
        {
            _sb.Append("  \"SlowFrameContexts\": {");
            bool firstCtx = true;
            foreach (var kv in _slowCtx)
            {
                if (!firstCtx) _sb.Append(',');
                firstCtx = false;
                _sb.Append('"').Append(kv.Key).Append("\": ").Append(kv.Value);
            }
            _sb.Append("},\n");
            _sb.Append("  \"WorstFrameCtx\": \"").Append(_worstCtx).Append("\",\n");
            _sb.Append("  \"WorstFrameCtxMs\": ").Append(_worstCtxMs.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append(",\n");
        }

        /// <summary>
        /// 黄金行为哈希（W0-C）：固定存档 + 固定配置跑固定年数后，本文件可作为行为等价的判据。
        /// 整数项（金币总量、各类计数）必须逐位相等；浮点项按容差比较。
        /// </summary>
        private static void WriteParity()
        {
            try
            {
                long moneyTotal = 0L;
                long actorCount = 0L;
                long civilizedCount = 0L;
                long traitGolden = 0L, traitRevival = 0L, traitFlourish = 0L, traitCollapse = 0L;
                long traitEdu = 0L, traitWelfare = 0L, traitMil = 0L, traitAusterity = 0L;

                var aliveList = World.world != null && World.world.units != null
                    ? World.world.units.units_only_alive : null;
                if (aliveList != null)
                {
                    foreach (var a in aliveList)
                    {
                        if (a == null || !a.isAlive()) continue;
                        float w;
                        if (!GameHelpers.TryGetWealth(a, out w)) continue;
                        civilizedCount++;
                        moneyTotal += (long)Mathf.RoundToInt(w);
                    }
                    actorCount = aliveList.Count;
                    foreach (var a in aliveList)
                    {
                        if (a == null || !a.isAlive()) continue;
                        if (!GameHelpers.IsCivilizedActor(a)) continue;
                        if (HasTraitSafe(a, EraEngine.ActorTraitGolden)) traitGolden++;
                        if (HasTraitSafe(a, EraEngine.ActorTraitRevival)) traitRevival++;
                        if (HasTraitSafe(a, EraEngine.ActorTraitFlourish)) traitFlourish++;
                        if (HasTraitSafe(a, EraEngine.ActorTraitCollapse)) traitCollapse++;
                        // 【W3-A 2026-11-12】四条法典特质（Edu/Welfare/Mil/Austerity）随法典系统删除。
                    }
                }

                _sb.Length = 0;
                _sb.Append("{\n  \"Schema\": \"perf-parity/1\",\n");
                AppendLong("Year", _year, ",");
                AppendLong("CycleIndex", EconomyEngine.CycleIndex, ",");
                AppendLong("MoneyTotal", moneyTotal, ",");
                AppendLong("ActorCount", actorCount, ",");
                AppendLong("CivilizedCount", civilizedCount, ",");
                AppendLong("TraitGolden", traitGolden, ",");
                AppendLong("TraitRevival", traitRevival, ",");
                AppendLong("TraitFlourish", traitFlourish, ",");
                AppendLong("TraitCollapse", traitCollapse, ",");
                AppendLong("TraitEdu", traitEdu, ",");
                AppendLong("TraitWelfare", traitWelfare, ",");
                AppendLong("TraitMil", traitMil, ",");
                AppendLong("TraitAusterity", traitAusterity, ",");
                AppendFloat("GlobalGDP", EconomyEngine.GlobalGDP, ",");
                AppendFloat("AvgWealth", EconomyEngine.AvgWealth, ",");
                AppendFloat("GiniCoefficient", EconomyEngine.GiniCoefficient, "");
                _sb.Append("\n}\n");
                Write(OutputPath(ParityFileName), _sb.ToString());
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[PerfCounters] parity write failed: " + e.Message);
            }
        }

        private static bool HasTraitSafe(Actor a, string traitId)
        {
            try { return a.hasTrait(traitId); }
            catch (System.Exception) { return false; }
        }

        /// <summary>模组自身每帧耗时分位数（最近 1024 帧）。</summary>
        private static void ComputeModFrameStats(out float p50, out float p95, out float max)
        {
            p50 = 0f; p95 = 0f; max = 0f;
            int n = _modFrameCount;
            if (n <= 0) return;
            for (int i = 0; i < n; i++) _frameSort[i] = _modFrameMs[i];
            Array.Sort(_frameSort, 0, n);
            max = _frameSort[n - 1];
            p50 = _frameSort[Mathf.Clamp((int)(n * 0.50f), 0, n - 1)];
            p95 = _frameSort[Mathf.Clamp((int)(n * 0.95f), 0, n - 1)];
        }

        private static void ComputeFrameStats(out float p50, out float p95, out float max)
        {
            p50 = 0f; p95 = 0f; max = 0f;
            int n = _frameCount;
            if (n <= 0) return;
            for (int i = 0; i < n; i++) _frameSort[i] = _frameMs[i];
            Array.Sort(_frameSort, 0, n);
            max = _frameSort[n - 1];
            p50 = _frameSort[Mathf.Clamp((int)(n * 0.50f), 0, n - 1)];
            p95 = _frameSort[Mathf.Clamp((int)(n * 0.95f), 0, n - 1)];
        }

        /// <summary>
        /// 写入分阶段明细：哪个阶段最慢、累计多少、单次峰值多少。
        /// 原先只写"超预算阶段数"，无法定位优化点；现在一次测试就能看出时间花在哪。
        /// 数据来自 PerfDiagnostics（诊断关闭时为空数组）。
        /// </summary>
        private static void AppendStages()
        {
            var stats = PerfDiagnostics.StageStats;
            _sb.Append("  \"Stages\": [\n");
            bool first = true;
            foreach (var kv in stats)
            {
                if (!first) _sb.Append(",\n");
                first = false;
                long[] s = kv.Value;
                long count = s[2] > 0L ? s[2] : 1L;
                _sb.Append("    { \"Name\": \"").Append(kv.Key).Append("\", \"Count\": ").Append(s[2])
                   .Append(", \"TotalMs\": ").Append(s[0])
                   .Append(", \"AvgMs\": ").Append((s[0] / (double)count).ToString("F3", CultureInfo.InvariantCulture))
                   .Append(", \"MaxMs\": ").Append(s[3])
                   .Append(", \"TotalKB\": ").Append(s[1] / 1024L)
                   .Append(" }");
            }
            _sb.Append("\n  ]\n");
        }

        private static void AppendLong(string key, long value, string suffix)
        {
            _sb.Append("  \"").Append(key).Append("\": ")
               .Append(value.ToString(CultureInfo.InvariantCulture)).Append(suffix).Append('\n');
        }

        private static void AppendInt(string key, int value, string suffix)
        {
            _sb.Append("  \"").Append(key).Append("\": ")
               .Append(value.ToString(CultureInfo.InvariantCulture)).Append(suffix).Append('\n');
        }

        private static void AppendFloat(string key, float value, string suffix)
        {
            _sb.Append("  \"").Append(key).Append("\": ")
               .Append(value.ToString("F4", CultureInfo.InvariantCulture)).Append(suffix).Append('\n');
        }

        private static void Write(string path, string text)
        {
            System.IO.File.WriteAllText(path, text);
            UnityEngine.Debug.LogWarning("[PerfCounters] wrote " + path);
        }

        private static string OutputPath(string fileName)
        {
            string dir = null;
            try
            {
                var asm = typeof(PerfCounters).Assembly;
                if (asm != null && !string.IsNullOrEmpty(asm.Location))
                    dir = System.IO.Path.GetDirectoryName(asm.Location);
            }
            catch (System.Exception) { }
            if (string.IsNullOrEmpty(dir)) dir = ".";
            return System.IO.Path.Combine(dir, fileName);
        }

        private static long ElapsedMs(long startTicks)
        {
            return (Stopwatch.GetTimestamp() - startTicks) * 1000L / Stopwatch.Frequency;
        }
    }
}

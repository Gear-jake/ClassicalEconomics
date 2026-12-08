using System.Diagnostics;
using HarmonyLib;
using System.Globalization;
using UnityEngine;

namespace EconomyMod.Core
{
    // Unity delta describes the previous frame. Keep its own timings, not the current UpdateCore sample.
    internal static class FrameStallProbe
    {
        private static int _frame = -1;
        private static double _runner, _map, _labels, _simulation, _render, _economyAgeHook, _nativeUpdate, _nativeLateUpdate;
        private static long _lastBoundary;
        private static bool _nativeInstalled;

        internal static void InstallNativeProbe()
        {
            if (_nativeInstalled || !PerfSwitches.On("fpslog", false)) return;
            _nativeInstalled = true;
            try
            {
                var harmony = new Harmony("com.classicaleconomics.slow-frame");
                var prefix = new HarmonyMethod(typeof(FrameStallProbe), nameof(NativeBegin));
                var updatePrefix = new HarmonyMethod(typeof(FrameStallProbe), nameof(UpdateBegin));
                foreach (var method in new[] { "Update", "LateUpdate", "calculateVisibleObjects", "updateDynamicSprites", "updateFinish", "checkMainSimulationUpdate", "renderStuff", "updateObjectAge", "updateActors", "updateCities", "updateWorldBehaviours", "updateMetaHistory" })
                {
                    var target = AccessTools.Method(typeof(MapBox), method);
                    if (target == null) continue;
                    string callback;
                    switch (method)
                    {
                        case "Update": callback = nameof(UpdateEnd); break;
                        case "LateUpdate": callback = nameof(LateUpdateEnd); break;
                        case "renderStuff": callback = nameof(RenderEnd); break;
                        case "checkMainSimulationUpdate": callback = nameof(SimulationEnd); break;
                        default: callback = nameof(NativeDetailEnd); break;
                    }
                    var after = new HarmonyMethod(typeof(FrameStallProbe), callback);
                    harmony.Patch(target, method == "Update" ? updatePrefix : prefix, after);
                }
                if (PerfSwitches.On("framecompare", false))
                {
                    if (PerfSwitches.On("looptrace", false)) FrameLoopProbe.Install();
                    if (PerfSwitches.On("scripttrace", false)) FrameScriptProbe.Install();
                    if (PerfSwitches.On("loadbudget_test", false)) LoadFrameBudget.Install(harmony);
                    var startupEnd = new HarmonyMethod(typeof(FrameStallProbe), nameof(StartupEnd));
                    foreach (var target in new[] { AccessTools.Method(typeof(DiscordTracker), "Start"),
                        AccessTools.Method(typeof(InitStuff), "initFirebase"), AccessTools.Method(typeof(ThreadHelper), "Update"),
                        AccessTools.Method(typeof(InitStuff), "initOnlineServices"), AccessTools.Method(typeof(InitStuff), "initRichPresence"),
                        AccessTools.Method(typeof(VersionCheck), "checkVersion"), AccessTools.Method(typeof(VersionCheck), "checkDLLs"),
                        AccessTools.Method(typeof(InitAds), "initAdProviders"),
                        AccessTools.Method(typeof(SmoothLoader), "doActions"),
                        AccessTools.Method(typeof(MapBox), "finishingUpLoading"),
                        AccessTools.Method(typeof(CanvasMain), "setMainUiEnabled") })
                    {
                        if (target != null) harmony.Patch(target, prefix, startupEnd);
                    }
                }
            }
            catch (System.Exception e) { RuntimeLog.Warn("性能·原版探针安装失败：" + e.Message); }
        }

        private static double _updateEntryInterval;
        private static int _updateEntryFrame = -1;
        private static bool _updateStartedLoading;
        private static bool _mapRanLoadingThisFrame;

        private static void UpdateBegin(out long __state)
        {
            __state = Begin();
            if (__state == 0) return;
            int frame = Time.frameCount;
            _updateEntryInterval = _updateEntryFrame == frame - 1 && _lastBoundary != 0
                ? (__state - _lastBoundary) * 1000d / Stopwatch.Frequency : 0;
            _lastBoundary = __state;
            _updateEntryFrame = frame;
            ObserveComparisonInterval(_updateEntryInterval, __state);
            _updateStartedLoading = SmoothLoader.isLoading();
        }

        private static readonly double[] _comparisonMs = new double[8192];
        private static int _comparisonCount;
        private static long _comparisonStart;
        private static object _comparisonWorld;
        private static bool _wasComparable;
        private static FullScreenMode _comparisonMode;
        private static int _comparisonWidth, _comparisonHeight, _comparisonSync, _comparisonCap;
        private static long _comparisonLastSample;

        private static void ObserveComparisonInterval(double ms, long now)
        {
            if (!PerfSwitches.On("framecompare", false) && !_wasComparable) return;
            object world = World.world?.map_stats;
            bool comparable = PerfSwitches.On("framecompare", false) && Application.isFocused &&
                !SmoothLoader.isLoading() && world != null;
            // The measured interval belongs to the preceding Update. Exclude the
            // last loader frame even when it cleared the flag before returning.
            var mode = Screen.fullScreenMode;
            int width = Screen.width, height = Screen.height;
            int sync = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            bool displayChanged = _comparisonMode != mode || _comparisonWidth != width ||
                _comparisonHeight != height || _comparisonSync != sync || _comparisonCap != cap;
            if (!comparable || !_wasComparable || !ReferenceEquals(world, _comparisonWorld) ||
                ms <= 0 || _updateStartedLoading || displayChanged)
            {
                double elapsed = (_comparisonLastSample - _comparisonStart) / (double)Stopwatch.Frequency;
                if (_comparisonCount > 0 && elapsed >= 1)
                    ReportComparisonWindow(elapsed, partial: true);
                _comparisonMode = mode;
                _comparisonWidth = width;
                _comparisonHeight = height;
                _comparisonSync = sync;
                _comparisonCap = cap;
                _comparisonWorld = world;
                _comparisonCount = 0;
                _comparisonStart = now;
                _wasComparable = comparable;
                return;
            }
            if (ms >= 110)
            {
                int previousFrame = Time.frameCount - 1;
                RuntimeLog.Debug(string.Format(CultureInfo.InvariantCulture,
                    "性能·长间隔：帧号={0} 间隔={1:F1}ms 上帧MapUpdate={2:F1}ms",
                    previousFrame, ms, _frame == previousFrame ? _nativeUpdate : -1));
            }
            ObserveUnityTimings();
            _comparisonMs[_comparisonCount++] = ms;
            _comparisonLastSample = now;
            double seconds = (now - _comparisonStart) / (double)Stopwatch.Frequency;
            if (seconds < 30 && _comparisonCount < _comparisonMs.Length) return;

            ReportComparisonWindow(seconds, partial: seconds < 30);
            _comparisonStart = now;
        }

        private static void ReportComparisonWindow(double seconds, bool partial)
        {
            int count = _comparisonCount;
            _comparisonCount = 0;
            System.Array.Sort(_comparisonMs, 0, count);
            int above50 = 0, above110 = 0;
            for (int i = count - 1; i >= 0 && _comparisonMs[i] >= 50; i--)
            {
                above50++;
                if (_comparisonMs[i] >= 110) above110++;
            }
            double p95 = _comparisonMs[Mathf.CeilToInt(count * .95f) - 1];
            double p99 = _comparisonMs[Mathf.CeilToInt(count * .99f) - 1];
            RuntimeLog.Debug(string.Format(CultureInfo.InvariantCulture,
                "性能·帧分布：时长={0:F2}s 样本={1} P95={2:F2}ms P99={3:F2}ms 最大={4:F2}ms >=50ms:{5} >=110ms:{6} 显示={7} {8}×{9} 同步={10} 帧率上限={11}",
                seconds, count, p95, p99, _comparisonMs[count - 1], above50, above110,
                _comparisonMode, _comparisonWidth, _comparisonHeight, _comparisonSync, _comparisonCap) +
                (partial ? " 窗口=部分" : " 窗口=完整"));
            if (_unityTimings != null) RuntimeLog.Debug("性能·Unity计时：本窗口有效样本=" + _timingCount);
            _timingCount = 0;
        }

        private static FrameTiming[] _unityTimings;
        private static bool _timingUnavailable;
        private static ulong _lastTimingTimestamp;
        private static int _timingCount;
        private static int _loggedUnitySpikes;

        private static void ObserveUnityTimings()
        {
            if (_timingUnavailable) return;
            if (_unityTimings == null)
            {
                if (!FrameTimingManager.IsFeatureEnabled())
                {
                    _timingUnavailable = true;
                    RuntimeLog.Warn("性能·Unity计时：当前构建未启用 Frame Timing Stats");
                    return;
                }
                _unityTimings = new FrameTiming[1];
                RuntimeLog.Log("性能·Unity计时：采样已启用，结果延迟返回");
            }
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _unityTimings) == 0) return;
            var timing = _unityTimings[0];
            if (timing.frameStartTimestamp == 0 || timing.frameStartTimestamp <= _lastTimingTimestamp) return;
            _lastTimingTimestamp = timing.frameStartTimestamp;
            _timingCount++;
            if (timing.cpuFrameTime < 50 && timing.gpuFrameTime < 50) return;
            if (_loggedUnitySpikes >= 20) return;
            _loggedUnitySpikes++;
            RuntimeLog.Debug(string.Format(CultureInfo.InvariantCulture,
                "性能·Unity计时：读取帧={0} 时间戳={1} CPU帧={2:F1}ms 主线程={3:F1}ms 渲染线程={4:F1}ms 呈现等待={5:F1}ms GPU={6:F1}ms",
                Time.frameCount, timing.frameStartTimestamp, timing.cpuFrameTime, timing.cpuMainThreadFrameTime,
                timing.cpuRenderThreadFrameTime, timing.cpuMainThreadPresentWaitTime, timing.gpuFrameTime));
        }

        private static void StartupEnd(long __state, System.Reflection.MethodBase __originalMethod)
        {
            if (__state == 0) return;
            double ms = (Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency;
            if (ms < 15) return;
            RuntimeLog.Debug(string.Format(CultureInfo.InvariantCulture,
                "性能·启动回调：帧号={0} 方法={1}.{2} 耗时={3:F1}ms", Time.frameCount,
                __originalMethod.DeclaringType.Name, __originalMethod.Name, ms) +
                (__originalMethod.DeclaringType == typeof(SmoothLoader) ? " 加载步骤=" + SmoothLoader.latest_called_id : ""));
        }

        private static void NativeBegin(out long __state) => __state = Begin();
        private static void SimulationEnd(long __state) => End(__state, 3);
        private static void RenderEnd(long __state) => End(__state, 4);
        private static void UpdateEnd(long __state) => End(__state, 6);
        private static void LateUpdateEnd(long __state) => End(__state, 7);
        private static void NativeDetailEnd(long __state, System.Reflection.MethodBase __originalMethod)
        {
            if (__state != 0) Section(__originalMethod.Name,
                (Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency);
        }
        private static bool _foreground, _loading;
        private static float _nextLog;
        private static int _detailFrame = -1;
        private static readonly string[] _detailNames = new string[2];
        private static readonly double[] _detailMs = new double[2];
        private static int _gc0, _gc1, _gc2;

        internal static void Section(string name, double ms)
        {
            int frame = Time.frameCount;
            int slot = frame & 1;
            if (_detailFrame != frame)
            {
                _detailFrame = frame;
                _detailNames[slot] = null;
                _detailMs[slot] = 0;
            }
            var previous = _detailNames[slot];
            bool collectorAggregate = name == "AnnualCollectSubmit" &&
                previous != null && previous.StartsWith("Collect", System.StringComparison.Ordinal);
            if (previous != null && (name == "AnnualPipeline" || collectorAggregate || ms <= _detailMs[slot])) return;
            _detailNames[slot] = name;
            _detailMs[slot] = ms;
        }
        internal static long Begin() => PerfSwitches.On("fpslog", false) ? Stopwatch.GetTimestamp() : 0;

        internal static void End(long start, int section)
        {
            if (start == 0) return;
            long now = Stopwatch.GetTimestamp();
            double ms = (now - start) * 1000d / Stopwatch.Frequency;
            int frame = Time.frameCount;
            if (_frame != frame)
            {
                float elapsed = Time.unscaledDeltaTime * 1000f;
                double observedInterval = _updateEntryFrame == frame ? _updateEntryInterval : 0;
                int gc0 = System.GC.CollectionCount(0), gc1 = System.GC.CollectionCount(1), gc2 = System.GC.CollectionCount(2);
                int previousSlot = (frame - 1) & 1;
                bool hasDetail = _detailFrame == frame - 1 || _detailFrame == frame;
                if (_frame == frame - 1 && elapsed >= 50f && Time.unscaledTime >= _nextLog)
                {
                    _nextLog = Time.unscaledTime + 2f;
                    RuntimeLog.Debug(string.Format(CultureInfo.InvariantCulture,
                        "性能·低帧：帧={0:F1}ms runner={1:F1}ms 地图={2:F1}ms 铭牌={3:F1}ms 前台={4} 加载={5} 子段={6}:{7:F1}ms GC={8}/{9}/{10} 模拟={11:F1}ms 绘制={12:F1}ms 年界经济={13:F1}ms MapUpdate={14:F1}ms MapLateUpdate={15:F1}ms Map入口间隔={16:F1}ms 帧号={17}",
                        elapsed, _runner, _map, _labels, _foreground, _loading || _mapRanLoadingThisFrame,
                        hasDetail ? _detailNames[previousSlot] ?? "-" : "-", hasDetail ? _detailMs[previousSlot] : 0, gc0 - _gc0, gc1 - _gc1, gc2 - _gc2, _simulation, _render, _economyAgeHook,
                        _nativeUpdate, _nativeLateUpdate, observedInterval, frame - 1));
                }
                _gc0 = gc0; _gc1 = gc1; _gc2 = gc2;
                _detailNames[previousSlot] = null; _detailMs[previousSlot] = 0;
                _frame = frame;
                _runner = _map = _labels = _simulation = _render = _economyAgeHook = _nativeUpdate = _nativeLateUpdate = 0;
                _mapRanLoadingThisFrame = false;
                _foreground = Application.isFocused;
                _loading = SmoothLoader.isLoading();
            }
            if (section == 0) _runner += ms;
            else if (section == 1) _map += ms;
            else if (section == 2) _labels += ms;
            else if (section == 3) _simulation += ms;
            else if (section == 4) _render += ms;
            else if (section == 5) _economyAgeHook += ms;
            else if (section == 6)
            {
                _nativeUpdate += ms;
                _mapRanLoadingThisFrame = _updateEntryFrame == frame && _updateStartedLoading;
            }
            else if (section == 7) _nativeLateUpdate += ms;
        }
    }
}

using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>主线程明细日志门控。年度摘要始终输出。</summary>
    internal static class LogGate
    {
        private const float HighSpeedMultiplier = 5f;
        private static int _frame = -1;
        private static bool _highSpeed;
        private static bool _verbose;
        private static bool _measure;
        private static long _calls;
        private static long _chars;
        private static long _emitted;

        internal static bool HighSpeed
        {
            get { RefreshFrame(); return _highSpeed; }
        }

        internal static bool Verbose
        {
            get { RefreshFrame(); return _verbose; }
        }

        private static void RefreshFrame()
        {
            int frame = Time.frameCount;
            if (_frame == frame) return;
            _frame = frame;
            var speed = Config.time_scale_asset;
            _highSpeed = speed != null && speed.multiplier >= HighSpeedMultiplier;

            bool legacyVerbose = false;
            _measure = false;
            try
            {
                var cfg = Models.UnrestConfig.Instance;
                legacyVerbose = cfg != null && cfg.LogVerbose;
                _measure = cfg != null && cfg.PerfDiagnosticsEnabled;
            }
            catch (System.Exception) { }

            _verbose = PerfSwitches.On("log_verbose", !_highSpeed && legacyVerbose);
        }

        /// <summary>明细日志。调用点已构建字符串，静音只能省掉日志输出。</summary>
        internal static void V(string pMessage)
        {
            RefreshFrame();
            if (_measure)
            {
                _calls++;
                _chars += pMessage == null ? 0 : pMessage.Length;
                if (_verbose) _emitted++;
            }
            if (_verbose) Debug.Log(pMessage);
        }

        /// <summary>年度摘要（常开）。</summary>
        internal static void A(string pMessage)
        {
            Debug.Log(pMessage);
        }

        /// <summary>每个完成年度调用一次。仅性能诊断开启时输出 V() 的年度计量。</summary>
        internal static void OnYear(int year)
        {
            RefreshFrame();
            long calls = _calls;
            long chars = _chars;
            long emitted = _emitted;
            ClearCounts();
            if (_measure)
                Debug.Log($"[LogGate] year={year} vCalls={calls} vChars={chars} emitted={emitted} suppressed={calls - emitted}");
        }

        /// <summary>加载或切换世界时清空帧缓存及未结算计量。</summary>
        internal static void Reset()
        {
            _frame = -1;
            ClearCounts();
        }

        private static void ClearCounts()
        {
            _calls = 0L;
            _chars = 0L;
            _emitted = 0L;
        }
    }
}

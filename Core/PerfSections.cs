using System;
using System.Collections.Generic;

namespace EconomyMod.Core
{
    /// <summary>【2026-11-20】UpdateCore 内分段计时：每 5 秒把最贵的 3 段写进 runtime.log。</summary>
    internal static class PerfSections
    {
        private static readonly Dictionary<string, double> _sum = new Dictionary<string, double>();
        private static readonly Dictionary<string, int> _cnt = new Dictionary<string, int>();
        private static float _at;

        internal static long Begin() => PerfSwitches.On("fpslog", false) ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;

        internal static void End(string name, long started)
        {
            if (started == 0) return;
            double ms = Ms(started);
            FrameStallProbe.Section(name, ms);
            Add(name, ms);
        }

        private static double Ms(long startTicks)
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        internal static void Add(string name, double ms)
        {
            try
            {
                double s; int c;
                _sum.TryGetValue(name, out s); _sum[name] = s + ms;
                _cnt.TryGetValue(name, out c); _cnt[name] = c + 1;
                if (UnityEngine.Time.unscaledTime < _at) return;
                _at = UnityEngine.Time.unscaledTime + 5f;
                // 取最贵三段
                string top = "";
                for (int k = 0; k < 3; k++)
                {
                    string best = null; double bestMs = -1;
                    foreach (var kv in _sum)
                    {
                        int n; _cnt.TryGetValue(kv.Key, out n);
                        double avg = n > 0 ? kv.Value / n : 0;
                        if (avg > bestMs) { bestMs = avg; best = kv.Key; }
                    }
                    if (best == null || bestMs <= 0.005) break;
                    int cnt; _cnt.TryGetValue(best, out cnt);
                    top += best + "=" + bestMs.ToString("F2") + "ms×" + cnt + " ";
                    _sum.Remove(best); _cnt.Remove(best);
                }
                _sum.Clear(); _cnt.Clear();
                if (top.Length > 0) RuntimeLog.Log("性能·分段：" + top);
            }
            catch (Exception) { }
        }
    }
}

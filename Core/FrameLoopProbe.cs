using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.LowLevel;

namespace EconomyMod.Core
{
    internal static class FrameLoopProbe
    {
        private sealed class Boundary { }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentThread();

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);

        private static long CpuTime() =>
            GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user) ? kernel + user : -1;

        internal static void Install()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var phases = loop.subSystemList;
            if (phases == null || phases.Length == 0) return;
            var wrapped = new PlayerLoopSystem[phases.Length];
            var names = new string[phases.Length];
            var ticks = new long[phases.Length];
            var cpuTicks = new long[phases.Length];
            bool measureCpu = Application.platform == RuntimePlatform.WindowsPlayer && CpuTime() >= 0;
            var childNames = new List<string>();
            var childTicks = new List<long>();
            long cycleStart = 0;
            bool comparable = false;
            int previousScriptFrame = -1;
            for (int i = 0; i < phases.Length; i++)
            {
                var phase = phases[i];
                var children = phase.subSystemList;
                // Do not modify a native leaf or replace its callback.
                if (children == null || children.Length == 0) return;
                int slot = i;
                names[i] = phase.type?.Name ?? i.ToString(CultureInfo.InvariantCulture);
                var entries = new List<PlayerLoopSystem>(children.Length * 3 + 2);
                bool detail = names[i] == "Update" || names[i] == "PreLateUpdate" || names[i] == "PostLateUpdate";
                entries.Add(default(PlayerLoopSystem));
                foreach (var child in children)
                {
                    if (!detail) { entries.Add(child); continue; }
                    int childSlot = childNames.Count;
                    childNames.Add(names[i] + "." + (child.type?.Name ?? "Unknown"));
                    childTicks.Add(0);
                    long childStart = 0;
                    entries.Add(new PlayerLoopSystem { type = typeof(Boundary),
                        updateDelegate = () => childStart = Stopwatch.GetTimestamp() });
                    entries.Add(child);
                    entries.Add(new PlayerLoopSystem { type = typeof(Boundary),
                        updateDelegate = () => childTicks[childSlot] += Stopwatch.GetTimestamp() - childStart });
                }
                long start = 0;
                long cpuStart = -1;
                entries[0] = new PlayerLoopSystem { type = typeof(Boundary), updateDelegate = () =>
                {
                    start = Stopwatch.GetTimestamp();
                    if (measureCpu && detail) cpuStart = CpuTime();
                    if (slot != 0) return;
                    double interval = Milliseconds(start - cycleStart);
                    bool ready = Application.isFocused && !SmoothLoader.isLoading() && World.world?.map_stats != null;
                    if (cycleStart != 0 && comparable && ready && interval >= 110)
                    {
                        var parts = new System.Text.StringBuilder();
                        for (int j = 0; j < ticks.Length; j++)
                        {
                            parts.AppendFormat(CultureInfo.InvariantCulture, " {0}={1:F1}ms", names[j], Milliseconds(ticks[j]));
                            if (cpuTicks[j] >= 0)
                                parts.AppendFormat(CultureInfo.InvariantCulture, " {0}CPU={1:F1}ms", names[j], cpuTicks[j] / 10000d);
                        }
                        for (int j = 0; j < childTicks.Count; j++)
                        {
                            double childMs = Milliseconds(childTicks[j]);
                            if (childMs >= 10)
                                parts.AppendFormat(CultureInfo.InvariantCulture, " {0}={1:F1}ms", childNames[j], childMs);
                        }
                        FrameScriptProbe.AppendFrame(parts, previousScriptFrame);
                        RuntimeLog.Debug(string.Format(CultureInfo.InvariantCulture,
                            "性能·PlayerLoop：当前帧号={0} 间隔={1:F1}ms{2} 脚本帧号={3}", Time.frameCount, interval, parts, previousScriptFrame));
                    }
                    for (int j = 0; j < childTicks.Count; j++) childTicks[j] = 0;
                    cycleStart = start;
                    comparable = ready;
                }};
                entries.Add(new PlayerLoopSystem { type = typeof(Boundary), updateDelegate = () =>
                {
                    ticks[slot] = Stopwatch.GetTimestamp() - start;
                    if (names[slot] == "PreLateUpdate") previousScriptFrame = Time.frameCount;
                    long cpuEnd = measureCpu && detail ? CpuTime() : -1;
                    cpuTicks[slot] = cpuStart >= 0 && cpuEnd >= cpuStart ? cpuEnd - cpuStart : -1;
                }});
                phase.subSystemList = entries.ToArray();
                wrapped[i] = phase;
            }
            loop.subSystemList = wrapped;
            PlayerLoop.SetPlayerLoop(loop);
            RuntimeLog.Log("性能·PlayerLoop：阶段探针已安装");
        }

        private static double Milliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency;
    }
}

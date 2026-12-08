using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core
{
    internal static class FrameScriptProbe
    {
        private static readonly Dictionary<MethodBase, string> Names = new Dictionary<MethodBase, string>();
        private static int _reported;
        private const int MaxReports = 80;
        private sealed class Counter
        {
            internal string Name;
            internal bool Late;
            internal long Ticks;
            internal int Calls;
        }
        private static readonly Dictionary<MethodBase, Counter> Counters = new Dictionary<MethodBase, Counter>();
        private static readonly List<Counter> Active = new List<Counter>();
        private static int _sampleFrame = -1;

        internal static void AppendFrame(System.Text.StringBuilder output, int frame)
        {
            if (_sampleFrame != frame) return;
            foreach (bool late in new[] { false, true })
            {
                long total = 0;
                int calls = 0;
                Counter top = null;
                foreach (var item in Active)
                {
                    if (item.Late != late) continue;
                    total += item.Ticks;
                    calls += item.Calls;
                    if (top == null || item.Ticks > top.Ticks) top = item;
                }
                if (top != null)
                    output.AppendFormat(CultureInfo.InvariantCulture, " {0}回调合计={1:F1}ms×{2} 最大={3}:{4:F1}ms×{5}",
                        late ? "LateUpdate" : "Update", ToMs(total), calls, top.Name, ToMs(top.Ticks), top.Calls);
            }
        }

        private static double ToMs(long ticks) => ticks * 1000d / Stopwatch.Frequency;

        internal static void Install()
        {
            var harmony = new Harmony("com.classicaleconomics.script-timing");
            var prefix = new HarmonyMethod(typeof(FrameScriptProbe), nameof(Begin));
            var postfix = new HarmonyMethod(typeof(FrameScriptProbe), nameof(End));
            int skipped = 0;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name ?? "";
                if (assembly.IsDynamic || name.StartsWith("System", StringComparison.Ordinal) ||
                    name == "mscorlib" || name == "netstandard" || name.StartsWith("UnityEngine.", StringComparison.Ordinal)) continue;
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch (Exception) { continue; }
                foreach (var type in types)
                {
                    if (type == null || type.ContainsGenericParameters || !type.IsSubclassOf(typeof(MonoBehaviour))) continue;
                    const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                    foreach (var method in type.GetMethods(flags))
                    {
                        if ((method.Name != "Update" && method.Name != "LateUpdate") || method.IsAbstract ||
                            method.ContainsGenericParameters || method.ReturnType != typeof(void) ||
                            method.GetParameters().Length != 0 || method.GetMethodBody() == null) continue;
                        try
                        {
                            harmony.Patch(method, prefix, postfix);
                            string label = name + "/" + type.FullName + "." + method.Name;
                            Names[method] = label;
                            Counters[method] = new Counter { Name = label, Late = method.Name == "LateUpdate" };
                        }
                        catch (Exception) { skipped++; }
                    }
                }
            }
            RuntimeLog.Log("性能·脚本探针：已安装=" + Names.Count + " 安装失败=" + skipped);
        }

        private static void Begin(out long __state) => __state = Stopwatch.GetTimestamp();

        private static void End(long __state, MethodBase __originalMethod)
        {
            long ticks = Stopwatch.GetTimestamp() - __state;
            int frame = Time.frameCount;
            if (_sampleFrame != frame)
            {
                foreach (var item in Active) { item.Ticks = 0; item.Calls = 0; }
                Active.Clear();
                _sampleFrame = frame;
            }
            if (Counters.TryGetValue(__originalMethod, out var counter))
            {
                if (counter.Calls == 0) Active.Add(counter);
                counter.Ticks += ticks;
                counter.Calls++;
            }
            double ms = ToMs(ticks);
            if (ms < 12 || _reported >= MaxReports || !Application.isFocused ||
                !Names.TryGetValue(__originalMethod, out string name)) return;
            _reported++;
            RuntimeLog.Debug(string.Format(CultureInfo.InvariantCulture,
                "性能·脚本回调：帧号={0} 耗时={1:F1}ms 加载={2} 方法={3}",
                Time.frameCount, ms, SmoothLoader.isLoading(), name));
        }
    }
}

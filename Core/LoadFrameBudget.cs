using System;
using System.Diagnostics;
using HarmonyLib;

namespace EconomyMod.Core
{
    internal static class LoadFrameBudget
    {
        private static readonly long BudgetTicks = Math.Max(1, Stopwatch.Frequency / 125);
        private static long _deadline;

        internal static void Install(Harmony harmony)
        {
            var update = AccessTools.Method(typeof(SmoothLoader), "update", new[] { typeof(float) });
            var action = AccessTools.Method(typeof(SmoothLoader), "doActions", Type.EmptyTypes);
            if (update == null || action == null || AccessTools.Field(typeof(SmoothLoader), "_skip_frame")?.FieldType != typeof(bool))
                return;
            harmony.Patch(action, postfix: new HarmonyMethod(typeof(LoadFrameBudget), nameof(AfterAction)));
            harmony.Patch(update, prefix: new HarmonyMethod(typeof(LoadFrameBudget), nameof(Begin)),
                finalizer: new HarmonyMethod(typeof(LoadFrameBudget), nameof(End)));
            RuntimeLog.Log("性能·加载预算：实验开关已启用（8ms，检查点在完整任务之后）");
        }

        private static void Begin() => _deadline = Stopwatch.GetTimestamp() + BudgetTicks;
        private static void End() => _deadline = 0;

        private static void AfterAction(ref bool ____skip_frame)
        {
            if (_deadline != 0 && Stopwatch.GetTimestamp() >= _deadline)
                ____skip_frame = true;
        }
    }
}

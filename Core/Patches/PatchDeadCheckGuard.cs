using System;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-11-18 · 实机报错兜底】ActorManager 批处理里的 deadCheck 抛出
    /// <c>ArgumentNullException: Value cannot be null. Parameter name: key</c>。
    ///
    /// 实机栈：
    ///   (wrapper dynamic-method) BatchActors.DMD&lt;BatchActors::u4_deadCheck&gt;   ← 这个方法已被别的模组
    ///   Batch&lt;T&gt;.runUpdater → updateJobsPost → JobManagerBase.updateBase → ActorManager.update
    /// 关键点：栈顶是 **DMD（DynamicMethodDefinition）**，说明原版 <c>BatchActors.u4_deadCheck</c>
    /// 被某个模组（与之前抛射物那次同类的 3D 模组）动态改写过，null key 是在那条改写链里产生的，
    /// 不在我们的代码里。我们不改它的行为，只做异常吞咽（Harmony Finalizer 返回 null），
    /// 避免每帧刷屏与整帧模拟被异常打断；只记第一条到 runtime.log。
    /// </summary>
    internal static class PatchDeadCheckGuard
    {
        private const string HarmonyId = "com.classicaleconomics.deadcheckguard";
        private static bool _installed;
        private static bool _logged;
        internal static int Swallowed;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var target = AccessTools.Method(typeof(BatchActors), "u4_deadCheck");
                if (target == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 死亡检查兜底：BatchActors.u4_deadCheck 未找到，跳过");
                    return;
                }
                new Harmony(HarmonyId).Patch(target, finalizer: new HarmonyMethod(typeof(PatchDeadCheckGuard), nameof(Finalizer)));
                Debug.Log("[ClassicalEconomics] 死亡检查兜底：已挂 u4_deadCheck finalizer（吞 ArgumentNullException）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 死亡检查兜底安装失败: " + e.Message);
            }
        }

        private static Exception Finalizer(Exception __exception)
        {
            if (__exception == null) return null;
            Swallowed++;
            if (!_logged)
            {
                _logged = true;
                try { Core.RuntimeLog.Warn("死亡检查兜底：捕获 " + __exception.GetType().Name + "（" + __exception.Message + "），后续同类静默"); } catch (Exception) { }
            }
            return null;
        }
    }
}

using System;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-11-17 · 兜底】抛射物更新 NullReferenceException 抑制。
    ///
    /// 现象（用户实机 1352 条/一局）：Worldfall（3D 模组）用 FirstPerson.WorldSteps 驱动
    /// <c>MapBox.updateSimulation</c> 时，<c>Projectile.updateVelocity → checkHitOnNearbyUnits</c>
    /// 每帧抛 NullReferenceException（栈里没有任何我们的类）。触发时机 = 用过 3D 附身 / 3D↔2D 切换之后。
    ///
    /// 我们不改它的行为，只做**异常吞咽 + 一次性记录**（Harmony Finalizer 返回 null 即吞掉异常）：
    ///   · 抛异常的那一帧本来就已经失败，吞掉不会让状态更坏；
    ///   · 但能阻止每帧刷屏、阻止异常外溢到调用方（MapBox 的整帧模拟）。
    /// 换局/重进不重复安装；日志只记第一条，避免又变成刷屏。
    /// </summary>
    internal static class PatchProjectileGuard
    {
        private const string HarmonyId = "com.classicaleconomics.projectileguard";
        private static bool _installed;
        private static bool _logged;

        /// <summary>吞掉的次数（诊断用，可写入 runtime.log）。</summary>
        internal static int Swallowed;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var target = AccessTools.Method(typeof(Projectile), "updateVelocity");
                if (target == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 抛射物兜底：Projectile.updateVelocity 未找到，跳过");
                    return;
                }
                var harmony = new Harmony(HarmonyId);
                harmony.Patch(target, finalizer: new HarmonyMethod(typeof(PatchProjectileGuard), nameof(Finalizer)));
                Debug.Log("[ClassicalEconomics] 抛射物兜底：已挂 Projectile.updateVelocity finalizer（吞 NRE，仅记一次）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 抛射物兜底安装失败: " + e.Message);
            }
        }

        private static Exception Finalizer(Exception __exception)
        {
            if (__exception == null) return null;
            Swallowed++;
            if (!_logged)
            {
                _logged = true;
                try
                {
                    Core.RuntimeLog.Warn("抛射物兜底：捕获 " + __exception.GetType().Name + "（" + __exception.Message
                        + "）；后续同类异常静默吞掉，累计计数见运行时诊断");
                }
                catch (Exception) { }
            }
            return null;   // 返回 null = 异常被吞掉，调用方继续
        }
    }
}

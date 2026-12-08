using System;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-12-01 · 每帧 NRE 兜底】Actor.isImportantPerson 空字段护栏。
    ///
    /// 现象（用户实机持续刷）：
    ///   NullReferenceException at Actor.isImportantPerson (Actor.cs:4338)
    ///     ← BabyHelper.isMetaLimitsReached
    ///     ← BehCheckReproductionBasics.execute        （原版每帧行为）
    /// 原版实现依次解引用 kingdom / city / army（isKing → isCityLeader → isArmyGroupLeader），
    /// **任何一个为 null 就每帧炸一次**。世界里难免有这种单位：模组会临时改归属，
    /// 我们的驮夫出生时也是 kingdom == null / city == null（要等 setKingdom / setCity 生效）。
    /// 我们无法保证世界里所有单位都合法，所以在这里做**防御性护栏**。
    ///
    /// 判据（严格只判空，**不吞其它异常**）：
    ///   __instance == null || __instance.kingdom == null || __instance.data == null
    ///     ⇒ __result = false; return false;     （跳过原实现，等价于"不是重要人物"）
    ///   其余情况一律 return true —— 让原版照常执行；别的异常照旧抛出去，
    ///   绝不在这里被静默吃掉（否则会掩盖真实的状态错误）。
    /// </summary>
    internal static class PatchImportantPersonGuard
    {
        private const string HarmonyId = "com.classicaleconomics.importantpersonguard";
        private static bool _installed;
        private static bool _logged;

        /// <summary>短路次数（诊断用，可写入 runtime.log）。</summary>
        internal static int ShortCircuited;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var target = AccessTools.Method(typeof(Actor), "isImportantPerson", Type.EmptyTypes);
                if (target == null)
                {
                    Core.RuntimeLog.Warn("重要人物护栏：未找到 Actor.isImportantPerson，跳过");
                    return;
                }
                new Harmony(HarmonyId).Patch(target,
                    prefix: new HarmonyMethod(typeof(PatchImportantPersonGuard), nameof(Prefix)));
                Core.RuntimeLog.Log("重要人物护栏：已挂 Actor.isImportantPerson 前缀（kingdom/data 为空则返回 false）");
            }
            catch (Exception e)
            {
                Core.RuntimeLog.Error("重要人物护栏安装失败：" + e.Message);
            }
        }

        /// <summary>
        /// 仅在字段为空时短路；其它情况返回 true 交给原版。
        /// 这里刻意不写 try/catch：字段读取本身不抛，"吞异常"会让真正的状态错误永远看不见。
        /// </summary>
        private static bool Prefix(Actor __instance, ref bool __result)
        {
            if (__instance == null || __instance.kingdom == null || __instance.data == null)
            {
                __result = false;
                ShortCircuited++;
                if (!_logged)
                {
                    _logged = true;
                    try { Core.RuntimeLog.Warn("重要人物护栏：命中空 kingdom/data 单位，已短路（后续静默，累计计数见运行时诊断）"); }
                    catch (Exception) { }
                }
                return false;
            }
            return true;
        }
    }
}

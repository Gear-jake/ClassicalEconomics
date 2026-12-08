using System;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-11-19】原版氏族换族长的排序崩：
    ///   ListSorters.sortUnitByAgeOldFirst → 比较器里解引用已销毁/空 data 的 Actor ⇒ NullReferenceException，
    ///   外层再包成 InvalidOperationException("Failed to compare two elements")，来自 Clan.getNextChief。
    /// 我们只是**兜底**（不改变正常排序结果）：任一 Actor 或它的 data 为空就直接返回 0。
    /// </summary>
    internal static class PatchClanSortGuard
    {
        private const string HarmonyId = "com.classicaleconomics.clansortguard";
        private static bool _installed;
        private static bool _logged;

        internal static void Install()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var target = AccessTools.Method(typeof(ListSorters), "sortUnitByAgeOldFirst",
                    new[] { typeof(Actor), typeof(Actor) });
                if (target == null) { Core.RuntimeLog.Warn("氏族排序兜底：未找到 sortUnitByAgeOldFirst，跳过"); return; }
                new Harmony(HarmonyId).Patch(target, prefix: new HarmonyMethod(typeof(PatchClanSortGuard), nameof(Prefix)));
                Core.RuntimeLog.Log("氏族排序兜底：已挂 sortUnitByAgeOldFirst 前缀（空 Actor 返回 0）");
            }
            catch (Exception e) { Core.RuntimeLog.Error("氏族排序兜底安装失败：" + e.Message); }
        }

        private static bool Prefix(Actor pActor1, Actor pActor2, ref int __result)
        {
            try
            {
                if (pActor1 == null || pActor2 == null || pActor1.data == null || pActor2.data == null)
                {
                    __result = 0;
                    if (!_logged) { _logged = true; Core.RuntimeLog.Warn("氏族排序兜底：检测到空 Actor/数据，已跳过比较"); }
                    return false;
                }
            }
            catch (Exception) { __result = 0; return false; }
            return true;
        }
    }
}

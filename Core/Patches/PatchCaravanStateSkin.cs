using System;
using HarmonyLib;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-11-30 学 0.22 大和民族的机制】按"状态"换贴图：
    /// 该模组在 ActorTextureSubAsset.getUnitTexturePath 上挂后置补丁，按单位当前状态返回不同 skin。
    /// 我们照这个机制做：在途商队"载货/空载"两种状态 → 返回不同皮肤。
    /// 现在先用原版皮肤的变体（male_1 ↔ male_2）把机制跑通；
    /// 等美术回归时，只要把这里换成 ce_caravan_loaded / ce_caravan_empty 两个 skin 即可，
    /// 调用方（CaravanUnits.SetCarrying）不用改。
    /// </summary>
    internal static class PatchCaravanStateSkin
    {
        private const string HarmonyId = "com.classicaleconomics.caravanskin";
        private static bool _installed;

        internal static void TryInstall()
        {
            // 【2026-12-07 用户裁定】ActorTextureSubAsset.getUnitTexturePath 上帝盒与 Civilizations 也在改贴图路径；
            //   我们的商队换皮只是观感 ⇒ 它们在场时整体让位，避免路径互相覆盖出空贴图。
            if (Core.Compat.ModFlags.Empirecraft || Core.Compat.ModFlags.Civilizations)
            {
                Core.RuntimeLog.Warn("[商队] 帝盒/Civilizations 在场 ⇒ 商队换皮让位（不挂 getUnitTexturePath）");
                return;
            }

            if (_installed) return;
            _installed = true;
            try
            {
                var m = AccessTools.Method(typeof(ActorTextureSubAsset), "getUnitTexturePath");
                if (m == null) { RuntimeLog.Warn("[商队] 换贴图补丁：拿不到 getUnitTexturePath"); return; }
                var harmony = new Harmony(HarmonyId);
                harmony.Patch(m, postfix: new HarmonyMethod(typeof(PatchCaravanStateSkin), nameof(Postfix)));
                RuntimeLog.Log("[商队] 状态换贴图补丁已安装");
            }
            catch (Exception e) { RuntimeLog.Error("[商队] 换贴图补丁失败：" + e.Message); }
        }

        /// <summary>载货时把皮肤路径的最后一档换成另一套（原版 skin 变体），空载时保持原样。</summary>
        private static void Postfix(Actor __0, ref string __result)
        {
            try
            {
                // 【2026-12-01 紧急回退】总开关关闭 ⇒ 直接返回、不改路径：
                // 渲染拿到的就是原版 path，不会再出现"换成不存在的 skin ⇒ calculateMainSprite 空引用"的每帧报错。
                // 开关与 CaravanEngine.CarryVisual 同源（见 CarryVisualEnabled），改一处即可。
                if (!Trade.CaravanEngine.CarryVisualEnabled) return;
                if (__0 == null || string.IsNullOrEmpty(__result)) return;
                if (!Trade.CaravanUnits.IsCaravan(__0)) return;
                if (!Trade.CaravanUnits.IsCarrying(__0)) return;

                // 【2026-12-04 · Civilizations 兼容 P0-4】
                //   它也在 getUnitTexturePath 上挂 postfix，把路径换成 `actors/civ_skins/*`；
                //   我们再对那段路径做 `Replace("male","male_2")` 会造出**不存在的路径**，
                //   结果是 calculateMainSprite 每帧空引用（静默刷错误，不影响玩法但污染日志）。
                //   两道闸：①它在本场时我们完全不改路径；②只处理原版 actors/ 下的路径。
                if (Compat.ModFlags.Civilizations) return;
                if (__result.IndexOf("civ_skins", StringComparison.OrdinalIgnoreCase) >= 0) return;
                if (!__result.StartsWith("actors/", StringComparison.OrdinalIgnoreCase)) return;

                // 原版路径形如 actors/human/male_1 → 载货换成 male_2
                if (__result.EndsWith("_1")) __result = __result.Substring(0, __result.Length - 2) + "_2";
                else if (__result.Contains("/male")) __result = __result.Replace("male", "male_2");
            }
            catch (Exception) { }
        }
    }
}

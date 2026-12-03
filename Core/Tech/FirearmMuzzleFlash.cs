using System;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Tech
{
    /// <summary>
    /// 【2026-12-03 用户要求】火器开火时在枪口闪一下光。
    /// 原版 shotgun 靠一次 12 发、每发自带 draw_light_area 才显得亮；我们每把枪 1 发，
    /// 观感上"没有点火"。这里在投射物生成后给射手所在格来一次轻度闪光（flashPixel），
    /// 不引入任何新资源、不改投射物数值。
    /// </summary>
    internal static class FirearmMuzzleFlash
    {
        private const string HarmonyId = "com.classicaleconomics.muzzle-flash";
        private static bool _patched;

        internal static void Init()
        {
            if (_patched) return;
            _patched = true;
            try
            {
                var original = AccessTools.Method(typeof(ProjectileManager), "spawn");
                if (original == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 枪口火光：ProjectileManager.spawn 未找到，跳过");
                    return;
                }
                new Harmony(HarmonyId).Patch(original,
                    postfix: new HarmonyMethod(typeof(FirearmMuzzleFlash), nameof(Postfix)));
                Debug.Log("[ClassicalEconomics] 枪口火光：已挂在 ProjectileManager.spawn");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 枪口火光注册失败: " + e.Message);
            }
        }

        private static void Postfix(BaseSimObject pInitiator, string pAssetID)
        {
            try
            {
                if (!string.Equals(pAssetID, "shotgun_bullet", StringComparison.Ordinal)) return;
                Actor actor = pInitiator as Actor;
                if (actor == null) return;
                Item weapon = actor.getWeapon();
                if (weapon == null) return;
                var asset = weapon.getAsset();
                if (asset == null || string.IsNullOrEmpty(asset.id)) return;
                if (!asset.id.StartsWith("tech_", StringComparison.Ordinal)) return;   // 只给我们自己的枪加
                WorldTile tile = actor.current_tile;
                if (tile == null || World.world == null) return;
                World.world.flash_effects.flashPixel(tile, 6);
            }
            catch (Exception) { }
        }
    }
}
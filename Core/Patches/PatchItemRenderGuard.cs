using System;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-11-18 · 实机崩溃修复】拉近镜头卡死 + NullReferenceException 的兜底。
    ///
    /// 实测栈（OWL profile Player.log）：
    ///   NullReferenceException
    ///     at ItemRendering.getItemMainSpriteFrame(IHandRenderer)          ← getSprites() 为 null
    ///     at ActorManager.precalculateRenderDataParallel()                 ← Parallel.For 内部
    ///     at MapBox.calculateVisibleObjects() → MapBox.Update
    /// 触发条件：镜头拉近 ⇒ 可见单位变多 ⇒ 并行预计算每个单位手持物的精灵 ⇒ 某个手部渲染器没有贴图 ⇒
    /// 在 Parallel.For 里抛异常 ⇒ 并行任务抛 AggregateException ⇒ 卡住（拉远时可见单位少，不会走到）。
    ///
    /// 修法：给 getItemMainSpriteFrame 加 Prefix——贴图集合为空/为 null 时**直接返回 null**，
    /// 绝不进原版逻辑。原版对 null 精灵本来就是"不画手持物"，所以视觉上只是少了那把武器的图，
    /// 不会影响战斗与数值；同时把异常从并行任务里彻底移走，卡死消失。
    /// 根因（我们 13 件自定义装备的手部渲染器缺贴图）另案处理，本补丁负责先让游戏不卡。
    /// </summary>
    internal static class PatchItemRenderGuard
    {
        private const string HarmonyId = "com.classicaleconomics.itemrenderguard";
        private static bool _installed;
        private static bool _logged;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var target = AccessTools.Method(typeof(ItemRendering), "getItemMainSpriteFrame");
                if (target == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 手持物渲染兜底：getItemMainSpriteFrame 未找到，跳过");
                    return;
                }
                var harmony = new Harmony(HarmonyId);
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(PatchItemRenderGuard), nameof(Prefix)));
                // 【2026-11-18 修 NRE】我们返回 null 精灵后，原版会拿它去 DynamicSprites.getItemSpriteID(null,…)
                // 再炸一次；这里把「空精灵」在上游就短路掉，返回 0 / null。
                var idBySprite = AccessTools.Method(typeof(DynamicSprites), "getItemSpriteID", new[] { typeof(Sprite), typeof(int) });
                if (idBySprite != null)
                    harmony.Patch(idBySprite, prefix: new HarmonyMethod(typeof(PatchItemRenderGuard), nameof(SpriteIDPrefix)));
                var cached = AccessTools.Method(typeof(DynamicSprites), "getCachedAtlasItemSprite", new[] { typeof(long), typeof(Sprite) });
                if (cached != null)
                    harmony.Patch(cached, prefix: new HarmonyMethod(typeof(PatchItemRenderGuard), nameof(CachedSpritePrefix)));
                Debug.Log("[ClassicalEconomics] 手持物渲染兜底：已挂 getItemMainSpriteFrame 前缀（空贴图集合直接返回 null）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 手持物渲染兜底安装失败: " + e.Message);
            }
        }

        /// <summary>空精灵 ⇒ 直接返回 0，不要进原版（原版会解引用 pSprite.texture）。</summary>
        private static bool SpriteIDPrefix(Sprite pSprite, ref long __result)
        {
            if (pSprite == null) { __result = 0L; return false; }
            return true;
        }

        /// <summary>空精灵 ⇒ 返回 null（不画手持物），避免 atlas 缓存解引用空精灵。</summary>
        private static bool CachedSpritePrefix(Sprite pSpriteSource, ref Sprite __result)
        {
            if (pSpriteSource == null) { __result = null; return false; }
            return true;
        }

        private static bool Prefix(IHandRenderer pHandRendererAsset, ref Sprite __result)
        {
            try
            {
                if (pHandRendererAsset == null)
                {
                    __result = null;
                    return false;
                }
                Sprite[] sprites = pHandRendererAsset.getSprites();
                if (sprites == null || sprites.Length == 0)
                {
                    if (!_logged)
                    {
                        _logged = true;
                        try { Core.RuntimeLog.Warn("手持物渲染兜底：发现空手部贴图集合，已跳过（避免 Parallel 内 NRE 卡死）"); } catch (Exception) { }
                    }
                    __result = null;
                    return false;
                }
            }
            catch (Exception)
            {
                __result = null;
                return false;
            }
            return true;
        }
    }
}

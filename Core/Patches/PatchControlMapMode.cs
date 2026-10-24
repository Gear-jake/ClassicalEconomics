using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-10-18 照抄 AW3】控制力地图模式接进原版渲染管线的两个前缀。
    ///
    /// 参考实现：AW3 的 `Code/patch/AW_MapModeMetaTypePatch.cs`（同名同结构）。
    ///
    /// 为什么只需要这两个前缀：
    ///   1. `Zones.getCurrentMapBorderMode(bool)` —— 原版用它决定"当前按哪种地图模式上色"。
    ///      我们这一档开启时直接返回自己的 MetaType，原版就会用我们注册的 `MetaTypeAsset`
    ///      去画每一个 zone（颜色来自 `tile_get_metaobject_*` 返回的元对象）。
    ///   2. `MetaTypeAsset.getZoneOptionState()` —— 原版实现会读 `option_asset.current_int_value`，
    ///      而我们的资产没有 `option_asset`（会空引用）。我们的资产一律返回档位 0，
    ///      也就是走 `tile_get_metaobject_0`。AW3 也是这么处理的。
    ///
    /// 两者都是 **Prefix 提前返回**：不改原版逻辑、只在"我们这一档"时接管，关掉时完全放行。
    /// </summary>
    internal static class PatchControlMapMode
    {
        private const string HarmonyId = "com.classicaleconomics.controlmapmode";

        /// <summary>已安装标志（幂等）。</summary>
        private static bool _installed;

        internal static void TryInstall()
        {
            // 【兼容模式 2026-10-23】帝盒也在 Zones.getCurrentMapBorderMode 上 return false ⇒ 两边抢同一显示；
            //   我们让位（控制力只在自家面板显示数字），不安装本补丁。
            if (Core.Compat.CompatMode.Active) { UnityEngine.Debug.Log("[ClassicalEconomics] 兼容模式：跳过补丁 ControlMapMode（原版地图模式让位给帝盒）"); return; }
            if (_installed) return;
            _installed = true;

            MethodInfo borderMode = AccessTools.Method(typeof(Zones), "getCurrentMapBorderMode",
                new[] { typeof(bool) });
            if (borderMode == null)
                throw new MissingMethodException("Zones.getCurrentMapBorderMode(bool)");

            MethodInfo zoneOptionState = AccessTools.Method(typeof(MetaTypeAsset), "getZoneOptionState",
                Type.EmptyTypes);
            if (zoneOptionState == null)
                throw new MissingMethodException("MetaTypeAsset.getZoneOptionState()");

            // 【2026-10-18 实机】第三个前缀：`MetaTypeExtensions.AsString` 对未知 MetaType 会打
            // "missing option for : 221"（AW3 同样补了这一处）。补上我们的 id 字符串，日志干净。
            // 【2026-10-18 实机·关键】`Zones.getForcedMapMode()`：**这才是渲染真正读的模式**！
            //   ZoneCalculator.redrawZones() → `World.world.getCachedMapMetaAsset()`
            //   → `Zones.getMapMetaAsset()` → 若 `hasPowerForceMapMode()` 就用 `getForcedMapMode().getAsset()`。
            //   玩家选着"王国地图模式"权能时它返回 Kingdom ⇒ 整张地图一直画王国色（我们改了
            //   getCurrentMapBorderMode 完全不影响渲染，这就是"开了没颜色"的真因）。
            //   AW3 用的是"带 map_modes_switch 的权能"来占住这个位置；我们用自己的侧栏开关，
            //   所以直接在这个方法上做前缀 —— 效果等价。
            //   注：`getForcedMapMode` 是 internal，但 Harmony 能补丁非公开方法（只需类型与方法名）。
            MethodInfo forcedMode = AccessTools.Method(typeof(Zones), "getForcedMapMode", Type.EmptyTypes);
            if (forcedMode == null)
                throw new MissingMethodException("Zones.getForcedMapMode()");

            MethodInfo asString = AccessTools.Method(typeof(MetaTypeExtensions), "AsString",
                new[] { typeof(MetaType) });
            if (asString == null)
                throw new MissingMethodException("MetaTypeExtensions.AsString(MetaType)");

            var harmony = new Harmony(HarmonyId);
            harmony.Patch(borderMode,
                prefix: new HarmonyMethod(typeof(PatchControlMapMode), nameof(BorderModePrefix)));
            harmony.Patch(zoneOptionState,
                prefix: new HarmonyMethod(typeof(PatchControlMapMode), nameof(ZoneOptionStatePrefix)));
            harmony.Patch(asString,
                prefix: new HarmonyMethod(typeof(PatchControlMapMode), nameof(AsStringPrefix)));
            harmony.Patch(forcedMode,
                prefix: new HarmonyMethod(typeof(PatchControlMapMode), nameof(ForcedModePrefix)));
        }

        /// <summary>
        /// 当前地图模式：我们这一档开启时返回控制力模式。
        /// 注意 `pCheckOnlyOption` 是"只看选项、不看已选权能"的语义 —— 我们两种都认（只看自己的开关）。
        /// </summary>
        private static bool BorderModePrefix(bool pCheckOnlyOption, ref MetaType __result)
        {
            try
            {
                if (!ControlMapMode.IsOn) return true;      // 关掉时完全放行原版逻辑
                __result = ControlMapMode.MetaTypeId;
                return false;
            }
            catch (Exception)
            {
                return true;                                // 任何异常都退回原版行为，绝不影响游戏
            }
        }

        /// <summary>
        /// 【关键】当前"被强制的"地图模式：我们的模式开启时直接返回控制力模式。
        /// 原版渲染链（ZoneCalculator → getCachedMapMetaAsset → getMapMetaAsset → getForcedMapMode）
        /// 读的就是这里；不接管它，地图会一直按"玩家当前选中的地图模式权能"上色。
        /// </summary>
        private static bool ForcedModePrefix(ref MetaType __result)
        {
            try
            {
                if (!ControlMapMode.IsOn) return true;
                __result = ControlMapMode.MetaTypeId;
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>照抄 AW3：让原版的 `MetaTypeExtensions.AsString` 认得我们的 MetaType（否则日志刷 missing option）。</summary>
        private static bool AsStringPrefix(MetaType pType, ref string __result)
        {
            try
            {
                if ((int)pType != ControlMapMode.MetaTypeRaw) return true;
                __result = ControlMapMode.AssetId;
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>我们自己的地图模式资产没有 option_asset，档位恒为 0（= 用 tile_get_metaobject_0）。</summary>
        private static bool ZoneOptionStatePrefix(MetaTypeAsset __instance, ref int __result)
        {
            try
            {
                if (__instance == null) return true;
                if (__instance.id != ControlMapMode.AssetId) return true;
                __result = 0;
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }
}

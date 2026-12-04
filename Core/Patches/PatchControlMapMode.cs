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
    ///
    /// ## ⚠【B11】与其他模组补同一个方法时会发生什么（**结论与旧注释相反**）
    ///   旧注释写的是「若帝盒也 prefix 同一方法，Harmony 会按安装顺序叠加，我们的模式仍可被选中」——
    ///   **这是错的**。Harmony 的语义是：**任一 Prefix 返回 `false` 即短路**，后续 Prefix 与原始方法
    ///   都不再执行。⇒ 两家补同一方法时是 **先到先得、败者静默失效**：
    ///     · 我们先跑（我们 `IsOn`）⇒ 帝盒那套前缀永远不执行；
    ///     · 帝盒先跑（它返回 false）⇒ 我们的两个前缀永远不执行，控制力地图"开了没反应"。
    ///   "谁先"由**模组加载顺序**决定（`Core/PatchInstaller.cs` 只固定我们内部 12 个补丁的顺序，
    ///   跨模组顺序由 NML 决定，我们管不了）。
    ///   ⇒ 因此本文件补了两件事：安装时把"同方法上还有谁的补丁"打进日志（<see cref="ReportCompetingPatchers"/>），
    ///     以及生效时打一条一次性接管日志（<see cref="LogTakeoverOnce"/>）。出问题时看日志就能判断是被谁压住。
    /// </summary>
    internal static class PatchControlMapMode
    {
        private const string HarmonyId = "com.classicaleconomics.controlmapmode";

        /// <summary>已安装标志（幂等）。</summary>
        private static bool _installed;

        internal static void TryInstall()
        {
            // 【2026-10-24 用户实机反馈修正】兼容模式下**必须照常安装**。
            //   原先我们以为"帝盒也 prefix Zones.getCurrentMapBorderMode ⇒ 让位"，实测结果是：
            //   帝盒并不接管这个显示，我们让位后玩家看到的是原版/帝盒的地图模式，**控制力地图直接消失**。
            //   ⇒ 恢复安装。
            //   【B11 更正】但"两家都补 ⇒ 叠加仍可被选中"这个理由**是错的**：Harmony 里 Prefix 返回 false
            //   就短路，先跑的赢、另一个静默失效（详见类注释）。所以这里安装完必须把竞争情况打出来。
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

            // 【B11】可观测性：安装完立刻汇报"这两个方法上还有谁的补丁"。
            //   因为 Prefix 先返回 false 者独占，玩家遇到"开了没反应"时，这几行日志就是唯一线索。
            ReportCompetingPatchers(borderMode, "Zones.getCurrentMapBorderMode");
            ReportCompetingPatchers(forcedMode, "Zones.getForcedMapMode");
        }

        // ===== 【B11】竞争补丁可观测（反射实现：不依赖 Harmony 具体版本的 API 表面）=====

        /// <summary>生效时打一次日志（`ForcedModePrefix`/`BorderModePrefix` 是每帧调用的热路径，必须只打一次）。</summary>
        private static bool _takeoverLogged;

        private static void LogTakeoverOnce()
        {
            if (_takeoverLogged) return;
            _takeoverLogged = true;
            try
            {
                Debug.Log("[ClassicalEconomics] 控制力地图已接管地图模式渲染" +
                          "（Zones.getForcedMapMode / getCurrentMapBorderMode，本前缀返回 false 独占）");
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 报告目标方法上**除我们之外**的补丁 owner。
        /// 用反射调 `Harmony.GetPatchInfo(MethodBase)`：Harmony 各版本该方法都在，但签名/命名空间
        /// 在编译期不一定可见（本项目引用的是 NML 自带的 HarmonyLib），反射取不到就静默跳过，
        /// **绝不让诊断代码影响补丁安装**。
        /// </summary>
        private static void ReportCompetingPatchers(MethodBase pTarget, string pLabel)
        {
            try
            {
                if (pTarget == null) return;
                var names = CollectForeignOwners(pTarget);
                if (names == null || names.Count == 0)
                {
                    Debug.Log("[ClassicalEconomics] 地图模式补丁：" + pLabel + " 上暂无其他模组的补丁（我们独占）");
                    return;
                }
                Debug.LogWarning("[ClassicalEconomics] 地图模式补丁冲突风险：" + pLabel + " 上还有 " +
                                 names.Count + " 个其他补丁（" + string.Join(", ", names.ToArray()) +
                                 "）。Harmony Prefix 先返回 false 者独占 ⇒ 若控制力地图开了没反应，" +
                                 "说明对方先跑；请调整模组加载顺序。");
            }
            catch (Exception) { }
        }

        private static System.Collections.Generic.List<string> CollectForeignOwners(MethodBase pTarget)
        {
            try
            {
                var getPatchInfo = typeof(Harmony).GetMethod("GetPatchInfo",
                    BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(MethodBase) }, null);
                if (getPatchInfo == null) return null;

                object info = getPatchInfo.Invoke(null, new object[] { pTarget });
                if (info == null) return null;

                var names = new System.Collections.Generic.List<string>(4);
                CollectOwners(info, "Prefixes", names);
                CollectOwners(info, "Postfixes", names);
                CollectOwners(info, "Transpilers", names);
                return names;
            }
            catch (Exception) { return null; }
        }

        private static void CollectOwners(object pPatchInfo, string pPropertyName,
                                          System.Collections.Generic.List<string> pNames)
        {
            try
            {
                var prop = pPatchInfo.GetType().GetProperty(pPropertyName,
                    BindingFlags.Public | BindingFlags.Instance);
                var list = prop != null ? prop.GetValue(pPatchInfo, null) as System.Collections.IEnumerable : null;
                if (list == null) return;

                foreach (object item in list)
                {
                    if (item == null) continue;
                    var ownerField = item.GetType().GetField("owner", BindingFlags.Public | BindingFlags.Instance);
                    var owner = ownerField != null ? ownerField.GetValue(item) as string : null;
                    if (string.IsNullOrEmpty(owner)) continue;
                    if (owner.StartsWith(HarmonyId, StringComparison.Ordinal)) continue;   // 我们自己（含 .xxx 子 id）
                    if (!pNames.Contains(owner)) pNames.Add(owner);
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 当前地图模式：我们这一档开启时返回控制力模式。
        /// 注意 `pCheckOnlyOption` 是"只看选项、不看已选权能"的语义 —— 我们两种都认（只看自己的开关）。
        /// </summary>
        // 【2026-12-04 · AW3 兼容 P0-1】必须比 AW3 更早跑。
        //   双方都 prefix 同一方法且命中时 `return false` 短路；AW3 用 `Priority.First`，
        //   我们原来是默认优先级 ⇒ 装了 AW3 时我们的两个前缀**永不执行**，
        //   表现为「控制力地图点开没颜色」（确定性失效，不是偶发）。
        //   我们排到 First 不会伤 AW3：我们这一档没开时会返回 true 放行，AW3 的前缀照常执行。
        [HarmonyPriority(Priority.First)]
        private static bool BorderModePrefix(bool pCheckOnlyOption, ref MetaType __result)
        {
            try
            {
                if (!ControlMapMode.IsOn) return true;      // 关掉时完全放行原版逻辑
                LogTakeoverOnce();                          // 【B11】首次真正接管时留一行证据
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
        [HarmonyPriority(Priority.First)]
        private static bool ForcedModePrefix(ref MetaType __result)
        {
            try
            {
                if (!ControlMapMode.IsOn) return true;
                LogTakeoverOnce();                          // 【B11】首次真正接管时留一行证据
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

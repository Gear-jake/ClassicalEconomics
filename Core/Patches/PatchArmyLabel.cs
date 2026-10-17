using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EconomyMod.Models;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-10-18】地图上显示**军队名称 + 数量**（`长安军`↵`24`）。
    ///
    /// ## 参考实现（用户指定的 0.22 DLC：`政治经济文化dlc\Code\更好的显示生物信息\ArmyCountDisplay.cs`）
    /// 该文件逐行核对过 build 558，两条做法：
    ///   ① `ArmyNameTranspiler`：原版 `MapIconLibrary.drawArmies` 里只有一行
    ///      `mapMark.text.text = unitGroup.countUnits().ToString() ?? "";`
    ///      → 用 **Transpiler** 把 `countUnits()` … `Int32::ToString()` 整段换成
    ///      `ArmyLabel(unitGroup)`，返回 `城名 + "军\n" + 数量`（栈形状不变，后面 `?? ""` 照常成立）；
    ///   ② `ForceArmyTextPatch`：国家/城市/军队三处兵力数字全被**开发者模式**挡着
    ///      （`DebugOption.ShowWarriorsCityText` / `ShowAmountNearArmy`）→ Prefix 让这两个枚举恒为 true。
    ///
    /// ## 本版本（build 719）的对应点（已逐行核对 `共用游戏源码\ilspy\decomp\base`）
    ///   · 719 **没有** `MapIconLibrary`（0.22 的类），对应物是
    ///     `QuantumSpriteLibrary.drawArmies`（L3296）：同样是 `army.countUnits().ToString() ?? ""`，
    ///     同样被 `DebugConfig.isOn(DebugOption.ShowAmountNearArmy)` 挡住 → **同构，可照搬**；
    ///   · 719 的 `DebugOption` 里两个枚举都还在（`DebugOption.cs:95/96`），
    ///     `DebugConfig.isOn(DebugOption)` 是 public static（`DebugConfig.cs:244`）→ 可 Prefix；
    ///   · 719 的国家/城市/联盟兵力行在 `NameplateText.cs:336/445/495`，同一道 `ShowWarriorsCityText` 门槛。
    ///
    /// ## 安全性（与参考实现同款承诺）
    ///   · **匹配不到模式 → 原指令原样返回**：最坏只是不显示名称，绝不破坏渲染；
    ///   · 不新增 GameObject、不加每帧逻辑 —— 只在原版写文本那一行换内容；
    ///   · `ArmyLabel` 全程 try/catch，异常退化回纯数字；
    ///   · 受 `ArmyRegistry.MapLabelActive()` 门控（经济总开关 + 国家经营 + 面板开关）：
    ///     关掉时 Prefix 直接放行原逻辑（`isOn` 走原实现），Transpiler 也不改指令。
    /// </summary>
    internal static class PatchArmyLabel
    {
        private const string HarmonyId = "com.classicaleconomics.armylabel";

        private static bool _installed;

        /// <summary>幂等安装；由 PatchInstaller 首帧调用（单点失败不影响其余补丁）。</summary>
        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                // ① 拆掉"开发者模式"门槛：让军队旁数字与国家/城市兵力行默认可见
                var isOn = AccessTools.Method(typeof(DebugConfig), "isOn");
                if (isOn != null)
                {
                    new Harmony(HarmonyId + ".gate").Patch(isOn,
                        prefix: new HarmonyMethod(typeof(PatchArmyLabel), nameof(IsOnPrefix)));
                    Debug.Log("[ClassicalEconomics] 军队兵力显示：DebugConfig.isOn 门槛已接管（ShowAmountNearArmy / ShowWarriorsCityText）");
                }
                else
                {
                    Debug.LogWarning("[ClassicalEconomics] 军队兵力显示：DebugConfig.isOn 未找到，数字仍受开发者模式限制");
                }

                // ② 军队旁标签：纯数字 → 名称 + 换行 + 数量
                var draw = AccessTools.Method(typeof(QuantumSpriteLibrary), "drawArmies");
                if (draw != null)
                {
                    new Harmony(HarmonyId + ".label").Patch(draw,
                        transpiler: new HarmonyMethod(typeof(PatchArmyLabel), nameof(Transpiler)));
                    Debug.Log("[ClassicalEconomics] 军队标签：QuantumSpriteLibrary.drawArmies 已接管（名称 + 数量）");
                }
                else
                {
                    Debug.LogWarning("[ClassicalEconomics] 军队标签：QuantumSpriteLibrary.drawArmies 未找到，地图上只显示数量");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 军队标签安装失败（不影响其它功能）: " + e.Message);
            }
        }

        /// <summary>
        /// 开发者模式门槛接管：只改这两个枚举，其余一律走原逻辑。
        /// 用 Prefix 提前返回的两个理由（照参考实现）：省一次字典查询；原实现是直接索引字典，未初始化会抛异常。
        /// </summary>
        private static bool IsOnPrefix(DebugOption pOption, ref bool __result)
        {
            try
            {
                if (!Core.Military.ArmyRegistry.MapLabelActive()) return true;
                if (pOption == DebugOption.ShowAmountNearArmy || pOption == DebugOption.ShowWarriorsCityText)
                {
                    __result = true;
                    return false;
                }
            }
            catch (System.Exception) { }
            return true;
        }

        /// <summary>
        /// 军队旁文本：`名称`↵`数量`（名称缺失时退化为纯数字）。
        /// 名称优先取游戏里的军队名（已被 <see cref="Core.Military.ArmyRegistry"/> 改成"&lt;城市&gt;军"），
        /// 其次按规则算，最后退化为纯数字 —— 任何一步失败都不会让渲染崩。
        /// </summary>
        internal static string ArmyLabel(Army pArmy)
        {
            try
            {
                if (pArmy == null) return "0";
                int n = pArmy.countUnits();
                if (!Core.Military.ArmyRegistry.MapLabelActive()) return n.ToString();

                string name = null;
                try { name = pArmy.data != null ? pArmy.data.name : null; } catch (System.Exception) { }
                if (string.IsNullOrEmpty(name)) name = Core.Military.ArmyRegistry.LabelOf(pArmy);
                if (string.IsNullOrEmpty(name)) return n.ToString();

                // 名称与数量换行显示（TextMesh 支持 \n，与参考实现一致）
                return name + "\n" + n;
            }
            catch (System.Exception) { return "0"; }
        }

        /// <summary>
        /// 把 `army.countUnits()` … `Int32::ToString()` 整段替换为 `ArmyLabel(army)`。
        /// 消耗栈上同一个 Army、压回一个 string ⇒ **栈形状不变**（后面的 `?? ""` 照常成立）。
        /// 找不到模式就原样返回。
        /// </summary>
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> pInstructions)
        {
            var list = new List<CodeInstruction>(pInstructions);
            try
            {
                if (!Core.Military.ArmyRegistry.MapLabelActive()) return list;

                MethodInfo toStr = typeof(int).GetMethod("ToString", Type.EmptyTypes);
                MethodInfo ourLabel = AccessTools.Method(typeof(PatchArmyLabel), nameof(ArmyLabel));
                if (toStr == null || ourLabel == null) return list;

                for (int i = 0; i < list.Count; i++)
                {
                    CodeInstruction ci = list[i];
                    if (ci.opcode != OpCodes.Callvirt && ci.opcode != OpCodes.Call) continue;
                    MethodInfo mi = ci.operand as MethodInfo;
                    if (mi == null || mi.Name != "countUnits") continue;

                    // 紧随其后（最多再看 4 条）应出现 Int32::ToString()
                    int end = -1;
                    for (int j = i + 1; j < list.Count && j <= i + 4; j++)
                    {
                        if (list[j].opcode != OpCodes.Call) continue;
                        MethodInfo m2 = list[j].operand as MethodInfo;
                        if (m2 != null && m2 == toStr) { end = j; break; }
                    }
                    if (end < 0) continue;

                    var repl = new CodeInstruction(OpCodes.Call, ourLabel);
                    repl.labels.AddRange(ci.labels);          // 保留原标签（跳转目标）
                    list.RemoveRange(i, end - i + 1);
                    list.Insert(i, repl);
                    break;
                }
            }
            catch (System.Exception) { }
            return list;
        }
    }
}

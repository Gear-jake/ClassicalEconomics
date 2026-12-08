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
    ///   · 受 `ArmyRegistry.MapLabelActive()` 门控（经济总开关 + 国家经营 + **用户开关**）：
    ///     关掉时 Prefix 直接放行原逻辑（`isOn` 走原实现 ⇒ 数字恢复原版开发者模式门槛）；
    ///     **Transpiler 一律替换指令**（安装期不看开关），运行时由 `ArmyLabel()` 决定返回
    ///     「名称↵数量」还是纯数字 —— 理由：Harmony 只装一次，若安装期就按开关早退，
    ///     「存成关 → 进游戏 → 再打开开关」这条路径下名称将**永远**不出现。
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
            // 【2026-11-17 排障】默认关闭：王国/军队列表出现「所有行重复最后一行」时，用来隔离
            // 本补丁（它接管 DebugConfig.isOn 与 drawArmies，属于会进 UI 预览渲染的链路）。
            // 配置缺失时**按关闭**处理：本补丁接管 DebugConfig.isOn，宁可少显示也不要误伤
            bool enabled = false;
            try { var c = Models.UnrestConfig.Instance; enabled = c != null && c.ArmyLabelEnabled && !Core.Compat.ModFlags.SteelAtlas; } catch (Exception) { }
            if (!enabled)
            {
                Debug.Log("[ClassicalEconomics] 军队标签补丁：配置已关闭（ArmyLabelEnabled=false），不安装");
                return;
            }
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

                // ③【2026-10-25 用户反馈「现在不显示军队名称」】外交大修（S2）在它自己的
                //   `Visuals.Init()` 里把原版 `armies` 资产的 `draw_call` 换成了它的
                //   `Visuals.DrawArmyFlags`（**只写人数、不写名字**）⇒ 我们上面那个挂在
                //   原版 `drawArmies` 上的 Transpiler **永不执行**，地图上就只剩数字。
                //   它内部同样是 `army.countUnits().ToString()`，栈形状与我们替换的模式一致，
                //   所以对它装**同一套 Transpiler**：显示「原版名 ↵ 数量」，同时保留它的军旗样式
                //   （禁军金边旗、命令着色）。只在检测到外交大修时装，且全程 fail-soft。
                TryPatchDiplomacyOverhaul();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 军队标签安装失败（不影响其它功能）: " + e.Message);
            }
        }

        /// <summary>
        /// 给外交大修的 `DiplomacyOverhaul.Visuals.DrawArmyFlags`（内部私有静态）装同一套 Transpiler。
        /// 反射只走 `AppDomain.CurrentDomain.GetAssemblies()` + `asm.GetType(全名,false)`：
        /// 不 `Assembly.Load`、不 `Type.GetType("第三方")`（门禁 Test-CompatYield / Test-DujYield 锁死）。
        /// </summary>
        private static void TryPatchDiplomacyOverhaul()
        {
            if (!Compat.CompatMode.DujActive) return;
            try
            {
                const string typeName = "DiplomacyOverhaul.Visuals";
                System.Type t = null;
                var asms = System.AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var asm = asms[i];
                    if (asm == null || asm.IsDynamic) continue;
                    try { t = asm.GetType(typeName, false); } catch (System.Exception) { t = null; }
                    if (t != null) break;
                }
                if (t == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 军队标签：外交大修 Visuals 类型未找到，地图上只显示数字");
                    return;
                }
                var m = AccessTools.Method(t, "DrawArmyFlags");
                if (m == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 军队标签：外交大修 DrawArmyFlags 未找到，地图上只显示数字");
                    return;
                }
                new Harmony(HarmonyId + ".duj").Patch(m,
                    transpiler: new HarmonyMethod(typeof(PatchArmyLabel), nameof(Transpiler)));
                Debug.Log("[ClassicalEconomics] 军队标签：外交大修 DrawArmyFlags 也已接管（原版名 + 数量，保留它的军旗样式）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 军队标签：接管外交大修绘制失败（保留纯数字）: " + e.Message);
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
        // 【2026-10-26 用户反馈「大起义很卡」】这方法**每帧每支军队**都会被调一次（它的 DrawArmyFlags 循环），
        // 原来每次都要 n.ToString() + 拼接，两次分配。大起义时军队多 ⇒ 每帧上百次小分配，GC 压力明显。
        // 这里按军队缓存：只有兵力或名字变了才重建字符串，其余帧直接返回缓存引用（零分配）。
        private struct LabelEntry { public int Count; public string Name; public string Text; }
        private static readonly Dictionary<long, LabelEntry> _labelCache = new Dictionary<long, LabelEntry>(256);
        /// <summary>缓存上限：超过就整体丢弃（军队少了以后不该一直占着）。</summary>
        internal const int LabelCacheMax = 512;
        /// <summary>世界卸载时清空（由 AnnualEconomy 的世界收尾调用）。</summary>
        internal static void ClearWorldReferences() { try { _labelCache.Clear(); } catch (System.Exception) { } }
        internal static string ArmyLabel(Army pArmy)
        {
            try
            {
                if (pArmy == null) return "0";
                int n = pArmy.countUnits();
                if (!Core.Military.ArmyRegistry.MapLabelActive())
                {
                    LogFirstCall("门控关闭(MapLabelActive=false)", "-", n.ToString());
                    return n.ToString();
                }

                string name = null;
                try { name = pArmy.data != null ? pArmy.data.name : null; } catch (System.Exception) { }
                string fromRegistry = null;
                if (string.IsNullOrEmpty(name)) { fromRegistry = Core.Military.ArmyRegistry.LabelOf(pArmy); name = fromRegistry; }
                if (string.IsNullOrEmpty(name))
                {
                    LogFirstCall("名称为空 ⇒ 退化为纯数字", "-", n.ToString());
                    return n.ToString();
                }

                // 名称与数量换行显示（TextMesh 支持 \n，与参考实现一致）
                // 【2026-10-26】先查缓存：兵力与名字都没变 ⇒ 直接复用（零分配）
                long key = 0L;
                try { key = pArmy.id; } catch (System.Exception) { }
                LabelEntry hit;
                if (key != 0L && _labelCache.TryGetValue(key, out hit) && hit.Count == n && hit.Name == name) return hit.Text;
                string outText = name + "\n" + n;
                if (key != 0L)
                {
                    if (_labelCache.Count >= LabelCacheMax) _labelCache.Clear();
                    _labelCache[key] = new LabelEntry { Count = n, Name = name, Text = outText };
                }
                LogFirstCall("正常", name, outText);
                return outText;
            }
            catch (System.Exception) { return "0"; }
        }

        private static bool _armyLabelLogged;
        /// <summary>
        /// 【2026-10-19 永久诊断】`ArmyLabel` 的**首次调用**在日志里留一行 —— 用来分辨
        /// "标签没带名称"到底是①门控关了 ②名称为空 ③**这个方法根本没被调用**（= Transpiler 没匹配上）。
        /// 只打一次，不刷屏。
        /// </summary>
        private static void LogFirstCall(string pWhy, string pName, string pOut)
        {
            if (_armyLabelLogged) return;
            _armyLabelLogged = true;
            try
            {
                Debug.Log("[ClassicalEconomics] 军队标签首次调用：" + pWhy
                    + " 名称='" + (pName ?? "null") + "' 输出='" + (pOut ?? "null").Replace("\n", "\\n") + "'");
            }
            catch (System.Exception) { }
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
                // 【2026-10-20 用户要求「军队名称和数字显示改为可选，默认开启」】
                //   这里**故意不看** MapLabelActive()：Harmony 只装一次，装的时候若开关是关的，
                //   指令就不会被替换 ⇒ 之后把开关打开也没用（要重启）。所以一律替换，
                //   开关只在运行时生效：ArmyLabel() 关 ⇒ 返回纯数字；IsOnPrefix 关 ⇒ 放行原门槛。
                //   门禁 tools/Test-ArmyLabelToggle.ps1 断言这句安装期判定必须不存在。
                MethodInfo toStr = typeof(int).GetMethod("ToString", Type.EmptyTypes);
                MethodInfo ourLabel = AccessTools.Method(typeof(PatchArmyLabel), nameof(ArmyLabel));
                if (toStr == null || ourLabel == null) return list;

                int scanned = list.Count;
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
                    // 【永久诊断】匹配成功：日志里留一行，证明"名称路径"装上了
                    LogPatchResult(true, scanned, i);
                    return list;
                }
                // 【永久诊断】**没匹配上** ⇒ 地图上就只会是原版的纯数字 —— 这正是用户反馈的现象，
                // 这行日志让它以后一眼可见（而不是静默退化）。
                LogPatchResult(false, scanned, -1);
            }
            catch (System.Exception) { }
            return list;
        }

        private static bool _patchResultLogged;
        /// <summary>【2026-10-19 永久诊断】Transpiler 是否真的匹配到 `countUnits().ToString()` 并替换成功。</summary>
        private static void LogPatchResult(bool pMatched, int pCount, int pAt)
        {
            if (_patchResultLogged) return;
            _patchResultLogged = true;
            try
            {
                if (pMatched)
                    Debug.Log("[ClassicalEconomics] 军队标签 Transpiler：**已匹配并替换**（原指令数=" + pCount + "，位置=" + pAt + "）⇒ 地图显示 名称↵数量");
                else
                    Debug.LogWarning("[ClassicalEconomics] 军队标签 Transpiler：**未匹配** `countUnits().ToString()`（指令数=" + pCount
                        + "）⇒ 地图上仍是原版纯数字，名称不会出现");
            }
            catch (System.Exception) { }
        }
    }
}

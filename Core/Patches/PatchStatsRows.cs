using System;
using HarmonyLib;
using EconomyMod.Core.Data;
using EconomyMod.Core.Market;
using EconomyMod.Models;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【R4·步骤6】城市窗口统计行：只**加行**（计划书 §五），不自建窗口 —— 完整 UI 重构仍按计划推迟（选项 2）。
    ///
    /// 已核实（反编译 base/CityWindow.cs）：
    /// - 目标方法 <c>internal override void showStatsRows()</c>（L108），内部用 <c>City city = meta_object;</c>（L110）；
    /// - 行 API：<c>showStatRow("founded", city.getFoundedDate(), MetaType.None, -1L, "iconAge")</c>（L122 等）；
    /// - 城市对象来自 protected 属性 <c>meta_object</c>（L14 ⇒ SelectedMetas.selected_city）。
    ///
    /// 因为 <c>meta_object</c>/<c>showStatRow</c> 的可见性依赖基类（protected/internal），本补丁一律走
    /// Harmony <c>AccessTools</c> 反射调用，**不假设可见性**；每一行都独立 try/catch，
    /// 任一行失败不影响原版窗口；开关（specialty_enabled）关闭时不加任何行 ≡ 纯原版。
    /// </summary>
    [HarmonyPriority(Priority.Last)]
    internal static class PatchStatsRows
    {
        /// <summary>【必须登记】由 PatchInstaller.Registry 统一安装。
        /// 修复记录：此前只写 Harmony 特性、未登记 ⇒ 补丁从未安装、城市行永远不显示。</summary>
        // 【已停用·2026-10-13】在 showStatsRows 里追加行会重入它自身（日志被"Postfix 进入"刷屏 ⇒ 栈溢出 ⇒ 打开村镇闪退）。
        // 保留实现供将来改用安全方案，但**禁止重新登记**（见 tools/Test-StatsRows.ps1 的停用断言）。
        internal static void TryInstall()
        {
            try
            {
                var target = AccessTools.Method(typeof(CityWindow), "showStatsRows");
                if (target == null) return;
                new Harmony("ClassicalEconomics.PatchStatsRows").Patch(target,
                    postfix: new HarmonyMethod(typeof(PatchStatsRows), nameof(Postfix)));
                UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows 诊断: 补丁已挂到 CityWindow.showStatsRows");
            }
            catch (System.Exception) { }
        }
        [HarmonyPostfix]
        private static void Postfix(CityWindow __instance)
        {
            UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows 诊断: Postfix 进入");
            try
            {
                if (!UnrestConfig.Instance.SpecialtyEnabled) return;
                var city = GetCity(__instance);
                if (city == null) return;

                var data = CityEconomy.Of(city);
                var def = SpecialtyCatalog.Lookup(CityEconomy.GetSpecialty(city));
                if (def != null)
                {
                    AddRow(__instance, "specialty_row", def.NameKey + " ×" + data.SpecialtyStock, "iconVillages");
                }
                AddRow(__instance, "control_row", UnityEngine.Mathf.RoundToInt(Clamp01(data.Control) * 100f), "iconAge");
                // 【安全重排·2026-10-13】不能调用原版 updateStatsRows()：它内部 SetActive(false→true)，
                // 在我们这个"窗口显示流程中的 postfix"里会重入 OnEnable/重建行池 ⇒ 打开村镇直接闪退（已实测复现）。
                // 改用只做布局计算、不切换激活状态的 LayoutRebuilder（延迟标记，绝不重入）。
                try
                {
                    var selfRt = __instance.transform as UnityEngine.RectTransform;
                    if (selfRt != null)
                    {
                        UnityEngine.UI.LayoutRebuilder.MarkLayoutForRebuild(selfRt);
                        UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows 诊断: 已标记布局重算（安全方式）");
                    }
                }
                catch (System.Exception e)
                {
                    UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows 诊断: 布局重算失败 " + e.GetType().Name + ": " + e.Message);
                }            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows 诊断: 异常 " + e.GetType().Name + ": " + e.Message);
            }
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        /// <summary>取当前城市：meta_object 是 protected 属性 ⇒ 反射读取（失败返回 null）。</summary>
        private static City GetCity(CityWindow w)
        {
            try
            {
                var prop = AccessTools.Property(typeof(CityWindow), "meta_object");
                if (prop == null) return null;
                return prop.GetValue(w, null) as City;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 加一行。**按参数名精确填参**（顺序与默认值都不许猜）——真实签名（由已装模组 EMPIRECRAFT 的
        /// CityWindowPatch.cs 实证）：
        /// showStatRow(string pId, object pValue, string pColor, MetaType pMetaType, long pMetaId,
        ///             bool pColorText, string pIconPath, string pTooltipId, TooltipDataGetter pTooltipData,
        ///             bool pLocalize = true, UnityAction action = null)
        /// 关键点：第 3 参是**颜色**而非 MetaType；且 <c>pLocalize</c> 必须显式传 true，
        /// 否则键不查本地化表（第一版就是因为按位置填参 + pLocalize 取了 bool 默认值 false 而不显示）。
        /// </summary>
        private static void AddRow(CityWindow w, string key, object value, string icon)
        {
            try
            {
                var mi = AccessTools.Method(typeof(CityWindow), "showStatRow")
                         ?? AccessTools.Method(w.GetType(), "showStatRow")
                         ?? AccessTools.Method(w.GetType().BaseType, "showStatRow");
                if (mi == null) return;
                var ps = mi.GetParameters();
                var args = new object[ps.Length];
                for (int i = 0; i < ps.Length; i++)
                {
                    string n = ps[i].Name;
                    object v;
                    switch (n)
                    {
                        case "pId": v = key; break;
                        case "pValue": v = Coerce(value, ps[i].ParameterType); break;
                        case "pColor": v = "#FFD34E"; break;                 // 与原版/参考模组同款暖黄
                        case "pMetaId": v = -1L; break;                      // 原版惯例
                        case "pColorText": v = false; break;
                        case "pIconPath": v = icon; break;
                        case "pLocalize": v = true; break;                   // ★ 必须 true：键要查本地化表
                        case "pTooltipId": v = null; break;
                        case "pTooltipData": v = null; break;
                        case "action": v = null; break;
                        default:
                            v = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
                            break;
                    }
                    args[i] = v;
                }
                mi.Invoke(w, args);
            }
            catch (Exception) { }
        }

        /// <summary>把值强制成目标参数类型（数值 ↔ 字符串互转；失败返回类型默认值）。</summary>
        private static object Coerce(object value, Type target)
        {
            try
            {
                if (value == null) return target.IsValueType ? Activator.CreateInstance(target) : null;
                if (target.IsInstanceOfType(value)) return value;
                if (target == typeof(string)) return value.ToString();
                return Convert.ChangeType(value, target);
            }
            catch (Exception)
            {
                return target.IsValueType ? Activator.CreateInstance(target) : null;
            }
        }
    }
}
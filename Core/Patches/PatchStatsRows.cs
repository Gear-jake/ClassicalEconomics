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
    [HarmonyPatch(typeof(CityWindow), "showStatsRows")]
    internal static class PatchStatsRows
    {
        [HarmonyPostfix]
        private static void Postfix(CityWindow __instance)
        {
            try
            {
                if (!UnrestConfig.Instance.SpecialtyEnabled) return;
                var city = GetCity(__instance);
                if (city == null) return;

                var data = CityEconomy.Of(city);
                var def = SpecialtyCatalog.Lookup(CityEconomy.GetSpecialty(city));
                if (def != null)
                {
                    AddRow(__instance, "specialty_row", data.SpecialtyStock, "iconVillages");
                }
                AddRow(__instance, "control_row", UnityEngine.Mathf.RoundToInt(Clamp01(data.Control) * 100f), "iconAge");
            }
            catch (Exception) { }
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

        /// <summary>加一行：参数按目标方法的真实签名填充（第 2 参做数值/字符串强制转换），失败静默。</summary>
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
                if (ps.Length > 0) args[0] = key;
                if (ps.Length > 1) args[1] = Coerce(value, ps[1].ParameterType);
                for (int i = 2; i < ps.Length; i++)
                {
                    var pt = ps[i].ParameterType;
                    if (pt == typeof(long)) args[i] = -1L;                       // 原版惯例：-1L
                    else if (pt.IsValueType) args[i] = Activator.CreateInstance(pt);
                    else args[i] = null;
                }
                if (ps.Length > 4) args[4] = icon;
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
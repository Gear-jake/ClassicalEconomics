using HarmonyLib;
using NeoModLoader.General;
using System;
using EconomyMod.Models;
using EconomyMod.Core.Data;
using EconomyMod.Core.Market;

namespace EconomyMod.Core.Patches
{
    /// <summary>【R4】城市窗口加两行：特产 / 控制力（2026-10-14 重做，依据帝国盒子 CityWindowPatch 实证）。
    /// 加行本身安全（帝国盒子连加几十行含循环都不递归）；红线见 docs/patches.md 第 9 节。</summary>
    internal static class PatchStatsRows
    {
        internal static void TryInstall()
        {
            try
            {
                var target = AccessTools.Method(typeof(CityWindow), "showStatsRows");
                if (target == null) return;
                new Harmony("ClassicalEconomics.PatchStatsRows").Patch(target,
                    postfix: new HarmonyMethod(typeof(PatchStatsRows), nameof(Postfix)));
                UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 补丁已挂（纯 Postfix）");
            }
            catch (System.Exception e) { UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 安装失败 " + e.Message); }
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(CityWindow __instance)
        {
            try
            {
                if (!UnrestConfig.Instance.SpecialtyEnabled) return;
                var city = GetCity(__instance);
                if (city == null) return;
                var data = CityEconomy.Of(city);
                var def = SpecialtyCatalog.Lookup(CityEconomy.GetSpecialty(city));
                if (def != null) AddRow(__instance, Localized("specialty_row", "特产"), def.NameKey + " ×" + data.SpecialtyStock, "iconVillages");
                AddRow(__instance, Localized("control_row", "控制力"), UnityEngine.Mathf.RoundToInt(Clamp01(data.Control) * 100f) + "%", "iconAge");
            }
            catch (System.Exception e) { UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 异常 " + e.GetType().Name + ": " + e.Message); }
        }

        private static string Localized(string pKey, string pFallback)
        {
            try { string v = LM.Get(pKey); if (string.IsNullOrEmpty(v) || v == pKey) return pFallback; return v; }
            catch (System.Exception) { return pFallback; }
        }

        private static float Clamp01(float v) { if (v < 0f) return 0f; if (v > 1f) return 1f; return v; }

        private static City GetCity(CityWindow w)
        {
            try { var p = AccessTools.Property(typeof(CityWindow), "meta_object"); if (p == null) return null; return p.GetValue(w, null) as City; }
            catch (System.Exception) { return null; }
        }

        private static void AddRow(CityWindow w, string label, object value, string icon)
        {
            try
            {
                // 【2026-10-14 修歧义】AccessTools.Method(type,"showStatRow") 会抛 AmbiguousMatchException：
                // 原版 StatsWindow 上有两个重载（7 参与 10 参含颜色，见 decomp/StatsWindow.cs L84/L89）。
                // 这里手工枚举并按"含 pColor 参数"挑出带颜色的那个（参数最多者），彻底避开歧义。
                System.Reflection.MethodInfo mi = null;
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                foreach (var ty in new[] { typeof(CityWindow), w.GetType(), w.GetType().BaseType, typeof(StatsWindow) })
                {
                    if (ty == null) continue;
                    foreach (var cand in ty.GetMethods(flags))
                    {
                        if (cand.Name != "showStatRow") continue;
                        var cps = cand.GetParameters();
                        bool hasColor = false;
                        for (int k = 0; k < cps.Length; k++) if (cps[k].Name == "pColor") { hasColor = true; break; }
                        if (!hasColor) continue;
                        if (mi == null || cps.Length > mi.GetParameters().Length) mi = cand;
                    }
                    if (mi != null) break;
                }
                if (mi == null) return;
                var ps = mi.GetParameters(); var args = new object[ps.Length];
                for (int i = 0; i < ps.Length; i++)
                {
                    switch (ps[i].Name)
                    {
                        case "pId": args[i] = label; break;
                        case "pValue": args[i] = Coerce(value, ps[i].ParameterType); break;
                        case "pColor": args[i] = "#FFD34E"; break;
                        case "pMetaId": args[i] = -1L; break;
                        case "pColorText": args[i] = false; break;
                        case "pIconPath": args[i] = icon; break;
                        case "pLocalize": args[i] = false; break;
                        case "pTooltipId": args[i] = null; break;
                        case "pTooltipData": args[i] = null; break;
                        case "action": args[i] = null; break;
                        default: args[i] = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null; break;
                    }
                }
                mi.Invoke(w, args);
                UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 已加行 " + label + " = " + value);
            }
            catch (System.Exception e) { UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 加行失败 " + label + " —— " + e.GetType().Name + ": " + e.Message); }
        }

        private static object Coerce(object value, Type target)
        {
            try
            {
                if (value == null) return target.IsValueType ? Activator.CreateInstance(target) : null;
                if (target.IsInstanceOfType(value)) return value;
                if (target == typeof(string)) return value.ToString();
                return Convert.ChangeType(value, target);
            }
            catch (System.Exception) { return target.IsValueType ? Activator.CreateInstance(target) : null; }
        }
    }
}
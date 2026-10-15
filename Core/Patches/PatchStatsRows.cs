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
            // 【2026-10-15 重写期停用】不再往原版城市窗口追加行（会波及原版射线/滚动结构）。
            // 城市信息改由我们自己的「城市详情」窗口呈现。
            return;
            try
            {
                // 【2026-10-14 关键修正】必须用 DeclaredMethod 取 CityWindow **自己声明/override** 的那个：
                // AccessTools.Method 会解析到基类 StatsWindow.showStatsRows ⇒ 补丁挂错方法、
                // 城市窗口的 override 永远不触发我们的代码（日志里"既没有已加行也没有失败"就是这个症状）。
                var target = AccessTools.DeclaredMethod(typeof(CityWindow), "showStatsRows")
                             ?? AccessTools.Method(typeof(CityWindow), "showStatsRows");
                UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 目标方法 = " + (target != null ? target.DeclaringType.Name + "." + target.Name : "null"));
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
                UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: Postfix 进入");
                if (!UnrestConfig.Instance.SpecialtyEnabled) { UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 开关 specialty_enabled=false ⇒ 跳过"); return; }
                var city = GetCity(__instance);
                if (city == null) { UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 取城市失败（meta_object 反射为 null）"); return; }
                var data = CityEconomy.Of(city);
                var def = SpecialtyCatalog.Lookup(CityEconomy.GetSpecialty(city));
                // 【2026-10-14】特产行改为**总是**出现（此前 def==null 就整行跳过 ⇒ 该城看不出我们加过行）。
                // 名称走本地化（缺键回退到键名），并把原始特产 id 打进日志便于核对分配是否生效。
                string spName = def != null ? Localized(def.NameKey, def.Id) : Localized("specialty_none", "未分配");
                AddRow(__instance, Localized("specialty_row", "特产"),
                       spName + " ×" + data.SpecialtyStock, "iconVillages");
                UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 特产行 raw=" + (CityEconomy.GetSpecialty(city) ?? "<空>") + " 名称=" + spName + " 库存=" + data.SpecialtyStock);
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
                var rowObj = mi.Invoke(w, args);

                // 【2026-10-14 位置诊断】打印这一行的屏幕像素位置/尺寸，与容器可视矩形对比 ⇒ 判断是否画在框外。
                try
                {
                    var rowC = rowObj as UnityEngine.Component;
                    // 【2026-10-14 最终修复】实机日志：行在容器内、尺寸正常、位置正常，但 激活=False
                    // ⇒ 原版在窗口显示时已激活完所有行，追加的行无人激活 ⇒ 永不渲染。只激活本行。
                    if (rowC != null && !rowC.gameObject.activeSelf)
                    {
                        rowC.gameObject.SetActive(true);
                        UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 已激活本行 [" + label + "]");
                    }
                    var rrt = rowC != null ? rowC.transform as UnityEngine.RectTransform : null;
                    var cprop2 = AccessTools.Property(typeof(StatsWindow), "stats_rows_container");
                    var cobj2 = cprop2 != null ? cprop2.GetValue(w, null) as UnityEngine.Component : null;
                    var crt2 = cobj2 != null ? cobj2.transform as UnityEngine.RectTransform : null;
                    var winRt = w.transform as UnityEngine.RectTransform;
                    UnityEngine.Vector2 screen = rrt != null
                        ? UnityEngine.RectTransformUtility.WorldToScreenPoint(null, rrt.position)
                        : UnityEngine.Vector2.zero;
                    UnityEngine.Vector2 cscreen = crt2 != null
                        ? UnityEngine.RectTransformUtility.WorldToScreenPoint(null, crt2.position)
                        : UnityEngine.Vector2.zero;
                    UnityEngine.Debug.Log(string.Format(
                        "[ClassicalEconomics] StatsRows: 行位置 [{0}] 屏幕=({1:F0},{2:F0}) rect={3:F0}x{4:F0} anchored={5} sizeDelta={6} 激活={7} | 容器 子物体={8} rect={9:F0}x{10:F0} 屏幕=({11:F0},{12:F0}) | 窗口rect={13:F0}x{14:F0}",
                        label, screen.x, screen.y,
                        rrt != null ? rrt.rect.width : -1f, rrt != null ? rrt.rect.height : -1f,
                        rrt != null ? rrt.anchoredPosition.ToString() : "无",
                        rrt != null ? rrt.sizeDelta.ToString() : "无",
                        rowC != null ? rowC.gameObject.activeSelf.ToString() : "无",
                        cobj2 != null ? cobj2.transform.childCount : -1,
                        crt2 != null ? crt2.rect.width : -1f, crt2 != null ? crt2.rect.height : -1f,
                        cscreen.x, cscreen.y,
                        winRt != null ? winRt.rect.width : -1f, winRt != null ? winRt.rect.height : -1f));
                }
                catch (System.Exception e2)
                {
                    UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 位置诊断失败 " + e2.Message);
                }
                UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 已加行 " + label + " = " + value);
                // 【2026-10-14 可见性修复】行已加入容器，但原版布局在本帧已算完 ⇒ 追加的行不参与布局、看不见。
                // 用纯布局重算（LayoutRebuilder）立即重排容器：不切换激活状态、不调用 updateStatsRows，
                // 因此不会像 SetActive(false→true) 那样重入 showStatsRows（那才是此前闪退的原因）。
                try
                {
                    var cprop = AccessTools.Property(typeof(StatsWindow), "stats_rows_container");
                    var cobj = cprop != null ? cprop.GetValue(w, null) as UnityEngine.Component : null;
                    var crt = cobj != null ? cobj.transform as UnityEngine.RectTransform : null;
                    if (crt != null)
                    {
                        // 【2026-10-14 逐级重排】只重排容器不够：其实测容器 rect 仅 210x117（=9 行 ×13），
                    // 我们新增的第 10 行落在容器下缘之外（屏幕 y 差 181px）被裁掉。
                    // 沿父链逐级 ForceRebuildLayoutImmediate，让父级滚动内容把新行算进高度。
                    var walk = crt;
                    int depth = 0;
                    while (walk != null && depth < 5)
                    {
                        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(walk);
                        UnityEngine.Debug.Log(string.Format(
                            "[ClassicalEconomics] StatsRows: 重排第{0}级 {1} rect={2:F0}x{3:F0}",
                            depth, walk.name, walk.rect.width, walk.rect.height));
                        walk = walk.parent as UnityEngine.RectTransform;
                        depth++;
                    }
                        UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 已重排容器布局（ForceRebuildLayoutImmediate）");
                    }
                    else
                    {
                        UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 未取到 content_stats 容器（无法重排）");
                    }
                }
                catch (System.Exception e)
                {
                    UnityEngine.Debug.Log("[ClassicalEconomics] StatsRows: 重排失败 " + e.GetType().Name + ": " + e.Message);
                }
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

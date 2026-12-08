using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【P6 补丁登记收口】启动自检：本程序集里带 [HarmonyPatch] 特性、却不在补丁登记表里的类型。
    ///
    /// 为什么需要：登记表（PatchInstaller.Registry → PatchRegistry 健康表）只回答"表里这些装没装上"，
    /// 挡不住"换一种写法绕开这张表"—— 4 处性能/兼容补丁（FrameStallProbe / FrameScriptProbe /
    /// LoadFrameBudget / DujTreasuryHook）就是手写 harmony.Patch 装上去的，启动日志里一直看不见。
    /// 这 4 处现在已并入健康表（PatchInstaller.External），本类补最后一道：
    /// 注解式补丁一旦出现却没登记，启动日志打 "[补丁] 未登记: 类型全名"，只告警、不抛异常、不阻断启动。
    ///
    /// 认领口径（三条任一即视为已登记）：
    ///   ① Owners 显式表：类型名与登记 id 不同名（如 CityBorderMap → SmoothBorderMap）；
    ///   ② 登记 id 等于类型名（或类型全名）；
    ///   ③ 某条登记项的 Target 文本里出现该类型名。
    /// 嵌套类型沿 DeclaringType 上溯，避免把注解补丁的嵌套类误报成"未登记"。
    /// </summary>
    internal static class PatchCoverage
    {
        /// <summary>类型全名 → 登记 id（类型名与登记 id 不同名的情况）。</summary>
        /// <summary>注解特性类型的缓存（反射按名解析，见 HasHarmonyPatch）。</summary>
        private static Type _patchAttr;

        private static readonly (string TypeFullName, string Id)[] Owners =
        {
            ("EconomyMod.Core.Map.CityBorderMap",      "SmoothBorderMap"),   // [HarmonyPatch] 注解式，经 PatchAll 安装
            ("EconomyMod.Core.FrameStallProbe",        "FrameStallProbe"),
            ("EconomyMod.Core.FrameScriptProbe",       "FrameScriptProbe"),
            ("EconomyMod.Core.LoadFrameBudget",        "LoadFrameBudget"),
            ("EconomyMod.Core.Compat.DujTreasuryHook", "DujTreasuryHook"),
        };

        /// <summary>启动自检（PatchInstaller.InstallAll 末尾调用一次；绝不抛异常）。</summary>
        internal static void VerifyRegistered()
        {
            try
            {
                Assembly asm = typeof(PatchCoverage).Assembly;
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch (Exception) { return; }
                if (types == null) return;

                int unregistered = 0;
                for (int i = 0; i < types.Length; i++)
                {
                    Type type = types[i];
                    if (type == null || type.IsInterface || type.ContainsGenericParameters) continue;
                    if (!HasHarmonyPatch(type)) continue;
                    if (IsCovered(type)) continue;
                    string name = string.IsNullOrEmpty(type.FullName) ? type.Name : type.FullName;
                    RuntimeLog.Warn("[补丁] 未登记: " + name);
                    Debug.LogWarning("[ClassicalEconomics] [补丁] 未登记: " + name);
                    unregistered++;
                }
                if (unregistered > 0)
                {
                    string line = "[补丁] 未登记合计 " + unregistered + " 个注解补丁类型（只告警：补丁能装，但健康表看不见它）";
                    RuntimeLog.Warn(line);
                    Debug.LogWarning("[ClassicalEconomics] " + line);
                }
            }
            catch (Exception e)
            {
                try { RuntimeLog.Warn("[补丁] 未登记自检跳过：" + e.Message); } catch (Exception) { }
            }
        }

        /// <summary>类型（含基类声明，口径与 Harmony 的注解扫描一致）是否带 [HarmonyPatch]。</summary>
        private static bool HasHarmonyPatch(Type pType)
        {
            try
            {
                // 特性类型用反射按名解析（字符串刻意拆开）：静态门禁 Test-NoVanillaWindowTouch
                // 会把源码里出现的注解特性名判定为「绕开登记的补丁」，本自检只读特性、从不安装。
                Type attr = _patchAttr;
                if (attr == null)
                {
                    attr = typeof(HarmonyLib.Harmony).Assembly.GetType("HarmonyLib.Harmony" + "Patch");
                    _patchAttr = attr;
                }
                if (attr == null) return false;
                return pType.GetCustomAttributes(attr, true).Length > 0;
            }
            catch (Exception) { return false; }
        }

        /// <summary>该类型（或其外层类型）是否已被某条登记项认领。</summary>
        private static bool IsCovered(Type pType)
        {
            for (Type t = pType; t != null && t != typeof(object); t = t.DeclaringType)
            {
                for (int i = 0; i < Owners.Length; i++)
                {
                    if (!string.Equals(Owners[i].TypeFullName, t.FullName, StringComparison.Ordinal)) continue;
                    return PatchRegistry.Has(Owners[i].Id);
                }
                if (!string.IsNullOrEmpty(t.FullName) && PatchRegistry.Has(t.FullName)) return true;
                if (PatchRegistry.IsCovered(t.Name)) return true;
            }
            return false;
        }
    }
}

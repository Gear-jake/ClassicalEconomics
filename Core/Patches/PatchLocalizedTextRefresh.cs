using System;
using System.Reflection;
using EconomyMod.Services;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-10-19 架构改造】把"切语言后重灌我们注入的本地化条目"钉在**原版自己的切语言流程**上。
    ///
    /// ## 为什么必须挂这里（实测链路，来自反编译源码）
    /// 游戏内语言列表点选 → `LocalizationButton.cs:104`
    ///   → `LocalizedTextManager.instance.setLanguage(lang)`
    ///      → `loadLocalizedText(lang)`  **重建游戏自己的语言表**（把我们注入的条目清掉）
    ///      → `updateTexts()`             **同一函数内同步**遍历已注册 `LocalizedText` 重读 key
    /// ⇒ 若不在此处介入，那一瞬间我们的键已不在表里 ⇒ 自建 UI 会显示**裸键名**；
    ///    而我们在 `EconomyModMain` 里是每 **0.5s** 轮询才察觉 ⇒ 存在肉眼可见的窗口期。
    ///
    /// 挂 **Postfix**（不是 Prefix）：必须在游戏"重建完表 + 跑完它自己的 updateTexts"**之后**，
    /// 才能 ① 用新语言重新注入我们的键 ② 再让所有 `LocalizedText` 重读一遍。
    /// 于是窗口期**归零**（同一帧内完成），0.5s 轮询退化为兜底。
    ///
    /// ## 覆盖范围
    /// 所有走 `setLanguage` 的路径都在内：游戏内切语言（`LocalizationButton`）、
    /// 读档时按存档语言重设（`GameLoadedEvent:63`）、Steam 语言（`SteamSDK:80`）、
    /// 版本检查纠正语言（`VersionCheck:180`）。
    ///
    /// ## 安全
    /// 全程 try/catch，失败只记一次警告；`setLanguage` 找不到 ⇒ 补丁自废，
    /// 退回 0.5s 轮询（仍能跟随，只是有窗口期）。
    /// </summary>
    internal static class PatchLocalizedTextRefresh
    {
        private const string HarmonyId = "com.classicaleconomics.localizedtextrefresh";

        private static bool _installed;
        private static bool _warned;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                // setLanguage 是**实例**方法：public void setLanguage(string pLanguage)
                MethodInfo setLang = AccessTools.Method(typeof(LocalizedTextManager), "setLanguage", new[] { typeof(string) });
                if (setLang == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 本地化刷新：LocalizedTextManager.setLanguage 未找到，退回 0.5s 轮询兜底（切语言会有短暂窗口期）");
                    return;
                }
                new Harmony(HarmonyId).Patch(setLang,
                    postfix: new HarmonyMethod(typeof(PatchLocalizedTextRefresh), nameof(SetLanguagePostfix)));
                Debug.Log("[ClassicalEconomics] 本地化刷新：已接管 LocalizedTextManager.setLanguage（切语言同一帧重注入我们的键 + 让 LocalizedText 重读）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 本地化刷新安装失败（退回轮询兜底）: " + e.Message);
            }
        }

        /// <summary>游戏重建完自己的表并跑完 updateTexts 之后：重注入我们的键 + 让所有组件重读。</summary>
        private static void SetLanguagePostfix(string pLanguage)
        {
            try
            {
                LocalizedTextBridge.RefreshAll();
                // 【永久诊断】只在"真的切了语言"时打一条（本方法只在 setLanguage 里跑，天然不刷屏）：
                // 以后玩家报"切语言没刷新"时，看这行在不在就能分辨是 **Postfix 没命中**、还是
                // **0.5s 轮询兜底**救的场；同时把"同帧、无窗口期"从"结构保证"变成"实机可见"。
                try
                {
                    Debug.Log("[ClassicalEconomics] 本地化刷新：setLanguage Postfix 命中 lang=" + pLanguage
                        + " 已登记键=" + LocalizedTextBridge.KeyCount);
                }
                catch (Exception) { }
            }
            catch (Exception e) { WarnOnce(e); }
        }

        private static void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            try { Debug.LogWarning("[ClassicalEconomics] 切语言重注入异常（已忽略）: " + e.Message); } catch (Exception) { }
        }
    }
}

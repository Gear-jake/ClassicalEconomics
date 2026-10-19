using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.Services
{
    /// <summary>
    /// 【2026-10-19 架构改造】把我们自建 UI 的静态文案接到**原版的本地化组件**上。
    ///
    /// ## 为什么不能只挂组件（实测前提，来自反编译源码）
    /// 原版 `LocalizedText.updateText()` 读的是**游戏自己的表**（`LocalizedTextManager.getText(key)`），
    /// 不是我们的 `Locales/*.json`；而切语言时 `LocalizedTextManager.setLanguage()` 会
    /// `loadLocalizedText()` **重建游戏表**（把我们注入的条目清掉），并**在同一函数内同步**调
    /// `updateTexts()`（遍历所有已注册 `LocalizedText` 重读 key）。
    /// ⇒ 那一刻我们的键已不在表里，组件会显示**裸键名**。
    ///
    /// ## 所以正确形态 = 组件（key 归组件所有）+ 一处通用"重注入 + updateTexts()"
    ///   · 静态 key 文本：`UIHelpers.AttachLocalized(text, key)` ⇒ 不再手写 `Text.text`、不再每处挂刷新钩子；
    ///   · 切语言：`PatchLocalizedTextRefresh` 在 `setLanguage` 上挂 **Postfix** ⇒ 游戏重建完自己的表后
    ///     **同一帧立刻** `RefreshAll()`（重注入 → `updateTexts()`）⇒ 裸键名窗口期归零；
    ///   · 0.5s 轮询（`EconomyModMain`）保留为兜底；
    ///   · **动态拼接**文本（名牌 `名字+数值`、表格运行时串）保持"取 locale 字符串 + 自己拼"✓
    ///     —— 那类本来就不该由组件拥有。
    ///
    /// ## 幂等
    /// 重注入用 `LocalizedTextManager.add(key, value, pReplace: true, …)` ⇒ 反复调用只是覆盖同值，
    /// 不会像 `pReplace:false` 那样刷 "Already exists" 错误日志。键集合是 HashSet，重复注册无副作用。
    /// </summary>
    internal static class LocalizedTextBridge
    {
        /// <summary>我们自己拥有的 UI 键（挂了 `LocalizedText` 的那些）。只增不减，进程内有效。</summary>
        private static readonly HashSet<string> _keys = new HashSet<string>();

        /// <summary>最近一次注入的键计数（供日志/诊断）。</summary>
        internal static int KeyCount { get { return _keys.Count; } }

        /// <summary>本进程是否已经注入过至少一次（供门禁/日志判断）。</summary>
        internal static bool Injected { get; private set; }

        /// <summary>登记一个由组件驱动的键（`AttachLocalized` 会调）。</summary>
        internal static void Register(string pKey)
        {
            if (string.IsNullOrEmpty(pKey)) return;
            try { _keys.Add(pKey); } catch (Exception) { }
        }

        /// <summary>
        /// 把登记过的键按**当前语言**注入游戏本地化表（幂等，覆盖式）。
        /// 另外把第 1 批给时代/法典/富国强兵特质注入的那些键也一并覆盖 ——
        /// 否则切一次语言，特质名/描述会回到旧语言（它们也是注入进游戏表的）。
        /// </summary>
        internal static void InjectAll()
        {
            try
            {
                if (LocalizedTextManager.instance == null) return;
                foreach (var key in _keys)
                    AddOne(key);
                // 特质名/描述 + 时代名/分组名（键名 = 特质 id 与 id + "_info"）
                AddOne("era_name");
                var traits = AssetManager.traits != null ? AssetManager.traits.list : null;
                if (traits != null)
                {
                    for (int i = 0; i < traits.Count; i++)
                    {
                        var t = traits[i];
                        if (t == null || t.group_id != "ClassicalEra") continue;
                        if (!string.IsNullOrEmpty(t.special_locale_id)) AddOne(t.special_locale_id);
                        if (!string.IsNullOrEmpty(t.special_locale_description)) AddOne(t.special_locale_description);
                    }
                }
                AddOne("trait_group_classical_era");
                Injected = true;
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 本地化注入失败（不影响功能）: " + e.Message); } catch (Exception) { }
            }
        }

        private static void AddOne(string pKey)
        {
            if (string.IsNullOrEmpty(pKey)) return;
            try
            {
                string v = LocalizationService.Get(pKey);
                if (string.IsNullOrEmpty(v)) return;
                // pReplace: true ⇒ 覆盖式，幂等（false 会在重复键上刷 error 日志）
                LocalizedTextManager.add(pKey, v, true, "ClassicalEconomics", false);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 【切语言唯一入口】重注入 + 让**全部**已注册 `LocalizedText`（含原版的）重读自己的 key。
        /// `updateTexts()` 是原版 public static，直接调即可 —— 不需要我们逐个窗口写刷新钩子。
        /// </summary>
        internal static void RefreshAll()
        {
            try
            {
                InjectAll();
                LocalizedTextManager.updateTexts();
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 本地化刷新失败（不影响功能）: " + e.Message); } catch (Exception) { }
            }
        }

        /// <summary>
        /// 给一个 Text 挂上原版 `LocalizedText` 并把 key 交给它（此后文案由**游戏**驱动刷新）。
        /// 失败时返回 false，调用方可以退回"自己取词写 text"的老路径（兜底，不炸 UI）。
        /// </summary>
        internal static bool Attach(Text pText, string pKey)
        {
            if (pText == null || string.IsNullOrEmpty(pKey)) return false;
            try
            {
                var lt = pText.GetComponent<LocalizedText>();
                if (lt == null) lt = pText.gameObject.AddComponent<LocalizedText>();
                if (lt == null) return false;
                Register(pKey);
                lt.setKeyAndUpdate(pKey);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}

using System;
using System.Reflection;
using EconomyMod.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【名牌 GDP】在原版**国家 / 城市铭牌**上追加 GDP（2026-10-18）。
    ///
    /// ## 用户要求（原话）
    /// 「学经济新生在国家和城市铭牌上加上 gdp，注意所有显示条件，当不显示名牌的时候不显示 gdp，
    ///   显示国家的时候显示国家 gdp，显示城市的时候显示城市 gdp」
    ///
    /// ## 参考实现（0.22 DLC / build 558，逐行核对过）
    /// `政治经济文化dlc\Code\更好的显示生物信息\BetterCreatureInfo.cs` 的 `MapTextMoneyPatch`：
    /// **Postfix 挂在原版写文本那一步**（0.22 的 `MapText.showTextKingdom` / `showTextCity`），
    /// 用稳定标记 `"  |  "` 截断重建（幂等），并守卫"还没装载完 ⇒ 不显示"（防读档后显示 0）。
    /// 学员说明：DLC 的 `国家铭牌金钱 / 城市铭牌金钱` 只是设置页登记名，实现就在那个文件里。
    ///
    /// ## build 719 的对应点（已逐行核对 `ilspy\decomp\base`）
    ///   · `MapText` → **`NameplateText`**；`showTextKingdom(Kingdom, Vector2)` 在 decomp L329、
    ///     `showTextCity(City, Vector2)` 在 L480 —— 两者都是 internal（本工程
    ///     build 走 `Assembly-CSharp-Publicized.dll` 引用，与 NML 游戏内编译同源，见 build_local.ps1）。
    ///   · 文本落在**私有** `_text_name`（`UnityEngine.UI.Text`，decomp L91）—— 用反射取一次并缓存。
    ///   · 「名牌显不显示」= `Zones.showMapNames()`；当前模式 = `Zones.getForcedMapMode()` 优先，
    ///     否则 `getCurrentMapBorderMode()`（None ⇒ 原版当 City）。
    ///
    /// ## 为什么用 Postfix（而不是 Transpiler / 自建名牌）
    ///   · Transpiler 要改的是一行 `setText(text, pPosition)` 之前的**字符串拼接**，命中面窄且脆；
    ///   · 自建名牌要自己管画布/池化/重叠剔除，等于复制原版，且**任何**显示条件都可能与原版漂移 ——
    ///     而用户的核心要求恰恰是"所有显示条件跟着名牌走"；
    ///   · Postfix 只在原版"写完文本"之后改文本 ⇒ 名牌关掉时原版根本不进这两个方法，
    ///     我们的代码自然也不会跑（**结构上**保证"不显示名牌就不显示 GDP"）。
    ///
    /// ## 每帧性能（名牌是每帧路径）
    ///   · 每帧只做：一次 `is_mini` 读 + 一次标记 `IndexOf`（短串、无分配）+ 需要变时一次拼接；
    ///   · **文本没变就一个字符都不写**（`_old_text` 缓存 ⇒ 不写就不会触发 `preferredWidth`
    ///     重算与 `LayoutRebuilder`，也就不会每帧产生垃圾）；
    ///   · GDP 取值零计算（字典查表 / 字段读，见 NameplateGdp），没有全量扫描。
    ///
    /// ## 安全承诺（与参考实现同款）
    ///   · 只改 `Text.text` 一个字段，不新建 GameObject、不动画布、不动布局容器；
    ///   · 全程 try/catch，**失败只记一次日志**（不刷屏）并退回原版文本，绝不炸渲染；
    ///   · `_text_name` 反射取不到 ⇒ 补丁自废（只在安装时记一条警告），原版显示不受影响。
    /// </summary>
    internal static class PatchNameplateGdp
    {
        private const string HarmonyId = "com.classicaleconomics.nameplategdp";

        private static bool _installed;

        /// <summary>`NameplateText._text_name`（私有字段）缓存；null = 取不到（补丁自废）。</summary>
        private static FieldInfo _textField;

        /// <summary>失败日志只打一次（名牌每帧都会进，不节流会刷屏）。</summary>
        private static bool _warned;

        /// <summary>幂等安装；由 PatchInstaller 首帧调用（单点失败不影响其余补丁）。</summary>
        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                _textField = AccessTools.Field(typeof(NameplateText), "_text_name");
                if (_textField == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 名牌 GDP：NameplateText._text_name 未找到，GDP 后缀停用（原版名牌不受影响）");
                    return;
                }

                MethodInfo kingdom = AccessTools.Method(typeof(NameplateText), "showTextKingdom");
                MethodInfo city = AccessTools.Method(typeof(NameplateText), "showTextCity");
                if (kingdom == null || city == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 名牌 GDP：showTextKingdom/showTextCity 未找到，GDP 后缀停用（原版名牌不受影响）");
                    return;
                }

                var h = new Harmony(HarmonyId);
                h.Patch(kingdom, postfix: new HarmonyMethod(typeof(PatchNameplateGdp), nameof(KingdomPostfix)));
                h.Patch(city, postfix: new HarmonyMethod(typeof(PatchNameplateGdp), nameof(CityPostfix)));
                Debug.Log("[ClassicalEconomics] 名牌 GDP：已接管 NameplateText.showTextKingdom / showTextCity（国家模式显国家 GDP，城市模式显城市 GDP，名牌关闭时不显示）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 名牌 GDP 安装失败（不影响其它功能）: " + e.Message);
            }
        }

        /// <summary>国家铭牌：当前地图模式 = Kingdom 时追加**国家 GDP**。</summary>
        private static void KingdomPostfix(NameplateText __instance, Kingdom pMetaObject)
        {
            try { Apply(__instance, pMetaObject, null, true); }
            catch (Exception e) { WarnOnce(e); }
        }

        /// <summary>城市铭牌：当前地图模式 = City 时追加**城市 GDP**。</summary>
        private static void CityPostfix(NameplateText __instance, City pMetaObject)
        {
            try { Apply(__instance, null, pMetaObject, false); }
            catch (Exception e) { WarnOnce(e); }
        }

        /// <summary>
        /// 追加/修正 GDP 后缀（幂等）。判据全部收口在 <see cref="NameplateGdp.SuffixFor"/>：
        /// 名牌未显示 ⇒ null（不改文本）；模式不是本国/本城 ⇒ null；数据缺失 ⇒ null。
        /// </summary>
        private static void Apply(NameplateText pInstance, Kingdom pKingdom, City pCity, bool pIsKingdom)
        {
            if (pInstance == null) return;

            // 【条件⓪】原版"只显示旗帜"模式（map_names 选项 = 1）：文本本来就是空的，
            // 往里塞 GDP 会变成"光秃秃一个数字"。参考实现同样只管完整名牌 —— 这里显式跳过。
            if (pInstance.is_mini) return;

            var text = _textField != null ? _textField.GetValue(pInstance) as Text : null;
            if (text == null) return;

            string current = text.text;
            if (string.IsNullOrEmpty(current)) return;

            string suffix = NameplateGdp.SuffixFor(pKingdom, pCity, pIsKingdom);

            // 已经是目标状态 ⇒ 一个字符都不写（避免每帧触发 preferredWidth 重算 / 布局重建）
            if (suffix != null && current.EndsWith(suffix, StringComparison.Ordinal)) return;

            // 幂等重建：先摘掉上一次加的 GDP 段（数字变了要替换，模式切走要清掉）
            int idx = NameplateGdp.MarkerIndex(current);
            if (idx >= 0) current = current.Substring(0, idx);

            // 该对象此刻不该显示 GDP（名牌关掉 / 模式不符 / 无数据）：
            // 只有当文本里确实残留了我们的标记才写回（否则不写，保持零分配、零布局抖动）
            if (suffix == null)
            {
                if (idx >= 0) text.text = current;
                return;
            }

            text.text = current + suffix;
        }

        private static void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            try { Debug.LogWarning("[ClassicalEconomics] 名牌 GDP 渲染异常（已忽略，原版文本不受影响）: " + e.Message); }
            catch (Exception) { }
        }
    }
}

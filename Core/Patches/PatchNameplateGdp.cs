using System;
using System.Reflection;
using EconomyMod.Core;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【名牌 GDP】在原版**国家 / 城市铭牌**上追加 GDP。
    ///
    /// ## 用户要求（原话）
    /// 「学经济新生在国家和城市铭牌上加上 gdp，注意所有显示条件，当不显示名牌的时候不显示 gdp，
    ///   显示国家的时候显示国家 gdp，显示城市的时候显示城市 gdp」
    ///
    /// ## 参考实现（0.22 DLC / build 558，逐行核对过）
    /// `政治经济文化dlc\Code\更好的显示生物信息\BetterCreatureInfo.cs` 的 `MapTextMoneyPatch`：
    /// 挂在原版写文本那一步、用稳定标记截断重建（幂等）、守卫"还没装载完 ⇒ 不显示"。
    ///
    /// ## build 719 的对应点（已逐行核对 `ilspy\decomp\base`）
    ///   · `MapText` → **`NameplateText`**；`showTextKingdom(Kingdom, Vector2)` decomp L329、
    ///     `showTextCity(City, Vector2)` decomp L480（都是 internal —— 本工程 build 走
    ///     `Assembly-CSharp-Publicized.dll` 引用，与 NML 游戏内编译同源，见 build_local.ps1）；
    ///   · 两个方法最后都调到**私有** `setText(string pNewText, Vector3 pPos, int pAdditionalWidth = 10)`
    ///     （decomp L569）——**文本与底板宽度都在这里落地**；
    ///   · 「名牌显不显示」= `Zones.showMapNames()`；当前模式 = `Zones.getForcedMapMode()` 优先，
    ///     否则 `getCurrentMapBorderMode()`（None ⇒ 原版当 City）。
    ///
    /// ## 【2026-10-19 宽度修复】为什么从 Postfix 改成 setText 的 **Prefix**
    /// 用户实机反馈："铭牌不够长"（GDP 文本溢出底板）。
    ///
    /// **实机测量到的根因**（临时诊断记录每一帧的 `Text.preferredWidth` 与底板块宽）：
    /// <code>
    /// #1 kindText=[莒国 1100 | 0/375]            suffix=[ | GDP 19]  prefText=95.4   bgDelta=216.4
    /// #2 kindText=[莒国 1100 | 0/375 | GDP 19]   suffix=[ | GDP 19]  prefText=144.6  bgDelta=216.4
    /// （此后 20 帧 bgDelta 恒为 216.4）
    /// </code>
    /// 底板 `MainBackground` 的组件实测为
    /// `Image(Tiled) + HorizontalLayoutGroup + ContentSizeFitter`（`anchorMin=anchorMax=(0.5,0.5)`，
    /// 自身宽度**完全由 ContentSizeFitter 按布局首选宽算出来**）。原版 `setText` 里那段
    /// <code>
    /// _old_text = pNewText;
    /// _text_name.text = pNewText;
    /// _text_width = _text_name.preferredWidth + pAdditionalWidth;   // ← 底板宽度就靠这一行算
    /// _text_rect.sizeDelta = new Vector2(_text_width, y);
    /// </code>
    /// 是在**我们追加之前**跑的：Postfix 只把最终 `Text.text` 改长，`_old_text` 里仍是短串
    /// ⇒ 之后每帧 `_old_text == pNewText` 成立 ⇒ **这段宽度重算再也不会执行**，
    /// ContentSizeFitter 也就永远拿不到新的首选宽 ⇒ 底板停在旧宽度。
    ///
    /// **修法（本文件现在的做法）**：前缀挂在 `setText` 上，把后缀拼进它的**入参字符串**
    /// （`ref string pNewText`）——即"在原版算宽度**之前**一并拼接"。于是：
    ///   · `_old_text` 存的就是含 GDP 的完整串 ⇒ 缓存比较依旧正确、幂等；
    ///   · `_text_name.text` 与 `_text_width` 都由原版按**完整文本**算出；
    ///   · `_text_rect.sizeDelta` 自然包含 GDP；
    ///   · `.text` 真的发生变化 ⇒ Unity 自己 `SetLayoutDirty()` ⇒ `ContentSizeFitter`
    ///     用**含 GDP 的首选宽**重算底板 ⇒ **底板宽度自动包住 GDP**。
    /// 也就是说：**我们不再需要任何"追加后再补一次尺寸/布局"的代码**（那种做法要么每帧
    /// `LayoutRebuilder` 产生抖动，要么手算宽度增量，都比这个脆）。
    ///
    /// 顺带修掉了 Postfix 版本的两个隐患：
    ///   1. 不用再反射 `_text_name`（少依赖一个私有字段名）；
    ///   2. 不用再自建"稳定标记 + 截断重建"的幂等逻辑（原版 `_old_text` 缓存天然幂等，
    ///      而且我们改的是入参、从不改渲染字段 ⇒ **结构上不可能把后缀串到别的名牌或残留**）。
    ///
    /// ## 为什么挂在 `setText` 而不是 `showTextKingdom/showTextCity`
    ///   · 一处前缀同时覆盖国家/城市（以及未来任何走进 `setText` 的铭牌类型）；
    ///   · 分支由**铭牌当前承载的对象类型**决定（`nano_object as Kingdom / as City`），
    ///     比"哪个方法调的"更贴近语义：联盟模式里 `actionAlliance` 会复用王国底板调
    ///     `showTextKingdom`，那时 `nano_object` 是 Alliance ⇒ 自然不加 GDP（符合"其它模式不显示"）。
    ///   · 模式闸门仍在 <see cref="NameplateGdp.SuffixFor"/> 里按"当前地图模式"逐帧复核。
    ///
    /// ## 每帧性能（名牌是每帧路径）
    ///   · 只做：`is_mini` 读 + `nano_object` 类型判断 +（国家/城市才）`SuffixFor`；
    ///   · `SuffixFor` 内部"当前模式"按**帧**缓存（见 `NameplateGdp.CurrentMode`），
    ///     所以一帧内几百块名牌只算一次模式；
    ///   · GDP 取值是字典查表 / 字段读，零计算、零全量扫描；
    ///   · 文本没变（GDP 与人口都没变）⇒ 原版 `_old_text` 相等 ⇒ 不写 `.text`、不触发重排。
    ///
    /// ## 安全承诺
    ///   · 只改**原版自己传进来的字符串**，不碰 `Text.text` / RectTransform / 布局组件 / GameObject；
    ///   · 名牌关掉时原版根本不进这条链（`Zones.showMapNames()` 为假 ⇒ `NameplateManager` 不派发）
    ///     ⇒ 结构上不可能漏出 GDP，也不会留下空底板；
    ///   · 全程 try/catch，失败只记**一次**日志并退回原版文本（等于没装），绝不炸渲染；
    ///   · `setText` 找不到 ⇒ 补丁自废（只在安装时记一条警告），原版显示完全不受影响。
    /// </summary>
    internal static class PatchNameplateGdp
    {
        private const string HarmonyId = "com.classicaleconomics.nameplategdp";

        private static bool _installed;

        /// <summary>失败日志只打一次（名牌每帧都会进，不节流会刷屏）。</summary>
        private static bool _warned;

        /// <summary>幂等安装；由 PatchInstaller 首帧调用（单点失败不影响其余补丁）。</summary>
        internal static void TryInstall()
        {
            // 【2026-12-07 用户裁定】NameplateText.setText 上外交大修也在写铭牌；铭牌文字是单串，
            //   两边都往里塞会互相盖。GDP 只是我们的一条读数 ⇒ 它在家时让位。
            if (Core.Compat.ModFlags.Diplomacy)
            {
                Core.RuntimeLog.Warn("[铭牌] 外交大修在场 ⇒ GDP 铭牌让位（不挂 NameplateText.setText）");
                return;
            }

            if (_installed) return;
            _installed = true;
            try
            {
                MethodInfo setText = AccessTools.Method(typeof(NameplateText), "setText");
                if (setText == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 名牌 GDP：NameplateText.setText 未找到，GDP 后缀停用（原版名牌不受影响）");
                    return;
                }

                var h = new Harmony(HarmonyId);
                h.Patch(setText, prefix: new HarmonyMethod(typeof(PatchNameplateGdp), nameof(SetTextPrefix)));
                Debug.Log("[ClassicalEconomics] 名牌 GDP：已接管 NameplateText.setText 前缀（在原版算底板宽度之前拼接 ⇒ 底板自适应；国家模式显国家 GDP，城市模式显城市 GDP，名牌关闭时不显示）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 名牌 GDP 安装失败（不影响其它功能）: " + e.Message);
            }
        }

        /// <summary>
        /// 【关键】在原版 `setText` 计算 `preferredWidth` / `_text_rect.sizeDelta` **之前**，
        /// 把 GDP 后缀拼进它将要写入的文本。
        ///
        /// 判据全部收口在 <see cref="NameplateGdp.SuffixForSubject"/>（内部再走
        /// <see cref="NameplateGdp.SuffixFor"/> 的四条显示条件）：返回 null ⇒ **一个字符都不动**。
        /// </summary>
        private static void SetTextPrefix(NameplateText __instance, ref string pNewText)
        {
            try
            {
                if (__instance == null) return;

                // 原版"只显示旗帜"模式（map_names = 1）：文本本来就是空串，塞 GDP 会变成
                // 光秃秃一个数字；空串也说明这块牌子不该有文字。
                // 【2026-11-18】我们的 HOI4 名牌接管时，原版铭牌文字一律清空 ——
                // 否则两层文字会互相重叠（用户截图里的「国名+数字」糊在一起就是这样来的）。
                if (Core.Map.Hoi4Labels.SuppressVanillaNameplates)
                {
                    pNewText = string.Empty;
                    return;
                }
                if (__instance.is_mini) return;
                if (string.IsNullOrEmpty(pNewText)) return;

                string suffix = NameplateGdp.SuffixForSubject(__instance.nano_object);
                if (suffix == null) return;

                pNewText = pNewText + suffix;
            }
            catch (Exception e) { WarnOnce(e); }
        }

        private static void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            try { Debug.LogWarning("[ClassicalEconomics] 名牌 GDP 拼接异常（已忽略，原版文本不受影响）: " + e.Message); }
            catch (Exception) { }
        }
    }
}

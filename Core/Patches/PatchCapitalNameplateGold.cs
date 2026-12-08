using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-11-30 用户要求】首都城市名字的**描边换成金色**。
    /// 原版 NameplateText.showTextCity 里，城市名的颜色来自所属王国配色，
    /// 描边是该 Text 上的 Outline 组件；这里只在"该城是首都"时把描边改金色，
    /// 其它城市恢复它原本的描边色（每个 Text 实例缓存首次见到的原色）。
    /// </summary>
    internal static class PatchCapitalNameplateGold
    {
        private static readonly Color Gold = new Color(0.98f, 0.82f, 0.35f, 1f);
        private static readonly Dictionary<Text, Color> _orig = new Dictionary<Text, Color>();
        private static FieldInfo _textField;
        private static bool _installed;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var m = AccessTools.Method(typeof(NameplateText), "showTextCity");
                if (m == null) { RuntimeLog.Warn("[铭牌] 拿不到 showTextCity"); return; }
                _textField = AccessTools.Field(typeof(NameplateText), "_text_name");
                var harmony = new Harmony("com.classicaleconomics.capitalgold");
                harmony.Patch(m, postfix: new HarmonyMethod(typeof(PatchCapitalNameplateGold), nameof(Postfix)));
                RuntimeLog.Log("[铭牌] 首都金边补丁已安装");
            }
            catch (Exception e) { RuntimeLog.Error("[铭牌] 首都金边补丁失败：" + e.Message); }
        }

        private static void Postfix(NameplateText __instance, City pMetaObject)
        {
            try
            {
                if (__instance == null || pMetaObject == null || _textField == null) return;
                var text = _textField.GetValue(__instance) as Text;
                if (text == null) return;
                // 【2026-11-30 实测】原版这个 Text 上本来没有 Outline，取不到就直接返回 ⇒ 补丁静默无效。
                // 首都且没有描边组件时，自己补一个（非首都再删/还原）。
                var outline = text.GetComponent<Outline>();
                bool capital0 = false;
                try { capital0 = pMetaObject.isCapitalCity(); } catch (Exception) { }
                if (outline == null)
                {
                    if (!capital0) return;
                    outline = text.gameObject.AddComponent<Outline>();
                    outline.effectDistance = new Vector2(1f, -1f);
                    outline.effectColor = Gold;
                    try { RuntimeLog.Debug("[铭牌] 给首都名字补了描边组件：" + pMetaObject.name); } catch (Exception) { }
                    return;
                }

                bool capital = false;
                try { capital = pMetaObject.isCapitalCity(); } catch (Exception) { }

                if (capital)
                {
                    if (!_orig.ContainsKey(text)) _orig[text] = outline.effectColor;
                    outline.effectColor = Gold;
                }
                else
                {
                    Color orig;
                    if (_orig.TryGetValue(text, out orig)) outline.effectColor = orig;
                }
            }
            catch (Exception) { }
        }
    }
}

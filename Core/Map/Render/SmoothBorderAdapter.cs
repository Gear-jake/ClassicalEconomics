using System;
using HarmonyLib;

namespace EconomyMod.Core.Map.Render
{
    /// <summary>【接口层】唯一与引擎打交道；只判断 + 取快照 + 交给输出。
    /// 带**熔断**：连续出错 20 次就自动停用本图层渲染（写一行日志），保证游戏能开。</summary>
    internal static class SmoothBorderAdapter
    {
        private const string HarmonyId = "com.classicaleconomics.smoothborder.v3";
        private static bool _installed;
        private static int _errors;
        private static bool _tripped;

        internal static void Install()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var target = AccessTools.Method(typeof(ZoneCalculator), "applyMetaColorsToZone");
                if (target == null) { Core.RuntimeLog.Warn("平滑边境 v3：未找到 applyMetaColorsToZone（跳过）"); return; }
                new Harmony(HarmonyId).Patch(target, prefix: new HarmonyMethod(typeof(SmoothBorderAdapter), nameof(OnColorZone)));
                Core.RuntimeLog.Log("平滑边境 v3：已接管 applyMetaColorsToZone（四层结构）");
            }
            catch (Exception e) { Core.RuntimeLog.Error("平滑边境 v3 安装失败：" + e.Message); }
        }

        internal static bool Enabled
        {
            get
            {
                if (_tripped) return false;
                try
                {
                    var c = Models.UnrestConfig.Instance;
                    if (c != null && !c.SmoothBorderEnabled) return false;
                    if (Compat.FirstPersonProbe.InFirstPersonMode()) return false;
                }
                catch (Exception) { return false; }
                return true;
            }
        }

        private static bool OnColorZone(ZoneCalculator __instance, TileZone pZone)
        {
            if (_tripped) return true;
            if (!Enabled || __instance == null || pZone == null || __instance.pixels == null) return true;
            if (!Handles(__instance._mode_asset)) return true;
            try
            {
                if (!BorderData.Ready(__instance)) return true;
                BorderOutput.FillZone(__instance, pZone);
                _errors = 0;
                return false;
            }
            catch (Exception e)
            {
                if (++_errors >= 20)
                {
                    _tripped = true;
                    Core.RuntimeLog.Error("平滑边境 v3 熔断：连续 20 次异常，已停用本图层渲染（游戏可继续）。首个异常：" + e.GetType().Name + " " + e.Message);
                }
                return true;
            }
        }

        private static bool Handles(MetaTypeAsset a)
        {
            if (a == null) return false;
            return a.map_mode == MetaType.City || a.map_mode == MetaType.Kingdom || a.map_mode == MetaType.Alliance;
        }
    }
}

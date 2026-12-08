using System;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Map
{
    /// <summary>平滑边境：安装「照抄近代战争」的 CityBorderMap 渲染（Core/Map/CityBorderMap.cs）。
    /// 开关：UnrestConfig.SmoothBorderEnabled；3D（Worldfall）下不生效。</summary>
    internal static class SmoothBorderMapInstaller
    {
        private static bool _installed;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var cfg = EconomyMod.Models.UnrestConfig.Instance;
                if (cfg == null || !cfg.SmoothBorderEnabled)
                {
                    Core.RuntimeLog.Log("平滑边境 v3：配置关闭，不安装");
                    return;
                }
                if (EconomyMod.Core.Compat.FirstPersonProbe.InFirstPersonMode())
                {
                    Core.RuntimeLog.Log("平滑边境 v3：3D 模式下不安装");
                    return;
                }
                new Harmony("com.classicaleconomics.smoothborder.map").PatchAll(typeof(CityBorderMap));
                Core.RuntimeLog.Log("平滑边境基础版：CityBorderMap 已安装（城市与王国图层）");
            }
            catch (Exception e)
            {
                Core.RuntimeLog.Error("平滑边境 v3 安装失败: " + e.Message);
            }
        }
    }
}

using EconomyMod.Models;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【R0 · 年度钩子】把经济重构的年度入口挂到**原版年度锚点**上。
    ///
    /// 锚点为什么是 `MapBox.updateObjectAge`：`MapStats.updateWorldTime` 里
    /// `if (_last_year != currentYear) World.world.updateObjectAge();` —— 年号一变化就调用，
    /// **每年恰好一次**（已核实，见 docs/计划书/00-总纲.md 第二节）。
    ///
    /// 安装方式（**与计划书草图的差异，按本仓库既有约定实现**）：
    ///   计划书草图画的是 `[HarmonyPatch]` 注解式；本仓库的约定是**首帧手动安装**——
    ///   注解方式对预编译 DLL 模组不保证被 NML 应用（见 docs/patches.md 头部的实战教训），
    ///   所以全部补丁统一走 `PatchInstaller.Registry` → `TryInstall()`（幂等 + 单点失败隔离）。
    ///   契约不变：补丁必须被安装、必须每年触发一次、异常必须被吞掉。
    ///
    /// R0 只读纪律：本 postfix 只调用只读的 <see cref="Treasury.AnnualEconomy.OnYear"/>，
    /// 自身不修改任何原版数据；总开关关闭时在第一行返回（镜像）。
    /// </summary>
    internal static class PatchAnnualEconomy
    {
        private const string HarmonyId = "com.classicaleconomics.annualeconomy";
        private static bool _installed;

        /// <summary>幂等安装；由 PatchInstaller 首帧调用（单个补丁失败不影响其余补丁）。</summary>
        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var target = AccessTools.Method(typeof(MapBox), "updateObjectAge");
                if (target == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 经济年度钩子：MapBox.updateObjectAge 未找到，年度入口未安装");
                    return;
                }
                new Harmony(HarmonyId).Patch(target,
                    postfix: new HarmonyMethod(typeof(PatchAnnualEconomy), nameof(Postfix)));
                Debug.Log("[ClassicalEconomics] 经济年度钩子已安装（MapBox.updateObjectAge postfix，每年一次）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 经济年度钩子安装失败: " + e.Message);
            }
        }

        /// <summary>每年恰好一次（年号变化时）。异常一律吞掉：年度钩子不许把游戏炸掉。</summary>
        private static void Postfix()
        {
            try
            {
                // 门槛：econ_rework_enabled（经济重构总开关）关闭 = 纯原版 —— R0 镜像纪律，第一行返回
                if (!UnrestConfig.Instance.EconReworkEnabled) return;
                // 【兼容模式 H · 2026-10-23】本次审计揪出的**最大漏洞**：管线里的 EconRework 阶段已被跳过，
                //   但这条**原版年界**触发链（MapBox.updateObjectAge postfix）原先完全没闸 —— 它每年照样把
                //   R1/R2/R5 全套经济结算跑一遍（进贡 / 城主工资 / 国王内帑 / 国债 / 皇庄 / 城际市场），
                //   即帝盒在管经济时我们仍在真金白银地转账。用户口径「帝盒有的经济系统我们全部让位」
                //   ⇒ 兼容模式下这条链路一行都不许进（管线那条链同理，见 AnnualPipeline.SkipInCompat）。
                //   位置说明：必须排在 econ_rework 总开关门槛**之后**（Test-EconMirror 断言 try 块第一条就是它）。
                if (Core.Compat.CompatMode.Active) return;
                long stamp = FrameStallProbe.Begin();
                try { Treasury.AnnualEconomy.OnYear(); }
                finally { FrameStallProbe.End(stamp, 5); }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 年度结算异常: " + e);
            }
        }
    }
}

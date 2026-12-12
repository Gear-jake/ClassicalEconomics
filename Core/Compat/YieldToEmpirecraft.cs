using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-05 · 帝国盒子兼容】让渡开关：帝盒在场时，我们对应子系统整体停用。
    ///
    /// 依据侦察裁决（14 处重叠里 9 处让渡给帝盒）：军饷、军团、国债、市场、土地、阶层等
    /// 【2026-12-13 审查更正】本仓实际只有 2 个消费点：NationalMarket.cs:65（市场）与 TreasuryEngine.cs:82（军饷）。
    ///   其余让渡靠各模块自己的 ModFlags 判据完成，不经过这里——写注释时别把「规则表」当成「调用点」。
    /// 它已有完整实现，我们两套并行只会互相覆盖账本。这里统一收口「让位 + 一次性日志」，
    /// 避免每个子系统各写一份 if 判断（也就不会再出现某处忘了让位、某处又让了的不一致）。
    /// </summary>
    internal static class YieldToEmpirecraft
    {
        private static readonly HashSet<string> _logged = new HashSet<string>();

        /// <summary>帝盒是否在场（真正的判据）。</summary>
        internal static bool Active { get { return ModFlags.Empirecraft; } }

        /// <summary>
        /// 该子系统是否应让位。真的让位时打一条日志（每个子系统只打一次）。
        /// 用法：在每个 RunYear / 年度入口第一行 `if (YieldToEmpirecraft.ShouldYield("市场")) return;`
        /// </summary>
        internal static bool ShouldYield(string pModule)
        {
            if (!ModFlags.Empirecraft) return false;
            try
            {
                if (_logged.Add(pModule))
                    Core.RuntimeLog.Warn("[帝盒] 让渡：" + pModule + " 由帝盒接管，本模组该子系统本轮起停用");
            }
            catch (Exception) { }
            return true;
        }
    }
}
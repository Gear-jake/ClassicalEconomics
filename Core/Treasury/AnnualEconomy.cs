using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core.Treasury
{
    /// <summary>
    /// 【R0 · 年度入口】经济重构自己的年度结算入口。
    ///
    /// 与既有 `AnnualPipeline` 的关系（R0 刻意不并线）：
    ///   · `AnnualPipeline` 挂在 CE 自己的年份驱动器（EconomyTickRunner.Update → 后台采集 → 分帧阶段机）上；
    ///   · 本入口挂在**原版年度钩子** `MapBox.updateObjectAge` 的 postfix 上（`MapStats.updateWorldTime`
    ///     年号变化时调用，每年恰好一次）；
    ///   · R0 保持两条年度路径**并行且互不干扰**；是否并入 `AnnualPipeline` 新阶段由 R1 定稿。
    ///
    /// R0 只做三件事，且**不改任何数值**（只读镜像承诺）：
    ///   1. 门槛：总开关 / 世界就绪 / ≥1 城市；
    ///   2. 逐王国读金库余额并汇总（只读，复用静态快照，零分配）；
    ///   3. verbose 时打一行只读快照日志，然后推进 MoneyFlow 的年界。
    /// </summary>
    internal static class AnnualEconomy
    {
        /// <summary>最近一次完成只读快照的游戏年（诊断用）。</summary>
        internal static int LastYear { get; private set; }

        /// <summary>
        /// 年度入口（由 <see cref="Patches.PatchAnnualEconomy"/> 的 postfix 调用）。
        /// **第一行必须是总开关门槛** —— 总开关关闭时本方法立刻返回，
        /// 新路径一步都不进入（镜像门禁 Test-EconMirror 对这一点做源码断言）。
        /// </summary>
        internal static void OnYear()
        {
            if (!UnrestConfig.Instance.EconReworkEnabled) return;

            try
            {
                var world = World.world;
                if (world == null || world.kingdoms == null || world.cities == null) return;
                if (world.cities.Count < 1) return;   // 无城市 = 还没成局，不做快照

                int kingdomCount = 0;
                long treasuryTotal = 0L;
                // 复用静态快照缓冲：零分配，且避免"边遍历边被原版改集合"抛异常
                var kingdoms = GameHelpers.KingdomSnapshot();
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null) continue;
                    kingdomCount++;
                    treasuryTotal += KingdomTreasury.Get(k);   // 纯读
                }
                if (kingdomCount == 0) return;

                int year = EconomyMod.EconomyModMain.GetCurrentGameYear();
                LastYear = year;

                if (UnrestConfig.Instance.LogToWorldLog)
                {
                    // 玩家可读的一行只读快照（verbose 才打；关闭时零字符串分配）
                    Debug.Log("[经济] 年度只读快照 年=" + year
                        + " 王国=" + kingdomCount
                        + " 城市=" + world.cities.Count
                        + " 国库合计=" + treasuryTotal);
                }

                // 年界滚动放在最后：本年度聚合已经读完，旧流水到此作废（有界缓存语义）
                MoneyFlow.OnYearBoundary();
            }
            catch (System.Exception e)
            {
                // 绝不炸游戏：任何异常只记日志（总纲硬规则）
                Debug.LogWarning("[经济] 年度结算异常: " + e);
            }
        }

        /// <summary>世界卸载 / 新地图 / 热重载：清空本模块的年度状态。</summary>
        internal static void Reset()
        {
            LastYear = 0;
            MoneyFlow.Clear();
            Data.CityEconomy.Clear();
        }
    }
}

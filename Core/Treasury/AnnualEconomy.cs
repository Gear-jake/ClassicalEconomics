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
    ///
    /// 【R1 起】本入口多了一步**受门槛保护的写入**：调用 <see cref="TreasuryEngine.Settle"/>
    /// 做年度金库结算（进贡 / 城主工资 / 国王内帑）。它排在年界滚动之前，且两个开关任一关闭时
    /// `Settle` 第一行就返回 —— 所以"开关关 = 纯原版"的镜像承诺依然成立。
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

                RunYear();
            }
            catch (System.Exception e)
            {
                // 绝不炸游戏：任何异常只记日志（总纲硬规则）
                Debug.LogWarning("[经济] 年度结算异常: " + e);
            }
        }

        /// <summary>
        /// 年度主体（<b>不含总开关门槛</b>）。
        ///
        /// 【架构变更 · 2026-10-12】调用方有两个，刻意拆开：
        ///   1. <see cref="EconomyMod.Core.Patches.PatchAnnualEconomy"/> 的 Harmony postfix
        ///      —— 实机证明该路径**装上了但不执行**（0.51 + NML 现场编译 + 预编译 DLL 组合下失效）；
        ///   2. <see cref="AnnualPipeline"/> 的 <c>EconRework</c> 阶段
        ///      —— 挂在 <c>EconomyTickRunner.Update → FinishCycle()</c> 这条**实机已验证可跑**的年度链上。
        /// 所以门槛只留在 <see cref="OnYear"/>（镜像纪律的第一行），本方法不做重复判断。
        /// </summary>
        internal static void RunYear()
        {
            var world = World.world;
            if (world == null || world.kingdoms == null || world.cities == null) return;
            if (world.cities.Count < 1) return;

            // 【R2 前置】先算控制力与阶层（每年一次，纯计算 + 写 CityEconomyData），
            // 否则下面的 Settle 会读到 R0 起就存在的 1.0 占位值，进贡打折不会生效。
            // 两个开关任一关闭时各自第一行即返回（镜像承诺不受影响）。
            bool controlComputed = Core.Control.ControlEngine.ComputeAll();
            Core.Estates.EstateClassifier.ClassifyAll();

            // 【R1】年度金库结算：F5 进贡（城库→国库）/ F4 城主工资（城库→城主）/ F6 国王内帑（国库→国王）。
            // 必须排在 MoneyFlow.OnYearBoundary() **之前** —— 内帑基数是"本年国库流入"的流水聚合，
            // 年界一滚动就归零了。两个开关任一关闭时 Settle 第一行即返回（镜像）。
            TreasuryEngine.Settle(controlComputed);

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

            int year = EconomyMod.EconomyModMain.GetCurrentGameYear();
            LastYear = year;

            if (UnrestConfig.Instance.LogToWorldLog)
            {
                // 玩家可读的一行只读快照（verbose 才打；关闭时零字符串分配）
                Debug.Log("[经济] 年度只读快照 年=" + year
                    + " 王国=" + kingdomCount
                    + " 城市=" + world.cities.Count
                    + " 国库合计=" + treasuryTotal);

                // 【R1】本年流动汇总：六条流动逐项可见 —— 税(F3) / 消费(F7,F8) / 遗产(F13)
                // / 进贡(F5) / 工资(F4) / 内帑(F6)。这是"实机 verbose 流动日志"的验收证据行。
                var flow = MoneyFlow.AggregateWorld();
                Debug.Log("[经济] 本年流动 条数=" + flow.EntryCount
                    + " 税=" + flow.TaxIn
                    + " 消费=" + flow.ConsumptionOut
                    + " 遗产=" + flow.InheritanceIn
                    + " 进贡=" + flow.TributeIn
                    + " 工资=" + flow.SalaryOut
                    + " 内帑=" + flow.PrivyPurseOut);

                // 【R2】控制力分布：首都 1.00 → 随到首都格距递减 → 100+ 格触底 0.25。
                // 这行是"控制力曲线是否符合预期"的实机验收证据。
                int cityCount = 0;
                float ctlSum = 0f, ctlMin = 1f, ctlMax = 0f;
                var cityList = world.cities.list;
                for (int i = 0; i < cityList.Count; i++)
                {
                    var cd = Core.Data.CityEconomy.Of(cityList[i]);
                    if (cd == null) continue;
                    cityCount++;
                    ctlSum += cd.Control;
                    if (cd.Control < ctlMin) ctlMin = cd.Control;
                    if (cd.Control > ctlMax) ctlMax = cd.Control;
                }
                if (cityCount > 0)
                {
                    Debug.Log("[经济] 控制力 年=" + year
                        + " 城市=" + cityCount
                        + " 均值=" + (ctlSum / cityCount).ToString("F2")
                        + " 最低=" + ctlMin.ToString("F2")
                        + " 最高=" + ctlMax.ToString("F2"));
                }
            }

            // 年界滚动放在最后：本年度聚合已经读完，旧流水到此作废（有界缓存语义）
            MoneyFlow.OnYearBoundary();
        }

        /// <summary>世界卸载 / 新地图 / 热重载：清空本模块的年度状态。</summary>
        internal static void Reset()
        {
            LastYear = 0;
            MoneyFlow.Clear();
            Data.CityEconomy.Clear();
            // 【R2】两个引擎的年度缓存也要清（否则新世界沿用旧世界的年号缓存会跳过首年计算）
            Core.Control.ControlEngine.Reset();
            Core.Estates.EstateClassifier.Reset();
        }
    }
}

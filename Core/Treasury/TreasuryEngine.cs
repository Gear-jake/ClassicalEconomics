using EconomyMod.Core.Data;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core.Treasury
{
    /// <summary>
    /// 【R1 · 年度金库结算】F4 城主工资 / F5 进贡 / F6 国王内帑。
    ///
    /// 由 <see cref="AnnualEconomy.OnYear"/> 在原版年度锚点（`MapBox.updateObjectAge` 每年一次）上调用，
    /// 与既有 `AnnualPipeline` 保持**并行**（R0 定下的结构；不并线，避免动 AnnualPipeline 已冻结的阶段顺序契约）。
    ///
    /// 结算顺序（每步都 try/catch，金库永不写负）：
    ///   1. **F5 进贡**：`tribute = 本年市民税入城库额 × getTaxRateTribute() × 控制力(暂=1)`
    ///      → 城库实付（不足记账 shortfall）→ 国库入账。**基数必须是"年流入"而不是"城库余额"**，
    ///      否则会把存量一次抽干（计划书禁忌）；
    ///   2. **F4 城主工资**：按城市人口分档定额（秩禄制）→ 城库实付 → 城主个人钱包；
    ///   3. **F6 国王内帑**：`privy = 国库本年流入 × privy_purse_rate` → 国库实付 → 国王个人钱包。
    ///
    /// 收不到钱时钱**留在原处**（无城主/无国王/余额不足都不销毁）—— 本里程碑的目标是"关闭货币销毁侧"。
    /// </summary>
    internal static class TreasuryEngine
    {
        /// <summary>年度结算入口（总开关或金库开关关闭时一步都不进入 = 镜像）。</summary>
        internal static void Settle()
        {
            if (!UnrestConfig.Instance.EconReworkEnabled) return;
            if (!UnrestConfig.Instance.TreasuryEnabled) return;

            try
            {
                var world = World.world;
                if (world == null || world.kingdoms == null) return;

                var kingdoms = GameHelpers.KingdomSnapshot();   // 复用静态快照：零分配
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    SettleKingdom(kingdoms[i]);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 年度金库结算异常: " + e);
            }
        }

        private static void SettleKingdom(Kingdom k)
        {
            if (k == null || k.data == null) return;
            try
            {
                float tributeRate = 1f;
                try { tributeRate = k.getTaxRateTribute(); } catch (System.Exception) { }

                int cityCount = 0;
                long tributeTotal = 0L;
                long salaryTotal = 0L;

                foreach (var city in k.getCities())
                {
                    if (city == null) continue;
                    cityCount++;

                    // ---- F5 进贡（城市金库 → 王国金库；基数是本年的税收流入）----
                    long inflow = CityTreasury.AnnualTaxInflow(city);
                    if (inflow > 0L)
                    {
                        long want = (long)(inflow * tributeRate * ControlOf(city));
                        if (want > 0L)
                        {
                            int paid = CityTreasury.Withdraw(city, want, FlowKind.Tribute, "tribute");
                            if (paid > 0)
                            {
                                KingdomTreasury.Deposit(k, paid, FlowKind.Tribute, "tribute");
                                tributeTotal += paid;
                            }
                        }
                    }

                    // ---- F4 城主工资（秩禄制：按人口分档定额，城库年度发放）----
                    var leader = city.leader;
                    if (leader != null && leader.isAlive())
                    {
                        int salary = SalaryFor(city);
                        if (salary > 0)
                        {
                            int paidSalary = CityTreasury.Withdraw(city, salary, FlowKind.Salary, "salary");
                            if (paidSalary > 0)
                            {
                                leader.addMoney(paidSalary);
                                salaryTotal += paidSalary;
                            }
                        }
                    }

                    // 年度基数清零（读完才清）
                    CityTreasury.ResetAnnualInflow(city);
                }

                // ---- F6 国王内帑（国库年流入 × 私帑率 → 国王个人）----
                long kingdomInflow = KingdomTreasury.AnnualInflow(k);
                if (kingdomInflow > 0L)
                {
                    long want = (long)(kingdomInflow * PrivyRate());
                    if (want > 0L)
                    {
                        long paid = KingdomTreasury.Withdraw(k, want, FlowKind.PrivyPurse, "privy");
                        var king = k.king;
                        if (paid > 0L && king != null && king.isAlive())
                        {
                            king.addMoney((int)System.Math.Min(paid, int.MaxValue));
                        }
                        // 无国王可领：钱留在国库，不销毁
                    }
                }

                if (UnrestConfig.Instance.LogToWorldLog && (tributeTotal > 0L || salaryTotal > 0L))
                {
                    Debug.Log("[经济] 金库结算 " + GameHelpers.SafeKingdomName(k)
                        + " 城市=" + cityCount
                        + " 进贡=" + tributeTotal
                        + " 工资=" + salaryTotal
                        + " 国库余额=" + KingdomTreasury.Get(k));
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 王国金库结算异常: " + e);
            }
        }

        /// <summary>城主工资分档（秩禄制）：小村 &lt;50 人 / 中城 50~200 / 大城 &gt;200。</summary>
        private static int SalaryFor(City city)
        {
            int pop = 0;
            try { pop = city.getPopulationPeople(); } catch (System.Exception) { }

            var cfg = UnrestConfig.Instance;
            if (pop < 50) return cfg.SalaryVillage;
            if (pop <= 200) return cfg.SalaryTown;
            return cfg.SalaryCity;
        }

        /// <summary>控制力（R0 数据层字段；R1 恒 1.0，R2 接管）。越界一律按 1.0 处理。</summary>
        private static float ControlOf(City city)
        {
            try
            {
                var data = CityEconomy.Of(city);
                float control = data != null ? data.Control : 1f;
                if (control <= 0f || control > 1f) return 1f;
                return control;
            }
            catch (System.Exception)
            {
                return 1f;
            }
        }

        private static float PrivyRate()
        {
            float rate = UnrestConfig.Instance.PrivyPurseRate;
            if (rate < 0f) return 0f;
            if (rate > 1f) return 1f;
            return rate;
        }
    }
}

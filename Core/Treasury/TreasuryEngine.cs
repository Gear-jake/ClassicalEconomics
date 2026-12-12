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
        /// <summary>
        /// 年度结算入口（总开关或金库开关关闭时一步都不进入 = 镜像）。
        ///
        /// 【R2】<paramref name="controlComputed"/> 由调用方（<see cref="AnnualEconomy.OnYear"/>）传入，
        /// 表示本年度控制力是否真的算过（<c>control_enabled</c> 开着且世界就绪）。
        /// false 时 <see cref="ControlOf"/> 一律返回 1.0 —— 即 F5 进贡**不打折**，
        /// 与 R1 的行为逐项一致（镜像承诺：关掉 control 就等于 R1）。
        /// </summary>
        internal static void Settle(bool controlComputed)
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
                    SettleKingdom(kingdoms[i], controlComputed);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 年度金库结算异常: " + e);
            }
        }

        private static bool _f5YieldLogged;

        private static void SettleKingdom(Kingdom k, bool controlComputed)
        {
            if (k == null || k.data == null) return;
            try
            {
                // 【2026-12-05 · 外交大修兼容】它的 Patch_PayTribute 无条件前缀 BehActorGiveTax.payTributeToKing
                //   并 return false：税只进它的 vd_treasury，原版与我们金库都收不到；而我们的 F5 吃的是同一税基。
                //   两边同时跑就是**对同一笔税抽两份上行流**（玩家直接少钱）。让位优先保守恒：
                //   它在场时不走 F5，代价是它若关闭经济系统，我们这一笔就少记（可解释）—— 已在 DujLedgerBridge 注释写明。
                if (Core.Compat.DujLedgerBridge.SuppressOurF5)
                {
                    if (!_f5YieldLogged)
                    {
                        _f5YieldLogged = true;
                        Core.RuntimeLog.Log("[外交] F5 进贡让位：外交大修在场，同一税基由它的 Tribute 抽一次（避免双抽）。");
                    }
                    return;
                }

                float tributeRate = 1f;
                try { tributeRate = k.getTaxRateTribute(); } catch (System.Exception) { }

                int cityCount = 0;
                long tributeTotal = 0L;
                long salaryTotal = 0L;
                // 【2026-12-05 审查·M-2】让位判定提到循环外（原来每城一次 HashSet 查询，年频但没必要）。
                bool salaryYielded = Core.Compat.YieldToEmpirecraft.ShouldYield("军饷");
                // 【2026-12-12 · 冲突裁决 · 让位】近代战争的 PublicFinance.Pay 有自己的俸禄体系：
                //   欠饷会写进 emw_army_wage 并驱动兵变。我们同一支部队再发一份 = 双军饷，且把它的欠饷计数算歪。
                //   裁决：它在场时只跳过"发工资"这一段，F5 进贡与基数清零照旧（那一笔不在让渡清单里）。
                if (Core.Compat.ConflictRules.YieldSalary)
                {
                    salaryYielded = true;
                    Core.Compat.ConflictRules.NoteOnce("salary_yield_mw", "[让位] 近代战争在场 ⇒ 我们的军饷发放停用（俸禄/欠饷由它记）");
                }

                foreach (var city in k.getCities())
                {
                    if (city == null) continue;
                    cityCount++;

                    // ---- F5 进贡（城市金库 → 王国金库；基数是本年的税收流入）----
                    long inflow = CityTreasury.AnnualTaxInflow(city);
                    if (inflow > 0L)
                    {
                        float control = controlComputed ? ControlOf(city) : 1f;
                        long full = (long)(inflow * tributeRate);            // 不打折的应收（控制力=1）
                        long want = (long)(inflow * tributeRate * control);   // 控制力折扣后
                        // 【2026-12-12 · 冲突裁决 · 采纳上游口径】AW3 的 VassalFiscalRules.GoldTributeCap 是 25 金/年，
                        //   我们税入是它的量级的百倍 ⇒ 按它的上限钳制，两边的贡赋行才对得上（对方改版要同步常量）。
                        long capped = Core.Compat.ConflictRules.ClampTribute(want);
                        if (capped != want)
                        {
                            Core.Compat.ConflictRules.NoteOnce("tribute_cap_aw3", "[口径] AW3 在场 ⇒ 贡金按它的 25 金/年上限钳制（采纳上游口径）");
                            want = capped;
                        }
                        int paid = 0;
                        if (want > 0L)
                        {
                            paid = CityTreasury.Withdraw(city, want, FlowKind.Tribute, "tribute");
                            if (paid > 0)
                            {
                                KingdomTreasury.Deposit(k, paid, FlowKind.Tribute, "tribute");
                                tributeTotal += paid;
                            }
                        }

                        // 【R2 实机验收证据】逐城进贡明细：控制力 < 1 的城，应收必须 < 全额。
                        // 刻意放在 `want > 0` 判断**之外**：小世界里 (税基×贡率×控制力) 会被整数截断成 0，
                        // 若把日志塞在记账分支里就永远看不到"打折"这件事本身（2026-10-12 踩过）。
                        if (UnrestConfig.Instance.LogToWorldLog && control < 1f)
                        {
                            Core.LogGate.V("[经济] 进贡 城=" + GameHelpers.SafeCityName(city)
                                + " 年税基=" + inflow
                                + " 贡率=" + tributeRate.ToString("F2")
                                + " 控制力=" + control.ToString("F2")
                                + " 全额=" + full
                                + " 应收=" + want
                                + " 实收=" + paid);
                        }
                    }

                    // ---- F4 城主工资（秩禄制：按人口分档定额，城库年度发放）----
                    // 【2026-12-05 帝盒兼容】军饷让渡：帝盒自己有完整军饷/秩禄体系，两套并行等于给同一官员发两份钱。
                    //   只跳过"发工资"这一段，F5 进贡与基数清零照旧（那两项不在让渡清单里）。
                    var leader = city.leader;
                    if (leader != null && leader.isAlive() && !salaryYielded)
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
                    Core.LogGate.V("[经济] 金库结算 " + GameHelpers.SafeKingdomName(k)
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

        /// <summary>
        /// 控制力（<b>【R2 起真实生效】</b>：由 <see cref="Control.ControlEngine"/> 每年写入
        /// <c>CityEconomyData.Control</c>）。越界 / 读不到一律按 1.0 处理（安全兜底 = 不打折）。
        /// </summary>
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

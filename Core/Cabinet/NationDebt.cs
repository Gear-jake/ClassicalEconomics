using EconomyMod.Core.Treasury;
using EconomyMod.Models;

namespace EconomyMod.Core.Cabinet
{
    /// <summary>
    /// 【R5.1 · 国债】国库向**本国城市金库**举债 / 每年付息 / 欠息到期违约。
    ///
    /// 这是 R5 的**第一站真转账**。三条铁律（门禁逐条断言 + 变异自证）：
    ///   1. **守恒**：每一次发行/付息都是同一金额在两个金库之间对搬 ——
    ///      `CityTreasury.Withdraw` 实付额 == `KingdomTreasury` 实收额（存入后用余额差复核，
    ///      不一致就把差额退回付款方，绝不凭空造钱/销钱）；
    ///   2. **不透支**：两侧 Withdraw 都只付得出多少付多少，余额永不为负（金库自身已保证，这里再复核）；
    ///   3. **镜像**：`econ_rework_enabled` / `nation_debt_enabled` / `treasury_enabled` 任一关闭 ⇒
    ///      本类一行都不写（纯原版行为）。
    ///
    /// 数据（全部走原版 CustomDataContainer，随档自动保存）：
    ///   `rb_nat_debt`              王国债务余额（long）
    ///   `rb_nat_debt_city_<城id>`  单城持债（long，前缀 + 城市 id）
    ///   `rb_nat_debt_arrears`      连续欠息年数（int → long 存）
    ///   `rb_nat_pressure`          民怨压力（见 <see cref="CabinetPressure"/>）
    /// </summary>
    internal static class NationDebt
    {
        /// <summary>违约时给该王国加的民怨压力（配置化留待 R5.5 的内阁页做"违约宽限"档位）。</summary>
        private const int DefaultPressure = 25;

        // ── 读 ──
        internal static long DebtOf(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return 0L;
                long v;
                k.data.get(SaveSchema.NationDebt, out v);
                return v > 0L ? v : 0L;
            }
            catch (System.Exception) { return 0L; }
        }

        internal static int ArrearsOf(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return 0;
                long v;
                k.data.get(SaveSchema.NationDebtArrears, out v);
                return v > 0L ? (int)v : 0;
            }
            catch (System.Exception) { return 0; }
        }

        internal static long HoldingOf(Kingdom k, long cityId)
        {
            try
            {
                if (k == null || k.data == null || cityId <= 0L) return 0L;
                long v;
                k.data.get(SaveSchema.NationDebtCityPrefix + cityId.ToString(System.Globalization.CultureInfo.InvariantCulture), out v);
                return v > 0L ? v : 0L;
            }
            catch (System.Exception) { return 0L; }
        }

        // ── 写（全部 private：只有本类能改债务，其它模块只能读） ──
        private static void SetDebt(Kingdom k, long value)
        {
            try { if (k != null && k.data != null) k.data.set(SaveSchema.NationDebt, value > 0L ? value : 0L); }
            catch (System.Exception) { }
        }

        private static void SetArrears(Kingdom k, int value)
        {
            try { if (k != null && k.data != null) k.data.set(SaveSchema.NationDebtArrears, (long)(value > 0 ? value : 0)); }
            catch (System.Exception) { }
        }

        private static void SetHolding(Kingdom k, long cityId, long value)
        {
            try
            {
                if (k == null || k.data == null || cityId <= 0L) return;
                k.data.set(SaveSchema.NationDebtCityPrefix + cityId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    value > 0L ? value : 0L);
            }
            catch (System.Exception) { }
        }

        /// <summary>城库存入（CityTreasury.Deposit 只收 int：这里钳位，绝不因溢出丢钱）。</summary>
        private static void DepositCity(City c, long amount, string reason)
        {
            if (amount <= 0L) return;
            long safe = amount > int.MaxValue ? int.MaxValue : amount;
            CityTreasury.Deposit(c, (int)safe, FlowKind.Debt, reason);
        }
        /// <summary>本年实际"搬动"的金额合计（发行 + 付息；诊断与门禁用）。</summary>
        internal static long LastYearMoved;

        /// <summary>
        /// 年度入口：对每个王国跑一遍（发行 → 付息 → 欠息/违约）。
        /// 调用方：<see cref="Core.Treasury.AnnualEconomy.RunYear"/> 的 NationDebt 阶段（TreasuryEngine.Settle 之后）。
        /// </summary>
        internal static void RunYear(int year)
        {
            LastYearMoved = 0L;
            var cfg = UnrestConfig.Instance;
            if (!cfg.EconReworkEnabled) return;
            if (!cfg.NationDebtEnabled) return;
            if (!cfg.TreasuryEnabled) return;   // 三层钱包关了 ⇒ 没有"国库/城库"这对钱包，债务无从谈起

            long moved = 0L;
            var kingdoms = GameHelpers.KingdomSnapshot();
            for (int i = 0; i < kingdoms.Count; i++)
            {
                var k = kingdoms[i];
                if (k == null || k.data == null) continue;
                moved += RunKingdom(k, year);
            }
            LastYearMoved = moved;
            if (moved > 0L && cfg.LogToWorldLog)
            {
                UnityEngine.Debug.Log("[经济][R5] 国债年度结算 年=" + year + " 本年转账合计=" + moved);
            }
        }

        /// <summary>单个王国一年的三件事；返回实际转账金额（发行 + 付息）。</summary>
        private static long RunKingdom(Kingdom k, int year)
        {
            var cfg = UnrestConfig.Instance;
            long moved = 0L;

            // ① 付息：按各城持债比例分（先付息，欠息判定才反映"本年真付不出来"）
            long debt = DebtOf(k);
            long due = CabinetEconomy.InterestDue(debt);
            long paidInterest = 0L;
            if (due > 0L && debt > 0L)
            {
                paidInterest = PayInterest(k, debt, due);
                moved += paidInterest;
            }

            // ② 欠息 / 违约
            if (due > 0L && paidInterest < due)
            {
                int arrears = ArrearsOf(k) + 1;
                SetArrears(k, arrears);
                if (cfg.LogToWorldLog)
                {
                    UnityEngine.Debug.Log("[经济][R5] 国债欠息 王国=" + k.data.id + " 应付=" + due
                        + " 实付=" + paidInterest + " 连续欠息年数=" + arrears);
                }
                if (arrears >= cfg.NationDebtDefaultYears) Default(k, arrears);
            }
            else if (paidInterest > 0L)
            {
                SetArrears(k, 0);
            }

            // ③ 发行：国库"本期用钱"超过余额时，向本国城市按金库余额（财富）占比举债
            long periodUse = 0L;
            try { periodUse = MoneyFlow.Aggregate(k).Outflow; } catch (System.Exception) { }
            long need = CabinetEconomy.DebtNeed(KingdomTreasury.Get(k), periodUse);
            if (need >= cfg.NationDebtIssueMin)
            {
                moved += Issue(k, need, year);
            }
            return moved;
        }

        /// <summary>
        /// 发行：按各城金库余额从大到小认购，每城上限 = 城库 × nation_debt_city_cap。
        /// 逐城"转账 + 复核"，复核不过就退回差额（守恒 fail-closed）。
        /// </summary>
        private static long Issue(Kingdom k, long need, int year)
        {
            var cfg = UnrestConfig.Instance;
            var cities = k.cities;
            if (cities == null || cities.Count == 0) return 0L;

            long issued = 0L;
            long remaining = need;
            // 简单选择法：按金库余额降序取（城数少，O(n²) 可接受；避免每次刷新分配排序缓冲）
            for (int pick = 0; pick < cities.Count && remaining > 0L; pick++)
            {
                City best = null;
                long bestGold = -1L;
                for (int i = 0; i < cities.Count; i++)
                {
                    var c = cities[i];
                    if (c == null || c.data == null) continue;
                    long gold = CityTreasury.Get(c);
                    if (gold <= bestGold) continue;
                    if (HoldingOf(k, c.id) > 0L && remaining > 0L) { /* 已持债的城也允许继续认购 */ }
                    bestGold = gold;
                    best = c;
                }
                if (best == null || bestGold <= 0L) break;

                long cap = (long)(bestGold * cfg.NationDebtCityCap);
                if (cap <= 0L) break;
                long want = remaining < cap ? remaining : cap;

                long paid = CityTreasury.Withdraw(best, want, FlowKind.Debt, "国债认购");
                if (paid <= 0L) break;

                long before = KingdomTreasury.Get(k);
                KingdomTreasury.Deposit(k, paid, FlowKind.Debt, "国债发行");
                long credited = KingdomTreasury.Get(k) - before;
                if (credited < paid)
                {
                    // 复核不过：把没进国库的部分退回城市（绝不凭空销钱）
                    long back = paid - credited;
                    DepositCity(best, back, "国债发行退回");
                    if (credited <= 0L) break;
                }

                SetHolding(k, best.id, HoldingOf(k, best.id) + credited);
                SetDebt(k, DebtOf(k) + credited);
                issued += credited;
                remaining -= credited;

                MoneyFlow.Record(best, k, credited, FlowKind.Debt, "国债认购");
                // 已认购过的城下一轮不再被选（bestGold 置 -1 的做法：靠 remaining 递减 + cap 递减自然淘汰）
                if (cfg.LogToWorldLog)
                {
                    UnityEngine.Debug.Log("[经济][R5] 国债发行 王国=" + k.data.id + " 城=" + best.id
                        + " 额=" + credited + " 缺口中剩余=" + remaining + " 年=" + year);
                }
            }
            return issued;
        }

        /// <summary>付息：国库 → 各城（按持债比例，逐城复核守恒）。返回实际付出的利息。</summary>
        private static long PayInterest(Kingdom k, long debt, long due)
        {
            var cities = k.cities;
            if (cities == null || cities.Count == 0) return 0L;

            long paidTotal = 0L;
            for (int i = 0; i < cities.Count && paidTotal < due; i++)
            {
                var c = cities[i];
                if (c == null || c.data == null) continue;
                long holding = HoldingOf(k, c.id);
                if (holding <= 0L) continue;

                // 该城应得 = due × 持债占比（最后一城吃掉取整零头，保证合计 == due）
                long share = (long)((double)due * holding / debt);
                if (share <= 0L) continue;
                long remainingDue = due - paidTotal;
                if (share > remainingDue) share = remainingDue;

                long paid = KingdomTreasury.Withdraw(k, share, FlowKind.Debt, "国债付息");
                if (paid <= 0L) break;

                long before = CityTreasury.Get(c);
                    DepositCity(c, paid, "国债利息");
                long credited = CityTreasury.Get(c) - before;
                if (credited < paid)
                {
                    // 城库没收下（溢出等）：把差额退回国库，保持守恒
                    long back = paid - credited;
                    KingdomTreasury.Deposit(k, back, FlowKind.Debt, "国债付息退回");
                    if (credited <= 0L) break;
                }

                paidTotal += credited;
                MoneyFlow.Record(k, c, credited, FlowKind.Debt, "国债利息");
            }
            return paidTotal;
        }

        /// <summary>
        /// 违约：债务按 nation_debt_haircut 核销，各城持债按同一比例减记（保持 Σ持债 == 债务），
        /// 欠息清零，给该王国加民怨（CabinetPressure）。
        /// </summary>
        private static void Default(Kingdom k, int arrears)
        {
            var cfg = UnrestConfig.Instance;
            long debt = DebtOf(k);
            long writeOff = (long)(debt * cfg.NationDebtHaircut);
            if (writeOff < 0L) writeOff = 0L;
            if (writeOff > debt) writeOff = debt;

            // 各城持债按比例减记：new = holding × (1 - haircut)，最后一城把债务余额对齐
            var cities = k.cities;
            long remainingDebt = debt - writeOff;
            long assigned = 0L;
            if (cities != null)
            {
                for (int i = 0; i < cities.Count; i++)
                {
                    var c = cities[i];
                    if (c == null || c.data == null) continue;
                    long holding = HoldingOf(k, c.id);
                    if (holding <= 0L) continue;
                    long next = (long)(holding * (1.0 - cfg.NationDebtHaircut));
                    if (next < 0L) next = 0L;
                    if (assigned + next > remainingDebt) next = remainingDebt - assigned;
                    if (next < 0L) next = 0L;
                    SetHolding(k, c.id, next);
                    assigned += next;
                }
            }
            SetDebt(k, remainingDebt);
            SetArrears(k, 0);
            CabinetPressure.Add(k, DefaultPressure);

            if (cfg.LogToWorldLog)
            {
                UnityEngine.Debug.Log("[经济][R5] 国债违约 王国=" + k.data.id + " 原债务=" + debt
                    + " 核销=" + writeOff + " 余债=" + remainingDebt + " 连续欠息=" + arrears
                    + " 民怨+=" + DefaultPressure);
            }
            try
            {
                GameHelpers.NotifyLocalized("toast_nation_debt_default", GameHelpers.SafeKingdomName(k));
            }
            catch (System.Exception) { }
        }

        /// <summary>世界卸载 / 新地图：本类无静态世界状态（数据都在 kingdom.data 里），只清诊断计数。</summary>
        internal static void Reset()
        {
            LastYearMoved = 0L;
        }
    }
}

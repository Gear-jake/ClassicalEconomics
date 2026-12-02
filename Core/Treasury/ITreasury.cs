using System;

namespace EconomyMod.Core.Treasury
{
    /// <summary>
    /// 【2026-11-30 架构③】金库 interface：**唯一允许改动国家金库的 seam**。
    ///
    /// 现状问题：写入口有 TrySpend / TryPay / AddTreasury / TryAddKingdomTreasury 多条，
    /// 新系统（律条、船只收缴、外交赠礼）各自挑一条用，审计经常抓到"账不平"。
    /// 现在所有调用方只认这个 interface；实现只有一份，守恒与审计集中在这里。
    /// </summary>
    internal interface ITreasury
    {
        long Balance { get; }

        /// <summary>支出：不足返回 false，不产生部分扣款。</summary>
        bool TrySpend(long amount, string reason);

        /// <summary>入账：负值会被拒（退款请走 TrySpend 的负数语义或 Move）。</summary>
        void Credit(long amount, string reason);

        /// <summary>两端过账（守恒审计用）；返回实际移动的金额。</summary>
        long Move(LedgerKind from, object fromRef, LedgerKind to, object toRef, long amount, FlowKind kind, string reason);
    }

    /// <summary>国家金库实现：把 interface 转发到既有的 NationEngine 与 LedgerTransfer。</summary>
    internal sealed class NationTreasury : ITreasury
    {
        internal static readonly NationTreasury Instance = new NationTreasury();

        // 【2026-11-30 修"支出永远是 -0"】年库现金流的真实计量：
        // 之前年度支出的唯一来源是"持续政策年费"，没政策就是 0；
        // 建造、诏令、赠礼、律条颁布这些一次性支出全都不计。
        // 让金库 seam 自己记账：每笔入账/出账都累加，年度结算读它。
        internal static long AnnualIncome { get; private set; }
        internal static long AnnualExpense { get; private set; }

        internal static void ResetAnnualCounters() { AnnualIncome = 0L; AnnualExpense = 0L; }
        private static void CountIncome(long amount) { if (amount > 0L) AnnualIncome += amount; }
        private static void CountExpense(long amount) { if (amount > 0L) AnnualExpense += amount; }

        public long Balance { get { try { return NationEngine.Treasury; } catch (Exception) { return 0L; } } }

        public bool TrySpend(long amount, string reason)
        {
            if (amount <= 0L) return true;
            bool ok = false;
            try { ok = NationEngine.TrySpend(amount); } catch (Exception) { ok = false; }
            if (ok) CountExpense(amount);
            return ok;
        }

        public void Credit(long amount, string reason)
        {
            if (amount <= 0L) return;
            try { NationEngine.AddTreasury(amount); CountIncome(amount); } catch (Exception) { }
        }

        public long Move(LedgerKind from, object fromRef, LedgerKind to, object toRef, long amount, FlowKind kind, string reason)
        {
            try { return LedgerTransfer.Transfer(from, fromRef, to, toRef, amount, kind, reason); }
            catch (Exception) { return 0L; }
        }
    }
}

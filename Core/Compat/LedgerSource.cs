using System;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-10 · 三家只读口径 · 来源枚举】屏幕上同一个数只允许一个来源；这份枚举就是"来源"的身份证。
    ///
    /// 取值顺序即优先级（<see cref="LedgerPriority.Order"/> 是唯一的顺序表），UI 一律先问"现在是谁"，
    /// 再拿数；不允许各页面自己判帝盒在不在、外交在不在 —— 那就是"同名两套数"的复现口。
    /// </summary>
    internal enum LedgerSource
    {
        /// <summary>本模组自算（所有外部来源都不在场 / 都读不到时的兜底）。</summary>
        Self = 0,
        /// <summary>帝盒（EMPIRECRAFT）：TreasurySystem.Report 的 12 个月滚动账。</summary>
        Empirecraft = 1,
        /// <summary>外交大修（Diplomacy Overhaul）：Ledger 的 11 类年度流量（去年封账 / 今年在记）。</summary>
        Diplomacy = 2,
        /// <summary>近代战争（Re-EarlyMordenWar）：NationalMarket 的国别价与存量。</summary>
        ModernWar = 3,
        /// <summary>春秋 AW3：SyntheticMobilizationRecord 的兵额基数（军饷只读它的基数，钱仍走我方）。</summary>
        Aw3 = 4,
    }

    /// <summary>三条展示通道：收支 / 商品 / 军饷。每条通道各有自己"真的有读口"的来源集合（见 CanServe）。</summary>
    internal enum LedgerChannel
    {
        Income = 0,
        Goods = 1,
        Wage = 2,
    }

    /// <summary>
    /// 【单点判定】优先级的唯一定义处：**帝盒 &gt; 外交 &gt; 近代 &gt; AW3 &gt; 自算**。
    ///
    /// 为什么必须单点：帝盒/外交/近代/AW3 四家在同一批语义上各有自己的数（见 docs/兼容/其余模组数据接口.md
    /// 的 14 项冲突表）。若每个页面各自写"先判帝盒再判外交"，四处判断迟早分叉，玩家就会看到同一行数
    /// 在两个页面上不一样。所以顺序只写一次（<see cref="Order"/>），任何 UI 只允许调
    /// <see cref="Resolve"/> 问"当前来源是谁"。
    ///
    /// 三条通道的可服务来源（<see cref="CanServe"/>）按"对方真的留了读口"来定，不是为了凑齐四家：
    ///   · 收支（Income）：帝盒 TreasurySystem.Report / 外交 Ledger；近代战争没有年度收支口径（它只有预算分类），
    ///     AW3 一分钱不产不耗（只有 6 个年度标量），所以这两家不进收支链。
    ///   · 商品（Goods）：帝盒商品市场 / 近代战争 NationalMarket；外交的商品价是编译期常量（木1石1金属2进口5），
    ///     接它只会给玩家一对假价格，故不进链。
    ///   · 军饷（Wage）：只有 AW3 有"兵额基数"这个数；帝盒/外交/近代的军饷都是它们自己的结算产物、没有对外读口，
    ///     所以这条链从 AW3 起算（它们在场的军饷让位仍由既有 YieldToEmpirecraft 负责，与本枚举无关）。
    /// </summary>
    internal static class LedgerPriority
    {
        /// <summary>全局优先级（唯一一份顺序表；判等请走 <see cref="Rank"/>，不要另抄一遍）。</summary>
        private static readonly LedgerSource[] Order =
        {
            LedgerSource.Empirecraft,
            LedgerSource.Diplomacy,
            LedgerSource.ModernWar,
            LedgerSource.Aw3,
        };

        /// <summary>优先级序号（0 = 最高）。未列出的取值（含 Self）排在最后。</summary>
        internal static int Rank(LedgerSource pSource)
        {
            for (int i = 0; i < Order.Length; i++)
                if (Order[i] == pSource) return i;
            return Order.Length;
        }

        /// <summary>按优先级展开的来源表（不含 Self）。只读用途；返回内部数组，调用方不要改。</summary>
        internal static LedgerSource[] OrderedSources() { return Order; }

        /// <summary>该来源是否在场。在场口径一律复用 <see cref="ModFlags"/>，本类不另造探测。</summary>
        internal static bool Present(LedgerSource pSource)
        {
            try
            {
                switch (pSource)
                {
                    case LedgerSource.Empirecraft: return ModFlags.Empirecraft;
                    case LedgerSource.Diplomacy: return ModFlags.Diplomacy;
                    case LedgerSource.ModernWar: return ModFlags.ModernWar;
                    case LedgerSource.Aw3: return ModFlags.Aw3;
                    default: return true;   // 自算永远可用
                }
            }
            catch (Exception) { return false; }
        }

        /// <summary>该来源在**这条通道**上是否真有读口（不是"在场"就一定能供这条通道）。</summary>
        internal static bool CanServe(LedgerChannel pChannel, LedgerSource pSource)
        {
            switch (pChannel)
            {
                case LedgerChannel.Income:
                    return pSource == LedgerSource.Empirecraft || pSource == LedgerSource.Diplomacy;
                case LedgerChannel.Goods:
                    return pSource == LedgerSource.Empirecraft || pSource == LedgerSource.ModernWar;
                case LedgerChannel.Wage:
                    return pSource == LedgerSource.Aw3;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 单点判定：这条通道现在该由谁供数。返回 <see cref="LedgerSource.Self"/> 表示外部都不在场。
        /// 只判"在场 + 有读口"，**不判读不读得到** —— 读失败的降级由 <see cref="LedgerRead"/> 按同一条链往下走，
        /// 这样"在场但这一国读不到"不会把整条链锁死在最高优先级上。
        /// </summary>
        internal static LedgerSource Resolve(LedgerChannel pChannel, Kingdom pKingdom)
        {
            if (pKingdom == null) return LedgerSource.Self;
            for (int i = 0; i < Order.Length; i++)
            {
                LedgerSource s = Order[i];
                if (!CanServe(pChannel, s)) continue;
                if (Present(s)) return s;
            }
            return LedgerSource.Self;
        }

        /// <summary>
        /// 标签用的本地化键（UI 自己取词，Core 不依赖 UI 层）。返回 null = 自算，不带标签。
        /// 键集合：ec_src_suffix（沿用帝盒那个）/ duj_src_suffix / emw_src_suffix / aw3_src_suffix。
        /// </summary>
        internal static string SuffixKey(LedgerSource pSource)
        {
            switch (pSource)
            {
                case LedgerSource.Empirecraft: return "ec_src_suffix";
                case LedgerSource.Diplomacy: return "duj_src_suffix";
                case LedgerSource.ModernWar: return "emw_src_suffix";
                case LedgerSource.Aw3: return "aw3_src_suffix";
                default: return null;
            }
        }
    }

    /// <summary>一次收支读取的结果：来源 + 两个合计。UI 只认这个结构，不再自己拼两套数。</summary>
    internal struct LedgerTotals
    {
        internal LedgerSource Source;
        internal long Income;
        internal long Expense;
        /// <summary>true = 这次读到了数（含自算兜底）。false 只在王国为空时出现。</summary>
        internal bool Ok;
        /// <summary>true = 对方账目已封口（帝盒滚动 12 月 / 外交去年结账 / 自算年度计数器），false = 只读到今年在记的数。</summary>
        internal bool Closed;
    }

    /// <summary>
    /// 【组合读取】按 <see cref="LedgerPriority"/> 的顺序逐级尝试，第一个读得到的来源胜出；全失败才回退自算。
    ///
    /// 为什么不直接在 UI 里写 if/else：帝盒的账在灭世/荒原/托管下会整段为空、外交在第一年还没结账、
    /// 近代战争的国别市场要等首次季度定价 —— 这些"读不到"都是常态。降级逻辑只能有一份，
    /// 否则每个页面都要重新踩一遍"0 不等于没钱"的坑。
    /// </summary>
    internal static class LedgerRead
    {
        /// <summary>收支合计：帝盒 → 外交 → 自算（链路见 <see cref="LedgerPriority.CanServe"/>）。</summary>
        internal static LedgerTotals Income(Kingdom pKingdom)
        {
            var t = new LedgerTotals();
            t.Source = LedgerSource.Self;
            // Ok 恒为真：外部来源读不到时下面一定落到自算分支，自算永远"读得到"（哪怕数是 0）。
            // 早先写成 pKingdom != null 会让"未认领国家"这一格把 income/expense 留在 0 上 ——
            // 那正是"拿 0 冒充取不到"的老毛病，不能在兜底层再犯一次。
            t.Ok = true;
            t.Closed = true;

            if (pKingdom != null)
            {
                LedgerSource[] order = LedgerPriority.OrderedSources();
                for (int i = 0; i < order.Length; i++)
                {
                    LedgerSource s = order[i];
                    if (!LedgerPriority.CanServe(LedgerChannel.Income, s)) continue;
                    if (!LedgerPriority.Present(s)) continue;
                    long inc, exp;
                    if (s == LedgerSource.Empirecraft)
                    {
                        if (EmpirecraftDisplay.TryTreasury(pKingdom, out inc, out exp))
                        {
                            t.Source = s; t.Income = inc; t.Expense = exp; t.Closed = true;
                            return t;
                        }
                    }
                    else if (s == LedgerSource.Diplomacy)
                    {
                        if (DujDisplay.TryIncome(pKingdom, out inc) && DujDisplay.TryExpense(pKingdom, out exp))
                        {
                            t.Source = s; t.Income = inc; t.Expense = exp;
                            t.Closed = DujDisplay.ClosedYear(pKingdom);
                            return t;
                        }
                    }
                }
            }

            // 自算兜底：我们自己的年度计数器（与改造前逐位相同，不是新算法）。
            t.Source = LedgerSource.Self;
            try
            {
                t.Income = NationEngine.LastIncome;
                t.Expense = NationEngine.LastExpense;
            }
            catch (Exception) { t.Income = 0L; t.Expense = 0L; }
            t.Closed = true;
            return t;
        }
    }
}

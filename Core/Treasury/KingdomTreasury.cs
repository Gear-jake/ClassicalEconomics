using UnityEngine;

namespace EconomyMod.Core.Treasury
{
    /// <summary>
    /// 【R0 · 数据层】王国金库（原版没有这个概念，本工程新增）。
    ///
    /// 存储：`kingdom.data.custom_data_long[SaveSchema.KingTreasury]` —— 走原版 CustomDataContainer，
    /// **随存档自动保存**（`BaseSystemData.save()` 的 checkLong 会保留非空容器），不引入自定义 JSON/SQLite。
    ///
    /// 铁律：
    ///   1. **永不写负数**：Deposit 只接受 amount &gt; 0；Withdraw 实付 = min(想要, 余额)，不足只记缺口不造钱；
    ///   2. **读路径自愈**：键缺失 / 容器为 null / 存档被改坏成负数 → 一律按 0 读（不抛异常）；
    ///   3. **收支都经 MoneyFlow 记账**：金库字段是权威金额，流水是有界的"本年发生了什么"缓存；
    ///   4. **总开关关闭时是纯只读的**：Deposit / Withdraw 直接返回当前余额，不产生任何写路径
    ///      （R0 镜像承诺：`econ_rework_enabled=false` ≡ 纯原版）。
    ///
    /// R0 状态：本类**没有任何调用方**（只读镜像里程碑），接线从 R1 的税收改道开始。
    /// </summary>
    internal static class KingdomTreasury
    {
        /// <summary>读取金库余额（键缺失 = 0；异常/损坏 = 0）。</summary>
        internal static long Get(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return 0L;
                long value;
                k.data.get(SaveSchema.KingTreasury, out value);
                if (value < 0L) return 0L;   // 自愈：负数余额是坏档，按 0 处理（永不把负数传给下游算术）
                return value;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 读王国金库失败: " + e.Message);
                return 0L;
            }
        }

        /// <summary>
        /// 存入金库（amount 必须 &gt; 0），返回存后余额。
        /// 默认按"税收类流入"记账；R1 的进贡/遗产等路径请用带 <see cref="FlowKind"/> 的重载。
        /// </summary>
        internal static long Deposit(Kingdom k, long amount, string reason)
        {
            return Deposit(k, amount, FlowKind.Tax, reason);
        }

        /// <summary>存入金库并显式指定流水类别（amount ≤ 0 或总开关关闭时是空操作）。</summary>
        internal static long Deposit(Kingdom k, long amount, FlowKind kind, string reason)
        {
            try
            {
                if (k == null || k.data == null) return 0L;
                long current = Get(k);
                if (amount <= 0L) return current;
                // 镜像纪律：总开关关闭 → 不写任何东西（金库冻结为只读）
                if (!Models.UnrestConfig.Instance.EconReworkEnabled) return current;

                // 溢出保护：不做环绕（环绕会让富豪国突然变穷，属于"算错钱"级 bug）
                long next = (current > long.MaxValue - amount) ? long.MaxValue : current + amount;
                // 原版 set 内置容器懒初始化（custom_data_long == null 时自动 new），无需手工判空
                k.data.set(SaveSchema.KingTreasury, next);
                MoneyFlow.Record(null, k, amount, kind, reason);
                return next;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 王国金库存入失败: " + e.Message);
                return Get(k);
            }
        }

        /// <summary>
        /// 从金库支出：实付 = min(want, 余额)，返回**实付额**（永不透支、永不造钱）。
        /// 默认按"俸禄类流出"记账；R1 的内帑/消费路径请用带 <see cref="FlowKind"/> 的重载。
        /// </summary>
        internal static long Withdraw(Kingdom k, long want, string reason)
        {
            return Withdraw(k, want, FlowKind.Salary, reason);
        }

        /// <summary>从金库支出并显式指定流水类别；不足额的部分在流水 note 里注明 shortfall。</summary>
        internal static long Withdraw(Kingdom k, long want, FlowKind kind, string reason)
        {
            try
            {
                if (k == null || k.data == null) return 0L;
                if (want <= 0L) return 0L;
                // 镜像纪律：总开关关闭 → 不写任何东西（金库冻结为只读）
                if (!Models.UnrestConfig.Instance.EconReworkEnabled) return 0L;

                long balance = Get(k);
                long paid = want < balance ? want : balance;
                if (paid <= 0L) return 0L;

                k.data.set(SaveSchema.KingTreasury, balance - paid);
                long shortfall = want - paid;
                // shortfall > 0 时才拼字符串（常态零分配）
                string note = shortfall > 0L
                    ? reason + " shortfall=" + shortfall.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : reason;
                MoneyFlow.Record(k, null, paid, kind, note);
                return paid;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 王国金库支出失败: " + e.Message);
                return 0L;
            }
        }

        /// <summary>本年流入合计（MoneyFlow 的有界聚合，只读；年界后归零）。</summary>
        internal static long AnnualInflow(Kingdom k)
        {
            try
            {
                return MoneyFlow.Aggregate(k).Inflow;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 王国金库年流入聚合失败: " + e.Message);
                return 0L;
            }
        }
    }
}

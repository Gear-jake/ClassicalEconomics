using EconomyMod.Core.Data;
using UnityEngine;

namespace EconomyMod.Core.Treasury
{
    /// <summary>
    /// 【R1 · 数据层】城市金库。
    ///
    /// 原版**已经有**城市金库的概念 —— 就是城市的 `gold` 资源（`City.getResourcesAmount("gold")`）。
    /// 所以本类**不新增存储**，只是把它的读写收口成一对有纪律的封装：
    ///   · 存：`City.addResourcesToRandomStockpile("gold", n)`（原版收口点，会分摊到各仓库）；
    ///   · 取：`City.takeResource("gold", n)`（原版收口点，自动按库存截断）。
    ///
    /// 铁律（与 KingdomTreasury 同款）：
    ///   1. **实付/实收按"前后差值"计量** —— 原版仓库有上限、也可能只收下一部分，
    ///      所以入库额 = 写入后余额 - 写入前余额，收款额 = 取出前余额 - 取出后余额。
    ///      这样"记的钱"永远等于"真正动过的钱"，守恒门禁才有意义；
    ///   2. **永不写负数**：Withdraw 实付 ≤ 余额，不足只记 shortfall 不造钱；
    ///   3. **总开关或金库开关关闭时是纯只读的**（R0/R1 镜像承诺）。
    /// </summary>
    internal static class CityTreasury
    {
        /// <summary>原版金币资源 id（城市仓库的唯一金币资源键）。</summary>
        private const string GoldResource = "gold";

        /// <summary>读城市金库余额（异常/无城市 = 0）。</summary>
        internal static int Get(City c)
        {
            try
            {
                if (c == null) return 0;
                int amount = c.getResourcesAmount(GoldResource);
                return amount > 0 ? amount : 0;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 读城市金库失败: " + e.Message);
                return 0;
            }
        }

        /// <summary>
        /// 入城市金库（amount ≤ 0 或开关关闭时是空操作）。
        /// 返回**实际入库额**（原版仓库有上限时可能小于 amount —— 少的钱没有凭空产生，也就不会记账）。
        /// </summary>
        internal static int Deposit(City c, int amount, FlowKind kind, string reason)
        {
            try
            {
                if (c == null || amount <= 0) return 0;
                if (!Models.UnrestConfig.Instance.EconReworkEnabled) return 0;
                if (!Models.UnrestConfig.Instance.TreasuryEnabled) return 0;

                int before = Get(c);
                c.addResourcesToRandomStockpile(GoldResource, amount);
                int after = Get(c);
                int added = after > before ? after - before : 0;
                if (added <= 0) return 0;

                MoneyFlow.Record(null, c, added, kind, reason);
                return added;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 城市金库入库失败: " + e.Message);
                return 0;
            }
        }

        /// <summary>
        /// 从城市金库支出：实付 = min(want, 余额)，返回**实付额**（永不透支）。
        /// 不足额的部分在流水 note 里注明 shortfall。
        /// </summary>
        internal static int Withdraw(City c, long want, FlowKind kind, string reason)
        {
            try
            {
                if (c == null || want <= 0L) return 0;
                if (!Models.UnrestConfig.Instance.EconReworkEnabled) return 0;
                if (!Models.UnrestConfig.Instance.TreasuryEnabled) return 0;

                int before = Get(c);
                if (before <= 0) return 0;
                int asked = want > before ? before : (int)want;

                c.takeResource(GoldResource, asked);
                int after = Get(c);
                int paid = before - after;
                if (paid <= 0) return 0;

                long shortfall = want - paid;
                string note = shortfall > 0L
                    ? reason + " shortfall=" + shortfall.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : reason;
                MoneyFlow.Record(c, null, paid, kind, note);
                return paid;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 城市金库支出失败: " + e.Message);
                return 0;
            }
        }

        /// <summary>【F5 基数】累加本年入城的市民税（只有税收路径调用；消费回补/遗产不计入）。</summary>
        internal static void AddAnnualTaxInflow(City c, int amount)
        {
            if (c == null || amount <= 0) return;
            try
            {
                var data = CityEconomy.Of(c);
                if (data == null) return;
                data.AnnualTaxInflow += amount;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 城市税收流入镜像失败: " + e.Message);
            }
        }

        /// <summary>本年入城的市民税（MoneyFlow 聚合的只读镜像；年界后清零）。</summary>
        internal static long AnnualTaxInflow(City c)
        {
            try
            {
                if (c == null) return 0L;
                var data = CityEconomy.Of(c);
                return data != null ? data.AnnualTaxInflow : 0L;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 读城市税收流入镜像失败: " + e.Message);
                return 0L;
            }
        }

        /// <summary>年界清零（年度结算读完基数后调用）。</summary>
        internal static void ResetAnnualInflow(City c)
        {
            try
            {
                if (c == null) return;
                var data = CityEconomy.Of(c);
                if (data != null) data.AnnualTaxInflow = 0L;
            }
            catch (System.Exception) { }
        }
    }
}

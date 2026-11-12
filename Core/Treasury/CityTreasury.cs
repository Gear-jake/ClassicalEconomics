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

        // ═══════════════════════════════════════════════════════════════════════
        // 【2-D】逐城 4 阶层税率：存档 ⇄ CityEconomyData 的翻译层
        //
        // 分工（与 2-C 的契约）：
        //   · **内存权威** = `CityEconomyData.TaxRateNoble/Soldier/Burgher/Commoner`（float，-1 = 未设置），
        //     读取方（PatchTaxFlow / UI）直接读它，未设置时回退 `UnrestConfig.EstateRate*` 全局默认；
        //   · **本类只做持久化**：不另建第二份状态，避免"滑块写一份、存档读另一份"的双头。
        //
        // 存档格式（定案）：`city.data.custom_data_long` 的 4 个键 `rb_city_tax_<后缀>`，
        //   **值 = 千分比 0..600**（税率 × 1000）。选它而不是字符串的理由：
        //     ① 无 `float.Parse`/`ToString`，也就没有 CultureInfo（逗号小数点）与分配问题；
        //     ② 0.1% 精度，UI 步长 1% 时往返无损；读回再钳到 [0, 0.60] 可自愈被手改坏的档；
        //     ③ 整数比较使"是否等于全局默认"这个判断不受浮点误差影响。
        //
        // 写策略（**只写非默认值**，避免 100 城 × 4 键的存档膨胀）：
        //   v < 0（未设置）        → **什么都不做**（不动盘上的键；这样"总开关关闭/热重载清表"
        //                             不会把玩家已经存下的设置误删）；
        //   v ≥ 0 且 == 全局默认   → **删键**（玩家显式调回默认 ⇒ 必须删，否则下次读档又被旧键顶回去）；
        //   v ≥ 0 且 ≠ 全局默认   → 写键。
        //
        // 读策略：缺键 ⇒ 内存置 -1 ⇒ 回退全局默认 ⇒ **老档零迁移成本**（行为等同第 1 波之前）。
        // 年度重置：税率为玩家设定，**不得每年清零**；本类只提供 ResetAnnualInflow（清税流入镜像），
        //   不触碰税率。整表清空只发生在 AnnualEconomy.Reset()（换局/新地图/热重载）——
        //   而那时税值由紧接着的 LoadWorldReady → LoadCityTax 从键里重新读回。
        // ═══════════════════════════════════════════════════════════════════════

        /// <summary>千分比上限：税率上限 0.60 ⇒ 600。</summary>
        internal const int CityTaxPermilleMax = 600;

        /// <summary>税率 → 千分比（四舍五入 + 钳到 [0, 600]；负数按 0 处理，调用方应先判 -1）。</summary>
        internal static int TaxPermilleOf(float rate)
        {
            if (rate <= 0f) return 0;
            if (rate >= 0.60f) return CityTaxPermilleMax;
            int permille = (int)System.Math.Round(rate * 1000.0);
            if (permille < 0) permille = 0;
            if (permille > CityTaxPermilleMax) permille = CityTaxPermilleMax;
            return permille;
        }

        /// <summary>千分比 → 税率（缺省/坏值钳到 [0, 0.60]）。</summary>
        internal static float TaxRateOfPermille(long permille)
        {
            if (permille <= 0L) return 0f;
            if (permille > CityTaxPermilleMax) permille = CityTaxPermilleMax;
            return (float)(permille / 1000.0);
        }

        /// <summary>
        /// 该阶层此刻配置里的全局默认税率（= UI 上"复位"要回到的值）。
        /// 直接转发 <c>EstateProfile.RateOf</c>（它内部读 UnrestConfig.EstateRate*）——
        /// **不自己复制一份 switch**：2-C 的 <c>CityEconomy.TryResolveRate</c> 用的就是它，
        /// 两处若各写一份，改配置时会出现"UI 说复位到 A、结算按 B 算"。
        /// </summary>
        internal static float DefaultTaxRateOf(int estate)
        {
            return Estates.EstateProfile.RateOf(estate);
        }

        /// <summary>
        /// 该城该阶层的**有效税率**（逐城已设值优先，否则全局默认）。
        /// 纯转发 <see cref="CityEconomy.TaxRateOf"/>（2-C 的税链主入口），保证"UI 显示 / 结算 / 存档比对"
        /// 三处永远是同一个数。
        /// </summary>
        internal static float TaxRateOf(City c, int estate)
        {
            return CityEconomy.TaxRateOf(c, estate);
        }

        /// <summary>
        /// 取该城该阶层的有效税率。**<paramref name="rate"/> 恒为可直接使用的值**
        /// （城市无效/未设置时就是全局默认）；返回 <c>true</c> = 该城有自定义值，
        /// <c>false</c> = 在吃全局默认（含"城市无效/配置未就绪"，此时 rate 为 0）。
        /// <para>⚠️ 判断"是否自定义"必须对比 <see cref="CityEconomy.StoredTaxRateOf"/>（&lt;0 = 未设置），
        /// 不能拿 effective == 默认值去比 —— 0.0 是合法的免税值。</para>
        /// </summary>
        internal static bool TryGetTaxRate(City c, int estate, out float rate)
        {
            rate = CityEconomy.TaxRateOf(c, estate);
            try
            {
                return CityEconomy.StoredTaxRateOf(c, estate) >= 0f;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>
        /// 设置该城该阶层税率（UI 滑块的落点）。<paramref name="rate"/> &lt; 0 表示"复位为全局默认"
        /// （内存置未设置哨兵）。钳制与写入全部转发 <see cref="CityEconomy.SetTaxRate"/>，
        /// **不写盘**——落盘由存盘 prefix 统一做（<see cref="SaveCityTax"/>），
        /// 这样拖动滑块不会每帧产生一次存档写。返回是否真的变化了。
        /// </summary>
        internal static bool SetTaxRate(City c, int estate, float rate)
        {
            try
            {
                return CityEconomy.SetTaxRate(c, estate, rate);
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>
        /// 把该城 4 个税率落盘（存盘 prefix 调用）。只写非默认值，见文件头写策略表。
        /// 每城最多 4 次字典操作；无 I/O、无分配。
        /// </summary>
        internal static void SaveCityTax(City c)
        {
            try
            {
                if (c == null || c.data == null) return;
                var data = CityEconomy.Of(c);
                if (data == null) return;

                for (int estate = 0; estate < Estates.EstateProfile.Count; estate++)
                {
                    // 已存值走 2-C 的只读入口（-1 = 未设置）；不自己 switch 字段，避免两处口径分叉
                    float stored = CityEconomy.StoredTaxRateOf(c, estate);
                    if (stored < 0f) continue;               // 未设置 ⇒ 不动盘上的键（见写策略表）

                    string key = SaveSchema.CityTax(SaveSchema.CityTaxSuffixes[estate]);
                    int permille = TaxPermilleOf(stored);
                    int defaultPermille = TaxPermilleOf(DefaultTaxRateOf(estate));

                    try
                    {
                        if (permille == defaultPermille)
                        {
                            // 显式等于全局默认 ⇒ 删键（否则下次读档会被旧键顶回自定义值）
                            c.data.removeLong(key);
                        }
                        else
                        {
                            c.data.set(key, (long)permille);
                        }
                    }
                    catch (System.Exception) { }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 城市税率落盘失败: " + e.Message);
            }
        }

        /// <summary>
        /// 从存档读回该城 4 个税率（世界就绪后调用）。缺键 ⇒ 内存置 -1（回退全局默认）。
        /// 老档没有这些键 ⇒ 全部 -1 ⇒ 行为等同第 1 波之前，**无需任何迁移代码**。
        /// </summary>
        internal static void LoadCityTax(City c)
        {
            try
            {
                if (c == null || c.data == null) return;
                var data = CityEconomy.Of(c);
                if (data == null) return;

                int loaded = 0;
                for (int estate = 0; estate < Estates.EstateProfile.Count; estate++)
                {
                    string key = SaveSchema.CityTax(SaveSchema.CityTaxSuffixes[estate]);
                    long permille = long.MinValue;           // 哨兵：区分"缺键"与"值是 0"
                    try { c.data.get(key, out permille, long.MinValue); }
                    catch (System.Exception) { permille = long.MinValue; }

                    if (permille == long.MinValue)
                    {
                        CityEconomy.SetTaxRate(c, estate, -1f);   // 缺键 ⇒ 未设置（回退全局默认）
                        continue;
                    }
                    CityEconomy.SetTaxRate(c, estate, TaxRateOfPermille(permille));
                    loaded++;
                }
                if (loaded > 0)
                {
                    try { PerfCounters.AddCount("citytax.loaded", loaded); } catch (System.Exception) { }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 城市税率读档失败（按全局默认处理）: " + e.Message);
            }
        }
    }
}

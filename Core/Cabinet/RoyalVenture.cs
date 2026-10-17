using System;
using System.Collections.Generic;
using EconomyMod.Core.Data;
using EconomyMod.Core.Market;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;

namespace EconomyMod.Core.Cabinet
{
    /// <summary>
    /// 【R5.4 王室专营（皇庄 / 皇店）】国库自己下场做买卖：
    ///
    ///   **每年收购**（国库 → 首都城库，货反向走）：
    ///     budget = min(国库 × royal_venture_share（默认 0.25）, 首都库存 × 国家价)
    ///     units  = floor(budget / 国家价)
    ///     城库 Deposit(units × 国家价)（FlowKind.RoyalVenture）；国库 Withdraw(同额)
    ///     首都库存 -= units；皇店库存 += units（**货也跟着走，不许凭空多出货**）
    ///
    ///   **参与流通**（下一年起）：皇店库存作为该国该货种的**优先卖家**参与城际结算：
    ///     买方城付 m → 国库（国库进款），皇店库存 -= q，买方库存 += q
    ///
    /// **守恒**：收购是"国库→城库 + 城货→皇店"；售出是"买方城→国库 + 皇店货→买方"。
    /// 两条腿都是**钱货各走一次**，没有凭空造钱、也没有凭空造货。
    ///
    /// **与民争利要付代价**：每年 `CabinetPressure += royal_venture_pressure`（默认 2.0/年）。
    ///
    /// **与专营令的关系**：皇店是国库自己当卖家 ⇒ 它的成交**不再被专营令抽成**
    /// （专营令抽的是"城市卖家"的钱，抽国库等于把钱从左手倒右手），刻意如此。
    ///
    /// 门控：`econ_rework_enabled && royal_venture_enabled && treasury_enabled`，
    /// 缺一即**一分钱不动、一件货不搬**（等价纯原版）。
    ///
    /// 数据：`rb_nat_royal_stock`（库存单位数）/ `rb_nat_royal_good`（货种序号 + 1），随档保存。
    /// </summary>
    internal static class RoyalVenture
    {
        private const float FallbackShare = 0.25f;     // royal_venture_share
        private const float FallbackPressure = 2.0f;   // royal_venture_pressure

        /// <summary>三个门槛全开才算王室专营生效。</summary>
        internal static bool Enabled()
        {
            var c = UnrestConfig.Instance;
            if (c == null) return false;
            return c.EconReworkEnabled && c.RoyalVentureEnabled && c.TreasuryEnabled;
        }

        /// <summary>国库拿多少比例去收购（钳 [0, 1]）。</summary>
        internal static float Share()
        {
            var c = UnrestConfig.Instance;
            float s = c != null ? c.RoyalVentureShare : FallbackShare;
            if (s < 0f) s = 0f;
            if (s > 1f) s = 1f;
            return s;
        }

        /// <summary>与民争利的每年民怨增量（钳 ≥ 0）。</summary>
        internal static float Pressure()
        {
            var c = UnrestConfig.Instance;
            float p = c != null ? c.RoyalVenturePressure : FallbackPressure;
            return p < 0f ? 0f : p;
        }

        /// <summary>皇店库存（单位数；纯读）。</summary>
        internal static long StockOf(Kingdom k)
        {
            if (k == null || k.data == null) return 0L;
            try
            {
                long v;
                k.data.get(SaveSchema.NationRoyalStock, out v);
                return v > 0L ? v : 0L;
            }
            catch (Exception) { return 0L; }
        }

        /// <summary>皇店经营的货种 id（空 = 无；纯读）。</summary>
        internal static string GoodOf(Kingdom k)
        {
            if (k == null || k.data == null) return null;
            try
            {
                long v;
                k.data.get(SaveSchema.NationRoyalGood, out v);
                if (v <= 0L) return null;
                int idx = (int)v - 1;
                if (idx < 0 || idx >= SpecialtyCatalog.Count) return null;
                var def = SpecialtyCatalog.At(idx);
                return def != null ? def.Id : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>特产 id → 存档序号（1 基；找不到返回 0）。</summary>
        internal static long CodeOf(string specialtyId)
        {
            if (string.IsNullOrEmpty(specialtyId)) return 0L;
            for (int i = 0; i < SpecialtyCatalog.Count; i++)
            {
                var def = SpecialtyCatalog.At(i);
                if (def != null && string.Equals(def.Id, specialtyId, StringComparison.Ordinal)) return i + 1L;
            }
            return 0L;
        }

        private static void SetStock(Kingdom k, long units)
        {
            if (k == null || k.data == null) return;
            try { k.data.set(SaveSchema.NationRoyalStock, units > 0L ? units : 0L); } catch (Exception) { }
        }

        private static void SetGoodCode(Kingdom k, long code)
        {
            if (k == null || k.data == null) return;
            try { k.data.set(SaveSchema.NationRoyalGood, code > 0L ? code : 0L); } catch (Exception) { }
        }

        /// <summary>该国皇店是否正在经营该货种且有存货（市场拆账的读路径）。</summary>
        internal static bool HasStockFor(Kingdom k, string specialtyId)
        {
            if (!Enabled() || k == null || string.IsNullOrEmpty(specialtyId)) return false;
            if (StockOf(k) <= 0L) return false;
            string good = GoodOf(k);
            return !string.IsNullOrEmpty(good) && string.Equals(good, specialtyId, StringComparison.Ordinal);
        }

        /// <summary>调整皇店库存（delta 可正可负；库存与货种同时维护）。</summary>
        internal static void AddStock(Kingdom k, string specialtyId, long delta)
        {
            if (k == null || delta == 0L) return;
            long stock = StockOf(k);
            long code = CodeOf(specialtyId);
            if (delta > 0L && code <= 0L) return;              // 未知货种：拒绝入货
            long curCode = CodeOf(GoodOf(k));
            if (delta > 0L && stock > 0L && curCode != code)
            {
                // 货种变了且旧库存还有货：先把旧货清零（不凭空转移货种），再进新货
                SetStock(k, 0L);
                stock = 0L;
            }
            long next = stock + delta;
            if (next < 0L) next = 0L;
            SetStock(k, next);
            if (next > 0L && code > 0L) SetGoodCode(k, code);
            else if (next == 0L) SetGoodCode(k, 0L);
        }

        /// <summary>国家价（优先用市场牌价；取不到则用基准价）。</summary>
        private static int PriceOf(Kingdom k, SpecialtyDef def)
        {
            int p = 0;
            try { if (k != null && k.data != null) p = MarketBoard.PriceOf(k.data.id, def.Id); } catch (Exception) { p = 0; }
            if (p <= 0) p = SpecialtyCatalog.PriceOf(def, 1f);
            return p;
        }

        /// <summary>每年一次：收购首都库存 + 与民争利涨民怨。返回本年全国收购总额（诊断用）。</summary>
        internal static long RunYear(int year)
        {
            if (!Enabled()) return 0L;
            List<Kingdom> kingdoms;
            try { kingdoms = GameHelpers.KingdomSnapshot(); } catch (Exception) { return 0L; }
            if (kingdoms == null) return 0L;

            long total = 0L;
            for (int i = 0; i < kingdoms.Count; i++)
            {
                var k = kingdoms[i];
                if (k == null || k.data == null) continue;
                try
                {
                    var capital = k.capital;                                   // 皇店所在地：首都
                    if (capital == null) continue;
                    string good = CityEconomy.GetSpecialty(capital);
                    if (string.IsNullOrEmpty(good)) continue;
                    var def = SpecialtyCatalog.Lookup(good);
                    if (def == null) continue;

                    int price = PriceOf(k, def);
                    if (price <= 0) continue;

                    long treasury = KingdomTreasury.Get(k);
                    if (treasury <= 0L) continue;
                    long share = (long)(treasury * (double)Share());

                    var cData = CityEconomy.Of(capital);
                    long cityStock = cData != null ? cData.SpecialtyStock : 0L;
                    if (cityStock <= 0L) continue;
                    long affordable = cityStock * (long)price;

                    long budget = Math.Min(share, affordable);
                    if (budget <= 0L) continue;
                    long units = budget / price;                               // 向下取整：买不起 1 单位就不买
                    if (units <= 0L) continue;
                    long coins = units * (long)price;

                    // 钱：国库 → 城库（先存后扣，按"实收"结算，差额留在国库 ⇒ 不造钱）
                    int got = CityTreasury.Deposit(capital, (int)coins, FlowKind.RoyalVenture, "皇庄收购:" + good);
                    if (got <= 0) continue;
                    long spent = KingdomTreasury.Withdraw(k, got, FlowKind.RoyalVenture, "皇庄收购:" + good);
                    if (spent != got)
                    {
                        // 国库不足额（并发/上限）：把差额退回城库，守恒不破
                        try { CityTreasury.Withdraw(capital, got - spent, FlowKind.RoyalVenture, "皇庄收购:退款"); } catch (Exception) { }
                    }
                    long paidUnits = spent / price;                            // 实付多少就提多少货
                    if (paidUnits <= 0L) continue;

                    // 货：首都 → 皇店（货也跟着走，绝不凭空多出货）
                    try { cData.SpecialtyStock -= (int)paidUnits; } catch (Exception) { }
                    AddStock(k, good, paidUnits);

                    try { MoneyFlow.Record(k, capital, spent, FlowKind.RoyalVenture, good); } catch (Exception) { }
                    total += spent;

                    // 与民争利要付代价
                    int pressure = (int)Math.Round(Pressure());
                    if (pressure > 0) { try { CabinetPressure.Add(k, pressure); } catch (Exception) { } }

                    if (UnrestConfig.Instance != null && UnrestConfig.Instance.LogToWorldLog)
                        GameHelpers.Log($"[经济][R5.4] 皇庄收购 {good} {paidUnits} 件（付 {spent} 金，国库余额 {KingdomTreasury.Get(k)}，民怨 +{pressure}）");
                }
                catch (Exception) { }
            }
            return total;
        }

        /// <summary>
        /// 皇店卖一单（由 NationalMarket 在城际结算里调用，作为**优先卖家**）：
        /// 买方城付钱 → 国库实收；皇店库存减少、买方库存增加。返回国库**实收**额（0 = 没成交）。
        /// </summary>
        internal static long SellOnce(Kingdom k, string specialtyId, City buyer, int price, float buyControl)
        {
            if (!HasStockFor(k, specialtyId)) return 0L;
            if (buyer == null || buyer == k.capital) return 0L;                 // 不卖给自己首都（自买自卖无意义）
            if (price <= 0) return 0L;

            long stock = StockOf(k);
            int qty = stock < 2L ? (int)stock : (int)(stock / 2L);              // 与城市卖家同口径：计划量 = 库存×0.5
            if (qty < 1) qty = (int)stock;
            if (qty < 1) return 0L;

            float ctrl = buyControl < 0f ? 0f : (buyControl > 1f ? 1f : buyControl);
            long amount = (long)Math.Round(qty * (double)price * ctrl);
            if (amount <= 0L) return 0L;

            int paid = CityTreasury.Withdraw(buyer, amount, FlowKind.RoyalVenture, "皇店:" + specialtyId);
            if (paid <= 0) return 0L;
            long gotK = KingdomTreasury.Deposit(k, paid, FlowKind.RoyalVenture, "皇店售出:" + specialtyId);
            if (gotK != paid)
            {
                // 国库实收不足：差额退回买方（守恒不破）
                try { CityTreasury.Deposit(buyer, (int)(paid - gotK), FlowKind.RoyalVenture, "皇店:退款"); } catch (Exception) { }
            }

            AddStock(k, specialtyId, -qty);
            try { CityEconomy.Of(buyer).SpecialtyStock += qty; } catch (Exception) { }
            try { MoneyFlow.Record(buyer, k, gotK, FlowKind.RoyalVenture, specialtyId); } catch (Exception) { }
            return gotK;
        }

        /// <summary>世界卸载/重载：无静态世界引用需要清（数据都在存档键里），保留占位以便统一调用。</summary>
        internal static void ClearWorldReferences() { }
    }
}
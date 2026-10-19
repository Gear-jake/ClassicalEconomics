using ai.behaviours;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【R1 · F3/F5】税收链改道。
    ///
    /// 原版链（已核实 `BehActorGiveTax`）：
    ///   市民：`loot × getTaxRateLocal()` **全额**以 loot 形式给城主 → 自己拿剩余；`paidTax` 清 loot + 扣幸福。
    ///   城主：`loot × getTaxRateTribute()` 以 loot 形式给国王，税后 50% 存城市 gold、50% 归自己。
    ///
    /// 改道后：
    ///   市民：税后自留**不变**；税部分 = **80% 入城市金库** + **20% 城主提成**（`leader_cut`，合法火耗，
    ///         保留贪婪 trait 的油水）；`paidTax` 照调（原版手感：特效 + 幸福扣减）。
    ///   城主：不再个人进贡（改为年度从城库上缴，见 `TreasuryEngine`），只 `takeAllOwnLoot()`
    ///         —— 他的 20% 提成与自工 loot 一并转成个人钱包。
    ///
    /// 守恒纪律：`toTreasury = tax - leaderCut`（**补数形式**），两边之和恒等于 `tax`；
    /// 城主不存在时提成也并入城库 —— 不造钱也不漏钱。
    ///
    /// 安全线：`!econ_rework_enabled || !treasury_enabled || 缺城市/缺王国` → `return true` 走原版（镜像）。
    /// </summary>
    internal static class PatchTaxFlow
    {
        private const string HarmonyId = "com.classicaleconomics.taxflow";
        private static bool _installed;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var target = AccessTools.Method(typeof(BehActorGiveTax), "execute");
                if (target == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 税收改道：BehActorGiveTax.execute 未找到，补丁未安装");
                    return;
                }
                new Harmony(HarmonyId).Patch(target,
                    prefix: new HarmonyMethod(typeof(PatchTaxFlow), nameof(Prefix)));
                Debug.Log("[ClassicalEconomics] 税收改道补丁已安装（BehActorGiveTax.execute prefix）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 税收改道补丁安装失败: " + e.Message);
            }
        }

        /// <summary>安全线：两个开关都必须开。</summary>
        private static bool Enabled()
        {
            var cfg = UnrestConfig.Instance;
            return cfg.EconReworkEnabled && cfg.TreasuryEnabled;
        }

        private static float LeaderCut()
        {
            float cut = UnrestConfig.Instance.LeaderCut;
            if (cut < 0f) return 0f;
            if (cut > 1f) return 1f;
            return cut;
        }

        /// <summary>
        /// 完全接管 `execute`：返回 false 表示原版方法不再执行（`__result` 已显式给出）。
        /// 任何一个安全线命中都返回 true = 原版行为不变。
        /// </summary>
        private static bool Prefix(Actor pActor, ref BehResult __result)
        {
            if (!Enabled()) return true;          // 镜像：原版照跑
            if (pActor == null) return true;
            var city = pActor.city;
            if (city == null) return true;

            try
            {
                // 国王不纳税（原版保留）
                if (pActor.isKing())
                {
                    pActor.takeAllOwnLoot();
                    __result = BehResult.Continue;
                    return false;
                }
                // 无城主：原版保留（钱全归自己）
                if (!city.hasLeader())
                {
                    pActor.takeAllOwnLoot();
                    __result = BehResult.Continue;
                    return false;
                }
                // 城主：不再个人进贡（F5 改为年度从城库上缴）
                if (pActor.isCityLeader())
                {
                    pActor.takeAllOwnLoot();
                    __result = BehResult.Continue;
                    return false;
                }

                var kingdom = pActor.kingdom;
                if (kingdom == null) return true;  // 安全线：无王国 → 原版

                int loot = pActor.loot;
                if (loot > 0)
                {
                    float rate = kingdom.getTaxRateLocal();
                    int tax = (int)(loot * rate);
                    // 【2026-10-19 忠诚度 → 城市】只缩放**这一次征收的应收额**（征收前），位置必须在
                    // "拆分 80/20 之前"：
                    //   · 金币仍从纳税人 loot 里出 ⇒ keep = loot - tax ⇒ keep + tax == loot ✓ 不造不漏；
                    //   · leaderCut / toTreasury 都在**缩放后的** tax 上用补数形式算
                    //     ⇒ toTreasury + leaderCut == tax **结构上恒成立** ✓（守恒由构造保证，不是巧合）；
                    //   · 不改 getTaxRateLocal() 语义、不改 80/20 分成口径 ✓。
                    // 信息不足（样本不够）/中立国/取不到值 ⇒ 乘子 1.0 ⇒ 与原版行为完全一致 ✓。
                    float loyaltyMul = Core.CityLoyalty.TaxMultiplier(city);
                    if (loyaltyMul != 1f)
                    {
                        tax = (int)(tax * loyaltyMul);
                        if (tax < 0) tax = 0;
                        if (tax > loot) tax = loot;      // 兜底：永不超过实际 loot
                    }
                    int keep = loot - tax;
                    int leaderCut = (int)(tax * LeaderCut());
                    if (leaderCut < 0) leaderCut = 0;
                    if (leaderCut > tax) leaderCut = tax;
                    int toTreasury = tax - leaderCut;   // 补数形式：不造钱、不漏钱

                    // 先清算 loot（原版手感：特效 + 幸福扣减）再分配 ——
                    // 即便后续某步异常，同一份 loot 也不会被收第二次
                    pActor.paidTax(rate, "fx_money_paid_tax");
                    pActor.addMoney(keep);

                    var leader = city.leader;
                    if (leaderCut > 0)
                    {
                        if (leader != null && leader.isAlive()) leader.addLoot(leaderCut);
                        else toTreasury += leaderCut;   // 无人可领 → 并入城库（不销毁）
                    }
                    if (toTreasury > 0)
                    {
                        int added = CityTreasury.Deposit(city, toTreasury, FlowKind.Tax, "tax_80");
                        CityTreasury.AddAnnualTaxInflow(city, added);   // F5 进贡基数
                    }
                }
                __result = BehResult.Continue;
            }
            catch (System.Exception e)
            {
                // 不返回 true：本方法可能已改动过状态，交回原版会造成同一笔 loot 被收两次
                Debug.LogWarning("[经济] 税收改道异常: " + e);
                __result = BehResult.Continue;
            }
            return false;
        }
    }
}

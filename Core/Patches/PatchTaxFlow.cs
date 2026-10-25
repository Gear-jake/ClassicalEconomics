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
    /// 【S2 · 2026-10-24】外交大修在场时**只有城主分支让位**（`return true` 走原版 → 它的 `payTributeToKing` 接管），
    /// 市民分支不变。取舍理由与币流影响见 docs/计划-方案B-外交大修按语义分工.md §2。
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

            // 【兼容模式 P1-a · 2026-10-22】与「帝盒 / 外交大修 / 近代战争」共存时让位：
            //   本补丁改的是**原版钱流**，三方都有同类系统 ⇒ 装了就会双计/互相抽干（见 docs/兼容-功能覆盖矩阵与处置.md）。
            //   ⚠️ 未开启兼容时行为与今天**完全一致**（门禁 tools/Test-CompatMode.ps1 锁死这条）。
            if (Compat.CompatMode.Active)
            {
                UnityEngine.Debug.Log("[ClassicalEconomics] 兼容模式：跳过补丁 PatchTaxFlow（原版钱流让位给第三方）");
                return;
            }            try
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

        private static bool _dujYieldLogged;

        /// <summary>只记一次：实机日志要能看出「税链已切换到外交大修」，否则数值对不上时无从判断。</summary>
        private static void LogDujYieldOnce()
        {
            if (_dujYieldLogged) return;
            _dujYieldLogged = true;
            Debug.Log("[ClassicalEconomics] 税链来源=外交大修：城主上缴交回原版链（它的 payTributeToKing 接管）；市民分支仍归我方"); 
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
                // 【2026-10-24 S2 · 外交大修】城主上缴交回原版链，由它的 `Patch_PayTribute` 接管。
                //   它只 patch `BehActorGiveTax.payTributeToKing` —— 正好就是**这一条分支**；
                //   市民分支**仍归我们**，所以城市金库 / F5 进贡 / 银行 / 流水都不会断粮。
                //   不这么做的话，下面那句 `takeAllOwnLoot()` 会让原版永远调不到 `payTributeToKing`，
                //   它的补丁就成了死代码 ⇒ 它的国库只剩「打赢战争的赔款」，
                //   禁军征不上兵、发不出饷（每年解甲 1/4 + 伤害 −25%）、军械永远不升级。
                if (Compat.CompatMode.DujActive)
                {
                    LogDujYieldOnce();
                    return true;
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

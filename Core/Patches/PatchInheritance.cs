using System;
using EconomyMod.Models;
using EconomyMod.Core.Treasury;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>build719 的 checkDeath 先执行 newKillAction，活着的击杀者已拿走死者的钱包和 loot。
    /// 非击杀遗产只取 die 返回后仍留在死者身上的余额。亲属与所属取自 die 清理关系之前。</summary>
    internal static class PatchInheritance
    {
        private const string HarmonyId = "com.classicaleconomics.inheritance";
        private static bool _installed;
        private const int ActorCurrencyCap = 99999; // build719 Actor.addLoot / addMoney

        private struct EstateState
        {
            internal bool Active;
            internal City City;
            internal Kingdom Kingdom;
            internal bool WasKing;
            internal Actor[] Heirs;
        }

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            if (Compat.CompatMode.Active)
            {
                Debug.Log("[ClassicalEconomics] 兼容模式：跳过补丁 PatchInheritance（原版钱流让位给第三方）");
                return;
            }

            try
            {
                var target = AccessTools.Method(typeof(Actor), "die",
                    new[] { typeof(bool), typeof(AttackType), typeof(bool), typeof(bool) });
                var kill = AccessTools.Method(typeof(Actor), "newKillAction",
                    new[] { typeof(Actor), typeof(Kingdom), typeof(AttackType) });
                if (target == null || kill == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 遗产补丁：build719 死亡挂点未找到，补丁未安装");
                    return;
                }
                var harmony = new Harmony(HarmonyId);
                // 【2026-12-07 用户裁定：谁截断谁赢，但我们的遗产/账本是它们没有的玩法 ⇒ 我们优先执行且不截断】
                //   AW3 / 帝盒 / Combat Gods 都打 Actor.die 与 newKillAction；给我们的挂点 Priority.First，
                //   保证在被它们的前缀截断之前先跑到（我们自己是 prefix+postfix，从不 return false）。
                harmony.Patch(kill,
                    prefix: new HarmonyMethod(typeof(PatchInheritance), nameof(KillPrefix)) { priority = Priority.First },
                    postfix: new HarmonyMethod(typeof(PatchInheritance), nameof(KillPostfix)) { priority = Priority.First });
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(PatchInheritance), nameof(Prefix)) { priority = Priority.First },
                    postfix: new HarmonyMethod(typeof(PatchInheritance), nameof(Postfix)) { priority = Priority.First });
                Debug.Log("[ClassicalEconomics] 遗产补丁已安装（Actor.die prefix+postfix，非击杀继承）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 遗产补丁安装失败: " + e.Message);
            }
        }

        private struct KillEstateState
        {
            internal long Estate;
            internal int LootBefore;
        }

        // 这里的 __instance 是 checkDeath 选中的原版击杀者。保持 newKillAction 自身的经验、物品和 loot 行为。
        private static void KillPrefix(Actor __instance, Actor pDeadUnit, ref KillEstateState __state)
        {
            if (Compat.CompatMode.Active || !__instance.isAlive() || pDeadUnit == null) return;
            __state.Estate = (long)pDeadUnit.money + pDeadUnit.loot;
            __state.LootBefore = __instance.loot;
        }

        private static void KillPostfix(Actor __instance, Actor pDeadUnit, KillEstateState __state)
        {
            if (__state.Estate <= 0L || Compat.CompatMode.Active) return;
            // 确认原版真正清空死者后才处理 loot 溢出，避免原版被其他补丁跳过时补发。
            if (pDeadUnit.money != 0 || pDeadUnit.loot != 0) return;
            long looted = Math.Max(0L, (long)__instance.loot - __state.LootBefore);
            long overflow = __state.Estate - looted;
            bool record = LedgerTransfer.Ready;
            // 只有原版 loot 确实触及容量上限才补差，避免把其他效果扣掉的 loot 当作溢出。
            long extra = __instance.loot == ActorCurrencyCap && __instance.isAlive()
                ? PayHeir(pDeadUnit, __instance, overflow, false, "estate_kill") : 0L;
            if (record) MoneyFlow.Record(pDeadUnit, __instance, Math.Min(looted, __state.Estate) + extra,
                FlowKind.Inheritance, "estate_kill");
        }

        private static void Prefix(Actor __instance, bool pDestroy, ref EstateState __state)
        {
            if (Compat.CompatMode.Active || __instance == null || pDestroy) return;
            try
            {
                if (!__instance.isAlive() || (long)__instance.money + __instance.loot <= 0L) return;
                __state.City = __instance.city;
                __state.Kingdom = __instance.kingdom;
                __state.WasKing = __instance.isKing();
                __state.Heirs = InheritanceEngine.FindFamilyHeirs(__instance);
                __state.Active = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[经济] 遗产捕获异常: " + e);
            }
        }

        private static void Postfix(Actor __instance, AttackType pType, EstateState __state)
        {
            if (!__state.Active || Compat.CompatMode.Active) return;
            try
            {
                if (__instance.isAlive()) return;  // die 被短路时不能结算活人
                // 只取本次真实死亡的实存余额。原版击杀已在 die 之前清空，绝不补发旧快照。
                long estate = (long)__instance.giveAllMoney() + __instance.giveAllLoot();
                if (estate <= 0L) return;

                var heirs = __state.Heirs;
                int aliveCount = 0;
                foreach (var heir in heirs)
                    if (heir.isAlive()) aliveCount++;

                bool useTreasury = LedgerTransfer.Ready;
                var rate = useTreasury ? UnrestConfig.Instance.InheritFamilyRate : 0.4f;
                long toFamily = InheritanceEngine.FamilyPortion(estate, aliveCount, rate, useTreasury);
                long toTreasury = estate - toFamily;

                long paidFamily = 0L;
                if (aliveCount > 0)
                {
                    int recipient = 0;
                    foreach (var heir in heirs)
                    {
                        if (!heir.isAlive()) continue;
                        var share = InheritanceEngine.EqualShare(toFamily, aliveCount, recipient++);
                        paidFamily += PayHeir(__instance, heir, share, useTreasury, "estate_family");
                    }
                }

                long paidTreasury = 0L;
                if (useTreasury && toTreasury > 0L)
                {
                    if (__state.WasKing && __state.Kingdom != null)
                    {
                        long before = KingdomTreasury.Get(__state.Kingdom);
                        long room = long.MaxValue - before;
                        KingdomTreasury.Deposit(__state.Kingdom, Math.Min(toTreasury, room),
                            FlowKind.Inheritance, "estate_king");
                        paidTreasury = KingdomTreasury.Get(__state.Kingdom) - before;
                    }
                    else if (__state.City != null)
                    {
                        paidTreasury = CityTreasury.Deposit(__state.City, (int)Math.Min(toTreasury, int.MaxValue),
                            FlowKind.Inheritance, "estate");
                    }
                }
                else if (!useTreasury && aliveCount == 0)
                {
                    // 重构关：沿用旧村长兜底。重构开：沿用上面的王库/城库兜底。
                    var leader = __state.City?.leader;
                    if (leader != null && leader.isAlive())
                        paidTreasury = PayHeir(__instance, leader, estate, false, "estate_leader");
                }

                InheritanceEngine.NoteEstateSettled(estate, paidFamily, paidTreasury);
                if (PerfDiagnostics.IsEnabled)
                    Core.LogGate.V("[经济] 遗产结算 类型=" + pType + " 遗产=" + estate
                        + " 家人=" + paidFamily + " 兜底/金库=" + paidTreasury);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[经济] 遗产结算异常: " + e);
            }
        }

        private static long PayHeir(Actor deceased, Actor heir, long share, bool record, string reason)
        {
            if (share <= 0L) return 0L;
            int before = heir.money;
            // build719 的 addMoney 先做 int 相加，再钳制到 99999。先限制增量避免溢出。
            // 【2026-12-12 · 冲突裁决 · 采纳上游口径】个人钱包的钳制上限：Civilizations 的 Storage.InitAssets 把
            //   每个 ResourceAsset.maximum 抬到 99999，我们的上限跟它对齐（ConflictRules.RaiseCap，只放宽不收窄）。
            //   不在场时仍是本类自己的 ActorCurrencyCap（build719 addMoney 的 99999）。
            long room = Math.Max(0L, (long)Core.Compat.ConflictRules.RaiseCap(ActorCurrencyCap) - before);
            if (room <= 0L) return 0L;
            heir.addMoney((int)Math.Min(Math.Min(share, room), int.MaxValue));
            long paid = Math.Max(0L, (long)heir.money - before);
            // 金库封装自行记账。个人到账只记实际收到的份额（原版钱包有容量上限）。
            if (record) MoneyFlow.Record(deceased, heir, paid, FlowKind.Inheritance, reason);
            return paid;
        }
    }
}

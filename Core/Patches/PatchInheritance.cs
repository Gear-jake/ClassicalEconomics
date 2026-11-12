using EconomyMod.Models;
using EconomyMod.Core.Treasury;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【R1 · F13】自然死亡遗产：家人 70% + 金库 30%（无家人全归金库）。
    ///
    /// 挂点：`Actor.die(bool pDestroy, AttackType pType, bool pCountDeath, bool pLogFavorite)`（private）。
    ///
    /// **为什么必须 prefix + postfix（与计划书草图的差异）**：
    /// `die()` 内部会 `setCity(null)` 与 `kingdom.removeKing()` —— 只写 postfix 的话，
    /// 死者已经"没有城市、不是国王"，30% 的金库份额会**静默丢失**（钱凭空消失）。
    /// 所以 prefix 先把 city / kingdom / isKing / 遗产额 / 死亡类型捕获进 `__state`，postfix 再结算。
    ///
    /// 自然死亡判定（与 `die()` 内部的 switch 清单逐项一致）：`pType` ∈ 自然清单，且 prefix 时刻
    /// `attackedBy == null`（被杀的钱已被凶手取走，不会走这里）。
    ///
    /// 遗产池 = 钱包 + 未兑现 loot（本里程碑目标是"关闭货币销毁侧"，loot 也属于死者没能花掉的钱）。
    /// 清算用原版公开 API `giveAllLootAndMoney()`（一次取走并清零，无特效、无副作用），
    /// 所以**记的就是真正还在身上的钱** —— `Actor.data` / `Actor.attackedBy` 是游戏装配集的
    /// internal 成员，跨装配集读不到，本补丁一律不碰。
    ///
    /// 分配用**补数形式**（`toTreasury = estate - toFamily`），两边之和恒等于遗产池。
    ///
    /// 与既有 `InheritanceEngine` 的分工：经济重构开启时，本补丁接管自然死亡遗产；
    /// 旧引擎只保留"被杀按伤害分配"分支（见 `Core/InheritanceEngine.cs` 中的门槛），**不会双重派发**。
    /// </summary>
    internal static class PatchInheritance
    {
        private const string HarmonyId = "com.classicaleconomics.inheritance";
        private static bool _installed;

        /// <summary>prefix → postfix 的遗产上下文（Harmony <c>__state</c>）。</summary>
        private struct EstateState
        {
            internal bool Active;
            internal City City;
            internal Kingdom Kingdom;
            internal bool WasKing;
            internal AttackType Type;
        }

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;

            // 【兼容模式 P1-a · 2026-10-22】与「帝盒 / 外交大修 / 近代战争」共存时让位：
            //   本补丁改的是**原版钱流**，三方都有同类系统 ⇒ 装了就会双计/互相抽干（见 docs/兼容-功能覆盖矩阵与处置.md）。
            //   ⚠️ 未开启兼容时行为与今天**完全一致**（门禁 tools/Test-CompatMode.ps1 锁死这条）。
            if (Compat.CompatMode.Active)
            {
                UnityEngine.Debug.Log("[ClassicalEconomics] 兼容模式：跳过补丁 PatchInheritance（原版钱流让位给第三方）");
                return;
            }            try
            {
                var target = AccessTools.Method(typeof(Actor), "die");
                if (target == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 遗产补丁：Actor.die 未找到，补丁未安装");
                    return;
                }
                new Harmony(HarmonyId).Patch(target,
                    prefix: new HarmonyMethod(typeof(PatchInheritance), nameof(Prefix)),
                    postfix: new HarmonyMethod(typeof(PatchInheritance), nameof(Postfix)));
                Debug.Log("[ClassicalEconomics] 遗产补丁已安装（Actor.die prefix+postfix，自然死亡）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 遗产补丁安装失败: " + e.Message);
            }
        }

        private static bool Enabled()
        {
            var cfg = UnrestConfig.Instance;
            return cfg.EconReworkEnabled && cfg.TreasuryEnabled;
        }

        private static float FamilyRate()
        {
            float rate = UnrestConfig.Instance.InheritFamilyRate;
            if (rate < 0f) return 0f;
            if (rate > 1f) return 1f;
            return rate;
        }

        /// <summary>自然死亡类型清单（与 Actor.die 内部置空 attackedBy 的 switch 逐项一致）。</summary>
        private static bool IsNaturalDeath(AttackType t)
        {
            switch (t)
            {
                case AttackType.Plague:
                case AttackType.Infection:
                case AttackType.Tumor:
                case AttackType.Divine:
                case AttackType.AshFever:
                case AttackType.Metamorphosis:
                case AttackType.Starvation:
                case AttackType.Age:
                case AttackType.None:
                case AttackType.Poison:
                case AttackType.Gravity:
                case AttackType.Drowning:
                    return true;
                default:
                    return false;
            }
        }

        private static void Prefix(Actor __instance, bool pDestroy, AttackType pType, ref EstateState __state)
        {
            __state.Active = false;
            if (!Enabled()) return;                 // 镜像：原版死亡结算不变
            if (__instance == null || pDestroy) return;
            // 自然死亡判定只看 pType：`die()` 内部把 attackedBy 置空的那个 switch，成员与
            // IsNaturalDeath 的清单**逐项相同** —— 所以"类型在自然清单里"与
            // "attackedBy == null" 是等价条件。（`attackedBy` / `data` 在游戏装配集里是
            // **internal**，跨装配集读不到，用公开 API 反而更稳。）
            if (!IsNaturalDeath(pType)) return;

            try
            {
                // 只做"有没有遗产"的探测（真正的清算放在 postfix：die() 可能提前 return）
                if (__instance.money + __instance.loot <= 0) return;

                __state.Active = true;
                __state.City = __instance.city;          // die 内部会 setCity(null)，必须此刻捕获
                __state.Kingdom = __instance.kingdom;
                __state.WasKing = __instance.isKing();    // die 内部会 removeKing()，必须此刻捕获
                __state.Type = pType;
            }
            catch (System.Exception e)
            {
                __state.Active = false;
                Debug.LogWarning("[经济] 遗产捕获异常: " + e);
            }
        }

        private static void Postfix(Actor __instance, EstateState __state)
        {
            if (!__state.Active || __instance == null) return;
            try
            {
                // 清算：一把取走"钱包 + 未兑现 loot"（原版公开 API，无特效、无副作用）。
                // 这样计量的是**真正还在身上的钱**：若 die() 提前 return（已死者），
                // 上一次结算早把它清零了，这里自然拿到 0，不会重复派发。
                long estate = __instance.giveAllLootAndMoney();
                if (estate <= 0L) return;

                var heir = FindFamilyHeir(__instance);
                long toFamily = heir != null ? (long)(estate * FamilyRate()) : 0L;
                long toTreasury = estate - toFamily;      // 补数形式：不造钱、不漏钱

                if (heir != null && toFamily > 0L)
                {
                    heir.addMoney((int)System.Math.Min(toFamily, int.MaxValue));
                    // 只记"给家人的那一份"：入金库的那一份由 CityTreasury/KingdomTreasury 封装内部记账，
                    // 这里再记整笔遗产就会重复计数（会把金库年流入算高，进而多提内帑）。
                    MoneyFlow.Record(__instance, heir, toFamily, FlowKind.Inheritance, __state.Type.ToString());
                }

                if (toTreasury > 0L)
                {
                    if (__state.WasKing && __state.Kingdom != null)
                    {
                        KingdomTreasury.Deposit(__state.Kingdom, toTreasury, FlowKind.Inheritance, "estate_king");
                    }
                    else if (__state.City != null)
                    {
                        CityTreasury.Deposit(__state.City, (int)System.Math.Min(toTreasury, int.MaxValue),
                            FlowKind.Inheritance, "estate");
                    }
                    // 无城无国（荒野死者）：遗产无处可去 —— 原版同样是消散，此处不额外造钱
                }

                // 【W3-B①】日志降噪：`Actor.die` 的 postfix 是**每人死亡必走的热路径**，
                // 这里只累加 4 个 int/long（无字符串、无 I/O），年度由
                // InheritanceEngine.FlushAnnualEstateLog() 打**一行**：
                //   `[经济] 遗产结算：本年 N 笔 / 共 X 金（家人 Y / 金库 Z）`
                // 逐笔明细只在深度诊断开关（PerfDiagnostics.IsEnabled，默认关）打开时才输出。
                // ⚠ 钱怎么分配一分未改：上面三段的转账与流水记录保持原样。
                InheritanceEngine.NoteEstateSettled(estate, toFamily, toTreasury);
                if (PerfDiagnostics.IsEnabled)
                {
                    Debug.Log("[经济] 遗产结算 死者=" + SafeName(__instance)
                        + " 类型=" + __state.Type
                        + " 遗产=" + estate
                        + " 家人=" + toFamily + (heir != null ? "（" + SafeName(heir) + "）" : "（无）")
                        + " 金库=" + toTreasury);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 遗产结算异常: " + e);
            }
        }

        /// <summary>家人查找：子嗣 → 配偶 → 父母，取第一个存活者（与既有继承链顺序一致）。</summary>
        private static Actor FindFamilyHeir(Actor a)
        {
            try
            {
                foreach (var child in a.getChildren(true))
                {
                    if (IsAliveActor(child)) return child;
                }
            }
            catch (System.Exception) { }

            try
            {
                var lover = a.lover;
                if (IsAliveActor(lover)) return lover;
            }
            catch (System.Exception) { }

            try
            {
                foreach (var parent in a.getParents())
                {
                    if (IsAliveActor(parent)) return parent;
                }
            }
            catch (System.Exception) { }

            return null;
        }

        private static bool IsAliveActor(Actor x)
        {
            try { return x != null && x.isAlive(); }
            catch (System.Exception) { return false; }
        }

        private static string SafeName(Actor a)
        {
            try { return a != null ? a.getName() : "?"; }
            catch (System.Exception) { return "?"; }
        }
    }
}

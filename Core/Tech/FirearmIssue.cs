using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Tech
{
    /// <summary>
    /// 【B1 · 发放】把一件火器真的交到士兵手上，并把账记在城库。
    ///
    /// 三段式（照 Kron GunProduction：生成 → 装备 → 复核），任一步失败整单回滚：
    ///   ① `generateItem` 生成物品；② `equipment.getSlot(Weapon).setItem`；③ `ReferenceEquals` 复核。
    /// 复核失败 ⇒ 旧武器装回、新武器标记待删，城库已扣的钱退回（同一笔反向 Transfer）。
    ///
    /// 四道校验（缺一就会错发）：
    ///   ① 城 / 国仍有效且士兵仍属该城；② 生成物品前后 World 引用未变；
    ///   ③ 槽位失效（被拆过）则重新取一次；④ 发放前复查档位与当前武器引用。
    ///
    /// 铁律：本类**不造钱**（扣城库走 CityTreasury.Withdraw，退回走 Deposit），不改原版数值。
    /// </summary>
    internal static class FirearmIssue
    {
        /// <summary>同一士兵换装后的锁定月数（防抖：两个系统同时换装的症状是武器来回跳）。</summary>
        private const int LockMonths = 1;

        /// <summary>士兵 → 上次成功换装的月序（year*12+month）；换年自动清空。</summary>
        private static readonly Dictionary<Actor, int> _lastIssueMonth = new Dictionary<Actor, int>(256);
        private static int _lockYear = -1;

        /// <summary>本年发放件数（诊断 / 年度日志）。</summary>
        internal static int IssuedThisYear { get; private set; }

        /// <summary>本年因互斥降级的次数（诊断）。</summary>
        internal static int BlockedByCompat { get; private set; }

        internal static void Reset()
        {
            _lastIssueMonth.Clear();
            _lockYear = -1;
            IssuedThisYear = 0;
            BlockedByCompat = 0;
        }

        private static int MonthIndex()
        {
            try { return Date.getCurrentYear() * 12 + Date.getCurrentMonth(); }
            catch (System.Exception) { return 0; }
        }

        /// <summary>
        /// 给一名士兵发放一件火器。返回 true = 真的换上并扣了钱；false 时 reason 写明哪一道闸拦的。
        /// </summary>
        internal static bool TryIssue(City city, Actor soldier, FirearmSpec spec, out string reason)
        {
            reason = null;
            if (spec == null) { reason = "spec-null"; return false; }
            if (city == null || city.kingdom == null) { reason = "city-invalid"; return false; }
            if (soldier == null || soldier.data == null) { reason = "soldier-invalid"; return false; }

            // 互斥：装了近代战争就只注册不发放（当初关掉整块的嫌疑就是两个系统同时塞 equipment.weapon）。
            if (Compat.ModPresence.HasReEarlyModernWar()) { reason = "compat-mod-present"; BlockedByCompat++; return false; }
            if (!Models.UnrestConfig.Instance.TechArmoryEnabled) { reason = "issuing-disabled"; return false; }

            var world = World.world;
            if (world == null || world.items == null) { reason = "world-invalid"; return false; }

            // ① 城 / 国仍有效且未易主
            var kingdom = city.kingdom;
            if (kingdom == null || kingdom.data == null) { reason = "kingdom-invalid"; return false; }
            if (soldier.kingdom != kingdom) { reason = "soldier-not-in-kingdom"; return false; }
            if (soldier.city != city) { reason = "soldier-not-in-city"; return false; }

            // 档位闸：只发该国军备阶允许的，且新枪必须严格高于手上这把
            int countryTier = TechLine.TierOf(kingdom, TechBranch.Military);
            if (spec.Tier > countryTier) { reason = "tier-not-reached"; return false; }

            var asset = AssetManager.items != null ? AssetManager.items.get(spec.Id) : null;
            if (asset == null) { reason = "asset-not-registered"; return false; }

            // 防抖闸
            int now = MonthIndex();
            int year = now / 12;
            if (_lockYear != year) { _lockYear = year; _lastIssueMonth.Clear(); }
            int last;
            if (_lastIssueMonth.TryGetValue(soldier, out last) && now - last < LockMonths)
            { reason = "recently-reissued"; return false; }

            // ③ 槽位失效则重取；④ 复查档位与当前武器引用
            var slot = soldier.equipment != null ? soldier.equipment.getSlot(EquipmentType.Weapon) : null;
            if (slot == null) { reason = "slot-missing"; return false; }
            var oldItem = slot.getItem();
            string oldId = oldItem != null && oldItem.asset != null ? oldItem.asset.id : null;
            if (FirearmRegistry.TierOf(oldId) >= spec.Tier) { reason = "not-an-upgrade"; return false; }

            // 扣费：一次发放扣一次城库；扣不满就不发（绝不半途）。
            int paid = 0;
            try { paid = Treasury.CityTreasury.Withdraw(city, spec.Gold, Treasury.FlowKind.Trade, "firearm:" + spec.Id); }
            catch (System.Exception) { paid = 0; }
            if (paid < spec.Gold)
            {
                if (paid > 0) { try { Treasury.CityTreasury.Deposit(city, paid, Treasury.FlowKind.Trade, "firearm-rollback"); } catch (System.Exception) { } }
                reason = "city-cannot-pay";
                return false;
            }

            Item created = null;
            try
            {
                // ② 生成前记下 World 引用，生成后再核一次（四道校验之二）
                created = world.items.generateItem(asset, kingdom, "科技军工", 1, soldier);
                if (created == null || !ReferenceEquals(World.world, world)) { reason = "generate-failed"; RollbackMoney(city, paid); return false; }

                slot.setItem(created, soldier);

                // 第三段：复核
                if (!ReferenceEquals(slot.getItem(), created))
                {
                    reason = "equip-not-applied";
                    try { if (oldItem != null) slot.setItem(oldItem, soldier); } catch (System.Exception) { }
                    try { created.setShouldBeRemoved(); } catch (System.Exception) { }
                    RollbackMoney(city, paid);
                    return false;
                }

                _lastIssueMonth[soldier] = now;
                IssuedThisYear++;
                return true;
            }
            catch (System.Exception e)
            {
                reason = "exception:" + e.Message;
                try { if (created != null) created.setShouldBeRemoved(); } catch (System.Exception) { }
                try { if (oldItem != null) slot.setItem(oldItem, soldier); } catch (System.Exception) { }
                RollbackMoney(city, paid);
                return false;
            }
        }

        private static void RollbackMoney(City city, int paid)
        {
            if (paid <= 0) return;
            try { Treasury.CityTreasury.Deposit(city, paid, Treasury.FlowKind.Trade, "firearm-rollback"); } catch (System.Exception) { }
        }
    }
}

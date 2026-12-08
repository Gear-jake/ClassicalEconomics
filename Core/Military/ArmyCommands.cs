using System;
using System.Collections.Generic;
using System.Reflection;

namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【2026-11-30 用户要求】军队指令。全部只用原版概念与接口：
    ///   · 征兵 = City.makeWarrior(actor)（原版把平民转战士，并自动补武器）
    ///   · 建军 = World.world.armies.newArmy(队长, 城市)
    ///   · 发武器 = City.giveItem(actor, City.getEquipmentList(EquipmentType.Weapon), city)（反射，原版私有）
    /// 不做任何"新名词"系统：人数上限、武器、军团全部走原版。
    /// </summary>
    internal static class ArmyCommands
    {
        private static MethodInfo _giveItem;
        private static MethodInfo _equipList;
        private static bool _resolved;

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            try
            {
                var flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                _giveItem = typeof(City).GetMethod("giveItem", flags);
                _equipList = typeof(City).GetMethod("getEquipmentList", flags);
            }
            catch (Exception) { }
        }

        /// <summary>把一座城的平民转成战士，最多补到原版上限。返回新增人数。</summary>
        internal static int ConscriptCity(City city)
        {
            if (city == null || city.isRekt()) return 0;
            int added = 0;
            try
            {
                int cap = -1;
                try { cap = city.getMaxWarriors(); } catch (Exception) { cap = -1; }
                // 【2026-12-08】军械法：每城征兵上限 +N（原版无「军团数上限」，所以把 ArmyCapBonus 消费在这里）
                try { if (cap > 0) cap += EconomyMod.Core.Nation.LawEngine.ArmyCapBonus; } catch (Exception) { }
                // 【2026-11-30 规范审查】读不到上限时**不能**当"无上限"处理（否则整城被征兵）
                if (cap <= 0) return 0;
                int cur = 0;
                try { cur = city.countWarriors(); } catch (Exception) { cur = 0; }
                if (cur >= cap) return 0;

                var units = city.units;
                if (units == null) return 0;
                for (int i = 0; i < units.Count; i++)
                {
                    if (cap > 0 && cur >= cap) break;
                    var a = units[i];
                    if (a == null || !a.isAlive()) continue;
                    try { if (!a.isAdult()) continue; } catch (Exception) { }
                    if (Trade.CaravanUnits.IsCaravan(a)) continue;   // 商队驮夫不征
                    bool already = false;
                    try { already = a.isWarrior(); } catch (Exception) { }
                    if (already) continue;
                    try
                    {
                        city.makeWarrior(a);
                        added++;
                        cur++;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return added;
        }

        /// <summary>全国征兵：遍历本国所有城。返回 (新增人数, 涉及城数)。</summary>
        internal static int ConscriptAll(Kingdom k, out int cityCount)
        {
            cityCount = 0;
            if (k == null || k.cities == null) return 0;
            int total = 0;
            for (int i = 0; i < k.cities.Count; i++)
            {
                var c = k.cities[i];
                if (c == null || c.isRekt()) continue;
                int add = ConscriptCity(c);
                if (add > 0) { total += add; cityCount++; }
            }
            return total;
        }

        /// <summary>王国动员：先全国征兵，再给每个有战士但没军团的城市组建一支军团。返回 (征兵数, 建军数)。</summary>
        internal static int Mobilize(Kingdom k, out int newArmies)
        {
            newArmies = 0;
            int raised = ConscriptAll(k, out _);
            if (k == null || k.cities == null) return raised;
            try
            {
                for (int i = 0; i < k.cities.Count; i++)
                {
                    var c = k.cities[i];
                    if (c == null || c.isRekt()) continue;
                    Actor leader = null;
                    try
                    {
                        var units = c.units;
                        if (units != null)
                            for (int u = 0; u < units.Count; u++)
                            {
                                var a = units[u];
                                if (a == null || !a.isAlive()) continue;
                                if (Trade.CaravanUnits.IsCaravan(a)) continue;
                                bool w = false;
                                try { w = a.isWarrior(); } catch (Exception) { }
                                if (w) { leader = a; break; }
                            }
                    }
                    catch (Exception) { }
                    if (leader == null) continue;
                    try
                    {
                        World.world.armies.newArmy(leader, c);
                        newArmies++;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return raised;
        }

        /// <summary>分发武器：给本国缺武器的战士补一件原版武器（走 City.giveItem）。返回补发件数。</summary>
        internal static int IssueWeapons(Kingdom k)
        {
            Resolve();
            if (k == null || k.cities == null || _giveItem == null || _equipList == null) return 0;
            int given = 0;
            for (int i = 0; i < k.cities.Count; i++)
            {
                var c = k.cities[i];
                if (c == null || c.isRekt()) continue;
                try
                {
                    var units = c.units;
                    if (units == null) continue;
                    for (int u = 0; u < units.Count; u++)
                    {
                        var a = units[u];
                        if (a == null || !a.isAlive()) continue;
                        bool w = false;
                        try { w = a.isWarrior(); } catch (Exception) { }
                        if (!w) continue;
                        bool hasWeapon = true;
                        try { hasWeapon = a.equipment != null && !a.equipment.weapon.isEmpty(); } catch (Exception) { }
                        if (hasWeapon) continue;
                        try
                        {
                            var list = _equipList.Invoke(c, new object[] { EquipmentType.Weapon });
                            if (list != null) _giveItem.Invoke(c, new object[] { a, list, c });
                            given++;
                        }
                        catch (Exception) { }
                    }
                }
                catch (Exception) { }
            }
            return given;
        }
    }
}

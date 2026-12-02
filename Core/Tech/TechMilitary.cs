using UnityEngine;

namespace EconomyMod.Core.Tech
{
    /// <summary>
    /// 【Wave6 · 军备落地】科技解锁的装备**真的发到士兵身上**，并给士兵挂兵种特质。
    ///
    /// 两条落地通道（读两个参照模组源码后定的）：
    ///   1. **换装（帝盒 `modernize_*` + 近代战争 `ArmsPolicy.Equip` 同款）**：
    ///      每年按城给至多 `TechModernizePerCity` 名士兵配发**该国军备阶位允许的最高档**装备；
    ///      生成物品走 `World.world.items.generateItem`（与原版 `ItemCrafting.craftItem:81` 完全同一条路），
    ///      穿上走 `actor.equipment.getSlot(type).setItem(item, actor)`；
    ///      **只升不降**（新装备 equipment_value 必须高于现值，与 `getItemAssetToCraft` 的规则一致）。
    ///   2. **兵种特质（原版没有军队特质 —— Army.cs 全文 0 处 trait，实测确认）**：
    ///      所以线列战术/火药军械库/棱堡都做成 **ActorTrait**，挂在该国士兵个人身上；
    ///      「编制加成」在 `SyncTraits` 里按"该城士兵数 ≥ 8"判定，等价于军队层面的整齐度收益。
    ///
    /// 铁律：本类**不造钱**（换装按原版语义由士兵自己付 `get_total_cost`），不改原版数值，异常全内吞。
    /// </summary>
    internal static class TechMilitary
    {
        /// <summary>线列战术（军备 4 阶）：编制加成特质。</summary>
        internal const string TraitLineTactics = "trait_tech_line_tactics";

        /// <summary>火药军械库（军备 3 阶）：输出加成特质。</summary>
        internal const string TraitArsenal = "trait_tech_arsenal";

        /// <summary>棱堡（军备 2 阶）：守备型护甲特质。</summary>
        internal const string TraitBastion = "trait_tech_bastion";

        /// <summary>线列战术要求的编制人数（该城士兵数）。</summary>
        private const int LineFormationMin = 8;

        /// <summary>每年最多处理的城市数（性能闸）。</summary>
        private const int CitiesPerYear = 4;

        /// <summary>本年换装件数（诊断）。</summary>
        internal static int LastEquipped { get; private set; }

        /// <summary>本年新挂特质的人数（诊断）。</summary>
        internal static int LastTraitsApplied { get; private set; }

        /// <summary>年度入口（由 <see cref="TechLine"/> 在同一年度的科技推进之后调用）。</summary>
        internal static void RunYear(int year)
        {
            if (!Models.UnrestConfig.Instance.TechEnabled) return;
            try
            {
                var world = World.world;
                if (world == null || world.kingdoms == null) return;

                int equipped = 0;
                int applied = 0;
                var kingdoms = GameHelpers.KingdomSnapshot();
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null) continue;
                    int tier = TechLine.TierOf(k, TechBranch.Military);
                    if (tier <= 0) continue;
                    equipped += Modernize(k, tier);
                    applied += SyncTraits(k, tier);
                }
                LastEquipped = equipped;
                LastTraitsApplied = applied;
                if ((equipped > 0 || applied > 0) && Models.UnrestConfig.Instance.LogToWorldLog)
                {
                    Debug.Log("[ClassicalEconomics] 军备落地：本年换装 " + equipped + " 件、新挂兵种特质 " + applied + " 人");
                }
            }
            catch (System.Exception)
            {
                // 军备落地绝不影响年度结算
            }
        }

        /// <summary>换局清理（缓存重置）。</summary>
        internal static void Reset()
        {
            LastEquipped = 0;
            LastTraitsApplied = 0;
        }

        // ===== 换装 =====

        /// <summary>给该国若干城市的士兵配发最高档装备，返回实际换装件数。</summary>
        private static int Modernize(Kingdom k, int tier)
        {
            int baseBudget = Models.UnrestConfig.Instance.TechModernizePerCity + TechPolicy.ModernizeBonusOf(k);   // 征兵制 +4/城
            if (baseBudget <= 0) return 0;
            if (k.cities == null || k.cities.Count == 0) return 0;

            int equipped = 0;
            int citiesDone = 0;
            for (int ci = 0; ci < k.cities.Count && citiesDone < CitiesPerYear; ci++)
            {
                var city = k.cities[ci];
                // 【A5 · 2026-11-16】军械库 = 本地制造上限：该城没有装备工场，只能拿到 1/4 名额
                int budget = baseBudget;
                try
                {
                    if (city != null && !Industry.Factory.Has(city, Industry.FactoryKind.Armory)) budget /= 4;
                }
                catch (System.Exception) { }
                if (budget <= 0) continue;
                if (city == null) continue;
                citiesDone++;
                equipped += EquipCity(k, city, tier, budget);
            }
            return equipped;
        }

        /// <summary>单城换装：至多 budget 名士兵，火器 + 护甲 + 头盔各一格。</summary>
        private static int EquipCity(Kingdom k, City city, int tier, int budget)
        {
            if (k.units == null || k.units.Count == 0) return 0;
            int equipped = 0;
            int seen = 0;
            for (int i = 0; i < k.units.Count && equipped < budget; i++)
            {
                var a = k.units[i];
                if (a == null || !IsWarrior(a) || !IsAlive(a) || a.city != city) continue;
                seen++;
                // 【B1 · 2026-12-02】火器改走 FirearmIssue（表驱动 + 三段式 + 四道校验 + 城库扣费）。
                // 旧路径（TryEquip 里 generateItem+setItem+士兵自付）只保留给护甲/头盔。
                {
                    var spec = FirearmRegistry.BestForTier(tier);
                    string reason;
                    if (spec != null && FirearmIssue.TryIssue(city, a, spec, out reason)) equipped++;
                }
                equipped += TryEquip(k, a, tier, EquipmentType.Armor);
                equipped += TryEquip(k, a, tier, EquipmentType.Helmet);
            }
            // 编制不足时，线列战术不生效（见 SyncTraits 的同一判定）
            return equipped;
        }

        /// <summary>给单个士兵在该槽位换上"该国阶位允许的最高档"装备（只升不降）。</summary>
        private static int TryEquip(Kingdom k, Actor actor, int tier, EquipmentType type)
        {
            try
            {
                string bestId = BestItemFor(tier, type);
                if (bestId == null) return 0;
                var asset = AssetManager.items.get(bestId);
                if (asset == null) return 0;

                var slot = actor.equipment.getSlot(type);
                var current = slot != null ? slot.getItem() : null;
                int currentValue = current != null && current.asset != null ? current.asset.equipment_value : 0;
                if (asset.equipment_value <= currentValue) return 0;   // 只升不降

                var item = World.world.items.generateItem(asset, k, "科技军工", 1, actor);
                if (item == null) return 0;
                slot.setItem(item, actor);

                // 与原版打造同语义：由使用者自己承担费用（不造钱、不由国库凭空支付）
                try { actor.spendMoney(asset.get_total_cost); } catch (System.Exception) { }
                return 1;
            }
            catch (System.Exception)
            {
                return 0;
            }
        }

        /// <summary>该国阶位允许的最高档装备 id（火器按兵种序列、护甲/头盔按军备序列）。</summary>
        private static string BestItemFor(int tier, EquipmentType type)
        {
            switch (type)
            {
                case EquipmentType.Weapon:
                    // 【B1 · 2026-12-02】火器不再在这里写死 id：查 FirearmRegistry 表（军备阶 → 最高档）。
                    var best = FirearmRegistry.BestForTier(tier);
                    return best != null ? best.Id : null;
                case EquipmentType.Armor:
                    if (tier >= 4) return "tech_full_plate";
                    if (tier >= 3) return "tech_half_plate";
                    if (tier >= 2) return "tech_chain_armor";
                    return "tech_gambeson";
                case EquipmentType.Helmet:
                    if (tier >= 4) return "tech_great_helm";
                    if (tier >= 3) return "tech_visor";
                    if (tier >= 2) return "tech_chain_coif";
                    return null;
                default:
                    return null;
            }
        }

        // ===== 兵种特质 =====

        /// <summary>按阶位给士兵挂/摘兵种特质，返回新挂人数。</summary>
        private static int SyncTraits(Kingdom k, int tier)
        {
            if (k.units == null || k.units.Count == 0) return 0;

            bool wantBastion = tier >= 2;
            bool wantArsenal = tier >= 3;
            bool wantLine = tier >= 4;

            int applied = 0;
            for (int i = 0; i < k.units.Count; i++)
            {
                var a = k.units[i];
                if (a == null || !IsWarrior(a) || !IsAlive(a)) continue;

                applied += SyncOne(a, TraitBastion, wantBastion);
                applied += SyncOne(a, TraitArsenal, wantArsenal);

                // 线列战术：除阶位外还要求"编制"—— 同城士兵数 ≥ LineFormationMin
                bool lineOk = wantLine && SoldiersInCity(a.city) >= LineFormationMin;
                applied += SyncOne(a, TraitLineTactics, lineOk);
            }
            return applied;
        }

        /// <summary>挂/摘单个特质；返回 1 表示本次发生了挂载。</summary>
        private static int SyncOne(Actor a, string traitId, bool want)
        {
            try
            {
                var asset = AssetManager.traits != null ? AssetManager.traits.get(traitId) : null;
                if (asset == null) return 0;
                bool has = a.hasTrait(asset);
                if (want && !has)
                {
                    return a.addTrait(traitId) ? 1 : 0;
                }
                if (!want && has)
                {
                    a.removeTrait(asset);
                }
                return 0;
            }
            catch (System.Exception)
            {
                return 0;
            }
        }

        /// <summary>该城里的存活士兵数（线列战术的编制判定）。</summary>
        private static int SoldiersInCity(City city)
        {
            if (city == null || city.units == null) return 0;
            int n = 0;
            try
            {
                for (int i = 0; i < city.units.Count; i++)
                {
                    var u = city.units[i];
                    if (u == null || !IsWarrior(u) || !IsAlive(u)) continue;
                    n++;
                }
            }
            catch (System.Exception)
            {
                return 0;
            }
            return n;
        }

        private static bool IsWarrior(Actor a)
        {
            try { return a.getProfession() == UnitProfession.Warrior; } catch (System.Exception) { return false; }
        }

        private static bool IsAlive(Actor a)
        {
            try { return a.isAlive(); } catch (System.Exception) { return false; }
        }
    }
}

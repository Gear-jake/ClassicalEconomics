using System;
using UnityEngine;
using EconomyMod.Core.Tech;

namespace EconomyMod.Core.Books
{
    /// <summary>
    /// 【M4 书籍 v3】按用户口径再增强：
    ///   · 数值大幅上调（经验最高 +80、幸福 +35、法力 +24）；
    ///   · 效果种类增加：**智力/理财/外交/军事四维属性永久 +2~5**（这四维在 BaseStatsLibrary 里
    ///     带 actor_data_attribute=true，读书时由 BehFinishReading.checkBookAttributes 写进人物 data，真永久）；
    ///   · 部分书读完**给装备**（攻城术给武器、操典给甲），走原版同一路：
    ///     World.world.items.generateItem → actor.equipment.getSlot(type).setItem；
    ///   · 格物类仍有概率授「睿智」。
    /// 不变的三条原版约束：name_template 必须是 NameGenerator 资产 id；path_icons 目录必须真实存在；
    /// save_culture/save_religion 保留（读者被本书文化/宗教同化）。
    /// </summary>
    internal static class ClassicalBooks
    {
        private static bool _ready;
        private static int _count;

        internal static int Count { get { return _count; } }

        private static bool Ren(int stage) { return stage >= (int)TechStage.Renaissance; }

        private delegate bool ReqCheck(Actor author);
        private delegate int RateCalc(Actor author);

        internal static void Init()
        {
            // 【2026-11-26 用户决定】书籍/著作相关整块移除（与其他模组冲突），不再注册任何原版条目。
            return;
        }

        private static void InitLegacy()
        {
            if (_ready) return;
            _ready = true;
            try
            {
                if (AssetManager.book_types == null) return;

                // ── 经济（理财 +，经验大）──
                Add("ce_ledger_primer", "book_name_economy_manual", "#7FD8EA", "economy_manual/", 3,
                    8f, 40f, 10f, steward: 3f,
                    check: a => a.hasCity() && Ren(TechLine.StageOf(a.kingdom)),
                    rate: a => Mathf.Clamp(1 + a.stewardship / 4, 1, 8));
                Add("ce_merchant_guide", "book_name_economy_manual", "#65D66E", "economy_manual/", 3,
                    12f, 46f, 8f, steward: 4f, intelligence: 1f,
                    check: a => a.hasCity() && Ren(TechLine.StageOf(a.kingdom)) && a.city.countWarriors() == 0,
                    rate: a => Mathf.Clamp(1 + a.stewardship / 3, 1, 9));
                Add("ce_tax_primer", "book_name_stewardship_manual", "#F3C34A", "stewardship_manual/", 2,
                    6f, 44f, 12f, steward: 5f,
                    check: a => a.hasCity() && a.city.hasLeader() && Ren(TechLine.StageOf(a.kingdom)),
                    rate: a => Mathf.Clamp(1 + a.stewardship / 3, 1, 8));

                // ── 军事（军事 +，攻城书给武器）──
                Add("ce_siege_manual", "book_name_warfare_manual", "#E9A85B", "warfare_manual/", 2,
                    6f, 56f, 14f, warfare: 4f,
                    check: a => a.hasCity() && a.city.countWarriors() > 0,
                    rate: a => Mathf.Clamp(1 + a.warfare / 3, 1, 9),
                    giveWeapon: true);
                Add("ce_drill_book", "book_name_warfare_manual", "#FF6666", "warfare_manual/", 3,
                    4f, 50f, 10f, warfare: 3f, speedHint: true,
                    check: a => a.hasWeapon() && a.hasCity(),
                    rate: a => Mathf.Clamp(1 + a.warfare / 4, 1, 8),
                    giveArmor: false, giveWeapon: false);
                Add("ce_battle_chronicle", "book_name_warfare_manual", "#FFA94D", "warfare_manual/", 3,
                    18f, 60f, 12f, warfare: 5f,
                    check: a => a.hasCity() && a.kingdom.hasKing(),
                    rate: a => 5,
                    giveArmor: true);

                // ── 政务（外交/理财 +）──
                Add("ce_law_codex", "book_name_stewardship_manual", "#D4AF37", "stewardship_manual/", 3,
                    18f, 46f, 12f, steward: 4f, diplomacy: 2f,
                    check: a => a.hasCity() && a.city.hasLeader() && Ren(TechLine.StageOf(a.kingdom)),
                    rate: a => Mathf.Clamp(1 + a.stewardship / 3, 1, 9));
                Add("ce_court_handbook", "book_name_diplomacy_manual", "#C8C2B4", "diplomacy_manual/", 3,
                    22f, 40f, 8f, diplomacy: 4f,
                    check: a => a.hasCity() && a.kingdom.hasKing(),
                    rate: a => Mathf.Clamp(1 + a.diplomacy / 3, 1, 9));
                Add("ce_rhetoric", "book_name_diplomacy_manual", "#74C0FC", "diplomacy_manual/", 3,
                    24f, 44f, 10f, diplomacy: 3f, intelligence: 2f,
                    check: a => a.hasCity() && Ren(TechLine.StageOf(a.kingdom)),
                    rate: a => Mathf.Clamp(1 + a.diplomacy / 4, 1, 8));
                Add("ce_princes_mirror", "book_name_diplomacy_manual", "#F3C34A", "diplomacy_manual/", 2,
                    30f, 70f, 16f, diplomacy: 5f, steward: 3f,
                    check: a => a.hasCity() && a.kingdom.hasKing() && Ren(TechLine.StageOf(a.kingdom)),
                    rate: a => 3);

                // ── 农政 / 航海 ──
                Add("ce_almanac", "book_name_stewardship_manual", "#9ACD32", "stewardship_manual/", 4,
                    26f, 38f, 14f, steward: 2f,
                    check: a => a.hasCity(),
                    rate: a => 6);
                Add("ce_navigation", "book_name_history", "#7FD8EA", "history_book/", 3,
                    16f, 52f, 18f, intelligence: 4f,
                    check: a => a.hasCity() && Ren(TechLine.StageOf(a.kingdom)),
                    rate: a => Mathf.Clamp(1 + a.intelligence / 4, 1, 8));

                // ── 格物（智力 ++，可授睿智）──
                Add("ce_natural_philosophy", "book_name_math", "#74C0FC", "mathbook/", 2,
                    14f, 80f, 24f, intelligence: 5f,
                    check: a => a.hasCity() && Ren(TechLine.StageOf(a.kingdom)),
                    rate: a => Mathf.Clamp(1 + a.intelligence / 3, 1, 9),
                    teachWise: true);
                Add("ce_mechanics", "book_name_math", "#C8C2B4", "mathbook/", 2,
                    10f, 66f, 20f, intelligence: 4f, steward: 1f,
                    check: a => a.hasCity() && Ren(TechLine.StageOf(a.kingdom)),
                    rate: a => Mathf.Clamp(1 + a.intelligence / 4, 1, 8),
                    teachWise: true);
                Add("ce_surgery_manual", "book_name_biology", "#FFA94D", "biology_book/", 3,
                    28f, 34f, 20f, intelligence: 2f,
                    check: a => a.hasCity() && a.hasTrait("wise"),
                    rate: a => Mathf.Clamp(1 + a.intelligence / 4, 1, 7));

                // ── 文史（幸福 ++ ）──
                Add("ce_chronicle", "book_name_history", "#D4AF37", "history_book/", 4,
                    35f, 42f, 12f, steward: 1f, diplomacy: 1f,
                    check: a => a.hasCity() && a.kingdom.hasKing(),
                    rate: a => 5);
                Add("ce_hero_saga", "book_name_fable", "#FFA94D", "fable/", 4,
                    38f, 30f, 10f, warfare: 1f,
                    check: a => a.hasCity(),
                    rate: a => 5);

                Debug.Log("[ClassicalEconomics] 书籍扩展：注册 " + _count + " 种新书（四维属性书 + 装备奖励书）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 书籍扩展注册失败: " + e.Message);
            }
        }

        private static void Add(string id, string nameGenId, string color, string iconFolder, int writingRate,
            float happiness, float experience, float mana,
            float steward = 0f, float diplomacy = 0f, float warfare = 0f, float intelligence = 0f,
            ReqCheck check = null, RateCalc rate = null,
            bool teachWise = false, bool giveWeapon = false, bool giveArmor = false, bool speedHint = false)
        {
            try
            {
                if (AssetManager.book_types.has(id)) return;
                var t = new BookTypeAsset
                {
                    id = id,
                    name_template = nameGenId,
                    color_text = color,
                    writing_rate = Mathf.Clamp(writingRate, 1, 10),
                    path_icons = iconFolder,
                    save_culture = true,
                    save_religion = true,
                    requirement_check = (a, asset) =>
                    {
                        try { return a != null && (check == null || check(a)); }
                        catch (Exception) { return false; }
                    }
                };
                if (rate != null)
                {
                    t.rate_calc = (a, asset) =>
                    {
                        try { return a != null ? rate(a) : 1; }
                        catch (Exception) { return 1; }
                    };
                }
                if (happiness != 0f) t.base_stats["happiness"] = happiness;
                if (experience != 0f) t.base_stats["experience"] = experience;
                if (mana != 0f) t.base_stats["mana"] = mana;
                // 四维属性：BaseStatsLibrary 里带 actor_data_attribute ⇒ 读书即永久加到人物身上
                if (steward != 0f) t.base_stats["stewardship"] = steward;
                if (diplomacy != 0f) t.base_stats["diplomacy"] = diplomacy;
                if (warfare != 0f) t.base_stats["warfare"] = warfare;
                if (intelligence != 0f) t.base_stats["intelligence"] = intelligence;
                // 速度类：speed 不是 actor_data_attribute，但 read_action 里直接加 data 才生效
                bool needAction = teachWise;   // 用户 2026-11-16 决定：装备奖励与速度增益不做
                if (needAction)
                {
                    t.read_action = (a, asset) =>
                    {
                        try
                        {
                            if (a == null) return;
                            if (teachWise && !a.hasTrait("wise") && Randy.randomChance(0.15f)) a.addTrait("wise");

                        }
                        catch (Exception) { }
                    };
                }
                AssetManager.book_types.add(t);
                _count++;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 注册书类型 " + id + " 失败: " + e.Message);
            }
        }

        /// <summary>读完兵书/操典有 20% 概率补给一件制式装备（原版同一路：generateItem + setItem）。</summary>
        private static void GiveGear(Actor a, bool weapon)
        {
            try
            {
                if (a == null || a.kingdom == null) return;
                if (!Randy.randomChance(0.2f)) return;
                string assetId;
                EquipmentType type;
                if (weapon)
                {
                    var w = a.equipment.weapon;
                    if (w != null && !w.isEmpty()) return;   // 已有武器就不换
                    assetId = "sword_steel";
                    type = EquipmentType.Weapon;
                }
                else
                {
                    var ar = a.equipment.armor;
                    if (ar != null && !ar.isEmpty()) return;
                    assetId = "armor_steel";
                    type = EquipmentType.Armor;
                }
                var asset = AssetManager.items.get(assetId);
                if (asset == null) return;
                var slot = a.equipment.getSlot(type);
                if (slot == null) return;
                var item = World.world.items.generateItem(asset, a.kingdom, "书院", 1, a);
                if (item != null) slot.setItem(item, a);
            }
            catch (Exception) { }
        }
    }
}

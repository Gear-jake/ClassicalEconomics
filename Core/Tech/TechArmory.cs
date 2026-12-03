using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Tech
{
    /// <summary>火器分级（侧表用；ItemAsset 没有自定义字段，只能靠物品 id 打标）。</summary>
    internal enum TechFirearm
    {
        None = 0,
        Arquebus = 1,     // 火绳枪
        LongMusket = 2,   // 长管火枪
        Pistol = 3,       // 燧发手枪
        Flintlock = 4,    // 燧发枪
        Carbine = 5,      // 卡宾枪
        Rifle = 6,        // 线膛枪
    }

    /// <summary>护甲件分级。</summary>
    internal enum TechArmorPiece
    {
        None = 0,
        Gambeson = 1,     // 棉甲
        Chain = 2,        // 锁子甲
        ChainCoif = 3,    // 锁子头巾
        HalfPlate = 4,    // 半身板甲
        Visor = 5,        // 面甲
        FullPlate = 6,    // 全板甲
        GreatHelm = 7,    // 大盔
    }

    /// <summary>一件自定义装备的元数据（只读侧表条目）。</summary>
    internal struct TechItemInfo
    {
        /// <summary>是否是火器（否则是护甲件）。</summary>
        internal bool IsFirearm;
        /// <summary>火器分级 / 护甲分级（各自枚举的整数值）。</summary>
        internal int Kind;
        /// <summary>护甲件的减伤百分比（armor 就是减伤率：Actor.cs 里 1 - armor/100）。</summary>
        internal float Armor;
        /// <summary>需要军备序列达到的阶位（1~4）。</summary>
        internal int Tier;
        /// <summary>中文名（日志/UI 用；游戏内名称走 translation_key）。</summary>
        internal string Name;
    }

    /// <summary>
    /// 【Wave6 · 科技军械】把科技树解锁的**自定义装备**注册进原版物品库。
    ///
    /// 做法与社区模组（近代战争 `MoreItems.cs`）同源，三条硬约束：
    ///   1. **从具体原版物品 clone**（`AssetManager.items.clone(id, "bow" / "armor_steel")`），
    ///      而不是从 `$range`/`$armor` 模板 —— 这样直接继承贴图/材质/名牌，不会出现"看不见的武器"；
    ///   2. **投射物先探活**：原版 `Projectile.start` 对未知 id 不做空检查，写错一个 id 就是每帧崩；
    ///   3. **不自动进原版武器池**（`is_pool_weapon = false`）：否则敌国不研究科技也会配火枪；
    ///      发放由科技换装（`PatchTechIssue` / 年度配发）负责。
    ///
    /// 数值口径：原版 armor 是**减伤百分比**（`Actor.cs` 用 `1 - armor/100` 乘伤害），
    /// 原版护甲穿满（胸甲 10 + 头盔 10）只有 20%；我们 4 阶满配（34 + 14）是 **48%**。
    ///
    /// 本类只做"注册 + 查询"，不改任何原版数值（用户 2026-11-15：不动原版装备）。
    /// </summary>
    internal static class TechArmory
    {
        /// <summary>火器注入的原版投射物（先用 `AssetManager.projectiles` 探活）。</summary>
        private const string FirearmProjectile = "shotgun_bullet";   // 原版 shotgun 同款（ProjectileLibrary.cs:196）

        /// <summary>火器挥砍/开火动画（原版船炮同款，已存在于本体资源）。</summary>
        internal const string FirearmSlash = "effects/slashes/slash_base";   // 原版确实存在的挥击特效（slash_shotgun 未核实）

        /// <summary>已注册的装备元数据：物品 id → 信息（侧表，零分配查询）。</summary>
        private static readonly Dictionary<string, TechItemInfo> _items = new Dictionary<string, TechItemInfo>(16);

        /// <summary>注册是否已完成（幂等保护）。</summary>
        internal static bool Ready { get; private set; }

        /// <summary>已注册的条目数（诊断/门禁用）。</summary>
        internal static int Count
        {
            get { return _items.Count; }
        }

        /// <summary>是否是本模组注册的科技装备。</summary>
        internal static bool IsKnown(string itemId)
        {
            return !string.IsNullOrEmpty(itemId) && _items.ContainsKey(itemId);
        }

        /// <summary>取元数据（未知 id 返回默认值）。</summary>
        internal static TechItemInfo InfoOf(string itemId)
        {
            TechItemInfo info;
            if (!string.IsNullOrEmpty(itemId) && _items.TryGetValue(itemId, out info)) return info;
            return default(TechItemInfo);
        }

        /// <summary>读手上武器装的装备 id（与原版/社区模组同款读法）。</summary>
        internal static string WeaponIdOf(Actor a)
        {
            try
            {
                if (a == null || a.equipment == null || a.equipment.weapon == null || a.equipment.weapon.isEmpty()) return null;
                var asset = a.equipment.weapon.getItem() != null ? a.equipment.weapon.getItem().getAsset() : null;
                return asset != null ? asset.id : null;
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 注册 6 种火器 + 7 件护甲。可重复调用（已存在的 id 会跳过）。
        /// 由 `EconomyModMain.OnModLoad` 调用一次。
        /// </summary>
        internal static void Init()
        {
            // 【B1 · 2026-12-02】复活：火器改表驱动（FirearmRegistry 7 条），护甲仍是原 7 条。
            // 注意「注册」与「发放」是两件事：发放由 UnrestConfig.TechArmoryEnabled 控制（2026-12-02 起默认 true）。
            TechItemGroups.Ensure();   // 【2026-12-02】先把两个自定义装备分组登记进 item_groups
            FirearmRegistry.Initialize();
            InitArmors();
            EnsureSpritePaths();       // 【2026-12-02】兜底扫一遍：任何 null 路径都会让装备编辑器崩
        }

        /// <summary>
        /// 把已登记装备的 path_icon / path_gameplay_sprite 全部补成非空。
        /// 装备编辑器对每个物品调用 getSprite() → SpriteTextureLoader.getSprite(path_icon)，
        /// null 键会抛 ArgumentNullException；clone 自模板的资产这两个字段经常是空的。
        /// </summary>
        private static void EnsureSpritePaths()
        {
            try
            {
                if (AssetManager.items == null || _items.Count == 0) return;
                int fixedCount = 0;
                foreach (var kv in _items)
                {
                    var a = AssetManager.items.get(kv.Key);
                    if (a == null) continue;
                    if (string.IsNullOrEmpty(a.path_icon))
                    {
                        a.path_icon = "ui/Icons/icon_" + kv.Key;
                        fixedCount++;
                    }
                    if (string.IsNullOrEmpty(a.path_icon)) a.path_icon = "ui/Icons/iconKingdom";
                    if (string.IsNullOrEmpty(a.path_gameplay_sprite))
                        a.path_gameplay_sprite = "items/weapons/w_" + kv.Key;
                }
                if (fixedCount > 0)
                    Debug.Log("[ClassicalEconomics] 科技装备图标兜底：" + fixedCount + " 件补了 path_icon");
            }
            catch (System.Exception) { }
            Ready = _items.Count > 0;   // 侧表就绪标志（火器 + 护甲合计）
        }

        /// <summary>护甲 7 件（沿用 2026-11-26 之前的数值；火器已迁 FirearmRegistry）。</summary>
        private static void InitArmors()
        {
            try
            {
                if (AssetManager.items == null) return;
                if (_items.Count > 0 && ArmorReady) return;

                AddArmor("tech_gambeson", "棉甲", TechArmorPiece.Gambeson, 1, EquipmentType.Armor,
                    armor: 9f, speedDelta: 0f, stamina: 10f, gold: 40, metals: 0, material: "leather", cloneFrom: "armor_leather");
                AddArmor("tech_chain_armor", "锁子甲", TechArmorPiece.Chain, 2, EquipmentType.Armor,
                    armor: 18f, speedDelta: -1f, stamina: 15f, gold: 120, metals: 3, material: "iron", cloneFrom: "armor_iron");
                AddArmor("tech_chain_coif", "锁子头巾", TechArmorPiece.ChainCoif, 2, EquipmentType.Helmet,
                    armor: 8f, speedDelta: -1f, stamina: 0f, gold: 60, metals: 2, material: "iron", cloneFrom: "helmet_iron");
                AddArmor("tech_half_plate", "半身板甲", TechArmorPiece.HalfPlate, 3, EquipmentType.Armor,
                    armor: 26f, speedDelta: -2f, stamina: 10f, gold: 260, metals: 3, material: "steel", cloneFrom: "armor_steel");
                AddArmor("tech_visor", "面甲", TechArmorPiece.Visor, 3, EquipmentType.Helmet,
                    armor: 11f, speedDelta: 0f, stamina: 5f, gold: 130, metals: 2, material: "steel", cloneFrom: "helmet_steel");
                AddArmor("tech_full_plate", "全板甲", TechArmorPiece.FullPlate, 4, EquipmentType.Armor,
                    armor: 34f, speedDelta: -3f, stamina: 20f, gold: 520, metals: 5, material: "steel", cloneFrom: "armor_steel");
                AddArmor("tech_great_helm", "大盔", TechArmorPiece.GreatHelm, 4, EquipmentType.Helmet,
                    armor: 14f, speedDelta: -1f, stamina: 0f, gold: 260, metals: 3, material: "steel", cloneFrom: "helmet_steel");

                ArmorReady = true;
                Debug.Log(DiagString());
                Debug.Log("[ClassicalEconomics] 科技护甲：注册完成，累计装备 " + _items.Count + " 件");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 科技护甲注册异常: " + e.Message);
            }
        }

        /// <summary>护甲注册是否完成（与火器的 Ready 分开，避免互相短路）。</summary>
        internal static bool ArmorReady { get; private set; }
        private static void InitLegacy()
        {
            FirearmRegistry.Initialize();   // 薄壳：旧入口保留，注册逻辑已迁表
        }

        /// <summary>重置（热重载用；物品库里的条目不动，只清侧表）。</summary>
        internal static void Reset()
        {
            _items.Clear();
            Ready = false;
        }

        private static float _nextUnlockCheck;

        /// <summary>
        /// 【2026-11-16 实机修】装备在图鉴/装备栏里看不到的最后一环：**解锁要求 GameProgress 就绪**。
        /// 我们在 OnModLoad 时就注册物品，那时 GameProgress.instance 往往还没建好，
        /// unlock() 内部 progress_elements 为 null 直接返回 false ⇒ 物品永远处于“未发现”。
        /// 这里在世界运行后每 5 秒补一次解锁，直到全部可用（幂等、无副作用）。
        /// </summary>
        internal static void Poll()
        {
            if (Time.unscaledTime < _nextUnlockCheck) return;
            _nextUnlockCheck = Time.unscaledTime + 5f;
            EnsureUnlocked();
        }

        internal static void EnsureUnlocked()
        {
            try
            {
                if (_items.Count == 0) return;
                bool hasProgress = false;
                try { hasProgress = GameProgress.instance != null && GameProgress.instance.data != null; } catch (System.Exception) { }
                int ok = 0, total = 0;
                foreach (var kv in _items)
                {
                    total++;
                    var id = kv.Key;
                    var t = AssetManager.items != null ? AssetManager.items.get(id) : null;
                    if (t == null) continue;
                    try
                    {
                        if (t.isAvailable()) { ok++; continue; }
                        if (!hasProgress) continue;
                        if (t.unlock(false)) ok++;
                        else if (t.isAvailable()) ok++;
                    }
                    catch (System.Exception) { }
                }
                if (ok < total)
                    Debug.Log(string.Format("[ClassicalEconomics] 科技军械解锁进度：{0}/{1} 可用（GameProgress={2}）", ok, total, hasProgress ? "有" : "无"));
                else if (Time.unscaledTime > _nextUnlockCheck - 6f)
                    Debug.Log(string.Format("[ClassicalEconomics] 科技军械解锁完成：{0}/{1} 件可用", ok, total));
            }
            catch (System.Exception) { }
        }

        /// <summary>诊断：把「我们 6 把枪是否真的在 shotgun 分类里」打出来（用户报看不见装备时看这一行）。</summary>
        internal static string DiagString()
        {
            try
            {
                int shotgunTotal = 0, shotgunOurs = 0;
                var dict = AssetManager.items != null ? AssetManager.items.equipment_by_subtypes : null;
                List<EquipmentAsset> list;
                if (dict != null && dict.TryGetValue("shotgun", out list) && list != null)
                {
                    shotgunTotal = list.Count;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var it = list[i];
                        if (it != null && _items.ContainsKey(it.id)) shotgunOurs++;
                    }
                }
                return "[ClassicalEconomics] 军械诊断：shotgun 分类共 " + shotgunTotal + " 件（其中我方 " + shotgunOurs
                    + " 件）；已注册 " + _items.Count + " 件；GameProgress=" + (GameProgress.instance != null && GameProgress.instance.data != null ? "有" : "无");
            }
            catch (System.Exception e) { return "[ClassicalEconomics] 军械诊断失败: " + e.Message; }
        }

        // ===== 内部 =====

        /// <summary>
        /// 【2026-11-15 实机修】把注册好的物品**真正接进游戏的两张表**，否则"装备栏里看不到"：
        ///   ① `ItemLibrary.equipment_by_subtypes` —— 原版在 `linkAssets()` 里一次性构建（`ItemLibrary.cs:96/156`），
        ///      我们在链接之后才 add，不补这张表就永远不出现在按 subtype 列装备的界面里；
        ///   ② `GameProgress.data.unlocked_equipment` —— `ItemAsset.progress_elements` 指向它，
        ///      没注册进去就等于"没解锁"，列表里也不列（`BaseUnlockableAsset.unlock`）。
        /// 同时把 `needs_to_be_explored` 关掉（不让它卡在"待发现"），并允许出现在知识窗/可解锁列表。
        /// </summary>
        internal static void LinkIntoGame(EquipmentAsset t)
        {
            if (t == null) return;
            try
            {
                var dict = AssetManager.items != null ? AssetManager.items.equipment_by_subtypes : null;
                if (dict != null && !string.IsNullOrEmpty(t.equipment_subtype))
                {
                    List<EquipmentAsset> list;
                    if (!dict.TryGetValue(t.equipment_subtype, out list) || list == null)
                    {
                        list = new List<EquipmentAsset>();
                        dict[t.equipment_subtype] = list;
                    }
                    if (!list.Contains(t)) list.Add(t);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 装备 subtype 表登记失败 " + t.id + ": " + e.Message);
            }

            try { t.needs_to_be_explored = false; } catch (System.Exception) { }
            try { t.show_in_knowledge_window = true; } catch (System.Exception) { }
            try { t.show_for_unlockables_ui = true; } catch (System.Exception) { }
            try { t.can_be_given = true; } catch (System.Exception) { }

            try
            {
                if (AssetManager.items != null && AssetManager.items.get(t.id) != null && !t.isAvailable())
                {
                    t.unlock(false);   // 只登记进度，不落盘
                }
            }
            catch (System.Exception)
            {
            }
        }

        /// <summary>按候选链 clone 第一个存在的原版物品（全部不存在返回 null，由调用方记日志）。</summary>
        internal static EquipmentAsset CloneFirst(string id, params string[] candidates)
        {
            if (candidates == null) return null;
            for (int i = 0; i < candidates.Length; i++)
            {
                string from = candidates[i];
                if (string.IsNullOrEmpty(from)) continue;
                try
                {
                    // "$range" 这类是**模板**，不在 items 字典里（get 返回 null），必须直接 clone，不能跳过
                    if (from[0] != '$' && AssetManager.items.get(from) == null) continue;
                    var clone = AssetManager.items.clone(id, from);
                    if (clone != null) return clone;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[ClassicalEconomics] clone(" + id + " ← " + from + ") 失败: " + e.Message);
                }
            }
            return null;
        }

        /// <summary>把物品名注册进游戏本地化表（键 = item_&lt;id&gt;，值取六语语言包；取不到则保留 id）。</summary>
        internal static void RegisterItemLocale(string id)
        {
            try
            {
                if (LocalizedTextManager.instance == null) return;
                string key = "item_" + id;
                string text = Services.LocalizationService.Get(key);
                if (string.IsNullOrEmpty(text) || text == key) return;
                LocalizedTextManager.add(key, text, true, "ClassicalEconomics", false);
            }
            catch (System.Exception)
            {
            }
        }

        private static void AddFirearm(string id, string name, TechFirearm kind, int tier,
            string projectile, float damage, float range, float attackSpeed, float accuracy, float crit, int gold, int metals)
        {
            try
            {
                if (AssetManager.items.get(id) != null) return;   // 幂等
                // 从具体原版物品 clone：继承贴图/材质/名牌，避免"看不见的武器"。
                // 【2026-11-15 实机修】原来写死 "bow" —— 那只是模板名（真名是 $bow），
                //   实机报 `The given key 'bow' was not present in the dictionary` ⇒ 6 种火器全没注册上。
                //   改成候选链：先找真实物品 bow_wood，再退 $bow 模板。
                var t = CloneFirst(id, "$range", "bow_wood", "bow_stone", "bow_iron", "$bow");
                if (t == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 注册火器 " + id + " 失败：找不到可 clone 的弓类模板");
                    return;
                }

                t.equipment_type = EquipmentType.Weapon;
                t.attack_type = WeaponType.Range;
                // 【2026-11-16 M1】归类到原版「枪械」分类：图鉴与制造池都按 subtype 分组，
                // 自造独立 subtype 会导致物品存在但界面里永远看不到（实机踩过）。
                t.equipment_subtype = "shotgun";
                t.group_id = TechItemGroups.Firearms;   // 分组由 TechItemGroups.Ensure() 登记
                t.material = "iron";
                t.pool = "tech_firearms";
                t.is_pool_weapon = false;      // 不进原版池：发放由科技换装负责
                t.pool_rate = 0;
                t.can_be_given = true;
                t.show_in_meta_editor = true;
                t.has_locales = true;          // 名称走 translation_key（六语已进 Locales）
                t.translation_key = "item_" + id;
                if (projectile != null)
                {
                    t.projectile = projectile;
                    t.path_slash_animation = FirearmSlash;
                }
                t.base_stats["damage"] = damage;
                t.base_stats["range"] = range;
                t.base_stats["attack_speed"] = attackSpeed;
                t.base_stats["accuracy"] = accuracy;
                t.base_stats["critical_chance"] = crit;
                t.base_stats["critical_damage_multiplier"] = 0.5f;
                t.base_stats["projectiles"] = 1f;
                t.base_stats["damage_range"] = 0.6f;
                t.equipment_value = (int)(gold * 1.5f);
                t.setCost(gold, "common_metals", metals);
                LinkIntoGame(t);

                var info = new TechItemInfo();
                info.IsFirearm = true;
                info.Kind = (int)kind;
                info.Armor = 0f;
                info.Tier = tier;
                info.Name = name;
                _items[id] = info;
                RegisterItemLocale(id);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 注册火器 " + id + " 失败: " + e.Message);
            }
        }

        private static void AddArmor(string id, string name, TechArmorPiece piece, int tier, EquipmentType type,
            float armor, float speedDelta, float stamina, int gold, int metals, string material, string cloneFrom)
        {
            try
            {
                if (AssetManager.items.get(id) != null) return;   // 幂等
                var t = CloneFirst(id, cloneFrom, "armor_iron", "helmet_iron", "$armor", "$helmet");
                if (t == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 注册护甲 " + id + " 失败：找不到可 clone 的护甲模板");
                    return;
                }

                t.equipment_type = type;
                // 护甲同理：保留 clone 源的原版 subtype（armor / helmet），否则图鉴里不出现。
                t.group_id = TechItemGroups.Armor;      // 同上：分组先登记再引用
                // 同批实机崩修：path_gameplay_sprite 为 null 时 getSprite(null) 抛 ArgumentNullException。
                if (string.IsNullOrEmpty(t.path_gameplay_sprite))
                    t.path_gameplay_sprite = (type == EquipmentType.Helmet) ? "items/helmets/w_helmet_iron" : "items/armors/w_armor_iron";
                // 同批崩修：path_icon 为 null 会让 getSprite(null) 抛 ArgumentNullException。
                if (string.IsNullOrEmpty(t.path_icon)) t.path_icon = "ui/Icons/icon_" + id;
                if (string.IsNullOrEmpty(t.path_icon)) t.path_icon = "ui/Icons/iconKingdom";
                t.material = material;
                t.is_pool_weapon = false;
                t.pool = "tech_armor";
                t.pool_rate = 0;
                t.can_be_given = true;
                t.show_in_meta_editor = true;
                t.has_locales = true;
                t.translation_key = "item_" + id;
                t.base_stats["armor"] = armor;
                // 【2026-12-03 · 实机「护甲比原版弱」】装备列表/换装比较看的是 equipment_value：
                //   原版护甲 2~10 点护甲值对应价值 5~70，而我们 clone 来的模板把价值固定成
                //   源物品那一档（棉甲=5、锁子甲=30），于是"护甲值明明更高、却在列表里排在铁甲后面"。
                //   这里按护甲值推导：400 + 护甲×10 ⇒ 480~740，稳压原版 70 的上限。
                t.equipment_value = 400 + (int)(armor * 10f);
                if (speedDelta != 0f) t.base_stats["speed"] = speedDelta;
                if (stamina != 0f) t.base_stats["stamina"] = stamina;
                t.equipment_value = gold / 2 + 20;
                if (metals > 0) t.setCost(gold, "common_metals", metals);
                else t.setCost(gold);
                LinkIntoGame(t);

                var info = new TechItemInfo();
                info.IsFirearm = false;
                info.Kind = (int)piece;
                info.Armor = armor;
                info.Tier = tier;
                info.Name = name;
                _items[id] = info;
                RegisterItemLocale(id);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 注册护甲 " + id + " 失败: " + e.Message);
            }
        }
    }
}
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Tech
{
    /// <summary>
    /// 【B1 · 火器注册表】7 条名册的持有者：幂等注册 + 查表。
    ///
    /// 注册口径（与 2026-11-26 之前的 TechArmory.InitLegacy 逐字同源，只把 6 条搬进表里并加手炮）：
    ///   · 从具体原版物品 clone（继承贴图/材质/名牌），候选链见 <see cref="CloneCandidates"/>；
    ///   · 投射物先探活：`AssetManager.projectiles.get(id)` 为空 ⇒ 该枪 Projectile=null，降级近战并在日志写明；
    ///   · `is_pool_weapon = false`、`pool_rate = 0`：原版不会替敌国造我们的枪；
    ///   · `equipment_subtype = "shotgun"`：归到原版枪械分类，否则图鉴与制造池里看不到（实机踩过）。
    /// </summary>
    internal static class FirearmRegistry
    {
        /// <summary>clone 候选链：先真实弓类物品，再归到 $range 模板（"$range" 不在 items 字典里，必须直接 clone）。</summary>
        private static readonly string[] CloneCandidates = { "$range", "bow_wood", "bow_stone", "bow_iron", "$bow" };

        /// <summary>7 条名册。数值照抄开工单 §「数据表」，不得自行改动。</summary>
        internal static readonly FirearmSpec[] All = new FirearmSpec[]
        {
            // 【2026-12-03 用户拍板】伤害拉到 1000~2000 区间；攻速在各自原值上砍半（-50%）。
            //   注意：原版健康人 100 HP 左右，1000 伤害等于一击必杀（含国王/领主），
            //   这是刻意的"火枪碾压冷兵器"设定，不是数值 bug。
            Spec("tech_hand_cannon",  "手炮",       2, 1000f,  5f, 0.25f, 2f, 0.03f, 20, 2, 0, "shotgun_bullet"),
            Spec("tech_arquebus",    "火绳枪",     3, 1200f,  8f, 0.40f, 3f, 0.05f, 30, 2, 1, "shotgun_bullet"),
            Spec("tech_long_musket", "长管火绳枪", 3, 1400f, 12f, 0.30f, 6f, 0.08f, 45, 3, 1, "shotgun_bullet"),
            Spec("tech_pistol",      "燧发手枪",   3,  500f,  5f, 0.70f, 4f, 0.06f, 25, 1, 0, "shotgun_bullet"),   // 【2026-12-03】1000 → 500：单手短枪不该和长枪同档
            Spec("tech_flintlock",   "燧发枪",     4, 1600f, 10f, 0.50f, 6f, 0.12f, 60, 4, 1, "shotgun_bullet"),
            Spec("tech_carbine",     "卡宾枪",     4, 1500f,  6f, 0.65f, 5f, 0.10f, 55, 3, 1, "shotgun_bullet"),
            Spec("tech_rifle",       "线膛枪",     4, 2000f, 16f, 0.25f, 9f, 0.15f, 90, 5, 2, "shotgun_bullet"),
        };

        private static readonly Dictionary<string, FirearmSpec> _byId = new Dictionary<string, FirearmSpec>(FirearmSpecCount);

        private const int FirearmSpecCount = 7;

        /// <summary>注册是否已完成（幂等保护）。</summary>
        internal static bool Ready { get; private set; }

        /// <summary>已成功注册进物品库的条目数（诊断 / 门禁用；探活降级的不算失败，仍计入）。</summary>
        internal static int Registered { get; private set; }

        /// <summary>投射物探活失败而降级近战的条目数（诊断）。</summary>
        internal static int Degraded { get; private set; }

        /// <summary>成功挂上自绘手持精灵的条目数（诊断：0 说明 en 目录没被 Resources 读到）。</summary>
        internal static int ArtLoaded { get; private set; }

        private static FirearmSpec Spec(string id, string name, int tier, float damage, float range,
            float attackSpeed, float accuracy, float crit, int gold, int metals, int wood, string projectile)
        {
            var s = new FirearmSpec();
            s.Id = id;
            s.LocaleKey = "item_" + id;
            s.DisplayName = name;
            s.Tier = tier;
            s.Damage = damage;
            s.Range = range;
            s.AttackSpeed = attackSpeed;
            s.Accuracy = accuracy;
            s.Crit = crit;
            s.Gold = gold;
            s.Metals = metals;
            s.Wood = wood;
            s.CloneFrom = null;          // 空 = 走 CloneCandidates 链
            s.Projectile = projectile;
            return s;
        }

        /// <summary>幂等注册。已被注册的 id 跳过；投射物探活失败则该项标记为近战降级，仍注册。</summary>
        internal static void Initialize()
        {
            if (Ready) return;
            try
            {
                if (AssetManager.items == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 火器注册跳过：AssetManager.items 尚未就绪");
                    return;
                }

                _byId.Clear();
                int registered = 0;
                int degraded = 0;
                for (int i = 0; i < All.Length; i++)
                {
                    var s = All[i];
                    if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                    _byId[s.Id] = s;
                    if (AssetManager.items.get(s.Id) != null) { registered++; continue; }   // 幂等
                    if (BuildAsset(s))
                    {
                        registered++;
                        if (s.Projectile == null) degraded++;
                    }
                }

                Registered = registered;
                Degraded = degraded;
                Ready = registered > 0;
                Debug.Log(string.Format("[ClassicalEconomics] 火器注册：{0}/{1} 件，投射物降级 {2} 件，自绘贴图 {3} 件（其余回落模板贴图）",
                    registered, All.Length, degraded, ArtLoaded));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 火器注册异常: " + e.Message);
            }
        }

        private static bool BuildAsset(FirearmSpec s)
        {
            // 候选链：指定了 CloneFrom 就用它；否则走共享的弓类候选链。
            // （params string[] 只能整体传一个数组，不能拼「一个字符串 + 一个数组」。）
            string[] chain = string.IsNullOrEmpty(s.CloneFrom)
                ? CloneCandidates
                : new string[] { s.CloneFrom };
            var t = TechArmory.CloneFirst(s.Id, chain);
            if (t == null)
            {
                Debug.LogWarning("[ClassicalEconomics] 注册火器 " + s.Id + " 失败：找不到可 clone 的弓类模板");
                return false;
            }

            // 投射物探活：原版 Projectile.start 对未知 id 不做空检查，写错一个 id 就是每帧崩。
            string projectile = null;
            try
            {
                if (!string.IsNullOrEmpty(s.Projectile) && AssetManager.projectiles != null
                    && AssetManager.projectiles.get(s.Projectile) != null)
                    projectile = s.Projectile;
            }
            catch (System.Exception)
            {
                projectile = null;
            }

            s.Projectile = projectile;   // 探活结果回写表里：发放时按此判断是否降级近战

            t.equipment_type = EquipmentType.Weapon;
            t.attack_type = projectile != null ? WeaponType.Range : WeaponType.Melee;
            t.equipment_subtype = "shotgun";        // 原版枪械分类；自造 subtype 会导致界面里看不到
            // 【2026-12-02 · 按参考模组规范】自定义 group_id 必须配套自建 ItemGroupAsset：
            //   TechItemGroups.Ensure() 已在 Init 时把 tech_firearms 登记进 AssetManager.item_groups，
            //   这里才能安全指向它（否则 getGroup() 查不到键会崩装备编辑器）。
            t.group_id = TechItemGroups.Firearms;
            t.material = "iron";
            t.pool = "tech_firearms";
            t.is_pool_weapon = false;               // 不进原版池：发放由科技换装负责
            t.pool_rate = 0;
            t.can_be_given = true;
            t.show_in_meta_editor = true;
            t.has_locales = true;
            t.translation_key = s.LocaleKey;
            if (projectile != null)
            {
                t.projectile = projectile;
                t.path_slash_animation = TechArmory.FirearmSlash;
            }

            t.base_stats["damage"] = s.Damage;
            t.base_stats["range"] = s.Range;
            t.base_stats["attack_speed"] = s.AttackSpeed;
            t.base_stats["accuracy"] = s.Accuracy;
            t.base_stats["critical_chance"] = s.Crit;
            t.base_stats["critical_damage_multiplier"] = 0.5f;
            t.base_stats["projectiles"] = 1f;
            t.base_stats["damage_range"] = 0.6f;

            t.equipment_value = (int)(s.Gold * 1.5f);
            t.setCost(s.Gold, "common_metals", s.Metals, "wood", s.Wood);

            // 【2026-12-03 · 实机「小人会把枪换掉」】AI 换装判据是 equipment_value：
            //   ItemCrafting.cs:114 只有 equipmentAsset.equipment_value > 当前武器值 才会替换；
            //   ItemTools.calcItemValues 也拿它算物品价值。原版武器档位是 5/10/15/20/30/40/50/70，
            //   clone 来的模板值很小，于是拿枪的小人一见到铁剑就换掉了。
            //   这里按「伤害 + 阶」推一个明显高于原版顶格(70)的值，火枪才守得住。
            // 原版对照（ItemLibrary 实测）：普通武器 damage 1~10、equipment_value 1~70；
            // 唯一的"顶级奇物" shotgun 是 damage 10 × projectiles 12、equipment_value **600**。
            // 所以火器的价值必须压过 600 这一档，否则在装备列表里仍被 shotgun 比下去。
            t.equipment_value = 600 + (int)(s.Damage / 4f);
            // 【2026-12-02】美术探活：有自绘手持精灵（items/weapons/w_<id>）就用它，
            // 没有就保持 clone 来的弓贴图 —— 缺图不会变透明、也不会崩。
            try
            {
                string spritePath = "items/weapons/w_" + s.Id;
                var sprites = SpriteTextureLoader.getSpriteList(spritePath, true);
                if (sprites != null && sprites.Length > 0)
                {
                    t.path_gameplay_sprite = spritePath;
                    t.gameplay_sprites = sprites;
                    ArtLoaded++;

                    // 【2026-12-03 · 对齐定论】UnitAvatarLoader.setImageParams 把 sprite 的 pivot
                    // 直接钉在单位手上（sizeDelta = sprite.rect.size，pivot 归一化后赋给 rectTransform）。
                    // 模组图片导入时的默认 pivot 不可控，所以这里**自己重建 Sprite**、
                    // 显式把 pivot 定在「握把」= 画布左缘、垂直居中 (0, 0.5)：
                    // 于是手抓住枪柄，枪身朝右自然伸出，不再依赖导入器的默认锚点。
                    try
                    {
                        var src = sprites[0];
                        if (src != null && src.texture != null)
                        {
                            var tr = src.textureRect;
                            var fixedSprite = Sprite.Create(src.texture, tr, new Vector2(0f, 0.5f), src.pixelsPerUnit);
                            if (fixedSprite != null)
                            {
                                fixedSprite.name = src.name;
                                t.gameplay_sprites = new Sprite[] { fixedSprite };
                            }
                        }
                    }
                    catch (System.Exception) { }
                    // 【2026-12-03 诊断】setImageParams 会把 sprite 的 pivot 钉在手上，
                    // 所以错位量完全由 rect + pivot 决定；把这两个数打出来才能精确对齐。
                    try
                    {
                        var rc = sprites[0].rect;
                        var pv = sprites[0].pivot;
                        Debug.Log("[ClassicalEconomics] 火器精灵 " + s.Id + " rect=" + rc.width + "x" + rc.height
                            + " pivot=" + pv.x.ToString("0.##") + "," + pv.y.ToString("0.##")
                            + " 归一=" + (pv.x / rc.width).ToString("0.###") + "," + (pv.y / rc.height).ToString("0.###"));
                    }
                    catch (System.Exception) { }
                }
            }
            catch (System.Exception) { }

            // 【2026-12-02 · 实机崩修】path_gameplay_sprite 绝不能是 null：
            //   装备编辑器里 BaseUnlockableAsset.getSprite() 会把它当字典键传给
            //   SpriteTextureLoader.getSprite()，null 键直接抛 ArgumentNullException（整窗崩）。
            //   clone 自 $range 模板时这个字段本来就是空的 ⇒ 必须兜一个真实存在的原版路径。
            if (string.IsNullOrEmpty(t.path_gameplay_sprite))
            {
                // 用自己的美术路径兜底（非 null 即可，取不到只是显示空图标，不会崩）
                t.path_gameplay_sprite = "items/weapons/w_" + s.Id;
            }

            // 【2026-12-02 · 第三次实机崩修】真正为 null 的是 path_icon，不是 gameplay：
            //   BaseUnlockableAsset.getSprite() → SpriteTextureLoader.getSprite(path_icon)，
            //   path_icon 为 null ⇒ Dictionary 以 null 为键抛 ArgumentNullException（装备编辑器整窗崩）。
            //   原版物品的 icon 由 ItemLibrary 统一赋，我们 clone 的模板没有 ⇒ 必须自己给。
            //   指向 art_incoming 那批 32×32 图标：GameResources/ui/Icons/icon_<id>.png。
            t.path_icon = "ui/Icons/icon_" + s.Id;
            if (string.IsNullOrEmpty(t.path_icon)) t.path_icon = "ui/Icons/iconKingdom";

            TechArmory.LinkIntoGame(t);
            // 【2026-12-03 用户要求】允许玩家在「生物面板 → 背包」里手动把枪给生物。
            //   原先按开工单铁律设了 false（怕敌国白嫖枪），但真正防白嫖的是 is_pool_weapon = false
            //   （原版不会主动给任何人配这把枪）；can_be_given 只控制**玩家手动赠送**，
            //   设 false 的后果是装备列表里点不出枪 —— 实机表现为「无法给予生物武器」。
            t.can_be_given = true;
            TechArmory.RegisterItemLocale(s.Id);
            return true;
        }

        /// <summary>按 id 取表项；未知 id 返回 null。</summary>
        internal static FirearmSpec ById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            FirearmSpec s;
            return _byId.TryGetValue(id, out s) ? s : null;
        }

        /// <summary>该 id 的军备阶；未知返回 0（调用方按"不如任何档"处理）。</summary>
        internal static int TierOf(string id)
        {
            var s = ById(id);
            return s != null ? s.Tier : 0;
        }

        /// <summary>该国军备阶允许发放的最高档火器（不存在返回 null）。</summary>
        internal static FirearmSpec BestForTier(int tier)
        {
            FirearmSpec best = null;
            for (int i = 0; i < All.Length; i++)
            {
                var s = All[i];
                if (s == null || s.Tier > tier) continue;
                if (best == null || s.Tier > best.Tier) best = s;
            }
            return best;
        }

        /// <summary>重置侧表（热重载 / 换局用；物品库里的条目不动）。</summary>
        internal static void Reset()
        {
            _byId.Clear();
            Ready = false;
            Registered = 0;
            Degraded = 0;
        }
    }
}

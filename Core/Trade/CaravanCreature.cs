using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Trade
{
    /// <summary>
    /// 【2026-11-29】商队「独立生物」。
    ///
    /// 参考两个源码模组（0.22 的 kmod、0.51 的大和民族）的做法：
    ///   · AssetManager.actor_library.clone(id, "human") 新建一个资产；
    ///   · 用 ActorTextureSubAsset(root, true) 指向我们自己的帧目录
    ///     GameResources/actors/units/ce_caravan/ce_caravan/{walk_0..3, swim_0..3, ...}.png；
    ///   · 帧是**一张一张的 PNG**（不是图集），目录里再放 sprites.json（pivot / rect）。
    ///
    /// 关键一处：把 animal 置真，这样它被当成动物——
    ///   不进城市人口、没有职业 / 背包 / 装备栏，点开也不会出现“背着背包的人类”那种窗口。
    /// 我们的帧里没有头部贴图，所以另配一个 Harmony 后置补丁把 show_head 关掉（参考模组同款手法）。
    /// </summary>
    internal static class CaravanCreature
    {
        internal const string Id = "ce_caravan";
        internal const string Root = "actors/units/ce_caravan/";
        internal const string Skin = "ce_caravan";

        /// <summary>【2026-11-30】在途商队单位集合：AI 保护补丁按它 O(1) 判断。</summary>
        private static readonly System.Collections.Generic.HashSet<Actor> _live = new System.Collections.Generic.HashSet<Actor>();

        internal static bool InFlight(Actor a) { return a != null && _live.Count > 0 && _live.Contains(a); }

        internal static ActorAsset Asset { get; private set; }
        internal static bool Ready { get { return Asset != null; } }

        private static bool _tried;

        internal static void Init()
        {
            if (_tried) return;
            _tried = true;
            RuntimeLog.Log("[商队] Init 开始（注册独立生物资产）");
            try
            {
                var existing = AssetManager.actor_library.get(Id);
                if (existing != null) { Asset = existing; return; }

                var human = AssetManager.actor_library.get("human");
                if (human == null) return;

                var a = AssetManager.actor_library.clone(Id, "human");
                if (a == null) return;

                a.base_stats = (BaseStats)human.base_stats.Clone();
                a.genome_parts = human.genome_parts == null ? null : new HashSet<GenomePart>(human.genome_parts);
                a.name_locale = Id;
                a.color_hex = "#A87C4A";
                a.color = Toolbox.makeColor(a.color_hex);
                a.default_animal = true;   // 当前版本字段名：被当成动物（不进人口 / 无职业 / 无背包）
                a.civ = false;
                // 【2026-11-29 用户实机反馈"商队当上国王了"】clone 自 human 会继承 auto_civ，
                // 于是它们会自动加入城市、进而可能被选成国王。这里必须显式关掉。
                a.auto_civ = false;
                a.kingdom_id_civilization = string.Empty;
                a.kingdom_id_wild = "neutral_animals";   // 跟原版动物一样归中立动物国，避免"无主单位"
                a.can_edit_traits = false;

                var tex = new ActorTextureSubAsset(Root, true);
                try
                {
                    foreach (FieldInfo f in typeof(ActorTextureSubAsset).GetFields(BindingFlags.Instance | BindingFlags.Public))
                    {
                        if (f.IsInitOnly || f.Name.StartsWith("_")) continue;
                        if (f.FieldType == typeof(string) || f.FieldType.IsValueType || f.FieldType == typeof(Sprite))
                            f.SetValue(tex, f.GetValue(human.texture_asset));
                    }
                }
                catch (Exception) { }

                tex.texture_path_base = Root;
                tex.texture_path_main = Root + Skin;
                tex.texture_path_base_male = Root + Skin;
                tex.texture_path_base_female = Root + Skin;
                tex.texture_path_warrior = Root + Skin;
                tex.texture_path_king = Root + Skin;
                tex.texture_path_leader = Root + Skin;
                a.texture_asset = tex;
                a.has_advanced_textures = true;
                a.skin_citizen_male = new[] { Skin };
                a.skin_citizen_female = new[] { Skin };
                a.skin_warrior = new[] { Skin };

                try { tex.preloadSprites(true, true, a); } catch (Exception) { }
                try { tex.loadShadow(); } catch (Exception) { }

                Asset = a;
                // 【诊断】帧是否真的加载到：这三行直接决定"生物看不看得见"
                bool walkOk = false, idleOk = false, swimOk = false;
                try { walkOk = SpriteTextureLoader.getSprite(Root + Skin + "/walk_0") != null; } catch (Exception) { }
                try { idleOk = SpriteTextureLoader.getSprite(Root + Skin + "/idle_0") != null; } catch (Exception) { }
                try { swimOk = SpriteTextureLoader.getSprite(Root + Skin + "/swim_0") != null; } catch (Exception) { }
                RuntimeLog.Log("[商队] 生物已注册 id=" + Id + " walk=" + walkOk + " idle=" + idleOk + " swim=" + swimOk);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 商队生物注册失败：" + e.Message);
                RuntimeLog.Log("[商队] 注册失败：" + e.GetType().Name + " " + e.Message);
            }
        }

        /// <summary>在该坐标生成一只商队生物（失败返回空）。</summary>
        internal static Actor Spawn(WorldTile tile, Kingdom owner)
        {
            Init();
            if (Asset == null || tile == null) return null;
            try
            {
                // 照世界经济的做法：spawnNewUnit(..., pAdult: true)，避免生成 0 岁婴儿（婴儿不可见/不带精灵）
                Actor a = World.world.units.spawnNewUnit(Id, tile, false, false, 0f, null, false, true);
                if (a == null) a = World.world.units.createNewUnit(Id, tile);
                if (a == null) return null;
                // 【2026-12-01 用户要求】不给商队单位改名：保留原版市民本名（曾在这里写 data.name="商队"）
                _live.Add(a);   // 登记为"在途"，让 AI 保护补丁接管它
                // 让原版按当前动画重算一次精灵（不然新单位可能停在无帧状态 = 隐形）
                try { a.checkSpriteToRender(); } catch (Exception) { }
                try { if (owner != null) a.setKingdom(owner); } catch (Exception) { }
                return a;
            }
            catch (Exception) { return null; }
        }

        private static System.Reflection.MethodInfo _setTilePos;
        private static System.Reflection.MethodInfo _spawnOn;
        private static bool _resolved;

        /// <summary>
        /// 【2026-11-30 照世界经济 PlaceActorOnTileSafe】把单位安全放到某个格子：
        /// 走原版 setCurrentTilePosition / spawnOn（反射），**绝不直接改 current_tile**——
        /// 直接改会破坏 SimObjectsZones 登记，导致每帧 addUnit 空引用。
        /// </summary>
        private static int _placeFailsLogged;

        internal static bool PlaceSafe(Actor a, WorldTile tile)
        {
            if (a == null || tile == null || !a.isAlive()) return false;
            if (!_resolved)
            {
                _resolved = true;
                try
                {
                    var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                    _setTilePos = typeof(Actor).GetMethod("setCurrentTilePosition", flags, null, new[] { typeof(WorldTile) }, null);
                    _spawnOn = typeof(Actor).GetMethod("spawnOn", flags, null, new[] { typeof(WorldTile), typeof(float) }, null)
                        ?? typeof(Actor).GetMethod("spawnOn", flags, null, new[] { typeof(WorldTile) }, null);
                }
                catch (Exception) { }
            }
            try
            {
                if (_setTilePos != null)
                {
                    _setTilePos.Invoke(a, new object[] { tile });
                    return true;
                }
                if (_spawnOn != null)
                {
                    var ps = _spawnOn.GetParameters();
                    if (ps.Length == 2) _spawnOn.Invoke(a, new object[] { tile, 0f });
                    else _spawnOn.Invoke(a, new object[] { tile });
                    return true;
                }
            }
            catch (Exception e)
            {
                if (_placeFailsLogged++ < 3) RuntimeLog.Log("[商队] PlaceSafe 抛异常：" + e.GetType().Name + " " + e.Message);
                return false;
            }

            // 反射拿不到方法时退回原版 goTo（至少会动）
            if (_placeFailsLogged++ < 3)
                RuntimeLog.Log("[商队] PlaceSafe 未解析到方法（setTilePos=" + (_setTilePos != null) + " spawnOn=" + (_spawnOn != null) + "），退回 goTo");
            try { a.goTo(tile, false, false, false, 0); } catch (Exception) { }
            return false;
        }

        internal static void Kill(Actor a)
        {
            if (a == null) return;
            _live.Remove(a);
            try { a.dieAndDestroy(AttackType.None); } catch (Exception) { }
        }

        /// <summary>把生物推向目标地块（走原版寻路）。</summary>
        internal static void MoveTowards(Actor a, WorldTile tile)
        {
            if (a == null || tile == null || a.isRekt()) return;
            try
            {
                if (a.current_tile == tile) return;
                a.goTo(tile);
            }
            catch (Exception) { }
        }
    }

    /// <summary>
    /// 我们的帧没有头部贴图（整只动物都在 body 里），把动画帧数据里的 show_head 关掉，
    /// 避免游戏去加载不存在的 *_head.png。与参考模组同一处补丁点。
    /// </summary>
    internal static class PatchCaravanHeadless
    {
        private const string HarmonyId = "com.classicaleconomics.caravanheadless";
        private static bool _installed;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var m = AccessTools.Method(typeof(ActorAnimationLoader), "generateFrameData");
                if (m == null) return;
                new Harmony(HarmonyId).Patch(m, postfix: new HarmonyMethod(typeof(PatchCaravanHeadless), nameof(Postfix)));
                LogGate.V("[商队] 无头补丁已安装");
            }
            catch (Exception) { }
        }

        private static void Postfix(string __0, AnimationContainerUnit __1)
        {
            try
            {
                if (string.IsNullOrEmpty(__0) || !__0.StartsWith(CaravanCreature.Root, StringComparison.Ordinal)) return;
                if (__1 == null || __1.dict_frame_data == null) return;
                foreach (var pair in __1.dict_frame_data)
                {
                    if (pair.Value == null) continue;
                    pair.Value.show_head = false;
                    pair.Value.pos_head_new = Vector2.zero;
                }
            }
            catch (Exception) { }
        }
    }
}
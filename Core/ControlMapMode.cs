using System;
using System.Collections.Generic;
using EconomyMod.Core.Data;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【2026-10-18 第三次重写 · 照抄 AW3】控制力地图 —— **走原版地图模式机制**，不自建纹理。
    ///
    /// 为什么推倒重来：前两版都是"自己 new Texture2D + SpriteRenderer 覆盖在地图上"，
    /// 结果反复踩坑（排序层压在地形之下看不见、画不出东西的帧清屏导致闪烁、需要自己处理
    /// 缩放/朝向/清理）。用户要求「学习 AW3 的学派地图或科技地图做法，能则尽量照抄」。
    ///
    /// 读 AW3（AncientWarfare3.0）后的结论：**它的地图模式根本不自己画纹理**，
    /// 而是把一个新的 `MetaTypeAsset`（地图模式）注册进原版 `AssetManager.meta_type_library`，
    /// 再让原版渲染管线去画瓦片颜色。关键三件（都在 AW3 里）：
    ///   1. `MetaTypeAsset`：`map_mode` + `tile_get_metaobject_0/1/2`（每格返回一个"元对象"，
    ///      它的 `getColor()` 决定该格颜色）+ `draw_zones`（绘制循环）；
    ///   2. 每格的元对象：`class Xxx : MetaObject&lt;MetaObjectData&gt;`（AW3 的
    ///      `AWMapModeMetaObject` 就是 74 行的小类），`getColor()` 返回 `ColorAsset`；
    ///   3. 一个 Harmony 前缀让原版"当前地图模式"变成我们这一档：
    ///      `Zones.getCurrentMapBorderMode(bool)`（AW3 的 `AW_MapModeMetaTypePatch` 就是这么做的）。
    /// 然后调 `World.world.zone_calculator.dirtyAndClear()` 让原版重算并重绘 —— 完事。
    ///
    /// 全部用到的成员都已核实为 **public**（模组是 NML 源码模组，不能碰 internal）：
    ///   `AssetManager.meta_type_library` / `MetaTypeLibrary.kingdom` / `MetaTypeAsset`（含上述字段）、
    ///   `MetaObject&lt;T&gt;` / `MetaObjectData` / `ColorAsset.tryMakeNewColorAsset` / `initColor`、
    ///   `ZoneCalculator.dirtyAndClear()`、`Zones.getCurrentMapBorderMode(bool)`。
    ///
    /// 绘制循环**直接复用原版王国模式的** `MetaTypeLibrary.kingdom.draw_zones`
    /// （内部就是 kingdoms → cities → zones → `zone_manager.drawBegin/drawZoneMeta/drawEnd`），
    /// 所以上色/边界/选项档位的行为与原版地图模式完全一致。
    /// </summary>
    internal static class ControlMapMode
    {
        /// <summary>地图模式 id（原版 MetaType 枚举只到 Army=17；AW3 占 210~220，我们取 221 避免撞车）。</summary>
        internal const int MetaTypeRaw = 221;

        internal static readonly MetaType MetaTypeId = (MetaType)MetaTypeRaw;

        /// <summary>资产 id（原版 meta_type_library 里的键）。</summary>
        internal const string AssetId = "ce_control_map";

        /// <summary>选项 id（原版 PlayerConfig 里的键）。
        /// 【B10 · 清理】预留未用：我们的地图模式**不注册 option 资产**（理由见 Register() 里
        /// `asset.option_id = null` 那一段），所以原版 PlayerConfig 里根本没有这一项。
        /// 原先的 `SetOption()` 每次都在 `TryGetValue` 上失败、是纯 no-op，已删除；
        /// 开关状态只活在 `UiPrefs.ControlMapOn` 里。</summary>
        internal const string OptionId = "ce_control_map_mode";

        /// <summary>名牌资产 id（原版 NameplateManager 每帧按 MetaType 索引名牌字典，必须登记）。</summary>
        internal const string NameplateId = "plate_ce_control_map";

        // ── 配色（低红 / 中黄 / 高绿）──
        // 【B8】阈值提为 internal：图例的「低/中/高」分区词必须由这两个常量推导。
        //        旧实现里图例按 20/40/60/80 硬编码分区 ⇒ 40% 被标成「中」、画的却是「低」色。
        internal const float LowMidCut = 0.45f;
        internal const float MidHighCut = 0.75f;
        private static readonly Color Low = new Color(0.90f, 0.25f, 0.20f);
        private static readonly Color Mid = new Color(0.95f, 0.78f, 0.25f);
        private static readonly Color High = new Color(0.35f, 0.85f, 0.42f);

        /// <summary>控制力每 2% 一档：【B9】档位成为上色 / 缓存 / 字典键的唯一粒度。</summary>
        internal const float ControlBandStep = 0.02f;

        /// <summary>档位总数（0% … 100%，步长 2% ⇒ 51 档）。</summary>
        internal const int BandCount = 51;

        /// <summary>【B8】图例锚点：**只此一份**，图例与色阶都从这里来（含分区词，见 <see cref="ZoneOf"/>）。</summary>
        internal static readonly float[] LegendSteps = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };

        private static bool _on;
        private static MetaTypeAsset _asset;

        /// <summary>【B9】档位 → 颜色：类加载时算好 51 个，每格回调只做一次数组索引（零分配）。</summary>
        private static readonly Color[] _bandColors = BuildBandColors();

        /// <summary>【B9】档位 → ColorAsset 缓存：同一档只建一次（不再按 hex 字符串建）。</summary>
        private static readonly ColorAsset[] _bandAssets = new ColorAsset[BandCount];

        /// <summary>【B9】城市×档位 → 元对象缓存。键 = <c>cityId * BandCount + band</c>（纯数值键，
        /// 回调里不再拼接 `cityId + ":" + hex` 字符串）。</summary>
        private static readonly Dictionary<long, ControlMapMetaObject> _metas =
            new Dictionary<long, ControlMapMetaObject>(1024);

        /// <summary>【B9】缓存条数上限：超过就整体丢弃重建（城市 id 反复变动时不会无限增长）。</summary>
        private const int MetaCacheCap = 24000;

        internal static bool IsOn => _on;

        /// <summary>开关（写偏好 + 让原版重绘）。
        /// 【B6】门控在这里**真的执行**：`IsAllowed` 里任一玩法开关关闭时，拒绝开启并给玩家一句话
        /// （旧实现里 `IsAllowed` 全仓 0 调用，玩家关掉 `control_enabled` 仍能开出一整片绿色的假图）。</summary>
        internal static void Toggle() => SetOn(!_on);

        internal static void SetOn(bool pOn)
        {
            if (pOn)
            {
                string reasonKey;
                if (!IsAllowed(out reasonKey))
                {
                    // 拒绝开启：保持关闭态 + 明确文案（侧栏高亮读 IsOn，因此不会亮）
                    try { GameHelpers.NotifyLocalized(string.IsNullOrEmpty(reasonKey) ? "controlmap_disabled" : reasonKey); }
                    catch (Exception) { }
                    try { Debug.Log("[ClassicalEconomics] 控制力地图未启用（门控拒绝）"); } catch (Exception) { }
                    return;
                }
                // 【B10】补全生命周期：注册只靠世界就绪锚点是脆的（RestoreFromPrefs 失败/时序不对时
                // 会出现"IsOn=true 但库里没有我们的 MetaType 资产"）。Register 本身幂等（`_asset != null` 早退）。
                try { Register(); } catch (Exception) { }
            }
            if (_on == pOn && _asset != null) return;
            _on = pOn;
            try { EconomyMod.Services.UiPrefs.ControlMapOn = _on; EconomyMod.Services.UiPrefs.Save(); } catch (Exception) { }
            // 【B10】原先这里有一句 `SetOption(_on)`：目标 option 从未注册 ⇒ 每次都是 no-op，已删除。
            try { Debug.Log("[ClassicalEconomics] 控制力地图: " + (_on ? "已开启" : "已关闭")); } catch (Exception) { }
            try { if (_on) EconomyMod.UI.ControlMapLegend.Show(); else EconomyMod.UI.ControlMapLegend.Hide(); } catch (Exception) { }
            Dirty();
        }

        /// <summary>门控：控制力没启用时不给开（否则画出来的是缓存默认值，等于假图）。</summary>
        internal static bool IsAllowed(out string pReasonKey)
        {
            pReasonKey = null;
            var cfg = UnrestConfig.Instance;
            if (cfg == null) return true;
            if (!cfg.EconReworkEnabled) { pReasonKey = "controlmap_disabled"; return false; }
            if (!cfg.ControlEnabled) { pReasonKey = "controlmap_disabled"; return false; }
            return true;
        }

        /// <summary>世界就绪时按偏好恢复（点一次长期生效）。</summary>
        internal static void RestoreFromPrefs()
        {
            try
            {
                EconomyMod.Services.UiPrefs.Load();
                Debug.Log("[ClassicalEconomics] 控制力地图恢复：偏好 ControlMapOn=" +
                          EconomyMod.Services.UiPrefs.ControlMapOn + " World=" + (World.world != null));
                Register();
                if (EconomyMod.Services.UiPrefs.ControlMapOn) SetOn(true);
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图恢复异常: " + e); } catch (Exception) { }
            }
        }

        /// <summary>世界卸载：清缓存（原版地图模式本身随世界重建，不需要我们销毁任何对象）。</summary>
        internal static void Clear()
        {
            _on = false;
            _metas.Clear();
            // 【B9】档位→ColorAsset 缓存随世界丢弃（ColorAsset 由 tryMakeNewColorAsset 现造，不属资产库）
            for (int i = 0; i < _bandAssets.Length; i++) _bandAssets[i] = null;
            // 【B10】原先只清状态、不隐藏图例 ⇒ 退回主菜单后左上角图例留一块残留面板。
            try { EconomyMod.UI.ControlMapLegend.Hide(); } catch (Exception) { }
        }

        /// <summary>让原版重算区域颜色并重绘（AW3 的 DirtyMap 就是这一句）。</summary>
        internal static void Dirty()
        {
            // `MapBox.zone_calculator` 字段是 **internal**（模组取不到），但原版自己就是用
            // `GetComponentInChildren<ZoneCalculator>()` 赋值的 ⇒ 用**公开的 Unity API** 取同一个组件，
            // 再调它的 `dirtyAndClear()`（public）—— 效果与 AW3 的 `zone_calculator.dirtyAndClear()` 完全一致。
            try
            {
                if (World.world == null) return;
                var calc = World.world.GetComponentInChildren<ZoneCalculator>();
                calc?.dirtyAndClear();
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图重绘请求失败: " + e.Message); } catch (Exception) { }
            }
        }

        /// <summary>
        /// 注册地图模式资产（幂等）。**只在世界就绪后调用**：`MetaTypeLibrary.kingdom` 需要原版库已初始化。
        /// </summary>
        internal static void Register()
        {
            try
            {
                if (_asset != null) return;
                if (AssetManager.meta_type_library == null) return;

                var existing = AssetManager.meta_type_library.get(AssetId);
                if (existing != null)
                {
                    _asset = existing;
                    return;
                }

                var asset = new MetaTypeAsset { id = AssetId };
                asset.map_mode = MetaTypeId;
                // 【2026-10-18 实机 NRE 修复】**不要**设 option_id：原版 Zones.getMapMetaAsset() 会遍历
                // 所有地图模式资产，对 option_id 非空的执行 AssetManager.options_library.get(option_id).isActive()
                // —— 我们没注册对应的 option 资产（AW3 配了 RegisterMapModeOption 才敢设），.get() 返回 null
                // ⇒ 解引用抛 NullReferenceException（栈顶 Zones.cs:56）。不设就走"空则跳过"分支，
                // 功能不受影响：模式由我们自己的开关 + 前缀决定。
                asset.option_id = null;
                asset.power_option_zone_id = null;
                asset.force_zone_when_selected = true;
                asset.icon_single_path = "ui/icons/iconMap";
                asset.icon_list = "iconKingdomList";
                asset.window_name = "kingdom";
                asset.power_tab_id = "selected_kingdom";
                // 绘制循环直接复用原版王国模式那一份（内部：kingdoms → cities → zones → drawZoneMeta）
                asset.draw_zones = MetaTypeLibrary.kingdom != null ? MetaTypeLibrary.kingdom.draw_zones : null;
                // 每格的"元对象"：这里返回该格所属城市的控制力色块
                // 【2026-10-18 实机 NRE 修复】原版对地图模式资产的回调是**直接调用**的
                // （例如每帧 `checkSelectedNanoObject()` → `cachedMapMetaAsset.get_selected()`），
                // 没赋值就是空委托 ⇒ 每帧 NullReferenceException（实测 352 次）。
                // AW3 把这些回调全设了；我们把**所有**会被原版碰到的回调都设成安全空实现，
                // 只保留真正需要的"每格取元对象"。全部按原版委托签名写（见 MetaTypeAsset 字段类型）。
                asset.get_list = () => null;                       // MetaTypeListAction
                asset.get_sorted_list = () => null;
                asset.custom_sorted_list = () => null;
                asset.has_any = () => false;                        // MetaTypeListHasAction
                asset.get_selected = () => null;                    // MetaSelectedGetter（每帧被调）
                asset.set_selected = pElement => { };               // MetaSelectedSetter
                asset.get = pIdValue => null;                       // MetaGetter
                asset.window_action_clear = () => { };              // MetaTypeAction
                asset.selected_tab_action = () => { };
                asset.selected_tab_action_meta = pAsset => { };     // MetaTypeActionAsset
                asset.window_history_action_update = delegate (ref WindowHistoryData pHistoryData) { };
                asset.window_history_action_restore = delegate (ref WindowHistoryData pHistoryData) { };
                asset.check_unit_has_meta = pUnit => false;         // MetaCheckUnitWindowAction
                asset.set_unit_set_meta_for_meta_for_window = pUnit => { };
                asset.click_action_zone = (pTile, pPower) => false; // MetaZoneClickAction
                asset.check_tile_has_meta = (pZone, pAssetValue, pOption) => false;   // MetaZoneTooltipAction
                asset.check_cursor_tooltip = (pZone, pAssetValue, pOption) => false;
                // 【2026-10-18 实机 NRE ×227】`QuantumSpriteLibrary.drawCursorZones` 每帧调
                // `cachedMapMetaAsset?.check_cursor_highlight(...)` —— `?.` 只护住资产、不护住委托，
                // 空委托照样炸。连同其余"还没设"的回调一起补成空实现。
                asset.check_cursor_highlight = (pMetaTypeAsset, pTile, pAsset) => { };   // MetaZoneHighlightAction
                asset.cursor_tooltip_action = pType => { };                             // MetaTooltipShowAction
                asset.dynamic_zones = () => { };                                        // MetaZoneDynamicAction
                asset.stat_hover = (pMetaId, pField) => { };                            // MetaStatAction
                asset.stat_click = (pMetaId, pField) => { };
                asset.tile_get_metaobject = (pZone, pOption) => GetMetaForZone(pZone);  // MetaZoneGetMeta
                asset.tile_get_metaobject_0 = GetMetaForZone;
                asset.tile_get_metaobject_1 = GetMetaForZone;
                asset.tile_get_metaobject_2 = GetMetaForZone;
                _asset = AssetManager.meta_type_library.add(asset);
                try
                {
                    Debug.Log("[ClassicalEconomics] 控制力地图模式已注册: id=" + AssetId +
                              " metaType=" + MetaTypeRaw + " 资产=" + (_asset != null) +
                              " 复用原版绘制=" + (asset.draw_zones != null));
                }
                catch (Exception) { }
                // 【2026-10-18 实机崩溃修复】名牌：原版 `NameplateManager.update()` 每帧做
                // `AssetManager.nameplates_library.map_modes_nameplates[当前地图模式]`（**字典索引**，
                // 不是 TryGetValue）⇒ 我们的 221 没登记就每帧抛 KeyNotFoundException，
                // 日志里出现 "Uploading Crash Report"，地图什么都画不出来。
                // 照抄 AW3 的 `RegisterMapModeNameplates()`：给我们的模式登记一个名牌资产。
                RegisterNameplate();
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图模式注册失败: " + e.Message); } catch (Exception) { }
            }
        }

        /// <summary>
        /// 给我们的地图模式登记名牌（照抄 AW3 `RegisterMapModeNameplates`）。
        /// 控制力地图**不需要**名牌，所以 `action_main` 是空实现；
        /// 精灵路径从原版王国名牌读取（不猜资源路径，避免资源加载报错）。
        /// </summary>
        private static void RegisterNameplate()
        {
            try
            {
                var lib = AssetManager.nameplates_library;
                if (lib == null) return;
                if (lib.map_modes_nameplates.ContainsKey(MetaTypeId)) return;

                var template = lib.get("plate_kingdom");
                string sprite = template != null ? template.path_sprite : null;

                var plate = lib.get(NameplateId);
                if (plate == null)
                {
                    plate = lib.add(new NameplateAsset
                    {
                        id = NameplateId,
                        path_sprite = sprite,
                        padding_left = 11,
                        padding_right = 13,
                        map_mode = MetaTypeId,
                        action_main = NoopNameplate,
                    });
                }
                if (plate != null) lib.map_modes_nameplates[MetaTypeId] = plate;
                try { Debug.Log("[ClassicalEconomics] 控制力地图名牌已登记: " + NameplateId + " -> " + MetaTypeRaw); }
                catch (Exception) { }
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[ClassicalEconomics] 控制力地图名牌登记失败: " + e.Message); } catch (Exception) { }
            }
        }

        /// <summary>控制力地图不画名牌（空实现，只为让原版的字典索引不抛异常）。</summary>
        private static void NoopNameplate(NameplateManager pManager, NameplateAsset pAsset) { }

        // ===== 色阶（B8 同源 / B9 零分配）=====

        /// <summary>【B9】把控制力值量化到 0..<see cref="BandCount"/>-1 的档位。
        /// 用 <see cref="ControlBandStep"/> 做除法 **再四舍五入**（原来是 `Floor(c / 0.02f)`：
        /// 浮点除法在 0.58 一类的值上会落到下一档，导致同一控制力的两座城显示成相邻两种颜色）。
        /// 四舍五入把 ±1e-7 的浮点误差吸收掉，档位对同一输入恒定。</summary>
        internal static int BandOf(float pControl)
        {
            float c = pControl;
            if (!(c > 0f)) return 0;                 // 含 NaN：当作 0 档（纯红）
            int b = Mathf.RoundToInt(c / ControlBandStep);
            if (b < 0) b = 0;
            if (b > BandCount - 1) b = BandCount - 1;
            return b;
        }

        /// <summary>档位 → 归一化控制力（图例/调试用）。</summary>
        internal static float BandValue(int pBand) => BandValueStatic(pBand);

        /// <summary>【B8】分区词下标（0 低 / 1 中 / 2 高）——**唯一判定处**，图例与地图都调它。
        /// 阈值就是 <see cref="LowMidCut"/> / <see cref="MidHighCut"/>，不再有第二套 20/40/60/80。</summary>
        internal static int ZoneOf(float pControl)
        {
            float c = pControl;
            if (!(c > 0f)) c = 0f;
            if (c < LowMidCut) return 0;
            if (c < MidHighCut) return 1;
            return 2;
        }

        private static Color[] BuildBandColors()
        {
            var arr = new Color[BandCount];
            for (int i = 0; i < BandCount; i++)
            {
                float c = BandValueStatic(i);
                if (c < LowMidCut)
                {
                    float t = Mathf.InverseLerp(0.05f, LowMidCut, Mathf.Clamp(c, 0.05f, LowMidCut));
                    arr[i] = Color.Lerp(Low, Mid, t);
                }
                else
                {
                    float t2 = Mathf.InverseLerp(LowMidCut, MidHighCut, Mathf.Clamp(c, LowMidCut, MidHighCut));
                    arr[i] = Color.Lerp(Mid, High, t2);
                }
            }
            return arr;
        }

        /// <summary>静态初始化阶段用的纯函数版（不能读实例状态，也不能调 <see cref="BandValue"/> 之外的成员）。</summary>
        private static float BandValueStatic(int pBand)
        {
            if (pBand <= 0) return 0f;
            if (pBand >= BandCount - 1) return 1f;
            return pBand / (float)(BandCount - 1);
        }

        /// <summary>控制力 → 颜色（低红 / 中黄 / 高绿）。图例与每格上色共用，且只做一次数组索引。</summary>
        internal static Color ColorFor(float pControl) => _bandColors[BandOf(pControl)];

        /// <summary>档位 → 颜色（图例按档位取色时用，省一次量化）。</summary>
        internal static Color ColorForBand(int pBand)
        {
            if (pBand < 0) pBand = 0;
            if (pBand > BandCount - 1) pBand = BandCount - 1;
            return _bandColors[pBand];
        }

        /// <summary>档位 → ColorAsset（懒建 + 按档位缓存，回调里不再 `tryMakeNewColorAsset`/拼 hex）。</summary>
        private static ColorAsset ColorAssetForBand(int pBand)
        {
            if (pBand < 0) pBand = 0;
            if (pBand > BandCount - 1) pBand = BandCount - 1;
            ColorAsset cached = _bandAssets[pBand];
            if (cached != null) return cached;
            Color c = _bandColors[pBand];
            int r = Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255);
            int b = Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255);
            // 只在"某档第一次用到"时拼一次 hex（原实现是每格拼一次）
            string pHex = "#" + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");
            ColorAsset made = null;
            try
            {
                made = ColorAsset.tryMakeNewColorAsset(pHex);
                made?.initColor();
            }
            catch (Exception) { made = null; }
            _bandAssets[pBand] = made;
            return made;
        }

        // ===== 取数（B6 门控 / B7 兼容）=====

        /// <summary>
        /// 取某城本帧可用的控制力。<b>返回 false = 本帧没有可信数据，这一格不上色。</b>
        ///
        /// 【B6】门控关（`econ_rework_enabled` / `control_enabled`）或本世界还没算过时，
        /// `CityEconomyData.Control` 仍是字段初值 1.0（`Core/Data/CityEconomyData.cs:30`）。
        /// 旧实现照读 ⇒ 把"压根没算"画成"全图控制力 100% 一片绿"。现在改为**不画**。
        ///
        /// 【B7】兼容模式下我们自己的模型不参与计算，此时要读帝盒的口径；"读哪个源"的决定
        /// 收在 <see cref="EconomyMod.Core.Control.ControlEngine.TryDisplayControl"/> 里
        /// （那一处是受控白名单内的唯一兼容开关读取点），本文件因此**完全不感知**兼容模式，
        /// 也就不会出现"城市面板显示帝盒真值、地图显示我们缓存"的分裂。
        /// </summary>
        private static bool TryControlOf(City pCity, out float pControl)
        {
            return EconomyMod.Core.Control.ControlEngine.TryDisplayControl(pCity, out pControl);
        }

        /// <summary>一格 → 元对象（原版 `tile_get_metaobject_0/1/2` 的回调签名）。
        /// 【B9】此函数是**每格每帧**被调的热路径：只做数值键字典查 + 档位数组索引，**零字符串分配**
        /// （旧实现的 `Hex()` 三次 `ToString("X2")` + `cityId + ":" + hex` 拼接每次重绘要跑十几万次）。</summary>
        private static IMetaObject GetMetaForZone(TileZone pZone)
        {
            try
            {
                if (pZone == null) return null;
                City city = pZone.city;
                if (city == null || city.data == null) return null;

                float control;
                if (!TryControlOf(city, out control)) return null;   // 【B6/B7】无数据 ⇒ 该格不上色

                int band = BandOf(control);
                long cityId = city.data.id;
                long key = cityId * BandCount + band;                 // 纯数值键

                ControlMapMetaObject meta;
                if (_metas.TryGetValue(key, out meta) && meta != null) return meta;

                if (_metas.Count >= MetaCacheCap) _metas.Clear();     // 【B9】上限保护，防无限增长
                meta = new ControlMapMetaObject(cityId, city.data.name ?? "", MetaTypeId, ColorAssetForBand(band), band);
                _metas[key] = meta;
                return meta;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 【AW3 做法的等价实现】地图模式的"元对象"：只提供颜色与元数据，
        /// 不承载任何城市/王国（`hasCities/hasKingdoms` 恒 false），
        /// 所以不会影响原版的任何选择/统计逻辑。
        ///
        /// 为什么**直接实现 `IMetaObject`** 而不是像 AW3 那样继承 `MetaObject&lt;MetaObjectData&gt;`：
        /// 游戏内编译器（NML 用的 mcs）与本地 Roslyn 对 `MetaObject&lt;T&gt;` 的 `meta_type` /
        /// `getColorLibrary` 可见性判断**正好相反**（一个要求 `public override`、另一个要求
        /// `protected override`），继承写法不可能同时满足两边；而接口实现全部是 public，
        /// 两边都能编过 —— 这样"游戏内能跑"和"本地可验证"就不再冲突。
        /// 行为与 AW3 那份 74 行的 `AWMapModeMetaObject` 等价：颜色来自 `getColor()`，
        /// 城市/王国/单位一律为空。
        /// </summary>
        private sealed class ControlMapMetaObject : IMetaObject
        {
            private readonly long _id;
            private readonly string _name;
            private readonly ColorAsset _color;
            private readonly ActorAsset _actorAsset;
            private readonly int _band;
            private MetaObjectData _metaData;   // 【B9】懒建一次：原版可能在提示/统计路径反复调 getMetaData()
            private bool _cursorOver;

            internal ControlMapMetaObject(long pId, string pName, MetaType pMetaType, ColorAsset pColor, int pBand)
            {
                _id = pId;
                _name = pName ?? "";
                _color = pColor;
                _band = pBand;
                try { _actorAsset = AssetManager.actor_library.get("human"); } catch (Exception) { _actorAsset = null; }
                _color?.initColor();
            }

            /// <summary>本元对象对应的控制力档位（诊断/图例对账用）。</summary>
            internal int Band => _band;

            // ── ICoreObject ──
            public string name => _name;
            public long getID() => _id;
            public int getAge() => 0;
            public bool isAlive() => true;
            public bool isFavorite() => false;
            public void switchFavorite() { }

            // ── 颜色 / 图标 / 元数据 ──
            public ColorAsset getColor() => _color ?? ColorAsset.tryMakeNewColorAsset("#777777");
            public MetaTypeAsset getMetaTypeAsset() => _asset;
            public MetaObjectData getMetaData()
            {
                // 【B9】缓存：我们的元数据恒为 {id, name, created_time=0}，没有理由每次调用都 new
                return _metaData ?? (_metaData = new MetaObjectData { id = _id, name = _name, created_time = 0 });
            }
            public ActorAsset getActorAsset() => _actorAsset;
            public Sprite getSpriteIcon() => null;

            // ── 选中 / 光标 ──
            public bool isCursorOver() => _cursorOver;
            public void setCursorOver() => _cursorOver = true;
            public bool isSelected() => false;
            public Actor getOldestVisibleUnit() => null;
            public Actor getOldestVisibleUnitForNameplatesCached() => null;

            // ── 单位 / 家族：控制力地图不承载任何单位（与 AW3 一致）──
            public bool hasUnits() => false;
            public int countUnits() => 0;
            public IEnumerable<Actor> getUnits() => new Actor[0];
            public Actor getRandomUnit() => null;
            public Actor getRandomActorForReaper() => null;
            public int countFamilies() => 0;
            public IEnumerable<Family> getFamilies() => new Family[0];
            public bool hasFamilies() => false;

            // ── 城市 / 王国：同样为空（绝不影响原版选择与统计）──
            public bool hasCities() => false;
            public IEnumerable<City> getCities() => new City[0];
            public bool hasKingdoms() => false;
            public IEnumerable<Kingdom> getKingdoms() => new Kingdom[0];

            // ── 统计 ──
            public int getRenown() => 0;
            public int getPopulationPeople() => 0;
            public long getTotalKills() => 0;
            public long getTotalDeaths() => 0;
            public bool hasDied() => false;
        }
    }
}

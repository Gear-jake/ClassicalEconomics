using System;
using Newtonsoft.Json;

namespace EconomyMod.Services
{
    /// <summary>
    /// 【W6.2 · 2026-10-18】界面偏好（侧栏形态 / 动画 / 图标），持久化到 mod 目录 `ui_prefs.json`。
    ///
    /// 为什么不进 config.json：用户 2026-10-17 明确要求「设置精简到 10 个以内」——
    /// 那 10 个是**玩法开关**（经济重构/国家经营/金库/市场…）。这里是**界面外观**偏好，
    /// 与玩法无关，单独存一个 sidecar 文件，既不占那 10 个名额，也不污染存档。
    ///
    /// 失败一律静默：偏好读不到就用默认值（界面必须能起来）。
    /// </summary>
    internal static class UiPrefs
    {
        private const string FileName = "ui_prefs.json";

        /// <summary>侧栏当前是否收起（持久化）。</summary>
        internal static bool SideBarCollapsed;

        /// <summary>手机档默认收起（用户 2026-10-18 选定 3-B：手机默认收起）。</summary>
        internal static bool SideBarCollapsedOnPhone = true;

        /// <summary>侧栏动画总开关（用户选定 2-B 交叉淡入 + 2-D 滑入）。</summary>
        internal static bool Animations = true;

        /// <summary>【2026-10-18】控制力地图是否开启（用户点一次就长期生效，重启后自动恢复）。</summary>
        internal static bool ControlMapOn;

        /// <summary>【2026-11-29】左上角「国家信息栏」的缩放倍数（等比，默认 1）。滚轮在其上滚动即可调。</summary>
        internal static float InfoBarScale = 1f;

        // ── 【2026-12-01 用户要求「记住我拖到的位置」】三个扮演窗口的位置 ──────────────
        // 锚点统一是左上（AnchorMin=AnchorMax=(0,1)、Pivot=(0,1)），所以值就是「距屏幕左上多少」。
        // ⚠️ 哨兵用 NaN 而不是 0：0 是合法坐标（贴边），而 Newtonsoft 对 JSON 里**缺失的键不赋值**，
        // 老玩家的 ui_prefs.json 没有这几个键 ⇒ 反序列化后保持 NaN ⇒ 窗口回落到新的默认布局；
        // 一旦玩家拖动过就写实数，此后优先用他亲手拖到的位置。
        internal static float InfoBarX = float.NaN;
        internal static float InfoBarY = float.NaN;
        internal static float RailX = float.NaN;
        internal static float RailY = float.NaN;
        internal static float PaperX = float.NaN;
        internal static float PaperY = float.NaN;

        /// <summary>信息栏是否已记住位置（false ⇒ 用默认坐标）。</summary>
        internal static bool HasInfoBarPos { get { return !float.IsNaN(InfoBarX) && !float.IsNaN(InfoBarY); } }

        /// <summary>侧栏是否已记住位置。</summary>
        internal static bool HasRailPos { get { return !float.IsNaN(RailX) && !float.IsNaN(RailY); } }

        /// <summary>纸本页是否已记住位置。</summary>
        internal static bool HasPaperPos { get { return !float.IsNaN(PaperX) && !float.IsNaN(PaperY); } }

        // ── 【2-B 2026-11】常驻类面板的"常开"状态 ──────────────────────────────
        // 用户第 7 条需求：「那就允许并存」—— 侧栏从"同一时刻至多一个面板"改成
        // **面板类互斥 + 常驻类可并存**（见 UI\SideBar.cs 的 ExclusivePanels / ResidentPanels）。
        // 既然常驻类可以和任意面板同时存在，它的开合就必须跨读档/重启记住，否则每次进世界
        // 玩家都要重新把 HUD / 城市面板 / 王国面板点开一遍。

        /// <summary>HUD（数据看板）是否常驻可见。默认开 = 与改动前「进世界默认展开 HUD」一致。</summary>
        internal static bool ResidentHud = true;

        /// <summary>城市侧面板是否自动跟随原版城市窗口（SideBar 的 citypanel 开关）。默认开。</summary>
        internal static bool CityPanelAuto = true;

        /// <summary>Legacy preference retained for existing ui_prefs.json files; the v5 SideBar opens the native window.</summary>
        internal static bool KingdomPanelAuto = true;

        /// <summary>Show registered third-party Kingdom panel jump buttons; UI preference only.</summary>
        internal static bool KingdomPanelLinksEnabled = true;

        /// <summary>
        /// 【2026-10-20 用户要求「军队名称和数字显示改为可选，默认开启」】
        /// 地图军队名牌（`长安军`↵`24`）是否显示。**默认开**；关掉 ⇒ 恢复原版形态
        /// （只显示数字，且数字重新受原版开发者模式门槛限制）。
        /// 为什么放这里而不是 config.json：它和侧栏/动画一样属于**显示偏好**，
        /// 走 sidecar 才不占「设置精简到 10 项」的名额（见类注释）。
        /// </summary>
        internal static bool ArmyMapLabel = true;

        /// <summary>
        /// 【2026-10-22 兼容模式】0 = 自动（检测到帝盒/外交大修/近代战争就进入）、
        /// 1 = 强制开、2 = 强制关。**默认 0 自动**。
        /// 为什么用 int 而不是 enum：DTO 要 JSON 往返，int 最稳（旧文件缺键 ⇒ 初值 0 ⇒ 自动）。
        /// 为什么不进 config.json：用户铁律「设置精简到 10 项以内」，这只算模式位（同 ArmyMapLabel 走 sidecar）。
        /// </summary>
        internal static int CompatMode;

        /// <summary>【2026-10-23】排行榜口径：0=王国榜（默认）/ 1=帝国榜（仅兼容模式 + 检测到帝盒时可用）。</summary>
        internal static int RankMode;

        /// <summary>
        /// 【2026-10-24 外交大修模式位】0 = 自动（检测到外交大修、且没有帝盒就进入）、1 = 强制开、2 = 强制关。
        /// **默认 0 自动**。
        ///
        /// ⚠️ 为什么必须与 <see cref="CompatMode"/> 分开（2026-10-24 实机定位到的 P0）：
        /// 帝盒与外交大修**互不兼容**，而且接管的东西完全不同 ——
        /// 帝盒接管税制重算/市场/人口/金库/控制力；外交大修只接管城主上缴那一条（`payTributeToKing`）。
        /// 共用一个模式位会让「只装了外交大修」被判成帝盒兼容模式，
        /// 于是 `AnnualPipeline.SkipInCompat` 把 8 个年度阶段全停 —— 而外交大修根本没接管它们
        /// ⇒ 等于我们把自己整套经济关掉、没人接手（违背用户「不要因为兼容把我们本来的功能弄坏」）。
        /// </summary>
        internal static int DujMode;

        private static bool _loaded;
        private static bool _hasStoredCollapsed;

        /// <summary>启动时该不该收起：有用户显式偏好就用偏好，否则手机档默认收起。</summary>
        internal static bool ResolveStartCollapsed(bool pIsPhone)
        {
            Load();
            if (_hasStoredCollapsed) return SideBarCollapsed;
            return pIsPhone && SideBarCollapsedOnPhone;
        }

        private static string Path()
        {
            try
            {
                var decl = EconomyModMain.Instance?.GetDeclaration();
                if (decl == null || string.IsNullOrEmpty(decl.FolderPath)) return null;
                return System.IO.Path.Combine(decl.FolderPath, FileName);
            }
            catch (System.Exception) { return null; }
        }

        internal static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                string p = Path();
                if (p == null || !System.IO.File.Exists(p)) return;
                var dto = JsonConvert.DeserializeObject<PrefsDto>(System.IO.File.ReadAllText(p));
                if (dto == null) return;
                SideBarCollapsedOnPhone = dto.CollapsedOnPhone;
                Animations = dto.Animations;
                SideBarCollapsed = dto.Collapsed;
                ControlMapOn = dto.ControlMapOn;   // 【2026-10-18 实机修】这一行原先漏了：文件里是 true、内存里永远 false
                InfoBarScale = dto.InfoBarScale <= 0.05f ? 1f : dto.InfoBarScale;
                // 【2026-12-01】位置：老文件缺键 ⇒ DTO 初值 NaN ⇒ 这里原样保留 NaN（= 没设过）
                InfoBarX = dto.InfoBarX;
                InfoBarY = dto.InfoBarY;
                RailX = dto.RailX;
                RailY = dto.RailY;
                PaperX = dto.PaperX;
                PaperY = dto.PaperY;
                ArmyMapLabel = dto.ArmyMapLabel;   // 【2026-10-20】老文件缺这个键 ⇒ DTO 初值 true ⇒ 默认开（见 PrefsDto 注释）
                CompatMode = dto.CompatMode;
                RankMode = dto.RankMode;       // 【2026-10-22】老文件缺键 ⇒ DTO 初值 0 = 自动
                DujMode = dto.DujMode;         // 【2026-10-24】老文件缺键 ⇒ DTO 初值 0 = 自动
                // 【2-B】常驻类"常开"状态（老文件缺键 ⇒ DTO 初值 true ⇒ 与改动前行为一致）
                ResidentHud = dto.ResidentHud;
                CityPanelAuto = dto.CityPanelAuto;
                KingdomPanelAuto = dto.KingdomPanelAuto;
                KingdomPanelLinksEnabled = dto.KingdomPanelLinksEnabled;
                _hasStoredCollapsed = true;
                EconomyMod.UI.UIFx.AnimationsEnabled = Animations;
            }
            catch (System.Exception) { }
        }

        internal static void Save()
        {
            // 【2026-10-18 实机踩坑】保存前**必须先 Load**：否则在首次加载之前发生的任何 Save
            // （例如侧栏构建时的收起状态写入）会把内存里的**默认值**写回文件，
            // 把玩家已有的偏好冲掉 —— 实测表现就是"ui_prefs.json 里 ControlMapOn=true，
            // 但运行时读到 False、控制力地图永远不自动开"。
            Load();
            try
            {
                string p = Path();
                if (p == null) return;
                var dto = new PrefsDto
                {
                    CollapsedOnPhone = SideBarCollapsedOnPhone,
                    Animations = Animations,
                    Collapsed = SideBarCollapsed,
                    ControlMapOn = ControlMapOn,   // 【2026-10-18 实机修】这一行原先也漏了：Save 不写 ⇒ 重启后偏好丢失
                    InfoBarScale = InfoBarScale,
                    // 【2026-12-01】位置读写**必须成对**，否则玩家拖一次重启就丢（本项目踩过 InfoBarScale 的同一个坑）
                    InfoBarX = InfoBarX,
                    InfoBarY = InfoBarY,
                    RailX = RailX,
                    RailY = RailY,
                    PaperX = PaperX,
                    PaperY = PaperY,
                    ArmyMapLabel = ArmyMapLabel,   // 【2026-10-20】同上：读写必须成对，否则"军队名牌"关一次重启又开了
                    CompatMode = CompatMode,
                    RankMode = RankMode,       // 【2026-10-22】兼容模式位：读写同样必须成对
                    DujMode = DujMode,         // 【2026-10-24】外交大修模式位：读写必须成对
                    // 【2-B】常驻类开合同样读写成对，否则"关掉 HUD 重启又开"（ArmyMapLabel 踩过同一个坑）
                    ResidentHud = ResidentHud,
                    CityPanelAuto = CityPanelAuto,
                    KingdomPanelAuto = KingdomPanelAuto,
                    KingdomPanelLinksEnabled = KingdomPanelLinksEnabled,
                };
                System.IO.File.WriteAllText(p, JsonConvert.SerializeObject(dto, Formatting.Indented));
            }
            catch (System.Exception) { }
        }

        private sealed class PrefsDto
        {
            public bool CollapsedOnPhone { get; set; }
            public bool Animations { get; set; }
            public bool Collapsed { get; set; }
            public bool ControlMapOn { get; set; }

            /// <summary>信息栏缩放（老文件缺键 ⇒ Newtonsoft 不赋值 ⇒ 保持初值 1）。</summary>
            public float InfoBarScale { get; set; } = 1f;

            // 【2026-12-01】三个扮演窗口的位置。初值必须是 NaN 哨兵：
            // 老玩家文件里没有这些键 ⇒ 不赋值 ⇒ 仍是 NaN ⇒ 窗口用默认布局（而不是被 0 拽到左上角）。
            public float InfoBarX { get; set; } = float.NaN;
            public float InfoBarY { get; set; } = float.NaN;
            public float RailX { get; set; } = float.NaN;
            public float RailY { get; set; } = float.NaN;
            public float PaperX { get; set; } = float.NaN;
            public float PaperY { get; set; } = float.NaN;

            /// <summary>
            /// ⚠️ 初值 **必须** 是 `true`：Newtonsoft 对 JSON 里**缺失的键不赋值**，
            /// 所以老玩家的 `ui_prefs.json`（只有上面 4 个键）反序列化后就是这里的初值。
            /// 若写成 `public bool ArmyMapLabel { get; set; }`（默认 false），
            /// `Load()` 里的无条件赋值会把"默认开启"直接冲成关闭 —— 用户口径被打反。
            /// 门禁 `tools/Test-ArmyLabelToggle.ps1` 断言这个 `= true`（变异：删掉 ⇒ 红）。
            /// </summary>
            public bool ArmyMapLabel { get; set; } = true;

            /// <summary>
            /// 兼容模式位：0 = 自动 / 1 = 强制开 / 2 = 强制关。
            /// ⚠️ 初值必须是 0（自动）：老玩家的 ui_prefs.json 没有这个键，
            /// Newtonsoft 不赋值 ⇒ 保持初值；写成别的值等于替玩家改默认。
            /// 门禁 tools/Test-CompatMode.ps1 断言这个 0。
            /// </summary>
            public int CompatMode { get; set; }

            /// <summary>排行榜口径 0=王国 / 1=帝国（初值 0 ⇒ 老文件缺键也是王国榜）。</summary>
            public int RankMode { get; set; }

            /// <summary>
            /// 【2026-10-24】外交大修模式位：0=自动 / 1=强制开 / 2=强制关。
            /// ⚠️ 初值必须是 0：老玩家的 ui_prefs.json 没有这个键，Newtonsoft 不赋值 ⇒ 保持 0 = 自动。
            /// </summary>
            public int DujMode { get; set; }

            /// <summary>
            /// 【2-B】常驻类是否常开。⚠️ 三个初值**必须**是 `true`：
            /// Newtonsoft 对 JSON 里缺失的键不赋值，老玩家的 ui_prefs.json 没有这些键 ⇒
            /// 反序列化后就是这里的初值；写成 false 会把"进世界默认展开 HUD / 侧面板默认跟随"
            /// 这几条既有行为一次性打反（ArmyMapLabel 踩过同一个坑，见上方注释）。
            /// 门禁 tools/Test-SideBar.ps1 断言这三个 `= true`（变异：去掉 ⇒ 红）。
            /// </summary>
            public bool ResidentHud { get; set; } = true;
            public bool CityPanelAuto { get; set; } = true;
            public bool KingdomPanelAuto { get; set; } = true;
            public bool KingdomPanelLinksEnabled { get; set; } = true;
        }
    }
}

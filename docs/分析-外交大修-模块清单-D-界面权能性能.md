# 外交大修（Diplomacy Overhaul 0.10.1）模块清单 · D 组：界面 / 权能 / 性能 / Core 与元信息

> **分析对象**：`E:\code\new\第三方源码\外交大修\`（源码模组，`Code\` 下 78 个 .cs，`mod.json` 0.10.1）
> **分析方式**：**纯只读代码审阅**。没有编译、没有跑游戏、没有改对方任何文件。
> **判据标记**：`[已核实]` = 逐行读过源码（引用文件:行）；`[推断]` = 从代码结构/原版行为推出的结论，未经实机验证。
> **原版基线**：WorldBox 0.51.x（build 719，`ilspy\decomp` 与本仓库 `Assembly-CSharp-Publicized` 同源）。
> **我方**：`E:\code\new\工程\ClassicalEconomics`（下文简称「我方」，路径相对该根目录）。
>
> **D 组范围**：`Code\UI\`(10) + `Code\Powers\`(3) + `Code\Perf\`(10) + `Code\Core\`(8)。
> 为了回答「冲突面」，额外**只读**了 4 个 D 组之外的片段（`Diplomacy/AllianceView.cs`、`Military/BoxCommand.cs:201-214`、`Military/Visuals.cs:30-130`、`Military/Armory.cs:454-493`）——凡引用都标了「别组文件」。
>
> **Harmony ID**：`lapis0x0.diplomacy_overhaul`（`Core/Core.cs:16`）`[已核实]`
> **补丁方式**：**特性式 `[HarmonyPatch]` + 一次性 `PatchAll(assembly)`**（`Core/Core.cs:26`）—— 与我方「首帧手动 `AccessTools.Method` + `Harmony.Patch`」完全不同的路子，这是下文冲突面分析的前提。

---

## 0. 一页总览

| 维度 | 计数 | 说明 |
|---|---|---|
| **新增原生窗口**（`WindowCreator`/`ScrollWindow`） | **4** | 议会、选举与任命、国库、模组设置 |
| **新增标签**（挂在原版界面里） | **2 类** | ① 神力栏新增 1 个 `PowersTab`（`vd_tab`，含 10 个权能 + 1 设置按钮）② 原版**王国窗口左侧页签栏**注入 3 个按钮（议会/选举/国库，各自打开独立窗口） |
| **新增权能（GodPower）** | **10** | 见 §1.2 |
| **新增世界日志** | **26 条** + **改写 4 条原版日志资产** | 见 §4.5 |
| **原版方法补丁（D 组内）** | **42 个 `[HarmonyPatch]` 特性 / 实际覆盖约 62 个原版方法**（2 个是多目标 `TargetMethods()`：`Patch_IsolateFrame` 19 个、`Favorites_Switch` 3 个） | 命名牌 4、提示框 9、原版窗口行 6、地图着色/视图 4、绘制降频 3、性能层 20、Core 共享 7（有交叉） |
| **性能优化项** | **9 个开关**（`Opt` 里 9 个 + `verify` 对照校验） | 见 §2 |
| **配置组 / 开关** | **7 组 / 9 个 SWITCH** | 全部默认 `true`（见 §4.6） |
| **接口系统熔断** | `Sys.Interface`（UI 全部补丁）+ 7 个玩法系统 | 30s 内 5 次异常 ⇒ 本局该类补丁全停（`Core/Safety.cs:38`） |
| **与我方显示层的交集方法** | **5 个**（真正同方法的 3 个） | 见 §5 |

---

## 1. 界面与交互功能清单

### 1.1 主表

| # | 功能 | 出现在哪里（窗口/标签/地图模式/铭牌/浮动提示） | 挂的原版方法（文件:行 / 方式） | 开关 |
|---|---|---|---|---|
| U1 | **模组神力标签页** `ModTab`（`vd_tab`） | 原版**神力栏**（底部 god-power 栏）新增一个 PowersTab；图标 `ui/Icons/iconKingdom`；含 1 设置按钮 + 10 权能按钮 + 2~3 条分隔线（军队大修开时多一组） | `TabManager.CreateTab`（`Powers/Tab.cs:32`）+ `PowerButtonCreator.AddButtonToTab`（`:56-75`）；热重载时清掉自己 `vd_*` 按钮重建（`:39-52`） | 无独立开关（总在） |
| U2 | **10 个权能** | 同上标签页内（`force_map_mode` = Kingdom/City/Army 决定点选时强制的地图视图） | `GodPower` 资产注册进 `AssetManager.powers`（`Powers/Powers.cs:21-83, 88-118, 181-224, 349-364`） | 军团的 3 个受 `vd_military_enabled`（`Tab.cs:66`） |
| U3 | **王国窗口 · 左侧页签按钮** | 原版**王国窗口**（`kingdom` ScrollWindow）左侧竖排页签栏，复制 `Villages` 页签模板后去掉页签组件（点了打开独立窗口） | **无 Harmony**：靠 `KingdomWindow.showStatsRows` 的 Postfix 时机调 `KingdomTabWindow.EnsureButtons`（`KingdomView.cs:13,73` → `KingdomTabWindow.cs:86-133`） | 议会按钮受 `vd_parliament_enabled`（`ParliamentWindow.cs:71`） |
| U4 | **议会窗口**（`vd_parliament`，560×330） | 独立窗口；8 个区块：外框/政体/议席半圆图/氏族列表/政治罗盘/氏族明细/政策列表/议案+倒计时 | 同上（走 U3 按钮打开）；`WindowCreator.CreateEmptyWindow`（`KingdomTabWindow.cs:150`） | `vd_parliament_enabled` |
| U5 | **选举与任命窗口**（`vd_election`） | 独立窗口；左侧共和国=执政选举 / 君主国=王位继承，右侧=**封疆图**（每 zone 4px 的城市→氏族着色图，可点选） | 同上；封疆图自绘（`ElectionWindow.cs:385-527`） | 总在（无独立开关）`[已核实]` |
| U6 | **国库窗口**（`vd_treasury_window`，250×330） | 独立窗口；顶部存金+去年结余，中部**桑基流向图**，下部账簿（滚动） | 同上（`TreasuryWindow.cs:38` 插在 `Interesting People` 前、占 `space (1)` 空位） | 总在 |
| U7 | **模组设置窗口**（`vd_settings_window`） | 独立窗口，2 列 5 张卡片 8 个开关；入口是 U1 里的 `vd_settings` 按钮 | `WindowCreator.CreateEmptyWindow`（`SettingsWindow.cs:107`） | — |
| U8 | **议会快捷按钮** | 屏幕**右下角**（`CanvasRight`），跟着左下角原版"取消选中"按钮一起滑进滑出 | `PowerButtonSelector.updateSelectedUnitCancelButton` **Postfix**（`ParliamentWindow.cs:827`），按钮靠复制原版 `CancelSpecialSelector` 拼（`:86-130`） | `vd_parliament_enabled` |
| U9 | **附庸/宗主/国库行（王国窗口）** | 原版王国窗口属性栏：`vd_row_overlord`、`vd_row_vassals`、`vd_treasury`、`vd_arms_standard`、`vd_guard_unpaid` | `KingdomWindow.showStatsRows` **Postfix**（`KingdomView.cs:13,78,86`）+ `StatsWindow.showStatRow(11参)` **Prefix**（`KingdomView.cs:120-137`，挂在 `pId=="tribute"` 之前插行） | 知行受 `vd_military_enabled` |
| U10 | **城市窗口军械/欠饷行** | 原版城市窗口属性栏 | 同一 `StatsWindow.showStatRow` Prefix 的 `CityWindow` 分支（`KingdomView.cs:139-146`） | `vd_military_enabled` |
| U11 | **王国悬停提示**：政体名副标题 + 国库 + 军械 + 欠饷；集团人口/兵力 | 地图上鼠标悬停王国 | `TooltipLibrary.showKingdom` **Postfix**（`KingdomView.cs:220-244`）+ `Tooltip.addLineText` **Prefix**（`:249-272`，借原版加"城市数"那一行的时机插行） | 同上 |
| U12 | **城市悬停提示**：地方军欠饷 | 地图上悬停城市 | `TooltipLibrary.showCity(string,Tooltip,TooltipData)` **Postfix**（`KingdomView.cs:161-185`） | `vd_military_enabled` |
| U13 | **军队提示"命令"行** + **军队窗口"命令"行** | 军队悬停提示（接在"队长"行后）+ 原版军队窗口属性栏 | `TooltipLibrary.showArmy` Postfix + `Tooltip.addLineText` Postfix（`ArmyView.cs:29,56`）；`ArmyWindow.showStatsRows` **Postfix**（`ArmyView.cs:78`） | 命令系统受 `vd_military_enabled` |
| U14 | **联盟/集团地图层** | 原版**联盟地图模式**（未新增 MetaType）被重写：按"阵营"（含附庸）着色、高亮、提示、点击、名牌 | 改 `MetaTypeLibrary.alliance` 的 5 个委托（`Diplomacy/AllianceView.cs:12-18`，别组文件）+ `TileZone.getAllianceOnZone` **Postfix**（`:120`）+ `NameplateLibrary.actionAlliance` **Prefix→false**（`:140-202`）+ `TooltipLibrary.showAlliance` Postfix（`:206`） | `[推断]` 跟联盟玩法（无独立开关） |
| U15 | **附庸边界颜色**（地图着色） | 王国地图模式：附庸国界用**宗主色**；行省连填充也用宗主色 | `ZoneCalculator.checkFadeAndSelectionColors` **Prefix**，`[HarmonyPriority(Priority.First+1)]`（`KingdomView.cs:191-217`） | `vd_feudal_enabled` ∧ `Sys.Vassal` |
| U16 | **框选军队→强制城市视图** | 地图模式被**额外强制**：框选了军队但没选神力时 | `Zones.getForcedMapMode` **Postfix(ref MetaType)**（`Military/BoxCommand.cs:202-214`，别组文件） | `vd_military_enabled` |
| U17 | **政体名/领袖称呼替换（全局文本）** | 王国窗口标题、领袖卡片、`国王`行、`国王在位`、`历代国王`、王国/城市提示、单位提示副标题、底部信息栏、忠诚明细、好感明细、世界日志 | 7 个钩子 + 2 个 `getTranslationKey`（`RulerTitles.cs:32,64,82,98,115,133,151,170,188`）；模板 key 用 `Government.TitledKey` 按政体注册（`LM.AddToCurrentLocale` 系） | `vd_gov_name_enabled`（`Government.cs` 内 1 处） |
| U18 | **王国窗口标题改政体名** + 领袖卡片换皇冠（共和国=金橄榄冠） | 原版王国窗口 | `KingdomWindow.showStatsRows` Postfix（`KingdomView.cs:13-90`）、`KingdomWindow.showTopPartInformation` Postfix（`RulerTitles.cs:32-61`） | `vd_gov_name_enabled` |
| U19 | **选中王国时底部信息栏金币格改国库** | 底部 `CanvasLeft` 选中栏 | `SelectedKingdom.showStatsGeneral` **Postfix**（`KingdomView.cs:94-116`），改写 `i_money` 数值 + 悬停文案 | 总在 |
| U20 | **政策选项提示**（数值 + 票数 + 是否通过） | 议会窗口里的政策按钮提示 | `TooltipLibrary.showTip` **Postfix**（`ParliamentWindow.cs:801-824`）+ `Tooltip.showStatValues()` | `vd_parliament_enabled` |
| U21 | **沙盘铭牌文字**（王国名牌 = 政体显示名） | **地图国家名牌** | `NameplateText.showTextKingdom` **Prefix**（存当前王国，`KingdomView.cs:275`）+ `NameplateText.getStringForNameplate` **Prefix(ref pName)**（换名，`:293-305`） | `vd_gov_name_enabled` ∧ `Sys.Interface` |
| U22 | **阵营名牌**（人口=整个阵营，可选附兵力） | **联盟地图模式**下的名牌：每个联盟一块（挂最强成员/附庸首都），无联盟集团只在宗主首都显示宗主名 | `NameplateLibrary.actionAlliance` **Prefix→false**（整段接管派发，`AllianceView.cs:140`），内部用 `getStringForNameplate` 委托 + `setText` 委托（`:145-163`） | `Sys.Interface` |
| U23 | **特质提示补充**（天命 / 并入进度） | 原版王国特质悬停提示 | `TooltipLibrary.showKingdomTrait` **Postfix**（`Core/Hooks.cs:104-120`） | 天命=`vd_cycle_enabled`，并入=`vd_feudal_enabled` |
| U24 | **战争窗口行**（停战条件 / 战争分数 / 和谈对象） | 原版战争窗口 | `WarWindow.showStatsRows` + `TooltipLibrary.showWar`（`Diplomacy/PeaceTalks.cs:514,540`，别组文件） | `vd_peace_enabled` |
| U25 | **地图绘制降频**（不新增内容，只降帧） | 国界重画 / 右下统计面板 / 家族物种图标 | 见 §2 P3 | `vd_perf_enabled` |

### 1.2 十个权能（GodPower）明细 `[已核实]`

| 权能 id | 作用 | 强制视图 | 关键实现 |
|---|---|---|---|
| `vd_make_vassal` | 点宗主 → 点附庸，建立附庸关系 | Kingdom | `Vassals.MakeVassal`（`Powers.cs:393-420`） |
| `vd_incite_independence` | 点附庸，立刻向宗主发动独立战争 | Kingdom | `Independence.StartWar`（`:446-463`） |
| `vd_great_rebellion` | 点国家，触发大规模叛乱 | Kingdom | `GreatRebellion.Trigger`（`:423-433`） |
| `vd_mandate` | 点国家，推进一步王朝周期（天命） | Kingdom | `Cycle.Advance`（`:435-443`） |
| `vd_release_city` | 点城市，脱离为附庸 | City | `Vassals.ReleaseCity`（`:366-380`） |
| `vd_command_army` | 点军队 → 点目标城市/空地：下令移动/驻扎/进攻 | Army→City（动态改 `force_map_mode`，`:243-247`） | `Orders.CommandArmy`（`:260-308`） |
| `vd_order_kingdom_attack` | 点出兵国 → 点目标城市：全军进攻/回防 | Kingdom | `Orders.AttackWithKingdom` / `RecallKingdom`（`:311-347`） |
| `vd_release_army` | 交还某国所有被玩家指挥的军队 | Kingdom | `Orders.ReleaseCommand`（`:227-240`） |
| `vd_transfer_city` | 移交单城（禁止首都） | City | `CityActions.TransferCity`（`Powers/CityActions.cs:9-18`）→ 原版 `City.joinAnotherKingdom` |
| `vd_annex` | 吞并整个王国（其附庸转给吞并方） | Kingdom | `CityActions.Annex`（`CityActions.cs:20-36`） |

> **回答你们的三个疑问**（`[已核实]`）：
> 1. **`ModTab` 不是"顶栏"Tab** —— 它是**神力栏（底部 god-power PowersTab）**里的一个新标签页 `vd_tab`（`Tab.cs:27-79`）。
> 2. **`Powers` 是 10 个新增 GodPower**（`AssetManager.powers` 资产），不是"别的"。
> 3. **`CityActions` 不是"城市面板新按钮"** —— 它是 U2 里 `vd_transfer_city`/`vd_annex` 两个权能的**动作层**（直接调原版 `City.joinAnotherKingdom`、`Vassals.*`），本身没有 UI。

### 1.3 桑基图（`SankeyGraphic`）——我方做图表前必须知道的事 `[已核实]`

| 项 | 内容 |
|---|---|
| 画在哪 | **国库窗口**（U6）中部 `FlowY/FlowH = 150px` 的区域（`TreasuryWindow.cs:116-147`）；不是独立窗口、不是 HUD |
| 是什么类 | `public class SankeyGraphic : MaskableGraphic`（`UI/SankeyGraphic.cs:9`），重写 `OnPopulateMesh`（`:27-48`）自己拼三角形 |
| 几何 | 一条"带子"= `Band{x0,y0,x1,y1,h,color}`，用 **24 段 smoothstep（`t*t*(3-2t)`）** 插值出 S 形，每段 2 顶点、2 三角形；坐标原点=图左上角、y 向下 |
| 数据源 | **它自己的账簿 `Ledger`**（`Economy/Ledger.cs`，别组文件），不是原版数据、也不是我们的数据：`TreasuryWindow.Account.Of(kingdom)`（`:213-247`）读 `Ledger.LastYear(kingdom, Flow.Tax/Tribute/Reparations/King/Guard/Arms/Plots/Overlord/ReparationsPaid)` + 每城 `Ledger.LastYear(city)` |
| 结构 | 左：收入各股（上缴最多的 3 城单列 + 其余合并 + 贡赋 + 赔款 + 必要时"动用存金"）→ 中间竖条（上段=领袖份 `Flow.King`、下段=国库）→ 右：支出各股（禁军/军械/密谋/上缴宗主/付出赔款 + 结余） |
| 刷新 | 每 0.5s 由 `KingdomTabWindowTicker`（`KingdomTabWindow.cs:283-295`）比对**数据指纹**（`:72-91`），变了才整块重建 |
| 颜色/字号 | `UiKit.Hex` 固定色板；字号 6–11（`UiKit.Text`），标签用 `UiKit.Fit` 截断 |
| **给我方的启示** | ① 它已经占了"钱从哪来到哪去"的**国家层面年度流量图**（税/贡/赔/军费/密谋），且口径是它自己的账簿；② 我方若做图，**不要**再做同一张国家年度收支桑基（重复+口径打架），可做：跨年**趋势**、**城际/商品**流向、**阶层/税负**结构（这些它没有）；③ 它的图形类（`MaskableGraphic.OnPopulateMesh`）是可复用的技术路线，但**它是 GPL/其自有许可**（`LICENSE` 在仓库根，未细读）—— 是否可直接抄代码需你定。 |

### 1.4 地图显示：它有没有抢着色/铭牌？

| 原版点 | 它怎么动 | 判定 |
|---|---|---|
| `Zones.getForcedMapMode` | **Postfix**（`Military/BoxCommand.cs:202-214`）：仅当"没有选神力 + 框选了军队"时返回 `MetaType.City` | **抢了"强制视图"的一个入口**，但只在框选态、且仅当原版返回 `None` 时生效（保守）`[已核实]` |
| `Zones.getCurrentMapBorderMode(bool)` | **不碰**（全树仅我方 `PatchControlMapMode.cs:69` 前缀它）`[已核实]` | 不抢 |
| 新增地图模式（MetaType） | **没有**。全树无 `MetaTypeLibrary.add`/新 `MetaTypeAsset`；只在 `MetaTypeLibrary.alliance` 上替换 5 个显示委托（`AllianceView.cs:12-18`） | 不新增模式，只**改写联盟模式的表现** |
| `ZoneCalculator.checkFadeAndSelectionColors` | **Prefix**、`Priority.First+1`：王国模式下把附庸国界换成宗主色（行省连填充也换），保留原透明度（`KingdomView.cs:191-217`） | **抢了边界颜色**（附庸边界）；注释明确"排在其他接管边界绘制的模组前面，它们记下的也是换过的颜色"`[已核实]` |
| `TileZone.getAllianceOnZone` | **Postfix**：附庸借宗主的联盟（让联盟上色/边界把附庸并入阵营）（`AllianceView.cs:120-136`） | **抢了联盟归属** |
| `NameplateLibrary.actionAlliance` | **Prefix→return false**：整个"联盟名牌 + 无联盟宗主名牌"派发由它接管，并打印**阵营人口**、可选兵力（`AllianceView.cs:140-202`） | **完整接管一个名牌派发函数** |
| `MapStats.updateStatsForPanel` | Postfix 只改计时器（降频），不改数值（`Perf/VisualThrottle.cs:20-30`） | 只降频 |
| 铭牌文本 | 见 §1.5 / §5 | 部分接管 |

### 1.5 铭牌与提示（重点：与**我方 GDP 铭牌**什么关系）

**它的两处名牌改动**（都在 `Code/UI/KingdomView.cs`）：

1. `NameplateText.showTextKingdom(Kingdom, Vector3)` **Prefix**（`:275-291`）—— 只把当前王国塞进静态字段 `Current`，Postfix 清空（纯记录，不改文本）。
2. `NameplateText.getStringForNameplate(string pName, int pPopulation)` **Prefix(ref string pName)**（`:293-305`）—— 当 `Current != null` 时，把**名字参数整个替换**成 `Government.DisplayName(kingdom)`（= "附庸国·政体" 之类）。
   ⇒ **它是"换掉名字段"，不是"替换整行字符串"**；人口段仍由原版 `getStringForNameplate` 自己拼。`[已核实]`

**协调**：`getStringForNameplate` 的返回值最终交给 `NameplateText.setText(string, Vector3, int)`。
我方 `PatchNameplateGdp` 挂的正是 **`setText` 的 Prefix（`ref string pNewText`）**（`Core/Patches/PatchNameplateGdp.cs:103,111,127-144`），把 `" | GDP 1,234"` 后缀拼进**入参**（为了底板宽度自适应）。

⇒ **两者是"先它换名、再我加尾"的串联，不是覆盖** `[已核实+推断]`：
- 文本 = `政体名` + 空格 + `原版人口` + `我方 GDP 后缀`；
- 联盟模式下它接管 `actionAlliance`，用**王国底板 + `nano_object = Kingdom`** 显示**阵营人口**；此时地图模式是 `Alliance`，我方 `NameplateGdp.SuffixFor` 的"模式闸"（`Core/NameplateGdp.cs:271-293`，只有 Kingdom/City 模式才加）返回 null ⇒ **我方不加 GDP**，不会出现"阵营人口 + 单国 GDP"的语义错配 `[已核实（代码路径）/推断（实机渲染）]`；
- 唯一残留视觉风险：它换名后名字更长（`附庸国 · 王国`），我方后缀再叠加，**名牌总长变大**；我方把 GDP 拼进 `setText` 入参正是为了让原版按完整文本重算底板宽（见 `PatchNameplateGdp.cs` 头注释的实机测量记录）⇒ 底板应能自适应 `[推断，建议实机看一眼]`。

**它的提示框改动（全部与我方无交集，因为我方一个 `TooltipLibrary.*` 都没挂）**：
`showKingdomTrait`（Hooks）、`showKingdom`、`showCity`、`showArmy`、`showActor`、`showLoyalty`、`showKingdomOpinion`、`showAlliance`、`showTip`、`showWar`；另有 `Tooltip.addLineText` **Prefix**（借"加某一行"的时机插自己的行，两处）。

**原版窗口统计行**：

| 原版方法 | 它的用法 |
|---|---|
| `StatsWindow.showStatRow(string,object,string,MetaType,long,bool,string,string,TooltipDataGetter,bool)` | **Prefix**，`pId=="tribute"` 时先插国库/军械/欠饷行（`KingdomView.cs:120`） |
| `StatsRowsContainer.showStatRow` | **Prefix**，把 `kingdom_statistics_king_ruled`/`past_kings` 换成政体模板（`RulerTitles.cs:115`） |
| `KingdomWindow.showStatsRows` | **Postfix**（标题 + 宗主/附庸行 + 页签按钮，`KingdomView.cs:13`） |
| `KingdomWindow.showTopPartInformation` | **Postfix**（领袖卡片标题 + 皇冠贴图，`RulerTitles.cs:32`） |
| `ArmyWindow.showStatsRows` | **Postfix**（"命令"行，`ArmyView.cs:78`） |
| `WarWindow.showStatsRows` | 战争窗口行（`PeaceTalks.cs:514`，别组） |

> ⚠️ 这 6 个方法**正是我方红线明令禁止碰的**（`tools/Test-NoVanillaWindowTouch.ps1` 断言 A/B：不得出现 `showStatRow`/`showStatsRows`/`updateStatsRows`，不得把 `CityWindow`/`KingdomWindow`/`StatsWindow` 当 Harmony 目标；我方的 `PatchStatsRows.cs` 已整体删除）。详见 §5.4。

### 1.6 官职头衔 `RulerTitles`：它改了什么全局文本

- **不改任何 `LocalizedText` 词条内容**，而是把**原版硬编码的 key 换成按政体注册的 key**（`Government.RulerKey` / `Government.TitledKey`，后者用 `LM.AddToCurrentLocale` 动态造词条）`[已核实]`。
- 两个**会波及全局文本**的钩子（你问的那两个）：
  - `LoyaltyAsset.getTranslationKey` **Postfix**（`RulerTitles.cs:151-167`）：把 `loyalty_king` → `vd_title_leadership_*`、`loyalty_king_ruled` → `vd_title_rule_*`；**只在外层 `TooltipLibrary.showLoyalty` 正在跑时生效**（`Patch_RulerLoyaltyTip` 用静态 `Current` 做门）。
  - `OpinionAsset.getTranslationKey` **Postfix**（`:188-201`）：只把 `opinion_kings_mood` → `vd_title_mood_*`，且**只在外层 `showKingdomOpinion` 正在跑时生效**。
  ⇒ 影响面 = "忠诚/好感明细里的国王项"，**不是**无条件改写所有翻译。
- **与我方本地化钩子的关系**：我方 `PatchLocalizedTextRefresh` 挂 `LocalizedTextManager.setLanguage` **Postfix** → 逐键 `LocalizedTextManager.add(key, value, replace:true)` 重注入 + `LocalizedTextManager.updateTexts()` 全量重读（`Services/LocalizedTextBridge.cs:53-110`）。
  - **不会清掉它的动态词条**：我方是**逐键覆盖式追加**，不重建整表；它的 `vd_*` 键与我方键名不同域，无冲突 `[已核实]`。
  - **会连带刷新它的组件**：`updateTexts()` 遍历全部已注册 `LocalizedText`，它的窗口标题（`LM.AddToCurrentLocale(id+"_window_title", …)`）也在其中，重读后取值不变 ⇒ 无害 `[已核实+推断]`。
  - 唯一注意：它的窗口标题是**每次打开时**用王国名重新 `AddToCurrentLocale` 覆盖的（`KingdomTabWindow.cs:177-178`），若切语言时窗口正开着，标题会先回到旧值再被它下次打开覆盖 `[推断，需实机]`。

---

## 2. 性能层（`Code/Perf/`）清单 —— 一句话一项

> 总开关：`vd_perf_enabled`（`Settings.PerfEnabled`）。每项一个 `Opt.*` 静态 bool（`Perf/Opt.cs:14-35`），运行时出错只关这一项并**回退原版逻辑**（`Perf.cs:54-62`）。启动/关闭时会强制重建缓存（`Perf.cs:34-51`）。
> 另有**对照校验开关** `Opt.verify`（默认关，很慢）：开了以后号称"结果不变"的改写会**同时跑原版算法逐项比对**并写日志（`Perf/Dev/Verifier.cs`）。

| # | 文件 | 优化点 | 手段 | 会不会改变原版行为 |
|---|---|---|---|---|
| P1 | `Edges.cs:9` | **地图边缘图层** `WorldLayerEdges.redraw` | **Prefix→false 接管**：原版把一个地块变化时重画"所在区块 + 周围 8 区块"，这里只重画 `World.world.tiles_dirty` 里每个地块**及其正上/正下邻居**（边缘像素只取决于这三格） | **应当逐像素相同**（有 `Opt.verify` 逐像素比对，保留了原版结果）；仍做原版的 `_dirty_chunks.Clear()` + `updatePixels()` `[已核实]` |
| P2 | `Favorites.cs:57/76/96/137` | **收藏物品/单位**：按钮 `hasAny` + 地图收藏物品图标 | 每 **0.5s** 重建一次名单（或玩家切换收藏时立即置脏）；`drawFavoriteItemsMap` 改为遍历名单 | **可见滞后 ≤0.5s**（读档、掉落等直接改数据的情况靠定时重建兜底）⇒ **有可见差异**，但属"显示层"而非规则 `[已核实]` |
| P3 | `VisualThrottle.cs:10/23/33` | **三处显示刷新降频** | ① `ZoneCalculator.redrawZones` Postfix：把 `_redraw_timer` 从 `0.01`（每帧）改成 **0.1s**；② `MapStats.updateStatsForPanel` Postfix：`_timer_stats` `0.1→0.5`（**每 25 帧**重数一次）；③ `drawFamilySpeciesIcons` **Prefix 接管**：位置/图标每 **0.2s** 重算，每帧照常绘制 | **只是降帧**，数值不变；代价是国界/统计面板/家族图标最多滞后 0.1s / 25 帧 / 0.2s `[已核实]` |
| P4 | `WildBuildings.cs:21/28/39` | **野生王国建筑名单** `WildKingdomsManager.beginChecksBuildings` | **Prefix 直接跳过重建**（`_dirty_buildings` 保持 true），改为在"遗迹刷老鼠"`updateRuinRatSpawn`、"蔓延衰退"`checkBiome` 运行**之前**强制重建 | 等价但**延后**：名单只在两处使用点之前才重建 ⇒ 任何**第三方**读 `kingdom.buildings`（野生）会读到过期数据 `[推断]` |
| P5 | `CityBuildings.cs:187` 等 9 个钩子 | **城市建筑名单** `CityManager.updateDirtyBuildings` | **Prefix→false 接管**：只重建"脏城"（`_dirty` 集合 + 扫各 zone 的 `_dirty`）；并**补上原版靠全量重建掩盖的 4 处漏通知**（区域划给新城市、城市换王国、建筑状态变化、拆除/死亡） | **这是有实质改写的优化**：它**改了原版的脏标记语义**（多了 5 个标记点：`setDirtyBuildings`/`TileZone.setCity`/`City.setKingdom`/`City.updateCityStatus`/`Building.setState,setAnimationState,kill`）。重建顺序复刻原版（按 `city.zones[i].buildings_all`）。有 `Opt.verify` 全量比对 `[已核实]` |
| P6 | `EnemySearch.cs:125/137` | **单位找敌人** `BaseSimObject.findEnemyObjectTarget` + `EnemyFinderContainer.findEnemiesOfKingdomInChunk` | **Prefix→false 接管**，用**下标遍历**复刻原版 `checkObjectList`，消掉 `IEnumerable` 装箱与 `List<Actor>→List<BaseSimObject>` 的接口枚举 | **逐字复刻**：遍历顺序、`Randy` 消耗次数与顺序都与原版相同（源码注释明写）+ `Opt.verify` 比对"先找到哪个" `[已核实]` |
| P7 | `StatsPool.cs:59/70` | **属性容器池** `BaseStats.clear()` / `BaseStats.set()` | clear 时把 `BaseStatsContainer` 回收进**按线程**的栈（上限 2048/线程）；`set` 用 **Transpiler** 把 `new BaseStatsContainer()` 换成 `Rent()` | **行为等价但对象被复用**：容器只被所属 `BaseStats` 引用（注释论证）；带 `VerifyNoAlias`（不许两处持有同一容器/池里躺着在用的容器）`[已核实]` |
| P8 | `SimZones.cs:144/155` | **区块建筑名单** `SimObjectsZones.checkBuildings` | 维护 `chunk→建筑` 索引，只对"脏区块"取建筑；**用 `HashSet<Building>` 的私有 `InternalIndexOf` 取槽位号排序**以复刻原版顺序 | **顺序敏感的改写**（顺序决定"先找到哪栋建筑/敌人"），靠槽位号复刻 + `Opt.verify` 比对；索引失效时整体重建 `[已核实]` |
| P9 | `Perf.cs:63` | 总开关热切换 | `MapBox.Update` Prefix 每帧读一次设置 | 只读设置 |

**D 组 Dev 工具**：`Perf/Dev/`（9 个文件，~1700 行）是**只在模组目录里存在 `bin/` 时才启用**的开发通道（`cmd.txt` 写命令、`out.log` 读结果：读档/提速/跑基准/遍历堆/校验器），玩家环境不触发 —— 一句话带过，不细读。

---

## 3. 与其它系统的分工（D 组边界）

- **时钟**：`Core/Clock.cs` 用 `KingdomManager.update` Postfix 判"年"（`YearLength = 60s` 世界时间）、`WarManager.update` Postfix 判"月"（`MonthLength = 5s`），逐年按固定顺序跑 10 个系统、逐月跑 3 个（`:21-43`）。
- **我方时钟**：`MapBox.updateObjectAge` Postfix（`Core/Patches/PatchAnnualEconomy.cs:35`）+ `AnnualPipeline` 阶段机。**两套年钟互不感知**，各自幂等（它的 `Due()` 用世界时间 + "倒退即到点"处理读档）`[已核实]`。

---

## 4. Core 元信息

### 4.1 `Main.cs`（NML 外壳 + 旧配置迁移）`[已核实]`

- `class Main : BasicMod<Main>`（`:11`）—— NML 入口。
- `OnModLoad()`（`:16-23`）顺序：`MoveOldSettings(GetConfig())` → `Core.Start(GetConfig(), folder)` → `DevReload.Install(gameObject, folder, GetConfig())` → 日志 "外交大修 loaded"。
- **它没有自己的 Harmony id**（在 `Core.cs` 里，见下）。
- `MoveOldSettings`（`:26-54`）：把旧模组 ID 的 NML 配置文件（`SHIZHIYUN_DIPLOMACY_OVERHAUL.config`）逐项搬进新配置并 `Save()`，旧文件改名 `.moved`；只搬"新版本仍存在的组/开关"，其它 `KeyNotFoundException` 静默跳过。
- ⇒ **元信息点**：它**依赖 NML 的 `ModConfig` 文件位置**（`Paths.ModsConfigPath`），并且会在玩家机器上**改名玩家文件**（只改名自己那一份）`[已核实]`。

### 4.2 `Core.cs`（启动/停止/热重载）`[已核实]`

| 项 | 内容 |
|---|---|
| Harmony id | `lapis0x0.diplomacy_overhaul`（`:16`） |
| PatchAll 方式 | `new Harmony(HarmonyId).PatchAll(typeof(Core).Assembly)`（`:25-26`）—— **一次性扫描全部 `[HarmonyPatch]` 特性类**，没有注册表、没有单点失败隔离（某个类写错会在 `PatchAll` 抛出，整个 `Start` 中断）`[推断：由 PatchAll 语义推出]` |
| 开发自检 | `if (Perf.Dev.Enabled) Safety.Audit(_harmony)`（`:27`）—— 只在 `bin/` 存在时跑，检查"每个前后缀是否自带 try/catch 或有 `[SafeBy]`" |
| 初始化顺序 | `Vassals → Independence → Feudal → Government → Policies → Cycle → Assimilation → Treasury → Parliament → Politics → Restoration → PeaceTalks → Appanage → DirectRule → Integration → WorldLogs → AllianceView → Powers → Orders → Visuals → BoxCommand → ParliamentWindow → ElectionWindow → TreasuryWindow → SettingsWindow → ModTab.Build`（`:28-53`） |
| 停止 | `Perf.Perf.Stop()` + `_harmony.UnpatchSelf()`（`:56-61`）—— 热重载用 |
| 图标 | `LoadIcons`（`:65-78`）把 `GameResources/**.png` 重新 `ResourcesPatch.PatchResource` 并清 `SpriteTextureLoader._cached_sprites`（热重载换图标） |
| 资产幂等 | `Upsert<T>`（`:81-91`）—— 资产已存在时**只覆盖委托/基元/字符串字段**，不替换对象（王国、进行中的密谋引用着旧对象） |

**异常隔离（`Isolation`）**：定义在 `Core/Compat.cs:33-63`（不是 `Core.cs`）。

- `Isolation.Report(where, error)`：**按"位置 + 异常类型 + 栈首行"去重**，只记一次 `Debug.LogError`。
- `Isolation.ActorFailed(actor, step, error)`：单位 AI 出错 ⇒ 记日志 + `cancelAllBeh()`；**同一单位第 2 次出错 ⇒ `removeFromArmy()`**（"任务和军队是最常见的不一致来源"）。
- **两套机制的分工**：`Safety`（`Core/Safety.cs`）是**按系统的熔断器**（30s 内 5 次 ⇒ 本局该系统全停 + 弹一次提示；读档/新建世界 `Reset()` 恢复）；`Isolation` 是**日志去重 + 单对象止血**。前者管"整体让位"，后者管"别刷屏、别把世界卡死"。
- `Sys` 枚举（`Safety.cs:14-24`）：`Vassal, Peace, Government, Cycle, Parliament, Military, Economy, Interface` —— **`Interface` 就是我方最关心的那类（UI 全部补丁）**；它没有配置开关，只能被熔断关掉。

### 4.3 `Motives.cs`（它是不是"改写原版 AI 决策核心"？）`[已核实]`

**不是替换 AI 决策，而是在"密谋池填充"之后做**倾向过滤**：

- 唯一入口：`Hook_PlotPool`（`Core/Hooks.cs:118-143`）挂 `BehTryNewPlot.fillRandomPlots` 的 **Postfix**，对池里每个"注册过动机"的密谋算 `Wants()`。
- `Wants(actor, motive)`（`Motives.cs:33-40`）：`m = motive(actor)`；`rationality < 0`（狂人）时 `m *= Randy.randomFloat(0,2)`；最后 **以 `m/(m+1)` 的概率把密谋留在池里**（不够"想做"就被剔除）。
- 性格系数：`Personality(actor, stat, powerGrab)`（`:22-28`）= `0.5 + 2*stat`，争权类密谋遇 `ambitious` ×1.5、遇 `content` ×0.5；性格读原版 `personality_aggression / personality_administration / personality_diplomatic`。
- 另有 `IsPlotRunning(asset, kingdom)`（`:43-50`）：按**本国**判断是否已在搞同类密谋（原版查全世界）。
- ⇒ **对共存的意义**：它只**减少**原版密谋的出现概率，不改抽签算法本体、不改其它 AI 决策；但对"国王该不该发动某密谋"这一类体验有实质影响 `[已核实+推断]`。

### 4.4 `WorldLogs.cs`（26 条新日志 + 改写 4 条原版日志）`[已核实]`

**新增 26 个 `WorldLogAsset`（`group = "kingdoms"`，进左上角世界日志，不占屏幕正中）**：

| 类别 | key（去掉 `vd_log_` 前缀） |
|---|---|
| 分封/附庸（8） | `feudal`（分封城市）、`capitulated`（投降成附庸）、`ceded`（归附）、`tribute`（称臣）、`province`、`province_lost`、`hereditary_province`、`hereditary_lost` |
| 宗室/直辖（3） | `appanage`（封给宗室）、`direct_rule`（收归直辖）、`direct_rule_part`（部分城市直辖） |
| 和平（3） | `peace_white`（议和）、`peace_reparations`（赔款求和）、`peace_cession`（赔款+让出附庸） |
| 王朝周期（2） | `restored`（中兴）、`restore_failed` |
| 政体/继位（6） | `elected`、`reelected`、`inherited`、`inherited_empire`、`republic_founded`、`crowned` |
| 篡位/军政府（2） | `usurped`、`junta` |
| 政策（1） | `policy`（推行某政策） |

**改写 4 条原版日志资产**（`Retitle`，`:70-81`）：`king_new`、`king_left`、`king_dead`、`king_killed` → 换成 `vd_log_*` 词条，并把写死的"国王"换成按政体的 `$title$`（`Government.RulerTitle`）。
⇒ **与我方 `DecisionEvents` / `EventStreamService` 的语义重叠**：它做的是**"AI/国家状态变化"世界日志**（分封、议和、继位、政策…），我方做的是**"玩家抉择事件"史书流**（`EventStreamService.TypeDecision` 等）。两者**都往左上角世界日志/事件流写**，但**类型 key 不同域**（`vd_log_*` vs 我方的 `ev_*`），不会互相覆盖；重叠在**屏幕/列表空间**与**叙事口径**（同一件事可能两个模组各记一条，例如"附庸独立"）`[已核实+推断]`。

### 4.5 `Settings.cs` + `default_config.json`（7 组 / 9 开关 + 真实作用 + 调用点分布）`[已核实]`

| 组 | 开关 | 真实作用（代码里管什么） | 调用点数 / 文件 |
|---|---|---|---|
| `vd_group_vassal` | `vd_feudal_enabled` | 分封/附庸/独立/并入/行省/直辖/宗室（`Feudal.*`、`Vassals.*`、`Integration.*`、`Independence.*`）＋ U15 附庸边界颜色 | **1**（`Feudal.cs`；其余走 `Safety.On(Sys.Vassal)` 那套"系统开关"） |
| `vd_group_peace` | `vd_peace_enabled` | 和平谈判/停战条件/赔款/割让（`PeaceTalks.*`）＋ U24 战争窗口行 | **3**（`PeaceTalks.cs`） |
| `vd_group_government` | `vd_gov_auto_enabled` | 政体自动演进与"王国被改动后重算政体"（`Regime/Government/Vassals/Integration/Appanage/CityActions`） | **8**（`Appanage, CityActions, Government, Integration, Regime, Vassals`） |
| | `vd_gov_name_enabled` | **界面上的政体名/领袖称呼替换**（U17/U18/U21） | **1**（`Government.cs` 内取用，UI 侧经 `Government.*Key` 间接使用） |
| | `vd_gov_events_enabled` | 政体相关的世界事件/日志（`Regime.cs`） | **1** |
| `vd_group_cycle` | `vd_cycle_enabled` | 王朝周期（天命/中兴/篡位）+ `vd_mandate` 权能 + 天命提示 | **4**（`Cycle.cs`） |
| `vd_group_perf` | `vd_perf_enabled` | 9 项性能优化总开关（§2） | **2**（`Perf.cs`） |
| `vd_group_parliament` | `vd_parliament_enabled` | 议会/选举/政策/议案/议会窗口/右下按钮/政策提示 | **11**（`Parliament.cs, ParliamentWindow.cs, Policies.cs, RegimeNames.cs`） |
| `vd_group_military` | `vd_military_enabled` | 军队大修：指挥/禁军/军械/欠饷/框选/军团权能/军队命令行/军械&欠饷行 | **1**（`Military.cs`，其余经 `Military.On` 间接用） |

- 取用入口：`Settings.Get(group, id)`（`Settings.cs:35-42`）带**进程内缓存字典** `_cache`；`Set`（`:44-58`）落盘并对 `vd_parliament_enabled` / `vd_military_enabled` 触发 `OnToggle`（这两个开关**有即时副作用**：`Parliament.OnToggle` 会重算政策/议案、`Policies.ShowTributeTraits`；`Military.OnToggle` 会 `unselectAll`）。
- 全部默认 `true`；缺配置或读失败 ⇒ `catch { v = true; }`（**默认开**）。
- 另有 3 个"无开关、恒在"的部分：帝国/联盟地图表现（U14/U22）、选举窗口（U5）、国库窗口（U6）、世界日志与铭牌改名（U17/U21 受 `vd_gov_name_enabled`）。

### 4.6 `Hooks.cs`（6 个"多系统共用"钩子，一个原版方法只挂一个补丁）`[已核实]`

| 钩子 | 原版方法 | 干什么 |
|---|---|---|
| `Hook_FrameStart` | `MapBox.Update` **Prefix** | `Safety.Tick()`（弹熔断提示） |
| `Hook_ClearWorld` | `MapBox.clearWorld` **Postfix** | `Cycle.ResetSession()` + `Safety.Reset()` |
| `Hook_CityChanged` | `City.joinAnotherKingdom` **Prefix+Postfix** | Prefix 可**否决**（分封改接手国）；Postfix 通知周期/禁军 |
| `Hook_KingdomRemoved` | `KingdomManager.removeObject` **Prefix** | 释放附庸 + 弹道检查 |
| `Hook_EndWar` | `WarManager.endWar` **Prefix+Postfix** | 战争结算前后通知周期/并入/独立 |
| `Hook_KingdomTraitTooltip` | `TooltipLibrary.showKingdomTrait` **Postfix** | 天命/并入进度补行（U23） |
| `Hook_PlotPool` | `BehTryNewPlot.fillRandomPlots` **Postfix** | 去原版停战密谋 + 去联盟密谋 + 动机过滤（§4.3） |

### 4.7 `Compat.cs`（它怎么"与别的模组共存"）`[已核实]`

**它做的全是"原版 bug 兜底 + 别的模组出错兜底"，不改玩法**：

| 补丁 | 作用 |
|---|---|
| `DiplomacyManager.getRelation` **Postfix** | 存档后关系里丢失的王国引用，用传入的王国补上（原版之后每次算好感都报空引用） |
| `Batch<Actor>.runUpdater` **Finalizer** | 批处理任务异常隔离（只丢这一帧） |
| `KingdomOpinion.calculate` **Prefix→false（整段重写）** | 逐项算好感：**某一项抛异常就记 0**，其余照算；每项只记一次日志。⇒ **别的模组（含我们）挂的 `OpinionAsset` 仍然会被调用**，只是出错不再炸整次计算 |
| `Projectile.checkHitOnNearbyUnits` **Prefix** | 弹道记下的国家已销毁时改用射手现在的国家，或按"没射中"落地（否则每帧抛、画面卡死） |
| 约 20 个原版每帧方法 **Finalizer**（`Patch_IsolateFrame:165-186`） | `MapBox.updateSimulation/updateCities/updateActors/updateBuildings/updateWorldBehaviours/updateMapLayers/renderStuff`、9 个 Manager 的 `update`、`City.update`、`War.update`、`NameplateManager.update`、`PlayerControl.updateControls` —— 出错只丢这一环这一帧 |
| `ProjectileManager.updateProjectiles` **Prefix→false** | 逐支弹道各自兜异常，出错的箭直接移除 |
| `KingdomManager.removeObject` Prefix 里的 `ProjectileGuard` | 只在"还有箭在飞就删国家"时记一次警告 |

**关键副作用（共存时必须知道）** `[已核实+推断]`：
1. **它的 Finalizer 会吞掉"别的模组"抛进这些原版方法的异常** —— 包括**我方**补丁（若我方挂在同一方法上且没自兜）。日志会记在 `[外交大修]` 名下，**症状被掩盖**：我方 bug 变成"悄无声息不生效"。
2. `KingdomOpinion.calculate` 被它**整段接管**（Prefix→false）⇒ 任何对它 `calculate` 的 Prefix 排序、对原版 `KingdomOpinion.calculate` 的其它改造都会受影响。我方没有挂它 `[已核实]`。
3. 它**不检测、不识别**其它模组（没有 `Assembly.Load`/`Type.GetType`），所以我方**不会被它"特别对待"** —— 共存问题一律是"同方法叠加 + 异常被它兜住"。

---

## 5. 与我方显示层的冲突面（**核心一节**）

> 我方显示层挂的原版点（全部来自 `Core/Patches/*.cs`，共 8 个补丁类，**无一使用 `[HarmonyPatch]` 特性**，都是首帧 `AccessTools.Method` 手动装）：
> `MapBox.updateObjectAge`、`DebugConfig.isOn`、`QuantumSpriteLibrary.drawArmies`、`Zones.getCurrentMapBorderMode(bool)`、`Zones.getForcedMapMode()`、`MetaTypeAsset.getZoneOptionState()`、`MetaTypeExtensions.AsString`、`BehTryToEatCityFood.eatFood`、`ItemCrafting.craftItem`、`BehRepairEquipment.execute`、`BehLaunchFireworks.execute`、`City.eatFoodItem`、`Actor.die`、`LocalizedTextManager.setLanguage`、**`NameplateText.setText`**、`BehActorGiveTax.execute`、`SaveManager.saveWorldToDirectory`、`MapBox.finishingUpLoading`。
> 我方 UI 侧**完全不 patch 原版窗口**（`Test-NoVanillaWindowTouch.ps1` 硬红线）：城市/王国"侧面板"是**独立浮窗**，靠 `ScrollWindow.isCurrentWindow("city"/"kingdom")` **只读轮询**（`VanillaWindowProbe`，0 补丁）。

### 5.1 冲突矩阵总表

| # | 原版方法 | 外交大修（文件:行 / 方式） | 我方（文件:行 / 方式） | 判定 |
|---|---|---|---|---|
| C1 | **`NameplateText.setText(string,Vector3,int)`** | `AllianceView.cs:145-163` **调用**（`MethodDelegate`，非补丁） | `PatchNameplateGdp.cs:103,111` **Prefix `ref string pNewText`** 追加 `" | GDP x"` | **无补丁竞争**；文本**串联不覆盖**（它换名字段 → 我方追加尾缀）。联盟模式下它用王国底板显示阵营人口、我方模式闸关闭 ⇒ 无 GDP `[已核实]` |
| C2 | `NameplateText.getStringForNameplate(string,int)` | `KingdomView.cs:293` **Prefix(ref pName)** 换政体名 | — | 只有它 |
| C3 | `NameplateText.showTextKingdom(Kingdom,Vector3)` | `KingdomView.cs:275` **Prefix** 存 `Current` | — | 只有它 |
| C4 | `NameplateLibrary.actionAlliance` | `AllianceView.cs:140` **Prefix→false 整段接管** | — | 只有它（副作用：联盟模式下名牌由它决定） |
| C5 | `TileZone.getAllianceOnZone` | `AllianceView.cs:120` **Postfix**（附庸借宗主联盟） | — | 只有它 |
| C6 | **`Zones.getForcedMapMode()`** | `BoxCommand.cs:202`（别组）**Postfix(ref MetaType)**：框选军队时强制 `City` 视图 | `PatchControlMapMode.cs:59,75-76` **Prefix→false**：我方"控制力地图"开启时直接返回我方 MetaType | **同方法不同人 → 我方前缀短路**：我方控制力地图开着 ⇒ 原版不跑、**它的 Postfix 仍会执行但 `__result` 已非 `None` ⇒ 条件不成立** ⇒ 它的"框选切城市视图"**静默失效**。我方关掉时两者都正常 `[已核实+推断]` |
| C7 | `Zones.getCurrentMapBorderMode(bool)` | — | `PatchControlMapMode.cs:69` **Prefix** | 只有我方 |
| C8 | `MetaTypeAsset.getZoneOptionState()` | `AllianceView.cs:37` **调用**（不补丁） | `PatchControlMapMode.cs:71` **Prefix**（只对我方资产返回 0） | 无冲突 |
| C9 | `MetaTypeExtensions.AsString(MetaType)` | — | `PatchControlMapMode.cs:73` **Prefix** | 只有我方 |
| C10 | `ZoneCalculator.checkFadeAndSelectionColors` | `KingdomView.cs:191` **Prefix**（`Priority.First+1`，附庸边界用宗主色） | — | 只有它；但**会改我方地图上看到的边界颜色**（显示层间接影响） |
| C11 | `ZoneCalculator.redrawZones` | `VisualThrottle.cs:10` **Postfix**（计时器 0.01→0.1s） | — | 只有它；⇒ 我方控制力地图的重画频率也被降到 ~10Hz `[推断]` |
| C12 | **`QuantumSpriteLibrary.drawArmies`** | `Visuals.cs:39`（别组）**替换资产回调** `armies.draw_call = DrawArmyFlags`（**不是 Harmony**），仅在 `!Military.On` 时才转调原版 `drawArmies`（`:81-85`） | `PatchArmyLabel.cs:68` **Prefix→false 接管** + **Transpiler** 改 `countUnits()` 输出（`:174`） | **抢同一个绘制点**：`vd_military_enabled`（默认开）时它自绘、**根本不走原版 `drawArmies`** ⇒ **我方军队标签完全失效**；它关掉时才回退原版 ⇒ 我方生效 `[已核实]` |
| C13 | **`DebugConfig.isOn(DebugOption)`** | `Visuals.cs:89`（`show_all`）、`AllianceView.cs:160`（Full 名牌加兵力）**读它** | `PatchArmyLabel.cs:55,78-83` **Prefix：对 `ShowAmountNearArmy`/`ShowWarriorsCityText` 恒返回 `true`** | **同方法不同人 + 我方改返回值 ⇒ 它读到被改的值**：它会"全画军队数量"（上限 3 支）、联盟名牌附兵力，**即使玩家关掉了这两个开发者选项** `[已核实]` |
| C14 | `LocalizedTextManager.setLanguage(string)` | — （它只在运行时 `LM.AddToCurrentLocale` + `setKeyAndUpdate`） | `PatchLocalizedTextRefresh.cs:47,54` **Postfix** → 重注入 + `updateTexts()` 全量重读 | 只有我方；**会连带刷新它的组件**（它动态键仍在，因为我方是逐键 `replace:true` 追加，不重建表）`[已核实]` |
| C15 | `LoyaltyAsset.getTranslationKey` / `OpinionAsset.getTranslationKey` | `RulerTitles.cs:151,188` **Postfix**（且被外层提示框静态门收窄） | — | 只有它 |
| C16 | `TooltipLibrary.showKingdomTrait / showKingdom / showCity / showArmy / showActor / showLoyalty / showKingdomOpinion / showAlliance / showTip / showWar` | 8 处 Postfix + 1 Prefix（§1.5） | **我方一个都没挂** | 只有它 ⇒ 提示框内容与我方侧面板**并列显示**，不互相覆盖 |
| C17 | `Tooltip.addLineText` | `KingdomView.cs:249` **Prefix**、`ArmyView.cs:54` **Postfix**（借"加行"时机插行） | — | 只有它 |
| C18 | `StatsWindow.showStatRow(11参)` | `KingdomView.cs:120` **Prefix** | **我方红线禁止**（`PatchStatsRows.cs` 已删） | 只它；见 §5.4 |
| C19 | `StatsRowsContainer.showStatRow` | `RulerTitles.cs:115` **Prefix** | 禁止 | 只它 |
| C20 | `KingdomWindow.showStatsRows` / `showTopPartInformation` | `KingdomView.cs:13` / `RulerTitles.cs:32` **Postfix** | 禁止 | 只它 |
| C21 | **`ArmyWindow.showStatsRows`** | `ArmyView.cs:78` **Postfix**（"命令"行） | **我方没有**（`PatchArmyLabel` 只挂 `drawArmies`+`isOn`，**不挂 ArmyWindow** —— 与你消息里的假设不同，已核对 `Core/Patches/PatchArmyLabel.cs` 全部 4 个目标） | 只它 |
| C22 | `WarWindow.showStatsRows` / `TooltipLibrary.showWar` | `PeaceTalks.cs:514,540`（别组） | 禁止 | 只它 |
| C23 | `MapStats.updateStatsForPanel` | `VisualThrottle.cs:23` **Postfix** | — | 只它（右下统计面板计数最多滞后 25 帧） |
| C24 | `SelectedKingdom.showStatsGeneral` | `KingdomView.cs:94` **Postfix**（金币格改国库） | — | 只它 |
| C25 | `PowerButtonSelector.updateSelectedUnitCancelButton` | `ParliamentWindow.cs:827` **Postfix**（右下议会按钮跟随滑入） | — | 只它；位置见 §5.5 |
| C26 | **`BehRepairEquipment.execute`** | `Armory.cs:484`（别组）**Prefix 可 return false**（接管修装备的**收费/流程图**） | `PatchFoodPayment.cs:73` **Postfix**（修装备的**消费回补**） | **同方法不同人 → 排队执行**：它 Prefix 返回 false 时原版不跑，**我方 Postfix 仍会执行** ⇒ 我方在对"没有发生的原版消耗"做回补 `[推断：需看 RefundPostfixActorOnly 是否幂等空转，建议实机确认有无凭空补钱/重复记账]` |
| C27 | `BehActorGiveTax.execute` | 它打的是同类**另一个方法** `payTributeToKing`（`Treasury.cs:264`） | `PatchTaxFlow.cs:46` `execute` **Postfix** | **无交集**（同类不同方法），但**语义相邻**（都在动税流）`[已核实]` |
| C28 | `MapBox.Update` | `Hook_FrameStart` + `Perf_Tick` **两个 Prefix** | — | 只它 |
| C29 | `MapBox.updateObjectAge` | — | `PatchAnnualEconomy.cs:35` **Postfix** | 只我方（两套年钟并存，互不感知） |
| C30 | `Actor.die` / `SaveManager.saveWorldToDirectory` / `MapBox.finishingUpLoading` | — | `PatchInheritance.cs:60` / `LawSave.cs`、`NationSave.cs` | 只我方 |
| C31 | `City.joinAnotherKingdom` | `Hooks.cs:29` **Prefix+Postfix**（分封可否决） | — （我方 `CityActions` 类的东西不存在；我方不碰城市归属） | 只它；但它的 Prefix 可**否决**城市换国 ⇒ 若我方将来有"分配城市"的功能会被它拦 `[推断]` |

### 5.2 三类判定的归并

- **同方法不同人（排队执行）**：`Zones.getForcedMapMode`（C6，我方前缀短路它）、`BehRepairEquipment.execute`（C26，它前缀 + 我方后缀）、`QuantumSpriteLibrary.drawArmies`（C12，**不是排队而是抢同一个绘制入口**：它换资产回调、我方补丁原版方法）。
- **抢同一个字符串 → 互相覆盖**：**没有**。名牌路径是"它换名字段 → 我方追加尾缀"的**串联**（C1），不是谁覆盖谁；唯一需要盯的是**总长变长后的底板宽度**（我方已按"改入参"实现自适应）。
- **无交集**：C2-C5、C7-C11、C14-C24、C27-C31 的绝大多数（我方只碰地图模式/名牌/军队标签/本地化/经济钩子，它碰窗口行/提示框/联盟层/旗帜绘制）。

### 5.3 三条高风险（建议优先实机验证）

1. **军队标签 C12/C13（最可能"看得见"的冲突）** —— `vd_military_enabled` 默认**开**，它的 `draw_call` 替换让原版 `drawArmies` 完全不被调用 ⇒ **我方「军队名 + 兵力」标签失效**；同时我方把 `DebugConfig.isOn(ShowAmountNearArmy/ShowWarriorsCityText)` 强制为 `true`，它读同一个开关 ⇒ **它会给所有军队画数量、联盟名牌附兵力**（玩家选项被无形打开）。
   ⇒ 建议：共存时要么关掉它的军队大修（`vd_military_enabled=false`，代价是它的军团/军械玩法没了），要么我方让位（`Core/Military/ArmyRegistry.MapLabelActive()` 已有门控，可加"检测到外交大修 ⇒ 地图标签让位"）。
2. **`Zones.getForcedMapMode` C6** —— 我方开「控制力地图」时它的"框选军队→城市视图"失效；且我方 `NameplateGdp.CurrentMode()` 用**反射**调这个方法（`Core/NameplateGdp.cs:149-157`），走的是 Harmony 后的版本 ⇒ 会看到"我方强制值"再看到"它的 Postfix 值"`[推断]`。这不会坏，但"两面都以为自己控制了地图模式"。
3. **`BehRepairEquipment.execute` C26** —— 唯一一处"它 Prefix 接管 + 我方 Postfix 回补"的组合，存在**重复记账/凭空回补**的理论风险。

### 5.4 我方红线 vs 它的"原版窗口补丁"（症状归因提醒）

- 我方 `tools/Test-NoVanillaWindowTouch.ps1` 记录的血泪教训（掩码二分实证）：**给原版窗口的显示/行列表方法打 Harmony 补丁，原版国家面板的城市列表就会点不动**。因此我方立了三条硬红线（不得出现 `showStatRow`/`showStatsRows`/`updateStatsRows`；不得把 `CityWindow`/`KingdomWindow`/`StatsWindow` 当 Harmony 目标；不得用特性式补丁）。
- **外交大修恰好大量挂在这些方法上**（C18-C22：`StatsWindow.showStatRow`、`StatsRowsContainer.showStatRow`、`KingdomWindow.showStatsRows`、`KingdomWindow.showTopPartInformation`、`ArmyWindow.showStatsRows`、`WarWindow.showStatsRows`）。
- 它把这些补丁**发布出来了**，说明"点不动"那条 bug 更可能与我方当年的具体挂法（`StatsWindow.create` Postfix）绑定，而不是所有行补丁都会触发 `[推断]`。
- **但共存时如果玩家报"国家面板的城市列表点不动"**：我方现在**一个原版窗口补丁都没有**（门禁可证），**第一嫌疑应是它的 C18-C22**；建议届时用"只开它 / 只开我们 / 都开"三组对照复现，别先改我方。

### 5.5 屏幕空间与 UX 争用（无 API 冲突，但"看着像冲突"）

| 元素 | 外交大修 | 我方 |
|---|---|---|
| 右侧竖条 | — | `SideBar`：屏幕右缘竖列按钮条（`anchor (1,0.5)`，`UI/SideBar.cs:354-358`） |
| 右侧中部大面板 | — | 城市/王国「侧面板」浮窗：右缘居中，**420×800 / 400×720**，`sortingOrder 10002/10003`，**打开原版城市/王国窗口时自动出现**（`UI/CitySidePanel.cs:26-45`、`UI/KingdomSidePanel.cs:26-45`） |
| **右下角按钮** | **议会快捷按钮**（`CanvasRight` 底角，跟随原版取消按钮滑入；`ParliamentWindow.cs:86-130`） | — |
| 底部神力栏 | **新增 1 个标签页 + 10 个权能按钮**（U1） | — （我方入口在侧栏/王国窗口外的浮窗） |
| 中央 | 议会/选举/国库/设置 4 个独立窗口（`ScrollWindow`，居中，>屏幕时 `KingdomTabWindow.Fit()` **缩放整窗**） | 内阁/事件窗/HUD（左侧 `anchor (0,0.5)`）等 |
| 原版王国窗口 | **左侧页签栏注入 3 个按钮** + 属性栏多行；打开它的子窗口时会把原版窗口**缩放**（`Fit()`） | 我方在那个窗口旁边挂浮窗 |

⇒ **我方浮窗（右缘中段，最高 800px）与它右下角议会按钮、右侧竖条在窄屏/小分辨率下可能重叠** `[推断，需实机截图确认]`；建议共存时把议会快捷按钮与侧栏其中一方挪开，或我方侧面板改为"贴原版窗口右侧"而不是"贴屏幕右缘"。

### 5.6 共存建议（可执行清单）

1. **先定"谁负责地图上的数字"**：它管**政体名/阵营人口**，我方管 **GDP 尾缀** —— 目前**可共存**（C1 串联），只要改名不改成"整行替换"就安全。若它未来升级为整行替换 `getStringForNameplate` 的**返回值**（而不是改 `pName` 入参），我方 `setText` 前缀仍会追加（不冲突），但**词序**会变。
2. **军队标签二选一**（C12/C13）：建议我方加"检测到 `DiplomacyOverhaul` 且 `Military.On` ⇒ 我方地图军队标签让位、只保留我们自己的侧面板信息"，避免"两套军队绘制 + 玩家选项被强制打开"。
3. **`DebugConfig.isOn` 前缀收窄**：我方只在"确实要显示我方标签"时返回 true（当前已按 `ArmyRegistry.MapLabelActive()` 门控），并最好**不覆盖 `ShowWarriorsCityText`**（那是我方用不到、它用得到的开关），以免无形中改变它的阵营名牌。
4. **`getForcedMapMode` 前缀加"不抢"的礼貌**：我方控制力地图开启时仍会短路整个方法（包括其它人的 Postfix）；若要做到"只抢自己那一档"，可改为 **Postfix 语义**（当原版返回 `None` 时再给我方值）—— 但那会破坏我方现有门禁断言，需单独立项。
5. **实机复现清单**（三组对照）：只开它 / 只开我们 / 都开，各看：①名牌文字与底板宽度 ②军队标签 ③联盟模式名牌与人口 ④控制力地图 + 框选军队切换视图 ⑤原版国家面板城市列表可点 ⑥切语言后窗口标题 ⑦右下角按钮与右侧浮窗重叠。

---

## 6. 未核实 / 需实机验证（诚实清单）

| # | 事项 | 为什么没核实 |
|---|---|---|
| 1 | 任何**运行时渲染**结论（底板宽度、名牌重叠、按钮遮挡） | 只读代码，未跑游戏 |
| 2 | Harmony 多补丁的**执行顺序**（我方前缀 vs 它的后缀/前缀） | 取决于两边安装时机（NML 加载顺序 + 我方首帧安装）；我方后装通常排序靠后 `[推断]` |
| 3 | C26（`BehRepairEquipment.execute`）是否真的产生重复记账 | 需读我方 `RefundPostfixActorOnly` 全文 + 实机数值对照；本次只确认了 **两边挂的是同一个方法** |
| 4 | C12 在我方标签被完全遮住时，玩家是否还能从"侧面板/原版军队窗口"看到军队数量 | 需看它 `DrawArmyFlags` 与玩家选项组合下的实际效果 |
| 5 | 它改写 4 条原版世界日志资产后，我方 `EventStreamService` 的**列表排序/图标**是否受影响 | 我方事件流是自建列表，理论上无关；未实机 |
| 6 | `LICENSE` 允许范围（能否参考 `SankeyGraphic` 的自绘网格做法） | 未细读对方 `LICENSE`（本任务范围外，建议你单独确认） |
| 7 | `Perf/Dev/` 的 9 个开发工具行为 | 按指令只一句话带过，未细读 |
| 8 | D 组之外 4 个文件的完整语义（`AllianceView`、`BoxCommand`、`Visuals`、`Armory`） | 只读与冲突面相关的片段，**其余未审**（属别组） |

---

## 7. 附：本报告引用到的文件:行 索引

- 外交大修：`Core/Core.cs:16,25-27,28-53,56-61,65-78`；`Core/Main.cs:11,16-23,26-54`；`Core/Safety.cs:14-24,38-70,112-131`；`Core/Compat.cs:13,33-63,66,78,111,140,165,186,191`；`Core/Clock.cs:9-10,21-43`；`Core/Hooks.cs:10,18,29,56,69,104,118`；`Core/Motives.cs:19,22,33,43,52`；`Core/WorldLogs.cs:9-33,35-66,70-81,84-102`；`Core/Settings.cs:11-29,35-58`。
- 外交大修 UI：`UI/KingdomView.cs:13,73,94,120,139,161,191,220,249,275,293`；`UI/KingdomTabWindow.cs:86-133,150,177,283-295`；`UI/ParliamentWindow.cs:71,86-130,184,801,827`；`UI/ElectionWindow.cs:36,385,597`；`UI/TreasuryWindow.cs:38,116-147,213-247`；`UI/SettingsWindow.cs:21-53,97,107`；`UI/RulerTitles.cs:32,64,82,98,115,133,151,170,188`；`UI/ArmyView.cs:29,54,78`；`UI/SankeyGraphic.cs:9,27-48`；`UI/UiKit.cs:26,165,184,210,219`。
- 外交大修 Powers/Perf：`Powers/Tab.cs:27-79`；`Powers/Powers.cs:21-83,88-118,181-224,349-364`；`Powers/CityActions.cs:9,20`；`Perf/Perf.cs:16-62,63`；`Perf/Opt.cs:14-35`；`Perf/Edges.cs:9-35`；`Perf/EnemySearch.cs:12,26,62,125,137`；`Perf/CityBuildings.cs:54,183,210,221,233,256,266,281,291,302`；`Perf/SimZones.cs:32,76,144,155`；`Perf/VisualThrottle.cs:10,23,33`；`Perf/StatsPool.cs:19,52,59,70`；`Perf/WildBuildings.cs:12,21,28,39`；`Perf/Favorites.cs:21,57,76,96,137`。
- 别组片段：`Diplomacy/AllianceView.cs:12-18,120,140-202,206`；`Military/BoxCommand.cs:202-214`；`Military/Visuals.cs:39,79-108`；`Military/Armory.cs:454,484`；`Diplomacy/PeaceTalks.cs:514,540`。
- 我方：`Core/Patches/PatchNameplateGdp.cs:103,111,127-144`；`Core/NameplateGdp.cs:107,119,142,247,271`；`Core/Patches/PatchControlMapMode.cs:59,69,71,73,75,102`；`Core/Patches/PatchArmyLabel.cs:55,68,78,92`；`Core/Patches/PatchLocalizedTextRefresh.cs:47,54,64-75`；`Core/Patches/PatchFoodPayment.cs:48,55,62,71-76`；`Core/Patches/PatchAnnualEconomy.cs:35`；`Core/Patches/PatchInheritance.cs:60`；`Core/Patches/PatchTaxFlow.cs:46`；`Services/LocalizedTextBridge.cs:53-110`；`UI/SideBar.cs:354-358`；`UI/CitySidePanel.cs:26-45`；`UI/KingdomSidePanel.cs:26-45`；`tools/Test-NoVanillaWindowTouch.ps1`（红线 A/B/C）。

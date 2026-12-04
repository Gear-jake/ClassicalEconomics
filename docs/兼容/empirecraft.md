# 帝盒 EMPIRECRAFT 兼容侦察报告（只读）

> 对象：`D:/Program Files (x86)/Steam/steamapps/common/worldbox/mods/EMPIRECRAFT(帝国盒子)`——993 个 `.cs`，`Scripts/` 下 28 个目录（`GamePatches/` 93 个、`GeneralSystems/` 368 个）。
> 方式：只读源码 + 复用既有 `docs/分析-帝盒EmpireCraft经济系统.md`（2026-10-23）。本文不复述它的接口清单，只做增量与裁决。
> 标注：`[读码]` = 本次在读到的源码里确认；`[推断]` = 由调用关系推出、未实机验证。

## 0. 三条前置事实（决定后面所有裁决）

1. **它的钱不是原版钱**：`long Money` 存在自己的扩展数据里（`GameClassExtensions/KingdomExtension.cs:440`、`CityExtension.cs:108`）；`GetMoney/AddMoney/SubMoney` 是同名**扩展方法**（`KingdomExtension.cs:2050-2071`），不是原版 `Kingdom.getMoney`。两边互不可见。`[读码]`
2. **它的钱没有唯一入口**：`AddMoney/SubMoney` 是 public 扩展方法，谁都能调、没有对手方校验；`TreasurySystem.Record` 只做分类记账，不校验守恒。它靠「`transfer_in/transfer_out` 单独记、内部划转不计收入」（`TreasuryRules.SplitTaxTransfers`、`TreasuryCategory.InternalTransfer`）来**事后**避免重复计收入——这是账本净化，不是过账守恒。`[读码]`
3. **它的年份很轻、月份很重**：税/军饷/市场/人口/债务全按**游戏月**（`TreasurySystem.MonthLength = 5d` 世界秒），年度只做「`Date.getYearsSince >= 1`」的触发判定（`KingdomExtension.IsNeedToSubmitTax:2082`）。我们的是**年度阶段表**（`Core/NewSystems/AnnualStageTable.cs`，Order 60~190）。两套时钟不同源。`[读码]`

---

## 1. 对方功能清单（按系统归类）

### 1.1 经济（最重的一块，约 40 个系统）

| 子系统 | 做什么 | 实现文件 | 生效门 |
|---|---|---|---|
| 国库 + 月度账本 | 城/国两级 `long` 余额；近 12 个月按 30 类目记收入/支出/内部划转；帝国口径合并 | `GeneralSystems/TreasurySystem.cs`(367)、`TreasuryRules.cs`(324)、`Data/TreasuryData.cs` | 恒开（AW 托管对象除外） |
| 税收 | 国级一档税率（帝国 `data.TaxRate` × 政体修正、游牧对折）；分产业税基（商 1.5×、工 1.25×）；税基流失至多七成；腐败抽成入君主私囊 | `SectorTaxRules.cs`、`TaxErosionSystem.cs`、`CorruptionSystem.cs`、`AI/KingdomAI/EmpireCraftKingdomBehCheckTax.cs`、`AI/ActorAI/EmpireCraftActorCheckTax.cs` | 恒开；**征收点整块替换原版行为** |
| 央地分成 | 按政体查表决定上缴比例（封建 25%、幕府藩 30%、行省/羁縻 55%、联邦 35%、单一制 60%…）；「先要地后一般地方」的月度预算统筹 | `TreasurySystem.TaxShares`、`FiscalBudgetPlanner.cs`、`FiscalBudgetRules.cs`、`StateSettlementSystem.cs`(842) | 恒开 |
| 国债 | 向本国各城民间现金借；利率 4% + 3%(无银行) + 正统 + 欠饷，钳 3~12%；付不起滚本金记违约；超 3 倍年收入强制废债 | `StateDebtSystem.cs`、`StateBond.cs`、`StateDebtRules.cs` | 仅无小人模式 |
| 商品市场 | 4 商品（粮/木/石/金属）月度供需定价（0.25~4×）、城际买卖、封锁 | `MarketSystem.cs`、`MarketMap.cs` | 仅无小人模式 |
| 多品级商品/关税 | JSON 驱动的商品表（`CommodityConfig`：tier/era/reserve_era/prospect）、配方、4 种通商政策、关税同盟 | `CommodityMarketSystem.cs`(1384)、`GoodsLedger.cs` | 仅无小人模式（部分） |
| 海上商路 | 港口两两配对、按富庶度产生贸易利得、就地征商业税、交战/封锁断航、锁国不开 | `TradeRouteSystem.cs`、`SilkRoadSystem.cs`、`EconomicCircleSystem.cs` | 仅无小人模式 |
| 人口经济 | 背景人口（阶层×文化×物种×理念）月度结算：劳动力/岗位/产出/口粮/工资所得税 | `CityPopulationSystem.cs`(2990)、`PopulationEconomySystem.cs`(792)、`PopulationEconomyAccounts.cs` | 仅无小人模式 |
| 土地 | 土地份额、地主阶级、无地率、土地买卖现金流 | `LandEconomySystem.cs`(1175) | 仅无小人模式 |
| 产业/企业 | 官营民营归属、民间投资池、公共利润按分成上缴、俸禄军饷工程款回流民间 | `EnterpriseSystem.cs`、`FactorySystem.cs`、`IndustryBuildingSystem.cs` | 仅无小人模式 |
| 折损/积压 | 国库与城库余钱每年折损 | `TreasuryHoardSystem.cs` | 恒开 |
| 资本主义萌芽/立宪 | 商人户数、航运次数、文化年数 → 萌芽 → 君主立宪（与制度、科技耦合） | `ConstitutionalEconomySystem.cs`、`ConstitutionalSuccessionSystem.cs` | 部分恒开 |
| 贡赋/赔款 | 朝贡、羁縻岁赐、战争赔款、岁币报价 | `ResourceTributeSystem.cs`、`JimiTributeSystem.cs`、`WarReparationsSystem.cs`、`TributaryRelations.cs` | 恒开 |
| 旗饷 | 八旗兵额 × 每人 0.02，上限国库 15% | `BannerSystem.cs`、`BannerRules.cs` | 恒开 |

### 1.2 军事

| 子系统 | 做什么 | 实现文件 | 生效门 |
|---|---|---|---|
| 军团（HOI4 式） | 兵额只是数字；军饷按月按兵种加权、欠饷压组织度、兵额按「养得起」封顶、战时逐月征满 | `Warfare/CorpsSystem.cs`、`CorpsArmSystem.cs`、`CorpsVeterancy.cs`、`CorpsCommandSystem.cs` | **无小人 + 占领模式** |
| 战线推进 | 逐格推进、包围、登陆、城墙、天气、地形、补给 | `Warfare/FrontSystem*.cs`(5)、`EncirclementSystem.cs`、`SeaLanding.cs`、`LogisticsSystem.cs`、`WarWeather.cs`、`WarReach.cs` | 同上 |
| 征召/编成 | 从军镇按兵额折合军团（`LegionsPerCorps=8`）、退伍还人口 | `MusterSystem.cs`、`FormationSystem.cs`、`PalaceArmySystem.cs`、`WarReadinessSystem.cs` | 同上 |
| 海军 | 战船资产、海军规则、海峡可达 | `NavySystem.cs`、`AosongNavyRules.cs`、`StraitReach.cs`、`GameLibrary/EmpireCraftWarshipLibrary.cs` | 同上 |
| 治安军费 | 城内守兵兵额与军费（实体兵，不出征） | `CityStabilitySystem.cs`、`CityStabilityRules.cs` | 恒开 |

### 1.3 宗教

| 子系统 | 实现文件 |
|---|---|
| 教廷（加冕/叙任权/绝罚/十字军/修会/教宗国/教宗选举） | `PapacySystem.cs` + `.Actions/.Caliphate/.Conflict/.Crusade/.Events/.Orders/.PapalState`、`PapalElection.cs`、`PopeLegitimacy.cs`、`Data/PapacyData.cs` |
| 信仰本体/传播/分裂/改宗/张力/迫害/编年 | `ReligionFaith.cs`、`ReligionSphere.cs`、`ReligionSchismSystem.cs`、`ReligionConversionSystem.cs`、`ReligiousTension.cs`、`ReligiousPersecution.cs`、`ReligionChronicle.cs`、`SchismSystem.cs` |
| 本地信仰/哈里发 | `NativeFaithSystem.cs`、`CaliphateFaith.cs` |
| 什一税 | 走 `TreasuryCategory.Tithe` 入教廷账 |

### 1.4 外交

`DiplomacyWindow.cs`、`DiplomacyActions.cs`、`DiplomacyLedger.cs`、`GreatPowerDiplomacy.cs`、`RealmDiplomacySystem.cs`、`WarGoalSystem.cs`/`WarObjective.cs`/`WarCatalog.cs`、`HolyRomanSystem.*`（11 分册：选帝/议会/封建/改革/联盟）、`ModAllianceService.cs`、`FrontierRelations.cs`、`SmallStateSubmissionSystem.cs`。法理索取与宣战优先级：`DeJureAgenda.cs`、`ClaimAgendaSystem.cs`、`ClaimRules.cs` + 根目录 `ClaimRules.json`。

### 1.5 UI

| 子系统 | 实现文件 |
|---|---|
| **整块接管原版国家窗口的 stats 行**（前缀 `return false`，只对 AW 托管对象放行） | `GamePatches/KingdomWindowPatch.cs:87-202` |
| 往原版国家窗口注入 `regime`/`technology` 等 tab，并 `Destroy` 原版 `space (1)` 占位 | `KingdomWindowPatch.cs:52-86` |
| 原版城市窗口加 20+ 行（财政/稳定/人口/就业/产出/存款/缺货/商路…） | `GamePatches/CityWindowPatch.cs:57-246` |
| 自建窗口 64 个（帝国/朝廷/内阁/政体/科技/市场/制度/外交/氏族/宗教/战争/世界地图…） | `UI/Windows/*.cs`、`UI/Components/*.cs`(54) |
| 地图：平滑国界、法理/财富/市场/矿物/宗教/理念/天下图层、简化铭牌 | `GeneralSystems/SmoothBorders*.cs`(4)、`Layer/*Map.cs`、`GameLibrary/EmpireCraftNamePlateLibrary.cs` |

### 1.6 单位

`AI/ActorAI/*`（14 个：纳税/选城/恋爱/称帝/法理/派系/官职/兵役…，经 `GameAIMain.ActorAIs` 换掉原版 action）、`GameLibrary/EmpireCraftActorAssetLibrary.cs`（easternHuman 十套朝代服饰克隆）、`DormantActorAI.cs`（无小人模式下官员闲居）、`EmpireCraftActorTraitLibrary.cs`。

### 1.7 建筑

`GameLibrary/EmpireCraftBuildingLibrary.cs`、`IndustryBuildingSystem.cs`（矿场/伐木场五级 + 升级链重接）、`CityConstructionSystem.cs`、`CityZoningSystem.cs`、`FarmlandSystem.cs`、`AnimalHusbandrySystem.cs`、`CityPlanWorks.cs`；纯净地图下的镇村：`RuralSettlementSystem.cs`、`LivelihoodSystem.cs`、`FactorySystem.cs`、`WorldMap/ScenarioFillerRules.cs`。

### 1.8 科技

`TechnologySystem.cs`（≈1900 行：文化科技点 = 城数 + 人口 + 图书馆 + 寺庙 + 大学 + 工厂 + 著书 + 战争实践；扩散降费；`gold_per_point=3` 从国库扣研究经费；军队换装每城每年 8 人、国库每人补贴 60）、`TechWindow.cs`、`Data/CultureTechState.cs`、`TechnologyContentRules/StateRules.cs`。世界法则 `empirecraft_law_tech_tree` **默认开**（`EmpireCraftWorldLawLibrary.cs:176-182`）。

### 1.9 事件

`Regimes/TemporaryFactions/Claims/*.cs`（**87 个中文诉求文件**：颁金玺诏书/削藩/盐铁专营/土地改革/开科取士…，每个带成本、冷却、生效期）、`TemporaryFaction.cs`、`ClaimPolicySystem.cs`、`WorldLog/HistoryRecordSystem/ReignRecordSystem`、`WorldMap/ScenarioEventSystem.cs`、`CourtSystem`（朝堂博弈）。

### 1.10 制度/政体/爵位（九类之外但与我们正面撞）

| 子系统 | 实现文件 |
|---|---|
| 政体（数十种，JSON 配置） | `Regimes/RegimeSystem.cs`、`Regimes/Configs/*/SystemConfig.json`、`ConstitutionTemplates.json` |
| 宪法/议会/元老院/政党 | `ConstitutionSystem.cs`、`ConstitutionalSuccessionSystem.cs`、`ParliamentSystem*.cs`、`SenateSystem.cs`、`PartySystem.cs` |
| 官制/爵位 | `Regimes/OfficeSystem.cs`、`Enums/PeeragesLevel.cs`（7 级）、`Layer/PeerageSuccessionRules.cs`、`WesternPeerageRules.cs` |
| 法理/帝国 | `Layer/Empire.cs`、`EmpireData.cs`(447)、`EmpireManager.cs`、`CoreEmpireTitle.cs`、`KingdomTitle.cs`、`DeJureMap.cs`、`DeJureShareSystem.cs`、`KingdomTtitleManager.cs` |
| 制度（Institution） | `InstitutionSystem.cs` + `.Realm/.Diagnostics`、`InstitutionDefinitionRegistry.cs`、`InstitutionRealm.cs` |

---

## 2. 与我方的重叠点（逐条）

> 「重叠层」按 数据 / 结算 / UI / 生成 / 事件 五层标注。

| # | 对方做什么 | 我们做什么 | 重叠层 |
|---|---|---|---|
| O1 | 城/国两级 `long` 国库 + 12 个月 30 类目账本 + 帝国合并口径（`TreasurySystem/Rules/Data`） | `rb_king_treasury` + 城市 `gold`，`LedgerTransfer.Transfer/Move` 唯一过账口，两腿差值计量 + 装不下退回（`Core/Treasury/LedgerTransfer.cs:206-212`） | 数据 + 结算 |
| O2 | 国级单档税率 + 产业倍率 + 税基流失 + 腐败抽成；**替换** `BehActorGiveTax` 行为（`GameAIMain.cs:130-163`） | 逐城 4 阶层税率滑条，落点 `PatchTaxFlow`（挂在被替换掉的那个 action 上） | 结算 + 数据 + UI |
| O3 | 央地分成比例表 + 月度预算统筹（`TaxShares`、`FiscalBudgetPlanner`） | `AnnualDispatcher` 的年度税负/拨款 | 结算 |
| O4 | 国债：民间现金借款、浮动利率、违约、强制废债（`StateDebtSystem`） | `Core/Finance/CityBond`（年度阶段 70）、`Cabinet/NationDebt` | 数据 + 结算 |
| O5 | 两套市场：`MarketSystem`（4 商品月结）+ `CommodityMarketSystem`（JSON 多品级、关税、通商政策） | `Core/Market/PriceLevel`（年度阶段 80）、`NationalMarket/LocalMarket`、`Specialty*` | 数据 + 结算 |
| O6 | 海路商队配对月结（`TradeRouteSystem`）+ 丝路 + 经济圈 | `Trade.SeaTrade`（阶段 60）、`Military.Caravan`（阶段 150，**虚拟商队**，`UI/CaravanRouteOverlay` 画路线） | 结算 + 生成 + UI |
| O7 | 人口/阶层/土地三件套（`SocialClass` 12 类、每城 `PopGroup`、地主与无地率） | `Estates`（4 阶层）、`Unrest.PopulationEngine`、`LaborEngine` | 数据 |
| O8 | 军团军饷按月、欠饷压组织度、兵额按养得起封顶（`CorpsSystem.PayUpkeep`；`CityStabilitySystem` 守兵军费） | `SpendingEngine` 军费、`Military/AirmyRegistry`（只管编制不管钱）、`BoatLootSweep` | 结算 |
| O9 | 文化科技点 → 时代 → 装备材质/枪械/高级建筑门禁；军队换装国库补贴（`TechnologySystem`） | 科技线 v0.3（三序列×四阶）已于 **2026-12-04 整体删除** | 数据 + 结算 |
| O10 | 政体/宪法/政策的**金钱效果**（税率、军费比例、摊派、专营、盐铁） | `LawEngine`/`PolicyEngine`/`Cabinet/*` 的金钱效果、`NationMonopoly` | 结算 |
| O11 | 平滑国界：逐像素二级 B 样条 + 噪声，前缀截断 `ZoneCalculator.applyMetaColorsToZone`，含战线朱红/占领纹/水位/高亮 | `Core/Map/CityBorderMap` + `SmoothBorderMapInstaller`（2026-11-21 拍板重写，SB 式战线推进走 `visualSource`） | UI（绘制） |
| O12 | 自建铭牌体系：`EmpireCraftNamePlateLibrary.prepare(...)` 接管 `NameplateText`，帝国/法理/理念/文化/匿名等十余种铭牌 | `Core/Map/Hoi4Labels`（弧形逐字、宽度由领土跨度反推、逐格境内验收） | UI（绘制） |
| O13 | 接管原版国家窗口 stats 行（`return false`）+ 注入 tab；原版城市窗口加 20+ 行 | `KingdomWindowIntegration` 已 **TOTAL_OFF**，改走自家 HUD + 独立浮窗（`UI/CabinetV6Window`、`UI/CitySidePanel`） | UI |
| O14 | 自带第三方隔离层：`Compatibility/AncientWarfareCompatibility` + 三个 `AncientWarfare*` 补丁档（按 `XiaizationService.GetLevel` 让位） | `Core/Compat/CompatMode` + `ExternalMods` + `DibaAdapter`（`Active` 只认帝盒） | 事件（调度） |

---

## 3. 裁决（每处一条，附依据）

判据四维：**数据模型完备度 / 守恒性 / 可扩展性 / 玩家可见表现 / 代码完整度**（有无死代码、降级路径）。

### O1 国库与账本 → **让渡**

- 依据①数据完备：它有 30 类 `TreasuryCategory`（含军费/战争/欠饷/国债利息/什一税/帝国摊派/流通券），我们只有 `FlowKind` 若干；`TreasuryReport` 直接产出 `military/research/construction/corruption/war/debt_repayment/essential_expense/stable_income/operating_balance` —— 面板要什么它有什么。
- 依据②守恒：**它是弱项**（`AddMoney` 无对手方），但**我们补不了**：它的钱在自己的 `long` 里，我们的 `LedgerTransfer` 只管 `rb_*`/`gold`/`actor.money` 三层。两套并行 = 玩家看到两个国库。
- 依据③可扩展：加 `TreasuryCategory` 要改它源码，加 `FlowKind` 只改自己——这一项我方略优，但换不回双账本。
- 依据④可见表现：它已在原版城/国窗口写满 `fiscal_*` 行（`CityWindowPatch.cs:57-75`）。
- 结论：**存储与月度账本让渡**；我们只保留 `AnnualDispatcher` 的**年度只读对账**（读 `TreasurySystem.Report`，不写钱），作为门禁断言的数据源。这与 `CompatMode` 现状（`NationEngine` 短路、内阁读 `GetTreasuryBalance`）一致，不需改方向。

### O2 税率与征收 → **让渡**（滑条降级为只读/建议值）

- **硬事实**：`GameAIMain.CityAIs/ActorAIs/KingdomAIs` 会按 `OriginalBeh` 从 `AssetManager.tasks_*` 里**删掉原 action** 再插自己的（`AI/GameAIMain.cs:19-42`）。`EmpireCraftActorCheckTax.OriginalBeh => typeof(BehActorGiveTax)`。⇒ 我们 `PatchTaxFlow` 打在 `BehActorGiveTax.execute` 上，**帝盒在场时根本不会被调用**（静默失效，不是报错）。`[读码]`
- 这不是"谁更好"：它的税已与政体（`RegimeType`）、制度（`InstitutionFeatures`）、腐败、央地分成、游牧折扣全链耦合（`KingdomExtension.GetTaxRate:2115-2130`、`TaxShares`）。硬插就是第二套税。
- **代价先说清**：`3653ac1a` 拍板的「逐城 4 阶层税率滑条」在帝盒在场时**无法落地**。
- 推荐降级：滑条改成**只读展示 + 政策建议**（写进 `PolicyKind` 叙事层，不写钱），UI 标注"税率由帝盒政体决定"。若坚持可写，就得夺舍 `Empire.data.TaxRate` + `GetTaxRate`，风险 H，不建议。

### O3 央地分成与预算统筹 → **让渡**

- `TaxShares` 是一张按政体查表的矩阵（封建 25 / 幕府藩 30 / 行省·羁縻 55 / 联邦 35 / 单一制 60），`FiscalBudgetPlanner` 还做「先要地后一般地方」的月度限额拨付并按上月真实需求算比例——我们没有等价物。
- 我方对应物只是年度阶段的笼统税负。**让渡**，把它的 `NormalRatio` 作为"财政紧张"信号读给信任度/稳定度引擎（只读）。

### O4 国债/公债 → **让渡**

- `StateDebtSystem` 有完整闭环：借款上限（年收入 2 倍）、浮动利率（4% + 无银行 3% + 正统 + 欠饷，钳 3~12%）、付息失败滚本金记违约、超 3 倍收入强制废债、债权城被毁作废、影响正统。
- 我们的 `CityBond`（年度阶段 70）没有违约/废债/利率浮动，`NationDebt` 更薄。**让渡**，`CityBond` 阶段进 `SkipInCompat`。
- 注意门是**无小人模式**：关掉它整段不跑（`Active => AbstractPopulationEnabled`）。→ 门关时必须回落（见 §5 开关矩阵）。

### O5 物价与市场 → **让渡**

- `CommodityMarketSystem` 是 JSON 驱动（`CommodityConfig{id,tier,price,resources,biomes,craft_cultures,needs,per_soldier,era,reserve,reserve_era,prospect}`），加商品不改代码；我们 `PriceLevel` 是一张年度表 + 硬编码特产。可扩展性它明显强。
- **但要记它的缺陷**（决定我们要不要完全依赖）：`MarketSystem`（4 商品）与 `CommodityMarketSystem`（多品级）是**两套并行市场**，同一个月各结各的，口径重叠但不相通。⇒ 我们只读 `CommodityMarketSystem`，不读 `MarketSystem`。

### O6 城际/海上贸易 + 商队 → **共存**（我们只留"可视化 + 事件"）

- `TradeRouteSystem` 是"配对 + 月度利得 + 就地征税"，看不见；我们的 `CaravanEngine` 是"年度撮合 + 虚拟商队 + `CaravanRouteOverlay` 画路线"——**玩家能看见货在走**，这是它没有的表现层。
- 结算腿让渡：商队成交必须走它的 `Kingdom.AddMoney(int, TreasuryCategory)` / `SubMoney`（`KingdomExtension.cs:2056-2071`），不能走 `LedgerTransfer` 的 `rb_*` 腿，否则两套钱。
- 保留 `SeaTrade`(60) 与 `Caravan`(150) 的**调度与画线**，把金额写入改成帝盒口径（一处改动，落在 `LedgerTransfer` 的 `Kingdom` 腿适配）。

### O7 人口/阶层/土地 → **让渡**（数据源）

- 它的阶层是**实数据**（`CityPopulationData.groups`：每城一组 `PopGroup{social_class,size,named}`），我们的是标签（`EstateClassifier` 按财富分桶）。
- `LandEconomySystem` 我们没有对应，且它把「地租 → 地主 → 商业税」接成了现金流。
- **口径警告**：它的数字是"背景人口 + 实体单位"混合，我们是"仅实体"。两者不能相减。面板必须分别标注（既有文档已定，本次复核成立）。

### O8 军饷/军费 → **让渡**

- `CorpsSystem.PayUpkeep` 是完整闭环：按兵种加权月饷 → 欠饷 → 不补员不新编 → 不敢开战 → 组织度回不满；兵额按 `PeaceBudgetShare` 反推封顶（"量入为出养兵"）。
- 我们只有 `SpendingEngine` 的支出条目，`AirmyRegistry` 明确不管钱（`ad3ad6cc`）。**让渡**。
- 门：`CorpsSystem.Enabled = 无小人 && 占领模式`（默认都开，`EmpireCraftWorldLawLibrary.cs:131-137,202-208`）。门关掉时它回原版军队，我们的军费条目可重新生效。

### O9 科技与换装 → **共存**（且不建议恢复我们的科技线）

- 我们的科技线已整体删除，本项无冲突。它的 `TechnologySystem` 填了这个洞，且带**军队换装**（`modernize_per_city=8/年`、`modernize_subsidy=60`/人），正是记忆里"可搬技术"那条。
- 若将来恢复我们 v0.3 的「三序列×四阶节点树」，它与它的「文化科技点 + 时代轴 + 扩散」是**同一位面的两套进度条**，必须二选一。建议不恢复，改为读它的时代值做叙事分叉。

### O10 政体/宪法/政策的金钱效果 → **让渡**（叙事保留）

- 与 2026-10-22 用户口径一致（"他们干涉了我们相似的部分则禁用"），也与既有裁定的结果一致。
- 唯一残余：我们的「皇店/国债」已按 `3653ac1a` 定为**移除**（收益进 W2 玩家拿不到），本报告不推翻。

### O11 平滑国界 → **让渡**（我们的 installer 停装）

- 技术层面抢不过：它前缀截断 `ZoneCalculator.applyMetaColorsToZone`（`SmoothBorders.cs` 类注释第 24-26 行明写"ZoneCalculator.applyMetaColorsToZone 的前缀调用(PureMapPatch)：画好这块地的每个像素后跳过原版"），逐像素 B 样条 + 噪声 + 占领纹 + 战线朱红 + 水位 + 高亮提亮，一整套。
- **风险极高且双向**：两个前缀都 `return false`，谁先答由 Harmony 注册顺序决定。它的 `Compatibility/README.md:72-75` 已记录同类事故："AW 的晚注册 `Zones.getCurrentMapBorderMode` 前缀不认帝盒的自定义模式，会把它们顶成 `None`，原版铭牌管理器随即改选城市名"。**同一个坑会原样落在我们头上**。
- 结论：帝盒在场 ⇒ `SmoothBorderMapInstaller` 不装；`Zones.getCurrentMapBorderMode` 我们不碰。

### O12 地图铭牌 → **夺舍**（唯一一处我方明显更强；建议一期先按让渡处理）

- **我方强在哪**：宽度由领地点集跨度反推（`halfText = span*0.40`，总宽钳 0.92×span）、弧形逐字、按真实字形前进量定字号、逐字逐格验收是否在本国陆地内、位置与字号同源。
- **对方弱在哪**：它是"层级挑选 + 简化"路线，自己 README 承认要 `empirecraft_law_simplify_nameplates` 简化、要 `AncientWarfareNameplates` 去"恢复被顶掉的选择"，但**没有任何境内/重叠验收**；玩家在大国上会看到名压邻国。
- **可行性**：`EmpireCraftNamePlateLibrary.prepare(NameplateText, NameplateAsset, NanoObject, float, NameplateRenderingType, bool, NanoObject)`（`:2040`）是每块铭牌入口；`showTextKingdom`(`:1666`) / `showTextKingdomNoBack`(`:1756`) / `showTextEmpire`(`:2260`) 是国名分支。**只拦这三个国名分支，保留它的城市/理念/文化铭牌**——爆炸半径最小。
- **风险 H**：它的 `Compatibility/README.md:16-17` 明确禁止给**它的 Harmony 前缀/后缀**再打补丁（Mono 可能发不出嵌套包装，整个模组加载失败）。所以只能 patch 它的**普通静态方法**（属灰区），并且必须做「拦到就 `return false`、拦不到就放行」的降级。
- **替代方案（更稳，推荐先做）**：不改它，只把 `Hoi4Labels` 在帝盒在场时**关掉**，等同让渡。夺舍留二期，且必须先写运行期断言（"帝盒的国名铭牌确实没画"），否则会变成静默双画。

### O13 原版面板与入口 → **共存**

- 它把原版国家窗口 stats 行整块接管（`KingdomWindowPatch.showStatsRows` 结尾 `return false`，`:202`）并注入 tab；我们的 `KingdomWindowIntegration` 已 `TOTAL_OFF`（历史原因：入口按钮挡城市列表点击），改走自家 HUD + 独立浮窗——**天然不撞**。
- 要守的纪律：**不要再往原版国家/城市窗口注入行或按钮**（它的前缀会整块截断，也可能 `Destroy` 掉我们挂的节点）。我们的浮窗走自己的 canvas，互不影响。
- 城市窗口不同：它只加行（`CityWindowPatch.cs:57-246` 未见 `return false`），我们若也要加行需先复核实机顺序 `[未验证]`。

### O14 兼容探测 → **共存**

- 它有一套成熟的第三方隔离模式（`AncientWarfareCompatibility.Owns/OwnsObject/BlocksEmpireFormation` 三个守卫，各入口先问一句），我们有 `CompatMode.Active`（只认帝盒）+ `ExternalMods` 能力门面。
- **建议对齐它的形态**：把 `CompatMode.Active` 从"全局总闸"细化成 `Owns(kingdom)` 级的**逐对象守卫**。现在的做法（`AnnualPipeline.SkipInCompat` 停 8 个年度阶段）粒度太粗：帝盒很多系统有门（无小人/占领模式），门关掉时那些阶段本可以继续跑。这是本报告最值得改的一处架构。

### 裁决汇总

| 裁决 | 数量 | 条目 |
|---|---|---|
| **让渡** | 9 | O1 O2 O3 O4 O5 O7 O8 O10 O11 |
| **共存** | 4 | O6 O9 O13 O14 |
| **夺舍** | 1 | O12（建议二期；一期先按让渡处理） |

---

## 4. 具体接入点

风险等级：**L** = 只读无副作用；**M** = 调用会改状态或依赖它的内部时序；**H** = 抢方法返回值 / 改它的 AI 表 / 动存档。

### 4.1 读它的数据（我们 → 帝盒）

| 用途 | 类型全名 / 签名 | 取法 | 风险 |
|---|---|---|---|
| 王国国库余额 | `EmpireCraft.Scripts.GameClassExtensions.KingdomExtension.GetTreasuryBalance(this Kingdom) : long`（`KingdomExtension.cs:2055`） | 反射静态调用（参数是我们手上的 `Kingdom`） | L |
| 城市国库余额 | `CityExtension.GetTreasuryBalance(this City) : long`（`CityExtension.cs:2216`） | 同上 | L |
| 财政报表 | `EmpireCraft.Scripts.GeneralSystems.TreasurySystem.Report(Kingdom)` / `(City)` → `TreasuryReport` | 反射；字段 `income/expense/transfer_in/transfer_out/military/war/operating_balance/...` | L |
| 帝国合并口径 | `TreasurySystem.Consolidated(Kingdom authority)` | 反射 | L |
| 扩展数据入口 | `KingdomExtension.GetOrCreate(this Kingdom, bool isSave)`（`:3348`）、`CityExtension.GetOrCreate(this City, bool isSave)`（`:2363`） | **反射 Invoke 必须传两个实参**（可选参数只在编译期生效）；`isSave=true` 只查不建、查不到返回 `null` | L |
| 帝国对象 | `EmpireCraft.Scripts.Layer.Empire : MetaObject<EmpireData>`（`Layer/Empire.cs:26`）；`data.TaxRate`、`data.MilitaryExpenditureRate`、`kingdoms_list`、`CoreKingdom` | `kingdom.GetEmpire()` → `empire.data` | L |
| 人口/阶层 | `CityPopulationSystem.Get(City) : CityPopulationData`（`:468`）；`data.groups : List<PopGroup>`；`PopGroup.social_class/size/named` | 反射；**必须先判 `AbstractPopulationEnabled`**，否则数据只是实体镜像 | L |
| 城富庶度 | `CityConstructionSystem.Wealth(City)` / `WealthBreakdown(City)`（`CityConstructionSystem.cs:79`） | 反射；纯函数无缓存，别每帧调 | L |
| 政体 | `KingdomExtension.GetRegime(this Kingdom) : Regime`、`Regime.type : RegimeType`、`RegimeManager.GetTemplate(RegimeType)` | 反射；`RegimeType` 是 enum，用 `Enum.GetNames` 兜底字符串比较更稳 | L |
| 军团 | `CorpsSystem.Of(Kingdom) : List<CorpsData>`、`CorpsSystem.Enabled` | 反射 | L |

### 4.2 写进它的账（我们 → 帝盒，商队/事件用）

| 用途 | 签名 | 说明 | 风险 |
|---|---|---|---|
| 入账 | `KingdomExtension.AddMoney(this Kingdom, int money, TreasuryCategory category)`（`:2058`） | **会被 `TreasurySystem.Record` 记进月度桶**，不能直接改 `Money` 字段（否则账本与余额脱钩） | M |
| 出账 | `KingdomExtension.SubMoney(this Kingdom, int money, TreasuryCategory category)`（`:2065`） | 同上；会触发 `FiscalDiagnostics.LargeDrain` | M |
| 可用余额 | `TreasurySystem.DiscretionaryBalance(City)` / `StateSettlementSystem.DiscretionaryFunds(Kingdom)` | 付款前先问这一句，别直接 `SubMoney`（会把安全储备花光） | L |

### 4.3 Harmony 目标建议

| 目标 | 方式 | 谁用 | 风险 |
|---|---|---|---|
| `EmpireCraft.Scripts.GeneralSystems.TreasurySystem.Record(Kingdom, long, TreasuryCategory)` | Postfix，**只观察不阻断**——能拿到全国每一笔钱的分类流水，做年度审计与事件触发源 | 我方（新增） | L（postfix 不抢返回值；但每个付款点都调，**必须零分配 + 早退**） |
| `EmpireCraftNamePlateLibrary.showTextKingdom/showTextKingdomNoBack/showTextEmpire` | Prefix `return false`（夺舍铭牌，二期） | 我方 | **H**（见 O12，必须配运行期断言） |
| `ZoneCalculator.applyMetaColorsToZone(...)` | **不要碰**（帝盒已前缀截断，再抢就是顺序赌博） | — | H |
| `Zones.getCurrentMapBorderMode(bool)` | **不要碰**（同上；且我们 `PatchControlMapMode` 在场时本来就让位） | — | H |
| `KingdomWindow.showStatsRows` | **不要碰**（帝盒整块接管并 `return false`） | — | H |
| `BehActorGiveTax.execute` | **不要再挂东西**（帝盒把这个 action 从表里删了，挂了永不执行） | — | 死目标 |
| `Actor.addMoney(int)` | 帝盒已有 Pre+Post；我们若要读个人现金流，加 Postfix 即可，不要 Prefix 改值 | 我方 | M |

### 4.4 需要的反射/事件

- **反射**：`AppDomain.CurrentDomain.GetAssemblies()` 扫 `EmpireCraft` 程序集 → `asm.GetType("全名")` → `MethodInfo.Invoke`。不能引用它的程序集（NML 现场编译，程序集名带中文）。`CompatMode` 里已有实现，直接复用。
- **事件**：帝盒没有对外事件总线（`EventRecorder` 是它内部历史记录，不是钩子）。唯一稳定的"事件"是 ①`TreasurySystem.Record` 的每次记账；②`TreasuryData.periods` **新桶出现** = 新的游戏月边界（`MonthLength = 5d` 世界秒）。**后者是我们最干净的月度/年度同步锚点**，比 `Date.getYearsSince` 稳（它自己的年度判定也依赖这个桶）。
- **不要用**：`ModClass.modConfig` 之类静态配置对象（版本间字段会增删，且是 NML 配置不是 API）。

---

## 5. 特殊玩法与经济数据对接

帝盒**没有 3D / Worldfall 那类表现层玩法**。它的"特殊玩法"是四种**模式**，每一种都直接改写经济数据的产生方式，所以单列：

### 5.1 无小人模式（`empirecraft_law_no_commoners`，默认**开**）

- 谓词：`CityPopulationSystem.AbstractPopulationEnabled => law?.isEnabled() == true`（`CityPopulationSystem.cs:423-424`）。
- **它是帝盒经济的总开关**：市场、企业、土地、国债、军团、人口经济全部 `Active => AbstractPopulationEnabled`；关掉后这些系统**整段不跑**，只剩国库/税收/腐败/稳定/贡赋。
- 对接：所有"读帝盒人口/市场/债务"的地方**必须先判这个谓词**；为假时回落到我们自己的阶段（不能显示 0）。这是 §3-O4/O5/O7 的回落条件。

### 5.2 占领模式（`empirecraft_law_switch_occupy_mode`，默认**开**）

- 军团与战线的前置（`CorpsSystem.Enabled = AbstractPopulationEnabled && occupy_mode`，`CorpsSystem.cs:31-32`）。
- 对接：军饷/军团数据只在"两开"时可读；任一门关掉 ⇒ 帝盒回原版军队 ⇒ `SpendingEngine` 军费条目可恢复（不要无条件 skip）。

### 5.3 纯净地图（`ModClass.PURE_MAP_MODE`，模组设置，下次启动生效）

- 它**强制**打开无小人 + 占领模式、关掉军团统领实体与社交（`PureMapMode.cs:21-24`），并清掉全图植物、不画人物/建筑。
- 经济影响：木头改由伐木场按产能直出（`IndustryBuildingSystem.HarvestTrees`）、粮食按种植位折算（`FarmlandSystem`）、出产落到城外镇村（`LivelihoodSystem`，村 1/镇 3 折半座矿场）。
- 对接：纯净地图下**没有实体小人**，所有"遍历 `units_only_alive`"的统计会全空（`DataCollector`、`RichListWindow`）。必须切到它的 `CityPopulationData.groups` 口径，否则面板显示 0 人 0 财富。**这是最容易出可见事故的一处**。

### 5.4 世界地图剧本（`GeneralSystems/WorldMap/*`，26 文件）

- `WorldMapScenario`/`WorldMapGenerator`/`WorldMapImporter`/`WorldMapData` 可从剧本数据一次性生成整块大陆（含行政区、多京、殖民地、兵力、名人）；`ScenarioEventSystem` 每年跑剧情事件；`ScenarioEditing/ScenarioBrush` 提供编辑器。
- 对接点：`WorldMapScenario.TickAfterLoad()` 在**加载界面期间**跑（`EmpireCraftStrategicScheduler.Tick` 里第一件事，暂停也照做）。⇒ 我们要读世界状态做初始化必须排在它之后（我们的首帧初始化天然在其后，但**首年结算**要确认城表已就绪）。`[推断]`

### 5.5 一句话给实现的人

> 帝盒的经济不是"一个系统"，是"一个模式下的整套模拟"。对接的正确姿势是**先问三个谓词**（`AbstractPopulationEnabled` / `CorpsSystem.Enabled` / `PURE_MAP_MODE`），再决定读它还是读自己；而不是加载时判一次 `Active` 就整块让位。

---

## 6. 实施顺序建议

| 步 | 做什么 | 为什么排这 | 风险 |
|---|---|---|---|
| 1 | **细化 `CompatMode.Active`**：从"帝盒在场 = 全局让位"改成"逐对象/逐谓词守卫"（对齐它 `AncientWarfareCompatibility.Owns` 的形态） | 不改这个，后面 5 步全白做：现在连"帝盒在但无小人模式关了"都处理不了 | M（要同步改 `Test-CompatMode.ps1` 的白名单断言） |
| 2 | **铭牌防双画**：帝盒在场先关 `Hoi4Labels`（让渡），并加一条"帝盒国名铭牌确实在画"的断言 | 玩家第一眼能看到的事故（两套国名叠字），修法最便宜 | L |
| 3 | **平滑国界 installer 停装** + 不碰 `applyMetaColorsToZone`/`getCurrentMapBorderMode` | 唯一会**整片地图画不出来**的风险，它的 README 已记录同类事故 | L |
| 4 | **商队结算改走帝盒口径**（`AddMoney/SubMoney(TreasuryCategory)`），保留画线与年度调度 | 唯一还在"自己造钱"的活口；不改就是两套钱 | M |
| 5 | **加 `TreasurySystem.Record` Postfix 观察者**，作为年度审计与事件触发源 | 有了它，信任度/稳定度/事件层才有真实数据可用，且不需碰它的写入 | L（要零分配） |
| 6 | **滑条降级只读 + 标注来源**；`CityBond`/`PriceLevel`/军费条目按谓词条件 skip | 收尾，把"看似能用实则失效"的 UI 收干净 | L |
| 7 | （可选二期）**铭牌夺舍**：拦三个国名分支 | 收益最高但风险 H，必须在能跑的基线之后 | H |

---

## 7. 待验证（不要把下面的当已证）

1. `CityWindow.showStatsRows` 帝盒的前缀**是否也 `return false`**（`CityWindowPatch.cs:38` 注册了，本次只读到 `:246`，未见结尾）——决定我们能否往城市窗口加行。`[未验证]`
2. `EmpireCraftNamePlateLibrary.prepare` 与三个 `showTextKingdom*` 的实际调用链（`prepare` 是否在其之前、是否缓存）——夺舍方案的前提。`[未验证]`
3. 帝盒与我们 `showStatsRows/OnEnable` 在同一次 `OnEnable` 里的先后（它 `Destroy("space (1)")` 会不会打掉将来注入的节点）。`[未验证]`
4. 我方 `AnnualDispatcher` 与帝盒月度桶的实际相位差（会不会"我们结算时它本月桶还没写"）。`[未验证]`
5. 帝盒 `DataManager` 存档 envelope 与我们写进原版 `data` 的 `rb_*` 键是否真互不干扰（同一次 `SaveManager` 序列化里两套写入）。`[未验证]`

---

## 附：本次引用的关键位置（按文件）

| 事实 | 位置 |
|---|---|
| 王国金库是自建 `long`，`Money` 在扩展数据里 | `Scripts/GameClassExtensions/KingdomExtension.cs:440`、`:2050-2071` |
| 城市金库同理 | `Scripts/GameClassExtensions/CityExtension.cs:108`、`:2213-2338` |
| 30 类目账本 + 内部划转不计收入 | `Scripts/GeneralSystems/TreasuryRules.cs`（`TreasuryCategory`、`SplitTaxTransfers`、`AttributeTaxTransfer`） |
| 央地分成查表 | `Scripts/GeneralSystems/TreasurySystem.cs`（`TaxShares`，含 `FiefCentralPercent=25` / `HanCentralPercent=30`） |
| 月度预算统筹 | `Scripts/GeneralSystems/FiscalBudgetPlanner.cs`、`FiscalBudgetRules.cs` |
| 行为表整块替换（删原 action 插自己的） | `Scripts/AI/GameAIMain.cs:19-42` |
| 纳税行为被换掉 | `Scripts/AI/ActorAI/EmpireCraftActorCheckTax.cs:14` |
| 原版国家窗口 stats 行被整块接管 | `Scripts/GamePatches/KingdomWindowPatch.cs:87-202`（结尾 `return false`） |
| 无小人模式总谓词 | `Scripts/GeneralSystems/CityPopulationSystem.cs:423-424` |
| 军团门 | `Scripts/GeneralSystems/Warfare/CorpsSystem.cs:31-32` |
| 世界法则默认值（无小人/占领/科技树/先收法理 均默认开） | `Scripts/GameLibrary/EmpireCraftWorldLawLibrary.cs:131-137,176-182,202-208,226-232` |
| 平滑国界前缀截断主干绘制 | `Scripts/GeneralSystems/SmoothBorders.cs`（类注释第 24-26 行） |
| 禁止给它的 Harmony 成员再打补丁 | `Scripts/Compatibility/README.md:16-17` |
| 它的自定义图层被顶成 `None` 的既有事故 | `Scripts/Compatibility/README.md:72-75` |
| 纯净地图强制开的法则 | `Scripts/GeneralSystems/PureMapMode.cs:21-24` |

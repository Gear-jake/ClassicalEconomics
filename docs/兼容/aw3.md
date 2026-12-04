# AncientWarfare3（春秋）兼容侦察报告

> 侦察对象：`worldbox/mods/Ancient Warfare 3`（UID `ANCIENTWARFARE3`，随包 CHANGELOG 至 v1.2.7h）
> 我方：古典经济学 ClassicalEconomics（WorldBox 0.51 源码式部署）
> 性质：**只读侦察**，未运行、未编译、未改动任何一方代码。
> 规模：全模组 2020 个 `.cs`（原生 glob 统计），`Code/` 首批 663 个已分目录统计、含 **150 个 Harmony 补丁文件**、78 个 UI 文件。相对路径均以 `Code/` 为根。

---

## 0 结论先行

1. **AW3 没有经济系统，只有经济仪表。** 它算 6 个年度标量（税值/兵源/粮稳/治安/政策点/科技点）写进自己的 SQLite 表 `CityEconomyState`，**一分钱都不产生、不消耗**。真正的金币流动只有 5 处，全部是**跨国转移**（贡金、赔款、和平条款、迁都、劫掠），没有军饷、没有俸禄、没有建筑造价、没有采购。
2. **所以金钱层的重叠是「入口重叠、职责不重叠」**：我们缺它的「城市职能/兵源/粮稳」分类，它缺我们的「守恒账本/税基/物价/商队」。绝大多数点应当共存，真正需要夺舍的只有 **税值权威源** 与 **资源转移原语** 两处。
3. **最危险的不是经济，是地图模式。** 双方都对 `Zones.getCurrentMapBorderMode(bool)` 加 Prefix 并 `return false` 独占；AW3 用 `[HarmonyPriority(Priority.First)]` 且**只认识自己 210–220 号 MetaType**，不认识我们的 221。**我们的「控制力地图」在 AW3 在场时会确定性失效**（不是偶发）。这是唯一一条「装上就坏」的结论。
4. **它给了我们一个现成的军费计税基数。** `SyntheticMobilizationLedgerService` 已经按 战争/王国/城/军团 维护兵力配额账本（JSON 侧车 `aw3_synthetic_mobilization.json`），这正是我们做军饷/军费时最缺的那张表。
5. **重叠点 14 处：夺舍 3 / 让渡 3 / 共存 8。** 最高风险 3 项：地图模式争用、世界时代年份轴、税源双轨。

---

## 1 对方模组功能清单

入口 `AncientWarfare3.ModClass : BasicMod<ModClass>, IReloadable`（`ModClass.cs`，346 行）。`OnModLoad` 的装配顺序值得注意：

```
CustomCourtTemplatePathService.Initialize → MilitaryGovernorateAppearanceService
→ AWFramePriorityGovernor → AWSimulationTickBenchmark → AWAsyncRuntime
→ AWPathfindingBootstrap.PrepareOwnership
→ PatchHarmonyByClass()          // 扫描全程序集 [HarmonyPatch]；2 个类显式停用
→ utils.HarmonyTools.ReplaceMethods()  // [MethodReplace] Transpiler 换体工具（夺舍通用件）
→ XiaContent / ZhuluWorldAgeContent / XiaExpansionDecisionContent / ArmyRtsContent ...
```

`PatchHarmonyByClass` 自带两条工程纪律，值得我们抄：①`Patch()` 返回空即 `LogWarning`（防「类上漏 `[HarmonyPatch]` → 静默失效但日志一片 OK」）；②`DormantPatchTypes` 显式停用两个**从未真正上线**的补丁（`AW_DirtyMetaActorIndexPatch` 12 个 prefix 接管全部 meta manager 的 `updateDirtyUnits`；`AW_SpecialGovernmentCombatPatch` 给 `WorldLawAsset.isEnabled` 加 prefix）。

### 1.1 系统清单

| 系统 | 主要功能 | 实现文件 |
|---|---|---|
| **经济（抽象）** | 城市职能判定（6 类）、6 个年度标量、写 SQLite、地图模式读数、史册里程碑 | `core/policy/CityEconomyService.cs`(690)、`CityEconomyRules.cs`(226)、`core/db/CityEconomyStateTableItem.cs`、`core/policy/DevelopmentMapModeService.cs` |
| **经济（实体）** | 金币/资源在城际转移：贡金、赔款、和平条款、迁都、劫掠、饥荒调粮 | `core/lineage/VassalFiscalRules.cs`、`VassalService.cs:2651-2667`、`WarReparationsService.cs`、`WarPeaceResourceTransferService.cs`、`WarPeaceSettlementRuntime.cs`(2225)、`KingdomFoodReliefService.cs`、`KingdomPolicyService.cs:2748-2758` |
| **财政政策** | 政策节点树（含 `aw_tech_*` 科技节点）→ `KingdomPolicyEffects`（税倍率≤1.55、仓储倍率、农产倍率、驻军倍率…） | `content/policies/KingdomPolicyDefs.cs`(1114)、`core/policy/KingdomPolicyEffectRules.cs`、`KingdomPolicyService.cs`(2972)、`patch/AW_KingdomPolicyPatch.cs` |
| **科技** | 技术**扩散**而非研发树：首都已采纳 → 逐城 exposure 累积（ADOPTED=100 / MAX_EXPOSURE=60）→ 采纳科技数决定可扩张 zone 数 | `core/policy/CityTechService.cs`、`CityTechReportRules.cs`、`CityTechMapRules.cs`、`core/db/CityTechStateTableItem.cs`、`patch/AW_TechMapModePatch.cs` |
| **军事** | 军团 RTS 接管（march/deploy/assault/pursue/retreat/replenish 任务）、动员四相、**合成兵员账本**（不生成真实单位）、常备军、边军/禁军、战时守备 | `content/ArmyRtsContent.cs`、`core/lineage/ArmyMobilizationRules.cs`、`SyntheticMobilizationLedgerService.cs`、`SyntheticMobilizationRules.cs`、`CityReservePoolService.cs`、`StandingArmyService.cs`、`patch/AW_StandingArmyPatch.cs`、`patch/AW_ArmyRts*` |
| **宫廷/官僚（最大一块）** | 官职/朝会/议政工作流、科举、官途考核、政绩封赏、腐败（中央+地方两级、监察官抑制）、集权度、部权 | `core/court/`（213 文件，首批统计）`CourtService.cs`、`CorruptionService.cs`(432)、`CivilServiceExamService.cs`、`OfficialCareerStateService.cs`、`CourtMeritRewardService.cs`、`ui/windows/CourtWindow.cs` 等 20+ 窗口 |
| **外交** | 战和谈判（割地/赔款/附庸/宗藩/全并）、盟约、联姻、联盟、朝贡、天命 | `ui/windows/WarPeaceNegotiation*.cs`、`core/lineage/WarPeaceSettlementRuntime.cs`、`DiplomacyProposalService.cs`、`DiplomaticMarriageService.cs`、`MandateService.cs` |
| **宗教** | 无独立宗教系统。仅夏族命名生成器 `Xia_religion`、太庙点数（`rites.temple_points`，作为天命仪式输入）、`nameplate_religion` 图标 | `content/XiaNameSets.cs`、`ui/windows/MandateDynastyWindow.cs:481`、`content/GodPowerLibrary.cs:596` |
| **UI** | 11 个自定义地图模式（MetaType 210–220）、层级附庸名牌层、王国窗口 5 个入口按钮 + 顶部年号组件、60+ 独立窗口 | `core/policy/AWMapMode*.cs`、`patch/AW_HierarchicalVassalMap*.cs`、`patch/AW_KingdomWindowPatch.cs`、`patch/AW_KingdomTabPatch.cs`、`ui/windows/*` |
| **单位** | 夏族（种族/亚种/贴图/繁衍）、历史人物抽卡、士族/门阀、奴隶、盗匪、逃难岛民 | `content/Xia*.cs`(20+)、`content/figures/`(22)、`SlaveryContent.cs`、`ai/behaviours/actor/*`(24) |
| **建筑** | 夏朝建筑换皮与地基改写（`order_temple` → `temple_*`）、建筑精灵/空值安全补丁 | `content/XiaArchitecture.cs`、`patch/AW_BuildingSpritePatch.cs`、`AW_BuildingNullSafetyPatch.cs` |
| **事件/史册** | SQLite 史册：编年、传记、家谱、外交史、官职履历；事件流对外 API | `core/historyapi/`(7)、`api/history/`(10)、`core/db/`(118)、`patch/AW_ChroniclePatch.cs` |
| **存档** | SQLite（随包 `System.Data.SQLite.dll`）+ `LineageArchiveManager.OperatingDB`；少量 JSON 侧车 | `core/db/`、`core/lineage/LineageArchiveManager.cs`、`core/lineage/SyntheticMobilizationLedgerService.cs` |
| **多人** | 快照/命令/副本作用域/世界载入门面（17 个文件） | `api/multiplayer/*`、`core/multiplayer/*`、`AW3MultiplayerReplicaScope.IsApplying` |
| **性能** | 帧优先级调度、逐年阶段跨帧让出、自建基准、路径寻路接管 | `core/performance/`、`AW_FramePrioritySchedulerPatch.cs`、`core/pathfinding/` |

---

## 2 与我方的重叠点（逐条）

层级缩写：**数据** = 数值模型与存档；**结算** = 钱/物的进出；**UI** = 面板与地图表现；**生成** = 单位/城/事件的产生；**事件** = 年度驱动与触发。

### 2.1 年度调度管线（重叠层：事件 + 性能）
- **对方**：`patch/AW_KingdomPolicyPatch.cs:11` Postfix `Kingdom.updateAge` → `KingdomAnnualWorkService.Schedule` → `DeferredRuntimeWorkService.EnqueueCoalesced("kingdom_annual:"+id)` → 每帧只跑一个阶段，19 阶段枚举 `KingdomAnnualWorkStage`（Succession / RoyalAsylum / WarMobilization / Policy / CourtSupport / CourtAuxiliary / ConferredPosthumous / DiplomaticMarriage / NobleRemarriage / DiplomaticOperation / **StateEconomy=10** / StateGovernmentExam=11 / Career=12 / Ministerial=13 / Tribute=14 / StateRealm=15 / StrategyMandate=16 / StrategyDiplomacy=17 / StrategyMilitary=18 / Complete=19）。
- **我方**：`Core/NewSystems/AnnualDispatcher.RunYear(int)` + `StepGroup()` + `AnnualStageTable.EnsureRegistered()`，11 个阶段（60 海运 / 70 城邦公债 / 80 物价 / 90 税AI / 100 贪腐 / 110 稳定 / 120 贸易政策 / 130 贸易战 / 140 船只收缴 / 150 商队 / 190 国王信任）+ `News.WorldNewsWatcher`。
- **重叠在哪**：两条独立的「按游戏年、按王国、逐阶段跨帧让出」流水线，同一时间窗、同一批 Kingdom 对象、都做全城遍历。数值上不冲突（各自写各自的表/data），但**帧预算叠加**，且都是「一年一次、不可重入」。

### 2.2 城市经济产出标量（重叠层：数据 + 结算）
- **对方**：`CityEconomyService.OnKingdomYear` 逐城算 `CityEconomyContribution{PolicyPoints, TechPoints, TaxValue, Manpower, FoodStability, UnrestRisk}`，`tax = pop*0.12*distanceFactor*nonCoreFactor` 再乘职能/农奴/藩属/政策倍率；写 `CityEconomyState`（CITY_ID / ROLE / PREVIOUS_ROLE / POLICY_POINTS / TECH_POINTS / TAX_VALUE / MANPOWER / FOOD_STABILITY / UNREST_RISK / LAST_YEAR）。**纯展示，不改任何真实资源。**
- **我方**：真实税收（`Core/Estates/TaxAi` + 逐城税率 + `LedgerTransfer` 入账），税基来自人口与阶层，钱真的进国库。
- **重叠在哪**：**同一个语义名词「税」有两份数**。而且它这份 `TAX_VALUE` 是它自己下游全部财政链的输入：`CorruptionService.FiscalPressure`（`taxPerCapita-0.10` 触发）、`VassalFiscalRules.GoldTribute`（年贡 × 贡率，**上限硬编码 25 金/年**）、`TributarySettlementService`。
- **死代码证据（判断依据）**：`CityEconomyService.CountBuildings(City,string)` **恒 `return 0`**（663-665 行）。因此 `CityEconomyRules.SelectRole` 里 `marketBuildings>=2 → MarketTrade`、`isBorder && militaryBuildings>=1 → FrontierMilitary` **永不可达**，城市职能实际只能落到 `CapitalAdmin / OccupiedUnrest / WorkshopCraft(靠科技) / AgrarianGranary` 四类。

### 2.3 金库/资源转移原语（重叠层：结算）
- **对方**：没有账本。转移全部是「读前值 → `takeResource` → `addResourcesToRandomStockpile` → 读后值比对 → 失败 `Restore`」。唯一像样的原语是 `WarPeaceResourceTransferService.TryTransferExact(City,City,string,int,out ...)` + `RestoreAmount(City,string,int)`（`WarPeaceResourceTransferService.cs`，约 110 行）。`KingdomFoodReliefService.TransferFood` 用 before/after 差分算出「真正被接收的数量」再扣源（**这点做得对，可以学**）。
- **我方**：`Core/Treasury/LedgerTransfer.Transfer(LedgerKind from, object fromRef, LedgerKind to, object toRef, long amount, FlowKind kind, string reason)` + `AnnualAudit.ExternalTransfer(...)` 外部收支口径，付=收、不造钱。
- **重叠在哪**：同一批 `City.getResourcesAmount("gold")` 资源，两种记账哲学。它没有守恒断言、没有审计、非原子（靠 compensate）；我们有。

### 2.4 战争赔款（重叠层：结算 + 数据）
- **对方**：`WarReparationsObligation` 表（PAYER / RECIPIENT / RESOURCE_ID / ANNUAL_AMOUNT / END_YEAR / NEXT_DUE_YEAR / TOTAL_PAID / ACTIVE），`WarReparationsService.Process(Kingdom)` 每年最多结 16 期，用 `UPDATE ... WHERE ACTIVE=1 AND NEXT_DUE_YEAR=@expected` 做 CAS 幂等，失败回滚两侧余额。设计相当扎实。
- **我方**：无赔款系统。

### 2.5 藩属 / 宗藩贡金（重叠层：结算 + 数据）
- **对方**：`VassalFiscalRules` 双轨——`PoliticalTribute`（政治点，上限 12，受 `CourtReserve` 与上限 999 双重钳制）+ `GoldTribute`（`年贡 × 贡率%`，**钳在 25 金/年** 且受库存约束）；在 `KingdomAnnualWorkStage.StateGovernmentTribute` 调 `VassalService.SettleAnnualTribute`。
- **我方**：有贡率相关配置（`Models/UnrestConfig.cs:430` 注释「回退原版 `getTaxRateTribute()`，不用我们的贡率」），说明我们动过贡率。
- **重叠在哪**：同一笔「宗主国抽藩属的钱」，两家都想算。

### 2.6 腐败（重叠层：数据 + 结算）
- **对方**：`CorruptionService`(432) 分中央/地方两层压力，输入是 `CityEconomySnapshot`（税值、粮稳、治安）+ `gold/pop` + 官府效率 + 集中度，**监察官按影响力非线性抑制**（`CorruptionRules.CensorialPressureRelief`），结果存 streak 上下限 10000，写史册。
- **我方**：`Cabinet.CorruptionEngine`（`AnnualStageTable` 阶段 100），有 `Enabled` 开关。
- **重叠在哪**：两套腐败分同时跑 = 玩家看到两个互相矛盾的数字。且它的腐败**读的是它自己的 `CityEconomyState.TAX_VALUE`**，与我们的真实税收无关。

### 2.7 科技 / 时代轴（重叠层：数据 + 生成）
- **对方**：`CityTechService` —— 不是研发树而是**扩散模型**（首都技术采纳 → 逐城 exposure，`SAME_KINGDOM_BASE_GAIN=9`、`MAX_YEARLY_GAIN=28`、`NEIGHBOR_RANGE=75` 邻国加成），且 `CanCityGrowZones` 用「采纳科技数」直接门控城市 zone 扩张（`XiaExpansionDecisionRules.CanClaimZone/ZoneAllowance`）。政策树里的科技节点 id：`aw_tech_writing / aw_tech_pottery_casting / aw_tech_bronze_casting / aw_tech_granary_accounting / aw_tech_city_defense / aw_tech_well_field_survey / aw_west_tech_iron_casting / aw_west_tech_coin_minting`。
- **我方**：科技线已于 2026-12-04 **整体删除**（不要依赖 `Core/Tech`）。
- **重叠在哪**：我们删掉的那条线，它做了一套更贴「古典」的（扩散而非研发）。若将来恢复科技线，**默认必须复用它的采纳计数**，否则会出现第二套时代轴。

### 2.8 地图模式（MetaType）（重叠层：UI）
- **对方**：占用 **MetaType 210–220**（`Tech=210, Vassal=211, WarCore=212, WarClaim=213, MandateDynasty=214, MandateCore=215, Development=216, School=217, Feudatory=218, HierarchicalVassal=219, ShiLineage=220`），并通过 `AW_MapModeMetaTypePatch` **Prefix 独占** `Zones.getCurrentMapBorderMode(bool)`（`[HarmonyPriority(Priority.First)]`），自己**重写**了原版整条判定链（culture/kingdom/clan/alliance/city/subspecies/family/language/religion/army），末尾 `__result = MetaType.None; return false;`。
- **我方**：`MetaTypeRaw = 221`（`Core/.../ControlMapMode.cs:39`），`PatchControlMapMode` 同样 Prefix `Zones.getCurrentMapBorderMode(bool)`，但**用默认优先级**，且我们自己的注释已经记过同类事故（「帝盒先跑（它返回 false）⇒ 我们的两个前缀永远不执行」）。
- **重叠在哪**：**同一方法、两家都 `return false` 独占、AW3 优先级更高且不认识 221**。装上 AW3 后我们的控制力地图确定性地不会被返回。

### 2.9 地图名牌（重叠层：UI）
- **对方**：`AW_HierarchicalVassalMapNameplatePatch` 在层级附庸模式下 Prefix `NameplateManager.update()` **整段跳过原版**并 `GetComponent<Canvas>().enabled = false`（把原版名牌 Canvas 关掉），改由自绘层 `HierarchicalVassalMapModeLabelLayer` 在 `MapBox.Update` Postfix 里画（`AW_HierarchicalVassalMapLabelPatch`）。另有 `AW_NameplateTitlePatch`、`AW_VassalNameplatePatch`、`AW_HierarchicalVassalMapFontSettings`。
- **我方**：`Core/Map/Hoi4Labels.cs`(1185) 自绘「按领土跨度反推字距、逐字境内验收」的弧形国名/城名，并往 `AssetManager.nameplates_library.map_modes_nameplates[221]` 登记名牌资产 + 补 GDP 行。
- **重叠在哪**：两套自绘世界空间标签，都挂在 `MapBox.Update` 之后；且对方会**关掉 `NameplateManager` 所在 Canvas** —— 若把我们的标签挂进那棵 Canvas 下，在他们的模式里会一起消失。

### 2.10 王国窗口 / 城市面板（重叠层：UI）
- **对方**：**加行式注入**，不重排布局。`showTopPartInformation` Prefix 挂 `KingdomWindowAddition` 组件（年号框 + 国王头像 + 国策占位）；`showStatsRows` Postfix 用 `showStatRow("aw_kingdom_title", ...)` 加头衔行、并在 `transform.Find("Tabs Right")` 上追加 **5 个按钮**（史册 / 图册 / 爵位名册 / 附庸 / 宣战目标），`SetSiblingIndex` 显式排位。另有 `AW_CityTabPatch`、`AW_UnitTabPatch`、`AW_UnitWindowPatch`。
- **我方**：王国面板 v5 **以原版 `ScrollWindow` 为宿主、整窗重排**（`KingdomV5`，取 `Background` 的 `rect.size`、横向扩宽、页内容缩放）。
- **重叠在哪**：我们重排后如果不保留 `Tabs Right` 节点与 `showStatsRows` 调用链，**AW3 的 5 个入口按钮 + 头衔行 + 年号组件会全部消失**，玩家会认为「装了我们模组 AW3 就坏了」。

### 2.11 军队 / 军费（重叠层：生成 + 结算）
- **对方**：无军饷、无维护费（全库 `Salary|俸禄|军饷|upkeep|军费` 只有 1 条命中，且是历史人物传记文本）。军队经济只有`合成兵员配额`：`SyntheticMobilizationRecord{WarId, KingdomId, CityId, ArmyId, PopulationSnapshot, LawPercent, Quota, InitialCreated, ReplacementRemaining, LiveSynthetic, Phase}`，落盘 `aw3_synthetic_mobilization.json`（含旧版 `aw3_city_reserve_pools.json` 迁移）。
- **我方**：`AirmyRegistry` 管编成、不管钱（已知事实）。
- **重叠在哪**：都碰 `ArmyManager.newArmy` / `Actor.setArmy` / `City.makeWarrior` 这条链；**钱**这一层目前是空白，不冲突，是机会。

### 2.12 贸易 / 商队（重叠层：数据 + 结算 + UI）
- **对方**：**没有贸易路线系统**。唯一痕迹是 `CityEconomyRole.MarketTrade`（税 ×1.55、政策 ×1.12）—— 而该分支因 `CountBuildings` 恒 0 **永不可达**（见 2.2）。`AW_HistoricalSchoolTaxiPatch` 是原版 taxi（运输）而非贸易。
- **我方**：`Core/Trade/CaravanEngine`(1281) 虚拟商队（无实体单位、`LedgerTransfer` 结算、陆/海速度 2.0/3.0 格/真实秒）+ `UI/CaravanRouteOverlay`。

### 2.13 天命 / 法统 vs 国王信任（重叠层：数据 + 事件）
- **对方**：`MandateService` + `MandateDecisionService` + `MandateDynasty/IslandExile/RumpCourtSplit` + `RitualDiplomacyOpinionService`，在 `StateRealm(15)` 阶段结算。
- **我方**：`Trust.TrustEngine`（阶段 190，注释写明「要读今年已结算完的收支与稳定度」）。
- **重叠在哪**：都读「本年财政结果」决定统治合法性倾向；跨模组阶段顺序不可控 ⇒ 我们可能读到它还没写的数（或反之）。

### 2.14 存档与年份轴（重叠层：数据）
- **对方**：SQLite（`LineageArchiveManager.OperatingDB`，118 个 TableItem）+ JSON 侧车；年份用 `Date.getCurrentYear()`，用 `Kingdom.data.set(LineageKeys.*, year)` 做年度去重。
- **我方**：`Kingdom.data` / `City.data` 的 `rb_*` envelope + `Date.getCurrentYear()` 去重。
- **重叠在哪**：两侧都靠「把上次执行年份写进 data」防重跑，**键不同，互不干扰**；但共享同一个年份源，且对方有 `ZhuluWorldAgeContent`（世界时代）会改写世界时代/纪年 —— 若世界时代切换重置 `Date`，双方的去重键一起错位。

---

## 3 裁决建议

判断依据四维：**数据完备度 / 守恒性 / 可扩展性 / 玩家可见表现 / 代码完整度（含死代码与降级路径）**。

| # | 重叠点 | 裁决 | 依据 |
|---|---|---|---|
| 2.1 | 年度调度管线 | **共存** | 各自写各自数据，无共享键；两条都是「一年一次、逐阶段让出」，重复执行不会造钱。风险只在帧预算与阶段顺序，属可测量项（见 4.5）。谁也不必让。 |
| 2.2 | 城市经济产出 | **夺舍（TAX_VALUE / UNREST_RISK）+ 让渡（MANPOWER / FOOD_STABILITY）** | 我们赢在守恒与真实结算，它赢在职能分类与兵源/粮稳模型（我们没有对应概念）。关键杠杆：它的 `TAX_VALUE` 是**下游全部财政链的唯一输入**（腐败、贡金、宗藩），夺下它就等于一次接管三条链。而 `CountBuildings` 恒 0 证明它的职能判定本身是残的 —— 它连自己想要的 MarketTrade 都进不去。 |
| 2.3 | 资源转移原语 | **夺舍** | 我们付=收+审计；它靠前后值比对与 `Restore` 补偿，没有守恒断言、非原子、失败路径靠 catch。它唯一值得保留的是 `TryTransferExact` 的 verify 习惯与 `TransferFood` 的「接收方实际接受量差分」——这两点应吸收进我们的底层资源适配器，而不是保留它的入口。 |
| 2.4 | 战争赔款 | **让渡** | 它是全模组里少数做对的结算：CAS 幂等（`NEXT_DUE_YEAR=@expected`）、分期上限 16、失败双端回滚。我们没有赔款系统，自己再造一遍只会更差。**但我们要求它过账**：赔款落地时补一条 `LedgerTransfer`/`AnnualAudit.ExternalTransfer`，否则我们的账本审计会把它当成「凭空多出来的钱」。 |
| 2.5 | 藩属贡金 | **共存（分账）** | 它做政治点（上限 12）与贡率公式，我们做金币实际划转。硬冲突点只有一个：`GoldTributeCap = 25`。在它的世界里这是合理的（它没有真实经济）；在我们的世界里这是荒诞的。要么让它保留政治点、金币额交给我们算，要么 patch `VassalFiscalRules.GoldTribute` 的返回值。 |
| 2.6 | 腐败 | **让渡** | 它 432 行 + 中央/地方两级 + 监察官非线性抑制 + 官府效率 + 清冗 + streak，深度明显超过我们的 `CorruptionEngine`；而且它的数值能被史册读到、能进 UI。**代价必须写明**：让渡后它的 `FiscalPressure` 仍读 `CityEconomyState.TAX_VALUE`，我们必须继续维护那个字段（税率投影），否则它的腐败会因「税值=0」而崩塌。 |
| 2.7 | 科技 | **让渡** | 我们的科技线已整体删除，没有可争的东西。它的「扩散模型 + 门控 zone 扩张」在古典语境下比我们的三级时代轴更贴题。**明确禁止**：不要恢复第二套时代轴，也不要写 `Core/Tech`。 |
| 2.8 | 地图模式 MetaType | **共存（必须改造我方）** | 不是谁更好的问题，是「两家都 `return false` 独占同一方法」，Harmony 里先跑者赢、后者静默失效。我们优先级更低 ⇒ 必输。**只能改我们**（见 4.2）。这是全篇唯一「装上就坏」项。 |
| 2.9 | 地图名牌 | **共存** | 触发条件互斥（他们在层级附庸模式里关原版 Canvas，我们不在那个模式里画）；我们已按「领土跨度反推字距 + 逐字境内验收」做到最严，不该让。**约束**：我们的标签绝不能挂进 `NameplateManager` 那棵 Canvas。 |
| 2.10 | 王国/城市面板 | **共存（必须接入）** | 他们是加行式、我们是整窗重排 —— 重排方有义务保住被注入的节点。让渡会让我们丢掉已完成的 v5；夺舍则等于让 AW3 的 5 个入口失效，玩家直接判定我们破坏了 AW3。 |
| 2.11 | 军队 / 军费 | **共存（我们进空缺）** | 它明确不管钱，我们的 `AirmyRegistry` 也不管钱 —— 这一层是**空缺不是冲突**。它的合成兵员账本是我们做军饷的现成计税基数（见 5.1）。 |
| 2.12 | 贸易 / 商队 | **夺舍** | 它没有贸易路线，`MarketTrade` 是死分支。我们独占，并可以顺手把它的死分支填上（把「市场型城市」定义为商队枢纽）。 |
| 2.13 | 天命 vs 信任 | **共存** | 两套合法性模型服务不同视图（它的是王朝叙事与裂出小朝廷，我们的是王命/信任数值），没有共享键。风险是阶段顺序导致的「读到去年的数」，属排序问题不属裁决问题。 |
| 2.14 | 存档 / 年份轴 | **共存** | SQLite 与 `data` envelope 两套并行，不互迁，只做只读投影。唯一硬约束：世界时代若重置 `Date`，双方去重键一起错位 —— 需在兼容模式里显式处理（见 4.6）。 |

**合计 14 处：夺舍 3（2.2 税值 / 2.3 转移原语 / 2.12 商队）、让渡 3（2.4 赔款 / 2.6 腐败 / 2.7 科技）、共存 8。**

---

## 4 接入点（类型、签名、Harmony 目标、风险）

> 全部类型来自外部程序集（内部可见性需要反射）。我方新增反射一律收敛进 `Core/Compat/Aw3Adapter.cs`（新的 `IExternalMod` 实现），符合「唯一 seam」纪律。

### 4.1 存在性探测（先做这个，其余都好写）
```csharp
// 我方：Core/Compat/ExternalMods.cs —— enum 只加不改
internal enum ExternalMod { Diba = 0, DiploOverhaul = 1, ModernWar = 2, Yamato = 3, Aw3 = 4 }
```
- 判存在：`WorldBoxMod.LoadedMods` 里 `GetDeclaration().UID == "ANCIENTWARFARE3"`（它自己的 `ModClass.DetectLoadedExternalChineseNameConflict` 就是这么扫的，可以直接照抄这套反射姿势）。
- 判可用（版本/开关）：反射 `AncientWarfare3.core.policy.KingdomPolicyService.IsPolicyEnabledForKingdom(Kingdom)` → `bool`。**这是它的总闸**：`CityEconomyService.OnKingdomYear` 与 `CityTechService.OnKingdomYear` 都在入口处 `if (!IsPolicyEnabledForKingdom(pKingdom)) return;`，关掉它两条链一起停，这是最干净的降级开关。
- 判表存在：`AncientWarfare3.core.db.CityEconomyStateTableItem.GetTableName()` → `string`（拼 `CityEconomyState`），用它判断 SQLite 是否就绪；不要直连它的 `LineageArchiveManager.OperatingDB`。
- 风险：**低**。

### 4.2 地图模式（最高风险，必须先修）
现状：`Zones.getCurrentMapBorderMode(bool)` 上，`AncientWarfare3.patch.AW_MapModeMetaTypePatch.GetCurrentMapBorderMode_Prefix` 为 `[HarmonyPriority(Priority.First)]` + 无条件 `return false`；我方 `PatchControlMapMode` 默认优先级 ⇒ 永远不执行。
三个方案，按推荐度：
1. **换挂点（推荐）**：我们不再抢 `getCurrentMapBorderMode`，改挂渲染真正读的那一环 —— `World.world.getCachedMapMetaAsset()` / `Zones.getMapMetaAsset()`（我方注释已确认：`ZoneCalculator.redrawZones()` → `getCachedMapMetaAsset()` → 若 `hasPowerForceMapMode()` 就用 `getForcedMapMode().getAsset()`）。这是单点、后置、不与他人争 Prefix 短路。
2. **显式委托**：我们的 Prefix 保持 `Priority.First`，但开头先反射读 `AncientWarfare3.core.policy.AWMapModeCoordinator.ActivePowerId()` → `string`；非空且命中它的优先级表（`aw3_hierarchical_vassal_map` 等 9 个 id）就 `return true`（让它的 First 前缀接手），否则再判我们的 221。这样「谁被选中就听谁的」，语义正确。
3. **不推荐**：把我们的优先级也改成 `Priority.First` 硬抢 —— Harmony 同优先级按应用顺序决定，跨模组顺序由 NML 定，我们控不住，会变成随机可用。
- 附带：`MetaTypeExtensions.AsString` 与 `MetaTypeAsset.getZoneOptionState` 双方都补了（我们注释里也记了「AW3 同样补了这一处」），但**它们都是 `Priority.First`**，我们的必须改成「不命中就 `return true`」，绝不能在不认识对方 id 时返回 false。
- 风险：**高**（唯一确定性破坏项）。

### 4.3 税源接管（2.2 的落点）
最省力的接管点不是改它的计算，而是**改它的读数出口**：
```csharp
// 目标 1（推荐）：AncientWarfare3.core.policy.CityEconomyService
[HarmonyPostfix] static void GetTaxContribution_Postfix(Kingdom pKingdom, ref float __result)
    => __result = 我方本年税额投影(pKingdom);
// 签名：internal static float GetTaxContribution(Kingdom pKingdom)

// 目标 2（缓存口，CorruptionService:335 与 VassalService 走的是这条）
// internal static bool TryGetLatestCachedTaxContribution(Kingdom, out float)
[HarmonyPostfix] static void TryGetLatest_Postfix(Kingdom k, ref bool __result, ref float pTaxValue)
    { __result = true; pTaxValue = 我方本年税额投影(k); }
```
命中后自动生效的下游（已核实调用点）：
- `CorruptionService.cs:335` → 腐败财政压力
- `VassalService.cs:346 / 1496 / 1561` → 藩属贡金基数（政治点与金币都从这里起算）
- `TributarySettlementService.cs:114` → 宗藩缴纳
- `KingdomPolicyService` → 政策点/科技点合并读数
**必须同时处理的硬编码上限**：`VassalFiscalRules.GoldTributeCap = 25`、`PoliticalTributeCap = 12f`、`MaximumPoliticalBalance = 999f`。不 patch 这三个，我们的经济体量再大，它也只转移 25 金/年。建议：`GoldTribute` Postfix 按「我方税率投影 / 原版人口尺度」缩放，并在兼容日志里打一行缩放比。
- 风险：**中**。它是纯读路径，无副作用；但 `GetTaxContribution` 内部有 `ContributionCache` + `PendingRealmRefreshes` 年份校验，Postfix 覆盖 `__result` 会绕过缓存 —— 只影响性能不影响正确性。

### 4.4 面板共存（2.10 的落点）
不需要 patch 对方，只要在我们的 v5 重排里遵守三条：
1. **保留 `Tabs Right` 节点**：`KingdomWindow.transform.Find("Tabs Right")` 必须是活节点且父级可见，否则 `AW_KingdomTabPatch` 在 `EnsureButton` 前就 `return`（它自己 `rail == null` 就返回），5 个按钮全消失。
2. **继续走 `showStatsRows`**：我们的宿主必须调用原版 `showStatsRows`（或其等价路径），否则 Postfix 不触发 → 头衔行丢失。
3. **保留 `showTopPartInformation` 调用**：否则 `KingdomWindowAddition`（年号框+头像）不挂载。
- 如果我们决定「不调原版只画自己的」，那就必须自己调 `KingdomWindowAddition`（`AddComponent` 幂等）并手动加回头衔行——**这是显式的让渡声明**，要写进兼容说明。
- 风险：**中**（可见性事故，非崩溃）。

### 4.5 年度管线共存（2.1 的落点）
不需要 patch。两条约束：
1. **不要 patch `Kingdom.updateAge`**（它的年度入口挂在这里）。真要拦，用 `AncientWarfare3.core.policy.KingdomAnnualWorkService` 的公开面而不是原版方法。
2. 它的 19 阶段是**跨帧让出**的（每帧一个阶段），所以它的年度工作会持续约 19 帧；我们的 `AnnualDispatcher.StepGroup()` 也在跨帧跑。同一帧里两家各跑一个阶段，理论峰值 = 两者之和。建议在兼容模式下把我们的重阶段（90/100/150）用 `AW_FramePrioritySchedulerPatch` 的等价机制错开，或至少在压测里把「双方同开」列为基线。
- 风险：**中**（性能，可测量）。

### 4.6 世界时代 / 年份轴（2.14 的落点）
`content/ZhuluWorldAgeContent.cs` + `patch/AW_ZhuluWorldAgePatch.cs` 会装/改世界时代。需要实测确认一件事：**世界时代切换是否重置 `Date.getCurrentYear()`**。若会重置，则双方的 `lastYear` 去重键（我方的 `rb_*_lastyear`、它的 `LineageKeys.*_LAST_YEAR`）在跨时代瞬间同时错位：要么年度整年不跑，要么同一年多跑一次。
- 处理：给我们的年度去重键加一个「时代纪元」维度（`world_age` id 或 `Date.getCurrentYear()` + 时代 hash），而不是只用裸年份。
- 风险：**中高**（正确性，静默：玩家只会看到「某年经济没动」）。

### 4.7 让渡项的收尾动作（2.4 / 2.6 / 2.7）
- 赔款过账：`AncientWarfare3.core.lineage.WarReparationsService.Process(Kingdom)` → `int`（返回本期结清笔数）。Postfix 不为改值，只为**挂账**：读 `WarReparationsObligation` 的 `TOTAL_PAID` 增量，补一条 `AnnualAudit.ExternalTransfer`。风险：**低**。
- 腐败让渡：把 `Cabinet.CorruptionEngine` 的 `Enabled` 在 AW3 在场时置 false（`AnnualStageTable` 里本来就有 `Enabled` 委托），并在设置页写明「腐败数值由春秋模组提供」。风险：**低**。
- 科技让渡：什么都不做；在 `CompatMode` 说明里写清「科技/时代轴由 AW3 提供，本模组不提供」。风险：**无**。

---

## 5 特殊玩法对接（它没有 3D，但有五种「非常规」形态）

### 5.1 军团 RTS —— 我们的军费天然落点
它已经给出 `AncientWarfare3.core.lineage.SyntheticMobilizationRecord`：`{WarId, KingdomId, CityId, ArmyId, PopulationSnapshot, LawPercent, Quota, InitialCreated, ReplacementRemaining, LiveSynthetic, Phase}`，按城/按军/按战争三个维度可索引（`RecordKeysByWar` / `RecordKeysByCity`）。
**对接方式**：军饷/维持费 = `Quota × 单价 × Phase 系数`（`Mobilizing`/`Active` 全额，`Demobilizing` 减半，`Complete` 停），从 `CityId` 用 `LedgerTransfer` 扣，付给 `Kingdom` 国库或直接销毁（视设计）。这样：
- 兵是我们**没有实体**的合成兵员 ⇒ 与我们的虚拟商队同构，不需要碰 `ArmyManager.newArmy` 的 return false 分支；
- 账本守恒天然成立（人数配额是它维护的，金额是我们维护的）；
- 它自己的 `patch/AW_StandingArmyPatch` 已经在 `City.checkCanMakeWarrior` 上做容量旁路，**我们不要重复拦这条**。
风险：**中**。`SyntheticMobilizationLedgerService` 是 `internal`，需要反射读 `Records` 或改用它的公开 getter（先反射探方法，没有就只在 `ArmyRtsMobilizationStatusService` 层面读状态）。

### 5.2 逐鹿世界时代（Zhulu）—— 年份轴风险源
`content/ZhuluWorldAgeContent.cs` + `patch/AW_ZhuluWorldAgePatch.cs`。见 4.6。玩家在这个时代里看到的是「春秋纪年」，我们的面板若显示公历年会与它打架 —— 建议面板年份文案跟随 `Date.getCurrentYear()` 的输出形态，不自造纪年。

### 5.3 SQLite 史册 —— 最低成本的「被看见」
它有一套完整的史册写入面（`internal`）：`HistoryWriter.RecordKingdom(Kingdom, string kind, HistoryText, HistoryTarget)`、`RecordCity(...)`，以及对外 API：`api/history/AW3ChronicleApi`、`AW3BiographyApi`、`AW3GenealogyApi`、`AW3DiplomacyHistoryApi`、`AW3OfficialCareerApi`（均 `public static class`）。
**对接方式**：我们只读它的 API 做「大事记」第二来源；写方向用 `HistoryWriter.RecordKingdom/RecordCity` 反射（`kind` 用 `city_economy_role` 这类既有分类，别自造 namespace，否则它的本地化表会刷 missing text）。**收益**：玩家的史册里会出现「某国加征商税」「商队抵达」这类条目，成本极低。
风险：**低**（写史册是纯追加，失败也只是那条不出现）。

### 5.4 多人副本门
`AncientWarfare3.api.multiplayer.AW3MultiplayerReplicaScope.IsApplying`（`public static bool`）是它的全局「正在应用远端副本」标志，它自己所有补丁入口都先判这个。
**对接方式**：我方任何写 `City`/`Kingdom` 资源的补丁，开头加 `if (AW3MultiplayerReplicaScope.IsApplying) return;`。不这么做，多人下会双份结算。
风险：**中**（只在多人下暴露，单机验收发现不了 —— 必须写进门禁的形状断言或运行期日志）。

### 5.5 历史人物抽卡 / 士族门阀
`ui/windows/HistoricalFigureDrawWindow.cs` + `content/figures/`(22)。与我们无重叠（我们没有人格化角色层），不接。唯一注意：抽卡是**纯 UI 抽签 + 塞人**，不花钱；如果将来我们想做「养士成本」，这里也是一个自然的收费点，但它没有现成账本。

---

## 6 最高风险 3 项

| 排名 | 风险 | 为什么最高 | 失效表现 |
|---|---|---|---|
| 1 | **地图模式争用**（4.2） | 唯一「装上就坏」项。双方都 Prefix 同一方法并 `return false`，对方 `Priority.First` 且不认识 221，我们必输。 | 控制力地图点开「没颜色」（我方注释里已记录过同类事故的准确症状） |
| 2 | **世界时代年份轴**（4.6） | 静默型：不崩、不报错，只是某年经济整年不动或跑两次。玩家只会看到「经济停了」而不知道原因。 | 年度阶段漏跑 / 重复扣款；`rb_*_lastyear` 与 `LineageKeys.*_LAST_YEAR` 同时错位 |
| 3 | **税源双轨**（2.2 + 4.3） | 我们的国库以百万计，它的贡金上限 25 金/年、腐败以「税值=0」崩塌 —— 数值荒诞会直接毁掉两边的可信度。且它下游三条链全依赖这一个字段。 | 藩属贡金永远是 25；腐败恒为极值；政策点/科技点读数与真实经济脱节 |

附带风险（不进前三但要写进验收清单）：面板接管吞掉 AW3 的 5 个入口按钮（可见性事故，玩家会判定我们破坏了 AW3）；多人副本门未判导致双份结算（单机验收发现不了）。

---

## 7 建议实施顺序

1. **先修地图模式（独立、可单测、不依赖任何数据）** —— 换挂点或加委托（4.2）。这一步不修，后面所有验收都建立在「地图模式坏着」的环境上。
2. **建 `Aw3Adapter` + 四项探测**（4.1）：存在性、政策总闸、表就绪、`AWMapModeCoordinator.ActivePowerId()`。同时把现有 `ReportCompetingPatchers` 从「日志」升级为「能力探测」，让它输出「Zones.getCurrentMapBorderMode 上还有 AW3（Priority.First）」这类结构化结论，而不是只能人去读日志。
3. **税源桥**（4.3）：Postfix `GetTaxContribution` + `TryGetLatestCachedTaxContribution`，再按需缩放三个硬编码上限。这一步做完，腐败/贡金/宗藩三条链同时变成以我们真实税基为输入。
4. **面板共存三条**（4.4）：保留 `Tabs Right` / 走 `showStatsRows` / 保留 `showTopPartInformation`。纯改我们，风险低但玩家感知最直接，值得早做。
5. **让渡收尾**（4.7）：腐败 `Enabled=false`、赔款挂账、科技写进兼容说明。全是低风险配置级改动，可一次性收口。
6. **年份轴加固**（4.6）：先实测「世界时代切换是否重置 `Date`」，再决定是否给去重键加纪元维度。**实测优先于改代码**——如果它不重置年份，这一步可以整段砍掉。
7. **军费（可选、增量）**（5.1）：等前六步稳定后再上，因为它引入新的资金流，会污染前面建的守恒断言基线。

前五步全部是「我方单方面可完成」，不需要对方配合、不需要改对方一个字节 —— 符合只读侦察的边界。第 6、7 步需要实机数据。

---

## 8 未验证项（下一轮要看）

1. **`CityEconomyState` 的写入时机与 `Kingdom` 生命周期**：`CityEconomyService.Upsert` 在城被摧毁/易主时靠 `ZeroRealmContribution` 补零，但表里没有删除路径 —— 长局里是否会有孤儿行影响到我们的只读投影，未验证。
2. **`KingdomAnnualWorkService` 在王国被消灭时的清理**：`Pending` / `LastCompletedYear` 只有 `ClearRuntimeState`，没看到按 kingdom id 的移除；长局内存与「复活同名 id」未验证。
3. **`CityTechService` 的邻居加成与我们的贸易路线是否互斥**：它用 `NEIGHBOR_RANGE=75` 格扫邻国算加成，我们的 `CaravanEngine` 也用距离做锚点；两者同时跑的性能与语义耦合未测。
4. **`ArmyRtsContent` 与我们的 `AirmyRegistry`**：它把 `warrior_*` 系列 vanilla decision 资产替换成自己的（`InstalledDecisionAssets`），我们若也在同一批 decision 上做手脚会互相覆盖 —— 未逐条比对。
5. **50 处 `LogWarning` 与它的 `LogGate` 等价物**：它大量 `try{}catch{}` 静默吞（`CityEconomyService` 里 8 处空 catch），这意味着它的经济数据在异常时会**静默变 0** —— 我们的投影必须自带「读到 0 要不要信」的判断，不能直接采信。

---

## 9 证据索引（关键文件）

| 用途 | 文件 | 关键行 |
|---|---|---|
| 入口/补丁装配 | `ModClass.cs` | 46-132（`PatchHarmonyByClass`、`DormantPatchTypes`） |
| 年度入口 | `patch/AW_KingdomPolicyPatch.cs` | 11-34（`Kingdom.updateAge` Postfix） |
| 阶段表 | `core/policy/KingdomAnnualWorkRules.cs` | 5-35（19 阶段枚举） |
| 年度执行 | `core/policy/KingdomAnnualWorkService.cs` | 134-200（`RunStage`）、343-351（`RunStateEconomy`） |
| 城市经济 | `core/policy/CityEconomyService.cs` | 63（年度入口）、152-176（三个 getter）、663-665（`CountBuildings` 恒 0） |
| 城市职能 | `core/policy/CityEconomyRules.cs` | 68-81（`SelectRole`）、83-160（`CalculateContribution`） |
| 政策效果 | `core/policy/KingdomPolicyEffectRules.cs` | 88-102（`Resolve`、`MaximumTaxMultiplier=1.55`） |
| 政策总闸 | `core/policy/KingdomPolicyService.cs` | 220-248（`IsPolicyEnabledForKingdom` / `SetPolicyEnabled`） |
| 贡金规则 | `core/lineage/VassalFiscalRules.cs` | 23-25（三个上限常量）、66-72（`GoldTribute`） |
| 赔款 | `core/lineage/WarReparationsService.cs` | 22-84（`Process`）、120-140（CAS `Advance`） |
| 资源转移原语 | `core/lineage/WarPeaceResourceTransferService.cs` | 20-102（`TryTransferExact` / `RestoreAmount`） |
| 调粮 | `core/policy/KingdomFoodReliefService.cs` | 126-152（`TransferFood`，差分式） |
| 腐败 | `core/lineage/CorruptionService.cs` | 15-100（`OnKingdomYear`）、323-341（`FiscalPressure` 读我们关心的 tax/gold） |
| 科技扩散 | `core/policy/CityTechService.cs` | 29-47（常量）、59-84（`CanCityGrowZones`）、113-140（`OnKingdomYear`） |
| 地图模式 | `core/policy/AWMapModeMetaTypes.cs` | 5-15（210-220）、30-70（`TryAsString`） |
| 地图模式抢占 | `patch/AW_MapModeMetaTypePatch.cs` | 10（`Priority.First`）、48（`getCurrentMapBorderMode`）、104-105（无条件 `return false`） |
| 名牌压制 | `patch/AW_HierarchicalVassalMapNameplatePatch.cs` | 20-54（整段跳过 + 关 Canvas） |
| 王国窗口注入 | `patch/AW_KingdomWindowPatch.cs` | 21-53；`patch/AW_KingdomTabPatch.cs` | 19-70（5 个按钮） |
| 合成兵员账本 | `core/lineage/SyntheticMobilizationLedgerService.cs` | 19-34（记录结构）、50-53（侧车文件名） |
| 常备军拦截 | `patch/AW_StandingArmyPatch.cs` | 11-55（`newArmy` Prefix）、108-130（`checkCanMakeWarrior`） |

---

*报告完。全文基于源码只读，未运行游戏、未编译、未改动任何一方文件。*
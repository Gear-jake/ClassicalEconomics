# Civilizations 兼容性侦察（只读）

> 侦察对象：`D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3824063532`（Workshop 3824063532）
> 方法：全量源码通读（90 个 .cs，含 45 个带 `[HarmonyPatch]` 的类、103 条补丁声明）+ 资产目录枚举 + 与既有 `docs/兼容/worldfall.md` 的口径对齐。**未运行游戏、未编译、未修改任何一方代码。**

## 0. 结论先行

1. **它是"又一个完整玩法层"，不是补丁集**：90 个 .cs（约 1.05 MB 源码）、8825 张 png、15 个时代 / 6 条科技路线 / 17 个科技分类、约 45 个自建建筑资产、自建资源与配方、自建货币、公司、铁路、载具、互联网、环面世界。mod.json 写 `0.0.4`，与实际功能量严重不符 —— **不要用版本号做兼容判断**。
2. **全部类型都是 internal**（只有 `CivMod` 是 public）。编译期引用不了，唯一合规通道是 AppDomain 扫描 + 反射取 `BindingFlags.Public|Static`；这不是障碍（成员多为 public static），但**必须**按"名字 + 参数个数"容错，并配运行期断言。
3. **时代/科技/建筑解锁是一整套闭环，我方无同类物**（我方科技线已于 2026-12-04 整体删除；`Core/Tech` 与 `rb_tech*` 全库 0 引用，已核实）。裁决因此不是"夺舍 vs 让渡"，而是**这块地盘整块归它，我方只做只读消费**。
4. **三处真实冲突，其中两处会立刻出错**（不是理论风险）：
   - `Storage.InitAssets` 把**所有** `ResourceAsset.maximum` 抬到 **99999** —— 我方 `CityTreasury` 的"装不下就记账差额"与 `LedgerTransfer` 的 shortfall/bounce 遥测**当场失效**。
   - `Globe`（默认 `civ_globe=2`）patch 了 `Toolbox` 的**全部距离函数**并重连 tile/zone/chunk 邻居 —— 我方 `ControlEngine`/`CaravanEngine`/`SeaTrade` 的距离语义被静默改成环面距离，`MapBox.GetTile` 越界不再是 null。
   - `ActorTextureSubAsset.getUnitTexturePath` 双方都是 postfix：它的 `EraSkins` 会先把路径换成 `actors/civ_skins/...`，我方 `PatchCaravanStateSkin` 再做字符串手术会生成**不存在的路径** → `Actor.calculateMainSprite` 每帧空引用（正是 2026-12-01 踩过的坑）。
5. **它默认夺走原版世界时代**：`civ_lock_ages=true` ⇒ `is_world_ages_paused=true` + 强制 `world_age_id="age_hope"` + 拦 `WorldAgeManager.setCurrentAge/update` + 把 `world_ages` 窗口重定向到自己的 `WinRoute`。原版时代的 UI 与进度条从此是它的。
6. **存档零碰撞**：它全部数据在 `civ_*` 键（Kingdom/City/Actor 的 `BaseSystemData`）+ `MapStats.custom_data`（`civ_world_id`/`civ_route_pref`/`civ_rules_applied*`/`civ_era_cap`）。我方 `rb_*`/`ce_*` 与 `ce_world_id` 完全不相交，**不需要任何存档迁移**。
7. 两边都是"源码式 + 逐类 try/catch 装补丁"，容错友好：任一侧 patch 失败只跳过该类。代价是**失效静默**（它只在加载时打一行 `patches N ok, M skipped`），所以我方 `PatchRegistry` 健康表要负责我们这侧。

## 1. 对方功能清单（按系统归类 + 文件）

### 1.0 载入与骨架
| 项 | 内容 | 文件 |
|---|---|---|
| 入口 | `public class CivMod : BasicMod<CivMod>`；`OnModLoad` 依次 14 步 `Safe(...)` 初始化资产，最后 `PatchAll()` | Main.cs |
| 装补丁 | 反射扫全程序集，凡带 `[HarmonyPatch]` 的类走 `CreateClassProcessor(t).Patch()`，**逐类 try/catch**，末尾打 `patches N ok, M skipped` | Main.cs |
| 年度驱动 | `Update()` → `Sim.Update()`；年界 = `Date.getCurrentYear()` 变化，每帧只推进 2 王国 / 6 城市 / 3 氏族，逐实体用 `civ_y` 记上次结算年，补跑 `min(10, 差)` 年 | Sim.cs |
| 存档 | 无独立文件；`Persist.All()` 挂 `SaveManager.currentWorldToSavedMap` postfix，把互联网/公司/铁路/战争写进 custom_data | Persist.cs、Store.cs |
| 数据表 | `Data/techs.json`（467 KB，单行）、`Data/catalog.json`（56 KB）、`Data/names.json`（38 KB） | Db.cs |
| 本地化 | 自读 `Locales/*.json`（en/br/cz/ja/ko/pt/ru），键前缀 `civ_` | Txt.cs |

### 1.1 时代与技术（重点）
| 能力 | 实现 | 文件 |
|---|---|---|
| 15 个时代 | `Db.Eras`：paleolithic→mesolithic→neolithic→copper→bronze→iron→classical→medieval→renaissance→enlightenment→industrial→motor→atomic→space→information，各带 years 与颜色 | Db.cs、Data/techs.json |
| 科技定义 | `TechDef{Index,Id,Era,Cat,Route,Rare,Level,Base,Cost,Req[],Eff{},Unl[],Icon}`；**核心科技 = Level==1 && !Rare** | Db.cs |
| 6 条路线 | real / steam / tesla / diesel / atom / bio；17 个分类（agri,craft,metal,build,mil,naval,trans,sci,med,soc,econ,energy,comm,ind,air,comp,space…） | Data/techs.json |
| 每国状态 | `KState{Known,Found,Era,Floor,Route,Aff}`，落 Kingdom.data：`civ_tb`(base64 ulong 位掩码) / `civ_tf` / `civ_era_floor` / `civ_cur` / `civ_prog` / `civ_rate` / `civ_route` / `civ_aff` / `civ_tk` / `civ_arch` / `civ_dark` / `civ_tv`(tech 表版本戳) / `civ_era_cap`；**并把 civ_tb 镜像写进每座 City.data** | Research.cs、TechSet.cs |
| 时代判据 | `EraFraction ≥ 0.65` **且**该时代 4 个 Fundamentals 齐备才进位；`Floor` 为历史最高不回退；`Apex` = 末代且 ≥0.95 | Research.cs（Fundamentals/ComputeEra） |
| 研究速度 | `Rate = clamp(sqrt(研究力/期望)) × 图书馆/大学/实验室/学堂加成 ÷ 时代期望 × 稳定 × 氏族 × 专业对口 × 战争(0.85) × 饥荒 × 公司`，再乘配置 `civ_pace` | Research.cs:852 |
| 选科技 | 加权抽：核心×3 / 稀有×4 / 低代补偿×3+N / Fundamentals 路径×6 / 成本归一 / 路线错配×0.12 / 专业对口 / 政体与氏族倾向 / 战时军事类 +1.5 / 饥荒农业 +2 | Research.cs:797 |
| 稀有科技 | Found 位掩码 + 天才发现概率（sqrt(研究力)×0.0015 + 公司×0.004，路线对口×2，接触者×4） | Research.cs:686 |
| 技术传播 | 接触集 = 邻国 ∪ 贸易伙伴 ∪ 互联网国；成本砍到 0.55/0.7 | Research.cs:760 |
| 技术得失 | 攻城按图书馆/大学/实验室算继承概率（3%、15%+10%/座，上限 60%）；档案被毁 + 战时 → 掉最新一项；黑暗期 60 年 → 掉一项 | Research.cs:642 |
| 路线分叉 | era≥10 时按 政体 GovRoutes(17 条表) + 意识形态 + 公司支持 + 世界偏好 加权抽；11/12/13 代 35% 概率切 diesel/atom/bio | Research.cs:483 |
| 文化锁 | 把 `culture:xxx` 解锁映射到科技，并**全局关闭这些 culture trait 的随机生成、从所有 ActorAsset 的 default_culture_traits 删除** | Research.cs:49 |
| 迁移 | `Legacy.RebuildTechs` 按房级估时代，`civ_migrated2` 一次 | Legacy.cs |

### 1.2 建筑解锁与视觉（重点）
| 能力 | 实现 | 位置 |
|---|---|---|
| 自建建筑资产 | 房 `civ_house_1..10`、厅 `civ_hall_3..7` + 24 个专有（kiln/smelter/fortress/castle/military_base/aqueduct/bank/university/hospital/school/factory/oil_well/airfield/airport/radar/lab/bunker/antiair/nuclear_plant/launchpad/silo/station/metro/company_hq）+ 每 PlantDef → `type_civ_power`；`AssetManager.buildings.clone(assetId, from)`，`main_path="buildings/civ/"` | Buildings.cs:69-240 |
| 路线变体 | 每个 Variants 建筑再克隆 5 份 `_steam/_tesla/_diesel/_atom/_bio`，按国路线自动换皮 | Buildings.cs:46,157 |
| **解锁主闸** | `RequiredTech(asset)` 查 `TechOf`；`Allowed(city,asset)` = tech + MinPop + 类型特判（机场要 `feat:airline` 且 ≥10 区；电站 `Energy.NeedsPlant`；车站 `Rails.WantsStation`；地铁 `feat:metro` 且 ≥80 人；公司总部 `Companies.HqWanted`；发射台 `Space.WantsPad`；导弹井 `War.WantsSilo`；要塞 `Walls.WantsFortress`；机场 `Aircraft.WantsAirfield`） | Buildings.cs:350 |
| 材料闸 | Materials 表 + `Catchup.Has/Take`（含替代料 `civ_steel→common_metals` 等 11 条） | Buildings.cs:389、Catchup.cs:14 |
| 闸门落点 | `CityBehBuild.canUseBuildAsset`(postfix ref bool)、`hasResourcesForBuildAsset`(Finalizer)、`checkZoneClear`(postfix)、`upgradeBuilding`(prefix+postfix)、`tryToBuild`(postfix)、`execute`(postfix，两处)、`Building.canBeUpgraded`(postfix)、`Building.updateBuild`(prefix)、`BuildOrder.getBuildingAsset`(postfix 换路线变体) | Buildings.cs:539-684、Catchup.cs:184、Economy.cs:548 |
| 施工加速 | `Catchup.Boost` 按"缺几座建筑"给 1..5 倍，加快 `timer_build` 与 `updateBuild`；`Catchup.Chain` 连升 6 级 | Catchup.cs |
| 注入原版建造表 | `OrderTech` 把 21 个原版 `order_*` 映射到科技；`Link()` 把 `civ_order_*` 塞进所有 `ArchitectureAsset.building_ids_for_construction` 与 `CityBuildOrderAsset`，并给原版房/厅末端强接 `civ_house_6`/`civ_hall_3` | Buildings.cs:48,257,315 |
| 时代外观 | 8 类原版建筑（mine/mill/barracks/bonfire/stockpile/market/well/watchtower）× 15 时代，贴图 `buildings/civ/era_visuals/<family>/<era>/main_N`，patch `Building.calculateMainSprite` 直接换 Sprite；前置按科技（copper_smelting/standing_army/marketplaces/public_wells/palisades…） | EraBuildingVisuals.cs |
| 退化 | 饥荒 2 年+ / 断电按概率降房（`civ_lost_home` 情绪）；城被攻陷 `OnSacked` 一次降最多 8 座 | Buildings.cs:436 |

### 1.3 经济 / 资源 / 工业
| 能力 | 实现 | 文件 |
|---|---|---|
| 自建资源 | 20+ 个 `civ_*` 资源（textiles/clothes/bricks/glass/paper/tools/steel/concrete/powder/ammo/machinery/fuel/plastics/electronics/medicine/canned/frozen/biomass/coal/oil/uranium…），克隆 `$TEMPLATE_FOOD$` 或新建 `ResType.Strategic`，补 icon/gameplay sprite，注册进 strategic_resource_assets 与 diet_food_pools | Economy.cs:39 |
| 配方 | `Recipe{Out,OutAmount,Tech,Buildings[],Inputs[][],Amounts[],Cap,Power}`，19 条硬编码表，输入组内可替代 | Economy.cs:110 |
| 王国仓库 | `kingdom.data["civ_depot"]`：**虚拟无限字典**，绕开建筑仓库上限；城库存 >120 时一半回流仓库 | Economy.cs:392 |
| 饥荒 | `civ_famine`（食物总量 < max(3, 成人/4) 且 挨饿 > 人口/3）；饥荒停建（`CityBehBuild.execute` prefix） | Economy.cs:287,548 |
| 生产/消耗 | 采矿/伐木/制皮/石油/铀按科技产出；食物按科技×加成；燃料/煤/铀/生物质/电力按载具需求消耗，输出 `civ_fuel_ok`；药品 `civ_med_ok` | Economy.cs:304-390 |
| **实体商队** | `BehCivPlanTrade` → `Economy.PlanTrip`（选目标城/货/量，扣库存）→ 走到目的地 → `BehCivDeliver` → `Economy.Deliver`（算利润，**直接 dest.takeResource("gold", profit) → Give(home,"gold")**，散商再 `merchant.data.money += profit/5`） | Economy.cs:458-533、Behaviours.cs:162 |
| 矿业 | 屏蔽秘银/精金矿（`BehGetResourcesFromMine.getRandomAssetFromPool` postfix） | Economy.cs:535 |
| **存储体系** | `Storage.InitAssets` 把**所有** vanilla 资源 maximum 抬到 **99999**；`Multiplier` = 时代系数(1→85)×(1+建筑加成)；`BuildingHard/Soft` = 城上限/仓库数；patch `Building.addResources`(postfix 截断) 与 `hasSpaceForResource`(prefix) | Storage.cs |
| 工业 | `Industry.Process`：按国需求决定每条配方本年开工次数，电耗，产能上限 | Industry.cs |
| 基础设施 | 道路等级（`civ_road_packed/stone/macadam/asphalt/highway`、`civ_rail_bed`）替换 `TopTileType`，影响商队速度 | Infrastructure.cs |

### 1.4 货币 / 金融
| 能力 | 实现 | 文件 |
|---|---|---|
| 每国货币 | 名/符号/汇率/通胀/40 期历史：`civ_cur_name/sym/rate/infl/hist/union/reforms` | Currency.cs |
| 通胀 | 目标通胀受 纸币/战争/饥荒/稳定度/央行/计划经济 影响，随机抖动，0.4 平滑，夹 [-0.05,3] | Currency.cs:77 |
| 汇率 | `rate *= (1+增长-通胀×0.6)^yrs`，夹 [1e-4,1000]；`Exchange` 夹 [0.5,2] **进入贸易利润**；崩盘 → 改制换名；联盟内货币同盟 | Currency.cs |
| 显示 | `Format` 把金币折成本国货币；**不改任何钱包数值** | Currency.cs:163 |
| 银行 | 只有 `civ_bank` 建筑（+35% 仓储）与 `feat:central_bank`（压通胀）—— **不给利息、不放贷** | Buildings.cs、Currency.cs |

### 1.5 政治 / 政策 / 意识形态
`Politics.cs`（32 KB）：7 个阶段 `Stages = tribe,village,town,city_state,kingdom,empire,nation`；`Stability/AddStability/Support/Satisfaction/XenoMood`；17 种政体 → 科技路线偏好表 `GovRoutes`；政策组（gov/ideo/econ…，数据在 `catalog.json` 的 policies：`tribal_band`、`chiefdom`…，带 succession/elections/stage）；选举 `Candidates/Appeal`；`Opinion` 资产（`civ_bragging`、`civ_nuclear`）；**postfix `Kingdom.getTaxRateLocal` = 原值 × `Bonus.Mult(k,"gold")` 夹 [0,0.6]**（Politics.cs:733）；`Kingdom.diceAgressionSuccess` 按意识形态改侵略；`KingdomManager.makeNewCivKingdom` 初装。

### 1.6 公司
`Companies.cs`（21 KB）：跨城公司（部门/等级/所有者氏族），`Companies.Year` 年度经营，效果并入 Bonus（`ResearchBoost/RareResearch/RouteSupport`），总部建筑 `civ_company_hq`（`HqWanted`），`OnConquest` 兼并，`Ranking/Richest` 排行。

### 1.7 社会 / 职业 / 阶层
`Roles.cs` 14 个角色（Sage/Scientist/Merchant/Worker/Engineer/Driver/Pilot/Artillery/Aviator/Sapper/Servant/Ambassador…）；`Behaviours.InitAssets` 给每个角色建 `CitizenJobAsset`（`civ_role_*`），并 **postfix `CityBehCheckCitizenTasks.execute` 每年往城市 jobs 里塞槽位**；`Roles.ResearchPower/SpecialtyShare` 喂科研。`Xeno.cs`：阶层 citizen/servant/slave + 排外/废奴（`City.joinAnotherKingdom/isWelcomedToJoin/canAttackTarget` 补丁）。`Clans.cs`：氏族影响力/记忆/敌对/联姻/血统，`ClanChaosNaturalBlock.cs` 用 4 条补丁改 `ClanTraitLibrary` **全局默认特质**。`Moods.cs`：情绪库（`civ_famine` -15、`civ_pollution` -8、`civ_new_home` +8…）。

### 1.8 交通 / 载具
`Rails.cs`（城间铁路链接、里程、`WantsStation`、`Connected`、`Invest`、TrainDef 选车）；`Transit.cs`（30 KB：火车/航班/火箭/导弹/粒子视觉，贴图 `civ/transit/*`，`LaunchMissile/ConventionalMissile/Rocket/Flyover`）；`Vehicles.cs`（20 KB：自建单位资产、燃料需求、机组编制、上下车、`Cap/PerYear` 产车）；配套 `Ships/Navy/Carriers/Aircraft/Missiles/Ammo/Soldiers/Formations/Groups`。

### 1.9 军事
`War.cs`（核弹开关 `civ_nukes` **默认关**、辐射点、导弹井、SlowTick）；`Ammo.cs`（弹匣，postfix `Actor.tryToAttack`）；`Soldiers.cs`（postfix `Actor.u1_checkInside`）；`Units.cs`（载具不得当王/城主、裁剪载具决策、`ActorAvatarData.setData` 兜底）；`WallArt.cs`/`Walls.cs`（`drawWalls` 换墙贴图、边境墙 `civ_border_wall`）。

### 1.10 地理（环面世界）—— 与我方地图层正面相遇
`Globe.cs`（41 KB，43 条补丁）：`civ_globe` 0/1/2，**默认 2 = 双轴环绕（环面世界）**。

- 重连 `WorldTile.tile_left/right/up/down/neighbours/neighboursAll/world_edge`、`TileZone.*`、`MapChunk.*`。
- patch `MapBox.GetTile(int,int)`（越界改环绕）、`Toolbox.getTileAt`、`Toolbox.{DistTile,SquaredDistTile,DistVec2Float,DistVec3,SquaredDistVec2Float,SquaredDistVec3,Dist(float×4),Dist(int×4),SquaredDist(float×4)}`、`Actor.updateMovement`、`ActorMove.goTo`、`Projectile.start`、`MoveCamera.cameraToBounds`、`ZoneCamera.update`、`MapBox.generateNewMap/setMapSize/finishingUpLoading`、`TilemapExtended.addToQueueToRedraw`。
- 自写跨缝寻路 `Globe.SeamPath`；`Mirror` MonoBehaviour 建一份 `CivMirrorSprites` 精灵池（把地图镜像成球面环）。

### 1.11 视觉
`DayNight.cs`（`civ_daynight/civ_day_minutes/civ_night_strength`；patch `WorldAgeManager.getNightMod/shouldShowLights` + `QuantumSpriteLibrary.drawLightAreas`，自建全屏夜色纹理）；`Waters.cs`（水面归属/反射）；`Pollution.cs`（`civ_poll`）；`EraSkins.cs`（时代换人皮，见 §2）；`EraBuildingVisuals.cs`；`Hud.cs`（176px 小面板，`civ_hud` 默认关）；`CivProfiler.cs`（自计耗时，OnGUI 画）。

### 1.12 互联网 / 新闻 / 编年史
`Internet.cs`(38 KB) + `InternetLife.cs` + `InternetExtra.cs`(22 KB)：NPC 社交网络 —— Feed/Chronicle/趋势/粉丝/声誉，官方/个人/公司发帖，点赞、投票、地理打卡、币圈、名人、外交嘴炮；`civ_posts_year` 控频。UI 是 `WinNet.cs`（**51 KB，全模组最大文件**）。

### 1.13 UI / 窗口 / 标签
`Tab.cs` 建 `civilizations` 标签页 + 6 个按钮（tech/net/econ/world/routes/config）；`WinTech/WinNet/WinEcon/WinWorld/WinRoute`（NML AbstractWindow）；`KingdomUi.cs` 往 `KingdomWindow.showMetaRows/showStatsRows`、`CityWindow.showStatsRows`、`UnitWindow.showStatsRows` 注入行+Tooltip；`CityTechUi.cs` 往 `CityWindow.startShowingWindow` 注入 `civ_city_tech` 根；`EraLock.cs` 接管 world_ages（见 §2）；`Rules.cs` 改 world_laws；`UiKit/PhoneKit/Notify` 小件。

### 1.14 资产命名约定（实测目录）
| 类别 | 路径约定 | 例 |
|---|---|---|
| 人形皮肤 | `actors/civ_skins/<谱系>/e<1..5>/<角色>/sprites.json`；谱系 ∈ advanced、animal；角色 ∈ child/female/male/warrior/king_家族/leader_家族，家族 ∈ monarchy/republic/party/military/theocracy | `advanced/e3/king_republic` |
| 建筑 | `buildings/civ/<BuildingAsset.id>/`，路线变体加后缀 `_steam/_tesla/_diesel/_atom/_bio` | `buildings/civ/civ_house_10_atom` |
| 时代建筑外观 | `buildings/civ/era_visuals/<family>/<era>/main_N`（family 8 类，N 0..1） | `.../market/12/main_0` |
| 载具/飞行/火箭 | `civ/transit/<name>.png`（飞机带 `_shadow` 同名） | `civ/transit/plane_jet_shadow` |
| 武器 | `items/weapons/w_<itemId>` | `items/weapons/w_civ_gun_arquebus` |
| 地面 | `tiles/civ_road_*`、`tiles/civ_rail_bed` | — |
| UI | `ui/Icons/civ/<域>/<id>`，域 ∈ cfg/route/era/tech/btn/role/tab/res | `ui/Icons/civ/era/industrial` |

## 2. 与我方的重叠点

> 基线：`LedgerTransfer.Transfer` 唯一账本入口；`AnnualDispatcher` 年度管线；`Models/UnrestConfig` 配置；`Core/Compat/*` 兼容层；`CaravanEngine` 虚拟商队；`Hoi4Labels` 铭牌；`CaravanRouteOverlay` 叠加层；`Core/Tech` 已整体删除。

| # | 重叠面 | 对方 | 我方 | 性质 |
|---|---|---|---|---|
| **R1** | 年度推进 | `Sim.Update()` 由 `CivMod.Update()` 每帧调，年界 = `Date.getCurrentYear()` 变化，逐实体 `civ_y` 补跑 | `AnnualDispatcher` 挂 `MapBox.updateObjectAge` postfix（PatchAnnualEconomy） | 两个独立年界钩子，互不知情 |
| **R2** | 建筑解锁/建造闸门 | `CityBehBuild.*` 6 处 + `Building.canBeUpgraded/updateBuild` + `BuildOrder.getBuildingAsset` 全部夺舍 | **一个都不碰**（全库 0 命中，已核实） | 无目标冲突，但**行为后果**落到我方 |
| **R3** | 资源上限（最危险） | `Storage.InitAssets` 把每个 `ResourceAsset.maximum` 改 **99999**，按时代×建筑重算城硬/软上限，patch `Building.addResources/hasSpaceForResource` | `CityTreasury.Deposit` 用 `addResourcesToRandomStockpile("gold")` + 前后差值；`LedgerTransfer` 的 shortfall/bounce 依赖"装不下" | **全局资产突变**，我方"缺口"分支被抹平 |
| **R4** | 税率来源 | `Kingdom.getTaxRateLocal` postfix ×`Bonus.Mult(k,"gold")` 夹 [0,0.6] | `PatchTaxFlow` prefix `BehActorGiveTax.execute`：税 = loot × `getTaxRateLocal()`，80% 入城库 / 20% 城主提成 | **同一税基、两级改写**；上限被抬到 0.6 |
| **R5** | 商队/贸易 | 实体商：`BehCivPlanTrade/Deliver` + `Economy.PlanTrip/Deliver`，直接把目的城 gold 转给出发城 + 给散商个人钱包 money | `CaravanEngine`（虚拟：Trip 只是时间轴数据，到期走 `LedgerTransfer.Transfer` + 库存端到端） | **两套搬货同时在跑**；它的金币移动不过我方账本 |
| **R6** | 距离与地块图语义 | `Globe` 环面化：改 `Toolbox` 全部距离函数、`MapBox.GetTile` 越界环绕、重连 tile/zone/chunk 邻居 | `ControlEngine`（`Toolbox.DistTile`×2）、`CaravanEngine`（`Toolbox.Dist`×2）、`CaravanPathNE`、`SeaTrade`（`Toolbox.SquaredDist`）、`Hoi4Labels`/`CityBorderMap`（读 tile_*/neighbours） | 距离与邻接语义**被静默替换** |
| **R7** | 同一 Harmony 目标 | `ActorTextureSubAsset.getUnitTexturePath` postfix（EraSkins）；`ItemRendering.getItemMainSpriteFrame` prefix（Items.SafeSprite） | `PatchCaravanStateSkin` postfix（同一方法）；`PatchItemRenderGuard` prefix（同一方法） | **方法级正面相撞** |
| **R8** | 全局资产/规则改动 | `Research.InitCultureLock` 关掉被接管的 culture trait 随机生成 + 从**所有** ActorAsset.default_culture_traits 删除；`ClanChaosNaturalBlock` 改 `ClanTraitLibrary` 默认特质；`Rules.Apply` 一次性改 world_laws（关 rites/terramorphing/disasters_other/evolution_events/biome_overgrowth，开 gaias_covenant） | `EraEngine` 写王国特质 `era_prosperous/era_revival/era_flourishing/era_collapse` 与 Nation 特质 | 命名空间不相交（它全用 data 字典），**但世界法则被改了** |
| **R9** | 城市规模 | `City.getZoneRange`(prefix)、`Kingdom.getMaxCities`(postfix，按政治阶段夹 1..+3)、`TileZone.canStartCityHere`(prefix)、`CityPlaceFinder.*`、`BehKingCheckNewCityFoundation.*`（两处 transpiler，带 `Cities.Alone()` 自检：别人也有 transpiler 就自己让位） | 不碰这些方法；但逐城账本规模由它决定 | 数量级影响 |
| **R10** | 原版窗口 | `KingdomWindow.showMetaRows/showStatsRows`、`CityWindow.showStatsRows/startShowingWindow`、`UnitWindow.showStatsRows` 注入行 | `KingdomWindowIntegration.TryInstall()` **TOTAL_OFF**（第一行 return，连补丁都不打） | 无冲突 |
| **R11** | 市民职业 | 每角色一个 CitizenJobAsset，`CityBehCheckCitizenTasks.execute` postfix 塞槽位；`Vehicles.Fill` 征召市民当机组 | `PatchCaravanAiGuard` 已改空实现 | 目前无冲突；**若恢复实体商队会被它的 job 槽抓走** |

## 3. 每处重叠的裁决

| # | 裁决 | 依据 |
|---|---|---|
| R1 | **共存** | 两个年界钩子都是"每年一次 + 自带年戳"，互不读对方中间态。顺序不确定只带来同年内数值先后抖动。**不做桥接**。 |
| R2 | **让渡（整块归它）** | 它的解锁闸门 = 一张 `TechOf` 表 + 9 个补丁点构成的闭环，我方没有可比机制；抢过来等于重写 `Buildings.cs`。我方只需**承认"当前可建集合由它决定"**。 |
| R3 | **让渡 + 我方适配（必须改读数假设）** | `maximum=99999` 是它写在资产上的全局事实，谁回滚谁输。我方不夺回上限，而是**明确"上限不再是常数"**：`CityTreasury` 的偏差计量本身正确（不受影响），但 `LedgerTransfer.AnnualShortfall/AnnualBounces` 与 `AnnualAudit` 里"装不下说明上游算多了"这条判据**在场即失效**，必须标注，否则会把真问题读成"没问题"。 |
| R4 | **共存，但口径要记账** | 它改**税率**（0..0.6），我方改**税流分配**（80/20），两者正交可叠，我方拿到更高税基。风险是数值放大（最高 6×），`UnrestConfig` 里财富税/贫困线/基尼阈值的绝对标定被推高。裁决：保留共存，`PatchTaxFlow` 记账 note 里标注"税率来源被外部改写"，诊断输出实测 `getTaxRateLocal()` 采样。 |
| R5 | **共存，但只留一套搬货 + 一套金流记账** | 它的商队是**实体**、走 `civ_depot` 虚拟仓库、金币 `dest.takeResource("gold")` 直接搬，完全绕过我方账本；我方虚拟 Trip 必过账本。同时跑不会崩，但（a）同一城对被搬两次货、（b）我方 `MoneyFlow` 看到无法归因的金币流出。裁决：默认共存互补（它做早期近距离实体运输，我方做跨域虚拟批发），Civilizations 在场时**调低 CaravanEngine 配额或提供"仅叠加层"模式**。**不夺舍它的 BehCivPlanTrade。** |
| R6 | **我方适配（环面感知）** | `Globe` 默认开且改全局函数，我方无法让它别改。`ControlEngine`/`CaravanEngine`/`SeaTrade` **接受环面距离即真距离**（这正是环面世界的正确语义，反而更准）；但 `Hoi4Labels`/`CityBorderMap` 是平面几何，跨缝领土会被算成两块 → 需"检测到环面就把铭牌跨度按缝切分"或该模式下关铭牌。另必须核查 `CityBorderGeometry` 的边界采样是否依赖 `GetTile` 越界返回 null。 |
| R7 | **我方让位（两处都让）** | `PatchCaravanStateSkin`：`CarryVisualEnabled` 已恒 false（2026-12-01 紧急回退），本来不做事，却是唯一会造出**不存在路径**的地方 ⇒ Civilizations 在场直接不装。`PatchItemRenderGuard`：它的 `SafeSprite` 用 shotgun 贴图兜底修复，比我方"返回 null"更善意，且 Harmony 任一 prefix 返回 false 会跳过后面的 prefix ⇒ 我方让位。 |
| R8 | **共存** | 特质/法则 ID 完全不相交；它关掉的那几个 world_law 是"给长线文明让路"的合理选择，与我方自算的灾害/危机不冲突。**唯一要盯的是它全局改 ActorAsset.default_culture_traits** —— 我方若恢复文化/宗教特质必须假定这份列表已被动过。 |
| R9 | **共存** | 城数与地块范围被压小（`civ_zone_range=3`、`civ_max_cities=5`）⇒ 逐城账本规模更小、年度结算更快，对我方只有正面影响。但两个 transpiler 带 `Cities.Alone()` 自检 ⇒ **这两个方法是我方禁用目标**（谁先 transpile 谁逼它让位，且静默）。 |
| R10 | **共存** | 我方已从原版窗口撤出（TOTAL_OFF），它注入的行撞不到我方。 |
| R11 | **共存 + 预留护栏** | 当前商队虚拟，无冲突。纪律：**若恢复实体商队，必须同时拒绝它的 `civ_role_*` job 槽**（它每年重塞，我方要挂在它之后或按 `Roles.Of(a)` 反制）。 |

**总口径**：时代/科技/建筑/货币/公司/铁路/载具/互联网 —— **整块地盘归它**；我方只保留"钱从哪来、钱去哪了"这条账本主线，并把它抬高的资源上限、改写的税率、环面化的距离当成**环境事实**适配，而不是抢回来。

## 4. 具体接入点

### 4.1 探测层（Core/Compat）
| 位置 | 改动 | 风险 |
|---|---|---|
| `Core/Compat/ExternalMods.cs:7` 的 `enum ExternalMod` | 加 `Civilizations = 4` | ⚠️ **同文件 :57 的 `private static readonly string[] _health = new string[4]` 是按枚举下标写的，加值会 `IndexOutOfRangeException`**。必须同时改成 `new string[5]` 或 `Enum.GetValues(typeof(ExternalMod)).Length`。 |
| `Core/Compat/ExternalMods.cs:16` 的 `enum Cap` | 建议加 `CivilTech = 6`、`CivilBuilding = 7` | 加值安全（各 adapter switch 都有 default）。 |
| `Core/Compat/CompatMode.cs:79` 的 `Known[]` | 加 `new Signature { Label = "Civilizations", Tokens = new[] { "agriche_civilizations", "civilizations", "3824063532" } }` | 它与现有三家不互斥，**不要把语义并进 `Active`/`DujActive`**（`Active` 只认帝盒是 2026-10-24 P0 的既定纪律）。需要**独立模式位**。 |
| `CompatMode.cs:65-67` | 若要 `SigCiv` 下标，注意 `SigEc/SigDuj/SigEmw` 是硬编码；`_hit` 用 `Known.Length` 自动扩容，安全 | — |
| `EconomyModMain.cs:610` | 注册 `new CivilizationsAdapter()` | — |
| `Core/Compat/Adapters.cs` | 新增 `CivilizationsAdapter : IExternalMod`：Present 走 `ModPresence` 风格的程序集简单名扫描（**不 Assembly.Load、不 Type.GetType**，与既有纪律一致）；`Has(Cap)` 返回 CivilTech/CivilBuilding = true | 程序集简单名未实测：NML 把 Code/*.cs 编成 DLL，名字极可能是 `Civilizations`，但**必须实机打日志确认**，不要写死单一候选。 |

### 4.2 只读数据桥（建议新增 `Core/Compat/CivMetrics.cs`）
拿到 Type 后按"名字 + 参数个数"反射，全部 try/catch 返回 false（fail-soft，与 CompatMetrics 同款）：

| 语义 | 目标 | 签名 | 用途 | 风险 |
|---|---|---|---|---|
| 时代 | `Civilizations.Research` | `public static int Era(Kingdom)` / `Era(City)` | 按时代调参（税负/工资/物价基准） | Kingdom 必须 isCiv()，否则返 0 |
| 时代进度 | 同上 | `public static float EraFraction(Kingdom,int)` | HUD 显示 | — |
| 拥技 | 同上 | `public static bool Has(Kingdom,string)` | 判定"该国是否已有纸币/铁路/央行" | 技术 id 是字符串，随它版本漂移 ⇒ 断言 + 缺省 false |
| 特性 | 同上 | `public static bool HasFeature(Kingdom,string)` | `feat:currency / paper_money / central_bank / airline / metro` | 同上 |
| 政治阶段 | `Civilizations.Politics` | `public static string Stage(Kingdom)` / `public static float Stability(Kingdom)` | 喂政体/稳定度叙事 | — |
| 货币 | `Civilizations.Currency` | `Name/Rate/Inflation/Format(Kingdom,float)` | 面板显示本国货币 | Format 只影响显示 |
| 饥荒 | `Civilizations.Economy` | `public static bool IsFamine(City)` | 与我方粮食危机去重 | — |
| 公司 | `Civilizations.Companies` | `Active()` / `Ranking(int)` | 排行榜联动 | 返回自定义类型，只能当 object 反射取字段 |

**不要读**：`Research.Known` / `TechSet`（内部位掩码，读它 = 绑死它的 tech 表序号）。

### 4.3 年度桥
在 `AnnualDispatcher` 加一个**只读采样阶段**（建议排 `TaxAi` 之前，因为它读税负）：
- 每国每年取一次 `Era/Stage/Stability`，存我方自己的缓存（**不写它的 civ_* 键**）；
- 缓存键用 `kingdom.data.id`，年戳用我方年号（两边年戳独立，互不覆盖）；
- 拿不到（模组不在/反射失败）⇒ 缓存留空、下游走"无时代"分支，**零行为差异**。

### 4.4 我方必须让位的两处补丁（可直接落地）
| 补丁 | 改法 | 理由 |
|---|---|---|
| `Core/Patches/PatchCaravanStateSkin.cs:19 TryInstall()` | 开头加：Civilizations 在场即 `return`（走 `ExternalMods.Has(ExternalMod.Civilizations, Cap.CivilTech)`） | 它的 EraSkins 会把结果换成 `actors/civ_skins/...`，我方随后 `Replace("male","male_2")` 造出**不存在**的路径 ⇒ `Actor.calculateMainSprite` 每帧空引用（2026-12-01 同类事故）。且我方开关已恒 false。 |
| `Core/Patches/PatchItemRenderGuard.cs:29 TryInstall()` | 同上，在场不装 | 它的 SafeSprite 用 shotgun 贴图兜底；两个 prefix 同点，任一方返 false 会压掉另一方。 |
| `Core/Patches/PatchTaxFlow.cs` | 不跳过，但记账 note 标注"税率来源被改写" | 见 R4 |

### 4.5 硬红线（写进纪律，避免以后踩）
1. **资产 id 禁止以 `civ_` 开头**：`EraSkins.Kind()` 的判据是 `s.id.StartsWith("civ_")` ⇒ 会被当"动物谱系"去套 `actors/civ_skins/animal/...`，套不上就 fallback、套上了就长错样子。（我方前缀 `ce_`/`rb_` 安全。）
2. **单位资产 id 不要撞它的 `Db.UnitById`**（`catalog.json` 的 units[].id）：`Vehicles.IsVehicle(a)` 就查这张表，撞了会被当载具（禁当王/城主、被裁决策）。
3. **不要 transpile `CityPlaceFinder.startWave` / `BehKingCheckNewCityFoundation.startWave`**：它的 `Cities.Alone()` 检测到别人的 transpiler 会**静默让位**。
4. **不要写它的 `civ_*` 键**（civ_tb/civ_era_floor/civ_depot/civ_cur_*/civ_route 等），也不要往 `MapStats.custom_data` 写非 `ce_` 前缀。
5. **不要回滚 `ResourceAsset.maximum`**：谁最后写谁赢，回滚会造成两边认知不一致。
6. **不要给它的 internal 类型打补丁**（`Research.Learn`、`Politics.Year`…）：它是源码模组，每次更新方法体都可能变，失效是静默的。

## 5. 特殊玩法对接

### 5.1 Worldfall 三方关系（"Worldfall 模型命名约定"的准确答案）
Workshop 里实际是**三个模组**，不是两个：

| 模组 | 目录 | 性质 |
|---|---|---|
| Civilizations | 3824063532 | 源码模组（本文对象） |
| Civilizations Worldfall Bridge | 3842043182 | **编译期依赖 Worldfall** 的 DLL，`Dependencies: [s3cond2.worldfall, AGRICHE_CIVILIZATIONS]`；补丁族 `BuildingAssetPost/BuildingPost/PersonPost/HumanoidPost/BoatPost/CreaturePost/TransitDraw.Post`，只做"选模型 + 驱动画" |
| Civilizations — Worldfall 3D | 3841943922 | **纯模型包**：`Code/Pack.cs` 只有 13 行空壳（NML 只列有代码的模组），内容在 `Worldfall/models/*.glb`（实测 **676 个**，描述写 769） |

**Civilizations 本体没有任何 3D 资产**（全库 0 个 .glb/.gltf/.fbx/.obj、无 worldfall.json），所以"模型命名约定"落在**模型包与 Civilizations 资产 id 的映射规则**上。实测 676 个 glb 的命名家族：

| 家族 | 数量 | 命名规则 | 对应 Civilizations 侧 |
|---|---|---|---|
| 建筑 | 322 | `<BuildingAsset.id>.glb` | `Buildings.Register` 的 assetId；路线变体带后缀（`civ_airport_atom`）；房屋多格变体 `civ_house_10_atom_variant_1/2` |
| 载具（动物谱系） | 160 | `animal_<UnitDef.id>.glb` | `catalog.json` 的 units[].id；`animal_` 前缀镜像 `civ_skins/animal` 谱系 |
| 人物 | 141 | `person_<ActorAsset.id>.glb`（如 `person_civ_sol_archer`） | 它的士兵/角色资产 |
| 交通元素 | 35 | `animal_civtransit_<sprite名>.glb` | `civ/transit/*.png` 的文件名（air_missile / maglev_loco…） |
| 手持武器 | 18 | `held_<itemId>.glb`（如 `held_civ_gun_arquebus`） | `AssetManager.items` 的装备 id（civ_gun_*），与 worldfall.md §4.2 记的 `held_` 约定一致 |

**约定要点（对我方有约束的三条）**：
1. **不另起命名**：模型名 = 资产 id 直译，**不按时代/路线另建目录**（时代差异靠 Civilizations 自己那套 2D `era_visuals`，3D 侧只按 id 取）。所以"给 Civilizations 内容补模型"的前提是**先有对应资产 id**。
2. **前缀只表达谱系**：`animal_` = 非 advanced 谱系（`civ_skins/animal`）、`person_` = 人形、`held_` = 手持、`_variant_N` = 多格建筑变体、`_<route>` = 路线变体。没有"作者前缀"这一层。
3. **它不吃我们的东西**：模型包只认 Civilizations 的 id，我方 `ce_*` 资产不会被 3D 化也不会被误吃。反过来，**我方若给自定义资产配 3D 模型，必须放自己的 pack**（`Worldfall/models/<我方资产 id>.glb`），不能塞进这个包（会随它更新丢失）。

**三方共存姿态**：它把 Civilizations 的 2D 精灵换成 3D 网格后，我方 `Hoi4Labels`/`CityBorderMap` 在 3D 下本就让位（`SmoothBorderMapInstaller` 已有"3D 下不生效"）。**新增风险**：Civilizations 的 `Globe`（环面）与 Worldfall 的 3D 世界是**两套互不知情的坐标修辞**，同开会得到"环面 + 3D 网格"的复合几何，Bridge 的 MeshInstance 按世界坐标定位，接缝处模型会错位 —— 这条**只能实机看**，催见 §6。

### 5.2 时代演化的"对外表现"可以怎么用
它给了三个天然接口，我方**只读**即可拿到高质量叙事素材：

| 我方功能 | 可接的时代信号 | 用法 |
|---|---|---|
| 王国面板"时代"行（若日后加） | `Research.Era/Stage/EraFraction` + `Db.EraName(era)` | 展示"该国时代 + 领先者进度" |
| 面板"货币"行 | `Currency.Name/Rate/Inflation/Format` | 金币折本国货币显示（它已有 40 期汇率史） |
| 事件/报纸（`EventNewspaper`/`WorldNewsWatcher`） | `Internet.Chronicles`、`Politics.Stage` 跃迁 | **注意**：它自己就有完整"互联网"（NPC 社交网 + 编年史 + 报纸 UI）。我方 WorldNewsWatcher 与它在"新闻"上**同题**，裁决：**共存但分层** —— 我方只写经济新闻（价格/危机/破产），它写社会新闻（技术/选举/战争嘴炮），互不抓取对方事件流，避免同一条新闻两次上屏。 |
| 税率/工资基准 | `Research.Era` | 按 Era 分档调参即可，**不复制**它的 `Bonus` 曲线（那是它的内部口径） |

### 5.3 它自带的"特殊玩法"清单（我方不该重复造）
- **催更式传播**：接触国越多科技越便宜（成本 0.55×）、稀有发现概率 4×。
- **黑暗时代**：无图书馆/大学/实验室 + 长期无研究力 ⇒ 60 年后掉一项科技。
- **技术失窃**：攻城按图书馆/大学数量概率继承对方科技（带 Internet.OnTheft 叙事）。
- **路线分叉**：同一个"工业时代"在 steam/tesla/diesel/atom/bio 五条路上给出完全不同的外观与载具。
- **公司政治**：公司提供科研/路线支持，能左右国家走哪条科技路线。
- **环面世界**：地图上下左右相接，跨缝寻路（`Globe.SeamPath`）+ 跨缝镜像渲染（`Mirror`）。
- **复古还原**：屏蔽秘银/精金矿、关掉 `world_law_evolution_events` 等 —— 它明确要跑"人类文明长线"而非常规奇幻沙盒。

## 6. 待实机确认（静态读不出来的）

1. **程序集简单名**：NML 运行时编译产物的 AssemblyName（`Civilizations`? `AGRICHE_CIVILIZATIONS`?）。`CivilizationsAdapter.Present` 必须多候选 + 打日志。
2. **`PatchCaravanStateSkin` 与 `EraSkins` 的 postfix 顺序**：结论是"让位"所以不依赖顺序，但要验证"Civilizations 在场即不装"这条分支真的走到（启动日志一行）。
3. **`Globe` 环面下铭牌/边境的实际表现**：跨缝领土是否被算成两块、`CityBorderGeometry` 的越界采样是否还吃得到 null。
4. **`maximum=99999` 之后的经济量级**：`UnrestConfig.CycleGiniHigh=0.60` 等阈值是否要按新上限重标定；`AnnualAudit` 的短差判据要在日志里显式标注停用。
5. **`Kingdom.getTaxRateLocal` 的实际分布**：采样 10 国 10 年，确认 0.6 上限是否真被摸到（决定 `PatchTaxFlow` 要不要加兜底税率）。
6. **它与 Worldfall 同开时的复合几何**：环面 + 3D 网格在接缝处是否错位。
7. **`civ_lock_ages=false` 时的行为**：原版时代恢复，它自己的时代轴与 vanilla 时代轴**并存**；任何读 `world_age_id` 的逻辑会看到两个来源（我方目前不读，半径安全）。
8. **`Compile Mod Civilizations` 耗时**：90 文件 + 8825 png 的源码模组每次启动都编译，与本项目 `LoadFrameBudget` 首屏预算叠加后的延迟未测。

---

### 附：取证位置
- 对方：`Code/{Main,Sim,Research,TechSet,Db,Buildings,Catchup,Storage,Currency,Politics,Companies,Roles,Behaviours,Economy,Globe,EraLock,EraSkins,EraBuildingVisuals,Items,Cities,Tab,Rules,Persist}.cs`、`Data/{techs,catalog}.json`、`default_config.json`、`mod.json`
- 我方：`Core/Patches/PatchAnnualEconomy.cs`、`Core/NewSystems/AnnualDispatcher.cs`、`Core/Treasury/{CityTreasury,LedgerTransfer}.cs`、`Core/Patches/{PatchTaxFlow,PatchCaravanStateSkin,PatchItemRenderGuard}.cs`、`Core/Compat/{ExternalMods,CompatMode,Adapters,Capabilities,ModPresence}.cs`、`Core/Integration/{ITreasuryPort,IntegrationRegistry}.cs`、`Core/Trade/CaravanEngine.cs`、`Core/PatchInstaller.cs`、`EconomyModMain.cs`、`docs/兼容/worldfall.md`
- Worldfall 侧：`3842043182/mod.json`、`3841943922/{mod.json,Code/Pack.cs,Worldfall/models/*.glb}`（按文件名统计 676 个）

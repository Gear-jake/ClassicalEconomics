# 近代战争 Re-EarlyMordenWar · 只读兼容侦察（枪炮 / 弹药 / 装备管线 + transpiler）

> 对象：`D:/Program Files (x86)/Steam/steamapps/common/worldbox/mods/Re-EarlyMordenWar`，命名空间 `Early_Modern`，**954 个 .cs**，目录里是 `mod.json.close`（NML 视为停用），源码完整可读。
> 分布：Politics 225 / **Warfare 210** / UI 159 / Economy 116 / Industry 77 / Simulation 51 / Naming 35 / Revolution 27 / Content 21 / Core 12 / Health 7 / History 5 / Utilities 5 / ArtIntegration 3 / Culture 1。
> Harmony 规模：**312 个文件**带 `[HarmonyPatch]`，入口是 `Core/Main.cs:246` 的 `new Harmony("Early_Modern_War.Neo").PatchAll(...)`（特性式全程序集）。
> Transpiler 只有 **10 个文件**，逐个列在 §4.2。
> 我方基线：账本唯一入口 `LedgerTransfer.Transfer`、年度管线 `AnnualDispatcher`/`AnnualStageTable`、`Models/UnrestConfig`、`Core/Compat`、商队 `CaravanEngine`（虚拟）、`Core/Map/Hoi4Labels`、`UI/CaravanRouteOverlay`。**科技线已于 2026-12-04 整体删除**，`Core/Tech/` 现为空目录、全仓无 `TechLine` 活代码（只剩 `tools/` 里的清理脚本与 docs）。
> 标注：`[已核实]` = 直接读到代码；`[推断]` = 由代码推出的运行时后果，未实机验证。

---

## 0. 结论

1. **它不是"战争模组顺手带点装备"，而是一条完整的物理军备链**：工厂 → 军品资源（`ResourceAsset`）→ 军械库库存 → 真实 `Item` 实体 → 士兵携行弹药 → 射击时按发消耗。三段都有独立存档键与季度结算。
2. **这条链完全不依赖我们的科技线**。它的门槛全部是 `MoreCultureTech.HasTech(kingdom, id)`（它自己的 770 行科技树 + `TechnologyCatalog`）。我们删掉科技线这件事，对它的军备管线**零影响** —— 它自带时代轴（`primary_industrialization` → `bessemer_steel` → `minie_rifle` → `breechloading_rifle` → `bolt_action_rifle` → `maxim_machine_gun`）。`[已核实]`
3. **但我们的装备发行方式与它正面相撞，且是静默错误**：`Core/SpendingEngine.cs` 的三档掷装备直接读 `AssetManager.items.equipment_by_subtypes` 全池；它的制式枪就注册在 `em_firearm` 子类型、且 `is_pool_weapon = true`（`Content/MoreItems.cs:143,154`）。⇒ 我们会把它的栓动枪/马克沁随机发给任何单位，**绕过它的科研门槛、不带弹药配额、不进它的军械库账**。这不是风格分歧，是必须栅掉的错发。`[已核实 + 推断]`
4. **裁决主轴：装备的"发行权"整体让渡给它，我们只保留"钱的出口"。** 它已经给外部留了付费口 —— `MilitaryIndustry.EquipFromBlackMarket(actor, seller, premium, Func<float> account, Action<int> spend, out int bill)`。我们的 `LedgerTransfer` 从 `spend` 进，`account` 读余额，账仍是我们的三层守恒账，装备是它的真实库存。`[已核实]`
5. **它的弹药系统靠 transpiler 换指令对实现**（`ProjectileManager.spawn` + `Projectile.getLaunchAngle` 相邻两条）。失配时只 `LogWarning` 就放行 ⇒ 弹药变纯装饰、游戏照跑、门禁全绿。凡接入它的弹药，必须自带一条运行期断言（§4.3）。`[已核实]`
6. **它最脆的一处是 `Actor.b6_updateAI` 的硬编码指令下标**（`code[22] / code[23]`）。它用 `code.Count != 25` 做形状兜底，一旦有别的 transpiler 插在前面就退化（不崩，但 duties 仲裁失效）。**我们不要碰 `b6_updateAI`**，这一条与既有纪律一致。`[已核实]`
7. **表现层它有三处夺舍会直接杀掉我们的铭牌**：`QuantumSpriteLibrary.drawArmies`、`NameplateLibrary.actionArmy`、`NameplateLibrary.actionKingdom` 在被它接管时前缀返回 `false`。我们的 `PatchArmyLabel` 正是挂在 `drawArmies` 上的 **Transpiler** ⇒ **永不执行**，且不报错、不崩、无日志。与外交大修 `draw_call` 替换是同一失败模式。`[已核实]`
8. **征兵链路它拦了两个原生入口**：`City.makeWarrior` 前缀（设职业后 `return false`）+ `Actor.setProfession` 前缀（装备不足 `return false`）。我们 `Core/Military/ArmyCommands.cs:62` 直接调 `city.makeWarrior(a)` ⇒ 会被改道进它的征募流程，缺装备时**静默失败**（我们以为征到兵，实际没有）。`[已核实]`

---

## 1. 对方功能清单（按系统归类）

### 1.1 军备生产（工业侧，枪炮的"上游"）

| 功能 | 做法 | 文件 |
|---|---|---|
| 12 类军品资源 | 全部是原生 `ResourceAsset`（`ResType.Strategic`），带 `money_cost`：黑火药 8 / 枪弹包 12 / 炮弹 14 / 燧发步枪 38 / 米涅 56 / 野战炮组 140 / 龙骑兵装备 90 / 后装枪 96 / 精钢机件 16 / 栓动枪 128 / 马克沁机枪组 360 / 机枪弹链 240 | `Economy/MilitaryIndustry.cs:8-62` |
| 军品清单常量 | `Musket=emw_musket_crate`、`Rifle=emw_rifle_crate`、`Gun=emw_gun_carriage`、`Cavalry=emw_cavalry_kit`、`Powder=emw_gunpowder`、`Cartridges=emw_cartridges`、`Shell=emw_cannon_shot`、`BreechRifle=emw_breech_rifle_crate`、`Steel=emw_precision_steel`、`BoltRifle=emw_bolt_rifle_crate`、`Maxim=emw_maxim_kit`、`MachineGunAmmo=emw_machinegun_ammo` | `Economy/MilitaryIndustry.cs:8-12` |
| 需求模型 | 按 `PlanningTroops(city)`（常备=max(实战兵, 人口/40)）× 科技档位，和平期 ×0.7；`Demand(city, good)` 逐货品 | `Economy/MilitaryIndustry.cs:85-124` |
| 产线选择 | 一般军用工厂可选：配件/精钢/步枪/炮组/弹药/骑兵装备；贝塞麦后开第二线；换产不清额度 | `Industry/ArmamentWorks.cs`、`Industry/FactoryGoods.cs` |
| 采购入库 | 公营走政府库存，私营须政府付费采购才入库（不挪用私人库存） | `Economy/MilitaryIndustry.cs:63-75` |
| 军械库迁移 | 旧档 `emw.camp.kit.*` / `emw.camp.shells` 键迁成真实资源，幂等标记 `emw.arsenal.migrated` | `Economy/MilitaryIndustry.cs:68-75` |

### 1.2 装备发行（枪炮的"中游"，与我最正面相撞）

| 功能 | 做法 | 文件 |
|---|---|---|
| 制式装备资产 | `Weapon(id, range, damage, reload, sprite)` 克隆 `ArmsPolicy.Musket`，`is_pool_weapon=false`、`can_be_given=false`、`equipment_subtype="emw_issued_equipment"`、不进知识窗/编辑器 | `Warfare/NapoleonicForces.cs:141-151` |
| 具体资产 | `Gun=emw_field_gun`(26 格/76 伤/8s)、`Carbine=emw_dragoon_carbine`(11/30/3.8s)、`Sabre=emw_dragoon_sabre`(克隆 `sword_iron`) | `Warfare/NapoleonicForces.cs:127-131` |
| 步兵制式枪 | `em_firearm` 子类型 + `is_pool_weapon=true`（**这条让它进了我们的分档池**）：燧发 `emw_flintlock_musket`、米涅 `emw_minie_rifle`、后装 `emw_breechloading_rifle`、栓动 `emw_bolt_action_rifle`、马克沁 `emw_maxim_gun` | `Content/MoreItems.cs:143,154` |
| 火器分类打标 | `FirearmClasses.Set(asset, Flintlock/Rifle)`，标签是"资产侧表"不是原版字段（原版 `ItemAsset` 没有任意自定义字段） | `Content/FirearmClasses.cs:10-24`、`Content/MoreItems.cs:89,107,117,130` |
| 装备等级梯队 | `ShoulderArmsRules.Rank(id)`：燧发 1 / 米涅 2 / 后装 3 / 栓动 4，其余 0 | `Content/ShoulderArmsRules.cs:6` |
| 原生打造改道 | Prefix 抢 `ItemCrafting.craftItem`（`Priority.First`）：有 `primary_industrialization` 且是本国公民在自己城里 ⇒ 直接从军械库发制式枪（`MilitaryIndustry.Equip`），否则回落原版 | `Content/ArmsPolicy.cs:38-49` |
| 城市存货配发改道 | Prefix 抢 `City.giveItem`：不降级、不重复换好枪，按 `ShoulderArmsRules.Rank` 取最优，旧枪回城 | `Content/ArmsPolicy.cs:51-73` |
| 枪械服役期 | 十年配发周期，服役日存原生 `Item.data`；到期才换，缺货/作战/不在合法补给点则保留旧枪 | `Warfare/FirearmService.cs`、`docs/FIREARM_INDUSTRY_049.md` |
| 黑市 / 缴获 | `EquipFromBlackMarket(...)` / `EquipCaptured(...)` | `Economy/MilitaryIndustry.cs:308,346` |
| 专门兵种发行 | 炮兵 / 龙骑兵 / 机枪组：从军械库取 kit，配 `createNewWeapon`，同时扣 1 包枪弹 | `Warfare/NapoleonicForces.cs`、`Warfare/MachineGunCorps.cs` |

### 1.3 弹药（枪炮的"下游"，transpiler 密集区）

| 功能 | 做法 | 文件 |
|---|---|---|
| 携行枪弹 | 每人 `Load{Rounds, Pending, SavedRounds}`，上限 `ArsenalRules.CarriedRounds=36`，一包 12 发 | `Warfare/SmallArmsAmmunition.cs`、`Economy/ArsenalRules.cs:6` |
| 存档键 | `emw.smallarms.rounds`（int，clamp 0~36），`SaveManager.saveMapData` 前缀 `Flush()` | `Warfare/SmallArmsAmmunition.cs:33,242` |
| 射击扣弹 | transpiler 把原版的 `spawn + getLaunchAngle` 换成 `RangedDischarge.Launch`，在 spawn 前 `ReserveRound`，spawn 失败则 `SettleRound(false)` 退票 | `Warfare/RangedDischarge.cs:161-204` |
| 打空转刺刀 | `getWeaponAsset` / `getWeaponTextureId` Postfix：打空后只许龙骑兵拔马刀，步兵保持带刺刀的步枪（stats 改 1.6 格/18 伤/0.65s） | `Warfare/SmallArmsAmmunition.cs:228-241` |
| 补给取弹 | 按每包 12 发从真实库存扣，校验控制权/距离/路线 | `Warfare/SmallArmsAmmunition.cs`（`RefillUndergroundQuarterly`） |
| 机枪弹链 | 120 发/链，训练取 2 链=240 发，每发消费 1，六发点射后停 2.2s | `Warfare/MachineGunAmmunition.cs`、`docs/MACHINEGUN_AMMUNITION_051.md` |
| 舰炮炮弹 | 单独 `NavalShells.Load`，`boat_cannonball` 的 projectile 被换成野战炮的 | `Warfare/NavalShells.cs:26` |
| 单位窗显示 | Postfix `UnitWindow.showStatsRows` 追加"随身枪弹 N/36发" | `Warfare/SmallArmsAmmunition.cs:248-258` |

### 1.4 战斗与战术

`Warfare/` 210 个文件。要点：线列/散兵战术（`NapoleonicTactics`、`NapoleonicBattlePlan`）、炮兵（`ArtilleryFireControl`/`ArtilleryBlast`/`ArtilleryStructures`）、机枪组（`MachineGunCorps`）、战壕（`EarlyFieldworks`）、士气（`CombatMorale`）、刺刀冲锋（`NapoleonicForces` 的 `ChargeDistance=18/ChargeRelease=26/MeleeDistance=3`）、战役与补给（`CampaignMarch/Supply/Transport/Command`）、攻城（`CitySiege`）、海军（`NavalCombat`/`NavalShells`）、战报（`BattleTracker`）、老兵/軍官（`ArmyVeterancy`/`OfficerAppointments`）、时代压制（`WeaponEraAdvantage`：现代武器打传统武器伤害 ×2，封顶 `2147483520f`）。
时代判定不读国家年龄，读**实际装备 id**：`WeaponEraRules.Modern(id)` 白名单 21 个 id（含原版 `pistol/grenade/machineGun/shotgun` 与 `_dwarvesCraft` 变体）。`[已核实]`

### 1.5 政治 / 革命 / 外交

`Politics/` 225 文件（政党、选举、内阁、合法性、政策 10 类、附庸第二套、殖民、分离主义、监狱…）、`Revolution/` 27 文件（革命组织、街头冲突、国民自卫军、政治保卫）、`Warfare/WarNegotiation.cs`(1568 行)+和约/单独媾和。这部分与 `docs/分析-外交大修与近代战争经济系统.md` 已对过账，本文不重复。

### 1.6 表现层（铭牌 / 地图 / UI）

| 功能 | 做法 | 文件 |
|---|---|---|
| 军队铭牌 | `drawArmies` 前缀 `!Ready` 时放行原版，`Ready` 时**整段接管**（自绘旗/兵种/数字） | `UI/ArmyMapPlates.cs:108` |
| 军队名 | `NameplateLibrary.actionArmy` 前缀同理 | `UI/ArmyMapPlates.cs:110` |
| 国名铭牌 | `NameplateLibrary.actionKingdom` 前缀返回 `false`，按领地形状逐字排弧形国名 | `UI/TerritoryNames.cs:125-138` |
| 王朝头像 | `drawKings`/`drawLeaders` 前缀 + `drawLeaders` transpiler（`Actor.isKing` → `HasNationalHead`） | `UI/MapGovernmentHeads.cs:43-78` |
| 战场标记 | `drawBattles` 前缀（主题地图时放行）+ transpiler（`BattleContainer.isRendered` → `KeepNativeBattleMarker`） | `UI/ArmyMapPlates.cs:112-129` |
| 聚居点标注 | `SettlementLabels` MonoBehaviour | `UI/SettlementLabels.cs` |
| 地名排除 | `MapNameExclusion` 供铭牌避让 | `UI/MapNameExclusion.cs` |
| 侧栏/窗口 | `CityDossierWindow`、`HeadquartersWindow`、`EconomyWindow`、`WarHistoryWindow` 等 20+ 窗口 | `UI/`、`Core/Main.cs:199-233` |

### 1.7 科技（它的，不是我们的）

`Content/MoreCultureTech.cs` 770 行：`TechDef` 表（`TechnologyCatalog.All`）、`HasTech(Kingdom, string)`、`Eligible`（前置+工业门槛+时代）、人口闸 `emw.industry.population_gate`、`emw.tech.<id>` 键、位图快照。研究速率受 `emw.research_rate` 滑条（0~5，默认 1）。`[已核实]`

---

## 2. 与我方的重叠点

| # | 重叠域 | 我方 | 对方 | 性质 |
|---|---|---|---|---|
| R1 | **装备发行** | `Core/SpendingEngine.cs`：`EnsureItemPools` 按 `equipment_value` 分三档 → `CraftTiered` 掷档 → `GenerateAndEquip` 凭空生成并穿戴（`SpendKind.BuyWeapon/CraftArsenal/WholesaleWeapons`） | `MilitaryIndustry.Equip` / `ArmsPolicy` 两道前缀：真实库存 + 科技门槛 + 弹药配额 | **直接对撞**：同一批 `EquipmentAsset` 池，两套规则 |
| R2 | 装备池污染 | 池 = `AssetManager.items.equipment_by_subtypes` 全量，只要 `equipment_value>0 && base_stats!=null` | 制式枪注册进 `em_firearm`，`is_pool_weapon=true` | **它的枪进了我们的三档池** |
| R3 | 弹药 | 无（我们不实现弹药） | 36 发携行 + 逐发扣减 + 补给 | 单侧，无冲突 → 但我们发的枪不带弹 |
| R4 | 征兵 | `Core/Military/ArmyCommands.cs:62` 调 `city.makeWarrior(a)` | 前缀拦 `City.makeWarrior` + `Actor.setProfession`（装备不足即拒） | **改道 + 静默失败** |
| R5 | 军队铭牌 | `Core/Patches/PatchArmyLabel.cs`：`drawArmies` 上的 **Transpiler** + `DebugConfig` 前缀 | `drawArmies` 前缀在 `Ready` 时返回 `false` 整段接管 | **夺舍 → 我方永不执行** |
| R6 | 军队名 | 同上（同一 Transpiler 改的是 nameplate 文本） | `actionArmy` 前缀返回 `false` | 同上 |
| R7 | 国名铭牌 | `Core/Map/Hoi4Labels.cs`（弧形逐字、按连通领土约束宽度）+ `Core/NameplateGdp.cs`/`PatchNameplateGdp` | `actionKingdom` 前缀返回 `false`，自家弧形逐字国名 | **两套同形机制** |
| R8 | 渲染批次 | `Core/Patches/PatchItemRenderGuard.cs`：`ItemRendering.getItemMainSpriteFrame` 前缀（空贴图兜底） | `Simulation/RenderBatch.cs`：`ActorManager.precalculateRenderDataParallel` **transpiler** 改批大小 256→64/128 | **不同方法，同一帧同一 Parallel.For 链**：前缀（我方）与 transpiler（它方）互不冲突，但都在这条链上 |
| R9 | 装备手部渲染 | 我们的 13 件自定义装备曾缺手部贴图 → `PatchItemRenderGuard` 兜底（`UnrestConfig:492` 已把自定义装备线关掉） | `TroopSprites` 559 行 + `SpriteTextureLoader` 自建兵种精灵、`has_avatar_prefab` 一类字段 | 共存，但要先探活（我方纪律已记） |
| R10 | 科技 | **已删除**（`Core/Tech/` 空） | 完整 770 行科技树 + 时代轴 | 让位成本为零，反而是接入前提 |
| R11 | 军饷 | `Core/Military/ArmyRegistry.cs`（军衔/军饷） | `PublicFinance.Pay`、`emw_army_wage` 欠饷日志、兵变 | 双份钱（R6 报告已判定：帝盒在场让位；这里同理） |
| R12 | 军品价格 | 我们读 `ResourceAsset.money_cost` 作基准 | `EconomyBalance.Init()` 全表覆写 `money_cost/trade_cost/loot_value` | 参数污染（既有文档已记） |

---

## 3. 每处重叠的裁决

### R1 装备发行 → **让渡（发行权）**，保留钱的出口

依据：
- 它的发行链是**物理的**：枪先在工厂变成 `emw_musket_crate`，运到军械库，扣 1 件库存 + 1 包枪弹，才变成 `Item`。我们那套是**凭空的**：`World.world.items.generateItem(...)` 直接造。
- 两套并存时，玩家会看到"城里有 0 支枪，但士兵手上有栓动枪"。这是不可调和的语义冲突，不是数值问题。
- 我们删掉科技线后，自身**没有任何时代门槛**留在装备上 —— 继续自己发枪等于把它的科研轴整个架空。

落法：
- `CompatMode.EmwDetected` 为真时，`SpendingEngine` 的 `BuyWeapon / CraftArsenal / WholesaleWeapons` 三类**不再自行生成装备**，改调它的付费口（§4.1）。
- 注意 `EmwDetected` 目前是**死属性**（全仓零调用，见 `docs/接手分析/D-兼容层与工程质量.md:27`）。这条裁决落地的第一步就是把它接上闸门，否则等于没裁。

### R2 装备池污染 → **必须栅掉，优先级 P0**

依据（这条独立于 R1，即使不让渡也要修）：
- `EnsureItemPools` 只按 `equipment_value` 过滤，没有子类型白名单。它的 `em_firearm`（`is_pool_weapon=true`）必然进池。`[已核实]`
- 后果链：我们发它一把 `emw_bolt_action_rifle` → `FirearmClasses.Get` 返回 `Rifle` → `SmallArmsAmmunition.Uses` 为真 → `Rounds` 读 `emw.smallarms.rounds`（0）→ `Dry` 为真 → `BayonetMelee` 为真 ⇒ **单位拿着栓动枪打刺刀**，且 `PaperDoll` 显示的是枪。玩家视角就是"枪不会开火"。`[推断，依据 SmallArmsAmmunition.cs:33,228-241]`
- 修法（二选一，都不需要改它的代码）：
  1. **池白名单**：`EnsureItemPools` 里 `all.RemoveAll(a => a.equipment_subtype == "em_firearm" || a.equipment_subtype == "emw_issued_equipment")`；
  2. **整段让位**：`EmwDetected` 时三类消费降级为缴税（与 `HeavySpendBudgetPerYear` 同一套降级路径，`SpendingEngine.cs:151-160`）。

### R3 弹药 → **共存（我们完全不碰）**

我们不实现弹药，也不该实现。它已把"打空→转刺刀/找补给"闭环做完（`BayonetStats` 会改 `stats["range"]=1.6f` 并 `checkAttackTypes()`）。我们唯一要做的是**不要发出没有弹药支持的枪**（即 R1/R2）。

### R4 征兵 → **共存，但必须改调用方式**

依据：它的 `NativeEnlist` 前缀逻辑是
```csharp
[HarmonyPrefix, HarmonyPatch(typeof(City), nameof(City.makeWarrior))]
private static bool NativeEnlist(City __instance, Actor pActor)
{
    if (SmoothLoader.isLoading()) return true;
    if (pActor?.asset?.civ != true || pActor.city != __instance || __instance.data == null || pActor.isWarrior()) return false;
    pActor.setProfession(UnitProfession.Warrior);   // 交给职业钩子做校验/发装备/计数
    return false;
}
```
⇒ 我们调 `city.makeWarrior(a)` 时**原版方法体不执行**，走它的 `setProfession` → `RecruitmentEquipment.IssueForEnlistment` 不通过就**什么都不发生，也不返回失败**（`makeWarrior` 是 void）。我们的 `ArmyCommands` 只有事后 `try { hasWeapon = a.equipment != null && !a.equipment.weapon.isEmpty(); }` 的软检查（`:152`），抓不到"根本没变成战士"。

落法：`EmwDetected` 时，`ArmyCommands` 征兵前后各查一次 `a.isWarrior()`，失败时按"军械库无装备"给出明确原因（读 `NapoleonicForces.TrainingStock(city, role)` 或 `city.getResourcesAmount(MilitaryIndustry.Musket)`），不要继续按"已征到"记账。

### R5/R6 军队铭牌与军队名 → **让渡（整段）**

依据：它 `ArmyMapPlates.NativeFlags() => !Ready`，`Ready` 时返回 `false` ⇒ 原版 `drawArmies` 整个方法体不执行 ⇒ **挂在它上面的 Transpiler 不会被 JIT**。我们的 `PatchArmyLabel` 正是 Transpiler（`Core/Patches/PatchArmyLabel.cs:78`），因此彻底失效。这与外交大修 `draw_call` 替换是同一模式，我们已有一次教训（`docs/地图军队名牌_20261018.md:75`）。
它已经做了我们要做的事（军队旗 + 兵种 + 数量 + 编组数字 + 战线），且带 4 个设置项（`emw.plate_below_names` / `plate_size` / `plate_bars` / `plate_routes`）。**我们让位，不重复造。**

### R7 国名铭牌 → **共存，但要先定优先级（不建议让渡）**

依据：
- 它的 `TerritoryNames.Kingdoms` 只在 `MetaTypeLibrary.kingdom.getZoneOptionState()==0`（即"王国地图模式未开"）且 `!CloseView` 时接管。`[已核实:125-138]`
- 我们的 `Hoi4Labels` 是"按连通领土逐字验收、整串宽度由领地跨度反推"（记忆里 6 条硬结论都在这上面），比它的形状拟合更严格。
- 但两者都从 `NameplateLibrary` 派发，**同方法同前缀语义** ⇒ 谁先返回 `false` 谁赢，取决于 Harmony 优先级与安装顺序。**这是本报告里唯一一处"必须实机验证谁赢"的地方。**
- 建议：给它 `HarmonyPriority(Priority.First)` 让路不现实（我们不能改它的代码）；改为**我们自己的前缀在 `EmwDetected` 时直接 `return true`**（放行原版，让它的接管生效），把一个不确定的竞争变成确定的一方让位。若用户坚持要我们的弧形国名，则反向：我们 `Priority.First` + `return false`，它的前缀将被 Harmony 跳过 —— 但这条路会让它的 `NameplateText.prepare` Postfix（`TerritoryNames.cs:139`）在缺少它自己 `prepareNext` 的情况下运行，**有 NRE 风险**，需实机确认。

### R8 渲染批次 → **共存（互不干扰）**

依据：它改的是 `ActorManager.precalculateRenderDataParallel` 里的 `Ldc_I4 256` + `tDynamicBatchSize` 字段；我们改的是这条链里被调用的 `ItemRendering.getItemMainSpriteFrame`。**方法不同、无顺序依赖**。唯一交集：它把批从 256 降到 64/128 后，`Parallel.For` 的任务数变多 —— 我们的前缀（返回 null 短路）在高并发下更频繁命中，但那是纯读，无状态。`[已核实]`

### R9 装备手部渲染 → **共存，但要探活**

它的 `TroopSprites` 是自建精灵缓存；我们不新建装备（`UnrestConfig:492` 已关）。只要 R2 生效（不发它的枪给非专门兵），就不会出现"我们的渲染兜底救了它的枪图"这种耦合。若将来恢复自定义装备，必须先按既有纪律做 `SpriteTextureLoader` 绝对探活。

### R10 科技 → **让渡（已天然完成）**

我们删了，它有一套完整的。**这是"把装备交回给它"能成立的技术前提** —— 反过来说，如果我们的科技线还在，交回给它会造成"两套时代轴各说各话"。

### R11 军饷 → **让渡（与 R6 报告同一条纪律）**

它的军饷走 `PublicFinance.Pay`，欠饷会写 `emw_army_wage` 日志并触发兵变（`docs/MODERN_ARMS_* / ADMINISTRATION_051.md` 记的 `emw_pay_mutiny`）。我们再发一份 = 同一支部队收两次钱，且把它的欠饷计数算歪。这条与 `docs/接手分析/R6-军队工资机制.md:395` 对帝盒的结论完全同构。

### R12 军品价格 → **共存（我们只读，不改）**

`EconomyBalance.Init()` 在 `PostInit` 覆写 `money_cost/trade_cost/loot_value`。我们所有以 `money_cost` 为基准的换算（`CityEconomyData.cs:19` 的 R0 口径）会自动跟着变。这是参数层，不是语义层，接受它。

**汇总：夺舍 0 / 让渡 5（R1、R5、R6、R10、R11）/ 共存 7（R3、R4、R7、R8、R9、R12 + R2 的栅掉修法）。**

---

## 4. 具体接入点

> 全部类型都是 `internal`（`namespace Early_Modern`），**必须走 `BindingFlags.NonPublic` 反射**。适配器只允许放在 `Core/Compat/` 的 seam 内（既有纪律）。

### 4.1 装备发行（首选，也是唯一"它主动给外部留的口"）

```csharp
// Early_Modern.MilitaryIndustry  (Economy/MilitaryIndustry.cs:308)
internal static bool EquipFromBlackMarket(Actor actor, City seller, float premium,
                                          Func<float> account, Action<int> spend, out int bill)
```
- `account`：告诉它"这个买家有多少可用资金"（我们返回 W1/W2 可支配额度）。
- `spend`：真正扣款（我们调 `LedgerTransfer.Transfer(...)`，`FlowKind` 新增或复用军械类）。
- `bill`：它算出的一口价（`MarketDomains.Quote(seller, good) × premium` + 弹药价）。
- 前置约束（读代码确认，不满足就直接返回 false，不会崩）：`actor.current_tile.zone.city == actor.city`（必须在**自己**城里）、`NapoleonicForces.Kind(actor)==0`（专门兵种不受理）、`CampaignMarch.LocalCombat(actor)` 为假（不在交战）、`RecruitmentEquipment.Withheld(actor)` 为假（军备没被克扣）。
- **风险**：这是黑市语义（带 `premium` 溢价）。要走"正常配发"则用 `Equip`，但它的非革命路径**士兵不付钱**（`ArmouryProcurement.ForIssue` 由国库/工厂内部结算）⇒ 我们用 `Equip` 就等于不扣钱。**二选一，不能既要免费又要记账。**

```csharp
// 同文件 :282 —— 正常配发（免费，内部结算）
internal static bool Equip(Actor actor, City seller, bool revolutionary, out int bill,
                           int minimumRank = 0, Func<float> account = null, Action<int> spend = null)
```

其他查询型接入点（只读，零风险）：

| 需求 | 签名 | 位置 |
|---|---|---|
| 这国研究了什么 | `internal static bool HasTech(Kingdom, string id)` | `Content/MoreCultureTech.cs:284` |
| 某城弹药/装备库存 | `internal static int TrainingStock(City, int role)`；`internal static int Stock(Building, int role)` | `Warfare/NapoleonicForces.cs` |
| 单位军职 | `internal static int Kind(Actor)`（0=普通，1=炮兵，2=龙骑兵，3=机枪组） | `Warfare/NapoleonicForces.cs` |
| 携行弹药 | `internal static int Rounds(Actor)`；`internal static bool Dry(Actor)`；`internal static bool Uses(Actor)` | `Warfare/SmallArmsAmmunition.cs` |
| 火器分类 | `internal static FirearmClass Get(Actor)` / `Tactical(Actor)` | `Content/FirearmClasses.cs` |
| 装备梯队 | `internal static int Rank(string assetId)` | `Content/ShoulderArmsRules.cs:6` |
| 时代判定 | `internal static bool Modern(string assetId)` / `ModernShot(string projectileId)` | `Warfare/WeaponEraRules.cs:18-19` |
| 军械库建筑 | `internal const string Camp = "emw_arsenal_barracks"`；`Facility(City)` | `Warfare/NapoleonicForces.cs:17,113` |

### 4.2 它的 10 个 transpiler（逐个风险判定）

| 文件:方法 | 目标 | 匹配方式 | 失配后果 | 我们是否碰同一方法 |
|---|---|---|---|---|
| `Warfare/RangedDischarge.cs:161` | `CombatActionLibrary.attackRangeAction` | 找 `Call ProjectileManager.spawn` 紧邻 `Call Projectile.getLaunchAngle`，换成 `Launch` | `tracksLaunches=false`，**只 LogWarning**，弹药不扣、`Launch` 不参与 ⇒ 弹药变装饰 | 否 |
| `UI/ArmyMapPlates.cs:114` | `QuantumSpriteLibrary.drawBattles` | `Call BattleContainer.isRendered` → `Call KeepNativeBattleMarker` | 战场标记退回原版 | 否 |
| `UI/MapGovernmentHeads.cs:75` | `QuantumSpriteLibrary.drawLeaders` | `Call Actor.isKing` → `Call HasNationalHead` | 领袖头像判定退回原版 | 否 |
| `Simulation/ActorDuties.cs:18` | `Actor.b6_updateAI` | **硬编码 `code[22]`/`code[23]`**，前置 `code.Count==25` + 5 条指令形状断言 | 形状不符则改为"入口插入 `Execute` 仲裁"（已实现的兜底），duties 仍生效但换实现 | **否，且我们不要碰** |
| `Simulation/CityRecovery.cs:251` | `CityBehBuild.tryToBuild` | `Call Building.setUnderConstruction` 加保护 | 恢复逻辑退化 | 否 |
| `Simulation/NativeBuildingZones.cs:59` | `BuildingZonesSystem.update` | `Call SelectZones` | 建筑分区退回原版 | 否 |
| `Simulation/NativeUnitWork.cs:208` | `BaseStats.set` | `Call Dictionary<string,BaseStatsContainer>.TryGetValue` | 单位属性写入退回原版 | 否（我们只在 `ReligionTraits` 里 new BaseStats） |
| `Simulation/RenderBatch.cs:35` | `ActorManager.precalculateRenderDataParallel` | `Stfld tDynamicBatchSize` 前两格内的 `Ldc_I4 256` | `Patched="no"`，保持 256 | **同方法但不同补丁类型**：我们是 `ItemRendering.getItemMainSpriteFrame` 前缀，无冲突 |
| `Simulation/SimulationReadOptimization.cs:41` | `CityManager.updateDirtyBuildings` | 见 :21 `OnlyLocalPatches` 仲裁 | 退回原版 | 否 |
| `UI/Simulation/ActorMetaIndex.cs`（无 transpiler，但有仲裁） | `ActorManager.prepareForMetaChecks` | `OnlyLocalPatches`：**只认自己 + PerformanceLog 的 Before/After，且 `info.Transpilers.Count > 0` 直接判不兼容** | 有第三方 patch/transpiler 时它整段让位 | 否 |

> **值得记住的一条设计**：`ActorMetaIndex.OnlyLocalPatches`（`:36-47`）是它对"别人也 patch 同一方法"的显式让步 —— 宁可自己退化也不猜。**这是它对我们最友好的地方**，也说明它认可"同方法多 patch 不确定"这个事实。

### 4.3 弹药生效的运行期断言（必须加）

它的 transpiler 失败只 `LogWarning`，没有硬失败。建议我们在 `EmwDetected` 时读一次它自己的状态做断言，写进 `runtime.log`：

```
接入前提：SmallArmsAmmunition.Rounds(任意持枪单位) 能读出 >0
否则判定 = "EMW 弹药管道未生效（transpiler 失配），本轮不启用我方任何弹药相关显示/账目"
```
理由：这正是记忆里那条纪律的落地 —— **凡靠 transpiler 指令匹配实现的机制，都必须配一条"该机制确实生效"的运行期断言**。

### 4.4 Harmony 目标清单（我们要动的）

| 我们的动作 | 目标方法 | 方式 | 风险 |
|---|---|---|---|
| 让出军名 | `QuantumSpriteLibrary.drawArmies` | 在 `PatchArmyLabel.TryInstall` 里 `EmwDetected` 时**不安装** | 低（它已有 `Ready` 判断，双保险） |
| 让出军队名plate | `NameplateLibrary.actionArmy` | 同 R5，只是不再抢 | 低 |
| 国名铭牌让位 | `NameplateLibrary.actionKingdom` | 我们的前缀在 `EmwDetected` 时 `return true`（放行） | 中：需实机确认它的 `NameplateText.prepare` Postfix 在双方共存时不 NRE |
| 征兵失败可诊断 | 无 patch，只改 `ArmyCommands` 的调用点 | 调前/调后查 `a.isWarrior()` | 低 |
| 装备发行改道 | 无 patch，只改 `SpendingEngine` 的三类分支 | 调 `EquipFromBlackMarket` 反射 | 中：`Action<int> spend` 与 `LedgerTransfer` 的 `FlowKind` 要对上，且必须设"取不到就退化成缴税"的兜底 |

**绝对不要碰**：`Actor.b6_updateAI`（code[22] 会被我们挤位）、`QuantumSpriteLibrary.drawArmies` 的 **transpiler**（它前缀返回 false 时我们永不执行，装了纯负担）、`City.makeWarrior` 的**新前缀**（与它的 `NativeEnlist` 抢同一个方法、语义不明）。

---

## 5. 特殊玩法对接

### 5.1 军械库训练线（炮兵 / 龙骑兵 / 机枪组）

它是"同一批居民在服役与退役之间循环，装备在真实营房库存与活人之间移动，不另造兵种生物"（`NapoleonicForces.cs:11-13` 注释）。玩法入口：`Camp` 建筑页 → 兵种配比 / 军械训练 / 退役 / 骑乘方式 4 个按钮 + 3 条库存行。
**我们对接姿势**：不做 UI（它已有），只在**国家的军费支出**上认它这笔账。数据需求：`TrainingStock(city, role)` 判断"能不能训"，`Kind(actor)` 判断"这人是不是专门兵"。**不要**在我们的面板里再画一遍兵种配比 —— 两套 UI 显示同一份 `emw.troop.role` 会立刻对不上。

### 5.2 常备军 / 军团

`StandingArmy.cs` 1000 行 + `ArmyGroupSystem` 1073 行 + `SupremeCommand`：它把编队、指挥、驻地、动员都做了。我们的 `ArmyRegistry` 只管军衔与军饷。**对接点**：军饷让位（R11），军衔保留（它没有"军衔"概念，只有 `emw_troop.role` 军职与 `OfficerAppointments` 军官任命）。需要确认的一点：它的 `OfficerAppointments` 是否与我们的军衔写同一个 `Actor` 字段 —— 若是，两套会互相覆盖。**本轮未验证。**

### 5.3 战役补给

`CampaignSupply.Reserve(army)` + 季度键 `emw.supply.quarter` + `emw.supply.ratio`。它按"军队自己的口粮储备"算，与城市库存分离。
**对接点**：如果我们的商队（虚拟）想给军队送粮，落点是 `CampaignSupply` 的储备，不是城市库存。**本轮未读该文件全文，接口名未核实。**

### 5.4 铭牌 / 地图

它的 `SettlementLabels` + `ArmyMapPlates` + `TerritoryNames` + `MapNameExclusion` 是一整套"铭牌避让体系"。我们的 `Hoi4Labels` 若要共存，最干净的是**共用它的 `MapNameExclusion` 排除表**（它已经维护了哪些格被铭牌占用）。**本轮未验证该表的可见性（internal? static? 结构?）。**

### 5.5 没有 3D / Worldfall 类玩法

它的"特殊"全在规则层（时代压制、弹药、战壕、机枪组、政党政治），没有自建渲染管线或独立场景。

---

## 6. 未验证项（写清楚，不猜）

1. `TerritoryNames` 的 `NameplateText.prepare` Postfix（`:139`）在我们不让位时是否 NRE —— 需实机。
2. `OfficerAppointments` 与我们的军衔是否写同一 `Actor` 字段 —— 未读全文。
3. `CampaignSupply.Reserve` 的确切签名 —— 未读。
4. `MapNameExclusion` 的可见性与数据结构 —— 未读。
5. `RangedDischarge` transpiler 在本机 0.51 版本上是否**当前就匹配成功** —— 只能靠运行期日志 `[Re-EarlyMordenWar] Native ranged action launch could not be identified.` 是否出现来判断，本轮是静态读取，未跑游戏。
6. `EmwDetected` 的判据是"文件 token 或程序集名含 `earlymordenwar`"，与 `ModPresence.HasReEarlyMordenWar()` 是两套实现 —— 落地时要统一，否则会出现"一处认一处不认"。

---

## 附：本文的取证方式

全部结论来自直接读源码（`Code/` 下 954 个 .cs）。检索口径：
- 装备/弹药：`grep -rn "EquipmentAsset|ItemCrafting|SmallArmsAmmunition|MilitaryIndustry"`
- transpiler：`grep -rl "Transpiler" --include=*.cs` → 10 个文件，逐个读 `[HarmonyTranspiler]` 方法体
- 铭牌夺舍：`grep -rn "NameplateLibrary|QuantumSpriteLibrary"` 对读两侧前缀的返回值
- 我方基线：`Core/SpendingEngine.cs`、`Core/Military/ArmyCommands.cs`、`Core/Patches/{PatchArmyLabel,PatchItemRenderGuard,PatchFoodPayment}.cs`、`Core/Compat/{CompatMode,ModPresence,Adapters}.cs`
未修改任何第三方文件，未 build，未 deploy，未跑门禁。

# 外交大修 模块清单 · A 组：附庸 / 封建 / 独立 / 整合 / 领地 / 和约

> 性质：**只读代码分析**。未改任何第三方文件、未编译、未跑游戏。
> 权威源码：`E:\code\new\第三方源码\外交大修\`（0.10.1，创意工坊 3817246294）
> `mod.json`：`GUID = lapis0x0_diplomacy_overhaul`、`version 0.10.1`、`targetGameBuild 719`、`UsePublicizedAssembly true` `[已核实]`
> 标注口径：`[已核实]` = 直接读到代码；`[推断]` = 由代码推得的运行时后果，未实机验证。

**路径缩写**（本文所有 `文件:行` 均相对下列根）：

| 缩写 | 绝对路径 |
|---|---|
| `外交/` | `E:\code\new\第三方源码\外交大修\Code\` |

**A 组文件清单**（`外交\Diplomacy\`，13 个）：`Vassals.cs` `Feudal.cs` `Appanage.cs` `DirectRule.cs` `Independence.cs` `Integration.cs` `Assimilation.cs` `Territory.cs` `Camp.cs` `VassalWars.cs` `AiTargets.cs` `AllianceView.cs` `PeaceTalks.cs`
**外加参考**：`外交\Core\Motives.cs`、`外交\Core\Settings.cs`、`外交\Core\Safety.cs`、`外交\Core\Clock.cs`、`外交\Core\Hooks.cs`
**A 组越界但必须引用**：`外交\Powers\CityActions.cs`（DirectRule 的移城实现）、`外交\Powers\Powers.cs`（玩家神力入口）

> 注：任务书写「80 个 .cs」，实测 **78 个** `[已核实]`（差 2 个，不影响 A 组，A 组 13 个文件全部在位且字节数与线上版一致）。

---

## 0. 前置：开关体系与节拍

### 0.1 开关（`Settings.Get(组, 键)`）

`外交/Core/Settings.cs:11-19` 定义 7 个组；`:21-29` 把它们包成属性；`:35-42` 是带缓存的读取入口。**默认全开**（`:38-39` 读失败时 `v = true`）`[已核实]`。

| 属性 | `Settings.Get` 的 key | 组 | A 组是否用到 |
|---|---|---|---|
| `Settings.FeudalEnabled` | `vd_feudal_enabled` | `vd_group_vassal` | **是**（封建三件套的总闸） |
| `Settings.PeaceEnabled` | `vd_peace_enabled` | `vd_group_peace` | **是**（和谈总闸） |
| `Settings.GovernmentAutoEnabled` | `vd_gov_auto_enabled` | `vd_group_government` | **间接**（附庸政体自动刷新） |
| `Settings.ParliamentEnabled` | `vd_parliament_enabled` | `vd_group_parliament` | 间接（政策档位来源） |
| `Settings.CycleEnabled` | `vd_cycle_enabled` | `vd_group_cycle` | 间接（整合度漂移看王朝阶段） |
| `Settings.MilitaryEnabled` | `vd_military_enabled` | `vd_group_military` | 否 |
| `Settings.PerfEnabled` | `vd_perf_enabled` | `vd_group_perf` | 否 |

**另一层开关是熔断器**，不是用户开关：`外交/Core/Safety.cs:14-24` 的 `enum Sys { Vassal, Peace, Government, Cycle, Parliament, Military, Economy, Interface }`；`:53` `On(Sys)`；`:55-70` `Fail` 在同一系统 30 秒内 5 次异常后**本局永久停用该系统并改走原版**（`:38-39` 注释）。`Clock.Run`（`外交/Core/Clock.cs:47-54`）与各补丁的第一行都是 `if (!Safety.On(Sys.X)) return ...`。

> **关键不对称（本文最重要的一条元信息）** `[已核实]`：
> `Settings.FeudalEnabled` **只被 `Feudal.CanGrant` 检查**（`外交/Diplomacy/Feudal.cs:27-28`）。A 组里大量功能**根本不查任何 Settings 键**，只受 `Sys.*` 熔断保护。具体地：
> - **无任何用户开关**：独立战争（`Independence.cs`）、整合度/行省化（`Integration.cs`）、同化（`Assimilation.cs`）、辖区调整（`Territory.cs`）、附庸战争同步（`Vassals.cs`/`VassalWars.cs`）、阵营与 AI 目标改写（`AiTargets.cs`）、联盟显示（`AllianceView.cs`）、以及**玩家神力**（`Powers.cs:411` 直接调 `Vassals.MakeVassal`，不经 `CanGrant`）
> - **只受 `vd_feudal_enabled`**：威逼称臣、叛乱改分封、攻城分封、分封宗室
> - **只受 `vd_peace_enabled`**：和谈密谋、废除原版无条件停战
> - **只受 `vd_peace_enabled` 的路径之外**：和约 `Settle` 本身不查开关，只靠"进入 `Settle` 的唯一入口 `plot_peace` 在 `check_is_possible` 里查了 PeaceEnabled"（`PeaceTalks.cs:67`）`[推断]`

### 0.2 节拍

`外交/Core/Clock.cs:9-10`：`YearLength = 60.0`（世界秒/年）、`MonthLength = 5.0`。`[已核实]`

| 频率 | 挂点 | A 组做什么 |
|---|---|---|
| **每年** | `KingdomManager.update` **Postfix**（`Clock.cs:57-66`）→ `Yearly()` | `Integration.UpdateAll`（`Clock.cs:26`）、`Territory.UpdateAll`（`:27`）、`Assimilation.UpdateAll`（`:28`） |
| **每月** | `WarManager.update` **Postfix**（`Clock.cs:69-78`）→ `Monthly()` | `Vassals.SyncAllWars`（`:40`） |
| 每场战争每年一次 | `War.update` **Postfix**（`PeaceTalks.cs:503-512`） | `PeaceTalks.YearlyCheck`（兜底发起和谈） |
| 事件驱动 | 见各子系统表 | 叛乱、攻城、开战、结束战争、密谋池 |

---

## 1. A 组功能总览

共 **35 个功能**，分 10 个子系统。一句话版：

| # | 功能名 | 一句话 |
|---|---|---|
| V1 | 附庸/宗主关系成立（禁止附庸链） | 一国只能有一个宗主，附庸自己不能再有附庸；成立时自动结束两国战争并退出原联盟 |
| V2 | 附庸对宗主好感 +30 ／ 改写原版「共同敌人」 | 注册 `opinion_vd_overlord`，并把原版 `opinion_same_wars.calc` 整个换掉（被拖进宗主的仗不再算共同敌人） |
| V3 | 附庸不能结盟 | 从国王的密谋池里剔除 `alliance_create` / `alliance_join` |
| V4 | 附庸战争状态随宗主同步 | 跟随宗主的战争并站在同一边；不同边的自动退出；宗主的攻势仗按整合度决定参不参战 |
| V5 | 宗主出兵帮附庸平叛 | 附庸境内叛乱时宗主按整合度加入攻方 |
| V6 | 王国灭亡自动释放附庸 | 清理悬挂的宗主指针，附庸系统停用了也照做 |
| V7 | 玩家神力：把一国设为自己的附庸 | `vd_make_vassal`，点两个国王，前者为宗主 |
| F1 | 威逼称臣密谋 `vd_tribute` | 强国（实力 ≥ 对方 3 倍，帝国 2 倍）不打仗逼弱邻称臣 |
| F2 | 叛乱改分封（取代原版独立叛乱） | 偏远城市叛乱成功时，宗主有概率把它分封成附庸而不是敌人 |
| F3 | 攻城分封 + 附庸城数上限 | 超治理上限时攻下的城分给接壤小附庸/新封附庸；附庸打仗最多长到 3 城 |
| F4 | 附庸战果被夺 → 整合度下降 | 附庸打下的城归了别人，整合度 −3 |
| D1 | 分封宗室密谋 `vd_appanage` | 君主国超治理上限时国王把边远城封给王室成员，建同族附庸 |
| D2 | 收归直辖密谋 `vd_direct_rule` | 反向操作：宗主把行省城市收回直辖，收完行省就消失 |
| I1 | 附庸独立密谋 `vd_independence` → 独立战争 | 宗主衰落或实力不如附庸时起兵，走原版 `startWar` |
| I2 | 独立战争结局 | 宗主赢 → 重新称臣；否则彻底独立；起兵方退出宗主其他战争 |
| I3 | 玩家神力：煽动附庸立刻独立 | `vd_incite_independence`，立刻发动独立战争 |
| G1 | 整合度 0–100 四档王国特质 | 积怨/离心/归附/一体；玩家可在特质编辑器手动换档 |
| G2 | 行省化（整合度 ≥ 90） | 政体自动切成共和或世袭君主，行省在地图上用宗主颜色 |
| G3 | 世袭行省失嗣 → 降为普通行省 | 双方王室不再是同一家族时自动降级 |
| G4 | 参战概率按整合度 ／ 战争胜负改整合度 | 行省必参战，其余下限 30%；跟随打赢 +5、打输 −5 |
| A1 | 强制同化附庸（附庸政策＝同化） | 每年 5% 附庸居民改宗宗主的文化/宗教 |
| A2 | 国内同化（教化政策＝同文同教） | 每年 10% 居民改用国家的文化/宗教/语言 |
| A3 | 改写原版文化/语言/宗教忠诚 + 附庸政策好感 | 覆写三个 `LoyaltyAsset.calc`；自主 +15 / 强制同化 −30 |
| T1 | 年度辖区调整：飞地划给包围方 | 行省的不在宗主本土的飞地，有 20% 概率划给包围它的那一方 |
| C1 | 阵营（Camp） | 附庸归宗主；宗主有联盟时整个阵营＝联盟（含成员及其附庸） |
| C2 | AI 不把同阵营当战争目标 | 过滤 `getNeutralKingdoms` 的结果 |
| C3 | AI 挑目标按阵营兵力 + 政体定强度；附庸不能自己开战；停战年限按政体 | 整体替换原版 `getWarTarget` / `isWarNeeded` |
| C4 | 附庸不能发起结盟、也不能被选为结盟对象 | 替换 `getAllianceTarget` + 拦 `Alliance.canJoin` |
| P1 | 战争分（战果）计算与显示 | −100…+100，攻方占优为正；显示在战争窗口与战争提示 |
| P2 | 和谈密谋 `vd_peace_talks` + 年度兜底 | 主国国王发起；原版很少轮到，故每年每场战争再兜底一次 |
| P3 | 四档和约 | 白和平 / 赔款 / 赔款+让附庸 / 称臣 |
| P4 | 赔款 | 败方国库 + 每座城 gold 的 20%（让附庸档 30%） |
| P5 | 瓜分附庸与称臣 | 胜方（的宗主）接管败方附庸；称臣档败方自身成为附庸 |
| P6 | 战败之耻 / 废除原版无条件停战 / 和约影响天命 | 10 年衰减的心结写进原版关系数据；剔除 `attacker_stop_war` |
| L1 | 联盟图层/名牌/提示按阵营显示 | 附庸借用宗主的联盟；人口、兵力算整个阵营 |

---

## 2. 按子系统展开

### 2.1 V · 附庸核心（`Vassals.cs` + `VassalWars.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **V1 附庸/宗主关系成立（禁附庸链）** | AI：`Feudal` 三密谋的 `action`、`Independence.OnWarEnded`、`PeaceTalks.Settle`；玩家：神力 `vd_make_vassal`、`vd_release_city` | `Vassals.MakeVassal`（`外交/Diplomacy/Vassals.cs:132-162`）在成龙时先 **`World.world.wars.endWar(war, WarWinner.Peace)`**（`:145`，仅主战国对）、非主战国 **`war.leaveWar(pVassal)`**（`:146`）、附庸 **退出原联盟** `pVassal.getAlliance().leave(pVassal)`（`:149`），再写 `vd_overlord_id`（`:153`）并 **`SyncWars`**（`:158`） | `vd_overlord_id`（`Kingdom.data`，`Vassals.cs:8`）+ `vd_integration`（`:155` 经 `Integration.Set`） | `Sys.Vassal`（熔断）；`MakeVassal` 本身**不查任何 Settings**，由各调用方自行门控 | **是**：`endWar`、`War.leaveWar`、`Alliance.leave`、`War.joinAttackers/joinDefenders`（经 `:158`→`:201/:202`） |
| **V2 附庸好感 +30 / 改写共同敌人** | 被动：好感每次计算时 | `Vassals.Init`（`Vassals.cs:15-27`）：`:19-20` **覆写原版 `AssetManager.opinion_library.get("opinion_same_wars").calc`**；`:21-26` 注册新资产 `opinion_vd_overlord`（`calc = GetOverlord(pMain)==pTarget ? 30 : 0`，`:25`） | 无（写进原版资产库） | `Sys.Vassal`（`Init` 无条件跑，`calc` 依赖 `GetOverlord`） | **是**：改原版 `OpinionAsset` |
| **V3 附庸不能结盟（密谋层）** | AI：国王每次挑密谋时 | `Vassals.RemoveAlliancePlots`（`Vassals.cs:61-65`）从池中剔除 `alliance_create` / `alliance_join`；由 `Hook_PlotPool` 调（`外交/Core/Hooks.cs:123-143`，`:137`），挂 **`BehTryNewPlot.fillRandomPlots` Postfix**（`Hooks.cs:123`） | 无 | `Sys.Vassal` | 否（只改密谋池） |
| **V4 附庸战争状态随宗主同步** | 被动：每月 + 每次加入战争 | `Vassals.SyncWars`（`Vassals.cs:184-204`）：不同边 **`war.removeFromWar(pVassal, true)`**（`:196`）；宗主在攻方且 `Integration.JoinsOffensive` 时 **`war.joinAttackers(pVassal)`**（`:201`）；宗主在守方 **`war.joinDefenders(pVassal)`**（`:202`）。另有实时补丁：**`War.joinAttackers` Postfix**（`外交/Diplomacy/VassalWars.cs:27-45`）、**`War.joinDefenders` Postfix**（`:47-66`）、**`War.removeFromWar` Postfix**（`:69-86`，宗主退战附庸跟随，`:81`） | 无 | `Sys.Vassal`；每月入口 `Clock.cs:40` | **是**：`joinAttackers` / `joinDefenders` / `removeFromWar` |
| **V5 宗主出兵帮附庸平叛** | 被动：附庸境内叛乱 | `Vassals.SupportSuppression`（`Vassals.cs:211-215`）→ **`pWar.joinAttackers(pLord)`**（`:214`）；触发点 `SyncWars`（`:191`）与 `VassalWars` 的 `joinAttackers` 补丁（`VassalWars.cs:41`）；叛乱判定 `IsOwnRebellion`（`Vassals.cs:207-208`，看 `WarTypeLibrary.rebellion` + 自己是主攻方） | 无 | `Sys.Vassal` | **是**：`joinAttackers` |
| **V6 王国灭亡自动释放附庸** | 被动：国家被移除 | `Vassals.OnKingdomRemoved`（`Vassals.cs:116-122`）→ `Clear`（`:125-129`）+ `zone_calculator.dirtyAndClear()`；挂 **`KingdomManager.removeObject` Prefix**（`Hooks.cs:59-70`，`:65`） | 清 `vd_overlord_id` / `vd_integration` 等 | **无**——`Hooks.cs:64` 注释明说"附庸系统停用了也要做" | 否（只清数据 + 刷地图；`Refresh` 会 `wars.warStateChanged()`，`Vassals.cs:237`） |
| **V7 玩家神力：把一国设为自己的附庸** | 玩家：点神力 `vd_make_vassal`，先点宗主国再点目标国 | `Powers.ClickMakeVassal`（`外交/Powers/Powers.cs:393-420`）→ **`Vassals.MakeVassal(_lord, k)`**（`:411`） | 同 V1 | **无 Settings 门控**（直接调 `MakeVassal`，不经 `Feudal.CanGrant`） | **是**（经 V1 的 `endWar`/`leaveWar`/`Alliance.leave`） |
| **V7b 玩家神力：把一座城分封成附庸** | 玩家：神力 `vd_release_city` 点城市 | `Powers.ClickReleaseCity`（`Powers.cs:366-372`）→ `Vassals.ReleaseCity`（`Vassals.cs:166-180`）→ **`pCity.makeOwnKingdom(ruler)`**（`:177`）+ `MakeVassal(lord, pNew, Integration.Granted)`（`:179`） | `vd_overlord_id` + `vd_integration` | **无 Settings 门控** | **是**（`makeOwnKingdom` 造国 + 经 V1） |

> `Refresh()`（`Vassals.cs:235-240`）是所有附庸变更的收口：`World.world.wars.warStateChanged()`（`:237`）+ `Kingdom.cache_enemy_check.clear()` + `zone_calculator.dirtyAndClear()` `[已核实]`。
> `Vassals.Power`（`:105`）注释称其与原版 `DiplomacyManager` 算 `kingdom.power` 的公式一致（`兵×2 + 城×5 + 1`）`[已核实]`。

### 2.2 F · 封建分封（`Feudal.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **F1 威逼称臣密谋 `vd_tribute`** | AI：强国国王密谋（动机 `TributeMotive`，`Feudal.cs:272-281`）；也可在密谋编辑器强制发起（`check_can_be_forced`，`:201`） | 注册新 **`PlotAsset`**（`Feudal.cs:186-226`）：`id=vd_tribute`（`:188`）、`money_cost=30`（`:193`）、`min_renown_kingdom=50`（`:194`）、`can_be_done_by_king`、`requires_diplomacy`；`action` 调 **`Vassals.MakeVassal(lord, target, Integration.Tribute)`**（`:221`）；`try_to_start_advanced` 造 plot（`World.world.plots.newPlot`，`:206`）；`Motives.Register`（`:229`） | 无自己的键；效果落 `vd_overlord_id`（=Tribute 35） | `Settings.FeudalEnabled` 经 `CanGrant`（`:27-28`；`CanDemand` `:232-237` 再叠加"不在衰落/崩溃期"）；`Sys.Vassal` | **是**（经 `MakeVassal`）。**本身不造战争**——是"不打仗逼降" |
| **F2 叛乱改分封（取代原版独立叛乱）** | AI：偏远城市密谋叛乱成功时 | **`DiplomacyHelpersRebellion.startRebellion` Prefix**（`Feudal.cs:315-324`）→ `Feudal.TryRebellion`（`:53-66`）；**成功时 Prefix 返回 `false`，原版叛乱整段被跳过**（`:321`）；内部 **`Feudal.Grant`**（`:61` → `:297-304`：`pCity.makeOwnKingdom(pRuler)` `:300` + `MakeVassal` `:302`）与 **`other.joinAnotherKingdom(vassal)`**（`:63`） | `vd_overlord_id` + `vd_integration`（`Integration.Feudal` = 70，`Integration.cs:27`） | `Settings.FeudalEnabled` + `Sys.Vassal`；概率 = `RebellionChance(王朝阶段)`（`:31-40`）× `Policies.FeudalChance`（`:58`）；首都及邻城不分封（`NearCapital` `:43-50`） | **是**：`makeOwnKingdom` + `City.joinAnotherKingdom`；并**绕过** `startRebellion` |
| **F3 攻城分封 + 附庸城数上限** | AI：攻下城市并正要并入时 | **`City.joinAnotherKingdom` Prefix**（`Hooks.cs:31-41`，`:39` 只在 `pCaptured` 时）→ `Feudal.TryConquest`（`Feudal.cs:96-115`）：可**换掉接手的国家** `ref Kingdom pConqueror`；`VassalConquest`（`:120-130`）、`Redistribute`（`:134-179`，并给接壤小附庸 `:150` 或另封新附庸 `:171`）；**自己加原版统计** `World.world.game_stats.data.citiesConquered++`（`:169`）与 `World.world.map_stats.citiesConquered++`（`:170`） | `vd_overlord_id` + `vd_integration`（Granted 95） | `Settings.FeudalEnabled` + `Sys.Vassal`；门槛：`lord.countCities() >= lord.getMaxCities()`（`:112`）、概率 `ConquestChance=0.75`（`:16`）× `Policies.FeudalChance`（`:113`）；附庸上限 `VassalMaxCities=3`（`:19`）；军事共和国自己吞（`Government.IsMilitary` `:111`） | **是**：改 `joinAnotherKingdom` 的接手方 / 跳过原版并入；另**写原版统计计数** |
| **F4 附庸战果被夺 → 整合度下降** | 被动：附庸随宗主出征打下城却归了别人 | `Integration.OnSpoilsTaken`（`Feudal.cs:104` → `Integration.cs:289`，−3） | `vd_integration` | `Sys.Vassal` | 否 |

> `Feudal.Grant`（`:297-304`）是 F2 / D1 / F3 共用的"城市自立为附庸"工具：`pRuler.city.removeLeader()`（`:299`）→ `pCity.makeOwnKingdom(pRuler)`（`:300`）→ `pRuler.joinCity(pCity)`（`:301`）→ `MakeVassal`（`:302`）`[已核实]`。

### 2.3 D · 宗室与直辖（`Appanage.cs` / `DirectRule.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **D1 分封宗室密谋 `vd_appanage`** | AI：君主国国王密谋 | 注册新 `PlotAsset`（`Appanage.cs:18-38`）：`id=vd_appanage`（`:20`）、`money_cost=30`（`:11/:25`）、`min_level=4`（`:24`）；`action → Execute`（`:104-123`）：`Feudal.Grant(cities[0], heir, lord, Integration.Granted)`（`:113`）、其余城 **`cities[i].joinAnotherKingdom(vassal)`**（`:115`）、**`Government.SetForm(vassal, GovForm.Monarchy)`**（`:117`）、**`vassal.trySetRoyalClan()`**（`:118`）、`Government.Update`（`:119`） | `vd_overlord_id` + `vd_integration`(95) + 政体/王室 | `Settings.FeudalEnabled`（经 `Excess`→`Feudal.CanGrant`，`:47`）+ `Sys.Vassal`；仅君主国、仅超治理上限（`:45-49`）、最多 3 城（`:12`） | **是**：`makeOwnKingdom`、`joinAnotherKingdom`、`trySetRoyalClan` |
| **D2 收归直辖密谋 `vd_direct_rule`** | AI：宗主国王密谋 | 注册新 `PlotAsset`（`DirectRule.cs:18-38`）：`id=vd_direct_rule`（`:20`）、`money_cost=30`（`:11/:25`）；`action → Execute`（`:120-150`）：整吞走 **`CityActions.Annex`**（`:132`），逐城走 **`CityActions.TransferCity`**（`:142`）→ 最终都是 **`City.joinAnotherKingdom`**（`外交/Powers/CityActions.cs:15` 与 `:27`） | 无自己的键（把附庸城并回宗主） | **`Sys.Vassal` 之外无任何 Settings 门控** `[已核实]`：`Free()`（`:45-51`）只查 `IsVassal` 与王朝阶段，**不查 `FeudalEnabled`** | **是**：`joinAnotherKingdom`；整吞时 `Annex` 还会重挂附庸（`CityActions.cs:31-32`） |

> **D2 的开关缺口** `[已核实]`：`DirectRule.plot_direct_rule` 的 `check_is_possible`（`DirectRule.cs:28`）与 `CanStart`（`:53-54`）都不查 `Settings.FeudalEnabled`。因此**即使关掉 `vd_feudal_enabled`，只要世界里还有行省（整合度 ≥90 的附庸），收归直辖密谋仍会被 AI 发起**。这是 A 组里唯一"关不干净"的密谋。

### 2.4 I · 独立（`Independence.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **I1 附庸独立密谋 `vd_independence` → 独立战争** | AI：附庸国王密谋（动机 `Motive`，`Independence.cs:71-85`） | 注册新 `PlotAsset`（`:17-64`）：`id=vd_independence`（`:19`）、`money_cost=20`（`:24`）、`min_level=3`（`:23`）；`action`（`:56-63`）→ **`StartWar(rebel, lord)`**（`:61`）→ 核心 `Independence.StartWar`（`:98-112`）：**`Vassals.Release(pRebel)`**（`:101`）→ **`World.world.diplomacy.startWar(pRebel, pLord, WarTypeLibrary.normal)`**（`:102`）；开战失败则回滚附庸关系（`:105`）；写战因（`:108-109`）；`LeaveLordWars`（`:110`） | **`WarData`**：`vd_indep_lord`（`Vassals.cs:12`）、`vd_indep_rebel`（`:13`），由 `:108-109` 写入 | **无任何 Settings 门控** `[已核实]`（`:28-40` 的 `check_is_possible` 只看附庸/宗主实力/王朝阶段）；仅 `Sys.Vassal` | **是**：`startWar`（**A 组最主要的两处造战争之一**）+ `Release` |
| **I2 独立战争结局** | 被动：独立战争结束 | **`WarManager.endWar` Postfix**（`Hooks.cs:95-100`，`:98`）→ `Independence.OnWarEnded`（`:128-146`）：若已签和约（`PeaceTalks.TreatyOf != Treaty.None`）则按和约处理（`:134`）；宗主作为守方赢时 **`Vassals.MakeVassal(lord, rebel, Integration.Conquered)`**（`:142-145`），否则彻底独立 | 读清 `vd_indep_lord`/`vd_indep_rebel`（`:136-137`） | `Sys.Vassal` | **是**：`MakeVassal` |
| **I3 玩家神力：煽动附庸立刻独立** | 玩家：神力 `vd_incite_independence` 点附庸 | `Powers.ClickIncite`（`外交/Powers/Powers.cs:446-463`）→ **`Independence.StartWar(k, lord)`**（`:456`） | 同 I1 | **无 Settings 门控** | **是**：`startWar` |
| **I1b 起兵附庸退出宗主其他战争** | 被动：独立战争开始时 | `Independence.LeaveLordWars`（`:115-125`）：**`w.removeFromWar(pRebel, true)`**（`:123`）；自己是主攻/主守的仗照打（`:120`） | 无 | `Sys.Vassal` | **是**：`removeFromWar` |

> **反直觉的一致性缺口** `[推断，高置信]`：`Independence.OnWarEnded`（`:142`）只在 `pWinner == WarWinner.Defenders` 时才把败方重新变回附庸。若这场独立战争是被"和平"结束（`WarWinner.Peace`，例如玩家用我们的 `SueForPeace` 或原版白和），则**既不称臣也不重置**；而此时 `Release` 已在开战前执行（`:101`），所以结果等于**彻底独立**。

### 2.5 G · 整合度（`Integration.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **G1 整合度 0–100 四档王国特质** | 被动（年度漂移）+ 玩家可在**特质编辑器**手动换档 | `Integration.Init` 经 `Government.AddTraitGroup` 注册特质组 `vd_integration`（`:19`、`:43-44`），四档 `vd_integ_grudge/drift/loyal/unity`（`:21`）、门槛 `0/30/50/90`（`:22`）、档中值 `15/40/70/95`（`:23`）；`SyncTrait`（`:67-72`）→ **`pKingdom.addTrait/removeTrait`**（`:71`/`:77`）；玩家手改由 `CheckManual`（`:82-90`）识别并把整合度设到该档中值；`ApplyTitle`（`:166-193`）处理玩家直接选政体 | `vd_integration`（float，`:13`）、`vd_integration_shown`（int，`:17`）、`vd_province`（bool）、`vd_hereditary`（bool） | `Sys.Vassal`；年度 `Clock.cs:26` | **是**：`addTrait`/`removeTrait` |
| **G2 行省化（整合度 ≥ 90）** | 被动：整合度越过 90 | `UpdateStatus`（`:136-162`）：`:141-150` 设 `vd_province=true`，按是否同族决定**世袭行省**（`:146-147`）；**`Government.SetForm(pVassal, hered ? GovForm.Monarchy : GovForm.Republic)`**（`:148`）、**`pVassal.trySetRoyalClan()`**（`:149`）；`Settings.GovernmentAutoEnabled` 时 `Government.Update`（`:159`）；**`World.world.zone_calculator.dirtyAndClear()`**（`:161`，行省用宗主颜色） | `vd_province`、`vd_hereditary` | `Sys.Vassal`（+ 间接 `vd_gov_auto_enabled`） | **是**：改政体、改王室、刷地图 |
| **G3 世袭行省失嗣 → 降为普通行省** | 被动：宗主改朝换代或行省绝嗣 | `CheckHouse`（`:223-231`）：`Government.SetForm(pVassal, GovForm.Republic)`（`:228`）+ 清 `vd_hereditary`（`:227`） | `vd_hereditary` | `Sys.Vassal` | **是**：改政体 |
| **G4 参战概率按整合度 / 战争胜负改整合度** | 被动：宗主开战 / 战争结束 | `JoinsOffensive`（`:279-286`）：行省必参战（`:281`），否则按整合度算概率且下限 30（`:39`/`:282`），用**战争 id × 王国 id 的哈希**保证每场战争结果固定（`:283-285`）；`OnWarEnded`（`:292-307`，挂 `Hooks.cs:88-92` 的 Prefix `:90`）：跟随打赢 `+5`、打输 `−5`（`:303-304`），且**只处理 `Attackers`/`Defenders` 结局**（`:294` 早退） | `vd_integration` | `Sys.Vassal` | 否 |

> **整合度年度漂移**（`Drift`，`:234-255`）是这套系统的引擎：宗主王朝阶段（Renewal/Prime `+1`、Decline `−3−(50−天命)/5`、Collapse 再 `−1`，`:237-244`/`:257`）、接壤 `±1`（`:245`）、同文化 `+1`（`:246`）、同宗教 `+1`（`:247`）、政策 `Policies.IntegrationDrift`（`:248`）、异种族 `−1`（`:249`）、同家族 `+1`（`:250`）、自身规模 ≥ 宗主一半 `−1`（`:251`）、宗主城数不足 `−Cycle.Shortfall`（`:253`）；积怨线以下（<30）上升减半（`:130`）`[已核实]`。

### 2.6 A · 同化与忠诚（`Assimilation.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **A1 强制同化附庸** | AI：宗主"附庸政策"= 同化（`Policies.Assimilation`=2） | `Assimilation.UpdateAll`（`:52-59`）：政策为同化时对每个附庸 `Convert(v, lord.culture, lord.religion, null, VassalYearlyShare)`（`:57-58`）；`Convert`（`:69-93`）随机挑 `Mathf.CeilToInt(数量 × 5%)` 的居民 **`a.setCulture/setReligion/setLanguage`**（`:88-90`） | 无（直接改 Actor 的文化/宗教/语言） | `Sys.Vassal` + 政策 `vd_pol_vassals` = 2（`Policies.Assimilation`，`外交/Government/Policies.cs:112`）；年度 `Clock.cs:28` | **是**：改居民的文化/宗教/语言（原版字段） |
| **A2 国内同化（同文同教）** | AI：本国"教化政策"= 同文同教（`Policies.Uniformity`=2） | `UpdateAll`（`:61-66`）：`Convert(k, k.culture, k.religion, k.language, DomesticYearlyShare)`（`:65`），每年 10%（`:15`） | 无 | `Sys.Vassal` + 政策 `vd_pol_customs` = 2（`Policies.Uniformity`，`Policies.cs:106`） | **是**：同上 |
| **A3 改写原版文化/语言/宗教忠诚 + 附庸政策好感** | 被动：忠诚计算时 / 好感计算时 | `Init`（`:17-36`）：`:33-35` 调 `SetLoyalty("culture"/"language"/"religion", ...)`，`SetLoyalty`（`:38-42`）**覆写 `AssetManager.loyalty_library` 对应资产的 `calc`**（`:41`）；三个实现 `:98-105`（同首都 `+15`，不同则 `−25/−20/−30`（`:99/:102/:105`）× `Policies.ForeignLoyaltyFactor`，`:110`）；另注册两个意见资产 `opinion_vd_autonomy`（+15，`:19-25`）与 `opinion_vd_assimilation`（−30，`:26-31`） | 无（写进原版资产库） | `Sys.Vassal` | **是**：改原版 `LoyaltyAsset` 与 `OpinionAsset` |

### 2.7 T · 领地连片（`Territory.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **T1 年度辖区调整：飞地划给包围方** | 被动：每年 | `Territory.UpdateAll`（`:70-82`）只对**宗主 + 行省**（`:74-79`，`Integration.IsProvince` `:78`）；`Consolidate`（`:85-102`）：非首都、不在宗主本土的城，若相邻城过半属于集团内另一方（`Surrounder` `:104-114`，`*2 > total` `:111`）则以 `SwapChance = 0.2`（`:11`）**`city.joinAnotherKingdom(target)`**（`:97`），最后 `Vassals.Refresh()`（`:101`） | 无 | `Sys.Vassal`；年度 `Clock.cs:27` | **是**：`joinAnotherKingdom` |

### 2.8 C · 阵营与 AI 目标（`Camp.cs` / `AiTargets.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **C1 阵营（Camp）** | 被动：AI 判敌、地图、提示都用它 | `Camp.Of(k)`（`Camp.cs:9-13`）= `Root(k)` 的联盟，否则 `Root(k)` 本身（**附庸借用宗主的联盟**）；`Same`（`:15`）、`Warriors()`（`:18-29`）、`Power`（`:35`） | 无（算出来的） | 无（纯工具，但被下面 C2–C4 与 L1 使用） | 否 |
| **C2 AI 不把同阵营当战争目标** | 被动：AI 挑目标期间 | **`WarManager.getNeutralKingdoms` Postfix**（`AiTargets.cs:15-31`），用 `BlocFilter.Depth` 计数只在 AI 期间过滤（`:10-13`、`:23`），剔除同阵营（`:26`） | 无 | `Sys.Vassal` | 否（只改候选列表） |
| **C3 AI 挑目标按阵营兵力 + 政体定强度；附庸不能自己开战；停战年限按政体** | 被动：AI 每次考虑开战 | **`DiplomacyHelpers.getWarTarget` Prefix 整体替换原版**（`AiTargets.cs:36-76`）：`__result = Find(...)` 后 `return false`（`:45-46`），兵力按阵营算（`:57-58`/`:63`），可打强度来自 `Government.WarStrengthRatio`（`:45`/`:64`）；**`DiplomacyHelpers.isWarNeeded` Prefix**（`:79-110`）：附庸直接 `false`（`:87-91`），停战年限来自 `Government.WarTimeout`（`:92-95`），其余照抄（`Check` `:100-109`） | 无 | `Sys.Vassal` | 否（不改状态，**但决定了整个世界的战争密度**） |
| **C4 附庸不能发起结盟、也不能被选为结盟对象** | 被动：AI 找联盟对象 / 加入联盟 | **`DiplomacyHelpers.getAllianceTarget` Prefix+Postfix**（`AiTargets.cs:113-149`）：发起者是附庸则 `__result = null` 并跳过原版（`:129-130`），结果是附庸则清空（`:140`）；**`Alliance.canJoin` Prefix**（`:151-165`）：附庸 `__result = false`（`:160-162`） | 无 | `Sys.Vassal` | 否（**阻止**原版结盟，不造联盟） |

### 2.9 P · 和约（`PeaceTalks.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **P1 战争分（战果）计算与显示** | 被动：看战争窗口 / 悬停战争 | `Score`（`:156-167`）：`(败方丢失率 − 攻方丢失率) × 80`（`:161`，`CityWeight=80` `:37`）+ 首都得失 `±20`（`:162-163`）+ 实力差 `±10`（`:164-165`），夹到 `−100…+100`（`:166`）；基线由 **`WarManager.newWar` Postfix** 记录（`:489-501`，`:497`）；显示在 **`WarWindow.showStatsRows` Postfix**（`:514-538`）与 **`TooltipLibrary.showWar` Postfix**（`:540-567`） | `WarData`：`vd_att_main` `vd_def_main` `vd_att_cities` `vd_def_cities` `vd_att_capital` `vd_def_capital`（`:25-27`） | `Sys.Peace` | 否（只读+显示） |
| **P2 和谈密谋 `vd_peace_talks` + 年度兜底** | AI：主国国王密谋；另有**每场战争每年一次的兜底**（原版国王很少轮到） | 注册新 `PlotAsset`（`:56-90`）：`id=vd_peace_talks`（`:58`）、`money_cost=5`（`:63`）、`min_level=1`（`:62`）、`check_target_war`；`action → Conclude`（`:87`）；`PickWar`（`:192-207`）要求 `war.getAsset().can_end_with_plot`（`:200`）且开战 ≥ `MinYears=3`（`:42`/`:201`）。兜底 `YearlyCheck`（`:245-264`）由 **`War.update` Postfix** 驱动（`:503-512`），每 `Clock.YearLength` 最多一次（`:250`），由**双方主国国王**各按动机掷骰（`:254-262`），并直接 **`World.world.plots.newPlot(king, plot_peace, false)`**（`:260`） | `WarData`：`vd_last_check`（`:28`） | `Settings.PeaceEnabled`（`:67`）；`Sys.Peace`。**兜底路径另查 `Settings.PeaceEnabled`（`:247`）** | 否（造密谋，不改外交状态） |
| **P3 四档和约** | 密谋完成时，战果差达到领先方期望 | `Treaty` 枚举（`:10-17`）：`None/White/Reparations/Cession/Submission`；档位阈值 `20/50/80`（`:41`，`TierOf` `:181-187`）；`Settle`（`:286-345`）：白和平直接 **`World.world.wars.endWar(pWar, WarWinner.Peace)`**（`:296`）；其余档先扣赔款（`:303`）再 **`World.world.wars.endWar(pWar, pAttackersWin ? WarWinner.Attackers : WarWinner.Defenders)`**（`:311`） | `WarData`：`vd_treaty`（int，`:29`）、`vd_treaty_att`（`:30`）、`vd_treaty_ceded`（`:31`）、`vd_treaty_paid`（`:32`） | `Settings.PeaceEnabled`（入口）；`Sys.Peace` | **是**：`endWar`（两处，A 组结束战争的主要方式） |
| **P4 赔款** | 和约非白和平档 | `Reparations`（`:375-391`）：先抽败方**国库** `Treasury.Take(pLoser, Get×rate/100)`（`:377`），再抽**每座城 gold**（`:380-386`），全部进胜方国库（`:387`）；比例 `ReparationRate=20`（`:43`），让附庸/称臣档再加 `CessionExtraRate=10`（`:44`/`:302`） | 明细存 `vd_treaty_paid`（`"gold:120;…"`，`:303`） | 同上 | **是**：改城市 `gold` 资源 + 模组国库 |
| **P5 瓜分附庸与称臣** | 和约 ≥ 让附庸档 | `Settle`（`:313-338`）：称臣档先把败方附庸全部摘掉（`:309`，禁附庸链）；对每个败方附庸，`Takes`（`:349-359`，胜方不在衰落期 + 接壤 + 概率 `CedeChance=0.5`×外交性格，上限 0.9）成立则 **`Vassals.MakeVassal(lord, v, Integration.Tribute)`**（`:322`），否则称臣档 **`Vassals.Release(v)`**（`:330`）；称臣档最终 **`Vassals.MakeVassal(lord, loser, Integration.Conquered)`**（`:335`） | `vd_treaty_ceded`（`:333`）+ 各自的 `vd_overlord_id` | 同上 | **是**：`MakeVassal` / `Release`（并会连带 `endWar`/`joinWar` 等，见 V1） |
| **P6 战败之耻 / 废除原版无条件停战 / 和约影响天命** | 被动 | ① `AddShame`（`:395-400`）**写原版 `DiplomacyRelation.data`**：`vd_shame_<id>` + `vd_shame_t_<id>`（`:398-399`），`Shame`（`:402-416`）按 `ShameYears=10`（`:48`）线性衰减；注册意见资产 `opinion_vd_shame`（`:95-100`，`calc = -Shame`）；② `RemoveVanillaStopWar`（`:237-241`）从密谋池剔除 `attacker_stop_war`（`:240`），由 `Hook_PlotPool` 调（`Hooks.cs:130`）；③ `MandateDelta`（`:419-423`）赔款档天命 `+2 / −4`（`:49`） | 无自己的王国键；羞耻写在 `DiplomacyRelation.data` | `Settings.PeaceEnabled`（`RemoveVanillaStopWar` `:239`）；`Sys.Peace` | **是**：写原版关系容器 + 改原版密谋池 |

### 2.10 L · 联盟显示（`AllianceView.cs`）

| 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 它自己的存档键 | 开关（Sys.X / Settings key） | 是否写原版外交状态 |
|---|---|---|---|---|---|
| **L1 联盟图层/名牌/提示按阵营显示** | 玩家：切联盟地图模式、看名牌、悬停 | `Init`（`:10-18`）**覆写原版 `MetaTypeLibrary.alliance` 的 5 个委托**（`draw_zones`/`check_cursor_highlight`/`check_tile_has_meta`/`check_cursor_tooltip`/`click_action_zone`，`:12-17`）；`Draw`（`:34-55`）对有联盟的阵营画联盟、无联盟但成集团的按王国画（`:48-50`）；**`TileZone.getAllianceOnZone` Postfix**（`:120-136`）让附庸借宗主联盟；**`NameplateLibrary.actionAlliance` Prefix 整体替换**（`:140-203`），名牌人口/兵力算整个阵营（`CampText` `:156-164`）；**`TooltipLibrary.showAlliance` Postfix**（`:206-221`） | 无 | `Sys.Interface` | 否（纯显示） |

---

## 3. 【我方对账要点】

> 用途：用户已决定「外交让位」，下面就是 A 组里**所有会改变世界外交状态**的调用点，以及它们与我们 `Core/NationDiplomacy.cs` 的语义重叠。**这节是给"我们要停用哪些入口"用的清单。**

### 3.1 A 组会**造战争**的调用点（共 2 处，另有 1 处玩家神力）

| # | 调用点 | 原版方法 | 触发者 |
|---|---|---|---|
| W1 | `外交/Diplomacy/Independence.cs:102` | **`World.world.diplomacy.startWar(pRebel, pLord, WarTypeLibrary.normal)`** | AI 独立密谋 `vd_independence`（`:61`）、`GreatRebellion`（组外，`GreatRebellion.cs:33`）、玩家神力 `vd_incite_independence`（`Powers.cs:456`） |
| W2 | `外交/Powers/Powers.cs:456` → 同上 W1 | （同 W1，只是玩家入口） | 玩家 |

> **A 组没有任何"主动宣战"能力。** 它造战争只有一条语义：**附庸独立**。普通的国家间战争由原版 AI 通过 `AiTargets` 改写过目标后自行发起（`getWarTarget` 被整体替换，`AiTargets.cs:36-76`），**不经过 A 组任何一处 `startWar`** `[已核实]`。
> 组外另有两处造战争，不属 A 组但让位时必须一起考虑：`外交/Government/GreatRebellion.cs:148`（`startWar(pOld, rebel, WarTypeLibrary.rebellion)`）、`外交/Military/Orders.cs:71`（玩家神力 `vd_order_kingdom_attack`）。

### 3.2 A 组会**结束战争**的调用点（共 3 处）

| # | 调用点 | 原版方法 | 场景 |
|---|---|---|---|
| E1 | `外交/Diplomacy/PeaceTalks.cs:296` | **`World.world.wars.endWar(pWar, WarWinner.Peace)`** | 和约白和平档 |
| E2 | `外交/Diplomacy/PeaceTalks.cs:311` | **`World.world.wars.endWar(pWar, pAttackersWin ? WarWinner.Attackers : WarWinner.Defenders)`** | 和约赔款/让附庸/称臣档 |
| E3 | `外交/Diplomacy/Vassals.cs:145` | **`World.world.wars.endWar(war, WarWinner.Peace)`** | 建立附庸关系时结束两国之间的主战国战争 |
| E3b | `外交/Diplomacy/Vassals.cs:146` | `war.leaveWar(pVassal)` | 非主战国对：只退不结束 |

### 3.3 A 组会**造联盟 / 改联盟**的调用点

| 结论 | 证据 |
|---|---|
| **`AllianceManager.newAlliance` —— 全模组 0 命中** | `[已核实]` 对 `newAlliance` / `dissolveAlliance` 的全文检索无任何结果 |
| **`AllianceManager.dissolveAlliance` —— 0 命中** | 同上 |
| 唯一的联盟写入是**让附庸退出联盟** | `外交/Diplomacy/Vassals.cs:149` `pVassal.getAlliance().leave(pVassal)` |
| 其余全是**阻止**结盟 | `AiTargets.cs:113-149`（`getAllianceTarget`）、`AiTargets.cs:151-165`（`Alliance.canJoin`）、`Vassals.cs:61-65`（密谋池） |

> **这条对我们极其重要 `[已核实]`**：外交大修**不建联盟、不解散联盟**，它只"禁止附庸结盟"。所以我们的 `FormAlliance` / `FormAllianceBetween`（`Core/NationDiplomacy.cs:301/309` → `newAlliance` `:325` / `Alliance.join` `:329/:333`）**没有功能上的替代者**——让位就意味着"世界不再有新的联盟"，除非原版 AI 自己结盟（而它还被 `canJoin` 拦掉附庸那一半）。**建议向用户明确这一点。**

### 3.4 A 组会**改附庸关系**的调用点（全表）

| # | 调用点 | 动作 | 场景 |
|---|---|---|---|
| V-a | `Vassals.cs:132` `MakeVassal`（定义） | 建/换附庸 | — |
| V-b | `Vassals.cs:179` | 建附庸（Granted） | 城市分封成附庸（玩家 `vd_release_city`） |
| V-c | `Feudal.cs:221` | 建附庸（Tribute） | 威逼称臣 `vd_tribute` |
| V-d | `Feudal.cs:302` | 建附庸（Granted/Feudal） | 叛乱改分封 / 攻城分封 / 分封宗室（共用 `Grant`） |
| V-e | `Independence.cs:105` | 复盘回滚 | 独立开战失败 |
| V-f | `Independence.cs:144` | 重新称臣（Conquered） | 独立战争宗主获胜 |
| V-g | `PeaceTalks.cs:322` | 附庸转给胜方（Tribute） | 和约「让出附庸」档 |
| V-h | `PeaceTalks.cs:335` | 败方称臣（Conquered） | 和约「称臣」档 |
| V-i | `PeaceTalks.cs:309` / `:330` | `Vassals.Clear` / `Vassals.Release` | 称臣档先摘附庸再释放 |
| V-j | `CityActions.cs:32` | 吞并时重挂附庸 | 收归直辖整吞 / 玩家 `vd_annex` |
| V-k | `Vassals.cs:226` `Release`（定义） | 解除附庸 | `Betrayal`（`VassalWars.cs:19/22`）、`Independence.StartWar:101`、`CityActions.cs:31` |
| V-l | `Powers.cs:411` | 建附庸 | 玩家 `vd_make_vassal`（**不经 `Feudal.CanGrant`**） |

### 3.5 A 组会**瓜分/移转城市**的调用点

| # | 调用点 | 原版方法 | 场景 |
|---|---|---|---|
| T-a | `Feudal.cs:63` | **`City.joinAnotherKingdom(vassal)`** | 叛乱改分封，连带参与密谋的城市 |
| T-b | `Appanage.cs:115` | **`City.joinAnotherKingdom(vassal)`** | 分封宗室，第 2…n 座城 |
| T-c | `Territory.cs:97` | **`City.joinAnotherKingdom(target)`** | 年度辖区调整（飞地划走） |
| T-d | `CityActions.cs:15` | **`City.joinAnotherKingdom(pTarget)`** | 收归直辖逐城 / 玩家 `vd_transfer_city` |
| T-e | `CityActions.cs:27` | **`City.joinAnotherKingdom(pSurvivor)`** | 收归直辖整吞 / 玩家 `vd_annex` |
| T-f | `Feudal.cs:300`、`Vassals.cs:177` | `City.makeOwnKingdom(ruler)` | 城市自立（分封/宗室/玩家释放城市） |
| T-g | `Hooks.cs:31-41` | **`City.joinAnotherKingdom` Prefix（拦截）** | `pCaptured` 时它会把接手的国家换掉（`Feudal.TryConquest`） |

> **T-g 是对所有 `joinAnotherKingdom` 的全局拦截** `[已核实]`：只要目标城是"被攻占"（`pCaptured == true`），外交大修就会插手改 `ref Kingdom pNewSetKingdom`（`Hooks.cs:39`）。**我们目前没有任何城市移交功能，因此当前无冲突；但将来若加，会被它改写。**

### 3.6 A 组**改写原版决策与资产**的挂钩点（不写状态，但让位时必须知道）

| # | 挂点 | 被改的原版对象 | 性质 |
|---|---|---|---|
| H1 | `AiTargets.cs:36-76` | `DiplomacyHelpers.getWarTarget` | **整体替换**（Prefix 返回 false）→ 全世界的宣战目标选择变成它的算法 |
| H2 | `AiTargets.cs:79-110` | `DiplomacyHelpers.isWarNeeded` | 上述条件替换（附庸永久 `false`；停战年限按政体） |
| H3 | `AiTargets.cs:113-149` | `DiplomacyHelpers.getAllianceTarget` | 替换 + 事后清空 |
| H4 | `AiTargets.cs:151-165` | `Alliance.canJoin` | 拦附庸 |
| H5 | `AiTargets.cs:15-31` | `WarManager.getNeutralKingdoms` | Postfix 过滤 |
| H6 | `Vassals.cs:19-20` | 原版 `opinion_same_wars.calc` | **原地覆写原版资产** |
| H7 | `Vassals.cs:21-26`、`Assimilation.cs:19-31`、`PeaceTalks.cs:95-100` | 原版 `opinion_library` | 追加自有 `OpinionAsset` |
| H8 | `Assimilation.cs:33-35`+`:38-42` | 原版 `loyalty_library` 的 `culture`/`language`/`religion` | **原地覆写 `.calc`** |
| H9 | `AllianceView.cs:12-17` | 原版 `MetaTypeLibrary.alliance` 的 5 个委托 | **原地覆写** |
| H10 | `Hooks.cs:123` | `BehTryNewPlot.fillRandomPlots` | Postfix 改密谋池（`RemoveVanillaStopWar` / `RemoveAlliancePlots` / `Motives.Filter`） |
| H11 | `Hooks.cs:73-101` | `WarManager.endWar` | Prefix/Postfix 结算（**任何来源的 `endWar` 都会触发**） |
| H12 | `PeaceTalks.cs:489` | `WarManager.newWar` | Postfix 记战果基线 |
| H13 | `PeaceTalks.cs:503` | `War.update` | Postfix 兜底和谈 |
| H14 | `Hooks.cs:59-70` | `KingdomManager.removeObject` | 释放附庸（**无开关**） |

> **H11 是对我方最关键的一条** `[推断，高置信]`：我们的 `SueForPeace` 直接调 `World.world.wars.endWar(...)`（`Core/NationDiplomacy.cs:285`/`:292`）。这个调用**会**触发外交大修的 `Hook_EndWar`（Prefix `Integration.OnWarEnded`、`Cycle.OnWarEnded`；Postfix `Independence.OnWarEnded`），但因为结局是 `WarWinner.Peace`：
> - `Integration.OnWarEnded` 在 `Integration.cs:294` 早退（只认 `Attackers`/`Defenders`）→ **整合度不变**
> - `Independence.OnWarEnded`（`Independence.cs:142`）只在 `pWinner == WarWinner.Defenders` 时才重新称臣 → **和平结束的独立战争等于彻底独立**
> - `PeaceTalks.Settle` **完全不会执行** → 没有和约档位、没有赔款、没有瓜分附庸、没有战败之耻

### 3.7 与我们五个外交入口的逐项语义重叠

| 我们的入口（`Core/NationDiplomacy.cs`） | A 组的对应物 | 重叠度 | 让位影响 |
|---|---|---|---|
| **`DeclareWar`**（`:212`）→ `startWar`（反射，`:248`）+ `dissolveAlliance`（`:237`） | **无对应功能**。A 组只造"独立战争"（W1） | **低**（都是造战争，但语义不同：我们是玩家主动宣战，它是附庸被动独立） | 停用后**玩家失去主动宣战能力**；AI 仍会开战（原版 AI + 它改写的目标算法 H1）。注意它的 `Orders.cs:71` 另有一个"命令某国攻击"的玩家神力，可部分替代 |
| **`SueForPeace`**（`:261`）→ `endWar`（`:285`/`:292`）+ 赎金（`:289-291`，从**我们国库**扣） | **P2+P3+P4+P5**（和谈密谋 → 四档和约 → 赔款 → 瓜分附庸/称臣） | **极高（同一件事的两套实现）** | **这是让位的核心。** 我们的做法绕过它的 `Settle`（见 H11 注释），所以"付赎金换和平"与"签和约赔款"是两套定价；同时生效会出现两条和平路径、两种代价。**建议整条停用**，把求和权交给 P2 |
| **`FormAlliance`**（`:301`）→ `newAlliance`（`:325`）/`join`（`:329`/`:333`） | **无造联盟能力**（`newAlliance` 0 命中）；只有**阻止**附庸结盟（C4） | **低功能重叠，但有拦截冲突**`[推断]` | 停用后世界将基本没有新联盟（原版 AI 结盟是唯一来源，且附庸那一半被 `canJoin` 拦掉）。**建议保留我们的 `FormAlliance`，并向用户说明"联盟由我们提供，附庸/封建由它提供"**。需实测：它 `canJoin` 返回 false 会不会让我们的 `Alliance.join` 失败 |
| **`GiveGift`**（`:343`） | **无对应物**（外交大修没有赠礼） | **零** | 可保留；只受我们自己的国库与 `_goodwill` 影响 |
| **`SignPact`**（`:373`）/`RunAnnual`（`:410`） | **无对应物**（外交大修没有贸易/经济协定） | **零** | 可保留；但要意识到这是"我们向别国国民抽钱"的独立钱流，与它的贡赋（`Treasury.Income`）抢同一批 `money` |
| （我们无对应物） | V–P 全部 35 个功能 | — | 这些是它独有的增量能力，让位后**完全由它负责** |

### 3.8 让位时 A 组需要"一起停"的清单（按可停性排序）

| 优先级 | 要停的 | 对应本文章节 | 说明 |
|---|---|---|---|
| **P0 必须一起停** | 我方 `SueForPeace` 及其 `endWar` 调用 + 赎金扣款 | §3.7 第 2 行 | 与 P3/P4/P5 是同一件事的两套定价；且绕过 `Settle`（H11） |
| **P0** | 我方 `UnrestEngine` 的第二条 `startWar` 反射（组外，见前一轮分析） | — | 只停 `NationDiplomacy` 而漏掉它，等于外交没让位 |
| **P1 建议同时停** | 我方 `DeclareWar` | §3.7 第 1 行 | 避免"两套宣战"；并且它的 H1 已改写全域目标算法 |
| **P1** | 我方事件系统的后门调用（`DecisionEvents.Effects.cs` 的 `StartWarBetween`/`FormAllianceBetween`） | §3.7 | 否则事件会复活被停用的外交 |
| **P2 建议保留** | 我方 `FormAlliance` | §3.3 / §3.7 第 3 行 | **它没有替代者**，停了就没联盟 |
| **P2 建议保留** | 我方 `GiveGift` / `SignPact` | §3.7 第 4–5 行 | 零重叠 |
| **保留只读** | 我方对附庸/和约数据的**读取**（`GetOverlord`/`TreatyOf`/`Score` 等，均 `public`） | 见前一轮 §6.1 | 它把数据都暴露成 `public static`，可直读，不需要我们复刻逻辑 |

---

## 4. 未验证 / 查不到

1. **`Feudal.TryConquest` 的"换国家"在实际运行时是否会被原版 `joinAnotherKingdom` 的参数语义吃掉** —— 它用 `ref Kingdom pNewSetKingdom`（`Hooks.cs:34`/`Feudal.cs:96`）改接手方，但原版 `joinAnotherKingdom` 内部还会重算城市归属/王国移除；我**未实机验证**改 `ref` 参数的最终效果 `[未验证]`。
2. **我们的 `FormAlliance` 会不会被 `Alliance.canJoin` 的拦截挡住** —— `AiTargets.cs:151-165` 只拦"发起方是附庸"，若我们让非附庸结盟应可通；但 `DiplomacyHelpers.getAllianceTarget` 被替换（`:113-149`）是否影响 `newAlliance` 的合法性检查，**未验证**。
3. **`PeaceTalks.Settle` 是否可能在同一年被同一场战争调用两次** —— `Conclude`（`:267-275`）在密谋完成时调，`YearlyCheck`（`:245-264`）每年兜底造密谋；两者都要求 `Running(war)` 为假（`:202`/`:252`），理论上互斥，但我**未验证**多国王同时发起时的竞态 `[未验证]`。
4. **`DirectRule` 在 `vd_feudal_enabled = false` 时是否真的还会发起** —— 我按 `check_is_possible`（`DirectRule.cs:28`）与 `Free`（`:45-51`）不含该开关判定为"会"，标 `[已核实]`（代码事实）；但"AI 是否真会选中它"取决于 `Motives.Filter` 的掷骰，属 `[推断]`。
5. **`Motives.Filter` 只对"已注册动机的密谋"生效**（`Motives.cs:52-60`：只处理 `_motives` 里有的），因此**未注册动机的密谋（原版的）不受动机过滤** —— 这是设计而非缺陷，但意味着 `vd_*` 密谋与原版密谋的抽取概率不可直接比较 `[推断]`。
6. **A 组的 `Camp` 阵营是否会影响原版的 `kingdom.power`** —— `Vassals.Power`（`Vassals.cs:105`）注释称与原版公式一致，但 `Camp.Warriors/Power` 是**另外算的**（`Camp.cs:18-35`），它是否被写回 `kingdom.power`，**没查到**（未在 A 组内看到写回；可能由组外的 `Compat.cs` 处理，我未读）`[查不到]`。
7. **`Integration.ApplyTitle` 的玩家入口 UI**（特质编辑器里选 `vd_gov_province` 等）具体挂在哪个窗口 —— `ApplyTitle`（`:166-193`）被谁调用我未追到，标 `[未验证]`（可能在组外的 `Government`/`UI` 文件里）。
8. `PeaceTalks.cs` 共 568 行，我已全文读完；但 `WarWindow.showStatsRows` / `TooltipLibrary.showWar` 的原版签名我**未与反编译源码逐字比对**，行的注入是否会在某些版本报歧义异常，`[未验证]`（同类问题我们在 `PatchStatsRows` 踩过：`showStatRow` 有重载歧义）。

---

## 5. 结论

**A 组 = 35 个功能，是一个自洽的"封建—整合—和约"闭环**：附庸只能有一个宗主且不能再有附庸（V1）→ 和平手段（威逼称臣 F1）与战争手段（叛乱/攻城分封 F2/F3、独立 I1）都能产生附庸 → 附庸靠整合度在"积怨→行省"之间漂移（G1–G4）并影响参战（G4）→ 宗主衰落时附庸独立（I1）→ 战争打到一定战果由和约四档收尾（P1–P6）。

**它造战争只有一条语义（附庸独立），结束战争只有两条（和约白和平 / 和约分胜负）+ 建立附庸时顺手停战；它完全不建联盟、也不解散联盟。**

**与我们最尖锐的重叠是和谈（`SueForPeace` vs P2–P5）**：两套定价、我们的路径还绕过它的 `Settle`，而 `Hook_EndWar` 仍会执行（只是 Peace 结局下多数结算早退）。**我们唯一"必须有"的外交能力是造联盟（`FormAlliance`），因为外交大修没有替代物。**

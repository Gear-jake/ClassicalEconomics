# 分析 · 外交大修（Diplomacy Overhaul）C 组清单：军事 + 国库与账本

> 源码：`E:\code\new\第三方源码\外交大修\`（`mod.json` = 0.10.1，GUID `lapis0x0_diplomacy_overhaul`，`targetGameBuild = 719`，`UsePublicizedAssembly = true`）
> 编写方式：**只读源码**，未编译、未运行、未改任何文件。原版行为以 0.51 反编译源码 `工程\共用游戏源码\ilspy\decomp\base\` 交叉核对。
> 证据等级：`[已核实]` = 直接读到对应代码行；`[推断]` = 由代码推断但未逐行证死（例如原版内部实现、与第三方模组的交互）。
>
> **C 组范围**（本轮只读这些）：`Code\Military\{Guard,GuardAI,LocalAI,Orders(含 Transport),Armory,Siege,BoxCommand,Visuals,Military}.cs`、`Code\Economy\{Treasury,Ledger}.cs`、参考 `Code\Core\{Hooks,Clock}.cs`。
> 为把「伤害惩罚落到哪」「上缴比例从哪来」讲清楚，**跨文件只读了 4 处**（不属于 C 组文件，已在文中标出）：`Code\Government\Policies.cs` 的 `Patch_TributeRate` / `Patch_LandDamage` / `TributeRate` / 政策档位定义、`Code\Core\Safety.cs` 的 `Sys`、`Code\Core\Settings.cs`。

---

## 0. 基本盘：开关、节拍、熔断

| 项 | 内容 | 位置 |
|---|---|---|
| 唯一用户开关（军事） | NML 设置项 `vd_military_enabled`（分组 `vd_group_military`，默认 true）→ `Settings.MilitaryEnabled` → `Military.On` | `Code\Core\Settings.cs:18-19,29`、`default_config.json`、`Code\Military\Military.cs:9` |
| 关掉时做什么 | `Orders.ClearAll()`、`Guard.DisbandAll()`（禁军编队解散、兵回地方）、`Treasury.ClearArrears()`（清欠饷/减益）、`BoxCommand.Clear()`、取消神力选中；然后把全国单位 `setStatsDirty()` 重算属性 | `Code\Military\Military.cs:11-26` `[已核实]` |
| 国库**没有**独立开关 | 经济侧补丁只受 `Sys.Economy` 熔断门（见下）与 `Military.On`（少数几处）约束 | `Code\Economy\Treasury.cs:269,316,332` `[已核实]` |
| `Sys` = 熔断分组（**不是**用户开关） | `Vassal, Peace, Government, Cycle, Parliament, Military, Economy`；`Safety.On(Sys.X) => !_off[(int)X]`，某系统反复抛异常后会被自动停用 | `Code\Core\Safety.cs:14-22,53` `[已核实]` |
| 年节拍 | `KingdomManager.update` Postfix → `Clock.Yearly()`，世界时间满 60.0（`Clock.YearLength`）一次；顺序里与本组相关的三行：`Economy/Tribute → Treasury.CollectAll`、`Economy/Treasury → Treasury.UpdateAll`、**发完军饷才** `Ledger.CloseYear`、最后 `Military/Armory → Armory.UpdateAll` | `Code\Core\Clock.cs:9,21-35,58-66` `[已核实]` |
| 月节拍 | `WarManager.update` Postfix → `Clock.Monthly()`：`Military/Guard → Guard.Rebalance`、`Military/GuardAI → GuardAI.UpdateAll`（世界时间 5.0 = 原版一个月） | `Code\Core\Clock.cs:10,37-43,69-78` `[已核实]` |
| 秒节拍（禁军） | `ArmyManager.update` Postfix → `Clock.Due(ref _last, 1.0)` → `Guard.Tick()`（驻扎维持、目标失效清理、玩家命令到期交还、灭国解散） | `Code\Military\Guard.cs:621-635` `[已核实]` |
| 政策档位（议会，非模组设置） | `vd_pol_army`（禁军兵额 4 档，`{0,0.25,0.5,0.75}`）、`vd_pol_arms`（军械拨款 4 档，`{0,0.25,0.5,1}`）、`vd_pol_vassal_tax`（附庸贡赋 4 档，`{0,0.25,0.5,0.75}`）、`vd_pol_tax`（上缴比例 `{0.25,0.5,0.75}`）、`vd_pol_navy`（陆上伤害倍率，影响伤害不屈钱） | `Code\Government\Policies.cs:91,93,97,212-229,255,325-335,393-394` `[已核实]`；档位 UI 在议会面板（C 组未读） |

> ⚠️ 注意：`Policies` 里 `Army/Navy/Arms` 三项都写了 `shown = _ => Military.On`——**关掉军队大修时这三项从议会面板消失**；`vd_pol_vassal_tax` 只受 `Settings.ParliamentEnabled` 管（`Policies.VassalTaxRate`）。这也意味着：**关掉 `vd_military_enabled` 不会停掉国库/上缴/密谋/账簿**（它们拿不到 `Military.On` 的前置），只有 `Treasury.UpdateAll`（发饷）与 `Armory.UpdateAll` 会因为 `!Military.On` 直接 return。`[已核实]`（`Treasury.cs:193`、`Armory.cs:144`）

---

## 1. 功能清单

### 1.1 军事（`Code\Military\`）

| # | 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 存档键 | 开关 |
|---|---|---|---|---|---|
| M1 | **禁军编制与名额** | 自动：每年征兵时定编、每月靠拢名额、城市换国时溃散/转手 | `City.makeWarrior` Postfix（新兵分编）、`City.setCitizenJob` Prefix、`BehCheckCityActorArmyGroup.execute` Prefix（补员入编）、`CityBehCheckArmy.execute` Prefix（队长只从地方兵挑）、`Army.generateName` Prefix（`国名禁军 I/II`）、`City.joinAnotherKingdom` Postfix（经 `Hooks`） | `vd_guard`(army)、`vd_guard_member`(actor)、`vd_guard_target`(army) | `vd_military_enabled`；名额比例＝`vd_pol_army` |
| M2 | **禁军/地方军征兵门槛** | 自动：城市每次想征兵 | `City.tryToMakeWarrior` Prefix（两边都没钱不发饷就 `__result=false` 顶掉）、`City.setCitizenJob` Prefix（仓库 <10 金也允许补禁军） | 同上 | `vd_military_enabled` |
| M3 | **禁军发饷 / 欠饷解甲 / 伤害惩罚** | 自动：每年（年节拍 `Treasury.UpdateAll`） | 无原版方法改写（纯自定义逻辑）；伤害落点在 `Actor.updateStats` Postfix（跨文件 `Policies.cs:495-511`） | `vd_guard_unpaid`、`vd_guard_unpaid_penalty`(kingdom) | `vd_military_enabled` |
| M4 | **禁军国家 AI（GuardAI）** | 自动：每月 | 无补丁（由 `Clock.Monthly` 驱动）；只读兵力/压力/邻城，写 `army.data` 任务键 | `vd_army_task`、`vd_army_task_city`、`vd_army_start`、`vd_army_since` | `vd_military_enabled` |
| M5 | **地方军保守 AI（LocalAI）** | 自动：每月（`GuardAI.UpdateAll` 末尾统一跑） | 间接：`City.isOkToSendArmy` Prefix（保守兵制下"只在该出征时出兵"）、`ai.behaviours.CityBehCheckAttackZone.execute` Prefix/Postfix（驻扎时不挑目标） | `vd_army_task`、`vd_garrison` | `vd_military_enabled` + `vd_pol_army > 0` |
| M6 | **军械：制式升级 / 采购 / 回炉** | 自动：每年（年节拍最后一项） | 无原版方法改写（自建）；写 `City.data.equipment` 与 `Item.data` flag | `vd_arms_tier`(kingdom/city)、`vd_arms_role`(actor)、`vd_arms_official`/`vd_arms_local`(item) | `vd_military_enabled` + `vd_pol_arms > 0`（国家侧） |
| M7 | **军械修理接管** | 自动：士兵"要不要修装备 → 修装备"决策每帧 | `BehCheckCanRepairEquipment.execute` Prefix → **`return false`**（自己判）、`BehRepairEquipment.execute` Prefix → **`return false`**（自己修、自己扣钱） | 无 | `vd_military_enabled` |
| M8 | **攻城修正** | 自动：攻城战 | `ai.behaviours.BehCityActorCheckAttack.execute` Postfix（队长进城后直奔最近守军/城心）、`City.updateCapture` Prefix+Postfix（攻方 ≥5×守方时补进度，满 100 直接 `finishCapture`） | 无 | `vd_military_enabled` |
| M9 | **军令：进攻 / 驻扎 / 扎营** | 玩家：三种入口——①右键框选/单击选中的军队 ②神力「指挥军队」「举国进攻」「交还军队」③点了已驻扎目标＝解除；AI：`GuardAI`/`LocalAI` 也走同一 API | `BehFindRandomTile.execute` Prefix（队长走驻点）、`TaxiManager.newRequest` Prefix（禁跨单重复拼单）、`Actor.isAbleToSkipPriorityLevels` Postfix（驻扎不许跳优先级摸鱼）、`City.isOkToSendArmy` Prefix（跳过"兵力 70%"门槛）、`CityBehCheckAttackZone.execute` Prefix+Postfix、`BehCheckCityActorArmyGroup.execute` Postfix（跨城补员）；另改写资产 `warrior_army_follow_leader` 的 `action_check_launch` | `vd_garrison`、`vd_hold`、`vd_army_task`；进攻命令另存**内存** `_forced`（不存档，读档即交还 AI） | `vd_military_enabled` |
| M10 | **框选指挥（BoxCommand）** | 玩家：**缩远（小地图视图）**左键框选 → 右键下令；Esc 取消 | `PlayerControl.checkSquareMultiSelection` Prefix、`checkSelectedUnits` Prefix、`tryToMoveSelectedUnits` Prefix、`isSelectionHappens` Postfix、`Zones.getForcedMapMode` Postfix、`HotkeyLibrary.escapeAction` Prefix | 无（纯内存 `_armies`） | `vd_military_enabled` |
| M11 | **跨海运兵（Transport）** | 自动：下令目标与军队不同岛时 | `TaxiManager.newRequest` Prefix（见 M9）；其余是**构造原版 `TaxiRequest` + 把船 `assign` 给单子**，必要时 `World.world.units.createNewUnit(运输船 assetId, 港口水域)` **新造船** | 无（原版 `TaxiRequest` 不存档语义未证） | `vd_military_enabled` |
| M12 | **军队视觉（兵种旗/军旗/人数）** | 自动：每帧画地图精灵 | 改写资产 `AssetManager.quantum_sprites["armies"].draw_call`（照抄 `QuantumSpriteLibrary.drawArmies`，只改人数显示与旗子贴图）；新增 `vd_arrows`、`vd_zones` 两个地图精灵；把 `square_selection.render_map` 打开 | 无 | `vd_military_enabled`（关掉走原版 `drawArmies`） |
| M13 | **军队大修总开关** | 玩家：设置面板 | 见 §0 | 无 | `vd_military_enabled` |

### 1.2 国库与账本（`Code\Economy\`）

| # | 功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法名 + 文件:行） | 存档键 | 开关 |
|---|---|---|---|---|---|
| E1 | **城主上缴改道（国王只分一份，其余进国库）** | 自动：原版每次"城主碰上交税" + 每年年节拍 `Treasury.CollectAll` 补交一次 | `BehActorGiveTax.payTributeToKing` Prefix → **`return false`**（顶掉原版，自算分配）；`Kingdom.getTaxRateTribute` Prefix → `return false`（上缴比例改由 `vd_pol_tax` 决定，仅议会开启时） | `vd_treasury`(kingdom)、`vd_ledger_tax`/`vd_ledger_tax_last`(city) | **无独立开关**；比例档 `vd_pol_tax`（需 `vd_parliament_enabled`） |
| E2 | **国库（本模组自建的钱池）** | 内部 API | 无原版方法改写 | `vd_treasury`(kingdom，`data.set/get`，`Mathf.Max(0,…)` 不为负) | 无 |
| E3 | **附庸贡赋** | 自动：国库每笔进账时按比例抽给宗主；档位由议会 AI 决策（`Treasury.TributeBest` 用好感×实力算风险） | 无 | `vd_treasury`；账本 `vd_ledger_{n}` | `vd_pol_vassal_tax` + `vd_parliament_enabled` |
| E4 | **地方兵军饷 / 欠饷解甲** | 自动：每年（`Treasury.UpdateAll` → 每城 `Pay`） | `City.tryToMakeWarrior` Prefix（欠饷/养不起就不征） | `vd_unpaid`、`vd_unpaid_penalty`(city) | 无独立开关（`Military.On` 关掉则整段不发饷） |
| E5 | **国王发起密谋改花国库** | 自动：国王挑/发起密谋时 | `PlotAsset.checkIsPossible` Prefix/Postfix（只设静态 `PlotPayer`）、`PlotManager.newPlot` Prefix/Postfix、`Actor.hasEnoughMoney` Prefix → `return false`（改读国库）、`Actor.spendMoney` Prefix → `return false`（改扣国库，**原版扣国王自己的钱被跳过**） | `vd_treasury`；账本 `vd_ledger_plot` | `Sys.Economy`（熔断） |
| E6 | **账簿与流向图** | 自动：每年结账 + 每个一次性事件记一行；玩家看国库窗口 | 无原版方法改写 | `vd_ledger_{i}`、`vd_ledger_last_{i}`、`vd_ledger_closed`、`vd_ledger_log`(kingdom)；`vd_ledger_tax`/`vd_ledger_tax_last`(city) | 无 |
| E7 | **欠饷伤害惩罚（落点）** | 自动：单位属性重算 | `Actor.updateStats` Postfix（跨文件 `Policies.cs:495-511`）：`damage *= 1 - Treasury.Penalty(actor)`，与天命周期、海军方针相乘 | `vd_unpaid_penalty`(city) / `vd_guard_unpaid_penalty`(kingdom) | `vd_military_enabled`（`Treasury.Penalty` 首行 `!Military.On` 即返 0） |

---

## 2. C 组补丁总表（逐处：改了原版什么）

**C 组自有挂点 32 个**（`Code\Military` + `Code\Economy` 内 32 处 `[HarmonyPatch]`），另有 **5 个跨文件挂点**会把控制流送进 C 组代码。

### 2.1 军事（24 个）

| # | 原版方法 | 类型 | 行为 | 位置 |
|---|---|---|---|---|
| 1 | `BatchActors.b4_checkTaskVerifier` | Prefix，**无条件 `return false`** | 照抄原版批循环，逐单位：非禁军直接调原版；禁军的兵 `Guard.Enter/Exit` 换目标后再调；单单位异常走 `Isolation` | `Guard.cs:416-443` |
| 2 | `BatchActors.b6_0_updateDecision` | Prefix，**无条件 `return false`** | 同上；循环后额外 `__instance._cur_container.Clear()` | `Guard.cs:445-473` |
| 3 | `BatchActors.b6_updateAI` | Prefix，**无条件 `return false`** | 同上 | `Guard.cs:475-502` |
| 4 | `ai.behaviours.BehCheckCityActorArmyGroup.execute` | Prefix，条件性 `return false` | 禁军成员 → 编入最近的禁军编队（`Guard.Enlist`）或新建编队；非成员在禁军编队里 → 先离队再交原版 | `Guard.cs:505-529` |
| 5 | `ai.behaviours.CityBehCheckArmy.execute` | Prefix，条件性 `return false` | 城市建地方军时**只从"非禁军"的地方兵**里挑队长（都城全是禁军 ⇒ 都城没有地方军） | `Guard.cs:532-553` |
| 6 | `City.setCitizenJob` | Prefix，条件性 `return false` | 仓库金 <10、且要补禁军名额时，绕开原版"仓库要有 10 金"直接 `tryToMakeWarrior` | `Guard.cs:557-571` |
| 7 | `City.makeWarrior` | Postfix（不改原版） | 新兵落定后：够条件就打 `vd_guard_member`，否则清掉 | `Guard.cs:574-586` |
| 8 | `Army.generateName` | Prefix，条件性 `return false` | 禁军编队改名「国名禁军 Ⅰ/Ⅱ…」（国家改名后原版会重生名字，这里接管） | `Guard.cs:589-603` |
| 9 | `Army.save` | Prefix（只改字段） | 编队没有城、记录的王国已灭亡时把 `_kingdom` 置 null，避免存档写已回收对象而报错 | `Guard.cs:607-619` |
| 10 | `ArmyManager.update` | Postfix | 1 秒一次 `Guard.Tick()`（驻扎维持 / 目标失效清理 / 玩家命令到期交还 / 灭国解散） | `Guard.cs:621-635` |
| 11 | `ai.behaviours.BehFindRandomTile.execute` | Prefix，条件性 `return false` | 队长"随机走动"时改走召回/驻点地块 | `Orders.cs:594-610` |
| 12 | `TaxiManager.newRequest` | Prefix，条件性 `return false` | 士兵已在有效 `TaxiRequest` 里时不许原版再拼单（配合 Transport 自建单） | `Orders.cs:613-627` |
| 13 | `ai.behaviours.BehCheckCityActorArmyGroup.execute` | Postfix（不改原版） | 跨城补员：队长在本国任意城内 + 同大陆 ⇒ 新兵自己走过去入队（原版要回"军队所属城"才能补） | `Orders.cs:631-649` |
| 14 | `Actor.isAbleToSkipPriorityLevels` | Postfix | 驻扎/扎营时置 `false`：士兵不许跳过优先级去闲逛社交 | `Orders.cs:653-665` |
| 15 | `City.isOkToSendArmy` | Prefix，条件性 `return false` | 玩家下令的军队 / 禁军正在执行 AI（`Guard.Acting`）⇒ 直接放行；保守兵制的地方军 ⇒ 只看 `LocalAI.Sends` | `Orders.cs:669-689` |
| 16 | `ai.behaviours.CityBehCheckAttackZone.execute` | Prefix + Postfix | 驻扎的军队不挑进攻目标（`Orders.KeepStation`）；Postfix 清理失效的强制进攻 | `Orders.cs:692-717` |
| 17 | `ai.behaviours.BehCityActorCheckAttack.execute` | Postfix | 攻方队长已在自己要打的城里 ⇒ `beh_tile_target` 指向最近守军，没守军就指城心（解决"几百人永远碰不到最后一个人"） | `Siege.cs:82-103` |
| 18 | `City.updateCapture` | Prefix（只记录 `_capture_ticks`）+ Postfix | 若原版这一轮因"城里还有守方"没推进，而攻方 ≥ 守方×5 ⇒ 补一轮进度；满 100 直接 `finishCapture(attacker)` | `Siege.cs:105-130` |
| 19 | `BehCheckCanRepairEquipment.execute` | Prefix，**`return false`** | 自算"要不要修"：跳过自家制式装备（由军械年度维修负责），其余照原版判 `pActor.money >= cost` | `Armory.cs:454-482` |
| 20 | `BehRepairEquipment.execute` | Prefix，**`return false`** | 自己修 + 自己 `pActor.spendMoney(cost)` + `item.fullRepair()`；已修过一部分时异常也不再交原版（防重复扣钱） | `Armory.cs:484-520` |
| 21 | `PlayerControl.checkSquareMultiSelection` | Prefix，条件性 `return false` | 照抄原版判定，**去掉"缩远就关框选"那一段** ⇒ 小地图视图也能左键框选 | `BoxCommand.cs:164-199` |
| 22 | `PlayerControl.checkSelectedUnits` | Prefix，条件性 `return false` | 缩远时框选结束 → 选**军队**（`BoxCommand.SelectInBox`）；拉近时清空军队选择走原版选单位 | `BoxCommand.cs:233-253` |
| 23 | `PlayerControl.tryToMoveSelectedUnits` | Prefix，条件性 `return false` | 右键：选中军队 ⇒ 按军队下令（`BoxCommand.RightClick`），否则走原版 | `BoxCommand.cs:272-288` |
| 24 | `PlayerControl.isSelectionHappens` | Postfix | 缩远框选时不把镜头拉近（原版 `MoveCamera.zoomToBounds`） | `BoxCommand.cs:257-269` |
| 25 | `Zones.getForcedMapMode` | Postfix | 框选了军队且没有神力 ⇒ 强制城市视图（方便挑目标城） | `BoxCommand.cs:202-214` |
| 26 | `HotkeyLibrary.escapeAction` | Prefix，条件性 `return false` | 有框选军队时 Esc 先清框选（有窗口打开时让给原版） | `BoxCommand.cs:218-230` |

> 计数说明：上表 26 行＝军事文件内 **26 处 `[HarmonyPatch]`**，逐文件为 `Guard` 10、`Orders` 6、`BoxCommand` 6、`Siege` 2、`Armory` 2；其中 `BehCheckCityActorArmyGroup.execute` 在 `Guard.cs:505`（条件性顶掉，改入编）与 `Orders.cs:631`（纯 Postfix，跨城补员）**各有一处补丁类**，故分两行列。C 组合计 32 处（军事 26 + 国库与账本 6）。

### 2.2 国库与账本（6 个）

| # | 原版方法 | 类型 | 行为 | 位置 |
|---|---|---|---|---|
| 27 | `BehActorGiveTax.payTributeToKing` | Prefix，**`return false`** | 顶掉原版"全部进国王腰包"：按 `pTaxRate` 拆成 城库 / 城主 / 国王 / 国库四份，再 `paidTax` 清 loot（见 R1） | `Treasury.cs:264-275` |
| 28 | `City.tryToMakeWarrior` | Prefix，条件性 `return false` | 禁军/地方军都没有"养得起"的空额时 `__result=false` | `Treasury.cs:278-292` |
| 29 | `PlotAsset.checkIsPossible` | Prefix + Postfix | 只给静态 `Treasury.PlotPayer` 赋值/清空（把"谁在付钱"传给 31/32） | `Treasury.cs:295-301` |
| 30 | `PlotManager.newPlot` | Prefix + Postfix | 同上 | `Treasury.cs:303-309` |
| 31 | `Actor.hasEnoughMoney` | Prefix，条件性 `return false` | `PlotPayer == 该国王` ⇒ 改成查国库余额 | `Treasury.cs:311-325` |
| 32 | `Actor.spendMoney` | Prefix，条件性 `return false` | `PlotPayer == 该国王` ⇒ 改从国库扣（**原版扣国王自己的钱这一步被跳过**），并记账 | `Treasury.cs:327-349` |

### 2.3 跨文件挂点（控制流进入 C 组；不属于 C 组文件）

| # | 原版方法 | 做了什么与 C 组有关 | 位置 |
|---|---|---|---|
| a | `City.joinAnotherKingdom` | Postfix → `Guard.OnCityChanged`：城被攻占时该城禁军就地溃散（`stopBeingWarrior`），和平转手时退出禁军归新国家地方军；Prefix 还可能被附庸分封顶掉 | `Hooks.cs:31-56` |
| b | `KingdomManager.update` | Postfix → 年节拍（含本组三条：上缴补交 / 发饷 / 结账 / 军械） | `Clock.cs:57-66` |
| c | `WarManager.update` | Postfix → 月节拍（`Guard.Rebalance` / `GuardAI.UpdateAll`） | `Clock.cs:69-78` |
| d | `Kingdom.getTaxRateTribute` | Prefix → 上缴比例改由 `vd_pol_tax` 档位决定（0.25/0.5/0.75），仅 `vd_parliament_enabled` 时生效 | `Policies.cs:478-491` |
| e | `Actor.updateStats` | Postfix → `damage *= 1 - Treasury.Penalty(actor)`（欠饷伤害惩罚的**唯一落点**） | `Policies.cs:495-511` |

---

## 3. 重点问题逐条结论

### 3.1 禁军（Guard）是什么？

- **定义**：把「都城的全部兵额」+「其他城按 `vd_pol_army` 档位上调的兵额」编成**不隶属城市的原版军队**（`Army.clearCity()` ⇒ 存档里城号为空，读档不会挂回城），由**国库发饷**、**国家 AI（GuardAI）指挥**；每支编队上限 **100 人**（`GroupCap`），满了另起一支，编队名「国名禁军 Ⅰ/Ⅱ…」。`[已核实]`（`Guard.cs:9-33,199-231`）
- **怎么招募**：不是独立入口——原版城市照常 `makeWarrior` 出兵，**新兵落定时**由 `Guard.OnMadeWarrior` 决定进禁军还是地方军。条件是三合一：①该国**没欠饷**；②该城禁军人数 < 名额（都城＝全部兵额；其他城＝`round(兵额 × 档位)`）；③**国库余额 ≥（全国禁军人数+1）× 0.5**（=一年饷）。`[已核实]`（`Guard.cs:32-33,77-104`）
- **地方兵**：名额 = `城兵额 - 禁军名额`；条件 = 本城没欠饷 + 本城仓库金 ≥（本地兵数+1）×0.5。`CanRecruit = 禁军名额有空 或 地方兵名额有空`；两边都不行时 `City.tryToMakeWarrior` 被 Prefix 顶成 `false`。`[已核实]`（`Guard.cs:84-94`、`Treasury.cs:278-292`）
- **编制维护**：每月 `Rebalance` 让各城禁军人数向名额靠拢——多了把"在本国境内、没在打仗、非队长"的兵退回地方，少了从同类地方兵上调；被攻占的城市其禁军**就地溃散**。`[已核实]`（`Guard.cs:285-344`）
- **发饷 / 欠饷 / 解甲**（每年，`Treasury.UpdateAll` → `Guard.Pay`）：
  - 应发 = 禁军人数 × **0.5**；实发 = `Treasury.Take(kingdom, 应发)`（国库不足则只扣到 0）；
  - 欠饷比例 `shortShare = (应发-实发)/应发`；
  - **解甲人数** = `ceil( ceil(欠饷额/0.5) × 0.25 )`（每年解掉欠饷士兵的 1/4，队长不动）；
  - **伤害减益**：`min(0.25, 累计 + 0.1 × shortShare)`，付清后每年 `-0.1` 恢复；值落在 `kingdom.data` 的 `vd_guard_unpaid_penalty`，由 `Actor.updateStats` Postfix 乘进去（`damage *= 1 - penalty`）。`[已核实]`（`Guard.cs:382-410`、`Treasury.cs:160-177,151-155`、`Policies.cs:495-511`）
  - 地方兵同一套算法，键在 `city.data`（`vd_unpaid` / `vd_unpaid_penalty`），发饷从**城市仓库**出。`[已核实]`（`Treasury.cs:203-220`）
- **`Guard.Swap` 是什么**：一个**只用于"临时换目标"的保存/还原结构**，不是补丁类：
  ```csharp
  public struct Swap { public City city; public City target; public TileZone zone; }
  ```
  `Guard.Enter(actor)`（`Guard.cs:155-168`）：若 `actor.army` 是禁军编队且 `actor.city != null`，先备份**该兵户籍城**的 `target_attack_city` / `target_attack_zone`，然后把户籍城的这两个原版字段**换成编队的目标**（`vd_guard_target` 对应城市 + 随机建筑/区块，`Guard.Zone/Target`），并置 `Guard.Acting = actor`（供 `City.isOkToSendArmy` 认出"禁军正在执行 AI"而放行出兵门槛）。`Exit` 还原并清 `Acting`。
  **为什么需要**：原版"队长挑落点 / 士兵跟随队长 / 目标是否有效 / 跨海叫船 / 出兵门槛"读的都是**士兵户籍城的进攻目标**；禁军的兵分散在各城，编队本身没有城，所以只能在他们执行 `b4_checkTaskVerifier` / `b6_0_updateDecision` / `b6_updateAI` 的那一下临时替换。`[已核实]`（`Guard.cs:141-176`）
- **为什么打 3 个批处理补丁而不是挂在单位方法上**：`b4/b6` 是每帧对每个单位跑的热路径，挂在 `Actor` 方法上开销太大；三个 Prefix 都**照抄原版循环**并 `return false`，逐单位 `try/catch`（`Isolation.ActorFailed`），保留原版 `check()` / `isPaused()` 早退语义。`[已核实]`（`Guard.cs:413-502`）
- **`ArmyManager.update`**：1 秒一次的维护（`Guard.Tick`）；**`Army.save`**：只把"已灭亡国家的 `_kingdom`"置空，防存档写回收对象。`[已核实]`（`Guard.cs:253-281,605-635`）

### 3.2 军械（Armory）

- **六档制式**：铜 / 青铜 / 铁 / 钢 / **秘银** / **精金**（`Tiers[]`），材料：前四档用 `common_metals` ×1/2/3/4，官价 2/份、商队价 5/份；秘银/精金用 `mythril`/`adamantine` ×1，官价 20/40、**商队不卖**（`import=0`）。装备价值 10/15/30/40/50/70（升档达标判据）。每件另加"工钱" `ceil(value/10)`。`[已核实]`（`Armory.cs:42-59,121-132`）
- **两套预算**：国家（给禁军，`Policies.Arms` 档 `{0,25%,50%,100%}`，**>1 档（Replacement）才升制式**，否则只补缺）与城市（给本城地方兵，固定 **50%**，总是可升档）；各自先留 2 年军饷，城市额外留 **100 金**（一栋最贵建筑的钱）；材料每城留底 **10** 份。`[已核实]`（`Armory.cs:27-40,142-171,204-205,419-425`）
- **升档**：达标士兵（四槽都不低于现行制式）≥ `max(编制, 在册) × 0.9` 且**材料够全军换装**（秘银/精金要求本国/本城存货 ≥ 人数×4×份数）才升一档。`[已核实]`（`Armory.cs:138-140,180-186`）
- **采购（`Buy`）**：先在"本国各城（国家）/本城（城市）"仓库里按**官价**买（城市自用**不付钱**，`DomesticPrice=0`），按"存货多的城先出"顺序 `takeResource(材料)` 并 `addResourcesToRandomStockpile("gold", n×价)` 付给卖方城；普通金属不够的部分按**商队价**记账（钱随整笔支出从城市/国库扣，等于流出模组体系）。`[已核实]`（`Armory.cs:430-449,122-128`）
- **发装备**：从"制式档"往下挑买得到的一档（不比手上差），`World.world.items.generateItem(...)` 生成（国家 3 次词条 / 城市 2 次），打 `vd_arms_official` / `vd_arms_local` flag；**换下的**旧装备：自家造的按材料官价 **50%** 回炉退钱，别处来的/士兵自己的还给户籍城仓库（`pActor.city.tryToPutItem`）。`[已核实]`（`Armory.cs:377-416`）
- **回收**：仓库里已有比身上好的装备就直接拿来穿（武器要合兵种：弓手只拿弓、近战只拿近战），不花钱。`[已核实]`（`Armory.cs:252-283`）
- **修理接管**：`BehCheckCanRepairEquipment.execute` 与 `BehRepairEquipment.execute` 两个 Prefix **都 `return false`**，即**原版"有兵营免费修"这段被完全接管**：
  - 自家制式装备（`Maintained()`：禁军的 official / 地方兵的 local）→ **跳过**，改由 `Armory.Repair` 每年按损耗收费（`ListPrice × 0.5 × (1-耐久%)`），钱从城市仓库/国库出；
  - 其余装备 → 模组按原版语义自己判、自己 `pActor.spendMoney(cost)` + `item.fullRepair()`（钱从**士兵自己的 `ActorData.money`** 出）。
  `[已核实]`（`Armory.cs:223-248,454-520`）

### 3.3 攻城（Siege）

- 只有两处改动，**对所有军队生效**（不只禁军）：
  1. `BehCityActorCheckAttack.execute` Postfix：攻方队长已进入目标城 ⇒ `beh_tile_target` 改成**最近的可占城守军**（战士/城主/国王）；城里没人了改指城心。`[已核实]`（`Siege.cs:82-103`，守军筛选 `:41-55`）
  2. `City.updateCapture` Prefix 记 `_capture_ticks`、Postfix 若"原版这轮没涨"且**攻方人数 ≥ 守方 × 5**（`OverwhelmRatio`）⇒ 直接把 `being_captured_by` 设为攻方、补 `1 + elapsed` 进度；满 100 调 `finishCapture(attacker)`。`[已核实]`（`Siege.cs:57-79,105-130`）
  - 为什么需要：原版 `updateCapture` 在"城里还有守方站在城内"且进度 ≥5 时直接 return（`decomp base\City.cs:1351`），大城里几百人可能永远碰不到那一个人。`[已核实]`（反编译交叉核对）
- **破城后是否屠城/掠夺？——不。** 原版 `City.finishCapture` 只做：国王弃城 → 清占领进度 → 重算邻城 → 攻方幸福度+ / 守方幸福度- → `removeSoldiers()`（把守军**降级为平民**并解散军队）→ `joinAnotherKingdom(kingdom, pCaptured:true)`。**没有任何金币转移、没有杀人**。模组也不额外加掠夺/屠杀。`[已核实]`（`decomp base\City.cs:2118-2140` + `removeSoldiers` `:2199-2206`）
  - 唯一"钱味"的间接影响：城易主后该城禁军溃散（`Guard.OnCityChanged`），下一轮军饷/名额/军械预算随之变化。`[已核实]`

### 3.4 军令（Orders）与框选指挥（BoxCommand）

- **框选指挥确实是"玩家操控军队"的能力**（不是只读展示）：
  - 入口 A：**缩远（小地图）**左键框选 → `checkSelectedUnits` 改成选**军队**（只取框里军队最多的那个国家），右键 `tryToMoveSelectedUnits` → `BoxCommand.RightClick`：
    - 点**敌国城市** → `Orders.Attack`：必要时 `World.world.diplomacy.startWar(...)` **直接宣战**，再把 `_forced[army]=target`（内存）+ 写编队/城市目标；
    - 点**本国/友方城市** → 驻扎；点**城外空地** → 扎营；点**已经驻扎/扎营的同一处** → **解除命令**交还 AI。
  - 入口 B：三个神力按钮（`vd_command_army` / `vd_order_kingdom_attack` / `vd_release_army`）—— 点击处理在 `Code\Powers\Powers.cs:260` 起的 `ClickCommandArmy` 等（**C 组未逐行读**，只核对了常量与它调用 `Orders.CommandArmy`，`[推断]` 到具体交互细节）。
  - 入口 C：AI 也走同一套 `Orders.Order / MoveArmy`（`GuardAI`、`LocalAI`），但 AI 下的命令**不算玩家命令**（不打 `TaskPlayer`）。
  `[已核实]`（`BoxCommand.cs:40-160,233-288`、`Orders.cs:382-443`）
- **`Orders` 是什么**：军队命令层——进攻（`_forced` 内存 + 写城市/编队目标）、**驻扎**（`vd_garrison`，可驻附庸/宗主/盟友城）、**扎营**（`vd_hold`，城外空地 ±4 格）、召回（`_rally`，一次性把队长拉向目标）、举国进攻（`AttackWithKingdom`）、交还（`ReleaseCommand`）。命令**存在 `army.data`**（读档仍生效），只有"进攻命令"是内存态（读档即交还 AI）。驻扎/扎营期间：不挑进攻目标、队长被 `PushToStation` 强制赶路、士兵被禁止跳优先级摸鱼。`[已核实]`（`Orders.cs:9-451`）
- **`Transport` 是什么**：**跨海运兵**，不是寻路也不用原版拼单——每支军队单独建一张 `TaxiRequest`（起点＝队长脚下），从本国港口里挑"离军队最近且能开到目标岛"的码头，再配一艘**离码头最近、空闲、无客**的运输船（`is_boat_transport` + `taxi_request == null` + 无乘客）；没有船就**在码头水域 `createNewUnit` 造一艘**。`TaxiManager.newRequest` 被 Prefix 挡住，防止原版把同一个兵拼进第二张单。`[已核实]`（`Orders.cs:453-592,613-627`）

### 3.5 Visuals（兵种视觉 / 军旗）

- 兵种本身**没有**独立贴图系统；做的是**地图层面**的三件事：
  1. 新增两个 `QuantumSpriteAsset`：`vd_arrows`（出兵方 → 鼠标的箭头）、`vd_zones`（目标区域高亮，红=进攻 / 绿=驻扎 / 白=已驻扎）；
  2. **接管原版 `armies` 精灵的 `draw_call`**：照抄 `QuantumSpriteLibrary.drawArmies`，只改两处——① 人数文字只在"选中的军队 / 玩家下过令的军队"上显示（红=进攻、绿=驻扎），原版调试选项 `ShowAmountNearArmy` 打开则全显；② 旗子贴图：禁军用 `ui/Icons/vd_flag_guard`（金边深底金星），地方军用原版 `minimap_flag`；
  3. 打开 `square_selection.render_map`，让小地图视图也能看到框选矩形。
  `[已核实]`（`Visuals.cs:17-121`）

---

## 4. 钱流对账表

> 钱池代号：**①`Actor.data.loot`**（城主战利品，原版字段）、**②`ActorData.money`**（个人金币，原版字段）、**③`City` gold 资源**（城市仓库，`takeResource`/`addResourcesToRandomStockpile`/`getResourcesAmount`）、**④`Kingdom.data` 自定义键 `vd_treasury`**（模组自建国库，**不是**原版字段）、**⑤材料资源**（`common_metals`/`mythril`/`adamantine`）、**⑥模组外**（商队/虚无）。

| # | 钱流 | 从谁扣 | 加到谁 | 代码位置 | 涉及的原版方法 | 动哪口锅 | 开关 |
|---|---|---|---|---|---|---|---|
| **R1** | **城主上缴拆四份**（本组最核心的一条） | 城主 `loot` **全额**（读 `pActor.loot`，随后 `paidTax` 清空） | ①城主自己 `addMoney(rest-toCity)` → ②；②户籍城 `addResourcesToRandomStockpile("gold", rest×0.5)` → ③；③国王 `pKing.addLoot(tribute×0.2)` → ①；④国库 `Income(kingdom, tribute-国王份)` → ④ | `Treasury.cs:227-243` | `BehActorGiveTax.payTributeToKing`（**Prefix `return false` 顶掉原版**，`:264-275`）；`paidTax` 为原版方法 | ①②③④ **全部** | 无独立开关；比例档 `vd_pol_tax`（需议会开关） |
| **R2** | **附庸贡赋**（国库进账时顺带抽成） | 附庸国库 ④ | 宗主国库 ④（`Treasury.Add`） | `Treasury.cs:40-55`（`Income`）；档位 `Policies.cs:393-397` | 无 | ④ | `vd_pol_vassal_tax` + `vd_parliament_enabled` |
| **R3** | **战败赔款**（**B 组**，列此仅因共用同一钱池） | 败方国库 ④（按比例 `Treasury.Get × rate%`，截断到余额） | 胜方国库 ④ | `Code\Diplomacy\PeaceTalks.cs:377-389`（B 组） | 无 | ④ | 议会/和平谈判（B 组） |
| **R4** | **军械回炉退款** | 无（销毁 `Item`，换钱） | 城市仓库 ③，或国库 ④（`Refund`） | `Armory.cs:93-102`（`Refund`）、`:404-416`（`Retire`） | 无 | ③④ | `vd_military_enabled` |
| **R5** | **国家按官价收购各城材料**（付款给卖方城） | 卖方城 **⑤材料**（`takeResource(资源, n)`） | 卖方城 **③gold**（`n × 官价`；城市自用不付钱） | `Armory.cs:430-449`（`Buy`）、`:83-84`（`DomesticPrice`） | 无 | ③⑤ | `vd_military_enabled` + `vd_pol_arms > 0` |
| **E1** | **地方兵军饷** | 本城仓库 ③（`Mathf.Min(应发, 库存)` 截断） | **无接收方 ⇒ 金币被销毁** | `Treasury.cs:203-220`（`Pay`，`:207-208`） | 无（`City.tryToMakeWarrior` 另有前置拦截） | ③ | 无独立开关；`Military.On` 关掉不发饷 |
| **E2** | **禁军军饷** | 国库 ④（`Treasury.Take`，截断到余额） | **无接收方 ⇒ 销毁** | `Guard.cs:382-410`（`:392-394`） | 无 | ④ | `vd_military_enabled` |
| **E3** | **国家置办军械** | 国库 ④（`Arsenal.Spend`，`city==null` 分支） | **无接收方 ⇒ 销毁**（换成装备） | `Armory.cs:86-91`（`Spend`）、`:204-221`（预算） | 无 | ④ | `vd_pol_arms > 0` |
| **E4** | **城市置办军械** | 本城仓库 ③（`takeResource("gold", min(金额, 余额))`） | **无接收方 ⇒ 销毁** | `Armory.cs:86-91`、`:159-169` | 无 | ③ | `vd_military_enabled` |
| **E5** | **自家制式装备年度维修费** | 城市仓库 ③ 或 国库 ④ | **无接收方 ⇒ 销毁** | `Armory.cs:223-248`（`Repair`） | 无 | ③④ | `vd_military_enabled` |
| **E6** | **士兵自修"非自家"装备** | **士兵本人 ②**（`pActor.spendMoney(cost)`，原版同语义） | 无（**销毁**；原版行为，模组只是接管了执行） | `Armory.cs:490-519` | `BehRepairEquipment.execute`（**Prefix `return false`**）、`BehCheckCanRepairEquipment.execute`（同） | ② | `vd_military_enabled` |
| **E7** | **国王发起密谋** | 国库 ④（`Treasury.Take`） | 无（密谋成本，销毁） | `Treasury.cs:327-349` | `Actor.spendMoney`（**Prefix `return false`**）、`Actor.hasEnoughMoney`（Prefix）；上下文来自 `PlotAsset.checkIsPossible` / `PlotManager.newPlot` | ④；**并且原版"扣国王自己 ②"被跳过** | `Sys.Economy`（熔断） |
| **E8** | **商队外购材料**（含在 E3/E4 的成本里，单列说明钱去哪） | 已由 E3/E4 从 ③/④ 扣（`Cost` 里 `rest × 商队价`） | **模组体系外**（`[推断]`：无任何对象收到这笔钱，等于净流出/销毁） | `Armory.cs:122-132`（`Cost`）、`:49-59`（`import` 价） | 无 | ③④ → ⑥ | 同上 |
| — | **欠饷解甲**（非钱流，但改变后续军饷基数） | — | — | `Treasury.cs:160-177`（`Settle` 返回解甲人数）、`Guard.cs:399-409`、`Treasury.cs:209-219` | `Actor.stopBeingWarrior()`（原版） | 无直接钱流 | `vd_military_enabled` |
| — | **欠饷伤害惩罚**（非钱流） | — | — | 值：`Treasury.cs:144-155`、`Guard.cs:56-61`；落点：`Policies.cs:495-511` | `Actor.updateStats`（Postfix 乘 `1-penalty`） | 无直接钱流 | `vd_military_enabled` |

### 4.1 哪些会动原版三池（判断"是否抢同一个钱池"的唯一依据）

| 原版钱池 | 本模组是否写 | 具体写点 | 证据 |
|---|---|---|---|
| **`Actor.data.loot`**（城主/国王战利品） | **会写**（读+清空+给国王加） | 读 `pActor.loot`、`pKing.addLoot(toKing)`、`pActor.paidTax(...)` 清空 | `Treasury.cs:229-239` `[已核实]` |
| **`ActorData.money`** | **会写**（且有"拦截原版写入"） | 城主自留 `pActor.addMoney(rest-toCity)`（`:235`）；士兵修装备 `pActor.spendMoney`（`Armory.cs:502`）；**国王密谋时原版 `spendMoney` 被 Prefix 跳过**（`Treasury.cs:336,347`） | 同上 `[已核实]` |
| **`City` 的 gold 资源** | **会写**（双向：入城 + 出城） | 入：`addResourcesToRandomStockpile("gold", …)`（`Treasury.cs:234`、`Armory.cs:96,446`）；出：`takeResource("gold", …)`（`Treasury.cs:208`、`Armory.cs:89`）；只读：`getResourcesAmount("gold")`（`Guard.cs:90,565`、`Armory.cs:78,207`） | `[已核实]` |
| **`Kingdom.data`** | **会写**，但只用**自定义键**（`vd_treasury` + `vd_ledger_*`），**不碰任何原版字段** | `Treasury.Add/Get`（`Treasury.cs:26-36`）、`Ledger.Record`（`Ledger.cs:32-38`） | `[已核实]`；原版 `Kingdom` 没有"金币"字段（反编译 `Kingdom.cs` 无 money 成员）`[推断]`（未逐字段核对） |
| **材料资源**（`common_metals`/`mythril`/`adamantine`） | **会写** | `takeResource(资源, n)`（`Armory.cs:445`） | `[已核实]` |

### 4.2 与帝盒 / 我方的冲突判断（供兼容裁决用）

1. **同一原版钱池（真冲突）**：`Actor.loot`、`ActorData.money`、`City` gold 资源这三口锅，本模组**都直接读写**；任何第三方模组只要也在这三口锅上收/发钱，就是"同一笔钱被两套规则各算一次"。`[已核实]`
2. **`vd_treasury` 是**本模组自建键**：帝盒若用 `KingdomExtraData.Money` 之类的自有国库，两者是**两个不同的池**——但**进水口是同一笔**（城主上缴 / 城市仓库 / 居民），所以"不撞字段、撞源头"。`[推断]`（帝盒侧字段名未在本轮核对）
3. **Prefix `return false` 抢占点**（谁后挂谁生效 / 直接覆盖原版行为，最容易被别的模组撞）：
   `BehActorGiveTax.payTributeToKing`、`City.tryToMakeWarrior`、`Actor.hasEnoughMoney`、`Actor.spendMoney`、`City.setCitizenJob`、`City.isOkToSendArmy`、`BehCheckCanRepairEquipment.execute`、`BehRepairEquipment.execute`、`BehCheckCityActorArmyGroup.execute`、`CityBehCheckArmy.execute`、`CityBehCheckAttackZone.execute`、`BehFindRandomTile.execute`、`TaxiManager.newRequest`、`PlayerControl.checkSquareMultiSelection / checkSelectedUnits / tryToMoveSelectedUnits`、`HotkeyLibrary.escapeAction`、`Army.generateName`、`Kingdom.getTaxRateTribute`、`City.joinAnotherKingdom`，以及**三个 `BatchActors` 批处理（无条件重写整批循环）**。`[已核实]`
4. **改资产而不是改方法**（也会和别的模组撞，但不会互相覆盖代码）：`warrior_army_follow_leader.action_check_launch`、`quantum_sprites["armies"].draw_call`、`square_selection.render_map`、`OpinionAsset opinion_vd_vassal_tax`。`[已核实]`（`Orders.cs:21-25`、`Visuals.cs:17-40,113-121`、`Treasury.cs:120-128`）
5. **帝盒四商品映射**：本模组的军械只吃 `common_metals/mythril/adamantine`；帝盒 `MarketSystem` 的四商品（Food/Wood/Stone/**Metal**）里 `Metal` 是否就是 `common_metals` **未核对** ⇒ `[推断]`，需要帝盒侧确认。

---

## 5. 未核实清单（诚实标注）

1. **未编译、未运行、未实机验证**：所有结论都来自源码阅读；原版行为对照了 0.51 反编译（`base\City.cs`），但**没有**逐方法核对全部原版实现（例如 `BehActorGiveTax.payTributeToKing` 原版实现、`removeSoldiers` 是否有后续补员）。
2. **`TaxiRequest` 的存档语义未核实**——`Transport.Dispatch` 里 `new TaxiRequest(...)` + `TaxiManager.list.Add(...)` + `boat.assign(request)` 是否会随存档持久化，未读原版 `TaxiManager` 代码。`[推断]`：不持久化（模组也没有为它写存档键）。
3. **`WorldTip`/`LM` 文案键**（`vd_tip_*`、`vd_guard_army`、`vd_ledger_*`）未核对六语覆盖（属于 UI/本地化组）。
4. **神力按钮的点击交互**（`Code\Powers\Powers.cs` 的 `ClickCommandArmy` / `ClickOrderKingdomAttack` / `ClickReleaseArmy`）**未逐行读**，只核对了常量与它们调用 `Orders.*`；触发细节 `[推断]`。
5. **B 组的赔款**（R3）**只记录不分析**：`PeaceTalks.cs` 不在 C 组范围，只读了那 13 行做钱池归属说明。
6. **`Kingdom`/`ActorData` 是否还有别的原生"钱"字段**（如 `Kingdom.data` 里的原版内建键）未逐字段核对；表里"不碰原版字段"是指**未出现对原版金币字段的读写**，`[推断]`程度。
7. **`vd_pol_*` 档位的实际默认值**（新国家 / 读档国家）未核实，只核对了档位数组与 `TributeRate` 的缺省回退（`TaxShared`）。

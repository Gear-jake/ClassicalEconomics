# 外交大修 Diplomacy Overhaul — B 组功能清单（政府 / 政体 / 议会 / 政策 / 王朝周期 / 继承 / 大叛乱）

> 日期：2026-10-22 · 对象：`E:\code\new\第三方源码\外交大修\`（**0.10.1**，`mod.json` `"version": "0.10.1"`，`GUID lapis0x0_diplomacy_overhaul`，`targetGameBuild 719`）
> 规模：`Code\` 下 **78 个 `.cs`**（任务书写 80，我按目录实际计数 78；`Code\Government\` 恰为指定的 12 个文件）
> 方法：**纯静态源码阅读**。未改任何文件、未编译、未跑游戏。
> 证据等级：`[已核实]` 源码直接读到 · `[推断]` 由证据推理 · `[未验证]` 没做实验。
> 范围：B 组 = `Code\Government\` 全部 12 个文件 + `Code\UI\` 的 3 个界面入口（只看暴露了什么，不细读实现）。
> 经济参数的落地处（`Economy\Treasury.cs`、`Military\Guard.cs`、`Military\Armory.cs`）只在"被政策读取"的那几行做了交叉核对。

**公共前置事实**（后文表格里不再重复）：

- 开关：`Settings.Get(group, id)`，默认全开（`Code\Core\Settings.cs:35-42`）；组与键 `Settings.cs:11-29`。
  本组相关：`vd_group_government` / `vd_gov_auto_enabled`、`vd_gov_name_enabled`、`vd_gov_events_enabled`；
  `vd_group_parliament` / `vd_parliament_enabled`；`vd_group_cycle` / `vd_cycle_enabled`。
- 年/月节拍：`Clock.Yearly()` 依次跑 Regime → Government → Cycle → … → Parliament（`Code\Core\Clock.cs:21-35`），
  挂在**原版** `KingdomManager.update` 的 Postfix 上、每 60 世界秒折一年（`Clock.cs:9,56-66`）。月节拍挂 `WarManager.update`（`Clock.cs:68-78`）。
- 每个系统都有熔断：同一 `Sys` 30 秒内错 5 次，本局该系统的所有补丁**整体停用**、全部照原版（`Code\Core\Safety.cs:38-69`）。
  本组涉及的 `Sys`：`Government` / `Cycle` / `Parliament`（`Safety.cs:14-24`）。
- **存档键全部落在原版 `kingdom.data` / `city.data` / `actor.data` / `clan.data` 的 custom data 上，前缀 `vd_*`**
  （例：`Government.cs:32-36`、`Regime.cs:16-17`、`Parliament.cs:62-68`），与我们 `rb_*`（`Core/SaveSchema.cs`）**不撞键**。

---

## B 组功能总览

字段固定为：功能名 | 玩家/AI 怎么触发 | 它改了原版什么（方法 + 文件:行） | 存档键 | 开关 | 与我方语义重叠。

### 政体（GovForm）

| 功能名 | 玩家/AI 怎么触发 | 改了原版什么 | 存档键 | 开关 | 与我方重叠 |
|---|---|---|---|---|---|
| 政体大类诞生掷点 | AI 建国时自动 | 无补丁；`Government.EnsureForm` 写 `kingdom.data`（`Government.cs:215-223`），文化特质改概率（`:234-240`） | `vd_gov_form`、`vd_gov_military` | `vd_gov_auto_enabled`（关闭时只 `EnsureForm`，`Government.cs:337-345`） | 无（原版没有政体大类） |
| 政体特质自动判定（9 种） | AI 每年 | 写原版**王国特质**：`pKingdom.addTrait`（`Government.cs:313`），特质组/互斥由 `AddTraitGroup` 自建（`:70-110`） | 特质本身在王国特质表；`vd_gov_auto` 记"上次生效的政体"（`:32,303-314`） | `vd_gov_auto_enabled` | 无 |
| 玩家手改政体（特质编辑器） | 玩家在特质编辑器加/换政体特质 | `Government.ApplyManual`（`:318-324`）改大类 + 附属的行省状态；称号仍按规则 | 同上 | 同上 | 无 |
| 国名/称号/领袖称呼改写 | 每帧读、每年重算 | 注册 `LM` 动态 key（`Government.cs:145-147,176-181`），`TitleKey`/`DisplayName`/`RulerKey`（`:127,134,152`）；界面在 `KingdomWindow.showStatsRows` Postfix 里替换标题（`UI\KingdomView.cs:13,64-73`） | `vd_kingdom_title_<id>`（语言表，不存档） | `vd_gov_name_enabled` | 我方 `UI/KingdomSidePanel`、`CabinetWindow` 同窗口另开页签 → **UI 争夺国王窗口**（见 §9） |
| 共和国执政选举 | AI：执政空缺/任期届满 | **Prefix 替换** `KingdomBehCheckKing.execute`（`Regime.cs:398-421`）；选举 `Regime.Vote`（`:75-117`）→ `MakeRuler`→`Kingdom.setKing`（`:183`） | `vd_gov_term_start`、`vd_gov_term_ruler`（`Regime.cs:16-17`） | `Sys.Government` + `vd_gov_events_enabled` | 我方 `KingdomMonitorEngine`（观察换王→记"王位继承"事件）**事件量暴增** |
| 任期 12 年、届满改选 | AI 每年 | `Regime.UpdateTerm`（`:277-290`）、`Reelect`（`:143-155`） | 同上 | 同上 | 同上 |
| 王室绝嗣→改制共和国 | AI：`checkKingdomChaos` 时 | **Prefix 替换** `KingdomBehCheckKing.checkKingdomChaos`（`Regime.cs:424-439`），概率 0.4 / 文化倾向 0.8（`:22-23,212-230`） | `vd_gov_form` | `Sys.Government` | 与原版"绝嗣分裂"互斥；我方 `SocialCrisisEngine` 若依赖分裂则受影响 `[推断]` |
| 大共和国称帝 | AI：鼎盛期每年 0.5%×性格权重 | `Regime.TryCrown`（`:293-308`）：改共和→君主 + `trySetRoyalClan` | `vd_gov_form` | `Sys.Government` | 无 |
| 崩溃期将领夺权 | AI：崩溃期每年 10%（尚武文化×2） | `Regime.TryCoup`（`:328-363`）：野心→改君主+`Cycle.NewDynasty`；不野心→军事共和国。走 `removeKing`/`setKing` | `vd_gov_form`、`vd_gov_military`、`vd_cycle_*` | `Sys.Government`、`Sys.Cycle` | 我方 `Core/RulerEngine`/`PolicyEngine`（退位换王）语义并行 |
| 共和国不设王室 | 被动 | **Prefix 短路** `Kingdom.trySetRoyalClan`（`Regime.cs:442-451`）→ 共和国 `royal_clan_id` 恒 -1（`Government.SetForm:209`） | — | `Sys.Government` | 无 |
| 共和国城市 +5 忠诚 | 被动 | 自建 `loyalty_vd_republic` 忠诚资产（`Government.cs:60-66`、`:270-277`） | — | `Sys.Government` | 原版城市忠诚是**动荡/起义输入** → 与我方 `UnrestEngine`/`ControlEngine` 同源 |
| 政体调开战倾向 | AI 宣战判定 | `WarTimeout`（`Government.cs:244-255`，共和国 10 年/商业共和 15/军事共和 2）与 `WarStrengthRatio`（`:257-267`）→ 再乘政策倍数（`Policies.cs:375-379`） | — | `Sys.Government` + `Sys.Parliament` | 无 |

### 议会（Parliament）

| 功能名 | 玩家/AI 怎么触发 | 改了原版什么 | 存档键 | 开关 | 与我方重叠 |
|---|---|---|---|---|---|
| 议席分配 | 每年、每次开会 | 无补丁，自建模型：`Parliament.CitySeats = round(2·√人口)`（`Parliament.cs:99`）、`Clans`（`:102-140`） | 派生，不存 | `vd_parliament_enabled` | 我方无议会；但**读原版人口** `City.getPopulationPeople` |
| 党派 4 种（保王/贵族/维新/共和） | 派生 | `Faction` 枚举（`:7-13`）、`FactionOf`（`:189-193`） | 派生 | 同上 | 无 |
| 每 4–6 年开一次议会、表决议案 | AI 每年检查 | `Parliament.UpdateAll`（`:806-832`）、`Session`（`:858-870`） | `vd_parl_next` | `vd_parliament_enabled` | 无 |
| 议案起草（按不满抽提案人） | AI | `Draft`（`:651-674`）→ 选 `Best`（`:629-648`），收益×通过把握的加权抽签 | `vd_bill_policy`/`vd_bill_option`/`vd_bill_proposer` | 同上 | 无 |
| 表决 | AI；玩家可手动触发 | `Vote`（`:483-495`）：`Gain > Inertia(0.1)` 才赞成；`Passes`（`:525-526`）= 赞成席位 > 总席位×`threshold` | `vd_bill_rejected`（否决记录，15 年内不重提，`:70,695-704`） | 同上 | 无 |
| 议案生效 → 改政策值 | 表决通过 / 玩家强行通过 | `Enact`（`:780-788`）→ `Policy.Set`（`Policies.cs:54-63`）→ 写 `kingdom.data` 或 `Regime.Reform` | 政策 id 本身即键 | 同上 | **直接改税收/军费参数**，见 §4 |
| 政见不合 / 削藩 → 城市忠诚惩罚 | 被动（每年算一次） | 自建 `loyalty_vd_dissent`、`loyalty_vd_grievance` 两个忠诚资产（`Parliament.cs:79-95`、`:741-777`） | 派生（年缓存 `_modifiers`，`:751`） | `vd_parliament_enabled` | **直接改原版城市忠诚** → 我方 `UnrestEngine` / `ControlEngine` 的输入被改 |
| 掌权家族预判"逼反地方"风险 | 被动 | `UnrestRisk`（`:503-523`）：按忠诚低于 50 的部分×议席占比估风险，扣在掌权家族的赞成收益上 | 派生 | 同上 | 与我方"基尼→动荡"是**两套不同的动荡模型** |
| 玩家：点档位塞议案 | 玩家在议会窗口点政策档位 | `ParliamentWindow.Pick`（`UI\ParliamentWindow.cs:669-685`）→ `SetBill{player=true}`；会顶掉 AI 的议案并提示被顶替的氏族 | `vd_bill_*`（`player` 标记） | `vd_parliament_enabled` | 无 |
| 玩家：锁定政策 | 玩家点档位右端的锁 | `LockButton`（`:633-646`）→ `SetLocked`；若该档≠现行档，**顺带直接颁布**（`:638`） | `vd_policy_lock_<policyId>`（`Parliament.cs:68,553-557`） | 同上 | 无 |
| 玩家：现在表决 / 强行通过 / 撤回 | 玩家按钮 | `VoteNow`（`:752-756`→`Parliament.cs:791-802`）、`Enact`（`:759-763`）、`ClearBill`（`:766`） | — | 同上 | **玩家可绕过一切条件直接改税收/军费**，这是与我方政策系统最硬的语义冲突 |
| 议会总开关切换 | 玩家改设置 | `Parliament.OnToggle`（`Parliament.cs:836-855`）：关→所有政策按中间档（`Policies.cs:49`）+ 还原原版贡赋特质；开→按特质换回税收体制 | `vd_tribute_restored` | `vd_parliament_enabled` | 关掉后**税收体制政策失效**，原版 `getTaxRateTribute` 恢复原版值 |

### 政策（Policies）— 12 条，明细见 §3/§4

| 功能名 | 触发 | 改了原版什么 | 存档键 | 开关 | 与我方重叠 |
|---|---|---|---|---|---|
| 12 项国家政策（3 个页签 × 2 条轴） | AI 议案 / 玩家点选 | `Policy.Set`（`Policies.cs:54-63`）写 `kingdom.data`；两项例外走 `Regime.Reform`（政体）与 `Ledger.Log`（税收账簿） | `vd_pol_*` | `vd_parliament_enabled`（关=全部按中间档） | 我方 `LawEngine` 的 `law_tax_system`/`law_monarchy`/`law_conscription`/`law_militarism` 同轴重叠，见 §9 |
| 城主上缴国王的比例由政府税收体制决定 | 被动 | **Prefix 全接管** `Kingdom.getTaxRateTribute`（`Policies.cs:478-491`）→ 0.25/0.5/0.75 | `vd_pol_tax` | `vd_parliament_enabled` + `Sys.Parliament` | **我方 `PatchTaxFlow` 让城主不再上缴** ⇒ 这条政策在我方开启时无效（§9.2） |
| 政制名称（44 条规则） | 派生 | 只读：`RegimeNames.Of`（`RegimeNames.cs:122-136`）；语言 key `vd_regime_*` | — | `vd_parliament_enabled` | 无 |
| 港口运输船上限 / 造船 | 被动 | **Prefix 替换** `Docks.isFull`（`:515-529`）、`Docks.isOverfilled`（`:531-545`）、`Docks.buildBoatFromHere`（`:548-585`） | `vd_pol_navy` | `Sys.Parliament` + `Sys.Military` | 无 |
| 单位伤害倍数（海军×天命×欠饷） | 被动 | **Postfix** `Actor.updateStats`（`Policies.cs:495-511`）：`stats["damage"] *= 海军因子 × (1+天命%/100) × (1-欠饷罚)` | `vd_pol_navy`、`vd_cycle_*`、`vd_guard_unpaid_penalty` | `Sys.Parliament`（函数内自己兜异常） | 我方无伤害修正；但与 EC 的伤害补丁同点 `[跨组观察]` |

### 王朝周期（Cycle）

| 功能名 | 触发 | 改了原版什么 | 存档键 | 开关 | 与我方重叠 |
|---|---|---|---|---|---|
| 5 阶段状态机（无/新生/鼎盛/衰落/崩溃） | AI 每年 | `Cycle.Update`（`Cycle.cs:340-424`）；阶段镜像成**王国特质**（`:63,294-310`） | `vd_cycle_phase`、`vd_cycle_since` | `vd_cycle_enabled` | 无 |
| 天命 0–100 + 积弊 + 沉疴 + 治理 → 应得天命 | AI 每年 | `Mandate`（`:141`）、`Decay`（`:147`）、`Scar`（`:153`）、`Govern`（`:212-244`）、`Aging`（`:246-250`，`(积弊+沉疴)²/100`）、`Target`（`:259`） | `vd_mandate`、`vd_decay`、`vd_scar` | `vd_cycle_enabled` | 无 |
| 天命改军队伤害 ±25%~+40% | 被动 | `DamagePercent`（`:174-185`）+ `RefreshDamage`（`:188-196`，调 `a.setStatsDirty()`）；实际乘算在 `Policies.cs:495-511` | `vd_mandate_damage`（已应用档，防重复乘） | `vd_cycle_enabled` | 无 |
| 阶段改城市忠诚（鼎盛 +10；衰落/崩溃 −8×缺口） | 被动 | `Cycle.CityLoyalty`（`:535-546`）→ 自建 `loyalty_vd_cycle` 资产（`:85-91`） | 派生 | `vd_cycle_enabled` | **改原版城市忠诚** → 我方动荡/控制力输入 |
| 阶段改附庸好感（+20 … −90） | 被动 | `Cycle.VassalOpinion`（`:516-528`）+ `opinion_vd_cycle`（`:73-78`）；另有 `vd_weak_lord` 弱主 −10/缺城（`:531`） | 派生 | `vd_cycle_enabled` | 无 |
| 战争胜负、得失城市加减天命 | 被动 | `OnWarEnded`（`:508-513`，胜 +5/败 −10）、`OnCityChanged`（`:494-502`，失城 −2、失都 −15、得城 +1） | `vd_mandate` | `vd_cycle_enabled` | 无 |
| **原版"新征服"忠诚加成归零** | 常驻 | `Cycle.Init` 把原版忠诚资产 `new_conquest.calc` 改成恒 0（`Cycle.cs:92-94`） | — | 模组加载即生效（**不受开关控制**，见 §11） | **直接改原版资产**；我方若读到"攻下城加忠诚"的假设会失真 |
| 玩家手改阶段特质 | 玩家在特质编辑器换阶段特质 | `Cycle.Update`→`Place`（`:263-269`）：按该阶段反推天命与积弊 | `vd_mandate`/`vd_decay` | `vd_cycle_enabled` | 无 |
| 天命神力：推进阶段 | 玩家点神力 | `Cycle.Advance`（`:441-465`）：衰落再推 = **直接触发大叛乱** | 同上 | `vd_cycle_enabled` | 与 §7 大叛乱联动 |
| 中兴密谋（5 级、花 50 金、120 进度） | 玩家/AI 发起密谋 | 新增原版 `PlotAsset` `vd_restoration`（`Restoration.cs:18-58`），可被国王自己发起（`can_be_done_by_king`）；成败由管理+智力掷（`:63-67`） | 密谋数据在 `plot.data`；结果写 `vd_mandate`/`vd_decay`/`vd_scar` | `vd_cycle_enabled` | 我方 `DecisionEvents` 也有"花钱事件"→ 语义平行 |

### 继承 / 官职 / 大叛乱

| 功能名 | 触发 | 改了原版什么 | 存档键 | 开关 | 与我方重叠 |
|---|---|---|---|---|---|
| 附庸宗室入继大统 | AI：本国王室无人可继位时 | **Prefix** `KingdomBehCheckKing.findKingFromRoyalClan`（`Succession.cs:64-80`）：先找附庸里的王室成员，找到就让其**整个附庸国并入宗主**（`CityActions.Annex`，`:24`） | — | `Sys.Government` | 我方 `KingdomMonitorEngine`（换王事件）+ `NationEngine`（国家规模） |
| 叛乱密谋在"城市恢复满意"时中止 | 被动 | **Postfix** `BehCheckPlotBase.isBasePlotCheckOk`（`Succession.cs:86-104`）：原版 rebellion 密谋，若发起者所在城已满意 → 判否 | `vd_plot_by_player`（玩家发起的除外，`:107-120`） | `Sys.Government` | **会压掉原版叛乱密谋** → 若我方的起义依赖原版密谋则被削弱；我方 `UnrestEngine.cs:227` 自己 `startWar`，**不受影响** `[推断]` |
| 氏族传承 3 代 | 被动（出生时） | **Postfix** `BabyHelper.applyParentsMeta`（`Lineage.cs:59-68`）、`City.setLeader`（`:70-79`）、`Kingdom.setKing`（`:81-90`） | `vd_clan_gen` | `Sys.Government` | 我方 `InheritanceEngine`（遗产给家族）读的是 `Actor.money` 与家族关系 → 间接相关 |
| 选官：世袭 / 宗室优先 / 唯才是举 | AI：城主人选空缺 | **Prefix** `CityBehCheckLeader.checkFindLeader`（`Offices.cs:95-104`），命中就自己 `pCity.setLeader(pick,true)`（`:31`） | `vd_leader_clan`、`vd_merit_leader`、`vd_pol_office` | `Sys.Government` | 城主=纳税/上缴主体 → 与我方 `Treasury`/`PatchTaxFlow` 间接相关 |
| 大叛乱（多处城市同时反 + 附庸独立战争） | AI：天命 < 20，或衰落期丢首都 | `GreatRebellion.Trigger`（`GreatRebellion.cs:15-42`）：`City.makeOwnKingdom(leader,true)`（`:135`）+ `diplomacy.startWar(..., rebellion)`（`:148`）+ 叛军吞并 60% 非首都城（`:78-96,12`）；附庸按整合度 10%~90% 独立（`:29-34`） | — | `vd_cycle_enabled`（由 Cycle 调用） | **与我方"动荡→起义→革命"是两套叛乱源**：都会 `makeOwnKingdom` + 造叛乱战争 |

---

## 1. 政体（GovForm）机制细节

**形态**：只有**两个大类** `GovForm { Monarchy = 0, Republic = 1 }`（`Government.cs:7-11`）。
显示用的**政体特质有 9 种**（一个互斥特质组 `vd_government`，`Government.cs:18-27,43-45`）：

| 特质 id | 显示 | 大类 | 什么时候用 |
|---|---|---|---|
| `vd_gov_kingdom` | 王国 | 君主 | 独立、非帝国 |
| `vd_gov_empire` | 帝国 | 君主 | 集团城数 ≥ 6（`Cycle.EmpireCities`，`Government.cs:290`、`Cycle.cs:33`） |
| `vd_gov_duchy` | 公国 | 君主 | 附庸 + 君主制（`:287`） |
| `vd_gov_dominion` | 自治领 | 共和 | 附庸 + 共和制（`:287`） |
| `vd_gov_province` | 行省 | 共和 | 附庸 + 直辖（`:286`） |
| `vd_gov_hereditary_province` | 世袭行省 | 君主 | 附庸 + 直辖 + 世袭（`:286`） |
| `vd_gov_republic` | 共和国 | 共和 | 独立共和 |
| `vd_gov_merchant_republic` | 商业共和国 | 共和 | 共和 + 文化有 `golden_rule`（`:292`） |
| `vd_gov_military_republic` | 军事共和国 | 共和 | 将领夺权（`:291`） |

> 旧的 `vd_gov_city_state` 已取消，加载时从特质库里删掉、王国身上的实例也删（`Government.cs:29,50-55,327-335`）。

**怎么转换**（四条路，全部 `[已核实]`）：

1. **自动重算**（每年一次）：`Government.Update`（`:296-315`）按"大类 + 城数 + 附庸状态"算出 `Desired`，与现行不同就 `addTrait`。
   注意：**它只换显示特质，不改大类**；大类只由②③④和玩家手改改变。
2. **玩家在特质编辑器改**：`ApplyManual`（`:318-324`）→ `SetForm` 改大类，并同步行省状态。
3. **历史事件**：绝嗣改制（`Regime.TryRepublicOnExtinction:212-230`）、称帝（`TryCrown:293-308`）、夺权（`TryCoup:328-363`）。
4. **议会法案**：`vd_pol_form` 只有 2 档（君主/共和），`write` = `Regime.Reform`（`Policies.cs:174-186`）。
   `Regime.Reform`（`Regime.cs:245-260`）：改共和 → 撤王 + 清任期；改君主 → 现任执政的家族成为王室（`EnsureClan` + `trySetRoyalClan`）。

**选举 / 政变 / 复辟**：

- **选举**（仅共和国，`Regime.Vote:75-117`）：候选 = 现任执政（必参选）+ 其余各家族按 `Standing = 能力 + 4·√声望`（`Standing:66-71`）最高的城主，每家一位，最多 3 人（`Candidates = 3`，`Regime.cs:20`）。
  每个氏族把自己全部**议席**投给"政治坐标最近"的候选人（`:99-111`），得票最多者当选。任期 `TermYears = 12`（`:19`）。
  **没有候选人时退回原版挑法**（`Fallback:120-130`，取能力最高的城主）。
- **政变**（`TryCoup:328-363`）：只在**崩溃期**、每年 10%（`CoupChance`，尚武文化 ×2）；找全国杀敌最多的队长/士兵（`FindGeneral:366-378`）；
  有野心（`ambitious/bloodlust/evil/hotheaded/paranoid`，`:29`）→ 改君主 + **新王朝**（`Cycle.NewDynasty`）；不野心 → 军事共和国（`vd_gov_military`）。
- **称帝 / 退位**（`TryCrown`）：鼎盛期、大共和国，每年 0.5% × 性格权重（`CrownWeight:310-325`，温和性格权重 0 → 永不可能）。
- **复辟**：本组没有"王政复辟"这种东西；`Restoration.cs` 是**王朝中兴**（天命回升），不是政体回滚 `[已核实]`。

---

## 2. 议会：法案从哪来、怎么表决、通过后改什么

**党派（Faction）**= 政治坐标两轴的四象限（`Parliament.cs:7-13`、`FactionOf:189-193`）：
`Radical` 轴：保守(−1) → 激进(+1)；`Central` 轴：分权(−1) → 集权(+1)。

| 党派 | 坐标 | 半圆里的位置（`FactionOrder:169-178`） |
|---|---|---|
| 维新派 `Reformist` | 激进+集权 | 最左 0 |
| 共和派 `Republican` | 激进+分权 | 1 |
| 贵族派 `Aristocrats` | 保守+分权 | 2 |
| 保王派 `Royalist` | 保守+集权 | 最右 3 |

**`ParliamentClan`** 不是"氏族"本身，而是**"一个氏族在议会里的一个席位集团"**（`Parliament.cs:16-38`）：
- 议席 = 该集团占据各城的 `round(2·√人口)` 之和（`CitySeats:99`）；首都的席位归**国王的氏族**（`:114`）。
- 君主国里，王室成员占的**边远城**单独算「宗室」一股（`cadet`；判据：不与首都接壤且距离 ≥ 全国最远城距离的一半，`:143-149`），
  key 用 `clan.id + (1L<<40)` 区分（`:34-35`）。
- 每股有：`ruling`（王室/执政家族）、`weight`（家大业大，0.25~3，`:153-166`）、`voice`（拿主意的人：国王 / 族长 / 席位最多的王族城主，`:253-270`）、
  `x,y`（意识形态）、`faction`、以及四项处境 `coast/foreign/far/promoted`（`:30-31,232-251`）。

**法案（Bill）从哪来**（`Parliament.cs:40-47`）：`{policy, option, player, proposer}`，**存在 `kingdom.data` 里**，一个王国同一时刻只有 1 件。
- AI：每 4–6 年开一次会（`MinInterval=4 / MaxInterval=6`，`:72-73`）；开会时先表决**现行议案**，再按"不满程度 × 势力 × 收益×通过把握"加权抽一位提案人起草下一期（`Draft:651-674`）。
- 玩家：议会窗口里点任意政策档位即可把自己的议案塞进去（`ParliamentWindow.Pick:669-685`，`player=true`），会顶掉 AI 的议案。

**怎么表决**（`Vote:483-495`）：逐股势力算 `Gain = |现在档位的中心 − 理想位置| − |新档位的中心 − 理想位置|`；
`Gain > Inertia(0.1)` 就赞成（**现状有惯性**）。掌权家族还要扣掉"逼反地方"的风险（`Gain:457-464`、`UnrestRisk:503-523`）。
**通过条件**：赞成席位 > 总席位 × 政策阈值（`Passes:525-526`；多数政策 0.5，**政体 0.75**，`Policies.cs:177`）。
被否决的议案 15 年内不原样重提，除非按眼下票数能过（`:637`）。

**通过后改什么**：`Enact`（`:780-788`）→ `Policy.Set`（`Policies.cs:54-63`）→ 写 `kingdom.data`（键就是政策 id），
两项例外：政体走 `Regime.Reform`，税收体制额外记一笔账簿 `Ledger.Log("vd_ledger_tax")`。改完 `_modifiers` 缓存清空（忠诚下一年重算）。

**玩家能不能直接干预**：**能，而且能绕过一切条件**（`[已核实]`，`UI\ParliamentWindow.cs`）：
1. 点档位 → 塞议案（`Pick:669`）；2. 点锁 → 锁定政策，议会不再动它；**若锁的档位≠现行档，顺带直接颁布**（`LockButton:633-646`，`:638`）；
3. 「现在表决」按钮 → `VoteNow`（`:752`）；4. 「强行通过」按钮 → `Enact`（`:759`）；5. 「撤回」→ `ClearBill`（`:766`）。

---

## 3. 政策 12 条：id、页签、轴、档位

`PolicyTab { Domestic, Military, Diplomacy }`（`Policies.cs:14-19`）；`PolicyAxis { Radical, Central }`（`:8-12`）；
`count` 默认 3，`threshold` 默认 0.5；**议会关闭时一律按 `Default = 1`（中间档）读**（`:84,49`）。

| # | 政策 id | 页签 | 轴 | 档位（count） | 显示条件 |
|---|---|---|---|---|---|
| 1 | `vd_pol_form` 政体 | 内政 | 激进 | 2：君主制 / 共和制 | 非行省（`Policies.cs:178`） |
| 2 | `vd_pol_office` 选官 | 内政 | 激进 | 3：世袭 / 宗室优先 / 唯才是举 | 总是 |
| 3 | `vd_pol_territory` 领地 | 内政 | 集权 | 3：分封制 / 有限分封 / 中央直辖 | 非附庸（`:196`） |
| 4 | `vd_pol_tax` 税收体制 | 内政 | 集权 | 3：包税制 / 分成制 / 国库集中制 | 总是 |
| 5 | `vd_pol_customs` 教化 | 内政 | 集权 | 3：因俗而治 / 顺其自然 / 同文同教 | 总是 |
| 6 | `vd_pol_army` 兵制 | 军事 | 集权 | **4**：贵族私兵 / 有限义务 / 均衡动员 / 中央军团 | `Military.On`（`:214`） |
| 7 | `vd_pol_navy` 海军 | 军事 | 激进 | 3：陆权 / 海陆并重 / 海权 | `Military.On` |
| 8 | `vd_pol_arms` 军械 | 军事 | 激进 | **4**：自备 / 补缺 / 按例 / 优先军备 | `Military.On` |
| 9 | `vd_pol_war` 外交路线 | 外交 | 激进 | 3：和平主义 / 均势 / 扩张 | 非附庸（`:234`） |
| 10 | `vd_pol_vassals` 附庸政策 | 外交 | 集权 | 3：自治特许 / 封臣契约 / 强制同化 | 有附庸（`:249`） |
| 11 | `vd_pol_vassal_tax` 附庸贡赋 | 外交 | 集权 | **4**：休养生息 / 按例纳贡 / 加重贡赋 / 竭泽而渔 | 有附庸（`:256`） |
| 12 | `vd_pol_overlord` 对宗主方针 | 外交 | 集权 | 3：争取自治 / 履行契约 / 忠诚臣属 | 是附庸（`:262`） |

> 档位中心：`Center(o) = −1 + (2o+1)/count`（`:69`）——三档是 −2/3、0、+2/3，四档是 ±1/4、±3/4，两档是 ±1/2。
> 隐藏联动：`vd_pol_navy` 的 `load = 0`（**与保守/激进无关**，`Policies.cs:220`），`vd_pol_arms` 与 `vd_pol_war`、`vd_pol_vassal_tax` 的 `load = 0.5`（意识形态只拉一半，`:226,232,255`）。

---

## 4. ★ 政策与经济参数对照表

「它改的是哪个数值」精确到"消费该数值的那一行代码"。

| 政策 id | 档位 → 数值 | 改的是哪个经济参数 | 数值在哪被消费（文件:行） | 是否直接动钱 |
|---|---|---|---|---|
| **`vd_pol_tax`** 税收体制 | 0 包税制 `0.25`<br>1 分成制 `0.5`<br>2 国库集中制 `0.75` | **城主上缴国王的比例**（原版叫"贡赋/上缴"）。这是 12 条里**唯一直接改写原版税收方法的政策** | `TributeRates`（`Policies.cs:156`）→ **Prefix 全接管** `Kingdom.getTaxRateTribute`（`Policies.cs:478-491`）；消费方：原版 `BehActorGiveTax.payTributeToKing`、本模组 `Treasury.CollectAll:257`、`Treasury.PayTribute`（`Economy\Treasury.cs:240-243`） | **是**（税收/贡赋） |
| **`vd_pol_vassal_tax`** 附庸贡赋 | 0 `0`（附庸好感 +20）<br>1 `0.25`（0）<br>2 `0.5`（−60）<br>3 `0.75`（−100） | **附庸国库每次进账按比例为宗主抽成** | `VassalTaxRates`/`VassalTaxOpinions`（`Policies.cs:393-399`）→ `Treasury.Income`（`Economy\Treasury.cs:40-55`：`pAmount * Policies.VassalTaxRate(lord)` 直接转给宗主） | **是**（贡赋） |
| **`vd_pol_army`** 兵制 | 0 `0`<br>1 `0.25`<br>2 `0.5`<br>3 `0.75` | **上调为禁军的兵员比例**（都城全算）；禁军由**国库发饷**、欠饷有伤害罚 | `Guard.RateOf/Rate`（`Military\Guard.cs:21-25`）；欠饷罚 `vd_guard_unpaid_penalty`（`Guard.cs:17-18`）→ 乘进 `Actor.updateStats` 的伤害（`Policies.cs:506`） | **是**（军费/兵额） |
| **`vd_pol_arms`** 军械 | 0 `0`<br>1 `0.25`<br>2 `0.5`<br>3 `1.0` | **城市储备以外拿几成置办军械**（城市自留比例另有常量 0.5） | `BudgetRates`（`Military\Armory.cs:39`）、`BudgetRate`（`:105`）、`CityBudgetRate = 0.5`（`:29`）；提示行 `Policies.cs:449-451` | **是**（军费） |
| **`vd_pol_territory`** 领地 | Grant `1.5/1/0.5`<br>Appanage `2/1/0.5`<br>Reclaim `0.5/1/2` | **间接**：叛乱/攻城改分封的概率、分封宗室的动机、收归直辖的动机 ⇒ 决定城市（及其税收、兵额）归谁 | `FeudalChance`/`AppanageFactor`/`ReclaimFactor`（`Policies.cs:342-348`），消费在 `Diplomacy\` 组（`Feudal`/`Appanage`/`DirectRule`） | 间接（城归属） |
| **`vd_pol_office`** 选官 | 0 世袭 / 1 宗室优先 / 2 唯才是举 | **间接**：谁当城主 ⇒ 他的家族拿议席、由谁上缴税 | `Offices.FindLeader`（`Offices.cs:17-34`）；`Heir:46-63`、`Best:67-84` | 间接（人） |
| **`vd_pol_form`** 政体 | 0 君主 / 1 共和 | **间接**：共和国无王室（`royal_clan_id = -1`）、城市忠诚 +5、开战倾向（10/15/2 年）、不设王室 | `Regime.Reform`（`Regime.cs:245-260`）、`Government.CityLoyalty`（`:272-277`）、`Government.WarTimeout`（`:244-255`） | 间接 |
| `vd_pol_navy` 海军 | `1/2/4` 艘运输船；陆上伤害 `1.15/1/0.85` | **不涉经济**（运输船上限 + 陆上单位伤害） | `Policies.cs:355-369`；`Docks` 三个 Prefix（`:515-585`） | 否 |
| `vd_pol_customs` 教化 | 异族忠诚扣分 `0.5/1/1.5` + 同化比例 | **不涉经济**（城市忠诚/文化同化） | `Policies.cs:350-353`，`Assimilation.DomesticYearlyShare` | 否 |
| `vd_pol_war` 外交路线 | 停战 `2/1/0.5`；敢挑兵力 `0.5/1/1.25` | **不涉钱**（开战门槛） | `Policies.cs:372-379` → `Government.WarTimeout/WarStrengthRatio` | 否 |
| `vd_pol_vassals` 附庸政策 | 整合漂移 `−1/0/0` | **不涉钱**（附庸整合度/同化） | `Policies.cs:382-388` | 否 |
| `vd_pol_overlord` 对宗主 | 整合漂移 `−1/0/+1`；独立动机 `1.5/1/0.5` | **不涉钱** | `Policies.cs:383-390` | 否 |

**结论**：**直改经济参数的只有 4 条**——`vd_pol_tax`（税收/上缴率）、`vd_pol_vassal_tax`（附庸贡赋率）、`vd_pol_army`（禁军比例→军费）、`vd_pol_arms`（军械拨款→军费）。
另有 3 条（`territory` / `office` / `form`）通过"城归谁、谁当城主、政体"间接影响收入。**没有任何政策改"建造"参数**（建造在 `Perf\CityBuildings.cs` 与 `Diplomacy\DirectRule.cs` 里，属别的组）。

---

## 5. 王朝周期（Cycle）状态机

**5 个阶段**（`Cycle.cs:7-14`，下标与特质数组对齐 `:63`）：`None=0 / Renewal 新生=1 / Prime 鼎盛=2 / Decline 衰落=3 / Collapse 崩溃=4`。
**有资格的国**（`Eligible:317-318`）：独立且（自己+附庸 ≥ 6 座城）**或**带着附庸的宗主。

```
None ──(新王朝)──► Renewal ──(m≥70)──► Prime ──(m<50)──► Decline ──(m<20 或 失都)──► 大叛乱 ──► Collapse
                      │                                      ▲                                    │
                      └──(m<40, 早夭)──────────────────────► │  平叛且仍够大国: 沉疴+10、积弊清零 ─┘
                                                              └──(m≥70, 中兴) ──► Prime
Collapse ──(叛乱战争/独立战争都结束)──► 够大国: Decline(沉疴+10) / 不够: None(周期消失)
改朝换代(政变野心/NewDynasty) ──► Renewal(天命60、积弊0、沉疴0)
```

| 量 | 含义与公式 | 影响的数值 | 证据 |
|---|---|---|---|
| `Mandate` 天命 0–100 | 每年向 `Target` 靠拢 10%（`Pull=0.1`）：`Target = Base(84) + 治理 − Aging` | 阶段转换；军队伤害；城市忠诚；附庸好感 | `Cycle.cs:35-36,259,396-402` |
| `Decay` 积弊 | 每年 `+clamp(1 − 治理/25, 0.3, 2)`；只有改朝换代清 0 | 进 `Aging` | `:37-39,397-398` |
| `Scar` 沉疴 | 每撑过一次大叛乱 +10；只有改朝换代清 0 | 进 `Aging`；`ScarAging` 单独显示 | `:30,54-55,358` |
| `Aging` 老化 | `(积弊 + 沉疴)² / 100` | 拉低 `Target` | `:246-250` |
| `治理` Governance | 城市归心（权重 40，中位 0.85）+ 君主管理/智力（±10）+ 附庸整合（权重 0.2）+ 民生（无家可归比例，±5）− 宗主势小（每少 1 城 −5） | 抬高 `Target`、放慢积弊 | `:206-244` |
| `DamagePercent` 军队伤害 | 分段线性：天命 0→−25%、50→0%、100→+10%、200→+40% | 全国单位 `stats["damage"]` | `:171-196`；乘算处 `Policies.cs:504-507` |
| 城市忠诚 | 鼎盛 +10；衰落/崩溃 `−8 × max(0, 50−天命)` | 原版城市忠诚 ⇒ 起义/叛乱 | `:535-546` |
| 附庸好感 | 新生 +10 / 鼎盛 +20；衰落/崩溃 `−10 −3×(50−天命)`，下限 −90；弱主再 −10/缺城 | 原版好感 ⇒ 独立 | `:516-531` |
| **会不会改人口** | **不会**。周期只改天命/伤害/忠诚/好感，没有任何人口项 | — | `[已核实]` 全文件无人口调用 |
| **会不会改收入** | **不会直接改**。只有"天命 → 忠诚 → 起义/分裂"与"天命 → 伤害"两条间接链 | — | 同上 |

**人工/神力入口**：`Advance`（`:441-465`）推进一档；衰落再推 = 直接 `GreatRebellion.Trigger`；崩溃再推 = 强行中兴。
``MandateTooltip``（`:558-587`）把这些数字挂在原版特质提示上。

---

## 6. 继承（Lineage / Succession / Offices）

| 改了原版的什么 | 具体行为 | 证据 |
|---|---|---|
| `KingdomBehCheckKing.findKingFromRoyalClan` **Prefix** | 本国王室**没人**能继位时（`SuccessionTool.getKingFromRoyalClan == null`），从**附庸里出身同一王室的国王**里挑（按原版年龄+文化继承特质排序），选中者：附庸 `removeKing` → 其整个附庸国 `CityActions.Annex` 并入宗主 → 就近搬进宗主首都 → `pKingdom.setKing(heir)` | `Succession.cs:14-33,42-60,64-80` |
| `BabyHelper.applyParentsMeta` **Postfix** | 出生时若原版没给氏族，则按**承嗣方**（母系文化看母亲，否则父亲）继承氏族，离最近在任祖先 ≤ 3 代才继承（`Generations=3`），超过或氏族满员就不给 | `Lineage.cs:11-12,28-42,45-56,59-68` |
| `City.setLeader` **Postfix** | 城主上任 → 记 `vd_clan_gen = 0`（"这一代有人当官"） | `Lineage.cs:70-79,14-18` |
| `Kingdom.setKing` **Postfix** | 国王上任 → 同上 | `Lineage.cs:81-90` |
| `CityBehCheckLeader.checkFindLeader` **Prefix** | **选官制度**：`Policies.Office` 档位决定城主人选——世袭（前任城主家族里挑）/ 宗室优先（原版）/ 唯才是举（全国成年人里 `stewardship + intelligence` 最高，同分取年长）。命中就自己 `setLeader(pick,true)` 并返回 `false`；唯才任命的记 `vd_merit_leader` | `Offices.cs:17-34,46-63,67-84,87-92,95-104` |
| `BehCheckPlotBase.isBasePlotCheckOk` **Postfix** | 原版 **rebellion 密谋**在"发起者所在城已恢复满意"时判否（中止）；玩家在密谋编辑器里发起的另记 `vd_plot_by_player`，不中止 | `Succession.cs:86-104,107-120` |

**官职（Offices）到底是什么**：**它是一套"城主继承规则"，不是官职表** `[已核实]`。
没有品级、没有俸禄、没有任免列表；只有"城主人选按政策三选一 + 记一个家族 id 以便世袭"。

---

## 7. 大叛乱（GreatRebellion）与复辟（Restoration）

**大叛乱**（`GreatRebellion.cs`）`[已核实]`：

- **触发条件**（两个入口）：① `Cycle` 在**衰落期**、天命跌破 20（`Cycle.cs:53,421`）；② 衰落期**丢首都**（`Cycle.cs:501`）；③ 玩家用天命神力在衰落期推进（`Cycle.cs:459`）。
- **造战争**：是。每个叛乱点 `City.makeOwnKingdom(leader, true)`（`:135`），然后加入现有 rebellion 战争或 `diplomacy.startWar(pOld, rebel, WarTypeLibrary.rebellion)`（`:139-148`）。
- **规模**：叛乱点 = `clamp(城数/4, 2, 6)` 座，优先低忠诚、远离首都、彼此不相邻（`:45-75`）；
  叛军轮流从边界吞并原国城市，**总量 = 非首都城的 60%**（`TakenPercent=12`，`:27,78-96`）。
- **附庸同时造反**：每个附庸按 `clamp(90 − 整合度, 10, 90)%` 的概率 `Independence.StartWar(vassal, pKingdom)`（`:29-34`）。
- **换国王**：**不直接换**。它只造出叛军国与原国的战争；原国的国王由 `Cycle` 进入 `Collapse` 后由 `Regime.TryCoup`（崩溃期每年 10%）决定换不换，以及 `Cycle.NewDynasty` 清周期。
  换句话说：**大叛乱不换王，政变才换王**，但只有崩溃期才可能政变。
- **成功判据**：`Cycle.InCrisis`（`:427-437`）看 rebellion 战争与附庸独立战争是否都结束；结束后够大国 → 回落衰落并 +10 沉疴；不够 → 周期消失（国已不成帝国）。

**复辟 / 中兴**（`Restoration.cs`）——**注意：这是"王朝中兴"，不是"政体复辟"** `[已核实]`：

- 新增原版密谋资产 `vd_restoration`（`:22-57`）：`min_level = 5`、`money_cost = 50`、`progress_needed = 120`、可被国王亲自发起。
- 只能对**衰落期**的本国发起（`InDecline:60`）；进行中检查 `isKing() && InDecline`（`:41`）。
- 成败：`30% + clamp(管理+智力−16, −10, +10)%`（`:63-67`）。成功 → `Cycle.Restore`（积弊 −40、沉疴 −5、天命回 ≥70、阶段回鼎盛，`Cycle.cs:128-134`）；失败 → 天命 −10（`:137`）。

---

## 8. UI 入口（B 组暴露了什么）

| 界面 | 挂在哪 | 玩家能做什么 | 证据 |
|---|---|---|---|
| **王国窗口页签栏**（+3 个按钮） | Postfix `KingdomWindow.showStatsRows` → `KingdomTabWindow.EnsureButtons`（`UI\KingdomView.cs:13,64-73`；按钮实现 `UI\KingdomTabWindow.cs:86-133`） | 议会（第 1 位）、选举/继承（第 2 位）、国库（第 3 位，非本组）各开一个独立滚动窗口；按下时用原版页签模板克隆、去掉页签组件（`KingdomTabWindow.cs:92-126`） | 见左 |
| **议会窗口** `vd_parliament` | 上面的页签 1 + **侧栏按钮**（`PowerButtonSelector.cancelUnitSelectedMover` 旁，`UI\ParliamentWindow.cs:156-166,827`） | 看议席半圆/党派列表/政治罗盘；点档位→塞议案；锁；现在表决；强行通过；撤回；看票数与通过预测 | `ParliamentWindow.cs:596-623,633-646,669-685,703-770` |
| **选举/继承窗口** `vd_election` | 上面的页签 2（`UI\ElectionWindow.cs:34-39`） | 左：共和国看执政选举、君主国看王位继承；右：可点的"封疆图"（点城看详情，`CityAt/Hover/Click:520-537`） | 见左 |

> ⚠️ 与我们自己的 `UI/KingdomSidePanel`、`UI/CabinetWindow` 是**同一个原版王国窗口**：它往页签栏插按钮，我们的内阁入口在 HUD 侧（`Core/KingdomWindowIntegration.cs:35` 已 `return;`，我们的原版窗口补丁是停用状态）⇒ **目前不抢页签位**，但同屏两套"政策/财政"入口。

---

## 9. 与我方的重叠点（LawEngine / PolicyEngine / Unrest / Treasury / KingdomMonitor）

### 9.1 语义重叠（不是键冲突，是"两套同样的事"）

| 面 | 外交大修 | 我方 | 后果 |
|---|---|---|---|
| **税收制度** | `vd_pol_tax` 3 档 → 直接改写 `Kingdom.getTaxRateTribute`（`Policies.cs:478-491`） | `LawEngine` 的 `law_tax_system`（5 档）→ 产出 `LawMods` 乘数 | 玩家会看到两套"税收制度"；若都生效，**税率被乘两次** `[推断]`。键不冲突（`vd_*` vs `rb_*`），但**语义冲突** |
| **国策/政策** | 议会 12 条政策 + 表决 + 政见不合/削藩 | `PolicyEngine` 两种政策（Redistribution/Fiscal，高基尼每年尝试，失败→退位/内战）+ `LawEngine` 国策 16×3 | 两套"国家政策"体系、两套失败后果。**玩家面板上要各看一处** |
| **君主制/军国主义/征兵** | `vd_pol_form` / `vd_pol_army` / `vd_pol_war` | `LawEngine` 的 `law_monarchy` / `law_militarism` / `law_conscription` / `law_pacifism` | 同一政治轴上两套开关 |
| **城市忠诚 → 动荡** | 注册 5 个忠诚资产：`loyalty_vd_republic`（`Government.cs:60`）、`loyalty_vd_dissent`/`loyalty_vd_grievance`（`Parliament.cs:81-94`）、`loyalty_vd_cycle`（`Cycle.cs:85`），并把原版 `new_conquest` 归零（`Cycle.cs:92-94`） | `UnrestEngine`（基尼→动荡→起义）、`ControlEngine`（控制力公式读动荡） | **它的输出是我方输入**：城市忠诚被它改，我方的动荡/控制力就会跟着变。这是我方最需要实测的一条 |
| **叛乱/起义** | 大叛乱（天命<20 或失都，直接 `makeOwnKingdom` + rebellion 战争 + 吞 60% 城） | `UnrestEngine.cs:227` 自己 `startWar` 造起义 | **两套叛乱源同时存在**；谁先打下城就看谁先跑。我方不依赖原版密谋（`Succession.cs` 的 `Patch_RebellionCalmed` 只压原版密谋）⇒ 我方起义仍能落地 `[推断]` |
| **换王事件** | 选举（12 年一次）、绝嗣改制、称帝、政变、附庸入继 ⇒ **换王频率显著提高** | `KingdomMonitorEngine` 观察 `kingdom.king` 变化 → 记"王位继承"事件 | 我方事件流会变密（可能刷屏），需要限频或按来源标注 |
| **国库/税收流** | `vd_pol_tax` + `Treasury.CollectAll/PayTribute` + 附庸贡赋 | `PatchTaxFlow`（`BehActorGiveTax.execute` Prefix）+ `CityTreasury`/`KingdomTreasury` | 见 9.2（真冲突） |

### 9.2 补丁级/功能级硬冲突（**这是本节最重要的一条**）

| 冲突 | 机制 | 证据 | 建议 |
|---|---|---|---|
| **`BehActorGiveTax` 上交链被我方整段跳过** | 我们在 `BehActorGiveTax.execute` 上用 Prefix：城主（`isCityLeader()`）直接 `takeAllOwnLoot()` 并 `return false` ⇒ 原版 `payTributeToKing` **不会被调用**。而外交大修的 `vd_pol_tax`（税收体制）与 `Economy` 组的 `Treasury.CollectAll/PayTribute`、`Patch_PayTribute`（打在 `BehActorGiveTax.payTributeToKing` 上）全都挂在这条链上 | 我方 `Core/Patches/PatchTaxFlow.cs:73-102`（尤其 `:97-102`）；外交大修 `Government/Policies.cs:478-491`、`Economy/Treasury.cs:247-275` | 二者共存时：**`vd_pol_tax` 的 3 档只影响"我们之外的"路径，实际上等于失效**；玩家在议会里改税收体制看不到效果。要么我方财政关掉，要么把 9.1 的税收制度二选一 |
| **`Zones` 类补丁**（跨组，仅提示） | 外交大修的 `UI\KingdomView.cs:191` 补 `ZoneCalculator.checkFadeAndSelectionColors`，我们补 `Zones.getCurrentMapBorderMode` / `getForcedMapMode` / `MetaTypeAsset.getZoneOptionState`；不同方法，暂不撞 | `KingdomView.cs:191`；我方 `Core/Patches/PatchControlMapMode.cs:35-72` | 记录备查 |
| **`NameplateText` 系** | 它补 `NameplateText.showTextKingdom`（`KingdomView.cs:275`）与 `getStringForNameplate`（`:293`）；我们补 `NameplateText.setText`（`Core/Patches/PatchNameplateGdp.cs:103`）。**不同方法、同一条文本链** | 同上 | 我们往 `setText` 前置改文本、它在上游改，二者叠加顺序决定最终文本 `[推断]` |
| **`StatsWindow.showStatRow` 长重载** | 它补了带 11 参的 `showStatRow` 重载（`KingdomView.cs:120`）来改国库行；**我们已停用**同类补丁（`Core/Patches/PatchStatsRows.cs:19-27` 首行 `return;`） | 同上 | 无冲突，但**我方若将来恢复行注入会撞** |

---

## 10. 附：B 组补丁目标全表（15 处）与存档键全表

**Harmony 目标**（`Code\Government\` 内全部，`[已核实]`）：

| 目标 | 类型 | Prefix/Postfix | 文件:行 |
|---|---|---|---|
| `BabyHelper.applyParentsMeta` | 原版 | Postfix | `Lineage.cs:59-68` |
| `City.setLeader` | 原版 | Postfix | `Lineage.cs:70-79` |
| `Kingdom.setKing` | 原版 | Postfix | `Lineage.cs:81-90` |
| `CityBehCheckLeader.checkFindLeader` | 原版（私有） | Prefix（可短路） | `Offices.cs:95-104` |
| `Kingdom.getTaxRateTribute` | 原版 | Prefix（全接管） | `Policies.cs:478-491` |
| `Actor.updateStats` | 原版（热路径） | Postfix | `Policies.cs:495-511` |
| `Docks.isFull` / `isOverfilled` / `buildBoatFromHere` | 原版 | Prefix | `Policies.cs:515-585` |
| `KingdomBehCheckKing.execute` | 原版行为 | Prefix（可短路） | `Regime.cs:398-421` |
| `KingdomBehCheckKing.checkKingdomChaos` | 原版（私有） | Prefix（可短路） | `Regime.cs:424-439` |
| `Kingdom.trySetRoyalClan` | 原版 | Prefix（可短路） | `Regime.cs:442-451` |
| `KingdomBehCheckKing.findKingFromRoyalClan` | 原版（私有） | Prefix（可短路） | `Succession.cs:64-80` |
| `BehCheckPlotBase.isBasePlotCheckOk` | 原版（私有） | Postfix | `Succession.cs:86-104` |
| `PlotsEditor.addAugmentation` | 原版 | Postfix | `Succession.cs:107-120` |

**存档键**（全部写在原版 custom data 上）：

| 键 | 载体 | 含义 | 文件:行 |
|---|---|---|---|
| `vd_gov_form` / `vd_gov_military` / `vd_gov_auto` / `vd_gov_locked` | kingdom | 政体大类 / 军事共和 / 上次生效政体 / （旧版锁定，已清） | `Government.cs:32-36,305` |
| `vd_gov_term_start` / `vd_gov_term_ruler` | kingdom | 执政任期起点年 / 当选者 actor id | `Regime.cs:16-17` |
| `vd_pol_*`（12 个政策 id 本身就是键） | kingdom | 政策现行档位 | `Policies.cs:86-97` |
| `vd_tribute_restored` | kingdom | 议会关着期间还原了原版贡赋特质 | `Policies.cs:155,291-309` |
| `vd_parl_next` | kingdom | 下次开会年份 | `Parliament.cs:62` |
| `vd_bill_policy` / `vd_bill_option` / `vd_bill_player` / `vd_bill_proposer` | kingdom | 现行议案 | `Parliament.cs:63-66` |
| `vd_bill_rejected` | kingdom | 被否决议案记录（`政策=选项@年份;…`） | `Parliament.cs:67,682-704` |
| `vd_policy_lock_<policyId>` | kingdom | 玩家锁定该政策 | `Parliament.cs:68,547-557` |
| `vd_chief_id/x/y`、`vd_cadet_id/x/y` | **clan** | 该氏族"拿主意的人"及其意识形态惯性 | `Parliament.cs:316-319,354-373` |
| `vd_cycle_phase` / `vd_cycle_since` / `vd_mandate` / `vd_decay` / `vd_scar` / `vd_mandate_damage` | kingdom | 周期阶段/起始年/天命/积弊/沉疴/已应用伤害档 | `Cycle.cs:26-31` |
| `vd_clan_gen` | actor | 离最近在任祖先隔几代 | `Lineage.cs:11` |
| `vd_leader_clan` / `vd_merit_leader` | city | 前任城主的家族 / 唯才任命的城主 id | `Offices.cs:12,14` |
| `vd_plot_by_player` | plot | 玩家发起的密谋（不中止） | `Succession.cs:89` |
| `vd_guard` / `vd_guard_member` / `vd_guard_target` / `vd_guard_unpaid` / `vd_guard_unpaid_penalty` | army/actor/kingdom | 禁军相关（非本组，但被 `vd_pol_army` 驱动） | `Military\Guard.cs:14-18` |
| `vd_ledger_tax` / `vd_ledger_tax_last` | city | 本城今年/去年上缴 | `Economy\Ledger.cs:27-28` |

**新增/改动的资产**（不是存档键，但会持久影响世界）：
9 个政体特质 + 特质组 `vd_government`（`Government.cs:56-59`）；4 个周期特质 + 特质组 `vd_cycle`（`Cycle.cs:70-72`）；
4 个氏族政见特质 + 组 `vd_politics`（`Politics.cs:18-34`）；
忠诚资产 `loyalty_vd_republic`（`Government.cs:60-66`）、`loyalty_vd_dissent`、`loyalty_vd_grievance`（`Parliament.cs:81-94`）、`loyalty_vd_cycle`（`Cycle.cs:85-91`）；
好感资产 `opinion_vd_cycle`、`opinion_vd_weak_lord`（`Cycle.cs:73-84`）；
密谋资产 `vd_restoration`（`Restoration.cs:22-57`）；
**并把原版忠诚资产 `new_conquest.calc` 改成恒 0**（`Cycle.cs:92-94`）、把原版 `tax_rate_tribute_low/high` 两个特质**从特质库 list 里移出**（议会开着时，`Policies.cs:273-288`）。

---

## 11. 未核实 / 需要实测

1. `[未验证]` **运行时一次都没跑过**（没开游戏）。所有"谁先跑""会不会刷屏""面板能否同时打开"都是推断。
2. `[未验证]` `Cycle.Init` 对原版 `new_conquest` 忠诚资产的改写**不受任何开关控制**（`Cycle.cs:92-94` 在 `Init()` 里）：
   即使关掉 `vd_cycle_enabled`，"攻下城市 +10 忠诚"仍然是 0。**这条会影响任何依赖原版忠诚的模组（含我们）。** 需要实机确认。
3. `[未验证]` 政策数值与**我方 `LawMods` 乘数**叠加后的实际税率（两套税收制度的乘算顺序未查）。
4. `[未验证]` `Parliament.Personality()`（`Parliament.cs:406-420`）只读 `stats` 的三项，未查 `stats["personality_rationality"]`（`VoiceRadical:392`）在原版是何时写入的 —— 若为 0 则"狂人加倍"永不触发。
5. `[未核实]` `Succession.cs:24` 的 `CityActions.Annex`（在 `Code\Powers\CityActions.cs`，属别组）到底做了什么（我只核了调用点，没读实现）。
6. `[未核实]` `Guard` / `Armory` 的军饷与拨款**具体金额公式**（属 Military 组）；本文只声明"档位 → 比例"这条链。
7. `[未验证]` 我方 `UnrestEngine` 的起义与它的**大叛乱**在同一帧的相互作用（谁先 `makeOwnKingdom`、城会不会被两边重复拉走）。
8. `[未验证]` 王国窗口里它的 3 个页签按钮与我们 HUD 入口的**布局冲突**（我们已停用原版窗口注入，理论上不撞，但未实测）。
9. `[推断]` `vd_pol_form` 只有 2 档但 `threshold = 0.75`（`Policies.cs:177`）——政体变更在议会里**极难通过**，实际改政体主要靠 AI 事件（绝嗣/称帝/政变）或玩家强推。未实测通过率。

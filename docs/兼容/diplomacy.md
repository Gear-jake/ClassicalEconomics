# 外交大修 Diplomacy Overhaul · 只读兼容侦察

> 对象：创意工坊 1206560 / **3817246294**，**v0.14.0**，GUID **lapis0x0_diplomacy_overhaul**，targetGameBuild **719**，**109 个 .cs**。
> 关键声明位：**UsePublicizedAssembly = true** —— 它把 Assembly-CSharp 整体 publicize，能读写 internal/private 的原版成员。反过来说，**它也会碰到我们以为「私有」的原版字段**。
> 本机状态：目录里是 **mod.json.close**（NML 视为停用），源码完整可读。
> 我方基线：LedgerTransfer 唯一过账入口 / AnnualDispatcher + AnnualStageTable / UnrestConfig / Core.Compat。

## 0. 结论

1. 它是**政体 + 附庸 + 军队**三位一体的秩序重写，不是经济模组；但它顺手造了一套**王国国库 + 10 类年度账本 + 桑基流量图**，这是与我们正面相撞的那一块。
2. 它的钱**不守恒**：**vd_treasury** 只是 kingdom.data 里的一个 int，进账来自城主上缴的 loot，出账是军饷/军械/营建/密谋，与城市 gold **没有双向桥**。我们的 LedgerTransfer 是三层守恒账。两者并存 = 一个王国两个钱袋，且永远不会互相对平。
3. 它接管了三处我们也在管的东西：**城主上缴链**（BehActorGiveTax.payTributeToKing）、**上缴税率**（Kingdom.getTaxRateTribute）、**单位 AI 每帧决策**（BatchActors.b6_0_updateDecision）。前两处我们已让位；第三处是**窄判定重叠，可共存，但必须先定 Harmony 优先级**（见 §4.2 R1）。
4. 它**没有任何对外 API**：无事件、无接口类、无注册表。可用的只有 **public static 方法** + **91 个 vd_ 前缀 data 键**。这两条路都够用 —— 我们 10 月做的 DujMetrics 反射层走的正是这条路。
5. 我们按 **0.11.0** 写的反射契约，在 **0.14.0 逐条仍然成立**（§6 逐项复核）。新增但不影响旧契约的是 TreasuryWindow.Account / Armory / Guard / Works / Blocs / Elections / Situations。
6. 重叠共 **14 处**：**夺舍 2 / 让渡 3 / 共存 9**。
7. 最高风险不在钱，在**表现层**：我们的 Hoi4Labels 在 kingdom/city/alliance 地图模式下**抑制原版铭牌**并自绘，而它的「政体称号 / 联盟标注」全部打在 NameplateText 上 —— 装了它却**看不见**，且**不报错、不崩、无日志**。
8. 次高风险是**双国库的可见矛盾**：我们的 FlowTrendWindow 是挂在它的国库窗口上的（DujTreasuryHook），同屏两个「国库」数字，玩家只会认为我们算错了。
9. 不需要夺舍它任何玩法。S2（装它）下我方的正确姿势是：**它的钱按它的账，我们的钱按三层账，交汇处只记一笔**。
10. **无 3D / Worldfall 类玩法**。它唯一的「特殊玩法」是**自定义地图模式**（阵营图），见 §5。

## 1. 功能清单

### 经济（4 文件 + 军队经济 2 文件）

| 功能 | 做法 | 文件 |
|---|---|---|
| 王国国库 | kingdom.data 的 **vd_treasury**（int）；储备 = max(min(禁军两年饷×纪律, 国库×纪律), 每城 10)，战时 ×2、受强邻威胁 ×1.5 | Economy/Treasury.cs:26-42 |
| 城主上缴改道 | 接管 payTributeToKing：城主 loot 按 **getTaxRateTribute** 提取，国王分 **KingShare=0.2**，其余进国库；城主留 50% 入城库 + 50% 归自己 | Treasury.cs:266-282、:303-314 |
| 年度收税兜底 | 本国所有非国王城主的 loot 每年统一交一次（原版往往几年才交一次） | Treasury.cs:286-299 |
| 地方军军饷 | 每兵 **0.5/年**，从城库 gold 扣；发不出记 **vd_arrears**，涣散 = 积欠/(积欠+年饷)，逃兵 = 人数×涣散×**0.5**，留下者伤害 −涣散×**0.25** | Treasury.cs:184-259 |
| 禁军军饷 | 国库发；欠饷进 **vd_guard_arrears**，同样逃兵/减伤 | Military/Guard.cs:50-80 |
| 年度账本 | **10 类流量**（Tax/Tribute/Reparations/King/Overlord/Guard/Arms/Plots/ReparationsPaid/Works），今年/去年两档 + 20 条文本账簿 | Economy/Ledger.cs:10-155 |
| 营建 | 国家出钱放宽建筑上限：每城每类 +2、名额 = 领地格数/20、每年最多 3 项；按「需要度×边际收益」打分，定项后攒钱不重算 | Economy/Works.cs |
| 建筑效果 | 市场（回家生钱加成）、神庙（忠诚 +10×权重）、兵营（兵额 +10%×权重）、箭塔（每档军械 +2 箭）、雕像（首都国王声望）、风车（所有风车开农田）；权重 = 2 − 2/2^n | Economy/Buildings.cs |
| 制式军械 | 6 档（铜/青铜/铁/钢/秘银/精金），国家与城市两级预算；买/熔/修，伤害 +10%~+80%；材料官价 MetalPrice=2、商队进口 MetalImport=5，木石各 1（**全硬编码**） | Military/Armory.cs:39-61 |

### 军事（7 文件）

| 功能 | 做法 | 文件 |
|---|---|---|
| 禁军编队 | 都城全部兵 + 其他城按兵制上调的兵编成**不挂城**的原版 Army，每队 ≤100 人，国库发饷，国家 AI 指挥 | Military/Guard.cs |
| 国家 AI | 每月只给空闲编队挑目标，挑完锁定执行；只有都城告急才召回 | Military/GuardAI.cs（881 行） |
| 地方军 AI | 兵制为贵族私兵时照原版主动出击，其余以守土为主（最近边境城驻扎/回防/合力攻城） | Military/LocalAI.cs |
| 军团命令 | 进攻/驻扎/扎营/召回，命令存 army.data | Military/Orders.cs（约 570 行） |
| 框选下令 | 不拿神力也能左键框选、右键下令（原版仅神力可用） | Military/BoxCommand.cs |
| 攻城修正 | 补原版「城里还剩 1 人则进度封顶 5%」与「队长进城乱转」两处 | Military/Siege.cs |
| 跨海运兵 | 每支军队单独一张打车单、单独一艘船 | Military/Transport.cs |
| 目标提示 | 量子精灵画箭头 + 区域高亮 | Military/Visuals.cs |

### 外交（11 文件）

| 功能 | 做法 | 文件 |
|---|---|---|
| 附庸关系 | 只存 **vd_overlord_id**（禁附庸链）；MakeVassal/Release/ReleaseCity/Power/阵营判定 | Diplomacy/Vassals.cs |
| 整合度 | 0–100，按宗主周期阶段与两国结构因素漂移；过线转**行省**（世袭/普通），退线回自治领/公国 | Diplomacy/Integration.cs |
| AI 分封 | 偏远城叛乱成功有概率变成附庸；大国主动分封边缘城 | Diplomacy/Feudal.cs |
| 分封宗室 / 收归直辖 | 超治理上限时封给王室（最多 3 城）/ 行省城收回直辖（先飞地后邻接，行省首都最后） | Appanage.cs / DirectRule.cs |
| 独立 | 独立密谋、独立战争、结局 | Diplomacy/Independence.cs |
| 版图连片 | 用 neighbours_cities 算连通，本土/飞地；每年调整一次辖区 | Diplomacy/Territory.cs |
| 阵营 | 宗主+附庸（+联盟全体）算一个阵营；AI 挑目标/估兵力/友方判定/图层染色全按阵营 | Diplomacy/Camp.cs、AiTargets.cs |
| 和谈 | 战果 −100..+100（城 80/首都 20/实力 10），四档和约（白和平/赔款/赔款+让附庸/称臣）；**赔款拿败方仓库 20%（让附庸档 30%）** | Diplomacy/PeaceTalks.cs:35-50、:294-330 |
| 附庸随战 | 宗主参战则附庸同侧；宗主与附庸出现在对立面即解除附庸 | Diplomacy/VassalWars.cs |
| 联盟视图 | 联盟图层按阵营重画（染色/名牌/高亮/提示/点击） | Diplomacy/AllianceView.cs |
| 同化 | 附庸强制同化、教化政策忠诚修正、居民文化转化 | Diplomacy/Assimilation.cs |

### 政体 / 内政（16 文件）

| 功能 | 做法 | 文件 |
|---|---|---|
| 政体 | GovForm（君主/共和/军政府）、称号本地化、战争耐心（WarTimeout/WarStrengthRatio） | Government/Government.cs |
| 政变与改革 | 篡位/兵变/政体改革/任期 | Government/Regime.cs |
| 继承与选官 | 王室继承、宗室优先、唯才是举、城主选拔 | Succession.cs / Lineage.cs / Offices.cs |
| 议会 | 席位（城人口开方×2）、议案、表决、锁定政策、每 N 年开会 | Parliament.cs + .Draft/.Stance |
| 政策 | **12 条政策**两轴（激进/集权）；税率三档 **25/50/75%**；税制/领地/选官/教化/军械/兵制/附庸贡赋等 | Policies.cs:76-110、:147 |
| 集团 | 派系/政治集团 + 密谋 | Blocs.cs / Blocs.Plots.cs |
| 王朝周期 | 天命 Mandate、Scar、Empire 判定、大叛乱、改朝换代、单独媾和 | Cycle.cs（约 590 行） |
| 局势 | Coronation/Decline/Mutiny/Regency/Vacancy 五类，含历史与效果 | Situations/*（7 文件） |
| 关系/复辟 | 家族关系、复辟 | Relations.cs / Restoration.cs |

### UI（14 文件）

| 功能 | 做法 | 文件 |
|---|---|---|
| 页签宿主 | 往**原版王国窗口左侧页签栏**插按钮、另开 ScrollWindow（before/spacer 控制插入位与空位） | UI/KingdomTabWindow.cs |
| 国库页 | 存金 + 去年结余 + 桑基流量图 + 账簿 | UI/TreasuryWindow.cs、SankeyGraphic.cs |
| 王国视图 | 政体称号、概览加宗主行、tooltip、**地图名牌称号**、附庸边界染色 | UI/KingdomView.cs |
| 君主称呼 | 历代君主、称呼、忠诚/好感条目文案 | UI/RulerTitles.cs |
| 议会/选举/集团 | ParliamentWindow(+Policies/Seats)、ElectionWindow(+Fiefs)、BlocListWindow | 同名文件 |
| 阵营地图模式 | 自定义 map_mode + 染色 + 名牌 + 点击/提示 | UI/BlocMapView.cs、BlocShape.cs |
| 附庸/局势/军队/设置 | VassalsView、SituationWindow、ArmyView、SettingsWindow、ClanRelationsView | 同名文件 |
| 组件库 | UiKit（表头/盒子/行）、ModTab | UiKit.cs |

### 框架 / 事件 / 性能

| 功能 | 做法 | 文件 |
|---|---|---|
| 年/月节拍 | 每月挂在 **WarManager.update**；年结按 **kingdom.id % 12 + 1** 错开，逐国跑 14 个阶段；YearLength=60 世界秒 | Core/Clock.cs |
| 公共补丁 | 多系统共用的原版方法只挂一处，按序调用（setKing/joinAnotherKingdom/removeObject/joinAttackers/joinDefenders/endWar/工具提示/密谋池） | Core/Hooks.cs（205 行） |
| 熔断 | 按系统 Sys 熔断，一个系统炸不连累别的 | Core/Safety.cs |
| 任务隔离 | **包裹 Batch<Actor>.runUpdater 与 ProjectileManager.updateProjectiles**，逐个单位 try/catch | Core/Isolation.cs:192、:290 |
| 原版 bug 兜底 | 关系引用补全、好感逐项容错、弹道国家失效、残缺王国灭亡日志 | Core/Compat.cs |
| 热重载/开发命令 | DevReload + 12 个 Perf/Dev 工具（计时、堆、基准、校验器） | Core/DevReload.cs、Perf/Dev/* |
| 世界日志 | 10+ 类事件文案 | Core/WorldLogs.cs |
| 性能 | 单位池、敌人搜索、区域模拟、视觉节流、建筑脏表、地图边线重绘节流 | Perf/*（12 文件） |

## 2. 与我方的重叠点（14 处）

| # | 层 | 对方做什么 | 我们做什么 | 重叠性质 |
|---|---|---|---|---|
| O1 | 数据+结算 | 王国国库存量 **vd_treasury**，有储备公式、UI、被军饷/军械/营建消耗 | LedgerKind.Kingdom 钱包 + LedgerTransfer 过账 + AnnualAudit | **同一个人两个钱袋** |
| O2 | 结算入口 | patch **BehActorGiveTax.payTributeToKing**（城主分支） | patch **BehActorGiveTax.execute**（市民分支 + 城主分支已让位） | 同方法族双入口，现状已分工 |
| O3 | 数据源 | patch **Kingdom.getTaxRateTribute** → 政策 25/50/75% | TreasuryEngine 读同一方法算 F5 进贡；UnrestConfig 税率只管市民分支 | 同一数据源，一方改写一方读 |
| O4 | 账本+UI | Ledger 10 类年度流量 + 20 条账簿 + 桑基图 | MoneyFlow/AnnualAudit + FlowTrendWindow（**挂在它的窗口上**） | 两本账同屏 |
| O5 | 关系数据 | Vassals 全套（关系/整合度/贡赋/独立/分封） | VassalProbe 只读 GetOverlord；控制力/信任读它 | 同一个概念两套读写权 |
| O6 | 结算 | 和谈赔款**直接从败方城库 takeResource**（20%/30%） | LedgerTransfer 是唯一入口；AnnualAudit 会对不上账 | 它造了一条绕过账本的流出 |
| O7 | 结算 | 军饷（0.5/兵/年）+ 欠饷 + 逃兵 + 征兵门槛（tryToMakeWarrior） | 科技军械线已整体删除；ArmyCommands 只下指令、不管钱 | 概念重叠但当前无实现冲突 |
| O8 | 价格 | 木/石 1、金属官价 2、进口 5 —— **全部编译期常量** | 商队价 / PriceLevel 物价引擎 | 同类价格的第二套真值 |
| O9 | 建筑 | 6 类建筑效果 + 营建放宽上限 | 我方**未 patch** 建筑/箭塔/农田/建筑上限（已核） | 无重叠（记录在案） |
| O10 | 表现 | patch NameplateText.showTextKingdom / getStringForNameplate / actionAlliance | Hoi4Labels **抑制原版铭牌**自绘弧形名 | **同一层互相遮蔽** |
| O11 | UI 宿主 | KingdomTabWindow 往原版页签栏插按钮 + 占空位 | KingdomWindowIntegration 在 StatsWindow.create 注入内阁入口 | 同一根页签栏 |
| O12 | 时序 | 月节拍 + 按国家错开年结（id%12+1） | AnnualDispatcher.RunYear + Poll（世界年一次） | 两条年时钟 |
| O13 | 政策/法典 | Policies 12 条 + Parliament.Enact | 法典页在 S2 整页换成它的政策（已实现） | 已裁决的让渡 |
| O14 | AI 热路径 | patch **b6_0_updateDecision / b6_updateAI / setCitizenJob / makeWarrior** | PatchCaravanAiGuard patch **b6_0_updateDecision / setCitizenJob** | **双补丁同方法** |

## 3. 裁决

裁决口径：数据模型完备度 / 守恒性 / 可扩展性 / 玩家可见表现 / 代码完整度。

### 3.1 夺舍（2 处）

**O10 铭牌 —— 夺舍（既成事实），但必须补一个转接**

我方 Hoi4Labels 在 kingdom/city/alliance 模式下抑制原版铭牌（Hoi4Labels.cs:142，条件在 :149-151），整层由我们绘制 —— 这套已经过实机长跑，视觉与「不出境」验收都在它上面，退回去等于推翻一整条线。
它的称号能力（政体名、附庸宗主、联盟标注）**只在原版铭牌组件里生效**，所以在我们开启铭牌时被静默吃掉。
处置：铭牌层归我方；在 Hoi4Labels 拼字符串时，若 **CompatMode.DujActive** 且有对应类型，反射读 **Government.TitleKey(Kingdom)** / **Vassals.GetOverlord(Kingdom)** 把称号缀进我方文本。宁可少一个称号，也不能让它整套称号功能无声消失。

**O8 物资价格 —— 夺舍（分两阶段）**

它的木/石/金属/进口价是**编译期常量**（Works.cs:29、Armory.cs:51，且 Armory.MetalImport 是 internal const，内联进 IL，无法 patch 值）。我方有商队价与 PriceLevel，是唯一有「价格随供需变动」能力的一方。
阶段一（共存）：不动它，只在文档与设置页标注「双轨价」，避免玩家质疑物价不一致。
阶段二（夺舍）：Harmony 挂 **DiplomacyOverhaul.Works.Cost(City, BuildingAsset)**（private static int）与军械采购的取价点，返回我方价格。**风险中高**：私有方法、签名易漂；必须带「方法找不到就回退它的原值」的 fail-soft，并且加运行期断言（§4.4）。

### 3.2 让渡（3 处）

**O1 王国级国库存量 —— 让渡存储，保留结算权**

依据：它的 vd_treasury 已经和**政策（军械拨款）/议会/军饷/军械/营建/国库页**五处绑定，是一个有唯一可见出口的闭环；我们这边的 Kingdom 钱包没有任何独占出口，只在过账与审计里当端点。两份存量并存，玩家在国库页看到的数字与我们的趋势图必然矛盾。
裁决：S2 下 **LedgerKind.Kingdom 的存量读写落到 Treasury.Get/Add**（反射，公有方法，风险低），我方保留 LedgerTransfer 的过账语义与 AnnualAudit；城市/居民两层钱包不动。
这样「钱守恒」的口径变成：三层账内部守恒，Kingdom 这一层以它的 int 为准，**跨层过账仍是唯一入口**。

**O5 附庸与贡赋 —— 全让**

它有 11 个文件、整合度状态机、独立战争、分封/直辖/同化。我方只有 VassalProbe 只读（VassalProbe.cs:29）与 Control 系数。这是典型的「对方更好」：数据模型完备度我方为 0，代码完整度它满配。
裁决：关系与贡赋规则全让它；我方只保留**贡赋对经济的影响**（把它的 Tribute/Overlord 流量折进我方账本显示）。现已如此，无需动作。

**O13 政策与法典 —— 全让（已实现，只补两点）**

法典页在 S2 整页换成它的 12 条政策（DujMetrics.BuildLawPage / TryEnact，DujMetrics.cs:309），走它自己的 **Parliament.Enact** 官方入口。
补两点：① 政策表必须**遍历 Policies.All** 而不是硬编码 id 列表（0.14.0 已到 12 条且档位数不等：兵制 4 档、军械 4 档、贡赋 4 档）；② 它的 Policy.active=false 的是「摆出来但点不动」的空政策，我方 UI 必须灰掉而不是隐藏，否则玩家会以为我们漏了。

### 3.3 共存（9 处）

| # | 裁决 | 依据与要做的动作 |
|---|---|---|
| O2 | 共存（现状），**但要关掉我方 F5** | 市民分支归我们、城主分支归它，分工干净。**问题**：S2 下我方 TreasuryEngine 的 F5 仍按 getTaxRateTribute 从城库再抽一次上行流，而它的国库已经收过国王份 ⇒ 同一笔税被抽两遍，城库见底。动作：S2 下 F5 整段跳过，上行流以它的 Tribute/King 流量为准。 |
| O3 | 共存（只读） | 我们**不 patch** getTaxRateTribute（它已占），只读。文档要写明：S2 下我们的贡率开关对城主分支失效，只影响市民分支。 |
| O4 | 共存（分工） | 它的账是「国库视角」，我们的是「全社会三层视角」，语义不同不合并。动作：FlowTrendWindow 在 S2 标题显式标注口径（全社会/国库），并把它的 Treasury 变化作为外部流量登记，避免审计差额被当成 bug。 |
| O6 | 共存（它执行，我们记账） | 赔款必须留痕。**最省事的接入不是 patch 私有方法**，而是读 **war.data 的 vd_treaty / vd_treaty_paid**（形如 「gold:120;wood:30」 的明细串），在 **WarManager.endWar** 的 Postfix 里按明细补记一笔城库流出。零反射、零私有签名依赖。 |
| O7 | 共存（完全让它） | 我方军费线已随科技军械整块删除，无重复扣款。动作：军费/军械面板在 S2 改为只读它的 Guard/Ledger 数据；不要再自建军饷。 |
| O9 | 共存（零动作） | 已核：我方未 patch BehGenerateLootFromHouse / getArmyMaxMultiplier / getLimitOfBuildingsType / BuildingTower / CityBehCheckFarms，与它零冲突。 |
| O11 | 共存（排布约定） | 同一个页签栏：它用 before/spacer 占位插入，我们注入的是内阁入口。动作：我方入口排在它的页签之后、不占同一个 spacer；实机验收「页签数 = 原版 + 它 3 个 + 我方 1 个」。 |
| O12 | 共存（不要合并时钟） | 它按国家错开年结是**性能正确**的做法（避免同帧结全国），我们按世界年一次。风险：我们的阶段可能读到「有的国家已结、有的没结」的中间态。动作：我方阶段**只读它的 LastYear**（已封账），不读 ThisYear / 当前 Treasury 做当年判断。 |
| O14 | 共存，**但必须定优先级** | 两边都 patch BatchActors.b6_0_updateDecision 与 City.setCitizenJob，都是 Prefix 且都可能 return false —— **先返回 false 的那个会让另一个整段跳过**。动作：我方 PatchCaravanAiGuard 设 **HarmonyPriority.Low**（在它之后执行），并且判定保持极窄（只认驮夫候选）；另加运行期断言：它的禁军编队成员（vd_guard_member）不被我们拦。 |

## 4. 具体接入点

### 4.1 反射可用的公有面（0.14.0 已逐条核实）

| 类型（全名） | 成员 | 风险 |
|---|---|---|
| DiplomacyOverhaul.Treasury | int Get(Kingdom) / void Add(Kingdom,int) / int Take(Kingdom,int) / void Income(Kingdom,int) / int Reserve(Kingdom) / bool Unpaid(City) / float Penalty(Actor) | 低（公有静态） |
| DiplomacyOverhaul.Ledger | int LastYear(Kingdom, Ledger.Flow) / int ThisYear(Kingdom, Flow) / int LastYear(City) / bool HasLastYear(Kingdom) / void CloseYear() / void Log(Kingdom,string,string,int) / List<Ledger.Entry> Entries(Kingdom) | 低 |
| DiplomacyOverhaul.TreasuryWindow | void Open(Kingdom) / Account Of(Kingdom) / const string IconPath | 低（我们已在用 Open） |
| DiplomacyOverhaul.KingdomTabWindow | ctor(string,string,int,float,float,Action<Kingdom>,Action) / bool IsOpen / string before, spacer / Func<bool> enabled | 低 |
| DiplomacyOverhaul.Vassals | Kingdom GetOverlord(Kingdom) / bool IsVassal / List<Kingdom> GetVassals / bool HasVassals / Kingdom Root / bool SameBloc / int Power / string MakeVassal(Kingdom,Kingdom,float) / string ReleaseCity(City, out Kingdom) / void Release(Kingdom) | 低 |
| DiplomacyOverhaul.Policies | List<Policy> All / Policy Get(string) / int Value(Kingdom,string) / int Default | 低 |
| DiplomacyOverhaul.Policy | int Get(Kingdom) / void Set(Kingdom,int) / bool CanPropose(Kingdom) / string OptionName(Kingdom,int) / string OptionKey(int)；字段 id/tab/axis/count/active | 低 |
| DiplomacyOverhaul.Parliament | void Enact(Kingdom, Bill) / bool Locked(Kingdom,Policy) / void SetLocked(Kingdom,Policy,bool) / List<ParliamentClan> Clans(Kingdom) / int TotalSeats(List) / Clan RulingClan(Kingdom) / int CityLoyalty(City) / int CitySeats(City) | 中（Bill 结构） |
| DiplomacyOverhaul.Bill | 字段 Policy policy; int option; bool player | 中（0.14.0 仍是这三字段） |
| DiplomacyOverhaul.Cycle | CyclePhase Get(Kingdom) / float Mandate(Kingdom) / int DamagePercent(Kingdom) / float Scar(Kingdom) / bool IsEmpire(Kingdom) | 低 |
| DiplomacyOverhaul.Government | GovForm Form(Kingdom) / bool IsRepublic / int CityLoyalty(City) / int WarTimeout / float WarStrengthRatio / string TitleKey(Kingdom) | 低 |
| DiplomacyOverhaul.Orders | string EnsureWar(Kingdom,Kingdom)（null=成功）/ List<Army> ArmiesOf(Kingdom) / City AttackTarget(Army) | 中（会真开战，别当查询用） |
| DiplomacyOverhaul.PeaceTalks | Treaty TreatyOf(War) / void YearlyCheck(War) | 低 |
| DiplomacyOverhaul.Armory | int TierOf(Kingdom) / int TierOf(City) / float BudgetRate(int) | 低 |
| DiplomacyOverhaul.Clock | const double YearLength = 60.0 / bool Due(ref double, double) | 低 |

注意：**Ledger.Flow 是按 int 落盘的枚举**（存档里存序号）。取值必须**按名字**从类型上取，不要硬编码 0..9 —— 它的 10 类顺序属于实现细节。

### 4.2 我方可以 patch 的 Harmony 目标

| # | 目标（全名.方法） | 签名 | 公有性 | 用途 | 风险 |
|---|---|---|---|---|---|
| R1 | BatchActors.b6_0_updateDecision | 逐单位决策 | 私有 | 与我方 PatchCaravanAiGuard 撞车 | **高**：每帧每单位，双 Prefix，先 false 者胜 |
| R2 | DiplomacyOverhaul.PeaceTalks.Settle | static void(War, Kingdom, Kingdom, Treaty) | 私有 | 赔款记账 | 中高（私有签名漂移）；**建议改用 R3** |
| R3 | WarManager.endWar | void(War, WarWinner) | 公有 | Postfix 读 war.data 的 vd_treaty/vd_treaty_paid，补记赔款流出 | 低 |
| R4 | DiplomacyOverhaul.Vassals.MakeVassal / Release | static string(...) / static void(Kingdom) | 公有 | 附庸变动时刷新我方经济视图 | 低 |
| R5 | DiplomacyOverhaul.TreasuryWindow.Open | static void(Kingdom) | 公有 | 已在用（DujTreasuryHook）：打开即跟随 | 低 |
| R6 | DiplomacyOverhaul.KingdomTabWindow.EnsureButtons | static void(KingdomWindow) | 公有 | 我方页签按钮排布固定 | 低 |
| R7 | DiplomacyOverhaul.Ledger.CloseYear | static void() | 公有 | S2 下的年度对齐锚点（它封账后我们再结年） | 低 |
| R8 | DiplomacyOverhaul.Treasury.CollectAll | static void() | 公有 | 拿「它的上缴已结」时刻，做镜像读取 | 低 |
| R9 | DiplomacyOverhaul.Works.Cost | static int(City, BuildingAsset) | 私有 | 阶段二物价夺舍 | 中高 |

反射纪律（沿用现网门禁）：只走 AppDomain.GetAssemblies() + asm.GetType(全名,false)，**不 Assembly.Load、不 Type.GetType(第三方)**；解析失败 2 秒重试；缺一个就那一行降级，不整块消失。

### 4.3 data 键契约（比反射更稳，建议优先用）

| 载体 | 键 | 语义 |
|---|---|---|
| kingdom.data | **vd_treasury** | 国库存金（int） |
| kingdom.data | **vd_ledger_last_i / vd_ledger_i** | 去年/今年第 i 类流量（i = Ledger.Flow 序号） |
| kingdom.data | **vd_ledger_closed** | 是否封过账 |
| kingdom.data | **vd_ledger_log** | 20 条账簿，tab 分隔，最新在前 |
| kingdom.data | **vd_overlord_id** | 宗主 id（附庸关系唯一真值） |
| kingdom.data | **vd_gov_form / vd_gov_military** | 政体 |
| kingdom.data | **vd_pol_<policy>** | 每条政策的现行档位（Policy.Set 直写这个键） |
| kingdom.data | **vd_year_settled** | 它已结算的年份（判断是否已结） |
| kingdom.data | vd_guard_arrears / vd_guard_disarray | 禁军欠饷/涣散 |
| city.data | **vd_ledger_tax / vd_ledger_tax_last** | 本城今年/去年上缴 |
| city.data | vd_arrears / vd_disarray | 地方军欠饷/涣散 |
| city.data | vd_works_* | 营建名额/需要度/前线标记 |
| war.data | **vd_treaty / vd_treaty_paid / vd_treaty_ceded** | 和约档位/赔款明细/让出附庸数 |
| army.data | vd_guard / vd_guard_target / vd_army_task* | 禁军编队/目标/任务 |

### 4.4 必须补的运行期断言

1. **税链只抽一次**：S2 下统计「本年城库→国库上行流」的来源数，>1 就 LogError（当前 F5 与它的 Tribute 并存，属于已知双抽）。
2. **赔款已留痕**：endWar 后若 vd_treaty >= 2（赔款档）却没有对应流出记录 ⇒ 报警。
3. **铭牌没被吃**：S2 且 Hoi4Labels 开启时，检查我方铭牌文本是否含称号；不含则记一条一次性提示（不要刷屏）。
4. **双补丁都在**：启动时确认我方 PatchCaravanAiGuard 与它的 Guard 补丁同时存在，打印两者优先级（Harmony 会按 priority 排序，写日志即可回溯）。
5. **它的年结确实在跑**：每 5 个游戏年检查 vd_year_settled 是否推进；不推进说明它的 Clock 挂了，我方不应再依赖它。

## 5. 特殊玩法（3D / 地图模式）

**没有 3D，也没有 Worldfall 类玩法**。它没有实体单位之外的空间系统，没有独立场景，没有自定义渲染管线。
最接近「特殊玩法」的是**自定义地图模式**（UI/BlocMapView.cs）：它 patch **Zones.getMapMetaAsset**、**HotkeyLibrary.switchZones**、**NameplateManager.findObjectForTooltip / getCurrentMode**、**MetaTypeAsset.selectAndInspect**，做出一个「阵营图」图层（按 Camp 染色 + 名牌 + 点击）。
与我方经济数据的对接建议：

1. **不要把经济叠色塞进它的阵营图**。它的图层按 map_mode 分发，我方 CaravanRouteOverlay 是独立 overlay，物理上能共存，视觉上会互相盖住（尤其附庸边界染色）。
2. 我方 Hoi4Labels.CurrentMode() 对未知 map_mode 返回 other（Hoi4Labels.cs:156-171），所以在它的阵营图上**不抑制原版铭牌** ⇒ 它的阵营名牌正常显示，我方 HOI4 铭牌不出现。这个默认是对的，建议保持。
3. 若要做「经济图层」，正确落点是**我们自己的 overlay**（复用 CaravanRouteOverlay 的绘制路径），在它的阵营图上叠加半透明贸易流量，而不是改它的 map_mode。
4. 数据来源就是 §4.3 的键：vd_treasury / vd_ledger_last_i / vd_overlord_id，加上我方 MoneyFlow，足以画出「谁在给谁上贡、谁在赔款」。

## 6. 既有接缝复核（0.11.0 → 0.14.0）

我们在 2026-10-25 按 **0.11.0** 写死了 DujMetrics 的反射契约（DujMetrics.cs:45-54 类型全名、:56-78 成员）。逐条复核结果：

| 契约项 | 0.14.0 状态 |
|---|---|
| Policies.All / Policy.Get/Set/CanPropose/OptionName/OptionKey | **在** |
| Parliament.Enact(Kingdom, Bill) / Locked / SetLocked / Clans / TotalSeats / RulingClan | **在** |
| Bill 三字段 policy/option/player | **在**（Parliament.cs:44-48） |
| Treasury.Get / Unpaid / Penalty | **在** |
| Ledger.LastYear/ThisYear/HasLastYear/LastYear(City)，Flow 10 类 | **在**（Flow 未增删） |
| Vassals.GetOverlord/IsVassal/GetVassals/HasVassals/Root/SameBloc/Power | **在** |
| Cycle.Get / Mandate / DamagePercent | **在** |
| Government.Form / IsRepublic / CityLoyalty | **在** |
| Orders.EnsureWar | **在** |
| TreasuryWindow.Open(Kingdom) / _shell.IsOpen（DujTreasuryHook） | **在** |
| Vassals.GetOverlord(Kingdom)（VassalProbe） | **在** |

结论：**旧契约零破坏**，不需要为 0.14.0 改 DujMetrics 的解析逻辑。可以新增（不在旧契约、但值得接）的是：TreasuryWindow.Account、Armory.TierOf/BudgetRate、Guard（无公有面，只读 data 键）、Works（同）、Blocs、ElectionWindow、Situations、Government.WarTimeout/WarStrengthRatio、Cycle.Scar/IsEmpire。

## 7. 建议实施顺序

1. **止血（半天）**：S2 下关闭我方 F5 进贡（O2 的双抽），并在 FlowTrendWindow 标题标注口径（O4）。这两条不改任何第三方代码，收益最大、风险最低。
2. **补记账（1 天）**：WarManager.endWar Postfix + 读 vd_treaty_paid 补记赔款（O6/R3），让 AnnualAudit 在 S2 下不再出现无法解释的差额。
3. **双补丁定序（1 天）**：给 PatchCaravanAiGuard 设低优先级并加断言（O14/R1）。这是唯一可能互相打断对方功能的点，必须在长测前做。
4. **铭牌称号转接（1 天）**：Hoi4Labels 在 S2 下缀它的 TitleKey（O10），避免它的称号功能无声消失。
5. **国库存量让渡（2–3 天，需拍板）**：LedgerKind.Kingdom 落到 Treasury.Get/Add（O1）。这一步会动守恒口径，必须单独过门禁 + 长测。
6. **物价夺舍（观察后再做）**：只有玩家确实抱怨物价双轨时才动 Works.Cost（O8 阶段二）。

全程不需要 patch 它任何**私有玩法方法**（唯一例外是阶段二的 Works.Cost，且必须 fail-soft）。

## 附录 A：与我方相关的补丁目标（它 143 处中的关键项）

| 原版方法 | 它的用途 | 与我方关系 |
|---|---|---|
| BehActorGiveTax.payTributeToKing | 城主上缴改道 | **我方 execute 已让位** |
| Kingdom.getTaxRateTribute | 税率改由政策决定 | 我方读、不 patch |
| City.tryToMakeWarrior | 征兵门槛 | 我方不 patch |
| Actor.hasEnoughMoney / spendMoney | 国王密谋改由国库付 | 我方只在 PatchFoodPayment 里调用，不 patch |
| BatchActors.b6_0_updateDecision / b6_updateAI | 禁军编队拦截 | **我方 PatchCaravanAiGuard 同方法** |
| City.setCitizenJob / makeWarrior | 阻止被拉去干活/征兵 | **我方 setCitizenJob 同方法** |
| KingdomWindow.showStatsRows / showTopPartInformation | 称号与概览行 | 与我方注入入口同窗口 |
| StatsWindow.showStatRow（10 参重载） | 概览加行 | 我方不 patch 该方法 |
| NameplateText.showTextKingdom / getStringForNameplate | 地图称号 | **我方整层抑制** |
| TileZone.getAllianceOnZone / NameplateLibrary.actionAlliance | 联盟按阵营显示 | 与我方铭牌模式互斥 |
| WarManager.update | 它的月节拍入口 | 与我方年度锚点并行 |
| WarManager.endWar / War.update / War.joinAttackers / joinDefenders | 和谈与附庸随战 | 我方只在 endWar 加 Postfix |
| MapBox.Update | 它的帧首 Safety/Isolation | 我方无同点补丁 |
| Batch<Actor>.runUpdater / ProjectileManager.updateProjectiles | 逐单位异常隔离 | **全局性改动**：任何人抛异常都不再中断整帧 |

## 附录 B：它的全局性行为（不是重叠，但要知道）

1. **Isolation 包裹了 Batch<Actor>.runUpdater 与 updateProjectiles**（Isolation.cs:192/290）。这会让「某模组单位每帧抛异常」从卡死变成静默失败 —— 好处是稳，坏处是**我们自己的 bug 也会被吞掉、只是日志变多**。S2 下排查我方单位问题时，不能假设异常一定表现为卡顿。
2. **Safety 按系统熔断**：某系统连续失败会被停用，日志里会有明确行。S2 下若它的系统被熔断，它的国库/军饷会停摆，我方读到的是冻结数据 —— 我们的降级逻辑要能接受「对方数据不前进」。
3. **它按国家错开年结**（id%12+1），所以任意时刻世界里都有一批国家已结、一批没结。任何「读全世界当年数据做全局计算」的代码在 S2 下都会读到半成品。
4. **它 publicize 了整个 Assembly-CSharp**，所以它对原版 internal 字段的读写没有编译期保护；同理，它也可能改到我们依赖的原版内部状态（例如 City.gold_in_tax）。**不要假设原版字段在 S2 下保持原值**。

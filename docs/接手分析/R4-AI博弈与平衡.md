# R4：AI 博弈与平衡 —— 玩家为什么会碾压，以及怎么让博弈成立

- 版本：ClassicalEconomics **2.3.5** / targetGameBuild **719** / NML 源码模组
- 审计方式：**只读静态阅读**。未改源码、未编译、未运行游戏、未跑 `tools/` 下脚本。
- 行号口径：本仓 .cs 为 UTF-8 LF 无 BOM，`Get-Content` 按 ANSI 解码且不认裸 LF，**行号偏小**。
  本文行号全部用 read / grep 工具核对，**等于 VS Code 行号**。
- 标注：**【确证】** = 代码直读可得；**【推断】** = 由结构推出的量级/后果，需实机或计数验证。
- 定位前提（用户已决定）：**玩家 = 主权者，AI = 对手**。本文所有方案按此设计，不再把玩家当"银行家"。
- 相关前序：`docs/接手分析/P3-扮演机制与数值.md`（五本钱包、W1 收入量级、R5 四机制）。

---

## 0. 先给结论：碾压是**结构性**的，不是数值没调好

四条结构性不对称，按影响从大到小：

| # | 不对称 | 性质 | 证据 |
|---|---|---|---|
| **A1** | **AI 没有任何"针对玩家"的行为**：全仓没有一处 AI 会因为"这是玩家国"而改变目标选择、宣战、结盟或经济动作 | 缺失 | §1.2 |
| **A2** | **玩家有 AI 永远拿不到的专属战力**：`NationPowerEngine` 的 `nat_power_1/2/3` 只对玩家国计算，最高档 = 每个国民 **伤害 +90 / 护甲 +55**，而文明单位基线伤害只有 15 | 数值超模 | §1.3 |
| **A3** | **玩家的操作频率是 AI 的 ∞ 倍**：AI 一年只在年度阶段做一次加权随机决策；玩家可以随时点、且能看到每个选项的钱数与后果 | 频率/信息 | §1.1 |
| **A4** | **玩家不会输**：叛乱可被 20 金/年的"宣传"政策完全免疫；金库破产无惩罚；被掠夺只扣居民钱包与少量建筑；亡国只是解绑 + 一个 toast | 无失败条件 | §1.4 |

⇒ 只要 A1/A2/A4 不改，**任何数值微调都救不了博弈**：玩家对 AI 是"无限次操作 + 无限强兵 + 无后果"对"每年掷一次骰子"。

---

## 1. 诊断

### 1.1 玩家优势逐条清单（每条给文件:行）

| # | 优势 | 为什么是优势 | 证据 |
|---|---|---|---|
| 1 | **全知**：能读到任何王国的 GDP/人均/人口/基尼 | `EconomyEngine.KingdomStats` 是全局字典，UI 直接展示（`CabinetWindow.Chart.cs:19`、`FlowTrendWindow.cs:320`） | 【确证】 |
| 2 | **数值即时计算**：政策年费按**当前** GDP 现算后显示 | `CabinetWindow.Diplomacy.cs:260-263`（`PolicyAnnualCost` 三档全列） | 【确证】 |
| 3 | **操作无年界**：政策/法令/建设/法典/外交全部实时生效 | `NationEngine.EnablePolicy:224`、`TryEmergencyRelief:355`、`TryFestival:398`、`TryBuild:465`、`LawEngine.SetLawLevel:251`、`NationDiplomacy.*` | 【确证】 |
| 4 | **AI 只有年度结算**：法典演进一年一次、事件决策一年最多 2 次（季度最多 1 次） | `LawEngine.RunAnnual:408-432`；`DecisionEvents.EvaluateYear` 的 `MaxAiEventsPerYear = 2`（`:547`）、`MaxAiPerQuarter = 1`（`:629`） | 【确证】 |
| 5 | **玩家专属战斗加成** | 见 §1.3 | 【确证】 |
| 6 | **玩家能任意宣战**，且**军力≥对方时求和免费** | `NationDiplomacy.DeclareWar:212`、`SueForPeace:285-288`（`myPower >= theirPower` → 免费和谈）；AI 只能等事件 | 【确证】 |
| 7 | **玩家能凭空获得启动资金**（城库 20% + GDP×0.5%），AI 没有对应机制 | `NationEngine.Claim:137-159` | 【确证】 |
| 8 | **玩家可退出后立即重认同一国**，反复抽 20% 城库 | `NationEngine.cs:121`（`_nationKingdomId != 0` 才查冷却）+ `:173` | 【确证】 |
| 9 | **玩家能放置任意原版建筑**（含 AI 永远不会造的港口/城墙），AI 没有放置建筑的能力 | `NationEngine.BeginNativePlacement:891` → `GameHelpers.PlaceNativeBuilding:185` | 【确证】 |
| 10 | **玩家的抉择事件有弹窗、可挑最优项、能看代价**；AI 只按"国性权重 + 性格偏置"加权随机 | `DecisionEvents.Choose:741`（玩家）vs `AiChoose:706-727`（AI） | 【确证】 |
| 11 | **事件的钱只对玩家生效**：AI 国的 `playerInvolved` 恒 false，事件里的金库/征税/济贫整段跳过 | `DecisionEvents.Effects.cs:24`（`playerInvolved = isPlayer \|\| k.data.id == playerId`），`:40-78` 三段全在该布尔下 | 【确证】 |
| 12 | **AI 的法典升级受钱限制**，而玩家的法令/政策扣款失败只是"暂停"（甚至不退钱，见 P3 §5.2） | `LawAi.TickNation:63-65`（`!CollectAIFunds` 就 `continue`） | 【确证】 |

### 1.2 AI 到底怎么决策 —— 以及"AI 有没有针对玩家"

#### (a) 目标选择：只有一个函数，且它不针对玩家【确证】

全仓**唯一的**"挑一个王国作为目标"的函数是 `NationDiplomacy.PickTarget`（`Core/NationDiplomacy.cs:81-170`），
它的**唯一调用方**是抉择事件效果（`DecisionEvents.Effects.cs:99` 宣战、`:108` 结盟）。

```text
mode = -1  → 池中 GDP 最高者（:121-131）
mode =  0  → 池中随机（:116）
mode =  1  → 池中 GDP 最低但 ActorCount>0（:132-142）
mode =  2  → 当前交战国，无则回退 mode=-1（:90-104）
结盟 -1    → 关系+好感最好（:146-155）；结盟 1 → GDP 最强（:156-166）
```

三条必须写清的事实：

1. **与"邻国"无关**：注释与事件语义都写"最强**邻国**"（`:77`、`DecisionEvents.cs:67`），
   但候选池的构建（`:106-113`）**只排除自己和已亡国，没有任何距离/接壤判定**。
   ⇒ 所谓"最强邻国"实际是"全世界最强的非本国"。【确证】
2. **没有任何"玩家"分支**：`PickTarget` 的入参只有 `(a, mode, forWar)`，函数体内没有 `NationKingdomId`
   也读不到。全仓 `NationKingdomId` 的 68 处引用里，**没有一处出现在"AI 选择目标"的路径上**
   （它们全部是"给玩家自己算/显示/豁免"用的：`LawEngine.cs:424` AI 不代改玩家国、
   `DecisionEvents.cs:533/545/627` 区分玩家事件、UI 各处）。【确证】
3. **所以"AI 打玩家"只可能是巧合**：当玩家是全世界 GDP 最高的国家，且某个 AI 抽中
   `declareWarTarget=-1` 的事件（`events.json` 中 8 处，如 `:1527/:1606/:6071/:6113/:6172`），
   且 AI 加权随机恰好选了宣战项，才会打到玩家。**概率与"玩家是否富"线性相关，与"玩家是谁"无关。**

#### (b) 事件决策：加权随机，不评估代价【确证】

`AiChoose`（`DecisionEvents.cs:706-727`）：
```
w = (事件选项的 styleWeights[AI 的国策风格] 或 1) + RulerEngine.OptionBias(性格)
按 w 加权随机取一项
```
`RulerEngine.OptionBias`（`Core/RulerEngine.cs:223-235`）只按"贪婪/诚实/知足"给 ±0.3~0.6 的微调。
**没有**：金库够不够（`CanAfford:731-739` 只给玩家用）、军力对比、邻国关系、当前是否在打仗以外的东西。

#### (c) 法典决策：AI 唯一"像样"的成长通道，且相当快【确证】

`LawAi.TickNation`（`Core/LawAi.cs:16-125`）每年对每个 AI 国：
- 逐条法律：`SuggestLawLevel`（按国情）→ 风格修正（`:135-170`）→ 性格修正（`RulerEngine.AdjustLaw`）
  → **执行概率 = `0.4 + 0.1×|Δ|`**（`:40`，即 40%~100%）→ 付不起钱就跳过（`:63-65`）
- 国策：每 2 年最多动 1 条，执行概率 0.3（`:78-97`）
- 风格每 2% 概率漂移（`:100-103`）
- 互斥组 5 年冷却（`:48-51`），玩家路径没有这个约束

⇒ AI 的法典**会在 2~3 年内收敛到它的目标档**，成长速度不慢；但它只有这一条成长通道（见 (d)）。

#### (d) AI 的经济是"被动收钱 + 自动买货"，没有决策【确证】

- AI 也有 W2 王国金库：`TreasuryEngine.Settle` 遍历所有王国（`Core/Treasury/TreasuryEngine.cs:42-47`），
  F5 进贡 / F4 工资 / F6 内帑全对 AI 生效。
- AI 也会被 `NationDebt` 发债（`AnnualEconomy.cs:161-168` → `NationDebt.RunYear` 遍历全王国）、
  也会被 `RoyalVenture` 自动收购首都特产（`AnnualEconomy.cs:195` → `RoyalVenture.RunYear:160-228` 遍历全王国）。
- **但 AI 从不花 W2 做任何"国家层面"的事**：不建建筑、不上政策、不做外交投资、不搞专营令
  （`NationMonopoly.Of(k)` 对 AI 恒为空 —— 只有玩家 UI 会 `Set`，见 `UI/CabinetWindow.EconomyLinePage.cs:145`）。

**⇒ 第一因（确证）**：AI 是一个"每年掷一次骰子的法典机 + 被动收钱的钱包"，
**没有任何模块知道"玩家"是一个需要被制衡的对手**。玩家的强不是因为它强，是因为**没有对手**。

### 1.3 数值是否已超模：`NationPowerEngine` 三档

#### 机制（`Core/NationPowerEngine.cs`）

```
档位 = clamp( 人均比档 + 军事法典档 + 战争金库档 , 0, 3 )
  人均比 = 本国人均 / 全球人均        ≥2.0→3档, ≥1.4→2档, ≥0.9→1档   (:71-77)
  军事法典 = floor(LawMods.Military / 0.2)                          (:79-80)
  战争金库 = W1 ≥ GDP×0.2 则 +1                                    (:82-86)
```
档位变化时给**本国全部文明成员**挂/摘特质（`:129-163`）。

#### 特质数值（注册处 `EconomyModMain.cs:175-177`，签名 `:248-250` 为 `(id, icon, happiness, damage, armor, rateBirth, …)`）

| 特质 | happiness | **damage** | **armor** | rate_birth |
|---|---|---|---|---|
| `nat_power_1` | 0 | **+25** | **+15** | 0 |
| `nat_power_2` | 0 | **+50** | **+30** | 0 |
| `nat_power_3` | 0 | **+90** | **+55** | 0 |

#### 与游戏基线的对比（量级依据）

- **人类（`human`）**：`damage = 15`（`ActorAssetLibrary.cs:3414` 的 `addGenome`），
  运行时再 `stats["damage"] += stats["warfare"] / 5f`（`Actor.cs:2015`），warfare=3 → **≈15.6**。
  armor 在该资产链上**未显式设置**（`$civ_advanced_unit$` 模板见 `:5995`，本文**查不到**它的 armor 最终值，
  实际还会叠加装备/种族特质；按同表其余人形单位 armor 常见 0~15）。
- 其它文明系人形单位（含 `diplomacy/warfare` 基因的）damage 集中在 **10~35**、armor **0~25**
  （`ActorAssetLibrary.cs:3986` 30/5、`:4026` 35/15、`:4239` 30/25、`:5757` 18/5 等）。

**⇒ 三档 = 把每个国民的伤害从 ≈15.6 抬到 ≈105.6（×6.8），护甲 +55（高于全表几乎所有单位）。**
而且是**给全国所有文明成员**（`:134-144` 遍历 `kingdom.units`），不是给军队。

#### 玩家多快拿到最高档

| 路径 | 条件 | 达成难度 |
|---|---|---|
| ① 认领一个"人均 ≥ 2×全球人均"的国 | `:74` | **当年即 3 档**（`Evaluate` 每年在 Nation 阶段跑一次，`:29-63`；档位一变就挂特质） |
| ② 人均比 1.4（2 档）+ 军事法典 ≥0.2（+1） | `:75`、`:79-80` | 1~2 年内（法典升档即时生效，`LawEngine.SetLawLevel`） |
| ③ 人均比 0.9（1 档）+ 军事 0.2（+1）+ 金库 ≥ GDP×20%（+1） | `:76, :80, :85` | 金库这条最慢：开局注资只有 GDP×0.5%，要 40 倍 |

⇒ **最省事的玩法是"认领全世界人均最高的那个国"，第一年就全国 ×6.8 伤害。**
`evidence/R3/r3-takeover-20261012.log:150` 显示全球人均在 12~31 之间波动，王国间人均差 2 倍在贫富差距 0.5 的世界里很可能存在【推断，需实机看 `[ClassicalEconomics] 富国强兵 … 人均比=` 日志行，该行在 `NationPowerEngine.cs:61-62` 已实现】。

#### 两个额外缺陷【确证】

1. **换国后旧国永久保留玩家专属特质**：`Evaluate` 只对当前 `kid` 计算档位（`:34, :49`）；
   换国时旧 kingdomId 仍留在 `_state` 里，而 `ClearAllTraits` 只在"未认领/王国消失"时调用（`:36-47`）。
   ⇒ 玩家换到 B 国后，A 国全体国民**永久带着 `nat_power_*`** —— 反而白送 AI 一支强化军。
2. **新生儿拿不到特质**：特质 `rate_inherit = 0`（`EconomyModMain.cs:264`），且只在**档位变化那一刻**
   遍历成员（`:52` 未变则 `return`）。⇒ 档位稳定后出生的国民没有加成，加成覆盖率随时间衰减。

### 1.4 玩家现在有没有"会输"的路径？—— 逐条查，结论是**没有**

| 威胁 | 代码里存在吗 | 对玩家实际效果 | 证据 |
|---|---|---|---|
| **叛乱/内战** | 存在：基尼 ≥ 阈值**持续 10 年** → 叛乱战争 | **可被完全免疫**：`Propaganda` 政策（20 金/年，tier0）让高基尼国直接 `continue`，永不累积 | `UnrestEngine.cs:91, 115, 608-655`；免疫点 `:96`；政策费 `NationEngine.cs:305` |
| 叛乱（被玩家关法则时） | 受**原版世界法则**约束：`world_law_rebellions` 关闭 ⇒ 模组不制造任何叛乱 | 玩家可在原版设置里一键关掉"叛乱"法则，从此没有内战 | `UnrestEngine.cs:412-419, 627-629` |
| **灭国** | 只有原版战争吞并；模组无防守/无抵抗机制 | 王国对象消失 → `RunAnnual` 里 `Unbind("toast_nation_unbind")` → **只弹一个 toast**，无结局、无结算、无损失 | `NationEngine.cs:574-580, 169-182` |
| **金库破产** | 政策扣不到钱 → 自动暂停（且不恢复效果） | **对玩家零惩罚**：没有破产状态、没有信用崩塌、没有债务追索 | `NationEngine.cs:650-657` |
| **W2 国债违约** | 存在（连续欠息 5 年 → 核销 50% + 民怨 +25） | 与玩家无关：W2 不是玩家的钱包，且违约只加"民怨"——而**民怨没有任何消费方**（`CabinetPressure.Intensity` 全仓零调用） | `NationDebt.cs:143-153, 277-320`；`CabinetPressure.cs:75-83` |
| **战败被掠夺** | 存在：掠夺败方**居民钱包**的 `WarPlunderRatio`（默认 0.20），其中 `WarWasteRatio`（默认 0.50）蒸发 | **玩家自己的 W1 不受影响**；被摧毁的只有"建设页"登记过的建筑（`_cityBuildings`） | `SocialCrisisEngine.cs:127-170`（扣的是 `a.money`，`:148-150`）；`NationEngine.OnKingdomPlundered:522-535` |
| **政权更替/革命** | 已删除。注释明确："除基尼过高 10 年这一条外，模组不再提供任何暴动/革命/政权更替方式" | 无 | `UnrestEngine.cs:131-132, 422-430` |

**⇒ 结论：【确证】玩家目前没有任何"会输"的路径。** 唯一能造成实质损失的是原版战争吞并，
而它既不产生"扮演层"的失败结算，也可以用"买和平"（军力不弱时免费，`NationDiplomacy.cs:285-288`）规避。

---

## 2. 机制方案（8 个提案）

> 每条按：**解决什么 / 玩家看到什么 / 代码落点 / 数值建议 / "会不会觉得被针对"风险**。
> 代码落点尽量复用现成管道，并标出"新增 AnnualPipeline 阶段"的代价：
> 新增阶段必须同时改 `AnnualStage` 枚举（`AnnualPipeline.cs:31-51`）、`RunStage`（`:194-272`）、
> 以及兼容模式跳过清单 `SkipInCompat`（`:153-169`）—— 注释 `:147-151` 说明 `tools/Test-CompatMode.ps1` 会逐条断言这份清单【确证】。

---

### P1 · AI 敌意与围堵（给对手一个"敌意度"）

**解决什么**：A1（AI 不针对玩家）。让"最强的那一国"必然成为众矢之的，这是所有大战略游戏的核心张力来源。

**玩家看到什么**
- 外交窗口每国多一行「敌意 ●●●○○（63/100）」与一句成因（"因你吞并了邻国"/"因你的关税"）。
- 敌意 ≥ 阈值时：**世界日志 + 横幅预警**（"列国对你戒心渐重"），不是突袭。
- 敌意满时：该国取消与你的经济协定、拒绝结盟、加入对你的联盟，或直接宣战。

**代码落点**
- 新文件 `Core/AiHostility.cs`（纯数据 + 年度评估，不动原版）。
- 状态存 `kingdom.data.custom_data_long[新建 SaveSchema 键]`（与 R5 同款容器，随档保存；须同时登记
  `SaveSchema.FixedKeys`，见 `SaveSchema.cs:129-153` 与 P3 报告附表指出的"漏登记"问题）。
- 年度评估挂 **`AnnualStage.Nation` 之后**（`AnnualPipeline.cs:240-247` 已有 Nation 阶段，可在其中追加一次调用，
  **优先这样做，避免新增阶段**）。宣战复用 `NationDiplomacy.StartWarBetween`（`:224`，已是 internal，事件层在用）。
- 目标选择不要用 `PickTarget`（它没有邻国概念，§1.2(a)），新写一个"按距离 + 国力"的评估：
  `Kingdom.capital.getTile()` 的坐标差在 `DecisionEvents.OtherKingdomName:796-806` 已有现成写法可照抄。

**数值建议（全部新增配置键，默认跟随难度）**
| 键 | 含义 | 建议值 |
|---|---|---|
| `ai_hostility_enabled` | 敌意系统总开关 | true |
| `ai_hostility_gain` | 每年基础增长 | `+8 × max(0, 你的GDP占比 − 0.25)` |
| `ai_hostility_relief` | 每年自然衰减 | −4 |
| `ai_hostility_war_threshold` | 宣战阈值 | 70 |
| `ai_hostility_max_actors` | 同时敌对的最多国数 | 2（防止"全世界打你"） |
| `ai_hostility_weak_window` | 趁虚而入倍率（你正打仗/民怨满时 ×2） | 2.0 |

**被针对感风险：高（这是本方案唯一的真风险）。**
缓解三条：① 只看"你的相对实力"，不看"你是玩家"（可解释）；② 敌意**必须可见且有预警**（数值 + 横幅 ≥3 年）；
③ 上限 2 国，且给出降敌意的手段（赔款/联姻/归还城市 —— 可复用 `GiveGift` 的好感通道 `NationDiplomacy.cs:346-363`）。

---

### P2 · 接通死掉的民怨通道（让"与民争利"真的会爆）

**解决什么**：A4 的第一半，接上 P3 已确证的空转机制（`CabinetPressure.Intensity()` 零调用），
让玩家自己的高税/专营/违约变成真实的政治风险。

**玩家看到什么**
- 内阁「经济线」页的民怨数字后面加一行：**「民怨 68 → 动荡门槛 0.84（原 0.90）」**，以及一个动荡进度条。
- 民怨过 50 时地图上本国出现原版 `rebellion` 特质标记（已有的 `UnrestTraitId` 通道），
  并在事件流里出现"市民怨声载道"。
- 民怨满 + 持续 → 叛乱（原版 rebellion 战争，`UnrestEngine.TriggerUnrest:603` 已有全套）。

**代码落点（这是全案最省的一处）**
- `UnrestEngine.EffectiveGiniThreshold`（`:551-595`）**已经**是"门槛下移"的唯一入口，
  现在只吃"控制力"（`cfg.ControlUnrestFactor`）。**加一个同构的项即可**：
  ```csharp
  // 建议位置：:586 之后，与控制力共用同一个 ×(1−factor) 结构
  float pressureFactor = UnrestConfig.Instance.PressureUnrestFactor;  // 新增键
  effective *= (1f - pressureFactor * (CabinetPressure.Get(kingdom) / (float)cfg.PressureFull));
  ```
- 同时**堵住万能免死金牌**：`UnrestEngine.cs:96` 的 `if (NationEngine.PropagandaActive(kid)) continue;`
  建议改为"民怨 ≥ `pressure_full × 0.7` 时宣传失效"——否则玩家 20 金/年就买断所有内战。
- 民怨的**来源**已经有三个（违约 `NationDebt.cs:307`、专营 `NationalMarket.cs:426`、皇店 `RoyalVenture.cs:220`），
  P3 的提案会再加"政策代价"（见 P3），不需要新建数据。

**数值建议**
| 键 | 建议 |
|---|---|
| `pressure_unrest_factor` | 0.25（民怨满值时门槛下移 25%：0.90 → 0.675） |
| `pressure_decay` | 保持 2/年（`UnrestConfig.cs:405`），但**专营民怨改为"每城每年"**（与文档一致，见 P3 报告 §4.2 的实现/文档不一致） |
| `pressure_propaganda_block` | 70（民怨 ≥70 时宣传不再压制积累） |

**被针对感风险：低**（后果来自玩家自己的选择），但要注意：**必须同时给降民怨的手段**，
否则等于给了一个无法解除的倒计时。建议：庆典（`TryFestival:398`）清民怨 30、减税政策每年 −5、济贫 −3。

---

### P3 · 决策代价：政策/法典不是"有钱就上"

**解决什么**：A3。现在玩家可以随时切换政策与法典，唯一代价是钱，而钱又是可再生资源。
让每一次改革都有**政治成本**（既得利益反弹），把"政策槽 3 个"变成真正的取舍。

**玩家看到什么**
- 启用/升档政策时弹一行结果：**「加税充实 已施行 · 民怨 +10（士绅不满）」**。
- 法典升到 3~4 档时进事件流："贵族联名反对"；若民怨已经很高，附带一次性负面事件。
- 民怨高时，**政策年费上浮**（"行政效率下降"）：`fee × (1 + pressure/pressure_full × 0.5)`。

**代码落点**
- `NationEngine.EnablePolicy`（`:224-257`）成功分支末尾 `CabinetPressure.Add(...)`。
- `LawEngine.SetLawLevel`（`:251-298`）/`SetPolicyLevel`（`:301-331`）升档成功处同样加压力。
- 年费上浮：`NationEngine.RunAnnual:650` 的 `fee` 计算处乘一个压力系数（只改一行）。
- ⚠ 注意 P3 已确证的坑：`TryPay` 失败时的"暂停"逻辑不会恢复效果（`NationEngine.cs:650-657`），
  加压力前请先修它，否则玩家会被"付了钱还没效果还涨民怨"三重恶心到。

**数值建议**
| 动作 | 民怨增量 |
|---|---|
| 税减 / 加税 | +6 / +10（加税得罪士绅更多） |
| 专卖 / 铸币 | +8 / +4 |
| 济贫 / 宣传 | +0 / −3 |
| 法典军事档 +1 档 | +5 |
| 法典/国策互斥切换 | +12 |
| 年费上浮系数 | `1 + 0.5 × pressure/pressure_full`（满民怨时 +50%） |

**被针对感风险：低**（成本可见、可预期），前提是**在按钮旁就把代价写出来**，不要事后偷袭。

---

### P4 · 情报失真（玩家不再全知）

**解决什么**：A1 的信息侧。现在玩家能读到所有 AI 的精确 GDP/人均/基尼（`EconomyEngine.KingdomStats` 全局字典），
决策等于开图。

**玩家看到什么**
- 别国面板的数字变成区间/带误差标记：**「约 8,400（±20%）」**，字段旁标注"（估计）"。
- 误差随情报投入下降：签过经济协定 / 有联盟 / 打过仗 → 误差更小。
- 自己的数字始终精确（可解释："这是你自己的账"）。
- 偶尔出现**误导性情报**（低概率）：显示的数字偏离更大，事件流里给"密探回报与实情有出入"。

**代码落点**
- **纯显示层**：新 `Core/IntelEngine.cs` 只做"取真值 → 加噪声/取整 → 返回值"，不改任何数据。
  调用点集中在 UI：`CabinetWindow.Chart.cs:19`、`FlowTrendWindow.cs:320`、`CityPanelKit.cs:693`、
  `EventNewspaper.cs:527`、`NationPickWindow.cs:106`（认领前也会看到别国数据，这里最该模糊）。
- 噪声必须**按"国 × 年"确定性**（同一国同一年看到同一个数），否则每次刷新数字乱跳会被当 bug。
  随机源用 `(kingdomId × 31 + year × 17) % 表` 这类整数哈希，**不要用 `UnityEngine.Random`**。

**数值建议**
| 键 | 建议 |
|---|---|
| `intel_noise_base` | 0.20（±20%） |
| `intel_noise_min` | 0.05（关系最好时） |
| `intel_noise_pact_relief` | −0.08 / 有经济协定 |
| `intel_noise_ally_relief` | −0.10 / 有联盟 |
| `intel_misinfo_chance` | 0.08（当年该国的误差翻倍） |

**被针对感风险：中**——容易被当成数值 bug。**必须**在 UI 上显式标注"估计值"并给一句解释，
且**玩家的自国数据永远精确**。

---

### P5 · 对手成长：AI 也有经济与军备

**解决什么**：A1 的经济侧。AI 现在只有"法典演进"一条成长线（§1.2(c-d)），W2 只会躺着收钱。

**玩家看到什么**
- 世界日志里出现 AI 的动静：「**奥尔良** 兴修市集（经济 +2）」「**卡尔马** 扩军：常备军提至 2 档」。
- 别国的"国力条"逐年可见地增长（P4 的估计值也在涨）。
- 3~5 个强国会形成明确的**第一梯队**，地图上出现"两强对峙"。

**代码落点**
- 新 `Core/AiEconomy.cs`，在 `AnnualStage.Nation` 之内追加调用（同 P1，不新增阶段）。
- **复用玩家逻辑但按王国参数化**：`NationEngine.TryBuild`、`EnablePolicy` 现在都硬绑 `_nationKingdomId`
  （`:468-471`、`:227`），需要抽一层"带 kingdomId 的内部实现"。这是本方案的主要改动量。
- AI 的**钱从哪来**：W2（已有，`TreasuryEngine.Settle` 对 AI 生效）。花法：把 W2 年终余额的固定比例
  转成"政策包"（相当于玩家政策表）与建筑。
- 军备：直接给 AI 挂**同样的** `MarkPowerEngine` 档位？—— 不建议照抄玩家三档（见 §1.3 量级），
  建议给 AI 一个**低配版**（见下）。

**数值建议**
| 键 | 建议 |
|---|---|
| `ai_budget_share` | 0.30（W2 年终余额的 30% 用于成长） |
| `ai_policy_max` | 2（AI 最多同时 2 个"政策"，玩家 3 个） |
| `ai_build_cooldown` | 15 年/城（比玩家 10 年更慢） |
| `ai_power_trait_bonus` | +10 dmg / +5 armor（玩家的 `nat_power_1` 是 +25/+15，即 AI 只有玩家最低档的 40%） |

**被针对感风险：低**（这是"世界在动"，不是"针对你"），但**性能**是硬约束：
AI 建筑放置要按城市数摊到不同年份，别在一年里全放。

---

### P6 · 胜负条件：扮演必须有明确的"输"

**解决什么**：A4 的根。没有输，博弈就不成立——玩家可以无限试错。

**玩家看到什么**
- 财税页/内阁页顶部出现**「国运」**一块：政权稳定度（= 1 − 民怨/满值 − 战败次数惩罚），以及三个失败条件的进度。
- 失败时：全屏结局横幅 + 史书事件流 + 一句"你被废黜/你的国家灭亡"，然后**解锁"流亡重来"**（可选重认一国）。

**三个失败条件（建议全上，任一命中即结束本局扮演）**

| 条件 | 判定 | 代码落点 |
|---|---|---|
| **① 被推翻** | 民怨 ≥ `pressure_full` 且已触发叛乱，且叛乱持续 ≥ 3 年（`UnrestEngine.GetState` 已返回"叛乱年数"，`:387-392`） | `UnrestEngine` 已有全部数据；结局逻辑挂 `AnnualStage.Nation` |
| **② 亡国** | `GameHelpers.FindKingdom(_nationKingdomId) == null`（**现有这条只是解绑**，`:576-579`） | `NationEngine.RunAnnual` 那一行改为"先判定结局再解绑" |
| **③ 破产** | W1 连续 N 年 < 0 或政策暂停数 ≥ `PolicySlots` 且民怨 ≥ 60 | `NationEngine.RunAnnual` 末尾计数 |

**数值建议**：`defeat_unrest_rebel_years = 3`；`defeat_bankrupt_years = 5`；`defeat_pressure_with_suspend = 60`。

**被针对感风险：中**——"被强行结束"会让一部分玩家炸。
缓解：① 失败前**至少 3 年预警**（民怨满的第一年就横幅警告）；② 提供"流亡"选项，不删档；
③ 难度为「宽松」时默认关闭本方案（见 §3）。

**⚠ 硬约束【确证】**：`TriggerUnrest` 受**原版世界法则**门控（`UnrestEngine.cs:412-419, 627-629`）。
玩家关掉"叛乱"法则 ⇒ 条件①永远不可能成立。**必须在设置页说明**，否则这是一个"静默失效的胜负条件"。

---

### P7 · 趁虚而入：AI 在你最弱的时候动手

**解决什么**：A1 的时机侧。现在 AI 出手与"你状态如何"完全无关。

**玩家看到什么**
- 你在打仗 / 民怨高 / 金库空 / 刚被掠夺时，收到**最后通牒**事件：
  「**凯尔** 要求你缴纳 400 金（GDP 2%）的"保护费"，否则开战」，两个选项（交 / 拒绝）。
- 拒绝后 1~3 年内该国宣战（不是立即，给准备时间）。
- 你打输后，对方索要赔款或割城（可由 P1 的敌意通道降低敌意）。

**代码落点**
- 新增事件模板（`events.json`）+ 复用 `DecisionEvents` 现有管道（`SpawnFor` / `Execute`，
  `Core/DecisionEvents.cs:700-702`）；**这是纯数据 + 少量条件字段**的改动，最省。
- 触发条件可以挂在 `ConditionsOk`（`:463-494`）：那里已经有 `minPop/atWar/treasuryRatioMin/giniMin` 等字段，
  只需加一个"玩家虚弱度"字段（`playerWeaknessMin`），并在 `DecisionEvents.Effects` 加一个"索贡"效果。
- 宣战复用 `NationDiplomacy.StartWarBetween`（`:224`）。

**数值建议**：索贡额 = `max(200, 玩家GDP × 0.02)`；拒绝后宣战延迟 1~3 年；
触发条件 = 玩家 W1 < GDP×1% **或** 民怨 ≥ 50 **或** 正在与第三国交战。

**被针对感风险：中高**，但这正是"博弈"的来源。
缓解：通牒内容必须**解释成因**（"你国库空虚，列国蠢蠢欲动"），并给出"花钱消灾"的现实出路。

---

### P8 · 胜利线：给主角一个可宣告的终局（可选）

**解决什么**：有输就要有赢，否则玩家没有"博弈结束"的满足感。

**玩家看到什么**：内阁页「国运」显示三条霸权进度：经济霸权（GDP 占比 ≥40%）、
军事霸权（对前 3 强国胜率）、政治霸权（联盟/协定覆盖 ≥ 半数国家）。任一达成 → 结局横幅"你的时代开始了"。

**代码落点**：与 P6 同一个 `Core/NationVerdict.cs`，只是判定条件不同；数据全在
`EconomyEngine.KingdomStats` + `NationDiplomacy._pacts`（`:18`）+ `World.world.wars`。

**数值建议**：`victory_gdp_share = 0.40`、`victory_ally_share = 0.50`、要求持续 5 年（防瞬时达标）。

**被针对感风险：无**。优先级最低，建议放到第 3 批。

---

## 3. 难度预设重做：从"只调数值"到"调行为"

### 3.1 现状（【确证】只调数值）

`Services/ConfigCallbacks.cs:154-185` 的 `ApplyDifficultyPreset` 覆盖 **12 个纯数值键**：

| 键 | 宽松(0) | 标准(1) | 严苛(2) | 行 |
|---|---|---|---|---|
| `GiniThreshold` | 0.95 | 0.90 | 0.85 | `:161/177/169` |
| `MinUnrestStartYear` | 12 | 8 | 5 | 同上 |
| `WealthTaxRatio` | 0.20 | 0.30 | 0.40 | 同上 |
| `NationDebtRate` / `DefaultYears` | 0.04 / 6 | 0.06 / 5 | 0.09 / 3 | 同上 |
| `MonopolyRate` | 0.10 | 0.15 | 0.20 | 同上 |
| `PressureDecay` | 4 | 2 | 1 | 同上 |
| `EnforceMin` | 0.45 | 0.35 | 0.25 | 同上 |
| `PolicyAttemptChance` | 0.22 | 0.15 | 0.10 | 同上 |
| `WarPlunderRatio` | 0.15 | 0.20 | 0.30 | 同上 |
| `RecessionShrinkPerYear` | 0.002 | 0.005 | 0.010 | 同上 |
| `DepressionShrinkPerYear` | 0.010 | 0.020 | 0.035 | 同上 |
| `DifficultyPreset` 字段本体 | `Models/UnrestConfig.cs:74` | | | |

⇒ **难度对"AI 是否针对你"零影响**，全部是"世界更穷/民怨更久/税更重"这类环境参数。

### 3.2 建议：加一条"AI 行为轴"（4 个新键）

| 新键 | 宽松 | 标准 | 严苛 | 作用 |
|---|---|---|---|---|
| `AiHostilityEnabled` | false | true | true | P1 敌意系统开关 |
| `AiHostilityGainMult` | — | 1.0 | 1.5 | 敌意增长倍率（严苛更快结盟围堵） |
| `AiExploitWeakness` | false | true | true | P7 趁虚而入（最后通牒） |
| `IntelNoiseBase` | 0.0 | 0.15 | 0.30 | P4 情报误差（宽松=全知，严苛=信息战） |
| `PlayerCanLose` | false | true | true | P6 胜负条件开关 |
| `PressureUnrestFactor` | 0.0 | 0.25 | 0.40 | P2 民怨→动荡强度 |

**三档的玩法含义**

- **宽松（0）= 沙盒**：AI 不针对你、情报精确、不会输。今天的行为，只是数值更松 → **向后兼容现有体验**。
- **标准（1）= 博弈**：最强的你开始被围堵；民怨会爆；有输。**这是推荐的默认档。**
- **严苛（2）= 对抗**：结盟围堵 + 信息误差 + 更快的敌意 + 更暴烈的民怨，且 AI 成长更快（P5 的 `ai_budget_share` 提到 0.45）。

**落点**：直接在两处 `ApplyDifficultyPreset` 的 `switch` 里加 6 行赋值（`ConfigCallbacks.cs:160-183`），
并把新键加进 `Services/ConfigCallbacks.cs:72` 附近的"难度组"清单（该文件已有一套"难度成组可调"的机制）。

**⚠ 一个已知陷阱【确证】**：侧栏改的键只活在内存里，会被 `SyncFromModConfig()` 覆盖 ⇒
文件里已有 `_sessionOverrides` 机制（`ConfigCallbacks.cs:201-209` 注释）。新增的行为键如果允许侧栏实时切换，
**必须**一起进这个集合，否则又是"假开关"。

---

## 4. 落地顺序（3 批）

### 第 1 批 ——"让玩家的行为产生后果"（改动量小 / 收益最大 / 无依赖）

1. **P2 民怨接通**（改 `UnrestEngine.EffectiveGiniThreshold` 一处 + 宣传免疫阈值）：1 个文件、~15 行。
2. **P2 配套降民怨手段**（庆典 −30、减税 −5/年、济贫 −3）：3 处一行调用。
3. **P3 决策代价**（政策/法典加压力 + 年费上浮）：2 个文件、~6 处。
4. **顺手修 P3 报告的 `650-657` 暂停不恢复**（否则民怨机制会被"付钱没效果"污染）。
5. **修 A2 的两处泄漏**（换国后旧国留着 `nat_power_*`；新生儿拿不到特质）。
6. **P4 情报噪声（仅显示层）**：1 个新文件 + 5 个 UI 调用点。

**体验变化**：世界仍然"不打你"，但**你自己**开始制造敌人 —— 收重税、下专营令、违约，
就会看到民怨上涨、动荡进度条推进、最终叛乱。玩家第一次需要**权衡**而不是**堆钱**。
数量级：约 3~5 个文件、200 行以内，无新存档键（除一个配置键组）。

### 第 2 批 ——"世界会回应你"（改动量中 / 依赖第 1 批的敌意与民怨数据）

1. **P1 敌意系统**（新 `Core/AiHostility.cs` + 新存档键 + 外交 UI 一行）：新键须登记 `SaveSchema.FixedKeys`。
2. **P7 趁虚而入**（`events.json` 新模板 + `ConditionsOk` 一个字段 + 一个"索贡"效果）。
3. **P5 对手成长**（把 `TryBuild`/`EnablePolicy` 抽成"带 kingdomId"的版本 + 新 `Core/AiEconomy.cs`）。
4. **P8 难度行为轴**（把第 1、2 批的开关接进 `ApplyDifficultyPreset`）。

**体验变化**：出现了**明确的对手**——某两三个强国会因为你的强大而结盟、会在你虚弱时索贡、
会逐年变强。玩家开始需要"外交"（花钱买好感、拆联盟）而不只是"经济"。

### 第 3 批 ——"一局有结局"（改动量大 / 依赖前两批）

1. **P6 胜负条件**（`Core/NationVerdict.cs` + 结局 UI + 流亡重来）。
2. **P8 胜利线**（同文件，判定条件不同）。
3. 收尾：把"叛乱世界法则被关 ⇒ 条件①静默失效"写进设置页说明（P6 的硬约束）。

**体验变化**：从"无限沙盒"变成"一局能结束的故事"。
玩家会为了**避免**被推翻而主动降税/发钱/庆典——这才是"扮演国家领导人"的核心循环。

---

## 附：本文用到的判据清单（便于复核）

| 结论 | 判据 |
|---|---|
| AI 从不针对玩家 | 全仓 `NationKingdomId` 68 处引用无一处位于目标选择路径；`PickTarget` 入参不含玩家概念（`NationDiplomacy.cs:81`） |
| "最强邻国"其实没有邻国概念 | 候选池只排除自己/亡国（`NationDiplomacy.cs:106-113`），无距离判定 |
| AI 事件决策 = 加权随机 | `DecisionEvents.AiChoose:706-727`，无 affordance/军力/关系评估 |
| AI 事件的钱不生效 | `DecisionEvents.Effects.cs:24` 的 `playerInvolved` 对 AI 恒 false，`:40-78` 三段全在其下 |
| 玩家专属战力三档 +25/50/90 伤害、+15/30/55 护甲 | `EconomyModMain.cs:175-177`（签名 `:248-250` 第三/四/五参 = happiness/damage/armor） |
| 人类基线伤害 15 | `ActorAssetLibrary.cs:3414`；warfare/5 加成 `Actor.cs:2015` |
| 最高档"当年可得" | `NationPowerEngine.cs:71-77`（人均比 ≥2 → 3 档）+ `AnnualPipeline.cs:246` 每年评估 |
| 换国后旧国保留特质 | `NationPowerEngine.cs:34/49-52`（只算当前 kid）vs `:114-127`（`ClearAllTraits` 仅在无国时调） |
| 新生儿无特质 | `EconomyModMain.cs:264`（`rate_inherit = 0`）+ `NationPowerEngine.cs:52`（档位不变即 return） |
| 宣传可完全免疫内战 | 政策 `NationEngine.cs:305`；免疫点 `UnrestEngine.cs:96` |
| 叛乱受原版世界法则门控 | `UnrestEngine.cs:412-419, 627-629` |
| 亡国只是解绑 | `NationEngine.cs:574-580` + `:169-182`（唯一两个调用方：`:578` 与 `CabinetWindow.Pages.cs:351`） |
| 战败掠夺不碰 W1 | `SocialCrisisEngine.cs:148-150` 扣 `a.money`；`NationEngine.OnKingdomPlundered:522-535` 只删 `_cityBuildings` |
| 民怨零消费 | `CabinetPressure.Intensity`（`:75-83`）全仓无调用（P3 报告已确证，本报告 §1.4 复用） |
| 难度预设只调 12 个数值 | `ConfigCallbacks.cs:154-185` |
| 新增年度阶段需同步 compat 清单 | `AnnualPipeline.cs:147-169` + `:194-272` |

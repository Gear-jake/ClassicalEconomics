# 方案 B′-最终：仅「有外交大修、无帝盒」场景

> **口径（用户 2026-10-24 定稿）**
> ① 帝盒与外交大修**互相冲突**，不同时考虑 ⇒ **只做「有外交大修、无帝盒」这一种场景**；帝盒场景（`CompatMode.Active`）**保持现状一行不动**。
> ② 「权能是权能，功能是功能」⇒ 我方 2 个神力保留。
> ③ 「我们的外交面板内的东西不要动」⇒ 内阁外交页 5 个动作全部保留，不灰化、不转调。
> ④ 「法典按照外交大修的法律显示可调节的东西」⇒ 法典页整页换成它的 12 条政策，可调。
> ⑤ 「直接让渡给外交大修」⇒ **税链城主分支让给它**（它 `payTributeToKing` 唯一的挂点就在这条分支）。
>
> 状态：**方案定稿，未实施**。所有「外交大修会怎样」的判断来自源码阅读，**未跑游戏**。
> 依据：`docs/分析-外交大修-功能总图与冲突对账.md`（含 A/B/C/D 四份 129 条功能分册）。

---

## 0. 场景矩阵（只有三种，互斥）

| 场景 | 判定 | 我的行为 |
|---|---|---|
| **S0 只有我们** | `!Active && !DujActive` | **完全现状**，一行不改 |
| **S1 有帝盒** | `Active`（`EcDetected`） | **完全现状**（已实现的 101 门禁那一套），一行不改 |
| **S2 有外交大修** | `DujActive`（`DujDetected`），且 `!Active` | **本方案的全部改动** |

**冲突兜底**：若 `EcDetected && DujDetected` 同时为真 ⇒ **帝盒优先**（`Active` 为真、`DujActive` 强制 false），日志与设置窗写一行「检测到帝盒与外交大修同时存在：两者互不兼容，已按帝盒口径处理」。理由：帝盒是实测并长跑验证过的基座（`EcVerifiedVersion = 0.4.7Beta2`），外交大修是新的、未验证。

---

## 0.1 实机证据（2026-10-24 21:11，实测，非推断）

### (1) 现在的真实状态就是 S2，只是我们看不见

`Player.log`：
```
016: Load Resources From Mod 古典经济学        = 0.0344
017: Load Resources From Mod 外交大修 Diplomacy Overhaul = 0.0324
...
[NML]: [古典经济学]: OnLoad
[ClassicalEconomics] 兼容模式：关闭（… 未检测到帝盒/外交大修/近代战争 …）
[NML]: [古典经济学]: Loaded
[NML]: [外交大修 Diplomacy Overhaul]: OnLoad
[NML]: [外交大修 Diplomacy Overhaul]: 外交大修 loaded
```
`Mods\古典经济学\compat_probe.txt`（同一局）：
```
2026-10-24 21:11:28 兼容模式：关闭（模式=自动；未检测到帝盒/外交大修/近代战争）｜…｜程序集=190 帝盒程序集=0 …
```

⇒ **NML 从创意工坊目录加载了外交大修**（用户已指出，`Mods\` 里不需要副本），而我们的 `Probe()` 只扫 `Mods\` 与 `StreamingAssets\mods`，**扫不到工坊目录** ⇒ 我们一直以为自己是 S0，实际是 **S2**。

⇒ 顺带解释了一件事：**我们 `PatchTaxFlow` 的城主分支正在把外交大修的国库饿死**，这局已经持续发生了。而 `getTaxRateTribute` 被它的政策接管、`new_conquest` 忠诚加成被它改成 0、禁军/军械/议会全套 AI 一直在跑 —— 只是我们没意识到。

### (2) 帝盒确实是禁用状态（用户已指出）

`Mods\EMPIRECRAFT(帝国盒子)\` 只有 `mod.json.close`；日志有 `[NML]: No mod.json file for folder … EMPIRECRAFT(帝国盒子)`。
⇒ `EcDetected` 应为 false，S1 分支这次不会触发。

### (3) 关键教训：**不能以 DLL 文件存在为启用判据**

`StreamingAssets\mods\NML\CompiledMods\` 里同时存在：
- `LAPIS0X0_DIPLOMACY_OVERHAUL.dll`（448,000 B）= 外交大修，**加载中**
- `长明火_CHM_EMPIRECRAFT_帝国盒子_.dll`（5,414,912 B）= 帝盒，**已禁用但 DLL 仍留盘**
- `JAKE_古典经济学.dll`（611,840 B）= 我们

⇒ 判"谁在跑"只能用 **`AppDomain.CurrentDomain.GetAssemblies()`**（运行时真加载的才在里面），**绝不能用文件是否存在**。

### (4) 时序已确定，检测可以立刻生效

"Load Resources"（程序集加载）**早于**任何 `OnLoad`，且我们在 016、外交大修在 017 ⇒ 我们 `OnModLoad` 时它的程序集已在 AppDomain 里。仍保留 2 秒重试节流作为容错。

---

## 1. 阶段 0（P0 缺陷：必须先修，否则 S2 会把我们经济关掉）

### 1.1 问题（已核实）

`Core/Compat/CompatMode.cs:199` 只产出一个布尔：`_detected = hits.Count > 0`，而签名表（`:50-55`）里有帝盒 / 外交大修 / 近代战争三家；
`Active`（`:90-99`）在自动模式下直接等于 `Detected`。

⇒ **S2 场景下 `Active` 为 true** ⇒ 全仓 **34 个文件约 60 处**闸门打开，含
`Core/AnnualPipeline.cs:189` → 停掉 8 个年度阶段（`:153-172`：`WealthTax, Spending, Disaster, Banking, Bank, CycleModulator, Population, EconRework`）。

而外交大修**没有接管这些**（它无税制重算/消费/灾害/银行/人口/市场/阶层）。
⇒ **装了外交大修 = 我们把自己整套经济关掉，然后没人接手。** 正是「不要因为兼容把我们本来的功能弄坏」。

### 1.2 改动 `Core/Compat/CompatMode.cs`

| 位置 | 改法 |
|---|---|
| `Signature`（`:40-44`） | 加 `internal string Key;`（`"ec"` / `"duj"` / `"emw"`） |
| `Known`（`:50-55`） | 三条签名各补 `Key` |
| `Probe()`（`:148-209`） | `hits` 改为 `bool[] _hit = new bool[Known.Length]`；保留 `List<string>` 只用于拼 `Evidence` |
| 新增字段 | `_ecHit` / `_dujHit` / `_emwHit`；`_dujVersion` |
| 新增属性 | `EcDetected` / `DujDetected` / `EmwDetected` / `DujVersion` |
| `Detected`（`:81-84`） | 语义不变（任一命中），XML 注释标死 **「不得用于闸门」** |
| **`Active`（`:90-99`）** | **只认帝盒**：`ForceOn→true`；`ForceOff→false`；`Auto→EcDetected` |
| 新增 `DujActive` | `ForceOn→true`；`ForceOff→false`；`Auto→ DujDetected && !EcDetected`（**冲突时帝盒优先**） |
| 新增 `DujAssemblyPresent()` | `GetAssemblies()` 找 `DiplomacyOverhaul.Core` / `DiplomacyOverhaul.Treasury`；**禁止** `Type.GetType`（`Test-CompatYield.ps1:83` 已锁）；会话缓存 + 2 秒重试节流 |
| 新增 `EcAssemblyPresent()` | 同上，找帝盒类型（`CompatMetrics` 已有解析逻辑，抽出来复用） |
| **`EcDetected` / `DujDetected` 的判据** | **文件命中 OR 程序集命中**。程序集是**主判据**（工坊目录名是数字 ID；帝盒禁用后 DLL 仍留盘，见 §0.1(3)）；文件是补充（证明"用户启用"这一维度） |
| `Roots()`（`:211-227`） | **必须加第三个根：Steam 创意工坊** `<steamapps>\workshop\content\1206560`（WorldBox appid = 1206560）。推导：`Application.dataPath` = `<game>\worldbox_Data` → `<game>` → `..\..` = `steamapps` → `workshop\content\1206560`。三个根各自 `try`，任一缺失就跳过 |
| `BuildLine()`（`:249-263`） | 加 `｜外交大修=已启用(<版本>)/未检测到`；冲突时追加警告 |

`Services/UiPrefs.cs`：加 `public int DujMode { get; set; }`（0 自动 / 1 强制开 / 2 强制关）。侧车 `ui_prefs.json`，**不占 NML ≤10 配额**。

### 1.3 验收
- S2 日志必须是 `兼容模式：关闭（…未检测到帝盒…）｜外交大修=已启用(0.10.1)`；
- 年度管线**不得**出现任何 `兼容跳过` 行；
- `compat_probe.txt` 同步。

---

## 2. 阶段 1：税链让渡（用户已定「直接让渡」）

### 2.1 只让「城主分支」，不动市民分支（关键取舍）

我方 `Core/Patches/PatchTaxFlow.cs:81-144` 的 `Prefix` 有四个分支：

| 分支 | 我方现在 | 原版 | 处理 |
|---|---|---|---|
| 国王（`:91-96`） | `takeAllOwnLoot()` | 同样 `takeAllOwnLoot()` | **不动**（等价） |
| 无城主（`:98-103`） | `takeAllOwnLoot()` | 同样 | **不动** |
| **城主（`:105-110`）** | `takeAllOwnLoot()` + `return false` ⇒ **loot 蒸发** | 调 `payTributeToKing` | **S2 时 `return true` 放行** |
| 市民（`:112-142`） | 税 → `CityTreasury.Deposit` + `FlowKind.Tax` | 调 `payTaxToLeader` | **不动**（我们城库的主要税收来源，动了会饿死 F5/银行/账本） |

**改动就一行**，插在 `:105` 的 `if (pActor.isCityLeader())` 之前：

```csharp
// 【S2 场景】外交大修在场：城主上缴交回原版链，由它的 Patch_PayTribute 接管
//   （它只挂 payTributeToKing —— 正好就是这一条分支；市民分支仍归我们，城库税收不断）
if (CompatMode.DujActive) return true;
```

### 2.2 为什么这是「增强」而不是「减少」

| 维度 | 说明 |
|---|---|
| 打仗有钱赚也赔得痛 | 赔款抽败方国库 **+ 每座城 gold 的 20%** → 胜方国库；我方现在的赎金只是 `min(5000,(敌−我)×5)` |
| 穷兵黩武会自食 | 国库发不出饷 → 伤害每年 −10%（上限 −25%）→ 每年解甲 1/4 → 打不动 |
| **政策第一次有真实后果** | `vd_pol_tax` 直接改 `getTaxRateTribute` 的返回值 = **25/50/75%**；而我方 F5 进贡**读的就是这个方法**（`Core/Treasury/TreasuryEngine.cs:60`）⇒ **玩家在法典页调税收体制，我方 F5 的上缴率同步变化** —— 法典页从摆设变成有反馈 |
| 附庸关系有经济意义 | 贡赋 0/25/50/75%，宗主盘剥狠 → 好感掉 → 削藩风险 |
| 顺手治我们「硬币过多」 | 军械进口溢价 + 装备价值/10 + 修理费都是 `takeResource` **销毁**金币；我方 `SpendingEngine` 是纯转移不销毁 |

### 2.3 必须知道的对冲项（本次不改代码，只观测）

让渡后 **城主 loot 从「蒸发」变成「铸币」**（它的 `PayTribute` 把 loot 分成：国王 20% ＋ 国库 80% ＋ 税后余额一半进城市 gold、一半归城主）。
⇒ 净增货币。**先不改参数**（没有数据就是瞎调），改为**可观测**：
- 在 `Core/AnnualPipeline` 的年度收尾日志里加一行「税链来源 = 外交大修／我方」，让实机日志能看出切换；
- 实机跑一局后对比 `MoneyFlow`（已有 512 条环形缓冲）的流入/流出，再决定是否调 `LeaderCut` / 财富税起征。

---

## 3. 阶段 2：法典页换成外交大修的法律（主工程）

### 3.1 写入通道（已核实是它自己给玩家的官方路径）

`UI/ParliamentWindow.cs:638` 的「锁定并立即生效」：
```csharp
Parliament.Enact(kingdom, new Bill { policy = pPolicy, option = pOptionIndex, player = true });
```
`:762` 的「强行通过」也是同一个 `Parliament.Enact`。
⇒ 我们用 `Enact(Kingdom, Bill{policy, option, player=true})`，**不是**裸改 `kingdom.data.set("vd_pol_…")`。

### 3.2 12 条政策（`Policies.cs:86-120`，源码注释原样）

| 页签 | id | 档数 | 档位名 |
|---|---|---|---|
| 内政 | `vd_pol_form` 政体 | 2 | 君主制 / 共和国 |
| 内政 | `vd_pol_office` 选官 | 3 | 世袭 / 宗室优先 / 唯才是举 |
| 内政 | `vd_pol_territory` 领地 | 3 | 分封制 / 有限分封 / 中央直辖 |
| 内政 | `vd_pol_tax` 税收体制 | 3 | 包税制 / 分成制 / 国库集中制 |
| 内政 | `vd_pol_customs` 教化 | 3 | 因俗而治 / 顺其自然 / 同文同教 |
| 军事 | `vd_pol_army` 兵制 | 4 | 贵族私兵 / 有限义务 / 均衡动员 / 中央军团 |
| 军事 | `vd_pol_navy` 海军 | 3 | 陆权优先 / 海陆并重 / 海权优先 |
| 军事 | `vd_pol_arms` 军械 | 4 | 自备军械 / 补缺换损 / 按例拨款 / 优先军备 |
| 外交 | `vd_pol_war` 外交路线 | 3 | 和平主义 / 均势政策 / 扩张主义 |
| 外交 | `vd_pol_vassals` 附庸政策 | 3 | 自治特许 / 封臣契约 / 强制同化 |
| 外交 | `vd_pol_overlord` 对宗主方针 | 3 | 争取自治 / 履行契约 / 忠诚臣属 |
| 外交 | `vd_pol_vassal_tax` 附庸贡赋 | 4 | 休养生息 / 按例纳贡 / 加重贡赋 / 竭泽而渔 |

约束：军事 3 条只在 `Sys.Military` 开时有效；除政体外全部受 `Sys.Parliament`；议会关掉时 `Policy.Get` 返回中位档 `Default = 1`。
`vd_pol_territory` 的 `shown = k => !Vassals.IsVassal(k)`；`vd_pol_form` 的 `proposable = k => !Integration.IsProvince(k)` ⇒ **必须走 `shown`/`CanPropose`，不要自己判**。

### 3.3 页面（`UI/CabinetWindow.Pages.cs:18 BuildLawPage`，S2 分支）

```
──── 外交大修 · 政务（国名）────────────────
议会：启用 / 未启用（未启用时政策按中位档生效）
执政家族：<Parliament.RulingClan> ｜ 议席：<TotalSeats(Clans)>
──────────────────────────────
【内政】
 政体      君主制 ◄●○► 共和国            [锁]
 选官      世袭 · 宗室优先 · 唯才是举      [锁]
 领地      分封制 · 有限分封 · 中央直辖    [锁]   ← 附庸国不显示
 税收体制  包税制 · 分成制 · 国库集中制    [锁]
 教化      因俗而治 · 顺其自然 · 同文同教  [锁]
【军事】（Sys.Military 关时整块隐藏）
 兵制 / 海军 / 军械 …
【外交】
 外交路线 / 附庸政策 / 对宗主方针 / 附庸贡赋 …
──────────────────────────────
历史：去年上缴 <Ledger.LastYear(City) 汇总> ｜ 国库 <Treasury.Get> ｜ 天命 <Cycle.Mandate> <阶段>
```

实现要点：
- 遍历 `Policies.All`（`List<Policy>` → 按 `System.Collections.IList` 取），按 `Policy.tab` 分三组；**不写死 12 条**，`count` 变了自动跟随。
- 政策名与档位名用**它自己的本地化键**（`Policy.OptionName(kingdom, i)`，自动处理共和国的 `_republic` 变体）：先试我方 `LocalizationService`，未命中走 `LM.Get`。
- 档位控件复用我方 `UI/StateButton.cs` / `UI/TableKit.cs`，保持我方视觉。
- 点档位 `n != 当前档` → 反射构造 `Bill{policy, option = n, player = true}` → `Parliament.Enact(kingdom, bill)` → 重建本页。
- 「锁」按钮 → `Parliament.SetLocked(kingdom, policy, !locked)`（锁定后议会不再起草改它的议案）。
- 灰化：`!policy.active` 或 `!policy.shown(kingdom)`；`fail-soft`：任一成员反射不到 ⇒ 该行显示 `compat_value_na` + 「外交大修接口不可用」，**整页不消失**。

### 3.4 我方 27 条法典 / 14 条国策怎么办

| 项 | 处理 | 理由 |
|---|---|---|
| 数据与存档 | **保留**（`LawSave` 不动） | 切回 S0/S1 时立刻恢复 |
| 法典页显示 | S2 分支不显示 | 用户④ |
| `LawEngine.RunAnnual` 年度演变 | **S2 时早退**（`LawEngine.cs:410` 已有 `Active` 让位点，条件加 `DujActive`） | 否则我们 27 条法典会在后台自己变、页面看不到 ⇒ 玩家无法理解数值 |
| `PolicyEngine.Evaluate` | 同上（`PolicyEngine.cs:52`） | 同上 |
| 内阁「政策」「法令」两页 | **不动** | 用户只点了"法典"；接口已备，日后要换随时可换 |

> 这一条是**可一行回退**的设计：删掉 `|| CompatMode.DujActive` 就恢复我们法典自己跑。

---

## 4. 阶段 3：读取层 `Core/Compat/DujMetrics.cs`

仿 `CompatMetrics.cs`：每项独立 `try`、缺失回填默认值、类型句柄缓存、失败 2 秒后重试、首次成功刷新 `compat_probe.txt`。

| 成员 | 返回 | 服务对象 |
|---|---|---|
| `Policies.All` / `Get(id)` / `Value(k,id)` | List / Policy / int | 法典页 |
| `Policy.id/tab/axis/count/active/shown/CanPropose/OptionName/OptionKey/icon` | — | 法典页 |
| `Parliament.Enact(K, Bill)` / `Locked` / `SetLocked` / `TotalSeats` / `RulingClan` / `Clans` | — | 法典页写入 + 抬头 |
| `Settings.ParliamentEnabled` | bool | 法典页提示 |
| `Treasury.Get(K)` / `Unpaid(City)` / `Penalty(Actor)` | int / bool / float | 历史行、城市面板 |
| `Ledger.HasLastYear` / `LastYear(K,Flow)`×9 / `LastYear(City)` / `Entries(K)` | — | 历史行 + 跨年趋势图 |
| `Vassals.GetOverlord/IsVassal/GetVassals/HasVassals/Root/SameBloc/Power` | — | 王国侧栏 |
| `Cycle.Get/Mandate/DamagePercent` | — | 王国侧栏 + 趋势图 |
| `Government.Form/CityLoyalty/IsRepublic` | — | 王国侧栏 / 城市面板 |
| `PeaceTalks.TreatyOf/Score/ScoreText/TreatyText` | — | 战争窗口提示（**只读，不改行为**） |

接入点（只做增量，不重复它）：

| 位置 | 加什么 | 为什么不算重复 |
|---|---|---|
| `UI/KingdomSidePanel.cs` | 政体 / 天命阶段+值 / 宗主或附庸数 / 上缴率 | 它只在**原版**王国窗口显示，我方侧栏是另一块位置 |
| `UI/CityPanelKit.cs` | 「归心」(`Government.CityLoyalty`) + 「去年上缴」(`Ledger.LastYear(City)`) | 我方城市面板已有控制力/税基，并排补两列 |
| 图表（新页或 `UI/EconomyHUD.Charts.cs`） | **财政九类跨年趋势折线** | 它只有**当年**桑基图、**没有跨年** —— 纯增量 |
| `UI/EconomyHUD.Overview.cs` | 排行榜加一列「天命」 | 我方已有王国/帝国榜 |

⚠️ **不做**：国家年度收支桑基图（它已做，同口径重复）。

---

## 5. 阶段 4：设置与文本

- `UI/SettingsWindow.cs`：兼容行下加「外交大修：自动 / 开 / 关」+ 一行证据（`DujActive` 依据）。
  ⚠️ **必须保持 `PanelHeight = 470f`、不得加 `AutoFitHeight`**（`Test-SideBar` 锁死）。
- NML 配置项**零新增**（守住 ≤10）。
- 6 语新增约 9 键：`settings_duj_mode`、`cabinet_law_duj_title`、`cabinet_law_duj_hint`、`cabinet_law_duj_parliament_off`、`cabinet_law_duj_lock`、`cabinet_law_duj_unlock`、`cabinet_law_duj_na`、`cabinet_city_loyalty`、`compat_duj_on`。

---

## 6. 阶段 5：门禁

| 门禁 | 动作 |
|---|---|
| **新建** `tools/Test-DujYield.ps1` | 变异测试骨架照 `Test-CompatYield.ps1`。断言：① `Active` getter 只引用帝盒命中；② `DujActive` 只引用外交大修且含「帝盒优先」；③ `PatchTaxFlow` 城主分支含 `DujActive` 早退；④ `LawEngine`/`PolicyEngine` 让位条件含 `DujActive`；⑤ **反向断言（保护用户三条指令）**：`Core/NationDiplomacy.cs`、`UI/CabinetWindow.Diplomacy.cs`、`Core/KingdomPowers.cs`、`Core/UnrestEngine.cs`、`Core/DecisionEvents.Effects.cs` **不得**出现 `DujActive` |
| **新建** `tools/Test-DujLawPage.ps1` | 法典页 S2 分支存在；遍历 `Policies.All`；按 3 个 `PolicyTab` 分组；写入只调 `Parliament.Enact`；**不得**出现 `data.set("vd_pol_` 裸写 |
| 扩 `tools/Test-CompatMode.ps1` | `$AllowedActiveReaders` 白名单补 `Core/Compat/DujMetrics.cs`、`UI/KingdomSidePanel.cs` 等新读者 |
| `tools/Check-GateAnchors.ps1` | 新增锚点后重跑，要求 GREEN |
| 每个 `.ps1` 改完 | `./tools/Fix-Ps1Bom.ps1`（不做则中文注释吞断言，变异静默失效） |

最终：**101 + 2 新增 = 全 GREEN**。

---

## 7. 阶段 6：编译 → 部署 → 实机

```powershell
$env:CLASSICALECONOMICS_LIBS = 'E:\code\new\工程\共用游戏源码\libs'
./build_local.ps1        # errors.txt 必须 0 个 error CS；build_diag.txt 必须 BUILD_OK
./tools/deploy_source.ps1
```
整局重启，三信号：`CompiledMods` 时间戳 / `Player.log` 的 `[NML]` 行 + `兼容模式…外交大修=已启用` / `logs\error_*.log` 无 `error CS`。

### 前置：装模组（**已核实，无需复制**）

- **NML 会自动加载创意工坊模组**，`Mods\` 里不需要副本。实测：`Player.log` 有 `017: Load Resources From Mod 外交大修 Diplomacy Overhaul`，且编译产物在 `StreamingAssets\mods\NML\CompiledMods\LAPIS0X0_DIPLOMACY_OVERHAUL.dll`。
- 帝盒**当前已是禁用状态**（`Mods\EMPIRECRAFT(帝国盒子)\mod.json.close`），无需再操作。
- ⇒ **实机就是 S2，改完部署即可验证**。

### 对照实验（全部结论目前都是代码推断，**一条都没跑过游戏**）

| 实验 | 看什么 |
|---|---|
| **A. 只装我们 + 外交大修** | ① `compat_probe.txt` =「外交大修=已启用 / 兼容模式：关闭」；② **我方国库与城市金库仍在动**（验阶段 0）；③ 我方**市民税**仍进城市金库；④ 它的**禁军能发饷、军械能升级**（验税链让渡生效）；⑤ 法典页列出 12 条政策、点档位真的改了（切到它的议会窗口对照）；⑥ **调「税收体制」档位 → 我方 F5 上缴率同步变**（验那条联动）；⑦ 外交面板 5 按钮都在、议和照旧；⑧ 我方 2 个神力都在神力栏 |
| **B. 全不装 / 只装我们** | 回归：101 门禁 GREEN，我方经济与之前完全一致（S0 一行没改） |
| **C. 帝盒 + 外交大修同装** | 只验冲突兜底：日志必须写「已按帝盒口径处理」，且 `DujActive` 为 false |

---

## 8. 提交切分（5 个，每个都要自己编译过）

| # | 提交 | 内容 | 依赖 |
|---|---|---|---|
| 1 | `fix(compat): 兼容单标志位拆成帝盒/外交大修/近代战争三家，冲突时帝盒优先` | 阶段 0 | — |
| 2 | `feat(compat): 税链城主分支让渡外交大修 + 年度日志标注税链来源` | 阶段 1 | 1 |
| 3 | `feat(compat): DujMetrics 反射层（政策/账簿/附庸/天命/归心）` | 阶段 3 | 1 |
| 4 | `feat(ui): 法典页改写为外交大修 12 条政策（Parliament.Enact 调节）` | 阶段 2 | 2、3 |
| 5 | `feat(settings,gates): 三态设置行 + 6 语 + Test-DujYield / Test-DujLawPage` | 阶段 4~6 | 1~4 |

工作量：**约 1~1.5 人日**（含门禁与实机）。

---

## 9. 明确「一律不动」清单（S2 下也照旧跑）

内阁外交页 5 个动作（宣战/议和/结盟/协定/赠礼）· `NationDiplomacy` 8 方法 + `RunAnnual` · `UnrestEngine` 暴动宣战 · `DecisionEvents` 全部效果 · **我方 2 个神力** · 军队改名 `ArmyRegistry` · 市场 · 阶层 · 控制力地图 + 图例 · 银行 · GDP/基尼/富豪榜/趋势图 · 财富税/消费/灾害/人口/遗产/时代/社会危机 · `PatchControlMapMode`（D5 我们赢）· `NameplateText`（D6 串联有效）。

**唯二例外**：
1. `PatchArmyLabel.TryInstall` 在 `DujActive` 时不安装 —— **技术上必停**：它 `Military/Visuals.cs:38-39` 无条件把原版 `armies` 的 `draw_call` 换成自己的完整副本，副本里**不调用** `QuantumSpriteLibrary.drawArmies`，我们的 Prefix+Transpiler 永不执行。
2. `PatchTaxFlow` 城主分支放行 —— 用户⑤。

---

## 10. 风险

| 风险 | 对策 |
|---|---|
| 让渡后城主 loot「蒸发→铸币」，净增货币 | 先不改参数（没数据别瞎调）；加"税链来源"日志 + 用 `MoneyFlow` 观测，实机后再定 |
| `Parliament.Enact` 绕过表决直改，可能让它党派/削藩逻辑突变 | 这就是它自己「锁定并立即生效」的官方路径（`ParliamentWindow.cs:638`）；页面同时给「锁」按钮 |
| 政策名是它的本地化键，我们没翻译 | 用它的键走游戏 `LM.Get`；缺键显示键名而非空白 |
| `Policies.All` 是 `List<Policy>` 泛型 | 按 `System.Collections.IList` 取，逐项反射；成员全 `public`，不需 `NonPublic` |
| 它下版改政策 id / 档数 | 动态遍历 `id`/`count`，**不写死 12 条** |
| 它 `Batch<Actor>.runUpdater` Finalizer **吞我们的异常**且记在它名下 | 排障先看 `[外交大修] … 出错` 行 |
| 天命伤害 × 我方 `nat_power_*` **乘法叠加** | 数值偏高不互斥；必要时 `DujActive` 时给 `nat_power_*` 降一档 |
| 我方议和绕过它的 `Settle` | **按用户③不改面板**，登记为已知行为 |
| 门禁变异因 PS BOM 失效 | 改完立刻 `Fix-Ps1Bom`，且先删一行确认会 RED 再恢复 |

---

## 11. 一句话

**只有外交大修时：修掉"误让位给帝盒"的 bug；把城主那一条税分支还给它（市民税仍归我们，我们的城库/银行/F5 不断粮）；把法典页整页换成它的 12 条政策、用它的官方 `Parliament.Enact` 调；剩下所有我方功能（外交面板、权能、事件、市场、阶层、控制力、图表）一行不动。**

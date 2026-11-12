# A 线：引擎层与状态耦合审计（Core/* 除 Compat、Patches）

- 版本：ClassicalEconomics 2.3.5 / targetGameBuild 719 / NML 源码模组
- 审计方式：**只读静态阅读**。未修改任何源码、未运行游戏、未跑门禁脚本。
- 审计范围：63 个 .cs（Core/ 下除 `Compat/`、`Patches/`），约 20,612 行（编辑器口径）。
  `Core/Patches/*` 与 `Core/Compat/*` 仅作**上下文引用**，不在 A 线判定范围内；
  `evidence/`、`tools/` 是历史快照与离线测试工程，不参与编译，仅作证据引用。
- 行号口径说明（踩过的坑，务必照抄）：本仓库 .cs 文件**混用 CRLF 与 LF**，
  `Get-Content` 的数组下标与编辑器行号不一致（如 `Core/BankEngine.cs` 相差 100+ 行）。
  本报告全部行号用 `Select-String` / ripgrep 口径逐条核对过，**等于编辑器行号**。
  后续任何人复查请用 VS Code 行号，不要用 `Get-Content` 计数。

---

## ① 该层真实架构

### 1.1 不是"一个管线"，而是"三条驱动 + 两条旁路"

```
                         ┌───────────────────────────────────────────────┐
帧驱动  Update()         │ EconomyTickRunner.Update    EconomyModMain:449│
每帧无条件               │  ├ SpendingEngine.TickFrame()        :453     │  ← 跨帧消费批次
                         │  ├ RoadBuilder.Tick()                :456     │  ← 兜底建路
                         │  └ UpdateCore()                      :461/465 │
                         └───────────────┬───────────────────────────────┘
                                         │ 年份变化（0.5s 节流，:592-594）
                                         ▼
                         DataCollector.Collect() :709 → TradeSimulationWorker.PostCycle（后台线程）
                                         │ _cyclePending && TryConsume() :530
                                         ▼
                         FinishCycle() :718 → AnnualPipeline.Start(year) :728
                                         │
                                         ▼  分帧状态机（4ms/帧，窗口 2s→硬上限 5s）
   ┌────────────────────────────────────────────────────────────────────────────┐
   │ AnnualPipeline: 18 enums = 17 stages + Done (AnnualPipeline.cs:31-51)      │
   │ WealthTax, CycleModulator, Unrest, Policy, KingdomMonitor, SocialCrisis,   │
   │ Population, Spending, EraEvaluate, EraTick, Disaster, Banking, Bank,       │
   │ Nation, Events, EconRework, Snapshot, Done                                 │
   └───────────────┬───────────────────────────────────┬────────────────────────┘
                   │ EconRework(15)                     │ Snapshot(16)
                   ▼                                    ▼
   AnnualEconomy.RunYear("管线阶段")            EconomyModMain.WriteCycleSnapshot
   （R0-R5 年度重构整体）                        （周期日志 + 快照 + UI）

旁路 1（第二条年度链）：原版年界 MapBox.updateObjectAge postfix
        PatchAnnualEconomy.TryInstall() → Postfix() → AnnualEconomy.OnYear()
        → 同一个 RunYear()，靠"幂等年戳"去重（AnnualEconomy.cs:76-80）
旁路 2（玩家按钮）：ManualCollect()（EconomyModMain.cs:344-361）
        直接 Collect + 同步 Compute + ApplyWealthTax()，**完全绕过 AnnualPipeline**
旁路 3（UI 直通）：EconomyCycleModulator.SetPhaseManual（:51-75）、
        NationEngine 各项玩家操作（政策/法令/建筑）、LawEngine.SetLawLevel 等
        直接写状态，只以 AnnualPipeline.IsSettling 作为互斥闸
```

### 1.2 年度内部顺序（`AnnualEconomy.RunYear`，AnnualEconomy.cs:68-209）

这是**与 AnnualPipeline 阶段顺序平行的第二套顺序契约**，同样没有编译期保护：

| # | 步骤 | 位置 | 钱包/状态 |
|---|---|---|---|
| 1 | 控制力 ComputeAll | :91 | 写 `CityEconomyData.Control` |
| 2 | 阶层 ClassifyAll（隔 N 年） | :98 | 写 `CityEconomyData.EstatePop/BurgherLine` |
| 3 | 本地市场定价（错开半周期） | :108 | 写 `CityEconomyData.LocalPriceFood` |
| 4 | **TreasuryEngine.Settle**（F5 进贡/F4 城主工资/F6 内帑） | :115 | 城库 → KingdomTreasury → 个人 |
| 5 | NationDebt.RunYear（R5.1 国债） | :164 | 城库 ↔ KingdomTreasury |
| 6 | CabinetPressure.DecayAll | :172 | kingdom.data |
| 7 | CabinetEconomy.MirrorAll（只读镜像） | :182 | 只打日志 |
| 8 | RoyalVenture.RunYear（R5.4）+ NationalMarket.RunYear（R4） | :195-196 | 城库 ↔ KingdomTreasury |
| 9 | ArmyRegistry.RunYear | :204 | Army 命名（写原版数据） |
| 10 | **MoneyFlow.OnYearBoundary()** | :208 | 清流水（必须最后） |

### 1.3 状态分层：5 本"钱包" + 46 个静态状态持有者

**钱包（这是本层最关键的认知）——它们互不相通：**

| 钱包 | 载体 | 谁写 | 谁读 | 是否有 UI |
|---|---|---|---|---|
| W1 玩家国库 | `NationEngine._treasury`（静态 long） | RunAnnual/征税/TryPay | 事件、法典、外交、UI | **是**（CabinetWindow.Pages.cs:296、CityPanelKit.cs:534） |
| W2 王国金库 | `kingdom.data.custom_data_long[KingTreasury]`（`KingdomTreasury`，随档） | TreasuryEngine/NationDebt/RoyalVenture/NationalMarket | 同上 + AnnualInflow | 仅 1 处（`CabinetWindow.EconomyLinePage.cs:44` 的国债行） |
| W3 城市金库 | 原版 `city.getResourcesAmount("gold")`（`CityTreasury` 封装） | PatchTaxFlow 税改道、TreasuryEngine、NationDebt、NationEngine.RunAnnual | 同左 | 是（原版） |
| W4 银行储备 | `BankEngine._playerLedgers[cityId].Reserves`（静态字典） | BankEngine | BankEngine | 是（内阁银行页） |
| W5 居民钱包 | 原版 `Actor.money`/`loot`（钳制 0..99999） | 全部引擎 | 全部引擎 | 是（原版） |

46 个 `Reset*/ClearWorldReferences/Abort` 定义（逐条核过行号）：

```
AnnualPipeline.Abort 85          BankEngine.Reset 580 / CWR 592
BankingEngine.Reset 39 / CWR 47  DamageTracker.Reset 148
DataCollector.CWR 58             DecisionEvents.Reset 233
DisasterEngine.Reset 35          EconomyCycleModulator.Reset 94
EconomyEngine.ResetCycle 38      EraEngine.CWR 374 / Reset 381
FlowTrendService.CWR 331         GameHelpers.CWR 303
InheritanceEngine.Reset 52 / CWR 58   KingdomMonitorEngine.Reset 28
LawEngine.ResetAll 220           NationDiplomacy.Reset 442
NationEngine.Reset 185           NationPowerEngine.CWR 102 / Reset 108
PolicyEngine.Reset 39            PopulationEngine.CWR 51 / Reset 57
RulerEngine.Reset 261            SocialCrisisEngine.CWR 60 / Reset 68
SpendingEngine.CWR 194 / Reset 202    TradeSimulationWorker.CWR 262 / Reset 310
UnrestEngine.Reset 38 / CWR 167  WorldIdentity.ResetSession 148
Cabinet/NationDebt.Reset 323     Cabinet/RoyalVenture.CWR 265（空实现）
Control/ControlEngine.Reset 364  Control/RoadBuilder.Reset 168
Control/RoadLink.Reset 337       Estates/EstateClassifier.Reset 281
Market/MarketBoard.CWR 88        Market/NationalMarket.CWR 449
Military/ArmyRegistry.CWR 290    Treasury/AnnualEconomy.Reset 212
```

**"重置中心"事实上是 3 个，不是 2 个**：
`EconomyModMain.ResetAllEngines()`（:56-80，22 条调用）+ `UpdateCore` 的 `ClearWorldReferences` 清单（:643-665，19 条调用 + :642 的 `Abort`）
\+ **第三层**：`AnnualEconomy.Reset()`（:212-228）内部又扇出 6 个（ControlEngine / EstateClassifier / NationDebt / ArmyRegistry / PatchArmyLabel / CityEconomy+MoneyFlow）。

---

## ② 缺陷清单

> 格式：**[编号] 现象 → 证据 → 影响 → 严重度**
> 「推断」标记 = 静态阅读得出但未实机验证的结论。

### 高严重度

#### A-01 年度管线没有阶段级异常隔离；光标只在阶段**成功返回后**前进 ⇒ 单点异常 = 年度收尾永久卡死
- 证据：`Core/AnnualPipeline.cs:132` 直接调用 `RunStage(_cursor);`，`_cursor` 的自增在 `:137`。
  `RunStage`（:183-273）中**只有 EconRework 阶段**包了 try/catch（:258-266），其余 16 个阶段裸奔。
  调用链上也没有兜底：`EconomyModMain.cs:461` `UpdateCore();`（无 try）、`:465` `try { UpdateCore(); } finally {...}`（只有 finally，无 catch）。
- 影响：任一阶段（如 `NationEngine.RunAnnual`、`BankEngine.Evaluate`、`DataCollector.ApplyWealthTax`）
  抛出一个未捕获异常 → 异常冒出 `Tick` → `_cursor` 没前进 → **下一帧重试同一阶段** → 每秒 30~60 次抛异常刷屏，
  年度收尾永不完成（`IsSettling` 恒 true）。而 `IsSettling` 会连带封掉：实时刷新（`EconomyModMain.cs:568`）、
  玩家全部国家操作（`NationEngine.cs:229,359,402,469,895` 一律 `if (AnnualPipeline.IsSettling) return false;`）、
  以及新一次采集（`RunOneCycle:705`）。唯一的逃生口是**回到主菜单**（`World.world == null` 分支在 `:642` 调
  `AnnualPipeline.Abort()`）——即"这一局之内不可自愈，必须退世界"。
  这就是"年度卡住 / 快照与 UI 永不刷新"这一类实机现象的结构性成因（推断：具体触发条件取决于哪个阶段抛异常）。
- 严重度：**高**

#### A-02 两本王国级账本互不相通：玩家看的国库（W1）与 R1/R5 用的王国金库（W2）是两本账
- 证据：
  - UI 与玩家侧花费只认 W1：`UI/CabinetWindow.Pages.cs:296` `long _showTreasury = NationEngine.Treasury;`、
    `UI/CityPanelKit.cs:534`；事件/法典/外交也只认 W1（`Core/DecisionEvents.cs:738`、`Core/LawEngine.cs:270,318`、
    `Core/NationDiplomacy.cs:293,351,426`）。
  - R0-R5 全部财政流只走 W2：`Core/Treasury/TreasuryEngine.cs:84`（进贡入 KingdomTreasury）、
    `:131`（内帑从 KingdomTreasury 出）、`KingdomTreasury` 的全部读写收口在 `KingdomTreasury.cs:29,63,97`、
    `Core/Cabinet/NationDebt.cs:206-218`（发行/持仓/债务全在 W2）、`Core/Market/NationalMarket.cs`、`Core/Cabinet/RoyalVenture.cs`。
  - W2 在 UI 层**只有 1 处读者**，且埋在子页里：`UI/CabinetWindow.EconomyLinePage.cs:44`
    `long treasury = KingdomTreasury.Get(kingdom);`（「经济线」页的国债行）。
    而**主面板的「国库」行显示的是 W1**（`UI/CabinetWindow.Pages.cs:296`），
    同一个窗口的两个页面显示两本不同的账。注意 `CabinetWindow.Pages.cs:303` 的
    `CompatMetrics.TryKingdomTreasury(...)` 是帝盒的第三本账（compat 专用），不是 W2，别被同名迷惑。
- 影响：玩家看到的国库是 W1，而"进贡、内帑、国债、专营、皇店、城际市场"这些真金白银的年度大额流动全在 W2 里
  静默发生；玩家永远无法从界面理解自己的财政。反过来 `NationEngine.RunAnnual` 又直接从城库（W3）与居民（W5）
  二次抽税进 W1（`NationEngine.cs:603,618,622`），与 `TreasuryEngine.Settle` 的 F5 进贡（也从 W3 抽）**同一年、同一口井**。
  这是"接手后最容易被当成 bug 反复调查"的头号来源（推断：实机上会表现为"国库莫名其妙没钱 / 莫名其妙有钱"）。
- 严重度：**高**

#### A-03 "金币守恒"在原语层并不成立：`Actor.addMoney` 钳制 0..99999，而所有计数按"打算动"的金额累加
- 证据（原版语义，已查反编译源码 `E:\code\new\工程\共用游戏源码\ilspy\decomp\base\Actor.cs:7126-7134`）：
  ```csharp
  public void addMoney(int pValue) {
      if (pValue != 0) { data.money += pValue; data.money = Mathf.Clamp(data.money, 0, 99999); ... }
  }
  ```
  **不抛异常、静默钳制**。而模组侧的财富口径是 `money + loot`（`Core/GameHelpers.cs:404`），却只改 `money`：
  - 收钱：`Core/GameHelpers.cs:253-256`（基数 `w*maxFraction`，其中 w 含 loot；`collected += charged` 无条件累加）、
    `Core/DataCollector.cs:287-288`（富豪税）、`Core/BankingEngine.cs:137-138`（银行违约）、`Core/BankEngine.cs:269,322,396`。
  - 发钱：`Core/GameHelpers.cs:594`、`Core/NationEngine.cs:386,745`、`Core/DataCollector.cs:307`、
    `Core/BankEngine.cs:361,536`（`AddMoneySafe` 失败也返回 true，见 `BankEngine.cs:545-551`）。
- 影响：① 富人 money 已接近 99999 时，发给他的钱**被销毁但账上记成已发放**；② 单位财富主要来自 loot 时，
  扣款量超过其 money 会被钳到 0，**实际扣的比记账的少**。于是"守恒"只剩命名纪律。
  更糟的是**门禁给了假的安全感**：`tools/WealthTaxConservationTest.cs:45-53` 用一个 `Money` 是无钳制浮点的
  替身 Actor 复现该逻辑，断言 `givenSum + failedGive == totalTax`——它证明的是抽象模型守恒，不是原版语义守恒。
  全仓也**没有任何运行时守恒校验**（grep `守恒|VerifyConserv|CheckInvariant` 在非注释代码里只有 3 处，全是注释性常量）。
- 严重度：**高**（因为所有"钱只转移一次"的设计承诺都建立在这个假设上）

### 中严重度

#### A-04 第 4 本钱包（银行储备）在城灭/失国时原地销毁，且不进任何流水
- 证据：`Core/BankEngine.cs:54`（`_playerLedgers`）、`:259-273`（存款：居民 `addMoney(-dep)` → `ledger.Reserves += dep`）、
  `:278-280`（`if (!seen.Contains(kv.Key)) _playerLedgers.Remove(cid);` 注释明说"余额随城灭"）、
  `:189`（未认领国家时 `_playerLedgers.Clear()`）。
- 影响：银行储备既不是城库（W3）也不是国库（W2），不进 `MoneyFlow`、不进 `CityTreasury`、不进存档里的
  `custom_data_long`（只进模组自建的 `rb_bank_ledger` 键，`:647`）。城市被摧毁/换国那一年，这笔钱凭空消失，
  账面上没有任何痕迹（也没有日志）。
- 严重度：中

#### A-05 "同一语义两套银行"：BankingEngine 与 BankEngine 同年在管线里各跑一遍，且交叉钩子是死路
- 证据：`AnnualPipeline.cs:232-239` 连续两个阶段 —— `Banking`(11) → `BankingEngine.Evaluate()`；
  `Bank`(12) → `NationEngine.AddTreasury(BankEngine.CollectCommerceTax(...))` + `BankEngine.Evaluate(year)`。
  两套实现互不相容：BankingEngine 是"统计式信贷 + 违约销毁钱"（`BankingEngine.cs:124-142`，钱被 `addMoney(-charged)` 真销毁），
  BankEngine 是"城市账本 + 真转移"（`BankEngine.cs:259-273`）。
  交叉钩子：`BankEngine.cs:500` `BankingEngine.NoteExternalDefault(kid, defaulted)` 把违约写入
  `BankingEngine._contagionLossByKingdom`；但该字典在 `BankingEngine.cs:72-73` 每年开头清空、在 `:191-194` 的
  `finally { ClearWorldReferences(); }` 收尾再清一次 —— 而 Bank 阶段在 Banking 阶段**之后**运行。
- 影响：`NoteExternalDefault` 写进去的传染损失**永远不会被消费**（下一年开工先 Clear），
  `LastContagions` 计数会动但没有任何钱的后果。这是"阶段顺序 + 静态字典生命周期"耦合导致的死路径。
  同时两套银行对同一批居民各抽一次（Banking 按富人财富比例销毁，Bank 按居民财富比例转储备），
  叠加效应无人从总量上负责。
- 严重度：中

#### A-06 `_reduced` 削减语义漏洞：只削 2 个阶段、一旦置位整年不补做、且被跳过的阶段没有任何 per-stage 日志
- 证据：`Core/AnnualPipeline.cs:110-114`（超 5s 置 `_reduced`）、`:219` `if (!_reduced) SpendingEngine.RunOncePerYear();`、
  `:233` `if (!_reduced) BankingEngine.Evaluate();`。
  **最贵的两个阶段没被削**：`:235-239`（Bank，逐城逐人建账本）与 `:240-247`（Nation+LawEngine.RunAnnual）。
  另外跨帧消费批次每帧无条件续跑：`EconomyModMain.cs:453` `try { Core.SpendingEngine.TickFrame(); }`，
  与管线的 4ms 预算**各算各的**（`SpendingEngine.cs:86` 每帧 3ms）。
- 影响：超预算年份里"消费与银行整体静默不发生"，玩家看到的是经济一年不动，且日志只有一条粗警告（:113）。
  削减覆盖不到真正的大头（Bank/Nation），兜底目标落空（推断：削减顺序注释与代码实际覆盖的阶段不一致）。
- 严重度：中

#### A-07 SpendingEngine 的跨帧消费批次不受 Reset 管辖，且 `_applyActors` 直接别名 `DataCollector.WealthyPool`
- 证据：`Core/SpendingEngine.cs:68` `_applyActors = actors;`（`actors` 就是 `DataCollector.WealthyPool`，`:52` 取得）；
  `:89-94` 批次状态定义；`:202-207` `Reset()` 只清 `_lastBuildCycle`/`_expiredCityIds`，
  **不清 `_applyActive/_applyActors/_applyIndex/_applyKindCounts`**。
  而 `DataCollector.cs:98` 每个采集周期 `WealthyPool.Clear()` 后重填。
- 影响：① 新世界/热重载后，未做完的批次继续持有**上一局的 Actor 引用**（Unity 对象已销毁，只能靠 catch 兜住）；②
  年份跨越时 `_applyActors` 指向的 List 被 Clear+重填，`_applyIndex` 与内容错位 ⇒ 该年消费"跳过前 N 个、重复后 N 个"（推断）。
- 严重度：中

#### A-08 `AnnualPipeline` 的静态状态不在第一份重置清单里 —— 热重载/新世界锚点不会中止在途收尾
- 证据：`ResetAllEngines`（`EconomyModMain.cs:56-80`，22 条）**没有** `AnnualPipeline.Abort()`；
  `Abort()` 只出现在 `UpdateCore` 的空世界分支 `:642` 与年份回退分支 `:679`。
  而"新世界锚点"走的是 `NationSave.cs:262` `EconomyModMain.ResetAllEngines();`。
  静态字段：`AnnualPipeline.cs:58-62`（`_cursor/_year/_windowStartTicks/_windowExtended/_reduced`）+ `:171` `_compatSkipLogged`。
- 影响：整局重启/热重载（`Reload()` → `EconomyModMain.cs:46`）或"新世界"锚点触发时，若恰好有在途收尾，
  光标与 `_year` 带着上一局的值继续跑，快照会以旧 `_year` 写入（`WriteCycleSnapshot(_year)`，`:270`）。
- 严重度：中

#### A-09 政策"暂停后恢复"只恢复扣费、不恢复效果（状态半更新）
- 证据：`Core/NationEngine.cs:650-657`
  ```csharp
  if (fee > 0 && !TryPay(fee)) {
      GameHelpers.NotifyLocalized("toast_nation_policy_suspended", ...);
      RemovePolicySideState(slot.Kind);   // 撤掉 tax_rate_local_* 特质
      continue;                            // 槽位保留，注释称"余额够时下年自动恢复"
  }
  ```
  但把特质**挂回去**的 `ApplyPolicySideState` 只在 `EnablePolicy`（:240、:252）里被调用，`RunAnnual` 里没有。
- 影响：金库恢复后玩家继续交年费（:658-659 `expense += fee; slot.TotalSpent += fee;`），
  但税率特质永久处于"已撤销"状态 ⇒ 交钱不生效，且没有任何提示。
- 严重度：中

#### A-10 兼容模式下原生建筑放置失败退款退到错误的账（造钱）
- 证据：`Core/NationEngine.cs:969` `if (!TrySpend(fee))`；`TrySpend` 在 compat 下走帝盒国库
  （`:756` `Compat.CompatMetrics.TrySpendKingdomTreasury(...)`）；失败退款却写自己的账：
  `:977` `_treasury += fee;`。
- 影响：compat + 放置失败时，帝盒国库扣了钱、我们的 `_treasury` 加了钱 = 净造一份钱。
  同型风险点：`:688`、`:692`（skim 退款）、`:489`、`:497`（TryPay 路径，这条是自洽的）。
- 严重度：中（仅在 compat + 失败路径；但属于"钱进错账"级）

#### A-11 幂等年戳以"游戏年份"为键，年份读不到时返回 0 ⇒ 两条年度链各结算一次
- 证据：`Core/Treasury/AnnualEconomy.cs:76-80`
  ```csharp
  int year = EconomyMod.EconomyModMain.GetCurrentGameYear();
  if (year > 0 && year == LastYear) return;
  LastYear = year;
  ```
  `GetCurrentGameYear()` 反射失败或取不到时 `return 0`（`EconomyModMain.cs:338`）。
  两条链同在：原版年界 postfix（`Core/Patches/PatchAnnualEconomy.cs:65` → `AnnualEconomy.OnYear()`）与
  管线 EconRework 阶段（`AnnualPipeline.cs:258-262`）。
- 影响：`year == 0` 时 `year > 0` 不成立 ⇒ 年戳永不生效 ⇒ 同一年里进贡/城主工资/内帑/国债/城际市场
  **各跑两遍**（`RunYear` 幂等失效）。而 `LastYear` 随后被写成 0，`Reset` 也把它设 0（:214），无法自愈。
- 严重度：中（推断：年份反射在本机实测是否稳定未知；但代码路径明确存在）

#### A-12 文档与实现自相矛盾，且矛盾方向会误导后续决策
- 证据：`Core/AnnualPipeline.cs:21-29` 写「R0/R1/R2 的年度路径原挂在 Harmony postfix `PatchAnnualEconomy`
  上，**实机验证该 postfix 装上了但不执行**」；
  而 `Core/Treasury/AnnualEconomy.cs:62-65` 明确写「2026-10-12 曾判断"年界 postfix 不执行"，
  **事后查明那次实机是在镜像态（总开关关闭）下跑的**」；
  `Core/Patches/PatchAnnualEconomy.cs:41-43` 也证明它装着并会打日志。
- 影响：两处注释对同一事实给出相反结论，任一处被当成事实都会导致错误重构（例如再去"修"一个本就正常的钩子，
  或误删 EconRework 阶段）。Lead 给的"已知历史"正是被旧注释污染的那一版叙事。
- 严重度：中

#### A-13 空 catch 泛滥：A 线范围（Core 除 Compat、Patches）**485 个 catch / 284 个空 catch**（59%）
- 证据（脚本统计，按文件）：
  ```
  Core/NationSave.cs          34 catch / 25 empty
  Core/InheritanceEngine.cs   19 / 15      Core/NationEngine.cs        19 / 15
  Core/ControlMapMode.cs      19 / 11      Core/KingdomWindowIntegration 18 / 13
  Core/DataCollector.cs       12 / 12      Core/EconomyCycleModulator   8 / 8
  Core/Market/MarketBoard.cs  11 / 10      Core/Market/NationalMarket  15 / 10
  Core/Cabinet/RoyalVenture   14 / 10      Core/Control/RoadLink       22 / 10
  参考：Core 含 Patches = 526 / 297；Core/Compat = 132 / 70（2,256 行）
  全仓（不含 evidence/、tools/）= 862 catch / 498 empty
  ```
- 写钱路径上的具体例子（都吞掉且无日志）：
  `Core/BankingEngine.cs:138` `try { rich.addMoney(-charged); ... } catch { }`、
  `Core/GameHelpers.cs:256`、`:482`、`:550`、`Core/BankEngine.cs:400`、`Core/NationEngine.cs:606`、`:686`、
  `Core/DataCollector.cs:288`、`:307`、`Core/Treasury/AnnualEconomy.cs:165`、`:173`、`:184`、`:195`。
- 影响：出错时表现为"钱数不对但 player.log 一行没有"，可诊断性接近 0。这类问题在接手期会把排查成本放大一个量级。
- 严重度：中

#### A-14 非原子金库转移：先扣源、再存目标，存失败时钱在中间消失而统计照算
- 证据：`Core/Treasury/TreasuryEngine.cs:81-87`
  ```csharp
  paid = CityTreasury.Withdraw(city, want, FlowKind.Tribute, "tribute");
  if (paid > 0) { KingdomTreasury.Deposit(k, paid, FlowKind.Tribute, "tribute"); tributeTotal += paid; }
  ```
  `KingdomTreasury.Deposit` 自己吞异常并 `return Get(k)`（`KingdomTreasury.cs:67-71`），`tributeTotal += paid` 无条件执行。
  同型：`:104-121`（城主工资 `leader.addMoney(paidSalary)` 在 `:114` 未单独包 try，外层 try 会让该王国**剩余城市全部跳过**，
  而 `ResetAnnualInflow(city)` 在 `:121`，被跳过城市的税基不清零 ⇒ 下一年基数虚高）。
- 对照：`Core/Cabinet/NationDebt.cs:206-215` 是**正确写法**（前后差值复核 + 回退），可作为整改模板。
- 严重度：中

### 低严重度

#### A-15 两份重置清单的差异（逐条列出）
- `ResetAllEngines`（`EconomyModMain.cs:56-80`）覆盖、但空世界清单（`:643-665`）**不覆盖**：
  `EconomyEngine.ResetCycle`、`EconomyCycleModulator.Reset`、`PolicyEngine.Reset`、`KingdomMonitorEngine.Reset`、
  `DisasterEngine.Reset`、`NationEngine.Reset`、`LawEngine.ResetAll`、`DecisionEvents.Reset`、`HistoryService.ClearHistory`。
- 空世界清单覆盖、但 `ResetAllEngines` **不覆盖**：
  `DataCollector.ClearWorldReferences`、`GameHelpers.ClearWorldReferences`、`NationalMarket.ClearWorldReferences`、
  `MarketBoard.ClearWorldReferences`、`FlowTrendService.ClearWorldReferences`、`AnnualPipeline.Abort`。
- 两份都调用、但方法不同（不是同一个语义）：`TradeSimulationWorker.Reset` vs `.ClearWorldReferences`；
  `InheritanceEngine.Reset` vs `.ClearWorldReferences`；`SpendingEngine.Reset`（两份都调 Reset，OK）。
- 影响：清单靠人手维护，`:56-80` 的 22 条与 `:643-665` 的 19 条（另有清单外的 `:642 Abort`）**没有编译期或门禁层面的交叉校验**；
  新增引擎时漏一处不会报错，只会表现为"新地图里数据从上一局继承"。已被证实的漏项见 A-08。
- 严重度：低（但它是 A-08 的根因，属"制度性"缺陷）

#### A-16 无任何调用点的 Reset（靠自愈兜住）
- `Core/Control/RoadLink.cs:337` `Reset()` **零调用点**；`RoadBuilder.Reset()`（`:168`）只由它调用 ⇒ 也等于零调用点。
  实际靠 `RoadBuilder.cs:121-125` 的 `world.map_stats != _worldStats` 自愈清账。
- `Core/ControlMapMode.cs:59-60`（`_on`/`_asset`）、`Core/KingdomWindowIntegration.cs:23,311`（`_savedButtonOffset`/`_summaryText`）
  完全没有 Reset/清引用路径。
- 严重度：低（RoadBuilder 有自愈；UI 静态引用跨局不释放，量小）

#### A-17 `BankEngine` 整段被 `NationPlayEnabled` 单独门控，商业税与货币供给联动跟着一起消失
- 证据：`Core/BankEngine.cs:172` `if (!cfg.NationPlayEnabled) return;`（在 `Evaluate` 最前），
  而 `NationEngine.RunAnnual:698` 仍读 `BankEngine.LastCommerceTax`，`AnnualPipeline.cs:237` 每年都把
  `CollectCommerceTax` 的返回值入账。
- 影响：未认领国家时商业税恒为 0、`MoneySupply` 少一条注入口；开关语义与"银行是否运行"耦合。
- 严重度：低

#### A-18 手动采集与年度管线同年可能各征一次富豪税
- 证据：`EconomyModMain.cs:353`（`ManualCollect` → `DataCollector.ApplyWealthTax()`）与
  `AnnualPipeline.cs:198`（`AnnualStage.WealthTax` → 同一个方法）。`ManualCollect` 不做年份幂等。
- 严重度：低（仅玩家点按钮时；但属"同一语义两个入口"）

#### A-19 共享可变静态池的隐式契约（同线程串行才安全）
- `Core/GameHelpers.cs:580` `GiveToKingdomMembers` 复用 `_redistPoor`（同上 `:501` 与
  `RedistributeWithinKingdom:520` 共用同一池）；`Core/UnrestEngine.cs:51-54`（`_seen/_removeIds/_cityPool/_candidatePool`）
  被多个方法共用；`Core/NationEngine.cs:84-85,865` 的 `_actorPool/_cityPool/_poorPool` 同理
  （`:865` 的 `_poorPool` 声明还被挤在注释行尾）。
- 严重度：低（当前全主线程串行，无实际故障）

#### A-20 三套"政策"语义 + 两个同名 `PolicyKind` 枚举
- `Core/NationEngine.cs:24` `public enum PolicyKind { TaxCut, TaxUp, PoorRelief, Propaganda, TradePact, Tariff }`
- `Core/PolicyEngine.cs:10` `public enum PolicyKind`（另一套，贫富调节政策）
- `Core/LawEngine.cs` 第三套：`LawKeys`/`PolicyKeys` 字符串 + 等级（`:220 ResetAll`、`:408 RunAnnual`）
- 严重度：低（命名冲突与认知负担；跨文件用 `using` 时容易引错枚举）

#### A-21 NationEngine 里存在不可达代码
- `Core/NationEngine.cs:761-768`：
  ```csharp
  if (Compat.CompatMode.Active) { ...; return; }
  // 【兼容模式 A】让位：国库不再由我们增发/收取
  if (Compat.CompatMode.Active) return;   // ← 永假
  if (amount > 0) _treasury += amount;
  ```
- 严重度：低（死代码；但它提示这处兼容分支曾改过两次语义，需人工确认哪个是当前意图）

---

## 六个必答问题的直接回答

### Q1 静态状态有多少？Reset/ClearWorldReferences 覆盖是否完整？
- **46 个重置型方法**（清单见 §1.3），涉及约 60 个持可变静态状态的类型。
- 覆盖**不完整、且是制度性不完整**：清单有 3 处（`ResetAllEngines` / 空世界清单 / `AnnualEconomy.Reset` 扇出）
  且彼此集合不等（差集逐条见 **A-15**）。已确认的实质漏项：
  1. `AnnualPipeline` 全部静态字段不在 `ResetAllEngines` 内（**A-08**，中等）；
  2. `SpendingEngine` 的跨帧批次状态不在 `Reset` 内（**A-07**）；
  3. `ControlMapMode` / `KingdomWindowIntegration` / `NameplateGdp` 的 UI 静态引用无清理路径（**A-16**）；
  4. `RoadLink.Reset`/`RoadBuilder.Reset` 零调用点（**A-16**，靠自愈兜住）；
  5. `BankEngine.Reset`（:580）清账本 + 设置，`ClearWorldReferences`（:592）只清临时池 —— 两者互补但不重叠，
     且都**不清** `_playerLedgers` 里的钱该归谁（见 **A-04**）；`Restore`（:660-662）自己先调 `Reset`，属设计中的例外。
- 覆盖**做得好**的：`InheritanceEngine`（52-71）、`EconomyCycleModulator`（94-107）、`UnrestEngine`（38-44）、
  `TradeSimulationWorker`（CWR 262 / Reset 310-316，含 `_generation` 代际计数与 `_activeWorkers` 在途任务防护）
  —— 可作为其他引擎的模板。

### Q2 引擎间依赖方向与直接耦合，是否有环、是否绕过公开入口直写他引擎状态？
**有环，且有多处绕过公开入口的直写/直读：**

环（源码级双向依赖）：
- `NationEngine → LawEngine`（`NationEngine.cs:885` `LawEngine.GetMods(...).BuildCost`）
  ↔ `LawEngine → NationEngine`（`LawEngine.cs:257,270,318` `NationEngine.NationKingdomId / TrySpend`）。
- `BankEngine → BankingEngine`（`BankEngine.cs:500` `NoteExternalDefault`）↔ `BankingEngine` 的字典生命周期
  由 Banking 阶段独占（**A-05**，语义环）。
- `NationEngine → UnrestEngine`（`NationEngine.cs:446` `UnrestEngine.TryFestivalClear`）↔
  `UnrestEngine → NationEngine`（民怨/暴乱路径读认领国）。
- `NationEngine → RulerEngine`（`:677 TreasurySkim`）↔ `RulerEngine → NationEngine`（画像/国库读数）。

绕过公开入口（直写别人家的内部状态）：
1. **`BankEngine.cs:211` `EconomyCycleModulator.MoneySupply += netLoanGrowth * factor;`**
   —— `MoneySupply` 是 `internal static` 字段（`EconomyCycleModulator.cs:48`），无 setter，只此一处外部直写。
2. **`BankEngine.cs:608` `foreach (var kv in NationEngine._cityBuildings)`**
   —— 直接遍历 NationEngine 的 `internal` 字典（`NationEngine.cs:66`，注释还写着"仅年度阶段主线程写"）。
3. `BankEngine.cs:500` 写 `BankingEngine` 的私有传染账本（经 internal 方法，但生命周期不归它管 ⇒ 死路径）。
4. `NationSave.cs:96,393` 直接读写 `NationEngine._treasury`（持久化层，可接受但破坏了封装）。
5. **跨引擎共享可变"黑板" `CityEconomyData`**：`ControlEngine` 写 `Control`（`:352-355` 读、AnnualEconomy:91 触发计算）、
   `EstateClassifier` 写 `EstatePop/BurgherLine`、`LocalMarket` 写 `LocalPriceFood`、`DataCollector` 写 `CityGdp`、
   `CityTreasury` 写 `AnnualTaxInflow`、`NameplateGdp` 读 `CityGdp`。
   `LocalMarket.cs:23` 自称"只写自己模块的 CityEconomyData"，但**没有任何机制强制这条纪律**。

分层结论：依赖方向大体是 `年度驱动(AnnualPipeline/AnnualEconomy) → 领域引擎 → 数据层(CityEconomyData/MoneyFlow/KingdomTreasury) → 原版`，
但存在 **同一层内互调（NationEngine ↔ LawEngine / RulerEngine / UnrestEngine）**，使"领域引擎可单独理解/替换"这一前提不成立。

### Q3 是否存在"同一语义两套实现"？
**有五处，都有具体证据：**

| 语义 | 实现 A | 实现 B | 是否并行运行 |
|---|---|---|---|
| 银行/信贷 | `BankingEngine`（统计式，钱被销毁） | `BankEngine`（城市账本，真转移） | **是**，管线阶段 11 与 12 相邻（`AnnualPipeline.cs:232-239`） |
| 王国金库 | `NationEngine._treasury`（W1，玩家可见） | `KingdomTreasury`（W2，custom_data_long） | **是**，互不相通（**A-02**） |
| 政策 | `NationEngine.PolicyKind`（6 种，年费） | `PolicyEngine.PolicyKind`（基尼调节）+ `LawEngine` 法律/国策等级 | 是，`Policy`(3) 与 `Nation`(13) 两个阶段 |
| 年度入口/结算 | `AnnualPipeline`（18 阶段） | `AnnualEconomy.RunYear`（10 步，另一套顺序） | **是**，两条触发链并存（`AnnualEconomy.cs:9-13,56-66`） |
| 社会压力 | `UnrestEngine`（基尼→动荡/叛乱） | `SocialCrisisEngine`（战争掠夺/瘟疫/革命）+ `PolicyEngine`（调节/退位） | 是，阶段 2 / 5 / 3 |

补充：`Treasury/*` 与 `NationEngine` 金库不是重复实现而是**重复抽象**（两个钱包）；任务里假设的
"Maintenance/财政路径重复"在代码里**查不到**——全仓无 maintenance/upkeep 相关标识符（已 grep 确认）。

### Q4 金币守恒/账本一致性由谁保证？有哪些隐式"谁先跑"顺序依赖？
**结论：运行时没有任何机制保证。** 只有：
1. 命名纪律（`FlowKind` 注释、`MoneyFlow.Record` 的 `amount <= 0 return`，`MoneyFlow.cs:105`）；
2. 两处人工复核（`NationDebt.cs:206-215` 前后差值 + 回退、`CityTreasury.cs:54-57` 前后差值计实收）——
   **只有这两处**，其余全部"按打算的金额记账"（**A-03**）；
3. 离线模型测试（`tools/WealthTaxConservationTest.cs`，钳制语义不同 ⇒ 门禁与实机不一致）。

隐式顺序依赖（除 AnnualPipeline 之外）：
1. **W3 同一口井被两个阶段先后抽**：`Nation`(13) 的 `NationEngine.RunAnnual` 先从城库抽税（`NationEngine.cs:603`，上限 = 人口×人均×0.1），
   `EconRework`(15) 的 `TreasuryEngine.Settle` 再按"本年税基"抽进贡（`TreasuryEngine.cs:72-87`）。
   前一步抽空则后一步 `CityTreasury.Withdraw` 返回 0（静默 shortfall，只写进 note）。
2. **F6 内帑必须在 `MoneyFlow.OnYearBoundary()` 之前**（`AnnualEconomy.cs:112-116` 与 `:208`）——
   否则基数为 0，这是注释里明确记录的契约，但**没有断言**。
3. **`NationalDebt` 必须排在 `Settle` 之后、年界之前**（`AnnualEconomy.cs:157-160`），
   且它用 `MoneyFlow.Aggregate(k).Outflow` 当"本期用钱"（`NationDebt.cs:161`）⇒ 依赖当年流水已记完。
4. **`CabinetEconomy.MirrorAll` 排在 `RoyalVenture`/`NationalMarket` 之前**（`:182` vs `:195-196`）
   ⇒ 镜像里永远看不到当年的城际成交（推断：诊断口径缺一年）。
5. **`AnnualPipeline.Start` 必须每年 `InvalidateKingdomSnapshot`**（`:77`），否则各引擎拿到上一年的王国列表。
6. **`Spending`(7) 的跨帧批次在管线之外每帧续跑**（`EconomyModMain.cs:453`），与管线预算、与 `_reduced` 判定都不同步（**A-06**）。

### Q5 死代码 / 重复代码 / 被替换但仍存活的旧路径
1. **`BankingEngine.NoteExternalDefault` 钩子完全无效**（**A-05**）：写入即被下一年的 `Clear` 吃掉。
2. **`NationEngine.AddTreasury` 第二道 compat 闸不可达**（**A-21**，`:766`）。
3. **`RoadLink.Reset`/`RoadBuilder.Reset` 零调用点**（**A-16**）。
4. **`AnnualPipeline.cs:21-29` 的"postfix 装上但不执行"叙事已被证伪**（**A-12**），但它还留在文件头，
   并直接导致了后来"改挂 EconRework"的那次迁移 —— 属"被错误结论驱动的历史决策"。
5. **R0/R1 的"只读镜像"注释已过期**：`KingdomTreasury.cs:18` 写「本类没有任何调用方」、
   `MoneyFlow.cs:70-71` 写「没有任何生产代码调用 Record」、`CityEconomyData.cs:12` 写「没有任何写路径」——
   实际三者都是核心写路径（`TreasuryEngine.cs:84,131`、`CityTreasury.cs:60,95`、`AnnualEconomy.cs:91,98,108`）。
   这类"里程碑注释没人回收"，会让接手者按错的地图读代码。
6. **`evidence/verify/repo-snapshot/Core__BiomeEconomy.cs`、`TradePowerEngine`（被引用但已不存在于源码树）**：
   说明历史上确实有整引擎被替换/删除（不在编译范围，仅作旁证）。
7. `_reduced` 削减路径的语义漏洞（**A-06**）：只覆盖 2/17 个实阶段，且不补做。

### Q6 异常处理是否吞错？是否 try/catch 后状态半更新？
- **吞错：是，且量级很大**：A 线范围 485 个 catch，**284 个是空 catch**（**A-13**）。
  `DataCollector` 12/12、`EconomyCycleModulator` 8/8、`NationSave` 25 空（反序列化失败 = 静默丢档内状态）。
- **状态半更新：有 3 处确证**
  1. `TreasuryEngine.cs:81-87`：城库已扣、国库可能没入账，`tributeTotal` 照算（**A-14**）。
  2. `TreasuryEngine.cs:111-121`：城主 `addMoney` 抛出会中断该王国剩余城市，且被跳过的城税基**不清零**（**A-14**）。
  3. `NationEngine.cs:650-657`：撤效果后不恢复（**A-09**）。
- **反向问题也存在**：管线层**一个 catch 都没有**（**A-01**），把"过度吞错"和"完全没有边界"两件事同时犯了。

---

## ③ 我认为最该先修的 3 条

### 第 1 条：A-01 —— 给 `AnnualPipeline` 加阶段级异常隔离 + 光标无条件推进（改动 ≈ 10 行）
理由：**爆炸半径最大、修复成本最低、且是唯一"一次异常 → 整局卡死"的量级**。
`Tick` 的收盘逻辑是"`RunStage` 返回后才 `_cursor++`"（`AnnualPipeline.cs:132,137`），
只要一个阶段抛出，就是每帧重试 + 永不完成 + `IsSettling` 恒真（连带封死实时刷新与**全部玩家国家操作**，
一局之内只能退到主菜单才解除 —— `AnnualPipeline.Abort()` 仅在 `World.world == null` 分支被调用）。
在一处 `try/catch` 里包住 `RunStage`、记录阶段名、然后无条件推进光标（必要时对该阶段打"本年被跳过"标记），
就能把"整局不可用"降级为"这一年少一步 + 一行警告"。这与项目既有的
`LogCompatSkip`（`:174-182`）思路一致，可直接复用其"HUD/日志一次性提示"形态。

### 第 2 条：A-03 —— 把"动钱"收口成两个带前后差值的原语，并让门禁跑真实钳制语义
理由：**整套"钱只转移一次"的设计承诺、以及所有检修结论都建立在这个假设上**，
而现在它是错的（`Actor.addMoney` 钳 0..99999，`wealth = money + loot` 却只改 money）。
只要提供一个 `TryAddWealth/TryTakeWealth`（用"前后差值"记账，模板见 `NationDebt.cs:206-215`），
把 `GameHelpers.cs:253-256,594`、`DataCollector.cs:288,307`、`BankEngine.cs:545-551`、
`NationEngine.cs:386,745`、`BankingEngine.cs:138`、`GameHelpers.cs:256` 全部换过去，
"守恒"才第一次变成可验证的事实；同时把 `tools/WealthTaxConservationTest.cs:45-53` 的替身 Actor
改成钳制语义，否则门禁会继续放行 bug。

### 第 3 条：A-02 —— 合并两本王国金库（把 `KingdomTreasury` 定为唯一权威，`NationEngine._treasury` 降级为视图或迁移其值）
理由：**这是接手期最贵的认知税**。玩家在界面看到的国库（`NationEngine.Treasury`，W1）与
R0-R5 真正流动的钱（`KingdomTreasury`，W2）是两本互不相通的账；W2 在 UI 层只有一处读者
（`CabinetWindow.EconomyLinePage.cs:44` 的国债行），主面板的「国库」行显示的是 W1；
同时 `NationEngine.RunAnnual` 又从城库二次抽税进 W1。任何"我的钱去哪了/为什么国家收不上税"
都会被反复当成 bug 调查，且每次调查都要重建这张钱包地图。
最小可行路径：让 `NationEngine.Treasury` 的 getter 在 `_nationKingdomId != 0` 时读 `KingdomTreasury.Get(该国)`，
把 `_treasury += income` 改为 `KingdomTreasury.Deposit(...)`（保留 `TryPay` 签名，内部改走 Withdraw），
让 UI、事件、法典、外交、国债、专营**共用一本书**；`SaveSchema.NationTreasury` 做一次性迁移后废弃。

---

## 附：A 线未覆盖 / 需他人接手
- `Core/Patches/*`（`PatchTaxFlow`、`PatchAnnualEconomy`、`PatchInheritance`、`PatchFoodPayment`、`PatchArmyLabel`、
  `PatchNameplateGdp`、`PatchControlMapMode`、`PatchLocalizedTextRefresh`）—— 本报告只把它们当"外部钱流入口"引用。
- `Core/Compat/*`（`CompatMode`/`CompatMetrics`/`DujMetrics`/`DujTreasuryHook`，**2,256 行、132 catch / 70 空**）
  —— 兼容模式判定逻辑与帝盒反射桥未审。
- `UI/*`（约 40 文件）—— 本报告只在"钱包可见性"（A-02）与"静态 UI 引用"（A-16）两处引用。
- `Services/ConfigCallbacks.cs`（22 catch / 18 空）、`Models/UnrestConfig.cs` 的门控语义未审。

# B 线：数据 / 线程 / 存档 / 性能骨架审计

- 审计对象：`ClassicalEconomics` v2.3.5，WorldBox **0.51.x / build 719**，NML 源码模组，`UsePublicizedAssembly`。
- 方式：**只读静态审计**。未改源码、未编译、未运行游戏、未跑门禁。
- 证据口径：行号以本仓 `Core\*.cs` 等源码为准（见 §0 的副本警告）。游戏侧语义均查 `E:\code\new\工程\共用游戏源码\ilspy\decomp\base`，并在条目里标明出处。
- 标注约定：**【确证】**= 读过源码逐行确认；**【推断】**= 由代码结构推出、未运行验证（报告里显式写"未验证"）。

---

## 0. 前置：仓库里有两套同名源码（避免引用错文件）

| 路径 | 是否参与编译 | 说明 |
|---|---|---|
| `Core\*.cs`、`Models\*.cs`、`UI\*.cs` … | 是 | 真源码：128 个 `.cs` / 38647 行（排除 `evidence`、`bin`、`release`） |
| `evidence\verify\repo-snapshot\Core__*.cs`、`evidence\verify\tdd-harness\{green,red}-src\Core\*.cs` | **否** | 门禁用的行为快照/红绿基线，行号与真源码**不一致**（例：`DataCollector.cs:43` 是真源码的 `WealthyPool`，`Core__DataCollector.cs:34` 才是副本） |

→ 本报告所有 `文件:行号` 均指真源码。**后续任何人引用证据时不要把 `evidence\` 里的副本当源码。**

另：源码是 **UTF-8 + LF 行尾（无 BOM）**，但本机 `pwsh` 的 `Get-Content` 会按系统 ANSI(936) 解码并且**不认裸 LF**，于是出现两个坑（实测）：① 中文注释显示成 `鐜嬪浗` 这类花屏；② **行号与编辑器/grep 不一致**——例如 `Core\TradeSimulationWorker.cs` 实际 549 行（原文 `LF=549, CRLF=0`），`Get-Content` 只数出 505 行；`Core\NationEngine.cs` 实际 1024 行，`Get-Content` 数出 964 行。**因此本报告所有行号一律以 `grep`/编辑器口径为准**（已逐条用 `Select-String` 复核）；后续接手者若用 `Get-Content` 取行号会得到系统性偏移，不要据此改代码。

---

## ① 数据流与线程图

### 1.1 主线程（`EconomyTickRunner.Update`，`EconomyModMain.cs:449-467`）

```
每帧
 ├─ PerfCounters.SampleFrame(Time.deltaTime)          :451   [常开，2 次字段写]
 ├─ try SpendingEngine.TickFrame()                    :453   [跨帧消费批次]
 ├─ try RoadBuilder.Tick()                            :456   [内部节流早退]
 └─ try { UpdateCore() } finally { SampleModFrame() } :465-466  ★只有 finally，没有 catch
      ├─ 首帧一次性：OnSaveLoaded 订阅 / PatchInstaller.InstallAll / CompatMode.Probe :472-493
      ├─ HUD 默认展开（一次）                          :497-501
      ├─ 快捷键（缓存 Enum.TryParse）                   :504-520
      ├─ NationEngine.TickNativePlacement              :523
      ├─ InheritanceEngine.Tick(Time.deltaTime)        :525  → 3s 全量存活扫描（分帧 cap）
      ├─ UnrestEngine.SustainRebelWars()               :527  [1s 节流]
      ├─ if (_cyclePending && TryConsume()) FinishCycle()          :530-534
      ├─ else if (_rtCyclePending && TryConsume()) 只刷 UI          :537-541
      ├─ else if (HasPendingResult()) _cyclePending = true（自愈）  :544-547
      ├─ if (AnnualPipeline.IsSettling) AnnualPipeline.Tick()      :550-553  ★裸调
      ├─ MemoryCleanupEngine.Tick(Time.deltaTime)                  :555
      ├─ EconomyUI.ApplySettlingState(IsSettling)                  :557
      ├─ 实时刷新节流块 → RealTimeRefresh()                        :568-589
      └─ 0.5s 门（:592-594）之后才是：
           ├─ 季度事件抽签 Date.getCurrentMonth + DecisionEvents.EvaluateQuarter :606-625
           ├─ 语言变化检测                                       :628-633
           ├─ World.world == null → 19 项 ClearWorldReferences 清单 :637-667
           └─ 年份变化 → RunOneCycle(currentYear)                :670-699
```

### 1.2 线程边界（唯一的跨线程点）

```
主线程 (Unity)
  DataCollector.Collect(...)                          DataCollector.cs:89-202
    ├─ TradeSimulationWorker.BeginCycle()             清 _collectActors/_collectKingdoms
    ├─ 遍历 World.world.units.units_only_alive        O(N)：只读 Unity 对象
    │    → TradeSimulationWorker.AddActor(wealth,kid,cid,jobCode)   ← 纯 struct
    ├─ 遍历 World.world.kingdoms                      → AddKingdom(id,name,pop,cap,cities,boats,LawMods)
    │                                                    ★LawMods 是"主线程读一次"的快照拷贝（:192-194）
    └─ TradeSimulationWorker.PostCycle(advanceCycle, complete)      :158-225
         ├─ guard: _posting || _computing || _activeWorkers>0 → false  :160
         ├─ SwapBuffers()：_collect ⇄ _compute          :161 / :318-322
         ├─ _generation++                               :162
         ├─ _computing=_posting=true; _activeWorkers++  :168-170
         └─ ThreadPool.QueueUserWorkItem ─────────────┐
                                                      │
后台线程 (ThreadPool)                                 ▼
  Compute(actors, kingdoms, idx)                      TradeSimulationWorker.cs:358-474
    ├─ 只读：ActorRecord{float,long,long,byte} + KingdomFacts{...,LawMods}
    ├─ 全局 sum / O(N log N) Gini（复用 _globalWealthScratch）
    ├─ 每王国 Accum（复用 _accScratch + _accPool 池）
    └─ res.Cities（本周期局部字典，随结果发布）
  lock(_lifecycleLock){ if (gen == _generation) _readyResult = r; }   :179-182
  finally{ if(!stale) _computing=false; if(stale) 清缓冲; _activeWorkers--; }  :197-211
                                                      │
主线程 (轮询)                                          ▼
  TryConsume()                                        :231-252
    ├─ guard: !_posting || _computing || _activeWorkers>0 → false
    ├─ lock: 取 _readyResult，_posting=false
    ├─ res==null → 同步兜底重算 Compute(...)           :246-249
    └─ Publish(res) → EconomyEngine.PublishResult → NameplateGdp.PublishCityGdp
```

**结论（Q1）**
- 交接结构 = 两个纯数据 `List<T>` 双缓冲（`_collectActors/_computeActors`、`_collectKingdoms/_computeKingdoms`）交换引用，**零拷贝零分配**（`SwapBuffers` `:318-322`）。
- 后台输入逐字段核对：`ActorRecord{Wealth:float, KingdomId:long, CityId:long, JobCode:byte}`（`:24-33`）、`KingdomFacts{Id,Name,Population,Capacity,Cities,Boats,LawMods}`（`:35-44`）。**没有任何 `Actor`/`Kingdom`/`City` 引用进入后台**；`LawMods` 是 struct 快照（`:43` 注释与 `:192-194` 采集点一致）→ 后台零字典访问，**这条是真的**。
- 唯一违规：`Compute` 里 `Mathf.Clamp01(ks.Gini)`（`:440`）——见缺陷 M6。
- 共享可变对象：`_accScratch/_accPool/_globalWealthScratch`（`:353-356`）是后台 `Compute` 独占的复用缓冲，主线程只在 `TrimMemory()`（`:515-541`，MemoryCleanupEngine 在 `IsBusy()==false` 时调用，`MemoryCleanupEngine.cs:73`）与 `ComputeAndConsumeSync`（`:286-307`，`_activeWorkers>0` 直接抛）里碰它 → **单飞语义成立**，未发现无锁跨线程读写。**【确证】**

### 1.3 年度数据链（后台结果 → 分帧收尾）

```
年份变化（0.5s 门）→ RunOneCycle(year)                 EconomyModMain.cs:702-716
   └─ _cyclePending = DataCollector.Collect()                    :709  → PostCycle(advance=true)
        ↓（后台完成）
TryConsume() 成功 → FinishCycle()                        :530-534 / :718-729
   └─ AnnualPipeline.Start(year)                                 AnnualPipeline.cs:70-80
        └─ 18 个阶段按帧预算推进（FrameBudgetMs=4，硬窗口 5000ms）
             WealthTax→…→Snapshot→Done；Snapshot 阶段调
             EconomyModMain.WriteCycleSnapshot(:86-133)：日志/History 快照/FlowTrend 采样/UI
```

实时刷新路径（`RealTimeRefresh` `:378-398`）复用之字形同一套：`Collect(applySideEffects:false, postCycle:false, maxUnits=budget)` → `PostCycle(advanceCycle:false)` → 主线程 `TryConsume` 后**只**刷 UI，不碰 `AnnualPipeline`。两条路径共用一个 worker 槽位。

---

## ② 缺陷清单

严重度定义：**高** = 本局功能永久失效/数据丢失；**中** = 特定场景数据错/无界增长；**低** = 隐患/契约问题。

### 高

#### H1 年度管线任一阶段抛异常 → 主循环永久瘫痪（不可自愈）
- 现象：某年收尾的某阶段抛一次未捕获异常后，模组在该世界**再也不工作**（年度停摆、实时刷新停摆、内存清理停摆、回主菜单也不清引用），且每帧重复抛异常刷日志。
- 证据（四处缺一不可）：
  - `EconomyModMain.cs:465` —— `try { UpdateCore(); } finally { … }`，**只有 finally，没有 catch**。
  - `EconomyModMain.cs:550-553` —— `AnnualPipeline.Tick()` 裸调，无 try。
  - `AnnualPipeline.cs:132` `RunStage(_cursor)` + `:137` `_cursor = (AnnualStage)((int)_cursor + 1)` —— **游标推进在阶段执行之后**，抛异常则游标不前进。
  - `AnnualPipeline.cs:258-266` 只有 `EconRework` 阶段自带 try/catch，其余 17 个阶段无保护。
- 后果链：`_cursor != Done` ⇒ `IsSettling` 永真（`:65`）⇒ ① 下帧继续在同一阶段抛（`:550`）⇒ ② `:555` 起的 MemoryCleanup / 实时刷新 / 年份检测 / `World.world==null` 清理全部被跳过 ⇒ ③ `RunOneCycle` 因 `IsSettling` 直接返回 false（`EconomyModMain.cs:705`）⇒ ④ 实时刷新被 `IsSettling` 挡住（`:391`）⇒ ⑤ 世界切换清理永远到不了 ⇒ **只有重启游戏**。
- 未做整体异常隔离的阶段实例（各阶段入口，逐个读过方法体，均无方法级 try/catch）：`DataCollector.ApplyWealthTax()`（`DataCollector.cs:219-311`）、`EconomyModMain.WriteCycleSnapshot()`（`:86-133`）。其余阶段是否 100% 不抛未逐一取证，但 H1 的机制与具体是哪个阶段无关。
- 【确证】机制；【推断】具体触发阶段（未运行，无法指认首个抛点）。

#### H2 后台工作项丢失 → `_computing` 永久为真，全局瘫痪且无看门狗
- 现象：线程池工作项若永不执行（线程池饥饿、第三方模组长时间占满工作线程、工作项被丢弃），`_computing` 永远停在 true。
- 证据：所有入口都被同一组标志挡住——
  - `TradeSimulationWorker.cs:160` `PostCycle`：`if (_posting || _computing || _activeWorkers>0) return false;`
  - `:233` `TryConsume` 同款 guard
  - `:255` `IsBusy()`、`:258` `HasPendingResult()`（后者还额外要求 `!_computing`，所以**自愈分支也救不了**）
  - 唯一强清是 `ClearWorldReferences()`（`:262-278`），但它靠主循环跑到 `EconomyModMain.cs:637` 才被调用——而 H1 已证明主循环可能走不到那里。
- 影响：年度周期、实时刷新、`MemoryCleanupEngine`（`MemoryCleanupEngine.cs:73` 同样 gate 在 `IsBusy()`）全部永久停摆；无超时、无计数、无日志。
- 【确证】代码机制；【推断】触发概率（低，但后果与 H1 同级）。

#### H3 旧档升级路径：法典进度被 `ResetAllEngines()` 抹掉
- 现象：用**旧版存档**（存档里没有 `ce_world_id` / `rb_world_id`）首次进入时，`NavigationSave` 判为"新世界"→ `ResetAllEngines()`，把刚由 `LawSave` 恢复的法典全部清空；金库/国策/政绩同理（它们本就没走兜底恢复）。
- 证据链：
  1. `PatchInstaller.cs:29` 先装 `LawSave`、`:30` 再装 `NationSave` → 同一个 `MapBox.finishingUpLoading` 上的两个 postfix，**按安装顺序执行** ⇒ `LawSave.LoadPostfix`（`LawSave.cs:68-106`，会从 `rb_law_*` 读回并 `RecomputeMods`）**先**跑。
  2. 随后 `NationSave.LoadWorldReady`（`NationSave.cs:222-279`）里 `worldId = PeekWorldId()`；旧档两个通道都没键 ⇒ `freshWorld = true`（`:257`）。
  3. 于是 `:262` `EconomyModMain.ResetAllEngines()` → `:72` `LawEngine.ResetAll()`（`LawEngine.cs:220` `_states.Clear()`）⇒ 步骤 1 的成果被清。
  4. 同一 try 块里只对 **历史/事件流** 做了旧档兜底（`:264` `RestoreHistAndStreamFallback(true,true)`），**法典/金库/国策没有任何兜底**。
- 影响：旧档升级用户，全王国法典/国策回默认；且因为新 ID 已写入，此后再读档也恢复不回来（已覆盖）。
- 【推断】执行顺序（Harmony postfix 依安装顺序执行是既有事实，但是我未实测该场景）——建议按 §③ 用一条日志实测确认。

### 中高

#### M1 存档写读不对称：4 类键"清零后旧值复活"
- 现象：把建筑全拆光 / 政绩记录清零 / 解除全部外交协定与好感后存档，读档后**全部回来**。
- 证据（写侧有条件，读侧无条件）：
  - 建筑：写 `NationSave.cs:118-125` `if (NationEngine._cityBuildings.Count > 0)`；读 `:429-442` 先 `Clear()` 再无条件 `data.get`。
  - 政绩：写 `:129-151` `if (rc > 0)`；读 `:445-490` 无条件。
  - 协定：写 `:154-161` `if (_pacts.Count > 0)`；读 `:493-507` 无条件。
  - 好感：写 `:162-169` `if (_goodwill.Count > 0)`；读 `:508-521` 无条件。
- 关键对照：**同一个文件**对政策槽已经专门修过这个坑——`:102-115` 注释"空槽写空串覆盖盘上旧值，防止…旧键复活已删槽位"。说明团队已知该失败模式，但只修了槽位这一处。
- 【确证】。

#### M2 存档膨胀：每国 45 个法典键 + 每国 1 条走势串 + 每城 2 键 + 无界累积的负债城市键
- 量级拆解（全部读过定义）：
  - 法典：**每王国每次保存**固定写 `LawKeys.Length`=28（`LawEngine.cs:55-63`）+ `PolicyKeys.Length`=16（`:108-114`）+ `LawStyle`=1 ⇒ **45 键/国**（`LawSave.cs:53-62`，对 `GameHelpers.KingdomSnapshot()` 里每个王国无条件写）。
  - 走势：`rb_flow_trend` **1 键/国**，环形 120 年（`FlowTrendService.cs:51`），格式 `年:税,贡,饷,它;`（`:212-227`）⇒ 满环约 **2.4 KB/国**（该文件 `:50` 自估"约 20 字节/年"）。每年每国 `WriteThrough`（`:201-209`）。
  - 城市：`rb_city_specialty` + `rb_city_specialty_v` = **2 键/城**（`CityEconomyData.cs:106/124`）。
  - **无界项**：`rb_nat_debt_city_<cityId>`（`NationDebt.cs:78-87`）——还清债务时写 **0 而不是删键**（`value > 0L ? value : 0L`），且城市 id 单调递增 ⇒ 历史上每一座欠过债的城市永久留一个键。同类"写 0 不删"的还有 `rb_nat_debt/arrears/pressure/royal_stock/good`（各 1 键/国，影响小）。
- 估算（K=50 国、C=100 城、无负债历史）：50×45 + 50×1 + 100×2 = **2450 键** + 约 **120 KB** 走势串（都在 `kingdom.data` / `city.data` 里随原版 JSON 序列化）。量级可接受，但 §③ 的"45 键无条件重写"是纯浪费。
- 【确证】键数与串格式；【推断】实际 KB（字符串长度取决于年份位数与流水位数）。

#### M3 版本迁移只有"版本号"没有"迁移代码"，且版本键挂在认领国上
- 证据：`SaveSchema.Version = 2`（`SaveSchema.cs:28`）；写侧仅 `NationSave.cs:99`，**且被 `:92` 的 `if (nation == null || nation.data == null || nationId == 0) return;` 挡住**（= 没认领国家就永远不写版本键）；读侧 `:395-403` 读出来只用于末尾日志 `:523`，**没有任何 `if (schemaVersion < N) { 迁移 }` 分支**。
- 失败模式（旧档兼容）：① 无认领国的世界 → 版本号缺失，无从判断档龄；② 旧档（v0/v1）→ 无迁移动作，行为等同"新世界"（见 H3）；③ 若将来真加迁移，宿主是"当时的认领国"，该国灭亡/换认领后版本信息随之漂移。
- 【确证】。

### 中

#### M4 `DamageTracker._prevHealth` / `_damage` 对"没钱的死者"永不清理（无界增长）
- 现象：会话内 `_prevHealth` 单调增长到"历史上出现过的全部文明单位数"。
- 证据：
  - `CheckActor` 对**每个**被扫到的文明单位写 `_prevHealth[id] = cur`（`DamageTracker.cs:67`）。
  - 清理只在 `InheritanceEngine.cs:224` `DamageTracker.Remove(id)`，而 `deadIds` 来自 `_records` 的键（`:210-211`），`_records` **只为有钱人建**（`:155-160`："无产者没有遗产可分 ⇒ 不建记录"）⇒ 穷死者永远不在 `deadIds` 里。
  - 穷人受伤会建 `_damage[victimId]`（`:96-129`）+ `_inactiveScans`，其自清逻辑（`:51-65`）要求该单位**仍被扫描**；单位一旦死亡就不再被扫 ⇒ 这两个字典也留尸。
  - 文件注释 `InheritanceEngine.cs:222-224` 声称"否则 `_prevHealth`/`_damage` 中自然死亡者的条目无限残留"——实际上只覆盖了**有遗产记录**的那部分，注释主张大于实现。
- 量级：`Dictionary<long,int>` 条目约 24 B + 桶 8 B；`_damage` 的每个内层 `Dictionary<long,float>` 对象 ≥ 200 B、最多 16 条。4.7 万单位世界里长期跑，穷死者累积到数千～数万条 → 首次约 0.3–1 MB，之后持续涨（`MemoryCleanupEngine` 的 Compact 只缩**容量**不删**条目**，`MemoryCleanupEngine.cs:148-155`）。
- 【确证】机制；【推断】量级。

#### M5 `_cyclePending` / `_rtCyclePending` 双标志 + 自愈分支可能把"实时周期"当年度周期消费
- 现象：若 `_posting==true` 而两个标志都为 false，`:544-547` 自愈会置 `_cyclePending=true`，于是下一次 `TryConsume` 走 `FinishCycle()` ⇒ `AnnualPipeline.Start(_pendingYear)`，`_pendingYear` 为 -1 时用"当前年份"（`:721`）⇒ **凭空多跑一年经济**（富豪税、消费、银行、金库结算各来一遍）。
- 静态可达性：正常路径两个标志都会置位；`ManualCollect`（`:344-361`）同步消费不留 `_posting`；世界失效分支 `:639-641` 清两标志 ⇒ 我**没有**找到必然触发的路径。
- 但结构脆弱：`_pendingYear` 与"这次结果是谁投的"没有绑定（后台结果 `CycleResult` 里也没有 `advanceCycle` 标记）。建议按 §③ 附带一行 `AdvanceCycle` 字段。
- 【推断】未验证。

#### M6 后台线程"绝不碰 Unity"契约被打破一处：`Mathf.Clamp01`
- 证据：`TradeSimulationWorker.cs:440` `float governanceBonus = 1f + (1f - Mathf.Clamp01(ks.Gini)) * 0.3f;`，位于 `Compute`（后台线程）。
- 该文件 `:12`/`:186`/`:330` 三处自述"后台线程绝不接触 Unity 对象/API"。
- 风险判定：**未确证**。本地反编译目录 `ilspy\decomp` **不含** `UnityEngine.CoreModule`（`Mathf.cs` 不在其中，只有游戏程序集），因此无法证实 `Mathf.Clamp01` 是否为纯托管实现。类型上它极可能是托管数学函数（不回调原生），实机风险低；但这是唯一一处违反自述契约的调用，改成 `Math.Clamp` 或手写 `<0?0:>1?1:v` 是零风险纯收益。
- 【推断】风险；【确证】该调用存在。

### 低

#### L1 世界切换清理清单不全（Q6 主答案）
`EconomyModMain.cs:637-667` 的 19 项清单覆盖了 `DataCollector`/`TradeSimulationWorker`/`GameHelpers`/`InheritanceEngine`/`SpendingEngine`/`EraEngine`/`SocialCrisisEngine`/`UnrestEngine`/`PopulationEngine`/`BankingEngine`/`NationPowerEngine`/`BankEngine`/`NationalMarket`/`MarketBoard`/`FlowTrendService`/`RulerEngine`/`AnnualEconomy`/`EventStreamService`。
**未覆盖**的静态 Unity 引用容器（逐个读过定义与清理函数）：

| 字段 | 位置 | 何时才清 |
|---|---|---|
| `PolicyEngine._cityPool` (List\<City\>) | `PolicyEngine.cs:36` | 只有 `PolicyEngine.Reset()`（`:39-43`）清；该 Reset **不在**清单里（只在 `ResetAllEngines` `:64`） |
| `NationEngine._actorPool/_cityPool/_poorPool` | `NationEngine.cs:84-85,865` | `NationEngine.Reset()`（`:185` 起）只清 `_slots/_cityBuildings/_buildReadyYear/_records/…`，**不碰**这三个池 |
| `DecisionEvents.Effects._capitalPool/_citizenPool` | `DecisionEvents.Effects.cs:276-277` | `DecisionEvents.Reset()`（`DecisionEvents.cs:233-244`）不清它们，且 Reset 不在清单里 |
| `LawAi._unitsBuf` (List\<Actor\>) | `LawAi.cs:202` | 无任何清理路径 |
| `CompatMetrics._ecCityPool` | `CompatMetrics.cs:414` | 无清理路径 |
| `NationPickWindow._rows/_sortPool` | `NationPickWindow.cs:35-36` | 依赖 `EconomyUI.OnWorldUnavailable()`（`:664`），未逐行确认 |
| `SpendingEngine._applyActors` | `SpendingEngine.cs:89` | 是 `DataCollector.WealthyPool` 的**别名**（`:68`），因此间接被清；但 `_applyActive` 标志跨世界残留 |

- 影响：这些都是"用前先 `Clear()`"的复用缓冲，**不会串档**（不会读到旧世界的对象去算钱），只影响**回主菜单期间**最多几百个 `Actor`/`City` 引用不能被回收。`_applyActive` 残留会让下一次 `TickFrame` 在已清空的缓冲上跑一次 `ApplySlice`（`:107` `_applyActors==null` 判空、`:117` 按 `Count` 循环 ⇒ 安全收尾）。
- 严重度定为**低**：内存驻留，非正确性。但若将来有人在这些池里"跨周期持有"，就会升级为串档 bug。
- 【确证】清单与各清理函数对照。

#### L2 实时刷新抢在年度检查之前（同一次 0.5s tick 内的优先级倒置）
- 证据：`EconomyModMain.cs:568-589`（实时刷新块）位于 `:592-594` 的 0.5s 年检门**之前**。若本次 tick 里 `RealTimeRefresh()` 刚投了周期（`:586`），紧接着的 `RunOneCycle`（`:709` → `DataCollector.Collect` → `:94` `IsBusy()`）就必然被拒，年度周期至少延后一个 0.5s 检查点。
- 影响：年度"准点性"丢失；实时刷新间隔下限 1s（`:434`）且随规模抬升（`:580-582`），所以**不会饿死**，只是年度边界抖动。
- 【确证】执行顺序。

#### L3 世界失效清理延迟最多 0.5s
- 证据：整段 `World.world == null` 清理（`:637-667`）在 0.5s 门之后（`:592-594`）。回主菜单后最多 0.5s 内，`UpdateCore` 仍在用 `World.world`（`AnnualPipeline.Tick`、`MemoryCleanupEngine` 等）继续跑。
- 影响：各引擎内部基本都有 `World.world == null` 早退或 try/catch，未发现必然崩溃；但这是"已经销毁的 Unity 对象还被碰 0.5s"的窗口。**【推断】** 未实测是否偶发 `MissingReferenceException`。

#### L4 世界身份缓存信号单一：`KingdomSnapshot` 有效性依赖 `MapStats` 对象引用
- 证据：`GameHelpers.cs:78` / `:338` 用 `ReferenceEquals(_kingdomSnapshotStats, WorldIdentity.GetMapStatsRef())`；而 `GetMapStatsRef()` 每次调用做一次反射 `FieldInfo.GetValue`（`WorldIdentity.cs:40`，FieldInfo 已缓存）。
- 影响：若某条路径"Kingdom 对象被替换但王国 Count 不变、且 MapStats 未换"，快照/索引会复用旧对象（`KingdomSnapshot` 返回旧 `Kingdom` 引用，`FindKingdom` 返回错对象）。显式失效点只有 `AnnualPipeline.Start`（`AnnualPipeline.cs:77`）与 `LoadWorldReady`（`NationSave.cs:247`）。
- 【推断】未找到实际触发路径。

#### L5 `SaveSchema.FixedKeys/KeyPrefixes` 是死清单且已过期；门禁的"读写对称"名不副实
- 证据：`SaveSchema.cs:129-153` 的 `FixedKeys` 与 `:156-161` 的 `KeyPrefixes` 在**全仓 0 处引用**（门禁 `tools/Test-SaveSchema.ps1` 用的是自己硬编码的 `$FrozenKeys/$AddedKeys/$AddedPrefixes`，见该脚本 `:25-35`）。而 `FixedKeys` 漏登了已定义并已使用的 7 个键：`NationDebt` / `NationDebtArrears` / `NationPressure` / `NationMonopoly` / `NationRoyalStock` / `NationRoyalGood`（`SaveSchema.cs:50-65`），`KeyPrefixes` 漏登 `NationDebtCityPrefix`（`:52`）。
- 另外门禁的"读写对称"只校验**全局** `.set(SaveSchema.` ≥ 8 处、`.get(SaveSchema.` ≥ 8 处（`Test-SaveSchema.ps1:80-83`），**并不逐键对称**；`NationDebt.cs:59/83` 还在调用点手工拼参数化键（`SaveSchema.NationDebtCityPrefix + cityId.ToString(...)`），违反 `SaveSchema.cs:17` 自己写的"参数化键必须走构造函数"（门禁正则只拦 `NationSlotPrefix`/`LawLevelPrefix`，`:90-93`）。
- 影响：键清单文档价值失真；"对称性"只有总量约束，M1 那类不对称因此漏网。
- 【确证】。

#### L6 性能仪器自身在年度边界做全量扫描 + 同步写盘
- 证据：`AnnualPipeline.Start` → `PerfCounters.BeginYear`（`AnnualPipeline.cs:79`）→ 若上一年 `EndYear` 置了 `_pendingWrite`（`PerfCounters.cs:99`），**在 BeginYear 里**执行 `WriteCapture()` + `WriteParity()`（`:66-71`）。`WriteParity` 对 `units_only_alive` 做**两遍**全量扫描（`:504-528`，第二遍逐个 `a.hasTrait(...)` × 8）；`WriteCapture` 里 `AppendVolume()` 再扫一遍单位/城市/王国并做反射（`:394-434`）；最后 `File.WriteAllText`（`:632-636`）**在主线程同步写盘**。
- 影响：只在 `perf_diagnostics_enabled=true` 时发生，但正好落在年度边界这一帧上——**开诊断本身会加重它要诊断的卡顿**。定位瓶颈时应视为噪声源。

### 说明：Q4 世界身份双通道的判定结论

- 通道 A：`MapStats.custom_data["ce_world_id"]`（`WorldIdentity.cs:17/102-111`）。**关键前置已确证**：`MapStats` 构造函数就调 `checkDefault()`，其中 `if (custom_data == null) custom_data = new SaveCustomData();`（decomp `MapStats.cs:304-307 / 323-326`）⇒ `map_stats.custom_data` **永不为 null**，通道 A 在"全新世界且还没建国"时也能写。
- 通道 B：王国 `data["rb_world_id"]`（`:19/128-145`），宿主是认领国或第一个王国 ⇒ **无王国世界写不进去**（`:113-124`），只能靠通道 A。
- 新世界会被判成读档吗？**未找到可达路径**：新地图在 `generateNewMap` 里执行 `map_stats = new MapStats()`（decomp `MapBox.cs:1037`）⇒ 全新 `custom_data`、无键；`WorldIdentity.GetOrCreateWorldId` 的 session 缓存回退分支（`:90`）会返回上一局 ID 这个隐患，已被 `LoadWorldReady` 的 `ResetSession()`（`NationSave.cs:260`，就在 `GetOrCreateWorldId` 之前）挡住。
- 读档会被判成新世界吗？**会，且是单向的主要风险**：两个通道都没键时（旧版存档 / 存档时世界上一个王国都没有 ⇒ 通道 B 缺失且通道 A 若因历史版本未写也缺失）⇒ 判新世界（`NationSave.cs:257-267`）⇒ `ResetAllEngines()` + 只兜底恢复 hist/ev_stream ⇒ **法典/金库/国策/政绩全丢**（这就是 H3）。
- 误判后果也有温和的一条：`EconomyModMain.cs:674-695` 的年份回退兜底使用同一信号（`:681` `currentYear<=1 && PeekWorldId()==null`），无键的**旧档**（年份>1）会落到 `:689` 的"读档兜底"分支 → 只 `InheritanceEngine.Reset()`，历史保留 ⇒ 这种情况下不会丢数据，行为可接受。

---

## ③ 最该先修 3 条

### 1）给年度管线与 `Update` 补异常隔离（修 H1，顺带堵住 H2 的恢复通道）
- 位置：`EconomyModMain.cs:465`（`try…finally` → `try…catch(Exception e){ log once; } finally {…}`）、`AnnualPipeline.cs:132-137`（`RunStage` 用 try/catch 包住，**失败也要推进游标**，并把失败阶段名 + 异常记进 `PerfDiagnostics`）。
- 验收：任意阶段抛异常后（可临时注入一个 `throw new Exception("probe")` 到 `DataCollector.ApplyWealthTax` 入口），游戏继续跑、年度继续走、日志有一次性 `stage X failed` 记录、`IsSettling` 能回到 false。
- 理由：这是唯一一条"一次异常让整个模组在此世界永久死掉"的路径，且它同时封死了世界切换清理（H1 ⑤），修它收益最大、改动最小。

### 2）给后台周期加看门狗（修 H2）
- 位置：`TradeSimulationWorker.cs`。建议加 `_postStartedTicks`（`PostCycle` 里记 `Stopwatch.GetTimestamp()`）+ 在 `IsBusy()`/`TryConsume()` 里判"超过 N 秒仍在算" ⇒ 强制作废本代（`_generation++`、`_computing=_posting=false`、`_workerError="timeout"`），让现有兜底路径（`TryConsume` 的 `:246-249` 同步重算）接管。
- 验收：把 `Compute` 人为 `Thread.Sleep(20000)` 一次，模组在 N 秒后自行恢复（年度继续、`HasPendingResult` 能正常返回）。
- 理由：H1 修好后，`_computing` 卡死就是剩下的唯一"永久失效"入口；而它现在连日志都没有，现场无法定位。

### 3）旧档识别与法典顺序（修 H3 + 明确 M3）
- 最小改法（不动存档键）：在 `NationSave.LoadWorldReady` 的 `freshWorld` 分支里，`ResetAllEngines()` **之后**再补一次 `LawSave.LoadPostfix()`（或把 `LawEngine` 排除在新世界 reset 之外并单独判"本世界是否已有 `rb_law_*` 键"）。同时把 `rb_schema_ver` 的宿主从"认领国"改为"历史宿主"（`histHost`，`NationSave.cs:76-90` 已有该对象），让无认领国世界也能记档龄。
- 验收：造一个删掉 `ce_world_id`/`rb_world_id`、但保留 `rb_law_law_*` 的旧档，进游戏后日志应显示"法典由王国 data 键恢复（旧档兜底）"，且面板里法典档位非默认。
- 理由：H3 是**唯一正在发生的数据丢失**（旧档用户每进一次丢一次），且 M1/M3 的修法（写空串覆盖 / 版本键换宿主）会顺手把这一片理顺。

---

## 附录 A：Q5 Top5 热路径与量级依据

假设：N = `units_only_alive` 数（配置熔断阈值 2000，`UnrestConfig.cs:222`；实时预算 2000，`:225`）、K = 王国数（取 50）、C = 城市数（取 100）、游戏年（加速时约 2–10 s 现实时间）。

| # | 热路径 | 位置 | 频次 | 量级依据 | 线程 |
|---|---|---|---|---|---|
| 1 | `DataCollector.Collect` 全量采集 | `DataCollector.cs:89-202` | 每游戏年 + 每次实时刷新（间隔 = `max(RealTimeInterval, N×0.0025s, 1s)`，`EconomyModMain.cs:577-582`） | 每单位：`IsCivilizedActor`(2 属性读) + `TryGetWealth` + `JobCodeOf`(字典查 `job.id`) + `AddActor`(24B struct 拷贝) + `UpdateTopRich`(大概率 `:316` 早退) + `WealthyPool` 条件加 ⇒ 估 0.2–0.5 µs/单位 ⇒ **N=2000 约 0.4–1.0 ms/次**；年度路径另加 `PayWage`（`:154`） | 主线程 |
| 2 | `InheritanceEngine` 3 秒全量扫描 | `InheritanceEngine.cs:68-119`、`:123-169`（`ScanActor`）、`:175-230`（`CompleteWindow`） | 每 3 s 一次全量复活扫描，单帧 cap = `InheritanceScanPerFrame`（`:106`），窗口末尾 `CompleteWindow` 再补扫 + 死亡判定 | 每单位：`IsCivilizedActor` + Dictionary 写 `_aliveMap` + `DamageTracker.CheckActor`（`getHealth()` + `_prevHealth` 读写）；每 20 次扫描刷新亲属缓存（`:145-151`，注释自认"继承窗最贵的一段"）⇒ 与 #1 同量级但**每 3 秒**就有一次 | 主线程 |
| 3 | 后台 `Compute`（含基尼排序） | `TradeSimulationWorker.cs:358-474`、`:481-495` | 每次采集提交一次 | 主遍历 O(N) + 全局基尼 `wealths.Sort()` O(N log N)（`:485`）+ 每王国 `a.Wealths.Sort()` O(m log m)（`:434`）；`_globalWealthScratch.Capacity = actors.Count`（`:374`）。N=4.7 万时是**后台**最大的单项 CPU | 后台 |
| 4 | 存档写盘前缀 | `NationSave.SavePrefix` `:58-186` + `LawSave.SavePrefix` `:48-65` + `FlowTrendService.WriteThrough` `:201-209` + `CityEconomyData.cs:106/124` | 每次保存一次（同步，Harmony prefix） | K=50/C=100 ⇒ 约 50×45 + 100×2 ≈ **2450 次 `data.set`** + 50 次 `LawEngine.Get` + 120 KB 字符串（走势）+ `StringBuilder` 拼接 ⇒ **保存瞬间的主线程峰值**（见 M2） | 主线程 |
| 5 | 实时刷新 `PostCycle` 结果发布 | `EconomyEngine.PublishResult` `:53-123` | 每次实时刷新结果被消费时 | 每王国 `new KingdomStats{...}`（`:65-74`）⇒ **K 次托管分配/次**；`LawEngine.GetMods` 每王国一次（`:76`）；`CompatMode.Active` 时再叠一轮字典遍历（`:85-117`）；`NameplateGdp.PublishCityGdp`（`:121`） | 主线程 |

补充基线（可忽略但列明）：每帧 `Update` 的固定开销 ≈ `SampleFrame`(2 写) + `TickFrame`(1 判) + `RoadBuilder.Tick`(时间戳比较早退) + 快捷键(1 次 ordinal 字符串比较) + `Input.GetKeyDown` + 2 个引擎 Tick + `TryConsume`/`HasPendingResult`(2 判) + `MemoryCleanupEngine.Tick`(Stopwatch + 1 次属性读) ⇒ **< 10 µs/帧**。每 0.5 s 的 `GetCurrentGameYear()` 是**反射 `MethodInfo.Invoke`**（`EconomyModMain.cs:330`，返回值装箱）⇒ 约 1–3 µs/次，可忽略。

**仪器可用性评估（Q5 前半）**：`PerfCounters` 采集的东西够用、但有两处坑：① `PerfCounters.IsEnabled` 与 `PerfDiagnostics.IsEnabled` 读同一个配置（`:58` / `PerfDiagnostics.cs:42`），且 `SampleFrame` 即使关闭也仍写 2 个字段（`:105-106`）；② 开诊断会在年度边界引入 **3 遍全量扫描 + 2 次同步写盘**（L6），测卡顿时必须把这部分算作仪器开销。可定位的维度：`ModFrameP50/P95/Max`、`Worst1..5{GameMs,OurMs,StallMs,GC0/1/2,Stage}`、`SlowFrameContexts`（`stage:N` / `fullscan:*` / `idle`，`ContextId()` `:375-393`）、`Counters/Peaks`、`SubStagesMs`、`Stages[]`（来自 `PerfDiagnostics.StageStats`）。

**`MemoryCleanupEngine` 实际回收什么（Q5 中段）**：**只缩容量，不删数据**。`TrimMemory` 只对 `Capacity > 4096 && Capacity > Count*4` 的 List 调 `TrimExcess`（`TradeSimulationWorker.cs:499-511`，同样的模板复制在 `DataCollector.cs:368-380`、`InheritanceEngine`、`DamageTracker`），字典则整表重建换引用（`MemoryCleanupEngine.cs:148-155`，门槛 ≥4096 条）。唯一的 `System.GC.Collect()` 在 `:103`（全项目唯一 GC 入口，配置 `MemoryCleanupForceGc`）。所以它**不会**解决 M4 那类"条目无界增长"——只把空桶还回去。

---

## 附录 B：已验证 / 未验证清单

**已确证（读过源码逐行）**
- 双缓冲交换与 `_generation` 单飞机制；`LawMods` 确为 struct 快照；后台输入无 Unity 引用（§1.2）。
- `Update` 的 `try…finally` 无 catch、`AnnualPipeline.Tick` 裸调、游标在阶段之后推进（H1）。
- 所有 worker 入口被 `_computing` gate 且无超时（H2）。
- 存档 4 类键写侧 `if(count>0)` / 读侧无条件（M1）；政策槽的对照修法（`:102-115`）。
- 45 键/国、2 键/城、走势 120 年、`rb_nat_debt_city_*` 写 0 不删（M2）。
- 版本键只有写读、无迁移分支，且宿主为认领国（M3）。
- `DamageTracker` 清理只覆盖有遗产记录者（M4）。
- 世界切换清单缺项逐条对照（L1）。
- `Mathf.Clamp01` 在后台调用（M6 的存在性）。
- `SaveSchema.FixedKeys/KeyPrefixes` 零引用 + 漏登 7 键 + 门禁只查总量（L5）。
- 游戏侧：`MapStats` 构造函数创建 `custom_data`（decomp `MapStats.cs:304-326`）；新地图 `new MapStats()`（`MapBox.cs:1037`）；`finishingUpLoading` 在读档与新地图两条链上都会触发（`SaveManager.cs:1081`、`MapBox.cs:1085`）；`saveWorldToDirectory(string pFolder, bool pCompress=true, bool pCheckFolder=true) → SavedMap`（`SaveManager.cs:85`）与 `SavePostfixSidecar(string, SavedMap)` 签名匹配。

**未验证 / 推断（已在正文标注）**
- H1 的首个真实抛点（哪个阶段最先炸）——需注入或实机日志确认。
- H3 的 Harmony postfix 执行顺序**在实机上**的效果——静态顺序明确，但未跑。
- M4 的字节量级、M2 的实际存档增量 KB。
- M6 中 `Mathf.Clamp01` 是否为纯托管——**本地反编译目录没有 `UnityEngine.CoreModule`，查不到**，故不作断言。
- M5 的自愈误消费是否可达。
- L1 中 `NationPickWindow` 两个池是否被 `EconomyUI.OnWorldUnavailable()` 间接清理。
- L3 的偶发 `MissingReferenceException`。

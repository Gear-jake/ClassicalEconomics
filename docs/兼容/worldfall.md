# Worldfall 兼容性侦察（只读）

> 侦察对象：`Worldfall.dll`（273,133,056 B，无源码）+ 两个配套模组。本文全部结论来自 .NET 元数据解析与可读源码，**未运行游戏**。

## 0. 对象与版本证据

| 项 | 值 | 来源 |
|---|---|---|
| 模组 GUID | `s3cond2.worldfall` | `3814551764/mod.json` |
| mod.json 版本 | 0.9.10 | 同上 |
| 程序集版本 | `Worldfall, Version=1.0.0.0` | PE/Assembly 表 |
| pack 要求版本 | `worldfall: 0.9.8.9` | `3841943922/Worldfall/worldfall.json` |
| 类型/方法/字段 | TypeDef 4363（public 490 / internal 733 / 嵌套 3140）、MethodDef 33950、Field 46574、Property 2763、MemberRef 18394 | `#~` 表 |
| 方法可访问性 | public 11434、private 15108、internal 7384、protected 24 | MethodDef.Flags |
| 外部依赖 | `NeoModLoader`、`Assembly-CSharp`、`MonoMod.RuntimeDetour`、`Newtonsoft.Json`、`Facepunch.Steamworks`、`FMODUnity`、Unity 各模块 | AssemblyRef（22 个） |

**版本口径有三套**（0.9.10 / 1.0.0.0 / 0.9.8.9），做兼容判断一律以**运行期反射探测**为准，不要拿版本号分支。

命名空间分布：`FirstPerson` 398、`FirstPerson.Core` 398、`FirstPerson.Towns` 163、`WorldSim.Terrain` 77、`FirstPerson.WorldLand` 52、`FirstPerson.Gpu` 40、`FirstPerson.Net` 32、`FirstPerson.OneWorld` 13、`FirstPerson.Vr` 6、`FirstPerson.Islands` 6、`FirstPerson.Pad` 5、`WorldSim` 7、`Worldfall` 2、`WorldfallNml` 1。

## 1. API 面

### 1.1 可访问性的真实形状（最容易被误判的一点）

它不是「internal 类型 + 全私有成员」也不是「干净公开 API」，而是：

- **少数承载状态的类型是 public**：`FirstPerson.WorldBoxMod`（`UnityEngine.MonoBehaviour`）、`FirstPerson.Core.Vec3`/`MeshInstance`/`MeshModel`、`WorldSim.*` 大部分。
- **玩法子系统几乎全是 internal 类型，但成员大量 public**：`FirstPerson.Hud`（pubM=30 / 其它 1147）、`FirstPerson.Economy`（pubM=62 / 其它 25）、`FirstPerson.PossessionHooks`（pubF=53 / pubM=27）、`FirstPerson.Settings`（pubF=142）、`FirstPerson.Packs`（pubF=18 / pubM=34）。

含义：**编译期引用不了**（internal 类型），但 `Assembly.GetType(...)` + `BindingFlags.Public|Static`（成员是 public）或 `|NonPublic` 都能取到。Harmony 打 internal 类的方法也没有障碍。

### 1.2 附身状态

| 类型 | 可见性 | 关键成员 |
|---|---|---|
| `FirstPerson.WorldBoxMod` | **public** MonoBehaviour | 实例属性 `IsFirstPerson`、`GodShown`、`Diving`、`AnyMenuOpen`、`Host`(Actor)、`View`(有 `X`/`Y` 字段)、`Shown`（帧投影对象）、`SceneTerrain`；静态 `Instance` |
| `FirstPerson.Possess` | internal | `CanJumpTo(1)`、`JumpTo(1)`、`Swap(1)`、`Keep(1)`、`PossessedLeft(1)`、`Release(1)`；字段 `KeepEnabled`、`Hold`、`_kept` |
| `FirstPerson.PossessionHooks` | internal | `Install()`、`MoveKeys()`、`get_Installed/get_Error`；public 静态字段 `Active`、`Frozen`、`AutoInput`、`AimPoint`、`KeysTaken`、`ScriptedInput/ScriptedRun/ScriptedJump/ScriptedSteal`、`RunFactor/WalkFactor`、`Walking`、`Crouched`、`Glider`；`get_Running/get_Velocity/get_FallHooked/get_Jump/get_Leaping/get_Dashing/get_Gliding/get_Sliding` |
| `FirstPerson.PossessionCombat` | internal | `Install(1)`、`InFirstPerson(1)`、`Attack(1)`、`AttackLeft(2)`、`AttackRight(2)`、`SwingHit(3)`、`Punch(3)`、`BareDamage(1)`、`MakeStunned(2)`、`ReachFor(2)` |
| `FirstPerson.Hijack` | internal | `Active`、`IsYours(2)`、`CanTake(3)`、`WhyNot(3)`、`Take(5)`、`PutOff(3)`、`SendHome(1)`、`LetGoAboard(1)`（夺船/夺骑乘） |

不确定项：`Possess.JumpTo/Release` 是否可从外部安全调用（无 public 入口、无文档），以及附身后原 Actor 是否仍挂在原王国，二进制无法判定。

### 1.3 HUD 绘制

`FirstPerson.Hud`（internal，`.ctor(1)` public，其余 1147 个非 public）。

- **public 方法（30）**：`Draw(2)`、`DrawCityBoard(2)`、`DrawBoard(3)`、`DrawTalk(3)`、`DrawNaming(1)`、`DrawHeirs(1)`、`DrawFade(1)`、`DrawCouncil()`、`DrawFamilyMap()`、`DrawFavorites()`、`DrawFly(9)`、`DrawGodToast(2)`、`DrawGodLabel(2)`、`DrawCraftPanel()`、`DrawJournal()`、`DrawLordView()`、`DrawObelisk()`、`DrawPacksWindow()`、`DrawScene()`、`DrawSettings(2)`、`DrawShipsPage()`、`DrawShop(1)`、`DrawSoldierMap()`、`DrawWarMap()`、`DrawWarMarks(2)`、`DrawWorldNews()`。
- **非 public 底层件**：`DrawFrame(3)`、`DrawOverlay(4)`、`DrawInfo(3)`、`DrawCrosshair(3)`、`DrawHealth(2)`、`DrawSpeechBubble(2)`、`DrawConversation(2)`、`Cell(10)`、`LandBand(9)`、`CommandLine(5)`、`Text(4)`、`Pill(5)`、`Fill(2)`、`IconOf(1)`、`ResourceIcon(1)`、`NiceName(1)`、`FrameMesh()`、`DrawArmyJobRows(5)`、`Sgt*`（军令面板一族）。
- `FirstPerson.HudFontHeal`（internal）：`Every`、`HealGap`、`Charset`、`Tick()`、`Broken(1)`、`Heal(2)`、`OnRebuilt(1)` —— **它自管字体图集并按缺字重建**。

对绘制的直接推论：Worldfall 用 IMGUI（`OnGUI`）画 3D 画面，深度 `GUI.depth = -1000`（见 §2.1 实证）。要叠在它上面必须 `depth < -1000`。

### 1.4 输入

| 类型 | 可见性 | 关键成员 |
|---|---|---|
| `FirstPerson.PlayInput` | internal | `GetKey/GetKeyDown/GetKeyUp`、`RawKey/AnyDown`、`Inject(2)`、`Masked(1)`、`Virtually(2)`、`RealMouse`、`PhysKey*`；public 字段 `HeldBack`、`HeldBack2`、`LeftHeldBack` |
| `FirstPerson.KeyBinds` | internal | `Map(1)`、`Set(3)`、`Bound(1)`、`Default(1)`、`Live(1)`、`Rows`、`Cap(1/2)`、`KeyName(1)`、`HelpKeys(1)`、`Hotbar18()`、`Load()/Save()`、`BeginCapture(1)/EndCapture()`；public 字段 `Groups`、`Rows`、`Changed`、`Capturing`、`CaptureEndedFrame` |
| `FirstPerson.Settings` | internal | 142 个 public 字段（`EyeHeight`、`FieldOfView`、`MouseSensitivity`、`Resolution`、`DrawDistance`、`ScreenShake`、`ToggleSprint`、`ToggleGuard`、`TimeMode`、`Years`、`DayMinutes`、`Lives`、`Palette`、`GodSwitches`、`RunSpeed`、`ShowBody`）+ `Save()/Load()/SaveFile()/Whole(1)/IsOn(1)` |

输入是**全量接管**的：它不走 `UnityEngine.Input`，而是 `PlayInput` 统一代理并支持 `Inject`（可注入按键，含测试用 `TestPress/TestDown`）。我们的按键若要在 3D 里生效，应判 `PlayInput.Masked(...)` 避免与它的绑定抢键。

### 1.5 时间推进

| 类型 | 可见性 | 关键成员 |
|---|---|---|
| `FirstPerson.GameClock` | internal | `Update(1)`、`Tick()`、`Restore()`、`get_Active`、`get_EffectsPaused`；字段 `MinStep`、`MaxStep`、`_ownStep`、`_step` |
| `FirstPerson.WorldSteps` | internal | **`GameIlBytes`**、`_installed/_tried/_skip/_double/_parity`、`skip/double`、`get_Active`、`get_DrawOnly`、`BeginFrame(1)`、`EnsureInstalled()`、`Install()`、`CheckMainSimulationUpdate(1)` |
| `FirstPerson.WorldStepClock` | internal | 时钟骨架 |
| `FirstPerson.WorldLand.WfClock` | internal | `get_Sim`、`get_Life`、`get_WorldPerSim`、`get_LifePerWorld`、`AtLeast(2)`、`Tick(1)`、`KeepPace()`、`Crossed(2)`、`Jump(3)`、`TimeScale()`、`Sync()`、`LifeOf(2)`、`Status()` |
| `FirstPerson.WorldLand.CrossClock` | internal | `Leave()`、`WorldSince(1)`、`Raise(1)`、`Arrive(2)`、`SetAge(1)`（跨世界年龄对齐） |
| `FirstPerson.Core.WorldClockTimers` | internal | `Matches(3)`、`LifeRate(1)`、`Rescaled(4)`、`AgeYears(1)`、`AgeField(2)`；字段 `Decisions`、`Constants`、`AllianceMemberYears`、`LifeStatuses` |
| `FirstPerson.Towns.Calendar` | internal | `get_WorldTime/Day/Year/BillDay/TimeOfDay/SkyClock/Season/SeasonProgress/SinceDawn`、`SeasonOf(3)`、`FirstDayOfNext(1)`、`Tick()`、`Hold()`、`SetHour(1)`、`add_Dawn/remove_Dawn`、`add_BillDawn`；字段 `DaysPerSeason`、`DaysPerYear`、`DawnAt` |

**关键**：`WorldSteps.GameIlBytes` + `Detour`（§1.9）说明它直接改写主模拟的 IL/机器码来换步进节奏。我们任何挂在年度/帧推进上的逻辑都必须假定「主模拟 Update 可能被它替换过」。

### 1.6 单位控制

| 类型 | 可见性 | 关键成员 |
|---|---|---|
| `FirstPerson.Command` | internal | 轮盘/指令：`Begin(1)`、`Close()`、`Say(1)`、`RoleOf(1)`、`CaptainOrders()`、`BandsOf(2)`、`BandMen(2)`、`FindGroups(2)`、`PickedNumbers()`、`Claims(1)`、`PointedAt(5)`、`Refresh(2)`；public 字段 `Cell`、`Captain`、`ArmyCard`、`AimActor`、`Message`、`Pressing` |
| `FirstPerson.ICommandBands` | internal 接口 | `Exists(1)`、`MenOf(1)`、`FlagOf(1)`、`BandOf(1)`、`NameOf(1)` —— 军团数据的外部接入口 |
| `FirstPerson.Towns.KingOrders` | internal | 国王命令：`Choices(2)`、`Menu(1)`、`WorkMenu(1)`、`SetJob(3)`、`DoJob(3)`、`Enlist(1)`、`DoEnlist(1)`、`Follow(1)`、`DoFollow(2)`、`Gold(1)`、`DoGold(5)`、`ExileAsk(1)`、`SaveExiles(1)`、`Cap(1)` |
| `FirstPerson.Towns.Crown` | internal | `Update(2)`、`CommandsArmy(1)`、`OnBodyDying(1)`、`OnBodyDied(2)` |
| `FirstPerson.Towns.Village` | internal | `Found(3)`、`FoundSay(1)`、`Seat(2)`、`Tick(2)`、`CityById(1)`、`ActorById(1)`、`CanFound(1)`、`GrowAHouse(1)`、`HallLevel(1)`、`MirrorBorders()` |
| `FirstPerson.Towns.KingSettlers` | internal | `Price(1)`、`Treasury(1)`、`Pay(3)`、`WhyNot(2)`、`SendFor(6/8)`、`Begin(3)`、`Cancel(1)`、`UpkeepJoiners(1)`（花钱拓殖） |
| `FirstPerson.Towns.ArmyQuests` / `Rebellion` / `Raiders` / `Threats` | internal | 军团任务、叛乱、掠夺者 |

### 1.7 存档

| 类型 | 可见性 | 关键成员 |
|---|---|---|
| `FirstPerson.FirstPersonSave` | internal | `Update(1)`、`Hook()`、`OnLoaded()`、`FollowGameSave()`、`SaveNow(4)`、`AutoSaveAsMap()`、`Resume(1)`、`ResumeIndoors(1)`、`FreeSlotPath(1)`、`SameWorld(2)`、`Trim(1)`、`InValue(1)`、`NoteYou(2)`；字段 `Suppressed`、`PlayerKey`、`InKey`、`_slotPath`、`Saves`、`Restores`、`LastPath` |
| `FirstPerson.WorldLand.WfSave` | internal | `Install()`、`CurrentWorldToSavedMap()`、`Before()`；字段 `_installed`、`Saves`、`Hooked` |
| `FirstPerson.Settings` | internal | `Save()/Load()/SaveFile()`/`FilePath`/`BackupPath` |
| `FirstPerson.Towns.Items` | internal | `Write(2)`/`Read(1)`/`Give(3)`/`Take(3)`（物品表序列化） |

它是**自己一套 slot 文件**（`SaveNow` + `SlotPath` + `AutoSaveAsMap`），不是写进原版地图存档的字段。我们有自己的 envelope，两套互不覆盖，但「读档后 3D 状态是否恢复」由它 `Resume/ResumeIndoors` 决定。

### 1.8 意外发现：它自带一整套经济/法律/地产/雇工

这直接决定第 3 节的接入方式——**不要另起一套。**

| 类型 | 关键成员 |
|---|---|
| `FirstPerson.Economy`（internal，pubM=62） | `Money(1)`、`Treasury(1)`、`Deposit(2)`、`Pay(4)`、`PayOut(4)`、`CanPay(2)`、`Spendable(1)`、`PriceOf(1)`、`Markup(1)`、`BuyPrice(3)`、`SellPrice(3)`、`ItemPrice(2/3)`、`StockFactor(2)`、`SizeFactor(1)`、`HandToStores(3)`、`QuoteSale(3)`、`SellToStores(5)`、`Hire(4)`、`HirelingOf(1)`、`CanHire(3)`、`Dismiss(3)`、`Armory(2)`、`Equip(4)`、`SaveHireling(2)`、`RebuildHirelings(1)`、`Debts/Owed/OwedTo/DebtCap/AddDebt/RepayDebts/PassDebts`、`TaxADay(1)`、`CrownRateOf(1)`、`CrownOffer(3)`、`Protect(3)`、`ProtectionFee(2)` |
| 同上 public 常量 | `MaxHirelings`、`ThreatRange`、`DebtDays`、`TaxPerHead`、`DebtCapLeast/Most`、`CrownRate`、`GreedyCrownRate`、`StockEmpty`、`StockGlut`、`TownFloor`、`DebtKey`、`TaxDayKey`、`TaxGoldKey` |
| `FirstPerson.Towns.Taxes` | public 字段 `LocalKey`、`TributeKey`、`StepNames`、`NormalStep`；方法 `StepOf(2)`、`IsSet(2)`、`SetStep(4)`、`RateOf(2)`、`Apply(1)`、`Install()`、`PaidTax(3)`、`Payday(3)`、`OnDawn(1)`、`Due(1)`；**私有 `Rates`、`_apply`、`GameIlBytes`、`_installed`、`_hooked`** |
| `FirstPerson.Towns.Market` | `BuyMarkup(1)`、`SellMarkup(1)`、`BuyPrice(3)`、`SellPrice(3)`、`StandingBuy(2)`、`StandingSell(2)`、`Keeper(1)`、`IsKeeper(1)`、`BoardBonus(4)`、`BoardHandedIn(4)`、`AtPost(1)`、`KeeperAtCounter(3)`；public 字段 `CostWood/CostStone/CostGold`、`HoldRadius`、`CounterDepth` |
| `FirstPerson.Towns.Ledger` | 3D 里的「账房/议事厅」窗口：`Show(1)`、`Close()`、`Update(1)`、`RoomPrompt(1)`、`IsHall(1)`、`Near(2)`、`TownOf(1)`、`Find(1)`；public 字段 `Open`、`Hall`、`Royal`、`Title`、`Search`、`Scroll`、`Offices`、`People` |
| `FirstPerson.Towns.TownStores` | `MoveGold(4)`、`Move(3)`、`Show(2)`、`RoleIn(2)`、`RuledAt(2)`、`Rules(2)`、`PurseMost`、`Goods` |
| `FirstPerson.Towns.Estate` | 地产：`PriceOf(2/3)`、`Set(3)`、`Limit(2)`、`Yours(3)`、`WhyNot(5)`、`Held(1)`、`OwnerOf(1)`、`FootprintHeld(2)`、`FootprintYours(4)`、`OfOwner(1)`、`AwaitingHeir` |
| `FirstPerson.Towns.Contracts` / `ContractsTalk` | 契约/悬赏（`OnKill(2)`、`Journal(1)`） |
| `FirstPerson.Law` | 犯罪与司法：`ArsonSeen`、`BreakIn`、`BountyOn(2)`、`WantedIn(2)`、`FinePrompt(2)`、`PayOnSpot(3)`、`TyrannyCost(1)`、`AboveLaw(8)`；public 字段 `BreakInFine`、`ArsonFine`、`MurderFine`、`TheftFine`、`AssaultFine`、`ShipTheftFine`、`LastTyranny` |

`FirstPerson.Towns.Prices` 在元数据里**没有任何成员**（0 字段 0 方法）——价格公式实现无法从二进制读出，只能实测。

### 1.9 它的打补丁机制：手写机器码 Detour，不是 Harmony

- `FirstPerson.Detour`（internal，pubM=7）：public `Apply(2)`、`Undo(1)`、`Target(1)`、`ReplacedName(1)`、`Describe()`、`Begin()`、`End()`；字段 `Platform`、`Hooker`、`HookerName`；私有 `X64Jump(1)`、`Arm64Jump(1)`、`NativeStart(1)`、`Write(2)`、`VirtualProtect(4)`、`FlushInstructionCache(3)`、`PageSize()`、`Uname(2)`、`MarkerPath()`、`LinuxUnprotect/MacProtect`。
- AssemblyRef 里只有 `MonoMod.RuntimeDetour`（没有 `0Harmony`）。
- 全库遍布 `X.Install()` 模式：`PossessionCombat.Install(1)`、`PossessionHooks.Install()`、`Taxes.Install()`、`WfSave.Install()`、`LandScars.Install()`、`SpatialHooks`、`WorldSteps.EnsureInstalled()`。

结论：**它替换方法入口是靠跳转指令 + 重写 IL**，与 Harmony（也是 detour 但有自己的 patch 链与优先级）共用同一方法时，**谁后装谁生效**，且它 `Write` 的是原始字节，会把 Harmony 的 patch 头一起盖掉。

## 2. 数据接入点（把经济数据显示到 3D HUD）

### 2.1 已实证的挂法：Combat Gods 的 `Code/Compat/Worldfall3D*.cs`

工作坊 `3819684072`（Combat Gods / Sakuga）**已经写好了对 Worldfall 的反射兼容层**，可直接照抄骨架：

- `Worldfall3D.cs`：`asm.GetType("FirstPerson.WorldBoxMod")` → 静态属性 `Instance` → 实例属性 `IsFirstPerson`、`GodShown`、`Diving`、`AnyMenuOpen`、`Host`、`View`；`Active = (fp || god) && !diving`，**按帧缓存**（`Time.frameCount`）。
- `Worldfall3DOverlay.cs`：`OnGUI` + `GUI.depth = -1001`（注释原文：*over Worldfall's picture, which it draws at -1000*），`Event.current.type != Repaint` 直接返回；然后 `Shown` → `Project(x, y, z, 0, 0, 0)`（6 参，返回 bool，回填 `args[3]=列, args[4]=行, args[5]=深度`）× `Screen.width/Width`、`Screen.height/Height`；`SceneTerrain.SampleHeight(fx, fy)` 取地面高度；按深度从远到近排序绘制。

即：**它没有暴露注册式的 HUD 接口，但它暴露了完整的「世界坐标 → 屏幕像素」投影**，而绘制走的是 IMGUI 深层。这就是最可行的挂法。

### 2.2 三种挂法对比

| 方案 | 可行性 | 代价/风险 | 结论 |
|---|---|---|---|
| **A. 反射 + 自建 OnGUI 层**（`GUI.depth ≤ -1002`） | 高，已实证 | 不依赖它的类；只需 `WorldBoxMod` 的 6 个属性稳定 | **首选** |
| B. Harmony patch `Hud.DrawFrame(3)` 后置插入 | 中 | 私有方法、每帧调用、签名易变；与它的 Detour 抢同一方法 | 仅在必须与其字体/世界缩放同层时用 |
| C. 它自己暴露接口 | 无 | 没有「HUD 注册表」「经济数据源」之类的公开契约 | 不成立（`Packs` 有 pack 注册，但那是模型包，不是 HUD） |

### 2.3 推荐的接入形状

1. **状态判定**：每帧一次 `Active`（同 §2.1），失败即全程降级到 2D，不抛异常。
2. **投影**：只取 `Shown.Project` 与 `Shown.Width/Height`；`Project` 用 `MethodInfo` 缓存、`object[6]` 复用（Combat Gods 就是这么做的，避免每帧装箱）。
3. **我们的数据**：国库/税率/商队/价格全部来自我们自己的账本，**只读不写** Worldfall；商队/市场的世界坐标用我们的实体位置，投影后画标签。
4. **绘制层级**：`-1000` Worldfall 自己，`-1001` Combat Gods，**我们取 `-1002`**（或更小），并只画 `EventType.Repaint`。
5. **字体**：用我们自己的 GUI 字体，**不要**往它的 `HudFontHeal.Charset` 里塞中文——它按缺字重建图集，中文量大时会反复重建。

### 2.4 必须先修的一处：我们的 `FirstPersonProbe` 在 0.9.10 上恒为 false

`Core/Compat/FirstPersonProbe.cs` 按「类型名候选 `FirstPerson.WorldSteps` …」+「**static** bool 成员 `InFirstPerson/IsFirstPerson/is_3d…`」找状态。实际 0.9.10：

- 类型是 `FirstPerson.WorldBoxMod`（在候选表里**没有**）；`FirstPerson.WorldSteps` 确实存在，但它的状态成员叫 `Active`（且是 internal getter）；
- 真正可靠的是 `WorldBoxMod` 的**实例**属性 `IsFirstPerson/GodShown/Diving`，而探针只扫 `BindingFlags.Static`。

结果：`InFirstPersonMode()` 恒 false → 3D 下 `SmoothBorderMapInstaller` 不会让位，`PatchProjectileGuard` 的前提判断也失真。修法：加 `FirstPerson.WorldBoxMod` 候选 + `Instance` 静态属性 + 实例三属性（`IsFirstPerson || GodShown`，`!Diving`），并保留旧候选做兜底。

## 3. 可写接入点

### 3.1 扮演国王：3D 里调税率 / 发文令 / 拨应急金

| 需求 | 落点 | 做法 |
|---|---|---|
| 调税率 | `Towns.Taxes.SetStep(4)` / `RateOf(2)` / `StepNames` / `NormalStep` / `LocalKey` / `TributeKey` | 它是**档位制**（local/tribute 两 key + 档名）；我们是逐城四阶层连续税率。不允许两套数字并存：3D 面板显示我们的四阶层滑条，把它的 `StepNames` 作为「档位预设」映射到我们的税率，写回只写我们自己的账本 |
| 发诏书 | `Towns.KingOrders`（`Choices(2)`/`Menu(1)`/`SetJob(3)`/`Gold(1)`/`DoGold(5)`）**无注册表** | 不注入它的菜单（IMGUI 即时绘制、加项等于改它流程）；诏书面板做在我们自己的 OnGUI 层，只在需要落效果时调它已有的动词（`SetJob`/`DoFollow`/`DoGold`）或用原版 `Army.setCaptain`（MemberRef 实证：`Army::getCaptain/hasCaptain/setCaptain` 被引用） |
| 拨应急金 | 我方五本账 + `LedgerTransfer.Transfer`；它那边是 `Economy.Treasury(1)/Deposit(2)/PayOut(4)` | **语义不同，不要互转**：`Economy.Treasury` 是玩家私产/城镇仓库，我们的国库是王国账。3D 里只显示我方国库，转账走我方既有通道 |

**必须先确认**：`Towns.Taxes._apply`（委托）+ `GameIlBytes` + `Install()` 说明它已经对原版税收方法做了 IL 级替换。这与我们的 `PatchTaxFlow` **同点**。顺序不确定时，两套税率会互相覆盖成一团。处置：先反射打印 `_apply.Method.DeclaringType/Name`（运行期一条日志），确认目标方法后再决定「我们先、它后装」还是「我们短接返回」。

### 3.2 扮演平民：亲自经商 / 投资产业 / 养兵夺位

**不需要新建容器——它已经全有：**

| 能力 | 现成容器 |
|---|---|
| 私兵/雇工 | `Economy.Hire(4)`、`HirelingOf(1)`、`CanHire(3)`、`Dismiss(3)`、`Armory(2)`、`Equip(4)`，且**随存档走**：`SaveHireling(2)`、`RebuildHirelings(1)`、`Adopt(2)` |
| 经商 | `Towns.Market.BuyPrice/SellPrice/StandingBuy/StandingSell/BoardBonus`、`Economy.PriceOf/BuyPrice/SellPrice/ItemPrice/HandToStores/SellToStores/QuoteSale` |
| 投资产业 | `Towns.Estate`（`PriceOf`/`Set`/`Limit`/`Yours`/`OwnerOf`/`FootprintHeld`）+ `Towns.TownStores`（`MoveGold`/`Move`） |
| 举债扩张 | `Economy.AddDebt/RepayDebts/DebtCap/PassDebts/OwedInRealm` |
| 夺位 | `Towns.Crown.CommandsArmy`、`Towns.Rebellion`、`CrownOffer(3)`、`Law.AboveLaw(8)`、`Law.TyrannyCost(1)` |
| 契约/悬赏 | `Towns.Contracts`、`ContractsTalk`、`Threats` |

**我们要新增的只有「账」这一层**：

1. `PlayerMerchant` 账本（现金流、存货、商队、投资回报）——纯我方数据，按 estateId 锚定到 `Estate` 的地块，避免自己再造一套地块网格。
2. 产业挂靠点：`Estate.Of(2)/OfOwner(1)` 返回的 estate 标识作为**外键**（只读它，不改它的字段）。
3. 私兵：**复用 hireling**，不建第二套军队容器；我们的军饷/编制只做「附加标签」，挂在 hireling 的 actor id 上。
4. 夺位判定：只读 `Crown`/`Rebellion`/`Law` 的状态，用我们的事件系统广播结果，**不写**它们的内部字段。

### 3.3 不要碰的（会让双方同时崩）

- 被附身单位的每帧 AI/移动：`PossessionHooks` 已经接管了移动向量（`UpdateMovementVectorKeyboard()`、`KeysHeld`、`Frozen`）。我们再下发 `goTo` 就是双重驱动（对应我方既有踩坑：高频重复下达目标导致原地打转）。**对 `Host` 单位完全放行。**
- `WorldSteps.Install()` 与主模拟节拍：它改写 `GameIlBytes`，我们不要在同一处叠加修饰。
- `HudFontHeal.Charset`：不要塞字。

## 4. 冲突面

### 4.1 Combat Gods（工作坊 3819684072，命名空间 `Sakuga`）

- 已有 `Code/Compat/Worldfall3D.cs`（反射探测）与 `Code/Compat/Worldfall3DOverlay.cs`（OnGUI `depth=-1001` 覆盖层），**纯反射、不改 Worldfall**。
- 与我方的关系：**不冲突，但要抢同一绘制层**。它占 `-1001`，我们若也用 `-1001`，绘制先后取决于脚本执行顺序（不稳定）→ 我们取 `-1002`。
- 它自己的效果在 3D 里靠 `Project` 逐粒子重画；我们的标签更少，成本可忽略。

### 4.2 Civilizations Worldfall Bridge（3842043182）+ Civilizations — Worldfall 3D（3841943922）

- Bridge：`AssemblyRef` = `mscorlib, System.Core, NeoModLoader, 0Harmony, Assembly-CSharp, UnityEngine.CoreModule, Worldfall`；**编译期引用 Worldfall**，但只用 public 的 `FirstPerson.Core.MeshInstance / MeshModel / Vec3`。
- 它的补丁是 Harmony Postfix 一族：`BuildingAssetPost`、`BuildingPost`、`PersonPost`、`HumanoidPost`、`BoatPost`、`CreaturePost`、`TransitDraw.Post`，打在 `BuildingAsset/Building/Actor/ActorAsset` 上做「选模型 + 驱动动画」。
- 与我们的叠加：它只读 Worldfall 的网格类型、只写模型槽位，**不碰 HUD/税收/时间推进** → 与我们无直接冲突。
- 但它是**硬编译依赖**：Worldfall 升级改 public 签名会连带它编译/加载失败（它是 `Dependencies: [s3cond2.worldfall, AGRICHE_CIVILIZATIONS]`）。
- 模型包规范（可读，已核对）：`Worldfall/models/<name>.glb` + `Worldfall/worldfall.json`（`kinds:["models"]`、`worldfall: "0.9.8.9"`）；手持武器是 `held_<itemId>.glb`；`Packs` 侧对应 `WorldfallGuid`、`Manifest`、`KnownKinds`、`Find/Activate/Deactivate`、`held_` 由 `GripFolders()` 读。**我们不去改 pack 体系**。

### 4.3 让位矩阵

| 面 | 谁让位 | 依据 |
|---|---|---|
| 2D 地图图层（平滑边界） | **我们让位** | 3D 时它隐藏地图相机；但前提是探针修好（§2.4） |
| 税收/国库数字 | **Worldfall 让位**（我方是税基来源） | 它是两档 local/tribute；我们逐城四阶层。先确认其 `_apply` 目标方法再定顺序 |
| 平民个人经济（雇工/摊位/地产/债务） | **我们让位**（只读展示） | 它已完整建模且随存档 |
| HUD 绘制 | **并存分层** | `-1000` 它 / `-1001` Combat Gods / `-1002` 我们 |
| 被附身单位的移动与 AI | **双方都不拦** | `PossessionHooks` 已接管移动向量 |
| 主模拟步进 | **它独占** | `WorldSteps.GameIlBytes` + `Detour` |
| 时代/模型 | 各管各 | Civilizations 时代是资源层，Worldfall 视觉走 pack |

## 5. 风险与不确定性

### 5.1 只能实机验证的

1. **Detour 与 Harmony 的先后顺序**：它手写 `X64Jump`/`VirtualProtect` 改入口字节，与 Harmony patch 同方法时谁覆盖谁无法从二进制判定。需分别测「先 Worldfall 后我们」「先我们后 Worldfall」。
2. **`Taxes._apply` 指向哪个原版方法**：委托字段不可静态解析，需运行期打印 `_apply.Method.DeclaringType/Name`，才能确认与 `PatchTaxFlow` 是否同点。
3. **`Possess.JumpTo/Release` 能否外部调用**：无 public 入口，强行反射调可能留下半附身状态。
4. **`Shown.Project` 的语义**：Combat Gods 用 `args[3]=列, args[4]=行, args[5]=深度`，且要求 `depth >= 1.6` 才画；列/行的像素基准是 `Shown.Width/Height` 还是别的，需实测对齐（我们画的是文字，偏移一个像素就明显）。
5. **它的存档与我们的 envelope 在同一个存档槽上是否互相触发**：`SaveNow/AutoSaveAsMap/CurrentWorldToSavedMap` 会不会在整图存档时改地图数据。
6. **联机**：`FirstPerson.Net.NetProtocol`（`WorldBegin/WorldChunk/WorldSync/Clock/Motion`）、`SteamLobbies`、`Upnp` —— 联机时 HUD 在 host 侧算还是 client 侧算，未验证。

### 5.2 二进制层面确认不了的

- 方法**签名**只解出参数个数，未解 blob；返回类型/参数类型未知。反射调用必须按「名字 + 参数个数」容错匹配。
- `FirstPerson.Towns.Prices` 零成员 → 价格公式不在元数据里。
- `Settings` 142 个 public 字段里哪些是运行期可写、哪些只读，未知。
- `Hud` 的 1147 个非 public 方法里，`-1000` 这个深度常量没有字符串证据，是 Combat Gods 注释的断言（可信度高，但仍是二手）。
- 命名空间 `FirstPerson.Pad`（`XInput`）暗示手柄路径独立于 `PlayInput`，手柄下的按键屏蔽逻辑未知。

### 5.3 版本漂移

- 三套版本号（0.9.10 / 1.0.0.0 / pack 要 0.9.8.9）说明作者在频繁改内部命名；任何「按类型名硬编码」的方案都必须配一条**运行期断言**（找不到就降级 + 记一条日志），不要静默失效。
- 我方现有 `FirstPersonProbe` 就是「按旧名硬编码」已经失效的实例（§2.4）。

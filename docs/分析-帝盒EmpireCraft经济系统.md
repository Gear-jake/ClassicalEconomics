# 帝国盒子 EMPIRECRAFT 经济系统分析（只读）

> 日期：2026-10-22 · 分析对象：`EC/`（= `D:\Program Files (x86)\Steam\steamapps\common\worldbox\Mods\EMPIRECRAFT(帝国盒子)\`）
> 对象版本：**0.4.7**（`EC/mod.json` 内 `"version": "0.4.7"`），**822 个 `.cs` / 10.5 MB**，
> 编译产物 `CompiledMods\长明火_CHM_EMPIRECRAFT_帝国盒子_.dll` 5,138,432 B（2026-10-22 15:12:15）。
> 方法：**纯静态源码阅读**。本轮**没有**启动游戏、没有编译、没有部署、没有跑任何门禁 ⇒
> 全文没有任何运行时实证，凡涉及"跑起来会怎样"一律 `[推断]` / `[未验证]`。
> 证据等级：`[已核实]` 源码/反编译里直接读到 · `[推断]` 由证据推理 · `[未验证]` 没做过实验。
> 反射可达性标签（第 4 节专用）：`[可通过反射直读]` / `[internal，需反射 NonPublic]` / `[只在它自家存档键里]` / `[查不到]`。

## 与任务书的三处事实偏差（先纠正，避免后人被误导）

| 任务书写的 | 实际 | 证据 |
|---|---|---|
| 版本 0.4.4Beta9 / 466 个 `.cs` | **0.4.7 / 822 个 `.cs`** | `EC/mod.json`；`Get-ChildItem EC/Scripts -Recurse -Filter *.cs` 计数 822 |
| 当前状态 `mod.json.close`（已停用） | **`mod.json` 存在（= NML 视为已启用）**，目录里没有 `.close` 文件 | `Get-ChildItem EC -Filter 'mod.json*' -Force` → 只有 `mod.json` |
| — | 编译产物是我方从未实测的新构建 | DLL 时间戳 2026-10-22 15:12:15（5.14 MB，旧文档记录为 2.75 MB） |

⇒ 旧文档（`docs/兼容-帝国盒子EmpireCraft.md`，写于 0.4.4Beta9）里的**所有行号与文件数都已过期**；
它的四条结论我逐条复核过，见第 8 节。

---

## 0. 一句话结论

帝盒的经济是**一套完整的、跑在旁路账本上的第二套财政**：它把"城市金库/王国国库"做成自己新增的
`long` 字段（**不是**原版 `city.resources["gold"]`，也不是 `Actor.money`），并**整体替换**了原版征税行为
（`BehActorGiveTax`）；同时它把人口、阶层、产出、物资、价格全部搬进自己的 `CityPopulationData`（虚拟人口）。
它**没有 GDP、没有"特产"概念**（全仓 0 命中），但有可直接反射读取的等价物（城市年产出估值、城市富庶度指数、物资账）。

对我们最关键的两条：
1. **`BehActorGiveTax` 被帝盒换掉了**（不是打补丁，是在 AI 任务表里把原版 action 删除并塞进自己的类）
   ⇒ 我们的 `PatchTaxFlow` 前缀**在帝盒启用时根本不会执行**，连带我们的城库税流入、进贡基数、城主提成全部静默失效。
2. **它的经济状态不进原版存档**（旁路 `EmpireCraftModData.json`），且**只存在于 `ConditionalWeakTable` 里**
   ⇒ 我们若要在面板上"读它的数据"，只能在**运行时反射**取对象，且必须处理"对象还没建出来"的情况。

---

## 1. 它的经济系统由哪些系统组成

`EC/Scripts/` 下与经济直接相关的模块（按职责）：

| # | 文件（`EC/Scripts/…`） | 核心类 · 关键方法:行号 | 一句话职责 |
|---|---|---|---|
| 1 | `GeneralSystems/LandEconomySystem.cs`(1037) | `LandEconomySystem` · `UpdateCity:155` `ProcessLandPurchases:526` `UpdateBackgroundLand:732` `CalculateLandlessPopulationRatio:637` `TryStartPeasantLandRebellion:856` | 土地与家庭经济身份：按"宗族/氏族/个人"持有土地份额，土地买卖、地主阶级、无地率、农民起义 |
| 2 | `GeneralSystems/PopulationEconomySystem.cs`(759) | `PopulationEconomySystem` · `Settle:64` `PayTaxes:334` `Savings:390` `ChargePublicUse:458` `Deposit:574` `TakeFood:644` | 虚拟人口的**产出/消费/纳税/民间存款**闭环（"参考维多利亚 3"，见文件头 14–27 行） |
| 3 | `GeneralSystems/CityPopulationSystem.cs`(2909) | `CityPopulationSystem` · `Get:458` `Census:778` `Tick:470` `Households:2712/2759/2771` `GetTotal:2844` `GetBackgroundTotal:2854` `AbstractPopulationEnabled:416` `KingdomBackground:350` | 人口数据层总控：阶层×文化×物种×理念分组、虚拟人口自然增减、实体育并户、征兵/复员 |
| 4 | `GeneralSystems/MarketSystem.cs`(368) | `MarketSystem` · `Stock:54` `Price:204` `Settle:226` `Capacity:83` `Blockaded:116` `CheckSiegeSurrender:130` | 粮食/木/石/金属的**国内市场 + 邻国通商**，价格按供需在基础价 0.25~4 倍浮动 |
| 5 | `GeneralSystems/TreasurySystem.cs`(353) | `TreasurySystem` · `Record:126/132` `Report:138/140` `Enabled:120/123` `CollectResidentTax:264` `TrySpend:157` `TransferWarSpoils:251` | 财政账本：按 30 个类目记月度流水、给界面/预算出报告、央地分成 |
| 6 | `GeneralSystems/TreasuryRules.cs`(315) | `TreasuryCategory`(enum):8 · `ChangeBalance:45` `Report:160` `SplitTax:301` `Allocate:231` | 财政规则与数值工具（余额 64 位、类目分摊、余额转 int 的钳制 `QuoteBalance:43`） |
| 7 | `GeneralSystems/ConstitutionalEconomySystem.cs`(778) | `ConstitutionalEconomySystem` · `RecordArrival` / `BeforeUnload` / `AfterUnload`（由 `GamePatches/ActorPatch.cs:183/188/193` 调用） | 商队往来记账、"资本主义萌芽"与君主立宪进度 |
| 8 | `GeneralSystems/TaxErosionSystem.cs`(114) | `TaxErosionSystem` · `Evasion:27` `Withholding:50` `RecordAssessed:59` | 税基流失（隐田逃户/胥吏舞弊/地方截留，合计至多七成） |
| 9 | `GeneralSystems/CorruptionSystem.cs`(169) | `CorruptionSystem` · `GetRate:14/44` `Update:23` `AnnualOfficeChange:80` `TryCampaign:107` | 腐败：复用城市/封国原有 `corruption_rate`，年度汇总为治理快照 |
| 10 | `GeneralSystems/TradeRouteSystem.cs`(192) | `TradeRouteSystem` · `TryMonthlyScan:49` `Settle:162` `Earn:181` `ImposeTreaty:132` | 海上商路：月度撮合港口城，收益进民间存款并抽商业税 |
| 11 | `GeneralSystems/EconomicCircleSystem.cs`(142) | `EconomicCircleSystem` · `CoreOf:46` `Siphon:77` `RegionTier:61` | 经济圈（主城—腹地），建筑与产出按圈层加成/虹吸 |
| 12 | `GeneralSystems/FiscalBudgetPlanner.cs`(90) + `FiscalBudgetRules.cs` + `FiscalDiagnostics.cs` | `FiscalBudgetPlanner` · `IsPriority:59` `Allowance:73` `NormalRatio:87` | 预算纪律：地方工程向中央要钱时按"必要性+财政余力"排队 |
| 13 | `GeneralSystems/EnterpriseSystem.cs` | `TakePublicProfit` / `TaxableCash` / `TakeCash` / `PublicPurchase` / `AccrueInvestment` / `RollPeriod`（调用点见 `PopulationEconomySystem.cs:340/354/368/474/378-379`） | 官营产业利润归国库；俸禄/军饷/工程款付出去回流成民间现金（支出回流） |
| 14 | `GeneralSystems/GoodsLedger.cs` | `Made:24` `Used:25` `Short:26` `Roll:47` `Summarize:96` | 物资账：本年累计产出/消耗/缺口（资源 id → 数量），跨年结算 |
| 15 | `GeneralSystems/MineralResourceSystem.cs` `AnimalHusbandrySystem.cs` `LivelihoodSystem.cs` `FarmlandSystem.cs` `IndustryBuildingSystem.cs` | 产出侧：矿藏储量与枯竭、牧群、渔猎、农田收割、产业建筑 | 把"城周围有什么"变成具体产量（喂给 `PopulationEconomySystem.Deposit`） |
| 16 | `GeneralSystems/CityResourceTransferSystem.cs`(57) | `Move:13` | 城际实物调拨（写原版 `takeResource`/`addResourcesToRandomStockpile`，带托管退回） |
| 17 | `GeneralSystems/StateSettlementSystem.cs` | `TakeSupplies`/`StoreOverflow`（`GamePatches/StateSettlementPatch.cs:23-32`） | 国与国之间的物资援助/赔款/安置（含临时货物托管） |
| 18 | `GeneralSystems/Warfare/CorpsSystem.cs` + `LogisticsSystem.cs`(369) + `CorpsArmSystem.cs` | `PayUpkeep`（每月军饷/行军费，见 `KingdomExtension.cs:306-308` 的尾数字段）、`LogisticsSystem` 补给线/军粮（文件头 12–27 行） | 军费与补给：补给线 0~1 折损战力，军粮按户 1.25 份/年 |
| 19 | `AI/ActorAI/EmpireCraftActorCheckTax.cs`(93) | `Submit:32` `SettleCity:24` `SettleVirtualCity:19` | **替换原版 `BehActorGiveTax`**：个体按"新增收入"纳税进帝盒城库 |
| 20 | `AI/CityAI/EmpireCraftCityBehCheckTax.cs`(59) `AI/KingdomAI/EmpireCraftKingdomBehCheckTax.cs`(67) | `execute`（新增的城/国征税行为，不是替换） | 城/国层面的岁入清算与上缴 |
| 21 | `AI/GameAIMain.cs`(164) + `GameLibrary/EmpireCraftBehaviourTaskLibrary.cs:17` | `ActorAIs:130` `CityAIs:102` `KingdomAIs:18` | 把上面这些类**塞进/替换掉**原版 AI 任务表（见 §3） |
| 22 | `Data/CityPopulationData.cs`(138) + `Data/LandEconomySystem` 扩展字段 | `CityPopulationData` / `PopGroup` | 每城经济数据载体（见 §2、§4） |
| 23 | `Layer/WealthMap.cs`(210) | `WealthMap.Score:50` → `CityConstructionSystem.Wealth`（`CityConstructionSystem.cs:79`）/ `WealthBreakdown` | 财富图层：每城"富庶度"0~1（产出、人口、商业、资产加权） |
| 24 | 科技/制度效果 | `Technology/*.json` + `InstitutionTrees/*.json`：`change_tax_level`×14、`open_private_land_market`×3、`resource`×11、`population`×5 | 科技/制度对经济的加成（改税级、开土地市场、给资源/人口） |
| 25 | 官制加成 | `Enums`→`OfficerPowerType.财政/司法`：`EmpireCraftActorCheckTax.cs:53`（财政→税收）、`CorruptionSystem` | 官员能力值直接加成税收与反腐 |

**它没有的东西（全仓 `.cs` 与 JSON 内 grep 0 命中）**：`GDP`/`gdp`、`特产`（`[已核实]` 于本版本 `EC/` 目录内；不等于"永远不存在"）。

---

## 2. 数据载体：它把钱放在哪

### 2.1 结论：三套载体，各管一段

| 载体 | 内容 | 是不是原版字段 | 证据 |
|---|---|---|---|
| **A. 自建 `long` 账本** | `CityExtraData.Money`、`KingdomExtraData.Money`、`TreasuryData treasury`（月度流水） | **否**，帝盒新增 | `EC/.../CityExtension.cs:87-88`、`KingdomExtension.cs:382-383`、`TreasuryRules.cs:43-45` |
| **B. 原版资源库存 `city.resources`** | "gold"（折色/税折金）、粮食、木石金属 | **是**，读写原版收口点 | `PopulationEconomySystem.cs:602`（`addResourcesToRandomStockpile`）、`AI/CityAI/EmpireCraftCityBehCheckTax.cs:55` |
| **C. 原版 `Actor.money`** | 个体的钱包 | **是**，只读+加减 | 观察 `Actor.addMoney`：`GamePatches/ActorPatch.cs:113-116,169-179` |
| **D. 旁路存档** | 上面 A 的全部 + 人口/土地/学派/科技 | **不进原版存档** | `EC/Scripts/Data/DataManager.cs:28`（`EmpireCraftModData.json`）、`LoadAll:37`、`SaveAll:378` |

### 2.2 是不是"另一套货币单位"

**单位与金币 1:1，但账本独立** `[已核实]`：
- 余额是 `long`，显示走 `MoneyDisplay.Format`（`EC/Scripts/HelperFunc/MoneyDisplay.cs:9-28`），
  只做"万/亿"中文与 K/M/B 英文缩写，**没有汇率换算**；
- `TreasuryRules.QuoteBalance(long)→int`（`TreasuryRules.cs:43`）是唯一的转 int 收口，
  用途是喂原版那种 `int` 接口（建造/AI 报价）；
- 原版 build 719 **没有城市/王国的 money 字段**：反编译里只有 `Actor.cs:416 public int money => data.money`
  （`ilspy/decomp/base/Actor.cs:416`），城市层面的"钱"就是 `city.storage` 里的 `gold` 资源
  （`decomp/base/City.cs:147-153` 的 `amount_gold => getResourcesAmount("gold")`）。
  ⇒ 帝盒的"城市金库"是**它自己新造的一个数**，与城市仓库里的 `gold` **互不自动同步**。

⇒ 所以：**原版金币不是帝盒的金币**。它在同一个世界里并存两个"金库"数字：
原版仓库 gold（它用来发俸禄/买粮/建造），和它的 `CityExtraData.Money`（它用来上缴、发军饷、记账、给界面显示）。

`[推断]` 这解释了它为什么要重写财政 tooltip —— 见 `GamePatches/TreasuryTooltipPatch.cs:27-53`：
它用 **Transpiler** 把原版 `TooltipLibrary.showCity` 里"领袖个人钱包"那一行的 IL 换成了
`city.GetTreasuryBalance()`（`TreasuryTooltipPatch.cs:69-70`）。也就是说：**玩家在城市提示里看到的"钱"
在帝盒启用后是帝盒的金库，不是原版 gold。**

### 2.3 存档键：它几乎不用原版存档键

`[已核实]` 它的每对象扩展数据放在 **`ConditionalWeakTable`**（`EC/Scripts/GameClassExtensions/ExtensionManager.cs:14`
`public static ConditionalWeakTable<TKey, TData> _table`），序列化时整体导出成旁路 JSON `EmpireCraftModData.json`
（`Data/SaveData.cs:23-33` 的 `actorsExtraData` / `kingdomExtraData` / `cityExtraData` / `empireDatas`…）。

⇒ 与我们的 `rb_*`（`Core/SaveSchema.cs`）**结构上不可能撞键**（它根本不写 `custom_data_*` 来装经济数据）。
⇒ 反过来也成立：**它停用后，它的经济数据对我们完全不可见**（我们读不到旁路 JSON 里的东西，除非自己解析那个文件）。

---

## 3. 钩子与节拍

### 3.1 谁在什么时候改钱

| 触发点 | 频率 | 位置 |
|---|---|---|
| `City.update` 前缀 | **每帧**（但每帧只轮到约 3 座城：`cycle = max(1, cities/3)`，`(cityId+frame) % cycle == 0`） | 注册 `GamePatches/CityPatch.cs:116-118`；主体 `CityPatch.cs:1218-1253`，土地经济在 `:1234-1239` |
| 世界年度扫描 | **每帧跑一个**（`frame % 26`），每个扫描自己判"一年一次" | `CityPatch.cs:1209-1216`（清单 `:1172-1200`，含 `TradeRouteSystem.TryMonthlyScan`、`StateDebtSystem`、`WarReparationsSystem`） |
| 人口经济结算 | **每个游戏月**一座城一次 | `PopulationEconomySystem.Settle:64`（`months = Date.getMonthsSince(...)`，`:74`），由 `CityPopulationSystem.cs:1319-1320` 调 |
| 市场结算 | **每月** | `MarketSystem.Settle:226`（`CityPopulationSystem.cs:1320`） |
| 个人纳税 | **每年/人** | `CityExtension.IsNeedToSubmitTax:2143-2147`（`Date.getYearsSince(last_tax) >= 1`） |
| 城→国上缴 | **每年** | `CityExtension.IsNeedToSubmitTax:2143`、`KingdomExtension.IsNeedToSubmitTax:1956-1960` |
| 军饷/行军费 | **每月** | `CorpsSystem.PayUpkeep`（字段注释 `KingdomExtension.cs:306-308`） |
| 土地经济 | **每年/城**（错峰） | `LandEconomySystem.UpdateCity:166-167`（`Date.getYearsSince < 1` 返回；`YearlyStagger.Next`） |

### 3.2 改了"钱怎么变"的 Harmony 目标（与钱/资源有关的全部）

| 目标 | 方式 | 位置 | 说明 |
|---|---|---|---|
| `Actor.addMoney(int)` | Prefix+Postfix | `GamePatches/ActorPatch.cs:113-116`、`:169-179` | 不改数值，只把"新增收入"记进 `economic_income_current_year` |
| `City.getResourcesAmount` | Postfix | `GamePatches/StateSettlementPatch.cs:23-24`、`:62-67` | 把托管中的临时货物**加进**读数（`[推断]` 会让任何读该城库存的第三方看到虚高库存） |
| `City.addResourcesToRandomStockpile` | Postfix | `StateSettlementPatch.cs:31-32` | 仓库溢出时把货接进托管 |
| `City.takeResource` | Prefix | `StateSettlementPatch.cs:29-30`、`:71+` | 同理，处理取出溢出 |
| `City.takeResource` / `City.spendResourcesForBuildingAsset` | Prefix/Postfix | `GamePatches/PublicMaterialPatch.cs:20-32,44-93` | "公家用百姓的货要付钱"：差额计入 `ChargePublicUse` |
| `TooltipLibrary.showCity(string,Tooltip,TooltipData)` | **Transpiler** | `GamePatches/TreasuryTooltipPatch.cs:20-53` | 把"资金"行换成帝盒金库 |
| `Actor.money` getter | 无补丁 | — | 帝盒**没有**改 `Actor.money`；原版钱包语义保留 |
| **`BehActorGiveTax`（整个行为）** | **替换（非补丁）** | `AI/GameAIMain.cs:130-163`（`:143-156` 按 id 删除原 action 再插入自己的），安装点 `GameLibrary/EmpireCraftBehaviourTaskLibrary.cs:17` | `EmpireCraftActorCheckTax.OriginalBeh => typeof(BehActorGiveTax)`（`AI/ActorAI/EmpireCraftActorCheckTax.cs:14`），`beh.id = "BehActorGiveTax"` |

⚠️ 最后一行是本文最重要的一条：**它不是在 `BehActorGiveTax.execute` 上打补丁，而是把这个 action 从 AI 任务表里换成了另一个类的实例**。
所以任何挂在 `BehActorGiveTax.execute` 上的 Harmony 补丁（包括我们的 `Core/Patches/PatchTaxFlow.cs:38`）**都不会被调用**。

### 3.3 我们与它的补丁目标重叠（3 处，全部 `[已核实]`）

| 方法 | 帝盒 | 我们 | 性质 |
|---|---|---|---|
| `Zones.getCurrentMapBorderMode(bool)` | Prefix **会 `return false`**（`GamePatches/ZonesPatch.cs:18-21`，主体 `:30-60+`：文化/王国/氏族/同盟/城市/物种/家族/语言/宗教/军队依次命中就提前返回） | Prefix 会 `return false`（`Core/Patches/PatchControlMapMode.cs:35-38,79-91`） | **真冲突**：两个前缀都会截断原方法，谁先答取决于 Harmony 顺序 `[未验证]`。它自己的兼容文档把这类问题写成了已知坑（`EC/Scripts/Compatibility/README.md:72-75`：AW 的晚注册前缀会把 EC 自己的模式顶成 `None`） |
| `LocalizedTextManager.setLanguage` | Postfix，`Priority.Last`（`Compatibility/CompatLocalization.cs:32-36`） | Postfix（`Core/Patches/PatchLocalizedTextRefresh.cs:47`） | 可组合，顺序无关紧要 |
| `Actor.die` | **Prefix 返回 void**（注册 `GamePatches/ActorPatch.cs:73-74`，主体 `public static void Die(...)` 起于 `:321`） | Prefix(`bool`)+Postfix（`Core/Patches/PatchInheritance.cs:52-61`） | 可组合（void 前缀不抢返回值）；我们的遗产逻辑在它之后照跑 `[推断]` |
| `MetaTypeExtensions.AsString(MetaType)` | Prefix（`GamePatches/MetaTypeExtensionsPatch.cs:13-16`） | Prefix（`Core/Patches/PatchControlMapMode.cs:59-62,113-125`） | **良性**：各自只认自己的枚举值，认不出就 `return true` |

> 旧文档"补丁层零碰撞"的结论因此**已不成立**（见 §8.1）。

---

## 4. ★ 反射可调用的接口清单（兼容模式：我们改读它的数据）

### 4.0 取数总则（必须先读这一节，否则下面全是空谈）

约束：我们**不能**引用它的编译期程序集（NML 现场编译，程序集名还带中文名）；只能靠
`AppDomain.CurrentDomain.GetAssemblies()` 扫出帝盒程序集 → `asm.GetType("全名")` → 反射取。

**入口只有两个，二选一（不要用别的路径）**：

| 入口 | 全名 / 形态 | 为什么可用 | 标签 |
|---|---|---|---|
| **① 扩展方法（推荐）** | `EmpireCraft.Scripts.GameClassExtensions.CityExtension.GetOrCreate(this City, bool)`（`CityExtension.cs:2301`）<br>`…KingdomExtension.GetOrCreate(this Kingdom, bool)`（`KingdomExtension.cs:3205`）<br>`…ActorExtension.GetOrCreate(this Actor, bool)`（`ActorExtension.cs:1860`） | `public static`，参数是原版类型 `City`/`Kingdom`/`Actor`（我们手上就有）+ 一个 `bool`。**注意**：可选参数 `isSave=false` 在反射 `Invoke` 时必须**显式传两个实参**（默认值只在编译期生效）。`isSave=true` 时**只查不建**、查不到返回 `null`（`ExtensionManager.cs:20-30`） | `[可通过反射直读]` |
| **② 数据表** | `ExtensionManager\`2`（**全局命名空间，无 namespace**，`ExtensionManager.cs:10`）的 `public static ConditionalWeakTable<TKey,TData> _table`（`:14`） | 不用调任何方法就能枚举已有对象；泛型参数用 `typeof(City)` + `CityExtension+CityExtraData` 现组 | `[可通过反射直读]`（字段是 public；泛型 `MakeGenericType` 需要 `NonPublic` 与否取决于成员可见性——字段本身 public） |

**类型全名（含嵌套 `+`）**：

| 数据类 | 全名 | 可见性 | 标签 |
|---|---|---|---|
| 城市扩展 | `EmpireCraft.Scripts.GameClassExtensions.CityExtension+CityExtraData` | `public class CityExtraData : ExtraDataBase`（`CityExtension.cs:62`，嵌套在 `public static class CityExtension`（`:20`）内） | `[可通过反射直读]` |
| 王国扩展 | `EmpireCraft.Scripts.GameClassExtensions.KingdomExtension+KingdomExtraData` | `public`（`KingdomExtension.cs:233`） | `[可通过反射直读]` |
| 角色扩展 | `EmpireCraft.Scripts.GameClassExtensions.ActorExtension+ActorExtraData` | `public`（`ActorExtension.cs:351`） | `[可通过反射直读]` |
| 城市人口 | `EmpireCraft.Scripts.Data.CityPopulationData`（`CityPopulationData.cs:32`） | `public` | `[可通过反射直读]` |
| 人口组 | `EmpireCraft.Scripts.Data.PopGroup`（`CityPopulationData.cs:13`） | `public` | `[可通过反射直读]` |
| 帝国数据 | `EmpireCraft.Scripts.Layer.EmpireData`（`Layer/EmpireData.cs:20`） | `public` | `[可通过反射直读]`（怎么从 `Empire` 拿：`EC/Scripts/Layer/Empire.cs` 里 `data` 字段/property —— `[未验证]` 具体名，见 §9） |
| 财政流水 | `Ep…TreasuryData`（`EC/Scripts/Data/TreasuryData.cs`，781 B） | `[未验证]` 可见性（没读该文件） | `[推断]` public |

⚠️ **拿不到对象时的语义**：`GetOrCreate(city, isSave:true)` 返回 `null` = 帝盒还没给这座城建数据（新开局/未结算）。
面板必须按"没有数据"降级，**不能当 0 显示**（0 人均 vs 没数据是两件事）。

⚠️ **纪律**：`EC/Scripts/Compatibility/README.md:16-17` 明确写了 **"不要给 EC 的 Harmony 前缀/后缀再打补丁：
Mono 可能发不出嵌套包装，直接把整个模组搞挂"**。我们的读取层只能是**纯只读反射调用**，不得补它的方法。

---

### 4.1 阶层 / 阶级

| 项 | 值 | 标签 |
|---|---|---|
| 枚举全名 | `EmpireCraft.Scripts.GeneralSystems.SocialClass`（`GeneralSystems/ClassSystem.cs:5`） | `[可通过反射直读]` |
| 成员（顺序即值，0 起） | `Labour, Peasant, Merchant, Army, Officer, Noble, Landlord, Citizen, Slave, SlaveOwner, Guoren, Yeren`（`ClassSystem.cs:7-18`） | `[已核实]` |
| 语义备注 | `IsPeasantry` = `Peasant | Guoren | Yeren`（`ClassSystem.cs:28-29`）；`Guoren`/`Yeren` 是"国野之制"下的国人/野人 | `[已核实]` |
| **每个 actor 的阶层** | `ActorExtraData.socialClass`（`ActorExtension.cs:375`，`public SocialClass`）；另有 `legion_home_social_class`（`:381`） | `[可通过反射直读]` |
| **每城/每国的阶层分布** | `CityPopulationData.groups`（`List<PopGroup>`，`CityPopulationData.cs:34`），每组：`social_class`（`:15`）、`size`（`:20`，**float，含背景人口**）、`named`（`:22`，实体数）、`Background`（`:24`，只读派生） | `[可通过反射直读]` |
| 城的阶层目标结构 | `CityPopulationSystem.TargetClassShares(City)`（`CityPopulationSystem.cs:967`）返回 `Dictionary<SocialClass,float>` | `[可通过反射直读]` |
| 城里的地主判定 | `LandEconomySystem.IsLandlord(Actor)`（`:74`）、`IsLandlessResident(Actor)`（`:81`） | `[可通过反射直读]` |

**粒度**：阶层是**每城一份分布**（`groups` 在 `CityPopulationData` 里），**每个 actor 一份标签**；
没有"全局一份"的阶层表（要全局就自己把所有城的 `groups` 加起来）。

---

### 4.2 GDP

**它没有 GDP 这个东西**（`[已核实]`：`EC/Scripts` 全目录 grep `GDP|gdp` 0 命中）。
但它有 4 个"GDP 等价物"，按用途分：

| 等价物 | 类型 · 成员 | 单位 | 刷新节拍 | 标签 |
|---|---|---|---|---|
| **① 城市年产出估值（最接近"城市 GDP"）** | `CityPopulationData.last_income`（`CityPopulationData.cs:85`，`public float`；注释 `:67`「上一次结算的结果(每年折算)」）；配套 `produced_value`（`:82`，累计待结算）、`produced_sector_values`（`:83`，按税种分项） | 金币（按市场价估值，见 `PopulationEconomySystem.UnitValue:498`） | **每个游戏月结算一次**，`last_income = 年化值`（`PopulationEconomySystem.cs:341/375`：`years>0 ? income/years : 0`） | `[可通过反射直读]` |
| **② 城市富庶度指数（0~1，综合）** | `CityConstructionSystem.Wealth(City)`（`CityConstructionSystem.cs:79`）→ `WealthBreakdown(City).Total`；分项 `WealthParts{Output,Population,Commerce,Assets,Total}`（同文件 `readonly struct`） | 无量纲 0~1 | 纯函数按需算（内部无缓存）；`WealthMap` 自己按 0.5 s 缓存 | `[可通过反射直读]` |
| **③ 城市战略价值（含钱）** | `CityExtraData.city_value`（`CityExtension.cs:160`，`public int`），算于 `CityExtension.GetCityStrategicValue:2156-2184`（`city.countUnits()` + `city.GetMoney()` + 距离） | 整数分 | 按需 + 每年缓存（`last_city_value_timestamp`，`:163`） | `[可通过反射直读]` |
| **④ 财政流水/国库（宏观）** | `TreasurySystem.Report(Kingdom|City)`（`TreasurySystem.cs:138/140`）返回 `TreasuryReport{income,expense,transfer_in,transfer_out,operating_balance,military,…}`；余额 `KingdomExtension.GetTreasuryBalance:1929` / `CityExtension.GetTreasuryBalance:2154` | 金币（同单位） | 月度桶（`TreasurySystem.cs:28` `MonthLength = 5d`），查询时汇总近 12 个月 | `[可通过反射直读]` |

**粒度**：①②③ 都是**每城一份**（key = `City`，或 `city.data.id`）；④ 是**每城 / 每国 / 每帝国**（`Consolidated(Kingdom)`，`TreasurySystem.cs:79-95`）。
没有"全局 GDP 一个数"——要就自己累加。

---

### 4.3 财富占比 / 财富分布

| 项 | 值 | 标签 |
|---|---|---|
| **个体财富** | 就是**原版** `Actor.money`（+`loot`）。帝盒不做自己的钱包表（只有 `WalletReserveTransfers` 把并户者的钱包暂存到 `CityPopulationData.civilian_wallet_reserve`，`CityPopulationData.cs:100`） | `[可通过反射直读]`，但**建议直接读原版字段**（我们的 `GameHelpers.TryGetWealth` 已经在读） |
| **民间总资产（城级）** | `CityPopulationData.private_savings`（`:92`，`public float`，-1 = 未建账；`Savings()` 会懒建账，`PopulationEconomySystem.cs:390-407`）。**注意它是"含存货估值"的混合口径，不是现金**（注释 `:90-91`） | `[可通过反射直读]` |
| **土地占有份额** | `CityExtraData.household_land_shares`（`Dictionary<string,float>`，`CityExtension.cs:198`）+ `household_land_representatives`（`:199`）；查询 API：`LandEconomySystem.GetReport(City)`（`:193`）→ `Holders[{Name,Share,Institutional}]`、`GetFamilyHoldings(Family)`（`:228`）、`GetSpecificClanHoldings(SpecificClan)`（`:257`） | `[可通过反射直读]` |
| **无地率** | `CityExtraData.population.background_landless`（`CityPopulationData.cs:47`）、`LandEconomySystem.GetLandlessRatio(City)`（`:632`）、`GetRealmLandlessRatio(Kingdom)`（`:806`） | `[可通过反射直读]` |
| **城际财富分布（图层）** | `WealthMap.Score(City)`（`Layer/WealthMap.cs:50`，0.5 s 缓存）与分档 `WealthMap.Bucket/DisplayBucket/AbsoluteBucket`（`:69-99`） | `[可通过反射直读]` |
| **财富的"排名"口径** | `WealthMap.Bucket` 是**全城排名**（每 2 s 重排，`:86-99`）——这是"相对分布"，不是绝对值 | `[已核实]` |

**口径警告（关键）**：帝盒的 `private_savings` / `last_income` / 土地份额都是**"虚拟人口 + 实体单位"混合口径**
（`AbstractPopulationEnabled` 为真时才有意义，`PopulationEconomySystem.Savings:390` 无条件读 `data`，
但数据只有在人口系统跑过之后才有值）。**我们自己的基尼/人均是"仅实体单位"口径**
（`Core/DataCollector.cs:95-96` 只遍历 `units_only_alive`）⇒ 两个数字**不可直接相减/相比**，
面板上必须分别标注口径，或干脆只显示其中之一。

---

### 4.4 特产 / 产业 / 资源结构

帝盒**没有"特产"概念**（`[已核实]` 0 命中）。它的等价物是"每城物资账 + 产业建筑 + 矿藏"：

| 项 | 值 | 标签 |
|---|---|---|
| **每城物资账（本年累计）** | `CityPopulationData.goods_made` / `goods_used` / `goods_short`（`Dictionary<string,float>`，`CityPopulationData.cs:80`）= **上一年的年产/年耗/缺口**；当月累计在 `goods_made_acc`/`goods_used_acc`/`goods_short_acc`（`:78`），滚动在 `GoodsLedger.Roll:47` | `[可通过反射直读]` |
| 全局物资汇总 | `GoodsLedger.Summarize(IEnumerable<City>)`（`GoodsLedger.cs:96`）→ `GoodsSummary` | `[可通过反射直读]` |
| **矿藏有无（固定判定）** | `CityPopulationData.deposits_fixed`（`Dictionary<string,bool>`，`:130`）、已采量 `deposit_mined`（`:127`）、枯竭时间 `deposit_depleted_at`（`:128`） | `[可通过反射直读]` |
| 生产/消费结论字段 | `last_food_output`（`:70`）、`last_food_eaten`（`:71`）、`last_food_shortage`（`:72`）、`last_jobs`（`:68`）、`last_workforce`（`:69`）、`last_leather_used/shortage`（`:74-75`）、`last_husbandry_meat`（`:131`）、`last_market_bought/sold`（`:121/:132`） | `[可通过反射直读]` |
| 实际库存 | **原版** `city.getResourcesAmount(id)`（注意：帝盒给它挂了 postfix，`StateSettlementPatch.cs:23`，读数会含托管货物） | `[可通过反射直读]`（原版 API） |
| 产业建筑 | 原版建筑列表（`city.zones` → `BuildingList.*`），帝盒通过 `IndustryBuildingSystem.Link()`（`ModClass.cs:95`）改升级链 | 原版结构，`[推断]` 可直接读 |

**粒度**：全部**每城一份**（key = `City` / `city.data.id`）。没有"特产 → 城市"的反查表；要做就自己遍历城市汇总。
（对比我们：`Core/Market/SpecialtyCatalog.cs` + `Core/Data/CityEconomyData.cs` 是**我们自己的特产目录**，与帝盒无关，也没有对应物。）

---

### 4.5 人口

| 问题 | 答案 | 标签 |
|---|---|---|
| 真实人口（含虚拟） | `CityPopulationSystem.GetTotal(City)`（`CityPopulationSystem.cs:2844`）= `Σ PopGroup.size`（float） | `[可通过反射直读]` |
| 虚拟/背景人口 | `CityPopulationSystem.GetBackgroundTotal(City)`（`:2854`）= `Σ max(0, size-named)` | `[可通过反射直读]` |
| 实体/名人人口 | `CityPopulationData.named_units`（`CityPopulationData.cs:42`，`public int`，上次校准值） | `[可通过反射直读]` |
| 折户（原版口径） | `CityPopulationSystem.Households(City)`（`:2712`）/ `Households(Kingdom)`（`:2759`）/ `Households(Empire)`（`:2771`） | `[可通过反射直读]` |
| 国级背景人口 | `CityPopulationSystem.KingdomBackground(Kingdom)`（`:350`）→ `float` | `[可通过反射直读]` |
| 模式开关 | `CityPopulationSystem.AbstractPopulationEnabled`（`:416`，`public static bool`）= 世界法则 `empirecraft_law_no_commoners.isEnabled()` | `[可通过反射直读]` |
| **面板上该读哪个** | **读 `GetTotal(city)`**（"人口"字面义，含虚拟人口，就是帝盒界面在显示的那个数）。<br>若要和原版 AI/开战阈值对齐，读原版 `city.getPopulationPeople()` —— 它在帝盒下**已被 patch**：`VanillaScale && AbstractPopulationEnabled` 时返回 `Households(city)`（按古代口径折户），否则返回 `CountLivingPopulation()`（`GamePatches/CityPatch.cs:871-879`；王国版 `GamePatches/KingdomPatch.cs:384` 起） | `[可通过反射直读]`（但 `Households`/`CountLivingPopulation` 是它自己的方法，非原版） |
| ⚠️ 不要读 | 原版 `Kingdom.getPopulationTotal()`（我们 `Core/DataCollector.cs:163` 现在读的就是它）：帝盒**没有** patch 它，它在无小人模式下**只数实体单位** `[推断]` —— 这正是旧文档 §2.4 说的"口径静默失真" | — |

---

### 4.6 货币 / 钱

| 问题 | 答案 | 标签 |
|---|---|---|
| 是否改写原版 `city` 的 `gold` 库存？ | **既写也不接管**：它照常 `addResourcesToRandomStockpile("gold", n)`（`AI/CityAI/EmpireCraftCityBehCheckTax.cs:55`、`PopulationEconomySystem.cs:602`），但**它的"金库"不是这个库存** | `[已核实]` |
| 它的城市金库字段 | `CityExtraData.Money`（`long`，`CityExtension.cs:87`）→ 读 `CityExtension.GetTreasuryBalance:2154` / 写 `AddMoney:2268`/`SubMoney:2276`；对外 int 口径 `CityExtension.GetMoney:2149` | `[可通过反射直读]` |
| 它的王国国库字段 | `KingdomExtraData.Money`（`long`，`KingdomExtension.cs:382`）→ `GetTreasuryBalance:1929` / `GetMoney:1924` / `AddMoney:1932` / `SubMoney:1939` | `[可通过反射直读]` |
| 财政流水 | `CityExtraData.treasury` / `KingdomExtraData.treasury`（`TreasuryData`，`CityExtension.cs:88` / `KingdomExtension.cs:383`） | `[推断]` public（`TreasuryData.cs` 未读，见 §9） |
| 帝国税级 | `EmpireData.TaxRate`（`public float = 0.2f`，`Layer/EmpireData.cs:25`）；实际税率 `KingdomExtension.GetTaxRate:1976-2013`（`无/低/中/高` → `0 / baseTax / baseTax+0.2 / baseTax+0.4`，游牧再 ×0.5 或 ×0.75） | `[可通过反射直读]` |
| 帝国军费 | `EmpireData.MilitaryExpenditureRate`（`:41`，0.2）、`MilitaryExpenditure`（`:42`）、`PreviousYearsMoney`（`:40`） | `[可通过反射直读]` |
| 民间现金 | **没有**独立字段；现金在个体 `Actor.money` 里，城级只有估值 `private_savings`（§4.3） | `[已核实]` |

**粒度**：金库是**每城 + 每国各一个**（帝国中央 = 核心王国的 `KingdomExtraData.Money`，`[推断]` 由 `Empire.CoreKingdom` 折过去，
见 `TreasurySystem.Consolidated:79-95`）；流水是**每城/每国各 12 个月桶**。

---

### 4.7 粒度与 key 总表（面板接线用）

| 你想显示的 | 粒度 | key | 取法（反射） |
|---|---|---|---|
| 阶层分布 | 城 | `City` | `CityExtraData.population.groups[*].social_class/size/named` |
| 个人阶层 | 人 | `Actor` | `ActorExtraData.socialClass` |
| 城市产出/GDP 代理 | 城 | `City` | `CityPopulationData.last_income` |
| 城市富庶度 | 城 | `City` | `CityConstructionSystem.Wealth(city)` |
| 国家/帝国财政 | 国 | `Kingdom` | `KingdomExtraData.Money` + `TreasurySystem.Report(kingdom)` |
| 人口（真实） | 城 | `City` | `CityPopulationSystem.GetTotal(city)` |
| 人口（国） | 国 | `Kingdom` | `CityPopulationSystem.Households(kingdom)` 或 `KingdomBackground` |
| 物资结构 | 城 | `City` | `CityPopulationData.goods_made/used/short` |
| 粮食 | 城 | `City` | `last_food_output/eaten/shortage` |

`Kingdom` → `EmpireData` 的取法（`[未验证]`）：`EC/Scripts/Layer/Empire.cs` 里 `Empire.data` 应是 property
（同文件 `:38` 有 `public EmpireAddition Additions => data.additions;` 的用法），反射 `GetProperty("data")` 优先、失败退 `GetField("data")`。

---

## 5. 与我们引擎逐项对账

前提事实：**我们所有的"钱"都在原版数据上**（`Core/Treasury/CityTreasury.cs:9-12`：城市金库 = `city.resources["gold"]`；
`Core/Treasury/KingdomTreasury.cs:8-10`：国库 = `kingdom.data.custom_data_long[SaveSchema.KingTreasury]`）。
帝盒的金库 = 它自己的 `long` 字段。**两者不是同一笔钱，不会双计，但也互不可见。**

| 我们的模块 | 它读/写什么 | 帝盒对这些数据做了什么 | 会不会双计/覆盖/打架 | 关掉我们时要不要为它让位 |
|---|---|---|---|---|
| `Core/DataCollector.cs`（GDP/财富采集/富豪榜/贫困税） | 只读 `units_only_alive` + `Actor.money+loot`；`k.getPopulationTotal()` | 无小人模式把普通人变成非实体 ⇒ 我们分母塌成"名人＋兵"；它**没**给你补人口 | **口径失真（不报错）** —— 旧文档 §2.4 的结论在 0.4.7 **仍成立** | 不用让位；若要在面板显示人口，改读 §4.5 |
| `Core/EconomyEngine.cs`（GDP/基尼结果容器） | 纯内存 | 无交集 | — | 见 §6 |
| `Core/NameplateGdp.cs` + `Core/Patches/PatchNameplateGdp.cs:103`（`NameplateText.setText` 前缀） | 我们的 `CityGdp/KingdomGdp` | 帝盒有自己的铭牌库 `GameLibrary/EmpireCraftNamePlateLibrary.cs`，但**没有补 `NameplateText.setText`**（只补 `NameplateText.prepare`，`GamePatches/NameplateTextPatch.cs:17`） | **不冲突**（不同方法）。`[推断]` 双方都往同一条铭牌文本里追加内容时排版可能互相挤 | 不用让位；GDP 数值若要换口径，在 NameplateGdp 里改数据源即可 |
| `Core/Market/`（`MarketBoard`/`NationalMarket`/`LocalMarket`/`SpecialtyCatalog`） | 我们自建价格与特产；`MarketBoard.CityEstates` 从**实体单位**算阶层 | 帝盒有**自己的**四商品市场（粮/木/石/金属）与价格（`MarketSystem.Price:204`），以及月度买卖 | **两套价格模型并行**，互不读对方；都改同城的**原版库存**（我们 `NationalMarket` 走 `takeResource`/`addResources`，帝盒走 `CityResourceTransferSystem.Move`）⇒ **同一批货两边都在搬**，`[推断]` 会出现"货莫名少/多"和对不上的账面 | **建议让位**：帝盒开着就把我们的城际流通关掉（`specialty_enabled=false`），否则两套搬运规则抢同一仓库 |
| `Core/Estates/`（`EstateClassifier`/`EstateProfile`） | 从实体单位 + `Actor.money` 分位算 4 阶层 | 帝盒有**12 阶层**（`SocialClass`）且覆盖虚拟人口 | **不是双计，是"两个真相"**：我们的 4 阶层在无小人模式下只剩名人分布；面板同时显示两套会自相矛盾 | **必须统一**：面板二者只留一个（推荐留帝盒的，见 §4.1） |
| `Core/Treasury/`（`CityTreasury`/`KingdomTreasury`/`TreasuryEngine`/`MoneyFlow`/`AnnualEconomy`） | 城市金库 = 原版 gold；国库 = `rb_*` 键；税收改道 `BehActorGiveTax` 前缀 | **1) 换掉了 `BehActorGiveTax`** ⇒ 我们的税收改道整条链不执行；**2)** 它自己有城库/国库 + 账本 | **"打架"但不"双计"**：我们的 `TreasuryEngine.Settle`（进贡/城主工资/内帑）仍会跑，但**基数（`AnnualTaxInflow`）永远是 0** ⇒ 静默空转 | **必须一起关**（`econ_rework_enabled=false`），否则日志里全是 0 却看不出原因 |
| `Core/BankEngine.cs` / `BankingEngine.cs` | 从 `Actor.money` 抽存款、放贷、货币联动、商业税进我们的国库 | 帝盒不动 `Actor.money` 语义；但它的 `EnterpriseSystem`/`ChargePublicUse` 也在改个体钱包 | `[推断]` 不冲突但**同向放大**：两套都在往个体钱包注/抽钱 | 可以留着（它不抢我们的入口）；但"商业税进国库"这条要跟 §6 的开关一起看 |
| `Core/EconomyCycleModulator.cs` | 读我们 GDP/基尼 → 注币/蒸发 | 帝盒无周期系统 | 无交集 | 可以留（但依赖我们的统计，见 §6） |
| `Core/SpendingEngine.cs` | 富人的钱花掉 → 回流（消费） | 帝盒的 `EnterpriseSystem` 也在做"支出回流"（`GeneralSystems/EnterpriseSystem.cs:12`：「俸禄、军饷(含补发欠饷)、工程款付出去不是凭空消失，而是本城官员、士兵、工匠的收入」） | **语义重叠**：两边都在补救"原版销毁点"，但落在不同账本 ⇒ 会显得"钱变多了两次" | 建议二选一 |
| `Core/LaborEngine.cs` | 按职业发工资（给个体加钱） | 帝盒的 `EconomicCircleSystem`/`EnterpriseSystem`/虚拟人口工资 | `[推断]` 不冲突，叠加会让个体钱包膨胀更快 | 可以留 |
| `Core/LawEngine.cs` / `PolicyEngine.cs` | 读我们的 GDP/基尼做阈值；读世界法则 `world_law_rebellions` | 帝盒有**自己的**法典（`EmpireLaw`）、诉求、制度树；且**重注册原版法则资产** | **`[已核实]` 世界法则重注册仍在**（`GameLibrary/EmpireCraftWorldLawLibrary.cs:34-37` remove+new 原版 `world_law_civ_limit_population_100`）⇒ 旧文档 §2.5 的陈旧缓存风险仍成立 | 见 §6 |
| `Core/UnrestEngine.cs` | 基尼/人均 → 动荡 → 起义 | 帝盒有派系叛乱/苛政/民心（`SocialCrisisSystem` 是**它的**，注意重名！） | **两套叛乱源**（旧文档 §2.6 结论仍成立）；它另有一个 `EmpireCraft.Scripts.GeneralSystems.SocialCrisisSystem`，与我们 `Core/SocialCrisisEngine.cs` 同名不同物，别混 | 见 §6 |
| `Core/SocialCrisisEngine.cs` | 我们的危机链 | 同上 | 同上 | 见 §6 |
| `Core/NationEngine.cs` / `NationPowerEngine` / `NationDiplomacy` | 读我们 GDP 决定国力/外交 | 帝盒有国家实力（`annual_power_population/military`，`KingdomExtension.cs:544-545`）与自己的外交 | 两个"国力" | 可以留（只影响我们自己的加成） |
| `Core/Control/`（`ControlEngine`/`RoadLink`/`RoadBuilder`）+ `Core/ControlMapMode.cs` | 控制力公式（含 `ControlUnrestFactor` → 读我们动荡值） | 帝盒有行政/军府/羁縻等控制概念，且**抢 `Zones.getCurrentMapBorderMode`** | 数值不冲突；**地图模式有真冲突**（§3.3） | 地图模式建议只留一个 |
| `Core/InheritanceEngine.cs` + `PatchInheritance`（`Actor.die`） | 遗产 70/30 | 帝盒也补 `Actor.die`（void 前缀）但做的是别的（舰队/官职/族谱清理） | 可组合 | 可以留（但它依赖我们的金库，见 §6） |
| `Services/OptimeCompatibility.cs`（`BatchActors.u4_deadCheck`） | 条件补丁 | 帝盒也碰 `BatchActors`（`NativeWorldOptimizationPatch`） | 旧文档 §2.1 的"唯一条件重叠"仍成立 | — |

---

## 6. "只留事件系统 + 扮演系统"时的耦合清单

前提：帝盒启用、我们把经济关掉（`econ_rework_enabled=false`）。下面按"会不会坏"分类。
坏法的统一形态是**静默空转**：不报错、不崩，只是数字恒为 0 / 恒为空。

### 6.1 必须一起关（否则行为不可解释）

| 项 | 为什么 | 证据 |
|---|---|---|
| `Treasury.AnnualEconomy` 全链（进贡/城主工资/内帑/国债/专营/皇店） | 税基来自我们的 `BehActorGiveTax` 前缀；帝盒把该 action 换掉后基数恒 0 | `Core/Patches/PatchTaxFlow.cs:38`；`AI/GameAIMain.cs:143-156` |
| `Core/Estates/`（阶层） | 无小人模式下只对"名人"分类，与帝盒 12 阶层并存会给出两套矛盾数字 | `Core/Estates/EstateClassifier.cs:18,116,188`（读 `Actor.money` + 职业） |
| `Core/Market/NationalMarket` + `RoyalVenture`（城际流通/专营收购） | 与帝盒的四商品市场抢同一份原版库存 | `Core/Treasury/AnnualEconomy.cs:190-200`；`MarketSystem.Settle:226` |
| `Core/PolicyEngine`（政策失败的财政判定） | 直接读 `KingdomStats`，没有统计就每个王国都"失败/不失败"二值化失真 | `Core/PolicyEngine.cs:66` |
| `Core/UnrestEngine`（基尼→动荡） | 同上；`GiniThreshold` 判定会恒不触发或恒触发 | `Core/UnrestEngine.cs:85` |
| `Core/SocialCrisisEngine` | 依赖前面的动荡/统计 | `Core/SocialCrisisEngine.cs`（`AnnualPipeline.cs:164` 调用） |
| `Core/NationPowerEngine`（富国强兵） | 读我们人均与帝盒世界人均比较 | `Core/NationPowerEngine.cs:62,69` |
| `Core/EconomyCycleModulator`（周期注币/蒸发） | 读我们 GDP；空转时 `BoomStimulus` 恒 0（不会坏事，但也没意义） | `Core/EconomyCycleModulator.cs:114,311-313` |
| `Core/BankEngine.CollectCommerceTax` + `BankingEngine` | 商业税进我们的国库（而国库现在没别的入口） | `Core/AnnualPipeline.cs:189`；`Core/BankingEngine.cs:78,147` |
| `Core/Control/ControlEngine` | 公式含 `ControlUnrestFactor`（读动荡值）与人口项 | `Models/UnrestConfig.cs:469-475` |

### 6.2 可以留着（不读经济数字，或读的是原版字段/纯 UI）

| 项 | 为什么安全 |
|---|---|
| `Core/InheritanceEngine` + `PatchInheritance` | 只读 `Actor.money`（原版）+ 写我们国库；帝盒不抢 `Actor.die` 的返回值 |
| `Core/LaborEngine`（工资） | 只给个体加钱 |
| 事件系统 `Core/DecisionEvents.cs` / `DecisionEvents.Effects.cs` / `UI/EventWindow.cs` | **但要注意**：`DecisionEvents.cs:568,648` 会用 `KingdomStats` 做条件判定 ⇒ 关掉经济后这两处条件恒为假，事件不会按预期抽到 `[推断]`。要么接受，要么把这两处改成读帝盒（§4.2） |
| 扮演系统（`Core/NationEngine` 的玩家侧、`UI/CabinetWindow*` 的交互壳） | 只是面板与开关；**但显示的 GDP/人口/阶层会变成 0/空**（`UI/CabinetWindow.Pages.cs:169-181`、`CabinetWindow.Diplomacy.cs:136,209-225`、`CityPanelKit.cs:331-335`、`NationPickWindow.cs:133-149`、`EconomyHUD.Overview.cs:34-36`、`RichListWindow.cs:71`） |
| `Core/LawEngine` / `LawAi` 的法律本体 | 法律效果（乘数）不读统计；但 `LawEngine.cs:245,346`、`LawAi.cs:176` 的 AI 决策读 `KingdomStats` ⇒ 同上，AI 会变"瞎" |
| `Core/KingdomMonitorEngine`（继承监测）、`Core/EraEngine`（时代） | `EraEngine.cs:82,152` 读 `KingdomStats` ⇒ 时代判定会失真；监测本体安全 |
| 兵役/人口相关：`Core/PopulationEngine.cs` | 读的是原版单位与城市负担；**但无小人模式下实体单位本来就少**，它的"过度拥挤"判定失真 `[推断]` |
| UI 铭牌 `PatchNameplateGdp` | 若不想显示"我们的 GDP"，**最省事的让位就是把它关掉**（只有这一个补丁的开关在代码里，没有配置项） |
| `Core/Patches/PatchFoodPayment`（消费回补） | 回补目标是**我们的**城市 gold；帝盒启用时它的 `ChargePublicUse` 也在往原版 gold 里付钱 ⇒ 不冲突但会显得钱多，可留可关 |
| `Core/Patches/PatchControlMapMode` | 与帝盒 `ZonesPatch` 抢同一方法（§3.3）；**建议二选一**，不是"留着无害" |

---

## 7. 检测"帝盒已启用"的方案（不写实现）

| # | 方案 | 优点 | 缺点 |
|---|---|---|---|
| A | **程序集扫描**：`AppDomain.CurrentDomain.GetAssemblies()` 里找 `GetType("EmpireCraft.Scripts.ModClass")` 非空的程序集 | 与旧文档的软探测一致；能拿到 `Assembly` 引用，后续所有反射都从它出发；不依赖文件系统 | 只证明"程序集在内存里"。NML 停用（`mod.json.close`）时**不会**加载 ⇒ 恰好等价于"已启用"`[推断]`；但若它因 0.4.7 改了根命名空间则失效（本版仍是 `EmpireCraft.Scripts`，`EC/Scripts/ModClass.cs`） |
| B | **世界法则探测**：`AssetManager.world_laws_library.get("empirecraft_law_no_commoners") != null` | 一行判定；顺便区分"无小人模式"这个更重要的开关（`isEnabledRaw()` 避开缓存）；对"装在哪"不敏感 | 只说明帝盒初始化跑过，**不说明它的经济真的在跑**；且它对原版法则做过 remove+new（`EmpireCraftWorldLawLibrary.cs:34-37`），别的模组也可能重注册 |
| C | **行为表探测**：`AssetManager.tasks_actor` 里 `BehActorGiveTax` 那个 action 的**运行时类型**是不是帝盒的类 | 这是**唯一能证明"我们的税收补丁已经被架空"**的信号（§3.2） | 要遍历任务表的 `list`→`list`，结构属于原版内部；`OriginalBeh => GetType()` 的那些类 id 会是它们自己的名字，只有替换型（`EmpireCraftActorCheckTax`）才是原 id ⇒ 判定必须按类型而不是 id |
| D | **文件探测**：`Mods/EMPIRECRAFT(帝国盒子)/mod.json` 存在 + `worldbox_Data/StreamingAssets/mods/` 下同名情况 | 简单 | 任务书点到的两个安装位置都要查；NML 的启用约定是 `mod.json` 存在、停用改名 `.close`；但它也可能被装成裸 DLL（无目录）⇒ 会漏判 |

推荐组合：**A 作主判据（决定是否启用反射读取层）+ B 作模式判据（决定口径标注）+ C 作一次性告警**
（"检测到帝盒已接管征税行为，本模组税收改道已失效"）。三条都只用现成的 `AppDomain`/`AssetManager`，不需要文件系统。

---

## 8. 对旧文档（`docs/兼容-帝国盒子EmpireCraft.md`）的复核

### 8.1 四条结论逐条复核

| 旧结论 | 现在（0.4.7） | 证据 |
|---|---|---|
| 补丁层零碰撞 | **不再成立**：3 处真实重叠（`Zones.getCurrentMapBorderMode` / `LocalizedTextManager.setLanguage` / `Actor.die`），另有 1 处"行为替换"级冲突（`BehActorGiveTax`） | §3.3 |
| 存档键不重叠 | **仍成立**，但原因不是"键名不同"，而是**它的经济数据根本不写原版存档**（旁路 `EmpireCraftModData.json`） | `Data/DataManager.cs:28,37,378` |
| 无小人模式口径失真 | **仍成立**，且更严重：该法则 `default_state = true`（新世界默认开） | `GameLibrary/EmpireCraftWorldLawLibrary.cs:191-197` |
| 世界法则重注册 | **仍成立**（行号已从旧文档的 `:28` 变为 `:34-37`） | `EmpireCraftWorldLawLibrary.cs:34-37` |

### 8.2 必须点名的错误（避免后人被误导）

旧文档第 3 节与头部回退表声称下列内容"已实施/已回退"，但**它们从来没有存在过**：

| 声称存在的东西 | 事实 | 验证 |
|---|---|---|
| `Core/Compat/EmpireCraftCompat.cs` | **从未存在**（全历史 `git log --all -- '*EmpireCraft*'` 只命中那份 md 文档本身，见提交 `5b5adca`） | `git log --all --oneline --name-only -- '*EmpireCraft*'` |
| `tools/Test-EmpireCraftCompat.ps1`（含 `run_all_tests.ps1` 登记、6 组变异测试） | **从未存在**（`git log --all -- '*Test-EmpireCraftCompat*'` 空） | 同上 |
| `Core/Compat/EmpireCraftPopulation.cs` | **从未存在**（`Core/Compat/` 只在 Optime 兼容期有过文件） | `git log --all --oneline -- 'Core/Compat/*'` |
| 配置键 `empirecraft_aware`（含 6 语言本地化、`Test-ConfigDocs`） | 当前仓库无此键、无 `virtual_pop_note` 本地化条目 | `docs/兼容-帝国盒子EmpireCraft.md` 自述"已回退"；配置实况见 `default_config.json`（仅 `economy_general` 下 10 个键） |
| "门禁 60/60 全绿""BUILD_OK: 389632" | **无法复核**（缺上述脚本，且本仓库当前门禁口径已到 v2.3.1） | — |

⇒ 结论：旧文档的**分析**部分仍有参考价值（口径、法则、性能），但**"实施状态"部分整体不可信**，
后人若按它的"已实施"去查代码会一无所获。本文第 1/2/4/5 节即是对"它没写透的经济系统"的补位。

---

## 9. 未验证 / 查不到

1. `[未验证]` **没有任何运行时实证**：本轮未启动游戏，因此"两模组同开会怎样""无小人模式下我们 HUD 显示什么"全部是推断。
2. `[未验证]` **Harmony 前缀顺序**：`Zones.getCurrentMapBorderMode` 上两个都会 `return false` 的前缀，谁先执行没有实测；
   而它自己的兼容层正是为这一类问题写的补丁（`EC/Scripts/Compatibility/README.md:72-75`），说明"顺序不可假定"。
3. `[未验证]` `TreasuryData`（`EC/Scripts/Data/TreasuryData.cs`，781 B）的可见性与字段 —— 我没有读该文件，
   §4.6 里标的是 `[推断] public`。
4. `[未验证]` `EC/Scripts/Layer/Empire.cs` 里"`Kingdom`/`Empire` → `EmpireData`"的确切访问器名（property 还是 field）。
5. `[未验证]` `ExtensionManager<TKey,TData>._table` 的 `MakeGenericType` 反射路径**没有实机跑过**；
   选定方案前应先做一次最小反射验证（代价：一次启动游戏）。
6. `[未验证]` `CityPopulationSystem.Households(...)` / `CountLivingPopulation(...)` 的确切参数与可见性签名
   （我只核了它们在 `CityPopulationSystem.cs` / 补丁里的**调用形态**）。
7. `[查不到]` 帝盒"科技/制度对经济的加成"的**完整**效果表：我只枚举了 JSON 里的 effect `type` 计数
   （`change_tax_level`×14 / `open_private_land_market`×3 / `resource`×11 / `population`×5），
   没有逐个把 effect 落到代码分支（`InstitutionSystem`/`TechnologySystem` 合计 4000+ 行）。
8. `[查不到]` `TaxErosionSystem.cs:16` 注释提到的"帝国财政页 `EmpireData.fiscal_*`"：本版 `Layer/EmpireData.cs` 里
   **没有** `fiscal_` 前缀字段（最接近的是 `PreviousYearsMoney` / `MilitaryExpenditure*`）⇒ 注释可能已过期，或数据搬到了 `constitutional_economy`。
9. `[未验证]` `EmpireCraftMetaTypeLibrary` 注册的自定义 `MetaType` 枚举值清单（做地图模式互通时需要）。
10. `[已核实为"0 命中"但仅限本版本本地目录]` "它没有 GDP / 特产"这条，范围是 `EC/` 目录内 822 个 `.cs` + JSON；
    不等于作者将来不做。

---

## 10. 附：本文结论怎么快速复核

```powershell
$ec = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox\Mods\EMPIRECRAFT(帝国盒子)'
$s  = Join-Path $ec 'Scripts'

# 版本与规模
Get-Content (Join-Path $ec 'mod.json') -Raw
(Get-ChildItem $s -Recurse -File -Filter *.cs).Count

# 1) 它替换了原版征税行为（不是打补丁）
Select-String -Path (Join-Path $s 'AI\GameAIMain.cs') -Pattern 'OriginalBeh|bt.list.Remove' |
  Select-Object LineNumber, Line

# 2) 它的金库是自建 long，不是原版 gold
Select-String -Path (Join-Path $s 'GameClassExtensions\CityExtension.cs') -Pattern 'public long Money|GetTreasuryBalance|AddMoney\('

# 3) 它的数据不进原版存档
Select-String -Path (Join-Path $s 'Data\DataManager.cs') -Pattern 'EmpireCraftSaveFileName|public static void (LoadAll|SaveAll)'

# 4) 无小人模式默认开 + 重注册原版法则
Select-String -Path (Join-Path $s 'GameLibrary\EmpireCraftWorldLawLibrary.cs') -Pattern 'no_commoners|default_state|library.(list.RemoveAll|dict.Remove)'

# 5) 与我们重叠的三个补丁目标
Select-String -Path (Join-Path $s 'GamePatches\ZonesPatch.cs')     -Pattern 'getCurrentMapBorderMode'
Select-String -Path (Join-Path $s 'Compatibility\CompatLocalization.cs') -Pattern 'setLanguage'
Select-String -Path (Join-Path $s 'GamePatches\ActorPatch.cs')     -Pattern 'Actor\.die'

# 6) 它没有 GDP / 特产概念
Get-ChildItem $s -Recurse -File -Filter *.cs | Select-String -Pattern 'GDP|gdp|特产'
```

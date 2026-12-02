# 交接文档：接缝冻结（5 条并行线的前置）

> 本文自包含，**不依赖任何任务板**。新会话读完可以直接开工。
> 交接时间：2026-11-14 ｜ 交接人：上一轮 Lead（上下文耗尽）

---

## 0. 一句话任务

在「古典经济学」模组里**先冻结接缝**（统一转账入口 + 6 个模块空壳 + 年度挂点 + 配置字段），让后续 5 条功能线能**并行开发且各自可编译**。
**本轮只做骨架，不实现任何业务逻辑。**

---

## 1. 工程与环境（照抄即可）

| 项 | 值 |
|---|---|
| 仓库 | `E:\code\new\工程\wb\ClassicalEconomics` |
| 形态 | NML **源码模组**（`Mods\古典经济学\Source\` 放 .cs，NML 现场编译），`targetGameBuild: 719` |
| 基线 HEAD | `c4950a9` |
| 基线编译 | `EXIT_CODE 0` / `BUILD_OK 652800` / **0 个 error CS** |
| 基线门禁 | **100/100 GREEN** |
| 游戏 | `D:\Program Files (x86)\Steam\steamapps\common\worldbox` |
| 反编译源码 | `E:\code\new\工程\共用游戏源码\ilspy\decomp\base` |

### 编译与门禁（**本机特有，必须照做**）

```powershell
cd 'E:\code\new\工程\wb\ClassicalEconomics'

# 编译（不传 -LibsDir 会找不到依赖，直接 EXIT 1）
.\build_local.ps1 -LibsDir 'E:\code\new\工程\共用游戏源码\libs'

# 门禁（必须先设环境变量，否则 Test-AbandonedBuildMutex 与 performance_audit 会假红）
$env:CLASSICALECONOMICS_LIBS='E:\code\new\工程\共用游戏源码\libs'
.\run_all_tests.ps1 -Layer All
```

### 四个必踩的坑

| 坑 | 现象 | 对策 |
|---|---|---|
| `build_local.ps1` 自动定位 libs 选错目录 | 报一堆 `Missing dependencies` | 显式 `-LibsDir`，或设 `CLASSICALECONOMICS_LIBS` |
| 编辑工具剥掉 `.ps1` 的 BOM | PS5.1 按 ANSI 读中文注释 ⇒ 语法错、门禁整轮中断 | 改完 `.ps1` 跑 `tools\Fix-Ps1Bom.ps1` |
| 编辑工具把 `.cs` 行尾翻成 CRLF | `git diff` 整文件翻新（几百行噪声） | 提交前 `git diff --stat` 扫一眼；本项目 `.cs` = **UTF-8 无 BOM + 纯 LF** |
| PowerShell `Get-Content` 行号偏小 | 本仓 `.cs` 是裸 LF，`Get-Content` 不认，行号系统性偏小 | 取行号用 `read` / `grep` / `Select-String`，**不要用 `Get-Content`** |

---

## 2. 已核实的 API 签名（**直接用，不要再猜**）

`LedgerTransfer` 要包的就是这四家：

```csharp
// Core\Treasury\CityTreasury.cs
internal static int  Get(City c)
internal static int  Deposit(City c, int amount, FlowKind kind, string reason)   // 返回实际入账
internal static int  Withdraw(City c, long want, FlowKind kind, string reason)   // 返回实际扣出

// Core\Treasury\KingdomTreasury.cs
internal static long Get(Kingdom k)
internal static long Deposit(Kingdom k, long amount, FlowKind kind, string reason)
internal static long Withdraw(Kingdom k, long want, FlowKind kind, string reason)

// Core\NationEngine.cs
public   static void AddTreasury(long amount)
public   static bool TrySpend(long amount)

// Core\GameHelpers.cs
public   static Kingdom FindKingdom(long kingdomId)

// 原版 Actor（decomp\base\Actor.cs）
public   int money            // 读写钱包（W5）
public   void addMoney(int)   // 入账
// ⚠️ 扣款 API 尚未核实（spendMoney 的真实签名没确认）⇒ Resident 先只支持「入账」，扣款留 TODO
```

**重要设计结论**：`LedgerTransfer` 用**对象重载**（直接传 `City` / `Kingdom` / `Actor`），**不要按 id 查找** —— `City` / `Actor` 的按 id 查找 API 尚未核实（`World.world.cities.get(id)` 是否存在未确认），传对象可完全绕开这个风险。

**`FlowKind` 复用现有的**（`Tax` / `Tribute` / `Inheritance` / `Trade` / `Salary` / `PrivyPurse` / `Consumption` / `Monopoly` / `RoyalVenture`）—— **绝对不新增**，新增要同步 `Core\Treasury\MoneyFlow.cs` 的三处聚合 switch（`:143` / `:158` / `:183`），漏改会让新钱流静默消失。

---

## 3. 要交付的 8 个文件 + 2 处改动

> **namespace 一律照抄同目录既有文件的 namespace**（例如 `Core\Treasury\` 下的文件抄 `namespace EconomyMod.Core.Treasury`），不要自创。

### ① `Core\Treasury\LedgerTransfer.cs`（**真实实现**）

```csharp
internal enum LedgerKind { Resident = 0, City = 1, Kingdom = 2, Player = 3 }

/// 返回**实际**转移额（余额不足时可能 < amount）；失败返回 0。
/// 守恒铁律：调用前后「所有账户总额」必须不变，禁止在此造钱/销钱。
internal static long Transfer(LedgerKind from, object fromRef,
                              LedgerKind to,   object toRef,
                              long amount, string reason)
```

- `fromRef` / `toRef` 真实类型：`Resident`→`Actor`、`City`→`City`、`Kingdom`→`Kingdom`、`Player`→`null`（玩家国库是单一账户，无 id）
- 分派规则：
  - `City` → `CityTreasury.Withdraw / Deposit`（注意 `Deposit` 收 `int`、`Withdraw` 收 `long` 返回 `int`，做安全转换）
  - `Kingdom` → `KingdomTreasury.Withdraw / Deposit`
  - `Player` → `NationEngine.TrySpend / AddTreasury`
  - `Resident` → `Actor.addMoney`（只做入账；扣款留 TODO 注释）
- 每次成功 `MoneyFlow.Record(...)`（复用现有 FlowKind）
- **全程 try/catch**，异常返回 0 + `Debug.LogWarning`，绝不炸游戏
- 若 `from` 扣款额 < `amount`，则只按实际扣到的额度入 `to`（**不得凭空补差**）

### ② `Core\NewSystems\AnnualDispatcher.cs`（新建）

```csharp
internal static void RunYear(int year)
{
    try { Estates.TaxAi.RunYear(year); } catch (System.Exception) { }
    try { Cabinet.CorruptionEngine.RunYear(year); } catch (System.Exception) { }
    try { Unrest.StabilityEngine.RunYear(year); } catch (System.Exception) { }
    try { Trade.TradeWar.RunYear(year); } catch (System.Exception) { }
    try { Military.Caravan.RunYear(year); } catch (System.Exception) { }
}

/// 每帧轻量轮询（给 Caravan.Poll 用）。**必须内含早退**，常态开销接近零。
internal static void Poll()
{
    try { Military.Caravan.Poll(); } catch (System.Exception) { }
}
```

### ③~⑧ 6 个模块空壳（**签名齐全、方法体空，必须能编译**）

每个文件头写一段 `/// <summary>` 说明将来做什么 + 一句「**本壳供后续功能线填充，勿在此实现业务逻辑**」。

| 文件 | 必须有的成员 | 空实现返回 |
|---|---|---|
| `Core\Estates\TaxAi.cs` | `internal static void RunYear(int year)` | `{ }` |
| `Core\Cabinet\CorruptionEngine.cs` | `internal static void RunYear(int year)`<br>`internal static long EmbezzledThisYear { get; }` | `{ }` / `=> 0L` |
| `Core\Unrest\StabilityEngine.cs` | `internal static void RunYear(int year)`<br>`internal static int GetKingdomStability(long kingdomId)`<br>`internal static int GetCityStability(City city)` | `{ }` / `=> 100` |
| `Core\Trade\TradePolicy.cs` | `internal static int GetTariffPercent(Kingdom k)`<br>`internal static bool IsEmbargoed(Kingdom from, Kingdom to)` | `=> 0` / `=> false` |
| `Core\Trade\TradeWar.cs` | `internal static void RunYear(int year)`<br>`internal static bool IsTradeWar(Kingdom a, Kingdom b)` | `{ }` / `=> false` |
| `Core\Military\Caravan.cs` | `internal static void RunYear(int year)`<br>`internal static void Poll()` | `{ }` / `{ }` |

> `Caravan.Poll()` 的空实现里**必须真的早退**（例如 `if (!UnrestConfig.Instance.CaravanEnabled) return;`），因为它是每帧调用的。

### ⑨ `Models\UnrestConfig.cs` —— **一次性加满这 15 个字段**

只加字段 + 默认值 + 一句中文注释。**不要**加 locale 键、**不要**动 `default_config.json`（这些是内部调参，不进设置页）。

```csharp
// ===== AI 税率 =====
public bool  TaxAiEnabled = true;      // AI 国家是否自动调逐城税率
public float TaxAiStrength = 1.0f;     // 调整强度系数
public int   TaxAiHoldYears = 3;       // 玩家手动改过该城后，AI 几年内不碰

// ===== 贡率 =====
public float TributeRateBase = 0.5f;   // 城→国基准贡率（对齐原版 base_tax_rate_tribute）
public bool  TributeUseVanilla = false;// true = 回退原版 getTaxRateTribute()

// ===== 贪污 =====
public bool  CorruptionEnabled = true;
public float CorruptionMayorRate = 0.05f;  // 市长每年从城账划走私比例
public float CorruptionKingRate = 0.10f;   // 国王每年从国库划走私比例

// ===== 稳定度 =====
public bool  StabilityEnabled = true;
public float StabilityUnrestWeight = 1.0f; // 稳定度对动荡阈值的影响权重

// ===== 贸易政策 / 贸易战 =====
public bool  TradePolicyEnabled = true;
public bool  TradeWarEnabled = true;

// ===== 商队 =====
public bool CaravanEnabled = true;
public int  CaravanPerKingdom = 2;     // 每国最多同时存在的商队数
public int  CaravanGlobalMax = 12;     // 全图上限，防单位爆掉
```

### ⑩ `Core\Treasury\AnnualEconomy.cs` —— 插一处年度调用

位置：`:190`（`PerfCounters.EndSub("ArmyNaming", subArmy);`）**之后**、`:195`（`try { Core.InheritanceEngine.FlushAnnualEstateLog(); }`）**之前**。

```csharp
// 【接缝】新系统年度入口（AI税率/贪污/稳定度/贸易战/商队）
// 位置契约：所有钱流已结算完、MoneyFlow.OnYearBoundary() 之前
long subNewSys = PerfCounters.BeginSub();
try { Core.NewSystems.AnnualDispatcher.RunYear(year); } catch (System.Exception) { }
PerfCounters.EndSub("NewSystems", subNewSys);
```

**严禁新增 `AnnualStage`** —— `tools\Test-StagedPipeline.ps1` 用正则冻结了枚举顺序，新增必红。

### ⑪ `EconomyModMain.cs` —— 插一处每帧轮询

在 `UpdateCore()` 末尾（`EconomyTickRunner.Update` 里那串每帧 tick 的最后）加：

```csharp
try { Core.NewSystems.AnnualDispatcher.Poll(); } catch (System.Exception) { }
```

---

## 4. 硬约束（违反会破坏已绿的门禁）

1. **本题只做骨架，禁止实现业务逻辑** —— 6 个空壳留空，`LedgerTransfer` 只做分派 + 记账 + 守恒。
2. **钱一分不能变**：本轮的 `LedgerTransfer` **没有任何调用方**，所以对现有行为零影响；将来接入时必须保证守恒。
3. 不新增 `AnnualStage`、不新增 `FlowKind`、不改 `SaveSchema` 的任何键。
4. 改完 `.ps1` 必须跑 `tools\Fix-Ps1Bom.ps1`；`.cs` 保持 UTF-8 无 BOM + 纯 LF。
5. 每加一批就编译一次，**不要一次改完再编译**。

---

## 5. 验收（必须全部满足）

```powershell
# 1) 编译绿
.\build_local.ps1 -LibsDir 'E:\code\new\工程\共用游戏源码\libs'
#   => EXIT_CODE: 0 且 errors.txt 无 error CS
#   => BUILD_OK 会从 652800 增大（新增文件）

# 2) 门禁绿（必须 100/100）
$env:CLASSICALECONOMICS_LIBS='E:\code\new\工程\共用游戏源码\libs'
.\run_all_tests.ps1 -Layer All
#   => RUN_ALL_TESTS_GREEN: 100/100 gates passed
```

**最后回一句话**：`空壳全部可编译，5 条线可以并行开工。` + 编译数字 + 门禁数字。

---

## 6. 完成后：5 条线并行（各自的写作用域，互不重叠）

接缝落地后，这 5 条可以**同时开工**，因为空壳已经让"调用不存在的类"这个坑消失了：

| 线 | 内容 | 只许碰这些文件 | 关键依据 |
|---|---|---|---|
| **P0** | AI 逐城税率决策 | `Core\Estates\TaxAi.cs` | 对标「经济新生」`EstateEngine.cs:1044 RunKingAi()`：`step = 国库档位(±1) + 民安≥60(+2) + 民怨<35(−2) + 控制<0.5(−1) + 城富>3000(+1)`，clamp ±3；分 贵族×2/市民×3/平民×1/士兵×1；0~0.60，平民保底 0.10；玩家国跳过 |
| **P2a** | 贪污 | `Core\Cabinet\CorruptionEngine.cs` | 现成雏形：`Core\RulerEngine.cs:160 TreasurySkim(kingdomId, income)` 已在扣「贪婪10%/欺诈5%」，**但钱蒸发了** ⇒ 改成走 `LedgerTransfer` 进国王个人账户 |
| **P2b** | 稳定度 | `Core\Unrest\StabilityEngine.cs` + `Core\UnrestEngine.cs`（只改阈值入口） | 入口：`UnrestEngine.cs:547 EffectiveGiniThreshold()`；公式 `稳定度 = 100 − 税率压力(0~40) − 饥荒(0~20) − 战争(0~20) − 贸易战(0~12)` |
| **P3** | 贸易政策 + 贸易战 | `Core\Trade\TradePolicy.cs` + `Core\Trade\TradeWar.cs` + `Core\NationDiplomacy.cs`（只挂宣战理由） | 挂点：`NationDiplomacy.cs:212 DeclareWar` / `:221 StartWarBetween`；闭环：被课高关税→累积敌意→提关税反制→禁运→贸易战当宣战理由 |
| **P4** | 商队（**生成新单位** + 地图标志） | `Core\Military\Caravan.cs` + 新建商队图标相关文件 | 用户定：**往返制**（A→B→A 循环）+ 全图上限（`CaravanPerKingdom` / `CaravanGlobalMax`）；**地图标志风格对齐国王/市长/军队**，可参考既有 `Core\NameplateGdp.cs` 与 `Core\Patches\PatchArmyLabel.cs` 的做法 |

### P0 的满意度替代方案（**关键，已核实**）

「经济新生」有 `satNoble/satBurgher/satCommoner` 阶层满意度，**我们没有**。替代方案：
- 原版 `Actor.getHappiness()` 是 **public**（`decomp\base\Actor.cs:3075`）
- `City` 能拿居民列表（`decomp\base\City.cs:442` 用 `base.units`）
- 阶层判定用现成的 `Estates.EstateClassifier.EstateOf(actor, burgherLine)`
⇒ **按阶层求人均 happiness**，即可等价替代经济新生的三阶层满意度。

---

## 7. 参考：本仓库的纪律（别踩）

- **部署是源码式**：只能 `tools\deploy_source.ps1`；**`deploy_local.ps1` 是 DLL 式死代码**，一旦它把 DLL 放进部署目录，NML 判 precompiled 会**跳过源码编译静默跑旧代码**。
- **门禁是源码正则形状断言**（100 个里 ~94 个读 `.cs` 文本），改被断言的代码要同步改锚点；且 `run_all_tests.ps1` **不含编译** ⇒「门禁全绿」不蕴含「能编译」，两个都要跑。
- **存档键**只许在 `Core\SaveSchema.cs` 出现字面量；历史键值逐字冻结，废弃键保留常量并标「禁止复用」。
- **年度只走 `AnnualPipeline` 的 18 个阶段 + `AnnualEconomy.RunYear`**，不许自己加阶段。

---

*本文由上一轮 Lead 交接生成。基线：HEAD `c4950a9` / 编译 `652800` / 门禁 `100/100`。*

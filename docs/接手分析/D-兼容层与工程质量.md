# D 线：兼容层 · 补丁面 · 门禁/构建/发布体系审计

> 只读静态审计。执行方式：读源码 / 读门禁脚本 / 读 git 历史，**未运行游戏、未执行任何构建或 Test-*.ps1**。
> 证据格式 `文件:行`；行号均用 UTF-8 感知的读取方式核对过（注意：PowerShell 5.1 `Get-Content` 读无 BOM 中文 .cs 会按 ANSI 解码并把行合并，**行号会整体偏移**，本报告不以 `Get-Content` 行号为准）。
> 标注：**【确证】** = 代码/文件直读可验证；**【推断】** = 由结构推出的风险，未在实机复现。
> 代码基线：123 个 `.cs` / 34,362 行（非空行）/ `mod.json` version 2.3.5 / targetGameBuild 719 / git HEAD `1192a35`，工作树干净。

---

## ① 兼容层与补丁面的真实结构

### 1.1 兼容层是"纯反射 + 文件/程序集双判据"，不是编译期依赖

- 三家识别靠**字符串 token**：`CompatMode.Known` = 帝盒 `empirecraft / 帝国盒子`、外交大修 `diplomacy_overhaul / 外交大修`、近代战争 `early_modern_war / earlymordenwar / re-earlymordenwar / 近代战争`（`Core/Compat/CompatMode.cs:79-84`）。**【确证】**
- 检测**文件判据**：扫三个根 `<game>\Mods`、`<game>\worldbox_Data\StreamingAssets\mods`、`<steamapps>\workshop\content\1206560`，逐目录要求存在 `mod.json`，把"目录名 + mod.json 全文"小写后做 `Contains`（`CompatMode.cs:283-341`、`376-401`）。**【确证】**
- 检测**程序集判据**：`AppDomain.CurrentDomain.GetAssemblies()` 里按类型全名找（`CompatMode.cs:406-449`、`CompatMetrics.cs:80-116`、`DujMetrics.cs:101-116`）。不 `Assembly.Load`、不 `Type.GetType("第三方")`（`CompatMode.cs:42`、`CompatMetrics.cs:18`）。**【确证】**
- 反射读写全部**逐项 try/catch + out 失败返回**，调用方保持原值（`CompatMetrics.cs:728-956`、`DujMetrics.cs:245-510`）。**【确证】**

**结论：是纯反射，且"单点失败不抛异常"这一条执行得很彻底。** 但"失败即等于没有该能力"只保证了**不崩**，不保证**语义正确**（见 1.3）。

### 1.2 让位矩阵在代码里的真实表达（三层只剩两层）

| 第三方 | 检测 | 是否真闸门 | 让位内容 | 证据 |
|---|---|---|---|---|
| 帝盒 EMPIRECRAFT | 文件 OR 程序集 | **是**（`Active`） | 8 个年度阶段 + 原版年界链 + 3 个钱流补丁 + 20 余处引擎 + 面板整块换源 | `CompatMode.cs:169-178`；`Core/AnnualPipeline.cs:153-169,189`；`Core/Patches/PatchAnnualEconomy.cs:64`；`Core/Patches/PatchTaxFlow.cs:43-47` |
| 外交大修 Diplomacy Overhaul | 文件 OR 程序集，且帝盒不在场 | **是**（`DujActive`） | 只有两件事：税链城主分支让位、法典页整页换成它的 12 条政策；另有 `DujTreasuryHook` 跟随它的国库窗口 | `CompatMode.cs:154-157,184-193`；`Core/Patches/PatchTaxFlow.cs:123-127`；`UI/CabinetWindow.Pages.cs:32`；`Core/Compat/DujTreasuryHook.cs:37-64` |
| 近代战争 Re-EarlyMordenWar | 仅文件 token | **否 —— 全仓无任何读取处** | 无 | `CompatMode.cs:160-163` 定义了 `EmwDetected`，`grep -r "EmwDetected"` 只有这一处定义，**零调用** |

**【确证】** `EmwDetected` 是死属性：第三个"层"只在 `Evidence` 文案和注释里存在，实际不接管任何东西。任务里说的"三层让位矩阵"在代码里是 **2 层生效 + 1 层装饰**。

### 1.3 降级路径不是 fail-safe：会"以为兼容了其实全缺"

关键在 `Active` 的判据宽度：

```
// CompatMode.cs:142-145
internal static bool EcDetected { get { Probe(false); return _hit[SigEc] || EcAssemblyPresent(); } }
// CompatMode.cs:169-178
internal static bool Active { get { ... return EcDetected; } }
```

即：**只要 `<Mods>\<某目录>\mod.json` 的目录名或内容里含 `empirecraft` / `帝国盒子`，`Active` 就为真** —— 完全不要求帝盒的程序集真的进了 AppDomain，也不要求任何一项反射真的解析成功。而 `Active` 为真会做的事是**关掉我们自己的东西**（`AnnualPipeline.cs:153-169` 的 8 个阶段、`PatchAnnualEconomy.cs:64` 的原版年界链、三个钱流补丁、20 余处引擎闸门）。

于是有一条完整的"静默熄火"路径：**【推断，未实机复现】**
1. 玩家装了帝盒，但 NML 编译它失败 / 版本不匹配 / 被 `.close` 之后又装了新版目录 → `mod.json` 仍在盘上；
2. 文件判据命中 ⇒ `Active = true` ⇒ 我方 8 个年度阶段 + 钱流补丁全部早退；
3. 帝盒程序集没进 AppDomain ⇒ `CompatMetrics.Resolve()` 全部为 null ⇒ `TryPopulation/TryKingdomFiscal/TryTreasury` 全返回 false；
4. 面板走 `CompatMode.Active` 分支读帝盒口径 ⇒ 全"缺"；`OverrideKingdoms` 直接 `return`（`CompatMetrics.cs:687` `if (_mReport == null) … return`）。

结果：**我们关了，它没接上**。这与注释里记录的 P0 事故（`CompatMode.cs:23-26`）是**同一类错误的镜像**：那次是"外交大修被判成帝盒 ⇒ 关了自己没人接"，这次是"帝盒没跑起来但被判成在场 ⇒ 关了也没人接"。当时只修了"谁算帝盒"，没修"帝盒是否真的可用"。

**唯一的可观测性**是软性的：`compat_probe.txt` 与启动日志里会出现 `帝盒版本=… 反射：人口=缺 控制力=缺 金库=缺`（`CompatMode.cs:479-505`、`540-551`、`CompatMetrics.cs:959-976`）。但**没有任何断言/门禁/自动降级**把它和 `Active` 挂钩，玩家也不会去看这个文件。

同类宽度问题（**假阳**）：`CompatMetrics.Present()` 的兜底是**按简单类型名**扫全 AppDomain —— `KingdomExtension`、`CityExtension`、`TreasurySystem`、`MarketSystem`、`CityPopulationSystem`、`EmpireManager`、`AdministrativeControlSystem`（`CompatMetrics.cs:106-116` 与 `128-186`）。这些都是极其通用的名字：**【推断】** 任何别的模组（或未来某版本本体）定义了同名类型，都会被判成"帝盒在场" ⇒ 再关掉我们整套经济。

### 1.4 兼容模式下 GDP 口径混用（数值可信度）

`OverrideKingdoms` 在帝盒 `TreasurySystem.Report` 返回 0（实测吞"它的 Enabled 闸"）时，**用金库余额冒充收入**，并写进面板的 GDP 位：

```
// CompatMetrics.cs:700-707
if (income <= 0 && hasTreasury && treasury > 0) income = treasury;
if (income <= 0) continue;
st.GDP = income;                       // 面板「GDP」位 = 它的年收入（口径见 docs）
```

**【确证】** 注释自认口径是"年收入"，但兜底后实际可能是"余额"。同列数据在不同王国间可能一个来自收入、一个来自余额，趋势图与排行榜据此排序。

### 1.5 补丁面：12 个补丁，6 处 Prefix 覆盖原版方法

登记表 `Core/PatchInstaller.cs:25-39` 共 **12** 条；（`PatchInstaller.cs:8` 注释仍写"本模组有 5 处 Harmony 补丁" —— 文档漂移）。

**真正"接管原版"的 Prefix（返回 false 抑制原方法）**：

| 补丁 | 目标 | 覆盖点 | 性质 |
|---|---|---|---|
| `PatchTaxFlow` | `BehActorGiveTax.execute` | `PatchTaxFlow.cs:108,115,133,175`（**整个方法被接管**，只给 `__result`） | 原版钱流全量改写 —— 跨模组冲突头号风险 |
| `PatchFoodPayment` | 进食/购买链 | `PatchFoodPayment.cs:181,194`（"跳过原版，原版会按 money_cost 再扣一次"） | 条件接管，取决于 `market_takeover` 开关 |
| `PatchControlMapMode` | `Zones.getCurrentMapBorderMode / getForcedMapMode`、`MetaTypeAsset.getZoneOptionState`、`MetaTypeExtensions.AsString` | `PatchControlMapMode.cs:89,108,123,139` | **显示层**；且明确"兼容模式下也照常安装" |
| `PatchArmyLabel` | `DebugConfig.isOn` | `PatchArmyLabel.cs:148`（只改两个枚举值） | 局部 |

其余的 `PatchInheritance`（`PatchInheritance.cs:114` 是 `void` Prefix，只捕获状态）、`PatchNameplateGdp`（`PatchNameplateGdp.cs:127` 是 `void` Prefix + `ref string`）、`PatchAnnualEconomy`（纯 postfix）、`LawSave/NationSave/KingdomWindowIntegration`（存读档 postfix）**都不抑制原方法**。**【确证】**

`PatchTaxFlow` 在 `CompatMode.Active` 时**根本不安装**（`PatchTaxFlow.cs:43-47`），S2 时把城主分支在运行时放行（`PatchTaxFlow.cs:123-127`）。这套设计比"装了再让位"更干净。

**`PatchControlMapMode` 是策略上的孤例**：它是唯一一处"明知道帝盒可能也 patch 同一方法、但决定不让位"的地方（`PatchControlMapMode.cs:32-37` 注释："恢复安装；若帝盒也 prefix 同一方法，Harmony 会按安装顺序叠加"）。**【确证】** 后果是显示层"两边都接管、谁先装谁赢"——与我们整体"帝盒在场就整体让位"的口径不一致；两个模组都 prefix `getForcedMapMode` 时，**先返回 false 的那个赢**，另一方的地图模式静默失效。

### 1.6 补丁失败**不可观测**（"装上但不执行"的同族隐患仍在）

`PatchInstaller.InstallAll()` 用 `try { p.Install(); ok++; } catch { fail++; }` 计数（`PatchInstaller.cs:84-99`），但**每个 TryInstall 自己把异常吞掉并 return**：

- `PatchTaxFlow.TryInstall`：目标方法找不到 → `Debug.LogWarning` + `return`（`PatchTaxFlow.cs:49-54`）；安装抛异常 → `Debug.LogWarning` + `return`（`PatchTaxFlow.cs:59-62`）。
- `PatchAnnualEconomy.TryInstall`：同样 `Debug.LogWarning` + `return`（`PatchAnnualEconomy.cs:36-48`）。
- 反例（写法正确）：`PatchControlMapMode.TryInstall` 用 `throw new MissingMethodException(...)`（`PatchControlMapMode.cs:41-66`），失败会被 `InstallAll` 记为 fail。

**【确证】** 于是同一行"补丁安装完成: 成功 12 / 失败 0"（`PatchInstaller.cs:99`）在**6 个补丁实际没装上**时也可能照常输出。而这正是历史事故（"Harmony postfix 装上但不执行"）的判定依据 —— 现在这条依据本身不可信。`_installed = true` 在方法第一行就置位（`PatchTaxFlow.cs:37-38`），失败后**永不重试**。

### 1.7 `DujMetrics.TryEnact` 是 fail-open（可能"报成功但改了第 0 档"）

```
// DujMetrics.cs:313-323
object bill = Activator.CreateInstance(_tBill);
SetField(bill, "policy", pPolicy);   // 字段名变了 ⇒ 静默 no-op
SetField(bill, "option", pOption);   // 同上
SetField(bill, "player", true);
_mEnact.Invoke(null, new object[] { pKingdom, bill });
return true;                          // 无条件成功
```

`SetField` 找不到字段就什么都不做（`DujMetrics.cs:326-330`）。**【确证】** 若外交大修改了 `Bill` 的字段名（或 `Bill` 变成带参构造），我们会拿到一个"默认 Bill"照样 `Enact`，然后 `return true`，调用方以为改档成功。**这是本层唯一的写入口，建议改成"写入后回读校验"**。

---

## ② 门禁体系量化评估

### 2.1 规模

| 指标 | 数值 | 取法 |
|---|---|---|
| `tools/Test-*.ps1` | **106** 个 | 目录实测 |
| 门禁脚本总行数 | 13,155 行 | 同上 |
| `run_all_tests.ps1` 调度 | 106 + `performance_audit.ps1` | `run_all_tests.ps1:72-115` |
| `performance_audit.ps1` 内 `Assert-SourcePattern` | **37** 处 | `performance_audit.ps1` |
| 变异测试（Test-Mutation） | **367** 例，集中在 12 个门禁 | 见 2.4 |

### 2.2 断言方式分类（这是本节核心数字）

按"是否真的执行代码"分：

- **真行为断言：6 / 106（5.7%）** —— 编译并运行独立 C# 不变式程序或调用 csc：
  `Test-TopNBoundary`、`Test-DamageShare`、`Test-InheritanceScan`、`Test-InheritanceSliced`（`csc.exe` 在 `Test-TopNBoundary.ps1:6`、`Test-DamageShare.ps1:6`、`Test-InheritanceSliced.ps1:122-128`）、`Test-WealthTaxFusedPass`（`:91`），加 `Test-EconReworkSchema` 的编译段。
- **源码形状断言（读 .cs 文本 + 正则/字符串）**：**100 / 106（94%）** —— 其中 99 个用 `ReadAllText/Get-Content` 读源码，97 个显式引用 `.cs` 路径。

这**不是审计者的推断，而是仓库自己的结论**：

```
docs/门禁分层说明.md:12
本项目 69 个 `tools\Test-*.ps1`（另有 `performance_audit.ps1` 作为第 70 道）全部是**源码正则断言**
—— 它们检查的是「代码长什么样」，而它们想保护的其实是「代码跑起来必须满足什么」。
```

（同时这句话本身也漂移了：写的是 69 道，实际 106 道。）

### 2.3 空转 / 可轻易假绿的门禁

| 门禁 | 现象 | 证据 | 后果 |
|---|---|---|---|
| `Test-ExactRedistribution` | 全部内容是"源码里不许出现 `const int MaxScan` / `scanned > MaxScan`"，改名即永久绿 | `tools/Test-ExactRedistribution.ps1:5-10` | 断言的真实对象（是否精确再分配）从未被验证 |
| `performance_audit.ps1` 源文件数门槛 | `$sourceCount -lt 39`，实际 123 ⇒ 删掉 84 个文件仍绿 | `performance_audit.ps1:66` | 近乎恒真 |
| `Test-BuildHygiene` 告警预算 | `errors.txt` 不存在时打印 `BUILD_HYGIENE_SKIP` 并**继续绿**；而 `errors.txt` 被 `.gitignore` 忽略 | `tools/Test-BuildHygiene.ps1:86`；`.gitignore` 中 `errors.txt` | 新克隆/未构建时该项**必然空转**，且输出不显眼 |
| `Test-DocConsistency` | 反漂移只校验"事件数 346"这一件事（5 个文件里出现过这个数字） | `tools/Test-DocConsistency.ps1:26-58` | 版本号、文件数、门禁数、行数**全部无门禁**（见 ③ H6） |
| `run_all_tests.ps1` 层级表 | 106 个里只登记 19 个（且 `Test-RegimeChangeSwitch.ps1` **文件不存在**），其余 88 个一律 `Contract` 硬门禁 | `run_all_tests.ps1:27-53` | "分层"名存实亡；`-AllowShapeDrift` 只能放过 18 个 |

### 2.4 变异测试是唯一的"防空转"机制（应保留并推广）

12 个门禁自带 367 例变异（`Test-CompatMode` 74、`Test-SideBar` 63、`Test-FlowTrend` 42、`Test-DujYield` 40、`Test-CompatYield` 37、`Test-EventNewspaper` 37、`Test-ArmyLabelToggle` 15 …）。做法是**在内存里改坏源码文本再跑一次校验函数，要求它变 RED**（例：`Test-CompatMode.ps1:445-447`）。

**【确证】** 这证明"正则本身是敏感的"，但**不能证明"被断言的形状等于正确行为"** —— 形状与行为之间的那一步转移，仍然只由人保证。

### 2.5 哪些门禁在**阻碍重构**

1. **要求精确语句序列**：`performance_audit.ps1:94` 断言 `long per = amount / poorCount;.*long remain = …;.*long give = …;.*AddPositiveMoney(a, give);.*given += give;` 必须按此顺序出现。换变量名、抽函数、拆行即红 —— 而它想保护的是"余数不丢"，这是可以真断言的。
2. **把实现细节写成契约**：`Test-CompatMode` 断言 `SkipInCompat` 的 `case` 列表必须**恰好**等于某个集合（`Test-CompatMode.ps1:119-122,187-195`），以及 `CompatMode.Active` 只许在 35 个白名单文件里读（`:77-117,131-142`）。这两条对"防止偷偷改到别处"有效，但任何结构调整都必须同步改门禁表 → 典型的**门禁与实现耦合**。
3. **断言的目标已不存在**：`performance_audit.ps1:80-93` 两条"革命再分配"断言锚定的代码 2026-10-17 已随革命路径删除，现以"已接受基线 + StillValid 守卫"挂起（4 个基线）。这是仓库处理"过期门禁"的**正确姿势**（守卫反向：代码里重新出现 `actualExtract|perKingdom` 就变红），值得肯定，但也说明历史上确实有一批断言是先于实现写死、后来烂在里面的。

### 2.6 聚合口径：全绿 ≠ 能编译

```
run_all_tests.ps1:104
$audit = Invoke-PsFile -Path $auditPath -ArgumentList @('-SkipBuild')
```

`performance_audit.ps1` 只有在**不带** `-SkipBuild` 时才调 `build_local.ps1`（`performance_audit.ps1:56-61`）。而聚合入口**永远带 `-SkipBuild`**。**【确证】** 所以 `RUN_ALL_TESTS_GREEN` 这一行**不蕴含"代码能编译"**：100 个正则门禁 + 5 个 C# 不变式可以在源码文本自洽的前提下全绿，而 csc 报 100 个 CS 错误。这是本仓库"编译绿 / 门禁绿 / 部署绿"三者之间**最宽的一条缝**。

---

## ③ 缺陷清单

### 高严重度

**H1 —— 兼容判据只认"文件在"，不认"对方真的可用"（以为兼容了其实全缺）**
- 证据：`Core/Compat/CompatMode.cs:142-145,169-178`（`EcDetected` = 文件命中 OR 程序集命中，`Active` 直接取它）；`Core/AnnualPipeline.cs:153-169,189`；`Core/Patches/PatchAnnualEconomy.cs:64`；`Core/Patches/PatchTaxFlow.cs:43-47`；`Core/Compat/CompatMetrics.cs:687`（`_mReport == null` 直接 return，不降级）。
- 影响：帝盒装而没跑起来时，我方 8 个年度阶段 + 原版年界链 + 3 个钱流补丁 + 20 余处引擎全关，帝盒又不提供数据 ⇒ 经济系统**静默不动**，且只有一行日志/probe 文件暗示。
- 严重度：**高**（功能静默丧失，用户可见后果是"经济不变了"，但所有门禁仍绿）。【推断，未实机复现】

**H2 —— 补丁安装成功计数不可信（"装上但不执行"的同族）**
- 证据：`Core/PatchInstaller.cs:84-99`（成功由"没抛异常"决定）vs `Core/Patches/PatchTaxFlow.cs:49-54,59-62`、`Core/Patches/PatchAnnualEconomy.cs:36-48`（内部 catch 后 `return`，不抛）；`_installed=true` 前置（`PatchTaxFlow.cs:38`）导致失败不重试。
- 影响：日志"成功 12 / 失败 0"在多个补丁未生效时照样输出；排障方向被误导。
- 严重度：**高**。

**H3 —— 两套互斥的部署脚本并存，跑错那个会静默跑旧代码**
- 证据：`deploy_local.ps1:17-45`（找"含 `EconomyMod.dll` 的目录"并覆盖 DLL）vs `tools/deploy_source.ps1:11-19`（自述"0.51 是源码式模组，旧的 deploy_local 会 DEPLOY_RED"）与 `tools/deploy_source.ps1` 第 3b 段（显式删除残留 `EconomyMod.dll`，理由是"NML 判定 detected as precompiled, compilation phase will be skipped —— Source\ 根本不编译，游戏跑的是那个旧 DLL"）；`docs/架构说明.md:195` 也写明不符。
- 影响：一旦有人（或某次脚本串联）跑了 `deploy_local.ps1` 且恰好命中一个旧目录，`Mods\古典经济学\` 里同时出现 `Source\` 与 `EconomyMod.dll` ⇒ NML 跳过源码编译 ⇒ **改了没效果**，而 `_dev-build.txt`/时间戳仍显示"已部署"。
- 严重度：**高**（最恶劣的假绿）。

**H4 —— 聚合门禁不编译（全绿不代表能编译）**
- 证据：`run_all_tests.ps1:104` 恒传 `-SkipBuild`；编译只在 `performance_audit.ps1:56-61` 的非 SkipBuild 分支。
- 影响：重构后可能"106 门禁全绿 + csc 报错"；门禁的绿灯被当成发布许可。
- 严重度：**高**。

**H5 —— 帝盒识别用了通用类型名兜底（假阳风险）**
- 证据：`Core/Compat/CompatMetrics.cs:106-116`（`FindTypeBySimpleName("KingdomExtension")`）、`:128,140-186`（`CityExtension / TreasurySystem / MarketSystem / CityPopulationSystem / EmpireManager / AdministrativeControlSystem` 全部按简单名兜底）。
- 影响：非帝盒模组（或本体未来版本）出现同名类型 ⇒ 判成帝盒在场 ⇒ 触发 H1 的同一条路。
- 严重度：**高**（与 H1 同源，独立成条因为它可以单独修）。【推断】

**H6 —— 版本号四处不一致，且没有任何门禁看版本**
- 证据：`mod.json:4` = `2.3.5`；`README.md:27` = `2.3.0beta`（`README_en.md:29`、`README_ru.md:3`、`README_zh_tw.md:3` 同）；`docs/架构说明.md:3,19` = `v2.2.0`；`docs/CHANGELOG.md` 索引最新条目为 `2.3.0beta`（已有 `CHANGELOG_v2.3.2.md` 但未入索引）；`STEAM_WORKSHOP_DESC_*.txt:2` = 2.3.5，但更新段内仍是「2.3.2 新增」（zh/en/de/ru 在 `:17`，zh_tw 在 `:15`），无 2.3.5 段落。git 侧：`cdbd491` 2.3.2→2.4.0、`1697d14` 2.4.0→2.3.5、`1192a35` 修工坊抬头。
- 影响：工坊/README 对外信息错版本；上次用户就是因为"工坊文本没更新"提的反馈，**同一个坑第二次存在**。
- 严重度：**高**（对外发布正确性 + 已复发过一次）。
- 注：`tools/Test-DocConsistency.ps1` 只校验事件数 346（`:26-58`），版本号完全无门禁 —— 修法是加一条断言，成本很低。

### 中严重度

| # | 现象 | 证据 | 影响 |
|---|---|---|---|
| M1 | 近代战争只检测不闸门，`EmwDetected` 全仓零调用 | `Core/Compat/CompatMode.cs:160-163`（唯一出现处） | "三层让位"名不副实；装了近代战争=我们完全不躲 |
| M2 | `TryEnact` fail-open：Bill 字段名变更 ⇒ 改档 0 且报成功 | `Core/Compat/DujMetrics.cs:309-330` | 玩家/UI 以为改了政策 |
| M3 | 反射未全解析时每 2 秒做一次**全程序集 `GetTypes()`** 扫描 | `CompatMetrics.cs:118-125,188`（三项没全齐就永不 `_resolved`）；`DujMetrics.cs:131-145` | 帝盒在但一个成员改名 ⇒ 永久 2s 一次全量反射扫描（掉帧源） |
| M4 | 兼容模式下 GDP 可能等于"金库余额" | `CompatMetrics.cs:700-707` | 排行榜/趋势图口径混用 |
| M5 | 门禁分层表只登记 19/106，且含不存在的文件 | `run_all_tests.ps1:27-53`（`Test-RegimeChangeSwitch.ps1` 不存在） | 88 个门禁全是硬 Contract；`-AllowShapeDrift` 失效 |
| M6 | 门禁注释与门禁断言互相矛盾（"只许 6 个阶段"vs 实际 8 个） | `tools/Test-CompatMode.ps1:16-19` vs `:120`（`$SkipAllowed` 含 CycleModulator/Population）vs `Core/AnnualPipeline.cs:160-164` | 读注释的人会误判；变异能力也被这层矛盾掩盖 |
| M7 | 显示层不让位：`PatchControlMapMode` 在兼容模式下照常 Prefix 覆盖 `getForcedMapMode` | `Core/Patches/PatchControlMapMode.cs:32-37,102-114` | 与其他地图模式模组"谁先装谁赢"，与整体让位策略不一致 |
| M8 | 构建/部署/部分门禁写死本机绝对路径；`Framework64\csc.exe` 兜底实际不可用 | `build_local.ps1:62-66`（候选表）、`:111`（Steam 路径）；`deploy_local.ps1:2`；`deploy_source.ps1:2`；`tools/Test-TopNBoundary.ps1:6`、`Test-DamageShare.ps1:6` | 换机/换盘即全红，且失败形态是"一片 CS 语法错"（.NET Framework csc 是 C# 5，编不了本仓库的元组等语法） |
| M9 | 门禁覆盖不到"部署后"：`CompiledMods` 时间戳 / `[NML]` 日志 / `error_*.log` 都没进门禁（`CompiledMods`、`Player.log` 在门禁里只作为注释出现，无任何断言） | `tools/Test-DujYield.ps1:21`（仅注释引用 Player.log）；`tools/deploy_source.ps1:12,14,86,131`（部署脚本自己提到，非门禁） | "部署后是否真跑起来"只能靠人肉三信号验证 |
| M10 | `evidence/` 81.6 MB 含**过期源码快照**（`green-src`/`red-src` 整套树 + 编译产物 exe/zip） | 实测：`evidence/verify/tdd-harness/green-src/Core/TradeSimulationWorker.cs` 58,840 B vs 现 25,394 B；`evidence/baseline/bin/EconomyMod.dll` 200,192 B vs 现 652,288 B | 后续审计/接手者极易引用过期事实；`release/` 38.6 MB 另有 5 个历史 zip |

### 低严重度（文档漂移量化，Q6 答案）

| # | 文档声称 | 代码实际 | 证据 |
|---|---|---|---|
| L1 | "56 个 `.cs` / 约 20,500 行"、"对应版本 v2.2.0" | 123 个 / 34,362 行 / 2.3.5 | `docs/架构说明.md:3,19,23` |
| L2 | 目录表 "Core/ 33 个、UI/ 14 个、Services/ 5 个、Models/ 3 个" | **75 / 37 / 7 / 3** | `docs/架构说明.md:47-50`（以及 `:105` "引擎清单（Core/，33 个文件）"） |
| L3 | "本项目 69 个 Test-*.ps1，performance_audit 是第 70 道" | 106 个 | `docs/门禁分层说明.md:12,28` |
| L4 | 重构基线 "49/49 门禁绿" | 106 个门禁 | `docs/重构总纲_v3.0.md:3` |
| L5 | "本模组有 5 处 Harmony 补丁" | Registry 12 条 | `Core/PatchInstaller.cs:8` vs `:25-39` |
| L6 | `performance_audit.ps1` 是"第 49 道"（含源码断言+编译+源文件数≥39） | 实际 37 条源码断言 + 4 条已接受基线 + 门槛 39 vs 123 | `docs/架构说明.md:197` vs `performance_audit.ps1:66,441` |
| L7 | `docs/patches.md` 章节序：`## 新增补丁的步骤` 夹在 `### 8` 与 `### 9` 之间 | 12 条内容与 Registry **一致**（这一项是好的，只是排版错乱） | `docs/patches.md`（`### 1`–`### 12` 齐全） |

**仓库卫生（Q5 结论）**：`release/`（38.6 MB，66 文件，含 5 个历史 zip）与 `evidence/`（81.6 MB，356 文件）**都没有入库**（`git ls-files release evidence` 为 0 条，`.gitignore` 覆盖 `release/`、`evidence/`、`bin/`、`obj/`、`build_diag.txt`、`errors.txt`、`*.zip`、`docs/讨论截图/`、`docs/audit-report/*.pdf|*.docx`、根目录 `*.png|*.jpg`）。`errors.txt` / `build_diag.txt` 未入库 ✅。`.gitignore` 覆盖面合理；唯一遗憾是它本身是无 BOM 的中文文本，PowerShell 5.1 默认编码读会乱码（不影响 git 行为）。

---

## ④ 最该先修的 3 条

**1. 把 `Active` 从"文件在"改成"对方真的可用"，否则不关自己（修 H1 + H5 + M1）**
- 判据改为：`程序集命中 && 至少一项核心反射可用`（例如 `_mCityTotal | _mControlGet | _mTreasury` 任一非 null），并把结果写进一行日志 + `compat_probe.txt`；文件命中只作为"提示用户去模组中心确认"的依据，**不得单独闸门**。
- 同时删掉 `FindTypeBySimpleName` 的通用名兜底（或要求"简单名 + 目标程序集名含 empirecraft"双条件）。
- `EmwDetected` 要么接入闸门（做近代战争的让位清单），要么删掉属性与文案，别留"看起来有三层"的假象。
- 成本：`CompatMode.cs` 一处判据 + 一处描述文案；收益：堵住"我们关了、它没接"这类最贵的静默故障。

**2. 单一部署入口 + 让"跑旧代码"在结构上不可能（修 H3）**
- 删掉 `deploy_local.ps1`（或改成一行 `& tools\deploy_source.ps1 @PSBoundParameters` 的转发壳），并在 `deploy_source.ps1` 末尾补一条硬断言：部署后 `Mods\<模组>\` 下**不得存在任何 `*.dll`**，存在即 `DEPLOY_RED`。
- 同一断言加进构建/门禁（`Test-BuildHygiene` 已有目录，最省事），这样"预编译残留 ⇒ NML 跳过编译"这条历史事故从"靠脚本记得删"变成"结构上不允许"。

**3. 让绿灯必须包含编译，并让补丁安装结果可信（修 H4 + H2）**
- `run_all_tests.ps1:104` 去掉 `-SkipBuild`（或新增 `-WithBuild` 且默认开启；CI/全量跑时必须带）。判定口径改成"`BUILD_OK` + csc exit 0"和正则门禁并列，缺一即 RED。
- `PatchInstaller.InstallAll` 改成**安装后自检**：每个补丁在自己的 `TryInstall` 里返回 `bool`（或用 `harmony.Patch` 的返回/Harmony 已打补丁清单核对），`InstallAll` 只以该 bool 计 ok；内部 catch 的补丁不再计成功，日志打 `[某Id] 未安装: 原因`。这样"装上但不执行"再也藏不进"成功 12 / 失败 0"里。

---

## 附：Q1–Q6 速答

1. **兼容层本质**：纯反射（不引用、不 Load、不补三方补丁），逐项 fail-soft；但**判据宽度导致降级不是 fail-safe** —— 文件命中即可 `Active=true`，程序集/反射缺失时不自降级（H1）。判据脆弱点：目录名/mod.json 文本 `Contains` token、简单类型名兜底（H5）。让位矩阵代码里只有 2 层生效，第 3 层（近代战争）零调用（M1）；"两边都不接管"的具体路径 = H1；"两边都接管"的具体路径 = 显示层 `PatchControlMapMode`（M7）。
2. **补丁面**：Registry 12 条 ↔ `docs/patches.md` 12 条**一致**（`Test-PatchesManifest` 双向校验，写得好）；6 处 Prefix 覆盖原版（TaxFlow 最重，整方法接管）；逐补丁 try/catch **有**，但失败**不可观测**（H2）；"装上但不执行"的同族隐患由 H2 + M2（`TryEnact` fail-open）两处继续存在。
3. **门禁质量**：106 个里 **100 个是源码正则形状断言，6 个真跑代码（5 个 C# 不变式 + 1 个含编译段）**；367 例变异测试是唯一的防空转机制；空转典型 = `Test-ExactRedistribution`（改名即绿）、`performance_audit:66`（39 vs 123）、`Test-BuildHygiene:86`（skip 仍绿）；妨碍重构典型 = `performance_audit:94`（精确语句序列）、`Test-CompatMode:119-122`（阶段清单写死）。
4. **构建链**：`build_local.ps1` 用 per-repo 命名 Mutex（5 分钟超时→exit 6）+ 候选目录定位 libs + 优先 `Assembly-CSharp-Publicized.dll`（找不到记 `PUBLICIZED_FALLBACK` 不假绿）+ 排除 `bin/obj/evidence/tools/release` + `csc *> errors.txt` 取 `$LASTEXITCODE`，结构是清楚的。断点：① csc 路径写死本机 VS18，兜底是 C# 5 编译器（M8）；② 聚合门禁不编译（H4）；③ 部署是**源码式**，`deploy_local.ps1`（DLL 式）是死代码且危险（H3）；④ NML 缓存由 `deploy_source.ps1` 默认清（含 `mod_compile_records.json` 条目），这一项处理正确，且额外清理了 `.close` 与残留 DLL。
5. **仓库卫生**：`release/`/`evidence/` 均未入库、`.gitignore` 合理、`errors.txt`/`build_diag.txt` 未入库；问题在"体量 + 过期副本误导"（M10）。**版本号 4 处不一致，且无门禁**（H6）。
6. **文档漂移**：见 L1–L7（7 条，均带行号）；最严重的是 L1/L2（架构说明与代码差 2 倍规模）与 L3（门禁数 69→106）。

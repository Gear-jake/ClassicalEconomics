# 内阁功能归属对照（重做时不许丢）

> 结论先说：**建筑建设、短期法令、长期政策这三样都还在代码里、都还能用**——
> 它们原本挤在旧内阁的「法令页」和「政策页」里，重做时只是换位置，不是删功能。

## 一、三样东西现在住在哪

### 1. 建筑建设（原版式：选建筑 → 放置模式 → 点地图）

| 层 | 位置 |
|---|---|
| UI 入口 | `UI/CabinetWindow.Pages.cs` → `BuildNativeBuildings()`（第 172 行），由 `BuildDecreePage()` 在第 167 行调用 |
| 放置状态 | `NationEngine.IsNativePlacing` / `NationEngine.NativeBuildName`（UI 用它显示黄字「放置模式」） |
| 真正落地 | `Core/NationEngine.cs` 第 705–712 行 → `GameHelpers.PlaceNativeBuilding(asset, tile, kingdom)`（内部走原版 `addBuilding`） |
| 建筑 id | 按本国种族拼（`house_human_3` 这种），沿用原版资产 |
| 费用 | 原版规则：扣城市 `data.storage` 的木/石/金（`City.cs` 1249–1273） |

### 2. 短期法令（诏令：救济 / 庆典）

| 层 | 位置 |
|---|---|
| UI | `UI/CabinetWindow.Pages.cs` → `BuildDecreePage()`（第 156 行起），两行 `BuildDecreeRow(...)` 在第 162 / 164 行 |
| 冷却 | `NationEngine.ReliefReadyYear` / `NationEngine.FestivalReadyYear`（第 146–147 行） |
| 执行 | `NationCommand.Try(NationAction.DecreeRelief / DecreeFestival)` → 走统一命令门（扣钱、给效果、写回执） |
| 定义 | 短期=一次性、有冷却年数，效果立竿见影（稳定度/民心/压力） |

### 3. 长期政策（6 条 × 3 档，按年付费）

| 层 | 位置 |
|---|---|
| 定义 | `Core/NationEngine.cs` 第 25 行 `enum PolicyKind { TaxCut, TaxUp, PoorRelief, Propaganda, TradePact, Tariff }`，共 6 条 |
| 档位 | `TierCount = 3`（第 18 行），`GetPolicyTier()` 第 277 行 |
| 槽位 | `SlotCount`（第 274 行）+ 配置 `UnrestConfig.PolicySlots` |
| 年费 | `PolicyAnnualCost(kind, tier)`（第 358 行起），按 GDP/人口/均价算 |
| 开关 | `EnablePolicy()` 第 289 行 / `DisablePolicy()` 第 325 行（有换政策重算费、槽位上限检查） |
| 副作用 | `ApplyPolicySideState()` 第 377 行（例如减税会真的挂 `tax_rate_local_low` 特质） |
| 执行度 | `Core/PolicyEnforcement.cs`：政策不是开满就生效，按行政能力打折 |
| UI | `UI/CabinetWindow.Pages.cs` → `BuildPolicyPage()`（第 142 行起）+ `BuildPolicyRow()` |

### 4. 法典（长期法律）——已删除，不是丢了

- `AnnualPipeline.cs` 第 245 行、`PolicyEnforcement.cs` 第 127 行都留了注释：**法典系统（LawEngine）在 2026-11-12 按你要求整体删除**；
- 原来它的位置是内阁的一个独立页（`BuildLawPage`，注释里也提到兼容模式下会换成外交大修的 12 条政策）；
- 所以「长期法律」现在**没有对应实现**，只有「长期政策」在。要恢复，得重写一个法码引擎，不是接现有代码。

## 二、在六页新结构里的落点

| 原功能 | 新位置 | 形式 |
|---|---|---|
| 建筑建设 | **仓库页** | 「可建建筑」列表：名称 · 木/石/金造价 · 是否够资源 · [建造]（点了进放置模式，与原版一致） |
| 短期法令 | **法令页 · 左页「诏令」** | 两枚朱印：救济 / 庆典，带年费与冷却年数 |
| 长期政策 | **法令页 · 右页「国策」** | 现行政策列表（档位/年费/升档/停用）+ 可启用列表；上方显示槽位 3/5 与执行度 |

> 也就是说「法令页」拆成两半：**左页=短期诏令（一次性、有冷却）**，**右页=长期国策（持续、按年付费、占槽位）**。
> 这正好对应你说的“短期法令 / 长期法律”，而且两样都是现成实现，不用重写。

## 三、六页最终分工（含功能来源）

| 页 | 内容 | 来源 |
|---|---|---|
| 御前 | 君主书牌、本年账目、收支构成、稳定度、换国冷却、近期史书 | 本模组 |
| 仓库 | 逐城木/石/金/食物、特产库存、**可建建筑（建造入口）** | 原版 storage + 本模组特产 + 原版建造 |
| 经济 | 四阶层税率、特产价格与稀缺度、物价指数、商队、公债 | 本模组 |
| 法令 | 左：短期诏令（救济/庆典）｜右：长期国策（6 条 ×3 档，槽位与执行度） | 本模组 |
| 军队 | 军团列表、军费、兵种构成 | 原版 armies + 本模组 |
| 外交 | 各国关系、条约档位、赠礼、垄断 | 原版关系 + 本模组 |

**删除的只有「经济线」整页**（科技树删后只剩累计投入的空壳），其余功能一个没丢。
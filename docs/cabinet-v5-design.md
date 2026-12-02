# 内阁 v5 设计稿 · 只放「真有的东西」

拍板（2026-11-28 第二轮）：
- 外层：维多利亚深色框架（圆国徽 / 双行数据 / 左竖导航 / stage 金边四角包角）；
- 内容：纸本账册（stage 内缩 18px，左右两页 + 中缝）；
- 导航改成 6 页：**御前 / 仓库 / 经济 / 法令 / 军队 / 外交**；
- **删掉一切「原版没有、我们也没有」的东西**——最典型的就是「建造进度 / 建造力 / 工期」。

---

## 一、先查原版：哪些是真字段

| 概念 | 原版是否有 | 证据（反编译源码） |
|---|---|---|
| 城市仓库（木/石/金/食物） | **有** | `City.cs` 用 `data.storage.change(SR.wood/SR.gold/SR.stone, ...)`；`CityStorage.cs` / `CityStorageSlot.cs` 存在 |
| 建筑造价 | **有**（木+石+金，**即时扣资源**） | `City.cs` 1249–1273 行：`canBuild` 检查 `storage.get(SR.wood/stone/gold)` 后直接 `change(-cost)` |
| 建筑「工期 / 建造进度 / 建造力」 | **没有** | 全源码无进度字段；建筑在资源满足时立即生成 |
| 军队 | **有** | `World.world.armies`、`army.countMales/Females`、`army.getCaptain()` |
| 军费 | **有** | `City.gold_out_army` |
| 税收 | **有** | `City.gold_in_tax`、`gold_change` |
| 外交（战争/同盟/条约） | **有** | `Kingdom` 关系与 `Diplomacy` 系；我们的 `NationPacts` 是自建扩展 |
| 王国级「法令」 | **没有**（原版只有世界法则 `World.world.worldLaws`） | 我们内阁里的「救济/庆典」是本模组的诏令，不是原版概念 |

## 二、删除清单（v4 里编出来的东西）

| 删除项 | 原因 |
|---|---|
| **建造进度条 / 建造力 / 工期 / 在建队列 / 分批扣款 / 取消退 70%** | 原版建筑是「资源够就立刻建」，没有时间轴。这套是我们为了“像维多利亚”编的，玩家会以为游戏有这套机制 |
| **经济线整页**（阶段进度 + 阶段要件 + 投入 100/500/1000 + 回执） | 它原本是“科技—经济阶段推进”页；科技树删除后已成空壳，只是把投入金额记到累计里，玩家点它没有任何真实后果 |
| 顶部「总兵力 485 / 军团 8」 | 原版没有这两个统计口径；换成真实的 `armies 数 / 士兵数 / 军费` |
| 「阶段」「要件」这类自造词 | 同上，全部去掉，标题改成直接说事的词 |

## 三、六页内容（每一行都标来源）

> 标注：`[原]`=原版字段/行为，`[我]`=本模组已有系统。

### 1. 御前
- 君主书牌：名 / 在位年 / 政体 —— `[我]` RulerEngine.DescribeRuler
- 本年账目：收入 / 支出 / 净额 —— `[我]` NationEngine.LastIncome + MoneyFlow 聚合
- 收支构成：税收 `[原]` gold_in_tax ｜ 贸易 `[我]` 商队+海运结算 ｜ 垄断 `[我]` NationMonopoly ｜ 军费 `[原]` gold_out_army ｜ 建设 `[原]` gold_out_buildings ｜ 行政/救济 `[我]`
- 金库 —— `[我]` NationEngine.Treasury（原版无王国金库）
- 稳定度 / 压力 —— `[我]` StabilityEngine / CabinetPressure
- 换国冷却 —— `[我]` NationEngine.LastSwitchYear
- 近期史书 4 行 —— `[我]` EventStreamService

### 2. 仓库（新，全部来自原版）
- 左页「城库」：逐城列 木 wood / 石 stone / 金 gold / 食物 food —— **全部 `[原]` `city.data.storage`**
- 右页「特产」：本模组 8 种特产库存与估值 —— `[我]` CityEconomy.SpecialtyStock + SpecialtyCatalog
- 底部「可建建筑」：建筑名 · 木/石/金成本 · 是否可建（资源不足置灰）—— `[原]` canBuild + storage，**点一下直接建，没有进度条**

### 3. 经济
- 税率（四阶层逐城）—— `[我]` CityTreasury.TaxRateOf（PatchTaxFlow 接到原版）
- 特产价格与稀缺度 —— `[我]` SpecialtyCatalog.PriceOf + ScarcityMultiplier
- 物价指数（价格革命）—— `[我]` PriceLevel.IndexPercent
- 商队：在途 / 本年到达 / 损耗 —— `[我]` MerchantUnits
- 城邦公债：本金 / 年息 / 到期 —— `[我]` CityBond

### 4. 法令
- 本模组诏令：救济、庆典（年费 + 冷却）—— `[我]` NationEngine.ReliefReadyYear / FestivalReadyYear
- 世界法则只读区：灾害/叛乱/外交等开关 —— `[原]` World.world.worldLaws.boolVal

### 5. 军队
- 军团列表：名称 / 统领 / 驻地 / 人数 —— `[原]` World.world.armies + army.getCaptain/getCity/count*
- 军费与编制：`[原]` gold_out_army、army 数；`[我]` 军饷结算
- 兵种构成：`[我]` WeaponSummary（按装备子类统计）

### 6. 外交
- 各国概览：关系 / 是否交战 / 是否同盟 —— `[原]` Kingdom 关系
- 目标国详情：宣战 / 求和 / 结盟 —— `[原]` 行为；条约档位与赠礼 —— `[我]` NationPacts
- 国家垄断（特产）—— `[我]` NationMonopoly

## 四、布局不变的部分

沿用 v4（1440×900、圆国徽 76、主行 44 / 次行 36、左导航 76、stage 3px 金边 + 22×22 包角、纸本内缩 18px、左右两页 + 中缝、页脚「第 N 页 / 共 6 页」）。

## 五、实施顺序（改）

1. 框架层 + 御前页（数据全是我们已有的，最快见效）；
2. 仓库页（接原版 `city.data.storage`，接 canBuild 即时建造）；
3. 经济页（税率/特产价/物价/商队/公债）；
4. 法令 / 军队 / 外交三页迁移；
5. 删除旧「经济线」页与全部建造进度相关代码；性能门禁。

## 六、验收

- [ ] 六页里没有任何“原版没有、我们也没有”的数字或按钮；
- [ ] 仓库页的木/石/金/食物数字与游戏内城市仓库一致（可直接对照原版城市窗口）；
- [ ] 点「建造」立刻落地并扣木/石/金，没有进度条；
- [ ] 军页面板数字与 `armies` 一致；
- [ ] 经济线页已不存在。
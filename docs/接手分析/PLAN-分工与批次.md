# 分工与批次（执行版）

> 配套：[PLAN-国家扮演改造计划](PLAN-国家扮演改造计划.md) ｜ 版本 2.3.5 / build 719 / NML 源码模组
> **状态：分工已排定，尚未开工。** 需要 Lead 下令才唤醒成员动代码。

---

## 〇、先立七条纪律（比分工更重要）

| # | 纪律 | 为什么 |
|---|---|---|
| 1 | **开工前 Lead 先跑绿色基线**：`build_local.ps1` + `run_all_tests.ps1`，记下"本来就红"的门禁 | 上轮已确认门禁是**源码形状断言**，改代码必打红一片；不做基线就无法区分"我改红了"和"本来就红" |
| 2 | **一次只开一个波次**；每波结束由 Lead 统一编译 + 跑门禁 + commit | 全仓只产出一个 DLL，任何人改坏都会污染别人的验证 |
| 3 | 编译唯一入口 `build_local.ps1`（有全局互斥锁）；**产物必须自证**：`errors.txt` 无 `error CS` **且** `build_diag.txt` 含 `EXIT_CODE: 0` | 禁 `dotnet build`（本机无 SDK）、禁 SDK 风格 csproj |
| 4 | 部署**只能**用 `tools\deploy_source.ps1`；**`deploy_local.ps1` 禁用** | 它是 DLL 式死代码；一旦把 `EconomyMod.dll` 放进部署目录，NML 会判定 precompiled 跳过源码编译 ⇒ **静默跑旧代码** |
| 5 | **写作用域不重叠**；同一文件在同一波次只能一个人动 | 文件级协作没有锁，冲突只能靠纪律 |
| 6 | **改被门禁断言的代码，必须同步改门禁**；门禁改动由 Lead 复核 | 门禁锁死了一批字面顺序、变量名、常量值。改形状不是错，偷偷改才是 |
| 7 | 不新增 `AnnualStage`；新增 `FlowKind` 必须同步 `MoneyFlow.cs:143/158/183` 三处聚合 switch | 前者被 `Test-StagedPipeline` 正则锁死；后者漏改会让新钱流**静默消失** |

---

## 一、第 0 波：修正确性与信任（4 并行 + 1 串行尾）

> 这一波全是"已经坏了"的东西。合计约 **200~300 行**。除命令门外互不重叠，可四路并行。

| 组 | 成员 | 任务 | 写作用域（互斥） | 验收 |
|---|---|---|---|---|
| **0-A** | play-core | **B1 抉择事件选项错位**：`Choose(optIndex)` 恒取 `FirstPending` + `RemoveAt(0)`，而 UI 允许翻页浏览 ⇒ 玩家选第 2 件实际执行第 1 件。改为按事件 id 定位并移除 | `Core\DecisionEvents.cs`、`UI\EventChoiceWindow.cs` | 编译绿；翻页后点选项，日志/回执显示的是同一件事件 |
| **0-B** | arch-core | **B2–B5 四处正确性**：① `TrySpend(负数)` 空操作（外交赠礼失败 500 金蒸发）② 换国冷却可绕（退出后 `_nationKingdomId==0` 短路）③ 政策暂停永不恢复（年费照扣、效果永久失效）④ 市场/粮仓建筑用裸 id（`granary` 根本不存在 ⇒ 必失败退款） | `Core\NationEngine.cs`（**只此一个文件**） | 编译绿；四项各自有一条可复现的验证步骤 |
| **0-C** | play-ui | **B6–B11 控制力地图体检修复**：① `IsAllowed` 全仓 0 调用 ⇒ 关掉开关仍能开、`Control` 默认 1f ⇒ 整图一片绿 ② 兼容模式 `ControlOf` 不读 `CompatMetrics` ⇒ 地图恒 1.0 而面板是真值 ③ 图例阈值 20/40/60/80 vs 真实 0.45/0.75 ④ 每格 `Hex()`+字符串拼接 + `_metas` 只增不减 ⑤ `SetOption` 死代码 / `Toggle` 不调 `Register` / `Clear` 不隐藏图例 ⑥ 补丁注释与事实相反（Prefix 返回 false 即短路） | `Core\ControlMapMode.cs`、`Core\Patches\PatchControlMapMode.cs`、`UI\ControlMapLegend.cs`、`Core\Control\ControlEngine.cs` | 编译绿；关掉 `control_enabled` 后侧栏按钮不可用且地图不显示 |
| **0-D** | arch-qa | **基线与门禁同步（支持位）**：跑全量门禁建立红色基线清单；为 0-A/0-B/0-C 的改动点预先定位会打红的门禁（`Test-ControlMap`、`Test-NationPlay`、`Test-DecisionEvents` 等），评估"改锚点"还是"改断言"；产出 `docs\接手分析\门禁-第0波影响清单.md` | `docs\接手分析\门禁-第0波影响清单.md`（**只写这一个**） | 清单覆盖 0-A/0-B/0-C 全部改动点，每条标明"会红/不会红" |
| **0-E**（串行，等 0-A 完成） | arch-ui | **B12 统一命令门 + 回执**：新增 `NationCommand.Try(action)` 返回 `(ok, reasonKey, cost, effectSummary)`；把内阁/法典/银行/外交/事件/法令/建筑的治理动作收口；`IsSettling` 统一门（删掉 `SideBar.cs:704-705` 的特判）；UI 统一渲染回执 | 新建 `Core\Nation\NationCommand.cs`；`UI\CabinetWindow.*.cs`、`UI\SideBar.cs`、`UI\NationPickWindow.cs` | 编译绿；结算期点治理按钮**有明确提示**而不是静默；失败有原因码 |

**串行原因**：0-E 要改 `UI\EventChoiceWindow.cs` 与 0-A 冲突 ⇒ 必须等 0-A 落地。

---

## 二、第 1 波：定位合并 + 语言（5 并行）

| 组 | 成员 | 任务 | 写作用域 | 验收 |
|---|---|---|---|---|
| **1-A** | arch-core | **D1-C 第一步：取消 W1，玩家国库直接用 W2**。`NationEngine.TryPay/TrySpend/AddTreasury` 签名不变、内部改走 `KingdomTreasury.Withdraw/Deposit`；保留 `Treasury` 属性的 compat 分支 | `Core\NationEngine.cs`、`Core\Treasury\KingdomTreasury.cs` | 编译绿；玩家花费与国库余额同步；二次抽税路径消失 |
| **1-B** | arch-data | **旧档迁移 + `SaveSchema` 收口**：`rb_nat_treasury` 一次性并入该国 W2；`SaveSchema` 的 5 个废弃键标记（键值**不可复用**，历史键值被门禁逐字冻结）；与 1-D 的删键需求对接 | `Core\NationSave.cs`、`Core\SaveSchema.cs` | 编译绿；旧档读入后金库数额不丢；`Test-SaveSchema` 同步更新 |
| **1-C** | play-ui | **快捷键 G→K** + 两项前置修复：① `EconomyModMain.cs:507` 的 `if (hotkeyCfg == null) return;` 会跳过该帧后半段所有 Tick ② 改键回调不校验 `KeyCode`、不检测冲突 ③ 6 语言 `settings_hint_keys`（全在 `:3919`）+ 配置帮助（`ch/zh_tw/en/ru:446`、`de/ja:445`）+ `docs\W6-侧栏式UI.md:31` 文案修正；旧配置检测到仍是 `"G"` 时 toast 一次 | `EconomyModMain.cs`、`Services\ConfigCallbacks.cs`、`Locales\*.json`（**仅 keys 段落**）、`docs\W6-侧栏式UI.md` | 编译绿；按 K 打开内阁、不再触发原版 `control_unit` |
| **1-D** | arch-qa | **D6 全删：移除国债 / 皇店**。删 `Core\Cabinet\NationDebt.cs`、`RoyalVenture.cs`；删 `AnnualEconomy.RunYear` 第 5/第 8 步；删内阁「经济线」页两块（含皇店按钮）；删 `tools\Test-NationDebt.ps1`、`Test-RoyalVenture.ps1`，改写 `Test-CabinetEconomy.ps1`、`Test-CabinetEntry.ps1` | `Core\Cabinet\`（删两文件）、`Core\Treasury\AnnualEconomy.cs`、`UI\CabinetWindow.EconomyLinePage.cs`、`tools\Test-NationDebt.ps1`（删）、`tools\Test-RoyalVenture.ps1`（删）、`tools\Test-CabinetEconomy.ps1`、`tools\Test-CabinetEntry.ps1` | 编译绿；内阁经济线页只剩专营令 + 政策执行度；旧档多出的键无害 |
| **1-E** | emp-ui | **B 类换词 + C 类删措辞**：专营令→榷令、准备金→本钱、挤兑→银根、CPI→钱轻物重、低价法案→平粜；「中央银行家」→「计相」；`刺激/中性/抑制`→`宽/中/严`；`haircut`→`削债` | `Locales\*.json`（**只改 1-D 不碰的那批键**） | 编译绿；6 语言键数仍为 3980 且键集一致 |

**两处必须协调**：1-B 与 1-D 都会碰 `SaveSchema` ⇒ 1-D 只**提出**键废弃需求，实际写文件由 1-B 执行。1-C 与 1-E 都改 `Locales` ⇒ 按"1-D 只删 debt/royal 键、1-C 只改 hotkey 文案、1-E 只改金融措辞"三向切分，不重叠。

---

## 三、第 2 波：界面重构（5 并行）

| 组 | 成员 | 任务 | 写作用域 |
|---|---|---|---|
| **2-A** | emp-ui | **`WideKit` 设计系统**：把 `UIStyles`/`UIArt`/`UIHelpers` 的配色·字号·行高·隔行垫底·长文跑马收进一个文件；采用帝盒 8 色 token（金 `#F3C34A` 等）；借本体 9-slice 不画框（**border 数值必须按 `DefaultBorderMultiplier=20` 重算**） | 新建 `UI\WideKit.cs`、`UI\UIStyles.cs`、`UI\UIArt.cs` |
| **2-B** | play-ui | **侧栏允许并存**：互斥只作用于面板类；HUD 与三个只读侧面板移出互斥集合、可常驻；`UiPrefs` 记住常驻状态；改 `Test-SideBar` 的"至多一个面板可见"契约为"面板类互斥、常驻类不参与" | `UI\SideBar.cs`、`Services\UiPrefs.cs`、`tools\Test-SideBar.ps1` |
| **2-C** | arch-core | **逐城税制——数据与税链**：`CityEconomyData` 加 4 阶层税率；`PatchTaxFlow.Prefix` 把 `kingdom.getTaxRateLocal()` 换成「该市民所在城 × 该市民阶层」；`TaxCut`/`TaxUp` 改为全局偏移量 | `Core\Data\CityEconomyData.cs`、`Core\Patches\PatchTaxFlow.cs` |
| **2-D** | arch-data | **逐城税制——存档与默认值**：`SaveSchema` 加 `rb_city_tax_` 前缀 + 4 后缀；默认继承 `UnrestConfig.EstateRate*`（老档回退）；年度重置 | `Core\SaveSchema.cs`、`Core\Treasury\CityTreasury.cs` |
| **2-E** | slider-src | **逐城税制——4 根滑条 UI**：城市侧面板（`CitySidePanel`）加 4 根原生 `Slider`（0~60%、步长 1%）；⚠️ **禁用 `SliderExtended`**（会摸 `ScrollWindow` ⇒ 暂停）；`LayoutElement` 给高度；`ScrollRect` 抢拖拽需抑制器；回写用 `SetValueWithoutNotify`；兼容模式下**灰掉并写明原因** | `UI\CitySidePanel.cs`、新建 `UI\SliderKit.cs` |

---

## 四、第 3 波：让博弈成立（3 并行）

| 组 | 成员 | 任务 | 写作用域 |
|---|---|---|---|
| **3-A** | play-core | **P2 民怨接通 + P1 AI 敌意 + 难度行为轴**：`CabinetPressure.Intensity()` 接入 `UnrestEngine.EffectiveGiniThreshold`；堵住"宣传"对内战的完全免疫；给 AI 一个可预警、有上限（最多 2 国）的敌意度；难度预设加 6 个行为轴 | `Core\Cabinet\CabinetPressure.cs`、`Core\UnrestEngine.cs`、`Core\NationDiplomacy.cs`、`Services\ConfigCallbacks.cs` |
| **3-B** | arch-qa | **军饷方案 A**：城级 `兵力 × clamp(兵力/100,1,K)` 从城库扣，欠饷 > 15% 喂 `CabinetPressure`；新增 `FlowKind.MilitaryPay`（同步 `MoneyFlow` 三处）；**优先挂 `AnnualStage.Nation` 尾部**（零枚举改动），确实需要独立阶段时才改 `Test-StagedPipeline` 锚点；帝盒在场**直接让位不发饷** | `Core\Military\ArmyRegistry.cs`、`Core\Treasury\MoneyFlow.cs`、`Core\Treasury\AnnualEconomy.cs` |
| **3-C** | arch-core | **D1-C 第二步：内帑子账户**：国库年流入 × `privy_purse_rate` → 玩家私库（复用 `FlowKind.PrivyPurse`）；「挪用户部银」留痕（民怨 / 法典执行度 / 弹劾事件）；内帑开支不受制度约束 | `Core\Treasury\TreasuryEngine.cs`、`Core\NationEngine.cs`、`UI\CabinetWindow.Pages.cs` |

---

## 五、第 4 波：内容扩张（3 并行）

| 组 | 成员 | 任务 | 写作用域 |
|---|---|---|---|
| **4-A** | arch-data | **海贸双层 M**：层 1 让原版 `boat_trading` 产生经济意义（往返记贸易流 → 船员 W5 + 关税城库/国库）；层 2 国家动作（航线/商站/特许/关税/护航/私掠）。**落地前先核实 `boat_trading` decision 由哪个 Beh 执行、往返周期多长** | 新建 `Core\Maritime\`、`Core\Treasury\AnnualEconomy.cs`、`Core\Treasury\MoneyFlow.cs` |
| **4-B** | arch-ui | **公司 / 牙行**：先做 A 牙行（2~3 人日，把"主体/持帖人"落进数据与 UI）；收益统一走 W2；四个动作＝授帖/加征/取缔/借力；**不借 `Clan` 壳** | 新建 `Core\Company\`、`UI\CabinetWindow.*.cs` |
| **4-C** | slider-src | **经济热度地图**：方案 L（M1 人均财富 0.55 + M2 税基/人 0.30 + M3 税收强度 0.15，log2 相对世界中位归一）；6 档红→黄→金、亮度单调；**必须做 `MapLayerMode` 图层选择器**（`getForcedMapMode` 只返回一个 MetaType）；回调零分配 | 新建 `Core\HeatMapMode.cs`、`Core\Patches\PatchHeatMapMode.cs`、`UI\HeatMapLegend.cs` |

**4-A 与 4-C 都碰 `MoneyFlow`** ⇒ 4-A 先做（它要加 `FlowKind`），4-C 只读。

---

## 六、并行度与冲突矩阵

```
第 0 波  [0-A play-core] [0-B arch-core] [0-C play-ui] [0-D arch-qa]
                              ↓（0-A 完成）
                          [0-E arch-ui]
第 1 波  [1-A arch-core] [1-B arch-data] [1-C play-ui] [1-D arch-qa] [1-E emp-ui]
第 2 波  [2-A emp-ui] [2-B play-ui] [2-C arch-core] [2-D arch-data] [2-E slider-src]
第 3 波  [3-A play-core] [3-B arch-qa] [3-C arch-core]
第 4 波  [4-A arch-data] → [4-C slider-src]   [4-B arch-ui]
```

**已知冲突点（必须按此顺序）**
1. `Core\NationEngine.cs`：0-B → 1-A → 3-C（三次都动它，必须串行）
2. `Core\SaveSchema.cs`：1-B 独占；1-D 只提需求；2-D 再动
3. `Locales\*.json`：1-C / 1-D / 1-E 三向切分键段，不同时改同一键
4. `Core\Treasury\AnnualEconomy.cs`：1-D → 3-B → 4-A（串行）
5. `Core\Treasury\MoneyFlow.cs`：3-B → 4-A（4-C 只读）
6. `UI\EventChoiceWindow.cs`：0-A → 0-E
7. `tools\Test-StagedPipeline.ps1`：只在 3-B 确实需要新增阶段时才动，且需 Lead 复核

---

## 七、开工前 Lead 要做的事（未做）

- [ ] 跑 `build_local.ps1`，确认 `errors.txt` 无 `error CS`、`build_diag.txt` 含 `EXIT_CODE: 0`
- [ ] 跑 `run_all_tests.ps1 -Layer All`，把**本来就红**的门禁列成基线清单
- [ ] 确认工作树干净（`git status`），给 `Core\NationEngine.cs`、`Core\DecisionEvents.cs`、`Core\ControlMapMode.cs` 各备一份 `.bak`
- [ ] commit 一次"开工前基线"，便于回滚

---

*本文件是执行分工，尚未改动任何源码。*

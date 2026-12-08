# 补丁清单（Harmony Patches）

> 【W3 结构收敛】本模组的全部 Harmony 补丁统一由 `Core/PatchInstaller.cs` 安装。
> 本文件是**每个补丁的说明书**；`PatchInstaller.Registry` 是**代码侧登记表**。
> 两处必须一致 —— `tools/Test-PatchesManifest.ps1` 会校验。

## 安装方式

注解方式对**预编译 DLL 模组**不保证被 NML 应用（`OptimeCompatibility` 的实战教训）。
首帧（`EconomyTickRunner.Update`）由 `PatchInstaller.InstallAll()` 按登记表幂等安装。地图保留 `[HarmonyPatch]` 声明，且只经 `SmoothBorderMapInstaller` 门控后的 `PatchAll(typeof(CityBorderMap))` 安装。

## 安装时机

`EconomyModMain` → `EconomyTickRunner.Update()` 首帧（`_optimeGuardChecked` 守卫）：

~~~csharp
OnSaveLoaded += AlignYearAfterLoad;
PatchInstaller.InstallAll();
~~~

选择"首帧"而非模组加载期，是因为此时**所有模组都已加载**，才能可靠检测 Optime 等第三方模组。

## 失败隔离

每个补丁由独立的 `StartupSteps.Step` 调用。抛出的异常会记录步骤名并继续后续步骤。启动摘要同时写入运行日志与 Unity 日志，包含完成、失败、掩码跳过的数量及失败和跳过项名称。步骤正常返回也可能是补丁自身按配置停用，由补丁自身日志说明。

---

## 补丁列表

### 1. OptimeCompatibility

| 项 | 内容 |
|---|---|
| 文件 | `Services/OptimeCompatibility.cs` |
| HarmonyId | `ClassicalEconomics.OptimeCompatibility` |
| 目标 | 由 Optime 模组引起的重复注入/异常（检测到 Optime 程序集时才安装） |
| 类型 | Transpiler + Finalizer 兜底 |
| 用途 | 与 Optime 共存，避免两者对同一目标方法重复打补丁导致行为异常 |
| 风险 | 低。**未检测到 Optime 时完全不安装**，不影响任何原版行为 |

### 2. KingdomWindowIntegration

| 项 | 内容 |
|---|---|
| 文件 | `Core/KingdomWindowIntegration.cs` |
| HarmonyId | `com.classicaleconomics.kingdomui` |
| 目标 | `StatsWindow.create` |
| 类型 | Postfix |
| 用途 | 在原版国家信息窗口注入"内阁"入口按钮（中央银行家玩法的入口） |
| 风险 | 低。仅追加按钮；`create` 方法找不到时打印警告并禁用入口，不抛异常 |

### 3. NationSave

| 项 | 内容 |
|---|---|
| 文件 | `Core/NationSave.cs` |
| HarmonyId | `com.classicaleconomics.nationsave` |
| 目标 | `SaveManager.saveWorldToDirectory`（存 Prefix + Postfix Sidecar）/ `MapBox.finishingUpLoading`（读） |
| 类型 | Prefix + Postfix |
| 用途 | 中央银行家数据（认领国家/金库/政策/法令/政绩）随存档持久化，Sidecar 作为兜底通道 |
| 风险 | **中**。Sidecar 失败时降级为主通道，不阻断存档 |

> 【W3-A 2026-11-12】原 `### 3. LawSave`（`Core/LawSave.cs`，HarmonyId `com.classicaleconomics.codexsave`，
> 挂 `SaveManager.saveWorldToDirectory` + `MapBox.finishingUpLoading`）已随**法典系统整体删除**；
> `PatchInstaller` 里的 `LawSave` 登记项同步移除。存档键常量 `rb_law_*` 保留并标注废弃（键值禁止复用）。
> 读档恢复**必须**挂 `MapBox.finishingUpLoading` 而不是 `SaveManager.loadWorld` 的 postfix：
> `loadData` 只把任务塞进 SmoothLoader 队列就返回（分帧异步），postfix 时刻王国列表尚未恢复。

### 5. PatchAnnualEconomy

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchAnnualEconomy.cs` |
| HarmonyId | `com.classicaleconomics.annualeconomy` |
| 目标 | `MapBox.updateObjectAge`（原版年度锚点：`MapStats.updateWorldTime` 年号变化时调用，**每年恰好一次**） |
| 类型 | Postfix |
| 用途 | 经济重构（R0 骨架与数据层起）自己的年度结算入口 → `Core/Treasury/AnnualEconomy.OnYear()` |
| 风险 | **低**。R0 阶段是**只读镜像**：postfix 只读金库余额并打一行 verbose 日志，不修改任何原版数据；总开关 `econ_rework_enabled` 关闭时第一行返回（等于不装）；异常一律吞掉 |

### 6. PatchTaxFlow

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchTaxFlow.cs` |
| HarmonyId | `com.classicaleconomics.taxflow` |
| 目标 | `BehActorGiveTax.execute` |
| 类型 | **Prefix（完全接管：返回 false）** |
| 用途 | 【R1 · F3/F5】市民税改道：80% 入城市金库 + 20% 城主提成（`leader_cut`）；城主不再个人进贡（改年度从城库上缴）。国王 / 无城主 / 城主三分支沿用原版语义 |
| 风险 | **中**。这是**每市民每年**的高频路径，禁止任何分配；安全线 `!econ_rework_enabled \|\| !treasury_enabled \|\| 缺城市/缺王国` → 返回 true 走原版；异常时**不交回原版**（否则同一份 loot 会被收两次） |

### 7. PatchFoodPayment

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchFoodPayment.cs` |
| HarmonyId | `com.classicaleconomics.consumption` |
| 目标 | `BehTryToEatCityFood.eatFood`（private）/ `BehRepairEquipment.execute` / `ItemCrafting.craftItem` / `BehLaunchFireworks.execute` |
| 类型 | Prefix（记钱包）+ Postfix（回补） |
| 用途 | 【R1 · F7/F8】4 个"钱花掉就没了"的销毁点，把**实际扣款**回流城市金库；`market_leak_rate` 是平衡阀（泄漏部分真销毁） |
| 风险 | **低**。回补额恒 ≤ 实际扣款（按前后差值计量，不用价目公式）；免单分支差值为 0 天然不回补；每个销毁点独立 try/catch |

### 8. PatchInheritance

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchInheritance.cs` |
| HarmonyId | `com.classicaleconomics.inheritance` |
| 目标 | `Actor.newKillAction(Actor, Kingdom, AttackType)` / `Actor.die(bool, AttackType, bool, bool)` |
| 类型 | Prefix 捕获上下文 + Postfix 结算 |
| 用途 | 击杀沿用原版击杀者接收钱包和战利品的路径，并补处理战利品溢出。其他死亡在原版清理后分配尚留在死者身上的实存余额。家庭份额由符合条件的父母、配偶和子女平分，金库与村长兜底取决于经济重构开关。 |
| 风险 | **中**。`die()` 会清理所属与关系，必须在 Prefix 捕获受益人和所属，在 Postfix 检查死亡结果、按实存余额结算。兼容模式跳过安装和结算。 |

---

## 新增补丁的步骤

1. 在新文件里写 `TryInstall()`（幂等：`_installed` 守卫 + try/catch）；
2. 在 `Core/PatchInstaller.cs` 的 `Registry` 追加一行；
3. 在**本文件**追加对应章节（含 HarmonyId / 目标 / 类型 / 用途 / 风险）；
4. 运行 `tools/Test-PatchesManifest.ps1` 确认两处一致。

> 【2026-10-23 删除】**原第 9 条 `PatchStatsRows` 已整体删除**（文件 + Registry 条目 + 本文件章节）。
> 它自 2026-10-15 起就 `TryInstall()` 首行 `return;`（**不装补丁**），删前删后运行时行为完全一致；
> 城市窗口的"特产 / 控制力"信息现在只由我们自己的「城市详情」面板（`UI/CityPanelKit.cs`）呈现。
> 它原先承担的安全锚点（"不许给原版城市窗口打补丁"）已升级为**通用断言**：
> `tools/Test-NoVanillaWindowTouch.ps1` 直接禁止任何源码出现 `showStatRow` / `showStatsRows` 与
> 对 `CityWindow|KingdomWindow|StatsWindow` 的 Harmony 目标；`tools/Test-StatsRows.ps1` 改为断言
> "该补丁必须保持已删除状态"，见下方「红线」一节。

---

### 9. PatchArmyLabel

| 项 | 说明 |
|---|---|
| HarmonyId | `com.classicaleconomics.armylabel`（门槛）+ `com.classicaleconomics.armylabel.gate` / `.label` 两个子实例 |
| 目标 | ① `DebugConfig.isOn(DebugOption)`（**Prefix**，仅接管两个枚举）<br>② `QuantumSpriteLibrary.drawArmies`（**Transpiler**） |
| 用途 | 【军队】地图上军队旁显示 **名称 + 数量**（`长安军`↵`24`），并让国家/城市/军队的兵力数字不再需要开发者模式 |
| 参考实现 | **0.22 DLC**（用户指定）：`E:\code\new\工程\政治经济文化dlc\Code\更好的显示生物信息\ArmyCountDisplay.cs`<br>· `ArmyNameTranspiler`：把 `unitGroup.countUnits().ToString()` 整段换成 `ArmyLabel(unitGroup)` → `城名 + "军\n" + 数量`<br>· `ForceArmyTextPatch`：Prefix 让 `ShowWarriorsCityText` / `ShowAmountNearArmy` 恒为 true |
| 719 对应点 | 719 **没有** `MapIconLibrary`（0.22 的类）→ 对应物是 `QuantumSpriteLibrary.drawArmies`（`base/QuantumSpriteLibrary.cs:3296`，同为 `army.countUnits().ToString() ?? ""`、同被 `DebugConfig.isOn(DebugOption.ShowAmountNearArmy)` 挡住）；国家/城市兵力行在 `base/NameplateText.cs:336/445/495` |
| 安全性 | **匹配不到模式 → 原指令原样返回**（最坏只是不显示名称）；不新增 GameObject、不加每帧逻辑；`ArmyLabel` 全程 try/catch，异常退化纯数字；Transpiler 保留原标签（跳转目标） |
| 门控 | `ArmyRegistry.MapLabelActive()` = 经济总开关 + 国家经营 + **地图军队名牌开关**（`UiPrefs.ArmyMapLabel`，持久化到 `ui_prefs.json`，默认开；设置窗口与内阁"经济线"页各一个按钮）；关掉 ⇒ Prefix 放行原逻辑、`ArmyLabel` 返回纯数字 |
| 回退 | 内阁「经济线」页有「切换显示」按钮；或关掉国家经营；或删除本补丁的 Registry 行 |

---

## 红线：原版窗口零接触（2026-10-16 细化 · 城市侧面板与王国面板）

**背景**（2026-10-15 掩码二分实证）：只要给原版窗口的显示/行列表方法打补丁（bit1 `KingdomWindowIntegration`，
当时还有 bit8 的统计行补丁），原版国家面板的城市列表就点不动；两者都跳过则正常。因此上表第 2 条的
`TryInstall()` **第一行就 `return;`**（连 `Patch(...)` 都不调用）；那个 bit8 统计行补丁已于 2026-10-23
**整体删除**（见上文「新增补丁的步骤」后的删除说明）。

本次新增「城市侧面板 / 王国面板」时把红线**细化为**：

| 允许 | 禁止 |
|---|---|
| **只读**监听选中目标：轮询 `SelectedMetas.selected_city` / `selected_kingdom`（public 静态字段） | 改原版窗口的**子物体 / 锚点 / 布局 / 加行 / 加按钮** |
| 只读地读数据、只在**我们自己的** Canvas 上开窗 | 给原版窗口方法打任何 Harmony 补丁（含 `[HarmonyPatch]` 特性式） |
| 通过 `Core/Market/MarketBoard` 做只读行情计算 | 从城市反查王国（`City.kingdom` 是 internal） |

实现选择：**纯轮询，零补丁** —— `UI/CitySidePanel.cs` 与 `UI/CityPanelKit.cs` 里没有任何
Harmony 引用、也不引用原版窗口类型；面板默认**不自己弹出**，必须先由玩家显式打开一次
（工具栏「城市面板」按钮或内阁「城市」页的按钮），之后切换城市时内容自动跟随。

门禁：
* `tools/Test-NoVanillaWindowTouch.ps1` —— 两个窗口补丁仍须「第一行 return」+ 无特性式补丁，
  并新增断言：`UI/CitySidePanel.cs` 不得出现 Harmony、不得引用原版窗口类型、必须真在读
  `SelectedMetas.selected_city`（注释先剥掉再判定）；
* `tools/Test-CityPanel.ps1` —— 城市/王国面板契约（只读数据源、24 行上限、8 页分页、
  共用文案来源、6 语言键齐全），含 17 条变异测试。

**本功能未新增任何 Harmony 补丁**，故上表补丁条数不变（仍为 9 条）。

### 10. PatchControlMapMode

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchControlMapMode.cs` |
| HarmonyId | `com.classicaleconomics.controlmapmode` |
| 目标 | `Zones.getCurrentMapBorderMode(bool)` / `MetaTypeAsset.getZoneOptionState()` |
| 类型 | Prefix ×2（**提前返回**，不改原版指令） |
| 用途 | 把"控制力地图"接进原版地图模式机制：前者让我们这一档成为"当前地图模式"，后者让我们的 `MetaTypeAsset`（没有 `option_asset`）档位恒为 0（走 `tile_get_metaobject_0`）。 |
| 风险 | 关掉开关时两个前缀都 `return true` 完全放行；任何异常也退回原版行为。 |
| 依据 | 照抄 AW3（AncientWarfare3.0）`Code/patch/AW_MapModeMetaTypePatch.cs` 的同名结构。 |

---

### 11. PatchNameplateGdp

| 项 | 说明 |
|---|---|
| 文件 | `Core/Patches/PatchNameplateGdp.cs`（判定与取值在 `Core/NameplateGdp.cs`） |
| HarmonyId | `com.classicaleconomics.nameplategdp` |
| 目标 | `NameplateText.setText(string, Vector3, int)`（**私有**方法的 **Prefix**）—— 国家链 `showTextKingdom`（decomp L329）与城市链 `showTextCity`（decomp L480）最后都汇到这里 |
| 用途 | 国家铭牌追加**国家 GDP**、城市铭牌追加**城市 GDP**（`城名 人口 \| GDP 1,234`）；随原版显示条件，其它地图模式（文化/宗教/物种/家族/军队/氏族/联盟/语言/控制力）**一律不显示** |
| 参考实现 | **0.22 DLC**（用户指定）：`E:\code\new\工程\政治经济文化dlc\Code\更好的显示生物信息\BetterCreatureInfo.cs` 的 `MapTextMoneyPatch` —— "挂在原版写文本那一步 + 稳定标记幂等重建 + 未装载完不显示"。该 DLC 的 `国家铭牌金钱 / 城市铭牌金钱` 只是设置页登记名 |
| 719 对应点 | `MapText` → `NameplateText`。宽度与文本**都在 `setText` 里落地**：`_old_text = pNewText; _text_name.text = pNewText; _text_width = _text_name.preferredWidth + pAdditionalWidth; _text_rect.sizeDelta = (_text_width, y)`（decomp L569-585）。internal/private 方法能被本工程编译到，是因为 build 引用 `Assembly-CSharp-Publicized.dll`（与 NML 游戏内编译同源） |
| 显示条件 | ① `Zones.showMapNames()` 为假 ⇒ **不显示**（名牌本身不画 ⇒ 原版根本不调 `setText`）；② 模式 = Kingdom 才显国家 GDP；③ 模式 = City 才显城市 GDP（None 时原版当 City）；④ 数据缺失或 GDP ≤ 0 ⇒ 不显示（**不显示误导性的 0**）；⑤ 原版"只显示旗帜"模式（`is_mini`，文本本来就是空串）跳过 |
| 取值口径 | 国家 GDP = `EconomyEngine.KingdomStats[kid].GDP`（与内阁/外交/排行/GDP 图同一份）；城市 GDP = `CityEconomy.Of(city).CityGdp`，由**同一次遍历的同一个 `money + loot` 和式**按 CityId 聚合（`TradeSimulationWorker.Compute`）⇒ **不新造口径** |
| **底板宽度（2026-10-19 修复）** | 用户反馈"铭牌不够长"（GDP 溢出底板）。**实测根因**：底板 `MainBackground` 是 `Image(Tiled) + HorizontalLayoutGroup + ContentSizeFitter`，宽度完全由 fitter 按布局首选宽算出；而原版 `setText` 在**我们追加之前**就已算完 `_text_width`/`_text_rect.sizeDelta`，Postfix 只改最终 `Text.text`、`_old_text` 里仍是短串 ⇒ 之后每帧 `_old_text == pNewText` 成立、那段宽度重算**再也不会执行** ⇒ 底板停在旧宽度。<br>**修法**：改为 `setText` 的 **Prefix**，把后缀拼进它的**入参字符串**（`ref string pNewText`）⇒ `_old_text`/`text`/`_text_width`/`_text_rect` 全按**完整文本**算，`.text` 真的变化 ⇒ Unity 自己 `SetLayoutDirty()` ⇒ ContentSizeFitter 用含 GDP 的首选宽重算底板。**不需要任何"追加后补尺寸/补布局"的代码** |
| 每帧开销 | 只读 `is_mini` + 判 `nano_object` 类型 +（国家/城市才）算后缀；**当前地图模式按帧缓存**（一帧几百块名牌只算一次）；文本没变时原版 `_old_text` 相等 ⇒ 连 `.text` 都不写、不重排；GDP 取值是字典查表 / 字段读，零全量扫描 |
| 安全性 | **只改原版自己传进来的字符串**，不碰 `Text.text` / RectTransform / 布局组件 / GameObject（门禁与性能审计都断言这一点）；名牌关掉时原版不进这条链 ⇒ 结构上不可能漏出 GDP，也不会留下空底板；全程 try/catch，失败只记**一次**日志并退回原版文本；`setText` 找不到 ⇒ 补丁自废（仅安装时一条警告） |
| 门控 | `NameplateGdp.Enabled`（会话开关，默认开）；`SuffixFor` 每次复核全部显示条件 |
| **本地化（2026-10-19 六语）** | 标签与整段格式全部走语言键，代码里**零** "GDP" 字面量：<br>· `nameplate_gdp` = 标签：简中/繁中/英/日 `GDP`、俄 `ВВП`、德 `BIP`；<br>· `nameplate_gdp_fmt` = 整段模板 `" \| {0} {1}"`（`{0}`=标签，`{1}`=数值；契约：`{0}` 必须在 `{1}` 之前）。<br>连分隔符也走模板 ⇒ 任何语言想换分隔符/词序只改语言包。<br>**千分位保持 InvariantCulture 逗号**：本模组所有数字展示（`UIHelpers.FormatCompact` 的 "N0"、`NationEngine.FormatGold`、王国排行表）都统一用 InvariantCulture，**全仓库没有任何一处按语言切换千分位**；只在名牌这一处切换会让同一屏上"名牌 4.433 / 排行表 4,433"自相矛盾。模板只负责标签与词序。<br>**每帧零分配**：`LocalizationService.CurrentLanguage` 已是缓存属性，标签/模板只在**语言变化时**查一次（`if (lang == _locLang) return;`），`LocalizationService.Get` 返回字典里存的那个字符串（无分配、无 `string.Format`），模板 `{0}/{1}` 切分也只在语言变化时做一次并缓存三段 ⇒ **本地化本身零分配**；另加 best-effort 记忆（同标签引用+同数值+同分支直接返回上次那串）。 |
| 门禁 | `tools/Test-NameplateGdp.ps1`（正断言 + **45 条变异**自证，含"回去写渲染字段/手工重排/手改尺寸"三条宽度契约变异，与"硬编码标签/俄德照抄英文/模板丢占位符/语言包缺键/去掉按语言缓存/每帧 string.Format"六条本地化变异）；`performance_audit.ps1` 第 11 节（名牌热路径契约）；`Test-LocalizationCoverage.ps1`（六语键齐全 + 六语键集合一致） |

---

### 12. PatchLocalizedTextRefresh

| 项 | 说明 |
|---|---|
| 文件 | `Core/Patches/PatchLocalizedTextRefresh.cs`（桥接层在 `Services/LocalizedTextBridge.cs`） |
| HarmonyId | `com.classicaleconomics.localizedtextrefresh` |
| 目标 | `LocalizedTextManager.setLanguage(string)`（**实例**方法的 **Postfix**） |
| 类型 | Postfix |
| 用途 | 【本地化架构】自建 UI 的**静态 key** 文案改由原版 `LocalizedText` 组件拥有（`UIHelpers.AttachLocalized`）。但 `updateText()` 读的是**游戏自己的表**，而切语言时 `setLanguage → loadLocalizedText()` 会**重建该表**（清掉我们注入的条目），并**在同一函数内同步**跑 `updateTexts()` ⇒ 那一刻我们的键已不在表里、组件会显示**裸键名**。本 Postfix 在游戏重建完表之后**同一帧**重注入我们的键并再调一次 `updateTexts()` ⇒ 窗口期归零 |
| 为什么必须 Postfix | 必须在"游戏重建表 + 跑完它自己的 updateTexts"**之后**执行，否则重注入会被随后的重建覆盖 |
| 覆盖路径 | 游戏内语言列表点选（`LocalizationButton.cs:104`）、读档按存档语言重设（`GameLoadedEvent.cs:63`）、Steam 语言（`SteamSDK.cs:80`）、版本检查纠正（`VersionCheck.cs:180`）—— 全都走 `setLanguage` |
| 幂等 | 重注入用 `LocalizedTextManager.add(key, value, pReplace: true, …)`（覆盖式）⇒ 反复调用只覆盖同值，不会像 `pReplace:false` 那样刷 "Already exists" 错误日志；键集合是 `HashSet`，重复登记无副作用 |
| 覆盖键范围 | ① 所有挂了 `LocalizedText` 的键（`AttachLocalized` 自动登记）；② **第 1 批注入的时代/法典/富国强兵特质键**（`special_locale_id` / `special_locale_description`）与 `era_name` / `trait_group_classical_era` —— 否则切一次语言特质名会退回旧语言 |
| 兜底 | 找不到 `setLanguage` ⇒ 补丁自废并记一条警告；`ConfigCallbacks.OnGameLanguageChanged()` 里的 `LocalizedTextBridge.RefreshAll()`（0.5s 轮询）仍能跟随，只是存在短暂窗口期 |
| 风险 | **低**。Postfix 只做"覆盖式写表 + 刷新已注册文本"，不改原版任何逻辑；全程 try/catch，失败只记一次 |
| 残留（诚实标注） | 【2026-10-19 第 2 件后】接上组件的**静态 key** 站点：**侧栏标签/折叠按钮**、**全部窗口标题**（`FloatingWindow` 一处覆盖 HUD / 内阁 / 事件流 / 富豪榜 / 城市面板 / 王国面板 / 设置窗 / 选国家 / 事件抉择）、**控制力地图图例**（标题 + 三档标签）。相应地把 `SideBar.Relocalize()`、`ControlMapLegend.Relocalize()`、以及 `FloatingWindow.RefreshAllTexts()` 里的手写标题**都删掉了**（避免两套并存漂移）。<br>仍留在手工路径上的只有**动态拼接文本**：名牌 `名字 + 数值`（每帧零分配要求，见 §11）、表格/面板里运行时算出的行字符串、tooltip 注入（`EconomyUI.ReapplyTooltips`）—— 这些 key 不是静态的，**本来就不该由组件拥有**，故 `OnGameLanguageChanged()` 里保留 `LocalizedTextBridge.RefreshAll()` + 各窗口 `RefreshAllTexts()`。 |
| 兜底 | 每个接组件的站点都写成 `if (!UIHelpers.AttachLocalized(text, key)) text.text = L(key);` —— 组件挂不上（异常/被禁用）时自动退回原手工写法，UI 不会因架构改造而空白。 |

### 13. PatchProjectileGuard

| 项 | 说明 |
|---|---|
| HarmonyId | `com.classicaleconomics.projectileguard` |
| 目标 | `Projectile.updateVelocity(float)` |
| 类型 | Finalizer |
| 用途与风险 | 仅处理原版抛射物速度更新的空引用异常，其他异常照常传播。 |

### 14. PatchItemRenderGuard

| 项 | 说明 |
|---|---|
| HarmonyId | `com.classicaleconomics.itemrenderguard` |
| 目标 | `ItemRendering.getItemMainSpriteFrame`、`DynamicSprites.getItemSpriteID`、`DynamicSprites.getCachedAtlasItemSprite` |
| 类型 | Prefix |
| 用途与风险 | 异常的手持贴图数据回退为空帧或守卫约定的空贴图标识。 |

### 15. PatchClanSortGuard

| 项 | 说明 |
|---|---|
| HarmonyId | `com.classicaleconomics.clansortguard` |
| 目标 | `ListSorters.sortUnitByAgeOldFirst(Actor, Actor)` |
| 类型 | Prefix |
| 用途与风险 | 氏族选族长时为排序中的空 Actor 提供比较结果，正常 Actor 交还原版。 |

### 16. PatchDeadCheckGuard

| 项 | 说明 |
|---|---|
| HarmonyId | `com.classicaleconomics.deadcheckguard` |
| 目标 | `BatchActors.u4_deadCheck` |
| 类型 | Finalizer |
| 用途与风险 | 抑制批处理死亡检查中的 `ArgumentNullException`，其他异常照常传播。 |

### 17. SmoothBorderMap

| 项 | 说明 |
|---|---|
| HarmonyId | `com.classicaleconomics.smoothborder.map` |
| 目标 | `ZoneCalculator` 重画、上色、清理与刷新，`QuantumSpriteLibrary` 占领与底色，`ActionLibrary.inspectCity` |
| 类型 | Prefix + Postfix |
| 用途与风险 | 配置启用且启动时未处于第一人称模式，经 `SmoothBorderMapInstaller` 按 `CityBorderMap` 类型安装。主动接管地图渲染，有同类补丁冲突风险。 |

### 18. ImportantPersonGuard

| 项 | 说明 |
|---|---|
| HarmonyId | `com.classicaleconomics.importantpersonguard` |
| 目标 | `Actor.isImportantPerson()` |
| 类型 | Prefix |
| 用途与风险 | 仅当 `__instance` / `kingdom` / `data` 任一为空时短路返回 `false`（跳过原实现，止住 `BehCheckReproductionBasics → BabyHelper.isMetaLimitsReached → isImportantPerson` 的每帧 `NullReferenceException` 刷屏），其余情况一律交还原版，**不吞其它异常**。风险低：不改变任何合法单位的行为。 |

### Aw3Adapter

| 项 | 内容 |
|---|---|
| 文件 | `Core/Compat/Aw3Adapter.cs` |
| HarmonyId | `com.classicaleconomics.aw3.taxbridge` |
| 目标 | `CityEconomyService.GetTaxContribution(Kingdom)`、`CityEconomyService.TryGetLatestCachedTaxContribution(Kingdom, out float)`（反射取得，类型 internal） |
| 类型 | Postfix（把返回值替换为我方税源） |
| 用途 | AW3 没有经济系统、只有年度仪表；它的腐败/贡金/宗藩三条链唯一输入就是这两个方法。接上后它读到的税值来自我方城市库存与阶层税率 |
| 风险 | 低。AW3 不在场时完全不安装；经济重构总开关关闭时主动让位（不改它的原值）；全程 try/catch，改版只打跳过日志 |

### EmpirecraftAdapter

| 项 | 内容 |
|---|---|
| 文件 | `Core/Compat/EmpirecraftAdapter.cs` |
| HarmonyId | 无（纯反射读，不打补丁） |
| 目标 | `KingdomExtension.Money`（帝盒自建国库，long）；`EmpireCraftWorldLawLibrary.empirecraft_law_no_commoners`（无小人模式法则） |
| 类型 | 只读适配器 |
| 用途 | 帝盒有自己的 long 国库，与我们的 KingdomTreasury 互不可见；读它出来供面板并排显示，避免同屏两个国库却不知道谁是谁 |
| 风险 | 低。只读、不调 LedgerTransfer、不写帝盒数据；帝盒不在场或改版只打跳过日志（2 秒节流重试） |

### DujLedgerBridge

| 项 | 内容 |
|---|---|
| 文件 | `Core/Compat/DujLedgerBridge.cs` |
| HarmonyId | 无（纯反射读 + 每年对照日志） |
| 目标 | 外交大修的 `vd_treasury`（原版 `custom_data_int` 的 int 键，读法 `data.get("vd_treasury", out int, 0)`） |
| 类型 | 只读桥 + 让位开关 |
| 用途 | ①每年打一条「我方国库 vs 它方 vd_treasury」对照，双抽/少钱可见；②`SuppressOurF5` 在外交大修在场时关掉我方 F5 进贡，避免同一税基被抽两次 |
| 风险 | 低。只读；不需要额外反射（`custom_data_int` 是 public 字段）；取不到返回哨兵不冒充 0；让位代价（它关闭经济时我们少记一笔）已在注释写明 |


### 19. CaravanHeadless

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchCaravanHeadless.cs` |
| 目标 | `ActorAnimationLoader.generateFrameData` |
| 类型 | Postfix |
| 用途 | 商队驮夫**不显示人头**（只留货担），与原版人形角色区分 |
| 风险 | 低。仅改动画帧数据；补丁打不上时驮夫按原版显示，不影响逻辑 |

### 20. CaravanAiGuard

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchCaravanAiGuard.cs` |
| 目标 | `setCitizenJob` / `checkCitizenJob` / `makeJob` / `City.makeWarrior` |
| 类型 | Prefix（**当前不安装**） |
| 用途 | 防止原版作业系统把驮夫抓去种地/盖房/征兵，覆盖商队的移动指令 |
| 风险 | **无**。2026-12-01 商队改为虚拟商贸（`Core/Trade/CaravanEngine.cs`，不再生成任何原版单位）后，本补丁已无防守对象，`TryInstall()` 只打一条「已停用」日志并直接返回。保留装配位是为了将来若恢复实体商队能一行接回 |

### 21. CaravanStateSkin

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchCaravanStateSkin.cs` |
| 目标 | `ActorTextureSubAsset.getUnitTexturePath` |
| 类型 | Postfix |
| 用途 | 按商队**载货 / 空载**状态切换驮夫贴图（沿用 0.22「大和民族」的状态贴图机制） |
| 风险 | 低。贴图路径不存在时抛异常并回退原版路径，不阻断渲染 |

### 22. CapitalNameplateGold

| 项 | 内容 |
|---|---|
| 文件 | `Core/Patches/PatchCapitalNameplateGold.cs` |
| 目标 | `NameplateText.showTextCity` |
| 类型 | Postfix |
| 用途 | 首都城市名的**描边换成金色**，在地图上与普通城市一眼区分 |
| 风险 | 低。纯配色改动；找不到城名文本时静默跳过 |

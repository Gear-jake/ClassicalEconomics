# C 线：UI 层与 Services 层审计（只读静态分析）

- 审计对象：`UI/`（37 个 `.cs`） + `Services/`（7 个 `.cs`），版本 2.3.5 / targetGameBuild 719 / NML 源码模组
- 方法：纯静态阅读 + 正则统计。**未运行游戏、未改任何源码、未执行 `tools/` 下任何门禁脚本**（只读了 `tools/Audit-HardcodedCjk.ps1` 的分类口径，统计另做一套，见 §4）
- 证据约定：`文件:行号` 均指本仓当前工作区实际内容；标注 **【确证】** = 代码路径可直接读出、**【推断】** = 需实机或编译期验证
- 前提（Lead 已确认，本线复核过源码位置）：`MapBox.cs:1692` `_is_paused = Config.paused || ScrollWindow.isWindowActive() || RewardedAds.isShowing();`；`ScrollWindow.isWindowActive()` 在 `ScrollWindow.cs:125`、`isCurrentWindow(string)` 在 `ScrollWindow.cs:539`。⇒ **任何 ScrollWindow 系窗口激活即暂停游戏**，这条约束解释了本模组为什么自建悬浮窗（不注册 ScrollWindow）。

---

## 0. 交接口径校正（行数已漂移，先对齐再读后面）

任务描述里的行数与工作区实际不一致，本报告一律用实测值：

| 文件 | 交接口径 | 实测（本工作区） | 备注 |
|---|---:|---:|---|
| `UI/SideBar.cs` | 1050 | **1134** | 已含 W6.3 滚动条素材抽取 `SideBarScrollSkin`（`:954`） |
| `UI/CityPanelKit.cs` | 692 | **755** | |
| `Services/ConfigCallbacks.cs` | 1186 | **1398** | 全仓最大文件（第二名是 `SideBar.cs` 1134） |
| `Services/EventStreamService.cs` | 452 | **497** | |
| `Services/UiPrefs.cs` | — | **171** | |
| `UI/` 合计 | 34 文件 | **37 文件 / 约 11438 行** | 目录里有 37 个 `.cs`，任务写 34 |
| `Services/` 合计 | 7 文件 | **7 文件 / 约 2917 行** | 文件数与任务一致 |

> 结论：任何"某文件 X 行"的旧口径都不要再引用；`ConfigCallbacks` 与 `SideBar` 是仅有的两个千行级文件。**【确证】**

---

## ① UI 体系真实结构

### 1.1 分层（真实调用关系，不是设计意图）

```
入口层      EconomyUI（`:15` 静态门面：建 Tab / 建窗口 / RefreshOverview / OnWorldUnavailable）
            SideBar（`:50` 静态类：右侧竖列，自己一套状态机 + 自建画布）
            ControlMapLegend（`:13` 静态类：左上角图例，自建画布）
窗口框架层  FloatingWindow（`:13` abstract MonoBehaviour，10 个子类）
            ├─ EconomyHUD（partial，3 文件：本体 / .Overview / .Charts）
            ├─ CabinetWindow（partial，6 文件：本体 / .Pages / .Chart / .Diplomacy / .DujLaw / .EconomyLinePage）
            ├─ EventWindow（partial：本体 / .Newspaper）
            ├─ EventChoiceWindow / RichListWindow / FlowTrendWindow / NationPickWindow / SettingsWindow
            └─ CitySidePanel / KingdomSidePanel（"跟随原版窗口自动出现"的两个侧面板）
数据/文案层  CityPanelKit（`:47` 静态，**不是窗口**）+ PanelText（`:18`）
构件层      UIHelpers（骨架原语）/ UIComponents（卡片·标题·徽章·行）/ TableKit（真表格）
            UIStyles（token）/ VanillaSkin（抽本体素材）/ VanillaChartPalette（抽本体配色）/ UIArt（自绘 9-slice）
            ChartMeshGraphic（Mesh 图表）/ UIFx（协程动效）/ StateButton（工具栏状态按钮）
            IconLoader / SideBarIcon / SideBarScrollSkin / VanillaWindowProbe（只读查询）
```

**并行基类/框架共 3 套 + 1 个伪框架**（**【确证】**）：

1. `FloatingWindow` 一套管 10 个窗口（面板/标题栏/关闭/拖拽/缩放/滚动/停靠/暂停通知/行池）；
2. `SideBar` 自建一套（画布 + 视口 + ScrollRect + 滚动条 + 折叠态 + 长按 tip），**只复用** `UIHelpers.SetupCanvas/CreateButton`（`SideBar.cs:292`、`:492`）与 `UIHelpers.AttachLocalized`；
3. `ControlMapLegend` 自建微型画布（`ControlMapLegend.cs:25-28`，`SetupCanvas(..., 32000f)`），无标题栏/拖拽/滚动；
4. `CityPanelKit` 名字像"面板工具包"，实际是**文案与口径生成器**（`CityPanelKit.cs:37-46` 注释自称"唯一文案+口径来源"，只产出 `PanelText`），窗口壳由 `CitySidePanel`/`KingdomSidePanel` 负责。名字误导是接手成本的一部分。

### 1.2 骨架重复："创建面板/标题栏/关闭/拖拽/滚动"实际写了几遍

`FloatingWindow.BuildPanel()`（`FloatingWindow.cs:213-279`）本该是唯一实现，但**两个子类整段覆写、且没有调用 `base.BuildPanel()`**：

| 骨架部件 | 基类 | EconomyHUD 覆写 | CabinetWindow 覆写 |
|---|---|---|---|
| `SetupCanvas` | `:216` | `:254` | `:68` |
| `CreatePanelRoot` | `:217` | `:257` | `:70` |
| `CaptureRestingX`（停靠位） | **`:222`** | ❌ 缺（全文件仅 `:199` 在 `ResetLayout` 里调） | ❌ 缺（全文件无调用） |
| `CanvasGroup`（动效用） | `:220-221` | ❌ 缺 | ❌ 缺 |
| 套本体皮肤 | `:225-236`（含 `else if (UseVanillaSkin) ApplyVanillaSkin()`） | ✅ `:263`（并有修复注释） | ❌ **缺**（皮肤只在 `Show()` 时由基类补上） |
| `CreateDragArea` | `:237` | `:266` | `:74` |
| `CreateWindowTitle` | `:238-241`（用 `Fs(TitleFontSize)`） | `:267-269`（用裸 `TitleFontSize`） | `:75-76`（用裸 `TitleFontSize`） |
| 标题下划线 / 内描边 | `:252-265` | ❌ 缺 | ❌ 缺 |
| `CreateResizeHandles` | `:266` | `:270` | `:77` |
| `CreateCloseButton` + 皮肤避让 | `:267-274` | `:271-277`（自己写的避让，用 `SkinTopInset*0.6f`） | `:78`（**无避让**） |
| `CreateScrollContent` + topInset | `:277-278` | `:320-322`（另算 TabBar 高度） | `:102` |

结论：**"面板骨架"实际有 3 份**；`CreateCloseButton`/`CreateWindowTitle`/`CreateDragArea`/`CreateResizeHandles`/`CreateScrollContent` 各被调用 4 次（1 次定义 + 3 份骨架），见 §2-D1/D2。

其它重复实现（同一功能两份以上）：

| 逻辑 | 位置 A | 位置 B | 位置 C |
|---|---|---|---|
| 面板停靠/滑入停靠位置 | `FloatingWindow.cs:162-166` | `EconomyHUD.cs:199`（仅复位时） | — |
| 拖拽移动 | `UIDragHandler`（`EconomyHUD.cs:609-635`） | `DraggableWindowButton`（`DraggableWindowButton.cs:13-53`） | `SideBarButtonFx`（`SideBar.cs:1086-1117` 手势抑制） |
| 内容行 AddLine | `FloatingWindow.cs:415-433`（带行池） | `CabinetWindow.cs:224-228`（`private new`，**屏蔽基类行池**） | `EconomyHUD.cs:463-489`（私有重载 + 自己的 `_textPool`） |
| 分割线 AddDivider | `FloatingWindow.cs:435-452` | `CabinetWindow.cs:230-233` | `TableKit.cs:161`（表内线，用途不同） |
| NewRow + AddRowButton | `CabinetWindow.cs:235` / `:254` | `SettingsWindow.cs:245` / `:265` | `NationPickWindow.cs:216`（AddRowButton） |
| "画布高度/缩放因子"换算 | `SideBar.cs:245-272`（按 CanvasScaler 配置复算） | `EconomyHUD.cs:98-114`（同一算法、写死 1920×1080 与 match=0.5） | `UIHelpers.cs:231-240`（真正的配置源 `SetupCanvas`） |

`EconomyHUD.cs:96` 作者自己写了「与 `SideBar.CanvasHeight()` 同一套公式（同一坑、同一修法；**抽出公共 helper 属后续重构**）」—**【确证】** 这是已知技术债，不是我的推测。

### 1.3 刷新模型（谁触发、重建还是就地更新、分配热点在哪）

**唯一 UI 刷新门面 = `EconomyUI.RefreshOverview(bool refreshCabinet = false)`（`EconomyUI.cs:227-250`）**，内部按窗口分派：

```
RefreshOverview
├─ SideBar.EnsureBuilt()                                  // 幂等自愈（:230）
├─ EconomyHUD.RefreshCurrentSection()  仅可见时           // :231-234
├─ RichListWindow.RefreshNow()         仅可见时           // :235-238
├─ NationPickWindow.RefreshNow()       仅可见时           // :240-243
├─ CabinetWindow.RefreshNow()          仅 refreshCabinet  // :246-249
└─（EventWindow / EventChoiceWindow / 两个 SidePanel 不在此列，各有独立驱动，见下）
```

调用点全表（**【确证】**，源自全仓 grep）：

| 调用点 | 频率 | 备注 |
|---|---|---|
| `EconomyModMain.cs:540` | **实时路径**（配置 `real_time_refresh` 开启时按秒） | `TradeSimulationWorker.TryConsume()` 成功后只刷 UI（`:537-541`） |
| `EconomyModMain.cs:355` | 手动采集按钮 | `refreshCabinet: true`（整页重建内阁） |
| `EconomyModMain.cs:122` | 每游戏年（快照尾 `WriteCycleSnapshot`） | `refreshCabinet: true` |
| `EconomyModMain.cs:50` | 世界就绪/初始化 | |
| `EconomyModMain.cs:387` | 实时刷新熔断分支（人口 ≥ 阈值）**只刷 UI 不重算** | 这条路径会以同样的频率打 `RefreshCurrentSection` |
| `SideBar.cs:110` / `:131` | 用户点「清空历史」/「切换阶段」 | |
| `Core/KingdomPowers.cs:131` | 权能执行后 | |
| `Core/NationSave.cs:325` | 读档恢复后 | `refreshCabinet: true` |

**重建 vs 就地更新（按窗口）**：

| 窗口 | 刷新方式 | 池化覆盖 | 证据 |
|---|---|---|---|
| EconomyHUD | `ClearContent()` + 全量重建当前页 | 纯文本行进 `_textPool`（cap 160）；**构件（统计卡/王国行/徽章/区块标题）每次销毁重建** | `EconomyHUD.cs:383-400`、`:426-447`、注释 `:428-430` 自认 |
| EconomyHUD 图表页 | **常驻宿主**，只更新数据/文字 | 图表 GameObject 只建一次；系列对象池 `_seriesPool`/`_chartSeriesEntryPool` | `EconomyHUD.Charts.cs:19-69`、`:659-771` |
| CabinetWindow | **整页 `Destroy` 所有子物体** | ❌ 无池（`_pageLines` 只是记账）；且有"清理非页容器残留"的兜底清扫 | `CabinetWindow.cs:162-204`（`:165-167`、`:173-186`） |
| EventWindow | 版本门控：`EventStreamService.Version` 不变则直接 return | 基类行池 | `EventWindow.cs:66-73` |
| RichList / NationPick / Settings / FlowTrend / 两个 SidePanel | 全量重建 | 基类 `_linePool`（cap 512，**按 GameObject 名精确匹配**"Line"/"Divider"） | `FloatingWindow.cs:80-81`、`:381-413` |
| EventChoiceWindow | 全量重建（`Destroy` 全部子物体） | ❌ 无池 | `EventChoiceWindow.cs:142-147` |

**分配热点（有证据的）**：
1. `CabinetWindow` 每次重建 N 个 GO（`PerfCounters.AddUiDestroyed(CurPage.transform.childCount)` 自己记账）——年度路径 + 手动采集 + 语言切换 + 窗口缩放都会触发；
2. `EconomyHUD` 实时路径（每秒级）重建全部构件：`UIComponents.CreateStatCard`（`UIComponents.cs:79`）每次都 `new GameObject` + `Texture`/`Sprite` 引用装配，**每秒一次的稳定分配**；
3. 两个 `SidePanel` 各自 0.25s 轮询 `VanillaWindowProbe`（`CitySidePanel.cs:74-80`、`KingdomSidePanel.cs:72-78`）——不重建，只做 `isCurrentWindow` 查询，成本可接受；
4. `EventWindow.RefreshNow()` 虽然版本门控，但 `OnYearBoundary` 先 `InvalidateContent()` 再刷（`EventWindow.cs:60-63`），所以**每年至少重建一次整版报纸**（含插图加载）。

### 1.4 视觉层：不是"两套皮肤同时活"，是**三套**（外加一处白加载）

| 皮肤体系 | 素材来源 | 生效范围 | 证据 |
|---|---|---|---|
| `VanillaSkin`（抽本体） | `Resources.Load("windows/kingdom")` 预制体上的 Sprite/Color，**只读不 Instantiate** | 8 个窗口 `UseVanillaSkin => true`（HUD/Cabinet/两个 SidePanel/RichList/NationPick/Settings/FlowTrend） | `VanillaSkin.cs:28`、`:182-330`（`:195-200` 明确写了"绝不 Instantiate"的教训）、各窗口 `override` 行见 §2 |
| `UIArt`（自绘石板金边） | mod 目录 `GameResources/ui/panels/*.png` | ① `CreatePanelRoot` **无条件**先套 `panel_9slice`（`UIHelpers.cs:255-262`）② 按钮底 `button_9slice`（`:149-151`）③ 纸张 `paper_9slice` | `UIArt.cs:34-65` |
| `CustomPanelSprite`（纸质/报纸风） | 同上 `paper_9slice` | EventWindow、EventChoiceWindow | `EventWindow.cs:48`、`EventChoiceWindow.cs:72` |
| `VanillaChartPalette`（抽本体配色） | 本体语义色 | 图表色带 + 阶段徽章（`UIStyles.Phase*` 转发） | `UIStyles.cs:42-45`、`VanillaChartPalette.cs:26` |

关键细节：`CreatePanelRoot` 先套 `UIArt` 石板、随后 `ApplyVanillaSkin()` **覆盖**成主体底图（`FloatingWindow.cs:295-344`）⇒ 对 8 个 `UseVanillaSkin=true` 的窗口，那张 PNG **每次建窗都白读一次**（有缓存，非每帧，但语义上是"两套皮同时装配，后一套赢"）。真正同时在场上的是：**本体深色框 + 自绘石板按钮/卡片 + 纸质事件窗** 三种视觉语言。

**硬编码样式规模（我自己统计，**[确证]**）**：

| 指标 | 数值 | 口径 |
|---|---:|---|
| `new Color(` 在 `UI/` 总计 | 120 | 其中 `UIStyles.cs` 内 38（token 定义），**token 之外 82** |
| `sizeDelta = new Vector2(<数字>` | 32 | 直接写死像素 |
| 浮点字面量 `NNNf` | **1699** | `UI/*.cs` 全部（含数量与尺寸），约合"每 7 行一个魔法数字" |
| `Fs(...)` 调用（ui_scale 统一缩放） | **149** | 覆盖了行高/字号，但**不含**下面两处漏网 |
| `UIStyles.` 引用 | 258 | token 采用率尚可 |

`ui_scale` 漏网的两处（**【确证】**）：`EconomyHUD.cs:269` 与 `CabinetWindow.cs:76` 传标题字号时用裸 `TitleFontSize/TitleLineHeight`，而基类 `FloatingWindow.cs:241` 用 `Fs(TitleFontSize), Fs(TitleLineHeight)` ⇒ 放大 UI 时 HUD/内阁的**标题不跟着放大**，与其余窗口不一致。

### 1.5 本地化：路径、切换、硬编码残留、键健康度

**加载路径（两条并存）**：

1. **自建 UI 用**：`LocalizationService`（`LocalizationService.cs:14`）——语言跟随游戏本体（`GetGameLanguage()`：先读 `LocalizedTextManager.current_language.id`，失败再用反射读 `language` 字段，`:65-95`），映射见 `ResolveModLanguage`（`:101-134`），6 个 JSON 懒加载（`:152-200`），`Get()` 三级回退 当前语言 → en → zh → 返回 key 本身（`:217-238`）。
2. **NML 设置窗口用**：`EconomyConfigCallbacks.RegisterLocales()`（`ConfigCallbacks.cs:21-59`）走 `LM.LoadLocale(...)`，**只注册 `zh / ch / cz / en / zh_tw / ru`（`:34-51`）**。

**切换路径**：`EconomyModMain.cs:630-631`（0.5s 轮询 `CheckGameLanguageChanged()`）→ `ConfigCallbacks.OnGameLanguageChanged()`（`ConfigCallbacks.cs:528-552`）→ 手工点名 8 个窗口 `RefreshAllTexts()` + `LocalizedTextBridge.RefreshAll()` + `ControlMapLegend.Relocalize()` + `RefreshTraitLocale()` + `EconomyUI.ReapplyTooltips()`。另有正路：`PatchLocalizedTextRefresh` 挂 `LocalizedTextManager.setLanguage` 的 Postfix（`PatchLocalizedTextRefresh.cs:54`），"同一帧重注入 + `updateTexts()`"（`LocalizedTextBridge.cs:99-110`）。侧栏文案已改为 `LocalizedText` 组件拥有（`SideBar.cs:531`、`:591`），不再手写刷新。

**6 语键健康度（我自己的文件级统计，**[确证]**）**：

- 6 个文件各 **3980 个键，键集完全一致，0 缺失、0 多余、0 重复键**（`ConvertFrom-Json` 与行级正则两种方式互相验算；唯一缺陷是 `en.json:3975` 一行塞了 6 个键 `sidebar_controlmap*`/`controlmap_*`，格式不齐但语义无损）。
- 代码里**静态字面量**引用 377 个键（其余走动态拼接：`ev_<id>`、`ev_<id>_<opt>`、`event_family_<family>`、`law_lv<n>`、`law_pol_lv<n>`、`bank_risk_<n>`、`cabinet_law_duj_tab_<n>`）；我逐族实测这些动态键**全部存在**（抽查 `law_lv0..4`、`law_pol_lv0..2`、`bank_risk_0..2`、`cabinet_law_duj_tab_0..2`、`event_family_{finance,disaster,court,military,civil,diplomacy}` 均在表内）。
- 含空格键 175 个，全是配置项描述用的 `"<key> Description"` 形态（NML 约定）。

**硬编码中文（我自己的口径，与 `tools/Audit-HardcodedCjk.ps1` 不同）**：脚本口径按"整条语句"分类（LOG/ID/PLAYER/COMMENT，见脚本 `:12-23`、`:73-77`）；我用的是**更保守的"逐行、去掉行尾注释后仍含 CJK、且能抓出含 CJK 的双引号字面量"**：

| 目录 | 含中文字面量的行 | 涉及文件 | 注释行（含中文） |
|---|---:|---:|---:|
| `UI/` | **61** | 15 | 1425 |
| `Services/` | **19** | 5 | 360 |
| `Models/` | 0 | 0 | 186 |
| `Core/`（参考，属 A/B 线） | **414** | 54 | 3409 |

把 `UI/`+`Services/` 那 80 行逐条看过：**除 3 处全角标点外，全部是 `Debug.Log/LogWarning` 诊断串**（清单见 §2-D18）。3 处：
`CityPanelKit.cs:210` `string.Join("＋", ...)`；`EventNewspaper.cs:372` `KingdomName + "：" + plain`；`SettingsWindow.cs:162` `diag += "｜" + refl`。

> 结论（与直觉相反，值得记进交接）：**自建 UI 的"硬编码中文"问题基本已清零**，真正的残留集中在 `Core/`（`CompatMetrics.cs` 28 行、`CompatMode.cs` 23 行、`SpendingEngine.cs` 18 行…），属 A/B 线范围。UI 侧的本地化痛点不是"翻译没做"，而是"两条注册路径不一致"（见 §2-D10/D11）。

### 1.6 配置链：`ConfigCallbacks` 到底在做什么，加一个键要改几处

**它在做四件事**（`ConfigCallbacks.cs`，1398 行）：
1. `RegisterLocales()` / `RegisterConfigLocale()`：把我们的 6 语文件灌进 NML 的 locale 字典（`:21-105`）；
2. 三个"预设成组下发"器：`ApplyPacePreset`（`:118`）、`ApplyDifficultyPreset`（`:154`）、`ApplyPerfPreset`（`:596`）；
3. **145 个 `On<Key>Changed` 回调**（NML 按 `default_config.json` 里 `"Callback": "EconomyConfigCallbacks:OnXxx"` 反射调用）；
4. `SyncFromModConfig()`（`:272-496`）：模组加载时从 `ModConfig` 拉一次全量值；其中 `:295-496` 是一个**巨大 switch**，作者注释写明"本段**由生成脚本产出**：一个 switch 覆盖全部标量配置键"（`:288-294`）。

**"五处一致"的真实状态（**[确证]**）**：

| 环节 | 现状 |
|---|---|
| `default_config.json` | **只有 10 项**（`:3-62`），Id/Type/默认值/Callback 齐全；与 `AllConfigIds`（`ConfigCallbacks.cs:62-78`）**逐项一致**（我逐 id 比对通过） |
| `AllConfigIds` | 10 项，用途仅是"给这 10 个 id 注入 `id` 与 `id Description` 两条本地化"（`:94-98`） |
| `Models/UnrestConfig.cs` | **151 个 public 标量字段**（526 行） |
| `SyncFromModConfig` switch | 覆盖约 140 个键（`:302-496`），其中绝大多数已**不在** `default_config.json` 里 |
| 6 × locale | 3980 键齐备，10 个设置项各自的 `id` 与 `id Description` 全部存在 |

**已被破坏的具体例子**：`OnGiniChanged`、`OnCycleEnabledChanged`、`OnBankEnabledChanged`、`OnSpecialtyOutputBaseChanged`… 等 **135 个回调**，在 `default_config.json` 里**没有任何引用**（我按 `Callback` 字段取的 10 个名字与 145 个方法名做差集）。它们只可能被 NML 反射调用，而这个键已不在配置文件里 ⇒ **永久不可达**。同理 `SyncFromModConfig` 里 `case "gini_threshold"`（`:304`）、`case "cycle_enabled"`（`:312`）、`case "bank_enabled"`（`:372`）等分支，只有在玩家**自己往 `config.json` 里手写过这些键**时才可能命中；新装玩家永远走不到。而此时 `ConfigCallbacks.cs:65-67` 的注释仍宣称"其余约 140 个数值…仍可从 `config.json` 手改（`SyncFromModConfig` 会读）"——**这句话对新装玩家已经不成立**。

**"新增一个配置键要改几处"（实测答案，分两档）**：

| 档位 | 必须改的位置 | 处数 / 文件数 |
|---|---|---|
| **A. 要给玩家在设置界面看到** | ① `default_config.json` 加一项（Id/Type/默认值/Callback）② `AllConfigIds` 加 id ③ `ConfigCallbacks` 加 `On<Id>Changed` 方法 ④ `UnrestConfig` 加字段 ⑤ `SyncFromModConfig` switch 加 case ⑥ 6 个 locale 各加 `id` + `id Description` 两键 | **6 处 / 11+ 个文件** |
| **B. 纯内部调参（不进设置界面）** | ① `UnrestConfig` 加字段 ② `SyncFromModConfig` 加 case（③ 想让手改生效还得靠玩家自己的 config.json） | **2 处 / 2 个文件** |

即：作者文档的"5 处"其实是 **A 档的 6 处**（漏算了 `On<Id>Changed` 与 `SyncFromModConfig` 的重复记账），而现在的实际形态是 **A 档只剩 10 个键、B 档 140 个键却没有编译期校验**——键名打错一个字母，`switch` 静默落到 default 分支，**没有任何编译错误、没有任何日志**。

### 1.7 UI 与逻辑的耦合

**UI 直接调用引擎改写入口 22 处（**[确证]**，全在 onClick / Fire 里）**：

| 类别 | 位置 |
|---|---|
| 法典 | `CabinetWindow.Pages.cs:111`、`:126`、`:148`（`LawEngine.SetLawLevel/SetPolicyLevel`） |
| 认领/政策/建造/救济/庆典 | `CabinetWindow.Pages.cs:193`（`NationEngine.Claim`）、`CabinetWindow.Diplomacy.cs:284`、`:292`、`:297`、`:352`、`:356` |
| 银行三要素 + 特许 | `CabinetWindow.Pages.cs:222`、`:225`、`:228`、`:234`、`:238`、`:242`、`:254`、`:260` |
| 抉择事件定案 | `EventChoiceWindow.cs:226`（`DecisionEvents.*`） |
| 手动采集 / 切阶段 / 清历史 / 控制力开关 | `SideBar.cs:105`、`:130`、`:110`、`:89` |
| 暂停位 | `UIPauseCoordinator.cs:72`、`:87`（`Config.paused = ...`） |

**没有命令层、也没有统一门禁**：唯一的"结算期禁用"只覆盖侧栏两项
`SideBar.cs:704-705`：`if (_settling && (pEntry.Id == "collect" || pEntry.Id == "phase")) return;`
内阁/法典/银行/外交的所有按钮在 `AnnualPipeline.IsSettling` 期间**照常可点**——`CabinetWindow.cs:191-194` 只是往页面顶部加一行"结算中"提示，并没有禁用任何按钮。**【确证】**（推断的后果：年度分帧收尾在途时点下治理按钮，会与管线/后台 worker 抢同一批状态，且触发同步 `RefreshNow()`；具体竞态强度需实机复现）。

**只读耦合是干净的**（红线守住了）：`World.world` 只读 12 处、`SelectedMetas` 只读 3 处、`VanillaWindowProbe` 只有 `isCurrentWindow`/`isWindowActive` 两个查询（`VanillaWindowProbe.cs:33-51`），没有任何 `ScrollWindow.showWindow/hideAll` 驱动调用；`VanillaSkin` 读预制体**不 Instantiate**（`VanillaSkin.cs:195-200` 记录了踩过的 41 次 NRE）。

**`UIPauseCoordinator` 的语义**（`UIPauseCoordinator.cs`，95 行）：
- 设计意图正确：可见窗口计数 + `_ownsPause`（`:25-26`），只在"当前未暂停"时接管（`:71`），世界加载中不接管（`:69`），重复显隐由基类去重（`FloatingWindow.cs:136-140` 只在 `was != now` 时通知），世界退出 `ResetAll()` 兜底（`FloatingWindow.cs:174-181`）；
- 但有三个可靠性缺口（详见 §2-D4）：计数包含"自动弹出/自动跟随"的窗口、`RestorePause()` 不校验玩家当前意图直接写 `Config.paused = false`（`:85-88`，而本体 `PauseButton.press()` 是 `Config.paused = !Config.paused` 纯翻转，见反编译 `PauseButton.cs:22-33`）、计数与"谁持有"只有 1 个 bool 没有窗口级身份。

---

## ② 缺陷清单

> 严重度：**高** = 玩家可感知或影响数据/存档安全，且修法明确；**中** = 明确的架构/维护/性能债，短期不致命；**低** = 一致性/整洁度。**【确证】** 与 **【推断】** 分列。

| # | 现象 | 证据（文件:行） | 影响 | 严重度 |
|---|---|---|---|---|
| **D1** | 子类整段覆写 `BuildPanel` 后漏调 `CaptureRestingX()`，`_restingX` 恒为 0；滑入/滑出动画把面板 `anchoredPosition.x` 直接写成 `_restingX` | `FloatingWindow.cs:222`（基类唯一捕获点）、`:104`/`:115`/`:150`（用 `_restingX` 作动画终点）、`UIFx.cs:167-199`（`pPanel.anchoredPosition = new Vector2(pRestX, y)`）；`EconomyHUD.cs:251-325` 与 `CabinetWindow.cs:65-126` 均无调用；`EconomyHUD.cs:199` 是唯一另行调用（仅「复位 HUD」时） | **内阁窗设计位 `x=560`（`:33`）首次打开后归零到 `x=0`（等于屏幕正中）**；HUD 设计位 `x=12`（`:55`）归零为 0。位置与设计不符，且每次打开都复现 | **高** 【确证】 |
| **D2** | 内阁覆写骨架时漏了"先套皮肤再布局"、关闭按钮皮肤避让、标题 `Fs()` 缩放 | `CabinetWindow.cs:37`（`UseVanillaSkin => true`）但 `:65-126` 无 `ApplyVanillaSkin()`（全仓只有 `FloatingWindow.cs` 3 处 + `EconomyHUD.cs:263` 1 处）；对比 `EconomyHUD.cs:260-263` 的修复注释；基类避让逻辑 `FloatingWindow.cs:269-274`；`CabinetWindow.cs:76` 裸 `TitleFontSize` vs 基类 `FloatingWindow.cs:241` `Fs(TitleFontSize)` | 首开瞬间"纯色圆角 → 本体厚框"跳变；关闭按钮压在城堡垛口边框上；`ui_scale` 放大时内阁标题不放大（与 HUD 之外的窗口不一致） | **高** 【确证】 |
| **D3** | UI 直接改引擎状态 22 处，且**没有统一命令门**：结算期只有侧栏 2 项被禁，内阁治理按钮全可点 | `SideBar.cs:704-705`（唯一禁用点）；`CabinetWindow.cs:191-194`（结算期只加提示）；改动点见 §1.7 表 | 年度分帧收尾在途时点击法典/银行/政策/建造 → 与管线抢状态 + 同步刷新叠在结算帧上；这是一个"随时可能长出 bug 的接口"，不是已经确定的 bug | **高** 【确证（无门禁）/ 推断（后果）】 |
| **D4** | `pause_on_panel_open` 的计数覆盖全部 10 个 `FloatingWindow`，其中 2 个由原版窗口状态自动 Show/Hide、1 个由年度流程自动弹出；`RestorePause()` 不看玩家意图直接清暂停 | `FloatingWindow.cs:136-140`（基类统一通知，子类无法退出）；`CitySidePanel.cs:74-128`、`KingdomSidePanel.cs:72-120`（0.25s 轮询 → `Show()/Hide()`）；`EconomyModMain.cs:124-128`（快照尾自动 `EventChoiceWindow.ShowPending()` → `Show()`）；`UIPauseCoordinator.cs:29-41`、`:62-93`；反编译 `PauseButton.cs:22-33`（`Config.paused = !Config.paused`） | ① 开启该设置后，**玩家什么都没点**游戏也会被我们暂停（年度事件弹窗/原版窗口跟随）；② 玩家在我们持有期间点两次暂停键（我们→false→玩家真暂停 true），我们再 `RestorePause` 会把**玩家的暂停**取消 | **高** 【确证（路径）/ 推断（实机观感）】 |
| **D5** | 内阁刷新完全不池化：整页 `Destroy` + `new` 屏蔽基类行池 | `CabinetWindow.cs:162-204`（`:165-167` 销毁当前页全部子物体、`:173-186` 兜底清扫）、`:224` `private new void AddLine` | 每次刷新销毁/重建数十个 GameObject；年度/手动采集/缩放/切语言都触发；`FloatingWindow._linePool` 对内阁完全失效（等于同一份代码里两套生命周期） | 中 【确证】 |
| **D6** | HUD 每秒级实时刷新重建全部构件（只有纯文本行池化） | `EconomyModMain.cs:537-541`（实时消费 → `RefreshOverview()`）、`EconomyHUD.cs:383-400`、`:426-430`（自认"构件仍随刷新销毁重建"）、`UIComponents.cs:79-` | 稳定可测的每秒分配（GC/卡顿来源之一）；与"图表常驻化"的优化思路不一致 | 中 【确证】 |
| **D7** | 三套皮肤并存 + `panel_9slice` 白加载 | `UIHelpers.cs:255-262`（先套 `UIArt`）→ `FloatingWindow.cs:295-344`（再覆盖成 `VanillaSkin`）；`EventWindow.cs:48`、`EventChoiceWindow.cs:72`（纸质） | 观感分裂（本体框 + 石板按钮 + 纸质事件窗）；每次建窗多做一次 PNG 解码/缓存查询；换肤要同时改三处 | 中 【确证】 |
| **D8** | 硬编码样式规模大 + 三套缩放换算，且 `ui_scale` 有两处漏网 | §1.4 表；`SideBar.cs:245-272` / `EconomyHUD.cs:98-114` / `UIHelpers.cs:231-240`（同一公式三处）；`EconomyHUD.cs:96` 自认待抽 helper；`EconomyHUD.cs:269`、`CabinetWindow.cs:76` 漏 `Fs()` | 任何"全局改字号/尺寸"的改动都要扫 82 处 `new Color` 与 32 处 `sizeDelta` 字面量；HUD/内阁标题在放大档位下与其它窗口不一致 | 中 【确证】 |
| **D9** | `ConfigCallbacks` 里 **135/145 个回调永久不可达**；~140 个键的 `SyncFromModConfig` 分支对新装玩家不可达；注释仍宣称"可从 config.json 手改" | §1.6；`ConfigCallbacks.cs:62-78`（10 项）、`:272-496`（~140 case）、`:288-294`（"生成脚本产出"）、`:65-67`（已失效的注释） | 1398 行里约 90% 是"看着在跑、实际不会触发"的代码；键名/类型改动**没有编译期报错**，只能靠门禁；新增设置项实际要动 6 处/11 文件 | **高**（维护性；运行时无直接故障）【确证】 |
| **D10** | 同一个语言码 `ch` 在两条注册路径上映射**相反** | `ConfigCallbacks.cs:36-38`（把 `ch.json`（**简体**，实测 `Locales/ch.json:2` = "阶层重算间隔"）注册给 NML 的 `zh`/`ch`/`cz`）；`LocalizationService.cs:113`（`ch` → `zh_tw`，载 `zh_tw.json` = 繁体，实测 `:2` = "階層重算間隔"） | 繁体（vanilla `ch`）玩家在 **NML 模组设置窗口**看到简体文案，而自建 UI 是繁体；两种口径并存 | 中 【确证】 |
| **D11** | NML 侧只注册 4 种语言文件，缺 `ja`/`de` | `ConfigCallbacks.cs:34-51`（`ch/en/zh_tw/ru`）；而 `LocalizationService` 支持 6 语（`LocalizationService.cs:185-198` 有 ja/de） | 日语/德语玩家在 NML 设置窗口看到裸键/回退文案，自建 UI 正常 ⇒ 同一界面两种语言状态 | 中 【确证】 |
| **D12** | 语言切换靠**手工白名单**点名 8 个窗口 | `ConfigCallbacks.cs:528-552`（8 个 `RefreshAllTexts` + 3 个补充调用）；作者自认历史踩坑 `:523-526`；`EventChoiceWindow`/`NationPickWindow` 不在名单内，依靠"每次 Show 整块重建"的隐含契约 | 新增常驻窗口/常驻宿主忘记登记 ⇒ 切语言后停留在旧语言（历史上已发生一次：侧栏/设置窗/图例）；修复成本极低、复发概率高 | 中 【确证】 |
| **D13** | 把**运行时诊断串**当 locale key 用 | `SettingsWindow.cs:160-163`：`string diag = CompatMode.Evidence; ... diag += "｜" + refl; AddLine(UIHelpers.L(diag), ...)` | `L()` 必然 miss 返回原串（当前"恰好能用"）；一旦诊断串与某个键同名会显示错误文案；德语/俄语界面下这行永远是中文 | 低 【确证】 |
| **D14** | 同名构件重复实现（拖拽 2 份、AddLine 3 份、NewRow/AddRowButton 3 份） | §1.2 表；`EconomyHUD.cs:609-635` vs `DraggableWindowButton.cs:13-53`；`FloatingWindow.cs:415` / `CabinetWindow.cs:224` / `EconomyHUD.cs:463` | 改一处忘一处（D2 就是这种分叉的产物）；`private new` 屏蔽基类成员让"继承"变成"覆盖错觉" | 中 【确证】 |
| **D15** | `_canvasGroup` 建了但从未使用；`UIFx.FadeIn/FadeOut` 全仓无调用点 | `FloatingWindow.cs:76`、`:220-221`；`UIFx.cs:65-120`；grep 结果：仅 `UIFx.SlideX`/`SlideInFromRight`/`SlideOutToRight` 被调用 | 每个窗口多一个无用 `CanvasGroup`；`FadeIn` 的"交叉淡入"能力是死代码（SideBar 注释里承诺的"2-B 交叉淡入"实际只实现了滑动） | 低 【确证】 |
| **D16** | 侧栏高亮复用工具栏状态按钮的绿/白色 | `SideBar.cs:863`（`StateButton.OnColor/OffColor`） | 两个不相干视觉语义耦合：调状态按钮配色会同时改侧栏高亮 | 低 【确证】 |
| **D17** | 事件窗/抉择窗无行池 + 每年重建 + 每次插图加载 | `EventWindow.cs:60-63`、`:70-71`；`EventChoiceWindow.cs:142-147`；`EventNewspaper.cs` 44 处 `Fs()`（整版手工排版） | 每年一次可观的重建（含大版式），不是最热点但可预测 | 低-中 【确证】 |
| **D18** | UI/Services 面向玩家的硬编码中文**仅剩 3 处全角标点**（其余全为日志） | `CityPanelKit.cs:210`（`"＋"`）、`EventNewspaper.cs:372`（`"："`）、`SettingsWindow.cs:162`（`"｜"`）；`UI/` 61 行中文字面量、`Services/` 19 行，逐条看过：其余指向 `Debug.Log/LogWarning`（如 `SideBar.cs:431-435`、`VanillaSkin.cs:207-320`、`OptimeCompatibility.cs:51-225`） | 实际影响≈0；但"全角分隔符按语言换"这件事没做（作者在 `Audit-HardcodedCjk.ps1:49-50` 已裁定为 FMT，可不改） | 低 【确证】 |
| **D19** | 存档双轨（历史/事件流既有"存档内序列化"又有"旁挂文件"），UI 侧读档后靠 `NationSave.cs:325` 手工触发刷新 | `HistoryService.cs:75-137`（`Serialize/Restore`）+ `:153-229`（world store / sidecar）；`EventStreamService.cs:323`、`:463`、`:490`（旁挂写入/恢复）；`NationSave.cs:325-329` | 属 B 线主题，此处只记"UI 依赖读档后的手工刷新点"：漏一次就出现"读档后面板还是上一局数据" | 中（越界，仅供 B 线交叉验证）【确证】 |

**正向确认（避免接手时误推翻）**：
- `VanillaSkin` / `SideBarScrollSkin` 都坚持"只读预制体组件、绝不 Instantiate"（`VanillaSkin.cs:195-200`、`SideBar.cs:949-952`），这是躲开"注册为激活窗口 → 游戏暂停"的正解；
- `SidePanel` 系列只用 `ScrollWindow.isCurrentWindow` 做只读探测（`VanillaWindowProbe.cs:20-23`、`:33-51`），没碰原版窗口驱动接口；
- `LocalizedTextBridge` + `setLanguage` Postfix 是正确的"钥匙归组件所有"的方向（`LocalizedTextBridge.cs:8-29`、`PatchLocalizedTextRefresh.cs:54`），`SideBar` 已迁过去（`SideBar.cs:531`），只剩基类标题一处回退（`FloatingWindow.cs:243-251` 记录了回退原因：实机"标题停在中文"）；
- 6 语 locale **键集 100% 对齐**，动态键族无缺失（§1.5）。

---

## ③ 最该先修 3 条

**1）把 `BuildPanel` 骨架收敛成一份（修 D1 + D2 + D14 的根）**
- 做法：`FloatingWindow.BuildPanel` 拆成 `BuildPanelCore()` + 两个挂钩（`OnAfterTitle()` 建 TabBar / `ContentTopInset` 覆写），`EconomyHUD`/`CabinetWindow` 改为"只加自己的 TabBar 与内容区偏移"，**不再整段复制骨架**；把 `CaptureRestingX()`、`ApplyVanillaSkin()`、`CanvasGroup`、关闭按钮避让、`Fs()` 缩放全部回到基类一处。
- 为什么第一：D1（内阁位置归零）、D2（皮肤跳变/关闭按钮出框/标题不缩放）都是"三个人各写一遍骨架"的直接后果，且**改动量最小、回归面最小**；不先收敛，后面每加一个窗口就多一份同样的坑。
- 验收：内阁首开 `anchoredPosition.x` 应为 560、HUD 为 12（可加一行 `Debug.Log` 或写成门禁断言）；`ui_scale=3.0` 下 HUD/内阁标题与其它窗口字号一致。

**2）给"UI → 引擎"加一道统一命令门，并把暂停协调器改成窗口级身份（修 D3 + D4）**
- 做法：① 所有治理动作（`LawEngine.Set*`、`BankEngine.*`、`NationEngine.*`、`DecisionEvents.*`、手动采集/切阶段）统一走一个 `UICommands.TryExecute(action)`，内部判 `AnnualPipeline.IsSettling || TradeSimulationWorker.IsBusy()` 就拒绝并给一行本地化提示（侧栏那两项目前的特判并入其中，`SideBar.cs:704-705` 删除）；② `UIPauseCoordinator` 改成 `HashSet<FloatingWindow>` 记账，并让 `CitySidePanel`/`KingdomSidePanel`/`EventChoiceWindow` **显式声明"自动弹出不参与暂停"**（基类加 `virtual bool CountsForPause => true`），`RestorePause()` 只在"当前 `Config.paused` 仍是我们写的那次"才清（记录写入序号/或对比 `PauseButton` 图标状态）。
- 为什么第二：这是唯一会**在玩家没有操作时打断游戏**（年度弹窗/原版窗口跟随）和**可能把玩家的暂停取消**（D4）的地方，且它需要的改动集中在 2 个文件（`UIPauseCoordinator.cs` + 一个新增的命令门），与骨架重构互不冲突，可以并行做。

**3）把配置键链"单一来源化"，让不存在的键编译就红（修 D9）**
- 做法：以 `default_config.json` 为**唯一键表**，用一个生成脚本产出 `UnrestConfig` 字段默认值表 + `SyncFromModConfig` 的 switch + `AllConfigIds`（作者注释 `ConfigCallbacks.cs:288-294` 说 switch 已经是脚本产出的，把它扩到全链）；把"内部调参键"从 6 语 locale 与 `SyncFromModConfig` 里清出去（或集中到一个 `advanced_config.json` 并显式标注"仅手改"），顺手删掉 135 个死回调。
- 为什么第三：它不致命，但它是**接手成本的最大项**——1398 行里 90% 是不可达代码，任何人改配置都会怀疑自己改错了地方；而 `SideBar`/`HUD` 这些 UI 改动天然要碰配置（`ui_scale`、`pause_on_panel_open`、`real_time_*`），不先立规矩，D1/D2 修完还会在配置侧再踩一遍。
- 附带的低成本项（可与上面三条一起顺手做）：D10（`ch` 映射统一为 `LocalizationService` 口径，`ConfigCallbacks.cs:37` 的 `ch/cz` 两个注册改为调用 `ResolveModLanguage` 的结果）、D11（补 `ja`/`de` 的 `LM.LoadLocale`）、D13（`SettingsWindow.cs:163` 去掉 `L()` 包裹）。

---

## 附：本报告未做的事 / 边界

- 未运行游戏、未运行 `build_local.ps1`、未执行 `tools/` 下任何脚本（含 `Audit-HardcodedCjk.ps1`、`Test-SideBar.ps1`、`Test-LocalizationCoverage.ps1`）；本报告所有统计均为我在 PowerShell 里独立重算的，口径已写在正文。
- 未改任何源码（唯一写入 = 本文件）。
- 未验证实机观感与竞态：D1/D2 的"视觉后果"、D3/D4 的"竞态强度"都需实机；D1 的"C# 重载/覆写绑定"结论只基于代码结构（`private new` 与 `private void AddLine(string,bool,Color?)`），**未编译验证**。
- `ChartMeshGraphic`（Mesh 图表）、`VanillaChartPalette`（本体配色抽取）只做了结构级阅读，未逐行审计数值逻辑；`EventNewspaper`（557 行报纸版式）只看了一部分，其排版细节未纳入缺陷清单。

# R1 · 帝国盒子（EMPIRECRAFT）UI 风格拆解

> 调研对象：`D:\Program Files (x86)\Steam\steamapps\common\worldbox\Mods\EMPIRECRAFT(帝国盒子)\`
> 目的：把它的界面风格拆成可复现的设计规范，供「古典经济学」重构面板参考。
> 约束：全程只读，未修改、未复制模组目录任何文件；未运行游戏、未编译。
> 标注约定：**【确证】**＝直接读到的源码/文件/字节；**【推断】**＝从命名、注释、上下文推得，未在实机或资源包内验证。

---

## 0. 先纠正任务书的一个前提（很重要）

任务书写「纯编译 DLL，无源码」。实际相反：

| 项 | 实测 | 依据 |
|---|---|---|
| DLL / asmdef | **一个都没有** | 全目录 `Get-ChildItem -Recurse` 过滤 `.dll`/`.asmdef` 结果为空 |
| 源码 | **NML 源码模组**，`Scripts\` 下约 1000 个 `.cs`，其中 `Scripts\UI\` **121 个** | 目录统计 |
| `mod.json` | 已改名为 **`mod.json.close`**（模组当前处于停用状态） | 目录列表 + 文件内容 |
| 版本 | `0.4.7Beta5`，作者 `长明火_CHM` | `mod.json.close` |
| 面板 PNG | `GameResources\ui\` 下**没有** `panels/` `frames/` 之类目录 | 目录树 |

**结论：本报告不是"从字符串反推"，是直接读它的 UI 源码得到的。【确证】**
这比任务书预期的 `strings` 路线质量高一个量级——颜色、尺寸、9-slice 边距、字号全都是明文常量。

> 附带发现：`README.zh.md` 提到的 `Tools/`、`RegimeEditor/` 两个目录在安装副本里**都不存在**（`Tools/FontBake/bake_seal_glyphs.py` 这个烘焙脚本也没随模组发布）。README 与安装副本不同步。

---

## 1. 视觉规范

### 1.1 核心思路：**不画面板，借本体的框**

这是帝盒风格最本质的一条，也是和古典经济学现状差别最大的一条。

帝盒 `GameResources\ui\` 只有这些子目录（无一例外都是**图标/小控件**，没有面板）：

```
banners(4) buttons(20) citymap(77) flags(70) icons(28) nameplates(3) new_world_templates_icons(1)
icons\actor_traits(150) icons\citydev(6) icons\corps(26) icons\cultures(22) icons\emperor(4)
icons\empirelist(9) icons\factories(14) icons\godpowers(57) icons\items(2) icons\plots(52) icons\resources(8)
```

所有面板底板、边框、卡框，**全部是游戏本体的精灵 + 运行时切九宫格**：

```csharp
// Scripts\UI\Components\UIHelper.cs:404-414
// 像素框(FactionFrame 一类 36×36 的框)切好九宫格的精灵：角不拉伸，只拉中间；方框至少 36 高才不压扁边
public static Sprite SlicedFrame(string frame)
{
    if (CardFrames.TryGetValue(frame, out Sprite sliced) && sliced != null) return sliced;
    var source = SpriteTextureLoader.getSprite($"ui/{frame}");
    if (source == null) return null;
    sliced = Sprite.Create(source.texture, source.rect, new Vector2(0.5f, 0.5f),
        source.pixelsPerUnit, 0, SpriteMeshType.FullRect, new Vector4(11, 11, 24, 24));   // ← 9-slice 边距
    CardFrames[frame] = sliced;
    return sliced;
}
```

**9-slice 边距 = `(left 11, bottom 11, right 24, top 24)`**，源图 36×36 ⇒ 中间只剩 1px 可拉伸。【确证】`UIHelper.cs:411`、`:1958`

用到的三张本体系框（全部通过 `frame` 字符串参数传入，不是硬编码）：

| 框名 | 用途 | 依据 |
|---|---|---|
| `FactionFrame` | 默认卡片框 | `UIHelper.cs:417`（`AddCardFrame(panel, frame = "FactionFrame")` 默认值）|
| `FactionFrame_dominate` | "当前/主角"态（左栏首卡、被选中的阵营卡）| `WideKit.cs:59`（`AddRailTitle(..., frame = "FactionFrame_dominate")`）、`UIHelper.cs:1419`、`:1617` |
| `regimeFrame` | 政体卡片 | `UIHelper.cs:1130` |

深色内嵌底条与红色按钮底也是本体资源：

| 资源路径 | 用途 | 依据 |
|---|---|---|
| `ui/special/windowInnerSliced` | 行内深色底条（**只当行底，不当窗口框**）| `SimpleText.cs:27`、`:66`；`Image.Type.Sliced` |
| `ui/special/special_buttonRed` | 危险/红色按钮底 | `AdvancedButton.cs:148` |

**【确证】`windowInnerSliced` 与 `special_buttonRed` 这两个字符串能在 `worldbox_Data\resources.assets`（116 MB）里按 ASCII 扫到 ⇒ 确为本体 Resources 资源。**
**【推断】`FactionFrame` / `FactionFrame_dominate` / `regimeFrame` 在 `resources.assets` 及同级 `*.assets` 里都扫不到该字符串**，可能在其它资源容器/预制体上。帝盒自己的注释已解释了这类情况：`SpriteGetHelper.cs:14`「部分原版切片只挂在预制体上，没有 Resources 路径」。

### 1.2 配色（全部明文 hex，可直接抄）

全模组唯一的调色板定义在 **`WideKit.cs:43-44`**：

```csharp
public const string Gold = "#F3C34A", Cyan = "#7FD8EA", Muted = "#8FA0A8", Green = "#65D66E",
    Red = "#FF6666", Orange = "#E9A85B", Value = "#F2EEE2", Soft = "#C8C2B4";
```

| token | hex | 语义（从调用点归纳）|
|---|---|---|
| `Gold` | `#F3C34A` | 卡片标题、选中项、正统/权威、关键人名 |
| `Cyan` | `#7FD8EA` | 左栏菜单小标题、信息来源类数值、日志卡标题 |
| `Muted` | `#8FA0A8` | 说明文字、未选中项、单位、灰标签 |
| `Green` | `#65D66E` | 好值、正向、生效中 |
| `Red` | `#FF6666` | 坏值 |
| `Orange` | `#E9A85B` | 警告、"重启生效"徽标、限制说明 |
| `Value` | `#F2EEE2` | 主要数值、正文亮色 |
| `Soft` | `#C8C2B4` | 次要正文、键值行左标签 |

**调色板之外还有一批高频硬编码 hex**（同一语义反复出现，等于事实上的第二层色板）【确证】：

| hex | 语义 | 出现处（举例）|
|---|---|---|
| `#E8584F` | 战斗 / 敌对 / 危险 | `MaladyPanel.cs:52`、`WarDisplay.cs:18` 附近、多处 tooltip |
| `#9BD27A` | 好（与 `#E8C35A`/`#E8584F` 组成三档）| `MaladyPanel.cs:52`、`CorpsMapRenderer.cs:1325` |
| `#E8C35A` | 中（三档中档）| 同上 |
| `#C9A7E8` | 紫 · 政体 / 外来制度 | `CultureInfoWindow.cs:139`、`:315` |
| `#D98C8C` | 粉红 · 不可用 / 原因说明 | `CultureInfoWindow.cs:226`、`:329` |
| `#FFCC00` | 亮金 · 角色名 | `CourtPanel.cs:176` |
| `#8FE7FF` | 天蓝 · 政体类型行 | `KingdomMilitaryWindow.cs:101` |
| `#FFB3A8` / `#A8CCFF` | 战斗攻方 / 守方 | `WarDisplay.cs:18` |
| `#C9E6A8` | 地形 / 温和正向 | `CorpsMapRenderer.cs:1283` |

**最完整的一套深色主题在 `CityPlanScreen.cs:52-88`**（全屏编辑器，最能代表它的"暗底"倾向）【确证】：

| 常量 | 值（Color）| 换算 hex |
|---|---|---|
| `Backdrop` | (0.06, 0.07, 0.07, 0.92) | `#0F1212` |
| `PanelColor` | (0.14, 0.15, 0.14, 0.97) | `#242624` |
| `FrameColor` | (0.78, 0.62, 0.26, 0.90) | `#C79E42` ← 金框 |
| `MapBack` | (0.04, 0.05, 0.04, 1) | `#0A0D0A` |
| `StatusBack` | (0.10, 0.11, 0.10, 0.97) | `#1A1C1A` |
| `TipBack` | (0.03, 0.03, 0.03, 0.90) | `#080808` |
| `DividerColor` | (0.78, 0.62, 0.26, 0.45) | `#C79E42` @45% |
| `TextColor` | (0.95, 0.93, 0.89, 1) | `#F2EDE3` |
| `DimText` | (0.56, 0.63, 0.66, 1) | `#8FA1A8` |
| `TitleColor` | (0.95, 0.84, 0.58, 1) | `#F2D694` |
| `HeadColor` | (0.55, 0.84, 0.56, 1) | `#8CD68F` |
| `CyanText` | (0.50, 0.85, 0.92, 1) | `#80D9EB` |
| `ToolColor` | (0.66, 0.20, 0.16, 1) | `#A83329` |
| `WorksColor` | (0.33, 0.43, 0.20, 1) | `#546E33` |
| `ActiveColor` | (0.86, 0.58, 0.22, 1) | `#DB9438` |
| `ViewColor` | (0.23, 0.35, 0.47, 1) | `#3B5978` |
| `OffColor` | (0.36, 0.31, 0.29, 1) | `#5C4F4A` |

其它零散底色：左栏 Tab 背景 `new Color(0.16f,0.14f,0.12f,0.9f)`（`MainTab.cs:753`）、图视图背景 `(0.09,0.10,0.13,0.55)`（`GraphView.cs:64`）、加载屏背板 `(0.05,0.055,0.07,0.97)` + 金框 `(0.64,0.5,0.2,1)` + 卡片 `(0.09,0.095,0.11,1)`（`WorldMapLoadingScreen.cs:107-124`）。

**取色规律总结**：主色金 `#F3C34A`（标题/强调）、辅色青 `#7FD8EA`（信息）、正文两级灰（`#F2EEE2` 亮 / `#C8C2B4` 次 / `#8FA0A8` 说明），语义色绿-金-红三档统一由 `WideKit.Grade()` 生成（见 3.4）。

### 1.3 字体：**书法字体只用于地图铭牌，窗口里不用**

这是本次调研最容易被误解、也最需要纠正的一点。

**(-) 窗口内的文字**

```csharp
// Scripts\UI\Components\SimpleText.cs:82
textComponent.font = LocalizedTextManager.current_font;   // ← 本体当前字体
```

所有窗口文字都走 `SimpleText`（`UIHelper` 的 `AddTextInto*Layout` 底层就是它），字体统一取自 **`LocalizedTextManager.current_font`**，即游戏本体当前字体，**不带任何自备字体**。【确证】
字号靠 `UseFixedFontSize(int, HorizontalWrapMode)` 逐处指定，全局字号档位是 **6 / 7 / 8 / 9 / 10 / 12**（见 §1.5）。

**(+) 书法字体：4 个目录、3 款字体，只服务于地图铭牌**

`Assets\Fonts\` 实际内容【确证】：

| 目录 | 文件 | 大小 | 角色 |
|---|---|---|---|
| `JFZSKSealScript\` | `JFZSKSealScript_V3.ttf` | 2,139,240 B | 敬峰中山王篆（篆书），3060 个 Unicode 映射 |
| `QuanZiKuShuoWen\` | `ShuoWen.glyphs` | 10,661,022 B | 全字库说文解字（小篆），6729 字，按**繁体编码** |
| `ZhiMangXing\` | `ZhiMangXing-Regular.ttf` | 4,063,532 B | 钟齐志莽行（行书），Google Fonts |
| `ZhiMangXing\` | `ZhiMangXing.glyphs` | 7,973,883 B | 同上烘出的字形包，7012 字 |
| `OpenCC\` | `STCharacters.txt` | 40,055 B | OpenCC 简繁对照表（Apache-2.0）|
| 各家 | `Homophones.txt` ×2 | 64,028 / 56,441 B | 同音换字表（缺字兜底）|

**关键实现：不是"加载字体渲染"，而是"把字形预烘成图集再拼"。**

```csharp
// Scripts\UI\Components\BakedGlyphFont.cs:10
// 预先画好的字形包(.glyphs，由 Tools/FontBake/bake_seal_glyphs.py 从字体文件生成)做成的 Unity 字体。
// :77-78
Font.material = new Material(shader ?? Canvas.GetDefaultCanvasMaterial().shader) { mainTexture = _atlas };
Font.characterInfo = Array.Empty<CharacterInfo>();      // 运行时按需填 CharacterInfo
```

烘焙参数：**128 号字、16 级灰阶、逐字画好**（`ZhiMangXing\README.md`：「用 `Tools/FontBake/bake_seal_glyphs.py` 把上面的字体按 128 号字逐字画好的字形包（128 号字、16 级灰阶…）：游戏里直接拼这些字形显示，**不靠 Unity 读字体文件**」；同文并指出原因「直接读字体文件在游戏里常常显示成空白」）。

三级回退链（`BundledTerritoryFonts.cs` 与 `TerritoryLabelRenderer.cs:503-620`）【确证】：
1. 本机装了同名字体 → `Font.CreateDynamicFontFromOSFont(name, 64)`（动态字体，任意缩放清晰）
2. 否则用 `.glyphs` 图集（`BakedGlyphFont.TryLoad`）
3. 缺字 → OpenCC 简繁互查（`STCharacters.txt` 反查）→ `Homophones.txt` 同音换字 → 最后回落到游戏字体

只被这些地方用【确证，`BundledTerritoryFonts` 全部 35 处引用】：`TerritoryLabelRenderer.cs`（地图领土/帝国铭牌）、`TerritoryFontWindow.cs`（字体选择窗，带预览）、`EmpireCraftNamePlateLibrary.cs:1539`（华夏文化铭牌）、`TerritoryFontSettings.cs`（设置持久化）。
选择存在**模组目录外**：`Mods/EmpireCraftTerritoryFont.txt`（`TerritoryFontSettings.cs:16`，模组更新不会清掉）。

> **给古典经济学的直接结论**：想要"书法味"，抄它 = 抄**地图铭牌**，不是抄面板。面板里塞篆书反而不可读（它自己也只在铭牌上用，并保留手动选项 + 缺字回落）。

### 1.4 尺寸体系（完整常量表，`UIHelper.cs:308-334 / 548-562`）【确证】

```csharp
public const float WidePanelWidth = 440f;                                        // :308
public const float RailWidth      = 128f;                                        // :330
public const float PageGap        = 4f;                                          // :331
public const float PageMainWidth  = WidePanelWidth - RailWidth - PageGap;   // 308 (:332)
public const float CardGap        = 4f;                                          // :333
public const float PageColumnWidth= (PageMainWidth - CardGap) / 2f;         // 152 (:334)
public const float WideWindowTopMargin = 12f;                                    // :548
public const float RailInset      = RailWidth + 10f;                             // :561
public const float RailRowHeight  = 11f;                                         // :562
private const float CardPadding   = 12f;                                         // WideKit.cs:46
private const float SettingControlWidth = 80f;                                   // WideKit.cs:341
```

窗口外壳尺寸：**480×380**，`MainTab.cs:97-174` 里 30+ 个窗口统一这一个尺寸【确证】；只有少数矮窗例外（`EmpireSettingWindow` 480×180、`SettlementWindow`/`FactoryWindow` 480×200）。

组件尺寸常量（散在 `WideKit.cs` / `UIHelper.cs`，按视觉作用归类）：

| 部件 | 高度 | 其它 |
|---|---|---|
| 卡片标题条 | 14 | 图标 11×11，标题字号 9 |
| 分节标题条 | 15 | 图标 11×11，标题字号 9，内嵌深色底 |
| 主指标 KPI 格 | — | 一排等宽平分页宽，间距 `CardGap` |
| 指标行 `AddMetricRow` | 22 | 深色内嵌底，格内等宽 |
| 键值行 `AddValueRow` | 13 | 左标签占 42% 宽 |
| 对比行 `AddVersusRow` | 13 | 中间标签 52 宽 |
| 进度条行 `AddBarRow` | 13 | 条 90×5，名称列 56 宽 |
| 设置行 `BeginSettingRow` | ≥18 | `max(18, 12 + 说明高 + 5)`，控件区 80 宽 |
| 开关 pill | 14 | 宽 46，色点 5×5 |
| 步进器 `-`/`+` 按钮 | 14 | 宽 13；输入框 30×16 |
| 人物行 `AddPersonRow` | 32 | 头像 36 宽 |
| 色条 `AddColorStrip` | 3 | — |
| 翻页行 `AddPager` | 16 | 按钮 18×14，页码区 70 宽 |
| 柱状图 `AddColumnChart` | 34（默认）| — |

### 1.5 字号与排版

- 全局字号档位：**6 / 7 / 8 / 9 / 10 / 12**。约定：标题 9~10、正文 7、说明/单位 6、大数 12、KPI 值更大（`UseFixedFontSize`）。【确证，`WideKit.cs` 全文】
- 自适应文字：`SimpleText` 预制体本身 `resizeTextForBestFit = true`，`min 1 / max 18`（`SimpleText.cs:77-79`）；要固定字号时显式调 `UseFixedFontSize` 关掉 best-fit（`:33-34`）。
- 宽度估算（纯函数，**可直接搬到古典经济学**）：

```csharp
// UIHelper.cs:392-399  汉字约一个字号宽，其余字符约 0.6 个字号（先剥掉富文本标签）
public static float EstimateTextWidth(string text, int fontSize)
{
    string plain = Regex.Replace(text, "<[^>]+>", "");
    float width = 0f;
    foreach (char c in plain) width += c >= 0x2E80 ? fontSize : fontSize * 0.6f;
    return width;
}
```

- 长文本策略：**超长不换行，悬停横向跑马**（`HoverMarqueeText.Attach(text)`，几乎每个文本部件都挂）；只有成段文字才用 `AddParagraph`（按字数估行数定高 + 自动折行，`WideKit.cs:472-482`）。

### 1.6 圆角 / 描边 / 阴影

| 项 | 结论 | 依据 |
|---|---|---|
| 圆角 | **没有**。全部像素 9-slice 框，角饰来自本体像素图 | 全 `UI\` grep 无 `radius`；所有底板 `Image.Type.Sliced` |
| 投影 | **没有**。面板/卡片不加 Shadow | grep `Shadow` 在 `Scripts\UI` 无命中 |
| 描边 | 只有**文字描边**（在亮背景上保可读性）| `CityPlanScreen.cs:515` `outline.effectColor = new Color(0f,0f,0f,0.5f)` |
| 层级表现 | 靠三件事：① 9-slice 像素外框 ② `windowInnerSliced` 深色内嵌条 ③ 隔行垫深色底 `index % 2 == 0` | `UIHelper.cs:1861-1884`、`WideKit.cs:353` 等 |
| 分隔线 | 是**细色块**不是 Line | `DividerColor` (0.78,0.62,0.26,0.45)，`CityPlanScreen.cs:61` |
| 强调方式 | 用**颜色 + 字号**，不用阴影/发光 | `Grade()` 三档取色、选中项换 `Gold` |

### 1.7 图标风格

- **统一 28×28 px**【确证，逐目录测 PNG IHDR】：`icons/`(28 个)、`icons/godpowers/`(57)、`icons/empirelist/`(9)、`icons/emperor/`(4) 尺寸集合都恰好是 `{28x28}`。
- 例外：`iconSimplifyNamePlate.png` **38×38**；`buttons/DefaultToggle1{On,Off}` **32×32**；`buttons/DefaultToggle0{On,Off}` **8×8**；`buttons/{Arabic,Colonial,Company,Feudalism,LvLing,Republic,Transmigrant,ZhouFeudalism}{On,Off}.png` **64×64**。
- 旗帜/勋章 `flags/*.png` 70 个，统一 **120×120**（`badge_culture_*`、`badge_aosong_*`）。
- 名牌 `nameplates/nameplate_empire.png` **80×24**、`nameplate_province.png` **80×24**、`nameplate_kingdomTitle.png` **32×32**。
- 横幅 `banners/*` **54×54** / 旗 **54×36**。
- 城图掩码 `citymap/*` 全 **3×3**（1-bit 形状掩码，不是图形素材）。
- **采样策略是有意为之的**：`HiResIconFilter.cs:11-33` 只对 `ui/icons/plots`、`ui/icons/cultures`、`ui/icons/actor_traits` 三个目录的 Sprite 在运行时**改成平滑（Bilinear）**，其余保持 point/像素感。【确证，注释："`SpriteTextureLoader` 会缓存 `Sprite`，所以改一次之后各处用到的都是平滑版本"】
- 布局里图标的显示尺寸比源图小得多：`AddLayoutIcon(..., 11f)`、`AddLayoutIcon(..., 10f)`、`AddLayoutIcon(..., 9f)` ⇒ 28×28 源图缩到 9~11 px 用，等于 2.5~3 倍超采样，所以清晰。

---

## 2. 布局范式

### 2.1 结论：**横屏双栏「卷册」式 + 顶部页签，两层并存**

不是纯 tabs，不是纯左导航，是**外层页签 + 内层左栏导航 + 右栏卡片页**。

```
┌─ ScrollWindow 壳（本体，480×380）────────────────────────────┐
│ [页签 Tab1][Tab2][Tab3]…（SimpleWindowTab，14 个）           │
├──────────┬──────────────────────────────────────────────────┤
│ 左栏 Rail│ 右栏 Page                                       │
│ 128 宽   │ 308 宽（PageMainWidth）                          │
│ 固定不   │ 随内容滚动                                       │
│ 随滚动   │ ┌ 页头 AddPageHeader ──────────────────┐         │
│          │ ├ KPI 排 AddKpiRow（等宽主指标格）─────┤         │
│ 档案卡   │ ├ 单栏卡片 BeginCard                  │         │
│ 菜单卡   │ │  或 双栏 BeginColumns + BeginColumnCard       │
│ 选项行   │ ├ 卡片网格 AddCardGrid(…, 2|3, draw)  │         │
│ 链接行   │ └ 空状态 AddEmptyCard ────────────────┘         │
└──────────┴──────────────────────────────────────────────────┘
```

**【确证】依据**：`WideScrollWindow.cs:14` 类注释——
> 「「卷册」宽窗口基类(480×380)：左栏固定不随滚动，右栏滚动。」
> 「`DrawRail(AutoVertLayoutGroup rail)` / `DrawPage(AutoVertLayoutGroup page)` … 注册：`MyWindow.CreateAndInit(nameof(MyWindow), new Vector2(480f, 380f))`」

`UIHelper.cs:326-334` 的注释进一步明确了意图：
> 「宽窗口设计语言「卷册」：横屏应用式布局。骨架：左栏(RailWidth)常驻的档案/导航，右栏(PageMainWidth)是当前页内容；右栏内容横向铺开(两栏/三栏/网格)，**尽量一屏看完，不再像窄窗口那样从上往下堆清单**。卡片是唯一容器：像素框 + 标题条(图标·金色标题·右侧状态值) + 细分隔线 + 内容；主指标格(AddKpiTile)大字号压阵。」

### 2.2 外壳：NML 的 ScrollWindow 系

`AbstractWideWindow<T>` → `WideScrollWindow<T>`（`WideScrollWindow.cs`，141 行），`AbstractWideWindow` 被 **21 个窗口类**继承【确证，`Scripts\UI` 内 `AbstractWideWindow` 命中文件清单】。

生命周期很干净，子类只实现 4 个钩子：

| 钩子 | 何时调用 | 用途 |
|---|---|---|
| `OnInit()` | `Init()` 内，壳搭好后 | 子类额外的初始化（输入框等）|
| `OnOpen()` | 打开窗口、画之前 | 读选中对象、重置筛选 |
| `Prepare()` | 每次重画前 | 左右两栏共用数据取一遍 |
| `DrawRail(rail)` / `DrawPage(page)` | 每次 `Refresh()` | 纯绘制，无副作用 |

`Refresh(resetScroll)` = 清空左右两栏 → `Prepare()` → `DrawRail()` → `DrawPage()` → 下一帧强制排版 3 遍再定滚动位置（`Settle()`，`WideScrollWindow.cs:130-140`，因为自动高的卡片要晚一帧才撑开）。

### 2.3 左栏（Rail）的四个件

| 方法 | 视觉 | 依据 |
|---|---|---|
| `AddRailTitle(title, subtitle)` | 首卡，**金字 10 号 + 灰字 6 号副标题**，框 `FactionFrame_dominate` | `WideKit.cs:58-65` |
| `BeginRailMenu(heading)` | 菜单卡，可带**青色 7 号小标题** | `WideKit.cs:68-73` |
| `AddRailOption(icon, label, count, selected, action, index)` | 一行：图标 10 + 名称 + 右侧计数；**选中项金字 + 深色底**；隔行垫底（`selected \|\| index%2==0`）；整行可点 | `WideKit.cs:76-94` |
| `AddRailLink` / `AddRailButton` | 跳转链接 / 底部按钮 | `WideKit.cs:98`、`:146` |

### 2.4 右栏（Page）的件

| 方法 | 视觉 | 依据 |
|---|---|---|
| `AddPageHeader(width, title, sub)` | 页头 | `UIHelper` |
| `AddKpiRow(width, (label, value, hex)…)` | **一排主指标格**，等宽平分页宽，上小灰标签、下大亮数值 | `WideKit.cs:160-168` |
| `BeginCard` / `BeginColumnCard` | 卡片：9-slice 框 + 标题条 + 内容，内边距 12 | `UIHelper.cs:367-389` |
| `AddCardGrid(width, items, columns, drawCard)` | **卡片网格**，每行 n 张等宽，回调里自己 `BeginColumnCard` | `WideKit.cs:171-182` |
| `AddEmptyCard(width, title, hint)` | 空状态卡 | `WideKit.cs:185-193` |
| `AddTableRow(...)` | **真表格行**（可给每列定宽、可给表头）| `WideKit.cs:652` |

### 2.5 典型页面结构（从计划文档反推）

`Docs\plan-diplomacy-window.md`（68 行，外交窗方案）把它的页面范式写得很清楚【确证】：

- **入口**：国家窗口加「外交」按钮 + 帝国页加「外交」权能（点地图上任一国打开，默认选中它）
- **左栏**：国家列表，可按天下 / 帝国 / 市场筛选，按名字搜索，当前国置顶 → 对应 `AddRailMenu` + `AddRailOption` + `AddSearchInput`
- **右栏分页**（5 页）：
  1. **总览**：主指标（关系最好、最坏、在打的仗、盟友数）+ 关系表（每国态度「数值与档位」+ 关系类型标签）+ 点行进双边页
  2. **双边**：好感构成（每项数值 + 一句话说明）/ 现行条约（生效时间 + 剩余年限）/ 往来大事年表 / 力量对比
  3. **操作**：按钮阵，**每个按钮旁注明现在能不能做、为什么不能**
  4. **市场**：共同市场、物资产量需求价格缺口、关税同盟
  5. **体系图**：宗主—附庸—陪臣—殖民地—朝贡国的树
- 文档第 9 行原话：「照「卷册」设计语言做宽窗(左栏列表、右栏卡片、主指标组件)，**不拿窄窗拉宽**。」

`EmpireWindow` 就是最强的样板：**14 个页签**【确证，`EmpireWindow.cs:88-167`】——货币 / 天下分封 `SplitAllUnderHeaven` / 附庸 `TabDependencies` / 教廷 `TabPapacy` / 膳食 `TabDiet` / 门第 `TabGentry` / 历代皇帝 `TabDynasty` / 官僚 `TabBureau` / 设置 `TabSetting` / 外交 / 军事 `TabMilitary` / 宪法 `TabConstitution` / 制度 `TabInstitutions` / 知识。

**页签与左栏的关系**：页签切"大板块"，左栏在板块内切"对象/筛选"，右栏画内容。`EmpireBeaurauWindow` 是拆得最细的例子（`partial` 拆成 `.Banner` / `.Council` / `.Legislature` / `.Senate` / `.TribalCouncil` / `.Transmigrant` 六个文件，主文件 47 KB）。

### 2.6 图表体系（自成一套）

| 类 | 图形 | 依据 |
|---|---|---|
| `AddColumnChart` | 细柱状走势，可加等第分界淡横线 | `WideKit.cs:555` |
| `FactionPieChart` | 派系占比环形/饼，带 1.5px 深色描边分隔 | `FactionPieChart.cs:61` |
| `HemicycleChart` | 议会**半圆**席位图 | `HemicycleChart.cs` |
| `TreasuryChart` / `LegislatureCharts` | 国库 / 立法机构图 | 同名文件 |
| `InstitutionGraphView` / `TechGraphView` / `SpecificClanGraphView` / `GraphView` | **节点树图**（制度树、科技树、家族树），带连接线、状态色、进度条 | 同名文件，27 KB / 16 KB / 11 KB |
| `CorpsMapRenderer` / `EmperorMarkerRenderer` | 地图上的军团/皇帝标记（棋子 + 王冠）| 同名文件 |

---

## 3. 交互范式

### 3.1 按钮

| 类型 | 实现 | 尺寸 |
|---|---|---|
| 图标按钮 | `SimpleButton`（NML 预制件）/ `PowerButtonCreator.CreateGodPowerButton` | 默认 32×32 |
| 文字按钮 | `AddButtonIntoHoriLayout(id, label, action, size)` | 高 14~18，宽按字数 |
| 开关按钮 | `AdvancedButton`（自建，`Setup(..., isToggle: true)`）| 图标切换 |
| 危险按钮 | `ui/special/special_buttonRed` 底 | — |

`AdvancedButton` 的开关实现是**图标 On/Off 双图切换**，不是颜色变化：

```csharp
// AdvancedButton.cs:67-91
buttonName = customIcon ? buttonID : "DefaultToggle" + iconType;
if (isToggle) { Icon.sprite = SpriteTextureLoader.getSprite($"ui/buttons/{buttonName}Off"); }
public void SetStatus(bool val) {
    Icon.sprite = toggleStatus
        ? SpriteTextureLoader.getSprite($"ui/buttons/{buttonName}On")
        : SpriteTextureLoader.getSprite($"ui/buttons/{buttonName}Off");
}
```

⇒ 所以 `GameResources\ui\buttons\DefaultToggle0{On,Off}.png`(8×8) 与 `DefaultToggle1*`(32×32) 是**给这套开关用的成对图**；`ArabicOn/Off` 等 8 组 64×64 是政体选择器的成对图。【确证，文件名与代码路径拼接 `ui/buttons/{name}On|Off` 完全对上】

### 3.2 滑条：**没有**

全 `Scripts\UI` grep `Slider` 只命中两行，且都是**注释/判断"原版组件是不是 Slider"**，不是自己用滑条：

```csharp
// UIHelper.cs:1899-1901
// 原版 TipButton 只在同物体上有 Button 或 Slider 时才挂悬停事件(见 TipButton.Start)，
// 纯文字没有 Button，悬停就什么都不显示：补一个不带视觉过渡的 Button…
if (target.GetComponent<Button>() == null && target.GetComponent<Slider>() == null)
```

数值调整一律用**步进器**（见下），不用拖动条。【确证】

### 3.3 开关 / 数值输入的确切形态

**开关行** `AddToggleRow`（`WideKit.cs:296-308`）：
```
[名称 (可带橙色徽标)          ]  ┌ pill 46×14 ┐
[灰色说明 6号字，可折行       ]  │● 开启      │   ← 深色内嵌底 + 5×5 色点 + 状态字
整行可点（不只是 pill 可点）
```

**数值行** `AddStepperRow`（`WideKit.cs:311-339`）：
```
[名称]                          [ - ] ┌ 30×16 ┐ [ + ] 单位
[灰色说明]                             │  100  │      （灰 6 号字）
                                        └───────┘
输入框：InputField.ContentType.IntegerNumber，characterLimit = 6，
        关掉右侧笔形图标，文字居中，字号 6~9 best-fit
提交时机：回车或离开焦点（commit 回调）
```

### 3.4 数值显示方式

| 形态 | 方法 | 说明 |
|---|---|---|
| **主指标格** | `AddKpiRow` → `UIHelper.AddKpiTile` | 一排等宽，上小灰标签、下大亮数值。**这是它"压阵"的手段** |
| 卡片内指标 | `AddMetricRow`（22 高深色底，等宽格）| `WideKit.cs:245-256` |
| 键值行 | `AddValueRow`（左灰标签 42%、右彩色数值右对齐、隔行垫底）| `WideKit.cs:485-502` |
| 对比行 | `AddVersusRow`（左值右对齐 / 中灰标签 / 右值左对齐）| `WideKit.cs:505-521` |
| **进度条** | `AddBarRow`：名(56 宽) + **双色条 90×5** + 右说明 | `WideKit.cs:524-552`。是条形，**不是百分比圆环** |
| 档位取色 | `Grade(value, good, fair, higherIsBetter)` | 见下 |
| 柱状走势 | `AddColumnChart(values, max, hex, height, guides)` | `WideKit.cs:555` |

档位规则（`WideKit.cs:51-53`）——**全模组统一的"好坏"语义**，值得直接搬：
```csharp
// 数值好坏取色：不低于 good 绿，不低于 fair 金，否则红(反过来"越低越好"的传 higherIsBetter: false)
public static string Grade(float value, float good, float fair, bool higherIsBetter = true) => higherIsBetter
    ? value >= good ? Green : value >= fair ? Gold : Red
    : value <= good ? Green : value <= fair ? Gold : Red;
```

- **没有星标评分**：grep 无 star/星级图标用于打分（金币/正统/权威都是数字 + 颜色档位）。
- 千分位等格式化统一走 `MoneyDisplay.Format(...)` / `FormatCompact`。【确证，调用点 `EmpireWindow.cs:1002` 等】

### 3.5 确认与回执

这是它交互设计里最值得学的一块，**完全不用模态确认框**：

| 场景 | 做法 | 依据 |
|---|---|---|
| 操作不可用 | **先禁用 + 把原因写在旁边**，理由由业务判定直接给出（`WarGate.Forbidden`、`FeudalVassalService.CanBind`、`ColonySystem.Bound`）| `plan-diplomacy-window.md:30`：「每个按钮旁注明现在能不能做、为什么不能」|
| 操作结果回执 | 一条状态行 + 超时消失（`_message` + `Time.unscaledTime`，`CityPlanScreen.cs:1348`），不弹窗 | 同上 |
| 需要重启才生效 | 橙色小徽标常驻在那一行行尾（`AddToggleRow(..., badge: "重启生效")`）| `WideKit.cs:296-308`（badge 用 `Orange`）|
| 悬浮说明 | `AttachTextTooltip`（`UIHelper.cs:1888-1916`）：把标题/正文注册进当前语言表再挂 `TipButton`；纯文字没有 Button/Slider 时**补一个无视觉过渡的 Button** 才能触发原版 tooltip | 注释就在代码里 |
| 长文本 | 悬停横向跑马（`HoverMarqueeText`）| 全 `WideKit` |
| 分页 | `AddPager`：`< 第 2 / 5 页 >`，只有一页不画 | `WideKit.cs:460-469` |
| 筛选 | `AddChip`：片状，选中金 / 未选灰 | `WideKit.cs:449-457` |

### 3.6 返回态快照（一个容易忽略但体验价值很高的细节）

`WindowBackState.cs`（115 行）解决的问题写在第 18-24 行注释里：
> 「用户 2026-10-27："很多窗口我希望回退后还在之前的界面，而不是直接跳回默认的首页"。原版的返回(`WindowHistory.clickBack`)是把上一个窗口重新打开，模组的窗口一打开就重置到首页、顶部…」

实现：窗口进历史时记下模组自己的选中对象（帝国 / 帝国法理 / 王国法理）；打开下一个窗口前记下当前窗口的 `IBackRestorable.CaptureBackState()`（反射抓**全部实例字段** + 滚动位置，见 `WideScrollWindow.cs:27-55`）；返回时还原且**不走 `OnOpen()`**。没实现 `IBackRestorable` 的窗口，退化为只记页签名（`snapshot.tab`）然后下一帧切回去。

---

## 4. 可搬迁清单

### 4.0 先决判断：**视觉能抄、结构能抄、容器不能抄**

| 项 | 帝盒 | 古典经济学 | 后果 |
|---|---|---|---|
| 窗口容器 | NML `ScrollWindow` 系（`AbstractWideWindow<T>`）| **明确禁止**：`docs\ui-style-guide.md:21-28`「本体窗口一个都不能用 —— 只能"借皮"」| 帝盒的壳必须换成 `FloatingWindow` |
| 暂停 | 开窗即暂停 | 要求不暂停 | 见下 |

**根因【确证】**：`MapBox.cs:1692`
```csharp
_is_paused = Config.paused || ScrollWindow.isWindowActive() || RewardedAds.isShowing();
```
`MapBox.cs` 另有 `:400 / :410 / :1788 / :2119` 四处也依赖 `ScrollWindow.isWindowActive()`。

⇒ 帝盒的全部宽窗（30+ 个）**开窗就暂停游戏**，这正是古典经济学 `ui-style-guide.md` 定下"不能用本体窗口"的原因。**所以「照抄帝盒的结构」在古典经济学里有一个硬拦截：能把 `WideKit` 的部件配方搬过来，但 `WideScrollWindow<T>` 那层壳只能换成 `FloatingWindow`。**

### 4.1 字体

| 目标 | 结论 | 依据 |
|---|---|---|
| 面板文字 | **不需要搬**。帝盒本身就用 `LocalizedTextManager.current_font` | `SimpleText.cs:82`；古典经济学已在用（`docs\重构总纲_v3.0.md:130`「字体直接复用 `LocalizedTextManager.current_font`（现已使用）」）|
| 书法铭牌（若要）| 文件**可直接再分发**，但要自己重烘，且实现约 150 行 | 见下表 |

授权逐项核对【确证，逐个读了 LICENSE / OFL.txt / README.md】：

| 素材 | 许可 | 能否再分发 | 硬性条件 |
|---|---|---|---|
| `JFZSKSealScript_V3.ttf` | **SIL OFL 1.1**（`OFL.txt` 抬头：`Copyright (c) <2025>, <Jingfeng Liu> … with Reserved Font Name <JFZSKSealScript>`）| ✅ 可商用、可嵌入、可再分发 | 保留 OFL.txt 与版权声明；**不得把 Reserved Font Name 用作改版字体名**；字体本身不得单独售卖 |
| `ZhiMangXing-Regular.ttf` | **SIL OFL 1.1**（`Copyright 2018 The Zhi Mang Xing Project Authors`）| ✅ 同上 | 同上 |
| 全字库说文解字（`.glyphs` 的来源字体）| **政府资料开放授权条款 1.0**（Open Government Data License，台湾国发会）| ✅ 可商用、可再分发 | **必须注明出处**（`QuanZiKuShuoWen\README.md` 明写）。**注意：不是 OFL** |
| `OpenCC\STCharacters.txt` | **Apache-2.0** | ✅ | 保留声明 |
| 模组整体 `LICENSE` | **MIT**，`Copyright (c) 2023 WorldBoxOpenMods` | ✅ | 保留版权与许可声明 |

**两个必须标出的风险点：**

1. **`.glyphs` 是派生二进制，不要直接复制。** `ShuoWen.glyphs`(10.6 MB) 与 `ZhiMangXing.glyphs`(7.97 MB) 是帝盒用脚本从原字体逐字烘出来的派生作品。OFL/OGDL 允许你做自己的派生，但**把别人的派生文件搬进本仓库**属于复制他人成果（虽仍在其许可范围内，但需连带声明，且版本会漂移）。**合规做法：拿原字体自己烘。** 问题在于——**烘焙脚本 `Tools/FontBake/bake_seal_glyphs.py` 不在安装目录里**（README 提到但目录不存在），所以要么去 GitHub 拿，要么自己写（格式需要反解 `BakedGlyphFont.cs`）。
2. **这两款字体的成品是"图集"不是"字体"。** `BakedGlyphFont.cs`(约 150 行) 把 `.glyphs` 拆成 atlas 再伪造一个 `UnityEngine.Font`（`Font.material.mainTexture = _atlas`、`Font.characterInfo` 运行时填）。**不存在"引用一下就能用"的路径。** 若只是做 UI 装饰字（标题/国号），更划算的是直接 `Font.CreateDynamicFontFromOSFont` + 自带 ttf（`TerritoryLabelRenderer.cs:365-372` 就这么做的，Unity 版直接支持），代价是需要用户本机装字体。

> **建议（给古典经济学）**：面板一个字也不用改；只在地图国号/铭牌上考虑书法，并且**优先走 ttf + 动态字体**这条腿，不要一上来就抄 10 MB 字形包。

### 4.2 面板素材

| 项 | 结论 | 说明 |
|---|---|---|
| 9-slice 外框 | **零成本可抄** | 帝盒用的全是本体精灵，古典经济学本来就在从 `Resources/windows/kingdom` 抽皮（`VanillaSkin`）。"像帝盒"= 换抽皮目标（`FactionFrame` 系）+ 换 border 数值 |
| border 数值 | ⚠️ **不能照搬，必须换算** | 帝盒用 `Sprite.Create(..., new Vector4(11,11,24,24))` 且**没设 pixelsPerUnitMultiplier**——因为它跑在本体 Canvas 上，PPU 一致（本体 sprite `pixelsPerUnit = 1`，本体 Canvas `referencePixelsPerUnit` 也是 1）。古典经济学自建 Canvas 是 100，必须靠 `FloatingWindow.DefaultBorderMultiplier = 20f` 补偿（`ui-style-guide.md:69-84`）。**直接抄 (11,11,24,24) + 忘了 multiplier，边框会糊成色块。** |
| 深色内嵌条 | ✅ **可抄，且用法完全一致** | 帝盒**只**把 `ui/special/windowInnerSliced` 当 14~15 高**行内底条**（`SimpleText` 自带底），从不当窗口框。古典经济学 `ui-style-guide.md:63 / :181` 的禁忌 2 正是「用 windowInnerSliced 当窗口框 → 窗口变扁平色块」。两边用法一致 ⇒ 放心抄 |
| 图标 | ⚠️ **只抄规格，别抄文件** | 见下 |
| 自绘面板 | ❌ **相冲，必须二选一** | 古典经济学现有 `GameResources\ui\panels\`：`panel_9slice.png`(641 B)、`button_9slice.png`(394 B)、`paper_9slice.png`(26,680 B)、`paper_button_9slice.png`(2,981 B)、`tab_on/off.png`、`icon_badge.png`（`C-UI与Services.md:138` 称"UIArt 自绘石板金边"）。帝盒风格**无纸纹、无石板、无自绘框** ⇒ 两套不能并存 |

**图标为什么"只抄规格别抄文件"**：帝盒图标是 28×28 自绘 PNG（`godpowers` 57 个、`plots` 52 个、`actor_traits` 150 个…），模组 `LICENSE` 是 MIT——但 MIT 声明的版权方写的是 `WorldBoxOpenMods 2023`（NML 模板抬头），**未必覆盖图标作者**。保守做法：只抄**规格**（28×28、`ui/icons/<分类>/<名字>.png` 命名、On/Off 成对、点/平滑分治），文件自己画或用本体 `ui/icons/*` 同名复用。
古典经济学现有图标只有 8 个（`GameResources\ui\Icons\iconEraCollapse|iconEraFlourish|iconEraGolden|iconEraRevival|iconIncite|iconSuppress` + `panels\icon_badge.png`）。经济面板需要的（金币/粮/矿/税/贸易/阶层/周期）**都得补**。

### 4.3 控件实现方式

| 层 | 帝盒 | 古典经济学 | 能否搬 |
|---|---|---|---|
| Canvas | **不自建**，全部搭在 NML 布局组上 | 自建 Canvas + ScrollRect + 对象池（`ui-style-guide.md:94-127`）| ❌ 不能搬 |
| 布局组 | `NeoModLoader.General.UI.Window.Layout` 的 `AutoVertLayoutGroup` / `AutoHoriLayoutGroup` | 原生 `VerticalLayoutGroup` 等 | ❌ 不能搬 |
| 部件配方 | `WideKit`(681 行, 28 个 `Add*/Begin*`) + `UIHelper`(2039 行) | `UIComponents` / `UIHelpers` / `UIStyles` / `UIArt` | ✅ **配方全可搬** |
| 纯函数 | `EstimateTextWidth`、`Grade`、`Hex(Color)` | — | ✅ 直接复制 |

NML 布局组有一个**必须知道的坑**，抄配方时会踩【确证，`WideKit.cs:207` 原注释】：
> 「NML 的布局组不接管子物体尺寸，现建的物体必须自己设 `sizeDelta`（默认 100×100 会撑满卡片）」

**可搬的"配方"清单**（都是数值/规则，与容器无关）：

- 行高表（§1.4 整张表）
- 字号档位 6/7/8/9/10/12 与用途映射
- 布局组参数：卡片 `spacing = 1`、`padding = (6,6,5,6)`；行 `spacing = 2~4`、`padding = (3,3,0~2,0)`
- 隔行垫底：`if (index % 2 == 0) AddInsetBackground(row, size)`
- 左栏选项：`selected || index % 2 == 0` 都垫底
- 色条 3 高、进度条 90×5、pill 46×14、色点 5×5、步进按钮 13×14、页码按钮 18×14
- 选中态 = 金字 + 深色底（不是加粗、不是描边）
- 超长文本 = 悬停跑马（不换行），成段才折行
- `Grade()` 三档、`EstimateTextWidth()` 估宽
- 三张框的**语义**：默认 / "当前"态（`_dominate`）/ 特殊卡（`regimeFrame`）

**代码复制的法律面【确证】**：帝盒 `LICENSE` 是标准 **MIT**（`Copyright (c) 2023 WorldBoxOpenMods`）⇒ 复制/改写其**作者自己写的**代码合法，只需保留版权声明。**但 MIT 不覆盖游戏本体反编译代码**（`E:\code\new\工程\共用游戏源码\ilspy\decomp` 是 IlSpy 产物，无许可），也不覆盖游戏本体素材的再分发。

---

## 5. 类名与资源路径清单（"照抄结构"的入口）

任务书让用 `strings` 从 DLL 挖。**不适用——没有 DLL。** 直接列源码结构，信息量大得多。

### 5.1 UI 层结构【确证】

```
Scripts\UI\                       121 个 cs
├─ MainTab.cs                     标签页注册（1000+ 行，所有窗口 CreateAndInit 与权能按钮都在这）
├─ EmpireCraftStatsRow.cs
├─ FixFunctions.cs
├─ Components\                    约 60 个：部件、预制体、图表、地图渲染
└─ Windows\                       约 55 个：每窗口一文件（大的用 partial 拆）
```

### 5.2 "照抄结构"要读的 8 个文件

| 文件 | 行数/大小 | 为什么重要 |
|---|---|---|
| `UI\Components\UIHelper.cs` | **2039 行 / 115 KB** | 尺寸常量、9-slice、卡片/标题/页头/KPI/进度条/内嵌底/tooltip **全部原语** |
| `UI\Components\WideKit.cs` | **681 行 / 41 KB** | **28 个部件方法 = 它的设计系统 API**；开头 20 行注释就是使用范例 |
| `UI\Components\WideScrollWindow.cs` | 141 行 | 壳：左栏+右栏、Refresh/Prepare/Draw 生命周期、返回态 |
| `UI\Components\WindowBackState.cs` | 115 行 | 返回态快照（§3.6）|
| `UI\Components\AdvancedButton.cs` | 176 行 | 按钮/开关 On-Off 双图机制（§3.1）|
| `UI\Components\SimpleText.cs` | 86 行 | 所有文字的底：内嵌底 + 本体字体 + best-fit |
| `UI\Windows\EmpireWindow.cs` | **114 KB** + 5 个 partial | 最全的页面样板（14 页签）|
| `UI\Windows\EmpireBeaurauWindow.cs` | **47 KB** + 6 个 partial | 拆得最细的大型页样板 |

其余值得看的：`HoverMarqueeText`(5.4 KB)、`HoverVerticalScrollText`(5.1 KB)、`HiResIconFilter`(图标平滑分治)、`UpdateBadge`/`WarBadge`(徽标)、`MarketCard`/`GoodsCard`(经济卡片的现成样板！)、`FactionPieChart`/`HemicycleChart`/`TreasuryChart`/`LegislatureCharts`/`InstitutionGraphView`/`TechGraphView`/`GraphView`(图表)、`TerritoryLabelRenderer`(**113 KB**，铭牌渲染)、`MapLabelOverlay`/`CorpsMapRenderer`/`EmperorMarkerRenderer`/`WildernessOverlay`/`ZoneFlipOverlay`(地图绘制)。

### 5.3 本体资源路径（`Resources.Load`，全部经 `SpriteTextureLoader.getSprite`）【确证：路径字符串见代码】

| 路径 | 用途 | 代码位置 |
|---|---|---|
| `ui/FactionFrame` | 默认卡片框 | `UIHelper.cs:408`（`$"ui/{frame}"`）|
| `ui/FactionFrame_dominate` | "当前"态框 | `WideKit.cs:59` |
| `ui/regimeFrame` | 政体卡框 | `UIHelper.cs:1130` |
| `ui/special/windowInnerSliced` | 行内深色底条 | `SimpleText.cs:27`、`:66` |
| `ui/special/special_buttonRed` | 危险按钮底 | `AdvancedButton.cs:148` |
| `ui/KeyValueFieldStats` | `Resources.Load<KeyValueField>` 预制件 | `EmpireCraftStatsRow.cs:33` |
| `ui/PrefabBannerKingdom` | 王国横幅预制件 | `EmpireHistoryWindow.cs:407` |
| `ui/AvatarLoaderFramed` | 带框头像 | `UIHelper.cs:216` |
| `ui/buttons/DefaultToggle{0,1}{On,Off}` | 开关成对图 | `AdvancedButton.cs:71`、`:86-88` |
| `ui/realNumToggle`、`ui/iconHistory`、`ui/changeOfficer`、`ui/setOfficer`、`ui/iconDeleteFaction`、`ui/iconRemove`、`ui/toggle_open|close` | 小控件 | `MainTab.cs:599`、`EmpireCoreWindow.cs:278`、`EmpireBeaurauWindow.cs:698`、`EmpireBeaurauWindow.cs:881`、`AddFactionWindow.cs:235`、`CityNameHistoryWindow.cs:196`、`EmpireSettingWindow.cs:209` |
| `TabMilitary` / `TabInstitutions` / `TabBureau` / `TabPapacy` / `TabSetting` / `TabDiet` / `TabGentry` / `TabDynasty` / `TabDependencies` / `TabColor` / `TabColor` / `TabInstitutions` | **页签图标**（无 `ui/` 前缀，直接 `Resources.Load`）| `EmpireWindow.cs:88-167` |
| `civ/icons/LvLing/minimap_emperor_{normal,angry,surprised,happy,sad}` | 皇帝小头像表情 | `SpriteGetHelper.cs:24-28` |

### 5.4 自备资源路径（`GameResources\` 下，全部 28×28 或成对图）【确证】

```
ui/icons/*.png                                    28 个，28×28（含 iconSimplifyNamePlate 38×38）
ui/icons/godpowers/*.png                          57 个，28×28   ← 神力按钮图标
ui/icons/plots/*.png                              52 个          ← 阴谋图标 plot_*
ui/icons/actor_traits/*.png                      150 个          ← 理念/特质图标 ideology_*
ui/icons/cultures/*.png                           22 个          ← 文化图标 China/Huaxia/Roma/…
ui/icons/corps/*.png                              26 个          ← 军团棋子 chess_*/arm_*/ship_*/troopship_*
ui/icons/citydev/*.png                             6 个          ← barracks/factory/house/market/port/temple
ui/icons/resources/*.png                           8 个          ← iconRes_coal/copper/oil/…
ui/icons/empirelist/*.png                          9 个          ← filter_*/head_*/stat_*
ui/icons/emperor/*.png                             4 个          ← marker/marker_pope/marker_roma/marker_field
ui/icons/factories/*.png                          14 个
ui/icons/items/*.png                               2 个          ← icon_imperial_seal*
ui/buttons/*.png                                  20 个          ← 8 组 64×64 政体 On/Off + DefaultToggle0/1
ui/banners/*.png                                   4 个          ← 54×54 / 54×36
ui/nameplates/*.png                                3 个          ← 80×24 / 32×32
ui/flags/*.png                                    70 个，120×120 ← 文化/国徽 badge_*
ui/citymap/*.png                                  77 个，3×3     ← 城图形状掩码
ui/new_world_templates_icons/*.png                 1 个
```

**路径规律**：分类目录 + 不带扩展名的路径调用（`SpriteTextureLoader.getSprite("ui/icons/iconMoney")`，部分地方写 `.png` 也работает 因为本体 loader 宽松）。命名习惯：`icon<类别>` 驼峰、`plot_<动作>` 下划线、`ideology_<理念>` 下划线、`{政体}{On|Off}` 驼峰。

---

## 6. 与古典经济学现状的差距对照

| 维度 | 帝盒 | 古典经济学（现状） | 差距性质 |
|---|---|---|---|
| 面板底/框 | 0 自绘，全借本体 9-slice | 自绘 `panel_9slice`/`paper_9slice`/`button_9slice`（`C-UI与Services.md:138`）+ 同时有 VanillaSkin | **路线冲突**，需二选一 |
| 配色 | 8 个 token + 1 张 `CityPlanScreen` 深色表 | 82 处 `new Color` 字面量（`C-UI与Services.md:252` D8）| **可搬**：`WideKit` 那 8 个 token 直接替换 |
| 字号 | 6 档，走 `UseFixedFontSize` | 6~13 散落 79 处 `AddLine`（`开发计划_v1.3.0.md:18`）| **可搬**：档位表 + `EstimateTextWidth` |
| 容器 | ScrollWindow（**暂停游戏**）| FloatingWindow（不暂停）| **不可搬**，必须换壳 |
| 部件层 | `WideKit` 28 个方法，一行一调用 | `UIComponents`/`UIHelpers` 有基础原语但没有"页面级"成套件 | **可搬配方**（KPI 排 / 卡片网格 / 步进行 / 对比行 / 进度条行 / 翻页 / chip / 表格行）|
| 页签 | 外层 tab + 内层 rail | 自建 tab（`tab_on/off.png`）+ `SideBar` | 结构可借鉴 |
| 返回态 | `WindowBackState` 快照 | 未见 | **可搬**，纯行为层 |
| 书法字体 | 仅地图铭牌，且是烘焙图集 | 无 | **不建议抄**（成本 >> 收益）|

---

## 7. 最值得抄的 3 个元素

### ① `WideKit` 这套"部件即 API"的约束式设计系统

681 行、28 个 `Add*/Begin*` 方法，**每个部件一个调用、参数就是设计规范**。开头 20 行注释本身就是完整用法文档：

```csharp
rail.AddRailTitle("天下帝国", "现存 5 · 已亡 0");
var menu = rail.BeginRailMenu("按文化");  menu.AddRailOption(icon, "华夏", "3", selected, () => {...}, 0);
page.AddPageHeader(PageWidth, "现存帝国", "5 国");
page.AddKpiRow(PageWidth, ("辖城", "197", WideKit.Green), ("人口", "40万", WideKit.Cyan), ("最久", "633年", WideKit.Gold));
page.AddCardGrid(PageWidth, empires, 2, (row, width, empire) => {
    var card = row.BeginColumnCard(width);
    card.AddColorStrip(width, color);
    UIHelper.AddCardTitle(card, width, name, WideKit.Hex(textColor), "帝制", 0f);
    card.AddPersonRow(width, emperor, "皇帝", emperor.getName(), "年号 崇恒 · 在位 26 年");
    card.AddMetricRow(width, ("城", "31", WideKit.Green), ("正统", "71", WideKit.Grade(71, 70, 40)));
    UIHelper.MakeClickable(card.gameObject, () => Open(empire));
});
```

它把「配色 / 字号 / 行高 / 隔行垫底 / 长文跑马 / `Grade` 三档取色」**全部收进一个文件**，业务窗口只写一行调用。古典经济学现在的痛点正是"82 处 `new Color` + 32 处 `sizeDelta` 字面量、改一次全局样式要扫全仓"（`C-UI与Services.md:252` D8）——这套就是最直接的解药。**而且 MIT 授权允许直接改写。**

### ② 不画框：借本体 9-slice + 只用内嵌条做层级 + 零圆角零阴影

- 9-slice 参数 `(11, 11, 24, 24)` 配 36×36 本体帧
- `windowInnerSliced` **只当 14~15 高行内底条，绝不当窗口框**（正好绕开古典经济学 `ui-style-guide.md:181` 的禁忌 2）
- 层级靠三件事：像素外框 → 深色内嵌条 → `index % 2` 隔行垫底
- 零圆角、零投影，唯一描边是亮背景上的**文字**描边

素材成本为零（全是本体资源），且和本体观感天然一致——这正是古典经济学 `ui-style-guide.md:4` 已经写下的原则「**一切视觉元素取自游戏本体，不自绘**」，帝盒是把这条执行得最彻底的一个样板。
⚠️ 唯一陷阱：**border 数值不能照搬**，要按古典经济学的 `pixelsPerUnitMultiplier = 20` 重新校验（§4.2）。

### ③ 「先禁用 + 把原因写在旁边」代替确认弹窗，以及返回态快照

两条都是**纯行为层，与 Canvas 方案无关，可以原样搬**：

- `plan-diplomacy-window.md:30`：「每个按钮旁注明现在能不能做、**为什么不能**（直接复用 `WarGate.Forbidden`、`FeudalVassalService.CanBind`、`ColonySystem.Bound` 等判定给出的理由）」——不弹模态确认框，把约束解释前置到操作点上；操作结果用**一条会超时消失的状态行**回执（`CityPlanScreen.cs:1348`）；"需要重启"用橙色小徽标常驻行尾。
- `WindowBackState`：返回键停在原来那页（反射抓全部实例字段 + 滚动位置，返回时不走 `OnOpen`），并针对"原版返回会把窗口重置到首页"这个具体抱怨做了定制。

这套东西对**经济面板这种"数值多、操作有前置条件"的界面**价值最高：用户永远看得见"为什么这个按钮按不了"，而不用点一下吃一个弹窗。

---

## 8. 附：本次未验证 / 需实机确认的点

| # | 未验证项 | 影响 | 怎么验 |
|---|---|---|---|
| 1 | `FactionFrame` / `FactionFrame_dominate` / `regimeFrame` 的确切来源资源包 | 若名字不对，`SlicedFrame` 返回 null，卡片**无框**（代码里是 `if (sliced == null) return;` 静默跳过）| 起游戏开一次帝国窗看卡片有没有框；或扫 `sharedassets*.assets` / `level*` |
| 2 | 各 sprite 的真实像素尺寸（`FactionFrame` 是否确为 36×36）| 只影响 border 比例估算，代码注释已写 "36×36" | 同上，或 Unity 里看 |
| 3 | `pixelsPerUnitMultiplier` 是否需要（帝盒用的是本体 Canvas，估计为 1）| 决定古典经济学抄 border 时要不要 ×20 | 读 `AddCardFrame` 没设 `image.pixelsPerUnitMultiplier`，且跑在本体 Canvas ⇒ 推断不需要 |
| 4 | 实际观感（截图）| 本报告全是源码级结论，**没有一张实机截图** | 模组当前是 `mod.json.close`（停用），要实机看需先改名再起游戏——本次未做（任务约束：不运行游戏）|
| 5 | `Tools/FontBake/bake_seal_glyphs.py` 的 `.glyphs` 二进制格式 | 决定自烘成本 | 反解 `BakedGlyphFont.cs`（约 150 行）或去 GitHub `ZhaoyuZhang101/EmpireCraft` 取脚本 |

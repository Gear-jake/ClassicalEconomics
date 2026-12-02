# 美术生成提示词包（交给绘图 AI，输出可直接替换的像素资源）

> 目标：把本模组**所有会用到的图片**一次性交代清楚；生成结果必须与 WorldBox 原版像素风一致，
> 且按“先生成到 incoming 文件夹 → 审核 → 再替换”的流程走，避免直接覆盖仓库里的图。

---

## 0. 全局风格约束（每次生成都要带上的硬规则）

1. **像素画，不是插画**：纯色块 + 1 像素明暗分层，禁止抗锯齿、渐变模糊、噪点纹理。
2. **轮廓**：外轮廓 1px 深色（#1A1512 或同色系更深一档），内部不要描边。
3. **配色克制**：单个图标 4–6 色；面板/纸底可到 8 色，但必须是同一色系的明暗阶。
4. **透明背景**：所有图标、单位、图章为 RGBA 透明底；只有面板/纸底是满版不透明。
5. **网格对齐**：单位与图标必须整像素对齐、无半像素模糊；缩放用 NEAREST。
6. **光源**：统一左上受光（亮部在左上，暗部在右下），与 WorldBox 原版一致。
7. **不要文字**：除占位符以外，任何成品图里都不要写字（文字由游戏内渲染）。
8. **尺寸严格**：按表格里的像素尺寸输出，不许多 1px 少 1px。

### 色板（取自原版与我们的底板，尽量贴近）

| 用途 | 色值 |
|---|---|
| 石板底（深） | #2E3A34 / #26302B |
| 石板亮边 | #6F7A63 / #8A9478 |
| 羊皮纸 | #EEE7D2 / #E4DCC0 |
| 墨字 | #2E2A24 |
| 暗红（报头/印章） | #841E1C / #A82824 |
| 铜金（边框/强调） | #C69E5C / #E2C482 |
| 青（正向数值） | #14546 4 附近，建议 #145464 |
| 橙（警告） | #E8964C |
| 红（危险） | #E2585A |

---

## 1. 资产清单（按“替换优先级”排序）

### A. 九宫底板与纸底（影响全模组观感，先做）

| 文件 | 尺寸 | 九宫边 | 说明 |
|---|---|---|---|
| GameResources/ui/panels/kingdom_plate_v2.png | 512×512 | 40 | 王国/内阁等深色石框底板：四层外缘铜边、上亮下暗内板、三层金线、四角护角+铆钉 |
| GameResources/ui/panels/panel_9slice.png | 256×256 | 24 | 通用深色面板（HUD/侧栏） |
| GameResources/ui/panels/paper_9slice.png | 512×512 | 32 | 报纸/账册羊皮纸底（朝议窗、内阁账册） |
| GameResources/ui/panels/paper_button_9slice.png | 256×96 | 20 | 纸面按钮（朝议选项） |
| GameResources/ui/panels/button_9slice.png | 192×64 | 18 | 常规按钮 |
| GameResources/ui/panels/tab_on.png | 128×48 | 16 | 页签·选中（铜底、金边） |
| GameResources/ui/panels/tab_off.png | 128×48 | 16 | 页签·未选中 |

### B. 单位（8 方向像素图，行序固定）

> 行序：**东、东南、南、西南、西、西北、北、东北**（从上到下）。每格 32×32，格内缩 2px。

| 文件 | 尺寸 | 帧数 | 说明 |
|---|---|---|---|
| GameResources/art/units/ce_caravan/walk_8dir.png | 256×128 | 4 | 驮兽商队行走（骡 + 两侧鞍袋 + 铜扣） |
| …/idle_8dir.png | 128×128 | 2 | 站立呼吸 |
| …/attack_8dir.png | 96×128 | 3 | 受袭时顶撞/逃散 |
| …/swim_8dir.png | 128×128 | 4 | 涉水 |
| …/portrait_64.png | 64×64 | 1 | 头像（深底金框） |
| …/path_icon_32.png | 32×32 | 1 | 地图/列表小图标 |
| GameResources/art/placeholders/unit_ship_walk_8dir.png | 256×128 | 4 | 商船航行（原版运输船同款剪影，加货箱） |
| …/unit_ship_sail_8dir.png | 128×128 | 2 | 停泊/落帆 |

### C. 货物与市场图标（64×64，透明底）

麦酒 cargo_beer_64 · 陶器 cargo_pottery_64 · 铁器 cargo_ironware_64 · 织物 cargo_textile_64 ·
蜂蜜 cargo_honey_64 · 草药 cargo_herbs_64 · 皮毛 cargo_fur_64 · 香料 cargo_spice_64 · 杂货 cargo_generic_64

要求：单色系 4–5 色 + 1px 深轮廓，能缩到 24px 仍认得出（剪影优先）。

### D. 面板导航与分节图标（24–32，透明底）

导航 32×32：概览 nav_overview · 经济 nav_econ · 城市 nav_city · 人口 nav_pop · 政策 nav_policy · 军事 nav_military · 外交 nav_diplo

分节 24×24：商队 section_caravan · 市场 section_market · 财政 section_treasury · 特产 section_specialty · 路线 section_route · 货物 section_cargo

### E. 事件族别插图（报纸风，横向条带）

6 个族别各一张，尺寸 **512×176**（宽:高 ≈ 2.9:1），单色偏棕褐的版画风像素图，不要文字：

| 文件 | 族别 | 画面提示 |
|---|---|---|
| ev_family_finance.png | 财政 | 账册 + 钱袋 + 天平 |
| ev_family_disaster.png | 灾荒 | 枯田 + 乌鸦 + 破屋 |
| ev_family_court.png | 宫廷 | 王座 + 冠冕 + 权杖（剪影） |
| ev_family_military.png | 军事 | 长枪方阵 + 旗 |
| ev_family_civil.png | 民间 | 集市棚 + 陶罐 + 麦束 |
| ev_family_diplomacy.png | 外交 | 两国旗帜 + 握手剪影 |

### F. 印章/徽记/其它（透明底）

| 文件 | 尺寸 | 说明 |
|---|---|---|
| panel_emblem_128.png | 128×128 | 面板标题左侧徽章（麦穗 + 盾 + 天平） |
| route_marker_48.png | 48×48 | 地图路线节点（陆/海两态可用同形不同色） |
| caravan_badge_32.png | 32×32 | 商队地图徽记 |
| minimap_dot_8.png | 8×8 | 小地图点 |
| portrait_frame_72.png | 72×72 | 人物头像框（铜边 + 内阴影） |
| stamp_cargo_96.png | 96×96 | 货运朱印章（圆形印，留中空给文字） |
| icon_badge.png | 64×64 | 通用徽记（侧栏用） |
| kingdom_corner_sprig.png | 64×64 | 面板四角小饰（中心对称） |

### G. 时代/倾向小图标（32×32，透明底）

iconEraFlourish（盛世）· iconEraGolden（黄金）· iconEraRevival（复兴）· iconEraCollapse（崩坏）·
iconIncite（煽动）· iconSuppress（镇压）

---

## 2. 可直接粘贴的提示词模板

### 2.1 九宫底板（以 kingdom_plate_v2 为例）

```
Pixel art game UI panel background, 512x512 PNG, opaque.
Style: WorldBox pixel art, crisp 1px lines, NO anti-aliasing, NO gradients blur, NO text.
Design: thick bronze frame with 4 stepped bevels (dark #1A1512 outer, mid #4A5440, light #6F7A63, highlight #8A9478),
inner stone plate with vertical gradient from #545E4C at top to #20261F at bottom,
three thin gold lines inside the frame (#E2C482 at 2px, #14150F shadow at 3px, #C69E5C 1px),
corner brackets with rivets (dark base + gold cap + 1px highlight) in all four corners,
subtle vignette, faint stone grain dots (max 8% opacity).
The frame must be a valid 9-slice: corners 40x40 px identical, edges tileable, center flat.
```

### 2.2 羊皮纸底（paper_9slice）

```
Pixel art parchment panel, 512x512 PNG, opaque, WorldBox style, no text.
Warm parchment base #EEE7D2 with faint horizontal grain lines every 11px (#D6CA AC at 8% ),
soft darker edges (#D9CFB4) forming a 32px border, center slightly brighter.
Valid 9-slice: identical 32x32 corners, tileable edges, flat center.
```

### 2.3 8 方向单位图集（商队）

```
Pixel art sprite sheet, 256x128 PNG, transparent background, 
8 rows = 8 directions in this order: East, South-East, South, South-West, West, North-West, North, North-East. 
4 columns = 4 walk frames. Each cell exactly 32x32 with 2px margin.
Subject: a pack mule caravan (side view for E/W, front/back for S/N, 3/4 for diagonals),
tan body #A87C4A, dark legs #7A5A32, light back #CCA26C, two leather saddlebags #60422A with brass buckles #CEB068.
WorldBox pixel art: 1px dark outline, top-left light source, no anti-aliasing, silhouette readable at 16px.
```

### 2.4 货物图标

```
Pixel art item icon, 64x64 PNG, transparent background, WorldBox style.
Subject: <SUBJECT>, 4-5 colors, 1px dark outline (#1A1512), top-left highlight, simple silhouette, no text.
Must stay readable when downscaled to 24x24.
```
替代 `<SUBJECT>`：
- beer → a wooden tankard with foam
- pottery → a clay amphora
- ironware → crossed hammer and iron ingot
- textile → folded wool cloth bolt
- honey → honeycomb with dripping drop
- herbs → bundle of dried herbs tied with twine
- fur → rolled fur pelt
- spice → small sack with spice mound and red seeds
- generic cargo → wooden crate

### 2.5 事件族别插图（版画风）

```
Sepia engraving-style pixel art strip, 512x176 PNG, transparent or parchment background, WorldBox pixel art.
Scene: <SCENE>. Two-tone ink drawing (dark brown #4A3A2A ink on parchment #EFE6CE),
hatched shading in 1px lines, NO text, NO color, silhouette-first composition with a centered focal element.
```

### 2.6 朱印章

```
Pixel art round seal stamp, 96x96 PNG, transparent background.
Cinnabar red #A82824 ring (3px) with 1px darker inner ring, empty center for text, 
slight worn edge (a few 1px gaps), WorldBox pixel art, no anti-aliasing.
```

---

## 3. 工作流（必须按这个走）

1. **建目录**：绘画 AI 的所有输出先放到仓库外的 `art_incoming/`，**保持与表格完全相同的相对路径**：
   `art_incoming/ui/panels/kingdom_plate_v2.png`、`art_incoming/art/units/ce_caravan/walk_8dir.png` …
2. **附清单**：每批生成时同时给我一份 `art_incoming/MANIFEST.md`，逐行写「文件 / 尺寸 / 生成批次 / 使用的提示词编号」。
3. **我审核**（逐条打勾，任一不过打回重画）：
   - [ ] 尺寸与表格完全一致（脚本比对像素宽高）
   - [ ] 8 方向图集：行序正确、每格 32×32、格间不粘连
   - [ ] 九宫：四角 40×40（纸底 32×32）完全一致、可无缝拉伸
   - [ ] 透明底：图标/单位边缘是 RGBA 透明，不是白底或黑底
   - [ ] 色数 ≤6（面板 ≤8），无抗锯齿灰边、无渐变
   - [ ] 缩小到 50% 与 24px 仍能认出主体（剪影测试）
   - [ ] 与原版并排看不违和（同一光照方向、同一描边规则）
4. **替换**：审核通过后我才把文件从 `art_incoming/` 覆盖进 `GameResources/...`，
   旧图先备份到 `backups/art_original/<日期>/`，随后跑一次构建 + 门禁。
5. **回滚**：任何一张不满意，直接从 `backups/art_original/` 拷回即可，代码不用动（文件名不变）。

---

## 4. 批次建议（按观感收益排序）

| 批次 | 内容 | 理由 |
|---|---|---|
| 1 | A 组九宫与纸底（7 张） | 一换全模组观感都变 |
| 2 | B 组商队/商船 8 方向（8 张） | 地图上最显眼的自有单位 |
| 3 | C 组 9 张货物图标 | 商队面板与市场直接用 |
| 4 | D 组 13 张导航/分节 | 面板可读性 |
| 5 | E 组 6 张事件插图 | 朝议窗的“报纸感” |
| 6 | F+G 组徽记/印章/时代图标（14 张） | 细节收尾 |

---

## 5. 常见失败模式（提前提醒绘图 AI）

- 用 AI 插画风（柔光、景深、渐变）：**不合格**，必须重画；
- 8 方向行序画错（按 N/E/S/W 排）：**必须按 东→东南→南→西南→西→西北→北→东北**；
- 九宫四角不一致 → 拉伸后边框变形；
- 图标带白色描边或投影：原版没有，去掉；
- 图里写了汉字：成品不要字；
- 尺寸差 1–2px：脚本会判失败。
---

## 7. 图标系统（同样交给 AI 设计，不是只画底板）

> 底板只是容器，玩家每天看的是图标。这一节单独定**图标设计规范**，并要求 AI **成套交付**
> （一张总览 + 逐张单图），保证 40+ 个图标看起来是同一个作者画的。

### 7.1 网格与笔画

| 项 | 规定 |
|---|---|
| 基准网格 | 24×24（16/32/48/64 都按比例重绘，不许缩放生成） |
| 有效画区 | 20×20，四周留 2px 透明边 |
| 主笔画 | 2px 实心，可叠 1px 暗色内分层 |
| 外轮廓 | 1px 深色 `#1A1512`，必须闭合 |
| 色数 | 4–6 色（含描边），同主题共用同一色组 |
| 高光 | 只允许左上 1–2px，禁止多点高光 |
| 底座 | 默认无底座；只有地图标记、危险动作用圆底托 |
| 文字 | 图里一律不写字 |

### 7.2 三态（每个可交互图标都要三张）

| 状态 | 规则 |
|---|---|
| 常态 | 基准色 |
| 悬停 | 全色提亮约 12%，外轮廓换 `#3A2F26` |
| 禁用 | 降饱和 60%，去掉高光，轮廓灰化 `#3A3A38` |

### 7.3 成套交付要求

1. **先交总览**：`icon_sheet_512.png`，512×512，8×8 网格（每格 64），右下角留图例；风格统一才进单图阶段；
2. **再交单图**：按 7.4 清单，命名与尺寸严格一致；
3. 同主题共用同一底座形状、同一描边粗细、同一组 5 色；
4. 交付前自查：缩到 16px 仍能认出主体（超小尺寸测试）。

### 7.4 图标清单（逐个交代画什么）

**A. 导航（32×32，7 个）**

| 文件 | 主题 | 画面要求 |
|---|---|---|
| nav_overview_32 | 概览 | 展开的账册 + 小印 |
| nav_econ_32 | 经济 | 钱袋 + 一枚金币 |
| nav_city_32 | 城市 | 两塔城门正面剪影 |
| nav_pop_32 | 人口 | 三个人头剪影，前大后小 |
| nav_policy_32 | 政策 | 权杖 + 展开诏书 |
| nav_military_32 | 军事 | 交叉长枪 + 圆盾 |
| nav_diplo_32 | 外交 | 两面小旗交叉 + 握手剪影 |

**B. 分节（24×24，6 个）**

| 文件 | 主题 | 画面要求 |
|---|---|---|
| section_caravan_24 | 商队 | 驮兽侧影 + 两个鞍袋 |
| section_market_24 | 市场 | 遮阳棚摊位 + 货箱 |
| section_treasury_24 | 财政 | 上锁钱箱 + 钥匙孔 |
| section_specialty_24 | 特产 | 麦穗 + 陶罐并列 |
| section_route_24 | 路线 | 虚线路径 + 两端点 |
| section_cargo_24 | 货物 | 木箱 + 捆绳 |

**C. 货物（64×64，9 个）**：麦酒（木杯泡沫）· 陶器（双耳瓶）· 铁器（锤 + 铁锭）· 织物（布匹卷）·
蜂蜜（蜂巢滴蜜）· 草药（捆扎草束）· 皮毛（卷起兽皮）· 香料（麻袋 + 红籽）· 杂货（素木箱）

**D. 地图与徽记（4 个）**：`route_marker_48`（陆/海同形，陆红海紫）· `caravan_badge_32`（驮兽头像）·
`minimap_dot_8`（单点，两色）· `panel_emblem_128`（麦穗 + 盾 + 天平）

**E. 印章与框（3 个）**：`stamp_cargo_96`（圆形朱印，中空留字）· `portrait_frame_72`（铜边头像框 + 内阴影）·
`icon_badge_64`（通用徽记底托）

**F. 时代与倾向（32×32，6 个）**：`iconEraFlourish`（盛世麦穗上扬）· `iconEraGolden`（太阳 + 谷穗）·
`iconEraRevival`（柱式 + 光芒）· `iconEraCollapse`（断裂石柱）· `iconIncite`（人潮 + 火把）·
`iconSuppress`（盾 + 交叉剑）

**G. 建筑与动作（24×24，扩展用）**：印刷所（活字版）· 大学（书 + 拱门）· 交易所（立柱 + 人群）·
银行（钱箱 + 印章）· 包税（票据 + 硬币）· 保险（盾 + 船）· 公债（票券 + 火漆印）

### 7.5 图标提示词模板

**总览（先出这张）**

```
Pixel art icon sheet, 512x512 PNG, 8x8 grid of 64x64 cells, transparent background.
WorldBox pixel art: 1px dark outline #1A1512, max 5 colors per icon, top-left highlight only,
no gradients, no shadows, no text.
Icons for row 1-2 (each centered in its cell, 6px padding):
ledger scroll, coin pouch, city gate with two towers, three human heads, scepter with decree,
crossed spear and shield, crossed flags with handshake, pack mule with saddlebags,
market stall with awning, locked strongbox, wheat sheaf with amphora, dashed route with two endpoints.
All icons share the same outline weight and the same warm bronze/gold palette.
Leave remaining cells fully transparent.
```

**单图（每个图标同一段，只换 SUBJECT / SIZE）**

```
Pixel art game icon, <SIZE>x<SIZE> PNG, transparent background, WorldBox style.
Subject: <SUBJECT>.
Rules: 1px dark outline #1A1512, 4-5 flat colors from palette
(bronze #C69E5C, gold #E2C482, ink #2E2A24, parchment #EEE7D2, red #A82824),
top-left 1-2px highlight only, no gradient, no drop shadow, no text, 2px transparent padding,
silhouette must read at 16px.
```

**三态（同一图标再出两张）**

```
Same icon, hover state: brighten all colors ~12%, outline becomes #3A2F26, nothing else changes.
Same icon, disabled state: desaturate 60%, remove highlight, outline becomes #3A3A38, nothing else changes.
```

### 7.6 图标专属审核清单

- [ ] 24px 网格对齐，20×20 画区，四周 2px 透明边
- [ ] 外轮廓闭合的 1px 深色；内部无半透明像素
- [ ] 色数 ≤6；抽 5 张比对色值必须重合（同一套色组）
- [ ] 只有左上高光，没有右侧或底部受光
- [ ] 缩到 16px 缩略图能认出主体（我会缩给你看）
- [ ] 三态齐全，除亮度/饱和外无任何形变
- [ ] 总览图里 12 个图标视觉重量一致（不出现一个很满一个很空）
---

## 6. 面板设计稿（交给会出 UI 设计图的 AI）

> 这一节不是“素材”，而是**让 AI 出面板设计稿**：先看设计稿定版式，再按第 1 节的清单出像素素材。
> 设计稿本身**不进游戏**，只作为我的施工依据；它的输出也走 art_incoming，但放 `art_incoming/designs/`。

### 6.1 给 AI 的定位说明（先粘这段）

```
You are designing in-game UI panels for a WorldBox mod (a pixel-art god-game sandbox).
The mod is "Classical Economics": the player CLAIMS a kingdom and rules it as its monarch
(like a Renaissance court), managing treasury, policies, decrees, diplomacy and trade.

Hard constraints for every design you produce:
- Pixel-art aesthetic consistent with WorldBox: crisp 1px borders, flat colors, no gradients, no drop shadows, no rounded glass, no blur, no glow.
- Two visual families exist: (a) DARK STONE panels (deep green #2E3A34 frame, bronze #C69E5C edges, gold #E2C482 rules) for kingdom/military;
  (b) PARCHMENT documents (paper #EEE7D2, ink #2E2A24, seal red #841E1C) for court/cabinet/events.
- Text is rendered by the game engine, so in mocks you may use placeholder Chinese labels, but keep them short (<= 6 chars).
- Design for 1440x900 reference; all elements must survive scaling to 1280x720.
```


### 6.0 分工（先说清，避免 AI 自创功能）

| 谁定 | 内容 |
|---|---|
| **我们（我）定** | 信息架构（有哪几页、每页放什么）、数据口径、交互规则（什么能点、点了发生什么、两步确认）、性能约束 |
| **绘图 AI 定** | 视觉语言：版式与栅格、配色与明暗、边框/纸纹/印章等装饰、字号层级、按钮与页签的样式、留白节奏 |

所以给 AI 的 brief 里**一定要附“这一页必须出现的元素清单”**（下面 6.2 的表就是），AI 只决定怎么摆、怎么画，
**不允许新增功能块**（尤其不要把已删除的科技树/宗教/书籍画回来），也不允许画我们数据里没有的读数。

### 6.1 交付清单（一个批次交齐）

1. **五张页签主稿**：御前 / 政策 / 法令 / 外交 / 经济线，各 1440×900；
2. **一张朝议窗**：760×860（报纸风）；
3. **两套配色方案**：A「纸本为主」（账册纸 + 深石外框）、B「深石为主 + 纸本内衬」（同一版式换色，方便对比）；
4. **交互态细节切图**（放大 2×）：主按钮常态 / 悬停 / 禁用、朱印按下、页签选中、危险按钮；
5. **一张 1280×720 缩放检查图**：验证元素不糊、不溢出；
6. `MANIFEST.md`：每张图的文件名、尺寸、对应页签、使用的提示词编号。

### 6.1.1 排版硬指标（写进提示词，方便我审核）

- 内容区左右留白 ≥ 80px，页签宽 46px 贴在右边缘；
- 数值一律右对齐，标签左对齐，中间用点线引导；
- 标题字号层级只有三档：页标题 28–30 / 卡标题 15 / 正文 13；
- 按钮最小点击区 44×44；危险动作必须红描边 + 下方一行后果说明；
- 全图最多两级“容器嵌套”（页 → 卡），不要卡里再套卡。
### 6.2 五个页签的设计稿提示词（一张一张出）

```
Design a game UI panel mockup, 1440x900, pixel-art style as described.
Subject: the CABINET (court ledger) — an open parchment book occupying the panel, split by a center gutter.
Right page edge shows 5 vertical page tabs: 御前 / 政策 / 法令 / 外交 / 经济线.
Top strip: monarch identity — a small framed portrait (64x64), name, "在位 12 年 · 军国主义 · 凌国", and on the right "换国冷却 8 年", "第 12 年 已完成".
Left page content: ledger rows with dotted leader lines — 收入 +2,120 / 支出 -1,308 / 净额 +812, then two columns of breakdown, then "近期史书" 4 rows.
Right page content: "朝局" list (稳定度/压力/军力/港口城), four cinnabar SEAL buttons (召见枢臣 / 巡视城防 / 颁布庆典 / 接见使节), and one red-outlined action "退出国家扮演（需二次确认）".
Page footer: "御前 · 第 18 年账册" left, "第 3 页 / 共 5 页" right.
No photographs, no 3D, no drop shadows.
```

Then repeat the same composition with the page content swapped for each tab:

| 页签 | 左页 | 右页 |
|---|---|---|
| 政策 | 槽位 3/5、稳定度、本年挪用 | 逐条政策（名称·档位·年费·[升档][停用]）+ 可启用列表 |
| 法令 | 两枚诏令印（救济/庆典，带年费与冷却） | 原版建筑放置：建筑图标格 + 「放置模式」提示条 + 取消 |
| 外交 | 各国概览（国名/关系/金库） | 目标国详情：关系·军力·条约档位 + 四个国策按钮 + 赠礼 200/500 + 返回 |
| 经济线 | 当前阶段与目标 | 投入动作（金额档位）+ 最近 5 条回执 |

### 6.3 朝议（事件）窗的设计稿提示词

```
Design a game UI popup, 760x860, PARCHMENT newspaper style, pixel-art.
Header: small caps "AFFAIRS OF STATE · 第 18 年", big headline "盐税之争" in dark red, sub-line "凌国 · 第 18 年 · 事件 1/3".
Body: a 2.9:1 engraving-style illustration strip (placeholder frame is fine), then 3 lines of body text, then a red countdown line "尚有 2 年可裁决，逾期自动驳回".
Options: three full-width card buttons stacked, each with a name line and a smaller consequence line
(e.g. "准奏 · 减盐税" / "国库 -120 金 · 沿海稳定度 +6"); the third one greyed out with a reason.
Footer: event queue chips 1 2 3, hint "处理完自动跳到下一件", and right-aligned "稍后再说 / 立即裁决".
```

### 6.4 世界面板（王国）设计稿提示词（对照用，不必重画）

```
Same dark-stone family: 1440x900, left vertical nav 5 items, a monarch strip on top,
two-column card flow in the center, right rail for status. Cards use the 9-slice stone plate.
Used only as a visual reference so the cabinet does NOT look like it.
```

### 6.5 设计稿审核清单（我看，不通过就打回）

- [ ] 1440×900，栅格与 8px 对齐（截图叠网格能对齐）
- [ ] 文字不溢出容器，长数字留够 40% 宽度
- [ ] 层级清楚：底 → 卡/页 → 标题 → 数值 → 按钮，最多 4 层
- [ ] 交互元素有 hover/选中态示意（同一元素画两版）
- [ ] 危险动作（退出扮演/宣战）用红色描边，且带后果说明行
- [ ] 与已有面板（王国/朝议）并排看不打架：靠“深石 vs 纸本”两族区分
- [ ] 没有任何渐变/投影/圆角玻璃感

通过后我按设计稿写实现（BookSpread / LedgerRow / SealButton / PageTab 一套组件），
再把第 1 节的像素素材按同名替换。
---

## 8. 面板设计稿 · 定稿版（账册式，2026-11-28）

> 第 6 节写的是旧的“卡片瀑布”版式，已废弃。**面板设计以本节为准**。
> 已经把定稿的版式画过一版（docs/mockups/cabinet_ledger_preview.png），现在要的是把它做成**可施工的高保真设计稿** + 五页签内容稿 + 朝议窗 + 交互态。

### 8.1 一句话版式

**一整张摊开的羊皮纸账册**：中间一道书脊，左页是「账」，右页是「政」，右侧书口挂 5 个页签；
顶部一行君主条（头像 + 名 + 在位年 + 政体 + 国名 + 换国冷却 + 结算状态）；
标题居中偏上，旁边盖一枚朱印（国名一字）。**不要卡片网格、不要左侧竖导航**。

### 8.2 尺寸与栅格（硬指标）

| 项 | 规格 |
|---|---|
| 画布 | 1440×900（另出 1280×720 检查图） |
| 外框 | 深石板九宫（kingdom_plate_v2，边 40px） |
| 账册 | 距外框内 34px；圆角 8px；中缝宽 24px（左 12px 阴影、右 12px 亮边） |
| 页签 | 右侧贴边，宽 46px、高 78px、间距 14px；选中态多一条 3px 朱红竖线 |
| 内容留白 | 页内左右各 56px、上下各 40px |
| 文字层级 | 页标题 30 / 区块标题 15 / 正文 13 / 注释 11（只有这四档） |
| 账目行 | 行高 26px；标签左对齐、数值右对齐、中间点线引导（点距 6px） |
| 按钮 | 最小点击区 44×44；朱印按钮直径 46px |
| 危险动作 | 朱红描边 2px + 下方一行 11 号灰色后果说明 |

### 8.3 五页签的内容（左页 / 右页）

| 页签 | 左页 | 右页 |
|---|---|---|
| 御前 | 君主书牌（头像框 64 + 名 + 在位/政体/国名·换国冷却）→ 本年账目（收入/支出/净额，18 号大字）→ 收支构成（左列税贸垄损，右列军费建设行政救济）→ 近期史书 4 行 | 朝局（稳定度/压力/军力/港口城/待决国事）→ 四枚朱印诏令（召见枢臣/巡视城防/颁布庆典/接见使节）→ 治理：退出国家扮演（红框） |
| 政策 | 槽位 3/5、稳定度、本年挪用 | 逐条政策：名称 · 档位 · 年费 · [升档][停用]；下方「可启用」列表每行一个 [启用] |
| 法令 | 两枚诏令印（救济/庆典，各带年费与冷却年数） | 原版建筑放置：建筑图标格（4×3，每格 56px）+ 放置模式黄字提示条 + [取消] |
| 外交 | 各国概览表（国名 / 关系 / 金库，斑马行，点击进入） | 目标国详情：关系 · 军力 · 条约档位；[宣战][求和][结盟][提升条约]；赠礼 200/500 金；[返回] |
| 经济线 | 当前阶段与目标（进度条） | 投入动作（金额档位按钮）+ 最近 5 条回执（时间 + 一句话） |

页脚固定：左「御前 · 第 18 年账册」（随页签换名），右「第 3 页 / 共 5 页」。

### 8.4 朝议窗（事件独立窗，760×860）

报纸风纸本，与账册同一族但更“报头”：
- 顶部小字 `AFFAIRS OF STATE · 第 18 年`；
- 暗红大标题 + 一行「凌国 · 第 18 年 · 事件 1/3」；
- 512×176 版画插图条（族别插图）；
- 正文 3 行 + 朱红倒计时「尚有 2 年可裁决，逾期自动驳回」；
- 三个全宽选项卡：名称 17 号 + 后果 12 号；不可行项灰化并给原因；
- 底部事件队列 1/2/3 与 `[稍后再说] [立即裁决]`。

### 8.5 两套配色（同一版式出两版）

| 方案 | 说明 |
|---|---|
| A 纸本为主 | 账册纸 #EEE7D2，墨字 #2E2A24，标题暗红 #841E1C，数字用深青 #145464 / 深橙 #8A4A10 / 棕金 #80581A |
| B 深石内衬 | 外框仍是深石板，账册换成“米色内衬 + 深色字块”，用于与王国面板并排时不至于过亮 |

### 8.6 交互态（每个都要画 2× 放大细节图）

主按钮：常态 / 悬停（提亮 12%）/ 禁用（降饱和 60%，去高光）；
朱印按钮：常态 / 按下（缩小 4%、朱色加深）；
页签：选中 / 未选中 / 悬停；
危险按钮：常态 / 确认态（文案变「确认？」+ 红底加深）。

### 8.7 交付

1. `art_incoming/designs/cabinet_{御前,政策,法令,外交,经济线}.png`（1440×900）；
2. `art_incoming/designs/council_event.png`（760×860）；
3. `art_incoming/designs/states_{button,seal,tab,danger}.png`（2× 切图）；
4. `art_incoming/designs/check_1280x720.png`；
5. `art_incoming/designs/MANIFEST.md`（文件名 / 尺寸 / 方案 A 或 B / 备注）。

### 8.8 审核清单

- [ ] 1440×900 与 8px 栅格对齐；中缝、页签位置与 8.2 一致；
- [ ] 五页签的左右页内容与 8.3 表逐项对应（不许少项、不许自创功能块）；
- [ ] 数值右对齐、点线引导；长数字不溢出（预留 40% 宽）；
- [ ] 只有四档字号；容器最多两级（页 → 区块）；
- [ ] 危险动作红描边 + 后果说明行；
- [ ] 无渐变、无投影、无圆角玻璃；左上受光统一；
- [ ] 1280×720 下不糊、不溢出；
- [ ] 与王国面板（深石板卡片流）并排不撞脸。
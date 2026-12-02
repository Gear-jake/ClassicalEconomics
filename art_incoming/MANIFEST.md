# art_incoming 清单（MANIFEST）

- 模组：Classical Economics（WorldBox）
- 批次：A 底板（7）· C 货物（9）· D 导航分节（13）· F 徽记印章（8）· G 时代倾向（6）· B 单位图集（9），共 **52 张**
- 初版日期：2026-11-27；第 3 轮返工日期：2026-11-28
- 风格决策（用户确认）：
  - 纯像素 + 兼容现有代码：九宫边距沿用代码现值（统一 16px，`kingdom_plate_v2` 为 40px，不改代码）。
  - 精致复古方向：保留明暗立体感、纸张折痕、磨损做旧。
  - 光线统一：所有明暗方向一致，均为**左上光源**。
- 光影实现（按用户对光线方向的修正）：
  - 采用**边缘内阴影模型**：按每个像素到内板四条边的距离计算——靠近顶/左受光提亮，靠近底/右内阴影压暗，中心远离所有边、保持平坦。
  - 该模型不使用对角位置分档，因此**不会出现斜向色带**；所有像素均为整数纯色（无模糊渐变、无抗锯齿、无半透明、无柔光）。

## 清单（相对路径相对 art_incoming/）

| 文件（相对路径） | 尺寸(px) | 批次 | 提示词编号 | 九宫边(代码实际) | 色数 | 校验 |
|---|---|---|---|---|---|---|
| ui/panels/kingdom_plate_v2.png | 512×512 | 1 | 2.1（统一光源调整） | 40 | 29 | PASS |
| ui/panels/panel_9slice.png | 256×256 | 1 | 2.1 派生（A 组九宫） | 16 | 43 | PASS |
| ui/panels/paper_9slice.png | 512×512 | 1 | 2.2（精致复古调整） | 16 | 9 | PASS |
| ui/panels/paper_button_9slice.png | 256×96 | 1 | 2.1/2.2 派生（纸面按钮） | 16 | 21 | PASS |
| ui/panels/button_9slice.png | 192×64 | 1 | 2.1 派生（A 组九宫） | 16 | 26 | PASS |
| ui/panels/tab_on.png | 128×48 | 1 | 2.1 派生（页签·选中） | 4（图内） | 38 | PASS |
| ui/panels/tab_off.png | 128×48 | 1 | 2.1 派生（页签·未选中） | 4（图内） | 38 | PASS |

## 细节构成

- **统一明暗**：边框多级倒角（顶/左逐档亮、底/右逐档暗）；内板边缘内阴影、中心平坦；铆钉为暗外圈+铜身+顶部高光+底部反光。所有部位方向一致指向左上。
- **磨损与氧化**：边框与角块有确定性（可复现）的掉漆亮斑、铜绿氧化点与细划痕，集中在边缘，中心克制。
- **纸张折痕/折角**：`paper_9slice` 中心垂直对折折痕（亮线+暗线）与右下折角；纸面按钮带水平折痕。
- **旧纸质感**：淡纸纹、若干纸斑与泛黄做旧点，边缘自然旧化。

## 审核项核对（对应文档第 3 节）

- [x] 尺寸与表格完全一致（脚本逐文件比对像素宽高）
- [x] 九宫：四角块逐像素镜像一致（`kingdom` 40×40、其余 16×16；页签 4×4），边缘连续可平铺，中心平坦
- [x] 满版不透明：面板/纸底所有像素 alpha=255
- [x] 无抗锯齿、无模糊渐变、无柔光：全部为整数纯色；明暗方向统一为左上，无斜向色带
- [x] 无文字（文字由游戏内渲染）

## 批次 3 — C 组货物与市场图标（9 张，64×64 透明底）

| 文件（相对路径） | 尺寸(px) | 文档批次 | 提示词编号 | 色数 | 校验 |
|---|---|---|---|---|---|
| art/placeholders/cargo_beer_64.png | 64×64 | 3 | 2.4（beer） | 7 | PASS |
| art/placeholders/cargo_pottery_64.png | 64×64 | 3 | 2.4（pottery） | 5 | PASS |
| art/placeholders/cargo_ironware_64.png | 64×64 | 3 | 2.4（ironware） | 6 | PASS |
| art/placeholders/cargo_textile_64.png | 64×64 | 3 | 2.4（textile） | 6 | PASS |
| art/placeholders/cargo_honey_64.png | 64×64 | 3 | 2.4（honey） | 5 | PASS |
| art/placeholders/cargo_herbs_64.png | 64×64 | 3 | 2.4（herbs） | 6 | PASS |
| art/placeholders/cargo_fur_64.png | 64×64 | 3 | 2.4（fur） | 5 | PASS |
| art/placeholders/cargo_spice_64.png | 64×64 | 3 | 2.4（spice） | 7 | PASS |
| art/placeholders/cargo_generic_64.png | 64×64 | 3 | 2.4（generic） | 5 | PASS |

C 组审核项：尺寸 64×64；RGBA 透明底、四角透明、无白底/黑底；alpha 仅 0/255 无抗锯齿；1px 外轮廓、左上光源、剪影缩到 24px 仍可辨；无文字。全部通过。

## 批次 4 — D 组面板导航与分节图标（13 张，透明底）

导航 32×32（7 张）：

| 文件（相对路径） | 符号 | 色数 | 校验 |
|---|---|---|---|
| art/placeholders/nav_overview_32.png | 四宫格面板 | 5 | PASS |
| art/placeholders/nav_econ_32.png | 硬币 | 5 | PASS |
| art/placeholders/nav_city_32.png | 城堡 | 5 | PASS |
| art/placeholders/nav_pop_32.png | 人形 | 5 | PASS |
| art/placeholders/nav_policy_32.png | 卷轴 | 6 | PASS |
| art/placeholders/nav_military_32.png | 剑盾 | 5 | PASS |
| art/placeholders/nav_diplo_32.png | 双旗 | 4 | PASS |

分节 24×24（6 张）：

| 文件（相对路径） | 符号 | 色数 | 校验 |
|---|---|---|---|
| art/placeholders/section_caravan_24.png | 货车 | 4 | PASS |
| art/placeholders/section_market_24.png | 摊位棚 | 5 | PASS |
| art/placeholders/section_treasury_24.png | 钱袋 | 5 | PASS |
| art/placeholders/section_specialty_24.png | 菱形奖章 | 5 | PASS |
| art/placeholders/section_route_24.png | 路径节点 | 5 | PASS |
| art/placeholders/section_cargo_24.png | 货箱 | 4 | PASS |

D 组审核项：尺寸精确（32/24）；RGBA 透明底、四角透明、无白/黑底；alpha 仅 0/255 无抗锯齿；1px 外轮廓、小尺寸下符号清晰；无文字。全部通过。

## 批次 5 — F 组徽记与印章（8 张，透明底）

| 文件（相对路径） | 尺寸(px) | 内容 | 色数 | 校验 |
|---|---|---|---|---|
| art/placeholders/panel_emblem_128.png | 128×128 | 麦穗 + 盾 + 天平标题徽章 | 7 | PASS |
| art/placeholders/route_marker_48.png | 48×48 | 路线节点（图钉尖 + 中心菱形） | 5 | PASS |
| art/placeholders/caravan_badge_32.png | 32×32 | 商队徽记（环 + 小车厢） | 6 | PASS |
| art/placeholders/minimap_dot_8.png | 8×8 | 小地图点（实心圆点，不描边） | 4 | PASS |
| art/placeholders/portrait_frame_72.png | 72×72 | 头像框（铜边 + 内阴影，中心透明） | 7 | PASS |
| art/placeholders/stamp_cargo_96.png | 96×96 | 朱红印章（环 + 磨损边，中空） | 3 | PASS |
| ui/panels/icon_badge.png | 64×64 | 通用徽记（环 + 菱形） | 6 | PASS |
| ui/panels/kingdom_corner_sprig.png | 64×64 | 四角饰（中心对称卷枝） | 6 | PASS |

F 组审核项：尺寸精确；RGBA 透明底、四角透明（minimap_dot 因 8×8 不做外描边）；alpha 仅 0/255 无抗锯齿；带中空的框/印章内外缘均有描边、中心留空；朱印章外缘有确定性磨损缺口；无文字。全部通过。

## 批次 6 — G 组时代与倾向图标（6 张，32×32 透明底）

| 文件（相对路径） | 内容 | 色数 | 校验 |
|---|---|---|---|
| art/placeholders/iconEraFlourish.png | 金色麦穗（盛世） | 5 | PASS |
| art/placeholders/iconEraGolden.png | 太阳 + 八道光芒（黄金） | 5 | PASS |
| art/placeholders/iconEraRevival.png | 地面新芽上升（复兴） | 6 | PASS |
| art/placeholders/iconEraCollapse.png | 破碎盾带裂纹（崩坏） | 5 | PASS |
| art/placeholders/iconIncite.png | 火焰（煽动） | 5 | PASS |
| art/placeholders/iconSuppress.png | 向下盾锤（镇压） | 4 | PASS |

G 组审核项：尺寸 32×32；RGBA 透明底、四角透明、无白/黑底；alpha 仅 0/255 无抗锯齿；1px 外轮廓；用金/绿/红/钢区分情绪，小尺寸语义清晰；无文字。全部通过。

## 第 3 轮返工（2026-11-28）— 修改 19 张

列：文件 / 尺寸 / 第几条 / 改前问题 / 改后做法。

| 文件 | 尺寸 | 条 | 改前问题 | 改后做法 |
|---|---|---|---|---|
| art/placeholders/nav_city_32.png | 32×32 | 1 | 两塔与连接墙等高像 H | 连接墙压低，墙中央挖拱形门洞（宽7高8、顶圆角2、全透明） |
| art/placeholders/section_route_24.png | 24×24 | 1 | 虚线太细 | 线宽2，4实3空共3段，两端3px圆点 |
| art/placeholders/section_cargo_24.png | 24×24 | 1 | 像田字窗 | 木箱16×14、箱盖1px分缝、十字捆绳2px、四角2×2包铁 |
| ui/panels/panel_9slice.png | 256×256 | 2 | 棋盘纹、一致度0.509 | 纯色分段（外深线→3px主色→高光→暗线），实测一致度1.000 |
| ui/panels/paper_button_9slice.png | 256×96 | 2 | 无边框无立体感 | 外1px深边+内1px高光，左右16px纯色可拉伸 |
| ui/panels/tab_on.png | 128×48 | 2 | 纯金条、无页签形 | 上两角圆3、底齐平，铜金底+内侧1px金线 |
| ui/panels/tab_off.png | 128×48 | 2 | 与 on 仅颜色差、角有杂点 | 与 on 完全同形，暗一档、无内金线 |
| art/placeholders/cargo_ironware_64.png | 64×64 | 3 | 四点+交叉细线 | 实心锤头+4px斜柄+梯形铁锭 |
| art/placeholders/cargo_honey_64.png | 64×64 | 3 | 方盒+滴像文件 | 六边形蜂巢6格（1px深缝）+右下蜜滴 |
| art/placeholders/cargo_herbs_64.png | 64×64 | 3 | 像盆栽 | 倒挂草束（顶部捆绳+4根下垂茎） |
| art/placeholders/cargo_fur_64.png | 64×64 | 3 | 棕色信封块 | 横筒卷皮34×14+左端锯齿毛边+腰部皮带 |
| art/placeholders/cargo_generic_64.png | 64×64 | 3 | 箱/信封之间 | 标准木箱（分缝+四角包铁+十字绳） |
| art/placeholders/caravan_badge_32.png | 32×32 | 4 | 空心方框 | 正面驮兽头（竖耳+脸，无框） |
| art/placeholders/panel_emblem_128.png | 128×128 | 4 | 像花窗 | 盾居中+两侧麦穗+盾下天平 |
| ui/panels/kingdom_corner_sprig.png | 64×64 | 4 | 太小太糊 | 纯几何角饰（金直角+铆钉） |
| art/placeholders/minimap_dot_8.png | 8×8 | 4 | 细节画不出 | 6px实心圆+1px深边，无其他 |
| art/placeholders/iconEraGolden.png | 32×32 | 5 | 太阳太简单 | 太阳（直径14）+下方半圈谷穗 |
| art/placeholders/iconIncite.png | 32×32 | 5 | 仅火苗、缺人群 | 火把+下方3小人头（前2后1） |
| art/placeholders/iconSuppress.png | 32×32 | 5 | 交叉线像锁 | 两把交叉短剑（剑身3px、护手柄头可见） |

## 第 3 轮新增 — B 组单位图集 9 张（8 行方向 × N 列帧，单格32）

行序：东、东南、南、西南、西、西北、北、东北；格内四周留 2px 透明，帧间不粘连。

| 文件 | 尺寸 | 帧 | 内容 |
|---|---|---|---|
| art/placeholders/unit_caravan_walk_8dir.png | 128×256 | 4 | 驮兽行走，四腿交替、身体起伏1px |
| art/placeholders/unit_caravan_idle_8dir.png | 64×256 | 2 | 站立呼吸 |
| art/placeholders/unit_caravan_attack_8dir.png | 96×256 | 3 | 低头顶撞→后退→侧闪 |
| art/placeholders/unit_caravan_swim_8dir.png | 128×256 | 4 | 涉水，只露上半身 |
| art/placeholders/unit_caravan_die_8dir.png | 96×256 | 3 | 侧倒→躺平→硬边淡出（无半透明） |
| art/placeholders/unit_caravan_sit_8dir.png | 64×256 | 2 | 卧下休息 |
| art/placeholders/unit_ship_walk_8dir.png | 128×256 | 4 | 商船航行（船身+桅杆+帆） |
| art/placeholders/unit_ship_idle_8dir.png | 64×256 | 2 | 落帆停泊 |
| art/placeholders/unit_ship_sail_8dir.png | 128×256 | 4 | 满帆航行，帆鼓、尾浪1–2px |

## 第 4 轮再修（2026-11-28）— B 组 9 张全部重画，9/9 PASS

针对第三轮单位审核的三类硬问题，重写 `build_units_beast_v3.py` / `build_units_ship.py`（Pillow 程序化），修复点：

1. **8 方向全部独立**：先修复 `draw_cell` 未把格子原点（ox,oy）贯穿、导致 8 行 N 帧全画在同一格互相覆盖的致命 bug；四个对角（东南/西南/西北/东北）改为独立 3/4 造型，头位明确（东南=头在右上、身体朝左下、四腿错位；西南=头在左上；东北/西北为后对角、露后脑勺但头位指示朝向），不再与正南/正北共用。
2. **动作帧齐全**：`swim` 4 帧全不同（身体浮动 0/1/2/1、只露上半身与头、下方 1px 水纹）；`sit` 2 帧呼吸（身体抬高 1px、头微动）；`die` 每行 3 帧（站立→侧倒躺平→硬边抽像素淡出），8 方向躺平头位置各不相同；`attack` 第 7 行补齐 3 帧。
3. **商船不再贴边**：`ship_sail` 尾浪收进格内（侧视尾浪 x 限制在 2–5 / 26–29），所有部件在每格 x2–29、y2–29 内；并区分前向（浅帆、船首翘起）与后向（深帆、船尾），8 方向可辨。
4. **辨识提升**：驮兽鞍袋用深棕 #60422A 两段色块，扣具点 2×2 亮黄点 #CEB068，32px 下清晰可辨。

`tools/audit_units.py` 结果：9 张 `pass_=true`，尺寸全对、色数 5–8（≤12）、`margin_ok=true`、`frame_variety` 达标（walk/swim/sail 每行 3–4、idle/sit 2、attack/die 3）、`distinct_rows=8`。die 淡出沿用硬边间隔抽像素（alpha 仅 0/255），不使用半透明。产物仍只写 `art_incoming/`，未覆盖 `GameResources/`。

## 汇总

- 共 **52 张 PNG**：满版面板 5 张（A 组 kingdom/panel/paper/button + 纸按钮）+ 透明底图标 38 张（C/D/F/G 及 panels 下 2 张装饰）+ B 组单位图集 9 张。
- 校验状态：**52/52 ALL PASS**。其中 43 张 UI/图标已替换 `GameResources/` 并部署（旧图备份 `backups/art_original/20261128/`）；**B 组 9 张仍只在 `art_incoming/`，待你验收后替换 `GameResources/art/units/ce_caravan/` 并重新构建**。
- 统一色板与左上光源贯穿全部产物；无文字、无抗锯齿、无渐变、无半透明。

## 备注与待确认

1. 本批仅生成到 `art_incoming/`，**未覆盖** `GameResources/` 任何文件；替换、备份与构建按文档第 3 节由你确认后执行。
2. 文档第 1 节 B 组单位图集的尺寸列（宽×高）与"8 行 × N 列、每格 32×32"的正文及现有文件相反：现有 `walk_8dir.png` 等为 128×256（宽×高，8 行垂直排列）。批次 2 启动前建议先以现有文件布局为准订正文档。
3. 代码导航实际使用原版 `VanillaSkin` 的 tab 贴图，本目录 `tab_on/tab_off.png` 当前未被 `UIArt` 直接引用；是否启用需你在替换阶段确认。
4. G 组 6 个图标在 `GameResources/` 中无现有文件，本批统一输出到 `art_incoming/art/placeholders/`；若代码实际从其他目录加载，替换前需按加载路径调整。
5. 替换流程仍按文档第 3 节：先备份原图到 `backups/art_original/<日期>/`，再替换 `GameResources/` 并构建验证；当前未执行任何替换。

## 第 5 批（2026-12-02）— 火器与小贴图 20 张，20/20 ALL PASS

依据 `docs/计划书/美术提示词-火器与小贴图_v1.md`，全程 Pillow 程序化构建（非绘图 AI 直出），硬边、左上光源、单图 ≤6 色、alpha 仅 0/255。明细见 `art/icons/firearms/MANIFEST_火器.md`。

- P0 火器与科技线 32×32：`art/icons/firearms/` 8 张（7 火器 + 交叉科技线）
- P1 商队标记 20×20：`art/markers/` 2 张（陆商/海商）
- P2 建筑与贸易：火器坊 32×32 1 张、商路/海运 24×24 2 张
- B 手持层：`items/weapons/w_tech_<id>/` 7 张（由 A 层 Nearest 缩并，紧凑画布）
- P3 投射物沿用原版 `shotgun_bullet`，不自绘。

本批同样只写 `art_incoming/`，未覆盖 `GameResources/`；部署前需与程序确认 P0 加载目录，B 手持层目标路径已钉死。

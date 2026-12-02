# 火器与小贴图 · MANIFEST

- 模组：Classical Economics（WorldBox）
- 依据文档：`docs/计划书/美术提示词-火器与小贴图_v1.md`
- 生产方式：**Pillow 程序化逐像素构建**（非通用绘图 AI 直出），硬边、无抗锯齿、无渐变、无半透明
- 日期：2026-12-02
- 状态：**20/20 ALL PASS**，全部仅写入 `art_incoming/`，未覆盖 `GameResources/`

## 风格决策（用户确认）

- 全部硬边平涂，alpha 仅取 0/255；无渐变、无投影、无发光、无抖动、无噪点。
- 统一**左上单一光源**：左上边缘高光、右下边缘暗部，右侧与底部不出现高光。
- 外轮廓为 1px 连续深色（OL），不断线。
- 每张图颜色数 ≤ 6；透明底、无文字、无背景场景。
- 图标默认无底座；同批枪管长度、木色、黄铜位置成体系。

## 全局调色板（单张只取其中 ≤6 色）

| 名称 | RGBA | HEX | 用途 |
|---|---|---|---|
| OL | (26,21,18,255) | #1A1512 | 外轮廓 |
| IRON | (110,116,128,255) | #6E7480 | 铁/枪管/金属 |
| IRON_DK | (58,63,71,255) | #3A3F47 | 暗铁/一切阴影 |
| WOOD | (122,82,48,255) | #7A5230 | 木托/木车/船身 |
| BRASS | (198,158,92,255) | #C69E5C | 黄铜/高光/金币 |
| CREAM | (232,224,200,255) | #E8E0C8 | 麻袋/奶油帆 |
| STONE | (122,120,112,255) | #7A7870 | 石基/烟 |
| EMBER | (168,40,36,255) | #A82824 | 余烬/窗光/火绳 |
| LANE | (96,112,184,255) | #6070B8 | 海运蓝紫虚线 |

## P0 — 火器与科技线图标（32×32，8 张）

目录：`art/icons/firearms/`

| 文件 | 内容 | 色数 | 四边透明 | 校验 |
|---|---|---|---|---|
| icon_tech_hand_cannon.png | 手炮（短粗铁管+木杆，无机构） | 5 | 是 | PASS |
| icon_tech_arquebus.png | 火绳枪（S 形夹+燃烧火绳） | 6 | 是 | PASS |
| icon_tech_long_musket.png | 长管火绳枪（双黄铜箍+通条） | 6 | 是 | PASS |
| icon_tech_pistol.png | 燧发手枪（握把下垂） | 5 | 是 | PASS |
| icon_tech_flintlock.png | 燧发枪（击锤/火镰/药池/扳机护圈） | 5 | 是 | PASS |
| icon_tech_carbine.png | 卡宾枪（短粗，骑兵用） | 5 | 是 | PASS |
| icon_tech_rifle.png | 线膛枪（最纤细，准星+照门） | 5 | 是 | PASS |
| icon_tech_branch.png | 军械科技线（交叉 X） | 4 | 是 | PASS |

精细化要点：木托带斜切枪尾与收窄握把腕；枪管顶部黄铜高光、底部暗铁；黄铜箍、枪口、准星、照门、扳机护圈等部件独立可辨。

## P1 — 商队标记（20×20，2 张）

目录：`art/markers/`

| 文件 | 内容 | 色数 | 校验 |
|---|---|---|---|
| caravan_marker.png | 两轮木车+桶+麻袋，桶上铜币 | 5 | PASS |
| caravan_marker_sea.png | 单桅商船，奶油帆+铜币+顶旗 | 6 | PASS |

## P2 — 建筑与贸易图标（3 张）

| 文件 | 目录 | 尺寸 | 内容 | 色数 | 校验 |
|---|---|---|---|---|---|
| icon_arsenal_workshop.png | art/icons/industry/ | 32×32 | 石基+木墙+屋顶+烟囱烟+铁栏窗余烬光+黄铜砧招牌 | 6 | PASS |
| section_route.png | art/icons/trade/ | 24×24 | 小车→金币，2px 金色虚线对角 | 5 | PASS |
| section_sea.png | art/icons/trade/ | 24×24 | 小帆船+蓝紫虚线海路 | 4 | PASS |

## B — 手持层（7 张，由 A 层 Nearest 缩并）

目录：`items/weapons/w_tech_<id>/<id>.png`（对应目标 `GameResources/items/weapons/...`）

| 目录/文件 | 尺寸(px) | 色数 | 说明 |
|---|---|---|---|
| w_tech_hand_cannon/tech_hand_cannon.png | 11×4 | 5 | 紧凑画布 |
| w_tech_arquebus/tech_arquebus.png | 11×6 | 5 | 紧凑画布 |
| w_tech_long_musket/tech_long_musket.png | 12×6 | 5 | 紧凑画布 |
| w_tech_pistol/tech_pistol.png | 9×7 | 4 | 紧凑画布 |
| w_tech_flintlock/tech_flintlock.png | 11×5 | 5 | 紧凑画布 |
| w_tech_carbine/tech_carbine.png | 10×5 | 5 | 紧凑画布 |
| w_tech_rifle/tech_rifle.png | 12×6 | 4 | 紧凑画布 |

处理流程：A 层 getbbox 裁内容 → 按目标长边 9~12 Nearest 缩 → 黄铜并入铁、余烬并入暗铁（保留轮廓+木/铁/暗铁三色阶）→ 迭代去孤立噪点 → 枪口最右列金属像素补 1px 黄铜亮边、握把端实心 → 再 getbbox 输出紧凑画布。手持层不要求四边透明（与原版 4×9 等武器贴图一致，握持锚点由引擎决定）。无图时引擎自动回落 clone 的弓贴图，不会黑块/崩溃。

## 构建与审计脚本

| 脚本 | 作用 |
|---|---|
| art/icons/firearms/build_firearms.py | P0 八张构建 |
| art/icons/firearms/build_handheld.py | B 手持层缩并 |
| art/icons/trade/build_extras.py | P1/P2 五张构建 |
| art/icons/firearms/audit_firearms_all.py | 20 张统一审计 |
| art/icons/firearms/make_preview.py | P0 4x/16px 检查图 |
| art/icons/firearms/make_preview_handheld.py | B 手持层检查图 |
| art/icons/trade/make_preview_extras.py | P1/P2 检查图 |

检查图：`check_firearms_4x.png`、`check_firearms_16px.png`、`check_handheld.png`、`art/icons/trade/check_extras.png`。

## 验收核对（对应文档 §8）

- [x] 缩到 16px 仍可辨（各枪枪管长度/机构差异保留）
- [x] P0/P1/P2 四边 ≥1px 全透明，无白底/黑底/棋盘格
- [x] 仅左上受光，右侧与底部无高光
- [x] 单图颜色数 ≤6，硬 alpha 无混色
- [x] 外轮廓为 1px 连续深色
- [x] 同批枪管长度、木色、黄铜位置成体系

## 待确认与部署

1. 本批仅生成到 `art_incoming/`，**未覆盖** `GameResources/`。
2. 部署时按文档先备份原图到 `backups/art_original/<日期>/`，再按上表目标路径替换并重新构建。
3. P0 图标在 `GameResources/` 的实际加载目录需与程序确认后再映射；B 手持层目标路径已钉死为 `items/weapons/w_tech_<id>/`。
4. P3 投射物 `musket_ball.png` 按既定决策沿用原版 `shotgun_bullet`，本批不自绘。

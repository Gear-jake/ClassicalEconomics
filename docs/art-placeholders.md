# 美术资源与占位符清单

- GameResources/art/units/ce_caravan/ ：我自绘的商队生物（8 方向像素图）
- GameResources/art/placeholders/ ：占位符，请同名同尺寸重画后覆盖

## 一、自绘商队生物

| 文件 | 尺寸 | 说明 |
|---|---|---|
| walk_8dir.png | 256x128 | 8 方向 x 4 帧，每格 32x32；行序：东、东南、南、西南、西、西北、北、东北 |
| idle_8dir.png | 128x128 | 8 方向 x 2 帧 |
| attack_8dir.png | 96x128 | 8 方向 x 3 帧 |
| swim_8dir.png | 128x128 | 8 方向 x 4 帧 |
| portrait_64.png | 64x64 | 头像 |
| path_icon_32.png | 32x32 | 地图与列表图标 |

配色：骡体 #A87C4A / 暗部 #7A5A32 / 亮部 #CCA26C / 鞍袋 #60422A / 扣具 #CEB068

## 二、占位符（请替换）

| 文件 | 尺寸 | 用途 | 备注 |
|---|---|---|---|
| unit_caravan_walk_8dir.png | 128x256 | 商队 walk 8向 | 32px/格 4x8 格 |
| unit_caravan_idle_8dir.png | 64x256 | 商队 idle 8向 | 32px/格 2x8 格 |
| unit_caravan_attack_8dir.png | 96x256 | 商队 attack 8向 | 32px/格 3x8 格 |
| unit_caravan_swim_8dir.png | 128x256 | 商队 swim 8向 | 32px/格 4x8 格 |
| unit_caravan_die_8dir.png | 96x256 | 商队 die 8向 | 32px/格 3x8 格 |
| unit_caravan_sit_8dir.png | 64x256 | 商队 sit 8向 | 32px/格 2x8 格 |
| unit_ship_walk_8dir.png | 128x256 | 商船 walk 8向 | 32px/格 4x8 格 |
| unit_ship_idle_8dir.png | 64x256 | 商船 idle 8向 | 32px/格 2x8 格 |
| unit_ship_sail_8dir.png | 128x256 | 商船 sail 8向 | 32px/格 4x8 格 |
| cargo_beer_64.png | 64x64 | 麦酒 | 货物图标  |
| cargo_pottery_64.png | 64x64 | 陶器 | 货物图标  |
| cargo_ironware_64.png | 64x64 | 铁器 | 货物图标  |
| cargo_textile_64.png | 64x64 | 织物 | 货物图标  |
| cargo_honey_64.png | 64x64 | 蜂蜜 | 货物图标  |
| cargo_herbs_64.png | 64x64 | 草药 | 货物图标  |
| cargo_fur_64.png | 64x64 | 皮毛 | 货物图标  |
| cargo_spice_64.png | 64x64 | 香料 | 货物图标  |
| cargo_generic_64.png | 64x64 | 杂货 | 货物图标  |
| nav_overview_32.png | 32x32 | 概览 | 导航  |
| nav_econ_32.png | 32x32 | 经济 | 导航  |
| nav_city_32.png | 32x32 | 城市 | 导航  |
| nav_pop_32.png | 32x32 | 人口 | 导航  |
| nav_policy_32.png | 32x32 | 政策 | 导航  |
| nav_military_32.png | 32x32 | 军事 | 导航  |
| nav_diplo_32.png | 32x32 | 外交 | 导航  |
| section_caravan_24.png | 24x24 | 商队 | 分节  |
| section_market_24.png | 24x24 | 市场 | 分节  |
| section_treasury_24.png | 24x24 | 财政 | 分节  |
| section_specialty_24.png | 24x24 | 特产 | 分节  |
| section_route_24.png | 24x24 | 路线 | 分节  |
| section_cargo_24.png | 24x24 | 货物 | 分节  |
| panel_emblem_128.png | 128x128 | 面板徽章 | 标题左侧  |
| route_marker_48.png | 48x48 | 路线节点 | 陆/海  |
| caravan_badge_32.png | 32x32 | 商队徽记 | 地图标记  |
| minimap_dot_8.png | 8x8 | 点 | 小地图  |
| portrait_frame_72.png | 72x72 | 头像框 | 人物  |
| stamp_cargo_96.png | 96x96 | 货运章 | 票据  |

## 三、约定

1. 同名同尺寸覆盖即可，代码无需改动。
2. 8 方向图集行序固定：东、东南、南、西南、西、西北、北、东北。
3. 单格 32x32，图形内缩 2px，避免相邻帧粘连。
4. PNG 带透明通道，颜色 4-6 色，贴合原版像素风。
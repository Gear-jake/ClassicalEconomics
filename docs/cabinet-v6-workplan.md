# 新内阁 v6 分工与进度（2026-11-29）

> 用户拍板：**B 方案**——整套重写；交互要求是**认领国家后整块 UI 从屏幕左侧滑入，直接开始扮演**。

## 一、文件边界（各管一块，互不覆盖）

| 文件 | 负责 | 状态 |
|---|---|---|
| UI/CabinetV6Window.cs | 窗口骨架：滑入动画、显式外框、顶部数据条、左导航六项、纸本两页容器、行/按钮辅助 | ✅ 已落地 |
| UI/CabinetV6Window.Pages.cs | 六页内容：御前 / 仓库 / 经济 / 法令 / 军队 / 外交 | ✅ 首版（每页已接真数据） |
| UI/NationPickWindow.cs | 认领成功 → OpenForRoleplay()（唯一入口） | ✅ 已接 |
| UI/SideBar.cs | 删除「内阁」「王国面板」两个入口 | ✅ 已删 |
| UI/VanillaRows.cs | 克隆原版城市行/单位行（反射调 show） | ✅ 已建，待接页面 |

## 二、页面数据来源（全部可追溯）

| 页 | 数据 | 来源 |
|---|---|---|
| 御前 | 收入/支出/净额、金库、城市数、人口、物价、商队 | NationEngine / CityTreasury / MerchantUnits / PriceLevel |
| 仓库 | 逐城人口与城库金币、特产库存 | CityTreasury / CityEconomy（原版 CityStorage 是 internal，读不到，已在页内注明） |
| 经济 | 8 种特产价、物价指数、商队到站/损耗、城邦公债 | SpecialtyCatalog / PriceLevel / MerchantUnits / CityBond |
| 法令 | 救济/庆典冷却与按钮、6 条国策档位与年费、槽位 | NationEngine.TryEmergencyRelief/TryFestival/Policy* |
| 军队 | 军团数、统领 | World.world.armies |
| 外交 | 各国城市数与交战状态 | World.world.kingdoms + Kingdom.isEnemy |

## 三、第二批（已完成 2026-11-29）

1. ✅ **仓库页接 VanillaRows.CityRow**：每城一行原版元件（头像/旗帜/人口/军队/地块/忠诚度），最多 8 行 + 提示；克隆失败回退自绘行；
2. ✅ **御前页补君主行**：VanillaRows.UnitRow 克隆原版国王行（76 高）；
3. ✅ **仓库页补可建建筑**：市集 / 粮仓按钮，走 NationEngine.TryBuild（原版放置、无工期），资产未就绪时给提示；
4. ✅ **法令页补国策按钮**：未启用→「启用」、未满档→「升档」、满档→「停用」，全走 NationEngine.EnablePolicy/DisablePolicy（含槽位与费用校验）；
5. ✅ **外交页补目标国详情**：目标国名/城市数/关系 + 赠礼 200 金（LedgerTransfer 玩家库→对方国库）+ 镜头移到该国首都；
6. ✅ 视觉收尾：中缝阴影 + 亮边、朱印式按钮（诏令用，54 圆 + 两行字）、页脚「第 N 页 / 共 6 页」。

## 四、验收

- [ ] 认领国家后内阁从左侧滑入，可切六页；
- [ ] 每页数字与自己的数据源一致（可与王国面板对照）；
- [ ] 城市/国王行与游戏内原版长得一模一样；
- [ ] 关掉再开不残留、不重复。
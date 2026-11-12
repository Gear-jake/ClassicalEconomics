# W6 · 侧栏式 UI（右侧竖列按钮条）2026-10-18

> 用户 2026-10-16 提出，2026-10-18 实现。原话：「把现在分散的入口（工具栏图标 + HUD + 各悬浮窗）
> 收敛成屏幕右侧的一条竖列按钮条」，并给出三条语义：
> ① 第一次点某按钮 ⇒ 打开对应面板；再点同一个 ⇒ 收回（toggle）；
> ② 已打开 A 时点 B ⇒ 直接切换成 B（不叠加、不留 A、不用先关 A）；③ 竖列贴屏幕右侧。

## 一、契约（已门禁化）

| # | 契约 | 落点 |
|---|---|---|
| 1 | 同一时刻**至多一个**面板可见（互斥） | `SideBar.ShowPanel` 先 `HideAllInternal()` 再 `w.Show()` |
| 2 | 按钮高亮 = 当前打开的面板 | `RefreshHighlight()`：`IsOpen` ⇒ `StateButton.OnColor`，否则 `OffColor` |
| 3 | 关闭后取消高亮（**含 X / Esc 关掉时**） | `FloatingWindow.Hide()` → `SideBar.NotifyClosed(this)` 回流 |
| 4 | 键盘 / 工具栏与点击**等价**（一条路径） | 全部走 `SideBar.TogglePanel(id)`；工具栏按钮与侧栏按钮同一个入口 |
| 5 | 可见状态由**一个**入口维护 | `SideBar._current` 是唯一状态源；`EconomyUI` 不再持有面板状态 |

## 二、实现

`UI/SideBar.cs`（新）：
- `enum SideBarPanel { None, Hud, Cabinet, RichList, Events, NationPick }`；
- 右侧竖列：`anchorMin/anchorMax/pivot = (1, 0.5)`，`anchoredPosition.x = -RightMargin`，自上而下 5 项；
- `TogglePanel` / `ShowPanel` / `HideAll` / `NotifyClosed` / `IsOpen` / `EnsureBuilt` / `Clear`；
- 切换期间 `_switching = true`：面板 `Hide()` 的**回流不响应**，避免"切换 → 回流 → 状态抖动"；
- `EnsureBuilt()` 幂等且自愈：世界重载后 `Clear()` 销毁了侧栏，`RefreshOverview` 里会重建（仅在丢失或 `ui_scale` 变化时真正重建）。

接线（单一入口）：
- `UI/EconomyUI.cs`：HUD / 富豪榜 / 事件流 / 国家选择器的工具栏按钮 → `SideBar.TogglePanel(...)`；
  `StateButton.Mark(..., () => SideBar.IsOpen(...))`；`Initialize` 里 `SideBar.EnsureBuilt()`；世界卸载 `SideBar.Clear()`；
- `UI/FloatingWindow.cs`：`Hide()` → `SideBar.NotifyClosed(this)`；
- `Core/KingdomWindowIntegration.cs` + `UI/NationPickWindow.cs`：**内阁入口**（快捷键 K / 国家列表行 / 「打开内阁」按钮）全部改走 `SideBar.ShowPanel(SideBarPanel.Cabinet)`；
  - 【1-C 更正】这里原先写的是"快捷键 B"——**B 从来没有实现过**（全仓键盘钩子只有 `EconomyModMain` 里那一个键）。默认键由 `G` 改为 `K`，原因是 719 原版把 `G` 绑给了 `control_unit`（进入"操控单位"），按 G 会同时触发原版动作；719 的空闲字母只剩 B/I/J/K/L，其中 B 被 Supower、L 被 avbsConfigurations 占用 ⇒ 取 K。
- `Services/ConfigCallbacks.cs`：`ui_scale` 变化 → `SideBar.EnsureBuilt()` 重建。

**不在范围**（用户 2026-10-16 拍板）：城市面板 / 王国面板 —— 跟随原版窗口自动出现，硬塞进侧栏会与这条契约冲突。

## 三、门禁

`tools/Test-SideBar.ps1`（**11 变异 RED**，每条变异都因自己的断言而红）：

| 变异 | 断言 |
|---|---|
| `showpanel-no-mutual-exclusion` | `showpanel-must-hide-before-show`（先关再开，顺序敏感） |
| `toggle-no-close` | `toggle-must-close-on-second-click` |
| `anchor-left` | `sidebar-must-anchor-right`（右侧锚点三条：anchorMin/anchorMax/pivot） |
| `no-highlight-on-external-close` | `notifyclosed-must-refresh-highlight` |
| `hide-does-not-notify` | `floatingwindow-hide-must-notify-sidebar` |
| `no-switching-guard` | `notifyclosed-must-be-guarded` |
| `panel-direct-toggle` | `panels-must-not-be-toggled-directly` |
| `state-button-reads-panel` | `state-button-must-read-sidebar` |
| `cabinet-entry-bypasses-sidebar` | `cabinet-entry-must-route-through-sidebar` |
| `no-clear-on-unload` | `sidebar-must-be-cleared-on-world-unload` |
| `locale-key-missing` | 六语言短标签齐备 |

**顺带修的两道旧门禁**（契约有意变更，断言随之更新，意图不变）：
- `Test-CabinetEntry`：`hotkey-must-still-open-the-cabinet` / `nation-picker-must-still-open-the-cabinet`
  → 仍断言"入口能打开内阁"，但改判**侧栏这条唯一路径**（容错 `UI.` 前缀）；
- `Test-NationPlay`：`integration entry must open the cabinet` 同上。

## 四、验证

- `BUILD_OK 515072`、`error CS 0`、门禁 **91/91 全绿**；
- 部署重启后日志：`[ClassicalEconomics] W6 侧栏已构建：右侧竖列 5 项（互斥 + toggle + 高亮）`
  + `补丁安装完成 10/0/10` + `世界就绪锚点` + `error CS 0` + 崩溃 0 + 异常 0 + `missing text 0`。

**【未验证】** 画面观感（位置是否贴右、按钮是否重叠原版 UI、字号是否合适）—— 我无法截图，需要你进游戏看一眼。

## 五、过程中的两个真实教训

1. **失败路径也会写文件**：一次 `Edit-File` 因路径不存在抛异常后，`WriteAllText($p, $null)` 在仓库根目录留下一个
   **0 字节幽灵文件** `KingdomWindowIntegration.cs`，被部署脚本的"逐文件比对"抓出来（`DEPLOY_RED: 1 of 79 differ`）。
   已删除；教训是**写入前先判空**，别让异常路径落盘。
2. **PowerShell 字符串里的 ASCII 双引号**：`"...「当前面板」..."` 写成 ASCII 引号会让整段脚本解析失败（未执行任何一行），
   必须用「」或 `”`。同类坑第二次踩到（上次是 locale JSON）。
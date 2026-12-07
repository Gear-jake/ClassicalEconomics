# 第四轮验证 · 结果（2026-12-08 03:50）

## 结论：四项验证全部无法进行（同一阻塞点），未拍 14 张。

## 环境已打通的部分
- 窗口稳定拿到 **2560×1440 客户区**：`art_promo/_v2tools/place.ps1 -CX 2560 -CY 1440` 会被游戏按 1.25 倍回改（1281×720 / 2048×1152），
  但用 `art_promo/_v2tools/szprobe.ps1 -CX 2560 -CY 1440`（SetWindowPos，**不调用 SetForegroundWindow**）可稳定停在 2560×1440，dpi=96，win=-11,-1559,2565,-80，origin=-3,-1528。
- 截图：`cap2.ps1 -mode copy`（默认 print 会把标题栏算进来、且裁掉底部 31px，不能用）。
- 输入：`drive2.ps1` 正常；ESC/空格/地图点击/王国面板「内阁」按钮都有效。

## 阻塞点（证据）
1. 点击王国面板右上「内阁」→ 左侧 6 项竖栏出现（御前/仓库/经济/法令/军队/外交），见 `V1-rail-6-items.png`。
2. 点第 5 项「军队」→ 纸本页打开，标题「军队」，右上「第 5 页 / 共 6」，正文只有一行 **「尚未认领国家」**，两栏全空。见 `V1-army-page-no-nation.png`。
3. 纸本页 6 页全部依赖 `NationEngine.NationKingdomId != 0`；`CabinetRailWindow.CurrentKingdom()` 返回 null 就是这一行字。
4. 认领路径全部失效：
   - 悬停国家按 **C**（`KingdomWindowIntegration.TryHotkeyOpen`）：要求 `UnrestConfig.NationPlayEnabled` 且 `!World.world.isBusyWithUI()`；纸本页开着 ⇒ isBusyWithUI 恒真。
   - 悬停国家按 **L**（`NationPickMode`）：该组件只在点过右侧栏「选国家」后才创建，本次会话从未创建。
   - `runtime.log` 里 **零条** `[扮演]` / 认领记录，证实两步都没进入。
5. 纸本页与王国面板都有「点击不响应」现象：同一坐标有时命中有时不命中（侧栏某项 03:27 命中、03:34 同坐标不命中），
   且纸本页右上 ✕ 连点 3 次关不掉。这是第二个问题（uGUI 命中不稳定），会直接卡住「点第 5 项 → 看四栏」这条链路。

## 需要的处置（不在我的权限内）
- 确认本局配置 `nation_play_enabled` 是否被存档覆盖成 false（default_config.json 里默认 true）；
- 或换一局**已认领国家**的存档/手动认领一次后再让我复验；
- 侧栏/纸本页点击命中不稳，需 lead 判断是否是已知缺陷。
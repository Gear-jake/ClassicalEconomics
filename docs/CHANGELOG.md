# 变更日志索引

各版本详细变更见对应文件。版本号取 `mod.json` 的 `version` 字段。

| 版本 | 日期 | 主题 | 文件 |
|---|---|---|---|
| 2.3.0beta | 2026-10-18 | 侧栏式 UI（W6）+ 内阁经济线（R5）+ 性能优化 + 只留一条叛乱路径 + 煽动收窄 | [CHANGELOG_v2.3.0.md](CHANGELOG_v2.3.0.md) |
| 2.2.0 | 2026-10-13 | 存档/读档重写：`finishingUpLoading` 锚点 + 世界 id 双通道 | [CHANGELOG_v2.2.0.md](CHANGELOG_v2.2.0.md) |
| 2.0.0 | 2026-10-10 | 经济重构第一版（金库/市场/基尼/周期） | [CHANGELOG_v2.0.0.md](CHANGELOG_v2.0.0.md) |

## 口径说明（避免文档之间互相矛盾）

- **事件数**：以 `events.json` 的实际条数为唯一口径 —— 当前 **346** 条。
  `mod.json` / `README.md` / `README_en.md` 三处必须与它一致（2026-10-18 修掉了 `README_en.md` 里残留的 78）。
- **设置项**：以「玩家可见的设置项 = 10 个」为口径（2026-10-16 用户要求精简）；
  其余为内部调参，不暴露在设置界面。
- **叛乱路径**：全项目**只有一条**能引发叛乱（基尼过高满 10 年 → `UnrestEngine.TriggerUnrest`），
  由 `tools/Test-SingleRebellionPath.ps1` 守护；「煽动」权能只加动荡特质，不引发叛乱。

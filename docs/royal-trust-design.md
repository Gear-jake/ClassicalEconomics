# 国王信任度（宰相玩法）设计稿

> 状态：设计待批（未实现）
> 定位：我们是宰相，不是经济大臣。钱、粮、城建、外事都归我们做，但权力来自国王的信任。

---

## 0. 金币守恒审计（先回答“有没有金币凭空消失”）

审计范围：本模组全部 takeResource("gold") / addMoney(±) / LedgerTransfer 调用点。

结论：有 3 处真实流出（sink），其中 2 处是设计内的，1 处需要逐个调用点确认。

| # | 位置 | 行为 | 性质 | 处理建议 |
|---|---|---|---|---|
| 1 | Core/DisasterEngine.cs:113 | 灾害 city.takeResource("gold", loss) | 真实流出（灾害烧钱） | 保留，写进年度审计 |
| 2 | Core/EconomyCycleModulator.cs:300 | 衰退期 actor.addMoney(-evap) 通缩抽水 | 真实流出（货币蒸发） | 保留（周期核心），进审计 |
| 3 | Core/GameHelpers.cs:482 DeductCoins | 从单位扣钱 | 取决于调用方：扣完不给对手方就是流出 | 逐个调用点核对 |

其余 addMoney 都是转移（税收集合、工资、遗产、救济），有对手方，不算漏损。

建议：给 Ledger 增加 FlowKind.Sink，把 1/2 记成 Kingdom -> Sink 的过账，
这样年度审计能算出“本年蒸发/损毁 X 金”，钱去哪了不再靠猜。

---

## 1. 数值模型

信任值 Trust ∈ [0,100]，初值 50（标准难度）。

五档：

| 区间 | 档位 | 效果 |
|---|---|---|
| 80-100 | 心腹 | 可劝谏（花 15 信任让国王采纳一次：改税率/停战/废律条）；国策槽 +1 |
| 60-79 | 倚重 | 可请求紧急拨款（一次性国库注资，需还）；税率上限 40% |
| 40-59 | 平常 | 正常；税率上限 30% |
| 20-39 | 冷淡 | 税率上限 15%；禁宣战；律条颁布需批准（费用 x1.5） |
| 0-19 | 疑相 | 任一恶化事件触发罢相（强退扮演 + 30 年冷却） |

难度倍率（RoyalTrustDifficulty）：

| 难度 | 上涨 | 下跌 | 王命期限 | 罢相阈值 |
|---|---|---|---|---|
| 0 宽松 | x1.5 | x0.6 | 基准 +5 年 | <=10 |
| 1 标准 | x1.0 | x1.0 | 基准 | <=19 |
| 2 严厉 | x0.7 | x1.4 | 基准 -3 年 | <=25 |

总开关 RoyalTrustEnabled=false：不计算、不下王命、不罢相（完全回到当前行为）。

---

## 2. 涨跌规则（每条都有可观测判据）

| 事件 | 判据 | 信任变化 |
|---|---|---|
| 国库盈余 | 年末 LastIncome - LastExpense > 0 | +3（连续 3 年 x2） |
| 国库赤字 | 同上 < 0 | -4 |
| 国库见底 | Treasury < 年支出 | -8 |
| 稳定度上升 | GetKingdomStability 同比 +5 | +4 |
| 民怨高企 | CabinetPressure.Get(k) > 60 | -6 |
| 战争获胜 | 我方参战 War 结束且 winner 为我 | +12 |
| 战败/丢城 | 城市易主离我 或 War 败 | -12 |
| 完成王命 | 见第 3 节 | +20 |
| 王命超期 | 见第 3 节 | -20 |
| 拒绝王命 | 玩家点拒绝 | -15 |
| 性格不合 | 贪婪王 且 当年做过济贫/庆典 | -3 |
| 性格相合 | 诚实王 且 当年无贪腐事件 | +2 |

所有变化乘难度倍率后 clamp 到 [0,100]。

---

## 3. 王命（Royal Directive）

- 每 8-12 年（受难度调整）下发一条；同一时间只有 1 条。
- 目标由国王性格（RulerEngine 读原版 traits）决定：

| 性格 | 王命模板 | 完成判据 |
|---|---|---|
| 贪婪 greedy | 三年内国库达 当前 x1.5 | 年末 Treasury >= 目标 |
| 好战 ambitious/aggressive | 夺下与我接壤的某城 | 该城 kingdom == 我 |
| 仁厚 honest/content | 稳定度 >= 80 且民怨 < 40 | 年末两项达标 |
| 睿智 wise | 通商协定数 >= 2 且国库净增 | 年末判定 |

- 玩家可：接受 / 请求延期（-5，最多一次）/ 拒绝（-15）
- 超期未完成：-20；严厉难度额外罚金（国库扣 5%）。
- 完成：+20，并给一次性奖励（国库/稳定度/国策槽三选一，按性格）。

---

## 4. 权限门控（信任的真实手感）

| 系统 | 门控方式 |
|---|---|
| 税率（全国/逐城） | 上限按档位（40/30/15%），超限按钮禁用并提示“国王不同意” |
| 宣战 | 信任 < 40 直接禁用；40-59 需二次确认且 -5 信任 |
| 结盟/通商 | 不受信任限制（外交不在信任管辖内） |
| 律条颁布 | 信任 < 40 时费用 x1.5 |
| 国策槽 | 信任 >= 80 时 +1 槽 |
| 紧急拨款 | 信任 >= 60 可借（记一笔国债，CityBond 那条线已有） |

---

## 5. 罢相（失败结局）

触发条件（全部满足）：Trust <= 罢相阈值，且当年发生任一：国库见底 / 丢城 / 民怨 > 80。

结果：弹“国王罢免了你”横幅（复用 NationDeathBanner 样式），强制 ExitRoleplay，进入 30 年冷却（复用 _hasEverClaimed 冷却机制）。

---

## 6. 状态与存档

- TrustEngine 静态状态：Trust、LastDirective{Kind,TargetValue,DeadlineYear,Accepted}、ConsecutiveSurplus。
- 存档：SaveEnvelope 新节 rb_trust（ISaveSection，版本 1）。
- 重置：EconomyModMain 重置序列 + AnnualDispatcher.Reset。

---

## 7. 接入点（全部已有系统，不新造）

| 用途 | 现有入口 |
|---|---|
| 年末收支 | NationEngine.LastIncome / LastExpense（已修好真实支出） |
| 稳定/民怨 | StabilityEngine.GetKingdomStability、CabinetPressure.Get |
| 战争结果 | World.world.wars（getWar / hasWars） |
| 城市易主 | WorldNewsWatcher 的城市快照（已有） |
| 性格 | RulerEngine（贪婪/欺诈/诚实/雄心/睿智） |
| 金库 | NationTreasury（含年度入/出账计数） |
| 存档 | SaveEnvelope |
| 大横幅 | NationDeathBanner |

---

## 8. Agent 分工（实现阶段）

| Agent | 范围（互不重叠） | 交付 | 依赖 |
|---|---|---|---|
| trust-core | Core/Trust/TrustEngine.cs、Core/Trust/RoyalDirective.cs、存档节注册 | 数值、涨跌、王命状态机、存档节 | 无 |
| trust-ui | UI/CabinetPaperWindow.cs（御前页信任行）、UI/TrustWidgets.cs（新） | 信任条 + 五档标签 + 王命卡片 + 拒绝/延期按钮 | 依赖 trust-core 接口签名 |
| gate-hooks | Core/NationEngine.cs（税率上限）、外交页禁战 | 权限门控 | 依赖 trust-core |
| ledger-audit | Core/Treasury/LedgerTransfer.cs（加 Sink）、Core/DisasterEngine.cs、Core/EconomyCycleModulator.cs | 金币流出审计（第 0 节） | 无，可并行 |

约定：trust-core 先产出接口（TrustEngine.Score / TrySpendTrust(int) / Directive 结构），其余才能并行；
trust-ui 与 gate-hooks 都会摸 CabinetPaperWindow，必须串行（先 UI 后门控），或让门控只暴露能力查询。
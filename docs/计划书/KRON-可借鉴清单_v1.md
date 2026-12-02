# Kron 拆解：我们能拿什么

> 研究对象：D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3842905006（GUID KAKAOZ_WORLDBOX_KRON，作者 kakaoz，v0.1.144，149 个 C# 文件，mod.json 自报 ai_assisted）
> 对照对象：本仓库 ClassicalEconomics（v2.3.5 基线）
> 方法：五路并行通读 + 关键文件本机复核；结论均带 文件:行号。

## 结论先行

1. Kron 在价格形成、账本守恒、年度审计、国内贸易结算这四件上并不比我们强，多数是同一思路的另一种写法，回头抄是负收益。
2. 它真正有、我们没有的只有四样：跨国贸易的完整结算栈、消亡实体的账目归档、「为什么没成交」的可诊断性、28 处原版空引用的防崩目录。
3. 最该先动的不是贸易，是归档与诊断：两者都是加法，一天级，不动平衡，且能让年度审计的差额第一次变成可信信号。

## 一、Kron 速写

- 单一入口：DontDestroyOnLoad 的 ICBMRuntime 协程等 AssetManager 全部就绪，注册自定义资产，再反射遍历程序集逐类 Patch（ModClass.cs:44-103）。资产注册不满 10/10 直接抛异常，整个模组不初始化（ModClass.cs:66-67）。
- 一条固定顺序的每帧驱动链（MilitaryController.cs:180-271）：经济 → 制裁 → 载具生产 → 武力展示 → 载具 → 列强外交 → 联合国 → 退盟 → 枪械 → 设施 → 生产 → 导弹 → 校验；Bridge.IsPaused() 与 SmoothLoader.isLoading() 时直接 return。
- 数据四层：世界 map_stats.custom_data（市场/审计/UN）、王国 kingdom.data（余额/科技/石油/弹药）、建筑 building.data（计时/货舱）、单位 actor.data（燃料/相位）。
- 自印货币 Kron（1K = 100 分，建国金 3000K），完全不碰原版金币：全库 grep kingdom.gold 与 addGold 命中 0；原生资源只当商品库存读写。
- 节奏全是游戏秒不是年：收入 60s、报价 60s、国扫描 5s、快照 1s 轮一国、撮合 max(0.25, 10/国数)s。我们做年度结算要自己映射。

## 二、我们已经更好或等价的部分（别回头抄）

| 维度 | 我们（已实现） | Kron | 判断 |
| --- | --- | --- | --- |
| 单品价格 | LocalMarket：需求/供给的弹性幂 × 基础价，指数平滑 + 上下限钳制 | KronPolicy.NextPrice：基准 + 供需压力 × 系数，单步 ≤5%，上下限 0.5~2 倍基准 | 等价；它多一条「无供需时不漂移」，值得补 |
| 宏观物价 | PriceLevel：CPI = M/Y，平滑 0.2，钳 0.5-3.0 | 无宏观指数，只有单品价 | 我们的更完整 |
| 账本 | 五本账 + LedgerTransfer（付=收）+ RecordSink + AnnualAudit（期末=期初+铸币-销毁，报差额） | KronEconomicAudit 同一恒等式 + identity_delta | 等价；我们按年、它按秒 |
| 贸易 | NationalMarket：国内城际特产流通 + 城市金库结算（明确禁跨国） | 跨国双边成交 + 原子结算 | 它多的是跨王国这一维 |
| 面板 | 原版 ScrollWindow 壳 + 内阁页 | 原版壳 + 自建 Canvas + 池化 | 各有取舍，见 P1-8 |

## 三、真正值得搬的（按性价比排序）

### P0-1 消亡实体的账目归档（半天，纯加法）

- 证据：KronEconomicAudit.Retire（KronEconomicAudit.cs:27）把亡国余额并入世界归档（DepartedBalance / DepartedNations），否则世界级恒等式差额为负；KronEconomy.Flush（KronEconomy.cs:195-205）保存时剔除已死王国并把账转进归档。
- 我们的风险：AnnualAudit 的 closing 是对现存持有者求和，本年消失的王国（灭国、合流、继承）若没在等式里交代，residual 会漂，而我们会把漂当成 bug 去查。
- 落点：AnnualAudit 加一项「流失（本年消失实体带走的余额）」，或等价地把亡国余额并入世界归档再对账。验收标准很硬：连跑三年 residual 恒为 0。

### P0-2 「为什么没成交」的可诊断性（一天，纯加法）

- 证据：KronAuditPolicy.cs:7 定义十四种自动交易封锁原因；KronEconomicAudit.Pass 是 IDisposable（KronEconomicAudit.cs:51-57），把一次撮合做成一个 using 作用域，Dispose 时把成功/对数/原因位掩码一次性记进审计；KronMarket.ViewLimits（KronMarket.cs:89-107）返回 Available/Room/Affordable/Maximum 四限 + 人类可读 Reason。
- 我们的现状：NationalMarket 只有 LastYearTrades / LastYearVolume 两个计数器，成交失败没有原因分布。
- 落点：撮合处加未成交原因直方图（缺货/缺钱/无商路/被禁运/库存已满），面板一页就能解释这个城为什么没买到粮。这是玩家最常问、我们最答不上来的一类问题。

### P0-3 跨国贸易的完整结算栈（产品决策先于代码）

- 证据：KronSettlement.Deliver（KronPolicy.cs:121-156）四段式：全量前置校验 → delivery() → 复核买卖双方余额与预期一致 → 任何异常按 undo 逆序回滚，回滚再失败抛 AggregateException；KronMarket.Trade（KronMarket.cs:214-248）先算四限再成交；ExportReason（:194）单独挡战时/盟友/制裁；Partners（:199）判生意伙伴资格。
- 落点：NationalMarket 现在明确写着禁忌「不跨王国」。真要做，这套模板可直接用，但必须先定三件事：双边价格取谁的（卖方价/均价/出价机制）、运输是否瞬移（有无距离成本）、战争与禁运的边界。不先定这三件，代码写出来要推翻。
- 我们的账本比它严：它只有一种货币，我们有五本账；跨国贸易必须走 LedgerTransfer 的付=收，不能像它那样在自己账本里印钱。

### P1-4 运营储备按编制推导（半天）

- 证据：KronMarket.OperatingReserve（KronMarket.cs:171-190）按工厂/发射井/防空/弹头厂/坦克厂/机场的数量算出每国每品的最低保护库存；RestockNeed（KronPolicy.cs:19-21）只在低于触发线时才补货，避免刚补满又触发再买。
- 落点：我们的特产/食物储备没有运营下限概念，AI 会把战略物资卖光再高价买回。按编制推导的保底比写死常数经得起改平衡。

### P1-5 食物品类用原版目录动态生成（半天）

- 证据：KronMarket.InitializeGoods（KronMarket.cs:43-52）遍历 AssetManager.resources.list，凡 a.food 且非 $ 前缀就建一品（含加工食品），完全不硬编码。
- 落点：我们的 8 特产是硬编码目录（SpecialtyCatalog 14K），食物那条线还在用 city.countFoodTotal() 求总量。用原版目录能消掉「我们算的鱼和游戏里的鱼不是一个东西」这类口径争议。

### P1-6 价格解释快照（半天）

- 证据：KronQuote 把报价那一刻的事实一起存下来（PreviousPrice/PreviousSupply/PreviousDemand/MarketPrice/MaterialFloor/ScarcityFloor/Producers），注释写明 UI 不再扫全国来解释一个价（KronMarket.cs:24-35）。
- 落点：我们的市场面板要解释为什么涨只能重扫全国，O(国) 成本；存快照后 O(1)。和 P0-2 是一件事的两面：一个解释为什么没成交，一个解释为什么这个价。

### P1-7 AI 决策节流四件套（一天）

- 证据：AutoTechnology.Tick（AutoTechnology.cs:52-72）：_checkAt 每次加 max(2, 20/国数) 分散到多帧、_cursor 轮转国家、每国 180s 冷却、CanAfford 要求 价格 ≤ 余额 60% 且 余额-价 ≥ 保护金（AutoTechnology.cs:38-43）。
- 落点：TaxAi / Caravan 的 Poll 若在某帧遍历所有国，就是隐藏的帧尖峰。改成 cursor + 冷却，并把保护金写进 AI 支出判断。

### P1-8 面板池化 + renderKey + 分帧预热（一天）

- 证据：KronUi.cs:18-42 池化只增不销毁、冷启动每 12 个组件 yield（约 20 帧铺满 236 个对象，不会一帧卡死）；KronWindow.cs:122-126 用 页号:UiRevision:MarketRevision:Revision:ViewStamp 拼复合 key，0.5s 判一次，且鼠标按下/输入框聚焦时不重绘。
- 落点：内阁 7 页若每次刷新重建行，翻页与点按钮会闪。换页只切 SetActive，行对象复用。

### P1-9 慢路径探针（半天）

- 证据：KronDiagnostics.cs:14-31：≥50ms 记 slow、≥1000ms 记 stall、同 key 15s 去重、Stopwatch 墙钟、Scope 是 struct 不分配；并用 Harmony 前后缀包住原版 sim / 存档 / CanvasUpdateRegistry.PerformUpdate（:36-53）。
- 落点：我们已有 PerfCounters 的分段统计，缺的正是「偶发慢帧归因到具体调用点」这一层。两者互补，不替代。

### P2-10 防崩补丁目录（做实体资产时的开工清单）

| 原版方法 | 崩溃场景 | 防护写法 |
| --- | --- | --- |
| Building.calculateMainSprite / checkSpriteToRender / loadBuildingSprites | 克隆资产缺帧、读档后容器重建，每帧空引用 | 统一 fallback 表，缺帧返回已知好图，读档后重装 |
| BuildingManager.addBuilding 全重载 | 未解锁/非法地形仍创建 | Prefix 双门：地形 + 科技 |
| CityManager.updateDirtyBuildings | 已拆建筑留在 city.zones | Prefix 逆序清僵尸 + 校验 asset/data/kingdom 三连 |
| WildKingdomsManager.updateDirtyBuildings | kingdom.wild 崩溃 | transpiler 换 isAlive 判定 + 先修复归属 |
| Actor.u5_curTileAction / checkStepActionForTile | 地形回调后建筑已拆 | Finalizer 吞 NRE + 1 秒重试表（上限 256） |
| ProjectileManager.updateProjectiles | 空键抛 ArgumentNull | 换 setter 为判空 Register |
| Building.getColorForMinimap | 小地图矩阵越界 | Prefix 全量边界检查后返回 default |
| Building.checkTilesForUpgrade | 占位建筑 asset 为空 | transpiler 插 guard 提前返回 false |

我们现在用抽象工厂绕开了实体建筑（本来就是对近代战争那条建图陷阱的正确回应），所以这张表暂时只在加实体单位/投射物/改 Actor 行为时用得上；但将来一旦要做实体建筑，这是开工清单，不用再踩一遍。

### P2-11 资产注册断言

RegistrationComplete 不满 ExpectedCount 就抛（ModClass.cs:66-67）；main_0.png 缺失即抛而不是进游戏黑块；五套渲染数组（main / main_disabled / special / ruins / spawn）全填 fallback；construction 帧必须换成自定义帧，否则克隆模板的小脚手架会挂在成品上；读档后 loadBuildingSprites 重建，必须有 Restore 路径（BuildingArtwork.cs:19-27）。比我们现有检查硬的一点是：宁可不启动，也不要半残运行。

### P2-12 军事三条

- 试扣-回调-回滚：先快照各仓余额 → 试扣 → 原版调用成功才落地，失败整单还原（GunProductionPolicy.cs:22-71）。关键是槽位 IsCurrent 校验，否则城易主后扣的是旧城的钱。
- 设施时间片：每设施一个 Remaining，累计 ≥1s 才推进，单次最多发 4 单，计时必须写回 building.data，否则读档丢进度（VehicleProduction.cs:67-122）。
- 伤亡归因：不改伤害，只在 damageWorld 作用域内给将死者打战争标记，死亡回调里计数（MissileWarCasualties.cs:38-99）。

### P2-13 决议结构（做议会/列强会议时用）

Resolution{Id,Kind,Title,Status,War,Target,Started,Ends,Votes,Targets}，会期按时间比例分期开票、3/5 多数通过，通过后按赞成票逐国落地制裁（不是 UI 标记）。若要把事件抉择升级成议会法案，这是现成骨架。

## 四、不要抄的（他们自己踩的坑）

1. 商品目录硬编码 + 三处 switch 要同步，加一品要改源码。应做成数据表。
2. 一次性版本键迁移（kron.jetPrice750.v1 这类），每改一次价多一个键。用 schema 版本号 + 迁移函数。
3. 金额单位叫 Money 但存的是分，注释里还写 K，极易错一位。
4. 历史截断：流水 100 条、货物 300 条、交易 500 条。年度对账需要的样本早被滚掉；我们要对账，历史长度必须按年算。
5. getter 里铸币：Data() 首次访问就发建国资金并记账，读操作带副作用，调用顺序一变铸造时点就变。
6. 提示语硬编码韩文，明明有 locale 表。
7. 一处漏注册就整模组停运，Register 里 try/catch 吞异常只留日志。
8. transpiler 靠猜 IL 形状，原版一改就整类补丁静默失效。
9. 每帧 Postfix 覆盖 stats 里的 health，把原版 trait/buff 全抹平，我们做士气/军饷加成会与这类写法正面冲突。

## 五、建议动手顺序

1. 先做 P0-1 + P0-2：都是加法，一天级，不动平衡；做完年度审计的 residual 才第一次成为可信信号。
2. P1 打包一批纯工程：P1-5 食物目录、P1-6 价格快照、P1-7 AI 节流、P1-8 面板池化。四件互不依赖可并行，产出都是「不闪、不抢帧、能解释」。
3. P0-3 跨国贸易单独决策：这是产品方向（要不要开放、有无运输成本），不是技术问题；模板已经有了。
4. P2 留着当开工清单，等真要做实体建筑 / 军队开销 / 议会法案时逐条勾。

## 附：证据索引

- 经济与审计：KronEconomy.cs:41,77,87,138,159,195-216；KronPolicy.cs:13,53-63,81-94,121-156；KronEconomicAudit.cs:27,51-57,73-76；KronAuditPolicy.cs:7,21-22。
- 市场与贸易：KronMarket.cs:24-52,89-107,167-199,214-248,311-380；KronMilitaryPricing.cs:8-15。
- 资源与仓储：CityStorageReserve.cs:9-74；ResourceDemand.cs:9-45,78-95；FoodDemand.cs:14-36,53-69；FoodAllocation.cs:10-34；NativeResources.cs:29-89；WartimeStockEvacuation.cs:18-119；MetalRefining.cs:8-15,98-109。
- 稳定性：ICBMAIPatches.cs:18-256；ICBMBuildingAssets.cs:138-372；BuildingArtwork.cs:19-167；ActorTileRecovery.cs:13-102；ProjectileKingdomIndexSafety.cs:11-60。
- UI 与性能：KronWindow.cs:48-76,122-126,202-215；KronUi.cs:18-52；KronRenderPool.cs:8-17；KronBatchPolicy.cs:8-19；ProductionSimulationClock.cs:6-13；LiveWindowSimulation.cs:9-31；KronDiagnostics.cs:14-53。
- 军事与外交：MilitaryController.cs:180-271；MilitaryMetalReserve.cs:19-45；VehicleProduction.cs:67-122；AirTransport.cs:27-257；UnitedNations.cs:305-423；MissileWarCasualties.cs:38-99；NavalPeaceRecall.cs:38-135。

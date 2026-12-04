# Combat Gods（Sakuga）兼容侦察报告

侦察对象：D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3819684072
侦察方式：只读静态分析（306 个 .cs / 209,009 行），未修改任何一方代码，未 build / 未 deploy。

## 0. 身份与体量

| 项 | 值 |
| --- | --- |
| 名称 / GUID | Combat Gods / TURBO_SAKUGA（源码内部自称 Sakuga） |
| 版本 / 作者 | 1.0.7 / Turbo（workshop id 3819684072） |
| ModType | 0（源码模组，NML 现场编译）；UsePublicizedAssembly = true（用到原版 internal 成员） |
| targetGameBuild | 719（与本项目一致） |
| 依赖 | Dependencies / OptionalDependencies / IncompatibleWith 全为空 |
| 程序集 / 命名空间 | Sakuga.dll / namespace Sakuga |
| Harmony Id | turbo.sakuga，逐类安装（单个补丁类失败只禁用该功能，见 SakugaMod.PatchEach） |
| 对外 API | **无**。全部类型 internal，唯一 public 是 Sakuga.SakugaMod : BasicMod<SakugaMod> |

最后一条决定了接入方式：本模组**不能编译期引用**，我方任何读取都必须走程序集探测 + 反射。

## 1. 对方功能清单（按系统归类 + 文件）

### 1.1 战斗阶梯 Tier（6 阶 + 原初）
- 文件：Tiers.cs、Traits.cs、Progression.cs
- 6 阶 Novice / Adept / Expert / Master / Grandmaster / God（Tiers.Count = 6）+ 隐藏第 7 档 Primordial（Primordial/Primordials.cs）。
- 阶梯是**一个 ActorTrait**（sakuga_tier_*），属性直接写在 trait.base_stats 上（Tiers.Def 各行，Tiers.cs:95-129）：
  health 40 → 3000、multiplier_health 0 → +0.5、damage 3 → 70、multiplier_damage 0 → +0.3、armor 2 → 32、
  speed 2 → 18、attack_speed 0.5 → 5、crit 0.02 → 0.20、crit_damage 1.0、mana 60 → 1200、stamina 20 → 250、
  skill_combat 0.05 → 0.55、lifespan 0 → +1000（Expert +125 / Master +250 / GM +500）。
- Primordial 一档：health 40000、multiplier_health +1.0、damage 380、multiplier_damage +1.0、armor 60、speed 30、lifespan +500（Traits.cs:114）。
- 阶位互斥（给一个顶掉另一个）、可被玩家在特质编辑器直接给/删（can_be_given / can_be_removed = true）。

### 1.2 技法 Technique（432 条 / 8 家门派 + 团队 + 神技 + 通用）
- 文件：Technique.cs、Moves/*.cs（56 个）、Techniques/*（146 个文件：Divine 8、EarthBreaker/HuntersWay/IronFist/KiArts/PhantomStep/TempestLeg/ThousandBlades 各 18、Team 8、Universal 4）；Forge/* 允许玩家/开发者自制技法。
- 8 家门派（Schools.cs:28、58-65）：IronFist、TempestLeg、ThousandBlades、KiArts、EarthBreaker、PhantomStep、HuntersWay、SpiritPact。
- 每条技法有 I-III 级、起手可用阶位（Entry）、形态位掩码（Forms.cs 的 Form 枚举）、冷却、蓝耗、是否团队技/神技/原初专属。
- 技法本身**不写属性**，只给一个「只有这一招」的 ActorTrait（Traits.MoveTrait，无 base_stats，Traits.cs:247）。属性全部来自阶位/门派。

### 1.3 伤害口径 Combat（唯一入口）
- 文件：Combat.cs（806 行）
- 所有技法伤害都走一处：
    public static HitResult Hit(Actor a, Actor v, float mult, bool lethal = true, bool flash = true, float flat = 0f, Move by = null)   // Combat.cs:494
- 内部自己重算伤害（不复用原版 AttackData）：
    d = max(4, a.stats["damage"]) * mult + flat;
    d *= Fighters.DamageMult(a) * Tiers.Info(tier).Might * Settings.Power;
    d *= Primordials.DamageMult(a, v);
    d *= TechEdge[tier] * (1 + 0.18 * Schools.Mastery(a, tech));      // TechEdge 1.0/1.3/1.2/1.12/1.08/1.05
    crit: 随机 critical_chance，命中后 * (1.5 + critical_damage_multiplier * 0.5)
    armor = min(v.stats["armor"], 95); through = max(0.05, 1 - armor/100)
    v.getHit(d, flash, kills ? AttackType.Weapon : AttackType.Other, a, false, false, true)   // Combat.cs:549
- 原版签名（decomp/Actor.cs:6169）：getHit(float pDamage, bool pFlash, AttackType pAttackType, BaseSimObject pAttacker = null, bool pSkipIfShake = true, bool pMetallicWeapon = false, bool pCheckDamageReduction = true)。
  ⇒ 技法伤害**绕过 MapBox.applyAttack**，直接落到 Actor.getHit；只有刀剑/箭矢这类普通攻击才经过 applyAttack。
- 非 lethal 的一击会保证目标至少剩 1 血（打不死人）。

### 1.4 招式执行器 Moves + Choreo（动画/位移/判定）
- 文件：Moves.cs（1219 行）、Moves/（56 个，含 Duel*.cs 与 Situation*.cs）、Choreo/（22 个）、Anim/Kit/Fx/Art/Sounds。
- 单位在演出期间被「接管」：Moves.TryGet(a)、Moves.Locked(a)、Moves.Busy(a)、Moves.Interrupt(a)；
  期间可 Intangible（不可选中/免伤）、SuperArmor（武器打不飞）、位移由 addForce 直接推。
- 无实体、无新 Actor 资产（除召唤，见 1.9）。

### 1.5 战斗 AI Brain / Director
- 文件：Brain.cs（1615 行）、Fighter.cs、Director（Brain.cs:1439）。
- 按「对手体重等级 Weight」（Critter/Folk/Brute/Fiend/Titan/Kaiju，Combat.cs:22 + Weights 白名单：dragon/UFO/crabzilla 等）决定可否出招（Combat.Allowed / Weights.Limit，设置项 ClassLimits）。
- 选招考虑距离、朝向、护甲、敌人是否在空中/无敌、蓝量、冷却、连携（Chain）。

### 1.6 升级 Progression
- 文件：Progression.cs（788 行）、Schools.cs、SchoolWays.cs
- XP 来源：每次打中（Actor.getHit postfix，Progression.cs:728）、每次击杀（Actor.newKillAction postfix，Progression.cs:758）；另有年限、事迹、试炼。
- 每国 God 数量上限（Settings.GodCap = 2，GodCapKingdom 可调）。
- 升阶即给对应 tier trait，并在 Hook.TierChanged 上触发表演、特质清理、属性刷新。

### 1.7 特质生态（对我方最重要的一块）
- 文件：Traits.cs（612 行）、Tiers.cs、Schools.cs、Tempering.cs、EditorPerf.cs
- 注册约 450 个 ActorTrait：tier 7 + 门派 8 + 技法 432。特质组（Traits.cs:15-21）：sakuga、sakuga_tiers、sakuga_moves_<school>[_high]、sakuga_moves_team、sakuga_moves_divine、sakuga_moves_divine_ii、sakuga_moves_primordial。
- **Tempering（默认开）**：高阶单位会被自动剥掉原版弱点特质 weak / slow / clumsy / fat（Expert 起）、fragile_health / soft_skin / short_sighted（Master 起）、crippled / eyepatch / skin_burns / heliophobia（GM 起）。
- EditorPerf：给原版特质编辑器打补丁，把它自己那批按钮的 Shadow 去掉、滚动区改成 RectMask2D，只为压住 450 个按钮的重建开销（只处理 id 以 sakuga_ 开头的按钮）。

### 1.8 死亡与寿命
- Longevity.cs:23 AgelessPatch：God / Primordial（Tiers.Of == God）**永不老死**——Prefix 直接让 Actor.checkNaturalDeath 返回 false。
- Longevity.cs:55 AgelessLifespanPatch：单位窗口里把他们的寿命显示成 ???（UnitStatsElement.setIconValue）。
- 铭牌/经验：newKillAction postfix 记 XP；Spirits 的「安静死亡」补丁会把召唤物死亡从死亡统计里摘掉（pCountDeath=false，Spirits.cs:757）。

### 1.9 决斗 / 团队 / 精魂契约 / 原初 / 巨兽
- 决斗：Moves/Duel.cs、DuelSetPieces.cs、DuelExchange.cs、Moves/Situation*.cs（遭遇战、冠军战等）。
- 团队技：Techniques/Team/*（8 条），需两人以上同门。
- 精魂契约 Spirits/Spirits.cs + Pact/*（13 个文件）：**召唤出真实 Actor**——World.world.units.spawnNewUnit(...) 之后 u.setKingdom(owner.kingdom)（Pact/Pact.cs:269-290）。即召唤兽是王国的真单位（会被计入人口/军队/军饷口径）。
- 原初 Primordial/*（9 个文件）：God 之上的第七档；WorldsEnd.cs 是「两个原初同世即灭世」，会 dieAndDestroy 全场单位、推平建筑与树、把地块烧成灰烬（WorldsEnd.cs:513、2071）。
- Kaiju Killer Moves/KaijuKiller.cs（4113 行）：让英雄单挑 Crabzilla，改 Crabzilla.update / startCrabzillaNuke / 附身入口。

### 1.10 表现层
- Auras.cs：光环 = 把单位自身精灵复制 4 份各外扩 1 像素做描边 + 粒子；在 ActorManager.calculateVisibleActors **postfix** 里画，上限 160 环，纯表现、不改属性。
- Cinema.cs / Spotlight.cs / HitStop.cs / Kit.cs / Fx.cs / Art.cs / Prewarm.cs：镜头、聚光、顿帧（hit-stop）、程序化像素特效。
- Primordial/ShakePatch.cs、Steadfast.cs：放大震屏、屏蔽格闪、原初免疫击退/眩晕/状态锁。

### 1.11 UI（三处注入，全部挂在原版窗口上）
- UI/FightersTab.cs：给**原版国家窗口**加一个 Fighters 页（克隆 tab_title_container_villages / content_stats / Villages 按钮；占用名为 space / space (1) 的占位；把 tab 塞进 WindowMetaTabButtonsContainer，并给窗口挂 RowsRefresher）。
- UI/CombatTab.cs：给**原版单位窗口**加一个 Combat 页（显示阶位、门派、XP、已学技法）。
- Powers.cs:84 AddTab + Powers.KeepTabInLine：给**底部力量栏**加 Combat Gods 页；并每秒强制把 TabsButtons 的 GridLayoutGroup 改成 FixedColumnCount = 可见 tab 数（>9 时缩 cell），把自己的按钮挪到末位——注释直言「别的模组多一个 tab 就会折行」。
- UI/Leaderboard.cs / Rankings.cs：屏幕排行榜。Settings.cs：自己的设置窗（ModConfig），另给 ModConfigureWindow 加「重置」按钮补丁。Dev.cs / Lab.cs / TraitBench.cs：开发者控制台与压测工具。

### 1.12 全部 Harmony 落点（对方占用的原版方法）

| 目标 | 补丁类 | 位置 |
| --- | --- | --- |
| Actor.getHit | PerformerArmourPatch(prefix) / SituationDamagePatch(prefix) / SpiritHitPatch(prefix, High) / HitLessonPatch(postfix) | Moves.cs:1008、Moves/Situations.cs:1269、Spirits/Spirits.cs:727、Progression.cs:728 |
| Actor.die | SpiritDiePatch(prefix) | Spirits/Spirits.cs:757 |
| Actor.newKillAction | KillPatch(postfix) / SpiritKillPatch(prefix, First) | Progression.cs:758、Spirits/Spirits.cs:794 |
| Actor.u4_deadCheck | PerformerSkipPatch(prefix) | Moves.cs:961 |
| Actor.updateFall | PerformerFallPatch | Moves.cs:985 |
| Actor.makeStunned / makeStunnedFromUI | BlastStunPatch / TraitStunPatch | Moves/KiDeflect.cs:460、Traits.cs:535 |
| Actor.addForce / calculateForce | PrimordialNoKnockback / BlastThrowPatch | Primordial/Steadfast.cs:10、Moves/KiDeflect.cs:522 |
| Actor.checkNaturalDeath | AgelessPatch | Longevity.cs:23 |
| Actor.tryToAttack / tryToUseAdvancedCombatAction / spawnSlash | FlowAttackPatch / QuietCombatActionPatch / QuietSlashPatch | Moves/FlowStrikes.cs:1068、Quiet.cs:37、Quiet.cs:69 |
| MapBox.applyAttack | OrdinaryHitPatch / IronWallBracePatch / StoneSkinBracePatch | Moves.cs:1162、Techniques/IronFist/IronWall.cs:698、Techniques/EarthBreaker/StoneSkin.cs:785 |
| MapBox.checkMainSimulationUpdate | SimulationPatch(prefix+postfix, **可整帧跳过模拟**) / FlowFramePatch / KaijuFramePatch | SakugaMod.cs:246、Moves/FlowStrikes.cs:1102、Moves/KaijuKiller.cs:4088 |
| MapBox.applyForceOnTile / startShake / clearWorld | BlastPatch / PrimordialShakePatch / ClearWorldPatch | Moves/KiDeflect.cs:434、Primordial/ShakePatch.cs:11、Moves.cs:1139 |
| ActorManager.calculateVisibleActors | AuraPatch / PoseBeforeRenderPatch / CinematicStarPatch / SpiritDrawPatch | Auras.cs:530、Moves.cs:1057、Moves.cs:1098、Spirits/Spirits.cs:700 |
| Projectile.getDeflected / targetReached | ArrowCutterDeflectPatch / DeflectReturnPatch / DeflectLandPatch | Techniques/HuntersWay/ArrowCutter.cs:572、Moves/KiDeflect.cs:359、407 |
| BaseSimObject.addStatusEffect(string,float,bool) | PrimordialNoStatusLock / StunStatusPatch | Primordial/Steadfast.cs:48、Moves/KiDeflect.cs:498 |
| EffectsLibrary.showMetaEventEffect(string,Actor) | QuietMetaEffectPatch | Quiet.cs:95 |
| PixelFlashEffects.flashPixel | PrimordialNoTileFlash | Primordial/ShakePatch.cs:45 |
| UnitStatsElement.setIconValue | AgelessLifespanPatch | Longevity.cs:55 |
| BaseAugmentationsEditor.OnEnable | TraitEditorPerfPatch | EditorPerf.cs:18 |
| CanvasUpdateRegistry.PerformUpdate | UiRebuildProbe | TraitBench.cs:17 |
| ModConfigureWindow.OnNormalEnable | ConfigResetButtonPatch | Settings.cs:607 |
| LocalizedTextManager.setLanguage | LocaleRefreshPatch(postfix, Priority.Last) | Traits.cs:587 |
| ControllableUnit.setControllableCreatureCrabzilla / Crabzilla.update / ActionLibrary.startCrabzillaNuke | KaijuSpawnPatch / KaijuHoldPatch / KaijuNukePatch | Moves/KaijuKiller.cs:4008、4062、4035 |
| ai.ActorTool.applyForceToUnit | HitThrowPatch | Moves/KiDeflect.cs:542 |

## 2. 与我方重叠点

我方现状（本次一并核实）：Core/KingdomWindowIntegration.cs 是 **TOTAL_OFF**（只 return，不装补丁）；不读任何单位战斗属性（Core 全库无 stats["damage"] / getHealth 读取）；不 patch Actor.getHit / MapBox.applyAttack。

| # | 重叠面 | 对方落点 | 我方落点 | 性质 |
| --- | --- | --- | --- | --- |
| A | 原版国家窗口（Tabs + Content） | UI/FightersTab.cs | UI/KingdomPanelHost.cs（夺舍同一窗口：128 抓 Tabs、163 隐藏 Tabs、165 HideRemainingNativeChildren、356 还原） | **同一 UI 容器** |
| B | 底部力量栏 TabsButtons（GridLayoutGroup） | Powers.cs:84 / KeepTabInLine | UI/EconomyUI.cs:168 TabManager.CreateTab("economy", ...) | 同一布局容器，对方每秒改布局 |
| C | LocalizedTextManager.setLanguage | Traits.cs:587（Priority.Last postfix） | Core/Patches/PatchLocalizedTextRefresh.cs（postfix 重灌本地化） | 同目标双 postfix |
| D | Actor.die / Actor.newKillAction | Spirits.cs:757 / Progression.cs:758、Spirits.cs:794 | Core/Patches/PatchInheritance.cs:36-48（遗产 prefix+postfix） | 同目标，不同副作用 |
| E | 死亡检查 | Moves.cs:961 打 **Actor.u4_deadCheck** | PatchDeadCheckGuard 打 **BatchActors.u4_deadCheck**（finalizer）+ Services/OptimeCompatibility.cs（改写 Optime 的 ActorJobFlatten 前缀） | 同一调用链的两层 |
| F | 年度时钟 | SakugaMod.cs:246 对 checkMainSimulationUpdate 返回 false ⇒ 整帧 updateSimulation 被跳过 | PatchAnnualEconomy.cs:35 挂 **MapBox.updateObjectAge** postfix（调用链：checkMainSimulationUpdate → updateSimulation → map_stats.updateWorldTime → updateObjectAge） | **依赖同一条链** |
| G | ActorTrait 生态 | ~450 个 sakuga_* 特质（含 base_stats 倍率） | Core/EraEngine.cs:407-422 给王国成员挂 trait_golden_age 等 4 个 era 特质（EconomyModMain.cs:204-229 注册组） | 同一 trait 库/编辑器，命名空间隔离 |
| H | 战斗统计口径 | 技法绕过 MapBox.applyAttack 直打 getHit；普通攻击可被 3 个 applyAttack prefix 弹开/格挡 | 我方 patch 了 BatchActors.u4_deadCheck、Projectile.updateVelocity，未沾 applyAttack/getHit | 我方的战争假设受影响（数值层） |
| I | 每帧预算 | calculateVisibleActors 4 个 postfix + 160 光环 + 顿帧 | 我方铭牌/叠加层/边框重绘 | 性能叠加 |
| J | 单位口径 | Pact 召唤兽是真实 Actor 且 setKingdom(owner.kingdom)；Unleash/SchoolWays 也 spawnNewUnit | Core/NationPowerEngine.cs:129-150、Core/EraEngine.cs:114/358（遍历 kingdom.units）；city 侧走 city.units.Count（EstateClassifier.cs:118、NationalMarket.cs:255） | **王国级计数会被召唤物灌水，城市级不受影响** |

## 3. 每处重叠的裁决

### A. 国家窗口 Fighters 页 —— 共存（我方夺舍窗口，但不占有对方对象）
依据：我方 KingdomPanelHost 是**可逆**的——隐藏（CanvasGroup / SetActive）而非销毁，退出时按 _tabsActive 还原（KingdomPanelHost.cs:356）。对方的 Fighters 页只在原生窗口态可见，托管态不可达。
处置：不改代码。在兼容说明里写明「古典经济学接管国家面板时，看不到 Combat Gods 的 Fighters 页；退出托管（原版窗口）即可」。
否决项：不要为了保住对方 tab 去改 HostedWindowName 的隐藏清单——那会露出两套边框（我们 2026-11-24 才修掉的丑相）。

### B. 底部力量栏 —— 共存（让出布局控制权）
依据：对方每秒把 TabsButtons 的 GridLayoutGroup 改成 FixedColumnCount 并把自己挪末位（Powers.cs:140-190）；我方只 CreateTab 一次，不参与布局。两者不抢同一个写入点。
风险（需记账）：GridLayoutGroup 的 constraint 被对方**永久**改成 FixedColumnCount。若我方以后想加第二个底部 tab，必须自己保证仍是一行；不要指望 Flexible 折行。

### C. setLanguage —— 共存
依据：两条都是 postfix，各自重建自己的文本表，无顺序依赖（对方还标了 Priority.Last 让 NML 先刷）。

### D. 死亡链 —— 共存
依据：对方的 die prefix 只对 Spirit 生效（Spirits.TryGet 命中才改 pDestroy/pCountDeath/pLogFavorite），对普通单位直接 return；我方遗产 prefix 对普通单位照常跑。
召唤物死亡时对方把 pDestroy=true ⇒ 我方 Prefix 见到 pDestroy 直接 return，本来也不结算。
残留风险：大规模死亡（灭世）时我方每具尸体都跑一次 FindFamilyHeirs + 两次钱转移 + MoneyFlow.Record（PatchInheritance.cs:100-150）。

### E. 死亡检查 —— 共存，但有三模共处风险，需实测
依据：原版 Actor.u4_deadCheck(float)（decomp/Actor.cs:9407）是 public；BatchActors.u4_deadCheck()（BatchActors.cs:249）里逐个 array[i].u4_deadCheck(_elapsed)，所以对方在批处理路径里**同样生效**。
风险：装 Optime 后，其 ActorJobFlatten 把 12 项 job 内联成单循环（我方 OptimeCompatibility.cs 注释即此事）。若内联绕开了 Actor.u4_deadCheck 这一层，对方的 PerformerSkipPatch 就失效 ⇒ 演出中的单位被判死，Moves 表里留下死 Actor。
必须实测：Optime + Combat Gods 同装，看 runtime.log 里 [Sakuga] 报错与「单位卡在招式里不动」。

### F. 年度时钟 —— 共存（让渡时序，不改代码）
依据：对方 prefix 返回 false 时整帧 updateSimulation 不跑，updateObjectAge 自然也不跑 ⇒ 我方年界顺延。这是正确语义（世界被 hit-stop/演出「按住」）。
副作用（要写进兼容说明）：World's End 这类长演出期间「年份不动」，账本会出现一段空白；演完那年可能一次性结算。

### G. 特质生态 —— 共存
依据：id 命名空间完全隔离（sakuga_* vs trait_*），组也隔离；对方 EditorPerf 只改 sakuga_ 前缀按钮的 Shadow，不动我们的。Tempering 只剥原版弱点特质，而我方**从不读**这些特质（已全库核实）。
代价：特质编辑器里多 450 个按钮，即便有对方的 EditorPerf，首次打开仍会明显变慢；我们的 trait_golden_age 等 4 个时代特质排在同一个列表里。

### H. 伤害口径 —— 共存（纯数值影响，不改代码）
依据：我方无 applyAttack/getHit 补丁，对方的绕过与我方无冲突。影响体现在结果层：单兵战力被阶位放大（God 级 damage 70 vs 常规 4-10），战争更快、伤亡结构改变。
我方军事口径不读单位属性：士兵阶层按 Warrior 归类计数（Estates/EstateClassifier.cs:183）、按阶层税率征税（Data/CityEconomyData.cs:72 TaxRateSoldier）、军团只做铭牌与 StrengthOf 汇总（Core/Military/ArmyRegistry.cs:124/219）。所以不会算错，只是「同样的税钱养出强几倍的兵」。

### I. 每帧预算 —— 共存（需实测）
依据：对方 4 个 calculateVisibleActors postfix（光环/姿态/星光/精魂）都是 O(可见单位)，光环上限 160；我方铭牌/叠加层另有开销。两队人马的每帧工作量互不依赖，只是叠加。

### J. 单位口径 —— 共存，但需要一条防御（唯一建议动手的点）
依据：Pact 召唤兽是真 Actor 且 setKingdom(owner.kingdom)（Pact.cs:269-290）；Unleash.cs:287/301、SchoolWays.cs:220 同样 spawnNewUnit。
影响面已核实（不是全库）：
- 会被灌水 = 遍历 kingdom.units 的地方：NationPowerEngine.cs:129-150（王国特质池）、EraEngine.cs:114/358（成员数判门槛）、GameHelpers.cs:527。
- 不受影响 = 城市侧：EstateClassifier.cs:118、NationalMarket.cs:255 用 city.units.Count；LocalMarket/MarketBoard/Hoi4Labels 用 city.getPopulationPeople()。召唤物 setKingdom 但并不入城，所以城市人口与市场口径干净。
- 不涉及钱：AirmyRegistry 不管钱（军饷不按人次结算），所以是「势力/特质覆盖面」被灌水，不是账算错。
处置建议（低风险）：只在上述 kingdom 级入口按「是否召唤物」排除——判据优先用对方写在召唤物上的 data.name（Pact 会写 Locale 名）或 subspecies/asset 白名单；具体判据列为待验证。

## 4. 具体接入点（类型全名 / 方法签名 / Harmony 目标 / 风险）

### 4.1 存在性探针（建议第一个做，零耦合）
- 落点：Core/Compat/ModPresence.cs 增加 HasCombatGods()（与现有 HasReEarlyModernWar 同款，只扫已加载程序集简单名）。
- 判定口径（双重，避免同名误判）：
  1) 程序集简单名压平小写后含 sakuga（mod 目录 FolderPath 末段是 Mods/Sakuga，NML 编译产物名随目录）；
  2) 兜底：asm.GetType("Sakuga.SakugaMod", false) != null ——这是对方唯一 public 类型，最稳。
- 同时建议在 Core/Compat/ExternalMods.cs 的 enum ExternalMod 追加 CombatGods（只加不改），Cap 追加 CombatTiers（只读阶位）。
- 风险：极低。对方是源码模组，程序集名可能带后缀，所以必须保留类型校验这条兜底。

### 4.2 只读阶位（若要在内阁/账簿页显示「本国斗神名录」）
- 类型全名：Sakuga.Tiers（internal static class）
- 可反射成员：
    public static Tier Of(Actor a)                 // 返回 Sakuga.Tier 枚举，0..6
    public static string Name(Tier t)
    public static ActorTrait Trait(Tier t)
    public static bool IsTierTrait(ActorTrait t)
- 读法：asm.GetType("Sakuga.Tiers").GetMethod("Of", BindingFlags.Public | BindingFlags.Static) → Invoke → Convert.ToInt32；枚举名不可用时用 int。
- 调用纪律：Of(a) 内部遍历 a.traits，**不要每帧调**；放进年度管线（AnnualDispatcher 某阶段）或面板打开时一次性扫该国成员，缓存到我们自己的记录里。
- 风险：internal 成员随版本可能改名（当前未混淆）；返回类型是对方私有 enum，必须按 object/boxed 处理，不能强转。

### 4.3 若要影响对方伤害（不建议，除非做「护盾/免伤」玩法）
- 类型：Sakuga.Hooks（internal static），字段：
    public static readonly List<Func<Actor, float, AttackType, BaseSimObject, bool>> BeforeDamage   // 返回 true = 完全取消该次伤害
- 注册方式：反射取字段 → 当 IList → Add(Delegate.CreateDelegate(委托类型, 我们的静态方法))；委托签名必须精确为上表（Actor, float, AttackType, BaseSimObject → bool）。
- 位置：对方的 PerformerArmourPatch 在 Actor.getHit prefix 里逐条调用（Moves.cs:1030-1040）。
- 风险：返回 true 会连对方的击杀记账/XP 一起吃掉（Combat.Hit 已把 Hitting/Landing 置位，但 getHit 不执行 ⇒ r.Dealt=0、不记 XP）；列表每帧遍历，不能做重活。行为敏感，裁决=不做。

### 4.4 必须避开 / 不要重复 patch 的目标（对方已占且行为敏感）
完整清单见 1.12。对我方尤其要注意的是这 6 个：
1) Actor.getHit —— 对方 4 个补丁在里面排队改 pDamage / 免伤/ 记 XP；再叠一个改伤害的 prefix 会踩不清顺序。
2) Actor.u4_deadCheck —— 对方靠它把演出中的单位从死亡检查里摘出去；我方若在此加逻辑，务必只做 guard（finalizer），不要改返回值。
3) MapBox.checkMainSimulationUpdate —— 对方的 prefix 会返回 false 整帧跳过；我方任何「每帧必跑」的时序假设都不能挂在这条链上（我方年度钩子挂在 updateObjectAge 上，属被动触发，正确）。
4) MapBox.applyAttack —— 已被 3 个补丁占用（格挡/招架），我方若要做「装备/食物」类拦截，改走 Beh* / ItemCrafting 侧（现状即如此）。
5) BaseSimObject.addStatusEffect —— 对方会把高危单位的 stunned 状态吃掉；我方若要给单位加状态，需接受对高阶单位无效。
6) LocalizedTextManager.setLanguage —— 双 postfix 已共存，新增文本注入放 postfix 即可，别抢 Priority。

### 4.5 我方需要加固的两处（与对方共存后才暴露的）
- Core/NewSystems/AnnualDispatcher + Core/Treasury/*：灭世（WorldsEnd.cs:513/2071 dieAndDestroy 全场 + 推平建筑 + 地块变灰）会在几秒内清空世界。年度结算对 city / kingdom 的取用必须做「年初存在、年中消失」的容忍（取引用后 isAlive() 复核，失败跳过并记账）。
- Core/Patches/PatchInheritance.cs：每具尸体一次 FindFamilyHeirs + 两次转移 + MoneyFlow.Record。灭世/大规模 AOE 时同帧上百次 ⇒ 建议加一条「每帧遗产结算预算」，超出部分入队下一帧（现有 LedgerTransfer 是同步的，排队不破坏守恒）。

## 5. 特殊玩法对接

### 5.1 士兵阶层与「斗神」战力（最有价值的对接点）
现状（已核实，无「军饷」这一系统）：士兵这个经济阶层 = 城市里的 Warrior 单位计数（EstateClassifier.cs:183），税率走 CityEconomyData.TaxRateSoldier；军团只出铭牌与人数汇总（ArmyRegistry.cs:124/219 StrengthOf）。也就是说：**兵的税钱按人数收，战力完全不进算式**。
对方的阶位把单兵战力放大数倍（God damage 70 vs 常规 4-10、armor 32、health 3000），于是同一笔士兵税买到强几倍的军队——这是玩家最容易感知、也最容易判定成「经济模组失衡」的一处。
可选做法（两档，按风险递增）：
- 便宜档（推荐先做）：只读展示。内阁军事/王室页加一行「本国斗神数 / 原初数」，反射 Sakuga.Tiers.Of 扫本国成员，一年一次。让玩家看见「这几个兵不是普通兵」。
- 完整档：兵员质量系数。按 tier 给 1.0 / 1.2 / 1.5 / 2.0 / 3.0 / 5.0 的系数，参与士兵阶层的**产出/维持费折算**（不是记账公式）。风险：动的是已拍板的阶层税收契约（HANDOFF 五线接缝），需用户点头，并落盘到存档 envelope；不落盘就会读档回退。

### 5.2 王朝继承与不朽君主
对方让 God/Primordial 永不老死（Longevity.Ageless）。我方 RulerEngine / InheritanceEngine 依赖原版死亡事件，逻辑不变，但表现上会出现「同一位君主几十年不换」。
裁决：不改。若要提示，只在国家面板的王朝页加一句「不朽君主：继承冻结」，不做任何自动罢免。

### 5.3 灭世与账本一致性
World's End 是「一键清空世界」：所有单位 dieAndDestroy、建筑与树推平、地块变灰。这一年我们的账本会出现极端值（国库归零、税基消失、遗产大量触发）。
建议：年度审计（Treasury/AnnualAudit）对「世界人口较上年跌超过某阈值」记一条显式事件，避免玩家把灭世误读成经济 bug。

### 5.4 召唤物与单位口径（J 项的落地）
Pact 召唤兽是真 Actor 且入籍王国（不入城）。不处理的实际后果：王国特质池/成员数门槛把召唤物当国民（NationPowerEngine、EraEngine），城市人口与市场不受影响，钱的账目不受影响。
最稳的判据是对方自己写在召唤物上的标记（Pact 会 u.data.name = 对应 Locale 名），其次看 subspecies/asset 白名单。具体判据需实测确认，列为待验证第 3 条。

### 5.5 不建议做的对接
- 不要替对方做「阶位→我们属性」的二次加成（对方的 base_stats 已经叠在单位上，再乘一次会双重放大）。
- 不要把对方的技法/阶位写进我方存档数据结构（它们是 trait，随世界存档走；我方再存一份会不同步）。

## 6. 待验证清单（需要实机或装对方后才能定）
1. Optime + Combat Gods 同装：Optime 的 ActorJobFlatten 是否绕过 Actor.u4_deadCheck ⇒ 对方 PerformerSkipPatch 失效。
2. 我方托管国家面板期间，对方的 RowsRefresher 是否仍在空转（理论上是，隐藏对象仍刷新）⇒ 打开国家面板时看帧率与 CPU。
3. 召唤物的可判定标记（data.name / subspecies / asset 白名单），用于人口与军饷口径排除。
4. World's End 触发后的一整年，我方年度管线是否全程无异常（runtime.log 里 EconomyMod 段）。
5. 400+ 特质的编辑器首次打开耗时（我方的时代特质也在同一列表）。

## 7. 结论

Combat Gods 与本项目**没有代码层面的正面冲突**：它占的是单位战斗层（getHit / die / 演出 / 特质），我们占的是国家经济层（账本 / 年度管线 / 财政 UI）。
真正的接触点只有两个 UI 容器（国家窗口 tab、底部力量栏）和一条调用链（checkMainSimulationUpdate → updateObjectAge）。
三处裁决：国家窗口 = 共存（托管期间对方 Fighters 页不可达，可逆）；底部力量栏 = 共存（布局控制权让给对方）；年度时钟 = 共存（让渡时序，年界顺延）。
唯一建议动手的是 J 项人口/军队口径（召唤物灌水），以及 D 项大规模死亡的遗产结算预算。

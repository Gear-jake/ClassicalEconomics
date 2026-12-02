using UnityEngine;

namespace EconomyMod.Core.Tech
{
    /// <summary>
    /// 【Wave6 · 科技线路】研发制科技树引擎（三序列 × 四阶，学帝盒 + 近代战争）。
    ///
    /// 参考与取舍（用户 2026-11-14：「可以学习帝盒，近代战争的科技线」）：
    ///   · **帝盒** = 数据驱动的**节点树**（`Technology/*.json` + `TechGraphView` 节点图：连接线/状态色/进度条），
    ///     科技挂在王国窗口的 technology 页签；节点效果是声明式表（change_tax_level / open_private_land_market…）。
    ///   · **近代战争** = **序列 × 阶位**（`config/sequences/*.json`：每条序列一串 tier，每阶绑一个可观测状态；
    ///     `system.json` 的 upgrade_system 管升级上限与概率；启动时建哈希缓存保热路径 O(1)）。
    ///   · 我们的合成：**三条序列（实业/财计/军备）× 四阶**，节点有前置与点数花费，
    ///     **升级是确定性的点数购买**（不抄近代战争的随机概率 —— 经济模组里随机升级会让玩家觉得"钱白花了"），
    ///     效果不直接改原版数值，而是写进只读通道 <see cref="EffectStrength"/> 供五条线读取。
    ///
    /// 研发循环（每年一次，由 <see cref="Core.NewSystems.AnnualDispatcher"/> 调度，排在六模块之前）：
    ///   ① 预算 = 国库余额 × TechInvestPermille（封顶 TechInvestCapPerYear）；
    ///   ② 拨付 = 国库 → 首都金库，走 <see cref="Treasury.LedgerTransfer.Move"/>（钱不蒸发，装不下的退回）；
    ///   ③ 点数 = 实付金币 / TechCoinsPerPoint × 执行度（执行度 = 下限 + (1-下限) × 控制力均值）；
    ///   ④ 用点数按「阶优先、序列优先」顺序**自动买下能买的节点**（AI 国家；玩家可用 <see cref="Unlock"/> 指定）；
    ///   ⑤ 节点组合推导时代档位（<see cref="StageOf"/>），档位提升时给一次民怨缓解 + 日志。
    ///
    /// 存档（kingdom.data.custom_data_long，随档走）：
    ///   · <see cref="SaveSchema.TechPoints"/>   —— **未花**的研究点；
    ///   · <see cref="SaveSchema.TechUnlocked"/> —— 已解锁节点位掩码（bit = 节点序号，12 位）；
    ///   · <see cref="SaveSchema.TechStage"/>    —— 时代档位缓存（写侧维护，读侧可自愈）。
    ///
    /// 性能：每年每国 O(12) 位运算 + O(城市数) 求控制力均值；全部解锁或开关关闭时早退。
    /// </summary>
    internal static class TechLine
    {
        /// <summary>模块键（诊断/计数用，稳定标识，不许改）。</summary>
        internal const string ModuleKey = "tech";

        /// <summary>最高时代档位。</summary>
        private const int MaxStage = (int)TechStage.EarlyCapitalism;

        /// <summary>全部节点解锁后的掩码。</summary>
        private const long AllUnlockedMask = (1L << TechCatalog.NodeCount) - 1L;

        /// <summary>研究经费的流水备注（只进 MoneyFlow 的 note，不参与玩法）。</summary>
        private const string ResearchReason = "research";

        /// <summary>模块开关（内部调参，不进设置界面）。</summary>
        internal static bool Enabled
        {
            // 【2026-11-26 用户决定】科技树整块移除：它与其他模组冲突，这里直接停用，
            // 相关代码保留（不能物理删文件），跑起来等于不存在。
            get { return false; }
        }

        /// <summary>世界上最高的时代档位（每年重算；展示用）。</summary>
        internal static int WorldStage { get; private set; }

        /// <summary>最近一次真正推进过的游戏年（0 = 还没跑过）。</summary>
        internal static int LastYear { get; private set; }

        /// <summary>本年解锁节点数（诊断）。</summary>
        internal static int LastUnlocks { get; private set; }

        /// <summary>本年时代晋级次数（诊断）。</summary>
        internal static int LastPromotions { get; private set; }

        /// <summary>本年研发实付总额（诊断）。</summary>
        internal static long LastSpent { get; private set; }

        /// <summary>本年新增研究点（诊断）。</summary>
        internal static long LastPointsGained { get; private set; }

        /// <summary>年度入口（由 <see cref="Core.NewSystems.AnnualDispatcher"/> 调度）。</summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) return;

            try
            {
                var world = World.world;
                if (world == null || world.kingdoms == null) return;
                if (world.kingdoms.Count < 1) return;

                long sub = PerfCounters.BeginSub();
                int worldMax = 0;
                int unlocks = 0;
                int promoted = 0;
                long spent = 0L;
                long gained = 0L;

                var kingdoms = GameHelpers.KingdomSnapshot();
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null) continue;

                    long mask = MaskOf(k);
                    if (mask != AllUnlockedMask)
                    {
                        long paid = Spend(k, BudgetOf(k));
                        if (paid > 0L)
                        {
                            long pts = PointsFromCoins(k, paid);
                            AddPoints(k, pts);
                            spent += paid;
                            gained += pts;
                        }

                        // 【帝盒口径】城市自身产研：每城 + 每百人，战中打折（不花国库钱）
                        long natural = NaturalPoints(k);
                        if (natural > 0L)
                        {
                            AddPoints(k, natural);
                            gained += natural;
                        }

                        unlocks += AutoUnlock(k);

                        int before = StageOf(k);
                        int after = DeriveStage(k);
                        if (after != before)
                        {
                            WriteStage(k, after);
                            if (after > before)
                            {
                                promoted++;
                                OnPromoted(k, after, year);
                            }
                        }
                        worldMax = Mathf.Max(worldMax, after);
                    }
                    else
                    {
                        worldMax = Mathf.Max(worldMax, StageOf(k));
                    }
                }

                PerfCounters.EndSub("Tech", sub);
                if (promoted > 0) PerfCounters.AddCount("tech.promotions", promoted);
                if (unlocks > 0) PerfCounters.AddCount("tech.unlocks", unlocks);

                // 【Wave6 · 军备落地】换装 + 兵种特质（在同一批科技状态下执行）
                TechMilitary.RunYear(year);
                // 【Wave6 · 实业工厂】年度效果（食品厂缓解民怨）
                Industry.Factory.RunYear(year);
                // 【Wave6 · 商业政策】年度效果（平准缓解民怨）
                TechPolicy.RunYear(year);

                WorldStage = worldMax;
                LastUnlocks = unlocks;
                LastPromotions = promoted;
                LastSpent = spent;
                LastPointsGained = gained;
                LastYear = year;

                if (spent > 0L && Models.UnrestConfig.Instance.LogToWorldLog)
                {
                    Debug.Log("[ClassicalEconomics] 科技研发：本年投入 " + spent + " 枚、得 " + gained
                        + " 点、解锁 " + unlocks + " 节点、时代晋级 " + promoted + " 国，世界最高档 = "
                        + TechCatalog.StageNameOf(worldMax));
                }
            }
            catch (System.Exception)
            {
                // 年度结算绝不被科技线路带下去（与 AnnualEconomy 同一条纪律）
            }
        }

        // ===== 查询（供其它线 / UI 读）=====

        /// <summary>时代档位：由已解锁节点推导（0 中世纪 / 1 文艺复兴 / 2 资本主义萌芽）。</summary>
        internal static int StageOf(Kingdom k)
        {
            return DeriveStage(k);
        }

        /// <summary>某国是否已达到至少某档（供其它线做"文艺复兴才解锁"这类判定）。</summary>
        internal static bool HasReached(Kingdom k, int stage)
        {
            return StageOf(k) >= stage;
        }

        /// <summary>未花的研究点。</summary>
        internal static long PointsOf(Kingdom k)
        {
            if (k == null || k.data == null) return 0L;
            try
            {
                long v;
                k.data.get(SaveSchema.TechPoints, out v);
                return v > 0L ? v : 0L;
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }

        /// <summary>是否已解锁某节点。</summary>
        internal static bool IsUnlocked(Kingdom k, TechBranch branch, int tier)
        {
            long mask = MaskOf(k);
            int id = TechCatalog.IndexOf(branch, tier);
            return (mask & (1L << id)) != 0L;
        }

        /// <summary>某序列已解锁到的最高阶（0 = 一个都没解锁）。</summary>
        internal static int TierOf(Kingdom k, TechBranch branch)
        {
            long mask = MaskOf(k);
            int best = 0;
            for (int t = 1; t <= TechCatalog.TierCount; t++)
            {
                if ((mask & (1L << TechCatalog.IndexOf(branch, t))) != 0L) best = t;
            }
            return best;
        }

        /// <summary>已解锁节点总数。</summary>
        internal static int UnlockedCountOf(Kingdom k)
        {
            long mask = MaskOf(k);
            int n = 0;
            for (int i = 0; i < TechCatalog.NodeCount; i++)
            {
                if ((mask & (1L << i)) != 0L) n++;
            }
            return n;
        }

        /// <summary>
        /// 某效果通道的累计加成（例如 TaxBase = 0.09 表示税基 +9%）。
        /// 五条功能线读这个，而不是直接读节点 —— 换树形时不用改各线。
        /// </summary>
        internal static float EffectStrength(Kingdom k, TechEffect effect)
        {
            float sum = 0f;
            for (int b = 0; b < TechCatalog.BranchCount; b++)
            {
                var branch = (TechBranch)b;
                if (TechCatalog.EffectOf(branch) != effect) continue;
                int tier = TierOf(k, branch);
                if (tier <= 0) continue;
                sum += tier * TechCatalog.ValuePerTierOf(branch);
            }
            return sum;
        }

        /// <summary>效率比率：1.0 + 时代档位 × TechEfficiencyPerStage（供经济线做乘数）。</summary>
        internal static float EfficiencyOf(Kingdom k)
        {
            return 1f + StageOf(k) * Models.UnrestConfig.Instance.TechEfficiencyPerStage;
        }

        /// <summary>贸易加成比率（时代档位口径；细粒度用 EffectStrength(k, TradeVolume)）。</summary>
        internal static float TradeBonusOf(Kingdom k)
        {
            return StageOf(k) * Models.UnrestConfig.Instance.TechEfficiencyPerStage;
        }

        /// <summary>下一个可买节点的花费（没有可买 = 0；展示进度用）。</summary>
        internal static int NextCostOf(Kingdom k)
        {
            long mask = MaskOf(k);
            int best = 0;
            for (int b = 0; b < TechCatalog.BranchCount; b++)
            {
                var branch = (TechBranch)b;
                int tier = TierOf(k, branch) + 1;
                if (tier > TechCatalog.TierCount) continue;
                long bit = 1L << TechCatalog.IndexOf(branch, tier);
                if ((mask & bit) != 0L) continue;
                int cost = CostOf(k, branch, tier);
                if (best == 0 || cost < best) best = cost;
            }
            return best;
        }

        /// <summary>离下一个节点的进度（0~1；全部解锁 = 1）。展示用。</summary>
        internal static float ProgressOf(Kingdom k)
        {
            if (MaskOf(k) == AllUnlockedMask) return 1f;
            int cost = NextCostOf(k);
            if (cost <= 0) return 1f;
            float p = PointsOf(k) / (float)cost;
            return p > 1f ? 1f : p;
        }

        // ===== 写入（玩家动作）=====

        /// <summary>
        /// 玩家动作：花研究点解锁指定节点（前置 = 同序列上一阶）。
        /// 返回是否成功；点数不足/前置未满足/已解锁/开关关闭 都返回 false。
        /// </summary>
        internal static bool Unlock(Kingdom k, TechBranch branch, int tier)
        {
            if (!Enabled) return false;
            if (k == null || k.data == null) return false;
            if (tier < 1 || tier > TechCatalog.TierCount) return false;
            if (TierOf(k, branch) + 1 < tier) return false;      // 前置：必须上一阶已解锁
            if (IsUnlocked(k, branch, tier)) return false;

            int cost = CostOf(k, branch, tier);
            long points = PointsOf(k);
            if (points < cost) return false;

            try
            {
                SetPoints(k, points - cost);
                SetMask(k, MaskOf(k) | (1L << TechCatalog.IndexOf(branch, tier)));
            }
            catch (System.Exception)
            {
                return false;
            }

            int before = StageOf(k);
            int after = DeriveStage(k);
            if (after != before) WriteStage(k, after);
            return true;
        }

        /// <summary>
        /// 玩家动作：给该国追加一笔研发投入（国库 → 首都），返回**实际花掉**的金币数。
        /// 供内阁「时代」页的「投入」按钮调用；AI 国家走年度预算，不需要它。
        /// </summary>
        internal static long Invest(Kingdom k, long coins)
        {
            if (!Enabled || coins <= 0L) return 0L;
            if (k == null || k.data == null) return 0L;
            if (MaskOf(k) == AllUnlockedMask) return 0L;   // 全部解锁：不再收钱

            long paid = Spend(k, coins);
            if (paid > 0L) AddPoints(k, PointsFromCoins(k, paid));
            return paid;
        }

        /// <summary>换局 / 新地图 / 热重载：清空缓存（节点与点数随王国 data 走，不在这里动）。</summary>
        internal static void Reset()
        {
            WorldStage = 0;
            LastYear = 0;
            LastUnlocks = 0;
            LastPromotions = 0;
            LastSpent = 0L;
            LastPointsGained = 0L;
        }

        // ===== 内部：存档读写 =====

        private static long MaskOf(Kingdom k)
        {
            if (k == null || k.data == null) return 0L;
            try
            {
                long v;
                k.data.get(SaveSchema.TechUnlocked, out v);
                return v > 0L ? v : 0L;
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }

        private static void SetMask(Kingdom k, long mask)
        {
            try { k.data.set(SaveSchema.TechUnlocked, mask); } catch (System.Exception) { }
        }

        private static void SetPoints(Kingdom k, long points)
        {
            try { k.data.set(SaveSchema.TechPoints, points > 0L ? points : 0L); } catch (System.Exception) { }
        }

        private static void AddPoints(Kingdom k, long delta)
        {
            if (delta <= 0L) return;
            long current = PointsOf(k);
            long next = current + delta;
            if (next < current) next = long.MaxValue;   // 溢出保护（永不环绕）
            SetPoints(k, next);
        }

        private static void WriteStage(Kingdom k, int stage)
        {
            try { k.data.set(SaveSchema.TechStage, (long)stage); } catch (System.Exception) { }
        }

        /// <summary>时代档位推导：最高阶达标 + 节点数达标。</summary>
        private static int DeriveStage(Kingdom k)
        {
            long mask = MaskOf(k);
            if (mask == 0L) return (int)TechStage.Medieval;

            int bestTier = 0;
            int count = 0;
            for (int b = 0; b < TechCatalog.BranchCount; b++)
            {
                for (int t = 1; t <= TechCatalog.TierCount; t++)
                {
                    if ((mask & (1L << TechCatalog.IndexOf((TechBranch)b, t))) == 0L) continue;
                    count++;
                    if (t > bestTier) bestTier = t;
                }
            }

            var cfg = Models.UnrestConfig.Instance;
            if (bestTier >= cfg.TechCapitalismTier && count >= cfg.TechCapitalismMinNodes) return (int)TechStage.EarlyCapitalism;
            if (bestTier >= cfg.TechRenaissanceTier && count >= cfg.TechRenaissanceMinNodes) return (int)TechStage.Renaissance;
            return (int)TechStage.Medieval;
        }

        // ===== 内部：花费与产研 =====

        /// <summary>某节点的**实际**花费（含技术扩散折扣与超时代惩罚）。</summary>
        internal static int CostOf(Kingdom k, TechBranch branch, int tier)
        {
            long baseCost = TechCatalog.CostOf(branch, tier);
            try
            {
                var cfg = Models.UnrestConfig.Instance;
                float discount = 0f;
                if (cfg.TechDiffusionPerKingdom > 0f && k != null)
                {
                    var kingdoms = GameHelpers.KingdomSnapshot();
                    int known = 0;
                    for (int i = 0; i < kingdoms.Count; i++)
                    {
                        var other = kingdoms[i];
                        if (other == null || other == k) continue;
                        if (IsUnlocked(other, branch, tier)) known++;
                    }
                    if (known > 0)
                    {
                        discount = known * cfg.TechDiffusionPerKingdom;
                        if (discount > cfg.TechDiffusionMax) discount = cfg.TechDiffusionMax;
                    }
                }
                double factor = 1.0 - discount;
                int stage = DeriveStage(k);
                if (tier > stage + 1) factor *= cfg.TechBeyondEraCostMultiplier;
                long v = (long)(baseCost * factor);
                if (v < 1L) v = 1L;
                return v > int.MaxValue ? int.MaxValue : (int)v;
            }
            catch (System.Exception)
            {
                return baseCost > int.MaxValue ? int.MaxValue : (int)baseCost;
            }
        }

        /// <summary>城市自身产研（帝盒口径）：每城 + 每百人，战中有惩罚。</summary>
        private static long NaturalPoints(Kingdom k)
        {
            if (k == null) return 0L;
            try
            {
                var cfg = Models.UnrestConfig.Instance;
                int cities = k.cities != null ? k.cities.Count : 0;
                int pop = k.units != null ? k.units.Count : 0;
                long pts = (long)cities * cfg.TechResearchPerCity + (pop / 100) * cfg.TechResearchPer100Pop;
                if (pts <= 0L) return 0L;

                bool atWar = false;
                try { atWar = k.hasEnemies(); } catch (System.Exception) { atWar = false; }
                if (atWar && cfg.TechWarPenalty > 0f)
                {
                    float f = 1f - cfg.TechWarPenalty;
                    if (f < 0f) f = 0f;
                    pts = (long)(pts * f);
                }
                return pts > 0L ? pts : 0L;
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }

        // ===== 内部：研发与解锁 =====

        /// <summary>本年研发预算（国库余额 × 千分比，封顶）。</summary>
        private static long BudgetOf(Kingdom k)
        {
            try
            {
                var cfg = Models.UnrestConfig.Instance;
                long treasury = Treasury.KingdomTreasury.Get(k);
                if (treasury <= 0L) return 0L;
                long permille = cfg.TechInvestPermille;
                if (permille <= 0L) return 0L;
                long budget = treasury * permille / 1000L;
                int cap = cfg.TechInvestCapPerYear;
                if (cap > 0 && budget > cap) budget = cap;
                if (budget > treasury) budget = treasury;
                return budget > 0L ? budget : 0L;
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }

        /// <summary>国库 → 首都（书院），返回实付额；无首都则不花钱。</summary>
        private static long Spend(Kingdom k, long gold)
        {
            if (gold <= 0L) return 0L;
            try
            {
                City city = null;
                try { city = k.capital; } catch (System.Exception) { city = null; }
                if (city == null) return 0L;

                return Treasury.LedgerTransfer.Move(
                    Treasury.LedgerRef.Of(k),
                    Treasury.LedgerRef.Of(city),
                    gold,
                    Treasury.FlowKind.Salary,   // 俸禄口径：养学者/匠人，不是新造钱
                    ResearchReason);
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }

        /// <summary>币 → 点：实付金币 / TechCoinsPerPoint × 执行度（至少 1 点）。</summary>
        private static long PointsFromCoins(Kingdom k, long coins)
        {
            if (coins <= 0L) return 0L;
            var cfg = Models.UnrestConfig.Instance;
            int per = cfg.TechCoinsPerPoint > 0 ? cfg.TechCoinsPerPoint : 10;
            long pts = (long)((double)coins * ExecutionOf(k) / per);
            return pts > 0L ? pts : 1L;
        }

        /// <summary>研发执行度 = 下限 + (1-下限) × 控制力均值。</summary>
        private static float ExecutionOf(Kingdom k)
        {
            var cfg = Models.UnrestConfig.Instance;
            float floor = cfg.TechExecutionFloor;
            if (floor < 0f) floor = 0f;
            if (floor > 1f) floor = 1f;

            float control = 0f;
            try
            {
                if (k.cities != null && k.cities.Count > 0)
                {
                    float sum = 0f;
                    int n = 0;
                    for (int i = 0; i < k.cities.Count; i++)
                    {
                        var c = k.cities[i];
                        if (c == null) continue;
                        sum += Control.ControlEngine.ControlOf(c);
                        n++;
                    }
                    control = n > 0 ? sum / n : 0f;
                }
            }
            catch (System.Exception)
            {
                control = 0f;
            }
            return floor + (1f - floor) * control;
        }

        /// <summary>按「低阶优先、序列优先」买下所有买得起的节点，返回解锁数。</summary>
        private static int AutoUnlock(Kingdom k)
        {
            int unlocked = 0;
            for (int pass = 0; pass < TechCatalog.NodeCount; pass++)
            {
                bool bought = false;
                for (int t = 1; t <= TechCatalog.TierCount && !bought; t++)
                {
                    for (int b = 0; b < TechCatalog.BranchCount && !bought; b++)
                    {
                        var branch = (TechBranch)b;
                        if (TierOf(k, branch) + 1 < t) continue;          // 前置未满足
                        if (IsUnlocked(k, branch, t)) continue;
                        int cost = CostOf(k, branch, t);
                        if (PointsOf(k) < cost) continue;
                        if (!Unlock(k, branch, t)) continue;
                        unlocked++;
                        bought = true;
                    }
                }
                if (!bought) break;
            }
            return unlocked;
        }

        /// <summary>时代晋级当次的效果：一次民怨缓解 + 一条日志（不造钱、不写原版特质）。</summary>
        private static void OnPromoted(Kingdom k, int stage, int year)
        {
            try
            {
                int relief = Models.UnrestConfig.Instance.TechPromoteRelief;
                if (relief > 0) Cabinet.CabinetPressure.Add(k, -relief);
            }
            catch (System.Exception)
            {
            }

            if (!Models.UnrestConfig.Instance.LogToWorldLog) return;
            try
            {
                Debug.Log("[ClassicalEconomics] 科技时代晋级：王国#" + k.id + " → " + TechCatalog.StageNameOf(stage)
                    + "（已解锁 " + UnlockedCountOf(k) + " 节点，年=" + year + "）");
            }
            catch (System.Exception)
            {
            }
        }
    }
}

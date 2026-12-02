namespace EconomyMod.Core.Tech
{
    /// <summary>
    /// 【Wave6 · 科技线路】时代档位（用户 2026-11-14 定口径）：
    /// <c>中世纪 → 文艺复兴 → 文艺复兴后资本主义萌芽</c>。
    /// 档位**不是**独立的进度条，而是由科技树已解锁的节点推导出来的状态（见 <see cref="TechLine.StageOf"/>）。
    /// </summary>
    internal enum TechStage
    {
        Medieval = 0,
        Renaissance = 1,
        EarlyCapitalism = 2,
    }

    /// <summary>
    /// 三条研发序列（学「近代战争」的 sequence 概念：一条序列 = 一个方向上的阶位链）。
    /// 三条各自独立推进，互不阻塞；时代档位取三条中最高阶 + 已解锁节点数。
    /// </summary>
    internal enum TechBranch
    {
        /// <summary>实业：作坊 → 手工工场 → 分工生产 → 蒸汽工场（税基增长）。</summary>
        Industry = 0,
        /// <summary>财计：复式簿记 → 银号汇兑 → 公债市场 → 票据清算（贸易增长）。</summary>
        Finance = 1,
        /// <summary>军备：常备军制 → 棱堡工事 → 火药兵器 → 线列战术（军饷效率）。</summary>
        Military = 2,
    }

    /// <summary>
    /// 节点效果通道。**科技本身不改任何原版数值**：它只把加成写进本模块的只读查询，
    /// 由五条功能线（税 AI / 贪腐 / 稳定 / 贸易 / 商队）按需读取（与接缝契约一致）。
    /// </summary>
    internal enum TechEffect
    {
        /// <summary>税基加成（乘在税 AI 的应税能力上）。</summary>
        TaxBase = 0,
        /// <summary>贸易额加成（乘在城际/对外贸易成交额上）。</summary>
        TradeVolume = 1,
        /// <summary>军饷效率加成（发饷成本按此打折）。</summary>
        ArmyUpkeep = 2,
    }

    /// <summary>科技树目录：三序列 × 四阶 = 12 个节点（结构数据，编译期可审计）。</summary>
    internal static class TechCatalog
    {
        /// <summary>序列数。</summary>
        internal const int BranchCount = 3;

        /// <summary>每条序列的阶数。</summary>
        internal const int TierCount = 4;

        /// <summary>节点总数（= 位掩码可用位数，远小于 64）。</summary>
        internal const int NodeCount = BranchCount * TierCount;

        /// <summary>档位总数（中世纪 / 文艺复兴 / 资本主义萌芽）。</summary>
        internal const int StageCount = 3;

        /// <summary>节点序号 = 序列 × 阶数 + (阶 - 1)。</summary>
        internal static int IndexOf(TechBranch branch, int tier)
        {
            int b = (int)branch;
            int t = tier < 1 ? 1 : (tier > TierCount ? TierCount : tier);
            return b * TierCount + (t - 1);
        }

        /// <summary>把节点序号拆回（序列, 阶）。</summary>
        internal static void Decode(int id, out TechBranch branch, out int tier)
        {
            int b = id / TierCount;
            if (b < 0) b = 0;
            if (b >= BranchCount) b = BranchCount - 1;
            branch = (TechBranch)b;
            tier = (id % TierCount) + 1;
        }

        /// <summary>该序列的节点效果通道。</summary>
        internal static TechEffect EffectOf(TechBranch branch)
        {
            switch (branch)
            {
                case TechBranch.Finance: return TechEffect.TradeVolume;
                case TechBranch.Military: return TechEffect.ArmyUpkeep;
                default: return TechEffect.TaxBase;
            }
        }

        /// <summary>该序列每阶的效果值（来自 UnrestConfig）。</summary>
        internal static float ValuePerTierOf(TechBranch branch)
        {
            var cfg = Models.UnrestConfig.Instance;
            switch (branch)
            {
                case TechBranch.Industry: return cfg.TechIndustryBonusPerTier;
                case TechBranch.Finance: return cfg.TechFinanceBonusPerTier;
                case TechBranch.Military: return cfg.TechMilitaryBonusPerTier;
                default: return 0f;
            }
        }

        /// <summary>节点花费（研究点）：基础花费 × 增长^(阶-1)，整数运算无浮点误差。</summary>
        internal static int CostOf(TechBranch branch, int tier)
        {
            var cfg = Models.UnrestConfig.Instance;
            long cost = cfg.TechNodeBaseCost > 0 ? cfg.TechNodeBaseCost : 1;
            long growth = cfg.TechNodeCostGrowthPermille > 0 ? cfg.TechNodeCostGrowthPermille : 1000;
            int steps = (tier < 1 ? 1 : (tier > TierCount ? TierCount : tier)) - 1;
            for (int i = 0; i < steps; i++)
            {
                cost = cost * growth / 1000L;
                if (cost > int.MaxValue) return int.MaxValue;
            }
            return cost > 0L ? (int)cost : 1;
        }

        /// <summary>序列中文名。</summary>
        internal static string BranchNameOf(TechBranch branch)
        {
            switch (branch)
            {
                case TechBranch.Industry: return "实业";
                case TechBranch.Finance: return "财计";
                case TechBranch.Military: return "军备";
                default: return "未知";
            }
        }

        /// <summary>节点中文名（日志与内核用；UI 文案另走 Locales）。</summary>
        internal static string NodeNameOf(TechBranch branch, int tier)
        {
            int t = tier < 1 ? 1 : (tier > TierCount ? TierCount : tier);
            switch (branch)
            {
                case TechBranch.Industry:
                    switch (t)
                    {
                        case 2: return "手工工场";
                        case 3: return "分工生产";
                        case 4: return "蒸汽工场";
                        default: return "作坊";
                    }
                case TechBranch.Finance:
                    switch (t)
                    {
                        case 2: return "银号汇兑";
                        case 3: return "公债市场";
                        case 4: return "票据清算";
                        default: return "复式簿记";
                    }
                default:
                    switch (t)
                    {
                        case 2: return "棱堡工事";
                        case 3: return "火药兵器";
                        case 4: return "线列战术";
                        default: return "常备军制";
                    }
            }
        }

        /// <summary>档位中文名。</summary>
        internal static string StageNameOf(int stage)
        {
            switch (stage)
            {
                case 1: return "文艺复兴";
                case 2: return "资本主义萌芽";
                default: return "中世纪";
            }
        }

        /// <summary>档位简写（窄栏展示用）。</summary>
        internal static string StageShortNameOf(int stage)
        {
            switch (stage)
            {
                case 1: return "复兴";
                case 2: return "萌芽";
                default: return "中世";
            }
        }
    }
}

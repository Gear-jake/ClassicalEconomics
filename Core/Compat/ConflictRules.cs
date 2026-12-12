using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-12 · 冲突裁决集中地】外部模组与本模组在同一笔经济效果上"两套数打架"时的唯一判据表。
    ///
    /// 为什么要有这一个文件：14 项冲突的处置方向已经由 lead 拍板（依据 docs/兼容/其余模组数据接口.md），
    /// 但方向散落在十几个子系统里会重演"某处让位了、某处又没让"的老问题。所以：
    ///   · **判据只在这里定义**（一组静态属性/常量），各处只许调它，不许各自写 if (ModFlags.XXX)；
    ///   · 全部受总开关 <see cref="On"/>（NML economy_advanced / conflict_yield）控制，
    ///     关掉即**逐项恢复我们自己的行为**（默认值 1 = 让位/采纳上游，保守值）；
    ///   · 让位类都必须打**一次性**日志，不按年刷（日志唯一入口 <see cref="NoteOnce"/>）。
    ///
    /// 组 1 · 让位（同一笔效果只能有一方生效 ⇒ 我们退）
    ///   · <see cref="YieldCorruption"/>：AW3 的城市经济服务里含腐败 ⇒ 我们的腐败扣款停用；
    ///   · <see cref="YieldCaravan"/>：Civilizations 有实体商队搬货 ⇒ 我们的商队派发停用；
    ///   · <see cref="YieldSalary"/>：近代战争有俸禄/欠饷体系 ⇒ 我们的军饷发放停用。
    /// 组 2 · 采纳上游口径（不改存档，只改算法参数）
    ///   · <see cref="ClampTribute"/>：AW3 藩属贡金 25 金上限；
    ///   · <see cref="ScaleOurTaxRate"/>：Civilizations 把税率上限抬到 0.6 ⇒ 我们算出的税率 ×0.6；
    ///   · <see cref="RaiseCap"/>：Civilizations 把所有资源 maximum 抬到 99999 ⇒ 我们的上限钳制跟到 99999。
    /// 组 3 · 补漏（我们缺、对方有）
    ///   · <see cref="NeedAmmo"/>：近代战争在场时，发枪必须同步发弹，否则宁可跳过发枪。
    /// 组 4 · 只标注不修改
    ///   · <see cref="NoteSteelAtlasPopulation"/>：钢铁图志按 1K 折算人口 ⇒ 我们仍显示真实人口，只加一行提示。
    ///
    /// 纪律：本类**不写任何游戏状态**（只读配置与在场谓词）；异常一律吞掉并取保守值。
    /// </summary>
    internal static class ConflictRules
    {
        // ─────────────────────────────────────────────────────────────────
        // 总开关
        // ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// 总开关：true = 按裁决让位/采纳上游（默认，保守值 = 不改变玩家现有体验的另一侧）；
        /// false = 十四项全部恢复我们自己的老行为（排障/对照用）。
        /// NML 键：economy_advanced / conflict_yield（TEXT "1" / "0"）。
        /// </summary>
        internal static bool On
        {
            get
            {
                try
                {
                    var cfg = Models.UnrestConfig.Instance;
                    return cfg == null || cfg.ConflictYield;
                }
                catch (Exception) { return true; }
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // 组 1 · 让位
        // ─────────────────────────────────────────────────────────────────

        /// <summary>AW3 在场且总开关开 ⇒ 我们的腐败扣款返回 0（它的城市经济服务已经在扣）。</summary>
        internal static bool YieldCorruption
        {
            get { return On && ModFlags.Aw3; }
        }

        /// <summary>Civilizations 在场且总开关开 ⇒ 我们的商队/搬货派发跳过（它有实体商队真的在搬）。</summary>
        internal static bool YieldCaravan
        {
            get { return On && ModFlags.Civilizations; }
        }

        /// <summary>近代战争在场且总开关开 ⇒ 我们的军饷发放跳过（它发俸禄并记欠饷）。</summary>
        internal static bool YieldSalary
        {
            get { return On && ModFlags.ModernWar; }
        }

        // ─────────────────────────────────────────────────────────────────
        // 组 2 · 采纳上游口径（只改算法参数，不动存档）
        // ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// AW3 藩属贡金硬上限（金/年）。
        /// 来源：AW3 `core/lineage/VassalFiscalRules.cs:25` — `const int GoldTributeCap = 25`。
        /// **对方改版要同步这里**（它把上限调大时，我们跟着调大才不会凭空掐掉贡赋）。
        /// </summary>
        internal const int Aw3TributeCap = 25;

        /// <summary>
        /// Civilizations 的税基放大补偿系数。
        /// 来源：它 postfix `Kingdom.getTaxRateLocal` ⇒ `__result = 原值 × Bonus.Mult(k, gold)` 并夹 [0, 0.6]，
        /// 我们按自己的逐城税率同盟式征税时税基会被整体放大，故我方算出的税率统一 ×0.6。
        /// </summary>
        internal const float CivTaxFactor = 0.6f;

        /// <summary>
        /// Civilizations 的资源上限口径。
        /// 来源：它 `Storage.InitAssets()` 把每个 `ResourceAsset.maximum` 抬到 99999。
        /// **对方改版要同步这里。**
        /// </summary>
        internal const int CivMaxCap = 99999;

        /// <summary>贡金上限钳制：AW3 在场时按它的 25 金/年封顶，否则原样返回（关掉总开关也原样返回）。</summary>
        internal static long ClampTribute(long value)
        {
            try
            {
                if (value <= 0L) return value;
                if (!On || !ModFlags.Aw3) return value;
                return value > Aw3TributeCap ? Aw3TributeCap : value;
            }
            catch (Exception) { return value; }
        }

        /// <summary>我们算出的税率在 Civilizations 在场时 ×0.6（补偿它把税基放大 6 倍的口径）。</summary>
        internal static float ScaleOurTaxRate(float rate)
        {
            try
            {
                if (!(rate > 0f)) return rate;
                if (!On || !ModFlags.Civilizations) return rate;
                return rate * CivTaxFactor;
            }
            catch (Exception) { return rate; }
        }

        /// <summary>
        /// 我们的钳制上限在 Civilizations 在场时放宽到 99999（只放宽、不收窄：我们自己的上限更大时保留我方值）。
        /// 判据意义：它的资源上限被你抬到 99999 后，"装不下=上游算多了"这条判断只在 99999 之上才成立。
        /// </summary>
        internal static int RaiseCap(int ourCap)
        {
            try
            {
                if (!On || !ModFlags.Civilizations) return ourCap;
                return CivMaxCap > ourCap ? CivMaxCap : ourCap;
            }
            catch (Exception) { return ourCap; }
        }

        // ─────────────────────────────────────────────────────────────────
        // 组 3 · 补漏
        // ─────────────────────────────────────────────────────────────────

        /// <summary>近代战争在场且总开关开 ⇒ 发枪必须同步发弹（弹药接口读不到就宁可跳过发枪）。</summary>
        internal static bool NeedAmmo
        {
            get { return On && ModFlags.ModernWar; }
        }

        // ─────────────────────────────────────────────────────────────────
        // 组 4 · 只标注不修改
        // ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// 钢铁图志在场：它把人口按 1K 折算（并 patch 了原版统计行）。
        /// 我们仍显示真实人口（不跟随折算），只在人口那一行后面缀一句极短提示 —— 不改任何数值。
        /// </summary>
        internal static bool NoteSteelAtlasPopulation
        {
            get { return ModFlags.SteelAtlas; }
        }

        // ─────────────────────────────────────────────────────────────────
        // 一次性日志
        // ─────────────────────────────────────────────────────────────────

        private static readonly HashSet<string> _noted = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// 每个 key 只打一次（跨年度、跨王国都只一次）；日志内容沿用项目统一前缀 `[让位]` / `[口径]`。
        /// 失败静默：日志打不出来也绝不影响结算。
        /// </summary>
        internal static void NoteOnce(string pKey, string pMessage)
        {
            try
            {
                if (string.IsNullOrEmpty(pKey)) return;
                if (!_noted.Add(pKey)) return;
                Core.RuntimeLog.Log(pMessage);
            }
            catch (Exception) { }
        }

        /// <summary>换局 / 热重载：清空"已打过"的集合（换局后重新说明一次是合理的）。</summary>
        internal static void Reset()
        {
            try { _noted.Clear(); } catch (Exception) { }
        }
    }
}

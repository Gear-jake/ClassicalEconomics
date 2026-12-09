using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Nation
{
    /// <summary>
    /// 【2026-11-30 方案 B】律条（成文法）：一组**长期被动**修正，占"法条槽位"，
    /// 花钱颁布 / 免费废除。与"诏令（一次性）""国策（分档年费）"并列，互不冲突。
    ///
    /// 只挂**我们真正能影响的**三处：
    ///   · 税收乘数（年度收入）
    ///   · 贸易乘数（商队到站利润）
    ///   · 稳定加成（稳定度读数）
    /// 不去碰原版 internal 的征税/军队系统，避免"改了数字但游戏不认"。
    /// 【2026-12-08】扩到 16 条后仍只改这三处；军械法的「军队上限 +1」只出口径（ArmyCapBonus），
    /// 尚无消费点，见 ArmyCapBonus 的注释。
    /// </summary>
    internal static class LawEngine
    {
        /// <summary>
        /// 【2026-12-08 扩到 16 条 · 分四类】
        /// 序号 0..5 是第一版就进存档的老六条，**序号一个字都不能动**（位掩码存档按序号记）；
        /// 新十条接在 6..15，旧存档读进来照旧只点亮老六条。
        /// 每条都带取舍（没有纯赚的），量级与老六条同档：税收/贸易在 ±3~12%，稳定在 ±2~6。
        /// </summary>
        internal enum Law
        {
            // ── 老六条（存档兼容，序号不可动） ──────────────────────
            Mercantilism = 0,   // 重商主义法：贸易 +20%，税收 -5%
            LandLaw = 1,        // 土地法：税收 +8%，贸易 -5%
            Conscription = 2,   // 兵役法：稳定 -3，税收 +5%
            PoorRelief = 3,     // 济贫法：稳定 +6，税收 -6%
            Coinage = 4,        // 铸币法：贸易 +10%，稳定 -2
            Tariff = 5,         // 关税法：税收 +12%，贸易 -12%
            // ── 本次新增十条 ────────────────────────────────────────
            Tithe = 6,          // 什一税：税收 +6%，稳定 -4
            TaxFarming = 7,     // 包税制：税收 +10%，贸易 -6%，稳定 -3
            NavigationActs = 8, // 航海法：贸易 +12%，稳定 -3
            WeightsMeasures = 9,// 度量衡法：贸易 +8%，税收 +3%
            Recruitment = 10,   // 募兵法：稳定 +3，税收 -5%
            Ordnance = 11,      // 军械法：稳定 -2，每城征兵上限 +1（原版无军团数上限，消费点在 ArmyCommands）
            Quarantine = 12,    // 防疫法：稳定 +5，税收 -3%
            Education = 13,     // 教育法：稳定 +4，税收 -4%，贸易 +4%
            Sumptuary = 14,     // 禁奢法：稳定 +6，贸易 -5%
            StandingGuard = 15, // 禁军法：稳定 +5，贸易 -4%
        }

        /// <summary>四类（每类 4 条，共 16 条）。类只用于界面分组，不参与结算。</summary>
        internal enum LawCategory
        {
            Tax = 0,        // 税制
            Trade = 1,      // 贸易
            Military = 2,   // 军事
            Welfare = 3,    // 民生
        }

        internal const int LawCount = 16;
        internal const int CategoryCount = 4;
        internal const int MaxLaws = 3;          // 同时最多 3 条
        internal const int EnactCost = 300;      // 颁布费用（金）

        /// <summary>
        /// 每类下的律条 —— **按类内的展示顺序**排，不是枚举序号。界面只遍历这张表。
        /// 分类口径（一条律条只归一类，避免同一行出现两次）：
        ///   税制 = 直接动国库收入的；贸易 = 动商队到站利润的；
        ///   军事 = 建军/养兵的；民生 = 治安与救济的。
        /// </summary>
        internal static readonly Law[][] LawsByCategory =
        {
            new[] { Law.LandLaw, Law.Tariff, Law.Tithe, Law.TaxFarming },
            new[] { Law.Mercantilism, Law.Coinage, Law.NavigationActs, Law.WeightsMeasures },
            new[] { Law.Conscription, Law.Recruitment, Law.Ordnance, Law.StandingGuard },
            new[] { Law.PoorRelief, Law.Quarantine, Law.Education, Law.Sumptuary },
        };

        private static readonly HashSet<Law> _active = new HashSet<Law>();

        internal static int ActiveCount { get { return _active.Count; } }
        internal static bool IsActive(Law law) { return _active.Contains(law); }

        /// <summary>律条名（**本地化键**，界面自己 L()）：law_name_*。</summary>
        internal static string NameKey(Law law)
        {
            switch (law)
            {
                case Law.Mercantilism: return "law_name_mercantilism";
                case Law.LandLaw: return "law_name_landlaw";
                case Law.Conscription: return "law_name_conscription";
                case Law.PoorRelief: return "law_name_poorrelief";
                case Law.Coinage: return "law_name_coinage";
                case Law.Tariff: return "law_name_tariff";
                case Law.Tithe: return "law_name_tithe";
                case Law.TaxFarming: return "law_name_taxfarming";
                case Law.NavigationActs: return "law_name_navigation";
                case Law.WeightsMeasures: return "law_name_weights";
                case Law.Recruitment: return "law_name_recruitment";
                case Law.Ordnance: return "law_name_ordnance";
                case Law.Quarantine: return "law_name_quarantine";
                case Law.Education: return "law_name_education";
                case Law.Sumptuary: return "law_name_sumptuary";
                default: return "law_name_standingguard";
            }
        }

        /// <summary>
        /// 一句话效果（**本地化键**，界面自己 L()）：law_fx_*。
        /// ⚠️ 文案里的数字必须与下面 TaxMul / TradeMul / StabilityBonus / ArmyCapBonus 的实际加减**完全一致**；
        /// 改数值时这两处一起改（门禁不看这里，只能靠人）。
        /// </summary>
        internal static string EffectKey(Law law)
        {
            switch (law)
            {
                case Law.Mercantilism: return "law_fx_mercantilism";
                case Law.LandLaw: return "law_fx_landlaw";
                case Law.Conscription: return "law_fx_conscription";
                case Law.PoorRelief: return "law_fx_poorrelief";
                case Law.Coinage: return "law_fx_coinage";
                case Law.Tariff: return "law_fx_tariff";
                case Law.Tithe: return "law_fx_tithe";
                case Law.TaxFarming: return "law_fx_taxfarming";
                case Law.NavigationActs: return "law_fx_navigation";
                case Law.WeightsMeasures: return "law_fx_weights";
                case Law.Recruitment: return "law_fx_recruitment";
                case Law.Ordnance: return "law_fx_ordnance";
                case Law.Quarantine: return "law_fx_quarantine";
                case Law.Education: return "law_fx_education";
                case Law.Sumptuary: return "law_fx_sumptuary";
                default: return "law_fx_standingguard";
            }
        }

        /// <summary>分类名（本地化键）：law_cat_*。</summary>
        internal static string CategoryNameKey(LawCategory cat)
        {
            switch (cat)
            {
                case LawCategory.Tax: return "law_cat_tax";
                case LawCategory.Trade: return "law_cat_trade";
                case LawCategory.Military: return "law_cat_military";
                default: return "law_cat_welfare";
            }
        }

        /// <summary>
        /// 互斥对（双向，一条律条最多与一条互斥）。
        /// 口径：**同一件事的两条路只能选一条**，不是数值惩罚 ——
        ///   · 关税法 ↔ 航海法：一个是关卡加税、一个是船队垄断，同一笔外贸两头收
        ///   · 重商主义 ↔ 航海法：航海条例本来就是重商学说的执行条款，再叠一层等于双征
        ///   · 兵役法 ↔ 募兵法：征兵制与募兵制是两套兵源，不能同时立
        ///   · 什一税 ↔ 包税制：教会什一与商人承包是两套征收主体，同立会互相截留
        ///   · 济贫法 ↔ 禁奢法：一边散财养民、一边禁绝奢用，法意相反，同立互相抵消
        /// </summary>
        private static readonly Law[][] _exclusive =
        {
            new[] { Law.Tariff, Law.NavigationActs },
            new[] { Law.Mercantilism, Law.NavigationActs },
            new[] { Law.Conscription, Law.Recruitment },
            new[] { Law.Tithe, Law.TaxFarming },
            new[] { Law.PoorRelief, Law.Sumptuary },
        };

        /// <summary>与该律条互斥且**正在施行**的那条（界面据此把「颁布」换成互斥说明）。读不到一律 false。</summary>
        internal static bool TryConflict(Law law, out Law other)
        {
            other = law;
            try
            {
                for (int i = 0; i < _exclusive.Length; i++)
                {
                    Law[] pair = _exclusive[i];
                    if (pair[0] == law) { if (_active.Contains(pair[1])) { other = pair[1]; return true; } }
                    else if (pair[1] == law) { if (_active.Contains(pair[0])) { other = pair[0]; return true; } }
                }
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>
        /// 能不能颁布。失败时给**本地化键**（reasonKey）与其参数（reasonArg，就是互斥那条的 NameKey）。
        /// 顺序即优先级：已在施行 → 互斥 → 槽位。
        /// </summary>
        internal static bool CanEnact(Law law, out string reasonKey, out string reasonArg)
        {
            reasonKey = null;
            reasonArg = null;
            // 【2026-12-09 用户拍板】帝盒/外交大修在场时法律由它们接管：界面显示它们的法律，
            //   我们的律条既不生效（四个乘数出口已提前返回中性值），也不许颁布，避免「能点但没用」。
            if (LawSource.Current != LawSourceKind.Ours) { reasonKey = "law_engine_yielded"; return false; }
            if (_active.Contains(law)) { reasonKey = "law_fail_active"; return false; }
            Law other;
            if (TryConflict(law, out other)) { reasonKey = "law_conflict_fmt"; reasonArg = NameKey(other); return false; }
            if (_active.Count >= MaxLaws) { reasonKey = "law_slots_full"; return false; }
            return true;
        }

        /// <summary>颁布（受互斥/槽位/费用约束）。返回失败原因的本地化键，成功返回 null。</summary>
        internal static string Enact(Law law)
        {
            string rk, ra;
            if (!CanEnact(law, out rk, out ra)) return rk;
            // 【2026-11-30 规范审查】扣款失败不能再"免费立法"：先付款，付够才生效
            // 【架构③】走金库 seam，不再自己拼 LedgerTransfer
            bool ok = false;
            try { ok = EconomyMod.Core.Treasury.NationTreasury.Instance.TrySpend(EnactCost, "law_enact"); } catch (Exception) { ok = false; }
            if (!ok) return "law_fail_gold";
            _active.Add(law);
            return null;
        }

        internal static void Repeal(Law law) { _active.Remove(law); }

        // ── 修正乘数（供其它系统读取） ────────────────────────────────
        // 口径：每条律条只往下面几条轴上加减（乘数轴下限 50%，免得叠成 0 或负数）。
        // 新增十条的加减都标在行尾，与 EffectKey 里的文案一一对应 —— 改一处必须改另一处。
        internal static float TaxMul
        {
            get
            {
                if (LawSource.Current != LawSourceKind.Ours) return 1f;   // 法律由外部模组接管 ⇒ 我们的律条不生效
                float m = 1f;
                // 老六条
                if (_active.Contains(Law.Mercantilism)) m -= 0.05f;
                if (_active.Contains(Law.LandLaw)) m += 0.08f;
                if (_active.Contains(Law.Conscription)) m += 0.05f;
                if (_active.Contains(Law.PoorRelief)) m -= 0.06f;
                if (_active.Contains(Law.Tariff)) m += 0.12f;
                // 新增十条
                if (_active.Contains(Law.Tithe)) m += 0.06f;          // 什一税：税收 +6%
                if (_active.Contains(Law.TaxFarming)) m += 0.10f;     // 包税制：税收 +10%
                if (_active.Contains(Law.WeightsMeasures)) m += 0.03f;// 度量衡法：税收 +3%
                if (_active.Contains(Law.Recruitment)) m -= 0.05f;    // 募兵法：税收 -5%
                if (_active.Contains(Law.Quarantine)) m -= 0.03f;     // 防疫法：税收 -3%
                if (_active.Contains(Law.Education)) m -= 0.04f;      // 教育法：税收 -4%
                return m < 0.5f ? 0.5f : m;
            }
        }

        internal static float TradeMul
        {
            get
            {
                if (LawSource.Current != LawSourceKind.Ours) return 1f;   // 同上
                float m = 1f;
                // 老六条
                if (_active.Contains(Law.Mercantilism)) m += 0.20f;
                if (_active.Contains(Law.LandLaw)) m -= 0.05f;
                if (_active.Contains(Law.Coinage)) m += 0.10f;
                if (_active.Contains(Law.Tariff)) m -= 0.12f;
                // 新增十条
                if (_active.Contains(Law.TaxFarming)) m -= 0.06f;     // 包税制：贸易 -6%
                if (_active.Contains(Law.NavigationActs)) m += 0.12f; // 航海法：贸易 +12%
                if (_active.Contains(Law.WeightsMeasures)) m += 0.08f;// 度量衡法：贸易 +8%
                if (_active.Contains(Law.Education)) m += 0.04f;      // 教育法：贸易 +4%
                if (_active.Contains(Law.Sumptuary)) m -= 0.05f;      // 禁奢法：贸易 -5%
                if (_active.Contains(Law.StandingGuard)) m -= 0.04f;  // 禁军法：贸易 -4%
                return m < 0.5f ? 0.5f : m;
            }
        }

        internal static int StabilityBonus
        {
            get
            {
                if (LawSource.Current != LawSourceKind.Ours) return 0;   // 同上
                int s = 0;
                // 老六条
                if (_active.Contains(Law.PoorRelief)) s += 6;
                if (_active.Contains(Law.Conscription)) s -= 3;
                if (_active.Contains(Law.Coinage)) s -= 2;
                // 新增十条
                if (_active.Contains(Law.Tithe)) s -= 4;              // 什一税：稳定 -4
                if (_active.Contains(Law.TaxFarming)) s -= 3;         // 包税制：稳定 -3
                if (_active.Contains(Law.NavigationActs)) s -= 3;     // 航海法：稳定 -3
                if (_active.Contains(Law.Recruitment)) s += 3;        // 募兵法：稳定 +3
                if (_active.Contains(Law.Ordnance)) s -= 2;           // 军械法：稳定 -2
                if (_active.Contains(Law.Quarantine)) s += 5;         // 防疫法：稳定 +5
                if (_active.Contains(Law.Education)) s += 4;          // 教育法：稳定 +4
                if (_active.Contains(Law.Sumptuary)) s += 6;          // 禁奢法：稳定 +6
                if (_active.Contains(Law.StandingGuard)) s += 5;      // 禁军法：稳定 +5
                return s;
            }
        }

        /// <summary>
        /// 军队上限加成（军械法 +1）。
        /// ⚠️ **本仓目前没有消费点**：原版 WorldBox 不设军团数量上限，我们的军团/列装链也不按上限卡人，
        /// 所以这条属性目前只把律条口径收口、界面照实显示「军队上限 +1」，**实际尚未生效**。
        /// 军事线将来要接上限判定时直接读它，不要另造一份计数。
        /// </summary>
        internal static int ArmyCapBonus
        {
            get
            {
                if (LawSource.Current != LawSourceKind.Ours) return 0;   // 同上
                int cap = 0;
                if (_active.Contains(Law.Ordnance)) cap += 1;
                return cap;
            }
        }

        internal static void Reset() { _active.Clear(); }

        // ── 存档节（架构⑤）：只序列化"哪几条在施行"，用位掩码，短且稳 ──
        internal sealed class SaveSection : EconomyMod.Core.Save.ISaveSection
        {
            // 键值收口到 SaveSchema（门禁禁止在 SaveSchema 之外出现 rb_ 字面量）
            public string Key { get { return SaveSchema.LawSet; } }
            public int Version { get { return 1; } }

            public string Serialize()
            {
                int mask = 0;
                foreach (var law in _active) mask |= (1 << (int)law);
                return mask.ToString();
            }

            public void Deserialize(string raw)
            {
                _active.Clear();
                int mask = 0;
                if (!string.IsNullOrEmpty(raw)) int.TryParse(raw, out mask);
                if (mask == 0) return;
                for (int i = 0; i < LawCount; i++)
                {
                    if ((mask & (1 << i)) != 0) _active.Add((Law)i);
                }
            }
        }
    }
}

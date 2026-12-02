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
    /// </summary>
    internal static class LawEngine
    {
        internal enum Law
        {
            Mercantilism = 0,   // 重商主义法：贸易 +20%，税收 -5%
            LandLaw = 1,        // 土地法：税收 +8%，贸易 -5%
            Conscription = 2,   // 兵役法：稳定 -3，税收 +5%
            PoorRelief = 3,     // 济贫法：稳定 +6，税收 -6%
            Coinage = 4,        // 铸币法：贸易 +10%，稳定 -2
            Tariff = 5,         // 关税法：税收 +12%，贸易 -12%
        }

        internal const int LawCount = 6;
        internal const int MaxLaws = 3;          // 同时最多 3 条
        internal const int EnactCost = 300;      // 颁布费用（金）

        private static readonly HashSet<Law> _active = new HashSet<Law>();

        internal static int ActiveCount { get { return _active.Count; } }
        internal static bool IsActive(Law law) { return _active.Contains(law); }

        internal static string Name(Law law)
        {
            switch (law)
            {
                case Law.Mercantilism: return "重商主义法";
                case Law.LandLaw: return "土地法";
                case Law.Conscription: return "兵役法";
                case Law.PoorRelief: return "济贫法";
                case Law.Coinage: return "铸币法";
                default: return "关税法";
            }
        }

        internal static string Effect(Law law)
        {
            switch (law)
            {
                case Law.Mercantilism: return "贸易 +20%　税收 -5%";
                case Law.LandLaw: return "税收 +8%　贸易 -5%";
                case Law.Conscription: return "税收 +5%　稳定 -3";
                case Law.PoorRelief: return "稳定 +6　税收 -6%";
                case Law.Coinage: return "贸易 +10%　稳定 -2";
                default: return "税收 +12%　贸易 -12%";
            }
        }

        /// <summary>颁布（受槽位与费用约束）。返回失败原因，成功返回 null。</summary>
        internal static string Enact(Law law)
        {
            if (_active.Contains(law)) return "该律条已在施行";
            if (_active.Count >= MaxLaws) return "法条槽位已满（" + MaxLaws + "）";
            // 【2026-11-30 规范审查】扣款失败不能再"免费立法"：先付款，付够才生效
            // 【架构③】走金库 seam，不再自己拼 LedgerTransfer
            bool ok = false;
            try { ok = EconomyMod.Core.Treasury.NationTreasury.Instance.TrySpend(EnactCost, "law_enact"); } catch (Exception) { ok = false; }
            if (!ok) return "金库不足（需 " + EnactCost + " 金）";
            _active.Add(law);
            return null;
        }

        internal static void Repeal(Law law) { _active.Remove(law); }

        // ── 修正乘数（供其它系统读取） ────────────────────────────────
        internal static float TaxMul
        {
            get
            {
                float m = 1f;
                if (_active.Contains(Law.Mercantilism)) m -= 0.05f;
                if (_active.Contains(Law.LandLaw)) m += 0.08f;
                if (_active.Contains(Law.Conscription)) m += 0.05f;
                if (_active.Contains(Law.PoorRelief)) m -= 0.06f;
                if (_active.Contains(Law.Tariff)) m += 0.12f;
                return m < 0.5f ? 0.5f : m;
            }
        }

        internal static float TradeMul
        {
            get
            {
                float m = 1f;
                if (_active.Contains(Law.Mercantilism)) m += 0.20f;
                if (_active.Contains(Law.LandLaw)) m -= 0.05f;
                if (_active.Contains(Law.Coinage)) m += 0.10f;
                if (_active.Contains(Law.Tariff)) m -= 0.12f;
                return m < 0.5f ? 0.5f : m;
            }
        }

        internal static int StabilityBonus
        {
            get
            {
                int s = 0;
                if (_active.Contains(Law.PoorRelief)) s += 6;
                if (_active.Contains(Law.Conscription)) s -= 3;
                if (_active.Contains(Law.Coinage)) s -= 2;
                return s;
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

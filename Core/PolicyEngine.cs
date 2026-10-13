using System.Collections.Generic;
using System.Linq;
using EconomyMod.Models;
using EconomyMod.Services;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>政策类型（M3 政策工具箱）：按经济情境选择，失败后果分级。</summary>
    public enum PolicyKind
    {
        Redistribution, // 贫富调节（高基尼，激进，失败后果严重）
        Fiscal          // 财政政策（繁荣减税刺激/萧条增税补财政，失败后果轻微）
    }

    /// <summary>
    /// 国家政策引擎：高基尼王国每年以一定概率尝试"贫富调节政策"来降低基尼指数。
    /// M3 扩展为政策工具箱：按经济情境选择政策（贫富调节/财政），失败后果分级——
    /// 贫富调节失败最严重（退位/驾崩/内战），财政失败轻微（仅降低支持）。
    /// （v1.3.0：贸易政策已随贸易模拟移除。）
    /// </summary>
    public static class PolicyEngine
    {
        /// <summary>低基尼时的基础成功率（随基尼升高线性降到 0.35）。</summary>
        private const float BaseSuccessChance = 0.65f;

        // 【W1】阈值 / 尝试率 / 冷却年数改为配置驱动（原硬编码 0.6 / 0.35 / 6）：
        //   UnrestConfig.PolicyGiniThreshold / PolicyAttemptChance / PolicyCooldownYears
        //   新默认 0.72 / 0.15 / 15 —— 显著降低「改革失败 -> 换王」的频率。

        /// <summary>王国 id → 冷却到期年份（改革失败后进入；到期自动解除，保证大国仍会定期尝试改革）。</summary>
        private static readonly Dictionary<long, int> _cooldown = new Dictionary<long, int>();

        // 冷却清理复用缓冲（避免每年分配）
        private static readonly List<long> _cooldownExpired = new List<long>();
        private static readonly List<City> _cityPool = new List<City>();

        /// <summary>重置（新地图/新游戏）：清空改革冷却记录，避免旧世界冷却泄漏进新地图（M7）。</summary>
        public static void Reset()
        {
            _cooldown.Clear();
            _cityPool.Clear();
        }

        /// <summary>
        /// 每年在 UnrestEngine.Evaluate 之后调用：对所有基尼超阈值且不在冷却的王国，
        /// 按概率尝试一次政策；成功则财富再分配降基尼，失败则统治者退位/驾崩或陷入内战
        /// 并进入 CooldownYears 年冷却（到期自动解除，避免永久性"高基尼却不改革"）。
        /// </summary>
        public static void Evaluate()
        {
            var cfg = UnrestConfig.Instance;
            // 【W1】政策隶属于社会动荡体系：动荡总开关关闭时整体停摆。
            // 修的是社区反馈「设置里能禁的都禁了，还是会莫名一直政权更替」；
            // 原先只查 PolicyEnabled，关掉 unrest_enabled 后政策引擎照跑。
            if (!cfg.Enabled) return;
            if (!cfg.PolicyEnabled) return;
            if (World.world == null || World.world.kingdoms == null) return;
            int currentYear = EconomyModMain.GetCurrentGameYear();

            var kingdomList = GameHelpers.KingdomSnapshot();
            foreach (var kingdom in kingdomList)
            {
                if (kingdom == null || kingdom.data == null) continue;
                long kid = kingdom.data.id;
                if (!EconomyEngine.KingdomStats.TryGetValue(kid, out var stats)) continue;
                if (stats.GiniCoefficient < cfg.PolicyGiniThreshold) continue;
                if (_cooldown.TryGetValue(kid, out int until) && currentYear < until) continue; // 冷却中：到期前不重复尝试

                // 每年按概率尝试政策
                if (Random.value > cfg.PolicyAttemptChance) continue;

                // M3：按经济情境选择政策类型
                PolicyKind kind = PickPolicyKind(stats);
                // 统治者性格：贪婪王不主动搞贫富调节（诚实王高基尼更倾向）
                if (kind == PolicyKind.Redistribution
                    && RulerEngine.BlocksRedistribution(kingdom.data.id, stats.GiniCoefficient))
                    kind = PolicyKind.Fiscal;

                if (RollSuccess(kingdom.data.id, stats.GiniCoefficient, kind))
                {
                    ApplyPolicy(kingdom, stats, kind);
                }
                else
                {
                    FailPolicy(kingdom, stats, kind);
                    // 财政失败后果轻微，不进入冷却（可每年轻试）；贫富调节失败进入冷却
                    if (kind != PolicyKind.Fiscal)
                        _cooldown[kid] = currentYear + cfg.PolicyCooldownYears;
                }
            }

            // 清理：移除冷却已到期或王国已消失的条目，防止无限膨胀
            if (_cooldown.Count > 0)
            {
                var expired = _cooldownExpired;
                expired.Clear();
                foreach (var kv in _cooldown)
                {
                    if (currentYear >= kv.Value || GameHelpers.FindKingdom(kv.Key) == null)
                        expired.Add(kv.Key);
                }
                foreach (var id in expired) _cooldown.Remove(id);
            }
        }

        /// <summary>按经济情境选择政策类型：高基尼→贫富调节；繁荣→减税(财政)；萧条→增税(财政)。</summary>
        private static PolicyKind PickPolicyKind(KingdomStats stats)
        {
            var phase = EconomyCycleModulator.CurrentPhase;
            // 基尼极高 → 贫富调节（最激进）
            if (stats.GiniCoefficient > 0.75f) return PolicyKind.Redistribution;
            // 萧条 → 增税补财政
            if (phase == EconomyPhase.Depression) return PolicyKind.Fiscal;
            // 繁荣 → 减税刺激
            if (phase == EconomyPhase.Boom) return PolicyKind.Fiscal;
            // 默认贫富调节
            return PolicyKind.Redistribution;
        }

        /// <summary>成功概率：基尼越高成功率越低（改革越激进越易失败）；财政政策基础成功率更高。
        /// v1.5.1：乘统治者性格成功率乘数（理性/行政/英明 +，欺诈 −，clamp 0.7~1.35）。</summary>
        private static bool RollSuccess(long kingdomId, float gini, PolicyKind kind)
        {
            float baseChance = kind == PolicyKind.Fiscal ? 0.75f : BaseSuccessChance;
            // gini=阈值 → base；gini=1.0 → 0.35
            float threshold = UnrestConfig.Instance.PolicyGiniThreshold;
            float success = Mathf.Lerp(baseChance, 0.35f,
                Mathf.Clamp01((gini - threshold) / (1f - threshold)));
            success = Mathf.Clamp01(success * RulerEngine.PolicySuccessMult(kingdomId));
            return Random.value < success;
        }

        /// <summary>政策成功：按类型分派（贫富调节=劫富济贫；财政=税率调整）。</summary>
        private static void ApplyPolicy(Kingdom kingdom, KingdomStats stats, PolicyKind kind)
        {
            switch (kind)
            {
                case PolicyKind.Redistribution:
                    // 劫富济贫规模按人口比例：大国动更多人，基尼才真正下降（原来固定 5 富 10 穷对大国无效）
                    int pop = Mathf.Max(1, stats.ActorCount);
                    int richCount = Mathf.Max(5, Mathf.RoundToInt(pop * 0.01f));   // 1% 富人（最少 5）
                    int poorCount = Mathf.Max(10, Mathf.RoundToInt(pop * 0.02f));  // 2% 穷人（最少 10）
                    GameHelpers.RedistributeWithinKingdom(kingdom, richCount, poorCount, 0.40f, 2f);
                    string kName = GameHelpers.SafeKingdomName(kingdom);
                    GameHelpers.NotifyLocalized("toast_policy_redistribute", kName);
                    EventStreamService.Record(EventStreamService.TypePolicy, kName, 1);
                    if (UnrestConfig.Instance.LogToWorldLog)
                        Debug.Log($"[ClassicalEconomics] 政策成功(贫富调节) 王国<{kName}> 基尼={stats.GiniCoefficient:F2}");
                    break;

                case PolicyKind.Fiscal:
                    ApplyFiscalPolicy(kingdom, stats);
                    break;
            }
        }

        /// <summary>财政政策：繁荣期低税率刺激消费；萧条期高税率补充财政（对财富前5王国调整税率特质）。</summary>
        private static void ApplyFiscalPolicy(Kingdom kingdom, KingdomStats stats)
        {
            string kName = GameHelpers.SafeKingdomName(kingdom);
            bool isBoom = EconomyCycleModulator.CurrentPhase == EconomyPhase.Boom;
            try
            {
                // 繁荣减税（低税率特质）/ 萧条增税（高税率特质）
                string taxTrait = isBoom ? "tax_rate_local_low" : "tax_rate_local_high";
                if (kingdom.hasTrait(taxTrait)) return;
                if (isBoom)
                {
                    if (kingdom.hasTrait("tax_rate_local_high")) kingdom.removeTrait("tax_rate_local_high");
                }
                else
                {
                    if (kingdom.hasTrait("tax_rate_local_low")) kingdom.removeTrait("tax_rate_local_low");
                }
                kingdom.addTrait(taxTrait, true);
                GameHelpers.NotifyLocalized(isBoom ? "toast_policy_tax_boom" : "toast_policy_tax_austerity", kName);
                EventStreamService.Record(EventStreamService.TypePolicy, kName, isBoom ? 2 : 3);
                if (UnrestConfig.Instance.LogToWorldLog)
                    Debug.Log($"[ClassicalEconomics] 政策成功(财政) 王国<{kName}> {(isBoom ? "减税" : "增税")}");
            }
            catch (System.Exception) { }
        }

        /// <summary>政策失败：后果分级——贫富调节最严重（退位/死亡/内战），财政轻微（仅支持下降）。</summary>
        private static void FailPolicy(Kingdom kingdom, KingdomStats stats, PolicyKind kind)
        {
            string kName = GameHelpers.SafeKingdomName(kingdom);

            // 财政失败：轻微后果（仅通知，不触发政权变动）
            if (kind == PolicyKind.Fiscal)
            {
                GameHelpers.NotifyLocalized("toast_policy_fiscal_fail", kName);
                EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 4); // 4=财政失败
                if (UnrestConfig.Instance.LogToWorldLog)
                    Debug.Log($"[ClassicalEconomics] 政策失败(财政) 王国<{kName}> 基尼={stats.GiniCoefficient:F2}");
                return;
            }

            // 【W1】政权更替总开关（默认关）：关闭时改革失败只降民众支持，不改变政权。
            // 这是社区投诉「设置里能禁的都禁了，还是会莫名一直政权更替」的根因之一 ——
            // 原先没有任何开关能把「改革本身」与「改革失败 -> 换王」分开。
            if (!UnrestConfig.Instance.RegimeChangeEnabled)
            {
                GameHelpers.NotifyLocalized("toast_policy_fail_benign", kName);
                EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 5); // 5 = 改革未果（无政权变动）
                if (UnrestConfig.Instance.LogToWorldLog)
                    Debug.Log($"[ClassicalEconomics] 政策失败(无政权变动) 王国<{kName}> 基尼={stats.GiniCoefficient:F2}");
                return;
            }

            // 贫富调节失败：严重后果降频（原 40% 退位 / 30% 驾崩 / 30% 内战
            //   -> 现 40% 未果 / 25% 退位 / 20% 驾崩 / 15% 内战）
            float roll = Random.value;

            // 0) 未果（40%）：仅表达不满，不改变政权
            if (roll >= 0.60f)
            {
                GameHelpers.NotifyLocalized("toast_policy_fail_benign", kName);
                EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 5);
                if (UnrestConfig.Instance.LogToWorldLog)
                    Debug.Log($"[ClassicalEconomics] 政策失败(未果) 王国<{kName}> 基尼={stats.GiniCoefficient:F2}");
                return;
            }

            // 1) 退位（25%）
            if (roll < 0.25f)
            {
                bool deposed = UnrestConfig.Instance.RegimeChangeEnabled && kingdom.hasKing() && GameHelpers.TryRemoveKing(kingdom);
                if (deposed)
                {
                    if (UnrestConfig.Instance.LogToWorldLog) Debug.Log("[经济] 政权更替 王国=" + GameHelpers.SafeKingdomName(kingdom) + " 触发者=政策失败");
                    GameHelpers.NotifyLocalized("toast_policy_fail_abdicate", kName);
                    EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 1);
                }
                else
                {
                    // 【A】交给原版决策系统：国王可能被推翻/退位，也可能无动作
                    string deposedDec;
                    bool deposedOk = GameHelpers.TryVanillaDecision(kingdom, out deposedDec);
                    if (UnrestConfig.Instance.LogToWorldLog)
                        Debug.Log($"[ClassicalEconomics] 政策失败 王国<{kName}> 交由原版决策 决策={(deposedOk ? deposedDec : "无动作")}（基尼={stats.GiniCoefficient:F2}）");
                    EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 1);
                }
                return;
            }

            // 2) 驾崩（20%）
            if (roll < 0.45f)
            {
                var king = kingdom.king;
                if (king != null && king.isAlive() && !king.hasDied())
                {
                    try { king.dieAndDestroy(AttackType.Other); } catch (System.Exception) { }
                    GameHelpers.NotifyLocalized("toast_policy_fail_death", kName);
                    EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 2);
                    if (UnrestConfig.Instance.LogToWorldLog)
                        Debug.Log($"[ClassicalEconomics] 政策失败 王国<{kName}> 国王死亡（基尼={stats.GiniCoefficient:F2}）");
                }
                return;
            }

            // 3) 内战（15%）：王国尚未在内战中 → 触发内战；已在内战或内战无法爆发（无人口/城市）→ 回退国王退位。
            // 注：显式拆开判断，避免原 `A || B == 0` 的短路歧义（A 为真时 B 完全不执行）。
            // 【W1】尊重原版世界法则：玩家在「外交 -> 叛乱」里关掉 world_law_rebellions 时，
            // 模组不得强行制造内战（社区反馈「禁止叛乱却仍内战」）。
            bool alreadyRebelling = !UnrestEngine.VanillaRebellionsEnabled()
                                  || UnrestEngine.GetState(kingdom.data.id, out _) == 2;
            if (!alreadyRebelling && UnrestEngine.TriggerCivilWar(kingdom) > 0)
            {
                GameHelpers.NotifyLocalized("toast_policy_fail_civilwar", kName);
                EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 3);
                if (UnrestConfig.Instance.LogToWorldLog)
                    Debug.Log($"[ClassicalEconomics] 政策失败 王国<{kName}> 内战爆发（基尼={stats.GiniCoefficient:F2}）");
                return;
            }
                bool deposed2 = UnrestConfig.Instance.RegimeChangeEnabled && kingdom.hasKing() && GameHelpers.TryRemoveKing(kingdom);
                if (deposed2)
                {
                    if (UnrestConfig.Instance.LogToWorldLog) Debug.Log("[经济] 政权更替 王国=" + GameHelpers.SafeKingdomName(kingdom) + " 触发者=政策失败");
                    GameHelpers.NotifyLocalized("toast_policy_fail_abdicate", kName);
                    EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 1);
                }
                else
                {
                    // 【A】交给原版决策系统：国王可能被推翻/退位，也可能无动作
                    string deposed2Dec;
                    bool deposed2Ok = GameHelpers.TryVanillaDecision(kingdom, out deposed2Dec);
                    if (UnrestConfig.Instance.LogToWorldLog)
                        Debug.Log($"[ClassicalEconomics] 政策失败 王国<{kName}> 交由原版决策 决策={(deposed2Ok ? deposed2Dec : "无动作")}（内战回退，基尼={stats.GiniCoefficient:F2}）");
                    EventStreamService.Record(EventStreamService.TypePolicyFail, kName, 1);
                }
        }
    }
}

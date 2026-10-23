using System.Collections.Generic;
using System.Reflection;
using EconomyMod.Models;
using EconomyMod.Services;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 社会危机引擎（Phase 5）。复用原生机制，不新增自定义系统：
    /// 1. 战争掠夺：检测原生战争（DiplomacyHelpers.wars），战争结束胜方掠夺败方王国 WarPlunderRatio 比例的硬币；
    /// 2. （2026-10-17 已删除）革命：叛乱持续满 N 年 → 王国被推翻。
    /// 注：饥荒已移除——游戏自带饮食系统处理人口饿死，模组不再自行饿死人口。
    /// </summary>
    public static class SocialCrisisEngine
    {
        // ===== 战争掠夺：反射缓存 =====
        private static PropertyInfo _warsProp;
        private static PropertyInfo _attackerProp;
        private static PropertyInfo _defenderProp;
        private static FieldInfo _winnerField;
        private static readonly Dictionary<string, int> _warWinnerCache = new Dictionary<string, int>();

        // WarWinner 枚举值（与游戏一致）
        private const int WinnerNobody = 0;    // 进行中/无结果
        private const int WinnerAttackers = 1; // 攻方胜利
        private const int WinnerDefenders = 2; // 守方胜利

        // ===== 性能优化：复用每年扫描缓冲，避免 GC 分配 =====
        private static readonly List<Actor> _actorPool = new List<Actor>();
        private static readonly List<Actor> _actorPool2 = new List<Actor>();
        private static readonly HashSet<string> _currentWarKeys = new HashSet<string>();
        private static readonly List<string> _staleWarKeys = new List<string>();
        private static readonly List<KingdomStats> _poorestPool = new List<KingdomStats>();
        private static readonly List<Kingdom> _kingdomPool = new List<Kingdom>(3);

        // 战败结算：财富降序比较器（富人优先被扣 → 劫富济贫）
        private static readonly System.Comparison<Actor> _wealthDescCompare = (a, b) => WealthOf(b).CompareTo(WealthOf(a));

        /// <summary>每年评估一次（在 UnrestEngine.Evaluate 之后调用）。</summary>
        public static void Evaluate()
        {
            try
            {
                var cfg = UnrestConfig.Instance;
                if (!cfg.CycleEnabled) return; // 跟随经济周期开关
                if (World.world == null || World.world.units == null) return;

                WarPlunderCheck(cfg);
                // 【2026-10-17 用户指令】革命（叛乱满 N 年 → 推翻王国）已删除：
            // 除「基尼过高持续 10 年 → 暴动」外，模组不再以任何方式推翻政权。
            }
            finally
            {
                ClearWorldReferences();
            }
        }

        /// <summary>清空仅用于当前世界的 Actor 引用，保留战争 ID 跟踪状态。</summary>
        public static void ClearWorldReferences()
        {
            _actorPool.Clear();
            _actorPool2.Clear();
            _kingdomPool.Clear();
        }

        /// <summary>世界重置（新地图/新游戏）时清空战争跟踪。</summary>
        public static void Reset()
        {
            ClearWorldReferences();
            _warWinnerCache.Clear();
        }

        // ===== 1. 战争掠夺 =====

        private static void WarPlunderCheck(UnrestConfig cfg)
        {
            var wars = GetWars();
            if (wars == null) return;
            EnsureWarReflection();

            var currentKeys = _currentWarKeys;
            currentKeys.Clear();
            foreach (var war in wars)
            {
                if (war == null) continue;
                long attackerId = 0L, defenderId = 0L;
                int winner = WinnerNobody;
                try
                {
                    attackerId = (long)_attackerProp.GetValue(war);
                    defenderId = (long)_defenderProp.GetValue(war);
                    // 反射返回的 boxed 枚举不能直接 (int) unbox（抛 InvalidCastException 被 catch 吞掉
                    // → 战争掠夺对所有战争静默失效），必须经 Convert.ToInt32 转换。
                    winner = System.Convert.ToInt32(_winnerField.GetValue(war));
                }
                catch (System.Exception) { continue; }
                if (attackerId == 0L || defenderId == 0L) continue;

                string key = attackerId + "_" + defenderId;
                currentKeys.Add(key);

                // 战争刚结束（winner 由"进行中"变为有结果）→ 执行掠夺
                if (winner != WinnerNobody)
                {
                    int prev = _warWinnerCache.TryGetValue(key, out int p) ? p : WinnerNobody;
                    if (prev == WinnerNobody)
                        Plunder(attackerId, defenderId, winner, cfg);
                }
                _warWinnerCache[key] = winner;
            }

            // 清理已结束并从战争列表移除的记录
            var stale = _staleWarKeys;
            stale.Clear();
            foreach (var k in _warWinnerCache.Keys)
                if (!currentKeys.Contains(k)) stale.Add(k);
            foreach (var k in stale) _warWinnerCache.Remove(k);
        }

        /// <summary>
        /// 战败结算（两个机制配合，直接降低基尼系数）：
        /// 1) 战争损耗：掠夺额的 <see cref="UnrestConfig.WarWasteRatio"/> 比例直接"蒸发"
        ///    （战乱破坏财富、不转移给任何人），从败方富人优先扣除 → 总财富减少、富人损失绝对额更大；
        /// 2) 劫富济贫：剩余掠夺额从败方富人优先抽取，均分给败方与胜方的贫困公民。
        /// </summary>
        private static void Plunder(long attackerId, long defenderId, int winner, UnrestConfig cfg)
        {
            long winnerId = winner == WinnerAttackers ? attackerId : defenderId;
            long loserId = winner == WinnerAttackers ? defenderId : attackerId;
            var winnerKingdom = GameHelpers.FindKingdom(winnerId);
            var loserKingdom = GameHelpers.FindKingdom(loserId);
            if (loserKingdom == null || loserKingdom.units == null || loserKingdom.units.Count == 0) return;
            if (winnerKingdom == null || winnerKingdom.units == null || winnerKingdom.units.Count == 0) return;
            // 中央银行家：本国（或参战方）被掠夺后，其世界建筑被摧毁（无赔偿，战争风险真实）
            NationEngine.OnKingdomPlundered(loserId);

            // 【兼容模式 H · 2026-10-23】战争掠夺结算是**真金币流**：战损按比例蒸发 + 余额从败方
            //   富人扣走分给两国穷人（DeductCoins / AddPositiveMoney）⇒ 帝盒在管经济时让位。
            //   位置放在 OnKingdomPlundered **之后**：建筑摧毁是战争风险机制、不是经济写入，保留。
            if (Core.Compat.CompatMode.Active) return;

            // 败方成员（复用缓冲），按财富降序 → 富人优先被扣（劫富）
            var loserUnits = SnapshotUnits(loserKingdom, _actorPool);
            loserUnits.Sort(_wealthDescCompare);

            long loot = 0;
            foreach (var a in loserUnits)
                if (a != null && a.isAlive()) loot += Mathf.Max(0, Mathf.RoundToInt(a.money));
            long steal = (long)(loot * cfg.WarPlunderRatio);
            if (steal <= 0) return;

            // 1) 战争损耗：直接蒸发（不转移），从败方（富人优先）扣除
            long evap = (long)(steal * Mathf.Clamp01(cfg.WarWasteRatio));
            if (evap > 0) GameHelpers.DeductCoins(loserUnits, evap);

            // 2) 劫富济贫：剩余部分从败方（富人优先）抽取，分给败方/胜方贫困公民
            long transfer = steal - evap;
            var winnerUnits = SnapshotUnits(winnerKingdom, _actorPool2);
            long actual = 0L;
            long given = 0L;
            if (transfer > 0 && HasPoorRecipients(loserUnits, winnerUnits))
            {
                actual = GameHelpers.DeductCoins(loserUnits, transfer);
                if (actual > 0) given = GiveToPoor(loserUnits, winnerUnits, actual);
            }

            GameHelpers.Log($"[ClassicalEconomics] 战争掠夺 {WinnerName(winner)} 胜 掠夺={steal}(损耗{evap}+济贫{given}) 来自<{GameHelpers.SafeKingdomName(loserKingdom)}>");
            EventStreamService.Record(EventStreamService.TypePlunder, GameHelpers.SafeKingdomName(loserKingdom), steal);
        }

        /// <summary>安全读取生物财富（半销毁对象可能读取失败，返回 0）。</summary>
        private static float WealthOf(Actor a)
        {
            try { return Mathf.Max(0f, Mathf.RoundToInt(a.money)); } catch (System.Exception) { return 0f; }
        }

        /// <summary>单位列表存活成员的平均财富。</summary>
        private static float AvgWealth(List<Actor> units)
        {
            long sum = 0; int n = 0;
            foreach (var a in units)
            {
                if (a == null || !a.isAlive()) continue;
                sum += Mathf.Max(0, Mathf.RoundToInt(a.money));
                n++;
            }
            return n > 0 ? (float)sum / n : 0f;
        }

        private static bool HasPoorRecipients(List<Actor> losers, List<Actor> winners)
        {
            float loserLine = AvgWealth(losers) * 0.8f;
            float winnerLine = AvgWealth(winners) * 0.8f;
            foreach (var actor in losers)
                if (actor != null && actor.isAlive() && WealthOf(actor) < loserLine) return true;
            foreach (var actor in winners)
                if (actor != null && actor.isAlive() && WealthOf(actor) < winnerLine) return true;
            return false;
        }

        /// <summary>
        /// 把金额均分给"败方 + 胜方"中低于各自王国人均×0.8 的贫困公民（余数补给第一个）。
        /// 财富从败方富人（已被优先抽取）流向两国的穷人 → 直接降低基尼系数。
        /// 返回实际发放金额。
        /// </summary>
        private static long GiveToPoor(List<Actor> losers, List<Actor> winners, long amount)
        {
            float lAvg = AvgWealth(losers);
            float wAvg = AvgWealth(winners);
            float lPoor = lAvg * 0.8f;
            float wPoor = wAvg * 0.8f;

            int poorCount = 0;
            foreach (var a in losers) if (a != null && a.isAlive() && WealthOf(a) < lPoor) poorCount++;
            foreach (var a in winners) if (a != null && a.isAlive() && WealthOf(a) < wPoor) poorCount++;
            if (poorCount <= 0) return 0L;

            long per = amount / poorCount;
            long remain = amount - per * poorCount;
            long given = 0L;
            bool first = true;
            foreach (var a in losers)
            {
                if (a == null || !a.isAlive() || WealthOf(a) >= lPoor) continue;
                long give = per + (first ? remain : 0L);
                try { GameHelpers.AddPositiveMoney(a, give); given += give; } catch (System.Exception) { }
                first = false;
            }
            foreach (var a in winners)
            {
                if (a == null || !a.isAlive() || WealthOf(a) >= wPoor) continue;
                long give = per + (first ? remain : 0L);
                try { GameHelpers.AddPositiveMoney(a, give); given += give; } catch (System.Exception) { }
                first = false;
            }
            return given;
        }

        // ===== 2. 革命与政权更迭 =====





        // ===== 反射辅助（战争检测）=====

        private static System.Collections.IEnumerable GetWars()
        {
            try
            {
                if (_warsProp == null)
                {
                    _warsProp = typeof(DiplomacyHelpers).GetProperty("wars",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                }
                return _warsProp?.GetValue(null) as System.Collections.IEnumerable;
            }
            catch (System.Exception) { return null; }
        }

        private static void EnsureWarReflection()
        {
            if (_attackerProp != null) return;
            var t = typeof(WarData);
            _attackerProp = t.GetProperty("main_attacker");
            _defenderProp = t.GetProperty("main_defender");
            _winnerField = t.GetField("winner");
        }

        // ===== 通用辅助 =====

        /// <summary>从 kingdom.units 取出存活 Actor 到指定复用缓冲（不分配新 List）。</summary>
        private static List<Actor> SnapshotUnits(Kingdom kingdom, List<Actor> pool)
        {
            pool.Clear();
            if (kingdom.units == null) return pool;
            pool.AddRange(kingdom.units);
            return pool;
        }

        private static string WinnerName(int winner)
            => winner == WinnerAttackers ? "攻方" : "守方";
    }
}

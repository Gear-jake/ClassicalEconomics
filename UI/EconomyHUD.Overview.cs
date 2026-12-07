using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using EconomyMod.Core;
using EconomyMod.Models;
using EconomyMod.Services;

namespace EconomyMod.UI
{
    /// <summary>【W2 分层】EconomyHUD 的概览层：周期/阶段徽章、关键统计卡片、会话时长与阶段名格式化。</summary>
    public partial class EconomyHUD : FloatingWindow
    {
        private void BuildOverview()
        {
            float contentW = Mathf.Max(150f, _panelRect.rect.width - Padding * 2f - 16f);
            var phase = EconomyCycleModulator.CurrentPhase;

            // 周期 + 阶段徽章
            AddLine(UIHelpers.Lf("overview_cycle", EconomyEngine.CycleIndex), true);
            _lines.Add(UIComponents.CreatePhaseBadge(_content.transform, phase,
                PhaseName(phase), _gameFont, contentW * 0.5f, Fs(1f)));
            AddLine(UIHelpers.Lf("cycle_detail",
                EconomyCycleModulator.PhaseDuration,
                EconomyCycleModulator.GrowthRate.ToString("+0.0%;-0.0%"),
                UIHelpers.FormatCompact((long)EconomyCycleModulator.BubbleValue)),
                color: new Color(0.8f, 0.9f, 0.7f));
            AddLine("");

            // 核心指标卡（单行，窗口缩放保证不溢出；v0.9.1 恢复单行布局）
            // 不显示人口：配合人口倍数类模组时单位数会被放大，数字失真且出戏（v0.94 移除）
            var stats = new (string, string, Color)[]
            {
                // 【兼容模式 2026-10-23】兼容模式下这格装的是帝盒的财政数（金库/收入），不是我们的 GDP ⇒ 标签跟着换。
                (Core.Compat.CompatMode.Active ? UIHelpers.L("hud_label_fiscal") : "GDP", UIHelpers.FormatCompact((long)EconomyEngine.GlobalGDP), UIStyles.Gold),
                (UIHelpers.L("col_avg"), EconomyEngine.AvgWealth.ToString("F1"), UIStyles.Info),
                (UIHelpers.L("col_gini"), EconomyEngine.GiniCoefficient.ToString("F3"), GiniColor(EconomyEngine.GiniCoefficient)),
                (UIHelpers.L("stat_bubble"), UIHelpers.FormatCompact((long)EconomyCycleModulator.BubbleValue), UIStyles.Warning)
            };
            _lines.Add(UIComponents.CreateStatGrid(_content.transform, stats, _gameFont, contentW, Fs(1f)));

            // 内存状态行（清理开启时显示）：把"模组+游戏共享的托管堆"与"游戏本体 Unity 原生内存"
            // 分项展示，用于判断内存增长来源；上次清理信息来自 MemoryCleanupEngine
            var mcCfg = UnrestConfig.Instance;
            if (mcCfg != null && mcCfg.MemoryCleanupEnabled)
            {
                string cleanupLine = MemoryCleanupEngine.LastCleanupRealtime < 0f
                    ? UIHelpers.L("hud_mem_cleanup_pending")
                    : UIHelpers.Lf("hud_mem_cleanup", FormatSessionTime(MemoryCleanupEngine.LastCleanupRealtime),
                        MemoryCleanupEngine.FormatMb(System.Math.Max(0L, MemoryCleanupEngine.LastFreedBytes)),
                        MemoryCleanupEngine.LastShrunkCount.ToString());
                _lines.Add(UIComponents.CreateStatusRow(_content.transform, cleanupLine,
                    UIStyles.TextMuted, _gameFont, contentW, Fs(1f)));

                long unityUsed = MemoryCleanupEngine.UnityUsedBytes;
                long unityReserved = MemoryCleanupEngine.UnityReservedBytes;
                _lines.Add(UIComponents.CreateStatusRow(_content.transform,
                    UIHelpers.Lf("hud_mem_usage",
                        MemoryCleanupEngine.FormatMb(MemoryCleanupEngine.ManagedHeapBytes),
                        unityUsed < 0 ? UIHelpers.L("hud_mem_na") : MemoryCleanupEngine.FormatMb(unityUsed),
                        unityReserved < 0 ? UIHelpers.L("hud_mem_na") : MemoryCleanupEngine.FormatMb(unityReserved)),
                    UIStyles.TextMuted, _gameFont, contentW, Fs(1f)));
                AddLine("");
            }

            // 王国排行 / 【兼容模式·帝国排行】2026-10-23：检测到帝盒且玩家选了帝国榜时，改用帝盒的帝国级数据（Empire.CurrentMoney）。
            bool empireMode = Core.Compat.CompatMode.Active && Services.UiPrefs.RankMode == 1;
            _lines.Add(UIComponents.CreateSectionHeader(_content.transform,
                UIHelpers.L(empireMode ? "overview_empires" : "overview_kingdoms"), _gameFont, contentW, Fs(1f)));
            _lines.Add(UIComponents.CreateKingdomHeader(_content.transform, _gameFont, contentW, Fs(1f), empireMode));
            var top = empireMode ? new List<EconomyMod.Models.KingdomStats>() : EconomyEngine.TopKingdoms(8);
            if (top.Count == 0)
            {
                AddLine(UIHelpers.L("overview_no_kingdom"), color: UIStyles.TextMuted);
            }
            int rank = 1;
            foreach (var k in top)
            {
                _lines.Add(UIComponents.CreateKingdomRow(_content.transform, rank, k.KingdomName,
                    UIHelpers.FormatCompact(k.GDP), (Core.Compat.CompatMode.Active && k.AvgWealth < 0.05f) ? "—" : k.AvgWealth.ToString("F1"), k.GiniCoefficient.ToString("F2"),
                    _gameFont, contentW, rank == 1, Fs(1f)));
                rank++;
            }

            // 【兼容模式·帝国排行】按帝盒 Empire.CurrentMoney 排序（不做派生）；人均 = 帝国金库 ÷ 成员王国人口，取不到给「—」
            if (empireMode)
            {
                var rows = new List<(string name, long money, float pop)>();
                try
                {
                    if (World.world != null && World.world.kingdoms != null)
                    {
                        var seen = new HashSet<string>();
                        foreach (var kk in World.world.kingdoms)
                        {
                            if (kk == null || kk.data == null) continue;
                            string en; long em; int mem;
                            if (!Core.Compat.Capabilities.Empire.TryKingdom(kk, out en, out em, out mem)) continue;
                            if (string.IsNullOrEmpty(en)) en = "Empire";
                            if (!seen.Add(en)) continue;
                            float rp;
                            Core.Compat.Capabilities.Population.TryKingdom(kk, out rp);
                            rows.Add((en, em, rp));
                        }
                    }
                }
                catch (System.Exception) { }
                rows.Sort((a, b) => b.money.CompareTo(a.money));
                int er = 1;
                foreach (var r in rows)
                {
                    string pc = r.pop > 0.5f ? (r.money / r.pop).ToString("F1") : "—";
                    _lines.Add(UIComponents.CreateKingdomRow(_content.transform, er, r.name,
                        UIHelpers.FormatCompact(r.money), pc, "—",
                        _gameFont, contentW, er == 1, Fs(1f)));
                    er++;
                    if (er > 8) break;
                }
            }
            // 社会动荡状态
            _lines.Add(UIComponents.CreateSectionHeader(_content.transform,
                UIHelpers.L("unrest_state_title"), _gameFont, contentW, Fs(1f)));
            int stateCount = 0;
            foreach (var k in top)
            {
                int st = UnrestEngine.GetState(k.KingdomId, out int elapsed);
                if (st == 1)
                {
                    _lines.Add(UIComponents.CreateStatusRow(_content.transform,
                        UIHelpers.Lf("unrest_state_accum", k.KingdomName, elapsed),
                        UIStyles.Warning, _gameFont, contentW, Fs(1f)));
                    stateCount++;
                }
                else if (st == 2)
                {
                    _lines.Add(UIComponents.CreateStatusRow(_content.transform,
                        UIHelpers.Lf("unrest_state_active", k.KingdomName),
                        UIStyles.Danger, _gameFont, contentW, Fs(1f)));
                    stateCount++;
                }
                else if (st == 3)
                {
                    _lines.Add(UIComponents.CreateStatusRow(_content.transform,
                        UIHelpers.Lf("unrest_state_uprising", k.KingdomName),
                        UIStyles.Negative, _gameFont, contentW, Fs(1f)));
                    stateCount++;
                }
            }
            if (stateCount == 0)
            {
                AddLine(UIHelpers.L("unrest_state_none"), color: UIStyles.TextMuted);
            }
            // 【P0 修复】GiniThreshold 在 AddLine 的参数求值阶段被解引用，Instance 为 null 时连兜底文案都打不出来
            // → 先取局部判空；null 时整行不显示（不要退化成 0.000，那会把阈值显示成「0」，比不显示更误导）。
            try
            {
                var unrestCfg = UnrestConfig.Instance;
                if (unrestCfg != null)
                    AddLine(UIHelpers.Lf("unrest_state_threshold", unrestCfg.GiniThreshold.ToString("F3")),
                        color: new Color(0.7f, 0.85f, 0.7f));
            }
            catch (System.Exception) { }
        }

        /// <summary>基尼语义色（≥0.7 红 / ≥0.55 琥珀 / 其他弱色）。</summary>
        private static Color GiniColor(float gini)
        {
            return gini >= 0.7f ? UIStyles.Danger : gini >= 0.55f ? UIStyles.Warning : UIStyles.TextSecondary;
        }

        /// <summary>会话运行时长（Time.realtimeSinceStartup 秒）格式化为 HH:mm:ss 或 mm:ss。</summary>
        private static string FormatSessionTime(float realtimeSeconds)
        {
            int t = Mathf.Max(0, (int)realtimeSeconds);
            int h = t / 3600, m = (t % 3600) / 60, s = t % 60;
            return h > 0 ? $"{h:D2}:{m:D2}:{s:D2}" : $"{m:D2}:{s:D2}";
        }

        /// <summary>经济周期阶段名（本地化）。</summary>
        private static string PhaseName(EconomyPhase p)
        {
            switch (p)
            {
                case EconomyPhase.Boom:       return UIHelpers.L("cycle_phase_boom");
                case EconomyPhase.Recession:  return UIHelpers.L("cycle_phase_recession");
                case EconomyPhase.Depression: return UIHelpers.L("cycle_phase_depression");
                default:                      return UIHelpers.L("cycle_phase_recovery");
            }
        }
    }
}

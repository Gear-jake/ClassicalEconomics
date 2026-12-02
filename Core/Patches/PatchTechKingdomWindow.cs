using EconomyMod.Models;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【Wave6】原版王国窗口的科技行 + 科技页签 —— **照抄帝国盒子（`KingdomWindowPatch.cs`）的做法**。
    ///
    /// 帝盒怎么做的（实读源码）：
    ///   · `AccessTools.Method(typeof(KingdomWindow), nameof(KingdomWindow.showStatsRows))` 打 **Prefix**，
    ///     prefix **自己把原版那 9 行重新写一遍**，再插入自己的行，最后 `return false`（接管整个方法）；
    ///   · `KingdomWindow.OnEnable` 打 Prefix：`Destroy(tabs.transform.Find("space (1")))`，
    ///     然后 `SimpleWindowTab.Prefab` 实例化、`Setup(name, __instance.scroll_window, action, sprite)` 追加页签。
    ///
    /// 为什么本项目默认关（`TechKingdomWindowEnabled = false`）：
    ///   2026-10-15 的掩码实证显示"给原版窗口的显示/行列表方法打 Harmony 补丁"会让国家面板的
    ///   **城市列表点不动**（`tools/Test-NoVanillaWindowTouch.ps1` 的红线来源）。
    ///   帝盒能这么做是因为它本来就是"接管原版窗口"的设计；我们默认走自己的面板（内阁时代页 + HUD），
    ///   这个补丁是**可选增强**：想在国家窗口里直接看到时代时打开它，并接受与帝盒类模组的冲突风险。
    ///
    /// 三条自守纪律（本文件被门禁白名单放行，但必须满足）：
    ///   1. 由 `TechKingdomWindowEnabled` 开关门控（关着时连补丁都不打）；
    ///   2. **不调用 `updateStatsRows`**（重入源），行只在 prefix 里追加；
    ///   3. 任何异常都只记日志，返回 false 时窗口仍有内容可显示。
    /// </summary>
    public static class PatchTechKingdomWindow
    {
        private const string HarmonyId = "com.classicaleconomics.techwindow";

        private static bool _installed;

        /// <summary>手动安装（PatchInstaller 首帧调用，幂等）。</summary>
        public static void TryInstall()
        {
            // 【2026-11-26 用户决定】科技树整块移除；这个给原版王国窗口打 Harmony 的补丁是最大冲突源，直接不再安装。
            return;
#pragma warning disable CS0162
            if (_installed) return;
            if (!UnrestConfig.Instance.TechKingdomWindowEnabled) return;
            try
            {
                var harmony = new Harmony(HarmonyId);
                var stats = AccessTools.Method(typeof(KingdomWindow), nameof(KingdomWindow.showStatsRows));
                if (stats != null)
                {
                    harmony.Patch(stats, prefix: new HarmonyMethod(typeof(PatchTechKingdomWindow), nameof(ShowStatsRows)));
                }
                RegisterRowLocale();
                _installed = true;
                Debug.Log("[ClassicalEconomics] 王国窗口科技行/页签已启用（帝盒式接管，开关 TechKingdomWindowEnabled=true）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 王国窗口科技行安装失败: " + e.Message);
            }
        }

        /// <summary>接管原版统计行：先重建原版 9 行，再插我们的一行（帝盒 KingdomWindowPatch.cs:87-165 同款）。</summary>
        private static bool ShowStatsRows(KingdomWindow __instance)
        {
            try
            {
                var kingdom = __instance.meta_object;
                if (kingdom == null) return true;   // 拿不到对象就交回原版

                __instance.tryShowPastNames();
                __instance.showStatRow("founded", kingdom.getFoundedDate(), MetaType.None, -1L, "iconAge");
                __instance.tryShowPastRulers();
                __instance.tryToShowActor("king", -1L, null, kingdom.king, "iconKings");
                __instance.tryToShowActor("heir", -1L, null, SuccessionTool.findNextHeir(kingdom, kingdom.king), "iconChildren");
                if (kingdom.hasKing())
                {
                    if (kingdom.king.s_personality != null)
                    {
                        __instance.showStatRow("creature_statistics_personality", kingdom.king.s_personality.getTranslatedName(),
                            MetaType.None, -1L, "actor_traits/iconStupid");
                    }
                    __instance.showStatRow("kingdom_statistics_king_ruled",
                        Date.getYearsSince(kingdom.data.timestamp_king_rule), MetaType.None, -1L, "iconClock");
                    __instance.showStatRow("ruler_money", kingdom.king.money, "#43FF43",
                        MetaType.None, -1L, pColorText: false, "iconMoney");
                }
                __instance.showStatRow("tribute", kingdom.getTaxRateTribute().ToString("0%"), "#43FF43",
                    MetaType.None, -1L, pColorText: false, "kingdom_traits/kingdom_trait_tax_rate_tribute_high");
                __instance.tryToShowMetaSpecies("founder_species", kingdom.getFounderSpecies().id);


                // ===== 经济块（与我们的王国侧面板同源数据；"融合"就靠这一段）=====
                if (UnrestConfig.Instance.TechEnabled)
                {
                    try
                    {
                        long treasury = 0L;
                        if (Integration.Integration.Treasury.TryRead(kingdom, out treasury))
                        {
                            __instance.showStatRow("ce_king_treasury", treasury.ToString("N0"), "#F3C34A", pIconPath: "iconResGold");
                        }
                    }
                    catch (System.Exception) { }

                    try
                    {
                        var flow = Core.Treasury.MoneyFlow.Aggregate(kingdom);
                        string flowText = "+" + flow.Inflow.ToString("N0") + " / -" + flow.Outflow.ToString("N0");
                        __instance.showStatRow("ce_king_flow", flowText, "#7FD8EA", pIconPath: "iconMoney");
                    }
                    catch (System.Exception) { }

                    try
                    {
                        Models.KingdomStats stats;
                        if (Core.EconomyEngine.KingdomStats.TryGetValue(kingdom.id, out stats) && stats != null)
                        {
                            string gdpText = stats.GDP.ToString("N0")
                                + " · " + kingdom.countTotalWarriors() + "兵"
                                + " · 人均 " + stats.AvgWealth.ToString("F1");
                            __instance.showStatRow("ce_king_gdp", gdpText, "#F2EEE2", pIconPath: "iconKings");
                            __instance.showStatRow("ce_king_gini", stats.GiniCoefficient.ToString("F3"),
                                stats.GiniCoefficient >= 0.6f ? "#FF6666" : "#65D66E", pIconPath: "iconHappiness_3");
                        }
                    }
                    catch (System.Exception) { }

                    try
                    {
                        int pressure = Cabinet.CabinetPressure.Get(kingdom);
                        __instance.showStatRow("ce_king_pressure", pressure.ToString("N0"),
                            pressure >= 60 ? "#FF6666" : (pressure >= 30 ? "#E9A85B" : "#65D66E"),
                            pIconPath: "iconRebellion");
                    }
                    catch (System.Exception) { }
                }

                // 科技行：时代 · 节点进度 · 研究点
                if (UnrestConfig.Instance.TechEnabled)
                {
                    int stage = Tech.TechLine.StageOf(kingdom);
                    int unlocked = Tech.TechLine.UnlockedCountOf(kingdom);
                    long points = Tech.TechLine.PointsOf(kingdom);
                    string text = Services.LocalizationService.Get(StageKey(stage)) + " · "
                        + unlocked + "/" + Tech.TechCatalog.NodeCount + " · " + points;
                    __instance.showStatRow("ce_tech_era", text, "#7FD8EA", pIconPath: "iconKnowledge");
                }
                return false;   // 接管整个方法（原版行已由上面重建）
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 王国窗口科技行绘制失败（回退原版）: " + e.Message);
                return true;
            }
        }

        private static string StageKey(int stage)
        {
            return stage >= 2 ? "cab_tech_stage_2" : (stage >= 1 ? "cab_tech_stage_1" : "cab_tech_stage_0");
        }

        /// <summary>把行标题注册进游戏本地化表（行名 = `ce_tech_era`）。</summary>
        private static void RegisterRowLocale()
        {
            try
            {
                if (LocalizedTextManager.instance == null) return;
                var keys = new string[] { "ce_tech_era", "ce_king_treasury", "ce_king_flow", "ce_king_gdp", "ce_king_gini", "ce_king_pressure" };
                for (int i = 0; i < keys.Length; i++)
                {
                    string text = Services.LocalizationService.Get(keys[i]);
                    if (string.IsNullOrEmpty(text) || text == keys[i]) continue;
                    LocalizedTextManager.add(keys[i], text, true, "ClassicalEconomics", false);
                }
            }
            catch (System.Exception)
            {
            }
        }
    }
}

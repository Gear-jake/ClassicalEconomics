using System.Collections.Generic;
using EconomyMod.Core.Cabinet;
using EconomyMod.Core;
using EconomyMod.Core.Nation;
using EconomyMod.Models;
using EconomyMod.Services;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>【W2 分层】内阁窗口的"政务页"层：法典（法律/国策）、认领、中央银行、财政、政策、法令、本体建筑。
    /// 城市 / 王国两块面板**不在这里** —— 按用户要求改为"打开原版城市窗口 / 原版国家面板时自动出现"
    /// 的独立侧面板（见 <see cref="CitySidePanel"/> / <see cref="KingdomSidePanel"/>）。</summary>
    public partial class CabinetWindow : FloatingWindow
    {
        // 【W3-A 2026-11-12】BuildLawPage / BuildLawEffectSummary / BuildLawRow / BuildLawPolicyRow
        //   随法典系统整体删除（用户：「法典完全删掉」）。内阁页签同步从 7 个减到 5 个。

        private void BuildClaimSection()
        {
            AddLine(UIHelpers.L("cabinet_no_nation"), UIStyles.Gold, 13f);
            AddLine(UIHelpers.L("cabinet_claim_hint"), Muted, 12f);
            AddDivider(DividerColor);

            if (World.world == null || World.world.kingdoms == null)
            {
                AddLine(UIHelpers.L("picker_empty"), Muted, 12f);
                return;
            }
            var kingdomList = new List<Kingdom>(World.world.kingdoms);
            kingdomList.Sort((a, b) =>
            {
                long ga = 0, gb = 0;
                if (EconomyEngine.KingdomStats.TryGetValue(a.data.id, out var ka)) ga = (long)ka.GDP;
                if (EconomyEngine.KingdomStats.TryGetValue(b.data.id, out var kb)) gb = (long)kb.GDP;
                return gb.CompareTo(ga);
            });

            int shown = 0;
            foreach (var kingdom in kingdomList)
            {
                if (kingdom == null || kingdom.data == null) continue;
                if (shown >= 12) break;
                string name = GameHelpers.SafeKingdomName(kingdom);
                long gdp = 0;
                if (EconomyEngine.KingdomStats.TryGetValue(kingdom.data.id, out var ks)) gdp = (long)ks.GDP;
                var btn = UIHelpers.CreateButton(
                    UIHelpers.Lf("cabinet_claim_row", name, gdp),
                    CurPage.transform, -1, Fs(30f), _gameFont, BtnGood, Fs(12f));
                long kid = kingdom.data.id;
                btn.onClick.AddListener(() =>
                {
                    // 【0-E】认领/换国也走命令门：换国冷却、玩法开关、结算期都在门里判并给原因
                    var _r = NationCommand.Try(NationAction.Claim, new NationCommandArgs
                    { Kingdom = GameHelpers.FindKingdom(kid) });
                    if (_r.Ok) RefreshNow();
                });
                CurLines.Add(btn.gameObject);
                shown++;
            }
            if (shown == 0) AddLine(UIHelpers.L("picker_empty"), Muted, 12f);
        }

        // ===== 已认领页面 =====

        // 【W3-A 2026-11-12】BuildBankPage / BuildTierRow 随银行系统整体删除
        //   （用户：「银行完全删掉」）。三要素档位、预设通道、风险灯、商业政策/税收全部不再存在。

        private void BuildFinancePage()
        {
            int year = SafeYear();
            // 待决事件区（S3-2）：有挂起抉择事件时置顶显示，无则零占位
            if (DecisionEvents.PendingCount > 0) BuildPendingEventsRow();
            AddLine(UIHelpers.Lf("cabinet_nation", NationEngine.NationName), UIStyles.Gold, 14f);
            string rulerDesc = RulerEngine.DescribeRuler(NationEngine.NationKingdomId);
            if (rulerDesc != null)
                AddLine(UIHelpers.Lf("cabinet_ruler", rulerDesc), Muted, 11f);
            // 【兼容模式 2026-10-23】兼容模式下我们的国库让位（NationEngine.Treasury 恒 0）⇒ 显示帝盒自己的王国金库余额。
            long _showTreasury = NationEngine.Treasury;
            try
            {
                if (Core.Compat.CompatMode.Active)
                {
                    long _ecT;
                    var _kRef = GameHelpers.FindKingdom(NationEngine.NationKingdomId);
                    if (_kRef != null && Core.Compat.CompatMetrics.TryKingdomTreasury(_kRef, out _ecT)) _showTreasury = _ecT;
                }
            }
            catch (System.Exception) { }
            AddLine(UIHelpers.Lf("cabinet_treasury", NationEngine.FormatGold(_showTreasury)),
                UIStyles.Gold, 14f);
            // 【兼容模式 · 2026-10-23】上期收入/支出改读帝盒该王国的总账（Report 的 income/expense），取不到就用原值。
            long _inc = NationEngine.LastIncome, _exp = 0L;
            try
            {
                if (Core.Compat.CompatMode.Active)
                {
                    var _kF = GameHelpers.FindKingdom(NationEngine.NationKingdomId);
                    long _i2, _e2, _b2;
                    if (_kF != null && Core.Compat.CompatMetrics.TryKingdomFiscal(_kF, out _i2, out _e2, out _b2)) { _inc = _i2; _exp = _e2; }
                }
            }
            catch (System.Exception) { }
            AddLine(UIHelpers.Lf("cabinet_flow", NationEngine.FormatGold(_inc),
                NationEngine.FormatGold(_exp)), Muted, 12f);
            int cooldown = NationEngine.LastSwitchYear + 10 - year;
            if (cooldown > 0)
                AddLine(UIHelpers.Lf("cabinet_switch_cooldown", cooldown), Muted, 12f);
            AddDivider(DividerColor);
            BuildGdpChart();
            BuildRecordSection();

            // 【玩家诉求】允许"不想扮演国家时退出"——原先只有国王灭亡才会自动解绑，
            // 玩家认领后无法主动退出。两步确认避免误触清空金库。
            AddDivider(DividerColor);
            BuildLeaveNationRow();
        }

        /// <summary>退出国家扮演（两步确认）。退出后金库清零、政策解除，可随时重新认领。</summary>
        private void BuildLeaveNationRow()
        {
            var btn = UIHelpers.CreateButton(
                UIHelpers.L(_leaveArmed ? "cabinet_leave_confirm" : "cabinet_leave_nation"),
                CurPage.transform, -1, Fs(30f), _gameFont, _leaveArmed ? BtnBad : BtnColor, Fs(12f));
            btn.onClick.AddListener(() =>
            {
                if (!_leaveArmed)
                {
                    _leaveArmed = true;   // 首次点击：进入待确认态
                    RefreshNow();
                    return;
                }
                _leaveArmed = false;
                NationEngine.Unbind("toast_nation_leave");
                RefreshNow();
            });
            CurLines.Add(btn.gameObject);
            AddLine(UIHelpers.L("cabinet_leave_hint"), Muted, 10f);
        }

        private void BuildPolicyPage()
        {
            int year = SafeYear();
            var cfg = UnrestConfig.Instance;
            AddLine(UIHelpers.Lf("cabinet_policies", NationEngine.SlotCount, cfg.PolicySlots), UIStyles.Gold, 13f);
            AddLine(UIHelpers.L("cabinet_policy_hint"), Muted, 11f);
            AddDivider(DividerColor);
            for (int kind = 0; kind < NationEngine.PolicyKindCount; kind++)
            {
                BuildPolicyRow((NationEngine.PolicyKind)kind, year);
                AddLine("", Muted, 4f);
            }
        }

        private void BuildDecreePage()
        {
            int year = SafeYear();
            AddLine(UIHelpers.L("cabinet_decrees"), UIStyles.Gold, 13f);
            AddLine(UIHelpers.L("cabinet_decree_hint"), Muted, 11f);
            AddDivider(DividerColor);
            BuildDecreeRow("nation_decree_relief", UIHelpers.Lf("cabinet_decree_cost_relief"), year < NationEngine.ReliefReadyYear,
                () => { var _r = NationCommand.Try(NationAction.DecreeRelief); if (_r.Ok) RefreshNow(); });
            BuildDecreeRow("nation_decree_festival", UIHelpers.Lf("cabinet_decree_cost_festival"), year < NationEngine.FestivalReadyYear,
                () => { var _r = NationCommand.Try(NationAction.DecreeFestival); if (_r.Ok) RefreshNow(); });
            AddLine("", Muted, 6f);
            BuildNativeBuildings();
        }

        /// <summary>原版建筑放置区（RulerBox 式）：点建筑 → 放置模式 → 鼠标点击地图（本国领土）。
        /// 建筑 ID 按本国种族拼接（house_human_3 等）；放置模式时黄字提示。</summary>
        private void BuildNativeBuildings()
        {
            AddLine(UIHelpers.L("cabinet_build_native"), UIStyles.Gold, 13f);
            if (NationEngine.IsNativePlacing)
            {
                AddLine(UIHelpers.Lf("cabinet_place_mode", NationEngine.NativeBuildName), UIStyles.Warning, 12f);
            }
            else
            {
                AddLine(UIHelpers.L("cabinet_place_hint"), Muted, 11f);
            }

            string race = ""; // 本国种族（如 human）；取不到时走通用 ID
            var kingdom = GameHelpers.FindKingdom(NationEngine.NationKingdomId);
            if (kingdom != null)
            {
                try
                {
                    var raceAsset = kingdom.getActorAsset();
                    if (raceAsset != null) race = raceAsset.id;
                }
                catch (System.Exception) { }
            }

            // 建筑清单：(基础ID, 后缀模式, 显示键, 通用ID兜底)
            //   · 后缀 "_N"  → `<base>_<race>_N`（如 house_human_2）
            //   · 后缀 "@"   → `<base>_<race>`  （如 barracks_human / watch_tower_human）
            //   · 后缀 ""    → 无种族前缀的通用 ID（如 well / mine / statue / bonfire）
            // 【2026-10-16 修正·实机取证】原版建筑库全量 618 项由游戏自己吐出（探针日志），据此：
            //   ① 房屋是 house_human_1..5 五档，此前只列了 1/3/5 ⇒ **补回 2 与 4**；
            //   ② `barracks` / `watch_tower` **不存在**（真 id 是 barracks_human / watch_tower_human），
            //      此前点它们只会弹「当前游戏版本无对应建筑资源」；
            //   ③ 清单末尾统一过一遍存在性过滤（AssetManager.buildings.get != null），
            //      取不到的一律**不显示**并打一行日志 —— 以后游戏改 id 也不会再出现死按钮。
            var defs = new (string Base, string Suffix, string Key, string Plain)[]
            {
                ("house", "_1", "build_native_house_t1", "house_1"),
                ("house", "_2", "build_native_house_t2", "house_2"),
                ("house", "_3", "build_native_house_t3", "house_3"),
                ("house", "_4", "build_native_house_t4", "house_4"),
                ("house", "_5", "build_native_house_t5", "house_5"),
                ("barracks", "@", "build_native_barracks", "barracks"),
                ("watch_tower", "@", "build_native_watchtower", "watch_tower"),
                ("well", "", "build_native_well", "well"),
                ("mine", "", "build_native_mine", "mine"),
                ("statue", "", "build_native_statue", "statue"),
                ("hall", "_0", "build_native_hall", "hall_human_0"),
                ("windmill", "_0", "build_native_windmill", "windmill_human_0"),
                ("bonfire", "", "build_native_bonfire", "bonfire"),
                // 【2026-10-17 用户要求「加入」】以下 6 个原版建筑已在反编译库里核实存在
                // （library_human / market_human / temple_human / tent_human / docks_human /
                //  fishing_docks_human），全部走种族后缀 "@" 模式；末尾的存在性过滤仍会兜底
                // （取不到 id 就不显示并打日志），所以以后游戏改 id 也不会出现死按钮。
                ("library", "@", "build_native_library", "library"),
                ("market", "@", "build_native_market", "market"),
                ("temple", "@", "build_native_temple", "temple"),
                ("tent", "@", "build_native_tent", "tent"),
                ("docks", "@", "build_native_docks", "docks"),
                ("fishing_docks", "@", "build_native_fishing_docks", "fishing_docks"),
            };

            // 先按存在性过滤成"可放置"清单，再排版（保证不出现点了没反应的按钮）
            var ready = new System.Collections.Generic.List<(string Id, string Key)>(defs.Length);
            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];
                string id = ComposeNativeBuildId(d.Base, d.Suffix, d.Plain, race);
                if (!NativeBuildExists(id))
                {
                    UnityEngine.Debug.Log("[ClassicalEconomics] 原版建筑 " + id + " 不存在，已从「兴建原版建筑」清单隐藏");
                    continue;
                }
                ready.Add((id, d.Key));
            }

            for (int i = 0; i < ready.Count; i += 3)
            {
                var row = NewRow(3, 28f, fill: true);
                for (int j = i; j < i + 3 && j < ready.Count; j++)
                {
                    var item = ready[j];
                    string label = UIHelpers.L(item.Key);
                    string id = item.Id;
                    AddRowButton(row, label, BtnGood, () =>
                    {
                        // 【0-E】放置模式也走命令门（资产存在性 / 结算期 / 未认领都在门里判）
                        var _r = NationCommand.Try(NationAction.BeginNativePlacement,
                            new NationCommandArgs { AssetId = id, DisplayName = label });
                        if (_r.Ok) RefreshNow();
                    });
                }
            }
        }

        /// <summary>按后缀模式拼原版建筑 id（种族优先，取不到种族时退回通用 id）。</summary>
        private static string ComposeNativeBuildId(string pBase, string pSuffix, string pPlain, string race)
        {
            if (string.IsNullOrEmpty(pSuffix)) return pPlain;                 // 通用 id
            if (string.IsNullOrEmpty(race)) return pPlain;                    // 没种族 ⇒ 兜底
            if (pSuffix == "@") return pBase + "_" + race;                    // barracks_human
            return pBase + "_" + race + pSuffix;                             // house_human_2
        }

        /// <summary>该原版建筑 id 在当前游戏版本里真的存在吗（fail-closed：取不到就当没有）。</summary>
        private static bool NativeBuildExists(string id)
        {
            try { return !string.IsNullOrEmpty(id) && AssetManager.buildings.get(id) != null; }
            catch (System.Exception) { return false; }
        }
    }
}

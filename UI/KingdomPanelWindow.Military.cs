using System;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Core.Military;

namespace EconomyMod.UI
{
    public partial class KingdomPanelWindow
    {
        /// <summary>当前选中的军团（行军指挥用；只存 id，对象每次现取，避免抓到已回收的 Army）。</summary>
        private static long _milSelectedArmyId;

        /// <summary>
        /// 军事页：左栏 = 军队一览（点行选中），中栏 = 花钱列装 / 军队动员，右栏 = 行军指挥。
        /// 三个能力各自的业务都在 Core/Military 里，这里只做「显示 + 一次调用」。
        /// </summary>
        private void BuildMilitary(Kingdom kingdom)
        {
            // 【纪律】页面每次都整块重建：先把心跳叫醒，读档后第一次进这页就能补跑到期/上浮。
            try { ArmyMobilization.EnsureTicker(); } catch (Exception) { }

            var armies = new List<Army>();
            if (kingdom != null && World.world != null && World.world.armies != null)
            {
                try
                {
                    var list = World.world.armies.list;
                    if (list != null)
                        for (int i = 0; i < list.Count; i++)
                        {
                            var army = list[i];
                            if (army == null || army.isRekt()) continue;
                            if (army.getKingdom() != kingdom) continue;
                            armies.Add(army);
                        }
                }
                catch (Exception) { }
            }

            var selected = SelectedArmy(armies);

            BuildMilitaryRoster(armies, selected);
            UseColumn(1);
            BuildProcurement(kingdom);
            BuildMobilization(kingdom);
            UseColumn(2);
            BuildMarch(selected);
        }

        // ===== 左栏：军队一览（点行 = 选中） =====

        private void BuildMilitaryRoster(List<Army> armies, Army selected)
        {
            UseColumn(0);
            Header(UIHelpers.L("kp_mil_armies"));
            if (World.world == null || World.world.armies == null)
            {
                Lines(UIHelpers.L("kp_mil_no_data"));
                return;
            }
            if (armies == null || armies.Count == 0)
            {
                Lines(UIHelpers.L("kp_mil_armies_none"));
                return;
            }

            for (int i = 0; i < armies.Count; i++)
            {
                var army = armies[i];
                if (army == null || army.isRekt()) continue;
                long id = SafeArmyId(army);
                int count = 0;
                try { count = ArmyRegistry.StrengthOf(army); } catch (Exception) { count = 0; }
                bool isSel = selected != null && SafeArmyId(selected) == id;

                LinkRow(ArmyRegistry.LabelOf(army),
                    (isSel ? "▶ " : string.Empty) + count.ToString("N0") + " " + UIHelpers.L("kp_mil_people"),
                    () => { _milSelectedArmyId = SafeArmyId(army); RefreshNow(); }, army, "army");

                if (!isSel) continue;

                Actor captain = null; City city = null;
                try { captain = army.getCaptain(); } catch (Exception) { }
                try { city = army.getCity(); } catch (Exception) { }
                Row(UIHelpers.L("kp_mil_captain"), captain != null ? Safe(() => captain.getName()) : "-");
                Row(UIHelpers.L("kp_mil_home"), city != null ? GameHelpers.SafeCityName(city) : "-");
                Row(UIHelpers.L("kp_mil_arms"), WeaponSummary(army), Cyan);
                Sep();
            }
            Lines(UIHelpers.L("kp_mil_caption"));
        }

        // ===== 中栏①：花钱列装 =====

        private void BuildProcurement(Kingdom kingdom)
        {
            Header(UIHelpers.L("kp_mil_proc_title"));
            if (kingdom == null)
            {
                Lines(UIHelpers.L("kp_mil_no_data"));
                return;
            }

            string block = EquipProcurement.BlockReason();
            int count = 0, unitCost = 0;
            long total = 0L;
            string weapon = string.Empty;
            try { EquipProcurement.Estimate(kingdom, out count, out unitCost, out total, out weapon); }
            catch (Exception) { }

            Row(UIHelpers.L("kp_mil_proc_weapon"), string.IsNullOrEmpty(weapon) ? "-" : weapon, Cyan);
            Row(UIHelpers.L("kp_mil_proc_price"), unitCost.ToString("N0") + " " + UIHelpers.L("kp_mil_gold"));
            Row(UIHelpers.L("kp_mil_proc_count"), count.ToString("N0") + " " + UIHelpers.L("kp_mil_people"));
            Row(UIHelpers.L("kp_mil_proc_total"), total.ToString("N0") + " " + UIHelpers.L("kp_mil_gold"), Gold);

            bool can = string.IsNullOrEmpty(block);
            MakeButton(_page, UIHelpers.L("kp_mil_proc_btn"), can ? NavOn : NavOff, _colX, _y, _colW, 30f, () =>
            {
                int done;
                long spent;
                int price;
                string name;
                var r = EquipProcurement.Procure(kingdom, out done, out spent, out price, out name);
                NotifyProcurement(kingdom, r, done, spent);
                RefreshNow();
            });
            _y += 34f; AdvanceBottom();

            if (block == "yield") Lines(UIHelpers.L("kp_mil_yield"));
            else if (block == "notreasury") Lines(UIHelpers.L("kp_mil_no_treasury"));
            else if (count <= 0) Lines(UIHelpers.L("kp_mil_nothing"));
            Sep();
        }

        private static void NotifyProcurement(Kingdom kingdom, EquipProcurement.Result r, int done, long spent)
        {
            try
            {
                if (r == EquipProcurement.Result.Ok)
                    GameHelpers.NotifyLocalized("toast_mil_equip", GameHelpers.SafeKingdomName(kingdom), done, spent);
                else if (r == EquipProcurement.Result.Poor)
                    GameHelpers.NotifyLocalized("toast_mil_poor");
            }
            catch (Exception) { }
        }

        // ===== 中栏②：军队动员 =====

        private void BuildMobilization(Kingdom kingdom)
        {
            Header(UIHelpers.L("kp_mil_mob_title"));
            if (kingdom == null)
            {
                Lines(UIHelpers.L("kp_mil_no_data"));
                return;
            }

            ArmyMobilization.State st;
            bool active = false;
            int start = 0, end = 0, conscripts = 0;
            try
            {
                st = ArmyMobilization.Read(kingdom);
                active = ArmyMobilization.IsActive(kingdom);
                start = st.StartYear; end = st.EndYear; conscripts = st.Conscripts;
            }
            catch (Exception) { }

            if (active)
            {
                Row(UIHelpers.L("kp_mil_mob_state"),
                    UIHelpers.Lf("kp_mil_mob_active", start, end), Cyan);
                Row(UIHelpers.L("kp_mil_mob_conscripts"), conscripts.ToString("N0") + " " + UIHelpers.L("kp_mil_people"));
                Row(UIHelpers.L("kp_mil_mob_pay"),
                    "×" + ArmyMobilization.SalaryMultiplier(kingdom).ToString("F2"), Gold);

                MakeButton(_page, UIHelpers.L("kp_mil_mob_cancel"), NavOff, _colX, _y, _colW, 28f, () =>
                {
                    ArmyMobilization.Cancel(kingdom);
                    RefreshNow();
                });
                _y += 32f; AdvanceBottom();
            }
            else
            {
                Row(UIHelpers.L("kp_mil_mob_state"), UIHelpers.L("kp_mil_mob_idle"), Muted);
                Row(UIHelpers.L("kp_mil_mob_cost"),
                    ArmyMobilization.BountyPerHead.ToString("N0") + " " + UIHelpers.L("kp_mil_gold") + " / " + UIHelpers.L("kp_mil_people"), Gold);

                MakeButton(_page, UIHelpers.L("kp_mil_mob_btn"), NavOn, _colX, _y, _colW, 30f, () =>
                {
                    int raised;
                    long spent;
                    int endYear;
                    var r = ArmyMobilization.Start(kingdom, out raised, out spent, out endYear);
                    try
                    {
                        if (r == ArmyMobilization.Result.Ok)
                            GameHelpers.NotifyLocalized("toast_mil_mob", GameHelpers.SafeKingdomName(kingdom), raised, spent);
                        else if (r == ArmyMobilization.Result.Poor)
                            GameHelpers.NotifyLocalized("toast_mil_poor");
                        else if (r == ArmyMobilization.Result.NothingToRaise)
                            GameHelpers.NotifyLocalized("toast_mil_mob_empty");
                    }
                    catch (Exception) { }
                    RefreshNow();
                });
                _y += 34f; AdvanceBottom();
            }
            Lines(UIHelpers.L("kp_mil_mob_hint"));
            Sep();
        }

        // ===== 右栏：行军指挥 =====

        private void BuildMarch(Army selected)
        {
            Header(UIHelpers.L("kp_mil_march_title"));
            if (selected == null)
            {
                Lines(UIHelpers.L("kp_mil_none_selected"));
                Lines(UIHelpers.L("kp_mil_march_hint"));
                return;
            }

            Row(UIHelpers.L("kp_mil_selected"), ArmyRegistry.LabelOf(selected), Cyan);

            int tx = 0, ty = 0;
            bool has = false;
            try { has = MarchOrders.TryGetTarget(selected, out tx, out ty); } catch (Exception) { }

            if (MarchOrders.IsPicking)
            {
                Lines(UIHelpers.L("kp_mil_march_pick"));
            }
            else if (has)
            {
                Row(UIHelpers.L("kp_mil_march_target"), tx + " , " + ty, Gold);
            }
            else
            {
                Row(UIHelpers.L("kp_mil_march_target"), UIHelpers.L("kp_mil_march_none"), Muted);
            }

            MakeButton(_page, UIHelpers.L("kp_mil_march_btn"), NavOn, _colX, _y, _colW, 30f, () =>
            {
                try { MarchOrders.BeginPick(selected); } catch (Exception) { }
                RefreshNow();
            });
            _y += 34f; AdvanceBottom();

            MakeButton(_page, UIHelpers.L("kp_mil_march_cancel"), NavOff, _colX, _y, _colW, 28f, () =>
            {
                try
                {
                    MarchOrders.Cancel(selected);
                    MarchOrders.EndPick();
                }
                catch (Exception) { }
                RefreshNow();
            });
            _y += 32f; AdvanceBottom();

            MakeButton(_page, UIHelpers.L("kp_mil_open_vanilla"), NavOff, _colX, _y, _colW, 28f, () =>
            {
                try { JumpArmy(selected); } catch (Exception) { }
            });
            _y += 32f; AdvanceBottom();

            Lines(UIHelpers.L("kp_mil_march_hint"));
        }

        // ===== 共用小工具 =====

        /// <summary>
        /// 行军令由 Core 侧改变时（地图选点完成）回调，刷新军事页的「目标格」行。
        /// 面板没打开时是无害空操作——行军本身不依赖面板。
        /// </summary>
        internal static void OnMilitaryOrderChanged()
        {
            try { if (_instance != null) _instance.RefreshNow(); } catch (Exception) { }
        }

        private static long SafeArmyId(Army army)
        {
            try { return army != null && army.data != null ? army.data.id : 0L; }
            catch (Exception) { return 0L; }
        }

        /// <summary>取当前选中的军团：只认本王国列表里的 id（换国/军团解散后自动失效）。</summary>
        private static Army SelectedArmy(List<Army> armies)
        {
            if (_milSelectedArmyId == 0L || armies == null) return null;
            for (int i = 0; i < armies.Count; i++)
            {
                var army = armies[i];
                if (SafeArmyId(army) == _milSelectedArmyId) return army;
            }
            _milSelectedArmyId = 0L;
            return null;
        }

        private static string WeaponSummary(Army army)
        {
            if (army == null || army.units == null) return "-";
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < army.units.Count; i++)
            {
                var actor = army.units[i];
                if (actor == null || !actor.isAlive()) continue;
                string category = UIHelpers.L("kp_mil_arms_bare");
                try
                {
                    if (actor.hasWeapon())
                    {
                        var asset = actor.getWeaponAsset();
                        if (asset != null)
                        {
                            string sub = (asset.equipment_subtype ?? string.Empty).ToLowerInvariant();
                            if (sub.Contains("bow") || sub.Contains("crossbow")) category = UIHelpers.L("kp_mil_arms_bow");
                            else if (sub.Contains("spear") || sub.Contains("pole")) category = UIHelpers.L("kp_mil_arms_pole");
                            else if (sub.Contains("sword") || sub.Contains("blade")) category = UIHelpers.L("kp_mil_arms_blade");
                            else if (sub.Contains("axe")) category = UIHelpers.L("kp_mil_arms_axe");
                            else category = asset.attack_type == WeaponType.Range ? UIHelpers.L("kp_mil_arms_range") : UIHelpers.L("kp_mil_arms_melee");
                        }
                    }
                }
                catch (Exception) { category = UIHelpers.L("kp_mil_arms_other"); }
                int old; counts.TryGetValue(category, out old); counts[category] = old + 1;
            }
            if (counts.Count == 0) return UIHelpers.L("kp_mil_arms_none");
            var parts = new List<KeyValuePair<string, int>>(counts);
            parts.Sort((a, b) => b.Value.CompareTo(a.Value));
            int take = Math.Min(2, parts.Count);   // 只取前两类，窄列里才放得下
            var result = new List<string>(take);
            for (int i = 0; i < take; i++) result.Add(parts[i].Key + " " + parts[i].Value);
            return string.Join(" · ", result.ToArray());
        }
    }
}

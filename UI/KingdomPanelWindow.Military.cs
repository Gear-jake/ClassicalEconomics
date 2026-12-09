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
        /// 军事页：左栏 = 军队一览（点行选中），中栏 = 军队动员，右栏 = 行军指挥。
        /// 三个能力各自的业务都在 Core/Military 里，这里只做「显示 + 一次调用」。
        /// </summary>
        private void BuildMilitary(Kingdom kingdom)
        {
            // 【纪律】页面每次都整块重建：先把心跳叫醒，读档后第一次进这页就能补跑到期/上浮。
            try { ArmyMobilization.EnsureTicker(); } catch (Exception) { }
            // 【2026-12-07 用户纠正】「花国库钱列装」已搬到**原版军队窗口**（Core/ArmyWindowIntegration.cs），
            //   这里只做一次幂等挂接兜底：[RuntimeInitializeOnLoadMethod] 不保证在 NML 程序集里被调用。
            try { ArmyWindowIntegration.TryInstall(); } catch (Exception) { }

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

            BuildMilitaryRoster(armies, selected, kingdom);
            UseColumn(1);
            BuildMobilization(kingdom);
            UseColumn(2);
            BuildMarch(selected);
        }

        // ===== 左栏：军队一览（点行 = 选中） =====

        private void BuildMilitaryRoster(List<Army> armies, Army selected, Kingdom kingdom)
        {
            UseColumn(0);
            Header(UIHelpers.L("kp_mil_armies"));

            // 【2026-12-10 · 帝盒军团】帝盒在「无小人 + 占领」模式下把征召兵合编成「军」：
            //   兵力只是数字、地图上最多一名统领实体，**完全不进 world.armies**。
            //   所以原版一览在它接管后必然只剩残留（实机就剩 1 支）。这里先读帝盒 CorpsSystem，
            //   读得到就登它的军团（只读；选中/行军指挥仍是原版一套，帝盒军团暂不接），读不到才走原版。
            var ecCorps = new List<EconomyMod.Core.Compat.EmpirecraftDisplay.EcCorps>();
            int ecCount = 0;
            float ecStrength = 0f, ecFull = 0f;
            bool ecOk = EconomyMod.Core.Compat.EmpirecraftDisplay.TryCorps(kingdom, ecCorps, out ecCount, out ecStrength, out ecFull);
            if (ecOk)
            {
                if (ecCorps.Count == 0) Lines(UIHelpers.L("kp_mil_armies_none"));
                for (int i = 0; i < ecCorps.Count; i++)
                {
                    var corps = ecCorps[i];
                    string cname = string.IsNullOrEmpty(corps.Owner) ? corps.Name : corps.Owner + " · " + corps.Name;
                    if (string.IsNullOrEmpty(cname)) cname = UIHelpers.L("ec_corps_row");
                    Row(cname, corps.Strength, Cyan);
                }
                Row(UIHelpers.L("ec_corps_total"),
                    ecCount + " 支 · " + EconomyMod.Core.Compat.EmpirecraftDisplay.ShortStrengthText(ecStrength)
                    + "/" + EconomyMod.Core.Compat.EmpirecraftDisplay.ShortStrengthText(ecFull), Gold);
                Lines(UIHelpers.L("kp_mil_caption"));
                return;
            }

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
                    (isSel ? "▶ " : string.Empty) + count.ToString("0") + " " + UIHelpers.L("kp_mil_people"),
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

        // ===== 中栏：军队动员 =====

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
                Row(UIHelpers.L("kp_mil_mob_conscripts"), conscripts.ToString("0") + " " + UIHelpers.L("kp_mil_people"));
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
                    ArmyMobilization.BountyPerHead.ToString("0") + " " + UIHelpers.L("kp_mil_gold") + " / " + UIHelpers.L("kp_mil_people"), Gold);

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

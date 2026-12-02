using System;
using System.Collections.Generic;
using EconomyMod.Core;

namespace EconomyMod.UI
{
    public partial class KingdomPanelWindow
    {
        /// <summary>原版军队窗口风格：逐军团显示统领/驻地，并按实际武器子类统计，不造骑兵类别。</summary>
        private void BuildMilitary(Kingdom kingdom)
        {
            Header("军队一览 · 武器类别");
            if (kingdom == null || World.world == null || World.world.armies == null)
            {
                Lines("当前没有军队数据");
                return;
            }
            var armies = new List<Army>();
            try
            {
                foreach (Army army in World.world.armies)
                    if (army != null && !army.isRekt() && army.getKingdom() == kingdom) armies.Add(army);
            }
            catch (Exception) { }
            if (armies.Count == 0) { Lines("当前王国没有军队"); return; }
            int shown = 0;
            for (int i = 0; i < armies.Count; i++)
            {
                var army = armies[i];
                if (army == null || army.isRekt()) continue;
                UseColumn(shown % 3); shown++;
                Actor captain = null; City city = null;
                try { captain = army.getCaptain(); } catch (Exception) { }
                try { city = army.getCity(); } catch (Exception) { }
                string armyName = Safe(() => army.data != null && !string.IsNullOrEmpty(army.data.name) ? army.data.name : ("第 " + (i + 1) + " 军团"));
                int count = 0;
                try { count = army.countMales() + army.countFemales(); } catch (Exception) { }
                LinkRow(armyName, count.ToString("N0") + " 人", () => JumpArmy(army), army, "army");
                LinkRow("统领", captain != null ? Safe(() => captain.getName()) : "无", () => { if (captain != null) JumpActor(captain); }, captain, "unit");
                LinkRow("驻地", city != null ? GameHelpers.SafeCityName(city) : "在途", () => { if (city != null) JumpCity(city); }, city, "city");
                Row("兵种", WeaponSummary(army), Cyan);
                Row("战绩", Safe(() => army.getTotalKills().ToString("N0")) + " 击杀 / " + Safe(() => army.getTotalDeaths().ToString("N0")) + " 阵亡", Muted);
                Sep();
            }
            UseColumn(2);
            Header("显示口径");
            Lines("兵种按装备/武器类别统计，不使用骑兵类别。点击军团或统领可打开原版军队/人物窗口。");
        }

        private static string WeaponSummary(Army army)
        {
            if (army == null || army.units == null) return "-";
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < army.units.Count; i++)
            {
                var actor = army.units[i];
                if (actor == null || !actor.isAlive()) continue;
                string category = "徒手";
                try
                {
                    if (actor.hasWeapon())
                    {
                        var asset = actor.getWeaponAsset();
                        if (asset != null)
                        {
                            string sub = (asset.equipment_subtype ?? string.Empty).ToLowerInvariant();
                            if (sub.Contains("bow") || sub.Contains("crossbow")) category = "弓弩";
                            else if (sub.Contains("spear") || sub.Contains("pole")) category = "长柄武器";
                            else if (sub.Contains("sword") || sub.Contains("blade")) category = "刀剑";
                            else if (sub.Contains("axe")) category = "斧类";
                            else category = asset.attack_type == WeaponType.Range ? "远程武器" : "近战武器";
                        }
                    }
                }
                catch (Exception) { category = "其他武器"; }
                int old; counts.TryGetValue(category, out old); counts[category] = old + 1;
            }
            if (counts.Count == 0) return "无存活士兵";
            var parts = new List<KeyValuePair<string, int>>(counts);
            parts.Sort((a, b) => b.Value.CompareTo(a.Value));
            int take = Math.Min(2, parts.Count);   // 只取前两类，窄列里才放得下
            var result = new List<string>(take);
            for (int i = 0; i < take; i++) result.Add(parts[i].Key + " " + parts[i].Value);
            return string.Join(" · ", result.ToArray());
        }
    }
}

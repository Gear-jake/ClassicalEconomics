using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Faith   // 命名空间不能叫 Religion：会与游戏自带的 Religion 类型冲突（CS0118）
{
    /// <summary>
    /// 【M3 宗教 v1 · 用原版教义特质体现效果】
    /// 原版 <c>Religion : MetaObjectWithTraits</c> 本来就支持教义特质（只是内置的都是超自然系），
    /// 我们注册自己的「古典教义」四件套，挂到宗教上 ⇒ 玩家在宗教窗口里**直接看到效果**，
    /// 引擎再按 <c>religion.hasTrait(id)</c> 读回来算凝聚力/稳定/税收。
    /// </summary>
    internal static class ReligionTraits
    {
        internal const string GroupId = "ce_faith";

        internal const string Piety = "ce_faith_piety";            // 敬虔：凝聚力+
        internal const string Tolerance = "ce_faith_tolerance";    // 宽容：稳定+
        internal const string Zeal = "ce_faith_zeal";              // 狂热：税收+ / 稳定-
        internal const string Scholarship = "ce_faith_scholarship"; // 经院学术：科技+

        internal static readonly string[] All = { Piety, Tolerance, Zeal, Scholarship };

        private static bool _ready;

        internal static void Init()
        {
            if (_ready) return;
            _ready = true;
            try
            {
                if (AssetManager.religion_trait_groups != null && !AssetManager.religion_trait_groups.has(GroupId))
                {
                    AssetManager.religion_trait_groups.add(new ReligionTraitGroupAsset
                    {
                        id = GroupId,
                        name = "religion_trait_group_ce_faith",
                        color = "#D4AF37"
                    });
                }
                Add(Piety, "ui/Icons/iconReligion");
                Add(Tolerance, "ui/Icons/iconHumans");
                Add(Zeal, "ui/Icons/iconArmy");
                Add(Scholarship, "ui/Icons/iconKnowledge");
                RegisterLocale();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 宗教教义注册失败: " + e.Message);
            }
        }

        private static void Add(string id, string icon)
        {
            try
            {
                if (AssetManager.religion_traits.has(id)) return;
                AssetManager.religion_traits.add(new ReligionTrait
                {
                    id = id,
                    group_id = GroupId,
                    spawn_random_trait_allowed = false,   // 不参与随机生成：由我们的引擎按时代授予
                    path_icon = icon,
                    base_stats_meta = new BaseStats()
                });
            }
            catch (Exception) { }
        }

        private static void RegisterLocale()
        {
            try
            {
                if (LocalizedTextManager.instance == null) return;
                for (int i = 0; i < All.Length; i++)
                {
                    string id = All[i];
                    string key = "religion_trait_" + id;
                    string text = Services.LocalizationService.Get(key);
                    if (string.IsNullOrEmpty(text) || text == key) continue;
                    LocalizedTextManager.add(key, text, true, "ClassicalEconomics", false);
                }
                string gkey = "religion_trait_group_ce_faith";
                string gtext = Services.LocalizationService.Get(gkey);
                if (!string.IsNullOrEmpty(gtext) && gtext != gkey)
                    LocalizedTextManager.add(gkey, gtext, true, "ClassicalEconomics", false);
            }
            catch (Exception) { }
        }

        internal static bool Has(Religion r, string traitId)
        {
            try { return r != null && r.hasTrait(traitId); } catch (Exception) { return false; }
        }

        /// <summary>按宗教 id 稳定地挑一条教义（同一宗教永远同一条，便于玩家认知）。</summary>
        internal static string PickFor(Religion r)
        {
            try
            {
                if (r == null) return null;
                int idx = Math.Abs(r.id.GetHashCode()) % All.Length;
                return All[idx];
            }
            catch (Exception) { return null; }
        }
    }
}

using System;
using UnityEngine;

namespace EconomyMod.Core.Tech
{
    /// <summary>
    /// 【2026-12-02】自建 ItemGroupAsset —— 照参考模组 avbsExpandedArmory 的规范做法：
    /// 先在 AssetManager.item_groups 里 add 一个新分组（list 与 dict 一起登记），
    /// 再把物品的 group_id 指向它。**不能只写 group_id 不建组**：
    /// `ItemAsset.getGroup()` 会查 `item_groups.get(group_id)`，查不到就抛 KeyNotFoundException，
    /// 玩家一打开装备编辑器整窗崩（本次实机两次崩溃都是这条）。
    /// </summary>
    internal static class TechItemGroups
    {
        internal const string Firearms = "tech_firearms";
        internal const string Armor = "tech_armor";

        /// <summary>幂等：分组已存在就直接返回。</summary>
        internal static void Ensure()
        {
            try
            {
                var lib = AssetManager.item_groups;
                if (lib == null) return;
                EnsureOne(lib, Firearms, "equipment_group_tech_firearms", "#C69E5C", "bow");
                EnsureOne(lib, Armor, "equipment_group_tech_armor", "#8FA4C8", "armor");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 科技装备分组注册失败: " + e.Message);
            }
        }

        private static void EnsureOne(ItemGroupLibrary pLib, string pId, string pNameKey, string pColor, string pAnchorId)
        {
            if (pLib.get(pId) != null) return;

            var g = new ItemGroupAsset { id = pId, name = pNameKey, color = pColor };
            pLib.add(g);                       // 官方入口：list 与 dict 一起更新

            // 只影响装备编辑器里的分组顺序：插到锚点分组后面
            try
            {
                int i = pLib.list.FindIndex(a => a != null && a.id == pAnchorId);
                if (i >= 0 && pLib.list.Count > 1)
                {
                    pLib.list.Remove(g);
                    pLib.list.Insert(Math.Min(i + 1, pLib.list.Count), g);
                }
            }
            catch (Exception) { }
        }
    }
}
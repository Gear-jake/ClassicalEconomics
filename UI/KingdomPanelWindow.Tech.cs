using System;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Tech = EconomyMod.Core.Tech;
using Treasury = EconomyMod.Core.Treasury;
using Cabinet = EconomyMod.Core.Cabinet;
using Market = EconomyMod.Core.Market;
using Data = EconomyMod.Core.Data;
using Industry = EconomyMod.Core.Industry;
using Integration = EconomyMod.Core.Integration;

namespace EconomyMod.UI
{
    /// <summary>王国面板 · 科技页与科技树 分区（从 KingdomPanelWindow 拆出，保持 partial 成员可直接访问）。</summary>
    public partial class KingdomPanelWindow
    {
    private void BuildTech(Kingdom k)
    {
        Header(UIHelpers.L("cab_tech_status_short"));
        Row("时代", Tech.TechCatalog.StageNameOf(Tech.TechLine.StageOf(k)), Cyan);
        Row("节点", Tech.TechLine.UnlockedCountOf(k) + " / " + Tech.TechCatalog.NodeCount);
        Row("研究点", Tech.TechLine.PointsOf(k).ToString("N0"));

        // 【2026-11-17 用户要求】科技树可视化：3 序列（行）× 4 阶（列），节点可点解锁
        float treeTop = _y + 8f;
        float left = _colX;
        float avail = Mathf.Max(320f, _pageW - left - 8f);
        int branches = Tech.TechCatalog.BranchCount;
        int tiers = Tech.TechCatalog.TierCount;
        float gap = 6f;
        float nodeW = (avail - gap * (tiers - 1)) / tiers;
        float nodeH = 42f;
        float rowY = treeTop;
        long points = Tech.TechLine.PointsOf(k);
        for (int b = 0; b < branches; b++)
        {
            var branch = (Tech.TechBranch)b;
            Text(_page, left, rowY, nodeW * 1.4f, 18f, Tech.TechCatalog.BranchNameOf(branch), 13f, Cyan, TextAnchor.MiddleLeft);
            float ny = rowY + 20f;
            for (int t = 1; t <= tiers; t++)
            {
                int tier = t;
                float nx = left + (t - 1) * (nodeW + gap);
                bool unlocked = Tech.TechLine.IsUnlocked(k, branch, tier);
                int cost = Tech.TechLine.CostOf(k, branch, tier);
                bool prevOk = tier <= 1 || Tech.TechLine.IsUnlocked(k, branch, tier - 1);
                bool can = !unlocked && prevOk && points >= cost;
                Color bg = unlocked ? new Color(0.25f, 0.42f, 0.30f, 0.95f)
                          : can ? new Color(0.18f, 0.32f, 0.40f, 0.95f)
                                : new Color(0.16f, 0.17f, 0.21f, 0.9f);
                var cell = MakeImage(_page, nx, ny, nodeW, nodeH, bg);
                try { ApplyVanillaSprite(cell.GetComponent<Image>(), VanillaSkin.InnerSprite); } catch (Exception) { }
                Text(cell.transform, 5f, 3f, nodeW - 10f, 18f, Tech.TechCatalog.NodeNameOf(branch, tier),
                    11f, unlocked || can ? Value : Muted, TextAnchor.MiddleLeft);
                Text(cell.transform, 5f, 21f, nodeW - 10f, 16f, unlocked ? "已解锁" : (cost + " 点"),
                    10f, unlocked ? Cyan : Muted, TextAnchor.MiddleLeft);
                if (!unlocked)
                {
                    var btn = cell.AddComponent<Button>();
                    btn.targetGraphic = cell.GetComponent<Image>();
                    btn.interactable = can;
                    var br = branch;
                    int tr = tier;
                    btn.onClick.AddListener(() => { try { Tech.TechLine.Unlock(k, br, tr); } catch (Exception) { } RefreshNow(); });
                }
            }
            for (int t = 1; t < tiers; t++)
            {
                float lx = left + (t - 1) * (nodeW + gap) + nodeW;
                MakeImage(_page, lx, ny + nodeH * 0.5f, gap, 2f, new Color(0.45f, 0.5f, 0.55f, 0.8f));
            }
            rowY = ny + nodeH + 12f;
        }
        _y = rowY + 2f;
        AdvanceBottom();

        UseColumn(2);
        Header("说明");
        Lines(UIHelpers.L("kp_tech_hint"));
    }
    }
}

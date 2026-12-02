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
    /// <summary>王国面板 · 趋势页（GDP 柱状图） 分区（从 KingdomPanelWindow 拆出，保持 partial 成员可直接访问）。</summary>
    public partial class KingdomPanelWindow
    {
    private void BuildTrend(Kingdom k)
    {
        Header("趋势（本国 GDP）");
        try
        {
            var snaps = Services.HistoryService.GetRecent(96);
            if (snaps == null || snaps.Count == 0)
            {
                Lines("还没有年度快照：跑过第 1 个年界后每小时记录一条，这里会出现柱状图");
                return;
            }
            var vals = new List<double>(snaps.Count);
            var years = new List<int>(snaps.Count);
            for (int i = 0; i < snaps.Count; i++)
            {
                var sn = snaps[i];
                if (sn == null || sn.Kingdoms == null) continue;
                for (int j = 0; j < sn.Kingdoms.Count; j++)
                {
                    var ks = sn.Kingdoms[j];
                    if (ks == null || ks.KingdomId != k.id) continue;
                    vals.Add(ks.GDP);
                    years.Add(sn.GameYear);
                    break;
                }
            }
            if (vals.Count < 2)
            {
                Lines("本国历史不足（已记录 " + vals.Count + " 条）：再跑 1~2 年后出现柱状图");
                return;
            }

            double max = 0d;
            for (int i = 0; i < vals.Count; i++) { if (vals[i] > max) max = vals[i]; }
            if (max <= 0d) { Lines("GDP 记录为 0（经济尚未启动或该国无财富）"); return; }

            int n = Math.Min(vals.Count, 48);
            int from = vals.Count - n;
            // 【2026-11-17 用户要求】加坐标轴：左侧数值刻度、底部年份刻度、四条参考线
            float axisW = 62f;
            float plotLeft = _colX + axisW;
            float plotW = Mathf.Max(240f, _pageW - plotLeft - 16f);
            float hMax = 150f;
            float plotTop = _y + 18f;
            float plotBottom = plotTop + hMax;
            var axisCol = new Color(0.62f, 0.66f, 0.70f, 0.85f);
            var gridCol = new Color(0.45f, 0.50f, 0.55f, 0.30f);

            MakeImage(_page, plotLeft - 2f, plotTop, 2f, hMax, axisCol);           // Y 轴
            MakeImage(_page, plotLeft, plotBottom, plotW, 2f, axisCol);            // X 轴
            for (int gi = 1; gi <= 3; gi++)                                        // 参考线
            {
                float gy = plotBottom - hMax * (gi / 4f);
                MakeImage(_page, plotLeft, gy, plotW, 1f, gridCol);
            }
            // Y 轴刻度：max / 3-4 分位 / 0
            Text(_page, _colX - 30f, plotTop - 6f, axisW - 6f, 16f, Compact((long)max), 10f, Muted, TextAnchor.MiddleRight);
            Text(_page, _colX - 30f, plotTop + hMax * 0.5f - 8f, axisW - 6f, 16f, Compact((long)(max * 0.5)), 10f, Muted, TextAnchor.MiddleRight);
            Text(_page, _colX - 30f, plotBottom - 16f, axisW - 6f, 16f, "0", 10f, Muted, TextAnchor.MiddleRight);

            float step = plotW / n;
            for (int i = 0; i < n; i++)
            {
                double v = vals[from + i];
                float h = (float)(v / max) * hMax;
                if (h < 2f) h = 2f;
                var bar = MakeImage(_page, plotLeft + i * step, plotBottom - h, Mathf.Max(2f, step - 1f), h,
                    new Color(0.50f, 0.85f, 0.92f, 0.85f));
                try { bar.GetComponent<Image>().raycastTarget = false; } catch (Exception) { }
            }
            // X 轴刻度：起始年 / 中年 / 末年
            Text(_page, plotLeft, plotBottom + 3f, 90f, 16f, years[from].ToString(), 10f, Muted, TextAnchor.MiddleLeft);
            int midYear = years[from + n / 2];
            Text(_page, plotLeft + plotW * 0.5f - 45f, plotBottom + 3f, 90f, 16f, midYear.ToString(), 10f, Muted, TextAnchor.MiddleCenter);
            Text(_page, plotLeft + plotW - 90f, plotBottom + 3f, 90f, 16f, years[years.Count - 1].ToString(), 10f, Muted, TextAnchor.MiddleRight);

            Text(_page, _colX, plotBottom + 21f, _pageW - _colX - 16f, 18f,
                "最高 " + ((long)max).ToString("N0") + " · 最新 " + ((long)vals[vals.Count - 1]).ToString("N0")
                + " · " + years[from] + "–" + years[years.Count - 1] + " 年", 11f, Value, TextAnchor.MiddleLeft);
            _y = plotBottom + 44f;
            AdvanceBottom();
        }
        catch (Exception) { }
    }
    }
}

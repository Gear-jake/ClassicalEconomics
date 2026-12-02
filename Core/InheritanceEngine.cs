using System;
using System.Collections.Generic;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>非击杀遗产的亲属集合、整数均分和年度汇总。死亡入口由 PatchInheritance 统一负责。</summary>
    public static class InheritanceEngine
    {
        // 旧扫描/字典入口由生命周期与 MemoryCleanupEngine 直接引用，保留到这些调用方可一并清理时。
        internal sealed class AliveRecord { }
        internal static Dictionary<long, AliveRecord> RecordsForTrim { get; private set; } = new Dictionary<long, AliveRecord>();
        internal static Dictionary<long, Actor> AliveMapForTrim { get; private set; } = new Dictionary<long, Actor>();
        internal static void ReplaceRecordsForTrim(Dictionary<long, AliveRecord> compact) { RecordsForTrim = compact; }
        internal static void ReplaceAliveMapForTrim(Dictionary<long, Actor> compact) { AliveMapForTrim = compact; }
        public static int TrimMemory() => 0;
        public static void Tick(float deltaTime) { }

        private static int _logSettledCount;
        private static long _logSettledEstate;
        private static long _logSettledFamily;
        private static long _logSettledTreasury;

        public static void Reset() => ClearWorldReferences();

        public static void ClearWorldReferences()
        {
            _logSettledCount = 0;
            _logSettledEstate = 0L;
            _logSettledFamily = 0L;
            _logSettledTreasury = 0L;
        }

        internal static void NoteEstateSettled(long estate, long toFamily, long toTreasury)
        {
            _logSettledCount++;
            _logSettledEstate += estate;
            _logSettledFamily += toFamily;
            _logSettledTreasury += toTreasury;
        }

        public static void FlushAnnualEstateLog()
        {
            if (_logSettledCount <= 0) return;
            int count = _logSettledCount;
            long estate = _logSettledEstate, family = _logSettledFamily, treasury = _logSettledTreasury;
            ClearWorldReferences();
            if (UnrestConfig.Instance?.LogToWorldLog != true) return;
            Debug.Log("[经济] 遗产结算：本年 " + count + " 笔 / 共 " + estate + " 金（家人 " + family
                + " / 兜底及金库 " + treasury + " / 未到账 " + (estate - family - treasury) + "）");
        }

        internal static Actor[] FindFamilyHeirs(Actor deceased)
        {
            var heirs = new List<Actor>();
            foreach (var parent in deceased.getParents()) AddHeir(heirs, deceased, parent);
            AddHeir(heirs, deceased, deceased.lover);
            // build719 默认只遍历当前家庭。false 会在该亚种中查找包括已另组家庭的亲生子女。
            foreach (var child in deceased.getChildren(false)) AddHeir(heirs, deceased, child);
            heirs.Sort((left, right) => left.id.CompareTo(right.id));
            return heirs.ToArray();
        }

        private static void AddHeir(List<Actor> heirs, Actor deceased, Actor candidate)
        {
            if (candidate == null || candidate == deceased || !candidate.isAlive()) return;
            if (!heirs.Contains(candidate)) heirs.Add(candidate);
        }

        internal static long FamilyPortion(long estate, int count, float rate, bool useTreasury)
        {
            if (count <= 0) return 0L;
            if (!useTreasury) return Mathf.RoundToInt((float)estate * 0.4f);
            if (float.IsNaN(rate) || rate <= 0f) return 0L;
            if (rate >= 1f) return estate;
            return (long)(estate * (decimal)rate);
        }

        internal static long EqualShare(long pool, int count, int index)
        {
            return pool / count + (index < pool % count ? 1L : 0L);
        }
    }
}

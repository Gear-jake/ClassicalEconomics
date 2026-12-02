using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Nation
{
    /// <summary>
    /// 【2026-11-30 用户要求"经济页要折线"] 年度经济序列：只存最近 N 年的收入/支出/结余。
    /// 由 NationEngine 年度结算末尾写入；面板只读，不做任何推演。
    /// </summary>
    internal static class EconHistory
    {
        internal const int Capacity = 30;

        internal struct Point
        {
            internal int Year;
            internal long Income;
            internal long Expense;
        }

        private static readonly List<Point> _points = new List<Point>(Capacity);

        internal static int Count { get { return _points.Count; } }
        internal static Point At(int i) { return _points[i]; }

        internal static void Record(int year, long income, long expense)
        {
            try
            {
                if (_points.Count > 0 && _points[_points.Count - 1].Year == year)
                {
                    // 同年重复结算：覆盖而不是追加
                    _points[_points.Count - 1] = new Point { Year = year, Income = income, Expense = expense };
                    return;
                }
                _points.Add(new Point { Year = year, Income = income, Expense = expense });
                if (_points.Count > Capacity) _points.RemoveAt(0);
            }
            catch (Exception) { }
        }

        internal static long MaxValue()
        {
            long max = 1L;
            for (int i = 0; i < _points.Count; i++)
            {
                if (_points[i].Income > max) max = _points[i].Income;
                if (_points[i].Expense > max) max = _points[i].Expense;
            }
            return max;
        }

        internal static void Reset() { _points.Clear(); }

        // ── 存档节（架构⑤）：年份|收入|支出; 逐条；上限 Capacity ──
        internal sealed class SaveSection : EconomyMod.Core.Save.ISaveSection
        {
            // 键值收口到 SaveSchema（门禁禁止在 SaveSchema 之外出现 rb_ 字面量）
            public string Key { get { return SaveSchema.EconHistory; } }
            public int Version { get { return 1; } }

            public string Serialize()
            {
                var sb = new System.Text.StringBuilder(_points.Count * 16);
                for (int i = 0; i < _points.Count; i++)
                {
                    sb.Append(_points[i].Year).Append('|')
                      .Append(_points[i].Income).Append('|')
                      .Append(_points[i].Expense).Append(';');
                }
                return sb.ToString();
            }

            public void Deserialize(string raw)
            {
                _points.Clear();
                if (string.IsNullOrEmpty(raw)) return;
                var parts = raw.Split(';');
                for (int i = 0; i < parts.Length && _points.Count < Capacity; i++)
                {
                    var f = parts[i].Split('|');
                    if (f.Length < 3) continue;
                    int y; long inc, exp;
                    if (!int.TryParse(f[0], out y)) continue;
                    if (!long.TryParse(f[1], out inc)) continue;
                    if (!long.TryParse(f[2], out exp)) continue;
                    _points.Add(new Point { Year = y, Income = inc, Expense = exp });
                }
            }
        }
    }
}

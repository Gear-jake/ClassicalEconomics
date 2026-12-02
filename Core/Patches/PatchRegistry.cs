using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-11-30 架构②】Harmony 补丁注册表。
    ///
    /// 问题：原来 17+ 个补丁类各带一个 TryInstall，在 EconomyModMain 里手写顺序安装；
    /// 原版签名一变就是"某条 AccessTools.Method 返回 null → 静默没装"，表现为功能半死。
    ///
    /// 现在：每个补丁登记成一条 entry（Id / 目标 / 是否依赖外部能力 / 安装委托），
    /// 启动统一 InstallAll()，输出一张**健康表**（ok / failed / skipped），
    /// 关键补丁可以断言必须 ok（门禁用），失败不再无声。
    /// </summary>
    internal sealed class PatchEntry
    {
        internal string Id;
        internal string Target;
        internal Compat.ExternalMod? RequiresMod;
        internal Compat.Cap? RequiresCap;
        internal Action Install;
        internal bool Installed;
        internal string Error;
        internal bool Skipped;
    }

    internal static class PatchRegistry
    {
        private static readonly List<PatchEntry> _entries = new List<PatchEntry>(32);
        private static bool _done;

        internal static void Add(string id, string target, Action install,
            Compat.ExternalMod? requiresMod = null, Compat.Cap? requiresCap = null)
        {
            if (string.IsNullOrEmpty(id) || install == null) return;
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].Id == id) return;
            _entries.Add(new PatchEntry
            {
                Id = id,
                Target = target,
                RequiresMod = requiresMod,
                RequiresCap = requiresCap,
                Install = install,
            });
        }

        /// <summary>由 PatchInstaller 逐条回报结果（统一成一张健康表）。</summary>
        internal static void Record(string id, bool ok, string error)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Id != id) continue;
                _entries[i].Installed = ok;
                _entries[i].Error = error;
                return;
            }
            _entries.Add(new PatchEntry { Id = id, Installed = ok, Error = error });
        }

        internal static void RecordSkipped(string id)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Id != id) continue;
                _entries[i].Skipped = true;
                return;
            }
            _entries.Add(new PatchEntry { Id = id, Skipped = true });
        }

        /// <summary>【P6】该标识是否已在健康表里（覆盖自检用）。</summary>
        internal static bool Has(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].Id == id) return true;
            return false;
        }

        /// <summary>【P6】某个名字是否已被某条登记项认领：Id 同名，或 Target 文本里出现该名字（忽略大小写）。</summary>
        internal static bool IsCovered(string pName)
        {
            if (string.IsNullOrEmpty(pName)) return false;
            for (int i = 0; i < _entries.Count; i++)
            {
                PatchEntry e = _entries[i];
                if (!string.IsNullOrEmpty(e.Id) && string.Equals(e.Id, pName, StringComparison.OrdinalIgnoreCase)) return true;
                if (!string.IsNullOrEmpty(e.Target) && e.Target.IndexOf(pName, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        internal static void InstallAll()
        {
            if (_done) return;
            _done = true;
            Compat.ExternalMods.ProbeAll();
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                try
                {
                    if (e.RequiresMod.HasValue && e.RequiresCap.HasValue
                        && !Compat.ExternalMods.Has(e.RequiresMod.Value, e.RequiresCap.Value))
                    {
                        e.Skipped = true;
                        continue;
                    }
                    e.Install();
                    e.Installed = true;
                }
                catch (Exception ex) { e.Error = ex.GetType().Name + ":" + ex.Message; }
            }
            try { RuntimeLog.Log("[补丁] 健康表：" + HealthLine()); } catch (Exception) { }
        }

        /// <summary>ok=已装 / skip=缺前置能力 / FAIL=抛异常 / miss=目标方法没找到。</summary>
        internal static string HealthLine()
        {
            int ok = 0, fail = 0, skip = 0;
            var bad = new List<string>(4);
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e.Installed) { ok++; continue; }
                if (e.Skipped) { skip++; continue; }
                fail++;
                if (bad.Count < 5) bad.Add(e.Id + (string.IsNullOrEmpty(e.Error) ? "" : "(" + e.Error + ")"));
            }
            string line = "ok=" + ok + " fail=" + fail + " skip=" + skip;
            if (bad.Count > 0) line += " 失败项：" + string.Join(",", bad.ToArray());
            return line;
        }

        internal static bool IsHealthy()
        {
            for (int i = 0; i < _entries.Count; i++)
                if (!_entries[i].Installed && !_entries[i].Skipped) return false;
            return true;
        }

        internal static int Count { get { return _entries.Count; } }
    }
}

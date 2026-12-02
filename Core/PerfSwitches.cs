using System;
using System.IO;
using System.Collections.Generic;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【2026-11-20 性能二分开关】从 `Mods/古典经济学/perf.txt` 读取开关，**改文件即生效**（不用重开游戏）。
    ///
    /// 文件格式（每行一个 key=0/1，缺省全开）：
    ///   enabled=0      // 总开关：整个平滑边境渲染让位给原版（基线 FPS）
    ///   tick=0         // 关掉 UpdateCore 的每帧驱动
    ///   takeover=0     // 关掉 applyMetaColorsToZone 接管（只保留 redrawZones 前缀）
    ///   capture=0      // 关掉占领逐格着色
    ///   fpslog=1       // 每 5 秒把 FPS 与模组帧耗时写进 runtime.log
    ///
    /// 设计目的：卡顿时用「只关一个」的方式二分，而不是每次改代码重编译。
    /// </summary>
    internal static class PerfSwitches
    {
        private static string _path;
        private static DateTime _mtime = DateTime.MinValue;
        private static float _nextCheck;
        private static readonly Dictionary<string, bool> _map = new Dictionary<string, bool>();
        private static readonly Dictionary<string, string> _rawMap = new Dictionary<string, string>();
        private static readonly Dictionary<string, bool> _over = new Dictionary<string, bool>();

        /// <summary>临时覆盖某个开关（自动 A/B 体检用；不写文件）。</summary>
        internal static void SetOverride(string key, bool value) { _over[key] = value; }

        /// <summary>清空所有临时覆盖。</summary>
        internal static void ClearOverrides() { _over.Clear(); }

        private static void Refresh()
        {
            try
            {
                if (_path == null)
                {
                    string root = null;
                    try { root = Directory.GetParent(UnityEngine.Application.dataPath).FullName; } catch (Exception) { }
                    if (string.IsNullOrEmpty(root)) root = Directory.GetCurrentDirectory();
                    var dir = Path.Combine(root, "Mods", "古典经济学");
                    if (!Directory.Exists(dir)) return;
                    _path = Path.Combine(dir, "perf.txt");
                }
                if (!File.Exists(_path))
                {
                    _mtime = DateTime.MinValue;
                    _map.Clear();
                    _rawMap.Clear();
                    return;
                }
                var mt = File.GetLastWriteTimeUtc(_path);
                if (mt == _mtime) return;
                _mtime = mt;
                _map.Clear(); _rawMap.Clear();
                foreach (var raw in File.ReadAllLines(_path))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    var v = line.Substring(eq + 1).Trim();
                    _map[k] = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                    _rawMap[k] = v;
                }
            }
            catch (Exception) { }
        }

        private static void Tick()
        {
            float now = UnityEngine.Time.unscaledTime;
            if (now < _nextCheck) return;
            _nextCheck = now + 1f;   // 每秒最多读一次文件
            Refresh();
        }

        /// <summary>取整数参数（缺省 fallback），用于 cadence 之类的数值开关。</summary>
        internal static int Int(string key, int fallback)
        {
            Tick();
            bool v;
            if (_over.TryGetValue(key, out v)) return v ? 1 : 0;
            string raw;
            if (_rawMap.TryGetValue(key, out raw))
            {
                int n;
                if (int.TryParse(raw, out n)) return n;
            }
            return fallback;
        }

        /// <summary>取开关（缺省 true）。</summary>
        internal static bool On(string key, bool fallback = true)
        {
            Tick();
            bool ov;
            if (_over.TryGetValue(key, out ov)) return ov;      // 临时覆盖优先
            if (_map.Count == 0) return fallback;
            bool v;
            if (_map.TryGetValue(key, out v)) return v;
            // 总开关关了 ⇒ 所有子项都视为关
            if (key != "enabled" && _map.TryGetValue("enabled", out v) && !v) return false;
            return fallback;
        }
    }
}

using System;
using System.IO;
using System.Text;

namespace EconomyMod.Core
{
    /// <summary>
    /// 日志级别。数值越大越啰嗦；<see cref="Models.UnrestConfig.LogVerbosity"/> 是阈值（≤ 阈值的级别才落盘）。
    /// 0=关闭 / 1=仅错误 / 2=重要（Error+Warn+Info，默认） / 3=全部含 Debug。
    /// </summary>
    internal enum LogLevel
    {
        Error = 0,
        Warn = 1,
        Info = 2,
        Debug = 3,
    }
    /// <summary>
    /// 【2026-11-17】模组自己的运行日志文件。
    ///
    /// 背景：这台机器的 Unity 玩家日志（Player.log）在 11-15 之后就不再写入了（可能被启动参数关掉），
    /// 导致「用户报 bug → 我去翻日志」这条路整条断掉。所以模组自己写一份：
    ///   &lt;游戏根目录&gt;/Mods/古典经济学/runtime.log
    /// 只记**关键节点**（启动、年度摘要、异常），不记逐人明细 —— 避免又变成刷屏。
    /// 超过 1MB 自动轮换成 runtime.old.log。
    /// </summary>
    internal static class RuntimeLog
    {
        // ===== 分级过滤（2026-12-08 用户要求：日志全是我们的，太乱）=====
        // 阈值每帧只从 UnrestConfig 读一次（帧缓存），读不到就按默认 2。
        private const int DefaultVerbosity = 2;
        private static int _levelFrame = int.MinValue;
        private static int _levelThreshold = DefaultVerbosity;
        private static readonly System.Collections.Generic.HashSet<string> _firstSeen =
            new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        private const long MaxBytes = 1024 * 1024;
        private static string _path;
        private static bool _ready;

        internal static void Init()
        {
            if (_ready) return;
            _ready = true;
            try
            {
                string root = null;
                try { root = Directory.GetParent(UnityEngine.Application.dataPath).FullName; } catch (Exception) { }
                if (string.IsNullOrEmpty(root)) root = Directory.GetCurrentDirectory();
                var dir = Path.Combine(root, "Mods", "古典经济学");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                _path = Path.Combine(dir, "runtime.log");
                try
                {
                    var fi = new FileInfo(_path);
                    if (fi.Exists && fi.Length > MaxBytes)
                    {
                        var old = Path.Combine(dir, "runtime.old.log");
                        try { if (File.Exists(old)) File.Delete(old); } catch (Exception) { }
                        try { File.Move(_path, old); } catch (Exception) { }
                    }
                }
                catch (Exception) { }
                Log("=== 启动 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "（日志级别=" + Verbosity + "：0关/1错误/2重要/3全部） ===");

                // 【2026-11-29】Player.log 在这台机器上不写，Unity 侧的异常我们就完全看不见。
                // 这里挂一个全局日志接收器，把 Error / Exception / Assert 镜像进 runtime.log。
                try { UnityEngine.Application.logMessageReceived += Mirror; }
                catch (Exception) { }
            }
            catch (Exception) { }
        }

        private static bool _mirroring;
        private static int _mirrorBudget = 200;   // 单局最多镜像 200 条，避免异常风暴把日志刷爆

        private static void Mirror(string condition, string stackTrace, UnityEngine.LogType type)
        {
            if (type != UnityEngine.LogType.Error && type != UnityEngine.LogType.Exception && type != UnityEngine.LogType.Assert) return;
            if (_mirroring) return;                 // 防递归
            if (_mirrorBudget-- <= 0) return;
            _mirroring = true;
            try
            {
                Log("[Unity:" + type + "] " + (condition ?? ""), LogLevel.Error);
                if (type == UnityEngine.LogType.Exception && !string.IsNullOrEmpty(stackTrace))
                {
                    // 只留前 3 行栈，避免把日志撑爆
                    var lines = stackTrace.Split(new[] { '\n' });
                    int n = Math.Min(3, lines.Length);
                    for (int i = 0; i < n; i++) Log("    " + lines[i].Trim(), LogLevel.Error);
                }
            }
            catch (Exception) { }
            finally { _mirroring = false; }
        }

        // ===== 分级读取（帧缓存）=====

        /// <summary>当前阈值（0–3）。读不到配置按默认 2。</summary>
        internal static int Verbosity
        {
            get { RefreshLevel(); return _levelThreshold; }
        }

        /// <summary>该级别在当前阈值下是否落盘。**先判级、后拼串**的调用点用它。</summary>
        internal static bool IsEnabled(LogLevel pLevel)
        {
            RefreshLevel();
            return (int)pLevel <= _levelThreshold;
        }

        private static void RefreshLevel()
        {
            int frame = -1;
            try { frame = UnityEngine.Time.frameCount; } catch (Exception) { }
            if (frame == _levelFrame) return;          // 每帧只读一次配置
            _levelFrame = frame;
            int value = DefaultVerbosity;
            try
            {
                var cfg = Models.UnrestConfig.Instance;
                if (cfg != null) value = cfg.LogVerbosity;
            }
            catch (Exception) { }
            _levelThreshold = value < 0 ? 0 : (value > 3 ? 3 : value);
        }

        // ===== 写盘 =====（以下所有入口都是「先判级、后拼串」）=====

        /// <summary>兼容入口：等价于 <see cref="LogLevel.Info"/>。</summary>
        internal static void Log(string pMessage) { Write(pMessage, LogLevel.Info); }

        internal static void Log(string pMessage, LogLevel pLevel) { Write(pMessage, pLevel); }

        internal static void Debug(string pMessage) { Write(pMessage, LogLevel.Debug); }

        internal static void Warn(string pMessage) { Write(pMessage, LogLevel.Warn); }

        internal static void Error(string pMessage) { Write(pMessage, LogLevel.Error); }

        /// <summary>
        /// 惰性 Debug：级别没开时**连字符串都不拼** —— 每帧/每轮的高频调用点必须用这个重载。
        /// </summary>
        internal static void LogDebug(Func<string> pBuild) { Write(pBuild, LogLevel.Debug); }

        /// <summary>惰性分级（非 Debug 级别的高频点用）。</summary>
        internal static void LogLazy(Func<string> pBuild, LogLevel pLevel) { Write(pBuild, pLevel); }

        /// <summary>
        /// 一次性样本：同一 key 的**首条**按 Info 落盘（让默认级别下仍能看见一行格式），
        /// 之后按 <paramref name="pAfter"/> 过滤。年度/每轮重复打的行用它。
        /// </summary>
        internal static void LogFirst(string pKey, string pMessage, LogLevel pAfter)
        {
            Write(pMessage, TakeFirst(pKey) ? LogLevel.Info : pAfter);
        }

        /// <summary>惰性版本：过滤掉的分支不会构造字符串。</summary>
        internal static void LogFirst(string pKey, Func<string> pBuild, LogLevel pAfter)
        {
            Write(pBuild, TakeFirst(pKey) ? LogLevel.Info : pAfter);
        }

        private static bool TakeFirst(string pKey)
        {
            if (string.IsNullOrEmpty(pKey)) return false;
            lock (_firstSeen) return _firstSeen.Add(pKey);
        }

        private static void Write(string pMessage, LogLevel pLevel)
        {
            if (!_ready || string.IsNullOrEmpty(_path)) return;
            if (!IsEnabled(pLevel)) return;            // ← 过滤在这里，早于任何拼接
            Append(pMessage);
        }

        private static void Write(Func<string> pBuild, LogLevel pLevel)
        {
            if (!_ready || string.IsNullOrEmpty(_path)) return;
            if (!IsEnabled(pLevel)) return;            // ← 过滤在这里：委托根本不会执行
            string message;
            try { message = pBuild == null ? null : pBuild(); }
            catch (Exception) { return; }
            Append(message);
        }

        private static void Append(string pMessage)
        {
            try
            {
                File.AppendAllText(_path, DateTime.Now.ToString("HH:mm:ss") + " " + (pMessage ?? "") + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception) { }
        }
    }
}

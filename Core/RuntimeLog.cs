using System;
using System.IO;
using System.Text;

namespace EconomyMod.Core
{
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
                Log("=== 启动 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===");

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
                Log("[Unity:" + type + "] " + (condition ?? ""));
                if (type == UnityEngine.LogType.Exception && !string.IsNullOrEmpty(stackTrace))
                {
                    // 只留前 3 行栈，避免把日志撑爆
                    var lines = stackTrace.Split(new[] { '\n' });
                    int n = Math.Min(3, lines.Length);
                    for (int i = 0; i < n; i++) Log("    " + lines[i].Trim());
                }
            }
            catch (Exception) { }
            finally { _mirroring = false; }
        }

        internal static void Log(string pMessage)
        {
            if (!_ready || string.IsNullOrEmpty(_path)) return;
            try
            {
                File.AppendAllText(_path, DateTime.Now.ToString("HH:mm:ss") + " " + (pMessage ?? "") + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception) { }
        }
    }
}

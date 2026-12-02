using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace EconomyMod.Core.Telemetry
{
    /// <summary>主线程使用的分世界年度 CSV 导出。开关和生命周期由调用方管理。</summary>
    internal static class AnnualTelemetry
    {
        private const int BatchRows = 200;
        private const float BatchSeconds = 5f;
        private const long RotateBytes = 4L * 1024 * 1024;
        private const string NewLine = "\r\n";
        private const string Header = "year,kingdom_id,name,actor_count,population,gdp,avg_wealth,gini,treasury,vault_city,phase,tech_stage";
        private static readonly UTF8Encoding Utf8Bom = new UTF8Encoding(true);
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly char[] CsvSpecial = { ',', '"', '\r', '\n' };
        private static readonly StringBuilder Buffer = new StringBuilder();
        private static readonly HashSet<(int Year, long KingdomId)> Seen = new HashSet<(int, long)>();

        private static string _root;
        private static string _worldId;
        private static string _path;
        private static string _backupPath;
        private static bool _failed;
        private static int _rows;
        private static float _firstPendingAt;

        internal static void Record(string root, string worldId, int year, long kingdomId, string name,
            int adults, int population, long gdp, double avgWealth, double gini, long treasury,
            long cityVault, string phase, int techStage, float now)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(worldId)) return;

            try
            {
                if (!string.Equals(_root, root, StringComparison.Ordinal)
                    || !string.Equals(_worldId, worldId, StringComparison.Ordinal))
                {
                    Reset();
                    _root = root;
                    _worldId = worldId;
                    var stem = Path.Combine(Path.GetFullPath(root), "saves", "telemetry_" + FileId(worldId));
                    _path = stem + ".csv";
                    _backupPath = stem + ".1.csv";
                    ReadKeys(_backupPath);
                    ReadKeys(_path);
                }

                if (_failed) return;
                if (Seen.Add((year, kingdomId)))
                {
                    if (_rows == 0) _firstPendingAt = now;
                    Buffer.AppendFormat(Invariant, "{0},{1},{2},{3},{4},{5},{6:R},{7:F3},{8},{9},{10},{11}",
                        year, kingdomId, Escape(name), adults, population, gdp, avgWealth, gini,
                        treasury, cityVault, Escape(phase), techStage);
                    Buffer.Append(NewLine);
                    _rows++;
                }

                Tick(now);
            }
            catch (Exception ex)
            {
                Disable(ex);
            }
        }

        internal static void Tick(float now)
        {
            if (_failed || _rows == 0) return;
            if (_rows >= BatchRows || now - _firstPendingAt >= BatchSeconds || now < _firstPendingAt)
                Flush();
        }

        internal static void Reset()
        {
            Flush();
            Buffer.Clear();
            Seen.Clear();
            _root = _worldId = _path = _backupPath = null;
            _rows = 0;
            _firstPendingAt = 0f;
            _failed = false;
        }

        private static void Flush()
        {
            if (_failed || _rows == 0) return;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                var batch = Buffer.ToString();
                var length = File.Exists(_path) ? new FileInfo(_path).Length : 0L;
                if (length > 0 && length + Utf8Bom.GetByteCount(batch) > RotateBytes)
                {
                    if (File.Exists(_backupPath)) File.Replace(_path, _backupPath, null);
                    else File.Move(_path, _backupPath);
                    length = 0;
                }

                File.AppendAllText(_path, length == 0 ? Header + NewLine + batch : batch, Utf8Bom);
                Buffer.Clear();
                _rows = 0;
            }
            catch (Exception ex)
            {
                Disable(ex);
            }
        }

        private static void ReadKeys(string path)
        {
            if (!File.Exists(path)) return;

            using (var reader = new StreamReader(path, Utf8Bom))
            {
                bool quoted = false;
                bool hasKey = false;
                (int Year, long KingdomId) key = default;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (!quoted)
                    {
                        int first = line.IndexOf(',');
                        int second = first < 0 ? -1 : line.IndexOf(',', first + 1);
                        hasKey = second >= 0
                            && int.TryParse(line.Substring(0, first), NumberStyles.Integer, Invariant, out key.Year)
                            && long.TryParse(line.Substring(first + 1, second - first - 1),
                                NumberStyles.Integer, Invariant, out key.KingdomId);
                    }

                    // 双引号转义为一对引号，翻转两次等于不变。跨行引号内的文本不会被误读成键。
                    foreach (char c in line)
                        if (c == '"') quoted = !quoted;
                    if (!quoted && hasKey) Seen.Add(key);
                }

                if (quoted) throw new IOException("Unterminated quoted telemetry record in " + path);
            }
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.IndexOfAny(CsvSpecial) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string FileId(string worldId)
        {
            // 正常 ID 保留可读文件名。特殊 ID 用独立前缀和摘要，避免路径穿越、非法字符和替换碰撞。
            if (worldId.Length <= 80)
            {
                bool safe = true;
                foreach (char c in worldId)
                {
                    // 大写 ID 走摘要，避免 Windows 将大小写不同的世界写进同一个文件。
                    if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || c == '-' || c == '_') continue;
                    safe = false;
                    break;
                }
                if (safe) return worldId;
            }

            using (var sha = SHA256.Create())
            {
                return "~" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(worldId)))
                    .Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static void Disable(Exception ex)
        {
            if (_failed) return;
            _failed = true;
            _rows = 0;
            Buffer.Clear();
            try { UnityEngine.Debug.LogWarning("[EconomyMod/Telemetry] Export disabled for this session: " + ex.Message); }
            catch (Exception) { /* 遥测及告警失败均不得影响结算。 */ }
        }
    }
}

using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Save
{
    /// <summary>
    /// 【2026-11-30 架构⑤】存档 envelope：把"各引擎自己往王国 data 塞 rb_* 键"收成
    /// **有版本、可分节、可迁移**的一层。
    ///
    /// 约定：
    ///   · 每个模块实现 ISaveSection，只负责自己的字符串序列化；
    ///   · SaveEnvelope 统一写 rb_schema_version + 各节自己的键；
    ///   · 读档时按 version 决定是否跑迁移；迁移按版本链式应用（v0→v1→…）；
    ///   · 任何一节抛异常只影响该节（其余节照常读写）。
    /// </summary>
    internal interface ISaveSection
    {
        string Key { get; }
        int Version { get; }
        string Serialize();
        void Deserialize(string raw);
    }

    internal static class SaveEnvelope
    {
        // 键值收口到 SaveSchema（注意：不是 SaveSchema.SchemaVersion——那是 rb_schema_ver，另一个键）
        internal const string SchemaVersionKey = SaveSchema.EnvelopeSchemaVersion;
        internal const int CurrentSchemaVersion = 1;

        private static readonly List<ISaveSection> _sections = new List<ISaveSection>(8);

        internal static void Register(ISaveSection section)
        {
            if (section == null || string.IsNullOrEmpty(section.Key)) return;
            for (int i = 0; i < _sections.Count; i++) if (_sections[i].Key == section.Key) return;
            _sections.Add(section);
        }

        internal static void Save(KingdomData data)
        {
            if (data == null) return;
            try { data.set(SchemaVersionKey, CurrentSchemaVersion.ToString()); } catch (Exception) { }
            for (int i = 0; i < _sections.Count; i++)
            {
                var s = _sections[i];
                try { data.set(s.Key, s.Serialize() ?? string.Empty); }
                catch (Exception) { }
            }
        }

        internal static void Load(KingdomData data)
        {
            if (data == null) return;
            int version = 0;
            try
            {
                string raw = string.Empty;
                data.get(SchemaVersionKey, out raw);
                int.TryParse(raw, out version);
            }
            catch (Exception) { version = 0; }

            var sections = new List<ISaveSection>(_sections);
            Migrate(sections, version);

            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                try
                {
                    string raw = string.Empty;
                    data.get(s.Key, out raw);
                    s.Deserialize(raw);
                }
                catch (Exception) { }
            }
        }

        /// <summary>迁移链：老档没有版本号 ⇒ version=0。新增 schema 时在末尾追加 case。</summary>
        private static void Migrate(List<ISaveSection> sections, int fromVersion)
        {
            if (fromVersion >= CurrentSchemaVersion) return;
            // v0 → v1：本层第一次引入，各节 Deserialize("") 自带默认值，无需搬运旧键。
        }

        internal static void Reset()
        {
            for (int i = 0; i < _sections.Count; i++)
            {
                try { _sections[i].Deserialize(string.Empty); } catch (Exception) { }
            }
        }

        internal static int SectionCount { get { return _sections.Count; } }

        internal static string HealthLine()
        {
            var parts = new List<string>(_sections.Count);
            for (int i = 0; i < _sections.Count; i++) parts.Add(_sections[i].Key + "@v" + _sections[i].Version);
            return parts.Count == 0 ? "无存档节" : string.Join(" · ", parts.ToArray());
        }
    }
}

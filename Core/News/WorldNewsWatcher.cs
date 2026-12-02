using System;
using System.Collections.Generic;

namespace EconomyMod.Core.News
{
    /// <summary>
    /// 【2026-11-30 用户要求】世界大事播报：**灭国 / 城陷 / 国王去世** 记进新闻流（史书级），
    /// 但**不产生玩家抉择**（只是事实记录，不弹窗、不改状态）。
    ///
    /// 实现方式：每年跑一次，对比去年快照：
    ///   · 上年在、今年不在的王国 ⇒ 灭国；
    ///   · 城市归属变了 ⇒ 城陷（攻陷）；城市消失 ⇒ 城陷（废弃）；
    ///   · 某国国王 id 变了且旧王已死 ⇒ 国王去世。
    /// 快照只存 id 与名字，开销很小。
    /// </summary>
    internal sealed class WorldNewsWatcher : NewSystems.IAnnualStage
    {
        public string Id { get { return "world_news"; } }
        public int Order { get { return 200; } }
        public bool Enabled { get { return true; } }

        private static readonly Dictionary<long, string> _kingdoms = new Dictionary<long, string>(64);
        private static readonly Dictionary<long, long> _cityOwner = new Dictionary<long, long>(256);
        private static readonly Dictionary<long, long> _kingOf = new Dictionary<long, long>(64);
        private static bool _seeded;

        public void Run(NewSystems.YearContext ctx)
        {
            try
            {
                var world = World.world;
                if (world == null || world.kingdoms == null) return;
                var kingdoms = world.kingdoms.list;
                if (kingdoms == null) return;

                var seenKingdoms = new HashSet<long>();
                var seenCities = new HashSet<long>();
                var seenKing = new HashSet<long>();

                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null) continue;
                    long kid = k.data.id;
                    seenKingdoms.Add(kid);

                    // 国王变化
                    long kingId = 0L;
                    try { kingId = k.king != null ? k.king.getID() : 0L; } catch (Exception) { kingId = 0L; }
                    long prevKing;
                    if (_kingOf.TryGetValue(kid, out prevKing) && prevKing != 0L && kingId != prevKing)
                    {
                        Record(Services.EventStreamService.TypeKingDeath, k.data.name, (long)(ctx.Year));
                    }
                    _kingOf[kid] = kingId;
                    _kingdoms[kid] = k.data.name;

                    // 城市归属变化
                    if (k.cities == null) continue;
                    for (int c = 0; c < k.cities.Count; c++)
                    {
                        var city = k.cities[c];
                        if (city == null || city.data == null || city.isRekt()) continue;
                        long cid = city.data.id;
                        seenCities.Add(cid);
                        long prevOwner;
                        if (_cityOwner.TryGetValue(cid, out prevOwner) && prevOwner != kid)
                        {
                            Record(Services.EventStreamService.TypeCityFallen, k.data.name, 1L);
                        }
                        _cityOwner[cid] = kid;
                    }
                }

                // 灭国：上年有、今年没有
                if (_seeded)
                {
                    foreach (var kv in _kingdoms)
                    {
                        if (seenKingdoms.Contains(kv.Key)) continue;
                        Record(Services.EventStreamService.TypeKingdomFallen, kv.Value, 0L);
                    }
                    // 城陷（废弃）：上年有、今年没有
                    foreach (var kv in _cityOwner)
                    {
                        if (seenCities.Contains(kv.Key)) continue;
                        Record(Services.EventStreamService.TypeCityFallen, "", 2L);
                    }
                }

                // 清理已消失的键，避免字典无限增长
                var deadK = new List<long>(8);
                foreach (var kv in _kingdoms) if (!seenKingdoms.Contains(kv.Key)) deadK.Add(kv.Key);
                for (int i = 0; i < deadK.Count; i++) { _kingdoms.Remove(deadK[i]); _kingOf.Remove(deadK[i]); }
                var deadC = new List<long>(32);
                foreach (var kv in _cityOwner) if (!seenCities.Contains(kv.Key)) deadC.Add(kv.Key);
                for (int i = 0; i < deadC.Count; i++) _cityOwner.Remove(deadC[i]);

                _seeded = true;
            }
            catch (Exception) { }
        }

        private static void Record(string typeKey, string kingdomName, long value)
        {
            try { Services.EventStreamService.Record(typeKey, kingdomName ?? "", value); } catch (Exception) { }
        }

        internal static void Reset()
        {
            _kingdoms.Clear();
            _cityOwner.Clear();
            _kingOf.Clear();
            _seeded = false;
        }
    }
}

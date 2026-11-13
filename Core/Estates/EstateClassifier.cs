using System;
using System.Collections.Generic;
using EconomyMod.Core.Data;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core.Estates
{
    /// <summary>
    /// 【R2 · 阶层分类器】把每城人口按职业 + 财富分位划进 4 个阶层。
    ///
    /// 0.51 的 <c>UnitProfession</c> 只有 5 个有效值（Nothing / Unit / King / Leader / Warrior，
    /// Baby 已废弃）——**没有工匠类**，所以经济新生那套「按 CitizenJobAsset 判工匠」不能照搬。
    /// 本分类器改用**职业 + 本城 Unit 财富分位数**（总纲已定稿口径）：
    ///
    ///   贵族 noble    = King | Leader
    ///   士兵 soldier  = Warrior
    ///   市民 burgher  = Unit 且个人 money ≥ 本城 Unit 财富 P<see cref="UnrestConfig.EstateBurgherPercentile"/>
    ///   平民 commoner = 其余 Unit / Nothing
    ///
    /// 性能纪律（总纲硬规则）：
    ///   · **每年每城一次**，不是每帧；城市人口几百，一年一次开销可忽略；
    ///   · 只排**本城** Unit 的财富，不做全图排序；
    ///   · 结果只存 <see cref="CityEconomyData.EstatePop"/>（每城 4 个 int），
    ///     **不逐人打 tag** —— 逐人判断用 <see cref="EstateOf"/> 现场判 profession + money。
    /// </summary>
    internal static class EstateClassifier
    {
        /// <summary>本城 Unit 的财富中转缓冲（复用，避免每年每城分配新数组）。</summary>
        private static readonly List<int> _wealth = new List<int>(512);
        // 【性能 A-1】单遍化池化数组（与 units 下标对齐，第二遍不再调 getProfession()/读 money）
        private static readonly List<byte> _unitKind = new List<byte>(512);   // 0=贵族 1=士兵 2=Unit候选 3=其他
        private static readonly List<int> _unitWealth = new List<int>(512);

        /// <summary>本年全球合计（<see cref="Store"/> 里累加，<see cref="ClassifyAll"/> 开头清零）——只用于 verbose 日志。</summary>
        private static int _sumNoble, _sumSoldier, _sumBurgher, _sumCommoner, _classifiedCities;

        /// <summary>逐城明细的日志门槛：人口低于此值的小村只进合计行，避免刷屏。</summary>
        private const int DetailMinPopulation = 10;

        // ===== 【W4②(b) 跨帧切片批次】=====
        // 实测 5864 单位 / 33 城下一轮全量分类约 22ms/年，且整轮压在年度那一帧里 ⇒ 年度尖峰来源之一。
        // 改成：年度入口只**启动**批次，真正分类由 TickFrame 按"单位预算"逐城摊派（照 InheritanceEngine 的游标写法）。
        // 语义保持：**不动任何 CityEconomyData**，只逐城覆盖 —— 所以没轮到的城市继续用上一轮的值
        // （读方 EstatePop / BurgherLine / 税链 / 控制力拿到的始终是"上一轮完整值"，不会出现 0/空中间态）。

        /// <summary>每帧处理的单位数上限（≈900 单位/帧 ⇒ 5864 单位约 7 帧消化完）。
        /// 按单位而非按城计数：城市人口差异极大（小村 5 人、大城上千），按城会给单帧制造新的尖峰。</summary>
        public const int ScanUnitsPerFrame = 900;

        private static bool _batchActive;          // 批次进行中
        private static int _batchCursor;           // 已处理到快照下标的哪里
        private static readonly List<City> _batchCities = new List<City>(64);   // 城市快照（边遍历边被原版改集合会抛）

        /// <summary>
        /// 年度批处理入口：**只启动批次**（首帧立刻做一批），实际分类由
        /// <see cref="TickFrame"/> 跨帧摊派。<b>受 <c>estates_enabled</c> 门控</b>；
        /// 开关关闭或总开关关闭时返回 false，调用方据此跳过一切接管逻辑（镜像承诺）。
        /// <para>【兼容模式 · 帝盒 · 阶层侧让位】面板/名册已改读帝盒的 12 阶层，我们这套 4 阶层在兼容模式下
        /// <b>不再算</b>（双轨 = 白算，还多一份年度开销）。只关入口：不删代码、不动数据结构 ——
        /// <c>CityEconomyData.EstatePop</c>/<c>BurgherLine</c> 保持上次的值，其它读取点照旧读得到。</para>
        /// </summary>
        /// <returns>是否真的启动了分类批次（false = 被开关或兼容模式挡下，调用方不要接管）。</returns>
        internal static bool ClassifyAll()
        {
            if (Compat.CompatMode.Active) return false;
            var cfg = UnrestConfig.Instance;
            if (!cfg.EconReworkEnabled || !cfg.EstatesEnabled) return false;

            try
            {
                var world = World.world;
                if (world == null || world.cities == null) return false;

                var cities = world.cities.list;
                _sumNoble = _sumSoldier = _sumBurgher = _sumCommoner = 0;
                _classifiedCities = 0;
                // 快照城市列表（只拷引用，零数据分配；容量够就不扩容）
                _batchCities.Clear();
                for (int i = 0; i < cities.Count; i++) _batchCities.Add(cities[i]);
                _batchCursor = 0;
                _batchActive = _batchCities.Count > 0;

                // 当年至少先做一批（与改造前"年度里算完"的时序对齐，且预算同样受限）
                TickFrame();
                return true;
            }
            catch (Exception e)
            {
                // 绝不炸游戏（总纲硬规则）
                Debug.LogWarning("[经济] 阶层分类异常: " + e.Message);
                _batchActive = false;
                _batchCursor = 0;
                return false;
            }
        }

        /// <summary>
        /// 每帧由 <c>EconomyTickRunner.Update</c> 调用（已 try/catch 包住）：按
        /// <see cref="ScanUnitsPerFrame"/> 的单位预算把批次推进一段；全部城市处理完才打分布日志。
        /// 未完成时**什么都不写**，读方继续拿到上一轮的值。
        /// </summary>
        internal static void TickFrame()
        {
            if (!_batchActive) return;
            // 【W4·计时】切片耗时记到 **Estates.Slice**（不能也叫 "Estates"：年度那次调用会把它包在里面，
            //   同名会重复累加）。下一轮 capture 里 "Estates"+"Estates.Slice" 之和 = 改造前的年总量，
            //   而单帧值看 FrameStats 即可对照。
            long sub = PerfCounters.BeginSub();
            try
            {
                int spent = 0;   // 本帧已处理的单位数（每帧从 0 开始算预算）
                while (_batchCursor < _batchCities.Count && spent < ScanUnitsPerFrame)
                {
                    City city = _batchCities[_batchCursor];
                    _batchCursor++;
                    int units = 0;
                    try { if (city != null && city.units != null) units = city.units.Count; }
                    catch (Exception) { }
                    try { ClassifyCity(city); }
                    catch (Exception) { /* 单城失败不影响其它城 */ }
                    // 计入本帧预算：至少记 1，避免"空城"让循环白转
                    spent += units > 0 ? units : 1;
                }

                if (_batchCursor < _batchCities.Count) return;   // 还有城市：下一帧继续

                // 全部处理完 ⇒ 收尾（只打日志，不改数据）
                _batchActive = false;
                _batchCursor = 0;
                var cities = _batchCities;
                LogDistribution(cities);
            }
            catch (Exception e)
            {
                _batchActive = false;
                _batchCursor = 0;
                Debug.LogWarning("[经济] 阶层分类切片异常: " + e.Message);
            }
            finally
            {
                // 用 finally 保证计时收口（上面有 `return` 的早退路径）
                PerfCounters.EndSub("Estates.Slice", sub);
            }
        }

        /// <summary>
        /// 分类单城。市民线 = 本城 Unit 财富的百分位（默认 P70）。
        /// 城市人口不足 / 读不到时保持原数组不动（R0 起 EstatePop 恒 null，等于「未分类」）。
        /// </summary>
        private static void ClassifyCity(City city)
        {
            if (city == null || city.data == null) return;
            if (!city.isAlive()) return;

            var units = city.units;
            if (units == null || units.Count == 0) return;

            var cfg = UnrestConfig.Instance;

            // ── 第一遍：数各阶层 + 收本城 Unit 财富（单遍；kind/wealth 落池化数组）──
            int noble = 0, soldier = 0, burgher = 0, commoner = 0;
            _wealth.Clear();
            _unitKind.Clear();
            _unitWealth.Clear();
            for (int i = 0; i < units.Count; i++)
            {
                Actor a = units[i];
                if (a == null || !a.isAlive())
                {
                    _unitKind.Add(3); _unitWealth.Add(0);
                    continue;
                }

                UnitProfession prof = ProfessionOf(a);
                switch (prof)
                {
                    case UnitProfession.King:
                    case UnitProfession.Leader:
                        noble++; _unitKind.Add(0); _unitWealth.Add(0);
                        continue;
                    case UnitProfession.Warrior:
                        soldier++; _unitKind.Add(1); _unitWealth.Add(0);
                        continue;
                    case UnitProfession.Unit:
                        {
                            int w = WealthOf(a);      // 每人只读一次 money
                            _wealth.Add(w);
                            _unitKind.Add(2); _unitWealth.Add(w);
                            commoner++;               // 先按平民计，分位线出来后可能升为市民
                            continue;
                        }
                    default:
                        commoner++; _unitKind.Add(3); _unitWealth.Add(0);
                        continue;
                }
            }

            if (_wealth.Count == 0)
            {
                // 本城没有 Unit —— 市民恒 0，其余照常落位
                Store(city, noble, soldier, 0, commoner, 0);
                return;
            }

            // ── 第二遍：定市民线后**只用池化数据**把够线的 Unit 升为市民（零游戏调用）──
            float line = PercentileOf(_wealth, cfg.EstateBurgherPercentile);
            {
                int promoted = 0;
                int nUnits = units.Count < _unitKind.Count ? units.Count : _unitKind.Count;
                for (int i = 0; i < nUnits; i++)
                {
                    if (_unitKind[i] != 2) continue;
                    if (_unitWealth[i] >= line) promoted++;
                }
                burgher = promoted;
                commoner -= promoted;
            }

            Store(city, noble, soldier, burgher, commoner, (int)line);
        }

        /// <summary>
        /// 逐人判定阶层（**不落盘、不缓存**）—— 需要「某人属于哪个阶层」时用这个。
        /// <paramref name="burgherLine"/> 为本城市民财富线；小于 0 表示尚未分类（此时 Unit 全算平民）。
        /// </summary>
        internal static int EstateOf(Actor actor, float burgherLine)
        {
            if (actor == null) return EstateProfile.Commoner;

            UnitProfession prof = ProfessionOf(actor);

            switch (prof)
            {
                case UnitProfession.King:
                case UnitProfession.Leader:
                    return EstateProfile.Noble;
                case UnitProfession.Warrior:
                    return EstateProfile.Soldier;
                case UnitProfession.Unit:
                    if (burgherLine > 0f && WealthOf(actor) >= burgherLine)
                        return EstateProfile.Burgher;
                    return EstateProfile.Commoner;
                default:
                    return EstateProfile.Commoner;
            }
        }

        /// <summary>读职业。<c>Actor.data</c> 是 internal 字段，公开面只有 <c>getProfession()</c>。</summary>
        private static UnitProfession ProfessionOf(Actor a)
        {
            try { return a.getProfession(); }
            catch (Exception) { return UnitProfession.Nothing; }
        }

        /// <summary>读个人财富（<c>Actor.money</c> → <c>ActorData.money</c>）。<b>注意不是 <c>loot</c></b> —— 那是战利品，不是财富。</summary>
        private static int WealthOf(Actor a)
        {
            try { return a.money; }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// 百分位（0~1）。就地排序取下标，不额外分配。
        /// p 取 [0,1]；越界钳到两端，保证调用方永远拿得到一个有效阈值。
        /// </summary>
        private static float PercentileOf(List<int> values, float p)
        {
            int n = values.Count;
            if (n == 0) return 0f;
            if (p <= 0f) return int.MinValue;   // 全线达标（钳制下的极端：p=0）
            values.Sort();
            int idx = (int)(p * (n - 1) + 0.5f);
            if (idx < 0) idx = 0;
            if (idx >= n) idx = n - 1;
            return values[idx];
        }

        /// <summary>写回聚合数（每城一个 4 元素数组，缺省才分配）；顺带累加本年全球合计供 verbose 日志用。</summary>
        private static void Store(City city, int noble, int soldier, int burgher, int commoner, int burgherLine)
        {
            _sumNoble += noble;
            _sumSoldier += soldier;
            _sumBurgher += burgher;
            _sumCommoner += commoner;
            _classifiedCities++;

            var data = CityEconomy.Of(city);
            if (data == null) return;
            var pop = data.EstatePop;
            if (pop == null || pop.Length < EstateProfile.Count)
            {
                pop = new int[EstateProfile.Count];
                data.EstatePop = pop;
            }
            pop[EstateProfile.Noble] = noble;
            pop[EstateProfile.Soldier] = soldier;
            pop[EstateProfile.Burgher] = burgher;
            pop[EstateProfile.Commoner] = commoner;
            data.BurgherLine = burgherLine;   // 【R3】缓存市民财富线，供逐人判定阶层（WealthTax 分档）
        }

        /// <summary>
        /// 【R2 实机验收证据】阶层分布日志：一行全球合计 + 逐城明细（人口 ≥ <see cref="DetailMinPopulation"/>）。
        /// 只在 verbose（<c>log_worldlog</c>）下打，且**每年一次**，不在任何高频路径上。
        /// </summary>
        private static void LogDistribution(List<City> cities)
        {
            if (!UnrestConfig.Instance.LogToWorldLog) return;

            try
            {
                int year = EconomyMod.EconomyModMain.GetCurrentGameYear();
                Debug.Log("[经济] 阶层 年=" + year
                    + " 已分类城=" + _classifiedCities
                    + " 贵族=" + _sumNoble
                    + " 士兵=" + _sumSoldier
                    + " 市民=" + _sumBurgher
                    + " 平民=" + _sumCommoner);

                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || city.data == null || !city.isAlive()) continue;
                    var data = CityEconomy.Of(city);
                    var pop = data != null ? data.EstatePop : null;
                    if (pop == null || pop.Length < EstateProfile.Count) continue;

                    int total = pop[EstateProfile.Noble] + pop[EstateProfile.Soldier]
                        + pop[EstateProfile.Burgher] + pop[EstateProfile.Commoner];
                    if (total < DetailMinPopulation) continue;

                    Debug.Log("[经济] 阶层 城=" + GameHelpers.SafeCityName(city)
                        + " 人口=" + total
                        + " 贵族=" + pop[EstateProfile.Noble]
                        + " 士兵=" + pop[EstateProfile.Soldier]
                        + " 市民=" + pop[EstateProfile.Burgher]
                        + " 平民=" + pop[EstateProfile.Commoner]);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[经济] 阶层日志异常: " + e.Message);
            }
        }

        /// <summary>世界卸载 / 新地图：解除对旧世界 actor 的引用。</summary>
        internal static void Reset()
        {
            _wealth.Clear();
            // 【W4②(b)】批次状态随世界一起清（旧世界的 City 引用不能留到下一局）
            _batchActive = false;
            _batchCursor = 0;
            _batchCities.Clear();
        }
    }
}

using System.Collections.Generic;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 劳动分工引擎：读取原生 Actor.citizen_job（CitizenJobAsset），
    /// 按职业挂钩财富生产率——职业人口每年创造"工资"（劳动创造财富），
    /// 无业人口生产率低、不创造工资。职业 → 代码映射与生产率表均为纯数据，
    /// 供后台线程（TradeSimulationWorker）聚合每王国劳动统计复用。
    /// </summary>
    public static class LaborEngine
    {
        public const byte CodeNone = 0;   // 无业
        public const byte CodeFarm = 1;   // farmer
        public const byte CodeHunt = 2;   // hunter
        public const byte CodeWood = 3;   // woodcutter
        public const byte CodeMine = 4;   // miner / miner_deposit
        public const byte CodeBuild = 5;  // builder
        public const byte CodeOther = 6;  // 其他职业

        /// <summary>职业代码 → 财富生产率倍率（单一来源：后台线程的纯数据表）。</summary>
        /// <summary>法典工资乘数（义务教育/征兵等聚合）。</summary>
        /// <summary>【性能】工资乘数按王国缓存：同一年内 LawEngine 乘数不变，原来每角色一次 GetMods。</summary>
        private static readonly Dictionary<long, float> _wageMultCache = new Dictionary<long, float>(8);

        /// <summary>每个采集周期清一次缓存（由 DataCollector.Collect 调用）。</summary>
        private static readonly int[] _cycleWages = new int[CodeOther + 1];

        internal static bool BeginCycle(bool applySideEffects)
        {
            _wageMultCache.Clear();
            if (!applySideEffects || Core.Compat.CompatMode.Active) return false;
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.LaborEnabled) return false;
            float phaseMult = EconomyCycleModulator.IncomeMultiplier();
            // 法典系统删除后 WageMult 恒为 1，按原公式顺序预先计算各职业工资。
            for (byte code = 1; code <= CodeOther; code++)
                _cycleWages[code] = Mathf.Max(1, Mathf.RoundToInt(cfg.LaborWageBase * ProductivityOf(code) * phaseMult));
            return true;
        }

        internal static void PayCycleWage(Actor actor, byte code)
        {
            if (code == CodeNone || code > CodeOther) return;
            try { actor.addMoney(_cycleWages[code]); } catch (System.Exception) { }
        }

        private static float WageMult(Actor actor)
        {
            if (actor == null) return 1f;
            var k = actor.kingdom;
            if (k == null || k.data == null) return 1f;
            long kid = k.data.id;
            float cached;
            if (_wageMultCache.TryGetValue(kid, out cached)) return cached;
            // 【W3-A 2026-11-12】法典工资乘数（原 LawEngine.GetMods(kid).Wage）随法典系统删除 ⇒ 恒 1f。
            float v = 1f;
            _wageMultCache[kid] = v;
            return v;
        }

        public static float ProductivityOf(byte code) => TradeSimulationWorker.ProductivityOf(code);

        /// <summary>读取 Actor 的原生公民职业并映射为职业代码（0=无业）；半销毁对象返回 0。</summary>
        /// <summary>【性能】职业 id → 代码的**查表**（原来是每角色一次字符串 switch，多次比较）。</summary>
        private static readonly Dictionary<string, byte> _jobCodes = new Dictionary<string, byte>(8)
        {
            { "farmer", CodeFarm },
            { "hunter", CodeHunt },
            { "woodcutter", CodeWood },
            { "miner", CodeMine },
            { "miner_deposit", CodeMine },
            { "builder", CodeBuild },
        };

        public static byte JobCodeOf(Actor actor)
        {
            try
            {
                var job = actor.citizen_job;
                if (job == null) return CodeNone;
                byte code;
                return _jobCodes.TryGetValue(job.id, out code) ? code : CodeOther;
            }
            catch (System.Exception) { return CodeNone; }
        }

        /// <summary>
        /// 按职业发放年度工资（劳动创造财富）。工资 = 基础工资 × 职业生产率，
        /// 最低 1 金，受 LaborEnabled / LaborWageBase 配置控制。
        /// </summary>
        public static void PayWage(Actor actor, byte code)
        {
            // 【兼容模式 D · 2026-10-23】工资/劳动价值归帝盒人口经济 ⇒ 让位（不再给个体加钱）。
            if (Core.Compat.CompatMode.Active) return;
            if (code == CodeNone) return;
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.LaborEnabled) return;
            // 【2026-10-16】工资乘以当前阶段的收入乘数：萧条期腰斩、衰退期缩两成 —— 否则
            // 衰退/萧条只是"崩一次"，财富立刻按原速涨回来（用户实机反馈）。
            float phaseMult = EconomyCycleModulator.IncomeMultiplier();
            int wage = Mathf.Max(1, Mathf.RoundToInt(cfg.LaborWageBase * ProductivityOf(code) * WageMult(actor) * phaseMult));
            if (wage <= 0) return;
            try { actor.addMoney(wage); } catch (System.Exception) { }
        }
    }
}

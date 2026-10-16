namespace EconomyMod.Core.Cabinet
{
    /// <summary>
    /// 【R5.x · 民怨压力】四个内阁机制（国债违约 / 专营令 / 王室专营 / 将来的贪污）共同的**后果通道**。
    ///
    /// 为什么要单独一个通道：如果每个机制各自去改动荡，UnrestEngine 会变成一堆特例；这里只维护
    /// 一个整数压力值（随档保存，键 `rb_nat_pressure`），由 UnrestEngine 在**一个**读取点消费。
    ///
    /// 纪律：
    ///   · 只做加减与衰减，不直接改城市/王国的任何原版字段；
    ///   · 总开关关闭时读写都返回 0（镜像承诺：`econ_rework_enabled=false` ≡ 纯原版）；
    ///   · 钳到 [0, pressure_full×10] 防溢出（坏档/极端事件不会滚成天文数字）。
    /// </summary>
    internal static class CabinetPressure
    {
        /// <summary>压力上限（= 满值的 10 倍，纯粹防溢出；正常玩法远达不到）。</summary>
        private const int HardCap = 10000;

        /// <summary>读某王国的民怨压力（缺失/坏档 = 0）。</summary>
        internal static int Get(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return 0;
                long value;
                k.data.get(SaveSchema.NationPressure, out value);
                if (value <= 0L) return 0;
                return value > HardCap ? HardCap : (int)value;
            }
            catch (System.Exception) { return 0; }
        }

        /// <summary>加压力（amount ≤ 0 时空操作）；返回加后值。</summary>
        internal static int Add(Kingdom k, int amount)
        {
            if (amount <= 0) return Get(k);
            if (!Models.UnrestConfig.Instance.EconReworkEnabled) return Get(k);
            try
            {
                if (k == null || k.data == null) return 0;
                long next = Get(k) + (long)amount;
                if (next > HardCap) next = HardCap;
                k.data.set(SaveSchema.NationPressure, next);
                return (int)next;
            }
            catch (System.Exception) { return Get(k); }
        }

        /// <summary>年度衰减（所有王国各减 pressure_decay，减到 0 为止）；返回本年实际减少的总量。</summary>
        internal static int DecayAll()
        {
            if (!Models.UnrestConfig.Instance.EconReworkEnabled) return 0;
            int decay = (int)Models.UnrestConfig.Instance.PressureDecay;
            if (decay <= 0) return 0;
            int total = 0;
            try
            {
                var kingdoms = GameHelpers.KingdomSnapshot();
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null) continue;
                    int cur = Get(k);
                    if (cur <= 0) continue;
                    int next = cur > decay ? cur - decay : 0;
                    k.data.set(SaveSchema.NationPressure, (long)next);
                    total += cur - next;
                }
            }
            catch (System.Exception) { }
            return total;
        }

        /// <summary>该王国的压力折算成"动荡强度"（0..1），供 UnrestEngine 消费。</summary>
        internal static float Intensity(Kingdom k)
        {
            float full = Models.UnrestConfig.Instance.PressureFull;
            if (full <= 1f) full = 100f;
            float v = Get(k) / full;
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }
    }
}

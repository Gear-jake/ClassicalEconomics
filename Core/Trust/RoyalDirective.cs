using System;

namespace EconomyMod.Core.Trust
{
    /// <summary>
    /// 【信任度线 · 王命】国王性格档：把 <c>RulerEngine</c> 读到的原版 traits 归并成四档 + 中性。
    ///
    /// 为什么不直接暴露 RulerEngine 的画像：它的 RulerProfile 是私有类型，只对外提供修正器；
    /// 而王命要在"无世界 / 无认领国"的单元测试里也能构造，所以把性格收敛成可传入、可序列化的纯枚举，
    /// RulerEngine 只作为数据源（谁读谁负责，见 TrustEngine.ReadTemperament）。
    /// </summary>
    public enum RoyalTemperament
    {
        Neutral = 0,
        Greedy = 1,
        Ambitious = 2,
        Honest = 3,
        Wise = 4,
    }

    /// <summary>
    /// 王命模板（设计稿 §3 的四张表）。None = 当前没有王命。
    /// 用显式编号：枚举值会进存档串，顺序一旦变动 = 旧档被读成别的模板（且不会报错）。
    /// </summary>
    public enum RoyalDirectiveKind
    {
        None = 0,
        /// <summary>贪婪王：期限末国库 &gt;= 现值 x1.5。</summary>
        TreasuryTarget = 1,
        /// <summary>好战王：拿下指定目标城（TargetCityId）。</summary>
        Conquest = 2,
        /// <summary>仁厚王：稳定度 &gt;= TargetValue 且民怨 &lt; 40。</summary>
        StabilityPact = 3,
        /// <summary>睿智王：通商协定数 &gt;= TargetValue 且当年国库净增。</summary>
        CommercePact = 4,
    }

    /// <summary>王命年末结算的判定结果（先判完成再判超期：同年既达标又到期算完成）。</summary>
    public enum RoyalDirectiveOutcome
    {
        Pending = 0,
        Completed = 1,
        Expired = 2,
    }

    /// <summary>
    /// 王命完成后的"一次性奖励"种类（设计稿 §3：国库 / 稳定度 / 国策槽三选一，按性格）。
    ///
    /// 为什么只做"意图"而不直接发放：国库真金必须守恒（本工程对凭空造钱零容忍），
    /// 稳定度归 StabilityEngine、国策槽是信任档位的派生量，信任内核不应越权去写别人的账。
    /// 所以这里只产出意图，由 TrustEngine.ConsumeReward 交给接线方消费；
    /// 真金类（Treasury）内核自己用"居民 -> 金库"的真实转移落地，仍然是守恒的。
    /// </summary>
    public enum RoyalDirectiveReward
    {
        None = 0,
        Treasury = 1,
        Stability = 2,
        PolicySlot = 3,
    }

    /// <summary>
    /// 【信任度线 · 王命状态】一条王命的全部数据（设计稿 §3 + §6 的 LastDirective）。
    ///
    /// 值语义提醒（重要）：这是 struct，方法改的是"调用它的那个变量"。
    ///   · 权威实例只放在 TrustEngine 的静态字段里（在那边调用 Accept/Delay 才真正生效）；
    ///   · UI/门控通过 TrustEngine.Directive 拿到的是副本，只读展示即可；
    ///   · 想改状态请走 TrustEngine.AcceptDirective / DelayDirective / DeclineDirective，
    ///     直接在副本上点 Accept 不会影响存档里的那一条。
    ///
    /// 为什么坚持 struct：设计稿 §6 就写成 struct 四字段，且它每年只被整体赋值/整体序列化一次，
    /// 值语义反而更省心（不会出现两份引用互相漂移）。
    /// </summary>
    public struct RoyalDirective
    {
        /// <summary>模板；None = 无王命。</summary>
        public RoyalDirectiveKind Kind;

        /// <summary>判定目标值（国库额度 / 稳定度 / 协定数；夺城类恒 1）。</summary>
        public long TargetValue;

        /// <summary>期限年：year &gt; DeadlineYear 即超期。</summary>
        public int DeadlineYear;

        /// <summary>玩家是否已接旨。未接旨不阻止判定，它只影响 UI 语气与延期资格。</summary>
        public bool Accepted;

        /// <summary>好战王的目标城 id（0 = 不适用）。</summary>
        public long TargetCityId;

        /// <summary>是否已用过"请求延期"（设计稿：最多一次）。</summary>
        public bool Delayed;

        /// <summary>是否有一条生效中的王命。</summary>
        public bool Active { get { return Kind != RoyalDirectiveKind.None; } }

        /// <summary>接旨（幂等；无王命时是空操作）。</summary>
        public void Accept()
        {
            if (Kind == RoyalDirectiveKind.None) return;
            Accepted = true;
        }

        /// <summary>
        /// 请求延期（设计稿：-5 信任、最多一次）。返回 false = 没有王命或已经延期过。
        /// 信任扣减不在这里做（struct 不该制造外部副作用），由 TrustEngine.DelayDirective 负责。
        /// </summary>
        public bool Delay()
        {
            if (Kind == RoyalDirectiveKind.None || Delayed) return false;
            Delayed = true;
            Accepted = true;                        // 延期即默认接旨，免得 UI 又弹一次"接不接"
            DeadlineYear += TrustEngine.DirectiveDelayExtraYears;
            return true;
        }

        /// <summary>拒绝：清空本条（-15 信任同样由 TrustEngine 负责，保持本结构无副作用）。</summary>
        public void Decline()
        {
            Clear();
        }

        /// <summary>清空全部字段（值语义：只影响调用方这个变量）。</summary>
        public void Clear()
        {
            Kind = RoyalDirectiveKind.None;
            TargetValue = 0L;
            DeadlineYear = 0;
            Accepted = false;
            TargetCityId = 0L;
            Delayed = false;
        }

        /// <summary>
        /// 按性格生成一条王命（设计稿 §3 的模板表）。
        ///
        /// 为什么目标值现算而不是传参：目标依赖"当下国情"（国库现值 / 可战目标城 / 通商协定数），
        /// 传参会让调用方重复读一遍世界；这里统一走 TrustEngine 的只读探针（异常一律兜底成 0/中性），
        /// 因此在无世界的单元测试里也能安全调用（只会得到 0 值，不会抛）。
        ///
        /// 返回 Kind == None 表示"今年没有条件下旨"（例如好战王没有可打的目标城），
        /// 调用方应当顺延到下一年而不是空转。
        /// </summary>
        public static RoyalDirective Issue(int year, RoyalTemperament temperament)
        {
            var directive = default(RoyalDirective);
            directive.DeadlineYear = year + TrustEngine.DirectiveTermYears(year);

            switch (temperament)
            {
                case RoyalTemperament.Greedy:
                    directive.Kind = RoyalDirectiveKind.TreasuryTarget;
                    // 现值 x1.5：国库为 0 或读不到时给保底额度，否则目标恒为 0（等于白送 +20 信任）
                    long now = TrustEngine.TreasuryNow();
                    // 现值 x1.5；先挡溢出（国库天文数字时 now*3 会翻负，目标会变成 0 = 白送 +20）
                    directive.TargetValue = now <= 0L ? 1000L
                        : now > long.MaxValue / 3L ? long.MaxValue
                        : (now * 3L) / 2L;
                    break;

                case RoyalTemperament.Ambitious:
                    directive.Kind = RoyalDirectiveKind.Conquest;
                    directive.TargetCityId = TrustEngine.PickTargetCityId();
                    if (directive.TargetCityId == 0L) return default(RoyalDirective);   // 无可战之城：不下旨
                    directive.TargetValue = 1L;
                    break;

                case RoyalTemperament.Honest:
                    directive.Kind = RoyalDirectiveKind.StabilityPact;
                    directive.TargetValue = 80L;
                    break;

                case RoyalTemperament.Wise:
                    directive.Kind = RoyalDirectiveKind.CommercePact;
                    directive.TargetValue = 2L;
                    break;

                default:
                    // 中性（读不到 traits / 没有国王）：给最宽松的一条，保证"国王也有要求"的手感
                    directive.Kind = RoyalDirectiveKind.StabilityPact;
                    directive.TargetValue = 70L;
                    break;
            }
            return directive;
        }

        /// <summary>
        /// 年度判定：先判"完成"再判"超期"（同年既达标又到期要算完成，别把玩家的胜利判成失败）。
        /// 依赖的全部是只读探针，缺对象/异常一律回退 Pending —— 绝不误判成完成或超期。
        /// </summary>
        public RoyalDirectiveOutcome Check(int year)
        {
            if (Kind == RoyalDirectiveKind.None) return RoyalDirectiveOutcome.Pending;

            bool done = false;
            switch (Kind)
            {
                case RoyalDirectiveKind.TreasuryTarget:
                    done = TrustEngine.TreasuryNow() >= TargetValue;
                    break;

                case RoyalDirectiveKind.Conquest:
                    done = TargetCityId != 0L && TrustEngine.CityOwnedByMe(TargetCityId);
                    break;

                case RoyalDirectiveKind.StabilityPact:
                    // 设计稿：稳定度达标 且 民怨 < 40（只满足一半不算完成）
                    done = TrustEngine.StabilityNow() >= (int)TargetValue && TrustEngine.PressureNow() < 40;
                    break;

                case RoyalDirectiveKind.CommercePact:
                    done = TrustEngine.PactCount() >= (int)TargetValue && TrustEngine.AnnualNetNow() > 0L;
                    break;
            }

            if (done) return RoyalDirectiveOutcome.Completed;
            return year > DeadlineYear ? RoyalDirectiveOutcome.Expired : RoyalDirectiveOutcome.Pending;
        }

        /// <summary>日志/诊断用的模板名（只进 runtime.log，不进 UI；界面文案由 UI 侧本地化）。</summary>
        internal static string LogName(RoyalDirectiveKind kind)
        {
            switch (kind)
            {
                case RoyalDirectiveKind.TreasuryTarget: return "国库达标";
                case RoyalDirectiveKind.Conquest: return "夺城";
                case RoyalDirectiveKind.StabilityPact: return "安定民心";
                case RoyalDirectiveKind.CommercePact: return "通商获利";
                default: return "无";
            }
        }
    }
}

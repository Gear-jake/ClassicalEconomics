namespace EconomyMod.Core.Tech
{
    /// <summary>
    /// 【B1 · 火器名册】一种火器的静态定义。全部数值只在这里出现一次，注册 / 发放 / 库存分片 / 面板显示一律读表。
    /// 新增一把枪 = 在本文件加一条 + 语言包加一个 item_&lt;id&gt; 键，不改任何发放逻辑。
    /// </summary>
    internal sealed class FirearmSpec
    {
        /// <summary>物品 id（带 tech_ 前缀，见开工单铁律 4）。</summary>
        internal string Id;
        /// <summary>本地化键：item_&lt;id&gt;。</summary>
        internal string LocaleKey;
        /// <summary>从哪件原版物品 clone（真实物品名或 $ 模板名；空 = 用注册表的候选链）。</summary>
        internal string CloneFrom;
        /// <summary>投射物 id；探活失败置 null ⇒ 该枪降级近战（仍注册、仍可发）。</summary>
        internal string Projectile;
        /// <summary>军备阶（2..4）。发放时只升不降，按此域比较。</summary>
        internal int Tier;
        /// <summary>造价：金 / 金属 / 木（一次发放扣一次城库）。</summary>
        internal int Gold, Metals, Wood;
        /// <summary>战斗数值（写进 ItemAsset.base_stats）。</summary>
        internal float Damage, Range, AttackSpeed, Accuracy, Crit;

        /// <summary>中文名（日志用；游戏内名称走 LocaleKey）。</summary>
        internal string DisplayName;
    }
}

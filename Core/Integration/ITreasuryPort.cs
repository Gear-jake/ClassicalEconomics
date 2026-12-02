namespace EconomyMod.Core.Integration
{
    /// <summary>
    /// 【兼容架构 · 端口】国库端口：把"钱存在哪儿、由谁扣"从业务代码里抽出来。
    ///
    /// 为什么要有端口层（2026-11-15 用户要求「接口多一点的模式，适配修改模块也快」）：
    ///   旧做法是在业务代码里直接写 `if (CompatMode.Active) { CompatMetrics.TrySpendKingdomTreasury(...) }`，
    ///   每接一个新模组就要回到每个调用点改一遍 —— 兼容点分散、白名单越来越长（Test-CompatMode 已 36 个文件）。
    ///   现在改成：业务代码只认 `Integration.Treasury`，**每种外部模组一个适配器文件**，
    ///   接新模组 = 新写一个实现 + 在注册表加一行 + 门禁白名单加一行，业务代码零改动。
    ///
    /// 约定：
    ///   · `External == false` 表示这本账是**我们自己的**（KingdomTreasury / 玩家钱包），业务代码照旧；
    ///   · `External == true` 表示钱在别人账上，**所有读写必须走本端口**（不许绕过直连）；
    ///   · 端口实现必须自己 try/catch（外部模组随时可能卸载/改版）。
    /// </summary>
    internal interface ITreasuryPort
    {
        /// <summary>适配器标识（诊断/门禁用，稳定字符串）。</summary>
        string Id { get; }

        /// <summary>true = 钱在外部模组的账上（我们只做界面与叙事）。</summary>
        bool External { get; }

        /// <summary>读余额；false = 读不到（外部不可用/该模组未加载）。</summary>
        bool TryRead(Kingdom kingdom, out long value);

        /// <summary>扣款；false = 余额不足或外部不可用（**不许部分扣款**）。</summary>
        bool TrySpend(Kingdom kingdom, long amount, out long after);

        /// <summary>入账；false = 外部不可用。</summary>
        bool TryAdd(Kingdom kingdom, long amount, out long after);
    }
}

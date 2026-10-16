namespace EconomyMod.UI
{
    /// <summary>
    /// 【只读探测】原版 ScrollWindow 当前展示的是哪一个窗口。
    ///
    /// 为什么走这条路：用户要求「打开原版城市窗口就出现城市面板、打开原版国家面板就出现王国面板」，
    /// 而 §3.1 的红线是**绝不给原版窗口打补丁**（掩码二分实证：给 StatsWindow / 国家窗口挂 Postfix，
    /// 原版国家面板的城市列表就点不动）。原版自己提供了**查询接口** ——
    /// <c>ScrollWindow.isCurrentWindow(id)</c>（public static，内部先判 null）与
    /// <c>ScrollWindow.isWindowActive()</c>：这是原版窗口系统自己维护的"当前窗口"状态，
    /// 我们**只读**它，一个驱动调用都不做。
    ///
    /// 窗口 id 的来源（反编译核实，不是猜的）：
    ///   · <c>MetaTypeLibrary</c>：city 的 <c>window_name = "city"</c>，kingdom 的 <c>= "kingdom"</c>；
    ///   · 原版代码确实这么调：<c>KingdomWindow.cs:188 ScrollWindow.showWindow("city")</c>、
    ///     <c>ActionLibrary.cs:1907 ScrollWindow.showWindow("kingdom")</c>；
    ///   · <c>showWindow(id)</c> 用 <c>_all_windows[id]</c> 取窗口，回调与 <c>isCurrentWindow</c>
    ///     比较的都是窗口的 <c>screen_id</c> ⇒ id 就是这两个字面量。
    ///
    /// 纪律：本类只允许出现 <c>isCurrentWindow</c> / <c>isWindowActive</c> 两个**查询**；
    ///       <c>showWindow</c> / <c>hideAllEvent</c> / <c>moveAllTo*</c> / <c>clickHide</c> /
    ///       <c>queueWindow</c> 等**驱动原版窗口**的调用一律禁止
    ///       （门禁 Test-NoVanillaWindowTouch 已加断言）。
    /// </summary>
    internal static class VanillaWindowProbe
    {
        /// <summary>原版城市窗口的 ScrollWindow id。</summary>
        internal const string IdCity = "city";
        /// <summary>原版国家（王国）面板的 ScrollWindow id。</summary>
        internal const string IdKingdom = "kingdom";

        /// <summary>原版城市窗口正在展示？（只查询，不打开也不关闭它）</summary>
        internal static bool IsCityWindowOpen()
        {
            try { return World.world != null && ScrollWindow.isCurrentWindow(IdCity); }
            catch (System.Exception) { return false; }
        }

        /// <summary>原版国家面板正在展示？（只查询）</summary>
        internal static bool IsKingdomWindowOpen()
        {
            try { return World.world != null && ScrollWindow.isCurrentWindow(IdKingdom); }
            catch (System.Exception) { return false; }
        }

        /// <summary>是否有任意原版窗口在展示（更便宜的前置判断，可用于早退）。</summary>
        internal static bool IsAnyWindowOpen()
        {
            try { return World.world != null && ScrollWindow.isWindowActive(); }
            catch (System.Exception) { return false; }
        }
    }
}

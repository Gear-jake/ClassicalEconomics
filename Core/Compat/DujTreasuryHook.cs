using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-10-26 用户要求】「财政走势」不做侧栏按钮，改为**跟随外交大修的「国库」窗口**：
    /// 它打开时把我们的窗口开起来（并锁定到同一个国家），它关掉时我们收起。
    ///
    /// 为什么单独一个文件：UI 层保持**不出现任何第三方类型名**（门禁
    /// `window-must-not-touch-third-party-types-or-windows` 锁死这条），
    /// 所有跟外交大修的耦合都收在这一处，UI 只认 `ShowFor(Kingdom)` 与 `IsOpen()`。
    ///
    /// 反射纪律：只走 `AppDomain.CurrentDomain.GetAssemblies()` + `asm.GetType(全名,false)`；
    /// **不** `Assembly.Load`、**不** `Type.GetType("第三方类型")`（门禁锁死）。
    /// 全程 fail-soft：找不到类型/方法只打一行警告，窗口不会因此崩。
    /// </summary>
    internal static class DujTreasuryHook
    {
        private const string TypeName = "DiplomacyOverhaul.TreasuryWindow";
        private const string HarmonyId = "com.classicaleconomics.flowtrend.treasury";
        /// <summary>它那个窗口在 `ScrollWindow._all_windows` 里的固定 id（源码 `TreasuryWindow.cs:14`）。</summary>
        private const string WindowId = "vd_treasury_window";

        private static bool _bound;
        private static FieldInfo _fAllWindows;
        private static FieldInfo _fShell;          // TreasuryWindow._shell（KingdomTabWindow）
        private static PropertyInfo _pIsOpen;      // KingdomTabWindow.IsOpen（它自己的开关真相）
        private static bool _diagLogged;

        internal static bool Bound { get { return _bound; } }

        /// <summary>首帧（所有模组已加载）调用一次：给它 `Open(Kingdom)` 挂 Postfix。</summary>
        internal static void TryBind()
        {
            if (_bound) return;
            // 只读窗口不使用经济让位的磁盘扫描结果；真正加载帝盒时仍保留互斥。
            if (CompatMode.DujState == CompatMode.State.ForceOff ||
                (CompatMode.DujState != CompatMode.State.ForceOn && CompatMode.EcAssemblyPresent())) return;
            try
            {
                Type t = FindType(TypeName);
                if (t == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 财政走势：找不到外交大修的国库窗口类型，暂不跟随");
                    return;
                }
                MethodInfo open = AccessTools.Method(t, "Open");
                if (open == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 财政走势：国库窗口没有 Open 方法，暂不跟随");
                    return;
                }
                new Harmony(HarmonyId).Patch(open,
                    postfix: new HarmonyMethod(typeof(DujTreasuryHook), nameof(OnOpened)));
                _bound = true;
                Debug.Log("[ClassicalEconomics] 财政走势：已挂到外交大修的国库窗口（打开即跟随，关闭即收起）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 财政走势：挂到国库窗口失败: " + e.Message);
            }
        }

        /// <summary>`TreasuryWindow.Open(Kingdom)` 的 Postfix：把我们的窗口开起来并锁到同一个国家。</summary>
        private static void OnOpened(Kingdom pKingdom)
        {
            try { UI.FlowTrendWindow.ShowFor(pKingdom); }
            catch (Exception) { }
        }

        /// <summary>
        /// 它那个国库窗口现在还开着吗。
        ///
        /// 【2026-10-26 实机修】原来只读 `ScrollWindow._all_windows["vd_treasury_window"]` 的
        /// `activeSelf` —— 实机反馈「关掉国库界面我们的窗口不消失」，因为那条路问错了地方：
        /// 它自己的开关真相是 `TreasuryWindow._shell.IsOpen`，而 `IsOpen` 用的是
        /// `window.gameObject.activeInHierarchy`（父节点停用时 activeSelf 仍是 true）。
        ///
        /// 现在的顺序：① 读 `_shell.IsOpen`（它的原话）→ ② 退回 `_all_windows` 的
        /// `activeInHierarchy` → ③ 两条都拿不到才当"还开着"（宁可不收，也不要把窗口莫名关掉），
        /// 并且**只记一次日志**，免得下次又看不出卡在哪。
        /// </summary>
        internal static bool IsOpen()
        {
            // ① 它自己的开关真相
            try
            {
                if (_pIsOpen == null || _fShell == null)
                {
                    Type t = FindType(TypeName);
                    if (t != null)
                    {
                        _fShell = t.GetField("_shell", BindingFlags.NonPublic | BindingFlags.Static);
                        if (_fShell != null)
                        {
                            Type shell = _fShell.FieldType;
                            _pIsOpen = shell.GetProperty("IsOpen", BindingFlags.Public | BindingFlags.Instance);
                        }
                    }
                }
                if (_fShell != null && _pIsOpen != null)
                {
                    object shell = _fShell.GetValue(null);
                    if (shell != null)
                    {
                        object v = _pIsOpen.GetValue(shell, null);
                        if (v is bool) return (bool)v;
                    }
                }
            }
            catch (Exception) { }

            // ② 退回原版滚动窗口表（改成 activeInHierarchy：父节点停用也算关）
            try
            {
                if (_fAllWindows == null)
                {
                    _fAllWindows = typeof(ScrollWindow).GetField("_all_windows",
                        BindingFlags.Public | BindingFlags.Static);
                }
                if (_fAllWindows != null)
                {
                    var dict = _fAllWindows.GetValue(null) as IDictionary;
                    if (dict != null)
                    {
                        var comp = dict[WindowId] as Component;
                        if (comp != null && comp.gameObject != null) return comp.gameObject.activeInHierarchy;
                    }
                }
            }
            catch (Exception) { }

            // ③ 都拿不到：当作还开着，但只提醒一次
            if (!_diagLogged)
            {
                _diagLogged = true;
                Debug.LogWarning("[ClassicalEconomics] 财政走势：读不到国库窗口的开关状态，将不自动收起");
            }
            return true;
        }

        private static Type FindType(string pFullName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly asm = asms[i];
                    if (asm == null || asm.IsDynamic) continue;
                    try
                    {
                        Type t = asm.GetType(pFullName, false);
                        if (t != null) return t;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return null;
        }
    }
}

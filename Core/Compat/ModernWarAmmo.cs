using System;
using System.Reflection;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-12 · 近代战争弹药接口（反射）】发枪之后同步发弹用。
    ///
    /// 为什么要这一层：近代战争的 `Warfare/SmallArmsAmmunition` 全是 `internal static`，
    /// 编译期引用不了，只能反射；而它的弹药系统又是**transpiler 注入**实现的 ——
    /// 一旦失配它只 LogWarning 放行、弹药退化成纯装饰（本项目已记过的静默降级陷阱）。
    /// 所以这里的纪律是：**找不到接口就不发枪**，绝不发一把没子弹的枪。
    ///
    /// 读到的三类东西：
    ///   · `SmallArmsAmmunition.Uses(Actor)` —— 该单位这件武器是否吃弹药；
    ///   · `SmallArmsAmmunition.Rounds(Actor)` / `Dry(Actor)` —— 携行量与打空判定（只做可用性旁证）；
    ///   · 任何 `internal/public static` 的"发弹"方法（名字命中 Give/Add/Supply/Load/Reload/Refill/Replenish，
    ///     首参是 Actor）—— 这是唯一会真的改变游戏状态的一步，调用前先在调用方做"接口不可用就跳过"判定。
    ///
    /// 本类**不缓存跨局状态**（类型句柄按程序集缓存，热重载后重新探测），异常一律吞掉并返回"不可用"。
    /// </summary>
    internal static class ModernWarAmmo
    {
        /// <summary>一次补给发多少发（对方接口若接受数量参数则用它；无参接口走它自己的默认量）。</summary>
        internal const int RoundsPerIssuance = 30;

        private static bool _probed;
        private static Type _type;
        private static MethodInfo _uses;
        private static MethodInfo _give;

        /// <summary>弹药接口是否可用（能找到"发弹"方法）。不可用 ⇒ 调用方必须跳过发枪。</summary>
        internal static bool Available
        {
            get
            {
                Probe();
                return _type != null && _give != null;
            }
        }

        /// <summary>
        /// 这件装备是不是需要弹药的枪械（按它注册时的命名约定判，零反射）：
        /// `em_` 前缀的 id 或 `em_firearm` 子类型 —— 与 EquipProcurement.IsForeignKit 同一套标记。
        /// </summary>
        internal static bool IsFirearm(ItemAsset pAsset)
        {
            try
            {
                if (pAsset == null) return false;
                string id = pAsset.id ?? string.Empty;
                if (id.StartsWith("em_", StringComparison.Ordinal)) return true;
                string subtype = pAsset.equipment_subtype ?? string.Empty;
                return string.Equals(subtype, "em_firearm", StringComparison.Ordinal);
            }
            catch (Exception) { return false; }
        }

        /// <summary>该单位当前武器是否吃弹药（对方接口读不到 = false：不拦无关的冷兵器）。</summary>
        internal static bool UsesAmmo(Actor pActor)
        {
            try
            {
                Probe();
                if (_uses == null || pActor == null) return false;
                object r = _uses.Invoke(null, new object[] { pActor });
                return r is bool && (bool)r;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 给它发一次弹。返回 true = 真的发到了（或对方明确表示该单位不需要弹药）。
        /// 返回 false = 接口缺失/调用异常 ⇒ **调用方必须跳过这次发枪**。
        /// </summary>
        internal static bool TryIssue(Actor pActor)
        {
            try
            {
                if (pActor == null) return false;
                Probe();
                if (_give == null) return false;

                var ps = _give.GetParameters();
                object[] args;
                if (ps.Length >= 2 && ps[1].ParameterType == typeof(int))
                    args = new object[] { pActor, RoundsPerIssuance };
                else if (ps.Length >= 1)
                    args = new object[] { pActor };
                else
                    return false;

                _give.Invoke(null, args);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>换局 / 热重载：丢掉句柄，下次重新探测。</summary>
        internal static void Reset()
        {
            _probed = false;
            _type = null;
            _uses = null;
            _give = null;
        }

        // ===== 探测 =====

        private static void Probe()
        {
            if (_probed) return;
            _probed = true;
            try
            {
                _type = FindType("SmallArmsAmmunition");
                if (_type == null) return;

                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

                var uses = _type.GetMethod("Uses", flags, null, new[] { typeof(Actor) }, null);
                if (uses != null && uses.ReturnType == typeof(bool)) _uses = uses;

                // "发弹"方法：名字命中补给类动词、静态、首参 Actor。
                // 全部 internal，所以 NonPublic 必须带上；找不到就保持 null（⇒ Available=false）。
                string[] verbs = { "Give", "Add", "Supply", "Resupply", "Load", "Reload", "Refill", "Replenish", "Issue" };
                var methods = _type.GetMethods(flags);
                for (int i = 0; i < methods.Length; i++)
                {
                    var m = methods[i];
                    if (m == null) continue;
                    string name = m.Name ?? string.Empty;
                    bool named = false;
                    for (int k = 0; k < verbs.Length; k++)
                    {
                        if (name.IndexOf(verbs[k], StringComparison.OrdinalIgnoreCase) >= 0) { named = true; break; }
                    }
                    if (!named) continue;
                    var ps = m.GetParameters();
                    if (ps.Length < 1 || ps.Length > 2) continue;
                    if (ps[0].ParameterType != typeof(Actor)) continue;
                    if (ps.Length == 2 && ps[1].ParameterType != typeof(int)) continue;
                    _give = m;
                    break;
                }
            }
            catch (Exception)
            {
                _type = null;
                _uses = null;
                _give = null;
            }
        }

        /// <summary>按**简单类型名**在所有已加载程序集里找（对方命名空间会随版本改，不能写死全名）。</summary>
        private static Type FindType(string pSimpleName)
        {
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Type[] types;
                    try { types = asms[i].GetTypes(); }
                    catch (ReflectionTypeLoadException e) { types = e.Types; }
                    catch (Exception) { continue; }
                    if (types == null) continue;
                    for (int k = 0; k < types.Length; k++)
                    {
                        var t = types[k];
                        if (t != null && string.Equals(t.Name, pSimpleName, StringComparison.Ordinal)) return t;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }
    }
}

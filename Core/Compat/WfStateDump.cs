using System;
using System.Reflection;
using System.Text;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-04 诊断】Worldfall 3D 状态全量快照。
    /// 实测困境：WorldBoxMod 找到了、Instance 有、IsFirstPerson 属性存在，但玩家在第一人称里
    /// 它仍返回 false、Host 为空 ⇒ 真正的 3D 信号不在这两个成员上。这个类把实例上所有可读
    /// 属性/字段的值打一行出来，用来一次性挑出正确的判据，不再猜。
    /// </summary>
    internal static class WfStateDump
    {
        internal static string Dump()
        {
            try
            {
                Type mod = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { mod = asm.GetType("FirstPerson.WorldBoxMod", false); } catch (Exception) { }
                    if (mod != null) break;
                }
                if (mod == null) return "WorldBoxMod 未找到";

                const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                object inst = null;
                var instProp = mod.GetProperty("Instance", any);
                if (instProp != null) inst = instProp.GetValue(null, null);
                if (inst == null)
                {
                    var instField = mod.GetField("Instance", any);
                    if (instField != null) inst = instField.GetValue(null);
                }
                if (inst == null) return "Instance 为空";

                var sb = new StringBuilder(768);
                foreach (var p in mod.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                    string v;
                    try
                    {
                        object val = p.GetValue(inst, null);
                        if (val == null) v = "null";
                        else if (val is bool || val is int || val is float || val is string) v = val.ToString();
                        else v = val.GetType().Name;
                    }
                    catch (Exception) { v = "?"; }
                    sb.Append(p.Name).Append("=").Append(v).Append("; ");
                }
                return sb.ToString();
            }
            catch (Exception e) { return "dump 失败:" + e.Message; }
        }
    }
}
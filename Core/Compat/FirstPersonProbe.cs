using System;
using System.Collections.Generic;
using System.Reflection;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// Worldfall（3D 模组）状态探测。供地图渲染类功能判断「现在是 3D，不要接管 2D 图层」。
    ///
    /// 【2026-11-20 兼容 New Worldfall 加固】
    ///   旧版只认 `FirstPerson.WorldSteps.InFirstPerson / in_first_person` 两个名字；
    ///   新版 Worldfall 可能改名/换类型/换字段，于是这里改成**多候选扫描**：
    ///     1) 类型名候选：FirstPerson.WorldSteps、Worldfall.*3D*、*FirstPerson*
    ///     2) 成员候选：InFirstPerson / in_first_person / IsFirstPerson / ThreeDMode / In3D / is_3d
    ///   任一枚举到 bool 就采用；全都找不到时返回 false（= 按 2D 处理，保持旧行为）。
    ///   另提供 <see cref="WorldfallPresent"/> 供渲染层做降级决策。
    /// </summary>
    internal static class FirstPersonProbe
    {
        private static int _presentFrame = -1;
        private static bool _present;

        /// <summary>是否安装了 Worldfall 系（名字含 worldfall 的程序集）。每帧只算一次。</summary>
        internal static bool WorldfallPresent
        {
            get
            {
                int f = UnityEngine.Time.frameCount;
                if (f == _presentFrame) return _present;
                _presentFrame = f;
                _present = false;
                try
                {
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        try
                        {
                            var n = asm.GetName().Name;
                            if (n != null && n.IndexOf("worldfall", StringComparison.OrdinalIgnoreCase) >= 0)
                            { _present = true; break; }
                        }
                        catch (Exception) { }
                    }
                }
                catch (Exception) { }
                return _present;
            }
        }

        private static readonly string[] TypeNames =
        {
            "FirstPerson.WorldSteps",
            "Worldfall.FirstPerson",
            "Worldfall.ThreeD",
            "Worldfall.Worldfall3D",
            "FirstPerson.FirstPerson"
        };

        private static readonly string[] MemberNames =
        {
            "InFirstPerson", "in_first_person", "IsFirstPerson", "is_first_person",
            "ThreeDMode", "In3D", "is_3d", "Is3D"
        };

        private static int _assemblyGeneration;
        private static int _resolvedGeneration = -1;
        private static readonly List<MemberInfo> _modeMembers = new List<MemberInfo>();

        // 【2026-12-04 · 反编译实测更正】Worldfall 0.9.x 的真实入口是
        //   `FirstPerson.WorldBoxMod`（public 类型）上的**静态 Instance**，状态是它的**实例属性**：
        //   IsFirstPerson / GodShown / Diving / AnyMenuOpen / Host / View / Shown / SceneTerrain。
        //   原来的候选表只有 `FirstPerson.WorldSteps` + static bool，永远匹配不到 ⇒
        //   InFirstPersonMode() 恒 false（3D 下平滑边界不让位、投射物守卫前提失真）。
        private static bool _modResolved;
        private static PropertyInfo _modInstanceProp;
        private static FieldInfo _modInstanceField;
        private static PropertyInfo _modIsFirstPersonProp;
        private static PropertyInfo _modHostProp;

        static FirstPersonProbe()
        {
            AppDomain.CurrentDomain.AssemblyLoad += (_, __) =>
                System.Threading.Interlocked.Increment(ref _assemblyGeneration);
        }

        internal static bool InFirstPersonMode()
        {
            // 首选：WorldBoxMod.Instance.IsFirstPerson（实测的 0.9.x 形状）
            try
            {
                if (!_modResolved) ResolveMod();
                if (_modIsFirstPersonProp != null)
                {
                    object inst = _modInstanceProp != null ? _modInstanceProp.GetValue(null, null)
                                  : (_modInstanceField != null ? _modInstanceField.GetValue(null) : null);
                    bool v = inst != null && (bool)_modIsFirstPersonProp.GetValue(inst, null);
                    if (v) return true;
                    if (!WorldfallPresent) return false;
                    // 【2026-12-05 实机修正】真机现象：操控单位时在 2D 视角下 ControlledActor 非空、
                    //   一进 3D 反而变空（Worldfall 接管后原版 ControllableUnit 被清）。
                    //   可靠的 3D 判据是**相机**：2D 地图是正交相机，Worldfall 的第一人称是透视相机。
                    if (IsPerspectiveCamera()) return true;
                    if (ControlledActor != null) return true;
                }
            }
            catch (Exception) { }

            int generation = System.Threading.Volatile.Read(ref _assemblyGeneration);
            if (_resolvedGeneration != generation)
            {
                _resolvedGeneration = generation;
                ResolveMembers();
            }
            foreach (var member in _modeMembers)
            {
                try
                {
                    if (member is PropertyInfo property) return (bool)property.GetValue(null);
                    return (bool)((FieldInfo)member).GetValue(null);
                }
                catch (Exception) { }
            }
            return false;
        }

        /// <summary>解析 FirstPerson.WorldBoxMod：静态 Instance + 实例属性 IsFirstPerson / Host。</summary>
        private static void ResolveMod()
        {
            _modResolved = true;
            try
            {
                const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic;
                Type mod = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { mod = asm.GetType("FirstPerson.WorldBoxMod", false); } catch (Exception) { }
                    if (mod != null) break;
                }
                if (mod == null) return;

                _modInstanceProp = mod.GetProperty("Instance", BindingFlags.Static | any);
                _modInstanceField = mod.GetField("Instance", BindingFlags.Static | any);
                _modIsFirstPersonProp = mod.GetProperty("IsFirstPerson", BindingFlags.Instance | any);
                _modHostProp = mod.GetProperty("Host", BindingFlags.Instance | any);
            }
            catch (Exception) { }
        }

        /// <summary>诊断用：把反射解析结果拼成一行（定位「面板为什么不出现」）。</summary>
        internal static string DebugLine()
        {
            try
            {
                if (!_modResolved) ResolveMod();
                object inst = _modInstanceProp != null ? _modInstanceProp.GetValue(null, null)
                              : (_modInstanceField != null ? _modInstanceField.GetValue(null) : null);
                return "WorldBoxMod=" + (_modInstanceProp != null || _modInstanceField != null ? "找到" : "未找到")
                    + " Instance=" + (inst != null ? "有" : "空")
                    + " IsFirstPerson属性=" + (_modIsFirstPersonProp != null ? "有" : "无")
                    + " Host属性=" + (_modHostProp != null ? "有" : "无")
                    + " 判定=" + (InFirstPersonMode() ? "3D" : "2D");
            }
            catch (System.Exception e) { return "诊断失败:" + e.Message; }
        }

        /// <summary>主相机是不是透视相机（= Worldfall 的第一人称/3D 视图）；2D 地图是正交相机。</summary>
        internal static bool IsPerspectiveCamera()
        {
            try
            {
                var cam = UnityEngine.Camera.main;
                if (cam == null) return false;
                return !cam.orthographic;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 【2026-12-05】原版「当前被玩家操控的单位」。
        /// 这是比 Worldfall 内部字段更可靠的信号：实测 WorldBoxMod.Instance 上
        /// IsFirstPerson 恒 false、Host 恒 null（它们不是运行时状态），
        /// 而 Worldfall 的附身走的就是原版 `ControllableUnit` 那套（Combat Gods 也用 setControllableCreature 进 3D）。
        /// </summary>
        internal static Actor ControlledActor
        {
            get
            {
                try { return ControllableUnit.getControllableUnit(); }
                catch (Exception) { return null; }
            }
        }

        /// <summary>当前被附身的单位（3D 扮演对象）；不在 3D 或取不到时返回 null。</summary>
        internal static Actor PossessedActor
        {
            get
            {
                try
                {
                    if (!_modResolved) ResolveMod();
                    if (_modHostProp == null) return null;
                    object inst = _modInstanceProp != null ? _modInstanceProp.GetValue(null, null)
                                  : (_modInstanceField != null ? _modInstanceField.GetValue(null) : null);
                    if (inst != null)
                    {
                        var viaWf = _modHostProp.GetValue(inst, null) as Actor;
                        if (viaWf != null) return viaWf;
                    }
                    // Worldfall 的 Host 实测恒 null ⇒ 回落原版「正在操控的单位」
                    return ControlledActor;
                }
                catch (Exception) { return null; }
            }
        }

        private static void ResolveMembers()
        {
            _modeMembers.Clear();
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            var seen = new HashSet<Type>();
            foreach (string name in TypeNames)
            {
                foreach (var assembly in assemblies)
                {
                    Type type;
                    try { type = assembly.GetType(name, false); } catch (Exception) { continue; }
                    if (type == null) continue;
                    if (seen.Add(type)) AddMembers(type);
                    break;
                }
            }
            // 已知入口存在时不做全域类型扫描；未知入口的正、负结果同样缓存。
            if (_modeMembers.Count != 0) return;
            foreach (var assembly in assemblies)
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch (Exception) { continue; }
                foreach (var type in types)
                {
                    string name = type?.FullName;
                    if (name == null || name.IndexOf("FirstPerson", StringComparison.OrdinalIgnoreCase) < 0 &&
                        name.IndexOf("Worldfall", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (seen.Add(type)) AddMembers(type);
                }
            }
        }

        private static void AddMembers(Type type)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (string name in MemberNames)
            {
                try
                {
                    var property = type.GetProperty(name, flags);
                    if (property?.PropertyType == typeof(bool) && property.CanRead) _modeMembers.Add(property);
                    var field = type.GetField(name, flags);
                    if (field?.FieldType == typeof(bool)) _modeMembers.Add(field);
                }
                catch (Exception) { }
            }
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace EconomyMod.UI
{
    /// <summary>Optional legacy bridges. Calls public module-owned Open(Kingdom) methods only.</summary>
    internal static class KingdomPanelLegacyAdapters
    {
        private const string DiplomacyOwner = "diplomacy-overhaul";
        private static MethodInfo _getVassals;
        internal static bool DiplomacyOverhaulAvailable => _getVassals != null;

        internal static void RegisterKnownAdapters()
        {
            var diplomacy = FindAssembly("DiplomacyOverhaul");
            if (diplomacy != null)
            {
                RegisterOpen(diplomacy, "DiplomacyOverhaul.ParliamentWindow", "parliament", "外交大修·议会", "ui/Icons/iconKings", 10);
                RegisterOpen(diplomacy, "DiplomacyOverhaul.ElectionWindow", "election", "外交大修·选举", "ui/Icons/iconLeaders", 11);
                RegisterOpen(diplomacy, "DiplomacyOverhaul.TreasuryWindow", "treasury", "外交大修·国库", "ui/Icons/iconResGold", 12);
                RegisterOpen(diplomacy, "DiplomacyOverhaul.SituationWindow", "situation", "外交大修·局势", "ui/Icons/iconDiplomacy", 13);
                _getVassals = FindMethod(diplomacy, "DiplomacyOverhaul.Vassals", "GetVassals", typeof(Kingdom));
            }
            var empire = FindAssembly("EMPIRECRAFT");
            if (empire != null)
            {
                RegisterOpen(empire, "EmpireCraft.Scripts.UI.Windows.KingdomOverviewWindow", "overview", "帝国盒子·国情", "ui/Icons/iconKingdom", 20);
                RegisterOpen(empire, "EmpireCraft.Scripts.UI.Windows.TechWindow", "technology", "帝国盒子·科技", "ui/Icons/iconScience", 21);
                RegisterOpen(empire, "EmpireCraft.Scripts.UI.Windows.InstitutionWindow", "institution", "帝国盒子·制度", "ui/Icons/iconKingdom", 22);
                RegisterOpen(empire, "EmpireCraft.Scripts.UI.Windows.KingdomMilitaryWindow", "military", "帝国盒子·军事", "ui/Icons/iconArmy", 23);
            }
        }

        internal static bool TryGetVassals(Kingdom lord, out List<Kingdom> vassals)
        {
            vassals = new List<Kingdom>();
            if (_getVassals == null || lord == null || lord.isRekt()) return false;
            try
            {
                var result = _getVassals.Invoke(null, new object[] { lord }) as IEnumerable;
                if (result == null) return false;
                foreach (object item in result)
                {
                    var vassal = item as Kingdom;
                    if (vassal != null && !vassal.isRekt()) vassals.Add(vassal);
                }
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics][KingdomPanel] DiplomacyOverhaul vassal read failed: " + e.Message);
                vassals.Clear();
                return false;
            }
        }

        private static void RegisterOpen(Assembly assembly, string typeName, string id, string label, string icon, int order)
        {
            var method = FindMethod(assembly, typeName, "Open", typeof(Kingdom));
            if (method == null) return;
            KingdomPanelActionRegistry.Register("legacy:" + assembly.GetName().Name, id, label, icon, order,
                k => k != null && !k.isRekt(), k => method.Invoke(null, new object[] { k }));
        }

        private static MethodInfo FindMethod(Assembly assembly, string typeName, string methodName, Type arg)
        {
            if (assembly == null) return null;
            try
            {
                Type type = assembly.GetType(typeName, false);
                if (type == null)
                {
                    Type[] types;
                    try { types = assembly.GetTypes(); }
                    catch (ReflectionTypeLoadException e) { types = e.Types; }
                    string simpleName = typeName.Substring(typeName.LastIndexOf('.') + 1);
                    if (types != null)
                        for (int i = 0; i < types.Length; i++)
                            if (types[i] != null && string.Equals(types[i].Name, simpleName, StringComparison.Ordinal))
                            { type = types[i]; break; }
                }
                return type != null ? type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static,
                    null, new[] { arg }, null) : null;
            }
            catch { return null; }
        }

        private static Assembly FindAssembly(string token)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    string name = assemblies[i].GetName().Name ?? string.Empty;
                    if (name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return assemblies[i];
                    if (token == "EMPIRECRAFT" && name.IndexOf("EmpireCraft", StringComparison.OrdinalIgnoreCase) >= 0) return assemblies[i];
                }
                catch { }
            }
            return null;
        }
    }
}
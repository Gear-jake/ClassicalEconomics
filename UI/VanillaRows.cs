using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-29】直接克隆原版列表行。
    ///
    /// 用户要求：城市行 / 国王行不要我们自己拼，直接复制原版的样子与函数（近代战争把国王复制过去的同款做法）。
    /// 做法：
    ///   · 用 Resources.FindObjectsOfTypeAll 找到原版 CityListElement / PrefabUnitElement 的实例当模板；
    ///   · Instantiate 到我们的容器里，然后**反射调用它自己的 show(...)**——
    ///     这样头像、旗子、字体颜色、忠诚度配色、点击/悬停行为全部是原版实现，我们一行都不用抄；
    ///   · 失败则返回 null，调用方回退到自绘行。
    /// </summary>
    internal static class VanillaRows
    {
        private static CityListElement _cityTemplate;
        private static PrefabUnitElement _unitTemplate;
        private static MethodInfo _cityShow;
        private static MethodInfo _unitShow;

        private static T FindTemplate<T>() where T : Component
        {
            try
            {
                var all = Resources.FindObjectsOfTypeAll<T>();
                for (int i = 0; i < all.Length; i++)
                {
                    var c = all[i];
                    if (c == null) continue;
                    // 只要未被销毁的模板（Prefab 资源或隐藏实例都行）
                    return c;
                }
            }
            catch (Exception) { }
            return null;
        }

        private static MethodInfo ShowMethod(Type t, string name)
        {
            try
            {
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var m = t.GetMethod(name, flags);
                if (m != null) return m;
                var b = t.BaseType;
                while (b != null && m == null) { m = b.GetMethod(name, flags); b = b.BaseType; }
                return m;
            }
            catch (Exception) { return null; }
        }

        /// <summary>克隆一行原版城市行并填充；失败返回 null。</summary>
        internal static RectTransform CityRow(Transform parent, City city, float height)
        {
            if (parent == null || city == null) return null;
            try
            {
                if (_cityTemplate == null) _cityTemplate = FindTemplate<CityListElement>();
                if (_cityTemplate == null) return null;
                if (_cityShow == null) _cityShow = ShowMethod(typeof(CityListElement), "show");

                var clone = UnityEngine.Object.Instantiate(_cityTemplate, parent, false);
                clone.gameObject.SetActive(true);
                clone.name = "vanilla_city_row";

                var rt = clone.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(0f, 1f);
                    rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(0.5f, 1f);
                    rt.sizeDelta = new Vector2(0f, height);
                }
                var le = clone.GetComponent<LayoutElement>();
                if (le == null) le = clone.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = height;
                le.minHeight = height;
                le.flexibleWidth = 1f;

                if (_cityShow != null) _cityShow.Invoke(clone, new object[] { city });
                return rt;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 克隆城市行失败：" + e.Message);
                return null;
            }
        }

        /// <summary>克隆一行原版单位行（国王/村长）并填充；失败返回 null。</summary>
        internal static RectTransform UnitRow(Transform parent, Actor actor, float height)
        {
            if (parent == null || actor == null) return null;
            try
            {
                if (_unitTemplate == null) _unitTemplate = FindTemplate<PrefabUnitElement>();
                if (_unitTemplate == null) return null;
                if (_unitShow == null) _unitShow = ShowMethod(typeof(PrefabUnitElement), "show");

                var clone = UnityEngine.Object.Instantiate(_unitTemplate, parent, false);
                clone.gameObject.SetActive(true);
                clone.name = "vanilla_unit_row";

                var rt = clone.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(0f, 1f);
                    rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(0.5f, 1f);
                    rt.sizeDelta = new Vector2(0f, height);
                }
                var le = clone.GetComponent<LayoutElement>();
                if (le == null) le = clone.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = height;
                le.minHeight = height;
                le.flexibleWidth = 1f;

                if (_unitShow != null) _unitShow.Invoke(clone, new object[] { actor });
                return rt;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 克隆单位行失败：" + e.Message);
                return null;
            }
        }
    }
}
using System;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-04 · Worldfall 兼容 L1】3D 第一人称下的**只读经济面板**。
    ///
    /// 实现选择：本模组编译期**引用不到 UnityEngine.IMGUIModule**（GUIStyle 直接 CS1069），
    /// 所以不用 OnGUI + GUI.depth（侦察建议的那条路），改用 uGUI 自建 Canvas ——
    /// 与本仓库其它面板同一套技术栈，随 panel 一起可靠编译。
    ///
    /// L1 只读：显示附身单位所在国的国库 / 平均税率 / 城市数，不碰任何写操作。
    /// 中文字体用系统字体动态创建（Unity 内置字体无 CJK 字形）。
    /// </summary>
    internal sealed class WfHud : MonoBehaviour
    {
        private const int SortingOrder = 30000;

        private static WfHud _instance;
        private static Font _cjkFont;
        private static bool _fontTried;

        private Canvas _canvas;
        private RectTransform _root;
        private Text _line1;
        private Text _line2;
        private float _nextRefresh;

        /// <summary>幂等创建宿主对象（随场景保留）。</summary>
        internal static void Ensure()
        {
            if (_instance != null) return;
            try
            {
                var go = new GameObject("ClassicalEconomics.WorldfallHud");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _instance = go.AddComponent<WfHud>();
                _instance.Build();
            }
            catch (Exception e)
            {
                Core.RuntimeLog.Log("[3D] HUD 创建失败：" + e.Message);
            }
        }

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = SortingOrder;

            var panel = new GameObject("panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            _root = panel.GetComponent<RectTransform>();
            _root.anchorMin = _root.anchorMax = new Vector2(0f, 1f);
            _root.pivot = new Vector2(0f, 1f);
            _root.anchoredPosition = new Vector2(12f, -12f);
            _root.sizeDelta = new Vector2(320f, 76f);
            var img = panel.GetComponent<Image>();
            img.color = new Color(0.06f, 0.08f, 0.10f, 0.82f);
            img.raycastTarget = false;

            _line1 = MakeText("line1", 46f);
            _line2 = MakeText("line2", 22f);
            SetVisible(false);
        }

        private Text MakeText(string pName, float pY)
        {
            var go = new GameObject(pName, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(_root, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(10f, -pY + 34f);
            rt.sizeDelta = new Vector2(300f, 24f);
            var t = go.GetComponent<Text>();
            t.fontSize = 14;
            t.alignment = TextAnchor.MiddleLeft;
            t.color = new Color(0.92f, 0.90f, 0.82f, 1f);
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var f = GetFont();
            if (f != null) t.font = f;
            return t;
        }

        private static Font GetFont()
        {
            if (_fontTried) return _cjkFont;
            _fontTried = true;
            string[] names = { "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Arial Unicode MS" };
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    _cjkFont = Font.CreateDynamicFontFromOSFont(names[i], 14);
                    if (_cjkFont != null) return _cjkFont;
                }
                catch (Exception) { }
            }
            return null;
        }

        private void Update()
        {
            try
            {
                bool active = ModFlags.Worldfall && FirstPersonProbe.InFirstPersonMode()
                              && FirstPersonProbe.PossessedActor != null;
                SetVisible(active);
                if (!active) return;
                if (UnityEngine.Time.unscaledTime < _nextRefresh) return;
                _nextRefresh = UnityEngine.Time.unscaledTime + 0.5f;
                Refresh();
            }
            catch (Exception) { }
        }

        private void Refresh()
        {
            Actor host = FirstPersonProbe.PossessedActor;
            if (host == null) return;
            Kingdom kingdom = null;
            try { kingdom = host.kingdom; } catch (Exception) { }
            if (kingdom == null) { SetVisible(false); return; }

            string name = "无名";
            try { if (!string.IsNullOrEmpty(kingdom.name)) name = kingdom.name; } catch (Exception) { }
            if (_line1 != null) _line1.text = name + " · " + EconomyFacade.Line(kingdom);
            if (_line2 != null) _line2.text = "王座：" + (SafeKing(host) ? "本人" : "非本人") + "    身份：" + SafeProfession(host);
        }

        private static bool SafeKing(Actor a) { try { return a.isKing(); } catch (Exception) { return false; } }

        private static string SafeProfession(Actor a)
        {
            try
            {
                if (a.isKing()) return "君主";
                if (a.isCityLeader()) return "城主";
                if (a.isWarrior()) return "军人";
                return "平民";
            }
            catch (Exception) { return "—"; }
        }

        private void SetVisible(bool pOn)
        {
            try { if (_root != null && _root.gameObject.activeSelf != pOn) _root.gameObject.SetActive(pOn); }
            catch (Exception) { }
        }
    }
}
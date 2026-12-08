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
        private static Actor _lastHost;   // 粘住的操控对象（3D 里原版会清空 ControllableUnit）

        private static bool _ensured;
        private static float _nextDiag;
        private static int _diagLeft = 6;

        /// <summary>
        /// 每帧轻量驱动（EconomyModMain 调）：
        /// ① Worldfall 可能比我们晚加载 ⇒ HUD 必须**惰性重试创建**，不能只在启动时试一次；
        /// ② 前 6 次把反射解析结果打进日志，定位「面板为什么没出现」。
        /// </summary>
        /// <summary>【2026-12-05 审查·M-5】换局/读档时清掉粘住的操控对象，避免 3D 面板显示上一局的国家。</summary>
        internal static void ResetState()
        {
            _lastHost = null;
        }

        internal static void Tick()
        {
            try
            {
                if (_ensured && _diagLeft <= 0) return;
                if (!ModFlags.Worldfall) return;
                if (!_ensured) { _ensured = true; Ensure(); Core.RuntimeLog.Log("[3D] 检测到 Worldfall，HUD 宿主已创建"); }
                if (_diagLeft <= 0) return;
                if (UnityEngine.Time.unscaledTime < _nextDiag) return;
                _nextDiag = UnityEngine.Time.unscaledTime + 5f;
                _diagLeft--;
                Actor h = FirstPersonProbe.PossessedActor;
                Core.RuntimeLog.Debug("[3D] 探测：" + FirstPersonProbe.DebugLine() + " Host=" + (h != null ? h.name : "空"));
                Core.RuntimeLog.Debug("[3D] 全量状态：" + WfStateDump.Dump());
            }
            catch (Exception) { }
        }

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
                Core.RuntimeLog.Error("[3D] HUD 创建失败：" + e.Message);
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
            // 【2026-12-04】放**左下角**：右上角被 Worldfall 自己的王国信息面板占着，
            //   左上角是它的调试/FPS 行，只有左下角是空的（原版热键栏在底部正中）。
            _root.anchorMin = _root.anchorMax = new Vector2(0f, 0f);
            _root.pivot = new Vector2(0f, 0f);
            _root.anchoredPosition = new Vector2(12f, 96f);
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
                // 【2026-12-05】进 3D 后原版 ControllableUnit 会被清空 ⇒ 用「粘住上一次的操控对象」，
                //   否则面板会在第一人称里消失（实机就是这个现象）。
                Actor now = FirstPersonProbe.PossessedActor;
                if (now != null) _lastHost = now;
                bool active = ModFlags.Worldfall && FirstPersonProbe.InFirstPersonMode() && _lastHost != null;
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
            Actor host = FirstPersonProbe.PossessedActor ?? _lastHost;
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
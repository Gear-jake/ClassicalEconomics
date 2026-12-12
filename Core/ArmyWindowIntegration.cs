using System;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Core.Military;
using EconomyMod.UI;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【2026-12-07 · 用户纠正后的落点】「花国库钱造装备」挂在**原版军队窗口**，不再放在我们的王国面板军事页。
    ///
    /// 原版军队窗口（全部按反编译源码核实，不是猜的）：
    ///   · 类型 ArmyWindow : WindowMetaGeneric&lt;Army, ArmyData&gt; : StatsWindow（ArmyWindow.cs:7）；
    ///   · 窗口 id 字面量 "army" —— MetaTypeLibrary.cs:889-890 `id = "army"` / `window_name = "army"`，
    ///     同文件 1006 行 `ScrollWindow.showWindow("army")`；ScrollWindow 内部按 id 取窗口，
    ///     回调与 isCurrentWindow 比较的都是窗口的 screen_id ⇒ screen_id 就是 "army"；
    ///   · 属性行容器：StatsWindow 用 `transform.FindRecursive("content_stats")` 取 StatsRowsContainer（StatsWindow.cs:37）。
    ///
    /// 注入方式照本仓库既有模式（UI/KingdomPanelHost.cs 同款）：ScrollWindow.addCallbackShow 收 "army" 的显示回调，
    /// 在窗口内部挂一块「列装」区域。**零 Harmony、零原版统计行调用** —— 只读窗口结构 + 追加自己的子物体，
    /// tools/Test-NoVanillaWindowTouch.ps1 的两条通用断言（禁统计行方法名 / 禁把原版窗口类型当 Harmony 目标）都不触发。
    ///
    /// 钱：一律走 EquipProcurement（KingdomTreasury.Withdraw + LedgerTransfer.RecordSink 已在那边收口），
    ///     本文件只做 UI 与「点一下」的调用；不碰 kingdom.gold / city.gold，也不重写扣款逻辑。
    /// </summary>
    internal static class ArmyWindowIntegration
    {
        /// <summary>原版军队窗口的 ScrollWindow id。</summary>
        private const string WindowId = "army";
        /// <summary>我们注入的区块根节点名（幂等判据：按名字先清后建）。</summary>
        private const string BlockName = "CEArmyEquipBlock";
        /// <summary>原版属性行容器节点名。</summary>
        private const string StatsNode = "content_stats";

        // ===== 版面常量（原版窗口内部坐标：1 单位 ≈ 1 屏幕像素，与属性行同一量级）=====
        private const float PadX = 8f;
        private const float PadTop = 6f;
        private const float PadBottom = 6f;
        private const float TitleHeight = 18f;
        private const float RowHeight = 18f;
        private const float ButtonHeight = 26f;
        private const float NoteHeight = 30f;
        private const float GroupGap = 4f;
        private const float FallbackWidth = 320f;

        private static bool _installed;
        private static bool _fontReady;
        private static Font _font;
        private static bool _btnArtReady;
        private static Sprite _btnArt;
        private static bool _panelArtReady;
        private static Sprite _panelArt;
        private static readonly System.Collections.Generic.HashSet<string> _logged = new System.Collections.Generic.HashSet<string>();

        // ===== 安装 =====

        /// <summary>
        /// 挂接（幂等）。两个入口：
        ///   ① [RuntimeInitializeOnLoadMethod] —— 场景加载后自动跑一次；
        ///   ② 王国面板军事页打开时再显式调一次 —— 证据见 Core/Compat/CivMetrics.cs:461-465：
        ///      NML 编出来的程序集不保证走 ①，所以必须有显式兜底。
        /// 只注册一个静态回调，不依赖世界/存档是否已就绪（ScrollWindow 的回调表就是静态委托链）。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallBeforeSceneLoad() { TryInstall(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallOnSceneLoad() { TryInstall(); }

        internal static void TryInstall()
        {
            if (_installed) return;
            try
            {
                ScrollWindow.addCallbackShow(OnWindowShow);
                _installed = true;
                RuntimeLog.Log("[军队窗口] 列装区挂接完成：原版军队窗口（screen_id=" + WindowId + "，宿主节点 " + StatsNode + "）");
            }
            catch (Exception e) { LogOnce("挂接失败：" + e.Message); }
        }

        private static void OnWindowShow(string pScreenId)
        {
            if (pScreenId != WindowId) return;
            try
            {
                var window = ScrollWindow.getCurrentWindow();
                if (window == null || window.screen_id != WindowId) return;
                Rebuild(window);
            }
            catch (Exception e) { LogOnce("注入失败：" + e.Message); }
        }

        // ===== 整块重建（窗口每次显示 / 每次点击列装都重建，天然拿到最新数字）=====
        private static void Rebuild(ScrollWindow pWindow)
        {
            if (pWindow == null) return;

            Army army = null;
            Kingdom kingdom = null;
            try { army = SelectedMetas.selected_army; } catch (Exception) { }
            try { if (army != null && !army.isRekt()) kingdom = army.getKingdom(); } catch (Exception) { }

            Transform host = FindChild(pWindow.transform, StatsNode);
            bool inLayout = host != null && host.GetComponent<VerticalLayoutGroup>() != null;
            if (!inLayout) host = FindBackground(pWindow.transform);
            if (host == null)
            {
                LogOnce("未注入：军队窗口里既找不到 " + StatsNode + "，也找不到 Background");
                return;
            }

            RemoveOldBlocks(pWindow.transform);
            var block = BuildBlock(host, kingdom, inLayout);
            if (block == null) return;
            block.SetAsLastSibling();
            try { if (inLayout) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)host); } catch (Exception) { }
            LogOnce(inLayout
                ? "列装区宿主：" + StatsNode + "（跟随原版属性行竖向排列）"
                : "列装区宿主：Background（找不到属性行容器，按绝对定位兜底）");
        }

        private static RectTransform BuildBlock(Transform pHost, Kingdom pKingdom, bool pInLayout)
        {
            bool blocked = false;
            string why = string.Empty;
            int count = 0;
            int unitCost = 0;
            long total = 0L;
            string weapon = "-";

            try
            {
                string reason = EquipProcurement.BlockReason();
                if (pKingdom == null)
                {
                    blocked = true;
                    why = UIHelpers.L("kp_mil_no_data");
                }
                else
                {
                    EquipProcurement.Estimate(pKingdom, out count, out unitCost, out total, out weapon);
                    if (string.IsNullOrEmpty(weapon)) weapon = "-";
                    if (!string.IsNullOrEmpty(reason))
                    {
                        blocked = true;
                        why = reason == "yield" ? UIHelpers.L("kp_mil_yield") : UIHelpers.L("kp_mil_no_treasury");
                    }
                    else if (count <= 0)
                    {
                        blocked = true;
                        why = UIHelpers.L("kp_mil_nothing");
                    }
                }
            }
            catch (Exception e)
            {
                blocked = true;
                why = UIHelpers.L("kp_mil_no_data");
                LogOnce("预估失败：" + e.Message);
            }

            float height = PadTop + TitleHeight + RowHeight * 4f + GroupGap + ButtonHeight + GroupGap + NoteHeight + PadBottom;

            var go = new GameObject(BlockName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pHost, false);
            var root = go.GetComponent<RectTransform>();
            if (pInLayout)
            {
                root.anchorMin = new Vector2(0f, 1f);
                root.anchorMax = new Vector2(1f, 1f);
                root.pivot = new Vector2(0.5f, 1f);
                root.sizeDelta = new Vector2(0f, height);
                var le = go.AddComponent<LayoutElement>();
                le.minHeight = height;
                le.preferredHeight = height;
                le.flexibleWidth = 1f;
            }
            else
            {
                root.anchorMin = new Vector2(0f, 0f);
                root.anchorMax = new Vector2(0f, 0f);
                root.pivot = new Vector2(0f, 0f);
                root.anchoredPosition = new Vector2(20f, 22f);
                root.sizeDelta = new Vector2(FallbackWidth, height);
            }

            // 底衬：用原版内嵌面板素材；取不到就干脆不画底（绝不画成纯色色块）
            var bg = go.GetComponent<Image>();
            var panelArt = PanelArt();
            if (panelArt != null)
            {
                bg.sprite = panelArt;
                bg.type = Image.Type.Sliced;
                bg.color = new Color(1f, 1f, 1f, 0.10f);
            }
            else
            {
                bg.enabled = false;
            }
            bg.raycastTarget = false;   // 底衬不吃点击，原版窗口自己的点击照旧

            var font = GameFont();
            float y = PadTop;

            var title = UIHelpers.CreateText(UIHelpers.L("aw_equip_title"), root, 14f, UIStyles.Gold, font, TitleHeight, "Title");
            PlaceRow(title, y, TitleHeight, 0f, 1f, PadX, PadX, TextAnchor.MiddleLeft);
            y += TitleHeight;

            AddPair(root, y, UIHelpers.L("kp_mil_proc_weapon"), weapon, UIStyles.TextPrimary, font);
            y += RowHeight;
            AddPair(root, y, UIHelpers.L("kp_mil_proc_price"), unitCost.ToString("N0") + " " + UIHelpers.L("kp_mil_gold"), UIStyles.TextPrimary, font);
            y += RowHeight;
            AddPair(root, y, UIHelpers.L("kp_mil_proc_count"), count.ToString("N0") + " " + UIHelpers.L("kp_mil_people"), UIStyles.TextPrimary, font);
            y += RowHeight;
            AddPair(root, y, UIHelpers.L("kp_mil_proc_total"), total.ToString("N0") + " " + UIHelpers.L("kp_mil_gold"), UIStyles.Gold, font);
            y += RowHeight + GroupGap;

            bool usable = !blocked && pKingdom != null;
            var btn = UIHelpers.CreateButton(UIHelpers.L("kp_mil_proc_btn"), root, 0f, ButtonHeight, font, UIStyles.Bronze, 12f);
            if (btn != null)
            {
                PlaceRow(btn.gameObject, y, ButtonHeight, 0f, 1f, PadX, PadX, TextAnchor.MiddleCenter);
                var bimg = btn.GetComponent<Image>();
                var btnArt = ButtonArt();
                if (bimg != null && btnArt != null)
                {
                    bimg.sprite = btnArt;
                    bimg.type = Image.Type.Sliced;
                    bimg.color = Color.white;
                }
                btn.interactable = usable;
                if (bimg != null && !usable) bimg.color = new Color(0.62f, 0.62f, 0.62f, 0.85f);
                var nav = btn.navigation;
                nav.mode = Navigation.Mode.None;
                btn.navigation = nav;
                if (usable)
                {
                    var target = pKingdom;
                    var win = ScrollWindow.getCurrentWindow();
                    btn.onClick.AddListener(() => OnProcureClick(target, win));
                }
                y += ButtonHeight + GroupGap;
            }

            // 末行：可点 ⇒ 规则说明；不可点 ⇒ 为什么点不了（会让位给近代战争/帝盒，或金库未启用）
            string noteText = blocked ? why : UIHelpers.L("aw_equip_note");
            var note = UIHelpers.CreateText(noteText, root, 11f, blocked ? UIStyles.Warning : UIStyles.TextMuted, font, NoteHeight, "Note");
            PlaceRow(note, y, NoteHeight, 0f, 1f, PadX, PadX, TextAnchor.UpperLeft);
            return root;
        }

        private static void OnProcureClick(Kingdom pKingdom, ScrollWindow pWindow)
        {
            try
            {
                if (pKingdom != null)
                {
                    int done;
                    long spent;
                    int price;
                    string weapon;
                    var r = EquipProcurement.Procure(pKingdom, out done, out spent, out price, out weapon);
                    try
                    {
                        if (r == EquipProcurement.Result.Ok)
                            GameHelpers.NotifyLocalized("toast_mil_equip", GameHelpers.SafeKingdomName(pKingdom), done, spent);
                        else if (r == EquipProcurement.Result.Poor)
                            GameHelpers.NotifyLocalized("toast_mil_poor");
                        else if (r == EquipProcurement.Result.NoAmmo)
                            GameHelpers.NotifyLocalized("kp_mil_no_ammo");
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception e) { LogOnce("列装异常：" + e.Message); }

            try
            {
                var win = pWindow != null ? pWindow : ScrollWindow.getCurrentWindow();
                if (win != null && win.screen_id == WindowId) Rebuild(win);
            }
            catch (Exception) { }
        }

        // ===== 小工具 =====

        /// <summary>一行「标签 + 数值」：标签左对齐、数值右对齐（原版属性行的读法）。</summary>
        private static void AddPair(Transform pRoot, float pTop, string pLabel, string pValue, Color pValueColor, Font pFont)
        {
            var label = UIHelpers.CreateText(pLabel, pRoot, 12f, UIStyles.TextSecondary, pFont, RowHeight, "L");
            PlaceRow(label, pTop, RowHeight, 0f, 0.62f, PadX, 2f, TextAnchor.MiddleLeft);
            var value = UIHelpers.CreateText(pValue, pRoot, 12f, pValueColor, pFont, RowHeight, "V");
            PlaceRow(value, pTop, RowHeight, 0.62f, 1f, 2f, PadX, TextAnchor.MiddleRight);
        }

        /// <summary>
        /// 定位一行：锚在父级**上边缘**，用 offsetMin/offsetMax 定上下左右内缩。
        /// 为什么不用 sizeDelta + anchoredPosition：锚点跨 0/1 时那套要手算宽度补偿，容易算错；
        /// offset 是矩形相对锚框的绝对内缩，pivot 也不参与，最不容易错。
        /// </summary>
        private static void PlaceRow(GameObject pTextGo, float pTop, float pHeight, float pAnchorMinX, float pAnchorMaxX,
            float pLeft, float pRight, TextAnchor pAlign)
        {
            if (pTextGo == null) return;
            try
            {
                var rt = pTextGo.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(pAnchorMinX, 1f);
                    rt.anchorMax = new Vector2(pAnchorMaxX, 1f);
                    rt.pivot = new Vector2(0.5f, 1f);
                    rt.offsetMin = new Vector2(pLeft, -(pTop + pHeight));
                    rt.offsetMax = new Vector2(-pRight, -pTop);
                }
                var t = pTextGo.GetComponent<Text>();
                if (t != null) t.alignment = pAlign;
            }
            catch (Exception) { }
        }

        private static Font GameFont()
        {
            if (_fontReady) return _font;
            _fontReady = true;
            try { _font = LocalizedTextManager.current_font; } catch (Exception) { _font = null; }
            if (_font == null)
            {
                try { _font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch (Exception) { _font = null; }
            }
            return _font;
        }

        /// <summary>原版按钮素材：窗口自带按钮底图 → 从原版窗口预制体抽的按钮图 → 我们自绘的按钮底。</summary>
        private static Sprite ButtonArt()
        {
            if (_btnArtReady) return _btnArt;
            _btnArtReady = true;
            try { _btnArt = Resources.Load<Sprite>("ui/window_back_button_bg"); } catch (Exception) { _btnArt = null; }
            if (_btnArt == null) { try { _btnArt = VanillaSkin.ButtonSprite; } catch (Exception) { _btnArt = null; } }
            if (_btnArt == null) { try { _btnArt = UIArt.Get("button_9slice"); } catch (Exception) { _btnArt = null; } }
            return _btnArt;
        }

        /// <summary>原版内嵌面板素材（windowInnerSliced）；取不到返回 null，调用方不画底。</summary>
        private static Sprite PanelArt()
        {
            if (_panelArtReady) return _panelArt;
            _panelArtReady = true;
            try { _panelArt = VanillaSkin.InnerSprite; } catch (Exception) { _panelArt = null; }
            if (_panelArt == null) { try { _panelArt = UIArt.Get("panel_9slice"); } catch (Exception) { _panelArt = null; } }
            return _panelArt;
        }

        private static Transform FindChild(Transform pRoot, string pName)
        {
            if (pRoot == null || string.IsNullOrEmpty(pName)) return null;
            try
            {
                if (pRoot.name == pName) return pRoot;
                for (int i = 0; i < pRoot.childCount; i++)
                {
                    var hit = FindChild(pRoot.GetChild(i), pName);
                    if (hit != null) return hit;
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>找不到属性行容器时的兜底宿主：原版窗口底板层。</summary>
        private static Transform FindBackground(Transform pWindow)
        {
            if (pWindow == null) return null;
            try
            {
                var direct = pWindow.Find("Background");
                if (direct != null) return direct;
            }
            catch (Exception) { }
            string[] names = { "WindowBackground", "BackgroundWindow", "Window Background" };
            for (int i = 0; i < names.Length; i++)
            {
                var hit = FindChild(pWindow, names[i]);
                if (hit != null) return hit;
            }
            try { if (pWindow.childCount > 0) return pWindow.GetChild(0); } catch (Exception) { }
            return null;
        }

        /// <summary>幂等清理：先全树找同名区块（含内容容器与兜底宿主两处），全部关掉再销毁。</summary>
        private static void RemoveOldBlocks(Transform pWindow)
        {
            try
            {

                var all = pWindow.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    var t = all[i];
                    if (t != null && t.name == BlockName) t.gameObject.SetActive(false);
                }
                for (int i = 0; i < all.Length; i++)
                {
                    var t = all[i];
                    if (t != null && t.name == BlockName) UnityEngine.Object.Destroy(t.gameObject);
                }
            }
            catch (Exception) { }
        }

        private static void LogOnce(string pMessage)
        {
            try
            {
                if (!_logged.Add(pMessage)) return;
                RuntimeLog.Warn("[军队窗口] " + pMessage);
            }
            catch (Exception) { }
        }
    }
}

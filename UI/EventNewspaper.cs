using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Core;
using EconomyMod.Services;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-10-26 · 报纸版式】事件流窗口的**排版与素材**层（<see cref="EventWindow"/> 的 partial）。
    ///
    /// 版式（用户拍板「一版」）：
    /// <code>
    /// ┌──── 刊头（居中大标题）+ 双横线 ────┐
    /// │ 副标题：国名 · 第 N 年 · M 国        │
    /// ├──────────────────────────────────┤
    /// │ [插图 150×60]  族别小标签            │  ← 头条 = 最新一条
    /// │                大标题（事件名）      │
    /// │                正文（淡墨 1~2 行）   │
    /// ├──────────────────────────────────┤
    /// │ 简讯                              │
    /// │ ▸ 第 N 年 事件名      [24px 族图标] │  ← 每条一个族别图标
    /// └──────────────────────────────────┘
    /// </code>
    ///
    /// ## 素材来源（全部核实过存在，见文件末尾注释与门禁断言）
    /// · 纸底：`UIArt.Get("paper_9slice")`（我们自己的 `GameResources/ui/panels/paper_9slice.png`，
    ///   与 <see cref="EventChoiceWindow"/> 同一素材、同一条加载路径）；
    /// · 插图：**游戏自带**插画 `ui/illustrations/art_*`（与本体 `ListWindowLibrary` 的 `art_path` 同源，
    ///   走 `SpriteTextureLoader.getSprite` = `Resources.Load(path, typeof(Sprite))`）；
    /// · 图标：**游戏自带** `ui/Icons/icon*`；
    /// · 拿不到图 ⇒ **只画字**（不留白框、不抛异常）——素材是装饰，不能变成功能故障。
    ///
    /// ## 六族映射（family）
    /// 事件流的条目只带 `TypeKey`（`events.json` 的 `family` 属于**抉择事件定义**，不随条目落盘），
    /// 所以这里按 `TypeKey` 归六族：military / disaster / court / diplomacy / civil / finance，
    /// 无法归类时落到 `civil`（与 `DecisionEvents` 的默认族一致，见 `Core/DecisionEvents.cs:207`）。
    ///
    /// ## 颜色纪律
    /// 墨色只有本文件的三个常量（<see cref="Ink"/> / <see cref="FadedInk"/> / <see cref="PaperLight"/>）；
    /// 事件色带仍用 `UIStyles` 的既有语义色（那是**装饰色带**，不是正文墨色）。
    /// 门禁禁止本文件出现三常量以外的 `new Color(...)` 字面量。
    /// </summary>
    public partial class EventWindow
    {
        // ===== 墨色 / 纸色（唯一来源；报头墨 #302D28 / 淡墨 #5B5448 / 纸色 #E8D5AD）=====
        /// <summary>正文墨 #302D28。</summary>
        private static readonly Color Ink = new Color(0.188f, 0.176f, 0.157f);      // #302D28
        /// <summary>淡墨 #5B5448（正文副文 / 说明 / 折叠行）。</summary>
        private static readonly Color FadedInk = new Color(0.357f, 0.329f, 0.282f); // #5B5448
        /// <summary>纸色 #E8D5AD（窗口底板 / 深墨上的浅字）。</summary>
        private static readonly Color PaperLight = new Color(0.910f, 0.835f, 0.678f); // #E8D5AD

        // ===== 六族 → 插图（游戏自带插画）=====
        // 依据：本体 `ListWindowLibrary.cs` 的 art_path 表（art_armies/art_wars/art_kingdoms/art_alliances/art_cities
        // 都在那张表里），并已核对 `worldbox_Data/globalgamemanagers` 的 Resources 路径表里确实有这些名字。
        private const string ArtMilitary  = "ui/illustrations/art_armies";
        private const string ArtDisaster  = "ui/illustrations/art_wars";
        private const string ArtCourt     = "ui/illustrations/art_kingdoms";
        private const string ArtDiplomacy = "ui/illustrations/art_alliances";
        private const string ArtCivil     = "ui/illustrations/art_cities";
        private const string ArtFinance   = "ui/illustrations/art_cities";   // 财政复用「城市集市」插画（本体无 art_finance）

        // ===== 六族 → 图标（游戏自带 ui/Icons）=====
        // 依据：本体源码里出现过这六个路径，且 `worldbox_Data/resources.assets` 里能搜到这些名字。
        private const string IcoMilitary  = "ui/Icons/iconWar";
        private const string IcoDisaster  = "ui/Icons/iconFireSkull";
        private const string IcoCourt     = "ui/Icons/iconCrown";
        private const string IcoDiplomacy = "ui/Icons/iconKingdom";
        private const string IcoCivil     = "ui/Icons/iconVillages";
        private const string IcoFinance   = "ui/Icons/iconMoney";

        // ===== 六族 → 小标签键 =====
        private const string CatMilitary  = "event_paper_cat_military";
        private const string CatDisaster  = "event_paper_cat_disaster";
        private const string CatCourt     = "event_paper_cat_court";
        private const string CatDiplomacy = "event_paper_cat_diplomacy";
        private const string CatCivil     = "event_paper_cat_civil";
        private const string CatFinance   = "event_paper_cat_finance";

        private const float ArtWidth = 150f;
        private const float ArtHeight = 60f;
        private const float IconSize = 24f;

        /// <summary>事件类型 → 六族（流条目只有 TypeKey；未命中落 civil，与 DecisionEvents 默认族一致）。</summary>
        private static string FamilyOfType(string pTypeKey)
        {
            switch (pTypeKey)
            {
                case EventStreamService.TypePlunder:
                case EventStreamService.TypeCraftArsenal:
                case EventStreamService.TypeWholesale:
                    return "military";
                case EventStreamService.TypeDisaster:
                    return "disaster";
                case EventStreamService.TypeKingInherit:
                case EventStreamService.TypePolicy:
                case EventStreamService.TypePolicyFail:
                case EventStreamService.TypeNationFestival:
                    return "court";
                case EventStreamService.TypeNationDiplomacy:
                case EventStreamService.TypeNationClaim:
                    return "diplomacy";
                case EventStreamService.TypeBuildInv:
                case EventStreamService.TypeEraGolden:
                case EventStreamService.TypeEraRevival:
                case EventStreamService.TypeEraFlourish:
                case EventStreamService.TypeCollapse:
                case EventStreamService.TypeBanking:
                case EventStreamService.TypeBubbleBurst:
                case EventStreamService.TypeNationPolicy:
                case EventStreamService.TypeNationRelief:
                case EventStreamService.TypeNationBuild:
                case EventStreamService.TypeLawReform:
                    return "finance";
                default:   // 动荡 / 煽动 / 镇压 / 革命 / 起义 / 和谈 / 平定 / 抉择 → 民生
                    return "civil";
            }
        }

        private static string ArtOf(string pFamily)
        {
            switch (pFamily)
            {
                case "military":  return ArtMilitary;
                case "disaster":  return ArtDisaster;
                case "court":     return ArtCourt;
                case "diplomacy": return ArtDiplomacy;
                case "finance":   return ArtFinance;
                case "civil":     return ArtCivil;
                default:          return ArtCivil;   // 兜底：未知族按民生处理（与 FamilyOfType 的默认一致）
            }
        }

        private static string IconOf(string pFamily)
        {
            switch (pFamily)
            {
                case "military":  return IcoMilitary;
                case "disaster":  return IcoDisaster;
                case "court":     return IcoCourt;
                case "diplomacy": return IcoDiplomacy;
                case "finance":   return IcoFinance;
                case "civil":     return IcoCivil;
                default:          return IcoCivil;
            }
        }

        private static string CatKeyOf(string pFamily)
        {
            switch (pFamily)
            {
                case "military":  return CatMilitary;
                case "disaster":  return CatDisaster;
                case "court":     return CatCourt;
                case "diplomacy": return CatDiplomacy;
                case "finance":   return CatFinance;
                case "civil":     return CatCivil;
                default:          return CatCivil;
            }
        }

        /// <summary>取图：游戏自带资源；大小写两种写法都试（本体源码里两种都出现过）。失败返回 null，不抛。</summary>
        /// <summary>【2026-10-26 用户要求「在抉择事件里加图」】族别插图对外入口。
        /// 单一真源仍是本文件里的 ArtOf 表（门禁 Test-EventNewspaper 锁着它），抉择窗只调这个入口。</summary>
        internal static Sprite ArtSpriteForFamily(string pFamily)
        {
            return TrySprite(ArtOf(pFamily));
        }
        private static Sprite TrySprite(string pPath)
        {
            if (string.IsNullOrEmpty(pPath)) return null;
            Sprite s = null;
            try { s = SpriteTextureLoader.getSprite(pPath); } catch (System.Exception) { s = null; }
            if (s != null) return s;
            try
            {
                string lower = pPath.Replace("/Icons/", "/icons/");
                if (lower != pPath) s = SpriteTextureLoader.getSprite(lower);
            }
            catch (System.Exception) { s = null; }
            return s;
        }

        // ───────────────────────── 版面 ─────────────────────────

        /// <summary>整版渲染：刊头 → chips → 头条 → 简讯（按年折叠，口径与原实现一致）。</summary>
        private void BuildList()
        {
            int year = 0;
            try { year = EconomyModMain.GetCurrentGameYear(); } catch (System.Exception) { }
            int total = EventStreamService.TotalCount;

            AddMasthead(year, CountKingdoms());
            AddChips();

            // 合并双缓冲 → 过滤 → 按年降序（与原实现逐条一致，未改口径）
            var all = new List<EventStreamService.EventEntry>(EventStreamService.MajorCount + EventStreamService.Count);
            var major = EventStreamService.GetMajorRecent(EventStreamService.MajorCapacity);
            for (int i = 0; i < major.Count; i++) all.Add(major[i]);
            var minor = EventStreamService.GetMinorRecent(EventStreamService.Capacity);
            for (int i = 0; i < minor.Count; i++) all.Add(minor[i]);
            if (_filter != 0)
            {
                for (int i = all.Count - 1; i >= 0; i--)
                    if (FamilyOf(all[i].TypeKey) != _filter) all.RemoveAt(i);
            }
            all.Sort((a, b) => b.GameYear.CompareTo(a.GameYear));

            AddHeadline(all);
            AddSectionHead(total);

            if (all.Count == 0)
            {
                AddLine(UIHelpers.L("events_none"), FadedInk, 12f);
                return;
            }

            // 按年折叠：默认展开最近 3 年，更早的收起（点击年份行展开/收起）——与改版前一致
            const int DefaultExpandedYears = 3;
            int yearCursor = 0;
            int distinctYears = 0;
            while (yearCursor < all.Count)
            {
                int y = all[yearCursor].GameYear;
                int end = yearCursor;
                while (end < all.Count && all[end].GameYear == y) end++;
                int count = end - yearCursor;
                bool expanded = distinctYears < DefaultExpandedYears || _expandedYears.Contains(y);
                distinctYears++;

                if (!expanded)
                {
                    Color foldBg = FadedInk;
                    foldBg.a = 0.22f;
                    var fold = UIHelpers.CreateButton(UIHelpers.Lf("events_fold_year", y, count),
                        _content.transform, -1, Fs(24f), _gameFont, foldBg, Fs(11f));
                    SetChildLabelColor(fold.gameObject, Ink);
                    fold.onClick.AddListener(() =>
                    {
                        if (!_expandedYears.Add(y)) _expandedYears.Remove(y);
                        Rebuild();
                    });
                    var foldLe = fold.gameObject.AddComponent<LayoutElement>();
                    foldLe.flexibleWidth = 1f;
                    _lines.Add(fold.gameObject);
                    yearCursor = end;
                    continue;
                }

                AddLine(UIHelpers.Lf("events_year_hdr", y), FadedInk, 12f);
                for (int i = yearCursor; i < end; i++) AddEventRow(all[i]);
                AddRule(1f, FadedInk);
                yearCursor = end;
            }
        }

        /// <summary>刊头：粗横线 + 居中大标题 + 双细横线 + 副标题（国名 · 第 N 年 · M 国）。</summary>
        private void AddMasthead(int pYear, int pKingdoms)
        {
            AddRule(3f, Ink);

            var go = UIHelpers.CreateText(UIHelpers.L("event_paper_masthead"), _content.transform,
                Fs(20f), Ink, _gameFont, Fs(28f), "PaperMasthead");
            var txt = go.GetComponent<Text>();
            if (txt != null) { txt.alignment = TextAnchor.MiddleCenter; txt.fontStyle = FontStyle.Bold; }
            SetLayout(go, Fs(28f), -1f);
            _lines.Add(go);

            // 双横线：一粗一细（报纸刊头的经典分隔）
            AddRule(2f, Ink);
            AddRule(1f, FadedInk);

            string sub = UIHelpers.Lf("event_paper_subtitle", SubtitleName(), pYear, pKingdoms);
            var sg = UIHelpers.CreateText(sub, _content.transform, Fs(11f), FadedInk, _gameFont, Fs(18f), "PaperSubtitle");
            var st = sg.GetComponent<Text>();
            if (st != null) st.alignment = TextAnchor.MiddleCenter;
            SetLayout(sg, Fs(18f), -1f);
            _lines.Add(sg);
        }

        /// <summary>四个筛选 chip（功能与改版前一致，只换成纸/墨配色）。</summary>
        private void AddChips()
        {
            var chipRow = new GameObject("FilterChips", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            chipRow.transform.SetParent(_content.transform, false);
            var chipLe = chipRow.AddComponent<LayoutElement>();
            chipLe.preferredHeight = Fs(26f);
            chipLe.flexibleWidth = 1f;
            var hlg = chipRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4;
            hlg.childForceExpandWidth = true;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            _lines.Add(chipRow);

            Color offBg = FadedInk;
            offBg.a = 0.22f;
            for (int f = 0; f < FilterKeys.Length; f++)
            {
                int filter = f;
                var chip = UIHelpers.CreateButton(UIHelpers.L(FilterKeys[f]), chipRow.transform, -1, Fs(24f),
                    _gameFont, _filter == f ? Ink : offBg, Fs(11f));
                SetChildLabelColor(chip.gameObject, _filter == f ? PaperLight : Ink);
                chip.onClick.AddListener(() =>
                {
                    if (_filter == filter) return;
                    _filter = filter;
                    Rebuild();
                });
            }
            AddRule(1f, FadedInk);
        }

        /// <summary>头条：插图（按族） + 族别小标签 + 大标题 + 正文（淡墨）。没数据就一行占位。</summary>
        private void AddHeadline(List<EventStreamService.EventEntry> pAll)
        {
            if (pAll == null || pAll.Count == 0)
            {
                var ph = UIHelpers.CreateText(UIHelpers.L("event_paper_headline"), _content.transform,
                    Fs(13f), FadedInk, _gameFont, Fs(22f), "PaperHeadlineEmpty");
                var pt = ph.GetComponent<Text>();
                if (pt != null) pt.alignment = TextAnchor.MiddleCenter;
                SetLayout(ph, Fs(22f), -1f);
                _lines.Add(ph);
                return;
            }

            var e = pAll[0];
            string family = FamilyOfType(e.TypeKey);

            var row = new GameObject("PaperHeadline", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(_content.transform, false);
            var rowLe = row.AddComponent<LayoutElement>();
            rowLe.flexibleWidth = 1f;
            rowLe.minHeight = Fs(ArtHeight);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            hlg.childAlignment = TextAnchor.UpperLeft;
            _lines.Add(row);

            // 插图（拿不到就整块不画 —— 只画字，不留白框）
            AddSprite(row.transform, ArtOf(family), Fs(ArtWidth), Fs(ArtHeight));

            // 右栏：族别小标签 / 大标题 / 正文
            var col = new GameObject("PaperHeadlineCol", typeof(RectTransform), typeof(VerticalLayoutGroup));
            col.transform.SetParent(row.transform, false);
            var cle = col.AddComponent<LayoutElement>();
            cle.flexibleWidth = 1f;
            var vlg = col.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 2;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var kicker = UIHelpers.CreateText(UIHelpers.L(CatKeyOf(family)), col.transform,
                Fs(10f), FadedInk, _gameFont, Fs(14f), "PaperKicker");
            SetLayout(kicker, Fs(14f), -1f);

            var head = UIHelpers.CreateText(UIHelpers.L(e.TypeKey), col.transform,
                Fs(15f), Ink, _gameFont, Fs(22f), "PaperHeadlineText");
            var ht = head.GetComponent<Text>();
            if (ht != null) { ht.fontStyle = FontStyle.Bold; ht.alignment = TextAnchor.UpperLeft; }
            SetLayout(head, Fs(22f), -1f);

            string plain = string.IsNullOrEmpty(e.Detail) ? EventDesc(e) : UIHelpers.L(e.Detail);
            string body = string.IsNullOrEmpty(e.KingdomName) ? plain : e.KingdomName + "：" + plain;
            var bt = UIHelpers.CreateText(body, col.transform, Fs(11f), FadedInk, _gameFont, Fs(18f), "PaperHeadlineBody");
            SetLayout(bt, Fs(18f), -1f);

            // 头条行按「大标题换行后的真实高度」定高（沿用既有做法，避免压字）
            float rowWidth = Mathf.Max(80f, _panelRect.rect.width - Padding * 2f - Fs(ArtWidth) - Fs(20f));
            UIHelpers.FitRowHeightToText(row, head.GetComponent<Text>(), Fs(ArtHeight), rowWidth);
        }

        /// <summary>简讯区小标题（「简讯」+ 条数）。</summary>
        private void AddSectionHead(int pTotal)
        {
            var go = UIHelpers.CreateText(UIHelpers.L("event_paper_section"), _content.transform,
                Fs(13f), Ink, _gameFont, Fs(22f), "PaperSection");
            var t = go.GetComponent<Text>();
            if (t != null) { t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleLeft; }
            SetLayout(go, Fs(22f), -1f);
            _lines.Add(go);
            AddRule(1f, FadedInk);
        }

        /// <summary>短讯一行：族色带 + 正文（墨色） + 族别图标（24px，取不到就只画字）。</summary>
        private void AddEventRow(EventStreamService.EventEntry e)
        {
            string desc = string.IsNullOrEmpty(e.Detail)
                ? EventDesc(e)
                : UIHelpers.L(e.Detail); // 抉择事件：Detail=结果键（含选项后果文案）
            string kingdomPart = string.IsNullOrEmpty(e.KingdomName) ? "" : " · " + e.KingdomName;
            string family = FamilyOfType(e.TypeKey);

            var row = new GameObject("EventRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(_content.transform, false);
            var rowLe = row.AddComponent<LayoutElement>();
            rowLe.flexibleWidth = 1;
            rowLe.minHeight = Fs(18f);
            var rowHlg = row.GetComponent<HorizontalLayoutGroup>();
            rowHlg.spacing = 4;
            rowHlg.childControlWidth = true; rowHlg.childControlHeight = true;
            rowHlg.childForceExpandWidth = false; rowHlg.childForceExpandHeight = true;
            rowHlg.childAlignment = TextAnchor.MiddleLeft;
            _lines.Add(row);

            // 族别色带（保留既有的「事件色带」；色带用语义色，正文用墨色）
            var strip = new GameObject("Strip", typeof(RectTransform), typeof(Image));
            strip.transform.SetParent(row.transform, false);
            var srt = strip.GetComponent<RectTransform>();
            srt.sizeDelta = new Vector2(2, 0);
            strip.GetComponent<Image>().color = EventColor(e.TypeKey);
            strip.GetComponent<Image>().raycastTarget = false;
            var sle = strip.AddComponent<LayoutElement>();
            sle.preferredWidth = 2;
            sle.preferredHeight = Fs(18f);
            sle.flexibleWidth = 0;
            sle.flexibleHeight = 0;

            // 正文（唯一弹性项：占用剩余宽度，水平自动换行）
            var txt = UIHelpers.CreateText(UIHelpers.Lf("events_row", e.GameYear, kingdomPart, desc),
                row.transform, Fs(12f), Ink, _gameFont, Fs(18f));
            var tle = txt.AddComponent<LayoutElement>();
            tle.flexibleWidth = 1;
            tle.flexibleHeight = 0;
            var tRt = txt.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0, 0.5f); tRt.anchorMax = new Vector2(1, 0.5f);
            tRt.pivot = new Vector2(0.5f, 0.5f);
            tRt.anchoredPosition = Vector2.zero;
            tRt.sizeDelta = new Vector2(0, Fs(18f));

            // 族别图标（右侧 24px；取不到图就跳过，这一行只剩字）
            AddSprite(row.transform, IconOf(family), Fs(IconSize), Fs(IconSize));

            // 【布局修复】行高按文本换行后的真实高度回写（沿用改版前的做法，否则长文案第二行会压到下一行）
            float rowWidth = Mathf.Max(80f, _panelRect.rect.width - Padding * 2f - Fs(IconSize) - Fs(16f));
            UIHelpers.FitRowHeightToText(row, txt.GetComponent<Text>(), Fs(18f), rowWidth);
            var fitted = row.GetComponent<LayoutElement>();
            if (fitted != null && fitted.preferredHeight > Fs(18f)) sle.preferredHeight = fitted.preferredHeight;
            else if (sle != null) sle.preferredHeight = Fs(18f);
        }

        // ───────────────────────── 小工具 ─────────────────────────

        /// <summary>一条横分隔线（报纸的横线都用它画：粗细由 pHeight 定，颜色只能来自三个墨/纸常量）。</summary>
        private void AddRule(float pHeight, Color pColor)
        {
            var go = new GameObject("PaperRule", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_content.transform, false);
            var img = go.GetComponent<Image>();
            img.color = pColor;
            img.raycastTarget = false;
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = pHeight;
            le.minHeight = pHeight;
            le.flexibleWidth = 1f;
            _lines.Add(go);
        }

        /// <summary>
        /// 放一张图（插图 / 图标）。**取不到就什么也不建**（fail-soft：只画字、不留白框、不抛）。
        /// 返回创建的 GameObject（没建则 null）。
        /// </summary>
        private GameObject AddSprite(Transform pParent, string pPath, float pWidth, float pHeight)
        {
            Sprite s = TrySprite(pPath);
            if (s == null) return null;
            try
            {
                var go = new GameObject("PaperSprite", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(pParent, false);
                var img = go.GetComponent<Image>();
                img.sprite = s;
                img.preserveAspect = true;
                img.raycastTarget = false;
                img.color = Color.white;
                var le = go.AddComponent<LayoutElement>();
                le.preferredWidth = pWidth;
                le.preferredHeight = pHeight;
                le.minWidth = pWidth;
                le.minHeight = pHeight;
                le.flexibleWidth = 0;
                le.flexibleHeight = 0;
                _lines.Add(go);
                return go;
            }
            catch (System.Exception) { return null; }
        }

        private static void SetLayout(GameObject pGo, float pHeight, float pWidth)
        {
            if (pGo == null) return;
            try
            {
                var le = pGo.GetComponent<LayoutElement>();
                if (le == null) le = pGo.AddComponent<LayoutElement>();
                if (pHeight > 0f) { le.preferredHeight = pHeight; le.minHeight = pHeight; }
                if (pWidth > 0f) { le.preferredWidth = pWidth; le.minWidth = pWidth; le.flexibleWidth = 0f; }
            }
            catch (System.Exception) { }
        }

        /// <summary>把按钮里的 Label 文字改成指定墨色（CreateButton 默认给白字）。</summary>
        private static void SetChildLabelColor(GameObject pGo, Color pColor)
        {
            if (pGo == null) return;
            try
            {
                var t = pGo.GetComponentInChildren<Text>();
                if (t != null) t.color = pColor;
            }
            catch (System.Exception) { }
        }

        /// <summary>副标题里的「谁」（玩家认领国 → 该国名；未认领就留一个破折号）。</summary>
        private static string SubtitleName()
        {
            try
            {
                long mine = NationEngine.NationKingdomId;
                if (mine != 0)
                {
                    var k = GameHelpers.FindKingdom(mine);
                    string n = GameHelpers.SafeKingdomName(k);
                    if (!string.IsNullOrEmpty(n)) return n;
                }
            }
            catch (System.Exception) { }
            return "-";
        }

        /// <summary>存活王国数（副标题「六国」那格）。世界不在就 0。</summary>
        private static int CountKingdoms()
        {
            try
            {
                var list = GameHelpers.KingdomSnapshot();
                if (list == null) return 0;
                int n = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var k = list[i];
                    if (k != null && k.data != null && k.isAlive()) n++;
                }
                return n;
            }
            catch (System.Exception) { return 0; }
        }
    }
}

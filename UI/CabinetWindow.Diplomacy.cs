// 【已停用 2026-12-07】本类已停用（EconomyUI 不再 Create），改动仅供历史参考，功能以 CabinetPaperWindow 为准
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Core.Nation;
using EconomyMod.Models;
using EconomyMod.Services;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>【W2 分层】内阁窗口的"外交页"层：搜索框 + 全量国家列表 + 右侧外交动作区（2026-12-07 起不再有详情页），
    /// 以及待处理事件行、政策/法令/建筑行构件。</summary>
    public partial class CabinetWindow : FloatingWindow
    {

        // ══════════════════════════════════════════════════════════════════════════
        // 【2026-12-07 纠正二】外交页 = 搜索框 + 全部国家列表 + 右侧操作区。
        //
        // 旧实现只列 GDP 前 40 行、点一行整页翻成「详情页」——玩家没法对任意国家宣战。
        // 现在：
        //   · 搜索框按国名子串过滤（大小写不敏感，输入即筛；只重建列表，不重建输入框 ⇒ 不丢焦点）；
        //   · 左侧滚动列表 = World.world.kingdoms 全量（排除本国与已灭亡国），每行显示 国名 + 城市数 + 关系；
        //   · 选中一行后右侧操作区出现 宣战/求和/结盟/送礼 四个动作。
        //
        // 纪律：所有原版调用都走 NationCommand 命令门（拦截原因/回执统一，绝不"假装成功"）；
        //       宣战这类会改世界状态的动作用二次确认（第一次点击只把按钮变成「再点确认」）；
        //       调不到的动作（兼容让位/未认领/结算中/状态不符）**禁用并给出原因**。
        // ══════════════════════════════════════════════════════════════════════════

        private const float DipBodyH = 384f;      // 整页（搜索 + 左右两栏）高度
        private const float DipSearchH = 24f;     // 搜索框高
        private const float DipRowH = 24f;        // 列表一行高
        private const float DipActionBtnH = 28f;  // 右侧动作按钮高
        private const int DipListMax = 200;       // 行的物理上限（单图王国数远低于此，防极端图卡死）

        private RectTransform _dipListContent;    // 列表滚动内容（过滤/选中变化时只重建这里）
        private RectTransform _dipActionView;     // 右侧操作区容器

        /// <summary>外交动作种类（决定二次确认与命令门动作）。</summary>
        private enum DipKind { War, Peace, Alliance, Gift }

        private void BuildDiplomacyPage()
        {
            // 【纠正一 2026-12-07】外交大修在场：本页不提供任何外交界面（两套外交 UI 不能并存）
            if (Core.Compat.ModFlags.Diplomacy)
            {
                AddLine(UIHelpers.L("cabinet_dip_taken_over"), UIStyles.Warning, 12f);
                return;
            }

            AddLine(UIHelpers.L("cabinet_diplomacy"), UIStyles.Gold, 13f);
            AddLine(UIHelpers.L("cabinet_diplomacy_hint"), Muted, 11f);

            // 整页用「绝对定位容器」：页容器是 VerticalLayoutGroup，但这里要左右两栏 + 内嵌滚动，
            // 交给布局组会把列宽算乱，所以自己按锚点百分比切栏。
            var bodyGo = new GameObject("DipBody", typeof(RectTransform));
            bodyGo.transform.SetParent(CurPage.transform, false);
            var bodyRt = bodyGo.GetComponent<RectTransform>();
            bodyRt.anchorMin = new Vector2(0f, 1f);
            bodyRt.anchorMax = new Vector2(1f, 1f);
            bodyRt.pivot = new Vector2(0.5f, 1f);
            bodyRt.sizeDelta = new Vector2(-4f, Fs(DipBodyH));
            bodyRt.anchoredPosition = Vector2.zero;
            var bodyLe = bodyGo.AddComponent<LayoutElement>();
            bodyLe.preferredHeight = Fs(DipBodyH);
            bodyLe.minHeight = Fs(DipBodyH);
            bodyLe.flexibleWidth = 1f;
            CurLines.Add(bodyGo);

            BuildDipSearch(bodyRt);
            _dipListContent = BuildDipListView(bodyRt);
            _dipActionView = BuildDipActionView(bodyRt);

            RebuildDipList();      // 左栏：全部国家（可滚动）
            RebuildDipActions();   // 右栏：当前选中国家的动作
        }

        /// <summary>搜索框：按国名子串过滤（大小写不敏感），输入即筛。</summary>
        private void BuildDipSearch(RectTransform parent)
        {
            try
            {
                var go = new GameObject("DipSearch", typeof(RectTransform), typeof(Image), typeof(InputField));
                go.transform.SetParent(parent, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0.62f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(0f, Fs(DipSearchH));
                rt.anchoredPosition = Vector2.zero;
                var img = go.GetComponent<Image>();
                img.color = new Color32(9, 24, 30, 235);

                var txt = DipInputText(go.transform, UIStyles.TextPrimary, Fs(12f));
                var ph = DipInputText(go.transform, Muted, Fs(12f));
                ph.text = UIHelpers.L("cabinet_dip_search_hint");

                var input = go.GetComponent<InputField>();
                input.targetGraphic = img;
                input.textComponent = txt;
                input.placeholder = ph;
                input.lineType = InputField.LineType.SingleLine;
                input.characterLimit = 24;
                // 先写值再挂监听：程序性赋值不能触发一次过滤（否则每次重建都会重建列表）
                input.text = _dipSearch ?? "";
                input.onValueChanged.AddListener(s =>
                {
                    try
                    {
                        _dipSearch = s ?? "";
                        RebuildDipList();
                    }
                    catch (System.Exception) { }
                });
            }
            catch (System.Exception) { }
        }

        /// <summary>输入框内部文本（content 与 placeholder 共用）。</summary>
        private Text DipInputText(Transform parent, Color color, float size)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.supportRichText = false;
            t.color = color;
            t.fontSize = Mathf.RoundToInt(size);
            t.alignment = TextAnchor.MiddleLeft;
            t.raycastTarget = false;
            try { t.font = _gameFont; } catch (System.Exception) { }
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(6f, 1f);
            rt.offsetMax = new Vector2(-6f, -1f);
            return t;
        }

        /// <summary>左侧滚动列表视口（ScrollRect + RectMask2D），返回内容容器。</summary>
        private RectTransform BuildDipListView(RectTransform parent)
        {
            var viewGo = new GameObject("DipList", typeof(RectTransform), typeof(Image),
                typeof(ScrollRect), typeof(RectMask2D));
            var viewRt = viewGo.GetComponent<RectTransform>();
            viewRt.SetParent(parent, false);
            viewRt.anchorMin = Vector2.zero;
            viewRt.anchorMax = new Vector2(0.62f, 1f);
            viewRt.offsetMin = new Vector2(0f, 0f);
            viewRt.offsetMax = new Vector2(0f, -(Fs(DipSearchH) + 4f));
            // 这张图只当「滚轮命中区」：α=1/255（肉眼不可见，但 raycastTarget 有效；α=0 会连遮罩一起废掉）
            var vimg = viewGo.GetComponent<Image>();
            vimg.color = new Color(0f, 0f, 0f, 1f / 255f);
            vimg.raycastTarget = true;

            var contentGo = new GameObject("Content", typeof(RectTransform),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.SetParent(viewRt, false);
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.sizeDelta = Vector2.zero;
            contentRt.anchoredPosition = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(2, 2, 2, 2);
            vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            var sr = viewGo.GetComponent<ScrollRect>();
            sr.content = contentRt;
            sr.viewport = viewRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 20f;
            return contentRt;
        }

        /// <summary>右侧操作区容器（右 37%，内部绝对定位）。</summary>
        private RectTransform BuildDipActionView(RectTransform parent)
        {
            var go = new GameObject("DipActions", typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.63f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(0f, 0f);
            rt.offsetMax = new Vector2(0f, -(Fs(DipSearchH) + 4f));
            return rt;
        }

        /// <summary>重建列表（过滤/选中变化时调用；不动搜索框，所以不会丢输入焦点）。</summary>
        private void RebuildDipList()
        {
            if (_dipListContent == null) return;
            for (int i = _dipListContent.childCount - 1; i >= 0; i--)
            {
                var ch = _dipListContent.GetChild(i);
                if (ch == null) continue;
                PerfCounters.AddUiDestroyed(1);
                Destroy(ch.gameObject);
            }

            long mineId = 0L;
            try { mineId = NationEngine.NationKingdomId; } catch (System.Exception) { }

            var list = new List<Kingdom>();
            try
            {
                if (World.world == null || World.world.kingdoms == null)
                {
                    DipInfoRow(UIHelpers.L("picker_empty"));
                    return;
                }
                string q = (_dipSearch ?? "").Trim();
                foreach (Kingdom k in World.world.kingdoms)
                {
                    if (k == null || k.data == null) continue;
                    long kid;
                    try { kid = k.data.id; } catch (System.Exception) { continue; }
                    if (kid == mineId) continue;      // 排除当前国
                    if (DipIsGone(k)) continue;       // 排除已灭亡国
                    string nm = DipName(k);
                    if (q.Length > 0 && nm.IndexOf(q, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    list.Add(k);
                }
            }
            catch (System.Exception)
            {
                DipInfoRow(UIHelpers.L("picker_empty"));
                return;
            }

            list.Sort((a, b) => string.Compare(DipName(a), DipName(b), System.StringComparison.CurrentCultureIgnoreCase));

            if (list.Count == 0)
            {
                DipInfoRow(UIHelpers.L("cabinet_dip_empty"));
                return;
            }

            DipInfoRow(UIHelpers.Lf("cabinet_dip_list_count", list.Count));
            int max = Mathf.Min(list.Count, DipListMax);
            for (int i = 0; i < max; i++) DipListRow(list[i]);
        }

        /// <summary>列表里的一行：国名 + 城市数 + 当前关系（整行可点）。</summary>
        private void DipListRow(Kingdom k)
        {
            long kid;
            try { kid = k.data.id; } catch (System.Exception) { return; }

            string rel;
            Color relColor;
            DipRelation(k, out rel, out relColor);
            int cities = -1;
            try { cities = k.countCities(); } catch (System.Exception) { }
            string citiesTxt = cities >= 0 ? cities.ToString() : "—";
            bool sel = kid == _dipTargetId;

            var btn = UIHelpers.CreateButton(UIHelpers.Lf("cabinet_dip_row", DipName(k), citiesTxt, rel),
                _dipListContent, -1f, Fs(DipRowH), _gameFont, sel ? BtnGood : BtnColor, Fs(11f));
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = Fs(DipRowH);
            le.minHeight = Fs(DipRowH);
            le.flexibleWidth = 1f;
            var lab = btn.GetComponentInChildren<Text>();
            if (lab != null)
            {
                lab.alignment = TextAnchor.MiddleLeft;
                lab.horizontalOverflow = HorizontalWrapMode.Overflow;
                lab.verticalOverflow = VerticalWrapMode.Truncate;
                lab.color = sel ? UIStyles.Gold : relColor;
                lab.raycastTarget = false;
                var lrt = lab.GetComponent<RectTransform>();
                lrt.offsetMin = new Vector2(8f, 0f);
                lrt.offsetMax = new Vector2(-8f, 0f);
            }
            btn.onClick.AddListener(() =>
            {
                try
                {
                    _dipTargetId = kid;
                    _dipWarArmedId = 0L;      // 换目标 ⇒ 撤销上一次的宣战确认
                    RebuildDipList();         // 重画高亮
                    RebuildDipActions();      // 右栏换成这个国家
                }
                catch (System.Exception) { }
            });
        }

        /// <summary>列表里的一行纯文本（计数/空态提示）。</summary>
        private void DipInfoRow(string text)
        {
            if (_dipListContent == null) return;
            var go = UIHelpers.CreateText(text, _dipListContent, Fs(10f), Muted, _gameFont, Fs(16f));
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = Fs(16f);
            le.minHeight = Fs(16f);
            le.flexibleWidth = 1f;
        }

        /// <summary>关系：读得到给「敌对/中立/同盟」，读不到显示「—」（绝不猜）。</summary>
        private void DipRelation(Kingdom k, out string text, out Color color)
        {
            text = UIHelpers.L("cabinet_dip_relation_unknown");
            color = Muted;
            try
            {
                var mine = GameHelpers.FindKingdom(NationEngine.NationKingdomId);
                if (mine == null || mine.data == null || k == null || k.data == null) return;
                if (NationDiplomacy.IsAtWarWith(k))
                {
                    text = UIHelpers.L("cabinet_dip_relation_war");
                    color = UIStyles.Warning;
                    return;
                }
                bool ally;
                try { ally = mine.hasAlliance() && k.hasAlliance() && mine.getAlliance() == k.getAlliance(); }
                catch (System.Exception) { return; }   // 联盟读不到 ⇒ 保持「—」
                if (ally)
                {
                    text = UIHelpers.L("cabinet_dip_relation_ally");
                    color = UIStyles.Positive;
                    return;
                }
                text = UIHelpers.L("cabinet_dip_relation_neutral");
                color = Muted;
            }
            catch (System.Exception) { }
        }

        /// <summary>重建右侧操作区（选中/确认态/语言变化时调用）。</summary>
        private void RebuildDipActions()
        {
            if (_dipActionView == null) return;
            for (int i = _dipActionView.childCount - 1; i >= 0; i--)
            {
                var ch = _dipActionView.GetChild(i);
                if (ch == null) continue;
                PerfCounters.AddUiDestroyed(1);
                Destroy(ch.gameObject);
            }

            Kingdom target = null;
            try { if (_dipTargetId != 0L) target = GameHelpers.FindKingdom(_dipTargetId); } catch (System.Exception) { }
            if (target == null || target.data == null)
            {
                _dipTargetId = 0L;
                DipActionLine(0f, UIHelpers.L("cabinet_dip_select_hint"), Muted, 11f, 34f);
                return;
            }

            float y = 0f;
            DipActionLine(y, DipName(target), UIStyles.Gold, 13f, 20f); y += 22f;
            string relText;
            Color relColor;
            DipRelation(target, out relText, out relColor);
            int cities = -1;
            try { cities = target.countCities(); } catch (System.Exception) { }
            DipActionLine(y, relText + " · " + (cities >= 0 ? cities.ToString() : "—"), relColor, 11f, 16f);
            y += 18f;
            bool atWar = false;
            try { atWar = NationDiplomacy.IsAtWarWith(target); } catch (System.Exception) { }
            if (atWar) DipActionLine(y, UIHelpers.L("cabinet_dip_stat_war"), UIStyles.Warning, 10f, 16f);
            else DipActionLine(y, UIHelpers.L("cabinet_dip_stat_peace"), UIStyles.Positive, 10f, 16f);
            y += 24f;

            DipActionButton(ref y, UIHelpers.L("cabinet_dip_war"), DipKind.War, target);
            DipActionButton(ref y, UIHelpers.L("cabinet_dip_peace"), DipKind.Peace, target);
            DipActionButton(ref y, UIHelpers.L("cabinet_dip_alliance"), DipKind.Alliance, target);
            DipActionButton(ref y, UIHelpers.L("cabinet_dip_gift"), DipKind.Gift, target);
        }

        /// <summary>右栏一行文本（自上而下绝对定位，y 为已累计高度）。</summary>
        private void DipActionLine(float y, string text, Color color, float size, float height)
        {
            if (_dipActionView == null) return;
            var go = UIHelpers.CreateText(text, _dipActionView, Fs(size), color, _gameFont, Fs(height));
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(0f, Fs(height));
            rt.anchoredPosition = new Vector2(0f, -Fs(y));
        }

        /// <summary>一个外交动作按钮：不可用时禁用并把原因写在按钮下方（不假装可点）。</summary>
        private void DipActionButton(ref float y, string label, DipKind kind, Kingdom target)
        {
            if (_dipActionView == null) return;
            string reason;
            bool ok = DipActionEnabled(kind, target, out reason);
            bool armed = kind == DipKind.War && _dipWarArmedId != 0L && _dipWarArmedId == _dipTargetId;
            string shown = (ok && armed) ? UIHelpers.L("cabinet_dip_confirm_war") : label;
            Color bg = BtnColor;
            if (ok)
            {
                if (kind == DipKind.War) bg = armed ? new Color(0.62f, 0.26f, 0.24f, 0.95f) : BtnBad;
                else if (kind == DipKind.Alliance || kind == DipKind.Gift) bg = BtnGood;
            }

            var btn = UIHelpers.CreateButton(shown, _dipActionView, -1f, Fs(DipActionBtnH), _gameFont, bg, Fs(11f));
            var rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(0f, Fs(DipActionBtnH));
            rt.anchoredPosition = new Vector2(0f, -Fs(y));
            btn.interactable = ok;
            y += DipActionBtnH + 4f;

            if (!ok && !string.IsNullOrEmpty(reason))
            {
                DipActionLine(y, reason, Muted, 9f, 14f);
                y += 16f;
            }
            btn.onClick.AddListener(() => { try { OnDipAction(kind, target); } catch (System.Exception) { } });
        }

        /// <summary>动作可用性：不可用时给出**已本地化**的原因（调不到就禁用，不假装成功）。</summary>
        private bool DipActionEnabled(DipKind kind, Kingdom target, out string reason)
        {
            reason = null;
            if (target == null || target.data == null) { reason = UIHelpers.L("cabinet_dip_disabled_no_target"); return false; }
            if (Core.Compat.ModFlags.Diplomacy) { reason = UIHelpers.L("cabinet_dip_disabled_taken_over"); return false; }
            // 兼容模式下原版外交调用已让位（NationDiplomacy 内部会直接失败）——先禁用并说清原因。
            // 【2026-12-07 门禁】本文件不在 CompatMode.Active 读取白名单，改用 ModFlags 逐家判定。
            if (Core.Compat.ModFlags.Empirecraft || Core.Compat.ModFlags.ModernWar)
            {
                reason = UIHelpers.L("cabinet_dip_disabled_compat");
                return false;
            }
            bool claimed = false;
            try { claimed = NationEngine.NationKingdomId != 0L; } catch (System.Exception) { }
            if (!claimed) { reason = UIHelpers.L("cabinet_dip_disabled_no_nation"); return false; }
            if (AnnualPipeline.IsSettling) { reason = UIHelpers.L("cabinet_dip_disabled_settling"); return false; }

            bool atWar = false;
            try { atWar = NationDiplomacy.IsAtWarWith(target); } catch (System.Exception) { }
            if (kind == DipKind.War && atWar) { reason = UIHelpers.L("cabinet_dip_disabled_at_war"); return false; }
            if (kind == DipKind.Peace && !atWar) { reason = UIHelpers.L("cabinet_dip_disabled_not_war"); return false; }
            return true;
        }

        /// <summary>执行外交动作：宣战需二次确认；其余一步到位。走 NationCommand 命令门。</summary>
        private void OnDipAction(DipKind kind, Kingdom target)
        {
            if (target == null || target.data == null) return;
            // 宣战：第一次点击只把按钮变成「再点确认」，第二次才真的开战
            if (kind == DipKind.War && _dipWarArmedId != _dipTargetId)
            {
                _dipWarArmedId = _dipTargetId;
                RebuildDipActions();
                RuntimeLog.Log("[内阁·外交] 宣战待确认：" + DipName(target));
                return;
            }
            _dipWarArmedId = 0L;

            NationAction act = kind == DipKind.War ? NationAction.DipDeclareWar
                : kind == DipKind.Peace ? NationAction.DipSueForPeace
                : kind == DipKind.Alliance ? NationAction.DipFormAlliance
                : NationAction.DipGiveGift;
            bool ok = false;
            try
            {
                var r = NationCommand.Try(act, new NationCommandArgs { Target = target });
                ok = r.Ok;
            }
            catch (System.Exception e) { RuntimeLog.Log("[内阁·外交] 动作异常：" + e.Message); }
            RuntimeLog.Log("[内阁·外交] " + act + " → " + DipName(target) + " ok=" + ok);
            // 成败都整页刷新：成功要更新关系/城市数，失败要让顶部回执把拦截原因显示出来
            RefreshNow();
        }

        private static string DipName(Kingdom k)
        {
            try
            {
                string n = GameHelpers.SafeKingdomName(k);
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch (System.Exception) { }
            try { if (k != null && k.data != null && !string.IsNullOrEmpty(k.data.name)) return k.data.name; }
            catch (System.Exception) { }
            return "?";
        }

        /// <summary>已灭亡（isRekt / 无城）的国家不列出；读不到也当不可交互。</summary>
        private static bool DipIsGone(Kingdom k)
        {
            try
            {
                if (k.isRekt()) return true;
                if (!k.hasCities()) return true;
            }
            catch (System.Exception) { return true; }
            return false;
        }

        /// <summary>待决事件行（S3-2）：显示挂起数与最早一件的剩余年，点击打开抉择小窗。</summary>
        private void BuildPendingEventsRow()
        {
            var first = DecisionEvents.FirstPending;
            int left = first != null ? System.Math.Max(0, first.Def.timeoutYears - first.ElapsedYears) : 0;
            var row = NewRow(2, 28f);
            var txt = UIHelpers.CreateText(
                UIHelpers.Lf("cabinet_pending_row", DecisionEvents.PendingCount, left),
                row.transform, Fs(12f), UIStyles.Warning, _gameFont, Fs(24f));
            var le = txt.GetComponent<LayoutElement>();
            if (le == null) le = txt.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            AddRowButton(row, UIHelpers.L("cabinet_pending_open"), BtnGood, () =>
            {
                UI.EventChoiceWindow.Instance?.ShowPending();
            }, 90f);
        }

        private void BuildPolicyRow(NationEngine.PolicyKind kind, int year)
        {
            int tier = NationEngine.GetPolicyTier(kind);
            string name = NationEngine.PolicyName(kind);
            string costText = UIHelpers.Lf("cabinet_policy_cost",
                NationEngine.FormatGold((long)NationEngine.PolicyAnnualCost(kind, 0)),
                NationEngine.FormatGold((long)NationEngine.PolicyAnnualCost(kind, 1)),
                NationEngine.FormatGold((long)NationEngine.PolicyAnnualCost(kind, 2)));

            // 一行：名称+档位状态 + 费用（右侧弱色）——不再用两行大按钮
            var row = NewRow(2, 28f);
            var nameTxt = UIHelpers.CreateText(
                tier >= 0 ? UIHelpers.Lf("cabinet_policy_active", name, tier + 1) : name,
                row.transform, Fs(12f), tier >= 0 ? UIStyles.Positive : UIStyles.TextPrimary, _gameFont, Fs(24f));
            var nameLe = nameTxt.GetComponent<LayoutElement>();
            if (nameLe == null) nameLe = nameTxt.AddComponent<LayoutElement>();
            nameLe.flexibleWidth = 1f;
            var costTxt = UIHelpers.CreateText(costText, row.transform, Fs(11f), Muted, _gameFont, Fs(20f));
            var costLe = costTxt.GetComponent<LayoutElement>();
            if (costLe == null) costLe = costTxt.AddComponent<LayoutElement>();
            costLe.flexibleWidth = 1f;

            // 按钮行：小号按钮横排（启用→升档→取消），不再拉满整行
            var btnRow = NewRow(3, 28f);
            if (tier < 0)
            {
                AddRowButton(btnRow, UIHelpers.L("cabinet_enable"), BtnGood, () =>
                {
                    // 【0-E】政策启用走命令门（槽位/金库/结算期/未认领都会给原因，旧实现=点了没反应）
                    var _r = NationCommand.Try(NationAction.PolicyEnable,
                        new NationCommandArgs { PolicyKind = kind, Tier = 0 });
                    if (_r.Ok) RefreshNow();
                }, 90f);
                AddRowSpacer(btnRow);
            }
            else if (tier < NationEngine.TierCount - 1)
            {
                AddRowButton(btnRow, UIHelpers.L("cabinet_upgrade"), BtnGood, () =>
                {
                    var _r = NationCommand.Try(NationAction.PolicyEnable,
                        new NationCommandArgs { PolicyKind = kind, Tier = tier + 1 });
                    if (_r.Ok) RefreshNow();
                }, 90f);
                AddRowSpacer(btnRow);
            }
            AddRowButton(btnRow, UIHelpers.L("cabinet_disable"), BtnBad,
                () =>
                {
                    var _r = NationCommand.Try(NationAction.PolicyDisable,
                        new NationCommandArgs { PolicyKind = kind });
                    if (_r.Ok) RefreshNow();
                }, 90f);
            if (btnRow.transform.childCount == 1) AddRowSpacer(btnRow);
        }

        private void BuildDecreeRow(string nameKey, string costText, bool cooling, System.Action action)
        {
            string name = UIHelpers.L(nameKey);
            var row = NewRow(2, 28f);
            var nameTxt = UIHelpers.CreateText(
                cooling ? UIHelpers.Lf("cabinet_decree_cooling", name) : name,
                row.transform, Fs(13f), cooling ? Muted : UIStyles.TextPrimary, _gameFont, Fs(24f));
            var nameLe2 = nameTxt.GetComponent<LayoutElement>();
            if (nameLe2 == null) nameLe2 = nameTxt.AddComponent<LayoutElement>();
            nameLe2.flexibleWidth = 1f;
            var costTxt = UIHelpers.CreateText(costText, row.transform, Fs(11f), Muted, _gameFont, Fs(20f));
            var costLe2 = costTxt.GetComponent<LayoutElement>();
            if (costLe2 == null) costLe2 = costTxt.AddComponent<LayoutElement>();
            costLe2.flexibleWidth = 1f;
            AddRowButton(row, UIHelpers.L("cabinet_execute"), cooling ? BtnColor : BtnGood, () => action(), 100f);
        }

        private void BuildBuildingRows()
        {
            AddLine(UIHelpers.L("cabinet_build_title"), UIStyles.TextPrimary, 12f);
            var kingdom = GameHelpers.FindKingdom(NationEngine.NationKingdomId);
            if (kingdom == null) return;
            var cities = new List<City>();
            try
            {
                var cs = kingdom.getCities();
                if (cs != null) foreach (City c in cs) if (c != null) cities.Add(c);
            }
            catch (System.Exception) { }
            if (cities.Count == 0)
            {
                AddLine(UIHelpers.L("cabinet_no_cities"), Muted, 11f);
                return;
            }
            int shown = 0;
            foreach (var city in cities)
            {
                if (shown >= 12) break;
                long cityId;
                try { cityId = city.id; } catch (System.Exception) { continue; }
                string cname = GameHelpers.SafeCityName(city);
                bool has = NationEngine.IsMarketCity(cityId) || NationEngine.IsGranaryCity(cityId);
                string status = NationEngine.IsMarketCity(cityId) ? UIHelpers.L("nation_build_market")
                    : NationEngine.IsGranaryCity(cityId) ? UIHelpers.L("nation_build_granary") : null;
                AddLine(status != null ? UIHelpers.Lf("cabinet_city_built", cname, status) : cname,
                    status != null ? UIStyles.Positive : UIStyles.TextPrimary, 11f);
                if (!has)
                {
                    var row = NewRow(2);
                    AddRowButton(row, UIHelpers.L("nation_build_market"), BtnGood, () =>
                    {
                        // 【0-E】建造走命令门：已有建筑 / 本版无该资产 / 结算期 / 金库不足都给原因
                        var _r = NationCommand.Try(NationAction.BuildMarket, new NationCommandArgs { City = city });
                        if (_r.Ok) RefreshNow();
                    });
                    AddRowButton(row, UIHelpers.L("nation_build_granary"), BtnGood, () =>
                    {
                        var _r = NationCommand.Try(NationAction.BuildGranary, new NationCommandArgs { City = city });
                        if (_r.Ok) RefreshNow();
                    });
                }
                shown++;
            }
            if (cities.Count > shown) AddLine(UIHelpers.L("cabinet_more_cities"), Muted, 11f);
        }
    }
}

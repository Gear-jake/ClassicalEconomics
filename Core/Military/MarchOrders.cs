using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【2026-12-07 · 王国面板「军事」页】行军指挥。
    ///
    /// 一句话：选中一个军团 → 点「下令行军」→ 在地图上点一格 → 该军团所有单位向目标格行军；
    /// 到达后自动清除，目标格在地图上有可见标记，面板上有「取消行军」。
    ///
    /// 三条纪律（本项目踩过的坑，别改）：
    ///   1. **不许高频 goTo**：每次 goTo 都会重置寻路，单位表现成原地打转。这里的滞回判据是
    ///      「目标变了」或「单位已静止（<c>is_moving == false</c>）且仍离目标很远」，并且**单个单位**
    ///      两次下令之间至少隔 <see cref="ReissueCooldown"/> 秒；
    ///   2. **不拦 b6_updateAI / b6_0_updateDecision**：一个 Harmony 补丁都不装，本类只在
    ///      <see cref="Tick"/> 里对静止单位补一条命令，单位自己的更新链完全不动；
    ///   3. 用原版 <c>Actor.goTo</c>（原版 A* 自己算路），不自己写寻路、不改 current_tile。
    ///
    /// 状态只在内存里（行军是一时的；读档后不恢复，避免"读档后单位突然集体开拔"的惊吓）。
    /// 标记画法照 UI/CaravanRouteOverlay：自己一层 Canvas（order 6），屏幕空间，
    /// 尺寸按「一格占多少屏幕像素」换算，缩放地图时跟着变。
    /// </summary>
    internal static class MarchOrders
    {
        /// <summary>抵达判定半径（格）。</summary>
        private const float ArriveRadius = 1.6f;

        /// <summary>单个单位的重发最短间隔（秒，真实时间）。滞回的第二道闸。</summary>
        private const float ReissueCooldown = 2.0f;

        private sealed class Order
        {
            internal int TargetX;
            internal int TargetY;
            internal int IssuedYear;
            internal float CreatedAt;
        }

        private static readonly Dictionary<long, Order> _orders = new Dictionary<long, Order>(16);
        private static readonly Dictionary<long, float> _unitIssued = new Dictionary<long, float>(256);
        private static readonly List<long> _staleArmies = new List<long>(16);
        private static readonly List<long> _staleUnits = new List<long>(256);

        private static Overlay _overlay;
        private static Picker _picker;
        private static long _pickArmyId;

        // ===== 对外查询 =====

        /// <summary>该军团是否有行军令。</summary>
        internal static bool HasOrder(Army army)
        {
            long id = ArmyId(army);
            return id != 0L && _orders.ContainsKey(id);
        }

        /// <summary>取该军团的目标格（无返回 false）。</summary>
        internal static bool TryGetTarget(Army army, out int x, out int y)
        {
            x = 0; y = 0;
            long id = ArmyId(army);
            Order o;
            if (id == 0L || !_orders.TryGetValue(id, out o)) return false;
            x = o.TargetX; y = o.TargetY;
            return true;
        }

        /// <summary>是否正在等玩家点地图选目标格。</summary>
        internal static bool IsPicking { get { return _pickArmyId != 0L; } }

        // ===== 对外动作 =====

        /// <summary>进入选点模式（下一次左键点地图 = 目标格；右键/Esc = 取消）。</summary>
        internal static void BeginPick(Army army)
        {
            long id = ArmyId(army);
            if (id == 0L) return;
            _pickArmyId = id;
            EnsurePicker();
            EnsureOverlay();
            ArmyMobilization.EnsureTicker();
            try { GameHelpers.NotifyLocalized("toast_mil_pick_hint"); } catch (Exception) { }
        }

        /// <summary>退出选点模式（不释放已有的行军令）。</summary>
        internal static void EndPick()
        {
            _pickArmyId = 0L;
            if (_picker != null)
            {
                try { UnityEngine.Object.Destroy(_picker.gameObject); } catch (Exception) { }
                _picker = null;
            }
        }

        /// <summary>给该军团下命令（目标格）。返回是否成功入队。</summary>
        internal static bool SetTarget(Army army, WorldTile tile)
        {
            if (army == null || tile == null) return false;
            long id = ArmyId(army);
            if (id == 0L) return false;
            try
            {
                var order = new Order();
                order.TargetX = tile.x;
                order.TargetY = tile.y;
                order.IssuedYear = YearNow();
                order.CreatedAt = Time.unscaledTime;
                _orders[id] = order;

                // 目标变化 ⇒ 立刻全量重发一次（这是"目标变了才重发"的那一半）
                IssueAll(army, tile, true);

                EnsureOverlay();
                ArmyMobilization.EnsureTicker();
                try
                {
                    GameHelpers.NotifyLocalized("toast_mil_march", GameHelpers.SafeKingdomName(army.getKingdom()),
                        ArmyRegistry.LabelOf(army));
                }
                catch (Exception) { }
                // 面板若开着，让「目标格」那一行立刻变成新坐标（面板没开时是空操作）
                try { EconomyMod.UI.KingdomPanelWindow.OnMilitaryOrderChanged(); } catch (Exception) { }
                return true;
            }
            catch (Exception e)
            {
                try { RuntimeLog.Error("[军事] 下令行军失败：" + e.Message); } catch (Exception) { }
                return false;
            }
        }

        /// <summary>取消该军团的行军令（不动单位，只丢目标；单位会自己站住）。</summary>
        internal static void Cancel(Army army)
        {
            long id = ArmyId(army);
            if (id == 0L) return;
            _orders.Remove(id);
            PruneUnitCache();
        }

        /// <summary>清掉全部行军令（换国 / 关面板 / 世界卸载）。</summary>
        internal static void CancelAll()
        {
            _orders.Clear();
            _unitIssued.Clear();
            EndPick();
        }

        // ===== 心跳：滞回重发 + 抵达清除 =====

        /// <summary>0.5s 一次：只对"已静止且仍离目标很远"的单位补命令；全员抵达则清除目标。</summary>
        internal static void Tick()
        {
            if (_orders.Count == 0) return;
            try
            {
                bool paused = false;
                try { paused = Config.paused; } catch (Exception) { paused = false; }
                if (paused) return;

                float now = Time.unscaledTime;
                _staleArmies.Clear();

                foreach (var kv in _orders)
                {
                    var order = kv.Value;
                    var army = ResolveArmy(kv.Key);
                    if (army == null)
                    {
                        _staleArmies.Add(kv.Key);
                        continue;
                    }
                    var tile = TileAt(order.TargetX, order.TargetY);
                    if (tile == null)
                    {
                        _staleArmies.Add(kv.Key);
                        continue;
                    }

                    int far = 0;
                    int alive = 0;
                    var units = army.units;
                    if (units != null)
                    {
                        for (int i = 0; i < units.Count; i++)
                        {
                            var a = units[i];
                            if (a == null) continue;
                            bool ok = false;
                            try { ok = a.isAlive(); } catch (Exception) { ok = false; }
                            if (!ok) continue;
                            alive++;

                            WorldTile here = null;
                            try { here = a.current_tile; } catch (Exception) { here = null; }
                            if (here != null && Dist(here, tile) <= ArriveRadius) continue;

                            far++;
                            bool moving = false;
                            try { moving = a.is_moving; } catch (Exception) { moving = false; }
                            if (moving) continue;                 // 正在走 ⇒ 一律不重发
                            IssueOne(a, tile, now, false);        // 静止且没到 ⇒ 补一条（仍受 2s 冷却约束）
                        }
                    }

                    if (alive == 0 || far == 0)
                    {
                        // 到了（或全灭）：清除目标，标记同一帧消失
                        _staleArmies.Add(kv.Key);
                    }
                }

                for (int i = 0; i < _staleArmies.Count; i++) _orders.Remove(_staleArmies[i]);
                if (_staleArmies.Count > 0) PruneUnitCache();
            }
            catch (Exception) { }
        }

        // ===== 内部：下令 =====

        private static void IssueAll(Army army, WorldTile tile, bool force)
        {
            try
            {
                var units = army.units;
                if (units == null) return;
                float now = Time.unscaledTime;
                for (int i = 0; i < units.Count; i++)
                {
                    var a = units[i];
                    if (a == null) continue;
                    bool ok = false;
                    try { ok = a.isAlive(); } catch (Exception) { ok = false; }
                    if (!ok) continue;
                    IssueOne(a, tile, now, force);
                }
            }
            catch (Exception) { }
        }

        /// <summary>给一个单位下"走到该格"（受单单位冷却约束；force 时清掉冷却）。</summary>
        private static bool IssueOne(Actor a, WorldTile tile, float now, bool force)
        {
            if (a == null || tile == null) return false;
            long id;
            try { id = a.id; } catch (Exception) { return false; }
            if (!force && id != 0L)
            {
                float last;
                if (_unitIssued.TryGetValue(id, out last) && now - last < ReissueCooldown) return false;
            }
            try
            {
                a.goTo(tile, false, false, false, 0);
                if (id != 0L) _unitIssued[id] = now;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>清掉"已不在任何军团的行军令里"的单位冷却记录（防止字典随死亡单位无限长）。</summary>
        private static void PruneUnitCache()
        {
            if (_unitIssued.Count <= 512) return;
            _staleUnits.Clear();
            foreach (var kv in _unitIssued)
            {
                bool keep = false;
                foreach (var ok in _orders)
                {
                    var army = ResolveArmy(ok.Key);
                    if (army == null || army.units == null) continue;
                    var units = army.units;
                    for (int i = 0; i < units.Count; i++)
                    {
                        var a = units[i];
                        if (a == null) continue;
                        try { if (a.id == kv.Key) { keep = true; break; } } catch (Exception) { }
                    }
                    if (keep) break;
                }
                if (!keep) _staleUnits.Add(kv.Key);
            }
            for (int i = 0; i < _staleUnits.Count; i++) _unitIssued.Remove(_staleUnits[i]);
        }

        // ===== 内部：解析 =====

        private static long ArmyId(Army army)
        {
            try
            {
                if (army == null || army.data == null) return 0L;
                return army.data.id;
            }
            catch (Exception) { return 0L; }
        }

        private static Army ResolveArmy(long armyId)
        {
            if (armyId == 0L) return null;
            try
            {
                var world = World.world;
                if (world == null || world.armies == null) return null;
                var army = world.armies.get(armyId);
                if (army == null || army.isRekt()) return null;
                return army;
            }
            catch (Exception) { return null; }
        }

        private static WorldTile TileAt(int x, int y)
        {
            try
            {
                var map = MapBox.instance;
                if (map == null) return null;
                return map.GetTile(x, y);
            }
            catch (Exception) { return null; }
        }

        private static float Dist(WorldTile a, WorldTile b)
        {
            if (a == null || b == null) return 9999f;
            float dx = a.x - b.x;
            float dy = a.y - b.y;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static int YearNow()
        {
            try { return Date.getCurrentYear(); } catch (Exception) { return -1; }
        }

        // ===== 选点模式 =====

        private static void EnsurePicker()
        {
            if (_picker != null) return;
            try
            {
                var go = new GameObject("CeMarchPicker");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _picker = go.AddComponent<Picker>();
            }
            catch (Exception) { }
        }

        /// <summary>选点：左键点地图 = 目标格；右键 / Esc = 取消。</summary>
        private sealed class Picker : MonoBehaviour
        {
            private void Update()
            {
                try
                {
                    if (!IsPicking) { Destroy(gameObject); return; }
                    if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape)) { EndPick(); return; }
                    if (!Input.GetMouseButtonDown(0)) return;

                    // 点面板/其它 UI 上时不算选点（否则点「取消行军」会顺手下一道命令）
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    if (es != null && es.IsPointerOverGameObject()) return;

                    var cam = Camera.main;
                    var map = MapBox.instance;
                    if (cam == null || map == null) return;
                    Vector3 wp = cam.ScreenToWorldPoint(Input.mousePosition);
                    var tile = map.GetTile((int)wp.x, (int)wp.y);
                    if (tile == null) return;

                    long armyId = _pickArmyId;
                    EndPick();
                    if (armyId == 0L) return;
                    var army = ResolveArmy(armyId);
                    if (army == null) return;
                    SetTarget(army, tile);
                }
                catch (Exception) { }
            }
        }

        // ===== 目标格标记（照 CaravanRouteOverlay：自己一层 Canvas + 相机换算）=====

        private static void EnsureOverlay()
        {
            if (_overlay != null) return;
            try
            {
                var go = new GameObject("CeMarchOverlay");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _overlay = go.AddComponent<Overlay>();
                _overlay.Build();
            }
            catch (Exception) { _overlay = null; }
        }

        private sealed class Overlay : MonoBehaviour
        {
            private readonly Dictionary<long, GameObject> _markers = new Dictionary<long, GameObject>(16);
            private readonly List<long> _dead = new List<long>(16);
            private RectTransform _root;

            internal void Build()
            {
                try
                {
                    var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                    canvasGo.transform.SetParent(transform, false);
                    var canvas = canvasGo.GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder = 6;   // 地图之上、商队叠加层(5)之上、所有窗口之下
                    var scaler = canvasGo.GetComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                    scaler.scaleFactor = 1f;
                    _root = canvasGo.GetComponent<RectTransform>();
                    _root.anchorMin = Vector2.zero;
                    _root.anchorMax = Vector2.one;
                    _root.offsetMin = Vector2.zero;
                    _root.offsetMax = Vector2.zero;
                }
                catch (Exception) { }
            }

            private void LateUpdate()
            {
                try
                {
                    if (_root == null) return;
                    var cam = Camera.main;
                    if (cam == null) return;

                    // 一格占多少屏幕像素（同 CaravanRouteOverlay 的口径）
                    float ppu = 14f;
                    try
                    {
                        Vector3 o = cam.WorldToScreenPoint(Vector3.zero);
                        Vector3 u = cam.WorldToScreenPoint(new Vector3(1f, 0f, 0f));
                        float d = Mathf.Abs(u.x - o.x);
                        if (d > 0.01f) ppu = d;
                    }
                    catch (Exception) { }
                    float size = Mathf.Clamp(ppu * 2.2f, 14f, 72f);
                    float pulse = 0.72f + 0.28f * Mathf.PingPong(Time.unscaledTime * 1.6f, 1f);

                    SyncMarkers();

                    foreach (var kv in _orders)
                    {
                        var order = kv.Value;
                        var tile = TileAt(order.TargetX, order.TargetY);
                        if (tile == null) continue;
                        Vector3 sp = cam.WorldToScreenPoint(tile.posV3);
                        if (sp.z < 0f) continue;

                        GameObject mk;
                        if (!_markers.TryGetValue(kv.Key, out mk) || mk == null) continue;
                        var rt = mk.GetComponent<RectTransform>();
                        rt.anchorMin = rt.anchorMax = Vector2.zero;
                        rt.pivot = new Vector2(0.5f, 0.5f);
                        rt.anchoredPosition = new Vector2(sp.x, sp.y);
                        rt.sizeDelta = new Vector2(size, size);
                        var img = mk.GetComponent<Image>();
                        if (img != null) img.color = new Color(0.98f, 0.82f, 0.35f, 0.16f * pulse);
                        var core = mk.transform.childCount > 0 ? mk.transform.GetChild(0).GetComponent<RectTransform>() : null;
                        if (core != null)
                        {
                            float cs = size * 0.34f;
                            core.sizeDelta = new Vector2(cs, cs);
                            var ci = core.GetComponent<Image>();
                            if (ci != null) ci.color = new Color(1f, 0.62f, 0.22f, 0.85f * pulse);
                        }
                        mk.SetActive(true);
                    }
                }
                catch (Exception) { }
            }

            /// <summary>按当前行军令集合回收/新建标记（数量变化才动 UI）。</summary>
            private void SyncMarkers()
            {
                if (_orders.Count == 0)
                {
                    foreach (var kv in _markers) if (kv.Value != null) kv.Value.SetActive(false);
                    return;
                }
                foreach (var kv in _orders)
                {
                    if (_markers.ContainsKey(kv.Key)) continue;
                    var go = new GameObject("MarchMarker", typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(_root, false);
                    var img = go.GetComponent<Image>();
                    img.raycastTarget = false;
                    img.color = new Color(0.98f, 0.82f, 0.35f, 0.16f);

                    var coreGo = new GameObject("Core", typeof(RectTransform), typeof(Image));
                    coreGo.transform.SetParent(go.transform, false);
                    var crt = coreGo.GetComponent<RectTransform>();
                    crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
                    crt.pivot = new Vector2(0.5f, 0.5f);
                    crt.anchoredPosition = Vector2.zero;
                    var cimg = coreGo.GetComponent<Image>();
                    cimg.raycastTarget = false;
                    cimg.color = new Color(1f, 0.62f, 0.22f, 0.85f);
                    go.SetActive(false);
                    _markers[kv.Key] = go;
                }
                _dead.Clear();
                foreach (var kv in _markers)
                    if (!_orders.ContainsKey(kv.Key)) _dead.Add(kv.Key);
                for (int i = 0; i < _dead.Count; i++)
                {
                    GameObject go;
                    if (_markers.TryGetValue(_dead[i], out go) && go != null)
                    {
                        try { UnityEngine.Object.Destroy(go); } catch (Exception) { }
                    }
                    _markers.Remove(_dead[i]);
                }
            }
        }
    }
}

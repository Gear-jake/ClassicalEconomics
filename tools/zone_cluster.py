import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
start = s.find('        private static void CollectClusters(')
if start < 0:
    print('NO COLLECT'); raise SystemExit
i = s.index('{', start); d = 0
while i < len(s):
    if s[i] == '{': d += 1
    elif s[i] == '}':
        d -= 1
        if d == 0: break
    i += 1
new = '''        /// <summary>
        /// 【2026-11-20 修「同一个国家名字重复出现」】按**领土连通性**分簇，而不是按城市中心距离：
        /// 原来用 BFS(18 格) 判连通，但城市间距常大于 18 格 ⇒ 同一块国土被拆成很多簇 ⇒ 名字重复十几遍。
        /// 正确做法：两个城市只要「有一对相邻 zone」就算连通（真正的领土相连）。
        /// </summary>
        private static void CollectClusters(List<Item> items, string prefix, string text, Color color, List<City> cities)
        {
            if (cities == null || cities.Count == 0) return;
            int n = cities.Count;
            var pts = new Vector2[n];
            var valid = new bool[n];
            var zoneToCity = new Dictionary<int, int>(1024);
            for (int i = 0; i < n; i++)
            {
                var c = cities[i];
                var t = c != null ? c.getTile() : null;
                if (t == null) continue;
                pts[i] = new Vector2(t.posV3.x, t.posV3.y);
                valid[i] = true;
                if (c.zones == null) continue;
                for (int z = 0; z < c.zones.Count; z++)
                {
                    var zn = c.zones[z];
                    if (zn != null) zoneToCity[zn.id] = i;
                }
            }

            // 城市邻接表：靠 zone 相邻建立
            var adj = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                if (!valid[i]) continue;
                var set = new HashSet<int>();
                var c = cities[i];
                if (c.zones != null)
                    for (int z = 0; z < c.zones.Count; z++)
                    {
                        var zn = c.zones[z];
                        if (zn == null || zn.neighbours_all == null) continue;
                        for (int k = 0; k < zn.neighbours_all.Length; k++)
                        {
                            var nb = zn.neighbours_all[k];
                            if (nb == null) continue;
                            int other;
                            if (zoneToCity.TryGetValue(nb.id, out other) && other != i && valid[other]) set.Add(other);
                        }
                    }
                adj[i] = new List<int>(set);
            }

            var visited = new bool[n];
            int clusterIndex = 0;
            for (int i = 0; i < n; i++)
            {
                if (!valid[i] || visited[i]) continue;
                var item = new Item { Key = prefix + "#" + (clusterIndex++), Text = text, Color = color };
                var queue = new Queue<int>();
                queue.Enqueue(i); visited[i] = true;
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    item.Points.Add(pts[cur]);
                    var list = adj[cur];
                    if (list == null) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int nx = list[k];
                        if (visited[nx]) continue;
                        visited[nx] = true; queue.Enqueue(nx);
                    }
                }
                items.Add(item);
            }
        }'''
s = s[:start] + new + s[i+1:]
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
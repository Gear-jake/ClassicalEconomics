import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 采集：沿海岛屿分组 -> HOI4 的 BFS 连通簇（阈值 18 格）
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
new = '''        /// <summary>照 HOI4 的做法：把实体所有城市坐标做 BFS 连通聚类（阈值 18 格），
        /// 每一簇一张标签。比「按岛屿分组」更准：同一岛上被切断的飞地也会分开。</summary>
        private static void CollectClusters(List<Item> items, string prefix, string text, Color color, List<City> cities)
        {
            if (cities == null || cities.Count == 0)
            {
                Item single = new Item { Key = prefix + "#0", Text = text, Color = color };
                single.Points.Add(Vector2.zero);
                items.Add(single);
                return;
            }
            var pts = new List<Vector2>(cities.Count);
            for (int i = 0; i < cities.Count; i++)
            {
                var c = cities[i];
                var t = c != null ? c.getTile() : null;
                if (t != null) pts.Add(new Vector2(t.posV3.x, t.posV3.y));
            }
            if (pts.Count == 0) return;

            const float ConnectDistSq = 18f * 18f;
            var visited = new bool[pts.Count];
            int clusterIndex = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                if (visited[i]) continue;
                var item = new Item { Key = prefix + "#" + (clusterIndex++), Text = text, Color = color };
                var queue = new Queue<int>();
                queue.Enqueue(i); visited[i] = true;
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    item.Points.Add(pts[cur]);
                    for (int j = 0; j < pts.Count; j++)
                    {
                        if (visited[j]) continue;
                        if ((pts[cur] - pts[j]).sqrMagnitude <= ConnectDistSq) { visited[j] = true; queue.Enqueue(j); }
                    }
                }
                items.Add(item);
            }
        }'''
s = s[:start] + new + s[i+1:]

# 2) 轮询间隔 1.5s -> 0.35s（HOI4 是 0.35s）
s = s.replace('_nextPoll = Time.unscaledTime + 1.5f;', '_nextPoll = Time.unscaledTime + 0.35f;')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
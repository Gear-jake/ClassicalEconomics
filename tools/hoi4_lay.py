import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
start = s.find('        private static bool Lay(Label label')
if start < 0:
    start = s.rfind('        private static bool Lay(')
doc = s.rfind('        /// <summary>', 0, start)
if doc > 0 and start - doc < 400: start = doc
i = s.index('{', start); depth = 0
while i < len(s):
    if s[i] == '{': depth += 1
    elif s[i] == '}':
        depth -= 1
        if depth == 0: break
    i += 1
body = open(r'E:/code/new/工程/wb/ClassicalEconomics/tools/lay_hoi4.txt', encoding='utf-8').read()
s = s[:start] + body + s[i+1:]

# 点集改用「领土地格」而不是城市中心：这就是 HOI4 能贴着自己形状排字的关键
old = '''                    var t = c != null ? c.getTile() : null;
                    if (t == null) continue;
                    object island = null;'''
new = '''                    var t = c != null ? c.getTile() : null;
                    if (t == null) continue;
                    object island = null;'''
s = s.replace(old, new)
old2 = '''                    item.Points.Add(new Vector2(t.posV3.x, t.posV3.y));
                }'''
new2 = '''                    // 领土点集：采样该城所有 zone 的地格（上限 ~300 点/簇），得到真实形状
                    int added = 0;
                    try
                    {
                        if (c.zones != null)
                            for (int z = 0; z < c.zones.Count; z++)
                            {
                                var zn = c.zones[z];
                                if (zn == null || zn.tiles == null) continue;
                                foreach (var tt in zn.tiles)
                                {
                                    if (tt == null) continue;
                                    item.Points.Add(new Vector2(tt.posV3.x, tt.posV3.y));
                                    added++;
                                    if (added >= 24) break;
                                }
                                if (added >= 24) break;
                            }
                    }
                    catch (Exception) { }
                    if (added == 0) item.Points.Add(new Vector2(t.posV3.x, t.posV3.y));
                }'''
if old2 in s: s = s.replace(old2, new2)
else: print('POINTS ANCHOR NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
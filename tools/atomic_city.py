import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
# 1) 取消每帧预算，改回「一次把所有脏块画完」（避免半画状态/分裂感）
old = '''                    // 每帧最多画 96 块（≈6000 像素），全图 1024 块约 11 帧画完；改动 5 帧内可见。
                    _flushBuf.Clear();
                    foreach(int id in repaint) { _flushBuf.Add(id); if (_flushBuf.Count >= 96) break; }
                    int painted = 0;
                    for (int fi = 0; fi < _flushBuf.Count; fi++)
                    {
                        int id = _flushBuf[fi];
                        Paint(calculator.getZoneByID(id));
                        repaint.Remove(id);
                        painted++;
                    }'''
new = '''                    // 【用户要求】不做每帧预算：一次画完全部脏块，避免「画了一半」的分裂观感；
                    // 成本控制改由「谁进队列」决定（只在变化时入队 + 全量重画有节流）。
                    int painted = 0;
                    foreach(int id in repaint) { Paint(calculator.getZoneByID(id)); painted++; }'''
if old in s: s = s.replace(old, new)
else: print('FLUSH NOT FOUND')
s = s.replace('calculator.setDirty();', 'repaint.Clear();calculator.setDirty();')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# 2) 城市名字号不要被 perChar 压没
p2 = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
t = io.open(p2, encoding='utf-8').read()
old2 = '''            float perChar = size / Mathf.Max(1f, len);
            float sc = Mathf.Clamp(perChar * 0.9f, 0.35f, 6f) * scaleMul * (scaleMul >= 1f ? ScaleOf() : 1f);
            if (scaleMul < 1f) sc = Mathf.Clamp(perChar * 0.9f, 0.2f, 6f) * scaleMul * ScaleOf();'''
new2 = '''            float perChar = size / Mathf.Max(1f, len);
            float sc;
            if (scaleMul >= 1f)
            {
                // 国名/联盟名：字号由直径（领地跨度）决定
                sc = Mathf.Clamp(perChar * 0.9f, 0.35f, 6f) * scaleMul * ScaleOf();
            }
            else
            {
                // 城市名：城市点集只有 1~2 个点，span≈0 会把字号压到看不见 ⇒ 给固定基准字号再乘设置倍率
                sc = 1.8f * scaleMul * ScaleOf();
            }'''
if old2 in t: t = t.replace(old2, new2)
else: print('SCALE NOT FOUND')
io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)
print('PATCHED')
import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 去掉时间节流（改成按帧预算）
s = s.replace('            if(Time.unscaledTime<paintAt&&!whole)return false;\n            paintAt=Time.unscaledTime+.07f;',
              '            // 【2026-11-19 按帧预算】不再用时间节流：每帧最多画 N 块，全图自然分摊到若干帧内完成')

# 2) 自愈：5 秒 → 每 10 帧检查联盟签名
s = s.replace('            if (Time.unscaledTime >= _healAt) { _healAt = Time.unscaledTime + 5f; whole = true; }',
              '            // 每 10 帧做一次联盟签名比对（原版也是每帧走 redrawZones，我们靠脏标记+预算控制成本）')
s = s.replace('''            try
            {
                string sig = AllianceSignature();
                if (sig != _allianceSig) { _allianceSig = sig; whole = true; _nextWholeAt = 0f; }
            }
            catch (Exception) { }''', '''            if (Time.frameCount % 10 == 0)
            {
                try
                {
                    string sig = AllianceSignature();
                    if (sig != _allianceSig) { _allianceSig = sig; whole = true; }
                }
                catch (Exception) { }
            }''')

# 3) whole 立刻入队（不再按 1.5 秒节流）
old_whole = '''                if(whole)
                {
                    // 【2026-11-18 性能】全图重绘最多每 1.5 秒一次：clearCurrentDrawnZones 会频繁把 whole 置真，
                    // 每次全量重绘 6 万多格像素，是掉帧的主要来源。
                    // 【code-review 修】节流期不能把 whole 请求丢掉：直接跳过本轮绘制，whole 保持 true 下轮再画
                    if (Time.unscaledTime < _nextWholeAt) { painting = false; return false; }
                    else
                    {
                        _nextWholeAt = Time.unscaledTime + 1.5f;
                        foreach(var zone in calculator.zones) if(zone.visible) repaint.Add(zone.id);
                        whole=false;
                    }
                }'''
new_whole = '''                if(whole)
                {
                    // 【2026-11-19】全量重画只是「把可见 zone 全部塞进队列」，实际绘制按帧预算分摊，
                    // 所以不需要再按时间节流（节流会让变化延迟到 1.5 秒后才可见）。
                    foreach(var zone in calculator.zones) if(zone.visible) repaint.Add(zone.id);
                    whole=false;
                }'''
if old_whole in s:
    s = s.replace(old_whole, new_whole)
else:
    print('WHOLE BLOCK NOT FOUND')

# 4) 预算式一次刷（每帧最多 96 块）
old_flush = '''                if(repaint.Count>0)
                {
                    int painted = 0;
                    foreach(int id in repaint){ Paint(calculator.getZoneByID(id)); painted++; }'''
new_flush = '''                if(repaint.Count>0)
                {
                    // 每帧最多画 96 块（≈6000 像素），全图 1024 块约 11 帧画完；改动 5 帧内可见。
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
if old_flush in s:
    s = s.replace(old_flush, new_flush)
else:
    print('FLUSH BLOCK NOT FOUND')

# 5) 刷完是否清空 repaint：原代码在循环后 repaint.Clear()，会丢掉未画的 ⇒ 改成只清已画
s = s.replace('repaint.Clear();calculator.setDirty();', 'calculator.setDirty();')

# 6) 字段
if '_flushBuf' not in s:
    s = s.replace('        private static bool _diagSwitch;', '        private static bool _diagSwitch;\n        private static readonly List<int> _flushBuf = new List<int>(128);')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
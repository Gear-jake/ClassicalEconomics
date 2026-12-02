import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 城名分层：zoom > 26 时隐藏城名（HOI4 同款：国名远看、城名近看）
old_poll = 'else if (mode == "city") { SyncCities(); HidePrefix("K"); HidePrefix("A"); }'
new_poll = '''else if (mode == "city")
                {
                    // 【2026-11-20 修重叠】城名只在拉近时显示（zoom<=26）；远看只留国名，
                    // 这是 HOI4/帝盒 不靠避让也不重叠的根本手段。
                    float zm = 30f;
                    try { zm = MoveCamera.instance.main_camera.orthographicSize; } catch (Exception) { }
                    if (zm <= 26f) SyncCities(); else HidePrefix("C");
                    HidePrefix("K"); HidePrefix("A");
                }'''
if old_poll in s:
    s = s.replace(old_poll, new_poll)
    print('ZOOM LAYER OK')
else: print('POLL ANCHOR MISS')

# 2) 联盟色兜底：联盟没有颜色时取第一个成员国的颜色
old_col = '''        private static Color SafeColor(Alliance a)
        {
            try { var c = a.getColor(); return c != null ? c.getColorText() : Color.white; } catch (Exception) { return Color.white; }
        }'''
new_col = '''        private static Color SafeColor(Alliance a)
        {
            try
            {
                var c = a.getColor();
                if (c != null) return c.getColorText();
            }
            catch (Exception) { }
            // 【2026-11-20】联盟没有自己的颜色时，用第一个成员国的颜色（原来是灰白）
            try
            {
                var ks = a.kingdoms_list;
                if (ks != null)
                    for (int i = 0; i < ks.Count; i++)
                    {
                        var k = ks[i];
                        if (k != null && k.getColor() != null) return k.getColor().getColorText();
                    }
            }
            catch (Exception) { }
            return Color.white;
        }'''
if old_col in s:
    s = s.replace(old_col, new_col)
    print('ALLIANCE COLOR OK')
else: print('COLOR ANCHOR MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
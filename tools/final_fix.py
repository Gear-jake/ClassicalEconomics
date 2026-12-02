import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
if 'MinCityScale' not in s:
    s = s.replace('    internal static class Hoi4Labels\n    {',
                  '    internal static class Hoi4Labels\n    {\n        private const float MinCityScale = 1.15f;   // 【2026-11-20】城名字号下限：玩家要看得清')
    s = s.replace('float sSc = Mathf.Clamp(fitW / Mathf.Max(1f, item.Text.Length) * 1.15f, 0.25f, 6f) * scaleMul * ScaleOf();',
                  'float sSc = Mathf.Max(MinCityScale, Mathf.Clamp(fitW / Mathf.Max(1f, item.Text.Length) * 1.15f, 0.25f, 6f) * scaleMul * ScaleOf());')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('LABEL OK')

p2 = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
t = io.open(p2, encoding='utf-8').read()
t = t.replace('_forceWholeAt = Time.unscaledTime + 1.2f;', '_forceWholeAt = Time.unscaledTime + 0.5f;')
io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)
print('REPAINT OK')
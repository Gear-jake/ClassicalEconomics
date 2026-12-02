import io
root = r'E:/code/new/工程/wb/ClassicalEconomics/'

# 1) Hoi4Labels：放宽用户倍率与最终字号上限
p = root + 'Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('            return Mathf.Clamp(v, 0.5f, 3f);', '            return Mathf.Clamp(v, 0.5f, 8f);   // 【2026-11-19】用户会设到 5 倍，别钳在 3')
s = s.replace('                return Mathf.Clamp(v, 0.2f, 2f);', '                return Mathf.Clamp(v, 0.2f, 4f);')
s = s.replace('            float sc = Mathf.Clamp((slotPerChar * 0.72f) / 1.55f * userScaleMult, 0.10f, scaleMul < 1f ? 3f : 2.5f);',
              '            float sc = Mathf.Clamp((slotPerChar * 0.72f) / 1.55f * userScaleMult, 0.10f, scaleMul < 1f ? 10f : 12f);   // 上限放宽，倍率说了算')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# 2) 配置回调解析范围同步放宽
p2 = root + 'Services/ConfigCallbacks.cs'
t = io.open(p2, encoding='utf-8').read()
t = t.replace('u.Hoi4LabelScale = ParseFloat(v.TextVal, u.Hoi4LabelScale, 0.5f, 3.0f)', 'u.Hoi4LabelScale = ParseFloat(v.TextVal, u.Hoi4LabelScale, 0.5f, 8.0f)')
t = t.replace('u.Hoi4LabelCityScale = ParseFloat(v.TextVal, u.Hoi4LabelCityScale, 0.2f, 2.0f)', 'u.Hoi4LabelCityScale = ParseFloat(v.TextVal, u.Hoi4LabelCityScale, 0.2f, 4.0f)')
t = t.replace('UnrestConfig.Instance.Hoi4LabelScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelScale, 0.5f, 3.0f)', 'UnrestConfig.Instance.Hoi4LabelScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelScale, 0.5f, 8.0f)')
t = t.replace('UnrestConfig.Instance.Hoi4LabelCityScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelCityScale, 0.2f, 2.0f)', 'UnrestConfig.Instance.Hoi4LabelCityScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelCityScale, 0.2f, 4.0f)')
io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)

# 3) 文案范围同步（中英）
for loc, a, b in (('Locales/ch.json','0.5~8.0','0.2~4.0'), ('Locales/en.json','0.5-8.0','0.2-4.0')):
    pp = root + loc
    u = io.open(pp, encoding='utf-8').read()
    u = u.replace('0.5~3.0','0.5~8.0').replace('0.5-3.0','0.5-8.0').replace('0.2~2.0','0.2~4.0').replace('0.2-2.0','0.2-4.0')
    io.open(pp, 'w', encoding='utf-8', newline='\n').write(u)
print('PATCHED')
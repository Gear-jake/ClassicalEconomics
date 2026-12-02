import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()

# 每帧确保画布存在（Ensure(calc) 会提前 return，首次可能没建）
old = '            if(__instance.pixels==null||World.world?.map_stats==null)return true;'
new = '''            if(__instance.pixels==null||World.world?.map_stats==null)return true;
            // 【2026-11-19 修】画布必须每帧确认存在：Ensure(calc) 命中缓存会提前 return，
            // 否则 _canvas 长度为 0 ⇒ Set/Publish 全部 no-op ⇒ 画面停在上一次的旧像素（看起来像原版方块）。
            if (BorderCanvas.Enabled) BorderCanvas.Ensure(__instance.pixels.Length);'''
if old in s: s = s.replace(old, new, 1)
else: print('ANCHOR NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# Publish：长度不一致时按较小值复制，避免整段丢弃
p2 = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.Canvas.cs'
t = io.open(p2, encoding='utf-8').read()
t = t.replace('            if (!_ready || target == null || _pending.Count == 0) return 0;',
              '            if (!_ready || target == null || _pending.Count == 0) return 0;\n            if (_canvas.Length != target.Length) return 0;   // 尺寸不一致：等 Ensure 重建后再回写')
io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)
print('PATCHED')
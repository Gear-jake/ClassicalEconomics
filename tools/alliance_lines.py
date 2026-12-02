import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()

# 1) Paint：联盟层内部用 KingdomLine（更实），其它层仍用 Internal
old = 'if(outer)result=entry.Edge;else if(inner&&((tile.x+tile.y)&2)==0)result=entry.Internal;'
new = 'if(outer)result=entry.Edge;else if(inner)result=(layer!=null&&layer.map_mode==MetaType.Alliance)?entry.KingdomLine:( ((tile.x+tile.y)&2)==0?entry.Internal:result );'
if old in s: s = s.replace(old, new)
else: print('PAINT ANCHOR NOT FOUND')

# 2) PaletteAlliance：把联盟内国境线加粗加深
s = s.replace('entry.KingdomLine = Color32.Lerp(fill, edge, .28f); entry.KingdomLine.a = 130;   // 联盟内国家分割线：压轻',
              'entry.KingdomLine = Color32.Lerp(fill, edge, .48f); entry.KingdomLine.a = 205;   // 联盟内国家分割线：要能看见')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
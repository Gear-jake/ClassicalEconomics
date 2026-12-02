import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if 'CityLine' not in s:
    s = s.replace('            internal Color32 Inside,Edge,Internal,Rim;',
                  '            internal Color32 Inside,Edge,Internal,Rim;\n            internal Color32 CityLine;   // B4：联盟层「同国不同城」的细分割线')
    # 主分支写 CityLine
    s = s.replace('                    entry.Inside = fill; entry.Edge = edge; entry.Internal = internalEdge; entry.Rim = ri' ,
                  '                    entry.Inside = fill; entry.Edge = edge; entry.Internal = internalEdge; entry.Rim = ri')
    s = s.replace('entry.Internal = internalEdge;', 'entry.Internal = internalEdge;')
    # 在 Palettes 主分支的赋值行后补 CityLine（按同样风格找一个稳定锚点）
    s = s.replace('entry.Inside=fill;entry.Edge=edge;entry.Internal=internalEdge;entry.Rim=rim;',
                  'entry.Inside=fill;entry.Edge=edge;entry.Internal=internalEdge;entry.Rim=rim;entry.CityLine=CityLineOf(fill,edge);')
    s = s.replace('                    entry.Inside = fill;\n                    entry.Edge = edge;\n                    entry.Internal = internalEdge;\n                    entry.Rim = rim;',
                  '                    entry.Inside = fill;\n                    entry.Edge = edge;\n                    entry.Internal = internalEdge;\n                    entry.Rim = rim;\n                    entry.CityLine = CityLineOf(fill, edge);')
    # 兜底：PaletteAlliance / PaletteKingdomOnly 里也设
    s = s.replace('entry.KingdomLine.a = 205;   // 联盟内国家分割线：要能看见',
                  'entry.KingdomLine.a = 205;   // 联盟内国家分割线：要能看见\n                entry.CityLine = CityLineOf(fill, edge);')
    # 工具函数
    s = s.replace('        private static void Palettes()',
'''        /// <summary>B4：联盟层「同国不同城」的细线颜色。</summary>\n        private static Color32 CityLineOf(Color32 fill, Color32 edge)\n        {\n            var c = Color32.Lerp(fill, edge, .34f);\n            c.a = 185;\n            return c;\n        }\n\n        private static void Palettes()''')
    # Paint：rel==1 用 CityLine
    s = s.replace('                        else if (rel == 1) result = entry.Internal;',
                  '                        else if (rel == 1) result = entry.CityLine;')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
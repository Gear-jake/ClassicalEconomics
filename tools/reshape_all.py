import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if '_needReshapeAll' not in s:
    s = s.replace('        private static float _diagAt;', '        private static float _diagAt;\n        private static bool _needReshapeAll;')
    s = s.replace('layer=__instance._mode_asset;whole=true;paintAt=0;_nextWholeAt=0f;', 'layer=__instance._mode_asset;whole=true;paintAt=0;_nextWholeAt=0f;_needReshapeAll=true;')
    anchor = 'if(reshape.Count>0)'
    add = 'if (_needReshapeAll) { _needReshapeAll = false; try { foreach (var zz in calculator.zones) reshape.Add(zz.id); } catch (Exception) { } }\n            ' + anchor
    if anchor in s:
        s = s.replace(anchor, add, 1)
        print('RESHAPE-ALL OK')
    else:
        print('ANCHOR MISS')
else:
    print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
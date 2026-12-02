import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if '_bootLogged' not in s:
    s = s.replace('        private static bool _diagSwitch;',
                  '        private static bool _diagSwitch;\n        private static int _bootLogged;')
    # Draw 入口：记录 Handles 结果与 layer
    s = s.replace('            if(!Handles(__instance._mode_asset)){LogSkip(__instance._mode_asset);layer=null;return true;}',
                  '            if(!Handles(__instance._mode_asset)){ if(_bootLogged<3){_bootLogged++;Core.RuntimeLog.Log("边框·启动：Handles=false asset=" + (__instance._mode_asset!=null?__instance._mode_asset.id+\"/\"+__instance._mode_asset.map_mode:\"null\"));} LogSkip(__instance._mode_asset);layer=null;return true;}')
    # Ensure 之后：记录画布/缓存状态
    s = s.replace('            if(Time.unscaledTime>=scanAt){scanAt=Time.unscaledTime+.15f;Scan();',
                  '            if(_bootLogged<3){ _bootLogged++; Core.RuntimeLog.Log("边框·启动：Handles=true layer=" + (layer!=null?layer.map_mode.ToString():"null") + " zones=" + (calculator!=null&&calculator.zones!=null?calculator.zones.Count:0) + " reshape=" + reshape.Count + " repaint=" + repaint.Count + " canvas=" + (BorderCanvas.Enabled?"on":"off") + " ownerLen=" + owner.Length + " pixelsLen=" + (__instance.pixels!=null?__instance.pixels.Length:0)); }\n            if(Time.unscaledTime>=scanAt){scanAt=Time.unscaledTime+.15f;Scan();')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
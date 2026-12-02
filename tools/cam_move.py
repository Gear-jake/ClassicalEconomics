import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if '_lastCam' not in s:
    s = s.replace('        private static bool _needReshapeAll;', '        private static bool _needReshapeAll;\n        private static Vector3 _lastCam;')
    anchor = '            Ensure(__instance);'
    add = ('            Ensure(__instance);\n'
         + '            // CAM_MOVE 【2026-11-21】镜头移动后必须重画：否则新进视野的块保留旧像素，表现为「只渲染一半」\n'
         + '            try { Vector3 _cn = MoveCamera.instance.main_camera.transform.position; if ((_cn - _lastCam).sqrMagnitude > 0.25f) { _lastCam = _cn; whole = true; } } catch (Exception) { }')
    if anchor in s:
        s = s.replace(anchor, add, 1)
        print('CAM OK')
    else:
        print('ANCHOR MISS')
else:
    print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
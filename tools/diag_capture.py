import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if 'DIAG_CAPTURE' not in s:
    anchor = 'if (Core.PerfSwitches.On("capture")) { ApplyCaptureOverrides(); whole = true; }'
    add = anchor + '''
                // DIAG_CAPTURE：每 2 秒报一次战线状态，区分「没数据」和「没重画」
                if (Time.unscaledTime >= _diagAt)
                {
                    _diagAt = Time.unscaledTime + 2f;
                    int covered = 0;
                    if (captureOwner.Length == owner.Length)
                        for (int i = 0; i < captureOwner.Length; i++) if (captureOwner[i] >= 0) covered++;
                    Core.RuntimeLog.Log("战线：覆盖格=" + covered + " 脏块=" + repaint.Count + " 待重建=" + reshape.Count + " whole=" + whole + " 图层=" + (_mode_assetNow));
                }'''
    if anchor in s:
        s = s.replace(anchor, add, 1)
        if '_diagAt' not in s.split('DIAG_CAPTURE')[0]:
            s = s.replace('        private static float _forceWholeAt;', '        private static float _forceWholeAt;\n        private static float _diagAt;\n        private static string _mode_assetNow;')
        print('DIAG OK')
    else: print('ANCHOR MISS')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = 'if (Core.PerfSwitches.On("capture") && Time.unscaledTime >= _captureAt) { _captureAt = Time.unscaledTime + 0.35f; ApplyCaptureOverrides(); whole = true; }'
new = '// 【2026-11-20 修「战线卡住」】占领归属每帧重算（只遍历正在被围攻的城市，成本很低）；\n                // 之前 0.35 秒一次 + 只在 Draw 路径里跑，导致战线看起来停住、要切图层才动。\n                if (Core.PerfSwitches.On("capture")) { ApplyCaptureOverrides(); whole = true; }'
if old in s:
    s = s.replace(old, new, 1)
    print('CAPTURE EVERY FRAME OK')
else: print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
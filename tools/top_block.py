import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
anchor = '            Ensure(__instance);'
add = '''            Ensure(__instance);
            // 【2026-11-20 关键修复】把「占领重算 + 定期全量重画」提到 Draw 最前面（早退之前）。
            // 之前这段写在 paintAt 早退之后 ⇒ 没有脏块时根本执行不到，表现为「画面不刷新，切图层才变」。
            try { if (Core.PerfSwitches.On("capture")) { ApplyCaptureOverrides(); } } catch (Exception) { }
            if (Time.unscaledTime - _lastForceAt >= 0.3f) { _lastForceAt = Time.unscaledTime; whole = true; }
            if (Time.unscaledTime >= _diagAt)
            {
                _diagAt = Time.unscaledTime + 3f;
                int covered = 0;
                try { if (captureOwner.Length == owner.Length) for (int i = 0; i < captureOwner.Length; i++) if (captureOwner[i] >= 0) covered++; } catch (Exception) { }
                Core.RuntimeLog.Log("战线：覆盖格=" + covered + " 脏块=" + repaint.Count + " 待重建=" + reshape.Count + " whole=" + whole);
            }'''
if anchor in s and '提到 Draw 最前面' not in s:
    s = s.replace(anchor, add, 1)
    print('TOP BLOCK OK')
else: print('SKIP')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
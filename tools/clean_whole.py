import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
s = re.sub(r'[ \t]*if \(Time\.unscaledTime - _lastForceAt >= 0\.3f\)\s*\n\s*\{\s*\n\s*_lastForceAt = Time\.unscaledTime;\s*\n\s*whole = true;\s*\n\s*\}\n', '', s)
s = s.replace('if (Time.unscaledTime >= _forceWholeAt) { _forceWholeAt = Time.unscaledTime + 0.5f; whole = true; }', '')
s = s.replace('if (Core.PerfSwitches.On(\"capture\")) { ApplyCaptureOverrides(); whole = true; }', 'if (Core.PerfSwitches.On(\"capture\")) { ApplyCaptureOverrides(); }')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('CLEANED', s.count('whole = true'), s.count('whole=true'))
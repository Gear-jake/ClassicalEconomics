import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.Overlay.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('    [HarmonyPrefix]\n    [HarmonyPatch(typeof(ZoneCalculator), "applyMetaColorsToZone")]\n', '')
s = s.replace('    [HarmonyPrefix]\n    [HarmonyPatch(typeof(ZoneCalculator), "draw")]\n', '')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('OK', s.count('HarmonyPatch'))
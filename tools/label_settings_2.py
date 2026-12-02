import io, re
root = r'E:/code/new/工程/wb/ClassicalEconomics/'
def rd(p): return io.open(p, encoding='utf-8').read()
def wr(p, s): io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

texts = {
 'ch.json':  ('国名/联盟名字号', '国名与联盟名的字号倍率（0.5~3.0，默认 1.0），修改后立即生效', '城市名字号', '城市名的字号倍率（0.2~2.0，默认 0.42），修改后立即生效'),
 'en.json':  ('Country / alliance name size', 'Font size multiplier for country and alliance names (0.5-3.0, default 1.0); applies immediately', 'City name size', 'Font size multiplier for city names (0.2-2.0, default 0.42); applies immediately'),
 'zh_tw.json': ('國名/聯盟名字號', '國名與聯盟名的字號倍率（0.5~3.0，預設 1.0），修改後立即生效', '城市名字號', '城市名的字號倍率（0.2~2.0，預設 0.42），修改後立即生效'),
 'ja.json':  ('国名/連盟名字号', '国名と連盟名の字号倍率（0.5~3.0、既定 1.0）、変更後すぐ反映', '都市名字号', '都市名の字号倍率（0.2~2.0、既定 0.42）、変更後すぐ反映'),
 'de.json':  ('Namensgröße (Land/Bündnis)', 'Schriftgrößen-Faktor für Länder- und Bündnisnamen (0.5-3.0, Standard 1.0); sofort wirksam', 'Stadtnamensgröße', 'Schriftgrößen-Faktor für Stadtnamen (0.2-2.0, Standard 0.42); sofort wirksam'),
 'ru.json':  ('Размер имён (страна/альянс)', 'Множитель размера шрифта для названий стран и альянсов (0.5-3.0, по умолчанию 1.0); применяется сразу', 'Размер названий городов', 'Множитель размера шрифта для названий городов (0.2-2.0, по умолчанию 0.42); применяется сразу'),
}
for loc, t in texts.items():
    p = root + 'Locales/' + loc
    s = rd(p)
    if 'hoi4_label_scale' in s: continue
    m = re.search(r'\n(\s*)"ui_scale Description"\s*:\s*"[^"]*",?\n', s)
    if not m: continue
    ins = ('\n        "hoi4_label_scale":  "%s",\n        "hoi4_label_scale Description":  "%s",'
           '\n        "hoi4_label_city_scale":  "%s",\n        "hoi4_label_city_scale Description":  "%s",\n') % (t[0], t[1], t[2], t[3])
    s = s[:m.end()] + ins + s[m.end():]
    wr(p, s)

for name, cn in (('README.md', True), ('README_en.md', False)):
    p = root + name
    s = rd(p)
    if 'hoi4_label_scale' in s: continue
    line = ('| `hoi4_label_scale` | 1.0 | 0.5-3.0 | 国名/联盟名字号倍率 |\n| `hoi4_label_city_scale` | 0.42 | 0.2-2.0 | 城市名字号倍率 |\n' if cn
            else '| `hoi4_label_scale` | 1.0 | 0.5-3.0 | Country / alliance name size multiplier |\n| `hoi4_label_city_scale` | 0.42 | 0.2-2.0 | City name size multiplier |\n')
    m = re.search(r'\n\|\s*`ui_scale`[^\n]*\n', s)
    s = (s[:m.end()] + line + s[m.end():]) if m else (s + '\n' + line)
    wr(p, s)

p = root + 'tools/Test-ConfigDocs.ps1'
s = rd(p)
if 'hoi4_label_scale' not in s:
    i = s.find('$Exposed = @(')
    j = s.find('\n)', i)
    rows = ("\n    @{ Id = 'hoi4_label_scale';      Type = 'TEXT';   Val = '1.0';   Field = 'Hoi4LabelScale';     Callback = 'OnHoi4LabelScaleChanged' },"
            "\n    @{ Id = 'hoi4_label_city_scale'; Type = 'TEXT';   Val = '0.42';  Field = 'Hoi4LabelCityScale'; Callback = 'OnHoi4LabelCityScaleChanged' }")
    s = s[:j] + rows + s[j:]
    s = s.replace('if ($items.Count -gt 10)', 'if ($items.Count -gt 12)')
    s = s.replace('if ($allIds.Count -gt 10)', 'if ($allIds.Count -gt 12)')
    s = s.replace('items (max 10)', 'items (max 12)')
    s = s.replace('设置面恰好 10 项', '设置面恰好 12 项')
    wr(p, s)

p = root + 'Core/Map/Hoi4Labels.cs'
s = rd(p)
if 'internal static float CityScale' not in s:
    s = s.replace('        internal static string ScaleText => ScaleOf().ToString("F1") + "×";',
'''        internal static string ScaleText => ScaleOf().ToString("F1") + "×";

        /// <summary>城市名字号倍率（模组设置 hoi4_label_city_scale，默认 0.42）。</summary>
        internal static float CityScale
        {
            get
            {
                float v = 0.42f;
                try { var c = Models.UnrestConfig.Instance; if (c != null && c.Hoi4LabelCityScale > 0f) v = c.Hoi4LabelCityScale; } catch (Exception) { }
                return Mathf.Clamp(v, 0.2f, 2f);
            }
        }

        /// <summary>设置变更后重建全部标签（模组设置回调调用）。</summary>
        internal static void ApplyScales()
        {
            _scaleCache = -1f;
            Reset();
            _inited = false;
            InitVisuals();
        }''')
    s = s.replace('SyncCurved(items, 0.42f);', 'SyncCurved(items, CityScale);')
    wr(p, s)

p = root + 'UI/KingdomPanelWindow.Culture.cs'
s = rd(p)
if 'AdjustScale' in s:
    s = re.sub(r'        MakeButton\(_page, "字号 −".*?Row\("当前字号", Core\.Map\.Hoi4Labels\.ScaleText\);\n        AdvanceBottom\(\);\n', '', s, flags=re.S)
    wr(p, s)
print('PART2 DONE')
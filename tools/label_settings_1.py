import io, json, re
root = r'E:/code/new/工程/wb/ClassicalEconomics/'

def rd(p):
    return io.open(p, encoding='utf-8').read()
def wr(p, s):
    io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# 1) default_config.json
p = root + 'default_config.json'
s = rd(p)
if 'hoi4_label_scale' not in s:
    anchor = '{ "Id": "log_worldlog"'
    idx = s.find('"log_worldlog"')
    # find end of that object
    end = s.find('}', idx) + 1
    add = ''',
        {
            "Id":  "hoi4_label_scale",
            "Type":  "TEXT",
            "TextVal":  "1.0",
            "Callback":  "EconomyConfigCallbacks:OnHoi4LabelScaleChanged"
        },
        {
            "Id":  "hoi4_label_city_scale",
            "Type":  "TEXT",
            "TextVal":  "0.42",
            "Callback":  "EconomyConfigCallbacks:OnHoi4LabelCityScaleChanged"
        }'''
    s = s[:end] + add + s[end:]
    wr(p, s)

# 2) ConfigCallbacks
p = root + 'Services/ConfigCallbacks.cs'
s = rd(p)
if 'hoi4_label_scale' not in s:
    s = s.replace('            "ui_scale",                 // 界面缩放',
'''            "ui_scale",                 // 界面缩放
            "hoi4_label_scale",         // 国家/联盟名字号倍率
            "hoi4_label_city_scale",    // 城市名字号倍率''')
    s = s.replace('                    case "ui_scale": u.UiScale = ParseFloat(v.TextVal, u.UiScale, 0.8f, 3.0f); break;',
'''                    case "ui_scale": u.UiScale = ParseFloat(v.TextVal, u.UiScale, 0.8f, 3.0f); break;
                    case "hoi4_label_scale": u.Hoi4LabelScale = ParseFloat(v.TextVal, u.Hoi4LabelScale, 0.5f, 3.0f); break;
                    case "hoi4_label_city_scale": u.Hoi4LabelCityScale = ParseFloat(v.TextVal, u.Hoi4LabelCityScale, 0.2f, 2.0f); break;''')
    s = s.replace('        public static void OnUiScaleChanged(string pValue)',
'''        public static void OnHoi4LabelScaleChanged(string pValue)
        {
            if (!Ready()) return;
            UnrestConfig.Instance.Hoi4LabelScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelScale, 0.5f, 3.0f);
            try { Core.Map.Hoi4Labels.ApplyScales(); } catch (Exception) { }
        }

        public static void OnHoi4LabelCityScaleChanged(string pValue)
        {
            if (!Ready()) return;
            UnrestConfig.Instance.Hoi4LabelCityScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelCityScale, 0.2f, 2.0f);
            try { Core.Map.Hoi4Labels.ApplyScales(); } catch (Exception) { }
        }

        public static void OnUiScaleChanged(string pValue)''')
    wr(p, s)

# 3) UnrestConfig 城市字号
p = root + 'Models/UnrestConfig.cs'
s = rd(p)
if 'Hoi4LabelCityScale' not in s:
    s = s.replace('        public float Hoi4LabelScale = 1f;',
'''        public float Hoi4LabelScale = 1f;

        /// <summary>【城市名字号倍率】默认 0.42（城名比国名小一号）；模组设置里可调。</summary>
        public float Hoi4LabelCityScale = 0.42f;''')
    wr(p, s)
print('JSON/CB/CFG DONE')

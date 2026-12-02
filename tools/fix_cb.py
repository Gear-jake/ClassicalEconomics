import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Services/ConfigCallbacks.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('''        public static void OnHoi4LabelScaleChanged(string pValue)
        {
            if (!Ready()) return;
            UnrestConfig.Instance.Hoi4LabelScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelScale, 0.5f, 3.0f);
            try { Core.Map.Hoi4Labels.ApplyScales(); } catch (Exception) { }
        }''', '''        public static void OnHoi4LabelScaleChanged(string pValue)
        {
            UnrestConfig.Instance.Hoi4LabelScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelScale, 0.5f, 3.0f);
            try { Core.Map.Hoi4Labels.ApplyScales(); } catch (System.Exception) { }
        }''')
s = s.replace('''        public static void OnHoi4LabelCityScaleChanged(string pValue)
        {
            if (!Ready()) return;
            UnrestConfig.Instance.Hoi4LabelCityScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelCityScale, 0.2f, 2.0f);
            try { Core.Map.Hoi4Labels.ApplyScales(); } catch (Exception) { }
        }''', '''        public static void OnHoi4LabelCityScaleChanged(string pValue)
        {
            UnrestConfig.Instance.Hoi4LabelCityScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelCityScale, 0.2f, 2.0f);
            try { Core.Map.Hoi4Labels.ApplyScales(); } catch (System.Exception) { }
        }''')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('CB FIXED')
import io
root = r'E:/code/new/工程/wb/ClassicalEconomics/'

# 1) UnrestConfig 增加字号缩放
p1 = root + 'Models/UnrestConfig.cs'
s = io.open(p1, encoding='utf-8').read()
if 'Hoi4LabelScale' not in s:
    s = s.replace('        public int Hoi4LabelFontIndex = 0;',
                  '        public int Hoi4LabelFontIndex = 0;\n\n        /// <summary>【名牌字号倍率】玩家可在文化页 +/- 调整；0.5~3.0，默认 1.0。</summary>\n        public float Hoi4LabelScale = 1f;')
    io.open(p1, 'w', encoding='utf-8', newline='\n').write(s)

# 2) Hoi4Labels：缩放 + 短名横排 + 持久化 + 调整 API
p2 = root + 'Core/Map/Hoi4Labels.cs'
t = io.open(p2, encoding='utf-8').read()

if 'ScaleOf()' not in t:
    t = t.replace('        internal static bool Enabled', '''        // ===== 字号倍率（玩家可调，落盘到 <游戏>/Mods/古典经济学/label_scale.txt）=====\n        private static float _scaleCache = -1f;\n        internal static float ScaleOf()\n        {\n            if (_scaleCache > 0f) return _scaleCache;\n            float v = 1f;\n            try { var c = Models.UnrestConfig.Instance; if (c != null && c.Hoi4LabelScale > 0f) v = c.Hoi4LabelScale; } catch (Exception) { }\n            try\n            {\n                var f = ScaleFilePath();\n                if (f != null && System.IO.File.Exists(f))\n                {\n                    float parsed;\n                    if (float.TryParse(System.IO.File.ReadAllText(f).Trim(), out parsed) && parsed > 0f) v = parsed;\n                }\n            }\n            catch (Exception) { }\n            _scaleCache = Mathf.Clamp(v, 0.5f, 3f);\n            try { var c2 = Models.UnrestConfig.Instance; if (c2 != null) c2.Hoi4LabelScale = _scaleCache; } catch (Exception) { }\n            return _scaleCache;\n        }\n\n        private static string ScaleFilePath()\n        {\n            try\n            {\n                string root = null;\n                try { root = System.IO.Directory.GetParent(UnityEngine.Application.dataPath).FullName; } catch (Exception) { }\n                if (string.IsNullOrEmpty(root)) root = System.IO.Directory.GetCurrentDirectory();\n                var dir = System.IO.Path.Combine(root, "Mods", "古典经济学");\n                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);\n                return System.IO.Path.Combine(dir, "label_scale.txt");\n            }\n            catch (Exception) { return null; }\n        }\n\n        internal static string ScaleText => ScaleOf().ToString("F1") + "×";\n\n        /// <summary>玩家 +/- 调整字号；改变后清空标签，下轮用新倍率重建。</summary>\n        internal static void AdjustScale(float delta)\n        {\n            _scaleCache = Mathf.Clamp(ScaleOf() + delta, 0.5f, 3f);\n            try { var c = Models.UnrestConfig.Instance; if (c != null) c.Hoi4LabelScale = _scaleCache; } catch (Exception) { }\n            try { var f = ScaleFilePath(); if (f != null) System.IO.File.WriteAllText(f, _scaleCache.ToString("F2")); } catch (Exception) { }\n            Reset();\n            Core.RuntimeLog.Log("HOI4 名牌字号 → " + ScaleText);\n        }\n\n        internal static bool Enabled''')
    # ApplyCurve 乘上倍率
    t = t.replace('* shrink * scaleMul;', '* shrink * scaleMul * ScaleOf();')
    # 短名/小范围 ⇒ 横排（避免竖着排）
    t = t.replace('''            for (int i = 0; i < len; i++)\n            {\n                float t = len == 1 ? 0.5f : (float)i / (len - 1);''', '''            // 【玩家反馈】两三个字的短名沿弧线排会变成竖着的一串 ⇒ 短名强制横排、不旋转\n            bool horizontal = len <= 3 || effectiveSpan < 7f;\n            float hSpacing = Mathf.Clamp(effectiveSpan * 0.5f, 0.9f, 2.2f);\n            for (int i = 0; i < len; i++)\n            {\n                float t = len == 1 ? 0.5f : (float)i / (len - 1);\n                if (horizontal)\n                {\n                    var hp = new Vector3(center.x + (i - (len - 1) * 0.5f) * hSpacing, center.y, 0f);\n                    var hch = label.Chars[i];\n                    string hl = text[i].ToString();\n                    var hOut = OutlineColorFor(color);\n                    if (hch.Main != null) { if (hch.Main.text != hl) hch.Main.text = hl; hch.Main.color = color; }\n                    for (int o = 0; o < hch.Outlines.Length; o++)\n                        if (hch.Outlines[o] != null) { if (hch.Outlines[o].text != hl) hch.Outlines[o].text = hl; hch.Outlines[o].color = hOut; }\n                    hch.Root.transform.position = hp;\n                    hch.Root.transform.rotation = Quaternion.identity;\n                    float hsc = Mathf.Clamp(hSpacing * 0.62f, 0.25f, 7f) * shrink * scaleMul * ScaleOf();\n                    hch.Root.transform.localScale = new Vector3(hsc, hsc, 1f);\n                    continue;\n                }''')
    io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)

# 3) 文化页加字号 +/- 按钮
p3 = root + 'UI/KingdomPanelWindow.Culture.cs'
u = io.open(p3, encoding='utf-8').read()
if 'AdjustScale' not in u:
    old = '        MakeButton(_page, "名牌字体：" + Core.Map.Hoi4Labels.FontName, new Color(0.24f, 0.27f, 0.32f, 0.95f),'
    new = '''        MakeButton(_page, "字号 −", new Color(0.24f, 0.27f, 0.32f, 0.95f),\n            _colX, _y, _colW * 0.48f, 24f, () => { Core.Map.Hoi4Labels.AdjustScale(-0.1f); RefreshNow(); });\n        MakeButton(_page, "字号 +", new Color(0.24f, 0.27f, 0.32f, 0.95f),\n            _colX + _colW * 0.52f, _y, _colW * 0.48f, 24f, () => { Core.Map.Hoi4Labels.AdjustScale(0.1f); RefreshNow(); });\n        _y += 28f;\n        Row("当前字号", Core.Map.Hoi4Labels.ScaleText);\n        AdvanceBottom();\n        MakeButton(_page, "名牌字体：" + Core.Map.Hoi4Labels.FontName, new Color(0.24f, 0.27f, 0.32f, 0.95f),'''
    u = u.replace(old, new)
    io.open(p3, 'w', encoding='utf-8', newline='\n').write(u)
print('PATCHED')
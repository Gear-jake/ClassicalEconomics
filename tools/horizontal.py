import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = '''            var outCol = OutlineFor(item.Color);
            for (int i = 0; i < len; i++)
            {
                float t = len == 1 ? 0.5f : (float)i / (len - 1);
                Vector2 p = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * p1 + t * t * p2;
                Vector2 tang = 2 * (1 - t) * (p1 - p0) + 2 * t * (p2 - p1);
                float deg = Mathf.Atan2(tang.y, tang.x) * Mathf.Rad2Deg;

                var g = label.Glyphs[i];
                string letter = item.Text[i].ToString();
                if (g.Main != null) { if (g.Main.text != letter) g.Main.text = letter; g.Main.color = item.Color; }
                for (int o = 0; o < g.Outline.Length; o++)
                {
                    var om = g.Outline[o];
                    if (om == null) continue;
                    if (om.text != letter) om.text = letter;
                    om.color = outCol;
                }
                g.Root.transform.position = new Vector3(p.x, p.y, 0f);
                g.Root.transform.rotation = Quaternion.Euler(0f, 0f, deg);
                g.Root.transform.localScale = new Vector3(sc, sc, 1f);
            }'''
new = '''            // 【用户口径】国名与城市名一律**横排正立**（从左到右读），不再跟着弧线旋转；
            // 位置仍以领土中心为基准，字距仍用 HOI4 的 slotPerChar 公式推导，所以不会互相压字。
            var outCol = OutlineFor(item.Color);
            float spacing = slotPerChar;
            for (int i = 0; i < len; i++)
            {
                var g = label.Glyphs[i];
                string letter = item.Text[i].ToString();
                if (g.Main != null) { if (g.Main.text != letter) g.Main.text = letter; g.Main.color = item.Color; }
                for (int o = 0; o < g.Outline.Length; o++)
                {
                    var om = g.Outline[o];
                    if (om == null) continue;
                    if (om.text != letter) om.text = letter;
                    om.color = outCol;
                }
                float xpos = center.x + (i - (len - 1) * 0.5f) * spacing;
                g.Root.transform.position = new Vector3(xpos, center.y, 0f);
                g.Root.transform.rotation = Quaternion.identity;
                g.Root.transform.localScale = new Vector3(sc, sc, 1f);
            }'''
if old in s: s = s.replace(old, new)
else: print('PLACEMENT NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
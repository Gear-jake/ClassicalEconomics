import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = '''            float spacing = slotPerChar * userScaleMult;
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
new = '''            float spacing = slotPerChar * userScaleMult;
            // 【照 HOI4】① 整串宽度不得超出领地跨度（这是「名字不出境」的真正保证）；
            // ② 逐字沿主方向二次贝塞尔摆放并跟切线旋转（不做横平竖直）。
            float totalW = (len - 1) * spacing;
            float maxW = Mathf.Max(2f, effectiveSpan * 0.92f);
            if (totalW > maxW && totalW > 0.01f)
            {
                float k = maxW / totalW;
                spacing *= k; sc *= k; totalW = maxW;
            }
            float halfText2 = Mathf.Max(totalW * 0.5f, spacing * 0.5f);
            Vector2 q0 = center - dir * halfText2 - perp * (bend * 0.3f);
            Vector2 q2 = center + dir * halfText2 - perp * (bend * 0.3f);
            Vector2 q1 = center + perp * bend;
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
                float t = len == 1 ? 0.5f : (float)i / (len - 1);
                Vector2 pos = (1 - t) * (1 - t) * q0 + 2 * (1 - t) * t * q1 + t * t * q2;
                Vector2 tang = 2 * (1 - t) * (q1 - q0) + 2 * t * (q2 - q1);
                float deg = Mathf.Atan2(tang.y, tang.x) * Mathf.Rad2Deg;
                g.Root.transform.position = new Vector3(pos.x, pos.y, 0f);
                g.Root.transform.rotation = Quaternion.Euler(0f, 0f, deg);
                g.Root.transform.localScale = new Vector3(sc, sc, 1f);
            }'''
if old in s:
    s = s.replace(old, new)
    print('PATCHED')
else: print('STILL NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
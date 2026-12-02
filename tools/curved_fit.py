import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 找到 Lay 中的水平摆放块，改成沿贝塞尔弧线逐字（含切线旋转）+ 宽度不超出领地
old_h = '''            // 【用户口径】国名与城市名一律**横排正立**（从左到右读），不再跟着弧线旋转；
            // 位置仍以领土中心为基准，字距仍用 HOI4 的 slotPerChar 公式推导，所以不会互相压字。
            var outCol = OutlineFor(item.Color);
            float spacing = slotPerChar * userScaleMult;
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
new_h = '''            // 【照 HOI4】沿主方向的二次贝塞尔逐字摆放，字形跟切线旋转（不做横平竖直）；
            // 并把「整串宽度」限制在领地跨度内 —— 这是 HOI4 名字不会越境的根本原因。
            var outCol = OutlineFor(item.Color);
            float spacing = slotPerChar * userScaleMult;
            float totalW = (len - 1) * spacing;
            float maxW = Mathf.Max(2f, effectiveSpan * 0.92f);
            if (totalW > maxW && totalW > 0.01f)
            {
                float k = maxW / totalW;
                spacing *= k; sc *= k; totalW = maxW;
            }
            float halfText = Mathf.Max(totalW * 0.5f, spacing * 0.5f);
            Vector2 q0 = center - dir * halfText - perp * (bend * 0.3f);
            Vector2 q2 = center + dir * halfText - perp * (bend * 0.3f);
            Vector2 q1 = center + perp * bend;
            for (int i = 0; i < len; i++)
            {
                float t = len == 1 ? 0.5f : (float)i / (len - 1);
                Vector2 pos = (1 - t) * (1 - t) * q0 + 2 * (1 - t) * t * q1 + t * t * q2;
                Vector2 tang = 2 * (1 - t) * (q1 - q0) + 2 * t * (q2 - q1);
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
                g.Root.transform.position = new Vector3(pos.x, pos.y, 0f);
                g.Root.transform.rotation = Quaternion.Euler(0f, 0f, deg);
                g.Root.transform.localScale = new Vector3(sc, sc, 1f);
            }'''
if old_h in s:
    s = s.replace(old_h, new_h)
    print('PLACEMENT PATCHED')
else:
    print('ANCHOR NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
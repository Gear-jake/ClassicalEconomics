import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 找到弧形摆放循环，替换成「城市名强制横排」+ 国名仍走弧线
old_start = s.find('            float halfText2 = Mathf.Max(totalW * 0.5f, spacing * 0.5f);')
if old_start < 0:
    print('ANCHOR MISS'); raise SystemExit
old_end = s.find('                g.Root.transform.localScale = new Vector3(sc, sc, 1f);\n            }', old_start)
if old_end < 0:
    print('END MISS'); raise SystemExit
old_end += len('                g.Root.transform.localScale = new Vector3(sc, sc, 1f);\n            }')
new = '''            // 【2026-11-20 关键修】城市名**强制横排**：城名只有 2~4 个字，若沿 PCA 主轴走，
            // 主轴一旦是竖直的就会变成竖排（玩家要歪头看）。国名仍走弧线。
            bool isCity = scaleMul < 1f;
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
                if (isCity)
                {
                    float xpos = center.x + (i - (len - 1) * 0.5f) * spacing;
                    g.Root.transform.position = new Vector3(xpos, center.y, 0f);
                    g.Root.transform.rotation = Quaternion.identity;
                }
                else
                {
                    float t = len == 1 ? 0.5f : (float)i / (len - 1);
                    Vector2 pos = (1 - t) * (1 - t) * q0 + 2 * (1 - t) * t * q1 + t * t * q2;
                    Vector2 tang = 2 * (1 - t) * (q1 - q0) + 2 * t * (q2 - q1);
                    float deg = Mathf.Atan2(tang.y, tang.x) * Mathf.Rad2Deg;
                    g.Root.transform.position = new Vector3(pos.x, pos.y, 0f);
                    g.Root.transform.rotation = Quaternion.Euler(0f, 0f, deg);
                }
                g.Root.transform.localScale = new Vector3(sc, sc, 1f);
            }'''
s = s[:old_start] + new + s[old_end:]
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('CITY HORIZONTAL OK')
import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 在 Lay 开头插入「简化铭牌」分支：帝盒的 SIMPLE_NAMEPLATE_SWITCH 等价物
anchor = '            var outCol = OutlineFor(item.Color);'
if anchor not in s:
    print('NO ANCHOR'); raise SystemExit
simple = '''            // 【2026-11-20 学帝盒】「简化铭牌」模式：整串字用一个 TextMesh 直接画（不逐字弧形），
            // 帝盒用一个神威开关切换（SIMPLE_NAMEPLATE_SWITCH），我们对应 perf.txt 的 label_simple=1。
            if (Core.PerfSwitches.On("label_simple", false))
            {
                float fitW = Mathf.Max(2f, effectiveSpan * 0.92f);
                float sSc = Mathf.Clamp(fitW / Mathf.Max(1f, item.Text.Length) * 1.15f, 0.25f, 6f) * scaleMul * ScaleOf();
                var g0 = label.Glyphs[0];
                if (g0.Main != null)
                {
                    if (g0.Main.text != item.Text) g0.Main.text = item.Text;
                    g0.Main.color = item.Color;
                    g0.Main.fontSize = 64;
                }
                var oCol = OutlineFor(item.Color);
                for (int o = 0; o < g0.Outline.Length; o++)
                {
                    var om = g0.Outline[o];
                    if (om == null) continue;
                    if (om.text != item.Text) om.text = item.Text;
                    om.color = oCol;
                }
                for (int i = 1; i < label.Glyphs.Count; i++)
                {
                    var gi = label.Glyphs[i];
                    if (gi.Root != null && gi.Root.activeSelf) gi.Root.SetActive(false);
                }
                g0.Root.transform.position = new Vector3(center.x, center.y, 0f);
                g0.Root.transform.rotation = Quaternion.identity;
                g0.Root.transform.localScale = new Vector3(sSc, sSc, 1f);
                rect = new Vector4(center.x, center.y, fitW * 0.5f, sSc);
                return true;
            }

'''
s = s.replace(anchor, simple + anchor, 1)
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
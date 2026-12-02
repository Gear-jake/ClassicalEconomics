import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 新增标签矩形表
if '_labelRects' not in s:
    s = s.replace('        private static readonly List<Vector4> _cityRects = new List<Vector4>(256);',
                  '        private static readonly List<Vector4> _cityRects = new List<Vector4>(256);\n        // 【2026-11-19】弧形标签也用**矩形**避让（圆半径盖不住长条文字，实测仍会叠）\n        private static readonly List<Vector4> _labelRects = new List<Vector4>(64);')

# 2) Poll 每轮清空
s = s.replace('                _placed.Clear(); _placedR.Clear();', '                _placed.Clear(); _placedR.Clear(); _labelRects.Clear();')

# 3) ApplyCurve 里把圆形避让换成矩形避让
old = '''            // 重叠避让：与已放置标签太近就缩小，仍冲突则本轮不画
            float radius = Mathf.Max(2f, effectiveSpan * 0.45f);
            float shrink = 1f;
            for (int pass = 0; pass < 2; pass++)
            {
                bool clash = false;
                for (int i = 0; i < _placed.Count; i++)
                {
                    float need = (radius * shrink + _placedR[i]) * 0.85f;
                    if (Vector2.Distance(_placed[i], center) < need) { clash = true; break; }
                }
                if (!clash)
                {
                    _placed.Add(center);
                    _placedR.Add(radius * shrink);
                    break;
                }
                shrink *= 0.62f;
                if (pass == 1) return false;
            }'''
new = '''            // 【矩形避让】用弧线包围盒判断：圆形半径盖不住长条文字，实测仍会叠字
            float halfText0 = effectiveSpan * 0.40f;
            float slot0 = len > 1 ? (halfText0 * 2f) / (len - 1) : Mathf.Max(1f, effectiveSpan * 0.5f);
            float charW = Mathf.Max(0.8f, slot0 * 0.75f);
            float bendAbs = Mathf.Abs(bend);
            float ex = Mathf.Abs(dir.x) * halfText0 + Mathf.Abs(perp.x) * bendAbs + charW;
            float ey = Mathf.Abs(dir.y) * halfText0 + Mathf.Abs(perp.y) * bendAbs + charW;
            for (int i = 0; i < _labelRects.Count; i++)
            {
                var rr = _labelRects[i];
                if (Mathf.Abs(rr.x - center.x) < (rr.z + ex) * 0.90f &&
                    Mathf.Abs(rr.y - center.y) < (rr.w + ey) * 1.05f) return false;   // 相交就不画，绝不叠
            }
            _labelRects.Add(new Vector4(center.x, center.y, ex, ey));
            float shrink = 1f;'''
if old in s:
    s = s.replace(old, new)
else:
    print('COLLISION BLOCK NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')
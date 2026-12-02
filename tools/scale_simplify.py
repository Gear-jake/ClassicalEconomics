import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old_start = s.find('        internal static float ScaleOf()')
if old_start > 0:
    i = s.index('{', old_start); depth = 0
    while i < len(s):
        if s[i] == '{': depth += 1
        elif s[i] == '}':
            depth -= 1
            if depth == 0: break
        i += 1
    new = '''        internal static float ScaleOf()
        {
            // 【玩家要求】字号统一由**模组设置**控制（hoi4_label_scale），不再读本地文件覆盖。
            float v = 1f;
            try { var c = Models.UnrestConfig.Instance; if (c != null && c.Hoi4LabelScale > 0f) v = c.Hoi4LabelScale; } catch (Exception) { }
            return Mathf.Clamp(v, 0.5f, 3f);
        }'''
    s = s[:old_start] + new + s[i+1:]
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('SCALE SIMPLIFIED')
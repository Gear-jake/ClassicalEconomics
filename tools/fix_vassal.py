import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Compat/VassalProbe.cs'
s = io.open(p, encoding='utf-8').read()
old = '''                            var nm = mi.Name.ToLowerInvariant();
                            if (nm.Contains("vassal") || nm.Contains("subject") || nm.Contains("tributary")) _isVassal = mi;
                            if (mi.ReturnType == typeof(Kingdom)) _getOverlord = mi;'''
new = '''                            // 【2026-11-20 修「附庸/宗主反了」】之前用 Contains(\"vassal\") 匹配，
                            // 把 `HasVassals(Kingdom)`（宗主为真）也当成判定方法 ⇒ 结果正好相反。
                            // 现在只认精确的 IsVassal / IsSubject / IsTributary，并优先用 GetOverlord。
                            var nm = mi.Name;
                            if (nm == "IsVassal" || nm == "IsSubject" || nm == "IsTributary") _isVassal = mi;
                            if (mi.ReturnType == typeof(Kingdom) && (nm == "GetOverlord" || nm == "GetSuzerain" || nm == "GetRoot")) _getOverlord = mi;'''
if old in s:
    s = s.replace(old, new, 1)
else: print('ANCHOR MISS')
s2 = s.replace('                if (_isVassal != null) return (bool)_isVassal.Invoke(null, new object[] { k });', '')
if s2 != s: s = s2; print('ORDER SWAPPED')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('OK')
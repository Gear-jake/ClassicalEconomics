import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/docs/计划书/文艺复兴时代_总计划_v1.0.md'
s = io.open(p, encoding='utf-8').read()
def cut(text, start_marker, end_marker):
    a = text.find(start_marker)
    if a < 0: return text, False
    b = text.find(end_marker, a)
    if b < 0: return text, False
    return text[:a] + text[b:], True
s, okA = cut(s, '### A. 军工与火器', '### B. 新航海贸易')
s, okD = cut(s, '### D. 书籍与知识', '### E. 配套：政策与数值')
note = '\n> **2026-11-18 变更（用户决定）**：**删除 A 军工/火器 与 D 书籍与知识 两条线**（实机看不到影响）。开关默认关闭：`TechArmoryEnabled=false`、`ClassicalBooksEnabled=false`，代码保留。\n'
i = s.find('---')
s = s[:i] + note + s[i:]
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('A', okA, 'D', okD)
# -*- coding: utf-8 -*-
import re
from pathlib import Path

src = Path(r'E:\code\new\工程\wb\ClassicalEconomics\art_incoming\designs\_src')
good = ("<script>if(new URLSearchParams(location.search).get('t')==='b')"
        "document.body.classList.add('theme-b');</script>\n</body>")
for f in ['qian', 'zhengce', 'faling', 'waijiao', 'jingji']:
    p = src / (f + '.html')
    c = p.read_text(encoding='utf-8')
    c2 = re.sub(r'<script>.*?</script>.*?</body>', good, c, flags=re.S)
    p.write_text(c2, encoding='utf-8')
    print(f, 'replaced' if c2 != c else 'NOCHANGE')


import io, re
p = r"E:/code/new/工程/wb/ClassicalEconomics/Core/Books/ClassicalBooks.cs"
s = io.open(p, encoding="utf-8").read()

# 把 "Add(... 3f,\n                    a => ..." 这类「命名参数后跟位置参数」改为命名 check:/rate:
lines = s.split("\n")
out = []
pending_lambda = 0
for ln in lines:
    stripped = ln.strip()
    if stripped.startswith("a =>"):
        # 该行是 check 或 rate 的 lambda 开头；判断是第几个（用序号交替不可靠，改为看有无 'rate' 关键字上下文）
        if ln.lstrip().startswith("a => Mathf.Clamp") or "Mathf.Clamp" in stripped or re.match(r"a => \d", stripped) or stripped in ("a => 6", "a => 5", "a => 3"):
            ln = ln.replace("a =>", "rate: a =>", 1)
        else:
            ln = ln.replace("a =>", "check: a =>", 1)
    out.append(ln)
s2 = "\n".join(out)
io.open(p, "w", encoding="utf-8", newline="\n").write(s2)
print("PATCHED" if s2 != s else "NOCHANGE")

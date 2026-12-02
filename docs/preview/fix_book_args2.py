
import io, re
p = r"E:/code/new/工程/wb/ClassicalEconomics/Core/Books/ClassicalBooks.cs"
s = io.open(p, encoding="utf-8").read()
before = s
# 把「check: ..., a => X);」这类位置 lambda 补上 rate:
s = re.sub(r"(check:\s*a =>[^;]*?)\),\s*a => (\d)\)", r"\1),\n                    rate: a => \2)", s)
# 兜底：任何 ", a => 5)" / ", a => 6)" / ", a => 3)" 变成 "rate: a => X)"
s = re.sub(r",\s*a => (\d)\)", r", rate: a => \1)", s)
io.open(p, "w", encoding="utf-8", newline="\n").write(s)
print("PATCHED" if s != before else "NOCHANGE")

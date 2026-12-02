
import re, io
p = r"E:/code/new/工程/wb/ClassicalEconomics/UI/KingdomPanelWindow.cs"
s = io.open(p, encoding="utf-8").read()
orig = s
# 1) 去掉所有 Fs(...) 包装（几何与字号都改回设计稿单位）
s = re.sub(r"\bFs\(([^()]*)\)", r"(\1)", s)
# 2) 需要真实缩放因子的三处，显式写回
s = s.replace("float uiScale = Mathf.Max(0.5f, (1f));", "float uiScale = Mathf.Max(0.5f, Fs(1f));")
s = s.replace("float designW = canvasW > 1f ? (canvasW / uiScale) : Size.x;", "float designW = canvasW > 1f ? (canvasW / uiScale) : Size.x;")
s = s.replace("portrait.transform.localScale *= (44f) / 40f;", "portrait.transform.localScale *= (Fs(1f) * 44f) / 40f;")
# 3) Page 统一缩放：sizeDelta 用 design*uiScale，localScale=uiScale
s = s.replace("prt.sizeDelta = new Vector2((_pageW), (400f));",
              "prt.sizeDelta = new Vector2(_pageW * uiScale, 400f * uiScale);\n            pageGo.transform.localScale = Vector3.one * uiScale;")
s = s.replace("prt.sizeDelta = new Vector2((_pageW), (pageH));",
              "prt.sizeDelta = new Vector2(_pageW * uiScale, pageH * uiScale);")
s = s.replace("ple.preferredWidth = (_pageW);", "ple.preferredWidth = _pageW * uiScale;")
s = s.replace("ple.preferredHeight = (pageH);", "ple.preferredHeight = pageH * uiScale;")
s = s.replace("ple0.preferredWidth = (_pageW);", "ple0.preferredWidth = _pageW * uiScale;")
s = s.replace("ple0.preferredHeight = (400f);", "ple0.preferredHeight = 400f * uiScale;")
s = s.replace("EnsurePageHeight(pageH);", "EnsurePageHeight(pageH * uiScale);")
if s == orig:
    print("NOCHANGE")
else:
    io.open(p, "w", encoding="utf-8", newline="\n").write(s)
    print("PATCHED")

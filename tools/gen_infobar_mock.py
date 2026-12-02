# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os
ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
W, H = 760, 168
S = 2
img = Image.new('RGBA', (W*S, H*S), (0,0,0,0))
d = ImageDraw.Draw(img, 'RGBA')

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc','C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try: return ImageFont.truetype(p, sz)
            except Exception: pass
    return ImageFont.load_default()

GOLD=(226,196,130); DIM=(138,108,60); TEXT=(231,224,204); MUT=(154,147,127)
CYAN=(143,184,196); ORANGE=(217,154,82); RED=(206,96,84)

def px(v): return int(v*S)

# 底板：外深内浅两层 + 双层金线
d.rectangle([0,0,W*S-1,H*S-1], fill=(18,23,20,246))
d.rectangle([px(2),px(2),W*S-px(2)-1,H*S-px(2)-1], fill=(28,35,30,246))
d.rectangle([0,0,W*S-1,H*S-1], outline=DIM+(255,), width=px(1))
d.rectangle([px(2),px(2),W*S-px(3),H*S-px(3)], outline=GOLD+(190,), width=px(1))
# 四角小角花
for cx,cy,sx,sy in ((px(6),px(6),1,1),(W*S-px(6),px(6),-1,1),(px(6),H*S-px(6),1,-1),(W*S-px(6),H*S-px(6),-1,-1)):
    d.line([(cx,cy),(cx+sx*px(14),cy)], fill=GOLD+(230,), width=px(1))
    d.line([(cx,cy),(cx,cy+sy*px(14))], fill=GOLD+(230,), width=px(1))

# 顶部标题行
d.text((px(104), px(8)), '徐国', font=font(px(13)), fill=GOLD+(255,))
d.text((px(150), px(10)), '第 5 年 · 军国主义', font=font(px(9)), fill=MUT+(255,))
t = '金库为本 · 物价平稳'
tw = d.textlength(t, font=font(px(9)))
d.text((W*S-px(14)-tw, px(10)), t, font=font(px(9)), fill=DIM+(255,))
d.line([(px(104), px(26)), (W*S-px(14), px(26))], fill=DIM+(140,), width=px(1))

# 国徽：金色圆环 + 旗帜底
EX0,EY0,ES = px(12), px(30), px(80)
d.ellipse([EX0,EY0,EX0+ES,EY0+ES], fill=(20,26,22,255))
d.ellipse([EX0+px(3),EY0+px(3),EX0+ES-px(3),EY0+ES-px(3)], fill=(14,18,16,255))
d.rectangle([EX0+px(14),EY0+px(16),EX0+ES-px(14),EY0+ES-px(14)], fill=(63,143,143,255))   # 旗帜底
d.polygon([(EX0+px(30),EY0+px(28)),(EX0+px(50),EY0+px(28)),(EX0+px(44),EY0+px(56)),(EX0+px(50),EY0+px(60)),(EX0+px(30),EY0+px(60))], fill=(226,228,226,255))
d.ellipse([EX0,EY0,EX0+ES,EY0+ES], outline=GOLD+(235,), width=px(2))

# 数据格：2 行 × 4 列，左侧细彩条 + 大数值 + 小标签
cells = [('112,480','金库',GOLD),('+93.9','净收入',CYAN),('13','城市',TEXT),('58','人口',TEXT),
         ('0','军队',TEXT),('100','稳定',TEXT),('121','领土',TEXT),('24','上限',MUT)]
cw, chh = px(150), px(38)
for i,(val,label,col) in enumerate(cells):
    r, c = i//4, i%4
    x = px(104) + c*(cw + px(6))
    y = px(34) + r*(chh + px(4))
    d.rectangle([x, y, x+cw, y+chh], fill=(34,42,37,235))
    d.rectangle([x, y, x+px(3), y+chh], fill=col+(200,))
    d.text((x+px(9), y+px(3)), val, font=font(px(15)), fill=col+(255,))
    d.text((x+px(9), y+px(23)), label, font=font(px(9)), fill=MUT+(255,))

# 三条进度条：标签在左，数值在右，条带刻度
bars = [('物价', 0.62, GOLD), ('支出占收入', 0.34, CYAN), ('在途商队', 0.5, GOLD)]
for i,(nm, v, col) in enumerate(bars):
    x = px(104) + i*(px(150)+px(6))
    y = px(124)
    d.text((x, y), nm, font=font(px(9)), fill=MUT+(255,))
    vt = '%d%%' % int(v*100)
    tw = d.textlength(vt, font=font(px(9)))
    d.text((x+cw-tw, y), vt, font=font(px(9)), fill=col+(255,))
    sy = y + px(13)
    d.rectangle([x, sy, x+cw, sy+px(7)], fill=(16,21,18,240))
    d.rectangle([x, sy, x+int(cw*v), sy+px(7)], fill=col+(235,))
    for k in range(1, 10):
        tx = x + int(cw*k/10.0)
        d.line([(tx, sy), (tx, sy+px(7))], fill=(0,0,0,60), width=1)

img.save(OUT/'infobar_mock_v2.png')
print('OK')

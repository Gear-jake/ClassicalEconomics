# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
W, H = 1440, 900

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc','C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try: return ImageFont.truetype(p, sz)
            except Exception: pass
    return ImageFont.load_default()

BG   = (38,45,41,255); PANEL = (47,56,51,255); PANEL2 = (53,63,57,255)
LINE = (198,158,92,255); LINED = (138,108,60,255); GOLD = (226,196,130,255)
INK  = (232,224,204,255); MUTED = (168,159,142,255); RED = (168,40,36,255)
TEAL = (143,184,196,255); ORANGE = (217,154,82,255)
PAPER = (238,231,210,255); PAPER_L = (244,238,220,255); INK_D = (44,40,34,255); INK_M = (110,102,88,255)

img = Image.new('RGBA', (W,H), BG)
d = ImageDraw.Draw(img, 'RGBA')

# ── 圆国徽 ──
d.ellipse([24,24,100,100], outline=LINE, width=3)
d.ellipse([32,32,92,92], outline=LINED, width=1)
tw = d.textlength('凌', font=font(30))
d.text((62-tw/2, 44), '凌', font=font(30), fill=GOLD)

# ── 顶部主数据行 ──
d.rounded_rectangle([116,24,W-24,68], radius=3, fill=PANEL, outline=LINE, width=2)
main = [('◉','112,480','金库',GOLD),('↗','+93.9','净收入',TEAL),('○','100','稳定度',INK),
        ('⚔','485','军力',INK),('☰','8','编制',INK),('⌂','3','港口城',INK)]
x = 132
for icon,val,label,col in main:
    d.text((x, 30), icon, font=font(13), fill=MUTED); x += 18
    d.text((x, 34), val, font=font(16), fill=col)
    tw = d.textlength(val, font=font(16)); x += tw + 6
    d.text((x, 38), label, font=font(11), fill=MUTED)
    tw2 = d.textlength(label, font=font(11)); x += tw2 + 34

# ── 顶部次数据行 ──
d.rounded_rectangle([116,74,W-24,110], radius=3, fill=(43,52,47,255), outline=LINED, width=1)
sub = [('税收','9,200'),('贸易','5,400'),('垄断','2,800'),('军费','5,600'),('建设','3,400'),('行政','1,800'),('救济','1,240'),('压力','12')]
x = 132
for label,val in sub:
    d.text((x, 84), label, font=font(11), fill=MUTED)
    tw = d.textlength(label, font=font(11)); x += tw + 6
    col = ORANGE if label == '压力' else (GOLD if label in ('建设','军费') else INK)
    d.text((x, 82), val, font=font(13), fill=col)
    tw2 = d.textlength(val, font=font(13)); x += tw2 + 26

# ── 左导航 6 项 ──
navs = ['御前','政策','法令','建设','外交','经济线']
for i,(n) in enumerate(navs):
    y = 116 + i*84
    on = (n == '建设')
    d.rounded_rectangle([24,y,100,y+74], radius=3, fill=(60,70,62,255) if on else (44,52,48,255),
                        outline=GOLD if on else LINED, width=2 if on else 1)
    if on: d.rectangle([24,y+8,27,y+66], fill=RED)
    # 图标位（用方块占位）
    d.rounded_rectangle([44,y+10,80,y+38], radius=3, outline=LINED, width=1)
    tw2 = d.textlength(n, font=font(12))
    d.text((62-tw2/2, y+46), n, font=font(12), fill=GOLD if on else MUTED)
y = 116 + 6*84
d.rounded_rectangle([24,y,100,y+74], radius=3, fill=(44,52,48,255), outline=LINED, width=1)
tw3 = d.textlength('返回地图', font=font(12))
d.text((62-tw3/2, y+30), '返回地图', font=font(12), fill=MUTED)

# ── stage ──
SX0, SY0, SX1, SY1 = 116, 116, W-24, H-24
d.rectangle([SX0,SY0,SX1,SY1], outline=LINE, width=3)
for cx, cy, sx, sy in ((SX0,SY0,1,1),(SX1,SY0,-1,1),(SX0,SY1,1,-1),(SX1,SY1,-1,-1)):
    d.line([(cx,cy),(cx+sx*22,cy)], fill=GOLD, width=3)
    d.line([(cx,cy),(cx,cy+sy*22)], fill=GOLD, width=3)

# ── 纸本（内缩 18） ──
PX0, PY0, PX1, PY1 = SX0+18, SY0+18, SX1-18, SY1-18
d.rounded_rectangle([PX0+4, PY0+5, PX1+4, PY1+5], radius=6, fill=(0,0,0,90))
d.rounded_rectangle([PX0,PY0,PX1,PY1], radius=6, fill=PAPER, outline=(160,146,116,255), width=2)
gx = (PX0+PX1)//2
for i in range(16):
    a = int(60*(1-i/16.0))
    d.line([(gx-8+i, PY0+10),(gx-8+i, PY1-10)], fill=(140,126,100,a), width=1)
d.line([gx, PY0+10, gx, PY1-10], fill=(160,146,116,220), width=1)

# 标题（纸本内）
d.text((PX0+30, PY0+22), '建 设 · 营 造', font=font(26), fill=(132,30,28,255))
tw = d.textlength('第 18 年 · 在造 3 单 · 本年建造力 74', font=font(12))
d.text((PX1-30-tw, PY0+34), '第 18 年 · 在造 3 单 · 本年建造力 74', font=font(12), fill=INK_M)
d.line([PX0+30, PY0+66, PX1-30, PY0+66], fill=(150,136,110,200), width=1)

def section(x, y, title):
    d.rectangle([x, y+2, x+3, y+15], fill=(168,40,36,255))
    d.text((x+10, y-1), title, font=font(15), fill=(132,30,28,255))
    d.line([x, y+22, x+430, y+22], fill=(160,146,116,180), width=1)

# 左页：在建队列
LX = PX0+30
section(LX, PY0+86, '在建队列')
rows = [('粮仓','开封',0.72,'余 320 金'),('港口','临安',0.45,'余 780 金'),('铸币所','洛阳',0.18,'余 1,240 金')]
for i,(name,city,prog,rest) in enumerate(rows):
    y = PY0+126 + i*62
    d.text((LX, y), name, font=font(15), fill=INK_D)
    cw = d.textlength(city, font=font(11))
    d.text((LX+92, y+4), city, font=font(11), fill=INK_M)
    # 进度条
    bx, bw, bh = LX, y+24, 10
    d.rectangle([bx, y+24, bx+300, y+24+bh], fill=(206,196,170,255), outline=(150,136,110,255), width=1)
    d.rectangle([bx+1, y+25, bx+int(298*prog), y+23+bh], fill=(178,132,42,255))
    d.text((bx+308, y+22), '%d%%' % int(prog*100), font=font(11), fill=INK_D)
    rw = d.textlength(rest, font=font(11))
    d.text((LX+430-rw, y+4), rest, font=font(11), fill=(150,90,30,255))
    d.text((LX+430-42, y+22), '取消', font=font(11), fill=(168,40,36,255))

# 左页底部：本年建设支出
section(LX, PY1-140, '本年建设支出')
d.text((LX, PY1-102), '已付 ................................................ 3,400 金', font=font(13), fill=INK_D)
d.text((LX, PY1-76), '预算 ................................................ 5,000 金', font=font(13), fill=INK_M)

# 右页：可建清单
RX = gx+30
section(RX, PY0+86, '可建清单 · 民生')
items = [('粮仓','480 金','2 年','人口 ≥ 8'),('市集','620 金','2 年','已有 1 座'),
         ('水井','210 金','1 年','—'),('诊所','900 金','3 年','人口 ≥ 12')]
for i,(name,cost,years,req) in enumerate(items):
    y = PY0+126 + i*44
    d.text((RX, y), name, font=font(14), fill=INK_D)
    d.text((RX+120, y+2), cost, font=font(12), fill=(150,90,30,255))
    d.text((RX+200, y+2), years, font=font(12), fill=INK_M)
    d.text((RX+262, y+2), req, font=font(11), fill=INK_M)
    d.rounded_rectangle([RX+392, y-2, RX+452, y+20], radius=3, outline=(160,146,116,255), width=1)
    d.text((RX+404, y+1), '加入', font=font(11), fill=INK_D)

section(RX, PY0+330, '可建清单 · 生产')
prod = [('工场','760 金','3 年','—'),('码头','980 金','4 年','沿海'),('矿场','1,240 金','5 年','山地')]
for i,(name,cost,years,req) in enumerate(prod):
    y = PY0+370 + i*44
    d.text((RX, y), name, font=font(14), fill=INK_D)
    d.text((RX+120, y+2), cost, font=font(12), fill=(150,90,30,255))
    d.text((RX+200, y+2), years, font=font(12), fill=INK_M)
    d.text((RX+262, y+2), req, font=font(11), fill=INK_M)
    d.rounded_rectangle([RX+392, y-2, RX+452, y+20], radius=3, outline=(160,146,116,255), width=1)
    d.text((RX+404, y+1), '加入', font=font(11), fill=INK_D)

# 页脚
d.text((PX0+30, PY1-30), '建设 · 第 18 年账册', font=font(11), fill=INK_M)
tw = d.textlength('第 4 页 / 共 6 页', font=font(11))
d.text((PX1-30-tw, PY1-30), '第 4 页 / 共 6 页', font=font(11), fill=INK_M)

img.save(OUT/'cabinet_v4_build_preview.png')
print('V4_OK')

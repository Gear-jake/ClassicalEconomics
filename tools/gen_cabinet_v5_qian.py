# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
W,H = 1440, 900

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc','C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try: return ImageFont.truetype(p, sz)
            except Exception: pass
    return ImageFont.load_default()

BG=(38,45,41,255); PANEL=(47,56,51,255); LINE=(198,158,92,255); LINED=(138,108,60,255)
GOLD=(226,196,130,255); INK=(232,224,204,255); MUTED=(168,159,142,255); RED=(168,40,36,255)
TEAL=(143,184,196,255); ORANGE=(217,154,82,255)
PAPER=(238,231,210,255); INK_D=(44,40,34,255); INK_M=(110,102,88,255); BROWN=(150,90,30,255)

img = Image.new('RGBA',(W,H),BG); d = ImageDraw.Draw(img,'RGBA')
d.ellipse([24,24,100,100], outline=LINE, width=3); d.ellipse([32,32,92,92], outline=LINED, width=1)
tw = d.textlength('凌', font=font(30)); d.text((62-tw/2,44),'凌',font=font(30),fill=GOLD)

d.rounded_rectangle([116,24,W-24,68], radius=3, fill=PANEL, outline=LINE, width=2)
main=[('112,480','金库',GOLD),('+93.9','净收入',TEAL),('100','稳定度',INK),('3','军团',INK),('412','士兵',INK),('9,200','本年税收',INK)]
x=132
for val,label,col in main:
    d.text((x,34),val,font=font(16),fill=col); x += d.textlength(val,font=font(16))+6
    d.text((x,38),label,font=font(11),fill=MUTED); x += d.textlength(label,font=font(11))+40

d.rounded_rectangle([116,74,W-24,110], radius=3, fill=(43,52,47,255), outline=LINED, width=1)
sub=[('税收','9,200'),('贸易','5,400'),('垄断','2,800'),('军费','5,600'),('建筑','3,400'),('行政','1,800'),('救济','1,240'),('压力','12')]
x=132
for label,val in sub:
    d.text((x,84),label,font=font(11),fill=MUTED); x += d.textlength(label,font=font(11))+6
    col = ORANGE if label=='压力' else (GOLD if label in ('建筑','军费') else INK)
    d.text((x,82),val,font=font(13),fill=col); x += d.textlength(val,font=font(13))+26

for i,n in enumerate(['御前','仓库','经济','法令','军队','外交']):
    y = 116 + i*90; on = (n=='御前')
    d.rounded_rectangle([24,y,100,y+78], radius=3, fill=(60,70,62,255) if on else (44,52,48,255),
                        outline=GOLD if on else LINED, width=2 if on else 1)
    if on: d.rectangle([24,y+10,27,y+68], fill=RED)
    d.rounded_rectangle([44,y+12,80,y+40], radius=3, outline=LINED, width=1)
    tw2 = d.textlength(n,font=font(12)); d.text((62-tw2/2, y+50), n, font=font(12), fill=GOLD if on else MUTED)

SX0,SY0,SX1,SY1 = 116,116,W-24,H-24
d.rectangle([SX0,SY0,SX1,SY1], outline=LINE, width=3)
for cx,cy,sx,sy in ((SX0,SY0,1,1),(SX1,SY0,-1,1),(SX0,SY1,1,-1),(SX1,SY1,-1,-1)):
    d.line([(cx,cy),(cx+sx*22,cy)], fill=GOLD, width=3)
    d.line([(cx,cy),(cx,cy+sy*22)], fill=GOLD, width=3)

PX0,PY0,PX1,PY1 = SX0+18, SY0+18, SX1-18, SY1-18
d.rounded_rectangle([PX0+4,PY0+5,PX1+4,PY1+5], radius=6, fill=(0,0,0,90))
d.rounded_rectangle([PX0,PY0,PX1,PY1], radius=6, fill=PAPER, outline=(160,146,116,255), width=2)
gx=(PX0+PX1)//2
for i in range(14):
    a = int(55*(1-i/14.0)); d.line([(gx-7+i,PY0+10),(gx-7+i,PY1-10)], fill=(140,126,100,a), width=1)
d.line([gx,PY0+10,gx,PY1-10], fill=(160,146,116,220), width=1)

d.text((PX0+30,PY0+22),'御 前',font=font(26),fill=(132,30,28,255))
t='凌国 · 第 18 年 · 在位 12 年'
d.text((PX1-30-d.textlength(t,font=font(12)),PY0+34),t,font=font(12),fill=INK_M)
d.line([PX0+30,PY0+66,PX1-30,PY0+66], fill=(150,136,110,200), width=1)

def section(x,y,title,w=430):
    d.rectangle([x,y+2,x+3,y+15], fill=(168,40,36,255))
    d.text((x+10,y-1),title,font=font(15),fill=(132,30,28,255))
    d.line([x,y+22,x+w,y+22], fill=(160,146,116,180), width=1)

LX = PX0+30
# 君主书牌
d.rounded_rectangle([LX,PY0+88,LX+64,PY0+152], radius=5, fill=(228,219,196,255), outline=(150,138,110,255), width=2)
d.ellipse([LX+16,PY0+98,LX+48,PY0+130], fill=(196,176,132,255))
d.rectangle([LX+20,PY0+124,LX+44,PY0+142], fill=(120,96,60,255))
d.text((LX+78,PY0+92),'闵帝 · 闵士杰',font=font(20),fill=(132,30,28,255))
d.text((LX+78,PY0+120),'在位 12 年 · 军国主义 · 凌国',font=font(12),fill=INK_M)
d.text((LX+78,PY0+140),'换国冷却 8 年 · 金库 112,480 金',font=font(11),fill=BROWN)

section(LX, PY0+170, '本年账目', 560)
for i,(k,v,col) in enumerate([('收入','+18,620',(20,84,100,255)),('支出','-12,040',BROWN),('净额','+6,580',(140,96,20,255))]):
    y = PY0+210 + i*30
    d.text((LX,y),k,font=font(13),fill=INK_M)
    tw=d.textlength(v,font=font(18)); d.text((LX+560-tw,y-3),v,font=font(18),fill=col)
    # 点线
    x0 = LX + d.textlength(k,font=font(13)) + 10
    while x0 < LX+560-tw-12:
        d.point((x0,y+9), fill=(150,136,110,220)); x0 += 6

section(LX, PY0+310, '收支构成', 560)
left = [('税收','9,200'),('贸易','5,400'),('垄断','2,800'),('损耗','-480')]
right= [('军费','5,600'),('建筑','3,400'),('行政','1,800'),('救济','1,240')]
for i,(k,v) in enumerate(left):
    y=PY0+348+i*26
    d.text((LX,y),k,font=font(12),fill=INK_M)
    tw=d.textlength(v,font=font(13)); d.text((LX+260-tw,y-1),v,font=font(13),fill=INK_D)
for i,(k,v) in enumerate(right):
    y=PY0+348+i*26
    d.text((LX+300,y),k,font=font(12),fill=INK_M)
    tw=d.textlength(v,font=font(13)); d.text((LX+560-tw,y-1),v,font=font(13),fill=INK_D)

section(LX, PY0+470, '近期史书', 560)
for i,(yr,s) in enumerate([('第 17 年','与越国签订通商条约'),('第 16 年','颁布庆典诏令，稳定 +4'),('第 14 年','认领凌国，继承金库 3,200'),('第 11 年','麦酒垄断生效，年入 +160')]):
    y = PY0+508 + i*28
    d.text((LX,y),yr,font=font(11),fill=INK_M)
    d.text((LX+92,y),s,font=font(13),fill=INK_D)

RX = gx+30
section(RX, PY0+88, '朝局', 430)
for i,(k,v) in enumerate([('稳定度','100'),('压力','12'),('军团','3 支'),('港口城','3 座'),('待决国事','0 件')]):
    y = PY0+126 + i*28
    d.text((RX,y),k,font=font(12),fill=INK_M)
    tw=d.textlength(v,font=font(14)); d.text((RX+430-tw,y-1),v,font=font(14),fill=INK_D)

section(RX, PY0+290, '朱印诏令', 430)
for i,name in enumerate(['召见枢臣','巡视城防','颁布庆典','接见使节']):
    bx = RX + (i%2)*150; by = PY0+330 + (i//2)*104
    d.ellipse([bx+30,by,bx+118,by+88], outline=(168,40,36,255), width=3)
    d.ellipse([bx+37,by+7,bx+111,by+81], outline=(168,40,36,160), width=1)
    a,b = name[:2], name[2:]
    tw=d.textlength(a,font=font(16)); d.text((bx+74-tw/2,by+24),a,font=font(16),fill=(168,40,36,255))
    tw2=d.textlength(b,font=font(12)); d.text((bx+74-tw2/2,by+48),b,font=font(12),fill=(168,40,36,255))

section(RX, PY0+540, '治理', 430)
d.rounded_rectangle([RX,PY0+578,RX+300,PY0+622], radius=5, fill=(226,206,196,255), outline=(168,40,36,255), width=2)
d.text((RX+22,PY0+588),'退出国家扮演（需二次确认）',font=font(14),fill=(150,36,34,255))
d.text((RX,PY0+634),'退出后金库清零、国策解除，可随时重新认领',font=font(11),fill=INK_M)

d.text((PX0+30,PY1-30),'御前 · 第 18 年账册',font=font(11),fill=INK_M)
tw=d.textlength('第 1 页 / 共 6 页',font=font(11)); d.text((PX1-30-tw,PY1-30),'第 1 页 / 共 6 页',font=font(11),fill=INK_M)

img.save(OUT/'cabinet_v5_qian_preview.png')
print('OK')

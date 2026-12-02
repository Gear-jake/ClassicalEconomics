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

BG=(38,45,41,255); PANEL=(47,56,51,255); LINE=(198,158,92,255); LINED=(138,108,60,255)
GOLD=(226,196,130,255); INK=(232,224,204,255); MUTED=(168,159,142,255); RED=(168,40,36,255)
TEAL=(143,184,196,255); ORANGE=(217,154,82,255)
PAPER=(238,231,210,255); INK_D=(44,40,34,255); INK_M=(110,102,88,255); BROWN=(150,90,30,255)

img = Image.new('RGBA', (W,H), BG); d = ImageDraw.Draw(img, 'RGBA')

d.ellipse([24,24,100,100], outline=LINE, width=3)
d.ellipse([32,32,92,92], outline=LINED, width=1)
tw = d.textlength('凌', font=font(30)); d.text((62-tw/2, 44), '凌', font=font(30), fill=GOLD)

d.rounded_rectangle([116,24,W-24,68], radius=3, fill=PANEL, outline=LINE, width=2)
main = [('112,480','金库',GOLD),('+93.9','净收入',TEAL),('100','稳定度',INK),('3','军团',INK),('412','士兵',INK),('9,200','本年税收',INK)]
x = 132
for val,label,col in main:
    d.text((x, 34), val, font=font(16), fill=col)
    x += d.textlength(val, font=font(16)) + 6
    d.text((x, 38), label, font=font(11), fill=MUTED)
    x += d.textlength(label, font=font(11)) + 40

d.rounded_rectangle([116,74,W-24,110], radius=3, fill=(43,52,47,255), outline=LINED, width=1)
sub = [('税收','9,200'),('贸易','5,400'),('垄断','2,800'),('军费','5,600'),('建筑','3,400'),('行政','1,800'),('救济','1,240'),('压力','12')]
x = 132
for label,val in sub:
    d.text((x, 84), label, font=font(11), fill=MUTED); x += d.textlength(label, font=font(11)) + 6
    col = ORANGE if label=='压力' else (GOLD if label in ('建筑','军费') else INK)
    d.text((x, 82), val, font=font(13), fill=col); x += d.textlength(val, font=font(13)) + 26

# 左导航六项
navs = ['御前','仓库','经济','法令','军队','外交']
for i,n in enumerate(navs):
    y = 116 + i*90
    on = (n=='仓库')
    d.rounded_rectangle([24,y,100,y+78], radius=3, fill=(60,70,62,255) if on else (44,52,48,255),
                        outline=GOLD if on else LINED, width=2 if on else 1)
    if on: d.rectangle([24,y+10,27,y+68], fill=RED)
    d.rounded_rectangle([44,y+12,80,y+40], radius=3, outline=LINED, width=1)
    tw2 = d.textlength(n, font=font(12)); d.text((62-tw2/2, y+50), n, font=font(12), fill=GOLD if on else MUTED)

# stage
SX0,SY0,SX1,SY1 = 116,116,W-24,H-24
d.rectangle([SX0,SY0,SX1,SY1], outline=LINE, width=3)
for cx,cy,sx,sy in ((SX0,SY0,1,1),(SX1,SY0,-1,1),(SX0,SY1,1,-1),(SX1,SY1,-1,-1)):
    d.line([(cx,cy),(cx+sx*22,cy)], fill=GOLD, width=3)
    d.line([(cx,cy),(cx,cy+sy*22)], fill=GOLD, width=3)

PX0,PY0,PX1,PY1 = SX0+18, SY0+18, SX1-18, SY1-18
d.rounded_rectangle([PX0+4,PY0+5,PX1+4,PY1+5], radius=6, fill=(0,0,0,90))
d.rounded_rectangle([PX0,PY0,PX1,PY1], radius=6, fill=PAPER, outline=(160,146,116,255), width=2)
gx = (PX0+PX1)//2
for i in range(14):
    a = int(55*(1-i/14.0)); d.line([(gx-7+i,PY0+10),(gx-7+i,PY1-10)], fill=(140,126,100,a), width=1)
d.line([gx,PY0+10,gx,PY1-10], fill=(160,146,116,220), width=1)

d.text((PX0+30,PY0+22), '仓 库', font=font(26), fill=(132,30,28,255))
t = '第 18 年 · 城库 5 座 · 特产 3 种'
d.text((PX1-30-d.textlength(t,font=font(12)),PY0+34), t, font=font(12), fill=INK_M)
d.line([PX0+30,PY0+66,PX1-30,PY0+66], fill=(150,136,110,200), width=1)

def section(x,y,title,w=430):
    d.rectangle([x,y+2,x+3,y+15], fill=(168,40,36,255))
    d.text((x+10,y-1), title, font=font(15), fill=(132,30,28,255))
    d.line([x,y+22,x+w,y+22], fill=(160,146,116,180), width=1)

LX = PX0+30
section(LX, PY0+86, '城库 · 原版库存（木 / 石 / 金 / 食物）', 560)
rows = [('开封','木 1,240  石 860  金 3,420  食 512'),
        ('临安','木   980  石 640  金 2,100  食 430'),
        ('洛阳','木   720  石 410  金 1,880  食 366'),
        ('北平','木   540  石 300  金   960  食 288'),
        ('建康','木   410  石 260  金   720  食 214')]
for i,(city,line) in enumerate(rows):
    y = PY0+126 + i*34
    d.text((LX, y), city, font=font(14), fill=INK_D)
    d.text((LX+96, y+1), line, font=font(12), fill=INK_M)

section(LX, PY0+318, '特产库存（本模组）', 560)
sp = [('麦酒','1,240','单价 18'),('织物','860','单价 22'),('香料','320','单价 40')]
for i,(name,qty,price) in enumerate(sp):
    y = PY0+356 + i*32
    d.text((LX, y), name, font=font(14), fill=INK_D)
    d.text((LX+120, y+1), qty, font=font(13), fill=INK_D)
    d.text((LX+240, y+1), price, font=font(11), fill=INK_M)

section(LX, PY0+470, '可建建筑 · 资源够就立刻建（无进度条）', 560)
bl = [('粮仓','木80 石40 金120','可建'),('市集','木120 石60 金200','可建'),('诊所','木60 石120 金340','资源不足'),('工场','木200 石150 金420','可建')]
for i,(name,cost,state) in enumerate(bl):
    y = PY0+508 + i*34
    d.text((LX, y), name, font=font(13), fill=INK_D)
    d.text((LX+96, y+1), cost, font=font(11), fill=INK_M)
    col = (60,110,70,255) if state=='可建' else (150,120,110,255)
    d.text((LX+300, y+1), state, font=font(11), fill=col)
    if state=='可建':
        d.rounded_rectangle([LX+400, y-3, LX+470, y+19], radius=3, outline=(160,146,116,255), width=1)
        d.text((LX+416, y), '建造', font=font(11), fill=INK_D)

RX = gx+30
section(RX, PY0+86, '全国合计', 430)
tot = [('木','3,890'),('石','2,470'),('金','9,080'),('食物','1,810')]
for i,(k,v) in enumerate(tot):
    y = PY0+126 + i*30
    d.text((RX, y), k, font=font(13), fill=INK_M)
    tw = d.textlength(v, font=font(14)); d.text((RX+400-tw, y-1), v, font=font(14), fill=INK_D)

section(RX, PY0+270, '本城明细 · 开封', 430)
det = [('人口','42 人'),('住房','36 / 40'),('驻军','2 支'),('城墙','完好')]
for i,(k,v) in enumerate(det):
    y = PY0+310 + i*30
    d.text((RX, y), k, font=font(13), fill=INK_M)
    tw = d.textlength(v, font=font(14)); d.text((RX+400-tw, y-1), v, font=font(14), fill=INK_D)

section(RX, PY0+450, '说明', 430)
for i,t2 in enumerate(['城库数字直接读原版 city.data.storage，', '与原版城市窗口逐项一致；', '建筑消耗木/石/金，资源够立刻落地，', '没有工期与进度（原版就没有）。']):
    d.text((RX, PY0+490 + i*26), t2, font=font(11), fill=INK_M)

d.text((PX0+30,PY1-30), '仓库 · 第 18 年账册', font=font(11), fill=INK_M)
tw = d.textlength('第 2 页 / 共 6 页', font=font(11))
d.text((PX1-30-tw,PY1-30), '第 2 页 / 共 6 页', font=font(11), fill=INK_M)

img.save(OUT/'cabinet_v5_warehouse_preview.png')
print('V5_OK')

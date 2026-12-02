# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os, random

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc','C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try: return ImageFont.truetype(p, sz)
            except Exception: pass
    return ImageFont.load_default()

S, B = 512, 44
plate = Image.new('RGBA',(S,S),(0,0,0,0)); d = ImageDraw.Draw(plate,'RGBA')
for inset, col in [(0,(10,12,10,255)),(4,(46,38,24,255)),(9,(96,78,46,255)),(14,(140,114,68,255)),(19,(198,158,92,255))]:
    d.rounded_rectangle([inset,inset,S-1-inset,S-1-inset], radius=max(2,20-inset//2), outline=col, width=max(2,5-inset//4))
body = Image.new('RGBA',(S,S),(0,0,0,0)); bp = body.load()
for y in range(S):
    t = y/(S-1); base = 56 - 28*t
    for x in range(S): bp[x,y] = (int(base*0.86), int(base), int(base*0.84), 255)
mask = Image.new('L',(S,S),0)
ImageDraw.Draw(mask).rounded_rectangle([B-10,B-10,S-1-(B-10),S-1-(B-10)], radius=10, fill=255)
plate.paste(body,(0,0),mask)
d = ImageDraw.Draw(plate,'RGBA')
d.rounded_rectangle([B-10,B-10,S-1-(B-10),S-1-(B-10)], radius=10, outline=(16,20,16,255), width=2)
d.rounded_rectangle([B-6,B-6,S-1-(B-6),S-1-(B-6)], radius=9, outline=(176,142,86,255), width=1)
# 石纹：用不透明混合色，绝不留半透明像素
random.seed(7)
for _ in range(2600):
    x = random.randrange(B-6, S-B+6); y = random.randrange(B-6, S-B+6)
    base = 56 - 28*(y/(S-1))
    light = random.random() < 0.45
    k = random.randint(6,18)/100.0
    if light:
        col = (int(base*0.86*(1-k)+210*k), int(base*(1-k)+214*k), int(base*0.84*(1-k)+190*k), 255)
    else:
        col = (int(base*0.86*(1-k)), int(base*(1-k)), int(base*0.84*(1-k)), 255)
    d.point((x,y), fill=col)
for sx,sy in [(1,1),(-1,1),(1,-1),(-1,-1)]:
    ox = 30 if sx>0 else S-30; oy = 30 if sy>0 else S-30; L = 34
    d.line([(ox,oy),(ox+sx*L,oy)], fill=(226,196,130,255), width=3)
    d.line([(ox,oy),(ox,oy+sy*L)], fill=(226,196,130,255), width=3)
    d.line([(ox+sx*6,oy+sy*6),(ox+sx*(L-6),oy+sy*6)], fill=(18,22,16,255), width=1)
    d.ellipse([ox-5,oy-5,ox+5,oy+5], fill=(24,28,20,255), outline=(232,206,150,255), width=2)
    d.ellipse([ox-2,oy-2,ox+2,oy+2], fill=(246,232,182,255))
plate.save(ROOT/'GameResources'/'ui'/'panels'/'kingdom_plate_v3.png')

def nine(im,w,h,b):
    out = Image.new('RGBA',(w,h),(0,0,0,0))
    out.paste(im.crop((0,0,b,b)),(0,0)); out.paste(im.crop((im.width-b,0,im.width,b)),(w-b,0))
    out.paste(im.crop((0,im.height-b,b,im.height)),(0,h-b)); out.paste(im.crop((im.width-b,im.height-b,im.width,im.height)),(w-b,h-b))
    out.paste(im.crop((b,0,im.width-b,b)).resize((w-2*b,b),Image.NEAREST),(b,0))
    out.paste(im.crop((b,im.height-b,im.width-b,im.height)).resize((w-2*b,b),Image.NEAREST),(b,h-b))
    out.paste(im.crop((0,b,b,im.height-b)).resize((b,h-2*b),Image.NEAREST),(0,b))
    out.paste(im.crop((im.width-b,b,im.width,im.height-b)).resize((b,h-2*b),Image.NEAREST),(w-b,b))
    out.paste(im.crop((b,b,im.width-b,im.height-b)).resize((w-2*b,h-2*b),Image.NEAREST),(b,b))
    return out

W,H = 1440, 900
scene = Image.new('RGBA',(W,H),(28,54,96,255))
scene.alpha_composite(nine(plate,1240,780,B),(100,60))
d = ImageDraw.Draw(scene,'RGBA')
GOLD=(226,196,130,255); INK=(232,236,226,255); MUTED=(158,170,156,255)
d.text((W/2-56,86),'王国面板',font=font(28),fill=GOLD)
d.rounded_rectangle([140,140,1300,208],radius=5,fill=(24,36,38,255),outline=(120,132,108,255),width=1)
d.rounded_rectangle([156,152,212,196],radius=4,fill=(38,32,24,255),outline=(226,196,130,255),width=2)
d.text((236,150),'邬国',font=font(22),fill=GOLD)
d.text((236,180),'海晏河清 · 第 6 年 · 山本',font=font(12),fill=MUTED)
tiles=[('人口','28'),('军队','0'),('编制','0'),('城市','8'),('上限','5'),('领土','79'),('幸福','100'),('富足','0')]
for i,(k,v) in enumerate(tiles):
    x = 140 + i*145
    d.rounded_rectangle([x,222,x+136,290],radius=4,fill=(34,48,48,255),outline=(110,122,100,255),width=1)
    d.text((x+10,230),k,font=font(11),fill=MUTED); d.text((x+10,252),v,font=font(20),fill=GOLD if i in (3,5) else INK)
cols=[('原版国家元数据',[('建国年份','6年6月1日'),('首都','豫章'),('主体种族','Yamato'),('氏族','-'),('文化','-'),('语言','-'),('宗教','-')]),
      ('整个连通国土',[('城市','8 座'),('原版地块区','79'),('陆地区块','3,665 格'),('核心城市','豫章')]),
      ('原版统治者',[('国王','-'),('年龄','-'),('性格','-'),('在位年','0'),('领袖财富','0')])]
for ci,(title,rows) in enumerate(cols):
    x = 140 + ci*392
    d.rounded_rectangle([x,306,x+380,300+46+len(rows)*26],radius=4,fill=(28,42,44,255),outline=(110,122,100,255),width=1)
    d.text((x+12,314),title,font=font(14),fill=GOLD); d.line([x+10,340,x+370,340],fill=(150,130,90,255),width=1)
    for ri,(k,v) in enumerate(rows):
        y = 348 + ri*26
        d.text((x+12,y),k,font=font(12),fill=MUTED)
        tw = d.textlength(v,font=font(13)); d.text((x+368-tw,y-1),v,font=font(13),fill=INK)
scene.save(OUT/'kingdom_panel_new_plate_preview.png')
print('PLATE_V3_OK')

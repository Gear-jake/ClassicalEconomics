
from PIL import Image, ImageDraw, ImageFont
F="C:/Windows/Fonts/msyh.ttc"
def f(s): return ImageFont.truetype(F,s)
GOLD=(243,195,74); CYAN=(127,216,234); VALUE=(242,238,226); SOFT=(200,194,180); MUTED=(143,160,168)
NAVON=(64,107,77); NAVOFF=(46,50,58); INNER=(42,46,54); INNER2=(36,40,47)
W,H=1060,660
img=Image.new("RGB",(W+40,H+40),(14,16,20)); d=ImageDraw.Draw(img)
x0,y0=20,20
# 石质外框
d.rectangle([x0,y0,x0+W,y0+H],fill=(150,152,158))
d.rectangle([x0+3,y0+3,x0+W-3,y0+H-3],fill=(64,66,72))
d.rectangle([x0+5,y0+5,x0+W-5,y0+H-5],fill=INNER)
d.rectangle([x0+5,y0+5,x0+W-5,y0+40],fill=(52,57,66))
d.text((x0+W//2,y0+22),"王 国 面 板",font=f(16),fill=GOLD,anchor="mm")
d.line([x0+6,y0+40,x0+W-6,y0+40],fill=(90,94,102))
# 头部：盾徽 + 国名输入 + 座右铭输入 + 国王
sy=y0+50
d.rectangle([x0+16,sy,x0+66,sy+50],fill=(90,120,170),outline=(20,20,20))   # 盾徽
d.text((x0+41,sy+25),"盾",font=f(20),fill=(30,40,70),anchor="mm")
d.rectangle([x0+74,sy,x0+520,sy+24],fill=(28,31,38),outline=(80,84,92))     # 国名输入
d.text((x0+82,sy+12),"荣国  （可编辑 · 改名级联）",font=f(14),fill=(240,200,120),anchor="lm")
d.rectangle([x0+74,sy+26,x0+520,sy+48],fill=(28,31,38),outline=(80,84,92))  # 座右铭输入
d.text((x0+82,sy+37),"山河无恙，立当自强  （可编辑座右铭）",font=f(11),fill=MUTED,anchor="lm")
d.text((x0+W-20,sy+25),"洗酷新（18）",font=f(13),fill=VALUE,anchor="rm")
# 六格数据
ty=sy+56; tw=(W-32)//6
names=["人口","军队","编制","城市","上限","领土"]; vals=["89","24","6","3","6","208"]
for i,(n,v) in enumerate(zip(names,vals)):
    cx=x0+16+i*tw
    d.rectangle([cx,ty,cx+tw-4,ty+32],fill=INNER2,outline=(70,74,82))
    d.text((cx+tw//2-2,ty+8),n,font=f(10),fill=MUTED,anchor="mm")
    d.text((cx+tw//2-2,ty+23),v,font=f(14),fill=VALUE,anchor="mm")
# nav
nx,ny,nw,nh=x0+16,ty+44,96,26
for i,t in enumerate(["概览","经济","科技","政策","城市","人口","趋势"]):
    yy=ny+i*(nh+4)
    d.rectangle([nx,yy,nx+nw,yy+nh],fill=NAVON if i==0 else NAVOFF,outline=(78,82,90))
    d.text((nx+10,yy+nh//2),t,font=f(12),fill=(255,255,255) if i==0 else (210,214,220),anchor="lm")
# 三栏
cols=[nx+nw+16, nx+nw+16+305, nx+nw+16+610]
top=ny
for cx in cols: d.rectangle([cx,top,cx+290,y0+H-40],fill=INNER2,outline=(70,74,82))
def hd(ci,y,t):
    d.text((cols[ci]+10,y),t,font=f(13),fill=GOLD); return y+24
def row(ci,y,k,v,c=VALUE):
    d.text((cols[ci]+10,y),k,font=f(12),fill=SOFT)
    d.text((cols[ci]+280,y),v,font=f(12),fill=c,anchor="ra"); return y+20
ys=[top+10]*3
ys[0]=hd(0,ys[0],"国家")
for k,v in [("座右铭","山河无恙，立当自强"),("建国","1年8月4日"),("历代国王","2"),("始祖物种","human"),("疆域","3 城 · 兵 24/6"),("语言","官话 [12]")]:
    ys[0]=row(0,ys[0],k,v,CYAN if k=="座右铭" else VALUE)
ys[1]=hd(1,ys[1],"王权")
for k,v in [("国王","洗酷新（18）"),("继承者","???"),("性格","擅长外交"),("在位年","3"),("领袖财富","130"),("供奉率","50%")]:
    ys[1]=row(1,ys[1],k,v)
ys[2]=hd(2,ys[2],"科技与关系")
for k,v,c in [("时代","文艺复兴",CYAN),("节点","4 / 12",VALUE),("研究点","37",VALUE)]:
    ys[2]=row(2,ys[2],k,v,c)
d.line([cols[2]+10,ys[2]+4,cols[2]+280,ys[2]+4],fill=(243,195,74)); ys[2]+=12
ys[2]=hd(2,ys[2],"关系（可点击跳转）")
for k,v,c in [("首都","金波攸泽",CYAN),("氏族","雾岛族",CYAN),("文化","诹府 [306]",CYAN),("宗教","神祗神道 [308]",CYAN),("语言","官话",CYAN),("联盟","三国同盟",CYAN)]:
    ys[2]=row(2,ys[2],k,v,c)
img.save("_panel_preview5.png"); print("SAVED", img.size)

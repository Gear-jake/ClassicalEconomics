
from PIL import Image, ImageDraw, ImageFont
F="C:/Windows/Fonts/msyh.ttc"
def f(s): return ImageFont.truetype(F,s)
GOLD=(243,195,74); CYAN=(127,216,234); VALUE=(242,238,226); SOFT=(200,194,180); MUTED=(143,160,168)
NAVON=(64,107,77); NAVOFF=(41,43,51); INNER=(42,46,54); CELL=(36,41,49)
W,H=1080,720; PAD=14
img=Image.new("RGB",(W+40,H+40),(14,16,20)); d=ImageDraw.Draw(img)
x0,y0=20,20
d.rectangle([x0,y0,x0+W,y0+H],fill=(150,152,158))
d.rectangle([x0+3,y0+3,x0+W-3,y0+H-3],fill=(64,66,72))
d.rectangle([x0+5,y0+5,x0+W-5,y0+H-5],fill=INNER)
d.rectangle([x0+5,y0+5,x0+W-5,y0+40],fill=(52,57,66))
d.text((x0+W//2,y0+22),"王 国 面 板",font=f(16),fill=GOLD,anchor="mm")
ox,oy=x0+5+PAD,y0+5+34
pageW=W-2*PAD-10
# 头部
d.rectangle([ox,oy,ox+46,oy+46],fill=(90,120,170),outline=(20,20,20))
d.text((ox+23,oy+23),"盾",font=f(18),fill=(30,40,70),anchor="mm")
d.rectangle([ox+54,oy,ox+54+330,oy+24],fill=(24,27,33),outline=(80,84,92))
d.text((ox+60,oy+12),"荣国",font=f(14),fill=(240,200,120),anchor="lm")
d.rectangle([ox+54,oy+28,ox+54+330,oy+50],fill=(24,27,33),outline=(80,84,92))
d.text((ox+60,oy+39),"山河无恙，立当自强",font=f(11),fill=MUTED,anchor="lm")
d.rectangle([ox+400,oy,ox+444,oy+44],fill=(120,90,200),outline=(20,20,20))
d.rectangle([ox+402,oy+2,ox+442,oy+42],fill=(245,205,160))
d.ellipse([ox+412,oy+10,ox+432,oy+28],fill=(235,190,140))
d.rectangle([ox+414,oy+30,ox+430,oy+42],fill=(220,60,60))
d.text((ox+452,oy+11),"洗酷新",font=f(13),fill=VALUE,anchor="lm")
d.text((ox+452,oy+34),"年龄 18",font=f(11),fill=MUTED,anchor="lm")
# 六格
ty=oy+62; cw=pageW/6
names=["人口","军队","编制","城市","上限","领土"]; vals=["89","24","6","3","6","208"]
for i,(n,v) in enumerate(zip(names,vals)):
    cx=ox+i*cw
    d.rectangle([cx,ty,cx+cw-6,ty+34],fill=CELL,outline=(70,74,82))
    d.text((cx+cw/2-3,ty+8),n,font=f(10),fill=MUTED,anchor="mm")
    d.text((cx+cw/2-3,ty+24),v,font=f(14),fill=VALUE,anchor="mm")
# 导航
nx=ox; ny=oy+102
for i,t in enumerate(["概览","经济","科技","政策","城市","人口","趋势"]):
    yy=ny+i*28
    d.rectangle([nx,yy,nx+104,yy+26],fill=NAVON if i==0 else NAVOFF,outline=(78,82,90))
    d.text((nx+10,yy+13),t,font=f(12),fill=(255,255,255) if i==0 else (210,214,220),anchor="lm")
# 三栏
colW=(pageW-104-14-28)/3
cols=[ox+118, ox+118+colW+14, ox+118+2*(colW+14)]
def hd(ci,y,t):
    d.text((cols[ci],y),t,font=f(13),fill=GOLD); return y+24
def row(ci,y,k,v,c=VALUE):
    d.text((cols[ci],y),k,font=f(12),fill=SOFT)
    d.text((cols[ci]+colW,y),v,font=f(12),fill=c,anchor="ra"); return y+20
ys=[ny]*3
ys[0]=hd(0,ys[0],"国家")
for k,v,c in [("座右铭","山河无恙，立当自强",CYAN),("建国","1年8月4日",VALUE),("历代国王","1",VALUE),("始祖物种","human",VALUE),("疆域","3 城 · 兵 24/6",VALUE),("语言","官话 [12]",VALUE)]:
    ys[0]=row(0,ys[0],k,v,c)
ys[1]=hd(1,ys[1],"王权")
for k,v in [("国王","洗酷新（18）"),("年龄","18"),("继承者","???"),("性格","擅长外交"),("在位年","3"),("领袖财富","130"),("供奉率","50%")]:
    ys[1]=row(1,ys[1],k,v)
ys[2]=hd(2,ys[2],"经济")
for k,v,c in [("王室金库","1,240 金",GOLD),("上年收支","+0 / −0",CYAN),("财富","—",VALUE),("贫富差距","—",VALUE),("民怨","0",VALUE)]:
    ys[2]=row(2,ys[2],k,v,c)
ys[2]+=6
d.line([cols[2],ys[2],cols[2]+colW,ys[2]],fill=(243,195,74)); ys[2]+=10
ys[2]=hd(2,ys[2]+2,"关系（可点击）")
for k,v in [("首都","金波攸泽"),("氏族","雾岛族"),("文化","诹府 [306]"),("宗教","神祗神道 [308]"),("语言","官话"),("联盟","三国同盟")]:
    ys[2]=row(2,ys[2],k,v,CYAN)
img.save("_panel_preview7.png"); print("SAVED", img.size)

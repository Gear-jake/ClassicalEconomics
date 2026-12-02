
from PIL import Image, ImageDraw, ImageFont
F="C:/Windows/Fonts/msyh.ttc"
def f(s): return ImageFont.truetype(F,s)
GOLD=(242,194,74); CYAN=(127,216,234); VALUE=(242,238,226); MUTED=(143,160,168)
NAVON=(64,107,77); NAVOFF=(41,43,53); FRAME=(120,124,136); BG=(26,28,35); PANEL=(16,17,21); LINE=(74,78,90)
W,H=1060,660
img=Image.new("RGB",(W+40,H+40),PANEL); d=ImageDraw.Draw(img)
x0,y0=20,20
d.rectangle([x0,y0,x0+W,y0+H],fill=BG,outline=FRAME,width=3)
d.rectangle([x0+3,y0+3,x0+W-3,y0+40],fill=(34,36,44),outline=FRAME,width=1)
d.text((x0+W//2,y0+22),"王 国 面 板",font=f(16),fill=GOLD,anchor="mm")
d.text((x0+16,y0+52),"周防国 · 雾岛沙夜",font=f(15),fill=GOLD)
nx,ny,nw,nh=x0+16,y0+82,96,28
for i,t in enumerate(["概览","经济","科技","政策","城市"]):
    yy=ny+i*(nh+5)
    d.rectangle([nx,yy,nx+nw,yy+nh],fill=NAVON if i==0 else NAVOFF,outline=(64,66,74))
    d.text((nx+10,yy+nh//2),t,font=f(12),fill=(255,255,255) if i==0 else (207,211,218),anchor="lm")
cols=[nx+nw+18, nx+nw+18+310, nx+nw+18+620]
def hd(ci,y,t):
    d.text((cols[ci],y),t,font=f(13),fill=GOLD); return y+24
def row(ci,y,k,v,c=VALUE):
    d.text((cols[ci],y),k,font=f(12),fill=MUTED)
    d.text((cols[ci]+282,y),v,font=f(12),fill=c,anchor="ra")
    return y+21
def sep(ci,y):
    d.line([cols[ci],y+3,cols[ci]+282,y+3],fill=LINE); return y+10
ys=[y0+82,y0+82,y0+82]
ys[0]=hd(0,ys[0],"概览")
for k,v in [("国王","雾岛沙夜"),("首都","金波攸泽"),("建国","100年11月17日"),("疆域","8 城 · 兵 159/102"),("文化","诹府 [306]"),("宗教","神祗神道 [308]")]:
    ys[0]=row(0,ys[0],k,v)
ys[1]=hd(1,ys[1],"经济")
for k,v,c in [("王室金库","1,240 金",GOLD),("上年收支","+120 / −85",CYAN),("财富","3,210 · 337 人 · 人均 9.5",VALUE),("贫富差距","0.412",VALUE),("民怨","18",VALUE),("税基加成","13.0%",VALUE)]:
    ys[1]=row(1,ys[1],k,v,c)
ys[2]=hd(2,ys[2],"时代与研发")
for k,v,c in [("时代","文艺复兴",CYAN),("节点","4 / 12",VALUE),("研究点","37",VALUE)]:
    ys[2]=row(2,ys[2],k,v,c)
ys[2]=sep(2,ys[2])
ys[2]=hd(2,ys[2],"军队")
d.text((cols[2],ys[2]),"军 12 · 军 18 · 军 24",font=f(11),fill=MUTED)
img.save("_panel_preview3.png"); print("SAVED", img.size)

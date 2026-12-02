
from PIL import Image, ImageDraw, ImageFont
F="C:/Windows/Fonts/msyh.ttc"
def f(s): return ImageFont.truetype(F,s)
GOLD=(242,194,74); CYAN=(127,216,234); VALUE=(242,238,226); MUTED=(143,160,168)
GREY=(56,58,66); NAVON=(64,107,77); FRAME=(120,124,136); BG=(26,28,35); PANEL=(16,17,21)
W,H=560,860
img=Image.new("RGB",(W+40,H+40),PANEL)
d=ImageDraw.Draw(img)
x0,y0=20,20
d.rectangle([x0,y0,x0+W,y0+H],fill=BG,outline=FRAME,width=3)
d.rectangle([x0+3,y0+3,x0+W-3,y0+38],fill=(34,36,44),outline=FRAME,width=1)
d.text((x0+W//2,y0+21),"王 国 面 板",font=f(16),fill=GOLD,anchor="mm")
# nav
nx,ny=x0+14,y0+52; nw=104; nh=30
items=["概览","经济","科技","政策","城市"]
for i,t in enumerate(items):
    yy=ny+i*(nh+5)
    d.rectangle([nx,yy,nx+nw,yy+nh],fill=NAVON if i==0 else GREY,outline=(64,66,74))
    d.text((nx+12,yy+nh//2),t,font=f(12),fill=(255,255,255) if i==0 else (207,211,218),anchor="lm")
# body
bx=x0+14+nw+14
d.text((bx,y0+52),"概览",font=f(13),fill=GOLD)
y=y0+78
def row(k,v,c=VALUE):
    global y
    d.text((bx,y),k,font=f(12),fill=MUTED)
    d.text((x0+W-16,y),v,font=f(12),fill=c,anchor="ra")
    y+=21
row("国王","岛田渡芸")
row("首都","玉野府")
row("建国","185年10月4日")
row("疆域","8 城 · 兵 159/102")
d.line([bx,y+3,x0+W-16,y+3],fill=(74,78,90)); y+=10
row("王室金库","1,240 金",CYAN)
row("上年收支","+120 / −85",CYAN)
row("财富","3,210 · 337 人 · 人均 9.5")
row("贫富差距","0.412")
row("民怨","18")
row("时代","文艺复兴",CYAN)
d.line([bx,y+3,x0+W-16,y+3],fill=(74,78,90)); y+=10
d.text((bx,y),"军队：周防国 IV · 周防国 VI · 周防国 X",font=f(11),fill=MUTED)
img.save("_panel_preview2.png")
print("SAVED", img.size)

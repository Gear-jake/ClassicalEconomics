
from PIL import Image, ImageDraw, ImageFont
F="C:/Windows/Fonts/msyh.ttc"
def f(s): return ImageFont.truetype(F,s)

GOLD=(243,195,74); CYAN=(127,216,234); VALUE=(242,238,226); SOFT=(200,194,180)
MUTED=(143,160,168); NAVON=(64,107,77); NAVOFF=(46,50,58)
STONE_L=(150,152,158); STONE_D=(64,66,72); INNER=(42,46,54); INNER2=(36,40,47)
GOLD_LINE=(243,195,74,90)

W,H=1100,660

def plate(x0,y0,title):
    d=ImageDraw.Draw(img)
    # 外层石质框（斜角：左上亮、右下暗）
    d.rectangle([x0,y0,x0+W,y0+H],fill=STONE_L)
    d.rectangle([x0+3,y0+3,x0+W-3,y0+H-3],fill=STONE_D)
    d.rectangle([x0+5,y0+5,x0+W-5,y0+H-5],fill=INNER)
    # 标题带
    d.rectangle([x0+5,y0+5,x0+W-5,y0+42],fill=(52,57,66))
    d.text((x0+W//2,y0+24),title,font=f(17),fill=GOLD,anchor="mm")
    d.line([x0+6,y0+42,x0+W-6,y0+42],fill=(90,94,102))

def inner_panel(x0,y0,x1,y1):
    d.rectangle([x0,y0,x1,y1],fill=INNER2,outline=(70,74,82))

def draw_panel(ox,oy,big=False,label=""):
    plate(ox,oy,"王 国 面 板")
    d.text((ox+W//2,oy+H-22),label,font=f(11),fill=MUTED,anchor="mm")
    # 国名行
    d.text((ox+16,oy+58),"周防国 · 雾岛沙夜",font=f(16),fill=GOLD)
    # nav
    nx,ny,nw,nh=ox+16,oy+86,100,30
    for i,t in enumerate(["概览","经济","科技","政策","城市"]):
        yy=ny+i*(nh+5)
        d.rectangle([nx,yy,nx+nw,yy+nh],fill=NAVON if i==0 else NAVOFF,outline=(78,82,90))
        d.text((nx+12,yy+nh//2),t,font=f(13),fill=(255,255,255) if i==0 else (210,214,220),anchor="lm")
    # 三栏
    cols=[nx+nw+18, nx+nw+18+305, nx+nw+18+610]
    body_top=oy+86
    for cx in cols:
        inner_panel(cx, body_top, cx+288, oy+H-46)
    hsize=14 if big else 13
    lsize=13 if big else 12
    vsize=16 if big else 12
    def hd(ci,y,t):
        d.text((cols[ci]+10,y),t,font=f(hsize),fill=GOLD); return y+26
    def row(ci,y,k,v,c=VALUE):
        d.text((cols[ci]+10,y),k,font=f(lsize),fill=SOFT)
        d.text((cols[ci]+278,y),v,font=f(vsize),fill=c,anchor="ra")
        return y+(28 if big else 21)
    ys=[body_top+10]*3
    ys[0]=hd(0,ys[0],"概览")
    for k,v in [("国王","雾岛沙夜"),("首都","金波攸泽"),("建国","100年11月17日"),("疆域","8 城 · 兵 159/102"),("文化","诹府 [306]"),("宗教","神祗神道 [308]")]:
        ys[0]=row(0,ys[0],k,v)
    ys[1]=hd(1,ys[1],"经济")
    for k,v,c in [("王室金库","1,240 金",GOLD),("上年收支","+120 / −85",CYAN),("财富","3,210 · 337 人",VALUE),("人均","9.5",VALUE),("贫富差距","0.412",VALUE),("民怨","18",VALUE),("税基加成","13.0%",VALUE)]:
        ys[1]=row(1,ys[1],k,v,c)
    ys[2]=hd(2,ys[2],"时代与研发")
    for k,v,c in [("时代","文艺复兴",CYAN),("节点","4 / 12",VALUE),("研究点","37",VALUE)]:
        ys[2]=row(2,ys[2],k,v,c)
    ys[2]+=8
    d.line([cols[2]+10,ys[2],cols[2]+278,ys[2]],fill=(243,195,74))
    ys[2]=hd(2,ys[2]+8,"军队")
    d.text((cols[2]+10,ys[2]),"军 12 · 军 18 · 军 24",font=f(lsize),fill=MUTED)

img=Image.new("RGB",(W+40, H*2+70),(14,16,20)); d=ImageDraw.Draw(img)
draw_panel(20,20,False,"方案 A：WideKit 基准字号（标题13 / 正文12 / 行高22）")
draw_panel(20,20+H+40,True,"方案 B：数值放大加粗（标题14 / 正文13 / 数值16 / 行高28）")
img.save("_panel_preview4.png"); print("SAVED", img.size)

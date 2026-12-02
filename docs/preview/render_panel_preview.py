
import os, sys
from PIL import Image, ImageDraw, ImageFont

FONT = "C:/Windows/Fonts/msyh.ttc"
def f(sz):
    return ImageFont.truetype(FONT, sz)

W, H = 420, 800
GAP = 18
GOLD=(243,195,74); CYAN=(127,216,234); MUTED=(179,179,179); GREY=(143,160,168)
VALUE=(242,238,226); GREEN=(101,214,110); RED=(255,102,102); ORANGE=(233,168,91)
BG=(31,33,41); TAB=(71,75,87); TABON=(63,107,77); LINE=(74,78,90); FRAME=(107,111,122)

panels = [
 ("概览", 0),
 ("经济", 1),
 ("科技", 2),
 ("城市", 3),
]
img = Image.new("RGB", (W*4 + GAP*5, H + 2*GAP), (16,18,22))
d = ImageDraw.Draw(img)

def panel(ox, oy, active):
    d.rectangle([ox, oy, ox+W, oy+H], fill=BG, outline=FRAME, width=2)
    # title
    d.text((ox+W//2, oy+17), "王 国 面 板", font=f(15), fill=GOLD, anchor="mm")
    d.line([ox+2, oy+34, ox+W-2, oy+34], fill=FRAME, width=2)
    # tabs
    tabs = ["概览","经济","科技","城市"]
    tw = (W-24-9)//4
    for i,t in enumerate(tabs):
        tx = ox+12+i*(tw+3)
        fill = TABON if i==active else TAB
        d.rounded_rectangle([tx, oy+42, tx+tw, oy+66], radius=3, fill=fill)
        d.text((tx+tw//2, oy+54), t, font=f(12), fill=(255,255,255) if i==active else (207,211,218), anchor="mm")

def row(ox, y, k, v, vcolor=VALUE):
    d.text((ox+14, y), k, font=f(12), fill=GREY)
    d.text((ox+W-14, y), v, font=f(12), fill=vcolor, anchor="ra")
    return y+21

def hd(ox, y, t):
    d.text((ox+14, y), t, font=f(13), fill=GOLD); return y+22

def sep(ox, y):
    d.line([ox+12, y, ox+W-12, y], fill=LINE, width=1); return y+8

def note(ox, y, t, color=GREY, size=10):
    d.text((ox+14, y), t, font=f(size), fill=color); return y+16

# 概览
ox, oy = GAP, GAP
panel(ox, oy, 0)
y = oy+82
y = hd(ox, y, "丹波国")
y = row(ox, y, "国王", "岛田渡芸")
y = row(ox, y, "建国", "185年10月4日")
y = row(ox, y, "疆域", "城市 1 · 兵 10/13")
y = sep(ox, y)
y = row(ox, y, "王室金库", "0 金", CYAN)
y = row(ox, y, "上年收支", "+0 / −0")
y = row(ox, y, "财富 · 兵 · 人均", "2,772 · 10 · 36.0")
y = row(ox, y, "贫富差距", "0.746", RED)
y = row(ox, y, "民怨", "12", ORANGE)
y = sep(ox, y)
y = row(ox, y, "军队", "1 支 · 共 10 人：丹波国 V")
y = row(ox, y, "政治", "外交大修")
y = sep(ox, y)
y = hd(ox, y, "总规划")
y = row(ox, y, "持续政策档位", "2 / 3")
y = row(ox, y, "减税刺激", "未启用", GREY)
y = row(ox, y, "加税充实", "未启用", GREY)
y = row(ox, y, "济贫院", "未启用", GREY)

# 经济
ox2 = GAP*2 + W
panel(ox2, oy, 1)
y = oy+82
y = hd(ox2, y, "丹波国")
y = sep(ox2, y)
y = hd(ox2, y, "趋势")
d.rectangle([ox2+14, y, ox2+W-14, y+92], fill=(26,29,36))
pts1=[(ox2+20,y+72),(ox2+60,y+66),(ox2+100,y+58),(ox2+140,y+60),(ox2+180,y+48),(ox2+220,y+44),(ox2+260,y+34),(ox2+300,y+30),(ox2+340,y+22),(ox2+380,y+16)]
pts2=[(ox2+20,y+82),(ox2+60,y+78),(ox2+100,y+74),(ox2+140,y+70),(ox2+180,y+66),(ox2+220,y+60),(ox2+260,y+56),(ox2+300,y+50),(ox2+340,y+44),(ox2+380,y+38)]
d.line(pts1, fill=CYAN, width=2); d.line(pts2, fill=GOLD, width=1)
d.text((ox2+20,y+6), "GDP（青）· 人均（金）", font=f(10), fill=GREY)
y += 100
y = hd(ox2, y, "特产分布")
y = note(ox2, y, "商品 · 需求城 · 供给城 · 库存 · 满足率 · 价格")
cols=[14,120,190,250,300,360]
for hx,t in zip(cols,["商品","需求城","供给城","库存","满足","价格"]):
    d.text((ox2+hx, y), t, font=f(10), fill=GREY)
y += 15
d.line([ox2+12,y,ox2+W-12,y], fill=LINE); y+=4
for name,a,b,c,e,pr in [("毛皮","1","0","0","0%","12"),("药材","1","0","0","0%","14"),("蜜","1","0","0","0%","6"),
                        ("铁器","1","0","0","0%","15"),("陶器","1","0","0","0%","10"),("香料","1","0","0","0%","20"),
                        ("织物","1","0","0","0%","12"),("麦酒","0","0","0","100%","8")]:
    for hx,t in zip(cols,[name,a,b,c,e,pr]):
        d.text((ox2+hx,y), t, font=f(10), fill=(207,211,218))
    y += 15
    d.line([ox2+12,y-3,ox2+W-12,y-3], fill=(43,46,54))
y = note(ox2, y+4, "本页只读展示，不写入任何游戏状态")

# 科技
ox3 = GAP*3 + W*2
panel(ox3, oy, 2)
y = oy+82
y = hd(ox3, y, "时代与研发")
y = row(ox3, y, "时代", "文艺复兴 · 节点 4/12 · 研究点 37", CYAN)
y = sep(ox3, y)
y = row(ox3, y, "实业", "2/4 → 分工生产（97 点）")
y = row(ox3, y, "财计", "1/4 → 银号汇兑（44 点）")
y = row(ox3, y, "军备", "3/4 → 线列战术（213 点）")
y = sep(ox3, y)
y = note(ox3, y, "研发与解锁在 内阁（K）→ 时代 页操作")

# 城市
ox4 = GAP*4 + W*3
panel(ox4, oy, 3)
y = oy+82
y = hd(ox4, y, "城市一览（人口 · 金库 · 特产）")
d.text((ox4+14, y), "★ 玉野府 · 79 人 · 0 金 · 毛皮", font=f(12), fill=GOLD); y+=22
for t in ["松本城 · 42 人 · 120 金 · 药材","萩藩 · 28 人 · 60 金 · 蜜","出石藩 · 19 人 · 15 金 · 铁器"]:
    d.text((ox4+14, y), t, font=f(12), fill=MUTED); y+=21
y = sep(ox4, y)
y = note(ox4, y, "首都带 ★；数据取自 CityTreasury / CityEconomy / SpecialtyCatalog")

out = "_panel_preview.png"   # 写到仓库根（沙箱可创建新文件；子目录由高权限工具创建，进程写不进去）
_dir = os.path.dirname(out)
if _dir:
    os.makedirs(_dir, exist_ok=True)
img.save(out)
print("SAVED", out, img.size)

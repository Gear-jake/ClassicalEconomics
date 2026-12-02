from PIL import Image, ImageDraw, ImageFont
import math, os
W,H,S=1600,1000,2
im=Image.new('RGB',(W*S,H*S),(13,24,31)); d=ImageDraw.Draw(im)
C={
 'sea':'#122534','sea2':'#1a3340','sea3':'#25414a','land':'#536047','land2':'#6c7650','land3':'#3b4939',
 'frame':'#82795d','frame2':'#b09c67','panel':'#414737','panel2':'#353c31','panel3':'#2c332d','raised':'#525643',
 'gold':'#e7b953','gold2':'#f3d88a','cream':'#eee5c7','muted':'#b9b49a','blue':'#7bb4c4','green':'#83bd72','red':'#d77d67','line':'#77745b','shadow':'#09121a'
}
def box(x,y,w,h,fill,outline=None,width=1,r=0):
    xy=(int(x*S),int(y*S),int((x+w)*S),int((y+h)*S))
    if r: d.rounded_rectangle(xy,r*S,fill=fill,outline=outline,width=max(1,width*S) if outline else 1)
    else: d.rectangle(xy,fill=fill,outline=outline,width=max(1,width*S) if outline else 1)
def line(points,fill,width=1): d.line([(int(x*S),int(y*S)) for x,y in points],fill=fill,width=max(1,width*S),joint='curve')
def poly(points,fill,outline=None,width=1):
    pts=[(int(x*S),int(y*S)) for x,y in points];d.polygon(pts,fill=fill)
    if outline:d.line(pts+[pts[0]],fill=outline,width=width*S,joint='curve')
def font(n,bold=False):
    paths=[r'C:\Windows\Fonts\msyhbd.ttc',r'C:\Windows\Fonts\msyh.ttc',r'C:\Windows\Fonts\simhei.ttf'] if bold else [r'C:\Windows\Fonts\msyh.ttc',r'C:\Windows\Fonts\simsun.ttc']
    for p in paths:
        try:return ImageFont.truetype(p,n*S)
        except:pass
    return ImageFont.load_default()
F={s:font(s,True) for s in range(8,31)}
N={s:font(s,False) for s in range(8,31)}
def text(x,y,t,size=12,color=None,bold=False,anchor=None,stroke=0):
    d.text((int(x*S),int(y*S)),str(t),font=(F if bold else N)[size],fill=color or C['cream'],anchor=anchor,stroke_width=stroke*S,stroke_fill=C['shadow'] if stroke else None)
def pixel_border(x,y,w,h):
    box(x,y,w,h,C['panel'],C['frame'],2)
    box(x+3,y+3,w-6,h-6,C['panel'],C['frame2'],1)
    # stepped corner studs, echoing the game's stone panels
    for xx in [x+8,x+w-16]:
        for yy in [y+8,y+h-16]:
            box(xx,yy,7,7,C['gold'],C['frame'],1)
def card(x,y,w,h,title,tag=None):
    box(x+2,y+3,w,h,C['shadow']);box(x,y,w,h,C['panel2'],C['frame'],1,r=2)
    box(x+3,y+3,w-6,29,C['raised']);box(x+3,y+31,w-6,h-34,C['panel3'])
    text(x+14,y+8,title,13,C['gold2'],True)
    if tag:text(x+w-12,y+10,tag,9,C['muted'],False,anchor='ra')
    line([(x+8,y+32),(x+w-8,y+32)],C['frame2'],1)
def icon(x,y,color,label):
    box(x,y,24,24,C['panel'],C['frame'],1)
    # simple pixel glyphs, deliberately legible at game UI scale
    if label=='crown':
        poly([(x+4,y+16),(x+3,y+7),(x+8,y+11),(x+12,y+4),(x+16,y+11),(x+21,y+7),(x+20,y+16)],color)
        box(x+5,y+18,14,2,C['gold2'])
    elif label=='coin':
        d.ellipse((int((x+5)*S),int((y+5)*S),int((x+19)*S),int((y+19)*S)),fill=color,outline=C['gold2'],width=1*S);text(x+12,y+7,'$',9,C['panel3'],True,anchor='ma')
    elif label=='city':
        box(x+4,y+10,16,10,color);box(x+7,y+6,4,4,color);box(x+14,y+4,4,6,color);box(x+8,y+14,3,3,C['panel3']);box(x+14,y+13,3,3,C['panel3'])
    elif label=='people':
        d.ellipse((int((x+8)*S),int((y+4)*S),int((x+15)*S),int((y+11)*S)),fill=color);box(x+6,y+12,12,8,color)
    else: box(x+6,y+6,12,12,color)
def metric(x,y,w,label,value,delta,color,ic):
    card(x,y,w,88,'')
    icon(x+12,y+14,color,ic);text(x+45,y+12,label,10,C['muted'])
    text(x+13,y+43,value,22,C['cream'],True)
    text(x+w-12,y+59,delta,10,color,True,anchor='ra')
def button(x,y,w,label,active=False):
    fill='#514b35' if active else '#343a31';edge=C['gold'] if active else C['frame']
    box(x,y,w,36,fill,edge,1,r=2)
    if active:box(x+2,y+2,w-4,3,C['gold'])
    text(x+w/2,y+10,label,12,C['gold2'] if active else C['muted'],True,anchor='ma')
def bar(x,y,w,h,parts):
    xx=x
    for val,color,label in parts:
        ww=w*val
        box(xx,y,ww,h,color)
        if ww>28:text(xx+ww/2,y+2,label,9,C['panel3'],True,anchor='ma')
        xx+=ww
    box(x,y,w,h,None,C['frame'],1)
# broad deep-water backdrop with a quiet pixel-world silhouette
for yy in range(H*S):
    t=yy/(H*S)
    c1=(18,35,47);c2=(28,47,49);c=tuple(int(c1[i]*(1-t)+c2[i]*t) for i in range(3))
    d.line([(0,yy),(W*S,yy)],fill=c)
sea=Image.new('RGBA',(W*S,H*S),(0,0,0,0));sd=ImageDraw.Draw(sea)
for pts in [[(0,80),(210,61),(255,119),(215,180),(95,205),(0,174)],[(1450,58),(1600,50),(1600,230),(1532,215),(1490,152)],[(0,865),(165,835),(265,906),(170,1000),(0,1000)],[(1440,842),(1600,805),(1600,1000),(1480,1000)]]:
    sd.polygon([(int(x*S),int(y*S)) for x,y in pts],fill=(72,91,66,90))
for x in range(0,W,26):line([(x,0),(x,H)],(55,76,67),1)
for y in range(0,H,26):line([(0,y),(W,y)],(55,76,67),1)
im=Image.alpha_composite(im.convert('RGBA'),sea).convert('RGB');d=ImageDraw.Draw(im)
# outer stone frame and recessed panel
pixel_border(42,28,1516,944);box(51,37,1498,926,'#252d29',C['shadow'],2);box(58,44,1484,912,C['panel'],C['frame'],2)
# top title rail
box(70,55,1460,78,'#394132',C['frame'],1)
# shield emblem
poly([(92,68),(126,68),(126,94),(109,116),(92,94)],'#a34532',C['gold2'],1);poly([(100,74),(118,74),(118,91),(109,101),(100,91)],'#d6ad51');box(105,80,8,15,'#386247');text(145,64,'王国档案',12,C['muted'],True);text(145,81,'齐国',26,C['gold2'],True);text(245,91,'国王：齐宣王  ·  首都：临淄  ·  建国第 128 年',12,C['cream'])
text(1406,68,'世界第 132 年',12,C['gold2'],True,anchor='ra');text(1406,91,'示例数据 · 面板草案 v1',9,C['muted'],anchor='ra');button(1470,73,37,'×',False)
# Vertical options rail, in the native panel language.
card(76,145,178,615,'王国选项','竖排导航')
nav_items=['概览','财政','城市','人口','政策','军事','外交','科技','趋势','模组扩展']
for i,name in enumerate(nav_items):
    yy=181+i*51
    button(90,yy,150,name,i==0)
    if i==0: box(92,yy+2,4,32,C['gold'])
# Five overview metrics stay on one line beside the vertical rail.
metric_x=[278,526,774,1022,1270];metric_w=240
metrics=[('总人口','12,480','年增 +3.2%',C['blue'],'people'),('王国 GDP','86.2k','年增 +5.4%',C['gold'],'coin'),('王室金库','14.8k','净增 +1.2k',C['gold2'],'coin'),('国家稳定','78%','平稳',C['green'],'people'),('科技阶段','文艺复兴 II','3 / 12 节点',C['blue'],'city')]
for x,m in zip(metric_x,metrics):metric(x,193,metric_w,*m)
# Left: compact territory map and wider stat rail.
card(276,294,390,246,'疆域与人口','连通领土')
box(291,338,170,181,'#172b31',C['line'],1)
poly([(302,403),(317,382),(339,379),(350,358),(377,363),(390,379),(420,384),(448,405),(432,425),(440,449),(414,466),(405,494),(379,488),(366,468),(344,465),(335,444),(314,446),(303,426)],'#606d4b',C['gold'],1)
poly([(321,400),(342,382),(365,378),(386,389),(383,415),(362,422),(342,411),(326,423)],'#7b8655')
poly([(365,436),(393,421),(423,428),(432,448),(411,464),(388,460),(376,479),(357,460)],'#4e6046')
for px,py,cap in [(348,394,True),(422,433,False),(403,464,False),(416,402,False),(326,431,False)]:
    if cap:icon(px-8,py-9,C['gold'],'crown')
    else:d.ellipse((int((px-4)*S),int((py-4)*S),int((px+4)*S),int((py+4)*S)),fill=C['cream'],outline=C['panel3'],width=1*S)
text(476,350,'领土概况',10,C['gold2'],True)
for i,(a,b) in enumerate([('连通陆块','1 个主陆块'),('城镇','18 座'),('本国土地','2,640 区块'),('首都覆盖','临淄 · 核心区')]):
    yy=378+i*31;text(476,yy,a,9,C['muted']);text(650,yy,b,9,C['cream'],True,anchor='ra');line([(476,yy+23),(650,yy+23)],'#4c5545',1)
card(276,552,390,208,'人口阶层','总计 12,480')
bar(294,604,354,25,[(.06,C['gold'],'贵族'),(.24,C['blue'],'市民'),(.63,'#7e9b56','平民'),(.07,'#847a68','士兵')])
for i,(lab,val,col) in enumerate([('贵族','748',C['gold']),('市民','2,995',C['blue']),('平民','7,862','#9bb66c'),('士兵','875','#c0b39a')]):
    xx=296+(i%2)*172;yy=648+(i//2)*42;box(xx,yy,8,8,col);text(xx+15,yy-2,lab,9,C['muted']);text(xx+150,yy-2,val,10,C['cream'],True,anchor='ra')
# center finance and city table
card(678,294,390,246,'年度财政流向','过去 12 个月')
for i,(lab,val,col) in enumerate([('税收收入','+4,280',C['green']),('贸易与产业','+3,140',C['green']),('军费与治安','−1,420',C['red']),('行政与民生','−1,180',C['red']),('年度净结余','+4,820',C['gold2'])]):
    yy=344+i*36;icon(696,yy,C['gold'] if i==4 else col,'coin');text(730,yy+2,lab,10,C['cream'],i==4);text(1050,yy+2,val,11,col,True,anchor='ra');line([(730,yy+30),(1050,yy+30)],'#4c5545',1)
card(678,552,390,208,'核心城市','按人口排序')
for x,lab in [(696,'城市'),(882,'人口'),(961,'税率'),(1050,'增长')]:text(x,590,lab,8,C['muted'],True,anchor='ra' if x>696 else None)
for i,(name,pop,tax,growth) in enumerate([('临淄 · 首都','2,840','18%','+4.1%'),('青州','1,930','16%','+3.5%'),('平原','1,480','15%','+2.8%')]):
    yy=614+i*40
    if i%2==0:box(694,yy-3,358,34,'#3c4436')
    icon(696,yy,C['gold'] if i==0 else C['blue'],'city');text(728,yy+2,name,9,C['cream'],i==0);text(891,yy+2,pop,9,C['cream'],True,anchor='ra');text(970,yy+2,tax,9,C['gold2'],anchor='ra');text(1050,yy+2,growth,9,C['green'],anchor='ra')
# right ruler, government and extension interface slot
card(1082,294,442,154,'统治核心','原版人物数据')
box(1100,340,64,78,'#6b6348',C['frame2'],1);icon(1120,365,C['gold'],'crown');text(1178,344,'齐宣王',17,C['cream'],True);text(1178,373,'国王 · 41 岁',10,C['muted']);text(1178,395,'继承人：齐太子',10,C['blue']);text(1505,420,'民心 78%',10,C['green'],True,anchor='ra')
card(1082,460,442,136,'外交与政策','关系摘要')
text(1100,505,'盟约',10,C['muted']);text(1498,505,'1 项有效 · 0 项违约',10,C['cream'],anchor='ra');text(1100,535,'附属国',10,C['muted']);text(1498,535,'2 个 · 贡赋 8%',10,C['cream'],anchor='ra');text(1100,565,'国家方针',10,C['muted']);text(1498,565,'扩建港口 · 稳定内政',10,C['gold2'],anchor='ra')
card(1082,608,442,152,'模组扩展接口','草案占位')
text(1100,650,'已登记扩展页',10,C['muted']);button(1100,675,122,'贸易扩展',False);button(1232,675,122,'军事扩展',False);button(1364,675,142,'外交扩展 +',True);text(1100,728,'由模组登记页签 / 首页卡片；未接入时不显示。',9,C['muted'])
# full-width trend strip
card(276,778,1248,136,'国家趋势','近 8 年 · 示例数据')
# chart grid
for yv in [822,844,866,888]:line([(478,yv),(1495,yv)],'#4c5545',1)
for xv in range(500,1490,124):line([(xv,815),(xv,894)],'#3a443a',1)
# three rising traces
xs=[500,620,740,860,980,1100,1220,1340,1470]
series=[([872,867,864,856,850,842,833,825,818],C['gold']),([884,878,876,870,861,854,846,839,831],C['blue']),([878,881,868,870,857,861,844,848,837],C['green'])]
for ys,col in series:
    line(list(zip(xs,ys)),col,2)
    for x,y in zip(xs,ys):d.ellipse((int((x-3)*S),int((y-3)*S),int((x+3)*S),int((y+3)*S)),fill=col)
for i,lbl in enumerate([('GDP',C['gold']),('人口',C['blue']),('国库',C['green'])]):
    x=294+i*72;box(x,813,9,6,lbl[1]);text(x+14,808,lbl[0],9,C['muted'])
# footer: source labeling and draft boundary
text(276,926,'古典经济学 · 王国总览草案',9,C['muted']);text(1514,926,'示例数据，仅演示信息层级与视觉布局',9,C['muted'],anchor='ra')
# downsample for clean, crisp pixel-inspired artwork
im=im.resize((W,H),Image.Resampling.LANCZOS)
out='E:/code/new/工程/wb/ClassicalEconomics/docs/王国大面板原版风格预览_竖排导航.png'
im.save(out,optimize=True)
print('PREVIEW_OK',out,im.size)
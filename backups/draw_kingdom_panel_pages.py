from PIL import Image, ImageDraw, ImageFont
import os
BASE='E:/code/new/工程/wb/ClassicalEconomics/docs/王国大面板原版风格预览_竖排导航.png'
OUT='E:/code/new/工程/wb/ClassicalEconomics/docs'
PANEL='#2c332d'; CARD='#353c31'; RAISED='#525643'; EDGE='#82795d'; GOLD='#e7b953'; GOLD2='#f3d88a'; CREAM='#eee5c7'; MUTED='#b9b49a'; BLUE='#7bb4c4'; GREEN='#83bd72'; RED='#d77d67'; LINE='#77745b'; DARK='#172b31'
try: FONT='C:/Windows/Fonts/msyh.ttc'; BOLD='C:/Windows/Fonts/msyhbd.ttc'
except: FONT=BOLD=None

def make_draw(page,title):
    im=Image.open(BASE).convert('RGB');d=ImageDraw.Draw(im)
    def f(size,bold=False):
        path=BOLD if bold else FONT
        try:return ImageFont.truetype(path,size)
        except:return ImageFont.load_default()
    def rect(x,y,w,h,fill,outline=None,width=1):
        d.rectangle((x,y,x+w,y+h),fill=fill,outline=outline,width=width)
    def txt(x,y,s,size=12,color=CREAM,bold=False,anchor=None):d.text((x,y),str(s),font=f(size,bold),fill=color,anchor=anchor)
    def line(x1,y1,x2,y2,color=LINE,width=1):d.line((x1,y1,x2,y2),fill=color,width=width)
    def card(x,y,w,h,name,meta=''):
        rect(x+2,y+3,w,h,'#09121a');rect(x,y,w,h,CARD,EDGE,1);rect(x+2,y+2,w-4,29,RAISED)
        txt(x+13,y+7,name,13,GOLD2,True)
        if meta:txt(x+w-12,y+10,meta,9,MUTED,False,'ra')
        line(x+8,y+32,x+w-8,y+32,GOLD,1)
    def row(x,y,w,label,value,color=CREAM,sub=None):
        if isinstance(color,str) and not color.startswith('#'):
            sub=color;color=CREAM
        txt(x,y,label,10,MUTED);txt(x+w,y,value,11,color,True,'ra')
        if sub:txt(x+5,y+18,sub,8,MUTED)
        line(x,y+29,x+w,y+29,'#4c5545',1)
    def bar(x,y,w,h,items):
        xx=x
        for val,col,label in items:
            ww=int(w*val);rect(xx,y,ww,h,col)
            if ww>35:txt(xx+ww//2,y+2,label,8,'#20281f',True,'ma')
            xx+=ww
        rect(x,y,w,h,None,EDGE,1)
    def chart(x,y,w,h,series,legend):
        for n in range(1,5):line(x,y+h*n/5,x+w,y+h*n/5,'#465044',1)
        for n in range(1,8):line(x+w*n/8,y,x+w*n/8,y+h,'#3b443a',1)
        for idx,(vals,col) in enumerate(series):
            pts=[]
            for i,v in enumerate(vals):pts.append((x+i*w/(len(vals)-1),y+h-(v-min(vals))/(max(vals)-min(vals) or 1)*h))
            line(*pts[0],*pts[1],col,2)
            for a,b in zip(pts[1:],pts[2:]):line(*a,*b,col,2)
            for a,b in pts: d.ellipse((a-3,b-3,a+3,b+3),fill=col)
            txt(x+idx*90,y-18,legend[idx],8,col,True)
    # Clear only the content area. Keep original-style frame, header and KPI strip.
    rect(266,286,1262,638,PANEL,EDGE,1)
    # Redraw vertical navigation with the selected tab.
    rect(70,140,188,627,PANEL,EDGE,1);rect(73,143,182,621,CARD,EDGE,1)
    txt(88,151,'王国选项',11,GOLD2,True);txt(241,153,'竖排导航',8,MUTED,False,'ra')
    names=['概览','财政','城市','人口','政策','军事','外交','科技','趋势','模组扩展']
    for i,n in enumerate(names):
        yy=181+i*51;active=n==page
        rect(90,yy,150,36,'#514b35' if active else '#343a31',GOLD if active else EDGE,1)
        if active:rect(92,yy+2,4,32,GOLD)
        txt(165,yy+10,n,11,GOLD2 if active else MUTED,True,'ma')
    txt(292,298,title,18,GOLD2,True);txt(1506,306,'国家档案 / 示例数据',9,MUTED,False,'ra')
    return im,d,rect,txt,line,card,row,bar,chart

pages=['概览','财政','城市','人口','政策','军事','外交','科技','趋势','模组扩展']
files=[]
for page in pages:
    if page=='概览':
        path=OUT+'/王国面板预览_概览.png';Image.open(BASE).convert('RGB').save(path);files.append(path);continue
    im,d,rect,txt,line,card,row,bar,chart=make_draw(page,page+'总览')
    if page=='财政':
        card(292,335,390,310,'收入账本','本年度')
        for i,(a,b,c) in enumerate([('本地税收','4,280',GREEN),('贸易关税','1,160',GREEN),('产业收益','2,340',GREEN),('附属贡赋','840',GREEN),('总收入','8,620',GOLD2)]):row(312,380+i*45,350,a,b,c)
        card(696,335,390,310,'支出预算','本年度')
        for i,(a,b,c) in enumerate([('军队维护','1,420',RED),('行政运行','830',RED),('公共建设','1,180',RED),('赈济与治安','370',RED),('总支出','3,800',GOLD2)]):row(716,380+i*45,350,a,b,c)
        card(1100,335,408,310,'资金分布','账户快照')
        for i,(a,b,c) in enumerate([('王国金库','14,820',GOLD2),('城市金库','3,291',CREAM),('居民钱包','62,115',CREAM),('玩家持有','0',MUTED)]):row(1120,380+i*48,368,a,b,c)
        card(292,660,1216,220,'收支与余额趋势','近 8 年 · 示例')
        chart(390,718,1070,115,[([20,24,27,31,35,38,44,51],GOLD),([46,43,47,50,52,56,55,62],BLUE),([18,21,23,27,28,31,35,40],GREEN)],['国库','GDP','贸易'])
    elif page=='城市':
        card(292,335,390,545,'领土分布','18 座城市')
        rect(310,380,354,360,DARK,EDGE,1)
        d.polygon([(334,530),(360,449),(411,422),(455,443),(474,403),(523,432),(565,462),(624,486),(636,547),(608,586),(617,637),(560,673),(507,656),(480,612),(430,630),(390,596)],fill='#586849',outline=GOLD)
        for i,(x,y) in enumerate([(365,500),(430,465),(510,473),(570,525),(535,590),(440,570),(590,624)]):
            d.ellipse((x-5,y-5,x+5,y+5),fill=GOLD if i==0 else CREAM,outline='#17231b')
        txt(316,751,'首都 1 · 连通区 3 · 附属城市 2',9,MUTED)
        card(696,335,812,545,'城市名册','按人口排序')
        for x,l in [(714,'城市'),(1024,'人口'),(1120,'控制'),(1225,'税率'),(1350,'GDP'),(1485,'年变化')]:txt(x,378,l,9,MUTED,True,'ra' if x>714 else None)
        rows=[('临淄 · 首都','2,840','100%','18%','12.4k','+4.1%'),('青州','1,930','82%','16%','8.1k','+3.5%'),('平原','1,480','76%','15%','6.7k','+2.8%'),('北海','1,220','68%','14%','5.9k','+1.9%'),('即墨','960','61%','13%','4.1k','+1.2%'),('东莱','840','54%','12%','3.8k','+0.8%'),('胶东','710','49%','12%','3.0k','+0.5%'),('更多城市…','11 座','','','','')]
        for i,r in enumerate(rows):
            yy=405+i*54
            if i%2==0:rect(710,yy-3,780,45,'#3c4436')
            for j,v in enumerate(r):txt([720,1024,1120,1225,1350,1485][j],yy+8,v,9,GOLD2 if j==0 and i==0 else (GREEN if j==5 else CREAM),j==0,'ra' if j else None)
    elif page=='人口':
        card(292,335,590,255,'阶层构成','共 12,480 人')
        bar(314,386,546,35,[(.06,GOLD,'贵族'),(.24,BLUE,'市民'),(.63,'#7e9b56','平民'),(.07,'#847a68','士兵')])
        for i,(a,b,c) in enumerate([('贵族','748 · 6%',GOLD),('市民','2,995 · 24%',BLUE),('平民','7,862 · 63%','#9bb66c'),('士兵','875 · 7%','#c0b39a')]):row(316,444+i*32,540,a,b,c)
        card(896,335,612,255,'年龄与职业','统计口径示例')
        for i,(a,b,c) in enumerate([('成年劳动人口','7,412','59%'),('儿童与青少年','3,186','26%'),('老年人口','1,882','15%'),('农民 / 工匠 / 商人','4,820 / 1,340 / 690','主要职业')]):row(920,382+i*43,560,a,b,c)
        card(292,605,590,275,'财富分布','财富与迁徙')
        chart(330,670,500,142,[([16,18,20,24,26,30,34,39],GOLD),([70,66,63,59,56,54,50,46],BLUE)],['人均财富','流出人口'])
        card(896,605,612,275,'地区差异','城市人口密度')
        for i,(a,b,c) in enumerate([('首都圈','4,240','34%'),('东部沿海','3,110','25%'),('中部平原','2,890','23%'),('边境与附属','2,240','18%')]):row(922,658+i*48,560,a,b,c)
        bar(922,844,560,18,[(.34,GOLD,''),(.25,BLUE,''),(.23,GREEN,''),(.18,'#82755e','')])
    elif page=='政策':
        cards=[(292,'财政与税制',[('本地税率','15%','中档'),('贡赋比例','8%','稳定'),('国库储备','偏高','安全线')]),(696,'内政治理',[('行政效率','76','良好'),('公共建设','进行中','3 项'),('治安维护','正常','巡逻覆盖')]),(1100,'经济方向',[('贸易路线','沿海优先','2 条'),('产业结构','农业 / 商业','示例'),('制度状态','已登记','查看政策')])]
        for x,title,rows in cards:
            card(x,335,390,545,title,'政策快照')
            for i,(a,b,c) in enumerate(rows):
                yy=390+i*104;row(x+20,yy,350,a,b,GOLD2);txt(x+22,yy+37,c,9,MUTED);rect(x+22,yy+60,346,27,'#3d4537',EDGE,1);txt(x+34,yy+65,'查看 / 调整',9,CREAM,True)
    elif page=='军事':
        card(292,335,390,545,'军力概览','示例快照')
        for i,(a,b,c) in enumerate([('总兵力','2,460','+3.8%'),('驻城守军','920','18 城'),('远征军团','4 支','在途 1'),('维护压力','中','按年更新'),('将领','6 名','查看名册')]):row(316,382+i*68,350,a,b,c)
        card(696,335,390,545,'兵种构成','当前估算')
        for i,(a,b,c) in enumerate([('步兵','1,420','58%'),('弓手','560','23%'),('骑兵','310','13%'),('其他','170','6%')]):row(720,390+i*66,342,a,b,c)
        bar(720,668,342,26,[(.58,GOLD,''),(.23,BLUE,''),(.13,GREEN,''),(.06,RED,'')])
        card(1100,335,408,545,'边境与维护','战备')
        for i,(a,b,c) in enumerate([('边境哨点','8','覆盖 6 城'),('军费预算','1,420','年度'),('装备来源','本国 / 贸易','示例'),('军事政策','2 项','查看详情')]):row(1122,390+i*72,364,a,b,c)
    elif page=='外交':
        card(292,335,590,545,'外交关系','当前国家')
        for i,(a,b,c) in enumerate([('盟约','青州联盟','有效'),('附庸','2 个','贡赋 8%'),('贸易协定','3 项','2 条路线'),('战争状态','无','和平'),('关系事件','1 项','最近 5 年')]):row(318,382+i*74,540,a,b,c)
        card(896,335,612,545,'条约与对象','打开原版对象面板')
        for i,(a,b,c) in enumerate([('青州','盟友','同盟关系'),('平原','附属','年度贡赋'),('北海','贸易伙伴','路线活跃'),('邻国势力','中立','可查看关系')]):row(920,392+i*82,560,a,b,c)
    elif page=='科技':
        card(292,335,390,545,'实业','阶段 II · 示例')
        card(696,335,390,545,'财计','阶段 II · 示例')
        card(1100,335,408,545,'军备','阶段 I · 示例')
        for x,branch,active in [(292,'作坊 → 分工生产',2),(696,'簿记 → 银号汇兑',2),(1100,'常备军制 → 棱堡工事',1)]:
            for i in range(4):
                yy=390+i*104;done=i<active;col=GOLD if done else '#666958';rect(x+23,yy,344,72,'#46503d' if done else '#30372f',col,1);txt(x+40,yy+12,f'阶 {i+1}',10,col,True);txt(x+90,yy+12,['基础制度','专业体系','扩展体系','成熟体系'][i],10,CREAM if done else MUTED);txt(x+40,yy+42,'已解锁' if done else '研发中 / 待解锁',8,GREEN if done else MUTED)
    elif page=='趋势':
        card(292,335,1216,310,'国势趋势','8 年窗口 · 示例')
        chart(340,395,1110,206,[([22,24,27,29,34,38,44,51],GOLD),([41,43,47,49,53,58,61,68],BLUE),([18,20,22,26,28,31,35,40],GREEN)],['GDP','人口','王国金库'])
        card(292,660,1216,220,'关键年份','事件与转折')
        for i,(a,b,c) in enumerate([('第 125 年','沿海贸易增长','+12%'),('第 128 年','完成首都建设','临淄'),('第 131 年','人口达到阶段峰值','12,480')]):row(322,710+i*48,1150,a,b,c)
    elif page=='模组扩展':
        card(292,335,1216,195,'主面板扩展登记表','兼容接口草案')
        txt(318,382,'统一上下文：当前 Kingdom / 语言 / 刷新生命周期',11,CREAM,True)
        txt(318,410,'完整页签：稳定 ID、标题键、图标、顺序、可见条件、构建、刷新、释放回调',10,MUTED)
        txt(318,438,'首页卡片：指定区域、列宽、顺序和数据刷新；禁直接改原生 Transform',10,MUTED)
        card(292,548,590,332,'现有模组适配状态','预览占位')
        row(318,600,540,'外交大修','需 KingdomTabWindow 适配器','旧页签克隆原版 Background/Tabs')
        row(318,654,540,'帝国盒子','需旧入口适配','窗口 / 页签按现状注册')
        row(318,708,540,'新接入模组','可走注册接口','不需直接 Harmony 抢原版层级')
        card(896,548,612,332,'兼容与隔离规则','主面板负责')
        for i,(a,b) in enumerate([('命名空间','modId:pageId'),('冲突处理','重复 ID 拒绝并记日志'),('关闭/换国','统一调用释放回调'),('权限和可见性','每帧只读轻量谓词')]):row(922,600+i*58,560,a,b,CREAM)
    # Add a tiny draft marker to every page
    line(292,902,1508,902,'#665d46',1);txt(292,910,'草案示意 · 数据为占位 · 未实现扩展接口',8,MUTED)
    path=OUT+'/王国面板预览_'+page+'.png';im.save(path,optimize=True);files.append(path)
# Contact sheet gives one glance at every option; individual PNGs retain full resolution.
thumbs=[]
for page,path in zip(pages,files):
    im=Image.open(path).convert('RGB').resize((320,200),Image.Resampling.LANCZOS)
    tile=Image.new('RGB',(320,226),'#202924');tile.paste(im,(0,0));ImageDraw.Draw(tile).text((12,204),page,font=ImageFont.truetype(FONT,16),fill=GOLD2)
    thumbs.append(tile)
sheet=Image.new('RGB',(1600,452),'#15232b')
for i,tile in enumerate(thumbs):sheet.paste(tile,((i%5)*320,(i//5)*226))
sheet.save(OUT+'/王国大面板全部选项预览.png',optimize=True)
print('PREVIEWS_OK',len(files),OUT+'/王国大面板全部选项预览.png')

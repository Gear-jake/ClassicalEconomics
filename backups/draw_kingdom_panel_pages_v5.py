from PIL import Image,ImageDraw,ImageFont
BASE='E:/code/new/工程/wb/ClassicalEconomics/docs/王国大面板原版风格预览_竖排导航.png'
OUT='E:/code/new/工程/wb/ClassicalEconomics/docs'
P={'panel':'#2c332d','card':'#353c31','head':'#525643','edge':'#82795d','gold':'#e7b953','gold2':'#f3d88a','cream':'#eee5c7','muted':'#b9b49a','blue':'#7bb4c4','green':'#83bd72','red':'#d77d67','line':'#77745b','dark':'#172b31'}
F='C:/Windows/Fonts/msyh.ttc';FB='C:/Windows/Fonts/msyhbd.ttc'
def build(page,title):
 im=Image.open(BASE).convert('RGB');d=ImageDraw.Draw(im)
 def font(size,bold=False):
  try:return ImageFont.truetype(FB if bold else F,size)
  except:return ImageFont.load_default()
 def rect(x,y,w,h,fill,edge=None,width=1):d.rectangle((x,y,x+w,y+h),fill=fill,outline=edge,width=width)
 def text(x,y,s,size=11,color=None,bold=False,anchor=None):d.text((x,y),str(s),font=font(size,bold),fill=color or P['cream'],anchor=anchor)
 def line(x1,y1,x2,y2,color=None,width=1):d.line((x1,y1,x2,y2),fill=color or P['line'],width=width)
 def card(x,y,w,h,name,meta=''):
  rect(x+2,y+3,w,h,'#09121a');rect(x,y,w,h,P['card'],P['edge'],1);rect(x+2,y+2,w-4,29,P['head']);text(x+13,y+7,name,13,P['gold2'],True)
  if meta:text(x+w-12,y+10,meta,8,P['muted'],False,'ra')
  line(x+8,y+32,x+w-8,y+32,P['gold'],1)
 def button(x,y,w,label,active=False):
  rect(x,y,w,31,'#514b35' if active else '#343a31',P['gold'] if active else P['edge'],1)
  if active:rect(x+2,y+2,3,27,P['gold'])
  text(x+w/2,y+8,label,8,P['gold2'] if active else P['muted'],True,'ma')
 def row(x,y,w,label,value,color=None,sub=None):
  if isinstance(color,str) and not color.startswith('#'):
   sub=color;color=P['cream']
  text(x,y,label,10,P['muted']);text(x+w,y,value,10,color or P['cream'],True,'ra')
  if sub:text(x+4,y+17,sub,8,P['muted'])
  line(x,y+29,x+w,y+29,'#4c5545',1)
 def bar(x,y,w,h,vals):
  xx=x
  for ratio,color,label in vals:
   ww=int(w*ratio);rect(xx,y,ww,h,color)
   if ww>38:text(xx+ww/2,y+2,label,8,'#20281f',True,'ma')
   xx+=ww
  rect(x,y,w,h,None,P['edge'],1)
 def chart(x,y,w,h,series,labels):
  for i in range(1,5):line(x,y+h*i/5,x+w,y+h*i/5,'#465044',1)
  for i in range(1,8):line(x+w*i/8,y,x+w*i/8,y+h,'#3b443a',1)
  for (values,color),label in zip(series,labels):
   lo=min(values);hi=max(values);pts=[(x+i*w/(len(values)-1),y+h-(v-lo)/(hi-lo or 1)*h) for i,v in enumerate(values)]
   for a,b in zip(pts,pts[1:]):line(a[0],a[1],b[0],b[1],color,2)
   for a,b in pts:d.ellipse((a-3,b-3,a+3,b+3),fill=color)
  for i,(label,color) in enumerate(zip(labels,[s[1] for s in series])):text(x+i*90,y-17,label,8,color,True)
 # replace old page body and old navigation, retaining vanilla-style frame/header/summary strip
 rect(266,286,1262,638,P['panel'],P['edge'],1)
 rect(70,140,188,627,P['panel'],P['edge'],1);rect(73,143,182,621,P['card'],P['edge'],1)
 text(88,151,'王国选项',11,P['gold2'],True);text(241,153,'竖排导航',8,P['muted'],False,'ra')
 nav=['概览','财政','城市','人口','政策','军事','外交/战争','科技']
 for i,label in enumerate(nav):button(90,181+i*49,150,label,label==page)
 line(88,585,250,585,P['edge'],1);text(88,595,'模组面板跳转',8,P['muted'],True)
 button(90,619,150,'外交大修 →',False);button(90,657,150,'帝国盒子 →',False)
 text(91,699,'适配后显示',7,P['muted']);text(91,725,'设置在模组设置页',7,P['muted'])
 text(292,298,title,18,P['gold2'],True);text(1506,306,'原版对象 / 示例数据',9,P['muted'],False,'ra')
 if page=='概览':
  card(292,335,390,250,'原版国家元数据','简版')
  row(316,382,350,'建立年份','第 109 年');row(316,424,350,'首都','临淄  →',P['gold2']);row(316,466,350,'主体种族','人类');row(316,508,350,'文化 / 语言','齐文化 / 齐语');row(316,550,350,'宗教 / 亚种','本土信仰 / 主亚种')
  card(696,335,390,250,'疆域概况','连通土地')
  rect(716,378,165,166,P['dark'],P['edge'],1);d.polygon([(730,463),(751,407),(786,393),(805,375),(835,392),(850,420),(869,438),(855,471),(861,499),(828,522),(801,509),(787,484),(758,493)],fill='#586849',outline=P['gold'])
  for x,y,c in [(774,422,P['gold']),(822,446,P['cream']),(811,488,P['cream']),(846,463,P['cream'])]:d.ellipse((x-4,y-4,x+4,y+4),fill=c)
  row(899,394,164,'城市数','18 座');row(899,436,164,'本国土地','2,640 区块');row(899,478,164,'主陆块','1 个')
  card(1100,335,408,250,'统治者','原版 King')
  rect(1120,385,58,74,'#6b6348',P['edge'],1);text(1149,401,'♛',25,P['gold2'],True,'ma');text(1196,386,'齐宣王',17,P['cream'],True);text(1196,415,'41 岁 · 在位 12 年',10,P['muted']);text(1196,442,'性格：稳健',9,P['blue']);row(1120,482,366,'统治财富','1,240');row(1120,520,366,'治理状态','在位',P['green'])
  card(292,600,590,280,'核心城市','点击城市跳原版窗')
  for i,(a,b,c) in enumerate([('临淄 · 首都','2,840 人 · 忠诚 92%',P['gold2']),('青州','1,930 人 · 忠诚 84%',P['cream']),('平原','1,480 人 · 忠诚 76%',P['cream']),('北海','1,220 人 · 忠诚 63%',P['cream'])]):row(318,650+i*48,540,a,b,c)
  card(896,600,612,280,'原版关系','对象可点击跳转')
  row(920,650,560,'联盟','齐鲁盟约  → 原版联盟窗',P['gold2']);row(920,698,560,'战争状态','无战争  → 原版战争窗',P['green']);row(920,746,560,'宗族 / 氏族','齐氏 · 2 个氏族');row(920,794,560,'建国年份','第 109 年')
 elif page=='财政':
  card(292,335,390,310,'收入账本','本年度')
  for i,(a,b,c) in enumerate([('本地税收','4,280',P['green']),('贸易关税','1,160',P['green']),('产业收益','2,340',P['green']),('附属贡赋','840',P['green']),('总收入','8,620',P['gold2'])]):row(312,380+i*45,350,a,b,c)
  card(696,335,390,310,'支出预算','本年度')
  for i,(a,b,c) in enumerate([('军队维护','1,420',P['red']),('行政运行','830',P['red']),('公共建设','1,180',P['red']),('赈济与治安','370',P['red']),('总支出','3,800',P['gold2'])]):row(716,380+i*45,350,a,b,c)
  card(1100,335,408,310,'资金分布','账户快照')
  for i,(a,b,c) in enumerate([('王国金库','14,820',P['gold2']),('城市金库','3,291',P['cream']),('居民钱包','62,115',P['cream']),('商队在途','海 4 · 陆 5',P['blue'])]):row(1120,380+i*48,368,a,b,c)
  card(292,660,1216,220,'本年度结算摘要','静态账本快照')
  row(318,710,1140,'期初国库','9.98k',P['cream']);row(318,748,1140,'年度收入','+8.62k',P['green']);row(318,786,1140,'年度支出','−3.80k',P['red']);row(318,824,1140,'期末国库','14.80k',P['gold2'])
 elif page=='城市':
  card(292,335,1216,545,'城市名册','忠诚度为原版 City.getLoyalty')
  for x,l in [(310,'城市'),(594,'人口'),(722,'忠诚度'),(915,'城主 / 村长'),(1210,'GDP'),(1468,'税率')]:text(x,378,l,9,P['muted'],True,'ra' if x>310 else None)
  rows=[('临淄 · 首都','2,840','92','齐成','12.4k','18%'),('青州','1,930','84','田安','8.1k','16%'),('平原','1,480','76','王平','6.7k','15%'),('北海','1,220','63','高固','5.9k','14%'),('即墨','960','58','晏弱','4.1k','13%'),('东莱','840','71','田婴','3.8k','12%'),('胶东','710','49','公孙','3.0k','12%')]
  for i,r in enumerate(rows):
   yy=408+i*62
   if i%2==0:rect(306,yy-3,1188,52,'#3c4436')
   text(320,yy+9,r[0],10,P['gold2'] if i==0 else P['cream'],i==0);text(601,yy+9,r[1],10,P['cream'],True,'ra')
   loy=int(r[2]);col=P['green'] if loy>=70 else (P['gold'] if loy>=50 else P['red']);rect(646,yy+13,68,10,P['dark']);rect(646,yy+13,int(68*loy/100),10,col);text(718,yy+7,r[2]+'%',9,col,True,'ra')
   rect(904,yy+5,25,34,'#6b6348',P['edge'],1);d.ellipse((910,yy+8,923,yy+21),fill=P['blue']);rect(910,yy+21,13,12,P['blue']);text(938,yy+9,r[3]+'  →',9,P['cream']);text(1210,yy+9,r[4],10,P['cream'],True,'ra');text(1468,yy+9,r[5],10,P['gold2'],'ra')
  text(320,856,'城主显示沿用原版人物头像/名称入口；点城市或城主可跳原版详情。',9,P['muted'])
 elif page=='人口':
  card(292,335,590,545,'人口阶层','共 12,480 人');bar(316,392,540,36,[(.06,P['gold'],'贵族'),(.24,P['blue'],'市民'),(.63,'#7e9b56','平民'),(.07,'#847a68','士兵')])
  for i,(a,b,c) in enumerate([('贵族','748 · 6%',P['gold']),('市民','2,995 · 24%',P['blue']),('平民','7,862 · 63%','#9bb66c'),('士兵','875 · 7%','#c0b39a')]):row(318,454+i*48,535,a,b,c)
  card(896,335,612,260,'年龄与职业','示例口径')
  for i,(a,b,c) in enumerate([('成年劳动人口','7,412','59%'),('儿童与青少年','3,186','26%'),('老年人口','1,882','15%'),('农民 / 工匠 / 商人','4,820 / 1,340 / 690','主要职业')]):row(922,382+i*47,560,a,b,c)
  card(896,612,612,268,'财富分布与迁徙','当前快照')
  row(922,660,560,'低财富群体','20%',P['red']);row(922,704,560,'中位人均财富','19.6',P['cream']);row(922,748,560,'基尼系数','0.542',P['blue']);row(922,792,560,'本年度人口净迁入','+126',P['green'])
  bar(922,838,560,20,[(.20,P['red'],'低'),(.55,P['blue'],'中'),(.25,P['gold'],'高')])
 elif page=='政策':
  card(292,335,748,545,'国家政策 · 6 项','档位与年度成本');policies=[('减税','第 2 档','−820/年'),('加税','未启用','按档增加收入'),('济贫','第 1 档','−340/年'),('宣传','未启用','−120/年'),('贸易协定','第 1 档','−250/年'),('关税','第 2 档','贸易收入')]
  for i,(a,b,c) in enumerate(policies):
   yy=386+i*67
   if i%2==0:rect(310,yy-2,710,60,'#3c4436')
   row(322,yy+5,480,a,b,P['gold2'] if '未启用' not in b else P['muted']);text(810,yy+13,c,8,P['muted']);rect(910,yy+1,92,31,'#514b35',P['gold'],1);text(956,yy+8,'调整',9,P['gold2'],True,'ma')
  card(1054,335,454,335,'科技政策 · 4 项','按科技解锁')
  for i,(a,b) in enumerate([('关市之征','关市税率'),('平准','稳定调节'),('榷令·扩','专营收益'),('征兵制','征召上限')]):row(1072,385+i*43,415,a,b,P['cream'])
  row(1072,565,415,'国家稳定度','78',P['green']);row(1072,607,415,'本年挪用金额','320',P['red'])
  card(1054,688,454,192,'法令与执行','两项可执行法令');row(1072,738,415,'赈济','冷却 / 执行 →',P['cream']);row(1072,786,415,'庆典','冷却 / 执行 →',P['cream']);text(312,853,'模组全局开关与兼容设置留在模组设置页。',9,P['muted'])
 elif page=='军事':
  card(292,335,1216,545,'军队一览','每支部队 · 按武器类别');armies=[('第一军团','齐成','临淄','320','刀剑 142 · 弓 96 · 长柄 82'),('北海守备','高固','北海','186','刀剑 64 · 弓 88 · 长柄 34'),('平原军团','王平','平原','244','刀剑 103 · 弓 76 · 长柄 65'),('东莱军团','田婴','东莱','138','刀剑 42 · 弓 61 · 长柄 35')]
  for i,(name,cap,city,count,weapons) in enumerate(armies):
   yy=385+i*116
   if i%2==0:rect(308,yy-3,1184,104,'#3c4436')
   rect(322,yy+7,52,68,'#6b6348',P['edge'],1);text(348,yy+20,'♟',24,P['gold2'],True,'ma');text(392,yy+7,name,12,P['gold2'],True);text(392,yy+35,'统领 '+cap+' · 驻地 '+city,10,P['cream']);text(392,yy+61,'兵力 '+count+' · '+weapons,9,P['muted']);rect(1335,yy+24,126,31,'#343a31',P['edge'],1);text(1398,yy+32,'查看军队 →',8,P['cream'],True,'ma')
  text(320,857,'无骑兵类别；统领卡片参照原版 ArmyWindow。',9,P['muted'])
 elif page=='外交/战争':
  card(292,335,590,545,'外交关系','原版对象链接');rows=[('联盟','齐鲁盟约','原版联盟窗口 →'),('贸易协定','3 项','打开协定详情 →'),('停战条约','1 项有效','原版战争窗口 →'),('关系对象','3 个盟友 / 2 个中立','查看对象 →'),('战争','无在途战争','原版战争窗口 →')]
  for i,(a,b,c) in enumerate(rows):row(318,382+i*78,540,a,b,P['gold2'],c)
  card(896,335,612,545,'战争与附属','外交大修接入态示意')
  row(920,390,560,'当前战争','无在途战争',P['cream'],'原版战争窗口可跳转');row(920,452,560,'最近战争','3 场记录',P['cream'],'历史 / 详情可跳转');text(920,526,'本预览展示外交大修适配已连接状态。',9,P['muted']);row(920,560,560,'附庸','2 个 · 贡赋 8%',P['cream'],'外交大修面板 →');text(920,632,'未检测到适配时，附庸区整块隐藏。',9,P['muted']);rect(920,690,168,31,'#343a31',P['edge'],1);text(1004,698,'查看原版联盟 →',8,P['cream'],True,'ma');rect(1098,690,168,31,'#343a31',P['edge'],1);text(1182,698,'查看原版战争 →',8,P['cream'],True,'ma');rect(1276,690,200,31,'#514b35',P['gold'],1);text(1376,698,'外交大修 →',8,P['gold2'],True,'ma')
 elif page=='科技':
  card(292,335,390,545,'实业','阶段 II · 示例');card(696,335,390,545,'财计','阶段 II · 示例');card(1100,335,408,545,'军备','阶段 I · 示例')
  for x,active in [(292,2),(696,2),(1100,1)]:
   for i in range(4):
    yy=390+i*104;done=i<active;col=P['gold'] if done else '#666958';rect(x+23,yy,344,72,'#46503d' if done else '#30372f',col,1);text(x+40,yy+12,'阶 '+str(i+1),10,col,True);text(x+90,yy+12,['基础制度','专业体系','扩展体系','成熟体系'][i],10,P['cream'] if done else P['muted']);text(x+40,yy+42,'已解锁' if done else '研发中 / 待解锁',8,P['green'] if done else P['muted'])
 line(292,902,1508,902,'#665d46',1)
 text(292,910,'草案示意 · 数据为占位 · 不含趋势/扩展页',8,P['muted'])
 return im

pages=['概览','财政','城市','人口','政策','军事','外交/战争','科技']
slugs={'外交/战争':'外交战争'}
files=[]
for page in pages:
 im=build(page,page+'总览')
 path=OUT+'/王国面板预览_v5_'+slugs.get(page,page)+'.png'
 im.save(path,optimize=True)
 files.append((page,path))
thumbs=[]
for page,path in files:
 im=Image.open(path).convert('RGB').resize((400,250),Image.Resampling.LANCZOS)
 tile=Image.new('RGB',(400,278),'#202924');tile.paste(im,(0,0))
 ImageDraw.Draw(tile).text((12,253),page,font=ImageFont.truetype(F,18),fill=P['gold2'])
 thumbs.append(tile)
sheet=Image.new('RGB',(1600,556),'#15232b')
for i,tile in enumerate(thumbs):sheet.paste(tile,((i%4)*400,(i//4)*278))
sheet.save(OUT+'/王国大面板全部选项预览_v5.png',optimize=True)
print('PREVIEWS_OK',len(files),OUT+'/王国大面板全部选项预览_v5.png')
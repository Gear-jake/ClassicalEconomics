
import json
p='_shard_work/mil_04.json'
d=json.load(open(p,encoding='utf-8'))
row=["ml_hostage_exchange","",3,2,1,18,{"atWar":1},
 {"goodwillAll":2,"treasuryGdpRatio":-0.004},{"citizenWealthRatio":-0.015,"goodwillAll":-1},
 "换俘的日子","约好了换俘，对面送来的是老人和孩子，我军手里的是他们的百夫长。军中说这是欺负人。",
 "照约交换，不问老幼","照约交换，一个不换价。","老人孩子过桥时，对面的百夫长脱帽行了个礼。",
 "拒其老弱，另索壮丁","拒收老弱，另索壮丁三人。","对面咬牙送来三个壮丁，换俘的事拖了一个月。",
 "The Exchange","The exchange is set, but they bring old men and children while we hold a centurion.",
 "Exchange as agreed","Swap all, regardless of age.","As the old and young crossed the bridge, the centurion took off his cap.",
 "Refuse the weak, demand men","Turn away the old and young; demand three able men instead.",
 "They sent three able men through clenched teeth, and the exchange dragged a month."]
assert len(row)==25, len(row)
d['events']=[row if r[0]=='ml_hostage_exchange' else r for r in d['events']]
json.dump(d,open(p,'w',encoding='utf-8'),ensure_ascii=False,indent=1)
print('replaced', len(d['events']))

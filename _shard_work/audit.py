
import json, re, collections
d = json.load(open('_shard_work/_final.json', encoding='utf-8'))
ev = d['court'] + d['military']
print('total', len(ev))
REAL = ['treasuryGdpRatio','residentsTaxRatio','poorReliefRatio','citizenWealthRatio','goodwillAll',
        'declareWarTarget','formAllianceTarget','moveCapital','upgradeBuildings','worldWar']
bad = []
for e in ev:
    a = {k: v for k, v in e['options'][0].items() if k not in ('key','styleWeights')}
    b = {k: v for k, v in e['options'][1].items() if k not in ('key','styleWeights')}
    if a == b: bad.append(('same', e['id']))
    if not (set(a) & set(REAL)) and not (set(b) & set(REAL)):
        bad.append(('no-real', e['id']))
    if 'unrest' in a and len(a) == 1: bad.append(('unrestonly', e['id']))
    if 'unrest' in b and len(b) == 1: bad.append(('unrestonly', e['id']))
print('opt problems', len(bad), bad[:12])
unrest = sum(1 for e in ev for o in e['options'] if o.get('unrest'))
print('unrest uses', unrest)
# condition histogram
c = collections.Counter()
for e in ev:
    for k in ('treasuryRatioMax','treasuryRatioMin','giniMin','giniMax','atWar','minPop','maxPop','phase','onlyPlayer',
              'kingAgeMin','kingAgeMax','kingTrait','captainLoyaltyMax','nobleCountMin','hasHeir'):
        if k in e: c[k] += 1
print('conds', dict(c))
print('cond count per event', collections.Counter(sum(1 for k in c if k in e) for e in ev))
# placeholder scan
ph = collections.Counter()
for k, v in d['ch'] + d['en']:
    for m in re.findall(r'\{[a-z_]+\}', v): ph[m] += 1
print('placeholders', dict(ph))
# text lengths
lens = [len(v) for k, v in d['ch'] if k.endswith('_desc')]
print('ch desc len min/avg/max', min(lens), sum(lens)//len(lens), max(lens))
lens2 = [len(v) for k, v in d['ch'] if '_opt' not in k and '_res' not in k and not k.endswith('_desc')]
print('ch title len min/max', min(lens2), max(lens2))
print('keys count', len(d['ch']), len(d['en']))
# duplicates of titles
t = collections.Counter(v for k, v in d['ch'] if '_opt' not in k and '_res' not in k and not k.endswith('_desc'))
dups = [x for x, n in t.items() if n > 1]
print('duplicate titles', dups)

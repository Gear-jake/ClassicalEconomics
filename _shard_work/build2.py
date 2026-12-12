
import json, glob, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WORK = os.path.join(ROOT, '_shard_work')

EFFECTIVE_COND = ['treasuryRatioMax','treasuryRatioMin','giniMin','giniMax','atWar','minPop','maxPop','phase','onlyPlayer',
                  'kingAgeMin','kingAgeMax','kingTrait','captainLoyaltyMax','nobleCountMin','hasHeir']
OPT_KEYS = ['treasuryGdpRatio','residentsTaxRatio','poorReliefRatio','citizenWealthRatio','goodwillAll',
            'commercePenaltyYears','declareWarTarget','formAllianceTarget','upgradeBuildings','unrest',
            'moveCapital','worldWar','styleWeights']

def split_row(row):
    i = row[0]
    if isinstance(row[6], dict):
        return [i, row[6], row[2], row[3], row[4], row[5]], row[7], row[8], list(row[9:])
    return [i, row[1] or {}, row[2], row[3], row[4], row[5]], row[6], row[7], list(row[8:])

def build(head, fam, o1, o2):
    e = {'id': head[0], 'family': fam, 'minYear': head[2], 'timeoutYears': head[3],
         'fallback': head[4], 'cooldownYears': head[5]}
    for k in EFFECTIVE_COND + ['rarityWeight']:
        if k in head[1]:
            e[k] = head[1][k]
    if 'minYear' in head[1]:
        e['minYear'] = head[1]['minYear']
    opts = []
    for idx, od in enumerate([o1, o2]):
        o = {'key': 'opt%d' % (idx + 1)}
        for k in OPT_KEYS:
            if k in od:
                o[k] = od[k]
        opts.append(o)
    e['options'] = opts
    return e

def keys_for(e, tx):
    out = [('ev_' + e['id'], tx[0]), ('ev_' + e['id'] + '_desc', tx[1])]
    for i in range(len(e['options'])):
        b = i * 3
        out.append(('ev_' + e['id'] + '_opt%d' % (i + 1), tx[2 + b]))
        out.append(('ev_' + e['id'] + '_opt%d_desc' % (i + 1), tx[3 + b]))
        out.append(('ev_' + e['id'] + '_res%d' % (i + 1), tx[4 + b]))
    return out

main = json.load(open(os.path.join(ROOT, 'events.json'), encoding='utf-8-sig'))['events']
mainids = {e['id'] for e in main}
fams = {'court': [], 'military': []}
locs = {'ch': [], 'en': []}
problems = []
seen = set()
for path in sorted(glob.glob(os.path.join(WORK, '*.json'))):
    if os.path.basename(path).startswith('_'):
        continue
    doc = json.load(open(path, encoding='utf-8'))
    fam = doc['family']
    for row in doc['events']:
        head, o1, o2, texts = split_row(row)
        i = head[0]
        if i in seen or i in mainids:
            problems.append('DUP ' + i); continue
        seen.add(i)
        if len(texts) != 16:
            problems.append('TEXTCELLS ' + i + ' ' + str(len(texts))); continue
        e = build(head, fam, o1, o2)
        if not (1 <= e['timeoutYears'] <= 3): problems.append('TIMEOUT ' + i)
        if not (0 <= e['fallback'] < 2): problems.append('FALLBACK ' + i)
        if not any(k in e and e[k] not in (-1, False, None) for k in EFFECTIVE_COND):
            problems.append('NOCOND ' + i)
        if e['options'][0] == e['options'][1]: problems.append('SAMEOPT ' + i)
        if len(e['options'][0]) < 2 or len(e['options'][1]) < 2: problems.append('EMPTYOPT ' + i)
        fams[fam].append(e)
        for k, v in keys_for(e, texts[0:8]): locs['ch'].append((k, v))
        for k, v in keys_for(e, texts[8:16]): locs['en'].append((k, v))

print('court', len(fams['court']), 'military', len(fams['military']))
print('problems', len(problems))
for p in problems: print('  ', p)
print('loc keys', len(locs['ch']), len(locs['en']))

# persist intermediate for inspect
json.dump({'counts': [len(fams['court']), len(fams['military'])], 'problems': problems,
           'ids': [e['id'] for e in fams['court'] + fams['military']]},
          open(os.path.join(WORK, '_report.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)


import json, glob, os, sys, re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WORK = os.path.join(ROOT, '_shard_work')
APPLY = '--apply' in sys.argv

EFFECTIVE_COND = ['treasuryRatioMax','treasuryRatioMin','giniMin','giniMax','atWar','minPop','maxPop','phase','onlyPlayer',
                  'kingAgeMin','kingAgeMax','kingTrait','captainLoyaltyMax','nobleCountMin','hasHeir']
OPT_FLOAT = ['treasuryGdpRatio','residentsTaxRatio','poorReliefRatio','citizenWealthRatio']
OPT_INT = ['goodwillAll','commercePenaltyYears','declareWarTarget','formAllianceTarget','upgradeBuildings']
OPT_BOOL = ['unrest','moveCapital','worldWar']

def norm(i, row):
    cond = dict(row[1] or {})
    e = {'id': i, 'family': row[0]}
    e['minYear'] = row[2]
    e['timeoutYears'] = row[3]
    e['fallback'] = row[4]
    e['cooldownYears'] = row[5]
    for k in ['treasuryRatioMax','treasuryRatioMin','giniMin','giniMax','atWar','minPop','maxPop','phase','onlyPlayer',
              'kingAgeMin','kingAgeMax','kingTrait','captainLoyaltyMax','nobleCountMin','hasHeir','rarityWeight','minYear']:
        if k in cond:
            if k == 'minYear':
                e['minYear'] = cond[k]
            else:
                e[k] = cond[k]
    opts = []
    for idx, od in enumerate([row[6], row[7]]):
        o = {'key': 'opt%d' % (idx+1)}
        for k in OPT_FLOAT + OPT_INT + OPT_BOOL + ['styleWeights']:
            if k in od:
                o[k] = od[k]
        opts.append(o)
    e['options'] = opts
    return e

def texts(row):
    t = row[8:]
    assert len(t) == 16, ('need 16 text cells, got %d' % len(t))
    return {'ch': t[0:8], 'en': t[8:16]}

def keys_for(e, tx):
    out = []
    n = len(e['options'])
    out.append(('ev_' + e['id'], tx[0]))
    out.append(('ev_' + e['id'] + '_desc', tx[1]))
    for i in range(n):
        base = i*3
        out.append(('ev_' + e['id'] + '_opt%d' % (i+1), tx[2+base]))
        out.append(('ev_' + e['id'] + '_opt%d_desc' % (i+1), tx[3+base]))
        out.append(('ev_' + e['id'] + '_res%d' % (i+1), tx[4+base]))
    return out

main = json.load(open(os.path.join(ROOT, 'events.json'), encoding='utf-8-sig'))['events']
mainids = {e['id'] for e in main}

fams = {'court': [], 'military': []}
loc = {'ch': [], 'en': []}
problems = []
seen = {}
for path in sorted(glob.glob(os.path.join(WORK, '*.json'))):
    if os.path.basename(path).startswith('_'):
        continue
    doc = json.load(open(path, encoding='utf-8'))
    fam = doc['family']
    for row in doc['events']:
        i = row[0]
        if i in seen or i in mainids:
            problems.append('dup id %s' % i); continue
        seen[i] = fam
        e = norm(i, row)
        tx = texts(row)
        if e['family'] != fam:
            problems.append('%s family mismatch' % i)
        if not (1 <= e['timeoutYears'] <= 3):
            problems.append('%s timeoutYears %s' % (i, e['timeoutYears']))
        if not (0 <= e['fallback'] < len(e['options'])):
            problems.append('%s fallback' % i)
        if not any(k in e and e[k] not in (-1, False, None) for k in EFFECTIVE_COND):
            problems.append('NO-COND %s' % i)
        if e['options'][0] == e['options'][1]:
            problems.append('SAME-OPT %s' % i)
        for o in e['options']:
            if len(o) <= 1:
                problems.append('EMPTY-OPT %s' % i)
        fams[fam].append(e)
        for k, v in keys_for(e, tx['ch']):
            loc['ch'].append((k, v))
        for k, v in keys_for(e, tx['en']):
            loc['en'].append((k, v))

print('court', len(fams['court']), 'military', len(fams['military']))
print('problems', len(problems))
for p in problems[:40]:
    print('  ', p)
# style scan: texts must be non-trivial
short = [e['id'] for e in fams['court'] + fams['military'] if len(e['id']) < 5]
print('ch keys', len(loc['ch']), 'en keys', len(loc['en']))

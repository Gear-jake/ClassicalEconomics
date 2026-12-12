
import json, os, io

ROOT = os.getcwd()
WORK = os.path.join(ROOT, '_shard_work')
d = json.load(open(os.path.join(WORK, '_final.json'), encoding='utf-8'))

EXTRA_COND = {
 'ct_heir_quarrel': {'hasHeir': 1}, 'ct_heir_verdict': {'hasHeir': 1}, 'ct_bastard_surname': {'hasHeir': 1},
 'ct_dowager_jade': {'kingAgeMax': 30}, 'ct_minister_retire': {'kingAgeMin': 50},
 'ml_winter_campaign': {'kingTrait': 'ambitious'}, 'ml_mercenary_captain': {'kingTrait': 'ambitious'},
}
for e in d['court'] + d['military']:
    if e['id'] in EXTRA_COND:
        e.update(EXTRA_COND[e['id']])

ORDER = ['id','family','minYear','timeoutYears','fallback','cooldownYears']
COND_ORDER = ['onlyPlayer','atWar','phase','minPop','maxPop','giniMin','giniMax','treasuryRatioMin','treasuryRatioMax',
              'kingAgeMin','kingAgeMax','kingTrait','captainLoyaltyMax','nobleCountMin','hasHeir','rarityWeight']

def ordered(e):
    out = {}
    for k in ORDER: out[k] = e[k]
    for k in COND_ORDER:
        if k in e: out[k] = e[k]
    out['options'] = e['options']
    return out

for fam, fn in (('court','events_add_court.json'), ('military','events_add_military.json')):
    doc = {'events': [ordered(e) for e in d[fam]]}
    with open(os.path.join(ROOT, fn), 'w', encoding='utf-8', newline='\n') as f:
        json.dump(doc, f, ensure_ascii=False, indent=2)
        f.write('\n')
    print(fn, len(doc['events']))

def append_keys(path, pairs):
    with open(path, 'r', encoding='utf-8-sig') as f:
        raw = f.read()
    have = json.loads(raw)
    add = [(k, v) for k, v in pairs if k not in have]
    dup = [k for k, v in pairs if k in have]
    i = raw.rfind('\n}')
    body = raw[:i]
    lines = []
    for k, v in add:
        v = v.replace('\\', '\\\\').replace('"', '\\"')
        lines.append('    "%s":  "%s"' % (k, v))
    new = body + ',\n' + ',\n'.join(lines) + raw[i:]
    json.loads(new)  # sanity
    with open(path, 'w', encoding='utf-8') as f:
        f.write(new)
    print(path, 'added', len(add), 'skipped-existing', len(dup))

append_keys(os.path.join(ROOT, 'Locales', 'ch.json'), d['ch'])
append_keys(os.path.join(ROOT, 'Locales', 'en.json'), d['en'])

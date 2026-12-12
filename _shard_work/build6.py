
import json, glob, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WORK = os.path.join(ROOT, '_shard_work')

COND_KEYS = ['treasuryRatioMax','treasuryRatioMin','giniMin','giniMax','atWar','minPop','maxPop','phase','onlyPlayer',
             'kingAgeMin','kingAgeMax','kingTrait','captainLoyaltyMax','nobleCountMin','hasHeir','rarityWeight','minYear']
OPT_KEYS = ['treasuryGdpRatio','residentsTaxRatio','poorReliefRatio','citizenWealthRatio','goodwillAll',
            'commercePenaltyYears','declareWarTarget','formAllianceTarget','upgradeBuildings','unrest',
            'moveCapital','worldWar','styleWeights']

PATCH_COND = {
 'ct_clock_sun': {'minPop': 150}, 'ct_prince_tutor': {'nobleCountMin': 2}, 'ct_stray_dog': {'minPop': 100},
 'ct_mourning_cloth': {'phase': 1}, 'ct_petition_box': {'minPop': 200}, 'ct_old_servant': {'kingAgeMin': 45},
 'ct_wet_nurse_boy': {'minPop': 150}, 'ct_guild_altar': {'minPop': 250}, 'ct_kennel_cough': {'atWar': 0},
 'ct_court_well_wish': {'minPop': 120}, 'ml_shield_paint': {'atWar': 1}, 'ml_army_mascot': {'atWar': 1},
 'ml_therapy_wine': {'atWar': 1}, 'ml_army_veteran_tavern': {'atWar': 0},
 'ct_seal_missing': {'treasuryRatioMin': 0.10}, 'ct_ink_tax': {'minPop': 200}, 'ct_kitchen_wood': {'atWar': 0},
}
PATCH_OPT2 = {'ct_wardrobe_dye': {'citizenWealthRatio': 0.01, 'treasuryGdpRatio': 0.002}}

def split_row(row):
    if isinstance(row[1], dict):
        return row[1], row[6], row[7], list(row[8:])
    if isinstance(row[6], dict) and set(row[6]) <= set(COND_KEYS):
        if len(row[9:]) < 16 and len(row[8:]) == 16:
            return row[6], row[7], {}, list(row[8:])
        return row[6], row[7], row[8], list(row[9:])
    return {}, row[6], row[7], list(row[8:])

def build(eid, fam, cond, mn, to, fb, cd, o1, o2):
    e = {'id': eid, 'family': fam, 'minYear': mn, 'timeoutYears': to, 'fallback': fb, 'cooldownYears': cd}
    for k in COND_KEYS:
        if k in cond:
            e[k] = cond[k]
    if 'minYear' in cond:
        e['minYear'] = cond['minYear']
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
    for i in range(2):
        b = i * 3
        out.append(('ev_' + e['id'] + '_opt%d' % (i + 1), tx[2 + b]))
        out.append(('ev_' + e['id'] + '_opt%d_desc' % (i + 1), tx[3 + b]))
        out.append(('ev_' + e['id'] + '_res%d' % (i + 1), tx[4 + b]))
    return out

def has_cond(e):
    for k in ['treasuryRatioMax','treasuryRatioMin','giniMin','giniMax','atWar','minPop','maxPop','phase',
              'onlyPlayer','kingAgeMin','kingAgeMax','kingTrait','captainLoyaltyMax','nobleCountMin','hasHeir']:
        if k in e:
            v = e[k]
            if isinstance(v, bool):
                if v: return True
            elif v is not None and v != -1:
                return True
    return False

main = json.load(open(os.path.join(ROOT, 'events.json'), encoding='utf-8-sig'))['events']
mainids = {e['id'] for e in main}
fams = {'court': [], 'military': []}
locs = {'ch': [], 'en': []}
problems, seen = [], set()
for path in sorted(glob.glob(os.path.join(WORK, '*.json'))):
    if os.path.basename(path).startswith('_'):
        continue
    doc = json.load(open(path, encoding='utf-8'))
    fam = doc['family']
    for row in doc['events']:
        cond, o1, o2, texts = split_row(row)
        i = row[0]
        if i in seen or i in mainids:
            problems.append('DUP ' + i); continue
        seen.add(i)
        if len(texts) != 16:
            problems.append('TEXTCELLS %s %d' % (i, len(texts))); continue
        c = dict(cond)
        if i in PATCH_COND and not any(k in c for k in PATCH_COND[i]):
            c.update(PATCH_COND[i])
        if i in PATCH_OPT2 and not o2:
            o2 = PATCH_OPT2[i]
        e = build(i, fam, c, row[2], row[3], row[4], row[5], o1, o2)
        if not (1 <= e['timeoutYears'] <= 3): problems.append('TIMEOUT ' + i)
        if not (0 <= e['fallback'] < 2): problems.append('FALLBACK ' + i)
        if not has_cond(e): problems.append('NOCOND ' + i)
        if e['options'][0] == e['options'][1]: problems.append('SAMEOPT ' + i)
        if len(e['options'][0]) < 2 or len(e['options'][1]) < 2: problems.append('EMPTYOPT ' + i)
        fams[fam].append(e)
        for k, v in keys_for(e, texts[0:8]): locs['ch'].append((k, v))
        for k, v in keys_for(e, texts[8:16]): locs['en'].append((k, v))

print('court', len(fams['court']), 'military', len(fams['military']), 'total', len(fams['court']) + len(fams['military']))
print('problems', len(problems))
for p in problems: print('  ', p)
json.dump({'court': fams['court'], 'military': fams['military'],
           'ch': locs['ch'], 'en': locs['en'], 'problems': problems},
          open(os.path.join(WORK, '_final.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)

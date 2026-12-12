
import json, os
ROOT = os.getcwd()
main = json.load(open('events.json', encoding='utf-8-sig'))['events']
a = json.load(open('events_add_court.json', encoding='utf-8'))['events']
b = json.load(open('events_add_military.json', encoding='utf-8'))['events']
ch = json.load(open('Locales/ch.json', encoding='utf-8-sig'))
en = json.load(open('Locales/en.json', encoding='utf-8-sig'))
print('main', len(main), 'court', len(a), 'military', len(b), 'ch keys', len(ch), 'en keys', len(en))

ids = [e['id'] for e in main + a + b]
print('unique ids', len(ids) == len(set(ids)), 'dups', len(ids) - len(set(ids)))
print('total events after merge', len(ids))

REAL = ['treasuryGdpRatio','residentsTaxRatio','poorReliefRatio','citizenWealthRatio','goodwillAll',
        'declareWarTarget','formAllianceTarget','moveCapital','upgradeBuildings','worldWar']
CONDS = ['treasuryRatioMax','treasuryRatioMin','giniMin','giniMax','atWar','minPop','maxPop','phase','onlyPlayer',
         'kingAgeMin','kingAgeMax','kingTrait','captainLoyaltyMax','nobleCountMin','hasHeir']
ALLOWED_OPT = set(REAL) | {'key','unrest','commercePenaltyYears','styleWeights'}
bad = []
missing = []
for e in a + b:
    if e['family'] not in ('court','military'): bad.append(('fam', e['id']))
    if not (1 <= e['timeoutYears'] <= 3): bad.append(('to', e['id']))
    if not (0 <= e['fallback'] < len(e['options'])): bad.append(('fb', e['id']))
    if len(e['options']) < 2: bad.append(('opts', e['id']))
    if not any(k in e for k in CONDS): bad.append(('cond', e['id']))
    o1 = {k: v for k, v in e['options'][0].items() if k not in ('key','styleWeights')}
    o2 = {k: v for k, v in e['options'][1].items() if k not in ('key','styleWeights')}
    if o1 == o2: bad.append(('sameopt', e['id']))
    for o in e['options']:
        unknown = set(o) - ALLOWED_OPT
        if unknown: bad.append(('field', e['id'], list(unknown)))
    for k in ['ev_' + e['id'], 'ev_' + e['id'] + '_desc'] + \
             ['ev_%s_opt%d' % (e['id'], i+1) for i in range(len(e['options']))] + \
             ['ev_%s_opt%d_desc' % (e['id'], i+1) for i in range(len(e['options']))] + \
             ['ev_%s_res%d' % (e['id'], i+1) for i in range(len(e['options']))]:
        if k not in ch: missing.append(('ch', k))
        if k not in en: missing.append(('en', k))
print('problems', len(bad), bad[:6])
print('missing keys', len(missing), missing[:6])
# existing content intact?
print('ev keys ch', len([k for k in ch if k.startswith('ev_')]))
print('non-ev keys ch', len([k for k in ch if not k.startswith('ev_')]))

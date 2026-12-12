
import json, sys
sys.stdout.reconfigure(encoding='utf-8')
ch = json.load(open('Locales/ch.json', encoding='utf-8-sig'))
en = json.load(open('Locales/en.json', encoding='utf-8-sig'))
a = json.load(open('events_add_court.json', encoding='utf-8'))['events']
b = json.load(open('events_add_military.json', encoding='utf-8'))['events']
main = json.load(open('events.json', encoding='utf-8-sig'))['events']
print('counts: main', len(main), 'court', len(a), 'military', len(b), 'ch', len(ch), 'en', len(en))
miss = 0
for e in a + b:
    ks = ['ev_'+e['id'], 'ev_'+e['id']+'_desc'] + \
         ['ev_%s_opt%d' % (e['id'], i+1) for i in range(2)] + \
         ['ev_%s_opt%d_desc' % (e['id'], i+1) for i in range(2)] + \
         ['ev_%s_res%d' % (e['id'], i+1) for i in range(2)]
    for k in ks:
        if k not in ch or k not in en: miss += 1; print('MISS', k)
print('missing keys', miss)
for i in ('ct_petition_box','ml_truce_offer','ct_comet_omen'):
    print('-', i, '|', ch['ev_'+i], '|', ch['ev_'+i+'_desc'])
    print('  ', en['ev_'+i], '|', en['ev_'+i+'_desc'])
ph = sum(1 for k, v in ch.items() if k.startswith('ev_') and ('{king}' in v or '{kingdom}' in v))
print('ch ev values containing placeholders', ph)

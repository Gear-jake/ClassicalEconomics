
import json, io, os

CH_ADD = {
 'ct_scholar_protest': '，{king}在帘后听着',
 'ct_petition_box': '，{king}只看了一眼',
 'ct_office_sale': '，{king}没有点头',
 'ct_exam_cheat': '，{king}问了一句',
 'ct_prison_bread': '，{king}夜里翻了名册',
 'ct_registrar_bribes': '，{king}听说时天已黑',
 'ct_measure_standard': '，{king}命人把两把斗都抬进宫',
 'ct_betrothal_broken': '，{king}让人把那封信读了两遍',
 'ct_comet_omen': '，{king}连着三夜没睡好',
 'ct_court_petition_famine': '，{king}在窗后站了一夜',
 'ct_tribute_year': '，{king}问押送的校尉怕不怕',
 'ct_city_charter': '，{king}把草稿压了三天',
 'ml_mercenary_captain': '，{king}问这仗值不值',
 'ml_truce_offer': '，{king}把那只白鸽留了一夜',
 'ml_winter_campaign': '，{king}在帐里听两边吵完',
 'ml_plague_camp': '，{king}落笔时手停了一下',
 'ml_pow_camp': '，{king}没看完那份粮册',
 'ml_border_refugees': '，{king}问关下有多少孩子',
 'ml_siege_reinforce': '，{king}的诏书比援军到得还慢',
 'ml_army_widows_land': '，{king}只批了四个字',
}
EN_ADD = {
 'ct_scholar_protest': ', and {king} listened behind the screen',
 'ct_petition_box': ', and {king} glanced at one page',
 'ct_office_sale': ', and {king} did not nod',
 'ct_exam_cheat': ', and {king} asked a single question',
 'ct_prison_bread': ', and {king} read the register that night',
 'ct_registrar_bribes': ', and {king} heard of it after dark',
 'ct_measure_standard': ', and {king} had both bushels carried into the hall',
 'ct_betrothal_broken': ', and {king} had the letter read twice',
 'ct_comet_omen': ', and {king} slept badly three nights',
 'ct_court_petition_famine': ', and {king} stood at the window all night',
 'ct_tribute_year': ', and {king} asked the escort captain if he was afraid',
 'ct_city_charter': ', and {king} kept the draft three days',
 'ml_mercenary_captain': ', and {king} asked what the fight was worth',
 'ml_truce_offer': ', and {king} kept the dove overnight',
 'ml_winter_campaign': ', and {king} heard both sides out in his tent',
 'ml_plague_camp': ', and {king} paused with the pen in his hand',
 'ml_pow_camp': ', and {king} never finished the ration ledger',
 'ml_border_refugees': ', and {king} asked how many children were below the wall',
 'ml_siege_reinforce': ', and {king} order arrived later than the relief',
 'ml_army_widows_land': ', and {king} wrote four characters and stopped',
}

a = json.load(open('events_add_court.json', encoding='utf-8'))['events']
b = json.load(open('events_add_military.json', encoding='utf-8'))['events']
byname = {e['id']: e for e in a + b}

def apply(path, add, bump):
    with open(path, 'r', encoding='utf-8-sig') as f:
        raw = f.read()
    n = 0
    for i, extra in add.items():
        head = 'ev_' + i + '_desc'
        if head not in raw:
            print('MISSING', head); continue
        # find the value right after the key
        pos = raw.find('"' + head + '"')
        vstart = raw.find('"', raw.find(':', pos) ) + 1
        vend = raw.find('"\n', vstart)
        val = raw[vstart:vend]
        if '{king}' in val or '{kingdom}' in val:
            continue
        if not val.endswith('.' if bump else '\u3002'):
            print('ODD-END', head, val[-6:]); continue
        new = val[:-1] + extra + ('\u3002' if bump else '.')
        raw = raw[:vstart] + new + raw[vend:]
        n += 1
    json.loads(raw)
    with open(path, 'w', encoding='utf-8') as f:
        f.write(raw)
    print(path, 'patched', n)

apply('Locales/ch.json', CH_ADD, True)
apply('Locales/en.json', EN_ADD, False)

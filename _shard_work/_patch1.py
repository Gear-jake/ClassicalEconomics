
import json
p = '_shard_work/mil_04.json'
d = json.load(open(p, encoding='utf-8'))
for row in d['events']:
    if row[0] == 'ml_hostage_exchange':
        print('before', len(row))
        # row: 9 header + 8 ch + 5 en -> need 3 more en cells
        row = row[:21]
        row += ["Refuse the weak, demand men",
                "Turn away the old and young; demand three able men instead.",
                "They sent three able men through clenched teeth, and the exchange dragged a month."]
        d['events'] = [r if r[0] != 'ml_hostage_exchange' else row for r in d['events']]
        print('after', len(row))
json.dump(d, open(p, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)

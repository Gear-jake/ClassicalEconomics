import struct, json, sys, os
p = r'D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3841943922/Worldfall/models/animal_civtransit_air_missile.glb'
d = open(p, 'rb').read()
magic, ver, ln = struct.unpack('<III', d[:12])
jl, jt = struct.unpack('<II', d[12:20])
j = json.loads(d[20:20+jl])
print('ver', ver, 'bytes', ln)
print('meshes', len(j.get('meshes', [])), 'nodes', len(j.get('nodes', [])), 'materials', len(j.get('materials', [])), 'images', len(j.get('images', [])), 'textures', len(j.get('textures', [])))
print('node names', [n.get('name') for n in j.get('nodes', [])][:6])
print('scene nodes', j.get('scenes', [{}])[0].get('nodes'))
for i, a in enumerate(j.get('accessors', [])):
    if a.get('type') == 'VEC3' and 'min' in a:
        print('accessor', i, 'min', a['min'], 'max', a['max'])
        break
print('materials sample', json.dumps(j.get('materials', [])[:2])[:400])
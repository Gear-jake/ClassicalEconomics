import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = '                if (mode == "kingdom") { SyncKingdoms(); HidePrefix("C"); HidePrefix("A"); }'
new = '''                // 【2026-11-20 照原版】拉近到生物级别时国名/联盟名要收起（原版 NameplateManager 也按缩放淡出）
                float zNow = 30f;
                try { zNow = MoveCamera.instance.main_camera.orthographicSize; } catch (Exception) { }
                bool zoomedIn = zNow <= 18f;
                if (mode == "kingdom") { if (zoomedIn) { HidePrefix("K"); HidePrefix("A"); } else { SyncKingdoms(); HidePrefix("A"); } HidePrefix("C"); }'''
if old in s:
    s = s.replace(old, new, 1)
    print('ZOOM HIDE OK')
else: print('MISS')
s2 = s.replace('else if (mode == "alliance") { SyncAlliances(); HidePrefix("C"); HidePrefix("K"); }', 'else if (mode == "alliance") { if (zoomedIn) { HidePrefix("K"); HidePrefix("A"); } else { SyncAlliances(); HidePrefix("C"); HidePrefix("K"); } }')
if s2 != s: print('ALLIANCE ZOOM OK'); s = s2
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 镜头移动 / 定时强制重画（修「拉回来缺块」「政治变化不更新」）
anchor = '            if(Time.unscaledTime>=scanAt){scanAt=Time.unscaledTime+.15f;Scan();'
add = '''            // 【2026-11-20 修两个可见性问题】
            //   ① 只画可见块很省，但镜头拉回来时那些块没进过队列 ⇒ 缺块；
            //   ② 政治变化（易主/结盟/开战）不一定改变 source ⇒ 画面不动。
            // 对策：镜头移动超过阈值 → 全部可见块重画；另外每 1.2 秒兜底一次全量可见重画。
            try
            {
                Vector3 camNow = MoveCamera.instance.main_camera.transform.position;
                if ((camNow - _lastCam).sqrMagnitude > 0.25f)
                {
                    _lastCam = camNow;
                    whole = true;
                }
            }
            catch (Exception) { }
            if (Time.unscaledTime >= _forceWholeAt) { _forceWholeAt = Time.unscaledTime + 1.2f; whole = true; }
'''
if anchor in s:
    s = s.replace(anchor, add + anchor, 1)
    print('DRAW HOOK OK')
else: print('DRAW ANCHOR MISS')
if '_lastCam' not in s:
    s = s.replace('        private static bool whole=true,painting;', '        private static bool whole=true,painting;\n        private static Vector3 _lastCam;\n        private static float _forceWholeAt;')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# 2) 城名：去掉缩放门槛，村镇图层一律显示
p2 = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
t = io.open(p2, encoding='utf-8').read()
old = '''                    // 【2026-11-20 修】村镇图层就是要看城名：只在极端拉远（>60）才隐藏，正常缩放一律显示
                    if (zm <= 60f) SyncCities(); else HidePrefix("C");'''
new = '''                    // 【2026-11-20 再修】村镇图层一律显示城名（不再按缩放隐藏）
                    SyncCities();'''
if old in t:
    t = t.replace(old, new)
    print('CITY ALWAYS OK')
else: print('CITY ANCHOR MISS')
io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)
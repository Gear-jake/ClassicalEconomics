import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/docs/交接-2026-11-21-地图渲染与后续开发.md'
s = io.open(p, encoding='utf-8').read()
a_old = '首帧 `whole` 把全部块按块级平铺画了一遍；'
a_new = '首帧 `whole` 把「zone.visible == true 的块」按块级平铺画了一遍（第 259 行的可见性过滤）；'
s = s.replace(a_old, a_new)
b_old = '**验证方式**：切图层后观察是否整幅图在 ~1 秒内逐段变平滑（而不是只有一部分）。'
b_new = '**候选修复 B（若 A 无效则改这条）**：去掉第 259 行的可见性过滤（或只在非 whole 时过滤）：\n\n```csharp\n// 现状\nforeach(var zone in calculator.zones) if(zone.visible) repaint.Add(zone.id);\n\n// 候选：whole 重画不做可见性过滤（每次切层只做一次，成本可接受）\nforeach(var zone in calculator.zones) repaint.Add(zone.id);\n```\n\n**如何区分 A / B**：\n1. 先只改 A，重启后切图层（**不动镜头**）：整幅图在 ~1 秒内逐段变平滑 → A 生效，结束。\n2. 若仍有区域完全没变色 → 再改 B（A 保留）：全部区域都有图层色 → B 生效（可见性过滤是元凶）。\n3. 若仍缺 → 这些块在 Scan 阶段就没进 source[]，去查 Scan() 对 zone.city == null 的处理。\n\n**验证方式**：切图层后观察是否整幅图在 ~1 秒内逐段变平滑（而不是只有一部分）。'
s = s.replace(b_old, b_new)
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('OK', len(s))
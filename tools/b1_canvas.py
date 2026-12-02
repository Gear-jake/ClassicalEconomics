import io, re
root = r'E:/code/new/工程/wb/ClassicalEconomics/'

# 1) BorderCanvas：改成一维长度 + Set(t,color)，保留 Rebuild/Publish
p = root + 'Core/Map/CityBorderMap.Canvas.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('''        internal static void Ensure(int width, int height)
        {
            if (width <= 0 || height <= 0) return;
            if (_ready && Width == width && Height == height) return;
            Width = width;
            Height = height;
            _canvas = new Color32[width * height];''', '''        internal static void Ensure(int length)
        {
            if (length <= 0) return;
            if (_ready && _canvas.Length == length) return;
            _canvas = new Color32[length];''')
s = s.replace('        internal static int Width { get; private set; }\n        internal static int Height { get; private set; }\n', '')
s = s.replace('''        /// <summary>标记单个像素为脏。</summary>''', '''        /// <summary>直接写入一个像素并登记为待回写（B1 使用）。</summary>
        internal static void Set(int t, Color32 c)
        {
            if (t < 0 || t >= _canvas.Length) return;
            _canvas[t] = c;
            _pending.Add(t);
        }

        /// <summary>标记单个像素为脏。</summary>''')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# 2) 开关：配置默认 true，并支持 border_canvas.txt 覆盖(0/1)
p2 = root + 'Models/UnrestConfig.cs'
t = io.open(p2, encoding='utf-8').read()
t = t.replace('public bool BorderCanvasEnabled = false;', 'public bool BorderCanvasEnabled = true;')
io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)

# 3) CityBorderMap：pixels 写入改走画布 + Ensure 画布 + flush 后原子回写
p3 = root + 'Core/Map/CityBorderMap.cs'
u = io.open(p3, encoding='utf-8').read()
u = u.replace('                calculator.pixels[t]=result;',
              '                if (BorderCanvas.Enabled) BorderCanvas.Set(t, result); else calculator.pixels[t]=result;')
u = u.replace('            paintSource=new long[calc.zones.Count];',
              '            if (BorderCanvas.Enabled) BorderCanvas.Ensure(calc.pixels.Length);\n            paintSource=new long[calc.zones.Count];')
u = u.replace('repaint.Clear();calculator.setDirty();',
              'repaint.Clear();if (BorderCanvas.Enabled) BorderCanvas.Publish(calculator.pixels);calculator.setDirty();')
io.open(p3, 'w', encoding='utf-8', newline='\n').write(u)
print('PATCHED')
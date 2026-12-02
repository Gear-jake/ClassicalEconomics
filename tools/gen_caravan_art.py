# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os

ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / 'GameResources' / 'art'
UNIT = ART / 'units' / 'ce_caravan'
PH = ART / 'placeholders'
for d in (UNIT, PH):
    d.mkdir(parents=True, exist_ok=True)

def font(size):
    for p in ('C:/Windows/Fonts/msyh.ttc', 'C:/Windows/Fonts/simhei.ttf', 'C:/Windows/Fonts/arial.ttf'):
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, size)
            except Exception:
                pass
    return ImageFont.load_default()

CELL = 32

def draw_caravan(frame, direction):
    im = Image.new('RGBA', (CELL, CELL), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    hide, hide_d, hide_l = (168, 124, 74, 255), (122, 86, 50, 255), (204, 162, 108, 255)
    sack, sack_d, strap = (96, 66, 40, 255), (64, 44, 26, 255), (206, 176, 104, 255)
    leg = frame % 2
    body_y = 15
    facing_left = direction in (3, 4, 5)
    facing_front = direction == 2
    near = direction in (1, 2, 3)
    legs = [(11, 21, 2, 7), (18, 21, 2, 7)]
    for i, (lx, ly, lw, lh) in enumerate(legs):
        swing = -1 if (leg == 0 and i == 0) or (leg == 1 and i == 1) else 0
        d.rectangle([lx + swing, ly, lx + lw + swing - 1, ly + lh - 1], fill=hide_d)
        d.rectangle([lx + swing, ly + lh - 2, lx + lw + swing - 1, ly + lh - 1], fill=(52, 36, 22, 255))
    if facing_front or direction == 6:
        d.rounded_rectangle([10, body_y - 2, 21, body_y + 8], radius=3, fill=hide)
        d.rectangle([10, body_y - 2, 21, body_y + 1], fill=hide_l)
        d.rounded_rectangle([6, body_y, 9, body_y + 7], radius=1, fill=sack)
        d.rounded_rectangle([22, body_y, 25, body_y + 7], radius=1, fill=sack_d)
        if facing_front:
            d.rounded_rectangle([13, body_y - 8, 18, body_y - 1], radius=2, fill=hide)
            d.point((14, body_y - 7), fill=(28, 20, 14, 255))
            d.point((17, body_y - 7), fill=(28, 20, 14, 255))
        else:
            d.rectangle([14, body_y - 6, 17, body_y - 2], fill=hide_d)
    else:
        x0, x1 = 8, 23
        d.rounded_rectangle([x0, body_y - 1, x1, body_y + 7], radius=3, fill=hide)
        d.rectangle([x0, body_y - 1, x1, body_y + 1], fill=hide_l)
        if facing_left:
            d.rounded_rectangle([x0 + 2, body_y + 1, x0 + 7, body_y + 6], radius=1, fill=sack)
            d.rounded_rectangle([x0 + 8, body_y + 1, x0 + 12, body_y + 6], radius=1, fill=sack_d)
            d.rectangle([x0 - 1, body_y - 6, x0 + 2, body_y + 1], fill=hide)
            d.rounded_rectangle([x0 - 4, body_y - 8, x0 + 1, body_y - 4], radius=2, fill=hide)
            d.point((x0 - 3, body_y - 7), fill=(28, 20, 14, 255))
            d.line([(x1 + 1, body_y - 1), (x1 + 3, body_y + 3)], fill=hide_d, width=1)
        else:
            d.rounded_rectangle([x1 - 7, body_y + 1, x1 - 2, body_y + 6], radius=1, fill=sack)
            d.rounded_rectangle([x0 + 3, body_y + 1, x0 + 7, body_y + 6], radius=1, fill=sack_d)
            d.rectangle([x1 - 2, body_y - 6, x1 + 1, body_y + 1], fill=hide)
            d.rounded_rectangle([x1 - 1, body_y - 8, x1 + 4, body_y - 4], radius=2, fill=hide)
            d.point((x1 + 2, body_y - 7), fill=(28, 20, 14, 255))
            d.line([(x0 - 1, body_y - 1), (x0 - 3, body_y + 3)], fill=hide_d, width=1)
        cx = (x0 + x1) // 2
        d.rectangle([cx - 1, body_y + 1, cx, body_y + 2], fill=strap)
    if near:
        d.rectangle([12, body_y + 8, 19, body_y + 8], fill=(90, 64, 40, 120))
    return im

def sheet(name, frames, dirs=8):
    out = Image.new('RGBA', (CELL * frames, CELL * dirs), (0, 0, 0, 0))
    for dr in range(dirs):
        for f in range(frames):
            out.paste(draw_caravan(f, dr), (f * CELL, dr * CELL))
    out.save(UNIT / name)

sheet('walk_8dir.png', 4)
sheet('idle_8dir.png', 2)
sheet('attack_8dir.png', 3)
sheet('swim_8dir.png', 4)

im = Image.new('RGBA', (64, 64), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
d.rounded_rectangle([1, 1, 62, 62], radius=9, fill=(34, 30, 24, 255), outline=(198, 168, 96, 255), width=2)
d.rounded_rectangle([4, 4, 59, 59], radius=6, outline=(96, 82, 52, 255), width=1)
hide, hide_d, hide_l = (176, 130, 78, 255), (126, 88, 52, 255), (212, 170, 114, 255)
sack, sack_d = (98, 68, 42, 255), (66, 46, 28, 255)
d.rounded_rectangle([14, 26, 47, 42], radius=7, fill=hide)
d.rectangle([14, 26, 47, 30], fill=hide_l)
d.rectangle([14, 36, 47, 42], fill=hide_d)
d.rounded_rectangle([10, 31, 20, 40], radius=3, fill=sack)
d.rounded_rectangle([41, 31, 51, 40], radius=3, fill=sack_d)
d.rectangle([44, 13, 50, 28], fill=hide)
d.rounded_rectangle([40, 8, 53, 18], radius=4, fill=hide)
d.rectangle([41, 9, 52, 11], fill=hide_l)
d.point((47, 13), fill=(24, 18, 12, 255))
d.rectangle([12, 24, 14, 30], fill=hide_d)
for lx in (18, 28, 36, 44):
    d.rectangle([lx, 42, lx + 3, 52], fill=hide_d)
    d.rectangle([lx, 50, lx + 3, 52], fill=(48, 34, 20, 255))
d.line([(13, 30), (8, 38)], fill=hide_d, width=2)
im.save(UNIT / 'portrait_64.png')

im = Image.new('RGBA', (32, 32), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
d.ellipse([1, 1, 30, 30], fill=(52, 40, 26, 255), outline=(214, 178, 96, 255), width=2)
art = draw_caravan(0, 0).crop((6, 4, 28, 28)).resize((24, 24), Image.NEAREST)
im.paste(art, (4, 4), art)
im.save(UNIT / 'path_icon_32.png')

manifest = []

def ph(name, w, h, title, sub, cols, rows, cell):
    im = Image.new('RGBA', (w, h), (26, 30, 28, 255))
    d = ImageDraw.Draw(im)
    for x in range(0, w, 16):
        d.line([(x, 0), (x, h)], fill=(34, 40, 36, 255))
    for y in range(0, h, 16):
        d.line([(0, y), (w, y)], fill=(34, 40, 36, 255))
    d.rectangle([0, 0, w - 1, h - 1], outline=(120, 132, 108, 255), width=2)
    if cols and rows and cell:
        for r in range(rows):
            for c in range(cols):
                d.rectangle([c * cell, r * cell, c * cell + cell - 1, r * cell + cell - 1], outline=(86, 196, 148, 140), width=1)
    small = w <= 48
    f1 = font(max(9, min(20, int(w / 3.2) if small else int(w / 18))))
    f2 = font(max(8, min(15, int(w / 4.0) if small else int(w / 26))))
    s2 = str(w) + 'x' + str(h)
    if w <= 32:
        # 32px 及以下只放一个字，保证一眼看得出是占位
        ch = title[0] if title else '?'
        fc = font(max(10, int(w * 0.55)))
        tw = d.textlength(ch, font=fc)
        d.text(((w - tw) / 2, (h - fc.size) / 2 - 1), ch, font=fc, fill=(240, 232, 196, 255))
    elif small:
        tw = d.textlength(title, font=f1)
        d.text(((w - tw) / 2, h / 2 - f1.size * 0.6), title, font=f1, fill=(240, 232, 196, 255))
    else:
        tw = d.textlength(title, font=f1)
        d.text(((w - tw) / 2, h / 2 - 18), title, font=f1, fill=(240, 232, 196, 255))
        if sub:
            sw = d.textlength(sub, font=f2)
            d.text(((w - sw) / 2, h / 2 + 6), sub, font=f2, fill=(150, 200, 170, 255))
        sw2 = d.textlength(s2, font=f2)
        d.text(((w - sw2) / 2, h - 24), s2, font=f2, fill=(180, 186, 160, 255))
    im.save(PH / name)
    grid = (str(cols) + 'x' + str(rows) + ' 格') if cols else ''
    manifest.append((name, s2, title, sub, grid))

for anim, frames in (('walk', 4), ('idle', 2), ('attack', 3), ('swim', 4), ('die', 3), ('sit', 2)):
    ph('unit_caravan_' + anim + '_8dir.png', 32 * frames, 256, '商队 ' + anim + ' 8向', '32px/格', frames, 8, 32)
for anim, frames in (('walk', 4), ('idle', 2), ('sail', 4)):
    ph('unit_ship_' + anim + '_8dir.png', 32 * frames, 256, '商船 ' + anim + ' 8向', '32px/格', frames, 8, 32)
for sid, zh in (('beer', '麦酒'), ('pottery', '陶器'), ('ironware', '铁器'), ('textile', '织物'),
                ('honey', '蜂蜜'), ('herbs', '草药'), ('fur', '皮毛'), ('spice', '香料')):
    ph('cargo_' + sid + '_64.png', 64, 64, zh, '货物图标', 0, 0, 0)
ph('cargo_generic_64.png', 64, 64, '杂货', '货物图标', 0, 0, 0)
for key, zh in (('overview', '概览'), ('econ', '经济'), ('city', '城市'), ('pop', '人口'),
                ('policy', '政策'), ('military', '军事'), ('diplo', '外交')):
    ph('nav_' + key + '_32.png', 32, 32, zh, '导航', 0, 0, 0)
for key, zh in (('caravan', '商队'), ('market', '市场'), ('treasury', '财政'), ('specialty', '特产'),
                ('route', '路线'), ('cargo', '货物')):
    ph('section_' + key + '_24.png', 24, 24, zh, '分节', 0, 0, 0)
ph('panel_emblem_128.png', 128, 128, '面板徽章', '标题左侧', 0, 0, 0)
ph('route_marker_48.png', 48, 48, '路线节点', '陆/海', 0, 0, 0)
ph('caravan_badge_32.png', 32, 32, '商队徽记', '地图标记', 0, 0, 0)
ph('minimap_dot_8.png', 8, 8, '点', '小地图', 0, 0, 0)
ph('portrait_frame_72.png', 72, 72, '头像框', '人物', 0, 0, 0)
ph('stamp_cargo_96.png', 96, 96, '货运章', '票据', 0, 0, 0)

(ROOT / 'docs').mkdir(exist_ok=True)
lines = []
lines.append('# 美术资源与占位符清单')
lines.append('')
lines.append('- GameResources/art/units/ce_caravan/ ：我自绘的商队生物（8 方向像素图）')
lines.append('- GameResources/art/placeholders/ ：占位符，请同名同尺寸重画后覆盖')
lines.append('')
lines.append('## 一、自绘商队生物')
lines.append('')
lines.append('| 文件 | 尺寸 | 说明 |')
lines.append('|---|---|---|')
lines.append('| walk_8dir.png | 256x128 | 8 方向 x 4 帧，每格 32x32；行序：东、东南、南、西南、西、西北、北、东北 |')
lines.append('| idle_8dir.png | 128x128 | 8 方向 x 2 帧 |')
lines.append('| attack_8dir.png | 96x128 | 8 方向 x 3 帧 |')
lines.append('| swim_8dir.png | 128x128 | 8 方向 x 4 帧 |')
lines.append('| portrait_64.png | 64x64 | 头像 |')
lines.append('| path_icon_32.png | 32x32 | 地图与列表图标 |')
lines.append('')
lines.append('配色：骡体 #A87C4A / 暗部 #7A5A32 / 亮部 #CCA26C / 鞍袋 #60422A / 扣具 #CEB068')
lines.append('')
lines.append('## 二、占位符（请替换）')
lines.append('')
lines.append('| 文件 | 尺寸 | 用途 | 备注 |')
lines.append('|---|---|---|---|')
for name, size, title, sub, grid in manifest:
    lines.append('| ' + name + ' | ' + size + ' | ' + title + ' | ' + sub + ' ' + grid + ' |')
lines.append('')
lines.append('## 三、约定')
lines.append('')
lines.append('1. 同名同尺寸覆盖即可，代码无需改动。')
lines.append('2. 8 方向图集行序固定：东、东南、南、西南、西、西北、北、东北。')
lines.append('3. 单格 32x32，图形内缩 2px，避免相邻帧粘连。')
lines.append('4. PNG 带透明通道，颜色 4-6 色，贴合原版像素风。')
(ROOT / 'docs' / 'art-placeholders.md').write_text('\n'.join(lines), encoding='utf-8')
print('ART_OK placeholders=' + str(len(manifest)))

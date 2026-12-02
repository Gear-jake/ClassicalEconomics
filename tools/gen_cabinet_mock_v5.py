# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
OUT.mkdir(parents=True, exist_ok=True)
W, H = 1440, 880

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc', 'C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, sz)
            except Exception:
                pass
    return ImageFont.load_default()

plate = Image.open(ROOT / 'GameResources' / 'ui' / 'panels' / 'kingdom_plate_v2.png').convert('RGBA').resize((W, H), Image.LANCZOS)

THEMES = {
    'paper': dict(
        card=(238, 231, 210, 252), card_line=(158, 146, 118, 245), title=(120, 30, 28, 255),
        text=(44, 40, 34, 255), muted=(96, 90, 78, 255), sub=(128, 120, 104, 255),
        nav_bg=(238, 231, 210, 252), nav_line=(158, 146, 118, 245), nav_text=(44, 40, 34, 255),
        gold=(128, 88, 26, 255), cyan=(20, 84, 100, 255), orange=(148, 70, 16, 255), red=(140, 34, 32, 255),
        head=(120, 30, 28, 255)),
    'brass': dict(
        card=(18, 32, 36, 232), card_line=(176, 148, 96, 235), title=(232, 204, 138, 255),
        text=(238, 242, 232, 255), muted=(162, 174, 160, 255), sub=(126, 138, 126, 255),
        nav_bg=(10, 22, 24, 215), nav_line=(120, 132, 108, 180), nav_text=(250, 238, 198, 255),
        gold=(226, 196, 130, 255), cyan=(94, 200, 216, 255), orange=(232, 150, 76, 255), red=(226, 88, 90, 255),
        head=(226, 196, 130, 255)),
}

def render(theme_name):
    t = THEMES[theme_name]
    ov = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov, 'RGBA')

    d.text((W / 2 - 40, 20), '内 阁', font=font(28), fill=t['head'])
    d.ellipse([W - 52, 10, W - 18, 44], fill=(120, 36, 38, 240), outline=(236, 210, 150, 255), width=2)
    d.text((W - 43, 16), 'X', font=font(17), fill=(250, 244, 220, 255))

    # 君主条
    ry = 64
    d.rounded_rectangle([74, ry, W - 74, ry + 76], radius=6, fill=t['card'], outline=t['card_line'], width=1)
    d.rounded_rectangle([88, ry + 8, 148, ry + 68], radius=6, fill=(38, 32, 24, 245), outline=(226, 196, 130, 220), width=2)
    d.ellipse([102, ry + 18, 134, ry + 50], fill=(196, 176, 132, 255))
    d.rectangle([106, ry + 46, 130, ry + 62], fill=(120, 96, 60, 255))
    d.text((160, ry + 10), '毛竹', font=font(22), fill=t['gold'])
    d.text((208, ry + 18), '第 18 年 · 在位 12 年 · 军国主义', font=font(13), fill=t['muted'])
    d.text((160, ry + 42), '国库 12,340 金   ·   稳定度 100   ·   凌国', font=font(13), fill=t['text'])
    d.text((W - 380, ry + 12), '换国冷却', font=font(12), fill=t['sub'])
    d.text((W - 380, ry + 28), '8 年后可再更换', font=font(14), fill=t['orange'])
    d.text((W - 220, ry + 12), '结算', font=font(12), fill=t['sub'])
    d.text((W - 220, ry + 28), '第 12 年 已完成', font=font(14), fill=t['cyan'])

    # 左导航
    nx, ny = 74, 156
    d.rounded_rectangle([nx, ny, nx + 132, ny + 250], radius=6, fill=t['nav_bg'], outline=t['nav_line'], width=1)
    for i, n in enumerate(['御前', '政策', '法令', '外交', '经济线']):
        y = ny + 10 + i * 46
        on = (i == 0)
        d.rounded_rectangle([nx + 8, y, nx + 124, y + 38], radius=4,
                            fill=(150, 108, 48, 255) if on else ((222, 213, 190, 255) if theme_name == 'paper' else (30, 44, 40, 120)),
                            outline=t['gold'] if on else t['card_line'], width=1)
        d.text((nx + 24, y + 9), n, font=font(16), fill=(250, 244, 220, 255) if on else t['nav_text'])

    def card(x, y, w, h, title, tag=''):
        d.rounded_rectangle([x, y, x + w, y + h], radius=6, fill=t['card'], outline=t['card_line'], width=2 if theme_name == 'brass' else 1)
        d.line([x + 8, y + 2, x + w - 8, y + 2], fill=t['card_line'], width=1)
        d.text((x + 14, y + 9), title, font=font(15), fill=t['title'])
        if tag:
            tw = d.textlength(tag, font=font(12))
            d.text((x + w - 14 - tw, y + 11), tag, font=font(12), fill=t['sub'])
        if theme_name == 'brass':
            for cx, cy, sx, sy in ((x + 4, y + 4, 1, 1), (x + w - 4, y + 4, -1, 1), (x + 4, y + h - 4, 1, -1), (x + w - 4, y + h - 4, -1, -1)):
                d.line([(cx, cy), (cx + sx * 10, cy)], fill=t['card_line'], width=1)
                d.line([(cx, cy), (cx, cy + sy * 10)], fill=t['card_line'], width=1)

    def kv(x, y, w, label, value, col=None):
        d.text((x, y), label, font=font(13), fill=t['muted'])
        v = value
        tw = d.textlength(v, font=font(14))
        d.text((x + w - tw, y - 1), v, font=font(14), fill=col or t['text'])

    cx1, cw = 222, 740
    rail_x = cx1 + cw + 16
    rail_w = W - 74 - rail_x

    card(cx1, 156, cw, 130, '收支摘要', '本年')
    for i, (n, v, c, s) in enumerate([('收入', '+2,120', t['cyan'], '较上年 +6%'), ('支出', '-1,308', t['orange'], '较上年 +2%'), ('净额', '+812', t['gold'], '连续 3 年为正')]):
        bx = cx1 + 16 + i * 240
        d.rounded_rectangle([bx, 194, bx + 222, 272], radius=5,
                            fill=(226, 218, 196, 255) if theme_name == 'paper' else (36, 52, 52, 200),
                            outline=t['card_line'], width=1)
        d.text((bx + 12, 202), n, font=font(12), fill=t['muted'])
        d.text((bx + 12, 222), v, font=font(24), fill=c)
        d.text((bx + 12, 252), s, font=font(10), fill=t['sub'])

    card(cx1, 298, cw, 150, '收支构成')
    for i, (l, v, c) in enumerate([('税收', '1,420', t['text']), ('贸易', '540', t['text']), ('垄断', '160', t['gold']), ('损耗', '-48', t['red'])]):
        kv(cx1 + 16, 336 + i * 26, 350, l, v, c)
    for i, (l, v, c) in enumerate([('军费', '620', t['text']), ('建设', '380', t['text']), ('行政', '220', t['text']), ('救济', '88', t['text'])]):
        kv(cx1 + 390, 336 + i * 26, 330, l, v, c)

    card(cx1, 460, cw, 168, '近期史书', '近 4 条')
    for i, (yr, s) in enumerate([('第 12 年', '与越国签订通商条约'), ('第 11 年', '颁布庆典法令，稳定度 +4'), ('第 9 年', '认领凌国，继承金库 3,200 金'), ('第 6 年', '麦酒垄断生效，年入 +160')]):
        y = 496 + i * 30
        d.text((cx1 + 18, y), yr, font=font(12), fill=t['sub'])
        d.text((cx1 + 96, y), s, font=font(13), fill=t['text'])

    card(cx1, 640, cw, 132, '当前治理', '两步确认')
    d.rounded_rectangle([cx1 + 16, 676, cx1 + 250, 712], radius=4, fill=(122, 38, 40, 235), outline=(226, 120, 110, 220), width=1)
    d.text((cx1 + 34, 684), '退出国家扮演（需二次确认）', font=font(13), fill=(252, 232, 228, 255))
    d.text((cx1 + 16, 722), '退出后金库清零、政策解除，可随时重新认领', font=font(11), fill=t['sub'])

    card(rail_x, 156, rail_w, 210, '朝局')
    if theme_name == 'brass':
        d.text((rail_x + rail_w - 120, 300), '凌', font=font(72), fill=(226, 196, 130, 26))
    for i, (l, v, c) in enumerate([('稳定度', '100', t['gold']), ('压力', '12', t['text']), ('军力', '8 支军团', t['text']), ('港口城', '3 座', t['text']), ('待决国事', '0 件', t['sub'])]):
        kv(rail_x + 16, 196 + i * 30, rail_w - 32, l, v, c)
    d.text((rail_x + 16, 350), '国事在「朝议」独立窗口中裁决', font=font(10), fill=t['sub'])

    card(rail_x, 382, rail_w, 196, '快捷诏令')
    for i, s in enumerate(['召见枢臣', '巡视城防', '颁布庆典', '接见使节']):
        bx = rail_x + 16 + (i % 2) * 178
        by = 420 + (i // 2) * 56
        d.rounded_rectangle([bx, by, bx + 168, by + 44], radius=5,
                            fill=(228, 220, 198, 255) if theme_name == 'paper' else (48, 58, 70, 235),
                            outline=t['card_line'], width=1)
        tw = d.textlength(s, font=font(13))
        d.text((bx + (168 - tw) / 2, by + 12), s, font=font(13), fill=t['text'])

    card(rail_x, 594, rail_w, 178, '史书口径')
    for i, s in enumerate(['御前：国事与财政大事', '政策：每次升降档', '法令：诏令与营建', '外交：条约与战和']):
        d.text((rail_x + 18, 632 + i * 30), '· ' + s, font=font(12), fill=t['muted'])

    Image.alpha_composite(plate, ov).save(OUT / ('cabinet_theme_%s.png' % theme_name))

render('paper')
render('brass')
print('THEME_OK')

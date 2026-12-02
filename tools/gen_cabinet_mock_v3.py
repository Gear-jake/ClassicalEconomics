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

GOLD = (226, 196, 130, 255); CYAN = (94, 200, 216, 255); ORANGE = (232, 150, 76, 255)
RED = (226, 88, 90, 255); TXT = (238, 242, 232, 255); MUTED = (162, 174, 160, 255); SUB = (126, 138, 126, 255)

plate = Image.open(ROOT / 'GameResources' / 'ui' / 'panels' / 'kingdom_plate_v2.png').convert('RGBA').resize((W, H), Image.LANCZOS)

def render(page, nav_index):
    ov = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov, 'RGBA')

    # 标题
    d.text((W / 2 - 40, 20), '内 阁', font=font(28), fill=GOLD)
    d.text((W - 96, 30), '凌国', font=font(18), fill=MUTED)
    d.ellipse([W - 52, 10, W - 18, 44], fill=(120, 36, 38, 240), outline=(236, 210, 150, 255), width=2)
    d.text((W - 43, 16), 'X', font=font(17), fill=(250, 244, 220, 255))

    # 君主条（角色扮演核心）
    ry = 64
    d.rounded_rectangle([26, ry, W - 26, ry + 76], radius=6, fill=(14, 26, 28, 225), outline=(120, 132, 108, 210), width=1)
    d.rounded_rectangle([40, ry + 8, 100, ry + 68], radius=6, fill=(38, 32, 24, 245), outline=(226, 196, 130, 220), width=2)
    d.ellipse([54, ry + 18, 86, ry + 50], fill=(196, 176, 132, 255))
    d.rectangle([58, ry + 46, 82, ry + 62], fill=(120, 96, 60, 255))
    d.text((112, ry + 10), '毛竹', font=font(22), fill=GOLD)
    d.text((160, ry + 18), '第 18 年 · 在位 12 年 · 军国主义', font=font(13), fill=MUTED)
    d.text((112, ry + 42), '国库 12,340 金   ·   稳定度 100   ·   待决事件 1', font=font(13), fill=TXT)
    d.text((W - 300, ry + 12), '换国冷却', font=font(12), fill=SUB)
    d.text((W - 300, ry + 28), '8 年后可再更换', font=font(14), fill=ORANGE)
    d.text((W - 150, ry + 12), '结算', font=font(12), fill=SUB)
    d.text((W - 150, ry + 28), '第 12 年 已完成', font=font(14), fill=CYAN)

    # 左导航
    nx, ny = 74, 156
    d.rounded_rectangle([nx, ny, nx + 132, ny + 250], radius=6, fill=(10, 22, 24, 215), outline=(110, 122, 100, 180), width=1)
    navs = ['御前', '政策', '法令', '外交', '经济线']
    for i, n in enumerate(navs):
        y = ny + 10 + i * 46
        on = (i == nav_index)
        d.rounded_rectangle([nx + 8, y, nx + 124, y + 38], radius=4,
                            fill=(104, 84, 44, 240) if on else (30, 44, 40, 120),
                            outline=(226, 196, 130, 255) if on else (90, 102, 86, 120), width=1)
        d.text((nx + 24, y + 9), n, font=font(16), fill=(250, 238, 198, 255) if on else (150, 162, 150, 255))

    def card(x, y, w, h, title, tag='', accent=None):
        d.rounded_rectangle([x, y, x + w, y + h], radius=6, fill=(18, 32, 36, 232),
                            outline=accent or (116, 126, 102, 200), width=2 if accent else 1)
        d.line([x + 8, y + 1, x + w - 8, y + 1], fill=(226, 196, 130, 150), width=1)
        d.text((x + 14, y + 9), title, font=font(15), fill=GOLD)
        if tag:
            tw = d.textlength(tag, font=font(12))
            d.text((x + w - 14 - tw, y + 11), tag, font=font(12), fill=SUB)

    def kv(x, y, w, label, value, col=TXT):
        d.text((x, y), label, font=font(13), fill=MUTED)
        tw = d.textlength(value, font=font(14))
        d.text((x + w - tw, y - 1), value, font=font(14), fill=col)

    cx1, cw = 222, 740
    rail_w = 388
    rail_x = cx1 + cw + 16

    if page == 0:
        card(cx1, 156, cw, 130, '收支摘要', '本年')
        for i, (n, v, c, s) in enumerate([('收入', '+2,120', CYAN, '较上年 +6%'), ('支出', '-1,308', ORANGE, '较上年 +2%'), ('净额', '+812', GOLD, '连续 3 年为正')]):
            bx = cx1 + 16 + i * 190
            d.rounded_rectangle([bx, 194, bx + 172, 272], radius=5, fill=(36, 52, 52, 200), outline=(120, 130, 108, 150), width=1)
            d.text((bx + 12, 202), n, font=font(12), fill=MUTED)
            d.text((bx + 12, 222), v, font=font(24), fill=c)
            d.text((bx + 12, 252), s, font=font(10), fill=SUB)

        card(cx1, 298, cw, 150, '收支构成')
        for i, (l, v, c) in enumerate([('税收', '1,420', TXT), ('贸易', '540', TXT), ('垄断', '160', GOLD), ('损耗', '-48', RED)]):
            kv(cx1 + 16, 336 + i * 26, 270, l, v, c)
        for i, (l, v, c) in enumerate([('军费', '620', TXT), ('建设', '380', TXT), ('行政', '220', TXT), ('救济', '88', TXT)]):
            kv(cx1 + 320, 336 + i * 26, 256, l, v, c)

        card(cx1, 460, cw, 168, '近期史书', '近 4 条')
        for i, (yr, t) in enumerate([('第 12 年', '与越国签订通商条约'), ('第 11 年', '颁布庆典法令，稳定度 +4'), ('第 9 年', '认领凌国，继承金库 3,200 金'), ('第 6 年', '麦酒垄断生效，年入 +160')]):
            y = 496 + i * 30
            d.text((cx1 + 18, y), yr, font=font(12), fill=SUB)
            d.text((cx1 + 96, y), t, font=font(13), fill=TXT)

        card(cx1, 640, cw, 132, '当前治理', '两步确认')
        d.rounded_rectangle([cx1 + 16, 676, cx1 + 250, 712], radius=4, fill=(104, 34, 36, 235), outline=(226, 88, 90, 220), width=1)
        d.text((cx1 + 34, 684), '退出国家扮演（需二次确认）', font=font(13), fill=(250, 226, 226, 255))
        d.text((cx1 + 16, 722), '退出后金库清零、政策解除，可随时重新认领', font=font(11), fill=SUB)

        # 右轨：待决事件（RP 核心）
        card(rail_x, 156, rail_w, 196, '待决事件 · 1', '需要国王裁决', accent=(200, 120, 60, 230))
        d.text((rail_x + 16, 196), '盐税之争', font=font(17), fill=ORANGE)
        d.text((rail_x + 16, 222), '沿海盐商请求减免盐税，国库将少收 120 金，', font=font(12), fill=TXT)
        d.text((rail_x + 16, 240), '但沿海三城稳定度可回升 6 点。', font=font(12), fill=TXT)
        for i, (t, bg) in enumerate([('准奏 · 减税', (52, 92, 62, 235)), ('驳回 · 维持', (86, 62, 40, 235))]):
            d.rounded_rectangle([rail_x + 16 + i * 178, 274, rail_x + 16 + i * 178 + 168, 310], radius=5, fill=bg, outline=(150, 160, 128, 190), width=1)
            tw = d.textlength(t, font=font(13))
            d.text((rail_x + 16 + i * 178 + (168 - tw) / 2, 283), t, font=font(13), fill=(240, 246, 236, 255))
        d.text((rail_x + 16, 322), '过期未决将自动驳回（第 14 年前）', font=font(10), fill=SUB)

        card(rail_x, 368, rail_w, 190, '朝局')
        for i, (l, v, c) in enumerate([('君主威望', '72 / 100', GOLD), ('民心', '稳定 100 · 压力 12', TXT), ('枢臣', '3 人在位', TXT), ('军力', '8 支军团', TXT)]):
            kv(rail_x + 16, 406 + i * 30, rail_w - 32, l, v, c)

        card(rail_x, 574, rail_w, 198, '快捷诏令')
        for i, t in enumerate(['召见枢臣', '巡视城防', '颁布庆典', '接见使节']):
            bx = rail_x + 16 + (i % 2) * 178
            by = 612 + (i // 2) * 56
            d.rounded_rectangle([bx, by, bx + 168, by + 44], radius=5, fill=(48, 58, 70, 235), outline=(150, 160, 128, 180), width=1)
            tw = d.textlength(t, font=font(13))
            d.text((bx + (168 - tw) / 2, by + 12), t, font=font(13), fill=TXT)
    else:
        # 外交页：国家列表 -> 目标国详情
        card(cx1, 156, cw, 96, '出使 · 越国', '目标国')
        d.text((cx1 + 16, 194), '关系 敌对 · 军力 21 · 国库 986 金', font=font(14), fill=TXT)
        d.text((cx1 + 16, 218), '边境摩擦 3 次 · 未结盟 · 条约档位 1', font=font(12), fill=SUB)

        card(cx1, 268, cw, 152, '可执行的国策')
        for i, (t, bg) in enumerate([('宣战', (110, 40, 42, 235)), ('求和', (52, 92, 62, 235)), ('结盟', (52, 92, 62, 235)), ('提升条约', (48, 58, 70, 235))]):
            bx = cx1 + 16 + (i % 2) * 292
            by = 306 + (i // 2) * 56
            d.rounded_rectangle([bx, by, bx + 276, by + 44], radius=5, fill=bg, outline=(150, 160, 128, 180), width=1)
            tw = d.textlength(t, font=font(14))
            d.text((bx + (276 - tw) / 2, by + 12), t, font=font(14), fill=(240, 246, 236, 255))

        card(cx1, 436, cw, 150, '赠礼与使节')
        for i, (l, v, c) in enumerate([('赠礼 · 200 金', '关系 +8', GOLD), ('赠礼 · 500 金', '关系 +18', GOLD), ('派遣使节', '3 年后见效', TXT)]):
            kv(cx1 + 16, 474 + i * 30, cw - 32, l, v, c)

        card(cx1, 602, cw, 170, '各国概览', 'Top 4')
        for i, (n, rel, g) in enumerate([('越国', '敌对', '986 金'), ('宋国', '中立', '812 金'), ('陈国', '友好', '640 金'), ('卫国', '结盟', '520 金')]):
            y = 638 + i * 30
            d.rounded_rectangle([cx1 + 14, y, cx1 + cw - 14, y + 24], radius=3, fill=(255, 255, 255, 14) if i % 2 else (255, 255, 255, 6))
            d.text((cx1 + 24, y + 4), n, font=font(13), fill=TXT)
            d.text((cx1 + 200, y + 4), rel, font=font(12), fill=(ORANGE if rel == '敌对' else (CYAN if rel == '友好' or rel == '结盟' else MUTED)))
            tw = d.textlength(g, font=font(13))
            d.text((cx1 + cw - 24 - tw, y + 4), g, font=font(13), fill=GOLD)

        card(rail_x, 156, rail_w, 200, '外交口径')
        for i, t in enumerate(['宣战需稳定度 ≥ 40；', '求和需对方战意低于 30；', '结盟需关系 ≥ 友好；', '条约每提升一档，年贡 +20 金。']):
            d.text((rail_x + 18, 196 + i * 30), '· ' + t, font=font(12), fill=MUTED)

        card(rail_x, 372, rail_w, 200, '待决事件 · 0', '暂无')
        d.text((rail_x + 18, 412), '当前没有需要裁决的国事。', font=font(12), fill=SUB)

        card(rail_x, 588, rail_w, 184, '史书 · 外交')
        for i, (yr, t) in enumerate([('第 12 年', '与越国签订通商条约'), ('第 8 年', '与宋国边境摩擦'), ('第 5 年', '拒绝陈国结盟请求')]):
            d.text((rail_x + 18, 628 + i * 30), yr, font=font(12), fill=SUB)
            d.text((rail_x + 92, 628 + i * 30), t, font=font(13), fill=TXT)

    final = Image.alpha_composite(plate, ov)
    final.save(OUT / ('cabinet_v3_preview_%d.png' % page))

render(0, 0)
render(1, 3)
print('MOCK3_OK')

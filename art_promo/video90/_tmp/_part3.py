

# --------------------------------------------------------------- 分镜舞台
ROAD_RED = (214, 84, 66)
ROAD_PURPLE = (168, 122, 226)

# 商队路线（舞台归一化坐标，示意 A* 折线；后期合成，非游戏内截图）
ROAD_LAND = [(0.14, 0.66), (0.28, 0.54), (0.40, 0.50), (0.55, 0.46), (0.68, 0.38), (0.80, 0.31)]
ROAD_SEA = [(0.16, 0.30), (0.32, 0.42), (0.46, 0.56), (0.60, 0.66), (0.74, 0.72), (0.85, 0.64)]

CARD_ECO = None
CARD_KB = None


def build_stages():
    global CARD_ECO, CARD_KB
    s = load_src()
    ov, zo, kb, eco, led, pol, brd, cov = (s["ov"], s["zo"], s["kb"], s["eco"],
                                           s["led"], s["pol"], s["brd"], s["cov"])
    st = {}

    st["S01"] = cover_fit(ov.crop((380, 60, 2560, 1290)), SW, SH).convert("RGBA")

    stg = backdrop("map", blur=17, dark=0.32).copy()
    CARD_KB = place(stg, card(kb, 350, rect=(10, 0, 1030, 200), gain=1.05), 0.520, 0.450)
    st["S02"] = stg

    st["S03"] = cover_fit(zo.crop((560, 190, 2089, 1050)), SW, SH).convert("RGBA")
    st["S04"] = cover_fit(ov.crop((1000, 170, 2400, 958)), SW, SH).convert("RGBA")

    stg = cover_fit(zo.crop((300, 160, 2300, 1285)), SW, SH).convert("RGBA")
    st["S05"] = bake_route(stg, route_points(ROAD_LAND), ROAD_RED)

    stg = cover_fit(ov.crop((900, 150, 2360, 971)), SW, SH).convert("RGBA")
    st["S06"] = bake_route(stg, route_points(ROAD_SEA), ROAD_PURPLE)

    st["S07"] = cover_fit(ov.crop((700, 200, 2340, 1122)), SW, SH).convert("RGBA")

    stg = backdrop("map", blur=18, dark=0.34).copy()
    place(stg, card(kb, 430, rect=(10, 0, 1030, 200), gain=1.06), 0.500, 0.440)
    st["S08"] = stg

    stg = backdrop("map", blur=18, dark=0.30).copy()
    CARD_ECO = place(stg, card(eco, 760, rect=(0, 0, 1008, 692)), 0.470, 0.440)
    st["S09"] = stg

    stg = backdrop("map", blur=20, dark=0.34).copy()
    place(stg, card(eco, 560, rect=(470, 268, 1008, 436)), 0.500, 0.440)
    st["S10"] = stg

    st["S11"] = backdrop("zoom", blur=20, dark=0.26)
    st["S12"] = backdrop("map", blur=22, dark=0.24)

    stg = backdrop("zoom", blur=16, dark=0.34).copy()
    place(stg, card(led, 800, rect=(14, 120, 694, 700)), 0.455, 0.430)
    st["S13"] = stg

    stg = backdrop("map", blur=20, dark=0.36).copy()
    place(stg, card(led, 900, rect=(14, 360, 694, 528)), 0.440, 0.420)
    st["S14"] = stg

    stg = backdrop("pol", blur=16, dark=0.28).copy()
    place(stg, card(pol, 900, rect=(240, 230, 1280, 1010)), 0.440, 0.430)
    st["S15"] = stg

    st["S16"] = backdrop("map", blur=20, dark=0.26, fx=0.50, fy=0.42)
    st["S17"] = backdrop("zoom", blur=20, dark=0.26, fx=0.46, fy=0.50)
    st["S18"] = backdrop("map", blur=22, dark=0.24, fx=0.54, fy=0.46)

    st["S19"] = cover_fit(brd, SW, SH).convert("RGBA")

    art = backdrop("art", blur=10, dark=0.52, sat=0.80, fx=0.50, fy=0.42).copy()
    a = np.asarray(art.convert("RGB")).astype(np.float32)
    xs = np.linspace(0.0, 1.0, SW, dtype=np.float32)[None, :, None]
    a = a * (0.98 - 0.70 * np.clip((0.74 - xs) / 0.74, 0, 1) ** 1.4)
    art = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
    st["S20"] = art
    st["S21"] = art
    st["S22"] = art
    return st


CAM = {
    "S01": ((1.00, 0.50, 0.50), (1.08, 0.52, 0.47)),
    "S02": ((1.00, 0.52, 0.45), (1.06, 0.53, 0.44)),
    "S03": ((1.04, 0.50, 0.50), (1.16, 0.53, 0.47)),
    "S04": ((1.06, 0.50, 0.46), (1.00, 0.49, 0.49)),
    "S05": ((1.00, 0.47, 0.52), (1.05, 0.50, 0.50)),
    "S06": ((1.00, 0.50, 0.50), (1.06, 0.52, 0.48)),
    "S07": ((1.06, 0.48, 0.52), (1.14, 0.53, 0.50)),
    "S08": ((1.00, 0.50, 0.45), (1.05, 0.52, 0.44)),
    "S09": ((1.00, 0.47, 0.45), (1.06, 0.49, 0.47)),
    "S10": ((1.02, 0.50, 0.46), (1.09, 0.52, 0.48)),
    "S11": ((1.00, 0.50, 0.50), (1.04, 0.50, 0.50)),
    "S12": ((1.04, 0.50, 0.50), (1.08, 0.51, 0.49)),
    "S13": ((1.00, 0.46, 0.45), (1.05, 0.47, 0.44)),
    "S14": ((1.03, 0.44, 0.43), (1.10, 0.46, 0.44)),
    "S15": ((1.00, 0.45, 0.43), (1.05, 0.46, 0.43)),
    "S16": ((1.00, 0.50, 0.50), (1.03, 0.50, 0.50)),
    "S17": ((1.00, 0.50, 0.50), (1.03, 0.50, 0.50)),
    "S18": ((1.00, 0.50, 0.50), (1.03, 0.50, 0.50)),
    "S19": ((1.00, 0.50, 0.50), (1.05, 0.51, 0.49)),
    "S20": ((1.00, 0.50, 0.48), (1.02, 0.50, 0.48)),
    "S21": ((1.00, 0.50, 0.50), (1.00, 0.50, 0.50)),
    "S22": ((1.00, 0.50, 0.50), (1.00, 0.50, 0.50)),
}

KICKER = {}
for _k in ("S03", "S04", "S05", "S06"):
    KICKER[_k] = "地图显示"
for _k in ("S07", "S08", "S09", "S10", "S11", "S12", "S13", "S14"):
    KICKER[_k] = "国家操作"
for _k in ("S15", "S16", "S17", "S18"):
    KICKER[_k] = "维多利亚式操控"


def cam_state(k, t, t0, t1):
    u = ease((max(t0, min(t1, t)) - t0) / max(1e-6, (t1 - t0)))
    (z0, x0, y0), (z1, x1, y1) = CAM[k]
    return (z0 + (z1 - z0) * u, x0 + (x1 - x0) * u, y0 + (y1 - y0) * u)


def to_scr(x, y, z, cx, cy):
    bx, by, cw, ch = cam_box(z, cx, cy)
    return ((x - bx) * (W / cw), (y - by) * (H / ch))


def fadeio(tl, dur, a=0.22, b=0.22):
    return max(0.0, min(1.0, tl / a, (dur - tl) / b))


def decor(k, img, tl, dur, t_abs, z, cx, cy):
    lay = layer_frame()
    if k == "S01":
        lay.alpha_composite(stat_layer("42", "座城", fadeio(tl, dur, 0.35, 0.30)))
    elif k == "S02":
        lay.alpha_composite(stat_layer("26", "金 · 金库", fadeio(tl, dur, 0.35, 0.30)))
        l2 = tag_layer("一条信息条，八个数", "金库 / 净收入 / 城市 / 人口 / 军队 / 稳定 / 领土 / 上限")
        lay.alpha_composite(fade(l2, fadeio(tl, dur) * 0.0))
    elif k == "S03":
        lay.alpha_composite(fade(tag_layer("原版边界 · 方块锯齿", "一格一格拼出来"), fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S04":
        lay.alpha_composite(fade(tag_layer("重画边界 · 贴着领土走", "国名顺着国土排开"), fadeio(tl, dur, 0.45, 0.30)))
    elif k in ("S05", "S06"):
        pts = ROAD_LAND if k == "S05" else ROAD_SEA
        col = ROAD_RED if k == "S05" else ROAD_PURPLE
        name = "陆路 · 红线" if k == "S05" else "海路 · 紫线"
        sp = [to_scr(x * SW, y * SH, z, cx, cy) for (x, y) in pts]
        seg = path_len(sp)
        s_l = []
        for idx, spd in ((0, 78.0), (1, 62.0)):
            if idx < sum(seg):
                pass
        tot = sum(seg)
        s_l.append((((tl * 92.0) % max(1.0, tot)), 0.0))
        s_l.append((((tl * 92.0 + 210.0) % max(1.0, tot)), 0.5))
        lay.alpha_composite(marker_layer(sp, seg, s_l, col))
        lay.alpha_composite(fade(tag_layer(name, "标记跟着缩放变大"), fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S07":
        gx, gy = to_scr(SW * 0.545, SH * 0.520, z, cx, cy)
        lay.alpha_composite(fade(glow_layer(gx, gy, 260, 200, 78), fadeio(tl, dur, 0.5, 0.3)))
        lay.alpha_composite(fade(claim_chip_layer(tl), fadeio(tl, dur, 0.5, 0.3)))
    elif k == "S08":
        lay.alpha_composite(fade(tag_layer("认领之后，数字属于你", "八格逐一亮起"), fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S09":
        if CARD_ECO:
            lay.alpha_composite(fade(spot_layer(), fadeio(tl, dur, 0.5, 0.30)))
    elif k == "S10":
        lay.alpha_composite(fade(tag_layer("四个阶层，四条税率", "收得多，动荡跟着涨"), fadeio(tl, dur, 0.45, 0.30)))
    elif k in ("S11", "S12"):
        lay.alpha_composite(ledger5_layer(tl + (0.0 if k == "S11" else 2.6)))
    elif k == "S13":
        lay.alpha_composite(fade(tag_layer("抉择事件 · 库蠹为患", "账实不符会被摆到台面上"), fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S14":
        lay.alpha_composite(fade(tag_layer("年度对账", "账实不符 = 有账对不上"), fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S15":
        lay.alpha_composite(fade(tag_layer("政策 · 法令", "每条都标着花费与效果"), fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S16":
        lay.alpha_composite(fade(ph_card_layer("外交", ["宣战", "议和", "结盟", "条约", "赠礼"],
                                               "一张面板，五个动作"), fadeio(tl, dur, 0.40, 0.28)))
    elif k == "S17":
        lay.alpha_composite(fade(ph_card_layer("军事 · 军团", ["军团", "统领", "驻地", "兵种", "战绩"],
                                               "一行一行列出来"), fadeio(tl, dur, 0.40, 0.28)))
    elif k == "S18":
        lay.alpha_composite(fade(ph_card_layer("军事 · 行军", ["列装", "动员", "行军"],
                                               "一步一步落在地图上"), fadeio(tl, dur, 0.40, 0.28)))
    elif k in ("S20", "S21", "S22"):
        lay.alpha_composite(end_card_layer(t_abs))
    return lay


def spot_layer():
    """S09：把「阶层（税率 / 人口）」四行圈出来（按卡片缩放精确对位）。"""
    lay = layer_frame()
    x0, y0, w, h = CARD_ECO
    sy = h / 692.0
    bx0 = x0 + 496 * sy
    by0 = y0 + 288 * sy
    bx1 = x0 + 1006 * sy
    by1 = y0 + 428 * sy
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle((bx0 - 12, by0 - 10, bx1 + 10, by1 + 10), radius=10,
                        outline=(232, 198, 122, 150), width=3)
    return lay


def frame(t, stages, shots, cues):
    act = []
    for i, (k, t0, t1) in enumerate(shots):
        a = t0 - (XF if i > 0 else 0.0)
        b = t1 + (XF if i < len(shots) - 1 else 0.0)
        if a <= t <= b:
            act.append((i, k, t0, t1))
    img = None
    for i, k, t0, t1 in act:
        z, cx, cy = cam_state(k, t, t0, t1)
        img2 = camera(stages[k], z, cx, cy).convert("RGB")
        img2 = img2.convert("RGBA")
        ov = decor(k, img2, t - t0, t1 - t0, t, z, cx, cy)
        img2.alpha_composite(ov)
        if img is None:
            img = img2
        else:
            al = min(1.0, max(0.0, (t - t0) / XF))
            img = Image.blend(img.convert("RGB"), img2.convert("RGB"), al).convert("RGBA")
    img = img.convert("RGB").convert("RGBA")
    for k, t0, t1 in shots:
        if t0 <= t <= t1:
            seg = KICKER.get(k)
            if seg:
                fa = min(1.0, (t - t0) / 0.30, (t1 - t) / 0.25)
                if fa > 0:
                    img.alpha_composite(fade(kicker_layer(seg), fa))
            break
    img.alpha_composite(bottom_scrim())
    for a, b, txt, ly in cues:
        if a <= t <= b:
            img.alpha_composite(ly)
            break
    return img.convert("RGB")


# ------------------------------------------------------------------ 字幕
_SUB = {}


def sub_layer(txt):
    if txt not in _SUB:
        _SUB[txt] = subtitle_layer(txt)
    return _SUB[txt]


def sub_cues(durs, starts):
    cues = []
    for i, (tag, text, a, b) in enumerate(LINES):
        d = durs[i]
        end = min(a + d, b + 0.35)
        if i + 1 < len(starts):
            end = min(end, starts[i + 1] - 0.06)
        if end - a < 0.8:
            end = a + 0.8
        cues.append((a, end, text, sub_layer(text)))
    return cues


def ts(x):
    ms = int(round(x * 1000))
    h = ms // 3600000
    ms %= 3600000
    m = ms // 60000
    ms %= 60000
    s = ms // 1000
    ms %= 1000
    return "%02d:%02d:%02d,%03d" % (h, m, s, ms)


def write_srt(cues, path):
    blk = []
    for i, (a, b, txt, _ly) in enumerate(cues, 1):
        blk += ["%d" % i, ts(a) + " --> " + ts(b), txt, ""]
    Path(path).write_text(NL.join(blk), encoding="utf-8")


# ------------------------------------------------------------------ 音频
def make_bed(sr, n, hits):
    chords = [[261.63, 329.63, 392.00], [196.00, 246.94, 293.66],
              [220.00, 261.63, 329.63], [174.61, 220.00, 261.63],
              [233.08, 293.66, 349.23], [196.00, 246.94, 329.63],
              [174.61, 261.63, 349.23], [196.00, 261.63, 392.00],
              [220.00, 261.63, 329.63], [174.61, 220.00, 261.63]]
    seg = n // len(chords)
    out = np.zeros(n, dtype=np.float32)
    for ci, ch in enumerate(chords):
        a0 = ci * seg
        a1 = n if ci == len(chords) - 1 else (ci + 1) * seg
        ln = a1 - a0
        tt = np.arange(ln, dtype=np.float32) / sr
        env = np.minimum(1.0, tt / 2.2) * np.minimum(1.0, (ln / sr - tt) / 2.2)
        env = np.clip(env, 0, 1) ** 1.15
        acc = np.zeros(ln, dtype=np.float32)
        for f0 in ch:
            for h, amp in ((1.0, 1.0), (2.0, 0.26), (3.0, 0.08)):
                acc += amp * np.sin(2 * np.pi * f0 * h * tt + (ci * 1.7 + f0) % 6.283)
        acc = acc / len(ch)
        lfo = 0.82 + 0.18 * np.sin(2 * np.pi * 0.09 * tt - 1.1)
        out[a0:a1] += acc * env * lfo
    out = out * 0.050
    for si in hits:
        i0 = int(si * sr)
        ln = int(0.34 * sr)
        if i0 + ln >= n or i0 < 0:
            continue
        tt = np.arange(ln, dtype=np.float32) / sr
        f = 82.0 * np.exp(-3.2 * tt) + 46.0
        hit = np.sin(2 * np.pi * np.cumsum(f) / sr) * np.exp(-9.0 * tt)
        out[i0:i0 + ln] += hit.astype(np.float32) * 0.110
    fi, fo = int(1.4 * sr), int(2.4 * sr)
    out[:fi] *= np.linspace(0, 1, fi, dtype=np.float32)
    out[-fo:] *= np.linspace(1, 0, fo, dtype=np.float32)
    return out


def build_audio(durs, starts, out):
    sr = 48000
    n = int(TOTAL * sr)
    vo = np.zeros(n, dtype=np.float32)
    for i, (tag, text, a, _b) in enumerate(LINES):
        with wave.open(str(VO / ("vo%02d.wav" % (i + 1)))) as w:
            arr = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0
        i0 = int(a * sr)
        seg_ = arr[: max(0, n - i0)]
        vo[i0:i0 + len(seg_)] += seg_
    pk = float(np.max(np.abs(vo))) or 1.0
    vo = vo / pk * 0.74
    bed = make_bed(sr, n, [0.0, 25.0, 59.5, 77.0, 86.0])
    mix = vo + bed
    pk2 = float(np.max(np.abs(mix)))
    if pk2 > 0.97:
        mix = mix / pk2 * 0.97
    data = (np.repeat(np.clip(mix, -1, 1)[:, None], 2, axis=1) * 32767).astype(np.int16)
    with wave.open(str(out), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(sr)
        w.writeframes(data.tobytes())


def loudnorm(inp, out):
    p = subprocess.run([FF, "-hide_banner", "-nostats", "-i", str(inp), "-af",
                        "loudnorm=I=-16:TP=-1.5:LRA=11:print_format=json", "-f", "null", "-"],
                       capture_output=True, text=True)
    s = p.stderr
    d = json.loads(s[s.rfind("{"): s.rfind("}") + 1])
    af = ("loudnorm=I=-16:TP=-1.5:LRA=11:measured_I=" + d["input_i"] +
          ":measured_LRA=" + d["input_lra"] + ":measured_TP=" + d["input_tp"] +
          ":measured_thresh=" + d["input_thresh"] + ":offset=" + d["target_offset"] + ":linear=true")
    sh([FF, "-y", "-v", "error", "-i", str(inp), "-af", af, "-ar", "48000", "-ac", "2", str(out)])
    return d


def measure(path):
    p = subprocess.run([FF, "-hide_banner", "-nostats", "-i", str(path), "-af",
                        "loudnorm=I=-16:TP=-1.5:print_format=json", "-f", "null", "-"],
                       capture_output=True, text=True)
    s = p.stderr
    return json.loads(s[s.rfind("{"): s.rfind("}") + 1])


# -------------------------------------------------------------------- 主
def main():
    mode = sys.argv[1] if len(sys.argv) > 1 else "all"
    TMP.mkdir(parents=True, exist_ok=True)
    QC.mkdir(parents=True, exist_ok=True)
    if mode == "tts":
        asyncio.run(do_tts())
        check_fit()
        return
    durs, starts = timeline()
    shots = cuts()
    cues = sub_cues(durs, starts)
    (TMP / "timeline.json").write_text(json.dumps(
        dict(shots=shots, lines=[(l[0], l[2], l[2] + durs[i]) for i, l in enumerate(LINES)],
             total=TOTAL, freeze=FREEZE_AT), ensure_ascii=False, indent=1), encoding="utf-8")
    for k, a, b in shots:
        print("  %s %6.2f -> %6.2f  (%.2fs)" % (k, a, b, b - a), flush=True)
    print("  镜数 %d  总长 %.2fs" % (len(shots), shots[-1][2]), flush=True)
    if mode == "check":
        check_fit()
        return
    if mode == "probe":
        stages = build_stages()
        pdir = HERE / "_probe"
        pdir.mkdir(exist_ok=True)
        for n, (k, a, b) in enumerate(shots, 1):
            img = frame((a + b) / 2, stages, shots, cues)
            img.save(pdir / ("shot%02d_%s.png" % (n, k)))
        print("probe done", flush=True)
        return
    if mode in ("all", "render"):
        stages = build_stages()
        nfr = int(round(TOTAL * FPS))
        cmd = [FF, "-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "rgb24",
               "-s", "%dx%d" % (W, H), "-r", str(FPS), "-i", "-",
               "-c:v", "libx264", "-profile:v", "high", "-level", "4.1",
               "-preset", "slow", "-crf", "17", "-pix_fmt", "yuv420p",
               "-movflags", "+faststart", str(TMP / "video_raw.mp4")]
        proc = subprocess.Popen(cmd, stdin=subprocess.PIPE)
        for i in range(nfr):
            t = min(i / FPS, FREEZE_AT)
            proc.stdin.write(frame(t, stages, shots, cues).tobytes())
            if i % 120 == 0:
                print("frame %d / %d" % (i, nfr), flush=True)
        proc.stdin.close()
        proc.wait()
        print("render done", flush=True)
    if mode in ("all", "audio"):
        build_audio(durs, starts, TMP / "mix.wav")
        d = loudnorm(TMP / "mix.wav", TMP / "mix_norm.wav")
        print("loudnorm 前 %s LUFS / TP %s" % (d.get("input_i"), d.get("input_tp")), flush=True)
    if mode in ("all", "mux"):
        out = HERE / "zh_90s_v1.mp4"
        sh([FF, "-y", "-v", "error", "-i", str(TMP / "video_raw.mp4"), "-i", str(TMP / "mix_norm.wav"),
            "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
            "-shortest", "-movflags", "+faststart", str(out)])
        write_srt(cues, HERE / "zh.srt")
        picks = [2.0, 20.0, 27.5, 45.5, 53.0, 61.0, 74.5, 89.0]
        for i, t in enumerate(picks, 1):
            sh([FF, "-y", "-v", "error", "-ss", "%.2f" % t, "-i", str(out),
                "-frames:v", "1", str(QC / ("qc_%02d_t%05.1f.png" % (i, t)))])
        m = measure(out)
        print("FINAL %.3fs  I=%s LUFS  TP=%s dBTP" % (duraf(out), m["input_i"], m["input_tp"]), flush=True)


if __name__ == "__main__":
    main()

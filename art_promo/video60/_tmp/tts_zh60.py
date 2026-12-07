#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""zh 60s promo VO: edge-tts zh-CN-YunxiNeural rate -4%, Windows SAPI fallback."""
import asyncio, os, subprocess, sys

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "vo")
os.makedirs(OUT, exist_ok=True)
VOICE = "zh-CN-YunxiNeural"
RATE = "-4%"

LINES = [
    "你的国家有 42 座城，但你说得出国库那 26 金是从哪来的吗？",
    "这个模组把每笔钱都记进五本账：国库、城库、王室私帑、你的私库、国债。年底自动对账，凭空冒出来的钱会被标出来。",
    "每座城四个阶层——贵族、士兵、市民、平民，税率你自己拉。收得多，动荡也跟着来。",
    "商队真的在地图上跑，装货、脱手、回程，路上看得见。",
    "王国面板一页看全：钱、人、兵、地、稳。",
    "装了春秋、帝盒、外交大修这些大模组也能跑，冲突的地方我们让位。",
    "古典经济学。给 WorldBox 一本真账。按 K 认领一个国家。",
]

def dur(p):
    r = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration",
                        "-of", "csv=p=0", p], capture_output=True, text=True)
    return float(r.stdout.strip())

def sapi(text, wav):
    ps = ("Add-Type -AssemblyName System.Speech;"
          "$s=New-Object System.Speech.Synthesis.SpeechSynthesizer;"
          "$s.SelectVoice(\"Microsoft Huihui Desktop\");"
          "$s.SetOutputToWaveFile(\"%s\");" % wav +
          "$s.Speak(\"%s\");$s.Dispose()" % text.replace('"', ""))
    subprocess.run(["powershell", "-NoProfile", "-Command", ps], check=True)

async def main():
    import edge_tts
    rows = []
    for i, text in enumerate(LINES, 1):
        mp3 = os.path.join(OUT, "vo%d.mp3" % i)
        wav = os.path.join(OUT, "vo%d.wav" % i)
        raw = os.path.join(OUT, "raw%d.wav" % i)
        src = "edge"
        try:
            await edge_tts.Communicate(text, VOICE, rate=RATE).save(mp3)
            src = "edge"
        except Exception as e:
            print("edge-tts failed line %d: %s" % (i, e), flush=True)
            sapi(text, raw)
            src = "sapi"
            mp3 = raw
        subprocess.run(["ffmpeg", "-y", "-v", "error", "-i", mp3, "-ac", "1", "-ar", "48000",
                        "-c:a", "pcm_s16le", raw], check=True)
        tf = ("silenceremove=start_periods=1:start_silence=0.04:start_threshold=-45dB,"
              "areverse,silenceremove=start_periods=1:start_silence=0.08:start_threshold=-45dB,areverse")
        subprocess.run(["ffmpeg", "-y", "-v", "error", "-i", raw, "-af", tf, wav], check=True)
        d = dur(wav)
        rows.append((i, d, src, text))
        print("%d\t%.3f\t%s\t%s" % (i, d, src, text), flush=True)
    print("TOTAL %.3f" % sum(r[1] for r in rows), flush=True)
    print("CHARS %s" % [len(r[3]) for r in rows], flush=True)

asyncio.run(main())
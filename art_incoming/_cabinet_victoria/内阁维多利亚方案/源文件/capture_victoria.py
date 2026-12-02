# -*- coding: utf-8 -*-
"""维多利亚风内阁 5 页批量截图：Edge headless，1440x900，DPR=1。"""
import os, subprocess, time, sys

EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
SRC = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(SRC, ".."))

PAGES = [
    ("qian_v.html",    "cabinet_victoria_御前.png"),
    ("zhengce_v.html", "cabinet_victoria_政策.png"),
    ("faling_v.html",  "cabinet_victoria_法令.png"),
    ("waijiao_v.html", "cabinet_victoria_外交.png"),
    ("jingji_v.html",  "cabinet_victoria_经济线.png"),
]

for html, png in PAGES:
    src = os.path.join(SRC, html)
    out = os.path.join(OUT, png)
    if os.path.exists(out):
        os.remove(out)
    url = "file:///" + src.replace("\\", "/")
    cmd = [
        EDGE, "--headless", "--disable-gpu", "--hide-scrollbars",
        "--force-device-scale-factor=1", "--window-size=1440,900",
        "--screenshot=" + out, url,
    ]
    r = subprocess.run(cmd, capture_output=True, text=True, timeout=120)
    time.sleep(1.2)
    ok = os.path.exists(out)
    size = os.path.getsize(out) if ok else 0
    print(f"{png:28s} {'OK' if ok else 'FAIL'}  {size} bytes")
    if not ok:
        print(r.stderr[:500])
        sys.exit(1)
print("ALL DONE")

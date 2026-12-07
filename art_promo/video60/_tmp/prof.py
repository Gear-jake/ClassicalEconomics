# -*- coding: utf-8 -*-
import sys, os, time
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import build_zh60 as B
import PIL.Image as I
t0=time.time(); st=B.build_stages(); print("stages %.1fs"%(time.time()-t0))
durs,starts=B.timeline(); shots=B.cuts(starts); cues=B.sub_cues(starts,durs)
for name,res in (("LANC",I.Resampling.LANCZOS),("BOX",I.Resampling.BOX)):
    B.LANC=res
    t=time.time()
    for i in range(20):
        B.frame(3.5+i*0.7, st, shots, cues)
    print(name, "%.2fs/frame"%((time.time()-t)/20))

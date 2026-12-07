# -*- coding: utf-8 -*-
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ceart as A
from preview import COVER, scene
from PIL import Image
img = scene(760, 760, COVER, 20251207)
c = img.crop((180, 400, 480, 620)).resize((900, 660), Image.LANCZOS)
c.save(os.path.join(A.HERE, "_crop.png"))
print("ok")

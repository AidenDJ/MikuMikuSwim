# -*- coding: utf-8 -*-
"""Amplified absolute difference between two captures."""
import sys

from PIL import Image, ImageChops

a = Image.open(sys.argv[1]).convert("RGB")
b = Image.open(sys.argv[2]).convert("RGB")
diff = ImageChops.difference(a, b)
amp = diff.point(lambda v: min(255, v * 4))
x, y, w, h = (int(v) for v in sys.argv[4:8])
amp.crop((x, y, x + w, y + h)).resize((w * 2, h * 2)).save(sys.argv[3])
bbox = diff.getbbox()
print("diff bbox", bbox, "saved", sys.argv[3])

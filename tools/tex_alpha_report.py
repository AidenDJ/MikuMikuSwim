# -*- coding: utf-8 -*-
"""Report alpha statistics for every texture used by the MKU model."""
import json
import os
import sys

from PIL import Image

tex_dir = sys.argv[1]
model_json = sys.argv[2]
d = json.load(open(model_json, encoding="utf-8"))
seen = []
for m in d["materials"]:
    if m["texture"] and m["texture"] not in seen:
        seen.append(m["texture"])

for fn in seen:
    p = os.path.join(tex_dir, fn)
    if not os.path.isfile(p):
        print(fn, "MISSING")
        continue
    im = Image.open(p)
    mode = im.mode
    im = im.convert("RGBA")
    a = im.split()[3]
    hist = a.histogram()
    total = im.width * im.height
    zero = hist[0]
    lo = sum(hist[:128])
    mid = sum(hist[128:255])
    hi = hist[255]
    users = [m["name"] for m in d["materials"] if m["texture"] == fn]
    print("%-16s %s %4dx%-4d a=0:%6.2f%% a<.5:%6.2f%% 0<a<255:%6.2f%% a=1:%6.2f%%  used by %s" % (
        fn, mode, im.width, im.height, 100.0 * zero / total, 100.0 * lo / total,
        100.0 * (total - zero - hi) / total, 100.0 * hi / total, ",".join(users)))

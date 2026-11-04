# -*- coding: utf-8 -*-
"""Dump bone rest positions from MKU1: python -X utf8 tools/bone_dump.py <bin> [filter]"""
import struct, sys
path = sys.argv[1]
filt = sys.argv[2] if len(sys.argv) > 2 else "arm_R|elbow_R|hand_R|shoulder_R|clav"
data = open(path, "rb").read()
o = 4
def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]; o += 4; return v
def s():
    global o
    n = i32(); v = data[o:o+n].decode("utf-8", "replace"); o += n; return v
ver = i32(); nb = i32()
bones = []
for i in range(nb):
    name = s(); par = i32()
    pos = struct.unpack_from("<3f", data, o); o += 12
    quat = struct.unpack_from("<4f", data, o); o += 16
    bones.append((name, par, pos))
import re
pat = re.compile(filt)
print("bones", nb)
for i, (n, p, pos) in enumerate(bones):
    if pat.search(n):
        print("%3d %-22s parent=%-22s pos=(%.3f, %.3f, %.3f)"
              % (i, n, bones[p][0] if 0 <= p < nb else "-", pos[0], pos[1], pos[2]))
for side in ("L", "R"):
    try:
        sh = next(b for b in bones if b[0] == "shoulder_" + side)
        el = next(b for b in bones if b[0] == "elbow_" + side)
        ha = next(b for b in bones if b[0] == "hand_" + side)
    except StopIteration:
        continue
    import math
    d = lambda a, b: math.dist(a[2], b[2])
    print("%s: shoulder->elbow=%.3f elbow->hand=%.3f total=%.3f" % (side, d(sh, el), d(el, ha), d(sh, el)+d(el, ha)))

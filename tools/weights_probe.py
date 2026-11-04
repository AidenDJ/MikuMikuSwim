# -*- coding: utf-8 -*-
"""Per-bone influence statistics for the MKU model."""
import struct
import sys
from collections import defaultdict

import numpy as np

path = sys.argv[1]
data = open(path, "rb").read()
o = 4


def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]
    o += 4
    return v


def s():
    global o
    n = i32()
    v = data[o:o + n].decode("utf-8", "replace")
    o += n
    return v


i32()
nb = i32()
names = []
for _ in range(nb):
    names.append(s())
    i32()
    o += 12 + 16

nm = i32()
materials = []
for _ in range(nm):
    name = s()
    tex = s()
    i32()
    materials.append(name)

nmeshes = i32()
meshes = []
for _ in range(nmeshes):
    name = s()
    nv = i32()
    arr = np.frombuffer(data, dtype=np.dtype([("p", "<3f4"), ("n", "<3f4"),
                                              ("uv", "<2f4"), ("bi", "<4i4"),
                                              ("bw", "<4f4")]), count=nv, offset=o)
    o += 64 * nv
    ns = i32()
    subs = []
    for _ in range(ns):
        mi = i32()
        ic = i32()
        idx = np.frombuffer(data, dtype="<i4", count=ic, offset=o).reshape(-1, 3)
        o += 4 * ic
        subs.append((mi, idx))
    meshes.append((name, arr, subs))

influence = np.zeros(nb)
dom = np.zeros(nb, dtype=int)
for name, arr, subs in meshes:
    used = np.unique(np.concatenate([idx.ravel() for _, idx in subs])) if subs else []
    for u in used:
        bi = arr["bi"][u]
        bw = arr["bw"][u]
        for k in range(4):
            if bw[k] > 0:
                influence[bi[k]] += bw[k]
        best = int(np.argmax(bw))
        dom[bi[best]] += 1

order = np.argsort(-influence)
print("%-28s %5s %5s %8s" % ("bone", "verts", "wsum", "mat-in-verts"))
for i in order:
    if influence[i] <= 0:
        continue
    print("%-28s %5d %8.1f" % (names[i], dom[i], influence[i]))

print("\nbones with zero influence:")
for i in range(nb):
    if influence[i] == 0:
        print("  ", i, names[i])

# -*- coding: utf-8 -*-
"""Inspect the No01 decal: neighbour surface distances and skin weights."""
import struct
import sys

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
bone_names = []
for _ in range(nb):
    name = s()
    bone_names.append(name)
    i32()
    o += 12 + 16

nm = i32()
materials = []
for _ in range(nm):
    name = s()
    tex = s()
    cull = i32()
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

# gather all points with a material label
pts = []
mat = []
for name, arr, subs in meshes:
    for mi, idx in subs:
        used = np.unique(idx)
        pts.append(arr["p"][used].astype(np.float64))
        mat.append(np.full(len(used), mi))
pts = np.concatenate(pts)
mat = np.concatenate(mat)

no01_global = np.where(np.array([materials[m] == "No01" for m in mat]))[0]
print("No01 vertex count", len(no01_global))
others = np.setdiff1d(np.arange(len(pts)), no01_global)

for gi in no01_global[:20]:
    p = pts[gi]
    d = np.linalg.norm(pts[others] - p, axis=1)
    k = int(np.argmin(d))
    oj = others[k]
    print("p=(%6.3f,%6.3f,%6.3f) nearest=%s d=%.4f" % (
        p[0], p[1], p[2], materials[mat[oj]], d[k]))

# weights of the decal vertices vs nearby surface vertices
print("\nNo01 dominant bones:")
for name, arr, subs in meshes:
    for mi, idx in subs:
        if materials[mi] != "No01":
            continue
        used = np.unique(idx)
        for u in used:
            bi = arr["bi"][u]
            bw = arr["bw"][u]
            order = np.argsort(-bw)
            desc = ", ".join("%s:%.2f" % (bone_names[bi[k]] if bi[k] < len(bone_names) else "?", bw[k])
                             for k in order if bw[k] > 0.001)
            print("  v%d %s" % (u, desc))

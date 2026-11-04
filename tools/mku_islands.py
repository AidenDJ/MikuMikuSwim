# -*- coding: utf-8 -*-
"""Find small mesh islands that sit far away from the rest of the model.

Builds a spatial grid of every vertex (both meshes) and, for each connected
component, measures the distance from its vertices to the nearest vertex that
belongs to a different component.  Islands far from everything else are the
parts that look like they are "floating".
"""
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
for _ in range(nb):
    s()
    i32()
    o += 12 + 16

nm = i32()
materials = []
for _ in range(nm):
    name = s()
    tex = s()
    cull = i32()
    materials.append((name, tex, cull))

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
    meshes.append((name, arr["p"].astype(np.float64), subs))

# collect model-space vertices, giving every mesh an index offset
all_pts = []
mesh_base = {}
for name, verts, subs in meshes:
    mesh_base[name] = len(all_pts)
    all_pts.append(verts)
all_pts = np.concatenate(all_pts)
print("total verts", len(all_pts))

cell = 0.02
grid = defaultdict(list)
for gi, p in enumerate(all_pts):
    grid[tuple(np.floor(p / cell).astype(int).tolist())].append(gi)

for mname, verts, subs in meshes:
    base = mesh_base[mname]
    print("\nMESH", mname)
    for mi, tris in subs:
        n = len(verts)
        parent = np.arange(n, dtype=np.int64)

        def find(a):
            while parent[a] != a:
                parent[a] = parent[parent[a]]
                a = parent[a]
            return a

        for t in tris:
            a, b, c = int(t[0]), int(t[1]), int(t[2])
            ra, rb, rc = find(a), find(b), find(c)
            if ra != rb:
                parent[ra] = rb
            rb = find(b)
            if rb != rc:
                parent[rb] = rc

        comps = defaultdict(list)
        for v in np.unique(tris):
            comps[find(int(v))].append(int(v))

        for root, ids in comps.items():
            pts = verts[ids]
            lo, hi = pts.min(0), pts.max(0)
            size = hi - lo
            c = pts.mean(0)
            if len(ids) < 6:
                continue
            id_set = set(base + np.asarray(ids))
            best = 1e9
            sample = ids if len(ids) <= 300 else list(
                np.random.RandomState(0).choice(ids, 300, replace=False))
            for vi in sample:
                p = verts[vi]
                k = np.floor(p / cell).astype(int)
                for dx in range(-1, 2):
                    for dy in range(-1, 2):
                        for dz in range(-1, 2):
                            for j in grid.get((k[0] + dx, k[1] + dy, k[2] + dz), ()):
                                if j in id_set:
                                    continue
                                d = np.linalg.norm(all_pts[j] - p)
                                if d < best:
                                    best = d
            if best > 0.006:
                print("  island mat=%-14s verts=%4d c=(%6.3f,%6.3f,%6.3f) size=(%.3f,%.3f,%.3f) nearest_other=%.3f" % (
                    materials[mi][0], len(ids), c[0], c[1], c[2],
                    size[0], size[1], size[2], best))

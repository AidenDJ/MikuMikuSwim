# -*- coding: utf-8 -*-
"""Parse the MKU1 model binary and report per-submesh geometry statistics.

Usage: python -X utf8 tools/mku_probe.py build/mikuplayer/miku_model.bin [--front]
"""
import struct
import sys
import json
import os

path = sys.argv[1]
data = open(path, "rb").read()
o = 0


def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]
    o += 4
    return v


def f32(n=1):
    global o
    v = struct.unpack_from("<%df" % n, data, o)
    o += 4 * n
    return v


def s():
    global o
    n = i32()
    v = data[o:o + n].decode("utf-8", "replace")
    o += n
    return v


assert data[:4] == b"MKU1"
o = 4
version = i32()
bone_count = i32()
bones = []
for _ in range(bone_count):
    name = s()
    parent = i32()
    loc = f32(3)
    rot = f32(4)
    bones.append((name, parent, loc, rot))

mat_count = i32()
materials = []
for _ in range(mat_count):
    name = s()
    tex = s()
    cull = i32()
    materials.append((name, tex, cull))

mesh_count = i32()
meshes = []
for _ in range(mesh_count):
    name = s()
    vert_count = i32()
    verts = []
    for _ in range(vert_count):
        v = struct.unpack_from("<3f3f2f4i4f", data, o)
        o += 64
        verts.append(v)
    sub_count = i32()
    subs = []
    for _ in range(sub_count):
        mi = i32()
        ic = i32()
        idx = list(struct.unpack_from("<%di" % ic, data, o))
        o += 4 * ic
        subs.append((mi, idx))
    meshes.append((name, verts, subs))

print("version", version, "bones", bone_count, "materials", mat_count, "meshes", mesh_count)
for name, verts, subs in meshes:
    print("\nMESH", name, "verts", len(verts), "submeshes", len(subs))
    for mi, idx in subs:
        mn, tex, cull = materials[mi]
        pts = [verts[i] for i in set(idx)]
        xs = [p[0] for p in pts]
        ys = [p[1] for p in pts]
        zs = [p[2] for p in pts]
        cx = (min(xs) + max(xs)) / 2
        cy = (min(ys) + max(ys)) / 2
        cz = (min(zs) + max(zs)) / 2
        ex = max(xs) - min(xs)
        ey = max(ys) - min(ys)
        ez = max(zs) - min(zs)
        us = [p[6] for p in pts]
        vs = [p[7] for p in pts]
        print("%-14s mat=%-18s tex=%-14s verts=%4d tris=%4d c=(%6.3f,%6.3f,%6.3f) size=(%5.3f,%5.3f,%5.3f) uv=[%.2f..%.2f]x[%.2f..%.2f]" % (
            name, mn, tex, len(pts), len(idx) // 3, cx, cy, cz, ex, ey, ez,
            min(us), max(us), min(vs), max(vs)))

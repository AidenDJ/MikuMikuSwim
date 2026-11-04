# -*- coding: utf-8 -*-
"""Count PMX skin-weight types per material and list the bones SDEF/QDEF
vertices are bound to.

MMD's SDEF (weight type 3) and QDEF (type 4) exist to stop a joint from
collapsing / candy-wrapping when it bends or twists; linear BDEF blending of
the same bones produces exactly the "fold" a viewer sees. This tool proves
which materials (and which bone pairs) use them, so a fold report can be tied
to the file instead of the screen.

Usage: python -I -X utf8 tools/pmx_weight_types.py <model.pmx>
"""
import struct
import sys
from collections import Counter

path = sys.argv[1]
d = open(path, "rb").read()
o = 0


def u8():
    global o
    v = d[o]
    o += 1
    return v


def i32():
    global o
    v = struct.unpack_from("<i", d, o)[0]
    o += 4
    return v


def f32():
    global o
    v = struct.unpack_from("<f", d, o)[0]
    o += 4
    return v


def raw(n):
    global o
    v = d[o:o + n]
    o += n
    return v


def text(enc):
    n = i32()
    b = raw(n)
    return b.decode("utf-16-le" if enc == 0 else "utf-8", "replace")


def ridx(size):
    global o
    s = abs(size)
    if s == 1:
        v = struct.unpack_from("<b", d, o)[0]
    elif s == 2:
        v = struct.unpack_from("<h", d, o)[0]
    else:
        v = struct.unpack_from("<i", d, o)[0]
    o += s
    return v


assert raw(4) == b"PMX ", "not a PMX file"
f32()
gc = u8()
g = [u8() for _ in range(gc)]
enc, auv, vi, ti, mi, bi, moi, ri = g[:8]
if gc > 8:
    raw(gc - 8)
for _ in range(4):
    text(enc)

vc = i32()
weight_type = [0] * vc
bone_pair = [None] * vc
bone_weight = [None] * vc
for i in range(vc):
    raw(32)
    raw(auv * 16)
    wt = u8()
    weight_type[i] = wt
    if wt == 0:
        b0 = ridx(bi)
        bone_pair[i] = (b0, -1, -1, -1)
        bone_weight[i] = (1.0, 0.0, 0.0, 0.0)
    elif wt == 1:
        b0 = ridx(bi)
        b1 = ridx(bi)
        w0 = f32()
        bone_pair[i] = (b0, b1, -1, -1)
        bone_weight[i] = (w0, 1.0 - w0, 0.0, 0.0)
    elif wt == 2:
        b = [ridx(bi) for _ in range(4)]
        w = [f32() for _ in range(4)]
        bone_pair[i] = tuple(b)
        bone_weight[i] = tuple(w)
    elif wt == 3:
        b0 = ridx(bi)
        b1 = ridx(bi)
        w0 = f32()
        raw(36)
        bone_pair[i] = (b0, b1, -1, -1)
        bone_weight[i] = (w0, 1.0 - w0, 0.0, 0.0)
    elif wt == 4:
        b = [ridx(bi) for _ in range(4)]
        w = [f32() for _ in range(4)]
        bone_pair[i] = tuple(b)
        bone_weight[i] = tuple(w)
    else:
        raise RuntimeError("bad weight type %d at vertex %d" % (wt, i))
    raw(4)

indices = []
for _ in range(abs(i32())):
    if abs(vi) == 1:
        indices.append(d[o])
        o += 1
    elif abs(vi) == 2:
        indices.append(struct.unpack_from("<H", d, o)[0])
        o += 2
    else:
        indices.append(struct.unpack_from("<I", d, o)[0])
        o += 4
textures = [text(enc) for _ in range(i32())]

materials = []
for _ in range(i32()):
    name = text(enc)
    text(enc)
    raw(65)                       # diffuse/specular/ambient, flags, edge
    ridx(ti)
    ridx(ti)
    raw(1)                        # sphere mode
    toon_flag = u8()
    if toon_flag == 0:
        ridx(ti)
    else:
        raw(1)
    text(enc)                     # memo
    surfaces = i32()
    materials.append((name, surfaces))

bone_names = []
bone_parent = []
bone_pos = []
for _ in range(i32()):
    bone_names.append(text(enc))
    text(enc)
    bone_pos.append(struct.unpack_from("<3f", d, o))
    o += 12
    bone_parent.append(ridx(bi))
    raw(4)
    flags = struct.unpack_from("<H", d, o)[0]
    o += 2
    if flags & 0x0001:
        ridx(bi)
    else:
        raw(12)
    if flags & (0x0100 | 0x0200):
        ridx(bi)
        raw(4)
    if flags & 0x0400:
        raw(12)
    if flags & 0x0800:
        raw(24)
    if flags & 0x2000:
        raw(4)
    if flags & 0x0020:
        ridx(bi)
        raw(4)
        raw(4)
        links = i32()
        for _ in range(links):
            ridx(bi)
            if u8() != 0:
                raw(12)

if o > len(d):
    raise SystemExit("parse overran file: %d > %d" % (o, len(d)))

# vertex -> first material it appears in
vertex_material = [-1] * vc
start = 0
tri_label = []
for m, (name, surfaces) in enumerate(materials):
    for t in range(start, start + surfaces):
        v = indices[t]
        if 0 <= v < vc and vertex_material[v] < 0:
            vertex_material[v] = m
    for t in range(start, start + surfaces, 3):
        tri_label.append(m)
    start += surfaces

print("MODEL %s  vertices=%d bones=%d materials=%d" % (
    path, vc, len(bone_names), len(materials)))
print("%-4s %-6s %-7s %-7s %-7s %-7s %-7s %s" % (
    "#", "verts", "BDEF1", "BDEF2", "BDEF4", "SDEF", "QDEF", "material"))
for m, (name, surfaces) in enumerate(materials):
    counts = Counter()
    for v in range(vc):
        if vertex_material[v] == m:
            counts[weight_type[v]] += 1
    print("%-4d %-6d %-7d %-7d %-7d %-7d %-7d %s" % (
        m, sum(counts.values()), counts[0], counts[1], counts[2],
        counts[3], counts[4], name))

if "--bones" in sys.argv:
    print()
    print("dominant bones per material (summed weight):")
    for m, (name, surfaces) in enumerate(materials):
        acc = Counter()
        for v in range(vc):
            if vertex_material[v] != m:
                continue
            b = bone_pair[v]
            w = bone_weight[v]
            for k, x in enumerate(b):
                if 0 <= x < len(bone_names) and w[k] > 1e-4:
                    acc[bone_names[x]] += w[k]
        top = ", ".join("%s=%.1f" % (n, c) for n, c in acc.most_common(10))
        print("  %-14s %s" % (name, top))

print()
print("SDEF/QDEF bone pairs (top 25 by vertex count):")
pairs = Counter()
for v in range(vc):
    if weight_type[v] in (3, 4):
        b = bone_pair[v]
        names = tuple(bone_names[x] if 0 <= x < len(bone_names) else str(x)
                      for x in b if x >= 0)
        pairs[(weight_type[v], names)] += 1
for (wt, names), n in pairs.most_common(25):
    print("  %-4s %-5d %s" % ("SDEF" if wt == 3 else "QDEF", n, " / ".join(names)))

if len(sys.argv) > 2:
    tokens = [t for t in sys.argv[2:] if not t.startswith("--")]
    print()
    print("bones matching %s (index parent position):" % " ".join(tokens))
    for i, name in enumerate(bone_names):
        if any(t in name for t in tokens):
            p = bone_parent[i]
            pn = bone_names[p] if 0 <= p < len(bone_names) else "-"
            print("  %-4d parent=%-4d %-8s pos=(%.2f, %.2f, %.2f)  parent=%s" % (
                i, p, name, bone_pos[i][0], bone_pos[i][1], bone_pos[i][2], pn))

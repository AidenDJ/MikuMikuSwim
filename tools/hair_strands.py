# -*- coding: utf-8 -*-
"""Replicates the plugin's 3-strand split and prints each strand's rest curve.

Usage: python -I tools/hair_strands.py <model.pmx>
"""
import math
import struct
import sys

path = sys.argv[1]
data = open(path, "rb").read()
pos = 0


def u8():
    global pos
    v = data[pos]
    pos += 1
    return v


def i32():
    global pos
    v = struct.unpack_from("<i", data, pos)[0]
    pos += 4
    return v


def f32():
    global pos
    v = struct.unpack_from("<f", data, pos)[0]
    pos += 4
    return v


def read_sized(n):
    global pos
    v = data[pos:pos + n]
    pos += n
    return v


def read_text(enc):
    n = i32()
    if n == 0:
        return ""
    b = read_sized(n)
    return b.decode("utf-16-le", errors="replace") if enc == 0 else b.decode("utf-8", errors="replace")


assert read_sized(4) == b"PMX "
f32()
globals_ = [u8() for _ in range(u8())]
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx = globals_[:6]
for _ in range(4):
    read_text(text_enc)

vcount = i32()
verts = []
for _ in range(vcount):
    x, y, z = struct.unpack_from("<3f", data, pos)
    verts.append((x, y, z))
    pos += 12 + 12 + 8 + add_uv * 16
    wt = u8()
    if wt == 0:
        pos += b_idx
    elif wt == 1:
        pos += 2 * b_idx + 4
    elif wt == 2:
        pos += 4 * b_idx + 16
    elif wt == 3:
        pos += 2 * b_idx + 4 + 36
    elif wt == 4:
        pos += 4 * b_idx + 16
    pos += 4

fcount = i32()
faces = []
fmt = {1: "<B", 2: "<H", 4: "<i"}[v_idx]
for _ in range(fcount):
    faces.append(struct.unpack_from(fmt, data, pos)[0])
    pos += v_idx

for _ in range(i32()):
    read_text(text_enc)

mcount = i32()
mat_names = []
mat_surface = []
for _ in range(mcount):
    mn = read_text(text_enc)
    read_text(text_enc)
    pos += 16 + 12 + 4 + 12
    u8()
    pos += 16 + 4
    pos += t_idx
    pos += t_idx
    u8()
    if u8() == 0:
        pos += t_idx
    else:
        u8()
    read_text(text_enc)
    mat_surface.append(i32())
    mat_names.append(mn)

base = 0
rng = []
for s in mat_surface:
    rng.append((base, base + s))
    base += s

hair = set()
for i, n in enumerate(mat_names):
    if "hair03" not in n.lower():
        continue
    a, b = rng[i]
    a, b = a // 3, b // 3
    for t in range(a, b):
        hair.update(faces[3 * t:3 * t + 3])

BINS = 9
STRANDS = 3


def norm(v):
    l = math.sqrt(sum(c * c for c in v))
    return tuple(c / l for c in v) if l > 1e-9 else (0.0, -1.0, 0.0)


def sub(a, b):
    return tuple(a[k] - b[k] for k in range(3))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def angle(a, b):
    return math.degrees(math.acos(max(-1.0, min(1.0, dot(norm(a), norm(b))))))


for side, sign in ((0, 1.0), (1, -1.0)):
    tail = [v for v in hair if verts[v][0] * sign > 0.02]
    ys = [verts[v][1] for v in tail]
    yMin, yMax = min(ys), max(ys)
    rng_y = yMax - yMin
    bins = [[] for _ in range(BINS)]
    spine = [[0.0, 0.0, 0.0] for _ in range(BINS)]
    for v in tail:
        p = verts[v]
        b = max(0, min(BINS - 1, int((yMax - p[1]) / rng_y * BINS)))
        bins[b].append(v)
        for k in range(3):
            spine[b][k] += p[k]
    for b in range(BINS):
        if bins[b]:
            spine[b] = [c / len(bins[b]) for c in spine[b]]

    centers = []
    for b in range(BINS):
        if not bins[b]:
            centers.append(None)
            continue
        bins[b].sort(key=lambda v: (verts[v][0] - spine[b][0]) * sign)
        row = []
        n = len(bins[b])
        for s in range(STRANDS):
            a0, a1 = s * n // STRANDS, (s + 1) * n // STRANDS
            sel = [verts[v] for v in bins[b][a0:a1]]
            if sel:
                row.append(tuple(sum(p[k] for p in sel) / len(sel) for k in range(3)))
            else:
                row.append(tuple(spine[b]))
        centers.append(row)

    print("side %d: %d verts, y %.2f..%.2f" % (side, len(tail), yMin, yMax))
    for s in range(STRANDS):
        pts = [centers[b][s] for b in range(BINS) if centers[b] is not None]
        print(" strand %d:" % s)
        for b in range(BINS):
            if centers[b] is None:
                print("   bin %d  (empty)" % b)
                continue
            p = centers[b][s]
            print("   bin %d  (%6.2f,%6.2f,%6.2f)" % (b, p[0], p[1], p[2]))
        turns = [angle(sub(centers[b + 1][s], centers[b][s]),
                       sub(centers[b + 2][s], centers[b + 1][s]))
                 for b in range(BINS - 2)
                 if centers[b][s] and centers[b + 1][s] and centers[b + 2][s]]
        print("   segment turns (deg):", [round(t, 1) for t in turns])

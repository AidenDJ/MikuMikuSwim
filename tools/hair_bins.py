# -*- coding: utf-8 -*-
"""Per-side, per-height-bin geometry of the Hair03 material.

Usage: python -I tools/hair_bins.py <model.pmx>
For the left tail, prints each connected component's centroid (x, z) in a
few height bins, so we can see whether the ribbons are layered front/back
or side/side.
"""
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


assert read_sized(4) == b"PMX ", "not a PMX"
f32()
gcount = u8()
globals_ = [u8() for _ in range(gcount)]
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx, mo_idx, r_idx = globals_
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

tcount = i32()
for _ in range(tcount):
    read_text(text_enc)

mcount = i32()
mat_surface = []
mat_names = []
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

hair_mats = [i for i, n in enumerate(mat_names) if "hair03" in n.lower()]
base = 0
rng = {}
for i, s in enumerate(mat_surface):
    rng[i] = (base, base + s)
    base += s

tris = []
for mi in hair_mats:
    a, b = rng[mi]
    a, b = a // 3, b // 3
    for t in range(a, b):
        tris.append((faces[3 * t], faces[3 * t + 1], faces[3 * t + 2]))

parent = {}


def find(a):
    parent.setdefault(a, a)
    while parent[a] != a:
        parent[a] = parent[parent[a]]
        a = parent[a]
    return a


def union(a, b):
    ra, rb = find(a), find(b)
    if ra != rb:
        parent[rb] = ra


for a, b, c in tris:
    union(a, b)
    union(a, c)

comps = {}
for v in parent:
    comps.setdefault(find(v), []).append(v)
comps = sorted(comps.values(), key=lambda vs: -len(vs))

# Left side only (x < 0 in model space, mirrored in the plugin by sign).
left = [vs for vs in comps if sum(verts[v][0] for v in vs) / len(vs) < 0]
ys = [verts[v][1] for vs in left for v in vs]
yMin, yMax = min(ys), max(ys)
BINS = 6
print("left tail: %d components, y %.2f..%.2f" % (len(left), yMin, yMax))
for bi in range(BINS):
    lo = yMax - (yMax - yMin) * (bi + 1) / BINS
    hi = yMax - (yMax - yMin) * bi / BINS
    row = []
    for ci, vs in enumerate(left):
        sel = [verts[v] for v in vs if lo <= verts[v][1] <= hi]
        if len(sel) < 5:
            continue
        cx = sum(p[0] for p in sel) / len(sel)
        cz = sum(p[2] for p in sel) / len(sel)
        sx = max(p[0] for p in sel) - min(p[0] for p in sel)
        sz = max(p[2] for p in sel) - min(p[2] for p in sel)
        row.append("c%d n%3d x%6.2f z%6.2f (dx%.1f dz%.1f)" % (ci, len(sel), cx, cz, sx, sz))
    print("y %.1f..%.1f: %s" % (lo, hi, " | ".join(row)))

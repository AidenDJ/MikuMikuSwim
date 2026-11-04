# -*- coding: utf-8 -*-
"""Probe the Hair03 material geometry: connected components per side.

Usage: python -I tools/hair_probe.py <model.pmx>
Prints, for each side, the number of separate ribbon islands, their size,
and the bounding box / centroid of each island.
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
f32()  # version
gcount = u8()
globals_ = [u8() for _ in range(gcount)]
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx, mo_idx, r_idx = globals_
read_text(text_enc)
read_text(text_enc)
read_text(text_enc)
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
    else:
        raise RuntimeError("bad weight type %d" % wt)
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
    u8()  # flags
    pos += 16 + 4
    pos += t_idx  # texture
    pos += t_idx  # sphere
    u8()
    toon_mode = u8()
    if toon_mode == 0:
        pos += t_idx
    else:
        u8()
    read_text(text_enc)
    surface = i32()
    mat_names.append(mn)
    mat_surface.append(surface)

# Which material is Hair03?
hair_mats = [i for i, n in enumerate(mat_names) if "hair03" in n.lower()]
print("materials:", mcount)
print("hair03 material indices:", hair_mats)
if not hair_mats:
    sys.exit(1)

# Triangle index ranges per material (surface counts are triangle counts).
tri_base = 0
mat_range = []
for n, s in zip(mat_names, mat_surface):
    mat_range.append((tri_base, tri_base + s))
    tri_base += s

hairs = set(hair_mats)
tris = []
for mi in hairs:
    a, b = mat_range[mi]
    # Some exporters store the per-material surface count in vertex indices.
    a, b = a // 3, b // 3
    for t in range(a, b):
        tris.append((faces[3 * t], faces[3 * t + 1], faces[3 * t + 2]))
print("hair triangles:", len(tris))

# Union-find over hair vertices.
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

print("components (both sides):", len(comps))
for root, vs in sorted(comps.items(), key=lambda kv: -len(kv[1])):
    xs = [verts[v][0] for v in vs]
    ys = [verts[v][1] for v in vs]
    zs = [verts[v][2] for v in vs]
    cx = sum(xs) / len(xs)
    cy = sum(ys) / len(ys)
    cz = sum(zs) / len(zs)
    print("  n=%4d  centroid=(%7.3f,%7.3f,%7.3f)  bbox x[%6.3f,%6.3f] y[%6.3f,%6.3f] z[%6.3f,%6.3f]"
          % (len(vs), cx, cy, cz, min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)))

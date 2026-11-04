# -*- coding: utf-8 -*-
"""Per-material UV region + alpha statistics from a PMX, read-only.

Usage: python -I tools/pmx_uv_alpha.py <model.pmx> [material-name-filter]
Textures are sampled with PIL exactly where the material's own triangles
point, so a "translucent" verdict can be checked against the atlas region
instead of the sheet-wide average.
"""
import os
import struct
import sys

try:
    from PIL import Image
except Exception:
    Image = None

path = sys.argv[1]
name_filter = sys.argv[2] if len(sys.argv) > 2 else None
data = open(path, "rb").read()
o = 0


def u8():
    global o
    v = data[o]
    o += 1
    return v


def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]
    o += 4
    return v


def f32():
    global o
    v = struct.unpack_from("<f", data, o)[0]
    o += 4
    return v


def raw(n):
    global o
    v = data[o:o + n]
    o += n
    return v


def text(enc):
    n = i32()
    b = raw(n)
    return b.decode("utf-16-le" if enc == 0 else "utf-8", "replace")


def idx(size):
    global o
    if size == 1:
        v = struct.unpack_from("<b", data, o)[0]
        o += 1
        return v
    if size == 2:
        v = struct.unpack_from("<h", data, o)[0]
        o += 2
        return v
    v = struct.unpack_from("<i", data, o)[0]
    o += 4
    return v


assert raw(4) == b"PMX ", "not a PMX file"
version = f32()
gcount = u8()
g = [u8() for _ in range(gcount)]
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx, mo_idx, r_idx = g[:8]
if gcount > 8:
    raw(gcount - 8)
text(text_enc)
text(text_enc)
text(text_enc)
text(text_enc)

vcount = i32()
uvs = []
for _ in range(vcount):
    o += 12 + 12
    uvs.append(struct.unpack_from("<2f", data, o))
    o += 8
    o += add_uv * 16
    wt = u8()
    if wt == 0:
        o += b_idx
    elif wt == 1:
        o += 2 * b_idx + 4
    elif wt == 2:
        o += 4 * b_idx + 16
    elif wt == 3:
        o += 2 * b_idx + 4 + 36
    elif wt == 4:
        o += 4 * b_idx + 16
    else:
        raise RuntimeError("bad weight type %d" % wt)
    o += 4

fcount = i32()
faces = []
for _ in range(fcount // 3):
    a = idx(v_idx)
    b = idx(v_idx)
    c = idx(v_idx)
    faces.append((a, b, c))

textures = [text(text_enc) for _ in range(i32())]


def texture_path(rel):
    rel = rel.replace(chr(92), os.sep)
    return os.path.join(os.path.dirname(path), rel)


mcount = i32()
mats = []
start = 0
for i in range(mcount):
    name = text(text_enc)
    text(text_enc)
    diffuse = struct.unpack_from("<4f", data, o)
    o += 16
    o += 12
    o += 4
    o += 12
    flags = u8()
    o += 16
    o += 4
    tindex = idx(t_idx)
    o += t_idx
    o += 1
    toon = u8()
    if toon == 1:
        o += t_idx
    else:
        o += 1
    memo = text(text_enc)
    surfaces = i32()
    mats.append(dict(name=name, alpha=diffuse[3], flags=flags, tex=tindex,
                     memo=memo, surfaces=surfaces, start=start))
    start += surfaces

cache = {}


def image_for(rel):
    if rel not in cache:
        p = texture_path(rel)
        cache[rel] = Image.open(p).convert("RGBA") if (Image and os.path.isfile(p)) else None
    return cache[rel]


for m in mats:
    if name_filter and name_filter not in m["name"]:
        continue
    rel = textures[m["tex"]] if 0 <= m["tex"] < len(textures) else ""
    im = image_for(rel) if rel else None
    if im is None:
        print("%-22s a=%.2f tex=%-24s NO IMAGE" % (m["name"], m["alpha"], rel))
        continue
    w, h = im.size
    px = im.load()
    lo = [9e9, 9e9]
    hi = [-9e9, -9e9]
    hist = [0] * 256
    tris = m["surfaces"] // 3
    step = max(1, tris // 4000)
    took = 0
    for t in range(0, tris, step):
        tri = faces[m["start"] // 3 + t]
        pts = []
        for vi in tri:
            u, v = uvs[vi]
            lo[0] = min(lo[0], u)
            lo[1] = min(lo[1], v)
            hi[0] = max(hi[0], u)
            hi[1] = max(hi[1], v)
            pts.append((u, v))
        cx = sum(p[0] for p in pts) / 3.0
        cy = sum(p[1] for p in pts) / 3.0
        for u, v in pts + [(cx, cy)]:
            x = min(w - 1, max(0, int(u * w)))
            y = min(h - 1, max(0, int(v * h)))
            hist[px[x, y][3]] += 1
            took += 1
    partial = sum(hist[16:241])
    zero = hist[0]
    full = hist[255]
    peak = max(range(16, 241), key=lambda a: hist[a]) if partial else 0
    print("%-22s a=%.2f uv=[%.3f..%.3f, %.3f..%.3f] tex=%-22s n=%d zero=%.0f%% partial=%.0f%% full=%.0f%% peak=%d"
          % (m["name"], m["alpha"], lo[0], hi[0], lo[1], hi[1], rel, took,
             100.0 * zero / took, 100.0 * partial / took, 100.0 * full / took, peak))

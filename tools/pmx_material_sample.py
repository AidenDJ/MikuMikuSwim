# -*- coding: utf-8 -*-
"""Sample each material's texture through its own UVs and report the colour
that lives inside the translucent band.

MMD alpha sheets often keep junk in the RGB of their transparent pixels (a
flat colour painted only for the alpha channel). Under alpha blending that
junk is invisible; drawn solid it shows up as a coloured patch. This prints
mean RGB per alpha band so a "the hair shadow turned red" report can be
checked against the file instead of the screen.

Usage: python -I -X utf8 tools/pmx_material_sample.py <model.pmx> [name ...]
"""
import os
import struct
import sys

from PIL import Image

path = sys.argv[1]
only = set(sys.argv[2:])
root = os.path.dirname(path)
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


def idx(s):
    global o
    s = abs(s)
    if s == 1:
        v = struct.unpack_from("<b", d, o)[0]
        o += 1
    elif s == 2:
        v = struct.unpack_from("<h", d, o)[0]
        o += 2
    else:
        v = struct.unpack_from("<i", d, o)[0]
        o += 4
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
uvs = []
for _ in range(vc):
    raw(12)          # position
    raw(12)          # normal
    uvs.append((f32(), f32()))
    raw(auv * 16)
    wt = u8()
    if wt == 0:
        raw(abs(bi))
    elif wt == 1:
        raw(2 * abs(bi) + 4)
    elif wt == 2:
        raw(4 * abs(bi) + 16)
    elif wt == 3:
        raw(2 * abs(bi) + 4 + 36)
    elif wt == 4:
        raw(4 * abs(bi) + 16)
    else:
        raise RuntimeError("bad weight type %d" % wt)
    raw(4)

indices = []
for _ in range(abs(i32())):
    if abs(vi) == 1:
        indices.append(struct.unpack_from("<B", d, o)[0])
        o += 1
    elif abs(vi) == 2:
        indices.append(struct.unpack_from("<H", d, o)[0])
        o += 2
    else:
        indices.append(struct.unpack_from("<I", d, o)[0])
        o += 4
textures = [text(enc) for _ in range(i32())]

mats = []
for i in range(i32()):
    name = text(enc)
    text(enc)
    alpha = [f32() for _ in range(4)][3]
    raw(12 + 4 + 12)
    raw(1)
    raw(16 + 4)
    tex = idx(ti)
    idx(ti)
    u8()
    toon_flag = u8()
    raw(abs(ti) if toon_flag == 0 else 1)
    text(enc)
    surfaces = i32()
    mats.append({"name": name, "alpha": alpha, "tex": tex, "count": surfaces})

images = {}


def load(tex_index):
    if tex_index < 0 or tex_index >= len(textures):
        return None
    rel = textures[tex_index].replace("\\", "/")
    if rel in images:
        return images[rel]
    img = None
    for candidate in (rel, rel.replace("/", "\\")):
        p = os.path.join(root, candidate)
        if os.path.isfile(p):
            try:
                img = Image.open(p).convert("RGBA")
            except Exception as error:
                print("  ! cannot open", p, error)
                img = None
            break
    images[rel] = img
    return img


start = 0
print("%-14s %-30s %-5s %-5s %-6s %-13s %-9s %-9s %s" % (
    "material", "texture", "zero", "mid", "opaque", "alpha p10/50/90",
    "rgb(0)", "rgb(mid)", "rgb(255)"))
for mat in mats:
    tri_start = start
    start += mat["count"]
    if only and mat["name"] not in only:
        continue
    img = load(mat["tex"])
    if img is None:
        print("%-14s %-30s (no texture)" % (mat["name"], textures[mat["tex"]] if 0 <= mat["tex"] < len(textures) else "-"))
        continue
    w, h = img.size
    px = img.load()
    band = [None, None, None]   # sum r,g,b / count
    band = [[0, 0, 0, 0] for _ in range(3)]
    alphas = []
    step = max(1, mat["count"] // 3000)
    for t in range(tri_start, tri_start + mat["count"], 3 * step):
        try:
            i0, i1, i2 = indices[t], indices[t + 1], indices[t + 2]
        except IndexError:
            break
        if max(i0, i1, i2) >= len(uvs):
            continue
        u = (uvs[i0][0] + uvs[i1][0] + uvs[i2][0]) / 3.0
        v = (uvs[i0][1] + uvs[i1][1] + uvs[i2][1]) / 3.0
        x = min(max(int((u % 1.0) * w), 0), w - 1)
        y = min(max(int((v % 1.0) * h), 0), h - 1)
        r, gg, b, a = px[x, y]
        k = 0 if a < 8 else (1 if a < 248 else 2)
        band[k][0] += r
        band[k][1] += gg
        band[k][2] += b
        band[k][3] += 1
        alphas.append(a)

    total = sum(band[k][3] for k in range(3)) or 1

    def mean(k):
        s = band[k]
        if s[3] == 0:
            return "-"
        return "(%d,%d,%d)" % (s[0] // s[3], s[1] // s[3], s[2] // s[3])

    def frac(k):
        return "%d%%" % (band[k][3] * 100 / total)

    alphas.sort()
    if alphas:
        p10 = alphas[len(alphas) // 10]
        p50 = alphas[len(alphas) // 2]
        p90 = alphas[len(alphas) * 9 // 10]
        spread = "a%d/%d/%d" % (p10, p50, p90)
    else:
        spread = "-"
    texname = textures[mat["tex"]] if 0 <= mat["tex"] < len(textures) else "-"
    print("%-14s %-30s %-5s %-5s %-6s %-13s %-9s %-9s %s" % (
        mat["name"], texname, frac(0), frac(1), frac(2), spread,
        mean(0), mean(1), mean(2)))

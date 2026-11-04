# -*- coding: utf-8 -*-
"""Whole-image alpha profile of every texture a PMX references.

Prints, per texture: size, % fully transparent, % opaque, % partial, the most
common alpha value (and its share of the image) and how many distinct alpha
values exist.  A *uniform* alpha channel (one value covering the whole sheet)
cannot be a painted mask - it is a leftover from the art pipeline and engines
like MMD end up drawing the sheet as if it were opaque.  A varying channel is
a real mask (soft decals, hair cards).

Usage: python -I -X utf8 tools/pmx_tex_alpha_profile.py <model.pmx>
"""
import os
import struct
import sys

try:
    from PIL import Image
except Exception:
    Image = None

path = sys.argv[1]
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
f32()
gcount = u8()
g = [u8() for _ in range(gcount)]
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx, mo_idx, r_idx = g[:8]
if gcount > 8:
    raw(gcount - 8)
for _ in range(4):
    text(text_enc)

vcount = i32()
for _ in range(vcount):
    o += 12 + 12 + 8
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
o += fcount * v_idx

textures = [text(text_enc) for _ in range(i32())]
mcount = i32()
mats = []
for i in range(mcount):
    name = text(text_enc)
    text(text_enc)
    diffuse = struct.unpack_from("<4f", data, o)
    o += 16 + 12 + 4 + 12
    flags = u8()
    o += 16 + 4
    tindex = idx(t_idx)
    o += t_idx + 1
    toon = u8()
    o += t_idx if toon == 1 else 1
    text(text_enc)
    i32()
    mats.append((name, diffuse[3], tindex))

used = {}
for name, alpha, ti in mats:
    if 0 <= ti < len(textures):
        used.setdefault(textures[ti], []).append((name, alpha))

print("textures=%d materials=%d" % (len(textures), mcount))
for rel, users in used.items():
    p = os.path.join(os.path.dirname(path), rel.replace("\\", os.sep))
    names = ",".join(n for n, _ in users[:4]) + ("..." if len(users) > 4 else "")
    if Image is None or not os.path.isfile(p):
        print("%-26s NO IMAGE users=%s" % (rel, names))
        continue
    im = Image.open(p)
    has_alpha = im.mode in ("RGBA", "LA", "PA") or "transparency" in im.info
    im = im.convert("RGBA")
    w, h = im.size
    hist = im.getchannel("A").histogram()
    total = w * h
    zero = hist[0]
    full = hist[255]
    partial = total - zero - full
    top = max(range(256), key=lambda a: hist[a])
    top_share = 100.0 * hist[top] / total
    distinct = sum(1 for a in range(256) if hist[a] > 0)
    print("%-26s %4dx%-4d alpha=%s zero=%.0f%% full=%.0f%% partial=%.0f%% "
          "top=%d(%.0f%%) distinct=%d users=%s"
          % (rel, w, h, "y" if has_alpha else "n",
             100.0 * zero / total, 100.0 * full / total, 100.0 * partial / total,
             top, top_share, distinct, names))

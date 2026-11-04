# -*- coding: utf-8 -*-
"""Dump PMX materials with the texture and sphere files they reference.

A material that shows the wrong sheet (a red shadow map on coloured hair, a
grey mask on the body) is a texture-assignment question, so this prints the
exact indices/names the file stores plus the diffuse alpha and the flag bits
that decide culling and blending.

Usage: python -I -X utf8 tools/pmx_material_dump.py <model.pmx>
"""
import struct
import sys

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
ver = f32()
gc = u8()
g = [u8() for _ in range(gc)]
enc, auv, vi, ti, mi, bi, moi, ri = g[:8]
if gc > 8:
    raw(gc - 8)
names = [text(enc) for _ in range(4)]

vc = i32()
for _ in range(vc):
    raw(32)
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
fc = i32()
raw(fc * abs(vi))
textures = [text(enc) for _ in range(i32())]

print("MODEL %s  version %.1f  textures=%d" % (names[0], ver, len(textures)))
print("%-4s %-12s %-45s %-45s %-6s %-6s %-5s %s" % (
    "#", "diffAlpha", "texture", "sphere", "toon", "flags", "cull", "name"))
mc = i32()
for i in range(mc):
    name = text(enc)
    eng = text(enc)
    diff = [f32() for _ in range(4)]
    raw(12 + 4 + 12)          # specular, specular strength, ambient
    flags = u8()
    raw(16 + 4)               # edge colour, edge size
    tex = idx(ti)
    sph = idx(ti)
    sph_mode = u8()
    toon_flag = u8()
    toon = idx(ti) if toon_flag == 0 else ("builtin", u8())
    memo = text(enc)
    surfaces = i32()
    tex_name = textures[tex] if 0 <= tex < len(textures) else "-"
    sph_name = textures[sph] if 0 <= sph < len(textures) else "-"
    if isinstance(toon, tuple):
        toon_name = "builtin%d" % toon[1]
    else:
        toon_name = textures[toon] if 0 <= toon < len(textures) else "-"
    print("%-4d %-12.3f %-45s %-45s %-6s 0x%02x %-5s %s  [%d tris, sphereMode=%d]"
          % (i, diff[3], tex_name, sph_name if sph >= 0 else "-", toon_name,
             flags, "off" if flags & 1 else "on", name, surfaces // 3, sph_mode))

# -*- coding: utf-8 -*-
"""Trace the bone loop of pmx_bone_flag_scan.py one bone at a time.

Prints (index, offset, flags, tail kind) for every bone and stops at the
first read that leaves the file, so a desynchronised reader shows the exact
bone where it happened. Usage:
    python -I -X utf8 tools/pmx_bone_debug.py <model.pmx>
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


assert raw(4) == b"PMX "
ver = f32()
gc = u8()
g = [u8() for _ in range(gc)]
enc, auv, vi, ti, mi, bi, moi, ri = g[:8]
if gc > 8:
    raw(gc - 8)
for _ in range(4):
    text(enc)
print("version", ver, "globals", g, "vertexCount", end=" ")
vc = i32()
print(vc)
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
print("faces", fc, "offset", o)
raw(fc * abs(vi))
tc = i32()
print("textures", tc, "offset", o)
for _ in range(tc):
    text(enc)
mc = i32()
print("materials", mc, "offset", o)
for _ in range(mc):
    text(enc)
    text(enc)
    raw(44 + 1 + 20)
    raw(abs(ti) * 2 + 1)
    shared = u8()
    raw(abs(ti) if shared == 0 else 1)
    text(enc)
    raw(4)
nb = i32()
print("bones", nb, "offset", o)
log = []
for i in range(nb):
    start = o
    try:
        name = text(enc)
        eng = text(enc)
    except Exception as error:
        print("BONE %d at %d unreadable: %s" % (i, start, error))
        print("last bones:", log[-8:])
        sys.exit(1)
    raw(12)
    parent = idx(bi)
    raw(4)
    flags = struct.unpack_from("<H", d, o)[0]
    o += 2
    if o > len(d):
        print("OVERFLOW at bone", i, "start", start, "name", repr(name))
        print("last bones:", log[-10:])
        sys.exit(1)
    kind = "bone" if flags & 0x0001 else "offset"
    if flags & 0x0001:
        idx(bi)
    else:
        raw(12)
    extra = ""
    if flags & 0x0080:
        # Set by some editors with no payload behind it, as in MMD.
        extra += " &0x0080"
    if flags & 0x0100:
        extra += " &0x0100"
    if flags & 0x0200:
        extra += " &0x0200"
    if flags & (0x0100 | 0x0200):
        raw(abs(bi) + 4)
    if flags & 0x0400:
        raw(12)
    if flags & 0x0800:
        raw(24)
    if flags & 0x2000:
        raw(4)
    links = 0
    if flags & 0x0020:
        idx(bi)
        raw(8)
        links = i32()
        for _k in range(links):
            idx(bi)
            if u8():
                raw(24)
    log.append((i, start, "0x%04x" % flags, kind, extra, "ik%d" % links))
    if i < 3 or o > len(d):
        print(log[-1])
print("end of bones offset", o, "file", len(d))

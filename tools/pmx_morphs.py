# -*- coding: utf-8 -*-
"""List PMX morphs; for material morphs print the per-material alpha offset.

Usage: python -I tools/pmx_morphs.py <model.pmx>
"""
import struct
import sys

path = sys.argv[1]
data = open(path, "rb").read()
o = 0


def u8():
    global o
    v = data[o]; o += 1; return v


def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]; o += 4; return v


def f32():
    global o
    v = struct.unpack_from("<f", data, o)[0]; o += 4; return v


def raw(n):
    global o
    v = data[o:o + n]; o += n; return v


def text(enc):
    n = i32(); b = raw(n)
    return b.decode("utf-16-le" if enc == 0 else "utf-8", "replace")


def idx(size):
    global o
    if size == 1:
        v = struct.unpack_from("<b", data, o)[0]; o += 1; return v
    if size == 2:
        v = struct.unpack_from("<h", data, o)[0]; o += 2; return v
    v = struct.unpack_from("<i", data, o)[0]; o += 4; return v


assert raw(4) == b"PMX ", "not a PMX file"
version = f32()
gcount = u8()
g = [u8() for _ in range(gcount)]
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx, mo_idx, r_idx = g[:8]
if gcount > 8:
    raw(gcount - 8)
text(text_enc); text(text_enc); text(text_enc); text(text_enc)

vcount = i32()
for _ in range(vcount):
    o += 12 + 12 + 8 + add_uv * 16
    wt = u8()
    if wt == 0:
        o += b_idx
    elif wt == 1:
        o += 2 * b_idx + 4
    elif wt == 2:
        o += 4 * b_idx + 16
    elif wt == 3:
        o += 2 * b_idx + 4 + 36
    else:
        o += 4 * b_idx + 16
    o += 4

fcount = i32()
o += fcount * v_idx
textures = [text(text_enc) for _ in range(i32())]
mats = []
for _ in range(i32()):
    name = text(text_enc); text(text_enc)
    diffuse = struct.unpack_from("<4f", data, o); o += 16
    o += 12 + 4 + 12
    o += 1 + 16 + 4
    idx(t_idx)
    idx(t_idx)
    o += 1
    if u8() == 0:
        idx(t_idx)
    else:
        o += 1
    text(text_enc)
    o += 4
    mats.append((name, diffuse[3]))

bcount = i32()
for _ in range(bcount):
    text(text_enc); text(text_enc)
    o += 12
    idx(b_idx)
    o += 4
    flags = struct.unpack_from("<H", data, o)[0]; o += 2
    if flags & 1:
        idx(b_idx)
    else:
        o += 12
    if flags & (0x0100 | 0x0200):
        idx(b_idx); o += 4
    if flags & 0x0400:
        o += 12
    if flags & 0x0800:
        o += 24
    if flags & 0x2000:
        o += 4
    if flags & 0x0020:
        idx(b_idx); o += 4 + 4
        for _ in range(i32()):
            idx(b_idx)
            if u8():
                o += 24

mcount = i32()
counts = {}
for _ in range(mcount):
    name = text(text_enc); text(text_enc)
    panel = u8(); t = u8(); n = i32()
    counts[t] = counts.get(t, 0) + 1
    if t == 8:
        entry = m_idx + 16 + 12 + 4 + 12 + 16 + 4 + t_idx + t_idx + 1 + t_idx
        notes = []
        for _ in range(n):
            mi = idx(m_idx)
            diff = struct.unpack_from("<4f", data, o)
            o += 16
            spec = struct.unpack_from("<3f", data, o); o += 12
            o += 4
            amb = struct.unpack_from("<3f", data, o); o += 12
            o += 16 + 4
            tadd = idx(t_idx)
            sadd = idx(t_idx)
            smode = struct.unpack_from("<B", data, o)[0]; o += 1
            toadd = idx(t_idx)
            bits = []
            if abs(diff[3]) > 1e-6: bits.append("alpha%+.2f" % diff[3])
            if any(abs(c) > 1e-4 for c in diff[:3]): bits.append("rgb%+.2f,%+.2f,%+.2f" % diff[:3])
            if any(abs(c) > 1e-4 for c in amb): bits.append("amb%+.2f" % amb[0])
            if tadd: bits.append("tex%+d" % tadd)
            if sadd: bits.append("sph%+d" % sadd)
            if toadd: bits.append("toon%+d" % toadd)
            notes.append("%s[%s]" % (mats[mi][0], " ".join(bits) if bits else "?"))
        print("MATERIAL MORPH %s targets=%d %s" % (name, n, ", ".join(notes[:6])))
        continue
    if t == 0:
        o += n * (mo_idx + 4)
    elif t == 1:
        o += n * (v_idx + 12)
    elif t == 2:
        o += n * (b_idx + 28)
    elif 3 <= t <= 7:
        o += n * (v_idx + 16)
    elif t == 9:
        o += n * (v_idx + 16)
    elif t == 10:
        o += n * (r_idx + 29)
    else:
        raise RuntimeError("bad morph type %d" % t)

print("morphs", mcount, "types", sorted(counts.items()))
print("end", o, "size", len(data), "OK" if o == len(data) else "MISALIGNED")

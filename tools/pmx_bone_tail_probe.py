# -*- coding: utf-8 -*-
"""Report bones whose tail is a fixed offset, their weighted vertex counts and
the rigid bodies attached to them.

A single-bone cloth panel needs a tail that reaches down the panel: the tail
length is the only thing that can tell the solver how far the panel hangs.
This prints the numbers so a "tail too short" case is visible in data rather
than guessed at.

Usage: python -I -X utf8 tools/pmx_bone_tail_probe.py <model.pmx> [name-prefix]
"""
import struct
import sys

path = sys.argv[1]
prefix = sys.argv[2] if len(sys.argv) > 2 else "fs"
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


def vec3():
    return (f32(), f32(), f32())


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
weights = {}
verts = {}

for _ in range(vcount):
    pos = vec3()
    raw(20)  # normal, uv
    raw(add_uv * 16)
    wt = u8()
    bones = []
    if wt == 0:
        bones = [idx(b_idx)]
    elif wt == 1:
        bones = [idx(b_idx), idx(b_idx)]
        raw(4)
    elif wt == 2:
        for _k in range(4):
            bones.append(idx(b_idx))
        raw(16)
    elif wt == 3:
        bones = [idx(b_idx), idx(b_idx)]
        raw(4 + 36)
    elif wt == 4:
        raw(4 * b_idx + 16)
    else:
        raise RuntimeError("bad weight type %d" % wt)
    raw(4)  # edge scale
    for i in bones:
        weights[i] = weights.get(i, 0) + 1
        if i not in verts:
            verts[i] = (pos, pos)
        else:
            lo, hi = verts[i]
            verts[i] = (tuple(min(lo[k], pos[k]) for k in range(3)),
                        tuple(max(hi[k], pos[k]) for k in range(3)))

fcount = i32()
raw(fcount * abs(v_idx))

for _ in range(i32()):
    text(text_enc)

# materials
for _ in range(i32()):
    text(text_enc)
    text(text_enc)
    raw(16 + 12 + 4 + 12)
    raw(1)
    raw(16 + 4)
    raw(abs(t_idx) + abs(t_idx))
    raw(1)
    shared = u8()
    raw(abs(t_idx) if shared == 0 else 1)
    text(text_enc)
    raw(4)

nb = i32()
bones = []
for _ in range(nb):
    name = text(text_enc)
    text(text_enc)
    pos = vec3()
    parent = idx(b_idx)
    raw(4)
    flags = struct.unpack_from("<H", data, o)[0]
    o += 2
    if flags & 0x0001:
        tail = ("bone", idx(b_idx))
    else:
        tail = ("offset", vec3())
    if flags & (0x0100 | 0x0200):
        raw(abs(b_idx) + 4)   # inherit parent + ratio (rotation/translation);
                              # 0x0080 alone carries no payload, as in MMD
    if flags & 0x0400:
        raw(12)               # fixed axis
    if flags & 0x0800:
        raw(24)               # local axis
    if flags & 0x2000:
        raw(4)                # external parent key
    if flags & 0x0020:
        raw(abs(b_idx))       # IK target
        raw(8)                # loop count + limit angle
        cnt = i32()
        for _k in range(cnt):
            raw(abs(b_idx))
            if u8() != 0:
                raw(24)
    bones.append({"name": name, "pos": pos, "parent": parent, "tail": tail})

for i, b in enumerate(bones):
    b["index"] = i


def dist(b):
    # A tail is either a reference to another bone or a raw offset from the
    # bone; only the offset case is a length of its own.
    if b["tail"][0] == "bone":
        target = b["tail"][1]
        if target < 0 or target >= nb or target == b["index"]:
            return None
        q = bones[target]["pos"]
        p = b["pos"]
        return ((p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2 + (p[2] - q[2]) ** 2) ** 0.5
    o = b["tail"][1]
    return (o[0] ** 2 + o[1] ** 2 + o[2] ** 2) ** 0.5


def span(i):
    box = verts.get(i)
    if box is None:
        return None, None
    lo, hi = box
    diag = ((hi[0] - lo[0]) ** 2 + (hi[1] - lo[1]) ** 2 + (hi[2] - lo[2]) ** 2) ** 0.5
    drop = ((hi[1] - lo[1]) ** 2) ** 0.5
    return diag, drop


hits = 0
for i, b in enumerate(bones):
    if not b["name"].startswith(prefix):
        continue
    hits += 1
    d = dist(b)
    diag, drop = span(i)
    print("%-12s w=%-4d parent=%-3d pos=(%.2f,%.2f,%.2f) tail=%-6s(%s) vtx_diag=%-6s vtx_y=%-6s"
          % (b["name"], weights.get(i, 0), b["parent"],
             b["pos"][0], b["pos"][1], b["pos"][2],
             "%.3f" % d if d is not None else "none", b["tail"][0],
             "%.3f" % diag if diag is not None else "-",
             "%.3f" % drop if drop is not None else "-"))
print("bones matched=%d of %d" % (hits, nb))

# -*- coding: utf-8 -*-
"""Dump PMX bones and the materials weighted to them.

Usage:
  python -X utf8 tools/pmx_probe_secondary.py <model.pmx> [name-filter]
"""
import struct
import sys

path = sys.argv[1]
flt = sys.argv[2] if len(sys.argv) > 2 else r"センター|スカート|ネクタイ|skirt|center|tie"

data = open(path, "rb").read()
o = 0

def u8():
    global o
    v = data[o]; o += 1; return v

def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]; o += 4; return v

def u16():
    global o
    v = struct.unpack_from("<H", data, o)[0]; o += 2; return v

def f32():
    global o
    v = struct.unpack_from("<f", data, o)[0]; o += 4; return v

def vec3():
    global o
    v = struct.unpack_from("<3f", data, o); o += 12; return v

def read_bytes(n):
    global o
    v = data[o:o+n]; o += n; return v

def text(enc):
    n = i32()
    b = read_bytes(n)
    return b.decode("utf-16-le" if enc == 0 else "utf-8", "replace")

def idx(size):
    global o
    if size == 1:
        v = struct.unpack_from("<b", data, o)[0]; o += 1; return v
    if size == 2:
        v = struct.unpack_from("<h", data, o)[0]; o += 2; return v
    v = struct.unpack_from("<i", data, o)[0]; o += 4; return v

assert read_bytes(4) == b"PMX ", "not a PMX file"
version = f32()
gcount = u8()
globals_ = [u8() for _ in range(gcount)]
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx, mo_idx, r_idx = globals_
name = text(text_enc)
name_en = text(text_enc)
text(text_enc)
text(text_enc)

vcount = i32()
vpos = []
vweights = []
for _ in range(vcount):
    p = vec3()
    vec3()  # normal
    o += 8  # uv
    o += add_uv * 16
    wt = u8()
    if wt == 0:
        w = [(idx(b_idx), 1.0)]
    elif wt == 1:
        b0 = idx(b_idx); b1 = idx(b_idx); w0 = f32()
        w = [(b0, w0), (b1, 1.0 - w0)]
    elif wt == 2:
        bs = [idx(b_idx) for _ in range(4)]
        ws = [f32() for _ in range(4)]
        w = list(zip(bs, ws))
    elif wt == 3:
        b0 = idx(b_idx); b1 = idx(b_idx); w0 = f32()
        o += 36
        w = [(b0, w0), (b1, 1.0 - w0)]
    elif wt == 4:
        bs = [idx(b_idx) for _ in range(4)]
        ws = [f32() for _ in range(4)]
        w = list(zip(bs, ws))
    else:
        raise RuntimeError("weight type %d" % wt)
    o += 4  # edge scale
    vpos.append(p)
    vweights.append([(b, wt) for b, wt in w if b >= 0 and wt > 0.0])

fcount = i32()
faces = [idx(v_idx) for _ in range(fcount)]

tcount = i32()
textures = [text(text_enc) for _ in range(tcount)]

mcount = i32()
materials = []
for i in range(mcount):
    mn = text(text_enc)
    men = text(text_enc)
    o += 16 + 12 + 4 + 12
    flags = u8()
    o += 16 + 4
    ti = idx(t_idx)
    idx(t_idx)
    u8()
    toon = u8()
    if toon == 0:
        idx(t_idx)
    else:
        u8()
    text(text_enc)
    surface = i32()
    materials.append({"index": i, "name": mn, "en": men, "flags": flags,
                      "texture": textures[ti] if 0 <= ti < len(textures) else "",
                      "surface": surface})

bcount = i32()
bones = []
for i in range(bcount):
    bn = text(text_enc)
    be = text(text_enc)
    bp = vec3()
    parent = idx(b_idx)
    o += 4
    flags = u16()
    if flags & 0x0001:
        idx(b_idx)
    else:
        o += 12
    if flags & (0x0100 | 0x0200):
        idx(b_idx)
        o += 4
    if flags & 0x0400:
        o += 12
    if flags & 0x0800:
        o += 24
    if flags & 0x2000:
        o += 4
    if flags & 0x0020:
        idx(b_idx)
        o += 4 + 4
        links = i32()
        for _ in range(links):
            idx(b_idx)
            if u8() != 0:
                o += 24
    bones.append({"index": i, "name": bn, "en": be, "pos": bp,
                  "parent": parent, "flags": flags})

# Material -> unique vertices in its index range.
cur = 0
mat_verts = []
for m in materials:
    end = min(len(faces), cur + m["surface"])
    mat_verts.append(set(faces[cur:end]))
    cur = end

# Bone totals and per-material weights.
bone_total = [0.0] * bcount
for w in vweights:
    for b, x in w:
        if 0 <= b < bcount:
            bone_total[b] += x

children = [[] for _ in range(bcount)]
for b in bones:
    if 0 <= b["parent"] < bcount:
        children[b["parent"]].append(b["index"])

vert_mats = {}
for mi, verts in enumerate(mat_verts):
    for vi in verts:
        vert_mats.setdefault(vi, []).append(mi)

print("model:", name, "/", name_en, "version", version)
print("bones:", bcount, "materials:", mcount, "vertices:", vcount)
print()
print("matching bones:")
import re
pat = re.compile(flt, re.I)
match = set()
for b in bones:
    if pat.search(b["name"]) or pat.search(b["en"]):
        match.add(b["index"])
        chain = []
        cur = b
        for _ in range(12):
            chain.append("%s[%d]" % (cur["name"], cur["index"]))
            if cur["parent"] < 0 or cur["parent"] >= bcount:
                break
            cur = bones[cur["parent"]]
        print("%3d %-28s en=%-24s parent=%-28s pos=(%.3f,%.3f,%.3f) weight=%.2f"
              % (b["index"], b["name"], b["en"],
                 bones[b["parent"]]["name"] if 0 <= b["parent"] < bcount else "-",
                 b["pos"][0], b["pos"][1], b["pos"][2], bone_total[b["index"]]))
        print("    chain:", " <- ".join(chain))
        kids = ", ".join("%s[%d]" % (bones[c]["name"], c) for c in children[b["index"]][:8])
        print("    flags=0x%04x children: %s" % (b["flags"], kids if kids else "-"))
print()

# Vertices directly weighted to the center-tip helper, if present.
for b in bones:
    if "センター先" not in b["name"]:
        continue
    verts = []
    for vi, w in enumerate(vweights):
        for bi, x in w:
            if bi == b["index"] and x > 0.0:
                verts.append((vi, x))
                break
    face_set = set(faces)
    print("vertices weighted to %s[%d]: %d, total=%.2f, face-referenced=%d"
          % (b["name"], b["index"], len(verts), sum(x for _, x in verts),
             sum(1 for vi, _ in verts if vi in face_set)))
    for vi, x in verts[:40]:
        mats = ", ".join("%d:%s" % (mi, materials[mi]["name"]) for mi in vert_mats.get(vi, []))
        print("    v%-6d w=%.3f pos=(%.3f,%.3f,%.3f) mats=[%s] full=%s"
              % (vi, x, vpos[vi][0], vpos[vi][1], vpos[vi][2], mats,
                 ", ".join("%s:%.2f" % (bones[bi]["name"], wx) for bi, wx in vweights[vi])))
    print()


# Which materials carry the matching bones, and what else those materials weight.
for mi, m in enumerate(materials):
    weights = {}
    ys = []
    for vi in mat_verts[mi]:
        if vi < 0 or vi >= vcount:
            continue
        ys.append(vpos[vi][1])
        for b, x in vweights[vi]:
            weights[b] = weights.get(b, 0.0) + x
    hit = sum(v for b, v in weights.items() if b in match)
    if hit < 1.0:
        continue
    top = sorted(weights.items(), key=lambda kv: -kv[1])[:8]
    print("material %d %s / %s texture=%s verts=%d y=[%.2f,%.2f] matchWeight=%.1f"
          % (mi, m["name"], m["en"], m["texture"], len(mat_verts[mi]),
             min(ys), max(ys), hit))
    for b, v in top:
        print("    %6.1f  %s[%d]%s" % (v, bones[b]["name"], b,
                                        " *" if b in match else ""))
    print()

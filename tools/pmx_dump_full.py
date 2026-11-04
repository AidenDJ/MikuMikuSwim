# -*- coding: utf-8 -*-
"""Dump PMX materials, bones, rigid bodies and joints as JSON.

Usage: python -I tools/pmx_dump_full.py <model.pmx> <out.json>
Read-only parser; runs with -I so nothing from the model folder is imported.
"""
import json
import struct
import sys

path = sys.argv[1]
out = sys.argv[2]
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


def u16():
    global o
    v = struct.unpack_from("<H", data, o)[0]
    o += 2
    return v


def f32():
    global o
    v = struct.unpack_from("<f", data, o)[0]
    o += 4
    return v


def vec3():
    global o
    v = struct.unpack_from("<3f", data, o)
    o += 12
    return list(v)


def vec4():
    global o
    v = struct.unpack_from("<4f", data, o)
    o += 16
    return list(v)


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
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx, mo_idx, r_idx = g
if gcount > 8:
    raw(gcount - 8)
name = text(text_enc)
name_en = text(text_enc)
comment = text(text_enc)
comment_en = text(text_enc)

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
    elif wt == 4:
        o += 4 * b_idx + 16
    else:
        raise RuntimeError("bad weight type %d" % wt)
    o += 4

fcount = i32()
o += fcount * v_idx

textures = [text(text_enc) for _ in range(i32())]

materials = []
for i in range(i32()):
    m = {"index": i, "name": text(text_enc), "name_en": text(text_enc)}
    m["diffuse"] = vec4()
    m["specular"] = vec3()
    m["specularity"] = f32()
    m["ambient"] = vec3()
    m["flags"] = u8()
    m["edge_color"] = vec4()
    m["edge_size"] = f32()
    ti = idx(t_idx)
    si = idx(t_idx)
    m["texture"] = textures[ti] if 0 <= ti < len(textures) else ""
    m["sphere"] = textures[si] if 0 <= si < len(textures) else ""
    m["sphere_mode"] = u8()
    tm = u8()
    if tm == 0:
        tni = idx(t_idx)
        m["toon"] = textures[tni] if 0 <= tni < len(textures) else ""
    else:
        m["toon"] = "internal:%d" % u8()
    m["memo"] = text(text_enc)
    m["surface_count"] = i32()
    materials.append(m)

bones = []
for i in range(i32()):
    b = {"index": i, "name": text(text_enc), "name_en": text(text_enc)}
    b["pos"] = vec3()
    b["parent"] = idx(b_idx)
    b["layer"] = i32()
    flags = u16()
    b["flags"] = flags
    if flags & 1:
        b["tail"] = idx(b_idx)
    else:
        b["tail_offset"] = vec3()
    if flags & (0x0100 | 0x0200):
        b["inherit_parent"] = idx(b_idx)
        b["inherit_ratio"] = f32()
    if flags & 0x0400:
        b["fixed_axis"] = vec3()
    if flags & 0x0800:
        b["local_x"] = vec3()
        b["local_z"] = vec3()
    if flags & 0x2000:
        b["ext_key"] = i32()
    if flags & 0x0020:
        b["ik_target"] = idx(b_idx)
        b["ik_loop"] = i32()
        b["ik_limit"] = f32()
        links = []
        for _ in range(i32()):
            link = {"bone": idx(b_idx)}
            limited = u8()
            if limited:
                link["min"] = vec3()
                link["max"] = vec3()
            links.append(link)
        b["ik_links"] = links
    bones.append(b)

morphs = []
for _ in range(i32()):
    mo = {"name": text(text_enc), "name_en": text(text_enc), "panel": u8()}
    mo["type"] = u8()
    mo["count"] = i32()
    mo["offset"] = o
    t = mo["type"]
    if t == 0:
        o += mo["count"] * (mo_idx + 4)
    elif t == 1:
        o += mo["count"] * (v_idx + 12)
    elif t == 2:
        o += mo["count"] * (b_idx + 28)
    elif 3 <= t <= 7:
        o += mo["count"] * (v_idx + 16)
    elif t == 8:
        o += mo["count"] * (m_idx + 113)
    elif t == 9:
        o += mo["count"] * (v_idx + 16)
    elif t == 10:
        o += mo["count"] * (r_idx + 29)
    else:
        raise RuntimeError("bad morph type %d" % t)
    morphs.append(mo)

frames = []
for _ in range(i32()):
    fr = {"name": text(text_enc), "name_en": text(text_enc), "special": u8()}
    fr["count"] = i32()
    for _ in range(fr["count"]):
        t = u8()
        o += b_idx if t == 0 else mo_idx
    frames.append(fr)

bodies = []
for i in range(i32()):
    rb = {"index": i, "name": text(text_enc), "name_en": text(text_enc)}
    rb["bone"] = idx(b_idx)
    rb["group"] = u8()
    rb["mask"] = u16()
    rb["shape"] = u8()
    rb["size"] = vec3()
    rb["pos"] = vec3()
    rb["rot"] = vec3()
    rb["mass"] = f32()
    rb["move_damp"] = f32()
    rb["rot_damp"] = f32()
    rb["bounce"] = f32()
    rb["friction"] = f32()
    rb["mode"] = u8()
    bodies.append(rb)

joints = []
for i in range(i32()):
    jt = {"index": i, "name": text(text_enc), "name_en": text(text_enc)}
    jt["type"] = u8()
    jt["a"] = idx(r_idx)
    jt["b"] = idx(r_idx)
    jt["pos"] = vec3()
    jt["rot"] = vec3()
    jt["move_min"] = vec3()
    jt["move_max"] = vec3()
    jt["rot_min"] = vec3()
    jt["rot_max"] = vec3()
    jt["spring_pos"] = vec3()
    jt["spring_rot"] = vec3()
    joints.append(jt)

result = {
    "version": version,
    "name": name,
    "textures": textures,
    "materials": materials,
    "bones": bones,
    "rigid_bodies": bodies,
    "joints": joints,
    "morph_count": len(morphs),
    "end": o,
    "size": len(data),
}
with open(out, "w", encoding="utf-8") as f:
    json.dump(result, f, ensure_ascii=False, indent=1)
print("bones", len(bones), "materials", len(materials), "bodies", len(bodies),
      "joints", len(joints), "morphs", len(morphs), "end", o, "size", len(data))

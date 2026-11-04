import struct
import json
import sys

path = sys.argv[1]
out = sys.argv[2]

with open(path, "rb") as f:
    data = f.read()

pos = 0
def u8():
    global pos
    v = data[pos]; pos += 1; return v
def i32():
    global pos
    v = struct.unpack_from("<i", data, pos)[0]; pos += 4; return v
def f32():
    global pos
    v = struct.unpack_from("<f", data, pos)[0]; pos += 4; return v
def read_sized(n):
    global pos
    v = data[pos:pos+n]; pos += n; return v
def read_text(enc):
    n = i32()
    if n == 0:
        return ""
    b = read_sized(n)
    if enc == 0:
        return b.decode("utf-16-le", errors="replace")
    return b.decode("utf-8", errors="replace")

magic = read_sized(4)
version = f32()
gcount = u8()
globals_ = [u8() for _ in range(gcount)]
text_enc, add_uv, v_idx, t_idx, m_idx, b_idx, mo_idx, r_idx = globals_
name = read_text(text_enc)
name_en = read_text(text_enc)
comment = read_text(text_enc)
comment_en = read_text(text_enc)

vcount = i32()
for _ in range(vcount):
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
        raise RuntimeError("bad weight type %d at vertex %d" % (wt, _))
    pos += 4  # edge scale

fcount = i32()
# PMX stores the number of vertex indices here (3 per triangle)
pos += fcount * v_idx

tcount = i32()
textures = [read_text(text_enc) for _ in range(tcount)]

mcount = i32()
materials = []
for i in range(mcount):
    mn = read_text(text_enc)
    men = read_text(text_enc)
    diffuse = [f32() for _ in range(4)]
    specular = [f32() for _ in range(3)]
    specularity = f32()
    ambient = [f32() for _ in range(3)]
    flags = u8()
    edge_color = [f32() for _ in range(4)]
    edge_size = f32()
    tex_index = int.from_bytes(read_sized(t_idx), "little", signed=True)
    sphere_index = int.from_bytes(read_sized(t_idx), "little", signed=True)
    sphere_mode = u8()
    toon_mode = u8()
    if toon_mode == 0:
        toon_index = int.from_bytes(read_sized(t_idx), "little", signed=True)
        toon_name = textures[toon_index] if 0 <= toon_index < len(textures) else ""
    else:
        toon_index = u8()
        toon_name = "internal:%d" % toon_index
    memo = read_text(text_enc)
    surface_count = i32()
    materials.append({
        "index": i,
        "name": mn,
        "name_en": men,
        "diffuse": diffuse,
        "specular": specular,
        "specularity": specularity,
        "ambient": ambient,
        "flags": flags,
        "no_cull": bool(flags & 1),
        "edge_color": edge_color,
        "edge_size": edge_size,
        "texture_index": tex_index,
        "texture": textures[tex_index] if 0 <= tex_index < len(textures) else "",
        "sphere_index": sphere_index,
        "sphere_mode": sphere_mode,
        "toon_mode": toon_mode,
        "toon_index": toon_index,
        "toon": toon_name,
        "memo": memo,
        "surface_count": surface_count,
    })

result = {
    "version": version,
    "name": name,
    "name_en": name_en,
    "globals": {
        "text_encoding": text_enc,
        "add_uv": add_uv,
        "vertex_index_size": v_idx,
        "texture_index_size": t_idx,
        "material_index_size": m_idx,
        "bone_index_size": b_idx,
        "morph_index_size": mo_idx,
        "rigidbody_index_size": r_idx,
    },
    "textures": textures,
    "materials": materials,
}
with open(out, "w", encoding="utf-8") as f:
    json.dump(result, f, ensure_ascii=False, indent=1)
print("materials", len(materials), "textures", len(textures), "version", version)

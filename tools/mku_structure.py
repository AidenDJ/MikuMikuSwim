"""List MKU1 materials, meshes and per-submesh bounding boxes."""
import struct
import sys

path = sys.argv[1]
data = open(path, "rb").read()
o = 4

def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]
    o += 4
    return v

def s():
    global o
    n = i32()
    v = data[o:o + n].decode("utf-8", "replace")
    o += n
    return v

ver = i32()
nb = i32()
for _ in range(nb):
    s(); i32(); o += 12 + 16

nm = i32()
mats = []
for _ in range(nm):
    name = s(); tex = s(); cull = i32()
    mats.append((name, tex, cull))

print("version", ver, "bones", nb, "materials", nm)
for i, (n, t, c) in enumerate(mats):
    print("  MAT %2d  %-28s tex=%-22s cull=%d" % (i, n, t, c))

nmesh = i32()
for _ in range(nmesh):
    name = s()
    nv = i32()
    pos = []
    bones = []
    for _ in range(nv):
        px, py, pz, nx, ny, nz, u, v = struct.unpack_from("<3f3f2f", data, o)
        bi = struct.unpack_from("<4i", data, o + 32)
        pos.append((px, py, pz))
        bones.append(bi)
        o += 64
    ns = i32()
    print("MESH %s verts=%d submeshes=%d" % (name, nv, ns))
    for si in range(ns):
        mi = i32(); ic = i32()
        idx = list(struct.unpack_from("<%di" % ic, data, o))
        o += 4 * ic
        ids = set(idx)
        xs = [pos[i][0] for i in ids]
        ys = [pos[i][1] for i in ids]
        zs = [pos[i][2] for i in ids]
        # bone usage of this submesh (union of first influence)
        bset = sorted(set(bones[i][0] for i in ids))
        print("  SUB %2d mat=%-28s tris=%5d verts=%5d bbox=(%.2f..%.2f, %.2f..%.2f, %.2f..%.2f)"
              % (si, mats[mi][0], ic // 3, len(ids),
                 min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)))
        print("        bones0=%s" % (bset[:12],))

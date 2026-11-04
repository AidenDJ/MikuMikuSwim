# -*- coding: utf-8 -*-
"""Check whether the sleeve trim and the black cuff overlap in the cuff zone."""
import math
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


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz)


def qrot(q, v):
    x, y, z, w = q
    vx, vy, vz = v
    tx = 2 * (y * vz - z * vy)
    ty = 2 * (z * vx - x * vz)
    tz = 2 * (x * vy - y * vx)
    return (vx + w * tx + (y * tz - z * ty),
            vy + w * ty + (z * tx - x * tz),
            vz + w * tz + (x * ty - y * tx))


ver = i32()
nb = i32()
bones = []
for _ in range(nb):
    name = s()
    par = i32()
    pos = struct.unpack_from("<3f", data, o)
    o += 12
    quat = struct.unpack_from("<4f", data, o)
    o += 16
    bones.append((name, par, pos, quat))

world = [None] * nb


def bone_world(i):
    if world[i] is not None:
        return world[i]
    _, p, pos, q = bones[i]
    if p < 0 or p >= nb:
        world[i] = (pos, q)
        return world[i]
    pp, pq = bone_world(p)
    world[i] = (tuple(pp[k] + qrot(pq, pos)[k] for k in range(3)), qmul(pq, q))
    return world[i]


by_name = {b[0]: i for i, b in enumerate(bones)}

nm = i32()
mats = []
for _ in range(nm):
    name = s()
    tex = s()
    cull = i32()
    mats.append(name)
print("materials:", list(enumerate(mats)))

nmesh = i32()
for _ in range(nmesh):
    mesh_name = s()
    nv = i32()
    pos = []
    for _ in range(nv):
        px, py, pz = struct.unpack_from("<3f", data, o)
        pos.append((px, py, pz))
        o += 64
    ns = i32()
    sub_verts = {}
    for si in range(ns):
        mi = i32()
        ic = i32()
        idx = struct.unpack_from("<%di" % ic, data, o)
        o += 4 * ic
        sub_verts.setdefault(mats[mi], set()).update(idx)

    if mesh_name.lower() != "miku_body":
        continue

    for side in ("L", "R"):
        a = bone_world(by_name["elbow_" + side])[0]
        b = bone_world(by_name["hand_" + side])[0]
        axis = [b[k] - a[k] for k in range(3)]
        length = math.sqrt(sum(v * v for v in axis))
        axis = [v / length for v in axis]

        groups = {}
        for mat, ids in sub_verts.items():
            for i in ids:
                rel = [pos[i][k] - a[k] for k in range(3)]
                along = sum(rel[k] * axis[k] for k in range(3))
                t = along / length
                radial = [rel[k] - axis[k] * along for k in range(3)]
                r = math.sqrt(sum(v * v for v in radial))
                if 0.45 <= t <= 1.10 and r <= 0.12:
                    groups.setdefault(mat, []).append(i)

        print("%s zone: %s" % (side, {k: len(v) for k, v in groups.items()}))

        # Radius profile per material, to see how thick the sleeve and the lining are.
        for mat in (mats[0], "Black", "Light3", "Light4"):
            ids = groups.get(mat, [])
            if not ids:
                continue
            for lo, hi in ((0.45, 0.75), (0.75, 0.95), (0.95, 1.10)):
                rs = []
                for i in ids:
                    rel = [pos[i][k] - a[k] for k in range(3)]
                    along = sum(rel[k] * axis[k] for k in range(3))
                    t = along / length
                    if not (lo <= t < hi):
                        continue
                    radial = [rel[k] - axis[k] * along for k in range(3)]
                    rs.append(math.sqrt(sum(x * x for x in radial)))
                if rs:
                    rs.sort()
                    print("  %-7s t=%.2f..%.2f n=%4d r[min/med/max]=%.3f/%.3f/%.3f"
                          % (mat, lo, hi, len(rs), rs[0], rs[len(rs) // 2], rs[-1]))

        light = []
        for m in ("Light3", "Light4"):
            light += groups.get(m, [])
        black = groups.get("Black", [])
        shared = set(light) & set(black)
        print("  shared indices Light vs Black: %d (Light %d, Black %d)"
              % (len(shared), len(light), len(black)))
        if light and black:
            best = 1e9
            for i in light[::max(1, len(light) // 400)]:
                for j in black[::max(1, len(black) // 400)]:
                    d = math.dist(pos[i], pos[j])
                    if d < best:
                        best = d
            print("  nearest sampled Light<->Black vertex distance: %.4f m" % best)

# -*- coding: utf-8 -*-
"""Simulate the sleeve taper and report the clearance against the arm skin."""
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
    s()
    i32()
    mats.append(name)

nmesh = i32()
CLOTH = {"Black", "Light3", "Light4"}
for _ in range(nmesh):
    mesh_name = s()
    nv = i32()
    pos = []
    for _ in range(nv):
        pos.append(struct.unpack_from("<3f", data, o))
        o += 64
    ns = i32()
    mat_of_vert = {}
    for si in range(ns):
        mi = i32()
        ic = i32()
        idx = struct.unpack_from("<%di" % ic, data, o)
        o += 4 * ic
        for i in idx:
            mat_of_vert.setdefault(i, mats[mi])

    if mesh_name.lower() != "miku_body":
        continue

    ZoneStart, ZoneEnd, EndT = 0.45, 1.10, 1.04
    CapStart, CapEnd, MaxRadius, Bins = 0.052, 0.034, 0.12, 48

    for side in ("L", "R"):
        a = bone_world(by_name["elbow_" + side])[0]
        b = bone_world(by_name["hand_" + side])[0]
        axis = [b[k] - a[k] for k in range(3)]
        length = math.sqrt(sum(v * v for v in axis))
        axis = [v / length for v in axis]

        def measure(i):
            rel = [pos[i][k] - a[k] for k in range(3)]
            along = sum(rel[k] * axis[k] for k in range(3))
            t = along / length
            radial = [rel[k] - axis[k] * along for k in range(3)]
            return t, along, math.sqrt(sum(v * v for v in radial))

        maxr = [0.0] * Bins
        skinr = [0.0] * Bins
        skin_min = [9.9] * Bins
        for i, m in mat_of_vert.items():
            t, along, r = measure(i)
            if not (ZoneStart <= t <= ZoneEnd) or r > MaxRadius:
                continue
            bnk = min(Bins - 1, max(0, int((t - ZoneStart) / (ZoneEnd - ZoneStart) * Bins)))
            if m in CLOTH:
                maxr[bnk] = max(maxr[bnk], r)
            elif m == mats[0]:
                skinr[bnk] = max(skinr[bnk], r)
                skin_min[bnk] = min(skin_min[bnk], r)

        scale = []
        for bnk in range(Bins):
            u = (bnk + 0.5) / Bins
            cap = CapStart + (CapEnd - CapStart) * (u * u * (3 - 2 * u))
            scale.append(min(1.0, cap / maxr[bnk]) if maxr[bnk] > 1e-4 else 1.0)

        for bnk in range(Bins):
            if maxr[bnk] > 0:
                u = (bnk + 0.5) / Bins
                cap = CapStart + (CapEnd - CapStart) * (u * u * (3 - 2 * u))
                clearance = cap - skinr[bnk] if skinr[bnk] > 0 else float("nan")
                print("%s bin %2d t=%.2f maxR=%.3f cap=%.3f s=%.2f skinMax=%s clear=%s"
                      % (side, bnk, ZoneStart + (bnk + 0.5) / Bins * (ZoneEnd - ZoneStart),
                         maxr[bnk], cap, scale[bnk],
                         ("%.3f" % skinr[bnk]) if skinr[bnk] > 0 else "  -  ",
                         ("%.3f" % clearance) if clearance == clearance else "  -  "))

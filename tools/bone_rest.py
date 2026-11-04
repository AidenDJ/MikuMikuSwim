# -*- coding: utf-8 -*-
"""Compose MKU1 rest transforms and print arm chain lengths."""
import struct, sys, math
path = sys.argv[1]
data = open(path, "rb").read(); o = 4
def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]; o += 4; return v
def s():
    global o
    n = i32(); v = data[o:o+n].decode("utf-8", "replace"); o += n; return v
ver = i32(); nb = i32()
B = []
for i in range(nb):
    name = s(); par = i32()
    pos = struct.unpack_from("<3f", data, o); o += 12
    quat = struct.unpack_from("<4f", data, o); o += 16
    B.append((name, par, pos, quat))
# quaternion helpers (x,y,z,w)
def qmul(a, b):
    ax, ay, az, aw = a; bx, by, bz, bw = b
    return (aw*bx + ax*bw + ay*bz - az*by,
            aw*by - ax*bz + ay*bw + az*bx,
            aw*bz + ax*by - ay*bx + az*bw,
            aw*bw - ax*bx - ay*by - az*bz)
def qrot(q, v):
    x, y, z, w = q; vx, vy, vz = v
    # t = 2*cross(q.xyz, v)
    tx = 2*(y*vz - z*vy); ty = 2*(z*vx - x*vz); tz = 2*(x*vy - y*vx)
    return (vx + w*tx + (y*tz - z*ty),
            vy + w*ty + (z*tx - x*tz),
            vz + w*tz + (x*ty - y*tx))
W = [None]*nb
def world(i):
    if W[i] is not None: return W[i]
    n, p, pos, q = B[i]
    if p < 0 or p >= nb:
        W[i] = (pos, q); return W[i]
    pp, pq = world(p)
    wp = tuple(pp[k] + qrot(pq, pos)[k] for k in range(3))
    wq = qmul(pq, q)
    W[i] = (wp, wq); return W[i]
names = {b[0]: i for i, b in enumerate(B)}
def P(n): return world(names[n])[0]
for side in ("L", "R"):
    chain = ["clav_P_"+side, "clav_"+side, "clav_C_"+side, "shoulder_"+side,
             "arm_twist_"+side, "elbow_"+side, ("miku_extra_01" if side=="R" else "miku_extra_01"), "hand_"+side]
    chain = [c for c in chain if c in names]
    print(side, "chain:", " -> ".join(chain))
    prev = None
    for c in chain:
        p = P(c)
        seg = "" if prev is None else " seg=%.3f" % math.dist(prev, p)
        print("   %-16s (%.3f, %.3f, %.3f)%s" % (c, p[0], p[1], p[2], seg))
        prev = p
    if "shoulder_"+side in names and "hand_"+side in names:
        print("   shoulder->hand straight = %.3f" % math.dist(P("shoulder_"+side), P("hand_"+side)))

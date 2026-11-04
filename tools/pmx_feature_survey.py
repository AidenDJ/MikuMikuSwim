# -*- coding: utf-8 -*-
"""Survey the MMD features a PMX model actually uses.

Reads the production-relevant parts of a PMX 2.0/2.1 file (weight types,
material sphere/toon/edge, bone flags, rigid bodies, joints, soft bodies) and
prints per-model counts, so compatibility work can target features the
installed models really use instead of guessing.

Usage: python -I -X utf8 tools/pmx_feature_survey.py <model.pmx> [...]
       python -I -X utf8 tools/pmx_feature_survey.py --summary <model.pmx> [...]
"""
import struct
import sys
from collections import Counter

SUMMARY = "--summary" in sys.argv
PATHS = [a for a in sys.argv[1:] if not a.startswith("--")]


class Reader(object):
    def __init__(self, data, enc):
        self.d = data
        self.o = 0
        self.enc = enc

    def raw(self, n):
        v = self.d[self.o:self.o + n]
        if len(v) != n:
            raise EOFError("short read at %d (+%d)" % (self.o, n))
        self.o += n
        return v

    def u8(self):
        return self.raw(1)[0]

    def u16(self):
        return struct.unpack("<H", self.raw(2))[0]

    def i32(self):
        return struct.unpack("<i", self.raw(4))[0]

    def f32(self):
        return struct.unpack("<f", self.raw(4))[0]

    def vec(self, n=3):
        return struct.unpack("<%df" % n, self.raw(4 * n))

    def idx(self, size):
        s = abs(size)
        if s == 1:
            return struct.unpack("<b", self.raw(1))[0]
        if s == 2:
            return struct.unpack("<h", self.raw(2))[0]
        return struct.unpack("<i", self.raw(4))[0]

    def vidx(self, size):
        s = abs(size)
        if s == 1:
            return self.raw(1)[0]
        if s == 2:
            return struct.unpack("<H", self.raw(2))[0]
        return struct.unpack("<I", self.raw(4))[0]

    def text(self):
        n = self.i32()
        b = self.raw(n)
        return b.decode("utf-16-le" if self.enc == 0 else "utf-8", "replace")


def survey(path):
    data = open(path, "rb").read()
    if data[:4] != b"PMX ":
        return None
    r = Reader(data, 1)
    r.raw(4)
    version = r.f32()
    gc = r.u8()
    g = [r.u8() for _ in range(gc)]
    enc, add_uv, vi, ti, mi, bi, moi, ri = g[:8]
    soft_idx = g[8] if gc > 8 else 1
    r.enc = enc
    name = r.text()
    r.text()
    r.text()
    r.text()

    vc = r.i32()
    weights = Counter()
    for _ in range(vc):
        r.raw(32)
        r.raw(add_uv * 16)
        wt = r.u8()
        weights[wt] += 1
        if wt in (0,):
            r.raw(abs(bi))
        elif wt in (1, 3):
            r.raw(abs(bi) * 2 + 4)
            if wt == 3:
                r.raw(36)
        elif wt in (2, 4):
            r.raw(abs(bi) * 4 + 16)
        else:
            raise ValueError("bad weight type %d" % wt)
        r.raw(4)

    faces = r.i32()
    if faces > 0:
        vsize = {1: 1, 2: 2, 4: 4}[abs(vi)]
        r.raw(faces * vsize)

    textures = [r.text() for _ in range(r.i32())]

    materials = []
    for _ in range(r.i32()):
        mname = r.text()
        r.text()
        r.raw(44)  # diffuse, specular, strength, ambient
        flags = r.u8()
        r.raw(16)  # edge colour
        edge = r.f32()
        tex = r.idx(ti)
        sphere = r.idx(ti)
        sphere_mode = r.u8()
        toon_flag = r.u8()
        toon = r.idx(ti) if toon_flag == 0 else r.u8()
        r.text()
        surfaces = r.i32()
        materials.append(dict(name=mname, flags=flags, edge=edge,
                              texture=tex, sphere=sphere, sphere_mode=sphere_mode,
                              toon_flag=toon_flag, toon=toon, surfaces=surfaces))

    bones = []
    for _ in range(r.i32()):
        b = dict(name=r.text())
        r.text()
        b["pos"] = r.vec(3)
        b["parent"] = r.idx(bi)
        b["layer"] = r.i32()
        f = r.u16()
        b["flags"] = f
        if f & 0x0001:
            r.idx(bi)
        else:
            r.raw(12)
        b["append"] = None
        if f & (0x0100 | 0x0200):
            b["append"] = (r.idx(bi), r.f32())
        if f & 0x0400:
            b["axis"] = r.vec(3)
        if f & 0x0800:
            b["local_x"] = r.vec(3)
            b["local_z"] = r.vec(3)
        if f & 0x2000:
            r.raw(4)
        b["ik_links"] = []
        if f & 0x0020:
            r.idx(bi)
            b["ik_loop"] = r.i32()
            b["ik_limit"] = r.f32()
            for _ in range(r.i32()):
                link = r.idx(bi)
                limited = r.u8()
                lim = None
                if limited:
                    lim = (r.vec(3), r.vec(3))
                b["ik_links"].append((link, lim))
        bones.append(b)

    morphs = Counter()
    for _ in range(r.i32()):
        r.text()
        r.text()
        r.u8()
        mt = r.u8()
        morphs[mt] += 1
        n = r.i32()
        for _ in range(n):
            if mt == 0 or mt == 9:
                r.raw(abs(moi) + 4)
            elif mt == 1:
                r.raw(abs(vi) + 12)
            elif mt == 2:
                r.raw(abs(bi) + 28)
            elif 3 <= mt <= 7:
                r.raw(abs(vi) + 16)
            elif mt == 8:
                r.raw(abs(mi) + 1 + 16 + 12 + 4 + 12 + 16 + 4 + 16 + 16 + 16)
            elif mt == 10:
                r.raw(abs(ri) + 1 + 24)
            else:
                raise ValueError("bad morph type %d" % mt)

    for _ in range(r.i32()):
        r.text()
        r.text()
        r.u8()
        for _ in range(r.i32()):
            kind = r.u8()
            r.raw(abs(bi if kind == 0 else moi))

    bodies = []
    for _ in range(r.i32()):
        body = dict(name=r.text())
        r.text()
        body["bone"] = r.idx(bi)
        body["group"] = r.u8()
        body["mask"] = r.u16()
        body["shape"] = r.u8()
        body["size"] = r.vec(3)
        body["pos"] = r.vec(3)
        body["rot"] = r.vec(3)
        body["mass"] = r.f32()
        body["mv_damp"] = r.f32()
        body["rot_damp"] = r.f32()
        body["bounce"] = r.f32()
        body["friction"] = r.f32()
        body["mode"] = r.u8()
        bodies.append(body)

    joints = []
    for _ in range(r.i32()):
        j = dict(name=r.text())
        r.text()
        j["type"] = r.u8()
        j["a"] = r.idx(ri)
        j["b"] = r.idx(ri)
        j["pos"] = r.vec(3)
        j["rot"] = r.vec(3)
        j["move_min"] = r.vec(3)
        j["move_max"] = r.vec(3)
        j["rot_min"] = r.vec(3)
        j["rot_max"] = r.vec(3)
        j["spring_move"] = r.vec(3)
        j["spring_rot"] = r.vec(3)
        joints.append(j)

    soft = 0
    if version >= 2.1:
        try:
            soft = r.i32()
        except EOFError:
            soft = -1

    return dict(path=path, name=name, version=version, vertices=vc,
                weights=weights, materials=materials, textures=textures,
                bones=bones, morphs=morphs, bodies=bodies, joints=joints,
                soft=soft)


def flag_names(f):
    out = []
    for bit, label in ((0x0002, "rot"), (0x0004, "trans"), (0x0020, "ik"),
                       (0x0080, "localappend"), (0x0100, "appendRot"),
                       (0x0200, "appendTrans"), (0x0400, "fixedAxis"),
                       (0x0800, "localAxis"), (0x1000, "afterPhysics"),
                       (0x2000, "externalParent")):
        if f & bit:
            out.append(label)
    return out


def report_joints(m):
    names = [b["name"] for b in m["bones"]]
    bodies = m["bodies"]
    print("JOINTS %s" % m["path"])
    for i, j in enumerate(m["joints"]):
        def bone_of(ri):
            if 0 <= ri < len(bodies):
                b = bodies[ri]
                bi = b["bone"]
                return "%s(mode%d)" % (names[bi] if 0 <= bi < len(names) else str(bi), b["mode"])
            return "?"
        lim = any(abs(x) > 1e-4 for x in j["rot_max"]) or any(abs(x) > 1e-4 for x in j["rot_min"])
        print("  %-3d %-28s -> %-28s rotmin=%s rotmax=%s%s"
              % (i, bone_of(j["a"]), bone_of(j["b"]),
                 tuple(round(x, 1) for x in j["rot_min"]),
                 tuple(round(x, 1) for x in j["rot_max"]),
                 "" if lim else "  [NO ROT LIMIT]"))


def report(m):
    print("MODEL %s" % m["path"])
    print("  name=%s version=%.1f vertices=%d bones=%d materials=%d morphs=%d bodies=%d joints=%d soft=%s"
          % (m["name"], m["version"], m["vertices"], len(m["bones"]),
             len(m["materials"]), sum(m["morphs"].values()), len(m["bodies"]),
             len(m["joints"]), m["soft"]))
    w = m["weights"]
    print("  weights BDEF1=%d BDEF2=%d BDEF4=%d SDEF=%d QDEF=%d other=%d"
          % (w[0], w[1], w[2], w[3], w[4], sum(v for k, v in w.items() if k > 4)))
    spheres = Counter((mat["sphere"] >= 0, mat["sphere_mode"]) for mat in m["materials"])
    print("  material sphere refs: %s"
          % ", ".join("ref=%s mode=%d x%d" % (a, b, c) for (a, b), c in sorted(spheres.items())))
    toon = Counter(mat["toon_flag"] for mat in m["materials"])
    print("  toon: shared=%d own=%d" % (toon[1], toon[0]))
    edge = sum(1 for mat in m["materials"] if mat["edge"] > 0)
    nocull = sum(1 for mat in m["materials"] if mat["flags"] & 1)
    translucent = sum(1 for mat in m["materials"] if mat["flags"] & 0x10)
    print("  materials edge>0=%d nocull=%d translucent=%d" % (edge, nocull, translucent))
    fc = Counter()
    sample = {}
    for b in m["bones"]:
        for n in flag_names(b["flags"]):
            fc[n] += 1
            sample.setdefault(n, []).append(b["name"])
    print("  bone flags: %s"
          % ", ".join("%s=%d" % (k, v) for k, v in fc.most_common()))
    for k in ("fixedAxis", "afterPhysics", "appendTrans", "localappend", "externalParent"):
        if sample.get(k):
            print("    %-14s %s" % (k + ":", ", ".join(sample[k][:8])))
    modes = Counter(b["mode"] for b in m["bodies"])
    shapes = Counter(b["shape"] for b in m["bodies"])
    print("  bodies mode: static=%d dynamic=%d align=%d   shapes: sphere=%d box=%d capsule=%d"
          % (modes[0], modes[1], modes[2], shapes[0], shapes[1], shapes[2]))
    groups = Counter(b["group"] for b in m["bodies"])
    print("  body groups: %s" % dict(groups))
    limited_move = sum(1 for j in m["joints"]
                       if any(abs(x) > 1e-4 for x in j["move_max"]) or any(abs(x) > 1e-4 for x in j["move_min"]))
    limited_rot = sum(1 for j in m["joints"]
                      if any(abs(x) > 1e-4 for x in j["rot_max"]) or any(abs(x) > 1e-4 for x in j["rot_min"]))
    print("  joints: move-limited=%d rot-limited=%d types=%s"
          % (limited_move, limited_rot, dict(Counter(j["type"] for j in m["joints"]))))
    names = [b["name"] for b in m["bones"]]
    after = [names.index(b["name"]) for b in m["bones"] if b["flags"] & 0x1000]
    if after:
        driven = {}
        for b in m["bodies"]:
            if b["mode"] != 0 and 0 <= b["bone"] < len(names):
                driven[b["bone"]] = b["mode"]
        print("  afterPhysics bones with a dynamic body: %d of %d"
              % (sum(1 for i in after if i in driven), len(after)))
    morph_types = {0: "group", 1: "vertex", 2: "bone", 3: "uv", 8: "material",
                   9: "flip", 10: "impulse"}
    print("  morphs: %s"
          % ", ".join("%s=%d" % (morph_types.get(k, str(k)), v) for k, v in sorted(m["morphs"].items())))


models = []
for p in PATHS:
    m = survey(p)
    if m:
        models.append(m)

if SUMMARY:
    total_bones = sum(len(m["bones"]) for m in models)
    w = Counter()
    for m in models:
        w.update(m["weights"])
    print("SUMMARY models=%d bones=%d vertices=%d" % (len(models), total_bones, sum(m["vertices"] for m in models)))
    print("  weight share: BDEF1=%.1f%% BDEF2=%.1f%% BDEF4=%.1f%% SDEF=%.1f%% QDEF=%.1f%%"
          % tuple(100.0 * w[k] / max(1, sum(w.values())) for k in range(5)))
    print("  models using SDEF=%d QDEF=%d" % (sum(1 for m in models if m["weights"][3]),
                                              sum(1 for m in models if m["weights"][4])))
    for label, test in (("fixedAxis", 0x0400), ("afterPhysics", 0x1000),
                        ("appendRot", 0x0100), ("appendTrans", 0x0200),
                        ("localappend", 0x0080), ("localAxis", 0x0800),
                        ("externalParent", 0x2000)):
        n = sum(1 for m in models if any(b["flags"] & test for b in m["bones"]))
        b = sum(sum(1 for x in m["bones"] if x["flags"] & test) for m in models)
        print("  %-14s models=%d bones=%d" % (label, n, b))
    modes = Counter()
    shapes = Counter()
    for m in models:
        modes.update(x["mode"] for x in m["bodies"])
        shapes.update(x["shape"] for x in m["bodies"])
    print("  bodies static=%d dynamic=%d align=%d sphere=%d box=%d capsule=%d"
          % (modes[0], modes[1], modes[2], shapes[0], shapes[1], shapes[2]))
    jl_move = sum(sum(1 for j in m["joints"]
                      if any(abs(x) > 1e-4 for x in j["move_max"]) or any(abs(x) > 1e-4 for x in j["move_min"]))
                  for m in models)
    jl_rot = sum(sum(1 for j in m["joints"]
                     if any(abs(x) > 1e-4 for x in j["rot_max"]) or any(abs(x) > 1e-4 for x in j["rot_min"]))
                 for m in models)
    joints = sum(len(m["joints"]) for m in models)
    print("  joints=%d move-limited=%d rot-limited=%d" % (joints, jl_move, jl_rot))
    print("  models with soft bodies=%d" % sum(1 for m in models if m["soft"] > 0))
    print("  PMX versions: %s" % dict(Counter(round(m["version"], 1) for m in models)))
else:
    for m in models:
        report(m)

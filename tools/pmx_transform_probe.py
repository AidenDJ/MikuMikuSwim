# -*- coding: utf-8 -*-
"""Derive the PMX -> game-space transform from the known Miku PMX/MKU1 pair.

Reads bone rest positions from the source PMX and from the converted miku_model.bin,
matches them through the same Japanese->game name table the Blender converter uses,
and fits x' = s * R * x + t for every signed axis permutation. Prints the best fit.

Run from the repo root:
  python tools/pmx_transform_probe.py
"""
import struct
import sys

PMX = 'assets/model/YYB Hatsune Miku_Default/YYB Miku.pmx'
MKU = 'dist/MikuPlayerReplacer/BepInEx/plugins/PlayerModelReplacer/miku_model.bin'


# ---------------------------------------------------------------- PMX reader
class Reader(object):
    def __init__(self, data):
        self.d = data
        self.o = 0
        self.enc = 'utf-16-le'

    def u8(self):
        v = self.d[self.o]
        self.o += 1
        return v

    def i8(self):
        v = struct.unpack_from('<b', self.d, self.o)[0]
        self.o += 1
        return v

    def u16(self):
        v = struct.unpack_from('<H', self.d, self.o)[0]
        self.o += 2
        return v

    def i16(self):
        v = struct.unpack_from('<h', self.d, self.o)[0]
        self.o += 2
        return v

    def i32(self):
        v = struct.unpack_from('<i', self.d, self.o)[0]
        self.o += 4
        return v

    def u32(self):
        v = struct.unpack_from('<I', self.d, self.o)[0]
        self.o += 4
        return v

    def f32(self):
        v = struct.unpack_from('<f', self.d, self.o)[0]
        self.o += 4
        return v

    def vec(self, n):
        return struct.unpack_from('<%df' % n, self.d, self.o)
        # note: caller advances

    def vec3(self):
        v = struct.unpack_from('<3f', self.d, self.o)
        self.o += 12
        return v

    def text(self):
        n = self.i32()
        s = self.d[self.o:self.o + n]
        self.o += n
        return s.decode(self.enc, 'replace')

    def idx(self, size):
        if size == 1:
            return self.i8()
        if size == 2:
            return self.i16()
        return self.i32()


def read_pmx(path):
    d = open(path, 'rb').read()
    r = Reader(d)
    magic = d[:4]
    r.o = 4
    version = r.f32()
    globals_size = r.u8()
    g = [r.u8() for _ in range(globals_size)]
    r.enc = 'utf-16-le' if g[0] == 0 else 'utf-8'
    add_uv = g[1]
    vi, ti, mi, bi, mo, rb = g[2], g[3], g[4], g[5], g[6], g[7]
    name = r.text(); r.text(); r.text(); r.text()

    # vertices
    nv = r.i32()
    for _ in range(nv):
        r.o += 12 + 12 + 8
        r.o += 16 * add_uv
        wt = r.u8()
        if wt == 0:
            r.o += bi
        elif wt == 1:
            r.o += 2 * bi + 4
        elif wt == 2:
            r.o += 4 * bi + 16
        elif wt == 3:
            r.o += 2 * bi + 4 + 36
        elif wt == 4:
            r.o += 4 * bi + 16
        r.o += 4  # edge scale

    # faces
    nf = r.i32()
    r.o += nf * vi
    # textures
    nt = r.i32()
    for _ in range(nt):
        r.text()
    # materials
    nm = r.i32()
    for _ in range(nm):
        r.text(); r.text()
        r.o += 16 + 12 + 4 + 12
        flags = r.u8()
        r.o += 16 + 4
        r.o += mi  # texture
        r.o += mi  # sphere
        r.o += 1   # sphere mode
        toon_ref = r.u8()
        if toon_ref == 0:
            r.o += ti
        else:
            r.o += 1
        r.text()
        r.o += 4   # surface count

    # bones
    nb = r.i32()
    bones = {}
    for _ in range(nb):
        bn = r.text()
        r.text()  # english name
        px, py, pz = r.vec3()
        parent = r.idx(bi)
        r.o += 4  # layer
        flags = r.u16()
        if flags & 0x0001:
            r.o += bi
        else:
            r.o += 12
        if flags & (0x0100 | 0x0200):  # append rotation/translation
            r.o += bi + 4
        if flags & 0x0400:            # fixed axis
            r.o += 12
        if flags & 0x0800:            # local coordinate
            r.o += 24
        if flags & 0x2000:            # external parent
            r.o += 4
        if flags & 0x0020:            # IK
            r.o += bi + 4 + 4
            links = r.i32()
            for _ in range(links):
                r.o += bi
                has_limit = r.u8()
                if has_limit:
                    r.o += 24
        bones[bn] = (px, py, pz, parent)
    return version, name, bones, nb, nv


# ---------------------------------------------------------------- MKU1 reader
def qrot(q, v):
    x, y, z, w = q
    vx, vy, vz = v
    tx = 2 * (y * vz - z * vy)
    ty = 2 * (z * vx - x * vz)
    tz = 2 * (x * vy - y * vx)
    return (vx + w * tx + (y * tz - z * ty),
            vy + w * ty + (z * tx - x * tz),
            vz + w * tz + (x * ty - y * tx))


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz)


def read_mku(path):
    """Returns world-space bone positions: the file stores local TRS."""
    d = open(path, 'rb').read()
    assert d[:4] == b'MKU1'
    o = 4
    o += 4  # version
    nb = struct.unpack_from('<i', d, o)[0]; o += 4
    raw = []
    for _ in range(nb):
        n = struct.unpack_from('<i', d, o)[0]; o += 4
        name = d[o:o + n].decode('utf-8', 'replace'); o += n
        parent = struct.unpack_from('<i', d, o)[0]; o += 4
        x, y, z = struct.unpack_from('<3f', d, o); o += 12
        q = struct.unpack_from('<4f', d, o); o += 16
        raw.append((name, parent, (x, y, z), q))

    world = {}

    def solve(i):
        if i in world:
            return world[i]
        name, parent, pos, q = raw[i]
        if parent < 0:
            res = (pos, q)
        else:
            pp, pq = solve(parent)
            res = (tuple(pp[k] + qrot(pq, pos)[k] for k in range(3)), qmul(pq, q))
        world[i] = res
        return res

    out = {}
    for i, (name, parent, pos, q) in enumerate(raw):
        out[name] = solve(i)[0]
    return out


KEEP = {
    '全ての親': 'miku_root',
    '操作中心': 'miku_center',
    'センター': 'miku_center_ctrl',
    'グルーブ': 'miku_groove',
    '腰': 'hips',
    '下半身': 'lower_body',
    '上半身': 'spine_1',
    '上半身2': 'chest',
    '首': 'neck',
    '頭': 'head_rig',
}
FINGER = {
    '親指０': 'thumb_base', '親指１': 'thumb_mid', '親指２': 'thumb_tip',
    '小指０': 'pinky_base', '小指１': 'pinky_mid', '小指２': 'pinky_tip',
    '薬指０': 'ring_base', '薬指１': 'ring_mid', '薬指２': 'ring_tip',
    '中指１': 'midl_base', '中指２': 'midl_mid', '中指３': 'midl_tip',
    '人指１': 'point_base', '人指２': 'point_mid', '人指３': 'point_tip',
}
for side in ('L', 'R'):
    g = side
    KEEP['肩P.' + side] = 'clav_P_' + g
    KEEP['肩.' + side] = 'clav_' + g
    KEEP['肩C.' + side] = 'clav_C_' + g
    KEEP['腕.' + side] = 'shoulder_' + g
    KEEP['腕捩.' + side] = 'arm_twist_' + g
    KEEP['ひじ.' + side] = 'elbow_' + g
    KEEP['手首.' + side] = 'hand_' + g
    KEEP['足.' + side] = 'thigh_' + g
    KEEP['ひざ.' + side] = 'calf_' + g
    KEEP['足首.' + side] = 'ankle_' + g
    KEEP['つま先.' + side] = 'toe_L_rig' if side == 'L' else 'toe_R'
    for jp, en in FINGER.items():
        KEEP[jp + '.' + side] = 'hand_' + g + '_' + en + (
            '_rig' if (side == 'R' and en.endswith('_tip')) else '')


def canon(n):
    """Normalise both MMD naming styles to 'bone.L' / 'bone.R'."""
    n = n.replace('．', '.').strip()
    if n.endswith('.L') or n.endswith('.R'):
        return n
    if n.startswith('左'):
        return n[1:] + '.L'
    if n.startswith('右'):
        return n[1:] + '.R'
    return n


ARM_PREFIX = ('肩', '腕', 'ひじ', '手首', 'ひじ補助', '親指', '人指', '中指', '薬指', '小指')


def is_arm(n):
    return canon(n).startswith(ARM_PREFIX)


def main():
    version, name, bones, nb, nv = read_pmx(PMX)
    mku = read_mku(MKU)
    print('PMX', version, name, 'bones=%d verts=%d' % (nb, nv))
    print('MKU bones=%d' % len(mku))

    by_canon = {}
    for jp in bones:
        by_canon.setdefault(canon(jp), jp)

    pairs = []
    missing = []
    for jp, en in KEEP.items():
        src = by_canon.get(jp)
        if src is not None and en in mku:
            pairs.append((jp, en, bones[src][:3], mku[en]))
        elif src is not None:
            missing.append(jp + '->' + en)

    print('matched %d bones, missing in mku: %s' % (len(pairs), missing))
    if not pairs:
        return

    # The Blender converter bakes an A-pose correction into the arm bones, so those
    # do not participate in a rigid fit. Legs/torso/head do.
    core = [p for p in pairs if not is_arm(p[0])]
    if core:
        print('--- core-only fit (arms excluded), %d bones' % len(core))
        fit(core)
    print('--- all-bone fit, %d bones' % len(pairs))
    fit(pairs)


def fit(pairs):
    if not pairs:
        return

    # centre both clouds and fit x' = s * R * x, R a signed permutation.
    def centre(pts):
        n = float(len(pts))
        return tuple(sum(p[i] for p in pts) / n for i in range(3))

    src = [p[2] for p in pairs]
    dst = [p[3] for p in pairs]
    cs = centre(src)
    cd = centre(dst)
    sc = [tuple(p[i] - cs[i] for i in range(3)) for p in src]
    dc = [tuple(p[i] - cd[i] for i in range(3)) for p in dst]

    import itertools
    best = None
    for perm in itertools.permutations(range(3)):
        for signs in itertools.product((1, -1), repeat=3):
            num = 0.0
            den = 0.0
            for a, b in zip(sc, dc):
                ax = (a[perm[0]] * signs[0], a[perm[1]] * signs[1], a[perm[2]] * signs[2])
                num += sum(ax[i] * b[i] for i in range(3))
                den += sum(v * v for v in ax)
            s = num / den if den else 0.0
            err = 0.0
            worst = 0.0
            worst_name = ''
            for (jp, en, pa, pb), a, b in zip(pairs, sc, dc):
                ax = (a[perm[0]] * signs[0], a[perm[1]] * signs[1], a[perm[2]] * signs[2])
                e = sum((ax[i] * s - b[i]) ** 2 for i in range(3)) ** 0.5
                err += e * e
                if e > worst:
                    worst = e
                    worst_name = jp
            rms = (err / len(pairs)) ** 0.5
            if best is None or rms < best[0]:
                best = (rms, perm, signs, s, worst, worst_name)

    rms, perm, signs, s, worst, worst_name = best
    print('best: axes=%s signs=%s scale=%.6f rms=%.5f worst=%.4f (%s)'
          % (perm, signs, s, rms, worst, worst_name))
    print('mapping: x\'=s*%+d*x%d  y\'=s*%+d*x%d  z\'=s*%+d*x%d'
          % (signs[0], perm[0], signs[1], perm[1], signs[2], perm[2]))
    t = tuple(cd[i] - s * signs[i] * cs[perm[i]] for i in range(3))
    print('translation: (%.5f, %.5f, %.5f)' % t)
    print('check: mku hips-centered = 0.08 * (-x, z, -y)?')

    res = []
    for (jp, en, pa, pb), a in zip(pairs, sc):
        ax = (a[perm[0]] * signs[0], a[perm[1]] * signs[1], a[perm[2]] * signs[2])
        pre = tuple(s * ax[i] + cd[i] for i in range(3))
        e = sum((pre[i] - pb[i]) ** 2 for i in range(3)) ** 0.5
        res.append((e, jp, en, pre, pb))
    res.sort(reverse=True)
    print('worst 8:')
    for e, jp, en, pre, pb in res[:8]:
        print('  %-10s -> %-16s err=%.4f  fit=%s  mku=%s'
              % (jp, en, e, tuple(round(v, 3) for v in pre),
                 tuple(round(v, 3) for v in pb)))

    # sanity: height and hip height
    ys = [p[2][1] for p in pairs]
    print('pmx y range %.3f..%.3f' % (min(ys), max(ys)))


if __name__ == '__main__':
    main()

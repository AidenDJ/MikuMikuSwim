# -*- coding: utf-8 -*-
"""Count PMX bone flag bits so a reader can be checked against the format.

The reader in PmxModel.cs consumes the payload of 0x0080 (local append),
0x0100/0x0200 (inherit rotation/translation), 0x0400 (fixed axis), 0x0800
(local axis) and 0x2000 (external parent). A model that sets a flag whose
payload the reader does not skip desynchronises the whole bone list, so this
prints the exact flag mix per file.

Usage: python -I -X utf8 tools/pmx_bone_flag_scan.py <model.pmx> [...]
"""
import struct
import sys


def scan(path):
    d = open(path, "rb").read()
    o = 0

    def u8():
        nonlocal o
        v = d[o]
        o += 1
        return v

    def i32():
        nonlocal o
        v = struct.unpack_from("<i", d, o)[0]
        o += 4
        return v

    def f32():
        nonlocal o
        v = struct.unpack_from("<f", d, o)[0]
        o += 4
        return v

    def raw(n):
        nonlocal o
        v = d[o:o + n]
        o += n
        return v

    def text(enc):
        n = i32()
        b = raw(n)
        return b.decode("utf-16-le" if enc == 0 else "utf-8", "replace")

    def idx(s):
        nonlocal o
        s = abs(s)
        if s == 1:
            v = struct.unpack_from("<b", d, o)[0]
            o += 1
        elif s == 2:
            v = struct.unpack_from("<h", d, o)[0]
            o += 2
        else:
            v = struct.unpack_from("<i", d, o)[0]
            o += 4
        return v

    if raw(4) != b"PMX ":
        raise RuntimeError("not a PMX file")
    f32()
    gc = u8()
    g = [u8() for _ in range(gc)]
    enc, auv, vi, ti, mi, bi, moi, ri = g[:8]
    if gc > 8:
        raw(gc - 8)
    for _ in range(4):
        text(enc)
    for _ in range(i32()):
        raw(32)
        raw(auv * 16)
        wt = u8()
        if wt == 0:
            raw(abs(bi))
        elif wt == 1:
            raw(2 * abs(bi) + 4)
        elif wt == 2:
            raw(4 * abs(bi) + 16)
        elif wt == 3:
            raw(2 * abs(bi) + 4 + 36)
        elif wt == 4:
            raw(4 * abs(bi) + 16)
        else:
            raise RuntimeError("bad weight type %d" % wt)
        raw(4)
    raw(i32() * abs(vi))
    for _ in range(i32()):
        text(enc)
    for _ in range(i32()):
        text(enc)
        text(enc)
        raw(44 + 1 + 20)
        raw(abs(ti) * 2 + 1)
        shared = u8()
        raw(abs(ti) if shared == 0 else 1)
        text(enc)
        raw(4)

    counts = {}
    nb = i32()
    for _ in range(nb):
        text(enc)
        text(enc)
        raw(12)
        idx(bi)
        raw(4)
        flags = struct.unpack_from("<H", d, o)[0]
        o += 2
        counts[flags] = counts.get(flags, 0) + 1
        if flags & 0x0001:
            idx(bi)
        else:
            raw(12)
        if flags & (0x0100 | 0x0200):
            # Inherit parent + ratio. Flag 0x0080 (PMX 2.0 "local append") is
            # set by some editors with no payload behind it; MMD reads nothing
            # for it, and neither does PmxModel.cs, so neither do we.
            raw(abs(bi) + 4)
        if flags & 0x0400:
            raw(12)
        if flags & 0x0800:
            raw(24)
        if flags & 0x2000:
            raw(4)
        if flags & 0x0020:
            idx(bi)
            raw(8)
            links = i32()
            for _k in range(links):
                idx(bi)
                if u8():
                    raw(24)
    names = {
        0x0001: "tailIndex", 0x0020: "IK", 0x0080: "localAppend",
        0x0100: "inheritRot", 0x0200: "inheritMove", 0x0400: "fixedAxis",
        0x0800: "localAxis", 0x2000: "externalParent",
    }
    present = []
    for bit, label in sorted(names.items()):
        n = sum(c for f, c in counts.items() if f & bit)
        if n:
            present.append("%s=%d" % (label, n))
    local_only = sum(c for f, c in counts.items()
                     if (f & 0x0080) and not (f & (0x0100 | 0x0200)))
    # IK payload comes after the inherit/fixed/local-axis payloads. A bone with
    # both IK and an inherit flag proves the order: the parse only stays in
    # sync if it is right.
    ik_inherit = sum(c for f, c in counts.items()
                     if (f & 0x0020) and (f & (0x0100 | 0x0200)))
    return nb, present, local_only, ik_inherit


for path in sys.argv[1:]:
    try:
        nb, present, local_only, ik_inherit = scan(path)
        print("%-70s bones=%-4d %s%s%s" % (path.split("\\")[-1][:70], nb,
                                           " ".join(present),
                                           "  LOCAL_APPEND_ONLY=%d" % local_only if local_only else "",
                                           "  IK+INHERIT=%d" % ik_inherit if ik_inherit else ""))
    except Exception as error:
        print("%-70s FAILED %s / %s" % (path.split("\\")[-1][:70],
                                        type(error).__name__, error))

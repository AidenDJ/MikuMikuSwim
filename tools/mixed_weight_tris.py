"""Find triangles whose vertices follow different bone chains.

A triangle whose corners are skinned to unrelated bones (e.g. the upper body
and a skirt root ring) is stretched into a long sliver as soon as the two
chains move apart, which is what a protruding "corner" looks like in game.
"""
import math
import sys

sys.path.insert(0, "tools")
from inspect_pmx_geometry import parse


def chain_of(name):
    if name.startswith("スカート_0"):
        return "skirt0"
    if name.startswith("スカート_1"):
        return "skirt1"
    if name.startswith("スカート_2"):
        return "skirt2"
    if name.startswith("スカート_3"):
        return "skirt3"
    if name.startswith("髪") or "髪_" in name:
        return "hair"
    for key in ("腕", "ひじ", "手", "肩", "袖"):
        if key in name:
            return "arm"
    for key in ("足首", "ひざ", "足", "つま先"):
        if key in name:
            return "leg"
    for key in ("上半身", "下半身", "首", "頭", "腰", "胸", "肩"):
        if key in name:
            return "body"
    return "other"


def main():
    path = sys.argv[1]
    model = parse(path)
    verts = model["vertices"]
    bones = model["bones"]
    indices = model["indices"]
    out = []

    def dom(v):
        best = (-1, 0.0)
        for b, w in zip(verts[v][3], verts[v][4]):
            if b >= 0 and w > best[1]:
                best = (b, w)
        return best[0]

    cursor = 0
    for mat in model["materials"]:
        start = cursor
        end = cursor + mat["surface_count"]
        cursor = end
        for i in range(start, end - 2, 3):
            tri = (indices[i], indices[i + 1], indices[i + 2])
            classes = []
            for v in tri:
                b = dom(v)
                classes.append(chain_of(bones[b]["name"]) if 0 <= b < len(bones) else "?")
            if len(set(classes)) <= 1:
                continue
            edges = []
            for a, b in ((0, 1), (1, 2), (2, 0)):
                va, vb = tri[a], tri[b]
                edges.append((math.dist(verts[va][0], verts[vb][0]), a, b))
            longest = max(edges)
            cx = sum(verts[v][0][0] for v in tri) / 3.0
            cy = sum(verts[v][0][1] for v in tri) / 3.0
            cz = sum(verts[v][0][2] for v in tri) / 3.0
            out.append({
                "mat": mat["index"], "name": mat["name"], "tri": tri,
                "classes": classes, "edge": longest[0],
                "edge_pair": longest[1:], "centroid": (cx, cy, cz),
            })

    out.sort(key=lambda r: -r["edge"])
    with open(sys.argv[2] if len(sys.argv) > 2 else "build/compatibility-test/hcmiku-mixed-tris.txt",
              "w", encoding="utf-8") as fh:
        fh.write("mixed-chain triangles: %d\n" % len(out))
        for r in out[:400]:
            fh.write("MAT %d %r edge=%.3f centroid=(%.3f,%.3f,%.3f) classes=%s\n" % (
                r["mat"], r["name"], r["edge"], *r["centroid"], ",".join(r["classes"])))
            for k, v in enumerate(r["tri"]):
                b = dom(v)
                fh.write("   v%d pos=(%.3f,%.3f,%.3f) dom=%s(%d)\n" % (
                    v, *verts[v][0], bones[b]["name"] if 0 <= b < len(bones) else "?", b))
    print("mixed tris:", len(out))


if __name__ == "__main__":
    main()

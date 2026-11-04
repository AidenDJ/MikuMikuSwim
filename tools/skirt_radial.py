"""Per-height radial profile of the skirt material, to find pointed corners."""
import math
import sys

sys.path.insert(0, "tools")
from inspect_pmx_geometry import parse


def main():
    model = parse(sys.argv[1])
    verts = model["vertices"]
    idx = model["indices"]
    cursor = 0
    lines = []
    for mat in model["materials"]:
        start, end = cursor, cursor + mat["surface_count"]
        cursor = end
        name = mat["name"].lower()
        if name not in ("skirt", "inner clothes", "misc", "upper clothes"):
            continue
        used = sorted(set(idx[start:end]))
        bands = {}
        for v in used:
            x, y, z = verts[v][0]
            r = math.hypot(x, z)
            key = round(y * 4) / 4.0
            bands.setdefault(key, []).append((r, v, x, y, z))
        lines.append("\nMAT %d %r verts=%d" % (mat["index"], mat["name"], len(used)))
        for key in sorted(bands):
            rows = sorted(bands[key], reverse=True)
            radii = sorted(r for r, *_ in rows)
            median = radii[len(radii) // 2]
            far = [row for row in rows if row[0] > 1.35 * max(median, 1e-6)][:4]
            lines.append("  y=%6.2f n=%3d r[%.2f..%.2f] med=%.2f%s" % (
                key, len(rows), radii[0], radii[-1], median,
                "" if not far else "  FAR " + ", ".join(
                    "v%d r=%.2f (%+.2f,%+.2f)" % (v, r, x, z) for r, v, x, y, z in far)))
    with open(sys.argv[2], "w", encoding="utf-8") as fh:
        fh.write("\n".join(lines))
    print("wrote", sys.argv[2])


if __name__ == "__main__":
    main()

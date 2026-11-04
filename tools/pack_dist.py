"""Repack dist/MikuPlayerReplacer into dist/MikuPlayerReplacer.zip."""
import os
import sys
import zipfile

root = sys.argv[1] if len(sys.argv) > 1 else os.path.join("dist", "MikuPlayerReplacer")
out = os.path.splitext(root)[0] + ".zip"

entries = []
for dirpath, dirnames, filenames in os.walk(root):
    # Internal technical notes are kept in the project only, not in the release.
    dirnames[:] = [d for d in dirnames if d.lower() != "docs"]
    for name in filenames:
        full = os.path.join(dirpath, name)
        rel = os.path.relpath(full, root).replace(os.sep, "/")
        entries.append((full, rel))

with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for full, rel in sorted(entries):
        z.write(full, rel)

print(out, os.path.getsize(out))
for _, rel in sorted(entries):
    print(" ", rel)

# -*- coding: utf-8 -*-
"""Print an ASCII view of a texture's alpha channel to inspect orientation."""
import sys
from PIL import Image

path = sys.argv[1]
img = Image.open(path).convert("RGBA")
a = img.split()[3]
w, h = a.size
cols, rows = 64, 32
chars = " .:-=+*#%@"


def show(im, label):
    print(label)
    for r in range(rows):
        line = []
        for c in range(cols):
            x = int(c * im.width / cols)
            y = int(r * im.height / rows)
            v = im.getpixel((x, y))
            line.append(chars[min(len(chars) - 1, v * len(chars) // 256)])
        print("".join(line))
    print()


print(path, img.size, "alpha min/max", a.getextrema())
show(a, "alpha as-is:")
show(a.transpose(Image.FLIP_LEFT_RIGHT), "alpha mirrored horizontally:")

rgb = img.convert("RGB")
print("rgb sample at glyph center:", rgb.getpixel((img.width // 2, img.height // 2)))
alpha_px = sum(1 for p in a.getdata() if p > 128)
print("pixels alpha>128:", alpha_px, "/", w * h)

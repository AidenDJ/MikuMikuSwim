"""Extract shift-JIS / UTF-16LE / ASCII strings from a PE file and filter them.

Usage: python -I tools/pe_strings.py <binary> [keyword ...]
Prints one string per line, prefixed with its encoding and file offset.
"""
import sys
import re

path = sys.argv[1]
keywords = [k.lower() for k in sys.argv[2:]]
data = open(path, "rb").read()

runs = []

# ASCII / plausible shift-JIS runs (printable ASCII + double-byte SJIS lead bytes).
i = 0
n = len(data)
buf = bytearray()
start = 0
while i < n:
    b = data[i]
    if 0x20 <= b <= 0x7E or b in (0x09,):
        if not buf:
            start = i
        buf.append(b)
        i += 1
    elif 0x81 <= b <= 0x9F or 0xE0 <= b <= 0xFC:
        if i + 1 < n and 0x40 <= data[i + 1] <= 0xFC:
            if not buf:
                start = i
            buf.append(b)
            buf.append(data[i + 1])
            i += 2
        else:
            buf.append(b)
            i += 1
    else:
        if len(buf) >= 4:
            runs.append((start, "sjis", bytes(buf)))
        buf = bytearray()
        i += 1
if len(buf) >= 4:
    runs.append((start, "sjis", bytes(buf)))

# UTF-16LE runs.
for m in re.finditer(rb"(?:[\x20-\x7e\x00-\xff][\x00-\x02]){4,}", data):
    raw = m.group(0)
    if raw.count(b"\x00") < len(raw) // 4:
        continue
    runs.append((m.start(), "utf16", raw))

seen = set()
out = []
for off, enc, raw in runs:
    try:
        text = raw.decode("cp932", "replace") if enc == "sjis" else raw.decode("utf-16le", "replace")
    except Exception:
        continue
    text = text.strip("\x00\r\n\t ")
    if len(text) < 4:
        continue
    key = (enc, text)
    if key in seen:
        continue
    seen.add(key)
    if keywords and not any(k in text.lower() for k in keywords):
        continue
    out.append((off, enc, text))

for off, enc, text in sorted(out):
    sys.stdout.write("%08x %s %s\n" % (off, enc, text))
sys.stdout.flush()

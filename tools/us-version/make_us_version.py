#!/usr/bin/env python3
"""make_us_version.py - makes us_version.bin, what WorldExplorer needs to work with the US engine file (SLUS_200.35).

    python make_us_version.py SLES_506.72 SLUS_200.35 us-map.json [OUT]

SLES_506.72 and SLUS_200.35 are the two stock files; us-map.json is the EU to US address map (Knowledge_Base/us-version-map).
OUT is WorldExplorer/JetBlackEngineLib/Data/Executable/Us/us_version.bin by default. The one in the repository was made from the map of
23 December 2026 (md5 cebdbfb609b3189657c90a09a27f56d0). WorldExplorer checks what it makes with it against the stock EU file's MD5.

What is in it, compressed with deflate, every number 32 bits, little-endian:
  "WEUS", version (1), EU length, US length, EU gp, US gp, where the EU game's memory ends
  the number of stretches, then for each: EU start, EU end, US start (addresses; sorted; an EU address inside one is at
      US start + the same distance)
  the number of functions the stretches don't place right, then for each: EU address, US address (0: only the EU game has it)
  the number of places where the US game has another number or instruction, then their EU addresses, each as the distance
      in words from the one before
  for every word of the EU file: the EU word minus the word at its US place (0 for what has no US place), so that the stock EU
      file is made exactly from the stock US one
"""
import hashlib, json, os, struct, sys, zlib

BASE = 0xFF000
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "WorldExplorer", "JetBlackEngineLib", "Data", "Executable", "Us", "us_version.bin")


def main(argv):
    if len(argv) not in (3, 4): print(__doc__); return 2
    eu, us = (open(p, "rb").read() for p in argv[:2])
    j = json.load(open(argv[2], encoding="utf-8"))
    for name, data in (("eu", eu), ("us", us)):
        if hashlib.md5(data).hexdigest() != j["meta"][name]["md5"]:
            print(f"{argv[0] if name == 'eu' else argv[1]} isn't the stock {j['meta'][name]['name']}"); return 1
    seg = sorted((int(a, 16), int(b, 16), int(c, 16)) for a, b, c, *_ in j["segments"])
    for (a, b, c), (d, *_) in zip(seg, seg[1:] + [(1 << 32,)]):
        assert a < b <= d and (a | b | c) & 3 == 0, hex(a)

    # stretches that follow on from each other in both games are one
    joined = []
    for a, b, c in seg:
        if joined and joined[-1][1] == a and joined[-1][2] + a - joined[-1][0] == c: joined[-1][1] = b
        else: joined.append([a, b, c])
    seg = joined

    def place(va):
        for a, b, c in seg:
            if a <= va < b: return c + va - a
        return 0

    funcs = sorted((int(a, 16), int(b, 16) if b else 0) for a, b in j["functions"])
    odd = [(a, b) for a, b in funcs if place(a) != b]
    differs = sorted(int(a, 16) for a in j["instruction_differs"])

    # the EU file from the US one: the words at their US places, and what has to be added to each
    n = len(eu) // 4
    assert len(eu) % 4 == 0
    copy = bytearray(len(eu))
    for a, b, c in seg:
        a, b, c = a - BASE, min(b - BASE, len(eu)), c - BASE
        if a >= len(eu): continue
        assert c + b - a <= len(us), hex(a)
        copy[a:b] = us[c:c + b - a]
    delta = [(x - y) & 0xFFFFFFFF for x, y in zip(struct.unpack(f"<{n}I", eu), struct.unpack(f"<{n}I", bytes(copy)))]

    gp = [int(j["meta"][k]["gp"], 16) for k in ("eu", "us")]
    out = bytearray(b"WEUS")
    out += struct.pack("<6I", 1, len(eu), len(us), *gp, 0x0064E8C4)
    out += struct.pack("<I", len(seg)) + b"".join(struct.pack("<3I", *s) for s in seg)
    out += struct.pack("<I", len(odd)) + b"".join(struct.pack("<2I", *f) for f in odd)
    out += struct.pack("<I", len(differs))
    last = 0
    for a in differs: out += struct.pack("<I", (a - last) // 4); last = a
    out += struct.pack(f"<{n}I", *delta)
    z = zlib.compressobj(9, zlib.DEFLATED, -15, 9)
    packed = z.compress(bytes(out)) + z.flush()
    path = argv[3] if len(argv) == 4 else OUT
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    open(path, "wb").write(packed)
    print(f"{len(seg)} stretches, {len(odd)} odd functions ({sum(1 for f in odd if not f[1])} only in the EU file), {len(differs)} other numbers, "
          f"{sum(1 for d in delta if d)} words to change; {len(packed):,} bytes, md5 {hashlib.md5(packed).hexdigest()}")
    print("written to", os.path.normpath(path))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

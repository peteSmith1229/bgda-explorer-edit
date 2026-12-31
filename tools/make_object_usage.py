"""Make BgdaObjectUsage.cs: how the game's own levels use each object class.

    python tools/make_object_usage.py "<game>/BG/DATA" [--out FILE]

<game>/BG/DATA is the Dark Alliance disc's data folder (the extracted ISO), with the level GOBs. Use the stock
PAL disc: the file describes the game as it ships, and JetBlackEngineLib.Tests checks some of its numbers
(BgdaObjectGroupsTests). The script reads every objects.ob in every archive of every GOB the game loads as a
level, counts each class's objects, the levels that have them and their properties, and writes
WorldExplorer/JetBlackEngineLib/Data/World/BgdaObjectUsage.cs (or FILE). WorldExplorer's Add Object window
shows it under each class ("The game's levels have 114, in 18 levels (...). Their properties: ...").

Which GOBs are levels, and which classes there are (and in what order), come from BgdaObjectClasses.cs: a GOB
is a level if its name contains a name in LevelTable, as the game decides. OLD, SAVE, SHELLS1 and TEST aren't.
After the game's own classes come those WorldExplorer's patches add (ADDED).

Needs Python 3.8 or later and nothing else.
"""
import argparse
import collections
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
WORLD = os.path.join(HERE, '..', 'WorldExplorer', 'JetBlackEngineLib', 'Data', 'World')

# classes the game's levels name but its object factory lacks, until one of WorldExplorer's patches adds them (BgdaAddedClasses.cs)
ADDED = ['spittingFish']


def zstring(data, offset):
    end = data.index(b'\0', offset)
    return data[offset:end].decode('latin-1')


def gob_archives(data):
    """(name, offset, length) of each archive in a GOB: 0x28-byte entries (name, offset, length) to an empty name.
    As GobFile.ParseGobFile: a name that comes twice keeps its last entry."""
    archives, index = {}, 0
    while data[index] != 0:
        offset, length = struct.unpack_from('<ii', data, index + 0x20)
        archives[zstring(data, index)] = (offset, length)
        index += 0x28
    return archives


def lmp_entries(data, start):
    """Entries of a Dark Alliance archive at start: a count, then 64-byte entries (name, offset, length)."""
    count, = struct.unpack_from('<i', data, start)
    entries = {}
    for n in range(count):
        header = start + 4 + n * 64
        offset, length = struct.unpack_from('<ii', data, header + 56)
        entries[zstring(data, header)] = (start + offset, length)
    return entries


def decode_objects(data, start):
    """(class, properties) of each object in an objects.ob at start, as ObDecoder.Decode."""
    count, = struct.unpack_from('<h', data, start)
    strings, = struct.unpack_from('<i', data, start + 4)
    at = start + 8
    objects = []
    for _ in range(count):
        name_offset, size = struct.unpack_from('<ih', data, at)
        at += 4 + 2 + 2 + 12  # name, struct size, unknown short, position
        props = []
        slots = (size - 20) // 4 if size > 20 else 0
        for o in range(slots):
            prop_offset, = struct.unpack_from('<i', data, at)
            at += 4
            if prop_offset == 0 and o == slots - 1:
                break  # the array ends with a null
            props.append(zstring(data, start + strings + prop_offset))
        objects.append((zstring(data, start + strings + name_offset), props))
    return objects


def scan(folder, level_names):
    """Objects of the level GOBs in folder: (level, class, properties). Returns (rows, levels, left_out)."""
    gobs = sorted(f for f in os.listdir(folder) if f.lower().endswith('.gob'))
    rows, levels, left_out = [], [], []
    for file in gobs:
        level = os.path.splitext(file)[0].upper()
        if not any(name in level.lower() for name in level_names):
            left_out.append(level)
            continue
        levels.append(level)
        with open(os.path.join(folder, file), 'rb') as f:
            data = f.read()
        for _, (offset, _) in gob_archives(data).items():
            entry = lmp_entries(data, offset).get('objects.ob')
            if entry:
                rows += [(level, cls, props) for cls, props in decode_objects(data, entry[0])]
    return rows, levels, left_out


def cs(s):
    return '"' + s.replace('\\', '\\\\').replace('"', '\\"') + '"'


def write_usage(rows, levels, left_out, classes, out_path):
    by = collections.defaultdict(list)
    for level, cls, props in rows:
        by[cls].append((level, props))

    entries = []
    for name in classes:
        objs = by.get(name)
        if not objs:
            continue
        where = [level for level, _ in collections.Counter(level for level, _ in objs).most_common()]
        keys, values = collections.Counter(), collections.defaultdict(collections.Counter)
        for _, props in objs:
            seen = set()
            for p in props:
                if '=' not in p:
                    continue
                k, v = p.split('=', 1)
                if not k or k in seen:
                    continue
                seen.add(k)
                keys[k] += 1
                values[k][v] += 1
        common = [f"{k}={values[k].most_common(1)[0][0]}" for k, _ in keys.most_common(8)]
        head = f"        [{cs(name)}] = new({len(objs)}, new[] {{ {', '.join(map(cs, where))} }},"
        entries.append(f"{head}\n            new[] {{ {', '.join(map(cs, common))} }})" if common
                       else f"{head} Array.Empty<string>())")

    lines = [
        "// ═══════════════════════════════════════════════════════════════════════════════",
        "// GENERATED FILE — do not edit by hand. Made by tools/make_object_usage.py from the objects.ob of the stock",
        f"// PAL disc's {len(levels)} level GOBs (BG/DATA; {', '.join(left_out)} aren't levels the game loads, so they're left out).",
        "// ═══════════════════════════════════════════════════════════════════════════════",
        "using System;",
        "using System.Collections.Generic;",
        "",
        "namespace JetBlackEngineLib.Data.World;",
        "",
        "/// <summary>How the game's own levels use an object class.</summary>",
        "/// <param name=\"Objects\">How many objects of the class the levels hold.</param>",
        "/// <param name=\"Levels\">The levels that have one (GOB names), the most first.</param>",
        "/// <param name=\"Properties\">Its properties, the most used first: each name once, with its most used value.</param>",
        "public sealed record BgdaObjectUse(int Objects, IReadOnlyList<string> Levels, IReadOnlyList<string> Properties);",
        "",
        "public static class BgdaObjectUsage",
        "{",
        "    /// <summary>The level GOBs counted.</summary>",
        f"    public const int LevelCount = {len(levels)};",
        "",
        "    /// <summary>Each class the levels use (classes they don't use aren't here).</summary>",
        "    public static readonly IReadOnlyDictionary<string, BgdaObjectUse> ByClass =",
        "        new Dictionary<string, BgdaObjectUse>(StringComparer.Ordinal)",
        "    {",
        ",\n".join(entries),
        "    };",
        "}",
    ]
    with open(out_path, 'w', encoding='utf-8', newline='\n') as f:
        f.write("\n".join(lines) + "\n")
    return len(entries)


def main():
    parser = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    parser.add_argument('data', help="the disc's BG/DATA folder")
    parser.add_argument('--out', default=os.path.join(WORLD, 'BgdaObjectUsage.cs'))
    parser.add_argument('--classes', default=os.path.join(WORLD, 'BgdaObjectClasses.cs'),
                        help=argparse.SUPPRESS)
    args = parser.parse_args()

    with open(args.classes, encoding='utf-8-sig') as f:
        src = f.read()
    level_names = re.findall(r'\("(\w+)", \d+\),?\n', src[src.index('LevelTable'):])
    classes = re.findall(r'new\("([^"]+)", \d+,', src)
    classes += [name for name in ADDED if classes and name not in classes]
    if not level_names or not classes:
        sys.exit(f"Couldn't read the level table or the classes from {args.classes}.")

    rows, levels, left_out = scan(args.data, level_names)
    if not levels:
        sys.exit(f"No level GOBs in {args.data}. Give the disc's BG/DATA folder.")
    used = write_usage(rows, levels, left_out, classes, args.out)
    unknown = sorted({cls for _, cls, _ in rows} - set(classes))
    print(f"{args.out}: {used} classes, {len(rows)} objects in {len(levels)} levels "
          f"(left out {', '.join(left_out) or 'none'}).")
    if unknown:
        print("Classes the levels use that BgdaObjectClasses doesn't know (left out):", ', '.join(unknown))


if __name__ == '__main__':
    main()

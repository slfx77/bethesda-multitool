# SPDX-License-Identifier: 0BSD
"""An independent Battlespire BS6 level walker: every placement's world matrix from POSI, ANGS and LFIL.

This is the oracle of the cut-2 `scene` reader for Battlespire levels (bmt.battlespire.bs6, slice S1). It shares
no code with BethesdaMultitool: it reads the XnGine BSA directories, walks the BS6 chunk tree and builds the
matrices from first principles, so a C# test can compare the reader's node world transforms with it.

Usage, from the repository root:

    python tools/scripts/bs6_scene_oracle.py --gamedata <GAMEDATA> --output <out.json> [--level L8.BS6 ...]

<GAMEDATA> is the Battlespire data folder holding BS6.BSA, 3D.BSA, 3D.BS6, BSI.BSA and the loose .3D files (on
Steam, "An Elder Scrolls Legend Battlespire/GAMEDATA"). Read-only; it writes only <out.json>. Without --level
every entry of BS6.BSA is walked; an entry that is not a level (ADR.TXT, the truncated "C") is listed as rejected.

What it reads, and from where:

  - XnGine BSA (BS6.BSA, 3D.BSA, 3D.BS6, BSI.BSA): u16 entry count and u16 record type at +0, payloads from +4
    in directory order, and the directory at the END of the file. A name record (type 0x0100) is 18 bytes: a
    12-byte NUL-padded name, a u16 flag (0x0100 = LZSS) and an i32 size. Only names and sizes are needed here.
  - BS6 level: chunks of a 4-byte ASCII tag and a little-endian u32 length, rooted at GNRL. The group tags (whose
    payload is a further chunk sequence) are GNRL TEXI STRU SNAP VIEW CTRL LINK OBJS OBJD LITS LITD FLAS FLAD,
    the grammar of ariscop/battlespire-tools bs6tool.py (Unlicense). OBJS holds LFIL, a list of 260-byte
    NUL-padded mesh names, and one OBJD per placement: IDNB (id), IDFI (index into LFIL), POSI (three i32
    world units) and ANGS (three i32). FLAS holds one FLAD per flat: IDNB, FILN (sprite name), POSI, SCAL.
    A field is the FIRST child with its tag; a missing or short field reads 0.
  - A placement is PLACED when its IDFI indexes LFIL, and RESOLVED when the named mesh (NAME + ".3D", case
    folded) is an entry of 3D.BSA, an entry of 3D.BS6 or a loose .3D file beside them, in that order.
  - A flat is a MARKER when its FILN passes one of the nine tests GAME.EXE V1.5's BS6 loader makes after creating
    the FLAD as object type 0x21 (read 2026-10-07, verified independently; 0x256A0..0x2596F): sub_870A9, which
    compares at most n characters with ASCII A-Z folded to lower case and matches as soon as both strings end
    together, against "start" (n 5), "rstart" (6), "bstart" (6), "restart" (6), "trigger" (7), "stuff" (5),
    "monster1" (8), "monster2" (8) and "user" (4), in that order. A match stores object type 0x22, which the
    submit dispatcher skips (0x3D780 -> 0x3D79F -> 0x3DDAE), so a marker is never drawn. A flat is DRAWN when it
    is not a marker and its sprite (FILN + ".BSI", case folded) is an entry of BSI.BSA. Retail: 2,182 markers and
    90 drawn flats.

The matrices (all column-vector, world = M . [x, y, z, 1]^T, emitted as 16 numbers row-major):

  - The game frame is the BS6 frame: POSI in world units, Y DOWN (the second component is vertical), a mesh
    point in native units = 256 world units. ANGS is 2,048 units per turn, component k a rotation about axis k,
    X and Z unnegated, Y NEGATED, applied Y first, then X, then Z: R = Rz(az) Rx(ax) Ry(-ay), each the standard
    right-handed rotation of a column vector (Rx: y' = c y - s z, z' = s y + c z; Ry: x' = c x + s z,
    z' = -s x + c z; Rz: x' = c x - s y, y' = s x + c y). Read from Battlespire GAME.EXE V1.5 (RE-27,
    2026-10-06, capstone and unicorn on the shipped bytes, verified independently): the OBJD parser stores ANGS
    as the words obj+1/+3/+5 (0x243AF..0x243DC), sub_3d724 passes them sign-extended (0x3D8B0..0x3D8F7) to the
    rotation builder sub_89004 (0x89004..0x89126), and sub_89004 builds Rz(C) Rx(A) Ry(-B) (emulated: 208 triples
    within 7.8e-7, and all 7,426 retail placements). L8's 7volc ring fixes only the X sign: all 14 panels carry
    ANGS (512, 0, 0), so it cannot see the Y sign, and inward facing survives every isometry, so it cannot see
    chirality either.
  - The DOCUMENT frame is the XnGine reader's. GAME.EXE shows its native frame (+X right, +Y down, +Z into the
    screen at zero camera angles) RIGHT-HANDED (RE-27: positive projector scales at every caller, rows presented
    in order, the composite determinant positive in every emulated trial; the VBE top-left raster origin is the
    one inferred link), so the reader writes a native point n as d = Q n with Q = diag(1, -1, -1), the half turn
    about X, a proper map. A mesh vertex d = Q n lands at Q (R (n / 256) + P) 256 = (Q R Q) d + 256 Q P, so the
    document matrix is [Q R Q | 256 Q P], determinant +1. A flat is [I | 256 Q P] (a flat carries no ANGS).
  - Controls, each of which the document must NOT match: "negated" (all three ANGS negated), "turn360" (ANGS
    read at 360 units per turn), "orderXY" (X applied before Y: R = Rz Ry Rx), "yRotationUnnegated" (the Y
    rotation with the raw sign, Rz Rx Ry(+ay): the reading GAME.EXE refutes, which the 7volc ring cannot see),
    "frameF" (the true rotation in the reader's former (X, -Y, Z) frame, [F R F | 256 F P] with
    F = diag(1, -1, 1): the MIRROR IMAGE of the level) and "placementMirror" ([Q R F | 256 Q P], determinant -1:
    a reflection in every placement, the representation that keeps (X, -Y, Z) meshes and mirrors each one back).
    A flat's one control is "frameF", [I | 256 F P], counted over the DRAWN flats only (a marker has no node).
"""

import argparse
import json
import math
import os
import struct
import sys

ORACLE = "bs6_scene_oracle/3"
# GAME.EXE's marker tests, in the loader's order: (name, characters compared).
MARKER_TESTS = (("start", 5), ("rstart", 6), ("bstart", 6), ("restart", 6), ("trigger", 7), ("stuff", 5),
                ("monster1", 8), ("monster2", 8), ("user", 4))
GROUP_TAGS = frozenset(["GNRL", "TEXI", "STRU", "SNAP", "VIEW", "CTRL", "LINK", "OBJS", "OBJD", "LITS", "LITD",
                        "FLAS", "FLAD"])
NAME_SLOT = 260
NATIVE_PER_WORLD = 256
ANGLE_UNITS_PER_TURN = 2048
MESH_ARCHIVES = ("3D.BSA", "3D.BS6")
HALF_TURN = (1.0, -1.0, -1.0)  # Q = diag(1, -1, -1): the reader's document frame, a half turn about X
Y_FLIP = (1.0, -1.0, 1.0)  # F = diag(1, -1, 1): the reader's former frame, a reflection
# reading: (rotation reading, left frame factor, right frame factor); the translation takes the left factor.
READINGS = {
    "true": ("true", HALF_TURN, HALF_TURN),
    "negated": ("negated", HALF_TURN, HALF_TURN),
    "turn360": ("turn360", HALF_TURN, HALF_TURN),
    "orderXY": ("orderXY", HALF_TURN, HALF_TURN),
    "yRotationUnnegated": ("yRotationUnnegated", HALF_TURN, HALF_TURN),
    "frameF": ("true", Y_FLIP, Y_FLIP),
    "placementMirror": ("true", HALF_TURN, Y_FLIP),
}
CONTROLS = tuple(reading for reading in READINGS if reading != "true")
FLAT_READINGS = {"true": HALF_TURN, "frameF": Y_FLIP}


class NotALevel(Exception):
    """The entry is not a complete BS6 level."""


def read_bsa(path):
    """Returns (record_type, [(name, offset, size, compressed)]) of an XnGine BSA, or raises ValueError."""
    with open(path, "rb") as handle:
        data = handle.read()
    if len(data) < 4:
        raise ValueError(path + ": too short for an XnGine BSA")
    count, record_type = struct.unpack_from("<HH", data, 0)
    if record_type == 0x0100:
        record = 18
    elif record_type == 0x0200:
        record = 8
    else:
        raise ValueError("%s: record type 0x%04X is not an XnGine BSA" % (path, record_type))
    directory = len(data) - count * record
    if directory < 4:
        raise ValueError(path + ": the directory does not fit")
    entries = []
    offset = 4
    for index in range(count):
        at = directory + index * record
        if record_type == 0x0100:
            raw = data[at:at + 12]
            name = raw.split(b"\0", 1)[0].decode("latin-1")
            flag, size = struct.unpack_from("<Hi", data, at + 12)
            compressed = flag == 0x0100
        else:
            number, size = struct.unpack_from("<Ii", data, at)
            name = str(number)
            compressed = False
        if size < 0 or offset + size > directory:
            raise ValueError("%s: entry %d does not tile" % (path, index))
        entries.append((name, offset, size, compressed))
        offset += size
    if offset != directory:
        raise ValueError(path + ": the payloads do not end where the directory starts")
    return record_type, entries, data


def walk(buf, start, end, depth):
    """The chunks in buf[start:end], each (tag, header offset, payload start, payload end, children)."""
    if depth > 8:
        raise NotALevel("chunk nesting deeper than 8 levels")
    chunks = []
    position = start
    while position + 8 <= end:
        tag = buf[position:position + 4].decode("latin-1")
        length = struct.unpack_from("<I", buf, position + 4)[0]
        payload = position + 8
        if payload + length > end:
            raise NotALevel("chunk '%s' at %d declares %d bytes past the %d that remain"
                            % (tag, position, length, end - payload))
        children = walk(buf, payload, payload + length, depth + 1) if tag in GROUP_TAGS else []
        chunks.append((tag, position, payload, payload + length, children))
        position = payload + length
    return chunks


def first(children, tag):
    for child in children:
        if child[0] == tag:
            return child
    return None


def read_int(buf, children, tag):
    child = first(children, tag)
    if child is None or child[3] - child[2] < 4:
        return 0
    return struct.unpack_from("<i", buf, child[2])[0]


def read_vector(buf, children, tag):
    child = first(children, tag)
    if child is None or child[3] - child[2] < 12:
        return [0, 0, 0]
    return list(struct.unpack_from("<iii", buf, child[2]))


def c_string(raw):
    return raw.split(b"\0", 1)[0].decode("latin-1")


def parse_level(buf):
    """The level's mesh list, placements, flats and lights, or raises NotALevel."""
    top = walk(buf, 0, len(buf), 0)
    if not top or top[0][0] != "GNRL":
        raise NotALevel("does not open with a GNRL chunk")
    root = top[0]
    level = {"gnrlLength": root[3] - root[2], "topLevelChunks": len(top),
             "trailingBytes": len(buf) - (top[-1][3] if top else 0), "meshNames": [], "objects": [], "flats": [],
             "lights": 0}
    objs = first(root[4], "OBJS")
    if objs is not None:
        lfil = first(objs[4], "LFIL")
        if lfil is not None:
            count = (lfil[3] - lfil[2]) // NAME_SLOT
            level["meshNames"] = [c_string(buf[lfil[2] + i * NAME_SLOT:lfil[2] + (i + 1) * NAME_SLOT])
                                  for i in range(count)]
        ordinal = 0
        for child in objs[4]:
            if child[0] != "OBJD":
                continue
            level["objects"].append({"ordinal": ordinal, "idnb": read_int(buf, child[4], "IDNB"),
                                     "idfi": read_int(buf, child[4], "IDFI"),
                                     "posi": read_vector(buf, child[4], "POSI"),
                                     "angs": read_vector(buf, child[4], "ANGS")})
            ordinal += 1
    lits = first(root[4], "LITS")
    if lits is not None:
        level["lights"] = sum(1 for child in lits[4] if child[0] == "LITD")
    flas = first(root[4], "FLAS")
    if flas is not None:
        ordinal = 0
        for child in flas[4]:
            if child[0] != "FLAD":
                continue
            filn = first(child[4], "FILN")
            level["flats"].append({"ordinal": ordinal, "idnb": read_int(buf, child[4], "IDNB"),
                                   "sprite": "" if filn is None else c_string(buf[filn[2]:filn[3]]),
                                   "posi": read_vector(buf, child[4], "POSI"),
                                   "scal": read_int(buf, child[4], "SCAL")})
            ordinal += 1
    return level


def folded(text, index):
    """The character sub_870A9 compares at index: ASCII A-Z lower-cased, "" past the end (the C string's NUL)."""
    if index >= len(text):
        return ""
    char = text[index]
    return chr(ord(char) + 32) if "A" <= char <= "Z" else char


def loader_compare(filn, name, count):
    """GAME.EXE sub_870A9: True when at most count characters agree, or both strings end together first."""
    for index in range(count):
        left = folded(filn, index)
        if left != folded(name, index):
            return False
        if left == "":
            return True
    return True


def marker_kind(filn):
    """The marker test a FILN passes (its kind), or None for a flat GAME.EXE draws."""
    for name, count in MARKER_TESTS:
        if loader_compare(filn, name, count):
            return name
    return None


def rotation(axis, theta):
    c = math.cos(theta)
    s = math.sin(theta)
    if axis == 0:
        return [[1.0, 0.0, 0.0], [0.0, c, -s], [0.0, s, c]]
    if axis == 1:
        return [[c, 0.0, s], [0.0, 1.0, 0.0], [-s, 0.0, c]]
    return [[c, -s, 0.0], [s, c, 0.0], [0.0, 0.0, 1.0]]


def multiply(a, b):
    return [[sum(a[r][k] * b[k][c] for k in range(3)) for c in range(3)] for r in range(3)]


def game_rotation(angs, reading):
    """The game-frame rotation of one ANGS under a rotation reading (see the module notes)."""
    units = 360.0 if reading == "turn360" else float(ANGLE_UNITS_PER_TURN)
    sign = -1.0 if reading == "negated" else 1.0
    ax, ay, az = (sign * 2.0 * math.pi * value / units for value in angs)
    if reading != "yRotationUnnegated":
        ay = -ay  # GAME.EXE sub_89004: Rz(C) Rx(A) Ry(-B)
    rx, ry, rz = rotation(0, ax), rotation(1, ay), rotation(2, az)
    if reading == "orderXY":
        return multiply(rz, multiply(ry, rx))
    return multiply(rz, multiply(rx, ry))


def document_matrix(rotation3, posi, left, right):
    """[left R right | 256 left P] as 16 numbers, row-major, of the column-vector 4x4 matrix."""
    rows = []
    for r in range(3):
        row = [left[r] * rotation3[r][c] * right[c] for c in range(3)]
        row.append(float(NATIVE_PER_WORLD * left[r] * posi[r]))
        rows.extend(row)
    rows.extend([0.0, 0.0, 0.0, 1.0])
    return rows


def determinant(matrix16):
    m = [matrix16[0:3], matrix16[4:7], matrix16[8:11]]
    return (m[0][0] * (m[1][1] * m[2][2] - m[1][2] * m[2][1]) - m[0][1] * (m[1][0] * m[2][2] - m[1][2] * m[2][0])
            + m[0][2] * (m[1][0] * m[2][1] - m[1][1] * m[2][0]))


def identity3():
    return [[1.0, 0.0, 0.0], [0.0, 1.0, 0.0], [0.0, 0.0, 1.0]]


def max_difference(a, b):
    return max(abs(x - y) for x, y in zip(a, b))


def mesh_sources(gamedata):
    """Where each mesh name resolves: archive entry names and loose .3D names, upper-cased, in search order."""
    sources = []
    duplicates = {}
    for archive in MESH_ARCHIVES:
        path = os.path.join(gamedata, archive)
        names = {}
        if os.path.isfile(path):
            _, entries, _ = read_bsa(path)
            for name, _, _, _ in entries:
                key = name.upper()
                names[key] = names.get(key, 0) + 1
        duplicates[archive] = sorted(name for name, count in names.items() if count > 1)
        sources.append((archive, set(names)))
    loose = set()
    for entry in os.listdir(gamedata):
        if entry.upper().endswith(".3D") and os.path.isfile(os.path.join(gamedata, entry)):
            loose.add(entry.upper())
    sources.append(("loose", loose))
    return sources, duplicates


def resolve(sources, name):
    wanted = name.upper()
    if not wanted.endswith(".3D"):
        wanted += ".3D"
    for label, names in sources:
        if wanted in names:
            return label
    return None


def walk_level(name, buf, sources, sprites):
    level = parse_level(buf)
    placements = []
    placed = resolved = 0
    for obj in level["objects"]:
        in_range = 0 <= obj["idfi"] < len(level["meshNames"])
        mesh = level["meshNames"][obj["idfi"]] if in_range else None
        source = resolve(sources, mesh) if in_range else None
        row = {"ordinal": obj["ordinal"], "idnb": obj["idnb"], "idfi": obj["idfi"], "mesh": mesh,
               "placed": in_range, "resolved": source is not None, "source": source, "posi": obj["posi"],
               "angs": obj["angs"]}
        if in_range:
            placed += 1
            matrices = {reading: document_matrix(game_rotation(obj["angs"], rotation_reading), obj["posi"], left,
                                                 right)
                        for reading, (rotation_reading, left, right) in READINGS.items()}
            row["matrix"] = matrices
            row["controlDifference"] = {reading: max_difference(matrices["true"], matrices[reading])
                                        for reading in CONTROLS}
        if source is not None:
            resolved += 1
        placements.append(row)
    flats = []
    for flat in level["flats"]:
        has_sprite = flat["sprite"] != "" and (flat["sprite"].upper() + ".BSI") in sprites
        kind = marker_kind(flat["sprite"]) if flat["sprite"] != "" else None
        matrices = {reading: document_matrix(identity3(), flat["posi"], frame, frame)
                    for reading, frame in FLAT_READINGS.items()}
        flats.append({"ordinal": flat["ordinal"], "idnb": flat["idnb"], "sprite": flat["sprite"],
                      "spriteResolves": has_sprite, "marker": kind, "drawn": kind is None and has_sprite,
                      "posi": flat["posi"], "scal": flat["scal"],
                      "matrix": matrices["true"], "controls": {"frameF": matrices["frameF"]},
                      "controlDifference": {"frameF": max_difference(matrices["true"], matrices["frameF"])}})
    return {"name": name, "length": len(buf), "gnrlLength": level["gnrlLength"],
            "topLevelChunks": level["topLevelChunks"], "trailingBytes": level["trailingBytes"],
            "meshNames": len(level["meshNames"]), "objects": len(level["objects"]), "placed": placed,
            "resolved": resolved, "lights": level["lights"], "flatCount": len(level["flats"]),
            "flatsWithSprite": sum(1 for f in flats if f["spriteResolves"]),
            "flatsDrawn": sum(1 for f in flats if f["drawn"]),
            "flatMarkers": sum(1 for f in flats if f["marker"] is not None), "placements": placements,
            "flats": flats}


def control_counts(levels, threshold):
    counts = {}
    for reading in CONTROLS:
        counts[reading] = sum(1 for level in levels for row in level["placements"]
                              if row["resolved"] and row["controlDifference"][reading] > threshold)
    return counts


def flat_control_counts(levels, threshold):
    return {"frameF": sum(1 for level in levels for flat in level["flats"]
                          if flat["drawn"] and flat["controlDifference"]["frameF"] > threshold)}


def marker_kinds(levels):
    counts = {}
    for level in levels:
        for flat in level["flats"]:
            if flat["marker"] is not None:
                counts[flat["marker"]] = counts.get(flat["marker"], 0) + 1
    return dict(sorted(counts.items()))


def determinant_range(levels, reading):
    values = [determinant(row["matrix"][reading]) for level in levels for row in level["placements"]
              if row["resolved"]]
    return {"min": min(values), "max": max(values)} if values else None


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--gamedata", required=True, help="the Battlespire GAMEDATA folder")
    parser.add_argument("--output", required=True, help="the JSON file to write")
    parser.add_argument("--level", action="append", default=[], help="a BS6.BSA entry to walk (repeatable)")
    parser.add_argument("--threshold", type=float, default=1e-4,
                        help="the difference above which a control counts as disagreeing (default 1e-4)")
    arguments = parser.parse_args(argv)

    _, entries, data = read_bsa(os.path.join(arguments.gamedata, "BS6.BSA"))
    sources, duplicates = mesh_sources(arguments.gamedata)
    _, bsi_entries, _ = read_bsa(os.path.join(arguments.gamedata, "BSI.BSA"))
    sprites = set(name.upper() for name, _, _, _ in bsi_entries)
    wanted = set(level.upper() for level in arguments.level)
    levels = []
    rejected = []
    for name, offset, size, compressed in entries:
        if wanted and name.upper() not in wanted:
            continue
        if compressed:
            rejected.append({"name": name, "reason": "LZSS-compressed entry (no level is)"})
            continue
        try:
            levels.append(walk_level(name, data[offset:offset + size], sources, sprites))
        except NotALevel as error:
            rejected.append({"name": name, "reason": str(error)})
    missing = sorted(wanted - set(level["name"].upper() for level in levels) -
                     set(entry["name"].upper() for entry in rejected))
    if missing:
        parser.error("no BS6.BSA entry named " + ", ".join(missing))

    summary = {
        "levels": len(levels),
        "rejected": rejected,
        "meshNames": sum(level["meshNames"] for level in levels),
        "objects": sum(level["objects"] for level in levels),
        "placed": sum(level["placed"] for level in levels),
        "resolved": sum(level["resolved"] for level in levels),
        "lights": sum(level["lights"] for level in levels),
        "flats": sum(level["flatCount"] for level in levels),
        "flatsWithSprite": sum(level["flatsWithSprite"] for level in levels),
        "flatsDrawn": sum(level["flatsDrawn"] for level in levels),
        "flatMarkers": sum(level["flatMarkers"] for level in levels),
        "markerKinds": marker_kinds(levels),
        "unresolvedNames": sorted(set(row["mesh"].lower() for level in levels for row in level["placements"]
                                      if row["placed"] and not row["resolved"])),
        "duplicateMeshNames": duplicates,
        "controlThreshold": arguments.threshold,
        "controlDisagreements": control_counts(levels, arguments.threshold),
        "flatControlDisagreements": flat_control_counts(levels, arguments.threshold),
        "trueDeterminant": determinant_range(levels, "true"),
        "placementMirrorDeterminant": determinant_range(levels, "placementMirror"),
    }
    with open(arguments.output, "w", encoding="utf-8", newline="\n") as handle:
        json.dump({"oracle": ORACLE, "summary": summary, "levels": levels}, handle)
    print(json.dumps(summary, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

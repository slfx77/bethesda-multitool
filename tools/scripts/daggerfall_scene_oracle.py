# SPDX-License-Identifier: 0BSD
"""An independent Daggerfall RDB and dungeon walker: every placement's world matrix from BLOCKS.BSA and MAPS.BSA.

This is the oracle of the cut-2 `scene` readers for Daggerfall dungeon blocks and whole dungeons (bmt.daggerfall.rdb
and bmt.daggerfall.dungeon, slice S3). It shares no code with BethesdaMultitool: it reads the XnGine BSA directories,
walks the RDB object lists and the MAPDITEM dungeon records itself, and builds every matrix by multiplying 4x4
matrices step by step (the C# reader uses a closed form), so a C# test can compare the reader's node transforms with it.

Usage, from the repository root:

    python tools/scripts/daggerfall_scene_oracle.py --arena2 <ARENA2> --output <out.json>
        [--block N0000002.RDB ...] [--all-blocks] [--dungeon "Daggerfall/Privateer's Hold" ...] [--dungeon-census]

<ARENA2> is the Daggerfall data folder holding BLOCKS.BSA, MAPS.BSA, ARCH3D.BSA and the TEXTURE.nnn files (on Steam,
"The Elder Scrolls Daggerfall/DF/DAGGER/ARENA2"). Read-only; it writes only <out.json>, refusing to overwrite it.

What it reads, and from where:

  - XnGine BSA: u16 entry count and u16 record type at +0, payloads from +4 in directory order, the directory at the
    END of the file. A name record (0x0100) is 18 bytes (12-byte NUL-padded name, u16 flag, i32 size); a number
    record (0x0200) is 8 bytes (u32 id, i32 size). The first record of a repeated id is the one the game looks up.
  - RDB block (a BLOCKS.BSA entry): +4 i32 width and +8 i32 height (the product is the number of object LISTS, not
    a spatial grid), +12 i32 object-root offset which is exactly 9,532 (20-byte header + 750 x 8-byte model reference
    slots, each a 5-character id and a 3-character description + 750 x u32 model data + a 512-byte object header).
    Then one i32 root offset per list (negative = empty); each list is a chain of 25-byte object nodes: +0 i32 next,
    +4 i32 previous, +8/+12/+16 i32 X, Y, Z (block units, Y DOWN), +20 u8 type (1 model, 2 light, 3 flat), +21 i32
    resource offset. A model resource is 23 bytes: +0/+4/+8 i32 X, Y, Z rotation, +12 u16 model index (a SLOT of the
    750-entry reference table, used directly), +14 u32 trigger/lock, +18 u8 sound, +19 i32 action offset (> 0: a 10-byte
    action record: u8 axis, u16 duration, u16 magnitude, i32 next object offset, u8 flags). A flat resource is 11 bytes:
    +0 u16 texture (archive = bits >> 7, record = bits & 0x7F), +2 u16 flags, +4 u8, +5 u8, +6 i32 next object
    offset, +10 u8 action. A light resource is 10 bytes: u32, u32, u16 radius.
  - Dungeon (a MAPDITEM.nnn entry of MAPS.BSA, region nnn): u32 count, count x 8-byte table entries (u32 record
    offset from the end of the table, u16, u16 exterior location id), then per record: u32 door count, 6 bytes per
    door, a 112-byte header (u16 location id at +33, a 32-byte NUL-terminated name at +71), a 17-byte dungeon header
    (u16 block count at +10), and a FIXED 32-slot block table of 4-byte slots: i8 X, i8 Z, u16 bits (number = bits &
    0x3FF, start = bits & 0x400, family index = bits >> 11). A block name is the letter "NWLSBM"[index] then the
    number in 7 digits then ".RDB" (index 2, 'L', is unused by retail but keeps the later letters aligned).
  - Region names are the game executable's list (62 names, reproduced here); an entry is "<region>/<dungeon name>".
  - Loaded lists (version 3): FALL.EXE's load_dungeon_block walks only the object lists j x width + i for i, j in
    {0, 1} (0x35F4A..0x35FEE, RE-26), so every object row carries "loaded" (its list is one of those) and "placed"
    (loaded and resolved); an object the game never loads keeps its row and gets no matrix.
  - Grid deletion (version 4): rdb_parse_objects copies the first three characters of a model's reference-slot text,
    ends them with a NUL and stores their C atoi (sub_369A0, 0x369CA..0x369E0); when that value is 703 or 704 and the
    dungeon's MAPS.BSA grid entry for the block has x != 0 or z != 0 it deletes the object it has just created
    (0x362EA..0x36338, sub_8DA4D; 1.0 0x35781..0x357CF), reading the grid bytes, not the start flag. Every model row of
    a dungeon therefore carries "deleted" (a loaded model whose slot text reads 703 or 704 in a block off the grid
    origin), and "placed" is loaded, resolved and not deleted; a deleted model keeps its row and gets no matrix. A
    block walked alone (--block, --all-blocks) has no grid entry, so nothing in it is deleted. The atoi here is
    restated from the C library's definition (leading white space, one sign, decimal digits), not from BMT.

The placement transform (column vectors; every matrix emitted as 16 numbers, row-major):

  - Game frame: block units, Y DOWN. A model placement is M = G . Mirror . T(P) . Rz . Rx . Ry(-Y), the rotations
    being the standard right-handed ones (Rx: y' = c y - s z; Ry: x' = c x + s z; Rz: x' = c x - s y) at 2,048 units
    per turn, the Y angle NEGATED as FALL.EXE builds it (build_rotation_3x3 0x137000: Rz(C) Rx(A) Ry(-B), RE-26), X
    and Z not, applied Y first, then X, then Z; T(P) the object's X, Y, Z; Mirror the frame's z -> 2048 - z; G the
    dungeon grid offset (2048 X, 0, -2048 Z) (Z NEGATED, X not; a single block has X = Z = 0).
  - Document frame (version 3): native units (256 per block unit). The scene's left factor is F = diag(1, -1, 1)
    after the game frame's Mirror, so F . Mirror is the half turn Q = diag(1, -1, -1) plus 2048 along z, a proper
    image of FALL.EXE's world; the mesh reader normalizes a native point n to d = Q n (FALL.EXE displays its native
    frame right-handed, RE-26), so the right factor is Q: A = S(256) . F . M . Q . S(1 / 256), a rotation on every
    placement (version 2 used the right factor F, the reader's old (X, -Y, Z), which made every placement a mirror).
  - A flat is a billboard: its matrix is the translation of the same A with an identity rotation.
  - Controls, each of which the document must NOT match where it changes the matrix: "rotationMultiplied" (the angle
    read as units x 5.68889 degrees, the old RMB bug: a quarter turn becomes 32.7 degrees), "gridZNotNegated"
    (G = (2048 X, 0, +2048 Z); dungeons only), "mirrorOmitted" (no z -> 2048 - z: the scene frame F alone, the
    engine's mirror image), "yRotationUnnegated" (Ry(+Y), the reading staged before FALL.EXE was read: it moves
    exactly the models whose Y % 1024 != 0) and "placementMirrored" (the right factor F of version 2, one reflection
    per placement: it moves every placed model, since A's third column changes sign, and no flat).
  - A light is a point: its "documentPosition" under each reading is the translation of the same A (the flat's path,
    4x4 products), so the C# light rows can be compared with it. Lights carry "lightControlDifference", never
    "controlDifference", so the model and flat control counts do not change; their own counts are
    "lightControlDisagreements" (readings that cannot move a point, rotationMultiplied, yRotationUnnegated and
    placementMirrored, count 0 by construction).

Flat sprite pixels (version 2): every distinct drawable TEXTURE record a walked block or dungeon places as a flat is
decoded by the gate-1c texture oracle (tools/scripts/gate1c/texture_probe.py, df_texture_parse, independent of the C#
readers), and the "sprites" table holds, per "TEXTURE.aaa#r", its header fields, its storage form, its Original byte
range [descriptor, end) with that range's SHA-256 (texture_probe.df_record_range), and the SHA-256 and index-0 count of
its decoded frame-0 indices (width x height bytes, row-major); "palette" holds ART_PAL.COL's SHA-256 and the SHA-256 of
its 768 RGB bytes (texture_probe.col_parse), the PLTE a sprite PNG must carry. Version 3 adds each sprite's "quad" as
FALL.EXE draws it (RE-26): factor = (256 + scaleX) & 0xFFFF on both axes (scaleY never read), halfWidth =
(width x factor) >> 1, height = height x factor native units, and the RDB lift floor(trunc((256 + scaleX) x height /
256) / 2) block units from the signed, unmasked sum (32-bit products, C-truncated quotient, arithmetic shift).
"""

import argparse
import ctypes
import hashlib
import json
import math
import os
import struct
import sys

sys.path.append(os.path.join(os.path.dirname(os.path.abspath(__file__)), "gate1c"))

import texture_probe  # noqa: E402 (the gate-1c texture oracle in tools/scripts/gate1c, appended to the path)

ORACLE = "daggerfall_scene_oracle/4"
DELETED_CLASSES = (703, 704)
RDB_ROOT_OFFSET = 9532
REFERENCE_SLOTS = 750
BLOCK_SIDE = 2048
NATIVE_PER_BLOCK_UNIT = 256
ANGLE_UNITS_PER_TURN = 2048
SCALE_BASE = 256
LETTERS = "NWLSBM"
MALFORMED_TEXTURES = frozenset([215, 217, 436])
MODEL_READINGS = ("true", "rotationMultiplied", "gridZNotNegated", "mirrorOmitted", "yRotationUnnegated",
                  "placementMirrored")
BLOCK_READINGS = ("rotationMultiplied", "mirrorOmitted", "yRotationUnnegated", "placementMirrored")
REGION_NAMES = [
    "Alik'r Desert", "Dragontail Mountains", "Glenpoint Foothills", "Daggerfall Bluffs",
    "Yeorth Burrowland", "Dwynnen", "Ravennian Forest", "Devilrock",
    "Malekna Forest", "Isle of Balfiera", "Bantha", "Dak'fron",
    "Islands in the Western Iliac Bay", "Tamarilyn Point", "Lainlyn Cliffs", "Bjoulsae River",
    "Wrothgarian Mountains", "Daggerfall", "Glenpoint", "Betony", "Sentinel", "Anticlere", "Lainlyn", "Wayrest",
    "Gen Tem High Rock village", "Gen Rai Hammerfell village", "Orsinium Area", "Skeffington Wood",
    "Hammerfell bay coast", "Hammerfell sea coast", "High Rock bay coast", "High Rock sea coast",
    "Northmoor", "Menevia", "Alcaire", "Koegria", "Bhoriane", "Kambria", "Phrygias", "Urvaius",
    "Ykalon", "Daenia", "Shalgora", "Abibon-Gora", "Kairou", "Pothago", "Myrkwasa", "Ayasofya",
    "Tigonus", "Kozanset", "Satakalaam", "Totambu", "Mournoth", "Ephesus", "Santaki", "Antiphyllos",
    "Bergama", "Gavaudon", "Tulune", "Glenumbra Moors", "Ilessan Hills", "Cybiades",
]


def peak_working_set():
    """The process's peak working set in bytes (Windows), or None elsewhere."""
    if os.name != "nt":
        return None
    from ctypes import wintypes

    class Counters(ctypes.Structure):
        _fields_ = [("cb", wintypes.DWORD), ("PageFaultCount", wintypes.DWORD),
                    ("PeakWorkingSetSize", ctypes.c_size_t), ("WorkingSetSize", ctypes.c_size_t),
                    ("QuotaPeakPagedPoolUsage", ctypes.c_size_t), ("QuotaPagedPoolUsage", ctypes.c_size_t),
                    ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t), ("QuotaNonPagedPoolUsage", ctypes.c_size_t),
                    ("PagefileUsage", ctypes.c_size_t), ("PeakPagefileUsage", ctypes.c_size_t)]

    kernel = ctypes.WinDLL("kernel32")
    psapi = ctypes.WinDLL("psapi")
    kernel.GetCurrentProcess.restype = wintypes.HANDLE
    psapi.GetProcessMemoryInfo.argtypes = [wintypes.HANDLE, ctypes.POINTER(Counters), wintypes.DWORD]
    counters = Counters()
    counters.cb = ctypes.sizeof(Counters)
    if not psapi.GetProcessMemoryInfo(kernel.GetCurrentProcess(), ctypes.byref(counters), counters.cb):
        return None
    return counters.PeakWorkingSetSize


def read_bsa(path):
    """(data, [(name, id, offset, size)]) of an XnGine BSA whose payloads tile exactly up to the directory."""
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
    entries = []
    offset = 4
    for index in range(count):
        at = directory + index * record
        if record_type == 0x0100:
            name = data[at:at + 12].split(b"\0", 1)[0].decode("latin-1")
            size = struct.unpack_from("<i", data, at + 14)[0]
            number = None
        else:
            number, size = struct.unpack_from("<Ii", data, at)
            name = str(number)
        if size < 0 or offset + size > directory:
            raise ValueError("%s: entry %d does not tile" % (path, index))
        entries.append((name, number, offset, size))
        offset += size
    if offset != directory:
        raise ValueError(path + ": the payloads do not end where the directory starts")
    return data, entries


def c_string(raw):
    return raw.split(b"\0", 1)[0].decode("latin-1")


def atoi3(text):
    """C atoi over the first three characters of a slot's text (white space, one sign, digits; stops at anything else)."""
    head = text[:3]
    index = 0
    while index < len(head) and head[index] in " \t\n\v\f\r":
        index += 1
    negative = False
    if index < len(head) and head[index] in "+-":
        negative = head[index] == "-"
        index += 1
    value = 0
    while index < len(head) and "0" <= head[index] <= "9":
        value = value * 10 + ord(head[index]) - ord("0")
        index += 1
    return -value if negative else value


def parse_rdb(record, name):
    """The block's reference slots and its objects in list order, or raises ValueError."""
    if len(record) < RDB_ROOT_OFFSET:
        raise ValueError(name + ": shorter than the fixed part of an RDB")
    width, height, root = struct.unpack_from("<iii", record, 4)
    if root != RDB_ROOT_OFFSET or not (0 < width <= 64 and 0 < height <= 64):
        raise ValueError(name + ": not an RDB (object-root offset %d, %d x %d lists)" % (root, width, height))
    slots = [c_string(record[20 + i * 8:20 + i * 8 + 5]) for i in range(REFERENCE_SLOTS)]
    # FALL.EXE's load_dungeon_block (0x35F4A..0x35FEE) walks only lists j * width + i for i, j in {0, 1}.
    walked = set(j * width + i for j in (0, 1) for i in (0, 1) if j * width + i < width * height)
    objects = []
    for list_index in range(width * height):
        position = struct.unpack_from("<i", record, RDB_ROOT_OFFSET + 4 * list_index)[0]
        seen = set()
        while position >= 0:
            if position in seen or position + 25 > len(record):
                raise ValueError("%s: list %d loops or runs past the record" % (name, list_index))
            seen.add(position)
            following, _, x, y, z = struct.unpack_from("<iiiii", record, position)
            kind = record[position + 20]
            resource = struct.unpack_from("<i", record, position + 21)[0]
            row = {"ordinal": len(objects), "list": list_index, "loaded": list_index in walked, "offset": position,
                   "x": x, "y": y, "z": z}
            if kind == 1:
                xr, yr, zr = struct.unpack_from("<iii", record, resource)
                slot = struct.unpack_from("<H", record, resource + 12)[0]
                action = struct.unpack_from("<i", record, resource + 19)[0]
                row.update(type="model", rotation=[xr, yr, zr], slot=slot, actionOffset=action)
            elif kind == 3:
                bits = struct.unpack_from("<H", record, resource)[0]
                row.update(type="flat", archive=bits >> 7, record=bits & 0x7F)
            elif kind == 2:
                radius = struct.unpack_from("<H", record, resource + 8)[0]
                row.update(type="light", radius=radius)
            else:
                raise ValueError("%s: object at %d has resource type %d" % (name, position, kind))
            objects.append(row)
            position = following
    return slots, objects, width * height


def rotation(axis, theta):
    c = math.cos(theta)
    s = math.sin(theta)
    if axis == 0:
        return [[1.0, 0.0, 0.0, 0.0], [0.0, c, -s, 0.0], [0.0, s, c, 0.0], [0.0, 0.0, 0.0, 1.0]]
    if axis == 1:
        return [[c, 0.0, s, 0.0], [0.0, 1.0, 0.0, 0.0], [-s, 0.0, c, 0.0], [0.0, 0.0, 0.0, 1.0]]
    return [[c, -s, 0.0, 0.0], [s, c, 0.0, 0.0], [0.0, 0.0, 1.0, 0.0], [0.0, 0.0, 0.0, 1.0]]


def translation(x, y, z):
    return [[1.0, 0.0, 0.0, float(x)], [0.0, 1.0, 0.0, float(y)], [0.0, 0.0, 1.0, float(z)],
            [0.0, 0.0, 0.0, 1.0]]


def scale(sx, sy, sz):
    return [[float(sx), 0.0, 0.0, 0.0], [0.0, float(sy), 0.0, 0.0], [0.0, 0.0, float(sz), 0.0],
            [0.0, 0.0, 0.0, 1.0]]


def multiply(*matrices):
    result = matrices[0]
    for right in matrices[1:]:
        result = [[sum(result[r][k] * right[k][c] for k in range(4)) for c in range(4)] for r in range(4)]
    return result


def exact_angle(units, per_turn):
    """The angle in radians; a whole quarter turn is snapped so its sine and cosine are exact."""
    reduced = units % per_turn
    if per_turn == ANGLE_UNITS_PER_TURN and reduced % (per_turn // 4) == 0:
        return (reduced // (per_turn // 4)) * (math.pi / 2.0)
    return 2.0 * math.pi * reduced / per_turn


def angle(units, reading):
    if reading == "rotationMultiplied":
        return math.radians(units * (ANGLE_UNITS_PER_TURN / 360.0))
    return exact_angle(units, ANGLE_UNITS_PER_TURN)


def snap(value):
    """Removes the cosine-of-a-right-angle residue (6e-17) the trigonometric functions leave."""
    return 0.0 if abs(value) < 1e-12 else value


def game_matrix(obj, grid, reading, rotate):
    """M = G . Mirror . T(P) . Rz . Rx . Ry(-Y) in the game frame (see the module notes)."""
    gx, gz = grid
    grid_z = gz if reading == "gridZNotNegated" else -gz
    grid_matrix = translation(BLOCK_SIDE * gx, 0, BLOCK_SIDE * grid_z)
    mirror = translation(0, 0, 0) if reading == "mirrorOmitted" else \
        multiply(translation(0, 0, BLOCK_SIDE), scale(1, 1, -1))
    position = translation(obj["x"], obj["y"], obj["z"])
    if not rotate:
        return multiply(grid_matrix, mirror, position)
    xr, yr, zr = obj["rotation"]
    y_sign = 1.0 if reading == "yRotationUnnegated" else -1.0  # FALL.EXE build_rotation_3x3 0x137000: Ry(-B)
    turn = multiply(rotation(2, angle(zr, reading)), rotation(0, angle(xr, reading)),
                    rotation(1, y_sign * angle(yr, reading)))
    return multiply(grid_matrix, mirror, position, turn)


def document_matrix(game, reading="true"):
    """A = S(256) . F . M . Q . S(1 / 256) (right factor F under "placementMirrored"), 16 numbers, row-major."""
    flip = scale(1, -1, 1)
    right = flip if reading == "placementMirrored" else scale(1, -1, -1)
    up = scale(NATIVE_PER_BLOCK_UNIT, NATIVE_PER_BLOCK_UNIT, NATIVE_PER_BLOCK_UNIT)
    down = scale(1.0 / NATIVE_PER_BLOCK_UNIT, 1.0 / NATIVE_PER_BLOCK_UNIT, 1.0 / NATIVE_PER_BLOCK_UNIT)
    full = multiply(up, flip, game, right, down)
    return [snap(full[r][c]) for r in range(4) for c in range(4)]


def flat_quad(width, height, scale_x):
    """The quad FALL.EXE draws for a record (see the module notes): factor, halfWidth, height, lift."""
    factor = (SCALE_BASE + scale_x) & 0xFFFF
    product = (SCALE_BASE + scale_x) * height
    quotient = abs(product) // SCALE_BASE
    lift = (quotient if product >= 0 else -quotient) >> 1
    return {"factor": factor, "halfWidth": (width * factor) >> 1, "height": height * factor, "lift": lift}


def flat_matrix(game_with_mirror, reading="true"):
    """The billboard's matrix: the document translation of its position, identity rotation."""
    full = document_matrix(game_with_mirror, reading)
    return [1.0, 0.0, 0.0, full[3], 0.0, 1.0, 0.0, full[7], 0.0, 0.0, 1.0, full[11], 0.0, 0.0, 0.0, 1.0]


def light_position(obj, grid, reading):
    """A light's document position under a reading: the translation of A for the point (a flat's path, no rotation)."""
    full = document_matrix(game_matrix(obj, grid, reading, False), reading)
    return [full[3], full[7], full[11]]


def max_difference(a, b):
    return max(abs(x - y) for x, y in zip(a, b))


class Install:
    """The retail archives and TEXTURE headers the walk needs."""

    def __init__(self, arena2):
        self.arena2 = arena2
        self.blocks_data, entries = read_bsa(os.path.join(arena2, "BLOCKS.BSA"))
        self.blocks = {}
        for name, _, offset, size in entries:
            self.blocks.setdefault(name.upper(), (name, offset, size))
        _, arch = read_bsa(os.path.join(arena2, "ARCH3D.BSA"))
        self.mesh_ids = set(number for _, number, _, _ in arch)
        self.maps_data, map_entries = read_bsa(os.path.join(arena2, "MAPS.BSA"))
        self.maps = {name.upper(): (offset, size) for name, _, offset, size in map_entries}
        self.textures = {}
        self.sprite_cache = {}
        self.placed_sprites = set()

    def block_bytes(self, name):
        found = self.blocks.get(name.upper())
        if found is None:
            return None, None
        entry, offset, size = found
        return entry, self.blocks_data[offset:offset + size]

    def texture_record(self, archive, record):
        """(width, height, frames, scaleX, scaleY) of a drawable TEXTURE record, or None with the reason."""
        if archive in (0, 1):
            return None, "a generated solid-color set, not a sprite"
        if archive in MALFORMED_TEXTURES:
            return None, "one of the three malformed retail TEXTURE files"
        if archive not in self.textures:
            path = os.path.join(self.arena2, "TEXTURE.%03d" % archive)
            self.textures[archive] = open(path, "rb").read() if os.path.isfile(path) else None
        data = self.textures[archive]
        if data is None:
            return None, "TEXTURE.%03d is absent" % archive
        count = struct.unpack_from("<h", data, 0)[0]
        if record >= count:
            return None, "TEXTURE.%03d holds %d records" % (archive, count)
        descriptor = struct.unpack_from("<i", data, 26 + 20 * record + 2)[0]
        width, height = struct.unpack_from("<hh", data, descriptor + 4)
        frames = struct.unpack_from("<H", data, descriptor + 20)[0]
        scale_x, scale_y = struct.unpack_from("<hh", data, descriptor + 24)
        if width <= 0 or height <= 0 or frames == 0:
            return None, "the record holds no drawable frame"
        return (width, height, frames, scale_x, scale_y), None

    def sprite_rows(self, archive):
        """Per drawable record of TEXTURE.aaa (already loaded by texture_record), the sprite table fields: decoded
        once by the gate-1c texture oracle, frames dropped after their digests are taken."""
        if archive not in self.sprite_cache:
            name = "TEXTURE.%03d" % archive
            data = self.textures[archive]
            parsed = texture_probe.df_texture_parse(data, name)
            rows = {}
            for entry in parsed["records"]:
                form = texture_probe.df_record_form(entry, parsed["solid"])
                if form in ("solid", "empty"):
                    continue
                start, end = texture_probe.df_record_range(entry, parsed["solid"])
                if end > len(data):
                    raise ValueError("%s record %d ends at %d, past the %d-byte file" %
                                     (name, entry["record"], end, len(data)))
                frame0 = entry["frames"][0]
                rows[entry["record"]] = {
                    "form": form, "width": entry["width"], "height": entry["height"], "frames": entry["frame_count"],
                    "original": {"start": start, "end": end, "sha256": hashlib.sha256(data[start:end]).hexdigest()},
                    "frame0Sha256": hashlib.sha256(frame0).hexdigest(), "frame0ZeroPixels": frame0.count(0)}
            self.sprite_cache[archive] = rows
        return self.sprite_cache[archive]

    def sprites(self):
        """The "sprites" table of every placed drawable flat record (see the module notes), keyed TEXTURE.aaa#r."""
        table = {}
        for archive, record in sorted(self.placed_sprites):
            texture, reason = self.texture_record(archive, record)
            if texture is None:
                raise ValueError("TEXTURE.%03d#%d was placed as drawable but is not: %s" % (archive, record, reason))
            width, height, frames, scale_x, scale_y = texture
            row = self.sprite_rows(archive).get(record)
            if row is None or (row["width"], row["height"], row["frames"]) != (width, height, frames):
                raise ValueError("TEXTURE.%03d#%d: the texture oracle and the walker disagree on its header" %
                                 (archive, record))
            table["TEXTURE.%03d#%d" % (archive, record)] = dict(
                row, archive=archive, record=record, scaleX=scale_x, scaleY=scale_y, editor=archive == 199,
                quad=flat_quad(width, height, scale_x))
        return table

    def palette(self):
        """ART_PAL.COL as the gate-1c texture oracle reads it: the file's and its 768 RGB bytes' SHA-256."""
        with open(os.path.join(self.arena2, "ART_PAL.COL"), "rb") as handle:
            parsed = texture_probe.col_parse(handle.read(), "ART_PAL.COL")
        return {"name": "ART_PAL.COL", "sha256": parsed["sha256"], "plteSha256": parsed["plte_sha256"]}

    def dungeons(self):
        """Every dungeon record: (region, ordinal, name, record bytes, grid)."""
        found = []
        for region in range(len(REGION_NAMES)):
            offset, size = self.maps.get("MAPDITEM.%03d" % region, (0, 0))
            table = self.maps_data[offset:offset + size]
            if len(table) < 4:
                continue
            count = struct.unpack_from("<I", table, 0)[0]
            table_end = 4 + 8 * count
            for ordinal in range(count):
                start = table_end + struct.unpack_from("<I", table, 4 + 8 * ordinal)[0]
                doors = struct.unpack_from("<I", table, start)[0]
                header = start + 4 + 6 * doors
                name = c_string(table[header + 71:header + 103])
                used = struct.unpack_from("<H", table, header + 112 + 10)[0]
                slots = header + 112 + 17
                end = slots + 32 * 4
                grid = []
                for slot in range(used):
                    gx, gz = struct.unpack_from("<bb", table, slots + 4 * slot)
                    bits = struct.unpack_from("<H", table, slots + 4 * slot + 2)[0]
                    index = bits >> 11
                    block = None if index >= len(LETTERS) else "%s%07d.RDB" % (LETTERS[index], bits & 0x3FF)
                    grid.append({"slot": slot, "x": gx, "z": gz, "number": bits & 0x3FF, "index": index,
                                 "start": bool(bits & 0x400), "block": block})
                found.append((region, ordinal, name, table[start:end], grid))
        return found


def walk_block(install, name, record, grid, emit, matrices=True, in_dungeon=False):
    """Every object of one block placed at a grid cell; its matrices when matrices is set, emitted when emit is.
    in_dungeon says the cell is a MAPS.BSA grid entry (the grid deletion reads it); a block walked alone has none."""
    slots, objects, lists = parse_rdb(record, name)
    off_origin = in_dungeon and (grid[0] != 0 or grid[1] != 0)
    rows = []
    counts = {"models": 0, "modelsResolved": 0, "modelsPlaced": 0, "flats": 0, "flatsResolved": 0, "flatsPlaced": 0,
              "editorFlats": 0, "lights": 0, "actions": 0, "unloadedModels": 0, "unloadedFlats": 0,
              "unloadedLights": 0, "deletedModels": 0}
    for obj in objects:
        loaded = obj["loaded"]
        row = {"ordinal": obj["ordinal"], "list": obj["list"], "loaded": loaded, "offset": obj["offset"],
               "type": obj["type"], "position": [obj["x"], obj["y"], obj["z"]]}
        if obj["type"] == "model":
            counts["models"] += 1
            if not loaded:
                counts["unloadedModels"] += 1
            if obj["actionOffset"] > 0:
                counts["actions"] += 1
            slot = obj["slot"]
            text = slots[slot] if slot < REFERENCE_SLOTS else None
            model_id = int(text) if text is not None and text.isdigit() else None
            resolved = model_id is not None and model_id in install.mesh_ids
            deleted = off_origin and loaded and text is not None and atoi3(text) in DELETED_CLASSES
            placed = resolved and loaded and not deleted
            row.update(slot=slot, modelId=model_id, rotation=obj["rotation"], resolved=resolved, deleted=deleted,
                       placed=placed)
            if deleted:
                counts["deletedModels"] += 1
            if resolved:
                counts["modelsResolved"] += 1
            if placed:
                counts["modelsPlaced"] += 1
            if placed and matrices:
                computed = {reading: document_matrix(game_matrix(obj, grid, reading, True), reading)
                            for reading in MODEL_READINGS}
                row["controlDifference"] = {reading: max_difference(computed["true"], computed[reading])
                                            for reading in MODEL_READINGS[1:]}
                if emit:
                    row["matrix"] = computed
        elif obj["type"] == "flat":
            counts["flats"] += 1
            if not loaded:
                counts["unloadedFlats"] += 1
            texture, reason = install.texture_record(obj["archive"], obj["record"])
            drawn = texture is not None and flat_quad(texture[0], texture[1], texture[3])["factor"] != 0
            placed = drawn and loaded
            row.update(archive=obj["archive"], record=obj["record"], resolved=texture is not None, placed=placed,
                       editor=obj["archive"] == 199, reason=reason)
            if texture is not None:
                counts["flatsResolved"] += 1
                width, height, frames, scale_x, scale_y = texture
                row.update(width=width, height=height, frames=frames, scaleX=scale_x, scaleY=scale_y)
            if placed:
                counts["flatsPlaced"] += 1
                if obj["archive"] == 199:
                    counts["editorFlats"] += 1
            if placed and matrices:
                computed = {reading: flat_matrix(game_matrix(obj, grid, reading, False), reading)
                            for reading in MODEL_READINGS}
                row["controlDifference"] = {reading: max_difference(computed["true"], computed[reading])
                                            for reading in MODEL_READINGS[1:]}
                if emit:
                    row["matrix"] = computed
                    install.placed_sprites.add((obj["archive"], obj["record"]))
        else:
            counts["lights"] += 1
            if not loaded:
                counts["unloadedLights"] += 1
            row["radius"] = obj["radius"]
            if matrices:
                positions = {reading: light_position(obj, grid, reading) for reading in MODEL_READINGS}
                row["lightControlDifference"] = {reading: max_difference(positions["true"], positions[reading])
                                                 for reading in MODEL_READINGS[1:]}
                if emit:
                    row["documentPosition"] = positions
        rows.append(row)
    distinct = sorted(set(row["modelId"] for row in rows if row["type"] == "model" and row["placed"]))
    textures = sorted(set((row["archive"], row["record"]) for row in rows if row["type"] == "flat" and row["placed"]))
    return {"lists": lists, "objects": len(objects), "counts": counts, "distinctMeshes": distinct,
            "distinctFlatTextures": [list(item) for item in textures], "placements": rows}


def control_counts(rows, readings):
    return {reading: sum(1 for row in rows if "controlDifference" in row and row["controlDifference"][reading] > 1e-4)
            for reading in readings}


def light_control_counts(rows, readings):
    """Per reading, the lights whose document position it moves by more than 1e-4 (lights only)."""
    return {reading: sum(1 for row in rows if "lightControlDifference" in row and
                         row["lightControlDifference"][reading] > 1e-4)
            for reading in readings}


def block_entry(install, name, emit):
    entry, record = install.block_bytes(name)
    if record is None:
        raise SystemExit("no BLOCKS.BSA entry named " + name)
    walked = walk_block(install, entry, record, (0, 0), emit)
    return {"name": entry, "length": len(record), "sha256": hashlib.sha256(record).hexdigest(),
            "lists": walked["lists"], "objects": walked["objects"], "counts": walked["counts"],
            "distinctMeshes": len(walked["distinctMeshes"]), "distinctFlatTextures": len(walked["distinctFlatTextures"]),
            "controlDisagreements": control_counts(walked["placements"], BLOCK_READINGS),
            "lightControlDisagreements": light_control_counts(walked["placements"], BLOCK_READINGS),
            "placements": walked["placements"] if emit else []}


def dungeon_entry(install, dungeon, emit, census_cache=None):
    """One dungeon: its block grid and every placement (matrices unless census_cache is given)."""
    region, ordinal, name, record, grid = dungeon
    placements = []
    blocks = []
    meshes = set()
    textures = set()
    for cell in grid:
        block = cell["block"]
        if block is None:
            blocks.append(dict(cell, resolved=False))
            continue
        entry, data = install.block_bytes(block)
        if data is None:
            blocks.append(dict(cell, resolved=False))
            continue
        if census_cache is None:
            walked = walk_block(install, entry, data, (cell["x"], cell["z"]), emit, in_dungeon=True)
        else:
            # Without matrices a cell matters only through the grid deletion, which asks whether it is the origin.
            at_origin = cell["x"] == 0 and cell["z"] == 0
            key = (block, at_origin)
            if key not in census_cache:
                census_cache[key] = walk_block(install, entry, data, (cell["x"], cell["z"]), False, matrices=False,
                                               in_dungeon=True)
            walked = census_cache[key]
        meshes.update(walked["distinctMeshes"])
        textures.update(tuple(item) for item in walked["distinctFlatTextures"])
        blocks.append(dict(cell, resolved=True, objects=walked["objects"], counts=walked["counts"]))
        if census_cache is None:
            placements.extend(dict(row, blockSlot=cell["slot"]) for row in walked["placements"])
    totals = {}
    for cell in blocks:
        for key, value in cell.get("counts", {}).items():
            totals[key] = totals.get(key, 0) + value
    return {"region": region, "regionName": REGION_NAMES[region], "ordinal": ordinal, "name": name,
            "path": REGION_NAMES[region] + "/" + name, "recordLength": len(record),
            "sha256": hashlib.sha256(record).hexdigest(), "blocks": blocks, "counts": totals,
            "distinctMeshes": len(meshes), "distinctFlatTextures": len(textures),
            "controlDisagreements": control_counts(placements, MODEL_READINGS[1:]),
            "lightControlDisagreements": light_control_counts(placements, MODEL_READINGS[1:]),
            "placements": placements if emit else []}


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--arena2", required=True, help="the Daggerfall ARENA2 folder")
    parser.add_argument("--output", required=True, help="the JSON file to write (never overwritten)")
    parser.add_argument("--block", action="append", default=[], help="a BLOCKS.BSA RDB entry to walk (repeatable)")
    parser.add_argument("--all-blocks", action="store_true", help="walk every RDB entry of BLOCKS.BSA")
    parser.add_argument("--dungeon", action="append", default=[],
                        help="a dungeon to walk, as '<region>/<dungeon name>' (repeatable)")
    parser.add_argument("--dungeon-census", action="store_true",
                        help="count every dungeon (no matrices): blocks, placements, distinct meshes and flats")
    arguments = parser.parse_args(argv)
    if os.path.exists(arguments.output):
        parser.error(arguments.output + " exists; the oracle never overwrites a receipt")

    install = Install(arguments.arena2)
    names = list(arguments.block)
    if arguments.all_blocks:
        names = sorted(name for name in install.blocks if name.endswith(".RDB"))
    blocks = [block_entry(install, name, True) for name in names]
    all_dungeons = install.dungeons()
    by_path = {(REGION_NAMES[d[0]] + "/" + d[2]).lower(): d for d in all_dungeons}
    dungeons = []
    for path in arguments.dungeon:
        found = by_path.get(path.lower())
        if found is None:
            parser.error("no dungeon named " + path)
        dungeons.append(dungeon_entry(install, found, True))
    census = None
    if arguments.dungeon_census:
        cache = {}
        rows = [dungeon_entry(install, d, False, cache) for d in all_dungeons]
        census = {"dungeons": len(rows),
                  "paths": len(set(row["path"].lower() for row in rows)),
                  "maxBlocks": max(len(row["blocks"]) for row in rows),
                  "unresolvedBlocks": sum(1 for row in rows for cell in row["blocks"] if not cell["resolved"]),
                  "maxModels": max(row["counts"].get("models", 0) for row in rows),
                  "maxFlats": max(row["counts"].get("flats", 0) for row in rows),
                  "maxPlacements": max(row["counts"].get("modelsPlaced", 0) + row["counts"].get("flatsPlaced", 0)
                                       for row in rows),
                  "maxLights": max(row["counts"].get("lights", 0) for row in rows),
                  "maxDistinctMeshes": max(row["distinctMeshes"] for row in rows),
                  "maxDistinctFlatTextures": max(row["distinctFlatTextures"] for row in rows),
                  "maxRecordLength": max(row["recordLength"] for row in rows),
                  "unloadedModels": sum(row["counts"].get("unloadedModels", 0) for row in rows),
                  "unloadedFlats": sum(row["counts"].get("unloadedFlats", 0) for row in rows),
                  "deletedModels": sum(row["counts"].get("deletedModels", 0) for row in rows),
                  "dungeonsWithDeletedModels": sum(1 for row in rows if row["counts"].get("deletedModels", 0) > 0),
                  "largest": sorted(((row["counts"].get("modelsPlaced", 0) + row["counts"].get("flatsPlaced", 0),
                                      row["path"]) for row in rows), reverse=True)[:8]}
    summary = {
        "blocks": len(blocks),
        "blockObjects": sum(block["objects"] for block in blocks),
        "blockCounts": {key: sum(block["counts"][key] for block in blocks) for key in
                        ("models", "modelsResolved", "modelsPlaced", "flats", "flatsResolved", "flatsPlaced", "editorFlats",
                         "lights", "actions", "unloadedModels", "unloadedFlats", "unloadedLights", "deletedModels")},
        "blockControlDisagreements": {key: sum(block["controlDisagreements"][key] for block in blocks)
                                      for key in BLOCK_READINGS},
        "blockLightControlDisagreements": {key: sum(block["lightControlDisagreements"][key] for block in blocks)
                                           for key in BLOCK_READINGS},
        "dungeons": [{"path": d["path"], "blocks": len(d["blocks"]), "counts": d["counts"],
                      "controlDisagreements": d["controlDisagreements"],
                      "lightControlDisagreements": d["lightControlDisagreements"]} for d in dungeons],
        "dungeonCensus": census,
        "controlThreshold": 1e-4,
        "peakWorkingSetBytes": None,
    }
    sprites = install.sprites()
    palette = install.palette()
    summary["sprites"] = {"distinct": len(sprites),
                          "forms": {form: sum(1 for row in sprites.values() if row["form"] == form)
                                    for form in sorted(set(row["form"] for row in sprites.values()))},
                          "scaled": sum(1 for row in sprites.values() if row["scaleX"] != 0 or row["scaleY"] != 0),
                          "editor": sum(1 for row in sprites.values() if row["editor"])}
    summary["palette"] = palette
    summary["peakWorkingSetBytes"] = peak_working_set()
    with open(arguments.output, "x", encoding="utf-8", newline="\n") as handle:
        json.dump({"oracle": ORACLE, "summary": summary, "blocks": blocks, "dungeons": dungeons, "sprites": sprites,
                   "palette": palette}, handle)
    print(json.dumps(summary, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

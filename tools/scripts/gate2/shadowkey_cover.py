# SPDX-License-Identifier: 0BSD
"""Cut-2 Shadowkey cover tool: the checked-in cover manifest with SHA-256 pins, its verification, and the A-hop
expectations the Bucket-B tests compare BMT's ``ShadowkeyMeshModelReader`` and ``ShadowkeyZoneModelReader`` against.

Every byte this tool reads comes through the independent decoder of ``shadowkey_probe.py`` (same directory). Nothing
here reads, imports or consumes a result of BMT's C# code, so the expectations are a second decoding of the same bytes
(plan ``docs/design/cut2-shadowkey-reader-plan-20260928.md`` sections 3, 4, 8 and 9). The document rules restated
here (the UV vertex domain, the skin expansion, the clip keys, the terrain face rule, the placement matrix) are written
from the plan, not from the C# readers. Everything is LITTLE-endian (N-Gage, Symbian on ARM); clean room, no game code.

The zone terrain follows the game (read and emulated from 6R51.APP 2026-10-26 by an investigator and a binding
independent verifier, ``TestOutput/shadowkey-zone-textures-20261026``; ``docs/formats/shadowkey-6r51-zone-textures-20261026.md``):
interior cells only; per cell the steps toward each edge neighbour painted with the NEIGHBOUR's band slot, the floor
(.zcp byte 32), the ceiling underside (30) and the ceiling top (31); corners nudged by byte 35; generated texture
coordinates; each drawer triangle at the .zlu row of its centroid light (BMT's stated stand-in). ``terrain_faces`` and
``terrain_triangles`` restate that rule from the format document, not from BMT's ``ShadowkeyTileQuads`` or
``ShadowkeyZoneTerrain``; ``terrain_expectation`` digests it. Gate 2's hop A (``shadowkey_hop_a.py``) compares the
terrain meshes, the light-row variant images and the terrain native row of ``mesh dump`` with ``terrain_triangles``, and
its synthetic zone set (``shadowkey_gate2_synthetic.py``) is ``golden_zone``.

The skin rule follows the game (reverse-engineered from 6R51.APP 2026-10-12, an investigator and a binding independent
verifier, ``TestOutput/shadowkey-colorkey-re-20261012`` and its ``-verify-`` sibling): a pack record's skin is drawn
from the DISPLAYED texels, record word T + 4 + s*w*h + n where the stored texel n is word T + 3 + s*w*h + n (T the
texture header's skin-count word), i.e. the stored texel area read one word later, the final skin's last texel being the
sequence-count word; a displayed texel equal to 0x0F0F on all 16 bits is keyed (alpha 0). A .zsk sky is drawn by its own
drawer (reverse-engineered and independently verified 2026-10-12, ``TestOutput/shadowkey-sky-offset-re-20261012`` and
its ``-verify-`` sibling): it ignores the texture header and shows a fixed 256 x 256 window, texel (u, v) the word T + 4
+ 256 v + u (T the header's first word), i.e. the stored texels one word later on the counted header and two on the
uncounted one, run on into the sequence words, unkeyed; its texture coordinates are over 256 x 256. Zone textures are
not keyed: the palette declares no transparent index.

The placed composite follows the game (read and emulated from 6R51.APP 2026-10-27 by investigators and a binding
independent verifier, ``TestOutput/shadowkey-entity-composite-20261027``;
``docs/formats/shadowkey-6r51-entity-composite-20261027.md``): the mesh drawer draws record vertex v at
E (s v) + (x, (s16) z - 64, y) in (x, height, row), E = Ry(Angle2 + 0x8000) Rx(+Angle0) Rz(-Angle1), s = s16 scale /
256. In BMT's (x, row, height) that is the old proper map with the record's x MIRRORED, so every document shows a record
with x negated and each face's corners reversed (T0, T2, T1) (``drawn_positions``, ``drawn_triangles``) and the
placement matrix is proper (``placement_rotation``, written from the closed form in the format document, not from the C#
reader). The sky is the same composite with its yaw a quarter turn on, scale 2, lifted 270. An id-1 ``.ent`` row is the
camera start and a row whose id read signed is below 1 creates nothing: neither is composed. A mesh skin is point
sampled and both coordinates wrap at the WIDTH, so a skin shows min(w, h) rows (``shown_rows``).

The placements' script state follows the game (read and emulated from 6R51.APP 2026-10-27/28 by investigators and a
binding independent verifier, ``TestOutput/shadowkey-script-state-20261027``;
``docs/formats/shadowkey-6r51-script-state-20261028.md``): a created row (id above 1) loads its script only when the
field's character two before its end is '.', and its Init's last unconditional literals set the drawn state before the
first tick: SetScale REPLACES the .ent scale (s16), SetSkin picks the 0-based skin (past the record's skins: 0),
SetModel a resident slot, PlayAnimation the frame (its sequence's start). ``shadowkey_simkin.py`` (beside this file)
reads the scripts; the placement rotation is taken at the effective scale, the blocked count through the effective
frame's positions, and the expectation lists each row's state (``placements.state``) and the scripts' census rows.

Subcommands (one process at a time; every one is read-only over the Shadowkey application directory):

    manifest     --census <census dir> --out <manifest.json>
                 The exact MILP joint cover of the probe's ``cover`` (every value and every observed pair of values of
                 the cell dimensions plus every tag; fewest rows, then fewest bytes) over the census the probe wrote,
                 the edge rows, the eleven empty slots and thirteen tree files as decline controls, and the synthetic
                 controls. Every row is re-read from the tree, so its size and SHA-256 are pinned from the bytes, not
                 copied from the census. Writes the manifest (schema ``cut2-shadowkey-cover/1``) and a report beside it.
    verify       --manifest <manifest.json> --out <receipt dir>
                 Re-reads every pin (the pack, every slot, every zone file, every decline control); size and SHA-256
                 must match. The built-in control alters one SHA-256 digit and must be detected.
    expectations --manifest <manifest.json> --out <expectations.jsonl>
                 One JSON line per manifest row, keyed by SHA-256 (a slot's bytes, a zone's ``.zmp``, a control's
                 bytes): the probe verdicts, the header and section layout, the coverage census, the diagnostics, the
                 document shape and the SHA-256 of every typed array under the rules of ``DIGEST_RULES``; for a zone,
                 the terrain, palette, texture, sky and placement facts, with the legacy-map control.
    selfcheck    --out <receipt dir>
                 The rules on synthetic records and a synthetic zone: each control must change exactly what it
                 targets, and the golden digests the C# default suite pins are printed.

The root resolves exactly as ``RealAssetPaths.Travels.ShadowkeyRoot`` does (see ``shadowkey_probe.resolve_root``);
``--root`` overrides. Standard library plus numpy (and scipy for ``manifest``, through the probe's MILP).
"""

import argparse
import hashlib
import json
import math
import os
import struct
import sys
import zlib

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import shadowkey_probe as probe  # noqa: E402  (the independent decoder beside this file)
import shadowkey_simkin as simkin  # noqa: E402  (the script rules beside this file)

SCHEMA = "cut2-shadowkey-cover/1"
EXPECTATIONS_SCHEMA = "cut2-shadowkey-expectations/3"
PROBE_BYTES = probe.PROBE_BYTES
ROOT_TOKEN = ("<Sample>/Builds/The Elder Scrolls Travels - Shadowkey (2004-10-27, N-Gage - Final)/"
              "The Elder Scrolls Travels - Shadowkey/system/apps/6r51")
EMPTY_SHA256 = hashlib.sha256(b"").hexdigest()
QUARTER_TURN = 16384
TILE = 256

# The zone file families a zone row pins, in this order; ``.sta`` only where it exists.
ZONE_FAMILIES = (".zmp", ".zcp", ".zsk", ".ztx", ".zlu", ".zfg", ".ent", ".sur", ".zon", ".pth", ".stn", ".pal")

# The terrain face rule's wall directions: neighbor step, this cell's two corner slots on the shared edge, the
# neighbor's two slots for the same world corners (plan section 4.2; the corner order is the measured .zcp order,
# slot 0 = (x, y+1), 1 = (x+1, y+1), 2 = (x+1, y), 3 = (x, y)).
CORNER_OFFSETS = ((0, 1), (1, 1), (1, 0), (0, 0))
# The zone face rule's face kinds and terrain nodes, in their canonical code order (0..4 and 0..2).
FACE_KINDS = ("floor", "underside", "top", "riser", "downstand")
TERRAIN_NODES = ("main", "roofs", "skyLids")
NO_SURFACE = 0xFF
HIDDEN_FLAG, NEGATE_U_FLAG, NEGATE_V_FLAG, SCROLL_FLAGS = 0x20, 0x02, 0x01, 0xC0
SEE_THROUGH_FLAG, FLOOR_FROM_BELOW_FLAG = 0x08, 0x04
# .zcp byte 35: the half-tile nudge of the vertex at the cell's grid corner, (dx, drow) in mesh units.
NUDGES = {1: (128, 128), 2: (-128, 128), 3: (-128, -128), 4: (128, -128), 5: (128, 0), 6: (-128, 0), 7: (0, 128),
          8: (0, -128)}
# A face's front in the game frame (x, height, row): walls into the drawn cell, floors and tops up, undersides down.
WALL_FRONTS = {"east": (-1, 0, 0), "west": (1, 0, 0), "+row": (0, 0, -1), "-row": (0, 0, 1)}
MIN_LIGHT, MAX_LIGHT = 0x400, 0x3F00
# The columns of one placement row of a zone expectation: the first ten as in schema 1 (m00 and m01, the yaw-only
# entries, null on an unresolved placement), then the three columns schema 2 appends (2026-10-27): the two other angles,
# whether the row is composed (created and resolved) and the composite's nine float32 rotation entries (row-major, null
# unless composed). The translation is (rawX, rawY, s16(rawZ) - 64).
PLACEMENT_FIELDS = ["index", "slot", "resolved", "rawScale", "rawX", "rawY", "rawZ", "angle2", "m00", "m01", "angle0",
                    "angle1", "composed", "rotation"]
# Schema 3 (2026-10-28): the rotation is taken at the row's EFFECTIVE scale (its Init's SetScale literal, else the .ent's),
# and each row's script state is listed beside the rows, these fields per row (the 14 row columns are unchanged).
STATE_FIELDS = ["index", "created", "scriptStatus", "scriptPath", "slot", "skin", "rawScale", "frame", "hidden",
                "scaleExpression"]
PLACED_ORIGIN_DROP = 64
SKY_RAW_SCALE = 0x200
SKY_LIFT = 270

DIGEST_RULES = {
    "positions": "float32 little-endian x, y, z per vertex of the UV domain: vertex i is UV index i and its position "
                 "is frame 0 of the one record vertex every face corner using UV i names, x negated (the record as "
                 "6r51.app draws it; exact integers)",
    "texCoords": "float32 little-endian u, v per vertex: fl32(U) / fl32(256 x width), fl32(V) / fl32(256 x shown), "
                 "shown = min(width, height) (the rasterizers mask v with the width's mask), one correctly rounded "
                 "float32 division each; a sky's width and height are 256 whatever its header says (the drawer's "
                 "window)",
    "pointIndices": "int32 little-endian, the owner record vertex of every UV-domain vertex",
    "triangles": "int32 little-endian, the stored UV index triples of the faces in shown corner order (T0, T2, T1)",
    "targets": "float32 little-endian x, y, z, target-major: target f - 1 holds frame f of the owner vertex of every "
               "UV-domain vertex, x negated, for f = 1 .. frames - 1 (absent on a one-frame record)",
    "skins.original": "SHA-256 of the skin's DISPLAYED texel block (u16 0x0RGB little-endian, top row first): the "
                      "record's stored texel area followed by the sequence-count word, read from 2 bytes in, "
                      "w x h words per skin, i.e. word T + 4 + s x w x h + n (6R51.APP 0x10056F88/0x10056F8C), "
                      "cut to its first w x min(w, h) words (the rows the game shows); a sky: "
                      "its drawer's window, 65,536 words from word T + 4 whatever its header says (T the header's "
                      "first word; 0x10057938): the stored texels one word later on the counted header, two on the "
                      "uncounted one, run on into the sequence words",
    "skins.rgba": "uint8 R, G, B, A per displayed texel, top row first: each 4-bit channel times 17, A = 0 where the "
                  "texel is 0x0F0F on all 16 bits (the engine's mesh color key), else 255; a sky: its window's "
                  "texels, A = 255 (the sky span loop does not compare)",
    "clips.times": "float32 little-endian key times: fl32(256 i) / fl32(S) for i = 0 .. length (the last is the derived "
                   "final key), S the speed 6R51.APP starts the sequence at in 1/256 frame per second: 0xF00 for rate "
                   "10, else 15 x trunc(int16(rate) x 65536 / 2560) kept to 16 bits (0x100656FC..0x1006573C)",
    "clips.weights": "float32 little-endian, key-major one-hot weights over frames - 1 targets: key i < length selects "
                     "frame start + i, the final key repeats frame end - 1, frame 0 selects no target",
    "terrain.records": "one record per drawn triangle, 19 int32: node (0 main, 1 roofs, 2 sky lids), kind (0 floor, "
                       "1 underside, 2 top, 3 riser, 4 downstand), texture, row, then per vertex in document order "
                       "(the drawer triangle reversed) x, row, height (the nudged vertex, mesh units), U x 256, V x 256 "
                       "with U = u >> 7, V = 256 - (v >> 7) shifted by whole 256s so each triangle's smallest U and V "
                       "lie in [0, 256); the records sorted lexicographically by their SIGNED int32 values (not by "
                       "bytes), written little-endian and hashed with SHA-256",
    "terrain.variantDigest": "SHA-256 of the sorted distinct (texture, row) pairs of the drawn triangles, two "
                             "little-endian int32 each",
    "palette.entries": "uint8 R, G, B, 255 per entry of the 768-byte .pal; no transparent index (the .ztx "
                       "rasterizers store the light-table value with no compare, so magenta is drawn)",
    "textures.indices": "the 16,384 index bytes of a .ztx texture, top row first (the stored rows reversed)",
    "sky.*": "the sky payload read as a mesh record with its texture-header variant, digested as a slot",
    "placements.m00/m01": "the yaw-only first row x and y entries (float32): fl32(s cos t), fl32(s sin t) with "
                          "s = RawScale / 256 and t = -2 pi Angle2 / 65536 in binary64, exact on quarter turns (equal "
                          "to rotation[0], rotation[1] at Angle0 = Angle1 = 0)",
    "placements.rotation": "the composite's nine entries row-major (float32), the images of the mirrored record's x, y, "
                           "z: s (c1 c2 - s1 s0 s2, -c1 s2 - s1 s0 c2, s1 c0), s (-s1 c2 - c1 s0 s2, -c1 s0 c2 + s1 s2, "
                           "c1 c0), s (-c0 s2, -c0 c2, -s0), ck = cos(2 pi s16(Ak) / 65536), s = the row's effective "
                           "s16 scale / 256 (its Init's SetScale literal, else s16(RawScale)), each entry formed in "
                           "binary64 and rounded once, exact on quarter turns; translation (rawX, rawY, s16(rawZ) - 64); "
                           "null unless the row is composed",
    "placements.state": "per row (STATE_FIELDS): created (id above 1), the script status (NotLoaded, Loaded, Absent, "
                        "Unparsed), its normalized path, the effective slot, skin, s16 scale and frame, whether Init hides "
                        "it, and a non-literal SetScale's text",
    "blockedVertices": "the effective frame's positions (x negated) of every record vertex some face names, per composed placement, "
                       "through the float32 matrix in binary64 (x m11 + y m21 + z m31 + m41, then the y column), "
                       "landing in a blocked or off-grid cell (floor(q / 256)); legacy = the (x, z, y) map with +yaw "
                       "from the matrix's m11 and m12, rows (m11, -m12), (0, 0), (m12, m11)",
    "unusedVertices.positions": "int32 little-endian, for each frame, for each record vertex no face names (index "
                                "order), x, y, z as stored (absent when every vertex is used)",
    "header.signedVolumeX6": "sum of p . (q x r) over the faces with three distinct vertex indices, frame 0, stored "
                             "(v0, v1, v2) order, exact integers; closed = every directed edge once with its reverse "
                             "once, by index or with the vertices welded by position",
}


# --------------------------------------------------------------------------------------------------------------------
# Small helpers
# --------------------------------------------------------------------------------------------------------------------

def sha(data):
    return hashlib.sha256(data).hexdigest()


def f32_bytes(values):
    return np.asarray(values, dtype=np.float32).astype("<f4").tobytes()


def i32_bytes(values):
    return np.asarray(values, dtype=np.int64).astype("<i4").tobytes()


def f32_divide(numerators, denominator):
    """One correctly rounded float32 division per value (IEEE float32 on both operands)."""
    return (np.asarray(numerators, dtype=np.float32) / np.float32(denominator)).astype(np.float32)


def complete_for(size):
    """Shared's candidate helper sees EOF inside its 64 KiB budget only for a stream shorter than the budget."""
    return size < PROBE_BYTES


# --------------------------------------------------------------------------------------------------------------------
# Mesh document rules (plan section 3)
# --------------------------------------------------------------------------------------------------------------------

class DocumentError(ValueError):
    """A record the reader must refuse (a UV used by no face, or by two vertices)."""


def uv_owners(record):
    """The owner record vertex of every UV index, from the faces in stored order (plan decision D2)."""
    faces = record["faces"]
    owners = [None] * record["uv_count"]
    for face in range(record["face_count"]):
        corners = faces[6 * face:6 * face + 6]
        for k in range(3):
            vertex, uv = corners[k], corners[3 + k]
            if owners[uv] is None:
                owners[uv] = vertex
            elif owners[uv] != vertex:
                raise DocumentError(f"UV {uv} is used by vertices {owners[uv]} and {vertex}")
    for uv, owner in enumerate(owners):
        if owner is None:
            raise DocumentError(f"UV {uv} is used by no face")
    return owners


def frame_positions(record, frame, owners):
    """The owners' frame-``frame`` positions AS STORED (the native rows hold them so)."""
    vertices = record["vertices"]
    positions = record["positions"]
    values = []
    for owner in owners:
        base = 3 * (frame * vertices + owner)
        values.extend(positions[base:base + 3])
    return values


def drawn_positions(record, frame, owners):
    """The owners' frame-``frame`` positions as the documents show them: x negated (the module docstring)."""
    values = frame_positions(record, frame, owners)
    for k in range(0, len(values), 3):
        values[k] = -values[k]
    return values


def drawn_triangles(record):
    """The faces' UV index triples in shown corner order (T0, T2, T1)."""
    faces = record["faces"]
    return [faces[6 * f + 3 + k] for f in range(record["face_count"]) for k in (0, 2, 1)]


def shown_rows(width, height):
    """The rows of a skin the game shows: min(w, h) (the rasterizers mask v with the width's mask)."""
    return min(width, height)


def masked_width(width):
    """True for a width the drawer masks exactly: a power of two from 2 to 256."""
    return 2 <= width <= 256 and width & (width - 1) == 0


def texcoords(record, sky=False):
    """The UV-domain texture coordinates; a sky's are over the drawer's 256 x 256 window, not its header's sides; a
    pack record's V over its shown rows."""
    uvs = record["uvs"]
    width, height = (SKY_SIDE, SKY_SIDE) if sky else (record["width"], shown_rows(record["width"], record["height"]))
    u = f32_divide(uvs[0::2], 256 * width)
    v = f32_divide(uvs[1::2], 256 * height)
    out = np.empty(2 * len(u), dtype=np.float32)
    out[0::2] = u
    out[1::2] = v
    return out


def skin_rgba(block, keyed=False):
    """RGBA8 of a 0x0RGB block, each nibble x17; with ``keyed`` a texel equal to 0x0F0F (all 16 bits) gets A = 0."""
    texels = struct.unpack(f"<{len(block) // 2}H", block)
    out = bytearray()
    for texel in texels:
        alpha = 0 if keyed and texel == probe.MAGENTA_444 else 255
        out += bytes((((texel >> 8) & 15) * 17, ((texel >> 4) & 15) * 17, (texel & 15) * 17, alpha))
    return bytes(out)


def displayed_skin_blocks(record):
    """The blocks the game draws for a pack record's skins (the rule in the module docstring): the stored texel area
    followed by the sequence-count word, read from 2 bytes in, w x h words per skin. Written from the RE rule, not from
    the C# reader."""
    area = b"".join(record["skin_blocks"]) + struct.pack("<H", len(record["sequences"]))
    size = 2 * record["width"] * record["height"]
    return [area[2 + size * k:2 + size * (k + 1)] for k in range(record["skins"])]


def shown_skin_blocks(record):
    """The displayed blocks cut to the rows the game shows (w x min(w, h) words each)."""
    size = 2 * record["width"] * shown_rows(record["width"], record["height"])
    return [block[:size] for block in displayed_skin_blocks(record)]


SKY_SIDE = 256


def sky_window_block(record):
    """The block the game's sky drawer shows (the rule in the module docstring): 256 x 256 words from record word T + 4,
    T the texture header's first word, whatever the header declares; i.e. the stored texel area, the sequence-count
    word and the sequence words, read from one word in (counted header) or two (uncounted). Written from the RE rule,
    not from the C# reader. Raises ValueError when the payload ends before the window does."""
    stream = b"".join(record["skin_blocks"]) + struct.pack("<H", len(record["sequences"]))
    for sequence in record["sequences"]:
        stream += struct.pack("<3H", *sequence)
    shift = 2 if record["texture_header"] == "counted" else 4
    size = 2 * SKY_SIDE * SKY_SIDE
    if shift + size > len(stream):
        raise ValueError("the sky payload ends before the drawer's 256 x 256 window")
    return stream[shift:shift + size]


def skin_blocks_drawn(record, shape):
    """(blocks, keyed): the displayed blocks keyed for a pack record (standalone or placement), the drawer's window
    unkeyed for a sky."""
    if shape == "sky":
        return [sky_window_block(record)], False
    return shown_skin_blocks(record), True


def sequence_speed(rate):
    """The speed 6R51.APP starts a sequence at, in 1/256 frame per second (read 2026-12-18, 0x100656FC..0x1006573C):
    the rate is a signed 16-bit word; 10 takes 0xF00, any other r 15 x trunc(r x 65536 / 2560); the entity keeps the
    low 16 bits (a halfword at +0x80). Written from the disassembly notes, not from the C# reader."""
    signed = rate - 0x10000 if rate >= 0x8000 else rate
    if signed == 10:
        return 0xF00
    numerator = signed << 16
    steps = abs(numerator) // 2560 * (1 if numerator >= 0 else -1)
    return (15 * steps) & 0xFFFF


def clip_arrays(record, sequence):
    start, end, rate = sequence
    length = end - start
    targets = record["frames"] - 1
    times = f32_divide([256 * key for key in range(length + 1)], sequence_speed(rate))
    weights = np.zeros((length + 1) * targets, dtype=np.float32)
    for key in range(length + 1):
        frame = start + key if key < length else end - 1
        if frame > 0:
            weights[key * targets + frame - 1] = 1.0
    return times, weights


def is_humanoid(sequences):
    return len(sequences) >= 9 and tuple(tuple(s) for s in sequences) == probe.HUMANOID_TABLE[:len(sequences)]


def mesh_sections(record):
    """The record's section layout as (name, offset, length), the names the reader's header row reports."""
    offsets = record["offsets"]
    order = (("header", "header"), ("positions", "positions"), ("uvs", "uvs"), ("faces", "faces"),
             ("texture-header", "texture_header"), ("texels", "texels"), ("sequence-count", "sequence_count"),
             ("sequences", "sequences"))
    ends = [offsets[key] for _, key in order[1:]] + [offsets["end"]]
    return [[name, offsets[key], ends[k] - offsets[key]] for k, (name, key) in enumerate(order)]


def unused_vertices(record):
    """The record vertices no face names, in index order (plan section 3.2; review finding 3)."""
    faces = record["faces"]
    used = {faces[6 * f + k] for f in range(record["face_count"]) for k in range(3)}
    return [v for v in range(record["vertices"]) if v not in used]


def winding(record):
    """(closed, 6 x signed volume) of frame 0: the plan's measurement rule (section 0.2, winding 75 of 79)."""
    faces = record["faces"]
    positions = record["positions"]
    directed = {}
    welded = {}
    volume = 0
    for f in range(record["face_count"]):
        a, b, c = faces[6 * f:6 * f + 3]
        if len({a, b, c}) < 3:
            continue
        p, q, r = (tuple(positions[3 * v:3 * v + 3]) for v in (a, b, c))
        volume += (p[0] * (q[1] * r[2] - q[2] * r[1]) - p[1] * (q[0] * r[2] - q[2] * r[0])
                   + p[2] * (q[0] * r[1] - q[1] * r[0]))
        for edge in ((a, b), (b, c), (c, a)):
            directed[edge] = directed.get(edge, 0) + 1
        if len({p, q, r}) == 3:
            for edge in ((p, q), (q, r), (r, p)):
                welded[edge] = welded.get(edge, 0) + 1

    def closed(edges):
        return bool(edges) and all(n == 1 and edges.get((e[1], e[0])) == 1 for e, n in edges.items())

    return closed(directed) or closed(welded), volume


def mesh_coverage(record):
    rows = [["header", "Typed"]]
    rows += [[f"positions:{f}", "Typed"] for f in range(record["frames"])]
    if unused_vertices(record):
        rows.append(["unused-vertices", "NativeOnly"])
    rows += [["uvs", "Typed"], ["faces", "Typed"], ["texture-header", "Typed"]]
    for k in range(record["skins"]):
        rows.append([f"skin:{k}", "Typed"])
        if record["height"] > record["width"]:
            rows.append([f"skin:{k}:unshown-rows", "NativeOnly"])
    animated = record["frames"] > 1
    rows += [[f"sequence:{k}", "Typed" if animated else "NativeOnly"] for k in range(len(record["sequences"]))]
    return rows


def mesh_diagnostics(record, shape):
    codes = []
    if shape in ("placement", "sky"):
        return codes
    if record["skins"] > 1:
        codes.append("bmt.shadowkey.mesh.skin-selection")
    if record["frames"] > 1:
        codes.append("bmt.shadowkey.mesh.step-interpolation")
        if any(e - s > 1 and r == 1 for s, e, r in record["sequences"]):
            codes.append("bmt.shadowkey.mesh.rate-suspect")
    if is_humanoid(record["sequences"]):
        codes.append("bmt.shadowkey.mesh.actor-assembly")
    closed, volume = winding(record)
    if closed and volume < 0:
        codes.append("bmt.shadowkey.mesh.reversed-winding")
    width, height = record["width"], record["height"]
    if height > width:
        codes.append("bmt.shadowkey.mesh.rows-never-shown")
    elif width > height and any(v > 256 * height for v in record["uvs"][1::2]):
        codes.append("bmt.shadowkey.mesh.rows-past-skin")
    if not masked_width(width):
        codes.append("bmt.shadowkey.mesh.width-mask-unmodeled")
    return sorted(codes)


def mesh_expectation(record, shape="standalone"):
    """What the reader's document of one record must hold (plan section 3; the sky shape has no targets or clips)."""
    owners = uv_owners(record)
    uv_count = record["uv_count"]
    skins = record["skins"] if shape not in ("placement", "sky") else 1
    animated = record["frames"] > 1 and shape == "standalone"
    digests = {
        "positions": sha(f32_bytes(drawn_positions(record, 0, owners))),
        "texCoords": sha(texcoords(record, sky=shape == "sky").astype("<f4").tobytes()),
        "pointIndices": sha(i32_bytes(owners)),
        "pointCount": record["vertices"],
        "triangles": sha(i32_bytes(drawn_triangles(record))),
        "targets": None,
        "skins": [],
        "clips": [],
    }
    if animated:
        values = []
        for frame in range(1, record["frames"]):
            values.extend(drawn_positions(record, frame, owners))
        digests["targets"] = sha(f32_bytes(values))
        for index, sequence in enumerate(record["sequences"]):
            times, weights = clip_arrays(record, sequence)
            digests["clips"].append({
                "name": f"seq{index:02d}", "keys": len(times), "rate": sequence[2], "tracks": skins,
                "times": sha(times.astype("<f4").tobytes()), "weights": sha(weights.astype("<f4").tobytes()),
            })
    blocks, keyed = skin_blocks_drawn(record, shape)
    for block in blocks[:skins]:
        texels = struct.unpack(f"<{len(block) // 2}H", block)
        digests["skins"].append({"original": sha(block), "rgba": sha(skin_rgba(block, keyed)),
                                 "colors": len(set(texels))})
    unused = unused_vertices(record)
    stream = [record["positions"][3 * (frame * record["vertices"] + v) + k]
              for frame in range(record["frames"]) for v in unused for k in range(3)]
    digests["unusedVertices"] = {"indices": unused, "positions": sha(i32_bytes(stream)) if stream else None}
    closed, volume = winding(record)
    return {
        "header": {
            "frames": record["frames"], "vertices": record["vertices"], "uvCount": uv_count,
            "faceCount": record["face_count"], "skins": record["skins"], "width": record["width"],
            "height": record["height"],
            "textureHeader": "Counted" if record["texture_header"] == "counted" else "Uncounted",
            "sequences": [list(s) for s in record["sequences"]],
            "closed": closed, "signedVolumeX6": volume,
        },
        "sections": mesh_sections(record),
        "coverage": mesh_coverage(record) if shape == "standalone" else None,
        "document": {
            "nodes": skins, "meshes": skins, "layerSets": 0 if skins == 1 else skins,
            "animations": len(record["sequences"]) if animated else 0, "images": skins, "materials": skins,
            "targets": record["frames"] - 1 if animated else 0, "vertexCount": uv_count,
            "unrolledVertexCount": 3 * record["face_count"],
        },
        "digests": digests,
        "diagnostics": mesh_diagnostics(record, shape),
    }


# --------------------------------------------------------------------------------------------------------------------
# Zone document rules (plan section 4)
# --------------------------------------------------------------------------------------------------------------------

def zone_surfaces(data):
    """The .sur rows as (s0, s1, offU, offV, flags, drawn texture): the u and v shifts (a register shift by the byte,
    so 32..255 give 0), the s16 offsets, the flags, and byte 7 loaded signed and clamped to 0."""
    rows = []
    for row in probe.parse_sur(data):
        s0, s1, off_u, off_v, flags, texture = struct.unpack("<BBhhBb", bytes(row))
        rows.append((s0, s1, off_u, off_v, flags, max(texture, 0)))
    return rows


def terrain_faces(zmp, zcp, surfaces):
    """Every face record of the zone face rule, in the game's order: interior cells row by row, x fastest; per cell the
    east, west, +row and -row walls (a riser, then a downstand), the floor, the ceiling underside (open cells) and the
    ceiling top. Each is (kind, edge, cell, passed cell, surface, uv mode, corners), the corners (grid i, grid j, raw
    height) in the drawer's vertex order. The probe's record fields: slots = bytes 22..29, edges = 30..33, extra = the
    u16 at 34 (byte 35 its high byte)."""
    width, height, cells = zmp["width"], zmp["height"], zmp["cells"]

    def proto(x, y):
        return zcp[cells[y * width + x][3]]

    for y in range(1, height - 1):
        for x in range(1, width - 1):
            p = proto(x, y)
            f, c = p["floor"], p["ceiling"]
            n = proto(x + 1, y)
            nf, nc, slots = n["floor"], n["ceiling"], n["slots"]
            if slots[0] != NO_SURFACE:
                mode = 0 if surfaces[slots[0]][4] & NEGATE_U_FLAG else 1
                if f[2] < nf[3] or f[1] < nf[0]:
                    yield ("riser", "east", (x, y), (x + 1, y), slots[4], mode,
                           [(x + 1, y, nf[3]), (x + 1, y, f[2]), (x + 1, y + 1, f[1]), (x + 1, y + 1, nf[0])])
                if max(f[2], nc[3]) < c[2] or max(f[1], nc[0]) < c[1]:
                    yield ("downstand", "east", (x, y), (x + 1, y), slots[0], mode,
                           [(x + 1, y, c[2]), (x + 1, y, max(f[2], nc[3])), (x + 1, y + 1, max(f[1], nc[0])),
                            (x + 1, y + 1, c[1])])
            n = proto(x - 1, y)
            nf, nc, slots = n["floor"], n["ceiling"], n["slots"]
            if slots[1] != NO_SURFACE:
                mode = 1 if surfaces[slots[1]][4] & NEGATE_U_FLAG else 0
                if f[0] < nf[1] or f[3] < nf[2]:
                    yield ("riser", "west", (x, y), (x - 1, y), slots[5], mode,
                           [(x, y + 1, nf[1]), (x, y + 1, f[0]), (x, y, f[3]), (x, y, nf[2])])
                if max(f[0], nc[1]) < c[0] or max(f[3], nc[2]) < c[3]:
                    yield ("downstand", "west", (x, y), (x - 1, y), slots[1], mode,
                           [(x, y + 1, c[0]), (x, y + 1, max(f[0], nc[1])), (x, y, max(f[3], nc[2])), (x, y, c[3])])
            n = proto(x, y + 1)
            nf, nc, slots = n["floor"], n["ceiling"], n["slots"]
            if f[1] < nf[2] or f[0] < nf[3]:
                yield ("riser", "+row", (x, y), (x, y + 1), slots[6], 2,
                       [(x + 1, y + 1, nf[2]), (x + 1, y + 1, f[1]), (x, y + 1, f[0]), (x, y + 1, nf[3])])
            if max(f[1], nc[2]) < c[1] or max(f[0], nc[3]) < c[0]:
                yield ("downstand", "+row", (x, y), (x, y + 1), slots[2], 2,
                       [(x + 1, y + 1, c[1]), (x + 1, y + 1, max(f[1], nc[2])), (x, y + 1, max(f[0], nc[3])),
                        (x, y + 1, c[0])])
            n = proto(x, y - 1)
            nf, nc, slots = n["floor"], n["ceiling"], n["slots"]
            if f[3] < nf[0] or f[2] < nf[1]:
                yield ("riser", "-row", (x, y), (x, y - 1), slots[7], 3,
                       [(x, y, nf[0]), (x, y, f[3]), (x + 1, y, f[2]), (x + 1, y, nf[1])])
            if max(f[3], nc[0]) < c[3] or max(f[2], nc[1]) < c[2]:
                yield ("downstand", "-row", (x, y), (x, y - 1), slots[3], 3,
                       [(x, y, c[3]), (x, y, max(f[3], nc[0])), (x + 1, y, max(f[2], nc[1])), (x + 1, y, c[2])])
            edges = p["edges"]
            if not cells[y * width + x][0] & probe.BLOCKED_FLAG:
                yield ("floor", None, (x, y), (x, y), edges[2], 5,
                       [(x, y + 1, f[0]), (x + 1, y + 1, f[1]), (x + 1, y, f[2]), (x, y, f[3])])
                yield ("underside", None, (x, y), (x, y), edges[0], 4,
                       [(x, y, c[3]), (x + 1, y, c[2]), (x + 1, y + 1, c[1]), (x, y + 1, c[0])])
            yield ("top", None, (x, y), (x, y), edges[1], 4,
                   [(x, y + 1, c[0]), (x + 1, y + 1, c[1]), (x + 1, y, c[2]), (x, y, c[3])])


def _i32(value):
    value &= 0xFFFFFFFF
    return value - (1 << 32) if value & 0x80000000 else value


def _shift_left(value, amount):
    return 0 if amount >= 32 else _i32(value << amount)


def _cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def terrain_triangles(zmp, zcp, surfaces):
    """The terrain document of the zone face rule (``terrain_faces``) triangle by triangle, in the drawer's order: the
    faces and drawn triangles per node/kind, the folds, the edge-on and zero-area counts, every drawn triangle as its
    DIGEST_RULES record (node, kind, texture, row, then per vertex in document order x, row, height, U, V) in emission
    order, and the (texture, row) variants in first-use order (variant i is the terrain's material i and its image
    i after the .ztx base images). A face is drawn when its surface is a row without flag 0x20; a zero-area triangle is
    dropped; one wound against its face's front is dropped unless the game also draws that side (the walls of a
    flag-0x08 cell, the floor of a flag-0x04 cell); one edge-on to the front axis is kept. The light: each vertex the
    clamped light of its UN-nudged grid corner's cell, the row (L0 + L1 + L2) // 768 + k, k = (flags >> 4) & 3 of the
    passed cell. Hop A (``shadowkey_hop_a.py``) compares the terrain meshes of ``mesh dump`` with these records."""
    width, cells = zmp["width"], zmp["cells"]

    def cell(i, j):
        return cells[j * width + i]

    def drawable(s):
        return s != NO_SURFACE and s < len(surfaces) and not surfaces[s][4] & HIDDEN_FLAG

    faces, triangles, inverted_kept = {}, {}, {}
    kept = dropped = degenerate = edge_on = 0
    records, variants = [], {}
    for kind, edge, (x, y), passed, s, mode, corners in terrain_faces(zmp, zcp, surfaces):
        if not drawable(s):
            continue
        flags = cell(x, y)[0]
        node = 0
        if kind == "top" and not flags & probe.BLOCKED_FLAG:
            node = 1 if drawable(zcp[cell(x, y)[3]]["edges"][0]) else 2
        label = TERRAIN_NODES[node] + "/" + kind
        faces[label] = faces.get(label, 0) + 1
        s0, s1, off_u, off_v, sur_flags, texture = surfaces[s]
        k = (cell(*passed)[0] >> 4) & 3
        points, lights, uvs = [], [], []
        for i, j, h in corners:
            dx, dr = NUDGES.get(zcp[cell(i, j)[3]]["extra"] >> 8, (0, 0))
            px, pr = TILE * i + dx, TILE * j + dr
            points.append((px, h, pr))
            lights.append(min(max(cell(i, j)[2], MIN_LIGHT), MAX_LIGHT))
            a, b = {0: (pr, h), 1: (-pr, h), 2: (px, h), 3: (-px, h), 4: (px, pr), 5: (px, pr)}[mode]
            u = _shift_left(_i32(a + off_u), s0)
            v = _shift_left(_i32(b + off_v), s1)
            if sur_flags & NEGATE_U_FLAG:
                u = _i32(-u)
            if sur_flags & NEGATE_V_FLAG:
                v = _i32(-v)
            uvs.append((u >> 7, 256 - (v >> 7)))
        front = WALL_FRONTS[edge] if edge else ((0, -1, 0) if kind == "underside" else (0, 1, 0))
        for tri in ((0, 1, 2), (0, 2, 3)):
            pa, pb, pc = (points[n] for n in tri)
            normal = _cross(tuple(q - r for q, r in zip(pb, pa)), tuple(q - r for q, r in zip(pc, pa)))
            if normal == (0, 0, 0):
                degenerate += 1
                continue
            along = sum(q * r for q, r in zip(normal, front))
            if along < 0:
                if (edge and flags & SEE_THROUGH_FLAG) or (kind == "floor" and flags & FLOOR_FROM_BELOW_FLAG):
                    inverted_kept[kind] = inverted_kept.get(kind, 0) + 1
                else:
                    dropped += 1
                    continue
            elif along == 0:
                edge_on += 1
            row = sum(lights[n] for n in tri) // 768 + k
            variants.setdefault((texture, row), len(variants))
            kept += 1
            triangles[label] = triangles.get(label, 0) + 1
            order = (tri[2], tri[1], tri[0])
            us = [uvs[n][0] for n in order]
            vs = [uvs[n][1] for n in order]
            nu, nv = min(us) // 256, min(vs) // 256
            record = [node, FACE_KINDS.index(kind), texture, row]
            for m, n in enumerate(order):
                px, h, pr = points[n]
                record += [px, pr, h, us[m] - 256 * nu, vs[m] - 256 * nv]
            records.append(tuple(record))
    return {
        "faces": dict(sorted(faces.items())),
        "triangles": dict(sorted(triangles.items())),
        "kept": kept,
        "invertedDropped": dropped,
        "invertedKept": dict(sorted(inverted_kept.items())),
        "edgeOn": edge_on,
        "degenerate": degenerate,
        "records": records,
        "variants": list(variants),
    }


def terrain_expectation(zmp, zcp, surfaces):
    """The terrain of ``terrain_triangles`` as counts and digests: faces and drawn triangles per node/kind, the folds,
    the (texture, row) variants and their rows, and the canonical record and variant digests (DIGEST_RULES)."""
    terrain = terrain_triangles(zmp, zcp, surfaces)
    variants = sorted(terrain["variants"])
    rows = sorted(r for _, r in variants)
    return {
        "faces": terrain["faces"],
        "triangles": terrain["triangles"],
        "kept": terrain["kept"],
        "invertedDropped": terrain["invertedDropped"],
        "invertedKept": terrain["invertedKept"],
        "edgeOn": terrain["edgeOn"],
        "degenerate": terrain["degenerate"],
        "variants": len(variants),
        "rows": [rows[0], rows[-1]] if rows else None,
        "records": sha(b"".join(struct.pack("<19i", *r) for r in sorted(terrain["records"]))),
        "variantDigest": sha(b"".join(struct.pack("<2i", *p) for p in variants)),
    }


def placed_prototypes(zmp):
    """The prototypes a drawn face reads the heights of: those of the interior cells and of the border cells sharing an
    edge with one (an interior cell's walls read the neighbour's corners and band slots)."""
    width, height, cells = zmp["width"], zmp["height"], zmp["cells"]

    def interior(x, y):
        return 1 <= x <= width - 2 and 1 <= y <= height - 2

    placed = set()
    for y in range(height):
        for x in range(width):
            if interior(x, y) or interior(x - 1, y) or interior(x + 1, y) or interior(x, y - 1) or interior(x, y + 1):
                placed.add(cells[y * width + x][3])
    return placed


def placement_entries(angle, scale_raw):
    """(m00, m01) of the placement matrix as float32 values (see DIGEST_RULES)."""
    scale = scale_raw / 256.0
    if angle % QUARTER_TURN == 0:
        quarter = (-(angle // QUARTER_TURN)) % 4
        cosine, sine = ((1.0, 0.0), (0.0, 1.0), (-1.0, 0.0), (0.0, -1.0))[quarter]
    else:
        theta = -math.tau * angle / 65536.0
        cosine, sine = math.cos(theta), math.sin(theta)
    return float(np.float32(scale * cosine)), float(np.float32(scale * sine))


def s16(value):
    value &= 0xFFFF
    return value - 0x10000 if value & 0x8000 else value


def binary_turn(angle):
    """(cos, sin) of a binary angle read as s16 (65,536 a turn): exact on a quarter turn, binary64 otherwise."""
    a = s16(angle)
    if a % QUARTER_TURN == 0:
        return ((1.0, 0.0), (0.0, 1.0), (-1.0, 0.0), (0.0, -1.0))[(a // QUARTER_TURN) % 4]
    theta = math.tau * a / 65536.0
    return math.cos(theta), math.sin(theta)


def placement_rotation(a0, a1, a2, scale_raw):
    """The composite's nine float32 entries row-major (see DIGEST_RULES 'placements.rotation'), written from the closed
    form of docs/formats/shadowkey-6r51-entity-composite-20261027.md."""
    s = s16(scale_raw) / 256.0
    c0, s0 = binary_turn(a0)
    c1, s1 = binary_turn(a1)
    c2, s2 = binary_turn(a2)
    values = [s * (c1 * c2 - s1 * s0 * s2), s * (-c1 * s2 - s1 * s0 * c2), s * (s1 * c0),
              s * (-s1 * c2 - c1 * s0 * s2), s * (-c1 * s0 * c2 + s1 * s2), s * (c1 * c0),
              s * (-c0 * s2), s * (-c0 * c2), s * -s0]
    return [float(np.float32(v)) for v in values]


def sky_matrix():
    """The sky node's 16 row-major entries: the placement rule at Angle2 a quarter turn, scale 2, lifted 270."""
    r = placement_rotation(0, 0, QUARTER_TURN, SKY_RAW_SCALE)
    return [r[0], r[1], r[2], 0.0, r[3], r[4], r[5], 0.0, r[6], r[7], r[8], 0.0, 0.0, 0.0, float(SKY_LIFT), 1.0]


def matrix_rows(rotation, x, y, legacy=False):
    """The row-vector matrix rows (x column, y column only) the blocked count uses: [(m11, m12), (m21, m22),
    (m31, m32), (m41, m42)]. Legacy: (x, y, z) -> (x, z, y) and +yaw from m11 and m12, i.e. rows (m11, -m12), (0, 0),
    (m12, m11)."""
    if legacy:
        return [(rotation[0], -rotation[1]), (0.0, 0.0), (rotation[1], rotation[0]), (float(x), float(y))]
    return [(rotation[0], rotation[1]), (rotation[3], rotation[4]), (rotation[6], rotation[7]), (float(x), float(y))]


def blocked_count(points, rows, zmp):
    width, height, cells = zmp["width"], zmp["height"], zmp["cells"]
    count = 0
    for vx, vy, vz in points:
        qx = vx * rows[0][0] + vy * rows[1][0] + vz * rows[2][0] + rows[3][0]
        qy = vx * rows[0][1] + vy * rows[1][1] + vz * rows[2][1] + rows[3][1]
        ix, iy = math.floor(qx / TILE), math.floor(qy / TILE)
        if not (0 <= ix < width and 0 <= iy < height) or cells[iy * width + ix][0] & probe.BLOCKED_FLAG:
            count += 1
    return count


def script_index(root):
    """The script files below ``root`` by normalized relative path, the ordinal-first spelling of a key kept."""
    paths = []
    for directory, _, names in os.walk(root):
        for name in names:
            relative = os.path.relpath(os.path.join(directory, name), root)
            if simkin.loads_script(relative):
                paths.append(relative)
    index = {}
    for relative in sorted(paths):
        index.setdefault(simkin.normalize(relative), os.path.join(root, relative))
    return index


_SCRIPTS = {}


def parsed_script(index, key):
    """The parsed script of a normalized key (None when no file has it), parsed once per process."""
    path = index.get(key)
    if path is None:
        return None
    if path not in _SCRIPTS:
        _SCRIPTS[path] = simkin.parse(probe.read(path), key)
    return _SCRIPTS[path]


def placement_state(row, slot, resolved, zone_models, records, index):
    """One row's script state: (status, key, init, slot, skin, s16 scale, frame, resolved), the rules of the module
    docstring."""
    signed_id = row["entity"] - (1 << 32) if row["entity"] & 0x80000000 else row["entity"]
    status, key, init = "NotLoaded", None, None
    if signed_id > 1 and simkin.loads_script(row["script"]):
        key = simkin.normalize(row["script"])
        script = parsed_script(index, key)
        if script is None:
            status = "Absent"
        elif not script["parsed"]:
            status = "Unparsed"
        else:
            status = "Loaded"
            init = simkin.init_state(script)
    if init is not None and init["model"] is not None:
        model = init["model"]
        zone_row = zone_models[model] if 0 <= model < len(zone_models) else None
        if zone_row is not None and zone_row[4].lower() != "null.bin" and records.get(model) is not None:
            slot, resolved = model, True
    record = records.get(slot) if resolved and slot is not None else None
    skin = 0
    if init is not None and init["skin"] is not None and record is not None and init["skin"] < record["skins"]:
        skin = init["skin"]
    scale = init["scale"] if init is not None and init["scale"] is not None else s16(row["scale"])
    frame = 0
    if init is not None and init["play"] is not None and record is not None:
        sequence = init["play"]
        if 0 <= sequence < len(record["sequences"]) and record["sequences"][sequence][0] < record["frames"]:
            frame = record["sequences"][sequence][0]
    return status, key, init, slot, skin, scale, frame, resolved


def zone_expectation(root, stem, pack, records, entities, index=None):
    index = script_index(root) if index is None else index
    files = {}
    raw = {}
    inflated = {}
    for family in ZONE_FAMILIES + (".sta",):
        path = os.path.join(root, stem + family)
        if not os.path.isfile(path):
            continue
        data = probe.read(path)
        raw[family] = data
        if family in probe.COMPRESSED_FAMILIES:
            payload, _, error = probe.inflate_envelope(data)
            if error:
                raise probe.RecordError(f"{stem}{family}: {error}")
            inflated[family] = payload
    zmp = probe.parse_zmp(inflated[".zmp"])
    zcp = probe.parse_zcp(inflated[".zcp"])
    surfaces = zone_surfaces(raw[".sur"])
    terrain = terrain_expectation(zmp, zcp, surfaces)
    palette = raw[".pal"]
    zlu = inflated[".zlu"]
    zone_models = probe.parse_text_table(probe.read(os.path.join(root, stem + "_models.txt")))

    # No palette key: the game draws the magenta entry (the .zlu maps it to 0x0F0F) as a color in a zone texture.
    transparent = []
    entries = bytearray()
    for k in range(256):
        entries += palette[3 * k:3 * k + 3] + b"\xff"

    ztx = inflated[".ztx"]
    textures = []
    for n in range(ztx[0]):
        stored = ztx[1 + 16384 * n:1 + 16384 * (n + 1)]
        rows = [stored[128 * r:128 * (r + 1)] for r in range(128)]
        textures.append({"original": sha(stored), "indices": sha(b"".join(reversed(rows)))})

    sky_payload = inflated[".zsk"]
    variant = probe.sky_variant(sky_payload)
    sky_record = probe.parse_mesh(sky_payload, variant)
    sky = mesh_expectation(sky_record, "sky")
    sky["variant"] = variant

    placements = probe.parse_ent(raw[".ent"])
    rows = []
    resolved = 0
    composed = 0
    camera_starts = 0
    uncreated = 0
    unresolved = 0
    reflected = 0
    blocked_doc = 0
    blocked_legacy = 0
    animated = 0
    pitch_roll = 0
    placed_multi_skin = set()
    placed_magenta = set()
    placed_reversed = set()
    placed_tall = set()
    states = []
    loaded_scripts = set()
    tolerated_scripts = set()
    script_absent = script_unparsed = scale_unknown = hidden = 0
    for row_index, row in enumerate(placements):
        entity = entities.get(row["entity"])
        slot = int(entity[1]) if entity else None
        zone_row = zone_models[slot] if slot is not None and 0 <= slot < len(zone_models) else None
        record = records.get(slot) if slot is not None else None
        signed_id = row["entity"] - (1 << 32) if row["entity"] & 0x80000000 else row["entity"]
        a0, a1, a2 = row["angles"]
        chain_resolved = not (zone_row is None or zone_row[4].lower() == "null.bin" or record is None)
        status, key, init, state_slot, skin, scale, frame, state_resolved = placement_state(
            row, slot, chain_resolved, zone_models, records, index)
        hides = signed_id > 1 and init is not None and init["hidden"]
        states.append([row_index, 1 if signed_id > 1 else 0, status, key if status == "Loaded" else None,
                       state_slot if state_resolved else None, skin, scale, frame, 1 if hides else 0,
                       init["scaleExpr"] if init is not None else None])
        if status == "Loaded":
            loaded_scripts.add(key)
            if any(note.startswith(simkin.TOLERATED) for note in parsed_script(index, key)["notes"]):
                tolerated_scripts.add(key)
        script_absent += status == "Absent"
        script_unparsed += status == "Unparsed"
        if row["entity"] == 1:
            camera_starts += 1
        elif signed_id < 1:
            uncreated += 1
        if not chain_resolved:
            if signed_id > 1:
                unresolved += 1
            rows.append([row_index, slot, 0, row["scale"], row["x"], row["y"], row["z"], a2, None, None, a0, a1, 0, None])
            continue
        resolved += 1
        m00, m01 = placement_entries(a2, row["scale"])
        if signed_id <= 1:
            rows.append([row_index, slot, 1, row["scale"], row["x"], row["y"], row["z"], a2, m00, m01, a0, a1, 0, None])
            continue
        composed += 1
        slot = state_slot
        record = records.get(slot)
        if init is not None and init["scaleExpr"] is not None:
            scale_unknown += 1
        hidden += hides
        rotation = placement_rotation(a0, a1, a2, scale & 0xFFFF)
        rows.append([row_index, slot, 1, row["scale"], row["x"], row["y"], row["z"], a2, m00, m01, a0, a1, 1, rotation])
        if s16(a0) or s16(a1):
            pitch_roll += 1
        if scale < 0:
            reflected += 1
        if record["frames"] > 1:
            animated += 1
        if record["skins"] > 1:
            placed_multi_skin.add(slot)
        if record["height"] > record["width"]:
            placed_tall.add(slot)
        shown = shown_skin_blocks(record)[0]
        if probe.MAGENTA_444 in struct.unpack(f"<{len(shown) // 2}H", shown):
            placed_magenta.add(slot)
        closed, volume = winding(record)
        if closed and volume < 0:
            placed_reversed.add(slot)
        used = sorted({record["faces"][6 * f + k] for f in range(record["face_count"]) for k in range(3)})
        base = 3 * frame * record["vertices"]
        points = [(-record["positions"][base + 3 * v], record["positions"][base + 3 * v + 1],
                   record["positions"][base + 3 * v + 2]) for v in used]
        blocked_doc += blocked_count(points, matrix_rows(rotation, row["x"], row["y"]), zmp)
        blocked_legacy += blocked_count(points, matrix_rows(rotation, row["x"], row["y"], legacy=True), zmp)

    # Prototypes no drawn face reads the heights of (review finding 4; the interior-cell rule of 2026-10-26).
    unplaced = len(zcp) - len(placed_prototypes(zmp))
    coverage = [["zmp:header", "NativeOnly"], ["zmp:cells", "Typed"], ["zcp:heights", "Typed"]]
    if unplaced:
        coverage.append(["zcp:heights-unplaced", "NativeOnly"])
    coverage += [["zcp:bytes-33-34", "NativeOnly"], ["sur", "Typed"]]
    if any(row[4] & SCROLL_FLAGS for row in surfaces):
        coverage.append(["sur:scroll", "NativeOnly"])
    coverage += [[f"ztx:{n}", "Typed"] for n in range(ztx[0])]
    coverage += [["pal", "Typed"], ["zlu", "Typed"], ["zfg", "NativeOnly"], ["zsk", "Typed"]]
    coverage += [[f"ent:{r[0]}", "Typed" if r[12] else "NativeOnly"] for r in rows]
    coverage += [["zon", "NativeOnly"], ["pth", "NativeOnly"], ["stn", "NativeOnly"]]
    if ".sta" in raw:
        coverage.append(["sta", "NativeOnly"])
    coverage.append(["models-list", "Typed"])
    coverage += [[f"script:{key}", "Typed"] for key in sorted(loaded_scripts)]
    if loaded_scripts:
        coverage.append(["script-calls-outside-init", "NativeOnly"])

    diagnostics = {"bmt.shadowkey.zone.static-face-selection", "bmt.shadowkey.zone.view-terms-not-drawn"}
    if terrain["kept"]:
        diagnostics.add("bmt.shadowkey.zone.light-per-triangle")
    if terrain["degenerate"] or terrain["invertedDropped"] or terrain["invertedKept"]:
        diagnostics.add("bmt.shadowkey.zone.folded-triangles")
    diagnostics.update(sky["diagnostics"])
    if composed:
        diagnostics.add("bmt.shadowkey.zone.placement-composite")
    if camera_starts:
        diagnostics.add("bmt.shadowkey.zone.camera-start-rows")
    if uncreated:
        diagnostics.add("bmt.shadowkey.zone.uncreated-rows")
    if reflected:
        diagnostics.add("bmt.shadowkey.zone.reflected-placements")
    if animated:
        diagnostics.add("bmt.shadowkey.zone.static-placements")
    if variant == "uncounted":
        diagnostics.add("bmt.shadowkey.zone.sky-texture-header")
    if placed_multi_skin:
        diagnostics.add("bmt.shadowkey.zone.placed-skin-scripted")
    if scale_unknown:
        diagnostics.add("bmt.shadowkey.zone.script-scale-unknown")
    if script_absent:
        diagnostics.add("bmt.shadowkey.zone.script-absent")
    if tolerated_scripts:
        diagnostics.add("bmt.shadowkey.zone.script-tolerated")
    if script_unparsed:
        diagnostics.add("bmt.shadowkey.zone.script-unparsed")
    if hidden:
        diagnostics.add("bmt.shadowkey.zone.hidden-at-load")
    if placed_reversed:
        diagnostics.add("bmt.shadowkey.zone.placed-reversed-winding")
    if placed_tall:
        diagnostics.add("bmt.shadowkey.zone.placed-rows-never-shown")
    if unresolved:
        diagnostics.add("bmt.shadowkey.zone.placement-unresolved")

    zmp_bytes = raw[".zmp"]
    kind, confidence, text = probe.probe_zone(zmp_bytes[:PROBE_BYTES], len(zmp_bytes), complete_for(len(zmp_bytes)),
                                              stem + ".zmp")
    return {
        "stem": stem,
        "probe": {"kind": kind, "confidence": confidence, "complete": complete_for(len(zmp_bytes)),
                  "evidence": text if kind != "NotAModel" else None},
        "grid": {"name": zmp["name"], "author": zmp["author"], "description": zmp["description"],
                 "width": zmp["width"], "height": zmp["height"], "prototypes": len(zcp)},
        "terrain": terrain,
        "palette": {"original": sha(palette), "entries": sha(bytes(entries)), "transparent": transparent,
                    "zlu": sha(zlu)},
        "textures": textures,
        "sky": sky,
        "placements": {"count": len(placements), "resolved": resolved, "composed": composed,
                       "cameraStarts": camera_starts, "uncreated": uncreated, "animated": animated,
                       "pitchRoll": pitch_roll, "rowFields": PLACEMENT_FIELDS, "rows": rows,
                       "stateFields": STATE_FIELDS, "state": states, "scripts": sorted(loaded_scripts),
                       "toleratedScripts": sorted(tolerated_scripts)},
        "blockedVertices": {"document": blocked_doc, "legacy": blocked_legacy},
        "placedMultiSkinSlots": sorted(placed_multi_skin),
        "placedMagentaSlots": sorted(placed_magenta),
        "placedReversedSlots": sorted(placed_reversed),
        "placedTallSkinSlots": sorted(placed_tall),
        "unplacedPrototypes": unplaced,
        "coverage": coverage,
        "diagnostics": sorted(diagnostics),
    }


# --------------------------------------------------------------------------------------------------------------------
# Manifest
# --------------------------------------------------------------------------------------------------------------------

def entry_name(slot, name):
    return f"{slot:03d}_{name}"


def cell_text(dims):
    return "|".join(f"{key}={dims[key]}" for key in sorted(dims))


def manifest(root, census_dir, out):
    with open(os.path.join(census_dir, "pack-slots.json"), encoding="utf-8") as handle:
        pack_census = json.load(handle)
    with open(os.path.join(census_dir, "zones.json"), encoding="utf-8") as handle:
        zones = json.load(handle)
    with open(os.path.join(census_dir, "files.json"), encoding="utf-8") as handle:
        files = json.load(handle)
    pack = probe.load_pack(root)
    slots = [row for row in pack_census["slots"] if row["size"]]

    items, weights, seen = [], [], set()
    for row in slots:
        if row["sha256"] in seen:
            continue
        seen.add(row["sha256"])
        dims, tags = probe.slot_cells(row)
        items.append((row["slot"], probe.requirements_for(dims, tags)))
        weights.append(row["size"])
    chosen_slots, slot_status = probe.milp_cover(items, weights)
    covered = set()
    for key, reqs in items:
        if key in chosen_slots:
            covered |= reqs
    uncovered = sorted({r for _, reqs in items for r in reqs} - covered)

    zone_items, zone_weights = [], []
    for zone in zones:
        dims, tags = probe.zone_cells(zone)
        zone_items.append((zone["stem"], probe.requirements_for(dims, tags)))
        zone_weights.append(sum(f["size"] for f in zone["files"].values()))
    chosen_zones, zone_status = probe.milp_cover(zone_items, zone_weights)
    zone_covered = set()
    for key, reqs in zone_items:
        if key in chosen_zones:
            zone_covered |= reqs
    uncovered += sorted({r for _, reqs in zone_items for r in reqs} - zone_covered)

    by_slot = {row["slot"]: row for row in pack_census["slots"]}
    edges = {
        "smallest": min(slots, key=lambda r: r["size"])["slot"],
        "largest": max(slots, key=lambda r: r["size"])["slot"],
        "most-frames": max(slots, key=lambda r: r["frames"])["slot"],
        "most-skins": max(slots, key=lambda r: r["skins"])["slot"],
        "most-vertices": max(slots, key=lambda r: r["vertices"])["slot"],
        "most-faces": max(slots, key=lambda r: r["face_count"])["slot"],
        "widest-uv-wrap": max(slots, key=lambda r: max(r["facts"]["uv_texel_max"][0] / r["width"],
                                                       r["facts"]["uv_texel_max"][1] / r["height"]))["slot"],
        "most-sequences": max(slots, key=lambda r: (len(r["sequences"]), r["frames"]))["slot"],
        "largest-frame-delta": max(slots, key=lambda r: r["facts"]["max_frame_delta"])["slot"],
    }
    slot_rows = []
    order = list(chosen_slots) + [s for s in edges.values() if s not in chosen_slots]
    for slot in dict.fromkeys(order):
        census = by_slot[slot]
        data = probe.slot_bytes(pack, slot)
        dims, tags = probe.slot_cells(census)
        slot_rows.append({
            "role": "cover" if slot in chosen_slots else "edge",
            "name": f"slot {slot} {census['name']}",
            "slot": slot,
            "entry": entry_name(slot, census["name"]),
            "offset": pack["rows"][slot][0],
            "size": len(data),
            "sha256": sha(data),
            "alsoInSlots": census["duplicate_payload_slots"],
            "cell": cell_text(dims),
            "tags": sorted(tags),
            "edges": [label for label, s in edges.items() if s == slot],
        })

    zone_by_stem = {z["stem"]: z for z in zones}
    zone_edges = {
        "most-placements": max(zones, key=lambda z: z["placements"]["count"])["stem"],
        "fewest-placements": min(zones, key=lambda z: z["placements"]["count"])["stem"],
        "most-prototypes": max(zones, key=lambda z: z["prototypes"]["count"])["stem"],
        "fewest-prototypes": min(zones, key=lambda z: z["prototypes"]["count"])["stem"],
        "most-terrain": max(zones, key=lambda z: z["terrain"]["quads"])["stem"],
        "most-animated": max(zones, key=lambda z: z["placements"]["animated"])["stem"],
    }
    zone_rows = []
    zone_order = list(chosen_zones) + [s for s in zone_edges.values() if s not in chosen_zones]
    for stem in dict.fromkeys(zone_order):
        zone = zone_by_stem[stem]
        dims, tags = probe.zone_cells(zone)
        pins = {}
        for family in ZONE_FAMILIES + (".sta",):
            path = os.path.join(root, stem + family)
            if os.path.isfile(path):
                data = probe.read(path)
                pins[stem + family] = {"size": len(data), "sha256": sha(data)}
        models = probe.read(os.path.join(root, stem + "_models.txt"))
        pins[stem + "_models.txt"] = {"size": len(models), "sha256": sha(models)}
        zone_rows.append({
            "role": "cover" if stem in chosen_zones else "edge",
            "name": f"zone {stem}",
            "stem": stem,
            "sha256": pins[stem + ".zmp"]["sha256"],
            "size": pins[stem + ".zmp"]["size"],
            "cell": cell_text(dims),
            "tags": sorted(tags),
            "edges": [label for label, s in zone_edges.items() if s == stem],
            "files": pins,
        })

    declines = []
    for row in pack_census["slots"]:
        if not row["size"]:
            declines.append({"name": f"empty slot {row['slot']}", "kind": "empty-slot", "slot": row["slot"],
                             "entry": entry_name(row["slot"], row["name"]), "size": 0, "sha256": EMPTY_SHA256,
                             "expect": "NotAModel"})
    wanted = {".s": 1, ".wav": 1, ".ogg": 1, ".txt": 1, ".app": 1, ".zcp": 1, ".zsk": 1, ".ztx": 1, ".zlu": 1,
              ".zfg": 1, ".ent": 1, ".spr": 1, ".idx": 1}
    for f in sorted(files, key=lambda f: (f["extension"], f["size"], f["path"])):
        if wanted.get(f["extension"], 0) > 0 and f["size"] > 0:
            wanted[f["extension"]] -= 1
            data = probe.read(os.path.join(root, f["path"]))
            declines.append({"name": f"file {f['path']}", "kind": "file", "path": f["path"], "size": len(data),
                             "sha256": sha(data), "expect": "NotAModel",
                             "meshReason": f["mesh_reason"], "zoneReason": f["zone_reason"]})

    pins = {}
    for name in ("models.idx", "models.huge", "models.txt", "entities.txt"):
        data = probe.read(os.path.join(root, name))
        pins[name] = {"size": len(data), "sha256": sha(data)}
    document = {
        "schema": SCHEMA,
        "generator": "tools/scripts/gate2/shadowkey_cover.py manifest",
        "plan": "docs/design/cut2-shadowkey-reader-plan-20260928.md, section 9",
        "root": ROOT_TOKEN,
        "rule": "exact MILP joint cover over every value and every observed pair of values of the slot cells (frames, "
                "skins, texture, sequences) and zone cells (sky, painted, palette key, fog, grid) plus every tag; "
                "fewest rows, then fewest bytes; byte-identical slot payloads collapse to one representative; then "
                "the edge rows",
        "solver": {"slots": slot_status, "zones": zone_status},
        "uncoveredItems": uncovered,
        "pack": pins,
        "slots": slot_rows,
        "zones": zone_rows,
        "declineControls": declines,
        "syntheticControls": [
            "every truncation of a builder record is never Supported and Confirmed", "one trailing byte after the "
            "sequence table", "tag 6", "trailer 2", "coordinate count 3V + 1", "a face vertex index equal to the "
            "vertex count", "a face UV index equal to the UV count", "a sequence end past the frame count",
            "a zero sequence rate", "a .zmp whose declared length is one cell short", "a .zmp name field without a "
            "NUL", "an interior sky payload read with the counted header",
        ],
    }
    probe.write_json(out, document)
    report = [
        f"slot cover: {len(chosen_slots)} records over {slot_status['requirements']} requirements "
        f"({slot_status['stage1']}; {slot_status['stage2']})",
        f"  cover + edges: {len(slot_rows)} rows, {sum(r['size'] for r in slot_rows):,} bytes",
        f"zone cover: {len(chosen_zones)} zones over {zone_status['requirements']} requirements",
        f"  cover + edges: {len(zone_rows)} zones: {', '.join(r['stem'] for r in zone_rows)}",
        f"decline controls: {sum(1 for d in declines if d['kind'] == 'empty-slot')} empty slots, "
        f"{sum(1 for d in declines if d['kind'] == 'file')} tree files",
        f"uncovered items: {len(uncovered)}",
    ]
    report += [f"  {r['name']:32} {r['role']:5} {r['size']:7} {r['sha256'][:12]} {','.join(r['edges'])}"
               for r in slot_rows]
    report += [f"  {r['name']:32} {r['role']:5} {','.join(r['edges'])} {r['cell']}" for r in zone_rows]
    with open(os.path.splitext(out)[0] + "-report.txt", "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(report) + "\n")
    print("\n".join(report))


# --------------------------------------------------------------------------------------------------------------------
# Verify
# --------------------------------------------------------------------------------------------------------------------

def verify(root, manifest_path, out):
    with open(manifest_path, encoding="utf-8") as handle:
        document = json.load(handle)
    pack = probe.load_pack(root)
    failures = []
    checked = 0

    def check(label, data, pin):
        nonlocal checked
        checked += 1
        if len(data) != pin["size"] or sha(data) != pin["sha256"]:
            failures.append(label)

    for name, pin in document["pack"].items():
        check(name, probe.read(os.path.join(root, name)), pin)
    for row in document["slots"]:
        check(row["name"], probe.slot_bytes(pack, row["slot"]), row)
        if pack["rows"][row["slot"]][0] != row["offset"]:
            failures.append(row["name"] + " offset")
        for other in row["alsoInSlots"]:
            check(f"{row['name']} (slot {other})", probe.slot_bytes(pack, other), row)
    for row in document["zones"]:
        for name, pin in row["files"].items():
            check(name, probe.read(os.path.join(root, name)), pin)
    for row in document["declineControls"]:
        data = probe.slot_bytes(pack, row["slot"]) if row["kind"] == "empty-slot" else probe.read(
            os.path.join(root, row["path"]))
        check(row["name"], data, row)
    altered = dict(document["slots"][0])
    altered["sha256"] = ("1" if altered["sha256"][0] != "1" else "2") + altered["sha256"][1:]
    detected = sha(probe.slot_bytes(pack, altered["slot"])) != altered["sha256"]
    result = {"checked": checked, "failures": failures, "alteredDigitDetected": detected}
    probe.write_json(os.path.join(out, "verify.json"), result)
    print(json.dumps(result, indent=1))
    if failures or not detected:
        sys.exit(1)


# --------------------------------------------------------------------------------------------------------------------
# Expectations
# --------------------------------------------------------------------------------------------------------------------

def slot_expectation(pack, row):
    data = probe.slot_bytes(pack, row["slot"])
    kind, confidence, text = probe.probe_mesh(data[:PROBE_BYTES], len(data), complete_for(len(data)))
    record = probe.parse_mesh(data)
    result = mesh_expectation(record, "standalone")
    result["probe"] = {"kind": kind, "confidence": confidence, "complete": complete_for(len(data)),
                       "evidence": text if kind != "NotAModel" else None}
    return result


def decline_expectation(pack, root, row):
    data = probe.slot_bytes(pack, row["slot"]) if row["kind"] == "empty-slot" else probe.read(
        os.path.join(root, row["path"]))
    complete = complete_for(len(data))
    name = row.get("path") or row["entry"]
    mesh = probe.probe_mesh(data[:PROBE_BYTES], len(data), complete)
    zone = probe.probe_zone(data[:PROBE_BYTES], len(data), complete, name)
    return {"probe": {"kind": mesh[0], "confidence": mesh[1], "complete": complete,
                      "reason": mesh[2] if mesh[0] == "NotAModel" else None},
            "zoneProbe": {"kind": zone[0], "confidence": zone[1],
                          "reason": zone[2] if zone[0] == "NotAModel" else None}}


def expectations(root, manifest_path, out):
    with open(manifest_path, encoding="utf-8") as handle:
        document = json.load(handle)
    pack = probe.load_pack(root)
    records = {}
    for slot in range(pack["count"]):
        data = probe.slot_bytes(pack, slot)
        if data:
            records[slot] = probe.parse_mesh(data)
    entities = probe.load_entities(root)
    index = script_index(root)
    lines = [json.dumps({"schema": EXPECTATIONS_SCHEMA, "generator": "tools/scripts/gate2/shadowkey_cover.py "
                                                                     "expectations",
                         "rules": DIGEST_RULES}, sort_keys=False)]
    for row in document["slots"]:
        record = {"schema": EXPECTATIONS_SCHEMA, "kind": "slot", "name": row["name"], "sha256": row["sha256"],
                  "slot": row["slot"], "size": row["size"]}
        record.update(slot_expectation(pack, row))
        lines.append(json.dumps(record, separators=(",", ":")))
    for row in document["zones"]:
        record = {"schema": EXPECTATIONS_SCHEMA, "kind": "zone", "name": row["name"], "sha256": row["sha256"],
                  "size": row["size"]}
        record.update(zone_expectation(root, row["stem"], pack, records, entities, index))
        lines.append(json.dumps(record, separators=(",", ":")))
    for row in document["declineControls"]:
        if row["kind"] == "empty-slot" and row["slot"] != document["declineControls"][0]["slot"]:
            continue  # every empty slot has the same (empty) bytes; one record serves all eleven
        record = {"schema": EXPECTATIONS_SCHEMA, "kind": "decline", "name": row["name"], "sha256": row["sha256"],
                  "size": row["size"]}
        record.update(decline_expectation(pack, root, row))
        lines.append(json.dumps(record, separators=(",", ":")))
    with open(out, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(lines) + "\n")
    print(f"{out}: {len(lines) - 1} records")


# --------------------------------------------------------------------------------------------------------------------
# Self-check and the golden synthetic records the C# default suite pins
# --------------------------------------------------------------------------------------------------------------------

GOLDEN_FRAME0 = [0, 0, 0, 256, 0, 0, 256, 512, 0, 0, 512, -128]
GOLDEN_OFFSET = (3, -7, 11)
GOLDEN_UVS = [0, 0, 512, 0, 512, 512, 0, 512, 1024, 256]
GOLDEN_FACES = [0, 1, 2, 0, 1, 2, 0, 2, 3, 4, 2, 3]
GOLDEN_SKIN0 = [0x0F00, 0x00F0, 0x000F, 0x0F0F]
GOLDEN_SKIN1 = [0x0123, 0x0456, 0x0789, 0x0ABC]


def golden_animated():
    """Two frames, four vertices, five UVs (vertex 0 owns UVs 0 and 4), two faces, two 2x2 skins (the first holds
    magenta), sequences (0, 1, 10) and (1, 2, 3). The C# builder writes the same bytes (its test pins this SHA-256)."""
    frame1 = [value + GOLDEN_OFFSET[k % 3] for k, value in enumerate(GOLDEN_FRAME0)]
    return probe.build_mesh(2, GOLDEN_FRAME0 + frame1, GOLDEN_UVS, GOLDEN_FACES, skins=2, width=2, height=2,
                            texels=GOLDEN_SKIN0 + GOLDEN_SKIN1, sequences=[(0, 1, 10), (1, 2, 3)])


def golden_static():
    """One frame of the same geometry, one 2x2 skin without magenta, the static sequence (0, 1, 1)."""
    return probe.build_mesh(1, GOLDEN_FRAME0, GOLDEN_UVS, GOLDEN_FACES, skins=1, width=2, height=2,
                            texels=GOLDEN_SKIN1, sequences=[(0, 1, 1)])


def golden_zone():
    """A 5 x 4 grid, interior cells (1..3, 1..2) inside a border ring (the face rule draws interior cells only), the
    fields the C# builder writes for ShadowkeyTileQuadsTests.GoldenZone: (1, 1) flat P0 (light 0, clamped); (2, 1) the
    slope P1 (floor 0, 64, 128, 0; underside 0xFF, top 1); (3, 1) blocked P3 (floor 0x80, ceiling 0x200, top 1); (1, 2)
    the slope with k = 2 (flags 0x20); (2, 2) flat; (3, 2) the raised P2 (floor 0x100, ceiling 0x300, top 4 = hidden,
    nudge 1); border P0 but the raised (2, 0) and (0, 2). P1..P3 band slots: downstands 2, risers 3; P0 none. Lights
    0x400 + 0x100 (x + 2 y), cell (1, 1) 0 and (4, 3) 0x4000. Surfaces (s0, s1, offU, offV, flags, texture): (1, 1, 0,
    0, 0, 0), (2, 2, 32, -16, 0, 1), (3, 3, 0, 0, 0x02, 0), (4, 4, 100, -60, 0x01, 1), (1, 1, 0, 0, 0x20, 0)."""
    protos = [0, 0, 2, 0, 0, 0, 0, 1, 3, 0, 2, 1, 0, 2, 0, 0, 0, 0, 0, 0]
    flags = [0] * 20
    flags[8] = probe.BLOCKED_FLAG
    flags[11] = 0x20
    lights = [0x400 + 0x100 * (x + 2 * y) for y in range(4) for x in range(5)]
    lights[6] = 0
    lights[19] = 0x4000
    zmp = {"width": 5, "height": 4, "cells": [(flags[n], 0, lights[n], protos[n]) for n in range(20)]}
    none, bands = (NO_SURFACE,) * 8, (2, 2, 2, 2, 3, 3, 3, 3)

    def record(floor, ceiling, slots, underside, top, nudge=0):
        return {"floor": floor, "ceiling": ceiling, "slots": slots, "edges": (underside, top, 0, 0),
                "extra": 7 | nudge << 8}

    zcp = [
        record((0, 0, 0, 0), (0x0400,) * 4, none, 1, 0),
        record((0, 64, 128, 0), (0x0400,) * 4, bands, NO_SURFACE, 1),
        record((0x0100,) * 4, (0x0300,) * 4, bands, 1, 4, nudge=1),
        record((0x0080,) * 4, (0x0200,) * 4, bands, 1, 1),
    ]
    surfaces = [(1, 1, 0, 0, 0, 0), (2, 2, 32, -16, 0, 1), (3, 3, 0, 0, NEGATE_U_FLAG, 0),
                (4, 4, 100, -60, NEGATE_V_FLAG, 1), (1, 1, 0, 0, HIDDEN_FLAG, 0)]
    return zmp, zcp, surfaces


def selfcheck(out):
    checks = []

    def check(name, condition):
        checks.append({"check": name, "passed": bool(condition)})

    animated = probe.parse_mesh(golden_animated())
    static = probe.parse_mesh(golden_static())
    owners = uv_owners(animated)
    check("the UV domain splits vertex 0 over UVs 0 and 4", owners == [0, 1, 2, 3, 0])
    expectation = mesh_expectation(animated)
    check("animated golden: 5 vertices, 1 target, 2 clips of 2 keys",
          expectation["document"]["vertexCount"] == 5 and expectation["document"]["targets"] == 1 and
          [c["keys"] for c in expectation["digests"]["clips"]] == [2, 2])
    check("animated golden: two skins in an exclusive group, each its own node",
          expectation["document"]["layerSets"] == 2 and expectation["document"]["nodes"] == 2)
    check("animated golden: one track per skin node per clip (SA-K3)",
          [c["tracks"] for c in expectation["digests"]["clips"]] == [2, 2])
    check("animated golden diagnostics", expectation["diagnostics"] == [
        "bmt.shadowkey.mesh.skin-selection", "bmt.shadowkey.mesh.step-interpolation"])
    # The displayed texels: one word past the stored ones, across skins, the last one the sequence-count word.
    shown = [list(struct.unpack("<4H", b)) for b in displayed_skin_blocks(animated)]
    check("animated golden displayed skin 0 is stored 1..3 then skin 1's first texel",
          shown[0] == GOLDEN_SKIN0[1:] + GOLDEN_SKIN1[:1])
    check("animated golden displayed skin 1 ends on the sequence-count word 2", shown[1] == GOLDEN_SKIN1[1:] + [2])
    check("static golden displayed skin ends on the sequence-count word 1",
          list(struct.unpack("<4H", displayed_skin_blocks(static)[0])) == GOLDEN_SKIN1[1:] + [1])
    rgba = skin_rgba(displayed_skin_blocks(animated)[0], keyed=True)
    check("the key 0x0F0F (displayed texel 2) has alpha 0, the rest 255", list(rgba[3::4]) == [255, 255, 0, 255])
    near = struct.pack("<4H", 0x0F0E, 0x1F0F, 0x0E0F, 0x8F0F)
    check("near misses of the key stay opaque", list(skin_rgba(near, keyed=True)[3::4]) == [255, 255, 255, 255])
    check("the stored reading is the control: it keys texel 3, not texel 2",
          list(skin_rgba(animated["skin_blocks"][0], keyed=True)[3::4]) == [255, 255, 255, 0])
    # Control: a UV owned by two vertices must be refused.
    shared = probe.build_mesh(1, GOLDEN_FRAME0, GOLDEN_UVS, [0, 1, 2, 0, 1, 2, 0, 2, 3, 1, 2, 3], width=2, height=2,
                              texels=GOLDEN_SKIN1, sequences=[(0, 1, 1)])
    try:
        uv_owners(probe.parse_mesh(shared))
        check("a UV owned by two vertices is refused", False)
    except DocumentError:
        check("a UV owned by two vertices is refused", True)
    # Winding: a closed tetrahedron wound outward is positive; wound inward it is negative and diagnosed; the open
    # golden record is not closed (review finding 5).
    tetra = [0, 0, 0, 256, 0, 0, 0, 256, 0, 0, 0, 256]
    outward = [0, 2, 1, 0, 2, 1, 0, 1, 3, 0, 1, 3, 0, 3, 2, 0, 3, 2, 1, 2, 3, 1, 2, 3]
    inward = [0, 1, 2, 0, 1, 2, 0, 3, 1, 0, 3, 1, 0, 2, 3, 0, 2, 3, 1, 3, 2, 1, 3, 2]
    tetra_uvs = [0, 0, 512, 0, 0, 512, 512, 512]
    out_record = probe.parse_mesh(probe.build_mesh(1, tetra, tetra_uvs, outward, width=2, height=2,
                                                   texels=GOLDEN_SKIN1, sequences=[(0, 1, 1)]))
    in_record = probe.parse_mesh(probe.build_mesh(1, tetra, tetra_uvs, inward, width=2, height=2,
                                                  texels=GOLDEN_SKIN1, sequences=[(0, 1, 1)]))
    check("an outward tetrahedron is closed with 6V = 256^3", winding(out_record) == (True, 16777216))
    check("an inward tetrahedron is closed with 6V = -256^3 and diagnosed",
          winding(in_record) == (True, -16777216) and
          "bmt.shadowkey.mesh.reversed-winding" in mesh_diagnostics(in_record, "standalone"))
    check("the open golden record is not closed", not winding(static)[0])
    # Unused vertices: a fifth vertex no face names gets its own NativeOnly census element (review finding 3).
    extra = probe.parse_mesh(probe.build_mesh(2, GOLDEN_FRAME0 + [9, 8, 7] + [v + GOLDEN_OFFSET[k % 3] for k, v in
                                                                             enumerate(GOLDEN_FRAME0)] + [19, 18, 17],
                                              GOLDEN_UVS, GOLDEN_FACES, width=2, height=2, texels=GOLDEN_SKIN1,
                                              sequences=[(0, 2, 5)]))
    check("an unused vertex is its own NativeOnly element",
          ["unused-vertices", "NativeOnly"] in mesh_coverage(extra) and unused_vertices(extra) == [4] and
          mesh_expectation(extra)["digests"]["unusedVertices"]["positions"] == sha(i32_bytes([9, 8, 7, 19, 18, 17])))
    check("a record with every vertex used has no such element", unused_vertices(animated) == [])
    # Control: the unrolled corner domain has 6 vertices, not the UV domain's 5.
    check("the unrolled domain differs from the UV domain", expectation["document"]["unrolledVertexCount"] == 6)
    # Control: x16 instead of x17 changes the RGBA digest.
    block = animated["skin_blocks"][0]
    x16 = bytearray()
    for texel in struct.unpack("<4H", block):
        x16 += bytes((((texel >> 8) & 15) * 16, ((texel >> 4) & 15) * 16, (texel & 15) * 16, 255))
    check("x16 expansion changes the skin digest", sha(bytes(x16)) != expectation["digests"]["skins"][0]["rgba"])
    # Clip keys: seq01 selects target 0 (frame 1) at both keys; seq00 selects none.
    times, weights = clip_arrays(animated, (1, 2, 3))
    check("seq01 keys 0 and 256/1140 (rate 3 starts at speed 0x474), one-hot on target 0",
          list(times) == [np.float32(0), np.float32(256) / np.float32(1140)] and list(weights) == [1.0, 1.0])
    check("the old reading (fps = rate, 1/3 s) is the control", times[1] != np.float32(1) / np.float32(3))
    check("speeds: rate 1 is 375, 3 is 1140, 10 is 0xF00, 29 is 11130, 0 is 0, 2560 wraps to 0, -1 is 65161",
          [sequence_speed(r) for r in (1, 3, 10, 29, 0, 2560, 0xFFFF)] == [375, 1140, 0xF00, 11130, 0, 0, 65161])
    times, weights = clip_arrays(animated, (0, 1, 10))
    check("seq00 keys 0 and 0.1, no target", list(weights) == [0.0, 0.0])

    # The sky window (the module docstring): 256 x 256 words from word T + 4 whatever the header says. Counted header
    # (4, 128, 128): shown n = stored n + 1, the last the sequence-count word. Uncounted (512, 128): shown n = stored
    # n + 2, then the sequence-count word and the first sequence's start. Controls: the stored reading, the one-word
    # shift on the uncounted header, the header's sides for the texture coordinates, a payload one word short.
    ramp = [0x0100 + k % 200 for k in range(65536)]
    counted_sky = probe.parse_mesh(probe.build_mesh(1, GOLDEN_FRAME0, GOLDEN_UVS, GOLDEN_FACES, skins=4, width=128,
                                                    height=128, texels=ramp, sequences=[(0, 1, 1), (0, 1, 2)]))
    shown = list(struct.unpack("<65536H", sky_window_block(counted_sky)))
    check("a counted sky shows stored texel n + 1, then the sequence-count word", shown == ramp[1:] + [2])
    check("a counted sky's window is not its stored texels", shown != ramp)
    frame1 = [value + GOLDEN_OFFSET[k % 3] for k, value in enumerate(GOLDEN_FRAME0)]
    uncounted_sky = probe.parse_mesh(probe.build_mesh(2, GOLDEN_FRAME0 + frame1, GOLDEN_UVS, GOLDEN_FACES, width=512,
                                                      height=128, texels=ramp,
                                                      sequences=[(1, 2, 5), (0, 1, 3), (0, 2, 4)],
                                                      texture_header="uncounted"), "uncounted")
    shown = list(struct.unpack("<65536H", sky_window_block(uncounted_sky)))
    check("an uncounted sky shows stored texel n + 2, then the sequence count 3 and the first start 1",
          shown == ramp[2:] + [3, 1])
    check("the one-word shift is not the uncounted window", shown[:65535] != ramp[1:])
    sky_expectation = mesh_expectation(counted_sky, "sky")
    check("a sky is one unkeyed image of its window, texture coordinates over 256 x 256",
          sky_expectation["document"]["images"] == 1 and
          sky_expectation["digests"]["skins"][0]["original"] == sha(sky_window_block(counted_sky)) and
          sky_expectation["digests"]["skins"][0]["rgba"] == sha(skin_rgba(sky_window_block(counted_sky))) and
          sky_expectation["digests"]["texCoords"] == sha(texcoords(counted_sky, sky=True).astype("<f4").tobytes()) and
          sky_expectation["digests"]["texCoords"] != sha(texcoords(counted_sky).astype("<f4").tobytes()))
    keyed_sky = list(ramp)
    keyed_sky[1] = probe.MAGENTA_444
    keyed_record = probe.parse_mesh(probe.build_mesh(1, GOLDEN_FRAME0, GOLDEN_UVS, GOLDEN_FACES, width=256,
                                                     height=256, texels=keyed_sky, sequences=[(0, 1, 1)]))
    check("a sky's 0x0F0F is drawn opaque (window texel 0)",
          mesh_expectation(keyed_record, "sky")["digests"]["skins"][0]["rgba"] ==
          sha(skin_rgba(sky_window_block(keyed_record))) and skin_rgba(sky_window_block(keyed_record))[:4] ==
          bytes((255, 0, 255, 255)))
    short = probe.parse_mesh(probe.build_mesh(1, GOLDEN_FRAME0, GOLDEN_UVS, GOLDEN_FACES, width=256, height=256,
                                              texels=ramp, sequences=[], texture_header="uncounted"), "uncounted")
    exact = probe.parse_mesh(probe.build_mesh(1, GOLDEN_FRAME0, GOLDEN_UVS, GOLDEN_FACES, width=256, height=256,
                                              texels=ramp, sequences=[]))
    try:
        sky_window_block(short)
        check("an uncounted sky one word short of the window is refused", False)
    except ValueError:
        check("an uncounted sky one word short of the window is refused", True)
    check("a counted sky ending on the window's last word fits", len(sky_window_block(exact)) == 131072)

    # Placement entries: exact on quarter turns, the yaw sign negated.
    check("angle 0 is the identity rotation", placement_entries(0, 256) == (1.0, 0.0))
    check("a quarter turn (16384) gives cos 0, sin -1", placement_entries(16384, 256) == (0.0, -1.0))
    check("a half turn gives cos -1", placement_entries(-32768, 512) == (-2.0, 0.0))
    m00, m01 = placement_entries(8192, 256)
    check("an eighth turn is rounded once", m00 == float(np.float32(math.cos(-math.pi / 4))) and
          m01 == float(np.float32(math.sin(-math.pi / 4))))
    check("the +yaw control differs", placement_entries(-16384, 256) != placement_entries(16384, 256))

    # The placed composite (2026-10-27): quarter turns exact, the RE's crafted case, the sky, the mirror and the shown rows.
    check("the composite at Angle0 0x4000 is [1 0 0] [0 -1 0] [0 0 -1]",
          placement_rotation(0x4000, 0, 0, 256) == [1.0, 0.0, 0.0, 0.0, -1.0, 0.0, 0.0, 0.0, -1.0])
    check("the composite at Angle1 0x4000 is [0 0 1] [-1 0 0] [0 -1 0]",
          placement_rotation(0, 0x4000, 0, 256) == [0.0, 0.0, 1.0, -1.0, 0.0, 0.0, 0.0, -1.0, 0.0])
    crafted = placement_rotation(0x1000, 0x2000, 0x3000, 256)
    check("the crafted case (0x1000, 0x2000, 0x3000) is the closed form within 1e-6",
          max(abs(a - b) for a, b in zip(crafted, [0.020598, -0.756835, 0.653281, -0.520598, 0.549728, 0.653281,
                                                   -0.853553, -0.353553, -0.382683])) < 1e-6)
    check("Angle0 and Angle1 swapped is the near miss",
          max(abs(a - b) for a, b in zip(placement_rotation(0x2000, 0x1000, 0x3000, 256), crafted)) > 0.1)
    check("at Angle0 = Angle1 = 0 the composite's first row is the yaw-only entries",
          placement_rotation(0, 0, 12345, 300)[:2] == list(placement_entries(12345, 300)))
    check("the sky matrix is [0 -2 0] [0 0 2] [-2 0 0] lifted 270",
          sky_matrix() == [0.0, -2.0, 0.0, 0.0, 0.0, 0.0, 2.0, 0.0, -2.0, 0.0, 0.0, 0.0, 0.0, 0.0, 270.0, 1.0])
    check("the drawn positions negate x", drawn_positions(static, 0, uv_owners(static))[:6] ==
          [-v if k % 3 == 0 else v for k, v in enumerate(frame_positions(static, 0, uv_owners(static))[:6])])
    check("the drawn triangles are (T0, T2, T1)", drawn_triangles(static)[:3] == [0, 2, 1])
    tall = probe.parse_mesh(probe.build_mesh(1, GOLDEN_FRAME0, [0, 0, 512, 0, 512, 1024, 0, 1024, 768, 256],
                                             GOLDEN_FACES, width=2, height=4, texels=list(range(8)),
                                             sequences=[(0, 1, 1)]))
    check("a 2 x 4 skin shows 2 rows: V over 256 x 2, one 2 x 2 image, rows never shown",
          list(texcoords(tall)[5::2][:1]) == [np.float32(2.0)] and len(shown_skin_blocks(tall)[0]) == 8 and
          "bmt.shadowkey.mesh.rows-never-shown" in mesh_diagnostics(tall, "standalone") and
          ["skin:0:unshown-rows", "NativeOnly"] in mesh_coverage(tall))
    check("the near miss V over 256 x 4 is not the shown coordinate", float(texcoords(tall)[5]) != 1024 / (256 * 4))

    # The zone face rule on the golden grid, with its controls.
    zmp, zcp, surfaces = golden_zone()
    records = list(terrain_faces(zmp, zcp, surfaces))
    drawn = [f for f in records if f[4] != NO_SURFACE and not surfaces[f[4]][4] & HIDDEN_FLAG]
    counts = {kind: sum(1 for f in drawn if f[0] == kind) for kind in FACE_KINDS}
    check("golden face records and drawn faces", len(records) == 29 and len(drawn) == 26)
    check("golden drawn faces per kind",
          counts == {"floor": 5, "underside": 3, "top": 5, "riser": 8, "downstand": 5})
    terrain = terrain_expectation(zmp, zcp, surfaces)
    check("golden terrain: 48 drawn triangles, 4 zero-area, 17 variants over rows 7..29",
          terrain["kept"] == 48 and terrain["degenerate"] == 4 and terrain["variants"] == 17 and
          terrain["rows"] == [7, 29])
    check("golden terrain digest", terrain["records"] ==
          "fbf8c460f79a1d8e8be1f7e7aaca23d0addf6dfaa51d1404b9f99668db3eb264")
    check("golden variant digest", terrain["variantDigest"] ==
          "094a754309d4bc463aa0683a6ce2723ade372f7e1111e5b8204906ec10e17b2a")
    rotated = [dict(r, floor=tuple(r["floor"][1:]) + (r["floor"][0],)) for r in zcp]
    check("rotated corner order changes the terrain digest",
          terrain_expectation(zmp, rotated, surfaces)["records"] != terrain["records"])
    swapped = [dict(r, slots=tuple(r["slots"][4:]) + tuple(r["slots"][:4])) for r in zcp]
    check("swapped band slots change the terrain digest",
          terrain_expectation(zmp, swapped, surfaces)["records"] != terrain["records"])

    golden = {
        "animated": {"sha256": sha(golden_animated()), "size": len(golden_animated()),
                     "digests": expectation["digests"], "sections": expectation["sections"]},
        "static": {"sha256": sha(golden_static()), "size": len(golden_static()),
                   "digests": mesh_expectation(static)["digests"]},
        "terrain": terrain,
    }
    result = {"checks": checks, "failed": [c["check"] for c in checks if not c["passed"]], "golden": golden}
    probe.write_json(os.path.join(out, "selfcheck.json"), result)
    print(json.dumps(result, indent=1))
    if result["failed"]:
        sys.exit(1)


# --------------------------------------------------------------------------------------------------------------------

def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--root", help="the Shadowkey application directory (default: RealAssetPaths resolution)")
    commands = parser.add_subparsers(dest="command", required=True)
    sub = commands.add_parser("manifest")
    sub.add_argument("--census", required=True)
    sub.add_argument("--out", required=True)
    sub = commands.add_parser("verify")
    sub.add_argument("--manifest", required=True)
    sub.add_argument("--out", required=True)
    sub = commands.add_parser("expectations")
    sub.add_argument("--manifest", required=True)
    sub.add_argument("--out", required=True)
    sub = commands.add_parser("selfcheck")
    sub.add_argument("--out", required=True)
    args = parser.parse_args(argv)
    if args.command == "selfcheck":
        selfcheck(args.out)
        return
    root, how = probe.resolve_root(args.root)
    sys.stderr.write(f"root: {root} (via {how})\n")
    if args.command == "manifest":
        manifest(root, args.census, args.out)
    elif args.command == "verify":
        verify(root, args.manifest, args.out)
    elif args.command == "expectations":
        expectations(root, args.manifest, args.out)


if __name__ == "__main__":
    main()

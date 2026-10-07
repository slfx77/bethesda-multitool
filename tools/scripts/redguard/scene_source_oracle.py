# SPDX-License-Identifier: 0BSD
"""Independent bounded RGM placement oracle, derived from the retained RG.EXE/layout contracts.

This reads source bytes only. It does not import managed code, inspect writer output,
open companions or claim normalized scene/renderer acceptance. Matrices are row-major
column-vector matrices; the managed System.Numerics matrix must be transposed to compare.

Version 2 (RG-C1, 2026-10-06): RG.EXE displays its native frame (+X right, +Y down, +Z forward)
right-handed, so the mesh reader normalizes a native point n to d = Q n with Q = diag(1, -1, -1)
and the scene maps the engine world w the same way: a placement is (Q M Q) d + Q T. An MPOB is
drawn at T = 256 (pos >> 8), the arithmetic shift of each stored native component (sar 8 at
0x91F2E..0x91F5F), with M = Ry(-y) Rx(-x) Rz(-z) of the 0x7FF-masked words (FUN_00082FC2); an
MPSO at T = 256 P with M its stored row-major 4.28 words; an MPSF flat at 256 Q P. Version 1
used F = diag(1, -1, 1) on both sides and the raw MPOB position: the engine's mirror image.
"""

import argparse
import hashlib
import json
import math
import struct
from pathlib import Path

ORACLE_VERSION = "redguard-scene-source/2"
FRAME = (1, -1, -1)
MAX_SOURCE_BYTES = 8 * 1024 * 1024
MAX_CHUNKS = 256
MAX_ROWS = 16384


def _name(raw):
    return raw.split(b"\0", 1)[0].decode("latin1")


def _rows(payload, stride):
    if not payload:
        return []
    if len(payload) < 4:
        raise ValueError("truncated row count")
    count, = struct.unpack_from("<I", payload)
    if count > MAX_ROWS or len(payload) != 4 + count * stride:
        raise ValueError("row count does not tile the bounded payload")
    return [payload[4 + i * stride:4 + (i + 1) * stride] for i in range(count)]


def chunks(data):
    """Walk mixed-endian RGM framing independently; native-only spans stay opaque."""
    if not 20 <= len(data) <= MAX_SOURCE_BYTES or data[:4] != b"RAHD":
        raise ValueError("not a bounded RGM source")
    offset, rows, interpreted = 0, [], set()
    while offset < len(data):
        if len(data) - offset == 4 and data[offset:] == b"END ":
            return rows
        if len(data) - offset < 8 or len(rows) >= MAX_CHUNKS:
            raise ValueError("truncated or excessive chunk directory")
        raw_tag = data[offset:offset + 4]
        if any(value < 32 or value > 126 for value in raw_tag):
            raise ValueError("non-ASCII chunk tag")
        tag = raw_tag.decode("ascii")
        size, = struct.unpack_from(">I", data, offset + 4)
        if tag == "END " or size > len(data) - offset - 8:
            raise ValueError("chunk exceeds the source")
        if tag in ("RAHD", "MPOB", "MPSO", "MPSF"):
            if tag in interpreted:
                raise ValueError("ambiguous interpreted chunk")
            interpreted.add(tag)
        payload = data[offset + 8:offset + 8 + size]
        if tag == "RAHD" and (size < 8 or size != 8 + 165 * struct.unpack_from("<I", payload)[0]):
            raise ValueError("RAHD records do not tile")
        rows.append((tag, offset + 8, payload))
        offset += 8 + size
    raise ValueError("missing final END")


def multiply(a, b):
    return [[sum(a[r][k] * b[k][c] for k in range(3)) for c in range(3)] for r in range(3)]


def object_rotation(angles):
    """Engine column convention: Ry(-y) Rx(-x) Rz(-z), each source angle masked to 11 bits."""
    x, y, z = [-2 * math.pi * (value & 0x7ff) / 2048 for value in angles]
    sx, cx = math.sin(x), math.cos(x)
    sy, cy = math.sin(y), math.cos(y)
    sz, cz = math.sin(z), math.cos(z)
    rx = [[1, 0, 0], [0, cx, -sx], [0, sx, cx]]
    ry = [[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]]
    rz = [[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]]
    return multiply(multiply(ry, rx), rz)


def document_matrix(rotation, native_translation):
    """Q M Q with translation Q T, Q = diag(1, -1, -1) (the reader's normalization); native, not meter, units."""
    signs = FRAME
    matrix = [[signs[r] * rotation[r][c] * signs[c] for c in range(3)] +
              [native_translation[r] * signs[r]] for r in range(3)]
    return matrix + [[0, 0, 0, 1]]


def inspect(data):
    directory = chunks(data)
    result = {"oracleVersion": ORACLE_VERSION, "sourceSha256": hashlib.sha256(data).hexdigest(),
              "sourceBytes": len(data), "objects": [], "statics": [], "flats": [], "chunks": []}
    for tag, offset, payload in directory:
        result["chunks"].append({"tag": tag, "offset": offset, "length": len(payload),
                                 "sha256": hashlib.sha256(payload).hexdigest(),
                                 "interpretation": "scene-input" if tag in ("MPOB", "MPSO", "MPSF") else "native-span"})
        if tag == "MPOB":
            for index, row in enumerate(_rows(payload, 66)):
                position = list(struct.unpack_from("<3i", row, 26))
                placed = [256 * (value >> 8) for value in position]  # RG.EXE: sar 8, then << 8 into native units
                angles = list(struct.unpack_from("<3i", row, 38))
                mesh = _name(row[15:24])
                has_mesh = struct.unpack_from("<H", row, 24)[0] != 0
                result["objects"].append({"index": index, "recordOffset": offset + 4 + index * 66,
                    "type": struct.unpack_from("<H", row, 4)[0], "objectName": _name(row[6:15]),
                    "meshName": mesh, "meshStem": mesh.split(".", 1)[0], "hasMesh": has_mesh,
                    "positionRaw": position, "positionPlaced": placed, "anglesRaw": angles,
                    "documentMatrixColumn": document_matrix(object_rotation(angles), placed),
                    "meshSlot": struct.unpack_from("<h", row, 56)[0],
                    "worldIndex": struct.unpack_from("<H", row, 58)[0],
                    "lightRadius": struct.unpack_from("<H", row, 54)[0]})
        elif tag == "MPSO":
            for index, row in enumerate(_rows(payload, 66)):
                position = list(struct.unpack_from("<3i", row, 16))
                words = list(struct.unpack_from("<9i", row, 28))
                rotation = [[words[3 * r + c] / 268435456 for c in range(3)] for r in range(3)]
                result["statics"].append({"index": index, "recordOffset": offset + 4 + index * 66,
                    "meshName": _name(row[4:16]), "positionWorld": position, "matrixWordsRaw": words,
                    "documentMatrixColumn": document_matrix(rotation, [value * 256 for value in position])})
        elif tag == "MPSF":
            for index, row in enumerate(_rows(payload, 24)):
                position = list(struct.unpack_from("<3i", row, 8))
                texture, = struct.unpack_from("<H", row, 20)
                result["flats"].append({"index": index, "recordOffset": offset + 4 + index * 24,
                    "positionWorld": position, "textureWordRaw": texture,
                    "textureArchive": texture >> 7, "textureRecord": texture & 127,
                    "documentTranslation": [position[0] * 256 * FRAME[0], position[1] * 256 * FRAME[1],
                                            position[2] * 256 * FRAME[2]]})
    eligible = [row for row in result["objects"] if row["hasMesh"] and row["meshStem"]]
    result["placementCountWithoutTerrain"] = len(result["statics"]) + len(eligible) + len(result["flats"])
    if result["placementCountWithoutTerrain"] > 4096:
        raise ValueError("composition placement ceiling exceeded")
    names, seen = [], set()
    for name in [row["meshName"] for row in result["statics"]] + [row["meshStem"] for row in eligible]:
        if name.upper() not in seen:
            names.append(name)
            seen.add(name.upper())
    result["meshRequests"] = names
    result["boundary"] = "Source inputs only; no companion existence, mesh/material projection, animation or rendering acceptance."
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("--expected-sha256", required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if len(args.expected_sha256) != 64 or any(c not in "0123456789abcdefABCDEF" for c in args.expected_sha256):
        parser.error("expected SHA-256 must contain exactly 64 hex digits")
    with args.source.open("rb") as stream:
        data = stream.read(MAX_SOURCE_BYTES + 1)
    if len(data) > MAX_SOURCE_BYTES:
        raise ValueError("source exceeds RGM allowance")
    if hashlib.sha256(data).hexdigest() != args.expected_sha256.lower():
        raise ValueError("source differs from the approved pin")
    result = inspect(data)
    # Exclusive creation preserves every prior oracle artifact, including failed-run evidence.
    with args.output.open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(result, stream, ensure_ascii=True, allow_nan=False, indent=2)
        stream.write("\n")


if __name__ == "__main__":
    main()

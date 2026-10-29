# SPDX-License-Identifier: 0BSD
"""Gate-1c hop A4x driver: runs the independent ``texture_probe`` over ONE XnGine ``.3D`` record and its
companions and writes the extraction as JSON, for the cut-1c Bucket-B tests that compare the C# reader's
images, palettes and materials against it (``Cut1cXnGineTextureOracleTests``); also decodes one 8-bit
indexed PNG with zlib alone, so the reader's payload is judged without the reader's own encoder.

Usage::

    python texture_probe_json.py mesh <record-file> <plane-header 8|10> <game> <rob-stem|-> <output.json> <data-root> [<data-root> ...]
    python texture_probe_json.py png <png-file> <output.json>

``mesh``: the record file holds the payload bytes exactly (a Battlespire LZSS entry DECOMPRESSED; a ROB
segment's bytes after the 80-byte segment header). The plane-header size is the caller's (the manifest
game's: 10 for Battlespire, else 8), ``game`` is ``daggerfall``, ``redguard`` or ``battlespire``, the ROB
stem names the map whose palette a Redguard segment takes (``-`` for a loose file), and the data roots are
searched in order the way the readers' companion source searches them (``texture_probe.companion_locations``).
The output carries, per primitive key in first-use order (``resolutions``): ``kind`` (``solid``, ``image``
or ``missing``), the material name the reader gives the key, the image and palette ordinals it binds, and
for a solid key its palette index and 8-bit colour; ``images`` (one per distinct companion record or BSI
image, in first-use order: the Original range and its SHA-256, the frame-0 indices' SHA-256, the frame and
image counts, whether frame 0 alone is a derivation) and ``palettes`` (one per distinct palette or
CMAP+HICL+HTBL triple: the original bytes' SHA-256 (a Battlespire image's HICL, its CMAP only without one), the
expanded PLTE's SHA-256, the encoding (``rgb8``, ``x555`` or ``vga6``), the tables); and
``palette_control`` for a loose Redguard record (``texture_probe.redguard_loose_palette_control``: the
entries in which the chosen redguard.col and its near miss art_pal.col differ; null elsewhere, or when
either file is absent).

``png``: the IHDR fields, the PLTE bytes' SHA-256, whether a tRNS chunk exists, and the SHA-256 of the
row-major indices after dropping each row's filter byte.

Shares no code with BMT's C# readers; see ``texture_probe.py`` for the restated layouts and rules.
"""

import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import texture_probe  # noqa: E402
import xngine_probe  # noqa: E402

GAMES = ("daggerfall", "redguard", "battlespire")


def extract_mesh(data, plane_header, game, rob_stem, roots):
    """The JSON-ready A4x extraction of one record (``texture_probe.a4x_rows`` without the raw PLTE bytes)."""
    rows = texture_probe.a4x_rows(data, plane_header, game, roots, rob_stem)
    palettes = []
    for palette in rows["palettes"]:
        copied = dict(palette)
        copied.pop("plte", None)
        palettes.append(copied)
    return {
        "payload_sha256": xngine_probe.sha256_hex(data),
        "length": len(data),
        "plane_header": plane_header,
        "game": game,
        "rob_stem": rob_stem,
        "data_roots": list(roots),
        "keys": rows["keys"],
        "resolutions": rows["resolutions"],
        "images": rows["images"],
        "palettes": palettes,
        "palette_control": rows["palette_control"],
    }


def extract_png(png):
    """The JSON-ready decode of one 8-bit indexed PNG."""
    decoded = texture_probe.png_indexed_decode(png)
    return {
        "width": decoded["width"],
        "height": decoded["height"],
        "plte_entries": len(decoded["plte"]) // 3,
        "plte_sha256": decoded["plte_sha256"],
        "trns": decoded["trns"],
        "indices_sha256": decoded["indices_sha256"],
        "indices_length": len(decoded["indices"]),
    }


def main(argv):
    if len(argv) >= 2 and argv[1] == "png":
        if len(argv) != 4:
            sys.stderr.write("usage: texture_probe_json.py png <png-file> <output.json>\n")
            return 2
        with open(argv[2], "rb") as handle:
            png = handle.read()
        try:
            result = extract_png(png)
        except xngine_probe.ProbeError as error:
            sys.stderr.write(f"probe error: {error}\n")
            return 3
        return write(argv[3], result)
    if len(argv) < 8 or argv[1] != "mesh" or argv[3] not in ("8", "10") or argv[4] not in GAMES:
        sys.stderr.write("usage: texture_probe_json.py mesh <record-file> <plane-header 8|10> <game> <rob-stem|-> "
                         "<output.json> <data-root> [<data-root> ...]\n       texture_probe_json.py png <png-file> "
                         "<output.json>\n")
        return 2
    with open(argv[2], "rb") as handle:
        data = handle.read()
    rob_stem = None if argv[5] == "-" else argv[5]
    roots = argv[7:]
    for root in roots:
        if not os.path.isdir(root):
            sys.stderr.write(f"data root is not a directory: {root}\n")
            return 2
    try:
        result = extract_mesh(data, int(argv[3]), argv[4], rob_stem, roots)
    except xngine_probe.ProbeError as error:
        sys.stderr.write(f"probe error: {error}\n")
        return 3
    return write(argv[6], result)


def write(path, result):
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(result, handle, indent=1)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

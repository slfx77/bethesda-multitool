# SPDX-License-Identifier: 0BSD
"""Gate-1c slice-13 check of the legacy XnGine exporter (``classic mesh export``) across the 2026-10-06 chirality fix.

The former criterion, "classic mesh export is byte-identical for the cover files", cannot hold across that deliberate
change of the exporter's output; this check replaces it (cut-1c plan, slice 13). OLD is a cover file exported by the
exe built from the tree before the chirality landing (a1759811 or 8619fccc), NEW the same file exported after it.

The new legacy exporter writes the half turn about X, Q = diag(1, -1, -1), with every triangle in stored order; the
old one wrote F = diag(1, -1, 1) with every triangle's second and third corner exchanged. Q = Mz F with
Mz = diag(1, 1, -1), so for the SAME source record the new GLB must equal the old one with, for every triangle k of
every primitive (same order), corner 0 -> Mz(old corner 0), corner 1 -> Mz(old corner 2), corner 2 -> Mz(old corner 1):
positions and normals with Z negated, UVs unchanged; the same meshes, primitives, material names, images and node
matrices. Compared by value (float32, so -0.0 equals 0.0), never by vertex index, because SharpGLTF numbers vertices
by first use and the corner order changes that.

Usage (from tools/scripts/gate1c):
  python -I legacy_glb_halfturn_check.py OLD.glb NEW.glb     -> exit 0 when NEW is exactly the half turn of OLD
  python -I legacy_glb_halfturn_check.py --self-test        -> builds synthetic GLBs and proves the check can fail

Controls run by --self-test (each must be REJECTED): NEW equal to OLD (the mirror image kept); Z negated but the old
corner order kept (a mirror that also reverses winding: the shape is right, the winding wrong); the corner order
fixed but Z not negated; one coordinate perturbed by one float32 ulp.
"""
import json
import struct
import sys

COMPONENT = {5120: ("b", 1), 5121: ("B", 1), 5122: ("h", 2), 5123: ("H", 2), 5125: ("I", 4), 5126: ("f", 4)}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def parse_glb(data):
    magic, version, length = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF" or version != 2 or length != len(data):
        raise ValueError("not a GLB 2.0 file of the stated length")
    offset = 12
    doc, binary = None, b""
    while offset < len(data):
        size, kind = struct.unpack_from("<I4s", data, offset)
        chunk = data[offset + 8:offset + 8 + size]
        if kind == b"JSON":
            doc = json.loads(chunk.decode("utf-8"))
        elif kind == b"BIN\x00":
            binary = chunk
        offset += 8 + size
    return doc, binary


def view_bytes(doc, binary, index):
    view = doc["bufferViews"][index]
    start = view.get("byteOffset", 0)
    return binary[start:start + view["byteLength"]], view.get("byteStride")


def accessor(doc, binary, index):
    acc = doc["accessors"][index]
    fmt, size = COMPONENT[acc["componentType"]]
    width = WIDTH[acc["type"]]
    raw, stride = view_bytes(doc, binary, acc["bufferView"])
    base = acc.get("byteOffset", 0)
    stride = stride or size * width
    out = []
    for i in range(acc["count"]):
        values = struct.unpack_from("<" + fmt * width, raw, base + i * stride)
        out.append(values if width > 1 else values[0])
    return out


def f32(value):
    return struct.unpack("<f", struct.pack("<f", value))[0]


def triangles(doc, binary, primitive):
    attributes = primitive["attributes"]
    positions = accessor(doc, binary, attributes["POSITION"])
    normals = accessor(doc, binary, attributes["NORMAL"]) if "NORMAL" in attributes else None
    uvs = accessor(doc, binary, attributes["TEXCOORD_0"]) if "TEXCOORD_0" in attributes else None
    if primitive.get("mode", 4) != 4:
        raise ValueError("only triangle lists are compared")
    indices = accessor(doc, binary, primitive["indices"]) if "indices" in primitive else list(range(len(positions)))
    corners = [(positions[i], normals[i] if normals else None, uvs[i] if uvs else None) for i in indices]
    return [corners[k:k + 3] for k in range(0, len(corners) - 2, 3)]


def mz(vector):
    return None if vector is None else (vector[0], vector[1], -vector[2])


def same(a, b):
    if a is None or b is None:
        return a is None and b is None
    return all(f32(x) == f32(y) for x, y in zip(a, b)) and len(a) == len(b)


def images(doc, binary):
    out = []
    for image in doc.get("images", []):
        out.append(view_bytes(doc, binary, image["bufferView"])[0] if "bufferView" in image else image.get("uri"))
    return out


def compare(old_bytes, new_bytes):
    """Returns a list of mismatches (empty when NEW is exactly the half turn of OLD)."""
    old, old_bin = parse_glb(old_bytes)
    new, new_bin = parse_glb(new_bytes)
    problems = []
    if len(old.get("meshes", [])) != len(new.get("meshes", [])):
        return ["mesh count differs"]
    if [m.get("name") for m in old.get("materials", [])] != [m.get("name") for m in new.get("materials", [])]:
        problems.append("material names differ")
    if images(old, old_bin) != images(new, new_bin):
        problems.append("images differ")
    old_nodes = [(n.get("mesh"), n.get("matrix"), n.get("translation"), n.get("rotation"), n.get("scale"))
                 for n in old.get("nodes", [])]
    new_nodes = [(n.get("mesh"), n.get("matrix"), n.get("translation"), n.get("rotation"), n.get("scale"))
                 for n in new.get("nodes", [])]
    if old_nodes != new_nodes:
        problems.append("nodes differ (a single-mesh export must keep its identity node)")
    compared = 0
    for m, (old_mesh, new_mesh) in enumerate(zip(old["meshes"], new["meshes"])):
        if len(old_mesh["primitives"]) != len(new_mesh["primitives"]):
            problems.append(f"mesh {m}: primitive count differs")
            continue
        for p, (old_prim, new_prim) in enumerate(zip(old_mesh["primitives"], new_mesh["primitives"])):
            if old_prim.get("material") != new_prim.get("material"):
                problems.append(f"mesh {m} primitive {p}: material index differs")
            old_tris = triangles(old, old_bin, old_prim)
            new_tris = triangles(new, new_bin, new_prim)
            if len(old_tris) != len(new_tris):
                problems.append(f"mesh {m} primitive {p}: {len(old_tris)} vs {len(new_tris)} triangles")
                continue
            for k, (o, n) in enumerate(zip(old_tris, new_tris)):
                expected = [o[0], o[2], o[1]]
                for c in range(3):
                    if not (same(mz(expected[c][0]), n[c][0]) and same(mz(expected[c][1]), n[c][1])
                            and same(expected[c][2], n[c][2])):
                        problems.append(f"mesh {m} primitive {p} triangle {k} corner {c}: {n[c]} != half turn of {expected[c]}")
                        break
                compared += 1
                if len(problems) > 20:
                    return problems
    if compared == 0:
        problems.append("no triangle compared")
    return problems


# ---------------------------------------------------------------- self-test
def build_glb(tris, materials=("TEXTURE.024#0",)):
    """A minimal GLB: one mesh, one primitive, non-indexed POSITION/NORMAL/TEXCOORD_0 triangle soup, identity node."""
    corners = [corner for tri in tris for corner in tri]
    blob = bytearray()
    views, accessors = [], []
    for name, width in (("POSITION", 3), ("NORMAL", 3), ("TEXCOORD_0", 2)):
        index = {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2}[name]
        start = len(blob)
        for corner in corners:
            blob += struct.pack("<" + "f" * width, *corner[index])
        views.append({"buffer": 0, "byteOffset": start, "byteLength": len(blob) - start})
        accessors.append({"bufferView": len(views) - 1, "componentType": 5126, "count": len(corners),
                          "type": {3: "VEC3", 2: "VEC2"}[width]})
    doc = {"asset": {"version": "2.0"}, "buffers": [{"byteLength": len(blob)}], "bufferViews": views,
           "accessors": accessors, "materials": [{"name": n} for n in materials],
           "meshes": [{"primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2}, "material": 0}]}],
           "nodes": [{"mesh": 0}], "scenes": [{"nodes": [0]}], "scene": 0}
    text = json.dumps(doc).encode("utf-8")
    text += b" " * (-len(text) % 4)
    blob += b"\x00" * (-len(blob) % 4)
    total = 12 + 8 + len(text) + 8 + len(blob)
    return (struct.pack("<4sII", b"glTF", 2, total) + struct.pack("<I4s", len(text), b"JSON") + text
            + struct.pack("<I4s", len(blob), b"BIN\x00") + bytes(blob))


def self_test():
    # A chiral native triangle pair (positions in world units, normals unit): the old export wrote F(v) with corners
    # (a, c, b); the true new export writes Q(v) with corners (a, b, c).
    native = [
        [((0, 0, 0), (0, 0, -1), (0, 0)), ((1, 0, 0), (0, 0, -1), (1, 0)), ((0, -2, 0), (0, 0, -1), (0, 1))],
        [((0, 0, 0), (-1, 0, 0), (0, 0)), ((0, -2, 0), (-1, 0, 0), (1, 0)), ((0, 0, 3), (-1, 0, 0), (1, 1))],
    ]

    def fmap(v):
        return (v[0], -v[1], v[2])

    def qmap(v):
        return (v[0], -v[1], -v[2])

    old = build_glb([[(fmap(a[0]), fmap(a[1]), a[2]), (fmap(c[0]), fmap(c[1]), c[2]), (fmap(b[0]), fmap(b[1]), b[2])]
                     for a, b, c in native])
    new = build_glb([[(qmap(p), qmap(n), uv) for p, n, uv in tri] for tri in native])
    mirror_reversed = build_glb([[(qmap(a[0]), qmap(a[1]), a[2]), (qmap(c[0]), qmap(c[1]), c[2]),
                                  (qmap(b[0]), qmap(b[1]), b[2])] for a, b, c in native])
    order_only = build_glb([[(fmap(p), fmap(n), uv) for p, n, uv in tri] for tri in native])
    nudged_tris = [[(qmap(p), qmap(n), uv) for p, n, uv in tri] for tri in native]
    first = nudged_tris[1][2]
    nudged_tris[1][2] = ((first[0][0], first[0][1], struct.unpack("<f", struct.pack("<i", struct.unpack(
        "<i", struct.pack("<f", first[0][2]))[0] + 1))[0]), first[1], first[2])
    nudged = build_glb(nudged_tris)

    results = {
        "true half turn (must PASS)": compare(old, new),
        "control: NEW == OLD, the mirror kept (must FAIL)": compare(old, old),
        "control: Z negated, old corner order kept (must FAIL)": compare(old, mirror_reversed),
        "control: corner order fixed, Z not negated (must FAIL)": compare(old, order_only),
        "control: one coordinate one ulp off (must FAIL)": compare(old, nudged),
    }
    ok = not results["true half turn (must PASS)"] and all(
        problems for name, problems in results.items() if name.startswith("control"))
    print(json.dumps({k: (len(v), v[:2]) for k, v in results.items()}, indent=1))
    print("SELF-TEST", "PASSED" if ok else "FAILED")
    return 0 if ok else 1


def main(argv):
    if argv[1:] == ["--self-test"]:
        return self_test()
    if len(argv) != 3:
        print(__doc__)
        return 2
    with open(argv[1], "rb") as handle:
        old = handle.read()
    with open(argv[2], "rb") as handle:
        new = handle.read()
    problems = compare(old, new)
    print(json.dumps({"old": argv[1], "new": argv[2], "mismatches": problems}, indent=1))
    return 0 if not problems else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))

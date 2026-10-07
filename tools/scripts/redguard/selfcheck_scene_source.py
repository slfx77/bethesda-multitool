# SPDX-License-Identifier: 0BSD
"""Synthetic independent layout/value controls; no corpus, managed assembly or renderer.

Version 2 frame (RG-C1): a native point n enters as the document point Q n = (x, -y, -z), and every expected
value below was worked out from RG.EXE's rules (Ry(-y) Rx(-x) Rz(-z), MPOB at 256 (pos >> 8), MPSO world = M p)
under Q = diag(1, -1, -1), independently of this oracle (TestOutput/xngine-chirality-s2s3-20261006/scripts/
expected_values.py).
"""

import struct
import unittest

from scene_source_oracle import ORACLE_VERSION, inspect, object_rotation


def rgm(*chunks):
    body = b"RAHD" + struct.pack(">I", 8) + bytes(8)
    return body + b"".join(tag.encode("ascii") + struct.pack(">I", len(data)) + data for tag, data in chunks) + b"END "


def object_row(angles=(256, 640, 128), position=(257, -513, 769), has_mesh=1):
    row = bytearray(66)
    row[6:14] = b"DOORLOCK"
    row[15:22] = b"DOOR.3D"
    struct.pack_into("<H", row, 4, 1)
    struct.pack_into("<H", row, 24, has_mesh)
    struct.pack_into("<3i", row, 26, *position)
    struct.pack_into("<3i", row, 38, *angles)
    return struct.pack("<I", 1) + row


def apply(matrix, point):
    return [sum(row[c] * point[c] for c in range(3)) + row[3] for row in matrix[:3]]


class SceneSourceTests(unittest.TestCase):
    def test_engine_multiaxis_point_rejects_old_signs_and_order(self):
        # Native point (25600, 5120, 768) enters as Q n = (25600, -5120, -768).
        self.assertEqual("redguard-scene-source/2", ORACLE_VERSION)
        row = inspect(rgm(("MPOB", object_row())))["objects"][0]
        actual = apply(row["documentMatrixColumn"], [25600, -5120, -768])
        for value, expected in zip(actual, [-13356.3003, 3807.4509, -22850.3741]):
            self.assertAlmostEqual(value, expected, delta=0.03)
        # The pre-2026-09-28 rotation reading, in the same frame and at the same 256 (pos >> 8).
        old_world = [-71.4573, 38.0041, 62.1171]
        old_native = [old_world[0] * 256 + 256, old_world[1] * -256 + 768, old_world[2] * -256 - 768]
        self.assertGreater(sum(abs(a - b) for a, b in zip(actual, old_native)), 1000)
        # Version 1's frame (F = diag(1, -1, 1), raw position): the engine's mirror image, 45,702 off in z.
        self.assertGreater(abs(actual[2] - 22851.3741), 40000)

    def test_mask_preserves_raw_angles_and_fractional_world_positions(self):
        row = inspect(rgm(("MPOB", object_row((0, -512, 2048)))))["objects"][0]
        self.assertEqual([0, -512, 2048], row["anglesRaw"])
        self.assertEqual([257, -513, 769], row["positionRaw"])
        self.assertEqual([256, -768, 768], row["positionPlaced"])
        actual = apply(row["documentMatrixColumn"], [25600, -5120, -768])
        for a, expected in zip(actual, [1024, -4352, 24832]):
            self.assertAlmostEqual(a, expected, places=7)
        self.assertEqual(object_rotation((2147483647, -2147483648, 2048)), object_rotation((2047, 0, 0)))

    def test_static_column_order_and_world_to_native_translation(self):
        row = bytearray(66)
        row[4:8] = b"WALL"
        struct.pack_into("<3i", row, 16, 10, 20, 30)
        struct.pack_into("<9i", row, 28, 0, 0, 268435456, 0, 268435456, 0, -268435456, 0, 0)
        source = inspect(rgm(("MPSO", struct.pack("<I", 1) + row)))
        self.assertEqual([3328, -10240, 17920], apply(source["statics"][0]["documentMatrixColumn"], [25600, -5120, -768]))
        # The transposed matrix would give [1792, -10240, -33280]; version 1's frame [3328, -10240, -17920].
        self.assertNotEqual([1792, -10240, -33280], apply(source["statics"][0]["documentMatrixColumn"], [25600, -5120, -768]))
        self.assertEqual(-268435456, source["statics"][0]["matrixWordsRaw"][6])

    def test_flat_same_count_resource_swap_and_translation(self):
        row = bytearray(24)
        struct.pack_into("<3i", row, 8, 500, -10, 700)
        struct.pack_into("<H", row, 20, 352 * 128 + 17)
        good = inspect(rgm(("MPSF", struct.pack("<I", 1) + row)))
        struct.pack_into("<H", row, 20, 17 * 128 + 96)
        changed = inspect(rgm(("MPSF", struct.pack("<I", 1) + row)))
        self.assertEqual(1, good["placementCountWithoutTerrain"])
        self.assertEqual(1, changed["placementCountWithoutTerrain"])
        self.assertEqual((352, 17), (good["flats"][0]["textureArchive"], good["flats"][0]["textureRecord"]))
        self.assertNotEqual(good["flats"], changed["flats"])
        self.assertEqual([128000, 2560, -179200], good["flats"][0]["documentTranslation"])

    def test_mpob_translation_is_rg_exe_shifted_position(self):
        # RG.EXE draws an MPOB at 256 (pos >> 8) (sar 8, 0x91F2E..0x91F5F): (257, -513, 769) -> (256, -768, 768), so the
        # document translation is Q of that, (256, 768, -768); the raw position would give (257, 513, -769).
        row = inspect(rgm(("MPOB", object_row())))["objects"][0]
        self.assertEqual([256, 768, -768], [row["documentMatrixColumn"][r][3] for r in range(3)])
        self.assertNotEqual([257, 513, -769], [row["documentMatrixColumn"][r][3] for r in range(3)])
        negative = inspect(rgm(("MPOB", object_row(position=(-1, -256, -257)))))["objects"][0]
        self.assertEqual([-256, -256, -512], negative["positionPlaced"])

    def test_nonmesh_rows_and_opaque_chunks_are_retained(self):
        result = inspect(rgm(("MPOB", object_row(has_mesh=0)), ("RAGR", b"abc"), ("RAGR", b"def")))
        self.assertEqual(1, len(result["objects"]))
        self.assertEqual([], result["meshRequests"])
        self.assertEqual(0, result["placementCountWithoutTerrain"])
        self.assertEqual("native-span", result["chunks"][2]["interpretation"])
        self.assertNotEqual(result["chunks"][2]["sha256"], result["chunks"][3]["sha256"])

    def test_same_count_source_geometry_change_is_visible(self):
        before = inspect(rgm(("MPOB", object_row())))
        after = inspect(rgm(("MPOB", object_row(position=(769, -513, 257)))))
        self.assertEqual(before["placementCountWithoutTerrain"], after["placementCountWithoutTerrain"])
        self.assertNotEqual(before["objects"][0]["documentMatrixColumn"], after["objects"][0]["documentMatrixColumn"])

    def test_malformed_interpreted_chunks_are_refused(self):
        for bad in [rgm(("MPOB", b""), ("MPOB", b"")), rgm(("MPOB", struct.pack("<I", 0xffffffff))),
                    rgm(("MPSF", b"x")), rgm()[:-4], rgm() + b"x"]:
            with self.subTest(source=bad.hex()):
                with self.assertRaises(ValueError):
                    inspect(bad)

    def test_chunk_lengths_are_big_endian_and_exact(self):
        data = bytearray(rgm(("MPOB", object_row())))
        struct.pack_into("<I", data, 20, 70)
        with self.assertRaises(ValueError):
            inspect(data)
        self.assertEqual(24, inspect(rgm(("MPOB", object_row())))["chunks"][1]["offset"])


if __name__ == "__main__":
    unittest.main()

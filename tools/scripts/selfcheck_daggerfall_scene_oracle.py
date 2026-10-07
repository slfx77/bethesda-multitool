# SPDX-License-Identifier: 0BSD
"""Synthetic controls of daggerfall_scene_oracle.py version 3; no corpus, managed assembly or renderer.

Every expected value below was worked out from FALL.EXE's rules (RE-26) independently of the oracle
(TestOutput/xngine-chirality-s2s3-20261006/scripts/expected_values.py): R = Rz(Z) Rx(X) Ry(-Y) at 2,048 units per
turn, the scene frame Q = diag(1, -1, -1) plus 2048 block units along z, the reader's normalization Q on the right,
256 native units per block unit, the walked lists j x width + i for i, j in {0, 1}, and the flat quad (factor
(256 + scaleX) & 0xFFFF, logical-shift half width, height, lift floor(trunc((256 + scaleX) h / 256) / 2)). Each
control also shows the wrong reading it rejects. Run from tools/scripts (texture_probe is imported by the oracle).
"""

import struct
import unittest

import daggerfall_scene_oracle as oracle


def model(x, y, z, rotation):
    return {"x": x, "y": y, "z": z, "rotation": list(rotation)}


def rdb(width, height, lists):
    """A minimal RDB record: the fixed part, the root table, and one light object in each named list."""
    record = bytearray(oracle.RDB_ROOT_OFFSET + 4 * width * height)
    struct.pack_into("<iii", record, 4, width, height, oracle.RDB_ROOT_OFFSET)
    for index in range(width * height):
        struct.pack_into("<i", record, oracle.RDB_ROOT_OFFSET + 4 * index, -1)
    for index in lists:
        node = len(record)
        record += bytearray(25 + 10)
        struct.pack_into("<iiiii", record, node, -1, -1, index, 0, 0)
        record[node + 20] = 2
        struct.pack_into("<i", record, node + 21, node + 25)
        struct.pack_into("<i", record, oracle.RDB_ROOT_OFFSET + 4 * index, node)
    return bytes(record)


class DaggerfallSceneOracleTests(unittest.TestCase):
    def test_version(self):
        self.assertEqual("daggerfall_scene_oracle/3", oracle.ORACLE)

    def test_quarter_turn_about_y_is_proper(self):
        game = oracle.game_matrix(model(10, -20, 30, (0, 512, 0)), (0, 0), "true", True)
        self.assertEqual([0, 0, 1, 2560, 0, 1, 0, 5120, -1, 0, 0, 516608, 0, 0, 0, 1],
                         oracle.document_matrix(game, "true"))
        # The per-placement mirror (right factor F) and the unnegated Y each differ.
        mirrored = oracle.document_matrix(game, "placementMirrored")
        self.assertEqual([0, 0, -1, 2560, 0, 1, 0, 5120, -1, 0, 0, 516608, 0, 0, 0, 1], mirrored)
        unnegated = oracle.document_matrix(
            oracle.game_matrix(model(10, -20, 30, (0, 512, 0)), (0, 0), "yRotationUnnegated", True), "true")
        self.assertEqual([0, 0, -1, 2560, 0, 1, 0, 5120, 1, 0, 0, 516608, 0, 0, 0, 1], unnegated)

    def test_x_before_z_and_frame_flip(self):
        game = oracle.game_matrix(model(0, 0, 2048, (512, 0, 512)), (0, 0), "true", True)
        self.assertEqual([0, 0, -1, 0, -1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1], oracle.document_matrix(game))
        omitted = oracle.document_matrix(
            oracle.game_matrix(model(0, 0, 2048, (512, 0, 512)), (0, 0), "mirrorOmitted", True))
        self.assertEqual(524288, omitted[11])

    def test_grid_offset_negates_z_only(self):
        game = oracle.game_matrix(model(100, 0, 100, (0, 0, 0)), (2, -3), "true", True)
        self.assertEqual([1074176, 0, 2071552], [oracle.document_matrix(game)[k] for k in (3, 7, 11)])
        wrong = oracle.game_matrix(model(100, 0, 100, (0, 0, 0)), (2, -3), "gridZNotNegated", True)
        self.assertEqual(-1074176, oracle.document_matrix(wrong)[11])

    def test_unrotated_is_a_pure_translation(self):
        game = oracle.game_matrix(model(0, 50, 0, (0, 0, 0)), (0, 0), "true", True)
        self.assertEqual([1, 0, 0, 0, 0, 1, 0, -12800, 0, 0, 1, 524288, 0, 0, 0, 1], oracle.document_matrix(game))

    def test_walked_lists(self):
        for width, height, loaded in ((1, 1, {0}), (1, 2, {0, 1}), (2, 3, {0, 1, 2, 3}), (4, 4, {0, 1, 4, 5}),
                                      (8, 8, {0, 1, 8, 9})):
            _, objects, _ = oracle.parse_rdb(rdb(width, height, range(width * height)), "N0000000.RDB")
            self.assertEqual(loaded, set(row["list"] for row in objects if row["loaded"]))
            self.assertEqual(width * height, len(objects))

    def test_flat_quad(self):
        self.assertEqual({"factor": 257, "halfWidth": 385, "height": 771, "lift": 1}, oracle.flat_quad(3, 3, 1))
        self.assertEqual({"factor": 166, "halfWidth": 3735, "height": 18924, "lift": 36}, oracle.flat_quad(45, 114, -90))
        self.assertEqual({"factor": 0, "halfWidth": 0, "height": 0, "lift": 0}, oracle.flat_quad(2, 4, -256))
        self.assertEqual({"factor": 65492, "halfWidth": 1309840, "height": 3929520, "lift": -5},
                         oracle.flat_quad(40, 60, -300))
        # Odd height: the lift is not centering (3 x 3 at scale 0 is lifted 1 block unit, not 1.5).
        self.assertEqual(1, oracle.flat_quad(3, 3, 0)["lift"])


if __name__ == "__main__":
    unittest.main()

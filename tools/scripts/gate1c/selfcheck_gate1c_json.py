# SPDX-License-Identifier: 0BSD
"""Pin signed-zero preservation when the image oracle reads and rewrites a dump."""

import json
import os
import struct
import tempfile
import unittest

import gate1c_common as common


def bits(value):
    return struct.unpack('<I', struct.pack('<f', value))[0]


class DumpJsonTests(unittest.TestCase):
    def test_integer_negative_zero_keeps_its_float_sign(self):
        with tempfile.TemporaryDirectory() as work:
            path = os.path.join(work, 'numbers.json')
            with open(path, 'w', encoding='utf-8') as handle:
                handle.write('[-0, 0, -0.0, 0.0, -0e0, 9007199254740993]')
            values = common.load_json(path)
        self.assertEqual([bits(v) for v in values[:5]], [0x80000000, 0, 0x80000000, 0, 0x80000000])
        self.assertIs(type(values[1]), int)
        self.assertIs(type(values[5]), int)
        self.assertEqual(values[5], 9007199254740993)

    def test_augmented_dump_roundtrip_preserves_vertex_bits(self):
        # System.Text.Json writes float32 negative zero as the integer-shaped token -0.
        # Hop X reads this envelope, adds image expectations, and serializes it again.
        text = '''{"schemaVersion":1,"document":{"sourceFormat":"bmt.xngine.3d",
            "meshes":[{"primitives":[{"vertices":[{
                "position":[1,-0,0],"normal":[-0,1,0],
                "color":[1,1,1,1],"texCoord":[-0,0]}],"indices":[0]}]}]}}'''
        with tempfile.TemporaryDirectory() as work:
            path = os.path.join(work, 'dump.json')
            with open(path, 'w', encoding='utf-8') as handle:
                handle.write(text)
            direct = common.XDump(path).meshes[0]['primitives'][0]
            copied = common.XDump(envelope=common.load_json(path)).meshes[0]['primitives'][0]
            lossy = common.XDump(envelope=json.loads(text)).meshes[0]['primitives'][0]
        for primitive in (direct, copied):
            self.assertEqual(bits(primitive.positions[0, 1]), 0x80000000)
            self.assertEqual(bits(primitive.normals[0, 0]), 0x80000000)
            self.assertEqual(bits(primitive.uv0[0, 0]), 0x80000000)
            self.assertEqual(bits(primitive.positions[0, 2]), 0)
        # Control: the former plain JSON parser erases the sign before float32 decoding.
        self.assertEqual(bits(lossy.positions[0, 1]), 0)
        self.assertNotEqual(bits(lossy.positions[0, 1]), bits(copied.positions[0, 1]))


if __name__ == '__main__':
    unittest.main()

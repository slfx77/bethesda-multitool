# SPDX-License-Identifier: 0BSD
"""Source-independent RG-3DC oracle controls; no game, product assembly, or corpus required.

Plane A literals originate in RG-3DC/design/out/test_vectors.json, checked with the
independent original-RG.EXE builder replica. The tiny frame-stack layout is authored
directly from C1/C2/C5 byte offsets, including K=1/S=2 absent from the retail census.
"""

import hashlib
import struct
import unittest
from unittest.mock import patch

import gate1c_common as common
import hop_a2
import hop_a7
import rg3dc_probe
import rg3dc_probe_json
import rg3dc_uv_oracle as uv
from xngine_probe import ProbeError

FRAMES = (
    ((0, 0, 0), (4096, 0, 0), (4096, 4096, 0)),
    ((0, 0, 0), (4096, 512, 0), (4096, 4096, 256)),
    ((0, 0, 0), (3584, -768, 128), (4096, 4096, -512)),
)
GRADIENTS = (
    (77594624, -190840832, 0, 10485760, 25165824, 0),
    (104408908, -214578041, -16258616, 6748944, 29902659, 2075568),
    (53067382, -162436659, 21884435, 16278992, 19615719, -2475779),
)
NARROW = ((1184, -2912, 0, 160, 384, 0), (1593, -3275, -249, 102, 456, 31),
          (809, -2479, 333, 248, 299, -38))


def stack_bytes(cell_before=False):
    """Three frames, one solid triangle, key at frame1, shift2, and one cell record."""
    data = bytearray(64 + 24 + 36 + 32)
    data[:4] = b'v2.7'
    frame_block, table, plane_list = 64, 88, 124
    cell = struct.pack('<iiiiHiH', -1, -2, -3, 0x5000, 1, 0, 12)
    struct.pack_into('<ii', data, 4, 3, 1)
    struct.pack_into('<ii', data, 16, 3, frame_block)
    struct.pack_into('<i', data, 44, 1)
    struct.pack_into('<i', data, 60, plane_list)
    struct.pack_into('<iiiHHI', data, frame_block, table, 32, len(cell), 0x2011, 1, 12)
    data[frame_block + 22:frame_block + 24] = bytes((6, 2))
    struct.pack_into('<BBHI', data, plane_list, 3, 0, 0, 0)
    for corner in range(3):
        struct.pack_into('<ihh', data, plane_list + 8 + corner * 8, corner * 12, corner, -corner)
    if cell_before:
        cell_at = len(data)
        data.extend(cell)
    normal = ((-3 & 1023) << 20) | (5 << 10) | (-512 & 1023)
    for frame in range(3):
        points_at = len(data)
        if frame == 1:
            for point in FRAMES[0]:
                data.extend(struct.pack('<iii', *point))
        else:
            for point in range(3):
                data.extend(struct.pack('<hhh', 3 if frame == 2 else 1, -1, 0))
        normals_at = len(data)
        data.extend(struct.pack('<I', normal))
        plane_data_at = len(data)
        data.extend(struct.pack('<6h', -1, 2, -3, 4, -5, 6))
        struct.pack_into('<iii', data, table + frame * 12, points_at, normals_at, plane_data_at)
        if frame == 1:
            struct.pack_into('<ii', data, 48, points_at, normals_at)
    if not cell_before:
        cell_at = len(data)
        data.extend(cell)
    struct.pack_into('<ii', data, 28, cell_at, 0)
    return data


class RedguardOracleTests(unittest.TestCase):
    def test_original_builder_literals_and_wrong_keyframe(self):
        bases = [uv.basis(*frame) for frame in FRAMES]
        for index, frame_basis in enumerate(bases):
            self.assertEqual(list(GRADIENTS[index]),
                             uv.gradient(frame_basis, 37, -91) + uv.gradient(frame_basis, 5, 12))
        self.assertNotEqual(list(GRADIENTS[1]),
                            uv.gradient(bases[0], 37, -91) + uv.gradient(bases[0], 5, 12))
        self.assertFalse(uv.reproduces(bases[0], (38, -91), GRADIENTS[0][:3], False))

    def test_corner_zero_preserves_signed_carry(self):
        packed = uv.signed(((0xfff9 << 16) | 0xffd8) << 4, 32)
        self.assertEqual((-40, -7), uv.decode_corner_zero(uv.signed(packed, 16), uv.signed(packed >> 16, 16)))
        self.assertNotEqual(-7, ((packed & 0xffffffff) >> 4) >> 16)

    def test_shared_recovery_preserves_raw_corners_and_all_frame_constraints(self):
        for narrow in (False, True):
            with self.subTest(narrow=narrow):
                encoding = '<6h' if narrow else '<6i'
                values = NARROW if narrow else GRADIENTS
                data = b''.join(struct.pack(encoding, *row) for row in values)
                size = 12 if narrow else 24
                parsed = {'width': 'narrow' if narrow else 'wide', 'poses': FRAMES, 'frame_count': 3,
                          'table': [(0, 0, f * size) for f in range(3)],
                          'planes': [{'index': 0, 'key': 256, 'count': 3,
                                      'corners': [(0, 0, 0), (1, 1234, 2345), (2, -3456, 4567)]}]}
                result = uv.recover(data, parsed)
                self.assertEqual([(0, 0, 0), (1, 37, 5), (2, -91, 12)], result['planes'][0]['corners'])
                self.assertEqual((1, 1234, 2345), parsed['planes'][0]['corners'][1])
                self.assertEqual([1, 1, 1], result['reproduced_by_frame'])
                self.assertEqual(0, result['widened_estimates'])
                self.assertFalse(result['budget_reached'])

    def test_nonzero_key_shift_and_signed_normals(self):
        parsed = rg3dc_probe.parse(stack_bytes())
        self.assertEqual((1, 2), (parsed['key_frame_applied'], parsed['delta_shift']))
        self.assertEqual((4, -4, 0), parsed['poses'][0][0])
        self.assertEqual((0, 0, 0), parsed['poses'][1][0])
        self.assertEqual((12, -4, 0), parsed['poses'][2][0])
        self.assertTrue(parsed['absolute_targets'])
        self.assertEqual([(-3, 5, -512)], rg3dc_probe.decoded_normals(stack_bytes(), parsed, 0))
        self.assertEqual(-2147483648, rg3dc_probe.signed32(2147483647 + 1))

    def test_flag_contradiction_and_invalid_key_refuse(self):
        for offset, value in ((76, 0x2012), (78, 3)):
            with self.subTest(offset=offset):
                data = stack_bytes()
                struct.pack_into('<H', data, offset, value)
                with self.assertRaises(ProbeError):
                    rg3dc_probe.parse(data)

    def test_cell_index_before_after_and_malformed_retention(self):
        for before in (False, True):
            with self.subTest(before=before):
                data = stack_bytes(before)
                parsed = rg3dc_probe.parse(data)
                cell = parsed['cell_index']
                self.assertTrue(cell['decoded'])
                self.assertEqual(0, cell['declaredCount'])
                self.assertEqual([{'x': -1, 'y': -2, 'z': -3, 'size': 0x5000, 'entries': [[0, 12]]}], cell['cells'])
                struct.pack_into('<i', data, parsed['gap'][0] + 18, 1)
                malformed = rg3dc_probe_json.extract(data)
                self.assertFalse(malformed['cell_index']['decoded'])
                self.assertEqual(parsed['gap'], tuple(malformed['gap']))
                self.assertIsNotNone(malformed['cell_index_sha256'])

    def test_classification_requires_independent_reproduction(self):
        probe = {'record_dwords': 3, 'plane_count': 1, 'planes': [{'index': 0, 'triangles': [[0, 1, 2]]}],
                 'frame_count': 2, 'unreferenced_points': 0, 'gap': (1, 24),
                 'uv_recovery': {'reproduced_by_frame': [0, 1]}}
        elements, native, _ = hop_a2.expected_stack(probe)
        self.assertEqual({'frame-block', 'frame:0:plane-data', 'cell-index'}, native)
        self.assertIn('frame:1:normals', elements)
        with self.assertRaises(common.OracleError):
            hop_a2.expected_stack({key: value for key, value in probe.items() if key != 'uv_recovery'})

    def test_stack_texture_dimensions_follow_resolution(self):
        self.assertEqual((32, 32), common.expected_texture_size({'kind': 'solid'}, 'Redguard', True))
        self.assertEqual((128, 16), common.expected_texture_size({'kind': 'image', 'width': 128, 'height': 16}, 'Redguard', True))
        self.assertEqual((64, 64), common.expected_texture_size({'kind': 'missing'}, 'Redguard', True))

    def test_changed_decoded_uv_is_detected_without_changing_raw_provenance(self):
        class Dump:
            def payload(self, *_args, **_kwargs):
                return None
        corner = {(0, 1): (7, 37, 5)}
        expected = hashlib.sha256(struct.pack('<iiihh', 0, 1, 7, 37, 5)).hexdigest()
        probe = {'uv_recovery': {'words': [{'plane': 0}]},
                 'decoded_uv_stream': {'rows': 1, 'sha256': expected}}
        with patch.object(common, 'reader_planes', return_value={}), \
                patch.object(common, 'repeated_point_layout', return_value={}), \
                patch.object(common, 'stored_corners', return_value=dict(corner)):
            result = hop_a7.decoded_uv_control(Dump(), probe, {})
        self.assertTrue(result['detected'])
        self.assertEqual((7, 37, 5), corner[(0, 1)])


if __name__ == '__main__':
    unittest.main()

"""Synthetic controls for the K2 independent probe's malleable-constraint identity repair."""
import struct
import sys
import unittest

sys.dont_write_bytecode = True
import nif_feature_probe as probe


class MalleableIdentityTests(unittest.TestCase):
    """Pin source block identity separately from the nested constraint subtype."""

    @staticmethod
    def read(subtype, floats):
        info = struct.pack('<4I', 2, 0xFFFFFFFF, 0xFFFFFFFF, 1)
        data = info + struct.pack('<I', subtype) + info + struct.pack('<%df' % len(floats), *floats)
        cursor = probe.Cur(data, 0, len(data), probe.Ctx(False, 0, [], []))
        row = {'type': 'bhkMalleableConstraint'}
        probe.lg_malleable(cursor, row)
        return row, cursor.p, len(data)

    def test_each_measured_subtype_preserves_block_identity(self):
        for subtype, count in ((2, 31), (7, 30), (8, 9)):
            with self.subTest(subtype=subtype):
                row, consumed, size = self.read(subtype, [0.0] * count + [0.25, 0.75])
                self.assertEqual(size, consumed)
                self.assertEqual('bhkMalleableConstraint', row['type'])
                self.assertEqual(subtype, row['constraintType'])
                self.assertEqual((0.25, 0.75), (row['tau'], row['damping']))
                wrong = dict(row)
                wrong['type'] = wrong.pop('constraintType')
                self.assertNotEqual(row['type'], wrong['type'])

    def test_unmeasured_subtype_still_refuses(self):
        with self.assertRaisesRegex(probe.ProbeError, 'layout is not measured'):
            self.read(0, [0.0] * 8)


if __name__ == '__main__':
    unittest.main()

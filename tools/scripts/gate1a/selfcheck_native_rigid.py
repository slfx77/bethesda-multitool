# SPDX-License-Identifier: 0BSD
"""Self-check of the native rigid oracle (``native_rigid``, ``native_rigid_nif``, ``hop_r``) on hand-built inputs.

Exit 1 on any failed expectation. Nothing here invokes an exporter or reads a corpus file. It proves the oracle can
fail: the engine model's own RE-29 controls disagree with it, its rounding bounds hold on random chains and are not
vacuous, a wrong quaternion exceeds the TRS allowance, and on the hand-built NIF / dump / GLB / package set of
``native_rigid_synthetic`` every planted fault (one ulp on an ancestor, a transposed rotation, a missing ancestor, a
scale applied twice, one ulp on an inverse bind or a vertex, flag 0x200, an unread collision object, a wrong
correspondence claim, a non-orthonormal chain under a normal) fails at its own place with its own kind, while the
pristine set passes every check.

The skinned draw (docs/formats/fnv-skinned-draw-20261008.md): on a Bethesda-drawn synthetic shape whose deformation
factor C is not the identity, the verified rule (C excluded) passes and the refuted near miss (C applied) FAILS, both on
the factor check and on the skinned normals; the pristine set (C = I) passes under both rules; and the same C != I shape
stays unproved when the draw is not established (no partition, no Bethesda shader property, not an FO3/FNV header). The
skinned-normal comparison itself is pinned on hand-built palettes.
"""

import copy
import json
import math
import os
import struct
import sys
import tempfile
import unittest
from fractions import Fraction

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import hop_r  # noqa: E402
import native_rigid as nr  # noqa: E402
import native_rigid_nif as nif  # noqa: E402
import native_rigid_synthetic as syn  # noqa: E402
import run_native_rigid  # noqa: E402
from dump_reader import Dump  # noqa: E402
from gate1a_common import HopResult, OracleError  # noqa: E402

RNG_SEED = 20261008


def random_rotation(rng):
    q = rng.normal(size=4)
    q /= np.linalg.norm(q)
    x, y, z, w = q
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def random_xf(rng, eps=0.0, unit_scale=False):
    R = random_rotation(rng) + rng.uniform(-eps, eps, size=(3, 3))
    s = 1.0 if unit_scale or rng.random() < 0.4 else rng.uniform(0.5, 2.0)
    return nr.Xf(R, rng.uniform(-100, 100, size=3), s)


def exact_column(xf):
    m = [[Fraction(0)] * 4 for _ in range(4)]
    for r in range(3):
        for c in range(3):
            m[r][c] = Fraction(float(xf.s)) * Fraction(float(xf.R[r, c]))
        m[r][3] = Fraction(float(xf.t[r]))
    m[3][3] = Fraction(1)
    return m


def exact_product(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]


def failing(result, fragment):
    """The first mismatch of the first failed check whose name contains ``fragment``, or None."""
    for check in result.checks:
        if fragment in check.name and check.passed is False:
            return check.mismatches[0]
    return None


class EngineModelTests(unittest.TestCase):
    def test_identity_parent_keeps_the_local_bits(self):
        rng = np.random.default_rng(RNG_SEED)
        for _ in range(50):
            local = random_xf(rng, 1e-3)
            world = nr.compose32(nr.Xf.identity(), local)
            self.assertEqual(world.R.view(np.uint32).tolist(), local.R.view(np.uint32).tolist())
            self.assertEqual(world.t.view(np.uint32).tolist(), local.t.view(np.uint32).tolist())
            self.assertEqual(nr.bits(world.s), nr.bits(local.s))

    def test_re29_controls_disagree_with_the_engine_sequence(self):
        rng = np.random.default_rng(RNG_SEED + 1)
        equal = {'LP': 0, 'transposeV': 0, 'assoc': 0, 'scaleFirst': 0}
        scale_first_unit, unit_pairs = 0, 0
        for _ in range(300):
            P, L = random_xf(rng, 1e-3), random_xf(rng, 1e-3)
            engine = nr.compose32(P, L)
            for variant in equal:
                other = nr.compose32(P, L, variant)
                same = (other.R.view(np.uint32).tolist() == engine.R.view(np.uint32).tolist()
                        and other.t.view(np.uint32).tolist() == engine.t.view(np.uint32).tolist())
                equal[variant] += same
                if variant == 'scaleFirst' and P.s == np.float32(1):
                    unit_pairs += 1
                    scale_first_unit += same
        self.assertEqual(0, equal['LP'], 'L*P order must never reproduce P*L on random pairs')
        self.assertEqual(0, equal['transposeV'], 'the transposed translation must never reproduce the engine')
        self.assertLess(equal['assoc'], 300, 'the other association must differ somewhere')
        self.assertLess(equal['scaleFirst'], 300, 'scale-first must differ somewhere')
        self.assertEqual(unit_pairs, scale_first_unit, 'scale-first coincides exactly when the parent scale is 1')

    def test_binary32_bound_holds_on_random_chains_and_is_not_vacuous(self):
        rng = np.random.default_rng(RNG_SEED + 2)
        worst_ratio = 0.0
        caught = {'LP': 0, 'transposeV': 0, 'assoc': 0, 'scaleFirst': 0}
        chains = 0
        for _ in range(150):
            chain = None
            wrong = {variant: None for variant in caught}
            depth = int(rng.integers(2, 13))
            for _depth in range(depth):
                local = random_xf(rng, 1e-3)
                for variant in caught:
                    wrong[variant] = local.copy() if wrong[variant] is None else nr.compose32(wrong[variant], local, variant)
                chain = nr.compose_reference(chain, local)
                diff = np.abs(chain.W32.column4() - chain.N)[:3, :]
                bound = (chain.B32 + chain.eN)[:3, :]
                self.assertTrue(np.all(diff <= bound), 'binary32 beyond its bound: %r > %r' % (diff.max(), bound.max()))
                worst_ratio = max(worst_ratio, float((diff / (bound + 1e-300)).max()))
            chains += 1
            bound = (chain.B32 + chain.eN)[:3, :]
            for variant, world in wrong.items():
                caught[variant] += bool(np.any(np.abs(world.column4() - chain.N)[:3, :] > bound))
        self.assertGreater(worst_ratio, 1e-3, 'the bound never comes close to the actual rounding: it is vacuous')
        # The algebraic errors (L*P order, transposed translation) are caught on every chain; the rounding-only
        # alternatives (other association, scale first: equal in exact arithmetic) stay inside the bound, as they must.
        self.assertEqual(chains, caught['LP'])
        self.assertEqual(chains, caught['transposeV'])
        self.assertEqual(0, caught['assoc'])
        self.assertEqual(0, caught['scaleFirst'])

    def test_float64_reference_within_its_bound_of_exact_rational_arithmetic(self):
        rng = np.random.default_rng(RNG_SEED + 3)
        for _ in range(12):
            chain, exact = None, None
            for _depth in range(int(rng.integers(1, 6))):
                local = random_xf(rng, 1e-3)
                chain = nr.compose_reference(chain, local)
                exact = exact_column(local) if exact is None else exact_product(exact, exact_column(local))
                for r in range(3):
                    for c in range(4):
                        self.assertLessEqual(abs(Fraction(float(chain.N[r, c])) - exact[r][c]), Fraction(float(chain.eN[r, c])))


class TrsAllowanceTests(unittest.TestCase):
    def sweep_cases(self, rng):
        for axis in (np.array([1.0, 0, 0]), np.array([0, 1.0, 0]), np.array([0, 0, 1.0])):
            for angle in (math.pi - 1e-3, math.pi, 0.5 * math.pi):
                K = np.array([[0, -axis[2], axis[1]], [axis[2], 0, -axis[0]], [-axis[1], axis[0], 0]])
                yield np.eye(3) + math.sin(angle) * K + (1 - math.cos(angle)) * (K @ K)
        for _ in range(1500):
            yield random_rotation(rng)

    def test_quaternion_of_a_near_orthonormal_matrix_stays_inside_the_allowance(self):
        rng = np.random.default_rng(RNG_SEED + 4)
        worst = 0.0
        for R in self.sweep_cases(rng):
            for eps in (0.0, 1e-7, 1e-6, 3e-6):
                stored = nr.Xf(R + rng.uniform(-eps, eps, size=(3, 3)), (0, 0, 0), 1.0)
                E = stored.orthonormality_error()
                if E > nr.TRS_ORTHONORMAL_TOLERANCE:
                    continue
                q = syn.quaternion_of(stored.R.astype(np.float64))
                deviation = float(np.max(np.abs(nr.quaternion_matrix(q) - stored.R.astype(np.float64))))
                tau = nr.trs_rotation_allowance(E, q)
                self.assertLessEqual(deviation, tau, 'E %.3g deviation %.3g allowance %.3g' % (E, deviation, tau))
                worst = max(worst, deviation / tau)
        self.assertLess(worst, 0.5, 'the allowance must keep a margin of two over the sweep (worst %.3f)' % worst)

    def test_wrong_quaternions_exceed_the_allowance(self):
        rng = np.random.default_rng(RNG_SEED + 5)
        for _ in range(100):
            R = random_rotation(rng)
            stored = nr.Xf(R, (0, 0, 0), 1.0)
            if float(np.max(np.abs(R - R.T))) < 1e-2:
                continue
            x, y, z, w = syn.quaternion_of(stored.R.astype(np.float64))
            E = stored.orthonormality_error()
            conjugate = nr.quaternion_matrix([-x, -y, -z, w])
            self.assertGreater(float(np.max(np.abs(conjugate - stored.R))), nr.trs_rotation_allowance(E, [x, y, z, w]))
            turned = nr.quaternion_matrix([x + 1e-4, y, z, w])
            self.assertGreater(float(np.max(np.abs(turned - stored.R))), nr.trs_rotation_allowance(E, [x, y, z, w]))


class LocalAllowanceTests(unittest.TestCase):
    def setUp(self):
        self.native = nr.Xf(syn.rot_x(40), (10, -2, 0.5), 1.5)
        self.matrix = nr.OutputLocal('matrix', matrix=nr.expected_matrix_bits(self.native))
        trs = syn.trs_of(self.native)
        self.trs = nr.OutputLocal('trs', translation=trs['translation'], rotation=trs['rotation'], scale=trs['scale'])

    def kind(self, local, native=None):
        problem, _allowance, _data = nr.local_allowance(native or self.native, local)
        return None if problem is None else problem.kind

    def test_matrix_bits(self):
        self.assertIsNone(self.kind(self.matrix))
        for index in (0, 5, 12):
            bad = copy.deepcopy(self.matrix)
            bad.matrix[index] = nr.next_ulp(bad.matrix[index])
            self.assertEqual('matrix', self.kind(bad))
        twice = copy.deepcopy(self.matrix)
        for index in (0, 1, 2, 4, 5, 6, 8, 9, 10):
            twice.matrix[index] = np.float32(twice.matrix[index] * self.native.s)
        self.assertEqual('matrix', self.kind(twice))

    def test_trs_fields(self):
        self.assertIsNone(self.kind(self.trs))
        bad = copy.deepcopy(self.trs)
        bad.translation[1] = nr.next_ulp(bad.translation[1])
        self.assertEqual('translation', self.kind(bad))
        bad = copy.deepcopy(self.trs)
        bad.scale = bad.scale * np.float32(self.native.s)
        self.assertEqual('scale', self.kind(bad))
        bad = copy.deepcopy(self.trs)
        bad.rotation = np.asarray([-bad.rotation[0], -bad.rotation[1], -bad.rotation[2], bad.rotation[3]], dtype=np.float32)
        self.assertEqual('rotation', self.kind(bad))

    def test_reflection_is_a_negated_scale(self):
        mirrored = nr.Xf(-syn.rot_z(30), (1, 2, 3), 2.0)
        trs = syn.trs_of(mirrored)
        self.assertEqual(-2.0, trs['scale'][0])
        local = nr.OutputLocal('trs', translation=trs['translation'], rotation=trs['rotation'], scale=trs['scale'])
        self.assertIsNone(self.kind(local, mirrored))
        local.scale = -local.scale
        self.assertEqual('scale', self.kind(local, mirrored))

    def test_trs_cannot_stand_for_a_linear_slot(self):
        sheared = nr.Xf(syn.rot_x(15) + syn.SHEAR, (0, 3, 0), 1.0)
        trs = syn.trs_of(sheared)
        local = nr.OutputLocal('trs', translation=trs['translation'], rotation=trs['rotation'], scale=trs['scale'])
        self.assertEqual('form', self.kind(local, sheared))
        self.assertIsNone(self.kind(nr.OutputLocal('matrix', matrix=nr.expected_matrix_bits(sheared)), sheared))

    def test_camera_basis_is_an_exact_proper_permutation(self):
        stored = nr.Xf(np.array([[0, 0, 1], [0, 1, 0], [-1, 0, 0]]), (4, 5, 6), 1.0)
        turned = hop_r.nif_camera_basis(stored)
        self.assertTrue(np.array_equal(np.eye(3, dtype=np.float32), turned.R), turned.R)
        rng = np.random.default_rng(RNG_SEED + 6)
        for _ in range(20):
            local = random_xf(rng, 1e-3)
            turned = hop_r.nif_camera_basis(local)
            self.assertEqual(local.R[:, 2].tolist(), turned.R[:, 0].tolist())
            self.assertEqual((-local.R[:, 0]).tolist(), turned.R[:, 2].tolist())
            self.assertAlmostEqual(local.determinant(), turned.determinant(), places=6)


class NormalAndFactorTests(unittest.TestCase):
    def test_normals(self):
        N = nr.Xf(syn.rot_z(30), (1, 2, 3), 1.25).column4()
        normals = np.array([[0, 0, 1], [0.6, 0.8, 0], [1, 0, 0]], dtype=np.float32)
        status, _data = nr.compare_normals(N, np.zeros((4, 4)), N, 0.0, normals)
        self.assertEqual('pass', status)
        turned = N.copy()
        turned[:3, :3] = turned[:3, :3] @ syn.rot_x(1.0)
        status, _data = nr.compare_normals(turned, np.zeros((4, 4)), N, 0.0, normals)
        self.assertEqual('fail', status)
        sheared = N.copy()
        sheared[:3, :3] = sheared[:3, :3] @ (np.eye(3) + np.array([[0, 1e-2, 0], [0, 0, 0], [0, 0, 0]]))
        status, data = nr.compare_normals(sheared, np.zeros((4, 4)), sheared, 1e-2, normals)
        self.assertEqual('unproved', status, data)

    def test_skinned_normals_follow_the_read_rule(self):
        """normalize(sum w (s R) n) on hand palettes: equal palettes pass, a 1-degree turn of one output palette fails at
        a vertex it weights, a rotated C under the refuted rule fails, a weighted joint outside the palette fails, and a
        blend that sends the normal to zero is unproved."""
        a = np.eye(4)
        b = np.eye(4)
        b[:3, :3] = 2.0 * syn.rot_z(40)
        b[:3, 3] = (5, -3, 2)
        palettes = np.stack([a, b])
        bounds = np.full((2, 4, 4), 1e-9)
        joints = np.array([[0, 1], [0, 1], [1, 0]])
        weights = np.array([[1.0, 0.0], [0.5, 0.5], [1.0, 0.0]])
        normals = np.array([[0, 1, 0], [0.6, 0, 0.8], [0, 0, 1]], dtype=np.float32)
        status, data = nr.compare_skinned_normals(palettes, palettes, bounds, joints, weights, normals, normals)
        self.assertEqual('pass', status, data)
        self.assertEqual(3, data['judged'])
        # The blended vertex is not a similarity (identity + 2 Rz(40)), so the inverse-transpose rule differs there.
        self.assertGreater(data['maximumInverseTransposeSpread'], 1e-2)
        turned = palettes.copy()
        turned[1, :3, :3] = turned[1, :3, :3] @ syn.rot_x(1.0)
        status, data = nr.compare_skinned_normals(palettes, turned, bounds, joints, weights, normals, normals)
        self.assertEqual('fail', status, data)
        self.assertIn(data['offender'], (1, 2))
        C = np.eye(4)
        C[:3, :3] = syn.rot_y(2.5)
        C[:3, 3] = (0, -4.18, 0.09)
        status, data = nr.compare_skinned_normals(palettes, palettes, bounds, joints, weights, normals, normals, C)
        self.assertEqual('fail', status, data)
        translation_only = np.eye(4)
        translation_only[:3, 3] = (1.49, 0, 0)
        status, data = nr.compare_skinned_normals(palettes, palettes, bounds, joints, weights, normals, normals, translation_only)
        self.assertEqual('pass', status, 'a pure translation C cannot move a normal')
        status, data = nr.compare_skinned_normals(palettes, palettes, bounds, np.array([[0, 2], [0, 1], [1, 0]]),
                                                  np.array([[0.5, 0.5], [0.5, 0.5], [1.0, 0.0]]), normals, normals)
        self.assertEqual('fail', status)
        self.assertIn('outside', data['reason'])
        opposite = np.stack([a, -a])
        status, data = nr.compare_skinned_normals(opposite, opposite, bounds, np.array([[0, 1]]), np.array([[0.5, 0.5]]),
                                                  normals[:1], normals[:1])
        self.assertEqual('unproved', status, data)

    def test_factor_magnitude(self):
        C = np.eye(4)
        C[:3, :3] = 1.25 * syn.rot_x(2.5)
        C[:3, 3] = (0, -4.1773, 0.0911)
        length, degrees, scale = nr.factor_magnitude(C)
        self.assertAlmostEqual(math.hypot(4.1773, 0.0911), length, places=9)
        self.assertAlmostEqual(2.5, degrees, places=6)
        self.assertAlmostEqual(1.25, scale, places=12)

    def test_deformation_factor(self):
        root = nr.Xf(syn.rot_z(30), (1, 2, 3), 1.0).column4()
        linear, translation, allow_linear, allow_t = nr.deformation_factor(root, nr.Xf.identity(), root)
        self.assertLessEqual(linear, allow_linear)
        self.assertLessEqual(translation, allow_t)
        shifted = root @ nr.Xf.identity().column4()
        shifted[:3, 3] += root[:3, :3] @ np.array([0.5, 0, 0])
        _linear, translation, _al, allow_t = nr.deformation_factor(shifted, nr.Xf.identity(), root)
        self.assertGreater(translation, allow_t)
        self.assertAlmostEqual(float(np.max(np.abs(root[:3, :3] @ np.array([0.5, 0, 0])))), translation, places=6)


class SyntheticSetTests(unittest.TestCase):
    """End to end through NIF bytes the independent probe walks."""

    def run_set(self, skinned_rule=nr.SKINNED_RULE_VERIFIED, controls=True, **options):
        with tempfile.TemporaryDirectory(prefix='native-rigid-') as work:
            sample = syn.write_set(work, **options)
            sample['glbAll'] = sample['glb']
            return hop_r.run(sample, work, controls=controls, skinned_rule=skinned_rule)

    def factor_rows(self, result, label):
        check = next(c for c in result.checks if c.name.startswith('[%s] ' % label) and 'deformation-space' in c.name)
        return check, check.data.get('rows') or []

    def geometry(self, result, label):
        return next(c for c in result.checks if c.name.startswith('[%s] ' % label) and 'retained positions' in c.name)

    def assertPristine(self, result):
        self.assertIsNone(result.error, result.traceback or result.error)
        failed = [(c.name, c.mismatches[0]) for c in result.checks if c.passed is False]
        self.assertEqual([], failed)
        undetected = [c['name'] for c in result.controls if c['detected'] is not True]
        self.assertEqual([], undetected)
        self.assertEqual(12, len(result.controls))

    def test_pristine_set_passes_and_every_control_is_detected(self):
        with tempfile.TemporaryDirectory(prefix='native-rigid-') as work:
            sample = syn.write_set(work)
            sample['glbAll'] = sample['glb']
            result = hop_r.run(sample, work)
        self.assertPristine(result)
        passed = {c.name for c in result.checks if c.passed}
        for label in ('GLB Default', 'GLB All', 'package'):
            for fragment in ('worlds against', 'skin palettes', 'deformation-space', 'retained positions'):
                self.assertTrue(any(name.startswith('[%s] ' % label) and fragment in name for name in passed), (label, fragment))
            check, rows = self.factor_rows(result, label)
            self.assertEqual(['identity'], [row['status'] for row in rows], label)
            self.assertTrue(rows[0]['bethesdaDraw']['established'], rows[0])
            geometry = self.geometry(result, label)
            self.assertEqual(1, geometry.data['skinnedNormalPrimitives'], label)
            self.assertEqual(3, geometry.data['skinnedNormals'], label)

    # A shape node moved after binding: C = Root X inverse(Root) carries a 10-degree turn and a translation.
    MOVED_SHAPE = {6: nr.Xf(syn.rot_z(10), (0.5, 0, 0), 1.0)}

    def test_overall_transform_is_excluded_by_the_verified_skinned_draw(self):
        result = self.run_set(locals_override=self.MOVED_SHAPE)
        self.assertPristine(result)
        for label in ('GLB Default', 'GLB All', 'package'):
            check, rows = self.factor_rows(result, label)
            self.assertTrue(check.passed, label)
            self.assertEqual(['excluded'], [row['status'] for row in rows], label)
            self.assertAlmostEqual(10.0, rows[0]['rotationDegrees'], places=4)
            self.assertIn('PC: read', rows[0]['bethesdaDraw']['basis'])
            geometry = self.geometry(result, label)
            self.assertEqual(3, geometry.data['skinnedNormals'], label)
            self.assertGreater(geometry.data['maximumOffsetIfCApplied'], 0.5, label)

    def test_overall_transform_applied_variant_fails(self):
        result = self.run_set(locals_override=self.MOVED_SHAPE, skinned_rule=nr.SKINNED_RULE_APPLIES_C, controls=False)
        self.assertIsNone(result.error, result.traceback or result.error)
        for label in ('GLB Default', 'GLB All', 'package'):
            mismatch = failing(result, '[%s] skin deformation-space' % label)
            self.assertIsNotNone(mismatch, label)
            self.assertEqual(('skins/0', nr.DEFORMATION_FACTOR), (mismatch.where, mismatch.kind), label)
            mismatch = failing(result, '[%s] retained positions' % label)
            self.assertIsNotNone(mismatch, label)
            self.assertEqual(('nodes/5/primitives/0', 'skinned-normal'), (mismatch.where, mismatch.kind), label)

    def test_identity_factor_passes_under_both_rules(self):
        for rule in nr.SKINNED_RULES:
            result = self.run_set(skinned_rule=rule, controls=False)
            self.assertIsNone(result.error, result.traceback or result.error)
            self.assertEqual([], [(c.name, c.mismatches[0]) for c in result.checks if c.passed is False], rule)
            self.assertEqual(['identity'], [row['status'] for row in self.factor_rows(result, 'package')[1]], rule)

    def test_overall_transform_unproved_where_the_draw_is_not_established(self):
        original = dict(nif.SKINNED_DRAW_READ)
        cases = (('no NiSkinPartition', {'skin_partition_link': False}),
                 ('no Bethesda shader property', {'skin_shader': False}),
                 ('not an FO3/FNV file', {}))
        try:
            for category, options in cases:
                if category == 'not an FO3/FNV file':
                    nif.SKINNED_DRAW_READ.clear()
                result = self.run_set(locals_override=self.MOVED_SHAPE, controls=False, **options)
                for label in ('GLB Default', 'package'):
                    mismatch = failing(result, '[%s] skin deformation-space' % label)
                    self.assertIsNotNone(mismatch, (category, label))
                    self.assertEqual(nr.UNSUPPORTED, mismatch.kind, category)
                    self.assertIn('first: %s:' % category, mismatch.detail)
                    geometry = self.geometry(result, label)
                    self.assertEqual(0, geometry.data['skinnedNormals'], category)
                    self.assertEqual(1, geometry.data['skinnedNormalsNotJudged'], category)
                # The same shape with C = I needs no draw rule: every read path agrees.
                result = self.run_set(controls=False, **options)
                self.assertEqual([], [(c.name, c.mismatches[0]) for c in result.checks if c.passed is False], category)
        finally:
            nif.SKINNED_DRAW_READ.clear()
            nif.SKINNED_DRAW_READ.update(original)

    def test_ps3_basis_is_recorded_as_carried_over(self):
        result = self.run_set(locals_override=self.MOVED_SHAPE, controls=False, platform='ps3')
        rows = self.factor_rows(result, 'package')[1]
        # The synthetic file is little-endian, so its basis is PC whatever the manifest says; a big-endian PS3 file
        # takes the carried-over basis (checked through NifScene directly).
        self.assertIn('PC: read', rows[0]['bethesdaDraw']['basis'])
        scene = nif.NifScene(syn.build_nif()[0])
        scene.big_endian = True
        walked = scene.skin(8)
        self.assertIn('PS3: not read', scene.bethesda_skinned_draw(6, walked, 'ps3')['basis'])
        self.assertIn('X360: read', scene.bethesda_skinned_draw(6, walked, 'x360')['basis'])
        self.assertTrue(scene.bethesda_skinned_draw(6, walked, 'ps3')['established'])

    def test_flag_0x200_makes_the_chain_unproved(self):
        result = self.run_set(flags={1: 14 | nif.FLAG_WORLD_IS_PARENT})
        mismatch = failing(result, '[GLB Default] the engine rule applies')
        self.assertEqual(('nodes/1', nr.UNSUPPORTED), (mismatch.where, mismatch.kind))
        self.assertIn('2 of 6', mismatch.detail)

    def test_unread_collision_object_is_unproved_and_blend_is_read(self):
        original = nif.NifScene.collision_type
        try:
            nif.NifScene.collision_type = lambda self, index: 'bhkCollisionObject' if index == 1 else None
            mismatch = failing(self.run_set(), '[package] the engine rule applies')
            self.assertEqual(('nodes/1', nr.UNSUPPORTED), (mismatch.where, mismatch.kind))
            nif.NifScene.collision_type = lambda self, index: 'bhkBlendCollisionObject' if index == 1 else None
            self.assertIsNone(failing(self.run_set(), 'the engine rule applies'))
        finally:
            nif.NifScene.collision_type = original

    def test_wrong_correspondence_claims_fail(self):
        def shift_offset(envelope):
            for state in envelope['document']['nativeStates']:
                payload = json.loads(state['payloadJson'])
                if payload.get('index') == 1:
                    payload['offset'] += 1
                    state['payloadJson'] = json.dumps(payload)
        result = self.run_set(mutate_dump=shift_offset)
        self.assertEqual('correspondence', failing(result, 'verified node correspondence').kind)
        self.assertEqual(nr.UNSUPPORTED, failing(result, '[GLB Default] the engine rule applies').kind)

        def swap_claim(envelope):
            for state in envelope['document']['nativeStates']:
                payload = json.loads(state['payloadJson'])
                if payload.get('index') == 4:
                    payload['node']['occurrences'] = [4]
                elif payload.get('index') == 5:
                    payload['node']['occurrences'] = [3]
                else:
                    continue
                state['payloadJson'] = json.dumps(payload)
        self.assertEqual('correspondence', failing(self.run_set(mutate_dump=swap_claim), 'verified node correspondence').kind)

    def test_one_ulp_on_a_stored_vertex_fails_retention(self):
        def bump(entries):
            for index, (name, data) in enumerate(entries):
                if name.endswith('mesh_0000_prim_0000.position.bin'):
                    values = np.frombuffer(data, dtype='<f4').copy()
                    values[4] = nr.next_ulp(values[4])
                    entries[index] = (name, values.tobytes())
        mismatch = failing(self.run_set(mutate_package_entries=bump), '[package] retained positions')
        self.assertEqual(('nodes/2/primitives/0', 'position'), (mismatch.where, mismatch.kind))

    def test_one_ulp_on_an_inverse_bind_fails_the_palette(self):
        def bump_package(manifest):
            manifest['skins'][0]['inverseBinds'][1][13] = float(nr.next_ulp(manifest['skins'][0]['inverseBinds'][1][13]))
        mismatch = failing(self.run_set(mutate_package=bump_package), '[package] skin palettes')
        self.assertEqual(('skins/0/inverseBinds/1', 'bits'), (mismatch.where, mismatch.kind))

        def bump_glb(data):
            length = struct.unpack_from('<I', data, 12)[0]
            document = json.loads(data[20:20 + length])
            accessor = document['accessors'][document['skins'][0]['inverseBindMatrices']]
            view = document['bufferViews'][accessor['bufferView']]
            offset = 20 + length + 8 + view['byteOffset'] + 4 * 13
            value = struct.unpack_from('<f', data, offset)[0]
            patched = bytearray(data)
            struct.pack_into('<f', patched, offset, float(nr.next_ulp(value)))
            return bytes(patched)
        mismatch = failing(self.run_set(mutate_glb_bytes=bump_glb), '[GLB Default] skin palettes')
        self.assertEqual(('skins/0/inverseBinds/0', 'bits'), (mismatch.where, mismatch.kind))

    def test_normal_under_a_linear_slot_is_unproved(self):
        sheared = nr.Xf(syn.rot_y(25) + np.array([[0, 5e-3, 0], [0, 0, 0], [0, 0, 0]]), (0, 5, 0), 0.75)
        result = self.run_set(locals_override={2: sheared})
        mismatch = failing(result, '[GLB Default] retained positions')
        self.assertEqual(nr.UNSUPPORTED, mismatch.kind)
        self.assertIsNone(failing(result, '[GLB Default] worlds against'))

    def test_missing_identity_ancestor_is_seen_by_the_structure_check_only(self):
        def reparent(glb_json):
            glb_json['nodes'][3]['children'] = []
            glb_json['nodes'][0]['children'].append(4)
        result = self.run_set(locals_override={4: nr.Xf.identity()}, mutate_glb=reparent)
        self.assertEqual(('nodes/4', 'parent'), (failing(result, '[GLB Default] retained nodes keep').where,
                                                 failing(result, '[GLB Default] retained nodes keep').kind))
        self.assertIsNone(failing(result, '[GLB Default] worlds against'))


class FormatAgnosticTests(unittest.TestCase):
    """Rigid skin bindings and the composition-free rule, on a document that is not a NIF."""

    def make(self, work, joint_local, rigid_local_glb, rigid_parent_glb=0, granny=False):
        identity = list(nr.IDENTITY16)
        inverse = list(identity)
        inverse[12] = -1.0
        nodes = [{'name': 'joint', 'children': [1], 'localTransform': joint_local, 'meshIndex': None, 'skinIndex': None, 'role': 'Joint'},
                 {'name': 'rigid', 'children': [], 'localTransform': identity, 'meshIndex': 0, 'skinIndex': None,
                  'rigidSkinBinding': {'skinIndex': 0, 'jointIndex': 0}}]
        if granny:
            nodes[0]['granny2Transform'] = {'flags': 0}
        vertex = {'position': [0, 0, 0], 'normal': [0, 0, 1], 'color': [1, 1, 1, 1], 'texCoord': [0, 0]}
        document = {'sourceFormat': 'synthetic.other', 'nodes': nodes, 'scenes': [{'rootNodeIndices': [0]}], 'defaultSceneIndex': 0,
                    'meshes': [{'name': 'm', 'primitives': [{'name': 'p', 'vertices': [vertex] * 3, 'indices': [0, 1, 2],
                                                             'materialIndex': None, 'purpose': 'Render'}]}],
                    'materials': [], 'images': [], 'layerSets': [], 'animations': [],
                    'skins': [{'name': 's', 'jointNodeIndices': [0], 'inverseBindMatrices': [inverse]}]}
        path = os.path.join(work, 'dump.json')
        with open(path, 'w', encoding='utf-8') as stream:
            json.dump({'schemaVersion': 1, 'document': document}, stream)
        dump = Dump(path)
        native = hop_r.Native({'dump': path}, dump)
        glb_nodes = [{'name': 'joint', 'matrix': joint_local}, {'name': 'rigid', 'mesh': 0}]
        if rigid_local_glb is not None:
            glb_nodes[1]['matrix'] = rigid_local_glb
        if rigid_parent_glb == 0:
            glb_nodes[0]['children'] = [1]
        view = hop_r.OutputView.from_glb('GLB Default', {'nodes': glb_nodes, 'meshes': [{'primitives': []}]}, 2, None)
        result = HopResult('R', 'format-agnostic')
        hop_r.evaluate(result, native, view, [0, 1], [])
        return result, inverse

    def test_rigid_binding(self):
        joint = list(nr.IDENTITY16)
        joint[12:15] = [1.0, 2.0, 3.0]
        with tempfile.TemporaryDirectory(prefix='native-rigid-') as work:
            inverse = list(nr.IDENTITY16)
            inverse[12] = -1.0
            result, _ = self.make(work, joint, inverse)
            self.assertIsNone(failing(result, 'rigid skin bindings'))
            self.assertTrue(any(c.passed and 'rigid skin bindings' in c.name for c in result.checks))
            result, _ = self.make(work, joint, None)
            self.assertEqual(('nodes/1', 'matrix'), (failing(result, 'rigid skin bindings').where, failing(result, 'rigid skin bindings').kind))
            result, _ = self.make(work, joint, inverse, rigid_parent_glb=None)
            self.assertEqual('parent', failing(result, 'rigid skin bindings').kind)
            result, _ = self.make(work, joint, inverse, granny=True)
            self.assertEqual(nr.UNSUPPORTED, failing(result, 'rigid skin bindings').kind)

    def test_composition_free(self):
        identity = list(nr.IDENTITY16)
        moved = list(identity)
        moved[12] = 5.0
        with tempfile.TemporaryDirectory(prefix='native-rigid-') as work:
            result, inverse = self.make(work, identity, None)
            self.assertIsNone(failing(result, 'composition-free'))
            result, _ = self.make(work, moved, inverse)
            mismatch = failing(result, 'composition-free')
            self.assertEqual(('nodes/1', nr.UNSUPPORTED), (mismatch.where, mismatch.kind))


class SourceAndDriverTests(unittest.TestCase):
    def test_source_pin_and_walk_refusals(self):
        with tempfile.TemporaryDirectory(prefix='native-rigid-') as work:
            sample = syn.write_set(work)
            with self.assertRaises(OracleError):
                nif.read_source_bytes(dict(sample, sha256='0' * 64))
            data, _label = nif.read_source_bytes(sample)
            with self.assertRaises(OracleError):
                nif.NifScene(data[:200])

    def test_skeleton_documents_use_the_structural_walk(self):
        def as_animation(envelope):
            document = envelope['document']
            document['nativeStates'] = [s for s in document['nativeStates'] if s['kind'] != 'bmt.nif.block']
            document['nativeStates'].append({'target': {'kind': 'Document'}, 'kind': 'bmt.nif.animation.skeleton', 'version': 1,
                                             'payloadJson': json.dumps({'path': 'source.nif', 'sha256': PIN[0],
                                                                        'provenance': WORK[0]})})
        with tempfile.TemporaryDirectory(prefix='native-rigid-') as work:
            data = syn.build_nif()[0]
            import hashlib
            PIN[0], WORK[0] = hashlib.sha256(data).hexdigest(), work
            sample = syn.write_set(work, mutate_dump=as_animation)
            result = hop_r.run(sample, work, controls=False)
            self.assertIsNone(result.error, result.traceback)
            self.assertEqual([], [(c.name, c.mismatches[0]) for c in result.checks if c.passed is False])

            def rename(envelope):
                as_animation(envelope)
                envelope['document']['nodes'][3]['name'] = 'Elsewhere'
            sample = syn.write_set(work, mutate_dump=rename)
            self.assertEqual('correspondence', failing(hop_r.run(sample, work, controls=False), 'verified node correspondence').kind)

    def test_synthetic_exercise_dispatch(self):
        for label in ('GLB Default', 'GLB All', 'package'):
            for control in hop_r.CONTROLS:
                exercise = hop_r.synthetic_control_exercise('%s: %s' % (label, control))
                self.assertTrue(exercise['detected'], exercise)
                self.assertTrue(exercise['pristinePassed'], exercise)
        self.assertIsNone(hop_r.synthetic_control_exercise('GLB Default: not a control'))

    def test_tally_counts_unsupported_reasons(self):
        receipts = [{'hops': {'R': {'checks': [
            {'name': '[package] the engine rule applies to every retained node', 'status': 'fail',
             'firstMismatch': {'kind': nr.UNSUPPORTED, 'detail': '2 of 3 retained nodes are unproved; first: collision object x: y'}},
            {'name': '[package] worlds against the engine composition of the walked chain', 'status': 'pass', 'firstMismatch': None}]}}}]
        families, unsupported = run_native_rigid.tally(receipts)
        self.assertEqual(1, families['the engine rule applies to every retained node']['unsupported'])
        self.assertEqual({'the engine rule applies to every retained node | collision object x': 1}, dict(unsupported))


PIN, WORK = [None], [None]


if __name__ == '__main__':
    unittest.main()

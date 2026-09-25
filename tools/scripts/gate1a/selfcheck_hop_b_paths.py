# SPDX-License-Identifier: 0BSD
"""Self-check of hop B's zero-normal, tangent, fidelity-row and control paths on a hand-built GLB, dump and report.

No produced artifact of the 2026-09-24 manifest reaches these paths (no GLB sample has a zero-normal lane, the one dump
with unreferenced zero normals is refused for its zero tangents, and no dump carries a morph target with tangent
deltas), so this file is the only evidence that they behave. Exit status 1 on any failed expectation.

The artifact set (the dump, the GLB the writer would emit for it, the fidelity report) is built by ``gate1a_synthetic``,
the one implementation shared with ``hop_b.synthetic_control_exercise`` (which the gate driver runs for a control no
corpus sample reaches); this file exercises its variants and, in its last section, the driver's exercise itself.
``gate1a_synthetic`` describes the two primitives ``prim`` and ``plain``.

Cases: the pristine accessor check passes and records the counts; an unnormalized tangent, a wrong placeholder (also
a -0 placeholder), a non-unit reconstructed lane (scaled by 1 + 5e-6, inside the old np.allclose tolerance) fail while
the float32 rounding of a double unit direction passes; an invalid tangent in the dump beside an existing GLB fails as
unsupported; the fidelity rows the writer would emit pass, and every row the writer can never emit fails (a
normalized or preserved row on the zero-lane primitive, a reconstruction row with zero counts or a placeholder row on
the plain primitive, a missing placeholder row, a normal-direction-absent row, a morph-tangent row on a target without
tangent deltas or on a primitive whose tangents did not change, a missing one on t2); both accessor controls are
detected at exactly the mutated stream, and read not applicable when the pristine check already fails at that stream
(an unsupported tangent basis for the w-flip, a wrong non-zero normal lane for the placeholder, a wrong other tangent
lane for the w-flip) or ahead of it (a wrong POSITION); the driver's synthetic exercise detects both controls on the
pristine set and reads NOT detected on a set that drifted from writer_rules (a wrong stored TANGENT lane, a fidelity
report missing a row) even where the control's own verdict is a detection.
"""

import copy
import json
import os
import struct
import sys
import tempfile

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import gate1a_synthetic as synthetic  # noqa: E402
import hop_b  # noqa: E402
import writer_rules as rules  # noqa: E402
from dump_reader import Dump  # noqa: E402
from gate1a_common import HopResult, bits_equal, sha256_bytes, sha256_file  # noqa: E402
from gate1a_synthetic import A, B, build_glb, row  # noqa: E402
from glb_reader import Glb  # noqa: E402

FAILURES = []


def expect(condition, message):
    if not condition:
        FAILURES.append(message)
        print('FAIL: ' + message)
    else:
        print('ok:   ' + message)


def main():
    work = tempfile.mkdtemp(prefix='gate1a-hop-b-paths-')
    pristine = synthetic.write_pristine_set(work)
    dump = synthetic.dump_document()
    d = pristine['dumpObject']
    prim_a = d.meshes[0]['primitives'][0]
    prim_b = d.meshes[0]['primitives'][1]
    expected_ta, t_deg, t_changed, t_invalid = rules.normalize_tangents(prim_a.tangents)
    expected_tb, _, b_changed, _ = rules.normalize_tangents(prim_b.tangents)
    expected_na, _, _, zero = rules.normalize_normals(prim_a.normals, prim_a.normal_mode)
    expect(t_changed and t_invalid == 0 and 6.8e-7 < t_deg < 6.9e-7 and expected_ta[1].tolist() == [np.float32(0.6), np.float32(0.8), 0, 1],
           'prim tangent rule: lane 1 normalized to (0.6f, 0.8f, 0, 1), %r degrees' % t_deg)
    expect(not b_changed, 'plain tangent rule: nothing changes')
    expect(zero == [2, 3] and expected_na[1].tolist() == [0, 0, 1], 'prim normal rule: zero lanes [2, 3], lane 1 normalized')
    expect(hop_b.expected_normals_row(prim_a) == ('geometry.zero-normals-reconstructed', 1, 1, True), 'expected_normals_row(prim): reconstructed, M 1, N 1, changed')
    expect(hop_b.expected_normals_row(prim_b) == ('geometry.normals-preserved', 0, 0, False), 'expected_normals_row(plain): preserved')

    expect(bits_equal(expected_ta, pristine['expectedTangents'][0]) and bits_equal(expected_tb, pristine['expectedTangents'][1])
           and pristine['tangentDegrees'] == t_deg, 'the synthetic set carries the tangents and direction error the rule derives')
    a_normals = synthetic.A_WRITTEN_NORMALS  # lane 2 "reconstructed" (unit), lane 3 UnitY
    b_normals = synthetic.B_WRITTEN_NORMALS
    good_rows = pristine['rows']
    good_glb = pristine['glbBytes']
    expect(good_glb == build_glb([expected_ta, expected_tb], [a_normals, b_normals], good_rows) and sha256_bytes(good_glb) == pristine['sha256']['glb'],
           'the synthetic set GLB is build_glb of the rule values, SHA-256 %s' % pristine['sha256']['glb'])
    glb = Glb(good_glb)
    pairing = hop_b.GlbDumpPairing(glb, d)
    label_a = 'meshes/0/primitives/0 (prim)'

    def geometry(glb_bytes, dump_obj=d, pair=pairing):
        r = HopResult('B', 'synthetic')
        hop_b.check_geometry(r, Glb(glb_bytes), dump_obj, pair)
        c = r.checks[-1]
        return c.passed, (c.mismatches[0].where + ': ' + c.mismatches[0].detail) if c.mismatches else c.detail, c.data, c

    # 1. Accessors.
    p, detail, data, _ = geometry(good_glb)
    expect(p is True, 'pristine GLB passes the accessor check: %s' % detail)
    expect(data.get('tangentsMaxDegrees', {}).get(label_a) == t_deg, 'tangentsMaxDegrees recorded (%r)' % data.get('tangentsMaxDegrees'))
    expect(data.get('reconstructedNormals') == [{'primitive': label_a, 'count': 2, 'unreferenced': 1, 'reconstructed': 1, 'unitLength': True}],
           'zero-normal counts recorded: %r' % data.get('reconstructedNormals'))
    p, detail, _, _ = geometry(build_glb([A['tangents'], expected_tb], [a_normals, b_normals], good_rows))
    expect(p is False and detail.startswith(label_a + '/TANGENT:') and 'at [1, 0]' in detail, 'unnormalized tangent lane 1 is a TANGENT value mismatch: %s' % detail)
    p, detail, _, _ = geometry(build_glb([expected_ta, expected_tb], [[[0, 0, 1], [0, 0, 1], [0.6, 0.8, 0], [1, 0, 0]], b_normals], good_rows))
    expect(p is False and detail.startswith(label_a + '/' + hop_b.PLACEHOLDER_STREAM + ':'), 'placeholder (1, 0, 0) is a placeholder-stream mismatch: %s' % detail)
    p, detail, _, _ = geometry(build_glb([expected_ta, expected_tb], [[[0, 0, 1], [0, 0, 1], [0.6, 0.8, 0], [-0.0, 1, 0]], b_normals], good_rows))
    expect(p is False and hop_b.PLACEHOLDER_STREAM in detail, 'placeholder (-0, 1, 0) differs from UnitY in the sign of zero: %s' % detail)
    scaled = [float(np.float32(v * (1 + 5e-6))) for v in (0.6, 0.8, 0)]
    scaled_squared = sum(float(np.float32(v)) ** 2 for v in scaled)
    expect(abs(scaled_squared - 1) <= 1e-6 + 1e-5, 'a reconstructed lane scaled by 1 + 5e-6 (squared %r) was inside np.allclose\'s default tolerance' % scaled_squared)
    p, detail, _, _ = geometry(build_glb([expected_ta, expected_tb], [[[0, 0, 1], [0, 0, 1], scaled, [0, 1, 0]], b_normals], good_rows))
    expect(p is False and 'must be unit length' in detail, 'that lane now fails the 2^-22 bound: %s' % detail)
    unit = (np.array([1.0, 1.0, 1.0]) / np.sqrt(3.0)).astype(np.float32)  # the float32 rounding of a double unit direction
    unit_squared = float(sum(np.float64(v) * np.float64(v) for v in unit))
    expect(abs(unit_squared - 1) <= hop_b.RECONSTRUCTED_UNIT_TOLERANCE, 'float32(1/sqrt(3)) x3 squares within 2^-22 of 1 (%r)' % unit_squared)
    p, detail, _, _ = geometry(build_glb([expected_ta, expected_tb], [[[0, 0, 1], [0, 0, 1], unit.tolist(), [0, 1, 0]], b_normals], good_rows))
    expect(p is True, 'a reconstructed lane that is the float32 rounding of a double unit direction passes: %s' % detail)
    p, detail, _, _ = geometry(build_glb([expected_ta, expected_tb], [[[0, 0, 1], [0, 0, 1], [0.6, 0.8, 0.5], [0, 1, 0]], b_normals], good_rows))
    expect(p is False and 'must be unit length' in detail, 'a non-unit reconstructed lane fails: %s' % detail)

    # 2. Invalid tangents in the dump while a GLB exists.
    bad = json.loads(json.dumps(dump))
    bad['document']['meshes'][0]['primitives'][0]['tangents']['values'][0] = [0, 0, 0, 1]
    bad_path = os.path.join(work, 'dump-invalid.json')
    with open(bad_path, 'w') as f:
        json.dump(bad, f)
    d_bad = Dump(bad_path)
    pairing_bad = hop_b.GlbDumpPairing(glb, d_bad)
    p, detail, _, c = geometry(good_glb, d_bad, pairing_bad)
    expect(p is False and c.mismatches[0].kind == 'unsupported' and c.mismatches[0].where == label_a + '/TANGENT',
           'invalid tangent beside an existing GLB fails as unsupported on the TANGENT stream: %s' % detail)
    ev = hop_b.dump_refusal_evidence(d_bad)
    expect(ev['refusalPredictedByTangents'] and ev['invalidTangentPrimitives'][0]['invalidLanes'] == 1, 'refusal evidence: %r' % ev)
    expect(hop_b.dump_refusal_evidence(d) == {'invalidTangentPrimitives': [], 'normalizedTangentPrimitives': [{'primitive': label_a, 'maxDegrees': t_deg}],
                                              'refusalPredictedByTangents': False}, 'refusal evidence on the valid dump names the normalized primitive')

    # 3. Fidelity rows.
    def fidelity(rows, glb_bytes):
        fp = os.path.join(work, 'fidelity-variant.json')
        with open(fp, 'w') as f:
            json.dump({'writers': [{'format': 'glb', 'fidelity': {'rows': rows}}]}, f)
        r = HopResult('B', 'synthetic')
        hop_b.check_fidelity(r, Glb(glb_bytes), fp, d, pairing)
        c = r.checks[-1]
        return c.passed, (c.mismatches[0].where + ': ' + c.mismatches[0].detail) if c.mismatches else c.detail, c.data

    p, detail, data = fidelity(good_rows, good_glb)
    expect(p is True, 'the rows the writer would emit pass: %s' % detail)
    morph = [v for v in data['declaredValues'] if v.get('row') == 'geometry.normalized-base-tangent-morph-unbounded']
    expect(len(morph) == 1 and morph[0]['present'] and morph[0]['expected'] == [(0, 0, 0), (0, 0, 2)] and morph[0]['morphTargetsJudged'] == 4,
           'morph-tangent row expected exactly on t0 and t2 (tangent deltas, changed base), 4 targets judged: %r' % morph)
    placeholders = [v for v in data['declaredValues'] if v.get('row') == 'geometry.unreferenced-normal-placeholders' and 'primitivesJudged' in v]
    expect(len(placeholders) == 1 and placeholders[0]['present'] and placeholders[0]['expected'] == [(0, 0)] and placeholders[0]['primitivesJudged'] == 2,
           'placeholder row expected exactly on prim, both primitives judged: %r' % placeholders)

    def variant(mutator):
        rows = copy.deepcopy(good_rows)
        mutator(rows)
        return fidelity(rows, build_glb([expected_ta, expected_tb], [a_normals, b_normals], rows))

    p, detail, _ = variant(lambda rows: rows[0]['bounds'].__setitem__('observedError', t_deg + 1e-6))
    expect(p is False and 'declared' in detail, 'tangent observedError off by 1e-6 degrees fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[0].__setitem__('outcome', 'Degraded'))
    expect(p is False and 'threshold' in detail, 'Degraded below the 0.1 threshold fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[0].update({'reasonCode': 'geometry.tangents-preserved', 'outcome': 'Exact', 'bounds': None}))
    expect(p is False and 'expects geometry.tangents-normalized' in detail, 'tangents-preserved on a changed primitive fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[1].__setitem__('description', rows[1]['description'].replace('Filled 1', 'Filled 2')))
    expect(p is False and 'declares 1 reconstructed and 2 filled' in detail, 'wrong Filled count fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[1].update({'reasonCode': 'geometry.unreferenced-normals-filled', 'description': rows[1]['description'].replace('Reconstructed 1', 'Reconstructed 0')}))
    expect(p is False and 'expects geometry.zero-normals-reconstructed' in detail, 'unreferenced-normals-filled with a referenced zero lane fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[2].__setitem__('description', 'Exactly 3 zero-normal vertex slot(s) have no index references'))
    expect(p is False and 'declares 3' in detail, 'wrong placeholder count fails: %s' % detail)
    # Rows the writer can never emit (ModelGltfGeometry lines 194-235: the reconstruction branch and the normalized /
    # preserved rows are mutually exclusive, the placeholder row exists exactly when N > 0).
    p, detail, _ = variant(lambda rows: rows[1].update({'reasonCode': 'geometry.normals-normalized', 'outcome': 'Approximated',
                                                        'bounds': {'domain': 'normal direction', 'unit': 'degrees', 'maximumError': 0.1, 'observedError': 0.0, 'isWithinLimit': True}}))
    expect(p is False and 'reconstruction branch' in detail, 'normals-normalized on the zero-lane primitive fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[1].update({'reasonCode': 'geometry.normals-preserved', 'outcome': 'Exact'}))
    expect(p is False and 'expects geometry.zero-normals-reconstructed' in detail, 'normals-preserved on the zero-lane primitive fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[6].update({'reasonCode': 'geometry.unreferenced-normals-filled', 'outcome': 'Degraded',
                                                        'description': 'Reconstructed 0 zero normal(s) from area-weighted incident triangles. Filled 0 unused zero-normal slots with UnitY.'}))
    expect(p is False and 'declares 0 reconstructed and 0 filled' in detail and 'expects geometry.normals-preserved' in detail,
           'a reconstruction row declaring 0 and 0 on a primitive with no zero lane fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[6].update({'reasonCode': 'geometry.normals-normalized', 'outcome': 'Approximated',
                                                        'bounds': {'domain': 'normal direction', 'unit': 'degrees', 'maximumError': 0.1, 'observedError': 0.0, 'isWithinLimit': True}}))
    expect(p is False and 'expects geometry.normals-preserved' in detail, 'normals-normalized on an unchanged primitive fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows[6].update({'reasonCode': 'geometry.normal-direction-absent', 'outcome': 'Degraded'}))
    expect(p is False and 'unreconstructible' in detail, 'normal-direction-absent beside an existing GLB fails as unsupported: %s' % detail)
    p, detail, _ = variant(lambda rows: rows.pop(2))
    expect(p is False and 'expects the placeholder row on primitives [(0, 0)]' in detail, 'a missing placeholder row fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows.append(row('Primitive', 0, 1, None, 'geometry/unreferenced-normal-slots', 'Degraded', 'geometry.unreferenced-normal-placeholders',
                                                        'Exactly 1 zero-normal vertex slot(s) have no index references')))
    expect(p is False and 'the oracle counts 0 unreferenced zero lanes' in detail, 'a placeholder row on a primitive without zero lanes fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows.append(row('MorphTarget', 0, 0, 1, 'geometry/morph-tangent-deformation', 'Degraded', 'geometry.normalized-base-tangent-morph-unbounded', 'x')))
    expect(p is False and 'carries it on [(0, 0, 1)]' in detail, 'a morph-tangent row on a target with normal deltas only fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows.append(row('MorphTarget', 0, 1, 0, 'geometry/morph-tangent-deformation', 'Degraded', 'geometry.normalized-base-tangent-morph-unbounded', 'x')))
    expect(p is False and 'carries it on [(0, 1, 0)]' in detail, 'a morph-tangent row on a primitive whose tangents did not change fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows.pop(4))
    expect(p is False and 'expects the row on targets [(0, 0, 2)]' in detail, 'a missing morph-tangent row on t2 fails: %s' % detail)
    p, detail, _ = variant(lambda rows: rows.append(row('MorphTarget', 0, 0, 1, 'geometry/morph-normal-deformation', 'Degraded', 'geometry.normalized-base-morph-unbounded', 'x')))
    expect(p is True, 'an unrelated morph-normal row is not judged: %s' % detail)

    # 4. Controls on the pristine GLB: each detected at exactly the mutated stream.
    def controls(glb_bytes, dump_obj=d, pair=pairing, name='controls'):
        r = HopResult('B', 'synthetic')
        hop_b.check_geometry(r, Glb(glb_bytes), dump_obj, pair)
        hop_b.run_controls(r, glb_bytes, Glb(glb_bytes), dump_obj, pair, None, os.path.join(work, name))
        by_name = {c['name']: c for c in r.controls}
        return (by_name['handedness sign of one TANGENT lane flipped in a copy of the GLB'],
                by_name['one unreferenced zero-normal placeholder lane rewritten as (1, 0, 0) in a copy of the GLB'])

    w, ph = controls(good_glb)
    expect(w['detected'] is True and w['mutation']['wBefore'] == 1.0 and w['mutation']['wAfter'] == -1.0 and w['expectedMismatchWhere'] == label_a + '/TANGENT'
           and w['firstMismatch']['where'] == label_a + '/TANGENT' and w['firstMismatch']['kind'] == 'value',
           'tangent w-flip control detected as a value mismatch at %s: %s' % (label_a + '/TANGENT', w['detail']))
    expect(ph['detected'] is True and ph['mutation']['lane'] == 3 and ph['firstMismatch']['where'] == label_a + '/' + hop_b.PLACEHOLDER_STREAM,
           'placeholder control detected on lane 3 at the placeholder stream: %s' % ph['detail'])
    with open(ph['files']['glb'], 'rb') as f:
        saved = Glb(f.read())
    expect(saved.accessor(1)[3].tolist() == [1.0, 0.0, 0.0], 'the saved placeholder-control GLB carries (1, 0, 0) on lane 3')

    # 5. Masking: a pristine failure at or ahead of the mutated stream reads not applicable, never detected.
    broken = bytearray(good_glb)
    struct.pack_into('<f', broken, Glb(good_glb).chunks[1][1], 9.0)  # POSITION lane 0 x of prim
    w, ph = controls(bytes(broken), name='controls-position')
    expect(w['detected'] is None and 'pristine accessor check already fails' in w['detail'] and '/POSITION' in w['detail'],
           'a POSITION failure ahead of TANGENT: w-flip not applicable: %s' % w['detail'])
    expect(ph['detected'] is None and '/POSITION' in ph['detail'], 'a POSITION failure ahead of NORMAL: placeholder not applicable: %s' % ph['detail'])
    w, ph = controls(good_glb, d_bad, pairing_bad, name='controls-unsupported')
    expect(w['detected'] is None and 'already fails at %s/TANGENT (unsupported)' % label_a in w['detail'],
           'an unsupported tangent basis in the dump masks the w-flip (the old verdict read it as detected): %s' % w['detail'])
    expect(ph['detected'] is True, 'the placeholder control, ahead of the TANGENT failure, is still detected: %s' % ph['detail'])
    wrong_lane = build_glb([expected_ta, expected_tb], [[[0, 0, 1], [0, 0, 9], [0.6, 0.8, 0], [0, 1, 0]], b_normals], good_rows)  # non-zero lane 1 wrong
    w, ph = controls(wrong_lane, name='controls-normal')
    expect(ph['detected'] is None and 'NORMAL (non-zero source lanes) (value)' in ph['detail'],
           'a wrong non-zero normal lane masks the placeholder control (the old verdict read it as detected): %s' % ph['detail'])
    expect(w['detected'] is None and 'non-zero source lanes' in w['detail'], 'the same failure, ahead of TANGENT, masks the w-flip: %s' % w['detail'])
    other_tangent = [[1, 0, 0, 1], [0.6, 0.8, 0, 1], [0.6, 0.8, 0.5, -1], [1, 0, 0, -1]]  # lane 2 wrong, lane 0 (the mutated one) right
    w, ph = controls(build_glb([other_tangent, expected_tb], [a_normals, b_normals], good_rows), name='controls-tangent')
    expect(w['detected'] is None and 'already fails at %s/TANGENT (value)' % label_a in w['detail'],
           'a pristine value mismatch on another lane of the same TANGENT stream masks the w-flip: %s' % w['detail'])
    expect(ph['detected'] is True, 'the placeholder control, ahead of that TANGENT failure, is still detected: %s' % ph['detail'])

    # 6. The driver's synthetic exercise (hop_b.synthetic_control_exercise) is this same set, mutation and verdict:
    # both accessor controls are detected at the mutated stream, on artifacts whose SHA-256 is the pristine set's.
    for name, stream in ((hop_b.CONTROL_TANGENT_W, hop_b.TANGENT_STREAM), (hop_b.CONTROL_PLACEHOLDER, hop_b.PLACEHOLDER_STREAM)):
        ex = hop_b.synthetic_control_exercise(name, os.path.join(work, 'synthetic', name[:24].replace(' ', '_')))
        expect(ex['detected'] is True and ex['expectedMismatchWhere'] == label_a + '/' + stream
               and ex['firstMismatch']['where'] == ex['expectedMismatchWhere'] and ex['firstMismatch']['kind'] == 'value',
               'synthetic exercise of %r detected at %s: %s' % (name, ex['expectedMismatchWhere'], ex['detail']))
        expect(ex['artifactSha256']['glb'] == sha256_bytes(good_glb) and ex['artifactSha256']['dump'] == sha256_file(pristine['dump'])
               and ex['artifactSha256']['fidelity'] == sha256_file(pristine['fidelity']) and ex['artifactSha256']['mutatedGlb'] not in (None, ex['artifactSha256']['glb']),
               'synthetic exercise artifacts are the pristine set (mutated copy differs): %r' % ex['artifactSha256'])
        expect([c['status'] for c in ex['pristineChecks']] == ['pass', 'pass'] and ex['pristinePassed'] is True and ex['verdict'] is True,
               'synthetic exercise pristine accessor and fidelity checks pass: %r' % [c['name'] for c in ex['pristineChecks']])
    expect(hop_b.synthetic_control_exercise('swapped BC1 endpoints re-encoded into a copy of the GLB PNG') is None,
           'a control without a synthetic exercise returns None')

    # 7. A synthetic set that drifted out of step with writer_rules cannot carry a control: the exercise runs the same
    # verdict, but a detection on a set whose own pristine check fails reads NOT detected (the corpus path fails the hop
    # on a pristine failure; the synthetic path must not be softer). Two drifts: prim's stored TANGENT lane 0 wrong (the
    # accessor check fails at TANGENT, which is compared AFTER the placeholder stream, so the placeholder verdict alone
    # still says detected) and a fidelity report missing a row (the accessor check passes, the fidelity check fails).
    def drifted_tangent(work_dir):
        a = synthetic.write_pristine_set(work_dir)
        ta = [list(map(float, lane)) for lane in a['expectedTangents'][0]]
        ta[0] = [0.0, 1.0, 0.0, 1.0]
        glb_bytes = build_glb([ta, a['expectedTangents'][1]], a['writtenNormals'], a['rows'])
        with open(a['glb'], 'wb') as f:
            f.write(glb_bytes)
        a['glbBytes'] = glb_bytes
        a['sha256']['glb'] = sha256_bytes(glb_bytes)
        return a

    def drifted_fidelity(work_dir):
        a = synthetic.write_pristine_set(work_dir)
        synthetic.write_json(a['fidelity'], synthetic.fidelity_report(a['rows'][:-1]))
        a['sha256']['fidelity'] = sha256_file(a['fidelity'])
        return a

    ex = hop_b.synthetic_control_exercise(hop_b.CONTROL_PLACEHOLDER, os.path.join(work, 'synthetic-drift', 'tangent'), pristine_set=drifted_tangent)
    expect(ex['verdict'] is True and ex['detected'] is False and ex['pristinePassed'] is False
           and [c['status'] for c in ex['pristineChecks']] == ['fail', 'pass']
           and ex['pristineChecks'][0]['firstMismatch']['where'] == label_a + '/TANGENT' and 'out of step with writer_rules' in ex['detail'],
           'a drifted TANGENT lane: the placeholder verdict alone says detected, the exercise reads NOT detected: %s' % ex['detail'])
    ex = hop_b.synthetic_control_exercise(hop_b.CONTROL_TANGENT_W, os.path.join(work, 'synthetic-drift', 'tangent-w'), pristine_set=drifted_tangent)
    expect(ex['verdict'] is None and ex['detected'] is False and ex['pristinePassed'] is False,
           'the same drift masks the w-flip (not applicable) and the exercise reads NOT detected: %s' % ex['detail'])
    ex = hop_b.synthetic_control_exercise(hop_b.CONTROL_PLACEHOLDER, os.path.join(work, 'synthetic-drift', 'fidelity'), pristine_set=drifted_fidelity)
    expect(ex['verdict'] is True and ex['detected'] is False and ex['pristinePassed'] is False
           and [c['status'] for c in ex['pristineChecks']] == ['pass', 'fail'] and ex['pristineChecks'][1]['firstMismatch']['where'] == 'fidelity/rows',
           'a drifted fidelity report: the accessor check passes, the fidelity check fails, the exercise reads NOT detected: %s' % ex['detail'])

    if FAILURES:
        print('%d expectation(s) failed (work dir %s)' % (len(FAILURES), work))
        return 1
    print('all expectations hold (work dir %s)' % work)
    return 0


if __name__ == '__main__':
    sys.exit(main())

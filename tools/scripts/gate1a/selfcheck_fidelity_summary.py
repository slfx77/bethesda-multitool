# SPDX-License-Identifier: 0BSD
"""Self-check of hop B's schema-2 (summarized) fidelity carrier path, Shared 303ce00 (SA-K4), on the summarized variant
of the ``gate1a_synthetic`` set. Exit status 1 on any failed expectation.

No produced artifact of the 2026-09-24 manifest carries a summarized carrier (the writer summarizes only past its four
MiB reservation, which the Redguard ``.3DC`` BMANA001 row and the 19-skin Shadowkey record reach), so this file is the
evidence that the path behaves until a gate run carries one of them.

Cases: the schema-1 set reads as before (no summary, the stored rows, ``check_fidelity`` passes and records schema 1);
the summarized set (``gate1a_synthetic.write_summarized_set``: 16 report rows, a carrier of 9 stored rows and three groups
representing 7 targets: the pristine set's two identical morph-tangent rows over [0, 0] and [2, 2], the morph-positions
rows contiguous over [0, 2], and the sparse morph-rounding pair over [0, 0] and [2, 2]) expands to exactly the
report's rows as a multiset, with the group bounds carrying the maximum member observation, and ``check_fidelity``
passes recording the summary; ten alterations of the carrier each fail where they must: the control's own mutation (the
first range shifted by one target) at the row set, a count that disagrees with its ranges, a wrong ``sourceRowCount``, a
missing mode, a schema-1 carrier carrying groups, unordered ranges and a group moved to another primitive at the summary
shape (``extras/multitoolFidelity...``), and a group observation below a member, a group observation above every member
and a changed accepted maximum at the bounds; the group control (``run_group_control``) is detected on the summarized
set, not applicable on the schema-1 set and on a set whose own fidelity check fails (the masking rule); the driver's
synthetic exercise of the control reads detected with every pristine check passing, and NOT detected on a drifted
summarized set; and hop B-anim's ``glb_rows`` and ``layer_selection_mode`` read the expanded rows.
"""

import collections
import copy
import json
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import gate1a_synthetic as synthetic  # noqa: E402
import hop_b  # noqa: E402
import hop_b_anim  # noqa: E402
from dump_reader import Dump  # noqa: E402
from gate1a_common import HopResult  # noqa: E402
from glb_reader import Glb  # noqa: E402

FAILURES = []


def expect(condition, message):
    if not condition:
        FAILURES.append(message)
        print('FAIL: ' + message)
    else:
        print('ok:   ' + message)


def glb_with_carrier(glb_bytes, carrier):
    """A copy of the GLB whose multitoolFidelity carrier is replaced (BIN chunk unchanged)."""
    glb = Glb(glb_bytes)
    document = json.loads(glb.json_bytes.decode('utf-8'))
    document['extras']['multitoolFidelity'] = carrier
    return hop_b.rebuild_glb(document, glb.bin)


def fidelity_check(glb_bytes, artifacts, dump, pairing):
    """check_fidelity on a GLB against the set's report: (passed, first mismatch where, first mismatch kind, check)."""
    result = HopResult('B', 'synthetic')
    hop_b.check_fidelity(result, Glb(glb_bytes), artifacts['fidelity'], dump, pairing)
    check = result.checks[-1]
    first = check.mismatches[0] if check.mismatches else None
    return check.passed, first.where if first else None, first.kind if first else None, check


def main():
    work = tempfile.mkdtemp(prefix='gate1a-fidelity-summary-')

    # 1. The schema-1 set is unchanged: no summary, the stored rows, the check passes and records schema 1.
    pristine = synthetic.write_pristine_set(os.path.join(work, 'pristine'))
    glb = Glb(pristine['glbBytes'])
    rows, summary, mismatch = hop_b.carrier_fidelity_rows(glb)
    expect(summary is None and mismatch is None and len(rows) == len(pristine['rows']),
           'schema 1: no summary, no mismatch, the %d stored rows' % len(pristine['rows']))
    dump = Dump(pristine['dump'])
    pairing = hop_b.GlbDumpPairing(glb, dump)
    passed, where, _, check = fidelity_check(pristine['glbBytes'], pristine, dump, pairing)
    expect(passed is True and check.data.get('carrier') == {'schemaVersion': 1},
           'schema 1: check_fidelity passes and records schemaVersion 1 (%s)' % (where or check.detail))

    # 2. The summarized set expands to exactly the report's rows, with the maximum rule on the group bounds.
    summarized = synthetic.write_summarized_set(os.path.join(work, 'summarized'))
    carrier = summarized['carrier']
    expect(carrier['schemaVersion'] == 2 and carrier['mode'] == 'Summarized' and carrier['sourceRowCount'] == 16
           and len(carrier['rows']) == 9 and len(carrier['groups']) == 3,
           'summarized set: schemaVersion 2, mode Summarized, sourceRowCount 16, 9 stored rows, 3 groups')
    tangents, positions, rounding = carrier['groups']
    expect(tangents['featureId'] == 'geometry/morph-tangent-deformation' and tangents['bounds'] is None
           and tangents['targets'] == {'kind': 'MorphTarget', 'index': 0, 'primitiveIndex': 0, 'count': 2, 'morphTargetRanges': [[0, 0], [2, 2]]},
           "group 0: the pristine set's two identical morph-tangent rows (no bounds) over the sparse ranges [0, 0] and [2, 2]")
    expect(positions['targets'] == {'kind': 'MorphTarget', 'index': 0, 'primitiveIndex': 0, 'count': 3, 'morphTargetRanges': [[0, 2]]}
           and positions['bounds']['observedError'] == 0.5 and positions['bounds']['maximumError'] == 1.0,
           'group 1: morph-positions over the contiguous range [0, 2] with the maximum member observation 0.5')
    expect(rounding['targets'] == {'kind': 'MorphTarget', 'index': 0, 'primitiveIndex': 0, 'count': 2, 'morphTargetRanges': [[0, 0], [2, 2]]}
           and rounding['bounds']['observedError'] == 2e-7,
           'group 2: morph-rounding over the sparse ranges [0, 0] and [2, 2] (target 1 differs in description and stays single)')
    sglb = Glb(summarized['glbBytes'])
    rows, summary, mismatch = hop_b.carrier_fidelity_rows(sglb)
    expect(mismatch is None and summary == {'schemaVersion': 2, 'mode': 'Summarized', 'sourceRowCount': 16, 'groups': 3, 'expanded': 7},
           'summarized set: carrier_fidelity_rows reads the summary %r' % (summary,))
    report_keys = collections.Counter(hop_b.row_key(r) for r in summarized['rows'])
    expanded_keys = collections.Counter(hop_b.row_key(r) for r in rows)
    expect(report_keys == expanded_keys and len(rows) == 16, 'summarized set: the expansion is exactly the report rows as a multiset (16)')
    grouped = [r for r in rows if r.get('group') is not None]
    expect(sorted(r['target']['morphTargetIndex'] for r in grouped if r['group'] == 0) == [0, 2]
           and sorted(r['target']['morphTargetIndex'] for r in grouped if r['group'] == 1) == [0, 1, 2]
           and sorted(r['target']['morphTargetIndex'] for r in grouped if r['group'] == 2) == [0, 2]
           and all(r['bounds'] == positions['bounds'] for r in grouped if r['group'] == 1),
           'summarized set: group 0 expands to targets 0, 2, group 1 to 0, 1, 2 and group 2 to 0, 2, each row carrying its group bounds')
    sdump = Dump(summarized['dump'])
    spairing = hop_b.GlbDumpPairing(sglb, sdump)
    passed, where, _, check = fidelity_check(summarized['glbBytes'], summarized, sdump, spairing)
    expect(passed is True and check.data.get('carrier') == summary and check.data.get('carrierRowCount') == 16
           and check.data.get('rowCount') == 16,
           'summarized set: check_fidelity passes with the maximum rule and records the summary (%s)' % (where or check.detail))

    # 3. Ten alterations, each failing where it must.
    def altered(mutate):
        copy_ = copy.deepcopy(carrier)
        mutate(copy_)
        return glb_with_carrier(summarized['glbBytes'], copy_)

    def shift(c):
        first, last = c['groups'][0]['targets']['morphTargetRanges'][0]
        c['groups'][0]['targets']['morphTargetRanges'][0] = [first + 1, last + 1]

    def miscount(c):
        c['groups'][1]['targets']['count'] = 4

    def misrepresent(c):
        c['sourceRowCount'] = 15

    def no_mode(c):
        del c['mode']

    def schema_one_with_groups(c):
        del c['schemaVersion']

    def unordered(c):
        c['groups'][2]['targets']['morphTargetRanges'] = [[2, 2], [0, 0]]

    def other_primitive(c):
        c['groups'][2]['targets']['primitiveIndex'] = 1

    def below_member(c):
        c['groups'][1]['bounds']['observedError'] = 0.25

    def above_every_member(c):
        c['groups'][1]['bounds']['observedError'] = 0.75

    def other_maximum(c):
        c['groups'][1]['bounds']['maximumError'] = 2.0

    cases = [
        (shift, 'fidelity/rows', 'set', "the control's range shift fails the row set (one target missing, one extra)"),
        (miscount, 'extras/multitoolFidelity/groups/1', 'count', 'a count that disagrees with its ranges fails the summary shape'),
        (misrepresent, 'extras/multitoolFidelity', 'count', 'a wrong sourceRowCount fails the summary shape'),
        (no_mode, 'extras/multitoolFidelity', 'schema', 'a missing mode fails the summary shape'),
        (schema_one_with_groups, 'extras/multitoolFidelity', 'schema', 'a schema-1 carrier carrying groups fails the summary shape'),
        (unordered, 'extras/multitoolFidelity/groups/2', 'shape', 'unordered ranges fail the summary shape'),
        (other_primitive, 'fidelity/rows', 'set', 'a group moved to another primitive fails the row set'),
        (below_member, 'fidelity/geometry/morph-positions', 'bounds', 'a group observation below a member fails the bounds'),
        (above_every_member, 'fidelity/groups/1', 'bounds', 'a group observation above every member fails the bounds'),
        (other_maximum, 'fidelity/geometry/morph-positions', 'bounds', 'a changed accepted maximum fails the bounds'),
    ]
    for mutate, expected_where, expected_kind, label in cases:
        passed, where, kind, check = fidelity_check(altered(mutate), summarized, sdump, spairing)
        expect(passed is False and where == expected_where and kind == expected_kind,
               '%s: %s %s (%s)' % (label, where, kind, check.mismatches[0].detail if check.mismatches else check.detail))

    # 4. The group control: detected on the summarized set; not applicable on the schema-1 set and under a failing
    # pristine fidelity check (masking); the mutation itself names the shifted range.
    mutated, description = hop_b.mutate_fidelity_group(summarized['glbBytes'])
    expect(mutated is not None and 'range [0, 0] shifted to [1, 1]' in description, 'mutate_fidelity_group: %s' % description)
    none, reason = hop_b.mutate_fidelity_group(pristine['glbBytes'])
    expect(none is None and reason.startswith('not applicable'), 'mutate_fidelity_group on schema 1: %s' % reason)
    control = hop_b.run_group_control('synthetic', summarized['glbBytes'], summarized['fidelity'], sdump, spairing, check_passing(summarized, sdump, spairing),
                                      os.path.join(work, 'control'))
    expect(control['detected'] is True and control['expectedMismatchWhere'] == 'fidelity/rows'
           and control['firstMismatch']['where'] == 'fidelity/rows' and os.path.isfile(control['files']['glb']),
           'run_group_control on the summarized set: detected at fidelity/rows (%s)' % control['detail'])
    control = hop_b.run_group_control('synthetic', pristine['glbBytes'], pristine['fidelity'], dump, pairing, check_passing(pristine, dump, pairing),
                                      os.path.join(work, 'control-schema-1'))
    expect(control['detected'] is None and 'not summarized' in control['detail'], 'run_group_control on the schema-1 set: %s' % control['detail'])
    control = hop_b.run_group_control('synthetic', summarized['glbBytes'], None, sdump, spairing, None, os.path.join(work, 'control-no-report'))
    expect(control['detected'] is None and 'no fidelity JSON' in control['detail'], 'run_group_control without a report: %s' % control['detail'])
    _, _, _, failing = fidelity_check(altered(misrepresent), summarized, sdump, spairing)
    control = hop_b.run_group_control('synthetic', altered(misrepresent), summarized['fidelity'], sdump, spairing, failing, os.path.join(work, 'control-masked'))
    expect(control['detected'] is None and 'masking' in control['detail'],
           'run_group_control under a failing pristine fidelity check reads not applicable (masking): %s' % control['detail'])

    # 5. The driver's synthetic exercise: detected with every pristine check passing on the summarized set; NOT detected
    # on a drifted summarized set (a report missing a row fails the pristine fidelity check, so the control is masked).
    exercise = hop_b.synthetic_control_exercise(hop_b.CONTROL_GROUP, os.path.join(work, 'exercise'))
    expect(exercise is not None and exercise['detected'] is True and exercise['pristinePassed'] is True
           and [c['status'] for c in exercise['pristineChecks']] == ['pass', 'pass', 'pass']
           and exercise['expectedMismatchWhere'] == 'fidelity/rows' and exercise['artifactSha256']['glb'] == summarized['sha256']['glb'],
           'synthetic_control_exercise(CONTROL_GROUP): detected on the summarized set with every pristine check passing (%s)'
           % (exercise and exercise['detail']))

    def drifted_summarized(work_dir):
        a = synthetic.write_summarized_set(work_dir)
        synthetic.write_json(a['fidelity'], synthetic.fidelity_report(a['rows'][:-1]))
        return a

    exercise = hop_b.synthetic_control_exercise(hop_b.CONTROL_GROUP, os.path.join(work, 'exercise-drifted'), pristine_set=drifted_summarized)
    expect(exercise['detected'] is False and exercise['verdict'] is None and exercise['pristinePassed'] is False
           and [c['status'] for c in exercise['pristineChecks']] == ['pass', 'fail', 'pass'],
           'a drifted summarized set (report missing a row): the control is masked and the exercise reads NOT detected (%s)' % exercise['detail'])
    exercise = hop_b.synthetic_control_exercise(hop_b.CONTROL_MASK, os.path.join(work, 'exercise-mask'))
    expect(exercise['detected'] is True, 'the MASK exercise still runs on the schema-1 set (%s)' % exercise['detail'])

    # 6. The other readers of the carrier: hop B-anim's glb_rows and hop B's layer_selection_mode see the expanded rows.
    rows, source = hop_b_anim.glb_rows({'id': 'synthetic'}, sglb)
    expect(len(rows) == 16 and source == 'GLB multitoolFidelity carrier', 'hop_b_anim.glb_rows reads the 16 expanded rows of the summarized carrier')
    with_mode = copy.deepcopy(carrier)
    with_mode['rows'].append({'target': {'kind': 'Document', 'index': None, 'primitiveIndex': None, 'morphTargetIndex': None},
                              'featureId': 'layers/selection', 'outcome': 'Metadata', 'reasonCode': 'layers.static-selection',
                              'description': 'Mode Default: the default-on layers.', 'bounds': None})
    with_mode['sourceRowCount'] += 1
    expect(hop_b.layer_selection_mode(Glb(glb_with_carrier(summarized['glbBytes'], with_mode))) == 'Default',
           'layer_selection_mode reads a document row of a summarized carrier')
    try:
        hop_b_anim.glb_rows({'id': 'synthetic'}, Glb(altered(misrepresent)))
        expect(False, 'hop_b_anim.glb_rows refuses a malformed summary')
    except hop_b_anim.OracleError as failure:
        expect('sourceRowCount' in str(failure), 'hop_b_anim.glb_rows refuses a malformed summary: %s' % failure)

    if FAILURES:
        print('%d expectation(s) failed (work dir %s)' % (len(FAILURES), work))
        return 1
    print('all expectations hold (work dir %s)' % work)
    return 0


def check_passing(artifacts, dump, pairing):
    """The set's own passing fidelity check (what run_controls hands run_group_control as ``pristine``)."""
    result = HopResult('B', 'synthetic')
    hop_b.check_fidelity(result, Glb(artifacts['glbBytes']), artifacts['fidelity'], dump, pairing)
    return result.checks[-1]


if __name__ == '__main__':
    sys.exit(main())

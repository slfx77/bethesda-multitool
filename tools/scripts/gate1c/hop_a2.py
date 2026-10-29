# SPDX-License-Identifier: 0BSD
"""Hop A2: the reader's source coverage (the census ``mesh fidelity --json`` prints with its classifications) against an
element list built from the record's own header counts and byte-area tiling by the independent probes.

Static ``.3D`` (cut-1c plan section 3.3, ``Cut1cXnGineOracleTests.ExpectedCensus`` restated): ``header``, ``points``,
``normals``, one ``plane:{k}`` per plane the header counts, ``plane-data`` when that area fits the record, ``object-data``
when its count is positive, one ``unclaimed:{start}-{end}`` per range the probe's M-T tiling leaves; NativeOnly exactly
the no-triangle planes, the plane data, the object data and every unclaimed range. ``.3DC`` (plan section 4,
``Redguard3DcModelCoverage``'s rule restated from the plan): ``header``, ``frame-block``, ``frame-table``,
``frame-table:fourth-dwords`` on a four-dword table, one ``plane:{k}`` per plane, per frame ``frame:{i}:points``,
``frame:{i}:normals`` and ``frame:{i}:plane-data``, and ``cell-index`` when the tiling leaves the declared region;
NativeOnly exactly the preamble, fourth dwords, cell index, plane-data blocks with no independently reproduced plane, and any
no-triangle plane. On both, the point list (every point block on a stack) is Typed with a reason exactly when a point
reaches no vertex, and nothing is Dropped.

Control: one element removed from a copy of the reader's census must make the comparison fail.
"""

import traceback

import gate1c_common as common
from gate1a_common import HopResult, Mismatch, OracleError

CONTROL_REMOVED = "one element removed from a copy of the reader's census"
CONTROL_ORDER = (CONTROL_REMOVED,)
CHECK_CENSUS = 'coverage census equals the independent element list'
CHECK_CLASSES = 'NativeOnly set, point reasons and no Dropped element equal the prediction'


def expected_static(probe):
    header = probe['header']
    elements = ['header', 'points', 'normals'] + ['plane:%d' % k for k in range(header['plane_count'])]
    native = ['plane:%d' % p['plane'] for p in probe['no_triangle_planes']]
    if probe['tiling']['plane_data_state'] == 'fits':
        elements.append('plane-data')
        native.append('plane-data')
    if header['object_data_count'] > 0:
        elements.append('object-data')
        native.append('object-data')
    for start, end in probe['tiling']['gaps']:
        name = 'unclaimed:%d-%d' % (start, end)
        elements.append(name)
        native.append(name)
    named = set()
    for plane in probe['planes']:
        if not plane['no_triangle']:
            named.update(c[0] for c in plane['corners'])
    unreferenced = header['point_count'] - len(named)
    return elements, set(native), {'points': unreferenced}


def expected_stack(probe):
    elements = ['header', 'frame-block', 'frame-table']
    native = ['frame-block']
    if probe['record_dwords'] == 4:
        elements.append('frame-table:fourth-dwords')
        native.append('frame-table:fourth-dwords')
    elements += ['plane:%d' % k for k in range(probe['plane_count'])]
    native += ['plane:%d' % p['index'] for p in probe['planes'] if not p['triangles']]
    points = {}
    recovery = probe.get('uv_recovery')
    if recovery is None:
        raise OracleError('A2 .3DC classification requires independent decoded-UV evidence')
    for frame in range(probe['frame_count']):
        elements += ['frame:%d:points' % frame, 'frame:%d:normals' % frame, 'frame:%d:plane-data' % frame]
        if recovery['reproduced_by_frame'][frame] == 0:
            native.append('frame:%d:plane-data' % frame)
        points['frame:%d:points' % frame] = probe['unreferenced_points']
    if probe['gap'] is not None:
        elements.append('cell-index')
        native.append('cell-index')
    return elements, set(native), points


def load_coverage(fidelity_path):
    document = common.load_json(fidelity_path)
    coverage = document.get('coverage')
    if not coverage or coverage.get('elements') is None or coverage.get('classifications') is None:
        raise OracleError('the fidelity JSON carries no verbose coverage (elements and classifications)')
    return coverage


def compare(coverage, expected):
    """(census differences, classification differences) of a coverage dict against (elements, NativeOnly set, point
    rows {element: unreferenced count})."""
    elements, native, points = expected
    census = []
    actual = [e.get('identity') for e in coverage['elements']]
    if actual != elements:
        missing = [e for e in elements if e not in actual][:5]
        extra = [e for e in actual if e not in elements][:5]
        census.append('census differs: %d elements, expected %d; missing %r, extra %r' % (len(actual), len(elements), missing, extra))
    if coverage.get('total') != len(actual):
        census.append('coverage total %r, %d elements listed' % (coverage.get('total'), len(actual)))
    classes = []
    rows = {c.get('elementIdentity'): c for c in coverage['classifications']}
    native_actual = {k for k, c in rows.items() if c.get('kind') == 'NativeOnly'}
    if native_actual != native:
        classes.append('NativeOnly differs: extra %r, missing %r' % (sorted(native_actual - native)[:5], sorted(native - native_actual)[:5]))
    dropped = [k for k, c in rows.items() if c.get('kind') == 'Dropped']
    if dropped or coverage.get('dropped'):
        classes.append('Dropped elements %r (count %r)' % (dropped[:5], coverage.get('dropped')))
    for element, count in points.items():
        reason = (rows.get(element) or {}).get('reason')
        kind = (rows.get(element) or {}).get('kind')
        if kind != 'Typed':
            classes.append('%s is %r, expected Typed' % (element, kind))
        elif count == 0 and reason is not None:
            classes.append('%s carries a reason although every point reaches a vertex: %r' % (element, reason))
        elif count > 0 and (reason is None or ('the %d point(s) no vertex names' % count) not in reason):
            classes.append('%s reason does not name the %d unreferenced point(s): %r' % (element, count, reason))
    missing_rows = [e for e in actual if e not in rows]
    if missing_rows:
        classes.append('elements without a classification: %r' % missing_rows[:5])
    return census, classes


def run(sample, oracle, work_dir=None):
    result = HopResult('A2', sample['id'])
    try:
        if not sample.get('fidelity'):
            result.check(CHECK_CENSUS).skip('no fidelity JSON (its verbose coverage is the census)')
            return result
        coverage = load_coverage(sample['fidelity'])
        expected = expected_stack(oracle.stack_probe()) if oracle.is_stack else expected_static(oracle.static_probe())
        census, classes = compare(coverage, expected)
        for name, diffs in ((CHECK_CENSUS, census), (CHECK_CLASSES, classes)):
            check = result.check(name)
            check.data['differences'] = diffs
            if diffs:
                check.fail(Mismatch('coverage', 'value', diffs[0]))
            else:
                check.ok('%d elements, %d NativeOnly' % (len(expected[0]), len(expected[1])))
        control = {'name': CONTROL_REMOVED, 'detected': None, 'detail': None, 'firstMismatch': None}
        if census:
            control['detected'] = False
            control['detail'] = 'the pristine census already differs, so a removal cannot be judged'
        elif len(coverage['elements']) < 4:
            control['detail'] = 'not applicable: fewer than four elements'
        else:
            doctored = dict(coverage, elements=[e for i, e in enumerate(coverage['elements']) if i != 3])
            doctored['total'] = len(doctored['elements'])
            found, _ = compare(doctored, expected)
            control['detected'] = bool(found)
            removed = coverage['elements'][3].get('identity')
            control['detail'] = 'element %r removed: %s' % (removed, found[0] if found else 'NOT detected')
            control['firstMismatch'] = {'where': 'coverage', 'kind': 'value', 'detail': found[0]} if found else None
        result.controls.append(control)
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result

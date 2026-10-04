# SPDX-License-Identifier: 0BSD
"""Self-check of the gate-2 Starfield ``.mesh`` hop A, its controls and its gate scope (exit 1 on any failed expectation).

Synthetic (always): the hand-built mesh of ``starfield_gate2_synthetic`` passes A1, A2 and A3 (the expectations check is
not applicable); every hop-A control is detected through ``synthetic_control_exercise`` at its own label; hand-made faults,
each in a copy of the dump or the coverage report, fail exactly at the label they target (a header count, the scale bits,
the section walk, a meshlet record, a cull value's bits, the sentinel census, a stream's order, declaration and bytes, the
LOD layer sets, the placeholder material, the units and basis, a diagnostic, positions, a normal, a tangent w, a UV1 value,
a triangle, a LOD triangle, a census kind); the expectations check fails at the key an altered record changes; the scope
admits the attribute-storage rows that name an attribute of their primitive and the opaque payloads on the document, and
refuses the rest.

``--corpus`` (needs the Starfield install): every cover and edge file read from its archive, a document built from the
decode as the reader plans it (``starfield_gate2_synthetic.mesh_document``) and hop A run on it: A1 to A3 pass, the
expectations check reproduces every checked-in record, every control is detected or not applicable with its reason; and
the resolver resolves every row and refuses a manifest copy with one altered SHA-256 digit.

Usage: python selfcheck_starfield_gate2.py [--corpus] [--data <Starfield Data>] [--out <dir>]
"""

import argparse
import copy
import json
import os
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import gate2_common as common  # noqa: E402
import starfield_gate2_resolve as resolver  # noqa: E402
import starfield_gate2_synthetic as synthetic  # noqa: E402
import starfield_hop_a as hop  # noqa: E402
from gate1a_common import HopResult, load_json  # noqa: E402

FAILURES = []
RESULTS = []


def expect(condition, message):
    RESULTS.append({'check': message, 'passed': bool(condition)})
    if not condition:
        FAILURES.append(message)
        print('FAIL: ' + message)
    else:
        print('ok:   ' + message)


def wheres(check):
    return [m.where for m in check.mismatches]


def run_checks(artifacts, document, info, expectation=None):
    source = hop.MeshSource(common.read_bytes(artifacts['source']), artifacts['name'])
    return hop.check_mesh(HopResult('A', 'selfcheck'), source, document, info, None, expectation), source


def payload_edit(kind, edit):
    def mutate(document):
        row = next(r for r in document['nativeStates'] if r['kind'] == kind)
        payload = json.loads(row['payloadJson'])
        edit(payload)
        row['payloadJson'] = json.dumps(payload)
    return mutate


def fault(artifacts, label, mutate, where, target='A1', info_mutate=None):
    document = copy.deepcopy(load_json(artifacts['dump'])['document'])
    info = copy.deepcopy(load_json(artifacts['fidelity']))
    if mutate:
        mutate(document)
    if info_mutate:
        info_mutate(info)
    checks, _ = run_checks(artifacts, document, info)
    expect(checks[target].passed is False and where in wheres(checks[target]),
           'fault "%s" fails %s at %s (reported %s)' % (label, target, where, wheres(checks[target])[:4]))


def synthetic_checks(work):
    artifacts = synthetic.write_set(os.path.join(work, 'set'))
    checks, source = run_checks(artifacts, load_json(artifacts['dump'])['document'], load_json(artifacts['fidelity']))
    expect([checks[k].to_dict()['status'] for k in ('A1', 'A2', 'A3', 'expectations')] == ['pass', 'pass', 'pass', 'not-applicable'],
           'the synthetic mesh passes A1, A2 and A3; expectations not applicable (%s)' % [(k, c.to_dict()['status'], wheres(c)[:3]) for k, c in checks.items()])
    expect([s[0] for s in source.streams] == ['starfield.uv1.raw', 'starfield.color', 'starfield.bone.0', 'starfield.weight.0', 'starfield.bone.1',
                                              'starfield.weight.1'] and 'bmt.starfield.mesh.dec4-sentinel' in source.diagnostics()
           and 'bmt.starfield.mesh.uv-nonfinite' in source.diagnostics(),
           'the synthetic mesh reaches the raw UV1 stream, the colors, two weight slots, the sentinel and the non-finite diagnostics')
    for name in hop.CONTROLS:
        ex = hop.synthetic_control_exercise(name, os.path.join(work, 'controls', common.safe_name(name, 40)))
        expect(ex['detected'] is True and ex['firstMismatch'] and ex['firstMismatch']['where'] == ex['expectedMismatchWhere'],
               'control detected on the synthetic mesh at its own label: %s (%s)' % (name, ex['expectedMismatchWhere']))
    fault(artifacts, 'one index too many in the header row', payload_edit(hop.HEADER_KIND, lambda p: p.__setitem__('indexCount', p['indexCount'] + 3)),
          'header/indexCount')
    fault(artifacts, 'the scale bits of 4.5', payload_edit(hop.HEADER_KIND, lambda p: p.__setitem__('scaleBits', '0x40900000')), 'header/scaleBits')
    fault(artifacts, 'a section offset moved', payload_edit(hop.HEADER_KIND, lambda p: p['sections'][2].__setitem__('offset', p['sections'][2]['offset'] + 1)),
          'header/sections')
    fault(artifacts, 'the tail flag cleared', payload_edit(hop.HEADER_KIND, lambda p: p.__setitem__('meshletTail', False)), 'header/meshletTail')
    fault(artifacts, 'a meshlet triangle count changed', payload_edit(hop.MESHLETS_KIND, lambda p: p['triangleCount'].__setitem__(0, 2)),
          'meshlets/triangleCount')
    fault(artifacts, 'a cull extent one step off', payload_edit(hop.CULL_KIND, lambda p: p['records'][0].__setitem__(3, 2.0000002)), 'cull/records')
    fault(artifacts, 'the sentinel census moved to W 0', payload_edit(hop.SENTINELS_KIND, lambda p: p.__setitem__('tangentsByW', [1, 0, 0, 0])), 'sentinels')
    fault(artifacts, 'two streams exchanged', lambda d: d['meshes'][0]['primitives'][0]['attributes'].reverse(), 'attributes/names')
    fault(artifacts, 'a weight stream not normalized', lambda d: d['meshes'][0]['primitives'][0]['attributes'][3].__setitem__('normalized', False),
          'attributes/starfield.weight.0/declaration')

    def color_byte(d):
        attribute = d['meshes'][0]['primitives'][0]['attributes'][1]
        import base64
        data = bytearray(base64.b64decode(attribute['data']))
        data[0] ^= 1
        attribute['data'] = base64.b64encode(bytes(data)).decode('ascii')
    fault(artifacts, 'one color byte changed', color_byte, 'attributes/starfield.color/data')
    fault(artifacts, 'the LOD layer set on by default', lambda d: d['layerSets'][1].__setitem__('defaultOn', True), 'document/layerSets')
    fault(artifacts, 'the placeholder material unlit', lambda d: d['materials'][0].__setitem__('unlit', True), 'document/materials')
    fault(artifacts, 'units 0.01', lambda d: d['units'].__setitem__('metersPerUnit', 0.01), 'units')
    fault(artifacts, 'basis Y-up', lambda d: d['sourceBasis'].__setitem__('up', [0, 1, 0]), 'basis')
    fault(artifacts, 'one diagnostic dropped', lambda d: d['diagnostics'].pop(), 'diagnostics')
    fault(artifacts, 'a normal component changed', lambda d: d['meshes'][0]['primitives'][0]['vertices'][1]['normal'].__setitem__(2, 0.5), 'normals', 'A3')
    fault(artifacts, 'a tangent w negated', lambda d: d['meshes'][0]['primitives'][0]['tangents']['values'][0].__setitem__(3, 1.0), 'tangents', 'A3')
    fault(artifacts, 'a UV1 value changed', lambda d: d['meshes'][0]['primitives'][0]['additionalTextureCoordinates'][0]['values'][2].__setitem__(0, 0.25),
          'uv1', 'A3')
    fault(artifacts, 'a triangle rewound', lambda d: d['meshes'][0]['primitives'][0]['indices'].__setitem__(slice(0, 3), [0, 2, 1]), 'indices', 'A3')
    fault(artifacts, 'a LOD triangle changed', lambda d: d['meshes'][1]['primitives'][0]['indices'].__setitem__(0, 3), 'lods/1/indices', 'A3')
    fault(artifacts, 'a census kind changed', None, 'coverage/classifications', 'A2',
          info_mutate=lambda i: i['coverage']['classifications'][-1].update({'kind': 'Typed', 'reason': None}))
    record = json.loads(json.dumps(hop.mesh_expectation_record(source)))
    good = HopResult('A', 'x').check('expectations')
    hop.compare_expectations(good, hop.mesh_expectation_record(source), record)
    altered = copy.deepcopy(record)
    altered['counts']['tangentW'] = [0, 0, 0, 5]
    bad = HopResult('A', 'x').check('expectations')
    hop.compare_expectations(bad, hop.mesh_expectation_record(source), altered)
    expect(good.passed is True and bad.passed is False and wheres(bad) == ['expectations/counts'],
           'the expectations check passes on the record it reproduces and fails at expectations/counts on an altered copy')
    return artifacts


def scope_checks(artifacts):
    scope = hop.Scope(load_json(artifacts['dump'])['document'])

    def row(code, kind, index=None, primitive=None, feature='f'):
        return {'reasonCode': code, 'outcome': 'Dropped', 'featureId': feature, 'description': 'x',
                'target': {'kind': kind, 'index': index, 'primitiveIndex': primitive}}
    expect(scope.allow(row('geometry.source-attribute-storage-omitted', 'Primitive', 0, 0, 'geometry/source-attributes/5')) is None,
           'scope: an attribute-storage row naming an attribute of its primitive allowed')
    expect(scope.allow(row('geometry.source-attribute-storage-omitted', 'Primitive', 0, 0, 'geometry/source-attributes/6')) is not None,
           'scope: an attribute-storage row naming no attribute refused')
    expect(scope.allow(row('source.opaque-payloads-omitted', 'Document')) is None, 'scope: opaque payloads on the document allowed')
    expect(scope.allow(row('geometry.source-polygon-topology-omitted', 'Primitive', 0, 0)) is not None, 'scope: Faces refused on a .mesh item')
    expect(scope.allow(row('geometry.source-point-domain-omitted', 'Primitive', 0, 0)) is not None, 'scope: a point-domain row refused on a .mesh item')
    expect(scope.control_target() == {'kind': 'Primitive', 'index': 0, 'primitiveIndex': 0}, 'scope: the control targets primitive (0, 0)')


def corpus_checks(data_dir, work):
    context = hop.Context(hop.DEFAULT_EXPECTATIONS, hop.DEFAULT_MANIFEST, data_dir)
    with open(hop.DEFAULT_MANIFEST, encoding='utf-8') as f:
        manifest = json.load(f)
    tally = {}
    for row in sorted(manifest['files'], key=lambda r: r['archive']):
        started = time.time()
        data = context.read_entry(os.path.join(data_dir, row['archive']), row['entry'], row['index'])
        source = hop.MeshSource(data, os.path.splitext(os.path.basename(row['entry']))[0])
        document = json.loads(json.dumps(synthetic.mesh_document(source)))
        info = synthetic.mesh_info(source)
        checks = hop.check_mesh(HopResult('A', row['name']), source, document, info, row['sha256'], context.expectation(source.sha256))
        controls = [hop.run_control(n, row['name'], source, document, info, checks, os.path.join(work, 'corpus', common.safe_name(n, 40)))
                    for n in hop.CONTROLS]
        for control in controls:
            counts = tally.setdefault(control['name'], {'detected': 0, 'notApplicable': 0})
            if control['detected'] is True:
                counts['detected'] += 1
            elif control['detected'] is None:
                counts['notApplicable'] += 1
        expect(all(c.passed is True for c in checks.values()) and all(c['detected'] in (True, None) for c in controls),
               'corpus %s: A1, A2, A3 and the expectations pass; controls %s (%.1f s)' % (
                   row['name'], ''.join({True: 'D', None: '-', False: 'X'}[c['detected']] for c in controls), time.time() - started))
    for name, counts in tally.items():
        expect(counts['detected'] > 0, 'corpus control %s: detected on %d, not applicable on %d' % (name, counts['detected'], counts['notApplicable']))
    out = os.path.join(work, 'resolve')
    status = resolver.main(['--manifest', hop.DEFAULT_MANIFEST, '--out', os.path.join(out, 'resolved.json'), '--data', data_dir])
    resolved = load_json(os.path.join(out, 'resolved.json'))
    expect(status == 0 and resolved['counts']['resolved'] == 67 and resolved['counts']['unresolved'] == 0,
           'the resolver resolves the 60 cover and 7 edge files (%r)' % resolved['counts'])
    altered = copy.deepcopy(manifest)
    target = altered['files'][0]
    target['sha256'] = target['sha256'][:-1] + ('0' if target['sha256'][-1] != '0' else '1')
    altered_path = common.write_json(os.path.join(out, 'altered-manifest.json'), altered)
    status = resolver.main(['--manifest', altered_path, '--out', os.path.join(out, 'resolved-altered.json'), '--data', data_dir, '--limit', '2'])
    resolved = load_json(os.path.join(out, 'resolved-altered.json'))
    expect(status == 1 and [s['resolution']['status'] for s in resolved['samples']] == ['unresolved', 'resolved'],
           'an altered digit leaves exactly that row unresolved (%r)' % [s['resolution']['tried'][:1] for s in resolved['samples']])


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--corpus', action='store_true')
    parser.add_argument('--data')
    parser.add_argument('--out')
    args = parser.parse_args(argv)
    work = tempfile.mkdtemp(prefix='gate2-starfield-selfcheck-')
    artifacts = synthetic_checks(work)
    scope_checks(artifacts)
    if args.corpus:
        data_dir = resolver.resolve_data_dir(args.data)
        print('Starfield Data: %s' % data_dir)
        corpus_checks(data_dir, work)
    if args.out:
        common.write_json(os.path.join(args.out, 'selfcheck_starfield_gate2%s.json' % ('-corpus' if args.corpus else '')),
                          {'checks': RESULTS, 'failed': FAILURES, 'passed': not FAILURES, 'corpus': args.corpus})
    if FAILURES:
        print('%d expectation(s) failed' % len(FAILURES))
        return 1
    print('all %d expectations hold' % len(RESULTS))
    return 0


if __name__ == '__main__':
    sys.exit(main())

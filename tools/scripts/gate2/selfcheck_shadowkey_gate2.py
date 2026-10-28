# SPDX-License-Identifier: 0BSD
"""Self-check of the gate-2 Shadowkey hop A, its controls and its gate scope (exit 1 on any failed expectation).

Synthetic (always): the hand-built slot and zone sets of ``shadowkey_gate2_synthetic`` pass A1, A2 and A3 (the
expectations check is not applicable: no checked-in record describes them); every hop-A control is detected through
``synthetic_control_exercise``; a list of hand-made faults, each in a copy of a set's dump or coverage report, fails exactly
at the label it targets (a wrong header count, a missing frame row, a wrong unit or basis, a wrong diagnostic, a skin
image's original, a normal mode, a point index, a clip time, a census kind, a Dropped census element, a placement matrix,
a placed slot, the palette key, a texture's palette index, the sky's transform, and since the zone textures of
2026-10-26 a drawer triangle written unreversed, a light-row variant drawn through the .pal, a bilinear terrain sampler,
a light-row PNG with a changed aspect ratio, the roofs layer set off by default, the nudge read from byte 34, a terrain
row count); the expectations check fails at the
key a copied record alters and passes on an unaltered copy; the scope admits the plan's reasons on their targets and
refuses others (a Faces row on any target, the terrain included, since no primitive states a face list; an
exclusive-layer omission on the default skin or on a one-skin record; an unknown reason).

``--corpus`` (needs the Shadowkey application directory): every cover slot and zone decoded, a document built from the
decode as the reader plans it (``shadowkey_gate2_synthetic.slot_document`` / ``zone_document``), and hop A run on it:
A1 to A3 pass, the expectations check reproduces every checked-in record, every control is detected or not applicable with
its reason (the counts are printed); and the resolver resolves every row (slots extracted into a temporary directory) and
refuses a manifest copy with one altered SHA-256 digit.

Usage: python selfcheck_shadowkey_gate2.py [--corpus] [--root <dir>] [--out <dir>]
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
import shadowkey_gate2_resolve as resolver  # noqa: E402
import shadowkey_gate2_synthetic as synthetic  # noqa: E402
import shadowkey_hop_a as hop  # noqa: E402
import shadowkey_probe as probe  # noqa: E402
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


def run_checks(kind, artifacts, document, info, expectation=None):
    result = HopResult('A', 'selfcheck')
    if kind == 'slot':
        source = hop.SlotSource(probe.read(artifacts['source']), artifacts['name'])
        return hop.check_slot(result, source, document, info, None, expectation), source
    zone = hop.ZoneSource(artifacts['root'], artifacts['stem'], hop.Context(None, None, artifacts['root']))
    return hop.check_zone(result, zone, document, info, None, None, expectation), zone


def wheres(check):
    return [m.where for m in check.mismatches]


def fault(kind, artifacts, label, mutate, where, target='A1', info_mutate=None):
    """A copy of the set's dump (and coverage) altered by ``mutate`` must fail check ``target`` at ``where``."""
    document = copy.deepcopy(load_json(artifacts['dump'])['document'])
    info = copy.deepcopy(load_json(artifacts['fidelity']))
    if mutate:
        mutate(document)
    if info_mutate:
        info_mutate(info)
    checks, _ = run_checks(kind, artifacts, document, info)
    expect(checks[target].passed is False and where in wheres(checks[target]),
           '%s fault "%s" fails %s at %s (reported %s)' % (kind, label, target, where, wheres(checks[target])[:4]))


def payload_edit(kind_name, edit):
    def mutate(document):
        row = next(r for r in document['nativeStates'] if r['kind'] == kind_name)
        payload = json.loads(row['payloadJson'])
        edit(payload)
        row['payloadJson'] = json.dumps(payload)
    return mutate


def synthetic_checks(work):
    slot = synthetic.write_set(os.path.join(work, 'slot'), 'slot')
    zone = synthetic.write_set(os.path.join(work, 'zone'), 'zone')
    for kind, artifacts in (('slot', slot), ('zone', zone)):
        checks, _ = run_checks(kind, artifacts, load_json(artifacts['dump'])['document'], load_json(artifacts['fidelity']))
        expect([checks[k].to_dict()['status'] for k in ('A1', 'A2', 'A3', 'expectations')] == ['pass', 'pass', 'pass', 'not-applicable'],
               'the synthetic %s set passes A1, A2 and A3; expectations not applicable (%s)' % (
                   kind, [(k, c.to_dict()['status'], wheres(c)[:3]) for k, c in checks.items()]))
    for name in hop.SLOT_CONTROLS + hop.ZONE_CONTROLS:
        ex = hop.synthetic_control_exercise(name, os.path.join(work, 'controls', common.safe_name(name, 40)))
        expect(ex['detected'] is True and ex['firstMismatch'] and ex['firstMismatch']['where'] == ex['expectedMismatchWhere'],
               'control detected on the synthetic set at its own label: %s (%s)' % (name, ex['expectedMismatchWhere']))
    # Slot faults.
    fault('slot', slot, 'one frame too many in the header row', payload_edit(hop.HEADER_KIND, lambda p: p.__setitem__('frames', p['frames'] + 1)), 'header/frames')
    fault('slot', slot, 'the frame row removed', lambda d: d['nativeStates'].__delitem__(
        next(i for i, r in enumerate(d['nativeStates']) if r['kind'] == hop.FRAMES_KIND)), 'frames/presence')
    fault('slot', slot, 'units 1/256', lambda d: d['units'].__setitem__('metersPerUnit', 1.0 / 256), 'units')
    fault('slot', slot, 'basis Z-up', lambda d: d['sourceBasis'].__setitem__('up', [0, 0, 1]), 'basis')
    fault('slot', slot, 'one diagnostic dropped', lambda d: d['diagnostics'].pop(), 'diagnostics')
    fault('slot', slot, 'a skin original replaced', lambda d: d['images'][1]['source']['original'].__setitem__('sha256', '0' * 64), 'images/1/original')
    fault('slot', slot, 'the displayed key drawn opaque', lambda d: d['materials'][0].__setitem__('alphaMode', 'Opaque'), 'document/materials')
    fault('slot', slot, 'a skin layer set on by default', lambda d: d['layerSets'][1].__setitem__('defaultOn', True), 'document/layerSets')
    fault('slot', slot, 'a clip track on one node only', lambda d: d['animations'][0]['morphTracks'].pop(), 'clips/0/tracks')
    fault('slot', slot, 'normal mode Vertex', lambda d: d['meshes'][0]['primitives'][0].__setitem__('normalMode', 'Vertex'), 'meshes/0/normalMode', 'A3')
    fault('slot', slot, 'one point index changed', lambda d: d['meshes'][1]['primitives'][0]['pointIndices']['values'].__setitem__(0, 1), 'meshes/1/pointIndices', 'A3')
    fault('slot', slot, 'one key time changed', lambda d: d['animations'][1]['morphTracks'][1]['times'].__setitem__(1, 0.5), 'clips/1/tracks/1/times', 'A3')
    fault('slot', slot, 'a texCoord changed', lambda d: d['meshes'][0]['primitives'][0]['vertices'][4]['texCoord'].__setitem__(0, 0.25), 'meshes/0/texCoords', 'A3')
    fault('slot', slot, 'one absolute target lane changed', lambda d: d['meshes'][0]['primitives'][0]['morphTargets'][0]['absolutePositions'][2].__setitem__(1, 1.5),
          'meshes/0/targets/absolutePositions', 'A3')
    def unmirrored(d):
        vertex = d['meshes'][0]['primitives'][0]['vertices'][1]
        vertex['position'][0] = -vertex['position'][0]
    fault('slot', slot, 'a vertex shown unmirrored (x as stored)', unmirrored, 'meshes/0/positions', 'A3')

    def stored_order(d):
        indices = d['meshes'][0]['primitives'][0]['indices']
        indices[1], indices[2] = indices[2], indices[1]
    fault('slot', slot, 'a face in stored corner order', stored_order, 'meshes/0/indices', 'A3')
    fault('slot', slot, 'a sampler filtered (not point sampled)',
          lambda d: d['samplers'][0].__setitem__('minFilter', 'Automatic'), 'document/samplers')
    fault('slot', slot, 'a census kind changed', None, 'coverage/classifications', 'A2',
          info_mutate=lambda i: i['coverage']['classifications'][0].__setitem__('kind', 'NativeOnly'))
    fault('slot', slot, 'a census element Dropped', None, 'coverage/dropped', 'A2',
          info_mutate=lambda i: i['coverage']['classifications'][1].update({'kind': 'Dropped', 'reason': 'x'}))
    # Zone faults.
    fault('zone', zone, 'the grid name changed', payload_edit(hop.ZONE_HEADER_KIND, lambda p: p.__setitem__('name', 'other')), 'header/grid')
    fault('zone', zone, 'one cell prototype changed', payload_edit(hop.ZONE_CELLS_KIND, lambda p: p['prototype'].__setitem__(0, 1)), 'cells/prototype')
    fault('zone', zone, 'one floor corner changed', payload_edit(hop.ZONE_PROTOTYPES_KIND, lambda p: p['floorCorners'][1].__setitem__(1, 65)),
          'prototypes/floorCorners')
    fault('zone', zone, 'a placement resolved to another slot', payload_edit(hop.ZONE_PLACEMENTS_KIND, lambda p: p['records'][0].__setitem__('slot', 2)),
          'placements/records')
    fault('zone', zone, 'the sky drawn without its basis map', lambda d: next(n for n in d['nodes'] if n['name'] == 'sky').__setitem__(
        'localTransform', list(hop.IDENTITY)), 'structure/sky')
    fault('zone', zone, 'the sky at the former MeshToZone placement (unturned, undoubled, unlifted)',
          lambda d: next(n for n in d['nodes'] if n['name'] == 'sky').__setitem__('localTransform', list(hop.MESH_TO_ZONE)),
          'structure/sky')
    fault('zone', zone, 'zone units 1/256', lambda d: d['units'].__setitem__('metersPerUnit', 1.0 / 256), 'units')
    fault('zone', zone, 'zone basis Y-up', lambda d: d['sourceBasis'].__setitem__('up', [0, 1, 0]), 'basis')

    def move_placement(d):
        node = next(n for n in d['nodes'] if n['name'] == 'ent:1')
        node['localTransform'][12] += 1
    fault('zone', zone, 'a placement translated by one unit', move_placement, 'placements/1/matrix', 'A3')

    def other_slot(d):
        node = next(n for n in d['nodes'] if n['name'] == 'ent:0')
        child = d['nodes'][node['children'][0]]
        child['name'] = '002' + child['name'][3:]
    fault('zone', zone, 'a placed node named after another slot', other_slot, 'placements/0/slot', 'A3')
    fault('zone', zone, 'a palette key added (the game keys no zone texel)',
          lambda d: d['palettes'][0].__setitem__('transparentIndices', [6]), 'palette/transparent', 'A3')
    fault('zone', zone, 'a texture bound to no palette',
          lambda d: next(i for i in d['images'] if i['source']['container'] == hop.TEXTURE_CONTAINER)['source'].__setitem__('paletteIndex', None),
          'textures/0/paletteIndex', 'A3')
    def unreversed(d):
        vertices = d['meshes'][0]['primitives'][0]['vertices']
        vertices[0], vertices[2] = vertices[2], vertices[0]
    fault('zone', zone, 'a terrain triangle written in the drawer\'s order, not reversed', unreversed, 'terrain/main/positions', 'A3')

    def variant_through_pal(d):
        variant = next(i for i in d['images'] if i['source']['container'] == hop.LIGHT_ROW_CONTAINER)
        base = d['images'][variant['source']['derivation']['inputImageIndices'][0]]
        variant['source']['derivation']['payload'] = dict(base['source']['standardPayload']['payload'])
    fault('zone', zone, 'a light-row variant drawn through the .pal, not its .zlu row', variant_through_pal,
          'terrain/variants/0/plte', 'A3')
    def variant_changed_aspect(d):
        variant = next(i for i in d['images'] if i['source']['container'] == hop.LIGHT_ROW_CONTAINER)
        derivation = variant['source']['derivation']
        _, _, palette, indices = hop.png_pixels(hop.decode_b64(derivation['payload']['content']))
        # Keep every index and palette entry, and leave both descriptors claiming 128 x 128: only the PNG shape changes.
        png = synthetic.indexed_png(256, 64, indices.reshape(-1), palette)
        derivation['payload'] = synthetic.payload_row('png', png)
    fault('zone', zone, 'a light-row PNG reshaped to 256 x 64 with the same flattened indices', variant_changed_aspect,
          'terrain/variants/0/dimensions', 'A3')
    fault('zone', zone, 'the terrain sampled bilinear', lambda d: d['samplers'][0].__setitem__('minFilter', 'Linear'),
          'terrain/variants/0/sampler', 'A3')
    fault('zone', zone, 'the roofs layer set off by default',
          lambda d: next(s for s in d['layerSets'] if s['id'] == 'shadowkey.zone.roofs').__setitem__('defaultOn', False),
          'structure/terrainLayerSets')
    fault('zone', zone, 'the nudge read from byte 34',
          payload_edit(hop.ZONE_PROTOTYPES_KIND, lambda p: p.__setitem__('nudge', list(p['byte34']))), 'prototypes/nudge')
    fault('zone', zone, 'one triangle more in the terrain row',
          payload_edit(hop.ZONE_TERRAIN_KIND, lambda p: p.__setitem__('kept', p['kept'] + 1)), 'terrain/row/kept')
    # The expectations check: an altered copy of a record fails at its key, an unaltered one passes.
    source = hop.SlotSource(probe.read(slot['source']), slot['name'])
    record = json.loads(json.dumps(hop.slot_expectation_record(source)))
    good = HopResult('A', 'x').check('expectations')
    hop.compare_expectations(good, hop.slot_expectation_record(source), record, hop.SLOT_EXPECTATION_KEYS)
    altered = copy.deepcopy(record)
    altered['digests']['positions'] = '0' * 64
    bad = HopResult('A', 'x').check('expectations')
    hop.compare_expectations(bad, hop.slot_expectation_record(source), altered, hop.SLOT_EXPECTATION_KEYS)
    expect(good.passed is True and bad.passed is False and wheres(bad) == ['expectations/digests'],
           'the expectations check passes on the record it reproduces and fails at expectations/digests on an altered copy')


def scope_checks(work):
    zone_doc = load_json(synthetic.write_set(os.path.join(work, 'scope-zone'), 'zone')['dump'])['document']
    slot_doc = load_json(synthetic.write_set(os.path.join(work, 'scope-slot'), 'slot')['dump'])['document']
    zone_scope, slot_scope = hop.Scope(zone_doc), hop.Scope(slot_doc)

    def row(code, kind, index=None, primitive=None, description='x'):
        return {'reasonCode': code, 'outcome': 'Dropped', 'featureId': 'f', 'description': description,
                'target': {'kind': kind, 'index': index, 'primitiveIndex': primitive}}
    sky = next(i for i, m in enumerate(zone_doc['meshes']) if m['name'].endswith(' sky'))
    expect(zone_scope.allow(row('geometry.source-polygon-topology-omitted', 'Primitive', 0, 0)) is not None,
           'scope: Faces on the zone terrain refused (no primitive states a face list since the zone textures)')
    expect(zone_scope.allow(row('geometry.source-polygon-topology-omitted', 'Primitive', sky, 0)) is not None, 'scope: Faces on the zone sky refused')
    expect(slot_scope.allow(row('geometry.source-polygon-topology-omitted', 'Primitive', 0, 0)) is not None, 'scope: Faces on a mesh item refused')
    expect(zone_scope.allow(row('source.palette-provenance-omitted', 'Palette', 0)) is None, 'scope: palette provenance on a zone allowed')
    expect(slot_scope.allow(row('source.palette-provenance-omitted', 'Palette', 0)) is not None, 'scope: palette provenance on a mesh item refused')
    expect(slot_scope.allow(row('geometry.source-point-domain-omitted', 'Primitive', 0, 0)) is None
           and slot_scope.allow(row('source.opaque-payloads-omitted', 'Document')) is None, 'scope: point domain and opaque payloads allowed')
    expect(slot_scope.allow(row('source.opaque-payloads-omitted', 'Primitive', 0, 0)) is not None, 'scope: opaque payloads on a primitive refused')
    omitted = 'Clip 0 \'seq00\' omits this original morph track for node 1 in unselected exclusive layer \'skin01\'.'
    expect(slot_scope.allow(row('draw.exclusive-layer-morph-omitted', 'Animation', 0, description=omitted)) is None,
           'scope: an exclusive-layer omission of an unselected skin node allowed')
    expect(slot_scope.allow(row('draw.exclusive-layer-morph-omitted', 'Animation', 0, description=omitted.replace('node 1', 'node 0'))) is not None,
           'scope: an exclusive-layer omission of the default skin node refused')
    expect(zone_scope.allow(row('draw.exclusive-layer-morph-omitted', 'Animation', 0, description=omitted)) is not None,
           'scope: an exclusive-layer omission on a document without skin layer sets refused')
    expect(slot_scope.allow(row('geometry.source-attribute-storage-omitted', 'Primitive', 0, 0)) is not None, 'scope: an unknown reason refused')
    expect(slot_scope.control_target() == {'kind': 'Primitive', 'index': 0, 'primitiveIndex': 0}
           and zone_scope.control_target()['index'] == sky, 'scope: the control targets mesh 0 on a mesh item and the sky mesh on a zone')


def corpus_checks(root, work):
    context = hop.Context(hop.DEFAULT_EXPECTATIONS, hop.DEFAULT_MANIFEST, root)
    with open(hop.DEFAULT_MANIFEST, encoding='utf-8') as f:
        manifest = json.load(f)
    pack = probe.load_pack(root)
    tally = {}
    for row in manifest['slots']:
        started = time.time()
        source = hop.SlotSource(probe.slot_bytes(pack, row['slot']), os.path.splitext(row['entry'])[0])
        document = json.loads(json.dumps(synthetic.slot_document(source)))
        info = synthetic.slot_info(source)
        result = HopResult('A', row['name'])
        checks = hop.check_slot(result, source, document, info, row['sha256'], context.expectation('slot', source.sha256))
        controls = [hop.run_slot_control(n, row['name'], source, document, info, checks, os.path.join(work, 'corpus', common.safe_name(n, 40)))
                    for n in hop.SLOT_CONTROLS]
        record_controls(tally, controls)
        expect(all(c.passed is True for c in checks.values()) and all(c['detected'] in (True, None) for c in controls),
               'corpus %s: A1, A2, A3 and the expectations pass; controls %s (%.1f s)' % (
                   row['name'], ''.join({True: 'D', None: '-', False: 'X'}[c['detected']] for c in controls), time.time() - started))
    for row in manifest['zones']:
        started = time.time()
        zone = hop.ZoneSource(root, row['stem'], context)
        document = json.loads(json.dumps(synthetic.zone_document(zone)))
        info = synthetic.zone_info(zone)
        result = HopResult('A', row['name'])
        checks = hop.check_zone(result, zone, document, info, row['sha256'], row['files'], context.expectation('zone', zone.zmp_sha256))
        controls = [hop.run_zone_control(n, row['name'], zone, document, info, checks, os.path.join(work, 'corpus', common.safe_name(n, 40)))
                    for n in hop.ZONE_CONTROLS]
        record_controls(tally, controls)
        expect(all(c.passed is True for c in checks.values()) and all(c['detected'] in (True, None) for c in controls),
               'corpus %s: A1, A2, A3 and the expectations pass; controls %s (%.1f s)' % (
                   row['name'], ''.join({True: 'D', None: '-', False: 'X'}[c['detected']] for c in controls), time.time() - started))
    for name, counts in tally.items():
        expect(counts['detected'] > 0, 'corpus control %s: detected on %d, not applicable on %d' % (name, counts['detected'], counts['notApplicable']))
    # The resolver: every row resolves (slots extracted), and an altered digit is refused.
    out = os.path.join(work, 'resolve')
    status = resolver.main(['--manifest', hop.DEFAULT_MANIFEST, '--out', os.path.join(out, 'resolved.json'), '--extract-dir',
                            os.path.join(out, 'sources'), '--root', root])
    resolved = load_json(os.path.join(out, 'resolved.json'))
    extracted = sorted(os.listdir(os.path.join(out, 'sources')))
    expect(status == 0 and resolved['counts'] == {'resolved': 31, 'unresolved': 0} and len(extracted) == 22,
           'the resolver resolves 22 slots and 9 zones and extracts exactly the 22 cover slots (%r, %d files)' % (resolved['counts'], len(extracted)))
    altered = copy.deepcopy(manifest)
    altered['slots'][0]['sha256'] = ('1' if altered['slots'][0]['sha256'][0] != '1' else '2') + altered['slots'][0]['sha256'][1:]
    altered['zones'][0]['files'][altered['zones'][0]['stem'] + '.zcp']['sha256'] = '0' * 64
    altered_path = common.write_json(os.path.join(out, 'altered-manifest.json'), altered)
    status = resolver.main(['--manifest', altered_path, '--out', os.path.join(out, 'resolved-altered.json'), '--extract-dir',
                            os.path.join(out, 'sources-altered'), '--root', root, '--limit', '0'])
    resolved = load_json(os.path.join(out, 'resolved-altered.json'))
    unresolved = [s['name'] for s in resolved['samples'] if s['resolution']['status'] != 'resolved']
    expect(status == 1 and sorted(unresolved) == sorted([altered['slots'][0]['name'], altered['zones'][0]['name']]),
           'an altered slot digit and an altered zone companion digit leave exactly those rows unresolved (%r)' % unresolved)


def record_controls(tally, controls):
    for control in controls:
        counts = tally.setdefault(control['name'], {'detected': 0, 'notApplicable': 0})
        if control['detected'] is True:
            counts['detected'] += 1
        elif control['detected'] is None:
            counts['notApplicable'] += 1


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--corpus', action='store_true')
    parser.add_argument('--root')
    parser.add_argument('--out')
    args = parser.parse_args(argv)
    work = tempfile.mkdtemp(prefix='gate2-shadowkey-selfcheck-')
    synthetic_checks(work)
    scope_checks(work)
    if args.corpus:
        root, how = probe.resolve_root(args.root)
        print('corpus root: %s (via %s)' % (root, how))
        corpus_checks(root, work)
    if args.out:
        common.write_json(os.path.join(args.out, 'selfcheck_shadowkey_gate2%s.json' % ('-corpus' if args.corpus else '')),
                          {'checks': RESULTS, 'failed': FAILURES, 'passed': not FAILURES, 'corpus': args.corpus})
    if FAILURES:
        print('%d expectation(s) failed' % len(FAILURES))
        return 1
    print('all %d expectations hold' % len(RESULTS))
    return 0


if __name__ == '__main__':
    sys.exit(main())

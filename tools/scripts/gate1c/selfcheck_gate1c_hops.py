# SPDX-License-Identifier: 0BSD
"""Self-check of the gate-1c hops on synthetic sets and on retail payloads (exit 1 on any failed expectation).

Every comparison must be able to pass and to fail: each hop runs on a pristine set built in the readers' documented
layout (``gate1c_synthetic``, ``gate1c_exercises``) and must pass with every control detected, then on copies mutated
one way at a time and must fail AT THE CHECK that owns the mutation (a failure elsewhere would prove nothing about that
comparison). The readers' rule is the proper half turn about X, Q = diag(1, -1, -1), with faces in stored corner order;
every mutation named "v1" restores a piece of the retired mirroring rule ((x, -y, z), faces reversed). Covered: A6 (a
vertex position, a plane key, a triangle stream, the omitted planes, the unfold flag, the unit row, a stored UV, the
payload digest, the retired reversed face order, the v1 position z and normal z), A7 (deltas accumulated, a Linear
clip, the derived final key dropped, Vertex instead of Flat, a target name, the v1 z on the keyframe and deltas, on the
deltas alone), A2 (an extra element, a NativeOnly element typed, a Dropped element, the point reason), A3x (a UV one unit
in the last place off, a texel size, the v1 position z, the retired (A, C, B) triangles), A4x (a palette entry, an
Original digest, a solid color two units off, a tRNS chunk, a material row), G2 (every scope rule and the evidence rule
on hand-built rows, the point domains, the vertex count), basis (the record's native points against the hand-written
list, the measured map proper on all three artifacts, the dump and GLB apex against hand arithmetic, today's mirrored
reader in the dump (measured triple +1), the GLB and the package failing only the chirality check, the mirror control's
GLB copy equal to that reader written through the writer, a point inversion through the node, a left-handed
declaration, the retired z-symmetric pyramid refused), decline, the legacy UV rule on hand vectors, the resolver on
hand-built archives (D6 names, a name at the
wrong index, a stored digest, a ROB segment type, a shadowed name), and, when the Sample corpus is on this machine,
pristine passes on retail payloads (ARCH3D 44005, DOGA001.3DC, NECRISLE.ROB NCGATE01).

Usage: python selfcheck_gate1c_hops.py [--json <out.json>] [--repo <repository root>]
"""

import base64
import copy
import hashlib
import json
import os
import struct
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(1, os.path.join(os.path.dirname(HERE), 'gate1a'))

import gate1c_common as common  # noqa: E402
import gate1c_exercises as exercises  # noqa: E402
import gate1c_resolve as resolve  # noqa: E402
import gate1c_synthetic as synthetic  # noqa: E402
import hop_a2  # noqa: E402
import hop_a3x  # noqa: E402
import hop_a4x  # noqa: E402
import hop_a6  # noqa: E402
import hop_a7  # noqa: E402
import hop_basis  # noqa: E402
import hop_decline  # noqa: E402
import hop_g2  # noqa: E402
import legacy_uv  # noqa: E402
import numpy as np  # noqa: E402

FAILURES = []
RESULTS = []


def expect(condition, message):
    RESULTS.append({'ok': bool(condition), 'message': message})
    if not condition:
        FAILURES.append(message)
        print('FAIL: ' + message)
    else:
        print('ok:   ' + message)


def mutated(sample, work, name, change, key='dump'):
    """A copy of the sample whose ``key`` JSON is changed by ``change(document)`` (in place) and written beside."""
    envelope = common.load_json(sample[key])
    change(envelope)
    path = os.path.join(work, name + '-' + key + '.json')
    with open(path, 'w', encoding='utf-8') as handle:
        json.dump(envelope, handle)
    return dict(sample, **{key: path})


def statuses(entry):
    return {c['name']: c['status'] for c in entry['checks']}


def fails_at(entry, check):
    state = statuses(entry)
    return state.get(check) == 'fail'


def passes_at(entry, check):
    return statuses(entry).get(check) == 'pass'


def each_vertex(envelope):
    for mesh in envelope['document']['meshes']:
        for primitive in mesh['primitives']:
            for vertex in primitive['vertices']:
                yield vertex


def unnegate_z(envelope):
    """The v1 position rule restored: every vertex z negated back, (x, -y, -z) to (x, -y, z)."""
    for vertex in each_vertex(envelope):
        vertex['position'][2] = -vertex['position'][2]


def reverse_triangles(envelope):
    """The retired (A, C, B) orientation restored: every triangle's second and third index exchanged."""
    for mesh in envelope['document']['meshes']:
        for primitive in mesh['primitives']:
            indices = primitive['indices']
            for t in range(0, len(indices) - 2, 3):
                indices[t + 1], indices[t + 2] = indices[t + 2], indices[t + 1]


def pristine(entry):
    return not entry.get('error') and entry['passed'] and entry.get('oracleValid') is not False and \
        all(c.get('detected') in (True, None) for c in entry['controls'])


def b64_int16(values):
    return base64.b64encode(b''.join(struct.pack('<h', v) for v in values)).decode('ascii')


def first_primitive(document):
    return document['document']['meshes'][0]['primitives'][0]


def check_a6(work):
    sample, oracle = exercises.static_set(os.path.join(work, 'a6'))
    run = lambda s: hop_a6.run(s, common.SampleOracle(s), os.path.join(work, 'a6-hop')).to_dict()  # noqa: E731
    entry = run(sample)
    expect(pristine(entry), 'A6 passes the pristine static set with its control detected: %s' % [
        (c['name'], c['status']) for c in entry['checks'] if c['status'] != 'pass'])
    geometry, planes_row, header, omissions, rows, identity = hop_a6.CHECK_NAMES[2], hop_a6.CHECK_NAMES[1], hop_a6.CHECK_NAMES[0], \
        hop_a6.CHECK_NAMES[3], hop_a6.CHECK_NAMES[4], hop_a6.CHECK_NAMES[5]

    def flip_y(envelope):
        vertex = first_primitive(envelope)['vertices'][1]
        vertex['position'][1] = -vertex['position'][1] if vertex['position'][1] != 0 else 1.0
    expect(fails_at(run(mutated(sample, work, 'a6-y', flip_y)), geometry), 'A6: one vertex position changed fails the geometry check')

    def key(envelope):
        row = next(r for r in envelope['document']['nativeStates'] if r['kind'] == common.PLANES_KIND)
        payload = json.loads(row['payloadJson'])
        payload['planes'][0]['textureKey'] += 1
        row['payloadJson'] = json.dumps(payload)
    expect(fails_at(run(mutated(sample, work, 'a6-key', key)), planes_row), 'A6: a plane key changed fails the planes-row check')

    def swap(envelope):
        indices = first_primitive(envelope)['indices']
        indices[1], indices[2] = indices[2], indices[1]
    expect(fails_at(run(mutated(sample, work, 'a6-tri', swap)), geometry), 'A6: two triangle corners exchanged fail the geometry check')

    def drop_omitted(envelope):
        envelope['document']['nativeStates'] = [r for r in envelope['document']['nativeStates'] if r['kind'] != common.OMITTED_KIND]
    expect(fails_at(run(mutated(sample, work, 'a6-omitted', drop_omitted)), omissions), 'A6: the omitted-planes row removed fails the omissions check')

    def unfold(envelope):
        row = next(r for r in envelope['document']['nativeStates'] if r['kind'] == common.UV_RULE_KIND)
        payload = json.loads(row['payloadJson'])
        payload['unfoldApplied'] = True
        row['payloadJson'] = json.dumps(payload)
    expect(fails_at(run(mutated(sample, work, 'a6-unfold', unfold)), identity), 'A6: the packed-UV unfold applied to a loose record fails the identity check (D2)')

    def units(envelope):
        envelope['document']['units']['metersPerUnit'] = common.METERS_PER_UNIT['Redguard']
    expect(fails_at(run(mutated(sample, work, 'a6-units', units)), identity), "A6: the Redguard unit row on a Daggerfall record fails the identity check")

    def uv(envelope):
        attribute = next(a for a in first_primitive(envelope)['attributes'] if a['name'] == common.UV_ATTRIBUTE)
        data = bytearray(base64.b64decode(attribute['data']))
        data[0] ^= 0x01
        attribute['data'] = base64.b64encode(bytes(data)).decode('ascii')
    doctored = run(mutated(sample, work, 'a6-uv', uv))
    expect(fails_at(doctored, geometry) and fails_at(doctored, rows), 'A6: one stored UV changed fails the geometry check and the stored-UV stream digest')

    def digest(envelope):
        envelope['document']['sourceProvenance']['sha256'] = '0' * 64
    expect(fails_at(run(mutated(sample, work, 'a6-sha', digest)), header), 'A6: a wrong source digest fails the header check')

    def reversed_face(envelope):
        primitive = first_primitive(envelope)
        count = 4
        vertices = primitive['vertices']
        points = primitive['pointIndices']['values']
        reversed_order = [0, 3, 2, 1]
        vertices[0:count] = [vertices[i] for i in reversed_order]
        points[0:count] = [points[i] for i in reversed_order]
    expect(fails_at(run(mutated(sample, work, 'a6-winding', reversed_face)), geometry),
           'A6: a face written in the retired reversed corner order (c0, c(n-1), .., c1) fails the geometry check')
    expect(fails_at(run(mutated(sample, work, 'a6-v1-z', unnegate_z)), geometry),
           'A6: the v1 position rule (x, -y, z) (every vertex z left unnegated, the mirror image) fails the geometry check')

    def unnegate_normal_z(envelope):
        for vertex in each_vertex(envelope):
            vertex['normal'][2] = -vertex['normal'][2]
    expect(fails_at(run(mutated(sample, work, 'a6-v1-nz', unnegate_normal_z)), geometry),
           'A6: the v1 normal rule (nx, -ny, nz) / 256 (every normal z left unnegated; a zero nz differs in its sign bit) fails the geometry check')


def check_a7(work):
    sample, oracle = exercises.stack_set(os.path.join(work, 'a7'))
    run = lambda s: hop_a7.run(s, common.SampleOracle(s), os.path.join(work, 'a7-hop')).to_dict()  # noqa: E731
    entry = run(sample)
    expect(pristine(entry), 'A7 passes the pristine narrow stack with its control detected: %s' % [
        (c['name'], c['status']) for c in entry['checks'] if c['status'] != 'pass'])
    rows_check, geometry, poses, unreferenced, clip, identity = hop_a7.CHECK_NAMES

    def accumulate(envelope):
        for primitive in envelope['document']['meshes'][0]['primitives']:
            targets = primitive['morphTargets']
            for t in range(len(targets) - 1, 0, -1):
                targets[t]['positionDeltas'] = [[a - b for a, b in zip(cur, prev)] for cur, prev in
                                                zip(targets[t]['positionDeltas'], targets[t - 1]['positionDeltas'])]
    expect(fails_at(run(mutated(sample, work, 'a7-acc', accumulate)), poses), 'A7: deltas stored frame to frame (accumulated reading) fail the pose check')

    def linear(envelope):
        envelope['document']['animations'][0]['morphTargetTracks'][0]['weight']['interpolation'] = 'Linear'
    expect(fails_at(run(mutated(sample, work, 'a7-linear', linear)), clip), 'A7: a Linear pose clip fails the clip check')

    def no_final(envelope):
        tracks = envelope['document']['animations'][0]['morphTargetTracks']
        tracks[-1]['weight']['values'][-1] = 0.0
    expect(fails_at(run(mutated(sample, work, 'a7-final', no_final)), clip), 'A7: the derived final key dropped fails the clip check')

    def vertex_mode(envelope):
        first_primitive(envelope)['normalMode'] = 'Vertex'
    expect(fails_at(run(mutated(sample, work, 'a7-flat', vertex_mode)), geometry), 'A7: Vertex instead of Flat normals fails the geometry check (D4)')

    def rename(envelope):
        first_primitive(envelope)['morphTargets'][0]['name'] = 'pose 1'
    expect(fails_at(run(mutated(sample, work, 'a7-name', rename)), poses), "A7: a target not named 'pose NNN' fails the pose check")

    def unnegate_delta_z(envelope):
        for mesh in envelope['document']['meshes']:
            for primitive in mesh['primitives']:
                for target in primitive['morphTargets']:
                    for delta in target['positionDeltas']:
                        delta[2] = -delta[2]
    expect(fails_at(run(mutated(sample, work, 'a7-v1-delta-z', unnegate_delta_z)), poses),
           'A7: narrow deltas written by the v1 rule (z left unnegated) fail the pose check')

    def unnegate_stack_z(envelope):
        unnegate_z(envelope)
        unnegate_delta_z(envelope)
    doctored = run(mutated(sample, work, 'a7-v1-z', unnegate_stack_z))
    expect(fails_at(doctored, geometry) and fails_at(doctored, poses),
           'A7: the keyframe and its deltas written by the v1 rule (x, -y, z) fail the geometry and the pose checks')


def check_a2(work):
    sample, oracle = exercises.static_set(os.path.join(work, 'a2'))
    run = lambda s: hop_a2.run(s, common.SampleOracle(s), None).to_dict()  # noqa: E731
    entry = run(sample)
    expect(pristine(entry), 'A2 passes the pristine static set with its control detected')

    def extra(document):
        document['coverage']['elements'].append({'identity': 'unclaimed:1-2', 'kind': 'x'})
        document['coverage']['total'] += 1
    expect(fails_at(run(mutated(sample, work, 'a2-extra', extra, key='fidelity')), hop_a2.CHECK_CENSUS), 'A2: an extra element fails the census check')

    def typed(document):
        row = next(c for c in document['coverage']['classifications'] if c['kind'] == 'NativeOnly')
        row['kind'] = 'Typed'
    expect(fails_at(run(mutated(sample, work, 'a2-typed', typed, key='fidelity')), hop_a2.CHECK_CLASSES), 'A2: a NativeOnly element typed fails the classification check')

    def dropped(document):
        document['coverage']['classifications'][0]['kind'] = 'Dropped'
        document['coverage']['dropped'] = 1
    expect(fails_at(run(mutated(sample, work, 'a2-dropped', dropped, key='fidelity')), hop_a2.CHECK_CLASSES), 'A2: a Dropped element fails the classification check')

    def reason(document):
        row = next(c for c in document['coverage']['classifications'] if c['elementIdentity'] == 'points')
        row['reason'] = None
    expect(fails_at(run(mutated(sample, work, 'a2-reason', reason, key='fidelity')), hop_a2.CHECK_CLASSES),
           'A2: the point list without the unreferenced-point reason (point 6 reaches no vertex) fails the classification check')


def check_a3x(work):
    sample, oracle = exercises.static_set(os.path.join(work, 'a3x'))
    run = lambda s: hop_a3x.run(s, common.SampleOracle(s), None).to_dict()  # noqa: E731
    entry = run(sample)
    expect(pristine(entry), 'A3x passes the pristine static set with both controls detected')

    def ulp(envelope):
        vertex = first_primitive(envelope)['vertices'][0]
        vertex['texCoord'][0] = float(np.nextafter(np.float32(vertex['texCoord'][0]), np.float32(1)))
    expect(fails_at(run(mutated(sample, work, 'a3x-ulp', ulp)), hop_a3x.CHECK_TRIANGLES), 'A3x: a UV one unit in the last place off fails the triangle check')

    def size(envelope):
        row = next(r for r in envelope['document']['nativeStates'] if r['kind'] == common.UV_RULE_KIND)
        payload = json.loads(row['payloadJson'])
        payload['textureSizes'][0]['width'] = 64
        row['payloadJson'] = json.dumps(payload)
    expect(fails_at(run(mutated(sample, work, 'a3x-size', size)), hop_a3x.CHECK_SIZES), 'A3x: a declared texel size other than the image width fails the size check')
    expect(fails_at(run(mutated(sample, work, 'a3x-v1-z', unnegate_z)), hop_a3x.CHECK_TRIANGLES),
           'A3x: positions written by the v1 rule (x, -y, z) fail the triangle check against the legacy decomposition')
    expect(fails_at(run(mutated(sample, work, 'a3x-acb', reverse_triangles)), hop_a3x.CHECK_TRIANGLES),
           'A3x: triangles written in the retired (A, C, B) order fail the triangle check against the legacy fan (0, i, i+1)')


def check_a4x(work):
    sample, oracle = exercises.static_set(os.path.join(work, 'a4x'))
    run = lambda s: hop_a4x.run(s, common.SampleOracle(s), None).to_dict()  # noqa: E731
    entry = run(sample)
    expect(pristine(entry), 'A4x passes the pristine static set (image, palette, solid, payloads) with its control detected: %s' % [
        (c['name'], (c['firstMismatch'] or {}).get('detail')) for c in entry['checks'] if c['status'] == 'fail'])

    def palette(envelope):
        envelope['document']['palettes'][0]['entries'][7]['g'] ^= 1
    expect(fails_at(run(mutated(sample, work, 'a4x-pal', palette)), hop_a4x.CHECK_PALETTES), 'A4x: one palette entry changed fails the palette check')

    def original(envelope):
        payload = envelope['document']['images'][0]['source']['original']
        content = base64.b64decode(payload['content'])[:-1]
        payload.update(content=base64.b64encode(content).decode('ascii'), byteLength=len(content), sha256=hashlib.sha256(content).hexdigest())
    expect(fails_at(run(mutated(sample, work, 'a4x-orig', original)), hop_a4x.CHECK_IMAGES),
           'A4x: an Original one byte short (its own digest consistent) fails the image check')

    def solid(envelope):
        material = envelope['document']['materials'][1]
        value = np.float32(material['baseColor'][0])
        material['baseColor'][0] = float(np.nextafter(np.nextafter(value, np.float32(2)), np.float32(2)))
    expect(fails_at(run(mutated(sample, work, 'a4x-solid', solid)), hop_a4x.CHECK_MATERIALS), 'A4x: a solid base color two units in the last place off fails the material check')

    def resolution(envelope):
        row = next(r for r in envelope['document']['nativeStates'] if r['kind'] == common.MATERIAL_KIND)
        row['payloadJson'] = json.dumps({'resolution': 'Missing'})
    expect(fails_at(run(mutated(sample, work, 'a4x-row', resolution)), hop_a4x.CHECK_MATERIALS), 'A4x: a material row resolving Missing fails the material check')
    import texture_probe
    import zlib
    with open(sample['glb'], 'rb') as handle:
        glb_bytes = handle.read()
    import glb_reader
    glb = glb_reader.Glb(glb_bytes)
    png, _ = glb.image_bytes(0)
    decoded = texture_probe.png_indexed_decode(png)

    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xFFFFFFFF)
    with_trns = png[:-12] + chunk(b'tRNS', b'\x00') + png[-12:]
    package = os.path.join(work, 'a4x-trns.zip')
    envelope = common.load_json(sample['dump'])
    geometry = synthetic.document_geometry(envelope)
    materials = [{'name': m['name'], 'image': (m.get('texture') or {}).get('imageIndex')} for m in envelope['document']['materials']]
    synthetic.write_package(package, envelope['document']['meshes'][0]['name'], geometry, materials, [with_trns])
    expect(fails_at(run(dict(sample, package=package)), hop_a4x.CHECK_PAYLOADS) and decoded['trns'] is False,
           'A4x: a packed PNG carrying tRNS fails the payload check')


def g2_rows(sample):
    return json.loads(open(sample['fidelity'], encoding='utf-8').read())['writers'][0]['fidelity']['rows']


def check_g2(work):
    sample, oracle = exercises.static_set(os.path.join(work, 'g2'))
    scope = hop_g2.load_scope()
    expect(sorted(r['reasonCode'] for r in scope['allowed']) == sorted([
        'geometry.source-polygon-topology-omitted', 'geometry.source-point-domain-omitted', 'geometry.source-attribute-storage-omitted',
        'source.opaque-payloads-omitted', 'source.palette-provenance-omitted']), 'G2: the scope file enumerates exactly the five reasons of plan row 11')
    evidence = {h: 'passed' for h in ('A6', 'A7', 'A2', 'A3x', 'A4x')}
    entry = hop_g2.run(sample, oracle, evidence).to_dict()
    expect(pristine(entry), 'G2 passes the pristine static set (every Dropped row allowed) with its controls detected')
    xdump = common.XDump(sample['dump'])
    rows = g2_rows(sample)
    verdicts = hop_g2.judge(rows, xdump, scope, evidence)
    expect(len(verdicts) == len([r for r in rows if r['outcome'] == 'Dropped']) and all(v['allowed'] for v in verdicts),
           'G2: every Dropped row of the pristine set is listed and allowed (%d rows)' % len(verdicts))

    def refused(rows, dump=xdump, ev=evidence):
        return [v for v in hop_g2.judge(rows, dump, scope, ev) if not v['allowed']]
    row = lambda kind, feature, code, index=0, primitive=0: {'target': {'kind': kind, 'index': index, 'primitiveIndex': primitive},  # noqa: E731
                                                            'featureId': feature, 'outcome': 'Dropped', 'reasonCode': code}
    expect(refused([row('Primitive', 'geometry/source-purpose', 'geometry.source-purpose-omitted')]), 'G2: a reason outside the enumeration is refused')
    nif = copy.copy(xdump)
    nif.source_format = 'bmt.nif'
    expect(refused([row('Primitive', 'geometry/source-faces', 'geometry.source-polygon-topology-omitted')], dump=nif),
           'G2: the Faces-Dropped row on a bmt.nif item is refused')
    expect(refused([row('Document', 'geometry/source-faces', 'geometry.source-polygon-topology-omitted', None, None)]),
           'G2: an allowed reason on the wrong target kind is refused')
    expect(refused([row('Primitive', 'geometry/source-faces', 'geometry.source-polygon-topology-omitted', 0, 9)]),
           'G2: an allowed reason on a primitive the dump does not have is refused')
    expect(refused([row('Primitive', 'geometry/source-attributes/5', 'geometry.source-attribute-storage-omitted')]),
           'G2: an attribute ordinal the primitive does not carry is refused')
    renamed = common.XDump(mutated(sample, work, 'g2-attr', lambda e: first_primitive(e)['attributes'][0].update(name='xngine.other'))['dump'])
    expect(refused([row('Primitive', 'geometry/source-attributes/0', 'geometry.source-attribute-storage-omitted')], dump=renamed),
           'G2: an attribute the table does not name (xngine.other) is refused')
    no_faces = common.XDump(mutated(sample, work, 'g2-faces', lambda e: first_primitive(e).update(faces=None))['dump'])
    expect(refused([row('Primitive', 'geometry/source-faces', 'geometry.source-polygon-topology-omitted')], dump=no_faces),
           'G2: a Faces-Dropped row on a primitive without Faces is refused')
    expect(refused([row('Palette', 'source/palette', 'source.palette-provenance-omitted', 9, None)]), 'G2: a palette index out of range is refused')
    expect(refused([row('Palette', 'source/palette', 'source.palette-provenance-omitted', 0, None)], ev=dict(evidence, A4x='failed')),
           'G2: the palette row is refused when its evidence (A4x) failed')
    expect(refused([row('Primitive', 'geometry/source-points', 'geometry.source-point-domain-omitted')], ev=dict(evidence, A6='invalid')),
           'G2: the point-domain row is refused when its evidence (A6) is invalid')
    no_native = common.XDump(mutated(sample, work, 'g2-native', lambda e: e['document'].update(nativeStates=[]))['dump'])
    expect(refused([row('Document', 'source/opaque-metadata', 'source.opaque-payloads-omitted', None, None)], dump=no_native),
           'G2: the opaque-payload row on a document without native rows is refused')
    expected, _ = hop_g2.expected_domain(dict(sample, containerKind='arch3d-bsa', source='C:/x/ARCH3D.BSA', index=8903, entry='5090'), oracle)
    expect(expected == 'xngine.points:NumberedXnGineBsa:ARCH3D.BSA#8903:5090@64', 'G2: an ARCH3D entry expects its point domain from the container, index, id and point-list offset: %s' % expected)
    findings, pairs, control = hop_g2.cross_sample({'a': ('aa', 'x#1'), 'b': ('aa', 'x#2'), 'c': ('bb', 'y')})
    expect(not findings and pairs == 1 and control['detected'] is True, 'G2: distinct ids on a byte-equal pair pass and the content-derived control is detected')
    findings, pairs, control = hop_g2.cross_sample({'a': ('aa', 'x'), 'b': ('aa', 'x')})
    expect(findings and control['detected'] is False, 'G2: a byte-equal pair sharing one id is a finding')
    info = common.load_json(sample['info'])
    expect(not hop_g2.vertex_findings(info, oracle) and hop_g2.vertex_findings(dict(info, vertices=info['vertices'] * 2), oracle),
           'G2: the vertex check passes the point count and fails the per-primitive sum')


BASIS_ORIENTATION = (hop_basis.CHECK_DUMP, hop_basis.CHECK_GLB, hop_basis.CHECK_PACKAGE)
BASIS_CHIRALITY = (hop_basis.CHECK_DUMP_CHIRALITY, hop_basis.CHECK_GLB_CHIRALITY, hop_basis.CHECK_PACKAGE_CHIRALITY)
# The record's native points, written by hand (the four base corners at native Y 0 and the apex at Y -2048, up in the
# game, pushed toward +X and +Z), in record order.
BASIS_NATIVE_POINTS = [(-1024, 0, -1024), (1024, 0, -1024), (1024, 0, 1024), (-1024, 0, 1024), (512, -2048, 256)]
# The same points under the half turn about X, worked by hand from (x, y, z) -> (x, -y, -z); a zero Y negated as a
# float is -0.0.
BASIS_EXPECTED_DUMP = {0: (-1024.0, -0.0, 1024.0), 1: (1024.0, -0.0, 1024.0), 2: (1024.0, -0.0, -1024.0),
                       3: (-1024.0, -0.0, -1024.0), 4: (512.0, 2048.0, -256.0)}
# The same apex in GLB world space under the writer's 1/10240 node scale: (512, 2048, -256) / 10240.
BASIS_EXPECTED_GLB_APEX = (0.05, 0.2, -0.025)


def check_data(entry, name):
    return next((c.get('data') or {}) for c in entry['checks'] if c['name'] == name)


def mirrored_geometry(geometry):
    """Today's mirrored reader relative to the proper output, as writer inputs: z negated on every position and
    normal, every triangle's index order reversed."""
    out = []
    for primitive in geometry:
        indices = list(primitive['indices'])
        for t in range(0, len(indices) - 2, 3):
            indices[t + 1], indices[t + 2] = indices[t + 2], indices[t + 1]
        out.append(dict(primitive, positions=[[x, y, -z] for x, y, z in primitive['positions']],
                        normals=[[x, y, -z] for x, y, z in primitive['normals']], indices=indices))
    return out


def world_geometry(glb_bytes):
    """Every GLB primitive's world positions and its index list, through the hop's own scene walk."""
    import glb_reader
    return hop_basis.glb_world_meshes(glb_reader.Glb(glb_bytes))


def check_basis(work):
    import xngine_probe_json
    symmetric_points = list(synthetic.BASIS_POINTS)
    symmetric_points[synthetic.BASIS_APEX] = (512, -2048, 0)
    probe = xngine_probe_json.extract(synthetic.basis_record(), 8)
    expect(sorted(tuple(p) for p in probe['points']) == sorted(BASIS_NATIVE_POINTS),
           'basis: the independent probe reads the record\'s five native points as written by hand, the apex at '
           '(512, -2048, 256), off both symmetry planes of the base: %r' % (probe['points'],))
    separation = hop_basis.signature_separation(synthetic.BASIS_POINTS)
    expect(separation > hop_basis.SIGNATURE_SEPARATION and hop_basis.signature_separation(symmetric_points) == 0.0,
           'basis: the record is chiral (its five distance signatures differ by %.4f at least) and the retired z-symmetric '
           'pyramid is not (two corners share a signature)' % separation)
    sample, _ = exercises.basis_set(os.path.join(work, 'basis'))
    entry = hop_basis.run(sample, os.path.join(work, 'basis-hop')).to_dict()
    expect(pristine(entry) and [c['detected'] for c in entry['controls']] == [True, True],
           'basis passes the pristine set (dump, GLB with a 1/10240 node scale, package) with both controls detected: %s' % [
               (c['name'], (c['firstMismatch'] or {}).get('detail')) for c in entry['checks'] if c['status'] != 'pass'])
    triples = [check_data(entry, name).get('triple') for name in BASIS_CHIRALITY]
    expect(all(t is not None and abs(t + 1.0) < 1e-9 for t in triples),
           'basis: the measured reader-plus-writer map is proper on the dump, the GLB and the package '
           '(det[G e_x, G(-e_y), G e_z] = -1): %r' % triples)
    xdump = common.XDump(sample['dump'])
    written = {}
    for primitive in xdump.primitives():
        for point, row in zip(primitive.point_indices['values'], primitive.positions):
            written.setdefault(int(point), set()).add(tuple(int(b) for b in common.bits(row)))
    wanted = {point: {tuple(int(b) for b in common.bits(value))} for point, value in BASIS_EXPECTED_DUMP.items()}
    expect(written == wanted, 'basis: the dump writes every record point as its hand-computed half turn, bit for bit '
                              '(apex (512, 2048, -256), base y -0.0): %r' % sorted(written.items()))
    with open(sample['glb'], 'rb') as handle:
        glb_bytes = handle.read()
    world = np.concatenate([m[0] for m in world_geometry(glb_bytes)])
    top = world[np.argmax(world[:, 1])]
    expect(np.allclose(top, BASIS_EXPECTED_GLB_APEX, rtol=1e-6, atol=0),
           'basis: the GLB world apex is (512, 2048, -256) / 10240 = (0.05, 0.2, -0.025), +X, highest, -Z: %r' % top.tolist())

    def mirror_dump(envelope):
        unnegate_z(envelope)
        for vertex in each_vertex(envelope):
            vertex['normal'][2] = -vertex['normal'][2]
        reverse_triangles(envelope)
    entry = hop_basis.run(mutated(sample, work, 'basis-v1', mirror_dump)).to_dict()
    triple = check_data(entry, hop_basis.CHECK_DUMP_CHIRALITY).get('triple')
    expect(fails_at(entry, hop_basis.CHECK_DUMP_CHIRALITY) and passes_at(entry, hop_basis.CHECK_DUMP)
           and triple is not None and abs(triple - 1.0) < 1e-9,
           "basis: today's mirrored reader in the dump (z negated, every triangle reversed) fails the dump's chirality "
           "check with the measured triple +1, the mirror, while its orientation check, blind to a mirror, passes: %r" % triple)
    envelope = common.load_json(sample['dump'])
    name = envelope['document']['meshes'][0]['name']
    geometry = synthetic.document_geometry(envelope)
    # Today's mirrored reader through the writer, built from the mirrored writer inputs (independent of the hop's own
    # control mutation, which must then reproduce it exactly).
    path = os.path.join(work, 'basis-v1.glb')
    v1_glb = synthetic.write_glb(path, name, mirrored_geometry(geometry), [{'name': None, 'image': None}], [], scale=1.0 / 10240)
    entry = hop_basis.run(dict(sample, glb=path)).to_dict()
    expect(fails_at(entry, hop_basis.CHECK_GLB_CHIRALITY) and passes_at(entry, hop_basis.CHECK_GLB),
           "basis: today's mirrored reader in the GLB fails the GLB's chirality check while its orientation check passes")
    mine = world_geometry(hop_basis.mirror_glb(glb_bytes))
    theirs = world_geometry(v1_glb)
    expect(len(mine) == len(theirs) and all(np.array_equal(a[0], b[0]) and a[1] == b[1] for a, b in zip(mine, theirs)),
           "basis: the mirror control's GLB copy equals today's mirrored reader written through the writer, position for "
           "position and index for index (the control mutation IS the retired rule)")
    path = os.path.join(work, 'basis-v1.zip')
    synthetic.write_package(path, name, mirrored_geometry(geometry), [{'name': None}], [])
    entry = hop_basis.run(dict(sample, package=path)).to_dict()
    expect(fails_at(entry, hop_basis.CHECK_PACKAGE_CHIRALITY) and passes_at(entry, hop_basis.CHECK_PACKAGE),
           "basis: today's mirrored reader in the package fails the package's chirality check while its orientation check passes")
    inverted = os.path.join(work, 'basis-inverted.glb')
    synthetic.write_glb(inverted, name, geometry, [{'name': None, 'image': None}], [], scale=-1.0)
    entry = hop_basis.run(dict(sample, glb=inverted)).to_dict()
    expect(fails_at(entry, hop_basis.CHECK_GLB) and fails_at(entry, hop_basis.CHECK_GLB_CHIRALITY),
           'basis: a GLB inverted through its node (scale -1, a point reflection) fails the GLB orientation and chirality checks')
    left = os.path.join(work, 'basis-left.zip')
    synthetic.write_package(left, name, geometry, [{'name': None}], [], basis=dict(synthetic.BASIS, handedness='LeftHanded'))
    entry = hop_basis.run(dict(sample, package=left)).to_dict()
    expect(fails_at(entry, hop_basis.CHECK_PACKAGE), 'basis: a package declaring a left-handed basis fails the package check')
    symmetric, _ = exercises.basis_set(os.path.join(work, 'basis-symmetric'), payload=synthetic.basis_record(symmetric_points))
    entry = hop_basis.run(symmetric).to_dict()
    findings = check_data(entry, hop_basis.CHECK_GLB_CHIRALITY).get('findings') or []
    expect(all(passes_at(entry, n) for n in BASIS_ORIENTATION) and all(fails_at(entry, n) for n in BASIS_CHIRALITY)
           and any('distance signature' in f for f in findings),
           'basis: the retired z-symmetric pyramid (apex (512, -2048, 0)) passes every orientation check and fails every '
           'chirality check, since it cannot be registered (no chirality to show)')


def check_decline(work):
    def info(document):
        path = os.path.join(work, 'decline-%d.json' % abs(hash(json.dumps(document))))
        with open(path, 'w', encoding='utf-8') as handle:
            json.dump(document, handle)
        return path
    fx = {'id': 'fx', 'tag': 'v5.0', 'declined': 'Redguard 3dfx mesh (10-byte plane header, point indices) not decoded: later cut'}
    ok = hop_decline.run(dict(fx, info=info({'status': 'Unsupported', 'reason': 'bmt.xngine.3d: ' + fx['declined']}))).to_dict()
    expect(pristine(ok), 'decline: the 3dfx row Unsupported with the plan reason passes, its control detected')
    wrong = hop_decline.run(dict(fx, info=info({'status': 'Unsupported', 'reason': 'something else'}))).to_dict()
    expect(fails_at(wrong, hop_decline.CHECK_DECLINED), 'decline: Unsupported with another reason fails')
    mz = hop_decline.run({'id': 'mz', 'tag': 'MZ', 'info': info({'status': 'NotAModel', 'reason': None})}).to_dict()
    expect(pristine(mz), 'decline: the MZ stray NotAModel passes')
    read = hop_decline.run({'id': 'mz', 'tag': 'MZ', 'info': info({'status': 'Completed', 'reason': None})}).to_dict()
    expect(fails_at(read, hop_decline.CHECK_DECLINED), 'decline: a stray the exe read (Completed) fails')


def check_legacy_uv():
    expect([legacy_uv.unpack_uv(v) for v in (0, 14335, 14336, -14336, -7168, 20000)] == [0, 14335, -2048, 2048, 1024, 3616],
           'legacy UV: the packed-UV unfold on hand values (14336 -> -2048, -7168 -> 1024, 20000 -> 3616)')
    points = [(0, 0, 0), (1024, 0, 0), (1024, 0, 1024), (0, 0, 1024)]
    fitted = legacy_uv.fit_uvs(points, [(0, 0), (1024, 0), (0, 1024), (999, 999)])
    expect(fitted == [(0, 0), (1024, 0), (1024, 1024), (0, 1024)], 'legacy UV: the plane fit maps the fourth corner of a square exactly: %r' % (fitted,))
    expect(legacy_uv.fit_uvs([(0, 0, 0), (0, 0, 0), (1, 0, 0), (2, 0, 0)], [(0, 0)] * 4) is None, 'legacy UV: a zero first edge is a degenerate fit')
    plane = legacy_uv.legacy_plane([(0, 0, 0), (1, 0, 0), (2, 0, 0), (2, 0, 2), (0, 0, 2)], [(0, 0)] * 5, False)
    expect(plane is not None and plane['polygon'] == [2, 3, 4, 0] and plane['triangles'] == [(0, 1, 2), (0, 2, 3)],
           'legacy UV: a pentagon drops its collinear corner c1 and fans (0, i, i+1) from c2: %r' % (
               plane and (plane['polygon'], plane['triangles']),))


def write_numbered_bsa(path, records):
    data = struct.pack('<HH', len(records), 0x0200) + b''.join(payload for _, payload in records)
    data += b''.join(struct.pack('<Ii', ident, len(payload)) for ident, payload in records)
    with open(path, 'wb') as handle:
        handle.write(data)


def write_named_bsa(path, records):
    data = struct.pack('<HH', len(records), 0x0100) + b''.join(payload for _, payload in records)
    data += b''.join(name.encode('ascii').ljust(12, b'\0') + struct.pack('<Hi', 0, len(payload)) for name, payload in records)
    with open(path, 'wb') as handle:
        handle.write(data)


def write_rob(path, segments):
    body = b''
    for name, segment_type, payload in segments:
        header = struct.pack('<I', 80 + len(payload)) + name.encode('ascii').ljust(8, b'\0') + struct.pack('<I', segment_type)
        header = header.ljust(76, b'\0') + struct.pack('<I', len(payload))
        body += header + payload
    data = b'OARC' + struct.pack('>I', 4) + struct.pack('<I', len(segments)) + b'OARD' + struct.pack('>I', len(body)) + body + b'END '
    with open(path, 'wb') as handle:
        handle.write(data)


def check_resolver(work):
    root = os.path.join(work, 'resolver', 'Sample')
    os.makedirs(os.path.join(root, 'Builds'), exist_ok=True)
    a, b = b'A' * 40, b'B' * 24
    write_numbered_bsa(os.path.join(root, 'Builds', 'ARCH3D.BSA'), [(5090, a), (7, b), (5090, a), (5090, b)])
    write_named_bsa(os.path.join(root, 'Builds', 'NAMED.BSA'), [('ONE.3D', a), ('TWO.3D', b), ('ONE.3D', b)])
    write_rob(os.path.join(root, 'Builds', 'MAP.ROB'), [('GR_COMP', 0, a), ('EMPTY', 512, b'')])
    sha = lambda data: hashlib.sha256(data).hexdigest()  # noqa: E731
    row = lambda source, entry, index, container, payload, **extra: dict(  # noqa: E731
        {'name': entry, 'game': 'Daggerfall', 'source': 'Sample/Builds/' + source, 'entry': entry, 'index': index, 'container': container,
         'size': len(payload), 'sha256': sha(payload), 'alsoIn': []}, **extra)
    resolution, _ = resolve.resolve_row(row('ARCH3D.BSA', '5090', 2, 'arch3d-bsa', a), root, [])
    expect(resolution['status'] == 'resolved' and resolution['exeEntry'] == '5090~1', 'resolver: the second record of id 5090 lists as 5090~1 (D6): %r' % resolution.get('exeEntry'))
    resolution, _ = resolve.resolve_row(row('ARCH3D.BSA', '5090', 3, 'arch3d-bsa', b), root, [])
    expect(resolution.get('exeEntry') == '5090~2', 'resolver: the third record of id 5090 lists as 5090~2')
    resolution, _ = resolve.resolve_row(row('ARCH3D.BSA', '5090', 1, 'arch3d-bsa', b), root, [])
    expect(resolution['status'] == 'unresolved' and 'names' in resolution['tried'][0], 'resolver: an index naming another id is rejected')
    resolution, _ = resolve.resolve_row(row('ARCH3D.BSA', '5090', 0, 'arch3d-bsa', b), root, [])
    expect(resolution['status'] == 'unresolved' and 'payload SHA-256 mismatch' in resolution['tried'][0], 'resolver: other bytes at the right index are rejected by the payload digest')
    resolution, _ = resolve.resolve_row(row('NAMED.BSA', 'ONE.3D', 0, 'xngine-bsa', a), root, [])
    expect(resolution['status'] == 'resolved' and resolution['exeEntryShadowed'] is True, 'resolver: a named entry whose name repeats in its archive is flagged shadowed')
    resolution, _ = resolve.resolve_row(row('MAP.ROB', 'GR_COMP', 0, 'rob', a, segmentType=0), root, [])
    expect(resolution['status'] == 'resolved' and resolution['exeEntry'] == 'GR_COMP.3D' and resolution['robStem'] == 'MAP',
           'resolver: a ROB segment lists as NAME.3D with its map stem')
    resolution, _ = resolve.resolve_row(row('MAP.ROB', 'GR_COMP', 0, 'rob', a, segmentType=256), root, [])
    expect(resolution['status'] == 'unresolved' and 'type' in resolution['tried'][0], 'resolver: a ROB segment of another type is rejected')
    resolution, _ = resolve.resolve_row(row('MISSING.BSA', 'X', 0, 'arch3d-bsa', a), root, [])
    expect(resolution['status'] == 'unresolved' and resolution['tried'][0].startswith('absent: '), 'resolver: an absent container is reported absent')


REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))


def check_retail(work):
    """Pristine passes on retail payloads written in the readers' layout (skipped without the Sample corpus)."""
    manifest = os.path.join(REPO, 'tests', 'BethesdaMultitool.Tests', 'Core', 'Modeling', 'Samples', 'cut1c-cover-manifest.json')
    sample_root = os.environ.get('BETHESDA_TEST_DATA_ROOT') or os.path.join(REPO, 'Sample')
    if not os.path.isfile(manifest) or not os.path.isdir(sample_root):
        print('skip: no cover manifest or Sample corpus on this machine (%s, %s)' % (manifest, sample_root))
        return
    rows = {r['name']: r for r in common.load_json(manifest)['files']}
    for name in ('Daggerfall 44005', 'DOGA001.3DC', 'NECRISLE.ROB NCGATE01'):
        resolution, payload = resolve.resolve_row(rows[name], sample_root, resolve.steam_library_roots())
        if payload is None:
            print('skip: %s did not resolve on this machine' % name)
            continue
        sample = {'id': name, 'name': name, 'game': rows[name]['game'], 'entry': rows[name]['entry'], 'index': rows[name].get('index'),
                  'containerKind': resolution['containerKind'], 'source': resolution['container'], 'planeHeader': resolution['planeHeader'],
                  'legacyObjectId': resolution['legacyObjectId'], 'robStem': resolution['robStem'], 'dataRoots': resolution['dataRoots'],
                  'storedSha256': rows[name].get('storedSha256'), 'segmentType': rows[name].get('segmentType')}
        oracle = common.SampleOracle(dict(sample, sha256=rows[name]['sha256']), payload=payload)
        built = synthetic.write_set(os.path.join(work, 'retail', name.replace(' ', '_').replace('.', '_')), payload, sample, oracle.texture_rows())
        oracle = common.SampleOracle(built)
        modules = (hop_a7, hop_a2, hop_a3x) if oracle.is_stack else (hop_a6, hop_a2, hop_a3x, hop_a4x)
        entries = [m.run(built, oracle, os.path.join(work, 'retail-hop')).to_dict() for m in modules]
        expect(all(pristine(e) for e in entries), 'retail %s: %s pass on the payload in the readers\' layout' % (
            name, ', '.join('%s %s' % (e['hop'], 'ok' if pristine(e) else 'FAIL') for e in entries)))


def main(argv):
    import argparse
    global REPO
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--json', help='write every expectation to this file')
    parser.add_argument('--repo', help='the repository root whose cover manifest and Sample tree the retail step reads')
    args = parser.parse_args(argv[1:])
    REPO = args.repo or REPO
    work = tempfile.mkdtemp(prefix='gate1c-selfcheck-hops-')
    for step in (check_a6, check_a7, check_a2, check_a3x, check_a4x, check_g2, check_basis, check_decline, check_resolver, check_retail):
        try:
            step(work)
        except Exception as failure:  # noqa: BLE001 - a crash is a failed expectation, recorded with its step
            import traceback
            expect(False, '%s raised %s: %s' % (step.__name__, type(failure).__name__, failure))
            traceback.print_exc()
    check_legacy_uv()
    print('%d expectations, %d failed (work %s)' % (len(RESULTS), len(FAILURES), work))
    if args.json:
        with open(args.json, 'w', encoding='utf-8') as handle:
            json.dump({'expectations': RESULTS, 'failed': FAILURES, 'work': work}, handle, indent=1)
    return 1 if FAILURES else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))

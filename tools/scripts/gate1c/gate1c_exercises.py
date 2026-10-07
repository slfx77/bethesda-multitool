# SPDX-License-Identifier: 0BSD
"""Synthetic exercises of the gate-1c controls, for a control no corpus sample reaches (the driver's gate policy, gate
1a's: a control the corpus never reached stands in as exercised only when its synthetic exercise reports detected AND
every pristine check on the untouched synthetic set passed).

The sets are built by ``gate1c_synthetic`` from hand-made records: a textured static ``.3D`` (a quad that keeps c0, a
triangle keyed to a solid swatch (a second primitive), a pentagon with a collinear corner, a zero-normal zero-area
triangle whose key empties) with its own ``TEXTURE.003`` (one single-frame record) and ``ART_PAL.COL`` companions,
its dump, fidelity and info JSON, and a GLB and package carrying the record's indexed PNG; a narrow three-frame
``.3DC``; the chiral basis pyramid. Each exercise runs the SAME hop function and the SAME control function the corpus run
calls (``hop_a6.run``, ``hop_x.glb_index_control``, ``hop_g2.run`` and so on); nothing is reimplemented here. Gate
1a's own hop-B and hop-C controls are delegated to gate 1a's ``synthetic_control_exercise``.
"""

import hashlib
import os
import struct
import tempfile

import gate1c_common as common
import gate1c_synthetic as synthetic

TEXTURE_WIDTH = 8
TEXTURE_HEIGHT = 4
TEXTURED_KEY = 3 << 7
EMPTIED_KEY = (3 << 7) | 1
SOLID_KEY = (1 << 7) | 5


def write_companions(directory):
    """TEXTURE.003 (one single-frame record, rows on the 256-byte stride) and ART_PAL.COL (776 bytes, 8-bit RGB)."""
    os.makedirs(directory, exist_ok=True)
    name = b'synthetic set'.ljust(24, b'\0')
    position = 26 + 20
    data_offset = 28
    # Descriptor: offX, offY, width, height (i16 x4), compression u16 at +8, declared size u32 at +10, data offset u32 at
    # +14, u16 at +18, frame count u16 at +20, then six unused bytes (28 in all).
    descriptor = struct.pack('<hhhhHIIHH6s', 0, 0, TEXTURE_WIDTH, TEXTURE_HEIGHT, 0, 0, data_offset, 0, 1, bytes(6))
    rows = bytearray((TEXTURE_HEIGHT - 1) * 256 + TEXTURE_WIDTH)
    for y in range(TEXTURE_HEIGHT):
        for x in range(TEXTURE_WIDTH):
            rows[y * 256 + x] = (y * TEXTURE_WIDTH + x) * 7 % 256
    texture = struct.pack('<h', 1) + name + struct.pack('<hi', 0, position) + b'\0' * 14 + descriptor + bytes(rows)
    with open(os.path.join(directory, 'TEXTURE.003'), 'wb') as handle:
        handle.write(texture)
    palette = bytes((i * 3 + c) * 5 % 256 for i in range(256) for c in range(3))
    with open(os.path.join(directory, 'ART_PAL.COL'), 'wb') as handle:
        handle.write(struct.pack('<IHH', 776, 0xB123, 0) + palette)


def static_exercise_record():
    points = [(0, 0, 0), (1024, 0, 0), (1024, 0, 1024), (0, 0, 1024), (512, -1024, 512), (2048, 0, 0), (3072, 0, 0),
              (2048, 0, 1024)]
    planes = [
        {'corners': [(0, 0, 0), (1, 256, 0), (2, 0, 256), (3, 128, 384)], 'key': TEXTURED_KEY},
        {'corners': [(0, 16, 16), (4, 64, 0), (1, 0, 64)], 'key': SOLID_KEY},
        {'corners': [(1, 0, 0), (5, 32, 0), (6, 32, 0)], 'key': EMPTIED_KEY},
        {'corners': [(0, 0, 0), (1, 128, 0), (5, 128, 0), (7, 0, 128), (3, 0, 0)], 'key': TEXTURED_KEY},
    ]
    normals = [(0, 256, 0), (0, -181, 181), (0, 0, 0), (0, 256, 0)]
    return synthetic.static_record(points, normals, planes)


def stack_exercise_record():
    keyframe = [(0, 0, 0), (1024, 0, 0), (1024, -512, 1024), (0, 0, 1024), (512, -1024, 512)]
    poses = [[(x + 10 * f, y - 5 * f, z + 3 * f) for (x, y, z) in keyframe] for f in (1, 2)]
    planes = [{'corners': [(0, 0, 0), (1, 64, 0), (4, 0, 64)], 'key': TEXTURED_KEY},
              {'corners': [(0, 0, 0), (1, 32, 0), (2, 0, 32), (3, 16, 16)], 'key': TEXTURED_KEY}]
    return synthetic.stack_record(keyframe, poses, planes, wide=False)


def indexed_png(oracle_rows):
    """The PNG the reader would write for image 0: the record's frame-0 indices under the palette's expansion."""
    import hop_a4x
    import hop_x
    image = oracle_rows['images'][0]
    palette = oracle_rows['palettes'][image['palette']]
    return hop_a4x.encode_indexed_png(image['width'], image['height'], image['frame0'], palette['plte'])


def static_set(work_dir, textured=True):
    """The textured static set (see the module docstring): returns (sample, oracle)."""
    directory = os.path.join(work_dir or tempfile.mkdtemp(prefix='gate1c-synthetic-'), 'static')
    write_companions(directory)
    payload = static_exercise_record()
    record_path = os.path.join(directory, 'SYNTH.3D')
    with open(record_path, 'wb') as handle:
        handle.write(payload)
    sample = {'id': 'synthetic static', 'name': 'synthetic static', 'game': 'Daggerfall', 'entry': 'SYNTH.3D', 'index': None,
              'containerKind': 'loose', 'source': record_path, 'planeHeader': 8, 'legacyObjectId': 0, 'robStem': None,
              'dataRoots': [directory], 'tag': 'v2.7', 'role': 'synthetic'}
    oracle = common.SampleOracle(dict(sample, sha256=hashlib.sha256(payload).hexdigest()), payload=payload)
    rows = oracle.texture_rows() if textured else None
    built = synthetic.write_set(directory, payload, sample, rows)
    if textured:
        import hop_x
        image = dict(rows['images'][0], frame0=hop_x.frame0_indices(oracle, rows['images'][0]))
        png = indexed_png({'images': [image], 'palettes': rows['palettes']})
        envelope = common.load_json(built['dump'])
        geometry = synthetic.document_geometry(envelope)
        materials = [{'name': m['name'], 'image': (m.get('texture') or {}).get('imageIndex')} for m in envelope['document']['materials']]
        built['glb'] = os.path.join(directory, 'model.glb')
        synthetic.write_glb(built['glb'], envelope['document']['meshes'][0]['name'], geometry, materials, [png])
        built['package'] = os.path.join(directory, 'package.zip')
        synthetic.write_package(built['package'], envelope['document']['meshes'][0]['name'], geometry, materials, [png])
    return built, common.SampleOracle(built)


def stack_set(work_dir):
    directory = os.path.join(work_dir or tempfile.mkdtemp(prefix='gate1c-synthetic-'), 'stack')
    payload = stack_exercise_record()
    record_path = os.path.join(directory, 'SYNTH.3DC')
    os.makedirs(directory, exist_ok=True)
    with open(record_path, 'wb') as handle:
        handle.write(payload)
    sample = {'id': 'synthetic stack', 'name': 'synthetic stack', 'game': 'Redguard', 'entry': 'SYNTH.3DC', 'index': None,
              'containerKind': 'loose', 'source': record_path, 'planeHeader': 8, 'legacyObjectId': 0, 'robStem': None,
              'dataRoots': [directory], 'tag': 'v2.7', 'role': 'synthetic'}
    oracle = common.SampleOracle(dict(sample, sha256=hashlib.sha256(payload).hexdigest()), payload=payload)
    built = synthetic.write_set(directory, payload, sample, oracle.texture_rows())
    return built, common.SampleOracle(built)


def basis_set(work_dir, payload=None):
    """The basis set (the chiral Y-down record, or ``payload`` for a self-check's variant): its dump, a GLB whose node
    carries Daggerfall's 1/10240 unit scale, and a package; returns (sample, oracle)."""
    directory = os.path.join(work_dir or tempfile.mkdtemp(prefix='gate1c-synthetic-'), 'basis')
    payload = synthetic.basis_record() if payload is None else payload
    record_path = os.path.join(directory, 'BASISY.3D')
    os.makedirs(directory, exist_ok=True)
    with open(record_path, 'wb') as handle:
        handle.write(payload)
    sample = {'id': 'synthetic basis', 'name': 'synthetic basis', 'game': 'Daggerfall', 'entry': 'BASISY.3D', 'index': None,
              'containerKind': 'loose', 'source': record_path, 'planeHeader': 8, 'legacyObjectId': 0, 'robStem': None,
              'dataRoots': [directory], 'tag': 'v2.7', 'role': 'basis'}
    built = synthetic.write_set(directory, payload, sample, None)
    envelope = common.load_json(built['dump'])
    geometry = synthetic.document_geometry(envelope)
    materials = [{'name': m['name'], 'image': None} for m in envelope['document']['materials']]
    built['glb'] = os.path.join(directory, 'model.glb')
    synthetic.write_glb(built['glb'], envelope['document']['meshes'][0]['name'], geometry, materials, [], scale=1.0 / 10240)
    built['package'] = os.path.join(directory, 'package.zip')
    synthetic.write_package(built['package'], envelope['document']['meshes'][0]['name'], geometry, materials, [])
    return built, common.SampleOracle(built)


def from_hop(entry, control_name, files):
    """A gate-1a-shaped exercise dict from a hop result dict: the named control's verdict, every pristine check."""
    control = next((c for c in entry['controls'] if c['name'] == control_name), None)
    checks = [{'name': c['name'], 'status': c['status'], 'detail': c.get('detail'), 'firstMismatch': c.get('firstMismatch')}
              for c in entry['checks'] if c['status'] != 'not-applicable']
    pristine = not entry.get('error') and all(c['status'] == 'pass' for c in checks)
    verdict = None if control is None else control.get('detected')
    return {'control': control_name, 'detected': verdict is True and pristine, 'verdict': verdict, 'pristinePassed': pristine,
            'detail': '%s (synthetic set; pristine checks %s%s)' % ((control or {}).get('detail'), 'passed' if pristine else 'FAILED',
                                                                   '' if not entry.get('error') else '; error ' + entry['error']),
            'expectedMismatchWhere': ((control or {}).get('firstMismatch') or {}).get('where'),
            'artifactSha256': {k: common.sha256_hex(open(v, 'rb').read()) for k, v in files.items() if v and os.path.isfile(v)},
            'pristineChecks': checks, 'files': files}


def exercise(hop, control_name, work_dir=None):
    """The synthetic exercise of one control (the driver's dispatch), or None when the control has none."""
    import hop_a2
    import hop_a3x
    import hop_a4x
    import hop_a6
    import hop_a7
    import hop_basis
    import hop_decline
    import hop_g2
    import hop_x
    work_dir = work_dir or tempfile.mkdtemp(prefix='gate1c-synthetic-')
    if hop == 'B' and control_name not in hop_x.B_CONTROLS_ADDED:
        import hop_b
        return hop_b.synthetic_control_exercise(control_name, work_dir=work_dir)
    if hop == 'C' and control_name not in hop_x.C_CONTROLS_ADDED:
        import hop_c
        return hop_c.synthetic_control_exercise(control_name, work_dir=work_dir)
    simple = {('A6', hop_a6.CONTROL_UV_BYTE): (hop_a6, 'static'), ('A2', hop_a2.CONTROL_REMOVED): (hop_a2, 'static'),
              ('A3x', hop_a3x.CONTROL_MOVED): (hop_a3x, 'static'), ('A3x', hop_a3x.CONTROL_APEX): (hop_a3x, 'static'),
              ('A4x', hop_a4x.CONTROL_INDEX): (hop_a4x, 'static'), ('A7', hop_a7.CONTROL_DELTA_BIT): (hop_a7, 'stack')}
    if (hop, control_name) in simple:
        module, kind = simple[(hop, control_name)]
        sample, oracle = static_set(work_dir) if kind == 'static' else stack_set(work_dir)
        entry = module.run(sample, oracle, os.path.join(work_dir, 'hop')).to_dict()
        return from_hop(entry, control_name, {k: sample.get(k) for k in ('dump', 'fidelity', 'glb', 'package', 'payload')})
    if hop == 'B' and control_name == hop_x.CONTROL_GLB_INDEX:
        import hop_b
        from dump_reader import Dump
        from glb_reader import Glb
        from gate1a_common import HopResult
        sample, oracle = static_set(work_dir)
        augmented, _ = hop_x.augmented_dump(sample, oracle, os.path.join(work_dir, 'hop'))
        with open(sample['glb'], 'rb') as handle:
            glb_bytes = handle.read()
        pristine = HopResult('B-synthetic', 'synthetic')
        glb = Glb(glb_bytes)
        dump = Dump(augmented)
        hop_b.check_images(pristine, glb, dump, hop_b.GlbDumpPairing(glb, dump))
        pristine.controls.append(hop_x.glb_index_control(sample, glb_bytes, augmented, os.path.join(work_dir, 'hop')))
        return from_hop(pristine.to_dict(), control_name, {'glb': sample['glb'], 'dump': augmented})
    if hop == 'C' and control_name == hop_x.CONTROL_PACKED_IDAT:
        import package_reader
        from gate1a_common import HopResult
        sample, oracle = static_set(work_dir)
        xdump = common.XDump(sample['dump'])
        package = package_reader.Package(sample['package'])
        findings, compared = hop_x.packed_image_findings(package, xdump, oracle.texture_rows())
        package.close()
        pristine = HopResult('C-synthetic', 'synthetic')
        common.verdict(pristine.check(hop_x.CHECK_C_IMAGES), findings, 'images')
        pristine.controls.append(hop_x.packed_idat_control(sample, xdump, oracle.texture_rows(), findings, compared, os.path.join(work_dir, 'hop')))
        return from_hop(pristine.to_dict(), control_name, {'package': sample['package'], 'dump': sample['dump']})
    if hop == 'E' and control_name == hop_x.CONTROL_PACKED_BYTES:
        import package_reader
        from gate1a_common import HopResult
        sample, oracle = static_set(work_dir)
        xdump = common.XDump(sample['dump'])
        package = package_reader.Package(sample['package'])
        findings, compared = hop_x.writer_image_findings(sample['glb'], package, xdump)
        package.close()
        pristine = HopResult('E-synthetic', 'synthetic')
        common.verdict(pristine.check(hop_x.CHECK_E_IMAGES), findings, 'images')
        pristine.controls.append(hop_x.packed_bytes_control(sample, xdump, findings, compared, os.path.join(work_dir, 'hop')))
        return from_hop(pristine.to_dict(), control_name, {'glb': sample['glb'], 'package': sample['package']})
    if hop == 'basis' and control_name in hop_basis.CONTROL_ORDER:
        sample, _ = basis_set(work_dir)
        entry = hop_basis.run(sample, os.path.join(work_dir, 'hop')).to_dict()
        return from_hop(entry, control_name, {k: sample.get(k) for k in ('dump', 'glb', 'package')})
    if hop == 'G2' and control_name in hop_g2.CONTROL_ORDER:
        sample, oracle = static_set(work_dir)
        evidence = {name: 'passed' for name in ('A6', 'A7', 'A2', 'A3x', 'A4x')}
        entry = hop_g2.run(sample, oracle, evidence).to_dict()
        return from_hop(entry, control_name, {k: sample.get(k) for k in ('dump', 'fidelity', 'info', 'package')})
    if hop == 'G2' and control_name == hop_g2.CONTROL_CROSS:
        return hop_g2.cross_sample_synthetic()
    if hop == 'decline' and control_name == hop_decline.CONTROL_COMPLETED:
        import json
        directory = os.path.join(work_dir, 'decline')
        os.makedirs(directory, exist_ok=True)
        info = os.path.join(directory, 'info.json')
        with open(info, 'w', encoding='utf-8') as handle:
            json.dump({'schema': 'multitool.mesh-info/1', 'status': 'NotAModel', 'reason': 'no reader recognized the input'}, handle)
        sample = {'id': 'synthetic decline', 'tag': 'MZ', 'declined': 'not a mesh', 'info': info}
        entry = hop_decline.run(sample).to_dict()
        return from_hop(entry, control_name, {'info': info})
    return None

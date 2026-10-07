# SPDX-License-Identifier: 0BSD
"""Hop basis: the synthetic Y-DOWN, CHIRAL record (``gate1c_synthetic.basis_record``) through the reader and both
writers.

XnGine stores Y down, and FALL.EXE, GAME.EXE and RG.EXE all display their native frame (+X right, +Y down, +Z into the
screen at zero camera angles) RIGHT-HANDED (RE-26, RE-27, RG-C1, 2026-10-06). The reader normalizes it by the half turn
about X, ``Q = diag(1, -1, -1)``: positions ``(x, -y, -z)``, every face in its stored corner order, so +Y is up, +X is
right, the engines' zero-angle view runs along -Z, and the document is the PROPER image of the model. It declares up
+Y, forward +Z, right-handed and normalized (plan section 6.4). The record is a square pyramid whose apex sits at
native (512, -2048, 256): UP in the game, pushed toward +X and toward +Z (into the screen), off both symmetry planes of
the base, so no reflection maps the pyramid onto itself (its five points have five distinct distance signatures);
every face is stored with its native Newell normal pointing outward, as retail planes are.

Two checks per artifact: the dump (source units), the GLB in WORLD space (every node transform from the scene roots
applied, the writer's unit scale included) and the Blender package's position streams (source units under the same
index streams; the importer's +90 degree turn about X is Blender's, applied on the root):

1. orientation: the dump and the package declare up +Y, forward +Z, right-handed, normalized by the reader; the highest
   vertex is the record's apex (identified by its distance signature) and lies at +X; every triangle is
   counter-clockwise seen from outside (its (b - a) x (c - a) normal points away from the mesh centroid), which is
   glTF's front face. A reflection that also reverses every triangle passes this check: it cannot see chirality.
2. chirality: the apex lies at -Z from the centroid of the base (native +Z goes to -Z under Q), and the map G from the
   record's native points to the artifact's positions is PROPER. G is measured, not assumed: every distinct position
   is matched to the native point with the same distance signature (its distances to the other points, ascending,
   over the largest; invariant under every similarity, proper or not), the affine map is fitted through the five
   matches, and det[G e_x, G(-e_y), G e_z] over its normalized columns must be -1: the native triple (right, up,
   into the screen) is left-handed, and a proper map into the right-handed document keeps it so. A mirror image gives
   +1. A record whose points share a signature (the retired pyramid, symmetric in z) cannot be registered and fails.

Controls, each in a copy of the GLB:

* the reader's Y negation omitted (every POSITION y negated back): the apex lies lowest and every triangle faces
  inward, so the orientation check must fail;
* today's mirrored reader (the retired rule ``(x, -y, z)`` with every face reversed), relative to the proper output:
  every POSITION and NORMAL z negated AND every triangle's index order reversed. The orientation check must still pass
  (the copy is a faithful mirror image, outward and upright) while the chirality check fails; a copy that also fails
  the orientation check is not that mirror, and the control reads not detected.
"""

import json
import os
import struct
import traceback

import numpy as np

import gate1c_common as common
from gate1a_common import HopResult, OracleError

CONTROL_NEGATION = "the reader's Y negation omitted in a copy of the GLB"
CONTROL_MIRROR = ("today's mirrored reader in a copy of the GLB (every POSITION and NORMAL z negated, every triangle's "
                  "index order reversed)")
CONTROL_ORDER = (CONTROL_NEGATION, CONTROL_MIRROR)
CHECK_DUMP = ('basis: the dump declares up +Y, forward +Z, right-handed, normalized; its apex is highest and at +X, every '
              'triangle counter-clockwise from outside')
CHECK_DUMP_CHIRALITY = 'basis: the dump is the proper image of the record (the apex at -Z, det[G e_x, G(-e_y), G e_z] = -1)'
CHECK_GLB = 'basis: the GLB in world space puts the apex highest and at +X, every triangle counter-clockwise from outside'
CHECK_GLB_CHIRALITY = ('basis: the GLB in world space is the proper image of the record (the apex at -Z, '
                       'det[G e_x, G(-e_y), G e_z] = -1)')
CHECK_PACKAGE = 'basis: the package declares the basis and its streams put the apex highest and at +X, every triangle outward'
CHECK_PACKAGE_CHIRALITY = ('basis: the package streams are the proper image of the record (the apex at -Z, '
                           'det[G e_x, G(-e_y), G e_z] = -1)')
# det[G e_x, G(-e_y), G e_z] of a proper map, over normalized columns: the native (right, up, into the screen) triple is
# left-handed, and a proper map keeps it so in the right-handed document.
PROPER_TRIPLE = -1.0
TRIPLE_TOLERANCE = 1e-6
# A signature matches within this (relative to the largest distance); float32 positions round at about 1e-7.
SIGNATURE_TOLERANCE = 1e-4
# The record's own signatures must differ by at least this, or it cannot be registered (the chiral record: 0.065).
SIGNATURE_SEPARATION = 1e-2
# The fitted map must be a similarity (equal singular values) and reproduce the positions, to these relative bounds.
SIMILARITY_TOLERANCE = 1e-5
RESIDUAL_TOLERANCE = 1e-6
INDEX_DTYPES = {5121: np.dtype('<u1'), 5123: np.dtype('<u2'), 5125: np.dtype('<u4')}


def record_points(sample):
    """The record's native points (the independent probe's parse of the payload, SHA-256 checked against the sample
    pin) and the index of its apex: the one point with the most negative native Y, the highest in the game."""
    probe = common.SampleOracle(sample).static_probe()
    points = np.asarray(probe['points'], dtype=np.float64)
    if len(points) < 4:
        raise OracleError('the basis record has %d points; a pyramid needs at least 4' % len(points))
    lowest = points[:, 1].min()
    apexes = [i for i in range(len(points)) if points[i, 1] == lowest]
    if len(apexes) != 1:
        raise OracleError('the basis record has %d points at its most negative native Y; the apex must be unique' % len(apexes))
    return points, apexes[0]


def signatures(points):
    """Per point, its distances to every other point, ascending, divided by the largest pairwise distance."""
    p = np.asarray(points, dtype=np.float64)
    distances = np.sqrt(((p[:, None, :] - p[None, :, :]) ** 2).sum(axis=2))
    largest = distances.max()
    if not largest > 0:
        return [np.zeros(max(len(p) - 1, 0)) for _ in range(len(p))]
    return [np.sort(np.delete(distances[i], i)) / largest for i in range(len(p))]


def signature_separation(points):
    """The smallest difference (max-norm) between two points' signatures: zero when a symmetry swaps two points."""
    s = signatures(points)
    pairs = [float(np.abs(s[i] - s[j]).max()) for i in range(len(s)) for j in range(i + 1, len(s))]
    return min(pairs) if pairs else 0.0


def register(native, distinct):
    """Matches every distinct artifact position to the native point with the same signature and fits
    ``position = L native + t`` through the matches. Returns a dict: ``findings`` (why the registration failed, empty
    when it holds), ``map`` (L, or None), ``translation``, ``match`` (native index per distinct position) and the
    measurements (separation, worst signature deviation, residual, singular values)."""
    out = {'findings': [], 'map': None, 'translation': None, 'match': None,
           'data': {'nativeSignatureSeparation': signature_separation(native)}}
    if out['data']['nativeSignatureSeparation'] < SIGNATURE_SEPARATION:
        out['findings'].append('the record has two points with one distance signature (separation %.6f): a symmetric '
                               'record cannot be registered, so it cannot show chirality' % out['data']['nativeSignatureSeparation'])
        return out
    if len(distinct) != len(native):
        out['findings'].append('%d distinct positions for the record\'s %d points' % (len(distinct), len(native)))
        return out
    theirs = signatures(native)
    mine = signatures(distinct)
    match, worst = [], 0.0
    for a in range(len(distinct)):
        deviations = [float(np.abs(mine[a] - theirs[i]).max()) for i in range(len(native))]
        best = int(np.argmin(deviations))
        worst = max(worst, deviations[best])
        match.append(best)
    out['data']['worstSignatureDeviation'] = worst
    out['match'] = match
    if worst > SIGNATURE_TOLERANCE or sorted(match) != list(range(len(native))):
        out['findings'].append('the positions do not match the record point for point by distance signature (worst '
                               'deviation %.3g, matches %r): the artifact is not a similar image of the record' % (worst, match))
        return out
    matched = np.asarray(native, dtype=np.float64)[match]
    system = np.c_[matched, np.ones(len(matched))]
    solution, _, rank, _ = np.linalg.lstsq(system, distinct, rcond=None)
    if rank < 4:
        out['findings'].append('the record\'s points are coplanar; no map can be fitted')
        return out
    linear = solution[:3].T
    translation = solution[3]
    extent = float(np.abs(distinct - distinct.mean(axis=0)).max()) or 1.0
    residual = float(np.abs(system @ solution - distinct).max())
    singular = np.linalg.svd(linear, compute_uv=False)
    out['data'].update({'residual': residual, 'singularValues': singular.tolist(),
                        'map': linear.tolist(), 'translation': translation.tolist()})
    if residual > RESIDUAL_TOLERANCE * extent:
        out['findings'].append('the positions are not an affine image of the record (residual %.3g of extent %.3g)' % (residual, extent))
    if not singular[-1] > 0 or singular[0] / singular[-1] - 1 > SIMILARITY_TOLERANCE:
        out['findings'].append('the fitted map is not a similarity (singular values %r)' % singular.tolist())
    out['map'] = linear
    out['translation'] = translation
    return out


def analyze(meshes, native, apex):
    """What both checks read from one artifact: the distinct positions, their registration against the record and the
    position the record's apex was matched to (None when the registration failed)."""
    positions = np.concatenate([m[0] for m in meshes]) if meshes else np.zeros((0, 3))
    # + 0.0 folds a -0.0 coordinate into +0.0, so one point never reads as two distinct positions.
    distinct = np.unique(positions + 0.0, axis=0) if len(positions) else positions
    if len(distinct):
        registration = register(native, distinct)
    else:
        registration = {'findings': ['no vertex'], 'map': None, 'translation': None, 'match': None, 'data': {}}
    apex_position = None
    if registration['map'] is not None:
        apex_position = distinct[registration['match'].index(apex)]
    return {'distinct': distinct, 'registration': registration, 'apex': apex_position}


def orientation_findings(meshes, label, apex=None):
    """The apex test (the highest vertex at +X, and the record's apex when ``apex``, its matched position, is known)
    and the winding test."""
    findings = []
    positions = np.concatenate([m[0] for m in meshes]) if meshes else np.zeros((0, 3))
    if len(positions) == 0:
        return ['%s: no vertex' % label]
    centroid = positions.mean(axis=0)
    top = positions[np.argmax(positions[:, 1])]
    bottom_y = positions[:, 1].min()
    extent = positions.max(axis=0) - positions.min(axis=0)
    if not top[1] > bottom_y or not top[0] > 0.1 * extent[0]:
        findings.append('%s: the highest vertex is %r (y range %r..%r); the apex must be highest and at +X' % (
            label, top.tolist(), float(bottom_y), float(top[1])))
    elif apex is not None and not np.array_equal(top, apex):
        findings.append('%s: the highest vertex %r is not the record\'s apex, which lies at %r' % (label, top.tolist(), apex.tolist()))
    inward = 0
    triangles = 0
    for points, indices in meshes:
        for t in range(0, len(indices) - 2, 3):
            a, b, c = (points[i] for i in indices[t:t + 3])
            normal = np.cross(b - a, c - a)
            if not np.any(normal):
                continue
            triangles += 1
            if np.dot(normal, (a + b + c) / 3.0 - centroid) <= 0:
                inward += 1
    if triangles == 0:
        findings.append('%s: no triangle with area' % label)
    elif inward:
        findings.append('%s: %d of %d triangles face inward (clockwise seen from outside)' % (label, inward, triangles))
    return findings


def chirality_findings(analysis, label):
    """The chirality test (see the module docstring): (findings, data for the check)."""
    findings = []
    data = dict(analysis['registration']['data'])
    distinct = analysis['distinct']
    if len(distinct) == 0:
        return ['%s: no vertex' % label], data
    # The apex as registered; when the registration failed, the highest position stands in for it.
    if analysis['apex'] is not None:
        apex_index = next(i for i in range(len(distinct)) if np.array_equal(distinct[i], analysis['apex']))
    else:
        apex_index = int(np.argmax(distinct[:, 1]))
    rest = np.delete(distinct, apex_index, axis=0)
    offset = distinct[apex_index] - (rest.mean(axis=0) if len(rest) else distinct[apex_index])
    length = float(np.linalg.norm(offset))
    data['apexOffset'] = offset.tolist()
    if not (length > 0 and offset[2] < -0.05 * length):
        findings.append('%s: the apex lies at %r from the centroid of the base; the proper image puts it at -Z (native +Z, '
                        'into the screen, under the half turn about X), a mirror image at +Z' % (label, offset.tolist()))
    findings += ['%s: %s' % (label, finding) for finding in analysis['registration']['findings']]
    linear = analysis['registration']['map']
    if linear is not None:
        axes = (linear @ np.array([1.0, 0.0, 0.0]), linear @ np.array([0.0, -1.0, 0.0]), linear @ np.array([0.0, 0.0, 1.0]))
        triple = float(np.linalg.det(np.column_stack([axis / np.linalg.norm(axis) for axis in axes])))
        data['triple'] = triple
        if abs(triple - PROPER_TRIPLE) > TRIPLE_TOLERANCE:
            findings.append('%s: det[G e_x, G(-e_y), G e_z] = %+.6f; the proper image gives -1, a mirror image +1' % (label, triple))
    return findings, data


def judge(result, orientation_name, chirality_name, meshes, native, apex, label, declared=()):
    """Runs both checks over one artifact; ``declared`` are its declaration findings (the orientation check's)."""
    analysis = analyze(meshes, native, apex)
    orientation = common.verdict(result.check(orientation_name), list(declared) + orientation_findings(meshes, label, analysis['apex']),
                                 label)
    findings, data = chirality_findings(analysis, label)
    chirality = result.check(chirality_name)
    chirality.data.update(data)
    common.verdict(chirality, findings, label, 'det[G e_x, G(-e_y), G e_z] = %+.6f, the apex at %r from the base' % (
        data.get('triple', float('nan')), data.get('apexOffset')))
    return orientation, chirality


def dump_meshes(xdump):
    return [(np.asarray(p.positions, dtype=np.float64), [int(i) for i in p.indices]) for p in xdump.primitives()]


def glb_world_meshes(glb):
    """Every mesh primitive's POSITION in world space and its indices, walking the default scene's node tree."""
    out = []

    def matrix(index):
        return np.array(glb.node_matrix(index), dtype=np.float64).reshape(4, 4).T

    def walk(index, parent):
        world = parent @ matrix(index)
        node = glb.json['nodes'][index]
        if 'mesh' in node:
            for primitive in glb.json['meshes'][node['mesh']]['primitives']:
                points = glb.accessor(primitive['attributes']['POSITION']).astype(np.float64)
                points = (np.c_[points, np.ones(len(points))] @ world.T)[:, :3]
                indices = [int(i) for i in glb.accessor(primitive['indices']).reshape(-1)] if 'indices' in primitive else list(range(len(points)))
                out.append((points, indices))
        for child in node.get('children', []):
            walk(child, world)

    for root in glb.scene_roots():
        walk(root, np.eye(4))
    return out


def package_meshes(package):
    out = []
    for _, _, _, primitive in package.primitives():
        positions = package.stream(primitive['position']).astype(np.float64)
        indices = [int(i) for i in package.stream(primitive['indices']).reshape(-1)]
        out.append((positions, indices))
    return out


def declared_basis_findings(basis, label):
    basis = basis or {}
    if [float(v) for v in basis.get('up') or []] != [0.0, 1.0, 0.0] or [float(v) for v in basis.get('forward') or []] != [0.0, 0.0, 1.0] \
            or basis.get('handedness') != 'RightHanded' or basis.get('normalizedByReader') is not True:
        return ['%s basis %r, expected up +Y, forward +Z, RightHanded, normalized by the reader' % (
            label, {k: basis.get(k) for k in ('up', 'forward', 'handedness', 'normalizedByReader')})]
    return []


def _float_vec3(document, index):
    """(byte offset of element 0, stride, count) of a float32 VEC3 accessor, or OracleError."""
    accessor = document['accessors'][index]
    if accessor.get('componentType') != 5126 or accessor.get('type') != 'VEC3':
        raise OracleError('accessor %d is not a float32 VEC3' % index)
    view = document['bufferViews'][accessor['bufferView']]
    return view.get('byteOffset', 0) + accessor.get('byteOffset', 0), view.get('byteStride') or 12, accessor['count']


def _negate_component(document, data, index, component):
    start, stride, count = _float_vec3(document, index)
    for i in range(count):
        at = start + i * stride + 4 * component
        struct.pack_into('<f', data, at, -struct.unpack_from('<f', data, at)[0])


def negate_glb_y(glb_bytes):
    """A copy of the GLB with every POSITION accessor's y negated in the BIN chunk (the reader's negation undone)."""
    import hop_b
    from glb_reader import Glb
    glb = Glb(glb_bytes)
    data = bytearray(glb.bin)
    document = json.loads(glb.json_bytes.decode('utf-8'))
    done = set()
    for mesh in document.get('meshes', []):
        for primitive in mesh['primitives']:
            index = primitive['attributes']['POSITION']
            if index not in done:
                done.add(index)
                _negate_component(document, data, index, 1)
    return hop_b.rebuild_glb(document, bytes(data))


def mirror_glb(glb_bytes):
    """A copy of the GLB as today's mirrored reader writes it relative to the proper one: in the BIN chunk every
    POSITION and NORMAL z negated (the POSITION z bounds negated and swapped) and every triangle's index order reversed
    (its second and third index exchanged). The reflection keeps every triangle outward, so only chirality shows it."""
    import hop_b
    from glb_reader import Glb
    glb = Glb(glb_bytes)
    data = bytearray(glb.bin)
    document = json.loads(glb.json_bytes.decode('utf-8'))
    done = set()
    for mesh in document.get('meshes', []):
        for primitive in mesh['primitives']:
            if primitive.get('mode', 4) != 4:
                raise OracleError('a primitive is not TRIANGLES (mode %r); the mirror cannot reverse its winding' % primitive.get('mode'))
            for name in ('POSITION', 'NORMAL'):
                index = primitive['attributes'].get(name)
                if index is None or index in done:
                    continue
                done.add(index)
                _negate_component(document, data, index, 2)
                accessor = document['accessors'][index]
                if name == 'POSITION' and 'min' in accessor and 'max' in accessor:
                    accessor['min'][2], accessor['max'][2] = -accessor['max'][2], -accessor['min'][2]
            index = primitive.get('indices')
            if index is None:
                raise OracleError('a primitive carries no indices; the mirror cannot reverse its winding')
            if index in done:
                continue
            done.add(index)
            accessor = document['accessors'][index]
            dtype = INDEX_DTYPES.get(accessor.get('componentType'))
            if dtype is None or accessor['count'] % 3:
                raise OracleError('index accessor %d is not a triangle list of unsigned integers' % index)
            view = document['bufferViews'][accessor['bufferView']]
            start = view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
            values = np.frombuffer(bytes(data), dtype=dtype, count=accessor['count'], offset=start).reshape(-1, 3).copy()
            values[:, [1, 2]] = values[:, [2, 1]]
            data[start:start + values.nbytes] = values.tobytes()
    return hop_b.rebuild_glb(document, bytes(data))


def run(sample, work_dir=None):
    from glb_reader import Glb
    import package_reader
    result = HopResult('basis', sample['id'])
    try:
        if not sample.get('dump'):
            result.check(CHECK_DUMP).skip('no dump artifact')
            return result
        native, apex = record_points(sample)
        xdump = common.XDump(sample['dump'])
        judge(result, CHECK_DUMP, CHECK_DUMP_CHIRALITY, dump_meshes(xdump), native, apex, 'dump',
              declared_basis_findings(xdump.document.get('sourceBasis'), 'dump'))
        glb_bytes = None
        if sample.get('glb'):
            with open(sample['glb'], 'rb') as handle:
                glb_bytes = handle.read()
            judge(result, CHECK_GLB, CHECK_GLB_CHIRALITY, glb_world_meshes(Glb(glb_bytes)), native, apex, 'GLB')
        else:
            result.check(CHECK_GLB).skip('no GLB artifact')
            result.check(CHECK_GLB_CHIRALITY).skip('no GLB artifact')
        if sample.get('package'):
            package = package_reader.Package(sample['package'])
            try:
                meshes = package_meshes(package)
                declared = declared_basis_findings(package.manifest.get('basis'), 'package')
                root = package.manifest.get('root')
            finally:
                package.close()
            orientation, _ = judge(result, CHECK_PACKAGE, CHECK_PACKAGE_CHIRALITY, meshes, native, apex, 'package', declared)
            orientation.data['root'] = root
        else:
            result.check(CHECK_PACKAGE).skip('no package artifact')
            result.check(CHECK_PACKAGE_CHIRALITY).skip('no package artifact')
        passed = {c.name: c.passed for c in result.checks}
        result.controls.append(negation_control(glb_bytes, passed, native, apex, work_dir))
        result.controls.append(mirror_control(glb_bytes, passed, native, apex, work_dir))
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result


def _write(work_dir, name, data):
    if work_dir:
        os.makedirs(work_dir, exist_ok=True)
        with open(os.path.join(work_dir, name), 'wb') as handle:
            handle.write(data)


def negation_control(glb_bytes, passed, native, apex, work_dir):
    """The Y negation undone in a copy of the GLB: detected when the copy fails the orientation check."""
    from glb_reader import Glb
    control = {'name': CONTROL_NEGATION, 'detected': None, 'detail': None, 'firstMismatch': None}
    if glb_bytes is None:
        control['detail'] = 'not applicable: no GLB'
    elif passed.get(CHECK_GLB) is not True:
        control['detected'] = False
        control['detail'] = 'the pristine GLB check already fails, so the omission cannot be judged'
    else:
        mutated = negate_glb_y(glb_bytes)
        _write(work_dir, 'control-y-not-negated.glb', mutated)
        meshes = glb_world_meshes(Glb(mutated))
        found = orientation_findings(meshes, 'GLB', analyze(meshes, native, apex)['apex'])
        control['detected'] = bool(found)
        control['detail'] = 'every POSITION y negated back: %s' % (found[0] if found else 'NOT detected')
        control['firstMismatch'] = {'where': 'GLB', 'kind': 'value', 'detail': found[0]} if found else None
    return control


def mirror_control(glb_bytes, passed, native, apex, work_dir):
    """Today's mirrored reader in a copy of the GLB (see the module docstring): detected when the copy fails the
    chirality check while it still passes the orientation check, which is blind to it."""
    from glb_reader import Glb
    control = {'name': CONTROL_MIRROR, 'detected': None, 'detail': None, 'firstMismatch': None}
    if glb_bytes is None:
        control['detail'] = 'not applicable: no GLB'
        return control
    if passed.get(CHECK_GLB) is not True or passed.get(CHECK_GLB_CHIRALITY) is not True:
        control['detected'] = False
        control['detail'] = 'the pristine GLB checks already fail, so the mirror cannot be judged'
        return control
    mutated = mirror_glb(glb_bytes)
    _write(work_dir, 'control-mirrored.glb', mutated)
    meshes = glb_world_meshes(Glb(mutated))
    analysis = analyze(meshes, native, apex)
    orientation = orientation_findings(meshes, 'GLB', analysis['apex'])
    chirality, data = chirality_findings(analysis, 'GLB')
    control['detected'] = bool(chirality) and not orientation
    if orientation:
        control['detail'] = 'the mirrored copy also fails the orientation check, so it is not the outward mirror image: %s' % orientation[0]
    elif chirality:
        control['detail'] = ('every POSITION and NORMAL z negated and every triangle reversed: the orientation check '
                             'still passes, the chirality check reports %d finding(s) (det %+.6f), first: %s' % (
                                 len(chirality), data.get('triple', float('nan')), chirality[0]))
        control['firstMismatch'] = {'where': 'GLB', 'kind': 'value', 'detail': chirality[0]}
    else:
        control['detail'] = 'every POSITION and NORMAL z negated and every triangle reversed: NOT detected (det %+.6f)' % (
            data.get('triple', float('nan')))
    return control

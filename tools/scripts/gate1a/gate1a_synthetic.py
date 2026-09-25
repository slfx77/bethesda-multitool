# SPDX-License-Identifier: 0BSD
"""The hand-built hop-B artifact set: a dump, the GLB the pinned writer would emit for it, and its fidelity report.

One implementation, shared by ``selfcheck_hop_b_paths.py`` (which exercises hop B's zero-normal, tangent, fidelity-row
and control paths on variants of this set) and by ``hop_b.synthetic_control_exercise`` (which the gate driver calls
for a control no corpus sample reaches, so the control is still exercised on the same mutation and verdict the
corpus run uses). Nothing here imports or executes writer code; the GLB is assembled from the writer's declared
conversions as ``writer_rules`` re-derives them.

The dump has one mesh with two primitives:
  * ``prim``: 4 vertices, one triangle (0, 1, 2); vertex 1 has a non-unit normal (normalized by the writer), vertex 2
    a zero normal that the triangle references (reconstructed: unit length is checked), vertex 3 a zero normal nothing
    references (the (0, 1, 0) placeholder); tangent lane 1 is (3, 4, 0, 1) (normalized); three morph targets: t0 with
    tangent deltas, t1 with normal deltas only, t2 with tangent deltas.
  * ``plain``: 3 vertices, unit normals and unit tangents (nothing changes), one target with tangent deltas.

``write_pristine_set`` writes ``dump.json``, ``model.glb`` and ``fidelity.json`` into a directory and returns their
paths, SHA-256s and the derived values (the normalized tangents, the tangent direction error, the fidelity rows).
"""

import json
import os

import numpy as np

import writer_rules as rules
from dump_reader import Dump
from gate1a_common import sha256_bytes, sha256_file
from hop_b import rebuild_glb

A = {
    'positions': [[0, 0, 0], [1, 0, 0], [0, 1, 0], [5, 5, 5]],
    'normals': [[0, 0, 1], [0, 0, 2], [0, 0, 0], [-0.0, 0, 0]],
    'tangents': [[1, 0, 0, 1], [3, 4, 0, 1], [0.6, 0.8, 0, -1], [1, 0, 0, -1]],
    'uvs': [[0, 0], [1, 0], [0, 1], [0.5, 0.5]],
    'indices': [0, 1, 2],
    'targets': [('t0', True, False), ('t1', False, True), ('t2', True, False)],  # (name, tangent deltas, normal deltas)
}
B = {
    'positions': [[0, 0, 1], [1, 0, 1], [0, 1, 1]],
    'normals': [[0, 0, 1], [0, 0, 1], [0, 0, 1]],
    'tangents': [[1, 0, 0, 1], [1, 0, 0, 1], [1, 0, 0, 1]],
    'uvs': [[0, 0], [1, 0], [0, 1]],
    'indices': [0, 1, 2],
    'targets': [('u0', True, False)],
}
PRIMS = [('prim', A), ('plain', B)]

# The NORMAL lanes the writer stores for ``prim``: lane 1 normalized, lane 2 "reconstructed" (any unit direction; the
# oracle checks unit length only), lane 3 the UnitY placeholder for the unreferenced zero lane. ``plain`` is unchanged.
A_WRITTEN_NORMALS = [[0, 0, 1], [0, 0, 1], [0.6, 0.8, 0], [0, 1, 0]]
B_WRITTEN_NORMALS = B['normals']

PRIM_LABEL = 'meshes/0/primitives/0 (prim)'
PLAIN_LABEL = 'meshes/0/primitives/1 (plain)'


def dump_document():
    """The exact-dump document (schema 1) of the two primitives."""
    primitives = []
    for name, spec in PRIMS:
        n = len(spec['positions'])
        targets = []
        for tname, tangent_deltas, normal_deltas in spec['targets']:
            targets.append({'name': tname, 'positionDeltas': [[0, 0, 0.5]] * n,
                            'normalDeltas': [[0, 0, 0]] * n if normal_deltas else None,
                            'tangentDeltas': [[0, 0, 0]] * n if tangent_deltas else None})
        primitives.append({
            'name': name,
            'vertices': [{'position': p, 'normal': nn, 'color': [1, 1, 1, 1], 'texCoord': u}
                         for p, nn, u in zip(spec['positions'], spec['normals'], spec['uvs'])],
            'indices': spec['indices'], 'materialIndex': None, 'colorEncoding': 'FloatingPoint', 'normalMode': 'Smooth',
            'purpose': 'Render', 'tangents': {'values': spec['tangents']}, 'morphTargets': targets})
    return {'schemaVersion': 1, 'document': {
        'name': 'synthetic', 'units': None, 'sourceBasis': None, 'nodes': [], 'scenes': [], 'materials': [], 'skins': [],
        'meshes': [{'name': 'mesh', 'primitives': primitives}], 'images': []}}


CTYPE = {np.float32: 5126, np.uint16: 5123}


def build_glb(tangent_values, normal_values, rows):
    """A GLB with the two primitives; ``tangent_values`` and ``normal_values`` are per-primitive lists; ``rows`` fill the
    ``multitoolFidelity`` carrier."""
    accessors, views = [], []
    bin_chunk = b''

    def acc(arr, dtype, typ):
        nonlocal bin_chunk
        a = np.ascontiguousarray(np.asarray(arr, dtype=dtype))
        data = a.tobytes()
        bin_chunk += b'\0' * ((4 - len(bin_chunk) % 4) % 4)
        views.append({'buffer': 0, 'byteOffset': len(bin_chunk), 'byteLength': len(data)})
        bin_chunk += data
        accessors.append({'bufferView': len(views) - 1, 'componentType': CTYPE[dtype], 'count': int(a.shape[0]), 'type': typ})
        return len(accessors) - 1

    primitives = []
    for index, (name, spec) in enumerate(PRIMS):
        n = len(spec['positions'])
        attributes = {'POSITION': acc(spec['positions'], np.float32, 'VEC3'), 'NORMAL': acc(normal_values[index], np.float32, 'VEC3'),
                      'COLOR_0': acc([[1, 1, 1, 1]] * n, np.float32, 'VEC4'), 'TEXCOORD_0': acc(spec['uvs'], np.float32, 'VEC2'),
                      'TANGENT': acc(tangent_values[index], np.float32, 'VEC4')}
        targets = []
        for _, tangent_deltas, normal_deltas in spec['targets']:
            target = {'POSITION': acc([[0, 0, 0.5]] * n, np.float32, 'VEC3')}
            if normal_deltas:
                target['NORMAL'] = acc([[0, 0, 0]] * n, np.float32, 'VEC3')
            if tangent_deltas:
                target['TANGENT'] = acc([[0, 0, 0]] * n, np.float32, 'VEC3')
            targets.append(target)
        primitives.append({'attributes': attributes, 'indices': acc(spec['indices'], np.uint16, 'SCALAR'), 'targets': targets,
                           'extras': {'multitoolPrimitiveName': name}})
    doc = {'asset': {'version': '2.0'}, 'buffers': [{'byteLength': len(bin_chunk) + (4 - len(bin_chunk) % 4) % 4}],
           'bufferViews': views, 'accessors': accessors, 'meshes': [{'name': 'mesh', 'primitives': primitives}],
           'nodes': [], 'scenes': [{'nodes': []}], 'scene': 0, 'extras': {'multitoolFidelity': {'rows': rows}}}
    return rebuild_glb(doc, bin_chunk)


def row(kind, mi, pi, ti, feature, outcome, code, description, bounds=None):
    """One fidelity row in the shape ``mesh fidelity --format glb --json`` emits."""
    return {'target': {'kind': kind, 'index': mi, 'primitiveIndex': pi, 'morphTargetIndex': ti}, 'featureId': feature,
            'outcome': outcome, 'reasonCode': code, 'description': description, 'bounds': bounds, 'isPending': False}


def fidelity_rows(tangent_degrees):
    """The rows the writer would emit for the set: ``tangent_degrees`` is the direction error of prim's normalized lane."""
    return [
        row('Primitive', 0, 0, None, 'geometry/tangents', 'Approximated', 'geometry.tangents-normalized', 'x',
            {'domain': 'tangent direction', 'unit': 'degrees', 'maximumError': 0.1, 'observedError': tangent_degrees, 'isWithinLimit': True}),
        row('Primitive', 0, 0, None, 'geometry/normals', 'Degraded', 'geometry.zero-normals-reconstructed',
            'Reconstructed 1 zero normal(s) from area-weighted incident triangles in output winding, without welding seams. '
            'Filled 1 unused zero-normal slots with UnitY solely for strict GLB validation.'),
        row('Primitive', 0, 0, None, 'geometry/unreferenced-normal-slots', 'Degraded', 'geometry.unreferenced-normal-placeholders',
            'Exactly 1 zero-normal vertex slot(s) have no index references and receive (0, 1, 0) only for strict unit-normal storage.'),
        row('MorphTarget', 0, 0, 0, 'geometry/morph-tangent-deformation', 'Degraded', 'geometry.normalized-base-tangent-morph-unbounded', 'x'),
        row('MorphTarget', 0, 0, 2, 'geometry/morph-tangent-deformation', 'Degraded', 'geometry.normalized-base-tangent-morph-unbounded', 'x'),
        row('Primitive', 0, 1, None, 'geometry/tangents', 'Exact', 'geometry.tangents-preserved', 'x'),
        row('Primitive', 0, 1, None, 'geometry/normals', 'Exact', 'geometry.normals-preserved', 'x'),
    ]


def fidelity_report(rows):
    """The ``mesh fidelity --format glb --json`` document carrying ``rows``."""
    return {'writers': [{'format': 'glb', 'fidelity': {'rows': rows}}]}


def write_json(path, document):
    with open(path, 'w', encoding='utf-8') as f:
        json.dump(document, f)
    return path


def write_pristine_set(work_dir):
    """Write ``dump.json``, ``model.glb`` (the GLB the writer would emit) and ``fidelity.json`` into ``work_dir``.

    Returns a dict: the three paths, ``glbBytes``, ``dump`` (the parsed Dump), ``expectedTangents`` (per primitive,
    from ``writer_rules.normalize_tangents``), ``tangentDegrees``, ``writtenNormals``, ``rows`` and ``sha256`` of the
    three files."""
    os.makedirs(work_dir, exist_ok=True)
    dump_path = write_json(os.path.join(work_dir, 'dump.json'), dump_document())
    dump = Dump(dump_path)
    prim_a, prim_b = dump.meshes[0]['primitives']
    expected_ta, tangent_degrees, _, _ = rules.normalize_tangents(prim_a.tangents)
    expected_tb, _, _, _ = rules.normalize_tangents(prim_b.tangents)
    rows = fidelity_rows(tangent_degrees)
    written_normals = [A_WRITTEN_NORMALS, B_WRITTEN_NORMALS]
    glb_bytes = build_glb([expected_ta, expected_tb], written_normals, rows)
    glb_path = os.path.join(work_dir, 'model.glb')
    with open(glb_path, 'wb') as f:
        f.write(glb_bytes)
    fidelity_path = write_json(os.path.join(work_dir, 'fidelity.json'), fidelity_report(rows))
    return {
        'workDir': work_dir, 'dump': dump_path, 'glb': glb_path, 'fidelity': fidelity_path,
        'glbBytes': glb_bytes, 'dumpObject': dump, 'expectedTangents': [expected_ta, expected_tb],
        'tangentDegrees': tangent_degrees, 'writtenNormals': written_normals, 'rows': rows,
        'sha256': {'glb': sha256_bytes(glb_bytes), 'dump': sha256_file(dump_path), 'fidelity': sha256_file(fidelity_path)},
    }

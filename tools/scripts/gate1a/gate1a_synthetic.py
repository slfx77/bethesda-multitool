# SPDX-License-Identifier: 0BSD
"""The hand-built hop-B artifact set: a dump, the GLB the pinned writer would emit for it, and its fidelity report.

One implementation, shared by ``selfcheck_hop_b_paths.py`` (which exercises hop B's zero-normal, tangent, fidelity-row
and control paths on variants of this set) and by ``hop_b.synthetic_control_exercise`` (which the gate driver calls
for a control no corpus sample reaches, so the control is still exercised on the same mutation and verdict the
corpus run uses). Nothing here imports or executes writer code; the GLB is assembled from the writer's declared
conversions as ``writer_rules`` re-derives them.

The dump has one mesh with two primitives and one material:
  * ``prim``: 5 vertices, one triangle (0, 1, 2); vertex 1 has a non-unit normal (normalized by the writer), vertex 2
    a zero normal that the triangle references (reconstructed: unit length is checked), vertex 3 a zero normal nothing
    references (the (0, 1, 0) placeholder); tangent lane 1 is (3, 4, 0, 1) (normalized); tangent lanes 3 and 4 are
    zero directions nothing references (pinned Shared 591d083 fills them with (1, 0, 0, w): lane 3 (0, 0, 0, -1) keeps
    -1, lane 4 (-0, 0, -0, +1) keeps +1 and loses its negative zeros), so the writer emits the filled row, the
    placeholder row and the normalization row under geometry/tangent-normalization; vertex 4 sits on vertex 1's
    position with its own UV (an unused coincident slot, never welded or given vertex 1's tangent); three morph
    targets: t0 with tangent deltas, t1 with normal deltas only, t2 with tangent deltas.
  * ``plain``: 3 vertices, unit normals and unit tangents (nothing changes), one target with tangent deltas.
  * material ``mask``: alpha test Greater with raw threshold 128, blend off, back-face culling, bound to no primitive;
    the GLB carries MASK with the cutoff (128 + 0.5) / 255 in float32 and the report the material/alpha row, so the
    MASK control has a set to run on when no corpus sample reaches it.

``write_pristine_set`` writes ``dump.json``, ``model.glb`` and ``fidelity.json`` into a directory and returns their
paths, SHA-256s and the derived values (the expected tangents, the tangent direction error, the fidelity rows).
``build_package`` writes the Blender package (v3) of the same primitives, the source lanes the package writer keeps, so
``selfcheck_tangents.py`` can run hop E's tangent rule (the package's own index stream deciding which zero lane is
referenced) against a GLB of this set.

``write_version_set(dir, version)`` writes a separate static dump and Blender package of version 8, 9, 10, 11 or 13 to
17 (the versions whose record hop C compares; version 12 is ``gate1b_synthetic.write_version12_set``): one skinned
triangle under a four-node hierarchy whose third node is matrix-only, one material, and each version's record together
with every lower one a static package can carry (``version_set_documents``). Hop C's synthetic exercise of the
version-8-to-17 record controls runs on it, and ``selfcheck_package_versions.py`` pins the record shapes with it.
"""

import json
import math
import os
import zipfile

import numpy as np

import writer_rules as rules
from dump_reader import Dump
from gate1a_common import sha256_bytes, sha256_file
from hop_b import rebuild_glb

A = {
    'positions': [[0, 0, 0], [1, 0, 0], [0, 1, 0], [5, 5, 5], [1, 0, 0]],
    'normals': [[0, 0, 1], [0, 0, 2], [0, 0, 0], [-0.0, 0, 0], [0, 0, 1]],
    'tangents': [[1, 0, 0, 1], [3, 4, 0, 1], [0.6, 0.8, 0, -1], [0, 0, 0, -1], [-0.0, 0, -0.0, 1]],
    'uvs': [[0, 0], [1, 0], [0, 1], [0.5, 0.5], [8, 9]],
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
# oracle checks unit length only), lane 3 the UnitY placeholder for the unreferenced zero lane, lane 4 unchanged.
# ``plain`` is unchanged.
A_WRITTEN_NORMALS = [[0, 0, 1], [0, 0, 1], [0.6, 0.8, 0], [0, 1, 0], [0, 0, 1]]
B_WRITTEN_NORMALS = B['normals']

# The MASK material (ModelGltfMaterials.Alpha lines 240-245: blend off, alpha test Greater, raw <= 254, reference ==
# raw / 255, cutoff (float)((raw + .5d) / 255d)), written here from the numbers, not through writer_rules.
MASK_RAW = 128
DUMP_MATERIALS = [{'name': 'mask', 'baseColor': [1, 1, 1, 1], 'doubleSided': False,
                   'renderState': {'blend': {'enabled': False}, 'cull': 'Back',
                                   'alphaTest': {'enabled': True, 'compare': 'Greater', 'rawReference': MASK_RAW, 'reference': MASK_RAW / 255.0}}}]
GLB_MATERIALS = [{'name': 'mask', 'alphaMode': 'MASK', 'alphaCutoff': float(np.float32((MASK_RAW + 0.5) / 255.0)), 'doubleSided': False,
                  'pbrMetallicRoughness': {'baseColorFactor': [1, 1, 1, 1]}}]

PRIM_LABEL = 'meshes/0/primitives/0 (prim)'
PLAIN_LABEL = 'meshes/0/primitives/1 (plain)'


def dump_document(prims=None, materials=None):
    """The exact-dump document (schema 1) of the two primitives (``prims``, default ``PRIMS``) and the materials
    (default ``DUMP_MATERIALS``)."""
    primitives = []
    for name, spec in prims or PRIMS:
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
        'name': 'synthetic', 'units': None, 'sourceBasis': None, 'nodes': [], 'scenes': [],
        'materials': DUMP_MATERIALS if materials is None else materials, 'skins': [],
        'meshes': [{'name': 'mesh', 'primitives': primitives}], 'images': []}}


CTYPE = {np.float32: 5126, np.uint16: 5123}


def build_glb(tangent_values, normal_values, rows, prims=None, materials=None, carrier=None):
    """A GLB with the two primitives (``prims``, default ``PRIMS``) and the materials (default ``GLB_MATERIALS``);
    ``tangent_values`` and ``normal_values`` are per-primitive lists; ``rows`` fill the schema-1 ``multitoolFidelity``
    carrier unless ``carrier`` (a whole carrier object, e.g. ``summarize_carrier``'s schema-2 form) replaces it."""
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
    for index, (name, spec) in enumerate(prims or PRIMS):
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
           'materials': GLB_MATERIALS if materials is None else materials,
           'nodes': [], 'scenes': [{'nodes': []}], 'scene': 0,
           'extras': {'multitoolFidelity': {'rows': rows} if carrier is None else carrier}}
    return rebuild_glb(doc, bin_chunk)


def package_stream(entries, path, values, dtype, component_type, components):
    """Append one tightly packed little-endian stream entry to ``entries`` and return its manifest row."""
    array = np.ascontiguousarray(np.asarray(values, dtype=dtype).reshape(-1, components))
    data = array.tobytes()
    entries.append((path, data))
    return {'path': path, 'componentType': component_type, 'components': components, 'count': int(array.shape[0]),
            'byteStride': array.dtype.itemsize * components, 'byteLength': len(data)}


def build_package(target_path, prims=None, material_names=('mask',)):
    """The Blender package (v3) of the primitives (``prims``, default ``PRIMS``): ``manifest.json`` first, then per
    primitive the position, normal, uv0, tangent and indices streams (Float32 tuples and Int32 indices, little-endian,
    the layout ``package_reader`` documents) holding the SOURCE values, which is what the package writer keeps, every
    entry stored uncompressed. The mesh and primitive names equal ``build_glb``'s (``mesh``, ``prim``, ``plain``) and
    the materials carry the GLB's names with a counter-clockwise front face, so ``hop_e.GlbPackagePairing`` pairs the
    two and no index reversal applies. Returns ``target_path``."""
    entries, primitives = [], []
    for index, (name, spec) in enumerate(prims or PRIMS):
        prefix = 'streams/mesh_0000_prim_%04d.' % index
        primitives.append({
            'name': name, 'material': None, 'purpose': 'Render', 'normalMode': 'Smooth',
            'position': package_stream(entries, prefix + 'position.bin', spec['positions'], '<f4', 'Float32', 3),
            'normal': package_stream(entries, prefix + 'normal.bin', spec['normals'], '<f4', 'Float32', 3),
            'uv': [package_stream(entries, prefix + 'uv0.bin', spec['uvs'], '<f4', 'Float32', 2)],
            'tangent': package_stream(entries, prefix + 'tangent.bin', spec['tangents'], '<f4', 'Float32', 4),
            'indices': package_stream(entries, prefix + 'indices.bin', spec['indices'], '<i4', 'Int32', 1)})
    manifest = {'packageVersion': 3, 'name': 'synthetic', 'meshes': [{'name': 'mesh', 'primitives': primitives}],
                'materials': [{'name': material, 'renderState': {'frontFace': 'CounterClockwise'}} for material in material_names],
                'images': []}
    with zipfile.ZipFile(target_path, 'w', compression=zipfile.ZIP_STORED) as package:
        package.writestr('manifest.json', json.dumps(manifest))
        for path, data in entries:
            package.writestr(path, data)
    return target_path


def row(kind, mi, pi, ti, feature, outcome, code, description, bounds=None):
    """One fidelity row in the shape ``mesh fidelity --format glb --json`` emits."""
    return {'target': {'kind': kind, 'index': mi, 'primitiveIndex': pi, 'morphTargetIndex': ti}, 'featureId': feature,
            'outcome': outcome, 'reasonCode': code, 'description': description, 'bounds': bounds, 'isPending': False}


# The texts of ModelGltfGeometry lines 308 and 315 (pinned Shared 591d083) with prim's count of 2 filled in by hand.
FILLED_TANGENTS_2 = ('Filled 2 unused zero-tangent slots with UnitX solely for strict GLB validation, retaining authored handedness. '
                     'Finite nonzero directions outside unit-length tolerance are normalized separately. Zero lanes have no source '
                     'direction, so no overall angular error bound is claimed.')
PLACEHOLDER_TANGENTS_2 = ('Exactly 2 zero-tangent vertex slot(s) have no index references and receive (1, 0, 0) with their authored '
                          '+/-1 handedness only for strict unit-tangent storage. They do not participate in drawn triangles. Vertex count, '
                          'order, positions, indices and side channels are retained; no coincident vertex supplies an inferred tangent.')


def fidelity_rows(tangent_degrees):
    """The rows the writer would emit for the set: ``tangent_degrees`` is the direction error of prim's normalized lane.
    Row order (indexed by ``selfcheck_hop_b_paths``): 0 prim's normalization row (under geometry/tangent-normalization,
    since prim also has placeholders), 1-2 prim's normals rows, 3-4 the morph-tangent rows, 5-6 plain's rows, 7 prim's
    filled row, 8 prim's tangent placeholder row, 9 the material's alpha row."""
    return [
        row('Primitive', 0, 0, None, 'geometry/tangent-normalization', 'Approximated', 'geometry.tangents-normalized', 'x',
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
        row('Primitive', 0, 0, None, 'geometry/tangents', 'Degraded', 'geometry.unreferenced-tangents-filled', FILLED_TANGENTS_2),
        row('Primitive', 0, 0, None, 'geometry/unreferenced-tangent-slots', 'Degraded', 'geometry.unreferenced-tangent-placeholders', PLACEHOLDER_TANGENTS_2),
        row('Material', 0, None, None, 'material/alpha', 'Converted', 'material.alpha-eight-bit-greater',
            'MASK uses (T+0.5)/255 for the declared raw eight-bit threshold T.'),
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
    three files. The expected tangents are ``writer_rules.normalize_tangents`` of the dump lanes and indices;
    ``selfcheck_hop_b_paths`` pins the lanes that change against hand-worked bits."""
    os.makedirs(work_dir, exist_ok=True)
    dump_path = write_json(os.path.join(work_dir, 'dump.json'), dump_document())
    dump = Dump(dump_path)
    prim_a, prim_b = dump.meshes[0]['primitives']
    expected_ta, tangent_degrees, _, _ = rules.normalize_tangents(prim_a.tangents, prim_a.indices)
    expected_tb, _, _, _ = rules.normalize_tangents(prim_b.tangents, prim_b.indices)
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


# ----------------------------------------------------------------------------------------------- summarized carrier
# The per-target morph rows a writer emits for absolute targets (ModelGltfGeometry.LowerMorphs at Shared 303ce00:
# geometry/morph-positions geometry.absolute-morph-relative and geometry/morph-rounding geometry.absolute-morph-rounding),
# written out for prim's three targets with hand-picked observations: the positions rows form one group over the
# contiguous range [0, 2] whose maximum (0.5) sits on the middle target; the rounding rows form one SPARSE group over
# targets 0 and 2 ([0, 0], [2, 2]) because target 1's description differs, so that row stays single. The set is far below
# the four MiB reservation, so the pinned writer would never summarize it; the carrier shape is the one Shared embeds past
# that reservation (docs/glb-fidelity-summary.md), applied here so the reader of that shape is exercised without a
# 2,600-row corpus file.
MORPH_RELATIVE_TEXT = 'Absolute target positions are stored as deltas from the base positions.'
MORPH_ROUNDING_TEXT = 'Float32 subtraction of absolute target positions rounds the stored delta.'
MORPH_ROUNDING_ODD_TEXT = 'Float32 subtraction of absolute target positions rounds the stored delta; the base is exact.'


def morph_rows():
    """The six per-target morph rows of prim (three targets, two features), in the report's shape."""
    rows = []
    for target, observed in ((0, 0.25), (1, 0.5), (2, 0.125)):
        rows.append(row('MorphTarget', 0, 0, target, 'geometry/morph-positions', 'Converted', 'geometry.absolute-morph-relative',
                        MORPH_RELATIVE_TEXT,
                        {'domain': 'position', 'unit': 'meters', 'maximumError': 1.0, 'observedError': observed, 'isWithinLimit': True}))
    for target, text in ((0, MORPH_ROUNDING_TEXT), (1, MORPH_ROUNDING_ODD_TEXT), (2, MORPH_ROUNDING_TEXT)):
        rows.append(row('MorphTarget', 0, 0, target, 'geometry/morph-rounding', 'Approximated', 'geometry.absolute-morph-rounding', text,
                        {'domain': 'position', 'unit': 'meters', 'maximumError': 1e-6, 'observedError': 2e-7 if target == 2 else 1e-7,
                         'isWithinLimit': True}))
    return rows


def summarize_carrier(rows):
    """The schema-2 carrier Shared 303ce00 embeds for ``rows`` (an independent restatement of
    ModelGltfFidelitySummary.Create and ModelGltfCarriers.Fidelity from docs/glb-fidelity-summary.md): MorphTarget rows
    sharing mesh, primitive, featureId, outcome, reasonCode, description, bound presence, domain, unit, accepted maximum
    and known/unknown observation combine, at two or more, into one group (in order of first appearance) whose targets
    are the contiguous inclusive runs of their ascending ordinals and whose observedError is the maximum over the members
    (null when unknown); every other row stays in ``rows`` in its original order. Rows and groups carry the writer's keys
    (no isPending, no isWithinLimit)."""

    def serialized(r):
        bounds = r.get('bounds')
        return {'target': dict(r['target']), 'featureId': r['featureId'], 'outcome': r['outcome'], 'reasonCode': r['reasonCode'],
                'description': r['description'],
                'bounds': None if bounds is None else {k: bounds.get(k) for k in ('domain', 'unit', 'maximumError', 'observedError')}}

    def key(r):
        t = r['target']
        b = r.get('bounds')
        return (t['index'], t['primitiveIndex'], r['featureId'], r['outcome'], r['reasonCode'], r['description'], b is not None,
                None if b is None else b.get('domain'), None if b is None else b.get('unit'), None if b is None else b.get('maximumError'),
                b is not None and b.get('observedError') is not None)

    buckets, order = {}, []
    for r in rows:
        if (r.get('target') or {}).get('kind') != 'MorphTarget':
            continue
        k = key(r)
        if k not in buckets:
            buckets[k] = []
            order.append(k)
        buckets[k].append(r)
    singles = [serialized(r) for r in rows
               if (r.get('target') or {}).get('kind') != 'MorphTarget' or len(buckets[key(r)]) < 2]
    groups = []
    for k in order:
        members = buckets[k]
        if len(members) < 2:
            continue
        ranges = []
        for ordinal in sorted(m['target']['morphTargetIndex'] for m in members):
            if ranges and ranges[-1][1] == ordinal - 1:
                ranges[-1][1] = ordinal
            else:
                ranges.append([ordinal, ordinal])
        first = serialized(members[0])
        bounds = first['bounds']
        if bounds is not None and bounds['observedError'] is not None:
            bounds['observedError'] = max(m['bounds']['observedError'] for m in members)
        groups.append({'featureId': first['featureId'], 'outcome': first['outcome'], 'reasonCode': first['reasonCode'],
                       'description': first['description'], 'bounds': bounds,
                       'targets': {'kind': 'MorphTarget', 'index': k[0], 'primitiveIndex': k[1], 'count': len(members),
                                   'morphTargetRanges': ranges}})
    return {'sourceProvenance': 'Unknown', 'rows': singles, 'schemaVersion': 2, 'mode': 'Summarized', 'sourceRowCount': len(rows),
            'groups': groups}


def write_summarized_set(work_dir):
    """``write_pristine_set`` plus ``morph_rows``: the fidelity report carries every row (16), the GLB carrier is
    ``summarize_carrier`` of them (schema 2: 9 stored rows and three groups representing 7 targets, since the pristine
    set's two identical morph-tangent rows group as well). The returned dict gains ``carrier``; ``rows``, ``glbBytes``
    and ``sha256`` describe the summarized set."""
    artifacts = write_pristine_set(work_dir)
    rows = artifacts['rows'] + morph_rows()
    carrier = summarize_carrier(rows)
    glb_bytes = build_glb(artifacts['expectedTangents'], artifacts['writtenNormals'], rows, carrier=carrier)
    with open(artifacts['glb'], 'wb') as f:
        f.write(glb_bytes)
    write_json(artifacts['fidelity'], fidelity_report(rows))
    artifacts.update({'glbBytes': glb_bytes, 'rows': rows, 'carrier': carrier,
                      'sha256': {'glb': sha256_bytes(glb_bytes), 'dump': artifacts['sha256']['dump'],
                                 'fidelity': sha256_file(artifacts['fidelity'])}})
    return artifacts


# ----------------------------------------------------------------------------------- versioned sets (8 to 17)
# A static dump and the Blender package a version-8-to-17 writer emits for it, the records written out by hand from the
# record descriptions (package_versions, SHARED-MANIFEST.md sections 4.1 to 4.10), never by the oracle's own derivation.
# Units 0.5 meters per source unit, so the root is not the identity and the measured-root allowance is not the exact
# case; the dump and the package each name their own SourceId (two processes), and the palette payloads carry the
# metadata-mode raw marker against the retained one and two different per-process texture tokens, which the palette
# comparison must accept.
VERSION_SET_VERSIONS = (8, 9, 10, 11, 13, 14, 15, 16, 17)
VERSION_UNITS = 0.5
VERSION_DUMP_SOURCE = '0123456789abcdef0123456789abcdef'
VERSION_PACKAGE_SOURCE = 'fedcba9876543210fedcba9876543210'
IDENTITY16 = [1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0]
VERSION_ROOT = [0.5, 0.0, 0.0, 0.0, 0.0, 0.5, 0.0, 0.0, 0.0, 0.0, 0.5, 0.0, 0.0, 0.0, 0.0, 1.0]
# Two skin slots per vertex (palette indices into joints [2, 3]), weights summing to one.
VERSION_SKIN_JOINTS = [0, 1, 1, 0, 0, 1]
VERSION_SKIN_WEIGHTS = [1.0, 0.0, 0.75, 0.25, 0.5, 0.5]
# Camera 0: perspective, yfov 0.8 rad, near 0.1, far 100, aspect 1.5, lens and camera extras; camera 1: orthographic
# 2 x 1, near 0.5, far 50. Native carriers at 0.5 m per unit: lens 12 / tan(0.4) with a 24 mm sensor, distances times
# 0.5, the orthographic full vertical extent 2 * 1 * 0.5, its aspect 2 / 1.
VERSION_LENS_MM = 12.0 / math.tan(0.4)
BOUND_SLACK = 2.0 ** -20


def translated(x, y, z):
    matrix = list(IDENTITY16)
    matrix[12], matrix[13], matrix[14] = float(x), float(y), float(z)
    return matrix


def bound_rows(centers):
    """(low rows, high rows): each lane of each center widened by 2^-20 on both sides, the affine border lanes exact."""
    low, high = [], []
    for center in centers:
        low.append([value if lane % 4 == 3 else value - BOUND_SLACK for lane, value in enumerate(center)])
        high.append([value if lane % 4 == 3 else value + BOUND_SLACK for lane, value in enumerate(center)])
    return low, high


def version_set_documents(version):
    """(dump document, package manifest, stream entries) of the static set of ``version``. Records by version: 8 two
    palettes and a Palette-targeted native state on each (plus a Document row); 9 the matrix-only node 'Bone' hidden at
    rest; 10 two cameras on nodes 1 and 2; 11 a material source transmissionFactor 0.25 and a Transmission layer; 13 node
    'Bone' (matrix-only) direct-matrix with one transform/world-composition row per node, evaluationVersion 4 and the
    zero-animation form; 14 a skin over joints [2, 3] with static bounds (its primitive Flat, so no normal transport is
    due); 15 the primitive Vertex with normal influences; 16 a measured root one Float32 step off the package root on lane
    0; 17 one rest channel per joint. Each set carries every lower record a static package can (all but 12's sources,
    which need a clip)."""
    if version not in VERSION_SET_VERSIONS:
        raise ValueError('no static versioned set for version %r' % (version,))
    entries = []
    skinned = version >= 14
    trs = lambda translation: {'translation': translation, 'rotation': [0.0, 0.0, 0.0, 1.0], 'scale': [1.0, 1.0, 1.0]}
    blank = {'role': None, 'morphWeights': None, 'extrasJson': None, 'billboard': None, 'presentation': None}
    dump_nodes = [
        dict(blank, name='Root', localTransform=IDENTITY16, localTrs=trs([0.0, 0.0, 0.0]), children=[1, 2, 3], meshIndex=None,
             skinIndex=None, visible=True, cameraIndex=None),
        dict(blank, name='Body', localTransform=translated(1, 0, 0), localTrs=trs([1.0, 0.0, 0.0]), children=[], meshIndex=0,
             skinIndex=0 if skinned else None, visible=True, cameraIndex=0 if version >= 10 else None),
        dict(blank, name='Bone', localTransform=translated(0, 2, 0), localTrs=None, children=[], meshIndex=None, skinIndex=None,
             visible=version < 9, cameraIndex=1 if version >= 10 else None),
        dict(blank, name='Tip', localTransform=translated(0, 0, 1), localTrs=trs([0.0, 0.0, 1.0]), children=[], meshIndex=None,
             skinIndex=None, visible=True, cameraIndex=None),
    ]
    nodes = []
    for index, node in enumerate(dump_nodes):
        entry = {'name': node['name'], 'children': list(node['children']), 'localMatrix': list(node['localTransform'])}
        if index:
            entry['parent'] = 0
        if node['localTrs'] is not None:
            entry['trs'] = node['localTrs']
        if node['meshIndex'] is not None:
            entry['mesh'] = node['meshIndex']
        if node['skinIndex'] is not None:
            entry['skin'] = node['skinIndex']
        if node['visible'] is False:
            entry['visible'] = False
        if node['cameraIndex'] is not None:
            entry['camera'] = node['cameraIndex']
        if version >= 13 and node['localTrs'] is None:
            entry['directMatrix'] = True
        nodes.append(entry)

    positions = [[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]]
    normals = [[0.0, 0.0, 1.0]] * 3
    colors = [[1.0, 1.0, 1.0, 1.0]] * 3
    uvs = [[0.0, 0.0], [1.0, 0.0], [0.0, 1.0]]
    normal_mode = 'Flat' if version == 14 else 'Vertex'
    skin_influences = {'influencesPerVertex': 2, 'jointIndices': VERSION_SKIN_JOINTS, 'weights': VERSION_SKIN_WEIGHTS} if skinned else None
    dump_primitive = {'name': 'tri', 'vertices': [{'position': p, 'normal': n, 'color': c, 'texCoord': u}
                                                  for p, n, c, u in zip(positions, normals, colors, uvs)],
                      'indices': [0, 1, 2], 'materialIndex': 0, 'colorEncoding': 'FloatingPoint', 'normalMode': normal_mode,
                      'purpose': 'Render', 'tangents': None, 'morphTargets': [], 'skinInfluences': skin_influences, 'faces': None,
                      'pointIndices': None, 'attributes': [], 'additionalTextureCoordinates': [], 'primaryColorAttributeIndex': None}
    prefix = 'streams/mesh_0000_prim_0000.'
    primitive = {'name': 'tri', 'material': 0, 'purpose': 'Render', 'normalMode': normal_mode, 'vertexCount': 3, 'indexCount': 3,
                 'triangleCount': 1,
                 'position': package_stream(entries, prefix + 'position.bin', positions, '<f4', 'Float32', 3),
                 'normal': package_stream(entries, prefix + 'normal.bin', normals, '<f4', 'Float32', 3),
                 'color': package_stream(entries, prefix + 'color.bin', colors, '<f4', 'Float32', 4),
                 'uv': [package_stream(entries, prefix + 'uv0.bin', uvs, '<f4', 'Float32', 2)],
                 'indices': package_stream(entries, prefix + 'indices.bin', [0, 1, 2], '<i4', 'Int32', 1)}
    if skinned:
        primitive['influences'] = {'influencesPerVertex': 2,
                                   'joints': package_stream(entries, prefix + 'skin.joints.bin', VERSION_SKIN_JOINTS, '<i4', 'Int32', 2),
                                   'weights': package_stream(entries, prefix + 'skin.weights.bin', VERSION_SKIN_WEIGHTS, '<f4', 'Float32', 2)}
    if version >= 15:
        primitive['normalInfluences'] = {
            'influencesPerVertex': 2,
            'joints': package_stream(entries, prefix + 'normal.skin.joints.bin', VERSION_SKIN_JOINTS, '<i4', 'Int32', 2),
            'weights': package_stream(entries, prefix + 'normal.skin.weights.bin', VERSION_SKIN_WEIGHTS, '<f4', 'Float32', 2)}

    dump_layers = [{'role': 'BaseColor', 'binding': {'imageIndex': None, 'samplerIndex': None, 'textureCoordinateSet': 0, 'transform': None}}]
    layers = [{'role': 'BaseColor', 'binding': {'textureCoordinateSet': 0, 'effectiveTextureCoordinateSet': 0}}]
    if version >= 11:
        dump_layers.append({'role': 'Transmission', 'binding': {'imageIndex': None, 'samplerIndex': None, 'textureCoordinateSet': 0,
                                                                'transform': None}})
        layers.append({'role': 'Transmission', 'binding': {'textureCoordinateSet': 0, 'effectiveTextureCoordinateSet': 0}})
    dump_material = {'name': 'mat', 'baseColor': [1.0, 1.0, 1.0, 1.0], 'alphaMode': 'Opaque', 'doubleSided': False, 'unlit': False,
                     'renderState': {'frontFace': 'CounterClockwise', 'alphaTest': None}, 'transmissionFactor': 0.0,
                     'transmissionTexture': None,
                     'source': {'baseColor': [1.0, 1.0, 1.0, 1.0], 'unlit': False, 'lightingModel': 'MetallicRoughness',
                                'layers': dump_layers, 'transmissionFactor': 0.25 if version >= 11 else None}}
    material = {'name': 'mat', 'baseColor': [1.0, 1.0, 1.0, 1.0], 'alphaMode': 'Opaque', 'doubleSided': False, 'unlit': False,
                'renderState': {'frontFace': 'CounterClockwise'}, 'transmissionFactor': 0.0,
                'source': {'baseColor': [1.0, 1.0, 1.0, 1.0], 'unlit': False, 'lightingModel': 'MetallicRoughness', 'layers': layers}}
    if version >= 11:
        material['source']['transmissionFactor'] = 0.25

    dump_states = [{'target': {'kind': 'Document', 'index': None, 'primitiveIndex': None, 'morphTargetIndex': None},
                    'kind': 'synthetic.header', 'version': 1, 'payloadJson': '{"format":"synthetic"}', 'sourceLocation': None,
                    'hasRawContent': False, 'rawByteLength': 0, 'rawContent': None}]
    states = [{'target': {'kind': 'Document'}, 'kind': 'synthetic.header', 'version': 1, 'payload': {'format': 'synthetic'},
               'hasRawContent': False, 'rawByteLength': 0}]
    for palette in range(2):
        location = {'elementIdentity': 'palette:%d' % palette, 'byteOffset': 64 + 16 * palette, 'byteLength': 16}
        dump_states.append({'target': {'kind': 'Palette', 'index': palette, 'primitiveIndex': None, 'morphTargetIndex': None},
                            'kind': 'synthetic.palette', 'version': 1,
                            'payloadJson': '{"palette":%d,"entries":4,"source":"%s","textures":"bmt-textures-%s","raw":"retained"}'
                                           % (palette, VERSION_DUMP_SOURCE, 'a' * 32),
                            'sourceLocation': dict(location, sourceIdentity=VERSION_DUMP_SOURCE,
                                                   assetReference={'sourceId': VERSION_DUMP_SOURCE, 'path': 'synthetic.nif', 'occurrenceId': None}),
                            'hasRawContent': True, 'rawByteLength': 16, 'rawContent': 'AAECAwQFBgcICQoLDA0ODw=='})
        states.append({'target': {'kind': 'Palette', 'index': palette}, 'kind': 'synthetic.palette', 'version': 1,
                       'payload': {'palette': palette, 'entries': 4, 'source': VERSION_PACKAGE_SOURCE, 'textures': 'bmt-textures-' + 'b' * 32,
                                   'raw': 'not retained (metadata detail)'},
                       'sourceLocation': dict(location, sourceIdentity=VERSION_PACKAGE_SOURCE), 'hasRawContent': False, 'rawByteLength': 0})

    dump_cameras, cameras = [], []
    if version >= 10:
        dump_cameras = [
            {'name': 'cam0', 'extrasJson': '{"id":7}', 'orthographic': None,
             'perspective': {'verticalFieldOfViewRadians': 0.8, 'nearPlane': 0.1, 'farPlane': 100.0, 'aspectRatio': 1.5,
                             'extrasJson': '{"lens":"wide"}'}},
            {'name': 'cam1', 'extrasJson': None, 'perspective': None,
             'orthographic': {'xMagnitude': 2.0, 'yMagnitude': 1.0, 'nearPlane': 0.5, 'farPlane': 50.0, 'extrasJson': None}}]
        cameras = [
            {'name': 'cam0', 'perspective': {'verticalFieldOfViewRadians': 0.8, 'nearPlane': 0.1, 'farPlane': 100.0, 'aspectRatio': 1.5,
                                             'extras': {'lens': 'wide'}},
             'native': {'type': 'PERSP', 'lensMillimeters': VERSION_LENS_MM, 'nearPlane': 0.1 * VERSION_UNITS, 'farPlane': 100.0 * VERSION_UNITS,
                        'aspectRatio': 1.5},
             'extras': {'id': 7}},
            {'name': 'cam1', 'orthographic': {'xMagnitude': 2.0, 'yMagnitude': 1.0, 'nearPlane': 0.5, 'farPlane': 50.0},
             'native': {'type': 'ORTHO', 'orthographicScale': 2 * 1.0 * VERSION_UNITS, 'nearPlane': 0.5 * VERSION_UNITS,
                        'farPlane': 50.0 * VERSION_UNITS, 'aspectRatio': 2.0 / 1.0}}]

    dump_skins, skins = [], []
    if skinned:
        dump_skins = [{'name': 'skin', 'jointNodeIndices': [2, 3], 'inverseBindMatrices': [IDENTITY16, IDENTITY16], 'bindMode': 'InverseBind',
                       'skeletonRootNodeIndex': 0, 'extrasJson': None}]
        rest_low, rest_high = bound_rows([translated(0, 1, 0), translated(0, 1, 0.5)])
        helper_low, helper_high = bound_rows([IDENTITY16, IDENTITY16])
        bounds = {'skinIndex': 0, 'optionScale': 1.0, 'jointNodeIndices': [2, 3], 'restMinimum': rest_low, 'restMaximum': rest_high,
                  'helperMinimum': helper_low, 'helperMaximum': helper_high}
        if version >= 16:
            root = list(VERSION_ROOT)
            root[0] = 0.5 + 2.0 ** -24  # one Float32 step above the 0.5 root lane, inside the 1e-6 allowance
            bounds['evaluatedRoot'] = root
        if version >= 17:
            bounds['restChannels'] = [translated(0, 0.25, 0), translated(0, 0.25, 0.5)]
        skins = [{'name': 'skin', 'joints': [2, 3], 'inverseBinds': [IDENTITY16, IDENTITY16], 'bindMode': 'InverseBind',
                  'skeletonRoot': 0, 'staticBounds': bounds}]

    fidelity = []
    if version >= 13:
        for index in range(len(nodes)):
            fidelity.append({'target': {'kind': 'Node', 'index': index}, 'featureId': 'transform/world-composition', 'pending': False,
                             'outcome': 'Approximated', 'reasonCode': 'node-world-composition-bounded',
                             'description': 'synthetic hierarchy bound', 'boundsDomain': 'node world matrix component',
                             'boundsUnit': 'matrix-component', 'maximumError': 1e-6, 'observedError': 0.0})

    document = {'name': 'synthetic-v%d' % version, 'sourceFormat': 'gate1a.synthetic',
                'sourceIdentity': 'AssetReference { SourceId = %s, Path = synthetic.nif }' % VERSION_DUMP_SOURCE,
                'units': {'metersPerUnit': VERSION_UNITS, 'provenance': 'Authored', 'evidence': 'synthetic units'}, 'sourceBasis': None,
                'nodes': dump_nodes, 'scenes': [{'name': 'scene', 'rootNodeIndices': [0], 'extrasJson': None}], 'defaultSceneIndex': 0,
                'meshes': [{'name': 'mesh', 'primitives': [dump_primitive], 'morphWeights': None, 'extrasJson': None}],
                'materials': [dump_material], 'images': [], 'samplers': [], 'skins': dump_skins, 'animations': [],
                'cameras': dump_cameras, 'palettes': [{'name': 'warm', 'entries': 4}, {'name': 'cool', 'entries': 4}],
                'nativeStates': dump_states, 'layerSets': [], 'reflectedFaces': None, 'extrasJson': None}
    manifest = {'packageVersion': version, 'name': 'synthetic-v%d' % version, 'sourceFormat': 'gate1a.synthetic',
                'sourceIdentity': 'AssetReference { SourceId = %s, Path = synthetic.nif }' % VERSION_PACKAGE_SOURCE,
                'units': {'metersPerUnit': VERSION_UNITS, 'provenance': 'Authored', 'evidence': 'synthetic units', 'declared': True},
                'basis': {'handedness': 'Unknown', 'normalizedByReader': False, 'provenance': 'Unknown', 'declared': False},
                'root': {'matrix': VERSION_ROOT, 'scale': VERSION_UNITS, 'metersPerUnit': VERSION_UNITS, 'optionScale': 1.0, 'rotation': 'identity'},
                'layerSelection': {'mode': 'Default', 'ids': []}, 'defaultScene': 0, 'scenes': [{'name': 'scene', 'rootNodes': [0]}],
                'nodes': nodes, 'meshes': [{'name': 'mesh', 'primitives': [primitive]}], 'materials': [material], 'images': [],
                'samplers': [], 'skins': skins, 'layerSets': [], 'nativeStates': states, 'animationCount': 0, 'fidelity': fidelity,
                'evaluationVersion': 4 if version >= 13 else 2}
    if cameras:
        manifest['cameras'] = cameras
    return {'schemaVersion': 1, 'document': document}, manifest, entries


def write_package_entries(path, manifest, entries):
    """``manifest.json`` first, then the stream entries, every entry stored (the writer's layout)."""
    with zipfile.ZipFile(path, 'w', compression=zipfile.ZIP_STORED) as package:
        package.writestr('manifest.json', json.dumps(manifest))
        for name, data in entries:
            package.writestr(name, data)
    return path


def write_version_set(work_dir, version):
    """``dump.json`` and ``package-v<version>.zip`` of ``version_set_documents(version)`` into ``work_dir``; returns their
    paths and SHA-256s (``files``, ``sha256``) and the version."""
    os.makedirs(work_dir, exist_ok=True)
    envelope, manifest, entries = version_set_documents(version)
    dump_path = write_json(os.path.join(work_dir, 'dump.json'), envelope)
    package_path = write_package_entries(os.path.join(work_dir, 'package-v%d.zip' % version), manifest, entries)
    files = {'dump': dump_path, 'package': package_path}
    return {'version': version, 'dump': dump_path, 'package': package_path, 'files': files,
            'sha256': {key: sha256_file(value) for key, value in files.items()}}

# SPDX-License-Identifier: 0BSD
"""The hand-built Starfield ``.mesh`` set of gate 2: one stream and the dump and fidelity coverage a reader that follows
the plan would write for it.

Two uses, one implementation: ``starfield_hop_a.synthetic_control_exercise`` runs a hop-A control on this set when no
corpus sample reaches it (the same checks, mutation and verdict), and ``selfcheck_starfield_gate2.py`` exercises every
path of hop A on it. The document is written from the reader plan (``docs/design/cut2-starfield-mesh-reader-plan-
20260928.md`` sections 3 and 4) and the C# reader's documented shape, with the values taken from the cover tool's
decoder (``starfield_mesh_cover.py`` through ``starfield_mesh_probe.py``); it proves the controls and the plumbing, not
the decoder's numeric routes, which the expectations check pins against the checked-in cover expectations on the corpus.
``mesh_document`` also builds the document for REAL cover files (``selfcheck_starfield_gate2.py --corpus``).

The stream (``synthetic_mesh``, written by ``starfield_mesh_probe.write_mesh``): version 2, five vertices at scale 4 with
components where the legacy two-rounding route differs, UV0 halves, UV1 with one NaN half (so the raw UV1 stream and the
non-finite diagnostic appear), colors whose red and blue differ, normal W 1 with the meshlet tail, tangents on both W
codes plus one Dec4 zero sentinel, two bone and weight pairs per vertex, one LOD list, one meshlet and one cull record.
"""

import base64
import json
import os

import numpy as np

import gate2_common as common
import starfield_hop_a as hop
import starfield_mesh_probe as probe
from gate1a_common import sha256_bytes, sha256_file

NAME = '0123456789abcdef0123'
HALF_ONE = 0x3C00
HALF_HALF = 0x3800
HALF_NAN = 0x7E00


def synthetic_mesh():
    positions = [(20000, -10000, 0), (-10000, 20000, 0), (0, 0, 16383), (32767, 0, -32767), (100, 200, 300)]
    tangents = [probe.pack_dec4(1, 0, 0, 3), probe.pack_dec4(1, 0, 0, 0), probe.pack_dec4(0, 1, 0, 3),
                probe.pack_dec4(0, 0, 1, 0), hop.SENTINEL | (3 << 30)]
    return probe.write_mesh(
        2, [0, 1, 2, 0, 2, 3, 1, 3, 4], 4.0, positions,
        uv0=[(0, 0), (HALF_ONE, 0), (0, HALF_ONE), (HALF_ONE, HALF_ONE), (HALF_HALF, HALF_HALF)],
        uv1=[(0, 0), (HALF_NAN, 0), (HALF_HALF, HALF_ONE), (0, HALF_ONE), (HALF_ONE, 0)],
        colors=[(10, 20, 30, 255), (40, 50, 60, 128), (255, 0, 0, 255), (0, 0, 255, 255), (7, 7, 7, 7)],
        normals=[probe.pack_dec4(0, 0, 1, 1)] * 5, tangents=tangents,
        weights_per_vertex=2, weights=[(0, 65535), (1, 0), (2, 60000), (3, 5535), (0, 1), (0, 65534), (4, 32768), (5, 32767), (6, 65535), (6, 0)],
        lods=[[0, 1, 2]], meshlets=[(5, 0, 3, 0)], cull=[(0.5, 0.5, 0.5, 2.0, 2.0, 2.0)])


def b64(data):
    return base64.b64encode(data).decode('ascii')


def vertex_rows(source):
    m = source.mesh
    n = source.vertices
    normals = source.normals if source.normals is not None else np.zeros((n, 3), dtype=np.float32)
    uv = source.uv0 if source.uv0 is not None else np.zeros((n, 2), dtype=np.float32)
    return [{'position': [float(c) for c in source.positions[i]], 'normal': [float(c) for c in normals[i]], 'color': [1, 1, 1, 1],
             'texCoord': [float(c) for c in uv[i]]} for i in range(n)]


def primitive_row(source, name, indices, attributes):
    return {'name': name, 'vertices': vertex_rows(source), 'indices': [int(i) for i in indices], 'materialIndex': 0,
            'colorEncoding': 'FloatingPoint', 'normalMode': 'Vertex' if source.normals is not None else 'Flat', 'morphTargets': [],
            'skinInfluences': None,
            'tangents': {'values': source.tangents.tolist()} if source.tangents is not None else None,
            'additionalTextureCoordinates': [{'values': source.uv1.tolist()}] if source.uv1 is not None else [],
            'faces': None, 'pointIndices': None, 'attributes': attributes, 'primaryColorAttributeIndex': None, 'purpose': 'Render',
            'normalProvenance': {'kind': 'Authored' if source.normals is not None else 'Flat', 'ruleId': None}, 'extrasJson': None}


def attribute_rows(source):
    rows = []
    for name, component_type, components, normalized, data in source.streams:
        size = {'UInt8': 1, 'UInt16': 2}[component_type]
        rows.append({'name': name, 'semantic': 'synthetic', 'domain': 'Vertex', 'componentType': component_type, 'componentByteSize': size,
                     'components': components, 'count': source.vertices, 'byteStride': size * components, 'byteLength': len(data),
                     'normalized': normalized, 'colorSpace': 'Unknown' if name == 'starfield.color' else 'Unknown',
                     'colorSpaceProvenance': 'Unknown', 'colorSpaceEvidence': None, 'data': b64(data)})
    return rows


def native_row(kind, payload, target_kind='Document'):
    target = {'kind': target_kind, 'index': 0 if target_kind == 'Primitive' else None,
              'primitiveIndex': 0 if target_kind == 'Primitive' else None, 'morphTargetIndex': None}
    return {'target': target, 'kind': kind, 'version': 1, 'payloadJson': json.dumps(payload, separators=(',', ':')), 'sourceLocation': None,
            'hasRawContent': False, 'rawByteLength': 0, 'rawContent': None}


def float_json(value):
    value = np.float32(value)
    return float(value) if np.isfinite(value) else '0x%08X' % int(value.view(np.uint32))


def mesh_document(source):
    """The document of one stream (plan section 3), from a ``starfield_hop_a.MeshSource``."""
    m = source.mesh
    scale_bits = '0x%08X' % int(np.float32(m['scale']).view(np.uint32))
    header = {'version': m['version'], 'byteLength': len(source.data), 'sha256': source.sha256,
              'sections': [{'name': s['name'], 'offset': s['offset'], 'length': s['length'], 'count': s['count']} for s in source.sections],
              'indexCount': m['indexCount'], 'vertexCount': source.vertices, 'scale': float(np.float32(m['scale'])), 'scaleBits': scale_bits,
              'weightsPerVertex': m['weightsPerVertex'], 'lodIndexCounts': [len(lod) for lod in m['lods']], 'meshletTail': bool(m['tail']),
              'firstNormalW': int(m['normals'][0] >> 30) if m['normalsCount'] else None, 'normalW': source.w_counts('normals'),
              'tangentW': source.w_counts('tangents'), 'uv0NonFinite': source.nonfinite('uv0'), 'uv1NonFinite': source.nonfinite('uv1'),
              'unusedVertices': source.unused()}
    native = [native_row(hop.HEADER_KIND, header),
              native_row(hop.QUANTIZATION_KIND, {'scale': float(np.float32(m['scale'])), 'scaleBits': scale_bits,
                                                 'quantizedMaxAbs': int(np.abs(m['positions'].astype(np.int32)).max()), 'snorm': 32767},
                         'Primitive')]
    if m['tail'] and m['meshletCount']:
        payload = {'count': m['meshletCount'], 'recordsSha256': sha256_bytes(np.ascontiguousarray(m['meshlets'], dtype='<u4').tobytes())}
        for column, key in enumerate(('vertexCount', 'vertexOffset', 'triangleCount', 'triangleOffset')):
            payload[key] = [int(v) for v in m['meshlets'][:, column]]
        native.append(native_row(hop.MESHLETS_KIND, payload, 'Primitive'))
    if m['tail'] and m['cullCount']:
        native.append(native_row(hop.CULL_KIND, {'count': m['cullCount'],
                                                 'recordsSha256': sha256_bytes(np.ascontiguousarray(m['cull'], dtype='<f4').tobytes()),
                                                 'records': [[float_json(v) for v in record] for record in m['cull']]}, 'Primitive'))
    normals_by_w, tangents_by_w = source.sentinels('normals'), source.sentinels('tangents')
    if sum(normals_by_w) + sum(tangents_by_w):
        native.append(native_row(hop.SENTINELS_KIND, {'normalsByW': normals_by_w, 'tangentsByW': tangents_by_w}, 'Primitive'))
    attributes = attribute_rows(source)
    meshes = [{'name': source.name, 'primitives': [primitive_row(source, source.name, m['indices'], attributes)], 'morphWeights': None,
               'extrasJson': None}]
    nodes = [{'name': source.name, 'meshIndex': 0}]
    layers = []
    if m['lods']:
        layers.append({'id': 'lod0', 'label': 'LOD 0 (main index list)', 'members': [0], 'defaultOn': True, 'sourceKind': hop.LOD_SOURCE_KIND,
                       'exclusiveGroup': hop.LOD_GROUP})
    for k, lod in enumerate(m['lods'], start=1):
        name = '%s.lod%d' % (source.name, k)
        mesh_index = None
        if len(lod):
            mesh_index = len(meshes)
            meshes.append({'name': name, 'primitives': [primitive_row(source, source.name, lod, attributes)], 'morphWeights': None,
                           'extrasJson': None})
        nodes.append({'name': name, 'meshIndex': mesh_index})
        layers.append({'id': 'lod%d' % k, 'label': 'LOD %d' % k, 'members': [k], 'defaultOn': False, 'sourceKind': hop.LOD_SOURCE_KIND,
                       'exclusiveGroup': hop.LOD_GROUP})
    nodes = [{'name': n['name'], 'visible': True, 'localTransform': [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1],
              'localTrs': {'translation': [0, 0, 0], 'rotation': [0, 0, 0, 1], 'scale': [1, 1, 1]}, 'restPoseProvenance': None,
              'children': [], 'meshIndex': n['meshIndex'], 'skinIndex': None, 'cameraIndex': None, 'presentation': None, 'role': 'Transform',
              'billboard': None, 'morphWeights': None, 'extrasJson': None} for n in nodes]
    return {
        'sourceFormat': hop.MESH_FORMAT, 'name': source.name, 'sourceIdentity': source.name,
        'sourceProvenance': {'relativePath': source.name + '.mesh', 'sha256': source.sha256},
        'scenes': [{'name': source.name, 'rootNodeIndices': list(range(len(nodes))), 'extrasJson': None}],
        'nodes': nodes, 'meshes': meshes,
        'materials': [{'name': hop.PLACEHOLDER, 'baseColor': [1, 1, 1, 1], 'texture': None, 'alphaMode': 'Opaque', 'alphaCutoff': 0.5,
                       'doubleSided': False, 'unlit': False, 'lightingModel': 'MetallicRoughness', 'metallicFactor': 0, 'roughnessFactor': 1,
                       'extrasJson': None}],
        'images': [], 'samplers': [], 'animations': [], 'skins': [],
        'diagnostics': [{'code': code, 'message': {'kind': 'raw', 'value': 'synthetic', 'arguments': []}} for code in source.diagnostics()],
        'defaultSceneIndex': 0, 'extrasJson': None,
        'units': {'metersPerUnit': hop.METERS_PER_UNIT, 'provenance': 'Assumed', 'evidence': 'synthetic'},
        'sourceBasis': dict(hop.BASIS, right=None, normalizedByReader=False, evidence='synthetic'),
        'reflectedFaces': None, 'nativeStates': native, 'layerSets': layers, 'palettes': [], 'cameras': []}


def mesh_info(source):
    census = source.census()
    return {'schema': 'multitool.mesh-info/1', 'status': 'Succeeded',
            'coverage': {'total': len(census), 'typed': sum(1 for _, k in census if k == 'Typed'),
                         'nativeOnly': sum(1 for _, k in census if k == 'NativeOnly'), 'dropped': 0, 'evidence': 'synthetic census',
                         'elements': [{'identity': i, 'kind': 'starfield.mesh.section'} for i, _ in census],
                         'classifications': [{'elementIdentity': i, 'kind': k, 'reason': None if k == 'Typed' else 'no carrier in either writer'}
                                             for i, k in census]},
            'writers': [{'format': 'glb', 'failure': None, 'fidelity': {'rows': []}}]}


def write_set(work_dir):
    os.makedirs(work_dir, exist_ok=True)
    data = synthetic_mesh()
    path = common.write_bytes(os.path.join(work_dir, 'source', NAME + '.mesh'), data)
    source = hop.MeshSource(data, NAME)
    dump = common.write_json(os.path.join(work_dir, 'dump.json'), {'schemaVersion': 1, 'document': mesh_document(source)})
    fidelity = common.write_json(os.path.join(work_dir, 'fidelity.json'), mesh_info(source))
    return {'source': path, 'name': NAME, 'dump': dump, 'fidelity': fidelity,
            'sha256': {'source': sha256_file(path), 'dump': sha256_file(dump), 'fidelity': sha256_file(fidelity)},
            'files': {'source': path, 'dump': dump, 'fidelity': fidelity}}

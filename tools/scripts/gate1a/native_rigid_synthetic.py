# SPDX-License-Identifier: 0BSD
"""The hand-built native-rigid set: a 20.2.0.7 / user 11 / BS 34 little-endian NIF written byte by byte from nif.xml's
layouts (the same layouts ``nif_feature_probe.py`` walks), the exact dump a reader would emit for it, the GLB and the
Blender package (version 3) a correct writer would emit. Nothing here calls a writer: the expected output values are
derived from the source values by the rules ``native_rigid`` states (a matrix node stores float32(s R) and t, a TRS node
stores t, the quaternion of the stored rotation rounded to float32 and the uniform scale).

Hierarchy (block: document node):
    0 NiNode 'Root'        (doc 0) t (1, 2, 3), Rz(30 deg), s 1          children Arm, Bone, Skin
    1 NiNode 'Arm'         (doc 1) t (10, 0, 0), Rx(40 deg), s 1.5       children Hand
    2 NiTriShape 'Hand'    (doc 2) t (0, 5, 0), Ry(25 deg), s 0.75       data 3 (three vertices with normals)
    4 NiNode 'Bone'        (doc 3) t (0, 0, 7), Rz(-60 deg), s 1         children Bone2
    5 NiNode 'Bone2'       (doc 4) t (0, 3, 0), Rx(15 deg) + shear 3e-4, s 1 (E above 1e-5: a matrix node)
    6 NiTriShape 'Skin'    (doc 5) identity                             data 7, skin instance 8, property 10
    8 NiSkinInstance  data 9, partition 11, skeleton root 0, bones [4, 5]
    9 NiSkinData      overall identity, bones = the inverse rest worlds of Bone and Bone2 relative to the root, in float32
   10 BSShaderPPLightingProperty (the Bethesda shader property the verified skinned draw requires)
   11 NiSkinPartition one partition: 3 vertices, 2 bones, 2 weights per vertex (vertex 0 on Bone, 1 halfway, 2 on Bone2)

The Skin shape is therefore a Bethesda-drawn skinned shape (docs/formats/fnv-skinned-draw-20261008.md): an FO3/FNV
header, a Bethesda shader property and a skin partition. ``skin_shader`` and ``skin_partition`` drop the property link
or the partition link (the blocks stay in the file, unreferenced) to plant a shape whose draw is not established.
"""

import hashlib
import json
import math
import os
import struct

import numpy as np

import gate1a_synthetic
import native_rigid as nr

HEADER = b'Gamebryo File Format, Version 20.2.0.7\n'
VERSION, USER_VERSION, BS_VERSION = 0x14020007, 11, 34
NULL = 0xFFFFFFFF


def rot_x(deg):
    a = math.radians(deg)
    return np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])


def rot_y(deg):
    a = math.radians(deg)
    return np.array([[math.cos(a), 0, math.sin(a)], [0, 1, 0], [-math.sin(a), 0, math.cos(a)]])


def rot_z(deg):
    a = math.radians(deg)
    return np.array([[math.cos(a), -math.sin(a), 0], [math.sin(a), math.cos(a), 0], [0, 0, 1]])


SHEAR = np.array([[0, 3e-4, 0], [0, 0, 0], [0, 0, 0]])
LOCALS = {
    0: nr.Xf(rot_z(30), (1, 2, 3), 1.0),
    1: nr.Xf(rot_x(40), (10, 0, 0), 1.5),
    2: nr.Xf(rot_y(25), (0, 5, 0), 0.75),
    4: nr.Xf(rot_z(-60), (0, 0, 7), 1.0),
    5: nr.Xf(rot_x(15) + SHEAR, (0, 3, 0), 1.0),
    6: nr.Xf.identity(),
}
NAMES = {0: 'Root', 1: 'Arm', 2: 'Hand', 4: 'Bone', 5: 'Bone2', 6: 'Skin'}
CHILDREN = {0: [1, 4, 6], 1: [2], 4: [5], 5: [], 2: None, 6: None}
DOC_OF_BLOCK = {0: 0, 1: 1, 2: 2, 4: 3, 5: 4, 6: 5}
HAND_POSITIONS = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0]], dtype=np.float32)
HAND_NORMALS = np.array([[0, 0, 1], [0, 0, 1], [0.6, 0, 0.8]], dtype=np.float32)
SKIN_POSITIONS = np.array([[0, 0, 6], [0, 1, 8], [1, 0, 10]], dtype=np.float32)
SKIN_NORMALS = np.array([[0, 1, 0], [0, 1, 0], [0, 1, 0]], dtype=np.float32)
SKIN_JOINTS = np.array([[0, 1], [0, 1], [1, 0]], dtype=np.int32)          # palette slots, two influences per vertex
SKIN_WEIGHTS = np.array([[1.0, 0.0], [0.5, 0.5], [1.0, 0.0]], dtype=np.float32)
TYPES = ['NiNode', 'NiTriShape', 'NiTriShapeData', 'NiSkinInstance', 'NiSkinData', 'BSShaderPPLightingProperty',
         'NiSkinPartition']
BLOCK_TYPES = [0, 0, 1, 2, 0, 0, 1, 2, 3, 4, 5, 6]
SHADER_BLOCK, PARTITION_BLOCK = 10, 11


def rest_world(block, locals_map=None):
    """The exact world (float64 4x4) of a block at rest, through the hierarchy above."""
    locals_map = locals_map or LOCALS
    chain = []
    parents = {c: p for p, kids in CHILDREN.items() for c in (kids or [])}
    cursor = block
    while cursor is not None:
        chain.append(cursor)
        cursor = parents.get(cursor)
    world = np.eye(4)
    for b in reversed(chain):
        world = world @ locals_map[b].column4()
    return world


def bone_skin_transforms(locals_map=None):
    """NiSkinData bone transforms: the inverse of each bone's rest world (rigid part), stored as float32 R, t, s."""
    out = []
    for block in (4, 5):
        world = rest_world(block, locals_map)
        inverse = np.linalg.inv(world)
        linear = inverse[:3, :3]
        s = float(np.cbrt(abs(np.linalg.det(linear))))
        out.append(nr.Xf(linear / s, inverse[:3, 3], s))
    return out


def pack(fmt, *values):
    return struct.pack('<' + fmt, *values)


def av_object(name_index, local, flags=14, properties=()):
    return (pack('I', name_index) + pack('I', 0) + pack('I', NULL) + pack('I', flags)
            + pack('3f', *local.t.tolist()) + pack('9f', *local.R.reshape(9).tolist()) + pack('f', float(local.s))
            + pack('I', len(properties)) + b''.join(pack('I', p) for p in properties) + pack('I', NULL))


def ni_node(name_index, local, children, flags=14):
    return av_object(name_index, local, flags) + pack('I', len(children)) + b''.join(pack('I', c) for c in children) + pack('I', 0)


def tri_shape(name_index, local, data, skin, flags=14, properties=()):
    return (av_object(name_index, local, flags, properties) + pack('I', data) + pack('I', skin) + pack('I', 0) + pack('i', 0)
            + pack('B', 0))


def tri_shape_data(positions, normals):
    n = len(positions)
    out = pack('i', 0) + pack('H', n) + pack('B', 0) + pack('B', 0) + pack('B', 1)
    out += positions.astype('<f4').tobytes()
    out += pack('H', 0) + pack('B', 1) + normals.astype('<f4').tobytes()
    out += pack('3f', 0, 0, 0) + pack('f', 10.0) + pack('B', 0) + pack('H', 0) + pack('I', NULL)
    out += pack('H', 1) + pack('I', 3) + pack('B', 1) + pack('3H', 0, 1, 2) + pack('H', 0)
    return out


def skin_instance(data, root, bones, partition=NULL):
    return pack('I', data) + pack('I', partition) + pack('I', root) + pack('I', len(bones)) + b''.join(pack('I', b) for b in bones)


def pp_lighting_property():
    """BSShaderPPLightingProperty at 20.2.0.7 / BS 34 (nif.xml): NiObjectNET (no name, no extra data, no controller),
    shade flags, shader type 1 (default), both flag words, environment map scale, texture clamp mode, a null texture
    set, refraction strength and fire period (BS > 14), parallax passes and scale (BS > 24)."""
    return (pack('I', NULL) + pack('I', 0) + pack('I', NULL) + pack('H', 1) + pack('I', 1) + pack('I', 0x82000000)
            + pack('I', 1) + pack('f', 1.0) + pack('I', 3) + pack('I', NULL) + pack('f', 0.0) + pack('i', 0)
            + pack('f', 4.0) + pack('f', 1.0))


def skin_partition(joints, weights):
    """NiSkinPartition with one partition over every vertex (nif.xml SkinPartition at 20.2.0.7): counts, the bone list,
    the vertex map, the weights, no strips, the triangle and the partition-local bone indices."""
    count, lanes = weights.shape
    out = pack('I', 1) + pack('5H', count, 1, 2, 0, lanes) + pack('2H', 0, 1)
    out += pack('B', 1) + pack('%dH' % count, *range(count))
    out += pack('B', 1) + weights.astype('<f4').tobytes()
    out += pack('B', 1) + pack('3H', 0, 1, 2)
    out += pack('B', 1) + joints.astype('<u1').tobytes()
    return out


def skin_data(overall, bones):
    def transform(xf):
        return pack('9f', *xf.R.reshape(9).tolist()) + pack('3f', *xf.t.tolist()) + pack('f', float(xf.s))
    out = transform(overall) + pack('I', len(bones)) + pack('B', 0)
    for bone in bones:
        out += transform(bone) + pack('3f', 0, 0, 0) + pack('f', 1.0) + pack('H', 0)
    return out


def build_nif(locals_map=None, flags=None, skin_shader=True, skin_partition_link=True):
    """(bytes, block offsets, NiSkinData bones, name indices). ``locals_map`` replaces block locals, ``flags`` block
    flags; ``skin_shader`` / ``skin_partition_link`` False leave the Skin shape without its shader property link or its
    skin instance without its partition link."""
    locals_map = locals_map or LOCALS
    flags = {**{b: 14 for b in NAMES}, **(flags or {})}
    strings = [NAMES[b] for b in (0, 1, 2, 4, 5, 6)]
    name_index = {b: strings.index(NAMES[b]) for b in NAMES}
    bones = bone_skin_transforms(locals_map)
    blocks = [
        ni_node(name_index[0], locals_map[0], CHILDREN[0], flags[0]),
        ni_node(name_index[1], locals_map[1], CHILDREN[1], flags[1]),
        tri_shape(name_index[2], locals_map[2], 3, NULL, flags[2]),
        tri_shape_data(HAND_POSITIONS, HAND_NORMALS),
        ni_node(name_index[4], locals_map[4], CHILDREN[4], flags[4]),
        ni_node(name_index[5], locals_map[5], CHILDREN[5], flags[5]),
        tri_shape(name_index[6], locals_map[6], 7, 8, flags[6], (SHADER_BLOCK,) if skin_shader else ()),
        tri_shape_data(SKIN_POSITIONS, SKIN_NORMALS),
        skin_instance(9, 0, [4, 5], PARTITION_BLOCK if skin_partition_link else NULL),
        skin_data(nr.Xf.identity(), bones),
        pp_lighting_property(),
        skin_partition(SKIN_JOINTS, SKIN_WEIGHTS),
    ]
    head = HEADER + pack('I', VERSION) + pack('B', 1) + pack('I', USER_VERSION) + pack('I', len(blocks))
    head += pack('I', BS_VERSION) + b'\x01\x00' + b'\x01\x00' + b'\x01\x00'
    head += pack('H', len(TYPES)) + b''.join(pack('I', len(t)) + t.encode('latin-1') for t in TYPES)
    head += b''.join(pack('H', t) for t in BLOCK_TYPES)
    head += b''.join(pack('I', len(b)) for b in blocks)
    head += pack('I', len(strings)) + pack('I', max(len(s) for s in strings))
    head += b''.join(pack('I', len(s)) + s.encode('latin-1') for s in strings)
    head += pack('I', 0)
    offsets, position = [], len(head)
    for block in blocks:
        offsets.append(position)
        position += len(block)
    data = head + b''.join(blocks) + pack('I', 1) + pack('I', 0)
    return data, offsets, bones, name_index


def quaternion_of(R):
    """The unit quaternion (x, y, z, w) of a column-vector rotation, float64, rounded to float32."""
    m = np.asarray(R, dtype=np.float64)
    trace = m[0, 0] + m[1, 1] + m[2, 2]
    if trace > 0:
        s = math.sqrt(trace + 1.0) * 2
        w, x, y, z = 0.25 * s, (m[2, 1] - m[1, 2]) / s, (m[0, 2] - m[2, 0]) / s, (m[1, 0] - m[0, 1]) / s
    elif m[0, 0] > m[1, 1] and m[0, 0] > m[2, 2]:
        s = math.sqrt(1.0 + m[0, 0] - m[1, 1] - m[2, 2]) * 2
        w, x, y, z = (m[2, 1] - m[1, 2]) / s, 0.25 * s, (m[0, 1] + m[1, 0]) / s, (m[0, 2] + m[2, 0]) / s
    elif m[1, 1] > m[2, 2]:
        s = math.sqrt(1.0 + m[1, 1] - m[0, 0] - m[2, 2]) * 2
        w, x, y, z = (m[0, 2] - m[2, 0]) / s, (m[0, 1] + m[1, 0]) / s, 0.25 * s, (m[1, 2] + m[2, 1]) / s
    else:
        s = math.sqrt(1.0 + m[2, 2] - m[0, 0] - m[1, 1]) * 2
        w, x, y, z = (m[1, 0] - m[0, 1]) / s, (m[0, 2] + m[2, 0]) / s, (m[1, 2] + m[2, 1]) / s, 0.25 * s
    n = math.sqrt(x * x + y * y + z * z + w * w)
    return [float(np.float32(v / n)) for v in (x, y, z, w)]


def trs_of(local):
    det = local.determinant()
    sign = -1.0 if det < 0 else 1.0
    s = float(np.float32(-local.s)) if sign < 0 else float(local.s)
    return {'translation': [float(v) for v in local.t], 'rotation': quaternion_of(sign * local.R.astype(np.float64)),
            'scale': [s, s, s]}


def is_trs(local):
    return local.orthonormality_error() <= nr.TRS_ORTHONORMAL_TOLERANCE


def ibm_list(bone):
    return [float(v) for v in nr.expected_matrix_bits(bone)]


def documents(offsets, bones, name_index, locals_map=None):
    """(dump envelope, GLB JSON without buffers, package manifest without streams) for the set."""
    locals_map = locals_map or LOCALS
    doc_children = {0: [1, 3, 5], 1: [2], 3: [4]}
    block_of_doc = {d: b for b, d in DOC_OF_BLOCK.items()}
    blank = {'role': None, 'morphWeights': None, 'extrasJson': None, 'billboard': None, 'presentation': None, 'visible': True,
             'cameraIndex': None, 'restPoseProvenance': None}
    nodes, glb_nodes, package_nodes, states = [], [], [], []
    for doc in range(6):
        block = block_of_doc[doc]
        local = locals_map[block]
        matrix = [float(v) for v in nr.expected_matrix_bits(local)]
        node = dict(blank, name=NAMES[block], localTransform=matrix, localTrs=trs_of(local) if is_trs(local) else None,
                    children=doc_children.get(doc, []), meshIndex={2: 0, 5: 1}.get(doc), skinIndex=0 if doc == 5 else None)
        nodes.append(node)
        glb_node = {'name': NAMES[block]}
        if doc_children.get(doc):
            glb_node['children'] = list(doc_children[doc])
        if is_trs(local):
            glb_node.update(trs_of(local))
        else:
            glb_node['matrix'] = matrix
        if doc in (2, 5):
            glb_node['mesh'] = {2: 0, 5: 1}[doc]
        if doc == 5:
            glb_node['skin'] = 0
        glb_nodes.append(glb_node)
        package_node = {'name': NAMES[block], 'children': list(doc_children.get(doc, [])), 'localMatrix': matrix, 'role': 'Transform'}
        if doc:
            package_node['parent'] = [p for p, kids in doc_children.items() if doc in kids][0]
        if is_trs(local):
            package_node['trs'] = trs_of(local)
        if doc in (2, 5):
            package_node['mesh'] = {2: 0, 5: 1}[doc]
        if doc == 5:
            package_node['skin'] = 0
        package_nodes.append(package_node)
        states.append({'target': {'kind': 'Node', 'index': doc}, 'kind': 'bmt.nif.block', 'version': 1, 'payloadJson': json.dumps({
            'index': block, 'type': 'NiTriShape' if block in (2, 6) else 'NiNode', 'offset': offsets[block],
            'name': {'index': name_index[block], 'text': NAMES[block]}, 'node': {'occurrences': [doc]}})})
    states.append({'target': {'kind': 'Skin', 'index': 0}, 'kind': 'bmt.nif.skin', 'version': 1, 'payloadJson': json.dumps({
        'skinInstance': 8, 'skinData': 9, 'jointBlocks': [4, 5], 'skeletonRoot': {'block': 0, 'occurrence': 0}})})

    def vertices(positions, normals):
        return [{'position': [float(v) for v in p], 'normal': [float(v) for v in n], 'color': [1, 1, 1, 1], 'texCoord': [0, 0]}
                for p, n in zip(positions, normals)]

    meshes = [{'name': 'Hand', 'primitives': [{'name': 'Hand', 'vertices': vertices(HAND_POSITIONS, HAND_NORMALS), 'indices': [0, 1, 2],
                                               'materialIndex': None, 'purpose': 'Render', 'normalMode': 'Vertex'}]},
              {'name': 'Skin', 'primitives': [{'name': 'Skin', 'vertices': vertices(SKIN_POSITIONS, SKIN_NORMALS), 'indices': [0, 1, 2],
                                               'materialIndex': None, 'purpose': 'Render', 'normalMode': 'Vertex',
                                               'skinInfluences': {'influencesPerVertex': 2,
                                                                  'jointIndices': [int(j) for j in SKIN_JOINTS.reshape(-1)],
                                                                  'weights': [float(w) for w in SKIN_WEIGHTS.reshape(-1)]}}]}]
    skins = [{'name': 'Skin', 'jointNodeIndices': [3, 4], 'inverseBindMatrices': [ibm_list(b) for b in bones],
              'skeletonRootNodeIndex': 0, 'bindMode': 'InverseBind'}]
    document = {'sourceFormat': 'bmt.nif', 'name': 'native-rigid-synthetic', 'nodes': nodes, 'meshes': meshes, 'materials': [],
                'images': [], 'skins': skins, 'scenes': [{'name': 'scene', 'rootNodeIndices': [0]}], 'defaultSceneIndex': 0,
                'units': None, 'sourceBasis': None, 'animations': [], 'layerSets': [], 'nativeStates': states}
    glb_json = {'asset': {'version': '2.0'}, 'scene': 0, 'scenes': [{'nodes': [6]}],
                'nodes': glb_nodes + [{'name': 'multitool coordinates/0', 'children': [0], 'matrix': list(nr.IDENTITY16)}],
                'skins': [{'name': 'Skin', 'joints': [3, 4], 'skeleton': 0}]}
    manifest = {'packageVersion': 3, 'name': 'native-rigid-synthetic', 'nodes': package_nodes,
                'skins': [{'name': 'Skin', 'joints': [3, 4], 'inverseBinds': [ibm_list(b) for b in bones], 'bindMode': 'InverseBind'}]}
    return {'schemaVersion': 1, 'document': document}, glb_json, manifest


def build_glb(glb_json, bones=None):
    """Append POSITION/NORMAL accessors for both meshes and the inverse-bind accessor, then pack the GLB."""
    bin_chunk = bytearray()
    views, accessors = [], []

    def add(array, kind, dtype='<f4', component_type=5126):
        data = np.ascontiguousarray(array, dtype=dtype).tobytes()
        while len(bin_chunk) % 4:
            bin_chunk.append(0)
        views.append({'buffer': 0, 'byteOffset': len(bin_chunk), 'byteLength': len(data)})
        bin_chunk.extend(data)
        accessors.append({'bufferView': len(views) - 1, 'componentType': component_type, 'count': len(array), 'type': kind})
        return len(accessors) - 1

    meshes = []
    for name, positions, normals in (('Hand', HAND_POSITIONS, HAND_NORMALS), ('Skin', SKIN_POSITIONS, SKIN_NORMALS)):
        unit = (normals.astype(np.float64) / np.linalg.norm(normals.astype(np.float64), axis=1)[:, None]).astype(np.float32)
        attributes = {'POSITION': add(positions, 'VEC3'), 'NORMAL': add(unit, 'VEC3')}
        if name == 'Skin':
            # glTF JOINTS_0 / WEIGHTS_0: four lanes, the unused two at joint 0 with weight 0.
            joints4 = np.zeros((len(SKIN_JOINTS), 4), dtype=np.uint16)
            joints4[:, :2] = SKIN_JOINTS
            weights4 = np.zeros((len(SKIN_WEIGHTS), 4), dtype=np.float32)
            weights4[:, :2] = SKIN_WEIGHTS
            attributes['JOINTS_0'] = add(joints4, 'VEC4', '<u2', 5123)
            attributes['WEIGHTS_0'] = add(weights4, 'VEC4')
        meshes.append({'name': name, 'primitives': [{'attributes': attributes, 'extras': {'multitoolPrimitiveName': name}}]})
    if bones is None:
        bones = build_nif()[2]
    glb_json['skins'][0]['inverseBindMatrices'] = add(np.asarray([ibm_list(b) for b in bones], dtype=np.float32), 'MAT4')
    glb_json['meshes'] = meshes
    glb_json['accessors'] = accessors
    glb_json['bufferViews'] = views
    while len(bin_chunk) % 4:
        bin_chunk.append(0)
    glb_json['buffers'] = [{'byteLength': len(bin_chunk)}]
    text = json.dumps(glb_json).encode('utf-8')
    while len(text) % 4:
        text += b' '
    total = 12 + 8 + len(text) + 8 + len(bin_chunk)
    return (struct.pack('<4sII', b'glTF', 2, total) + struct.pack('<I4s', len(text), b'JSON') + text
            + struct.pack('<I4s', len(bin_chunk), b'BIN\x00') + bytes(bin_chunk))


def build_package(path, manifest, mutate_entries=None):
    entries = []
    meshes = []
    for index, (name, positions, normals) in enumerate((('Hand', HAND_POSITIONS, HAND_NORMALS), ('Skin', SKIN_POSITIONS, SKIN_NORMALS))):
        prefix = 'streams/mesh_%04d_prim_0000.' % index
        primitive = {
            'name': name, 'material': None, 'purpose': 'Render', 'normalMode': 'Smooth', 'vertexCount': 3, 'indexCount': 3,
            'position': gate1a_synthetic.package_stream(entries, prefix + 'position.bin', positions.tolist(), '<f4', 'Float32', 3),
            'normal': gate1a_synthetic.package_stream(entries, prefix + 'normal.bin', normals.tolist(), '<f4', 'Float32', 3),
            'indices': gate1a_synthetic.package_stream(entries, prefix + 'indices.bin', [0, 1, 2], '<i4', 'Int32', 1)}
        if name == 'Skin':
            primitive['influences'] = {
                'influencesPerVertex': 2,
                'joints': gate1a_synthetic.package_stream(entries, prefix + 'skin.joints.bin', SKIN_JOINTS.tolist(), '<i4', 'Int32', 2),
                'weights': gate1a_synthetic.package_stream(entries, prefix + 'skin.weights.bin', SKIN_WEIGHTS.tolist(), '<f4', 'Float32', 2)}
        meshes.append({'name': name, 'primitives': [primitive]})
    manifest = dict(manifest, meshes=meshes)
    if mutate_entries:
        mutate_entries(entries)
    return gate1a_synthetic.write_package_entries(path, manifest, entries)


def write_set(work_dir, mutate_glb=None, mutate_dump=None, mutate_package=None, locals_override=None, flags=None,
              mutate_package_entries=None, mutate_glb_bytes=None, skin_shader=True, skin_partition_link=True, platform=None):
    """Write source.nif, dump.json, model.glb and package.zip into ``work_dir``; return the hop-R sample dict.
    ``locals_override`` (block -> Xf) and ``flags`` (block -> flags) change the SOURCE, and the dump, GLB and package
    follow it as a correct writer would; the callbacks then edit the GLB JSON, the dump envelope, the package manifest,
    the package stream entries or the finished GLB bytes, which is how a test plants an output fault. ``skin_shader`` and
    ``skin_partition_link`` change the source (see the module notes); ``platform`` is the manifest's platform field."""
    os.makedirs(work_dir, exist_ok=True)
    locals_map = {**LOCALS, **(locals_override or {})}
    data, offsets, bones, name_index = build_nif(locals_map, flags, skin_shader, skin_partition_link)
    nif_path = os.path.join(work_dir, 'source.nif')
    with open(nif_path, 'wb') as stream:
        stream.write(data)
    envelope, glb_json, manifest = documents(offsets, bones, name_index, locals_map)
    if mutate_dump:
        mutate_dump(envelope)
    if mutate_glb:
        mutate_glb(glb_json)
    if mutate_package:
        mutate_package(manifest)
    dump_path = os.path.join(work_dir, 'dump.json')
    with open(dump_path, 'w', encoding='utf-8') as stream:
        json.dump(envelope, stream)
    glb_path = os.path.join(work_dir, 'model.glb')
    with open(glb_path, 'wb') as stream:
        glb_bytes = build_glb(glb_json, bones)
        stream.write(mutate_glb_bytes(glb_bytes) if mutate_glb_bytes else glb_bytes)
    package_path = build_package(os.path.join(work_dir, 'package.zip'), manifest, mutate_package_entries)
    return {'id': 'native-rigid-synthetic', 'source': nif_path, 'entry': 'source.nif', 'sha256': hashlib.sha256(data).hexdigest(),
            'dump': dump_path, 'glb': glb_path, 'package': package_path, 'layerSelection': 'Default', 'platform': platform}

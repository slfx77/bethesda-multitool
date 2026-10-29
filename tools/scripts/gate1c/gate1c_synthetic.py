# SPDX-License-Identifier: 0BSD
"""Hand-built XnGine records and the artifacts the gate-1c hops read, for the driver's synthetic control exercises,
the self-checks and the basis hop's production.

Records (written from the on-disk layouts the gate-1c probes restate, never from BMT's writers):

* ``static_record``: a v2.5 to v2.7 ``.3D`` record with 8- or 10-byte plane headers: the 64-byte header, the point and
  normal lists, the plane list (u8 count, u8 unknown, the u16 or u32 key, a 4-byte tail, then per corner an i32 point
  byte offset (divided by 3 on v2.5) and the STORED int16 u and v), the plane-data area (24 bytes per plane) and an
  optional object-data tail.
* ``stack_record``: a Redguard ``.3DC`` frame stack, narrow (int16 deltas from the keyframe, 4-byte normals, 12-byte
  plane data) or wide (int32 poses, 12-byte normals, 24-byte plane data), tiling exactly with an optional declared
  unaccounted region.
* ``basis_record``: the basis hop's synthetic Y-DOWN, CHIRAL record (``python gate1c_synthetic.py basis-record <file>``
  writes it for ``produce_gate1c.ps1``): a square pyramid whose apex lies at native (512, -2048, 256), at Y = -2048 (UP
  in the game, which stores Y down), pushed toward +X and toward +Z (into the screen), so it lies off BOTH symmetry
  planes of the base and no reflection maps the pyramid onto itself. The reader's proper output must put the apex
  highest, at +X and at -Z (the half turn about X takes native +Z to -Z); a mirror image puts it at +Z. Every face is
  stored with its native Newell normal pointing outward, as retail planes are.

The reader transliteration (``reader_document``) writes the exact dump the XnGine readers document for a record, rule
for rule from their C# (``XnGineModelGeometry.BuildPrimitive``, ``XnGineModelNativeState``, ``XnGineModelCoverage``,
``Redguard3DcModelPoses`` / ``Animation``): the proper half turn about X, ``Q = diag(1, -1, -1)`` (FALL.EXE, GAME.EXE and
RG.EXE display the native frame right-handed, 2026-10-06): positions ``(x, -y, -z)`` (later poses and deltas too),
normals ``(nx, -ny, -nz) / 256`` (zero and Flat on a stack), each negation applied to the float so a zero is -0.0;
face corners in STORED order ``(c0, c1, .., c(n-1))`` with vertex j carrying stored corner j, triangles ``(A, B, C)``
as the triangulation emits them (a repeated-point plane's faces too); the stored-UV and plane streams, the point
domain, the native rows and the coverage. The probes supply the parsed facts (points, corners, triangulation); the
LAYOUT is the reader's. A pristine set built here passes every gate-1c comparison, and each control's mutation of it
must be detected; that is what the self-checks and the synthetic exercises prove (the corpus run proves the reader).
"""

import base64
import hashlib
import json
import os
import struct
import sys
import zipfile

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import gate1c_common as common  # noqa: E402
import legacy_uv  # noqa: E402
import xngine_probe  # noqa: E402

F = np.float32


# --------------------------------------------------------------------------- records

def static_record(points, normals, planes, plane_header=8, tag=b'v2.7', h16=0, h20=0, radius=1000, object_data=b'',
                  plane_data=True):
    """One static record. ``planes``: dicts with ``corners`` [(point, u, v)], ``key``, optional ``unknown1`` and
    ``tail`` (4 bytes)."""
    point_list = 64
    normal_list = point_list + 12 * len(points)
    plane_list = normal_list + 12 * len(planes)
    body = bytearray()
    for plane in planes:
        corners = plane['corners']
        body += struct.pack('<BB', len(corners), plane.get('unknown1', 0))
        body += struct.pack('<I' if plane_header == 10 else '<H', plane['key'])
        body += plane.get('tail', b'\x00\x00\x00\x00')
        for point, u, v in corners:
            offset = point * 12 // 3 if tag == b'v2.5' else point * 12
            body += struct.pack('<ihh', offset, u, v)
    plane_data_offset = plane_list + len(body) if plane_data else 0
    data = bytes(range(24)) * len(planes) if plane_data else b''
    object_offset = plane_list + len(body) + len(data)
    header = struct.pack('<4siiIiiiiiIIIiiIi', tag, len(points), len(planes), radius, h16, h20, plane_data_offset,
                         object_offset, 1 if object_data else 0, 0, 0, 0, point_list, normal_list, 0, plane_list)
    record = bytearray(header)
    for p in points:
        record += struct.pack('<iii', *p)
    for n in normals:
        record += struct.pack('<iii', *n)
    record += body + data + object_data
    return bytes(record)


def stack_record(keyframe, poses, planes, wide=False, tag=b'v2.7', unaccounted=0):
    """A .3DC frame stack: ``keyframe`` the frame-0 points, ``poses`` the later frames' points (int triples; a narrow
    stack stores each as an int16 delta FROM THE KEYFRAME), ``planes`` as for ``static_record`` (8-byte headers)."""
    frames = 1 + len(poses)
    record_dwords = 4 if wide else 3
    frame_block = 64
    table = frame_block + 24
    plane_list = table + frames * record_dwords * 4
    body = bytearray()
    for plane in planes:
        body += struct.pack('<BBH', len(plane['corners']), plane.get('unknown1', 0), plane['key'])
        body += plane.get('tail', b'\x00\x00\x00\x00')
        for point, u, v in plane['corners']:
            body += struct.pack('<ihh', point * 12, u, v)
    cursor = plane_list + len(body)
    blocks = []
    records = []
    for f in range(frames):
        if f == 0:
            points = b''.join(struct.pack('<iii', *p) for p in keyframe)
        elif wide:
            points = b''.join(struct.pack('<iii', *p) for p in poses[f - 1])
        else:
            points = b''.join(struct.pack('<hhh', p[0] - k[0], p[1] - k[1], p[2] - k[2]) for p, k in zip(poses[f - 1], keyframe))
        normals = bytes((f * 7 + i) & 0xFF for i in range(len(planes) * (12 if wide else 4)))
        # Literal zero gradients have the independently specified solution (0, 0).
        # Raw corner slots remain nonzero so decoded-versus-stored controls are distinct.
        plane_data = bytes(len(planes) * (24 if wide else 12))
        record = [cursor, cursor + len(points), cursor + len(points) + len(normals)]
        if wide:
            record.append(1000 + f)
        records.append(record)
        blocks.append(points + normals + plane_data)
        cursor += len(points) + len(normals) + len(plane_data)
    # Header +24/+48/+52 are frame 1's blocks on a wide stack (as on the 37 retail wide files); a narrow stack points them
    # at frame 0's, so the static walk the probe also runs finds lists that fit.
    frame_one = records[1] if frames > 1 and wide else records[0]
    header = struct.pack('<4siiIiiiiiIIIiiIi', tag, len(keyframe), len(planes), 1000, frames, frame_block, frame_one[2],
                         0, 0, 0, 0, 1, frame_one[0], frame_one[1], 0, plane_list)
    record = bytearray(header)
    record += struct.pack('<iiiiii', table, len(body), unaccounted, 0x4012 if wide else 0x2011, 11, 13)
    for r in records:
        record += struct.pack('<%di' % len(r), *r)
    record += body
    for block in blocks:
        record += block
    record += bytes(unaccounted)
    return bytes(record)


def newell(points):
    return xngine_probe.newell(points)


def outward_normal(points, centroid):
    """A 256-length authored normal along the native Newell normal, which must point away from ``centroid``."""
    n = np.array(newell(points), dtype=np.float64)
    face = np.mean(np.array(points, dtype=np.float64), axis=0)
    if np.dot(n, face - centroid) <= 0:
        raise ValueError('the stored corner order does not face outward')
    n = n / np.linalg.norm(n) * 256.0
    return tuple(int(round(v)) for v in n)


# The apex sits off both symmetry planes of the base (x = 0 and z = 0) and off its diagonals, so the pyramid is chiral:
# its five points have five distinct distance signatures, which is what lets hop basis register an artifact against them.
BASIS_POINTS = [(-1024, 0, -1024), (1024, 0, -1024), (1024, 0, 1024), (-1024, 0, 1024), (512, -2048, 256)]
BASIS_APEX = 4
# Each face stored so its native Newell normal points outward (base: +Y native, away from the apex at -Y).
BASIS_FACES = [[3, 2, 1, 0], [1, 4, 0], [2, 4, 1], [3, 4, 2], [0, 4, 3]]


def basis_record(points=None):
    """The basis hop's Y-down chiral pyramid (see the module docstring): one key (set 1, record 2: a solid swatch key).
    ``points`` replaces ``BASIS_POINTS`` for a self-check's variant (the retired z-symmetric apex); the faces must still
    face outward."""
    points = list(BASIS_POINTS if points is None else points)
    centroid = np.mean(np.array(points, dtype=np.float64), axis=0)
    planes, normals = [], []
    for face in BASIS_FACES:
        corners = [points[i] for i in face]
        normals.append(outward_normal(corners, centroid))
        planes.append({'corners': [(i, 0, 0) for i in face], 'key': (1 << 7) | 2})
    return static_record(points, normals, planes)


# --------------------------------------------------------------------------- the reader transliteration

def f32(value):
    return float(F(value))


def neg(value):
    return float(-F(value))


def b64(data):
    return base64.b64encode(data).decode('ascii')


def int16_bytes(values):
    return b''.join(struct.pack('<h', v) for v in values)


def int32_bytes(values):
    return b''.join(struct.pack('<i', v) for v in values)


def reference_uvs(points, corners, unfold):
    """XnGineUvRule.Compute, restated (the legacy rule's arithmetic with the READER's unfold decision): the derived (u, v)
    per stored corner, whether the fit was degenerate and how many values the unfold changed."""
    raw = [(c[1], c[2]) for c in corners]
    unfolded = 0
    if unfold:
        for q in range(min(3, len(raw))):
            u, v = legacy_uv.unpack_uv(raw[q][0]), legacy_uv.unpack_uv(raw[q][1])
            unfolded += (u != raw[q][0]) + (v != raw[q][1])
            raw[q] = (u, v)
    if len(raw) < 3:
        return raw, False, unfolded
    if len(raw) == 3:
        second = (raw[1][0] + raw[0][0], raw[1][1] + raw[0][1])
        third = (raw[2][0] + second[0], raw[2][1] + second[1])
        return [raw[0], second, third], False, unfolded
    fitted = legacy_uv.fit_uvs(points, raw)
    return (raw, True, unfolded) if fitted is None else (fitted, False, unfolded)


def material_name(key, plane_header):
    return common.material_name(key, plane_header)


def build_primitives(points, normals, planes, triangulations, keys, sizes, domain, plane_header, poses=None, wide=False,
                     rules=None):
    """XnGineModelGeometry.BuildPrimitive for every key (see the module docstring). ``planes`` are probe-shaped dicts
    (index, count, key, corners), ``triangulations`` per plane {'triangles', 'omitted'}, ``poses`` the later poses of a
    stack (None for a static mesh). Vertex j of a plane carries its stored corner j. Returns (primitives, repeated-point
    entries)."""
    primitives, repeated = [], []
    for material, key in enumerate(keys):
        width, height = sizes[material]
        scale_u, scale_v = F(1) / F(width), F(1) / F(height)
        vertices, point_values, indices, face_sizes, face_corners, stored_uv, ordinals = [], [], [], [], [], [], []
        for k, plane in enumerate(planes):
            if triangulations[k]['omitted'] or plane['key'] != key:
                continue
            count = plane['count']
            first = len(vertices)
            corners = plane['corners']
            if poses is not None:
                normal = [0.0, 0.0, 0.0]
            else:
                n = normals[k]
                normal = [float(F(n[0]) / F(256)), float(-F(n[1]) / F(256)), float(-F(n[2]) / F(256))]
            rule = rules[k]
            for q in range(count):
                point = points[corners[q][0]]
                u, v = rule[q]
                vertices.append({'position': [f32(point[0]), neg(point[1]), neg(point[2])], 'normal': normal,
                                 'color': [1.0, 1.0, 1.0, 1.0],
                                 'texCoord': [float(F(F(u) / F(16)) * scale_u), float(F(F(v) / F(16)) * scale_v)]})
                point_values.append(corners[q][0])
            triangles = triangulations[k]['triangles']
            point_list = [c[0] for c in corners]
            if len(set(point_list)) < len(point_list):
                written = [t for t in triangles if len({point_list[t[0]], point_list[t[1]], point_list[t[2]]}) == 3]
                left = [t for t in triangles if len({point_list[t[0]], point_list[t[1]], point_list[t[2]]}) < 3]
                for t in written:
                    for corner in t:
                        face_corners.append(first + corner)
                        stored_uv += [corners[corner][1], corners[corner][2]]
                    face_sizes.append(3)
                    ordinals.append(k)
                repeated.append({'ordinal': k, 'primitive': material, 'firstVertex': first, 'points': point_list,
                                 'u': [c[1] for c in corners], 'v': [c[2] for c in corners],
                                 'faces': [list(t) for t in written], 'leftOut': [list(t) for t in left]})
            else:
                for q in range(count):
                    face_corners.append(first + q)
                    stored_uv += [corners[q][1], corners[q][2]]
                face_sizes.append(count)
                ordinals.append(k)
            for t in triangles:
                indices += [first + t[0], first + t[1], first + t[2]]
        targets = []
        if poses is not None:
            keyframe = points
            for f, pose in enumerate(poses, 1):
                values = []
                for point in point_values:
                    if wide:
                        p = pose[point]
                    else:
                        p = (pose[point][0] - keyframe[point][0], pose[point][1] - keyframe[point][1], pose[point][2] - keyframe[point][2])
                    values.append([f32(p[0]), neg(p[1]), neg(p[2])])
                name = 'pose %03d' % f
                targets.append({'name': name, 'positionDeltas': [] if wide else values, 'absolutePositions': values if wide else None,
                                'normalDeltas': None, 'tangentDeltas': None})
        primitives.append({
            'name': material_name(key, plane_header), 'vertices': vertices, 'indices': indices, 'materialIndex': material,
            'colorEncoding': 'FloatingPoint', 'normalMode': 'Flat' if poses is not None else 'Vertex', 'morphTargets': targets,
            'skinInfluences': None, 'tangents': None, 'additionalTextureCoordinates': [],
            'faces': {'faceSizes': face_sizes, 'cornerIndices': face_corners, 'faceCount': len(face_sizes), 'cornerCount': len(face_corners)},
            'pointIndices': {'pointCount': len(points), 'values': point_values, 'sourceDomainId': domain},
            'attributes': [
                {'name': common.UV_ATTRIBUTE, 'semantic': 'xngine.texel16', 'domain': 'FaceCorner', 'componentType': 'Int16',
                 'componentByteSize': 2, 'components': 2, 'count': len(face_corners), 'byteStride': 4,
                 'byteLength': 2 * len(stored_uv), 'normalized': False, 'colorSpace': None, 'data': b64(int16_bytes(stored_uv))},
                {'name': common.PLANE_ATTRIBUTE, 'semantic': 'xngine.plane-ordinal', 'domain': 'Face', 'componentType': 'Int32',
                 'componentByteSize': 4, 'components': 1, 'count': len(ordinals), 'byteStride': 4,
                 'byteLength': 4 * len(ordinals), 'normalized': False, 'colorSpace': None, 'data': b64(int32_bytes(ordinals))}],
            'primaryColorAttributeIndex': None, 'purpose': 'Render',
            'normalProvenance': {'kind': 'Flat' if poses is not None else 'Authored'}, 'extrasJson': None})
    return primitives, repeated


def native(target_kind, kind, payload, index=None, raw=None):
    row = {'target': {'kind': target_kind, 'index': index, 'primitiveIndex': None, 'morphTargetIndex': None}, 'kind': kind,
           'version': 1, 'payloadJson': json.dumps(payload), 'sourceLocation': None,
           'hasRawContent': raw is not None, 'rawByteLength': len(raw) if raw is not None else 0,
           'rawContent': b64(raw) if raw is not None else None}
    return row


def unit_row(game):
    return {'metersPerUnit': common.METERS_PER_UNIT.get(game, 1.0), 'provenance': 'Assumed', 'evidence': 'synthetic'}


# The reader's declaration under the half turn about X (owner defaults of 2026-10-06): up +Y, forward +Z (Shared's
# billboard derivation needs it), right +X, right-handed, normalized by the reader, ReverseEngineered (FALL.EXE, GAME.EXE
# and RG.EXE). The hops check up, forward, handedness and the normalization; the chirality itself only the geometry shows.
BASIS = {'up': [0, 1, 0], 'forward': [0, 0, 1], 'right': [1, 0, 0], 'handedness': 'RightHanded', 'normalizedByReader': True,
         'provenance': 'ReverseEngineered', 'evidence': 'synthetic'}


def domain_id(sample, offset):
    kind = sample.get('containerKind')
    if kind in common.CONTAINER_KIND_NAMES:
        return 'xngine.points:%s:%s#%d:%s@%d' % (common.CONTAINER_KIND_NAMES[kind], os.path.basename(sample['source']),
                                                 int(sample['index']), sample['entry'], offset)
    return 'xngine.points:synthetic-source:%s@%d' % (os.path.basename(sample.get('source') or 'RECORD.3D'), offset)


def texture_view(texture_rows, keys, game, stack):
    """Per key: (texel size, material dict, image index or None); plus the dump images and palettes."""
    sizes, materials = [], []
    resolutions = texture_rows['resolutions'] if texture_rows else []
    for i, key in enumerate(keys):
        resolution = resolutions[i] if i < len(resolutions) else {'kind': 'missing', 'material': None}
        sizes.append(common.expected_texture_size(resolution, game, stack))
        base = [1.0, 1.0, 1.0, 1.0]
        texture = None
        if resolution['kind'] == 'image':
            # XnGineModelMaterials.Build binds SceneTextureBinding(image, 0): the document's one sampler (Repeat).
            texture = {'imageIndex': resolution['image'], 'texCoord': 0, 'samplerIndex': 0}
        elif resolution['kind'] == 'solid':
            base = [common.srgb_to_linear(v) for v in resolution['rgb8']] + [1.0]
        materials.append({'name': resolution.get('material'), 'baseColor': base, 'texture': texture, 'alphaMode': 'Opaque',
                          'alphaCutoff': 0.5, 'doubleSided': True, 'unlit': False, 'metallicFactor': 0.0, 'roughnessFactor': 1.0,
                          'renderState': None, 'resolution': {'image': 'Image', 'solid': 'Solid', 'untextured': 'Untextured'}.get(resolution['kind'], 'Missing')})
    images, palettes = [], []
    for row in (texture_rows or {}).get('images') or []:
        with open(row['path'], 'rb') as handle:
            companion = handle.read()
        if row['container'] == 'TEXTURE.nnn':
            original = companion[row['original']['offset']:row['original']['offset'] + row['original']['length']]
        else:
            import texture_probe
            _, by_stem = texture_probe.bsi_archive_entries(companion)
            original = texture_probe.bsi_entry_bytes(companion, by_stem[row['companion'].upper()[:-4]])
        derivation = {'recipe': 'bmt.xngine.frame0', 'reason': 'frame 0 only', 'payload': None} if row['frame0_derivation'] else None
        images.append({'name': row['material'], 'byteLength': 0, 'legacyContent': '', 'mipLevels': [], 'extrasJson': None,
                       'source': {'container': row['container'], 'descriptor': {'width': row['width'], 'height': row['height'],
                                                                                'channels': 'Indexed', 'bitsPerPixel': 8},
                                  'original': {'container': row['container'], 'byteLength': len(original),
                                               'sha256': hashlib.sha256(original).hexdigest(), 'content': b64(original)},
                                  'location': {'byteOffset': row['original']['offset'], 'byteLength': row['original']['length']},
                                  'standardPayload': None, 'displayTransforms': [], 'derivation': derivation,
                                  'origin': 'SourceReference', 'missingReason': None, 'paletteIndex': row['palette']}})
    for row in (texture_rows or {}).get('palettes') or []:
        plte = row['plte']
        palettes.append({'name': row['file'], 'encoding': {'rgb8': 'Rgb8', 'x555': 'X555', 'vga6': 'Vga6'}[row['encoding']], 'container': row['container'],
                         'entries': [{'r': plte[i * 3], 'g': plte[i * 3 + 1], 'b': plte[i * 3 + 2], 'a': 255} for i in range(len(plte) // 3)],
                         'transparentIndices': [], 'auxiliaryTables': [{'name': t['name'], 'sha256': t['sha256']} for t in row['tables']],
                         'hasOriginalContent': True, 'originalSha256': row['sha256']})
    return sizes, materials, images, palettes


def static_document(payload, sample, texture_rows=None):
    """The XnGine .3D reader's exact dump of one record (see the module docstring), as the dump envelope."""
    plane_header = int(sample.get('planeHeader') or 8)
    probe = __import__('xngine_probe_json').extract(payload, plane_header)
    header = probe['header']
    points, normals = probe['points'], probe['normals']
    planes = probe['planes']
    game = sample.get('game')
    unfold = game == 'Daggerfall' and sample.get('containerKind') == 'arch3d-bsa' and int(sample['entry']) < common.PACKED_UV_LIMIT
    triangulations = [{'triangles': [tuple(t) for t in p['triangles']], 'omitted': p['no_triangle']} for p in planes]
    rules, unfolded, degenerate = [], 0, 0
    for p in planes:
        values, fit_degenerate, changed = reference_uvs([points[c[0]] for c in p['corners']], p['corners'], unfold)
        rules.append(values)
        unfolded += changed
        degenerate += fit_degenerate
    emptied = set(probe['emptied_keys'])
    keys = [k for k in probe['texture_keys_first_use'] if k not in emptied]
    domain = domain_id(sample, header['point_list_offset'])
    sizes, materials, images, palettes = texture_view(texture_rows, keys, game, False)
    primitives, repeated = build_primitives(points, normals, planes, triangulations, keys, sizes, domain, plane_header, rules=rules)
    rows = [native('Document', common.HEADER_KIND, {
        'tag': header['tag'], 'pointCount': header['point_count'], 'planeCount': header['plane_count'], 'radius': header['radius'],
        'plus16': header['h16'], 'plus20': header['h20'], 'planeDataOffset': header['plane_data_offset'],
        'objectDataOffset': header['object_data_offset'], 'objectDataCount': header['object_data_count'], 'plus36': header['h36'],
        'plus40': header['h40'], 'plus44': header['h44'], 'pointListOffset': header['point_list_offset'],
        'normalListOffset': header['normal_list_offset'], 'plus56': header['h56'], 'planeListOffset': header['plane_list_offset'],
        'planeListEnd': probe['plane_list_end'], 'recordLength': len(payload), 'sha256': probe['payload_sha256'],
        'objectId': int(sample['entry']) if sample.get('containerKind') == 'arch3d-bsa' else None,
        'layout': 'Battlespire' if plane_header == 10 else 'Daggerfall', 'planeHeaderLength': plane_header,
        'uvHandling': 'Stored', 'game': game, 'gameStep': 'Synthetic', 'gameEvidence': 'synthetic'})]
    starts = []
    position = header['plane_list_offset']
    for p in planes:
        starts.append(position)
        position += plane_header + 8 * p['count']
    rows.append(native('Mesh', common.PLANES_KIND, {'count': len(planes), 'planes': [
        {'ordinal': p['index'], 'pointCount': p['count'], 'unknown1': p['unknown1'], 'textureKey': p['key'],
         'textureArchive': 0, 'textureRecord': 0, 'headerTail': payload[s + 4:s + plane_header].hex()} for p, s in zip(planes, starts)]},
        index=0))
    if probe['no_triangle_planes']:
        omitted = []
        for p in planes:
            if not p['no_triangle']:
                continue
            corner_points = [points[c[0]] for c in p['corners']]
            omitted.append({'ordinal': p['index'], 'textureKey': p['key'], 'reasonCode': hop_reason(corner_points, p),
                            'keptCorners': hop_kept(corner_points), 'referenceTriangles': len(p['reference_stream']),
                            'points': [c[0] for c in p['corners']], 'u': [c[1] for c in p['corners']], 'v': [c[2] for c in p['corners']],
                            'normal': list(normals[p['index']])})
        rows.append(native('Mesh', common.OMITTED_KIND, {'planes': omitted, 'omittedTextureKeys': [
            {'textureKey': k, 'material': material_name(k, plane_header)} for k in probe['texture_keys_first_use'] if k in emptied]}, index=0))
    named = {c[0] for p in planes if not p['no_triangle'] for c in p['corners']}
    unreferenced = [i for i in range(len(points)) if i not in named]
    if unreferenced:
        rows.append(native('Mesh', common.UNREFERENCED_KIND, {'count': len(unreferenced), 'points': [
            {'point': i, 'position': list(points[i])} for i in unreferenced]}, index=0))
    if probe['plane_data'] is not None:
        rows.append(native('Mesh', common.PLANE_DATA_KIND, {'start': probe['plane_data']['offset'], 'sha256': probe['plane_data']['sha256']}, index=0))
    totals = probe['totals']
    drawn = [p for p in planes if not p['no_triangle']]
    rows.append(native('Document', common.UV_RULE_KIND, {
        'unfoldApplied': unfold, 'unfoldedValues': unfolded, 'degenerateFits': degenerate,
        'textureSizes': [{'primitive': i, 'textureKey': k, 'width': sizes[i][0], 'height': sizes[i][1]} for i, k in enumerate(keys)],
        'referenceTriangles': totals['reference_triangles'], 'triangles': totals['triangles'], 'zeroAreaTriangles': totals['zero_area'],
        'omittedZeroAreaTriangles': totals['omitted_zero_area'], 'foldedTriangles': totals['folded'],
        'omittedPlanes': len(probe['no_triangle_planes']), 'omittedTextureKeys': len(emptied),
        'collinearCornersDropped': sum(p['count'] - p['kept_corner_count'] for p in drawn if p['count'] > 3),
        'repeatedPointPlanes': len(repeated), 'repeatedPointPlaneOrdinals': [r['ordinal'] for r in repeated],
        'repeatedPointPlaneCorners': repeated}))
    if sample.get('containerKind') in common.CONTAINER_KIND_NAMES:
        rows.append(native('Document', common.CONTAINER_KIND, {
            'kind': common.CONTAINER_KIND_NAMES[sample['containerKind']], 'container': os.path.basename(sample['source']),
            'entryName': sample['entry'], 'entryIndex': sample['index'], 'compressed': sample.get('storedSha256') is not None,
            'storedSha256': sample.get('storedSha256'), 'segmentType': sample.get('segmentType')}))
    for i, material in enumerate(materials):
        rows.append(native('Material', common.MATERIAL_KIND, {'resolution': material.pop('resolution')}, index=i))
    diagnostics = []
    if header['h16'] != 0:
        diagnostics.append({'code': 'bmt.xngine.static-header-plus16', 'message': {'kind': 'raw', 'value': 'synthetic'}})
    return envelope('bmt.xngine.3d', sample, probe['payload_sha256'], primitives, materials, images, palettes, rows, diagnostics,
                    game, [])


def hop_reason(points, plane):
    import hop_a6
    return hop_a6.omission_reason(points, plane)


def hop_kept(points):
    import hop_a6
    return hop_a6.expected_kept(points)


def envelope(source_format, sample, sha, primitives, materials, images, palettes, rows, diagnostics, game, animations):
    name = os.path.splitext(os.path.basename(sample.get('entry') or 'record'))[0]
    return {'schemaVersion': 1, 'document': {
        'sourceFormat': source_format, 'name': name, 'sourceIdentity': 'synthetic', 'sourceProvenance': {'path': name, 'sha256': sha},
        'scenes': [{'name': name, 'rootNodes': [0]}], 'nodes': [{'name': name, 'localTransform': [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1],
                                                                 'meshIndex': 0, 'children': []}],
        'meshes': [{'name': name, 'primitives': primitives, 'morphWeights': None}], 'materials': materials, 'images': images,
        'samplers': [{'name': 'sampler'}] if images else [], 'animations': animations, 'skins': [], 'diagnostics': diagnostics,
        'defaultSceneIndex': 0, 'extrasJson': None, 'units': unit_row(game), 'sourceBasis': BASIS, 'reflectedFaces': None,
        'nativeStates': rows, 'layerSets': [], 'palettes': palettes, 'cameras': []}}


def stack_document(payload, sample, texture_rows=None):
    """The Redguard .3DC reader's exact dump of one frame stack, as the dump envelope."""
    import rg3dc_probe
    import rg3dc_probe_json
    probe = rg3dc_probe_json.extract(payload, decode_uv=True)
    parsed = rg3dc_probe.parse(payload)
    keyframe = [tuple(p) for p in probe['keyframe']]
    poses = [[tuple(p) for p in pose] for pose in parsed['poses'][1:]]
    planes = probe['decoded_planes']
    triangulations = [{'triangles': [tuple(t) for t in p['triangles']], 'omitted': not p['triangles']} for p in planes]
    rules = [reference_uvs([keyframe[c[0]] for c in p['corners']], p['corners'], False)[0] for p in planes]
    keys = list(dict.fromkeys(p['key'] for p in planes if p['triangles']))
    domain = domain_id(sample, probe['table'][0][0])
    sizes, materials, images, palettes = texture_view(texture_rows, keys, 'Redguard', True)
    wide = probe['absolute_targets']
    primitives, repeated = build_primitives(keyframe, None, planes, triangulations, keys, sizes, domain, 8, poses=poses, wide=wide,
                                            rules=rules)
    header = probe['header']
    frames = probe['frame_count']
    rows = [native('Document', common.STACK_HEADER_KIND, {
        'tag': probe['tag'], 'pointCount': probe['point_count'], 'planeCount': probe['plane_count'], 'radius': header['radius'],
        'frameCount': frames, 'plus44': header['h44'], 'planeListOffset': header['plane_list_offset'], 'planeListEnd': probe['plane_list_end'],
        'recordLength': len(payload), 'sha256': probe['payload_sha256'], 'width': probe['width'], 'frameRecordDwords': probe['record_dwords'],
        'game': 'Redguard', 'gameEvidence': 'synthetic'}),
        native('Document', common.STACK_PREAMBLE_KIND, {'dwords': probe['preamble'], 'frameTableOffset': probe['preamble'][0],
            'cellIndexLength': probe['preamble'][2], 'fields': {
                'planeListLength': probe['preamble'][1], 'flags': probe['flags'], 'narrow': probe['width'] == 'narrow',
                'rangeClass': probe['flags'] & 0xf000, 'keyFrame': probe['key_frame'],
                'keyFrameApplied': probe['key_frame_applied'], 'storedMaximum': probe['preamble'][4],
                'compressedByte': (probe['preamble'][5] >> 16) & 255, 'deltaShift': probe['delta_shift'],
                'lowWord5': probe['preamble'][5] & 0xffff}}),
        native('Mesh', common.PLANES_KIND, {'count': len(planes), 'planes': [
            {'ordinal': p['index'], 'pointCount': p['count'], 'unknown1': p['unknown1'], 'textureKey': p['key'], 'headerTail': p['tail']}
            for p in planes]}, index=0),
        native('Mesh', common.STACK_FRAMES_KIND, {'frames': [
            {'frame': f, 'pointOffset': r[0], 'normalOffset': r[1], 'planeDataOffset': r[2], 'fourthDword': r[3] if len(r) == 4 else None,
             'normalsSha256': probe['normals_sha256'][f], 'planeDataSha256': probe['plane_data_sha256'][f]} for f, r in enumerate(probe['table'])]},
            index=0)]
    if probe['unreferenced_poses']:
        points = []
        for entry in probe['unreferenced_poses']:
            stored = []
            for frame, record in enumerate(probe['table']):
                absolute = probe['width'] == 'wide' or frame == probe['key_frame_applied']
                size, encoding = (12, '<iii') if absolute else (6, '<hhh')
                stored.append(list(struct.unpack_from(encoding, payload, record[0] + size * entry['point'])))
            points.append({'point': entry['point'], 'keyframe': stored[0], 'later': stored[1:]})
        rows.append(native('Mesh', common.STACK_UNREFERENCED_KIND, {
            'count': len(points), 'points': points, 'sha256': probe['unreferenced_sha256']}, index=0))
    if probe['gap'] is not None:
        cell_index = probe['cell_index']
        cells = cell_index.get('cells', [])
        rows.append(native('Document', common.STACK_CELL_INDEX_KIND, {
            'start': probe['gap'][0], 'length': probe['gap'][1], 'declaredLength': probe['unaccounted'],
            'headerOffset': probe['header']['object_data_offset'], 'decoded': cell_index['decoded'],
            'sha256': probe['cell_index_sha256'], 'declaredCount': cell_index.get('declaredCount'),
            'queried': cell_index.get('declaredCount', 0) > 0, 'cells': len(cells), 'entries': cell_index.get('entries'),
            'records': [{'origin': [c['x'], c['y'], c['z']], 'size': c['size'], 'entries': c['entries']} for c in cells]}))
    uv_words = []
    for word in probe['uv_recovery']['words']:
        raw = probe['planes'][word['plane']]['corners'][:3]
        uv_words.append({'plane': word['plane'],
            'storedSlots': [rg3dc_probe.signed32((u & 65535) | ((v & 65535) << 16)) for _, u, v in raw],
            'corner0': [word['u0'], word['v0']], 'words': [word['u1'], word['u2'], word['v1'], word['v2']],
            'stages': [word['uStage'], word['vStage']], 'validFrames': word['validFrames'],
            'reproducedFrames': word['reproducedFrames']})
    rows.append(native('Document', common.STACK_UV_WORDS_KIND, {
        'texturedPlanes': len(uv_words), 'planes': uv_words}))
    rows.append(native('Document', common.UV_RULE_KIND, {
        'unfoldApplied': False, 'unfoldedValues': 0, 'poseDependentNgonOrdinals': probe['union_differs_from_keyframe'],
        'textureSizes': [{'primitive': i, 'textureKey': k, 'width': sizes[i][0], 'height': sizes[i][1]} for i, k in enumerate(keys)],
        'repeatedPointPlanes': len(repeated), 'repeatedPointPlaneOrdinals': [r['ordinal'] for r in repeated],
        'repeatedPointPlaneCorners': repeated}))
    for i, material in enumerate(materials):
        rows.append(native('Material', common.MATERIAL_KIND, {'resolution': material.pop('resolution')}, index=i))
    animations = []
    if frames >= 2:
        tracks = []
        for t in range(frames - 1):
            frame = t + 1
            times = [0.0, f32(F(frame) / F(15)), f32(F(frame + 1) / F(15))]
            tracks.append({'nodeIndex': 0, 'targetIndex': t, 'weight': {'componentCount': 1, 'state': 'Keyed', 'times': times,
                                                                       'values': [0.0, 1.0, 1.0 if frame == frames - 1 else 0.0],
                                                                       'interpolation': 'Step'}, 'clock': None})
        animations.append({'name': 'poses', 'morphTracks': [], 'transformTracks': [], 'morphTargetTracks': tracks,
                           'durationSeconds': None, 'timing': {'framesPerSecond': 15, 'provenance': 'Assumed', 'evidence': 'synthetic'}})
    diagnostics = [{'code': 'bmt.redguard.3dc.actor-scale-unknown', 'message': {'kind': 'raw', 'value': 'synthetic'}}]
    return envelope('bmt.redguard.3dc', sample, probe['payload_sha256'], primitives, materials, images, palettes, rows, diagnostics,
                    'Redguard', animations)


def coverage(payload, sample, stack):
    """The reader's coverage as ``mesh fidelity --json`` prints it (verbose): elements and classifications."""
    import hop_a2
    if stack:
        import rg3dc_probe_json
        probe = rg3dc_probe_json.extract(payload, decode_uv=True)
        elements, native_only, points = hop_a2.expected_stack(probe)
    else:
        import xngine_probe_json
        probe = xngine_probe_json.extract(payload, int(sample.get('planeHeader') or 8))
        elements, native_only, points = hop_a2.expected_static(probe)
    classifications = []
    for element in elements:
        kind = 'NativeOnly' if element in native_only else 'Typed'
        reason = 'synthetic reason' if kind == 'NativeOnly' else None
        if element in points and points[element]:
            reason = 'typed ...; the %d point(s) no vertex names (...) are kept' % points[element]
        classifications.append({'elementIdentity': element, 'kind': kind, 'reason': reason})
    return {'total': len(elements), 'typed': sum(1 for c in classifications if c['kind'] == 'Typed'),
            'nativeOnly': sum(1 for c in classifications if c['kind'] == 'NativeOnly'), 'dropped': 0, 'evidence': 'synthetic',
            'elements': [{'identity': e, 'kind': 'synthetic'} for e in elements], 'classifications': classifications}


def glb_writer_rows(document):
    """The GLB writer's Dropped rows for an XnGine document (ModelGltfGeometry.RecordOmissions, ModelGltfAdmission and
    ScenePaletteFidelity, restated): faces, points and both source attributes per primitive, the opaque-payload row,
    one row per palette."""
    rows = []
    for m, mesh in enumerate(document['meshes']):
        for p, prim in enumerate(mesh['primitives']):
            target = {'kind': 'Primitive', 'index': m, 'primitiveIndex': p, 'morphTargetIndex': None}
            rows.append({'target': target, 'featureId': 'geometry/source-faces', 'outcome': 'Dropped',
                         'reasonCode': 'geometry.source-polygon-topology-omitted', 'description': 'synthetic', 'bounds': None, 'isPending': False})
            rows.append({'target': target, 'featureId': 'geometry/source-points', 'outcome': 'Dropped',
                         'reasonCode': 'geometry.source-point-domain-omitted', 'description': 'synthetic', 'bounds': None, 'isPending': False})
            for a in range(len(prim['attributes'])):
                rows.append({'target': target, 'featureId': 'geometry/source-attributes/%d' % a, 'outcome': 'Dropped',
                             'reasonCode': 'geometry.source-attribute-storage-omitted', 'description': 'synthetic', 'bounds': None,
                             'isPending': False})
    for i in range(len(document.get('palettes') or [])):
        rows.append({'target': {'kind': 'Palette', 'index': i, 'primitiveIndex': None, 'morphTargetIndex': None},
                     'featureId': 'source/palette', 'outcome': 'Dropped', 'reasonCode': 'source.palette-provenance-omitted',
                     'description': 'synthetic', 'bounds': None, 'isPending': False})
    rows.append({'target': {'kind': 'Document', 'index': None, 'primitiveIndex': None, 'morphTargetIndex': None},
                 'featureId': 'source/opaque-metadata', 'outcome': 'Dropped', 'reasonCode': 'source.opaque-payloads-omitted',
                 'description': 'synthetic', 'bounds': None, 'isPending': False})
    return rows


def info_document(envelope_doc, payload, sample, stack, rows=None):
    """``mesh fidelity --json`` / ``mesh info --json`` as the hops read them (schema multitool.mesh-info/1)."""
    document = envelope_doc['document']
    points = {p['pointIndices']['sourceDomainId']: p['pointIndices']['pointCount'] for m in document['meshes'] for p in m['primitives']}
    return {'schema': 'multitool.mesh-info/1', 'status': 'Completed', 'reason': None, 'exitCode': 0,
            'format': document['sourceFormat'], 'name': document['name'], 'vertices': sum(points.values()),
            'coverage': coverage(payload, sample, stack),
            'writers': [{'format': 'glb', 'failure': None, 'fidelity': {'rows': rows if rows is not None else glb_writer_rows(document)}}]}


def write_set(directory, payload, sample, texture_rows=None):
    """dump.json, fidelity.json and info.json of one record under ``directory``; returns the sample dict extended with
    their paths and the payload file."""
    os.makedirs(directory, exist_ok=True)
    stack = bool(__import__('rg3dc_probe').shape_test(payload))
    document = stack_document(payload, sample, texture_rows) if stack else static_document(payload, sample, texture_rows)
    paths = {}
    for name, value in (('dump', document), ('fidelity', info_document(document, payload, sample, stack)),
                        ('info', info_document(document, payload, sample, stack))):
        paths[name] = os.path.join(directory, name + '.json')
        with open(paths[name], 'w', encoding='utf-8') as handle:
            json.dump(value, handle)
    payload_path = os.path.join(directory, 'payload.bin')
    with open(payload_path, 'wb') as handle:
        handle.write(payload)
    out = dict(sample)
    out.update(paths)
    out['payload'] = payload_path
    out['sha256'] = hashlib.sha256(payload).hexdigest()
    return out


# --------------------------------------------------------------------------- minimal writer-shaped artifacts

def _accessor(store, values, dtype, kind, component_type):
    array = np.ascontiguousarray(np.asarray(values, dtype=dtype))
    data = array.tobytes()
    store['bin'] += b'\0' * ((4 - len(store['bin']) % 4) % 4)
    store['views'].append({'buffer': 0, 'byteOffset': len(store['bin']), 'byteLength': len(data)})
    store['bin'] += data
    count = int(array.shape[0]) if array.ndim > 1 else int(array.size)
    store['accessors'].append({'bufferView': len(store['views']) - 1, 'componentType': component_type, 'count': count, 'type': kind})
    return len(store['accessors']) - 1


def write_glb(path, mesh_name, primitives, materials, images, scale=1.0):
    """A small valid GLB: one node (uniform ``scale``) holding one mesh; ``primitives`` dicts with name, positions,
    normals (or None), uvs, indices and material; ``materials`` dicts with name and image (index or None); ``images``
    PNG bytes. Returns the bytes written."""
    import hop_b
    store = {'bin': b'', 'views': [], 'accessors': []}
    gltf_primitives = []
    for primitive in primitives:
        attributes = {'POSITION': _accessor(store, primitive['positions'], np.float32, 'VEC3', 5126),
                      'TEXCOORD_0': _accessor(store, primitive['uvs'], np.float32, 'VEC2', 5126)}
        if primitive.get('normals') is not None:
            attributes['NORMAL'] = _accessor(store, primitive['normals'], np.float32, 'VEC3', 5126)
        entry = {'attributes': attributes, 'indices': _accessor(store, primitive['indices'], np.uint32, 'SCALAR', 5125),
                 'extras': {'multitoolPrimitiveName': primitive['name']}}
        if primitive.get('material') is not None:
            entry['material'] = primitive['material']
        gltf_primitives.append(entry)
    image_entries = []
    for png in images:
        store['bin'] += b'\0' * ((4 - len(store['bin']) % 4) % 4)
        store['views'].append({'buffer': 0, 'byteOffset': len(store['bin']), 'byteLength': len(png)})
        store['bin'] += png
        image_entries.append({'bufferView': len(store['views']) - 1, 'mimeType': 'image/png'})
    gltf_materials = []
    for material in materials:
        entry = {'name': material['name'], 'pbrMetallicRoughness': {'baseColorFactor': [1, 1, 1, 1], 'metallicFactor': 0,
                                                                     'roughnessFactor': 1}, 'doubleSided': True}
        if material.get('image') is not None:
            entry['pbrMetallicRoughness']['baseColorTexture'] = {'index': material['image']}
        gltf_materials.append(entry)
    document = {'asset': {'version': '2.0'}, 'scene': 0, 'scenes': [{'nodes': [0]}],
                'nodes': [{'name': mesh_name, 'mesh': 0, 'scale': [scale, scale, scale]}],
                'meshes': [{'name': mesh_name, 'primitives': gltf_primitives}], 'materials': gltf_materials,
                'accessors': store['accessors'], 'bufferViews': store['views'],
                'buffers': [{'byteLength': len(store['bin']) + ((4 - len(store['bin']) % 4) % 4)}],
                'extras': {'multitoolFidelity': {'rows': []}}}
    if images:
        document['images'] = image_entries
        document['samplers'] = [{}]
        document['textures'] = [{'source': i, 'sampler': 0} for i in range(len(images))]
    data = hop_b.rebuild_glb(document, store['bin'])
    with open(path, 'wb') as handle:
        handle.write(data)
    return data


def write_package(path, mesh_name, primitives, materials, images, packing=None, basis=None, units=None):
    """A small version-2 Blender package in the layout ``package_reader`` reads: manifest.json first, Float32 and Int32
    streams, ``images/<sha256>.png`` stored uncompressed with the packing each image row names."""
    entries, manifest_primitives = [], []
    for p, primitive in enumerate(primitives):
        prefix = 'streams/mesh_0000_prim_%04d.' % p

        def stream(name, values, dtype, component_type, components):
            data = np.ascontiguousarray(np.asarray(values, dtype=dtype)).tobytes()
            entries.append((prefix + name, data))
            return {'path': prefix + name, 'componentType': component_type, 'components': components,
                    'count': len(data) // (4 * components), 'byteStride': 4 * components, 'byteLength': len(data)}

        n = len(primitive['positions'])
        normals = primitive.get('normals') if primitive.get('normals') is not None else [[0, 0, 0]] * n
        manifest_primitives.append({
            'name': primitive['name'], 'material': primitive.get('material'), 'purpose': 'Render', 'normalMode': 'Vertex',
            'position': stream('position.bin', primitive['positions'], '<f4', 'Float32', 3),
            'normal': stream('normal.bin', normals, '<f4', 'Float32', 3),
            'color': stream('color.bin', [[1, 1, 1, 1]] * n, '<f4', 'Float32', 4),
            'uv': [stream('uv0.bin', primitive['uvs'], '<f4', 'Float32', 2)],
            'indices': stream('indices.bin', primitive['indices'], '<i4', 'Int32', 1),
            'vertexCount': n, 'indexCount': len(primitive['indices'])})
    image_rows = []
    for i, png in enumerate(images):
        digest = hashlib.sha256(png).hexdigest()
        image_rows.append({'path': 'images/%s.png' % digest, 'sha256': digest, 'byteLength': len(png),
                           'packing': (packing or ['StandardPayload'] * len(images))[i]})
        entries.append(('images/%s.png' % digest, png))
    manifest = {'packageVersion': 2, 'name': mesh_name, 'sourceFormat': 'bmt.xngine.3d',
                'units': units or {'declared': True, 'metersPerUnit': 1.0}, 'basis': basis or dict(BASIS), 'root': {'scale': 1.0},
                'nodes': [], 'meshes': [{'name': mesh_name, 'primitives': manifest_primitives}],
                'materials': [{'name': m['name'], 'renderState': {'frontFace': 'CounterClockwise'}} for m in materials],
                'images': image_rows, 'fidelity': []}
    with zipfile.ZipFile(path, 'w', compression=zipfile.ZIP_STORED) as package:
        package.writestr('manifest.json', json.dumps(manifest))
        for name, data in entries:
            package.writestr(name, data)
    return path


def document_geometry(envelope_doc):
    """The dump's primitives as writer inputs: positions, normals, uvs and indices (the source values, which both
    writers keep for a Y-up, unit-scale document), each with its material."""
    out = []
    for primitive in envelope_doc['document']['meshes'][0]['primitives']:
        vertices = primitive['vertices']
        out.append({'name': primitive['name'], 'positions': [v['position'] for v in vertices],
                    'normals': [v['normal'] for v in vertices], 'uvs': [v['texCoord'] for v in vertices],
                    'indices': primitive['indices'], 'material': primitive.get('materialIndex')})
    return out


def main(argv):
    if len(argv) == 3 and argv[1] == 'basis-record':
        with open(argv[2], 'wb') as handle:
            handle.write(basis_record())
        print('wrote %s (%d bytes, sha256 %s)' % (argv[2], len(basis_record()), hashlib.sha256(basis_record()).hexdigest()))
        return 0
    sys.stderr.write('usage: gate1c_synthetic.py basis-record <file>\n')
    return 2


if __name__ == '__main__':
    sys.exit(main(sys.argv))

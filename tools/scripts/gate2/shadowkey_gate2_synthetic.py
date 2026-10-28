# SPDX-License-Identifier: 0BSD
"""The hand-built Shadowkey sets of gate 2: a slot record and a whole zone, each with the dump and the fidelity coverage
a reader that follows the plan would write for it.

Two uses, one implementation: ``shadowkey_hop_a.synthetic_control_exercise`` runs a hop-A control on these sets when no
corpus sample reaches it (the same checks, mutation and verdict), and ``selfcheck_shadowkey_gate2.py`` exercises every
path of hop A on them. The documents are written from the reader plan (``docs/design/cut2-shadowkey-reader-plan-
20260928.md`` sections 3 and 4) and the C# reader's documented shape, with the values taken from the cover tool's
decoder (``shadowkey_cover.py`` and ``shadowkey_probe.py``); they prove the controls and the plumbing, not the decoder's
rules, which the expectations check pins against the checked-in cover expectations on the corpus. ``slot_document`` and
``zone_document`` also build the same documents for REAL cover rows (``selfcheck_shadowkey_gate2.py --corpus``), so the
loader and the expectations check run at retail scale without the exe.

The slot set is ``shadowkey_cover.golden_animated`` (two frames, two skins, two sequences; the C# builder writes the same
bytes). The zone set is the 5 x 4 golden grid (``shadowkey_cover.golden_zone``, the C# builder's
``ShadowkeyTileQuadsTests.GoldenZone``: interior cells inside a border ring, a blocked cell, sloped floors, a nudge, a
light-row offset, five .sur rows, one of them hidden) written as a
complete zone file set beside a three-slot pack (a static record, an empty slot, the animated record), with a magenta
palette entry the light table maps to 0x0F0F (drawn opaque: the game keys no zone texel), two .ztx textures, a counted
sky and three placements: one on a quarter turn, one on an eighth turn with a pitch angle, one that resolves to nothing.
Its document carries the terrain as the reader writes it since the zone textures (2026-10-26,
``docs/formats/shadowkey-6r51-zone-textures-20261026.md``): the meshes of ``shadowkey_hop_a.terrain_meshes`` (main, roofs
and sky lids, each only with a triangle), one opaque unlit material and one derived light-row image per (texture, row)
variant, a Repeat/Nearest sampler, the roofs and sky lids layer sets, and the payload-version-2 cell, prototype,
surface and terrain rows.
Every record shows mirrored in x with its corners reversed and a skin's image holds its shown rows (6R51.APP, read
2026-10-27: ``cover.drawn_positions``, ``cover.drawn_triangles``, ``cover.shown_skin_blocks``); every mesh sampler is
Repeat/Nearest and the sky node carries ``cover.sky_matrix``.
A pack record's skin image holds its DISPLAYED texels (``cover.displayed_skin_blocks``) with 0x0F0F at alpha 0 and a Mask
material where it displays one (reverse-engineered from 6R51.APP 2026-10-12); the sky shows its drawer's 256 x 256
window (``cover.sky_window_block``, the stored texels one word later on this counted header), opaque.
"""

import base64
import io
import json
import os
import struct
import zlib

import numpy as np

import gate2_common as common
import shadowkey_cover as cover
import shadowkey_probe as probe
import shadowkey_hop_a as hop
from gate1a_common import sha256_bytes, sha256_file

SLOT_NAME = '900_golden'
ZONE_STEM = 'gate2zone'
MESH_REASONS = {'unused-vertices': 'record vertices no face names: kept in bmt.shadowkey.mesh.unused-positions',
                'sequence': 'one frame: nothing moves; the sequence and its rate are retained in bmt.shadowkey.mesh.sequences'}
ZONE_REASON = 'kept as native state (synthetic set)'
TERRAIN_SAMPLER_ROW = dict(hop.TERRAIN_SAMPLER, usesMipmaps=False)
DEFAULT_SAMPLER_ROW = {'wrapU': 'Repeat', 'wrapV': 'Repeat', 'minFilter': 'Nearest', 'magFilter': 'Nearest', 'usesMipmaps': False}
TERRAIN_LAYER_LABELS = (None, 'Ceiling tops over rooms', 'Ceiling tops over sky cells')


def b64(data):
    return base64.b64encode(data).decode('ascii')


def f32(value):
    return float(np.float32(value))


def payload_row(container, data):
    return {'container': container, 'byteLength': len(data), 'sha256': sha256_bytes(data), 'content': b64(data)}


def indexed_png(width, height, indices, palette_rgb, alpha=None):
    """An 8-bit indexed PNG (Pillow) of ``indices`` (top row first) with PLTE ``palette_rgb`` and an optional tRNS."""
    from PIL import Image
    image = Image.frombytes('P', (width, height), bytes(indices))
    image.putpalette(list(palette_rgb))
    buffer = io.BytesIO()
    if alpha is not None:
        image.save(buffer, format='PNG', transparency=bytes(alpha))
    else:
        image.save(buffer, format='PNG')
    return buffer.getvalue()


def skin_png(block, width, height, keyed=False):
    """The skin's indexed PNG: the distinct texels in first-appearance order, each nibble x17 (plan decision D3); with
    ``keyed`` the 0x0F0F entry gets tRNS alpha 0 (the game's mesh color key)."""
    texels = list(np.frombuffer(block, dtype='<u2'))
    order = {}
    for texel in texels:
        order.setdefault(int(texel), len(order))
    palette = []
    for texel in order:
        palette += [((texel >> 8) & 15) * 17, ((texel >> 4) & 15) * 17, (texel & 15) * 17]
    alpha = None
    if keyed and probe.MAGENTA_444 in order:
        key = order[probe.MAGENTA_444]
        alpha = [255] * (key + 1)
        alpha[key] = 0
    return indexed_png(width, height, [order[int(t)] for t in texels], palette, alpha)


def skin_alpha(block):
    """The Mask material of a displayed skin block that holds the key, else Opaque."""
    return 'Mask' if hop.has_key(block) else 'Opaque'


def image_row(name, container, original, width, height, png, palette_index=None, bits=16):
    return {'name': name, 'byteLength': 0, 'legacyContent': '',
            'source': {'container': container,
                       'descriptor': {'width': width, 'height': height, 'bitsPerPixel': bits},
                       'original': payload_row(container, original), 'location': None,
                       'standardPayload': {'payload': payload_row('png', png), 'descriptor': {'width': width, 'height': height},
                                           'note': 'synthetic', 'evidence': 'synthetic'},
                       'displayTransforms': [], 'derivation': None, 'origin': 'SourceReference', 'missingReason': None,
                       'paletteIndex': palette_index},
            'mipLevels': [], 'extrasJson': None}


def derived_image_row(name, container, png, width, height, recipe, inputs):
    """A derived image (no original): its PNG is the derivation's payload, made by ``recipe`` from the ``inputs``."""
    return {'name': name, 'byteLength': 0, 'legacyContent': '',
            'source': {'container': container, 'descriptor': {'width': width, 'height': height, 'bitsPerPixel': 8},
                       'original': None, 'location': None, 'standardPayload': None, 'displayTransforms': [],
                       'derivation': {'recipe': recipe, 'inputImageIndices': list(inputs), 'detailsJson': None,
                                      'reason': 'synthetic', 'payload': payload_row('png', png),
                                      'descriptor': {'width': width, 'height': height}},
                       'origin': 'Derived', 'missingReason': None, 'paletteIndex': None},
            'mipLevels': [], 'extrasJson': None}


def material_row(name, image_index, base=(1, 1, 1, 1), alpha='Opaque', sampler=0):
    texture = None if image_index is None else {'imageIndex': image_index, 'samplerIndex': sampler, 'textureCoordinateSet': 0,
                                                'transform': None, 'effectiveTextureCoordinateSet': 0}
    return {'name': name, 'baseColor': list(base), 'texture': texture, 'alphaMode': alpha, 'alphaCutoff': 0.5, 'doubleSided': False,
            'unlit': True, 'lightingModel': 'Lambert', 'extrasJson': None}


def node_row(name, matrix, children=(), mesh=None, presentation=None):
    return {'name': name, 'visible': True, 'localTransform': list(matrix), 'localTrs': None, 'restPoseProvenance': None,
            'children': list(children), 'meshIndex': mesh, 'skinIndex': None, 'cameraIndex': None, 'presentation': presentation,
            'role': 'Transform', 'billboard': None, 'morphWeights': None, 'extrasJson': None}


def native_row(kind, payload, target=None, raw=None, version=1):
    target = target or {'kind': 'Document', 'index': None, 'primitiveIndex': None, 'morphTargetIndex': None}
    return {'target': target, 'kind': kind, 'version': version, 'payloadJson': json.dumps(payload, separators=(',', ':')),
            'sourceLocation': None, 'hasRawContent': raw is not None, 'rawByteLength': len(raw) if raw is not None else 0,
            'rawContent': b64(raw) if raw is not None else None}


def diagnostic_rows(codes):
    return [{'code': code, 'message': {'kind': 'raw', 'value': 'synthetic', 'arguments': []}} for code in codes]


def primitive_row(name, positions, uvs, indices, material, owners=None, point_count=None, targets=(), faces=None):
    n = len(positions)
    return {'name': name,
            'vertices': [{'position': [f32(c) for c in p], 'normal': [0, 0, 0], 'color': [1, 1, 1, 1], 'texCoord': [f32(c) for c in u]}
                         for p, u in zip(positions, uvs)],
            'indices': [int(i) for i in indices], 'materialIndex': material, 'colorEncoding': 'FloatingPoint', 'normalMode': 'Flat',
            'morphTargets': list(targets), 'skinInfluences': None, 'tangents': None, 'additionalTextureCoordinates': [], 'faces': faces,
            'pointIndices': None if owners is None else {'pointCount': point_count, 'values': [int(o) for o in owners], 'sourceDomainId': None},
            'attributes': [], 'primaryColorAttributeIndex': None, 'purpose': 'Render', 'normalProvenance': {'kind': 'Flat', 'ruleId': None},
            'extrasJson': None, '_vertexCount': n}


def strip(document):
    """Drops the builder's private keys."""
    for mesh in document.get('meshes') or []:
        for primitive in mesh.get('primitives') or []:
            primitive.pop('_vertexCount', None)
    return document


def info_document(rows):
    """The ``mesh fidelity --format glb --json`` document carrying a census of ``rows`` [(identity, kind, reason, element kind)]."""
    return {'schema': 'multitool.mesh-info/1', 'status': 'Succeeded',
            'coverage': {'total': len(rows), 'typed': sum(1 for r in rows if r[1] == 'Typed'),
                         'nativeOnly': sum(1 for r in rows if r[1] == 'NativeOnly'), 'dropped': 0, 'evidence': 'synthetic census',
                         'elements': [{'identity': r[0], 'kind': r[3]} for r in rows],
                         'classifications': [{'elementIdentity': r[0], 'kind': r[1], 'reason': r[2]} for r in rows]},
            'writers': [{'format': 'glb', 'failure': None, 'fidelity': {'rows': []}}]}


# --------------------------------------------------------------------------------------------------------------------
# Slot documents
# --------------------------------------------------------------------------------------------------------------------

def slot_document(source):
    """The Standalone document of one record (plan section 3), from a ``shadowkey_hop_a.SlotSource``."""
    record = source.record
    owners = source.owners
    skins = source.skins
    names = [source.name] if skins == 1 else ['%s.skin%02d' % (source.name, k) for k in range(skins)]
    base = hop.owner_positions(record, 0, owners).tolist()
    uvs = cover.texcoords(record).reshape(-1, 2).tolist()
    triangles = hop.drawn_triangles(record)
    targets = []
    if source.animated:
        for frame in range(1, record['frames']):
            targets.append({'name': 'frame %03d' % frame, 'positionDeltas': [],
                            'absolutePositions': hop.owner_positions(record, frame, owners).tolist(), 'normalDeltas': None, 'tangentDeltas': None})
    meshes, nodes, images, materials, layers = [], [], [], [], []
    for k in range(skins):
        meshes.append({'name': names[k], 'primitives': [primitive_row(names[k], base, uvs, triangles, k, owners, record['vertices'], targets)],
                       'morphWeights': None, 'extrasJson': None})
        nodes.append(node_row(names[k], hop.IDENTITY, mesh=k))
        block = source.shown[k]
        shown = cover.shown_rows(record['width'], record['height'])
        images.append(image_row(names[k], hop.SKIN_CONTAINER, block, record['width'], shown,
                                skin_png(block, record['width'], shown, keyed=True)))
        materials.append(material_row(names[k], k, alpha=skin_alpha(block)))
        if skins > 1:
            layers.append({'id': 'skin%02d' % k, 'label': 'Skin %d' % k, 'members': [k], 'defaultOn': k == 0,
                           'sourceKind': hop.SKIN_SOURCE_KIND, 'exclusiveGroup': hop.SKIN_GROUP})
    animations = []
    if source.animated:
        for index, (start, end, rate) in enumerate(record['sequences']):
            times, weights = cover.clip_arrays(record, (start, end, rate))
            animations.append({'name': 'seq%02d' % index,
                               'morphTracks': [{'nodeIndex': k, 'targetCount': record['frames'] - 1, 'times': [float(t) for t in times],
                                                'weights': [float(w) for w in weights], 'interpolation': 'Step', 'clock': None,
                                                'tbcParameters': None, 'tbcEndpoints': None, 'sourcePolicy': None} for k in range(skins)],
                               'transformTracks': [], 'matrixTracks': [], 'transformBases': [], 'eulerRotationTracks': [],
                               'propertyTracks': [], 'morphTargetTracks': [], 'durationSeconds': None, 'clock': None,
                               'timing': {'framesPerSecond': rate, 'rawRate': rate, 'rawRateUnit': hop.RATE_UNIT, 'provenance': 'Assumed',
                                          'evidence': 'synthetic'},
                               'events': [], 'sourcePolicy': None,
                               'extrasJson': json.dumps({'start': start, 'end': end, 'rate': rate}, separators=(',', ':'))})
    offsets = record['offsets']
    block = source.data[offsets['positions']:offsets['uvs']]
    header = {'tag': probe.MESH_TAG, 'frames': record['frames'], 'vertices': record['vertices'], 'uvCount': record['uv_count'],
              'faceCount': record['face_count'], 'coordinates': 3 * record['vertices'], 'trailer': probe.MESH_TRAILER,
              'textureHeader': 'Counted' if record['texture_header'] == 'counted' else 'Uncounted', 'skins': skins,
              'width': record['width'], 'height': record['height'],
              'sections': [{'name': n, 'offset': o, 'length': l} for n, o, l in cover.mesh_sections(record)],
              'byteLength': len(source.data), 'sha256': source.sha256, 'unusedVertices': len(source.unused),
              'closed': source.closed, 'signedVolumeX6': source.volume}
    sequences = {'sequences': [{'start': s, 'end': e, 'rate': r, 'length': e - s} for s, e, r in record['sequences']],
                 'rateUnit': hop.RATE_UNIT}
    frames = {'frames': record['frames'], 'vertices': record['vertices'], 'positionsSha256': sha256_bytes(block),
              'unusedVertices': list(source.unused)}
    primitive_target = {'kind': 'Primitive', 'index': 0, 'primitiveIndex': 0, 'morphTargetIndex': None}
    native = [native_row(hop.HEADER_KIND, header), native_row(hop.SEQUENCES_KIND, sequences),
              native_row(hop.FRAMES_KIND, frames, primitive_target, raw=block)]
    if source.unused:
        stream = [record['positions'][3 * (f * record['vertices'] + v) + c]
                  for f in range(record['frames']) for v in source.unused for c in range(3)]
        native.append(native_row(hop.UNUSED_KIND, {'first': 0, 'count': len(stream), 'values': stream}, primitive_target))
    return strip({
        'sourceFormat': hop.MESH_FORMAT, 'name': source.name, 'sourceIdentity': source.name,
        'sourceProvenance': {'relativePath': source.name + '.bin', 'sha256': source.sha256},
        'scenes': [{'name': source.name, 'rootNodeIndices': list(range(skins)), 'extrasJson': None}],
        'nodes': nodes, 'meshes': meshes, 'materials': materials, 'images': images,
        'samplers': [{'wrapU': 'Repeat', 'wrapV': 'Repeat', 'minFilter': 'Nearest', 'magFilter': 'Nearest'}],
        'animations': animations, 'skins': [], 'diagnostics': diagnostic_rows(cover.mesh_diagnostics(record, 'standalone')),
        'defaultSceneIndex': 0, 'extrasJson': None,
        'units': {'metersPerUnit': hop.METERS_PER_UNIT, 'provenance': 'Assumed', 'evidence': 'synthetic'},
        'sourceBasis': dict(hop.MESH_BASIS, right=None, normalizedByReader=False, evidence='synthetic'),
        'reflectedFaces': None, 'nativeStates': native, 'layerSets': layers, 'palettes': [], 'cameras': []})


def slot_info(source):
    rows = []
    for identity, kind in cover.mesh_coverage(source.record):
        reason = None if kind == 'Typed' else MESH_REASONS['unused-vertices' if identity == 'unused-vertices' else 'sequence']
        rows.append((identity, kind, reason, 'shadowkey.mesh.section'))
    return info_document(rows)


# --------------------------------------------------------------------------------------------------------------------
# Zone documents
# --------------------------------------------------------------------------------------------------------------------

def zone_document(zone):
    """The composed zone document (plan section 4, with the terrain of the zone textures) of a
    ``shadowkey_hop_a.ZoneSource``: terrain, sky and one placement per resolved row, composed as Shared's
    ModelSceneComposer lays them out (each placement's nodes, then its helper root named after the placement identity;
    each document's meshes, materials, images and samplers appended once, the terrain's first)."""
    facts = zone.facts
    meshes, nodes, materials, images = [], [], [], []
    samplers = [TERRAIN_SAMPLER_ROW, DEFAULT_SAMPLER_ROW]
    # Terrain: the .ztx base images, then per (texture, row) variant in first-use order one derived light-row image (the
    # base texture's indices with the .zlu row as PLTE) and one material; the meshes of the nodes that hold a triangle.
    transparent = facts['palette']['transparent']
    alpha = None
    if transparent:
        alpha = [255] * (transparent[0] + 1)
        alpha[transparent[0]] = 0
    for n, stored in enumerate(zone.textures):
        png = indexed_png(128, 128, hop.top_down(stored).tobytes(), zone.palette, alpha)
        images.append(image_row('%s.ztx%02d' % (zone.stem, n), hop.TEXTURE_CONTAINER, stored, 128, 128, png, palette_index=0, bits=8))
    for texture, row in zone.terrain['variants']:
        name = hop.variant_name(zone.stem, texture, row)
        png = indexed_png(128, 128, hop.top_down(zone.textures[texture]).tobytes(), hop.light_row_palette(zone.zlu, row))
        images.append(derived_image_row(name, hop.LIGHT_ROW_CONTAINER, png, 128, 128, hop.LIGHT_ROW_RECIPE, [texture]))
        materials.append(material_row(name, len(images) - 1))
    material_index = {m['name']: i for i, m in enumerate(materials)}
    mesh_of = []
    for n, primitives in enumerate(zone.terrain_meshes):
        if not primitives:
            mesh_of.append(None)
            continue
        mesh_of.append(len(meshes))
        meshes.append({'name': zone.stem + hop.TERRAIN_SUFFIXES[n], 'morphWeights': None, 'extrasJson': None, 'primitives': [
            primitive_row(p['name'], p['positions'], p['texCoords'], range(len(p['positions'])), material_index[p['material']])
            for p in primitives]})
    node_of = hop.terrain_nodes(zone.terrain_meshes)
    nodes.append(node_row(zone.stem + hop.TERRAIN_SUFFIXES[0], hop.IDENTITY,
                          children=[node_of[n] for n in (1, 2) if node_of[n] is not None], mesh=mesh_of[0]))
    for n in (1, 2):
        if node_of[n] is not None:
            nodes.append(node_row(zone.stem + hop.TERRAIN_SUFFIXES[n], hop.IDENTITY, mesh=mesh_of[n]))
    layers = [{'id': hop.TERRAIN_LAYER_IDS[n], 'label': TERRAIN_LAYER_LABELS[n], 'members': [node_of[n]], 'defaultOn': True,
               'sourceKind': hop.TERRAIN_LAYER_SOURCE, 'exclusiveGroup': None} for n in (1, 2) if node_of[n] is not None]
    nodes.append(node_row('terrain', hop.IDENTITY, children=[0]))
    # Sky.
    sky = zone.sky
    sky_block = cover.sky_window_block(sky)
    images.append(image_row(zone.stem + ' sky', hop.SKIN_CONTAINER, sky_block, cover.SKY_SIDE, cover.SKY_SIDE,
                            skin_png(sky_block, cover.SKY_SIDE, cover.SKY_SIDE)))
    materials.append(material_row(zone.stem + ' sky', len(images) - 1, sampler=1))
    meshes.append({'name': zone.stem + ' sky', 'primitives': [primitive_row(
        zone.stem + ' sky', hop.owner_positions(sky, 0, zone.sky_owners).tolist(),
        cover.texcoords(sky, sky=True).reshape(-1, 2).tolist(),
        hop.drawn_triangles(sky), len(materials) - 1, zone.sky_owners, sky['vertices'])], 'morphWeights': None, 'extrasJson': None})
    nodes.append(node_row(zone.stem + ' sky', hop.IDENTITY, mesh=len(meshes) - 1))
    nodes.append(node_row('sky', hop.SKY_MATRIX, children=[len(nodes) - 1], presentation={'isSky': True, 'billboard': 'None', 'flipbook': None}))
    # Placements: one Placement-shape document per (slot, skin, frame) of the rows' script state (schema 3), shared by
    # reference.
    slot_mesh = {}
    pack_lines = probe.parse_text_table(probe.read(os.path.join(zone.root, 'models.txt')))
    states = {state[0]: state for state in facts['placements'].get('state') or []}
    for row in facts['placements']['rows']:
        index, slot, resolved, raw_scale, x, y, z, angle, m00, m01, angle0, angle1, composed, rotation = row[:14]
        if not composed:
            continue
        state = states.get(index)
        skin, frame = (state[5], state[7]) if state else (0, 0)
        key = (slot, skin, frame)
        if key not in slot_mesh:
            record = zone.records[slot]
            owners = cover.uv_owners(record)
            name = '%03d_%s' % (slot, pack_lines[slot][4])
            block = cover.shown_skin_blocks(record)[skin]
            shown = cover.shown_rows(record['width'], record['height'])
            images.append(image_row(name, hop.SKIN_CONTAINER, block, record['width'], shown,
                                    skin_png(block, record['width'], shown, keyed=True)))
            materials.append(material_row(name, len(images) - 1, alpha=skin_alpha(block), sampler=1))
            meshes.append({'name': name, 'primitives': [primitive_row(
                name, hop.owner_positions(record, frame, owners).tolist(), cover.texcoords(record).reshape(-1, 2).tolist(),
                hop.drawn_triangles(record), len(materials) - 1, owners, record['vertices'])], 'morphWeights': None, 'extrasJson': None})
            slot_mesh[key] = (len(meshes) - 1, name)
        mesh, name = slot_mesh[key]
        nodes.append(node_row(name, hop.IDENTITY, mesh=mesh))
        nodes.append(node_row('ent:%d' % index, [f32(v) for v in hop.placement_matrix(rotation, x, y, z)], children=[len(nodes) - 1]))
    native = zone_native_rows(zone)
    roots = [i for i, n in enumerate(nodes) if n['name'] in ('terrain', 'sky') or n['name'].startswith('ent:')]
    palette = {'name': zone.stem + '.pal', 'encoding': 'Rgb8', 'container': zone.stem + '.pal', 'location': None,
               'entries': [{'r': zone.palette[3 * k], 'g': zone.palette[3 * k + 1], 'b': zone.palette[3 * k + 2], 'a': 255} for k in range(256)],
               'expansionRule': {'id': 'shadowkey.pal.rgb8', 'provenance': 'Authored', 'evidence': 'synthetic'},
               'transparentIndices': transparent or None,
               'transparencyRule': {'id': 'shadowkey.pal.light-table-key', 'provenance': 'Assumed', 'evidence': 'synthetic'} if transparent else None,
               'auxiliaryTables': [{'name': 'zlu', 'encoding': 'u16le[4][64][256] 0x0RGB', 'container': zone.stem + '.zlu', 'location': None,
                                    'interpretation': {'id': 'shadowkey.zlu.light-ramp', 'provenance': 'Assumed', 'evidence': 'synthetic'},
                                    'byteLength': len(zone.zlu), 'sha256': sha256_bytes(zone.zlu), 'content': b64(zone.zlu)}],
               'hasOriginalContent': True, 'originalByteLength': len(zone.palette), 'originalSha256': sha256_bytes(zone.palette),
               'originalContent': b64(zone.palette)}
    return strip({
        'sourceFormat': hop.ZONE_FORMAT, 'name': facts['grid']['name'] or zone.stem, 'sourceIdentity': zone.stem + '.zmp',
        'sourceProvenance': {'relativePath': zone.stem + '.zmp', 'sha256': zone.zmp_sha256},
        'scenes': [{'name': zone.stem, 'rootNodeIndices': roots, 'extrasJson': None}],
        'nodes': nodes, 'meshes': meshes, 'materials': materials, 'images': images, 'samplers': samplers,
        'animations': [], 'skins': [], 'diagnostics': diagnostic_rows(facts['diagnostics']), 'defaultSceneIndex': 0, 'extrasJson': None,
        'units': {'metersPerUnit': hop.METERS_PER_UNIT, 'provenance': 'Assumed', 'evidence': 'synthetic'},
        'sourceBasis': dict(hop.ZONE_BASIS, right=None, normalizedByReader=False, evidence='synthetic'),
        'reflectedFaces': None, 'nativeStates': native, 'layerSets': layers, 'palettes': [palette], 'cameras': []})


def zone_native_rows(zone):
    grid = zone.facts['grid']
    files = {name: {'size': len(data), 'sha256': sha256_bytes(data)} for name, data in zone.files.items()}
    cells = zone.zmp['cells']
    rows = [native_row(hop.ZONE_HEADER_KIND, {'stem': zone.stem, 'name': grid['name'], 'author': grid['author'],
                                              'description': grid['description'], 'width': grid['width'], 'height': grid['height'], 'files': files}),
            native_row(hop.ZONE_CELLS_KIND, {'width': zone.zmp['width'], 'height': zone.zmp['height'],
                                             'blocked': sum(1 for c in cells if c[0] & probe.BLOCKED_FLAG), 'blockedFlag': probe.BLOCKED_FLAG,
                                             'flags': [c[0] for c in cells], 'flags2': [c[1] for c in cells], 'raw': [c[2] for c in cells],
                                             'prototype': [c[3] for c in cells]}, version=2)]
    for first in range(0, len(zone.zcp), 2048):
        chunk = zone.zcp[first:first + 2048]
        rows.append(native_row(hop.ZONE_PROTOTYPES_KIND, {
            'first': first, 'count': len(chunk), 'ambientLight': [r['shade'] for r in chunk], 'padding': [r['pad'] for r in chunk],
            'referenceFloor': [r['ref'][0] for r in chunk], 'referenceCeiling': [r['ref'][1] for r in chunk],
            'floorCorners': [list(r['floor']) for r in chunk], 'ceilingCorners': [list(r['ceiling']) for r in chunk],
            'wallSlots': [list(r['slots']) for r in chunk], 'undersideSurface': [r['edges'][0] for r in chunk],
            'topSurface': [r['edges'][1] for r in chunk], 'floorSurface': [r['edges'][2] for r in chunk],
            'byte33': [r['edges'][3] for r in chunk], 'byte34': [r['extra'] & 0xFF for r in chunk],
            'nudge': [r['extra'] >> 8 for r in chunk]}, version=2))
    rows.append(native_row(hop.ZONE_SURFACES_KIND, {'surfaces': [
        dict(zip(hop.SURFACE_KEYS, list(decoded[:5]) + [raw[7], decoded[5]]))
        for raw, decoded in zip(zone.surfaces, zone.surface_rows)]}, version=2))
    terrain = zone.terrain
    node_of = hop.terrain_nodes(zone.terrain_meshes)
    rows.append(native_row(hop.ZONE_TERRAIN_KIND, {
        'faces': hop.nested_counts(terrain['faces']), 'triangles': hop.nested_counts(terrain['triangles']),
        'kept': terrain['kept'], 'invertedDropped': terrain['invertedDropped'], 'invertedKept': terrain['invertedKept'],
        'edgeOn': terrain['edgeOn'], 'degenerate': terrain['degenerate'], 'variantFields': ['texture', 'row', 'image', 'material'],
        'variants': [[texture, row, len(zone.textures) + i, i] for i, (texture, row) in enumerate(terrain['variants'])],
        'nodes': {'main': node_of[0], 'roofs': node_of[1], 'skyLids': node_of[2]}}, version=2))
    table = zone.inflated['.zfg']
    entry = struct.unpack_from('<H', table, 2 * (15 * 4096 + 0xFFF))[0] if len(table) == 131072 else None
    rows.append(native_row(hop.ZONE_FOG_KIND, {'fogRgb444': [(entry >> 8) & 15, (entry >> 4) & 15, entry & 15] if entry is not None else None,
                                               'sha256': sha256_bytes(table)}))
    placements = zone.facts['placements']['rows']
    for first in range(0, len(zone.entities), 1024):
        records = []
        for i in range(first, min(first + 1024, len(zone.entities))):
            e = zone.entities[i]
            records.append({'index': i, 'rawX': e['x'], 'rawY': e['y'], 'rawZ': e['z'], 'angles': list(e['angles']), 'rawScale': e['scale'],
                            'entity': e['entity'], 'name': e['name'], 'script': e['script'], 'slot': placements[i][1],
                            'resolved': bool(placements[i][2]), 'cameraStart': e['entity'] == 1,
                            'composed': bool(placements[i][12]), 'drawnHeight': cover.s16(e['z']) - cover.PLACED_ORIGIN_DROP})
        rows.append(native_row(hop.ZONE_PLACEMENTS_KIND, {'first': first, 'count': len(records), 'records': records}))
    return rows


def zone_info(zone):
    rows = [(identity, kind, None if kind == 'Typed' else ZONE_REASON, 'shadowkey.zone.element') for identity, kind in zone.facts['coverage']]
    return info_document(rows)


# --------------------------------------------------------------------------------------------------------------------
# The synthetic zone file set
# --------------------------------------------------------------------------------------------------------------------

def envelope(payload):
    return struct.pack('<I', len(payload)) + zlib.compress(payload)


def zmp_bytes(name, width, height, cells):
    header = bytearray(probe.ZONE_HEADER)
    header[0:len(name)] = name.encode('latin-1')
    header[32:32 + 6] = b'gate 2'
    header[64:64 + 9] = b'synthetic'
    struct.pack_into('<2H', header, 128, width, height)
    body = b''.join(struct.pack('<BBHH', *cell) for cell in cells)
    return bytes(header) + body


def zcp_bytes(records):
    """The .zcp of ``golden_zone`` records: ambient light and padding 0, the references the first corners, the corners,
    the eight wall slots, the underside, top and floor surfaces and byte 33 (the probe's edges), then byte 34 and the
    nudge (the probe's u16 at 34)."""
    out = struct.pack('<I', len(records))
    for r in records:
        out += struct.pack('<bBhh', 0, 0, r['floor'][0], r['ceiling'][0])
        out += struct.pack('<4h', *r['floor']) + struct.pack('<4h', *r['ceiling'])
        out += bytes(r['slots']) + bytes(r['edges']) + struct.pack('<H', r['extra'])
    return out


def sur_bytes(surfaces):
    """The .sur of ``golden_zone``'s (s0, s1, offU, offV, flags, texture) rows: a count byte, then 8 bytes a row."""
    return bytes([len(surfaces)]) + b''.join(struct.pack('<BBhhBB', *row) for row in surfaces)


def sky_record():
    """A counted sky: a quad of 4 vertices and 4 UVs, two faces, the (1, 256, 256) texture header, a 256 x 256 skin of
    six colors in horizontal bands, the sequence table (0, 1, 1)."""
    positions = [-512, 512, -512, 512, 512, -512, 512, 512, 512, -512, 512, 512]
    uvs = [0, 0, 65280, 0, 65280, 65280, 0, 65280]
    faces = [0, 1, 2, 0, 1, 2, 0, 2, 3, 0, 2, 3]
    colors = [0x0F00, 0x00F0, 0x000F, 0x0FF0, 0x0123, 0x0ABC]
    texels = [colors[(row // 43) % len(colors)] for row in range(256) for _ in range(256)]
    return probe.build_mesh(1, positions, uvs, faces, skins=1, width=256, height=256, texels=texels, sequences=[(0, 1, 1)])


def palette_bytes():
    out = bytearray()
    for k in range(256):
        out += bytes((k, (255 - k) & 255, (k * 7) & 255))
    out[18:21] = b'\xff\x00\xff'   # entry 6 is the magenta key
    return bytes(out)


def zlu_bytes(key=6):
    table = np.zeros(4 * 64 * 256, dtype='<u2')
    table[np.arange(4 * 64) * 256 + key] = 0x0F0F
    for bank in range(4):
        for level in range(64):
            table[(bank * 64 + level) * 256:(bank * 64 + level) * 256 + 4] = [bank, level, 0x0123, 0x0456]
    table[np.arange(4 * 64) * 256 + key] = 0x0F0F
    return table.tobytes()


def ztx_bytes():
    textures = []
    for n in range(2):
        rows = [bytes(((r * 3 + c + 7 * n) % 251) for c in range(128)) for r in range(128)]
        textures.append(b''.join(rows))
    return bytes([len(textures)]) + b''.join(textures)


def ent_bytes(rows):
    out = struct.pack('<I', len(rows))
    for x, y, z, angles, scale, entity, name in rows:
        record = bytearray(72)
        struct.pack_into('<6i', record, 0, x, y, z, *angles)
        struct.pack_into('<HHI', record, 24, scale, 0xCCCC, entity)
        record[32:32 + len(name)] = name.encode('latin-1')
        record[40:40 + 6] = b'script'
        out += bytes(record)
    return out


def write_zone_files(root, stem=ZONE_STEM):
    """The complete synthetic zone set and its pack under ``root``; returns {file name: bytes}."""
    zmp, zcp, surfaces = cover.golden_zone()
    static = cover.golden_static()
    animated = cover.golden_animated()
    pack_records = [static, b'', animated]
    index = struct.pack('<I', len(pack_records))
    running = 0
    for data in pack_records:
        index += struct.pack('<II', running, len(data))
        running += len(data)
    files = {
        'models.idx': index, 'models.huge': b''.join(pack_records),
        'models.txt': b'0 0 2 2 golden_static.bin\r\n1 0 0 0 NULL.bin\r\n2 0 2 2 golden_animated.bin\r\n',
        'entities.txt': b'10 0 1 golden_static\r\n12 2 1 golden_animated\r\n',
        stem + '_models.txt': b'0 1 2 2 golden_static.bin\r\n1 0 0 0 NULL.bin\r\n2 1 2 2 golden_animated.bin\r\n',
        stem + '.zmp': envelope(zmp_bytes(stem, zmp['width'], zmp['height'], zmp['cells'])),
        stem + '.zcp': envelope(zcp_bytes(zcp)),
        stem + '.zsk': envelope(sky_record()),
        stem + '.ztx': envelope(ztx_bytes()),
        stem + '.zlu': envelope(zlu_bytes()),
        stem + '.zfg': envelope(bytes(131072)),
        stem + '.ent': ent_bytes([(128, 128, 0, (0, 0, 16384), 256, 10, 'stat'),
                                  (600, 300, 64, (0, 100, 8192), 512, 12, 'anim'),
                                  (300, 100, 0, (0, 0, 0), 256, 99, 'ghost')]),
        stem + '.sur': sur_bytes(surfaces),
        stem + '.zon': struct.pack('<H', 0),
        stem + '.pth': struct.pack('<H', 0),
        stem + '.stn': struct.pack('<H', 0),
        stem + '.pal': palette_bytes(),
    }
    os.makedirs(root, exist_ok=True)
    for name, data in files.items():
        common.write_bytes(os.path.join(root, name), data)
    return files


# --------------------------------------------------------------------------------------------------------------------
# The sets
# --------------------------------------------------------------------------------------------------------------------

def write_set(work_dir, kind):
    """Writes the slot (``kind`` 'slot') or zone set under ``work_dir``; returns the paths, names and SHA-256s."""
    os.makedirs(work_dir, exist_ok=True)
    if kind == 'slot':
        data = cover.golden_animated()
        path = common.write_bytes(os.path.join(work_dir, 'source', SLOT_NAME + '.bin'), data)
        source = hop.SlotSource(data, SLOT_NAME)
        document, info = slot_document(source), slot_info(source)
        artifacts = {'kind': 'slot', 'source': path, 'name': SLOT_NAME}
    else:
        root = os.path.join(work_dir, 'root')
        write_zone_files(root)
        zone = hop.ZoneSource(root, ZONE_STEM, hop.Context(None, None, root))
        document, info = zone_document(zone), zone_info(zone)
        artifacts = {'kind': 'zone', 'root': root, 'stem': ZONE_STEM, 'source': os.path.join(root, ZONE_STEM + '.zmp')}
    artifacts['dump'] = common.write_json(os.path.join(work_dir, 'dump.json'), {'schemaVersion': 1, 'document': document})
    artifacts['fidelity'] = common.write_json(os.path.join(work_dir, 'fidelity.json'), info)
    artifacts['sha256'] = {'source': sha256_file(artifacts['source']), 'dump': sha256_file(artifacts['dump']),
                           'fidelity': sha256_file(artifacts['fidelity'])}
    artifacts['files'] = {'source': artifacts['source'], 'dump': artifacts['dump'], 'fidelity': artifacts['fidelity']}
    return artifacts

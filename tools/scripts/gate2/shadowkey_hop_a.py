# SPDX-License-Identifier: 0BSD
"""Gate 2 (Shadowkey): hop A, the reader's own independent oracle, and the gate scope of a Shadowkey item.

Hop A compares what ``mesh dump`` (and the coverage census of ``mesh fidelity``) say about one cover row with a second
decoding of the same bytes by ``shadowkey_cover.py``'s decoder (``shadowkey_probe.parse_mesh`` and the zone parsers,
through the cover tool's document rules: ``uv_owners``, ``frame_positions``, ``texcoords``, ``skin_rgba``,
``clip_arrays``, ``mesh_sections``, ``mesh_coverage``, ``mesh_diagnostics``, ``winding``, ``zone_surfaces``,
``terrain_triangles``, ``placement_entries`` and ``zone_expectation``), plan ``docs/design/cut2-shadowkey-reader-plan-20260928.md``
sections 3, 4 and 8, and the zone face rule of ``docs/formats/shadowkey-6r51-zone-textures-20261026.md``. Nothing here
reads, imports or executes BMT's C# readers; the dump is parsed from its JSON.

Checks per sample (each mismatch is recorded at its own label, so a control is judged at the label it targets):

  A1 fields      slot: the identity (the source bytes against the cover pin, the dump's provenance), the header, sequence
                 and frame rows, the document shape (nodes, meshes, skin layer sets, materials, samplers), the units and
                 basis rows of the plan (1/512 m, +Y up, +Z forward, right-handed), the clips' names, timing and tracks,
                 the skin images' originals and descriptors, the diagnostics. Zone: the identity (every pinned zone file
                 re-hashed), the header and cell rows, the prototype row (payload version 2: ambient light, references,
                 corners, wall slots, the underside, top and floor surfaces, bytes 33 and 34, the nudge), every field of
                 the surface row, the terrain row (faces and triangles per node and kind, the folds, the variants
                 [texture, row, image, material] and the node indices) against ``terrain_triangles``, the fog and
                 placement rows, the units and basis (+Z up, -Y forward), the terrain structure (the root node and its
                 roofs and sky lids children, each with its mesh, and their default-on layer sets), the sky and
                 placement structure, the diagnostics.
  A2 coverage    the census of ``mesh fidelity``'s coverage against the cover tool's (``mesh_coverage`` or the zone
                 expectation's), in order, with NativeOnly reasons and nothing Dropped.
  A3 geometry    slot: per skin mesh the UV-domain positions (x negated), texture coordinates (V over the shown rows),
                 flat zero normals, white colors, point indices and UV triangles in shown corner order (T0, T2, T1);
                 the absolute morph targets of every frame (x negated); the clip key times and
                 one-hot Step weights of every track; each skin's PNG decoded against the x17 expansion; the unused
                 vertices' per-frame positions. Zone: the terrain by the independent face rule (``terrain_triangles``:
                 per node the primitives in first-use order of kind, texture and row, three vertices a drawer triangle
                 with its positions and texture coordinates, flat zero normals, white colors, indices in order, no face
                 list, each bound to its variant material), every light-row variant (its material opaque, unlit and
                 single-sided, its sampler Repeat and Nearest, its derived image the base texture's indices with the
                 .zlu row as PLTE, x17), the palette entries
                 and key and the light table, every .ztx texture (stored and top row first), the sky record (mirrored,
                 corners reversed), every composed placement's matrix (6r51.app's composite: the nine rotation entries
                 exact on quarter turns, within one float32 step otherwise; the translation (x, y, s16(z) - 64)), the
                 placed slot's geometry and the blocked-vertex counts through the document's own matrices (document
                 and legacy map).
  expectations   the runtime decode reproduces the checked-in cover expectations record of the payload (header,
                 sections, coverage, document shape, digests, diagnostics, probe; for a zone every field of
                 ``zone_expectation``), so the run is tied to the expectations the C# Bucket-B tests pin.

Controls (each judged at its own label against the pristine check; ``synthetic_control_exercise`` runs any of them on the
hand-built sets of ``shadowkey_gate2_synthetic`` when no corpus sample reaches it): see ``SLOT_CONTROLS`` and
``ZONE_CONTROLS``.

Everything is LITTLE-endian (N-Gage, Symbian on ARM); clean room: the only reference is the retail bytes.

The skin rule follows the game (reverse-engineered from 6R51.APP 2026-10-12; ``shadowkey_cover.py``'s docstring): a pack
record's skin image holds the DISPLAYED texels (``cover.displayed_skin_blocks``, the stored ones one word later) with
0x0F0F at alpha 0 and a Mask material where a skin displays it; a sky shows its drawer's 256 x 256 window
(``cover.sky_window_block``: the stored texels one word later on the counted header, two on the uncounted one), opaque,
with its texture coordinates over 256 x 256 (reverse-engineered and verified 2026-10-12).

The placed composite follows the game (read and emulated from 6R51.APP 2026-10-27; ``shadowkey_cover.py``'s docstring):
every document shows a record mirrored in x with its corners reversed (``cover.drawn_positions``,
``cover.drawn_triangles``), a skin's image holds its shown rows (``cover.shown_skin_blocks``), every sampler is
Repeat/Nearest, the sky node carries ``cover.sky_matrix`` and an id-1 or uncreated row is not composed.
"""

import base64
import io
import json
import math
import os
import struct
import tempfile
import traceback

import numpy as np

import gate2_common as common
import shadowkey_cover as cover
import shadowkey_probe as probe
from gate1a_common import HopResult, OracleError, load_json, sha256_bytes, sha256_file

READER = 'shadowkey'
RECEIPT_TITLE = 'Gate 2 receipt: Shadowkey meshes and zones (hops A, B, C, E, S)'
MESH_FORMAT = 'bmt.shadowkey.mesh'
ZONE_FORMAT = 'bmt.shadowkey.zone'
METERS_PER_UNIT = 1.0 / 512
MESH_BASIS = {'up': [0, 1, 0], 'forward': [0, 0, 1], 'handedness': 'RightHanded', 'provenance': 'Assumed'}
ZONE_BASIS = {'up': [0, 0, 1], 'forward': [0, -1, 0], 'handedness': 'RightHanded', 'provenance': 'Assumed'}
MESH_TO_ZONE = [1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1]
# The sky node's transform since 2026-10-27 (6r51.app's sky composite; MESH_TO_ZONE was the former, the control).
SKY_MATRIX = cover.sky_matrix()
MESH_SAMPLER = ['Repeat', 'Repeat', 'Nearest', 'Nearest']
IDENTITY = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
SKIN_CONTAINER = 'shadowkey-skin-rgb444'
TEXTURE_CONTAINER = 'shadowkey-ztx-indices'
RATE_UNIT = 'shadowkey.sequence.rate'
SKIN_GROUP = 'shadowkey.skin'
SKIN_SOURCE_KIND = 'bmt.shadowkey.skin'
HEADER_KIND = 'bmt.shadowkey.mesh.header'
SEQUENCES_KIND = 'bmt.shadowkey.mesh.sequences'
FRAMES_KIND = 'bmt.shadowkey.mesh.frames'
UNUSED_KIND = 'bmt.shadowkey.mesh.unused-positions'
ZONE_HEADER_KIND = 'bmt.shadowkey.zone.header'
ZONE_CELLS_KIND = 'bmt.shadowkey.zone.cells'
ZONE_PROTOTYPES_KIND = 'bmt.shadowkey.zone.prototypes'
ZONE_SURFACES_KIND = 'bmt.shadowkey.zone.surfaces'
ZONE_FOG_KIND = 'bmt.shadowkey.zone.fog'
ZONE_PLACEMENTS_KIND = 'bmt.shadowkey.zone.placements'
ZONE_TERRAIN_KIND = 'bmt.shadowkey.zone.terrain'
# The terrain document's nodes and meshes per terrain node (0 main, 1 roofs, 2 sky lids): the zone stem plus the suffix.
TERRAIN_SUFFIXES = (' terrain', ' terrain roofs', ' terrain sky lids')
TERRAIN_LAYER_IDS = (None, 'shadowkey.zone.roofs', 'shadowkey.zone.sky-lids')
TERRAIN_LAYER_SOURCE = 'bmt.shadowkey.zone.faces'
LIGHT_ROW_CONTAINER = 'shadowkey-ztx-light-row'
LIGHT_ROW_RECIPE = 'bmt.shadowkey.zone.light-row/1'
TERRAIN_SAMPLER = {'wrapU': 'Repeat', 'wrapV': 'Repeat', 'minFilter': 'Nearest', 'magFilter': 'Nearest'}
PROTOTYPE_KEYS = ('ambientLight', 'padding', 'referenceFloor', 'referenceCeiling', 'floorCorners', 'ceilingCorners',
                  'wallSlots', 'undersideSurface', 'topSurface', 'floorSurface', 'byte33', 'byte34', 'nudge')
SURFACE_KEYS = ('log2U', 'log2V', 'offsetU', 'offsetV', 'flags', 'texture', 'drawnTexture')

REPOSITORY = common.REPOSITORY or os.path.dirname(os.path.dirname(os.path.dirname(common.HERE)))
SAMPLES = os.path.join(REPOSITORY, 'tests', 'BethesdaMultitool.Tests', 'Core', 'Modeling', 'Samples')
DEFAULT_MANIFEST = os.path.join(SAMPLES, 'cut2-shadowkey-cover-manifest.json')
DEFAULT_EXPECTATIONS = os.path.join(SAMPLES, 'cut2-shadowkey-expectations.jsonl')


# --------------------------------------------------------------------------------------------------------------------
# Context
# --------------------------------------------------------------------------------------------------------------------

def add_arguments(parser):
    parser.add_argument('--cover-manifest', help='the cut-2 Shadowkey cover manifest (default: the checked-in one)')
    parser.add_argument('--expectations', help='the cut-2 Shadowkey expectations (default: the checked-in jsonl)')
    parser.add_argument('--root', help='the Shadowkey application directory (default: the artifacts manifest, then RealAssetPaths resolution)')


class Context:
    """What every sample shares: the expectations by (kind, SHA-256), the root, and the pack, records and entity table the
    zone rules need (loaded once, on the first zone)."""

    def __init__(self, expectations_path, manifest_path, root):
        self.expectations_path = expectations_path
        self.manifest_path = manifest_path
        self.root = root
        self.records = {}
        self.rules = None
        if expectations_path and os.path.isfile(expectations_path):
            with open(expectations_path, encoding='utf-8') as f:
                for line in f:
                    record = json.loads(line)
                    if record.get('rules') is not None and record.get('kind') is None:
                        self.rules = record
                        continue
                    self.records.setdefault((record.get('kind'), record.get('sha256')), record)
        self._pack = None
        self._pack_root = None
        self._slot_records = None
        self._entities = None

    def expectation(self, kind, sha256):
        return self.records.get((kind, sha256))

    def zone_tables(self, root):
        """(pack, parsed records by slot, entities) of ``root``, loaded once."""
        if self._pack is None or self._pack_root != root:
            pack = probe.load_pack(root)
            records = {}
            for slot in range(pack['count']):
                data = probe.slot_bytes(pack, slot)
                if data:
                    records[slot] = probe.parse_mesh(data)
            self._pack, self._slot_records, self._entities, self._pack_root = pack, records, probe.load_entities(root), root
        return self._pack, self._slot_records, self._entities

    def describe(self):
        return {'expectations': self.expectations_path,
                'expectationsSha256': sha256_file(self.expectations_path) if self.expectations_path and os.path.isfile(self.expectations_path) else None,
                'expectationRecords': len(self.records), 'coverManifest': self.manifest_path, 'root': self.root}


def load_context(args, manifest):
    gate = manifest.get('gate2') or {}
    expectations = args.expectations or gate.get('expectations') or DEFAULT_EXPECTATIONS
    cover_manifest = args.cover_manifest or (manifest.get('coverManifest') or {}).get('path') or DEFAULT_MANIFEST
    root = args.root or gate.get('root')
    return Context(expectations, cover_manifest, root)


# --------------------------------------------------------------------------------------------------------------------
# Dump access
# --------------------------------------------------------------------------------------------------------------------

def single_payload(recorder, document, kind, label, target_kind=None):
    """The payload of the one native row of ``kind`` (on ``target_kind`` when given); a missing or repeated row is a
    mismatch at ``<label>/presence``."""
    rows = [r for r in common.native_rows(document, kind) if target_kind is None or (r.get('target') or {}).get('kind') == target_kind]
    if len(rows) != 1:
        recorder.fail(label + '/presence', 'presence', '%d native rows of kind %s%s, expected 1' % (
            len(rows), kind, ' on a %s' % target_kind if target_kind else ''))
        return None, None
    return rows[0], common.payload(rows[0])


def ranged_payloads(document, kind):
    """The payloads of every row of ``kind``, ordered by their ``first``."""
    payloads = [common.payload(r) for r in common.native_rows(document, kind)]
    return sorted((p for p in payloads if p is not None), key=lambda p: p.get('first', 0))


def vertex_arrays(primitive):
    vertices = primitive.get('vertices') or []
    n = len(vertices)
    positions = common.as_float32([v['position'] for v in vertices]).reshape(n, 3)
    normals = common.as_float32([v['normal'] for v in vertices]).reshape(n, 3)
    colors = common.as_float32([v['color'] for v in vertices]).reshape(n, 4)
    uvs = common.as_float32([v['texCoord'] for v in vertices]).reshape(n, 2)
    return positions, normals, colors, uvs


def decode_b64(text):
    return base64.b64decode(text) if text else b''


def png_pixels(data):
    """(RGBA uint8 array, mode, palette bytes or None) of a PNG, decoded by Pillow."""
    from PIL import Image
    with Image.open(io.BytesIO(data)) as im:
        im.load()
        mode = im.mode
        palette = bytes(im.getpalette() or []) if mode == 'P' else None
        indices = np.asarray(im, dtype=np.uint8) if mode == 'P' else None
        rgba = np.asarray(im.convert('RGBA'), dtype=np.uint8)
    return rgba, mode, palette, indices


def standard_png(image):
    source = (image or {}).get('source') or {}
    standard = (source.get('standardPayload') or {}).get('payload') or {}
    return decode_b64(standard.get('content')), standard.get('container')


def original_bytes(image):
    source = (image or {}).get('source') or {}
    original = source.get('original') or {}
    return decode_b64(original.get('content')), original


def owner_positions(record, frame, owners):
    """The owners' frame-``frame`` positions as the documents show them (x negated, ``cover.drawn_positions``)."""
    return np.asarray(cover.drawn_positions(record, frame, owners), dtype=np.float32).reshape(-1, 3)


def drawn_triangles(record):
    """The faces' UV index triples in shown corner order (T0, T2, T1), ``cover.drawn_triangles``."""
    return cover.drawn_triangles(record)


def nibble_rgba(block, factor=17, keyed=False):
    """The skin's RGBA with each 4-bit channel times ``factor`` (17 is the plan's rule; 16 is the control); with ``keyed``
    a texel equal to 0x0F0F on all 16 bits has alpha 0 (the game's mesh color key)."""
    texels = np.frombuffer(block, dtype='<u2').astype(np.int64)
    out = np.empty((len(texels), 4), dtype=np.uint8)
    out[:, 0] = ((texels >> 8) & 15) * factor
    out[:, 1] = ((texels >> 4) & 15) * factor
    out[:, 2] = (texels & 15) * factor
    out[:, 3] = 255
    if keyed:
        out[texels == probe.MAGENTA_444, 3] = 0
    return out


def has_key(block):
    """Whether a displayed skin block holds the color key 0x0F0F (its material is then Mask)."""
    return probe.MAGENTA_444 in struct.unpack('<%dH' % (len(block) // 2), block)


# --------------------------------------------------------------------------------------------------------------------
# Slots
# --------------------------------------------------------------------------------------------------------------------

class SlotSource:
    """One record decoded by the cover tool's decoder, with the document rules applied once."""

    def __init__(self, data, name):
        self.data = data
        self.name = name
        self.sha256 = sha256_bytes(data)
        self.record = probe.parse_mesh(data)
        self.owners = cover.uv_owners(self.record)
        self.unused = cover.unused_vertices(self.record)
        self.closed, self.volume = cover.winding(self.record)
        self.animated = self.record['frames'] > 1
        self.skins = self.record['skins']
        self.shown = cover.shown_skin_blocks(self.record)


def slot_fields(recorder, source, document, pin_sha256):
    """A1 over one slot document (see the module docstring)."""
    record = source.record
    if pin_sha256 is not None:
        recorder.equal('identity/source', source.sha256, pin_sha256)
    recorder.equal('identity/format', document.get('sourceFormat'), MESH_FORMAT)
    recorder.equal('identity/name', document.get('name'), source.name)
    recorder.equal('identity/provenance', (document.get('sourceProvenance') or {}).get('sha256'), source.sha256)
    _, header = single_payload(recorder, document, HEADER_KIND, 'header', 'Document')
    if header is not None:
        expected = {'tag': probe.MESH_TAG, 'frames': record['frames'], 'vertices': record['vertices'], 'uvCount': record['uv_count'],
                    'faceCount': record['face_count'], 'coordinates': 3 * record['vertices'], 'trailer': probe.MESH_TRAILER,
                    'textureHeader': 'Counted' if record['texture_header'] == 'counted' else 'Uncounted',
                    'skins': record['skins'], 'width': record['width'], 'height': record['height'],
                    'byteLength': len(source.data), 'sha256': source.sha256, 'unusedVertices': len(source.unused),
                    'closed': source.closed, 'signedVolumeX6': source.volume}
        for key, value in expected.items():
            recorder.equal('header/' + key, header.get(key), value)
        sections = [[s.get('name'), s.get('offset'), s.get('length')] for s in header.get('sections') or []]
        recorder.equal('header/sections', sections, cover.mesh_sections(record))
    _, sequences = single_payload(recorder, document, SEQUENCES_KIND, 'sequences', 'Document')
    if sequences is not None:
        actual = [[s.get('start'), s.get('end'), s.get('rate'), s.get('length')] for s in sequences.get('sequences') or []]
        recorder.equal('sequences', actual, [[s, e, r, e - s] for s, e, r in record['sequences']])
        recorder.equal('sequences/rateUnit', sequences.get('rateUnit'), RATE_UNIT)
    row, frames = single_payload(recorder, document, FRAMES_KIND, 'frames', 'Primitive')
    if frames is not None:
        offsets = record['offsets']
        block = source.data[offsets['positions']:offsets['uvs']]
        recorder.equal('frames/frames', frames.get('frames'), record['frames'])
        recorder.equal('frames/vertices', frames.get('vertices'), record['vertices'])
        recorder.equal('frames/positionsSha256', frames.get('positionsSha256'), sha256_bytes(block))
        recorder.equal('frames/unusedVertices', frames.get('unusedVertices'), source.unused)
        recorder.equal('frames/target', [row['target'].get('index'), row['target'].get('primitiveIndex')], [0, 0])
        if row.get('hasRawContent'):
            recorder.equal('frames/rawContent', sha256_bytes(decode_b64(row.get('rawContent'))), sha256_bytes(block))
    units = document.get('units') or {}
    recorder.equal('units', [units.get('metersPerUnit'), units.get('provenance')], [METERS_PER_UNIT, 'Assumed'])
    basis = document.get('sourceBasis') or {}
    recorder.equal('basis', {k: basis.get(k) for k in MESH_BASIS}, MESH_BASIS)
    skins = source.skins
    names = [source.name] if skins == 1 else ['%s.skin%02d' % (source.name, k) for k in range(skins)]
    nodes = document.get('nodes') or []
    meshes = document.get('meshes') or []
    recorder.equal('document/counts', {'nodes': len(nodes), 'meshes': len(meshes), 'images': len(document.get('images') or []),
                                       'materials': len(document.get('materials') or []), 'samplers': len(document.get('samplers') or []),
                                       'animations': len(document.get('animations') or []), 'palettes': len(document.get('palettes') or []),
                                       'skins': len(document.get('skins') or [])},
                   {'nodes': skins, 'meshes': skins, 'images': skins, 'materials': skins, 'samplers': 1,
                    'animations': len(record['sequences']) if source.animated else 0, 'palettes': 0, 'skins': 0})
    scenes = document.get('scenes') or []
    recorder.equal('document/sceneRoots', [s.get('rootNodeIndices') for s in scenes], [list(range(skins))])
    recorder.equal('document/nodes', [[n.get('name'), n.get('meshIndex'), n.get('children')] for n in nodes],
                   [[names[k], k, []] for k in range(skins)])
    recorder.equal('document/meshes', [[m.get('name'), len(m.get('primitives') or []), [(p.get('materialIndex')) for p in m.get('primitives') or []]]
                                       for m in meshes], [[names[k], 1, [k]] for k in range(skins)])
    layers = [[l.get('id'), l.get('members'), l.get('defaultOn'), l.get('sourceKind'), l.get('exclusiveGroup')]
              for l in document.get('layerSets') or []]
    recorder.equal('document/layerSets', layers, [] if skins == 1 else
                   [['skin%02d' % k, [k], k == 0, SKIN_SOURCE_KIND, SKIN_GROUP] for k in range(skins)])
    materials = [[m.get('baseColor'), (m.get('texture') or {}).get('imageIndex'), m.get('alphaMode'), m.get('doubleSided'), m.get('unlit')]
                 for m in document.get('materials') or []]
    recorder.equal('document/materials', materials,
                   [[[1, 1, 1, 1], k, 'Mask' if has_key(source.shown[k]) else 'Opaque', False, True] for k in range(skins)])
    recorder.equal('document/samplers', [[s.get('wrapU'), s.get('wrapV'), s.get('minFilter'), s.get('magFilter')]
                                         for s in document.get('samplers') or []], [MESH_SAMPLER])
    for k, image in enumerate((document.get('images') or [])[:skins]):
        block = source.shown[k]
        data, original = original_bytes(image)
        source_row = image.get('source') or {}
        recorder.equal('images/%d/original' % k, [source_row.get('container'), original.get('container'), original.get('sha256'), sha256_bytes(data)],
                       [SKIN_CONTAINER, SKIN_CONTAINER, sha256_bytes(block), sha256_bytes(block)])
        descriptor = source_row.get('descriptor') or {}
        recorder.equal('images/%d/descriptor' % k, [descriptor.get('width'), descriptor.get('height'), descriptor.get('bitsPerPixel')],
                       [record['width'], cover.shown_rows(record['width'], record['height']), 16])
    animations = document.get('animations') or []
    if source.animated:
        for c, clip in enumerate(animations[:len(record['sequences'])]):
            start, end, rate = record['sequences'][c]
            recorder.equal('clips/%d/name' % c, clip.get('name'), 'seq%02d' % c)
            recorder.equal('clips/%d/duration' % c, clip.get('durationSeconds'), None)
            timing = clip.get('timing') or {}
            recorder.equal('clips/%d/timing' % c, [timing.get('framesPerSecond'), timing.get('rawRate'), timing.get('rawRateUnit'), timing.get('provenance')],
                           [cover.sequence_speed(rate) / 256, rate, RATE_UNIT, 'ReverseEngineered'])
            extras = json.loads(clip['extrasJson']) if clip.get('extrasJson') else None
            recorder.equal('clips/%d/extras' % c, extras, {'start': start, 'end': end, 'rate': rate})
            tracks = clip.get('morphTracks') or []
            recorder.equal('clips/%d/tracks' % c, [[t.get('nodeIndex'), t.get('targetCount'), t.get('interpolation')] for t in tracks],
                           [[k, record['frames'] - 1, 'Step'] for k in range(skins)])
            others = [len(clip.get(key) or []) for key in ('transformTracks', 'matrixTracks', 'eulerRotationTracks', 'propertyTracks', 'morphTargetTracks')]
            recorder.equal('clips/%d/otherTracks' % c, others, [0, 0, 0, 0, 0])
    recorder.equal('diagnostics', sorted({d.get('code') for d in document.get('diagnostics') or []}),
                   cover.mesh_diagnostics(record, 'standalone'))


def slot_geometry(recorder, source, document, rgba_factor=17):
    """A3 over one slot document (see the module docstring); ``rgba_factor`` 16 is the x16 control's oracle."""
    record = source.record
    owners = np.asarray(source.owners, dtype=np.int64)
    base = owner_positions(record, 0, source.owners)
    uv = cover.texcoords(record).reshape(-1, 2)
    triangles = drawn_triangles(record)
    targets = None
    if source.animated:
        targets = np.stack([owner_positions(record, f, source.owners) for f in range(1, record['frames'])])
    meshes = document.get('meshes') or []
    for k in range(min(source.skins, len(meshes))):
        primitives = meshes[k].get('primitives') or []
        if not primitives:
            recorder.fail('meshes/%d/presence' % k, 'presence', 'the skin mesh has no primitive')
            continue
        primitive = primitives[0]
        label = 'meshes/%d' % k
        positions, normals, colors, uvs = vertex_arrays(primitive)
        recorder.floats(label + '/positions', positions, base)
        recorder.floats(label + '/texCoords', uvs, uv)
        recorder.floats(label + '/normals', normals, np.zeros_like(base))
        recorder.floats(label + '/colors', colors, np.ones((len(base), 4), dtype=np.float32))
        recorder.equal(label + '/normalMode', primitive.get('normalMode'), 'Flat')
        recorder.ints(label + '/indices', primitive.get('indices') or [], triangles)
        points = primitive.get('pointIndices') or {}
        recorder.equal(label + '/pointCount', points.get('pointCount'), record['vertices'])
        recorder.ints(label + '/pointIndices', points.get('values') or [], owners)
        morphs = primitive.get('morphTargets') or []
        if targets is None:
            recorder.equal(label + '/targets/count', len(morphs), 0)
            continue
        recorder.equal(label + '/targets/names', [m.get('name') for m in morphs], ['frame %03d' % f for f in range(1, record['frames'])])
        recorder.equal(label + '/targets/positionDeltas', sorted({len(m.get('positionDeltas') or []) for m in morphs}), [0] if morphs else [])
        lengths = [len(m.get('absolutePositions') or []) if m.get('absolutePositions') is not None else None for m in morphs]
        if len(morphs) == len(targets) and all(n == len(base) for n in lengths):
            actual = common.as_float32([m['absolutePositions'] for m in morphs]).reshape(targets.shape)
            recorder.floats(label + '/targets/absolutePositions', actual, targets)
        else:
            recorder.fail(label + '/targets/absolutePositions', 'presence', 'targets with absolute positions of lengths %s, expected %d of %d'
                          % (common.short(lengths), len(targets), len(base)))
    if source.animated:
        for c, clip in enumerate((document.get('animations') or [])[:len(record['sequences'])]):
            times, weights = cover.clip_arrays(record, record['sequences'][c])
            for t, track in enumerate(clip.get('morphTracks') or []):
                recorder.floats('clips/%d/tracks/%d/times' % (c, t), track.get('times') or [], times)
                recorder.floats('clips/%d/tracks/%d/weights' % (c, t), track.get('weights') or [], weights)
    for k, image in enumerate((document.get('images') or [])[:source.skins]):
        block = source.shown[k]
        png, container = standard_png(image)
        if container != 'png' or not png:
            recorder.fail('images/%d/rgba' % k, 'presence', 'no PNG standard payload (container %r)' % container)
            continue
        rgba, mode, palette, _ = png_pixels(png)
        recorder.ints('images/%d/rgba' % k, rgba.reshape(-1, 4), nibble_rgba(block, rgba_factor, keyed=True))
        distinct = len(set(np.frombuffer(block, dtype='<u2').tolist()))
        recorder.equal('images/%d/colors' % k, len(palette) // 3 if mode == 'P' else None, distinct if distinct <= 256 else None)
    unused_rows = ranged_payloads(document, UNUSED_KIND)
    stream = [record['positions'][3 * (f * record['vertices'] + v) + c] for f in range(record['frames']) for v in source.unused for c in range(3)]
    actual = [value for row in unused_rows for value in row.get('values') or []]
    recorder.ints('unusedPositions', actual, stream)


def slot_expectation_record(source):
    """What ``shadowkey_cover.slot_expectation`` writes for these bytes, recomputed now (the probe verdict included)."""
    data = source.data
    kind, confidence, text = probe.probe_mesh(data[:probe.PROBE_BYTES], len(data), cover.complete_for(len(data)))
    result = cover.mesh_expectation(source.record, 'standalone')
    result['probe'] = {'kind': kind, 'confidence': confidence, 'complete': cover.complete_for(len(data)),
                       'evidence': text if kind != 'NotAModel' else None}
    return result


def compare_expectations(check, computed, record, keys):
    """The runtime decode against the checked-in expectations record, key by key (kind ``expectations``: a difference is
    the oracle and the checked-in file disagreeing, not the reader)."""
    if record is None:
        check.skip('no checked-in expectations record for this payload (a synthetic set, or a row outside the cover)')
        return
    recorder = common.Recorder(check)
    for key in keys:
        if common.normalized(computed.get(key)) != common.normalized(record.get(key)):
            recorder.fail('expectations/' + key, 'expectations', 'runtime decode %s, checked-in record %s'
                          % (common.short(computed.get(key)), common.short(record.get(key))))
        else:
            recorder.compared += 1
    recorder.done('the runtime decode reproduces the checked-in record (%s)' % ', '.join(keys))


SLOT_EXPECTATION_KEYS = ('header', 'sections', 'coverage', 'document', 'digests', 'diagnostics', 'probe')
CHECK_A1 = 'A1 fields: identity, native rows, document shape, units and basis, clips, images, diagnostics'
CHECK_A2 = 'A2 coverage: the census equals the independent section list'
CHECK_A3 = 'A3 geometry: every typed array against the independent decoder'
CHECK_EXPECTATIONS = 'expectations: the runtime decode reproduces the checked-in cover expectations'


def check_slot(result, source, document, info, pin_sha256, expectation):
    """The four slot checks; returns them by name (A1, A2, A3, expectations)."""
    a1 = common.Recorder(result.check(CHECK_A1))
    slot_fields(a1, source, document, pin_sha256)
    a1.done('%d frames, %d vertices, %d UVs, %d skins, %d sequences' % (
        source.record['frames'], source.record['vertices'], source.record['uv_count'], source.skins, len(source.record['sequences'])))
    a2 = common.Recorder(result.check(CHECK_A2))
    expected_census = [tuple(row) for row in cover.mesh_coverage(source.record)]
    common.compare_coverage(a2, info, expected_census)
    a2.done('%d census elements' % len(expected_census))
    a3 = common.Recorder(result.check(CHECK_A3))
    slot_geometry(a3, source, document)
    a3.done('%d skin mesh(es), %d targets, %d clips' % (source.skins, source.record['frames'] - 1 if source.animated else 0,
                                                      len(source.record['sequences']) if source.animated else 0))
    expectations = result.check(CHECK_EXPECTATIONS)
    compare_expectations(expectations, slot_expectation_record(source), expectation, SLOT_EXPECTATION_KEYS)
    return {'A1': a1.check, 'A2': a2.check, 'A3': a3.check, 'expectations': expectations}


CONTROL_SLOT_WORD = 'A1 (slot): one position word changed in a copy of the source record'
CONTROL_SLOT_VERTEX = 'A3 (slot): one UV-domain vertex moved in a copy of the dump'
CONTROL_SLOT_X16 = 'A3 (slot): skin texels expanded as nibble x16 in the oracle'
CONTROL_SLOT_KEY = 'A3 (slot): the derived final key removed from the first clip in a copy of the dump'
SLOT_CONTROLS = (CONTROL_SLOT_WORD, CONTROL_SLOT_VERTEX, CONTROL_SLOT_X16, CONTROL_SLOT_KEY, common.CONTROL_CENSUS)


def run_slot_control(name, sample_id, source, document, info, pristine, work_dir):
    """One slot control: the SAME check function on a mutated copy (or under the mutated rule), judged at its label."""
    os.makedirs(work_dir, exist_ok=True)
    if name == common.CONTROL_CENSUS:
        return common.run_census_control(sample_id, info, [tuple(r) for r in cover.mesh_coverage(source.record)], pristine['A2'], work_dir)
    probe_result = HopResult('A-control', sample_id)
    if name == CONTROL_SLOT_WORD:
        control = common.control_record(name, 'frames/positionsSha256')
        mutated = bytearray(source.data)
        at = source.record['offsets']['positions']
        mutated[at] ^= 0x01
        path = common.write_bytes(os.path.join(work_dir, 'control-position-word.bin'), bytes(mutated))
        recorder = common.Recorder(probe_result.check(CHECK_A1 + ' (control)'))
        slot_fields(recorder, SlotSource(bytes(mutated), source.name), document, None)
        control['detail'] = 'the low bit of the position word at byte %d flipped in %s' % (at, path)
        control['files'] = {'source': path, 'sourceSha256': sha256_file(path)}
        return common.control_verdict(control, recorder.check, pristine['A1'], 'frames/positionsSha256', 'value')
    if name == CONTROL_SLOT_VERTEX:
        control = common.control_record(name, 'meshes/0/positions')
        mutated = json.loads(json.dumps(document))
        vertex = mutated['meshes'][0]['primitives'][0]['vertices'][0]
        vertex['position'][0] = float(np.float32(vertex['position'][0]) + np.float32(1))
        path = common.write_json(os.path.join(work_dir, 'control-vertex-moved.json'), {'schemaVersion': 1, 'document': mutated})
        recorder = common.Recorder(probe_result.check(CHECK_A3 + ' (control)'))
        slot_geometry(recorder, source, mutated)
        control['detail'] = 'vertex 0 of mesh 0 moved by +1 in x in %s' % path
        control['files'] = {'dump': path, 'dumpSha256': sha256_file(path)}
        return common.control_verdict(control, recorder.check, pristine['A3'], 'meshes/0/positions', 'value')
    if name == CONTROL_SLOT_X16:
        control = common.control_record(name, 'images/0/rgba')
        block = source.shown[0]
        if np.array_equal(nibble_rgba(block, 16), nibble_rgba(block, 17)):
            control['detail'] = 'not applicable: every nibble of skin 0 is 0, so x16 and x17 agree'
            return control
        recorder = common.Recorder(probe_result.check(CHECK_A3 + ' (control)'))
        slot_geometry(recorder, source, document, rgba_factor=16)
        control['detail'] = 'skin 0 expected as nibble x16 instead of x17'
        return common.control_verdict(control, recorder.check, pristine['A3'], 'images/0/rgba', 'value')
    if name == CONTROL_SLOT_KEY:
        control = common.control_record(name, 'clips/0/tracks/0/times')
        animations = document.get('animations') or []
        if not source.animated or not animations or not animations[0].get('morphTracks'):
            control['detail'] = 'not applicable: a one-frame record carries no clip'
            return control
        mutated = json.loads(json.dumps(document))
        track = mutated['animations'][0]['morphTracks'][0]
        keys = len(track['times'])
        track['times'] = track['times'][:-1]
        track['weights'] = track['weights'][:len(track['weights']) - len(track['weights']) // keys]
        path = common.write_json(os.path.join(work_dir, 'control-final-key.json'), {'schemaVersion': 1, 'document': mutated})
        recorder = common.Recorder(probe_result.check(CHECK_A3 + ' (control)'))
        slot_geometry(recorder, source, mutated)
        control['detail'] = 'the derived final key of track 0 of clip 0 removed (%d keys left) in %s' % (keys - 1, path)
        control['files'] = {'dump': path, 'dumpSha256': sha256_file(path)}
        return common.control_verdict(control, recorder.check, pristine['A3'], 'clips/0/tracks/0/times', 'shape')
    raise ValueError(name)


# --------------------------------------------------------------------------------------------------------------------
# Zones
# --------------------------------------------------------------------------------------------------------------------

class ZoneSource:
    """One zone's files decoded by the cover tool's decoder: the parsed structures, the terrain triangles of the
    independent face rule (``shadowkey_cover.terrain_triangles``) and the meshes they make, and every field of
    ``shadowkey_cover.zone_expectation`` (the facts the checks compare with)."""

    def __init__(self, root, stem, context):
        self.root = root
        self.stem = stem
        self.files = {}
        for family in cover.ZONE_FAMILIES + ('.sta',):
            path = os.path.join(root, stem + family)
            if os.path.isfile(path):
                self.files[stem + family] = probe.read(path)
        models = os.path.join(root, stem + '_models.txt')
        self.files[stem + '_models.txt'] = probe.read(models)
        self.inflated = {}
        for family in probe.COMPRESSED_FAMILIES:
            data = self.files.get(stem + family)
            if data is None:
                raise OracleError('%s%s is absent' % (stem, family))
            payload, _, error = probe.inflate_envelope(data)
            if error:
                raise OracleError('%s%s: %s' % (stem, family, error))
            self.inflated[family] = payload
        self.zmp = probe.parse_zmp(self.inflated['.zmp'])
        self.zcp = probe.parse_zcp(self.inflated['.zcp'])
        self.palette = self.files[stem + '.pal']
        self.zlu = self.inflated['.zlu']
        self.ztx = self.inflated['.ztx']
        self.textures = [self.ztx[1 + 16384 * n:1 + 16384 * (n + 1)] for n in range(self.ztx[0])]
        self.sky_payload = self.inflated['.zsk']
        self.sky_variant = probe.sky_variant(self.sky_payload)
        self.sky = probe.parse_mesh(self.sky_payload, self.sky_variant)
        self.sky_owners = cover.uv_owners(self.sky)
        self.entities = probe.parse_ent(self.files[stem + '.ent'])
        self.surfaces = probe.parse_sur(self.files[stem + '.sur'])
        self.surface_rows = cover.zone_surfaces(self.files[stem + '.sur'])
        pack, records, entity_table = context.zone_tables(root)
        self.records = records
        self.facts = cover.zone_expectation(root, stem, pack, records, entity_table)
        self.terrain = cover.terrain_triangles(self.zmp, self.zcp, self.surface_rows)
        self.terrain_meshes = terrain_meshes(self.terrain, stem)
        self.zmp_sha256 = sha256_bytes(self.files[stem + '.zmp'])


def terrain_meshes(terrain, stem):
    """The terrain meshes the reader writes (``ShadowkeyZoneTerrain``), from the oracle's triangles in emission order:
    per terrain node (0 main, 1 roofs, 2 sky lids) the primitives in first-use order of (kind, texture, row), named
    ``kind/ztxNN/rRR``, each holding the three vertices of every one of its triangles in emission order (position
    (x, row, height), texture coordinate (U / 256, V / 256)) and naming the variant material it binds."""
    nodes = ({}, {}, {})
    for record in terrain['records']:
        node, kind, texture, row = record[:4]
        primitive = nodes[node].setdefault((kind, texture, row), {
            'name': '%s/ztx%02d/r%02d' % (cover.FACE_KINDS[kind], texture, row),
            'material': variant_name(stem, texture, row), 'positions': [], 'texCoords': []})
        for m in range(3):
            x, r, h, u, v = record[4 + 5 * m:9 + 5 * m]
            primitive['positions'].append((x, r, h))
            primitive['texCoords'].append((u / 256.0, v / 256.0))
    return [list(node.values()) for node in nodes]


def variant_name(stem, texture, row):
    """A light-row variant's material and image name, ``<stem>.ztxNN@rRR``."""
    return '%s.ztx%02d@r%02d' % (stem, texture, row)


def is_variant_name(name, stem):
    text = str(name or '').lower()
    return text.startswith((stem + '.ztx').lower()) and '@r' in text


def nested_counts(counts):
    """The oracle's ``node/kind`` counts as the terrain row states them: every node, each with its non-zero kinds."""
    nested = {node: {} for node in cover.TERRAIN_NODES}
    for label, count in counts.items():
        node, kind = label.split('/')
        nested[node][kind] = count
    return nested


def terrain_nodes(meshes):
    """The composed node index of each terrain node: the terrain placement comes first, so main is 0, then the roofs
    and the sky lids nodes that hold a triangle; None for an absent one."""
    indices, following = [0, None, None], 1
    for n in (1, 2):
        if meshes[n]:
            indices[n] = following
            following += 1
    return indices


def mesh_positions(primitives):
    return [p for primitive in primitives for p in primitive['positions']]


def rotated_floors(zcp):
    """The control's .zcp: every floor corner order rotated by one slot."""
    return [dict(r, floor=tuple(r['floor'][1:]) + (r['floor'][0],)) for r in zcp]


def named(elements, name):
    """(index, element) of the one element of ``elements`` named ``name`` (letter case ignored), else (None, None)."""
    hits = [(i, e) for i, e in enumerate(elements) if str(e.get('name', '')).lower() == name.lower()]
    return hits[0] if len(hits) == 1 else (None, None)


def element_name(elements, index):
    """The lower-case name of ``elements[index]``, or the index itself when it names no element."""
    return str(elements[index].get('name', '')).lower() if isinstance(index, int) and 0 <= index < len(elements) else index


def top_down(stored):
    """A .ztx texture's 16,384 indices top row first (the file stores the bottom row first)."""
    return np.frombuffer(b''.join(reversed([stored[128 * r:128 * (r + 1)] for r in range(128)])), dtype=np.uint8)


def light_row_palette(zlu, row):
    """A light-row variant's PLTE: .zlu row ``row``'s 256 0x0RGB entries, each 4-bit channel times 17."""
    entries = struct.unpack_from('<256H', zlu, 512 * row)
    return [c for e in entries for c in (((e >> 8) & 15) * 17, ((e >> 4) & 15) * 17, (e & 15) * 17)]


def mesh_by_suffix(document, suffix):
    hits = [(i, m) for i, m in enumerate(document.get('meshes') or []) if str(m.get('name', '')).endswith(suffix)]
    return hits[0] if len(hits) == 1 else (None, None)


def node_by_name(document):
    nodes = {}
    for index, node in enumerate(document.get('nodes') or []):
        nodes.setdefault(node.get('name'), (index, node))
    return nodes


def zone_fields(recorder, zone, document, pin_sha256, pins):
    """A1 over one zone document (see the module docstring)."""
    facts = zone.facts
    if pin_sha256 is not None:
        recorder.equal('identity/source', zone.zmp_sha256, pin_sha256)
    for name, pin in sorted((pins or {}).items()):
        data = zone.files.get(name)
        recorder.equal('identity/files/' + name, [len(data), sha256_bytes(data)] if data is not None else None, [pin.get('size'), pin.get('sha256')])
    recorder.equal('identity/format', document.get('sourceFormat'), ZONE_FORMAT)
    recorder.equal('identity/provenance', (document.get('sourceProvenance') or {}).get('sha256'), zone.zmp_sha256)
    _, header = single_payload(recorder, document, ZONE_HEADER_KIND, 'header', 'Document')
    if header is not None:
        grid = facts['grid']
        recorder.equal('header/grid', [header.get(k) for k in ('stem', 'name', 'author', 'description', 'width', 'height')],
                       [zone.stem, grid['name'], grid['author'], grid['description'], grid['width'], grid['height']])
        expected_files = {name: {'size': len(data), 'sha256': sha256_bytes(data)} for name, data in zone.files.items()
                          if not name.endswith('_models.txt')}
        actual_files = {name: value for name, value in (header.get('files') or {}).items() if name in expected_files}
        recorder.equal('header/files', actual_files, expected_files)
    _, cells = single_payload(recorder, document, ZONE_CELLS_KIND, 'cells', 'Document')
    if cells is not None:
        columns = list(zip(*zone.zmp['cells'])) if zone.zmp['cells'] else [[], [], [], []]
        recorder.equal('cells/grid', [cells.get('width'), cells.get('height'), cells.get('blocked'), cells.get('blockedFlag')],
                       [zone.zmp['width'], zone.zmp['height'], sum(1 for c in zone.zmp['cells'] if c[0] & probe.BLOCKED_FLAG), probe.BLOCKED_FLAG])
        for key, column in (('flags', 0), ('flags2', 1), ('raw', 2), ('prototype', 3)):
            recorder.ints('cells/' + key, cells.get(key) or [], list(columns[column]))
    prototypes = ranged_payloads(document, ZONE_PROTOTYPES_KIND)
    merged = {key: [value for row in prototypes for value in row.get(key) or []] for key in PROTOTYPE_KEYS}
    recorder.equal('prototypes/count', len(merged['ambientLight']), len(zone.zcp))
    if len(merged['ambientLight']) == len(zone.zcp):
        # The fields read from 6R51.APP (payload version 2): byte 0 the ambient light, the u16 at 34 is byte 34 then
        # the nudge (byte 35), the probe's four edge bytes are the underside, top and floor surfaces and byte 33.
        expected = {
            'ambientLight': [r['shade'] for r in zone.zcp], 'padding': [r['pad'] for r in zone.zcp],
            'referenceFloor': [r['ref'][0] for r in zone.zcp], 'referenceCeiling': [r['ref'][1] for r in zone.zcp],
            'floorCorners': [list(r['floor']) for r in zone.zcp], 'ceilingCorners': [list(r['ceiling']) for r in zone.zcp],
            'wallSlots': [list(r['slots']) for r in zone.zcp], 'undersideSurface': [r['edges'][0] for r in zone.zcp],
            'topSurface': [r['edges'][1] for r in zone.zcp], 'floorSurface': [r['edges'][2] for r in zone.zcp],
            'byte33': [r['edges'][3] for r in zone.zcp], 'byte34': [r['extra'] & 0xFF for r in zone.zcp],
            'nudge': [r['extra'] >> 8 for r in zone.zcp]}
        for key in PROTOTYPE_KEYS:
            recorder.ints('prototypes/' + key, merged[key], expected[key])
    _, surfaces = single_payload(recorder, document, ZONE_SURFACES_KIND, 'surfaces', 'Document')
    if surfaces is not None:
        rows = surfaces.get('surfaces') or []
        # Every field is settled since the zone textures (6R51.APP, 2026-10-26): the u and v shifts, the offsets, the
        # flags, byte 7 as stored and the texture the drawer uses (byte 7 loaded signed, clamped to 0).
        recorder.equal('surfaces/rows', [[r.get(key) for key in SURFACE_KEYS] for r in rows],
                       [list(decoded[:5]) + [raw[7], decoded[5]] for raw, decoded in zip(zone.surfaces, zone.surface_rows)])
    _, terrain_row = single_payload(recorder, document, ZONE_TERRAIN_KIND, 'terrain/row', 'Document')
    if terrain_row is not None:
        terrain = zone.terrain
        nodes = terrain_nodes(zone.terrain_meshes)
        expected = {
            'faces': nested_counts(terrain['faces']), 'triangles': nested_counts(terrain['triangles']),
            'kept': terrain['kept'], 'invertedDropped': terrain['invertedDropped'], 'invertedKept': terrain['invertedKept'],
            'edgeOn': terrain['edgeOn'], 'degenerate': terrain['degenerate'],
            'variants': [[texture, row, len(zone.textures) + i, i] for i, (texture, row) in enumerate(terrain['variants'])],
            'nodes': {'main': nodes[0], 'roofs': nodes[1], 'skyLids': nodes[2]}}
        for key, value in expected.items():
            recorder.equal('terrain/row/' + key, terrain_row.get(key), value)
    _, fog = single_payload(recorder, document, ZONE_FOG_KIND, 'fog', 'Document')
    if fog is not None:
        table = zone.inflated['.zfg']
        entry = struct.unpack_from('<H', table, 2 * (15 * 4096 + 0xFFF))[0] if len(table) == 131072 else None
        recorder.equal('fog', [fog.get('sha256'), fog.get('fogRgb444')],
                       [sha256_bytes(table), [(entry >> 8) & 15, (entry >> 4) & 15, entry & 15] if entry is not None else None])
    placements = ranged_payloads(document, ZONE_PLACEMENTS_KIND)
    records = [r for row in placements for r in row.get('records') or []]
    rows = facts['placements']['rows']
    recorder.equal('placements/count', len(records), len(zone.entities))
    if len(records) == len(zone.entities) == len(rows):
        actual = [[r.get('index'), r.get('rawX'), r.get('rawY'), r.get('rawZ'), r.get('angles'), r.get('rawScale'), r.get('entity'),
                   r.get('name'), r.get('script'), r.get('slot'), r.get('resolved')] for r in records]
        expected = [[i, e['x'], e['y'], e['z'], list(e['angles']), e['scale'], e['entity'], e['name'], e['script'], row[1], bool(row[2])]
                    for i, (e, row) in enumerate(zip(zone.entities, rows))]
        first = next((i for i in range(len(actual)) if common.normalized(actual[i]) != common.normalized(expected[i])), None)
        recorder.compared += 1
        if first is not None:
            recorder.fail('placements/records', 'value', 'first difference at record %d: reader %s, oracle %s' % (
                first, common.short(actual[first]), common.short(expected[first])))
    units = document.get('units') or {}
    recorder.equal('units', [units.get('metersPerUnit'), units.get('provenance')], [METERS_PER_UNIT, 'Assumed'])
    basis = document.get('sourceBasis') or {}
    recorder.equal('basis', {k: basis.get(k) for k in ZONE_BASIS}, ZONE_BASIS)
    nodes = node_by_name(document)
    all_nodes = document.get('nodes') or []
    meshes = document.get('meshes') or []
    terrain = nodes.get('terrain')
    sky = nodes.get('sky')
    # The terrain document is the first placement: its root node (with the main mesh when a main triangle is drawn) at
    # index 0 holding the roofs and sky lids nodes that have a triangle, each with its own mesh, then the helper root.
    root_index, root = named(all_nodes, zone.stem + TERRAIN_SUFFIXES[0])
    children = [c for c in (root or {}).get('children') or []]
    recorder.equal('structure/terrain', [
        terrain[1].get('localTransform') if terrain else None, terrain[1].get('children') if terrain else None, root_index,
        element_name(meshes, (root or {}).get('meshIndex')),
        [[element_name(all_nodes, c),
          element_name(meshes, all_nodes[c].get('meshIndex')) if isinstance(c, int) and 0 <= c < len(all_nodes) else None]
         for c in children]],
        [IDENTITY, [0], 0, (zone.stem + TERRAIN_SUFFIXES[0]).lower() if zone.terrain_meshes[0] else None,
         [[(zone.stem + TERRAIN_SUFFIXES[n]).lower()] * 2 for n in (1, 2) if zone.terrain_meshes[n]]])
    layers = {layer.get('id'): layer for layer in document.get('layerSets') or []}
    actual_layers, expected_layers = [], []
    for n in (1, 2):
        layer = layers.get(TERRAIN_LAYER_IDS[n])
        actual_layers.append(None if layer is None else [
            [element_name(all_nodes, m) for m in layer.get('members') or []], layer.get('defaultOn'), layer.get('sourceKind'),
            layer.get('exclusiveGroup')])
        expected_layers.append([[(zone.stem + TERRAIN_SUFFIXES[n]).lower()], True, TERRAIN_LAYER_SOURCE, None]
                               if zone.terrain_meshes[n] else None)
    recorder.equal('structure/terrainLayerSets', actual_layers, expected_layers)
    recorder.equal('structure/sky', [sky[1].get('localTransform') if sky else None,
                                     ((sky[1].get('presentation') or {}).get('isSky')) if sky else None,
                                     mesh_by_suffix(document, ' sky')[0] is not None],
                   [SKY_MATRIX, True, True])
    recorder.equal('structure/palettes', len(document.get('palettes') or []), 1)
    recorder.equal('diagnostics', sorted({d.get('code') for d in document.get('diagnostics') or []}), facts['diagnostics'])


def placement_matrix(rotation, x, y, z):
    """The row-major 16 entries of the placement matrix: 6r51.app's composite (``cover.placement_rotation``, nine
    entries row-major) plus the translation (x, y, s16(z) - 64)."""
    r = rotation
    return [r[0], r[1], r[2], 0, r[3], r[4], r[5], 0, r[6], r[7], r[8], 0, x, y, cover.s16(z) - cover.PLACED_ORIGIN_DROP, 1]


def legacy_matrix(m00, m01, raw_scale, x, y, z):
    """The A3 legacy control's oracle: the (x, y, z) to (x, z, y) map with +yaw ([[m00, -m01, 0], [0, 0, s],
    [m01, m00, 0]]) and the drawn translation."""
    s = float(np.float32(raw_scale / 256.0))
    return [m00, -m01, 0, 0, 0, 0, s, 0, m01, m00, 0, 0, x, y, cover.s16(z) - cover.PLACED_ORIGIN_DROP, 1]


def close_float32(actual, expected, exact):
    """Exact (bits) on a quarter turn; within one float32 step of |expected| otherwise (the cosine of another libm may
    differ in its last bit, as the C# Bucket-B test allows)."""
    a = np.float32(actual)
    e = np.float32(expected)
    if exact:
        return a.view(np.uint32) == e.view(np.uint32)
    step = np.spacing(np.abs(e)) if e != 0 else np.float32(np.finfo(np.float32).tiny)
    return abs(float(a) - float(e)) <= float(step)


def blocked(points, m, zmp, legacy=False):
    """The blocked or off-grid count of ``points`` through matrix ``m`` (16 row-major entries) in binary64, the oracle's
    rule (x m11 + y m21 + z m31 + m41, then the y column); ``legacy`` reads the same entries through the legacy map."""
    width, height, cells = zmp['width'], zmp['height'], zmp['cells']
    if legacy:
        xs = (m[0], 0.0, m[1], m[12])
        ys = (-m[1], 0.0, m[0], m[13])
    else:
        xs = (m[0], m[4], m[8], m[12])
        ys = (m[1], m[5], m[9], m[13])
    count = 0
    for x, y, z in points:
        qx = x * xs[0] + y * xs[1] + z * xs[2] + xs[3]
        qy = x * ys[0] + y * ys[1] + z * ys[2] + ys[3]
        ix, iy = math.floor(qx / cover.TILE), math.floor(qy / cover.TILE)
        if not (0 <= ix < width and 0 <= iy < height) or cells[iy * width + ix][0] & probe.BLOCKED_FLAG:
            count += 1
    return count


def placement_geometry(recorder, zone, document, rule='document'):
    """A3 of the placements: per composed row the helper node's matrix against the composite (``rule`` 'document'; the
    controls pass 'swapped-yaw' or 'legacy'), the placed slot, the placed geometry of each distinct slot, and the blocked
    counts through the document's own matrices. Returns the first label each rule reaches, for the controls."""
    rows = zone.facts['placements']['rows']
    # Schema 3 (2026-10-28): each row's script state; the rotation is already at the effective scale, and a placement
    # whose Init PlayAnimation sets a frame shows that frame's positions (cover.STATE_FIELDS: frame at 7).
    frames = {state[0]: state[7] for state in zone.facts['placements'].get('state') or []}
    nodes = node_by_name(document)
    all_nodes = document.get('nodes') or []
    meshes = document.get('meshes') or []
    placed_checked = set()
    blocked_document = 0
    blocked_legacy = 0
    first_label = None
    for row in rows:
        index, slot, resolved, raw_scale, x, y, z, angle, m00, m01, angle0, angle1, composed, rotation = row[:14]
        frame = frames.get(index, 0)
        label = 'placements/%d' % index
        hit = nodes.get('ent:%d' % index)
        if (hit is not None) != bool(composed):
            recorder.fail(label + '/presence', 'presence', 'node ent:%d %s, the oracle %s' % (
                index, 'present' if hit else 'absent', 'composes the row (slot %r)' % slot if composed else
                'does not compose the row (unresolved, camera start or uncreated)'))
            continue
        if not composed:
            continue
        _, node = hit
        quarter = all(a % cover.QUARTER_TURN == 0 for a in (angle0, angle1, angle))
        if rule == 'swapped-yaw':
            expected = placement_matrix(cover.placement_rotation(angle0, angle1, -angle, raw_scale), x, y, z)
        elif rule == 'legacy':
            expected = legacy_matrix(m00, m01, raw_scale, x, y, z)
        else:
            expected = placement_matrix(rotation, x, y, z)
        actual = node.get('localTransform') or []
        recorder.compared += 1
        # The nine rotation entries: exact on quarter turns of all three angles, within one float32 step otherwise (the
        # cosine of another libm may differ in its last bit, as the C# Bucket-B test allows); the rest exact.
        if len(actual) != 16 or not all(close_float32(a, e, quarter or k in (3, 7, 11, 12, 13, 14, 15))
                                        for k, (a, e) in enumerate(zip(actual, expected))):
            recorder.fail(label + '/matrix', 'value', 'reader %s, oracle %s (angles %d, %d, %d, scale %d)' % (
                common.short(actual), common.short(expected), angle0, angle1, angle, raw_scale))
            if first_label is None:
                first_label = label + '/matrix'
        children = node.get('children') or []
        if len(children) != 1 or not 0 <= children[0] < len(all_nodes):
            recorder.fail(label + '/slot', 'value', 'ent:%d has children %r, expected one placed node' % (index, children))
            continue
        child = all_nodes[children[0]]
        mesh_index = child.get('meshIndex')
        mesh = meshes[mesh_index] if isinstance(mesh_index, int) and 0 <= mesh_index < len(meshes) else None
        recorder.equal(label + '/slot', [str(child.get('name', ''))[:3], (str(mesh.get('name', ''))[:3] if mesh else None)],
                       ['%03d' % slot, '%03d' % slot])
        if mesh is None or not mesh.get('primitives'):
            continue
        primitive = mesh['primitives'][0]
        record = zone.records.get(slot)
        if record is None:
            recorder.fail(label + '/slot', 'value', 'the oracle has no record for slot %d' % slot)
            continue
        owners = cover.uv_owners(record)
        if (slot, frame) not in placed_checked:
            placed_checked.add((slot, frame))
            positions, _, _, _ = vertex_arrays(primitive)
            recorder.floats('placed/%d/positions' % slot if frame == 0 else 'placed/%d/frame/%d/positions' % (slot, frame),
                            positions, owner_positions(record, frame, owners))
            recorder.ints('placed/%d/indices' % slot, primitive.get('indices') or [], drawn_triangles(record))
            recorder.ints('placed/%d/pointIndices' % slot, (primitive.get('pointIndices') or {}).get('values') or [], owners)
            recorder.equal('placed/%d/targets' % slot, len(primitive.get('morphTargets') or []), 0)
        vertices = primitive.get('vertices') or []
        point_values = (primitive.get('pointIndices') or {}).get('values') or []
        seen = set()
        points = []
        for i, vertex in enumerate(vertices):
            point = point_values[i] if i < len(point_values) else i
            if point not in seen:
                seen.add(point)
                points.append([float(np.float32(c)) for c in vertex['position']])
        if len(actual) == 16:
            m = [float(np.float32(v)) for v in actual]
            blocked_document += blocked(points, m, zone.zmp)
            blocked_legacy += blocked(points, m, zone.zmp, legacy=True)
    if rule == 'document':
        expected = zone.facts['blockedVertices']
        recorder.equal('placements/blockedVertices', blocked_document, expected['document'])
        recorder.equal('placements/blockedVerticesLegacy', blocked_legacy, expected['legacy'])
        recorder.check.data['blockedVertices'] = {'document': blocked_document, 'legacy': blocked_legacy}
    return first_label


def terrain_geometry(recorder, zone, document, expected_meshes):
    """A3 of the terrain meshes against ``expected_meshes`` (``terrain_meshes``): per terrain node the mesh named
    ``<stem>`` plus its suffix exists exactly when the node holds a drawn triangle, its primitives (name, vertex count)
    in order, every vertex's position, texture coordinate, zero normal and white color, the indices of each primitive
    in order, the flat normal mode, no face list, and each primitive's variant material by name."""
    meshes = document.get('meshes') or []
    materials = document.get('materials') or []
    for n, suffix in enumerate(TERRAIN_SUFFIXES):
        label = 'terrain/' + cover.TERRAIN_NODES[n]
        expected = expected_meshes[n]
        _, mesh = named(meshes, zone.stem + suffix)
        if not expected:
            recorder.equal(label + '/presence', mesh is not None, False)
            continue
        if mesh is None:
            recorder.fail(label + '/presence', 'presence', '%d primitives expected, no single mesh named %r' % (
                len(expected), zone.stem + suffix))
            continue
        primitives = mesh.get('primitives') or []
        recorder.equal(label + '/primitives', [[p.get('name'), len(p.get('vertices') or [])] for p in primitives],
                       [[e['name'], len(e['positions'])] for e in expected])
        arrays = [vertex_arrays(p) for p in primitives]

        def joined(k, width):
            return np.concatenate([a[k] for a in arrays]) if arrays else np.zeros((0, width), dtype=np.float32)

        count = sum(len(e['positions']) for e in expected)
        recorder.floats(label + '/positions', joined(0, 3),
                        np.asarray([p for e in expected for p in e['positions']], dtype=np.float64).reshape(-1, 3))
        recorder.floats(label + '/texCoords', joined(3, 2),
                        np.asarray([t for e in expected for t in e['texCoords']], dtype=np.float64).reshape(-1, 2))
        recorder.floats(label + '/normals', joined(1, 3), np.zeros((count, 3), dtype=np.float32))
        recorder.floats(label + '/colors', joined(2, 4), np.ones((count, 4), dtype=np.float32))
        recorder.ints(label + '/indices', [i for p in primitives for i in p.get('indices') or []],
                      [i for e in expected for i in range(len(e['positions']))])
        recorder.equal(label + '/normalMode', [p.get('normalMode') for p in primitives], ['Flat'] * len(primitives))
        recorder.equal(label + '/faces', [p.get('faces') for p in primitives], [None] * len(primitives))
        recorder.equal(label + '/materials', [element_name(materials, p.get('materialIndex')) for p in primitives],
                       [e['material'].lower() for e in expected])


def variant_geometry(recorder, zone, document):
    """A3 of the light-row variants: one material and one derived image per (texture, row) the terrain draws, in
    first-use order; each material white, opaque, single-sided and unlit through a Repeat/Nearest sampler; each image
    the base texture's indices with the .zlu row as its PLTE (each 4-bit channel times 17), derived from the base
    image by the light-row recipe, with no original and no palette binding."""
    materials = document.get('materials') or []
    images = document.get('images') or []
    samplers = document.get('samplers') or []
    variants = zone.terrain['variants']
    recorder.equal('terrain/variants/count', [
        sum(1 for m in materials if is_variant_name(m.get('name'), zone.stem)),
        sum(1 for i in images if ((i.get('source') or {}).get('container')) == LIGHT_ROW_CONTAINER)],
        [len(variants), len(variants)])
    for i, (texture, row) in enumerate(variants):
        label = 'terrain/variants/%d' % i
        name = variant_name(zone.stem, texture, row)
        _, material = named(materials, name)
        if material is None:
            recorder.fail(label + '/material', 'presence', 'no single material named %r' % name)
            continue
        recorder.equal(label + '/material', [material.get('baseColor'), material.get('alphaMode'), material.get('doubleSided'),
                                             material.get('unlit')], [[1, 1, 1, 1], 'Opaque', False, True])
        binding = material.get('texture') or {}
        sampler_index = binding.get('samplerIndex')
        sampler = samplers[sampler_index] if isinstance(sampler_index, int) and 0 <= sampler_index < len(samplers) else None
        recorder.equal(label + '/sampler', {k: sampler.get(k) for k in TERRAIN_SAMPLER} if sampler else None, TERRAIN_SAMPLER)
        image_index = binding.get('imageIndex')
        image = images[image_index] if isinstance(image_index, int) and 0 <= image_index < len(images) else None
        if image is None or texture >= len(zone.textures):
            recorder.fail(label + '/image', 'presence', 'material %r binds image %r (texture %d of %d)' % (
                name, image_index, texture, len(zone.textures)))
            continue
        source = image.get('source') or {}
        derivation = source.get('derivation') or {}
        base_index, _ = named(images, '%s.ztx%02d' % (zone.stem, texture))
        recorder.equal(label + '/image', [str(image.get('name', '')).lower(), source.get('container'), source.get('origin'),
                                          source.get('original'), source.get('paletteIndex'), derivation.get('recipe'),
                                          derivation.get('inputImageIndices')],
                       [name.lower(), LIGHT_ROW_CONTAINER, 'Derived', None, None, LIGHT_ROW_RECIPE, [base_index]])
        png = decode_b64((derivation.get('payload') or {}).get('content'))
        if not png:
            recorder.fail(label + '/indices', 'presence', 'no derived PNG payload')
            continue
        _, mode, palette, indices = png_pixels(png)
        if indices is None:
            recorder.fail(label + '/indices', 'value', 'the PNG is %s, not indexed' % mode)
            continue
        recorder.equal(label + '/dimensions', list(indices.shape), [128, 128])
        recorder.ints(label + '/indices', indices.reshape(-1), top_down(zone.textures[texture]))
        recorder.ints(label + '/plte', list(palette[:768]), light_row_palette(zone.zlu, row))


def zone_geometry(recorder, zone, document, rule=None):
    """A3 over one zone document. ``rule`` selects a control's oracle: 'rotated-corners' (the terrain from a .zcp whose
    floor corners are rotated by one slot), 'six-bit-palette' (entries expanded (c << 2) | (c >> 4)), 'unflipped-rows'
    (the .ztx indices in stored order), 'swapped-yaw' and 'legacy' (the placement matrices); None is the plan's rule."""
    expected_meshes = zone.terrain_meshes
    if rule == 'rotated-corners':
        expected_meshes = terrain_meshes(cover.terrain_triangles(zone.zmp, rotated_floors(zone.zcp), zone.surface_rows),
                                         zone.stem)
    terrain_geometry(recorder, zone, document, expected_meshes)
    variant_geometry(recorder, zone, document)
    palettes = document.get('palettes') or []
    if len(palettes) == 1:
        palette = palettes[0]
        rgb = np.frombuffer(zone.palette, dtype=np.uint8).reshape(256, 3).astype(np.int64)
        if rule == 'six-bit-palette':
            rgb = ((rgb << 2) | (rgb >> 4)) & 0xFF
        expected_entries = np.concatenate([rgb, np.full((256, 1), 255)], axis=1)
        actual_entries = [[e.get('r'), e.get('g'), e.get('b'), e.get('a')] for e in palette.get('entries') or []]
        recorder.ints('palette/entries', actual_entries, expected_entries)
        recorder.equal('palette/declaration', [palette.get('name'), palette.get('encoding'), palette.get('originalSha256'),
                                               sha256_bytes(decode_b64(palette.get('originalContent'))) if palette.get('hasOriginalContent') else None],
                       ['%s.pal' % zone.stem, 'Rgb8', sha256_bytes(zone.palette), sha256_bytes(zone.palette)])
        recorder.equal('palette/transparent', palette.get('transparentIndices') or [], zone.facts['palette']['transparent'])
        tables = palette.get('auxiliaryTables') or []
        recorder.equal('palette/zlu', [[t.get('name'), t.get('byteLength'), t.get('sha256'), sha256_bytes(decode_b64(t.get('content')))] for t in tables],
                       [['zlu', len(zone.zlu), sha256_bytes(zone.zlu), sha256_bytes(zone.zlu)]])
    images = [image for image in document.get('images') or [] if ((image.get('source') or {}).get('container')) == TEXTURE_CONTAINER]
    recorder.equal('textures/count', len(images), len(zone.textures))
    for n, (image, stored) in enumerate(zip(images, zone.textures)):
        label = 'textures/%d' % n
        data, original = original_bytes(image)
        recorder.equal(label + '/original', [original.get('sha256'), sha256_bytes(data)], [sha256_bytes(stored), sha256_bytes(stored)])
        rows = [stored[128 * r:128 * (r + 1)] for r in range(128)]
        expected_indices = np.frombuffer(stored if rule == 'unflipped-rows' else b''.join(reversed(rows)), dtype=np.uint8)
        png, container = standard_png(image)
        if container != 'png' or not png:
            recorder.fail(label + '/indices', 'presence', 'no PNG standard payload')
            continue
        rgba, mode, palette_bytes, indices = png_pixels(png)
        if indices is None:
            recorder.fail(label + '/indices', 'value', 'the PNG is %s, not indexed' % mode)
            continue
        recorder.ints(label + '/indices', indices.reshape(-1), expected_indices)
        recorder.equal(label + '/plte', sha256_bytes(palette_bytes[:768]), sha256_bytes(zone.palette))
        transparent = zone.facts['palette']['transparent']
        if transparent:
            key_alpha = rgba.reshape(-1, 4)[indices.reshape(-1) == transparent[0], 3]
            recorder.equal(label + '/key', sorted(set(int(a) for a in key_alpha)), [0] if key_alpha.size else [])
        recorder.equal(label + '/paletteIndex', (image.get('source') or {}).get('paletteIndex'), 0)
    _, sky_mesh = mesh_by_suffix(document, ' sky')
    if sky_mesh is not None and sky_mesh.get('primitives'):
        primitive = sky_mesh['primitives'][0]
        positions, _, _, uvs = vertex_arrays(primitive)
        recorder.floats('sky/positions', positions, owner_positions(zone.sky, 0, zone.sky_owners))
        recorder.floats('sky/texCoords', uvs, cover.texcoords(zone.sky, sky=True).reshape(-1, 2))
        recorder.ints('sky/indices', primitive.get('indices') or [], drawn_triangles(zone.sky))
        recorder.ints('sky/pointIndices', (primitive.get('pointIndices') or {}).get('values') or [], zone.sky_owners)
        material = (document.get('materials') or [])[primitive['materialIndex']] if isinstance(primitive.get('materialIndex'), int) else {}
        image_index = (material.get('texture') or {}).get('imageIndex')
        image = (document.get('images') or [])[image_index] if isinstance(image_index, int) else None
        block = cover.sky_window_block(zone.sky)
        data, original = original_bytes(image)
        recorder.equal('sky/image/original', [original.get('sha256'), sha256_bytes(data)], [sha256_bytes(block), sha256_bytes(block)])
        png, _ = standard_png(image)
        if png:
            rgba, _, _, _ = png_pixels(png)
            recorder.ints('sky/image/rgba', rgba.reshape(-1, 4), nibble_rgba(block))
        else:
            recorder.fail('sky/image/rgba', 'presence', 'no PNG standard payload')
    else:
        recorder.fail('sky/presence', 'presence', 'no mesh named "<stem> sky" with a primitive')
    return placement_geometry(recorder, zone, document, rule if rule in ('swapped-yaw', 'legacy') else 'document')


ZONE_EXPECTATION_KEYS = ('stem', 'probe', 'grid', 'terrain', 'palette', 'textures', 'sky', 'placements', 'blockedVertices',
                         'placedMultiSkinSlots', 'placedMagentaSlots', 'placedReversedSlots', 'unplacedPrototypes', 'coverage',
                         'diagnostics')


def check_zone(result, zone, document, info, pin_sha256, pins, expectation):
    a1 = common.Recorder(result.check(CHECK_A1))
    zone_fields(a1, zone, document, pin_sha256, pins)
    a1.done('zone %s: %dx%d, %d prototypes, %d placements' % (zone.stem, zone.zmp['width'], zone.zmp['height'], len(zone.zcp), len(zone.entities)))
    a2 = common.Recorder(result.check(CHECK_A2))
    expected_census = [tuple(row) for row in zone.facts['coverage']]
    common.compare_coverage(a2, info, expected_census)
    a2.done('%d census elements' % len(expected_census))
    a3 = common.Recorder(result.check(CHECK_A3))
    zone_geometry(a3, zone, document)
    a3.done('%d terrain triangles through %d light-row variants, %d textures, %d placements resolved' % (
        zone.terrain['kept'], len(zone.terrain['variants']), len(zone.textures), zone.facts['placements']['resolved']))
    expectations = result.check(CHECK_EXPECTATIONS)
    compare_expectations(expectations, zone.facts, expectation, ZONE_EXPECTATION_KEYS)
    return {'A1': a1.check, 'A2': a2.check, 'A3': a3.check, 'expectations': expectations}


CONTROL_ZONE_CELL = 'A1 (zone): one cell prototype changed in a copy of the dump'
CONTROL_ZONE_YAW = 'A3 (zone): the yaw sign swapped in the oracle'
CONTROL_ZONE_LEGACY = 'A3 (zone): the legacy placement map, (x, y, z) to (x, z, y) with +yaw, in the oracle'
CONTROL_ZONE_CORNERS = 'A3 (zone): the terrain floor corner order rotated by one slot in the oracle'
CONTROL_ZONE_VERTEX = 'A3 (zone): one terrain corner moved in a copy of the dump'
CONTROL_ZONE_PALETTE = 'A3 (zone): palette entries expanded as 6-bit VGA ((c << 2) | (c >> 4)) in the oracle'
CONTROL_ZONE_ROWS = 'A3 (zone): the .ztx rows left in stored order in the oracle'
ZONE_CONTROLS = (CONTROL_ZONE_CELL, CONTROL_ZONE_YAW, CONTROL_ZONE_LEGACY, CONTROL_ZONE_CORNERS, CONTROL_ZONE_VERTEX, CONTROL_ZONE_PALETTE, CONTROL_ZONE_ROWS,
                 common.CONTROL_CENSUS)


def run_zone_control(name, sample_id, zone, document, info, pristine, work_dir):
    """One zone control: the SAME check function on a mutated dump copy or under the mutated oracle rule."""
    os.makedirs(work_dir, exist_ok=True)
    if name == common.CONTROL_CENSUS:
        return common.run_census_control(sample_id, info, [tuple(r) for r in zone.facts['coverage']], pristine['A2'], work_dir)
    probe_result = HopResult('A-control', sample_id)
    if name == CONTROL_ZONE_CELL:
        control = common.control_record(name, 'cells/prototype')
        mutated = json.loads(json.dumps(document))
        cell_rows = [r for r in mutated.get('nativeStates') or [] if r.get('kind') == ZONE_CELLS_KIND]
        cells = common.payload(cell_rows[0]) if len(cell_rows) == 1 else None
        if not cells or not cells.get('prototype'):
            control['detail'] = 'not applicable: the dump carries no single cells row with a prototype column'
            return control
        cells['prototype'][0] += 1
        cell_rows[0]['payloadJson'] = json.dumps(cells)
        path = common.write_json(os.path.join(work_dir, 'control-cell-prototype.json'), {'schemaVersion': 1, 'document': mutated})
        fields = common.Recorder(probe_result.check(CHECK_A1 + ' (control)'))
        zone_fields(fields, zone, mutated, None, None)
        control['detail'] = 'the prototype of cell 0 raised by 1 (to %d) in the cells row of %s' % (cells['prototype'][0], path)
        control['files'] = {'dump': path, 'dumpSha256': sha256_file(path)}
        return common.control_verdict(control, fields.check, pristine['A1'], 'cells/prototype', 'value')
    recorder = common.Recorder(probe_result.check(CHECK_A3 + ' (control)'))
    rows = zone.facts['placements']['rows']
    resolved = [row for row in rows if row[12]]
    if name in (CONTROL_ZONE_YAW, CONTROL_ZONE_LEGACY):
        rule = 'swapped-yaw' if name == CONTROL_ZONE_YAW else 'legacy'
        if rule == 'swapped-yaw':
            target = next((row for row in resolved if cover.placement_rotation(row[10], row[11], -row[7], row[3]) != row[13]), None)
        else:
            target = resolved[0] if resolved else None
        control = common.control_record(name, None)
        if target is None:
            control['detail'] = 'not applicable: no resolved placement %s' % (
                'whose yaw sign changes its matrix (every angle is a half turn or zero)' if rule == 'swapped-yaw' else 'in the zone')
            return control
        where = 'placements/%d/matrix' % target[0]
        placement_geometry(recorder, zone, document, rule)
        control['detail'] = 'the oracle\'s matrices built with the %s; judged at placement %d (angle %d, scale %d)' % (
            'yaw sign swapped' if rule == 'swapped-yaw' else 'legacy map', target[0], target[7], target[3])
        return common.control_verdict(control, recorder.check, pristine['A3'], where, 'value')
    if name == CONTROL_ZONE_CORNERS:
        where = 'terrain/main/positions'
        control = common.control_record(name, where)
        rotated = terrain_meshes(cover.terrain_triangles(zone.zmp, rotated_floors(zone.zcp), zone.surface_rows), zone.stem)
        if mesh_positions(rotated[0]) == mesh_positions(zone.terrain_meshes[0]):
            control['detail'] = 'not applicable: no vertex of the main terrain moves when the floor corners rotate by one slot'
            return control
        zone_geometry(recorder, zone, document, 'rotated-corners')
        control['detail'] = 'the oracle\'s terrain built from floor corners rotated by one slot'
        # The rotation can change which faces and triangles are drawn, so the positions may differ in shape or in value.
        return common.control_verdict(control, recorder.check, pristine['A3'], where)
    if name == CONTROL_ZONE_VERTEX:
        mutated = json.loads(json.dumps(document))
        control = common.control_record(name, None)
        target = None
        for n, suffix in enumerate(TERRAIN_SUFFIXES):
            _, mesh = named(mutated.get('meshes') or [], zone.stem + suffix)
            primitive = next((p for p in (mesh or {}).get('primitives') or [] if p.get('vertices')), None)
            if primitive is not None:
                target = (n, primitive)
                break
        if target is None:
            control['detail'] = 'not applicable: the terrain has no vertex'
            return control
        n, primitive = target
        where = 'terrain/%s/positions' % cover.TERRAIN_NODES[n]
        primitive['vertices'][0]['position'][2] = float(np.float32(primitive['vertices'][0]['position'][2]) + np.float32(1))
        path = common.write_json(os.path.join(work_dir, 'control-terrain-corner.json'), {'schemaVersion': 1, 'document': mutated})
        zone_geometry(recorder, zone, mutated)
        control['detail'] = 'vertex 0 of the %s primitive %s raised by 1 in %s' % (cover.TERRAIN_NODES[n], primitive.get('name'), path)
        control['files'] = {'dump': path, 'dumpSha256': sha256_file(path)}
        return common.control_verdict(control, recorder.check, pristine['A3'], where, 'value')
    if name == CONTROL_ZONE_PALETTE:
        control = common.control_record(name, 'palette/entries')
        rgb = np.frombuffer(zone.palette, dtype=np.uint8).astype(np.int64)
        if np.array_equal(((rgb << 2) | (rgb >> 4)) & 0xFF, rgb):
            control['detail'] = 'not applicable: every component is invariant under the 6-bit expansion'
            return control
        zone_geometry(recorder, zone, document, 'six-bit-palette')
        control['detail'] = 'the oracle\'s palette entries expanded (c << 2) | (c >> 4)'
        return common.control_verdict(control, recorder.check, pristine['A3'], 'palette/entries', 'value')
    if name == CONTROL_ZONE_ROWS:
        target = next((n for n, stored in enumerate(zone.textures)
                       if stored != b''.join(reversed([stored[128 * r:128 * (r + 1)] for r in range(128)]))), None)
        control = common.control_record(name, None)
        if target is None:
            control['detail'] = 'not applicable: every texture reads the same in either row order'
            return control
        where = 'textures/%d/indices' % target
        zone_geometry(recorder, zone, document, 'unflipped-rows')
        control['detail'] = 'the oracle\'s .ztx indices left bottom row first; judged at texture %d' % target
        return common.control_verdict(control, recorder.check, pristine['A3'], where, 'value')
    raise ValueError(name)


# --------------------------------------------------------------------------------------------------------------------
# The hop
# --------------------------------------------------------------------------------------------------------------------

def sample_kind(sample):
    if sample.get('kind') in ('slot', 'zone'):
        return sample['kind']
    return 'zone' if str(sample.get('source') or '').lower().endswith('.zmp') else 'slot'


def run_slot(result, sample, context, document, info, work_dir):
    data = probe.read(sample['source'])
    entry = sample.get('entry') or os.path.basename(sample['source'])
    source = SlotSource(data, os.path.splitext(os.path.basename(entry))[0])
    checks = check_slot(result, source, document, info, sample.get('sha256'),
                        context.expectation('slot', source.sha256))
    for name in SLOT_CONTROLS:
        result.controls.append(run_slot_control(name, result.sample_id, source, document, info, checks,
                                                os.path.join(work_dir, common.safe_name(name, 60))))


def run_zone(result, sample, context, document, info, work_dir):
    path = sample['source']
    root = os.path.dirname(path)
    stem = os.path.splitext(os.path.basename(path))[0]
    zone = ZoneSource(root, stem, context)
    checks = check_zone(result, zone, document, info, sample.get('sha256'), sample.get('sourceFiles'),
                        context.expectation('zone', zone.zmp_sha256))
    for name in ZONE_CONTROLS:
        result.controls.append(run_zone_control(name, result.sample_id, zone, document, info, checks,
                                                os.path.join(work_dir, common.safe_name(name, 60))))


def run_hop_a(sample, context, work_dir):
    """Hop A over one sample (a slot record or a zone)."""
    result = HopResult('A', sample['id'])
    try:
        if not sample.get('source') or not os.path.isfile(sample['source']):
            raise OracleError('the source the exe read is not on disk: %r' % sample.get('source'))
        document = load_json(sample['dump'])['document']
        info, info_path, note = common.fidelity_document(sample)
        result.check('inputs').ok('dump %s; coverage from %s (%s)' % (sample['dump'], info_path, note))
        if sample_kind(sample) == 'zone':
            run_zone(result, sample, context, document, info, work_dir)
        else:
            run_slot(result, sample, context, document, info, work_dir)
    except OracleError as failure:
        result.error = str(failure)
    except probe.RecordError as failure:
        result.error = 'the independent decoder refuses the source: %s' % failure
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result


# --------------------------------------------------------------------------------------------------------------------
# Gate scope (plan section 8, "Allowed Dropped and Degraded rows for a Shadowkey item")
# --------------------------------------------------------------------------------------------------------------------

SCOPE_EVIDENCE = {
    'geometry.source-point-domain-omitted': 'A3 compares every primitive\'s point indices with the decoder\'s UV owners',
    'source.opaque-payloads-omitted': 'A1 compares the native rows (header, sequences, frames, unused positions; zone header, '
                                      'cells, prototypes, surfaces, fog, placements) with the decoder',
    'source.palette-provenance-omitted': 'A3 compares the zone palette (original bytes, entries, key, light table) with the decoder',
    'draw.exclusive-layer-morph-omitted': 'SA-K3 option (c), adopted after the plan (owner ruling to confirm): A1 compares every '
                                          'skin node\'s track per clip and A3 its keys; the Blender package animates every skin (C-anim)',
}


class Scope:
    """The Dropped rows a Shadowkey item may carry, scoped by target (plan section 8; cut 1c's SA3 ruling: no blanket
    exemption). Mesh items: the point domain, the opaque payloads and, for a multi-skin record, an unselected skin's morph
    track. Zone items: the point domain, the opaque payloads and the palette provenance. No primitive states a face list
    since the zone textures (2026-10-26): the terrain writes three vertices per drawer triangle, and the two triangles of a
    game quad may take two materials, so a Faces-Dropped row is outside the scope on every target. The control target is a
    primitive (a mesh item's first; a zone's sky primitive)."""

    def __init__(self, document):
        self.document = document
        self.zone = document.get('sourceFormat') == ZONE_FORMAT
        meshes = document.get('meshes') or []
        self.terrain = {i for i, m in enumerate(meshes) if self.zone and str(m.get('name', '')).endswith(TERRAIN_SUFFIXES)}
        self.sky = [i for i, m in enumerate(meshes) if self.zone and str(m.get('name', '')).endswith(' sky')]
        groups = {}
        for layer in document.get('layerSets') or []:
            groups.setdefault(layer.get('exclusiveGroup'), []).append(layer)
        self.unselected_nodes = {member for group, layers in groups.items() if group and len(layers) > 1
                                 for layer in layers if not layer.get('defaultOn') for member in layer.get('members') or []}

    def allow(self, row):
        code = row.get('reasonCode')
        target = row.get('target') or {}
        kind = target.get('kind')
        if code == 'geometry.source-point-domain-omitted':
            return None if kind == 'Primitive' else 'the point-domain row targets a %s' % kind
        if code == 'source.opaque-payloads-omitted':
            return None if kind == 'Document' else 'the opaque-payload row targets a %s' % kind
        if code == 'source.palette-provenance-omitted':
            return None if self.zone and kind == 'Palette' else 'a palette row outside a zone document'
        if code == 'geometry.source-polygon-topology-omitted':
            return 'no Shadowkey primitive states a face list (the zone terrain writes three vertices a drawer triangle; mesh %r)' % (
                target.get('index'),)
        if code == 'draw.exclusive-layer-morph-omitted':
            if kind != 'Animation' or not self.unselected_nodes:
                return 'an exclusive-layer morph omission outside a multi-skin record'
            node = _named_node(row.get('description'))
            return None if node in self.unselected_nodes else 'node %r is not an unselected skin node %s' % (node, sorted(self.unselected_nodes))
        return 'not in the Shadowkey gate scope'

    def control_target(self):
        meshes = self.document.get('meshes') or []
        if self.zone:
            index = self.sky[0] if self.sky else next((i for i in range(len(meshes)) if i not in self.terrain), None)
        else:
            index = 0 if meshes else None
        if index is None or not (meshes[index].get('primitives') or []):
            return None
        return {'kind': 'Primitive', 'index': index, 'primitiveIndex': 0}

    def allowed_rows(self):
        """Rows the scope allows on this document (for the synthetic exercise): the opaque payloads, one point-domain row
        per primitive with point indices and the palette rows of a zone."""
        rows = [_row('Document', None, None, 'source/opaque-metadata', 'source.opaque-payloads-omitted')]
        for m, mesh in enumerate(self.document.get('meshes') or []):
            for p, primitive in enumerate(mesh.get('primitives') or []):
                if primitive.get('pointIndices') is not None:
                    rows.append(_row('Primitive', m, p, 'geometry/source-points', 'geometry.source-point-domain-omitted'))
        for index, _ in enumerate(self.document.get('palettes') or []):
            rows.append(_row('Palette', index, None, 'source/palette', 'source.palette-provenance-omitted'))
        return rows

    def reasons(self):
        reasons = ['geometry.source-point-domain-omitted', 'source.opaque-payloads-omitted']
        if self.zone:
            reasons += ['source.palette-provenance-omitted']
        elif self.unselected_nodes:
            reasons += ['draw.exclusive-layer-morph-omitted']
        return reasons

    def describe(self):
        scoped = {'draw.exclusive-layer-morph-omitted': ' (unselected skin nodes %s only)' % sorted(self.unselected_nodes)}
        return '%s item; allowed Dropped reasons: %s' % ('zone' if self.zone else 'mesh', '; '.join(
            '%s%s [%s]' % (code, scoped.get(code, ''), SCOPE_EVIDENCE[code]) for code in self.reasons()))


def _row(kind, index, primitive, feature, code):
    return {'target': {'kind': kind, 'index': index, 'primitiveIndex': primitive, 'morphTargetIndex': None}, 'featureId': feature,
            'outcome': 'Dropped', 'reasonCode': code, 'description': 'synthetic allowed row', 'bounds': None, 'isPending': False}


def _named_node(description):
    """The node index a ``draw.exclusive-layer-morph-omitted`` description names ("... for node {node} in unselected ...")."""
    text = str(description or '')
    marker = 'for node '
    at = text.find(marker)
    if at < 0:
        return None
    digits = ''
    for ch in text[at + len(marker):]:
        if not ch.isdigit():
            break
        digits += ch
    return int(digits) if digits else None


# --------------------------------------------------------------------------------------------------------------------
# Synthetic exercises (hop A and the scope), on the hand-built sets of shadowkey_gate2_synthetic
# --------------------------------------------------------------------------------------------------------------------

def synthetic_control_exercise(control_name, work_dir=None, builder=None):
    """Exercise one hop-A control on the hand-built slot or zone set: the SAME checks (``check_slot`` / ``check_zone``),
    the SAME mutation and the SAME verdict the corpus run uses. ``detected`` holds only when the verdict is a detection
    AND the set's own A1, A2 and A3 checks pass (``pristineChecks``; the expectations check does not apply to a set no
    checked-in record describes). ``builder(work_dir, kind)`` replaces the set builder (a self-check passes a drifted one).
    Returns None for a name that is not a hop-A control."""
    import shadowkey_gate2_synthetic as synthetic
    zone_only = control_name in ZONE_CONTROLS and control_name != common.CONTROL_CENSUS
    if control_name not in SLOT_CONTROLS and not zone_only:
        return None
    kind = 'zone' if zone_only else 'slot'
    work_dir = work_dir or tempfile.mkdtemp(prefix='gate2-shadowkey-synthetic-')
    artifacts = (builder or synthetic.write_set)(work_dir, kind)
    document = load_json(artifacts['dump'])['document']
    info = load_json(artifacts['fidelity'])
    pristine = HopResult('A-synthetic', 'synthetic')
    context = Context(None, None, artifacts.get('root'))
    if kind == 'slot':
        source = SlotSource(probe.read(artifacts['source']), artifacts['name'])
        checks = check_slot(pristine, source, document, info, None, None)
        control = run_slot_control(control_name, 'synthetic', source, document, info, checks, os.path.join(work_dir, 'control'))
    else:
        zone = ZoneSource(artifacts['root'], artifacts['stem'], context)
        checks = check_zone(pristine, zone, document, info, None, None, None)
        control = run_zone_control(control_name, 'synthetic', zone, document, info, checks, os.path.join(work_dir, 'control'))
    counted = [checks['A1'], checks['A2'], checks['A3']]
    pristine_passed = all(c.passed is True for c in counted)
    verdict = control.get('detected')
    if pristine_passed:
        state = 'pristine A1, A2 and A3 checks passed'
    else:
        state = 'pristine %s; the synthetic set is out of step with the oracle, so the exercise reads NOT detected' % '; '.join(
            '%s %s at %s' % (c.name.split(':')[0], 'FAILED' if c.passed is False else 'not run', c.mismatches[0] if c.mismatches else c.detail)
            for c in counted if c.passed is not True)
    files = control.get('files') or {}
    return {
        'control': control_name, 'detected': verdict is True and pristine_passed, 'verdict': verdict, 'pristinePassed': pristine_passed,
        'detail': '%s (synthetic %s set; %s)' % (control.get('detail'), kind, state),
        'expectedMismatchWhere': control.get('expectedMismatchWhere'),
        'artifactSha256': dict(artifacts['sha256'], **{'mutated': v for k, v in files.items() if k.endswith('Sha256')}),
        'firstMismatch': control.get('firstMismatch'),
        'pristineChecks': [{'name': c.name, 'status': c.to_dict()['status'], 'detail': c.detail,
                            'firstMismatch': c.mismatches[0].to_dict() if c.mismatches else None} for c in counted],
        'files': artifacts.get('files'), 'workDir': work_dir,
    }


def synthetic_scope_document(work_dir):
    """The hand-built zone document (it has every kind of allowed row) for the scope's synthetic exercise."""
    import shadowkey_gate2_synthetic as synthetic
    artifacts = synthetic.write_set(work_dir, 'zone')
    return load_json(artifacts['dump'])['document']

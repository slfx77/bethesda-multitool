# SPDX-License-Identifier: 0BSD
"""Gate 2 (Starfield ``.mesh``): hop A, the reader's own independent oracle, and the gate scope of a ``.mesh`` item.

Hop A compares what ``mesh dump`` (and the coverage census of ``mesh fidelity``) say about one cover file with a second
decoding of the same bytes by ``starfield_mesh_probe.py``'s decoder through ``starfield_mesh_cover.py``'s rules
(``positions_route``, ``dec4_channels``, ``tangent_w``, ``uv_values``, ``sections``, ``census_identities``,
``file_expectation``), plan ``docs/design/cut2-starfield-mesh-reader-plan-20260928.md`` sections 3 and 7. The bytes come
from the BA2 entry the exe read (the archive and the directory index the production driver recorded), SHA-256 checked
against the cover pin. Nothing here reads, imports or executes BMT's C# reader or its BA2 backend.

Checks per sample (each mismatch at its own label):

  A1 fields      the identity (source bytes against the pin, the dump's provenance), the header row (version, byte
                 length and SHA-256, the section walk with counts, index and vertex counts, the scale bits, weights per
                 vertex, LOD index counts, the meshlet tail, the first normal W and the W censuses, the non-finite UV and
                 unused-vertex counts), the quantization row, the meshlet and cull rows (every record), the sentinel row,
                 the typed source streams (names in order, declarations and bytes: raw UV halves, RGBA colors, bones and
                 weights per slot), the document shape (one node per LOD list, LOD meshes, the exclusive LOD layer sets,
                 the placeholder material), the units (1.0 m, Assumed) and the NIF basis (+Z up, +Y forward), the
                 diagnostics (the plan's section 3.5 rules).
  A2 coverage    the census of ``mesh fidelity``'s coverage against ``census_identities`` of the section walk, meshlets and
                 cull NativeOnly, everything else Typed, nothing Dropped.
  A3 geometry    positions by the one-rounding route, normals and tangent directions by the exact Dec4 route, tangent w
                 as glTF's handedness (-1 for code 3, +1 for code 0), both UV sets as the half values, white vertex
                 colors, the main triangle list and every LOD mesh's list and shared vertices.
  expectations   the runtime decode reproduces the checked-in record of the payload (``starfield_mesh_cover.py
                 expectations``: header, sections, census, streams, digests, counts, controls, frame, first, probe).

Controls: ``CONTROLS`` (each judged at its own label against the pristine check; ``synthetic_control_exercise`` runs any
of them on the hand-built mesh of ``starfield_gate2_synthetic`` when no corpus sample reaches it).
"""

import base64
import json
import os
import tempfile
import traceback

import numpy as np

import gate2_common as common
import starfield_mesh_cover as cover
import starfield_mesh_probe as probe
from gate1a_common import HopResult, OracleError, load_json, sha256_bytes, sha256_file

READER = 'starfield'
RECEIPT_TITLE = 'Gate 2 receipt: Starfield .mesh (hops A, B, C, E, S)'
MESH_FORMAT = 'bmt.starfield.mesh'
METERS_PER_UNIT = 1.0
BASIS = {'up': [0, 0, 1], 'forward': [0, 1, 0], 'handedness': 'RightHanded', 'provenance': 'Assumed'}
HEADER_KIND = 'bmt.starfield.mesh.header'
QUANTIZATION_KIND = 'bmt.starfield.mesh.quantization'
MESHLETS_KIND = 'bmt.starfield.mesh.meshlets'
CULL_KIND = 'bmt.starfield.mesh.cull'
SENTINELS_KIND = 'bmt.starfield.mesh.dec4-sentinels'
PLACEHOLDER = 'starfield.mesh.placeholder'
LOD_GROUP = 'starfield.mesh.lod'
LOD_SOURCE_KIND = 'bmt.starfield.mesh.lod'
SENTINEL = 511 | (511 << 10) | (511 << 20)

REPOSITORY = common.REPOSITORY or os.path.dirname(os.path.dirname(os.path.dirname(common.HERE)))
SAMPLES = os.path.join(REPOSITORY, 'tests', 'BethesdaMultitool.Tests', 'Core', 'Modeling', 'Samples')
DEFAULT_MANIFEST = os.path.join(SAMPLES, 'cut2-starfield-mesh-cover-manifest.json')
DEFAULT_EXPECTATIONS = os.path.join(SAMPLES, 'cut2-starfield-mesh-expectations.jsonl')


# --------------------------------------------------------------------------------------------------------------------
# Context
# --------------------------------------------------------------------------------------------------------------------

def add_arguments(parser):
    parser.add_argument('--cover-manifest', help='the cut-2 Starfield .mesh cover manifest (default: the checked-in one)')
    parser.add_argument('--expectations', help='the cut-2 Starfield .mesh expectations (default: the checked-in jsonl)')
    parser.add_argument('--data', help='the Starfield Data folder (only used to record it; each sample names its archive)')


class Context:
    """The expectations by SHA-256 and one open archive at a time (a GNRL directory is large; the cover is grouped)."""

    def __init__(self, expectations_path, manifest_path, data_dir=None):
        self.expectations_path = expectations_path
        self.manifest_path = manifest_path
        self.data_dir = data_dir
        self.records = {}
        if expectations_path and os.path.isfile(expectations_path):
            with open(expectations_path, encoding='utf-8') as f:
                for line in f:
                    record = json.loads(line)
                    if record.get('sha256'):
                        self.records.setdefault(record['sha256'], record)
        self._archive = None

    def expectation(self, sha256):
        return self.records.get(sha256)

    def read_entry(self, archive_path, entry, index):
        """The entry's decoded bytes, read by directory index with the path at that index checked (the cover's rule)."""
        if self._archive is None or os.path.normcase(self._archive.path) != os.path.normcase(archive_path):
            self._archive = None
            self._archive = probe.Ba2Archive(archive_path)
        archive = self._archive
        if index is None:
            matches = [e for e in archive.entries if e.path == entry]
            if len(matches) != 1:
                raise OracleError('%s: %d entries named %r' % (archive.name, len(matches), entry))
            record = matches[0]
        else:
            if not 0 <= index < len(archive.entries) or archive.entries[index].path != entry:
                raise OracleError('%s: index %r does not name %r' % (archive.name, index, entry))
            record = archive.entries[index]
        with open(archive.path, 'rb') as handle:
            return archive.read(handle, record)

    def describe(self):
        return {'expectations': self.expectations_path,
                'expectationsSha256': sha256_file(self.expectations_path) if self.expectations_path and os.path.isfile(self.expectations_path) else None,
                'expectationRecords': len(self.records), 'coverManifest': self.manifest_path, 'data': self.data_dir}


def load_context(args, manifest):
    gate = manifest.get('gate2') or {}
    expectations = args.expectations or gate.get('expectations') or DEFAULT_EXPECTATIONS
    cover_manifest = args.cover_manifest or (manifest.get('coverManifest') or {}).get('path') or DEFAULT_MANIFEST
    return Context(expectations, cover_manifest, args.data or gate.get('data'))


# --------------------------------------------------------------------------------------------------------------------
# The decode
# --------------------------------------------------------------------------------------------------------------------

class MeshSource:
    """One ``.mesh`` decoded by the cover tool's decoder, with the plan's numeric routes applied once."""

    def __init__(self, data, name):
        self.data = data
        self.name = name
        self.sha256 = sha256_bytes(data)
        self.mesh = probe.decode(data)
        if self.mesh['trailing']:
            raise OracleError('%d bytes follow the last section' % self.mesh['trailing'])
        m = self.mesh
        self.vertices = m['vertexCount']
        self.sections = cover.sections(m, len(data))
        self.positions = cover.positions_route(m).reshape(-1, 3)
        self.normals = cover.dec4_channels(m['normals']) if m['normalsCount'] else None
        self.tangents = None
        if m['tangentsCount']:
            self.tangents = np.concatenate([cover.dec4_channels(m['tangents']), cover.tangent_w(m['tangents'])[:, None]], axis=1)
        self.uv0 = cover.uv_values(m['uv0'].reshape(-1)).reshape(-1, 2) if m['uv0Count'] else None
        self.uv1 = cover.uv_values(m['uv1'].reshape(-1)).reshape(-1, 2) if m['uv1Count'] else None
        self.streams = self.source_streams()

    def w_counts(self, key):
        if not self.mesh[key + 'Count']:
            return [0, 0, 0, 0]
        return [int(x) for x in np.bincount(self.mesh[key].astype(np.uint32) >> 30, minlength=4)]

    def sentinels(self, key):
        if not self.mesh[key + 'Count']:
            return [0, 0, 0, 0]
        codes = self.mesh[key].astype(np.uint32)
        hit = (codes & 0x3FFFFFFF) == SENTINEL
        return [int(np.count_nonzero(hit & ((codes >> 30) == w))) for w in range(4)]

    def nonfinite(self, key):
        return cover.uv_nonfinite(self.mesh[key].reshape(-1)) if self.mesh[key + 'Count'] else 0

    def unused(self):
        used = np.zeros(self.vertices, dtype=bool)
        used[self.mesh['indices'].astype(np.int64)] = True
        return int(self.vertices - np.count_nonzero(used))

    def source_streams(self, bgra=False):
        """The typed source streams in the reader's order: (name, component type, components, normalized, bytes)."""
        m = self.mesh
        n = self.vertices
        streams = []
        for key in ('uv0', 'uv1'):
            if m[key + 'Count'] and self.nonfinite(key):
                streams.append(('starfield.%s.raw' % key, 'UInt16', 2, False, np.ascontiguousarray(m[key].reshape(-1), dtype='<u2').tobytes()))
        if m['colorsCount']:
            colors = m['colors'].reshape(-1, 4)
            rgba = colors if bgra else colors[:, [2, 1, 0, 3]]
            streams.append(('starfield.color', 'UInt8', 4, True, np.ascontiguousarray(rgba, dtype='u1').tobytes()))
        if m['weightsCount']:
            pairs = m['weights'].reshape(n, m['weightsPerVertex'], 2)
            for slot in range(m['weightsPerVertex']):
                streams.append(('starfield.bone.%d' % slot, 'UInt16', 1, False, np.ascontiguousarray(pairs[:, slot, 0], dtype='<u2').tobytes()))
                streams.append(('starfield.weight.%d' % slot, 'UInt16', 1, True, np.ascontiguousarray(pairs[:, slot, 1], dtype='<u2').tobytes()))
        return streams

    def diagnostics(self):
        """The document diagnostics the plan's section 3.5 rules raise for this stream."""
        m = self.mesh
        codes = {'bmt.starfield.mesh.material-in-nif'}
        if m['weightsCount']:
            codes.add('bmt.starfield.mesh.skin-palette-in-nif')
        if m['colorsCount']:
            codes.add('bmt.starfield.mesh.color-interpretation')
        if sum(self.sentinels('normals')) + sum(self.sentinels('tangents')):
            codes.add('bmt.starfield.mesh.dec4-sentinel')
        if self.nonfinite('uv0') + self.nonfinite('uv1'):
            codes.add('bmt.starfield.mesh.uv-nonfinite')
        if m['normalsCount']:
            used = [w for w, count in enumerate(self.w_counts('normals')) if count]
            first = int(m['normals'][0] >> 30)
            if len(used) > 1 or any(w > 1 for w in used) or (first == 0 and m['tail']):
                codes.add('bmt.starfield.mesh.tail-without-normal-w')
        if any(len(lod) == 0 for lod in m['lods']):
            codes.add('bmt.starfield.mesh.lod-empty')
        if not (m['uv0Count'] and m['normalsCount'] and m['tangentsCount']):
            codes.add('bmt.starfield.mesh.stream-absent')
        if self.unused():
            codes.add('bmt.starfield.mesh.unused-vertices')
        return sorted(codes)

    def census(self):
        return [(identity, 'NativeOnly' if identity in ('meshlets', 'cull') else 'Typed') for identity in cover.census_identities(self.sections)]


# --------------------------------------------------------------------------------------------------------------------
# Checks
# --------------------------------------------------------------------------------------------------------------------

def single_payload(recorder, document, kind, label, target_kind):
    rows = [r for r in common.native_rows(document, kind) if (r.get('target') or {}).get('kind') == target_kind]
    if len(rows) != 1:
        recorder.fail(label + '/presence', 'presence', '%d native rows of kind %s on a %s, expected 1' % (len(rows), kind, target_kind))
        return None, None
    return rows[0], common.payload(rows[0])


def float_bits(value):
    """The float32 bits of a cull value as the reader writes it: a JSON number, or its IEEE bits as '0x%08X'."""
    if isinstance(value, str):
        return int(value, 16)
    return int(np.float32(value).view(np.uint32))


def mesh_fields(recorder, source, document, pin_sha256, bgra=False):
    """A1 over one ``.mesh`` document (see the module docstring); ``bgra`` is the color-order control's oracle."""
    m = source.mesh
    if pin_sha256 is not None:
        recorder.equal('identity/source', source.sha256, pin_sha256)
    recorder.equal('identity/format', document.get('sourceFormat'), MESH_FORMAT)
    recorder.equal('identity/name', document.get('name'), source.name)
    recorder.equal('identity/provenance', (document.get('sourceProvenance') or {}).get('sha256'), source.sha256)
    _, header = single_payload(recorder, document, HEADER_KIND, 'header', 'Document')
    if header is not None:
        expected = {'version': m['version'], 'byteLength': len(source.data), 'sha256': source.sha256, 'indexCount': m['indexCount'],
                    'vertexCount': source.vertices, 'scaleBits': '0x%08X' % int(np.float32(m['scale']).view(np.uint32)),
                    'weightsPerVertex': m['weightsPerVertex'], 'lodIndexCounts': [len(lod) for lod in m['lods']],
                    'meshletTail': bool(m['tail']), 'firstNormalW': int(m['normals'][0] >> 30) if m['normalsCount'] else None,
                    'normalW': source.w_counts('normals'), 'tangentW': source.w_counts('tangents'),
                    'uv0NonFinite': source.nonfinite('uv0'), 'uv1NonFinite': source.nonfinite('uv1'), 'unusedVertices': source.unused()}
        for key, value in expected.items():
            recorder.equal('header/' + key, header.get(key), value)
        recorder.equal('header/sections', [[s.get('name'), s.get('offset'), s.get('length'), s.get('count')] for s in header.get('sections') or []],
                       [[s['name'], s['offset'], s['length'], s['count']] for s in source.sections])
    _, quantization = single_payload(recorder, document, QUANTIZATION_KIND, 'quantization', 'Primitive')
    if quantization is not None:
        recorder.equal('quantization', [quantization.get('scaleBits'), quantization.get('quantizedMaxAbs'), quantization.get('snorm')],
                       ['0x%08X' % int(np.float32(m['scale']).view(np.uint32)), int(np.abs(m['positions'].astype(np.int32)).max()) if source.vertices else 0, 32767])
    meshlet_rows = common.native_rows(document, MESHLETS_KIND)
    cull_rows = common.native_rows(document, CULL_KIND)
    raw_meshlets = np.ascontiguousarray(m['meshlets'], dtype='<u4').tobytes()
    raw_cull = np.ascontiguousarray(m['cull'], dtype='<f4').tobytes()
    recorder.equal('meshlets/presence', len(meshlet_rows), 1 if m['tail'] and m['meshletCount'] else 0)
    if len(meshlet_rows) == 1:
        payload = common.payload(meshlet_rows[0])
        recorder.equal('meshlets/count', [payload.get('count'), payload.get('recordsSha256')], [m['meshletCount'], sha256_bytes(raw_meshlets)])
        if not payload.get('summarized'):
            for column, key in enumerate(('vertexCount', 'vertexOffset', 'triangleCount', 'triangleOffset')):
                recorder.ints('meshlets/' + key, payload.get(key) or [], m['meshlets'][:, column].astype(np.int64))
    recorder.equal('cull/presence', len(cull_rows), 1 if m['tail'] and m['cullCount'] else 0)
    if len(cull_rows) == 1:
        payload = common.payload(cull_rows[0])
        recorder.equal('cull/count', [payload.get('count'), payload.get('recordsSha256')], [m['cullCount'], sha256_bytes(raw_cull)])
        if not payload.get('summarized'):
            bits = [float_bits(v) for record in payload.get('records') or [] for v in record]
            recorder.ints('cull/records', bits, m['cull'].astype('<f4').view(np.uint32).reshape(-1).astype(np.int64))
    normals_by_w, tangents_by_w = source.sentinels('normals'), source.sentinels('tangents')
    sentinel_rows = common.native_rows(document, SENTINELS_KIND)
    recorder.equal('sentinels/presence', len(sentinel_rows), 1 if sum(normals_by_w) + sum(tangents_by_w) else 0)
    if len(sentinel_rows) == 1:
        payload = common.payload(sentinel_rows[0])
        recorder.equal('sentinels', [payload.get('normalsByW'), payload.get('tangentsByW')], [normals_by_w, tangents_by_w])
    meshes = document.get('meshes') or []
    primitive = (meshes[0].get('primitives') or [{}])[0] if meshes else {}
    attributes = primitive.get('attributes') or []
    streams = source.source_streams(bgra=bgra)
    recorder.equal('attributes/names', [a.get('name') for a in attributes], [s[0] for s in streams])
    by_name = {a.get('name'): a for a in attributes}
    for name, component_type, components, normalized, data in streams:
        attribute = by_name.get(name)
        if attribute is None:
            continue
        recorder.equal('attributes/%s/declaration' % name, [attribute.get('domain'), attribute.get('componentType'), attribute.get('components'),
                                                           attribute.get('count'), attribute.get('normalized')],
                       ['Vertex', component_type, components, source.vertices, normalized])
        actual = base64.b64decode(attribute.get('data') or '')
        recorder.equal('attributes/%s/data' % name, sha256_bytes(actual), sha256_bytes(data))
    color = by_name.get('starfield.color')
    if color is not None:
        recorder.equal('attributes/starfield.color/colorSpace', color.get('colorSpace'), 'Unknown')
    lods = m['lods']
    nodes = document.get('nodes') or []
    names = [source.name] + ['%s.lod%d' % (source.name, k) for k in range(1, len(lods) + 1)]
    mesh_of = [0]
    next_mesh = 1
    for lod in lods:
        mesh_of.append(next_mesh if len(lod) else None)
        next_mesh += 1 if len(lod) else 0
    recorder.equal('document/nodes', [[n.get('name'), n.get('meshIndex'), n.get('children')] for n in nodes],
                   [[names[k], mesh_of[k], []] for k in range(len(names))])
    recorder.equal('document/meshes', [m_.get('name') for m_ in meshes], [names[k] for k in range(len(names)) if mesh_of[k] is not None])
    recorder.equal('document/sceneRoots', [s.get('rootNodeIndices') for s in document.get('scenes') or []], [list(range(len(names)))])
    layers = [[l.get('id'), l.get('members'), l.get('defaultOn'), l.get('sourceKind'), l.get('exclusiveGroup')] for l in document.get('layerSets') or []]
    recorder.equal('document/layerSets', layers, [] if not lods else
                   [['lod%d' % k, [k], k == 0, LOD_SOURCE_KIND, LOD_GROUP] for k in range(len(lods) + 1)])
    materials = [[x.get('name'), x.get('baseColor'), x.get('texture'), x.get('alphaMode'), x.get('doubleSided'), x.get('unlit'),
                  x.get('lightingModel'), x.get('metallicFactor'), x.get('roughnessFactor')] for x in document.get('materials') or []]
    recorder.equal('document/materials', materials, [[PLACEHOLDER, [1, 1, 1, 1], None, 'Opaque', False, False, 'MetallicRoughness', 0, 1]])
    recorder.equal('document/counts', {k: len(document.get(k) or []) for k in ('images', 'samplers', 'skins', 'animations', 'palettes', 'cameras')},
                   {'images': 0, 'samplers': 0, 'skins': 0, 'animations': 0, 'palettes': 0, 'cameras': 0})
    units = document.get('units') or {}
    recorder.equal('units', [units.get('metersPerUnit'), units.get('provenance')], [METERS_PER_UNIT, 'Assumed'])
    basis = document.get('sourceBasis') or {}
    recorder.equal('basis', {k: basis.get(k) for k in BASIS}, BASIS)
    recorder.equal('diagnostics', sorted({d.get('code') for d in document.get('diagnostics') or []}), source.diagnostics())


def mesh_geometry(recorder, source, document, positions=None, tangent_engine=False):
    """A3 over one ``.mesh`` document. ``positions`` replaces the oracle's positions (the legacy-route control) and
    ``tangent_engine`` reads w by the engine's sign (the W-map control)."""
    m = source.mesh
    expected_positions = source.positions if positions is None else positions
    meshes = document.get('meshes') or []
    if not meshes or not meshes[0].get('primitives'):
        recorder.fail('primitive/presence', 'presence', 'mesh 0 has no primitive')
        return
    primitive = meshes[0]['primitives'][0]
    vertices = primitive.get('vertices') or []
    n = len(vertices)
    actual_positions = common.as_float32([v['position'] for v in vertices]).reshape(n, 3)
    recorder.floats('positions', actual_positions, expected_positions)
    normals = common.as_float32([v['normal'] for v in vertices]).reshape(n, 3)
    recorder.floats('normals', normals, source.normals if source.normals is not None else np.zeros((source.vertices, 3), dtype=np.float32))
    recorder.equal('normalMode', primitive.get('normalMode'), 'Vertex' if source.normals is not None else 'Flat')
    recorder.floats('colors', common.as_float32([v['color'] for v in vertices]).reshape(n, 4), np.ones((source.vertices, 4), dtype=np.float32))
    uv = common.as_float32([v['texCoord'] for v in vertices]).reshape(n, 2)
    recorder.floats('uv0', uv, source.uv0 if source.uv0 is not None else np.zeros((source.vertices, 2), dtype=np.float32))
    additional = primitive.get('additionalTextureCoordinates') or []
    if source.uv1 is not None:
        recorder.equal('uv1/presence', len(additional), 1)
        if additional:
            recorder.floats('uv1', additional[0].get('values') or [], source.uv1)
    else:
        recorder.equal('uv1/presence', len(additional), 0)
    tangents = primitive.get('tangents')
    if source.tangents is not None:
        expected = source.tangents
        if tangent_engine:
            expected = np.concatenate([source.tangents[:, :3], cover.tangent_w(m['tangents'], engine=True)[:, None]], axis=1)
        if tangents is None:
            recorder.fail('tangents', 'presence', 'the dump primitive has no tangents')
        else:
            recorder.floats('tangents', tangents.get('values') or [], expected)
    else:
        recorder.equal('tangents', tangents, None)
    recorder.ints('indices', primitive.get('indices') or [], m['indices'].astype(np.int64))
    recorder.equal('pointIndices', primitive.get('pointIndices'), None)
    recorder.equal('faces', primitive.get('faces'), None)
    nodes = document.get('nodes') or []
    for k, lod in enumerate(m['lods'], start=1):
        if not len(lod):
            continue
        node = nodes[k] if k < len(nodes) else {}
        mesh_index = node.get('meshIndex')
        if not isinstance(mesh_index, int) or not 0 <= mesh_index < len(meshes) or not meshes[mesh_index].get('primitives'):
            recorder.fail('lods/%d/presence' % k, 'presence', 'node %d carries no LOD mesh' % k)
            continue
        lod_primitive = meshes[mesh_index]['primitives'][0]
        recorder.ints('lods/%d/indices' % k, lod_primitive.get('indices') or [], lod.astype(np.int64))
        lod_vertices = lod_primitive.get('vertices') or []
        recorder.floats('lods/%d/positions' % k, common.as_float32([v['position'] for v in lod_vertices]).reshape(len(lod_vertices), 3), expected_positions)


def mesh_expectation_record(source):
    computed = cover.file_expectation(source.data)
    computed['probe'] = cover.probe_expectation(source.data)
    return computed


EXPECTATION_KEYS = ('header', 'sections', 'census', 'streams', 'digests', 'counts', 'controls', 'frame', 'first', 'probe')
CHECK_A1 = 'A1 fields: identity, header, quantization, meshlet, cull and sentinel rows, source streams, document, units, basis, diagnostics'
CHECK_A2 = 'A2 coverage: the census equals the independent section list'
CHECK_A3 = 'A3 geometry: positions, normals, tangents, UV sets, colors, triangles and every LOD'
CHECK_EXPECTATIONS = 'expectations: the runtime decode reproduces the checked-in cover expectations'


def compare_expectations(check, computed, record):
    if record is None:
        check.skip('no checked-in expectations record for this payload (a synthetic set, or a file outside the cover)')
        return
    recorder = common.Recorder(check)
    for key in EXPECTATION_KEYS:
        if common.normalized(computed.get(key)) != common.normalized(record.get(key)):
            recorder.fail('expectations/' + key, 'expectations', 'runtime decode %s, checked-in record %s'
                          % (common.short(computed.get(key)), common.short(record.get(key))))
        else:
            recorder.compared += 1
    recorder.done('the runtime decode reproduces the checked-in record (%s)' % ', '.join(EXPECTATION_KEYS))


def check_mesh(result, source, document, info, pin_sha256, expectation):
    a1 = common.Recorder(result.check(CHECK_A1))
    mesh_fields(a1, source, document, pin_sha256)
    m = source.mesh
    a1.done('v%d, %d vertices, %d indices, %d LOD lists, %d streams, tail %s' % (
        m['version'], source.vertices, m['indexCount'], len(m['lods']), len(source.streams), bool(m['tail'])))
    a2 = common.Recorder(result.check(CHECK_A2))
    census = source.census()
    common.compare_coverage(a2, info, census)
    a2.done('%d census elements' % len(census))
    a3 = common.Recorder(result.check(CHECK_A3))
    mesh_geometry(a3, source, document)
    a3.done('%d vertices, %d triangles, %d LOD lists' % (source.vertices, m['indexCount'] // 3, len(m['lods'])))
    expectations = result.check(CHECK_EXPECTATIONS)
    compare_expectations(expectations, mesh_expectation_record(source), expectation)
    return {'A1': a1.check, 'A2': a2.check, 'A3': a3.check, 'expectations': expectations}


CONTROL_LEGACY = 'A3: the legacy two-rounding position route in the oracle'
CONTROL_INDEX = 'A3: one index byte flipped in a copy of the source'
CONTROL_VERTEX = 'A3: one vertex moved in a copy of the dump'
CONTROL_W = 'A3: the engine\'s tangent W map (the stored sign) in the oracle'
CONTROL_BGRA = 'A1: the stored B, G, R, A color order in the oracle'
CONTROLS = (CONTROL_LEGACY, CONTROL_INDEX, CONTROL_VERTEX, CONTROL_W, CONTROL_BGRA, common.CONTROL_CENSUS)


def run_control(name, sample_id, source, document, info, pristine, work_dir):
    """One control: the SAME check function on a mutated copy or under the mutated oracle rule, judged at its label."""
    os.makedirs(work_dir, exist_ok=True)
    if name == common.CONTROL_CENSUS:
        return common.run_census_control(sample_id, info, source.census(), pristine['A2'], work_dir)
    probe_result = HopResult('A-control', sample_id)
    m = source.mesh
    if name == CONTROL_LEGACY:
        control = common.control_record(name, 'positions')
        legacy = cover.positions_legacy(m).reshape(-1, 3)
        differ = int(np.count_nonzero(legacy.view(np.uint32) != source.positions.view(np.uint32)))
        if not differ:
            control['detail'] = 'not applicable: the two routes agree on every position component of this file'
            return control
        recorder = common.Recorder(probe_result.check(CHECK_A3 + ' (control)'))
        mesh_geometry(recorder, source, document, positions=legacy)
        control['detail'] = 'the oracle\'s positions by the legacy route (%d components differ from the one-rounding route)' % differ
        return common.control_verdict(control, recorder.check, pristine['A3'], 'positions', 'value')
    if name == CONTROL_INDEX:
        control = common.control_record(name, 'indices')
        indices = m['indices'].astype(np.int64)
        at = next((i for i in range(len(indices)) if (indices[i] ^ 1) < source.vertices), None)
        if at is None:
            control['detail'] = 'not applicable: no index can flip its low bit and stay in range'
            return control
        mutated = bytearray(source.data)
        offset = m['offsets']['indices'] + 4 + 2 * at
        mutated[offset] ^= 0x01
        path = common.write_bytes(os.path.join(work_dir, 'control-index-flipped.mesh'), bytes(mutated))
        recorder = common.Recorder(probe_result.check(CHECK_A3 + ' (control)'))
        mesh_geometry(recorder, MeshSource(bytes(mutated), source.name), document)
        control['detail'] = 'the low bit of index %d (byte %d) flipped in %s' % (at, offset, path)
        control['files'] = {'source': path, 'sourceSha256': sha256_file(path)}
        return common.control_verdict(control, recorder.check, pristine['A3'], 'indices', 'value')
    if name == CONTROL_VERTEX:
        control = common.control_record(name, 'positions')
        mutated = json.loads(json.dumps(document))
        vertex = mutated['meshes'][0]['primitives'][0]['vertices'][0]
        vertex['position'][0] = float(np.float32(vertex['position'][0]) + np.float32(1))
        path = common.write_json(os.path.join(work_dir, 'control-vertex-moved.json'), {'schemaVersion': 1, 'document': mutated})
        recorder = common.Recorder(probe_result.check(CHECK_A3 + ' (control)'))
        mesh_geometry(recorder, source, mutated)
        control['detail'] = 'vertex 0 moved by +1 in x in %s' % path
        control['files'] = {'dump': path, 'dumpSha256': sha256_file(path)}
        return common.control_verdict(control, recorder.check, pristine['A3'], 'positions', 'value')
    if name == CONTROL_W:
        control = common.control_record(name, 'tangents')
        if source.tangents is None:
            control['detail'] = 'not applicable: the stream stores no tangents'
            return control
        codes = m['tangents'].astype(np.uint32) >> 30
        if not np.any((codes == 0) | (codes == 3)):
            control['detail'] = 'not applicable: no tangent carries W code 0 or 3, so both maps read the same (NaN) w'
            return control
        recorder = common.Recorder(probe_result.check(CHECK_A3 + ' (control)'))
        mesh_geometry(recorder, source, document, tangent_engine=True)
        control['detail'] = 'the oracle\'s tangent w read as the engine\'s stored sign (+1 for code 3, -1 for code 0)'
        return common.control_verdict(control, recorder.check, pristine['A3'], 'tangents', 'value')
    if name == CONTROL_BGRA:
        control = common.control_record(name, 'attributes/starfield.color/data')
        if not m['colorsCount']:
            control['detail'] = 'not applicable: the stream stores no colors'
            return control
        colors = m['colors'].reshape(-1, 4)
        if np.array_equal(colors[:, 0], colors[:, 2]):
            control['detail'] = 'not applicable: red equals blue on every vertex, so both orders give the same bytes'
            return control
        recorder = common.Recorder(probe_result.check(CHECK_A1 + ' (control)'))
        mesh_fields(recorder, source, document, None, bgra=True)
        control['detail'] = 'the oracle\'s color stream in the stored B, G, R, A order'
        return common.control_verdict(control, recorder.check, pristine['A1'], 'attributes/starfield.color/data', 'value')
    raise ValueError(name)


def run_hop_a(sample, context, work_dir):
    """Hop A over one sample: the entry bytes from the archive the exe read (directory index checked), the decode, the
    four checks and every control."""
    result = HopResult('A', sample['id'])
    try:
        archive = sample.get('source')
        if not archive or not os.path.isfile(archive):
            raise OracleError('the archive the exe read is not on disk: %r' % archive)
        data = context.read_entry(archive, sample.get('entry'), sample.get('entryIndex'))
        name = os.path.splitext(os.path.basename(str(sample.get('entry')).replace('\\', '/')))[0]
        source = MeshSource(data, name)
        document = load_json(sample['dump'])['document']
        info, info_path, note = common.fidelity_document(sample)
        result.check('inputs').ok('dump %s; coverage from %s (%s); %s :: %s' % (sample['dump'], info_path, note, archive, sample.get('entry')))
        checks = check_mesh(result, source, document, info, sample.get('sha256'), context.expectation(source.sha256))
        for name_ in CONTROLS:
            result.controls.append(run_control(name_, result.sample_id, source, document, info, checks,
                                               os.path.join(work_dir, common.safe_name(name_, 60))))
    except OracleError as failure:
        result.error = str(failure)
    except probe.MeshError as failure:
        result.error = 'the independent decoder refuses the source: %s' % failure
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result


# --------------------------------------------------------------------------------------------------------------------
# Gate scope (plan section 7, "Allowed Dropped reasons for a .mesh item")
# --------------------------------------------------------------------------------------------------------------------

SCOPE_EVIDENCE = {
    'geometry.source-attribute-storage-omitted': 'A1 compares the color, bone, weight and raw-UV streams byte for byte with the decoder',
    'source.opaque-payloads-omitted': 'A1 compares the header, quantization, meshlet, cull and sentinel rows with the decoder',
}


class Scope:
    """The Dropped rows a ``.mesh`` item may carry: the omitted source attribute streams, on a primitive that has the
    attribute the feature names, and the opaque payloads, on the document. The control target is primitive (0, 0), where
    a Faces-Dropped row is outside the scope (a ``.mesh`` has no polygon topology)."""

    def __init__(self, document):
        self.document = document

    def allow(self, row):
        code = row.get('reasonCode')
        target = row.get('target') or {}
        kind = target.get('kind')
        if code == 'geometry.source-attribute-storage-omitted':
            if kind != 'Primitive':
                return 'the attribute row targets a %s' % kind
            meshes = self.document.get('meshes') or []
            index, primitive = target.get('index'), target.get('primitiveIndex')
            try:
                attributes = meshes[index]['primitives'][primitive].get('attributes') or []
            except (IndexError, KeyError, TypeError):
                return 'the attribute row targets no dump primitive'
            ordinal = str(row.get('featureId') or '').rsplit('/', 1)[-1]
            if not ordinal.isdigit() or int(ordinal) >= len(attributes):
                return 'feature %r names no attribute of the primitive (%d attributes)' % (row.get('featureId'), len(attributes))
            return None
        if code == 'source.opaque-payloads-omitted':
            return None if kind == 'Document' else 'the opaque-payload row targets a %s' % kind
        return 'not in the Starfield .mesh gate scope'

    def control_target(self):
        meshes = self.document.get('meshes') or []
        if not meshes or not meshes[0].get('primitives'):
            return None
        return {'kind': 'Primitive', 'index': 0, 'primitiveIndex': 0}

    def allowed_rows(self):
        rows = [{'target': {'kind': 'Document', 'index': None, 'primitiveIndex': None, 'morphTargetIndex': None},
                 'featureId': 'source/opaque-metadata', 'outcome': 'Dropped', 'reasonCode': 'source.opaque-payloads-omitted',
                 'description': 'synthetic allowed row', 'bounds': None, 'isPending': False}]
        for m, mesh in enumerate(self.document.get('meshes') or []):
            for p, primitive in enumerate(mesh.get('primitives') or []):
                for ordinal, _ in enumerate(primitive.get('attributes') or []):
                    rows.append({'target': {'kind': 'Primitive', 'index': m, 'primitiveIndex': p, 'morphTargetIndex': None},
                                 'featureId': 'geometry/source-attributes/%d' % ordinal, 'outcome': 'Dropped',
                                 'reasonCode': 'geometry.source-attribute-storage-omitted', 'description': 'synthetic allowed row',
                                 'bounds': None, 'isPending': False})
        return rows

    def describe(self):
        return '.mesh item; allowed Dropped reasons: %s' % '; '.join('%s [%s]' % (k, v) for k, v in SCOPE_EVIDENCE.items())


# --------------------------------------------------------------------------------------------------------------------
# Synthetic exercises
# --------------------------------------------------------------------------------------------------------------------

def synthetic_control_exercise(control_name, work_dir=None, builder=None):
    """One hop-A control on the hand-built mesh of ``starfield_gate2_synthetic``: the SAME checks, mutation and verdict;
    ``detected`` only when the verdict is a detection AND the set's own A1, A2 and A3 checks pass. ``builder(work_dir)``
    replaces the set builder (a self-check passes a drifted one). None for a name that is not a hop-A control."""
    if control_name not in CONTROLS:
        return None
    import starfield_gate2_synthetic as synthetic
    work_dir = work_dir or tempfile.mkdtemp(prefix='gate2-starfield-synthetic-')
    artifacts = (builder or synthetic.write_set)(work_dir)
    document = load_json(artifacts['dump'])['document']
    info = load_json(artifacts['fidelity'])
    source = MeshSource(common.read_bytes(artifacts['source']), artifacts['name'])
    pristine = HopResult('A-synthetic', 'synthetic')
    checks = check_mesh(pristine, source, document, info, None, None)
    control = run_control(control_name, 'synthetic', source, document, info, checks, os.path.join(work_dir, 'control'))
    counted = [checks['A1'], checks['A2'], checks['A3']]
    pristine_passed = all(c.passed is True for c in counted)
    verdict = control.get('detected')
    state = 'pristine A1, A2 and A3 checks passed' if pristine_passed else \
        'pristine %s; the synthetic set is out of step with the oracle, so the exercise reads NOT detected' % '; '.join(
            '%s %s at %s' % (c.name.split(':')[0], 'FAILED' if c.passed is False else 'not run', c.mismatches[0] if c.mismatches else c.detail)
            for c in counted if c.passed is not True)
    files = control.get('files') or {}
    return {
        'control': control_name, 'detected': verdict is True and pristine_passed, 'verdict': verdict, 'pristinePassed': pristine_passed,
        'detail': '%s (synthetic mesh; %s)' % (control.get('detail'), state),
        'expectedMismatchWhere': control.get('expectedMismatchWhere'),
        'artifactSha256': dict(artifacts['sha256'], **{'mutated': v for k, v in files.items() if k.endswith('Sha256')}),
        'firstMismatch': control.get('firstMismatch'),
        'pristineChecks': [{'name': c.name, 'status': c.to_dict()['status'], 'detail': c.detail,
                            'firstMismatch': c.mismatches[0].to_dict() if c.mismatches else None} for c in counted],
        'files': artifacts.get('files'), 'workDir': work_dir,
    }


def synthetic_scope_document(work_dir):
    import starfield_gate2_synthetic as synthetic
    return load_json(synthetic.write_set(work_dir)['dump'])['document']

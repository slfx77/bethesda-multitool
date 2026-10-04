# SPDX-License-Identifier: 0BSD
"""Shared helpers of the gate-1c harness: the XnGine view of an exact dump, the per-sample oracle context and the
small rules every hop restates.

The dump is read with gate 1a's ``dump_reader.Dump`` (imported from the sibling ``gate1a`` directory, never copied);
this module adds what the XnGine readers put beside the geometry: native rows by kind and target, the two source
attribute streams (``xngine.uv16``, ``xngine.plane``), the plane-local view of every drawn plane (``reader_planes``, the
Python restatement of the test project's ``XnGineLegacyComparison.ReaderPlanes`` and ``StoredCorners``), palettes and
diagnostics. ``SampleOracle`` holds one sample's payload (SHA-256 checked against the cover pin before anything reads
it) and runs each independent probe once: ``xngine_probe_json.extract`` (A6, A2), ``rg3dc_probe_json.extract`` (A7, A2),
``texture_probe.a4x_rows`` (A4x) and ``legacy_uv`` (A3x). Nothing here imports or runs BMT code.
"""

import base64
import hashlib
import json
import os
import struct
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
GATE1A = os.path.join(os.path.dirname(HERE), 'gate1a')
for path in (HERE, GATE1A):
    if path not in sys.path:
        sys.path.insert(0, path)

from dump_reader import Dump  # noqa: E402
from gate1a_common import OracleError, f32  # noqa: E402

XNGINE_FORMAT = 'bmt.xngine.3d'
STACK_FORMAT = 'bmt.redguard.3dc'
XNGINE_FORMATS = (XNGINE_FORMAT, STACK_FORMAT)
UV_ATTRIBUTE = 'xngine.uv16'
PLANE_ATTRIBUTE = 'xngine.plane'
HEADER_KIND = 'bmt.xngine.header'
PLANES_KIND = 'bmt.xngine.planes'
OMITTED_KIND = 'bmt.xngine.omitted-planes'
UNREFERENCED_KIND = 'bmt.xngine.unreferenced-points'
PLANE_DATA_KIND = 'bmt.xngine.plane-data'
OBJECT_DATA_KIND = 'bmt.xngine.object-data'
UNCLAIMED_KIND = 'bmt.xngine.unclaimed'
UV_RULE_KIND = 'bmt.xngine.uv-rule'
CONTAINER_KIND = 'bmt.xngine.container'
MATERIAL_KIND = 'bmt.xngine.material'
STACK_HEADER_KIND = 'bmt.redguard.3dc.header'
STACK_PREAMBLE_KIND = 'bmt.redguard.3dc.preamble'
STACK_FRAMES_KIND = 'bmt.redguard.3dc.frames'
STACK_UNACCOUNTED_KIND = 'bmt.redguard.3dc.unaccounted'
STACK_UNREFERENCED_KIND = 'bmt.redguard.3dc.unreferenced-points'
STACK_CLIP_KIND = 'bmt.redguard.3dc.clip'
FALLBACK_TEXTURE_SIZE = 64
SWATCH_SIZE = {'Daggerfall': 32, 'Redguard': 32, 'Battlespire': 4}
# ClassicModelUnits (cut-1c plan section 6.3): the literal rows, written here as the plan states them.
METERS_PER_UNIT = {'Daggerfall': 1.0 / 10240, 'Redguard': 1.0 / 20480, 'Battlespire': 1.0 / 16384}
CONTAINER_KIND_NAMES = {'arch3d-bsa': 'NumberedXnGineBsa', 'xngine-bsa': 'NamedXnGineBsa', 'rob': 'RedguardRob'}
PACKED_UV_LIMIT = 905
CLIP_RATE = 15


def sha256_hex(data):
    return hashlib.sha256(data).hexdigest()


def corner_of_vertex(count, vertex):
    """The source corner a plane-local vertex carries (XnGineModelGeometry.CornerOfVertex, restated): 0 for vertex 0,
    else ``count - vertex``; the mapping is its own inverse."""
    return 0 if vertex == 0 else count - vertex


def material_name(key, plane_header):
    """The legacy material name of a texture key: ``TEXTURE.aaa#r`` with (key >> 7, key & 0x7F) for the 8-byte plane
    header (Daggerfall, Redguard) and the u32's high and low words for the 10-byte one (Battlespire)."""
    archive, record = ((key >> 16, key & 0xFFFF) if plane_header == 10 else (key >> 7, key & 0x7F))
    return 'TEXTURE.%03d#%d' % (archive, record)


def unpack_uv(value):
    """The reference's packed-UV unfold (XnGineMesh.UnpackUv, restated): a value outside (-14336, 14336), or exactly
    -7168, moves to its nearest multiple of 8192 removed."""
    if -14336 < value < 14336 and value != -7168:
        return value
    next_multiple = (((value - 1) >> 13) + 1) << 13
    previous = next_multiple - 8192
    multiple = previous if value - previous < next_multiple - value else next_multiple
    return value - multiple


def load_json(path):
    with open(path, 'rb') as handle:
        return json.loads(handle.read().decode('utf-8'))


# --------------------------------------------------------------------------- the dump, XnGine view

class XDump:
    """gate 1a's ``Dump`` plus the XnGine readers' native rows, palettes and diagnostics. ``path`` may be None when the
    caller passes an already-parsed envelope (a synthetic or mutated copy)."""

    def __init__(self, path=None, envelope=None):
        if envelope is not None:
            import tempfile
            handle, temporary = tempfile.mkstemp(suffix='.json', prefix='gate1c-dump-')
            with os.fdopen(handle, 'w', encoding='utf-8') as out:
                json.dump(envelope, out)
            try:
                self.dump = Dump(temporary)
            finally:
                os.remove(temporary)
        else:
            self.dump = Dump(path)
        self.document = self.dump.document
        self.source_format = self.document.get('sourceFormat')
        self.native = list(self.document.get('nativeStates') or [])
        self.palettes = list(self.document.get('palettes') or [])
        self.diagnostics = list(self.document.get('diagnostics') or [])

    @property
    def meshes(self):
        return self.dump.meshes

    def primitives(self):
        return [p for mesh in self.dump.meshes for p in mesh['primitives']]

    def rows(self, kind, target_kind=None, index=None):
        out = []
        for row in self.native:
            if row.get('kind') != kind:
                continue
            target = row.get('target') or {}
            if target_kind is not None and target.get('kind') != target_kind:
                continue
            if index is not None and target.get('index') != index:
                continue
            out.append(row)
        return out

    def payload(self, kind, required=True):
        rows = self.rows(kind)
        if len(rows) != 1:
            if required:
                raise OracleError('the dump carries %d %s row(s), expected one' % (len(rows), kind))
            return None
        return json.loads(rows[0]['payloadJson'])

    def raw_content(self, row):
        if not row.get('hasRawContent'):
            return None
        return base64.b64decode(row.get('rawContent') or '')

    def diagnostic_codes(self):
        return [d.get('code') for d in self.diagnostics]


def attribute_index(primitive, name):
    for index, stream in enumerate(primitive.attributes):
        if stream['name'] == name:
            return index
    return None


def attribute_values(primitive, name):
    """The named source attribute's tuples (count, components), or None when the primitive does not carry it."""
    index = attribute_index(primitive, name)
    return None if index is None else primitive.attribute_tuples(index)


def repeated_point_layout(xdump):
    """The uv-rule row's ``repeatedPointPlaneCorners`` by ordinal: {ordinal: entry}. Raises when the row summarized the
    list (it exceeded one row's payload budget), which no retail mesh reaches (at most 9 planes, slice 7)."""
    rule = xdump.payload(UV_RULE_KIND)
    entries = rule.get('repeatedPointPlaneCorners')
    if entries is None:
        return {}
    if not isinstance(entries, list):
        raise OracleError('the uv-rule row summarized its repeated-point corner lists')
    return {int(e['ordinal']): e for e in entries}


def reader_planes(xdump):
    """Every drawn plane as the reader wrote it, keyed by source plane ordinal: its primitive, first vertex and vertex
    count, its vertices (positions and normals as float32 rows, texCoords), its source points, its faces and their
    stored-UV tuples (plane-local vertex ordinals), and its triangles (plane-local, in index order). A one-face plane
    takes its range from its face (sequential corners); a plane whose corners repeat a source point from the uv-rule
    row. The ranges must tile every primitive's vertices and every face and triangle must lie in one range, or the
    layout is not the reader's documented one (OracleError)."""
    layout = repeated_point_layout(xdump)
    planes = {}
    for p, prim in enumerate(xdump.primitives()):
        if prim.faces is None or prim.point_indices is None:
            raise OracleError('primitive %d (%s) carries no faces or no point indices' % (p, prim.name))
        sizes = [int(v) for v in prim.faces['faceSizes']]
        corners = [int(v) for v in prim.faces['cornerIndices']]
        ordinals = attribute_values(prim, PLANE_ATTRIBUTE)
        uv = attribute_values(prim, UV_ATTRIBUTE)
        if ordinals is None or uv is None:
            raise OracleError('primitive %d (%s) lacks the %s or %s stream' % (p, prim.name, PLANE_ATTRIBUTE, UV_ATTRIBUTE))
        if len(ordinals) != len(sizes) or len(uv) != len(corners):
            raise OracleError('primitive %d: %d plane ordinals for %d faces, %d uv tuples for %d corners'
                              % (p, len(ordinals), len(sizes), len(uv), len(corners)))
        ranges = {}
        for ordinal, entry in layout.items():
            if int(entry['primitive']) == p:
                ranges[ordinal] = (int(entry['firstVertex']), len(entry['points']))
        faces, face_uv = {}, {}
        cursor = 0
        for f, size in enumerate(sizes):
            face = corners[cursor:cursor + size]
            ordinal = int(ordinals[f][0])
            if ordinal not in layout:
                if ordinal in ranges or face != list(range(face[0], face[0] + size)):
                    raise OracleError('plane %d appears twice or its face is not sequential' % ordinal)
                ranges[ordinal] = (face[0], size)
            faces.setdefault(ordinal, []).append(face)
            face_uv.setdefault(ordinal, []).extend((int(u), int(v)) for u, v in uv[cursor:cursor + size])
            cursor += size
        owner = [-1] * prim.vertex_count
        for ordinal, (first, count) in ranges.items():
            for v in range(first, first + count):
                if v >= len(owner) or owner[v] != -1:
                    raise OracleError('plane %d overlaps another or runs past the vertices' % ordinal)
                owner[v] = ordinal
        if -1 in owner:
            raise OracleError('primitive %d: the planes do not cover its vertices' % p)
        triangles = {ordinal: [] for ordinal in ranges}
        indices = [int(i) for i in prim.indices]
        for t in range(0, len(indices) - 2, 3):
            a, b, c = indices[t:t + 3]
            plane = owner[a]
            if owner[b] != plane or owner[c] != plane:
                raise OracleError('triangle %d spans two planes' % (t // 3))
            first = ranges[plane][0]
            triangles[plane].append((a - first, b - first, c - first))
        points = [int(v) for v in prim.point_indices['values']]
        for ordinal, (first, count) in ranges.items():
            local = [[v - first for v in face] for face in faces.get(ordinal, [])]
            if any(v < 0 or v >= count for face in local for v in face):
                raise OracleError('a face of plane %d reaches outside its vertices' % ordinal)
            planes[ordinal] = {
                'plane': ordinal, 'primitive': p, 'first': first, 'count': count,
                'positions': prim.positions[first:first + count], 'normals': prim.normals[first:first + count],
                'uv0': prim.uv0[first:first + count], 'points': points[first:first + count],
                'faces': local, 'faceUv': face_uv.get(ordinal, []), 'triangles': triangles[ordinal],
                'repeated': ordinal in layout,
            }
    return planes


def stored_corners(planes, layout):
    """{(plane, source corner): (point, u, v)} from the reader's planes: a one-face plane's corners from its face and
    stored-UV tuples, a repeated-point plane's from its uv-rule entry (StoredCorners, restated)."""
    out = {}
    for ordinal, plane in planes.items():
        n = plane['count']
        if ordinal in layout:
            entry = layout[ordinal]
            for q in range(n):
                out[(ordinal, q)] = (int(entry['points'][q]), int(entry['u'][q]), int(entry['v'][q]))
            continue
        if len(plane['faces']) != 1:
            raise OracleError('plane %d is drawn as %d faces but the uv-rule row does not list it' % (ordinal, len(plane['faces'])))
        face = plane['faces'][0]
        for i, vertex in enumerate(face):
            u, v = plane['faceUv'][i]
            out[(ordinal, corner_of_vertex(n, vertex))] = (plane['points'][vertex], u, v)
    return out


def uv_stream_digest(corner_map):
    """The probe's stored-UV stream digest over (plane, corner) ascending: int32 plane, corner, point, int16 u, v."""
    digest = hashlib.sha256()
    for (plane, corner) in sorted(corner_map):
        point, u, v = corner_map[(plane, corner)]
        digest.update(struct.pack('<iiihh', plane, corner, point, u, v))
    return len(corner_map), digest.hexdigest()


# --------------------------------------------------------------------------- the per-sample oracle context

class SampleOracle:
    """One sample's payload and its independent probes, each computed once. The payload is read from the artifacts
    manifest's ``payload`` file and must reproduce the cover pin (size and SHA-256), or nothing compares against it."""

    def __init__(self, sample, payload=None):
        self.sample = sample
        if payload is None:
            path = sample.get('payload')
            if not path or not os.path.isfile(path):
                raise OracleError('the sample has no payload file (resolution writes it): %r' % path)
            with open(path, 'rb') as handle:
                payload = handle.read()
        if sample.get('sha256') and sha256_hex(payload) != sample['sha256']:
            raise OracleError('the payload hashes to %s, not the cover pin %s' % (sha256_hex(payload), sample['sha256']))
        self.payload = payload
        self.plane_header = int(sample.get('planeHeader') or 8)
        self._cache = {}

    @property
    def is_stack(self):
        if 'is_stack' not in self._cache:
            import rg3dc_probe
            self._cache['is_stack'] = bool(rg3dc_probe.shape_test(self.payload))
        return self._cache['is_stack']

    def static_probe(self):
        if 'static' not in self._cache:
            import xngine_probe_json
            self._cache['static'] = xngine_probe_json.extract(self.payload, self.plane_header)
        return self._cache['static']

    def stack_probe(self):
        if 'stack' not in self._cache:
            import rg3dc_probe_json
            self._cache['stack'] = rg3dc_probe_json.extract(self.payload)
        return self._cache['stack']

    def texture_rows(self):
        """The A4x rows: the static probe's ``texture_probe.a4x_rows`` over the sample's data roots and ROB stem, or for a
        .3DC the keyframe keys resolved the reader's .3DC way (solid keys only; textured keys untextured, plan D3)."""
        if 'texture' not in self._cache:
            import texture_probe
            roots = [r for r in self.sample.get('dataRoots') or [] if os.path.isdir(r)]
            game = (self.sample.get('game') or '').lower()
            if self.is_stack:
                self._cache['texture'] = stack_texture_rows(self.stack_probe(), roots, self.sample.get('robStem'))
            else:
                self._cache['texture'] = texture_probe.a4x_rows(self.payload, self.plane_header, game, roots,
                                                                self.sample.get('robStem'))
        return self._cache['texture']

    def keys(self):
        """The primitive keys in first-use order (emptied keys removed), from the probe."""
        if self.is_stack:
            probe = self.stack_probe()
            return list(dict.fromkeys(p['key'] for p in probe['planes'] if p['triangles']))
        probe = self.static_probe()
        emptied = set(probe['emptied_keys'])
        return [k for k in probe['texture_keys_first_use'] if k not in emptied]


def stack_texture_rows(probe, roots, rob_stem):
    """The A4x rows of a .3DC keyframe (plan decision D3): per primitive key, sets 000 and 001 resolve to a solid color
    through the Redguard palette rule (``texture_probe.redguard_palette_file``: a loose stack takes art_pal.col, a ROB
    stack its map palette) and every other key stays untextured; no image is ever bound."""
    import texture_probe
    keys = list(dict.fromkeys(p['key'] for p in probe['planes'] if p['triangles']))
    resolutions, palettes = [], []
    palette_state = {}
    for key in keys:
        archive, record = texture_probe.redguard_key_parts(key)
        row = {'key': key, 'archive': archive, 'record': record, 'material': 'TEXTURE.%03d#%d' % (archive, record)}
        if archive not in texture_probe.DF_SOLID_SETS:
            row.update({'kind': 'untextured', 'reason': '.3DC UVs are undecoded (plan decision D3)'})
            resolutions.append(row)
            continue
        if 'palette' not in palette_state:
            rule, name, path = texture_probe.redguard_palette_file(roots, rob_stem)
            if path is None:
                palette_state['palette'] = (None, 'the palette %s is unavailable' % name)
            else:
                with open(path, 'rb') as handle:
                    parsed = texture_probe.col_parse(handle.read(), os.path.basename(path))
                palettes.append({'container': 'COL', 'file': os.path.basename(path), 'path': path, 'rule': rule,
                                 'sha256': parsed['sha256'], 'plte_sha256': parsed['plte_sha256'], 'plte': parsed['rgb'],
                                 'encoding': 'rgb8', 'entries': 256, 'tables': []})
                palette_state['palette'] = (0, None)
        palette, reason = palette_state['palette']
        if palette is None:
            row.update({'kind': 'missing', 'reason': reason})
        else:
            index = record if archive == 0 else 128 + record
            plte = palettes[palette]['plte']
            row.update({'kind': 'solid', 'palette': palette, 'paletteIndex': index, 'rgb8': list(plte[index * 3:index * 3 + 3])})
        resolutions.append(row)
    return {'keys': keys, 'resolutions': resolutions, 'images': [], 'palettes': palettes}


def expected_texture_size(resolution, game, stack):
    """The texel size a primitive's portable UVs divide by (the uv-rule row's ``textureSizes``, restated): a .3DC key the
    64-texel fallback (D3), an image its own size, a solid its legacy swatch (32, or 4 for Battlespire), else 64."""
    if stack:
        return FALLBACK_TEXTURE_SIZE, FALLBACK_TEXTURE_SIZE
    kind = resolution.get('kind')
    if kind == 'image':
        return int(resolution['width']), int(resolution['height'])
    if kind == 'solid':
        size = SWATCH_SIZE.get(game, FALLBACK_TEXTURE_SIZE)
        return size, size
    return FALLBACK_TEXTURE_SIZE, FALLBACK_TEXTURE_SIZE


def srgb_to_linear(value):
    """XnGineModelTextures.SrgbToLinear, restated: the sRGB transfer function in double, rounded to float32."""
    c = value / 255.0
    return f32(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4)


def verdict(check, findings, where, detail=None):
    """Fails ``check`` with the first finding (every finding kept in its data, up to 40), else passes it with
    ``detail``; returns the check."""
    from gate1a_common import Mismatch
    check.data['findings'] = list(findings)[:40]
    if findings:
        check.fail(Mismatch(where, 'value', findings[0]))
    else:
        check.ok(detail)
    return check


def bits(values):
    return np.ascontiguousarray(np.asarray(values, dtype=np.float32)).view(np.uint32)

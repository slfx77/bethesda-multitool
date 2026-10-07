# SPDX-License-Identifier: 0BSD
"""Hop A6: the static XnGine ``.3D`` reader's exact dump against the independent probe ``xngine_probe``.

The probe decodes the sample's payload on its own (the 64-byte header, the point and normal lists, every plane's count,
unknown byte, texture key, header tail and STORED corners, the plane-data area, the D5 triangulation); the dump is what
``mesh dump --native`` wrote. Compared, after the reader's declared normalization, the half turn about X
``Q = diag(1, -1, -1)`` (positions ``(x, -y, -z)`` and normals ``(nx, -ny, -nz) / 256``, each negation applied to the
float so a zero Y or Z is -0.0, compared bit for bit), with every face in its STORED corner order
``(c0, c1, .., c(n-1))`` and each reference triangle ``(A, B, C)`` written as is (Q is proper, so nothing is reversed;
FALL.EXE, GAME.EXE and RG.EXE display the native frame right-handed, 2026-10-06), exactly as the test project's
``Cut1cXnGineOracleTests.CompareA6`` compares the in-process document:

1. payload and header row: the source digest, every header field, the walk's end, the record length;
2. planes row: every plane's corner count, unknown byte, key and header tail (or the canonical digest of a summarized row);
3. geometry: per drawn plane every vertex position, normal, color and source point, its faces (one face of all corners,
   or the kept triangles naming three distinct points for a plane whose corners repeat a source point), the stored u and
   v of every face corner, and the triangle stream;
4. omissions and order: the no-triangle planes (membership, reason, corners, stored UVs, normal, kept corners), the
   emptied keys, the primitive order and the triangulation counts of the uv-rule row;
5. carried rows: the repeated-point planes, the unreferenced points, the plane-data row and the whole stored-UV stream
   (drawn and omitted planes) by the probe's own digest;
6. identity: the game, layout and object id, the unit row, the basis, the container row against the resolver's facts
   and the cover pins, the reader's unfold decision (plan D2) and its count recomputed from the stored values, and the
   static +16 diagnostic wherever the header's +16 is not zero.

Control: one stored u byte flipped in a copy of the PAYLOAD (plane 0, corner 1; the offset taken from the header), probed
again and compared with the UNCHANGED dump: the stored-UV comparisons must report it where the pristine comparison
passed. Shares no code with BMT.
"""

import os
import struct
import traceback

import numpy as np

import gate1c_common as common
import xngine_probe
import xngine_probe_json
from gate1a_common import HopResult, Mismatch, OracleError, f32

CONTROL_UV_BYTE = 'one stored u byte flipped in a copy of the payload (plane 0, corner 1)'
CONTROL_ORDER = (CONTROL_UV_BYTE,)
CHECK_NAMES = (
    'payload and header row against the probe',
    'planes row against the probe',
    'geometry per drawn plane against the probe (positions, normals, points, faces, stored UVs, triangles)',
    'omitted planes, emptied keys, primitive order and triangulation counts',
    'repeated-point planes, unreferenced points, plane data and the stored-UV stream digest',
    'identity, units, basis, container and unfold against the manifest and the stored values',
)
HEADER_FIELDS = (
    ('tag', 'tag'), ('pointCount', 'point_count'), ('planeCount', 'plane_count'), ('radius', 'radius'),
    ('plus16', 'h16'), ('plus20', 'h20'), ('planeDataOffset', 'plane_data_offset'),
    ('objectDataOffset', 'object_data_offset'), ('objectDataCount', 'object_data_count'), ('plus36', 'h36'),
    ('plus40', 'h40'), ('plus44', 'h44'), ('pointListOffset', 'point_list_offset'),
    ('normalListOffset', 'normal_list_offset'), ('plus56', 'h56'), ('planeListOffset', 'plane_list_offset'))
STATIC_FRAME_DIAGNOSTIC = 'bmt.xngine.static-header-plus16'


def _bits_equal(a, b):
    return np.array_equal(common.bits(a), common.bits(b))


def expected_position(point):
    """(x, -y, -z) as float32, each negation applied to the float (so a zero Y or Z is -0.0, as the reader writes it)."""
    return [f32(point[0]), float(-np.float32(point[1])), float(-np.float32(point[2]))]


def expected_normal(normal):
    """(nx, -ny, -nz) / 256 as float32 (exact: a power-of-two division; a zero Y or Z component is -0.0)."""
    return [float(np.float32(normal[0]) / np.float32(256)), float(-np.float32(normal[1]) / np.float32(256)),
            float(-np.float32(normal[2]) / np.float32(256))]


def repeats_point(corners):
    points = [c[0] for c in corners]
    return len(set(points)) < len(points)


def distinct_points(corners, triangle):
    a, b, c = (corners[i][0] for i in triangle)
    return a != b and b != c and a != c


def compare_header(xdump, probe):
    diffs = []
    if (xdump.document.get('sourceProvenance') or {}).get('sha256') != probe['payload_sha256']:
        diffs.append('payload digest differs (dump %s, probe %s)' % ((xdump.document.get('sourceProvenance') or {}).get('sha256'),
                                                                     probe['payload_sha256']))
    header = xdump.payload(common.HEADER_KIND)
    theirs = probe['header']
    for mine, oracle in HEADER_FIELDS:
        if header.get(mine) != theirs[oracle]:
            diffs.append('header %s: dump %r, probe %r' % (mine, header.get(mine), theirs[oracle]))
    if header.get('planeListEnd') != probe['plane_list_end']:
        diffs.append('header planeListEnd: dump %r, probe %r' % (header.get('planeListEnd'), probe['plane_list_end']))
    if header.get('recordLength') != probe['length']:
        diffs.append('header recordLength: dump %r, probe %r' % (header.get('recordLength'), probe['length']))
    if header.get('sha256') != probe['payload_sha256']:
        diffs.append('header sha256 differs')
    return diffs


def plane_positions(payload, probe, plane_header):
    """Each plane's byte position in the record, walked from the header's plane-list offset (the probe's own walk
    order: header, then 8 bytes per corner)."""
    position = probe['header']['plane_list_offset']
    out = []
    for plane in probe['planes']:
        out.append(position)
        position += plane_header + 8 * plane['count']
    return out


def planes_digest(payload, probe, plane_header):
    """The reader's planes-canonical/1 digest restated: per plane int32 ordinal, u8 count, u8 unknown, u32 key, u8 tail
    length and the tail bytes, the tail being the plane header after the u16 key (8-byte header) or after the u16 at +2
    (10-byte header: the reader's tail starts at +4, so it holds the key's high word too)."""
    import hashlib
    digest = hashlib.sha256()
    for plane, start in zip(probe['planes'], plane_positions(payload, probe, plane_header)):
        tail = payload[start + 4:start + plane_header]
        digest.update(struct.pack('<iBBIB', plane['index'], plane['count'], plane['unknown1'], plane['key'], len(tail)))
        digest.update(tail)
    return digest.hexdigest()


def compare_planes_row(xdump, probe, payload, plane_header):
    diffs = []
    row = xdump.payload(common.PLANES_KIND)
    if row.get('count') != len(probe['planes']):
        diffs.append('planes row count %r, probe %d' % (row.get('count'), len(probe['planes'])))
    listed = row.get('planes')
    if isinstance(listed, dict):
        if listed.get('sha256') != planes_digest(payload, probe, plane_header) or listed.get('count') != len(probe['planes']):
            diffs.append('planes row summary digest differs from the probe planes')
        return diffs
    if not isinstance(listed, list) or len(listed) != len(probe['planes']):
        diffs.append('planes row lists %r planes, probe %d' % (None if listed is None else len(listed), len(probe['planes'])))
        return diffs
    for mine, theirs in zip(listed, probe['planes']):
        k = theirs['index']
        tail = mine.get('headerTail') or ''
        tail = tail[4:] if plane_header == 10 else tail
        if (mine.get('ordinal'), mine.get('pointCount'), mine.get('unknown1'), mine.get('textureKey'), tail) != \
                (k, theirs['count'], theirs['unknown1'], theirs['key'], theirs['tail']):
            diffs.append('plane %d header: dump %r, probe %r' % (k, (mine.get('ordinal'), mine.get('pointCount'), mine.get('unknown1'),
                                                                    mine.get('textureKey'), tail),
                                                                (k, theirs['count'], theirs['unknown1'], theirs['key'], theirs['tail'])))
    return diffs


def compare_geometry(xdump, probe, keyframe=None, flat=False):
    """Every drawn plane against the probe (see the module docstring). ``keyframe`` replaces the probe's points (a
    .3DC keyframe) and ``flat`` expects zero normals (plan decision D4). Plane-local vertex j carries stored corner j.
    Returns (differences, planes compared)."""
    diffs = []
    planes = common.reader_planes(xdump)
    points = keyframe if keyframe is not None else probe['points']
    normals = probe.get('normals')
    drawn_count = 0
    for theirs in probe['planes']:
        k = theirs['index']
        count = theirs['count']
        no_triangle = theirs['no_triangle'] if 'no_triangle' in theirs else not theirs['triangles']
        drawn = planes.get(k)
        if no_triangle == (drawn is not None):
            diffs.append('plane %d drawn state differs (probe no_triangle %s)' % (k, no_triangle))
            continue
        if drawn is None:
            continue
        drawn_count += 1
        corners = theirs['corners']
        if drawn['count'] != count:
            diffs.append('plane %d: %d vertices, probe %d corners' % (k, drawn['count'], count))
            continue
        normal = [0.0, 0.0, 0.0] if flat else expected_normal(normals[k])
        for q in range(count):
            point = corners[q][0]
            if not _bits_equal(drawn['positions'][q], expected_position(points[point])):
                diffs.append('plane %d corner %d position: dump %r, expected %r' % (k, q, list(map(float, drawn['positions'][q])),
                                                                                 expected_position(points[point])))
            if not _bits_equal(drawn['normals'][q], normal):
                diffs.append('plane %d corner %d normal: dump %r, expected %r' % (k, q, list(map(float, drawn['normals'][q])), normal))
            if drawn['points'][q] != point:
                diffs.append('plane %d corner %d point index: dump %d, probe %d' % (k, q, drawn['points'][q], point))
        triangles = [tuple(t) for t in theirs['triangles']]
        if repeats_point(corners):
            expected_faces = [list(t) for t in triangles if distinct_points(corners, t)]
        else:
            expected_faces = [list(range(count))]
        if drawn['faces'] != expected_faces:
            diffs.append('plane %d faces: dump %r, expected %r' % (k, drawn['faces'], expected_faces))
        else:
            cursor = 0
            for face in drawn['faces']:
                for q in face:
                    if tuple(drawn['faceUv'][cursor]) != (corners[q][1], corners[q][2]):
                        diffs.append('plane %d corner %d uv16: dump %r, probe %r' % (k, q, drawn['faceUv'][cursor], (corners[q][1], corners[q][2])))
                    cursor += 1
        actual = [tuple(t) for t in drawn['triangles']]
        if actual != triangles:
            diffs.append('plane %d triangle stream: dump %r, probe %r' % (k, actual[:6], triangles[:6]))
    for prim in xdump.primitives():
        if not np.all(prim.colors == np.float32(1)):
            diffs.append('primitive %s carries a color other than (1, 1, 1, 1)' % prim.name)
    return diffs, drawn_count


def expected_kept(points):
    n = len(points)
    if n < 3:
        return []
    if n == 3:
        return [0, 1, 2]
    return xngine_probe.kept_corners(points)


def omission_reason(points, plane):
    n = len(points)
    if n < 3:
        return 'fewer-than-3-corners'
    if n > 3 and plane['kept_corner_count'] < 3:
        return 'fewer-than-3-kept-corners'
    return 'zero-normal-no-area'


def compare_omissions(xdump, probe, plane_header):
    diffs = []
    points = probe['points']
    omitted_row = xdump.payload(common.OMITTED_KIND, required=False)
    listed = {int(p['ordinal']): p for p in (omitted_row or {}).get('planes') or []}
    expected = {p['plane'] for p in probe['no_triangle_planes']}
    if set(listed) != expected:
        diffs.append('omitted planes: dump %r, probe %r' % (sorted(listed), sorted(expected)))
    for plane in probe['planes']:
        k = plane['index']
        if k not in listed or k not in expected:
            continue
        mine = listed[k]
        corner_points = [points[c[0]] for c in plane['corners']]
        checks = (('points', [c[0] for c in plane['corners']]), ('u', [c[1] for c in plane['corners']]),
                  ('v', [c[2] for c in plane['corners']]), ('normal', list(probe['normals'][k])),
                  ('textureKey', plane['key']), ('reasonCode', omission_reason(corner_points, plane)),
                  ('keptCorners', expected_kept(corner_points)), ('referenceTriangles', len(plane['reference_stream'])))
        for field, value in checks:
            if mine.get(field) != value:
                diffs.append('omitted plane %d %s: dump %r, probe %r' % (k, field, mine.get(field), value))
    emptied = set(probe['emptied_keys'])
    listed_keys = {int(k['textureKey']) for k in (omitted_row or {}).get('omittedTextureKeys') or []}
    if listed_keys != emptied:
        diffs.append('emptied keys: dump %r, probe %r' % (sorted(listed_keys), sorted(emptied)))
    order = [common.material_name(k, plane_header) for k in probe['texture_keys_first_use'] if k not in emptied]
    names = [p.name for p in xdump.primitives()]
    if names != order:
        diffs.append('primitive order: dump %r, probe %r' % (names, order))
    rule = xdump.payload(common.UV_RULE_KIND)
    totals = probe['totals']
    drawn = [p for p in probe['planes'] if not p['no_triangle']]
    collinear = sum(p['count'] - p['kept_corner_count'] for p in drawn if p['count'] > 3)
    counts = (('referenceTriangles', totals['reference_triangles']), ('triangles', totals['triangles']),
              ('zeroAreaTriangles', totals['zero_area']), ('omittedZeroAreaTriangles', totals['omitted_zero_area']),
              ('foldedTriangles', totals['folded']), ('omittedPlanes', len(expected)), ('omittedTextureKeys', len(emptied)),
              ('collinearCornersDropped', collinear))
    for field, value in counts:
        if rule.get(field) != value:
            diffs.append('uv-rule %s: dump %r, probe %r' % (field, rule.get(field), value))
    return diffs


def compare_rows(xdump, probe, points=None, unreferenced_row=True):
    """The repeated-point planes, the unreferenced points (``unreferenced_row``: the static row; a .3DC carries its own,
    which hop A7 compares), the plane-data row and the stored-UV stream digest."""
    diffs = []
    points = points if points is not None else probe['points']
    rule = xdump.payload(common.UV_RULE_KIND)
    repeated = [p for p in probe['planes'] if not (p.get('no_triangle') if 'no_triangle' in p else not p['triangles'])
                and repeats_point(p['corners'])]
    ordinals = rule.get('repeatedPointPlaneOrdinals')
    if ordinals != [p['index'] for p in repeated] or rule.get('repeatedPointPlanes') != len(repeated):
        diffs.append('repeated-point planes: dump %r (%r), probe %r' % (ordinals, rule.get('repeatedPointPlanes'), [p['index'] for p in repeated]))
    entries = rule.get('repeatedPointPlaneCorners')
    if not isinstance(entries, list) or len(entries) != len(repeated):
        diffs.append('repeated-point corner lists: dump %r, probe %d planes' % (None if not isinstance(entries, list) else len(entries), len(repeated)))
    else:
        for mine, theirs in zip(entries, repeated):
            corners = theirs['corners']
            triangles = [tuple(t) for t in theirs['triangles']]
            # Each written face lists its corners as the face does: (A, B, C), the reference orientation (stored order).
            faces = [list(t) for t in triangles if distinct_points(corners, t)]
            left = [list(t) for t in triangles if not distinct_points(corners, t)]
            if (mine.get('ordinal'), mine.get('points'), mine.get('u'), mine.get('v'), mine.get('faces'), mine.get('leftOut')) != \
                    (theirs['index'], [c[0] for c in corners], [c[1] for c in corners], [c[2] for c in corners], faces, left):
                diffs.append('repeated-point plane %d differs from the probe corners and triangles' % theirs['index'])
    named = set()
    for p in probe['planes']:
        if not (p.get('no_triangle') if 'no_triangle' in p else not p['triangles']):
            named.update(c[0] for c in p['corners'])
    unreferenced = [i for i in range(len(points)) if i not in named]
    rows = xdump.rows(common.UNREFERENCED_KIND)
    if not unreferenced_row:
        pass
    elif not unreferenced:
        if rows:
            diffs.append('unreferenced-points row present, the probe names every point')
    elif len(rows) != 1:
        diffs.append('unreferenced-points row missing (%d points unreferenced)' % len(unreferenced))
    else:
        import json
        listed = json.loads(rows[0]['payloadJson']).get('points')
        expected = [{'point': p, 'position': list(points[p])} for p in unreferenced]
        if listed is not None and [{'point': e['point'], 'position': e['position']} for e in listed] != expected:
            diffs.append('unreferenced points differ: dump %r, probe %r' % (listed[:4], expected[:4]))
    if 'plane_data' in probe:
        data = probe['plane_data']
        rows = xdump.rows(common.PLANE_DATA_KIND)
        if data is None:
            if rows:
                diffs.append('plane-data row present only in the dump')
        else:
            import json
            payload = json.loads(rows[0]['payloadJson']) if len(rows) == 1 else None
            if payload is None or payload.get('sha256') != data['sha256'] or payload.get('start') != data['offset']:
                diffs.append('plane data differs: dump %r, probe %r' % (payload, data))
    planes = common.reader_planes(xdump)
    layout = common.repeated_point_layout(xdump)
    corners = common.stored_corners(planes, layout)
    omitted_row = xdump.payload(common.OMITTED_KIND, required=False)
    for plane in (omitted_row or {}).get('planes') or []:
        k = int(plane['ordinal'])
        for q, (point, u, v) in enumerate(zip(plane['points'], plane['u'], plane['v'])):
            corners[(k, q)] = (int(point), int(u), int(v))
    rows_count, digest = common.uv_stream_digest(corners)
    if (rows_count, digest) != (probe['uv_stream']['rows'], probe['uv_stream']['sha256']):
        diffs.append('stored-UV stream: dump %d rows %s, probe %d rows %s' % (rows_count, digest[:16], probe['uv_stream']['rows'],
                                                                           probe['uv_stream']['sha256'][:16]))
    return diffs


def expected_unfold(sample):
    return sample.get('game') == 'Daggerfall' and sample.get('containerKind') == 'arch3d-bsa' and \
        int(sample.get('entry') or 0) < common.PACKED_UV_LIMIT


def compare_identity(xdump, sample, probe):
    diffs = []
    header = xdump.payload(common.HEADER_KIND)
    game = sample.get('game')
    layout = 'Battlespire' if int(sample.get('planeHeader') or 8) == 10 else 'Daggerfall'
    if header.get('game') != game:
        diffs.append('game: dump %r, manifest %r (step %r, evidence %r)' % (header.get('game'), game, header.get('gameStep'),
                                                                          header.get('gameEvidence')))
    if header.get('layout') != layout or header.get('planeHeaderLength') != int(sample.get('planeHeader') or 8):
        diffs.append('layout: dump %r / %r, expected %r / %r' % (header.get('layout'), header.get('planeHeaderLength'), layout,
                                                                 sample.get('planeHeader')))
    if sample.get('containerKind') == 'arch3d-bsa' and header.get('objectId') != int(sample['entry']):
        diffs.append('object id: dump %r, manifest %r' % (header.get('objectId'), sample['entry']))
    diffs += compare_units_basis(xdump, game)
    diffs += compare_container(xdump, sample)
    rule = xdump.payload(common.UV_RULE_KIND)
    unfold = expected_unfold(sample)
    if rule.get('unfoldApplied') is not unfold:
        diffs.append('unfold applied: dump %r, expected %r (plan D2: Daggerfall ARCH3D ids below 905 only)' % (rule.get('unfoldApplied'), unfold))
    import legacy_uv
    expected_values = legacy_uv.reader_unfolded_values([[(c[1], c[2]) for c in p['corners']] for p in probe['planes']]) if unfold else 0
    if rule.get('unfoldedValues') != expected_values:
        diffs.append('unfolded values: dump %r, recomputed from the stored values %d' % (rule.get('unfoldedValues'), expected_values))
    if probe['header']['h16'] != 0 and STATIC_FRAME_DIAGNOSTIC not in xdump.diagnostic_codes():
        diffs.append('header +16 is %d but the %s diagnostic is absent' % (probe['header']['h16'], STATIC_FRAME_DIAGNOSTIC))
    return diffs


def compare_units_basis(xdump, game):
    diffs = []
    units = xdump.document.get('units') or {}
    expected = common.METERS_PER_UNIT.get(game)
    if expected is None or units.get('metersPerUnit') != expected:
        diffs.append('units: dump %r, the plan row for %s is %r' % (units.get('metersPerUnit'), game, expected))
    basis = xdump.document.get('sourceBasis') or {}
    if [float(v) for v in basis.get('up') or []] != [0.0, 1.0, 0.0] or [float(v) for v in basis.get('forward') or []] != [0.0, 0.0, 1.0] \
            or basis.get('handedness') != 'RightHanded' or basis.get('normalizedByReader') is not True:
        diffs.append('basis: dump %r, expected up +Y, forward +Z, RightHanded, normalized by the reader' %
                     ({k: basis.get(k) for k in ('up', 'forward', 'handedness', 'normalizedByReader')},))
    return diffs


def compare_container(xdump, sample):
    diffs = []
    rows = xdump.rows(common.CONTAINER_KIND)
    kind = sample.get('containerKind')
    if kind == 'loose':
        if rows:
            diffs.append('a loose sample carries a container row')
        return diffs
    if len(rows) != 1:
        return ['container row missing (%d rows) on a %s sample' % (len(rows), kind)]
    import json
    row = json.loads(rows[0]['payloadJson'])
    container_name = os.path.basename(sample.get('source') or '')
    expected = {'kind': common.CONTAINER_KIND_NAMES.get(kind), 'entryName': sample.get('entry'), 'entryIndex': sample.get('index'),
                'compressed': sample.get('storedSha256') is not None}
    for field, value in expected.items():
        if row.get(field) != value:
            diffs.append('container %s: dump %r, manifest %r' % (field, row.get(field), value))
    if (row.get('container') or '').upper() != container_name.upper():
        diffs.append('container file: dump %r, resolved %r' % (row.get('container'), container_name))
    if sample.get('storedSha256') and row.get('storedSha256') != sample['storedSha256']:
        diffs.append('stored digest: dump %r, manifest %r' % (row.get('storedSha256'), sample['storedSha256']))
    if kind == 'rob' and row.get('segmentType') != sample.get('segmentType'):
        diffs.append('segment type: dump %r, manifest %r' % (row.get('segmentType'), sample.get('segmentType')))
    return diffs


def differences(xdump, sample, probe, payload):
    """Every A6 difference, by check name (empty lists when the dump agrees)."""
    plane_header = int(sample.get('planeHeader') or 8)
    geometry, _ = compare_geometry(xdump, probe)
    return {
        CHECK_NAMES[0]: compare_header(xdump, probe),
        CHECK_NAMES[1]: compare_planes_row(xdump, probe, payload, plane_header),
        CHECK_NAMES[2]: geometry,
        CHECK_NAMES[3]: compare_omissions(xdump, probe, plane_header),
        CHECK_NAMES[4]: compare_rows(xdump, probe),
        CHECK_NAMES[5]: compare_identity(xdump, sample, probe),
    }


def record_checks(result, found, names=CHECK_NAMES):
    """One check per name, failing with the first difference found under it (every difference kept, up to 40)."""
    for name in names:
        check = result.check(name)
        diffs = found.get(name) or []
        check.data['differences'] = diffs[:40]
        check.data['differenceCount'] = len(diffs)
        if diffs:
            check.fail(Mismatch(name.split(':')[0], 'value', diffs[0]))
        else:
            check.ok()


def flip_uv_byte(payload, plane_header):
    """A copy of the payload with the low bit of plane 0's corner 1 stored u flipped; returns (bytes, offset)."""
    plane_list = struct.unpack_from('<i', payload, 60)[0]
    offset = plane_list + plane_header + 8 + 4
    mutated = bytearray(payload)
    mutated[offset] ^= 0x01
    return bytes(mutated), offset


def uv_control(xdump, sample, payload, pristine):
    """The A6 control (see the module docstring), judged at the stored-UV checks: detected when the pristine geometry and
    carried-row checks passed and the mutated probe's comparison fails there."""
    control = {'name': CONTROL_UV_BYTE, 'detected': None, 'detail': None, 'firstMismatch': None}
    plane_header = int(sample.get('planeHeader') or 8)
    try:
        mutated, offset = flip_uv_byte(payload, plane_header)
        probe = xngine_probe_json.extract(mutated, plane_header)
    except (xngine_probe.ProbeError, struct.error, IndexError) as failure:
        control['detail'] = 'not applicable: the mutated payload does not probe (%s)' % failure
        return control
    if pristine.get(CHECK_NAMES[2]) or pristine.get(CHECK_NAMES[4]):
        control['detected'] = False
        control['detail'] = 'the pristine stored-UV comparisons already fail, so the flip cannot be judged'
        return control
    found = differences(xdump, sample, probe, mutated)
    uv_diffs = [d for d in found[CHECK_NAMES[2]] if 'uv16' in d] + [d for d in found[CHECK_NAMES[4]] if d.startswith('stored-UV stream')]
    control['detected'] = bool(uv_diffs)
    control['detail'] = 'byte %d flipped: %s' % (offset, ('%d stored-UV difference(s) reported, first: %s' % (len(uv_diffs), uv_diffs[0]))
                                                 if uv_diffs else 'NOT detected')
    control['firstMismatch'] = {'where': 'stored UVs', 'kind': 'value', 'detail': uv_diffs[0]} if uv_diffs else None
    return control


def run(sample, oracle, work_dir=None):
    result = HopResult('A6', sample['id'])
    try:
        if oracle.is_stack:
            result.check('static .3D fields').skip('a .3DC frame stack: hop A7 compares it')
            return result
        if not sample.get('dump'):
            result.check('dump versus probe').skip('no dump artifact')
            return result
        xdump = common.XDump(sample['dump'])
        probe = oracle.static_probe()
        found = differences(xdump, sample, probe, oracle.payload)
        record_checks(result, found)
        result.controls.append(uv_control(xdump, sample, oracle.payload, found))
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result

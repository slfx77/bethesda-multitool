# SPDX-License-Identifier: 0BSD
"""Gate A7: exact RG-3DC raw retention, expansion, and declared portable UV mapping.

C1/C2 flags, K/S, all frames, raw normal/gradient hashes, fourth words and C5 cell
records are independent input-byte expectations. R4/R5 recovered words and R6
portable UVs are checked separately from original corner slots. R5 is a deterministic
application search, not unique authoring evidence; C3c rasterizer use remains open.
All prior pose/clip/identity/basis checks remain. Negative controls alter one non-key
narrow delta and one decoded UV word without altering original raw-slot provenance.
"""

import hashlib
import json
import struct
import traceback

import numpy as np

import gate1c_common as common
import hop_a6
import rg3dc_probe_json
import rg3dc_probe
import xngine_probe
from gate1a_common import HopResult, OracleError, f32

CONTROL_DELTA_BIT = 'one narrow delta bit flipped in the first non-key frame of the payload'
CONTROL_UV_WORD = 'one decoded UV word changed while raw source slots remain unchanged'
CONTROL_ORDER = (CONTROL_DELTA_BIT, CONTROL_UV_WORD)
CHECK_NAMES = (
    'payload, header, preamble and frames rows against the probe',
    'planes, frame-0 geometry, pose-union triangles and exact reconstructed UVs against the probe',
    'every pose rebuilt as integers through PointIndices against the probe digests',
    'unreferenced points against the probe poses',
    'pose clip: Step targets ending at N/15',
    'identity, actor units, diagnostics, basis and container',
)
HEADER_FIELDS = (('tag', 'tag'), ('pointCount', 'point_count'), ('planeCount', 'plane_count'), ('frameCount', 'frame_count'),
                 ('frameRecordDwords', 'record_dwords'), ('planeListEnd', 'plane_list_end'))
ACTOR_SCALE_DIAGNOSTIC = 'bmt.redguard.3dc.actor-scale-unknown'


def compare_rows(xdump, probe):
    diffs = []
    provenance = (xdump.document.get('sourceProvenance') or {}).get('sha256')
    if provenance != probe['payload_sha256']:
        diffs.append('payload digest: dump %r, probe %r' % (provenance, probe['payload_sha256']))
    header = xdump.payload(common.STACK_HEADER_KIND)
    for mine, theirs in HEADER_FIELDS:
        if header.get(mine) != probe[theirs]:
            diffs.append('header %s: dump %r, probe %r' % (mine, header.get(mine), probe[theirs]))
    for mine, theirs in (('plus44', 'h44'), ('radius', 'radius'), ('planeListOffset', 'plane_list_offset')):
        if header.get(mine) != probe['header'][theirs]:
            diffs.append('header %s: dump %r, probe %r' % (mine, header.get(mine), probe['header'][theirs]))
    if header.get('width') != probe['width'] or header.get('recordLength') != probe['length']:
        diffs.append('width or length: dump %r/%r, probe %r/%r' % (header.get('width'), header.get('recordLength'), probe['width'], probe['length']))
    preamble = xdump.payload(common.STACK_PREAMBLE_KIND)
    if preamble.get('dwords') != probe['preamble'] or preamble.get('frameTableOffset') != probe['preamble'][0] or \
            preamble.get('cellIndexLength') != probe['preamble'][2]:
        diffs.append('preamble: dump %r, probe %r' % (preamble.get('dwords'), probe['preamble']))
    fields = preamble.get('fields') or {}
    expected_fields = {'planeListLength': probe['preamble'][1], 'flags': probe['flags'],
                       'narrow': probe['width'] == 'narrow', 'rangeClass': probe['flags'] & 0xf000,
                       'keyFrame': probe['key_frame'], 'keyFrameApplied': probe['key_frame_applied'],
                       'storedMaximum': probe['preamble'][4], 'compressedByte': (probe['preamble'][5] >> 16) & 255,
                       'deltaShift': probe['delta_shift'], 'lowWord5': probe['preamble'][5] & 0xffff}
    for name, value in expected_fields.items():
        if fields.get(name) != value:
            diffs.append('preamble field %s: dump %r, expected %r' % (name, fields.get(name), value))
    frames = xdump.payload(common.STACK_FRAMES_KIND)
    listed = frames.get('frames')
    if isinstance(listed, dict):
        if listed.get('count') != probe['frame_count'] or listed.get('sha256') != frames_digest(probe):
            diffs.append('frames row summary differs from the probe table and block digests')
    elif not isinstance(listed, list) or len(listed) != probe['frame_count']:
        diffs.append('frames row lists %r frames, probe %d' % (None if listed is None else len(listed), probe['frame_count']))
    else:
        for f, (row, record) in enumerate(zip(listed, probe['table'])):
            fourth = record[3] if len(record) == 4 else None
            if (row.get('pointOffset'), row.get('normalOffset'), row.get('planeDataOffset'), row.get('fourthDword')) != \
                    (record[0], record[1], record[2], fourth):
                diffs.append('frame %d record: dump %r, probe %r' % (f, row, record))
            if row.get('normalsSha256') != probe['normals_sha256'][f] or row.get('planeDataSha256') != probe['plane_data_sha256'][f]:
                diffs.append('frame %d block digests differ' % f)
    gap = probe['gap']
    rows = xdump.rows(common.STACK_CELL_INDEX_KIND)
    if gap is None:
        if rows:
            diffs.append('a cell-index row is present, the probe tiles without a gap')
    else:
        payload = json.loads(rows[0]['payloadJson']) if len(rows) == 1 else {}
        if payload.get('start') != gap[0] or payload.get('length') != gap[1]:
            diffs.append('cell-index region: dump %r, probe %r' % ({k: payload.get(k) for k in ('start', 'length')}, gap))
        expected = probe['cell_index']
        if payload.get('headerOffset') != probe['header']['object_data_offset'] \
                or payload.get('declaredLength') != probe['unaccounted'] \
                or payload.get('decoded') != expected['decoded'] \
                or payload.get('sha256') != probe['cell_index_sha256']:
            diffs.append('cell-index identity, raw digest or decode result differs')
        if expected['decoded']:
            cells = expected['cells']
            if payload.get('declaredCount') != expected['declaredCount'] \
                    or payload.get('queried') != (expected['declaredCount'] > 0) \
                    or payload.get('cells') != len(cells) or payload.get('entries') != expected['entries']:
                diffs.append('cell-index count/query fields differ')
            records = [{'origin': [c['x'], c['y'], c['z']], 'size': c['size'], 'entries': c['entries']} for c in cells]
            if payload.get('records') is not None and payload['records'] != records:
                diffs.append('cell-index decoded records differ')
            if payload.get('records') is None and len(rows) == 1:
                raw = xdump.raw_content(rows[0])
                if raw is None or common.sha256_hex(raw) != probe['cell_index_sha256']:
                    diffs.append('summarized cell index has no independently matching raw content')
    return diffs


def frames_digest(probe):
    """The reader's frames-canonical/1 digest restated from the probe: per frame int32 ordinal and the three offsets, u8
    whether a fourth dword exists, int32 fourth dword (0 when absent), the 32-byte SHA-256 of the normal and plane-data
    blocks."""
    digest = hashlib.sha256()
    for f, record in enumerate(probe['table']):
        fourth = record[3] if len(record) == 4 else None
        digest.update(struct.pack('<iiiiBi', f, record[0], record[1], record[2], 0 if fourth is None else 1, fourth or 0))
        digest.update(bytes.fromhex(probe['normals_sha256'][f]))
        digest.update(bytes.fromhex(probe['plane_data_sha256'][f]))
    return digest.hexdigest()


def compare_geometry(xdump, probe):
    diffs = []
    if 'decoded_planes' not in probe:
        raise OracleError('A7 requires explicitly requested independent decoded-UV evidence')
    stack_planes = [dict(p, no_triangle=not p['triangles']) for p in probe['decoded_planes']]
    view = dict(probe, planes=stack_planes, uv_stream=probe['decoded_uv_stream'])
    geometry, _ = hop_a6.compare_geometry(xdump, view, keyframe=probe['keyframe'], flat=True)
    diffs += geometry
    row = xdump.payload(common.PLANES_KIND)
    listed = row.get('planes')
    if isinstance(listed, list):
        for mine, theirs in zip(listed, probe['planes']):
            if (mine.get('pointCount'), mine.get('unknown1'), mine.get('textureKey'), mine.get('headerTail')) != \
                    (theirs['count'], theirs['unknown1'], theirs['key'], theirs['tail']):
                diffs.append('plane %d header differs' % theirs['index'])
        if len(listed) != len(probe['planes']):
            diffs.append('planes row lists %d planes, probe %d' % (len(listed), len(probe['planes'])))
    rule = xdump.payload(common.UV_RULE_KIND)
    ordinals = rule.get('poseDependentNgonOrdinals')
    if isinstance(ordinals, list) and ordinals != probe['union_differs_from_keyframe']:
        diffs.append('pose-dependent n-gons: dump %r, probe %r' % (ordinals, probe['union_differs_from_keyframe']))
    if rule.get('unfoldApplied') is not False:
        diffs.append('a .3DC must not take the packed-UV unfold (plan D3), the dump says %r' % rule.get('unfoldApplied'))
    for prim in xdump.primitives():
        if prim.normal_mode != 'Flat' or (prim.raw.get('normalProvenance') or {}).get('kind') != 'Flat':
            diffs.append('primitive %s: normal mode %r, provenance %r, expected Flat (plan D4)' % (
                prim.name, prim.normal_mode, prim.raw.get('normalProvenance')))
    diffs += hop_a6.compare_rows(xdump, view, points=probe['keyframe'], unreferenced_row=False)
    diffs += compare_uv_words(xdump, probe)
    return diffs


def compare_uv_words(xdump, probe):
    """Independent raw slots and selected reconstructed words; no inequality acceptance."""
    diffs, actual = [], {}
    rows = xdump.rows(common.STACK_UV_WORDS_KIND)
    expected = {row['plane']: row for row in probe['uv_recovery']['words']}
    if not rows:
        return ['missing UV-word provenance rows']
    for native in rows:
        target = native.get('target') or {}
        if target.get('kind') != 'Document' or target.get('index') is not None:
            diffs.append('UV-word provenance must target the document')
        payload = json.loads(native['payloadJson'])
        if payload.get('texturedPlanes') != len(expected):
            diffs.append('UV-word textured plane census differs')
        for row in payload.get('planes') or []:
            index = row.get('plane')
            if index in actual:
                diffs.append('duplicate UV-word plane %r' % index)
            actual[index] = row
    if set(actual) != set(expected):
        diffs.append('UV-word plane identity census differs')
    for index in sorted(set(actual) & set(expected)):
        mine, want = actual[index], expected[index]
        raw = probe['planes'][index]['corners'][:3]
        slots = [rg3dc_probe.signed32((u & 65535) | ((v & 65535) << 16)) for _, u, v in raw]
        comparisons = {'storedSlots': slots, 'corner0': [want['u0'], want['v0']],
                       'words': [want['u1'], want['u2'], want['v1'], want['v2']],
                       'stages': [want['uStage'], want['vStage']], 'validFrames': want['validFrames'],
                       'reproducedFrames': want['reproducedFrames']}
        for name, value in comparisons.items():
            if mine.get(name) != value:
                diffs.append('UV-word plane %d %s differs' % (index, name))
    return diffs


def integer_position(row):
    """A float32 position row (x, -y, -z) back to the stored integers (exact below 2^24)."""
    x, y, z = (float(v) for v in row)
    values = (x, -y, -z)
    if any(v != int(v) for v in values):
        raise OracleError('a position is not an integer: %r' % (row,))
    return tuple(int(v) for v in values)


def rebuild_poses(xdump, frame_count, wide, accumulate=False):
    """Every pose as {point: (x, y, z)} from the dump alone (``Cut1cRedguard3DcTests.Poses``, restated). ``accumulate``
    is the control's wrong reading (each narrow delta added to the previous frame). Raises when two vertices of one
    source point disagree."""
    poses = [dict() for _ in range(frame_count)]
    for prim in xdump.primitives():
        points = [int(v) for v in prim.point_indices['values']]
        targets = prim.morph_targets
        if len(targets) != frame_count - 1:
            raise OracleError('primitive %s carries %d morph targets for %d frames' % (prim.name, len(targets), frame_count))
        for i, point in enumerate(points):
            keyframe = integer_position(prim.positions[i])
            previous = keyframe
            _put(poses[0], point, keyframe)
            for t, target in enumerate(targets):
                if wide:
                    if target['absolutePositions'] is None:
                        raise OracleError('a wide target carries no absolute positions')
                    pose = integer_position(target['absolutePositions'][i])
                else:
                    delta = integer_position(target['positionDeltas'][i])
                    base = previous if accumulate else keyframe
                    pose = (base[0] + delta[0], base[1] + delta[1], base[2] + delta[2])
                previous = pose
                _put(poses[t + 1], point, pose)
    return poses


def _put(pose, point, value):
    if pose.setdefault(point, value) != value:
        raise OracleError('two vertices of point %d disagree: %r and %r' % (point, pose[point], value))


def pose_digest(pose):
    digest = hashlib.sha256()
    for point in sorted(pose):
        digest.update(struct.pack('<iiii', point, *pose[point]))
    return digest.hexdigest()


def compare_poses(xdump, probe):
    diffs = []
    frames = probe['frame_count']
    wide = probe['absolute_targets']
    poses = rebuild_poses(xdump, frames, wide)
    if sorted(poses[0]) != probe['referenced_points']:
        diffs.append('referenced points: dump %d, probe %d' % (len(poses[0]), len(probe['referenced_points'])))
    for f in range(frames):
        if pose_digest(poses[f]) != probe['pose_sha256'][f]:
            diffs.append('pose %d differs from the probe (digest %s, probe %s)' % (f, pose_digest(poses[f])[:16], probe['pose_sha256'][f][:16]))
    for prim in xdump.primitives():
        for t, target in enumerate(prim.morph_targets):
            name = 'pose %03d' % (t + 1)
            form_ok = (target['absolutePositions'] is not None and len(target['positionDeltas']) == 0) if wide else \
                (target['absolutePositions'] is None)
            if target['name'] != name or not form_ok or target['normalDeltas'] is not None:
                diffs.append('primitive %s target %d: name %r, form %s, normal deltas %s (expected %r, %s, none)' % (
                    prim.name, t, target['name'], 'absolute' if target['absolutePositions'] is not None else 'relative',
                    target['normalDeltas'] is not None, name, 'absolute' if wide else 'relative'))
                break
    return diffs


def compare_unreferenced(xdump, probe):
    diffs = []
    oracle = probe['unreferenced_poses']
    rows = xdump.rows(common.STACK_UNREFERENCED_KIND)
    if not oracle:
        return ['unreferenced-points row present, the probe names every point'] if rows else []
    if len(rows) != 1:
        return ['unreferenced-points row missing (%d points)' % len(oracle)]
    payload = json.loads(rows[0]['payloadJson'])
    listed = payload.get('points') or []
    wide = probe['width'] == 'wide'
    if len(listed) != len(oracle):
        diffs.append('unreferenced point count: dump %d, probe %d' % (len(listed), len(oracle)))
    for mine, theirs in zip(listed, oracle):
        poses = theirs['poses']
        stored_frames = [mine.get('keyframe')] + list(mine.get('later') or [])
        if mine.get('point') != theirs['point'] or len(stored_frames) != probe['frame_count'] \
                or any(not isinstance(value, list) or len(value) != 3 for value in stored_frames):
            diffs.append('unreferenced point %d identity/frame shape differs' % theirs['point'])
            continue
        key = probe['key_frame_applied']
        for f, stored in enumerate(stored_frames):
            pose = stored if wide or f == key else [rg3dc_probe.signed32(a + (b << probe['delta_shift']))
                                                   for a, b in zip(stored_frames[key], stored)]
            if pose != poses[f]:
                diffs.append('unreferenced point %d frame %d differs' % (theirs['point'], f))
                break
    raw = xdump.raw_content(rows[0])
    if payload.get('sha256') != probe['unreferenced_sha256']:
        diffs.append('unreferenced row digest differs from original input bytes')
    if raw is not None and common.sha256_hex(raw) != probe['unreferenced_sha256']:
        diffs.append('unreferenced raw content does not hash to the row digest')
    return diffs


def expected_key_time(key):
    return f32(np.float32(key) / np.float32(common.CLIP_RATE))


def compare_clip(xdump, probe):
    diffs = []
    frames = probe['frame_count']
    clips = xdump.document.get('animations') or []
    if frames < 2:
        return ['a single-frame stack carries %d clips' % len(clips)] if clips else []
    if len(clips) != 1:
        return ['%d clips, expected one' % len(clips)]
    clip = clips[0]
    tracks = clip.get('morphTargetTracks') or []
    if clip.get('name') != 'poses' or clip.get('morphTracks') or len(tracks) != frames - 1 or clip.get('durationSeconds') is not None:
        diffs.append('clip shape: name %r, %d target tracks, %d morph tracks, duration %r (expected poses, %d, 0, null)' % (
            clip.get('name'), len(tracks), len(clip.get('morphTracks') or []), clip.get('durationSeconds'), frames - 1))
    timing = clip.get('timing') or {}
    if timing.get('framesPerSecond') != common.CLIP_RATE:
        diffs.append('timing: %r, expected 15 frames per second' % timing)
    end = 0.0
    for t, track in enumerate(tracks):
        weight = track.get('weight') or {}
        frame = t + 1
        expected_times = [0.0, expected_key_time(frame), expected_key_time(frame + 1)]
        expected_values = [0.0, 1.0, 1.0 if frame == frames - 1 else 0.0]
        times = [f32(v) for v in weight.get('times') or []]
        values = [f32(v) for v in weight.get('values') or []]
        if track.get('targetIndex') != t or weight.get('interpolation') != 'Step' or times != expected_times or values != expected_values:
            diffs.append('target track %d: target %r, %r, times %r, values %r (expected %d, Step, %r, %r)' % (
                t, track.get('targetIndex'), weight.get('interpolation'), times, values, t, expected_times, expected_values))
            break
        end = max([end] + times)
    if tracks and end != expected_key_time(frames):
        diffs.append('the clip ends at %r, expected N/15 = %r (the derived final key)' % (end, expected_key_time(frames)))
    return diffs


def compare_identity(xdump, sample, probe):
    diffs = []
    header = xdump.payload(common.STACK_HEADER_KIND)
    if header.get('game') != 'Redguard':
        diffs.append('game: dump %r, a .3DC is Redguard' % header.get('game'))
    diffs += hop_a6.compare_units_basis(xdump, 'Redguard')
    if ACTOR_SCALE_DIAGNOSTIC not in xdump.diagnostic_codes():
        diffs.append('the %s diagnostic is absent' % ACTOR_SCALE_DIAGNOSTIC)
    diffs += hop_a6.compare_container(xdump, sample)
    return diffs


def differences(xdump, sample, probe):
    return {
        CHECK_NAMES[0]: compare_rows(xdump, probe),
        CHECK_NAMES[1]: compare_geometry(xdump, probe),
        CHECK_NAMES[2]: compare_poses(xdump, probe),
        CHECK_NAMES[3]: compare_unreferenced(xdump, probe),
        CHECK_NAMES[4]: compare_clip(xdump, probe),
        CHECK_NAMES[5]: compare_identity(xdump, sample, probe),
    }


def flip_delta_bit(payload, probe):
    """Flip bit 0 of the first non-key frame's int16 x delta of the first referenced
    point; return (copied payload, offset, point)."""
    point = probe['referenced_points'][0]
    frame = next(f for f in range(probe['frame_count']) if f != probe['key_frame_applied'])
    offset = probe['table'][frame][0] + 6 * point
    mutated = bytearray(payload)
    mutated[offset] ^= 0x01
    return bytes(mutated), offset, point


def delta_control(xdump, sample, payload, probe, pristine):
    control = {'name': CONTROL_DELTA_BIT, 'detected': None, 'detail': None, 'firstMismatch': None}
    if probe['width'] != 'narrow' or probe['frame_count'] < 2:
        control['detail'] = 'not applicable: a %s stack of %d frame(s) stores no int16 delta' % (probe['width'], probe['frame_count'])
        return control
    if pristine.get(CHECK_NAMES[2]):
        control['detected'] = False
        control['detail'] = 'the pristine pose comparison already fails, so the flip cannot be judged'
        return control
    if not probe['referenced_points']:
        control['detail'] = 'not applicable: no plane corner names a point'
        return control
    mutated, offset, point = flip_delta_bit(payload, probe)
    try:
        doctored = rg3dc_probe_json.extract(mutated)
    except xngine_probe.ProbeError as failure:
        control['detail'] = 'not applicable: the mutated payload does not parse (%s)' % failure
        return control
    found = compare_poses(xdump, doctored)
    frame = next(f for f in range(probe['frame_count']) if f != probe['key_frame_applied'])
    hits = [d for d in found if d.startswith('pose %d ' % frame)]
    control['detected'] = len(hits) == 1 and len(found) == 1
    control['detail'] = 'byte %d (frame %d, point %d, x) bit 0 flipped: %s' % (offset, frame, point, hits[0] if hits else 'NOT detected')
    control['firstMismatch'] = {'where': 'pose %d' % frame, 'kind': 'value', 'detail': hits[0]} if hits else None
    return control


def run(sample, oracle, work_dir=None):
    result = HopResult('A7', sample['id'])
    try:
        if not oracle.is_stack:
            result.check('.3DC frame stack fields').skip('a static .3D record: hop A6 compares it')
            return result
        if not sample.get('dump'):
            result.check('dump versus probe').skip('no dump artifact')
            return result
        xdump = common.XDump(sample['dump'])
        probe = oracle.stack_probe()
        if probe.get('error'):
            raise OracleError('the probe refuses the stack: %s' % probe['error'])
        found = differences(xdump, sample, probe)
        hop_a6.record_checks(result, found, CHECK_NAMES)
        result.controls.append(delta_control(xdump, sample, oracle.payload, probe, found))
        result.controls.append(decoded_uv_control(xdump, probe, found))
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result


def decoded_uv_control(xdump, probe, pristine):
    """A changed decoded word must fail exact stream equality even though it is still unlike stale slots."""
    control = {'name': CONTROL_UV_WORD, 'detected': None, 'detail': None, 'firstMismatch': None}
    if pristine.get(CHECK_NAMES[1]):
        control.update(detected=False, detail='pristine decoded geometry already fails')
        return control
    corners = common.stored_corners(common.reader_planes(xdump), common.repeated_point_layout(xdump))
    omitted = xdump.payload(common.OMITTED_KIND, required=False)
    for plane in (omitted or {}).get('planes') or []:
        for q, (point, u, v) in enumerate(zip(plane['points'], plane['u'], plane['v'])):
            corners[(plane['ordinal'], q)] = (point, u, v)
    eligible = [(row['plane'], 1) for row in probe['uv_recovery']['words']
                if (row['plane'], 1) in corners]
    if not eligible:
        control['detail'] = 'not applicable: no reconstructed textured corner is represented'
        return control
    at = min(eligible)
    point, u, v = corners[at]
    corners[at] = (point, u + 1 if u < 32767 else u - 1, v)
    rows, digest = common.uv_stream_digest(corners)
    expected = probe['decoded_uv_stream']
    control['detected'] = (rows, digest) != (expected['rows'], expected['sha256'])
    control['detail'] = 'decoded plane %d corner %d changed; raw source slots untouched' % at
    if control['detected']:
        control['firstMismatch'] = {'where': 'decoded UV stream', 'kind': 'value', 'detail': control['detail']}
    return control

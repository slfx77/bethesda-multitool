# SPDX-License-Identifier: 0BSD
"""Hop A7: the Redguard ``.3DC`` reader's exact dump against the independent probe ``rg3dc_probe``.

The probe accepts a frame stack only by EXACT TILING (one width tiles the declared blocks with at most the one declared
unaccounted region), rebuilds every pose as integers (the keyframe; wide int32 poses; narrow int16 deltas added to the
KEYFRAME, never accumulated) and fans every n-gon over the corners ANY pose keeps (plan section 4). Compared, exactly as
the test project's ``Cut1cRedguard3DcTests.Compare`` compares the in-process document:

1. payload, header, preamble and frames rows: the digest, every header field, the width and record dwords, the six
   preamble dwords, every frame record (the fourth dword included) and every normal and plane-data block digest, the
   unaccounted region;
2. planes, triangles and stored UVs: the planes row, the keyframe geometry per drawn plane (positions ``(x, -y, -z)``,
   the half turn about X the static reader applies, zero Flat normals, points, faces in stored corner order, stored UVs,
   the pose-union triangles written as is), the n-gons whose union differs from the keyframe's own list, and the
   stored-UV stream digest;
3. poses: every frame rebuilt as integers from the dump alone through PointIndices (the vertex positions undone, wide
   absolute targets and narrow deltas alike through ``(x, -y, -z)``, the deltas added to the keyframe) against the
   probe's per-frame digests over the referenced points; vertices sharing a source point must agree in every pose;
4. unreferenced points: the points no plane corner names, keyframe and every later value, against the row;
5. the clip: one Step curve per pose target, keys 0, t/15, (t+1)/15 with the last target held to N/15, no authored
   duration, 15 frames per second (Assumed);
6. identity: Redguard, the actor unit row (1/20480), the actor-scale diagnostic, the basis, the container row, no unfold.

Control: one bit of a narrow delta flipped in a copy of the PAYLOAD (frame 1, the first point a plane corner names, x;
a point no corner names would move no pose digest), probed again and compared with the UNCHANGED dump: the pose
comparison must report frame 1 where the pristine comparison passed. Not applicable on a wide stack (int32 poses carry
no delta). Shares no code with BMT.
"""

import hashlib
import json
import struct
import traceback

import numpy as np

import gate1c_common as common
import hop_a6
import rg3dc_probe_json
import xngine_probe
from gate1a_common import HopResult, OracleError, f32

CONTROL_DELTA_BIT = 'one narrow delta bit flipped in a copy of the payload (frame 1, first referenced point, x)'
CONTROL_ORDER = (CONTROL_DELTA_BIT,)
CHECK_NAMES = (
    'payload, header, preamble and frames rows against the probe',
    'planes, keyframe geometry, pose-union triangles and the stored-UV stream against the probe',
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
            preamble.get('unaccountedLength') != probe['preamble'][2]:
        diffs.append('preamble: dump %r, probe %r' % (preamble.get('dwords'), probe['preamble']))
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
    rows = xdump.rows(common.STACK_UNACCOUNTED_KIND)
    if gap is None:
        if rows:
            diffs.append('an unaccounted row is present, the probe tiles without a gap')
    else:
        payload = json.loads(rows[0]['payloadJson']) if len(rows) == 1 else {}
        if payload.get('start') != gap[0] or payload.get('length') != gap[1]:
            diffs.append('unaccounted region: dump %r, probe %r' % ({k: payload.get(k) for k in ('start', 'length')}, gap))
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
    stack_planes = [dict(p, no_triangle=not p['triangles']) for p in probe['planes']]
    view = dict(probe, planes=stack_planes)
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
    wide = probe['width'] == 'wide'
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
        if mine.get('point') != theirs['point'] or mine.get('keyframe') != poses[0]:
            diffs.append('unreferenced point %d keyframe differs' % theirs['point'])
            continue
        for f, stored in enumerate(mine.get('later') or [], 1):
            pose = stored if wide else [a + b for a, b in zip(stored, mine['keyframe'])]
            if pose != poses[f]:
                diffs.append('unreferenced point %d frame %d differs' % (theirs['point'], f))
                break
    raw = xdump.raw_content(rows[0])
    if raw is not None and common.sha256_hex(raw) != payload.get('sha256'):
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
    """A copy of the payload with bit 0 of frame 1's int16 x delta of the first REFERENCED point flipped (a narrow
    frame stores three int16 per point); returns (bytes, offset, point)."""
    point = probe['referenced_points'][0]
    offset = probe['table'][1][0] + 6 * point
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
    hits = [d for d in found if d.startswith('pose 1 ')]
    control['detected'] = bool(hits)
    control['detail'] = 'byte %d (frame 1, point %d, x) bit 0 flipped: %s' % (offset, point, hits[0] if hits else 'NOT detected')
    control['firstMismatch'] = {'where': 'pose 1', 'kind': 'value', 'detail': hits[0]} if hits else None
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
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result

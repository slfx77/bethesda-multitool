# SPDX-License-Identifier: 0BSD
"""Hop A3x: the reader's drawn planes against the LEGACY ``classic mesh`` decomposition of the same bytes, per plane,
triangle for triangle (cut-1c plan section 9, ``XnGineLegacyComparison`` restated over the exact dump).

The legacy side is ``legacy_uv`` (the decomposer's rule restated in float32): each legacy polygon triangle ``(0, i, i+1)``,
as the decomposer fans it, must match the reader's i-th triangle of the same plane corner for corner, both taken into
the READER's frame, the proper half turn about X ``Q = diag(1, -1, -1)`` (FALL.EXE, GAME.EXE and RG.EXE display the
native frame right-handed, 2026-10-06), with no triangle reversed on either side (the legacy exporter's own output frame
and corner swap are not compared here): the position at native scale ``(x, -y, -z)`` (the legacy /256 undone exactly),
the normal (the legacy's normalized normal with Y and Z negated against
the reader's normal normalized; skipped on a ``.3DC``, whose reader normals are Flat zeros by plan decision D4), and the
UV, the legacy texel UV ``U / 16`` times ``1 / size`` with ``size`` the texel size the primitive's key resolves to
INDEPENDENTLY (a .3DC uses the independent R4/R5 words, without legacy packed unfolding; the A4x texture oracle: an image's own size, the legacy swatch for a solid, 64 for anything else and for
an unresolved ``.3DC`` key), which must also equal the size the uv-rule row declares.

Exclusions, each counted and checked against the plan's documented list rather than silently skipped: a plane the
legacy keeps and the reader omits must be a zero-normal three-corner plane (D5); a plane whose UVs only the legacy parse
unfolded (a Redguard record reaches the reference's unfold through its object id of 0 or its segment index) keeps its
positions, normals and triangles compared but not its UVs, and only on Redguard; on a ``.3DC`` an n-gon whose
pose-independent kept corners differ from the keyframe's own list (the probe's ``union_differs_from_keyframe``) is
excluded whole. The plan's D2 pins ride along: the planes only the legacy route unfolds, per row.

Controls: one vertex moved in a copy of the reader's planes, and the fan apex moved to c0 (the withdrawn draft) in a copy;
each must make the comparison fail (the second is not applicable on a row with no n-gon keeping c0).
"""

import traceback

import numpy as np

import gate1c_common as common
import legacy_uv
from gate1a_common import HopResult, Mismatch, OracleError

CONTROL_MOVED = 'one vertex moved in a copy of the reader planes'
CONTROL_APEX = 'the fan apex moved to c0 in a copy of the reader planes'
CONTROL_ORDER = (CONTROL_MOVED, CONTROL_APEX)
CHECK_TRIANGLES = 'triangles, positions, normals and UVs against the legacy decomposition'
CHECK_EXCLUSIONS = 'exclusions are only the documented ones (zero-normal triangles, the Redguard unfold accident, .3DC pose-dependent n-gons)'
CHECK_SIZES = 'texel sizes the portable UVs divide by'
# The plan's D2 pins, measured per row (Cut1cXnGineCover.Pins, slice-5 review): the planes only the legacy route unfolds.
LEGACY_ONLY_UNFOLDED = {'NECRISLE.ROB NCGATE01': [9, 26, 61]}


def f32(value):
    return np.float32(value)


def normalize(vector):
    v = [f32(c) for c in vector]
    length_squared = f32(f32(f32(v[0] * v[0]) + f32(v[1] * v[1])) + f32(v[2] * v[2]))
    if not length_squared > 0:
        return v
    with np.errstate(all='ignore'):
        return legacy_uv._normalize(v)


def legacy_texel(value, size):
    """The legacy UV component at the comparison's scale: ``(U / 16f) * (1f / size)`` in float32."""
    return f32(f32(f32(value) / f32(16)) * f32(f32(1) / f32(size)))


def sizes_by_primitive(oracle, xdump):
    """(expected sizes per primitive index from the texture oracle, the uv-rule row's declared sizes, differences)."""
    rows = oracle.texture_rows()['resolutions']
    game = oracle.sample.get('game')
    expected = {i: common.expected_texture_size(r, game, oracle.is_stack) for i, r in enumerate(rows)}
    rule = xdump.payload(common.UV_RULE_KIND)
    declared = {int(s['primitive']): (int(s['width']), int(s['height'])) for s in rule.get('textureSizes') or []}
    diffs = []
    if declared != expected:
        diffs.append('declared texel sizes %r, independently resolved %r' % (declared, expected))
    return expected, declared, diffs


def compare(planes, view, sizes, reader_unfold, legacy_unfold, stack):
    """The A3x comparison. ``planes`` is the reader's view (``gate1c_common.reader_planes``, or a control's copy), ``view``
    the probe's points and planes ({'points', 'normals', 'planes', 'excluded'}). Returns a dict: mismatches, compared
    planes and triangles, legacy-kept-reader-omitted planes, UV-excluded planes, pose-excluded planes."""
    out = {'mismatches': [], 'planes': 0, 'triangles': 0, 'omitted': [], 'uvExcluded': [], 'poseExcluded': []}
    points = view['points']
    for plane in view['planes']:
        k = plane['index']
        corners = plane['corners']
        positions = [points[c[0]] for c in corners]
        legacy = legacy_uv.legacy_plane(positions, [(c[1], c[2]) for c in corners], legacy_unfold)
        drawn = planes.get(k)
        if legacy is None:
            if drawn is not None:
                out['mismatches'].append('plane %d: the legacy drops it but the reader draws it' % k)
            continue
        if drawn is None:
            out['omitted'].append(k)
            continue
        if k in view.get('excluded', ()):
            out['poseExcluded'].append(k)
            continue
        compare_uv = reader_unfold or legacy['unfolded'] == 0
        if not compare_uv:
            out['uvExcluded'].append(k)
        out['planes'] += 1
        width, height = sizes.get(drawn['primitive'], (common.FALLBACK_TEXTURE_SIZE, common.FALLBACK_TEXTURE_SIZE))
        if len(legacy['triangles']) != len(drawn['triangles']):
            out['mismatches'].append('plane %d: legacy %d triangles, reader %d' % (k, len(legacy['triangles']), len(drawn['triangles'])))
            continue
        normal = None
        if not stack:
            source = view['normals'][k]
            legacy_normal = normalize([f32(source[0]) / f32(256), f32(source[1]) / f32(256), f32(source[2]) / f32(256)])
            normal = [legacy_normal[0], -legacy_normal[1], -legacy_normal[2]]
        for t, (legacy_triangle, reader_triangle) in enumerate(zip(legacy['triangles'], drawn['triangles'])):
            out['triangles'] += 1
            for c in range(3):
                lp = legacy_triangle[c]
                source_corner = legacy['polygon'][lp]
                rv = reader_triangle[c]
                if rv < 0 or rv >= drawn['count']:
                    out['mismatches'].append('plane %d triangle %d corner %d: reader vertex %d outside the plane' % (k, t, c, rv))
                    continue
                point = points[corners[source_corner][0]]
                expected = (f32(point[0]), -f32(point[1]), -f32(point[2]))
                actual = tuple(f32(v) for v in drawn['positions'][rv])
                if expected != actual:
                    out['mismatches'].append('plane %d triangle %d corner %d: position legacy %r reader %r' % (
                        k, t, c, tuple(map(float, expected)), tuple(map(float, actual))))
                if normal is not None:
                    reader_normal = normalize(drawn['normals'][rv])
                    if tuple(normal) != tuple(reader_normal):
                        out['mismatches'].append('plane %d triangle %d corner %d: normal legacy %r reader %r' % (
                            k, t, c, tuple(map(float, normal)), tuple(map(float, reader_normal))))
                if compare_uv:
                    u, v = legacy['uv'][lp]
                    expected_uv = (legacy_texel(u, width), legacy_texel(v, height))
                    actual_uv = tuple(f32(x) for x in drawn['uv0'][rv])
                    if expected_uv != actual_uv:
                        out['mismatches'].append('plane %d triangle %d corner %d: uv legacy %r reader %r' % (
                            k, t, c, tuple(map(float, expected_uv)), tuple(map(float, actual_uv))))
    known = {p['index'] for p in view['planes']}
    for k in planes:
        if k not in known:
            out['mismatches'].append('plane %d: not a plane of the record' % k)
    return out


def move_vertex(planes, excluded=frozenset()):
    """A copy of the reader planes with the first triangle's first vertex of the lowest COMPARED plane (drawn, not
    pose-excluded) moved by +1 in x; (copy, plane, vertex), or (None, None, None) when no plane is compared."""
    copy = {k: dict(v) for k, v in planes.items()}
    candidates = [k for k, v in copy.items() if v['triangles'] and k not in excluded]
    if not candidates:
        return None, None, None
    first = min(candidates)
    plane = copy[first]
    positions = np.array(plane['positions'], dtype=np.float32, copy=True)
    vertex = plane['triangles'][0][0]
    positions[vertex, 0] += np.float32(1)
    plane['positions'] = positions
    return copy, first, vertex


def fan_from_c0(planes):
    """A copy whose n-gons are fanned from their lowest SOURCE corner over the vertices the triangles reference
    (``FanFromCornerZero``, restated): (kept[0], kept[i], kept[i+1]) in the reader's stored orientation (plane-local
    vertex j carries stored corner j, so sorting the vertices sorts the corners)."""
    copy = {}
    for k, plane in planes.items():
        n = plane['count']
        if n <= 3:
            copy[k] = plane
            continue
        used = sorted({v for t in plane['triangles'] for v in t})
        fan = [(used[0], used[i], used[i + 1]) for i in range(1, len(used) - 1)]
        copy[k] = dict(plane, triangles=fan)
    return copy


def ngon_keeps_c0(view, planes):
    """True when some n-gon the comparison reaches (drawn by the reader, not pose-excluded) keeps its corner c0, so a
    fan from c0 changes a compared triangle."""
    excluded = view.get('excluded', ())
    for plane in view['planes']:
        drawn = planes.get(plane['index'])
        if len(plane['corners']) > 3 and drawn is not None and drawn['triangles'] and plane['index'] not in excluded:
            positions = [view['points'][c[0]] for c in plane['corners']]
            from xngine_probe import kept_corners
            if 0 in kept_corners(positions):
                return True
    return False


def run(sample, oracle, work_dir=None):
    result = HopResult('A3x', sample['id'])
    try:
        if not sample.get('dump'):
            result.check(CHECK_TRIANGLES).skip('no dump artifact')
            return result
        xdump = common.XDump(sample['dump'])
        stack = oracle.is_stack
        if stack:
            probe = oracle.stack_probe()
            view = {'points': probe['keyframe'], 'normals': None, 'planes': probe['decoded_planes'],
                    'excluded': set(probe['union_differs_from_keyframe'])}
        else:
            probe = oracle.static_probe()
            view = {'points': probe['points'], 'normals': probe['normals'], 'planes': probe['planes'], 'excluded': set()}
        planes = common.reader_planes(xdump)
        expected_sizes, declared_sizes, size_diffs = sizes_by_primitive(oracle, xdump)
        rule = xdump.payload(common.UV_RULE_KIND)
        reader_unfold = bool(rule.get('unfoldApplied'))
        legacy_unfold = not stack and legacy_uv.legacy_unfolds(
            int(sample.get('planeHeader') or 8) == 8, int(sample.get('legacyObjectId') or 0))
        found = compare(planes, view, expected_sizes, reader_unfold, legacy_unfold, stack)
        check = result.check(CHECK_TRIANGLES)
        check.data.update({k: found[k] for k in ('planes', 'triangles', 'omitted', 'uvExcluded', 'poseExcluded')})
        check.data['mismatches'] = found['mismatches'][:40]
        check.data['mismatchCount'] = len(found['mismatches'])
        if found['mismatches']:
            check.fail(Mismatch('legacy', 'value', found['mismatches'][0]))
        elif found['triangles'] == 0:
            check.fail(Mismatch('legacy', 'vacuous', 'no triangle was compared'))
        else:
            check.ok('%d planes, %d triangles compared; %d omitted, %d UV-excluded, %d pose-excluded' % (
                found['planes'], found['triangles'], len(found['omitted']), len(found['uvExcluded']), len(found['poseExcluded'])))
        exclusions = result.check(CHECK_EXCLUSIONS)
        problems = []
        by_index = {p['index']: p for p in view['planes']}
        for k in found['omitted']:
            plane = by_index[k]
            if stack or len(plane['corners']) != 3 or tuple(view['normals'][k]) != (0, 0, 0):
                problems.append('plane %d is omitted by the reader but is not a zero-normal three-corner plane' % k)
        if found['uvExcluded'] and (reader_unfold or sample.get('game') != 'Redguard'):
            problems.append('%d UV exclusion(s) outside the Redguard legacy-unfold accident: %r' % (len(found['uvExcluded']), found['uvExcluded'][:8]))
        pinned = LEGACY_ONLY_UNFOLDED.get(sample.get('name') or sample.get('id'))
        if pinned is not None and not stack and found['uvExcluded'] != pinned:
            problems.append('legacy-only unfolded planes %r, the D2 pin says %r' % (found['uvExcluded'], pinned))
        if stack and sorted(found['poseExcluded']) != sorted(view['excluded'] & set(planes)):
            problems.append('pose exclusions %r differ from the drawn union-differs n-gons' % found['poseExcluded'])
        exclusions.data['problems'] = problems
        if problems:
            exclusions.fail(Mismatch('exclusions', 'value', problems[0]))
        else:
            exclusions.ok('%d omitted, %d UV-excluded, %d pose-excluded' % (len(found['omitted']), len(found['uvExcluded']),
                                                                             len(found['poseExcluded'])))
        sizes = result.check(CHECK_SIZES)
        sizes.data['declared'] = {str(k): v for k, v in declared_sizes.items()}
        sizes.data['expected'] = {str(k): v for k, v in expected_sizes.items()}
        if size_diffs:
            sizes.fail(Mismatch('uv-rule/textureSizes', 'value', size_diffs[0]))
        else:
            sizes.ok('%d primitive(s)' % len(expected_sizes))
        pristine_ok = not found['mismatches']
        moved, plane_index, vertex = move_vertex(planes, view['excluded'])
        control = {'name': CONTROL_MOVED, 'detected': None, 'detail': None, 'firstMismatch': None}
        if moved is None:
            control['detail'] = 'not applicable: no drawn triangle outside the pose exclusions'
        elif not pristine_ok:
            control['detected'] = False
            control['detail'] = 'the pristine comparison already fails, so the move cannot be judged'
        else:
            probe_found = compare(moved, view, expected_sizes, reader_unfold, legacy_unfold, stack)
            hits = [m for m in probe_found['mismatches'] if m.startswith('plane %d ' % plane_index) and 'position' in m]
            control['detected'] = bool(hits)
            control['detail'] = 'plane %d vertex %d moved by +1 in x: %s' % (plane_index, vertex, hits[0] if hits else 'NOT detected')
            control['firstMismatch'] = {'where': 'plane %d' % plane_index, 'kind': 'value', 'detail': hits[0]} if hits else None
        result.controls.append(control)
        control = {'name': CONTROL_APEX, 'detected': None, 'detail': None, 'firstMismatch': None}
        if not ngon_keeps_c0(view, planes):
            control['detail'] = 'not applicable: no n-gon keeps c0, so a fan from c0 changes nothing'
        elif not pristine_ok:
            control['detected'] = False
            control['detail'] = 'the pristine comparison already fails, so the apex move cannot be judged'
        else:
            probe_found = compare(fan_from_c0(planes), view, expected_sizes, reader_unfold, legacy_unfold, stack)
            control['detected'] = bool(probe_found['mismatches'])
            control['detail'] = 'every n-gon refanned from its lowest source corner: %s' % (
                ('%d difference(s), first: %s' % (len(probe_found['mismatches']), probe_found['mismatches'][0]))
                if probe_found['mismatches'] else 'NOT detected')
            control['firstMismatch'] = {'where': 'triangles', 'kind': 'value', 'detail': probe_found['mismatches'][0]} \
                if probe_found['mismatches'] else None
        result.controls.append(control)
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result

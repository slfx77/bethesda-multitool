# SPDX-License-Identifier: 0BSD
"""The records of Blender package versions 8 to 17 against the exact dump (hop C and hop C-anim), and their controls.

Hop C (``check_static_records``) compares, on every package of version 8 or later:
  * palette native states (version 8): every nativeStates row whose target kind is Palette, in source order, against the
    dump's Palette rows (target, kind, version, payload, source location, raw-content flags) and the dump's palette count;
  * cameras (version 10): the cameras[] table against the dump's (name, the one lens, its doubles, lens and camera
    extras), every node's camera attachment against the dump's cameraIndex, and each native carrier against the one the
    documented recipe gives the dump lens at the package scale (24 mm vertical sensor, lens 12 / tan(yfov / 2), the
    orthographic full vertical extent, clip planes clamped to [1e-6, 1e30] output meters);
  * source transmission (version 11): every material source's transmissionFactor and the positions of its Transmission
    layers against the dump's material source;
  * the native hierarchy layout (version 13): the directMatrix selection against what the dump forces (every
    matrix-only, non-Standard or Granny 2 node selected; no node a dump clip drives by components, Euler or basis
    selected; every node a dump matrix track drives selected), trs presence and worldComposition against the dump, the
    granny2Transform presence (and its bits when the dump spelling allows); the hierarchy rows are shape-checked;
  * static armature bounds (version 14): the skin count and every jointNodeIndices palette against the dump's skins; the
    bound values (a Blender readback) are shape-checked;
  * normal influences (version 15): which primitives carry them against the dump (a Vertex-normal primitive with skin
    influences instanced by a skinned node), and the joints, weights and optional raw byte streams bit for bit against
    the dump's skinInfluences;
  * the measured root (16) and rest channels (17): no dump counterpart, shape-checked (package_versions).
On a version below a record's own, the dump must not declare what only that record could carry (a camera at version 9,
source transmission at 10, a Granny 2 node below 13, a normal-influence primitive at 14): the writer chooses the
highest rung, so such a package carries the wrong version.

Hop C-anim (``check_animation_records``) compares rest visibility (version 9: the set of nodes written hidden against the
dump's) and animation sources (version 12: one record per dump clip, its name, extras, output correspondence and every
metadata member derivable from the dump clip, channel entries in the documented domain order).

Every check records in its ``data`` what it compared with the dump, what it only shape-checked and which records the
package's version cannot carry, so a receipt says exactly what was and was not compared.

Read, never imported or executed: Shared 78c4ef42 Media.Blender ``Package/BlenderPackageManifestBuilder.cs`` (MapNodes,
MapCameras, MapTarget), ``BlendCameraProjection.cs``, ``BlendTransmission.cs``, ``BlendNativeHierarchyLayout.cs``,
``Package/BlenderPackageNormalInfluencesMapper.cs``, ``Package/BlenderPackageAnimationSourceMapper.cs``,
``BlendAnimationMetadata.cs`` and ``BlendAnimationCurves.cs`` (the metadata members and the channel order), Core's
dump schema (docs/model-dump-json.md), and the importer's admission (``import_model.py``). The rules are restated in
this harness's own terms.
"""

import base64
import copy
import json
import math
import os
import re

import numpy as np

import package_versions as pv
from gate1a_common import HopResult, Mismatch, OracleError, json_loads, sha256_file
from package_reader import Package, mutate_package

CHECK_VERSION = 'package version'
CHECK_STATIC = ('manifest records of versions 8 to 17 versus the dump: palette states, cameras, source transmission, '
                'native layout, skin bounds, normal influences (measured root and rest channels shape-checked)')
CHECK_ANIMATION = 'package records of versions 9 and 12 versus the dump: rest visibility and animation sources'

COMPARED = 'compared with the dump'
SHAPE_ONLY = 'checked, not compared (no dump counterpart)'
NOT_CARRIED = 'not carried at this version'

# Native-state payload allowances measured on the 2026-10-02 pin corpus: the package writer runs in metadata mode
# (``"raw": "not retained (metadata detail)"``, hasRawContent false, rawByteLength 0) while ``mesh dump --native``
# retains the raw block (``"raw": "retained"``); and each process mints its own opaque identities (the document SourceId,
# ``bmt-textures-<32 hex>``), so two runs over one source differ there and nowhere else.
RAW_RETAINED = 'retained'
RAW_METADATA = 'not retained (metadata detail)'
PROCESS_TOKEN = re.compile(r'^(.+-)([0-9a-f]{32})$')
SOURCE_ID = re.compile(r'SourceId = ([0-9a-f]{32})')

# The documented native camera recipe (docs/authored-scene-cameras.md; the importer's 24 mm vertical sensor): lens =
# 12 / tan(yfov / 2) in [1, 5000] mm with yfov below pi; the orthographic full vertical extent 2 * yMagnitude * scale;
# distances clamped to [1e-6, 1e30] output meters; the Float32 clip interval must not collapse.
SENSOR_HALF_HEIGHT_MM = 12.0
LENS_RANGE = (1.0, 5000.0)
DISTANCE_RANGE = (1e-6, 1e30)
# Python's math.tan and .NET's Math.Tan may differ in the last place; four ulps of the lens still separates any real
# difference.
LENS_ULPS = 4

NORMAL_INFLUENCE_MEMBERS = frozenset(('influencesPerVertex', 'joints', 'weights', 'granny2FourWeightBytes'))
NORMAL_MAXIMUM_JOINTS = 1024
SOURCE_MEMBERS = frozenset(('sourceIndex', 'name', 'outputAnimationIndex', 'metadata', 'extras'))
NATIVE_FRAMES_PER_SECOND = 32


# ---------------------------------------------------------------------------------------------- JSON comparison
def source_id(identity):
    """The 32-hex SourceId inside an artifact's document sourceIdentity text, or None."""
    if not isinstance(identity, str):
        return None
    match = SOURCE_ID.search(identity)
    return match.group(1) if match else None


def same_identity(package_text, dump_text, ids):
    """Two strings name the same source across the package and dump processes: equal; or each the document SourceId of
    its own artifact; or the same prefix ending in '-' followed by 32 hex digits on both sides (a per-process token)."""
    if package_text == dump_text:
        return True
    if ids is not None and ids[0] is not None and package_text == ids[0] and dump_text == ids[1]:
        return True
    left, right = PROCESS_TOKEN.match(package_text), PROCESS_TOKEN.match(dump_text)
    return bool(left and right and left.group(1) == right.group(1))


def json_difference(left, right, path='', raw_marker=False, ids=None):
    """The first difference (path, why) between two parsed JSON values, or None. Members compare in order (a verbatim
    copy keeps its member order), a bool is not a number, an integer is not a float, -0.0 is not 0.0. ``raw_marker``
    accepts the metadata-mode raw marker against the retained one; ``ids`` enables the source-identity relation."""
    where = path or '$'
    if isinstance(left, dict) and isinstance(right, dict):
        if list(left) != list(right):
            return where, 'members %s against %s' % (list(left)[:10], list(right)[:10])
        for key in left:
            if raw_marker and key == 'raw' and left[key] == RAW_METADATA and right[key] == RAW_RETAINED:
                continue
            found = json_difference(left[key], right[key], '%s/%s' % (path, key), raw_marker, ids)
            if found:
                return found
        return None
    if isinstance(left, list) and isinstance(right, list):
        if len(left) != len(right):
            return where, 'length %d against %d' % (len(left), len(right))
        for index, (a, b) in enumerate(zip(left, right)):
            found = json_difference(a, b, '%s/%d' % (path, index), raw_marker, ids)
            if found:
                return found
        return None
    if isinstance(left, str) and isinstance(right, str):
        if left == right or (ids is not None and same_identity(left, right, ids)):
            return None
        return where, 'text %r against %r' % (left[:80], right[:80])
    if type(left) is not type(right):
        return where, 'type %s against %s' % (type(left).__name__, type(right).__name__)
    if isinstance(left, float) and left == 0 and right == 0 and math.copysign(1, left) != math.copysign(1, right):
        return where, 'signed zero %r against %r' % (left, right)
    if left != right:
        return where, '%r against %r' % (left, right)
    return None


def extras_difference(package_value, has_member, dump_text):
    """A package extras member (a verbatim JSON object, omitted when null) against the dump's extrasJson string."""
    if dump_text is None:
        return None if not has_member else ('$', 'the package writes extras %r; the dump has none' % (package_value,))
    if not has_member:
        return '$', 'the dump has extras %s; the package writes none' % dump_text[:80]
    try:
        parsed = json_loads(dump_text)
    except ValueError as failure:
        return '$', 'the dump extrasJson does not parse (%s)' % failure
    return json_difference(package_value, parsed)


def f32_bits(value):
    return pv.int32_bits(value)


def same_f32(left, right):
    """Two numbers are the same Float32 value, bit for bit (so -0.0 is not 0.0)."""
    return pv.is_number(left) and pv.is_number(right) and f32_bits(left) == f32_bits(right)


def same_f32_list(left, right):
    return (isinstance(left, list) and isinstance(right, list) and len(left) == len(right)
            and all(same_f32(a, b) for a, b in zip(left, right)))


def same_double(left, right):
    """Two numbers are the same double, the sign of zero included (both writers print a double that round-trips)."""
    return (pv.is_number(left) and pv.is_number(right) and float(left) == float(right)
            and math.copysign(1, float(left)) == math.copysign(1, float(right)))


# ------------------------------------------------------------------------------------------- the version check
def check_package_version(result, package):
    """Hop C's 'package version' check. Versions 2 to 7 keep their detail text; they fail only on a record of versions 8
    to 17, which their writers could not emit. Versions 8 to 17 fail on every problem ``package_versions.
    version_problems`` names (a missing required record, a record above the version, the evaluation layout, a spelling
    the writer never produces, a nonfinite number)."""
    check = result.check(CHECK_VERSION)
    clips = ('; %d animation clips not compared by the static hops (gate 1b)' % package.animation_count
             if package.animation_count else '')
    problems = pv.version_problems(package.manifest, package.version)
    for problem in problems:
        check.fail(problem)
    if package.version < pv.FIRST_RECORD_VERSION:
        if not problems:
            check.ok('packageVersion %d, %d entries, all stored%s' % (package.version, len(package.entry_names), clips))
        return check
    counts = pv.summary(package.manifest)
    carried = dict((family, count) for family, count in counts.items() if count)
    check.data['packageVersion'] = package.version
    check.data['constructionVersion'] = package.construction_version
    check.data['effectiveEvaluationVersion'] = package.evaluation_version
    check.data['evaluationVersion'] = package.manifest.get('evaluationVersion')
    check.data['recordPlaces'] = carried
    if not problems:
        check.ok('packageVersion %s, constructionVersion %d, evaluationVersion %r, %d entries, all stored; version 8-17 record places: %s; the '
                 'records the version requires are present and none above it%s'
                 % (pv.version_label(package.version), package.construction_version, package.evaluation_version, len(package.entry_names),
                    ', '.join('%s %d' % kv for kv in carried.items()) or 'none', clips))
    return check


# --------------------------------------------------------------------------------------------------- the context
class RecordContext:
    def __init__(self, package, dump, check):
        self.package = package
        self.manifest = package.manifest
        self.version = package.construction_version
        self.dump = dump
        self.document = dump.document
        self.check = check
        self.ledger = []
        # Package and dump entities the families examined (rows, cameras, nodes, materials, skins, primitives, clips): a
        # records check that examined none has nothing to compare and reads not applicable, never a pass on an empty set.
        self.examined = 0

    def fail(self, where, kind, detail):
        self.check.fail(Mismatch(where, kind, detail))

    def note(self, family, state, detail, examined=0):
        self.examined += examined
        self.ledger.append({'family': family, 'recordVersion': pv.FAMILY_VERSION[family], 'state': state, 'detail': detail,
                            'examined': examined})

    def dump_list(self, key):
        value = self.document.get(key)
        return value if isinstance(value, list) else []


def finish(ctx, heading):
    check = ctx.check
    check.data['records'] = ctx.ledger
    check.data['compared'] = ['%s: %s' % (e['family'], e['detail']) for e in ctx.ledger if e['state'] == COMPARED]
    check.data['checkedNotCompared'] = ['%s: %s' % (e['family'], e['detail']) for e in ctx.ledger if e['state'] == SHAPE_ONLY]
    check.data['notCarried'] = ['%s: %s' % (e['family'], e['detail']) for e in ctx.ledger if e['state'] == NOT_CARRIED]
    check.data['examined'] = ctx.examined
    if check.passed is None and ctx.examined == 0:
        check.skip('%s: the package carries no version-8-to-17 record and the dump nothing to hold against one (no node, '
                   'material, camera, skin, primitive, clip or native state); nothing was compared' % heading)
    elif check.passed is None:
        parts = []
        for state, label in ((COMPARED, 'compared'), (SHAPE_ONLY, 'checked, not compared'), (NOT_CARRIED, 'not carried at version %d' % ctx.version)):
            names = [e['family'] for e in ctx.ledger if e['state'] == state]
            if names:
                parts.append('%s: %s' % (label, ', '.join(dict.fromkeys(names))))
        check.ok('%s; %s' % (heading, '; '.join(parts)))
    return check


# ------------------------------------------------------------------------------------------- hop C: the families
def check_static_records(result, package, dump):
    """Hop C's records check over a package of version 8 or later (see the module text)."""
    check = result.check(CHECK_STATIC)
    ctx = RecordContext(package, dump, check)
    for step in (compare_palette, compare_cameras, compare_transmission, compare_layout, compare_bounds, compare_normals,
                 check_root, check_channels):
        step(ctx)
    return finish(ctx, 'version %s records' % pv.version_label(ctx.version))


def palette_rows(rows):
    return [(index, row) for index, row in pv.objects(rows) if pv.member(row.get('target'), 'kind') == 'Palette']


def palette_row_difference(package_row, dump_row, palettes, ids):
    """(kind, detail) of the first difference between a package Palette row and its dump twin, or None."""
    target, dump_target = package_row.get('target') or {}, dump_row.get('target') or {}
    index = target.get('index')
    if not pv.is_int(index) or index != dump_target.get('index'):
        return 'target', 'target index %r, the dump row targets palette %r' % (index, dump_target.get('index'))
    if any(key in target for key in ('primitiveIndex', 'morphTargetIndex')) \
            or dump_target.get('primitiveIndex') is not None or dump_target.get('morphTargetIndex') is not None:
        return 'target', 'a Palette target names neither a primitive nor a morph target (package %r, dump %r)' % (target, dump_target)
    if not 0 <= index < len(palettes):
        return 'range', 'palette index %d is outside the dump\'s %d palette(s)' % (index, len(palettes))
    for key in ('kind', 'version'):
        if package_row.get(key) != dump_row.get(key):
            return 'value', '%s %r, the dump %r' % (key, package_row.get(key), dump_row.get(key))
    has, length = package_row.get('hasRawContent'), package_row.get('rawByteLength')
    dump_has, dump_length = dump_row.get('hasRawContent'), dump_row.get('rawByteLength')
    metadata_mode = has is False and length == 0 and dump_has is True
    if not ((has, length) == (dump_has, dump_length) or metadata_mode):
        return 'raw', 'hasRawContent/rawByteLength %r/%r, the dump %r/%r' % (has, length, dump_has, dump_length)
    text = dump_row.get('payloadJson')
    try:
        dump_payload = json_loads(text) if text is not None else None
    except ValueError as failure:
        return 'payload', 'the dump payloadJson does not parse (%s)' % failure
    found = json_difference(package_row.get('payload'), dump_payload, '', metadata_mode, ids)
    if found:
        return 'payload', 'payload differs at %s: %s' % found
    location, dump_location = package_row.get('sourceLocation'), dump_row.get('sourceLocation')
    if (location is None) != (dump_location is None):
        return 'location', 'sourceLocation %r, the dump %r' % (location, dump_location)
    if location is not None:
        for key in ('elementIdentity', 'byteOffset', 'byteLength'):
            if location.get(key) != dump_location.get(key):
                return 'location', 'sourceLocation %s %r, the dump %r' % (key, location.get(key), dump_location.get(key))
        if not isinstance(location.get('sourceIdentity'), str) or not isinstance(dump_location.get('sourceIdentity'), str) \
                or not same_identity(location['sourceIdentity'], dump_location['sourceIdentity'], ids):
            return 'location', 'sourceLocation sourceIdentity %r does not name the dump row\'s source %r' % (
                location.get('sourceIdentity'), dump_location.get('sourceIdentity'))
    return None


def compare_palette(ctx):
    package_rows = palette_rows(ctx.manifest.get('nativeStates'))
    dump_rows = palette_rows(ctx.document.get('nativeStates'))
    palettes = ctx.dump_list('palettes')
    ids = (source_id(ctx.manifest.get('sourceIdentity')), source_id(ctx.document.get('sourceIdentity')))
    if len(package_rows) != len(dump_rows):
        ctx.fail('nativeStates (Palette targets)', 'count', 'the package carries %d palette-targeted native state(s), the dump %d'
                 % (len(package_rows), len(dump_rows)))
    for (index, row), (_, dump_row) in zip(package_rows, dump_rows):
        found = palette_row_difference(row, dump_row, palettes, ids)
        if found:
            ctx.fail('nativeStates/%d (Palette)' % index, found[0], found[1])
    ctx.note('palette', COMPARED, '%d palette-targeted native state(s) against the dump\'s %d (target, kind, version, payload, '
             'source location, raw flags; the dump declares %d palette(s))' % (len(package_rows), len(dump_rows), len(palettes)),
             len(package_rows) + len(dump_rows))


def expected_native_camera(camera, scale):
    """(carrier, reason): the native carrier the documented recipe gives a dump camera at the package scale, or None
    with the reason it stays declaration-only."""
    perspective, orthographic = camera.get('perspective'), camera.get('orthographic')
    if perspective is not None:
        yfov = perspective.get('verticalFieldOfViewRadians')
        half = math.tan(yfov / 2) if pv.finite(yfov) else float('nan')
        lens = SENSOR_HALF_HEIGHT_MM / half if half != 0 else float('inf')
        if not (pv.finite(yfov) and yfov < math.pi and math.isfinite(lens) and LENS_RANGE[0] <= lens <= LENS_RANGE[1]):
            return None, 'the perspective angle %r has no 24 mm sensor lens in [1, 5000] mm' % (yfov,)
        extent = None
        lens_value = lens
        near_source, far_source = perspective.get('nearPlane'), perspective.get('farPlane')
        aspect = perspective.get('aspectRatio')
    else:
        x, y = orthographic.get('xMagnitude'), orthographic.get('yMagnitude')
        if not (pv.finite(x) and pv.finite(y)):
            return None, 'the orthographic magnitudes %r and %r are not finite numbers' % (x, y)
        if x < 0 or y < 0:
            return None, 'signed orthographic magnitudes have no reflected native carrier'
        extent = 2 * y * scale
        if not math.isfinite(extent) or not DISTANCE_RANGE[0] <= extent <= DISTANCE_RANGE[1]:
            return None, 'the orthographic extent %r is outside [1e-6, 1e30] meters' % extent
        lens_value = None
        near_source, far_source = orthographic.get('nearPlane'), orthographic.get('farPlane')
        aspect = x / y if y != 0 else float('inf')
    if not pv.finite(near_source) or (far_source is not None and not pv.finite(far_source)):
        return None, 'the clip distances %r and %r are not finite numbers' % (near_source, far_source)
    near = near_source * scale
    far = None if far_source is None else far_source * scale
    if not math.isfinite(near) or (far is not None and not math.isfinite(far)):
        return None, 'the clip distances overflow at the package scale'
    native_near = min(max(near, DISTANCE_RANGE[0]), DISTANCE_RANGE[1])
    native_far = min(max(DISTANCE_RANGE[1] if far is None else far, DISTANCE_RANGE[0]), DISTANCE_RANGE[1])
    if float(np.float32(native_far)) <= float(np.float32(native_near)):
        return None, 'the clip interval collapses in Float32'
    if aspect is not None and (not math.isfinite(aspect) or aspect <= 0):
        return None, 'the aspect %r is not finite and positive' % aspect
    return {'type': 'PERSP' if perspective is not None else 'ORTHO', 'lensMillimeters': lens_value,
            'orthographicScale': extent, 'nearPlane': native_near, 'farPlane': native_far, 'aspectRatio': aspect}, None


def native_difference(native, expected):
    for key in ('type', 'lensMillimeters', 'orthographicScale', 'nearPlane', 'farPlane', 'aspectRatio'):
        want = expected[key]
        got = native.get(key)
        if want is None:
            if key in native:
                return 'native %s %r; the recipe gives none' % (key, got)
            continue
        if key == 'type':
            if got != want:
                return 'native type %r, the recipe gives %r' % (got, want)
        elif key == 'lensMillimeters':
            if not pv.finite(got) or abs(got - want) > LENS_ULPS * math.ulp(want):
                return 'native lensMillimeters %r, the recipe gives %r (12 / tan(yfov / 2), %d ulps)' % (got, want, LENS_ULPS)
        elif not pv.is_number(got) or float(got) != want:
            return 'native %s %r, the recipe gives %r' % (key, got, want)
    unknown = sorted(set(native) - {'type', 'lensMillimeters', 'orthographicScale', 'nearPlane', 'farPlane', 'aspectRatio'})
    return 'native carries unknown member(s) %s' % unknown if unknown else None


def lens_difference(lens, dump_lens, keys, nullable):
    for key in keys:
        got, want = lens.get(key), dump_lens.get(key)
        if want is None and key in nullable:
            if key in lens:
                return '%s %r; the dump lens has none' % (key, got)
            continue
        if not same_double(got, want):
            return '%s %r, the dump %r' % (key, got, want)
    found = extras_difference(lens.get('extras'), 'extras' in lens, dump_lens.get('extrasJson'))
    if found:
        return 'lens extras differ at %s: %s' % found
    return None


def camera_difference(camera, dump_camera, scale):
    if not isinstance(camera, dict):
        return 'shape', 'a camera is an object'
    if camera.get('name') != dump_camera.get('name'):
        return 'name', 'name %r, the dump %r' % (camera.get('name'), dump_camera.get('name'))
    kinds = [key for key in ('perspective', 'orthographic') if camera.get(key) is not None]
    dump_kinds = [key for key in ('perspective', 'orthographic') if dump_camera.get(key) is not None]
    if len(kinds) != 1 or kinds != dump_kinds:
        return 'kind', 'lens %s, the dump %s (a camera carries exactly one lens)' % (kinds, dump_kinds)
    if kinds == ['perspective']:
        found = lens_difference(camera['perspective'], dump_camera['perspective'],
                                ('verticalFieldOfViewRadians', 'nearPlane', 'farPlane', 'aspectRatio'), ('farPlane', 'aspectRatio'))
    else:
        found = lens_difference(camera['orthographic'], dump_camera['orthographic'],
                                ('xMagnitude', 'yMagnitude', 'nearPlane', 'farPlane'), ())
    if found:
        return 'lens', found
    extras = extras_difference(camera.get('extras'), 'extras' in camera, dump_camera.get('extrasJson'))
    if extras:
        return 'extras', 'camera extras differ at %s: %s' % extras
    expected, reason = expected_native_camera(dump_camera, scale)
    native = camera.get('native')
    if expected is None:
        if native is not None:
            return 'native', 'a native carrier %r, but the recipe gives none (%s)' % (native, reason)
        return None
    if not isinstance(native, dict):
        return 'native', 'no native carrier; the recipe gives %r' % (expected,)
    found = native_difference(native, expected)
    return ('native', found) if found else None


def compare_cameras(ctx):
    cameras = ctx.manifest.get('cameras') if isinstance(ctx.manifest.get('cameras'), list) else []
    dump_cameras = ctx.dump_list('cameras')
    nodes = pv.nodes_of(ctx.manifest)
    dump_nodes = ctx.dump_list('nodes')
    attached = [index for index, node in enumerate(dump_nodes) if isinstance(node, dict) and node.get('cameraIndex') is not None]
    if ctx.version < pv.FAMILY_VERSION['cameras']:
        if dump_cameras or attached:
            ctx.fail('cameras', 'version', 'the dump declares %d camera(s) and %d attachment(s); cameras are carried from version 10 '
                     'on, the package is version %d' % (len(dump_cameras), len(attached), ctx.version))
        ctx.note('cameras', NOT_CARRIED, 'the dump declares %d camera(s)' % len(dump_cameras), len(dump_cameras) + len(attached))
        return
    root = ctx.manifest.get('root') if isinstance(ctx.manifest.get('root'), dict) else {}
    units = ctx.dump.units or {}
    scale = (units.get('metersPerUnit') or 1.0) * (root.get('optionScale') or 1.0)
    if len(cameras) != len(dump_cameras):
        ctx.fail('cameras', 'count', 'the package declares %d camera(s), the dump %d' % (len(cameras), len(dump_cameras)))
    natives = 0
    for index, (camera, dump_camera) in enumerate(zip(cameras, dump_cameras)):
        found = camera_difference(camera, dump_camera if isinstance(dump_camera, dict) else {}, scale)
        if found:
            ctx.fail('cameras/%d' % index, found[0], found[1])
        natives += 1 if isinstance(camera, dict) and camera.get('native') is not None else 0
    for index, (node, dump_node) in enumerate(zip(nodes, dump_nodes)):
        got = node.get('camera') if isinstance(node, dict) else None
        want = dump_node.get('cameraIndex') if isinstance(dump_node, dict) else None
        if got != want or (got is not None and not 0 <= got < len(cameras)):
            ctx.fail('nodes/%d/camera' % index, 'attachment', 'node %d is attached to camera %r, the dump to %r (%d camera(s))'
                     % (index, got, want, len(cameras)))
    ctx.note('cameras', COMPARED, '%d camera(s) against the dump (name, lens doubles, extras; %d native carrier(s) against the '
             'documented recipe at scale %r) and %d node attachment(s)' % (len(cameras), natives, scale, len(attached)),
             len(cameras) + len(dump_cameras) + min(len(nodes), len(dump_nodes)))


def source_transmission(material):
    """(transmissionFactor or None, positions of Transmission layers, declares) of a material source (package or dump)."""
    source = pv.member(material, 'source')
    if not isinstance(source, dict):
        return None, [], False
    factor = source.get('transmissionFactor')
    roles = [layer.get('role') if isinstance(layer, dict) else None for layer in (source.get('layers') or [])]
    positions = [index for index, role in enumerate(roles) if role == 'Transmission']
    return factor, positions, factor is not None or bool(positions)


def compare_transmission(ctx):
    materials = ctx.manifest.get('materials') if isinstance(ctx.manifest.get('materials'), list) else []
    dump_materials = ctx.dump.materials
    declared = 0
    if ctx.version < pv.FAMILY_VERSION['transmission']:
        for index, dump_material in enumerate(dump_materials):
            if source_transmission(dump_material)[2]:
                ctx.fail('materials/%d/source/transmissionFactor' % index, 'version', 'the dump material source declares '
                         'transmission; it is carried from version 11 on, the package is version %d' % ctx.version)
        ctx.note('transmission', NOT_CARRIED, '%d dump material(s) checked for a source transmission declaration' % len(dump_materials),
                 len(dump_materials))
        return
    for index, (material, dump_material) in enumerate(zip(materials, dump_materials)):
        factor, positions, declares = source_transmission(material)
        dump_factor, dump_positions, _ = source_transmission(dump_material)
        declared += 1 if declares else 0
        if (factor is None) != (dump_factor is None) or (factor is not None and not same_f32(factor, dump_factor)):
            ctx.fail('materials/%d/source/transmissionFactor' % index, 'value', 'source transmissionFactor %r, the dump %r'
                     % (factor, dump_factor))
        elif factor is not None and not (pv.finite(factor) and 0 <= factor <= 1):
            ctx.fail('materials/%d/source/transmissionFactor' % index, 'range', 'a declared factor is finite in [0, 1], not %r' % factor)
        if positions != dump_positions:
            ctx.fail('materials/%d/source/layers' % index, 'role', 'Transmission layers at %s, the dump at %s' % (positions, dump_positions))
    if len(materials) != len(dump_materials):
        ctx.fail('materials', 'count', 'the package declares %d material(s), the dump %d' % (len(materials), len(dump_materials)))
    ctx.note('transmission', COMPARED, '%d material source(s) against the dump (transmissionFactor as Float32 bits, Transmission '
             'layer positions); %d declare source transmission' % (min(len(materials), len(dump_materials)), declared),
             min(len(materials), len(dump_materials)))


def track_nodes(document):
    """(component nodes, matrix nodes): {node: 'clip c domain i'} for every dump clip's transform, Euler and basis
    tracks, and for its matrix tracks."""
    component, matrix = {}, {}
    for clip_index, clip in pv.objects(document.get('animations')):
        for key, domain in (('transformTracks', 'transform-tracks'), ('eulerRotationTracks', 'euler-rotation-tracks'),
                            ('transformBases', 'transform-bases')):
            for track_index, track in pv.objects(clip.get(key)):
                component.setdefault(track.get('nodeIndex'), 'clip %d %s %d' % (clip_index, domain, track_index))
        for track_index, track in pv.objects(clip.get('matrixTracks')):
            matrix.setdefault(track.get('nodeIndex'), 'clip %d matrix-tracks %d' % (clip_index, track_index))
    return component, matrix


def granny2_dump_bits(frame):
    """(expected frameBits, components, precision) from a dump granny2Transform, or None when its spelling is not the one
    this harness recognizes (transform.translation 3, rotation 4, scaleShear 9 numbers or 3 rows of 3)."""
    transform = pv.member(frame, 'transform')
    if not isinstance(transform, dict):
        return None
    translation, rotation, shear = transform.get('translation'), transform.get('rotation'), transform.get('scaleShear')
    if isinstance(shear, list) and len(shear) == 3 and all(isinstance(row, list) and len(row) == 3 for row in shear):
        shear = [value for row in shear for value in row]
    lanes = (translation or []) + (rotation or []) + (shear or []) if all(isinstance(v, list) for v in (translation, rotation, shear)) else None
    if lanes is None or len(translation) != 3 or len(rotation) != 4 or len(shear) != 9 or not all(pv.finite(v) for v in lanes):
        return None
    return [f32_bits(value) for value in lanes], frame.get('components'), frame.get('precision')


def compare_layout(ctx):
    nodes = pv.nodes_of(ctx.manifest)
    dump_nodes = ctx.dump_list('nodes')
    pairs = [(index, node, dump_node) for index, (node, dump_node) in enumerate(zip(nodes, dump_nodes))
             if isinstance(node, dict) and isinstance(dump_node, dict)]
    for index, node, dump_node in pairs:
        want = dump_node.get('worldComposition')
        want = None if want in (None, 'Standard') else want
        if node.get('worldComposition') != want:
            ctx.fail('nodes/%d/worldComposition' % index, 'value', 'worldComposition %r, the dump %r (Standard is omitted)'
                     % (node.get('worldComposition'), dump_node.get('worldComposition')))
    granny2 = [index for index, _, dump_node in pairs if dump_node.get('granny2Transform') is not None]
    if ctx.version < pv.FAMILY_VERSION['layout']:
        for index in granny2:
            ctx.fail('nodes/%d/granny2Transform' % index, 'version', 'the dump node carries a Granny 2 rest frame, which needs an '
                     'explicit native layout (version 13 or later); the package is version %d' % ctx.version)
        ctx.note('layout', COMPARED, 'worldComposition on %d node(s) against the dump' % len(pairs), len(pairs))
        ctx.note('layout', NOT_CARRIED, 'directMatrix and granny2Transform (version 13); the dump has %d Granny 2 node(s)' % len(granny2))
        return
    selected = {index for index, node, _ in pairs if node.get('directMatrix') is True}
    component, matrix = track_nodes(ctx.document)
    required = 0
    for index, node, dump_node in pairs:
        reasons = []
        if dump_node.get('localTrs') is None:
            reasons.append('matrix-only (no localTrs)')
        if dump_node.get('worldComposition') not in (None, 'Standard'):
            reasons.append('worldComposition %s' % dump_node.get('worldComposition'))
        if dump_node.get('granny2Transform') is not None:
            reasons.append('a Granny 2 rest frame')
        if index in matrix:
            reasons.append('driven by %s' % matrix[index])
        if reasons:
            required += 1
            if index not in selected:
                ctx.fail('nodes/%d/directMatrix' % index, 'layout', 'the dump node is %s, so an explicit layout must select it '
                         '(directMatrix true); the package does not' % ' and '.join(reasons))
        if index in selected and index in component:
            ctx.fail('nodes/%d/directMatrix' % index, 'layout', 'a direct-matrix node cannot execute component, Euler or basis '
                     'channels, but %s drives it' % component[index])
        if (node.get('trs') is None) != (dump_node.get('localTrs') is None):
            ctx.fail('nodes/%d/trs' % index, 'presence', 'trs %s, the dump localTrs %s' % (
                'absent' if node.get('trs') is None else 'present', 'absent' if dump_node.get('localTrs') is None else 'present'))
        if node.get('billboard') is not None:
            ctx.fail('nodes/%d/billboard' % index, 'layout', 'an explicit native layout admits no billboard node')
        has, dump_has = 'granny2Transform' in node, dump_node.get('granny2Transform') is not None
        if has != dump_has:
            ctx.fail('nodes/%d/granny2Transform' % index, 'presence', 'granny2Transform %s, the dump %s' % (
                'present' if has else 'absent', 'present' if dump_has else 'absent'))
        elif has:
            problems = pv.granny2_problems(node['granny2Transform'], 'nodes/%d/granny2Transform' % index)
            for problem in problems:
                ctx.check.fail(problem)
            expected = granny2_dump_bits(dump_node['granny2Transform'])
            if not problems and expected is not None:
                bits, components, precision = expected
                frame = node['granny2Transform']
                if frame['frameBits'] != bits or (pv.is_int(components) and frame['components'] != components) \
                        or (precision in ('Pc24', 'Pc53') and frame['precision'] != precision):
                    ctx.fail('nodes/%d/granny2Transform' % index, 'value', 'frameBits/components/precision %r/%r/%r, the dump '
                             'frame gives %r/%r/%r' % (frame['frameBits'][:4], frame['components'], frame['precision'], bits[:4],
                                                      components, precision))
    for clip_index, clip in pv.objects(ctx.manifest.get('animations')):
        for channel_index, channel in pv.objects(clip.get('channels')):
            prop = channel.get('property')
            if prop not in ('LocalMatrix', 'Translation', 'Rotation', 'Scale', 'EulerRotation', 'PostTransform'):
                continue
            node = channel.get('node')
            if not pv.is_int(node) or not 0 <= node < len(nodes) or (prop == 'LocalMatrix') != (node in selected):
                ctx.fail('animations/%d/channels/%d' % (clip_index, channel_index), 'layout', 'a %s channel on node %r: LocalMatrix '
                         'channels drive exactly the direct-matrix nodes and transform channels only the others' % (prop, node))
    rows, row_count = pv.hierarchy_row_problems(ctx.manifest)
    for problem in rows:
        ctx.check.fail(problem)
    ctx.note('layout', COMPARED, '%d directMatrix node(s) against %d node(s) the dump forces, the nodes dump clips drive, trs '
             'presence, worldComposition and granny2Transform presence on %d node(s)' % (len(selected), required, len(pairs)), len(pairs))
    ctx.note('layout', SHAPE_ONLY, '%d transform/world-composition row(s) (the writer\'s hierarchy bounds) and the selection '
             'beyond what the dump forces (the writer\'s choice)' % row_count, row_count)


def compare_bounds(ctx):
    if ctx.version < pv.FAMILY_VERSION['bounds']:
        ctx.note('bounds', NOT_CARRIED, 'staticBounds (version 14; a Blender readback the dump cannot restate)')
        return
    skins = pv.skins_of(ctx.manifest)
    dump_skins = ctx.dump.skins
    if len(skins) != len(dump_skins):
        ctx.fail('skins', 'count', 'the package declares %d skin(s), the dump %d' % (len(skins), len(dump_skins)))
    compared = 0
    for index, (skin, dump_skin) in enumerate(zip(skins, dump_skins)):
        bounds = pv.member(skin, 'staticBounds')
        claimed = pv.member(bounds, 'jointNodeIndices')
        if claimed is None:
            continue
        compared += 1
        if claimed != pv.member(dump_skin, 'jointNodeIndices'):
            ctx.fail('skins/%d/staticBounds/jointNodeIndices' % index, 'value', 'jointNodeIndices %r, the dump skin %r'
                     % (claimed[:8] if isinstance(claimed, list) else claimed, (pv.member(dump_skin, 'jointNodeIndices') or [])[:8]))
    for problem in pv.static_bound_problems(ctx.manifest, ctx.version):
        ctx.check.fail(problem)
    ctx.note('bounds', COMPARED, '%d skin palette(s) (jointNodeIndices) against the dump\'s skins' % compared,
             len(skins) + len(dump_skins))
    ctx.note('bounds', SHAPE_ONLY, 'rest and helper bounds of %d skin(s): members, skinIndex, optionScale, joint consistency, '
             'finite ordered Float32 lanes, the exact affine border and a stored Float32 in every lane' % compared)


def eligible_primitives(document, dump):
    """{(mesh, primitive)}: dump primitives a writer gives normal influences (a Vertex-normal primitive with skin
    influences, its mesh instanced by a node that names a skin), and {mesh: smallest instancing palette}."""
    palettes = {}
    skins = dump.skins
    for node in document.get('nodes') or []:
        if not isinstance(node, dict) or node.get('meshIndex') is None or node.get('skinIndex') is None:
            continue
        skin = node['skinIndex']
        count = len(pv.member(skins[skin], 'jointNodeIndices') or []) if pv.is_int(skin) and 0 <= skin < len(skins) else 0
        mesh = node['meshIndex']
        palettes[mesh] = min(palettes.get(mesh, count), count)
    eligible = set()
    for mesh_index, mesh in enumerate(dump.meshes):
        if mesh_index not in palettes:
            continue
        for primitive_index, primitive in enumerate(mesh['primitives']):
            if primitive.normal_mode == 'Vertex' and primitive.raw.get('skinInfluences') is not None:
                eligible.add((mesh_index, primitive_index))
    return eligible, palettes


def stream_problem(stream, component_type, components, count):
    if not isinstance(stream, dict) or set(stream) != {'path', 'componentType', 'components', 'count', 'byteStride', 'byteLength'}:
        return 'the stream declaration has exactly path, componentType, components, count, byteStride and byteLength'
    size = 1 if component_type == 'UInt8' else 4
    expected = (component_type, components, count, components * size, count * components * size)
    got = (stream.get('componentType'), stream.get('components'), stream.get('count'), stream.get('byteStride'), stream.get('byteLength'))
    if got != expected:
        return 'componentType/components/count/byteStride/byteLength %r, expected %r' % (got, expected)
    return None


def raw_weight_bytes(value):
    """The dump's granny2FourWeightBytes as a list of ints (a JSON list, or base64 text), or None."""
    if value is None:
        return None
    if isinstance(value, list):
        return [int(v) for v in value]
    if isinstance(value, str):
        return list(base64.b64decode(value))
    return None


def compare_normal_primitive(ctx, where, primitive, dump_primitive, palette):
    declaration = primitive['normalInfluences']
    skin = dump_primitive.raw.get('skinInfluences') or {}
    if not isinstance(declaration, dict) or not {'influencesPerVertex', 'joints', 'weights'} <= set(declaration) \
            or set(declaration) - NORMAL_INFLUENCE_MEMBERS:
        ctx.fail(where, 'shape', 'normalInfluences has influencesPerVertex, joints, weights and optionally granny2FourWeightBytes; '
                 'got %r' % (sorted(declaration) if isinstance(declaration, dict) else declaration))
        return
    slots = declaration['influencesPerVertex']
    if slots != skin.get('influencesPerVertex') or not pv.is_int(slots) or not 1 <= slots <= 4:
        ctx.fail(where + '/influencesPerVertex', 'value', 'influencesPerVertex %r, the dump %r (one to four slots)'
                 % (slots, skin.get('influencesPerVertex')))
        return
    count = dump_primitive.vertex_count
    dump_bytes = raw_weight_bytes(skin.get('granny2FourWeightBytes'))
    if ('granny2FourWeightBytes' in declaration) != (dump_bytes is not None):
        ctx.fail(where + '/granny2FourWeightBytes', 'presence', 'raw weight bytes %s, the dump %s' % (
            'declared' if 'granny2FourWeightBytes' in declaration else 'absent', 'present' if dump_bytes is not None else 'absent'))
        return
    plan = [('joints', 'Int32', slots, [int(v) for v in skin.get('jointIndices') or []]),
            ('weights', 'Float32', slots, list(skin.get('weights') or []))]
    if dump_bytes is not None:
        plan.append(('granny2FourWeightBytes', 'UInt8', 4, dump_bytes))
    for key, component_type, components, expected in plan:
        problem = stream_problem(declaration[key], component_type, components, count)
        if problem:
            ctx.fail('%s/%s' % (where, key), 'stream', problem)
            continue
        try:
            values = ctx.package.stream(declaration[key]).reshape(-1)
        except OracleError as failure:
            ctx.fail('%s/%s' % (where, key), 'stream', str(failure))
            continue
        if key == 'weights':
            got_bits = values.astype(np.float32).view(np.uint32)
            want = np.asarray(expected, dtype=np.float64).astype(np.float32)
            if got_bits.shape != want.shape or not np.array_equal(got_bits, want.view(np.uint32)):
                ctx.fail('%s/%s' % (where, key), 'value', 'the weights stream differs from the dump skinInfluences weights bit for bit')
                continue
            if not np.all(np.isfinite(values)) or np.any(values < 0) or np.any(values > 1):
                ctx.fail('%s/%s' % (where, key), 'range', 'normal-influence weights are finite in [0, 1]')
        else:
            got = [int(v) for v in values]
            if got != list(expected):
                first = next((i for i, (a, b) in enumerate(zip(got, expected)) if a != b), min(len(got), len(expected)))
                ctx.fail('%s/%s' % (where, key), 'value', 'the %s stream differs from the dump at lane %d (%r against %r; %d '
                         'and %d lanes)' % (key, first, got[first] if first < len(got) else None,
                                           expected[first] if first < len(expected) else None, len(got), len(expected)))
                continue
            if key == 'joints' and got and (min(got) < 0 or max(got) >= min(palette, NORMAL_MAXIMUM_JOINTS)):
                ctx.fail('%s/%s' % (where, key), 'range', 'a joint outside the smallest instancing palette (%d, at most %d)'
                         % (palette, NORMAL_MAXIMUM_JOINTS))
    if any(isinstance(morph, dict) and morph.get('normalDeltas') is not None for morph in primitive.get('morphs') or []):
        ctx.fail(where, 'shape', 'normal transport cannot sit beside morph normal deltas')


def compare_normals(ctx):
    if ctx.version < pv.FAMILY_VERSION['bounds']:
        ctx.note('normals', NOT_CARRIED, 'normalInfluences (version 15; only a package with static armature bounds carries them)')
        return
    eligible, palettes = eligible_primitives(ctx.document, ctx.dump)
    declared = {(mesh, primitive): entry for mesh, primitive, entry in pv.primitives_of(ctx.manifest) if 'normalInfluences' in entry}
    if ctx.version < pv.FAMILY_VERSION['normals']:
        for mesh, primitive in sorted(eligible):
            ctx.fail('meshes/%d/primitives/%d/normalInfluences' % (mesh, primitive), 'version', 'the dump primitive is a skinned '
                     'Vertex-normal primitive, whose normal influences a version-14 package cannot carry (the writer emits 15)')
        ctx.note('normals', NOT_CARRIED, 'version 14: the dump has %d primitive(s) that would need them' % len(eligible),
                 len(eligible) + len(declared))
        return
    for mesh, primitive in sorted(set(eligible) | set(declared)):
        where = 'meshes/%d/primitives/%d/normalInfluences' % (mesh, primitive)
        if (mesh, primitive) not in declared:
            ctx.fail(where, 'presence', 'the dump primitive is a skinned Vertex-normal primitive; its normal influences are absent')
            continue
        if (mesh, primitive) not in eligible:
            ctx.fail(where, 'presence', 'declared on a primitive the dump does not make a skinned Vertex-normal primitive')
            continue
        compare_normal_primitive(ctx, where, declared[(mesh, primitive)], ctx.dump.meshes[mesh]['primitives'][primitive],
                                 palettes.get(mesh, 0))
    ctx.note('normals', COMPARED, '%d primitive(s) declaring normal influences against the %d the dump qualifies (streams bit '
             'for bit against skinInfluences)' % (len(declared), len(eligible)), len(set(eligible) | set(declared)))


def check_root(ctx):
    if ctx.version < pv.FAMILY_VERSION['root']:
        ctx.note('root', NOT_CARRIED, 'evaluatedRoot (version 16)')
        return
    problems, checked = pv.evaluated_root_problems(ctx.manifest)
    for problem in problems:
        ctx.check.fail(problem)
    ctx.note('root', SHAPE_ONLY, 'evaluatedRoot on %d skin(s): exact Float32 lanes, affine last column, identical on every skin, '
             'within the root allowance of the package root.matrix' % checked, checked)


def check_channels(ctx):
    if ctx.version < pv.FAMILY_VERSION['channels']:
        ctx.note('channels', NOT_CARRIED, 'restChannels (version 17)')
        return
    problems, rows = pv.rest_channel_problems(ctx.manifest)
    for problem in problems:
        ctx.check.fail(problem)
    ctx.note('channels', SHAPE_ONLY, '%d rest channel row(s): one per joint, sixteen exact Float32 lanes' % rows, rows)


# --------------------------------------------------------------------------------------- hop C-anim: the families
def check_animation_records(result, package, dump):
    """Hop C-anim's records check over a package of version 8 or later (rest visibility, animation sources)."""
    check = result.check(CHECK_ANIMATION)
    ctx = RecordContext(package, dump, check)
    compare_visibility(ctx)
    compare_sources(ctx)
    return finish(ctx, 'version %s records' % pv.version_label(ctx.version))


def compare_visibility(ctx):
    nodes = pv.nodes_of(ctx.manifest)
    dump_nodes = ctx.dump_list('nodes')
    dump_hidden = [index for index, node in enumerate(dump_nodes) if isinstance(node, dict) and node.get('visible') is False]
    if ctx.version < pv.FAMILY_VERSION['visibility']:
        for index in dump_hidden:
            ctx.fail('nodes/%d/visible' % index, 'version', 'the dump hides node %d at rest; rest visibility is carried from '
                     'version 9 on, the package is version %d' % (index, ctx.version))
        ctx.note('visibility', NOT_CARRIED, 'the dump hides %d node(s)' % len(dump_hidden), len(dump_nodes))
        return
    if len(nodes) != len(dump_nodes):
        ctx.fail('nodes', 'count', 'the package declares %d node(s), the dump %d' % (len(nodes), len(dump_nodes)))
    hidden = 0
    for index, (node, dump_node) in enumerate(zip(nodes, dump_nodes)):
        package_hidden = isinstance(node, dict) and node.get('visible') is False
        dump_hidden_node = isinstance(dump_node, dict) and dump_node.get('visible') is False
        hidden += 1 if package_hidden else 0
        if package_hidden != dump_hidden_node:
            ctx.fail('nodes/%d/visible' % index, 'visibility', 'the package writes node %d %s at rest, the dump %s' % (
                index, 'hidden' if package_hidden else 'visible', 'hidden' if dump_hidden_node else 'visible'))
    ctx.note('visibility', COMPARED, '%d node(s): rest visibility against the dump (%d hidden in the package, %d in the dump)'
             % (min(len(nodes), len(dump_nodes)), hidden, len(dump_hidden)), max(len(nodes), len(dump_nodes)))


def compare_sources(ctx):
    clips = ctx.dump.animations
    sources = ctx.manifest.get('animationSources')
    outputs = ctx.manifest.get('animations') if isinstance(ctx.manifest.get('animations'), list) else []
    if ctx.version < pv.FAMILY_VERSION['sources']:
        if clips:
            ctx.fail('animationSources', 'version', 'the dump declares %d clip(s); a document with clips is packaged at version 12 '
                     'or later (one source record per original clip), the package is version %d' % (len(clips), ctx.version))
        ctx.note('sources', NOT_CARRIED, 'the dump declares %d clip(s)' % len(clips), len(clips))
        return
    count = ctx.manifest.get('animationCount')
    if not pv.is_int(count) or count != len(clips):
        ctx.fail('animationCount', 'count', 'animationCount %r, the dump declares %d clip(s)' % (count, len(clips)))
    if not clips:
        if sources is not None:
            ctx.fail('animationSources', 'count', 'the dump declares no clip; the package carries animationSources')
        ctx.note('sources', COMPARED, 'no clip on either side', len(sources) if isinstance(sources, list) else 0)
        return
    if not isinstance(sources, list):
        ctx.fail('animationSources', 'presence', 'the dump declares %d clip(s); the package carries no animationSources' % len(clips))
        ctx.note('sources', COMPARED, 'absent against %d dump clip(s)' % len(clips), len(clips))
        return
    if len(sources) != len(clips):
        ctx.fail('animationSources', 'count', '%d source record(s), the dump declares %d clip(s)' % (len(sources), len(clips)))
    used = {}
    entries = 0
    for index, (source, clip) in enumerate(zip(sources, clips)):
        where = 'animationSources/%d' % index
        if not isinstance(source, dict):
            ctx.fail(where, 'shape', 'a source record is an object')
            continue
        unknown = sorted(set(source) - SOURCE_MEMBERS)
        if unknown:
            ctx.fail(where, 'shape', 'unknown member(s) %s' % unknown)
        if not pv.is_int(source.get('sourceIndex')) or source.get('sourceIndex') != index:
            ctx.fail(where + '/sourceIndex', 'identity', 'sourceIndex %r at position %d' % (source.get('sourceIndex'), index))
        if source.get('name') != clip.get('name'):
            ctx.fail(where + '/name', 'name', 'name %r, the dump clip %r' % (source.get('name'), clip.get('name')))
        found = extras_difference(source.get('extras'), 'extras' in source, clip.get('extrasJson'))
        if found:
            ctx.fail(where + '/extras', 'extras', 'extras differ from the dump clip extrasJson at %s: %s' % found)
        output = source.get('outputAnimationIndex')
        entries += compare_metadata(ctx, where + '/metadata', source.get('metadata'), clip, output is not None)
        if output is None:
            twins = [o for o, clip_out in pv.objects(outputs) if clip_out.get('sourceIndex') == index]
            if twins:
                ctx.fail(where + '/outputAnimationIndex', 'correspondence', 'null, but executable clip(s) %s name source %d' % (twins, index))
            continue
        if not pv.is_int(output) or not 0 <= output < len(outputs) or output in used:
            ctx.fail(where + '/outputAnimationIndex', 'correspondence', 'outputAnimationIndex %r is not an unused index of the %d '
                     'executable clip(s)' % (output, len(outputs)))
            continue
        used[output] = index
        twin = outputs[output]
        if not isinstance(twin, dict) or twin.get('sourceIndex') != index or twin.get('name') != source.get('name'):
            ctx.fail(where + '/outputAnimationIndex', 'correspondence', 'animations/%d names source %r (%r)' % (
                output, pv.member(twin, 'sourceIndex'), pv.member(twin, 'name')))
            continue
        for key in ('metadata', 'extras'):
            found = json_difference(source.get(key), twin.get(key)) if (key in source) == (key in twin) else ('$', 'present on one side')
            if found:
                ctx.fail(where + '/outputAnimationIndex', 'correspondence', 'the executable clip\'s %s differs from the source '
                         'record\'s at %s: %s (the writer shares one text)' % (key, found[0], found[1]))
    for output in range(len(outputs)):
        if output not in used:
            ctx.fail('animations/%d' % output, 'correspondence', 'no animation source names this executable clip')
    ctx.note('sources', COMPARED, '%d source record(s) against %d dump clip(s) (%d executable): name, extras, correspondence and '
             'every metadata member derivable from the dump, %d channel entr(ies)' % (len(sources), len(clips), len(used), entries),
             len(sources) + len(clips))


# ------------------------------------------------------------------------------------ animation metadata members
def clock_difference(got, want):
    """A metadata clock ({frequency, phaseSeconds, startSeconds, stopSeconds} with their *Bits and cycle) against the
    dump's clock, or None."""
    if want is None:
        return None if got is None else 'a clock %r; the dump has none' % (got,)
    if not isinstance(got, dict):
        return 'no clock; the dump has %r' % (want,)
    fields = ('frequency', 'phaseSeconds', 'startSeconds', 'stopSeconds')
    expected_members = set(fields) | {f + 'Bits' for f in fields} | {'cycle'}
    if set(got) != expected_members:
        return 'clock members %s' % sorted(got)
    for field in fields:
        if not same_f32(got[field], want.get(field)) or got[field + 'Bits'] != f32_bits(want.get(field)):
            return 'clock %s %r (bits %r), the dump %r' % (field, got[field], got[field + 'Bits'], want.get(field))
    if got['cycle'] != want.get('cycle'):
        return 'clock cycle %r, the dump %r' % (got['cycle'], want.get('cycle'))
    return None


def evidence_difference(got, want, label):
    """provenance (always) and evidence (when not null) of a timing, policy or root declaration."""
    if got.get('provenance') != want.get('provenance'):
        return '%s provenance %r, the dump %r' % (label, got.get('provenance'), want.get('provenance'))
    if ('evidence' in got) != (want.get('evidence') is not None) or got.get('evidence') != want.get('evidence'):
        return '%s evidence %r, the dump %r' % (label, got.get('evidence'), want.get('evidence'))
    return None


def optional_members(got, want, keys):
    """The keys whose presence in ``got`` must follow a non-null value in ``want``."""
    for key in keys:
        if (key in got) != (want.get(key) is not None):
            return key
    return None


def timing_difference(got, want):
    if want is None:
        return None if got is None else 'timing %r; the dump has none' % (got,)
    if not isinstance(got, dict):
        return 'no timing; the dump has %r' % (want,)
    if set(got) - {'framesPerSecond', 'rawRate', 'rawRateUnit', 'provenance', 'evidence'}:
        return 'timing members %s' % sorted(got)
    key = optional_members(got, want, ('framesPerSecond', 'rawRate', 'rawRateUnit'))
    if key:
        return 'timing %s presence differs from the dump (%r)' % (key, want.get(key))
    for key in ('framesPerSecond', 'rawRate', 'rawRateUnit'):
        if key in got and got[key] != want[key]:
            return 'timing %s %r, the dump %r' % (key, got[key], want[key])
    return evidence_difference(got, want, 'timing')


def clip_policy_difference(got, want):
    if want is None:
        return None if got is None else 'sourcePolicy %r; the dump has none' % (got,)
    if not isinstance(got, dict):
        return 'no sourcePolicy; the dump has %r' % (want,)
    if set(got) - {'weight', 'weightBits', 'provenance', 'evidence', 'accumulationRoot'}:
        return 'sourcePolicy members %s' % sorted(got)
    if ('weight' in got) != (want.get('weight') is not None) or ('weightBits' in got) != ('weight' in got):
        return 'sourcePolicy weight presence differs from the dump (%r)' % (want.get('weight'),)
    if 'weight' in got and (not same_f32(got['weight'], want['weight']) or got['weightBits'] != f32_bits(want['weight'])):
        return 'sourcePolicy weight %r (bits %r), the dump %r' % (got['weight'], got['weightBits'], want['weight'])
    found = evidence_difference(got, want, 'sourcePolicy')
    if found:
        return found
    root, dump_root = got.get('accumulationRoot'), want.get('accumulationRoot')
    if dump_root is None:
        return None if root is None else 'an accumulationRoot; the dump has none'
    if not isinstance(root, dict) or set(root) - {'nodeIndex', 'sourceName', 'provenance', 'evidence'}:
        return 'accumulationRoot %r' % (root,)
    key = optional_members(root, dump_root, ('nodeIndex', 'sourceName'))
    if key or root.get('nodeIndex') != dump_root.get('nodeIndex') or root.get('sourceName') != dump_root.get('sourceName'):
        return 'accumulationRoot %r, the dump %r' % (root, dump_root)
    return evidence_difference(root, dump_root, 'accumulationRoot')


def events_difference(got, want):
    want = want or []
    if not isinstance(got, list) or len(got) != len(want):
        return '%r event(s), the dump %d' % (len(got) if isinstance(got, list) else got, len(want))
    for index, (event, dump_event) in enumerate(zip(got, want)):
        if not isinstance(event, dict) or set(event) - {'timeSeconds', 'timeBits', 'text'}:
            return 'event %d is %r' % (index, event)
        time = dump_event.get('timeSeconds')
        if not same_f32(event.get('timeSeconds'), time) or event.get('timeBits') != f32_bits(time):
            return 'event %d time %r (bits %r), the dump %r' % (index, event.get('timeSeconds'), event.get('timeBits'), time)
        if ('text' in event) != (dump_event.get('text') is not None) or event.get('text') != dump_event.get('text'):
            return 'event %d text %r, the dump %r' % (index, event.get('text'), dump_event.get('text'))
    return None


def expected_entries(clip):
    """One expected metadata channel entry per dump track, in the documented order: every transform track, three Euler
    axis entries per Euler track (componentOffset 0, 1, 2), morph tracks, morph-target tracks (componentOffset = the
    target), matrix tracks, transform bases, property tracks (node = the target for NodeVisibility, else -1)."""
    entries = []

    def add(domain, track, node, prop, offset, width, state, interpolation, clock=None, target=None, curve=None, policy=None,
            transform=None, matrix=None, static=None):
        entries.append({'sourceDomain': domain, 'sourceTrack': track, 'node': node, 'property': prop, 'componentOffset': offset,
                        'width': width, 'state': state, 'interpolation': interpolation, 'clock': clock, 'target': target,
                        'curve': curve, 'policy': policy, 'transform': transform, 'matrix': matrix,
                        'static': static if static is not None else (curve or {}).get('staticValue')})

    for index, track in pv.objects(clip.get('transformTracks')):
        add('transform-tracks', index, track.get('nodeIndex'), track.get('property'), 0, 4 if track.get('property') == 'Rotation' else 3,
            track.get('state'), track.get('interpolation'), track.get('clock'), curve=track, policy=track.get('sourcePolicy'), transform=track)
    for index, track in pv.objects(clip.get('eulerRotationTracks')):
        for axis, name in enumerate(('x', 'y', 'z')):
            curve = track.get(name) if isinstance(track.get(name), dict) else {}
            add('euler-rotation-tracks', index, track.get('nodeIndex'), 'EulerRotation', axis, curve.get('componentCount'),
                curve.get('state'), curve.get('interpolation'), track.get('clock'), curve=curve, policy=track.get('sourcePolicy'))
    for index, track in pv.objects(clip.get('morphTracks')):
        add('morph-tracks', index, track.get('nodeIndex'), 'MorphWeights', 0, track.get('targetCount'), 'Keyed', track.get('interpolation'),
            track.get('clock'), curve={'tbcParameters': track.get('tbcParameters'), 'tbcEndpoints': track.get('tbcEndpoints')},
            policy=track.get('sourcePolicy'))
    for index, track in pv.objects(clip.get('morphTargetTracks')):
        curve = track.get('weight') if isinstance(track.get('weight'), dict) else {}
        add('morph-target-tracks', index, track.get('nodeIndex'), 'MorphWeights', track.get('targetIndex'), curve.get('componentCount'),
            curve.get('state'), curve.get('interpolation'), track.get('clock'), curve=curve, policy=track.get('sourcePolicy'))
    for index, track in pv.objects(clip.get('matrixTracks')):
        add('matrix-tracks', index, track.get('nodeIndex'), 'LocalMatrix', 0, 16, 'Keyed', track.get('interpolation'), track.get('clock'),
            policy=track.get('sourcePolicy'), matrix=track)
    for index, basis in pv.objects(clip.get('transformBases')):
        add('transform-bases', index, basis.get('nodeIndex'), 'PostTransform', 0, 16, 'Constant', 'Step', static=basis.get('postTransform'))
    for index, track in pv.objects(clip.get('propertyTracks')):
        target = track.get('target') if isinstance(track.get('target'), dict) else {}
        curve = track.get('curve') if isinstance(track.get('curve'), dict) else {}
        node = target.get('index') if target.get('kind') == 'NodeVisibility' else -1
        add('property-tracks', index, node, target.get('kind'), 0, curve.get('componentCount'), curve.get('state'),
            curve.get('interpolation'), track.get('clock'), target={'kind': target.get('kind'), 'index': target.get('index'),
                                                                     'layerIndex': target.get('layerIndex')},
            curve=curve, policy=track.get('sourcePolicy'))
    return entries


def squad_inner_points(values):
    """A Squad track's inner points as the metadata lists them: per key (incoming, value, outgoing quaternions, twelve
    numbers) the incoming four, then the outgoing four."""
    out = []
    for offset in range(0, len(values or []) - 11, 12):
        out += values[offset:offset + 4] + values[offset + 8:offset + 12]
    return out


def entry_difference(got, want, executable):
    """The first difference between a metadata channel entry and the entry the dump track implies, or None."""
    if not isinstance(got, dict):
        return 'the entry is %r' % (got,)
    curve = want['curve'] or {}
    transform, matrix = want['transform'] or {}, want['matrix']
    required = {'sourceDomain', 'sourceTrack', 'node', 'property', 'componentOffset', 'width', 'state', 'interpolation'}
    conditional = {'target': want['target'] is not None, 'clock': want['clock'] is not None,
                   'staticValue': want['static'] is not None, 'spline': curve.get('spline') is not None,
                   'tbcParameters': curve.get('tbcParameters') is not None, 'tbcEndpoints': curve.get('tbcEndpoints') is not None,
                   'grannyCurve': transform.get('grannyCurve') is not None,
                   'gamebryoSquadPolicy': transform.get('gamebryoSquadPolicy') is not None,
                   'gamebryoSquadInnerPoints': transform.get('gamebryoSquadPolicy') is not None,
                   'sourcePolicy': want['policy'] is not None,
                   'sourceTimes': matrix is not None, 'curveDurationSeconds': matrix is not None, 'curveDurationBits': matrix is not None,
                   'grannySrt': matrix is not None and matrix.get('grannySrt') is not None,
                   'granny2Srt': matrix is not None and matrix.get('granny2Srt') is not None}
    expected = required | {key for key, present in conditional.items() if present}
    optional = {'gamebryoSquadEstimateDegrees'} if executable and transform.get('gamebryoSquadPolicy') == 'Xbox360Estimate' else set()
    if not expected <= set(got) or set(got) - expected - optional:
        return 'members %s, the dump track implies %s' % (sorted(got), sorted(expected))
    for key in ('sourceDomain', 'sourceTrack', 'node', 'property', 'componentOffset', 'width', 'state', 'interpolation'):
        if got[key] != want[key] or type(got[key]) is not type(want[key]):
            return '%s %r, the dump track gives %r' % (key, got[key], want[key])
    if want['target'] is not None and got['target'] != want['target']:
        return 'target %r, the dump %r' % (got['target'], want['target'])
    found = clock_difference(got.get('clock'), want['clock'])
    if found:
        return found
    if want['static'] is not None and not same_f32_list(got['staticValue'], want['static']):
        return 'staticValue %r, the dump %r' % (got['staticValue'], want['static'])
    spline = curve.get('spline')
    if spline is not None:
        mine = got['spline']
        if not isinstance(mine, dict) or set(mine) - {'degree', 'componentCount', 'controlPointCount', 'startSeconds', 'stopSeconds',
                                                      'isQuantized', 'bias', 'multiplier'}:
            return 'spline %r' % (mine,)
        for key in ('degree', 'componentCount', 'controlPointCount', 'isQuantized'):
            if mine.get(key) != spline.get(key):
                return 'spline %s %r, the dump %r' % (key, mine.get(key), spline.get(key))
        for key in ('startSeconds', 'stopSeconds', 'bias', 'multiplier'):
            if (key in mine) != (spline.get(key) is not None) or (key in mine and not same_f32(mine[key], spline[key])):
                return 'spline %s %r, the dump %r' % (key, mine.get(key), spline.get(key))
    if curve.get('tbcParameters') is not None:
        rows, dump_rows = got['tbcParameters'], curve['tbcParameters']
        if not isinstance(rows, list) or len(rows) != len(dump_rows) or any(
                not isinstance(row, dict) or set(row) != {'tension', 'continuity', 'bias'}
                or not all(same_f32(row[k], dump_row.get(k)) for k in ('tension', 'continuity', 'bias'))
                for row, dump_row in zip(rows, dump_rows)):
            return 'tbcParameters differ from the dump'
    if curve.get('tbcEndpoints') is not None:
        ends, dump_ends = got['tbcEndpoints'], curve['tbcEndpoints']
        if not isinstance(ends, dict) or set(ends) != {'startOutgoing', 'endIncoming'} or not all(
                same_f32_list(ends[k], dump_ends.get(k)) for k in ('startOutgoing', 'endIncoming')):
            return 'tbcEndpoints differ from the dump'
    if transform.get('grannyCurve') is not None:
        mine, dump_curve = got['grannyCurve'], transform['grannyCurve']
        if not isinstance(mine, dict) or any(mine.get(k) != dump_curve.get(k) for k in ('degree', 'componentCount', 'knotSelection')) \
                or not same_f32(mine.get('curveDurationSeconds'), dump_curve.get('curveDurationSeconds')) \
                or not same_f32_list(mine.get('times'), dump_curve.get('times')) \
                or not same_f32_list(mine.get('controlPoints'), dump_curve.get('controlPoints')):
            return 'grannyCurve differs from the dump'
    if transform.get('gamebryoSquadPolicy') is not None:
        if got['gamebryoSquadPolicy'] != transform['gamebryoSquadPolicy']:
            return 'gamebryoSquadPolicy %r, the dump %r' % (got['gamebryoSquadPolicy'], transform['gamebryoSquadPolicy'])
        if not same_f32_list(got['gamebryoSquadInnerPoints'], squad_inner_points(transform.get('values'))):
            return 'gamebryoSquadInnerPoints differ from the dump track\'s incoming and outgoing quaternions'
        estimate = got.get('gamebryoSquadEstimateDegrees')
        if estimate is not None and not (pv.finite(estimate) and estimate >= 0):
            return 'gamebryoSquadEstimateDegrees %r is not a finite nonnegative angle' % (estimate,)
    policy = want['policy']
    if policy is not None:
        mine = got['sourcePolicy']
        if not isinstance(mine, dict) or set(mine) - {'priority', 'provenance', 'evidence'} \
                or ('priority' in mine) != (policy.get('priority') is not None) or mine.get('priority') != policy.get('priority'):
            return 'sourcePolicy %r, the dump %r' % (mine, policy)
        found = evidence_difference(mine, policy, 'sourcePolicy')
        if found:
            return found
    if matrix is not None:
        if not same_f32_list(got['sourceTimes'], matrix.get('times')):
            return 'sourceTimes differ from the dump matrix track times'
        duration = matrix.get('curveDurationSeconds')
        if not same_f32(got['curveDurationSeconds'], duration) or got['curveDurationBits'] != f32_bits(duration):
            return 'curveDurationSeconds %r (bits %r), the dump %r' % (got['curveDurationSeconds'], got['curveDurationBits'], duration)
    return None


def compare_metadata(ctx, where, metadata, clip, executable):
    """One source record's metadata against its dump clip; returns the number of channel entries compared."""
    if not isinstance(metadata, dict):
        ctx.fail(where, 'shape', 'metadata is an object, not %r' % type(metadata).__name__)
        return 0
    expected = {'sourceName', 'nativeFramesPerSecond', 'events', 'channels'}
    if clip.get('durationSeconds') is not None:
        expected |= {'authoredDurationSeconds', 'authoredDurationBits'}
    for key in ('clock', 'timing', 'sourcePolicy'):
        if clip.get(key) is not None:
            expected.add(key)
    if set(metadata) != expected:
        ctx.fail(where, 'declaration', 'metadata members %s, the dump clip implies %s' % (sorted(metadata), sorted(expected)))
    if metadata.get('sourceName') != clip.get('name'):
        ctx.fail(where + '/sourceName', 'declaration', 'sourceName %r, the dump clip %r' % (metadata.get('sourceName'), clip.get('name')))
    if metadata.get('nativeFramesPerSecond') != NATIVE_FRAMES_PER_SECOND or not pv.is_int(metadata.get('nativeFramesPerSecond')):
        ctx.fail(where + '/nativeFramesPerSecond', 'declaration', 'nativeFramesPerSecond %r; the importer plays 32 frames per source '
                 'second' % (metadata.get('nativeFramesPerSecond'),))
    duration = clip.get('durationSeconds')
    if duration is not None and (not same_f32(metadata.get('authoredDurationSeconds'), duration)
                                 or metadata.get('authoredDurationBits') != f32_bits(duration)):
        ctx.fail(where + '/authoredDurationSeconds', 'declaration', 'authoredDurationSeconds %r (bits %r), the dump %r' % (
            metadata.get('authoredDurationSeconds'), metadata.get('authoredDurationBits'), duration))
    for key, compare in (('clock', clock_difference), ('timing', timing_difference), ('sourcePolicy', clip_policy_difference),
                         ('events', events_difference)):
        found = compare(metadata.get(key), clip.get(key))
        if found:
            ctx.fail('%s/%s' % (where, key), 'declaration', found)
    channels = metadata.get('channels')
    wanted = expected_entries(clip)
    if not isinstance(channels, list) or len(channels) != len(wanted):
        ctx.fail(where + '/channels', 'count', '%r channel entr(ies), the dump clip has %d track entr(ies) (transform, three per '
                 'Euler track, morph, morph-target, matrix, basis, property)' % (len(channels) if isinstance(channels, list) else channels, len(wanted)))
        return 0
    for index, (entry, want) in enumerate(zip(channels, wanted)):
        found = entry_difference(entry, want, executable)
        if found:
            ctx.fail('%s/channels/%d' % (where, index), 'declaration', '%s/%s: %s' % (want['sourceDomain'], want['sourceTrack'], found))
    return len(channels)


# --------------------------------------------------------------------------------------------------- the controls
CONTROL_VERSION_RECORD = 'the package version\'s own record removed in a copy of the package'
CONTROL_PALETTE = 'one palette native-state target moved to the next palette in a copy of the package'
CONTROL_CAMERAS = 'the camera attachments of two nodes swapped in a copy of the package'
CONTROL_TRANSMISSION = 'one material source transmission factor rewritten in a copy of the package'
CONTROL_LAYOUT = 'directMatrix removed from a node the dump forces into the layout in a copy of the package'
CONTROL_BOUNDS = 'one static-bounds joint replaced (skin joints kept consistent) in a copy of the package'
CONTROL_NORMALS = 'one normal-influence joint index changed in a copy of the package'
CONTROL_ROOT = 'one measured-root lane moved past its allowance in a copy of the package'
CONTROL_CHANNELS = 'one rest-channel lane moved off Float32 in a copy of the package'
CONTROL_SOURCES = 'one animation-source metadata channel moved to another node (its executable twin kept equal) in a copy of the package'
CONTROL_REST_VISIBILITY = 'one visible node written hidden at rest in a copy of the package'


def record_verdict(probe_check, pristine_check, where, kind):
    """(detected, text): None when the pristine check already reports a mismatch at ``where`` (masking), True for a
    mismatch of ``kind`` exactly at ``where`` on the probe, else False with what the probe reported instead."""
    if pristine_check is not None:
        hits = [m for m in pristine_check.mismatches if m.where == where]
        if hits:
            return None, 'not applicable: the pristine check already reports %s at %s' % (hits[0].kind, where)
    hits = [m for m in probe_check.mismatches if m.where == where and m.kind == kind]
    if hits:
        return True, 'mismatch reported at %s (%s): %s' % (where, kind, hits[0].detail[:300])
    others = probe_check.mismatches
    return False, 'NOT detected (expected a %s mismatch at %s; the probe reported %s)' % (
        kind, where, ('%s at %s' % (others[0].kind, others[0].where)) if others else 'nothing')


def remove_version_record(manifest, dump, version, package):
    """The package version's own record (rung N's footprint) removed everywhere."""
    family = pv.VERSION_FAMILY.get(version)
    if family is None:
        return None
    nodes = pv.nodes_of(manifest)
    if family == 'palette':
        manifest['nativeStates'] = [row for row in manifest.get('nativeStates') or []
                                    if pv.member(pv.member(row, 'target'), 'kind') != 'Palette']
    elif family == 'visibility':
        for node in nodes:
            node.pop('visible', None)
    elif family == 'cameras':
        manifest.pop('cameras', None)
        for node in nodes:
            node.pop('camera', None)
    elif family == 'transmission':
        for _, material in pv.objects(manifest.get('materials')):
            source = material.get('source')
            if isinstance(source, dict):
                source.pop('transmissionFactor', None)
                source['layers'] = [layer for layer in source.get('layers') or [] if pv.member(layer, 'role') != 'Transmission']
    elif family == 'sources':
        manifest.pop('animationSources', None)
    elif family == 'layout':
        for node in nodes:
            node.pop('directMatrix', None)
    elif family == 'bounds':
        for _, skin in pv.objects(manifest.get('skins')):
            skin.pop('staticBounds', None)
    elif family == 'normals':
        for _, _, primitive in pv.primitives_of(manifest):
            primitive.pop('normalInfluences', None)
    else:
        key = 'evaluatedRoot' if family == 'root' else 'restChannels'
        for _, skin in pv.objects(manifest.get('skins')):
            if isinstance(skin.get('staticBounds'), dict):
                skin['staticBounds'].pop(key, None)
    return manifest, {}, {'where': pv.FAMILY_WHERE[family], 'kind': 'required',
                          'description': 'version %d\'s own record (%s) removed' % (version, pv.FAMILY_TEXT[family])}


def move_palette_target(manifest, dump, version, package):
    rows = palette_rows(manifest.get('nativeStates'))
    if not rows:
        return None
    index, row = rows[0]
    before = row['target'].get('index')
    if not pv.is_int(before):
        return None
    row['target']['index'] = before + 1
    return manifest, {}, {'where': 'nativeStates/%d (Palette)' % index, 'kind': 'target',
                          'description': 'nativeStates/%d target index %d -> %d' % (index, before, before + 1)}


def swap_camera_attachments(manifest, dump, version, package):
    attached = [(index, node) for index, node in pv.objects(manifest.get('nodes')) if pv.is_int(node.get('camera'))]
    for first in range(len(attached)):
        for second in range(first + 1, len(attached)):
            (a, node_a), (b, node_b) = attached[first], attached[second]
            if node_a['camera'] != node_b['camera']:
                node_a['camera'], node_b['camera'] = node_b['camera'], node_a['camera']
                return manifest, {}, {'where': 'nodes/%d/camera' % a, 'kind': 'attachment',
                                      'description': 'nodes %d and %d exchange cameras %d and %d' % (a, b, node_b['camera'], node_a['camera'])}
    return None


def rewrite_transmission_factor(manifest, dump, version, package):
    for index, material in pv.objects(manifest.get('materials')):
        source = material.get('source')
        if not isinstance(source, dict):
            continue
        before = source.get('transmissionFactor')
        after = (0.25 if before == 0.75 else 0.75) if before is not None else 0.5
        source['transmissionFactor'] = after
        return manifest, {}, {'where': 'materials/%d/source/transmissionFactor' % index, 'kind': 'value',
                              'description': 'materials/%d source transmissionFactor %r -> %r' % (index, before, after)}
    return None


def drop_forced_direct_matrix(manifest, dump, version, package):
    dump_nodes = dump.nodes
    _, matrix = track_nodes(dump.document)
    for index, node in pv.objects(manifest.get('nodes')):
        dump_node = dump_nodes[index] if index < len(dump_nodes) and isinstance(dump_nodes[index], dict) else None
        if dump_node is None or node.get('directMatrix') is not True:
            continue
        forced = (dump_node.get('localTrs') is None or dump_node.get('worldComposition') not in (None, 'Standard')
                  or dump_node.get('granny2Transform') is not None or index in matrix)
        if forced:
            node.pop('directMatrix')
            return manifest, {}, {'where': 'nodes/%d/directMatrix' % index, 'kind': 'layout',
                                  'description': 'directMatrix removed from node %d, which the dump forces into the layout' % index}
    return None


def replace_bound_joint(manifest, dump, version, package):
    count = len(pv.nodes_of(manifest))
    for index, skin in pv.objects(manifest.get('skins')):
        bounds = skin.get('staticBounds')
        joints = pv.member(bounds, 'jointNodeIndices')
        if not isinstance(joints, list) or not joints or not isinstance(skin.get('joints'), list):
            continue
        spare = next((node for node in range(count) if node not in joints), None)
        if spare is None:
            continue
        before = joints[0]
        bounds['jointNodeIndices'][0] = spare
        skin['joints'][0] = spare
        return manifest, {}, {'where': 'skins/%d/staticBounds/jointNodeIndices' % index, 'kind': 'value',
                              'description': 'skins/%d joint 0 node %r -> %d in both joints and staticBounds.jointNodeIndices' % (index, before, spare)}
    return None


def change_normal_joint(manifest, dump, version, package):
    palettes = {}
    skins = pv.skins_of(manifest)
    for _, node in pv.objects(manifest.get('nodes')):
        mesh, skin = node.get('mesh'), node.get('skin')
        if pv.is_int(mesh) and pv.is_int(skin) and 0 <= skin < len(skins):
            size = len(pv.member(skins[skin], 'joints') or [])
            palettes[mesh] = min(palettes.get(mesh, size), size)
    for mesh, primitive_index, primitive in pv.primitives_of(manifest):
        declaration = primitive.get('normalInfluences')
        stream = pv.member(declaration, 'joints')
        if not isinstance(stream, dict) or palettes.get(mesh, 0) < 2:
            continue
        reader = Package(package)
        try:
            values = reader.stream(stream).reshape(-1).astype('<i4').copy()
        finally:
            reader.close()
        if not len(values):
            continue
        before = int(values[0])
        values[0] = before + 1 if before + 1 < palettes[mesh] else before - 1
        return manifest, {stream['path']: values.tobytes()}, {
            'where': 'meshes/%d/primitives/%d/normalInfluences/joints' % (mesh, primitive_index), 'kind': 'value',
            'description': 'meshes/%d/primitives/%d normal-influence joint lane 0: %d -> %d (palette %d)' % (
                mesh, primitive_index, before, int(values[0]), palettes[mesh])}
    return None


def move_measured_root(manifest, dump, version, package):
    root = pv.member(manifest, 'root') or {}
    matrix = root.get('matrix')
    skins = [(index, skin['staticBounds']) for index, skin in pv.objects(manifest.get('skins'))
             if isinstance(skin.get('staticBounds'), dict) and isinstance(skin['staticBounds'].get('evaluatedRoot'), list)]
    if not skins or not isinstance(matrix, list) or len(matrix) != 16:
        return None
    _, allowance = pv.root_allowance(matrix)
    lane = 12
    target = float(np.float32(float(matrix[lane]) + max(4 * allowance, 2.0 ** -20)))
    for _, bounds in skins:
        bounds['evaluatedRoot'][lane] = target
    return manifest, {}, {'where': 'skins/%d/staticBounds/evaluatedRoot' % skins[0][0], 'kind': 'allowance',
                          'description': 'evaluatedRoot lane %d moved to %r on %d skin(s) (root %r, allowance %r)' % (
                              lane, target, len(skins), matrix[lane], allowance)}


def move_rest_channel(manifest, dump, version, package):
    for index, skin in pv.objects(manifest.get('skins')):
        channels = pv.member(skin.get('staticBounds'), 'restChannels')
        if not isinstance(channels, list) or not channels or not isinstance(channels[0], list) or not channels[0]:
            continue
        before = channels[0][0]
        if not pv.float32_exact(before):
            continue
        upper = float(np.nextafter(np.float32(before), np.float32(np.inf)))
        after = before + (upper - before) / 2
        channels[0][0] = after
        return manifest, {}, {'where': 'skins/%d/staticBounds/restChannels/0' % index, 'kind': 'float32',
                              'description': 'restChannels joint 0 lane 0 %r -> %r (between two Float32 values)' % (before, after)}
    return None


def move_source_channel(manifest, dump, version, package):
    nodes = len(pv.nodes_of(manifest))
    outputs = manifest.get('animations') if isinstance(manifest.get('animations'), list) else []
    for index, source in pv.objects(manifest.get('animationSources')):
        metadata = source.get('metadata')
        for channel_index, entry in pv.objects(pv.member(metadata, 'channels')):
            node = entry.get('node')
            if not pv.is_int(node) or node < 0 or nodes < 2:
                continue
            after = node + 1 if node + 1 < nodes else node - 1
            entry['node'] = after
            output = source.get('outputAnimationIndex')
            if pv.is_int(output) and 0 <= output < len(outputs) and isinstance(outputs[output], dict):
                outputs[output]['metadata'] = copy.deepcopy(metadata)
            return manifest, {}, {'where': 'animationSources/%d/metadata/channels/%d' % (index, channel_index), 'kind': 'declaration',
                                  'description': 'animationSources/%d metadata channel %d node %d -> %d%s' % (
                                      index, channel_index, node, after, ' (and its executable twin animations/%d)' % output
                                      if pv.is_int(output) else '')}
    return None


def hide_visible_node(manifest, dump, version, package):
    for index, node in pv.objects(manifest.get('nodes')):
        if 'visible' not in node:
            node['visible'] = False
            return manifest, {}, {'where': 'nodes/%d/visible' % index, 'kind': 'visibility',
                                  'description': 'node %d written hidden at rest (visible false)' % index}
    return None


# name -> (the version that first carries the record, the probe, the mutation, the copy's file, the not-applicable text,
# the version of the synthetic set the driver exercises the control on when no corpus sample reaches it)
STATIC_CONTROLS = {
    CONTROL_VERSION_RECORD: {'minimum': 8, 'probe': 'version', 'mutate': remove_version_record, 'file': 'control-version-record.zip',
                             'notApplicable': 'not applicable: the version has no record of its own', 'synthetic': 14},
    CONTROL_PALETTE: {'minimum': 8, 'probe': 'static', 'mutate': move_palette_target, 'file': 'control-palette-target.zip',
                      'notApplicable': 'not applicable: no palette-targeted native state', 'synthetic': 8},
    CONTROL_CAMERAS: {'minimum': 10, 'probe': 'static', 'mutate': swap_camera_attachments, 'file': 'control-camera-swap.zip',
                      'notApplicable': 'not applicable: fewer than two nodes attached to different cameras', 'synthetic': 10},
    CONTROL_TRANSMISSION: {'minimum': 11, 'probe': 'static', 'mutate': rewrite_transmission_factor, 'file': 'control-transmission.zip',
                           'notApplicable': 'not applicable: no material carries a source declaration', 'synthetic': 11},
    CONTROL_LAYOUT: {'minimum': 13, 'probe': 'static', 'mutate': drop_forced_direct_matrix, 'file': 'control-layout.zip',
                     'notApplicable': 'not applicable: no direct-matrix node the dump forces into the layout', 'synthetic': 13},
    CONTROL_BOUNDS: {'minimum': 14, 'probe': 'static', 'mutate': replace_bound_joint, 'file': 'control-bounds-joint.zip',
                     'notApplicable': 'not applicable: no skin with static bounds and a node outside its palette', 'synthetic': 14},
    CONTROL_NORMALS: {'minimum': 15, 'probe': 'static', 'mutate': change_normal_joint, 'file': 'control-normal-joint.zip',
                      'notApplicable': 'not applicable: no normal-influence stream on a mesh with a palette of two or more joints',
                      'synthetic': 15},
    CONTROL_ROOT: {'minimum': 16, 'probe': 'static', 'mutate': move_measured_root, 'file': 'control-measured-root.zip',
                   'notApplicable': 'not applicable: no measured root', 'synthetic': 16},
    CONTROL_CHANNELS: {'minimum': 17, 'probe': 'static', 'mutate': move_rest_channel, 'file': 'control-rest-channel.zip',
                       'notApplicable': 'not applicable: no rest channel', 'synthetic': 17},
}
STATIC_CONTROL_ORDER = (CONTROL_VERSION_RECORD, CONTROL_PALETTE, CONTROL_CAMERAS, CONTROL_TRANSMISSION, CONTROL_LAYOUT,
                        CONTROL_BOUNDS, CONTROL_NORMALS, CONTROL_ROOT, CONTROL_CHANNELS)
ANIMATION_CONTROLS = {
    CONTROL_SOURCES: {'minimum': 12, 'probe': 'animation', 'mutate': move_source_channel, 'file': 'control-source-channel.zip',
                      'notApplicable': 'not applicable: no animation-source metadata channel on a node (or a single node)'},
    CONTROL_REST_VISIBILITY: {'minimum': 9, 'probe': 'animation', 'mutate': hide_visible_node, 'file': 'control-rest-visibility.zip',
                              'notApplicable': 'not applicable: every node is already written hidden'},
}
ANIMATION_CONTROL_ORDER = (CONTROL_SOURCES, CONTROL_REST_VISIBILITY)
PROBES = {'version': lambda result, package, dump: check_package_version(result, package),
          'static': check_static_records, 'animation': check_animation_records}


def write_mutated(source_path, target_path, manifest, entries):
    def mutate(name, data):
        if name == 'manifest.json':
            return json.dumps(manifest, separators=(',', ':')).encode('utf-8')
        return entries.get(name, data)
    mutate_package(source_path, target_path, mutate)


def run_record_control(name, spec, hop, sample_id, package_path, dump, pristine, work_dir):
    """One record control on a copy of the package: mutate, run the same check the sample ran (its probe), judge with
    ``record_verdict`` at the mutation's own place against the sample's pristine check of that name. The same function
    serves a corpus sample and the synthetic exercise."""
    control = {'name': name, 'detected': None, 'detail': None}
    package = Package(package_path)
    try:
        manifest, version = copy.deepcopy(package.manifest), package.construction_version
    finally:
        package.close()
    if version < spec['minimum']:
        control['detail'] = 'not applicable: version %d carries no such record (from version %d on)' % (version, spec['minimum'])
        return control
    mutation = spec['mutate'](manifest, dump, version, package_path)
    if mutation is None:
        control['detail'] = spec['notApplicable']
        return control
    mutated_manifest, entries, description = mutation
    os.makedirs(work_dir, exist_ok=True)
    path = os.path.join(work_dir, spec['file'])
    write_mutated(package_path, path, mutated_manifest, entries)
    probe = HopResult(hop + '-control', sample_id)
    mutated = Package(path)
    try:
        PROBES[spec['probe']](probe, mutated, dump)
    finally:
        mutated.close()
    check = probe.checks[-1]
    pristine_check = next((c for c in pristine.checks if c.name == check.name), None)
    detected, verdict = record_verdict(check, pristine_check, description['where'], description['kind'])
    control.update({'detected': detected, 'detail': '%s: %s' % (description['description'], verdict),
                    'expectedMismatchWhere': description['where'], 'mutation': description,
                    'firstMismatch': check.mismatches[0].to_dict() if check.mismatches else None,
                    'files': {'package': path, 'packageSha256': sha256_file(path)}})
    return control


def run_static_control(name, sample_id, package_path, dump, pristine, work_dir):
    return run_record_control(name, STATIC_CONTROLS[name], 'C', sample_id, package_path, dump, pristine, work_dir)


def run_animation_control(name, sample_id, package_path, dump, pristine, work_dir):
    return run_record_control(name, ANIMATION_CONTROLS[name], 'C-anim', sample_id, package_path, dump, pristine, work_dir)


def exercise_result(control, control_name, artifacts, pristine):
    """The synthetic exercise dict the drivers read (``run_gate1a.synthetic_exercise_detected``): detected only when the
    control's verdict is a detection AND every pristine check on the untouched set passed."""
    failed = [c for c in pristine.checks if c.passed is not True]
    pristine_passed = not failed
    verdict = control.get('detected')
    files = control.get('files') or {}
    return {
        'control': control_name, 'detected': verdict is True and pristine_passed, 'verdict': verdict, 'pristinePassed': pristine_passed,
        'detail': '%s (synthetic set; %s)' % (control.get('detail'), 'pristine checks passed' if pristine_passed else
                                              'pristine %s did not pass, so the exercise reads NOT detected'
                                              % ', '.join(c.name.split(':')[0] for c in failed)),
        'expectedMismatchWhere': control.get('expectedMismatchWhere'),
        'artifactSha256': dict(artifacts['sha256'], mutatedPackage=files.get('packageSha256')),
        'firstMismatch': control.get('firstMismatch'), 'mutation': control.get('mutation'),
        'pristineChecks': [{'name': c.name, 'status': c.to_dict()['status'], 'detail': c.detail,
                            'firstMismatch': c.mismatches[0].to_dict() if c.mismatches else None} for c in pristine.checks],
        'files': dict(artifacts.get('files') or {}, mutatedPackage=files.get('package')),
    }

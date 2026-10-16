# SPDX-License-Identifier: 0BSD
"""The GLB writer's declared conversions, re-derived independently in Python.

Each function names the Shared source it was read from (paths under
``shared/Multitool.Shared/src/Slfx77.Multitool.Media/Models/``). No writer code is imported or executed;
the arithmetic is reproduced from the source text, including its float32 rounding points.

Order of operations in the writer (ModelGltfLowering.Apply, lines 18-62):
  1. ModelGltfLayers.Apply selects the visible nodes.
  2. Images are prepared (ModelGltfImages / ModelGltfImageWorkspace): level zero decoded to RGBA8, BC5 Z
     reconstructed, PNG encoded. Prepared normal maps (green inversion, companion packing) are appended.
  3. Materials are lowered (ModelGltfMaterials.PlanCore / Apply).
  4. Meshes are lowered per primitive (ModelGltfPrimitives.Apply -> ModelGltfGeometry.Apply): non-unit normals
     normalized and zero normals reconstructed or filled, tangents outside the float32 unit tolerance normalized
     (since Shared 0fe3212; the pin before it refused them) and zero-direction tangents that no index references
     filled with (1, 0, 0) and their authored handedness (since Shared 1c2f5b7, pinned 591d083; 0fe3212 refused them),
     weights normalized, absolute morphs turned into float32 deltas, then triangle winding reversed for clockwise
     materials (ModelGltfWinding.Indices).
  5. The units factor and the basis rotation are applied ONCE, on a new "multitool coordinates/<root>" parent
     node per scene root (ModelGltfCoordinates.Apply, line 100). Vertex data stays in source units and in the
     source basis; nothing rotates or scales the accessors themselves.
  6. SceneGltfBuilder writes vertices interleaved (stride 32 + color size [+16 tangent]), COLOR_0 as float VEC4
     for FloatingPoint encoding, indices as uint16 when every index is below 65535, joints/weights in four-slot
     sets (SceneGltfSkinBuilder.AddInfluences), node matrices as M11..M44 (MatrixJson).
"""

import collections
import math

import numpy as np

from gate1a_common import f32

UNIT = {'x': np.array([1.0, 0.0, 0.0]), 'y': np.array([0.0, 1.0, 0.0]), 'z': np.array([0.0, 0.0, 1.0])}


def _is_cardinal(v):
    v = np.asarray(v, dtype=np.float64)
    return any(np.array_equal(v, s * UNIT[a]) for a in 'xyz' for s in (1.0, -1.0))


def orientation(basis):
    """ModelGltfCoordinates.Orientation (lines 122-170): a signed permutation as rows X', Y', Z', or None with a reason.

    Returns (matrix rows as a 3x3 float array in row-vector convention, limitation or None, description).
    """
    if basis is None or basis.get('up') is None or basis.get('forward') is None:
        if basis is not None and basis.get('handedness') == 'LeftHanded':
            return None, 'coordinates.reflection-axis-unknown', 'left-handed without a forward axis'
        return np.eye(3), None, 'identity fallback (basis unknown)'
    up = np.asarray(basis['up'], dtype=np.float64)
    forward = np.asarray(basis['forward'], dtype=np.float64)
    right = np.asarray(basis['right'], dtype=np.float64) if basis.get('right') is not None else None
    if not _is_cardinal(up) or not _is_cardinal(forward) or float(np.dot(up, forward)) != 0 or \
            (right is not None and (not _is_cardinal(right) or float(np.dot(right, up)) != 0 or float(np.dot(right, forward)) != 0)):
        return None, 'coordinates.basis-not-orthogonal-cardinal', 'non-cardinal basis'
    unit_y = UNIT['y']
    if np.array_equal(up, unit_y):
        rotation = np.eye(3)
    elif np.array_equal(up, -unit_y):
        axis = right if right is not None else forward
        rotation = np.stack([2 * axis * float(np.dot(axis, UNIT[a])) - UNIT[a] for a in 'xyz'])
    else:
        axis = np.cross(up, unit_y)
        rotation = np.stack([np.cross(axis, UNIT[a]) + axis * float(np.dot(axis, UNIT[a])) for a in 'xyz'])
    if basis.get('handedness') == 'LeftHanded':
        reflection = np.diag([1 - 2 * forward[0] ** 2, 1 - 2 * forward[1] ** 2, 1 - 2 * forward[2] ** 2])
        rotation = reflection @ rotation  # .NET row-vector: reflection * rotation applies the reflection first
    return rotation, None, 'exact minimum cardinal rotation'


def coordinate_parent_matrix(meters_per_unit, option_scale, basis):
    """ModelGltfCoordinates.Plan lines 34-35 and 59: factor = mpu * scale (double), rounded = (float)factor,
    RootTransform = orientation * CreateScale(rounded), written by SceneGltfBuilder.MatrixJson as M11..M44.

    Returns (16 float32 values in glTF ``matrix`` order, rounded factor, limitation)."""
    mpu = meters_per_unit if meters_per_unit is not None else 1.0
    factor = mpu * option_scale
    rounded = f32(factor)
    rotation, limitation, _ = orientation(basis)
    if limitation is not None:
        return None, rounded, limitation
    m = np.eye(4, dtype=np.float64)
    m[:3, :3] = rotation
    # Uniform scale on the right of a row-vector product: every rotation entry times the float32 factor.
    scaled = (m[:3, :3].astype(np.float32) * np.float32(rounded)).astype(np.float32)
    # Matrix4x4 operator* sums four products per entry; the k = 3 product is (+0)(+0) = +0, so an entry that is
    # zero is always +0 in the writer (IEEE: -0 + +0 = +0). Only nonzero entries carry a sign.
    values = []
    for row in range(4):
        for column in range(4):
            if row < 3 and column < 3:
                value = float(scaled[row, column])
                values.append(value if value != 0 else 0.0)
            else:
                values.append(1.0 if row == column else 0.0)
    return values, rounded, None


def direction_degrees(source, output):
    """ModelGltfGeometry.DirectionDegrees (lines 555-562 at pinned Shared 591d083; lines 508-515 at 0fe3212, unchanged).

    The angle between a source direction and its float32 normalization, as the writer measures it::

        dot = (double)s.X * o.X + (double)s.Y * o.Y + (double)s.Z * o.Z
        x = (double)s.Y * o.Z - (double)s.Z * o.Y
        y = (double)s.Z * o.X - (double)s.X * o.Z
        z = (double)s.X * o.Y - (double)s.Y * o.X
        Math.Atan2(Math.Sqrt(x * x + y * y + z * z), dot) * (180 / Math.PI)

    Every product is a double product of two exact float32 values, the three-term sums are left to right
    ((a + b) + c), and the constant is the double 180 / pi. The previous writer used
    acos(clamp(dot / sqrt(|s|^2 |o|^2))), which rounds an angle below about 1e-8 radians to zero because the cosine
    rounds to 1.0 in double; atan2 of the cross-product magnitude keeps it (see ``selfcheck_tangents.py``).

    ``source`` and ``output`` are float32 triples or (N, 3) arrays; the result is a double, or an (N,) double array."""
    s = np.asarray(source, dtype=np.float32).astype(np.float64)
    o = np.asarray(output, dtype=np.float32).astype(np.float64)
    sx, sy, sz = s[..., 0], s[..., 1], s[..., 2]
    ox, oy, oz = o[..., 0], o[..., 1], o[..., 2]
    dot = (sx * ox + sy * oy) + sz * oz
    x = sy * oz - sz * oy
    y = sz * ox - sx * oz
    z = sx * oy - sy * ox
    degrees = np.arctan2(np.sqrt((x * x + y * y) + z * z), dot) * (180 / math.pi)
    return float(degrees) if degrees.ndim == 0 else degrees


def previous_pin_direction_degrees(source, output):
    """The PREVIOUS pin's (Shared 6c94992) DirectionDegrees: ``acos(clamp(dot / sqrt(|s|^2 |o|^2), -1, 1))`` in double,
    in degrees. Diagnostics only, never an expectation: a declared error that equals this value and not
    ``direction_degrees`` identifies a fidelity report written by the previous writer. The cosine of an angle below
    about 1e-8 radians rounds to 1.0 in double, so this form reads 0 there and is quantized to acos(1 - k * 2^-53)
    just above it, the doubles below 1 being spaced 2^-53: 8.5377e-7, 1.2074e-6, 1.4788e-6, 1.7075e-6 degrees for
    k = 1..4, 2.0913e-6 for k = 6 and 2.4148e-6 for k = 8. The 2026-09-24 fidelity reports of the previous writer
    declare exactly those six values (and 0) on the 20 samples whose normals it normalized; an earlier revision of this
    note listed only the even k as acos(1 - k * 2^-52), which misses the odd-k values 8.5377e-7 and 1.4788e-6."""
    s = np.asarray(source, dtype=np.float32).astype(np.float64)
    o = np.asarray(output, dtype=np.float32).astype(np.float64)
    dot = (s * o).sum(axis=-1)
    denominator = np.sqrt((s * s).sum(axis=-1) * (o * o).sum(axis=-1))
    degrees = np.degrees(np.arccos(np.clip(dot / denominator, -1, 1)))
    return float(degrees) if degrees.ndim == 0 else degrees


def _normalize_directions(source):
    """The shared arithmetic of NormalizeNormals: double squared length (``LengthSquared``, line 549 at 591d083:
    ``(double)X * X + (double)Y * Y + (double)Z * Z``), a lane whose squared length is neither 0 nor exactly 1
    becomes ``(float)(component / Math.Sqrt(squared))`` per component (lines 185-187).

    Returns (expected float32 lanes, change mask, double squared lengths)."""
    s64 = source.astype(np.float64)
    squared = (s64[:, 0] * s64[:, 0] + s64[:, 1] * s64[:, 1]) + s64[:, 2] * s64[:, 2]
    change = (squared != 1) & (squared != 0)
    out = source.copy()
    if change.any():
        out[change] = (s64[change] / np.sqrt(squared[change])[:, None]).astype(np.float32)
    return out, change, squared


def normalize_normals(normals, normal_mode):
    """ModelGltfGeometry.NormalizeNormals (lines 167-241 at 591d083).

    A normal whose double squared length is neither 0 nor exactly 1 is normalized (``_normalize_directions``); the
    direction change is measured by ``direction_degrees`` (line 188). Zero normals are reconstructed or filled by
    ``SceneVertexNormals.ReconstructMissing`` (see ``hop_b.zero_normal_lanes``), which this module does not reproduce.

    Returns (expected float32 normals or None when NormalMode is Flat, max direction change in degrees,
    changed flag, zero-normal vertex indices)."""
    if normal_mode == 'Flat':
        return None, 0.0, False, []
    source = np.asarray(normals, dtype=np.float32)
    out, change, squared = _normalize_directions(source)
    max_degrees = float(direction_degrees(source[change], out[change]).max()) if change.any() else 0.0
    return out, max_degrees, bool(change.any()), [int(i) for i in np.flatnonzero(squared == 0)]


def previous_pin_normal_degrees(normals, normal_mode):
    """Diagnostics only: the maximum normal direction change the PREVIOUS pin's acos form would have declared for the
    same normalization, so a mismatch against ``normalize_normals`` can say whether the report came from that writer."""
    if normal_mode == 'Flat':
        return 0.0
    source = np.asarray(normals, dtype=np.float32)
    out, change, _ = _normalize_directions(source)
    return float(previous_pin_direction_degrees(source[change], out[change]).max()) if change.any() else 0.0


# ModelGltfGeometry.MaximumTangentDegrees (line 17): the bound of the geometry.tangents-normalized row.
MAXIMUM_TANGENT_DEGREES = 0.1
# The direction an unreferenced zero-direction tangent lane receives: ``new Vector4(1, 0, 0, value.W)`` (line 281),
# +0 in y and z whatever zero sign the source lane carried; w is the authored +1 or -1, bit for bit.
TANGENT_PLACEHOLDER_DIRECTION = (1.0, 0.0, 0.0)


def referenced_vertices(indices, vertex_count):
    """ModelGltfGeometry.ReferencedVertices (lines 331-345, pinned Shared 591d083): one flag per vertex slot, set for
    every entry of the primitive's index list (every corner of every triangle, degenerate triangles included); nothing
    is inferred from coincident positions. This is the same marking the normal placeholders use
    (SceneVertexNormals.ReconstructMissing lines 119-130, ``hop_b.zero_normal_lanes``).

    An index outside ``[0, vertex_count)`` raises ValueError, as the writer's ``(uint)vertex >= (uint)referenced.Length``
    test (line 339) throws InvalidDataException; a negative index is out of range there too (numpy fancy indexing would
    silently wrap it, which is why the bound is tested before marking)."""
    idx = np.asarray(indices, dtype=np.int64).reshape(-1)
    referenced = np.zeros(int(vertex_count), dtype=bool)
    if idx.size:
        if int(idx.min()) < 0 or int(idx.max()) >= vertex_count:
            raise ValueError('an index lies outside the original vertex domain [0, %d): min %d, max %d (ModelGltfGeometry line 339 '
                             'throws InvalidDataException)' % (vertex_count, int(idx.min()), int(idx.max())))
        referenced[idx] = True
    return referenced


def classify_tangents(tangents, indices):
    """The per-lane classes of ModelGltfGeometry.NormalizeTangents (lines 265-298, pinned Shared 591d083), in the
    writer's order of tests.

    Per tangent (x, y, z, w), all float32:
      1. INVALID when x, y or z is not finite, or w is not exactly +1 or -1 (line 270; a NaN w is neither). This test
         comes FIRST, so a zero direction without an exact handedness is invalid even in a slot no index references.
      2. A zero direction (the double ``LengthSquared`` is 0, line 272; only an all-zero direction, either sign of zero,
         since the smallest float32 subnormal squared is representable in double) is INVALID when an index references
         the slot (line 275) and a PLACEHOLDER otherwise (lines 276-283: ``(1, 0, 0, w)``). The reference mask
         (``referenced_vertices``) is built lazily, only when such a lane is reached (line 274), so an out-of-domain
         index raises here exactly when the writer's tangent scan would throw.
      3. UNCHANGED when ``MathF.Abs(direction.LengthSquared() - 1) <= 0.0001f`` (line 286): the float32
         ``System.Numerics.Vector3.LengthSquared``, the float32 subtraction of 1, the float32 absolute value, compared
         with the float32 0.0001f (9.99999974737875e-05);
      4. NORMALIZED otherwise (lines 287-297).

    Float32 ``Vector3.LengthSquared`` is reproduced as ``(x*x + y*y) + z*z`` with every product and sum rounded to
    float32. Caveat: RyuJIT does not contract ``a*b + c`` into a fused multiply-add, and its SIMD lowerings of
    ``Vector3.Dot`` (``dpps`` or multiply plus horizontal adds) sum as ``(xx + yy) + (zz + 0)``, which equals the
    sequential sum when the fourth lane is zero; this was read from the runtime's documented behavior, not measured
    on the producing host. A fused product would differ from this reproduction by at most one float32 ulp of the
    squared length, which can only move a lane whose |squared - 1| lies within one ulp of 0.0001f.

    ``indices`` is the primitive's complete index list (the dump's, or the package's, which hop C proves equal).

    Returns (invalid mask, normalized mask, placeholder mask, double squared lengths) as arrays over the lanes."""
    t = np.asarray(tangents, dtype=np.float32).reshape(-1, 4)
    x, y, z, w = t[:, 0], t[:, 1], t[:, 2], t[:, 3]
    finite = np.isfinite(x) & np.isfinite(y) & np.isfinite(z)
    handed = (w == np.float32(1)) | (w == np.float32(-1))
    x64, y64, z64 = x.astype(np.float64), y.astype(np.float64), z.astype(np.float64)
    squared = (x64 * x64 + y64 * y64) + z64 * z64
    invalid = ~finite | ~handed
    zero = ~invalid & (squared == 0)
    placeholder = np.zeros(len(t), dtype=bool)
    if zero.any():
        referenced = referenced_vertices(indices, len(t))
        invalid |= zero & referenced
        placeholder = zero & ~referenced
    squared32 = (x * x + y * y) + z * z
    with np.errstate(invalid='ignore'):
        unchanged = np.abs(squared32 - np.float32(1)) <= np.float32(0.0001)
    normalized = ~invalid & ~placeholder & ~unchanged
    return invalid, normalized, placeholder, squared


def expected_tangent_rows(invalid_count, normalized_count, unreferenced_count, max_degrees):
    """The rows ModelGltfGeometry.NormalizeTangents emits for one primitive (lines 299-321, pinned Shared 591d083), in
    emission order. Each row is a dict: ``featureId``, ``outcome``, ``reasonCode``, ``bounds`` (None, or the
    ("tangent direction", "degrees", 0.1, maximum) bound as ``domain`` / ``unit`` / ``maximumError`` /
    ``observedError``) and ``count`` (the ``{unreferencedCount}`` the row's description interpolates, or None).

      * any invalid lane (lines 299-304): geometry/tangents Degraded geometry.tangent-basis-unsupported, no bound (the
        item is Unsupported and no GLB is written);
      * else any placeholder (lines 305-308): geometry/tangents Degraded geometry.unreferenced-tangents-filled, no
        bound, "Filled {N} unused zero-tangent slots with UnitX ...";
      * else no normalized lane (lines 309-311): geometry/tangents Exact geometry.tangents-preserved, no bound;
      * then, whenever N > 0 and INVALID OR NOT (line 312 has no ``!invalid`` guard): geometry/unreferenced-tangent-slots
        Degraded geometry.unreferenced-tangent-placeholders, no bound, "Exactly {N} zero-tangent vertex slot(s) ...";
      * then, when a lane was normalized and none is invalid (lines 316-321): geometry.tangents-normalized, Approximated
        when the maximum direction change is <= 0.1 degrees and Degraded otherwise, with the bound, under featureId
        geometry/tangent-normalization when N > 0 and geometry/tangents when N is 0 (line 317).

    So exactly one geometry/tangents row exists per evaluated primitive, the placeholder row exactly when N > 0, and the
    normalization row moves to its own featureId exactly when placeholders share the primitive."""
    rows = []
    invalid = invalid_count > 0

    def row(feature, outcome, code, bounds=None, count=None):
        rows.append({'featureId': feature, 'outcome': outcome, 'reasonCode': code, 'bounds': bounds, 'count': count})

    if invalid:
        row('geometry/tangents', 'Degraded', 'geometry.tangent-basis-unsupported')
    elif unreferenced_count > 0:
        row('geometry/tangents', 'Degraded', 'geometry.unreferenced-tangents-filled', count=unreferenced_count)
    elif normalized_count == 0:
        row('geometry/tangents', 'Exact', 'geometry.tangents-preserved')
    if unreferenced_count > 0:
        row('geometry/unreferenced-tangent-slots', 'Degraded', 'geometry.unreferenced-tangent-placeholders', count=unreferenced_count)
    if normalized_count > 0 and not invalid:
        row('geometry/tangent-normalization' if unreferenced_count > 0 else 'geometry/tangents',
            'Approximated' if max_degrees <= MAXIMUM_TANGENT_DEGREES else 'Degraded', 'geometry.tangents-normalized',
            bounds={'domain': 'tangent direction', 'unit': 'degrees', 'maximumError': MAXIMUM_TANGENT_DEGREES, 'observedError': max_degrees})
    return rows


def tangent_plan(tangents, indices):
    """ModelGltfGeometry.NormalizeTangents (lines 252-324), pinned Shared 591d083 (1c2f5b7 "Preserve unused zero-tangent
    slots in GLB exports"), for one primitive.

    Lanes are classified by ``classify_tangents``. A NORMALIZED lane becomes ``((float)(x / length), (float)(y / length),
    (float)(z / length), w)`` with ``length = Math.Sqrt(squared)`` in double (lines 289-291, 296); its direction change
    is ``direction_degrees(direction, normalized)`` (line 292). A PLACEHOLDER lane becomes ``(1, 0, 0, w)`` (line 281)
    with the authored w. An UNCHANGED lane keeps its bits. Any INVALID lane (a referenced zero direction, a nonfinite
    direction, a w other than exactly +1 or -1) makes the item Unsupported (line 301): no GLB is written, so there is no
    expected output. ``changed`` is the writer's ``changed`` out-parameter (lines 277 and 287: a placeholder or a
    normalized lane, set even when another lane is invalid), which drives the morph-tangent row (LowerMorphs lines
    438-441). The rows are ``expected_tangent_rows``.

    Returns a dict: ``expected`` (float32 (N, 4), or None when any lane is invalid), ``maxDegrees`` (over the normalized
    lanes; 0.0 when none), ``changed``, ``invalidCount``, ``normalizedCount``, ``unreferencedCount`` (the placeholder
    lanes, the writer's ``unreferencedCount``), the masks ``invalid`` / ``normalized`` / ``placeholder``, and ``rows``."""
    source = np.asarray(tangents, dtype=np.float32).reshape(-1, 4)
    invalid, normalize, placeholder, squared = classify_tangents(source, indices)
    invalid_count = int(invalid.sum())
    normalized_count = int(normalize.sum())
    unreferenced_count = int(placeholder.sum())
    max_degrees = 0.0
    normalized = None
    if normalized_count:
        direction = source[normalize, :3]
        length = np.sqrt(squared[normalize])
        normalized = (direction.astype(np.float64) / length[:, None]).astype(np.float32)
        max_degrees = float(direction_degrees(direction, normalized).max())
    expected = None
    if not invalid_count:
        expected = source.copy()
        if unreferenced_count:
            expected[placeholder, :3] = np.array(TANGENT_PLACEHOLDER_DIRECTION, dtype=np.float32)
        if normalized_count:
            expected[normalize, :3] = normalized
    return {
        'expected': expected, 'maxDegrees': max_degrees, 'changed': bool(normalized_count or unreferenced_count),
        'invalidCount': invalid_count, 'normalizedCount': normalized_count, 'unreferencedCount': unreferenced_count,
        'invalid': invalid, 'normalized': normalize, 'placeholder': placeholder,
        'rows': expected_tangent_rows(invalid_count, normalized_count, unreferenced_count, max_degrees),
    }


# The tangent-basis refusal reasons (NormalizeTangents' ``unsupported`` text) as a producing command's output quotes
# them in the manifest's ``partialReasons``: pinned Shared 591d083 (line 301) and the previous pin 0fe3212 (line 284 at
# 0fe3212, read with ``git show 0fe3212:src/Slfx77.Multitool.Media/Models/ModelGltfGeometry.cs``). Diagnostics only.
TANGENT_REFUSAL_TEXTS = (
    ('Shared 591d083', 'Referenced zero tangent directions, nonfinite directions, or absent handedness cannot produce a strict tangent basis'),
    ('Shared 0fe3212', 'Zero or nonfinite tangent directions or absent handedness cannot produce a strict tangent basis'),
)


def previous_pin_invalid_tangents(tangents):
    """Diagnostics only: the number of lanes ModelGltfGeometry.NormalizeTangents refused at the PREVIOUS pin, Shared
    0fe3212 (lines 266-268 there): a nonfinite direction, a w other than exactly +1 or -1, or a zero direction (double
    squared length 0) WHETHER OR NOT an index references its slot. It lets a refusal in artifacts that writer produced be
    described as that writer decided it; every expectation stays the pinned rule (``tangent_plan``)."""
    t = np.asarray(tangents, dtype=np.float32).reshape(-1, 4)
    x64, y64, z64 = (t[:, i].astype(np.float64) for i in range(3))
    finite = np.isfinite(t[:, 0]) & np.isfinite(t[:, 1]) & np.isfinite(t[:, 2])
    handed = (t[:, 3] == np.float32(1)) | (t[:, 3] == np.float32(-1))
    with np.errstate(invalid='ignore', over='ignore'):
        zero = ((x64 * x64 + y64 * y64) + z64 * z64) == 0
    return int((~finite | ~handed | zero).sum())


def normalize_tangents(tangents, indices):
    """The expected TANGENT accessor of ``tangent_plan`` in the shape the callers use.

    Returns (expected float32 (N, 4) array, or None when any lane is invalid; maximum direction change in degrees over
    the normalized lanes, 0.0 when any lane is invalid; the writer's ``changed`` flag (a normalized or placeholder lane);
    the number of invalid lanes)."""
    plan = tangent_plan(tangents, indices)
    if plan['invalidCount']:
        return None, 0.0, plan['changed'], plan['invalidCount']
    return plan['expected'], plan['maxDegrees'], plan['changed'], 0


def normalize_weights(weights, stride, vertex_count):
    """ModelGltfGeometry.NormalizeWeights (lines 355-412 at 591d083): per vertex a double sum; sum == 1 keeps the slots,
    otherwise every slot becomes (float)(weight / sum). Returns (expected float32 weights, max |sum - 1|)."""
    w = np.asarray(weights, dtype=np.float32).reshape(vertex_count, stride)
    sums = w.astype(np.float64).sum(axis=1)
    out = w.copy()
    change = sums != 1
    if change.any():
        out[change] = (w[change].astype(np.float64) / sums[change][:, None]).astype(np.float32)
    return out.reshape(-1), float(np.abs(sums - 1).max()) if vertex_count else 0.0


def _ordered_sum(columns):
    """Sequential binary64 sum in lane order (C# ``sum += weight``), one vertex per row."""
    total = np.zeros(columns.shape[0], dtype=np.float64)
    for lane in range(columns.shape[1]):
        total = total + columns[:, lane]
    return total


def glb_written_weights(weights, joints, stride, vertex_count):
    """The WEIGHTS lanes the GLB writer stores, signed lanes and duplicate joints included.

    Restated from Shared 4b9b26f4 ``ModelGltfGeometry.NormalizeWeights`` (ModelGltfGeometry.cs lines 565-665) and
    ``ModelGltfSignedLanes`` (ModelGltfSignedLanes.cs: Classify lines 70-104, Lowered 110-113, WrittenWeight 121-125,
    TryMergeDuplicateJoints 154-197, MergedWeight 203-208); signed lanes since Shared c1adabed, duplicate-joint merging
    since 8ca8c5e2 (fix 4), with 623669f8 and d0e851e8. Per vertex, with S the ordered binary64 sum of all lanes and P
    that of the positive lanes:

    * valid (every lane finite with a nonnegative joint, no joint on two positive lanes, no negative lane on a joint a
      positive lane uses, and P > 0 when a lane is negative, else S > 0) and unsigned: S == 1 keeps the lanes,
      otherwise each lane becomes (float)(w / S);
    * valid and signed (a negative lane): the negative lane is written 0 in its own slot, each positive lane
      (float)(w / P), a zero lane unchanged (Lowered);
    * invalid but every lane finite and nonnegative with a nonnegative joint, S finite and positive, and a joint on two
      or more positive lanes: those lanes are summed in binary64 into the joint's first positive slot, its later
      slots written 0 (joint kept), then every lane (float)(m) when S == 1, else (float)(m / S) (MergedWeight);
    * anything else, or a positive contribution that rounds to 0, makes the whole item Unsupported (no GLB).

    Returns (expected float32 lanes flat, max |S - 1| over written vertices, info) with info counting the signed,
    merged and unsupported vertices and naming the first unsupported one."""
    w32 = np.asarray(weights, dtype=np.float32).reshape(vertex_count, stride)
    j = np.asarray(joints, dtype=np.int64).reshape(vertex_count, stride)
    w = w32.astype(np.float64)
    info = {'signedVertices': 0, 'mergedVertices': 0, 'unsupportedVertices': 0, 'firstUnsupported': None}
    if vertex_count == 0:
        return w32.reshape(-1), 0.0, info
    with np.errstate(invalid='ignore', over='ignore', divide='ignore'):
        total = _ordered_sum(w)
        positive = _ordered_sum(np.where(w > 0, w, 0.0))
    signed = (w < 0).any(axis=1)
    duplicate_positive = np.zeros(vertex_count, dtype=bool)
    negative_on_positive = np.zeros(vertex_count, dtype=bool)
    for a in range(stride):
        for b in range(stride):
            if a == b:
                continue
            same = j[:, a] == j[:, b]
            if a < b:
                duplicate_positive |= same & (w[:, a] > 0) & (w[:, b] > 0)
            negative_on_positive |= same & (w[:, a] < 0) & (w[:, b] > 0)
    valid = (np.isfinite(w32).all(axis=1) & (j >= 0).all(axis=1) & ~duplicate_positive & ~negative_on_positive &
             np.isfinite(total) & np.where(signed, positive > 0, total > 0))
    out = w32.copy()
    with np.errstate(invalid='ignore', over='ignore', divide='ignore'):
        lowered = signed & valid
        if lowered.any():
            quotient = (w[lowered] / positive[lowered][:, None]).astype(np.float32)
            out[lowered] = np.where(w[lowered] < 0, np.float32(0), np.where(w[lowered] > 0, quotient, w32[lowered]))
        normalized = valid & ~signed & (total != 1)
        if normalized.any():
            out[normalized] = (w[normalized] / total[normalized][:, None]).astype(np.float32)
    info['signedVertices'] = int(lowered.sum())
    written = valid.copy()
    contributions = w.copy()

    def refuse(vertex, reason):
        info['unsupportedVertices'] += 1
        if info['firstUnsupported'] is None:
            info['firstUnsupported'] = {'vertex': int(vertex), 'joints': j[vertex].tolist(),
                                        'weights': [float(x) for x in w32[vertex]], 'reason': reason}

    for vertex in np.flatnonzero(~valid):
        lanes = w[vertex]
        if not (np.isfinite(w32[vertex]).all() and (lanes >= 0).all() and (j[vertex] >= 0).all()):
            refuse(vertex, 'a nonfinite or negative lane, or a negative joint, on a vertex that cannot be lowered')
            continue
        whole = 0.0
        for lane in lanes:
            whole += float(lane)
        if not math.isfinite(whole) or whole <= 0:
            refuse(vertex, 'zero or nonfinite lane sum')
            continue
        merged = [float(lane) for lane in lanes]
        duplicated = False
        for a in range(stride):
            if merged[a] <= 0:
                continue
            for b in range(a + 1, stride):
                if j[vertex, b] != j[vertex, a] or merged[b] <= 0:
                    continue
                merged[a] += merged[b]
                merged[b] = 0.0
                duplicated = True
        if not duplicated:
            refuse(vertex, 'invalid lanes without a duplicate positive joint to merge')
            continue
        values = [np.float32(m) if whole == 1.0 else np.float32(m / whole) for m in merged]
        if not all(np.isfinite(v) for v in values):
            refuse(vertex, 'a merged contribution has no finite Float32 value')
            continue
        out[vertex] = values
        contributions[vertex] = merged
        written[vertex] = True
        info['mergedVertices'] += 1
    # NormalizeWeights: "contribution > 0 && normalized == 0" is invalid, the contribution being the merged lane on a
    # merged vertex (a later duplicate slot contributes 0 and is written 0 by design) and the source lane otherwise.
    underflow = written & ((contributions > 0) & (out == 0)).any(axis=1)
    for vertex in np.flatnonzero(underflow):
        refuse(vertex, 'a positive contribution rounds to Float32 zero')
    sum_error = float(np.abs(total[written] - 1).max()) if written.any() else 0.0
    return out.reshape(-1), sum_error, info


def writes_unit_vertex_alpha(material):
    """Shared 4b9b26f4 ModelGltfMaterials.WritesUnitVertexAlpha (lines 88-91) with UnitVertexAlpha (lines 458-466),
    applied by ModelGltfPrimitives.ApplyCore (lines 233-258; 8ca8c5e2 fix 5): a consuming material whose vertex colors
    feed ambient and diffuse, lit emissive + ambient + diffuse, unit neutral scale and ``useAlphaForOpacity`` false
    has every COLOR_0 alpha written as one (RGB unchanged). Read from the dump material's own renderState."""
    if not material:
        return False
    use = (material.get('renderState') or {}).get('vertexColorUse')
    return (isinstance(use, dict) and use.get('source') == 'AmbientDiffuse' and
            use.get('lighting') == 'EmissiveAmbientDiffuse' and use.get('useAlphaForOpacity') is False and
            [float(v) for v in (use.get('neutralScale') or [])] == [1.0, 1.0, 1.0, 1.0])


def image_unresolved(image):
    """Shared 4b9b26f4 ModelGltfImages.IsUnresolved (ModelGltfImages.cs lines 424-428): a source-form image that is not
    derived and has no original bytes. Legacy (source-free) and derived images are resolved; so is an image record
    without source fields at all (the hand-built stand-ins of the selfchecks carry only a writer-selected payload)."""
    return (getattr(image, 'source', None) is not None and getattr(image, 'origin', None) != 'Derived' and
            getattr(image, 'original', None) is None)


def binding_unresolved(images, binding):
    """ModelGltfMaterials.Unresolved (lines 432-436): only an in-domain binding can be unresolved; an out-of-range
    index stays for domain validation."""
    if not binding:
        return False
    index = binding.get('imageIndex')
    return type(index) is int and 0 <= index < len(images) and image_unresolved(images[index])


def joint_weight_sets(joints, weights, stride, vertex_count):
    """SceneGltfSkinBuilder.AddInfluences (lines 63-93): sets of four slots, absent trailing slots zero."""
    sets = (stride - 1) // 4 + 1
    j = np.asarray(joints, dtype=np.int64).reshape(vertex_count, stride)
    w = np.asarray(weights, dtype=np.float32).reshape(vertex_count, stride)
    result = []
    for s in range(sets):
        joint_set = np.zeros((vertex_count, 4), dtype=np.uint16)
        weight_set = np.zeros((vertex_count, 4), dtype=np.float32)
        for slot in range(4):
            influence = s * 4 + slot
            if influence >= stride:
                continue
            joint_set[:, slot] = j[:, influence]
            weight_set[:, slot] = w[:, influence]
        result.append((joint_set, weight_set))
    return result


def reverse_indices(indices):
    """ModelGltfWinding.Indices (lines 32-44): first corner kept, second and third exchanged."""
    tri = np.asarray(indices, dtype=np.int64).reshape(-1, 3)
    return tri[:, [0, 2, 1]].reshape(-1)


def alpha_cutoff_eight_bit_greater(raw_reference):
    """ModelGltfMaterials.Alpha line 245: cutoff = (float)((raw + .5d) / 255d)."""
    return f32((raw_reference + 0.5) / 255.0)


def mask_rule_applies(render_state):
    """ModelGltfMaterials.Alpha lines 240-242: blend not enabled, alpha test enabled, Greater, raw <= 254, reference == raw/255."""
    if not render_state:
        return False
    blend = render_state.get('blend')
    test = render_state.get('alphaTest')
    if blend is not None and blend.get('enabled'):
        return False
    if not test or not test.get('enabled') or test.get('compare') != 'Greater':
        return False
    raw = test.get('rawReference')
    reference = test.get('reference')
    if raw is None or raw > 254 or reference is None:
        return False  # a dump without the float reference cannot confirm the rule's equality
    return float(reference) == raw / 255.0


def roughness_from_glossiness(glossiness):
    """ModelGltfMaterials.PlanCore line 74: (float)Math.Sqrt(2d / (gloss + 2d))."""
    return f32(math.sqrt(2.0 / (glossiness + 2.0)))


def srgb_to_linear(sample):
    """ModelGltfVertexColors.ToLinear (line 216): the float32 sample compared with 0.04045f, then double math."""
    s = np.float32(sample)
    if s <= np.float32(0.04045):
        return f32(float(s) / 12.92)
    return f32(((float(s) + 0.055) / 1.055) ** 2.4)


def read_component(raw, component_type):
    """ModelGltfVertexColors.ReadComponent (lines 187-199) for one integer or float sample."""
    if component_type == 'Float32':
        return np.float32(raw)
    if component_type == 'UInt8':
        return np.float32(raw) / np.float32(255)
    if component_type == 'UInt16':
        return np.float32(raw) / np.float32(65535)
    if component_type == 'Int8':
        return np.float32(max(float(raw) / 127.0, -1.0))
    if component_type == 'Int16':
        return np.float32(max(float(raw) / 32767.0, -1.0))
    if component_type == 'Int32':
        return np.float32(max(float(raw) / 2147483647.0, -1.0))
    if component_type == 'UInt32':
        return np.float32(float(raw) / 4294967295.0)
    if component_type == 'Int64':
        return np.float32(max(float(raw) / 9223372036854775807.0, -1.0))
    if component_type == 'UInt64':
        return np.float32(float(raw) / 18446744073709551615.0)
    raise ValueError('component type %s is not admitted for primary colors' % component_type)


def expected_primary_colors(primitive):
    """The COLOR_0 values the writer stores for one primitive.

    Legacy path (no primary attribute): the dump vertex colors unchanged (ModelGltfPrimitives.Apply line 94).
    Attribute path (ModelGltfVertexColors.Apply lines 116-133): the selected stream's tuples through the vertex
    or point mapping, clamped to [0,1], RGB through the sRGB EOTF when the stream declares Srgb."""
    index = primitive.primary_color_attribute_index
    if index is None:
        return primitive.colors.astype(np.float32), 'legacy'
    stream = primitive.attributes[index]
    tuples = primitive.attribute_tuples(index)
    mapping = primitive.point_indices['values'] if stream['domain'] == 'Point' else np.arange(primitive.vertex_count)
    out = np.zeros((primitive.vertex_count, 4), dtype=np.float32)
    for vertex in range(primitive.vertex_count):
        tuple_values = tuples[mapping[vertex]]
        components = [read_component(tuple_values[c], stream['componentType']) for c in range(min(3, stream['components']))]
        alpha = read_component(tuple_values[3], stream['componentType']) if stream['components'] == 4 else np.float32(1)
        color = np.clip(np.array(components + [alpha], dtype=np.float32), 0, 1)
        if stream['colorSpace'] == 'Srgb':
            color = np.array([srgb_to_linear(color[0]), srgb_to_linear(color[1]), srgb_to_linear(color[2]), color[3]], dtype=np.float32)
        out[vertex] = color
    return out, 'attribute'


def encode_color_bytes(colors, encoding):
    """SceneGltfBuilder.WriteColor (lines 756-774): MathF.Round (to even) times the integer maximum."""
    if encoding == 'UnsignedByteNormalized':
        return np.rint(colors.astype(np.float32) * np.float32(255)).astype(np.uint8)
    if encoding == 'UnsignedShortNormalized':
        return np.rint(colors.astype(np.float32) * np.float32(65535)).astype(np.uint16)
    return colors.astype(np.float32)


def absolute_morph_deltas(base_positions, absolute_positions):
    """ModelGltfGeometry.LowerMorphs lines 461-462 at 591d083: delta = (float)((double)position - basis) per component."""
    return (np.asarray(absolute_positions, dtype=np.float64) - np.asarray(base_positions, dtype=np.float64)).astype(np.float32)


def reconstruct_normal_z(rgba, positive_z):
    """ModelGltfImages.ReconstructNormalZ (lines 360-376). Returns (pixels with B replaced, observed max error)."""
    out = rgba.copy()
    x = 2 * (rgba[:, :, 0].astype(np.float64) / 255.0) - 1
    y = 2 * (rgba[:, :, 1].astype(np.float64) / 255.0) - 1
    z = np.sqrt(np.maximum(0, 1 - x * x - y * y))
    normalized = ((z if positive_z else -z) + 1) / 2
    scaled = normalized * 255
    rounded = np.sign(scaled) * np.floor(np.abs(scaled) + 0.5)  # MidpointRounding.AwayFromZero
    quantized = np.clip(rounded, 0, 255).astype(np.uint8)
    out[:, :, 2] = quantized
    observed = float((np.abs(quantized.astype(np.float64) - scaled) / 255).max()) if scaled.size else 0.0
    return out, observed


def prepare_normal_map(rgba, green_down, companion=None, channel='Red'):
    """ModelGltfNormalMaps.Apply (lines 66-93): G inverted when the declared green is Down; alpha replaced by the
    companion's selected channel when a companion was planned; R and B unchanged."""
    out = rgba.copy()
    if green_down:
        out[:, :, 1] = 255 - rgba[:, :, 1]
    if companion is not None:
        selector = {'Red': 0, 'Green': 1, 'Blue': 2, 'Alpha': 3}
        if channel in selector:
            out[:, :, 3] = companion[:, :, selector[channel]]
        elif channel == 'Zero':
            out[:, :, 3] = 0
        elif channel == 'One':
            out[:, :, 3] = 255
        else:
            raise ValueError('companion channel %s is not admitted' % channel)
    return out


def packed_specular_layer(material):
    """The SHAPE of ModelGltfNormalCompanion.Derive (Shared 4b9b26f4 ModelGltfNormalCompanion.cs lines 38-48): the
    single Specular layer whose swizzle alpha is not Alpha, read against the material's summary normal binding.

    Returns (layer index, channel name) or (None, 'Alpha'). Whether Core's summary accepts the candidate is not
    reproduced here; ``writer_layer_plan`` re-derives the complete decision from the source layers alone, and hop B
    takes the packed decision from it (this helper remains for callers that hold a summary-shaped material)."""
    source = material.get('source')
    if not source or material.get('normalTexture') is None:
        return None, 'Alpha'
    layers = source.get('layers') or []
    specular = [i for i, layer in enumerate(layers) if layer.get('role') == 'Specular']
    if len(specular) != 1:
        return None, 'Alpha'
    layer = layers[specular[0]]
    alpha = (layer.get('swizzle') or {}).get('alpha', 'Alpha')
    if alpha == 'Alpha':
        return None, 'Alpha'
    return specular[0], alpha


# ----------------------------------------------------------------------------------------------------------------------
# Source layer programs (multi-layer material image programs), restated from Shared 4b9b26f4. Paths are relative to
# shared/Multitool.Shared/src/: Core = Slfx77.Multitool.Core/Models/, Media = Slfx77.Multitool.Media/Models/. The
# writer never lowers source layers itself; it lowers Core's ordinary summary of them (ModelGltfMaterials.PlanCore,
# Media ModelGltfMaterials.cs lines 112-114: ``summary = ModelGltfNormalCompanion.Derive(original, ...)``,
# ``candidate = summary?.Material ?? original``), so the expected bindings and factors are that summary, re-derived
# here from the dump's source layers alone. The dump's own summary fields (texture, normalTexture, specularTexture,
# emissiveTexture, factors) are never read by these functions.

LAYER_CHANNELS = ('red', 'green', 'blue', 'alpha')
TEXTURE_CHANNEL_NAMES = ('Red', 'Green', 'Blue', 'Alpha')
# Core SceneMaterialSummary.Derive (SceneMaterialSummary.cs lines 53-90): role -> (consumed RGBA mask, allowTint).
PROJECTED_ROLES = {'BaseColor': (15, True), 'Normal': (7, False), 'Specular': (8, True), 'SpecularColor': (7, True),
                   'MetallicRoughness': (6, True), 'Occlusion': (1, False), 'Transmission': (1, True), 'Glow': (7, True)}
# Lines 58-64: a Detail, Dark or Decal layer clears the base map (an ordered base-color stack).
STACK_ROLES = ('Detail', 'Dark', 'Decal')
# Lines 65-68: roles with no ordinary material field. ModelGltfMaterials.UnrepresentedLayer (Media ModelGltfMaterials.cs
# lines 325-335, Shared 8ca8c5e2 fix 2) turns the first three into Degraded rows; LightMap stays blocking.
NO_FIELD_ROLES = ('Parallax', 'Environment', 'EnvironmentMask', 'LightMap')
UNREPRESENTED_CODES = {'Environment': 'material.environment-unrepresented',
                       'EnvironmentMask': 'material.environment-mask-unrepresented',
                       'Parallax': 'material.parallax-unrepresented'}  # UnrepresentedCode, lines 340-348
# ModelGltfMaterials.SourceIssues line 266: these summary issue groups are lowered elsewhere and produce no row here.
SKIPPED_ISSUE_GROUPS = ('render-state/alpha', 'normal-green', 'lighting-model', 'glossiness')
# ModelGltfMaterials.Bindings (lines 416-426): the ordinary bindings in report order, with the summary role feeding each.
BINDING_ROLES = (('base-color', 'BaseColor'), ('normal', 'Normal'), ('metallic-roughness', 'MetallicRoughness'),
                 ('specular', 'Specular'), ('specular-color', 'SpecularColor'), ('occlusion', 'Occlusion'),
                 ('emissive', 'Glow'), ('transmission', 'Transmission'))
# ValidateOrdinary (lines 743-745): the transfer each ordinary binding is read with; specular is skipped (line 741).
SRGB_BINDINGS = ('base-color', 'specular-color', 'emissive')


def _f32_value(value):
    """A retained Float32 component as the binary64 value C# reads (SceneBlendTerm.GetComponent)."""
    with np.errstate(over='ignore', invalid='ignore'):
        return float(np.float32(value))


def _component(vector, channel):
    try:
        return _f32_value(vector[channel])
    except (TypeError, IndexError, ValueError):
        return math.nan


def layer_swizzle_identity(swizzle, channel):
    """Core SceneTextureLayerProjection.IsIdentitySwizzle (SceneTextureLayerProjection.cs lines 123-132): only the
    consumed channel's selector is inspected."""
    return (swizzle or {}).get(LAYER_CHANNELS[channel]) == TEXTURE_CHANNEL_NAMES[channel]


def _term_is(term, channel, constant, scale, selector):
    """SceneTextureLayerProjection.IsFactor (lines 141-149): exact coefficients, the selector only when the scale is
    nonzero, and alpha's SourceAlpha/DestinationAlpha spelling of the color selectors."""
    term = term or {}
    chosen = term.get('input')
    return (_component(term.get('constant'), channel) == constant and _component(term.get('scale'), channel) == scale and
            (scale == 0 or chosen == selector or
             (channel == 3 and ((selector == 'SourceColor' and chosen == 'SourceAlpha') or
                                (selector == 'DestinationColor' and chosen == 'DestinationAlpha')))))


def layer_source_participation(equation, channel):
    """SceneTextureLayerProjection.TrySourceParticipation (lines 102-117): False for replacement (S*1 + D*0), True for
    modulation (S*D + D*0, or S*0 + D*S), None for every other equation."""
    if not isinstance(equation, dict) or equation.get('operation') != 'Add':
        return None
    source, destination = equation.get('sourceFactor'), equation.get('destinationFactor')
    if _term_is(source, channel, 1, 0, 'Zero') and _term_is(destination, channel, 0, 0, 'Zero'):
        return False
    if ((_term_is(source, channel, 0, 1, 'DestinationColor') and _term_is(destination, channel, 0, 0, 'Zero')) or
            (_term_is(source, channel, 0, 0, 'Zero') and _term_is(destination, channel, 0, 1, 'SourceColor'))):
        return True
    return None


def project_layer_role(layers, role, factor, channels, allow_tint, alpha_routed_layer=None):
    """Core SceneMaterialSummaryLayers.Project (SceneMaterialSummaryLayers.cs lines 23-76) for one role.

    ``factor`` is the Float32 accumulator before sampling; ``alpha_routed_layer`` names the layer whose alpha selector
    ModelGltfNormalCompanion.Derive replaces by Alpha in its writer-local candidate (lines 50-55). Per consumed channel:
    identity selector, a recognized equation, ``before = (usesSource ? factor : 1) * constant`` (an active
    intermediate clamp, outside [0, 1], refuses), ``value = before * resultScale`` (an active final clamp refuses),
    ``(float)value`` finite, and for a data role (allowTint false) exactly 1. A second layer of the role is an issue
    on that later layer and no binding (lines 33-38).

    Returns (layer index or None, projected Float32 factor as four floats, issues as (feature key, reason) pairs)."""
    selected = None
    for index, layer in enumerate(layers):
        if layer.get('role') != role:
            continue
        if selected is not None:
            return None, list(factor), [('layers/%d' % index,
                                         'Multiple layers for this role require an ordered layer program or image baking.')]
        selected = index
    if selected is None:
        return None, list(factor), []
    layer = layers[selected]
    swizzle = dict(layer.get('swizzle') or {})
    if alpha_routed_layer == selected:
        swizzle['alpha'] = 'Alpha'
    key = 'layers/%d' % selected
    projected = list(factor)
    for channel in range(4):
        if not channels & (1 << channel):
            continue
        if not layer_swizzle_identity(swizzle, channel):
            return None, list(factor), [(key, 'Channel selection requires an explicitly derived texture or a richer material binding.')]
        equation = layer.get('alphaOp' if channel == 3 else 'colorOp') or {}
        uses_source = layer_source_participation(equation, channel)
        if uses_source is None:
            return None, list(factor), [(key, 'This layer equation is not a single sampled-channel multiplication.')]
        accumulator = factor[channel] if uses_source else 1.0
        before = accumulator * _component(layer.get('constant'), channel)
        if equation.get('clamp') and (before < 0 or before > 1):
            return None, list(factor), [(key, 'Intermediate clamping changes the sampled-channel response and requires layer lowering.')]
        value = before * _component(layer.get('resultScale'), channel)
        if layer.get('clampResult') and (value < 0 or value > 1):
            return None, list(factor), [(key, 'Final clamping changes the sampled-channel response and requires layer lowering.')]
        rounded = _f32_value(value)
        if not math.isfinite(value) or not math.isfinite(rounded):
            return None, list(factor), [(key, 'The layer multiplier exceeds the finite portable scalar domain.')]
        if not allow_tint and rounded != 1:
            return None, list(factor), [(key, 'This data-map role cannot fold encoded-channel tint into its existing material control.')]
        projected[channel] = rounded
    return selected, projected, []


def _vector(value, length, default):
    if value is None:
        return [_f32_value(v) for v in default]
    return [_f32_value(value[i]) for i in range(length)]


def _summary_projection(source, alpha_routed_layer=None):
    """The layer-dependent part of Core SceneMaterialSummary.Derive (SceneMaterialSummary.cs lines 53-95 and the factor
    domains of lines 119-146), with ``alpha_routed_layer`` as in ``project_layer_role``. Issues outside the layer
    program (alpha summary, IOR, ambient color, the clipping of specular color, metallic, roughness, transmission and
    occlusion factors) are not restated: they belong to other checks and none of them selects a binding."""
    layers = source.get('layers') or []
    issues = []
    bound = {}
    base_factor = _vector(source.get('baseColor'), 4, (1, 1, 1, 1))
    index, base, found = project_layer_role(layers, 'BaseColor', base_factor, 15, True, alpha_routed_layer)
    issues += found
    for layer_index, layer in enumerate(layers):
        role = layer.get('role')
        if role in STACK_ROLES:
            index, base = None, list(base_factor)
            issues.append(('layers/%d' % layer_index, 'The ordered base-color layer stack requires image baking or a layered material implementation.'))
        elif role in NO_FIELD_ROLES:
            issues.append(('layers/%d' % layer_index, 'This role has no equivalent ordinary material field; the original layer remains available to the writer.'))
    bound['BaseColor'] = index
    clipped = [min(max(v, 0.0), 1.0) for v in base]
    if clipped != base:  # UnitColor, lines 177-184
        issues.append(('base-color', 'The ordinary color factor clips source channels outside [0,1].'))
    index, _, found = project_layer_role(layers, 'Normal', [1.0] * 4, 7, False, alpha_routed_layer)
    issues += found
    bound['Normal'] = index
    specular_factor = _f32_value(source['specularFactor']) if source.get('specularFactor') is not None else 1.0
    index, specular, found = project_layer_role(layers, 'Specular', [specular_factor] * 4, 8, True, alpha_routed_layer)
    issues += found
    bound['Specular'] = index
    specular_value = min(max(specular[3], 0.0), 1.0)
    if specular_value != specular[3]:  # Unit, lines 187-194
        issues.append(('specular-factor', 'The ordinary factor clips a source scalar outside [0,1].'))
    specular_color = _vector(source.get('specularColor'), 3, (1, 1, 1)) + [1.0]
    index, specular_color, found = project_layer_role(layers, 'SpecularColor', specular_color, 7, True, alpha_routed_layer)
    issues += found
    bound['SpecularColor'] = index
    if [max(v, 0.0) for v in specular_color[:3]] != specular_color[:3]:  # Nonnegative, lines 197-204
        issues.append(('specular-color', 'Negative source channels have no equivalent nonnegative ordinary factor.'))
    roughness = _f32_value(source['roughnessFactor']) if source.get('roughnessFactor') is not None else 1.0
    metallic = _f32_value(source['metallicFactor']) if source.get('metallicFactor') is not None else 0.0
    index, _, found = project_layer_role(layers, 'MetallicRoughness', [1.0, roughness, metallic, 1.0], 6, True, alpha_routed_layer)
    issues += found
    bound['MetallicRoughness'] = index
    index, _, found = project_layer_role(layers, 'Occlusion', [1.0] * 4, 1, False, alpha_routed_layer)
    issues += found
    bound['Occlusion'] = index
    transmission = _f32_value(source['transmissionFactor']) if source.get('transmissionFactor') is not None else 0.0
    index, _, found = project_layer_role(layers, 'Transmission', [transmission] * 4, 1, True, alpha_routed_layer)
    issues += found
    bound['Transmission'] = index
    emissive_color = _vector(source.get('emissiveColor'), 3, (0, 0, 0)) + [1.0]
    index, emissive, found = project_layer_role(layers, 'Glow', emissive_color, 7, True, alpha_routed_layer)
    issues += found
    bound['Glow'] = index
    if index is not None and source.get('emissiveColor') is None:  # lines 91-93
        issues.append(('emissive-color', 'The source has a glow layer without a declared emission color.'))
    # Emission, lines 211-235: nonnegative color, nonnegative multiplier, MathF scale = max(1, max(r, g, b)), strength
    # (float)((double)scale * multiplier); a scale other than one (HDR) is an issue, so the writer refuses it.
    color = [max(v, 0.0) for v in emissive[:3]]
    if color != emissive[:3]:
        issues.append(('emissive-color', 'Negative source channels have no equivalent nonnegative ordinary factor.'))
    multiplier = _f32_value(source['emissiveMultiplier']) if source.get('emissiveMultiplier') is not None else 1.0
    if multiplier < 0:
        issues.append(('emissive-multiplier', 'Negative source emission has no equivalent ordinary emission strength.'))
        multiplier = 0.0
    scale = max(1.0, max(color[0], max(color[1], color[2])))
    strength = scale * multiplier
    if scale != 1:
        issues.append(('emissive-color', 'HDR emission is split between normalized RGB and strength with Float32 rounding.'))
    if strength > float(np.finfo(np.float32).max):
        issues.append(('emissive-multiplier', 'The combined emission multiplier exceeds the finite portable strength domain.'))
        strength = float(np.finfo(np.float32).max)
    factors = {'baseColor': clipped, 'specularFactor': specular_value,
               'specularColorFactor': [max(v, 0.0) for v in specular_color[:3]],
               'emissiveFactor': [_f32_value(np.float32(v) / np.float32(scale)) for v in color],
               'emissiveStrength': _f32_value(strength)}
    return {'bound': bound, 'issues': issues, 'factors': factors}


def writer_layer_plan(source):
    """What the GLB writer does with one material's source layers, re-derived from the source alone.

    1. Core's strict summary projection (``_summary_projection``).
    2. ModelGltfNormalCompanion.Derive (Media ModelGltfNormalCompanion.cs lines 29-66): when the strict summary binds a
       normal map and the material has exactly ONE Specular layer whose alpha selector is not Alpha, a candidate with
       that selector routed to Alpha is projected; it replaces the strict summary only when it binds that layer as
       specular and carries no issue on it (lines 56-61). The original selector is the packed channel.
    3. ModelGltfMaterials.SourceIssues (Media ModelGltfMaterials.cs lines 259-310): summary issues grouped by feature;
       the groups of line 266 are skipped; a ``layers/N`` group of exactly one issue on an Environment,
       EnvironmentMask or Parallax layer is a Degraded row (UnrepresentedLayer lines 325-335, UnrepresentedCode
       340-348); every other group (lines 275-277) and, in the second loop (lines 286-309), a layer of a repeated role
       or a BaseColor layer beside a Detail/Dark/Decal stack, is a blocking limitation, so the writer refuses.

    Returns a dict: ``bindings`` {binding key: layer index or None}, ``factors``, ``packed`` (layer index, channel) or
    (None, 'Alpha'), ``unrepresented`` [(layer index, role, reason code)], ``blocking`` [(feature, reason)] and
    ``issueKeys`` (every summary issue key, for the second loop's skip)."""
    layers = source.get('layers') or []
    strict = _summary_projection(source)
    chosen, packed = strict, (None, 'Alpha')
    specular = [i for i, layer in enumerate(layers) if layer.get('role') == 'Specular']
    if strict['bound']['Normal'] is not None and len(specular) == 1:
        selector = (layers[specular[0]].get('swizzle') or {}).get('alpha')
        if selector != 'Alpha':
            candidate = _summary_projection(source, alpha_routed_layer=specular[0])
            feature = 'layers/%d' % specular[0]
            if candidate['bound']['Specular'] == specular[0] and not any(key == feature for key, _ in candidate['issues']):
                chosen, packed = candidate, (specular[0], selector)
    groups = collections.OrderedDict()
    for key, reason in chosen['issues']:
        groups.setdefault(key, []).append(reason)
    blocking, unrepresented = [], []
    for key, reasons in groups.items():
        if key in SKIPPED_ISSUE_GROUPS:
            continue
        layer_index = int(key[7:]) if key.startswith('layers/') and key[7:].isdigit() else None
        role = layers[layer_index].get('role') if layer_index is not None and layer_index < len(layers) else None
        if len(reasons) == 1 and role in UNREPRESENTED_CODES:
            unrepresented.append((layer_index, role, UNREPRESENTED_CODES[role]))
        else:
            blocking.append(('material/source/' + key, ' '.join(reasons)))
    issue_keys = set(groups)
    roles = collections.Counter(layer.get('role') for layer in layers)
    stack = any(layer.get('role') in STACK_ROLES for layer in layers)
    for layer_index, layer in enumerate(layers):
        if 'layers/%d' % layer_index in issue_keys or layer_index == packed[0]:
            continue
        if roles[layer.get('role')] > 1 or (stack and layer.get('role') == 'BaseColor'):
            blocking.append(('material/source/layers/%d' % layer_index, 'material.layer-stack-unavailable'))
    bindings = {key: chosen['bound'][role] for key, role in BINDING_ROLES}
    return {'bindings': bindings, 'factors': chosen['factors'], 'packed': packed, 'unrepresented': unrepresented,
            'blocking': blocking, 'issueKeys': issue_keys}


def same_sampling(first, second):
    """ModelGltfNormalMaps.SameSampling (Media ModelGltfNormalMaps.cs lines 119-126): one packed image keeps both
    bindings only with equal sampler, effective coordinate set and transform offset/scale/rotation (null = identity)."""
    def transform(binding):
        value = binding.get('transform') or {}
        return ([_f32_value(v) for v in (value.get('offset') or (0, 0))], [_f32_value(v) for v in (value.get('scale') or (1, 1))],
                _f32_value(value.get('rotation') or 0))
    return (first.get('samplerIndex') == second.get('samplerIndex') and
            first.get('effectiveTextureCoordinateSet') == second.get('effectiveTextureCoordinateSet') and
            transform(first) == transform(second))


def image_color_space(image):
    """The declared source transfer of an image (its descriptor's colorSpace), or None for a legacy image."""
    if getattr(image, 'source', None) is None:
        return None
    return ((image.source or {}).get('descriptor') or {}).get('colorSpace') or 'Unknown'


def expected_material_rows(source, layer_plan, binding_map, images):
    """The image-program rows ModelGltfMaterials.PlanCore and the normal-map plan emit for one admitted material, and
    the content-dependent refusals, given the source bindings ``binding_map`` {binding key: binding dict or None}.

    * OmitUnresolved (lines 387-411; owner ruling D-2 of 2026-10-14, Shared patch
      TestOutput/phasef-d2-dropped-row-20261014): every binding whose in-domain image is unresolved
      (``image_unresolved``) is omitted with ``material/bindings/<key>`` Dropped ``material.unresolved-image-omitted``,
      a packed companion's normal and specular included. A packed companion whose normal image is unresolved while its
      own in-domain image exists (OrphanedCompanion) has no carrier: its binding is omitted too, ``material/bindings/
      specular`` Dropped ``material.companion-carrier-unresolved`` naming the companion image. The former refusal
      ``material.unresolved-companion-unavailable`` is gone.
    * SourceIssues: Degraded unrepresented rows (``material/source/layers/N``), then per layer outside the issue keys:
      the packed layer ``material.companion-layer-omitted`` Dropped when its companion is orphaned, else
      ``material.scalar-channel-routed`` Converted while its own image exists (lines 291-294); a layer whose image is
      omitted ``material.unresolved-layer-omitted`` Dropped (lines 299-305), the packed layer's included; otherwise
      ``material.layer-projected`` Converted.
    * ValidateOrdinary (lines 726-755) on the portable material (omitted bindings absent): ``material/transfer/<key>``
      Degraded ``material.texture-transfer-unknown`` for an Unknown source transfer, a declared transfer other than the
      binding's (Srgb for base-color, specular-color, emissive; Linear otherwise; specular skipped) refuses; an unlit
      material keeping a lighting map refuses (lines 706-711).
    * ModelGltfNormalMaps.Plan (lines 27-54) when the portable material keeps a normal binding: ``normal-map/green``
      (GreenRow lines 160-175: Unknown provenance or no declaration Degraded green-unknown, Down Converted
      green-inverted, else Exact green-preserved) and, for a packed companion, ``normal-map/specular-alpha`` resolved
      to Converted ``normal-map.scalar-packed`` (ModelGltfNormalMaps.Apply lines 106-110), different sampling refusing.

    Returns (rows as sorted (featureId, outcome, reasonCode, image index or None) tuples, omitted image set,
    refusals as (feature, reason) pairs, portable {binding key: the binding the output material keeps, or None})."""
    layers = source.get('layers') or []
    packed_layer = layer_plan['packed'][0]
    refusals = []

    def unresolved(binding):
        index = (binding or {}).get('imageIndex')
        return binding is not None and type(index) is int and 0 <= index < len(images) and image_unresolved(images[index])

    rows = []
    omitted = set()
    orphaned = orphaned_companion(packed_layer, binding_map, images)
    for key, _ in BINDING_ROLES:
        binding = binding_map.get(key)
        if binding is None or not unresolved(binding):
            continue
        omitted.add(binding['imageIndex'])
        rows.append(('material/bindings/' + key, 'Dropped', 'material.unresolved-image-omitted', binding['imageIndex']))
    if orphaned:
        rows.append(('material/bindings/specular', 'Dropped', 'material.companion-carrier-unresolved',
                     binding_map['specular']['imageIndex']))
    for layer_index, role, code in layer_plan['unrepresented']:
        rows.append(('material/source/layers/%d' % layer_index, 'Degraded', code,
                     (layers[layer_index].get('binding') or {}).get('imageIndex')))
    for layer_index, layer in enumerate(layers):
        if 'layers/%d' % layer_index in layer_plan['issueKeys']:
            continue
        image = (layer.get('binding') or {}).get('imageIndex')
        if layer_index == packed_layer and orphaned:
            rows.append(('material/source/layers/%d' % layer_index, 'Dropped', 'material.companion-layer-omitted', image))
        elif layer_index == packed_layer and image not in omitted:
            rows.append(('material/source/layers/%d' % layer_index, 'Converted', 'material.scalar-channel-routed', None))
        elif image in omitted:
            rows.append(('material/source/layers/%d' % layer_index, 'Dropped', 'material.unresolved-layer-omitted', image))
        else:
            rows.append(('material/source/layers/%d' % layer_index, 'Converted', 'material.layer-projected', None))
    portable = {key: (None if binding is None or binding['imageIndex'] in omitted or (orphaned and key == 'specular')
                      else binding)
                for key, binding in binding_map.items()}
    if source.get('unlit') and any(portable.get(key) is not None for key, _ in BINDING_ROLES if key != 'base-color'):
        refusals.append(('material/unlit-inputs', 'material.unlit-folding-unavailable'))
    for key, _ in BINDING_ROLES:
        binding = portable.get(key)
        if binding is None or key == 'specular':
            continue
        index = binding.get('imageIndex')
        if type(index) is not int or not 0 <= index < len(images):
            refusals.append(('material/bindings/' + key, 'material.binding-outside-source'))
            continue
        declared = image_color_space(images[index])
        if declared is None:
            continue
        expected = 'Srgb' if key in SRGB_BINDINGS else 'Linear'
        if declared == 'Unknown':
            rows.append(('material/transfer/' + key, 'Degraded', 'material.texture-transfer-unknown', None))
        elif declared != expected:
            refusals.append(('material/transfer/' + key, 'material.texture-transfer-unimplemented'))
    if portable.get('normal') is not None:
        green = source.get('normalGreen')
        known = isinstance(green, dict) and green.get('provenance') not in (None, 'Unknown')
        down = isinstance(green, dict) and green.get('green') == 'Down'
        rows.append(('normal-map/green',) + (('Degraded', 'normal-map.green-unknown') if not known else
                                             ('Converted', 'normal-map.green-inverted') if down else
                                             ('Exact', 'normal-map.green-preserved')) + (None,))
        if packed_layer is not None and portable.get('specular') is not None:
            if same_sampling(portable['normal'], portable['specular']):
                rows.append(('normal-map/specular-alpha', 'Converted', 'normal-map.scalar-packed', None))
            else:
                refusals.append(('normal-map/specular-alpha', 'normal-map.incompatible-sampling'))
    return (sorted(rows, key=lambda row: (row[0], row[1], row[2], -1 if row[3] is None else row[3])), omitted, refusals,
            portable)


def orphaned_companion(packed_layer, binding_map, images):
    """ModelGltfMaterials.OrphanedCompanion (Shared D-2 patch, TestOutput/phasef-d2-dropped-row-20261014): a packed
    companion (``packed_layer`` not None) whose normal binding's in-domain image is unresolved while the companion's
    own specular binding names an in-domain image that exists. glTF's specular texture reads alpha and only normal
    preparation routes the companion's declared channel there, so the writer omits the binding (Dropped
    ``material.companion-carrier-unresolved``) instead of binding the companion directly."""
    normal, companion = binding_map.get('normal'), binding_map.get('specular')
    index = (companion or {}).get('imageIndex')
    return (packed_layer is not None and binding_unresolved(images, normal) and companion is not None and
            type(index) is int and 0 <= index < len(images) and not image_unresolved(images[index]))


def packing_applied(packed, portable):
    """The packed companion the writer actually packs (ModelGltfMaterials.PlanCore: ModelGltfNormalMaps.Plan receives
    the portable specular binding only for a packed layer, and only a kept normal binding is planned): ``packed``
    unchanged when the portable material keeps both the normal and the specular binding, else (None, 'Alpha'), the
    normal map written alone or not at all (owner ruling D-2: a missing image of the pair is Dropped, never refused)."""
    if packed[0] is not None and portable.get('normal') is not None and portable.get('specular') is not None:
        return packed
    return None, 'Alpha'


def normal_requires_pixel_changes(source, packed):
    """ModelGltfNormalMapPlan.RequiresPixelChanges (Media ModelGltfNormalMapPlan.cs line 54): green Down or a packed
    companion. Otherwise the normal binding keeps its source image (ModelGltfImageWorkspace.AddPreparedNormal lines
    171-172); with it, the writer appends one prepared PNG per material (lines 181-194)."""
    green = source.get('normalGreen')
    return (isinstance(green, dict) and green.get('green') == 'Down') or packed[0] is not None


def summary_double_sided(material):
    """SceneMaterialSummary.Derive (Core, lines 99-100): the candidate's DoubleSided when the material has source form,
    ``cull == None || (cull is null && stencil.DrawMode == Both)``; without source form the writer starts from the
    stored material (ModelGltfMaterials.PlanCore lines 53-56: ``candidate = summary?.Material ?? original``)."""
    if material.get('source') is None:
        return bool(material.get('doubleSided'))
    state = material.get('renderState') or {}
    cull = state.get('cull')
    stencil = state.get('stencil') or {}
    return cull == 'None' or (cull is None and stencil.get('drawMode') == 'Both')


def blend_plan_applies(material):
    """ModelGltfBlendPlan.TryCreate (lines 16-33): the material takes the blend route (transmission or its fallback).

    True when the render state declares blend enabled, alpha test not enabled, an Add color equation whose source
    and destination terms the writer admits and which is not one of the two ordinary coverage paths; or for a
    source-free, state-free Additive material. On that route ModelGltfBlendPreparation may replace COLOR_0
    (transmission tint) or keep it (the lit fallback); which of the two the writer took is not reproduced here."""
    state = material.get('renderState')
    if material.get('source') is None and state is None:
        return material.get('alphaMode') == 'Additive'
    blend = (state or {}).get('blend') or {}
    test = (state or {}).get('alphaTest') or {}
    if not blend.get('enabled') or test.get('enabled'):
        return False
    equation = blend.get('colorEquation') or {}
    if equation.get('operation') != 'Add':
        return False

    def rgb(value, expected):
        return value is not None and all(float(value[c]) == expected for c in range(3))

    def constant(term, value):
        return rgb(term.get('constant'), value) and (rgb(term.get('scale'), 0) or term.get('input') == 'Zero')

    def source_term(term):
        if constant(term, 0):
            return 'Zero'
        if constant(term, 1):
            return 'Color'
        if not rgb(term.get('constant'), 0) or not rgb(term.get('scale'), 1):
            return None
        return {'SourceColor': 'ColorSquared', 'SourceAlpha': 'ColorTimesAlpha'}.get(term.get('input'))

    def destination_term(term):
        if constant(term, 0):
            return 'Zero'
        if constant(term, 1):
            return 'One'
        if rgb(term.get('constant'), 0) and rgb(term.get('scale'), 1) and term.get('input') == 'SourceColor':
            return 'Color'
        if rgb(term.get('constant'), 1) and rgb(term.get('scale'), -1) and term.get('input') == 'SourceAlpha':
            return 'OneMinusAlpha'
        return None

    source = source_term(equation.get('sourceFactor') or {})
    destination = destination_term(equation.get('destinationFactor') or {})
    if source is None or destination is None:
        return False
    if (source, destination) in (('Color', 'Zero'), ('ColorTimesAlpha', 'OneMinusAlpha')):
        return False
    return True


def ordinary_role(role):
    """ModelGltfDrawSelection.Ordinary (line 308): only a null, Transform or Joint role may draw its own mesh."""
    return role in (None, 'Transform', 'Joint')


def _validate_draw_nodes(nodes, mesh_count):
    """Validate the complete original role/reference domain even for suppressed or disconnected nodes."""
    for node_index, node in enumerate(nodes):
        role = node.get('role')
        if role not in (None, 'Transform', 'Joint', 'Helper', 'Marker', 'Collision', 'NoDraw'):
            raise ValueError('node %d has unknown source role %r' % (node_index, role))
        mesh = node.get('meshIndex')
        if mesh is not None and (type(mesh) is not int or not 0 <= mesh < mesh_count):
            raise ValueError('node %d mesh index %r is outside the source domain' % (node_index, mesh))


def source_render_primitives(nodes, meshes, materials):
    """Validate original declarations before reducing them to Render eligibility; no output rows are consulted.

    Missing purpose in legacy dumps means Render. Unknown purposes never mean an omitted primitive. Every later
    primitive and material reference is checked after the first Render, including meshes no node will draw.
    The input primitive objects are dump-reader records; neither source geometry nor image payloads are decoded here.
    """
    _validate_draw_nodes(nodes, len(meshes))
    render = []
    for mesh_index, mesh in enumerate(meshes):
        selected = []
        for primitive_index, primitive in enumerate(mesh['primitives']):
            purpose = primitive.purpose
            explicit_null = purpose is None and 'purpose' in getattr(primitive, 'raw', {})
            if explicit_null or purpose not in (None, 'Render', 'Collision', 'Shadow', 'Occluder', 'Helper', 'NoDraw'):
                raise ValueError('mesh %d primitive %d has unknown source purpose %r' %
                                 (mesh_index, primitive_index, purpose))
            material = primitive.material_index
            if material is not None and (type(material) is not int or not 0 <= material < len(materials)):
                raise ValueError('mesh %d primitive %d material index %r is outside the source domain' %
                                 (mesh_index, primitive_index, material))
            if purpose in (None, 'Render'):
                selected.append(primitive_index)
        render.append(selected)
    return render


def _require_all_morph_targets(variants, morph_nodes):
    """All has no exclusive-morph omission exception; retaining metadata cannot authorize a lost target."""
    for node in morph_nodes:
        if any(variant['reachable'][node] and not variant['keepMesh'][node] for variant in variants):
            raise ValueError('All disables a retained mesh with morph animation at source node %d' % node)
        if not any(variant['drawsMesh'][node] for variant in variants):
            raise ValueError('All suppresses the drawable target of source morph node %d' % node)


def layer_plan(nodes, scenes, skins, layer_sets, mesh_has_render, mode='Default', morph_nodes=()):
    """Derive selection from source declarations and the requested mode, never output fidelity rows.

    All keeps the default scenes first and then one scene set for each individual source layer. A source root
    shared between variants must admit the same child and mesh bindings; otherwise the current writer cannot
    preserve the original node/skin/animation indices and must refuse rather than combine exclusive alternatives.
    KeepMesh differences for a validated role/purpose combination with no drawable own binding are immaterial;
    child-edge equality and All morph-target requirements are unchanged. Callers derive mesh_has_render through
    source_render_primitives so an early Render cannot mask an invalid later declaration.
    """
    if mode not in ('Default', 'All'):
        raise ValueError('unsupported oracle layer selection %r' % mode)
    count = len(nodes)
    parents = [-1] * count
    _validate_draw_nodes(nodes, len(mesh_has_render))
    if any(type(value) is not bool for value in mesh_has_render):
        raise ValueError('source mesh Render eligibility requires one validated bool per mesh')
    own_eligible = [node.get('meshIndex') is not None and ordinary_role(node.get('role'))
                    and mesh_has_render[node['meshIndex']] for node in nodes]

    def index(value, label):
        if type(value) is not int or not 0 <= value < count:
            raise ValueError('%s node index %r is outside the source domain' % (label, value))
        return value

    for parent, node in enumerate(nodes):
        skin = node.get('skinIndex')
        if skin is not None and (type(skin) is not int or not 0 <= skin < len(skins)):
            raise ValueError('node %d skin index %r is outside the source domain' % (parent, skin))
        for child in node.get('children') or []:
            child = index(child, 'child')
            if parents[child] >= 0:
                raise ValueError('node %d has two parents or duplicate child edges' % child)
            parents[child] = parent
    for scene in scenes:
        for root in scene.get('rootNodeIndices') or []:
            if parents[index(root, 'scene root')] >= 0:
                raise ValueError('a scene root has a parent')
    ids = set()
    default_groups = set()
    for layer in layer_sets:
        layer_id = layer.get('id')
        if not isinstance(layer_id, str) or not layer_id or layer_id in ids:
            raise ValueError('missing or duplicate source layer ID')
        ids.add(layer_id)
        for member in layer.get('members') or []:
            index(member, 'layer member')
        group = layer.get('exclusiveGroup')
        if layer.get('defaultOn') and group:
            if group in default_groups:
                raise ValueError('two default layers occupy exclusive group %r' % group)
            default_groups.add(group)
    for skin in skins:
        for joint in skin.get('jointNodeIndices') or []:
            index(joint, 'skin joint')
        if skin.get('skeletonRootNodeIndex') is not None:
            index(skin['skeletonRootNodeIndex'], 'skeleton root')
    for node in morph_nodes:
        index(node, 'morph target')
        if nodes[node].get('meshIndex') is None:
            raise ValueError('source morph node %d has no mesh binding' % node)
    default = _default_layer_plan(nodes, scenes, skins, layer_sets, mesh_has_render)
    if mode == 'Default' or not layer_sets:
        if mode == 'All':
            _require_all_morph_targets([default], morph_nodes)
        return default

    variants = [default]
    for selected in range(len(layer_sets)):
        layers = [dict(layer, defaultOn=(i == selected)) for i, layer in enumerate(layer_sets)]
        variants.append(_default_layer_plan(nodes, scenes, skins, layers, mesh_has_render))
    _require_all_morph_targets(variants, morph_nodes)
    roots = []
    for start in range(count):
        root = start
        while parents[root] >= 0:
            root = parents[root]
        roots.append(root)
    decisions = {}
    for variant in variants:
        included = {root for scene_roots in variant['sceneRoots'] for root in scene_roots}
        for node, root in enumerate(roots):
            if root not in included:
                continue
            decision = (variant['children'][node], variant['keepMesh'][node])
            prior = decisions.get(node)
            if prior is not None and (prior[0] != decision[0] or
                                      (own_eligible[node] and prior[1] != decision[1])):
                raise ValueError('layer scenes require conflicting bindings under source root %d' % root)
            if prior is None:
                decisions[node] = decision
    children = [decisions[i][0] if i in decisions else list(node.get('children') or [])
                for i, node in enumerate(nodes)]
    keep_mesh = [decisions[i][1] if i in decisions else True for i in range(count)]
    return {
        'needed': [any(v['needed'][i] for v in variants) for i in range(count)],
        'active': [any(v['active'][i] for v in variants) for i in range(count)],
        'keepMesh': keep_mesh,
        'children': children,
        'reachable': [any(v['reachable'][i] for v in variants) for i in range(count)],
        'drawsMesh': [any(v['drawsMesh'][i] for v in variants) for i in range(count)],
        'sceneRoots': [scene_roots for v in variants for scene_roots in v['sceneRoots']],
    }


def _default_layer_plan(nodes, scenes, skins, layer_sets, mesh_has_render):
    """The static layer selection and draw selection of the GLB writer in Default mode, re-derived from
    ModelGltfLayers.Plan (lines 27-141) and ModelGltfDrawSelection.Plan (lines 83-174). The fidelity row
    ``layers.static-selection`` states the same policy: "direct overlapping memberships use any-selected inclusion;
    other nodes inherit visibility. Selected descendants retain disabled ancestors as transform-only. Unlayered base
    roots remain. Original skin joint ancestry is retained."

    Per node, in the writer's order:
      1. ``declared``: the node is a member of any layer set (ValidateLayers, lines 257-262).
      2. ``active``: a member of a selected layer (Default mode selects every defaultOn layer, SelectLayers line 290,
         lines 64-69); an undeclared node inherits its parent's value, an undeclared root is active (line 73).
      3. ``needed``: active, or an ancestor-or-self of a skin joint or skeleton root (RequiredJointAncestors,
         lines 303-330; line 74), then propagated to every ancestor (lines 76-81).
      4. A scene keeps only its needed roots (lines 87-95); a node whose root no scene keeps gets no decision
         (line 103: globalNeeded stays false).
      5. A needed node keeps only its needed children (lines 126-135); any other node keeps every child.
         KeepMesh = not needed or active (line 136): a disabled ancestor survives as transform-only.
      6. Draw selection: a node is reachable when the kept scene roots reach it through the kept child edges
         (ReachableNodes, lines 181-208); it draws its mesh when reachable, KeepMesh, its role is ordinary, and the mesh
         has at least one Render-purpose primitive (lines 99-102, 115, 123, 150-151). ModelGltfLowering.Nodes
         (lines 224-226) then emits the mesh, the skin and the morph weights only for a drawing node, and
         SceneGltfBuilder (line 141) writes ``children`` only when there are any.

    ``nodes``/``scenes``/``skins``/``layer_sets`` are the dump's lists; ``mesh_has_render`` one bool per dump mesh.
    Returns a dict of per-node lists (``needed``, ``active``, ``keepMesh``, ``children``, ``reachable``, ``drawsMesh``)
    and ``sceneRoots``, the kept roots of every scene. Raises ValueError on a hierarchy the writer refuses."""
    count = len(nodes)
    parents = [-1] * count
    for index, node in enumerate(nodes):
        for child in node.get('children') or []:
            if parents[child] >= 0:
                raise ValueError('node %d has two parents' % child)
            parents[child] = index
    order = [index for index in range(count) if parents[index] < 0]
    roots = {index: index for index in order}
    head = 0
    while head < len(order):
        for child in nodes[order[head]].get('children') or []:
            roots[child] = roots[order[head]]
            order.append(child)
        head += 1
    if len(order) != count:
        raise ValueError('cyclic hierarchy')
    declared = [False] * count
    active = [False] * count
    for layer in layer_sets or []:
        for member in layer.get('members') or []:
            declared[member] = True
            if layer.get('defaultOn'):
                active[member] = True
    required = [False] * count
    for skin in skins or []:
        starts = list(skin.get('jointNodeIndices') or [])
        if skin.get('skeletonRootNodeIndex') is not None:
            starts.append(skin['skeletonRootNodeIndex'])
        for start in starts:
            node = start
            while node >= 0 and not required[node]:
                required[node] = True
                node = parents[node]
    needed = [False] * count
    for node in order:
        if not declared[node]:
            active[node] = parents[node] < 0 or active[parents[node]]
        needed[node] = active[node] or required[node]
    for node in reversed(order):
        if needed[node] and parents[node] >= 0:
            needed[parents[node]] = True
    scene_roots = []
    included_roots = set()
    for scene in scenes or []:
        kept = [root for root in scene.get('rootNodeIndices') or [] if needed[root]]
        scene_roots.append(kept)
        included_roots.update(kept)
    global_needed = [needed[node] and roots[node] in included_roots for node in range(count)]
    global_active = [active[node] and roots[node] in included_roots for node in range(count)]
    children = []
    keep_mesh = []
    for index, node in enumerate(nodes):
        source = list(node.get('children') or [])
        children.append([child for child in source if global_needed[child]] if global_needed[index] else source)
        keep_mesh.append(not global_needed[index] or global_active[index])
    reachable = [False] * count
    queue = []
    for kept in scene_roots:
        for root in kept:
            if not reachable[root]:
                reachable[root] = True
                queue.append(root)
    while queue:
        node = queue.pop(0)
        for child in children[node]:
            if not reachable[child]:
                reachable[child] = True
                queue.append(child)
    draws = []
    for index, node in enumerate(nodes):
        mesh = node.get('meshIndex')
        draws.append(mesh is not None and reachable[index] and keep_mesh[index] and ordinary_role(node.get('role'))
                     and bool(mesh_has_render[mesh]))
    return {'needed': needed, 'active': active, 'keepMesh': keep_mesh, 'children': children, 'reachable': reachable,
            'drawsMesh': draws, 'sceneRoots': scene_roots}


def expected_double_sided(material):
    """ModelGltfMaterials.Raster (lines 302-344): cull None -> doubleSided, stencil Both -> doubleSided, applied to
    the starting value of ``summary_double_sided``."""
    value = summary_double_sided(material)
    state = material.get('renderState') or {}
    cull = state.get('cull')
    if cull in ('None', 'Back'):
        value = cull == 'None'
    stencil = state.get('stencil')
    if stencil and stencil.get('drawMode') in ('Both', 'CounterClockwise'):
        if stencil['drawMode'] == 'CounterClockwise' and state.get('frontFace') == 'Clockwise':
            return value  # blocked by the writer; not reproduced
        value = stencil['drawMode'] == 'Both'
    return value

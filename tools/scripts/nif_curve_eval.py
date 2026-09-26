# SPDX-License-Identifier: 0BSD
"""Independent curve evaluator for cut-1b hop A8-sample (docs/design/cut1b-nif-animation-reader-plan-20260925.md,
section 3).

Usage:
    python nif_curve_eval.py <input.json> <output.json>

The input (schema ``nif-curve-eval/1``) is written by the C# test NifAnimationA8SampleOracleTests: for one manifest
file, every keyed transform or Euler track of the reader's document, its curve payload exactly as the document holds it
(float bits), and the poses Shared's ScenePoseEvaluator produced at sampled times (the track-local time after the
document's clip and track clocks, and the observed translation, scale or local rotation matrix of the track's node in a
document that holds that track alone). This script evaluates each curve again, with plain Python and numpy and no BMT or
Shared code, and compares:

* Hermite: the cubic Hermite on the normalized segment, tangents as stored ([incoming, value, outgoing]), no time
  scaling.
* TBC: Kochanek-Bartels interior tangents (the engine's CalculateDVals, RE-19: ((1+C)h(1-B))fwd + ((1-C)h(1+B))bwd for
  the incoming and ((1-C)h(1-B))fwd + ((1+C)h(1+B))bwd for the outgoing, h = (1-T)/2, times 2*pre/(pre+next) and
  2*next/(pre+next)), each rounded to Float32; the document's boundary tangents at the ends.
* B-spline: open-uniform clamped Cox-de Boor (explicit knot vector, the standard triangular basis recursion), compact
  controls decoded in Float32 as bias + (s / 32767) * multiplier.
* Linear and CONST: interpolation and hold; quaternion LINEAR through RE-17's counter-warped nlerp in Float32, then a
  double normalization; Squad through RE-24 in Float32 with the PC FastNormalize at each nested interpolation.
* Euler: the three axis curves composed as qZ * qY * qX.

Tolerance: a scalar component must lie within 4 units in the last place (Float32) of the largest key, tangent or control
magnitude of its segment; a rotation within ROTATION_TOLERANCE_DEGREES (the angle between the two rotations, measured on
the observed local matrix). Controls, evaluated in the same run and reported beside the oracle: a B-spline evaluated with
an unclamped uniform knot vector, a TBC with continuity and bias exchanged (component curves, and Squad inner points
recomputed through RE-24 from the keys and the stored T, C, B the input carries), and a Hermite with the incoming and
outgoing tangents exchanged. Each is reported as the worst ratio of its deviation to the tolerance.

The output (schema ``nif-curve-eval-result/1``) lists every track's worst ratio, the worst deviation of the file and
each control's worst ratio. The exit status is 0 whenever the evaluation ran (the caller asserts on the ratios), 2 for
a usage or input error and 3 when numpy is missing.
"""

import bisect
import json
import math
import struct
import sys

try:
    import numpy as np
except ImportError:  # pragma: no cover - reported to the caller
    sys.stderr.write('numpy is required\n')
    sys.exit(3)

SCHEMA_IN = 'nif-curve-eval/1'
SCHEMA_OUT = 'nif-curve-eval-result/1'
SCALAR_ULPS = 4
ROTATION_TOLERANCE_DEGREES = 2e-4
# The ratio reported for a track the evaluator could not evaluate (JSON has no infinity).
ERROR_RATIO = 1e300
F32 = np.float32

# RE-17 counter-warp constants (Float32).
ATTEN = F32(0.8227969)
SLOPE = F32(0.5854922)
# RE-17 / RE-24 PC FastNormalize constants, as Shared's Squad sampler states them.
FN_N = F32(0.9590659737586975)
FN_F = F32(-0.5325155854225159)
FN_A = F32(1.0214351415634155)
FN_T1 = F32(0.9152119755744934)
FN_T2 = F32(0.6521196961402893)
# RE-24 constants.
PI_F = struct.unpack('<f', struct.pack('<I', 0x40490FDB))[0]
EPS_F = struct.unpack('<f', struct.pack('<I', 0x3A83126F))[0]


def f32(bits):
    """The Float32 value of a uint bit pattern, as a numpy float32."""
    return F32(struct.unpack('<f', struct.pack('<I', bits & 0xFFFFFFFF))[0])


def ulp32(magnitude):
    return float(np.spacing(F32(abs(magnitude)))) if magnitude != 0 else float(np.spacing(F32(0)))


# ----------------------------------------------------------------------------------------------------------- curves
class Curve:
    """One document curve: times, key-major values (triples for Hermite), TBC parameters and endpoints, or a spline."""

    def __init__(self, node):
        self.interpolation = node['interpolation']
        self.width = node['width']
        self.state = node.get('state', 'Keyed')
        self.static = [f32(b) for b in node.get('static') or []]
        self.times = [f32(b) for b in node.get('times') or []]
        self.time_list = [float(x) for x in self.times]
        self.values = [f32(b) for b in node.get('values') or []]
        tbc = node.get('tbc')
        self.tbc = None if tbc is None else [(f32(tbc[i]), f32(tbc[i + 1]), f32(tbc[i + 2])) for i in
                                             range(0, len(tbc), 3)]
        self.start_outgoing = [f32(b) for b in node.get('startOutgoing') or []]
        self.end_incoming = [f32(b) for b in node.get('endIncoming') or []]
        self.spline = node.get('spline')
        self.squad_tbc = node.get('squadTbc')
        if self.spline is not None:
            s = self.spline
            self.degree = s['degree']
            self.count = s['count']
            self.start = f32(s['start'])
            self.stop = f32(s['stop'])
            if s['quantized']:
                bias = f32(s['bias'])
                multiplier = f32(s['multiplier'])
                self.controls = [F32(bias + (F32(v) / F32(32767.0)) * multiplier) for v in s['shorts']]
            else:
                self.controls = [f32(b) for b in s['floats']]

    def key_value(self, key, component):
        if self.interpolation in ('Hermite', 'GamebryoSquad'):
            stride = self.width * 3
            return self.values[key * stride + self.width + component]
        return self.values[key * self.width + component]

    def hermite_parts(self, key, component, swap=False):
        stride = self.width * 3
        incoming = self.values[key * stride + component]
        outgoing = self.values[key * stride + 2 * self.width + component]
        return (outgoing, incoming) if swap else (incoming, outgoing)


def upper_bound(curve, t):
    """The first key strictly later than t (Shared's segment rule for component and LINEAR curves)."""
    return bisect.bisect_right(curve.time_list, float(t))


def kb_tangents(curve, key, component, swap_cb=False):
    """RE-19 CalculateDVals at an interior key, in double, each tangent rounded to Float32: (incoming, outgoing)."""
    t0 = float(curve.times[key - 1])
    t1 = float(curve.times[key])
    t2 = float(curve.times[key + 1])
    tension, continuity, bias = (float(x) for x in curve.tbc[key])
    if swap_cb:
        continuity, bias = bias, continuity
    v_prev = float(curve.key_value(key - 1, component))
    v = float(curve.key_value(key, component))
    v_next = float(curve.key_value(key + 1, component))
    bwd = v - v_prev
    fwd = v_next - v
    h = (1.0 - tension) * 0.5
    incoming_raw = ((1.0 + continuity) * h * (1.0 - bias)) * fwd + ((1.0 - continuity) * h * (1.0 + bias)) * bwd
    outgoing_raw = ((1.0 - continuity) * h * (1.0 - bias)) * fwd + ((1.0 + continuity) * h * (1.0 + bias)) * bwd
    pre = t1 - t0
    nxt = t2 - t1
    return F32(incoming_raw * (2.0 * pre / (pre + nxt))), F32(outgoing_raw * (2.0 * nxt / (pre + nxt)))


def tbc_outgoing(curve, key, component, swap_cb):
    if key == 0:
        return curve.start_outgoing[component]
    return kb_tangents(curve, key, component, swap_cb)[1]


def tbc_incoming(curve, key, component, swap_cb):
    if key == len(curve.times) - 1:
        return curve.end_incoming[component]
    return kb_tangents(curve, key, component, swap_cb)[0]


def hermite(p0, m0, p1, m1, amount):
    squared = amount * amount
    cubed = squared * amount
    return ((2 * cubed - 3 * squared + 1) * p0 + (cubed - 2 * squared + amount) * m0
            + (-2 * cubed + 3 * squared) * p1 + (cubed - squared) * m1)


def sample_components(curve, t, variant=None):
    """A component curve at t: (Float32 values, the largest key/tangent/control magnitude of the segment)."""
    if curve.state == 'Constant':
        return [F32(x) for x in curve.static], max(abs(float(x)) for x in curve.static)
    if curve.spline is not None:
        return sample_spline(curve, t, variant == 'bsplineUnclamped')
    n = len(curve.times)
    upper = upper_bound(curve, t)
    lower = max(0, upper - 1)
    width = curve.width
    if upper == 0 or upper == n or curve.interpolation == 'Step':
        values = [curve.key_value(lower, c) for c in range(width)]
        return values, max(abs(float(v)) for v in values)
    amount = (float(t) - float(curve.times[lower])) / (float(curve.times[upper]) - float(curve.times[lower]))
    out = []
    magnitude = 0.0
    for c in range(width):
        p0 = curve.key_value(lower, c)
        p1 = curve.key_value(upper, c)
        magnitude = max(magnitude, abs(float(p0)), abs(float(p1)))
        if curve.interpolation == 'Linear':
            out.append(F32((1 - amount) * float(p0) + amount * float(p1)))
        elif curve.interpolation == 'Hermite':
            swap = variant == 'hermiteForwardBackwardExchanged'
            m0 = curve.hermite_parts(lower, c, swap)[1]
            m1 = curve.hermite_parts(upper, c, swap)[0]
            magnitude = max(magnitude, abs(float(m0)), abs(float(m1)))
            out.append(F32(hermite(float(p0), float(m0), float(p1), float(m1), amount)))
        elif curve.interpolation == 'Tbc':
            swap = variant == 'tbcContinuityBiasExchanged'
            m0 = tbc_outgoing(curve, lower, c, swap)
            m1 = tbc_incoming(curve, upper, c, swap)
            magnitude = max(magnitude, abs(float(m0)), abs(float(m1)))
            out.append(F32(hermite(float(p0), float(m0), float(p1), float(m1), amount)))
        else:
            raise ValueError('unsupported component interpolation ' + curve.interpolation)
    return out, magnitude


def clamped_knots(count, degree):
    interior = count - degree
    return [0.0] * (degree + 1) + [float(i) for i in range(1, interior)] + [float(interior)] * (degree + 1)


def uniform_knots(count, degree):
    return [float(i - degree) for i in range(count + degree + 1)]


def basis(knots, degree, span, u):
    """The standard triangular recursion (NURBS Book A2.2): the degree + 1 nonzero basis functions at u."""
    values = [1.0] + [0.0] * degree
    left = [0.0] * (degree + 1)
    right = [0.0] * (degree + 1)
    for j in range(1, degree + 1):
        left[j] = u - knots[span + 1 - j]
        right[j] = knots[span + j] - u
        saved = 0.0
        for r in range(j):
            temp = values[r] / (right[r + 1] + left[j - r])
            values[r] = saved + right[r + 1] * temp
            saved = left[j - r] * temp
        values[j] = saved
    return values


def find_span(knots, count, degree, u):
    if u >= knots[count]:
        return count - 1
    low = degree
    high = count
    while high - low > 1:
        middle = (low + high) // 2
        if u < knots[middle]:
            high = middle
        else:
            low = middle
    return low


def sample_spline(curve, t, unclamped=False):
    width = curve.width
    count = curve.count
    degree = curve.degree
    if float(t) <= float(curve.start) or float(t) >= float(curve.stop):
        first = 0 if float(t) <= float(curve.start) else count - 1
        values = [curve.controls[first * width + c] for c in range(width)]
        return values, max(abs(float(v)) for v in values)
    u = (float(t) - float(curve.start)) / (float(curve.stop) - float(curve.start)) * (count - degree)
    knots = uniform_knots(count, degree) if unclamped else clamped_knots(count, degree)
    span = find_span(knots, count, degree, u)
    weights = basis(knots, degree, span, u)
    out = []
    magnitude = 0.0
    for c in range(width):
        value = 0.0
        for slot in range(degree + 1):
            control = curve.controls[(span - degree + slot) * width + c]
            magnitude = max(magnitude, abs(float(control)))
            value += float(control) * weights[slot]
        out.append(F32(value))
    return out, magnitude


# ------------------------------------------------------------------------------------------------------ rotations
def normalize_double(q):
    """Shared's final orientation publication: double length, each component divided and rounded to Float32."""
    x, y, z, w = (float(c) for c in q)
    length = math.sqrt(x * x + y * y + z * z + w * w)
    return [F32(x / length), F32(y / length), F32(z / length), F32(w / length)]


def counter_warp(amount, correction):
    return amount * (correction + (F32(1) + (correction * amount) * ((amount + amount) - F32(3))))


def counter_warped_components(first, second, amount):
    """RE-17 in Float32 on X, Y, Z, W quaternions: the W, X, Y, Z dot, the counter-warp, p + t'(q - p)."""
    fx, fy, fz, fw = first
    sx, sy, sz, sw = second
    dot = ((fw * sw + fx * sx) + fy * sy) + fz * sz
    attenuation = F32(1) - ATTEN * dot
    correction = SLOPE * (attenuation * attenuation)
    warped = counter_warp(amount, correction) if amount <= F32(0.5) else F32(1) - counter_warp(F32(1) - amount,
                                                                                               correction)
    return [fx + warped * (sx - fx), fy + warped * (sy - fy), fz + warped * (sz - fz), fw + warped * (sw - fw)]


def fast_step(value):
    return ((value - FN_N) * FN_F) + FN_A


def fast_normalize_interp(first, second, amount):
    x, y, z, w = counter_warped_components(first, second, amount)
    squared = ((x * x + y * y) + z * z) + w * w
    factor = fast_step(squared)
    if not squared > FN_T1:
        factor = factor * fast_step((factor * factor) * squared)
        if not squared > FN_T2:
            factor = factor * fast_step((factor * factor) * squared)
    return [x * factor, factor * y, z * factor, factor * w]


def quaternion_part(curve, key, part):
    """Part 0 incoming, 1 key, 2 outgoing of a Squad triple, or the key of a LINEAR/CONST curve (X, Y, Z, W)."""
    if curve.interpolation == 'GamebryoSquad':
        base = key * 12 + part * 4
        return curve.values[base:base + 4]
    return curve.values[key * 4:key * 4 + 4]


def sample_rotation(curve, t, variant=None, squad_points=None):
    """A rotation curve at t as a unit X, Y, Z, W quaternion (Float32 components)."""
    if curve.spline is not None:
        values, _ = sample_spline(curve, t, variant == 'bsplineUnclamped')
        return normalize_double(values)
    if curve.state == 'Constant':
        return normalize_double(curve.static)
    n = len(curve.times)
    if curve.interpolation == 'GamebryoSquad':
        return normalize_double(sample_squad(curve, t, squad_points))
    upper = upper_bound(curve, t)
    if curve.interpolation == 'GamebryoCounterWarpedNlerp' and 0 < upper < n:
        lower = upper - 1
        amount = F32((float(t) - float(curve.times[lower])) / (float(curve.times[upper]) - float(curve.times[lower])))
        return normalize_double(counter_warped_components(quaternion_part(curve, lower, 1),
                                                          quaternion_part(curve, upper, 1), amount))
    return normalize_double(quaternion_part(curve, max(0, upper - 1), 1))


def sample_squad(curve, t, points=None):
    """Shared's GamebryoSquad sampler (RE-24, PC FastNormalize), optionally with replacement inner points."""
    times = curve.times
    n = len(times)
    key = lambda k: quaternion_part(curve, k, 1)
    incoming = (lambda k: points[0][k]) if points else (lambda k: quaternion_part(curve, k, 0))
    outgoing = (lambda k: points[1][k]) if points else (lambda k: quaternion_part(curve, k, 2))
    if n == 1 or t < times[0]:
        return key(0)
    if t > times[-1]:
        return key(n - 1)
    lower = 1
    upper = n - 1
    while lower < upper:
        middle = lower + (upper - lower) // 2
        if times[middle] < t:
            lower = middle + 1
        else:
            upper = middle
    numerator = F32(t - times[lower - 1])
    duration = F32(times[lower] - times[lower - 1])
    amount = F32(numerator / duration)
    endpoints = fast_normalize_interp(key(lower - 1), key(lower), amount)
    controls = fast_normalize_interp(outgoing(lower - 1), incoming(lower), amount)
    weight = F32(F32(F32(2) * amount) * F32(F32(1) - amount))
    return fast_normalize_interp(endpoints, controls, weight)


# RE-24 inner points (Float32, W, X, Y, Z tuples), used by the TBC exchange control on Squad curves.
def re24_mul(a, b):
    w = ((a[0] * b[0] - a[1] * b[1]) - a[2] * b[2]) - a[3] * b[3]
    x = ((a[0] * b[1] + a[1] * b[0]) + a[2] * b[3]) - a[3] * b[2]
    y = ((a[0] * b[2] + a[2] * b[0]) + a[3] * b[1]) - a[1] * b[3]
    z = ((a[0] * b[3] + a[3] * b[0]) + a[1] * b[2]) - a[2] * b[1]
    return [w, x, y, z]


def re24_conj(q):
    return [q[0], -q[1], -q[2], -q[3]]


def re24_log(q):
    if q[0] <= F32(-1):
        angle = F32(PI_F)
    elif q[0] >= F32(1):
        angle = F32(0)
    else:
        angle = F32(math.acos(float(q[0])))
    s = F32(math.sin(float(angle)))
    factor = angle / s if abs(s) >= F32(EPS_F) else F32(1)
    return [F32(0), factor * q[1], factor * q[2], factor * q[3]]


def re24_exp(v):
    angle = F32(math.sqrt(float((v[1] * v[1] + v[2] * v[2]) + v[3] * v[3])))
    c = F32(math.cos(float(angle)))
    s = F32(math.sin(float(angle)))
    factor = s / angle if abs(s) >= F32(EPS_F) else F32(1)
    return [c, factor * v[1], factor * v[2], factor * v[3]]


def re24_tbc_points(times, keys, parameters, swap_cb):
    """Incoming and outgoing inner points (X, Y, Z, W) from aligned keys (X, Y, Z, W) and per-key (T, C, B)."""
    wxyz = [[k[3], k[0], k[1], k[2]] for k in keys]
    n = len(wxyz)
    incoming = []
    outgoing = []
    for i in range(n):
        p = 0 if i == 0 else i - 1
        x = n - 1 if i == n - 1 else i + 1
        tension, continuity, bias = parameters[i]
        if swap_cb:
            continuity, bias = bias, continuity
        l1 = re24_log(re24_mul(re24_conj(wxyz[p]), wxyz[i]))
        l2 = re24_log(re24_mul(re24_conj(wxyz[i]), wxyz[x]))
        inv = F32(1) / (times[x] - times[p])
        om_t = F32(1) - tension
        om_c = F32(1) - continuity
        op_c = F32(1) + continuity
        om_b = F32(1) - bias
        op_b = F32(1) + bias
        a = (times[i] - times[p]) * inv
        a_t = a * om_t
        c1 = (a_t * op_c) * op_b
        c2 = (a_t * om_c) * om_b
        dd_half = [F32(0.5) * ((c2 * l2[k] + c1 * l1[k]) - l2[k]) for k in range(4)]
        out = re24_mul(wxyz[i], re24_exp(dd_half))
        b = (times[x] - times[i]) * inv
        b_t = b * om_t
        c3 = (b_t * om_c) * op_b
        c4 = (b_t * op_c) * om_b
        ds_half = [F32(0.5) * (l1[k] - (c4 * l2[k] + c3 * l1[k])) for k in range(4)]
        inn = re24_mul(wxyz[i], re24_exp(ds_half))
        incoming.append([inn[1], inn[2], inn[3], inn[0]])
        outgoing.append([out[1], out[2], out[3], out[0]])
    return incoming, outgoing


def euler_quaternion(axes, t, variant=None):
    angles = []
    for axis in axes:
        values, _ = sample_components(axis, t, variant)
        angles.append(float(values[0]))
    half = [a * 0.5 for a in angles]
    qx = (math.sin(half[0]), 0.0, 0.0, math.cos(half[0]))
    qy = (0.0, math.sin(half[1]), 0.0, math.cos(half[1]))
    qz = (0.0, 0.0, math.sin(half[2]), math.cos(half[2]))
    return normalize_double(hamilton(hamilton(qz, qy), qx))


def hamilton(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz)


def rotation_rows(q):
    """System.Numerics Matrix4x4.CreateFromQuaternion's upper 3x3 (row-vector convention), in double."""
    x, y, z, w = (float(c) for c in q)
    xx, yy, zz = x * x, y * y, z * z
    xy, wz, xz, wy, yz, wx = x * y, w * z, x * z, w * y, y * z, w * x
    return [[1 - 2 * (yy + zz), 2 * (xy + wz), 2 * (xz - wy)],
            [2 * (xy - wz), 1 - 2 * (zz + xx), 2 * (yz + wx)],
            [2 * (xz + wy), 2 * (yz - wx), 1 - 2 * (yy + xx)]]


def angle_degrees(expected_rows, observed_rows):
    """The rotation angle between two 3x3 rotations (robust at small angles), in degrees."""
    a = np.array(expected_rows, dtype=np.float64)
    b = np.array(observed_rows, dtype=np.float64)
    relative = a.T @ b
    skew = (relative - relative.T) * 0.5
    sine = math.sqrt(skew[2, 1] ** 2 + skew[0, 2] ** 2 + skew[1, 0] ** 2)
    cosine = (np.trace(relative) - 1.0) * 0.5
    return math.degrees(math.atan2(sine, cosine))


# ------------------------------------------------------------------------------------------------------ evaluation
VARIANTS = ('bsplineUnclamped', 'tbcContinuityBiasExchanged', 'hermiteForwardBackwardExchanged')


def variant_applies(track, variant):
    curves = [track['curve']] if track['kind'] != 'euler' else track['axes']
    for curve in curves:
        if variant == 'bsplineUnclamped' and curve.spline is not None:
            return True
        if variant == 'hermiteForwardBackwardExchanged' and curve.interpolation == 'Hermite':
            return True
        if variant == 'tbcContinuityBiasExchanged':
            if curve.interpolation == 'Tbc' and curve.tbc and any(p[1] != p[2] for p in curve.tbc):
                return True
            if curve.interpolation == 'GamebryoSquad' and curve.squad_tbc and \
                    any(curve.squad_tbc[i + 1] != curve.squad_tbc[i + 2] for i in range(0, len(curve.squad_tbc), 3)):
                return True
    return False


def squad_control_points(curve):
    """RE-24 inner points with continuity and bias exchanged, from the curve's aligned keys and stored T, C, B."""
    n = len(curve.times)
    if n < 2 or not curve.squad_tbc:
        return None
    parameters = [(f32(curve.squad_tbc[i]), f32(curve.squad_tbc[i + 1]), f32(curve.squad_tbc[i + 2]))
                  for i in range(0, len(curve.squad_tbc), 3)]
    keys = [quaternion_part(curve, k, 1) for k in range(n)]
    return re24_tbc_points(curve.times, keys, parameters, True)


def evaluate(track, sample, variant=None):
    """(ratio, absolute deviation or angle) of one sample; the ratio is deviation / tolerance."""
    kind = track['kind']
    t = f32(sample['t'])
    if kind in ('translation', 'scale'):
        values, magnitude = sample_components(track['curve'], t, variant)
        tolerance = SCALAR_ULPS * ulp32(magnitude)
        observed = sample['observed']
        deviation = max(abs(float(values[c]) - float(observed[c])) for c in range(3))
        return deviation / tolerance, deviation
    if kind == 'rotation':
        curve = track['curve']
        points = squad_control_points(curve) if (variant == 'tbcContinuityBiasExchanged' and
                                                 curve.interpolation == 'GamebryoSquad') else None
        q = sample_rotation(curve, t, variant, points)
    else:
        q = euler_quaternion(track['axes'], t, variant)
    angle = angle_degrees(rotation_rows(q), sample['observedRows'])
    return angle / ROTATION_TOLERANCE_DEGREES, angle


def load_track(node):
    track = {'id': node['id'], 'kind': node['kind']}
    if node['kind'] == 'euler':
        track['axes'] = [Curve(axis) for axis in node['axes']]
    else:
        track['curve'] = Curve(node['curve'])
    track['samples'] = [s for s in node['samples'] if s.get('observed') is not None or
                        s.get('observedRows') is not None]
    return track


def finite(node):
    """The output with every non-finite number replaced by ERROR_RATIO (JSON has no NaN or infinity)."""
    if isinstance(node, dict):
        return {key: finite(value) for key, value in node.items()}
    if isinstance(node, list):
        return [finite(value) for value in node]
    if isinstance(node, float) and not math.isfinite(node):
        return ERROR_RATIO
    if isinstance(node, np.floating):
        value = float(node)
        return value if math.isfinite(value) else ERROR_RATIO
    return node


def main(argv):
    if len(argv) != 3:
        sys.stderr.write(__doc__)
        return 2
    try:
        with open(argv[1], encoding='utf-8') as handle:
            document = json.load(handle)
    except (OSError, ValueError) as failure:
        sys.stderr.write('cannot read the input: %s\n' % failure)
        return 2
    if document.get('schema') != SCHEMA_IN:
        sys.stderr.write('unexpected input schema %r\n' % document.get('schema'))
        return 2

    results = []
    worst = {'ratio': 0.0, 'track': None, 'deviation': 0.0}
    controls = {name: {'applicableTracks': 0, 'worstRatio': 0.0, 'track': None} for name in VARIANTS}
    for node in document['tracks']:
        track = load_track(node)
        entry = {'id': track['id'], 'kind': track['kind'], 'samples': len(track['samples']), 'worstRatio': 0.0,
                 'worstDeviation': 0.0, 'worstAt': None, 'controls': {}}
        try:
            for sample in track['samples']:
                ratio, deviation = evaluate(track, sample)
                if ratio > entry['worstRatio'] or entry['worstAt'] is None:
                    entry['worstRatio'] = ratio
                    entry['worstDeviation'] = deviation
                    entry['worstAt'] = sample['t']
            for variant in VARIANTS:
                if not variant_applies(track, variant):
                    continue
                variant_worst = 0.0
                for sample in track['samples']:
                    ratio, _ = evaluate(track, sample, variant)
                    variant_worst = max(variant_worst, ratio)
                entry['controls'][variant] = variant_worst
                control = controls[variant]
                control['applicableTracks'] += 1
                if variant_worst > control['worstRatio']:
                    control['worstRatio'] = variant_worst
                    control['track'] = track['id']
        except (ValueError, ZeroDivisionError, IndexError, KeyError) as failure:
            entry['error'] = '%s: %s' % (type(failure).__name__, failure)
            entry['worstRatio'] = ERROR_RATIO
        entry['passed'] = 'error' not in entry and entry['worstRatio'] <= 1.0
        if entry['worstRatio'] > worst['ratio']:
            worst = {'ratio': entry['worstRatio'], 'track': entry['id'], 'deviation': entry['worstDeviation']}
        results.append(entry)

    output = {
        'schema': SCHEMA_OUT,
        'python': sys.version.split()[0],
        'numpy': np.__version__,
        'tolerance': {'scalarUlps': SCALAR_ULPS, 'rotationDegrees': ROTATION_TOLERANCE_DEGREES},
        'tracks': results,
        'worst': worst,
        'controls': controls,
        'failures': [entry['id'] for entry in results if not entry['passed']],
    }
    with open(argv[2], 'w', encoding='utf-8') as handle:
        json.dump(finite(output), handle, indent=1, allow_nan=False)
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))

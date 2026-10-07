# SPDX-License-Identifier: 0BSD
"""Gate-1c hop A3x oracle: the LEGACY ``classic mesh`` decomposition of one XnGine record, restated in Python.

The legacy route parses a record with its legacy object id and layout (the packed-UV unfold on corners 0 to 2 of a
Daggerfall-layout record whose object id is below 905, which a Redguard record reaches through its id of 0 or its
segment index) and decomposes it the way Daggerfall Unity's ``Arch3dFile`` / ``FaceUVTool`` do (MIT, the rule BMT's
``XnGineMeshDecomposer`` ports): a three-corner plane accumulates its second and third UV as deltas; a larger plane keeps
the corners the 0.001 rad test keeps (in the order c1 .. c(n-1), c0) and takes its UVs from a linear map fitted through
its first three accumulated UVs in the polygon's own plane (int truncation; the raw values when the fit is singular);
then every polygon is fanned (0, i, i+1). The fan is kept in that orientation here: hop A3x compares it with the
reader's triangles in the reader's frame (the proper half turn about X, which reverses no face), so whatever frame and
corner order the legacy EXPORTER writes (it swapped each triangle to (0, i+1, i) under its Y-only flip) is not part of
the comparison.

PRECISION IS PART OF THE RULE: the fit runs in System.Numerics.Vector3 float32 (int-to-float conversions, the edge
subtractions, the dot products associated (x*x + y*y) + z*z, Normalize as a division by the square root of the dot,
the determinant and the nine cofactor divisions left to right, the map evaluated (x*A + y*B) + D and truncated toward
zero). This module computes the same chain with numpy float32 scalars, op for op. The corner test is the probe's
``xngine_probe.kept_corners`` (the same float32 chain, measured against retail in slice 2).

Shares no code with BMT's C# (the reader re-implements the rule in ``XnGineUvRule``; the legacy decomposer is the test
project's A3x reference). Standard library plus numpy.
"""

import numpy as np

from xngine_probe import kept_corners

F = np.float32
CORNER_UNFOLD_COUNT = 3
PACKED_UV_LIMIT = 905


def unpack_uv(value):
    """XnGineMesh.UnpackUv, restated (the reference's UVunpack)."""
    if -14336 < value < 14336 and value != -7168:
        return value
    next_multiple = (((value - 1) >> 13) + 1) << 13
    previous = next_multiple - 8192
    multiple = previous if value - previous < next_multiple - value else next_multiple
    return value - multiple


def _vec(point):
    return [F(point[0]), F(point[1]), F(point[2])]


def _sub(a, b):
    return [F(a[0] - b[0]), F(a[1] - b[1]), F(a[2] - b[2])]


def _scale(a, s):
    return [F(a[0] * s), F(a[1] * s), F(a[2] * s)]


def _dot(a, b):
    return F(F(F(a[0] * b[0]) + F(a[1] * b[1])) + F(a[2] * b[2]))


def _normalize(a):
    length = F(np.sqrt(_dot(a, a)))
    return [F(a[0] / length), F(a[1] / length), F(a[2] / length)]


def _trunc(value):
    """C#'s (int) cast of a float32 on .NET 9 and later: truncation toward zero, saturating (NaN reads 0, a value past
    the int32 range its nearest bound), which only a degenerate fit reaches."""
    value = np.float64(value)
    if np.isnan(value):
        return 0
    if value >= 2147483647.0:
        return 2147483647
    if value <= -2147483648.0:
        return -2147483648
    return int(np.trunc(value))


def fit_uvs(points, raw):
    """XnGineMeshDecomposer.ComputeFaceUv / XnGineUvRule.Fit over one n-gon: ``points`` its corner positions (int
    triples, stored corner order), ``raw`` its (u, v) after the parse (unfolded or not). Returns the per-corner (u, v)
    ints, or None when the first edge has no length or the 3x3 system is exactly singular."""
    with np.errstate(all='ignore'):
        return _fit(points, raw)


def _fit(points, raw):
    p0, p1, p2 = _vec(points[0]), _vec(points[1]), _vec(points[2])
    axis_u = _sub(p1, p0)
    axis_v = _sub(p2, p0)
    axis_u_dot = _dot(axis_u, axis_u)
    if not axis_u_dot > 0:
        return None
    axis_v = _sub(axis_v, _scale(axis_u, F(_dot(axis_v, axis_u) / axis_u_dot)))
    axis_u = _normalize(axis_u)
    axis_v = _normalize(axis_v)
    x0, y0 = _trunc(_dot(p0, axis_u)), _trunc(_dot(p0, axis_v))
    x1, y1 = _trunc(_dot(p1, axis_u)), _trunc(_dot(p1, axis_v))
    x2, y2 = _trunc(_dot(p2, axis_u)), _trunc(_dot(p2, axis_v))
    u0, v0 = F(raw[0][0]), F(raw[0][1])
    u1, v1 = F(F(raw[1][0]) + u0), F(F(raw[1][1]) + v0)
    u2, v2 = F(F(raw[2][0]) + u1), F(F(raw[2][1]) + v1)

    def m(a, b):
        return F(F(a) * F(b))

    determinant = F(F(F(F(F(m(x0, y1) + m(y0, x2)) + m(x1, y2)) - m(y1, x2)) - m(y0, x1)) - m(x0, y2))
    if -np.finfo(np.float32).smallest_subnormal < determinant < np.finfo(np.float32).smallest_subnormal:
        return None
    xi0 = F(F(y1 - y2) / determinant)
    xi1 = F(F(-x1 + x2) / determinant)
    xi2 = F(F(m(x1, y2) - m(x2, y1)) / determinant)
    yi0 = F(F(-y0 + y2) / determinant)
    yi1 = F(F(x0 - x2) / determinant)
    yi2 = F(F(m(-x0, y2) + m(x2, y0)) / determinant)
    zi0 = F(F(y0 - y1) / determinant)
    zi1 = F(F(-x0 + x1) / determinant)
    zi2 = F(F(m(x0, y1) - m(x1, y0)) / determinant)
    ua = F(F(m(u0, xi0) + m(u1, yi0)) + m(u2, zi0))
    ub = F(F(m(u0, xi1) + m(u1, yi1)) + m(u2, zi1))
    ud = F(F(m(u0, xi2) + m(u1, yi2)) + m(u2, zi2))
    va = F(F(m(v0, xi0) + m(v1, yi0)) + m(v2, zi0))
    vb = F(F(m(v0, xi1) + m(v1, yi1)) + m(v2, zi1))
    vd = F(F(m(v0, xi2) + m(v1, yi2)) + m(v2, zi2))
    result = [(_trunc(u0), _trunc(v0)), (_trunc(u1), _trunc(v1)), (_trunc(u2), _trunc(v2))]
    for i in range(3, len(points)):
        p = _vec(points[i])
        x, y = _trunc(_dot(p, axis_u)), _trunc(_dot(p, axis_v))
        result.append((_trunc(F(F(m(x, ua) + m(y, ub)) + ud)), _trunc(F(F(m(x, va) + m(y, vb)) + vd))))
    return result


def legacy_unfolds(daggerfall_layout, legacy_object_id):
    """Whether the legacy parse applies the packed-UV unfold: a Daggerfall-layout (8-byte plane header) record whose
    legacy object id is below 905."""
    return bool(daggerfall_layout) and legacy_object_id < PACKED_UV_LIMIT


def legacy_plane(points, corners, unfold):
    """One plane as the legacy decomposer emits it. ``points`` are the corner positions (stored order), ``corners`` the
    stored (u, v) per corner, ``unfold`` the legacy parse's unfold flag. Returns None for a plane the legacy drops
    (fewer than 3 corners, or an n-gon keeping fewer than 3), else a dict: ``polygon`` (source corner per polygon
    vertex), ``uv`` (the legacy (u, v) per polygon vertex), ``triangles`` (polygon-vertex triples (0, i, i+1), the
    decomposer's fan, unswapped) and ``unfolded`` (how many stored values the legacy unfold changed)."""
    n = len(points)
    if n < 3:
        return None
    raw = [tuple(c) for c in corners]
    unfolded = 0
    if unfold:
        for q in range(min(CORNER_UNFOLD_COUNT, n)):
            u, v = unpack_uv(raw[q][0]), unpack_uv(raw[q][1])
            unfolded += (u != raw[q][0]) + (v != raw[q][1])
            raw[q] = (u, v)
    if n == 3:
        second = (raw[1][0] + raw[0][0], raw[1][1] + raw[0][1])
        third = (raw[2][0] + second[0], raw[2][1] + second[1])
        polygon, uv = [0, 1, 2], [raw[0], second, third]
    else:
        polygon = kept_corners(points)
        if len(polygon) < 3:
            return None
        fitted = fit_uvs(points, raw)
        source = fitted if fitted is not None else raw
        uv = [source[c] for c in polygon]
    triangles = [(0, i, i + 1) for i in range(1, len(polygon) - 1)]
    return {'polygon': polygon, 'uv': uv, 'triangles': triangles, 'unfolded': unfolded}


def reader_unfolded_values(planes_corners):
    """The stored corner 0-2 values the reader's unfold changes when it applies (the uv-rule row's ``unfoldedValues``,
    restated): ``planes_corners`` is every plane's stored (u, v) list."""
    count = 0
    for corners in planes_corners:
        for q in range(min(CORNER_UNFOLD_COUNT, len(corners))):
            count += (unpack_uv(corners[q][0]) != corners[q][0]) + (unpack_uv(corners[q][1]) != corners[q][1])
    return count

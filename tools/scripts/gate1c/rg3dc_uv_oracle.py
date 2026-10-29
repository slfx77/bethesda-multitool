# SPDX-License-Identifier: 0BSD
"""Independent RG-3DC R4/R5 reconstruction, not an oracle for the untraced rasterizer.

The integer builder is restated from the independent RG.EXE 0x348363 replica in
RG-3DC/verify/scripts/builder.py (verified against the original executable). Search
order and tie policy come from the pre-production design/scripts/staged_solver.py
and DESIGN.md R5. No BMT assembly, dump values, or production source is evaluated.
R5 chooses one reconstruction; neither its uniqueness nor C3c rendering is proved.
The per-file widened-estimate ceiling is the declared 2**24 search policy. Partial,
unrecovered, and basis-bail results remain explicit; they never count as exact fits.
"""

import itertools
import struct

MAXIMUM_WIDENED_ESTIMATES = 1 << 24


def signed(value, bits):
    value &= (1 << bits) - 1
    return value - (1 << bits) if value & (1 << (bits - 1)) else value


def bits8_39(value):
    return signed(value >> 8, 32)


def bits16_47(value):
    return signed(value >> 16, 32)


def divide(a, b):
    a, b = signed(a, 64), signed(b, 32)
    if b == 0:
        raise ZeroDivisionError
    q = abs(a) // abs(b)
    if (a < 0) != (b < 0):
        q = -q
    if not -(1 << 31) <= q < (1 << 31):
        raise OverflowError
    return q


def basis(p0, p1, p2):
    """The original fixed-point builder, including signed wraps and divide refusal."""
    e1 = [signed(b - a, 32) for a, b in zip(p0, p1)]
    length = bits8_39(sum(x * x for x in e1))
    if length == 0:
        return None
    e2 = [signed(b - a, 32) for a, b in zip(p1, p2)]
    try:
        t = divide(sum(a * b for a, b in zip(e1, e2)) << 8, length)
        e2 = [signed(b - bits16_47(a * t), 32) for a, b in zip(e1, e2)]
        normal1 = [divide(a << 25, length) for a in e1]
        length2 = bits8_39(sum(x * x for x in e2))
        if length2 == 0:
            return None
        normal2 = [divide(b << 25, length2) for b in e2]
        return normal1, normal2, t
    except (ZeroDivisionError, OverflowError):
        return None


def gradient(frame_basis, a, b):
    e1, e2, t = frame_basis
    w = signed(b - bits16_47(a * t), 32)
    return [signed(a * x + w * y, 32) for x, y in zip(e1, e2)]


def reproduces(frame_basis, pair, stored, narrow):
    values = gradient(frame_basis, *pair)
    return ([value >> 16 for value in values] if narrow else values) == list(stored)


def candidates(frame_basis, stored, narrow, window):
    """R5 candidate order, with Python's specified double-quotient rounding."""
    if window not in (1, 8) or len(stored) != 3:
        raise ValueError('only the declared three-component windows 1 and 8 are supported')
    e1, e2, t = frame_basis
    a11, a22 = sum(x * x for x in e1), sum(x * x for x in e2)
    a12 = sum(x * y for x, y in zip(e1, e2))
    determinant = a11 * a22 - a12 * a12
    if determinant == 0:
        return []
    estimate = [value * 65536 + 32768 for value in stored] if narrow else stored
    found, seen = [], set()
    for turns in itertools.product(range(-window, window + 1), repeat=3):
        g = [estimate[c] + turns[c] * (1 << 32) for c in range(3)]
        r1, r2 = sum(x * y for x, y in zip(g, e1)), sum(x * y for x, y in zip(g, e2))
        a = round((r1 * a22 - r2 * a12) / determinant)
        w = round((r2 * a11 - r1 * a12) / determinant)
        for da, dw in itertools.product((-1, 0, 1), repeat=2):
            aa = a + da
            bb = w + dw + bits16_47(aa * t)
            pair = aa, bb
            if -32768 <= aa <= 32767 and -32768 <= bb <= 32767 and pair not in seen \
                    and reproduces(frame_basis, pair, stored, narrow):
                found.append(pair)
                seen.add(pair)
    return found


def solve_component(bases, valid, stored, narrow, remaining):
    """Return chosen pair, stage, remaining per-file work, and budget exhaustion."""
    best, seen, reached = None, set(), False
    for stage in (1, 2):
        seeds = valid[::max(1, len(valid) // 6)][:6] if stage == 1 else valid
        for frame in seeds:
            if stage == 2:
                cost = 17 ** 3
                if remaining < cost:
                    reached = True
                    break
                remaining -= cost
            for pair in candidates(bases[frame], stored[frame], narrow, 1 if stage == 1 else 8):
                if pair in seen:
                    continue
                seen.add(pair)
                score = sum(reproduces(bases[f], pair, stored[f], narrow) for f in valid)
                if best is None or score > best[0]:
                    best = score, pair
                if stage == 2 and score == len(valid):
                    break
            if stage == 2 and best is not None and best[0] == len(valid):
                break
        if best is not None and valid and best[0] == len(valid):
            return best[1], stage, remaining, reached
    return (best[1], 3, remaining, reached) if best is not None else ((0, 0), 4, remaining, reached)


def decode_corner_zero(u, v):
    packed = signed((u & 0xffff) | ((v & 0xffff) << 16), 32) >> 4
    return signed(packed, 16), signed(packed >> 16, 16)


def recover(data, parsed):
    """Recover from original input bytes; keep raw corners separately in the caller."""
    narrow = parsed['width'] == 'narrow'
    poses, frames = parsed['poses'], parsed['frame_count']
    stride, encoding = (12, '<6h') if narrow else (24, '<6i')
    remaining = MAXIMUM_WIDENED_ESTIMATES
    reached = False
    valid_by_frame, reproduced_by_frame = [0] * frames, [0] * frames
    decoded, words = [], []
    stage_counts = [0] * 5
    for plane in parsed['planes']:
        corners = list(plane['corners'])
        if plane['key'] >= 0x100 and plane['count'] >= 3:
            indices = [corner[0] for corner in corners[:3]]
            bases = [basis(*(pose[index] for index in indices)) for pose in poses]
            valid = [f for f in range(frames) if bases[f] is not None]
            values = [struct.unpack_from(encoding, data, row[2] + stride * plane['index'])
                      for row in parsed['table']]
            pairs, stages = [], []
            for component in (0, 1):
                stored = [row[component * 3:component * 3 + 3] for row in values]
                pair, stage, remaining, exhausted = solve_component(bases, valid, stored, narrow, remaining)
                pairs.append(pair)
                stages.append(stage)
                stage_counts[stage] += 1
                reached |= exhausted
            u0, v0 = decode_corner_zero(corners[0][1], corners[0][2])
            (u1, u2), (v1, v2) = pairs
            corners[:3] = [(indices[0], u0, v0), (indices[1], u1, v1), (indices[2], u2, v2)]
            hits = 0
            for f in valid:
                valid_by_frame[f] += 1
                if reproduces(bases[f], pairs[0], values[f][:3], narrow) \
                        and reproduces(bases[f], pairs[1], values[f][3:], narrow):
                    hits += 1
                    reproduced_by_frame[f] += 1
            words.append({'plane': plane['index'], 'u0': u0, 'v0': v0, 'u1': u1, 'u2': u2,
                          'v1': v1, 'v2': v2, 'uStage': stages[0], 'vStage': stages[1],
                          'validFrames': len(valid), 'reproducedFrames': hits})
        decoded.append(dict(plane, corners=corners))
    return {'planes': decoded, 'words': words, 'valid_by_frame': valid_by_frame,
            'reproduced_by_frame': reproduced_by_frame, 'stages': stage_counts,
            'budget_reached': reached, 'widened_estimates': MAXIMUM_WIDENED_ESTIMATES - remaining,
            'claim': 'R4/R5 deterministic reconstruction; C3c rasterizer use remains unverified'}

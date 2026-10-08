# SPDX-License-Identifier: 0BSD
"""Native rigid arithmetic oracle: the engine's world composition of rigid (NiAVObject) transforms, recomputed from
the source bytes, against the world transforms, skin palettes, positions and normals a GLB or Blender package
implies. Nothing here imports, links or executes writer code; the writer's rules are never restated as expectations.

The engine rule (RE-29, ``docs/formats/nif-animation-engine-behavior-20260925.md`` section "RE-29", answers 3 and 4,
confirmed by the independent verifier as Q2a to Q2d; RE-25 answer 1 for NiBillboardNode). With P the parent's world,
L the node's local, matrices row-major ``M[r][c]`` for column vectors, the stored Matrix33 entry ``file[3r + c]`` being
``R[r][c]`` and the uniform scale separate from the matrix::

    world.s       = P.s * L.s
    world.R[i][j] = (P.R[i][0]*L.R[0][j] + P.R[i][1]*L.R[1][j]) + P.R[i][2]*L.R[2][j]
    v[i]          = (P.R[i][0]*L.t[0]    + P.R[i][1]*L.t[1])    + P.R[i][2]*L.t[2]
    world.t[i]    = P.t[i] + P.s * v[i]

Without a parent, world = local. Every operation is one binary32 rounding on FNV PC (x87 precision 24) and FO3
(SSE), emulated on the shipped code 320/320 with the controls L*P 0/320 and transposed v 0/320 (RE-29 answer 4);
FNV/FO3 copy the parent's world unchanged when node flag bit 0x200 is set, and a node with a collision object hands
the whole update to the collision object's UpdateWorldData (only bhkBlendCollisionObject's was read: it calls the
same UpdateWorldLoc in its animated and keyframed states, RE-29 Q2e). The Xbox 360 VMX128 rounding is not
established, so the exact algebra, not the binary32 sequence, is what an output is compared with.

What the oracle compares, and with which bound:

* Locals, bit for bit where the output stores the engine's own values: a matrix node's linear part is
  ``float32(s * R[r][c])`` (one correctly rounded product; the stored float itself when s == 1) and its translation is
  the stored translation; a TRS node's translation and uniform scale are the stored bits (scale negated with the
  rotation when det R < 0, which is exact: (-s)(-R) = sR). A TRS rotation is a quaternion, so it can only agree with
  the stored matrix within ``trs_rotation_allowance``: ``8 E + 16 u + 2 | |q|^2 - 1 |`` per entry, where E is the stored
  matrix's own orthonormality error max|R R^T - I| and u = 2^-24. The first term covers a quaternion derived from a
  matrix that is not exactly orthonormal (first-order analysis gives about 2E; 8E leaves a factor four, and the
  self-check's sweep over every derivation branch must stay below it), the second the float32 rounding of the four
  components (each entry of R(q) is quadratic in q, so a component error of at most u|q| moves an entry by at most
  4 x 4 u), the third a quaternion that is not exactly unit (a consumer that does not normalize).
* Worlds, within a propagated bound. The reference is the exact algebra on the stored values, evaluated in float64
  with its own rounding bound (gamma_4 with u = 2^-53 per product level). The output's world is the product of its own
  float32 locals along its own parent links, also in float64 with that bound. Each local's allowance (0 for an exact
  copy, the half-ulp of a rounded s * R product, the TRS rotation allowance) is propagated down the chain:
  ``D(node) = D(parent) |L| + (|N(parent)| + D(parent)) A(node)`` (first order plus the cross term), so a deviation
  can only pass when its own place allows it. The engine's binary32 sequence is also evaluated and must stay inside
  its own gamma-bound of the exact algebra (a self-check of the bound machinery, never of the artifact).
* Skin palettes: joint world times inverse bind against the bone's engine world times its NiSkinData skin-to-bone
  transform, the inverse bind compared bit for bit with ``float32(s * R)`` and the stored translation. The
  deformation-space factor ``C = ShapeWorld * O * inverse(RootParentWorld)`` (O the NiSkinData overall transform) is
  measured; the GLB and the package omit it. The skinned draw is read (``docs/formats/fnv-skinned-draw-20261008.md``,
  investigator and independent verifier 2026-10-08, X360 MemDebug, FNV PC 1.4.0.525 and FO3 PC): a skinned shape drawn
  with a Bethesda shader is positioned as ``sum_i w_i (BoneWorld_i SkinToBone_i) v``; CalculateBoneMatrices is called
  with bWorldSpaceBones = 1 at all 12 Bethesda call sites, which skips ``kWorld * WorldToSkin``, and the vertex shader's
  SkinWorld is the identity, so neither C nor the shape's world enters (``SKINNED_RULE_VERIFIED``). C is therefore
  proved irrelevant where that draw is established (the FO3/FNV engine, a Bethesda shader property, an NiSkinPartition:
  ``native_rigid_nif.NifScene.bethesda_skinned_draw``); elsewhere a palette is proved only when C is the identity within
  its float32 storage bound, where every read path agrees. ``SKINNED_RULE_APPLIES_C`` is the refuted near miss (the
  Gamebryo default and CPU Deform paths, ``C sum_i w_i (...) v``), kept so the self-check can show that a shape with
  C != I fails under it and passes under the verified rule.
* Skinned normals, where that draw is established: the vertex shader computes ``normalize(sum_i w_i (s_i R_i) n)``
  with ``s_i R_i`` the 3x3 of ``BoneWorld_i SkinToBone_i`` (scale included, no inverse transpose; FNV PC
  ``shaderpackage019.sdp SLS2003.vso``), so the output's skinned normal is evaluated under that rule from its own
  palette, joints, weights and stored normal, and compared with the engine's from the walked bone worlds, NiSkinData and
  the stored source normal (``compare_skinned_normals``). The vertex weights are the output's own on both sides (hops B
  and C compare them with the dump; this oracle does not read the source lanes).
* NiCamera nodes: the output carries the stored local times the camera presentation basis P (an exact column
  permutation, ``hop_r.nif_camera_basis``), restated from the reverse-engineered camera axes, not from the reader.
* Positions: output world times output position against reference world times the stored source vertex (read from
  the NiGeometryData arrays by this oracle), bounded by the propagated world bound applied to |p|. Unskinned normals:
  the output direction ``normalize(inverse(M)^T n)`` (glTF) against BOTH candidate engine rules, ``normalize(M n)`` and
  ``normalize(inverse(M)^T n)``; the engine's unskinned normal rule is not read, so a direction is proved only where
  the two candidates agree within the allowance. A chain of TRS-lowered nodes qualifies (each carries 8 E in its rotation
  allowance, more than the roughly 2 E the candidates differ by); a chain through a linear-slot node (E above the TRS
  rule's 1e-5, stored bit for bit, so no allowance) generally does not, and stays unproved.

Every derivation that is not established fails with kind ``unsupported-verification`` (the gate-2 contract: an
unproved derivation fails verification instead of passing as a skipped comparison).
"""

import math

import numpy as np

from gate1a_common import Mismatch

U32 = 2.0 ** -24
U64 = 2.0 ** -53
TRS_ORTHONORMAL_TOLERANCE = 1e-5  # the cut-1a TRS rule (docs/design/cut1a-nif-reader-plan-20260924.md, "TRS rule")
IDENTITY16 = [1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0]
UNSUPPORTED = 'unsupported-verification'
# The skinned-draw rules hop R can evaluate (module notes). The verified one is the default everywhere; the other is
# the refuted near miss, selected only by the self-check to prove a shape with C != I can fail.
SKINNED_RULE_VERIFIED = 'overall-excluded'
SKINNED_RULE_APPLIES_C = 'overall-applied'
SKINNED_RULES = (SKINNED_RULE_VERIFIED, SKINNED_RULE_APPLIES_C)
DEFORMATION_FACTOR = 'deformation-factor'  # mismatch kind: the rule under test applies C and the output omits it


def gamma(n, u=U64):
    """The classical rounding bound n u / (1 - n u) for n chained operations."""
    return n * u / (1.0 - n * u)


def bits(value):
    return int(np.asarray(value, dtype=np.float32).view(np.uint32))


def next_ulp(value):
    """The float32 neighbour above ``value`` (towards +inf), for the one-ulp controls."""
    return np.nextafter(np.float32(value), np.float32(np.inf), dtype=np.float32)


# ---------------------------------------------------------------------------------------------------------------
# Engine transforms
# ---------------------------------------------------------------------------------------------------------------

class Xf:
    """One stored NiTransform (or NiSkinData skin transform) in the engine's column form: R row-major with
    ``R[r][c] = file[3r + c]``, t, and the separate uniform scale s, all float32 values exactly as stored."""

    __slots__ = ('R', 't', 's')

    def __init__(self, R, t, s):
        self.R = np.asarray(R, dtype=np.float32).reshape(3, 3).copy()
        self.t = np.asarray(t, dtype=np.float32).reshape(3).copy()
        self.s = np.float32(s)

    @classmethod
    def identity(cls):
        return cls(np.eye(3, dtype=np.float32), (0, 0, 0), 1.0)

    def column4(self):
        """The exact 4x4 column matrix [s R | t] in float64 (a product of two float32 values is exact in float64)."""
        m = np.eye(4)
        m[:3, :3] = np.float64(self.s) * self.R.astype(np.float64)
        m[:3, 3] = self.t.astype(np.float64)
        return m

    def orthonormality_error(self):
        r = self.R.astype(np.float64)
        return float(np.max(np.abs(r @ r.T - np.eye(3))))

    def determinant(self):
        return float(np.linalg.det(self.R.astype(np.float64)))

    def is_identity(self):
        return (np.array_equal(self.R, np.eye(3, dtype=np.float32)) and not self.t.any() and self.s == np.float32(1))

    def copy(self):
        return Xf(self.R, self.t, self.s)


def compose32(P, L, variant='engine'):
    """The engine's binary32 composition (RE-29 answer 4), each product and sum one float32 rounding, association as
    listed. ``variant`` selects RE-29's own controls, which must disagree with the engine: 'LP' (L*P order),
    'transposeV' (v from the transposed parent rotation), 'assoc' (a + (b + c)) and 'scaleFirst' (the scale applied to
    the translation before the rotation)."""
    PR, LR, Pt, Lt, Ps, Ls = P.R, L.R, P.t, L.t, np.float32(P.s), np.float32(L.s)
    R = np.zeros((3, 3), dtype=np.float32)
    for i in range(3):
        for j in range(3):
            if variant == 'LP':
                R[i, j] = (LR[i, 0] * PR[0, j] + LR[i, 1] * PR[1, j]) + LR[i, 2] * PR[2, j]
            elif variant == 'assoc':
                R[i, j] = PR[i, 0] * LR[0, j] + (PR[i, 1] * LR[1, j] + PR[i, 2] * LR[2, j])
            else:
                R[i, j] = (PR[i, 0] * LR[0, j] + PR[i, 1] * LR[1, j]) + PR[i, 2] * LR[2, j]
    t = np.zeros(3, dtype=np.float32)
    for i in range(3):
        if variant == 'scaleFirst':
            v = (PR[i, 0] * (Ps * Lt[0]) + PR[i, 1] * (Ps * Lt[1])) + PR[i, 2] * (Ps * Lt[2])
            t[i] = Pt[i] + v
        elif variant == 'transposeV':
            v = (PR[0, i] * Lt[0] + PR[1, i] * Lt[1]) + PR[2, i] * Lt[2]
            t[i] = Pt[i] + Ps * v
        else:
            v = (PR[i, 0] * Lt[0] + PR[i, 1] * Lt[1]) + PR[i, 2] * Lt[2]
            t[i] = Pt[i] + Ps * v
    return Xf(R, t, Ps * Ls)


def compose32_bound(P_exact4, P_err4, L):
    """A bound on |engine binary32 world - exact world| for one composition, given the exact parent world (4x4),
    the binary32 parent's error bound (4x4) and the exact local: input error propagated, plus gamma_3 on the rotation
    dot products, gamma_5 on the translation chain (three products and sums, the scale product, the final sum) and
    one rounding on the scale, all with u = 2^-24 and on magnitudes that include the parent's error."""
    L4 = L.column4()
    absL = np.abs(L4)
    PR = np.abs(P_exact4[:3, :3]) + P_err4[:3, :3]
    out = P_err4 @ absL
    rot = np.abs(L.R.astype(np.float64))
    # The rotation entries: the parent's R (without scale) times L.R; the scale then multiplies the whole block. In the
    # 4x4 form the parent's linear part already carries P.s, so bound the binary32 products on that magnitude.
    out[:3, :3] += gamma(4, U32) * (PR @ (np.abs(np.float64(L.s)) * rot))
    out[:3, 3] += gamma(5, U32) * (np.abs(P_exact4[:3, 3]) + P_err4[:3, 3] + PR @ np.abs(L.t.astype(np.float64)))
    out[3, :] = 0.0
    return out


# ---------------------------------------------------------------------------------------------------------------
# Output locals (GLB nodes and package nodes)
# ---------------------------------------------------------------------------------------------------------------

def quaternion_matrix(q):
    """The rotation of the glTF quaternion (x, y, z, w), normalized as the specification requires, in float64."""
    x, y, z, w = (float(c) for c in q)
    n = math.sqrt(x * x + y * y + z * z + w * w)
    if n == 0.0:
        return None
    x, y, z, w = x / n, y / n, z / n, w / n
    return np.array([
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def trs_rotation_allowance(E, q):
    """The per-entry allowance between R(q) and the stored rotation for a TRS-lowered node (see the module notes)."""
    x, y, z, w = (float(np.float32(c)) for c in q)
    return 8.0 * E + 16.0 * U32 + 2.0 * abs(x * x + y * y + z * z + w * w - 1.0)


class OutputLocal:
    """One output node's local transform as it is stored: 'matrix' (16 column-major floats, glTF / System.Numerics
    row-vector order) or 'trs' (translation, quaternion x y z w, scale), or the identity when nothing is stored."""

    __slots__ = ('kind', 'matrix', 'translation', 'rotation', 'scale')

    def __init__(self, kind, matrix=None, translation=None, rotation=None, scale=None):
        self.kind = kind
        self.matrix = None if matrix is None else np.asarray(matrix, dtype=np.float32).reshape(16)
        self.translation = None if translation is None else np.asarray(translation, dtype=np.float32).reshape(3)
        self.rotation = None if rotation is None else np.asarray(rotation, dtype=np.float32).reshape(4)
        self.scale = None if scale is None else np.asarray(scale, dtype=np.float32).reshape(3)

    @classmethod
    def from_glb_node(cls, node):
        if 'matrix' in node:
            return cls('matrix', matrix=[np.float32(v) for v in node['matrix']])
        if any(key in node for key in ('translation', 'rotation', 'scale')):
            return cls('trs', translation=node.get('translation', [0, 0, 0]), rotation=node.get('rotation', [0, 0, 0, 1]),
                       scale=node.get('scale', [1, 1, 1]))
        return cls('identity')

    @classmethod
    def from_package_node(cls, node, direct):
        """The Blender importer's effective local: the stored TRS unless the node is a direct-matrix node or has no TRS
        (import_model._node_local and the directMatrix selection), else ``localMatrix``."""
        trs = node.get('trs')
        if trs is not None and not direct:
            return cls('trs', translation=trs['translation'], rotation=trs['rotation'], scale=trs['scale'])
        matrix = node.get('localMatrix')
        if matrix is None:
            return cls('identity')
        return cls('matrix', matrix=[np.float32(v) for v in matrix])

    def column4(self):
        """The local in exact float64 (TRS: T R(q) S with R(q) of the normalized quaternion, float64 rounding only)."""
        if self.kind == 'identity':
            return np.eye(4)
        if self.kind == 'matrix':
            return self.matrix.astype(np.float64).reshape(4, 4).T.copy()
        m = np.eye(4)
        rq = quaternion_matrix(self.rotation)
        if rq is None:
            rq = np.full((3, 3), np.nan)
        m[:3, :3] = rq * self.scale.astype(np.float64)[None, :]
        m[:3, 3] = self.translation.astype(np.float64)
        return m


def expected_matrix_bits(native):
    """The 16 float32 values a matrix node must store for a native transform: float32(s * R[r][c]) at 4c + r, the
    stored translation at 12..14, (0, 0, 0, 1) elsewhere."""
    out = np.zeros(16, dtype=np.float32)
    s = np.float64(native.s)
    for r in range(3):
        for c in range(3):
            out[4 * c + r] = np.float32(s * np.float64(native.R[r, c]))
    out[12:15] = native.t
    out[15] = np.float32(1.0)
    return out


def local_allowance(native, local):
    """(problem or None, 4x4 allowance, data) for one output local against its native transform.

    A problem is a Mismatch the caller fails with (kind 'translation', 'scale', 'rotation', 'matrix' or 'form')."""
    data = {'form': local.kind}
    allowance = np.zeros((4, 4))
    if local.kind == 'matrix' or local.kind == 'identity':
        expected = expected_matrix_bits(native)
        stored = local.matrix if local.kind == 'matrix' else np.asarray(IDENTITY16, dtype=np.float32)
        if stored.view(np.uint32).tolist() != expected.view(np.uint32).tolist():
            index = int(np.argmax(stored.view(np.uint32) != expected.view(np.uint32)))
            return (Mismatch('local', 'matrix', 'element %d stores %r (bits %08x), the native transform gives %r (bits %08x)'
                             % (index, float(stored[index]), bits(stored[index]), float(expected[index]), bits(expected[index]))),
                    allowance, data)
        exact = native.column4()
        allowance = np.abs(expected.astype(np.float64).reshape(4, 4).T - exact)
        data['maximumRoundingOfScaledRotation'] = float(allowance.max())
        return None, allowance, data
    # TRS.
    E = native.orthonormality_error()
    det = native.determinant()
    sign = -1.0 if det < 0 else 1.0
    data['orthonormalityError'] = E
    if local.translation.view(np.uint32).tolist() != native.t.view(np.uint32).tolist():
        return (Mismatch('local', 'translation', 'stored %r, native %r' % (local.translation.tolist(), native.t.tolist())),
                allowance, data)
    want_scale = np.float32(-native.s) if sign < 0 else native.s
    if any(bits(v) != bits(want_scale) for v in local.scale):
        return (Mismatch('local', 'scale', 'stored %r, native uniform %r (det %s)' % (local.scale.tolist(), float(native.s),
                                                                                 'negative' if sign < 0 else 'positive')),
                allowance, data)
    if E > TRS_ORTHONORMAL_TOLERANCE:
        return (Mismatch('local', 'form', 'a TRS local for a stored rotation with orthonormality error %.3g above the TRS rule\'s %g; '
                         'only the stored matrix reproduces it' % (E, TRS_ORTHONORMAL_TOLERANCE)), allowance, data)
    rq = quaternion_matrix(local.rotation)
    if rq is None:
        return Mismatch('local', 'rotation', 'zero quaternion'), allowance, data
    deviation = float(np.max(np.abs(rq - sign * native.R.astype(np.float64))))
    tau = trs_rotation_allowance(E, local.rotation)
    data['rotationDeviation'] = deviation
    data['rotationAllowance'] = tau
    if not deviation <= tau:
        return (Mismatch('local', 'rotation', 'R(q) differs from the stored rotation by %.3g, allowance %.3g (E %.3g)'
                         % (deviation, tau, E)), allowance, data)
    allowance[:3, :3] = abs(float(native.s)) * tau
    return None, allowance, data


# ---------------------------------------------------------------------------------------------------------------
# Hierarchy composition
# ---------------------------------------------------------------------------------------------------------------

class Chain:
    """Composition results for one node: exact reference N with its float64 bound, the engine binary32 world with its
    bound, and (for one output) the output world G with its float64 bound and the propagated allowance D."""

    __slots__ = ('N', 'eN', 'W32', 'B32', 'G', 'eG', 'D')


def compose_reference(parent, native):
    """Exact algebra in float64 with its rounding bound; parent None for a root."""
    L4 = native.column4()
    out = Chain()
    if parent is None:
        out.N, out.eN = L4, np.zeros((4, 4))
        out.W32 = native.copy()
        out.B32 = np.zeros((4, 4))
        return out
    absL = np.abs(L4)
    out.N = parent.N @ L4
    out.eN = parent.eN @ absL + gamma(4) * ((np.abs(parent.N) + parent.eN) @ absL)
    out.W32 = compose32(parent.W32, native)
    out.B32 = compose32_bound(parent.N, parent.B32, native)
    return out


def local_float64_error(local, local4):
    """The float64 evaluation error of an output local: none for stored matrices (exact copies of float32 values), a
    gamma_16 bound for a TRS local, whose rotation is evaluated from the normalized quaternion in float64."""
    if local.kind == 'trs':
        return gamma(16) * np.abs(local4)
    return np.zeros((4, 4))


def compose_output(parent, local4, local_err4, allowance):
    """(G, eG, D): the output's world in float64 along its own parent link, its float64 bound and the propagated
    allowance. ``parent`` is the parent's Chain (with G, eG, D, N, eN set) or None for a root.

    D(node) = D(parent) (|L_out| + A) + (|N(parent)| + eN(parent)) A, an upper bound of the first-order term
    D(parent) |L_native| plus the cross terms, because |L_native| <= |L_out| + A."""
    absL = np.abs(local4)
    if parent is None:
        return local4.copy(), local_err4.copy(), allowance.copy()
    G = parent.G @ local4
    eG = (parent.eG @ (absL + local_err4) + np.abs(parent.G) @ local_err4
          + gamma(4) * ((np.abs(parent.G) + parent.eG) @ (absL + local_err4)))
    D = parent.D @ (absL + allowance) + (np.abs(parent.N) + parent.eN) @ allowance
    return G, eG, D


def world_deviation(G, eG, D, N, eN):
    """(maximum |G - N|, maximum ratio to its bound, first offending entry or None) over the 3x4 affine part."""
    diff = np.abs(G - N)[:3, :]
    bound = (eG + D + eN)[:3, :] + 1e-300
    ratio = diff / bound
    worst = float(ratio.max())
    offender = None
    if not np.all(diff <= (eG + D + eN)[:3, :]):
        r, c = np.unravel_index(int(np.argmax(diff - (eG + D + eN)[:3, :])), diff.shape)
        offender = (int(r), int(c), float(G[r, c]), float(N[r, c]), float((eG + D + eN)[r, c]))
    return float(diff.max()), worst, offender


# ---------------------------------------------------------------------------------------------------------------
# Positions and normals
# ---------------------------------------------------------------------------------------------------------------

def retained_positions(out_positions, source_positions):
    """(equal, first differing vertex or None): the output's stored positions against the source vertices, bit for
    bit (the writer copies float bits verbatim, so retention is exact or it is not retention)."""
    a = np.asarray(out_positions, dtype=np.float32)
    b = np.asarray(source_positions, dtype=np.float32)
    if a.shape != b.shape:
        return False, None
    diff = a.view(np.uint32) != b.view(np.uint32)
    if not diff.any():
        return True, None
    return False, int(np.argwhere(diff)[0][0])


def compare_positions(G, eG, D, N, eN, positions):
    """(max deviation, worst ratio, offending vertex or None) of output world points against reference world points of
    the SAME stored positions (retention is ``retained_positions``' separate check): the bound is the world bound
    applied to |p| plus the float64 evaluation of both products."""
    p = np.asarray(positions, dtype=np.float64)
    hom = np.concatenate([p, np.ones((len(p), 1))], axis=1)
    world_out = hom @ G.T
    world_ref = hom @ N.T
    absP = np.abs(hom)
    bound = absP @ (eG + D + eN).T + gamma(4) * (absP @ np.abs(G).T + absP @ np.abs(N).T)
    diff = np.abs(world_out - world_ref)[:, :3]
    bound = bound[:, :3]
    ok = diff <= bound
    ratio = diff / (bound + 1e-300)
    offender = None
    if not ok.all():
        v, c = np.unravel_index(int(np.argmax(diff - bound)), diff.shape)
        offender = (int(v), int(c), float(world_out[v, c]), float(world_ref[v, c]), float(bound[v, c]))
    return (float(diff.max()) if len(diff) else 0.0), (float(ratio.max()) if len(ratio) else 0.0), offender


def unit_rows(values):
    values = np.asarray(values, dtype=np.float64)
    length = np.sqrt(np.sum(values * values, axis=1))
    keep = length > 0
    out = np.zeros_like(values)
    out[keep] = values[keep] / length[keep, None]
    return out, keep


def retained_normals(out_normals, source_normals):
    """(maximum direction difference, count compared): the output's stored normals against the source normals as
    directions. The writer may normalize a non-unit normal (one float32 rounding per component of a float64 quotient),
    so the comparison is directional with an 8 u allowance; zero source normals are left to the zero-lane rules."""
    a, keep_a = unit_rows(out_normals)
    b, keep_b = unit_rows(source_normals)
    keep = keep_a & keep_b
    if not keep.any():
        return 0.0, 0
    return float(np.max(np.linalg.norm(a[keep] - b[keep], axis=1))), int(keep.sum())


def compare_normals(G, D, N, chain_E, normals):
    """(status, data): the output direction normalize(inverse(G3)^T n) against both candidate engine rules
    normalize(N3 n) and normalize(inverse(N3)^T n), for the same stored normals n.

    status 'pass', 'fail' (the output misses the candidates' common direction) or 'unproved' (the two candidates
    differ by more than the allowance, so the unread engine rule decides)."""
    n_out = np.asarray(normals, dtype=np.float64)
    n_src = n_out
    G3, N3 = G[:3, :3], N[:3, :3]
    try:
        G_it = np.linalg.inv(G3).T
        N_it = np.linalg.inv(N3).T
    except np.linalg.LinAlgError:
        return 'unproved', {'reason': 'singular world linear part'}
    sigma = np.linalg.svd(N3, compute_uv=False)
    if sigma[-1] <= 0:
        return 'unproved', {'reason': 'singular world linear part'}
    # Direction change caused by the propagated allowance (||delta||_2 / sigma_min, doubled for the inverse-transpose
    # path) plus the normalization of a stored normal (8 u). The non-orthonormality of the stored chain is deliberately
    # NOT an allowance: it is what separates the two candidate rules, and absorbing it would hide that ambiguity.
    delta = float(np.linalg.norm(D[:3, :3], 2))
    allowance = 2.0 * delta / sigma[-1] + 8.0 * U32 + 1e-12
    out_dir, keep_out = unit_rows(n_out @ G_it.T)
    cand_a, keep_a = unit_rows(n_src @ N3.T)
    cand_b, keep_b = unit_rows(n_src @ N_it.T)
    keep = keep_out & keep_a & keep_b
    data = {'normals': int(len(n_out)), 'zeroNormalsSkipped': int((~keep).sum()), 'allowance': allowance,
            'chainOrthonormalityError': float(chain_E)}
    if not keep.any():
        return 'pass', data
    candidates = float(np.max(np.linalg.norm(cand_a[keep] - cand_b[keep], axis=1)))
    data['candidateSpread'] = candidates
    if candidates > allowance:
        data['reason'] = ('the two candidate engine normal rules differ by %.3g, above the allowance %.3g; the engine\'s '
                          'normal transform is not read' % (candidates, allowance))
        return 'unproved', data
    miss = np.linalg.norm(out_dir[keep] - cand_b[keep], axis=1)
    data['maximumDirectionDeviation'] = float(miss.max())
    if float(miss.max()) > allowance + candidates:
        worst = int(np.argmax(miss))
        data['offender'] = int(np.nonzero(keep)[0][worst])
        return 'fail', data
    return 'pass', data


# ---------------------------------------------------------------------------------------------------------------
# Skin palettes
# ---------------------------------------------------------------------------------------------------------------

def deformation_factor_matrix(shape_world, overall, root_world):
    """C = ShapeWorld * O * inverse(RootParentWorld) in float64 (O the NiSkinData overall transform). The CPU Deform
    path and the Gamebryo default path draw C K v; the Bethesda skinned draw draws K v (module notes)."""
    return shape_world @ overall.column4() @ np.linalg.inv(root_world)


def factor_magnitude(C):
    """(translation length, rotation angle in degrees, uniform scale) of C's affine part: the scale as the cube root of
    the linear determinant, the angle of the linear part divided by it (arccos((trace - 1) / 2), clamped)."""
    linear = np.asarray(C, dtype=np.float64)[:3, :3]
    det = float(np.linalg.det(linear))
    scale = math.copysign(abs(det) ** (1.0 / 3.0), det) if det else 0.0
    rotation = linear / scale if scale else linear
    cosine = max(-1.0, min(1.0, (float(np.trace(rotation)) - 1.0) / 2.0))
    return float(np.linalg.norm(np.asarray(C, dtype=np.float64)[:3, 3])), math.degrees(math.acos(cosine)), scale


def skinned_positions(palettes, joints, weights, positions):
    """Per vertex sum_l w_l (P[j_l] (p, 1)), the skinned world position under the verified rule (float64)."""
    p = np.asarray(positions, dtype=np.float64).reshape(-1, 3)
    count = len(p)
    joints = np.asarray(joints, dtype=np.int64).reshape(count, -1)
    weights = np.asarray(weights, dtype=np.float64).reshape(count, -1)
    safe = np.where((weights != 0) & (joints >= 0) & (joints < len(palettes)), joints, 0)
    hom = np.concatenate([p, np.ones((count, 1))], axis=1)
    blended = np.einsum('vl,vlij->vij', weights, np.asarray(palettes, dtype=np.float64)[safe])
    return np.einsum('vij,vj->vi', blended, hom)[:, :3]


def compare_skinned_normals(ref_palettes, out_palettes, bounds, joints, weights, n_src, n_out, C=None):
    """(status, data): the skinned normal under the engine's read rule ``normalize(sum_i w_i (s_i R_i) n)``.

    ``ref_palettes`` (J, 4, 4) are the engine palettes ``BoneWorld_k SkinToBone_k`` (exact algebra), ``out_palettes``
    the output's ``JointWorld_k InverseBind_k`` and ``bounds`` the per-joint bound of ``|out - ref|`` the palette check
    proved; ``joints`` and ``weights`` (V, L) are the output's influences (palette slots), ``n_src`` the stored source
    normals (None when the source arrays were not read; the output's are used) and ``n_out`` the output's. ``C`` (4x4,
    the refuted 'C applied' rule only) multiplies the engine side.

    Per vertex the engine direction is ``normalize(C3 M_ref n_src)`` and the output's ``normalize(M_out n_out)``, both
    M = sum_l w_l P[j_l][:3, :3]. Allowance: ``2 (|dM|_F + |M_ref|_F |n_src - n_out|) / |M_ref n_src| + 8 u`` plus the
    float64 evaluation, dM = sum_l |w_l| bound[j_l]: a direction moves by at most twice the perturbation of the vector over
    its length. status 'pass', 'fail' (a vertex misses the engine direction, or a weighted joint lies outside the palette)
    or 'unproved' (a vertex whose allowance would exceed 2e-3: its blend sends the normal to nearly zero).
    ``maximumInverseTransposeSpread`` records, not gated, how far ``normalize(inverse(M_out)^T n_out)`` (the rule some
    glTF consumers apply to skinned normals) lies from the output's engine-rule direction."""
    n_out = np.asarray(n_out, dtype=np.float64).reshape(-1, 3)
    count = len(n_out)
    joints = np.asarray(joints, dtype=np.int64).reshape(count, -1)
    weights = np.asarray(weights, dtype=np.float64).reshape(count, -1)
    palette_count = len(ref_palettes)
    used = weights != 0
    outside = used & ((joints < 0) | (joints >= palette_count))
    data = {'normals': int(count)}
    if outside.any():
        vertex = int(np.argwhere(outside)[0][0])
        data.update({'offender': vertex, 'reason': 'vertex %d weights joint %d outside the %d-joint palette'
                     % (vertex, int(joints[vertex][outside[vertex]][0]), palette_count)})
        return 'fail', data
    safe = np.where(used, joints, 0)
    R3 = np.asarray(ref_palettes, dtype=np.float64)[:, :3, :3]
    O3 = np.asarray(out_palettes, dtype=np.float64)[:, :3, :3]
    B3 = np.asarray(bounds, dtype=np.float64)[:, :3, :3]
    M_ref = np.einsum('vl,vlij->vij', weights, R3[safe])
    M_out = np.einsum('vl,vlij->vij', weights, O3[safe])
    dM = np.einsum('vl,vlij->vij', np.abs(weights), B3[safe])
    magnitude = (np.einsum('vl,vlij->vij', np.abs(weights), np.abs(R3[safe]))
                 + np.einsum('vl,vlij->vij', np.abs(weights), np.abs(O3[safe])))
    M_eng = M_ref if C is None else np.einsum('ij,vjk->vik', np.asarray(C, dtype=np.float64)[:3, :3], M_ref)
    n_ref = n_out if n_src is None else np.asarray(n_src, dtype=np.float64).reshape(-1, 3)
    unit_out, keep_out = unit_rows(n_out)
    unit_ref, keep_ref = unit_rows(n_ref)
    keep = keep_out & keep_ref
    data['zeroNormalsSkipped'] = int((~keep).sum())
    if not keep.any():
        return 'pass', data
    eng = np.einsum('vij,vj->vi', M_eng, unit_ref)
    out = np.einsum('vij,vj->vi', M_out, unit_out)
    eng_length = np.linalg.norm(eng, axis=1)
    out_length = np.linalg.norm(out, axis=1)
    frob = lambda m: np.sqrt(np.sum(m * m, axis=(1, 2)))  # noqa: E731
    retention = np.linalg.norm(unit_ref - unit_out, axis=1)
    numerator = frob(dM) + frob(M_eng) * retention + gamma(8) * frob(magnitude)
    # A vertex whose allowance would exceed 2e-3 (its blend sends the normal to nearly zero, or the bound is too loose
    # to fix a direction) cannot be judged.
    singular = keep & ((eng_length <= 1e3 * numerator) | (out_length == 0))
    data['singularVertices'] = int(singular.sum())
    judged = keep & ~singular
    if not judged.any():
        data['reason'] = 'no vertex has a defined direction within a 2e-3 allowance'
        return 'unproved', data
    dir_eng = eng[judged] / eng_length[judged, None]
    dir_out = out[judged] / out_length[judged, None]
    deviation = np.linalg.norm(dir_out - dir_eng, axis=1)
    allowance = 2.0 * numerator[judged] / eng_length[judged] + 8.0 * U32 + 1e-12
    ratio = deviation / allowance
    data.update({'judged': int(judged.sum()), 'maximumDirectionDeviation': float(deviation.max()),
                 'maximumAllowanceRatio': float(ratio.max())})
    spread = 0.0
    determinants = np.linalg.det(M_out[judged])
    regular = np.abs(determinants) > 1e-12
    if regular.any():
        inverse_t = np.transpose(np.linalg.inv(M_out[judged][regular]), (0, 2, 1))
        it_dir, it_keep = unit_rows(np.einsum('vij,vj->vi', inverse_t, unit_out[judged][regular]))
        if it_keep.any():
            spread = float(np.max(np.linalg.norm(it_dir[it_keep] - dir_out[regular][it_keep], axis=1)))
    data['maximumInverseTransposeSpread'] = spread
    if np.any(deviation > allowance):
        worst = int(np.argmax(deviation - allowance))
        data['offender'] = int(np.nonzero(judged)[0][worst])
        data['allowance'] = float(allowance[worst])
        data['deviation'] = float(deviation[worst])
        return 'fail', data
    if singular.any():
        data['reason'] = ('%d vertices have no direction defined within a 2e-3 allowance (the blend sends the normal to '
                          'nearly zero)' % int(singular.sum()))
        return 'unproved', data
    return 'pass', data


def deformation_factor(shape_world, overall, root_world):
    """(max |C - I| linear, max |C - I| translation, allowance) for C = ShapeWorld * O * inverse(RootParentWorld), the
    factor the GLB and the package omit. The allowance is the float32 storage error of three stored transforms whose
    product should cancel: 64 u per linear entry and 64 u (1 + |t| magnitudes) per translation entry."""
    O = overall.column4()
    C = deformation_factor_matrix(shape_world, overall, root_world)
    residual = C - np.eye(4)
    scale_t = 1.0 + float(np.max(np.abs(shape_world[:3, 3]))) + float(np.max(np.abs(O[:3, 3]))) + float(np.max(np.abs(root_world[:3, 3])))
    allowance_linear = 64.0 * U32
    allowance_t = 64.0 * U32 * scale_t
    return float(np.max(np.abs(residual[:3, :3]))), float(np.max(np.abs(residual[:3, 3]))), allowance_linear, allowance_t


def expected_inverse_bind_bits(bone):
    """The 16 float32 values of one inverse bind from a NiSkinData bone's skin transform (bone = Xf): the same layout
    as a matrix node (float32(s R) linear, the stored translation)."""
    return expected_matrix_bits(bone)

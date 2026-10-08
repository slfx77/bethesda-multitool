# SPDX-License-Identifier: 0BSD
"""Hop R: the native rigid proof (``native_rigid.py`` states the engine rule and every bound).

For one sample (a gate 1a, 1c or 2 artifacts-manifest row) the hop judges each produced output on its own bytes: the
Default GLB (``glb``), the All-layer GLB (``glbAll``, gate 2) and the Blender package (``package``). The retained set
of a GLB is the one hop B's rigid-dependency guard derives (scene-reachable nodes of the requested layer selection
plus every ancestor of every joint and skeleton root of a selected skin); a package retains every node.

For a NIF document (``sourceFormat`` bmt.nif) the native side is the source file itself (``native_rigid_nif``): the
walked NiAVObject transforms composed by the engine rule, the NiSkinData transforms and the NiGeometryData arrays.
For any other format no engine composition rule is recorded, so a retained node is proved only when composition is
absent: every ancestor's local is the identity in the document AND in the output, so the world is the node's own
local in any arithmetic. Everything else is ``unsupported-verification``.

Skinned shapes (NIF): the palettes are proved per joint, and the deformation factor C = ShapeWorld O inverse(RootParent)
is classified per shape binding. C = I passes under every read path; C != I passes when the verified Bethesda skinned
draw is established for the shape (FO3/FNV file, a Bethesda shader property, an NiSkinPartition), because that draw
excludes C (``docs/formats/fnv-skinned-draw-20261008.md``), and is unproved otherwise. Where that draw is established,
the skinned normals are compared under its read rule normalize(sum w (s R) n) (``native_rigid.compare_skinned_normals``).
``run(..., skinned_rule=native_rigid.SKINNED_RULE_APPLIES_C)`` evaluates the refuted near miss instead (C applied), under
which a shape with C != I FAILS (kind ``deformation-factor``): the self-check's proof that the factor check can fail.

Rigid skin bindings (``rigidSkinBinding``, the literal scope of hop B's guard) are checked in every format: the output
must keep the node as the immediate child of its palette joint with the selected inverse bind (or the identity for
JointLocalIdentity) stored bit for bit, so the output world is exactly the palette composite the document declares;
a joint chain carrying Granny 2 frames or a native world-composition policy stays unproved (that arithmetic is not
modeled here).

Controls (each on a copy of the output's JSON or manifest, rebuilt through the same view; detected when a check fails
at the mutated node with an expected kind): one ulp added to a retained ancestor's translation, a retained node's
rotation transposed, a retained node reparented to its grandparent (a missing ancestor; the world check must also
see it when the skipped ancestor is not the identity), and a retained node's scale applied twice.
"""

import copy
import traceback

import numpy as np

import hop_b
import native_rigid as nr
from dump_reader import Dump
from gate1a_common import HopResult, Mismatch, OracleError
from glb_reader import Glb
from package_reader import Package

CONTROL_ULP = 'one ulp added to a retained ancestor translation in a copy of the output'
CONTROL_TRANSPOSE = 'retained node rotation transposed in a copy of the output'
CONTROL_MISSING = 'retained node reparented past its parent (missing ancestor) in a copy of the output'
CONTROL_SCALE = 'retained node scale applied twice in a copy of the output'
CONTROLS = (CONTROL_ULP, CONTROL_TRANSPOSE, CONTROL_MISSING, CONTROL_SCALE)
CONTROL_KINDS = {CONTROL_ULP: ('translation', 'matrix'), CONTROL_TRANSPOSE: ('rotation', 'matrix', 'form'),
                 CONTROL_MISSING: ('parent',), CONTROL_SCALE: ('scale', 'matrix')}
NIF_FORMAT = 'bmt.nif'


# -----------------------------------------------------------------------------------------------------------------
# Native side
# -----------------------------------------------------------------------------------------------------------------

def document_parents(nodes):
    parents = [-1] * len(nodes)
    for parent, node in enumerate(nodes):
        for child in node.get('children') or []:
            parents[child] = parent
    return parents


def topological(parents):
    order, seen = [], set()

    def visit(index):
        chain = []
        while index >= 0 and index not in seen:
            chain.append(index)
            index = parents[index]
        for node in reversed(chain):
            seen.add(node)
            order.append(node)

    for index in range(len(parents)):
        visit(index)
    return order


def identity_bits(values):
    return [nr.bits(v) for v in values] == [nr.bits(v) for v in nr.IDENTITY16]


def nif_camera_basis(local):
    """An NiCamera looks along its local +X with +Y up and +Z right (RE-25's notation in
    docs/formats/nif-animation-engine-behavior-20260925.md: the camera's rotation columns are f, u, r; read from
    NiCamera::GetViewerStrings, WorldToCameraMatrix and NiDX9Renderer::Do_SetCameraData in the cut-2 camera RE,
    TestOutput/cut2-nif-cameras-20261002/re/), while a glTF camera looks along local -Z with +Y up and +X right
    (glTF 2.0, section 3.10). The output camera node therefore carries R P with P taking glTF +X to +Z, +Y to +Y and
    -Z to +X: the columns (c2, c1, -c0) of the stored R, an exact permutation with one negation, translation and scale
    unchanged. This is a presentation basis of the camera node itself; an NiCamera has no children to inherit it."""
    R = local.R
    turned = np.stack([R[:, 2], R[:, 1], -R[:, 0]], axis=1).astype(np.float32)
    return nr.Xf(turned, local.t, local.s)


class Native:
    """The native side of one document. ``skinned_rule`` is the skinned-draw rule the skin checks evaluate
    (``native_rigid.SKINNED_RULE_VERIFIED`` everywhere but the self-check, which also runs the refuted
    ``SKINNED_RULE_APPLIES_C``)."""

    def __init__(self, sample, dump, skinned_rule=nr.SKINNED_RULE_VERIFIED):
        if skinned_rule not in nr.SKINNED_RULES:
            raise OracleError('unknown skinned-draw rule %r' % (skinned_rule,))
        self.skinned_rule = skinned_rule
        self.platform = sample.get('platform')
        self.dump = dump
        self.nodes = dump.nodes
        self.parents = document_parents(self.nodes)
        self.order = topological(self.parents)
        self.format = dump.source_format
        self.is_nif = self.format == NIF_FORMAT
        self.reason = {}          # node -> the first unproved reason on its chain (itself or an ancestor)
        self.local = {}           # node -> Xf (NIF only)
        self.chain = {}           # node -> native_rigid.Chain (NIF only)
        self.chain_E = {}         # node -> sum of stored orthonormality errors along the chain
        self.scene = None
        self.correspondence = None
        self.skin_claims = {}
        self.source_label = None
        self.cameras = []         # nodes whose output local is the stored local times the camera basis
        if self.is_nif:
            import native_rigid_nif as nif
            skeleton = None if nif.has_node_claims(dump.document) else nif.skeleton_source(dump.document)
            if skeleton is not None:
                container, entry, pin = skeleton
                data, self.source_label = nif.read_source_bytes({'source': container, 'entry': entry, 'sha256': pin})
                self.source_label = 'skeleton %s' % self.source_label
                self.scene = nif.NifScene(data)
                self.correspondence = nif.StructuralCorrespondence(dump.document, self.scene)
            else:
                data, self.source_label = nif.read_source_bytes(sample)
                self.scene = nif.NifScene(data)
                self.correspondence = nif.Correspondence(dump.document, self.scene)
            self.skin_claims = nif.skin_claims(dump.document)
            self._nif_chains(nif)

    def _nif_chains(self, nif):
        scene, corr = self.scene, self.correspondence
        own_reason = {}
        for node, text in corr.problems:
            if node is not None:
                own_reason.setdefault(node, 'correspondence: ' + text)
        for node in range(len(self.nodes)):
            if node in corr.block:
                block = corr.block[node]
                local = scene.local(block)
                if scene.blocks[block]['type'] == 'NiCamera':
                    local = nif_camera_basis(local)
                    self.cameras.append(node)
                self.local[node] = local
                # The 0x200 branch exists in FNV and FO3 (20.2.0.7), not in Oblivion's UpdateWorldData (RE-29 Q2b).
                if (scene.header['version'] == nif.FO3_FNV_VERSION and scene.flags(block) & nif.FLAG_WORLD_IS_PARENT
                        and not local.is_identity()):
                    own_reason.setdefault(node, 'flags bit 0x200: FNV/FO3 copy the parent world and ignore this non-identity '
                                                'local (RE-29 answer 3); the output composes it')
                collision = scene.collision_type(block)
                if collision and self.parents[node] >= 0 and collision not in nif.BLEND_COLLISION_TYPES:
                    own_reason.setdefault(node, 'collision object %s: its UpdateWorldData replaces the composition and was not '
                                                'read (RE-29 answer 3 reads only bhkBlendCollisionObject)' % collision)
        for node in self.order:
            parent = self.parents[node]
            if node in own_reason:
                self.reason[node] = own_reason[node]
            elif parent >= 0 and parent in self.reason:
                self.reason[node] = self.reason[parent]
            if node in self.reason or node not in self.local:
                if node not in self.reason:
                    self.reason[node] = 'no verified native transform'
                continue
            local = self.local[node]
            self.chain[node] = nr.compose_reference(self.chain.get(parent) if parent >= 0 else None, local)
            self.chain_E[node] = (self.chain_E.get(parent, 0.0) if parent >= 0 else 0.0) + local.orthonormality_error()

    def engine_bound_check(self, result):
        """The engine's binary32 sequence stays inside its own bound of the exact algebra (bound machinery check)."""
        check = result.check('engine binary32 model within its error bound of the exact algebra (oracle self-check)')
        worst, worst_ratio, count = 0.0, 0.0, 0
        for node, chain in self.chain.items():
            W = chain.W32.column4()
            diff = np.abs(W - chain.N)[:3, :]
            bound = (chain.B32 + chain.eN)[:3, :] + 1e-300
            worst = max(worst, float(diff.max()))
            worst_ratio = max(worst_ratio, float((diff / bound).max()))
            count += 1
            if not np.all(diff <= bound):
                check.fail(Mismatch('nodes/%d' % node, 'oracle-bound', 'binary32 world differs from the exact algebra by %.3g, '
                                    'beyond its own bound' % float(diff.max())))
                return
        check.data.update({'nodes': count, 'maximumDeviation': worst, 'maximumBoundRatio': worst_ratio})
        check.ok('%d native worlds: binary32 within %.3g of the exact algebra (%.2f of the bound)' % (count, worst, worst_ratio))


# -----------------------------------------------------------------------------------------------------------------
# Output views
# -----------------------------------------------------------------------------------------------------------------

class OutputView:
    """One artifact's nodes, locals, parents, skins and drawn primitives, built from its JSON (or manifest)."""

    def __init__(self, label, kind, nodes_json, count, accessor=None, stream=None, skins=None, meshes=None,
                 direct=None):
        self.label = label
        self.kind = kind
        self.names = [n.get('name') for n in nodes_json[:count]]
        self.local = {}
        self.parent = [-1] * count
        self.mesh = {}
        self.skin = {}
        self.accessor = accessor
        self.stream = stream
        self.skins = skins or []
        self.meshes = meshes or []
        self.matrices = {}
        for index in range(count):
            node = nodes_json[index]
            if kind == 'package':
                self.matrices[index] = node.get('localMatrix')
            if kind == 'glb':
                self.local[index] = nr.OutputLocal.from_glb_node(node)
            else:
                self.local[index] = nr.OutputLocal.from_package_node(node, direct(node))
            if node.get('mesh') is not None:
                self.mesh[index] = node['mesh']
            if node.get('skin') is not None:
                self.skin[index] = node['skin']
        if kind == 'glb':
            for parent, node in enumerate(nodes_json):
                for child in node.get('children') or []:
                    if parent < count and child < count:
                        self.parent[child] = parent
        else:
            for index in range(count):
                parent = nodes_json[index].get('parent')
                self.parent[index] = -1 if parent is None else int(parent)

    @classmethod
    def from_glb(cls, label, glb_json, count, accessor):
        return cls(label, 'glb', glb_json.get('nodes') or [], count, accessor=accessor,
                   skins=glb_json.get('skins') or [], meshes=glb_json.get('meshes') or [])

    @classmethod
    def from_package(cls, label, manifest, stream):
        version = manifest.get('packageVersion')
        evaluation = manifest.get('evaluationVersion')

        def direct(node):
            if isinstance(version, int) and 13 <= version <= 17:
                return node.get('directMatrix') is True
            facing = node.get('billboard') is not None
            return evaluation == 4 and not facing and node.get('trs') is None

        nodes = manifest.get('nodes') or []
        return cls(label, 'package', nodes, len(nodes), stream=stream, skins=manifest.get('skins') or [],
                   meshes=manifest.get('meshes') or [], direct=direct)

    def inverse_binds(self, skin):
        if self.kind == 'glb':
            if skin.get('inverseBindMatrices') is None:
                return None
            return np.asarray(self.accessor(skin['inverseBindMatrices']), dtype=np.float32).reshape(-1, 16)
        binds = skin.get('inverseBinds')
        return None if binds is None else np.asarray([[np.float32(v) for v in m] for m in binds], dtype=np.float32)

    def primitives(self, mesh_index):
        """[(positions, normals or None, joints or None, weights or None)] of one mesh; joints and weights are (V, L)
        palette slots and weights (glTF: every JOINTS_n / WEIGHTS_n set side by side, normalized integers converted;
        package: the ``influences`` streams)."""
        out = []
        mesh = self.meshes[mesh_index]
        for primitive in mesh.get('primitives') or []:
            joints = weights = None
            if self.kind == 'glb':
                attributes = primitive.get('attributes') or {}
                positions = self.accessor(attributes['POSITION']) if 'POSITION' in attributes else None
                normals = self.accessor(attributes['NORMAL']) if 'NORMAL' in attributes else None
                sets = 0
                while 'JOINTS_%d' % sets in attributes and 'WEIGHTS_%d' % sets in attributes:
                    sets += 1
                if sets:
                    joints = np.concatenate([np.asarray(self.accessor(attributes['JOINTS_%d' % k]), dtype=np.int64)
                                             for k in range(sets)], axis=1)
                    weights = np.concatenate([np.asarray(self.accessor(attributes['WEIGHTS_%d' % k], normalize=True),
                                                         dtype=np.float64) for k in range(sets)], axis=1)
            else:
                positions = self.stream(primitive['position']) if primitive.get('position') else None
                normals = self.stream(primitive['normal']) if primitive.get('normal') else None
                influences = primitive.get('influences') or primitive.get('skin')
                if influences and influences.get('joints') and influences.get('weights'):
                    lanes = int(influences.get('influencesPerVertex') or 0)
                    if lanes > 0:
                        joints = np.asarray(self.stream(influences['joints']), dtype=np.int64).reshape(-1, lanes)
                        weights = np.asarray(self.stream(influences['weights']), dtype=np.float64).reshape(-1, lanes)
            out.append((positions, normals, joints, weights))
        return out


def glb_view(label, glb, glb_json, count):
    return OutputView.from_glb(label, glb_json, count, lambda index, normalize=False: glb.accessor(index, normalize))


def retained_glb(dump, selection):
    """The retained set hop B's guard derives (scene reachability of the selection plus the skin dependency closure),
    and the selected source skins in output order."""
    render = hop_b.rules.source_render_primitives(dump.nodes, dump.meshes, dump.materials)
    plan = hop_b.source_layer_plan(dump, render, selection)
    skins = hop_b.selected_skin_indices(dump.nodes, dump.skins, plan['drawsMesh'])
    retained = list(plan['reachable'])
    parents = document_parents(dump.nodes)
    for source in skins:
        skin = dump.skins[source]
        starts = list(skin.get('jointNodeIndices') or [])
        if skin.get('skeletonRootNodeIndex') is not None:
            starts.append(skin['skeletonRootNodeIndex'])
        for start in starts:
            node = start
            while node >= 0 and not retained[node]:
                retained[node] = True
                node = parents[node]
    return [i for i, keep in enumerate(retained) if keep], skins


# -----------------------------------------------------------------------------------------------------------------
# Checks on one output
# -----------------------------------------------------------------------------------------------------------------

def evaluate(result, native, view, retained, source_skins):
    """Every check of one output view. Returns {check name: Check} for the controls' verdicts."""
    checks = {}
    label = view.label
    nodes = native.nodes

    check = result.check('[%s] retained nodes keep their document names and parents' % label)
    checks['structure'] = check
    kept = set(retained)
    subtree_roots = [i for i in retained if native.parents[i] >= 0 and native.parents[i] not in kept]
    for index in retained:
        expected_parent = native.parents[index] if native.parents[index] in kept else -1
        if view.names[index] != nodes[index].get('name'):
            check.fail(Mismatch('nodes/%d' % index, 'name', '%s name %r, document %r' % (label, view.names[index], nodes[index].get('name'))))
            break
        if view.parent[index] != expected_parent:
            check.fail(Mismatch('nodes/%d' % index, 'parent', '%s parent %r, document (walked source) parent %r'
                                % (label, view.parent[index], expected_parent)))
            break
    else:
        check.ok('%d retained nodes' % len(retained))

    rigid_check(result, checks, native, view, retained)

    if not native.is_nif:
        composition_free_check(result, checks, native, view, retained)
        return checks

    applicability = result.check('[%s] the engine rule applies to every retained node' % label)
    checks['applicability'] = applicability
    unproved = [(i, native.reason[i]) for i in retained if i in native.reason]
    # A scene root below the document root is composed by the output without its document ancestors; the engine
    # composes it with them, so its subtree has no comparable world here.
    below = set()
    for index in native.order:
        if index in kept and (index in subtree_roots or native.parents[index] in below):
            below.add(index)
    unproved += [(i, 'scene root below the document root: the output drops its document ancestors') for i in retained
                 if i in below and i not in native.reason]
    applicability.data['retained'] = len(retained)
    applicability.data['unproved'] = len(unproved)
    reasons = {}
    for _index, reason in unproved:
        key = reason.split(':')[0]
        reasons[key] = reasons.get(key, 0) + 1
    applicability.data['unprovedReasons'] = reasons
    if unproved:
        index, reason = unproved[0]
        applicability.fail(Mismatch('nodes/%d' % index, nr.UNSUPPORTED, '%d of %d retained nodes are unproved; first: %s'
                                    % (len(unproved), len(retained), reason)))
    else:
        applicability.ok('%d retained nodes, every chain walked and covered by RE-29' % len(retained))

    locals_check = result.check('[%s] locals against the stored NiAVObject transforms' % label)
    checks['locals'] = locals_check
    allowances, local_data = {}, {'trs': 0, 'matrix': 0, 'identity': 0, 'maximumRotationDeviation': 0.0,
                                  'maximumRotationAllowanceUsed': 0.0}
    for index in retained:
        if index not in native.local:
            continue
        problem, allowance, data = nr.local_allowance(native.local[index], view.local[index])
        local_data[view.local[index].kind] += 1
        if 'rotationDeviation' in data:
            local_data['maximumRotationDeviation'] = max(local_data['maximumRotationDeviation'], data['rotationDeviation'])
            local_data['maximumRotationAllowanceUsed'] = max(local_data['maximumRotationAllowanceUsed'],
                                                             data['rotationDeviation'] / data['rotationAllowance'])
        if problem is not None:
            locals_check.fail(Mismatch('nodes/%d' % index, problem.kind, problem.detail))
            break
        allowances[index] = allowance
    locals_check.data.update(local_data)
    if locals_check.passed is None:
        locals_check.ok('%d locals: %d TRS within their rotation allowance (worst %.2f of it), %d matrices and %d identities bit for bit'
                        % (len(allowances), local_data['trs'], local_data['maximumRotationAllowanceUsed'], local_data['matrix'], local_data['identity']))
    if view.kind == 'package':
        package_matrix_check(result, checks, native, view, retained)

    worlds = result.check('[%s] worlds against the engine composition of the walked chain' % label)
    checks['worlds'] = worlds
    out_chain = {}
    worst, worst_ratio, compared, engine_gap = 0.0, 0.0, 0, 0.0
    for index in native.order:
        if index not in kept or index in below or index not in native.chain or index not in allowances:
            continue
        parent = view.parent[index]
        parent_chain = out_chain.get(parent) if parent >= 0 else None
        if parent >= 0 and parent_chain is None:
            continue
        local4 = view.local[index].column4()
        err4 = nr.local_float64_error(view.local[index], local4)
        reference = native.chain[index]
        state = nr.Chain()
        state.N, state.eN = reference.N, reference.eN
        state.G, state.eG, state.D = nr.compose_output(parent_chain, local4, err4, allowances[index])
        out_chain[index] = state
        deviation, ratio, offender = nr.world_deviation(state.G, state.eG, state.D, reference.N, reference.eN)
        engine_gap = max(engine_gap, float(np.max(np.abs(state.G - reference.W32.column4())[:3, :])))
        worst, worst_ratio, compared = max(worst, deviation), max(worst_ratio, ratio), compared + 1
        if offender is not None:
            r, c, got, want, bound = offender
            worlds.fail(Mismatch('nodes/%d' % index, 'world', '%s world [%d][%d] = %r, engine composition %r, bound %.3g'
                                 % (label, r, c, got, want, bound)))
            break
    worlds.data.update({'compared': compared, 'maximumDeviation': worst, 'maximumBoundRatio': worst_ratio,
                        'maximumDeviationFromEngineBinary32': engine_gap})
    if worlds.passed is None:
        if compared:
            worlds.ok('%d worlds within their propagated bound (worst %.3g, %.2f of the bound; %.3g from the engine\'s binary32 sequence)'
                      % (compared, worst, worst_ratio, engine_gap))
        else:
            worlds.skip('no retained node has a proved chain')

    skin_state = skin_checks(result, checks, native, view, source_skins, out_chain)
    geometry_check(result, checks, native, view, retained, out_chain, skin_state)
    return checks


def package_matrix_check(result, checks, native, view, retained):
    """A package node carries ``localMatrix`` beside its TRS, and the importer composes ``localMatrix`` for its
    document worlds (import_model._node_worlds) even where the object takes the TRS. A TRS node's matrix is the float32
    evaluation of the TRS, so it must agree with the stored transform: translation bit for bit, linear part within the
    rotation allowance plus 16 u for the float32 evaluation of R(q) times s."""
    check = result.check('[%s] localMatrix of TRS nodes against the stored NiAVObject transforms' % view.label)
    checks['packageMatrix'] = check
    compared, worst = 0, 0.0
    for index in retained:
        if index not in native.local or view.local[index].kind != 'trs':
            continue
        matrix = view.matrices.get(index)
        if matrix is None:
            check.fail(Mismatch('nodes/%d' % index, 'matrix', 'a TRS node without localMatrix'))
            return
        native_local = native.local[index]
        stored = np.asarray([np.float32(v) for v in matrix], dtype=np.float32)
        if stored[12:15].view(np.uint32).tolist() != native_local.t.view(np.uint32).tolist():
            check.fail(Mismatch('nodes/%d' % index, 'translation', 'localMatrix translation %r, stored %r'
                                % (stored[12:15].tolist(), native_local.t.tolist())))
            return
        linear = stored.astype(np.float64).reshape(4, 4).T[:3, :3]
        exact = native_local.column4()[:3, :3]
        tau = nr.trs_rotation_allowance(native_local.orthonormality_error(), view.local[index].rotation)
        allowance = abs(float(native_local.s)) * (tau + 16.0 * nr.U32)
        deviation = float(np.max(np.abs(linear - exact)))
        worst = max(worst, deviation)
        compared += 1
        if deviation > allowance:
            check.fail(Mismatch('nodes/%d' % index, 'matrix', 'localMatrix linear part differs from s R by %.3g, allowance %.3g'
                                % (deviation, allowance)))
            return
    check.data.update({'compared': compared, 'maximumDeviation': worst})
    if compared:
        check.ok('%d TRS nodes: localMatrix within the rotation allowance of the stored transform (worst %.3g)' % (compared, worst))
    else:
        check.skip('no retained TRS node')


def rigid_check(result, checks, native, view, retained):
    check = result.check('[%s] rigid skin bindings keep the palette composite' % view.label)
    checks['rigid'] = check
    rigid = [i for i in retained if native.nodes[i].get('rigidSkinBinding') is not None]
    check.data['retainedRigidBindings'] = len(rigid)
    if not rigid:
        check.skip('no retained node has a rigid skin binding')
        return
    for index in rigid:
        binding = native.nodes[index]['rigidSkinBinding']
        skin = native.dump.skins[binding['skinIndex']]
        joint = skin['jointNodeIndices'][binding['jointIndex']]
        chain = []
        cursor = joint
        while cursor >= 0:
            chain.append(cursor)
            cursor = native.parents[cursor]
        exotic = [n for n in chain if native.nodes[n].get('granny2Transform') is not None or
                  native.nodes[n].get('worldComposition') not in (None, 'Standard')]
        if exotic:
            check.fail(Mismatch('nodes/%d' % index, nr.UNSUPPORTED, 'the palette joint chain carries Granny 2 frames or a native '
                                'world-composition policy (node %d); that arithmetic is not modeled' % exotic[0]))
            return
        if view.parent[index] != joint:
            check.fail(Mismatch('nodes/%d' % index, 'parent', 'a rigid node must stay the immediate child of its palette joint %d; '
                                'the output parent is %r' % (joint, view.parent[index])))
            return
        if skin.get('bindMode', 'InverseBind') == 'JointLocalIdentity':
            expected = np.asarray(nr.IDENTITY16, dtype=np.float32)
        else:
            expected = np.asarray([np.float32(v) for v in skin['inverseBindMatrices'][binding['jointIndex']]], dtype=np.float32)
        local = view.local[index]
        stored = (local.matrix if local.kind == 'matrix' else np.asarray(nr.IDENTITY16, dtype=np.float32)
                  if local.kind == 'identity' else None)
        if stored is None or stored.view(np.uint32).tolist() != expected.view(np.uint32).tolist():
            check.fail(Mismatch('nodes/%d' % index, 'matrix', 'a rigid node stores its palette inverse bind as its local; the output '
                                'stores %s' % (local.kind if stored is None else [float(v) for v in stored])))
            return
    check.ok('%d rigid nodes stored as their palette inverse bind under the palette joint; the output world is the declared '
             'composite exactly' % len(rigid))


def composition_free_check(result, checks, native, view, retained):
    check = result.check('[%s] composition-free retained hierarchy (no engine rule is recorded for %s)' % (view.label, native.format))
    checks['compositionFree'] = check
    composed = 0
    for index in retained:
        cursor = native.parents[index]
        while cursor >= 0:
            local = view.local[cursor]
            doc_identity = identity_bits(native.nodes[cursor].get('localTransform') or nr.IDENTITY16)
            out_identity = local.kind == 'identity' or (local.kind == 'matrix' and identity_bits(local.matrix)) or (
                local.kind == 'trs' and not local.translation.any() and local.rotation.tolist() == [0.0, 0.0, 0.0, 1.0]
                and local.scale.tolist() == [1.0, 1.0, 1.0])
            if not (doc_identity and out_identity):
                check.fail(Mismatch('nodes/%d' % index, nr.UNSUPPORTED, 'node %d composes through the non-identity ancestor %d and no '
                                    'engine composition rule is recorded for %s' % (index, cursor, native.format)))
                check.data['composedNodes'] = None
                return
            cursor = native.parents[cursor]
        composed += 1
    check.data['nodes'] = composed
    check.ok('%d retained nodes have only identity ancestors in the document and the output: each world is its own local in any '
             'arithmetic' % composed)


FACTOR_CHECK = ('[%s] skin deformation-space factor C = ShapeWorld O inverse(RootParent): the identity, or excluded by the '
                'verified skinned draw')


def skin_checks(result, checks, native, view, source_skins, out_chain):
    """The palette and deformation-factor checks of one output. Returns the skin state the skinned-normal check reads:
    {output skin index: {'ref', 'out', 'bound' (J, 4, 4) arrays, 'rows': {shape node: factor row}}} for every skin whose
    palette was proved."""
    palettes = result.check('[%s] skin palettes against NiSkinData and the walked bone worlds' % view.label)
    factor = result.check(FACTOR_CHECK % view.label)
    checks['palettes'] = palettes
    checks['factor'] = factor
    state_out = {}
    if not view.skins:
        palettes.skip('no skins')
        factor.skip('no skins')
        return state_out
    if len(view.skins) != len(source_skins):
        palettes.fail(Mismatch('skins', 'count', '%s has %d skins, the selection %d' % (view.label, len(view.skins), len(source_skins))))
        factor.skip('skin count differs')
        return state_out
    worst, worst_ratio, joints, factor_rows = 0.0, 0.0, 0, []
    for output_index, source in enumerate(source_skins):
        skin_json = view.skins[output_index]
        dump_skin = native.dump.skins[source]
        joint_nodes = list(dump_skin.get('jointNodeIndices') or [])
        out_joints = [int(j) for j in skin_json.get('joints') or []]
        where = 'skins/%d' % output_index
        if out_joints != joint_nodes:
            palettes.fail(Mismatch(where, 'joints', 'output joints %r, document %r' % (out_joints[:8], joint_nodes[:8])))
            return state_out
        claim = native.skin_claims.get(source)
        if claim is None:
            palettes.fail(Mismatch(where, nr.UNSUPPORTED, 'the document names no NiSkinInstance for skin %d' % source))
            return state_out
        walked = native.scene.skin(claim.get('skinInstance'))
        if walked is None or walked['data'] != claim.get('skinData'):
            palettes.fail(Mismatch(where, nr.UNSUPPORTED, 'the walked file has no skin instance %r with data %r'
                                   % (claim.get('skinInstance'), claim.get('skinData'))))
            return state_out
        bone_blocks = [native.correspondence.block.get(j) for j in joint_nodes]
        if bone_blocks != walked['bones']:
            palettes.fail(Mismatch(where, 'joints', 'document joints walk to blocks %r, the skin instance lists %r'
                                   % (bone_blocks[:8], walked['bones'][:8])))
            return state_out
        binds = view.inverse_binds(skin_json)
        if binds is None or len(binds) != len(joint_nodes):
            palettes.fail(Mismatch(where, 'inverseBinds', 'missing or miscounted inverse binds'))
            return state_out
        refs, outs, bounds = [], [], []
        for k, joint in enumerate(joint_nodes):
            bone = walked['boneTransforms'][k]
            expected = nr.expected_inverse_bind_bits(bone)
            if binds[k].view(np.uint32).tolist() != expected.view(np.uint32).tolist():
                palettes.fail(Mismatch('%s/inverseBinds/%d' % (where, k), 'bits', 'stored %r, NiSkinData gives %r'
                                       % ([float(v) for v in binds[k][:4]], [float(v) for v in expected[:4]])))
                return state_out
            state = out_chain.get(joint)
            if state is None:
                palettes.fail(Mismatch('%s/joints/%d' % (where, k), nr.UNSUPPORTED, 'joint node %d has no proved world' % joint))
                return state_out
            ibm4 = binds[k].astype(np.float64).reshape(4, 4).T
            stb4 = bone.column4()
            allowance = np.abs(ibm4 - stb4)
            out_palette = state.G @ ibm4
            ref_palette = state.N @ stb4
            bound = ((state.eG + state.D + state.eN) @ np.abs(ibm4) + (np.abs(state.N) + state.eN) @ allowance
                     + nr.gamma(4) * (np.abs(state.G) @ np.abs(ibm4) + np.abs(state.N) @ np.abs(stb4)))
            diff = np.abs(out_palette - ref_palette)[:3, :]
            worst = max(worst, float(diff.max()))
            worst_ratio = max(worst_ratio, float((diff / (bound[:3, :] + 1e-300)).max()))
            joints += 1
            if not np.all(diff <= bound[:3, :]):
                palettes.fail(Mismatch('%s/joints/%d' % (where, k), 'palette', 'palette differs by %.3g beyond its bound' % float(diff.max())))
                return state_out
            refs.append(ref_palette)
            outs.append(out_palette)
            bounds.append(bound)
        skin_state = {'ref': np.asarray(refs).reshape(-1, 4, 4), 'out': np.asarray(outs).reshape(-1, 4, 4),
                      'bound': np.asarray(bounds).reshape(-1, 4, 4), 'rows': {}}
        state_out[output_index] = skin_state
        # Deformation-space factor, per shape that binds this skin.
        root_block = walked['skeletonRoot']
        root_nodes = [n for n, b in native.correspondence.block.items() if b == root_block and n in native.chain]
        shapes = [n for n, node in enumerate(native.nodes) if node.get('skinIndex') == source and n in native.chain]
        for shape in shapes:
            row = factor_row(native, source, shape, walked, root_nodes)
            factor_rows.append(row)
            skin_state['rows'][shape] = row
    palettes.data.update({'joints': joints, 'maximumDeviation': worst, 'maximumBoundRatio': worst_ratio})
    palettes.ok('%d joints: inverse binds bit for bit from NiSkinData, palettes within their bound (worst %.3g, %.2f of it)'
                % (joints, worst, worst_ratio))
    factor_verdict(factor, native, factor_rows)
    return state_out


def factor_row(native, source, shape, walked, root_nodes):
    """One shape binding's deformation factor C, its draw classification and its status under ``native.skinned_rule``:
    'identity' (C = I within its float32 storage bound: every read path agrees), 'excluded' (C != I, the verified
    Bethesda skinned draw is established for the shape, so C is not part of the engine draw), 'unproved' (C != I and
    that draw is not established) or 'applied-omitted' (the refuted rule under test applies C, which the output omits)."""
    block = native.correspondence.block.get(shape)
    draw = native.scene.bethesda_skinned_draw(block, walked, native.platform)
    row = {'skin': source, 'shape': shape, 'bethesdaDraw': draw}
    if not root_nodes:
        row.update(status='unproved', category='skeleton root has no proved world', reason='skeleton root has no proved world')
        return row
    shape_world, root_world = native.chain[shape].N, native.chain[root_nodes[0]].N
    linear, translation, allow_linear, allow_t = nr.deformation_factor(shape_world, walked['overall'], root_world)
    C = nr.deformation_factor_matrix(shape_world, walked['overall'], root_world)
    length, degrees, scale = nr.factor_magnitude(C)
    row.update({'linearResidual': linear, 'translationResidual': translation, 'linearAllowance': allow_linear,
                'translationAllowance': allow_t, 'translationLength': length, 'rotationDegrees': degrees, 'scale': scale,
                'C': C})
    if linear <= allow_linear and translation <= allow_t:
        row['status'] = 'identity'
    elif native.skinned_rule == nr.SKINNED_RULE_APPLIES_C:
        row['status'] = 'applied-omitted'
    elif draw['established']:
        row['status'] = 'excluded'
    else:
        row.update(status='unproved', category=draw['category'], reason=draw['reason'])
    return row


def factor_verdict(factor, native, rows):
    factor.data['rule'] = native.skinned_rule
    factor.data['rows'] = [{k: v for k, v in row.items() if k != 'C'} for row in rows]
    counts = {}
    for row in rows:
        counts[row['status']] = counts.get(row['status'], 0) + 1
    factor.data['statusCounts'] = counts
    if not rows:
        factor.skip('no skinned shape with a proved chain')
        return
    applied = [row for row in rows if row['status'] == 'applied-omitted']
    if applied:
        row = applied[0]
        factor.fail(Mismatch('skins/%d' % row['skin'], nr.DEFORMATION_FACTOR,
                             'shape node %d: the rule under test (%s) draws C sum w K v and the output omits C, which is not '
                             'the identity (translation %.3g, rotation %.3g degrees, scale %.6g; %.3g linear, %.3g translation '
                             'residual)' % (row['shape'], native.skinned_rule, row['translationLength'], row['rotationDegrees'],
                                            row['scale'], row['linearResidual'], row['translationResidual'])))
        return
    unproved = [row for row in rows if row['status'] == 'unproved']
    if unproved:
        row = unproved[0]
        size = ('%.3g linear, %.3g translation' % (row['linearResidual'], row['translationResidual'])
                if 'linearResidual' in row else 'unmeasured')
        factor.fail(Mismatch('skins/%d' % row['skin'], nr.UNSUPPORTED,
                             '%d of %d shape bindings unproved; first: %s: shape node %d, C differs from the identity by %s; '
                             '%s' % (len(unproved), len(rows), row['category'], row['shape'], size, row['reason'])))
        return
    excluded = [row for row in rows if row['status'] == 'excluded']
    detail = '%d shape bindings: %d with C the identity within its float32 storage bound (every read path agrees)' % (
        len(rows), counts.get('identity', 0))
    if excluded:
        worst = max(excluded, key=lambda r: r['translationLength'] + r['rotationDegrees'])
        bases = sorted({row['bethesdaDraw']['basis'] for row in excluded})
        detail += ('; %d with C != I excluded by the verified skinned draw sum w BoneWorld SkinToBone v (largest: shape node '
                   '%d, C translation %.3g, rotation %.3g degrees), on %s' % (len(excluded), worst['shape'],
                                                                             worst['translationLength'], worst['rotationDegrees'],
                                                                             ' / '.join(bases)))
    factor.ok(detail)


def skinned_normals(native, view, skin_state, index, normals, source_normals, joints, weights, positions=None):
    """(status, data) of one skinned primitive's normals under the read rule, or (None, reason) when they are not
    judged: the shape's palette or factor is not proved, or the Bethesda skinned draw is not established for it (the
    normal rule of every other path is unread), or the output carries no influences."""
    if normals is None:
        return None, 'no output normals'
    skin = view.skin.get(index)
    state = skin_state.get(skin)
    if state is None:
        return None, 'the palette of output skin %r is not proved' % (skin,)
    row = state['rows'].get(index)
    if row is None:
        return None, 'the shape binding has no factor row'
    if row['status'] == 'unproved':
        return None, 'the factor is unproved (%s)' % row.get('category')
    if not row['bethesdaDraw']['established'] and native.skinned_rule == nr.SKINNED_RULE_VERIFIED:
        return None, 'the Bethesda skinned draw is not established (%s), and the normal rule of every other path is unread' % (
            row['bethesdaDraw']['category'],)
    if joints is None or weights is None:
        return None, 'the output primitive carries no joints and weights'
    if len(joints) != len(normals) or len(weights) != len(normals):
        return 'fail', {'reason': 'influences for %d / %d vertices, %d normals' % (len(joints), len(weights), len(normals))}
    C = row['C'] if native.skinned_rule == nr.SKINNED_RULE_APPLIES_C and 'C' in row else None
    status, data = nr.compare_skinned_normals(state['ref'], state['out'], state['bound'], joints, weights, source_normals,
                                              normals, C)
    if row['status'] in ('excluded', 'applied-omitted') and positions is not None and 'reason' not in data:
        # What applying C would do to this primitive: |(C - I) P| over the engine's skinned rest positions P (recorded,
        # not gated; under the verified rule C is not applied).
        world = nr.skinned_positions(state['ref'], joints, weights, positions)
        moved = np.linalg.norm(world @ (row['C'][:3, :3] - np.eye(3)).T + row['C'][:3, 3], axis=1)
        data['offsetIfCApplied'] = float(moved.max()) if len(moved) else 0.0
        data['meanOffsetIfCApplied'] = float(moved.mean()) if len(moved) else 0.0
    return status, data


def geometry_check(result, checks, native, view, retained, out_chain, skin_state=None):
    check = result.check('[%s] retained positions and normals' % view.label)
    checks['geometry'] = check
    skin_state = skin_state or {}
    stats = {'primitives': 0, 'independentPositions': 0, 'transformOnly': 0, 'skinnedBindSpace': 0, 'vertices': 0,
             'maximumDeviation': 0.0, 'maximumBoundRatio': 0.0, 'normals': 0, 'normalsUnproved': 0,
             'maximumNormalRetention': 0.0, 'maximumNormalDeviation': 0.0, 'skinnedNormalPrimitives': 0,
             'skinnedNormals': 0, 'skinnedNormalsNotJudged': 0, 'skinnedNotJudgedReasons': {},
             'maximumSkinnedNormalDeviation': 0.0, 'maximumSkinnedNormalRatio': 0.0, 'maximumInverseTransposeSpread': 0.0,
             'maximumOffsetIfCApplied': 0.0}
    unproved = None
    for index in retained:
        if index not in view.mesh or index not in native.chain:
            continue
        block = native.correspondence.block.get(index)
        walked = native.scene.av.get(block) if block is not None else None
        data_block = walked.get('data') if walked else None
        arrays = native.scene.geometry_arrays(data_block) if data_block is not None and data_block >= 0 else None
        primitives = view.primitives(view.mesh[index])
        skinned = index in view.skin
        for ordinal, (positions, normals, joints, weights) in enumerate(primitives):
            if positions is None:
                continue
            stats['primitives'] += 1
            stats['vertices'] += len(positions)
            source_positions = source_normals = None
            if arrays is not None and len(primitives) == 1 and arrays[2] == len(positions):
                source_positions, source_normals = arrays[0], arrays[1]
            where = 'nodes/%d/primitives/%d' % (index, ordinal)
            if source_positions is not None:
                equal, vertex = nr.retained_positions(positions, source_positions)
                if not equal:
                    check.fail(Mismatch(where, 'position', 'stored position %r differs from the source vertex' % vertex))
                    return
                stats['independentPositions'] += 1
            else:
                stats['transformOnly'] += 1
            if source_normals is not None and normals is not None:
                retention, count = nr.retained_normals(normals, source_normals)
                stats['maximumNormalRetention'] = max(stats['maximumNormalRetention'], retention)
                if retention > 8.0 * nr.U32:
                    check.fail(Mismatch(where, 'normal', 'stored normal direction differs from the source by %.3g' % retention))
                    return
            if skinned:
                stats['skinnedBindSpace'] += 1
                status, data = skinned_normals(native, view, skin_state, index, normals, source_normals, joints, weights,
                                               positions)
                if status is None:
                    stats['skinnedNormalsNotJudged'] += 1
                    key = data.split(' (')[0]
                    stats['skinnedNotJudgedReasons'][key] = stats['skinnedNotJudgedReasons'].get(key, 0) + 1
                    continue
                stats['skinnedNormalPrimitives'] += 1
                stats['skinnedNormals'] += data.get('judged', 0)
                stats['maximumSkinnedNormalDeviation'] = max(stats['maximumSkinnedNormalDeviation'],
                                                             data.get('maximumDirectionDeviation', 0.0))
                stats['maximumSkinnedNormalRatio'] = max(stats['maximumSkinnedNormalRatio'], data.get('maximumAllowanceRatio', 0.0))
                stats['maximumInverseTransposeSpread'] = max(stats['maximumInverseTransposeSpread'],
                                                             data.get('maximumInverseTransposeSpread', 0.0))
                stats['maximumOffsetIfCApplied'] = max(stats['maximumOffsetIfCApplied'], data.get('offsetIfCApplied', 0.0))
                if status == 'fail':
                    detail = data.get('reason') or ('skinned normal %r misses the engine direction normalize(sum w (s R) n) by '
                                                    '%.3g (allowance %.3g)' % (data.get('offender'), data.get('deviation', 0.0),
                                                                               data.get('allowance', 0.0)))
                    check.fail(Mismatch(where, 'skinned-normal', detail))
                    return
                if status == 'unproved':
                    stats['normalsUnproved'] += 1
                    unproved = unproved or (where, data.get('reason'))
                continue
            state = out_chain.get(index)
            if state is None:
                continue
            deviation, ratio, offender = nr.compare_positions(state.G, state.eG, state.D, state.N, state.eN, positions)
            stats['maximumDeviation'] = max(stats['maximumDeviation'], deviation)
            stats['maximumBoundRatio'] = max(stats['maximumBoundRatio'], ratio)
            if offender is not None:
                check.fail(Mismatch(where, 'world-position', 'vertex %d axis %d at %r, engine %r, bound %.3g' % offender))
                return
            if normals is not None:
                status, data = nr.compare_normals(state.G, state.D, state.N, native.chain_E[index], normals)
                stats['normals'] += data.get('normals', 0)
                stats['maximumNormalDeviation'] = max(stats['maximumNormalDeviation'], data.get('maximumDirectionDeviation', 0.0))
                if status == 'fail':
                    check.fail(Mismatch(where, 'world-normal', 'normal %r misses the engine direction (allowance %.3g)'
                                        % (data.get('offender'), data['allowance'])))
                    return
                if status == 'unproved':
                    stats['normalsUnproved'] += 1
                    unproved = unproved or (where, data.get('reason'))
    check.data.update(stats)
    if unproved is not None:
        check.fail(Mismatch(unproved[0], nr.UNSUPPORTED, unproved[1]))
        return
    if stats['primitives'] == 0:
        check.skip('no retained drawn primitive with a proved chain')
        return
    check.ok('%d primitives (%d source arrays read independently, %d transform-only, %d skinned in bind space), %d vertices within '
             'their bound (worst %.3g, %.2f of it); %d skinned normals under normalize(sum w (s R) n) (worst %.3g, %.2f of the '
             'allowance), %d skinned primitives not judged'
             % (stats['primitives'], stats['independentPositions'], stats['transformOnly'], stats['skinnedBindSpace'],
                stats['vertices'], stats['maximumDeviation'], stats['maximumBoundRatio'], stats['skinnedNormals'],
                stats['maximumSkinnedNormalDeviation'], stats['maximumSkinnedNormalRatio'], stats['skinnedNormalsNotJudged']))


# -----------------------------------------------------------------------------------------------------------------
# Controls
# -----------------------------------------------------------------------------------------------------------------

def rotation_asymmetry(xf):
    r = xf.R.astype(np.float64)
    return float(np.max(np.abs(r - r.T)))


def choose(native, retained, view, control):
    """The node a control mutates, or None (not applicable on this sample)."""
    proved = [i for i in retained if i in native.chain and i not in native.reason]
    if control == CONTROL_ULP:
        for index in proved:
            if any(view.parent[c] == index for c in proved):
                return index
    if control == CONTROL_TRANSPOSE:
        for index in proved:
            if rotation_asymmetry(native.local[index]) > 1e-3:
                return index
    if control == CONTROL_MISSING:
        # The candidate whose skipped parent moves it the most, so the world check has something to see.
        best, best_deviation = None, -1.0
        for index in proved:
            parent = native.parents[index]
            if parent >= 0 and native.parents[parent] >= 0 and parent in native.local and not native.local[parent].is_identity():
                deviation = skipped_deviation(native, index)
                if deviation > best_deviation:
                    best, best_deviation = index, deviation
        return best
    if control == CONTROL_SCALE:
        # Scale 0 and +-1 are fixed points of a second application, so they cannot carry this fault.
        for index in proved:
            s = abs(float(native.local[index].s))
            if s != 0.0 and abs(s - 1.0) > 1e-3:
                return index
    return None


def skipped_deviation(native, index):
    """max |L(parent) - I| over the affine part: how far skipping the parent moves the node."""
    parent = native.parents[index]
    return float(np.max(np.abs(native.local[parent].column4() - np.eye(4))[:3, :]))


MISSING_WORLD_THRESHOLD = 1e-2  # a skipped parent that moves the node by more than this must also fail the world check


def mutate_glb_node(node, control, native, index):
    if control == CONTROL_ULP:
        if 'matrix' in node:
            node['matrix'][12] = float(nr.next_ulp(node['matrix'][12]))
        else:
            translation = list(node.get('translation', [0.0, 0.0, 0.0]))
            translation[0] = float(nr.next_ulp(translation[0]))
            node['translation'] = translation
    elif control == CONTROL_TRANSPOSE:
        if 'matrix' in node:
            m = list(node['matrix'])
            for r in range(3):
                for c in range(3):
                    node['matrix'][4 * c + r] = m[4 * r + c]
        else:
            x, y, z, w = node.get('rotation', [0.0, 0.0, 0.0, 1.0])
            node['rotation'] = [-x, -y, -z, w]
    elif control == CONTROL_SCALE:
        s = np.float32(native.local[index].s)
        if 'matrix' in node:
            for k in (0, 1, 2, 4, 5, 6, 8, 9, 10):
                node['matrix'][k] = float(np.float32(node['matrix'][k]) * s)
        else:
            node['scale'] = [float(np.float32(v) * s) for v in node.get('scale', [1.0, 1.0, 1.0])]


def mutate(view_kind, document, control, native, index):
    """Mutate a deep copy of a GLB JSON or package manifest for one control."""
    nodes = document['nodes']
    if control == CONTROL_MISSING:
        parent, grand = native.parents[index], native.parents[native.parents[index]]
        if view_kind == 'glb':
            nodes[parent]['children'] = [c for c in nodes[parent].get('children') or [] if c != index]
            if not nodes[parent]['children']:
                del nodes[parent]['children']
            nodes[grand].setdefault('children', []).append(index)
        else:
            nodes[parent]['children'] = [c for c in nodes[parent].get('children') or [] if c != index]
            nodes[grand].setdefault('children', []).append(index)
            nodes[index]['parent'] = grand
        return
    node = nodes[index]
    if view_kind == 'glb':
        mutate_glb_node(node, control, native, index)
        return
    # Package: mutate the stored TRS and localMatrix alike, so whichever the importer selects carries the fault.
    trs = node.get('trs')
    if trs is not None:
        fake = {'translation': list(trs['translation']), 'rotation': list(trs['rotation']), 'scale': list(trs['scale'])}
        mutate_glb_node(fake, control, native, index)
        node['trs'] = fake
    if node.get('localMatrix') is not None:
        fake = {'matrix': list(node['localMatrix'])}
        mutate_glb_node(fake, control, native, index)
        node['localMatrix'] = fake['matrix']


def run_controls(result, native, label, kind, document, rebuild, retained, source_skins, pristine):
    """The four controls on one output; each records detected True / False / None (not applicable)."""
    pristine_view = rebuild(document)
    for control in CONTROLS:
        entry = {'name': '%s: %s' % (label, control), 'detected': None, 'detail': None, 'expectedMismatchWhere': None}
        result.controls.append(entry)
        failed = [name for name in ('structure', 'locals', 'worlds') if name in pristine and pristine[name].passed is False]
        if failed or 'worlds' not in pristine:
            entry['detail'] = 'not applicable: the pristine %s %s' % (
                label, 'fails %s' % ', '.join(failed) if failed else 'has no native composition to mutate')
            continue
        index = choose(native, retained, pristine_view, control)
        if index is None:
            entry['detail'] = 'not applicable: no retained node qualifies'
            continue
        mutated = copy.deepcopy(document)
        mutate(kind, mutated, control, native, index)
        probe = HopResult('R', result.sample_id)
        checks = evaluate(probe, native, rebuild(mutated), retained, source_skins)
        where = 'nodes/%d' % index
        hits = [name for name, c in checks.items() if c.passed is False and c.mismatches and c.mismatches[0].where == where
                and c.mismatches[0].kind in CONTROL_KINDS[control]]
        world_hit = checks.get('worlds') is not None and checks['worlds'].passed is False
        entry['expectedMismatchWhere'] = where
        entry['detectedBy'] = hits + (['worlds'] if world_hit and 'worlds' not in hits else [])
        if control == CONTROL_MISSING:
            deviation = skipped_deviation(native, index)
            need_world = deviation > MISSING_WORLD_THRESHOLD
            entry['skippedParentDeviation'] = deviation
            entry['detected'] = bool(hits) and (world_hit or not need_world)
            entry['detail'] = ('node %d reparented past node %d (which moves it by %.3g): structure %s, world %s%s'
                               % (index, native.parents[index], deviation, 'failed' if hits else 'PASSED',
                                  'failed' if world_hit else 'PASSED',
                                  '' if need_world else ' (below %g, so only the structure check is required)' % MISSING_WORLD_THRESHOLD))
        else:
            entry['detected'] = bool(hits)
            entry['detail'] = 'node %d: %s' % (index, ', '.join(entry['detectedBy']) or 'NOT DETECTED')


def synthetic_control_exercise(name, work_dir=None):
    """One control (``'<output label>: <control>'``) on the hand-built set of ``native_rigid_synthetic``, through the same
    mutation, checks and verdict as a corpus sample. The set carries a Default GLB, the same GLB as its All-layer output
    and a version-3 package, so every label exists. Returns the driver's exercise dict, or None for an unknown name."""
    import tempfile

    import native_rigid_synthetic
    label, _sep, control = name.partition(': ')
    if control not in CONTROLS or label not in ('GLB Default', 'GLB All', 'package'):
        return None
    owned = work_dir is None
    work = work_dir or tempfile.mkdtemp(prefix='native-rigid-')
    sample = native_rigid_synthetic.write_set(work)
    sample['glbAll'] = sample['glb']
    result = run(sample, work)
    entry = next((c for c in result.controls if c['name'] == name), None)
    pristine = [{'name': c.name, 'status': 'pass' if c.passed else ('fail' if c.passed is False else 'not-applicable')}
                for c in result.checks if c.name.startswith('[%s] ' % label) or not c.name.startswith('[')]
    pristine = [c for c in pristine if c['status'] != 'not-applicable']
    exercise = {'control': name, 'detected': bool(entry and entry.get('detected') is True),
                'detail': entry.get('detail') if entry else 'the synthetic run produced no such control',
                'expectedMismatchWhere': entry.get('expectedMismatchWhere') if entry else None,
                'artifactSha256': {key: sha256_of(sample[key]) for key in ('source', 'dump', 'glb', 'package')},
                'pristineChecks': pristine, 'pristinePassed': all(c['status'] == 'pass' for c in pristine),
                'error': result.error}
    if owned:
        import shutil
        shutil.rmtree(work, ignore_errors=True)  # this call's own temporary directory, hashed above
    return exercise


def sha256_of(path):
    import hashlib
    with open(path, 'rb') as stream:
        return hashlib.sha256(stream.read()).hexdigest()


# -----------------------------------------------------------------------------------------------------------------
# Hop entry
# -----------------------------------------------------------------------------------------------------------------

def run(sample, work_dir=None, controls=True, skinned_rule=nr.SKINNED_RULE_VERIFIED):
    """Hop R over one sample dict (keys glb, glbAll, package, dump, source, entry, sha256, layerSelection, platform).
    ``skinned_rule`` selects the skinned-draw rule (``native_rigid.SKINNED_RULES``); only the self-check passes the
    refuted ``SKINNED_RULE_APPLIES_C``."""
    result = HopResult('R', sample.get('id'))
    try:
        if not sample.get('dump'):
            result.check('native rigid proof').skip('no dump (sample declared partial or the dump command failed)')
            return result
        dump = Dump(sample['dump'])
        targets = []
        if sample.get('glb'):
            targets.append(('GLB %s' % (sample.get('layerSelection') or 'Default'), 'glb', sample['glb'],
                            sample.get('layerSelection') or 'Default'))
        if sample.get('glbAll'):
            targets.append(('GLB All', 'glb', sample['glbAll'], 'All'))
        if sample.get('package'):
            targets.append(('package', 'package', sample['package'], None))
        if not targets:
            result.check('native rigid proof').skip('no GLB or package artifact')
            return result
        source = result.check('source bytes, independent walk and verified node correspondence')
        native = Native(sample, dump, skinned_rule)
        if native.is_nif:
            corr = native.correspondence
            source.data.update({'source': native.source_label, 'key': native.scene.key, 'blocks': len(native.scene.blocks),
                                'documentNodes': len(dump.nodes), 'verifiedNodes': len(corr.block),
                                'correspondenceProblems': [text for _n, text in corr.problems][:20],
                                'unclaimedReachableBlocks': corr.unclaimed_reachable[:20]})
            if corr.problems:
                node, text = corr.problems[0]
                source.fail(Mismatch('nodes/%s' % node if node is not None else 'blocks', 'correspondence', text))
            else:
                source.ok('%s: %d blocks walked, %d document nodes verified against the walk' % (native.scene.key,
                                                                                                    len(native.scene.blocks), len(corr.block)))
            native.engine_bound_check(result)
        else:
            source.skip('%s: no engine composition rule is recorded; only composition-free hierarchies are proved' % native.format)
        for label, kind, path, selection in targets:
            if kind == 'glb':
                glb = Glb.from_path(path)
                retained, source_skins = retained_glb(dump, selection)
                count = len(dump.nodes)

                def rebuild(document, glb=glb, label=label, count=count):
                    return glb_view(label, glb, document, count)

                document = glb.json
            else:
                package = Package(path)
                retained, source_skins = list(range(len(dump.nodes))), list(range(len(dump.skins)))

                def rebuild(document, package=package, label=label):
                    return OutputView.from_package(label, document, package.stream)

                document = package.manifest
            view = rebuild(document)
            if kind == 'package' and len(view.names) != len(dump.nodes):
                result.check('[%s] node count' % label).fail(Mismatch('nodes', 'count', 'package %d nodes, document %d'
                                                                      % (len(view.names), len(dump.nodes))))
                continue
            checks = evaluate(result, native, view, retained, source_skins)
            if controls:
                run_controls(result, native, label, kind, document, rebuild, retained, source_skins, checks)
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result

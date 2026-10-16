# SPDX-License-Identifier: 0BSD
"""Hop B: document (exact JSON dump) -> GLB.

Four checks (design section 7.2, row B):
  1. The Khronos validator reports 0 errors (the pinned payload; a validator that cannot be located fails the run).
  2. Every accessor equals the dump after the writer's declared conversions, bit for bit on float32: TANGENT
     against ``writer_rules.tangent_plan`` (pinned Shared 591d083: a lane outside the float32 unit tolerance is
     normalized in double, its handedness kept; a zero-direction lane no index references must be exactly
     (1, 0, 0, w) with the authored w, compared as its own stream; an invalid lane, a referenced zero direction
     included, means the writer refused, so a GLB that exists is a failure); NORMAL against
     ``writer_rules.normalize_normals`` on non-zero lanes, an unreferenced zero lane must be exactly (0, 1, 0)
     (``SceneVertexNormals.ReconstructMissing`` with fillUnreferenced), a referenced zero lane must be unit length
     (its area-weighted reconstruction is not reproduced).
  3. Every GLB PNG equals Pillow's decode of the dump's image payload after the declared image conversions,
     within 1/255 per channel, with the maximum difference recorded. Bindings, the packed specular companion and the
     program factors are re-derived from the dump's SOURCE layers (``image_material_plan`` with
     ``writer_rules.writer_layer_plan``): BaseColor, Normal, Specular (own image, the normal's image, or the packed
     companion) and Glow bind; Environment, EnvironmentMask and Parallax bind nothing and must report their Degraded
     rows; unresolved images are omitted; every other program fails as unproved with its reason.
  4. Every fidelity row of ``mesh fidelity --format glb --json`` is present in the GLB's multitoolFidelity
     carrier as often as in the report (both are compared as multisets and every row is judged, so a duplicated row
     cannot hide behind an agreeing copy; a schema-2 carrier, Shared 303ce00 SA-K4, is first expanded from its groups
     to one row per target by ``carrier_fidelity_rows``, its sourceRowCount and group counts checked, and a grouped
     target's bounds judged by the maximum rule: the group keeps every member's accepted maximum and known/unknown
     state, no member observation exceeds the group's, and the largest member reaches it), and the values rows
     declare are present in the file: the normalized-normal
     and normalized-tangent direction errors re-measured with the writer's atan2 formula and their outcome checked
     against the 0.1 degree
     threshold, the geometry/normals row of every evaluated primitive being the one the zero-lane and normalization
     rules predict (``expected_normals_row``) with its zero-normal counts (reconstructed M, filled N) parsed from the
     row text and compared with the oracle's count of referenced and unreferenced zero lanes, the placeholder row
     present exactly when N > 0, the tangent rows of every evaluated primitive being exactly the set
     ``writer_rules.expected_tangent_rows`` derives (featureId, reason code, outcome, bound) with the placeholder
     counts ("Filled {N}", "Exactly {N}") parsed from the row text and compared with the oracle's count of unreferenced
     zero-direction lanes, and the morph-tangent row present exactly when the base tangents changed (normalized or
     filled) and the target carries tangent deltas.
Eight controls, each on a mutated copy: swapped BC1 endpoints re-encoded into a copy of the GLB's base-color
PNG; the MASK cutoff rewritten as T/255 in a copy of the GLB; a one-texel UV shift in a copy of the GLB; the
base-color payload made undecodable (FourCC rewritten) in a copy of the dump, so an unavailable expectation
must read as a failed check; the handedness sign of one TANGENT lane flipped in a copy of the GLB (the first lane
that is not a tangent placeholder); one unreferenced zero-normal placeholder lane rewritten as (1, 0, 0) in a copy
of the GLB (unit length, so only the exact placeholder comparison can see it); one unreferenced zero-tangent
placeholder lane rewritten as (0, 1, 0, w) in a copy of the GLB (unit length with its handedness kept, so only the
exact (1, 0, 0, w) comparison can see it); the first range of the first fidelity group shifted by one target in a
copy of the GLB (a schema-2 carrier only: the carrier stays self-consistent, so only the comparison with the report
can see it). The three accessor controls are table-driven (``GEOMETRY_CONTROLS``,
``run_geometry_control``) and ``synthetic_control_exercise`` runs one of them, the MASK control
(``run_mask_control``) or the group control (``run_group_control``, on the summarized set of ``gate1a_synthetic``),
on the hand-built artifact set of ``gate1a_synthetic`` through the same mutation, pristine
checks and verdict, which the driver calls for a control no corpus sample reaches.
"""

import collections
import copy
import io
import json
import os
import re
import struct
import subprocess
import tempfile
import traceback

import numpy as np

import dds_decode
import writer_rules as rules
from dump_reader import Dump
from gate1a_common import HopResult, Mismatch, OracleError, bits_equal, f32, first_bit_mismatch, first_int_mismatch, json_loads, sha256_bytes
from glb_reader import Glb

GLB_BINDINGS = [
    ('base-color', lambda m: (m.get('pbrMetallicRoughness') or {}).get('baseColorTexture'), 'texture'),
    ('normal', lambda m: m.get('normalTexture'), 'normalTexture'),
    ('occlusion', lambda m: m.get('occlusionTexture'), 'occlusionTexture'),
    ('emissive', lambda m: m.get('emissiveTexture'), 'emissiveTexture'),
    ('metallic-roughness', lambda m: (m.get('pbrMetallicRoughness') or {}).get('metallicRoughnessTexture'), 'metallicRoughnessTexture'),
    ('specular', lambda m: ((m.get('extensions') or {}).get('KHR_materials_specular') or {}).get('specularTexture'), 'specularTexture'),
    ('specular-color', lambda m: ((m.get('extensions') or {}).get('KHR_materials_specular') or {}).get('specularColorTexture'), 'specularColorTexture'),
    ('transmission', lambda m: ((m.get('extensions') or {}).get('KHR_materials_transmission') or {}).get('transmissionTexture'), 'transmissionTexture'),
]


def run_validator(validator, glb_path):
    """The validator's JSON report. Raises OracleError when the validator cannot run."""
    if not validator or not os.path.isfile(validator):
        raise OracleError('the Khronos validator was not located; a missing validator is a hard failure of the run')
    try:
        completed = subprocess.run([validator, '-o', glb_path], capture_output=True, timeout=600)
    except subprocess.TimeoutExpired as failure:
        raise OracleError('the validator exceeded 600 s on %s: stdout %r stderr %r'
                          % (glb_path, (failure.stdout or b'')[:500], (failure.stderr or b'')[:500])) from failure
    if not completed.stdout.strip():
        raise OracleError('the validator produced no report: %s' % completed.stderr.decode('utf-8', 'replace')[:500])
    try:
        report = json.loads(completed.stdout.decode('utf-8'))
    except (json.JSONDecodeError, UnicodeDecodeError) as failure:
        raise OracleError('the validator report is not JSON (%s): stdout %r stderr %r'
                          % (failure, completed.stdout[:500], completed.stderr[:500])) from failure
    if not isinstance(report, dict):
        raise OracleError('the validator report is not a JSON object: %r' % completed.stdout[:500])
    report['exitCode'] = completed.returncode
    return report


def match_in_order(names, wanted, start):
    """The index of the first ``wanted`` name in ``names`` at or after ``start``, or None."""
    for index in range(start, len(names)):
        if names[index] == wanted:
            return index
    return None


def selected_skin_indices(nodes, skins, draws_mesh):
    """Source-ordered skin closure of selected drawing nodes, independent of output names and indices."""
    used = set()
    for node_index, node in enumerate(nodes):
        if not draws_mesh[node_index]:
            continue
        indices = [node.get('skinIndex')]
        if node.get('rigidSkinBinding') is not None:
            indices.append(node['rigidSkinBinding'].get('skinIndex'))
        for index in indices:
            if index is None:
                continue
            if type(index) is not int or not 0 <= index < len(skins):
                raise ValueError('node %d skin index %r is outside the source domain' % (node_index, index))
            used.add(index)
    return [index for index in range(len(skins)) if index in used]


def source_layer_plan(dump, render, selection_mode):
    """Apply source-only layer policy after complete declaration validation, retaining original morph identities."""
    default_scene = getattr(dump, 'default_scene_index', dump.document.get('defaultSceneIndex', 0))
    if type(default_scene) is not int or not 0 <= default_scene < len(dump.scenes):
        raise ValueError('default scene index %r is outside the source domain' % default_scene)
    animations = getattr(dump, 'animations', dump.document.get('animations') or [])
    morph_nodes = [track.get('nodeIndex') for animation in animations
                   for key in ('morphTracks', 'morphTargetTracks') for track in animation.get(key) or []]
    return rules.layer_plan(dump.nodes, dump.scenes, dump.skins, dump.document.get('layerSets') or [],
                            [bool(primitives) for primitives in render], mode=selection_mode, morph_nodes=morph_nodes)


def selected_draw_membership(dump, selection_mode='Default'):
    """Exact source-ordered drawable identities, derived before looking at GLB names or fidelity."""
    def require_index(value, domain, label):
        if type(value) is not int or not 0 <= value < len(domain):
            raise ValueError('%s index %r is outside the source domain' % (label, value))

    render = rules.source_render_primitives(dump.nodes, dump.meshes, dump.materials)
    plan = source_layer_plan(dump, render, selection_mode)
    selected = {node['meshIndex'] for i, node in enumerate(dump.nodes) if plan['drawsMesh'][i]}
    mesh_indices = [i for i in range(len(dump.meshes)) if i in selected]
    used_materials = set()
    for index in mesh_indices:
        for primitive_index in render[index]:
            material = dump.meshes[index]['primitives'][primitive_index].material_index
            if material is not None:
                require_index(material, dump.materials, 'primitive material')
                used_materials.add(material)
    return {'meshes': mesh_indices, 'primitives': {i: render[i] for i in mesh_indices},
            'materials': [i for i in range(len(dump.materials)) if i in used_materials],
            'skins': selected_skin_indices(dump.nodes, dump.skins, plan['drawsMesh'])}


def check_draw_membership(result, glb, dump, selection_mode='Default'):
    """Require the exact selected source domain and material bindings; return unambiguous source maps on success.

    Names are checked after deriving ordered source identities. They never select an earlier same-named omitted
    resource. Accessor comparisons then use these maps, so exchanging same-named geometry cannot change its oracle.
    """
    check = result.check('draw membership: exact selected meshes, primitives, materials, skins and bindings')
    try:
        selected = selected_draw_membership(dump, selection_mode)
    except ValueError as failure:
        check.fail(Mismatch('draw/source', 'domain', str(failure)))
        return None
    check.data['layerSelection'] = selection_mode
    check.data['selectedSourceMeshes'] = selected['meshes']
    check.data['selectedSourceMaterials'] = selected['materials']
    check.data['selectedSourceSkins'] = selected['skins']
    meshes = glb.json.get('meshes') or []
    materials = glb.json.get('materials') or []
    skins = glb.json.get('skins') or []
    if len(meshes) != len(selected['meshes']):
        check.fail(Mismatch('draw/meshes', 'membership', 'GLB has %d meshes; source selection requires %r' %
                            (len(meshes), selected['meshes'])))
        return None
    if len(materials) != len(selected['materials']):
        check.fail(Mismatch('draw/materials', 'membership', 'GLB has %d materials; source selection requires %r' %
                            (len(materials), selected['materials'])))
        return None
    if len(skins) != len(selected['skins']):
        check.fail(Mismatch('draw/skins', 'membership', 'GLB has %d skins; source selection requires %r' %
                            (len(skins), selected['skins'])))
        return None
    material_output = {source: output for output, source in enumerate(selected['materials'])}
    maps = {'mesh_map': {}, 'primitive_map': {}, 'material_map': {}, 'skin_map': {}}
    for output, source in enumerate(selected['skins']):
        if skins[output].get('name') != dump.skins[source].get('name'):
            check.fail(Mismatch('draw/skins/%d' % output, 'identity',
                                'GLB name %r; selected source skin %d is %r' %
                                (skins[output].get('name'), source, dump.skins[source].get('name'))))
            return None
        maps['skin_map'][output] = source
    for output, source in enumerate(selected['materials']):
        if materials[output].get('name') != dump.materials[source].get('name'):
            check.fail(Mismatch('draw/materials/%d' % output, 'identity',
                                'GLB name %r; selected source material %d is %r' %
                                (materials[output].get('name'), source, dump.materials[source].get('name'))))
            return None
        maps['material_map'][output] = source
    for output, source in enumerate(selected['meshes']):
        mesh, source_mesh = meshes[output], dump.meshes[source]
        if mesh.get('name') != source_mesh['name']:
            check.fail(Mismatch('draw/meshes/%d' % output, 'identity', 'GLB name %r; selected source mesh %d is %r' %
                                (mesh.get('name'), source, source_mesh['name'])))
            return None
        maps['mesh_map'][output] = source
        primitives = mesh.get('primitives') or []
        expected = selected['primitives'][source]
        where = 'draw/meshes/%d/primitives' % output
        if len(primitives) != len(expected):
            check.fail(Mismatch(where, 'membership', 'GLB has %d primitives; selected source mesh %d requires %r' %
                                (len(primitives), source, expected)))
            return None
        for ordinal, original in enumerate(expected):
            primitive, source_primitive = primitives[ordinal], source_mesh['primitives'][original]
            label = '%s/%d' % (where, ordinal)
            name = (primitive.get('extras') or {}).get('multitoolPrimitiveName')
            if name != source_primitive.name:
                check.fail(Mismatch(label, 'identity', 'GLB name %r; selected source primitive %d is %r' %
                                    (name, original, source_primitive.name)))
                return None
            material = primitive.get('material')
            expected_material = material_output.get(source_primitive.material_index)
            if ((material is not None and type(material) is not int) or material != expected_material):
                check.fail(Mismatch(label + '/material', 'binding',
                                    'GLB material %r; source material %r maps to %r' %
                                    (material, source_primitive.material_index, expected_material)))
                return None
            maps['primitive_map'][(output, ordinal)] = (source, original)
    check.ok('%d selected meshes, %d Render primitives and %d bound materials retain exact source membership and bindings' %
             (len(meshes), len(maps['primitive_map']), len(materials)))
    return maps


class GlbDumpPairing:
    """Use independently selected source maps when supplied; legacy isolated comparers retain name-based pairing."""

    def __init__(self, glb, dump, membership=None):
        self.glb = glb
        self.dump = dump
        self.mesh_map = {}
        self.primitive_map = {}
        self.material_map = {}
        self.skin_map = {}
        self.node_offset_ok = None
        if membership is not None:
            self.mesh_map.update(membership['mesh_map'])
            self.primitive_map.update(membership['primitive_map'])
            self.material_map.update(membership['material_map'])
            self.skin_map.update(membership['skin_map'])
            return
        dump_mesh_names = [m['name'] for m in dump.meshes]
        cursor = 0
        for gi, gmesh in enumerate(glb.json.get('meshes', [])):
            wanted = [(p.get('extras') or {}).get('multitoolPrimitiveName') for p in gmesh['primitives']]
            found = None
            for di in range(cursor, len(dump_mesh_names)):
                if dump_mesh_names[di] != gmesh.get('name'):
                    continue
                dump_names = [p.name for p in dump.meshes[di]['primitives']]
                positions = []
                pointer = 0
                for name in wanted:
                    hit = match_in_order(dump_names, name, pointer)
                    if hit is None:
                        positions = None
                        break
                    positions.append(hit)
                    pointer = hit + 1
                if positions is not None:
                    found = (di, positions)
                    break
            if found is None:
                raise OracleError('GLB mesh %d (%r, primitives %r) has no dump mesh with those primitive names' % (gi, gmesh.get('name'), wanted))
            self.mesh_map[gi] = found[0]
            for pi, di_prim in enumerate(found[1]):
                self.primitive_map[(gi, pi)] = (found[0], di_prim)
            cursor = found[0] + 1
        dump_material_names = [m.get('name') for m in dump.materials]
        cursor = 0
        for gi, gmat in enumerate(glb.json.get('materials', [])):
            hit = match_in_order(dump_material_names, gmat.get('name'), cursor)
            if hit is None:
                raise OracleError('GLB material %d (%r) has no dump material of that name after index %d' % (gi, gmat.get('name'), cursor))
            self.material_map[gi] = hit
            cursor = hit + 1
        dump_skin_names = [skin.get('name') for skin in getattr(dump, 'skins', [])]
        cursor = 0
        for output, skin in enumerate(glb.json.get('skins') or []):
            hit = match_in_order(dump_skin_names, skin.get('name'), cursor)
            if hit is None:
                raise OracleError('GLB skin %d (%r) has no dump skin after index %d' %
                                  (output, skin.get('name'), cursor))
            self.skin_map[output] = hit
            cursor = hit + 1


def layer_selection_mode(glb):
    """The layer selection mode the GLB's own fidelity carrier declares (``layers.static-selection``: "Mode X: ..."),
    or None when the carrier has no such row (a document row is never grouped, so a summarized carrier's stored rows
    suffice; a malformed summary is ``check_fidelity``'s to report)."""
    rows, _, _ = carrier_fidelity_rows(glb)
    for row in rows:
        if row.get('reasonCode') == 'layers.static-selection':
            match = re.match(r'Mode (\w+):', row.get('description') or '')
            return match.group(1) if match else None
    return None


def check_nodes(result, glb, dump, pairing=None, selection_mode='Default'):
    """Names and transforms index for index; children, mesh and skin bindings as the writer's static layer selection
    and draw selection declare them (``rules.layer_plan``, from ModelGltfLayers.Plan and ModelGltfDrawSelection.Plan);
    one coordinate parent per kept scene root. A child the writer keeps that the GLB lacks, a child the writer drops
    that the GLB keeps, and a mesh binding present or absent against the rule are all failures."""
    check = result.check('nodes: names, transforms, layer-selected children and mesh bindings, coordinate parents')
    nodes = glb.json.get('nodes', [])
    parents = [n for n in nodes if str(n.get('name', '')).startswith('multitool coordinates/')]
    originals = nodes[:len(nodes) - len(parents)]
    if len(originals) != len(dump.nodes):
        check.fail(Mismatch('nodes', 'count', 'GLB has %d original nodes plus %d coordinate parents; dump has %d nodes' % (len(originals), len(parents), len(dump.nodes))))
        return
    mode = layer_selection_mode(glb)
    check.data['layerSelectionMode'] = mode
    if mode is not None and mode != selection_mode:
        check.fail(Mismatch('layers/selection', 'mode', 'GLB declares %r, invocation requested %r' %
                            (mode, selection_mode)))
        return
    try:
        render = rules.source_render_primitives(dump.nodes, dump.meshes, dump.materials)
        plan = source_layer_plan(dump, render, selection_mode)
        skin_output = {source: output for output, source in enumerate(
            selected_skin_indices(dump.nodes, dump.skins, plan['drawsMesh']))}
    except ValueError as failure:
        check.fail(Mismatch('nodes', 'hierarchy', 'the writer refuses this hierarchy: %s' % failure))
        return
    check.data['layerPlan'] = {'layerSets': len(dump.document.get('layerSets') or []),
                               'nodesNotNeeded': int(sum(1 for v in plan['needed'] if not v)),
                               'childEdgesDropped': int(sum(len(d.get('children') or []) - len(c) for d, c in zip(dump.nodes, plan['children']))),
                               'meshBindingsDropped': int(sum(1 for d, draws in zip(dump.nodes, plan['drawsMesh']) if d.get('meshIndex') is not None and not draws))}
    # A rigid binding supplies the complete world transform, including for ordinary descendants. A disabled
    # ancestor can remain transform-only, and a selected skin can depend on joints outside scene reachability.
    # Neither absence of its own draw nor coincident local matrices proves that native palette composition.
    # Derive this conservative dependency closure solely from the selected source hierarchy and palettes.
    retained = list(plan['reachable'])
    source_parents = [-1] * len(dump.nodes)
    for parent, node in enumerate(dump.nodes):
        for child in node.get('children') or []:
            source_parents[child] = parent
    for source_skin in skin_output:
        skin = dump.skins[source_skin]
        starts = list(skin.get('jointNodeIndices') or [])
        if skin.get('skeletonRootNodeIndex') is not None:
            starts.append(skin['skeletonRootNodeIndex'])
        for start in starts:
            node = start
            while node >= 0 and not retained[node]:
                retained[node] = True
                node = source_parents[node]
    for index, node in enumerate(dump.nodes):
        if retained[index] and node.get('rigidSkinBinding') is not None:
            check.fail(Mismatch('nodes/%d' % index, 'unsupported-verification',
                                'retained rigid skin transform dependency has no independent output expectation'))
            return
    for index, (gnode, dnode) in enumerate(zip(originals, dump.nodes)):
        if gnode.get('name') != dnode.get('name'):
            check.fail(Mismatch('nodes/%d' % index, 'name', 'GLB %r, dump %r' % (gnode.get('name'), dnode.get('name'))))
            return
        trs = dnode.get('localTrs')
        if trs is not None:
            expected = [np.float32(v) for v in trs['translation'] + trs['rotation'] + trs['scale']]
            actual = [np.float32(v) for v in gnode.get('translation', [0, 0, 0]) + gnode.get('rotation', [0, 0, 0, 1]) + gnode.get('scale', [1, 1, 1])]
            if not bits_equal(actual, expected):
                check.fail(Mismatch('nodes/%d' % index, 'trs', 'GLB %r, dump %r' % ([float(a) for a in actual], [float(e) for e in expected])))
                return
        else:
            expected = [np.float32(v) for v in dnode['localTransform']]
            identity = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
            if 'matrix' in gnode:
                if not bits_equal([np.float32(v) for v in gnode['matrix']], expected):
                    check.fail(Mismatch('nodes/%d' % index, 'matrix', 'GLB %r, dump %r' % (gnode['matrix'], dnode['localTransform'])))
                    return
            elif not bits_equal(expected, [np.float32(v) for v in identity]):
                check.fail(Mismatch('nodes/%d' % index, 'matrix', 'GLB node has no transform, dump localTransform is %r' % dnode['localTransform']))
                return
        # Children: the writer keeps only the needed children of a needed node (ModelGltfLayers.Plan lines 126-135)
        # and writes the property only when any remain (SceneGltfBuilder line 141). The dump's list is the source.
        expected_children = plan['children'][index]
        if list(gnode.get('children', [])) != expected_children:
            check.fail(Mismatch('nodes/%d' % index, 'children', 'GLB %r, expected %r (dump %r; layer selection %s)' % (
                gnode.get('children'), expected_children, dnode.get('children'),
                'keeps every child' if expected_children == list(dnode.get('children') or []) else 'drops the children the plan does not need')))
            return
        # Mesh and skin: emitted only for a node the draw selection draws (ModelGltfDrawSelection.Plan lines 99-102 and
        # 150-151, ModelGltfLowering.Nodes lines 224-226); the GLB mesh must be the dump mesh the node binds.
        draws = plan['drawsMesh'][index]
        if ('mesh' in gnode) != draws:
            reason = ('not reachable from the kept scene roots' if not plan['reachable'][index]
                      else 'a disabled layer member kept as transform-only' if not plan['keepMesh'][index]
                      else 'role %r does not draw' % dnode.get('role') if not rules.ordinary_role(dnode.get('role'))
                      else 'its mesh has no Render primitive') if dnode.get('meshIndex') is not None and not draws else ''
            check.fail(Mismatch('nodes/%d' % index, 'mesh', 'GLB mesh %r, dump meshIndex %r; the writer %s%s' % (
                gnode.get('mesh'), dnode.get('meshIndex'), 'draws it' if draws else 'omits it', (': ' + reason) if reason else '')))
            return
        if draws:
            if pairing is not None and pairing.mesh_map.get(gnode['mesh']) != dnode['meshIndex']:
                check.fail(Mismatch('nodes/%d' % index, 'mesh', 'GLB mesh %d pairs with dump mesh %r, node binds dump mesh %r' % (
                    gnode['mesh'], pairing.mesh_map.get(gnode['mesh']), dnode['meshIndex'])))
                return
            expected_skin = skin_output.get(dnode.get('skinIndex'))
            actual_skin = gnode.get('skin')
            if ((actual_skin is not None and type(actual_skin) is not int) or actual_skin != expected_skin):
                check.fail(Mismatch('nodes/%d' % index, 'skin',
                                    'GLB skin %r; source skin %r maps to output skin %r' %
                                    (actual_skin, dnode.get('skinIndex'), expected_skin)))
                return
        elif 'skin' in gnode:
            check.fail(Mismatch('nodes/%d' % index, 'skin', 'GLB binds skin %r on a node that draws no mesh' % gnode.get('skin')))
            return
    # Coordinate parents: one per kept scene root, matrix = orientation * scale(float32 factor).
    scale = 1.0
    mpu = (dump.units or {}).get('metersPerUnit')
    expected, rounded, limitation = rules.coordinate_parent_matrix(mpu, scale, dump.basis)
    check.data['expectedRootMatrix'] = expected
    check.data['roundedFactor'] = rounded
    if limitation:
        check.skip('coordinate plan unsupported: %s' % limitation)
        return
    source_default = dump.default_scene_index
    if type(glb.json.get('scene')) is not int or glb.json['scene'] != source_default:
        check.fail(Mismatch('scenes/default', 'index', 'GLB default scene %r, expected source default %r' %
                            (glb.json.get('scene'), source_default)))
        return
    output_scenes = glb.json.get('scenes') or []
    if len(output_scenes) != len(plan['sceneRoots']):
        check.fail(Mismatch('scenes', 'count', 'GLB has %d scenes; requested %s selection requires %d' %
                            (len(output_scenes), selection_mode, len(plan['sceneRoots']))))
        return
    if not parents:
        check.fail(Mismatch('coordinate-parent', 'absent', 'no "multitool coordinates/<root>" node in the GLB'))
        return
    for scene_index, (scene, expected_roots) in enumerate(zip(output_scenes, plan['sceneRoots'])):
        wrapped = []
        for root in scene.get('nodes') or []:
            if type(root) is not int or not 0 <= root < len(nodes):
                check.fail(Mismatch('scenes/%d/roots' % scene_index, 'index', 'invalid root %r' % root))
                return
            name = str(nodes[root].get('name', ''))
            if not name.startswith('multitool coordinates/') or not name.split('/')[-1].isdigit():
                check.fail(Mismatch('scenes/%d/roots' % scene_index, 'root', 'root %d (%r) is not a coordinate parent' %
                                    (root, name)))
                return
            wrapped.append(int(name.split('/')[-1]))
        if wrapped != expected_roots:
            check.fail(Mismatch('scenes/%d/roots' % scene_index, 'set', 'GLB wraps %r; source selection requires %r' %
                                (wrapped, expected_roots)))
            return
    for pnode in parents:
        matrix = pnode.get('matrix')
        if matrix is None:
            check.fail(Mismatch('coordinate-parent', 'matrix', '%r has no matrix property' % pnode.get('name')))
            return
        if not bits_equal([np.float32(v) for v in matrix], [np.float32(v) for v in expected]):
            check.fail(Mismatch('coordinate-parent', 'matrix', '%r has %r, expected %r' % (pnode.get('name'), matrix, expected)))
            return
        original = int(pnode['name'].split('/')[-1])
        if list(pnode.get('children', [])) != [original]:
            check.fail(Mismatch('coordinate-parent', 'children', '%r wraps %r, expected [%d]' % (pnode.get('name'), pnode.get('children'), original)))
            return
    check.ok('%d nodes (%d child edges and %d mesh bindings dropped by the layer selection), %d coordinate parents with matrix %s (factor %r on the parent, not on vertices)' % (
        len(originals), check.data['layerPlan']['childEdgesDropped'], check.data['layerPlan']['meshBindingsDropped'], len(parents), expected, rounded))


PLACEHOLDER_NORMAL = np.array([0.0, 1.0, 0.0], dtype=np.float32)  # Vector3.UnitY, SceneVertexNormals.cs line 141
PLACEHOLDER_STREAM = 'NORMAL (unreferenced zero-normal placeholders, expected (0, 1, 0))'
TANGENT_STREAM = 'TANGENT'
# The unreferenced zero-direction tangent lanes, compared as their own stream after the other TANGENT lanes
# (ModelGltfGeometry.NormalizeTangents line 281, pinned Shared 591d083: new Vector4(1, 0, 0, value.W)).
TANGENT_PLACEHOLDER_STREAM = 'TANGENT (unreferenced zero-tangent placeholders, expected (1, 0, 0, w))'
# A reconstructed normal is ((float)(x / length), (float)(y / length), (float)(z / length)) of a double unit direction
# (SceneMissingNormalAccumulator.Normalize, lines 64-74). Each float32 rounding carries a relative error of at most
# 2^-24, so the squared length measured in double from the stored float32 components deviates from 1 by at most
# 2 * 2^-24 + 3 * 2^-48 plus the double direction's own error (a few 2^-53): below 2^-23 = 1.19e-7. The check allows
# 2^-22 (2.38e-7), twice that bound. np.allclose with its defaults (used until 2026-09-24) admitted |squared - 1| up to
# 1e-6 + 1e-5, and so a lane scaled by 1 + 5.5e-6, which no float32 rounding of a unit direction can produce.
RECONSTRUCTED_UNIT_TOLERANCE = 2.0 ** -22


def zero_normal_lanes(prim):
    """The zero-normal lanes of a dump primitive and which of them a triangle references.

    SceneVertexNormals.ReconstructMissing (lines 99-154, fillUnreferenced true from ModelGltfGeometry lines 199-200):
    a lane is zero when its normal equals Vector3.Zero (line 115; -0 counts), ``referenced`` is marked for every
    index of every triangle, degenerate triangles included (lines 119-130); an unreferenced zero lane receives
    Vector3.UnitY (lines 139-144) and is counted as ``unreferencedCount``; a referenced zero lane is reconstructed
    from area-weighted incident triangles (line 145), or the item is refused when the area sum is zero.

    The reference marking is ``writer_rules.referenced_vertices``, the rule the tangent placeholders use as well
    (ModelGltfGeometry.ReferencedVertices, pinned Shared 591d083); an index outside the vertex domain raises there.

    Returns (zero mask, referenced mask) over the vertex lanes; Flat normal mode has no zero lanes to fill (the writer
    skips the vertex scan, ModelGltfGeometry line 180), so both masks are all False there."""
    count = prim.vertex_count
    zero = np.zeros(count, dtype=bool)
    referenced = np.zeros(count, dtype=bool)
    if prim.normal_mode == 'Flat':
        return zero, referenced
    n = prim.normals.astype(np.float64)
    zero = ((n[:, 0] * n[:, 0] + n[:, 1] * n[:, 1]) + n[:, 2] * n[:, 2]) == 0
    referenced = rules.referenced_vertices(prim.indices, count)
    return zero, referenced


def manifest_tangent_refusal(partial_reasons):
    """Which writer's tangent-basis refusal text (``writer_rules.TANGENT_REFUSAL_TEXTS``) the manifest's
    ``partialReasons`` quote: 'Shared 591d083', 'Shared 0fe3212', or None when they quote neither (or were not
    recorded). The artifacts manifest names no writer pin, so this is the evidence of which rule refused."""
    for pin, text in rules.TANGENT_REFUSAL_TEXTS:
        if any(text in str(reason) for reason in partial_reasons or ()):
            return pin
    return None


def dump_refusal_evidence(dump, partial_reasons=None):
    """What the dump says about a GLB the writer refused: the primitives whose tangents carry an invalid lane
    (``geometry.tangent-basis-unsupported``, no GLB written; at pinned Shared 591d083 a zero direction is invalid only
    when an index references its slot), those whose tangents the writer would normalize (a GLB is written, with
    ``geometry.tangents-normalized``) and those carrying unreferenced zero-direction lanes the writer fills with
    (1, 0, 0, w) (a GLB is written, with ``geometry.unreferenced-tangents-filled``). Recorded on a partial sample so a
    refusal can be tied to the rule that predicts it; the writer's other admission limits are not reproduced here.

    The artifacts manifest does not name the writer pin that produced it, so the evidence also records, as
    diagnostics, what the PREVIOUS pin's rule decides (``previousPinRule``: Shared 0fe3212 refused every zero-direction
    lane, referenced or not, ``writer_rules.previous_pin_invalid_tangents``) and which writer's tangent-basis refusal
    text the manifest's ``partialReasons`` quote (``manifestQuotesTangentRefusal``), so a receipt over an older
    writer's artifacts does not describe that writer's tangent refusal as absent."""
    invalid, changed, placeholders, previous = [], [], [], []
    for mi, mesh in enumerate(dump.meshes):
        for pi, prim in enumerate(mesh['primitives']):
            if prim.tangents is None:
                continue
            plan = rules.tangent_plan(prim.tangents, prim.indices)
            label = 'meshes/%d/primitives/%d (%s)' % (mi, pi, prim.name)
            if plan['invalidCount']:
                invalid.append({'primitive': label, 'invalidLanes': plan['invalidCount']})
            else:
                if plan['normalizedCount']:
                    changed.append({'primitive': label, 'maxDegrees': plan['maxDegrees']})
                if plan['unreferencedCount']:
                    placeholders.append({'primitive': label, 'placeholderLanes': plan['unreferencedCount']})
            previous_invalid = rules.previous_pin_invalid_tangents(prim.tangents)
            if previous_invalid:
                previous.append({'primitive': label, 'invalidLanes': previous_invalid})
    return {'invalidTangentPrimitives': invalid, 'normalizedTangentPrimitives': changed,
            'placeholderTangentPrimitives': placeholders, 'refusalPredictedByTangents': bool(invalid),
            'previousPinRule': {'pin': 'Shared 0fe3212', 'invalidTangentPrimitives': previous, 'refusalPredictedByTangents': bool(previous)},
            'manifestQuotesTangentRefusal': manifest_tangent_refusal(partial_reasons)}


def check_geometry(result, glb, dump, pairing, allow_signed_zero=False):
    """Bit-exact by default: the writer copies float bits verbatim (SceneGltfBuilder.cs lines 428-433) and the dump
    keeps the sign of zero, so a -0/+0 difference is a mismatch unless ``allow_signed_zero`` is passed explicitly."""
    check = result.check('accessors: positions, normals, colors, UVs, tangents, indices, skins, morphs')
    signed_zero_only = 0
    streams = 0
    colors_not_compared = []
    for gi, gmesh in enumerate(glb.json.get('meshes', [])):
        for pi, gprim in enumerate(gmesh['primitives']):
            di, dpi = pairing.primitive_map[(gi, pi)]
            prim = dump.meshes[di]['primitives'][dpi]
            label = 'meshes/%d/primitives/%d (%s)' % (gi, pi, prim.name)
            attributes = gprim['attributes']
            if gprim.get('mode', 4) != 4:
                check.fail(Mismatch(label, 'mode', 'primitive mode %r is not TRIANGLES' % gprim.get('mode')))
                return

            def compare_float(name, actual, expected):
                nonlocal signed_zero_only, streams
                streams += 1
                mismatch = first_bit_mismatch(actual, expected, label + '/' + name)
                if mismatch is None:
                    return True
                a = np.ascontiguousarray(actual, dtype=np.float32)
                e = np.ascontiguousarray(expected, dtype=np.float32)
                if a.shape == e.shape and np.array_equal(a, e) and allow_signed_zero:
                    signed_zero_only += int((a.view(np.uint32) != e.view(np.uint32)).sum())
                    return True
                check.fail(mismatch)
                return False

            if not compare_float('POSITION', glb.accessor(attributes['POSITION']), prim.positions):
                return
            expected_normals, max_degrees, changed, zero = rules.normalize_normals(prim.normals, prim.normal_mode)
            if expected_normals is None:
                if 'NORMAL' in attributes:
                    check.fail(Mismatch(label + '/NORMAL', 'presence', 'Flat normal mode but a NORMAL accessor is present'))
                    return
            else:
                if 'NORMAL' not in attributes:
                    check.fail(Mismatch(label + '/NORMAL', 'presence', 'NORMAL accessor absent'))
                    return
                actual = glb.accessor(attributes['NORMAL'])
                if zero:
                    # SceneVertexNormals.ReconstructMissing with fillUnreferenced: a zero lane no triangle index
                    # references is exactly UnitY; a referenced zero lane is reconstructed (unit length, the recipe
                    # itself not reproduced); every other lane is the normalized source lane.
                    zero_mask, referenced = zero_normal_lanes(prim)
                    keep = ~zero_mask
                    if not compare_float('NORMAL (non-zero source lanes)', actual[keep], expected_normals[keep]):
                        return
                    placeholder = zero_mask & ~referenced
                    reconstructed = zero_mask & referenced
                    if placeholder.any():
                        expected_placeholders = np.tile(PLACEHOLDER_NORMAL, (int(placeholder.sum()), 1))
                        if not compare_float(PLACEHOLDER_STREAM, actual[placeholder], expected_placeholders):
                            return
                    lanes = actual[reconstructed].astype(np.float64)
                    lengths = (lanes[:, 0] * lanes[:, 0] + lanes[:, 1] * lanes[:, 1]) + lanes[:, 2] * lanes[:, 2]
                    unit = bool(np.isfinite(lengths).all() and (np.abs(lengths - 1) <= RECONSTRUCTED_UNIT_TOLERANCE).all()) if reconstructed.any() else True
                    check.data.setdefault('reconstructedNormals', []).append({
                        'primitive': label, 'count': len(zero), 'unreferenced': int(placeholder.sum()),
                        'reconstructed': int(reconstructed.sum()), 'unitLength': unit})
                    if not unit:
                        worst = int(np.argmax(np.abs(lengths - 1))) if lengths.size else 0
                        lane = int(np.flatnonzero(reconstructed)[worst])
                        check.fail(Mismatch(label + '/NORMAL (referenced zero-normal lanes, reconstructed)', 'unit-length',
                                            'lane %d has squared length %r; a reconstructed normal must be unit length within %r of squared length (the float32 rounding bound of a double unit direction)'
                                            % (lane, float(lengths[worst]), RECONSTRUCTED_UNIT_TOLERANCE)))
                        return
                elif not compare_float('NORMAL', actual, expected_normals):
                    return
                check.data.setdefault('normalsMaxDegrees', {})[label] = max_degrees
            expected_colors, color_path = rules.expected_primary_colors(prim)
            encoding = 'FloatingPoint' if color_path == 'attribute' else prim.color_encoding
            if prim.material_index is not None and rules.writes_unit_vertex_alpha(dump.materials[prim.material_index]):
                # Shared 8ca8c5e2 fix 5 (ModelGltfPrimitives.ApplyCore lines 233-258): the consuming material declares
                # that vertex alpha is not opacity, so every COLOR_0 alpha is written as one and RGB is unchanged.
                replaced = int((expected_colors[:, 3] != 1).sum())
                expected_colors = expected_colors.copy()
                expected_colors[:, 3] = 1
                check.data.setdefault('unitVertexAlpha', []).append({'primitive': label, 'material': prim.material_index,
                                                                     'replacedAlphas': replaced})
            if 'COLOR_0' not in attributes:
                check.fail(Mismatch(label + '/COLOR_0', 'presence', 'COLOR_0 accessor absent'))
                return
            color_accessor = glb.json['accessors'][attributes['COLOR_0']]
            consuming = dump.materials[prim.material_index] if prim.material_index is not None else {}
            image_plan, _ = image_material_plan(consuming)
            proved_lit_fallback = image_plan is not None and image_plan['recipe'] == 'brightness-alpha'
            if rules.blend_plan_applies(consuming) and not proved_lit_fallback:
                # ModelGltfBlendPreparation (line 69): on the transmission route COLOR_0 carries tint/coverage as float,
                # not a copy of the attribute; on the lit fallback it is unchanged. Compare, and when the copy does not
                # hold, record the stream as not compared rather than as a writer mismatch.
                stored = glb.accessor(attributes['COLOR_0'])
                if encoding == 'FloatingPoint' and color_accessor['componentType'] == 5126:
                    same = first_bit_mismatch(stored, expected_colors, label + '/COLOR_0') is None
                elif encoding != 'FloatingPoint' and color_accessor['componentType'] != 5126:
                    same = first_int_mismatch(stored, rules.encode_color_bytes(expected_colors, encoding), label + '/COLOR_0') is None
                else:
                    same = False
                if same:
                    streams += 1
                else:
                    colors_not_compared.append({'primitive': label, 'material': prim.material_index,
                                                'note': 'blend route (ModelGltfBlendPreparation): COLOR_0 may carry transmission tint, not the attribute'})
            elif encoding == 'FloatingPoint':
                if color_accessor['componentType'] != 5126:
                    check.fail(Mismatch(label + '/COLOR_0', 'type', 'componentType %d, expected FLOAT' % color_accessor['componentType']))
                    return
                if not compare_float('COLOR_0', glb.accessor(attributes['COLOR_0']), expected_colors):
                    return
            else:
                stored = glb.accessor(attributes['COLOR_0'])
                mismatch = first_int_mismatch(stored, rules.encode_color_bytes(expected_colors, encoding), label + '/COLOR_0')
                streams += 1
                if mismatch:
                    check.fail(mismatch)
                    return
            if not compare_float('TEXCOORD_0', glb.accessor(attributes['TEXCOORD_0']), prim.uv0):
                return
            for set_index, values in enumerate(prim.additional_uvs):
                key = 'TEXCOORD_%d' % (set_index + 1)
                if key not in attributes:
                    check.fail(Mismatch(label + '/' + key, 'presence', 'accessor absent'))
                    return
                if not compare_float(key, glb.accessor(attributes[key]), values):
                    return
            if prim.tangents is not None:
                # ModelGltfGeometry.NormalizeTangents (pinned Shared 591d083): a lane outside the float32 unit
                # tolerance is normalized in double (handedness kept); a zero-direction lane no index references is
                # filled with (1, 0, 0, w); an invalid lane (a REFERENCED zero direction, a nonfinite direction, a w
                # other than exactly +1/-1) makes the item Unsupported, so no GLB should exist.
                plan = rules.tangent_plan(prim.tangents, prim.indices)
                if plan['invalidCount']:
                    check.data.setdefault('invalidTangentLanes', {})[label] = plan['invalidCount']
                    check.fail(Mismatch(label + '/TANGENT', 'unsupported',
                                        '%d tangent lane(s) have a referenced zero direction, a nonfinite direction or a handedness other than exactly +1/-1: '
                                        'the writer declares geometry.tangent-basis-unsupported and writes no GLB, yet this GLB exists' % plan['invalidCount']))
                    return
                if 'TANGENT' not in attributes:
                    check.fail(Mismatch(label + '/TANGENT', 'presence', 'accessor absent'))
                    return
                actual = glb.accessor(attributes['TANGENT'])
                expected_tangents = plan['expected']
                placeholder = plan['placeholder']
                if placeholder.any() and actual.shape == expected_tangents.shape:
                    # The authored lanes first, under the stream label the w-flip control is judged on; then the
                    # placeholder lanes as their own stream, which only the exact (1, 0, 0, w) comparison can fail.
                    # A subset mismatch names its position in the subset; the accessor lane is appended.
                    for stream, mask in ((TANGENT_STREAM, ~placeholder), (TANGENT_PLACEHOLDER_STREAM, placeholder)):
                        if compare_float(stream, actual[mask], expected_tangents[mask]):
                            continue
                        differs = np.ascontiguousarray(actual[mask], dtype=np.float32).view(np.uint32) != \
                            np.ascontiguousarray(expected_tangents[mask], dtype=np.float32).view(np.uint32)
                        check.mismatches[-1].detail += ' (accessor lane %d; %d placeholder lane(s) compared separately)' % (
                            int(np.flatnonzero(mask)[int(np.argwhere(differs)[0][0])]), int(placeholder.sum()))
                        return
                elif not compare_float(TANGENT_STREAM, actual, expected_tangents):
                    return
                check.data.setdefault('tangentsMaxDegrees', {})[label] = plan['maxDegrees']
                check.data.setdefault('tangentsChanged', {})[label] = plan['changed']
                if plan['unreferencedCount']:
                    check.data.setdefault('tangentPlaceholders', []).append({
                        'primitive': label, 'placeholderLanes': plan['unreferencedCount'], 'normalizedLanes': plan['normalizedCount'],
                        'lanes': [int(i) for i in np.flatnonzero(placeholder)[:64]],
                        'handedness': {'+1': int((expected_tangents[placeholder, 3] == 1).sum()), '-1': int((expected_tangents[placeholder, 3] == -1).sum())}})
            elif 'TANGENT' in attributes:
                check.fail(Mismatch(label + '/TANGENT', 'presence', 'GLB has tangents, dump has none'))
                return
            # Indices, with the clockwise reversal declared by the consuming material.
            material = dump.materials[prim.material_index] if prim.material_index is not None else {}
            reverse = (material.get('renderState') or {}).get('frontFace') == 'Clockwise'
            expected_indices = rules.reverse_indices(prim.indices) if reverse else prim.indices
            actual_indices = glb.accessor(gprim['indices']).reshape(-1)
            index_accessor = glb.json['accessors'][gprim['indices']]
            expect_short = bool((prim.indices < 65535).all())
            if expect_short != (index_accessor['componentType'] == 5123):
                check.fail(Mismatch(label + '/indices', 'type', 'componentType %d; every index below 65535: %s' % (index_accessor['componentType'], expect_short)))
                return
            mismatch = first_int_mismatch(actual_indices, expected_indices, label + '/indices' + (' (reversed)' if reverse else ''))
            streams += 1
            if mismatch:
                check.fail(mismatch)
                return
            # Skin influences.
            if prim.influences_per_vertex:
                # Signed lanes (Shared c1adabed) and duplicate positive joints (8ca8c5e2 fix 4) are lowered as
                # rules.glb_written_weights restates; a vertex the writer cannot lower refuses the item, so a GLB beside
                # it fails here.
                expected_weights, max_sum_error, lane_info = rules.glb_written_weights(
                    prim.weights, prim.joint_indices, prim.influences_per_vertex, prim.vertex_count)
                if lane_info['unsupportedVertices']:
                    check.fail(Mismatch(label + '/WEIGHTS', 'unsupported',
                                        '%d vertices cannot be lowered (first %r); the writer refuses the item, but a GLB exists'
                                        % (lane_info['unsupportedVertices'], lane_info['firstUnsupported'])))
                    return
                if lane_info['signedVertices'] or lane_info['mergedVertices']:
                    check.data.setdefault('loweredSkinLanes', {})[label] = {
                        'signedVertices': lane_info['signedVertices'], 'mergedVertices': lane_info['mergedVertices']}
                sets = rules.joint_weight_sets(prim.joint_indices, expected_weights, prim.influences_per_vertex, prim.vertex_count)
                for s, (joints, weights) in enumerate(sets):
                    jk, wk = 'JOINTS_%d' % s, 'WEIGHTS_%d' % s
                    if jk not in attributes or wk not in attributes:
                        check.fail(Mismatch(label, 'presence', '%s/%s absent for %d influences per vertex' % (jk, wk, prim.influences_per_vertex)))
                        return
                    mismatch = first_int_mismatch(glb.accessor(attributes[jk]), joints, label + '/' + jk)
                    streams += 1
                    if mismatch:
                        check.fail(mismatch)
                        return
                    if not compare_float(wk, glb.accessor(attributes[wk]), weights):
                        return
                check.data.setdefault('weightSumMaxError', {})[label] = max_sum_error
            elif any(k.startswith('JOINTS_') for k in attributes):
                check.fail(Mismatch(label, 'presence', 'GLB has JOINTS but the dump primitive has no influences'))
                return
            # Morph targets.
            targets = gprim.get('targets', [])
            if len(targets) != len(prim.morph_targets):
                check.fail(Mismatch(label + '/targets', 'count', 'GLB %d, dump %d' % (len(targets), len(prim.morph_targets))))
                return
            for ti, (gtarget, dtarget) in enumerate(zip(targets, prim.morph_targets)):
                tlabel = '%s/targets/%d' % (label, ti)
                expected_positions = dtarget['positionDeltas'] if dtarget['absolutePositions'] is None \
                    else rules.absolute_morph_deltas(prim.positions, dtarget['absolutePositions'])
                if not compare_float('targets/%d/POSITION' % ti, glb.accessor(gtarget['POSITION']), expected_positions):
                    return
                for key, values in (('NORMAL', dtarget['normalDeltas']), ('TANGENT', dtarget['tangentDeltas'])):
                    if values is None:
                        if key in gtarget:
                            check.fail(Mismatch(tlabel + '/' + key, 'presence', 'GLB target has %s, dump has none' % key))
                            return
                        continue
                    if key not in gtarget:
                        check.fail(Mismatch(tlabel + '/' + key, 'presence', 'absent'))
                        return
                    if not compare_float('targets/%d/%s' % (ti, key), glb.accessor(gtarget[key]), values):
                        return
    # Skins: joints and inverse bind matrices.
    gskins = glb.json.get('skins', [])
    for si, gskin in enumerate(gskins):
        hit = pairing.skin_map.get(si)
        if hit is None:
            check.fail(Mismatch('skins/%d' % si, 'identity', 'no independently paired source skin'))
            return
        dskin = dump.skins[hit]
        if list(gskin['joints']) != list(dskin['jointNodeIndices']):
            check.fail(Mismatch('skins/%d' % si, 'joints', 'GLB %r, dump %r' % (gskin['joints'], dskin['jointNodeIndices'])))
            return
        if dskin.get('skeletonRootNodeIndex') is not None and gskin.get('skeleton') != dskin['skeletonRootNodeIndex']:
            check.fail(Mismatch('skins/%d' % si, 'skeleton', 'GLB %r, dump %r' % (gskin.get('skeleton'), dskin['skeletonRootNodeIndex'])))
            return
        binds = dskin.get('inverseBindMatrices') or []
        if dskin.get('bindMode') == 'JointLocalIdentity' and not binds:
            binds = [[1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]] * len(dskin['jointNodeIndices'])
        expected = np.array(binds, dtype=np.float64).astype(np.float32).reshape(-1, 16)
        if 'inverseBindMatrices' not in gskin:
            check.fail(Mismatch('skins/%d' % si, 'inverseBindMatrices', 'absent'))
            return
        if not compare_float('skins/%d/inverseBindMatrices' % si, glb.accessor(gskin['inverseBindMatrices']).reshape(-1, 16), expected):
            return
    check.data['streamsCompared'] = streams
    check.data['signedZeroOnlyDifferences'] = signed_zero_only
    check.data['colorsNotCompared'] = colors_not_compared
    check.ok('%d streams bit-exact after the declared conversions' % streams
             + (' (%d components differ only in the sign of zero, tolerated by request)' % signed_zero_only if signed_zero_only else '')
             + (', %d COLOR_0 streams not compared (blend route)' % len(colors_not_compared) if colors_not_compared else ''))


def check_materials(result, glb, dump, pairing):
    check = result.check('materials: alpha mode and cutoff, roughness, double-sided, factors')
    for gi, gmat in enumerate(glb.json.get('materials', [])):
        dmat = dump.materials[pairing.material_map[gi]]
        label = 'materials/%d (%s)' % (gi, gmat.get('name'))
        state = dmat.get('renderState')
        if rules.mask_rule_applies(state):
            raw = state['alphaTest']['rawReference']
            expected = rules.alpha_cutoff_eight_bit_greater(raw)
            if gmat.get('alphaMode') != 'MASK':
                check.fail(Mismatch(label + '/alphaMode', 'value', 'got %r, expected MASK for Greater(%d)' % (gmat.get('alphaMode'), raw)))
                return
            actual = f32(gmat.get('alphaCutoff', 0.5))
            if actual != expected:
                check.fail(Mismatch(label + '/alphaCutoff', 'value', 'got %r, expected (T+0.5)/255 = %r for T=%d' % (actual, expected, raw)))
                return
            check.data.setdefault('maskCutoff', {})[label] = {'raw': raw, 'cutoff': expected}
        source = dmat.get('source') or {}
        pbr = gmat.get('pbrMetallicRoughness') or {}
        # SceneMaterialSummary derives Unlit from the source, and SceneGltfBuilder.InitializeUnlit writes the
        # extension as an empty object. Its presence, never that object's truthiness, identifies an unlit output.
        # Check the source independently so removing the extension cannot turn off these lighting checks. Blend
        # lowering can replace an unlit source with PBR transmission; this separate route is not re-derived here.
        unlit = 'KHR_materials_unlit' in (gmat.get('extensions') or {})
        blend_route = rules.blend_plan_applies(dmat)
        image_plan, _ = image_material_plan(dmat)
        proved_lit_fallback = image_plan is not None and image_plan['recipe'] == 'brightness-alpha'
        expected_unlit = bool(source.get('unlit') if dmat.get('source') is not None else dmat.get('unlit'))
        if (not blend_route or proved_lit_fallback) and unlit != expected_unlit:
            check.fail(Mismatch(label + '/KHR_materials_unlit', 'presence',
                                'extension present %r, expected %r from the source material' % (unlit, expected_unlit)))
            return
        if blend_route and not proved_lit_fallback:
            check.data.setdefault('unlitNotCompared', []).append(gi)
        if proved_lit_fallback and gmat.get('alphaMode') != 'BLEND':
            check.fail(Mismatch(label + '/alphaMode', 'value', 'source-selected lit brightness-alpha fallback requires BLEND'))
            return
        omit_lighting_factors = not blend_route and expected_unlit
        gloss = source.get('glossiness')
        if gloss is not None and gloss >= 0 and not omit_lighting_factors:
            expected = rules.roughness_from_glossiness(gloss)
            actual = f32(pbr.get('roughnessFactor', 1.0))
            if actual != expected:
                check.fail(Mismatch(label + '/roughnessFactor', 'value', 'got %r, expected sqrt(2/(g+2)) = %r for g=%r' % (actual, expected, gloss)))
                return
        if bool(gmat.get('doubleSided', False)) != rules.expected_double_sided(dmat):
            check.fail(Mismatch(label + '/doubleSided', 'value', 'got %r, expected %r' % (gmat.get('doubleSided', False), rules.expected_double_sided(dmat))))
            return
        base = [f32(v) for v in pbr.get('baseColorFactor', [1, 1, 1, 1])]
        base_source = image_plan['material'] if image_plan is not None else dmat
        expected_base = base_source.get('baseColor', [1, 1, 1, 1])
        if not bits_equal(base, [f32(v) for v in expected_base]):
            check.fail(Mismatch(label + '/baseColorFactor', 'value', 'got %r, expected %r' % (base, expected_base)))
            return
        if not omit_lighting_factors:
            metallic = f32(pbr.get('metallicFactor', 1.0))
            if metallic != f32(dmat.get('metallicFactor', 1.0) if dmat.get('metallicFactor') is not None else 1.0):
                check.fail(Mismatch(label + '/metallicFactor', 'value', 'got %r, expected %r' % (metallic, dmat.get('metallicFactor'))))
                return
        if image_plan is not None and image_plan['sourceProgram'] and not omit_lighting_factors and not blend_route:
            mismatch = source_program_factor_mismatch(gmat, image_plan, dump, label)
            if mismatch is not None:
                check.fail(mismatch)
                return
            check.data.setdefault('sourceProgramFactors', {})[label] = image_plan['factors']
    check.ok('%d materials' % len(glb.json.get('materials', [])))


def source_program_factor_mismatch(gmat, plan, dump, label):
    """The specular and emissive factors of a qualified source program, re-derived from its layers
    (``writer_rules._summary_projection``: Core SceneMaterialSummary.Derive lines 76-95 and 131-144, Emission lines
    211-235), against the GLB the way SceneGltfBuilder.AddMaterials writes them (Shared 4b9b26f4 SceneGltfBuilder.cs
    lines 320-323: KHR_materials_specular exists when the portable material keeps a specular texture, a specular
    color other than one, or, under MetallicRoughness lighting, a specular factor other than one; lines 357-367 write
    the factor and color; lines 369-377 write emissiveFactor and KHR_materials_emissive_strength, glTF defaults
    [0, 0, 0] and 1 when absent). A specular texture whose image is unresolved is omitted (ModelGltfMaterials.Clone
    lines 784-785), and so is a packed companion whose normal image is unresolved (owner ruling D-2,
    ``rules.orphaned_companion``), so neither opens the extension. Returns a Mismatch or None."""
    factors = plan['factors']
    source = plan['material'].get('source') or {}
    extensions = gmat.get('extensions') or {}
    specular = extensions.get('KHR_materials_specular')
    texture = plan['material'].get('specularTexture')
    orphaned = rules.orphaned_companion(plan.get('sourcePacked', plan['packed'])[0],
                                        {'normal': plan['material'].get('normalTexture'), 'specular': texture},
                                        dump.images)
    kept_texture = texture is not None and not rules.binding_unresolved(dump.images, texture) and not orphaned
    lighting = 'MetallicRoughness' if source.get('lightingModel') in ('Phong', 'BlinnPhong') else source.get('lightingModel')
    has_specular = (kept_texture or factors['specularColorFactor'] != [1.0, 1.0, 1.0] or
                    (lighting == 'MetallicRoughness' and factors['specularFactor'] != 1))
    if has_specular != (specular is not None):
        return Mismatch(label + '/KHR_materials_specular', 'presence', 'extension present %r, the source program expects %r '
                        '(texture kept %r, color %r, factor %r, lighting %s)' % (specular is not None, has_specular, kept_texture,
                        factors['specularColorFactor'], factors['specularFactor'], lighting))
    if specular is not None:
        actual = f32(specular.get('specularFactor', 1.0))
        if actual != f32(factors['specularFactor']):
            return Mismatch(label + '/specularFactor', 'value', 'got %r, the source program projects %r' % (actual, factors['specularFactor']))
        actual = [f32(v) for v in specular.get('specularColorFactor', [1.0, 1.0, 1.0])]
        if not bits_equal(actual, [f32(v) for v in factors['specularColorFactor']]):
            return Mismatch(label + '/specularColorFactor', 'value', 'got %r, the source program projects %r'
                            % (actual, factors['specularColorFactor']))
    actual = [f32(v) for v in gmat.get('emissiveFactor', [0.0, 0.0, 0.0])]
    if not bits_equal(actual, [f32(v) for v in factors['emissiveFactor']]):
        return Mismatch(label + '/emissiveFactor', 'value', 'got %r, the source program projects %r' % (actual, factors['emissiveFactor']))
    actual = f32((extensions.get('KHR_materials_emissive_strength') or {}).get('emissiveStrength', 1.0))
    if actual != f32(factors['emissiveStrength']):
        return Mismatch(label + '/emissiveStrength', 'value', 'got %r, the source program projects %r' % (actual, factors['emissiveStrength']))
    return None


def decode_payload(payload):
    """RGBA8 of one dump payload: ``dds_decode`` for a DDS container, Pillow otherwise. Returns (rgba, decode notes).
    A payload neither decoder can read raises OracleError (the oracle's limitation, recorded as such)."""
    container = (payload['container'] or '').lower()
    if 'dds' in container:
        return dds_decode.decode(payload['bytes'])
    from PIL import Image
    try:
        with Image.open(io.BytesIO(payload['bytes'])) as im:
            im.load()
            rgba = np.asarray(im.convert('RGBA'), dtype=np.uint8)
    except Exception as failure:  # noqa: BLE001 - Pillow's refusal is what the receipt must record
        raise OracleError('Pillow could not decode the %s payload: %s' % (container or 'unknown', failure)) from failure
    return rgba, {'format': container, 'decoder': 'pillow'}


def companion_packed(gmat, dmat):
    """Whether the writer packed the specular companion, on the writer's own evidence: the single non-alpha Specular
    layer exists (``rules.packed_specular_layer``) AND the GLB material binds KHR_materials_specular.specularTexture.
    ModelGltfNormalCompanion.Derive falls back to the strict summary, which binds no specular texture, when the
    candidate carries an issue on that layer; then the normal role must not pack. Returns (layer index, channel)."""
    layer_index, channel = rules.packed_specular_layer(dmat)
    if layer_index is None:
        return None, 'Alpha'
    binding = ((gmat.get('extensions') or {}).get('KHR_materials_specular') or {}).get('specularTexture')
    if binding is None:
        return None, 'Alpha'
    return layer_index, channel


def expected_image_pixels(dump, dmat, role, dump_image_index, packed=None, recipe=None):
    """The pixels the writer declares for one binding: decode, BC5 Z, and for the normal role (and the specular role
    when it rebinds to the prepared normal) the green inversion and companion packing. Returns (rgba, notes dict).

    ``packed`` is the (layer index, channel) pair of the packed companion: hop B passes the decision
    ``image_material_plan`` re-derives from the source layers (``writer_rules.writer_layer_plan``); hop E passes
    ``companion_packed``. None falls back to the layer shape alone (``rules.packed_specular_layer``). The normal
    green convention is the source's (SceneMaterial.NormalGreen is Source?.NormalGreen, Core SceneMaterial.cs line 73),
    which ``image_material_plan`` copies onto the material it projects."""
    image = dump.images[dump_image_index]
    payload, selection = image.writer_selected_payload()
    if payload is None:
        raise OracleError('image %d has no payload (%s)' % (dump_image_index, selection))
    notes = {'selection': selection, 'container': payload['container'], 'sha256': payload['sha256']}
    rgba, notes['decode'] = decode_payload(payload)
    if recipe == 'brightness-alpha':
        if image.display_transforms:
            raise OracleError('brightness-alpha with source display transforms has not been independently qualified')
        # The documented fallback preserves stored RGB bytes and REPLACES authored alpha with max(R,G,B).
        # It does not use luminance weights, linearize RGB, premultiply, or multiply the old alpha.
        output = rgba.copy()
        output[:, :, 3] = np.maximum(np.maximum(rgba[:, :, 0], rgba[:, :, 1]), rgba[:, :, 2])
        notes['derivedRecipe'] = 'brightness-alpha: RGB unchanged; A=max(stored R,G,B); source alpha replaced'
        return output, notes
    for transform in image.display_transforms:
        if transform.get('kind') == 'normalZReconstruction' and not transform.get('inputSigned'):
            rgba, observed = rules.reconstruct_normal_z(rgba, bool(transform.get('positiveZ')))
            notes['normalZObserved'] = observed
    if role in ('normal', 'specular') and dmat.get('normalTexture') is not None:
        green = (dmat.get('normalGreen') or (dmat.get('source') or {}).get('normalGreen') or {})
        green_down = green.get('green') == 'Down'
        layer_index, channel = packed if packed is not None else rules.packed_specular_layer(dmat)
        companion = None
        if layer_index is not None:
            binding = dmat['source']['layers'][layer_index]['binding']
            companion_image = dump.images[binding['imageIndex']]
            cpayload, cselection = companion_image.writer_selected_payload()
            if cpayload is None:
                raise OracleError('companion image %d has no payload (%s)' % (binding['imageIndex'], cselection))
            companion, _ = decode_payload(cpayload)
            for transform in companion_image.display_transforms:
                if transform.get('kind') == 'normalZReconstruction' and not transform.get('inputSigned'):
                    companion, _ = rules.reconstruct_normal_z(companion, bool(transform.get('positiveZ')))
            if companion.shape[:2] != rgba.shape[:2]:
                # ModelGltfNormalMaps.Apply (Shared 4b9b26f4 lines 86-88): unequal dimensions refuse; nothing resamples.
                raise OracleError('normal image %s and companion image %s differ in size; the writer refuses to pack them'
                                  % (rgba.shape[:2], companion.shape[:2]))
            notes['companion'] = {'imageIndex': binding['imageIndex'], 'channel': channel}
        specular_index = (dmat.get('specularTexture') or {}).get('imageIndex')
        if role == 'specular' and layer_index is None and specular_index != dmat['normalTexture'].get('imageIndex'):
            return rgba, notes  # an independent specular image: no normal preparation applies
        if green_down or companion is not None:
            rgba = rules.prepare_normal_map(rgba, green_down, companion, channel)
            notes['greenInverted'] = green_down
    return rgba, notes


def source_image_references(value, path='material'):
    """Read source image dependencies recursively; no output binding or fidelity row chooses this closure."""
    if isinstance(value, dict):
        for key, child in value.items():
            if key == 'imageIndex' and child is not None:
                yield path + '/' + key, child
            else:
                yield from source_image_references(child, path + '/' + key)
    elif isinstance(value, list):
        for index, child in enumerate(value):
            yield from source_image_references(child, path + '/' + str(index))


# The source layer roles whose ordinary binding hop B reproduces, and the summary material key each one fills
# (Core SceneMaterialSummary.Derive lines 119-146: Texture, NormalTexture, SpecularTexture, EmissiveTexture).
QUALIFIED_ROLES = ('BaseColor', 'Normal', 'Specular', 'Glow')
ROLE_SUMMARY_KEYS = (('Normal', 'normal', 'normalTexture'), ('Specular', 'specular', 'specularTexture'),
                     ('Glow', 'emissive', 'emissiveTexture'))
IDENTITY_SWIZZLE = {'red': 'Red', 'green': 'Green', 'blue': 'Blue', 'alpha': 'Alpha'}
# ModelGltfNormalMaps.Select (Shared 4b9b26f4 ModelGltfNormalMaps.cs lines 145-154): the admitted companion selectors.
PACKED_SELECTORS = ('Red', 'Green', 'Blue', 'Alpha', 'Zero', 'One')
# Roles the writer refuses outright (SceneMaterialSummary.Derive lines 58-68 issue, ModelGltfMaterials.SourceIssues
# lines 272-277 Block): an ordered base-color stack and light maps.
REFUSED_ROLES = rules.STACK_ROLES + ('LightMap',)


def image_material_plan(material, images=None):
    """Independently prove a bounded source image program; return (plan, unsupported reason).

    BaseColor (unchanged proof): exactly one BaseColor layer, identity RGBA selectors, unclamped sample replacement or
    modulation, nonnegative unit source factors/constants/scales, no unresolved preparation. The polynomial in sampled
    S and accumulated D must be exactly S or S*D for every consumed channel. This derives both the binding and factor
    from the source, never its portable summary.

    Further layers (Shared 4b9b26f4; ``writer_rules.writer_layer_plan`` restates the writer, file and line cited there):
    at most one Normal, Specular and Glow layer, each with clampResult and both equation clamps false, identity RGBA
    selectors (a Specular layer may select any admitted companion channel as its alpha) and the writer's replacement or
    modulation equation on every consumed channel (Normal and Glow RGB, Specular alpha). Normal binds its layer
    (Linear, untinted: constant times scale exactly one); Specular binds its layer, or, when its alpha selector is not
    Alpha, is the packed companion of ModelGltfNormalCompanion.Derive; Glow binds its layer as emissive. Environment,
    EnvironmentMask and Parallax layers bind nothing and must report their Degraded row (Shared 8ca8c5e2 fix 2). Every
    binding, the packed decision and the factors come from the source layers: the dump's summary fields (texture,
    normalTexture, specularTexture, emissiveTexture) are never read. A program the writer refuses
    (``writer_layer_plan`` blocking issues, different companion sampling, and with ``images`` the content refusals of
    ``writer_rules.expected_material_rows``) is returned unproved with that reason, so a GLB beside it fails. Every
    other source image program (other roles, repeated roles, stray image references, any multi-layer program on the
    blend route) remains explicitly unproved.

    A qualified lit source on an admitted blend route necessarily selects the brightness-alpha fallback regardless
    of primitive colors. Unlit transmission/nonseparable choices and source-free blend routes remain unproved here.

    With ``images`` (the dump's image list) the plan also carries ``expectedRows``, ``omitted`` (the unresolved
    images whose bindings the writer omits) and ``omittedRoles`` (each omitted GLB role: an unresolved image, or under
    owner ruling D-2 a packed companion whose normal image is unresolved), and ``packed`` becomes what the writer packs:
    the source decision (kept as ``sourcePacked``) only while both images of the pair are kept. Without ``images``
    ``packed`` is the source decision and the pair is assumed present."""
    source = material.get('source')
    blend = rules.blend_plan_applies(material)
    references = list(source_image_references(source, 'source'))
    if not references:
        if blend:
            return None, 'blend image derivation without a qualified source program is unproved'
        return {'material': material, 'recipe': None, 'sourceProgram': False, 'packed': (None, 'Alpha')}, None
    if not isinstance(source, dict) or source.get('requiredPreparation') is not None:
        return None, 'source image program retains unresolved preparation'
    layers = source.get('layers') or []
    layer_paths = {'source/layers/%d/binding/imageIndex' % index for index in range(len(layers))}
    stray = [path for path, _ in references if path not in layer_paths]
    if stray:
        return None, 'source image dependencies outside the layer bindings remain unproved: %s' % ', '.join(stray[:3])
    roles = collections.Counter(layer.get('role') for layer in layers)
    refused = sorted(str(role) for role in roles if role in REFUSED_ROLES)
    if refused:
        return None, ('the writer refuses source layer role(s) %s (SceneMaterialSummary.Derive lines 58-68, '
                      'ModelGltfMaterials.SourceIssues lines 272-277); no GLB may exist' % ', '.join(refused))
    unknown = sorted(str(role) for role in roles if role not in QUALIFIED_ROLES and role not in rules.UNREPRESENTED_CODES)
    if unknown:
        return None, 'source layer role(s) %s have no independent expectation' % ', '.join(unknown)
    repeated = sorted(role for role in QUALIFIED_ROLES if roles[role] > 1)
    if repeated:
        return None, ('repeated %s layers form a stack the writer refuses (SceneMaterialSummaryLayers.Project lines '
                      '33-38, ModelGltfMaterials.SourceIssues lines 295-298)' % ', '.join(repeated))
    if roles['BaseColor'] != 1:
        return None, 'a source program without a BaseColor layer is unproved; only BaseColor programs are qualified'
    if blend and len(layers) != 1:
        return None, ('only one BaseColor image layer is qualified on the blend route; every other source dependency '
                      'remains unproved')
    base_index = next(index for index, layer in enumerate(layers) if layer.get('role') == 'BaseColor')
    layer = layers[base_index]
    if layer.get('clampResult') is not False:
        return None, 'source layer clamp has no independent qualification'
    if layer.get('swizzle') != IDENTITY_SWIZZLE:
        return None, 'source layer channel selection is not qualified identity RGBA'
    if type(source.get('unlit')) is not bool:
        return None, 'source lighting declaration is absent or invalid'
    if source.get('lightingModel') not in ('Lambert', 'MetallicRoughness', 'Phong', 'BlinnPhong'):
        return None, 'source lighting domain is not qualified'
    if blend and source['unlit']:
        return None, 'unlit transmission and vertex-dependent blend image derivations remain unproved'

    def unit_vector(value):
        if (not isinstance(value, list) or len(value) != 4 or
                any(type(v) not in (int, float) or not 0 <= v <= 1 for v in value)):
            raise ValueError('source layer factors must be four finite unit values')
        return [float(f32(v)) for v in value]

    def term_polynomial(term, channel):
        # Coefficients describe an affine factor c + a*S + b*D. Zero selectors have no variable contribution.
        constant, scale = unit_vector(term.get('constant'))[channel], unit_vector(term.get('scale'))[channel]
        selector = term.get('input')
        if selector not in ('Zero', 'SourceColor', 'DestinationColor', 'SourceAlpha', 'DestinationAlpha'):
            raise ValueError('source equation input has no independent qualification')
        polynomial = {(0, 0): constant}
        if scale:
            if selector == 'SourceColor' or (channel == 3 and selector == 'SourceAlpha'):
                polynomial[(1, 0)] = scale
            elif selector == 'DestinationColor' or (channel == 3 and selector == 'DestinationAlpha'):
                polynomial[(0, 1)] = scale
            elif selector != 'Zero':
                raise ValueError('cross-channel source equation has no independent qualification')
        return polynomial

    try:
        base, constant, scale = (unit_vector(value) for value in
                                 (source.get('baseColor'), layer.get('constant'), layer.get('resultScale')))
        factors = []
        for channel in range(4):
            equation = layer.get('alphaOp' if channel == 3 else 'colorOp') or {}
            if equation.get('operation') != 'Add' or equation.get('clamp') is not False:
                return None, 'source equation operation or clamp remains unproved'
            polynomial = collections.defaultdict(float)
            for key, shift in (('sourceFactor', (1, 0)), ('destinationFactor', (0, 1))):
                for powers, coefficient in term_polynomial(equation.get(key) or {}, channel).items():
                    polynomial[(powers[0] + shift[0], powers[1] + shift[1])] += coefficient
            polynomial = {powers: value for powers, value in polynomial.items() if value != 0}
            if polynomial == {(1, 0): 1}:
                accumulator = 1
            elif polynomial == {(1, 1): 1}:
                accumulator = base[channel]
            else:
                return None, 'source equation is not independently proved sample replacement or modulation'
            factors.append(float(f32((accumulator * constant[channel]) * scale[channel])))
    except (ValueError, TypeError, AttributeError) as failure:
        return None, 'source layer proof unavailable: %s' % failure
    # The further roles: the oracle's own qualification first (selectors, clamps, recognized equations), then the
    # writer's projection of the whole program (writer_rules.writer_layer_plan) decides bindings, packing and refusal.
    for index, other in enumerate(layers):
        role = other.get('role')
        if role not in ('Normal', 'Specular', 'Glow'):
            continue
        if (other.get('clampResult') is not False or (other.get('colorOp') or {}).get('clamp') is not False or
                (other.get('alphaOp') or {}).get('clamp') is not False):
            return None, 'source %s layer clamp has no independent qualification (layers/%d)' % (role, index)
        swizzle = other.get('swizzle') or {}
        expected = dict(IDENTITY_SWIZZLE)
        if role == 'Specular' and swizzle.get('alpha') in PACKED_SELECTORS:
            expected['alpha'] = swizzle['alpha']
        if swizzle != expected:
            return None, 'source %s layer channel selection %r is not qualified (layers/%d)' % (role, swizzle, index)
        for channel in ((3,) if role == 'Specular' else (0, 1, 2)):
            equation = other.get('alphaOp' if channel == 3 else 'colorOp')
            if rules.layer_source_participation(equation, channel) is None:
                return None, ("source %s layer equation is not the writer's sampled replacement or modulation "
                              '(layers/%d, channel %d; SceneTextureLayerProjection.TrySourceParticipation lines 102-117)'
                              % (role, index, channel))
    try:
        layer_plan = rules.writer_layer_plan(source)
    except (ValueError, TypeError, AttributeError, KeyError, IndexError) as failure:
        return None, 'source layer projection unavailable: %s' % failure
    if layer_plan['blocking']:
        return None, ('the writer refuses this layer program (%s); no GLB may exist'
                      % '; '.join('%s: %s' % entry for entry in layer_plan['blocking'][:3]))
    if layer_plan['bindings']['base-color'] != base_index or layer_plan['factors']['baseColor'] != factors:
        return None, ('the writer projection of the BaseColor layer (layers/%r, factor %r) disagrees with the proof '
                      '(layers/%d, factor %r)' % (layer_plan['bindings']['base-color'], layer_plan['factors']['baseColor'],
                                                  base_index, factors))
    # A source retains authority even if its inspection summary has omitted or substituted a binding or factor.
    projected = dict(material)
    for _, _, key in GLB_BINDINGS:
        projected[key] = None
    projected['texture'] = copy.deepcopy(layer['binding'])
    for role, key, summary_key in ROLE_SUMMARY_KEYS:
        index = next((i for i, other in enumerate(layers) if other.get('role') == role), None)
        if layer_plan['bindings'][key] != index:
            return None, ('the writer projection binds %s layer %r, the source program has it at %r'
                          % (role, layer_plan['bindings'][key], index))
        if index is not None:
            projected[summary_key] = copy.deepcopy(layers[index]['binding'])
    projected['baseColor'] = factors
    projected['unlit'] = source['unlit']
    projected['normalGreen'] = source.get('normalGreen')
    packed = layer_plan['packed']
    # The writer compares the pair's sampling only when it packs, which needs both images (owner ruling D-2: a missing
    # image of the pair is omitted with a Dropped row and the other is not packed). Without ``images`` the pair is
    # assumed present, the conservative reading.
    pair_missing = images is not None and packed[0] is not None and (
        rules.binding_unresolved(images, projected['normalTexture']) or
        rules.binding_unresolved(images, projected['specularTexture']))
    if (packed[0] is not None and not pair_missing and
            not rules.same_sampling(projected['normalTexture'], projected['specularTexture'])):
        return None, ('the packed specular companion (layers/%d) and the normal map sample differently; the writer '
                      'refuses (ModelGltfNormalMaps.Plan lines 36-42, ModelGltfMaterials.PlanCore lines 164-165)' % packed[0])
    plan = {'material': projected, 'recipe': 'brightness-alpha' if blend else None, 'sourceProgram': True,
            'packed': packed, 'sourcePacked': packed, 'baseLayer': base_index, 'factors': layer_plan['factors'],
            'unrepresented': layer_plan['unrepresented'],
            'normalPrepared': projected['normalTexture'] is not None and rules.normal_requires_pixel_changes(source, packed)}
    if images is not None:
        binding_map = {role: projected.get(key) for role, _, key in GLB_BINDINGS}
        rows, omitted, refusals, portable = rules.expected_material_rows(source, layer_plan, binding_map, images)
        if refusals:
            return None, ('the writer refuses this material (%s); no GLB may exist'
                          % '; '.join('%s: %s' % entry for entry in refusals[:3]))
        plan['expectedRows'] = rows
        plan['omitted'] = omitted
        # The bindings the writer omits, keyed by GLB role: an unresolved image (Shared 8ca8c5e2 fix 6), or a packed
        # companion whose normal image is unresolved (owner ruling D-2, rules.orphaned_companion).
        plan['omittedRoles'] = {role: ('omittedUnresolvedImage' if binding['imageIndex'] in omitted
                                       else 'omittedOrphanedCompanion')
                                for role, binding in binding_map.items()
                                if binding is not None and portable.get(role) is None}
        # What the writer packs: the source decision only while both images of the pair are kept.
        plan['packed'] = rules.packing_applied(packed, portable)
        plan['normalPrepared'] = (portable.get('normal') is not None and
                                  rules.normal_requires_pixel_changes(source, plan['packed']))
    return plan, None


GLTF_WRAP = {'Repeat': 10497, 'ClampToEdge': 33071, 'MirroredRepeat': 33648}
GLTF_MIN_FILTER = {'Automatic': None, 'Nearest': 9728, 'Linear': 9729, 'NearestMipmapNearest': 9984,
                   'LinearMipmapNearest': 9985, 'NearestMipmapLinear': 9986, 'LinearMipmapLinear': 9987}
GLTF_MAG_FILTER = {'Automatic': None, 'Nearest': 9728, 'Linear': 9729}


def portable_sampler_sources(dump, pairing):
    """Stable original sampler closure of selected ordinary bindings, before inspecting output resources.

    ModelGltfResources compacts this domain without merging equal-valued identities. An unproved material program
    prevents computing the complete output map; check_images independently fails that program and never accepts it.
    """
    plans = [image_material_plan(dump.materials[index], dump.images)[0]
             for index in sorted(set(pairing.material_map.values()))]
    if any(plan is None for plan in plans):
        return None
    samplers = getattr(dump, 'samplers', [])
    used = set()
    for plan in plans:
        material = plan['material']
        omitted_roles = plan.get('omittedRoles') or {}
        for role, _, key in GLB_BINDINGS:
            binding = material.get(key)
            if binding is None or role in omitted_roles or rules.binding_unresolved(dump.images, binding):
                # An unresolved image is never planned (Shared 8ca8c5e2 fix 6), and an orphaned packed companion is
                # omitted (owner ruling D-2), so neither binding selects a sampler.
                continue
            index = binding.get('samplerIndex')
            if type(index) is not int or not 0 <= index < len(samplers):
                raise ValueError('source sampler index %r is outside the source sampler domain' % index)
            used.add(index)
    return sorted(used)


def texture_binding_mismatch(glb, dump, source, output, sampler_output, where):
    """Compare a direct portable occurrence, using the source binding and glTF schema defaults.

    Source TextureCoordinateSet maps to textureInfo.texCoord (default 0). KHR_texture_transform independently maps
    Offset/Scale/Rotation (defaults [0,0]/[1,1]/0) and its optional texCoord override; it never replaces the base field.
    SceneSampler maps wrapping/filter enums to the glTF constants above; Automatic means an absent filter property,
    not an inferred Linear value. The source-ordered compact identity is checked even for equal-valued samplers.
    No fidelity row, output resource name, or output-selected summary supplies an expected value.
    """
    def failure(field, kind, detail):
        return Mismatch(where + '/' + field, kind, detail)

    source_coordinate = source.get('textureCoordinateSet', 0)
    coordinate = output.get('texCoord', 0)
    if type(source_coordinate) is not int or source_coordinate < 0:
        return failure('texCoord', 'domain', 'invalid source coordinate set %r' % source_coordinate)
    if type(coordinate) is not int or coordinate != source_coordinate:
        return failure('texCoord', 'binding', 'GLB %r, source coordinate set %r' % (coordinate, source_coordinate))
    transform = source.get('transform')
    if transform is not None and not isinstance(transform, dict):
        return failure('KHR_texture_transform', 'domain', 'source transform is not an object')
    transform = transform or {}
    extension = (output.get('extensions') or {}).get('KHR_texture_transform')
    if extension is not None and not isinstance(extension, dict):
        return failure('KHR_texture_transform', 'binding', 'GLB transform is not an object')
    extension = extension or {}
    override = transform.get('textureCoordinateOverride')
    actual_override = extension.get('texCoord')
    if override is not None and (type(override) is not int or override < 0):
        return failure('KHR_texture_transform/texCoord', 'domain', 'invalid source coordinate override %r' % override)
    if ((actual_override is not None and type(actual_override) is not int) or actual_override != override):
        return failure('KHR_texture_transform/texCoord', 'binding',
                       'GLB override %r, source override %r' % (actual_override, override))
    requires_transform = override is not None
    for key, default in (('offset', [0, 0]), ('scale', [1, 1]), ('rotation', 0)):
        expected, actual = transform.get(key, default), extension.get(key, default)
        expected_values = expected if isinstance(default, list) else [expected]
        actual_values = actual if isinstance(default, list) else [actual]

        def valid(values):
            return (isinstance(values, list) and len(values) == (2 if isinstance(default, list) else 1) and
                    all(type(value) in (int, float) and abs(value) <= float(np.finfo(np.float32).max) and
                        np.isfinite(float(value))
                        for value in values))

        if not valid(expected_values):
            return failure('KHR_texture_transform/' + key, 'domain', 'invalid source transform %r' % expected)
        if not valid(actual_values) or not np.array_equal(np.asarray(actual_values, dtype=np.float32),
                                                         np.asarray(expected_values, dtype=np.float32)):
            return failure('KHR_texture_transform/' + key, 'binding', 'GLB %r, source %r' % (actual, expected))
        # Explicit identity fields normalize to schema defaults; signed zero has the same coordinate operation.
        requires_transform |= expected != default
    if requires_transform:
        for declaration in ('extensionsUsed', 'extensionsRequired'):
            if 'KHR_texture_transform' not in (glb.json.get(declaration) or []):
                return failure('KHR_texture_transform/' + declaration, 'binding',
                               'nonidentity or override transform must require transform-aware consumption')

    textures = glb.json.get('textures') or []
    texture_index = output.get('index')
    if type(texture_index) is not int or not 0 <= texture_index < len(textures):
        return failure('index', 'domain', 'GLB texture index %r is outside the texture domain' % texture_index)
    samplers = glb.json.get('samplers') or []
    sampler_index = textures[texture_index].get('sampler')
    if type(sampler_index) is not int or not 0 <= sampler_index < len(samplers):
        return failure('sampler', 'binding', 'GLB sampler %r is absent or outside the sampler domain' % sampler_index)
    source_samplers = getattr(dump, 'samplers', [])
    original = source.get('samplerIndex')
    if type(original) is not int or not 0 <= original < len(source_samplers):
        return failure('sampler', 'domain', 'source sampler %r is outside the source domain' % original)
    if sampler_output is not None and sampler_output.get(original) != sampler_index:
        return failure('sampler', 'binding', 'GLB sampler %r, source sampler %r maps to %r' %
                       (sampler_index, original, sampler_output.get(original)))
    actual_sampler, expected_sampler = samplers[sampler_index], source_samplers[original]
    for source_key, output_key, choices, default in (
            ('wrapU', 'wrapS', GLTF_WRAP, 'Repeat'), ('wrapV', 'wrapT', GLTF_WRAP, 'Repeat'),
            ('minFilter', 'minFilter', GLTF_MIN_FILTER, 'Automatic'),
            ('magFilter', 'magFilter', GLTF_MAG_FILTER, 'Automatic')):
        value = expected_sampler.get(source_key, default)
        if not isinstance(value, str) or value not in choices:
            return failure('sampler/' + output_key, 'domain', 'unsupported source %s %r' % (source_key, value))
        expected = choices[value]
        actual = actual_sampler.get(output_key, 10497 if output_key.startswith('wrap') else None)
        if ((expected is None and output_key in actual_sampler) or
                (expected is not None and (type(actual) is not int or actual != expected))):
            return failure('sampler/' + output_key, 'binding',
                           'GLB %r, source %s %r requires %r' % (actual, source_key, value, expected))
    return None


def expected_output_identity(plan, gi, role, dump_image, dmat):
    """The output image a binding must sample, named by its source: ('prepared normal', GLB material) for the normal
    binding when the material's normal map needs pixel changes (ModelGltfNormalMapPlan.RequiresPixelChanges, line 54;
    ModelGltfImageWorkspace.AddPreparedNormal lines 181-194 appends one prepared PNG per material) and for a specular
    binding remapped onto it (ModelGltfMaterials.Clone lines 786-791: a packed companion, or a specular binding
    sampling the normal's own image); ('source image', dump image) otherwise, one output image per source image
    (ModelGltfResources.Compact lines 56-63 never merges distinct source identities). None on the blend route, whose
    derived images this oracle does not name."""
    if plan['recipe'] is not None:
        return None
    prepared = plan.get('normalPrepared', False)
    normal = (dmat.get('normalTexture') or {}).get('imageIndex')
    if prepared and (role == 'normal' or
                     (role == 'specular' and (plan['packed'][0] is not None or dump_image == normal))):
        return ('prepared normal', gi)
    return ('source image', dump_image)


def output_image_membership_mismatch(glb, identities, owners):
    """Every expected output identity is ONE GLB image and every GLB image serves ONE identity (``identities`` and
    ``owners`` as collected by ``check_images``), and every GLB image is sampled by some material binding: final
    resource compaction keeps only bound images (ModelGltfResources.Compact lines 34-63), so an embedded image no
    binding samples (an unrepresented environment cube, for instance, which is never planned:
    ModelGltfDrawSelection.Plan lines 80-96 and Include lines 244-249) is a failure. Returns a Mismatch or None."""
    for identity, images in sorted(identities.items(), key=str):
        if len(images) > 1:
            return Mismatch('images/identity', 'image-identity', 'bindings that must sample one output image (%s %r) use GLB '
                            'images %r' % (identity[0], identity[1], sorted(images)))
    for image, served in sorted(owners.items()):
        if len(served) > 1:
            return Mismatch('images/%d' % image, 'image-identity', 'GLB image %d serves %r, which the writer keeps as distinct '
                            'output images' % (image, sorted(served, key=str)))
    textures = glb.json.get('textures') or []
    used = set()

    def walk(value, key=None):
        if isinstance(value, dict):
            if key is not None and key.endswith('Texture') and type(value.get('index')) is int:
                if 0 <= value['index'] < len(textures):
                    texture = textures[value['index']]
                    used.add(texture.get('source'))
                    for extension in (texture.get('extensions') or {}).values():
                        if isinstance(extension, dict) and 'source' in extension:
                            used.add(extension['source'])
            for child_key, child in value.items():
                walk(child, child_key)
        elif isinstance(value, list):
            for child in value:
                walk(child, key)

    walk(glb.json.get('materials') or [])
    orphans = [index for index in range(len(glb.json.get('images') or [])) if index not in used]
    if orphans:
        return Mismatch('images', 'membership', 'GLB images %r are sampled by no material binding; the writer embeds only bound '
                        'images (ModelGltfResources.Compact lines 34-63)' % orphans[:8])
    return None


def check_images(result, glb, dump, pairing):
    """Every GLB texture binding's PNG against the expectation built from the dump. A binding whose expectation the
    oracle cannot build is a FAILED check, never a silent skip. Derived blend images and source-program dependencies
    outside the independently reproduced bindings block acceptance until their projection has an oracle."""
    check = result.check('images: GLB PNG versus the Pillow decode of the dump payload (within 1/255)')
    from PIL import Image
    compared = 0
    worst = 0
    details = []
    try:
        selected_samplers = portable_sampler_sources(dump, pairing)
    except ValueError as failure:
        check.fail(Mismatch('samplers/source', 'domain', str(failure)))
        return
    sampler_output = None
    identities, owners = {}, {}
    if selected_samplers is not None:
        check.data['selectedSourceSamplers'] = selected_samplers
        actual_samplers = glb.json.get('samplers') or []
        if len(actual_samplers) != len(selected_samplers):
            check.fail(Mismatch('samplers', 'membership', 'GLB has %d samplers; selected source bindings require %r' %
                                (len(actual_samplers), selected_samplers)))
            return
        sampler_output = {source: output for output, source in enumerate(selected_samplers)}
    for gi, gmat in enumerate(glb.json.get('materials', [])):
        dmat = dump.materials[pairing.material_map[gi]]
        references = list(source_image_references(dmat))
        invalid = [(path, index) for path, index in references
                   if type(index) is not int or not 0 <= index < len(dump.images)]
        if invalid:
            check.fail(Mismatch('materials/%d/images' % gi, 'domain',
                                'source image references outside the image domain: %r' % invalid))
            continue
        plan, limitation = image_material_plan(dmat, dump.images)
        if plan is None:
            detail = 'source-program image lowering has no independent expectation: ' + limitation
            details.append({'material': gi, 'note': detail})
            check.fail(Mismatch('materials/%d/images' % gi, 'unsupported-verification', detail))
            continue
        dmat = plan['material']
        unlit = bool((dmat.get('source') or {}).get('unlit') if dmat.get('source') is not None else dmat.get('unlit'))
        if plan['sourceProgram']:
            check.data.setdefault('qualifiedSourcePrograms', []).append({'material': gi, 'recipe': plan['recipe'],
                'binding': dmat['texture'], 'baseColor': dmat['baseColor'],
                'roles': [layer.get('role') for layer in dmat['source'].get('layers') or []],
                'packedCompanion': list(plan['packed']) if plan['packed'][0] is not None else None,
                'packedCompanionNotPacked': (plan['sourcePacked'][0] if plan['sourcePacked'][0] is not None and
                                             plan['packed'][0] is None else None),
                'omittedOrphanedCompanion': sorted(role for role, omission in (plan.get('omittedRoles') or {}).items()
                                                   if omission == 'omittedOrphanedCompanion'),
                'normalPrepared': plan['normalPrepared'], 'omittedImages': sorted(plan.get('omitted') or ()),
                'unrepresented': [list(entry) for entry in plan['unrepresented']]})
            actual_base = (gmat.get('pbrMetallicRoughness') or {}).get('baseColorFactor', [1, 1, 1, 1])
            if not bits_equal([f32(v) for v in actual_base], [f32(v) for v in dmat['baseColor']]):
                check.fail(Mismatch('materials/%d/baseColorFactor' % gi, 'value',
                                    'output factor does not match the independently projected source layer'))
                return
        if plan['recipe'] == 'brightness-alpha' and (gmat.get('alphaMode') != 'BLEND' or
                'KHR_materials_unlit' in (gmat.get('extensions') or {})):
            check.fail(Mismatch('materials/%d/alphaMode' % gi, 'value',
                                'source-selected lit brightness-alpha fallback requires lit BLEND output'))
            return
        # The packed decision is re-derived from the source layers (writer_rules.writer_layer_plan restating
        # ModelGltfNormalCompanion.Derive); the GLB is never consulted to decide it.
        # ``packed`` is what the writer packs: the source decision only while both images of the pair are kept
        # (writer_rules.packing_applied).
        packed = plan['packed']
        omitted_roles = plan.get('omittedRoles')
        for role, getter, dump_key in GLB_BINDINGS:
            binding = getter(gmat)
            dbinding = dmat.get(dump_key)
            # Shared 8ca8c5e2 fix 6 (ModelGltfMaterials.OmitUnresolved): a binding whose source image has no content
            # (ModelGltfImages.IsUnresolved) is omitted, never filled, a packed companion's normal and specular included;
            # and owner ruling D-2 (OrphanedCompanion): an existing packed companion whose normal image has no content
            # loses its only carrier and is omitted too. A plan without a source program names neither, so only the
            # unresolved rule applies there.
            omission = (omitted_roles.get(role) if omitted_roles is not None else
                        'omittedUnresolvedImage' if rules.binding_unresolved(dump.images, dbinding) else None)
            if binding is None:
                if dbinding is not None and (role == 'base-color' or not unlit):
                    if omission is not None:
                        details.append({'material': gi, 'role': role, omission: dbinding['imageIndex'],
                                        'name': dump.images[dbinding['imageIndex']].name})
                        continue
                    check.fail(Mismatch('materials/%d/%s' % (gi, role), 'binding',
                                        'selected source material requires this texture binding, but the GLB omits it'))
                    return
                continue
            if omission is not None:
                check.fail(Mismatch('materials/%d/%s' % (gi, role), 'binding',
                                    'GLB binds a texture on source image %d, which the writer omits (%s)'
                                    % (dbinding['imageIndex'], omission)))
                check.data['images'] = details
                return
            record = {'material': gi, 'role': role}
            if role == 'specular' and packed[0] is not None:
                # ModelGltfMaterials.Clone (line 440, packSpecular): the specular binding is remapped to the prepared
                # normal PNG; the dump's strict summary binds the companion, or nothing, as specularTexture.
                dump_image = dmat['normalTexture']['imageIndex']
                normal_binding = gmat.get('normalTexture')
                if normal_binding is None or glb.texture_image(binding['index'])[0] != glb.texture_image(normal_binding['index'])[0]:
                    check.fail(Mismatch('materials/%d/specular' % gi, 'binding', 'packed companion: the specular texture must be the prepared normal PNG'))
                    check.data['images'] = details
                    return
                record['packedCompanion'] = True
                record['dumpSpecularImage'] = (dbinding or {}).get('imageIndex')
            elif dbinding is None:
                check.fail(Mismatch('materials/%d/%s' % (gi, role), 'binding', 'GLB binds a texture, the dump material has none'))
                check.data['images'] = details
                return
            else:
                dump_image = dbinding['imageIndex']
            mismatch = texture_binding_mismatch(glb, dump, dbinding, binding, sampler_output,
                                                'materials/%d/%s' % (gi, role))
            if mismatch is not None:
                check.fail(mismatch)
                check.data['images'] = details
                return
            source_index, _ = glb.texture_image(binding['index'])
            if type(source_index) is not int or not 0 <= source_index < len(glb.json.get('images') or []):
                check.fail(Mismatch('materials/%d/%s' % (gi, role), 'image-domain',
                                    'bound GLB image %r is absent or outside the image domain' % source_index))
                return
            png, mime = glb.image_bytes(source_index)
            if mime != 'image/png' or not png.startswith(b'\x89PNG\r\n\x1a\n'):
                check.fail(Mismatch('images/%d' % source_index, 'container', 'mimeType %r; the writer embeds PNG only' % mime))
                check.data['images'] = details
                return
            with Image.open(io.BytesIO(png)) as im:
                im.load()
                actual = np.asarray(im.convert('RGBA'), dtype=np.int16)
            record.update({'glbImage': source_index, 'dumpImage': dump_image, 'name': dump.images[dump_image].name})
            identity = expected_output_identity(plan, gi, role, dump_image, dmat)
            if identity is not None:
                record['outputIdentity'] = list(identity)
                identities.setdefault(identity, set()).add(source_index)
                owners.setdefault(source_index, set()).add(identity)
            try:
                expected, notes = expected_image_pixels(dump, dmat, role, dump_image, packed=packed,
                                                       recipe=plan['recipe'] if role == 'base-color' else None)
            except OracleError as failure:
                record['note'] = 'expectation unavailable: %s' % failure
                details.append(record)
                check.fail(Mismatch('materials/%d/%s' % (gi, role), 'expectation', 'binding not compared (dump image %d, %s): %s'
                                    % (dump_image, dump.images[dump_image].name, failure)))
                continue
            if actual.shape != expected.shape:
                check.fail(Mismatch('materials/%d/%s' % (gi, role), 'shape', 'PNG %s, expected %s' % (actual.shape, expected.shape)))
                check.data['images'] = details
                return
            diff = np.abs(actual - expected.astype(np.int16))
            per_channel = [int(diff[:, :, c].max()) for c in range(4)]
            differing = int((diff > 0).any(axis=2).sum())
            record.update({'maxDifferencePerChannel': per_channel, 'differingPixels': differing, 'notes': notes})
            details.append(record)
            compared += 1
            worst = max(worst, max(per_channel))
            if max(per_channel) > 1:
                check.fail(Mismatch('materials/%d/%s' % (gi, role), 'pixels', 'max per-channel difference %r on %d pixels (bound 1/255)' % (per_channel, differing)))
                check.data['images'] = details
                return
    if check.passed is not False:
        mismatch = output_image_membership_mismatch(glb, identities, owners)
        if mismatch is not None:
            check.fail(mismatch)
    not_compared = sum(1 for entry in details if 'note' in entry)
    check.data['images'] = details
    check.data['maxDifference'] = worst
    check.data['bindingsCompared'] = compared
    check.data['bindingsNotCompared'] = not_compared
    summary = '%d bindings compared, %d not compared' % (compared, not_compared)
    if check.passed is False:
        check.detail = summary
    elif compared == 0:
        # Reachable only by an untextured mesh: every unsupported derivation has failed above.
        check.skip('no textured material binding compared (%s)' % summary)
    else:
        check.ok('%s, max per-channel difference %d/255' % (summary, worst))


def load_fidelity_rows(fidelity_path):
    """Rows of the glb writer from ``mesh fidelity --format glb --json`` (schema multitool.mesh-info/1)."""
    with open(fidelity_path, 'rb') as f:
        document = json_loads(f.read().decode('utf-8'))
    writers = document.get('writers') or []
    for writer in writers:
        if writer.get('format') == 'glb':
            if writer.get('failure'):
                raise OracleError('mesh fidelity reports the glb writer failed: %s' % writer['failure'])
            fidelity = writer.get('fidelity') or {}
            return fidelity.get('rows') or [], fidelity, document
    raise OracleError('the fidelity JSON has no glb writer entry')


def row_key(row):
    target = row.get('target') or {}
    return (target.get('kind'), target.get('index'), target.get('primitiveIndex'), target.get('morphTargetIndex'),
            row.get('featureId'), row.get('outcome'), row.get('reasonCode'))


# The embedded carrier of Shared 303ce00 (SA-K4, docs/glb-fidelity-summary.md): a small carrier keeps the schema-1 shape
# ({sourceProvenance, rows}); when the conservative four MiB reservation is exceeded the writer embeds schemaVersion 2,
# mode "Summarized", sourceRowCount (every original row), rows (the uncombined ones, each with its single target) and
# groups (repeated MorphTarget declarations: featureId, outcome, reasonCode, description and bounds, with a ``targets``
# object {kind "MorphTarget", index, primitiveIndex, count, morphTargetRanges [[first, last], ...]} of inclusive,
# ordered, disjoint ranges naming only original targets; gaps imply no target). Only rows of one mesh and primitive
# combine, and only when feature, outcome, reason, exact description, bound presence, domain, unit, accepted maximum
# and known/unknown observation all agree; a group's observedError is the MAXIMUM over its members, never an average,
# and null for an all-unknown group. ``rows.Count + sum(targets.count)`` equals ``sourceRowCount``.
CARRIER_SCHEMA_VERSIONS = (None, 1, 2)


def carrier_fidelity_rows(glb):
    """The GLB carrier's rows as the writer's complete row list: ``(rows, summary, mismatch)``.

    ``rows`` is the schema-1 list as stored or, for a schema-2 carrier, the stored uncombined rows followed by one row
    per target of every group (the group's declaration and bounds, the target expanded from its inclusive ranges, and
    ``group`` = the group ordinal, so ``check_fidelity`` can apply the maximum rule to its bounds). ``summary`` is None
    for schema 1, else a dict (schemaVersion, mode, sourceRowCount, groups, expanded). ``mismatch`` is a Mismatch when
    the carrier is absent or its summary shape violates the contract above (``rows`` then holds what could be read),
    else None."""
    carrier = ((glb.json.get('extras') or {}).get('multitoolFidelity') or {})
    stored = carrier.get('rows')
    if stored is None:
        return [], None, Mismatch('extras/multitoolFidelity', 'presence', 'absent from the GLB')
    rows = list(stored)
    version = carrier.get('schemaVersion')
    groups = carrier.get('groups')
    if version not in CARRIER_SCHEMA_VERSIONS:
        return rows, None, Mismatch('extras/multitoolFidelity', 'schema', 'schemaVersion %r is neither 1 nor 2' % (version,))
    if version != 2:
        if groups is not None or carrier.get('sourceRowCount') is not None or carrier.get('mode') is not None:
            return rows, None, Mismatch('extras/multitoolFidelity', 'schema',
                                        'a schema-%r carrier carries summary fields (groups, sourceRowCount or mode)' % (version,))
        return rows, None, None
    summary = {'schemaVersion': 2, 'mode': carrier.get('mode'), 'sourceRowCount': carrier.get('sourceRowCount'),
               'groups': len(groups) if isinstance(groups, list) else None, 'expanded': 0}
    if carrier.get('mode') != 'Summarized' or not isinstance(groups, list) or not groups:
        return rows, summary, Mismatch('extras/multitoolFidelity', 'schema',
                                       'schemaVersion 2 requires mode "Summarized" and a non-empty groups list (mode %r, groups %r)'
                                       % (carrier.get('mode'), None if not isinstance(groups, list) else len(groups)))

    def whole(value):
        return isinstance(value, int) and not isinstance(value, bool)

    expanded = 0
    for ordinal, group in enumerate(groups):
        where = 'extras/multitoolFidelity/groups/%d' % ordinal
        targets = group.get('targets') or {}
        ranges = targets.get('morphTargetRanges')
        if (targets.get('kind') != 'MorphTarget' or not whole(targets.get('index')) or not whole(targets.get('primitiveIndex'))
                or not whole(targets.get('count')) or not isinstance(ranges, list) or not ranges or 'target' in group):
            return rows, summary, Mismatch(where, 'shape', 'a group needs targets {kind MorphTarget, index, primitiveIndex, count, '
                                                          'morphTargetRanges} and no single target: %r' % (targets,))
        previous = None
        count = 0
        for pair in ranges:
            if not (isinstance(pair, list) and len(pair) == 2 and all(whole(v) for v in pair)) or pair[0] > pair[1] or pair[0] < 0:
                return rows, summary, Mismatch(where, 'shape', 'morphTargetRanges must be inclusive [first, last] integer pairs with '
                                                              '0 <= first <= last: %r' % (pair,))
            if previous is not None and pair[0] <= previous:
                return rows, summary, Mismatch(where, 'shape', 'morphTargetRanges must be ordered and disjoint: %r after a range ending at %d'
                                               % (pair, previous))
            previous = pair[1]
            count += pair[1] - pair[0] + 1
        if count != targets['count']:
            return rows, summary, Mismatch(where, 'count', 'targets.count %d but the ranges name %d targets' % (targets['count'], count))
        for pair in ranges:
            for target in range(pair[0], pair[1] + 1):
                rows.append({'target': {'kind': 'MorphTarget', 'index': targets['index'], 'primitiveIndex': targets['primitiveIndex'],
                                        'morphTargetIndex': target},
                             'featureId': group.get('featureId'), 'outcome': group.get('outcome'), 'reasonCode': group.get('reasonCode'),
                             'description': group.get('description'), 'bounds': group.get('bounds'), 'group': ordinal})
        expanded += count
    summary['expanded'] = expanded
    represented = len(stored) + expanded
    if carrier.get('sourceRowCount') != represented:
        return rows, summary, Mismatch('extras/multitoolFidelity', 'count', 'sourceRowCount %r but %d stored rows plus %d grouped targets represent %d rows'
                                       % (carrier.get('sourceRowCount'), len(stored), expanded, represented))
    return rows, summary, None


def expected_normals_row(prim):
    """The geometry/normals row ModelGltfGeometry.NormalizeNormals emits for one dump primitive (lines 167-241 at pinned
    Shared 591d083) and the zero-lane counts it declares. Flat mode skips the vertex scan (line 180):
    geometry.normals-preserved. Any zero lane takes the ``if (invalid)`` branch (lines 195-228) INSTEAD of the normalized
    or preserved rows:
    geometry.unreferenced-normals-filled when no zero lane is referenced (reconstructedCount == 0, line 222), else
    geometry.zero-normals-reconstructed; a referenced zero lane whose incident area sum is zero is
    geometry.normal-direction-absent and no GLB is written. Without a zero lane the row is geometry.normals-normalized
    when any lane changed (line 230) and geometry.normals-preserved otherwise (line 235). The two families are mutually
    exclusive, and a reconstruction row always declares M + N >= 1.

    Returns (reason code, referenced zero count M, unreferenced zero count N, changed flag)."""
    if prim.normal_mode == 'Flat':
        return 'geometry.normals-preserved', 0, 0, False
    zero_mask, referenced = zero_normal_lanes(prim)
    m = int((zero_mask & referenced).sum())
    n = int((zero_mask & ~referenced).sum())
    _, _, changed, _ = rules.normalize_normals(prim.normals, prim.normal_mode)
    if m + n:
        return ('geometry.unreferenced-normals-filled' if m == 0 else 'geometry.zero-normals-reconstructed'), m, n, changed
    return ('geometry.normals-normalized' if changed else 'geometry.normals-preserved'), 0, 0, changed


# The tangent rows of ModelGltfGeometry.NormalizeTangents (lines 299-321, pinned Shared 591d083) and the counts their
# descriptions interpolate (lines 308 and 315: "Filled {unreferencedCount} unused zero-tangent slots with UnitX ...",
# "Exactly {unreferencedCount} zero-tangent vertex slot(s) have no index references ...").
TANGENT_ROW_CODES = ('geometry.tangents-normalized', 'geometry.tangents-preserved', 'geometry.tangent-basis-unsupported',
                     'geometry.unreferenced-tangents-filled', 'geometry.unreferenced-tangent-placeholders')
TANGENT_ROW_FEATURES = ('geometry/tangents', 'geometry/unreferenced-tangent-slots', 'geometry/tangent-normalization')
FILLED_TANGENTS_TEXT = re.compile(r'Filled (\d+) unused zero-tangent slots')
PLACEHOLDER_TANGENTS_TEXT = re.compile(r'Exactly (\d+) zero-tangent vertex slot\(s\)')


# The material features whose rows the source image program fully determines (writer_rules.expected_material_rows).
PROGRAM_ROW_PREFIXES = ('material/source/layers/', 'material/bindings/', 'material/transfer/', 'normal-map/')
NAMED_IMAGE_CODES = tuple(rules.UNREPRESENTED_CODES.values()) + ('material.unresolved-layer-omitted', 'material.unresolved-image-omitted',
                                                                 'material.companion-carrier-unresolved',
                                                                 'material.companion-layer-omitted')
NAMED_IMAGE_TEXT = re.compile(r'samples image (\d+) ')


def material_program_rows_mismatch(rows, dump, pairing, values):
    """The image-program rows of every admitted material with a qualified source program, re-derived from the dump.

    For each GLB-mapped dump material whose ``image_material_plan`` (with the dump's images) is a source program, the
    report's rows of that material under PROGRAM_ROW_PREFIXES must equal ``plan['expectedRows']`` as a multiset of
    (featureId, outcome, reasonCode): the Environment, EnvironmentMask and Parallax Degraded rows of Shared 8ca8c5e2
    fix 2 (ModelGltfMaterials.SourceIssues lines 272-274), the per-layer projected / packed / unresolved rows (lines
    286-309; with owner ruling D-2 the packed layer's companion-layer-omitted row), the omitted-binding rows
    (OmitUnresolved lines 394-405; with D-2 the companion-carrier-unresolved row), the transfer rows (ValidateOrdinary lines
    743-750) and the normal-map rows (ModelGltfNormalMaps GreenRow lines 160-175, Apply lines 106-110). Rows that name
    an image ("samples image N ") must name the image the source layer or binding samples. An unqualified material is
    not judged here: check_images already fails it. Appends one ``values`` entry per judged material and returns a
    Mismatch or None."""
    for index in sorted(set(pairing.material_map.values())):
        plan, _ = image_material_plan(dump.materials[index], dump.images)
        if plan is None or not plan['sourceProgram']:
            continue
        expected = plan['expectedRows']
        reported = [row for row in rows if (row.get('target') or {}).get('kind') == 'Material' and
                    (row.get('target') or {}).get('index') == index and
                    str(row.get('featureId') or '').startswith(PROGRAM_ROW_PREFIXES)]
        reported_keys = sorted((row.get('featureId'), row.get('outcome'), row.get('reasonCode')) for row in reported)
        expected_keys = sorted((feature, outcome, code) for feature, outcome, code, _ in expected)
        entry = {'row': 'material image-program rows', 'material': index, 'expected': expected_keys,
                 'reported': reported_keys, 'present': reported_keys == expected_keys}
        values.append(entry)
        if reported_keys != expected_keys:
            missing = list((collections.Counter(expected_keys) - collections.Counter(reported_keys)).elements())
            extra = list((collections.Counter(reported_keys) - collections.Counter(expected_keys)).elements())
            return Mismatch('fidelity/material/%d/image-program' % index, 'set',
                            'the source image program expects rows %r that the report lacks, and the report carries %r that '
                            'it does not expect' % (missing[:4], extra[:4]))
        named = {(feature, code): image for feature, _, code, image in expected if image is not None}
        for row in reported:
            if row.get('reasonCode') not in NAMED_IMAGE_CODES:
                continue
            match = NAMED_IMAGE_TEXT.search(row.get('description') or '')
            declared = int(match.group(1)) if match else None
            wanted = named.get((row.get('featureId'), row.get('reasonCode')))
            if declared != wanted:
                entry['present'] = False
                entry['namedImage'] = {'featureId': row.get('featureId'), 'declared': declared, 'expected': wanted}
                return Mismatch('fidelity/material/%d/%s' % (index, row.get('featureId')), 'value',
                                'row %s names image %r; the source samples image %r there'
                                % (row.get('reasonCode'), declared, wanted))
    return None


def check_fidelity(result, glb, fidelity_path, dump=None, pairing=None):
    check = result.check('fidelity rows: report versus GLB carrier and declared values')
    rows, fidelity, document = load_fidelity_rows(fidelity_path)
    # Schema 1 as stored; schema 2 (Shared 303ce00, SA-K4) expanded from its groups to one row per target, its
    # sourceRowCount and per-group counts and ranges checked first (carrier_fidelity_rows).
    carrier, carrier_summary, carrier_mismatch = carrier_fidelity_rows(glb)
    check.data['carrier'] = carrier_summary or {'schemaVersion': 1}
    if carrier_mismatch is not None:
        check.fail(carrier_mismatch)
        return
    # Rows are kept as a LIST of keys, never a dict keyed by row_key: a dict collapses a duplicated row to its last copy,
    # so a report carrying a row twice (or a wrong-count filled row ahead of the right one) would read as one agreeing
    # row. The report and the carrier are compared as multisets, every row is judged below, and the row-set checks
    # after the loop count occurrences (ModelGltfGeometry.NormalizeNormals / NormalizeTangents / LowerMorphs add each
    # of their featureIds at most once per target: lines 195-239, 299-321 and 434-441 at pinned Shared 591d083).
    report_list = []
    for row in rows:
        if row.get('isPending'):
            check.fail(Mismatch('fidelity/%s' % row.get('featureId'), 'pending', 'a resolved report still carries a pending row'))
            return
        report_list.append(row_key(row))
    carrier_list = [row_key(row) for row in carrier]
    report_counts = collections.Counter(report_list)
    carrier_counts = collections.Counter(carrier_list)

    def surplus(side, other):
        # A key absent from the other side is listed bare; a key present on both sides with fewer copies there is
        # listed with both counts.
        return [key if other.get(key, 0) == 0 else (key, 'x%d against x%d' % (side[key], other[key]))
                for key in side if side[key] > other.get(key, 0)]

    missing = surplus(report_counts, carrier_counts)
    extra = surplus(carrier_counts, report_counts)
    if missing or extra:
        check.fail(Mismatch('fidelity/rows', 'set', 'rows in the report but not the GLB: %r; in the GLB but not the report: %r' % (missing[:3], extra[:3])))
        return
    carrier_rows = collections.defaultdict(list)
    for row in carrier:
        carrier_rows[row_key(row)].append(row)
    paired = collections.Counter()
    group_declared = {row['group']: (row.get('bounds') or {}).get('observedError') for row in carrier if row.get('group') is not None}
    group_largest = {}
    for key, row in zip(report_list, rows):
        rb = row.get('bounds') or {}
        carrier_row = carrier_rows[key][paired[key]]  # the n-th report copy against the n-th carrier copy
        cb = carrier_row.get('bounds') or {}
        paired[key] += 1
        group = carrier_row.get('group')
        if group is None:
            if (rb.get('observedError'), rb.get('maximumError')) != (cb.get('observedError'), cb.get('maximumError')):
                check.fail(Mismatch('fidelity/%s' % key[4], 'bounds', 'report %r, GLB %r' % (rb, cb)))
                return
            continue
        # A grouped target (schema 2): the group keeps every member's accepted maximum and known/unknown state, and
        # its observedError is the maximum over the members, never an average, so a member's own observation is at
        # most the group's and the largest member reaches it (checked after the loop).
        if rb.get('maximumError') != cb.get('maximumError') or (rb.get('observedError') is None) != (cb.get('observedError') is None):
            check.fail(Mismatch('fidelity/%s' % key[4], 'bounds', 'report %r, GLB group %d %r (a group keeps the accepted maximum and '
                                'the known/unknown state of every member)' % (rb, group, cb)))
            return
        if rb.get('observedError') is not None:
            if rb['observedError'] > cb['observedError']:
                check.fail(Mismatch('fidelity/%s' % key[4], 'bounds', 'report observedError %r exceeds GLB group %d observedError %r, '
                                    'which must be the maximum over the group' % (rb['observedError'], group, cb['observedError'])))
                return
            group_largest[group] = max(group_largest.get(group, rb['observedError']), rb['observedError'])
    for group, largest in sorted(group_largest.items()):
        if largest != group_declared[group]:
            check.fail(Mismatch('fidelity/groups/%d' % group, 'bounds', 'GLB group %d declares observedError %r but the largest member '
                                'observation in the report is %r (the summary declares the maximum, never an average)'
                                % (group, group_declared[group], largest)))
            return
    values = []
    check.data['declaredValues'] = values  # live: a failure keeps the rows judged so far, including its diagnostics
    nodes = glb.json.get('nodes', [])
    parents = [n for n in nodes if str(n.get('name', '')).startswith('multitool coordinates/')]
    for row in rows:
        code = row.get('reasonCode')
        if code == 'coordinates.units-float32':
            match = re.search(r'stored float32 factor ([-+]?[0-9]*\.?[0-9]+(?:[eE][-+]?[0-9]+)?)', row.get('description', ''))
            declared = f32(float(match.group(1))) if match else None
            found = any(abs(f32(p['matrix'][0])) == declared or abs(f32(p['matrix'][1])) == declared or abs(f32(p['matrix'][2])) == declared
                        for p in parents if 'matrix' in p)
            values.append({'row': code, 'declared': declared, 'present': found})
            if not found:
                check.fail(Mismatch('fidelity/coordinates/units', 'value', 'declared factor %r not on any coordinate parent' % declared))
                return
        elif code == 'material.alpha-eight-bit-greater' and dump is not None:
            index = row['target']['index']
            state = dump.materials[index].get('renderState') or {}
            raw = state['alphaTest']['rawReference']
            declared = rules.alpha_cutoff_eight_bit_greater(raw)
            gmats = [g for g, d in pairing.material_map.items() if d == index]
            found = all(glb.json['materials'][g].get('alphaMode') == 'MASK' and f32(glb.json['materials'][g].get('alphaCutoff', 0.5)) == declared for g in gmats)
            values.append({'row': code, 'material': index, 'declared': declared, 'present': found})
            if not found or not gmats:
                check.fail(Mismatch('fidelity/material/%d/alpha' % index, 'value', 'declared MASK cutoff %r (T=%d) not on the GLB material' % (declared, raw)))
                return
        elif code == 'material.glossiness-to-roughness' and dump is not None:
            index = row['target']['index']
            gloss = dump.materials[index]['source']['glossiness']
            declared = rules.roughness_from_glossiness(gloss)
            gmats = [g for g, d in pairing.material_map.items() if d == index]
            found = all(f32((glb.json['materials'][g].get('pbrMetallicRoughness') or {}).get('roughnessFactor', 1.0)) == declared for g in gmats)
            values.append({'row': code, 'material': index, 'declared': declared, 'present': found})
            if not found or not gmats:
                check.fail(Mismatch('fidelity/material/%d/glossiness' % index, 'value', 'declared roughness %r not on the GLB material' % declared))
                return
        elif code in ('colors.non-opacity-alpha-omitted', 'colors.non-opacity-alpha-unit') and dump is not None:
            # Shared 8ca8c5e2 fix 5, ModelGltfPrimitives.UnitAlphaRow (lines 311-337): the row exists only under the
            # material's non-opacity promise and counts the alphas other than exactly one.
            target = row['target']
            prim = dump.meshes[target['index']]['primitives'][target['primitiveIndex']]
            material = dump.materials[prim.material_index] if prim.material_index is not None else None
            colors, _ = rules.expected_primary_colors(prim)
            replaced = int((colors[:, 3] != 1).sum())
            match = re.match(r'.*?: (\d+) of (\d+) vertices carry another source alpha', row.get('description') or '', re.S)
            declared = (int(match.group(1)), int(match.group(2))) if match else (0, prim.vertex_count)
            expected_code = 'colors.non-opacity-alpha-omitted' if replaced else 'colors.non-opacity-alpha-unit'
            ok = (rules.writes_unit_vertex_alpha(material) and code == expected_code and
                  (code == 'colors.non-opacity-alpha-unit' or (match is not None and declared == (replaced, prim.vertex_count))))
            values.append({'row': code, 'target': target, 'declared': list(declared), 'measuredReplaced': replaced,
                           'expectedRow': expected_code, 'present': ok})
            if not ok:
                check.fail(Mismatch('fidelity/vertex-colors/alpha', 'value', 'row %s declares %r; the dump material promise is %s and %d of %d alphas differ from one (expected %s)'
                                    % (code, declared, rules.writes_unit_vertex_alpha(material), replaced, prim.vertex_count, expected_code)))
                return
        elif code in ('geometry.skin-weights-signed-lane', 'geometry.skin-weights-duplicate-joints-merged') and dump is not None:
            # ModelGltfGeometry.NormalizeWeights (Shared 4b9b26f4 lines 565-665): SignedLaneRow and DuplicateJointRow
            # name the vertices they lowered; the count must equal rules.glb_written_weights' count.
            target = row['target']
            prim = dump.meshes[target['index']]['primitives'][target['primitiveIndex']]
            measured = {'signedVertices': 0, 'mergedVertices': 0}
            if prim.influences_per_vertex:
                _, _, measured = rules.glb_written_weights(prim.weights, prim.joint_indices, prim.influences_per_vertex, prim.vertex_count)
            key = 'signedVertices' if code == 'geometry.skin-weights-signed-lane' else 'mergedVertices'
            match = re.match(r'(\d+) of (\d+) vertices', row.get('description') or '')
            declared = (int(match.group(1)), int(match.group(2))) if match else None
            ok = declared == (measured[key], prim.vertex_count) and measured[key] > 0
            values.append({'row': code, 'target': target, 'declared': declared, 'measured': measured[key], 'present': ok})
            if not ok:
                check.fail(Mismatch('fidelity/%s' % row.get('featureId'), 'value', 'declared %r, the lane rule lowers %d of %d vertices'
                                    % (declared, measured[key], prim.vertex_count)))
                return
        elif code == 'material.unresolved-image-omitted' and dump is not None:
            # ModelGltfMaterials.OmitUnresolved (Shared 4b9b26f4 lines 387-414): the named image must be one the
            # material's source depends on, and its dump record must carry no content (ModelGltfImages.IsUnresolved).
            index = row['target']['index']
            match = re.search(r'samples image (\d+) ', row.get('description') or '')
            image = int(match.group(1)) if match else None
            references = {value for _, value in source_image_references(dump.materials[index])}
            ok = (image is not None and image in references and 0 <= image < len(dump.images) and
                  rules.image_unresolved(dump.images[image]))
            values.append({'row': code, 'material': index, 'image': image, 'present': ok})
            if not ok:
                check.fail(Mismatch('fidelity/material/%d/bindings' % index, 'value', 'row omits image %r, which is not an unresolved source dependency of the material' % image))
                return
        elif code == 'material.companion-carrier-unresolved' and dump is not None:
            # Owner ruling D-2 (ModelGltfMaterials.OmitUnresolved and OrphanedCompanion, Shared patch staged in
            # TestOutput/phasef-d2-dropped-row-20261014): the named image must be the material's packed companion, whose
            # content exists while its normal image's does not (writer_rules.orphaned_companion over the source program).
            index = row['target']['index']
            match = re.search(r'samples image (\d+) ', row.get('description') or '')
            image = int(match.group(1)) if match else None
            plan, _ = image_material_plan(dump.materials[index], dump.images)
            companion = ((plan or {}).get('material') or {}).get('specularTexture') or {}
            ok = (image is not None and companion.get('imageIndex') == image and
                  ((plan or {}).get('omittedRoles') or {}).get('specular') == 'omittedOrphanedCompanion')
            values.append({'row': code, 'material': index, 'image': image, 'present': ok})
            if not ok:
                check.fail(Mismatch('fidelity/material/%d/bindings' % index, 'value', 'row drops image %r as a packed companion without its normal image, but the source program has no such companion' % image))
                return
        elif code in ('geometry.normals-preserved', 'geometry.normal-direction-absent') and dump is not None:
            target = row['target']
            prim = dump.meshes[target['index']]['primitives'][target['primitiveIndex']]
            expected_code, expected_m, expected_n, changed = expected_normals_row(prim)
            values.append({'row': code, 'target': target, 'expectedRow': expected_code, 'measuredReconstructed': expected_m,
                           'measuredFilled': expected_n, 'changed': changed, 'present': code == expected_code and row.get('outcome') == 'Exact'})
            if code == 'geometry.normal-direction-absent':
                check.fail(Mismatch('fidelity/geometry/normals', 'unsupported', 'the report declares a referenced zero normal unreconstructible (no GLB is written) but a GLB exists; the oracle counts %d referenced and %d unreferenced zero lanes'
                                    % (expected_m, expected_n)))
                return
            if code != expected_code or row.get('outcome') != 'Exact':
                check.fail(Mismatch('fidelity/geometry/normals', 'row', 'report has %s (%s), the normals rule expects %s Exact (%d referenced and %d unreferenced zero lanes, changed %s)'
                                    % (code, row.get('outcome'), expected_code, expected_m, expected_n, changed)))
                return
        elif code == 'geometry.normals-normalized' and dump is not None:
            target = row['target']
            prim = dump.meshes[target['index']]['primitives'][target['primitiveIndex']]
            expected_code, expected_m, expected_n, _ = expected_normals_row(prim)
            if code != expected_code:
                # A zero lane takes the reconstruction branch instead (ModelGltfGeometry line 195); the writer never
                # normalizes and reconstructs on one primitive.
                values.append({'row': code, 'target': target, 'expectedRow': expected_code, 'measuredReconstructed': expected_m,
                               'measuredFilled': expected_n, 'present': False})
                check.fail(Mismatch('fidelity/geometry/normals', 'row', 'report has %s, the normals rule expects %s (%d referenced and %d unreferenced zero lanes take the reconstruction branch, not normalization)'
                                    % (code, expected_code, expected_m, expected_n)))
                return
            _, measured, _, _ = rules.normalize_normals(prim.normals, prim.normal_mode)
            bounds = row.get('bounds') or {}
            declared = bounds.get('observedError')
            close = declared is not None and abs(declared - measured) <= 1e-9
            expected_outcome = 'Approximated' if measured <= 0.1 else 'Degraded'
            entry = {'row': code, 'target': target, 'declared': declared, 'measured': measured, 'present': close,
                     'outcome': row.get('outcome'), 'expectedOutcome': expected_outcome}
            values.append(entry)
            if not close:
                # Diagnostics only: the previous pin (6c94992) measured this row with the acos form. A declared value
                # that equals it names the writer that produced the report; the expectation stays the pinned atan2 form.
                previous = rules.previous_pin_normal_degrees(prim.normals, prim.normal_mode)
                entry['measuredPreviousPinAcosForm'] = previous
                from_previous = declared is not None and abs(declared - previous) <= 1e-9
                entry['declaredMatchesPreviousPin'] = from_previous
                check.fail(Mismatch('fidelity/geometry/normals', 'value', 'declared %r degrees, measured %r (atan2 formula, since Shared 0fe3212)%s' % (
                    declared, measured, ('; the declared value equals the previous pin\'s acos-form measurement %r, so this report was written by the previous writer (6c94992)' % previous)
                    if from_previous else '; the previous pin\'s acos form gives %r, which does not match either' % previous)))
                return
            if bounds.get('maximumError') != 0.1 or row.get('outcome') != expected_outcome:
                check.fail(Mismatch('fidelity/geometry/normals', 'outcome', 'outcome %r with bound %r; %r degrees against the 0.1 threshold expects %s'
                                    % (row.get('outcome'), bounds.get('maximumError'), measured, expected_outcome)))
                return
        elif code in TANGENT_ROW_CODES and dump is not None:
            # ModelGltfGeometry.NormalizeTangents (pinned Shared 591d083): the row must be the one
            # writer_rules.expected_tangent_rows derives for this featureId, with its outcome, its bound, and for the
            # two placeholder rows the declared count equal to the oracle's count of unreferenced zero-direction lanes.
            target = row['target']
            feature = row.get('featureId')
            where = 'fidelity/%s' % feature
            prim = dump.meshes[target['index']]['primitives'][target['primitiveIndex']]
            if prim.tangents is None:
                check.fail(Mismatch(where, 'presence', 'row %s on a primitive whose dump has no tangents' % code))
                return
            plan = rules.tangent_plan(prim.tangents, prim.indices)
            measured = plan['maxDegrees']
            expected = next((r for r in plan['rows'] if r['featureId'] == feature), None)
            expected_code = expected['reasonCode'] if expected is not None else None
            counts = '%d invalid lanes, %d normalized, %d unreferenced zero-direction lanes, changed %s, %r degrees' % (
                plan['invalidCount'], plan['normalizedCount'], plan['unreferencedCount'], plan['changed'], measured)
            entry = {'row': code, 'featureId': feature, 'target': target, 'measured': measured, 'changed': plan['changed'],
                     'invalidLanes': plan['invalidCount'], 'normalizedLanes': plan['normalizedCount'], 'placeholderLanes': plan['unreferencedCount'],
                     'expectedRow': expected_code, 'expectedRows': [[r['featureId'], r['reasonCode']] for r in plan['rows']],
                     'present': code == expected_code}
            values.append(entry)
            if code == 'geometry.tangent-basis-unsupported':
                check.fail(Mismatch(where, 'unsupported', 'the report declares the tangent basis unsupported (no GLB is written) but a GLB exists; the oracle counts %d invalid lane(s)' % plan['invalidCount']))
                return
            if code != expected_code:
                check.fail(Mismatch(where, 'row', 'report has %s under %s, the tangent rule expects %s there (%s; expected rows %r)'
                                    % (code, feature, expected_code, counts, entry['expectedRows'])))
                return
            if code == 'geometry.tangents-normalized':
                bounds = row.get('bounds') or {}
                declared = bounds.get('observedError')
                close = declared is not None and abs(declared - measured) <= 1e-9
                expected_outcome = expected['outcome']
                entry.update({'declared': declared, 'present': close, 'outcome': row.get('outcome'), 'expectedOutcome': expected_outcome})
                if not close:
                    check.fail(Mismatch(where, 'value', 'declared %r degrees, measured %r (atan2 formula)' % (declared, measured)))
                    return
                if bounds.get('maximumError') != rules.MAXIMUM_TANGENT_DEGREES or row.get('outcome') != expected_outcome:
                    check.fail(Mismatch(where, 'outcome', 'outcome %r with bound %r; %r degrees against the 0.1 threshold expects %s'
                                        % (row.get('outcome'), bounds.get('maximumError'), measured, expected_outcome)))
                    return
                continue
            if row.get('outcome') != expected['outcome'] or row.get('bounds') is not None:
                check.fail(Mismatch(where, 'outcome', 'row %s is %r with bounds %r; the tangent rule expects %s with no bound'
                                    % (code, row.get('outcome'), row.get('bounds'), expected['outcome'])))
                return
            if code in ('geometry.unreferenced-tangents-filled', 'geometry.unreferenced-tangent-placeholders'):
                pattern = FILLED_TANGENTS_TEXT if code == 'geometry.unreferenced-tangents-filled' else PLACEHOLDER_TANGENTS_TEXT
                match = pattern.search(row.get('description', ''))
                declared = int(match.group(1)) if match else None
                agree = declared is not None and declared == expected['count'] == plan['unreferencedCount'] and declared > 0
                entry.update({'declaredCount': declared, 'measuredCount': plan['unreferencedCount'], 'present': agree})
                if not agree:
                    check.fail(Mismatch(where, 'count', 'row %s declares %r unused zero-tangent slot(s) (pattern %r); the oracle counts %d unreferenced zero-direction lanes'
                                        % (code, declared, pattern.pattern, plan['unreferencedCount'])))
                    return
        elif code in ('geometry.unreferenced-normals-filled', 'geometry.zero-normals-reconstructed') and dump is not None:
            target = row['target']
            prim = dump.meshes[target['index']]['primitives'][target['primitiveIndex']]
            # expected_code is a normalized or preserved code when the primitive has no zero lane: the writer emits a
            # reconstruction row only inside its zero-lane branch (ModelGltfGeometry line 195), so a row declaring
            # 'Reconstructed 0 ... Filled 0' there is a row mismatch, never an agreeing count.
            expected_code, expected_m, expected_n, _ = expected_normals_row(prim)
            reconstructed = re.search(r'Reconstructed (\d+) zero normal\(s\)', row.get('description', ''))
            filled = re.search(r'Filled (\d+) unused zero-normal slots', row.get('description', ''))
            declared_m = int(reconstructed.group(1)) if reconstructed else None
            declared_n = int(filled.group(1)) if filled else None
            agree = (declared_m, declared_n) == (expected_m, expected_n) and code == expected_code and row.get('outcome') == 'Degraded'
            values.append({'row': code, 'target': target, 'declaredReconstructed': declared_m, 'declaredFilled': declared_n,
                           'measuredReconstructed': expected_m, 'measuredFilled': expected_n, 'expectedRow': expected_code, 'present': agree})
            if not agree:
                check.fail(Mismatch('fidelity/geometry/normals', 'count', 'row %s (%s) declares %r reconstructed and %r filled; the oracle counts %d referenced and %d unreferenced zero lanes (expects %s)'
                                    % (code, row.get('outcome'), declared_m, declared_n, expected_m, expected_n, expected_code)))
                return
        elif code == 'geometry.unreferenced-normal-placeholders' and dump is not None:
            target = row['target']
            prim = dump.meshes[target['index']]['primitives'][target['primitiveIndex']]
            zero_mask, referenced = zero_normal_lanes(prim)
            expected_n = int((zero_mask & ~referenced).sum())
            match = re.search(r'Exactly (\d+) zero-normal vertex slot\(s\)', row.get('description', ''))
            declared_n = int(match.group(1)) if match else None
            agree = declared_n == expected_n and expected_n > 0 and row.get('outcome') == 'Degraded'
            values.append({'row': code, 'target': target, 'declaredFilled': declared_n, 'measuredFilled': expected_n, 'present': agree})
            if not agree:
                check.fail(Mismatch('fidelity/geometry/unreferenced-normal-slots', 'count', 'row declares %r placeholder slot(s) (%s); the oracle counts %d unreferenced zero lanes'
                                    % (declared_n, row.get('outcome'), expected_n)))
                return
        elif code == 'geometry.clockwise-front-reversed' and dump is not None:
            values.append({'row': code, 'target': row['target'], 'present': True, 'note': 'checked by the accessor comparison (indices reversed)'})
        elif code in ('normal-map.green-inverted', 'normal-map.scalar-packed', 'image.normal-z-quantized'):
            values.append({'row': code, 'target': row['target'], 'present': True, 'note': 'checked by the image comparison'})
    if dump is not None:
        # ModelGltfGeometry.LowerMorphs lines 438-441 (pinned Shared 591d083): the morph-tangent row exists exactly when
        # the base tangents changed (NormalizeTangents' ``changed``: a normalized lane or, since 1c2f5b7, a filled
        # unreferenced zero-direction lane, lines 277 and 287) and the target carries tangent deltas. Judged on every
        # primitive the writer evaluated (one that has a tangent row: geometry/tangents, or since 591d083
        # geometry/unreferenced-tangent-slots or geometry/tangent-normalization, so a report missing only its
        # geometry/tangents row is caught by the row-set check below, not here), over every morph target of its dump
        # primitive. The row is added at most once per target (lines 438-441), so a target carrying it twice fails too.
        evaluated = sorted({(k[1], k[2]) for k in report_list if k[0] == 'Primitive' and k[4] in TANGENT_ROW_FEATURES})
        morph_list = [(k[1], k[2], k[3]) for k in report_list
                      if k[0] == 'MorphTarget' and k[4] == 'geometry/morph-tangent-deformation' and k[6] == 'geometry.normalized-base-tangent-morph-unbounded']
        morph_rows = set(morph_list)
        morph_twice = sorted(k for k, n in collections.Counter(morph_list).items() if n > 1)
        expected_rows = set()
        targets_judged = 0
        for mi, pi in evaluated:
            prim = dump.meshes[mi]['primitives'][pi]
            changed = prim.tangents is not None and rules.tangent_plan(prim.tangents, prim.indices)['changed']
            for ti, dtarget in enumerate(prim.morph_targets):
                targets_judged += 1
                if changed and dtarget['tangentDeltas'] is not None:
                    expected_rows.add((mi, pi, ti))
        entry = {'row': 'geometry.normalized-base-tangent-morph-unbounded', 'morphTargetsJudged': targets_judged,
                 'expected': sorted(expected_rows), 'reported': sorted(morph_rows), 'present': expected_rows == morph_rows and not morph_twice}
        if morph_twice:
            entry['reportedMoreThanOnce'] = morph_twice
        values.append(entry)
        if expected_rows != morph_rows:
            check.fail(Mismatch('fidelity/geometry/morph-tangent-deformation', 'set', 'the rule expects the row on targets %r, the report carries it on %r'
                                % (sorted(expected_rows - morph_rows), sorted(morph_rows - expected_rows))))
            return
        if morph_twice:
            check.fail(Mismatch('fidelity/geometry/morph-tangent-deformation', 'set', 'the report carries the row more than once on targets %r; '
                                'the writer adds it at most once per target' % morph_twice))
            return
        # ModelGltfGeometry.NormalizeTangents emits exactly the rows writer_rules.expected_tangent_rows derives (lines
        # 299-321): one geometry/tangents row, the geometry/unreferenced-tangent-slots row exactly when N > 0, and the
        # normalization row under geometry/tangent-normalization when N > 0 (under geometry/tangents otherwise). Judged
        # as a set of (featureId, reason code, outcome) on every primitive that has any tangent row AND on every dump
        # primitive with tangents that a GLB primitive maps to (the writer lowered it), so a missing placeholder,
        # filled or normalization row fails although no such row is present to be judged above. ``reported`` keeps
        # every occurrence (a list, not a set), so a row the report carries twice fails as well: each featureId is added
        # at most once per primitive.
        tangent_evaluated = {(k[1], k[2]) for k in report_list if k[0] == 'Primitive' and k[4] in TANGENT_ROW_FEATURES}
        if pairing is not None:
            tangent_evaluated |= {mapped for mapped in pairing.primitive_map.values()
                                  if dump.meshes[mapped[0]]['primitives'][mapped[1]].tangents is not None}
        tangent_placeholder_primitives = []
        for mi, pi in sorted(tangent_evaluated):
            prim = dump.meshes[mi]['primitives'][pi]
            if prim.tangents is None:
                continue  # a tangent row on a primitive without tangents already failed above
            plan = rules.tangent_plan(prim.tangents, prim.indices)
            expected_set = sorted((r['featureId'], r['reasonCode'], r['outcome']) for r in plan['rows'])
            reported = sorted((k[4], k[6], k[5]) for k in report_list
                              if k[0] == 'Primitive' and k[1] == mi and k[2] == pi and k[4] in TANGENT_ROW_FEATURES)
            if reported != expected_set:
                values.append({'row': 'geometry/tangents (row set)', 'target': {'index': mi, 'primitiveIndex': pi},
                               'expected': expected_set, 'reported': reported, 'present': False})
                check.fail(Mismatch('fidelity/geometry/tangents', 'set', 'meshes/%d/primitives/%d carries %r, the tangent rule expects exactly %r '
                                    '(%d invalid, %d normalized, %d unreferenced zero-direction lanes)'
                                    % (mi, pi, reported, expected_set, plan['invalidCount'], plan['normalizedCount'], plan['unreferencedCount'])))
                return
            if plan['unreferencedCount']:
                tangent_placeholder_primitives.append([mi, pi, plan['unreferencedCount']])
        values.append({'row': 'geometry/tangents (row set)', 'primitivesJudged': len(tangent_evaluated),
                       'placeholderPrimitives': tangent_placeholder_primitives, 'present': True})
        # ModelGltfGeometry.NormalizeNormals emits exactly one geometry/normals row per evaluated primitive and the
        # geometry/unreferenced-normal-slots row exactly when N > 0 (lines 195-239). Judged on every primitive that has
        # a geometry/normals row, so a normalized or preserved row on a primitive with a zero lane, a reconstruction row
        # on one without, or an ABSENT placeholder row fails even though no such row is present to be judged above. Both
        # rows are added at most once per primitive, so every occurrence is counted: a duplicated geometry/normals row
        # fails the exactly-one comparison and a duplicated placeholder row fails below.
        evaluated = sorted({(k[1], k[2]) for k in report_list if k[0] == 'Primitive' and k[4] == 'geometry/normals'})
        placeholder_list = [(k[1], k[2]) for k in report_list if k[0] == 'Primitive' and k[4] == 'geometry/unreferenced-normal-slots']
        placeholder_rows = set(placeholder_list)
        placeholder_twice = sorted(k for k, n in collections.Counter(placeholder_list).items() if n > 1)
        expected_placeholders = set()
        for mi, pi in evaluated:
            prim = dump.meshes[mi]['primitives'][pi]
            expected_code, expected_m, expected_n, _ = expected_normals_row(prim)
            reported = sorted(k[6] for k in report_list if k[0] == 'Primitive' and k[1] == mi and k[2] == pi and k[4] == 'geometry/normals')
            if reported != [expected_code]:
                values.append({'row': 'geometry/normals', 'target': {'index': mi, 'primitiveIndex': pi}, 'expectedRow': expected_code,
                               'reported': reported, 'present': False})
                check.fail(Mismatch('fidelity/geometry/normals', 'row', 'meshes/%d/primitives/%d carries %r, the normals rule expects exactly [%s] (%d referenced and %d unreferenced zero lanes)'
                                    % (mi, pi, reported, expected_code, expected_m, expected_n)))
                return
            if expected_n > 0:
                expected_placeholders.add((mi, pi))
        entry = {'row': 'geometry.unreferenced-normal-placeholders', 'primitivesJudged': len(evaluated),
                 'expected': sorted(expected_placeholders), 'reported': sorted(placeholder_rows),
                 'present': expected_placeholders == placeholder_rows and not placeholder_twice}
        if placeholder_twice:
            entry['reportedMoreThanOnce'] = placeholder_twice
        values.append(entry)
        if expected_placeholders != placeholder_rows:
            check.fail(Mismatch('fidelity/geometry/unreferenced-normal-slots', 'set', 'the rule expects the placeholder row on primitives %r, the report carries it on %r'
                                % (sorted(expected_placeholders - placeholder_rows), sorted(placeholder_rows - expected_placeholders))))
            return
        if placeholder_twice:
            check.fail(Mismatch('fidelity/geometry/unreferenced-normal-slots', 'set', 'the report carries the placeholder row more than once on primitives %r; '
                                'the writer adds it at most once per primitive' % placeholder_twice))
            return
    if dump is not None and pairing is not None:
        mismatch = material_program_rows_mismatch(rows, dump, pairing, values)
        if mismatch is not None:
            check.fail(mismatch)
            return
    check.data['declaredValues'] = values
    check.data['rowCount'] = len(rows)
    check.data['carrierRowCount'] = len(carrier)
    check.data['summary'] = {k: fidelity.get(k) for k in ('exact', 'converted', 'approximated', 'degraded', 'metadata', 'dropped', 'pending')}
    check.ok('%d rows agree with the GLB carrier; %d declared values checked' % (len(rows), len(values)))


def mutate_alpha_cutoff(glb_bytes, material_index, cutoff):
    """A copy of the GLB whose JSON chunk carries alphaCutoff = cutoff on one material (BIN chunk unchanged)."""
    glb = Glb(glb_bytes)
    document = json.loads(glb.json_bytes.decode('utf-8'))
    document['materials'][material_index]['alphaCutoff'] = cutoff
    return rebuild_glb(document, glb.bin)


def rebuild_glb(document, bin_chunk):
    json_bytes = json.dumps(document, separators=(',', ':')).encode('utf-8')
    json_bytes += b' ' * ((4 - len(json_bytes) % 4) % 4)
    bin_chunk = bytes(bin_chunk) + b'\0' * ((4 - len(bin_chunk) % 4) % 4)
    total = 12 + 8 + len(json_bytes) + (8 + len(bin_chunk) if bin_chunk else 0)
    out = struct.pack('<4sII', b'glTF', 2, total) + struct.pack('<I4s', len(json_bytes), b'JSON') + json_bytes
    if bin_chunk:
        out += struct.pack('<I4s', len(bin_chunk), b'BIN\0') + bin_chunk
    return out


def mutate_uv_shift(glb_bytes, texel):
    """A copy of the GLB with every TEXCOORD_0 u component shifted by one texel (1/width of the base texture)."""
    glb = Glb(glb_bytes)
    bin_chunk = bytearray(glb.bin)
    touched = 0
    for mesh in glb.json.get('meshes', []):
        for primitive in mesh['primitives']:
            index = primitive['attributes'].get('TEXCOORD_0')
            if index is None:
                continue
            accessor = glb.json['accessors'][index]
            view = glb.json['bufferViews'][accessor['bufferView']]
            stride = view.get('byteStride', 8)
            base = view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
            for vertex in range(accessor['count']):
                offset = base + vertex * stride
                u = struct.unpack_from('<f', bin_chunk, offset)[0]
                struct.pack_into('<f', bin_chunk, offset, np.float32(u + texel))
                touched += 1
    return rebuild_glb(json.loads(glb.json_bytes.decode('utf-8')), bytes(bin_chunk)), touched


def accessor_element_offset(glb, accessor_index, element):
    """The absolute BIN offset of one element of a bufferView-backed accessor (interleaved views through byteStride)."""
    accessor = glb.json['accessors'][accessor_index]
    view = glb.json['bufferViews'][accessor['bufferView']]
    from glb_reader import COMPONENT_DTYPES, TYPE_COMPONENTS
    element_bytes = COMPONENT_DTYPES[accessor['componentType']].itemsize * TYPE_COMPONENTS[accessor['type']]
    stride = view.get('byteStride') or element_bytes
    return view.get('byteOffset', 0) + accessor.get('byteOffset', 0) + element * stride


def tangent_placeholder_lanes(dump, pairing, gi, pi):
    """The unreferenced zero-direction tangent lanes (``writer_rules.tangent_plan``, the (1, 0, 0, w) placeholders) of
    the dump primitive GLB primitive (gi, pi) maps to, or None when it maps to none, carries no tangents, or its
    indices leave the vertex domain (the writer throws there; the accessor check reports it)."""
    if dump is None or pairing is None or (gi, pi) not in pairing.primitive_map:
        return None
    di, dpi = pairing.primitive_map[(gi, pi)]
    prim = dump.meshes[di]['primitives'][dpi]
    if prim.tangents is None:
        return None
    try:
        return rules.tangent_plan(prim.tangents, prim.indices)['placeholder']
    except ValueError:
        return None


def mutate_tangent_w(glb_bytes, dump=None, pairing=None):
    """A copy of the GLB with the handedness sign (w) of one TANGENT lane of the first tangent-bearing primitive flipped
    (its sign bit inverted, so +1 becomes -1 and -1 becomes +1): lane 0, or, when the dump says the primitive carries
    tangent placeholders (``tangent_placeholder_lanes``), the first lane that is NOT one, so the flip lands in the
    authored lanes the ``TANGENT`` stream compares (a flip on a placeholder lane is reported on the placeholder stream,
    which is the other control's). Returns (mutated bytes, description) or (None, None) when no primitive carries a
    TANGENT accessor with such a lane."""
    glb = Glb(glb_bytes)
    for gi, mesh in enumerate(glb.json.get('meshes', [])):
        for pi, primitive in enumerate(mesh['primitives']):
            index = primitive['attributes'].get('TANGENT')
            count = glb.json['accessors'][index]['count'] if index is not None else 0
            if index is None or count == 0:
                continue
            lane = 0
            placeholders = tangent_placeholder_lanes(dump, pairing, gi, pi)
            skipped = None
            if placeholders is not None and placeholders.size == count and placeholders.any():
                free = np.flatnonzero(~placeholders)
                if free.size == 0:
                    continue
                lane = int(free[0])
                skipped = int(placeholders.sum())
            bin_chunk = bytearray(glb.bin)
            offset = accessor_element_offset(glb, index, lane) + 12
            old = struct.unpack_from('<f', bin_chunk, offset)[0]
            bits = struct.unpack_from('<I', bin_chunk, offset)[0] ^ 0x80000000
            struct.pack_into('<I', bin_chunk, offset, bits)
            new = struct.unpack_from('<f', bin_chunk, offset)[0]
            description = {'mesh': gi, 'primitive': pi, 'lane': lane, 'wBefore': old, 'wAfter': new, 'where': 'meshes/%d/primitives/%d' % (gi, pi)}
            if skipped is not None:
                description['tangentPlaceholderLanes'] = skipped
            return rebuild_glb(json.loads(glb.json_bytes.decode('utf-8')), bytes(bin_chunk)), description
    return None, None


def mutate_placeholder_tangent(glb_bytes, dump, pairing):
    """A copy of the GLB in which the first unreferenced zero-direction tangent lane (a lane the writer fills with
    (1, 0, 0, w), ModelGltfGeometry line 281 at pinned Shared 591d083) of the first primitive that has one is rewritten
    as (0, 1, 0, w), its stored w kept: still a unit direction with an exact handedness, so a length or handedness test
    cannot see it and only the exact placeholder comparison can. Returns (mutated bytes, description) or (None, None)
    when no such lane exists."""
    glb = Glb(glb_bytes)
    for gi, mesh in enumerate(glb.json.get('meshes', [])):
        for pi, primitive in enumerate(mesh['primitives']):
            index = primitive['attributes'].get('TANGENT')
            if index is None:
                continue
            placeholders = tangent_placeholder_lanes(dump, pairing, gi, pi)
            if placeholders is None or not placeholders.any() or glb.json['accessors'][index]['count'] != placeholders.size:
                continue
            lane = int(np.flatnonzero(placeholders)[0])
            bin_chunk = bytearray(glb.bin)
            offset = accessor_element_offset(glb, index, lane)
            before = list(struct.unpack_from('<4f', bin_chunk, offset))
            struct.pack_into('<3f', bin_chunk, offset, 0.0, 1.0, 0.0)
            after = list(struct.unpack_from('<4f', bin_chunk, offset))
            description = {'mesh': gi, 'primitive': pi, 'lane': lane, 'before': before, 'after': after,
                           'placeholderLanes': int(placeholders.sum()), 'where': 'meshes/%d/primitives/%d' % (gi, pi)}
            return rebuild_glb(json.loads(glb.json_bytes.decode('utf-8')), bytes(bin_chunk)), description
    return None, None


def mutate_placeholder_normal(glb_bytes, dump, pairing):
    """A copy of the GLB in which the first unreferenced zero-normal lane (a lane the writer fills with UnitY) of the
    first primitive that has one is rewritten as (1, 0, 0): unit length, so a length check cannot see it and only the
    exact placeholder comparison can. Returns (mutated bytes, description) or (None, None) when no such lane exists."""
    glb = Glb(glb_bytes)
    for gi, mesh in enumerate(glb.json.get('meshes', [])):
        for pi, primitive in enumerate(mesh['primitives']):
            index = primitive['attributes'].get('NORMAL')
            if index is None or (gi, pi) not in pairing.primitive_map:
                continue
            di, dpi = pairing.primitive_map[(gi, pi)]
            prim = dump.meshes[di]['primitives'][dpi]
            zero_mask, referenced = zero_normal_lanes(prim)
            placeholders = np.flatnonzero(zero_mask & ~referenced)
            if placeholders.size == 0 or glb.json['accessors'][index]['count'] != prim.vertex_count:
                continue
            lane = int(placeholders[0])
            bin_chunk = bytearray(glb.bin)
            offset = accessor_element_offset(glb, index, lane)
            before = list(struct.unpack_from('<3f', bin_chunk, offset))
            struct.pack_into('<3f', bin_chunk, offset, 1.0, 0.0, 0.0)
            description = {'mesh': gi, 'primitive': pi, 'lane': lane, 'before': before, 'after': [1.0, 0.0, 0.0],
                           'placeholderLanes': int(placeholders.size), 'where': 'meshes/%d/primitives/%d' % (gi, pi)}
            return rebuild_glb(json.loads(glb.json_bytes.decode('utf-8')), bytes(bin_chunk)), description
    return None, None


def geometry_control_verdict(probe, pristine, stream, kind='value'):
    """Whether a mutated copy was detected AT THE MUTATED STREAM by a comparison the pristine check did not already fail.

    Detected (True) only when the probe's first mismatch is a ``kind`` mismatch (``value``: the element comparison)
    whose ``where`` is exactly ``stream``, the mutated primitive's own stream label, and the pristine accessor check on
    the untouched GLB did not itself fail at that stream. A ``presence`` or ``unsupported`` failure on the stream never
    compared the mutated bytes and is not a detection. When the pristine check fails at the same stream, or ahead of
    it, the probe reproduces the pristine failure and not the mutation, so the control cannot discriminate and reads
    not applicable (None) naming the masking mismatch. Otherwise it reads NOT detected (False)."""
    check = probe.checks[-1]
    first = check.mismatches[0] if check.mismatches else None
    masking = pristine.mismatches[0] if pristine is not None and pristine.passed is False and pristine.mismatches else None
    if masking is not None and (first is None or first.where == masking.where):
        return None, ('not applicable: the pristine accessor check already fails at %s (%s), so a mismatch there cannot be told apart from the mutation'
                      % (masking.where, masking.kind))
    if check.passed is False and first is not None and first.where == stream and first.kind == kind:
        return True, 'mismatch reported at %s' % first.where
    if masking is not None:
        return None, 'not applicable: the pristine accessor check already fails at %s, so the mutation cannot be told apart' % masking.where
    return False, 'NOT detected (probe %s%s; expected a %s mismatch at %s)' % (
        'passed' if check.passed else 'failed', (' at %s (%s)' % (first.where, first.kind)) if first is not None else '', kind, stream)


def mutated_stream(dump, pairing, description, stream):
    """The exact ``where`` label ``check_geometry`` gives one stream of the mutated GLB primitive
    (``meshes/<g>/primitives/<p> (<dump primitive name>)/<stream>``), so a control's verdict names the mutated stream
    itself and not a morph target's or another primitive's stream of the same name."""
    di, dpi = pairing.primitive_map[(description['mesh'], description['primitive'])]
    return 'meshes/%d/primitives/%d (%s)/%s' % (description['mesh'], description['primitive'], dump.meshes[di]['primitives'][dpi].name, stream)


CONTROL_TANGENT_W = 'handedness sign of one TANGENT lane flipped in a copy of the GLB'
CONTROL_PLACEHOLDER = 'one unreferenced zero-normal placeholder lane rewritten as (1, 0, 0) in a copy of the GLB'
CONTROL_TANGENT_PLACEHOLDER = 'one unreferenced zero-tangent placeholder lane rewritten as (0, 1, 0, w) in a copy of the GLB'

# The three accessor controls. Each names its mutation (a callable of (GLB bytes, dump, pairing) returning (mutated bytes,
# description) or (None, None) when the sample has nothing to mutate), the stream label the verdict must see the
# mismatch on, the file the mutated copy is saved as, the not-applicable reason, and how the description reads.
GEOMETRY_CONTROLS = {
    CONTROL_TANGENT_W: {
        # The tangent comparison keeps every w exactly (ModelGltfGeometry keeps the source w on every lane it writes:
        # lines 281, 286 and 296 at pinned Shared 591d083), so a flipped sign must be reported as a value mismatch on
        # that primitive's TANGENT stream; the flip avoids the placeholder lanes, which the next control owns.
        'mutate': mutate_tangent_w,
        'stream': TANGENT_STREAM,
        'file': 'control-tangent-w-flip.glb',
        'notApplicable': 'not applicable: no primitive carries a TANGENT accessor',
        'describe': lambda d: '%s lane %d w %r -> %r' % (d['where'], d['lane'], d['wBefore'], d['wAfter']),
    },
    CONTROL_PLACEHOLDER: {
        # The lane stays unit length, so only the exact (0, 1, 0) comparison of the placeholder lanes can report it, and
        # the verdict names that comparison's own stream label (a mismatch on the non-zero source lanes is not a detection).
        'mutate': mutate_placeholder_normal,
        'stream': PLACEHOLDER_STREAM,
        'file': 'control-placeholder-normal.glb',
        'notApplicable': 'not applicable: no primitive has a zero-normal lane that no triangle index references',
        'describe': lambda d: '%s lane %d (one of %d placeholder lanes) rewritten %r -> %r' % (
            d['where'], d['lane'], d['placeholderLanes'], d['before'], d['after']),
    },
    CONTROL_TANGENT_PLACEHOLDER: {
        # The rewritten lane keeps a unit direction and its exact handedness, so only the exact (1, 0, 0, w) comparison
        # of the tangent placeholder lanes can report it; the verdict names that comparison's own stream label (a
        # mismatch on the authored TANGENT lanes, compared first, is masking, not detection).
        'mutate': mutate_placeholder_tangent,
        'stream': TANGENT_PLACEHOLDER_STREAM,
        'file': 'control-placeholder-tangent.glb',
        'notApplicable': 'not applicable: no primitive has a zero-direction tangent lane that no triangle index references',
        'describe': lambda d: '%s lane %d (one of %d tangent placeholder lanes) rewritten %r -> %r' % (
            d['where'], d['lane'], d['placeholderLanes'], d['before'], d['after']),
    },
}
GEOMETRY_CONTROL_ORDER = (CONTROL_TANGENT_W, CONTROL_PLACEHOLDER, CONTROL_TANGENT_PLACEHOLDER)


def run_geometry_control(name, sample_id, glb_bytes, dump, pairing, pristine, work_dir):
    """One accessor control (``GEOMETRY_CONTROLS[name]``) on a copy of the GLB: mutate the copy, run ``check_geometry`` on
    it against the untouched dump, judge with ``geometry_control_verdict`` on the mutated primitive's own stream label,
    save the copy. ``pristine`` is the sample's own accessor check on the untouched GLB (None when it was not run).
    Returns the control dict the receipt records."""
    spec = GEOMETRY_CONTROLS[name]
    control = {'name': name, 'detected': None, 'detail': None}
    mutated, description = spec['mutate'](glb_bytes, dump, pairing)
    if mutated is None:
        control['detail'] = spec['notApplicable']
        return control
    probe = HopResult('B-control', sample_id)
    check_geometry(probe, Glb(mutated), dump, pairing)
    stream = mutated_stream(dump, pairing, description, spec['stream'])
    detected, verdict = geometry_control_verdict(probe, pristine, stream)
    control['expectedMismatchWhere'] = stream
    control['detected'] = detected
    control['detail'] = '%s: %s' % (spec['describe'](description), verdict)
    control['mutation'] = description
    control['firstMismatch'] = probe.checks[-1].mismatches[0].to_dict() if probe.checks[-1].mismatches else None
    os.makedirs(work_dir, exist_ok=True)
    path = os.path.join(work_dir, spec['file'])
    with open(path, 'wb') as f:
        f.write(mutated)
    control['files'] = {'glb': path, 'glbSha256': sha256_bytes(mutated)}
    return control


CONTROL_MASK = 'MASK alpha cutoff written as T/255 in a copy of the GLB'


def run_mask_control(sample_id, glb_bytes, glb, dump, pairing, work_dir):
    """The MASK control: the cutoff of the first material that takes the eight-bit Greater MASK rule is rewritten as
    T/255 in a copy of the GLB (``control-mask-cutoff.glb`` under ``work_dir``) and ``check_materials`` runs on it
    against the untouched dump; any failure reads detected (the corpus verdict since the first cut). The same function
    serves the corpus run (``run_controls``) and the synthetic exercise. Returns the control dict the receipt records."""
    control = {'name': CONTROL_MASK, 'detected': None, 'detail': None}
    mask_material = None
    for gi in range(len(glb.json.get('materials', []))):
        state = dump.materials[pairing.material_map[gi]].get('renderState')
        if rules.mask_rule_applies(state):
            mask_material = (gi, state['alphaTest']['rawReference'])
            break
    if mask_material is None:
        control['detail'] = 'not applicable: no material takes the eight-bit Greater MASK rule'
        return control
    gi, raw = mask_material
    mutated = mutate_alpha_cutoff(glb_bytes, gi, raw / 255.0)
    mutated_glb = Glb(mutated)
    probe = HopResult('B-control', sample_id)
    check_materials(probe, mutated_glb, dump, pairing)
    failed = probe.checks[-1].passed is False
    control['detected'] = failed
    control['detail'] = 'material %d cutoff rewritten to %r (T=%d): %s' % (gi, raw / 255.0, raw, 'mismatch reported' if failed else 'NOT detected')
    control['firstMismatch'] = probe.checks[-1].mismatches[0].to_dict() if probe.checks[-1].mismatches else None
    control['expectedMismatchWhere'] = 'materials/%d (%s)/alphaCutoff' % (gi, glb.json['materials'][gi].get('name'))
    path = os.path.join(work_dir, 'control-mask-cutoff.glb')
    with open(path, 'wb') as f:
        f.write(mutated)
    control['files'] = {'glb': path, 'glbSha256': sha256_bytes(mutated)}
    return control


CONTROL_GROUP = 'one fidelity group range shifted by one target in a copy of the GLB'


def mutate_fidelity_group(glb_bytes):
    """A copy of the GLB whose first schema-2 fidelity group has its first inclusive range shifted up by one target
    ([first, last] -> [first + 1, last + 1]): the carrier stays self-consistent (count and sourceRowCount unchanged),
    so only the comparison with the report can see it (target ``first`` is no longer represented, ``last + 1`` is).
    Returns (bytes, description), or (None, reason) when the carrier is not summarized."""
    glb = Glb(glb_bytes)
    document = json.loads(glb.json_bytes.decode('utf-8'))
    carrier = ((document.get('extras') or {}).get('multitoolFidelity') or {})
    groups = carrier.get('groups') or []
    if carrier.get('schemaVersion') != 2 or not groups:
        return None, 'not applicable: the GLB carrier is not summarized (schemaVersion %r, %d groups)' % (carrier.get('schemaVersion'), len(groups))
    targets = groups[0]['targets']
    first, last = targets['morphTargetRanges'][0]
    targets['morphTargetRanges'][0] = [first + 1, last + 1]
    description = 'group 0 (%s %s on mesh %s primitive %s) range [%d, %d] shifted to [%d, %d]' % (
        groups[0].get('featureId'), groups[0].get('reasonCode'), targets.get('index'), targets.get('primitiveIndex'), first, last, first + 1, last + 1)
    return rebuild_glb(document, glb.bin), description


def run_group_control(sample_id, glb_bytes, fidelity_path, dump, pairing, pristine, work_dir):
    """The group control: the first range of the first fidelity group is shifted by one target in a copy of the GLB
    (``control-fidelity-group.glb`` under ``work_dir``) and ``check_fidelity`` runs on it against the untouched report;
    detected only when the failure is the row-set comparison (``fidelity/rows``) and the pristine fidelity check
    (``pristine``, the sample's own) passed, so a pristine failure cannot pass as a detection. Not applicable without a
    fidelity report or on a schema-1 carrier. The same function serves the corpus run and the synthetic exercise."""
    control = {'name': CONTROL_GROUP, 'detected': None, 'detail': None, 'expectedMismatchWhere': 'fidelity/rows'}
    if not fidelity_path:
        control['detail'] = 'not applicable: no fidelity JSON supplied'
        return control
    mutated, description = mutate_fidelity_group(glb_bytes)
    if mutated is None:
        control['detail'] = description
        return control
    if pristine is None or pristine.passed is not True:
        control['detail'] = 'not applicable: the pristine fidelity check %s, so a failure on the mutated copy would be masking, not detection' % (
            'did not run' if pristine is None else 'already fails at %s' % (pristine.mismatches[0] if pristine.mismatches else pristine.detail))
        return control
    probe = HopResult('B-control', sample_id)
    check_fidelity(probe, Glb(mutated), fidelity_path, dump, pairing)
    check = probe.checks[-1]
    failed = check.passed is False
    where = check.mismatches[0].where if check.mismatches else None
    control['detected'] = failed and where == 'fidelity/rows'
    control['detail'] = '%s: %s' % (description, 'mismatch reported at fidelity/rows' if control['detected'] else (
        'mismatch reported at %s, not at the row set: NOT detected' % where if failed else 'NOT detected'))
    control['firstMismatch'] = check.mismatches[0].to_dict() if check.mismatches else None
    os.makedirs(work_dir, exist_ok=True)
    path = os.path.join(work_dir, 'control-fidelity-group.glb')
    with open(path, 'wb') as f:
        f.write(mutated)
    control['files'] = {'glb': path, 'glbSha256': sha256_bytes(mutated)}
    return control


# The controls ``synthetic_control_exercise`` can run on the gate1a_synthetic set: the three accessor controls, the
# MASK control and the group control (on the summarized variant of the set, ``gate1a_synthetic.write_summarized_set``,
# since the pristine set's carrier is schema 1). The two image controls and the UV shift are reached by every textured
# corpus sample.
CONTROL_DRAW_PRIMITIVE = 'one selected Render primitive removed from a copy of the GLB'
CONTROL_DRAW_MATERIAL = 'one selected primitive material binding changed in a copy of the GLB'
DRAW_CONTROLS = (CONTROL_DRAW_PRIMITIVE, CONTROL_DRAW_MATERIAL)
SYNTHETIC_CONTROLS = GEOMETRY_CONTROL_ORDER + (CONTROL_MASK, CONTROL_GROUP) + DRAW_CONTROLS


def run_draw_control(name, sample_id, glb_bytes, dump, work_dir, selection_mode='Default'):
    """Mutate emitted membership/bindings while retaining the source and unchanged fidelity as the oracle."""
    glb = Glb(glb_bytes)
    pristine = HopResult('B-draw-pristine', sample_id)
    check_draw_membership(pristine, glb, dump, selection_mode)
    baseline = pristine.checks[-1]
    control = {'name': name, 'detected': None, 'detail': None, 'pristinePassed': baseline.passed is True}
    if baseline.passed is not True:
        control['detail'] = 'not applicable: the pristine source-derived draw membership already fails'
        return control
    document = copy.deepcopy(glb.json)
    target = None
    for mesh_index, mesh in enumerate(document.get('meshes') or []):
        for primitive_index, primitive in enumerate(mesh.get('primitives') or []):
            if name == CONTROL_DRAW_PRIMITIVE:
                mesh['primitives'].pop(primitive_index)
                target = ('draw/meshes/%d/primitives' % mesh_index, 'membership')
            elif name == CONTROL_DRAW_MATERIAL and primitive.get('material') is not None:
                materials = document.get('materials') or []
                if len(materials) > 1:
                    primitive['material'] = (primitive['material'] + 1) % len(materials)
                else:
                    primitive.pop('material')
                target = ('draw/meshes/%d/primitives/%d/material' % (mesh_index, primitive_index), 'binding')
            if target is not None:
                break
        if target is not None:
            break
    if target is None:
        control['detail'] = 'not applicable: no selected %s to mutate' % (
            'Render primitive' if name == CONTROL_DRAW_PRIMITIVE else 'primitive material binding')
        return control
    mutated = rebuild_glb(document, bytes(glb.bin))
    probe = HopResult('B-draw-control', sample_id)
    check_draw_membership(probe, Glb(mutated), dump, selection_mode)
    first = probe.checks[-1].mismatches[0] if probe.checks[-1].mismatches else None
    control['detected'] = first is not None and (first.where, first.kind) == target
    control['expectedMismatchWhere'] = target[0]
    control['firstMismatch'] = first.to_dict() if first is not None else None
    control['detail'] = '%s at %s, with the source and fidelity untouched' % (
        'mismatch detected' if control['detected'] else 'NOT detected', target[0])
    os.makedirs(work_dir, exist_ok=True)
    filename = 'control-draw-primitive.glb' if name == CONTROL_DRAW_PRIMITIVE else 'control-draw-material.glb'
    path = os.path.join(work_dir, filename)
    with open(path, 'wb') as output:
        output.write(mutated)
    control['files'] = {'glb': path, 'glbSha256': sha256_bytes(mutated)}
    return control


def synthetic_draw_control_exercise(name, work_dir=None, pristine_set=None):
    """Exercise the production mutation against hand-built geometry with one actually used source material."""
    import gate1a_synthetic
    work_dir = work_dir or tempfile.mkdtemp(prefix='gate1a-draw-synthetic-')
    artifacts = (pristine_set or gate1a_synthetic.write_pristine_set)(work_dir)
    # The older accessor fixture deliberately retains an unbound MASK material. Give this separate draw fixture
    # a real binding in both independent documents; persist those exact pristine bytes for its receipt.
    with open(artifacts['dump'], encoding='utf-8') as stream:
        envelope = json_loads(stream.read())
    envelope['document']['meshes'][0]['primitives'][0]['materialIndex'] = 0
    if not envelope['document'].get('nodes'):
        envelope['document']['nodes'] = [{'name': 'draw-root', 'meshIndex': 0, 'children': []}]
        envelope['document']['scenes'] = [{'rootNodeIndices': [0]}]
    with open(artifacts['dump'], 'w', encoding='utf-8', newline='\n') as stream:
        json.dump(envelope, stream)
    glb = Glb(artifacts['glbBytes'])
    document = copy.deepcopy(glb.json)
    document['meshes'][0]['primitives'][0]['material'] = 0
    if not document.get('nodes'):
        document['nodes'] = [{'name': 'draw-root', 'mesh': 0}]
        document['scenes'] = [{'nodes': [0]}]
    glb_bytes = rebuild_glb(document, bytes(glb.bin))
    path = os.path.join(work_dir, 'draw-model.glb')
    with open(path, 'wb') as stream:
        stream.write(glb_bytes)
    dump = Dump(artifacts['dump'])
    baseline = HopResult('B-draw-synthetic', 'source-selected synthetic')
    check_draw_membership(baseline, Glb(glb_bytes), dump)
    control = run_draw_control(name, baseline.sample_id, glb_bytes, dump, work_dir)
    pristine = baseline.checks[-1]
    return {'control': name, 'detected': control.get('detected') is True and pristine.passed is True,
            'verdict': control.get('detected'), 'pristinePassed': pristine.passed is True,
            'detail': control.get('detail'), 'expectedMismatchWhere': control.get('expectedMismatchWhere'),
            'firstMismatch': control.get('firstMismatch'),
            'artifactSha256': {'dump': sha256_bytes(json.dumps(envelope).encode('utf-8')),
                               'glb': sha256_bytes(glb_bytes),
                               'mutatedGlb': (control.get('files') or {}).get('glbSha256')},
            'pristineChecks': [{'name': pristine.name, 'status': pristine.to_dict()['status']}],
            'workDir': work_dir}


def synthetic_control_exercise(control_name, work_dir=None, pristine_set=None):
    """Exercise one accessor control, the MASK control or the group control on the hand-built artifact set of
    ``gate1a_synthetic``, for a control no corpus sample reaches.

    Writes the synthetic dump, GLB and fidelity report into ``work_dir`` (a fresh temporary directory when None), runs
    the SAME pristine checks (``check_geometry`` on the accessors, ``check_fidelity`` on the rows, ``check_materials``
    on the materials), the SAME mutation (``GEOMETRY_CONTROLS[name]['mutate']``, the cutoff rewrite of
    ``run_mask_control`` or the range shift of ``run_group_control``) and the SAME verdict (``geometry_control_verdict``
    through ``run_geometry_control``, ``run_mask_control``'s or ``run_group_control``'s) the corpus run uses; nothing
    is reimplemented. ``pristine_set`` is the set builder, ``gate1a_synthetic.write_pristine_set`` (for the group
    control ``write_summarized_set``, whose carrier is schema 2) unless a self-check passes a drifted one.

    Returns None for a control that has no synthetic exercise. Otherwise a dict: ``detected`` (True only when the
    verdict is a detection AND both pristine checks on the untouched set pass; a masked or failed verdict reads False,
    and so does a detection on a set whose own pristine check fails: a set out of step with ``writer_rules`` proves
    nothing about the control, exactly as a pristine failure on a corpus sample fails its hop), ``verdict`` (the
    control's own verdict before that gate: True, False or None), ``pristinePassed``, ``detail``,
    ``expectedMismatchWhere``, ``artifactSha256`` (the pristine glb / dump / fidelity and the mutated copy),
    ``firstMismatch``, ``mutation``, ``pristineChecks`` (the accessor and fidelity checks on the untouched set),
    ``files`` and ``workDir``."""
    if control_name not in SYNTHETIC_CONTROLS:
        return None
    if control_name in DRAW_CONTROLS:
        return synthetic_draw_control_exercise(control_name, work_dir, pristine_set)
    import gate1a_synthetic  # imported here: gate1a_synthetic takes rebuild_glb from this module
    build_set = pristine_set or (gate1a_synthetic.write_summarized_set if control_name == CONTROL_GROUP
                                 else gate1a_synthetic.write_pristine_set)
    work_dir = work_dir or tempfile.mkdtemp(prefix='gate1a-synthetic-')
    artifacts = build_set(work_dir)
    glb_bytes = artifacts['glbBytes']
    glb = Glb(glb_bytes)
    dump = Dump(artifacts['dump'])
    pairing = GlbDumpPairing(glb, dump)
    baseline = HopResult('B-synthetic', 'synthetic')
    check_geometry(baseline, glb, dump, pairing)
    pristine = baseline.checks[-1]
    check_fidelity(baseline, glb, artifacts['fidelity'], dump, pairing)
    check_materials(baseline, glb, dump, pairing)
    if control_name in GEOMETRY_CONTROLS:
        control = run_geometry_control(control_name, 'synthetic', glb_bytes, dump, pairing, pristine, work_dir)
    elif control_name == CONTROL_GROUP:
        fidelity_check = next(c for c in baseline.checks if c.name.startswith('fidelity rows:'))
        control = run_group_control('synthetic', glb_bytes, artifacts['fidelity'], dump, pairing, fidelity_check, work_dir)
    else:
        os.makedirs(work_dir, exist_ok=True)
        control = run_mask_control('synthetic', glb_bytes, glb, dump, pairing, work_dir)
    verdict = control.get('detected')
    # The gate: a pristine failure on a corpus sample fails its hop, so a detection on a synthetic set whose own
    # pristine check fails must not stand in for one. The placeholder stream is compared ahead of TANGENT, so the
    # verdict alone would still read detected on a set whose stored tangents drifted; this closes that.
    failed_pristine = [c for c in baseline.checks if c.passed is not True]
    pristine_passed = not failed_pristine
    detected = verdict is True and pristine_passed
    if pristine_passed:
        pristine_state = 'pristine accessor, fidelity and material checks passed'
    else:
        pristine_state = 'pristine %s; the synthetic set is out of step with writer_rules, so the exercise reads NOT detected' % '; '.join(
            '%s check %s at %s' % (c.name.split(':')[0], 'FAILED' if c.passed is False else 'not run',
                                   c.mismatches[0] if c.mismatches else c.detail) for c in failed_pristine)
    files = control.get('files') or {}
    return {
        'control': control_name,
        'detected': detected,
        'verdict': verdict,
        'pristinePassed': pristine_passed,
        'detail': '%s (synthetic set; %s)' % (control['detail'], pristine_state),
        'expectedMismatchWhere': control.get('expectedMismatchWhere'),
        'artifactSha256': dict(artifacts['sha256'], mutatedGlb=files.get('glbSha256')),
        'firstMismatch': control.get('firstMismatch'),
        'mutation': control.get('mutation'),
        'pristineChecks': [{'name': c.name, 'status': c.to_dict()['status'], 'detail': c.detail,
                            'firstMismatch': c.mismatches[0].to_dict() if c.mismatches else None} for c in baseline.checks],
        'files': {'glb': artifacts['glb'], 'dump': artifacts['dump'], 'fidelity': artifacts['fidelity'], 'mutatedGlb': files.get('glb')},
        'workDir': work_dir,
    }


def run(sample, validator, work_dir):
    """Hop B over one sample dict with keys glb, dump (optional), fidelity (optional)."""
    result = HopResult('B', sample['id'])
    try:
        with open(sample['glb'], 'rb') as f:
            glb_bytes = f.read()
        glb = Glb(glb_bytes)
        check_extensions(result, glb)
        report = run_validator(validator, sample['glb'])
        check = result.check('Khronos validator: 0 errors')
        check.data['validatorVersion'] = report.get('validatorVersion')
        check.data['issues'] = {k: v for k, v in report.get('issues', {}).items() if k != 'messages'}
        check.data['messages'] = report.get('issues', {}).get('messages', [])[:50]
        check.data['info'] = report.get('info')
        os.makedirs(work_dir, exist_ok=True)
        report_path = os.path.join(work_dir, 'validator-report.json')
        with open(report_path, 'w', encoding='utf-8') as f:
            json.dump(report, f, indent=1)
        check.data['reportPath'] = report_path
        if report.get('issues', {}).get('numErrors', 1) != 0:
            check.fail(Mismatch('validator', 'errors', '%d errors: %r' % (report['issues']['numErrors'], report['issues']['messages'][:3])))
        else:
            check.ok('0 errors, %d warnings' % report['issues'].get('numWarnings', 0))
        dump = pairing = None
        if sample.get('dump'):
            dump = Dump(sample['dump'])
            membership = check_draw_membership(result, glb, dump, sample.get('layerSelection', 'Default'))
            if membership is None:
                return result
            pairing = GlbDumpPairing(glb, dump, membership)
            check_nodes(result, glb, dump, pairing, sample.get('layerSelection', 'Default'))
            check_geometry(result, glb, dump, pairing)
            check_materials(result, glb, dump, pairing)
            check_images(result, glb, dump, pairing)
        else:
            result.check('accessors, nodes, materials, images').skip('no dump supplied')
        if sample.get('fidelity'):
            check_fidelity(result, glb, sample['fidelity'], dump, pairing)
        else:
            result.check('fidelity rows').skip('no fidelity JSON supplied')
        if dump is not None:
            run_controls(result, glb_bytes, glb, dump, pairing, validator, work_dir, sample.get('fidelity'))
            for name in DRAW_CONTROLS:
                result.controls.append(run_draw_control(name, result.sample_id, glb_bytes, dump, work_dir,
                                                        sample.get('layerSelection', 'Default')))
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result


def check_extensions(result, glb):
    check = result.check('extensions recorded')
    check.data['extensionsUsed'] = glb.extensions_used
    check.data['extensionsRequired'] = glb.extensions_required
    check.data['sites'] = glb.extension_sites[:50]
    # KHR_animation_pointer is required by every animated property channel (cut 1b design: KHR_animation_pointer plus
    # KHR_node_visibility, the latter used but never required).
    unknown = [e for e in glb.extensions_required if e not in ('KHR_texture_transform', 'KHR_animation_pointer')]
    if unknown:
        check.fail(Mismatch('extensionsRequired', 'unexpected', 'required extensions the design does not declare: %r' % unknown))
    else:
        check.ok('used %r, required %r' % (glb.extensions_used, glb.extensions_required))


def mutate_image_png(glb_bytes, image_index, original_rgba, mutated_rgba):
    """A copy of the GLB whose image ``image_index`` PNG carries ``mutated_rgba`` wherever it differs from
    ``original_rgba``: the PNG is decoded with Pillow, the differing pixels spliced in, re-encoded losslessly, appended
    4-byte aligned to the BIN chunk, and the image's bufferView repointed at the new bytes (byteStride dropped).

    Returns (mutated GLB bytes, number of pixels spliced)."""
    from PIL import Image
    glb = Glb(glb_bytes)
    png, mime = glb.image_bytes(image_index)
    if mime != 'image/png':
        raise OracleError('image %d is %r, not PNG; the control cannot re-encode it' % (image_index, mime))
    with Image.open(io.BytesIO(png)) as im:
        im.load()
        pixels = np.array(im.convert('RGBA'), dtype=np.uint8)
    if pixels.shape != mutated_rgba.shape:
        raise OracleError('GLB PNG %s and the mutated decode %s differ in shape' % (pixels.shape, mutated_rgba.shape))
    mask = (mutated_rgba != original_rgba).any(axis=2)
    pixels[mask] = mutated_rgba[mask]
    buffer = io.BytesIO()
    Image.fromarray(pixels, 'RGBA').save(buffer, format='PNG', optimize=False)
    new_png = buffer.getvalue()
    document = json.loads(glb.json_bytes.decode('utf-8'))
    bin_chunk = bytes(glb.bin)
    bin_chunk += b'\0' * ((4 - len(bin_chunk) % 4) % 4)
    view_index = document['images'][image_index]['bufferView']
    view = document['bufferViews'][view_index]
    view['byteOffset'] = len(bin_chunk)
    view['byteLength'] = len(new_png)
    view.pop('byteStride', None)
    bin_chunk += new_png
    document['buffers'][0]['byteLength'] = len(bin_chunk) + ((4 - len(bin_chunk) % 4) % 4)
    return rebuild_glb(document, bin_chunk), int(mask.sum())


def undecodable_dump(dump, image_index):
    """A shallow copy of the dump whose image ``image_index`` cannot yield an expectation: a DDS payload has its FourCC
    rewritten to XXXX (and the FourCC flag set), any other payload is dropped. Returns (copy, description)."""
    mutated = copy.copy(dump)
    mutated.images = list(dump.images)
    image = copy.copy(dump.images[image_index])
    mutated.images[image_index] = image
    payload, selection = image.writer_selected_payload()
    attribute = {'original': 'original', 'standard': 'standard', 'recovery': 'derivation_payload', 'derived': 'derivation_payload'}.get(selection)
    if payload is not None and attribute is not None and 'dds' in (payload['container'] or '').lower() and len(payload['bytes']) >= 128:
        data = bytearray(payload['bytes'])
        data[84:88] = b'XXXX'
        struct.pack_into('<I', data, 80, struct.unpack_from('<I', data, 80)[0] | dds_decode.DDPF_FOURCC)
        setattr(image, attribute, {'container': payload['container'], 'bytes': bytes(data), 'sha256': sha256_bytes(bytes(data))})
        return mutated, 'FourCC of the %s DDS payload rewritten to XXXX' % selection
    image.original = None
    image.standard = None
    image.derivation_payload = None
    image.legacy_content = b''
    if image.source is None:
        image.source = {}
    return mutated, 'every payload of the image dropped (%s payload was %s)' % (selection, (payload or {}).get('container'))


def base_color_target(glb, dump, pairing, compressions):
    """The first GLB material whose base-color binding the image check compares (not on the blend route, whose derived
    PNGs ``check_images`` lists as not compared, so a mutation there could never be detected) and maps to a dump image
    with a DDS payload of one of ``compressions``. Returns (glb material index, dump image index, payload bytes) or None."""
    for gi, gmat in enumerate(glb.json.get('materials', [])):
        binding = (gmat.get('pbrMetallicRoughness') or {}).get('baseColorTexture')
        dmat = dump.materials[pairing.material_map[gi]]
        dbinding = dmat.get('texture')
        if binding is None or dbinding is None or rules.blend_plan_applies(dmat):
            continue
        payload, _ = dump.images[dbinding['imageIndex']].writer_selected_payload()
        if not payload or 'dds' not in (payload['container'] or '').lower():
            continue
        try:
            header = dds_decode.DdsHeader(payload['bytes'])
        except OracleError:
            continue
        if compressions is None or header.compression in compressions:
            return gi, dbinding['imageIndex'], payload['bytes']
    return None


def run_controls(result, glb_bytes, glb, dump, pairing, validator, work_dir, fidelity_path=None):
    os.makedirs(work_dir, exist_ok=True)
    # Control 1: swapped BC1 endpoints, re-encoded into a copy of the GLB's base-color PNG; the pristine expectation
    # (built from the untouched dump) is compared against the mutated artifact. The mutated DDS is kept as provenance.
    control = {'name': 'swapped BC1 endpoints re-encoded into a copy of the GLB PNG', 'detected': None, 'detail': None}
    target = base_color_target(glb, dump, pairing, ('BC1', 'BC2', 'BC3'))
    if target is None:
        control['detail'] = 'not applicable: no compared base-color binding with a block-compressed payload'
    else:
        gi, image_index, payload_bytes = target
        original_rgba, _ = dds_decode.decode(payload_bytes)
        # The chooser measures the swap with this harness's block decoder; the splice below uses the pinned full decode,
        # which may round a palette entry differently, so the full-decode difference is confirmed before the block is
        # used and the next candidate is tried when it falls inside the 1/255 tolerance (bounded, then not applicable).
        mutated_dds, block, mutated_rgba, skipped = None, None, None, []
        start = 0
        for _ in range(8):
            candidate, block = dds_decode.swap_bc1_endpoints(payload_bytes, start)
            if candidate is None:
                block = None
                break
            rgba, _ = dds_decode.decode(candidate)
            if rgba.shape == original_rgba.shape and int(np.abs(rgba.astype(np.int16) - original_rgba.astype(np.int16)).max()) > 1:
                mutated_dds, mutated_rgba = candidate, rgba
                break
            skipped.append(block)
            start = block + 1
        if mutated_dds is None:
            control['detail'] = 'not applicable: no block whose endpoint exchange moves a decoded texel by more than 1/255%s' % (
                ' (candidates %r rejected by the full decode)' % skipped if skipped else '')
        else:
            dds_path = os.path.join(work_dir, 'control-bc1-endpoints.dds')
            with open(dds_path, 'wb') as f:
                f.write(mutated_dds)
            binding = glb.json['materials'][gi]['pbrMetallicRoughness']['baseColorTexture']
            source_index, _ = glb.texture_image(binding['index'])
            mutated_glb, spliced = mutate_image_png(glb_bytes, source_index, original_rgba, mutated_rgba)
            glb_path = os.path.join(work_dir, 'control-bc1-endpoints.glb')
            with open(glb_path, 'wb') as f:
                f.write(mutated_glb)
            probe = HopResult('B-control', result.sample_id)
            check_images(probe, Glb(mutated_glb), dump, pairing)
            failed = probe.checks[-1].passed is False
            control['detected'] = failed
            change = int(np.abs(mutated_rgba.astype(np.int16) - original_rgba.astype(np.int16)).max())
            control['detail'] = 'block %d endpoints swapped in %s (max texel change %d/255), %d pixels spliced into image %d of %s: %s' % (
                block, dds_path, change, spliced, source_index, glb_path, 'mismatch reported' if failed else 'NOT detected')
            control['firstMismatch'] = probe.checks[-1].mismatches[0].to_dict() if probe.checks[-1].mismatches else None
            control['files'] = {'dds': dds_path, 'ddsSha256': sha256_bytes(mutated_dds), 'glb': glb_path, 'glbSha256': sha256_bytes(mutated_glb)}
    result.controls.append(control)
    # Control 2: the MASK cutoff written as T/255 in a copy of the GLB (run_mask_control, shared with the synthetic
    # exercise).
    result.controls.append(run_mask_control(result.sample_id, glb_bytes, glb, dump, pairing, work_dir))
    # Control 3: a one-texel UV shift in a copy of the GLB.
    control = {'name': 'one-texel UV shift in a copy of the GLB', 'detected': None, 'detail': None}
    width = None
    for image in dump.images:
        if image.descriptor and image.descriptor.get('width'):
            width = image.descriptor['width']
            break
    texel = 1.0 / width if width else 1.0 / 256
    mutated, touched = mutate_uv_shift(glb_bytes, texel)
    if touched == 0:
        control['detail'] = 'not applicable: no TEXCOORD_0'
    else:
        mutated_glb = Glb(mutated)
        probe = HopResult('B-control', result.sample_id)
        check_geometry(probe, mutated_glb, dump, pairing)
        failed = probe.checks[-1].passed is False
        control['detected'] = failed
        control['detail'] = 'u shifted by %r (one texel of a %s-wide texture) on %d vertices: %s' % (texel, width, touched, 'mismatch reported' if failed else 'NOT detected')
        control['firstMismatch'] = probe.checks[-1].mismatches[0].to_dict() if probe.checks[-1].mismatches else None
        with open(os.path.join(work_dir, 'control-uv-shift.glb'), 'wb') as f:
            f.write(mutated)
    result.controls.append(control)
    # Control 4: the base-color payload made undecodable in a copy of the dump; an expectation the oracle cannot
    # build must FAIL the image check (never a silent skip). The GLB is untouched.
    control = {'name': 'base-color payload made undecodable in a copy of the dump', 'detected': None, 'detail': None}
    textured = None
    for gi, gmat in enumerate(glb.json.get('materials', [])):
        dbinding = dump.materials[pairing.material_map[gi]].get('texture')
        if (gmat.get('pbrMetallicRoughness') or {}).get('baseColorTexture') is not None and dbinding is not None \
                and not rules.blend_plan_applies(dump.materials[pairing.material_map[gi]]):
            textured = (gi, dbinding['imageIndex'])
            break
    if textured is None:
        control['detail'] = 'not applicable: no compared base-color binding'
    else:
        gi, image_index = textured
        mutated_dump, description = undecodable_dump(dump, image_index)
        probe = HopResult('B-control', result.sample_id)
        check_images(probe, glb, mutated_dump, pairing)
        failed = probe.checks[-1].passed is False
        control['detected'] = failed
        control['detail'] = 'image %d (%s) of a copy of the dump: %s: %s' % (image_index, dump.images[image_index].name, description,
                                                                          'failed check reported' if failed else 'NOT detected')
        control['firstMismatch'] = probe.checks[-1].mismatches[0].to_dict() if probe.checks[-1].mismatches else None
        control['probeDetail'] = probe.checks[-1].detail
    result.controls.append(control)
    pristine = next((c for c in result.checks if c.name.startswith('accessors:')), None)
    # Controls 5, 6 and 7: the handedness sign of one TANGENT lane flipped, one unreferenced zero-normal placeholder
    # lane rewritten as (1, 0, 0), and one unreferenced zero-tangent placeholder lane rewritten as (0, 1, 0, w), each in
    # a copy of the GLB (GEOMETRY_CONTROLS). The same helper serves the synthetic exercise, so a control the corpus
    # never reaches is judged by exactly this mutation, check and verdict.
    for name in GEOMETRY_CONTROL_ORDER:
        result.controls.append(run_geometry_control(name, result.sample_id, glb_bytes, dump, pairing, pristine, work_dir))
    # Control 8: the first range of the first fidelity group shifted by one target in a copy of the GLB (a schema-2
    # carrier only; the sample's own fidelity check must have passed). The same helper serves the synthetic exercise.
    fidelity_check = next((c for c in result.checks if c.name.startswith('fidelity rows:')), None)
    result.controls.append(run_group_control(result.sample_id, glb_bytes, fidelity_path, dump, pairing, fidelity_check, work_dir))

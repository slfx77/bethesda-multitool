# SPDX-License-Identifier: 0BSD
"""Independent layer/scene controls; no writer, validator, Blender or retail data is invoked."""

import copy
import unittest
from types import SimpleNamespace

import hop_b
import writer_rules
from gate1a_common import HopResult

IDENTITY = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]


def fixture(mode='All'):
    """Three independent roots: common content plus two mutually exclusive LODs."""
    nodes = [{'name': name, 'meshIndex': i, 'localTransform': IDENTITY, 'children': [], 'role': 'Transform'}
             for i, name in enumerate(('base', 'fine', 'coarse'))]
    layers = [{'id': 'fine', 'members': [1], 'defaultOn': True, 'exclusiveGroup': 'lod'},
              {'id': 'coarse', 'members': [2], 'defaultOn': False, 'exclusiveGroup': 'lod'}]
    dump = SimpleNamespace(nodes=nodes, scenes=[{'rootNodeIndices': [0, 1, 2]}], skins=[],
                           meshes=[{'primitives': [SimpleNamespace(purpose='Render', material_index=None)]} for _ in nodes],
                           materials=[],
                           document={'layerSets': layers}, default_scene_index=0,
                           units={'metersPerUnit': 1}, basis=None)
    glb_nodes = [{'name': n['name'], **({'mesh': i} if mode == 'All' or i != 2 else {})}
                 for i, n in enumerate(nodes)]
    kept = (0, 1, 2) if mode == 'All' else (0, 1)
    glb_nodes += [{'name': 'multitool coordinates/%d' % i, 'matrix': IDENTITY, 'children': [i]} for i in kept]
    scenes = [{'nodes': [3, 4]}]
    if mode == 'All':
        scenes += [{'nodes': [3, 4]}, {'nodes': [3, 5]}]
    glb = SimpleNamespace(json={'nodes': glb_nodes, 'scenes': scenes, 'scene': 0,
                               'extras': {'multitoolFidelity': {'schemaVersion': 1, 'rows': [
                                   {'reasonCode': 'layers.static-selection', 'description': 'Mode %s: test' % mode}]}}})
    return dump, glb


def check(dump, glb, mode='All'):
    result = HopResult('B', 'source-selected layers')
    hop_b.check_nodes(result, glb, dump, SimpleNamespace(mesh_map={0: 0, 1: 1, 2: 2}), mode)
    return result.checks[-1]


def retained_display_fixture(role='NoDraw', purpose='Render'):
    """Literal All output: switched joint display, common skinned draw, and independent exclusive alternative."""
    nodes = [{'name': 'same', 'meshIndex': 0, 'localTransform': list(IDENTITY), 'children': [], 'role': role},
             {'name': 'same', 'meshIndex': 1, 'skinIndex': 0, 'localTransform': list(IDENTITY), 'children': []},
             {'name': 'same', 'meshIndex': 1, 'skinIndex': 0, 'localTransform': list(IDENTITY), 'children': []}]
    dump = SimpleNamespace(nodes=nodes, scenes=[{'rootNodeIndices': [0, 1, 2]}, {'rootNodeIndices': []}],
        skins=[{'name': 'same', 'jointNodeIndices': [0], 'skeletonRootNodeIndex': 0,
                'inverseBindMatrices': [list(IDENTITY)]}],
        meshes=[{'name': 'same', 'primitives': [SimpleNamespace(name='same', purpose=purpose, material_index=1)]},
                {'name': 'same', 'primitives': [SimpleNamespace(name='same', purpose='Render', material_index=0)]}],
        materials=[{'name': 'same'}, {'name': 'same'}], default_scene_index=1,
        document={'layerSets': [{'id': 'display', 'members': [0], 'defaultOn': True, 'exclusiveGroup': 'choice'},
                                {'id': 'alternative', 'members': [2], 'defaultOn': False, 'exclusiveGroup': 'choice'}]},
        units={'metersPerUnit': 1}, basis=None)
    glb = SimpleNamespace(json={'nodes': [{'name': 'same'}, {'name': 'same', 'mesh': 0, 'skin': 0},
                                         {'name': 'same', 'mesh': 0, 'skin': 0}] + [
        {'name': 'multitool coordinates/%d' % index, 'matrix': list(IDENTITY), 'children': [index]}
        for index in range(3)],
        'scenes': [{'nodes': [3, 4]}, {'nodes': []}, {'nodes': [3, 4]}, {'nodes': []},
                   {'nodes': [3, 4, 5]}, {'nodes': []}], 'scene': 1,
        'meshes': [{'name': 'same', 'primitives': [{'attributes': {}, 'material': 0,
                                                  'extras': {'multitoolPrimitiveName': 'same'}}]}],
        'materials': [{'name': 'same'}], 'skins': [{'name': 'same', 'joints': [0], 'skeleton': 0}]})
    return dump, glb


def coupled_check(dump, glb):
    """Use both production oracle entry points, with source-ordered maps rather than name-based fixture pairing."""
    result = HopResult('B', 'All non-drawable own-binding eligibility')
    maps = hop_b.check_draw_membership(result, glb, dump, 'All')
    if maps is not None:
        hop_b.check_nodes(result, glb, dump, hop_b.GlbDumpPairing(glb, dump, maps), 'All')
    return result.checks[-1]


class LayerSelectionTests(unittest.TestCase):
    def test_all_retains_default_and_individual_alternatives(self):
        dump, glb = fixture()
        self.assertTrue(check(dump, glb).passed)

    def test_default_omits_alternative_draw_binding(self):
        dump, glb = fixture('Default')
        self.assertTrue(check(dump, glb, 'Default').passed)

    def test_all_cannot_hide_missing_alternative_with_a_default_carrier(self):
        dump, glb = fixture('Default')
        result = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('layers/selection', result.mismatches[0].where)

    def test_carrier_alone_cannot_authorize_all_in_default_invocation(self):
        dump, glb = fixture()
        self.assertFalse(check(dump, glb, 'Default').passed)

    def test_combining_exclusive_lods_fails(self):
        dump, glb = fixture()
        glb.json['scenes'][2]['nodes'].append(4)
        result = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('scenes/2/roots', result.mismatches[0].where)

    def test_omitted_alternative_scene_fails(self):
        dump, glb = fixture()
        glb.json['scenes'].pop()
        result = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('scenes', result.mismatches[0].where)

    def test_changed_default_scene_fails(self):
        dump, glb = fixture()
        glb.json['scene'] = 2
        result = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('scenes/default', result.mismatches[0].where)

    def test_swapped_alternative_membership_fails_with_unchanged_counts(self):
        dump, glb = fixture()
        glb.json['scenes'][1], glb.json['scenes'][2] = glb.json['scenes'][2], glb.json['scenes'][1]
        self.assertFalse(check(dump, glb).passed)

    def test_omitted_selected_mesh_fails(self):
        dump, glb = fixture()
        del glb.json['nodes'][1]['mesh']
        result = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('nodes/1', result.mismatches[0].where)

    def test_swapped_coordinate_parent_fails(self):
        dump, glb = fixture()
        glb.json['nodes'][5]['children'] = [1]
        self.assertFalse(check(dump, glb).passed)

    def test_shared_root_conflicting_variants_are_refused(self):
        dump, _ = fixture()
        dump.nodes[0]['children'] = [1, 2]
        dump.scenes[0]['rootNodeIndices'] = [0]
        with self.assertRaisesRegex(ValueError, 'conflicting bindings'):
            writer_rules.layer_plan(dump.nodes, dump.scenes, [], dump.document['layerSets'], [True] * 3, 'All')

    def test_invalid_source_indices_cannot_alias_last_node(self):
        dump, _ = fixture()
        dump.document['layerSets'][0]['members'] = [-1]
        with self.assertRaisesRegex(ValueError, 'outside the source domain'):
            writer_rules.layer_plan(dump.nodes, dump.scenes, [], dump.document['layerSets'], [True] * 3, 'All')

    def test_source_defaults_cannot_select_two_exclusive_layers(self):
        dump, _ = fixture()
        dump.document['layerSets'][1]['defaultOn'] = True
        with self.assertRaisesRegex(ValueError, 'exclusive group'):
            writer_rules.layer_plan(dump.nodes, dump.scenes, [], dump.document['layerSets'], [True] * 3)


class AllEligibilityTests(unittest.TestCase):
    def test_absent_own_bindings_preserve_scenes_skin_and_resource_closure(self):
        cases = [('NoDraw', 'Render'), ('Collision', 'Render'), ('Helper', 'Render'), ('Marker', 'Render'),
                 (None, 'Collision'), ('Transform', 'Shadow'), ('Joint', 'NoDraw')]
        for role, purpose in cases:
            with self.subTest(role=role, purpose=purpose):
                dump, glb = retained_display_fixture(role, purpose)
                original = copy.deepcopy(dump.__dict__)
                # Expected source ordinals are literal; the same-named omitted resources cannot be substituted.
                self.assertEqual({'meshes': [1], 'primitives': {1: [0]}, 'materials': [0], 'skins': [0]},
                                 hop_b.selected_draw_membership(dump, 'All'))
                self.assertTrue(coupled_check(dump, glb).passed)
                self.assertEqual(original, dump.__dict__)
                self.assertNotIn('extras', glb.json)  # No writer-owned omission claim authorizes the success.

    def test_compatible_absent_binding_keeps_the_first_variant_decision(self):
        dump, _ = retained_display_fixture()
        render = writer_rules.source_render_primitives(dump.nodes, dump.meshes, dump.materials)
        plan = hop_b.source_layer_plan(dump, render, 'All')
        self.assertTrue(plan['keepMesh'][0])
        self.assertEqual([False, True, True], plan['drawsMesh'])
        self.assertEqual([[0, 1], [], [0, 1], [], [0, 1, 2], []], plan['sceneRoots'])

    def test_same_count_role_changes_restore_the_drawable_conflict(self):
        for role in (None, 'Transform', 'Joint'):
            with self.subTest(role=role):
                dump, glb = retained_display_fixture()
                self.assertTrue(coupled_check(dump, glb).passed)
                dump.nodes[0]['role'] = role
                glb.json['extras'] = {'multitoolFidelity': {'schemaVersion': 1, 'rows': [
                    {'reasonCode': 'draw.node-role-suppressed', 'outcome': 'Dropped',
                     'description': 'Output claims this original Render mesh is safely omitted'}]}}
                with self.assertRaisesRegex(ValueError, 'conflicting bindings'):
                    hop_b.selected_draw_membership(dump, 'All')
                self.assertFalse(coupled_check(dump, glb).passed)

    def test_same_count_purpose_change_restores_the_drawable_conflict(self):
        dump, glb = retained_display_fixture('Joint', 'Collision')
        self.assertTrue(coupled_check(dump, glb).passed)
        dump.meshes[0]['primitives'][0].purpose = 'Render'
        with self.assertRaisesRegex(ValueError, 'conflicting bindings'):
            hop_b.selected_draw_membership(dump, 'All')
        self.assertFalse(coupled_check(dump, glb).passed)

    def test_nodraw_parent_cannot_hide_changed_child_edges(self):
        dump, glb = retained_display_fixture()
        dump.nodes[0]['children'] = [2]
        dump.scenes[0]['rootNodeIndices'] = [0, 1]
        with self.assertRaisesRegex(ValueError, 'conflicting bindings'):
            hop_b.selected_draw_membership(dump, 'All')
        self.assertFalse(coupled_check(dump, glb).passed)

    def test_full_metadata_validation_precedes_render_reduction_in_both_entry_points(self):
        cases = ('purpose-after-render', 'unreferenced-purpose', 'material-after-render', 'negative-mesh',
                 'bool-mesh', 'unknown-role-without-mesh', 'bool-material', 'invalid-skin', 'invalid-default',
                 'negative-morph', 'bool-morph', 'negative-scene-root', 'negative-joint')
        for fault in cases:
            with self.subTest(fault=fault):
                dump, glb = retained_display_fixture()
                if fault == 'purpose-after-render':
                    dump.meshes[0]['primitives'].append(SimpleNamespace(purpose='Unexpected', material_index=1))
                elif fault == 'unreferenced-purpose':
                    dump.meshes.append({'primitives': [SimpleNamespace(purpose=999, material_index=1)]})
                elif fault == 'material-after-render':
                    dump.meshes[0]['primitives'].append(SimpleNamespace(purpose='Collision', material_index=99))
                elif fault == 'negative-mesh':
                    dump.nodes[0]['meshIndex'] = -1
                elif fault == 'bool-mesh':
                    dump.nodes[0]['meshIndex'] = False
                elif fault == 'unknown-role-without-mesh':
                    dump.nodes[2].pop('meshIndex')
                    dump.nodes[2]['role'] = 'Unexpected'
                elif fault == 'bool-material':
                    dump.meshes[0]['primitives'][0].material_index = True
                elif fault == 'invalid-skin':
                    dump.nodes[0]['skinIndex'] = 99
                elif fault == 'invalid-default':
                    dump.default_scene_index = 99
                elif fault == 'negative-morph':
                    dump.animations = [{'morphTracks': [{'nodeIndex': -1}]}]
                elif fault == 'bool-morph':
                    dump.animations = [{'morphTargetTracks': [{'nodeIndex': False}]}]
                elif fault == 'negative-scene-root':
                    dump.scenes[0]['rootNodeIndices'][0] = -1
                else:
                    dump.skins[0]['jointNodeIndices'][0] = -1
                with self.assertRaises(ValueError):
                    hop_b.selected_draw_membership(dump, 'All')
                # Direct node verification also validates the whole source, even without prior membership checks.
                result = HopResult('B', fault)
                hop_b.check_nodes(result, glb, dump, None, 'All')
                self.assertFalse(result.checks[-1].passed)
                self.assertEqual('hierarchy', result.checks[-1].mismatches[0].kind)

    def test_legacy_absent_purpose_is_distinct_from_declared_null(self):
        dump, glb = retained_display_fixture()
        primitive = dump.meshes[1]['primitives'][0]
        primitive.purpose, primitive.raw = None, {}
        self.assertTrue(coupled_check(dump, glb).passed)
        primitive.raw['purpose'] = None
        with self.assertRaisesRegex(ValueError, 'unknown source purpose'):
            hop_b.selected_draw_membership(dump, 'All')
        self.assertFalse(coupled_check(dump, glb).passed)

    def test_falsy_enum_values_are_invalid_instead_of_defaults(self):
        for field in ('role', 'purpose'):
            for value in ('', False, 0):
                with self.subTest(field=field, value=value):
                    dump, glb = retained_display_fixture()
                    if field == 'role':
                        dump.nodes[0]['role'] = value
                    else:
                        primitive = dump.meshes[0]['primitives'][0]
                        primitive.purpose, primitive.raw = value, {'purpose': value}
                    with self.assertRaisesRegex(ValueError, 'unknown source ' + field):
                        hop_b.selected_draw_membership(dump, 'All')
                    result = HopResult('B', 'invalid falsy source enum')
                    hop_b.check_nodes(result, glb, dump, None, 'All')
                    self.assertFalse(result.checks[-1].passed)
                    self.assertEqual('hierarchy', result.checks[-1].mismatches[0].kind)

    def test_unvalidated_truthy_render_flags_cannot_authorize_an_omission(self):
        for value in (0, 1, None, 'Render'):
            with self.subTest(value=value):
                dump, _ = retained_display_fixture()
                with self.assertRaisesRegex(ValueError, 'validated bool'):
                    writer_rules.layer_plan(dump.nodes, dump.scenes, dump.skins, dump.document['layerSets'],
                                            [False, value], 'All')

    def test_all_keeps_disabled_retained_and_nonrender_morph_refusals(self):
        for collection in ('morphTracks', 'morphTargetTracks'):
            for fault in ('disabled-retained', 'non-render'):
                with self.subTest(collection=collection, fault=fault):
                    dump, glb = retained_display_fixture('Joint', 'Collision')
                    dump.animations = [{collection: [{'nodeIndex': 0}]}]
                    if fault == 'non-render':
                        dump.document['layerSets'] = []
                    expected = 'retained mesh with morph animation' if fault == 'disabled-retained' else 'drawable target'
                    with self.assertRaisesRegex(ValueError, expected):
                        hop_b.selected_draw_membership(dump, 'All')
                    self.assertFalse(coupled_check(dump, glb).passed)

    def test_all_retains_an_ordinary_selected_morph_target_identity(self):
        dump, _ = retained_display_fixture()
        dump.animations = [{'morphTracks': [{'nodeIndex': 1}], 'morphTargetTracks': [{'nodeIndex': 1}]}]
        selected = hop_b.selected_draw_membership(dump, 'All')
        self.assertEqual([1], selected['meshes'])
        self.assertEqual([{'morphTracks': [{'nodeIndex': 1}], 'morphTargetTracks': [{'nodeIndex': 1}]}], dump.animations)

    def test_retained_rigid_dependency_stays_explicitly_unproved(self):
        dump, glb = retained_display_fixture()
        dump.nodes.append({'name': 'parent', 'children': [0], 'localTransform': list(IDENTITY), 'role': 'Joint'})
        dump.nodes[0]['rigidSkinBinding'] = {'skinIndex': 1, 'jointIndex': 0}
        dump.skins.append({'name': 'rigid palette', 'jointNodeIndices': [3], 'inverseBindMatrices': [list(IDENTITY)]})
        dump.scenes[0]['rootNodeIndices'] = [3, 1, 2]
        glb.json['nodes'] = glb.json['nodes'][:3] + [{'name': 'parent', 'children': [0]}] + [
            {'name': 'multitool coordinates/%d' % index, 'children': [index], 'matrix': list(IDENTITY)}
            for index in (3, 1, 2)]
        glb.json['scenes'] = [{'nodes': [4, 5]}, {'nodes': []}, {'nodes': [4, 5]}, {'nodes': []},
                               {'nodes': [4, 5, 6]}, {'nodes': []}]
        glb.json['extras'] = {'multitoolFidelity': {'schemaVersion': 1, 'rows': [
            {'reasonCode': 'granny2.static-position', 'outcome': 'Preserved', 'maximumError': 0}]}}
        result = coupled_check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual(('nodes/0', 'unsupported-verification'),
                         (result.mismatches[0].where, result.mismatches[0].kind))

    def test_success_does_not_authorize_lost_scenes_default_or_bindings(self):
        for fault in ('missing-empty-scene', 'changed-default', 'combined-alternative', 'invented-own-mesh', 'wrong-skin'):
            with self.subTest(fault=fault):
                dump, glb = retained_display_fixture()
                self.assertTrue(coupled_check(dump, glb).passed)
                if fault == 'missing-empty-scene':
                    glb.json['scenes'].pop(1)
                elif fault == 'changed-default':
                    glb.json['scene'] = 0
                elif fault == 'combined-alternative':
                    glb.json['scenes'][0]['nodes'].append(5)
                elif fault == 'invented-own-mesh':
                    glb.json['nodes'][0]['mesh'] = 0
                else:
                    glb.json['nodes'][1]['skin'] = 1
                self.assertFalse(coupled_check(dump, glb).passed)


if __name__ == '__main__':
    unittest.main()

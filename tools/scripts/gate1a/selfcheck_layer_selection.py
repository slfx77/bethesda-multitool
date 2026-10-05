# SPDX-License-Identifier: 0BSD
"""Independent layer/scene controls; no writer, validator, Blender or retail data is invoked."""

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
                           meshes=[{'primitives': [SimpleNamespace(purpose='Render')]} for _ in nodes],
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


if __name__ == '__main__':
    unittest.main()

# SPDX-License-Identifier: 0BSD
"""Rigid dependency refusal controls; these do not qualify native arithmetic or invoke an exporter."""

import unittest
from types import SimpleNamespace

import hop_b
from gate1a_common import HopResult


IDENTITY = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]


def node(name, children=(), **bindings):
    return dict(name=name, children=list(children), localTransform=list(IDENTITY), **bindings)


def mesh(name):
    return {'name': name, 'primitives': [SimpleNamespace(name='triangle', material_index=None, purpose='Render')]}


def output_mesh(name):
    return {'name': name, 'primitives': [{'attributes': {}, 'extras': {'multitoolPrimitiveName': 'triangle'}}]}


def transform_ancestor_fixture():
    """The disabled rigid mesh remains above a separately enabled ordinary drawing child."""
    dump = SimpleNamespace(
        nodes=[node('palette joint', [1]),
               node('rigid ancestor', [2], meshIndex=0, rigidSkinBinding={'skinIndex': 0, 'jointIndex': 0}),
               node('selected child', meshIndex=1)],
        skins=[{'name': 'source palette', 'jointNodeIndices': [0], 'inverseBindMatrices': [list(IDENTITY)]}],
        scenes=[{'rootNodeIndices': [0]}], default_scene_index=0,
        meshes=[mesh('omitted mesh'), mesh('selected mesh')], materials=[],
        units={'metersPerUnit': 1}, basis=None,
        document={'layerSets': [{'id': 'omit-own-draw', 'members': [1], 'defaultOn': False},
                                {'id': 'keep-descendant', 'members': [2], 'defaultOn': True}]})
    glb = SimpleNamespace(json={
        'nodes': [{'name': 'palette joint', 'children': [1]},
                  {'name': 'rigid ancestor', 'children': [2]},
                  {'name': 'selected child', 'mesh': 0},
                  {'name': 'multitool coordinates/0', 'children': [0], 'matrix': list(IDENTITY)}],
        'scene': 0, 'scenes': [{'nodes': [3]}], 'skins': [],
        'meshes': [output_mesh('selected mesh')], 'materials': []})
    return dump, glb


def palette_ancestor_fixture(selected=True):
    """Only node 3 is scene-reachable; its selected palette depends on the detached rigid branch."""
    dump = SimpleNamespace(
        nodes=[node('rigid source joint', [1]),
               node('detached rigid ancestor', [2], meshIndex=0,
                    rigidSkinBinding={'skinIndex': 0, 'jointIndex': 0}),
               node('dependent joint'), node('selected mesh node', meshIndex=1)],
        skins=[{'name': 'unused rigid palette', 'jointNodeIndices': [0], 'inverseBindMatrices': [list(IDENTITY)]},
               {'name': 'selected palette', 'jointNodeIndices': [2],
                'inverseBindMatrices': [list(IDENTITY)], 'skeletonRootNodeIndex': 1}],
        scenes=[{'rootNodeIndices': [3]}], default_scene_index=0,
        meshes=[mesh('omitted mesh'), mesh('selected mesh')], materials=[],
        units={'metersPerUnit': 1}, basis=None, document={'layerSets': []})
    glb = SimpleNamespace(json={
        'nodes': [{'name': 'rigid source joint', 'children': [1]},
                  {'name': 'detached rigid ancestor', 'children': [2]}, {'name': 'dependent joint'},
                  {'name': 'selected mesh node', 'mesh': 0},
                  {'name': 'multitool coordinates/3', 'children': [3], 'matrix': list(IDENTITY)}],
        'scene': 0, 'scenes': [{'nodes': [4]}], 'skins': [],
        'meshes': [output_mesh('selected mesh')], 'materials': []})
    if selected:
        dump.nodes[3]['skinIndex'] = 1
        glb.json['nodes'][3]['skin'] = 0
        glb.json['skins'] = [{'name': 'selected palette',
                              'joints': list(dump.skins[1]['jointNodeIndices']), 'skeleton': 1}]
    return dump, glb


def check(dump, glb):
    result = HopResult('B', 'retained rigid dependencies')
    maps = hop_b.check_draw_membership(result, glb, dump)
    if maps is not None:
        hop_b.check_nodes(result, glb, dump, hop_b.GlbDumpPairing(glb, dump, maps))
    return result.checks[-1]


class RigidDependencyTests(unittest.TestCase):
    def assert_unproved(self, result):
        self.assertFalse(result.passed)
        self.assertEqual(('nodes/1', 'unsupported-verification'),
                         (result.mismatches[0].where, result.mismatches[0].kind))

    def test_ordinary_transform_only_ancestor_still_passes(self):
        dump, glb = transform_ancestor_fixture()
        del dump.nodes[1]['rigidSkinBinding']
        self.assertTrue(check(dump, glb).passed)

    def test_ordinary_transform_mismatch_still_fails(self):
        dump, glb = transform_ancestor_fixture()
        del dump.nodes[1]['rigidSkinBinding']
        glb.json['nodes'][1]['matrix'] = list(IDENTITY)
        glb.json['nodes'][1]['matrix'][12] = 7
        result = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual(('nodes/1', 'matrix'), (result.mismatches[0].where, result.mismatches[0].kind))

    def test_transform_only_rigid_ancestor_is_unproved_despite_matching_locals(self):
        dump, glb = transform_ancestor_fixture()
        self.assertNotIn('mesh', glb.json['nodes'][1])
        self.assert_unproved(check(dump, glb))

    def test_rigid_destination_inverse_does_not_hide_the_proof_gap_as_matrix_error(self):
        dump, glb = transform_ancestor_fixture()
        dump.skins[0]['inverseBindMatrices'][0][12] = 7
        glb.json['nodes'][1]['matrix'] = list(dump.skins[0]['inverseBindMatrices'][0])
        self.assert_unproved(check(dump, glb))

    def test_proof_gap_precedes_an_earlier_changed_joint_local(self):
        dump, glb = transform_ancestor_fixture()
        glb.json['nodes'][0]['matrix'] = list(IDENTITY)
        glb.json['nodes'][0]['matrix'][0] = 2
        self.assert_unproved(check(dump, glb))

    def test_selected_rigid_own_draw_remains_unproved(self):
        dump, glb = transform_ancestor_fixture()
        dump.document['layerSets'][0]['defaultOn'] = True
        glb.json['nodes'][1]['mesh'] = 0
        glb.json['nodes'][2]['mesh'] = 1
        glb.json['meshes'].insert(0, output_mesh('omitted mesh'))
        glb.json['skins'] = [{'name': 'source palette', 'joints': [0]}]
        self.assert_unproved(check(dump, glb))

    def test_selected_skin_joint_reaches_rigid_ancestor_outside_scenes(self):
        dump, glb = palette_ancestor_fixture()
        del dump.skins[1]['skeletonRootNodeIndex']
        del glb.json['skins'][0]['skeleton']
        self.assert_unproved(check(dump, glb))

    def test_unused_same_named_palette_rigid_dependency_does_not_block(self):
        dump, glb = palette_ancestor_fixture()
        dump.skins.append(dump.skins[1])
        dump.skins[1] = {'name': 'selected palette', 'jointNodeIndices': [3],
                         'inverseBindMatrices': [list(IDENTITY)]}
        glb.json['skins'][0] = {'name': 'selected palette', 'joints': [3]}
        self.assertTrue(check(dump, glb).passed)

    def test_omitted_unreachable_rigid_and_unused_palette_do_not_block(self):
        dump, glb = palette_ancestor_fixture(selected=False)
        self.assertTrue(check(dump, glb).passed)

    def test_output_fidelity_cannot_authorize_rigid_verification(self):
        dump, glb = transform_ancestor_fixture()
        glb.json['extras'] = {'multitoolFidelity': {'schemaVersion': 1, 'rows': [
            {'target': {'kind': 'Node', 'index': 1}, 'featureId': 'transform/granny2-static-position',
             'outcome': 'Preserved', 'reasonCode': 'granny2.static-position',
             'description': 'Output claims exact rigid equivalence', 'maximumError': 0}]}}
        self.assert_unproved(check(dump, glb))


if __name__ == '__main__':
    unittest.main()

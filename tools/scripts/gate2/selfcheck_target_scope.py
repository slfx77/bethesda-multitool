# SPDX-License-Identifier: 0BSD
"""Discriminating source-and-invocation controls for compact GLB omissions."""

import copy
import unittest

import gate2_paths  # noqa: F401 - imports the repository's gate modules
from target_scope import GlbScope, package_drop
import gate2_common


def source():
    return {
        'nodes': [{'meshIndex': i, 'children': []} for i in range(3)],
        'scenes': [{'rootNodeIndices': [0, 1, 2]}],
        'layerSets': [{'id': 'fine', 'members': [1], 'defaultOn': True, 'exclusiveGroup': 'lod'},
                      {'id': 'coarse', 'members': [2], 'defaultOn': False, 'exclusiveGroup': 'lod'}],
        'meshes': [{'primitives': [{'purpose': 'Render', 'materialIndex': i}]} for i in range(3)],
        'materials': [{'texture': {'imageIndex': i}} for i in range(3)] + [{'name': 'unused surface'}],
        'images': [{'name': str(i)} for i in range(4)],
        'animations': [{'morphTracks': [{'nodeIndex': 2}]}],
    }


def row(code, kind, index, feature=None, primitive=None):
    return {'reasonCode': 'draw.' + code, 'featureId': 'draw/' + (feature or kind.lower()),
            'target': {'kind': kind, 'index': index, 'primitiveIndex': primitive, 'morphTargetIndex': None},
            'outcome': 'Dropped'}


class TargetScopeTests(unittest.TestCase):
    def allow(self, item, mode='Default', document=None):
        return GlbScope(document or source(), mode).allow(item, lambda _: 'outside historical scope')

    def test_default_closure_is_derived_from_membership_and_bindings(self):
        scope = GlbScope(source())
        self.assertEqual({0, 1}, scope.used_meshes)
        self.assertEqual({0, 1}, scope.used_materials)
        self.assertEqual({0, 1}, scope.used_images)

    def test_all_closure_includes_alternative_resources(self):
        scope = GlbScope(source(), 'All')
        self.assertEqual({0, 1, 2}, scope.used_meshes)
        self.assertEqual({0, 1, 2}, scope.used_materials)
        self.assertEqual({0, 1, 2}, scope.used_images)

    def test_unused_surface_and_image_may_be_omitted_in_either_glb(self):
        for mode in ('Default', 'All'):
            self.assertIsNone(self.allow(row('material-unused', 'Material', 3), mode))
            self.assertIsNone(self.allow(row('image-unsampled', 'Image', 3), mode))

    def test_selected_mesh_cannot_authorize_its_own_omission(self):
        self.assertIsNotNone(self.allow(row('mesh-unused', 'Mesh', 1)))

    def test_unused_alternative_is_default_only(self):
        item = row('mesh-unused', 'Mesh', 2)
        self.assertIsNone(self.allow(item))
        self.assertIsNotNone(self.allow(item, 'All'))

    def test_source_image_mapping_changes_membership_with_unchanged_counts(self):
        document = source()
        document['materials'][1]['texture']['imageIndex'] = 3
        self.assertIsNone(self.allow(row('image-unsampled', 'Image', 1), document=document))
        self.assertIsNotNone(self.allow(row('image-unsampled', 'Image', 3), document=document))

    def test_normal_and_source_program_dependencies_cannot_be_waived(self):
        for field in ('normalTexture', 'source'):
            document = source()
            document['materials'][1][field] = {'binding': {'imageIndex': 3}}
            self.assertIsNotNone(self.allow(row('image-unsampled', 'Image', 3), document=document))

    def test_wrong_feature_and_morph_ordinal_do_not_match(self):
        item = row('image-unsampled', 'Image', 3, 'material')
        self.assertIsNotNone(self.allow(item))
        item = row('image-unsampled', 'Image', 3)
        item['target']['morphTargetIndex'] = 0
        self.assertIsNotNone(self.allow(item))

    def test_negative_indices_cannot_alias_last_source_resource(self):
        document = source()
        document['nodes'][0]['meshIndex'] = -1
        with self.assertRaisesRegex(ValueError, 'source domain'):
            GlbScope(document)
        self.assertIsNotNone(self.allow(row('image-unsampled', 'Image', -1)))

    def test_nonrender_geometry_is_never_invented_as_visible(self):
        document = source()
        document['meshes'][0]['primitives'][0]['purpose'] = 'Collision'
        self.assertIsNone(self.allow(row('primitive-purpose-suppressed', 'Primitive', 0,
                                         'primitive-purpose', 0), document=document))
        self.assertIsNotNone(self.allow(row('primitive-unused', 'Primitive', 0, 'primitive', 0), document=document))

    def test_faces_omission_requires_actual_source_faces(self):
        item = row('unused', 'Primitive', 0, primitive=0)
        item.update(reasonCode='geometry.source-polygon-topology-omitted', featureId='geometry/source-faces')
        self.assertIsNotNone(self.allow(item))
        document = source()
        document['meshes'][0]['primitives'][0]['faces'] = {'faceSizes': [4], 'cornerIndices': [0, 1, 2, 3]}
        self.assertIsNone(self.allow(item, document=document))
        mutated = copy.deepcopy(item)
        mutated['target']['primitiveIndex'] = -1
        self.assertIsNotNone(self.allow(mutated, document=document))

    def test_exclusive_morph_identity_comes_from_the_source_track(self):
        item = row('exclusive-layer-morph-omitted', 'Animation', 0, 'morph-targets/0')
        item['description'] = 'misleading free text naming node 1'
        self.assertIsNone(self.allow(item))
        self.assertIsNotNone(self.allow(item, 'All'))
        document = source()
        document['animations'][0]['morphTracks'][0]['nodeIndex'] = 1
        self.assertIsNotNone(self.allow(item, document=document))

    def test_unrecognized_track_ordinal_is_not_authorized(self):
        self.assertIsNotNone(self.allow(row('exclusive-layer-morph-omitted', 'Animation', 0, 'morph-targets/1')))

    def test_blender_drops_are_not_waived_by_compact_glb_policy(self):
        for item in (row('image-unsampled', 'Image', 3), row('material-unused', 'Material', 3)):
            self.assertIsNone(self.allow(item))
            self.assertIsNotNone(package_drop(item))

    def test_unknown_source_purpose_and_role_cannot_authorize_suppression(self):
        document = source()
        document['meshes'][0]['primitives'][0]['purpose'] = 'Invented'
        with self.assertRaisesRegex(ValueError, 'unknown source primitive purpose'):
            GlbScope(document)
        document = source()
        document['nodes'][0]['role'] = 'Invented'
        with self.assertRaisesRegex(ValueError, 'unknown source node role'):
            GlbScope(document)

    def test_partial_flag_cannot_waive_missing_all_layer_output(self):
        result = gate2_common.hop_l_entry({'id': 'control', 'glb': 'default.glb', 'partial': True}, None, '.')
        self.assertIsNotNone(result['error'])
        self.assertIn('all-layer', result['error'])

    def test_declined_source_without_any_glb_remains_explicitly_not_applicable(self):
        result = gate2_common.hop_l_entry({'id': 'control', 'partial': True,
                                          'partialReasons': ['convertAll: Unsupported: source']}, None, '.')
        self.assertIsNone(result['error'])
        self.assertEqual('not-applicable', result['checks'][0]['status'])

    def test_memory_refusal_is_not_a_writer_decline(self):
        result = gate2_common.hop_l_entry({'id': 'control', 'partial': True, 'memoryRefused': ['convertAll']}, None, '.')
        self.assertIsNotNone(result['error'])

    def test_one_command_refusal_does_not_waive_another_failure(self):
        sample = {'id': 'control', 'partial': True, 'partialReasons': ['convert: Unsupported: source']}
        self.assertTrue(gate2_common.artifact_declined(sample, 'glb'))
        for artifact in ('glbAll', 'dump', 'package', 'fidelity', 'fidelityAll'):
            self.assertFalse(gate2_common.artifact_declined(sample, artifact))
        self.assertIsNotNone(gate2_common.hop_l_entry(sample, None, '.')['error'])

    def test_exclusive_label_cannot_waive_other_morph_suppression(self):
        item = row('exclusive-layer-morph-omitted', 'Animation', 0, 'morph-targets/0')
        for mutation in ('role', 'purpose', 'orphan', 'no-alternative'):
            document = source()
            if mutation == 'role':
                document['nodes'][2]['role'] = 'NoDraw'
            elif mutation == 'purpose':
                document['meshes'][2]['primitives'][0]['purpose'] = 'Collision'
            elif mutation == 'orphan':
                document['scenes'][0]['rootNodeIndices'].remove(2)
            else:
                document['layerSets'][0]['defaultOn'] = False
            self.assertIsNotNone(self.allow(item, document=document), mutation)

    def test_metadata_reason_does_not_authorize_an_invalid_document_target(self):
        item = row('unused', 'Document', None)
        item.update(reasonCode='source.opaque-payloads-omitted', featureId='source/opaque-metadata')
        scope = GlbScope(source())
        self.assertIsNone(scope.allow(item, lambda _: None))
        item['target']['index'] = 0
        self.assertIsNotNone(scope.allow(item, lambda _: None))

    def test_palette_and_attribute_omissions_require_exact_existing_identities(self):
        document = source()
        document['palettes'] = [{'name': 'source palette'}]
        document['meshes'][0]['primitives'][0]['attributes'] = [{'name': 'stored bytes'}]
        scope = GlbScope(document)
        palette = row('unused', 'Palette', 0)
        palette.update(reasonCode='source.palette-provenance-omitted', featureId='source/palette')
        attribute = row('unused', 'Primitive', 0, primitive=0)
        attribute.update(reasonCode='geometry.source-attribute-storage-omitted', featureId='geometry/source-attributes/0')
        for item in (palette, attribute):
            self.assertIsNone(scope.allow(item, lambda _: None))
        palette['target']['index'] = -1
        attribute['featureId'] = 'arbitrary/0'
        for item in (palette, attribute):
            self.assertIsNotNone(scope.allow(item, lambda _: None))


if __name__ == '__main__':
    unittest.main()

# SPDX-License-Identifier: 0BSD
"""Independent selected-domain and binding controls; no writer, validator or Blender is invoked."""

import copy
import io
import json
import os
import tempfile
import unittest
from types import SimpleNamespace

import gate1a_synthetic
import hop_b
from dump_reader import Dump
from gate1a_common import HopResult
from glb_reader import Glb


def primitive(name, material, purpose='Render'):
    return SimpleNamespace(name=name, material_index=material, purpose=purpose)


def fixture(mode='Default'):
    """The first same-named mesh/material is omitted; two selected primitives share a label."""
    meshes = [
        {'name': 'shared mesh', 'primitives': [primitive('hidden', 0)]},
        {'name': 'shared mesh', 'primitives': [primitive('same', 1), primitive('collision', 0, 'Collision'),
                                              primitive('same', 2), primitive('unbound', None)]},
        {'name': 'other mesh', 'primitives': [primitive('alternative', 3)]},
    ]
    dump = SimpleNamespace(
        nodes=[{'meshIndex': i, 'children': []} for i in range(3)],
        scenes=[{'rootNodeIndices': [0, 1, 2]}], skins=[], meshes=meshes,
        materials=[{'name': 'shared material'}, {'name': 'shared material'}, {'name': 'other material'},
                   {'name': 'alternative material'}, {'name': 'unused material'}],
        document={'layerSets': [{'id': 'hidden', 'members': [0], 'defaultOn': False},
                                 {'id': 'alternative', 'members': [2], 'defaultOn': False}]})
    if mode == 'Default':
        source_meshes, source_materials = [1], [1, 2]
    else:
        source_meshes, source_materials = [0, 1, 2], [0, 1, 2, 3]
    material_map = {source: output for output, source in enumerate(source_materials)}
    output = []
    for index in source_meshes:
        mesh = meshes[index]
        primitives = []
        for source in mesh['primitives']:
            if source.purpose != 'Render':
                continue
            item = {'extras': {'multitoolPrimitiveName': source.name}, 'attributes': {}}
            if source.material_index is not None:
                item['material'] = material_map[source.material_index]
            primitives.append(item)
        output.append({'name': mesh['name'], 'primitives': primitives})
    glb = SimpleNamespace(json={'meshes': output, 'materials': [copy.deepcopy(dump.materials[i]) for i in source_materials]})
    return dump, glb


def check(dump, glb, mode='Default'):
    result = HopResult('B', 'selected draw membership')
    maps = hop_b.check_draw_membership(result, glb, dump, mode)
    return result.checks[-1], maps


class DrawMembershipTests(unittest.TestCase):
    def test_default_maps_skip_earlier_same_named_omissions(self):
        dump, glb = fixture()
        result, maps = check(dump, glb)
        self.assertTrue(result.passed)
        pairing = hop_b.GlbDumpPairing(glb, dump, maps)
        self.assertEqual({0: 1}, pairing.mesh_map)
        self.assertEqual({(0, 0): (1, 0), (0, 1): (1, 2), (0, 2): (1, 3)}, pairing.primitive_map)
        self.assertEqual({0: 1, 1: 2}, pairing.material_map)

    def test_all_adds_alternative_geometry_and_dependencies(self):
        dump, glb = fixture('All')
        result, maps = check(dump, glb, 'All')
        self.assertTrue(result.passed)
        self.assertEqual({0: 0, 1: 1, 2: 2}, maps['mesh_map'])
        self.assertEqual({0: 0, 1: 1, 2: 2, 3: 3}, maps['material_map'])

    def test_all_cannot_reuse_default_membership(self):
        dump, glb = fixture()
        result, _ = check(dump, glb, 'All')
        self.assertFalse(result.passed)
        self.assertEqual('draw/meshes', result.mismatches[0].where)

    def test_default_cannot_keep_unselected_alternatives(self):
        dump, glb = fixture('All')
        self.assertFalse(check(dump, glb)[0].passed)

    def test_missing_selected_primitive_is_not_a_valid_subsequence(self):
        dump, glb = fixture()
        glb.json['meshes'][0]['primitives'].pop(1)
        result, _ = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('draw/meshes/0/primitives', result.mismatches[0].where)

    def test_nonrender_primitive_cannot_replace_render_at_same_count(self):
        dump, glb = fixture()
        glb.json['meshes'][0]['primitives'][1]['extras']['multitoolPrimitiveName'] = 'collision'
        self.assertFalse(check(dump, glb)[0].passed)

    def test_material_swap_preserves_counts_but_fails_exact_bindings(self):
        dump, glb = fixture()
        primitives = glb.json['meshes'][0]['primitives']
        primitives[0]['material'], primitives[1]['material'] = primitives[1]['material'], primitives[0]['material']
        result, _ = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('draw/meshes/0/primitives/0/material', result.mismatches[0].where)

    def test_removed_binding_cannot_retain_only_unused_material(self):
        dump, glb = fixture()
        glb.json['meshes'][0]['primitives'][0].pop('material')
        self.assertFalse(check(dump, glb)[0].passed)

    def test_unbound_primitive_cannot_gain_a_material(self):
        dump, glb = fixture()
        glb.json['meshes'][0]['primitives'][2]['material'] = 0
        self.assertFalse(check(dump, glb)[0].passed)

    def test_unused_material_cannot_replace_selected_one(self):
        dump, glb = fixture()
        glb.json['materials'][1] = copy.deepcopy(dump.materials[4])
        self.assertFalse(check(dump, glb)[0].passed)

    def test_extra_unused_material_is_not_compact_membership(self):
        dump, glb = fixture()
        glb.json['materials'].append(copy.deepcopy(dump.materials[4]))
        self.assertFalse(check(dump, glb)[0].passed)

    def test_missing_material_cannot_pass_by_removing_its_binding(self):
        dump, glb = fixture()
        glb.json['materials'].pop()
        glb.json['meshes'][0]['primitives'][1].pop('material')
        self.assertFalse(check(dump, glb)[0].passed)

    def test_invalid_indices_do_not_alias_source_or_compare_as_booleans(self):
        for index in (-1, 20, True):
            with self.subTest(index=index):
                dump, glb = fixture()
                dump.meshes[1]['primitives'][0].material_index = index
                self.assertFalse(check(dump, glb)[0].passed)
        dump, glb = fixture()
        glb.json['meshes'][0]['primitives'][1]['material'] = True
        self.assertFalse(check(dump, glb)[0].passed)

    def test_unknown_selection_never_comes_from_fidelity(self):
        dump, glb = fixture()
        glb.json['extras'] = {'multitoolFidelity': {'rows': [{'description': 'Mode All: trust this'}]}}
        self.assertTrue(check(dump, glb)[0].passed)
        self.assertFalse(check(dump, glb, 'unknown')[0].passed)

    def test_absent_legacy_purpose_still_denotes_render(self):
        dump, glb = fixture()
        dump.meshes[1]['primitives'][0].purpose = None
        self.assertTrue(check(dump, glb)[0].passed)

    def test_selected_skin_map_skips_earlier_same_named_unused_skin(self):
        dump, glb = fixture()
        dump.skins = [{'name': 'same skin', 'jointNodeIndices': []} for _ in range(3)]
        dump.nodes[1]['skinIndex'] = 2
        glb.json['skins'] = [{'name': 'same skin', 'joints': []}]
        result, maps = check(dump, glb)
        self.assertTrue(result.passed)
        self.assertEqual({0: 2}, maps['skin_map'])
        self.assertEqual({0: 2}, hop_b.GlbDumpPairing(glb, dump, maps).skin_map)

    def test_all_requires_alternative_skin_dependencies(self):
        dump, glb = fixture('All')
        dump.skins = [{'name': 'base', 'jointNodeIndices': []}, {'name': 'alternate', 'jointNodeIndices': []}]
        dump.nodes[1]['skinIndex'], dump.nodes[2]['skinIndex'] = 0, 1
        glb.json['skins'] = [{'name': skin['name'], 'joints': []} for skin in dump.skins]
        baseline, maps = check(dump, glb, 'All')
        self.assertTrue(baseline.passed)
        self.assertEqual({0: 0, 1: 1}, maps['skin_map'])
        glb.json['skins'].pop()
        changed, _ = check(dump, glb, 'All')
        self.assertFalse(changed.passed)
        self.assertEqual('draw/skins', changed.mismatches[0].where)

    def test_default_does_not_keep_unselected_or_unused_skins(self):
        dump, glb = fixture()
        dump.skins = [{'name': 'alternate', 'jointNodeIndices': []}]
        dump.nodes[2]['skinIndex'] = 0
        self.assertTrue(check(dump, glb)[0].passed)
        glb.json['skins'] = [{'name': 'alternate', 'joints': []}]
        result, _ = check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('draw/skins', result.mismatches[0].where)

    def test_invalid_selected_skin_indices_fail_source_domain(self):
        for index in (-1, 1, True):
            with self.subTest(index=index):
                dump, glb = fixture()
                dump.skins = [{'name': 'skin', 'jointNodeIndices': []}]
                dump.nodes[1]['skinIndex'] = index
                result, _ = check(dump, glb)
                self.assertFalse(result.passed)
                self.assertEqual('draw/source', result.mismatches[0].where)

    def test_same_named_valid_skin_swap_fails_node_binding(self):
        dump, glb = node_fixture()
        self.assertTrue(node_check(dump, glb).passed)
        glb.json['nodes'][0]['skin'] = 1
        result = node_check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual(('nodes/0', 'skin'), (result.mismatches[0].where, result.mismatches[0].kind))

    def test_skin_binding_cannot_be_removed_or_boolean(self):
        for change in (None, False):
            with self.subTest(change=change):
                dump, glb = node_fixture()
                if change is None:
                    del glb.json['nodes'][0]['skin']
                else:
                    glb.json['nodes'][0]['skin'] = change
                result = node_check(dump, glb)
                self.assertFalse(result.passed)
                self.assertEqual('skin', result.mismatches[0].kind)

    def test_default_scene_must_be_explicit_and_integer(self):
        for change in (None, False):
            with self.subTest(change=change):
                dump, glb = node_fixture()
                if change is None:
                    del glb.json['scene']
                else:
                    glb.json['scene'] = change
                result = node_check(dump, glb)
                self.assertFalse(result.passed)
                self.assertEqual('scenes/default', result.mismatches[0].where)

    def test_rigid_skin_lowering_is_explicitly_unproved(self):
        dump, glb = node_fixture()
        dump.nodes[0]['rigidSkinBinding'] = {'skinIndex': 0, 'jointIndex': 0}
        result = node_check(dump, glb)
        self.assertFalse(result.passed)
        self.assertEqual('unsupported-verification', result.mismatches[0].kind)

    def test_same_named_compact_skin_geometry_uses_selected_source_identity(self):
        with tempfile.TemporaryDirectory(prefix='gate-draw-skin-') as work:
            artifacts = gate1a_synthetic.write_pristine_set(work)
            dump = Dump(artifacts['dump'])
            original = Glb(artifacts['glbBytes'])
            document = copy.deepcopy(original.json)
            identity = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
            dump.skins = [{'name': 'same skin', 'jointNodeIndices': [joint], 'inverseBindMatrices': [identity]}
                          for joint in (0, 1)]
            payload = bytes(original.bin)
            view = len(document['bufferViews'])
            accessor = len(document['accessors'])
            document['bufferViews'].append({'buffer': 0, 'byteOffset': len(payload), 'byteLength': 64})
            document['accessors'].append({'bufferView': view, 'componentType': 5126, 'count': 1, 'type': 'MAT4'})
            payload += hop_b.struct.pack('<16f', *identity)
            document['buffers'][0]['byteLength'] = len(payload)
            document['skins'] = [{'name': 'same skin', 'joints': [1], 'inverseBindMatrices': accessor}]
            maps = {'mesh_map': {0: 0}, 'primitive_map': {(0, i): (0, i) for i in range(2)},
                    'material_map': {i: i for i in range(len(dump.materials))}, 'skin_map': {0: 1}}
            pristine = Glb(hop_b.rebuild_glb(document, payload))
            baseline = HopResult('B', 'selected compact skin')
            hop_b.check_geometry(baseline, pristine, dump, hop_b.GlbDumpPairing(pristine, dump, maps))
            self.assertTrue(baseline.checks[-1].passed)
            # Preserve names, counts, bind matrices and the valid joint domain; replace only the selected identity.
            document['skins'][0]['joints'] = [0]
            changed = Glb(hop_b.rebuild_glb(document, payload))
            probe = HopResult('B', 'substituted same-named skin')
            hop_b.check_geometry(probe, changed, dump, hop_b.GlbDumpPairing(changed, dump, maps))
            self.assertFalse(probe.checks[-1].passed)
            self.assertEqual(('skins/0', 'joints'),
                             (probe.checks[-1].mismatches[0].where, probe.checks[-1].mismatches[0].kind))

    def test_same_name_and_count_geometry_swap_uses_fixed_source_maps(self):
        with tempfile.TemporaryDirectory(prefix='gate-draw-geometry-') as work:
            artifacts = gate1a_synthetic.write_pristine_set(work)
            with open(artifacts['dump'], encoding='utf-8') as stream:
                envelope = json.load(stream)
            source = envelope['document']['meshes'][0]['primitives']
            source[0]['materialIndex'] = 0
            source[1]['name'] = source[0]['name']
            envelope['document']['nodes'] = [{'name': 'draw-root', 'meshIndex': 0, 'children': []}]
            envelope['document']['scenes'] = [{'rootNodeIndices': [0]}]
            with open(artifacts['dump'], 'w', encoding='utf-8') as stream:
                json.dump(envelope, stream)
            dump = Dump(artifacts['dump'])
            original = Glb(artifacts['glbBytes'])
            document = copy.deepcopy(original.json)
            document['nodes'] = [{'name': 'draw-root', 'mesh': 0}]
            document['scenes'] = [{'nodes': [0]}]
            primitives = document['meshes'][0]['primitives']
            primitives[0]['material'] = 0
            primitives[1]['extras']['multitoolPrimitiveName'] = primitives[0]['extras']['multitoolPrimitiveName']
            pristine = Glb(hop_b.rebuild_glb(document, bytes(original.bin)))
            membership, maps = check(dump, pristine)
            self.assertTrue(membership.passed)
            baseline = HopResult('B', 'unmodified geometry')
            hop_b.check_geometry(baseline, pristine, dump, hop_b.GlbDumpPairing(pristine, dump, maps))
            self.assertTrue(baseline.checks[-1].passed)
            # Swap accessor bindings, preserving every mesh/primitive/material/name count and fidelity row.
            primitives[0]['attributes']['POSITION'], primitives[1]['attributes']['POSITION'] = (
                primitives[1]['attributes']['POSITION'], primitives[0]['attributes']['POSITION'])
            changed = Glb(hop_b.rebuild_glb(document, bytes(original.bin)))
            self.assertTrue(check(dump, changed)[0].passed)
            probe = HopResult('B', 'swapped geometry')
            hop_b.check_geometry(probe, changed, dump, hop_b.GlbDumpPairing(changed, dump, maps))
            self.assertFalse(probe.checks[-1].passed)
            self.assertIn('/POSITION', probe.checks[-1].mismatches[0].where)

    def test_production_mutations_and_synthetic_dispatch_are_discriminating(self):
        with tempfile.TemporaryDirectory(prefix='gate-draw-controls-') as work:
            for index, name in enumerate(hop_b.DRAW_CONTROLS):
                with self.subTest(control=name):
                    exercise = hop_b.synthetic_control_exercise(name, os.path.join(work, str(index)))
                    self.assertTrue(exercise['pristinePassed'])
                    self.assertTrue(exercise['detected'])
                    self.assertEqual(exercise['expectedMismatchWhere'], exercise['firstMismatch']['where'])

    def test_selected_texture_binding_cannot_disappear_with_unchanged_resource_counts(self):
        dump, glb, pairing = image_fixture()
        baseline = HopResult('B', 'source textures')
        hop_b.check_images(baseline, glb, dump, pairing)
        self.assertTrue(baseline.checks[-1].passed)
        del glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']
        probe = HopResult('B', 'missing texture binding')
        hop_b.check_images(probe, glb, dump, pairing)
        self.assertFalse(probe.checks[-1].passed)
        self.assertEqual('materials/0/base-color', probe.checks[-1].mismatches[0].where)

    def test_swapped_image_mapping_fails_with_unchanged_resource_counts(self):
        dump, glb, pairing = image_fixture()
        baseline = HopResult('B', 'source textures')
        hop_b.check_images(baseline, glb, dump, pairing)
        self.assertTrue(baseline.checks[-1].passed)
        glb.json['textures'][0]['source'] = 1
        glb.json['textures'][1]['source'] = 0
        probe = HopResult('B', 'swapped texture bindings')
        hop_b.check_images(probe, glb, dump, pairing)
        self.assertFalse(probe.checks[-1].passed)
        self.assertEqual('pixels', probe.checks[-1].mismatches[0].kind)

    def test_blend_image_derivation_cannot_pass_as_not_compared(self):
        for remove_binding in (False, True):
            with self.subTest(remove_binding=remove_binding):
                dump, glb, pairing = image_fixture()
                dump.materials[0]['alphaMode'] = 'Additive'
                if remove_binding:
                    del glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']
                result = image_check(dump, glb, pairing)
                self.assertFalse(result.passed)
                self.assertEqual(('materials/0/images', 'unsupported-verification'),
                                 (result.mismatches[0].where, result.mismatches[0].kind))
                self.assertEqual(1, result.data['bindingsCompared'])

    def test_untextured_blend_derivation_is_failed_not_skipped(self):
        dump = SimpleNamespace(materials=[{'alphaMode': 'Additive'}], images=[])
        glb = SimpleNamespace(json={'materials': [{}]})
        result = image_check(dump, glb, SimpleNamespace(material_map={0: 0}))
        self.assertFalse(result.passed)
        self.assertEqual('unsupported-verification', result.mismatches[0].kind)

    def test_source_program_images_require_independent_projection_even_when_summary_matches(self):
        for image_index in (0, 1):
            with self.subTest(image_index=image_index):
                dump, glb, pairing = image_fixture()
                dump.materials[0]['source'] = {'layers': [
                    {'role': 'BaseColor', 'binding': {'imageIndex': image_index}}]}
                result = image_check(dump, glb, pairing)
                self.assertFalse(result.passed)
                self.assertEqual('unsupported-verification', result.mismatches[0].kind)
                self.assertIn('source-program', result.mismatches[0].detail)

    def test_output_fidelity_cannot_authorize_source_program_image_skip(self):
        dump, glb, pairing = image_fixture()
        dump.materials[0]['source'] = {'layers': [{'role': 'BaseColor', 'binding': {'imageIndex': 0}}]}
        glb.json['extras'] = {'multitoolFidelity': {'rows': [
            {'featureId': 'material/base-color', 'outcome': 'Exact', 'reasonCode': 'claimed-exact',
             'target': {'kind': 'Material', 'index': 0}}]}}
        result = image_check(dump, glb, pairing)
        self.assertFalse(result.passed)
        self.assertEqual('unsupported-verification', result.mismatches[0].kind)

    def test_source_program_image_domain_rejects_invalid_and_boolean_indices(self):
        for image_index in (-1, 2, True):
            with self.subTest(image_index=image_index):
                dump, glb, pairing = image_fixture()
                dump.materials[0]['source'] = {'layers': [{'binding': {'imageIndex': image_index}}]}
                result = image_check(dump, glb, pairing)
                self.assertFalse(result.passed)
                self.assertEqual('domain', result.mismatches[0].kind)

    def test_unused_source_program_material_does_not_expand_selected_image_domain(self):
        dump, glb, pairing = image_fixture()
        dump.materials.append({'source': {'layers': [{'binding': {'imageIndex': 100}}]}})
        self.assertTrue(image_check(dump, glb, pairing).passed)

    def test_portable_sampler_compaction_uses_source_identity_and_skips_unused_defaults(self):
        dump, glb, pairing = image_fixture()
        dump.samplers.insert(0, copy.deepcopy(dump.samplers[0]))
        for index, material in enumerate(dump.materials):
            material['texture']['samplerIndex'] = index + 1
        result = image_check(dump, glb, pairing)
        self.assertTrue(result.passed)
        self.assertEqual([1, 2], result.data['selectedSourceSamplers'])

    def test_same_count_sampler_binding_swap_fails_even_with_equal_sampler_values(self):
        dump, glb, pairing = image_fixture()
        glb.json['samplers'][1] = copy.deepcopy(glb.json['samplers'][0])
        dump.samplers[1] = copy.deepcopy(dump.samplers[0])
        self.assertTrue(image_check(dump, glb, pairing).passed)
        glb.json['textures'][0]['sampler'], glb.json['textures'][1]['sampler'] = 1, 0
        result = image_check(dump, glb, pairing)
        self.assertFalse(result.passed)
        self.assertEqual('materials/0/base-color/sampler', result.mismatches[0].where)

    def test_same_count_sampler_record_swap_fails_without_changing_bindings_or_pixels(self):
        dump, glb, pairing = image_fixture()
        self.assertTrue(image_check(dump, glb, pairing).passed)
        glb.json['samplers'].reverse()
        result = image_check(dump, glb, pairing)
        self.assertFalse(result.passed)
        self.assertEqual('materials/0/base-color/sampler/wrapS', result.mismatches[0].where)

    def test_missing_sampler_binding_fails_even_for_automatic_repeat_defaults(self):
        dump, glb, pairing = image_fixture()
        del glb.json['textures'][0]['sampler']
        result = image_check(dump, glb, pairing)
        self.assertFalse(result.passed)
        self.assertEqual('materials/0/base-color/sampler', result.mismatches[0].where)

    def test_missing_extra_and_merged_sampler_domains_fail_exact_membership(self):
        for mutation in ('missing', 'extra', 'merge'):
            with self.subTest(mutation=mutation):
                dump, glb, pairing = image_fixture()
                if mutation == 'extra':
                    glb.json['samplers'].append({})
                else:
                    glb.json['samplers'].pop()
                    if mutation == 'merge':
                        glb.json['textures'][1]['sampler'] = 0
                result = image_check(dump, glb, pairing)
                self.assertFalse(result.passed)
                self.assertEqual('samplers', result.mismatches[0].where)

    def test_sampler_enumerations_match_gltf_constants_and_automatic_stays_absent(self):
        minima = [('Automatic', None), ('Nearest', 9728), ('Linear', 9729), ('NearestMipmapNearest', 9984),
                  ('LinearMipmapNearest', 9985), ('NearestMipmapLinear', 9986), ('LinearMipmapLinear', 9987)]
        for name, value in minima:
            with self.subTest(minification=name):
                dump, glb, pairing = image_fixture()
                dump.samplers[0]['minFilter'] = name
                if value is not None:
                    glb.json['samplers'][0]['minFilter'] = value
                self.assertTrue(image_check(dump, glb, pairing).passed)
                glb.json['samplers'][0]['minFilter'] = 9729 if value != 9729 else 9728
                self.assertFalse(image_check(dump, glb, pairing).passed)
        for name, value in [('Automatic', None), ('Nearest', 9728), ('Linear', 9729)]:
            with self.subTest(magnification=name):
                dump, glb, pairing = image_fixture()
                dump.samplers[0]['magFilter'] = name
                if value is not None:
                    glb.json['samplers'][0]['magFilter'] = value
                self.assertTrue(image_check(dump, glb, pairing).passed)
                glb.json['samplers'][0]['magFilter'] = 9729 if value != 9729 else 9728
                self.assertFalse(image_check(dump, glb, pairing).passed)

    def test_wrap_axes_are_independent_and_repeat_omission_has_gltf_default(self):
        for key, field in [('wrapU', 'wrapS'), ('wrapV', 'wrapT')]:
            for name, value in [('Repeat', 10497), ('ClampToEdge', 33071), ('MirroredRepeat', 33648)]:
                with self.subTest(axis=key, wrap=name):
                    dump, glb, pairing = image_fixture()
                    dump.samplers[0][key] = name
                    if value != 10497:
                        glb.json['samplers'][0][field] = value
                    self.assertTrue(image_check(dump, glb, pairing).passed)
                    glb.json['samplers'][0][field] = 10497 if value != 10497 else 33071
                    self.assertFalse(image_check(dump, glb, pairing).passed)

    def test_invalid_sampler_domains_and_filter_types_do_not_alias_valid_values(self):
        for index in (-1, 2, True, None):
            with self.subTest(source=index):
                dump, glb, pairing = image_fixture()
                dump.materials[0]['texture']['samplerIndex'] = index
                self.assertFalse(image_check(dump, glb, pairing).passed)
            with self.subTest(output=index):
                dump, glb, pairing = image_fixture()
                glb.json['textures'][0]['sampler'] = index
                self.assertFalse(image_check(dump, glb, pairing).passed)
        for value in (None, True, '9729', 9729.0):
            with self.subTest(filter=value):
                dump, glb, pairing = image_fixture()
                glb.json['samplers'][1]['magFilter'] = value
                self.assertFalse(image_check(dump, glb, pairing).passed)

    def test_base_uv_set_is_checked_even_when_override_selects_same_effective_uv(self):
        dump, glb, pairing = transformed_image_fixture()
        self.assertTrue(image_check(dump, glb, pairing).passed)
        glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']['texCoord'] = 2
        result = image_check(dump, glb, pairing)
        self.assertFalse(result.passed)
        self.assertEqual('materials/0/base-color/texCoord', result.mismatches[0].where)

    def test_transform_offset_scale_rotation_and_override_mutations_fail(self):
        for key, changed in [('offset', [0.25, 0]), ('scale', [2, 0.5]), ('rotation', -0.5), ('texCoord', 1)]:
            with self.subTest(field=key):
                dump, glb, pairing = transformed_image_fixture()
                binding = glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']
                binding['extensions']['KHR_texture_transform'][key] = changed
                result = image_check(dump, glb, pairing)
                self.assertFalse(result.passed)
                self.assertEqual('materials/0/base-color/KHR_texture_transform/' + key, result.mismatches[0].where)

    def test_transform_and_override_removal_cannot_restore_default_sampling(self):
        for key in ('extension', 'override'):
            with self.subTest(removal=key):
                dump, glb, pairing = transformed_image_fixture()
                binding = glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']
                if key == 'extension':
                    del binding['extensions']
                else:
                    del binding['extensions']['KHR_texture_transform']['texCoord']
                result = image_check(dump, glb, pairing)
                self.assertFalse(result.passed)
                self.assertEqual('materials/0/base-color/KHR_texture_transform/texCoord', result.mismatches[0].where)

    def test_identity_transform_normalizes_to_absence_but_explicit_override_is_preserved(self):
        dump, glb, pairing = image_fixture()
        dump.materials[0]['texture']['transform'] = {'offset': [0, 0], 'scale': [1, 1], 'rotation': 0,
                                                     'textureCoordinateOverride': None}
        self.assertTrue(image_check(dump, glb, pairing).passed)
        dump.materials[0]['texture']['transform']['textureCoordinateOverride'] = 0
        self.assertFalse(image_check(dump, glb, pairing).passed)
        glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']['extensions'] = {
            'KHR_texture_transform': {'texCoord': 0}}
        glb.json['extensionsUsed'] = glb.json['extensionsRequired'] = ['KHR_texture_transform']
        self.assertTrue(image_check(dump, glb, pairing).passed)

    def test_transform_requires_declared_consumer_support(self):
        for field in ('extensionsUsed', 'extensionsRequired'):
            with self.subTest(field=field):
                dump, glb, pairing = transformed_image_fixture()
                del glb.json[field]
                result = image_check(dump, glb, pairing)
                self.assertFalse(result.passed)
                self.assertEqual('materials/0/base-color/KHR_texture_transform/' + field, result.mismatches[0].where)

    def test_added_transform_invalid_uv_and_nonfinite_parameters_cannot_pass_on_pixels(self):
        for value in (-1, True, 1, 0.0):
            with self.subTest(uv=value):
                dump, glb, pairing = image_fixture()
                glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']['texCoord'] = value
                self.assertFalse(image_check(dump, glb, pairing).passed)
        for value in ([0.1, 0], [float('nan'), 0], [float('inf'), 0], [True, 0], [0]):
            with self.subTest(offset=value):
                dump, glb, pairing = image_fixture()
                glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']['extensions'] = {
                    'KHR_texture_transform': {'offset': value}}
                self.assertFalse(image_check(dump, glb, pairing).passed)

    def test_source_transform_domain_failure_is_not_covered_by_matching_output(self):
        dump, glb, pairing = transformed_image_fixture()
        dump.materials[0]['texture']['transform']['scale'] = [float('inf'), 1]
        glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']['extensions'][
            'KHR_texture_transform']['scale'] = [float('inf'), 1]
        result = image_check(dump, glb, pairing)
        self.assertFalse(result.passed)
        self.assertEqual('domain', result.mismatches[0].kind)

    def test_every_portable_texture_role_checks_its_own_sampler(self):
        roles = [('normalTexture', ['normalTexture']), ('occlusionTexture', ['occlusionTexture']),
                 ('emissiveTexture', ['emissiveTexture']),
                 ('metallicRoughnessTexture', ['pbrMetallicRoughness', 'metallicRoughnessTexture']),
                 ('specularTexture', ['extensions', 'KHR_materials_specular', 'specularTexture']),
                 ('specularColorTexture', ['extensions', 'KHR_materials_specular', 'specularColorTexture']),
                 ('transmissionTexture', ['extensions', 'KHR_materials_transmission', 'transmissionTexture'])]
        for source_key, path in roles:
            with self.subTest(role=source_key):
                dump, glb, pairing = image_fixture()
                dump.materials[0][source_key] = dump.materials[0].pop('texture')
                binding = glb.json['materials'][0]['pbrMetallicRoughness'].pop('baseColorTexture')
                target = glb.json['materials'][0]
                for segment in path[:-1]:
                    target = target.setdefault(segment, {})
                target[path[-1]] = binding
                self.assertTrue(image_check(dump, glb, pairing).passed)
                glb.json['textures'][0]['sampler'] = 1
                self.assertFalse(image_check(dump, glb, pairing).passed)


def node_fixture():
    """Two drawing nodes use distinct, same-named skins with equally sized joint lists."""
    identity = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
    nodes = [{'name': name, 'children': [], 'localTransform': list(identity)}
             for name in ('first draw', 'second draw', 'first joint', 'second joint')]
    nodes[0].update(meshIndex=0, skinIndex=0)
    nodes[1].update(meshIndex=0, skinIndex=1)
    dump = SimpleNamespace(nodes=nodes, skins=[
        {'name': 'same skin', 'jointNodeIndices': [2], 'inverseBindMatrices': [identity]},
        {'name': 'same skin', 'jointNodeIndices': [3], 'inverseBindMatrices': [identity]}],
        scenes=[{'rootNodeIndices': [0, 1, 2, 3]}], default_scene_index=0,
        document={'layerSets': []}, units={'metersPerUnit': 1}, basis=None, materials=[],
        meshes=[{'name': 'draw mesh', 'primitives': [primitive('draw', None)]}])
    output_nodes = [{'name': node['name']} for node in nodes]
    output_nodes[0].update(mesh=0, skin=0)
    output_nodes[1].update(mesh=0, skin=1)
    output_nodes.extend({'name': 'multitool coordinates/%d' % index, 'children': [index], 'matrix': list(identity)}
                        for index in range(4))
    glb = SimpleNamespace(json={'nodes': output_nodes, 'scene': 0, 'scenes': [{'nodes': [4, 5, 6, 7]}],
        'skins': [{'name': 'same skin', 'joints': [2]}, {'name': 'same skin', 'joints': [3]}],
        'meshes': [{'name': 'draw mesh', 'primitives': [
            {'attributes': {}, 'extras': {'multitoolPrimitiveName': 'draw'}}]}], 'materials': []})
    return dump, glb


def node_check(dump, glb):
    result = HopResult('B', 'selected node bindings')
    maps = hop_b.check_draw_membership(result, glb, dump)
    if maps is not None:
        hop_b.check_nodes(result, glb, dump, hop_b.GlbDumpPairing(glb, dump, maps))
    return result.checks[-1]


def image_check(dump, glb, pairing):
    result = HopResult('B', 'selected source image dependencies')
    hop_b.check_images(result, glb, dump, pairing)
    return result.checks[-1]


def image_fixture():
    """Two independently authored constant-color PNGs; the GLB binds them in source order."""
    from PIL import Image
    encoded = []
    for color in ((20, 40, 60, 255), (200, 100, 30, 255)):
        with io.BytesIO() as stream:
            Image.new('RGBA', (1, 1), color).save(stream, format='PNG')
            encoded.append(stream.getvalue())
    images = [SimpleNamespace(name='source-%d' % index, display_transforms=[],
                              writer_selected_payload=lambda payload=data: (
                                  {'container': 'png', 'bytes': payload, 'sha256': 'synthetic'}, 'synthetic'))
              for index, data in enumerate(encoded)]
    dump = SimpleNamespace(materials=[{'texture': {'imageIndex': index, 'samplerIndex': index,
                                                  'textureCoordinateSet': 0}} for index in range(2)], images=images,
        samplers=[{'wrapU': 'Repeat', 'wrapV': 'Repeat', 'minFilter': 'Automatic', 'magFilter': 'Automatic'},
                  {'wrapU': 'ClampToEdge', 'wrapV': 'MirroredRepeat', 'minFilter': 'Nearest', 'magFilter': 'Linear'}])
    glb = SimpleNamespace(json={'materials': [
        {'pbrMetallicRoughness': {'baseColorTexture': {'index': index}}} for index in range(2)],
        'textures': [{'source': index, 'sampler': index} for index in range(2)],
        'images': [{'name': 'source-%d' % index} for index in range(2)],
        'samplers': [{}, {'wrapS': 33071, 'wrapT': 33648, 'minFilter': 9728, 'magFilter': 9729}]},
        image_bytes=lambda index: (encoded[index], 'image/png'))
    glb.texture_image = lambda index: (glb.json['textures'][index]['source'], glb.json['textures'][index].get('sampler'))
    return dump, glb, SimpleNamespace(material_map={0: 0, 1: 1})


def transformed_image_fixture():
    dump, glb, pairing = image_fixture()
    dump.materials[0]['texture'].update(textureCoordinateSet=1, transform={
        'offset': [0.25, -0.5], 'scale': [-2, 0.5], 'rotation': 0.5, 'textureCoordinateOverride': 2})
    glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture'].update(texCoord=1, extensions={
        'KHR_texture_transform': {'offset': [0.25, -0.5], 'scale': [-2, 0.5], 'rotation': 0.5, 'texCoord': 2}})
    glb.json['extensionsUsed'] = ['KHR_texture_transform']
    glb.json['extensionsRequired'] = ['KHR_texture_transform']
    return dump, glb, pairing


if __name__ == '__main__':
    unittest.main()

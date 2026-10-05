# SPDX-License-Identifier: 0BSD
"""Hand-authored source-program and brightness-alpha controls; no writer or retail input is invoked."""

import copy
import io
import struct
import tempfile
import unittest
from types import SimpleNamespace

import gate1a_synthetic
import hop_b
from dump_reader import Dump
from gate1a_common import HopResult
from glb_reader import Glb
from selfcheck_draw_membership import image_check, image_fixture


SOURCE_PIXELS = [
    [(0, 128, 255, 64), (7, 13, 11, 255), (100, 80, 60, 0), (255, 5, 250, 128)],
    [(32, 64, 96, 0), (80, 40, 20, 255), (2, 200, 20, 128), (10, 50, 250, 64)],
]
# Deliberately authored expected bytes, independent of the implementation under test.
FALLBACK_PIXELS = [
    [(0, 128, 255, 255), (7, 13, 11, 13), (100, 80, 60, 100), (255, 5, 250, 255)],
    [(32, 64, 96, 96), (80, 40, 20, 80), (2, 200, 20, 200), (10, 50, 250, 250)],
]


def png(pixels):
    from PIL import Image
    with io.BytesIO() as stream:
        image = Image.new('RGBA', (2, 2))
        image.putdata(pixels)
        image.save(stream, format='PNG')
        return stream.getvalue()


def term(constant=0, scale=0, selector='Zero'):
    return {'constant': [constant] * 4, 'scale': [scale] * 4, 'input': selector}


def equation(source, destination):
    return {'sourceFactor': source, 'destinationFactor': destination, 'operation': 'Add', 'clamp': False}


def source_program(binding):
    modulation = equation(term(scale=1, selector='DestinationColor'), term())
    return {'baseColor': [1, 1, 1, 1], 'unlit': False, 'lightingModel': 'BlinnPhong',
            'requiredPreparation': None, 'layers': [{'role': 'BaseColor', 'binding': copy.deepcopy(binding),
            'swizzle': {'red': 'Red', 'green': 'Green', 'blue': 'Blue', 'alpha': 'Alpha'},
            'colorOp': copy.deepcopy(modulation), 'alphaOp': copy.deepcopy(modulation),
            'resultScale': [1, 1, 1, 1], 'constant': [1, 1, 1, 1], 'clampResult': False}]}


def fixture(blend=True):
    dump, glb, pairing = image_fixture()
    dump.images = [SimpleNamespace(name='source-%d' % index, display_transforms=[],
        writer_selected_payload=lambda payload=png(pixels): (
            {'container': 'png', 'bytes': payload, 'sha256': 'synthetic'}, 'synthetic'))
        for index, pixels in enumerate(SOURCE_PIXELS)]
    glb.image_pixels = copy.deepcopy(FALLBACK_PIXELS if blend else SOURCE_PIXELS)
    glb.image_bytes = lambda index: (png(glb.image_pixels[index]), 'image/png')
    for material, output in zip(dump.materials, glb.json['materials']):
        material['source'] = source_program(material['texture'])
        material['baseColor'] = [1, 1, 1, 1]
        material['unlit'] = False
        if blend:
            additive = equation(term(scale=1, selector='SourceAlpha'), term(constant=1))
            additive['clamp'] = True
            material['renderState'] = {'blend': {'enabled': True, 'colorEquation': additive,
                'alphaEquation': copy.deepcopy(additive)}, 'alphaTest': {'enabled': False}}
            material['alphaMode'] = 'Additive'
            output['alphaMode'] = 'BLEND'
    return dump, glb, pairing


class DerivedImageTests(unittest.TestCase):
    def assert_failed(self, result, kind=None):
        self.assertFalse(result.passed)
        self.assertTrue(result.mismatches)
        if kind is not None:
            self.assertEqual(kind, result.mismatches[0].kind)

    def test_lit_fallback_compares_every_pixel_and_replaces_authored_alpha(self):
        dump, glb, pairing = fixture()
        result = image_check(dump, glb, pairing)
        self.assertTrue(result.passed)
        self.assertEqual(2, result.data['bindingsCompared'])
        self.assertEqual(0, result.data['bindingsNotCompared'])
        self.assertEqual(0, result.data['maxDifference'])
        self.assertTrue(all(plan['recipe'] == 'brightness-alpha' for plan in result.data['qualifiedSourcePrograms']))

    def test_source_program_without_blend_retains_original_rgba(self):
        dump, glb, pairing = fixture(blend=False)
        self.assertTrue(image_check(dump, glb, pairing).passed)
        glb.image_pixels[0] = copy.deepcopy(FALLBACK_PIXELS[0])
        self.assert_failed(image_check(dump, glb, pairing), 'pixels')

    def test_lost_derived_image_cannot_be_replaced_by_original_image_at_same_count(self):
        dump, glb, pairing = fixture()
        glb.image_pixels[0] = copy.deepcopy(SOURCE_PIXELS[0])
        self.assert_failed(image_check(dump, glb, pairing), 'pixels')

    def test_swapped_images_fail_with_unchanged_resource_and_binding_counts(self):
        dump, glb, pairing = fixture()
        glb.image_pixels.reverse()
        self.assert_failed(image_check(dump, glb, pairing), 'pixels')

    def test_swapped_texture_image_bindings_fail_without_touching_samplers(self):
        dump, glb, pairing = fixture()
        glb.json['textures'][0]['source'], glb.json['textures'][1]['source'] = 1, 0
        self.assert_failed(image_check(dump, glb, pairing), 'pixels')

    def test_removed_binding_does_not_pass_on_retained_derived_resources(self):
        dump, glb, pairing = fixture()
        del glb.json['materials'][0]['pbrMetallicRoughness']['baseColorTexture']
        self.assert_failed(image_check(dump, glb, pairing), 'binding')

    def test_missing_or_boolean_image_index_fails_before_payload_lookup(self):
        for index in (-1, True, 2, None):
            with self.subTest(index=index):
                dump, glb, pairing = fixture()
                glb.json['textures'][0]['source'] = index
                self.assert_failed(image_check(dump, glb, pairing), 'image-domain')
        dump, glb, pairing = fixture()
        glb.json['images'].pop()
        self.assert_failed(image_check(dump, glb, pairing), 'image-domain')

    def test_channel_permutation_and_luminance_alpha_are_not_brightness_alpha(self):
        for pixels in (
                [(255, 128, 0, 255), *FALLBACK_PIXELS[0][1:]],
                [(0, 128, 255, 110), *FALLBACK_PIXELS[0][1:]],
                [(0, 128, 255, 64), *FALLBACK_PIXELS[0][1:]],
                [(0, 32, 64, 255), *FALLBACK_PIXELS[0][1:]]):
            with self.subTest(first=pixels[0]):
                dump, glb, pairing = fixture()
                glb.image_pixels[0] = pixels
                self.assert_failed(image_check(dump, glb, pairing), 'pixels')

    def test_summary_binding_and_factor_do_not_replace_source_authority(self):
        dump, glb, pairing = fixture()
        dump.materials[0]['texture'] = copy.deepcopy(dump.materials[1]['texture'])
        dump.materials[0]['baseColor'] = [0.25] * 4
        self.assertTrue(image_check(dump, glb, pairing).passed)
        glb.json['textures'][0]['source'] = 1
        self.assert_failed(image_check(dump, glb, pairing), 'pixels')

    def test_source_factor_modulation_is_independently_projected(self):
        dump, glb, pairing = fixture(blend=False)
        source = dump.materials[0]['source']
        source['baseColor'] = [0.5, 0.25, 0.75, 0.5]
        source['layers'][0]['constant'] = [0.5, 1, 0.5, 0.5]
        source['layers'][0]['resultScale'] = [1, 0.5, 1, 0.5]
        output = glb.json['materials'][0]['pbrMetallicRoughness']
        output['baseColorFactor'] = [0.25, 0.125, 0.375, 0.125]
        self.assertTrue(image_check(dump, glb, pairing).passed)
        output['baseColorFactor'][3] = 0.5
        self.assert_failed(image_check(dump, glb, pairing), 'value')

    def test_replacement_and_commuted_modulation_have_distinct_factor_requirements(self):
        for replacement in (False, True):
            with self.subTest(replacement=replacement):
                dump, glb, pairing = fixture(blend=False)
                source = dump.materials[0]['source']
                source['baseColor'] = [0.25] * 4
                layer = source['layers'][0]
                layer['constant'] = [0.5] * 4
                selected = (equation(term(constant=1), term()) if replacement else
                            equation(term(), term(scale=1, selector='SourceColor')))
                layer['colorOp'] = layer['alphaOp'] = selected
                expected = 0.5 if replacement else 0.125
                glb.json['materials'][0]['pbrMetallicRoughness']['baseColorFactor'] = [expected] * 4
                self.assertTrue(image_check(dump, glb, pairing).passed)

    def test_fallback_alpha_mode_and_lit_declaration_cannot_be_rewritten(self):
        for mutation in ('opaque', 'unlit'):
            with self.subTest(mutation=mutation):
                dump, glb, pairing = fixture()
                output = glb.json['materials'][0]
                if mutation == 'opaque':
                    output['alphaMode'] = 'OPAQUE'
                else:
                    output['extensions'] = {'KHR_materials_unlit': {}}
                self.assert_failed(image_check(dump, glb, pairing), 'value')

    def test_unlit_blend_and_output_fidelity_cannot_select_a_supported_recipe(self):
        dump, glb, pairing = fixture()
        dump.materials[0]['source']['unlit'] = True
        glb.json['extras'] = {'multitoolFidelity': {'rows': [
            {'featureId': 'material/alpha', 'outcome': 'Exact', 'reasonCode': 'claimed-brightness-alpha'}]}}
        self.assert_failed(image_check(dump, glb, pairing), 'unsupported-verification')

    def test_other_roles_stacks_swizzles_clamps_and_preparation_remain_blocked(self):
        for mutation in ('normal', 'stack', 'swizzle', 'colorClamp', 'alphaClamp', 'finalClamp', 'preparation', 'hdr'):
            with self.subTest(mutation=mutation):
                dump, glb, pairing = fixture()
                source = dump.materials[0]['source']
                layer = source['layers'][0]
                if mutation == 'normal':
                    layer['role'] = 'Normal'
                elif mutation == 'stack':
                    source['layers'].append(copy.deepcopy(layer))
                elif mutation == 'swizzle':
                    layer['swizzle']['red'] = 'Blue'
                elif mutation == 'colorClamp':
                    layer['colorOp']['clamp'] = True
                elif mutation == 'alphaClamp':
                    layer['alphaOp']['clamp'] = True
                elif mutation == 'finalClamp':
                    layer['clampResult'] = True
                elif mutation == 'preparation':
                    source['requiredPreparation'] = {'code': 'unresolved'}
                else:
                    source['baseColor'][0] = 2
                self.assert_failed(image_check(dump, glb, pairing), 'unsupported-verification')

    def test_source_alpha_equation_is_checked_independently_of_color_equation(self):
        dump, glb, pairing = fixture(blend=False)
        dump.materials[0]['source']['layers'][0]['alphaOp'] = equation(term(constant=1), term(constant=1))
        self.assert_failed(image_check(dump, glb, pairing), 'unsupported-verification')

    def test_source_extra_image_dependency_cannot_hide_behind_base_summary(self):
        dump, glb, pairing = fixture()
        dump.materials[0]['source']['unknownProgram'] = {'binding': {'imageIndex': 1}}
        self.assert_failed(image_check(dump, glb, pairing), 'unsupported-verification')

    def test_fallback_display_transform_remains_explicitly_unproved(self):
        dump, glb, pairing = fixture()
        dump.images[0].display_transforms = [{'kind': 'normalZReconstruction', 'positiveZ': True}]
        self.assert_failed(image_check(dump, glb, pairing), 'expectation')

    def test_proved_lit_fallback_cannot_skip_changed_vertex_colors(self):
        with tempfile.TemporaryDirectory(prefix='gate-fallback-color-') as work:
            artifacts = gate1a_synthetic.write_pristine_set(work)
            dump = Dump(artifacts['dump'])
            source, _, _ = fixture()
            dump.materials[0] = source.materials[0]
            dump.meshes[0]['primitives'][0].material_index = 0
            pristine = Glb(artifacts['glbBytes'])
            pairing = hop_b.GlbDumpPairing(pristine, dump, {
                'mesh_map': {0: 0}, 'primitive_map': {(0, i): (0, i) for i in range(2)},
                'material_map': {i: i for i in range(len(dump.materials))}, 'skin_map': {}})
            baseline = HopResult('B', 'lit fallback vertex colors')
            hop_b.check_geometry(baseline, pristine, dump, pairing)
            self.assertTrue(baseline.checks[-1].passed)
            self.assertEqual([], baseline.checks[-1].data['colorsNotCompared'])
            accessor_index = pristine.json['meshes'][0]['primitives'][0]['attributes']['COLOR_0']
            accessor = pristine.json['accessors'][accessor_index]
            view = pristine.json['bufferViews'][accessor['bufferView']]
            payload = bytearray(pristine.bin)
            struct.pack_into('<f', payload, view.get('byteOffset', 0) + accessor.get('byteOffset', 0), 0.25)
            changed = Glb(hop_b.rebuild_glb(pristine.json, payload))
            result = HopResult('B', 'changed fallback vertex color')
            hop_b.check_geometry(result, changed, dump, pairing)
            self.assert_failed(result.checks[-1])
            self.assertIn('/COLOR_0', result.checks[-1].mismatches[0].where)


if __name__ == '__main__':
    unittest.main()

# SPDX-License-Identifier: 0BSD
"""Hand-authored multi-layer material image programs (BaseColor + Normal + Specular + Glow + Environment, the packed
specular companion, unresolved images); no writer or retail input is invoked.

Every expected PNG below is authored as literal bytes, independent of the code under test: the prepared normal map
is the source normal with G written as 255 - G by hand, the packed normal carries the companion's red values in alpha
by hand. Each test pairs a passing artifact with the mutation that must fail it."""

import copy
import io
import unittest
from types import SimpleNamespace

import hop_b
from gate1a_common import HopResult

BASE = [[(10, 20, 30, 255), (40, 50, 60, 128)], [(70, 80, 90, 0), (100, 110, 120, 255)]]
NORMAL = [[(128, 0, 255, 255), (64, 200, 250, 255)], [(200, 30, 240, 255), (128, 255, 255, 255)]]
# NORMAL with green written as 255 - G (authored, not computed).
NORMAL_GREEN_DOWN = [[(128, 255, 255, 255), (64, 55, 250, 255)], [(200, 225, 240, 255), (128, 0, 255, 255)]]
COMPANION = [[(5, 99, 99, 255), (77, 99, 99, 255)], [(150, 99, 99, 255), (250, 99, 99, 255)]]
# NORMAL_GREEN_DOWN with alpha = COMPANION red (authored, not computed).
NORMAL_PACKED = [[(128, 255, 255, 5), (64, 55, 250, 77)], [(200, 225, 240, 150), (128, 0, 255, 250)]]
GLOW = [[(255, 0, 0, 255), (0, 255, 0, 255)], [(0, 0, 255, 255), (9, 9, 9, 255)]]
CUBE = [[(1, 2, 3, 255), (4, 5, 6, 255)], [(7, 8, 9, 255), (10, 11, 12, 255)]]
SOURCE_PIXELS = [BASE, NORMAL, COMPANION, GLOW, CUBE]
IDENTITY = {'red': 'Red', 'green': 'Green', 'blue': 'Blue', 'alpha': 'Alpha'}


def png(pixels):
    from PIL import Image
    with io.BytesIO() as stream:
        image = Image.new('RGBA', (2, 2))
        image.putdata([pixel for row in pixels for pixel in row])
        image.save(stream, format='PNG')
        return stream.getvalue()


def term(constant=0, scale=0, selector='Zero'):
    return {'constant': [constant] * 4, 'scale': [scale] * 4, 'input': selector}


def modulation():
    return {'sourceFactor': term(scale=1, selector='DestinationColor'), 'destinationFactor': term(),
            'operation': 'Add', 'clamp': False}


def binding(image, sampler=0):
    return {'imageIndex': image, 'samplerIndex': sampler, 'textureCoordinateSet': 0, 'transform': None,
            'effectiveTextureCoordinateSet': 0}


def layer(role, image, alpha='Alpha', sampler=0):
    swizzle = dict(IDENTITY, alpha=alpha)
    return {'role': role, 'binding': binding(image, sampler), 'swizzle': swizzle, 'colorOp': modulation(),
            'alphaOp': modulation(), 'resultScale': [1, 1, 1, 1], 'constant': [1, 1, 1, 1], 'clampResult': False}


def source_image(index, resolved=True):
    payload = png(SOURCE_PIXELS[index])
    return SimpleNamespace(
        name='source-%d' % index, display_transforms=[],
        source={'descriptor': {'colorSpace': 'Unknown'}}, origin='SourceReference',
        original={'container': 'png'} if resolved else None,
        writer_selected_payload=lambda payload=payload: ({'container': 'png', 'bytes': payload, 'sha256': 'synthetic'}, 'synthetic'))


def fixture(kind='same-image'):
    """One material. ``same-image``: BaseColor 0, Normal 1, Specular on image 1 (identity alpha), Glow 3,
    Environment 4; green Down, so the normal and specular bindings share one prepared PNG. ``packed``: the Specular
    layer samples its own image 2 through Red, so the prepared PNG carries the companion in alpha."""
    packed = kind == 'packed'
    layers = [layer('BaseColor', 0), layer('Normal', 1), layer('Specular', 2 if packed else 1, 'Red' if packed else 'Alpha'),
              layer('Glow', 3), layer('Environment', 4)]
    source = {'baseColor': [1, 1, 1, 1], 'unlit': False, 'lightingModel': 'BlinnPhong', 'layers': layers,
              'specularColor': [0, 0, 0], 'emissiveColor': [1, 1, 1], 'emissiveMultiplier': 1, 'specularFactor': None,
              'normalGreen': {'green': 'Down', 'provenance': 'Assumed'}, 'requiredPreparation': None}
    material = {'name': 'm', 'source': source, 'renderState': None, 'baseColor': [1, 1, 1, 1],
                'texture': binding(0), 'normalTexture': binding(1), 'specularTexture': None if packed else binding(1),
                'emissiveTexture': binding(3), 'normalGreen': source['normalGreen']}
    dump = SimpleNamespace(materials=[material], images=[source_image(i) for i in range(5)],
                           samplers=[{'wrapU': 'Repeat', 'wrapV': 'Repeat', 'minFilter': 'Automatic', 'magFilter': 'Automatic'}])
    outputs = [BASE, GLOW, NORMAL_PACKED if packed else NORMAL_GREEN_DOWN]
    glb = SimpleNamespace(json={
        'materials': [{'pbrMetallicRoughness': {'baseColorTexture': {'index': 0}}, 'normalTexture': {'index': 2},
                       'emissiveTexture': {'index': 1}, 'emissiveFactor': [1, 1, 1],
                       'extensions': {'KHR_materials_specular': {'specularColorFactor': [0, 0, 0],
                                                                 'specularTexture': {'index': 2}}}}],
        'textures': [{'source': 0, 'sampler': 0}, {'source': 1, 'sampler': 0}, {'source': 2, 'sampler': 0}],
        'images': [{'name': 'out-%d' % i} for i in range(3)], 'samplers': [{}]})
    glb.pixels = copy.deepcopy(outputs)
    glb.image_bytes = lambda index: (png(glb.pixels[index]), 'image/png')
    glb.texture_image = lambda index: (glb.json['textures'][index]['source'], glb.json['textures'][index].get('sampler'))
    return dump, glb, SimpleNamespace(material_map={0: 0})


def image_check(dump, glb, pairing):
    result = HopResult('B', 'multi-layer image program')
    hop_b.check_images(result, glb, dump, pairing)
    return result.checks[-1]


def program_rows(dump, pairing, rows):
    values = []
    return hop_b.material_program_rows_mismatch(rows, dump, pairing, values), values


def report_rows(dump, pairing):
    """The rows the fixture's writer would report, authored by hand for the same-image fixture."""
    def row(feature, outcome, code, description=''):
        return {'target': {'kind': 'Material', 'index': 0}, 'featureId': feature, 'outcome': outcome, 'reasonCode': code,
                'description': description}
    return [row('material/source/layers/0', 'Converted', 'material.layer-projected'),
            row('material/source/layers/1', 'Converted', 'material.layer-projected'),
            row('material/source/layers/2', 'Converted', 'material.layer-projected'),
            row('material/source/layers/3', 'Converted', 'material.layer-projected'),
            row('material/source/layers/4', 'Degraded', 'material.environment-unrepresented',
                "Source layers/4 samples image 4 'source-4' (cube map). Core glTF has no per-material environment reflection."),
            row('material/transfer/base-color', 'Degraded', 'material.texture-transfer-unknown'),
            row('material/transfer/normal', 'Degraded', 'material.texture-transfer-unknown'),
            row('material/transfer/emissive', 'Degraded', 'material.texture-transfer-unknown'),
            row('normal-map/green', 'Converted', 'normal-map.green-inverted'),
            row('render-state/depth', 'Degraded', 'material.depth-unrepresented')]


class MultiLayerImageTests(unittest.TestCase):
    def assert_failed(self, check, kind=None, where=None):
        self.assertFalse(check.passed)
        self.assertTrue(check.mismatches)
        if kind is not None:
            self.assertEqual(kind, check.mismatches[0].kind)
        if where is not None:
            self.assertIn(where, check.mismatches[0].where)

    def test_same_image_program_compares_every_binding_from_the_layers(self):
        dump, glb, pairing = fixture()
        check = image_check(dump, glb, pairing)
        self.assertTrue(check.passed, check.mismatches and check.mismatches[0].to_dict())
        self.assertEqual(4, check.data['bindingsCompared'])
        self.assertEqual(0, check.data['maxDifference'])
        program = check.data['qualifiedSourcePrograms'][0]
        self.assertEqual(['BaseColor', 'Normal', 'Specular', 'Glow', 'Environment'], program['roles'])
        self.assertEqual([[4, 'Environment', 'material.environment-unrepresented']], program['unrepresented'])

    def test_swapped_normal_and_base_bindings_fail(self):
        dump, glb, pairing = fixture()
        material = glb.json['materials'][0]
        material['normalTexture']['index'], material['pbrMetallicRoughness']['baseColorTexture']['index'] = 0, 2
        self.assert_failed(image_check(dump, glb, pairing), 'pixels', 'materials/0/base-color')

    def test_green_inversion_is_required(self):
        dump, glb, pairing = fixture()
        glb.pixels[2] = copy.deepcopy(NORMAL)
        self.assert_failed(image_check(dump, glb, pairing), 'pixels', 'materials/0/normal')

    def test_specular_on_the_normal_image_must_share_the_prepared_png(self):
        dump, glb, pairing = fixture()
        glb.json['images'].append({'name': 'copy'})
        glb.pixels.append(copy.deepcopy(NORMAL_GREEN_DOWN))
        glb.json['textures'].append({'source': 3, 'sampler': 0})
        glb.json['materials'][0]['extensions']['KHR_materials_specular']['specularTexture'] = {'index': 3}
        self.assert_failed(image_check(dump, glb, pairing), 'image-identity')

    def test_packed_companion_alpha_and_binding(self):
        dump, glb, pairing = fixture('packed')
        check = image_check(dump, glb, pairing)
        self.assertTrue(check.passed, check.mismatches and check.mismatches[0].to_dict())
        self.assertEqual([2, 'Red'], check.data['qualifiedSourcePrograms'][0]['packedCompanion'])
        glb.pixels[2] = copy.deepcopy(NORMAL_GREEN_DOWN)
        self.assert_failed(image_check(dump, glb, pairing), 'pixels', 'materials/0/normal')

    def test_packed_specular_bound_to_the_raw_companion_fails(self):
        dump, glb, pairing = fixture('packed')
        glb.json['images'].append({'name': 'companion'})
        glb.pixels.append(copy.deepcopy(COMPANION))
        glb.json['textures'].append({'source': 3, 'sampler': 0})
        glb.json['materials'][0]['extensions']['KHR_materials_specular']['specularTexture'] = {'index': 3}
        self.assert_failed(image_check(dump, glb, pairing), 'binding', 'materials/0/specular')

    def test_packed_decision_comes_from_the_source_not_the_glb(self):
        dump, glb, pairing = fixture('packed')
        # The same GLB, but the source Specular layer now selects Alpha: the writer would bind the companion image
        # itself and keep the normal's own alpha, so the packed GLB must fail.
        dump.materials[0]['source']['layers'][2]['swizzle']['alpha'] = 'Alpha'
        self.assert_failed(image_check(dump, glb, pairing), 'pixels', 'materials/0/normal')

    def test_glow_binds_emissive_and_cannot_move_to_base_color(self):
        dump, glb, pairing = fixture()
        material = glb.json['materials'][0]
        material['pbrMetallicRoughness']['baseColorTexture'] = material.pop('emissiveTexture')
        self.assert_failed(image_check(dump, glb, pairing), 'pixels', 'materials/0/base-color')
        dump, glb, pairing = fixture()
        del glb.json['materials'][0]['emissiveTexture']
        self.assert_failed(image_check(dump, glb, pairing), 'binding', 'materials/0/emissive')

    def test_environment_image_bound_as_emissive_fails(self):
        dump, glb, pairing = fixture()
        dump.materials[0]['source']['layers'][3]['role'] = 'EnvironmentMask'
        dump.materials[0]['emissiveTexture'] = None
        glb.pixels[1] = copy.deepcopy(CUBE)
        self.assert_failed(image_check(dump, glb, pairing), 'binding', 'materials/0/emissive')
        del glb.json['materials'][0]['emissiveTexture']
        glb.json['images'].pop(1)
        glb.pixels.pop(1)
        glb.json['textures'] = [{'source': 0, 'sampler': 0}, {'source': 1, 'sampler': 0}, {'source': 1, 'sampler': 0}]
        self.assertTrue(image_check(dump, glb, pairing).passed)

    def test_unbound_embedded_image_fails(self):
        dump, glb, pairing = fixture()
        glb.json['images'].append({'name': 'environment cube'})
        glb.pixels.append(copy.deepcopy(CUBE))
        self.assert_failed(image_check(dump, glb, pairing), 'membership')

    def test_source_layers_win_over_the_summary(self):
        dump, glb, pairing = fixture()
        dump.materials[0]['normalTexture'] = binding(0)
        dump.materials[0]['emissiveTexture'] = None
        self.assertTrue(image_check(dump, glb, pairing).passed)
        dump, glb, pairing = fixture()
        dump.materials[0]['source']['layers'][1]['binding'] = binding(0)
        self.assert_failed(image_check(dump, glb, pairing), None, 'materials/0/normal')

    def test_unresolved_normal_image_is_omitted_with_its_specular_binding(self):
        dump, glb, pairing = fixture()
        dump.images[1] = source_image(1, resolved=False)
        self.assert_failed(image_check(dump, glb, pairing), 'binding', 'materials/0/normal')
        material = glb.json['materials'][0]
        del material['normalTexture']
        del material['extensions']['KHR_materials_specular']['specularTexture']
        glb.json['images'].pop(2)
        glb.pixels.pop(2)
        glb.json['textures'].pop(2)
        check = image_check(dump, glb, pairing)
        self.assertTrue(check.passed, check.mismatches and check.mismatches[0].to_dict())
        self.assertEqual([1], check.data['qualifiedSourcePrograms'][0]['omittedImages'])

    def test_unresolved_packed_companion_is_omitted_and_the_normal_map_unpacked(self):
        # Owner ruling D-2: the writer omits the missing companion (Dropped) and writes the normal map alone, so the
        # packed PNG (alpha = the companion's red) fails and the unpacked green-down normal passes.
        dump, glb, pairing = fixture('packed')
        dump.images[2] = source_image(2, resolved=False)
        self.assert_failed(image_check(dump, glb, pairing), 'pixels', 'materials/0/normal')
        del glb.json['materials'][0]['extensions']['KHR_materials_specular']['specularTexture']
        glb.pixels[2] = copy.deepcopy(NORMAL_GREEN_DOWN)
        check = image_check(dump, glb, pairing)
        self.assertTrue(check.passed, check.mismatches and check.mismatches[0].to_dict())
        program = check.data['qualifiedSourcePrograms'][0]
        self.assertIsNone(program['packedCompanion'])
        self.assertEqual(2, program['packedCompanionNotPacked'])
        self.assertEqual([2], program['omittedImages'])
        self.assertEqual([], program['omittedOrphanedCompanion'])

    def test_packed_companion_without_its_normal_image_is_omitted_with_its_carrier(self):
        # Owner ruling D-2: the normal image is missing, so the existing companion has no carrier and the writer omits
        # both bindings. The packed GLB fails on its normal binding, binding the raw companion directly fails on the
        # specular binding, and the GLB with neither passes.
        dump, glb, pairing = fixture('packed')
        dump.images[1] = source_image(1, resolved=False)
        self.assert_failed(image_check(dump, glb, pairing), 'binding', 'materials/0/normal')
        material = glb.json['materials'][0]
        del material['normalTexture']
        glb.json['images'].append({'name': 'companion'})
        glb.pixels.append(copy.deepcopy(COMPANION))
        glb.json['textures'].append({'source': 3, 'sampler': 0})
        material['extensions']['KHR_materials_specular']['specularTexture'] = {'index': 3}
        self.assert_failed(image_check(dump, glb, pairing), 'binding', 'materials/0/specular')
        del material['extensions']['KHR_materials_specular']['specularTexture']
        del glb.json['images'][2:]
        del glb.pixels[2:]
        del glb.json['textures'][2:]
        check = image_check(dump, glb, pairing)
        self.assertTrue(check.passed, check.mismatches and check.mismatches[0].to_dict())
        program = check.data['qualifiedSourcePrograms'][0]
        self.assertIsNone(program['packedCompanion'])
        self.assertEqual(2, program['packedCompanionNotPacked'])
        self.assertEqual([1], program['omittedImages'])
        self.assertEqual(['specular'], program['omittedOrphanedCompanion'])
        self.assertFalse(program['normalPrepared'])

    def test_orphaned_companion_rows_name_the_companion(self):
        dump, glb, pairing = fixture('packed')
        dump.images[1] = source_image(1, resolved=False)

        def row(feature, outcome, code, description=''):
            return {'target': {'kind': 'Material', 'index': 0}, 'featureId': feature, 'outcome': outcome,
                    'reasonCode': code, 'description': description}
        rows = [row('material/source/layers/0', 'Converted', 'material.layer-projected'),
                row('material/source/layers/1', 'Dropped', 'material.unresolved-layer-omitted',
                    "This single role samples image 1 'source-1' (unresolved content)."),
                row('material/source/layers/2', 'Dropped', 'material.companion-layer-omitted',
                    "This single role samples image 2 'source-2' (original SHA-256 x)."),
                row('material/source/layers/3', 'Converted', 'material.layer-projected'),
                row('material/source/layers/4', 'Degraded', 'material.environment-unrepresented',
                    "Source layers/4 samples image 4 'source-4' (cube map). Core glTF has no per-material environment reflection."),
                row('material/bindings/normal', 'Dropped', 'material.unresolved-image-omitted',
                    "The normal binding samples image 1 'source-1' (unresolved content)."),
                row('material/bindings/specular', 'Dropped', 'material.companion-carrier-unresolved',
                    "The specular binding samples image 2 'source-2' (original SHA-256 x). Its declared scalar channel "
                    "reaches the output only through the alpha of normal image 1 'source-1' (unresolved content)."),
                row('material/transfer/base-color', 'Degraded', 'material.texture-transfer-unknown'),
                row('material/transfer/emissive', 'Degraded', 'material.texture-transfer-unknown'),
                row('render-state/depth', 'Degraded', 'material.depth-unrepresented')]
        mismatch, values = program_rows(dump, pairing, rows)
        self.assertIsNone(mismatch, mismatch and mismatch.to_dict())
        self.assertTrue(values[0]['present'])
        # The old refusal's world, and an unresolved-image code on the existing companion, are both rejected.
        refused = [entry for entry in rows if not entry['featureId'].startswith('material/bindings/specular')]
        self.assertEqual('set', program_rows(dump, pairing, refused)[0].kind)
        recoded = copy.deepcopy(rows)
        recoded[6]['reasonCode'] = 'material.unresolved-image-omitted'
        self.assertEqual('set', program_rows(dump, pairing, recoded)[0].kind)
        renamed = copy.deepcopy(rows)
        renamed[6]['description'] = renamed[6]['description'].replace('samples image 2 ', 'samples image 1 ')
        self.assertEqual('value', program_rows(dump, pairing, renamed)[0].kind)
        packed_world = copy.deepcopy(rows)
        packed_world[2]['outcome'], packed_world[2]['reasonCode'] = 'Converted', 'material.scalar-channel-routed'
        self.assertEqual('set', program_rows(dump, pairing, packed_world)[0].kind)

    def test_programs_the_writer_refuses_or_the_oracle_cannot_qualify_stay_failed(self):
        for mutation in ('repeatedNormal', 'lightMap', 'normalTint', 'normalClamp', 'specularRgbSwizzle', 'glowSwizzle',
                         'packedSampling', 'hdrGlow', 'normalEquation', 'blendRoute', 'strayReference'):
            with self.subTest(mutation=mutation):
                dump, glb, pairing = fixture('packed' if mutation == 'packedSampling' else 'same-image')
                material = dump.materials[0]
                layers = material['source']['layers']
                if mutation == 'repeatedNormal':
                    layers.append(layer('Normal', 2))
                elif mutation == 'lightMap':
                    layers.append(layer('LightMap', 2))
                elif mutation == 'normalTint':
                    layers[1]['constant'] = [0.5, 0.5, 0.5, 1]
                elif mutation == 'normalClamp':
                    layers[1]['colorOp']['clamp'] = True
                elif mutation == 'specularRgbSwizzle':
                    layers[2]['swizzle']['red'] = 'Green'
                elif mutation == 'glowSwizzle':
                    layers[3]['swizzle']['alpha'] = 'Red'
                elif mutation == 'packedSampling':
                    dump.samplers.append(dict(dump.samplers[0]))
                    layers[2]['binding']['samplerIndex'] = 1
                elif mutation == 'hdrGlow':
                    material['source']['emissiveColor'] = [2, 1, 1]
                elif mutation == 'normalEquation':
                    layers[1]['colorOp']['destinationFactor'] = term(constant=1)
                elif mutation == 'blendRoute':
                    additive = {'sourceFactor': term(scale=1, selector='SourceAlpha'), 'destinationFactor': term(constant=1),
                                'operation': 'Add', 'clamp': True}
                    material['renderState'] = {'blend': {'enabled': True, 'colorEquation': additive,
                                                         'alphaEquation': copy.deepcopy(additive)}, 'alphaTest': {'enabled': False}}
                else:
                    material['source']['extraProgram'] = {'binding': binding(2)}
                self.assert_failed(image_check(dump, glb, pairing), 'unsupported-verification')

    def test_image_program_rows_are_derived_from_the_source(self):
        dump, glb, pairing = fixture()
        rows = report_rows(dump, pairing)
        mismatch, values = program_rows(dump, pairing, rows)
        self.assertIsNone(mismatch, mismatch and mismatch.to_dict())
        self.assertTrue(values[0]['present'])
        without = [row for row in rows if row['reasonCode'] != 'material.environment-unrepresented']
        mismatch, _ = program_rows(dump, pairing, without)
        self.assertEqual('fidelity/material/0/image-program', mismatch.where)
        renamed = copy.deepcopy(rows)
        renamed[4]['description'] = renamed[4]['description'].replace('image 4 ', 'image 3 ')
        mismatch, _ = program_rows(dump, pairing, renamed)
        self.assertEqual('value', mismatch.kind)
        demoted = copy.deepcopy(rows)
        demoted[4]['outcome'] = 'Dropped'
        self.assertIsNotNone(program_rows(dump, pairing, demoted)[0])
        packed = copy.deepcopy(rows) + [{'target': {'kind': 'Material', 'index': 0}, 'featureId': 'normal-map/specular-alpha',
                                         'outcome': 'Converted', 'reasonCode': 'normal-map.scalar-packed'}]
        self.assertIsNotNone(program_rows(dump, pairing, packed)[0])

    def test_packed_rows_name_the_routed_layer_and_the_packing(self):
        dump, glb, pairing = fixture('packed')
        rows = report_rows(dump, pairing)
        rows[2]['reasonCode'] = 'material.scalar-channel-routed'
        self.assertIsNotNone(program_rows(dump, pairing, rows)[0])  # the packing row is missing
        rows.append({'target': {'kind': 'Material', 'index': 0}, 'featureId': 'normal-map/specular-alpha',
                     'outcome': 'Converted', 'reasonCode': 'normal-map.scalar-packed'})
        mismatch, _ = program_rows(dump, pairing, rows)
        self.assertIsNone(mismatch, mismatch and mismatch.to_dict())

    def test_specular_and_emissive_factors_are_projected_from_the_layers(self):
        dump, glb, pairing = fixture()
        plan, reason = hop_b.image_material_plan(dump.materials[0])
        self.assertIsNone(reason)
        gmat = glb.json['materials'][0]
        self.assertIsNone(hop_b.source_program_factor_mismatch(gmat, plan, dump, 'm'))
        dump.materials[0]['source']['layers'][3]['constant'] = [0.5, 0.5, 0.5, 1]
        plan, _ = hop_b.image_material_plan(dump.materials[0])
        self.assertEqual('value', hop_b.source_program_factor_mismatch(gmat, plan, dump, 'm').kind)
        gmat['emissiveFactor'] = [0.5, 0.5, 0.5]
        self.assertIsNone(hop_b.source_program_factor_mismatch(gmat, plan, dump, 'm'))
        dump.materials[0]['source']['specularFactor'] = 0.25
        plan, _ = hop_b.image_material_plan(dump.materials[0])
        self.assertEqual('value', hop_b.source_program_factor_mismatch(gmat, plan, dump, 'm').kind)


if __name__ == '__main__':
    unittest.main()

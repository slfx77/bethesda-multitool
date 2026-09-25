# SPDX-License-Identifier: 0BSD
"""The fake Blender's analytic renderer for the hop-F probes; FOR THE SELF-CHECK ONLY.

It stands in for ``inside_blender/probe_render.py`` inside ``fake_blender.py``: it reads the package the fake .blend was
imported from and returns what a render would sample, using the REAL importer's constant-folding graph helpers
(``_material_blend``, ``_poly_rgb``, ``_max_rgb``, ``_clamp_rgb``, ``_vertex_color_key``, loaded under ``fake_bpy``) so
the comparator is checked against the importer's own blend algebra rather than against ``import_rules``.

Scenario switches (see ``fake_blender``): ``renderModel`` ``linear`` (default: Blender composites E + clamp(T) * Cd in
scene-linear space, which is what the importer's Transparent BSDF plus Emission draws) or ``display`` (an ideal
Gamebryo framebuffer: sf * Cs + df * Cd on display-encoded values); ``flipDdsOnLoad`` (DDS rows arrive upside down).
"""

import io
import json
import math
import os
import sys
import zipfile

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

IMPORT_MODEL = os.path.normpath(os.path.join(HERE, '..', '..', '..', '..', 'shared', 'Multitool.Shared', 'src',
                                             'Slfx77.Multitool.Media.Blender', 'Python', 'import_model.py'))
_IMPORTER = None


def importer():
    global _IMPORTER
    if _IMPORTER is None:
        import fake_bpy
        fake_bpy.install()
        _IMPORTER = fake_bpy.load_module(IMPORT_MODEL, 'import_model_for_fake_render')
    return _IMPORTER


def decode(x):
    x = max(float(x), 0.0)
    return x / 12.92 if x < 0.04045 else ((x + 0.055) / 1.055) ** 2.4


def encode(x):
    x = min(max(float(x), 0.0), 1.0)
    return 12.92 * x if x < 0.0031308 else 1.055 * x ** (1.0 / 2.4) - 0.055


class PackageView:
    def __init__(self, path):
        self.zip = zipfile.ZipFile(path)
        self.manifest = json.loads(self.zip.read('manifest.json').decode('utf-8'))
        self._images = {}

    def primitive(self, mesh_index):
        return self.manifest['meshes'][mesh_index]['primitives'][0]

    def material(self, mesh_index):
        return self.manifest['materials'][int(self.primitive(mesh_index)['material'])]

    def stream(self, manifest, components):
        return np.frombuffer(self.zip.read(manifest['path']), dtype='<f4').reshape(-1, components)

    def image_topdown(self, index, flip_dds):
        """RGBA8 (H, W, 4), rows top to bottom as Blender would see them (DDS flipped when the scenario says so)."""
        key = (index, flip_dds)
        if key not in self._images:
            from dds_decode import decode as decode_dds
            from PIL import Image
            entry = self.manifest['images'][index]
            data = self.zip.read(entry['path'])
            if data[:4] == b'DDS ':
                rgba, _ = decode_dds(data)
                if flip_dds:
                    rgba = rgba[::-1]
            else:
                rgba = np.asarray(Image.open(io.BytesIO(data)).convert('RGBA'), dtype=np.uint8)
            self._images[key] = np.ascontiguousarray(rgba)
        return self._images[key]

    def base_image(self, mesh_index):
        layers = (self.material(mesh_index).get('source') or {}).get('layers') or []
        return int(layers[0]['binding']['image'])


def _term(term, s_rgb, s_a):
    constant, scale, selector = term.get('constant') or [0] * 4, term.get('scale') or [0] * 4, term.get('input') or 'Zero'
    source = {'Zero': [0.0, 0.0, 0.0], 'SourceColor': list(s_rgb), 'SourceAlpha': [s_a] * 3}[selector]
    return [constant[c] + scale[c] * source[c] for c in range(3)]


def blend_sample(view, cell, background_linear, config):
    module = importer()
    mesh = cell['mesh']
    material = view.material(mesh)
    texel = view.image_topdown(view.base_image(mesh), False)[cell['texel'][1], cell['texel'][0]]
    s_display = [texel[c] / 255.0 for c in range(3)]
    s_a = texel[3] / 255.0
    if config.get('renderModel') == 'display':
        equation = material['renderState']['blend']['colorEquation']
        cd_display = [b / 255.0 for b in cell['backgroundBytes']]
        sf = _term(equation['sourceFactor'], s_display, s_a)
        df = _term(equation['destinationFactor'], s_display, s_a)
        out = [min(1.0, max(0.0, s_display[c] * sf[c] + cd_display[c] * df[c])) for c in range(3)]
        return [decode(v) for v in out]
    emission_terms, transmission_terms, _record = module._material_blend(material)
    s_linear = tuple(decode(v) for v in s_display)
    e = module._max_rgb(None, module._poly_rgb(None, emission_terms[:3], s_linear, s_a), (0.0, 0.0, 0.0))
    t = module._clamp_rgb(None, module._poly_rgb(None, transmission_terms[:3], s_linear, s_a))
    return [e[c] + t[c] * background_linear[c] for c in range(3)]


def ramp_sample(view, cell):
    module = importer()
    mesh = cell['mesh']
    primitive = view.primitive(mesh)
    texel = view.image_topdown(view.base_image(mesh), False)[cell['texel'][1], cell['texel'][0]]
    colors = view.stream(primitive['color'], 4)
    raw = [float(v) for v in colors[cell['vertex'], :3]]
    domain, storage = module._vertex_color_key(primitive)
    if storage == 'byte':
        raw = [round(v * 255.0) / 255.0 for v in raw]
    tex_display = [texel[c] / 255.0 for c in range(3)]
    if domain == 'gamma':
        return [decode(tex_display[c] * raw[c]) for c in range(3)]
    return [decode(tex_display[c]) * raw[c] for c in range(3)]


def orientation_sample(view, cell, config):
    mesh = cell['mesh']
    image = view.image_topdown(view.base_image(mesh), bool(config.get('flipDdsOnLoad')))
    texel = image[cell['texel'][1], cell['texel'][0]]
    return [decode(texel[c] / 255.0) for c in range(3)]


def render(package_path, spec, config):
    view = PackageView(package_path)
    backgrounds = {int(b['id'][2:]): b['linear'] for b in spec.get('background') or []}
    samples = []
    for sample in spec.get('samples') or []:
        cell = spec['cells'][sample['id']]
        if spec['probe'] == 'blend-pairs':
            rgb = blend_sample(view, cell, backgrounds[cell['column']], config)
        elif spec['probe'] == 'color-ramp':
            rgb = ramp_sample(view, cell)
        else:
            rgb = orientation_sample(view, cell, config)
        samples.append({'id': sample['id'], 'pixel': sample['pixel'], 'linear': [float(np.float32(v)) for v in rgb] + [1.0],
                        'spread': 0.0})
    result = {'schema': 'gate1a-blender-probe/1', 'probe': spec['probe'], 'samples': samples, 'errors': [],
              'engine': (spec.get('render') or {}).get('engine'), 'exr': None, 'png': None,
              'settings': {'fake': True, 'renderModel': config.get('renderModel', 'linear'),
                           'flipDdsOnLoad': bool(config.get('flipDdsOnLoad'))}}
    if spec.get('imagePixels'):
        images = []
        for index, entry in enumerate(view.manifest['images']):
            topdown = view.image_topdown(index, bool(config.get('flipDdsOnLoad')))
            bottom_up = topdown[::-1].astype(np.float32) / np.float32(255.0)
            images.append({'index': index, 'name': entry['name'], 'size': [int(topdown.shape[1]), int(topdown.shape[0])],
                           'channels': 4, 'colorspace': 'sRGB', 'is_float': False,
                           'file_format': 'DDS' if entry['container'] == 'dds' else 'PNG',
                           'pixels': [float(v) for v in bottom_up.reshape(-1)]})
        result['images'] = images
    return result

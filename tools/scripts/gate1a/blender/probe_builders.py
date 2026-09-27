# SPDX-License-Identifier: 0BSD
"""Synthetic inputs for the Blender hops: Blender packages (v2), GLBs, PNG and DDS images, and the render layouts.

Everything is written from bytes here; no writer code runs. The package layout follows what the Shared package writer
emits (``manifest.json`` first, ``streams/mesh_MMMM_prim_PPPP.<name>.bin`` little-endian tuples, ``images/<sha256>.<ext>``
stored uncompressed; the member names ``import_model.py`` documents in its docstring and reads, cross-checked against a
real corpus manifest). The material blocks mirror what the NIF reader emits for a NIF material (a source declaration with
an ordered BaseColor layer and a render state whose blend factors use ``NifModelRenderStateMapping.BlendFactor``'s
terms), so the Blender probes run the same importer branches a corpus package takes.

Probe sets:
* ``build_d_synthetic`` (hop D): a package covering reversed winding, a degenerate triangle, eight-bit and float colors,
  two UV sets, tangents, welded n-gons with every attribute domain, an unrepresentable attribute, relative and
  absolute morphs, a flat-shaded primitive, a multi-primitive node and a BC1 DDS plus a PNG image.
* ``build_blend_probe`` (hop F): the 11 FNV blend pairs as unlit textured cells over emission background columns, each
  through three copies of the source texture (a PNG, an uncompressed BGRA8 DDS and a solid-block BC3 DDS), plus unlit
  OPAQUE cells that sample every source texel (alpha below 255 included) through each copy: the texel-rule cells.
* ``build_ramp_probe`` (hop F): the asymmetric ramp texture times per-row vertex colors, eight-bit and float storage.
* ``build_orientation_probe`` (hop F): one asymmetric pattern as a PNG, an uncompressed DDS and a BC1 DDS.
* ``build_transmission_glb`` (hop F) and ``build_custom_attribute_glb`` (the hop B' control).
"""

import hashlib
import io
import json
import os
import struct
import sys
import zipfile

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

from hop_b import rebuild_glb  # noqa: E402
import import_rules as rules  # noqa: E402

IDENTITY16 = [1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0]

# --------------------------------------------------------------------------------------------------------------------
# Images
# --------------------------------------------------------------------------------------------------------------------


def png_bytes(rgba):
    """An RGBA8 PNG of ``rgba`` (H, W, 4) uint8, rows top to bottom (Pillow, no ancillary chunks)."""
    from PIL import Image
    buffer = io.BytesIO()
    Image.fromarray(np.ascontiguousarray(rgba, dtype=np.uint8), 'RGBA').save(buffer, format='PNG', optimize=False)
    return buffer.getvalue()


def _dds_header(width, height, flags, pitch_or_size, pf_flags, fourcc, bit_count, masks):
    header = struct.pack('<4s7I', b'DDS ', 124, flags, height, width, pitch_or_size, 0, 0)
    header += b'\0' * 44  # dwReserved1[11]
    header += struct.pack('<2I4s5I', 32, pf_flags, fourcc, bit_count, *masks)
    header += struct.pack('<5I', 0x1000, 0, 0, 0, 0)  # DDSCAPS_TEXTURE, caps2..4, reserved2
    return header


def dds_bgra8_bytes(rgba):
    """An uncompressed 32-bit DDS (DDPF_RGB | DDPF_ALPHAPIXELS, A8R8G8B8 masks), rows stored top to bottom."""
    rgba = np.ascontiguousarray(rgba, dtype=np.uint8)
    height, width = rgba.shape[:2]
    header = _dds_header(width, height, 0x1 | 0x2 | 0x4 | 0x8 | 0x1000, width * 4, 0x41, b'\0\0\0\0', 32,
                         (0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000))
    bgra = rgba[:, :, [2, 1, 0, 3]]
    return header + bgra.tobytes()


def rgb565(r, g, b):
    return ((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3)


def rgb565_exact(rgb):
    """The nearest color whose every channel is exactly representable in RGB565 under BOTH common 5/6/5-bit expansions,
    bit replication and round(q * 255 / (2^bits - 1)), ties to the lower level. Decoders differ here: Blender 5.1's BC3
    decode missed the bit-replicated expectation by one 8-bit step on 4 of the 32 five-bit levels (hop F 2026-09-27,
    texel rule worst 1.0/255, amplified to 1.82/255 by the SRC_COLOR pairs), which measures the decoder's rounding, not
    the blend. Only levels both expansions agree on (28 of 32 five-bit, 54 of 64 six-bit) are used."""
    def nearest(value, bits):
        top = (1 << bits) - 1
        levels = [(q << (8 - bits)) | (q >> (2 * bits - 8)) for q in range(1 << bits)
                  if ((q << (8 - bits)) | (q >> (2 * bits - 8))) == int(q * 255 / top + 0.5)]
        return min(levels, key=lambda level: (abs(level - int(value)), level))
    return (nearest(rgb[0], 5), nearest(rgb[1], 6), nearest(rgb[2], 5))


def _solid_blocks(rgba, label, require_opaque):
    """(width, height, [(rgb565 value, alpha byte)] in block order) of an image of solid 4x4 blocks whose colors are
    exactly representable in RGB565; refuses anything else, so a probe never depends on a decoder's interpolation."""
    height, width = rgba.shape[:2]
    if width % 4 or height % 4:
        raise ValueError('%s probe images must be a whole number of 4x4 blocks' % label)
    out = []
    for by in range(height // 4):
        for bx in range(width // 4):
            block = rgba[by * 4:by * 4 + 4, bx * 4:bx * 4 + 4].reshape(-1, 4)
            if not (block == block[0]).all() or (require_opaque and block[0, 3] != 255):
                raise ValueError('%s probe block (%d, %d) is not one %scolor' % (label, bx, by, 'opaque ' if require_opaque else ''))
            r, g, b = (int(v) for v in block[0, :3])
            value = rgb565(r, g, b)
            expanded = ((value >> 11) << 3 | (value >> 11) >> 2, ((value >> 5) & 63) << 2 | ((value >> 5) & 63) >> 4,
                        (value & 31) << 3 | (value & 31) >> 2)
            if expanded != (r, g, b):
                raise ValueError('color %s is not exactly representable in RGB565' % ((r, g, b),))
            out.append((value, int(block[0, 3])))
    return width, height, out


def dds_bc1_bytes(rgba):
    """A DXT1 DDS of an image made of solid 4x4 blocks whose colors are exactly representable in RGB565 with alpha
    255: each block stores color0 == color1 and every selector 0, so any decoder returns the color exactly."""
    width, height, blocks = _solid_blocks(np.ascontiguousarray(rgba, dtype=np.uint8), 'BC1', True)
    data = b''.join(struct.pack('<HHI', value, value, 0) for value, _alpha in blocks)
    header = _dds_header(width, height, 0x1 | 0x2 | 0x4 | 0x1000 | 0x80000, len(data), 0x4, b'DXT1', 0, (0, 0, 0, 0))
    return header + data


def dds_bc3_bytes(rgba):
    """A DXT5 DDS of an image made of solid 4x4 blocks whose colors are exactly representable in RGB565, with ANY 8-bit
    alpha. Each alpha block stores alpha0 == alpha1 == the block's alpha with every 3-bit selector 0 (selector 0 is
    alpha0 in both the eight- and six-value modes), and each color block color0 == color1 with every selector 0 (BC3
    color blocks are always four-color), so any decoder, including a GPU that samples the blocks directly, returns the
    color and alpha bytes exactly."""
    width, height, blocks = _solid_blocks(np.ascontiguousarray(rgba, dtype=np.uint8), 'BC3', False)
    data = b''.join(struct.pack('<BB6x', alpha, alpha) + struct.pack('<HHI', value, value, 0) for value, alpha in blocks)
    header = _dds_header(width, height, 0x1 | 0x2 | 0x4 | 0x1000 | 0x80000, len(data), 0x4, b'DXT5', 0, (0, 0, 0, 0))
    return header + data


# --------------------------------------------------------------------------------------------------------------------
# Packages
# --------------------------------------------------------------------------------------------------------------------

MODULATE = {'sourceFactor': {'constant': [0, 0, 0, 0], 'scale': [1, 1, 1, 1], 'input': 'DestinationColor'},
            'destinationFactor': {'constant': [0, 0, 0, 0], 'scale': [0, 0, 0, 0], 'input': 'Zero'},
            'operation': 'Add', 'clamp': False}

# NifModelRenderStateMapping.BlendFactor (BMT Core/Modeling/Nif/NifModelRenderStateMapping.cs lines 19-35).
NIF_FACTORS = {
    'ONE': {'constant': [1, 1, 1, 1], 'scale': [0, 0, 0, 0], 'input': 'Zero'},
    'ZERO': {'constant': [0, 0, 0, 0], 'scale': [0, 0, 0, 0], 'input': 'Zero'},
    'SRC_COLOR': {'constant': [0, 0, 0, 0], 'scale': [1, 1, 1, 1], 'input': 'SourceColor'},
    'INV_SRC_COLOR': {'constant': [1, 1, 1, 1], 'scale': [-1, -1, -1, -1], 'input': 'SourceColor'},
    'SRC_ALPHA': {'constant': [0, 0, 0, 0], 'scale': [1, 1, 1, 1], 'input': 'SourceAlpha'},
    'INV_SRC_ALPHA': {'constant': [1, 1, 1, 1], 'scale': [-1, -1, -1, -1], 'input': 'SourceAlpha'},
}

# The 11 blend pairs measured in 20,542 loose FNV NIFs (design section 6.2), with their file counts.
BLEND_PAIRS = [('SRC_ALPHA', 'INV_SRC_ALPHA', 3325), ('SRC_ALPHA', 'ONE', 807), ('ZERO', 'SRC_COLOR', 726),
               ('ONE', 'ONE', 227), ('ONE', 'ZERO', 12), ('SRC_COLOR', 'ONE', 9), ('ZERO', 'INV_SRC_ALPHA', 3),
               ('SRC_COLOR', 'SRC_COLOR', 3), ('SRC_ALPHA', 'SRC_COLOR', 1), ('SRC_COLOR', 'ZERO', 1), ('ZERO', 'ZERO', 1)]


def blend_state(source_factor, destination_factor, enabled=True):
    """The render-state blend block the NIF reader writes: the same factors on the color and alpha equations."""
    equation = {'sourceFactor': NIF_FACTORS[source_factor], 'destinationFactor': NIF_FACTORS[destination_factor],
                'operation': 'Add', 'clamp': True}
    return {'colorEquation': json.loads(json.dumps(equation)), 'alphaEquation': json.loads(json.dumps(equation)),
            'enabled': enabled}


def binding(image_index, sampler=0, uv_set=0):
    return {'image': image_index, 'sampler': sampler, 'textureCoordinateSet': uv_set, 'effectiveTextureCoordinateSet': uv_set}


def layered_material(name, image_index, unlit=True, blend=None, cull=None, double_sided=True, sampler=0):
    """A NIF-shaped material: portable summary, a source declaration with one BaseColor layer, and a render state."""
    layer = {'role': 'BaseColor', 'binding': binding(image_index, sampler), 'swizzle': ['Red', 'Green', 'Blue', 'Alpha'],
             'colorOp': MODULATE, 'alphaOp': MODULATE, 'resultScale': [1, 1, 1, 1], 'constant': [1, 1, 1, 1],
             'clampResult': False}
    state = {'blend': blend if blend is not None else blend_state('SRC_ALPHA', 'INV_SRC_ALPHA', enabled=False),
             'alphaTest': {'compare': 'Greater', 'reference': 0, 'rawReference': 0, 'enabled': False},
             'depth': {'test': True, 'write': True, 'compare': 'LessEqual', 'constantBias': 0, 'slopeBias': 0},
             'drawOrder': {'priority': 0, 'sort': 'BackToFront'},
             'vertexColorUse': {'source': 'AmbientDiffuse', 'lighting': 'EmissiveAmbientDiffuse',
                                'neutralScale': [1, 1, 1, 1], 'useAlphaForOpacity': True}}
    if cull is not None:
        state['cull'] = cull
    blended = blend is not None and blend.get('enabled', True)
    return {'name': name, 'baseColor': [1, 1, 1, 1], 'texture': binding(image_index, sampler),
            'alphaMode': 'Blend' if blended else 'Opaque', 'alphaCutoff': 0.5, 'doubleSided': double_sided,
            'unlit': unlit, 'lightingModel': 'MetallicRoughness', 'normalScale': 1, 'metallicFactor': 0,
            'roughnessFactor': 1, 'indexOfRefraction': 1.5, 'specularFactor': 1, 'specularColorFactor': [0, 0, 0],
            'occlusionStrength': 1, 'emissiveFactor': [0, 0, 0], 'emissiveStrength': 1,
            'source': {'baseColor': [1, 1, 1, 1], 'unlit': unlit, 'lightingModel': 'BlinnPhong', 'layers': [layer],
                       'ambientColor': [1, 1, 1], 'specularColor': [0, 0, 0], 'glossiness': 0,
                       'emissiveColor': [0, 0, 0], 'emissiveMultiplier': 1},
            'renderState': state, 'transmissionFactor': 0}


def plain_material(name, double_sided=True, lit=True):
    """A material with no source declaration and no texture (the portable path)."""
    return {'name': name, 'baseColor': [0.8, 0.8, 0.8, 1], 'alphaMode': 'Opaque', 'alphaCutoff': 0.5,
            'doubleSided': double_sided, 'unlit': not lit, 'lightingModel': 'MetallicRoughness', 'normalScale': 1,
            'metallicFactor': 0, 'roughnessFactor': 1, 'indexOfRefraction': 1.5, 'specularFactor': 1,
            'specularColorFactor': [1, 1, 1], 'occlusionStrength': 1, 'emissiveFactor': [0, 0, 0], 'emissiveStrength': 1,
            'transmissionFactor': 0}


class PackageBuilder:
    """Accumulates streams, images, meshes and nodes, and writes a version-2 package."""

    def __init__(self, name):
        self.name = name
        self.entries = []
        self.images = []
        self.materials = []
        self.meshes = []
        self.nodes = []
        self.samplers = [{'wrapU': 'ClampToEdge', 'wrapV': 'ClampToEdge', 'minFilter': 'Nearest', 'magFilter': 'Nearest',
                          'usesMipmaps': False}]

    def stream(self, mesh_index, primitive_index, stream_name, values, component_type, components):
        dtype = {'Float32': '<f4', 'Int32': '<i4', 'UInt32': '<u4', 'UInt8': '<u1', 'Int8': '<i1', 'Int16': '<i2',
                 'UInt16': '<u2'}[component_type]
        array = np.ascontiguousarray(np.asarray(values, dtype=dtype).reshape(-1, components))
        data = array.tobytes()
        path = 'streams/mesh_%04d_prim_%04d.%s.bin' % (mesh_index, primitive_index, stream_name)
        self.entries.append((path, data))
        return {'path': path, 'componentType': component_type, 'components': components, 'count': int(array.shape[0]),
                'byteStride': array.dtype.itemsize * components, 'byteLength': len(data)}

    def image(self, name, data, container, color_space='sRGB', width=None, height=None):
        sha = hashlib.sha256(data).hexdigest()
        path = 'images/%s.%s' % (sha, container)
        if all(entry[0] != path for entry in self.entries):
            self.entries.append((path, data))
        descriptor = {'mipLevels': [], 'channels': 'Rgba', 'colorSpace': 'Unknown', 'colorSpaceProvenance': 'Unknown',
                      'alphaMeaning': 'Unknown'}
        if width is not None:
            descriptor.update(width=width, height=height, isCube=False)
        self.images.append({'name': name, 'packing': 'Original', 'path': path, 'sha256': sha, 'byteLength': len(data),
                            'container': container, 'colorSpace': color_space, 'originalContainer': container,
                            'descriptor': descriptor, 'origin': 'SourceReference', 'displayTransforms': [],
                            'legacyMipLevelCount': 0})
        return len(self.images) - 1

    def material(self, entry):
        self.materials.append(entry)
        return len(self.materials) - 1

    def primitive(self, mesh_index, primitive_index, name, positions, normals, colors, uvs, indices=None, material=None,
                  color_encoding='FloatingPoint', color_space='Srgb', tangents=None, faces=None, points=None,
                  attributes=(), morphs=(), normal_mode='Vertex'):
        m, p = mesh_index, primitive_index
        positions = np.asarray(positions, dtype=np.float32).reshape(-1, 3)
        entry = {'name': name, 'material': material, 'purpose': 'Render', 'normalMode': normal_mode,
                 'normalProvenance': {'kind': 'Authored'}, 'vertexCount': int(len(positions))}
        if indices is not None:
            entry.update(indexCount=int(len(indices)), triangleCount=int(len(indices) // 3))
        entry.update(colorEncoding=color_encoding, colorSpace=color_space, colorSpaceProvenance='Assumed',
                     position=self.stream(m, p, 'position', positions, 'Float32', 3),
                     normal=self.stream(m, p, 'normal', normals, 'Float32', 3),
                     color=self.stream(m, p, 'color', colors, 'Float32', 4),
                     uv=[self.stream(m, p, 'uv%d' % k, values, 'Float32', 2) for k, values in enumerate(uvs)])
        if tangents is not None:
            entry['tangent'] = self.stream(m, p, 'tangent', tangents, 'Float32', 4)
        if indices is not None:
            entry['indices'] = self.stream(m, p, 'indices', indices, 'Int32', 1)
        if faces is not None:
            sizes, corners = faces
            entry['faces'] = {'faceCount': len(sizes), 'cornerCount': len(corners),
                              'sizes': self.stream(m, p, 'faces.sizes', sizes, 'Int32', 1),
                              'corners': self.stream(m, p, 'faces.corners', corners, 'Int32', 1)}
            if indices is None:
                raise ValueError('a faced primitive still carries its triangulated indices')
        if points is not None:
            point_of_vertex, point_count = points
            entry['points'] = {'pointCount': point_count, 'indices': self.stream(m, p, 'points', point_of_vertex, 'Int32', 1)}
        entry['morphs'] = []
        for t, (morph_name, form, values) in enumerate(morphs):
            key = 'absolutePositions' if form == 'absolute' else 'positionDeltas'
            suffix = 'positions' if form == 'absolute' else 'deltas'
            entry['morphs'].append({'name': morph_name, 'form': form,
                                    key: self.stream(m, p, 'morph_%04d.%s' % (t, suffix), values, 'Float32', 3)})
        entry['attributes'] = []
        for a, (attr_name, domain, component_type, components, normalized, values) in enumerate(attributes):
            stream = self.stream(m, p, 'attr_%04d' % a, values, component_type, components)
            entry['attributes'].append({'name': attr_name, 'semantic': 'gate1a.synthetic', 'domain': domain,
                                        'componentType': component_type, 'components': components, 'count': stream['count'],
                                        'byteStride': stream['byteStride'], 'normalized': normalized, 'stream': stream})
        while len(self.meshes) <= m:
            self.meshes.append({'name': None, 'primitives': []})
        self.meshes[m]['primitives'].append(entry)
        return entry

    def mesh_name(self, mesh_index, name, morph_weights=None):
        while len(self.meshes) <= mesh_index:
            self.meshes.append({'name': None, 'primitives': []})
        self.meshes[mesh_index]['name'] = name
        if morph_weights is not None:
            self.meshes[mesh_index]['morphWeights'] = morph_weights

    def node(self, name, mesh=None, parent=None, translation=(0.0, 0.0, 0.0)):
        matrix = list(IDENTITY16)
        matrix[12], matrix[13], matrix[14] = (float(t) for t in translation)
        entry = {'name': name, 'children': [], 'localMatrix': matrix,
                 'trs': {'translation': [float(t) for t in translation], 'rotation': [0, 0, 0, 1], 'scale': [1, 1, 1]},
                 'role': 'Transform'}
        if parent is not None:
            entry['parent'] = parent
            self.nodes[parent]['children'].append(len(self.nodes))
        if mesh is not None:
            entry['mesh'] = mesh
        self.nodes.append(entry)
        return len(self.nodes) - 1

    def manifest(self):
        roots = [index for index, node in enumerate(self.nodes) if node.get('parent') is None]
        return {'packageVersion': 2, 'name': self.name, 'sourceFormat': 'gate1a.synthetic',
                'sourceIdentity': 'gate1a synthetic %s' % self.name,
                'units': {'metersPerUnit': 1.0, 'provenance': 'Declared', 'evidence': 'synthetic probe', 'declared': True},
                'basis': {'up': [0, 0, 1], 'forward': [0, 1, 0], 'handedness': 'RightHanded', 'normalizedByReader': False,
                          'provenance': 'Declared', 'evidence': 'synthetic probe', 'declared': True},
                'root': {'matrix': list(IDENTITY16), 'scale': 1.0, 'metersPerUnit': 1.0, 'optionScale': 1, 'rotation': 'identity'},
                'layerSelection': {'mode': 'Default', 'ids': []}, 'defaultScene': 0,
                'scenes': [{'name': self.name, 'rootNodes': roots}], 'nodes': self.nodes, 'meshes': self.meshes,
                'materials': self.materials, 'images': self.images, 'samplers': self.samplers, 'skins': [],
                'layerSets': [], 'animationCount': 0, 'fidelity': []}

    def write(self, path, manifest=None):
        os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
        manifest = manifest if manifest is not None else self.manifest()
        with zipfile.ZipFile(path, 'w', compression=zipfile.ZIP_STORED) as package:
            package.writestr(zipfile.ZipInfo('manifest.json', date_time=(2026, 9, 25, 0, 0, 0)), json.dumps(manifest, indent=1))
            for entry_path, data in self.entries:
                package.writestr(zipfile.ZipInfo(entry_path, date_time=(2026, 9, 25, 0, 0, 0)), data)
        return path


def quad(x0, y0, x1, y1, uv=None, uv_rect=None, z=0.0):
    """Four vertices (counter-clockwise seen from +Z) and two triangles; every corner takes ``uv`` when given, else the
    source-convention rectangle ``uv_rect`` (u0, v0 at the top-left corner, v growing downward)."""
    positions = [[x0, y0, z], [x1, y0, z], [x1, y1, z], [x0, y1, z]]
    if uv is not None:
        uvs = [list(uv)] * 4
    else:
        u0, v0, u1, v1 = uv_rect
        uvs = [[u0, v1], [u1, v1], [u1, v0], [u0, v0]]
    return positions, uvs, [0, 1, 2, 0, 2, 3]


def cell_mesh(cells):
    """Concatenate cell quads: ``cells`` is a list of (rect, uv, color) -> positions, normals, colors, uvs, indices."""
    positions, normals, colors, uvs, indices = [], [], [], [], []
    for (x0, y0, x1, y1), uv, color in cells:
        p, u, i = quad(x0, y0, x1, y1, uv=uv)
        base = len(positions)
        positions += p
        uvs += u
        normals += [[0.0, 0.0, 1.0]] * 4
        colors += [list(color)] * 4
        indices += [base + k for k in i]
    return positions, normals, colors, uvs, indices


# --------------------------------------------------------------------------------------------------------------------
# Render layouts
# --------------------------------------------------------------------------------------------------------------------


class Layout:
    """A world rectangle rendered by an orthographic camera looking down -Z at ``pixels_per_unit``; cells are unit
    squares addressed by (row, column) from the top-left, sampled at their center pixel."""

    def __init__(self, columns, rows, pixels_per_unit=12, origin=(0.0, 0.0)):
        self.columns = columns
        self.rows = rows
        self.ppu = pixels_per_unit
        self.x0, self.y1 = origin  # top-left corner
        self.x1 = self.x0 + columns
        self.y0 = self.y1 - rows

    def cell_rect(self, row, column):
        return (self.x0 + column, self.y1 - row - 1, self.x0 + column + 1, self.y1 - row)

    def cell_pixel(self, row, column):
        return [column * self.ppu + self.ppu // 2, row * self.ppu + self.ppu // 2]

    def render(self, engine='CYCLES', samples=16):
        width, height = self.columns * self.ppu, self.rows * self.ppu
        return {'engine': engine, 'samples': samples, 'resolution': [width, height],
                'camera': {'center': [(self.x0 + self.x1) / 2.0, (self.y0 + self.y1) / 2.0], 'height': 10.0,
                           'orthoScale': float(max(self.columns, self.rows))},
                'clip': [0.1, 100.0], 'world': [0.0, 0.0, 0.0]}


def spec_document(probe, layout, cells, background=(), image_pixels=None, engine='CYCLES', samples=16):
    """The JSON the in-Blender probe script reads. ``cells`` is a list of dicts with ``id``, ``row``, ``column`` and any
    metadata the comparator needs (the script reads only id and pixel)."""
    samples_list = []
    cell_table = {}
    for cell in cells:
        pixel = layout.cell_pixel(cell['row'], cell['column'])
        samples_list.append({'id': cell['id'], 'pixel': pixel})
        cell_table[cell['id']] = dict(cell, pixel=pixel)
    return {'schema': 'gate1a-blender-probe-spec/1', 'probe': probe,
            'render': layout.render(engine, samples) if cells else None,
            'background': [dict(b) for b in background], 'samples': samples_list,
            'imagePixels': image_pixels, 'cells': cell_table}


# --------------------------------------------------------------------------------------------------------------------
# Hop D: the synthetic package
# --------------------------------------------------------------------------------------------------------------------

ORIENTATION_BLOCKS = [  # 4 x 4 blocks, top row first; every channel 0 or 255 (exact in RGB565), no row equals its mirror
    [(0, 0, 0), (255, 0, 0), (0, 255, 0), (0, 0, 255)],
    [(0, 255, 255), (255, 0, 255), (255, 255, 0), (255, 255, 255)],
    [(255, 0, 0), (0, 0, 0), (0, 0, 255), (0, 255, 0)],
    [(255, 255, 255), (255, 255, 0), (255, 0, 255), (0, 255, 255)],
]


def orientation_pattern(flip=False):
    """The 16 x 16 RGBA8 asymmetric pattern (rows top to bottom); ``flip`` stores it upside down."""
    image = np.zeros((16, 16, 4), dtype=np.uint8)
    for by, row in enumerate(ORIENTATION_BLOCKS):
        for bx, color in enumerate(row):
            image[by * 4:by * 4 + 4, bx * 4:bx * 4 + 4, :3] = color
            image[by * 4:by * 4 + 4, bx * 4:bx * 4 + 4, 3] = 255
    return image[::-1].copy() if flip else image


def build_d_synthetic(path):
    """The hop-D synthetic package; returns ``path``. See the module docstring for what it covers."""
    builder = PackageBuilder('gate1a_d_synthetic')
    dds = builder.image('textures\\synthetic\\pattern.dds', dds_bc1_bytes(orientation_pattern()), 'dds', 'sRGB', 16, 16)
    normal = np.zeros((4, 4, 4), dtype=np.uint8)
    normal[:, :, 0], normal[:, :, 1], normal[:, :, 2], normal[:, :, 3] = 128, 128, 255, 200
    normal[0, 0] = (140, 120, 250, 17)
    png = builder.image('textures\\synthetic\\normal.png', png_bytes(normal), 'png', 'Non-Color', 4, 4)
    reversed_material = builder.material(layered_material('reversed', dds, unlit=False, cull='Front', double_sided=False))
    flat_material = builder.material(plain_material('flat'))
    builder.materials[flat_material]['normalTexture'] = binding(png)

    # mesh 0: triangles with a degenerate one, eight-bit colors, two UV sets, tangents, one relative morph.
    builder.mesh_name(0, 'synthetic_triangles', morph_weights=[0.25])
    positions = [[0, 0, 0], [1, 0, 0], [1, 1, 0], [0, 1, 0]]
    builder.primitive(0, 0, 'tri', positions, [[0, 0, 1], [0, 0.6, 0.8], [0, 0, 2], [0.1, 0.2, 0.97467943]],
                      [[k / 255.0 for k in c] for c in ((255, 0, 0, 255), (0, 128, 0, 200), (1, 2, 3, 4), (250, 251, 252, 253))],
                      [[[0, 0], [1, 0], [1, 1], [0, 1]], [[0.25, 0.5], [0.75, 0.5], [0.75, 0.125], [0.25, 0.125]]],
                      indices=[0, 1, 2, 0, 2, 3, 1, 1, 2], material=reversed_material,
                      color_encoding='UnsignedByteNormalized',
                      tangents=[[1, 0, 0, 1], [1, 0, 0, -1], [0, 1, 0, 1], [0.6, 0.8, 0, 1]],
                      morphs=[('bend', 'relative', [[0, 0, 0.5], [0, 0, 0.25], [0.125, 0, 0], [-0.0, 0, 1]])])

    # mesh 1, primitive 0: a quad and a triangle over 7 vertices welded to 5 points, float colors, every attribute
    # domain, an unrepresentable UInt32 x 2 stream, an absolute morph consistent across welded vertices.
    builder.mesh_name(1, 'synthetic_ngons')
    point_of_vertex = [0, 1, 2, 3, 1, 4, 3]
    point_positions = [[2, 0, 0], [3, 0, 0], [3, 1, 0], [2, 1, 0], [4, 0.5, 0]]
    ngon_positions = [point_positions[p] for p in point_of_vertex]
    absolute = [[x, y, z + 0.5 * p] for p, (x, y, z) in zip(point_of_vertex, ngon_positions)]
    builder.primitive(1, 0, 'ngon', ngon_positions, [[0, 0, 1]] * 7,
                      [[0.1 * v, 0.5, 1.0 - 0.1 * v, 1.0] for v in range(7)],
                      [[[0, 0], [1, 0], [1, 1], [0, 1], [0.2, 0.3], [0.9, 0.5], [0.4, 0.6]]],
                      indices=[0, 1, 2, 0, 2, 3, 4, 5, 6], material=flat_material,
                      faces=([4, 3], [0, 1, 2, 3, 4, 5, 6]), points=(point_of_vertex, 5),
                      attributes=[('test.vec3', 'Vertex', 'Float32', 3, False, [[v, v + 0.5, -v] for v in range(7)]),
                                  ('test.rgba8', 'Vertex', 'UInt8', 4, True, [[v * 30, 255 - v, 7, 200] for v in range(7)]),
                                  ('test.faceid', 'Face', 'Int32', 1, False, [[11], [-22]]),
                                  ('test.corner', 'FaceCorner', 'Float32', 1, False, [[c * 0.5] for c in range(7)]),
                                  ('test.pointuv', 'Point', 'Float32', 2, False, [[p, -p] for p in range(5)]),
                                  ('test.raw', 'Vertex', 'UInt32', 2, False, [[v, v * 3] for v in range(7)])],
                      morphs=[('lift', 'absolute', absolute)])
    # mesh 1, primitive 1: a flat-shaded triangle without colors of interest.
    builder.primitive(1, 1, 'flat', [[5, 0, 0], [6, 0, 0], [5, 1, 0]], [[0, 0, 1]] * 3, [[1, 1, 1, 1]] * 3,
                      [[[0, 0], [1, 0], [0, 1]]], indices=[0, 1, 2], material=flat_material, normal_mode='Flat')
    root = builder.node('root')
    builder.node('triangles', mesh=0, parent=root)
    ngons = builder.node('ngons', mesh=1, parent=root, translation=(0.0, 2.0, 0.0))
    builder.nodes[ngons]['extras'] = {'note': 'synthetic node extras', 'weight': 1.5, 'flags': [1, 0, -1]}
    # a node with no TRS: a quarter turn about Z with a non-uniform scale, decomposed by the importer
    rotated = builder.node('rotated', parent=root)
    del builder.nodes[rotated]['trs']
    builder.nodes[rotated]['localMatrix'] = [0.0, 2.0, 0.0, 0.0, -1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.5, 0.0, 1.0, 2.0, 3.0, 1.0]
    builder.materials[flat_material]['extras'] = {'note': 'synthetic material extras'}
    builder.images[png]['extras'] = {'note': 'synthetic image extras'}
    manifest = builder.manifest()
    payload = {'raw': [1, 2.5, -0.25], 'text': 'synthetic native payload'}
    manifest['nativeStates'] = [
        {'target': {'kind': 'Document'}, 'kind': 'gate1a.synthetic', 'version': 1, 'payload': payload},
        {'target': {'kind': 'Scene', 'index': 0}, 'kind': 'gate1a.synthetic', 'version': 1, 'payload': payload},
        {'target': {'kind': 'Node', 'index': ngons}, 'kind': 'gate1a.synthetic', 'version': 1, 'payload': payload},
        {'target': {'kind': 'Material', 'index': flat_material}, 'kind': 'gate1a.synthetic', 'version': 1, 'payload': payload},
        {'target': {'kind': 'Image', 'index': png}, 'kind': 'gate1a.synthetic', 'version': 1, 'payload': payload},
        {'target': {'kind': 'Mesh', 'index': 1}, 'kind': 'gate1a.synthetic', 'version': 1, 'payload': payload},
        {'target': {'kind': 'Primitive', 'index': 1, 'primitiveIndex': 1}, 'kind': 'gate1a.synthetic', 'version': 1, 'payload': payload},
        {'target': {'kind': 'MorphTarget', 'index': 0, 'primitiveIndex': 0}, 'kind': 'gate1a.synthetic', 'version': 1, 'payload': payload},
        {'target': {'kind': 'Node', 'index': ngons}, 'kind': 'gate1a.synthetic.second', 'version': 2, 'payload': None}]
    return builder.write(path, manifest)


# --------------------------------------------------------------------------------------------------------------------
# Hop F: blend pairs, color ramp, DDS orientation
# --------------------------------------------------------------------------------------------------------------------

BLEND_SOURCES = [(255, 255, 255, 255), (128, 128, 128, 128), (204, 77, 26, 64), (51, 153, 230, 191),
                 (89, 191, 140, 153), (230, 115, 38, 255)]  # display-referred RGBA bytes: Cs and source alpha
BLEND_BACKGROUNDS = [(0, 0, 0), (255, 255, 255), (128, 128, 128), (64, 153, 230), (230, 102, 51)]  # Cd, display bytes
# The BC3 copy carries each source's nearest RGB565-exact color with the source alpha unchanged (BC3 stores 8-bit alpha
# endpoints exactly); its cells state these bytes as their sourceBytes.
BLEND_SOURCES_RGB565 = [rgb565_exact(rgba[:3]) + (rgba[3],) for rgba in BLEND_SOURCES]
# (container kind, file name, cell-id tag, sources). The PNG keeps the historical cell ids (tag None), so the recorded
# 2026-09-25 render still names its cells; the BGRA8 DDS is a byte copy of the PNG's texels; the BC3 DDS is 4 x 4 solid
# blocks (display-blend CHALLENGE item 5: the corpus ships DDS, and the earlier probe tested only a PNG).
BLEND_CONTAINERS = (('png', 'blend_sources.png', None, BLEND_SOURCES),
                    ('dds-bgra8', 'blend_sources_bgra8.dds', 'bgra8', BLEND_SOURCES),
                    ('dds-bc3', 'blend_sources_bc3.dds', 'bc3', BLEND_SOURCES_RGB565))


def texel_uv(column, width, row=0, height=1):
    """The source-convention UV of a texel center (v grows downward from the top row)."""
    return [(column + 0.5) / width, (row + 0.5) / height]


def blend_source_image(kind, sources):
    """(payload bytes, container, width, height, texel(k) -> [x, y]) of one copy of the blend-source texture."""
    if kind == 'dds-bc3':
        texture = np.zeros((4, 4 * len(sources), 4), dtype=np.uint8)
        for k, rgba in enumerate(sources):
            texture[:, 4 * k:4 * k + 4] = rgba
        return dds_bc3_bytes(texture), 'dds', 4 * len(sources), 4, lambda k: [4 * k + 1, 1]
    texture = np.zeros((1, len(sources), 4), dtype=np.uint8)
    for k, rgba in enumerate(sources):
        texture[0, k] = rgba
    if kind == 'dds-bgra8':
        return dds_bgra8_bytes(texture), 'dds', len(sources), 1, lambda k: [k, 0]
    return png_bytes(texture), 'png', len(sources), 1, lambda k: [k, 0]


def build_blend_probe(package_path, spec_path, swap_factors=False, engine='CYCLES', samples=16):
    """The 11 pairs as bands of cells, once per copy of the source texture (``BLEND_CONTAINERS``): rows = container x pair
    x source, columns = background. Below them, one row per source of unlit OPAQUE cells (no blend, no alpha test), one
    column per container: the importer never links the Alpha output there, so these cells show the texel exactly as
    Blender's alpha mode delivers it (``compare_f.check_texels``). ``swap_factors`` exchanges the source and destination
    factors of every pair (the E/T-swap control); it leaves the opaque cells unchanged. Returns the spec (also written)."""
    builder = PackageBuilder('gate1a_f_blend_pairs')
    per_container = len(BLEND_PAIRS) * len(BLEND_SOURCES)
    blend_rows = len(BLEND_CONTAINERS) * per_container
    layout = Layout(len(BLEND_BACKGROUNDS), blend_rows + len(BLEND_SOURCES))
    cells = []
    containers = []
    mesh = 0
    for q, (kind, file_name, tag, sources) in enumerate(BLEND_CONTAINERS):
        data, container, width, height, texel_of = blend_source_image(kind, sources)
        image = builder.image('textures\\probe\\' + file_name, data, container, 'sRGB', width, height)
        containers.append({'kind': kind, 'image': image, 'sha256': hashlib.sha256(data).hexdigest(),
                           'sources': [list(source) for source in sources]})
        suffix = '' if tag is None else '_' + tag
        for p, (sf, df, files) in enumerate(BLEND_PAIRS):
            drawn_sf, drawn_df = (df, sf) if swap_factors else (sf, df)
            material = builder.material(layered_material('pair_%02d_%s_%s%s' % (p, sf, df, suffix), image, unlit=True,
                                                         blend=blend_state(drawn_sf, drawn_df)))
            quads = []
            for k in range(len(sources)):
                row = q * per_container + p * len(BLEND_SOURCES) + k
                texel = texel_of(k)
                for j, background in enumerate(BLEND_BACKGROUNDS):
                    quads.append((layout.cell_rect(row, j), texel_uv(texel[0], width, texel[1], height), (1.0, 1.0, 1.0, 1.0)))
                    cell_id = 'pair%02d_src%d_bg%d' % (p, k, j) if tag is None else 'pair%02d_%s_src%d_bg%d' % (p, tag, k, j)
                    cells.append({'id': cell_id, 'kind': 'blend', 'container': kind, 'row': row, 'column': j,
                                  'pair': '%s/%s' % (sf, df), 'texel': texel, 'vertex': 4 * (len(quads) - 1),
                                  'pairIndex': p, 'sourceFactor': sf, 'destinationFactor': df, 'fnvFiles': files,
                                  'drawnSourceFactor': drawn_sf, 'drawnDestinationFactor': drawn_df, 'mesh': mesh,
                                  'sourceBytes': list(sources[k]), 'backgroundBytes': list(background)})
            positions, normals, colors, uvs, indices = cell_mesh(quads)
            builder.mesh_name(mesh, 'pair_%02d%s' % (p, suffix))
            builder.primitive(mesh, 0, 'cells', positions, normals, colors, [uvs], indices=indices, material=material)
            builder.node('pair_%02d%s' % (p, suffix), mesh=mesh)
            mesh += 1
    for q, (kind, _file_name, tag, sources) in enumerate(BLEND_CONTAINERS):
        _data, _container, width, height, texel_of = blend_source_image(kind, sources)
        material = builder.material(layered_material('opaque_%s' % kind, containers[q]['image'], unlit=True))
        quads = []
        for k in range(len(sources)):
            row = blend_rows + k
            texel = texel_of(k)
            quads.append((layout.cell_rect(row, q), texel_uv(texel[0], width, texel[1], height), (1.0, 1.0, 1.0, 1.0)))
            cells.append({'id': 'opaque_%s_src%d' % (tag or 'png', k), 'kind': 'opaque', 'container': kind, 'row': row,
                          'column': q, 'texel': texel, 'vertex': 4 * (len(quads) - 1), 'mesh': mesh,
                          'sourceBytes': list(sources[k])})
        positions, normals, colors, uvs, indices = cell_mesh(quads)
        builder.mesh_name(mesh, 'opaque_%s' % kind)
        builder.primitive(mesh, 0, 'cells', positions, normals, colors, [uvs], indices=indices, material=material)
        builder.node('opaque_%s' % kind, mesh=mesh)
        mesh += 1
    background = []
    for j, cd in enumerate(BLEND_BACKGROUNDS):
        x0, _, x1, _ = layout.cell_rect(0, j)
        background.append({'id': 'bg%d' % j, 'rect': [x0, layout.y0, x1, layout.y1], 'z': -1.0,
                           'linear': [rules.srgb_decode(c / 255.0) for c in cd], 'displayBytes': list(cd)})
    builder.write(package_path)
    spec = spec_document('blend-pairs', layout, cells, background, engine=engine, samples=samples)
    spec['containers'] = containers
    spec['control'] = 'factors swapped (E and T exchanged)' if swap_factors else None
    _write_json(spec_path, spec)
    return spec


RAMP_TEXELS = [(round(255 * i / 15), round(255 * (15 - i) / 15), ((i * 7) % 16) * 17, 255) for i in range(16)]
RAMP_VERTEX_COLORS = [(255, 255, 255), (128, 128, 128), (255, 128, 64), (64, 200, 255), (32, 32, 32), (200, 64, 160),
                      (180, 220, 90), (100, 50, 230)]
RAMP_STORAGES = (('ramp_byte', 'UnsignedByteNormalized'), ('ramp_float', 'FloatingPoint'))


def build_ramp_probe(package_path, spec_path, color_space='Srgb', engine='CYCLES', samples=16):
    """The asymmetric ramp: 16 texel columns times 8 vertex-color rows, once with eight-bit and once with float vertex
    color storage. ``color_space='Linear'`` is the control (the gamma-space step omitted). Returns the spec."""
    builder = PackageBuilder('gate1a_f_color_ramp')
    texture = np.array([RAMP_TEXELS], dtype=np.uint8)
    image = builder.image('textures\\probe\\ramp.png', png_bytes(texture), 'png', 'sRGB', 16, 1)
    material = builder.material(layered_material('ramp', image, unlit=True))
    layout = Layout(len(RAMP_TEXELS), len(RAMP_VERTEX_COLORS) * len(RAMP_STORAGES))
    cells = []
    for m, (mesh_name, encoding) in enumerate(RAMP_STORAGES):
        quads = []
        for r, vc in enumerate(RAMP_VERTEX_COLORS):
            row = m * len(RAMP_VERTEX_COLORS) + r
            for c, texel in enumerate(RAMP_TEXELS):
                quads.append((layout.cell_rect(row, c), texel_uv(c, len(RAMP_TEXELS)), [v / 255.0 for v in vc] + [1.0]))
                cells.append({'id': '%s_vc%d_t%02d' % (mesh_name, r, c), 'row': row, 'column': c, 'mesh': m,
                              'texel': [c, 0], 'vertex': 4 * (len(quads) - 1),
                              'storage': encoding, 'texelBytes': list(texel), 'vertexColorBytes': list(vc),
                              'declaredColorSpace': color_space})
        positions, normals, colors, uvs, indices = cell_mesh(quads)
        builder.mesh_name(m, mesh_name)
        builder.primitive(m, 0, 'cells', positions, normals, colors, [uvs], indices=indices, material=material,
                          color_encoding=encoding, color_space=color_space)
        builder.node(mesh_name, mesh=m)
    builder.write(package_path)
    spec = spec_document('color-ramp', layout, cells, engine=engine, samples=samples)
    spec['control'] = 'vertex colors declared Linear (the gamma-space step omitted)' if color_space == 'Linear' else None
    _write_json(spec_path, spec)
    return spec


ORIENTATION_CONTAINERS = (('png', 'orientation.png'), ('dds-bgra8', 'orientation_bgra8.dds'), ('dds-bc1', 'orientation_bc1.dds'))


def build_orientation_probe(package_path, spec_path, flip_dds=False, engine='CYCLES', samples=16):
    """One asymmetric 16 x 16 pattern as a PNG, an uncompressed DDS and a BC1 DDS, each on its own unlit quad of 4 x 4
    cells (one per 4 x 4 block). ``flip_dds`` stores both DDS images upside down (the control). Returns the spec."""
    builder = PackageBuilder('gate1a_f_dds_orientation')
    pattern = orientation_pattern()
    dds_pattern = orientation_pattern(flip=flip_dds)
    payloads = {'png': (png_bytes(pattern), 'png'), 'dds-bgra8': (dds_bgra8_bytes(dds_pattern), 'dds'),
                'dds-bc1': (dds_bc1_bytes(dds_pattern), 'dds')}
    layout = Layout(4 * len(ORIENTATION_CONTAINERS) + len(ORIENTATION_CONTAINERS) - 1, 4)
    cells = []
    images = []
    for q, (kind, file_name) in enumerate(ORIENTATION_CONTAINERS):
        data, container = payloads[kind]
        image = builder.image('textures\\probe\\' + file_name, data, container, 'sRGB', 16, 16)
        images.append({'index': image, 'kind': kind, 'flipped': bool(flip_dds and kind != 'png'),
                       'sha256': hashlib.sha256(data).hexdigest()})
        material = builder.material(layered_material('orientation_%s' % kind, image, unlit=True))
        column0 = q * 5
        x0, _, _, _ = layout.cell_rect(0, column0)
        positions, uvs, indices = quad(x0, layout.y0, x0 + 4, layout.y1, uv_rect=(0.0, 0.0, 1.0, 1.0))
        builder.mesh_name(q, 'orientation_%s' % kind)
        builder.primitive(q, 0, 'quad', positions, [[0, 0, 1]] * 4, [[1, 1, 1, 1]] * 4, [uvs], indices=indices,
                          material=material)
        builder.node('orientation_%s' % kind, mesh=q)
        for by in range(4):
            for bx in range(4):
                cells.append({'id': '%s_b%d%d' % (kind, by, bx), 'row': by, 'column': column0 + bx, 'mesh': q,
                              'texel': [bx * 4 + 2, by * 4 + 2],
                              'kind': kind, 'blockRow': by, 'blockColumn': bx,
                              'expectedBytes': list(ORIENTATION_BLOCKS[by][bx])})
    builder.write(package_path)
    spec = spec_document('dds-orientation', layout, cells, engine=engine, samples=samples,
                         image_pixels={'maxTexels': 4096})
    spec['images'] = images
    spec['pattern'] = [[list(c) for c in row] for row in ORIENTATION_BLOCKS]
    spec['control'] = 'both DDS images stored upside down' if flip_dds else None
    _write_json(spec_path, spec)
    return spec


def _write_json(path, document):
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, 'w', encoding='utf-8') as f:
        json.dump(document, f, indent=1)
    return path


# --------------------------------------------------------------------------------------------------------------------
# GLBs: the transmission route (hop F) and the custom-attribute control (hop B')
# --------------------------------------------------------------------------------------------------------------------


class GlbBuilder:
    def __init__(self):
        self.bin = b''
        self.views = []
        self.accessors = []

    def _view(self, data):
        self.bin += b'\0' * ((4 - len(self.bin) % 4) % 4)
        self.views.append({'buffer': 0, 'byteOffset': len(self.bin), 'byteLength': len(data)})
        self.bin += data
        return len(self.views) - 1

    def accessor(self, values, dtype, kind, with_bounds=False):
        array = np.ascontiguousarray(np.asarray(values, dtype=dtype))
        view = self._view(array.tobytes())
        component = {np.float32: 5126, np.uint16: 5123, np.uint32: 5125}[dtype]
        accessor = {'bufferView': view, 'componentType': component, 'count': int(array.shape[0]), 'type': kind}
        if with_bounds:
            accessor['min'] = [float(v) for v in array.min(axis=0)]
            accessor['max'] = [float(v) for v in array.max(axis=0)]
        self.accessors.append(accessor)
        return len(self.accessors) - 1

    def image_view(self, data):
        return self._view(data)

    def document(self, **members):
        doc = {'asset': {'version': '2.0', 'generator': 'gate1a blender harness (synthetic)'},
               'buffers': [{'byteLength': len(self.bin) + (4 - len(self.bin) % 4) % 4}],
               'bufferViews': self.views, 'accessors': self.accessors}
        doc.update(members)
        return doc

    def glb(self, **members):
        return rebuild_glb(self.document(**members), self.bin)


def _quad_mesh_accessors(builder):
    positions = [[0, 0, 0], [1, 0, 0], [1, 1, 0], [0, 1, 0]]
    return {'POSITION': builder.accessor(positions, np.float32, 'VEC3', with_bounds=True),
            'NORMAL': builder.accessor([[0, 0, 1]] * 4, np.float32, 'VEC3'),
            'TEXCOORD_0': builder.accessor([[0, 1], [1, 1], [1, 0], [0, 0]], np.float32, 'VEC2')}, \
        builder.accessor([0, 1, 2, 0, 2, 3], np.uint16, 'SCALAR')


TRANSMISSION_MATERIAL = 'transmission_route'
TRANSMISSION_EXTENSIONS = ('KHR_materials_transmission', 'KHR_materials_ior', 'KHR_materials_emissive_strength')


TRANSMISSION_VERTEX_COLORS = [[1.0, 1.0, 1.0, 1.0], [1.0, 0.5, 0.25, 1.0], [0.5, 1.0, 0.75, 1.0], [0.25, 0.5, 1.0, 1.0]]


def build_transmission_glb(path):
    """A GLB whose one material takes the design's transmission route (section 6.2, R22): transmission 1, IOR 1.0,
    roughness 0, metallic 0, a base-color texture and a per-vertex COLOR_0 (T = baseColor x COLOR_0) and an emissive
    texture times factor and strength (E). T and E are distinct images, so an exchange of the two is visible. The pinned
    writer does not emit the route yet (``material.transmission-unimplemented``), so this is the hop-F input."""
    builder = GlbBuilder()
    attributes, indices = _quad_mesh_accessors(builder)
    attributes['COLOR_0'] = builder.accessor(TRANSMISSION_VERTEX_COLORS, np.float32, 'VEC4')
    base = np.zeros((4, 4, 4), dtype=np.uint8)
    base[:, :, 0], base[:, :, 1], base[:, :, 2], base[:, :, 3] = 200, 150, 90, 255
    glow = np.zeros((4, 4, 4), dtype=np.uint8)
    glow[:, :, 0], glow[:, :, 1], glow[:, :, 2], glow[:, :, 3] = 20, 60, 120, 255
    images = [{'bufferView': builder.image_view(png_bytes(base)), 'mimeType': 'image/png', 'name': 'transmission_T'},
              {'bufferView': builder.image_view(png_bytes(glow)), 'mimeType': 'image/png', 'name': 'emission_E'}]
    material = {'name': TRANSMISSION_MATERIAL, 'alphaMode': 'OPAQUE', 'doubleSided': True,
                'pbrMetallicRoughness': {'baseColorTexture': {'index': 0}, 'baseColorFactor': [1, 1, 1, 1],
                                         'metallicFactor': 0.0, 'roughnessFactor': 0.0},
                'emissiveTexture': {'index': 1}, 'emissiveFactor': [1.0, 1.0, 1.0],
                'extensions': {'KHR_materials_transmission': {'transmissionFactor': 1.0},
                               'KHR_materials_ior': {'ior': 1.0},
                               'KHR_materials_emissive_strength': {'emissiveStrength': 1.0}}}
    data = builder.glb(extensionsUsed=list(TRANSMISSION_EXTENSIONS), images=images,
                       samplers=[{'magFilter': 9728, 'minFilter': 9728, 'wrapS': 33071, 'wrapT': 33071}],
                       textures=[{'source': 0, 'sampler': 0}, {'source': 1, 'sampler': 0}], materials=[material],
                       meshes=[{'name': 'transmission_quad', 'primitives': [{'attributes': attributes, 'indices': indices,
                                                                              'material': 0}]}],
                       nodes=[{'name': 'transmission_quad', 'mesh': 0}], scenes=[{'nodes': [0]}], scene=0)
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, 'wb') as f:
        f.write(data)
    return path


def transmission_bindings(glb_path):
    """What the route's material must bind in Blender, from the GLB itself: the SHA-256 (and name) of the image behind
    baseColorTexture (T) and behind emissiveTexture (E), and whether a primitive drawing the material carries COLOR_0
    (glTF multiplies COLOR_0 into the base color, never into the emission)."""
    from glb_reader import Glb
    with open(glb_path, 'rb') as f:
        glb = Glb(f.read())
    document = glb.json
    index = next(i for i, m in enumerate(document['materials']) if m.get('name') == TRANSMISSION_MATERIAL)
    material = document['materials'][index]

    def image_of(info):
        if info is None:
            return None, None
        source = document['textures'][info['index']]['source']
        data, _mime = glb.image_bytes(source)
        return hashlib.sha256(data).hexdigest(), document['images'][source].get('name') or ('Image_%d' % source)

    base_sha, base_name = image_of((material.get('pbrMetallicRoughness') or {}).get('baseColorTexture'))
    emission_sha, emission_name = image_of(material.get('emissiveTexture'))
    vertex_color = any(primitive.get('material') == index and 'COLOR_0' in primitive.get('attributes', {})
                       for mesh in document.get('meshes') or [] for primitive in mesh.get('primitives') or [])
    return {'material': TRANSMISSION_MATERIAL, 'baseColorImageSha256': base_sha, 'baseColorImage': base_name,
            'emissionImageSha256': emission_sha, 'emissionImage': emission_name, 'baseColorVertexColor': vertex_color}


def transmission_expectations(glb_json):
    """The readback.py --expect-* arguments the transmission route implies for its material in ``glb_json``: the four
    numeric values of design section 7.2 row F plus the base-color and emission bindings the material declares."""
    material = next(m for m in glb_json['materials'] if m.get('name') == TRANSMISSION_MATERIAL)
    args = ['--expect-material', TRANSMISSION_MATERIAL, '--expect-transmission', '1', '--expect-ior', '1.0',
            '--expect-roughness', '0', '--expect-metallic', '0']
    if (material.get('pbrMetallicRoughness') or {}).get('baseColorTexture') is not None:
        args.append('--expect-base-color-image')
    if material.get('emissiveTexture') is not None:
        args.append('--expect-emission-image')
    return args


CUSTOM_ATTRIBUTES = (('_PSX_COLOR_0', 'VEC4', 4), ('_PSX_FLAGS_0', 'VEC3', 3))


def build_custom_attribute_glb(path):
    """The hop-B' control: one triangle carrying a VEC4 and a VEC3 underscore custom attribute, the pair NMT measured
    failing in 5 of 12 fresh Blender 5.1 processes (NeversoftMultitool docs/backlog/mesh-fidelity.md, 'VEC4/VEC3
    concatenation error'): io_scene_gltf2's mesh importer names custom attributes from a Python set but keeps their
    arrays in discovery order (blender/imp/mesh.py lines 108-118 and 270-279 of the 5.1 add-on), so a process whose
    hash seed orders the set differently concatenates a VEC3 array onto a VEC4 one."""
    builder = GlbBuilder()
    positions = [[0, 0, 0], [1, 0, 0], [0, 1, 0]]
    attributes = {'POSITION': builder.accessor(positions, np.float32, 'VEC3', with_bounds=True),
                  'NORMAL': builder.accessor([[0, 0, 1]] * 3, np.float32, 'VEC3')}
    for name, kind, components in CUSTOM_ATTRIBUTES:
        attributes[name] = builder.accessor([[0.25 * (c + 1) for c in range(components)]] * 3, np.float32, kind)
    indices = builder.accessor([0, 1, 2], np.uint16, 'SCALAR')
    data = builder.glb(meshes=[{'name': 'custom_attributes', 'primitives': [{'attributes': attributes, 'indices': indices}]}],
                       nodes=[{'name': 'custom_attributes', 'mesh': 0}], scenes=[{'nodes': [0]}], scene=0)
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, 'wb') as f:
        f.write(data)
    return path


# --------------------------------------------------------------------------------------------------------------------
# An exact dump (schema 1) for a synthetic package, so hop D compares the synthetic set with a dump like any sample
# --------------------------------------------------------------------------------------------------------------------


def _floats(array):
    return [[float(v) for v in row] for row in np.asarray(array, dtype=np.float32).reshape(len(array), -1)]


def write_synthetic_dump(package_path, dump_path):
    """Write the exact-dump document (``shared/Multitool.Shared/docs/model-dump-json.md`` schema 1, the members
    ``dump_reader`` reads) holding the same values as a package this module wrote; returns ``dump_path``."""
    import base64
    from package_reader import Package
    package = Package(package_path)
    meshes = []
    try:
        for mesh in package.manifest.get('meshes') or []:
            primitives = []
            for primitive in mesh.get('primitives') or []:
                positions = package.stream(primitive['position'])
                normals = package.stream(primitive['normal'])
                colors = package.stream(primitive['color'])
                uvs = [package.stream(stream) for stream in primitive.get('uv') or []]
                vertices = [{'position': p, 'normal': n, 'color': c, 'texCoord': t}
                            for p, n, c, t in zip(_floats(positions), _floats(normals), _floats(colors), _floats(uvs[0]))]
                entry = {'name': primitive.get('name'), 'vertices': vertices,
                         'indices': [int(v) for v in package.stream(primitive['indices']).reshape(-1)],
                         'materialIndex': primitive.get('material'), 'colorEncoding': primitive.get('colorEncoding'),
                         'colorSpace': primitive.get('colorSpace'), 'normalMode': primitive.get('normalMode'),
                         'purpose': primitive.get('purpose'),
                         'tangents': {'values': _floats(package.stream(primitive['tangent']))} if primitive.get('tangent') else None,
                         'additionalTextureCoordinates': [{'values': _floats(values)} for values in uvs[1:]],
                         'skinInfluences': None, 'primaryColorAttributeIndex': None}
                faces = primitive.get('faces')
                entry['faces'] = None if faces is None else {
                    'faceSizes': [int(v) for v in package.stream(faces['sizes']).reshape(-1)],
                    'cornerIndices': [int(v) for v in package.stream(faces['corners']).reshape(-1)],
                    'faceCount': faces['faceCount'], 'cornerCount': faces['cornerCount']}
                points = primitive.get('points')
                entry['pointIndices'] = None if points is None else {
                    'values': [int(v) for v in package.stream(points['indices']).reshape(-1)], 'pointCount': points['pointCount']}
                entry['attributes'] = []
                for declared in primitive.get('attributes') or []:
                    data = package.entry(declared['stream']['path'])
                    entry['attributes'].append({key: declared.get(key) for key in ('name', 'semantic', 'domain', 'componentType',
                                                                                  'components', 'count', 'byteStride', 'normalized')}
                                               | {'colorSpace': None, 'colorSpaceProvenance': None,
                                                  'data': base64.b64encode(data).decode('ascii')})
                targets = []
                for target in primitive.get('morphs') or []:
                    if target.get('form') == 'absolute':
                        absolute = package.stream(target['absolutePositions'])
                        targets.append({'name': target.get('name'), 'absolutePositions': _floats(absolute),
                                        'positionDeltas': _floats(np.subtract(absolute, positions, dtype=np.float32)),
                                        'normalDeltas': None, 'tangentDeltas': None})
                    else:
                        targets.append({'name': target.get('name'), 'positionDeltas': _floats(package.stream(target['positionDeltas'])),
                                        'normalDeltas': None, 'tangentDeltas': None})
                entry['morphTargets'] = targets
                primitives.append(entry)
            meshes.append({'name': mesh.get('name'), 'primitives': primitives, 'morphWeights': mesh.get('morphWeights')})
        document = {'schemaVersion': 1, 'document': {'name': package.manifest.get('name'), 'sourceFormat': 'gate1a.synthetic',
                                                     'units': None, 'sourceBasis': None, 'nodes': [], 'scenes': [],
                                                     'materials': [], 'samplers': [], 'skins': [], 'animations': [],
                                                     'meshes': meshes, 'images': []}}
    finally:
        package.close()
    _write_json(dump_path, document)
    return dump_path

# SPDX-License-Identifier: 0BSD
"""Hop B's image and UV controls on a hand-built TEXTURED set, for the gate-2 corpora that cannot reach them.

Gate 1a's hop B runs three controls that need a texture: swapped BC1 endpoints re-encoded into a copy of the GLB PNG,
the base-color payload made undecodable in a copy of the dump, and a one-texel UV shift in a copy of the GLB. Its own
synthetic set (``gate1a_synthetic``) carries no image, so gate 1a exercises them on the corpus only. Neither gate-2
corpus reaches the first: the Shadowkey skins and textures are PNG standard payloads, not block-compressed DDS, and a
Starfield ``.mesh`` carries no image at all (so the undecodable-payload control is never reached on that gate either).
Under gate 1a's policy a control no sample reaches and no synthetic exercise detects fails the gate (NEVER EXERCISED);
this module is that synthetic exercise.

The set (``write_textured_set``): one quad (four vertices, unit normals, white colors, two triangles) bound to one
opaque material whose base color is an 8 x 8 BC1 DDS of four blocks, each in four-color mode with its four palette
entries all selected; the GLB the writer's declared rules give for it (positions, normals, colors, texture coordinates
and indices as stored; the PNG is Pillow's lossless encode of the pinned Pillow decode of the DDS, which is exactly what
``hop_b.expected_image_pixels`` decodes on the other side) and the dump. ``synthetic_control_exercise`` runs gate 1a's
pristine accessor, material and image checks on it and then ``hop_b.run_controls``, the SAME function the corpus run
uses (mutation, probe check and verdict included), and returns the named control's verdict; it reads detected only when
the verdict is a detection, the probe's first mismatch is at the label the control targets (``EXPECTED_WHERE``) AND every
pristine check passed.
"""

import os
import struct
import tempfile

import numpy as np

import gate2_common as common
import dds_decode
import hop_b
from dump_reader import Dump
from gate1a_common import HopResult, sha256_bytes, sha256_file
from glb_reader import Glb

CONTROL_BC1 = 'swapped BC1 endpoints re-encoded into a copy of the GLB PNG'
CONTROL_UNDECODABLE = 'base-color payload made undecodable in a copy of the dump'
CONTROL_UV = 'one-texel UV shift in a copy of the GLB'
IMAGE_CONTROLS = (CONTROL_BC1, CONTROL_UNDECODABLE, CONTROL_UV)
# Where each control's probe must fail on this set: the image check of the base color (a pixel or an expectation
# mismatch) or the accessor check of TEXCOORD_0. Gate 1a judges these three on the probe check failing at all; this
# exercise also requires the probe's first mismatch at that label, so a failure of another comparison cannot stand in.
EXPECTED_WHERE = {CONTROL_BC1: 'materials/0/base-color', CONTROL_UNDECODABLE: 'materials/0/base-color',
                  CONTROL_UV: 'meshes/0/primitives/0 (quad)/TEXCOORD_0'}

POSITIONS = [[0, 0, 0], [1, 0, 0], [1, 1, 0], [0, 1, 0]]
NORMALS = [[0, 0, 1]] * 4
UVS = [[0, 0], [1, 0], [1, 1], [0, 1]]
INDICES = [0, 1, 2, 0, 2, 3]
# Four BC1 blocks (c0 > c1: four-color mode) whose selectors use every palette entry, so an endpoint exchange moves
# texels by far more than the 1/255 tolerance.
BLOCK_COLORS = [(0xF800, 0x001F), (0x07E0, 0xF81F), (0xFFE0, 0x0010), (0xFC00, 0x03E0)]
SELECTORS = bytes([0b11100100, 0b00011011, 0b10110001, 0b01001110])


def bc1_dds(width=8, height=8):
    """An uncompressed-header DDS with DXT1 level-zero blocks (no mips)."""
    header = bytearray(128)
    header[0:4] = b'DDS '
    blocks = ((width + 3) // 4) * ((height + 3) // 4)
    struct.pack_into('<7I', header, 4, 124, 0x1 | 0x2 | 0x4 | 0x1000 | 0x80000, height, width, blocks * 8, 0, 1)
    struct.pack_into('<II', header, 76, 32, dds_decode.DDPF_FOURCC)
    header[84:88] = b'DXT1'
    struct.pack_into('<I', header, 108, 0x1000)
    body = b''
    for k in range(blocks):
        c0, c1 = BLOCK_COLORS[k % len(BLOCK_COLORS)]
        body += struct.pack('<HH', c0, c1) + SELECTORS
    return bytes(header) + body


def png_of(rgba):
    import io
    from PIL import Image
    buffer = io.BytesIO()
    Image.fromarray(np.ascontiguousarray(rgba, dtype=np.uint8), 'RGBA').save(buffer, format='PNG', optimize=False)
    return buffer.getvalue()


def textured_dump(dds):
    import base64
    return {'schemaVersion': 1, 'document': {
        'name': 'textured', 'sourceFormat': 'gate2.synthetic', 'units': None, 'sourceBasis': None, 'nodes': [], 'scenes': [],
        'materials': [{'name': 'textured', 'baseColor': [1, 1, 1, 1], 'alphaMode': 'Opaque', 'doubleSided': False, 'unlit': False,
                       'texture': {'imageIndex': 0, 'samplerIndex': 0, 'textureCoordinateSet': 0}}],
        'samplers': [{'wrapU': 'Repeat', 'wrapV': 'Repeat', 'minFilter': 'Automatic', 'magFilter': 'Automatic'}],
        'skins': [], 'images': [{'name': 'base.dds', 'source': {
            'container': 'dds', 'descriptor': {'width': 8, 'height': 8, 'compression': 'BC1'}, 'origin': 'SourceReference',
            'original': {'container': 'dds', 'byteLength': len(dds), 'sha256': sha256_bytes(dds), 'content': base64.b64encode(dds).decode('ascii')},
            'standardPayload': None, 'derivation': None, 'displayTransforms': [], 'missingReason': None}}],
        'meshes': [{'name': 'quad', 'primitives': [{
            'name': 'quad', 'vertices': [{'position': p, 'normal': n, 'color': [1, 1, 1, 1], 'texCoord': u} for p, n, u in zip(POSITIONS, NORMALS, UVS)],
            'indices': INDICES, 'materialIndex': 0, 'colorEncoding': 'FloatingPoint', 'normalMode': 'Vertex', 'purpose': 'Render',
            'tangents': None, 'morphTargets': []}]}]}}


def textured_glb(png):
    accessors, views = [], []
    bin_chunk = b''

    def add(data):
        nonlocal bin_chunk
        bin_chunk += b'\0' * ((4 - len(bin_chunk) % 4) % 4)
        views.append({'buffer': 0, 'byteOffset': len(bin_chunk), 'byteLength': len(data)})
        bin_chunk += data
        return len(views) - 1

    def accessor(values, dtype, component, kind):
        array = np.ascontiguousarray(np.asarray(values, dtype=dtype))
        accessors.append({'bufferView': add(array.tobytes()), 'componentType': component, 'count': int(array.shape[0]), 'type': kind})
        return len(accessors) - 1

    attributes = {'POSITION': accessor(POSITIONS, np.float32, 5126, 'VEC3'), 'NORMAL': accessor(NORMALS, np.float32, 5126, 'VEC3'),
                  'COLOR_0': accessor([[1, 1, 1, 1]] * 4, np.float32, 5126, 'VEC4'), 'TEXCOORD_0': accessor(UVS, np.float32, 5126, 'VEC2')}
    primitive = {'attributes': attributes, 'indices': accessor(INDICES, np.uint16, 5123, 'SCALAR'), 'material': 0,
                 'extras': {'multitoolPrimitiveName': 'quad'}}
    image_view = add(png)
    document = {'asset': {'version': '2.0'}, 'bufferViews': views, 'accessors': accessors,
                'meshes': [{'name': 'quad', 'primitives': [primitive]}],
                'materials': [{'name': 'textured', 'pbrMetallicRoughness': {'baseColorFactor': [1, 1, 1, 1], 'baseColorTexture': {'index': 0}}}],
                'textures': [{'source': 0, 'sampler': 0}], 'samplers': [{}], 'images': [{'bufferView': image_view, 'mimeType': 'image/png'}],
                'nodes': [], 'scenes': [{'nodes': []}], 'scene': 0}
    document['buffers'] = [{'byteLength': len(bin_chunk) + (4 - len(bin_chunk) % 4) % 4}]
    return hop_b.rebuild_glb(document, bin_chunk)


def write_textured_set(work_dir):
    """Writes ``base.dds``, ``dump.json`` and ``model.glb`` into ``work_dir``; returns their paths and SHA-256s."""
    os.makedirs(work_dir, exist_ok=True)
    dds = bc1_dds()
    rgba, _ = dds_decode.decode(dds)
    glb_bytes = textured_glb(png_of(rgba))
    paths = {'dds': common.write_bytes(os.path.join(work_dir, 'base.dds'), dds),
             'dump': common.write_json(os.path.join(work_dir, 'dump.json'), textured_dump(dds)),
             'glb': common.write_bytes(os.path.join(work_dir, 'model.glb'), glb_bytes)}
    return {'paths': paths, 'glbBytes': glb_bytes, 'sha256': {key: sha256_file(path) for key, path in paths.items()}}


def synthetic_control_exercise(control_name, work_dir=None, builder=None):
    """One of the three image or UV controls on the textured set through ``hop_b.run_controls`` (the corpus run's own
    function); None for any other name. ``builder(work_dir)`` replaces the set builder (a self-check passes a drifted
    one). ``detected`` holds only when the control's verdict is a detection, its first mismatch is at ``EXPECTED_WHERE``,
    AND gate 1a's pristine accessor, material and image checks pass on the untouched set."""
    if control_name not in IMAGE_CONTROLS:
        return None
    work_dir = work_dir or tempfile.mkdtemp(prefix='gate2-synthetic-images-')
    artifacts = (builder or write_textured_set)(work_dir)
    glb_bytes = artifacts['glbBytes']
    glb = Glb(glb_bytes)
    dump = Dump(artifacts['paths']['dump'])
    pairing = hop_b.GlbDumpPairing(glb, dump)
    result = HopResult('B-synthetic', 'synthetic')
    hop_b.check_geometry(result, glb, dump, pairing)
    hop_b.check_materials(result, glb, dump, pairing)
    hop_b.check_images(result, glb, dump, pairing)
    pristine = list(result.checks)
    hop_b.run_controls(result, glb_bytes, glb, dump, pairing, None, os.path.join(work_dir, 'controls'), None)
    control = next(c for c in result.controls if c['name'] == control_name)
    pristine_passed = all(c.passed is True for c in pristine)
    verdict = control.get('detected')
    at_label = (control.get('firstMismatch') or {}).get('where') == EXPECTED_WHERE[control_name]
    state = 'pristine accessor, material and image checks passed' if pristine_passed else \
        'pristine %s; the textured set is out of step with gate 1a\'s rules, so the exercise reads NOT detected' % '; '.join(
            '%s %s at %s' % (c.name.split(':')[0], 'FAILED' if c.passed is False else 'not run', c.mismatches[0] if c.mismatches else c.detail)
            for c in pristine if c.passed is not True)
    files = control.get('files') or {}
    return {
        'control': control_name, 'detected': verdict is True and at_label and pristine_passed, 'verdict': verdict,
        'atExpectedLabel': at_label, 'pristinePassed': pristine_passed,
        'detail': '%s (textured synthetic set; %s%s)' % (control.get('detail'), state, '' if at_label or verdict is not True else
                                                         '; the probe failed at %r, not at %r' % ((control.get('firstMismatch') or {}).get('where'), EXPECTED_WHERE[control_name])),
        'expectedMismatchWhere': EXPECTED_WHERE[control_name],
        'artifactSha256': dict(artifacts['sha256'], **{k: v for k, v in files.items() if k.endswith('Sha256')}),
        'firstMismatch': control.get('firstMismatch'),
        'pristineChecks': [{'name': c.name, 'status': c.to_dict()['status'], 'detail': c.detail,
                            'firstMismatch': c.mismatches[0].to_dict() if c.mismatches else None} for c in pristine],
        'files': dict(artifacts['paths'], **{k: v for k, v in files.items() if not k.endswith('Sha256')}), 'workDir': work_dir,
    }

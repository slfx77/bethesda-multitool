# SPDX-License-Identifier: 0BSD
"""Discriminating hop-B controls for unlit materials and camera-only GLBs, without a writer or retail corpus.

Run beside hop_b.py. Empty extension objects identify unlit output; source values decide whether that extension
must exist, and lit metallic/gloss factors stay checked. UV mutation admits an absent meshes collection but still
changes the interleaved TEXCOORD_0 stream when one exists. No external executable is started.
"""

import copy
import struct
import tempfile
from types import SimpleNamespace

import hop_b
from gate1a_common import HopResult
from glb_reader import Glb

FAILURES = []
COUNT = 0


def expect(condition, message):
    global COUNT
    COUNT += 1
    if condition:
        print('ok:   ' + message)
    else:
        FAILURES.append(message)
        print('FAIL: ' + message)


def material_check(source, output):
    dump = SimpleNamespace(meshes=[], materials=[source])
    glb = Glb(hop_b.rebuild_glb({'asset': {'version': '2.0'}, 'materials': [output]}, b''))
    result = HopResult('B', 'synthetic material')
    hop_b.check_materials(result, glb, dump, hop_b.GlbDumpPairing(glb, dump))
    return result.checks[-1]


def failed_at(check, suffix):
    return check.passed is False and bool(check.mismatches) and check.mismatches[0].where.endswith(suffix)


def main():
    # Independently chosen gloss=6 yields roughness=sqrt(2/(6+2))=0.5. Unlit output has no lit-factor fields.
    unlit = {'name': 'material', 'baseColor': [1, 1, 1, 1], 'unlit': True, 'metallicFactor': 0,
             'source': {'unlit': True, 'glossiness': 6}}
    output = {'name': 'material', 'extensions': {'KHR_materials_unlit': {}}}
    expect(material_check(unlit, output).passed is True, 'empty unlit extension omits irrelevant roughness and metallic factors')

    removed = copy.deepcopy(output)
    del removed['extensions']['KHR_materials_unlit']
    expect(failed_at(material_check(unlit, removed), '/KHR_materials_unlit'), 'removing unlit extension fails before omitted lit factors')

    lit = copy.deepcopy(unlit)
    lit['unlit'] = lit['source']['unlit'] = False
    lit_output = {'name': 'material', 'pbrMetallicRoughness': {'metallicFactor': 0, 'roughnessFactor': 0.5}}
    expect(material_check(lit, lit_output).passed is True, 'lit metallic zero and independently known gloss conversion pass')
    injected = copy.deepcopy(lit_output)
    injected['extensions'] = {'KHR_materials_unlit': {}}
    expect(failed_at(material_check(lit, injected), '/KHR_materials_unlit'), 'injecting unlit extension cannot bypass lit-factor checks')
    wrong = copy.deepcopy(lit_output)
    wrong['pbrMetallicRoughness']['metallicFactor'] = 1
    expect(failed_at(material_check(lit, wrong), '/metallicFactor'), 'changed lit metallic factor is still detected')
    wrong = copy.deepcopy(lit_output)
    wrong['pbrMetallicRoughness']['roughnessFactor'] = 1
    expect(failed_at(material_check(lit, wrong), '/roughnessFactor'), 'changed lit roughness is still detected')

    stale_summary = copy.deepcopy(unlit)
    stale_summary['unlit'] = False
    expect(material_check(stale_summary, output).passed is True, 'source unlit value controls despite a stale summary flag')
    stale_summary = copy.deepcopy(lit)
    stale_summary['unlit'] = True
    expect(failed_at(material_check(stale_summary, injected), '/KHR_materials_unlit'), 'stale unlit summary cannot override lit source')
    legacy = copy.deepcopy(unlit)
    del legacy['source']
    expect(material_check(legacy, output).passed is True, 'source-free unlit material uses its own unlit field')
    wrong_base = copy.deepcopy(output)
    wrong_base['pbrMetallicRoughness'] = {'baseColorFactor': [0, 1, 1, 1]}
    expect(failed_at(material_check(unlit, wrong_base), '/baseColorFactor'), 'unlit base color remains checked')
    wrong_sided = copy.deepcopy(output)
    wrong_sided['doubleSided'] = True
    expect(failed_at(material_check(unlit, wrong_sided), '/doubleSided'), 'unlit culling remains checked')

    blend = {'name': 'material', 'unlit': False, 'alphaMode': 'Additive', 'metallicFactor': 0}
    forged_blend = {'name': 'material', 'extensions': {'KHR_materials_unlit': {}},
                    'pbrMetallicRoughness': {'metallicFactor': 1}}
    expect(failed_at(material_check(blend, forged_blend), '/metallicFactor'),
           'forged unlit extension on the blend route cannot bypass wrong metallic factor')

    camera_document = {'asset': {'version': '2.0'}, 'nodes': [{'camera': 0}], 'scenes': [{'nodes': [0]}],
                       'cameras': [{'type': 'perspective', 'perspective': {'yfov': 1, 'znear': 0.1}}]}
    camera_bytes = hop_b.rebuild_glb(camera_document, b'')
    mutated, touched = hop_b.mutate_uv_shift(camera_bytes, 0.25)
    expect(touched == 0 and Glb(mutated).json == camera_document, 'camera-only GLB without meshes remains unchanged by UV mutation')
    dump = SimpleNamespace(meshes=[], materials=[], images=[])
    result = HopResult('B', 'camera-only')
    with tempfile.TemporaryDirectory(prefix='gate1a-camera-control-') as work:
        hop_b.run_controls(result, camera_bytes, Glb(camera_bytes), dump,
                           hop_b.GlbDumpPairing(Glb(camera_bytes), dump), None, work, None)
    uv = next(c for c in result.controls if c['name'] == 'one-texel UV shift in a copy of the GLB')
    expect(uv['detected'] is None and uv['detail'] == 'not applicable: no TEXCOORD_0',
           'full camera-only control path records UV as not applicable without throwing')

    # One TEXCOORD_0 accessor with a 12-byte stride and sentinel data after each two-float tuple.
    uv_document = {'asset': {'version': '2.0'}, 'buffers': [{'byteLength': 24}],
                   'bufferViews': [{'buffer': 0, 'byteOffset': 0, 'byteLength': 24, 'byteStride': 12}],
                   'accessors': [{'bufferView': 0, 'componentType': 5126, 'type': 'VEC2', 'count': 2}],
                   'meshes': [{'primitives': [{'attributes': {'TEXCOORD_0': 0}}]}]}
    uv_bytes = hop_b.rebuild_glb(uv_document, struct.pack('<ffIffI', 0.25, 0.5, 0x12345678, -0.5, 0.75, 0x87654321))
    mutated, touched = hop_b.mutate_uv_shift(uv_bytes, 0.25)
    expect(touched == 2 and struct.unpack('<ffIffI', Glb(mutated).bin) ==
           (0.5, 0.5, 0x12345678, -0.25, 0.75, 0x87654321),
           'UV-bearing GLB changes both u lanes while preserving v lanes and interleaved sentinels')

    print('%d expectations, %d failures' % (COUNT, len(FAILURES)))
    return 1 if FAILURES else 0


if __name__ == '__main__':
    raise SystemExit(main())

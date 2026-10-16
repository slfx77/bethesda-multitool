# SPDX-License-Identifier: 0BSD
"""Hand-authored v18 coat carrier on existing protocol fixtures; no writer/oracle projection is called."""

import base64
import copy
import json
import os
import struct
import zlib

import gate1a_synthetic
from gate1a_common import sha256_bytes, sha256_file


def png(pixel):
    def chunk(name, data):
        return struct.pack('>I', len(data)) + name + data + struct.pack('>I', zlib.crc32(name + data))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', 1, 1, 8, 6, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(b'\0' + bytes(pixel))) + chunk(b'IEND', b''))


def add_coat(envelope, manifest, entries):
    """Two materials: exact-source explicit zero and portable-only; distinct weight/roughness/normal images."""
    document = envelope['document']
    manifest['constructionVersion'] = manifest['packageVersion']
    manifest['packageVersion'] = 18
    document['images'], manifest['images'] = [], []
    for index, pixel in enumerate(((192, 8, 4, 255), (9, 128, 2, 255), (128, 128, 255, 255))):
        data = png(pixel)
        digest = sha256_bytes(data)
        path = 'images/' + digest + '.png'
        entries.append((path, data))
        document['images'].append({'name': 'coat-%d' % index, 'source': None,
                                   'legacyContent': base64.b64encode(data).decode('ascii')})
        manifest['images'].append({'name': 'coat-%d' % index, 'path': path, 'packing': 'LegacyPng',
                                   'sha256': digest, 'byteLength': len(data)})
    document['samplers'] = [{'name': 'repeat', 'wrapU': 'Repeat', 'wrapV': 'Repeat', 'minFilter': 'Linear', 'magFilter': 'Linear'}]
    manifest['samplers'] = copy.deepcopy(document['samplers'])
    dmaterial, material = document['materials'][0], manifest['materials'][0]
    dmaterial['lightingModel'] = material['lightingModel'] = 'MetallicRoughness'
    # Explicitly distinct dump and package spellings; the expectation builder is not used to author these.
    dbindings, pbindings = [], []
    for index in range(3):
        transform = {'offset': [index * 0.125, -0.25], 'scale': [2.0, -1.0],
                     'rotation': index * 0.125, 'textureCoordinateOverride': 0}
        dbindings.append({'imageIndex': index, 'samplerIndex': 0, 'textureCoordinateSet': 0,
                          'effectiveTextureCoordinateSet': 0, 'transform': copy.deepcopy(transform)})
        pbindings.append({'image': index, 'sampler': 0, 'textureCoordinateSet': 0,
                          'effectiveTextureCoordinateSet': 0, 'transform': copy.deepcopy(transform)})
    for key, value in (('clearcoatFactor', 0.0), ('clearcoatRoughnessFactor', 0.375), ('clearcoatNormalScale', -2.0)):
        dmaterial[key] = material[key] = value
        dmaterial['source'][key] = material['source'][key] = value
    for index, key in enumerate(('clearcoatTexture', 'clearcoatRoughnessTexture', 'clearcoatNormalTexture')):
        dmaterial[key], material[key] = copy.deepcopy(dbindings[index]), copy.deepcopy(pbindings[index])
    zero = {'constant': [0.0] * 4, 'scale': [0.0] * 4, 'input': 'SourceColor'}
    destination = {'constant': [0.0] * 4, 'scale': [1.0] * 4, 'input': 'DestinationColor'}
    one = {'constant': [1.0] * 4, 'scale': [0.0] * 4, 'input': 'SourceColor'}
    for role, index in (('Clearcoat', 0), ('ClearcoatRoughness', 1), ('ClearcoatNormal', 2)):
        equation = {'sourceFactor': copy.deepcopy(one if role == 'ClearcoatNormal' else destination),
                    'destinationFactor': copy.deepcopy(zero), 'operation': 'Add', 'clamp': False}
        row = {'role': role, 'swizzle': ['Red', 'Green', 'Blue', 'Alpha'], 'colorOp': equation,
               'alphaOp': copy.deepcopy(equation), 'resultScale': [1.0] * 4, 'constant': [1.0] * 4, 'clampResult': False}
        dump_row = dict(copy.deepcopy(row), binding=copy.deepcopy(dbindings[index]))
        dump_row['swizzle'] = {'red': 'Red', 'green': 'Green', 'blue': 'Blue', 'alpha': 'Alpha'}
        dmaterial['source']['layers'].append(dump_row)
        material['source']['layers'].append(dict(copy.deepcopy(row), binding=copy.deepcopy(pbindings[index])))
    portable_d, portable_p = copy.deepcopy(dmaterial), copy.deepcopy(material)
    portable_d['source'] = None
    portable_p.pop('source')
    portable_d['name'] = portable_p['name'] = 'portable coat'
    portable_d['clearcoatFactor'] = portable_p['clearcoatFactor'] = 0.5
    document['materials'].append(portable_d)
    manifest['materials'].append(portable_p)
    return envelope, manifest, entries


def documents(construction=8):
    envelope, manifest, entries = gate1a_synthetic.version_set_documents(construction if construction >= 8 else 8)
    if construction < 8:
        manifest['packageVersion'] = construction
        manifest['nativeStates'] = manifest['nativeStates'][:1]
        envelope['document']['nativeStates'] = envelope['document']['nativeStates'][:1]
        envelope['document']['palettes'] = []
        if construction < 5:
            manifest.pop('evaluationVersion')
        if construction == 7:
            manifest['reflectedFaces'] = {'rule': 'DrawnWinding', 'provenance': 'Authored'}
    return add_coat(envelope, manifest, entries)


def write_set(work_dir, version=18, construction=8):
    if version != 18:
        raise ValueError('clearcoat synthetic set is version 18')
    os.makedirs(work_dir, exist_ok=True)
    envelope, manifest, entries = documents(construction)
    dump_path = os.path.join(work_dir, 'dump.json')
    with open(dump_path, 'w', encoding='utf-8') as stream:
        json.dump(envelope, stream)
    package_path = gate1a_synthetic.write_package_entries(os.path.join(work_dir, 'package.zip'), manifest, entries)
    files = {'dump': dump_path, 'package': package_path}
    return {'version': 18, 'constructionVersion': construction, **files, 'files': files,
            'sha256': {key: sha256_file(path) for key, path in files.items()}}

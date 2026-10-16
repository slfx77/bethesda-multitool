# SPDX-License-Identifier: 0BSD
"""Independent v18 clearcoat transport checks against the exact source dump.

Read-only contract sources at Shared 1d2b9f18: SceneMaterial.HasClearcoat,
BlendClearcoat.IsDeclared, BlenderPackageMaterialMapper and its manifest records.
The rules below do not import or execute Shared or its Blender importer. This checks
portable/source declarations, including ordered layer occurrences and independent
normal bindings. It does not qualify a saved Blender shader graph or rendered pixels.
"""

import copy
import math
import os
import struct
import tempfile

from gate1a_common import HopResult, Mismatch, sha256_file

FACTORS = {'clearcoatFactor': 0.0, 'clearcoatRoughnessFactor': 0.0, 'clearcoatNormalScale': 1.0}
BINDINGS = ('clearcoatTexture', 'clearcoatRoughnessTexture', 'clearcoatNormalTexture')
ROLES = ('Clearcoat', 'ClearcoatRoughness', 'ClearcoatNormal')
LAYER_MEMBERS = ('role', 'binding', 'swizzle', 'colorOp', 'alphaOp', 'resultScale', 'constant', 'clampResult')
CHECK = 'clearcoat package declarations versus the dump (not native Blender readback)'
CONTROL_FACTOR = 'one clearcoat portable factor rewritten in a copy of the package'
CONTROL_SOURCE = 'one explicit clearcoat source factor removed in a copy of the package'
CONTROL_BINDING = 'one independent clearcoat normal binding changed in a copy of the package'
CONTROL_LAYER = 'one clearcoat source layer equation changed in a copy of the package'
CONTROL_ORDER = (CONTROL_FACTOR, CONTROL_SOURCE, CONTROL_BINDING, CONTROL_LAYER)


def number(value):
    return type(value) in (int, float) and math.isfinite(value)


def source(material):
    value = material.get('source') if isinstance(material, dict) else None
    return value if isinstance(value, dict) else {}


def layers(material):
    value = source(material).get('layers')
    return [(i, row) for i, row in enumerate(value if isinstance(value, list) else [])
            if isinstance(row, dict) and row.get('role') in ROLES]


def declared(material):
    if not isinstance(material, dict):
        return False
    return (any(material.get(key) is not None and material[key] != default for key, default in FACTORS.items())
            or any(material.get(key) is not None for key in BINDINGS)
            or any(source(material).get(key) is not None for key in FACTORS) or bool(layers(material)))


def footprint(material):
    """Written v18 members count even when default-valued or malformed."""
    return (isinstance(material, dict) and
            (any(key in material for key in (*FACTORS, *BINDINGS))
             or any(key in source(material) for key in FACTORS) or bool(layers(material))))


def version_problems(manifest, version):
    materials = manifest.get('materials') or []
    out = []
    if version == 18 and not any(declared(m) for m in materials):
        out.append(Mismatch('materials/clearcoat', 'required', 'version 18 requires a declared clearcoat material'))
    for index, material in enumerate(materials):
        if version < 18 and footprint(material):
            out.append(Mismatch('materials/%d/clearcoat' % index, 'forbidden', 'clearcoat members require package version 18'))
        if version != 18 or not declared(material):
            continue
        for key in FACTORS:
            value = material.get(key)
            if not number(value) or (key != 'clearcoatNormalScale' and not 0 <= value <= 1):
                out.append(Mismatch('materials/%d/%s' % (index, key), 'range',
                                    'a declared coat writes all three finite portable factors; weight/roughness are in [0, 1]'))
    return out


def applicable(package, dump):
    return (package.version == 18 or any(footprint(m) for m in package.manifest.get('materials') or [])
            or any(declared(m) for m in dump.materials))


def difference(actual, expected, where):
    """First structural/value mismatch; numeric material lanes compare as finite Float32 bits."""
    if isinstance(expected, dict):
        if not isinstance(actual, dict) or set(actual) != set(expected):
            return Mismatch(where, 'shape', 'members %r, expected %r' %
                            (sorted(actual) if isinstance(actual, dict) else actual, sorted(expected)))
        for key in expected:
            mismatch = difference(actual[key], expected[key], where + '/' + key)
            if mismatch:
                return mismatch
    elif isinstance(expected, list):
        if not isinstance(actual, list) or len(actual) != len(expected):
            return Mismatch(where, 'shape', 'expected list of length %d' % len(expected))
        for index, value in enumerate(expected):
            mismatch = difference(actual[index], value, where + '/%d' % index)
            if mismatch:
                return mismatch
    elif type(expected) in (float, int):
        try:
            same = number(actual) and number(expected) and struct.pack('<f', actual) == struct.pack('<f', expected)
        except (OverflowError, struct.error):
            same = False
        if not same:
            return Mismatch(where, 'value', 'package %r, source %r (Float32 bits)' % (actual, expected))
    elif type(actual) is not type(expected) or actual != expected:
        return Mismatch(where, 'value', 'package %r, source %r' % (actual, expected))
    return None


def binding_expected(binding):
    """Dump imageIndex/samplerIndex become manifest image/sampler; the UV override owns effective selection."""
    if binding is None:
        return None
    if not isinstance(binding, dict):
        return binding
    transform = binding.get('transform')
    result = {'image': binding.get('imageIndex'), 'sampler': binding.get('samplerIndex'),
              'textureCoordinateSet': binding.get('textureCoordinateSet'),
              'effectiveTextureCoordinateSet': (transform or {}).get('textureCoordinateOverride')
              if isinstance(transform, dict) and transform.get('textureCoordinateOverride') is not None
              else binding.get('textureCoordinateSet')}
    if transform is not None:
        result['transform'] = {key: value for key, value in transform.items() if value is not None}
    return result


def check_binding(check_result, actual, expected, where):
    expected = binding_expected(expected)
    mismatch = difference(actual, expected, where)
    if mismatch:
        check_result.fail(mismatch)
    # Index spellings are integers, never bools/floats even if their Float32 values agree.
    if isinstance(actual, dict):
        for key in ('image', 'sampler', 'textureCoordinateSet', 'effectiveTextureCoordinateSet'):
            if type(actual.get(key)) is not int or actual[key] < 0:
                check_result.fail(Mismatch(where + '/' + key, 'shape', 'binding indices are nonnegative integers'))
            elif isinstance(expected, dict) and actual[key] != expected.get(key):
                check_result.fail(Mismatch(where + '/' + key, 'value', 'binding identity differs exactly: %r against %r' %
                                           (actual[key], expected.get(key))))
        transform = actual.get('transform')
        if isinstance(transform, dict) and 'textureCoordinateOverride' in transform:
            value = transform['textureCoordinateOverride']
            if type(value) is not int or value < 0:
                check_result.fail(Mismatch(where + '/transform/textureCoordinateOverride', 'shape', 'UV override is a nonnegative integer'))
            elif isinstance(expected, dict) and value != (expected.get('transform') or {}).get('textureCoordinateOverride'):
                check_result.fail(Mismatch(where + '/transform/textureCoordinateOverride', 'value', 'UV override identity differs exactly'))


def check(result, package, dump):
    target = result.check(CHECK)
    actual = package.manifest.get('materials') or []
    expected = dump.materials
    target.data.update(packageVersion=package.version, constructionVersion=package.construction_version,
                       compared='portable and exact source declarations; source layer positions and equations',
                       notCompared='saved Blender graph, native execution, lighting and rendered pixels',
                       featureVocabularySource='Shared BlendAdmission.cs (Blender feature IDs, not GLB IDs)',
                       sourceFeatureTargets=[])
    if len(actual) != len(expected):
        target.fail(Mismatch('materials', 'count', 'package %d, dump %d' % (len(actual), len(expected))))
    compared = 0
    for index, (material, original) in enumerate(zip(actual, expected)):
        if not (declared(original) or footprint(material)):
            continue
        compared += 1
        where = 'materials/%d' % index
        if declared(original):
            ids = ['clearcoat']
            if original.get('source') is not None:
                ids.append('source')
                for position, row in layers(original):
                    ids.append('layers/%d' % position)
                    if (row.get('binding') or {}).get('transform') is not None:
                        ids.append('layers/%d/transform' % position)
            else:
                ids += ['textures/' + key[:-7] for key in BINDINGS if original.get(key) is not None]
            target.data['sourceFeatureTargets'].append({'kind': 'Material', 'index': index, 'featureIds': ids})
        if declared(original) and package.version != 18:
            target.fail(Mismatch(where + '/clearcoat', 'version', 'the source declares clearcoat; package version 18 is required'))
        if declared(material) != declared(original):
            target.fail(Mismatch(where + '/clearcoat', 'presence', 'package/source clearcoat declarations differ'))
        for key, default in FACTORS.items():
            want = original.get(key, default) if declared(original) else None
            mismatch = difference(material.get(key), want, where + '/' + key)
            if mismatch:
                target.fail(mismatch)
        for key in BINDINGS:
            check_binding(target, material.get(key), original.get(key), where + '/' + key)
        psource, dsource = source(material), source(original)
        for key in FACTORS:
            mismatch = difference(psource.get(key), dsource.get(key), where + '/source/' + key)
            if mismatch:
                target.fail(mismatch)
        prows, drows = layers(material), layers(original)
        if [(i, row['role']) for i, row in prows] != [(i, row['role']) for i, row in drows]:
            target.fail(Mismatch(where + '/source/layers', 'occurrence', 'ordered clearcoat layer positions/roles differ'))
        for (position, row), (_, original_row) in zip(prows, drows):
            row_where = where + '/source/layers/%d' % position
            # Any meaningful new source layer member has no v18 carrier. Never discard it silently.
            omitted_defaults = {'coordinateGenerator': None, 'vertexFactor': None, 'clampSample': False}
            extras = {key: value for key, value in original_row.items() if key not in LAYER_MEMBERS
                      and not (key in omitted_defaults and type(value) is type(omitted_defaults[key])
                               and value == omitted_defaults[key])}
            if extras or set(row) != set(LAYER_MEMBERS):
                target.fail(Mismatch(row_where, 'shape', 'unknown source members %r or package layer members %r' % (sorted(extras), sorted(row))))
            check_binding(target, row.get('binding'), original_row.get('binding'), row_where + '/binding')
            for key in LAYER_MEMBERS:
                if key == 'binding':
                    continue
                expected_value = original_row.get(key)
                if key == 'swizzle' and isinstance(expected_value, dict):
                    if set(expected_value) != {'red', 'green', 'blue', 'alpha'}:
                        target.fail(Mismatch(row_where + '/swizzle', 'shape', 'dump swizzle requires exactly RGBA selectors'))
                    expected_value = [expected_value.get(channel) for channel in ('red', 'green', 'blue', 'alpha')]
                mismatch = difference(row.get(key), expected_value, row_where + '/' + key)
                if mismatch:
                    target.fail(mismatch)
    target.data['materialsCompared'] = compared
    if not compared and target.passed is None:
        target.skip('no source or package clearcoat declaration; nothing compared')
    elif target.passed is None:
        target.ok('%d clearcoat material(s): portable/source factors, independent bindings and ordered layer programs retained' % compared)
    return target


def mutation(name, manifest):
    for index, material in enumerate(manifest.get('materials') or []):
        if not declared(material):
            continue
        where = 'materials/%d' % index
        if name == CONTROL_FACTOR:
            key = 'clearcoatFactor'
            material[key] = 0.25 if material.get(key) != 0.25 else 0.75
            return where + '/' + key, 'value'
        if name == CONTROL_SOURCE:
            for key in FACTORS:
                if source(material).get(key) is not None:
                    source(material).pop(key)
                    return where + '/source/' + key, 'value'
        if name == CONTROL_BINDING and isinstance(material.get('clearcoatNormalTexture'), dict):
            material['clearcoatNormalTexture']['image'] += 1
            return where + '/clearcoatNormalTexture/image', 'value'
        if name == CONTROL_LAYER:
            for position, row in layers(material):
                equation = row.get('colorOp')
                if isinstance(equation, dict):
                    equation['operation'] = 'Subtract' if equation.get('operation') != 'Subtract' else 'Add'
                    return where + '/source/layers/%d/colorOp/operation' % position, 'value'
    return None


def run_control(name, sample_id, package_path, dump, pristine, work_dir):
    from package_reader import Package
    import package_records
    control = {'name': name, 'detected': None, 'detail': 'not applicable: this clearcoat declaration has no targeted field'}
    package = Package(package_path)
    try:
        manifest = copy.deepcopy(package.manifest)
    finally:
        package.close()
    changed = mutation(name, manifest)
    if changed is None:
        return control
    os.makedirs(work_dir, exist_ok=True)
    path = os.path.join(work_dir, 'control-clearcoat-%d.zip' % CONTROL_ORDER.index(name))
    package_records.write_mutated(package_path, path, manifest, {})
    mutated = Package(path)
    probe = HopResult('C-clearcoat-control', sample_id)
    try:
        target = check(probe, mutated, dump)
    finally:
        mutated.close()
    clean = next((c for c in pristine.checks if c.name == CHECK), None)
    detected, verdict = package_records.record_verdict(target, clean, *changed)
    if clean is None or clean.passed is not True:
        detected, verdict = False, 'pristine clearcoat check did not pass; no detection credit'
    control.update(detected=detected, detail=verdict, expectedMismatchWhere=changed[0],
                   firstMismatch=target.mismatches[0].to_dict() if target.mismatches else None,
                   mutation={'where': changed[0], 'kind': changed[1], 'description': name},
                   files={'package': path, 'packageSha256': sha256_file(path)})
    return control


def synthetic_control_exercise(name, work_dir=None, builder=None):
    import clearcoat_synthetic
    import hop_c
    import package_records
    from dump_reader import Dump
    from package_reader import Package
    work_dir = work_dir or tempfile.mkdtemp(prefix='gate1a-clearcoat-')
    artifacts = (builder or clearcoat_synthetic.write_set)(work_dir, 18)
    dump = Dump(artifacts['dump'])
    pristine = HopResult('C-synthetic', 'clearcoat-synthetic')
    package = Package(artifacts['package'])
    try:
        hop_c.check_package(pristine, package, dump)
    finally:
        package.close()
    control = run_control(name, 'clearcoat-synthetic', artifacts['package'], dump, pristine, work_dir)
    exercise = package_records.exercise_result(control, name, artifacts, pristine)
    exercise['workDir'] = work_dir
    return exercise

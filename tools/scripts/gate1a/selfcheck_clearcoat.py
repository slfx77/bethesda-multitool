# SPDX-License-Identifier: 0BSD
"""Discriminating tests for generic v18 transport. No Blender/.NET/source writer execution.

python tools/scripts/gate1a/selfcheck_clearcoat.py [--work <new directory>]
Run together with selfcheck_package_versions.py to retain every established v2-v17 check.
"""

import argparse
import copy
import json
import os
import tempfile
import zipfile

import clearcoat_synthetic as synthetic
import gate1a_synthetic
import gate1b_synthetic
import hop_c
import package_clearcoat as coat
import package_records as records
import package_versions as versions
from blender import import_rules
from dump_reader import Dump
from gate1a_common import HopResult, OracleError
from package_reader import Package

FAILURES = []


def expect(condition, message):
    print(('ok   ' if condition else 'FAIL ') + message)
    if not condition:
        FAILURES.append(message)


def write_set(work, name, construction=8, edit=None):
    envelope, manifest, entries = synthetic.documents(construction)
    if edit:
        edit(manifest, envelope['document'])
    directory = os.path.join(work, name)
    os.makedirs(directory, exist_ok=True)
    dump_path = os.path.join(directory, 'dump.json')
    with open(dump_path, 'w', encoding='utf-8') as stream:
        json.dump(envelope, stream)
    path = gate1a_synthetic.write_package_entries(os.path.join(directory, 'package.zip'), manifest, entries)
    return {'id': name, 'package': path, 'dump': dump_path}


def failed(result, where, check_name=coat.CHECK):
    return (result.error is None and any(c.name == check_name and c.passed is False
            and any(m.where.startswith(where) for m in c.mismatches) for c in result.checks))


def run(work, sample):
    return hop_c.run(sample, os.path.join(work, sample['id'], 'controls'))


def reader_cases(work):
    path = os.path.join(work, 'reader.zip')
    for construction in range(2, 18):
        manifest = {'packageVersion': 18, 'constructionVersion': construction,
                    'materials': [{'clearcoatFactor': 0.5, 'clearcoatRoughnessFactor': 0.0, 'clearcoatNormalScale': 1.0}]}
        if construction >= 5:
            manifest['evaluationVersion'] = 4 if construction >= 13 else 2
        if construction == 7:
            manifest['reflectedFaces'] = {'rule': 'DrawnWinding'}
        gate1a_synthetic.write_package_entries(path, manifest, [])
        package = Package(path)
        expect((package.version, package.construction_version, package.evaluation_version) ==
               (18, construction, manifest.get('evaluationVersion', construction)),
               'reader keeps outer18 and construction/evaluation of protocol%d' % construction)
        package.close()
    for bad in (None, True, False, 1, 18, 19, '8', 8.0):
        manifest = {'packageVersion': 18, 'constructionVersion': bad}
        try:
            versions.admit(manifest)
            text = None
        except OracleError as failure:
            text = str(failure)
        expect(text is not None and 'constructionVersion' in text, 'refuse invalid constructionVersion %r' % bad)
    for label, manifest, needle in (
            ('missing construction', {'packageVersion': 18}, 'constructionVersion'),
            ('construction on17', {'packageVersion': 17, 'constructionVersion': 8}, 'constructionVersion'),
            ('null construction on17', {'packageVersion': 17, 'constructionVersion': None}, 'constructionVersion'),
            ('future version', {'packageVersion': 19}, '2 to 18'),
            ('unknown top member', {'packageVersion': 18, 'constructionVersion': 2, 'futureCoat': 1}, 'futureCoat'),
            ('legacy2 evaluation', {'packageVersion': 18, 'constructionVersion': 2, 'evaluationVersion': 2}, 'evaluationVersion'),
            ('legacy5 evaluation', {'packageVersion': 18, 'constructionVersion': 5}, 'evaluationVersion'),
            ('legacy7 reflection', {'packageVersion': 18, 'constructionVersion': 7, 'evaluationVersion': 2}, 'reflectedFaces')):
        gate1a_synthetic.write_package_entries(path, manifest, [])
        try:
            Package(path).close()
            text = None
        except OracleError as failure:
            text = str(failure)
        expect(text is not None and needle in text, 'reader refuses ' + label)


def version_cases(work):
    for construction in gate1a_synthetic.VERSION_SET_VERSIONS:
        envelope, manifest, _ = synthetic.documents(construction)
        expect(not versions.version_problems(manifest, 18), 'wrapper keeps valid protocol%d gates' % construction)
        removed, _, _ = records.remove_version_record(copy.deepcopy(manifest), None, construction, None)
        expect(any(m.kind == 'required' for m in versions.version_problems(removed, 18)),
               'wrapper cannot omit protocol%d own record' % construction)
    _, manifest, _ = synthetic.documents(17)
    manifest['constructionVersion'] = 8
    expect(any(m.kind == 'forbidden' for m in versions.version_problems(manifest, 18)),
           'wrapper does not permit higher-protocol records after construction downgrade')
    _, manifest, _ = synthetic.documents(8)
    manifest['packageVersion'] = 8
    manifest.pop('constructionVersion')
    expect(any(m.kind == 'forbidden' and 'clearcoat' in m.where for m in versions.version_problems(manifest, 8)),
           'pre18 package cannot carry default or nondefault coat fields')
    _, manifest, _ = synthetic.documents(2)
    manifest['materials'] = [{'name': 'absent', 'clearcoatFactor': 0.0, 'clearcoatRoughnessFactor': 0.0, 'clearcoatNormalScale': 1.0}]
    expect(any(m.kind == 'required' for m in versions.version_problems(manifest, 18)),
           'default portable fields alone do not declare a coat')
    manifest['materials'][0]['source'] = {'clearcoatFactor': 0.0}
    expect(not versions.version_problems(manifest, 18), 'explicit zero source factor declares a coat')
    manifest['materials'][0]['clearcoatFactor'] = True
    expect(any(m.kind == 'range' for m in versions.version_problems(manifest, 18)), 'bool is not a clearcoat factor')


def comparison_cases(work):
    for construction in (2, 8, 10, 17):
        sample = write_set(work, 'pristine%d' % construction, construction)
        result = run(work, sample)
        expect(result.error is None and all(c.passed is True for c in result.checks),
               'pristine v18/protocol%d generic checks pass: %s' % (construction, result.error or
               [(c.name, c.mismatches[:1]) for c in result.checks if c.passed is not True]))
        controls = {c['name']: c for c in result.controls}
        expect(all(controls.get(name, {}).get('detected') is True for name in coat.CONTROL_ORDER),
               'all four clearcoat controls detected at protocol%d' % construction)
        feature_check = next(c for c in result.checks if c.name == coat.CHECK)
        ids = feature_check.data['sourceFeatureTargets']
        expect(ids[0]['featureIds'][0:2] == ['clearcoat', 'source']
               and 'textures/clearcoatNormal' in ids[1]['featureIds'], 'receipt retains exact Blender feature vocabulary')
        try:
            import_rules.package_for_hop_d(sample['package']).close()
            refused = None
        except OracleError as failure:
            refused = str(failure)
        expect(refused is not None and refused.startswith('package version 18; hop D'),
               'native Hop D refuses outer18 even with protocol%d' % construction)
    expect(import_rules.HOP_D_LAST_VERSION == 12, 'native Hop D range unchanged')
    def case(label, where, edit):
        sample = write_set(work, label, edit=edit)
        result = run(work, sample)
        expect(failed(result, where), label + ' is detected against source: ' + str(result.error or ''))
    case('source-zero-omitted', 'materials/0/source/clearcoatFactor',
         lambda m, d: m['materials'][0]['source'].pop('clearcoatFactor'))
    case('roughness-changed', 'materials/0/clearcoatRoughnessFactor',
         lambda m, d: m['materials'][0].update(clearcoatRoughnessFactor=0.75))
    case('independent-normal-missing', 'materials/0/clearcoatNormalTexture',
         lambda m, d: m['materials'][0].pop('clearcoatNormalTexture'))
    case('normal-image-swapped', 'materials/0/clearcoatNormalTexture/image',
         lambda m, d: m['materials'][0]['clearcoatNormalTexture'].update(image=0))
    def large_index(m, d):
        m['materials'][0]['clearcoatNormalTexture']['image'] = 16777217
        d['materials'][0]['clearcoatNormalTexture']['imageIndex'] = 16777216
    case('binding-index-not-float32', 'materials/0/clearcoatNormalTexture/image', large_index)
    case('normal-uv-override', 'materials/0/clearcoatNormalTexture/transform/textureCoordinateOverride',
         lambda m, d: m['materials'][0]['clearcoatNormalTexture']['transform'].update(textureCoordinateOverride=1))
    case('layer-swizzle', 'materials/0/source/layers/1/swizzle',
         lambda m, d: m['materials'][0]['source']['layers'][1].update(swizzle=['Green', 'Red', 'Blue', 'Alpha']))
    case('layer-role', 'materials/0/source/layers',
         lambda m, d: m['materials'][0]['source']['layers'][1].update(role='Glow'))
    case('layer-equation', 'materials/0/source/layers/1/colorOp/operation',
         lambda m, d: m['materials'][0]['source']['layers'][1]['colorOp'].update(operation='Subtract'))
    case('future-source-layer-semantics', 'materials/0/source/layers/1',
         lambda m, d: d['materials'][0]['source']['layers'][1].update(coordinateGenerator={'kind': 'Screen'}))
    case('future-zero-layer-semantics', 'materials/0/source/layers/1',
         lambda m, d: d['materials'][0]['source']['layers'][1].update(futureSemantic=0))
    def erase(m, d):
        m['packageVersion'] = m.pop('constructionVersion')
        for material in m['materials']:
            for key in (*coat.FACTORS, *coat.BINDINGS):
                material.pop(key, None)
            for key in coat.FACTORS:
                coat.source(material).pop(key, None)
            if material.get('source') is not None:
                material['source']['layers'] = [row for row in material['source']['layers'] if row.get('role') not in coat.ROLES]
    case('entire-coat-and-wrapper-omitted', 'materials/0/clearcoat', erase)
    drift = write_set(work, 'drifted', edit=lambda m, d: m['materials'][0].update(clearcoatFactor=0.75))
    result = run(work, drift)
    expect(all(c['detected'] is not True for c in result.controls if c['name'] in coat.CONTROL_ORDER),
           'a drifted pristine clearcoat check never earns mutation detection credit')
    for name in coat.CONTROL_ORDER:
        exercise = hop_c.synthetic_control_exercise(name, os.path.join(work, 'exercise%d' % coat.CONTROL_ORDER.index(name)))
        expect(exercise['detected'] is True and exercise['pristinePassed'] is True,
               'same-path synthetic exercise: ' + name)


def animation_protocol_case(work):
    """Existing two-clip v12 fixture retains its original-source metadata requirements under the wrapper."""
    artifacts = gate1b_synthetic.write_version12_set(os.path.join(work, 'animation12'))
    with zipfile.ZipFile(artifacts['package']) as archive:
        manifest = json.loads(archive.read('manifest.json'))
        entries = [(name, archive.read(name)) for name in archive.namelist() if name != 'manifest.json']
    manifest.update(packageVersion=18, constructionVersion=12)
    manifest['materials'].append({'name': 'independent portable coat', 'clearcoatFactor': 0.25,
                                  'clearcoatRoughnessFactor': 0.0, 'clearcoatNormalScale': 1.0})
    path = gate1a_synthetic.write_package_entries(os.path.join(work, 'wrapped12.zip'), manifest, entries)
    package = Package(path)
    try:
        result = HopResult('C-anim', 'wrapped12')
        records.check_animation_records(result, package, Dump(artifacts['dump']))
        expect(result.checks[0].passed is True, 'wrapped protocol12 retains exact original-clip records check')
        expect(not versions.version_problems(manifest, 18), 'wrapped protocol12 admits unchanged source metadata')
    finally:
        package.close()
    manifest.pop('animationSources')
    expect(any(m.kind == 'required' and m.where == 'animationSources' for m in versions.version_problems(manifest, 18)),
           'wrapped protocol12 still requires original-clip records')


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--work')
    args = parser.parse_args()
    work = args.work or tempfile.mkdtemp(prefix='gate1a-clearcoat-check-')
    os.makedirs(work, exist_ok=True)
    reader_cases(work)
    version_cases(work)
    comparison_cases(work)
    animation_protocol_case(work)
    print('%d failure(s); artifacts: %s' % (len(FAILURES), work))
    return 1 if FAILURES else 0


if __name__ == '__main__':
    raise SystemExit(main())

# SPDX-License-Identifier: 0BSD
"""Self-check of the package version model (versions 2 to 17) and the version-8-to-17 record comparisons, on the
hand-built versioned sets of ``gate1a_synthetic.write_version_set`` (8 to 11, 13 to 17) and
``gate1b_synthetic.write_version12_set`` (12). No artifact is needed. Exit 1 when any expectation fails.

    python tools/scripts/gate1a/selfcheck_package_versions.py [--work <directory>]

Sections:
 1. The reader: versions 2 to 17 admitted, anything else (1, 18, 0, a bool, a string, a float, null) refused with an
    OracleError naming the version, a top-level member the reader does not know refused with its name, versions 2 to 7
    keeping their own refusals (evaluationVersion and reflectedFaces), versions 8 to 17 admitted without them (their
    absence is hop C's FAIL).
 2. The version rules (hop C's 'package version' check): every versioned set passes; each loses its own record and
    fails 'required' at that record; a record above the version fails 'forbidden' (versions 2 to 7 included, for the
    records of 8 to 17); the evaluation layout, reflectedFaces, the spellings the writer never produces and a nonfinite
    number each fail.
 3. Hop C's records check, per family, a passing pristine set and failing variants: palette states, cameras, source
    transmission, the native layout, static bounds, normal influences, the measured root and the rest channels, each
    failure at its own place and kind.
 4. Hop C-anim's records check: rest visibility both ways and the dump-version rule; animation sources with a wrong clip
    count, a quaternion sign flip and a lost negative zero in a static value, clock, duration, event, timing, policy,
    extras and correspondence faults.
 5. The controls: every record control is detected by its synthetic exercise with every pristine check passing, NOT
    detected on a drifted set, the face flip still has no synthetic exercise, the gate drivers list and exercise the
    never-reached record controls, and a version-7 sample keeps exactly its four hop C checks and one control.
 6. The hop D boundary (hop D itself runs in Blender, owner-run): its package opener and control builders refuse every
    version-8-to-17 set with an OracleError naming the version and open a version-7 package as the reader does, and its
    comparison reports a version-12 package as unreadable, as it did before the reader admitted it.
"""

import argparse
import copy
import json
import math
import os
import sys
import tempfile
import zipfile

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import gate1a_synthetic  # noqa: E402
import gate1b_synthetic  # noqa: E402
import hop_c  # noqa: E402
import hop_c_anim  # noqa: E402
import package_records as pr  # noqa: E402
import package_versions as pv  # noqa: E402
import run_gate1a  # noqa: E402
import run_gate1b  # noqa: E402
from dump_reader import Dump  # noqa: E402
from gate1a_common import HopResult, OracleError  # noqa: E402
from package_reader import Package, mutate_package  # noqa: E402

FAILURES = []


def expect(condition, message):
    print('%s %s' % ('ok  ' if condition else 'FAIL', message))
    if not condition:
        FAILURES.append(message)


# ------------------------------------------------------------------------------------------------------ helpers
def write_manifest_package(path, manifest, entries=()):
    with zipfile.ZipFile(path, 'w', compression=zipfile.ZIP_STORED) as archive:
        archive.writestr('manifest.json', json.dumps(manifest))
        for name, data in entries:
            archive.writestr(name, data)
    return path


def variant(work, source, name, edit_manifest=None, edit_dump=None, entries=None):
    """Copies of a set's package and dump under work/name with the edits applied; returns (package path, dump path)."""
    directory = os.path.join(work, 'variants', name)
    os.makedirs(directory, exist_ok=True)
    package_path = os.path.join(directory, 'package.zip')
    dump_path = os.path.join(directory, 'dump.json')

    def mutate(entry, data):
        if entry == 'manifest.json' and edit_manifest is not None:
            manifest = json.loads(data.decode('utf-8'))
            edit_manifest(manifest)
            return json.dumps(manifest).encode('utf-8')
        return (entries or {}).get(entry, data)
    mutate_package(source['package'], package_path, mutate)
    with open(source['dump'], encoding='utf-8') as f:
        envelope = json.load(f)
    if edit_dump is not None:
        edit_dump(envelope['document'])
    with open(dump_path, 'w', encoding='utf-8') as f:
        json.dump(envelope, f)
    return package_path, dump_path


def run_hop_c(package_path, dump_path):
    result = HopResult('C', 'selfcheck')
    package = Package(package_path)
    try:
        hop_c.check_package(result, package, Dump(dump_path))
    finally:
        package.close()
    return result


def run_records(package_path, dump_path):
    result = HopResult('C-anim', 'selfcheck')
    package = Package(package_path)
    try:
        pr.check_animation_records(result, package, Dump(dump_path))
    finally:
        package.close()
    return result


def check_named(result, name):
    return next((c for c in result.checks if c.name == name), None)


def hits(result, name, where, kind):
    check = check_named(result, name)
    return [m for m in (check.mismatches if check else []) if m.where == where and (kind is None or m.kind == kind)]


def first(result, name):
    check = check_named(result, name)
    return check.mismatches[0] if check is not None and check.mismatches else None


def expect_fail(result, name, where, kind, message):
    found = hits(result, name, where, kind)
    other = first(result, name)
    expect(bool(found), '%s: %s %s at %s%s' % (message, 'fails' if found else 'does NOT fail', kind, where,
                                                '' if found else ' (first mismatch %r)' % (other,)))


def expect_pass(result, message):
    failed = [(c.name.split(':')[0], c.mismatches[0] if c.mismatches else c.detail) for c in result.checks if c.passed is not True]
    expect(not failed, '%s: every check passes%s' % (message, '' if not failed else ' (failed: %r)' % (failed[:3],)))


# --------------------------------------------------------------------------------------------- 1. the reader
def check_reader(work):
    directory = os.path.join(work, 'reader')
    os.makedirs(directory, exist_ok=True)
    for version in range(2, 18):
        manifest = {'packageVersion': version}
        if version in (5, 6, 7):
            manifest['evaluationVersion'] = 2
        if version == 7:
            manifest['reflectedFaces'] = {'rule': 'DrawnWinding', 'provenance': 'Authored'}
        path = write_manifest_package(os.path.join(directory, 'v%d.zip' % version), manifest)
        try:
            package = Package(path)
            admitted = package.version == version
            package.close()
        except OracleError as failure:
            admitted = False
            print('     (refused: %s)' % failure)
        expect(admitted, 'the reader admits package version %d' % version)
    for value in (1, 19, 0, -3, True, '12', 12.0, None):
        path = write_manifest_package(os.path.join(directory, 'bad.zip'), {'packageVersion': value})
        try:
            Package(path).close()
            text = None
        except OracleError as failure:
            text = str(failure)
        expect(text is not None and repr(value) in text and '2 to 18' in text,
               'package version %r is refused with an OracleError naming it: %s' % (value, text))
    for version in (7, 12):
        manifest = {'packageVersion': version, 'evaluationVersion': 2, 'futureRecord': {'a': 1}}
        if version == 7:
            manifest['reflectedFaces'] = {'rule': 'DrawnWinding'}
        path = write_manifest_package(os.path.join(directory, 'unknown.zip'), manifest)
        try:
            Package(path).close()
            text = None
        except OracleError as failure:
            text = str(failure)
        expect(text is not None and 'futureRecord' in text, 'version %d: an unknown top-level member is refused, named: %s' % (version, text))
    legacy = ((5, {'packageVersion': 5}, 'requires evaluationVersion'), (3, {'packageVersion': 3, 'evaluationVersion': 2}, 'evaluationVersion 2'),
              (4, {'packageVersion': 4, 'reflectedFaces': {'rule': 'DrawnWinding'}}, 'reflectedFaces'),
              (7, {'packageVersion': 7, 'evaluationVersion': 2}, 'reflectedFaces'))
    for version, manifest, needle in legacy:
        path = write_manifest_package(os.path.join(directory, 'legacy.zip'), manifest)
        try:
            Package(path).close()
            text = None
        except OracleError as failure:
            text = str(failure)
        expect(text is not None and needle in text, 'version %d keeps its own refusal (%s): %s' % (version, needle, text))
    path = write_manifest_package(os.path.join(directory, 'v12-no-evaluation.zip'), {'packageVersion': 12})
    package = Package(path)
    expect(package.evaluation_version is None and package.version == 12,
           'version 12 without evaluationVersion is read (layout None); hop C fails it, the reader does not')
    package.close()
    # The Blender harness's synthetic version-2 manifest (blender/probe_builders.py) carries only known members.
    probe = {'packageVersion': 2, 'name': 'probe', 'sourceFormat': 'gate1a.synthetic', 'sourceIdentity': 'x', 'units': {}, 'basis': {},
             'root': {}, 'layerSelection': {}, 'defaultScene': 0, 'scenes': [], 'nodes': [], 'meshes': [], 'materials': [], 'images': [],
             'samplers': [], 'skins': [], 'layerSets': [], 'animationCount': 0, 'fidelity': [], 'nativeStates': []}
    package = Package(write_manifest_package(os.path.join(directory, 'probe.zip'), probe))
    expect(package.version == 2, 'the Blender harness\'s version-2 probe manifest is admitted')
    package.close()


# ------------------------------------------------------------------------------------------ 2. the version rules
def version_problems_of(manifest):
    return pv.version_problems(manifest, manifest['packageVersion'])


def check_version_rules(work, sets):
    for version, artifacts in sorted(sets.items()):
        package = Package(artifacts['package'])
        problems = pv.version_problems(package.manifest, version)
        expect(not problems, 'version %d set: no version problem (%r)' % (version, problems[:2]))
        manifest = copy.deepcopy(package.manifest)
        package.close()
        removed = pr.remove_version_record(copy.deepcopy(manifest), None, version, None)
        problems = pv.version_problems(removed[0], version)
        where = pv.FAMILY_WHERE[pv.VERSION_FAMILY[version]]
        expect(any(p.where == where and p.kind == 'required' for p in problems),
               'version %d without its own record fails required at %s (%r)' % (version, where, problems[:1]))
    base = Package(sets[8]['package'])
    v8 = copy.deepcopy(base.manifest)
    base.close()
    above = (
        ('cameras', lambda m: m.update(cameras=[{'name': 'c', 'perspective': {'verticalFieldOfViewRadians': 1.0, 'nearPlane': 1.0}}]), 'cameras'),
        ('visible false', lambda m: m['nodes'][1].update(visible=False), 'nodes/1/visible'),
        ('directMatrix', lambda m: m['nodes'][2].update(directMatrix=True), 'nodes/2/directMatrix'),
        ('animationSources', lambda m: m.update(animationSources=[]), 'animationSources'),
        ('normalInfluences', lambda m: m['meshes'][0]['primitives'][0].update(normalInfluences={}), 'meshes/0/primitives/0/normalInfluences'),
    )
    for label, edit, where in above:
        manifest = copy.deepcopy(v8)
        edit(manifest)
        problems = version_problems_of(manifest)
        expect(any(p.where == where and p.kind == 'forbidden' for p in problems),
               'a version-8 package with %s fails forbidden at %s (%r)' % (label, where, problems[:1]))
    for version, label, edit, where in ((14, 'evaluatedRoot', lambda b: b.update(evaluatedRoot=list(gate1a_synthetic.VERSION_ROOT)),
                                         'skins/0/staticBounds/evaluatedRoot'),
                                        (16, 'restChannels', lambda b: b.update(restChannels=[]), 'skins/0/staticBounds/restChannels')):
        package = Package(sets[version]['package'])
        manifest = copy.deepcopy(package.manifest)
        package.close()
        edit(manifest['skins'][0]['staticBounds'])
        problems = pv.version_problems(manifest, version)
        expect(any(p.where == where and p.kind == 'forbidden' for p in problems),
               'a version-%d package with %s fails forbidden (%r)' % (version, label, problems[:1]))
    legacy = {'packageVersion': 7, 'evaluationVersion': 2, 'reflectedFaces': {'rule': 'DrawnWinding'},
              'animationSources': [{'sourceIndex': 0}], 'nodes': [{'name': 'n', 'visible': True}]}
    problems = version_problems_of(legacy)
    expect(any(p.where == 'animationSources' and p.kind == 'forbidden' for p in problems)
           and any(p.where == 'nodes/0/visible' and p.kind == 'forbidden' for p in problems),
           'versions 2 to 7 refuse version-8-to-17 records (animationSources, a node visible member): %r' % (problems,))
    clean_legacy = {'packageVersion': 7, 'evaluationVersion': 2, 'reflectedFaces': {'rule': 'DrawnWinding'}, 'nodes': [{'name': 'n'}]}
    expect(not version_problems_of(clean_legacy), 'a version-7 manifest without later records has no version problem')
    rules = (
        ('evaluationVersion absent at 10', 10, lambda m: m.pop('evaluationVersion'), 'evaluationVersion', 'required'),
        ('evaluationVersion 3 without a bind projection', 11, lambda m: m.update(evaluationVersion=3), 'evaluationVersion', 'value'),
        ('evaluationVersion 2 at 13', 13, lambda m: m.update(evaluationVersion=2), 'evaluationVersion', 'value'),
        ('evaluationVersion true', 9, lambda m: m.update(evaluationVersion=True), 'evaluationVersion', 'required'),
        ('a reflectedFaces rule outside the two', 9, lambda m: m.update(reflectedFaces={'rule': 'Mirrored'}), 'reflectedFaces', 'value'),
        ('visible written true', 9, lambda m: m['nodes'][0].update(visible=True), 'nodes/0/visible', 'spelling'),
        ('directMatrix written false', 13, lambda m: m['nodes'][0].update(directMatrix=False), 'nodes/0/directMatrix', 'spelling'),
        ('worldComposition Standard written', 9, lambda m: m['nodes'][0].update(worldComposition='Standard'), 'nodes/0/worldComposition', 'spelling'),
        ('an empty cameras list', 10, lambda m: m.update(cameras=[]), 'cameras', 'spelling'),
        ('a node camera that is not an index', 10, lambda m: m['nodes'][1].update(camera='0'), 'nodes/1/camera', 'spelling'),
        ('a nonfinite number', 9, lambda m: m['root'].update(scale=float('nan')), 'root/scale', 'number'),
        ('a target kind outside SceneElementKind', 8, lambda m: m['nativeStates'][0]['target'].update(kind='Palettes'), 'nativeStates/0/target', 'spelling'),
        ('a bind projection beside static bounds', 14, lambda m: m['skins'][0].update(bindProjection={'restMatrices': []}),
         'skins/0/bindProjection', 'forbidden'),
        ('bounds on no skin at 15', 15, lambda m: m['skins'][0].pop('staticBounds'), 'skins/staticBounds', 'required'),
    )
    for label, version, edit, where, kind in rules:
        package = Package(sets[version]['package'])
        manifest = copy.deepcopy(package.manifest)
        package.close()
        edit(manifest)
        problems = pv.version_problems(manifest, version)
        expect(any(p.where == where and p.kind == kind for p in problems),
               'version %d with %s fails %s at %s (%r)' % (version, label, kind, where, problems[:1]))
    package = Package(sets[12]['package'])
    manifest = copy.deepcopy(package.manifest)
    package.close()
    for label, edit, where, kind in (
            ('no output index member', lambda m: m['animationSources'][1].pop('outputAnimationIndex'), 'animationSources/1', 'spelling'),
            ('animationCount 0', lambda m: m.update(animationCount=0), 'animationCount', 'required'),
            ('one source record for two clips', lambda m: m['animationSources'].pop(), 'animationSources', 'required'),
            ('executable clips at evaluationVersion 2', lambda m: m.update(evaluationVersion=2), 'evaluationVersion', 'value')):
        edited = copy.deepcopy(manifest)
        edit(edited)
        problems = pv.version_problems(edited, 12)
        expect(any(p.where == where and p.kind == kind for p in problems),
               'version 12 with %s fails %s at %s (%r)' % (label, kind, where, problems[:1]))


# ------------------------------------------------------------------------------------------ 3. hop C families
def check_static_families(work, sets):
    name = pr.CHECK_STATIC
    for version, artifacts in sorted(sets.items()):
        if version == 12:
            continue
        result = run_hop_c(artifacts['package'], artifacts['dump'])
        expect_pass(result, 'version %d set: hop C' % version)
        records = check_named(result, name)
        ledger = {e['family']: e['state'] for e in records.data['records']} if records else {}
        expect(records is not None and ledger.get('palette') == pr.COMPARED
               and (ledger.get('cameras') == pr.COMPARED) == (version >= 10)
               and ('root' in ledger and (ledger['root'] == pr.SHAPE_ONLY) == (version >= 16)),
               'version %d set: the receipt records what was compared and what was only shape-checked (%r)' % (version, ledger))

    def case(version, label, where, kind, edit_manifest=None, edit_dump=None, entries=None):
        package_path, dump_path = variant(work, sets[version], 'v%d-%s' % (version, label.replace(' ', '-')[:40]), edit_manifest, edit_dump, entries)
        expect_fail(run_hop_c(package_path, dump_path), name, where, kind, 'version %d, %s' % (version, label))

    # An empty record set never passes: a version-12 package and a dump with nothing in them read not applicable.
    directory = os.path.join(work, 'variants', 'empty')
    os.makedirs(directory, exist_ok=True)
    package_path = write_manifest_package(os.path.join(directory, 'package.zip'), {'packageVersion': 12, 'evaluationVersion': 2, 'animationCount': 0})
    dump_path = gate1a_synthetic.write_json(os.path.join(directory, 'dump.json'), {'schemaVersion': 1, 'document': {'name': 'empty'}})
    for runner, check_name in ((run_hop_c, name), (run_records, pr.CHECK_ANIMATION)):
        result = HopResult('x', 'empty')
        package = Package(package_path)
        try:
            (pr.check_static_records if runner is run_hop_c else pr.check_animation_records)(result, package, Dump(dump_path))
        finally:
            package.close()
        check = check_named(result, check_name)
        expect(check is not None and check.passed is None and check.data.get('examined') == 0,
               'an empty package and dump: "%s" reads not applicable, never a pass (%r)' % (check_name.split(':')[0], check.detail if check else None))
    # palette native states (8)
    case(8, 'palette payload value', 'nativeStates/1 (Palette)', 'payload', lambda m: m['nativeStates'][1]['payload'].update(entries=5))
    case(8, 'palette payload member order', 'nativeStates/1 (Palette)', 'payload',
         lambda m: m['nativeStates'][1].update(payload=dict(reversed(list(m['nativeStates'][1]['payload'].items())))))
    case(8, 'palette payload hash token', 'nativeStates/1 (Palette)', 'payload',
         lambda m: m['nativeStates'][1]['payload'].update(source='0' * 32))
    case(8, 'palette raw flags', 'nativeStates/1 (Palette)', 'raw', lambda m: m['nativeStates'][1].update(hasRawContent=True))
    case(8, 'palette element identity', 'nativeStates/1 (Palette)', 'location',
         lambda m: m['nativeStates'][1]['sourceLocation'].update(elementIdentity='palette:9'))
    case(8, 'palette row dropped', 'nativeStates (Palette targets)', 'count', lambda m: m['nativeStates'].pop(2))
    case(8, 'palette index outside the dump palettes', 'nativeStates/1 (Palette)', 'range',
         lambda m: m['nativeStates'][1]['target'].update(index=5), lambda d: d['nativeStates'][1]['target'].update(index=5))
    # cameras (10)
    case(10, 'camera yfov', 'cameras/0', 'lens', lambda m: m['cameras'][0]['perspective'].update(verticalFieldOfViewRadians=0.81))
    case(10, 'camera lens extras', 'cameras/0', 'lens', lambda m: m['cameras'][0]['perspective'].update(extras={'lens': 'narrow'}))
    case(10, 'camera extras', 'cameras/0', 'extras', lambda m: m['cameras'][0].pop('extras'))
    case(10, 'camera name', 'cameras/1', 'name', lambda m: m['cameras'][1].update(name='cam9'))
    case(10, 'native lens one part in 1e9', 'cameras/0', 'native',
         lambda m: m['cameras'][0]['native'].update(lensMillimeters=m['cameras'][0]['native']['lensMillimeters'] * (1 + 1e-9)))
    case(10, 'native near unscaled', 'cameras/1', 'native', lambda m: m['cameras'][1]['native'].update(nearPlane=0.5))
    case(10, 'native carrier dropped', 'cameras/0', 'native', lambda m: m['cameras'][0].pop('native'))
    case(10, 'orthographic written as perspective', 'cameras/1', 'kind',
         lambda m: m['cameras'][1].update(perspective={'verticalFieldOfViewRadians': 1.0, 'nearPlane': 0.5}))
    case(10, 'camera dropped', 'cameras', 'count', lambda m: m['cameras'].pop())
    case(10, 'camera attachment lost', 'nodes/2/camera', 'attachment', lambda m: m['nodes'][2].pop('camera'))
    case(9, 'a dump camera below version 10', 'cameras', 'version', None,
         lambda d: d['cameras'].append({'name': 'c', 'perspective': {'verticalFieldOfViewRadians': 1.0, 'nearPlane': 1.0}}))
    # source transmission (11)
    case(11, 'transmission declared where the dump has none', 'materials/0/source/transmissionFactor', 'value', None,
         lambda d: d['materials'][0]['source'].update(transmissionFactor=None))
    case(11, 'transmission layer role', 'materials/0/source/layers', 'role', lambda m: m['materials'][0]['source']['layers'][1].update(role='Glow'))
    case(11, 'transmission factor above one', 'materials/0/source/transmissionFactor', 'range',
         lambda m: m['materials'][0]['source'].update(transmissionFactor=1.5), lambda d: d['materials'][0]['source'].update(transmissionFactor=1.5))
    case(10, 'dump source transmission below version 11', 'materials/0/source/transmissionFactor', 'version', None,
         lambda d: d['materials'][0]['source'].update(transmissionFactor=0.5))
    # native layout (13)

    def drive_bone(document):
        document['animations'].append({'name': 'drive', 'transformTracks': [{'nodeIndex': 2, 'property': 'Translation', 'state': 'Keyed'}],
                                       'matrixTracks': [{'nodeIndex': 3}]})
    case(13, 'a direct-matrix node driven by a component track', 'nodes/2/directMatrix', 'layout', None, drive_bone)
    case(13, 'a matrix track on a node left out of the layout', 'nodes/3/directMatrix', 'layout', None, drive_bone)
    case(13, 'trs presence', 'nodes/3/trs', 'presence', lambda m: m['nodes'][3].pop('trs'))
    case(13, 'worldComposition', 'nodes/1/worldComposition', 'value', lambda m: m['nodes'][1].update(worldComposition='Granny1Pc53'))
    case(13, 'a hierarchy row missing', 'fidelity (transform/world-composition)', 'rows', lambda m: m['fidelity'].pop(3))
    case(13, 'a hierarchy row Degraded', 'fidelity/0 (transform/world-composition)', 'outcome', lambda m: m['fidelity'][0].update(outcome='Degraded'))
    case(13, 'a hierarchy bound observed above its maximum', 'fidelity/1 (transform/world-composition)', 'bounds',
         lambda m: m['fidelity'][1].update(observedError=1.0))
    case(13, 'a billboard in the layout', 'nodes/0/billboard', 'layout', lambda m: m['nodes'][0].update(billboard={'aim': 'Camera'}))
    case(13, 'a Granny 2 frame the dump does not carry', 'nodes/2/granny2Transform', 'presence',
         lambda m: m['nodes'][2].update(granny2Transform={'version': 1}))
    case(11, 'a dump Granny 2 node below version 13', 'nodes/2/granny2Transform', 'version', None,
         lambda d: d['nodes'][2].update(granny2Transform={'transform': {}}))
    # static bounds (14)
    case(14, 'bounds joints inconsistent with the skin', 'skins/0/staticBounds/jointNodeIndices', 'consistency',
         lambda m: m['skins'][0]['staticBounds'].update(jointNodeIndices=[2, 0]))
    case(14, 'bounds skinIndex', 'skins/0/staticBounds/skinIndex', 'value', lambda m: m['skins'][0]['staticBounds'].update(skinIndex=1))
    case(14, 'bounds optionScale', 'skins/0/staticBounds/optionScale', 'value', lambda m: m['skins'][0]['staticBounds'].update(optionScale=2.0))
    case(14, 'a rest lane with low above high', 'skins/0/staticBounds/restMinimum/1', 'order',
         lambda m: m['skins'][0]['staticBounds']['restMinimum'][1].__setitem__(0, 2.0))
    case(14, 'an affine border lane widened', 'skins/0/staticBounds/helperMinimum/0', 'border',
         lambda m: m['skins'][0]['staticBounds']['helperMinimum'][0].__setitem__(15, 0.5))
    case(14, 'a lane holding no Float32', 'skins/0/staticBounds/restMinimum/0', 'image',
         lambda m: (m['skins'][0]['staticBounds']['restMinimum'][0].__setitem__(0, 1.0 + 2.0 ** -30),
                    m['skins'][0]['staticBounds']['restMaximum'][0].__setitem__(0, 1.0 + 2.0 ** -29)))
    case(14, 'a helper row dropped', 'skins/0/staticBounds/helperMinimum', 'count', lambda m: m['skins'][0]['staticBounds']['helperMinimum'].pop())
    case(14, 'an unknown bounds member', 'skins/0/staticBounds', 'shape', lambda m: m['skins'][0]['staticBounds'].update(slack=1))
    # normal influences (15)
    weights = np.asarray(gate1a_synthetic.VERSION_SKIN_WEIGHTS, dtype='<f4')
    weights[2] = np.nextafter(weights[2], np.float32(1))
    case(15, 'a normal weight one Float32 step off', 'meshes/0/primitives/0/normalInfluences/weights', 'value', None, None,
         {'streams/mesh_0000_prim_0000.normal.skin.weights.bin': weights.tobytes()})
    case(15, 'normal influences dropped', 'meshes/0/primitives/0/normalInfluences', 'presence',
         lambda m: m['meshes'][0]['primitives'][0].pop('normalInfluences'))
    case(15, 'normal influences on a Flat primitive', 'meshes/0/primitives/0/normalInfluences', 'presence',
         lambda m: m['meshes'][0]['primitives'][0].update(normalMode='Flat'),
         lambda d: d['meshes'][0]['primitives'][0].update(normalMode='Flat'))
    case(15, 'a normal stream stride', 'meshes/0/primitives/0/normalInfluences/joints', 'stream',
         lambda m: m['meshes'][0]['primitives'][0]['normalInfluences']['joints'].update(byteStride=4))
    case(15, 'normal slots', 'meshes/0/primitives/0/normalInfluences/influencesPerVertex', 'value',
         lambda m: m['meshes'][0]['primitives'][0]['normalInfluences'].update(influencesPerVertex=1))
    case(14, 'a version-14 package whose dump primitive needs normal transport', 'meshes/0/primitives/0/normalInfluences', 'version',
         lambda m: m['meshes'][0]['primitives'][0].update(normalMode='Vertex'), lambda d: d['meshes'][0]['primitives'][0].update(normalMode='Vertex'))
    joints = np.asarray(gate1a_synthetic.VERSION_SKIN_JOINTS, dtype='<i4')
    joints[0] = 2
    case(15, 'a normal joint outside the palette (the dump agreeing)', 'meshes/0/primitives/0/normalInfluences/joints', 'range',
         None, lambda d: d['meshes'][0]['primitives'][0]['skinInfluences']['jointIndices'].__setitem__(0, 2),
         {'streams/mesh_0000_prim_0000.normal.skin.joints.bin': joints.tobytes()})
    # measured root (16) and rest channels (17)
    case(16, 'a root lane off Float32', 'skins/0/staticBounds/evaluatedRoot', 'float32',
         lambda m: m['skins'][0]['staticBounds']['evaluatedRoot'].__setitem__(5, 0.5 + 2.0 ** -40))
    case(16, 'a root border lane', 'skins/0/staticBounds/evaluatedRoot', 'border',
         lambda m: m['skins'][0]['staticBounds']['evaluatedRoot'].__setitem__(15, 0.5))

    # The identity root allows no lane difference at all; a non-identity root allows max(1, magnitude) * 1e-6.
    package = Package(sets[16]['package'])
    manifest = copy.deepcopy(package.manifest)
    package.close()
    manifest['root'].update(matrix=list(gate1a_synthetic.IDENTITY16), scale=1.0, metersPerUnit=1.0)
    manifest['skins'][0]['staticBounds']['evaluatedRoot'] = list(gate1a_synthetic.IDENTITY16)
    problems, checked = pv.evaluated_root_problems(manifest)
    expect(not problems and checked == 1, 'an identity root measured exactly holds (%r)' % (problems,))
    manifest['skins'][0]['staticBounds']['evaluatedRoot'][0] = float(np.nextafter(np.float32(1), np.float32(2)))
    problems, _ = pv.evaluated_root_problems(manifest)
    expect(any(p.kind == 'allowance' for p in problems), 'an identity root one Float32 step off fails allowance (%r)' % (problems,))
    manifest['root']['matrix'][0] = 0.5
    manifest['skins'][0]['staticBounds']['evaluatedRoot'][0] = 0.5 + 2.0 ** -21
    problems, _ = pv.evaluated_root_problems(manifest)
    expect(not problems, 'a non-identity root admits a lane 2^-21 off (inside 1e-6): %r' % (problems,))
    manifest['skins'][0]['staticBounds']['evaluatedRoot'][0] = 0.5 + 2.0 ** -19
    problems, _ = pv.evaluated_root_problems(manifest)
    expect(any(p.kind == 'allowance' for p in problems), 'a non-identity root refuses a lane 2^-19 off (outside 1e-6): %r' % (problems,))
    case(17, 'a rest channel row dropped', 'skins/0/staticBounds/restChannels', 'count',
         lambda m: m['skins'][0]['staticBounds']['restChannels'].pop())
    case(17, 'a rest channel lane not finite', 'skins/0/staticBounds/restChannels/1', 'float32',
         lambda m: m['skins'][0]['staticBounds']['restChannels'][1].__setitem__(3, 1e39))


# ---------------------------------------------------------------------------------------- 4. hop C-anim families
def check_animation_families(work, sets):
    name = pr.CHECK_ANIMATION
    expect_pass(run_records(sets[12]['package'], sets[12]['dump']), 'version 12 set: the records check')
    expect_pass(run_records(sets[9]['package'], sets[9]['dump']), 'version 9 set (a hidden node): the records check')

    def case(version, label, where, kind, edit_manifest=None, edit_dump=None):
        package_path, dump_path = variant(work, sets[version], 'anim-v%d-%s' % (version, label.replace(' ', '-')[:40]), edit_manifest, edit_dump)
        expect_fail(run_records(package_path, dump_path), name, where, kind, 'version %d, %s' % (version, label))

    case(9, 'a hidden node written visible', 'nodes/2/visible', 'visibility', lambda m: m['nodes'][2].pop('visible'))
    case(8, 'a dump node hidden below version 9', 'nodes/2/visible', 'version', None, lambda d: d['nodes'][2].update(visible=False))
    case(11, 'dump clips below version 12', 'animationSources', 'version', None,
         lambda d: d['animations'].append({'name': 'c', 'transformTracks': []}))
    source1 = 'animationSources/1/metadata'
    case(12, 'a wrong clip count', 'animationSources', 'count', lambda m: (m['animationSources'].pop(), m.update(animationCount=1)))
    case(12, 'animationCount against the dump', 'animationCount', 'count', lambda m: m.update(animationCount=3))
    case(12, 'a quaternion sign flip in a static value', source1 + '/channels/0', 'declaration',
         lambda m: m['animationSources'][1]['metadata']['channels'][0]['staticValue'].__setitem__(3, -1.0))
    case(12, 'a negative zero written positive', source1 + '/channels/0', 'declaration',
         lambda m: m['animationSources'][1]['metadata']['channels'][0]['staticValue'].__setitem__(0, 0.0))
    case(12, 'a track policy priority', source1 + '/channels/0', 'declaration',
         lambda m: m['animationSources'][1]['metadata']['channels'][0]['sourcePolicy'].update(priority=6))
    case(12, 'a channel entry dropped', source1 + '/channels', 'count', lambda m: m['animationSources'][1]['metadata']['channels'].pop())
    case(12, 'a clock bit pattern', source1 + '/clock', 'declaration',
         lambda m: m['animationSources'][1]['metadata']['clock'].update(stopSecondsBits=1073741825))
    case(12, 'an authored duration', source1 + '/authoredDurationSeconds', 'declaration',
         lambda m: m['animationSources'][1]['metadata'].update(authoredDurationSeconds=2.5))
    case(12, 'an event text', source1 + '/events', 'declaration',
         lambda m: m['animationSources'][1]['metadata']['events'][1].update(text='stop'))
    case(12, 'the timing evidence', source1 + '/timing', 'declaration',
         lambda m: m['animationSources'][1]['metadata']['timing'].update(evidence='other'))
    case(12, 'the clip weight bits', source1 + '/sourcePolicy', 'declaration',
         lambda m: m['animationSources'][1]['metadata']['sourcePolicy'].update(weightBits=0))
    case(12, 'the accumulation root node', source1 + '/sourcePolicy', 'declaration',
         lambda m: m['animationSources'][1]['metadata']['sourcePolicy']['accumulationRoot'].update(nodeIndex=1))
    case(12, 'nativeFramesPerSecond', source1 + '/nativeFramesPerSecond', 'declaration',
         lambda m: m['animationSources'][1]['metadata'].update(nativeFramesPerSecond=30))
    case(12, 'an unknown metadata member', source1, 'declaration', lambda m: m['animationSources'][1]['metadata'].update(note='x'))
    case(12, 'source extras', 'animationSources/1/extras', 'extras', lambda m: m['animationSources'][1].update(extras={'synthetic': {'clip': 2}}))
    case(12, 'a source name', 'animationSources/0/name', 'name', lambda m: m['animationSources'][0].update(name='Other'))
    case(12, 'a property target in the metadata', 'animationSources/0/metadata/channels/6', 'declaration',
         lambda m: m['animationSources'][0]['metadata']['channels'][6]['target'].update(index=1))
    case(12, 'a source naming no executable clip while one names it', 'animationSources/0/outputAnimationIndex', 'correspondence',
         lambda m: m['animationSources'][0].update(outputAnimationIndex=None))
    case(12, 'an executable twin whose metadata differs', 'animationSources/0/outputAnimationIndex', 'correspondence',
         lambda m: m['animations'][0]['metadata']['events'].append({'timeSeconds': 0.0, 'timeBits': 0, 'text': 'x'}))
    case(12, 'an output index out of range', 'animationSources/1/outputAnimationIndex', 'correspondence',
         lambda m: m['animationSources'][1].update(outputAnimationIndex=4))


# ------------------------------------------------------------------------------------------------ 5. controls
def check_controls(work, sets):
    for name in pr.STATIC_CONTROL_ORDER:
        exercise = hop_c.synthetic_control_exercise(name, os.path.join(work, 'exercise', 'c', str(pr.STATIC_CONTROL_ORDER.index(name))))
        expect(exercise['detected'] is True and exercise['pristinePassed'] is True and exercise['firstMismatch'] is not None,
               'hop C synthetic exercise detects "%s": %s' % (name, exercise['detail'][:200]))
    expect(hop_c.synthetic_control_exercise('one face index flipped in a copy of the package') is None,
           'the face flip still has no synthetic exercise (every corpus package with a triangle reaches it)')
    for name in hop_c_anim.RECORD_CONTROLS:
        exercise = hop_c_anim.synthetic_control_exercise(name, os.path.join(work, 'exercise', 'canim', str(hop_c_anim.RECORD_CONTROLS.index(name))))
        expect(exercise['detected'] is True and exercise['pristinePassed'] is True,
               'hop C-anim synthetic exercise detects "%s": %s' % (name, exercise['detail'][:200]))

    def drifted_static(work_dir, version):
        artifacts = gate1a_synthetic.write_version_set(work_dir, version)
        with open(artifacts['dump'], encoding='utf-8') as f:
            envelope = json.load(f)
        envelope['document']['nodes'][1]['name'] = 'Drifted'
        with open(artifacts['dump'], 'w', encoding='utf-8') as f:
            json.dump(envelope, f)
        return artifacts
    exercise = hop_c.synthetic_control_exercise(pr.CONTROL_CAMERAS, os.path.join(work, 'exercise', 'drift-c'), builder=drifted_static)
    expect(exercise['detected'] is False and exercise['pristinePassed'] is False and exercise['verdict'] is True,
           'a drifted static set reads NOT detected although the camera verdict is a detection: %s' % exercise['detail'][:160])

    def drifted_v12(work_dir):
        artifacts = gate1b_synthetic.write_version12_set(work_dir)
        with open(artifacts['dump'], encoding='utf-8') as f:
            envelope = json.load(f)
        envelope['document']['animations'][1]['events'][0]['text'] = 'drifted'
        with open(artifacts['dump'], 'w', encoding='utf-8') as f:
            json.dump(envelope, f)
        return artifacts
    exercise = hop_c_anim.synthetic_control_exercise(pr.CONTROL_REST_VISIBILITY, os.path.join(work, 'exercise', 'drift-canim'), builder=drifted_v12)
    expect(exercise['detected'] is False and exercise['pristinePassed'] is False,
           'a drifted version-12 set reads NOT detected for the visibility control: %s' % exercise['detail'][:160])

    # Masking: a pristine mismatch at the mutated place makes the control not applicable, never a detection.
    package_path, dump_path = variant(work, sets[10], 'mask-camera', None, lambda d: d['nodes'][1].update(cameraIndex=1))
    pristine = run_hop_c(package_path, dump_path)
    control = pr.run_static_control(pr.CONTROL_CAMERAS, 'mask', package_path, Dump(dump_path), pristine, os.path.join(work, 'mask-camera'))
    expect(control['detected'] is None and 'pristine check already reports' in control['detail'],
           'a camera swap where the pristine check already fails at the node reads not applicable: %s' % control['detail'][:160])
    # A version-12 corpus-shaped package: the static controls above 12 are not applicable, the version control is reached.
    pristine = HopResult('C', 'v12')
    package = Package(sets[12]['package'])
    dump = Dump(sets[12]['dump'])
    package_records_check = pr.check_package_version(pristine, package)
    package.close()
    states = {}
    for name in pr.STATIC_CONTROL_ORDER:
        control = pr.run_static_control(name, 'v12', sets[12]['package'], dump, pristine, os.path.join(work, 'v12-controls'))
        states[name] = control['detected']
    expect(package_records_check.passed is True and states[pr.CONTROL_VERSION_RECORD] is True
           and all(states[name] is None for name in pr.STATIC_CONTROL_ORDER[1:] if name != pr.CONTROL_TRANSMISSION),
           'on a version-12 package the version control is detected and the controls of absent records are not applicable: %r' % (states,))

    # The drivers: gate 1a lists a never-reached record control appended as not applicable and exercises it through the
    # real dispatch; gate 1b lists every CONTROL_ORDER control, the two record controls included, even unreached.
    receipt = {'sample': {'id': 's'}, 'inputs': {}, 'missingArtifacts': [], 'partial': False, 'complete': True, 'hops': {
        'B': {'hop': 'B', 'sample': 's', 'passed': True, 'oracleValid': True, 'error': None, 'checks': [], 'controls': []},
        'C': {'hop': 'C', 'sample': 's', 'passed': True, 'oracleValid': True, 'error': None, 'checks': [],
              'controls': [{'name': name, 'detected': None, 'detail': 'not applicable'} for name in pr.STATIC_CONTROL_ORDER]},
        'E': {'hop': 'E', 'sample': 's', 'passed': True, 'oracleValid': True, 'error': None, 'checks': [], 'controls': []}}}
    driver_work = os.path.join(work, 'driver')
    summary = run_gate1a.summarize([receipt], lambda hop, name: run_gate1a.default_synthetic_exercise(hop, name, driver_work))
    statuses = {key: run_gate1a.control_status(entry) for key, entry in summary['controls'].items()}
    expect(summary['allPassed'] is True and len(statuses) == len(pr.STATIC_CONTROL_ORDER)
           and all(status.startswith('EXERCISED SYNTHETICALLY') for status in statuses.values()),
           'gate 1a: every never-reached record control reads EXERCISED SYNTHETICALLY through the real dispatch (%r)' % (statuses,))
    summary = run_gate1a.summarize([copy.deepcopy(receipt)], lambda hop, name: {'detected': False, 'detail': 'forced'})
    expect(summary['allPassed'] is False and all(run_gate1a.control_status(e) == 'NEVER EXERCISED' for e in summary['controls'].values()),
           'gate 1a: forced not detected, every record control reads NEVER EXERCISED and the gate fails')
    empty = {'hop': 'x', 'passed': True, 'oracleValid': True, 'error': None,
             'checks': [{'name': 'n/a', 'status': 'not-applicable', 'detail': 'none', 'data': {}}], 'controls': []}
    cover = {'channelsCompared': 0, 'channelsNotCompared': [], 'samplesCompared': 0, 'samplesSkipped': {}}
    receipts = [{'hops': {hop: dict(empty, hop=hop) for hop in run_gate1b.HOPS}, 'coverage': dict({hop: cover for hop in run_gate1b.HOPS}, dump=None),
                 'partial': False, 'complete': True}]
    calls = []

    def recording(hop, name):
        calls.append((hop, name))
        return {'detected': True, 'pristinePassed': True, 'pristineChecks': [{'status': 'pass'}]}
    summary = run_gate1b.summarize(receipts, recording, {'170': {'detected': True}})
    expect(all(('C-anim', name) in calls for name in hop_c_anim.RECORD_CONTROLS) and summary['allPassed'] is True,
           'gate 1b: the two record controls are listed and exercised although no sample reached them')

    # A version-7 sample (the version-8 set without its palette rows, declaring reflected faces): exactly the four hop C
    # checks, each passing, with the detail text versions 2 to 7 always had, and the face control alone.
    directory = os.path.join(work, 'legacy-run')
    os.makedirs(directory, exist_ok=True)
    envelope, manifest, entries = gate1a_synthetic.version_set_documents(8)
    manifest['packageVersion'] = 7
    manifest['nativeStates'] = [row for row in manifest['nativeStates'] if row['target']['kind'] != 'Palette']
    manifest['reflectedFaces'] = {'rule': 'DrawnWinding', 'provenance': 'Authored', 'evidence': 'synthetic'}
    package_path = gate1a_synthetic.write_package_entries(os.path.join(directory, 'package.zip'), manifest, entries)
    dump_path = gate1a_synthetic.write_json(os.path.join(directory, 'dump.json'), envelope)
    result = hop_c.run({'id': 'legacy', 'package': package_path, 'dump': dump_path}, os.path.join(directory, 'hop-c'))
    expect([c.name.split(':')[0] for c in result.checks] == ['package version', 'manifest', 'streams', 'images']
           and all(c.passed is True for c in result.checks) and result.error is None
           and [c['name'] for c in result.controls] == ['one face index flipped in a copy of the package']
           and result.checks[0].detail == 'packageVersion 7, %d entries, all stored' % (len(entries) + 1),
           'a version-7 package: the four hop C checks pass with their old detail and the face control is the only control '
           '(%r, %r, %r)' % ([(c.name.split(':')[0], c.to_dict()['status']) for c in result.checks], result.checks[0].detail if result.checks else None,
                             [c['name'] for c in result.controls]))
    gate1a_synthetic.write_package_entries(os.path.join(directory, 'package-with-sources.zip'),
                                           dict(manifest, animationSources=[{'sourceIndex': 0}]), entries)
    result = hop_c.run({'id': 'legacy-sources', 'package': os.path.join(directory, 'package-with-sources.zip'), 'dump': dump_path},
                       os.path.join(directory, 'hop-c-sources'))
    expect(result.checks[0].passed is False and result.checks[0].mismatches[0].kind == 'forbidden'
           and [c['name'] for c in result.controls] == ['one face index flipped in a copy of the package'],
           'a version-7 package carrying animationSources fails its version check (forbidden), still with the face control alone')


# -------------------------------------------------------------------------------------------- 6. hop D boundary
def check_hop_d_boundary(work, sets):
    sys.path.insert(0, os.path.join(HERE, 'blender'))
    import compare_d
    import controls
    import import_rules
    directory = os.path.join(work, 'hop-d')
    os.makedirs(directory, exist_ok=True)
    envelope, manifest, entries = gate1a_synthetic.version_set_documents(8)
    manifest['packageVersion'] = 7
    manifest['nativeStates'] = [row for row in manifest['nativeStates'] if row['target']['kind'] != 'Palette']
    manifest['reflectedFaces'] = {'rule': 'DrawnWinding', 'provenance': 'Authored', 'evidence': 'synthetic'}
    legacy = gate1a_synthetic.write_package_entries(os.path.join(directory, 'v7.zip'), manifest, entries)
    legacy_dump = gate1a_synthetic.write_json(os.path.join(directory, 'v7-dump.json'), envelope)
    expect(import_rules.HOP_D_LAST_VERSION == 12, 'hop D restates the importer through package version 12')
    opened = import_rules.package_for_hop_d(legacy)
    direct = Package(legacy)
    try:
        expect(opened.version == 7 and opened.manifest == direct.manifest and opened.entry_names == direct.entry_names,
               'hop D opens a version-7 package exactly as the package reader does')
    finally:
        opened.close()
        direct.close()
    refused = {}
    for version in sorted(sets):
        try:
            import_rules.package_for_hop_d(sets[version]['package']).close()
            refused[version] = None
        except OracleError as failure:
            refused[version] = str(failure)
    expect(all((text is None) == (version <= 12) for version, text in refused.items())
           and all(text.startswith('package version %d; hop D' % version) and import_rules.REFUSED_VERSION_FEATURES[version] in text
                   for version, text in refused.items() if text is not None),
           'hop D opens every version-8-to-12 set and refuses every version-13-to-17 set with an OracleError naming its version '
           'and what it adds (%s)' % ', '.join('%d: %s' % (v, 'refused' if t else 'opened') for v, t in sorted(refused.items())))
    builders = {}
    for version in (12, 13):
        for name in ('first_morph_primitive', 'package_has_animations', 'first_animation_key', 'repack_target_image'):
            try:
                getattr(controls, name)(sets[version]['package'])
                builders[version, name] = 'opened'
            except OracleError as failure:
                builders[version, name] = 'refused' if str(failure).startswith('package version %d; hop D' % version) else 'other: %s' % failure
    expect({value for (version, _), value in builders.items() if version == 12} == {'opened'}
           and {value for (version, _), value in builders.items() if version == 13} == {'refused'},
           'the hop D control builders read a version-12 package and refuse a version-13 one (%r)' % (builders,))
    expect(controls.first_morph_primitive(legacy) is None and controls.package_has_animations(legacy) is False,
           'the hop D control builders still read a version-7 package (no morph target, no animation)')
    result = compare_d.compare('selfcheck', sets[12]['package'], sets[12]['dump'], None)
    expect(not str(result.get('error') or '').startswith('package unreadable'),
           'hop D reads a version-12 package past the opener (its error, with no readback: %r)' % (result.get('error'),))
    result = compare_d.compare('selfcheck', sets[13]['package'], sets[13]['dump'], None)
    expect(str(result.get('error') or '').startswith('package unreadable: package version 13; hop D'),
           'hop D reports a version-13 package as unreadable (%r)' % (result.get('error'),))
    result = compare_d.compare('selfcheck', legacy, legacy_dump, None)
    expect(not str(result.get('error') or '').startswith('package unreadable'),
           'hop D reads a version-7 package past the opener (its error, with no readback: %r)' % (result.get('error'),))


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--work')
    args = parser.parse_args(argv)
    work = args.work or tempfile.mkdtemp(prefix='gate1a-package-versions-')
    sets = {version: gate1a_synthetic.write_version_set(os.path.join(work, 'sets', 'v%d' % version), version)
            for version in gate1a_synthetic.VERSION_SET_VERSIONS}
    sets[12] = gate1b_synthetic.write_version12_set(os.path.join(work, 'sets', 'v12'))
    check_reader(work)
    check_version_rules(work, sets)
    check_static_families(work, sets)
    check_animation_families(work, sets)
    check_controls(work, sets)
    check_hop_d_boundary(work, sets)
    print('\n%d failure(s); work directory %s' % (len(FAILURES), work))
    return 1 if FAILURES else 0


if __name__ == '__main__':
    sys.exit(main())

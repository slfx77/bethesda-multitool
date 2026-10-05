# SPDX-License-Identifier: 0BSD
"""Selected GLB animation acceptance using the existing independent specification/source evaluators.

The source and invocation alone determine omitted exclusive morph tracks. Output rows cannot waive
missing clips, channels or unsupported comparisons. Original track ordinals are retained for bounds.
"""

import copy
import os
import traceback

import anim_dump
import anim_glb
import hop_b
import hop_b_anim
from dump_reader import Dump
from gate1a_common import HopResult, Mismatch, OracleError, sha256_bytes
from glb_reader import Glb
from target_scope import GlbScope

REMOVE = 'all selected animation channels removed from a copy of the GLB'
SHIFT = 'selected animation sampler output shifted by one key in a copy of the GLB'
CONTROLS = (REMOVE, SHIFT)


def selected_animation(dump, mode):
    """Filter only independently proved exclusive morph omissions, without renumbering drivers."""
    scope = GlbScope(dump.document, mode)
    animation = anim_dump.DumpAnimation(dump)
    omissions = []
    for clip_index, clip in enumerate(animation.clips):
        omitted = set()
        raw = dict(clip.raw)
        for collection, feature, domain in (('morphTracks', 'morph-targets', 'morph-tracks'),
                                             ('morphTargetTracks', 'morph-target-tracks', 'morph-target-tracks')):
            retained = []
            for ordinal, track in enumerate(clip.raw.get(collection) or []):
                row = {'reasonCode': 'draw.exclusive-layer-morph-omitted', 'featureId': 'draw/%s/%d' % (feature, ordinal),
                       'target': {'kind': 'Animation', 'index': clip_index}}
                if scope.allow(row, lambda _: 'outside source selection') is None:
                    omitted.add((domain, ordinal))
                    omissions.append({'clip': clip_index, 'collection': collection, 'ordinal': ordinal})
                else:
                    retained.append(track)
            raw[collection] = retained
        clip.raw = raw
        for key in list(clip.drivers):
            clip.drivers[key] = [driver for driver in clip.drivers[key] if (driver.domain, driver.index) not in omitted]
            if not clip.drivers[key]:
                del clip.drivers[key]
    return animation, omissions


def compare(result, glb, dump, sample):
    mode = sample.get('layerSelection', 'Default')
    source, omissions = selected_animation(dump, mode)
    animations = anim_glb.GlbAnimations(glb)
    rows, _ = hop_b_anim.glb_rows(sample, glb)
    # Membership derives source ordinals before animation material targets are resolved.
    selected = hop_b.selected_draw_membership(dump, mode)
    maps = {'mesh_map': {i: m for i, m in enumerate(selected['meshes'])},
            'primitive_map': {(i, p): (m, original) for i, m in enumerate(selected['meshes'])
                              for p, original in enumerate(selected['primitives'][m])},
            'material_map': {i: m for i, m in enumerate(selected['materials'])},
            'skin_map': {i: skin for i, skin in enumerate(selected['skins'])}}
    pairing = hop_b.GlbDumpPairing(glb, dump, maps)
    pairs = hop_b_anim.check_clips(result, animations, source, [])
    coverage = result.check('animation source admission: exact clips and evaluable selected tracks')
    coverage.data['sourceDerivedOmissions'] = omissions
    seen = set()
    for _, index, _, _ in pairs:
        if index in seen:
            coverage.fail(Mismatch('animations/source/%d' % index, 'identity', 'source clip emitted more than once'))
        seen.add(index)
    for index, clip in enumerate(source.clips):
        if clip.unsupported:
            coverage.fail(Mismatch('animations/source/%d' % index, 'unverified', repr(clip.unsupported)))
        if clip.driven_keys() and index not in seen:
            coverage.fail(Mismatch('animations/source/%d' % index, 'missing', 'selected source clip has no output animation'))
    if coverage.passed is None:
        coverage.ok('%d source clips, %d independently omitted exclusive tracks' % (len(source.clips), len(omissions)))
    context = {'dontSample': [], 'sample': sample['id']}
    records = hop_b_anim.compare_channels(result, glb, animations, source, pairs, rows, pairing, context)
    hop_b_anim.check_coverage(result, glb, animations, source, pairs, records, context)
    strict = result.check('animation verification completeness: no unverified selected channels or properties')
    for record in records:
        if not record.compared:
            strict.fail(Mismatch(record.label, 'unverified', record.reason or 'no compared samples'))
    for animation, index, _, _ in pairs:
        compared_keys = {key for record in records
                         if record.compared and record.label.startswith('animations/%d ' % animation['index'])
                         for key in record.keys}
        for key in source.clips[index].driven_keys():
            if key not in compared_keys and key[0] in ('node', 'visibility') and hop_b_anim.glb_rest(animations, key) is None:
                strict.fail(Mismatch('animations/source/%d/%s' % (index, anim_dump.key_label(key)),
                                     'unverified', 'missing channel has no independently comparable rest value'))
        for channel in animation['channels']:
            target = hop_b_anim.resolve_target(channel, glb, animations, source, index, pairing)
            if not target.keys or not any(source.clips[index].drivers_of(key) for key in target.keys):
                strict.fail(Mismatch(channel.label, 'identity', 'channel has no selected source driver'))
    for check in result.checks:
        if check.name != hop_b_anim.CHECK_COVERAGE:
            continue
        for row in check.data.get('keys') or []:
            if 'not compared' in row.get('state', ''):
                strict.fail(Mismatch('animations/coverage', 'unverified', repr(row)))
    if strict.passed is None:
        strict.ok('%d channels independently compared; no unverified selected property' % len(records))
    return records, pairs, animations


def mutate(name, data, records, pairs, animations):
    if name == SHIFT:
        return hop_b_anim.mutate_key_shift(data, animations, pairs, records)[0]
    if not animations.animations or not any(animation['channels'] for animation in animations.animations):
        return None
    glb = Glb(data)
    document = copy.deepcopy(glb.json)
    document.pop('animations', None)
    return hop_b.rebuild_glb(document, glb.bin)


def control(name, data, dump, sample, pristine, records, pairs, animations, work):
    changed = mutate(name, data, records, pairs, animations)
    entry = {'name': name, 'detected': None, 'detail': 'not applicable: no discriminating selected animation channel'}
    if changed is None or not pristine.passed:
        return entry
    probe = HopResult('animation-control', sample['id'])
    compare(probe, Glb(changed), dump, sample)
    entry['detected'] = not probe.passed
    entry['detail'] = 'independent selected-animation comparison %s the mutation' % ('detected' if not probe.passed else 'MISSED')
    os.makedirs(work, exist_ok=True)
    path = os.path.join(work, 'remove-animation.glb' if name == REMOVE else 'shift-animation.glb')
    with open(path, 'wb') as stream:
        stream.write(changed)
    entry['files'] = {'glb': path, 'glbSha256': sha256_bytes(changed)}
    return entry


def run(sample, work):
    result = HopResult('target-animation', sample['id'])
    try:
        if not sample.get('glb') or not sample.get('dump'):
            raise OracleError('selected animation comparison requires GLB and source dump')
        with open(sample['glb'], 'rb') as stream:
            data = stream.read()
        dump = Dump(sample['dump'])
        records, pairs, animations = compare(result, Glb(data), dump, sample)
        for name in CONTROLS:
            result.controls.append(control(name, data, dump, sample, result, records, pairs, animations, work))
    except Exception as failure:
        result.error = '%s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result


def synthetic_control_exercise(name, work):
    import gate1b_synthetic
    artifacts = gate1b_synthetic.write_pristine_set(work)
    sample = dict(artifacts, id='synthetic selected animation', layerSelection='Default')
    result = run(sample, os.path.join(work, 'controls'))
    selected = next((item for item in result.controls if item['name'] == name), {})
    return {'control': name, 'detected': result.passed and selected.get('detected') is True,
            'pristinePassed': result.passed, 'verdict': selected.get('detected'),
            'detail': selected.get('detail') or result.error,
            'artifactSha256': artifacts['sha256'], 'workDir': work}

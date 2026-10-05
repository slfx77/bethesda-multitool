# SPDX-License-Identifier: 0BSD
"""Self-check of the gate-2 driver's gate-level policy on hand-built receipts, and of its synthetic dispatch for every hop.

Runs ``gate2_common.summarize`` (gate 1a's ``run_gate1a.summarize`` over the hops A, B, L, C, E and S) and
``gate2_common.markdown`` over hand-built sample receipts (no artifacts, no validator), so every rule is shown able to
fail. Exit status 1 on any failed expectation; ``--out <dir>`` also writes the results as JSON.

Cases: every hop passing with every control detected on the corpus reads PASS, and the per-hop table carries A and S;
a hop failing, a control not detected and an incomplete (memory-refused) sample each read FAIL; a partial sample whose
hops are not applicable keeps PASS; a never-reached hop-A control with the exercise forced to not detected, absent, raising
or detected on a set whose pristine check failed reads NEVER EXERCISED and FAIL, forced to detected reads EXERCISED
SYNTHETICALLY and PASS; gate 1a's module global ``HOPS`` is restored after every call and its summary of hops B, C and E
is the same as gate 2's on the same receipts (the policy is one function); the real dispatch carries every hop-A control
of both readers, both hop-S controls, hop B's image and UV controls (the textured set), its MASK, accessor and group
controls, hop C's record controls and its face flip, and hop E's UV swap (both through the hops' own ``run`` on gate 1a's
sets) to a detection, and returns None for a name no hop knows; a corpus that never reaches the face flip and the UV swap
reads EXERCISED SYNTHETICALLY and PASS through the real dispatch; and the real dispatch on DRIFTED sets (a dump value of
each reader's set, the textured set's PNG, the hop-C dump, the hop-E package) reads NOT detected, so ``summarize`` reads
NEVER EXERCISED and FAIL.
"""

import argparse
import copy
import json
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import gate2_common as common  # noqa: E402
import gate2_hop_b_images  # noqa: E402
import gate2_hop_ce_synthetic  # noqa: E402
import hop_b  # noqa: E402
import run_gate1a  # noqa: E402
import shadowkey_gate2_synthetic  # noqa: E402
import shadowkey_hop_a  # noqa: E402
import starfield_gate2_synthetic  # noqa: E402
import starfield_hop_a  # noqa: E402
import target_animation  # noqa: E402
from gate1a_common import load_json, sha256_file  # noqa: E402

FAILURES = []
RESULTS = []


def expect(condition, message):
    RESULTS.append({'check': message, 'passed': bool(condition)})
    if not condition:
        FAILURES.append(message)
        print('FAIL: ' + message)
    else:
        print('ok:   ' + message)


A_CONTROL = shadowkey_hop_a.CONTROL_SLOT_VERTEX
KEY_A = 'A: ' + A_CONTROL
KEY_CENSUS = 'A: ' + common.CONTROL_CENSUS
KEY_S = 'S: ' + common.CONTROL_SCOPE_GLB
FACE = 'one face index flipped in a copy of the package'
UV = 'one UV swapped in a copy of the package only'


def hop(name, controls, passed=True, error=None, checks=None):
    return {'hop': name, 'sample': 's', 'passed': passed, 'oracleValid': all(c.get('detected') is not False for c in controls),
            'error': error, 'traceback': None, 'checks': checks or [], 'controls': controls}


def control(name, detected):
    return {'name': name, 'detected': detected, 'detail': 'x'}


def receipts(a_states=(True, True), census_states=(True, True), a_passed=(True, True), incomplete=False, partial=False):
    out = []
    for i in range(len(a_states)):
        a_controls = [control(A_CONTROL, a_states[i]), control(common.CONTROL_CENSUS, census_states[i])]
        out.append({
            'sample': {'id': 'sample-%d' % i, 'reader': 'shadowkey'}, 'inputs': {}, 'missingArtifacts': ['glb'] if (incomplete or partial) else [],
            'partial': partial, 'memoryRefused': ['package'] if incomplete else [], 'complete': not incomplete,
            'hops': {
                'A': hop('A', a_controls, passed=a_passed[i]),
                'B': hop('B', [control(hop_b.CONTROL_TANGENT_W, True)]),
                'L': hop('L', [control(hop_b.CONTROL_TANGENT_W, True)]),
                'C': hop('C', [control(FACE, True)]),
                'E': hop('E', [control(UV, True)]),
                'S': hop('S', [control(common.CONTROL_SCOPE_GLB, True), control(common.CONTROL_SCOPE_PACKAGE, True)]),
            }})
    return out


def forced(detected, pristine_passed=True):
    calls = []

    def exercise(hop_name, control_name):
        calls.append((hop_name, control_name))
        return {'detected': detected, 'detail': 'forced %r' % detected, 'expectedMismatchWhere': 'meshes/0/positions',
                'artifactSha256': {'dump': 'aa'}, 'pristinePassed': pristine_passed,
                'pristineChecks': [{'name': 'A1 fields: x', 'status': 'pass' if pristine_passed else 'fail', 'detail': None, 'firstMismatch': None}]}
    exercise.calls = calls
    return exercise


def receipt_for(summary):
    return {'manifest': {'path': 'm', 'sha256': '0', 'samples': summary['samples'], 'subset': False}, 'started': 't0', 'finished': 't1',
            'tools': {}, 'summary': summary, 'samples': [], 'gate': {'reader': 'shadowkey'}}


def policy():
    saved = run_gate1a.HOPS
    # 1. Everything passes on the corpus.
    summary = common.summarize(receipts(), forced(True))
    md = common.markdown(receipt_for(summary), shadowkey_hop_a.RECEIPT_TITLE)
    expect(summary['allPassed'] is True and sorted(summary['hops']) == ['A', 'B', 'C', 'E', 'L', 'S'] and 'Overall: **PASS**' in md
           and md.startswith('# ' + shadowkey_hop_a.RECEIPT_TITLE) and '| A | 2 | 0 | 0 |' in md and '| S | 2 | 0 | 0 |' in md,
           'all hops pass, every control detected: PASS, the per-hop table carries A and S')
    expect(run_gate1a.HOPS == saved, 'run_gate1a.HOPS is restored after the gate-2 summary: %r' % (run_gate1a.HOPS,))
    expect(all(not summary['controls'][key]['neverReachedByCorpus'] for key in summary['controls']), 'no control is exercised synthetically when the corpus reached it')
    # 2. A hop-A artifact failure fails the gate.
    summary = common.summarize(receipts(a_passed=(True, False)), forced(True))
    expect(summary['allPassed'] is False and summary['hops']['A']['samplesFailed'] == 1, 'a hop-A failure: FAIL')
    # 3. A hop-A control not detected: NOT DETECTED, its hop invalid, FAIL, never exercised synthetically.
    calls = forced(True)
    summary = common.summarize(receipts(a_states=(True, False)), calls)
    expect(summary['allPassed'] is False and run_gate1a.control_status(summary['controls'][KEY_A]) == 'NOT DETECTED'
           and summary['hops']['A']['samplesInvalid'] == 1 and calls.calls == [], 'a not-detected hop-A control: NOT DETECTED, hop invalid, FAIL')
    # 4. Never reached: forced not detected, absent, raising, detected on a drifted set -> NEVER EXERCISED; forced detected -> EXERCISED.
    never = receipts(a_states=(None, None))
    for label, exercise in (('forced not detected', forced(False)), ('no exercise', lambda h, n: None), ('detected on a drifted set', forced(True, False))):
        summary = common.summarize(copy.deepcopy(never), exercise)
        expect(summary['allPassed'] is False and run_gate1a.control_status(summary['controls'][KEY_A]) == 'NEVER EXERCISED',
               'never-reached hop-A control, %s: NEVER EXERCISED, FAIL' % label)

    def raising(h, n):
        raise RuntimeError('boom')
    summary = common.summarize(copy.deepcopy(never), raising)
    expect(summary['allPassed'] is False and 'boom' in summary['controls'][KEY_A]['syntheticExercise']['detail'], 'an exercise that raises: NEVER EXERCISED')
    calls = forced(True)
    summary = common.summarize(copy.deepcopy(never), calls)
    md = common.markdown(receipt_for(summary), shadowkey_hop_a.RECEIPT_TITLE)
    expect(summary['allPassed'] is True and run_gate1a.control_status(summary['controls'][KEY_A]).startswith('EXERCISED SYNTHETICALLY')
           and calls.calls == [('A', A_CONTROL)] and 'synthetic exercise detected: forced True' in md,
           'never-reached hop-A control forced detected: EXERCISED SYNTHETICALLY, PASS, exercised once')
    # 5. Incomplete and partial samples.
    summary = common.summarize(receipts(incomplete=True), forced(True))
    expect(summary['allPassed'] is False and summary['samplesIncomplete'] == 2, 'a memory-refused (incomplete) sample: FAIL')
    summary = common.summarize(receipts(partial=True), forced(True))
    expect(summary['allPassed'] is True and summary['samplesPartial'] == 2, 'a partial sample (declared by the manifest): PASS')
    # Refusal belongs to one producing command. It cannot waive unrelated artifacts.
    partial = {'id': 'refused', 'partial': True, 'partialReasons': ['convert: Unsupported: source geometry']}
    entry = common.hop_a_entry(partial, None, None, '')
    expect(entry['passed'] is False, 'a convert refusal cannot waive a missing source dump')
    entry = common.hop_b_entry(partial, None, '')
    expect(entry['passed'] is True and entry['checks'][0]['status'] == 'not-applicable',
           'a matching convert refusal records the missing default GLB as not applicable')
    entry = common.hop_b_entry(dict(partial, partialReasons=['convertAll: Unsupported: source layers']), None, '')
    expect(entry['passed'] is False, 'an all-layer refusal cannot waive a missing default GLB')
    entry = common.hop_b_entry(dict(partial, memoryRefused=['convert']), None, '')
    expect(entry['passed'] is False, 'memory refusal never substitutes for a supported source refusal')
    entry = common.hop_l_entry(partial, None, '')
    expect(entry['passed'] is False, 'a default refusal cannot waive a missing all-layer GLB')
    all_refused = dict(partial, partialReasons=partial['partialReasons'] + ['convertAll: Unsupported: source geometry'])
    entry = common.hop_l_entry(all_refused, None, '')
    expect(entry['passed'] is True and entry['checks'][0]['status'] == 'not-applicable',
           'both independently refused GLB commands retain their explicit refusal boundary')
    entry = common.hop_l_entry(dict(all_refused, glb='produced-default.glb'), None, '')
    expect(entry['passed'] is False, 'a produced default GLB requires the additional all-layer artifact')
    # 6. The policy is gate 1a's: B, C and E summarized identically by both drivers.
    base = receipts()
    one_a = copy.deepcopy(base)
    for entry in one_a:
        entry['hops'] = {k: v for k, v in entry['hops'].items() if k in ('B', 'C', 'E')}
    gate1a_summary = run_gate1a.summarize(one_a, forced(True))
    gate2_summary = common.summarize(copy.deepcopy(base), forced(True))
    same = all(gate1a_summary['hops'][h] == gate2_summary['hops'][h] for h in ('B', 'C', 'E')) and all(
        gate1a_summary['controls'][k] == gate2_summary['controls'][k] for k in gate1a_summary['controls'])
    expect(same, 'hops B, C and E: gate 1a\'s summary and gate 2\'s agree on the same receipts')


def dispatch():
    work = tempfile.mkdtemp(prefix='gate2-runner-dispatch-')
    for reader in (shadowkey_hop_a, starfield_hop_a):
        exercise = common.synthetic_dispatcher(reader, os.path.join(work, reader.READER))
        names = (shadowkey_hop_a.SLOT_CONTROLS + shadowkey_hop_a.ZONE_CONTROLS) if reader is shadowkey_hop_a else starfield_hop_a.CONTROLS
        for name in dict.fromkeys(names):
            ex = exercise('A', name)
            expect(ex is not None and ex['detected'] is True and ex['pristinePassed'] is True and run_gate1a.synthetic_exercise_detected(ex),
                   '%s real dispatch, hop A, %s: detected (%s)' % (reader.READER, name, ex and ex['detail'][:160]))
        for name in (common.CONTROL_SCOPE_GLB, common.CONTROL_SCOPE_PACKAGE):
            ex = exercise('S', name)
            expect(ex is not None and run_gate1a.synthetic_exercise_detected(ex), '%s real dispatch, hop S, %s: detected' % (reader.READER, name))
    exercise = common.synthetic_dispatcher(shadowkey_hop_a, os.path.join(work, 'gate1a'))
    for hop_name in ('B', 'L'):
        for name in target_animation.CONTROLS:
            ex = exercise(hop_name, name)
            expect(ex is not None and run_gate1a.synthetic_exercise_detected(ex),
                   'real dispatch, hop %s, %s: detected' % (hop_name, name))
    for name in gate2_hop_b_images.IMAGE_CONTROLS + (hop_b.CONTROL_MASK, hop_b.CONTROL_TANGENT_W, hop_b.CONTROL_PLACEHOLDER,
                                                     hop_b.CONTROL_TANGENT_PLACEHOLDER, hop_b.CONTROL_GROUP):
        ex = exercise('B', name)
        expect(ex is not None and run_gate1a.synthetic_exercise_detected(ex), 'real dispatch, hop B, %s: detected (%s)' % (name, ex and ex['detail'][:160]))
    import package_records
    for name in package_records.STATIC_CONTROL_ORDER:
        ex = exercise('C', name)
        expect(ex is not None and run_gate1a.synthetic_exercise_detected(ex), 'real dispatch, hop C, %s: detected' % name)
    for hop_name, name in (('C', FACE), ('E', UV)):
        ex = exercise(hop_name, name)
        expect(ex is not None and ex['atExpectedLabel'] is True and run_gate1a.synthetic_exercise_detected(ex),
               "real dispatch, hop %s, %s: detected through the hop's own run (%s)" % (hop_name, name, ex and ex['detail'][:160]))
    expect(exercise('B', 'not a control') is None and exercise('C', 'not a control') is None and exercise('E', 'not a control') is None,
           'real dispatch: an unknown hop-B, hop-C or hop-E control has no synthetic exercise')
    never = receipts()
    for entry in never:
        entry['hops']['C']['controls'] = [control(FACE, None)]
        entry['hops']['E']['controls'] = [control(UV, None)]
    summary = common.summarize(never, common.synthetic_dispatcher(shadowkey_hop_a, os.path.join(work, 'never-ce')))
    expect(summary['allPassed'] is True and all(run_gate1a.control_status(summary['controls'][key]).startswith('EXERCISED SYNTHETICALLY')
                                                for key in ('C: ' + FACE, 'E: ' + UV)),
           'a corpus that never reaches the face flip and the UV swap: EXERCISED SYNTHETICALLY, PASS')
    expect(exercise('A', 'not a control') is None and exercise('S', 'not a control') is None, 'real dispatch: an unknown hop-A or hop-S control returns None')


def drifted():
    work = tempfile.mkdtemp(prefix='gate2-runner-drift-')
    # Shadowkey: a slot set whose dump states one frame too many in its header row; a zone set whose first placement's
    # matrix is a quarter turn off.
    real_slot = shadowkey_gate2_synthetic.write_set

    def drifted_shadowkey(work_dir, kind):
        artifacts = real_slot(work_dir, kind)
        envelope = load_json(artifacts['dump'])
        document = envelope['document']
        if kind == 'slot':
            row = next(r for r in document['nativeStates'] if r['kind'] == shadowkey_hop_a.HEADER_KIND)
            payload = json.loads(row['payloadJson'])
            payload['frames'] += 1
            row['payloadJson'] = json.dumps(payload)
        else:
            node = next(n for n in document['nodes'] if n['name'].startswith('ent:'))
            node['localTransform'][0], node['localTransform'][1] = node['localTransform'][1], node['localTransform'][0]
        common.write_json(artifacts['dump'], envelope)
        artifacts['sha256']['dump'] = sha256_file(artifacts['dump'])
        return artifacts
    for name in (shadowkey_hop_a.CONTROL_SLOT_VERTEX, shadowkey_hop_a.CONTROL_ZONE_VERTEX):
        ex = shadowkey_hop_a.synthetic_control_exercise(name, os.path.join(work, common.safe_name(name, 40)), builder=drifted_shadowkey)
        expect(ex['verdict'] is True and ex['detected'] is False and ex['pristinePassed'] is False and not run_gate1a.synthetic_exercise_detected(ex),
               'Shadowkey drifted set, %s: the verdict is a detection but the exercise reads NOT detected (%s)' % (name, ex['detail'][-160:]))
    real_mesh = starfield_gate2_synthetic.write_set

    def drifted_starfield(work_dir):
        artifacts = real_mesh(work_dir)
        envelope = load_json(artifacts['dump'])
        envelope['document']['units']['metersPerUnit'] = 0.5
        common.write_json(artifacts['dump'], envelope)
        return artifacts
    ex = starfield_hop_a.synthetic_control_exercise(starfield_hop_a.CONTROL_VERTEX, os.path.join(work, 'starfield'), builder=drifted_starfield)
    expect(ex['verdict'] is True and ex['detected'] is False and ex['pristinePassed'] is False,
           'Starfield drifted set (units 0.5): the exercise reads NOT detected (%s)' % ex['detail'][-160:])
    real_textured = gate2_hop_b_images.write_textured_set

    def drifted_textured(work_dir):
        artifacts = real_textured(work_dir)
        import numpy as np
        rgba, _ = gate2_hop_b_images.dds_decode.decode(gate2_hop_b_images.bc1_dds())
        rgba = np.array(rgba)
        rgba[0, 0] = (rgba[0, 0].astype(np.int32) + 64) % 256
        glb_bytes = gate2_hop_b_images.textured_glb(gate2_hop_b_images.png_of(rgba))
        common.write_bytes(artifacts['paths']['glb'], glb_bytes)
        artifacts['glbBytes'] = glb_bytes
        return artifacts
    ex = gate2_hop_b_images.synthetic_control_exercise(gate2_hop_b_images.CONTROL_BC1, os.path.join(work, 'images'), builder=drifted_textured)
    expect(ex['verdict'] is True and ex['detected'] is False and ex['pristinePassed'] is False,
           'textured drifted set (one PNG texel off): the BC1 exercise reads NOT detected (%s)' % ex['detail'][-160:])
    # Hop C and hop E: the hop-C dump with one position moved (the pristine stream check fails) and the hop-E package
    # with one u moved (the pristine geometry check fails); the exercises read NOT detected whatever the verdict.

    def drifted_face(work_dir):
        artifacts = gate2_hop_ce_synthetic.face_flip_set(work_dir)
        envelope = load_json(artifacts['sample']['dump'])
        vertex = envelope['document']['meshes'][0]['primitives'][0]['vertices'][0]
        vertex['position'][0] = vertex['position'][0] + 1.0
        common.write_json(artifacts['sample']['dump'], envelope)
        artifacts['sha256']['dump'] = sha256_file(artifacts['sample']['dump'])
        return artifacts

    def drifted_uv(work_dir):
        import numpy as np
        from package_reader import mutate_package
        artifacts = gate2_hop_ce_synthetic.uv_swap_set(work_dir)
        target = os.path.join(work_dir, 'package-drifted.zip')

        def mutate(name, data):
            if not name.endswith('.uv0.bin'):
                return data
            values = np.frombuffer(data, dtype='<f4').copy()
            values[0] += 0.5
            return values.tobytes()
        mutate_package(artifacts['sample']['package'], target, mutate)
        artifacts['sample']['package'] = target
        artifacts['sha256']['package'] = sha256_file(target)
        return artifacts
    for hop_name, name, builder in (('C', FACE, drifted_face), ('E', UV, drifted_uv)):
        ex = gate2_hop_ce_synthetic.synthetic_control_exercise(hop_name, name, os.path.join(work, 'drift-' + hop_name), builder=builder)
        expect(ex['detected'] is False and ex['pristinePassed'] is False and not run_gate1a.synthetic_exercise_detected(ex),
               'hop %s drifted set: the %s exercise reads NOT detected (%s)' % (hop_name, name, ex['detail'][-160:]))
    # Through summarize: the drifted exercise leaves the never-reached control NEVER EXERCISED.
    summary = common.summarize(receipts(a_states=(None, None)), lambda h, n: shadowkey_hop_a.synthetic_control_exercise(
        n, os.path.join(work, 'summarize'), builder=drifted_shadowkey) if h == 'A' else None)
    expect(summary['allPassed'] is False and run_gate1a.control_status(summary['controls'][KEY_A]) == 'NEVER EXERCISED',
           'a drifted Shadowkey set through summarize: NEVER EXERCISED, FAIL')
    summary = common.summarize(receipts(a_states=(None, None)), lambda h, n: shadowkey_hop_a.synthetic_control_exercise(
        n, os.path.join(work, 'summarize-real')) if h == 'A' else None)
    expect(summary['allPassed'] is True and run_gate1a.control_status(summary['controls'][KEY_A]).startswith('EXERCISED SYNTHETICALLY'),
           'the real Shadowkey set through summarize: EXERCISED SYNTHETICALLY, PASS')


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--out')
    args = parser.parse_args(argv)
    policy()
    dispatch()
    drifted()
    if args.out:
        common.write_json(os.path.join(args.out, 'selfcheck_gate2_runner.json'),
                          {'checks': RESULTS, 'failed': FAILURES, 'passed': not FAILURES})
    if FAILURES:
        print('%d expectation(s) failed' % len(FAILURES))
        return 1
    print('all %d expectations hold' % len(RESULTS))
    return 0


if __name__ == '__main__':
    sys.exit(main())

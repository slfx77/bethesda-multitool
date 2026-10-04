# SPDX-License-Identifier: 0BSD
"""Self-check of the gate-1c driver's gate policy on hand-built receipts (exit 1 on any failed expectation).

``run_gate1c.gate_summary`` (``summarize`` plus the cross-sample gate control) and ``run_gate1c.markdown`` run over
receipts written by hand (no artifacts, no validator), the synthetic exercise injected, so every rule is shown able to
fail: a control no sample reached is EXERCISED SYNTHETICALLY only when its exercise reports detected with every pristine
check passing (forced not detected, forced detected on a set whose own pristine check failed, an exercise that is absent
and one that raises all read NEVER EXERCISED and fail the gate); a not-detected control reads NOT DETECTED and is never
exercised synthetically; a control a hop module declares but no sample reported is still owed (listed and exercised);
an incomplete sample, a memory-refused sample (even one declared partial) and a failed hop fail the gate; a partial
sample's missing artifacts do not; a hop whose checks are all not applicable reads 'not applicable', never PASS; the
evidence states G2 reads (passed, failed, invalid, not-applicable, absent); the cross-sample control (a byte-equal pair
with distinct ids passes and detects the content-derived ids; a pair sharing one id fails the gate; no pair falls back to
the synthetic pair); the markdown lists every Dropped row with its verdict and the overall line; and the real dispatch
(``default_synthetic_exercise``) carries every control a gate-1c module owes to a detection.

Usage: python selfcheck_gate1c_runner.py [--json <out.json>]
"""

import json
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(1, os.path.join(os.path.dirname(HERE), 'gate1a'))

import hop_a6  # noqa: E402
import hop_g2  # noqa: E402
import run_gate1a  # noqa: E402
import run_gate1c as runner  # noqa: E402

FAILURES = []
RESULTS = []
A6_UV = hop_a6.CONTROL_UV_BYTE
KEY_A6_UV = 'A6: ' + A6_UV


def expect(condition, message):
    RESULTS.append({'ok': bool(condition), 'message': message})
    if not condition:
        FAILURES.append(message)
        print('FAIL: ' + message)
    else:
        print('ok:   ' + message)


def hop(name, controls=(), passed=True, error=None, checks=None):
    return {'hop': name, 'sample': 's', 'passed': passed, 'oracleValid': all(c.get('detected') is not False for c in controls),
            'error': error, 'traceback': None, 'checks': checks if checks is not None else [{'name': name + ' check', 'status': 'pass' if passed else 'fail',
                                                                                         'detail': None, 'firstMismatch': None, 'data': {}}],
            'controls': list(controls)}


def control(name, detected):
    return {'name': name, 'detected': detected, 'detail': 'x'}


def receipt(sample_id, a6_states=None, complete=True, partial=False, failed_hop=None, sha='aa', domain=None, dropped=()):
    """One sample receipt with every owed control detected except the A6 control, whose state is ``a6_states``."""
    hops = {}
    for name, names in runner.OWED_CONTROLS.items():
        states = [True] * len(names)
        if name == 'A6':
            states = [a6_states]
        hops[name] = hop(name, [control(n, s) for n, s in zip(names, states)], passed=(failed_hop != name))
    hops['G2']['checks'] = [{'name': hop_g2.CHECK_DOMAIN, 'status': 'pass', 'detail': None, 'firstMismatch': None,
                             'data': {'sourceDomainId': domain or ('id-' + sample_id)}},
                            {'name': hop_g2.CHECK_GLB, 'status': 'pass', 'detail': None, 'firstMismatch': None,
                             'data': {'dropped': list(dropped)}}]
    return {'sample': {'id': sample_id, 'sha256': sha, 'role': 'design'}, 'inputs': {}, 'hops': hops, 'missingArtifacts': [],
            'partial': partial, 'memoryRefused': [], 'complete': complete}


def forced(detected, pristine=True):
    calls = []

    def exercise(hop_name, control_name):
        calls.append((hop_name, control_name))
        return {'detected': detected, 'detail': 'forced %r' % detected, 'expectedMismatchWhere': 'w', 'artifactSha256': {},
                'pristinePassed': pristine, 'pristineChecks': [{'name': 'p', 'status': 'pass' if pristine else 'fail'}]}
    exercise.calls = calls
    return exercise


def doc(summary, receipts=()):
    return {'manifest': {'path': 'm', 'sha256': '0', 'samples': summary['samples'], 'subset': False}, 'started': 't0', 'finished': 't1',
            'scope': {'path': 'g2_scope.json', 'sha256': '1', 'allowed': ['x']}, 'tools': {}, 'summary': summary, 'samples': list(receipts)}


def main(argv):
    import argparse
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--json')
    args = parser.parse_args(argv[1:])

    # 1. Never reached, forced NOT detected: NEVER EXERCISED and the gate fails.
    receipts = [receipt('a', None), receipt('b', None, sha='bb')]
    exercise = forced(False)
    summary = runner.gate_summary(receipts, exercise)
    entry = summary['controls'][KEY_A6_UV]
    expect(summary['allPassed'] is False and entry['neverExercised'] is True and run_gate1a.control_status(entry) == 'NEVER EXERCISED',
           'a never-reached control forced not detected reads NEVER EXERCISED and fails the gate')
    expect(exercise.calls == [('A6', A6_UV)], 'the exercise ran exactly once, for the never-reached control: %r' % exercise.calls)
    md = runner.markdown(doc(summary, receipts))
    expect(('| %s | 0 | 0 | 2 | NEVER EXERCISED |' % KEY_A6_UV) in md and 'Overall: **FAIL**' in md, 'the markdown row reads NEVER EXERCISED and overall FAIL')

    # 2. Forced detected: EXERCISED SYNTHETICALLY and the gate passes.
    summary = runner.gate_summary(receipts, forced(True))
    entry = summary['controls'][KEY_A6_UV]
    expect(summary['allPassed'] is True and run_gate1a.control_status(entry).startswith('EXERCISED SYNTHETICALLY'),
           'a never-reached control forced detected reads EXERCISED SYNTHETICALLY and the gate passes: %s' % run_gate1a.control_status(entry))
    md = runner.markdown(doc(summary, receipts))
    expect('Overall: **PASS**' in md, 'the markdown overall line reads PASS')

    # 3. Detected on a set whose own pristine check failed, absent, raising: NEVER EXERCISED.
    summary = runner.gate_summary(receipts, forced(True, pristine=False))
    expect(summary['allPassed'] is False and summary['controls'][KEY_A6_UV]['neverExercised'] is True,
           'an exercise reported detected on a failed pristine set does not stand in (NEVER EXERCISED)')
    summary = runner.gate_summary(receipts, lambda h, n: None)
    expect(summary['allPassed'] is False and summary['controls'][KEY_A6_UV]['neverExercised'] is True, 'no exercise for a never-reached control: NEVER EXERCISED')

    def raises(h, n):
        raise RuntimeError('boom')
    summary = runner.gate_summary(receipts, raises)
    expect(summary['allPassed'] is False and summary['controls'][KEY_A6_UV]['syntheticExercise']['detected'] is False,
           'an exercise that raises reads not detected, never a crash')

    # 4. A not-detected control: NOT DETECTED, never exercised synthetically.
    exercise = forced(True)
    summary = runner.gate_summary([receipt('a', False), receipt('b', True, sha='bb')], exercise)
    expect(summary['allPassed'] is False and run_gate1a.control_status(summary['controls'][KEY_A6_UV]) == 'NOT DETECTED'
           and ('A6', A6_UV) not in exercise.calls, 'a control not detected on one sample reads NOT DETECTED and is not exercised synthetically')
    summary = runner.gate_summary([receipt('a', True), receipt('b', None, sha='bb')], forced(False))
    expect(summary['allPassed'] is True and run_gate1a.control_status(summary['controls'][KEY_A6_UV]) == 'ok',
           'a control detected on one sample and not applicable on another reads ok')

    # 5. Owed controls: a hop no sample reported still owes its controls.
    bare = receipt('a', True)
    del bare['hops']['basis']
    exercise = forced(True)
    summary = runner.gate_summary([bare], exercise)
    owed = 'basis: ' + runner.OWED_CONTROLS['basis'][0]
    expect(owed in summary['controls'] and ('basis', runner.OWED_CONTROLS['basis'][0]) in exercise.calls,
           'a control owed by a hop no sample reported is listed and exercised')
    summary = runner.gate_summary([bare], forced(False))
    expect(summary['allPassed'] is False, 'an owed control whose exercise is not detected fails the gate')

    # 6. Incomplete, memory-refused, partial and failed samples.
    summary = runner.gate_summary([receipt('a', True, complete=False)], forced(True))
    expect(summary['allPassed'] is False and summary['samplesIncomplete'] == 1, 'an incomplete sample fails the gate')
    summary = runner.gate_summary([receipt('a', True, failed_hop='A4x')], forced(True))
    expect(summary['allPassed'] is False and summary['hops']['A4x']['samplesFailed'] == 1, 'a failed hop fails the gate')
    present = {k: {'path': k, 'sha256': 'x'} for k in ('glb', 'package', 'dump', 'fidelity', 'info', 'payload')}
    absent = dict(present, glb={'path': None, 'missing': True})
    expect(runner.completeness({'role': 'design'}, present) == ([], True), 'every artifact present: complete')
    expect(runner.completeness({'role': 'design'}, absent) == (['glb'], False), 'a missing GLB on a sample not declared partial: incomplete')
    expect(runner.completeness({'role': 'design', 'partial': True}, absent) == (['glb'], True), 'a missing GLB on a partial sample: complete')
    expect(runner.completeness({'role': 'design', 'partial': True, 'memoryRefused': ['convert']}, absent)[1] is False,
           'a memory-refused command leaves the sample incomplete even when it is declared partial')
    expect(runner.completeness({'role': 'declined-control'}, {'info': {'path': 'i'}}) == ([], True), 'a decline row needs only its info JSON')

    # 7. Hop states and evidence states.
    not_applicable = {'checks': [{'status': 'not-applicable'}], 'controls': [], 'passed': True, 'error': None}
    expect(runner.hop_state(not_applicable) == 'not applicable', "a hop whose checks are all not applicable reads 'not applicable', not PASS")
    states = [runner.evidence_state(e) for e in (hop('A6'), hop('A6', passed=False), hop('A6', [control('c', False)]), not_applicable, None,
                                                hop('A6', error='x'))]
    expect(states == ['passed', 'failed', 'invalid', 'not-applicable', 'absent', 'failed'],
           'evidence states: passed, failed, invalid, not-applicable, absent, failed on an error: %r' % states)

    # 8. The cross-sample gate control.
    pair = [receipt('a', True, sha='same', domain='x#1'), receipt('b', True, sha='same', domain='x#2')]
    summary = runner.gate_summary(pair, forced(True))
    expect(summary['allPassed'] is True and summary['gateControls'][runner.GATE_CONTROL_CROSS]['detected'] is True and summary['crossSample']['pairs'] == 1,
           'a byte-equal pair with distinct point domains passes and the content-derived control is detected')
    collide = [receipt('a', True, sha='same', domain='x'), receipt('b', True, sha='same', domain='x')]
    summary = runner.gate_summary(collide, forced(True))
    expect(summary['allPassed'] is False and summary['crossSample']['findings'], 'a byte-equal pair sharing one point domain fails the gate')
    summary = runner.gate_summary([receipt('a', True, sha='a1'), receipt('b', True, sha='b1')], forced(True))
    control_entry = summary['gateControls'][runner.GATE_CONTROL_CROSS]
    expect(control_entry['detected'] is True and 'exercised synthetically' in control_entry['detail'],
           'with no byte-equal pair the cross-sample control is exercised on the synthetic pair')
    summary = runner.gate_summary([receipt('a', True, sha='a1')], forced(True), synthetic_cross=False)
    expect(summary['allPassed'] is False, 'a cross-sample control left unexercised (no pair, no synthetic pair) fails the gate')

    # 9. The markdown lists every Dropped row with its verdict.
    dropped = [{'target': {'kind': 'Primitive', 'index': 0, 'primitiveIndex': 0}, 'featureId': 'geometry/source-faces', 'allowed': True,
                'reasonCode': 'geometry.source-polygon-topology-omitted', 'why': None, 'evidence': {'A6': 'passed'}},
               {'target': {'kind': 'Primitive', 'index': 0, 'primitiveIndex': 0}, 'featureId': 'geometry/source-purpose', 'allowed': False,
                'reasonCode': 'geometry.source-purpose-omitted', 'why': 'reason not in the enumeration', 'evidence': None}]
    receipts = [receipt('a', True, dropped=dropped)]
    md = runner.markdown(doc(runner.gate_summary(receipts, forced(True)), receipts))
    expect('Dropped geometry.source-polygon-topology-omitted geometry/source-faces' in md and 'allowed (evidence' in md
           and 'REFUSED: reason not in the enumeration' in md, 'the markdown lists every Dropped row with its verdict')

    # 10. The real dispatch carries every owed control to a detection.
    work = tempfile.mkdtemp(prefix='gate1c-selfcheck-runner-')
    missed = []
    for hop_name, names in runner.OWED_CONTROLS.items():
        for name in names:
            exercise = runner.default_synthetic_exercise(hop_name, name, work)
            if not run_gate1a.synthetic_exercise_detected(exercise):
                missed.append('%s: %s (%s)' % (hop_name, name, (exercise or {}).get('detail')))
    expect(not missed, 'the real dispatch exercises every owed gate-1c control to a detection with its pristine checks passing: %r' % missed)
    exercise = runner.default_synthetic_exercise('B', 'MASK alpha cutoff written as T/255 in a copy of the GLB', work)
    expect(run_gate1a.synthetic_exercise_detected(exercise), "the real dispatch hands gate 1a's own hop-B controls to gate 1a's exercise")
    expect(runner.default_synthetic_exercise('E', 'one UV swapped in a copy of the package only', work) is None,
           "a gate-1a control without a synthetic exercise (the UV swap) has none here either")

    print('%d expectations, %d failed' % (len(RESULTS), len(FAILURES)))
    if args.json:
        with open(args.json, 'w', encoding='utf-8') as handle:
            json.dump({'expectations': RESULTS, 'failed': FAILURES}, handle, indent=1)
    return 1 if FAILURES else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))

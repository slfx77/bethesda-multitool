# SPDX-License-Identifier: 0BSD
"""Gate 1c driver: the XnGine ``.3D`` and Redguard ``.3DC`` readers end to end, over a produced-artifacts manifest.

Usage:
    python run_gate1c.py <artifacts.json> --out <receipt directory> [--validator <gltf_validator.exe>]
                         [--shared <Multitool.Shared root>] [--scope <g2_scope.json>] [--limit N] [--filter substring]

The manifest is what ``produce_gate1c.ps1`` writes (schema ``gate1c-artifacts/1``, a superset of gate 1a's
``gate1a-artifacts/1``: per sample id, name, role, game, container kind, entry, directory index, the cover pins, the
payload file the resolution wrote, the data roots and ROB stem, and the paths glb, package, dump, fidelity and info, any
of which may be null when its command failed; ``exitCodes``, ``partial``, ``partialReasons`` and ``memoryRefused`` as in
gate 1a). Hops per sample (cut-1c plan sections 8 and 9):

* A6 (static ``.3D``) or A7 (``.3DC``): the dump against the independent probe (``hop_a6``, ``hop_a7``);
* A2: the coverage census against the probe's element list (``hop_a2``);
* A3x: the triangles and UVs against the legacy decomposition restated (``hop_a3x``, ``legacy_uv``);
* A4x: images, palettes and materials against the texture oracle, and every PNG both writers embed (``hop_a4x``);
* B, C, E: gate 1a's hops with the image comparisons an inspection dump cannot feed (``hop_x``);
* basis: the synthetic Y-down chiral record through both writers, its orientation and its chirality (the map from the
  record to the dump, the GLB and the package measured proper) (the ``basis`` sample only; ``hop_basis``);
* G2: the Dropped-row enumeration against ``g2_scope.json`` with the reader evidence per reason, the point domains, the
  ``mesh info`` vertex count and the reader selection (``hop_g2``);
* decline: a decline control is declined as the plan says (decline rows only; ``hop_decline``).

Gate-level: occurrences with byte-equal payloads must carry distinct point domains (``hop_g2.cross_sample``), with its
control. Verdicts and the control policy are gate 1a's, reused unchanged (``run_gate1a.synthetic_exercise_detected``,
``control_status``, ``synthetic_exercise_line``, ``hop_status``, ``control_state``): a hop ``passed`` speaks for the
artifact, ``oracleValid`` for its controls; a control no sample reached is exercised synthetically
(``gate1c_exercises.exercise``, or gate 1a's own exercises for its hop-B and hop-C controls) and stands in only when
detected with every pristine check on its synthetic set passing; otherwise it is NEVER EXERCISED and the gate fails. A
missing artifact on a sample not declared partial, and any sample with a memory-refused command, fail the gate. Every
Dropped row stays listed in the receipt with its verdict. The receipt directory receives ``receipt.json``,
``receipt.md`` and one ``samples/NNNN_<id>/result.json`` per sample as soon as it completes.
"""

import argparse
import datetime
import glob
import json
import os
import subprocess
import sys
import traceback

HERE = os.path.dirname(os.path.abspath(__file__))
GATE1A = os.path.join(os.path.dirname(HERE), 'gate1a')
for path in (HERE, GATE1A):
    if path not in sys.path:
        sys.path.insert(0, path)

import gate1c_common as common  # noqa: E402
import gate1c_exercises  # noqa: E402
import hop_a2  # noqa: E402
import hop_a3x  # noqa: E402
import hop_a4x  # noqa: E402
import hop_a6  # noqa: E402
import hop_a7  # noqa: E402
import hop_basis  # noqa: E402
import hop_decline  # noqa: E402
import hop_g2  # noqa: E402
import hop_x  # noqa: E402
import run_gate1a  # noqa: E402
from gate1a_common import HopResult, OracleError, load_json, sha256_file, tool_versions  # noqa: E402

HOPS = ('A6', 'A7', 'A2', 'A3x', 'A4x', 'B', 'C', 'E', 'basis', 'G2', 'decline')
EVIDENCE_HOPS = ('A6', 'A7', 'A2', 'A3x', 'A4x')
# Every control a gate-1c module declares: owed by the gate even when no sample reached its hop.
OWED_CONTROLS = {'A6': hop_a6.CONTROL_ORDER, 'A7': hop_a7.CONTROL_ORDER, 'A2': hop_a2.CONTROL_ORDER,
                 'A3x': hop_a3x.CONTROL_ORDER, 'A4x': hop_a4x.CONTROL_ORDER, 'B': hop_x.B_CONTROLS_ADDED,
                 'C': hop_x.C_CONTROLS_ADDED, 'E': hop_x.E_CONTROLS_ADDED, 'basis': hop_basis.CONTROL_ORDER,
                 'G2': hop_g2.CONTROL_ORDER, 'decline': hop_decline.CONTROL_ORDER}
GATE_CONTROL_CROSS = 'G2: ' + hop_g2.CONTROL_CROSS


def not_applicable(hop, sample_id, detail):
    result = HopResult(hop, sample_id)
    result.check('%s inputs' % hop).skip(detail)
    return result.to_dict()


def hop_state(entry):
    """gate 1a's hop status, except that a hop whose checks are all not applicable (and which has no error) reads
    'not applicable'."""
    checks = entry.get('checks') or []
    if not entry.get('error') and checks and all(c['status'] == 'not-applicable' for c in checks):
        return 'not applicable'
    return run_gate1a.hop_status(entry)


def evidence_state(entry):
    """What G2 reads of an evidence hop: passed (every check passed or not applicable, at least one passed, valid
    oracle, no error), not-applicable, invalid (a control not detected), failed, or absent."""
    if entry is None:
        return 'absent'
    if entry.get('error'):
        return 'failed'
    statuses = [c['status'] for c in entry.get('checks') or []]
    if statuses and all(s == 'not-applicable' for s in statuses):
        return 'not-applicable'
    if not entry.get('passed'):
        return 'failed'
    if entry.get('oracleValid') is False:
        return 'invalid'
    return 'passed' if 'pass' in statuses else 'not-applicable'


def guarded(hop, sample_id, runner):
    """One hop's dict, or the error entry when the hop escaped its own guard."""
    try:
        value = runner()
        return value if isinstance(value, dict) else value.to_dict()
    except Exception as failure:  # noqa: BLE001 - never lose the samples already run
        return run_gate1a.hop_error_entry(hop, sample_id, 'driver caught %s: %s' % (type(failure).__name__, failure),
                                          traceback.format_exc())


def run_sample(sample, validator, work, scope):
    """Every hop over one sample (see the module docstring); returns {hop: dict}."""
    sample_id = sample['id']
    hops = {}
    partial = bool(sample.get('partial')) and not sample.get('memoryRefused')
    reasons = '; '.join(str(r) for r in (sample.get('partialReasons') or []))[:600]
    if sample.get('role') == 'declined-control':
        for hop in HOPS:
            hops[hop] = not_applicable(hop, sample_id, 'a decline control: only the decline hop applies')
        hops['decline'] = guarded('decline', sample_id, lambda: hop_decline.run(sample, os.path.join(work, 'decline')))
        return hops
    hops['decline'] = not_applicable('decline', sample_id, 'not a decline control')
    try:
        oracle = common.SampleOracle(sample)
    except OracleError as failure:
        for hop in HOPS:
            if hop != 'decline':
                hops[hop] = run_gate1a.hop_error_entry(hop, sample_id, 'no oracle context: %s' % failure)
        return hops
    basis = sample.get('role') == 'basis'
    for hop, module in (('A6', hop_a6), ('A7', hop_a7), ('A2', hop_a2), ('A3x', hop_a3x)):
        hops[hop] = guarded(hop, sample_id, lambda module=module, hop=hop: module.run(sample, oracle, os.path.join(work, 'hop-' + hop.lower())))
    if basis:
        hops['A4x'] = not_applicable('A4x', sample_id, 'the synthetic basis record has no companion textures')
    else:
        hops['A4x'] = guarded('A4x', sample_id, lambda: hop_a4x.run(sample, oracle, os.path.join(work, 'hop-a4x')))
    if sample.get('glb'):
        hops['B'] = guarded('B', sample_id, lambda: hop_x.run_b(sample, oracle, validator, os.path.join(work, 'hop-b')))
    elif partial:
        hops['B'] = not_applicable('B', sample_id, 'no GLB artifact (sample declared partial: %s)' % reasons)
    else:
        hops['B'] = run_gate1a.hop_error_entry('B', sample_id, 'no GLB artifact')
    if sample.get('package') or not partial:
        hops['C'] = guarded('C', sample_id, lambda: hop_x.run_c(sample, oracle, os.path.join(work, 'hop-c')))
    else:
        hops['C'] = not_applicable('C', sample_id, 'no package artifact (sample declared partial: %s)' % reasons)
    if (sample.get('glb') and sample.get('package')) or not partial:
        hops['E'] = guarded('E', sample_id, lambda: hop_x.run_e(sample, oracle, os.path.join(work, 'hop-e')))
    else:
        hops['E'] = not_applicable('E', sample_id, 'the GLB or the package is absent (sample declared partial: %s)' % reasons)
    if basis:
        hops['basis'] = guarded('basis', sample_id, lambda: hop_basis.run(sample, os.path.join(work, 'hop-basis')))
    else:
        hops['basis'] = not_applicable('basis', sample_id, 'only the synthetic basis sample runs the basis hop')
    evidence = {hop: evidence_state(hops.get(hop)) for hop in EVIDENCE_HOPS}
    hops['G2'] = guarded('G2', sample_id, lambda: hop_g2.run(sample, oracle, evidence, scope, os.path.join(work, 'hop-g2')))
    hops['G2']['evidence'] = evidence
    return hops


def default_synthetic_exercise(hop, control_name, work_root=None):
    work_dir = run_gate1a.synthetic_work_dir(work_root, hop, control_name) if work_root else None
    return gate1c_exercises.exercise(hop, control_name, work_dir)


def summarize(receipts, synthetic_exercise=default_synthetic_exercise, gate_controls=None):
    """The gate summary (gate 1a's policy; see the module docstring). ``gate_controls`` maps a gate-level control name
    to its dict; each must be detected, or exercised synthetically when the corpus has nothing to act on."""
    summary = {'samples': len(receipts), 'hops': {}, 'controls': {}, 'gateControls': {}, 'allPassed': True,
               'samplesIncomplete': sum(1 for r in receipts if not r['complete']),
               'samplesPartial': sum(1 for r in receipts if r['partial'])}
    if summary['samplesIncomplete']:
        summary['allPassed'] = False
    keys = {}
    for hop in HOPS:
        results = [r['hops'][hop] for r in receipts if hop in r['hops']]
        applicable = [h for h in results if hop_state(h) != 'not applicable']
        checks = [c for h in results for c in h['checks']]
        summary['hops'][hop] = {
            'samplesApplicable': len(applicable),
            'samplesPassed': sum(1 for h in applicable if h['passed']),
            'samplesFailed': sum(1 for h in applicable if not h['passed']),
            'samplesInvalid': sum(1 for h in applicable if h.get('oracleValid') is False),
            'samplesNotApplicable': len(results) - len(applicable),
            'checksPassed': sum(1 for c in checks if c['status'] == 'pass'),
            'checksFailed': sum(1 for c in checks if c['status'] == 'fail'),
            'errors': sum(1 for h in results if h.get('error')),
        }
        counts = summary['hops'][hop]
        if counts['samplesFailed'] or counts['samplesInvalid']:
            summary['allPassed'] = False
        for h in results:
            for control in h['controls']:
                key = hop + ': ' + control['name']
                entry = summary['controls'].setdefault(key, {'detected': 0, 'notDetected': 0, 'notApplicable': 0})
                keys[key] = (hop, control['name'])
                if control.get('detected') is True:
                    entry['detected'] += 1
                elif control.get('detected') is False:
                    entry['notDetected'] += 1
                    summary['allPassed'] = False
                else:
                    entry['notApplicable'] += 1
    for hop, names in OWED_CONTROLS.items():
        for name in names:
            key = hop + ': ' + name
            if key not in summary['controls']:
                summary['controls'][key] = {'detected': 0, 'notDetected': 0, 'notApplicable': 0}
                keys[key] = (hop, name)
    for key, entry in summary['controls'].items():
        hop, name = keys[key]
        entry['neverReachedByCorpus'] = entry['detected'] == 0 and entry['notDetected'] == 0
        entry['syntheticExercise'] = None
        if entry['neverReachedByCorpus'] and synthetic_exercise is not None:
            try:
                entry['syntheticExercise'] = synthetic_exercise(hop, name)
            except Exception as failure:  # noqa: BLE001 - a broken exercise is a not-detected exercise, never a lost run
                entry['syntheticExercise'] = {'detected': False, 'detail': 'synthetic exercise raised %s: %s' % (type(failure).__name__, failure),
                                              'expectedMismatchWhere': None, 'artifactSha256': {}, 'traceback': traceback.format_exc()}
        entry['neverExercised'] = entry['detected'] == 0 and not run_gate1a.synthetic_exercise_detected(entry['syntheticExercise'])
        if entry['neverExercised']:
            summary['allPassed'] = False
    for name, control in (gate_controls or {}).items():
        summary['gateControls'][name] = control
        if control.get('detected') is not True:
            summary['allPassed'] = False
    return summary


def gate_level(receipts, synthetic=True):
    """The cross-sample point-domain check and its control: (findings, pairs, control dict). With no byte-equal pair in
    the samples the control is exercised on two hand-built occurrences (``hop_g2.cross_sample_synthetic``)."""
    domains = {}
    for receipt in receipts:
        g2 = receipt['hops'].get('G2') or {}
        check = next((c for c in g2.get('checks') or [] if c['name'] == hop_g2.CHECK_DOMAIN), None)
        domain = ((check or {}).get('data') or {}).get('sourceDomainId')
        if domain:
            domains[receipt['sample']['id']] = (receipt['sample'].get('sha256'), domain)
    findings, pairs, control = hop_g2.cross_sample(domains)
    if pairs == 0 and synthetic:
        exercise = hop_g2.cross_sample_synthetic()
        control = dict(control, detected=run_gate1a.synthetic_exercise_detected(exercise), syntheticExercise=exercise,
                       detail=control['detail'] + '; exercised synthetically: ' + str(exercise.get('detail')))
    return findings, pairs, control


def completeness(sample, inputs):
    """(missing artifact names, complete): a decline row needs its info JSON, a model row every artifact and its payload;
    a sample the manifest declares partial is complete without them, unless a command was refused by the exe's memory
    gate (``memoryRefused``), which always leaves it incomplete (gate 1a's rule)."""
    needed = ('info',) if sample.get('role') == 'declined-control' else ('glb', 'package', 'dump', 'fidelity', 'info', 'payload')
    missing = [k for k in needed if k not in inputs or inputs[k].get('missing')]
    partial = bool(sample.get('partial')) and not sample.get('memoryRefused')
    return missing, (not missing and not sample.get('memoryRefused')) or partial


def gate_summary(receipts, synthetic_exercise=default_synthetic_exercise, synthetic_cross=True):
    """The whole gate verdict: the per-hop summary with its owed controls and the gate-level cross-sample control, and
    any cross-sample collision failing the gate."""
    findings, pairs, cross_control = gate_level(receipts, synthetic_cross)
    summary = summarize(receipts, synthetic_exercise, {GATE_CONTROL_CROSS: cross_control})
    summary['crossSample'] = {'pairs': pairs, 'findings': findings}
    if findings:
        summary['allPassed'] = False
    return summary


def oracle_identity():
    scripts = {}
    for directory in (HERE, GATE1A):
        for path in sorted(glob.glob(os.path.join(directory, '*.py')) + glob.glob(os.path.join(directory, '*.json'))):
            scripts[os.path.relpath(path, os.path.dirname(HERE)).replace('\\', '/')] = sha256_file(path)
    head = None
    try:
        completed = subprocess.run(['git', 'rev-parse', 'HEAD'], capture_output=True, text=True, cwd=HERE, timeout=30)
        head = completed.stdout.strip() or None
    except (OSError, subprocess.TimeoutExpired):
        head = None
    return {'scripts': scripts, 'gitHead': head}


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('manifest')
    parser.add_argument('--out', required=True)
    parser.add_argument('--validator')
    parser.add_argument('--shared')
    parser.add_argument('--scope', default=hop_g2.SCOPE_PATH)
    parser.add_argument('--limit', type=int)
    parser.add_argument('--filter')
    args = parser.parse_args(argv)
    manifest = load_json(args.manifest)
    all_samples = manifest.get('samples') or []
    samples = all_samples
    if args.filter:
        samples = [s for s in samples if args.filter.lower() in json.dumps(s).lower()]
    if args.limit:
        samples = samples[:args.limit]
    scope = hop_g2.load_scope(args.scope)
    validator, located = run_gate1a.locate_validator(args.validator, run_gate1a.find_shared_root(args.shared))
    os.makedirs(args.out, exist_ok=True)
    started = datetime.datetime.now(datetime.timezone.utc).isoformat()
    receipts = []
    for index, sample in enumerate(samples):
        sample_id = sample.get('id') or sample.get('name')
        sample['id'] = sample_id
        safe = ''.join(c if c.isalnum() or c in '-_.' else '_' for c in sample_id)[:120]
        work = os.path.join(args.out, 'samples', '%04d_%s' % (index, safe))
        inputs = {}
        for key in ('glb', 'package', 'dump', 'fidelity', 'info', 'payload'):
            path = sample.get(key)
            if path and os.path.isfile(path):
                inputs[key] = {'path': path, 'sha256': sha256_file(path), 'bytes': os.path.getsize(path)}
            else:
                inputs[key] = {'path': path, 'sha256': None, 'missing': True}
                sample[key] = None
        print('[%d/%d] %s (%s)' % (index + 1, len(samples), sample_id, sample.get('role')), flush=True)
        hops = run_sample(sample, validator, work, scope)
        for hop in HOPS:
            data = hops[hop]
            state = hop_state(data)
            if state == 'not applicable':
                continue
            print('    %s: %s%s' % (hop, state, (' (' + data['error'] + ')') if data.get('error') else ''), flush=True)
            for check in data['checks']:
                if check['status'] == 'fail':
                    print('      x %s: %s' % (check['name'], (check['firstMismatch'] or {}).get('detail', '')[:300]), flush=True)
            for control in data['controls']:
                print('      control %s: %s' % (control['name'], run_gate1a.control_state(control)), flush=True)
        missing, complete = completeness(sample, inputs)
        entry = {'sample': {k: sample.get(k) for k in ('id', 'name', 'role', 'game', 'containerKind', 'source', 'entry', 'index',
                                                      'sha256', 'exitCodes', 'partialReasons', 'controls')},
                 'inputs': inputs, 'hops': hops, 'missingArtifacts': missing, 'partial': bool(sample.get('partial')),
                 'memoryRefused': list(sample.get('memoryRefused') or []), 'complete': complete}
        receipts.append(entry)
        try:
            os.makedirs(work, exist_ok=True)
            with open(os.path.join(work, 'result.json'), 'w', encoding='utf-8') as handle:
                json.dump(entry, handle, indent=1, default=str)
        except OSError as failure:
            print('    (result.json not written: %s)' % failure, flush=True)
        if missing:
            print('    missing artifacts: %s%s' % (', '.join(missing), ' (INCOMPLETE: the memory gate of the exe refused %s)'
                                                    % ', '.join(sample['memoryRefused']) if sample.get('memoryRefused')
                                                    else ' (sample marked partial)' if sample.get('partial') else ' (INCOMPLETE)'), flush=True)
    synthetic_root = os.path.join(args.out, 'synthetic')
    summary = gate_summary(receipts, lambda hop, name: default_synthetic_exercise(hop, name, synthetic_root))
    for key, counts in summary['controls'].items():
        if counts.get('neverReachedByCorpus'):
            print('control %s: %s' % (key, run_gate1a.control_status(counts)), flush=True)
            print('    ' + run_gate1a.synthetic_exercise_line(counts), flush=True)
    tools = tool_versions()
    tools['validator'] = {'path': validator, 'located': located}
    try:
        tools['validator']['banner'] = run_gate1a.validator_banner(validator)
        tools['validator']['sha256'] = sha256_file(validator)
    except (OSError, subprocess.SubprocessError) as failure:
        tools['validator']['error'] = str(failure)
    tools['oracle'] = oracle_identity()
    receipt = {
        'schema': 'gate1c-receipt/1', 'started': started, 'finished': datetime.datetime.now(datetime.timezone.utc).isoformat(),
        'manifest': {'path': os.path.abspath(args.manifest), 'sha256': sha256_file(args.manifest), 'samples': len(samples),
                     'samplesInManifest': len(all_samples), 'limit': args.limit, 'filter': args.filter,
                     'subset': len(samples) != len(all_samples), 'schema': manifest.get('schema')},
        'scope': {'path': os.path.abspath(args.scope), 'sha256': sha256_file(args.scope), 'allowed': [r['reasonCode'] for r in scope['allowed']]},
        'tools': tools, 'summary': summary, 'samples': receipts,
    }
    with open(os.path.join(args.out, 'receipt.json'), 'w', encoding='utf-8') as handle:
        json.dump(receipt, handle, indent=1, default=str)
    with open(os.path.join(args.out, 'receipt.md'), 'w', encoding='utf-8') as handle:
        handle.write(markdown(receipt))
    print('receipt: %s (%s)' % (os.path.join(args.out, 'receipt.json'), 'PASS' if summary['allPassed'] else 'FAIL'))
    return 0 if summary['allPassed'] else 1


def markdown(receipt):
    manifest = receipt['manifest']
    summary = receipt['summary']
    scope = ''
    if manifest.get('subset'):
        scope = ' **SUBSET**: %d of %d manifest samples (limit %r, filter %r).' % (
            manifest['samples'], manifest.get('samplesInManifest'), manifest.get('limit'), manifest.get('filter'))
    lines = ['# Gate 1c receipt (XnGine .3D and Redguard .3DC)', '',
             'Started %s, finished %s. %d samples.%s Manifest `%s` (SHA-256 %s).' % (
                 receipt['started'], receipt['finished'], manifest['samples'], scope, manifest['path'], manifest['sha256']), '',
             'G2 scope `%s` (SHA-256 %s): %s.' % (receipt['scope']['path'], receipt['scope']['sha256'], ', '.join(receipt['scope']['allowed'])), '',
             '## Per-hop counts', '',
             '| Hop | Applicable | Passed | Failed | Oracle invalid | Not applicable | Checks passed | Checks failed | Errors |',
             '|---|---|---|---|---|---|---|---|---|']
    for hop, c in summary['hops'].items():
        lines.append('| %s | %d | %d | %d | %d | %d | %d | %d | %d |' % (
            hop, c['samplesApplicable'], c['samplesPassed'], c['samplesFailed'], c['samplesInvalid'], c['samplesNotApplicable'],
            c['checksPassed'], c['checksFailed'], c['errors']))
    lines += ['', '## Controls (each detected on at least one sample, or exercised synthetically when no sample reaches it)', '',
              '| Control | Detected | Not detected | Not applicable | Status |', '|---|---|---|---|---|']
    for name, counts in summary['controls'].items():
        lines.append('| %s | %d | %d | %d | %s |' % (name, counts['detected'], counts['notDetected'], counts['notApplicable'],
                                                    run_gate1a.control_status(counts)))
    for name, counts in summary['controls'].items():
        line = run_gate1a.synthetic_exercise_line(counts)
        if line:
            lines += ['', '- %s: %s' % (name, line)]
    for name, control in summary['gateControls'].items():
        lines += ['', '- gate control %s: **%s**. %s' % (name, 'detected' if control.get('detected') else 'NOT DETECTED', control.get('detail'))]
    cross = summary.get('crossSample') or {}
    lines += ['', 'Byte-equal occurrences examined for distinct point domains: %d pair(s)%s.' % (
        cross.get('pairs', 0), '; COLLISIONS: ' + '; '.join(cross['findings']) if cross.get('findings') else ', no collision')]
    lines += ['', 'Samples incomplete: %d; declared partial: %d.' % (summary['samplesIncomplete'], summary['samplesPartial']),
              '', 'Overall: **%s**' % ('PASS' if summary['allPassed'] else 'FAIL'), '', '## Samples', '']
    for sample in receipt['samples']:
        s = sample['sample']
        lines.append('### %s' % s['id'])
        lines.append('')
        lines.append('- role %s, game %s, container %s, entry %s, index %s' % (s.get('role'), s.get('game'), s.get('containerKind'),
                                                                                s.get('entry'), s.get('index')))
        if sample['missingArtifacts']:
            lines.append('- missing artifacts: %s%s' % (', '.join(sample['missingArtifacts']), ' (partial sample)' if sample['partial'] else ' (INCOMPLETE)'))
        if s.get('exitCodes'):
            lines.append('- exit codes: %s' % json.dumps(s['exitCodes']))
        for hop, data in sample['hops'].items():
            state = hop_state(data)
            if state == 'not applicable':
                continue
            lines.append('- hop %s: %s%s' % (hop, state, (' error: ' + data['error']) if data.get('error') else ''))
            for check in data['checks']:
                mark = {'pass': 'ok', 'fail': 'FAIL', 'not-applicable': 'n/a'}[check['status']]
                detail = check.get('detail') or ''
                if check['firstMismatch']:
                    detail = '%s: %s' % (check['firstMismatch']['where'], check['firstMismatch']['detail'])
                lines.append('    - [%s] %s%s' % (mark, check['name'], (': ' + str(detail)[:400]) if detail else ''))
                for row in (check.get('data') or {}).get('dropped') or []:
                    lines.append('        - Dropped %s %s on %s: %s' % (row['reasonCode'], row['featureId'], json.dumps(row['target']),
                                                                     'allowed (evidence %s)' % json.dumps(row['evidence']) if row['allowed']
                                                                     else 'REFUSED: ' + str(row['why'])))
            for control in data['controls']:
                lines.append('    - control: %s: %s (%s)' % (control['name'], run_gate1a.control_state(control), control.get('detail')))
            for item in data.get('controlsOutOfScope') or []:
                lines.append('    - control out of scope: %s (%s)' % (item['name'], item['reason']))
        lines.append('')
    return '\n'.join(lines) + '\n'


if __name__ == '__main__':
    sys.exit(main())

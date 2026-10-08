# SPDX-License-Identifier: 0BSD
"""Native rigid proof driver: hop R (``hop_r.py``) over any gate artifacts manifest (gate 1a, gate 1c or gate 2).

Usage:
    python run_native_rigid.py <artifacts.json> --out <receipt directory> [--limit N] [--filter substring]

Reads only what the producing run already wrote (each sample's dump, GLBs and package) and the sample's source entry,
read again from its container and checked against the manifest's SHA-256 pin. Writes ``receipt.json`` (schema
``native-rigid-receipt/1``), ``receipt.md`` and ``samples/NNNN_<id>/result.json``. A control no sample reaches is
exercised on the hand-built set of ``native_rigid_synthetic`` through the same mutation and verdict
(``hop_r.synthetic_control_exercise``), exactly as gate 1a's driver does for its own hops.

The receipt counts, besides pass and fail, every ``unsupported-verification`` failure by reason, because those are the
places the native proof stays open (the gate-2 contract: an unproved derivation fails verification). Exit 0 only
when every check passed and every control was detected (on the corpus or synthetically).
"""

import argparse
import collections
import datetime
import glob
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import hop_r  # noqa: E402
import run_gate1a  # noqa: E402
from gate1a_common import load_json, sha256_file, tool_versions  # noqa: E402

SCHEMA = 'native-rigid-receipt/1'


def oracle_identity():
    """SHA-256 of every script in this driver's own directory (the staged copies when run before the staging is
    applied, the checked-in ones after), plus gate 1a's own identity record (the repository's scripts and git HEAD)."""
    scripts = {os.path.basename(p): sha256_file(p) for p in sorted(glob.glob(os.path.join(HERE, '*.py')))}
    return {'directory': HERE, 'scripts': scripts, 'gate1a': run_gate1a.oracle_identity()}


def tally(receipts):
    """Per check family: pass / fail / not-applicable counts, unsupported reasons and the worst world ratios."""
    families = collections.OrderedDict()
    unsupported = collections.Counter()
    for receipt in receipts:
        for check in receipt['hops']['R']['checks']:
            family = check['name'].split('] ', 1)[-1] if check['name'].startswith('[') else check['name']
            counts = families.setdefault(family, {'pass': 0, 'fail': 0, 'not-applicable': 0, 'unsupported': 0})
            counts[check['status']] += 1
            mismatch = check.get('firstMismatch') or {}
            if mismatch.get('kind') == 'unsupported-verification':
                counts['unsupported'] += 1
                detail = mismatch.get('detail') or ''
                reason = detail.split('first: ', 1)[-1].split(':')[0] if 'first: ' in detail else detail.split(';')[0][:120]
                unsupported['%s | %s' % (family, reason)] += 1
    return families, unsupported


def markdown(receipt):
    lines = ['# Native rigid proof receipt (hop R)', '',
             'Started %s, finished %s. %d samples from `%s` (SHA-256 %s).' % (
                 receipt['started'], receipt['finished'], receipt['manifest']['samples'], receipt['manifest']['path'],
                 receipt['manifest']['sha256']), '',
             'Engine rule: RE-29 answer 4 (docs/formats/nif-animation-engine-behavior-20260925.md). Bounds and the rules '
             'that are not established are stated in tools/scripts/gate1a/native_rigid.py.', '',
             '## Checks by family', '', '| Check | Pass | Fail | Of which unsupported-verification | Not applicable |',
             '|---|---|---|---|---|']
    for family, counts in receipt['families'].items():
        lines.append('| %s | %d | %d | %d | %d |' % (family, counts['pass'], counts['fail'], counts['unsupported'],
                                                     counts['not-applicable']))
    lines += ['', '## Unproved derivations (unsupported-verification), by reason', '']
    if receipt['unsupported']:
        lines += ['| Check family and first reason | Outputs |', '|---|---|']
        for reason, count in sorted(receipt['unsupported'].items(), key=lambda item: -item[1]):
            lines.append('| %s | %d |' % (reason.replace('|', '/'), count))
    else:
        lines.append('None.')
    lines += ['', '## Controls', '', '| Control | Detected | Not detected | Not applicable | Status |', '|---|---|---|---|---|']
    for name, counts in receipt['summary']['controls'].items():
        lines.append('| %s | %d | %d | %d | %s |' % (name, counts['detected'], counts['notDetected'], counts['notApplicable'],
                                                     run_gate1a.control_status(counts)))
    for name, counts in receipt['summary']['controls'].items():
        line = run_gate1a.synthetic_exercise_line(counts)
        if line:
            lines += ['', '- %s: %s' % (name, line)]
    lines += ['', 'Hop R: %d samples passed, %d failed, %d with an oracle error.' % (
        receipt['summary']['hops']['R']['samplesPassed'], receipt['summary']['hops']['R']['samplesFailed'],
        receipt['summary']['hops']['R']['errors']), '', 'Overall: **%s**' % ('PASS' if receipt['summary']['allPassed'] else 'FAIL'), '',
        '## Samples', '']
    for sample in receipt['samples']:
        hop = sample['hops']['R']
        lines.append('### %s' % sample['sample']['id'])
        lines.append('')
        lines.append('- hop R: %s%s' % (run_gate1a.hop_status(hop), (' error: ' + hop['error']) if hop.get('error') else ''))
        for check in hop['checks']:
            mark = {'pass': 'ok', 'fail': 'FAIL', 'not-applicable': 'n/a'}[check['status']]
            detail = check.get('detail') or ''
            if check['firstMismatch']:
                detail = '%s: %s: %s' % (check['firstMismatch']['where'], check['firstMismatch']['kind'], check['firstMismatch']['detail'])
            lines.append('    - [%s] %s%s' % (mark, check['name'], (': ' + detail) if detail else ''))
        for control in hop['controls']:
            lines.append('    - control: %s: %s (%s)' % (control['name'], run_gate1a.control_state(control), control.get('detail')))
        lines.append('')
    return '\n'.join(lines) + '\n'


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('manifest')
    parser.add_argument('--out', required=True)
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
    os.makedirs(args.out, exist_ok=True)
    started = datetime.datetime.now(datetime.timezone.utc).isoformat()
    receipts = []
    for index, sample in enumerate(samples):
        sample = dict(sample)
        sample_id = sample.get('id') or ('%s :: %s' % (sample.get('key'), sample.get('entry')))
        sample['id'] = sample_id
        for key in ('glb', 'glbAll', 'package', 'dump'):
            if sample.get(key) and not os.path.isfile(sample[key]):
                sample[key] = None
        safe = ''.join(c if c.isalnum() or c in '-_.' else '_' for c in sample_id)[:120]
        work = os.path.join(args.out, 'samples', '%04d_%s' % (index, safe))
        print('[%d/%d] %s' % (index + 1, len(samples), sample_id), flush=True)
        hop = run_gate1a.run_hop('R', sample_id, lambda: hop_r.run(sample, work))
        print('    hop R: %s%s' % (run_gate1a.hop_status(hop), (' (' + hop['error'] + ')') if hop.get('error') else ''), flush=True)
        for check in hop['checks']:
            if check['status'] == 'fail':
                print('      x %s: %s' % (check['name'], check['firstMismatch']['detail'] if check['firstMismatch'] else ''), flush=True)
        inputs = {key: {'path': sample.get(key), 'sha256': sha256_file(sample[key]) if sample.get(key) else None}
                  for key in ('glb', 'glbAll', 'package', 'dump')}
        entry = {'sample': {k: sample.get(k) for k in ('id', 'key', 'role', 'source', 'entry', 'sha256', 'game', 'platform')},
                 'inputs': inputs, 'hops': {'R': hop}, 'missingArtifacts': [], 'partial': bool(sample.get('partial')),
                 'memoryRefused': list(sample.get('memoryRefused') or []), 'complete': True}
        receipts.append(entry)
        os.makedirs(work, exist_ok=True)
        with open(os.path.join(work, 'result.json'), 'w', encoding='utf-8') as stream:
            json.dump(entry, stream, indent=1, default=str)
    saved = run_gate1a.HOPS
    run_gate1a.HOPS = ('R',)
    try:
        synthetic_root = os.path.join(args.out, 'synthetic')
        summary = run_gate1a.summarize(receipts, lambda hop, name: hop_r.synthetic_control_exercise(
            name, os.path.join(synthetic_root, ''.join(c if c.isalnum() or c in '-_.' else '_' for c in name)[:80])))
    finally:
        run_gate1a.HOPS = saved
    families, unsupported = tally(receipts)
    receipt = {'schema': SCHEMA, 'started': started, 'finished': datetime.datetime.now(datetime.timezone.utc).isoformat(),
               'manifest': {'path': os.path.abspath(args.manifest), 'sha256': sha256_file(args.manifest), 'samples': len(samples),
                            'samplesInManifest': len(all_samples), 'limit': args.limit, 'filter': args.filter},
               'tools': dict(tool_versions(), oracle=oracle_identity()),
               'families': families, 'unsupported': dict(unsupported), 'summary': summary, 'samples': receipts}
    with open(os.path.join(args.out, 'receipt.json'), 'w', encoding='utf-8') as stream:
        json.dump(receipt, stream, indent=1, default=str)
    with open(os.path.join(args.out, 'receipt.md'), 'w', encoding='utf-8', newline='\n') as stream:
        stream.write(markdown(receipt))
    print('receipt: %s' % os.path.join(args.out, 'receipt.json'))
    return 0 if summary['allPassed'] else 1


if __name__ == '__main__':
    sys.exit(main())

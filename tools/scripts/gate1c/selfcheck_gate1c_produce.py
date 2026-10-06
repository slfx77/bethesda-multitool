# SPDX-License-Identifier: 0BSD
"""Self-check of ``produce_gate1c.ps1`` against a FAKE exe (exit 1 on any failed expectation).

No BMT executable is involved: the self-check writes a small cover manifest over a temporary Sample tree (a numbered
XnGine BSA repeating one id, so the second record lists as ``<id>~1``; a loose record whose package command the fake
refuses through the memory gate; one whose GLB writer the fake refuses as Unsupported; an MZ stray as a decline control;
a row whose bytes no candidate reproduces), and a stand-in exe (``fake_bmt.py`` behind a ``.cmd`` shim) that answers
``mesh convert/package/dump/fidelity/info`` the way the real shell's outputs are shaped (an archive entry's GLB under
``<output>/<archive>/<entry>.glb``; the JSON commands on standard output; a decline's info JSON with a nonzero exit) and
logs every argument list. It then runs the production script (``pwsh``, one process at a time, as the owner does) and
checks ``artifacts.json``: the schema, the D6 entry names reaching ``--entry``, no ``--game`` on a cover row and
``--game daggerfall`` on the basis record, every artifact path of a complete row, ``memoryRefused`` (never ``partial``)
on the refused row, ``partial`` with the quoted reason on the Unsupported row, the decline row's info JSON kept despite
its nonzero exit, the unresolved row, the payload files reproducing the pins and the per-command timing. Finally
``run_gate1c.completeness`` and the decline hop run over the produced manifest.

Usage: python selfcheck_gate1c_produce.py [--json <out.json>] [--pwsh pwsh]
"""

import hashlib
import json
import os
import shutil
import struct
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(1, os.path.join(os.path.dirname(HERE), 'gate1a'))

import gate1c_exercises as exercises  # noqa: E402
import gate1c_synthetic as synthetic  # noqa: E402

FAILURES = []
RESULTS = []

FAKE_EXE = r'''# The stand-in exe of selfcheck_gate1c_produce.py: answers the mesh commands with shaped outputs, logs its arguments.
import json, os, sys, zipfile
sys.path.insert(0, %(gate1c)r)
import gate1c_resolve
argv = sys.argv[1:]
with open(%(log)r, 'a', encoding='utf-8') as handle:
    handle.write(json.dumps(argv) + '\n')
command, source = argv[1], argv[2]
def option(name):
    return argv[argv.index(name) + 1] if name in argv else None
entry = option('--entry')
if entry is not None:
    if source.upper().endswith('.ROB'):
        archive = gate1c_resolve.RedguardRob(source)
        index = next(s['index'] for s in archive.segments if s['name'] + '.3D' == entry)
        payload = archive.payload(index)
    else:
        archive = gate1c_resolve.XnGineBsa(source)
        index = next(i for i in range(len(archive.entries)) if archive.listed_name(i) == entry)
        payload = archive.stored(index)
else:
    payload = open(source, 'rb').read()
name = os.path.basename(source).upper()
if payload[:2] == b'MZ':
    print(json.dumps({'schema': 'multitool.mesh-info/1', 'status': 'NotAModel', 'reason': 'no reader recognized the input', 'exitCode': 1}))
    sys.exit(1)
if 'MEMREFUSE' in name and command == 'package':
    sys.stderr.write('Memory admission timed out after 60 s\n')
    sys.exit(1)
if ('UNSUPPORTED' in name or 'PAIRFAIL' in name) and command == 'convert':
    print('Unsupported: the GLB writer refused the item (fake)')
    sys.exit(1)
info = {'schema': 'multitool.mesh-info/1', 'status': 'Completed', 'format': 'bmt.xngine.3d', 'vertices': 0, 'writers': []}
if command == 'convert':
    target = argv[3]
    if entry is not None:
        target = os.path.join(target, os.path.basename(source), os.path.splitext(entry)[0] + '.glb')
    os.makedirs(os.path.dirname(target), exist_ok=True)
    open(target, 'wb').write(b'glTF' + b'\0' * 16)
elif command == 'package':
    with zipfile.ZipFile(argv[3], 'w') as package:
        package.writestr('manifest.json', json.dumps({'packageVersion': 2}))
    if 'PAIRFAIL' in name:
        sys.stderr.write('Source snapshot pair incomplete after package publication: valid ZIP remains; sidecar move failed.\n')
        sys.exit(1)
    if 'SNAPMISSING' not in name and option('--source-snapshot'):
        with open(option('--source-snapshot'), 'w', encoding='utf-8') as snapshot:
            if 'SNAPEMPTY' not in name:
                snapshot.write(json.dumps({'schemaVersion': 1, 'document': {'name': entry or name, 'fixtureOnly': True}}))
elif command == 'dump':
    open(option('--output'), 'w', encoding='utf-8').write(json.dumps({'schemaVersion': 1, 'document': {'name': entry or name}}))
elif command in ('fidelity', 'info'):
    print(json.dumps(info))
sys.exit(0)
'''


def expect(condition, message):
    RESULTS.append({'ok': bool(condition), 'message': message})
    if not condition:
        FAILURES.append(message)
        print('FAIL: ' + message)
    else:
        print('ok:   ' + message)


def write_numbered_bsa(path, records):
    data = struct.pack('<HH', len(records), 0x0200) + b''.join(payload for _, payload in records)
    data += b''.join(struct.pack('<Ii', ident, len(payload)) for ident, payload in records)
    with open(path, 'wb') as handle:
        handle.write(data)


def row(role, name, source, entry, index, container, payload, **extra):
    base = {'role': role, 'name': name, 'game': 'Daggerfall', 'population': 'synthetic', 'container': container,
            'source': 'Sample/' + source, 'entry': entry, 'index': index, 'tag': payload[:4].split(b'\0')[0].decode('ascii', 'replace'),
            'size': len(payload), 'sha256': hashlib.sha256(payload).hexdigest(), 'alsoIn': [], 'controls': [], 'note': 'synthetic'}
    base.update(extra)
    return base


def main(argv):
    import argparse
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--json')
    parser.add_argument('--pwsh', default=shutil.which('pwsh') or 'pwsh')
    args = parser.parse_args(argv[1:])
    work = tempfile.mkdtemp(prefix='gate1c-selfcheck-produce-')
    sample_root = os.path.join(work, 'Sample')
    builds = os.path.join(sample_root, 'Builds', 'Fake')
    os.makedirs(os.path.join(builds, 'ARENA2'))
    os.makedirs(os.path.join(builds, 'loose'))
    first = exercises.static_exercise_record()
    second = synthetic.basis_record()
    write_numbered_bsa(os.path.join(builds, 'ARENA2', 'ARCH3D.BSA'), [(7001, first), (7001, second)])
    for name, data in (('MEMREFUSE.3D', first), ('UNSUPPORTED.3D', second), ('STRAY.EXE', b'MZ\x90\x00' + b'\0' * 60),
                       ('SNAPMISSING.3D', first), ('SNAPEMPTY.3D', first), ('PAIRFAIL.3D', first)):
        with open(os.path.join(builds, 'loose', name), 'wb') as handle:
            handle.write(data)
    stray = b'MZ\x90\x00' + b'\0' * 60
    manifest = {'tool': 'selfcheck', 'manifestSchema': 1, 'files': [
        row('design', 'ARCH3D 7001 (index 0)', 'Builds/Fake/ARENA2/ARCH3D.BSA', '7001', 0, 'arch3d-bsa', first),
        row('edge-control', 'ARCH3D 7001 (index 1)', 'Builds/Fake/ARENA2/ARCH3D.BSA', '7001', 1, 'arch3d-bsa', second),
        row('alternate', 'MEMREFUSE.3D', 'Builds/Fake/loose/MEMREFUSE.3D', 'MEMREFUSE.3D', None, 'loose', first),
        row('proposed', 'UNSUPPORTED.3D', 'Builds/Fake/loose/UNSUPPORTED.3D', 'UNSUPPORTED.3D', None, 'loose', second),
        row('declined-control', 'STRAY.EXE', 'Builds/Fake/loose/STRAY.EXE', 'STRAY.EXE', None, 'loose', stray, declined='not a mesh'),
        dict(row('design', 'WRONG BYTES', 'Builds/Fake/loose/MEMREFUSE.3D', 'MEMREFUSE.3D', None, 'loose', first), sha256='0' * 64),
        row('edge-control', 'SNAPMISSING.3D', 'Builds/Fake/loose/SNAPMISSING.3D', 'SNAPMISSING.3D', None, 'loose', first),
        row('edge-control', 'SNAPEMPTY.3D', 'Builds/Fake/loose/SNAPEMPTY.3D', 'SNAPEMPTY.3D', None, 'loose', first),
        row('edge-control', 'PAIRFAIL.3D', 'Builds/Fake/loose/PAIRFAIL.3D', 'PAIRFAIL.3D', None, 'loose', first)]}
    manifest_path = os.path.join(work, 'cover.json')
    with open(manifest_path, 'w', encoding='utf-8') as handle:
        json.dump(manifest, handle, indent=1)
    log = os.path.join(work, 'calls.jsonl')
    fake = os.path.join(work, 'fake_bmt.py')
    with open(fake, 'w', encoding='utf-8') as handle:
        handle.write(FAKE_EXE % {'gate1c': HERE, 'log': log})
    shim = os.path.join(work, 'BethesdaMultitool.cmd')
    with open(shim, 'w', encoding='ascii') as handle:
        handle.write('@"%s" "%s" %%*\r\n' % (sys.executable, fake))
    out = os.path.join(work, 'out')
    command = [args.pwsh, '-NoProfile', '-File', os.path.join(HERE, 'produce_gate1c.ps1'), '-Exe', shim, '-Manifest', manifest_path,
               '-SampleRoot', sample_root, '-OutRoot', out, '-MinFreeGB', '0', '-TimeoutSeconds', '120', '-Python', sys.executable]
    completed = subprocess.run(command, capture_output=True, text=True, timeout=1800)
    print(completed.stdout[-4000:])
    expect(completed.returncode == 0, 'produce_gate1c.ps1 completes against the fake exe (exit %d): %s' % (completed.returncode, completed.stderr[-800:]))
    artifacts_path = os.path.join(out, 'artifacts.json')
    if not os.path.isfile(artifacts_path):
        expect(False, 'artifacts.json written')
        return finish(args)
    with open(artifacts_path, 'rb') as handle:
        artifacts = json.loads(handle.read().decode('utf-8-sig'))
    samples = {s['name']: s for s in artifacts['samples']}
    expect(artifacts['schema'] == 'gate1c-artifacts/1' and len(samples) == 10,
           'artifacts.json schema gate1c-artifacts/1 preserves 6 inherited rows and basis, plus 3 pair controls: %d' % len(samples))
    design = samples.get('ARCH3D 7001 (index 0)') or {}
    edge = samples.get('ARCH3D 7001 (index 1)') or {}
    expect(all(design.get(k) for k in ('glb', 'package', 'dump', 'fidelity', 'info', 'payload')) and set(design.get('exitCodes', {}).values()) == {0},
           'the complete row has every artifact and exit 0 on all five commands')
    expect(design.get('sourceSnapshot') and design['sourceSnapshot'] != design['dump'] and
           design.get('sourceSnapshotPair', {}).get('status') == 'complete', 'complete classic row has a distinct same-call original snapshot')
    expect(design.get('exeEntry') == '7001' and edge.get('exeEntry') == '7001~1', 'the D6 names reach the rows: %r, %r' % (design.get('exeEntry'), edge.get('exeEntry')))
    calls = [json.loads(line) for line in open(log, encoding='utf-8')]
    package_calls = [call for call in calls if call[1] == 'package']
    dump_calls = [call for call in calls if call[1] == 'dump']
    expect(all('--source-snapshot' in call for call in package_calls) and
           all('--native' in call and '--purpose' not in call and '--source-snapshot' not in call for call in dump_calls),
           'package owns the snapshot option; separate Inspection/Full dump invocations remain unchanged')
    edge_calls = [c for c in calls if '--entry' in c and c[c.index('--entry') + 1] == '7001~1']
    expect(len(edge_calls) == 5, "the second record's five commands carry --entry 7001~1 (%d)" % len(edge_calls))
    cover_calls = [c for c in calls if 'BASISY.3D' not in ' '.join(c)]
    basis_calls = [c for c in calls if 'BASISY.3D' in ' '.join(c)]
    expect(all('--game' not in c for c in cover_calls), 'no cover-row command carries --game (the identity chain decides)')
    expect(len(basis_calls) == 5 and all('--game' in c and c[c.index('--game') + 1] == 'daggerfall' for c in basis_calls),
           'the basis record runs its five commands with --game daggerfall')
    refused = samples.get('MEMREFUSE.3D') or {}
    expect(refused.get('memoryRefused') == ['package'] and not refused.get('partial') and refused.get('package') is None,
           'a memory-gate refusal is recorded under memoryRefused, never as a partial reason: %r' % {k: refused.get(k) for k in ('memoryRefused', 'partial')})
    unsupported = samples.get('UNSUPPORTED.3D') or {}
    expect(unsupported.get('partial') is True and any('Unsupported' in r for r in unsupported.get('partialReasons') or [])
           and unsupported.get('glb') is None, 'a writer refusal marks the row partial with the quoted reason: %r' % unsupported.get('partialReasons'))
    decline = samples.get('STRAY.EXE') or {}
    expect(decline.get('info') and decline.get('exitCodes') == {'info': 1} and decline.get('dump') is None and not decline.get('partial'),
           'the decline row runs mesh info only and keeps its info JSON despite exit 1')
    wrong = samples.get('WRONG BYTES') or {}
    expect(wrong.get('exitCodes') == {'resolve': 'unresolved'}, 'a row no candidate reproduces is recorded unresolved')
    basis = next((s for s in artifacts['samples'] if s.get('role') == 'basis'), {})
    expect(basis.get('sha256') == hashlib.sha256(synthetic.basis_record()).hexdigest() and basis.get('payload'),
           'the basis sample carries the synthetic record and its digest')
    payload_ok = all(hashlib.sha256(open(s['payload'], 'rb').read()).hexdigest() == s['sha256']
                     for s in artifacts['samples'] if s.get('payload'))
    expect(payload_ok, 'every payload file reproduces its pin')
    expect(all('elapsedSeconds' in t for t in design.get('timing', {}).values()), 'each command records its timing')
    import run_gate1c
    inputs = lambda s: {k: ({'path': s.get(k)} if s.get(k) else {'missing': True}) for k in ('glb', 'package', 'dump', 'fidelity', 'info', 'payload')}  # noqa: E731
    expect(run_gate1c.completeness(refused, inputs(refused))[1] is False and run_gate1c.completeness(unsupported, inputs(unsupported))[1] is True
           and run_gate1c.completeness(design, inputs(design))[1] is True and run_gate1c.completeness(wrong, inputs(wrong))[1] is False,
           'the driver reads the refused and unresolved rows incomplete, the partial and complete rows complete')
    for name in ('SNAPMISSING.3D', 'SNAPEMPTY.3D', 'PAIRFAIL.3D'):
        failed = samples[name]
        expect(failed.get('package') is None and failed.get('sourceSnapshot') is None and not failed.get('partial') and
               failed['sourceSnapshotPair']['status'] == 'incomplete' and
               run_gate1c.completeness(failed, inputs(failed))[1] is False,
               name + ': missing/empty/failed sidecar cannot authorize the surviving ZIP or be hidden by another writer refusal')
    expect(samples['PAIRFAIL.3D']['sourceSnapshotPair']['incompleteAfterPublication'] is True and
           any(reason.startswith('convert: Unsupported:') for reason in samples['PAIRFAIL.3D'].get('partialReasons', [])),
           'post-ZIP failure retains the explicit unrelated GLB refusal reason without treating the failed pair as partial')
    import hop_decline
    entry = hop_decline.run(dict(decline, id='STRAY.EXE')).to_dict()
    expect(entry['passed'] and entry['controls'][0]['detected'] is True, 'the decline hop passes the stray NotAModel and detects its control')
    return finish(args)


def finish(args):
    print('%d expectations, %d failed' % (len(RESULTS), len(FAILURES)))
    if args.json:
        with open(args.json, 'w', encoding='utf-8') as handle:
            json.dump({'expectations': RESULTS, 'failed': FAILURES}, handle, indent=1)
    return 1 if FAILURES else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))

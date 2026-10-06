# SPDX-License-Identifier: 0BSD
"""A stand-in for the BMT exe, for the production drivers' self-check (``selfcheck_produce_gate2.ps1``) only.

It answers the four commands the gate-2 drivers run (``mesh convert``, ``package``, ``dump``, ``fidelity``) on a
Shadowkey record or zone, or a Starfield archive entry, WITHOUT any reader or writer: the dump and the fidelity coverage
are the plan-shaped documents ``shadowkey_gate2_synthetic`` and ``starfield_gate2_synthetic`` build from the cover tools'
decode, and the GLB and the package are minimal containers (an empty scene; a version-3 manifest with no mesh), so the
self-check can follow the driver end to end. Two behaviors are injected through ``GATE2_FAKE_BEHAVIOR``
(``<input stem>=refuse`` prints a writer refusal and writes no GLB, exit 1, which the driver must record as partial;
``<input stem>=memory`` prints the exe's memory-gate refusal for ``mesh package``, exit 1, which the driver must record
under memoryRefused and never as partial). Never use it to produce gate evidence.
"""

import json
import os
import struct
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import gate2_paths  # noqa: E402,F401


def behavior(stem):
    for item in (os.environ.get('GATE2_FAKE_BEHAVIOR') or '').split(';'):
        key, _, value = item.partition('=')
        if key and key.lower() == stem.lower():
            return value
    return None


def minimal_glb():
    document = json.dumps({'asset': {'version': '2.0'}, 'scenes': [{'nodes': []}], 'scene': 0}).encode('utf-8')
    document += b' ' * ((4 - len(document) % 4) % 4)
    return struct.pack('<4sII', b'glTF', 2, 12 + 8 + len(document)) + struct.pack('<I4s', len(document), b'JSON') + document


def documents(source, entry):
    """(dump document, info document) for the input."""
    if source.lower().endswith('.ba2'):
        import starfield_gate2_synthetic as synthetic
        import starfield_hop_a as hop
        import starfield_mesh_probe as probe
        archive = probe.Ba2Archive(source)
        record = next(e for e in archive.entries if e.path == entry)
        with open(source, 'rb') as handle:
            data = archive.read(handle, record)
        mesh = hop.MeshSource(data, os.path.splitext(os.path.basename(entry))[0])
        return synthetic.mesh_document(mesh), synthetic.mesh_info(mesh), hop.Scope
    import shadowkey_gate2_synthetic as synthetic
    import shadowkey_hop_a as hop
    if source.lower().endswith('.zmp'):
        zone = hop.ZoneSource(os.path.dirname(source), os.path.splitext(os.path.basename(source))[0], hop.Context(None, None, os.path.dirname(source)))
        return synthetic.zone_document(zone), synthetic.zone_info(zone), hop.Scope
    with open(source, 'rb') as f:
        slot = hop.SlotSource(f.read(), os.path.splitext(os.path.basename(source))[0])
    return synthetic.slot_document(slot), synthetic.slot_info(slot), hop.Scope


def main(argv):
    if len(argv) < 3 or argv[0] != 'mesh':
        sys.stderr.write('usage: mesh <convert|package|dump|fidelity> <input> ...\n')
        return 2
    command, source = argv[1], argv[2]
    entry = argv[argv.index('--entry') + 1] if '--entry' in argv else None
    stem = os.path.splitext(os.path.basename(entry or source))[0]
    mode = behavior(stem)
    if command == 'convert':
        if mode == 'refuse':
            print('Unsupported: %s [occurrence: none] | synthetic writer refusal' % stem)
            return 1
        output = argv[3]
        if entry:
            output = os.path.join(output, os.path.basename(source), entry.replace('/', os.sep) + '.glb')
        os.makedirs(os.path.dirname(output), exist_ok=True)
        with open(output, 'wb') as f:
            f.write(minimal_glb())
        return 0
    if command == 'package':
        if mode == 'memory':
            sys.stderr.write('Memory admission timed out: 0.00 GiB available, 4.00 GiB required\n')
            return 1
        with zipfile.ZipFile(argv[3], 'w', compression=zipfile.ZIP_STORED) as package:
            package.writestr('manifest.json', json.dumps({'packageVersion': 3, 'name': stem, 'meshes': [], 'materials': [], 'images': [],
                                                          'fidelity': []}))
        # Driver-shape fixture only; this is not a source oracle or same-read production acceptance.
        if '--source-snapshot' in argv:
            snapshot = argv[argv.index('--source-snapshot') + 1]
            with open(snapshot, 'w', encoding='utf-8') as handle:
                json.dump({'schemaVersion': 1, 'document': {'name': stem, 'sourceIdentity': source,
                           'fixtureOnly': True}}, handle)
        return 0
    document, info, scope = documents(source, entry)
    if command == 'dump':
        output = argv[argv.index('--output') + 1]
        with open(output, 'w', encoding='utf-8') as f:
            json.dump({'schemaVersion': 1, 'document': document}, f)
        return 0
    if command == 'fidelity':
        info['writers'] = [{'format': 'glb', 'failure': 'synthetic writer refusal' if mode == 'refuse' else None,
                            'fidelity': {'rows': scope(document).allowed_rows()}}]
        sys.stdout.write(json.dumps(info))
        return 1 if mode == 'refuse' else 0
    sys.stderr.write('unknown command %s\n' % command)
    return 2


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))

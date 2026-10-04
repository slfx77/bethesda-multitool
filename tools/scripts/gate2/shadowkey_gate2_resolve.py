# SPDX-License-Identifier: 0BSD
"""Resolves the cut-2 Shadowkey cover manifest's rows to the inputs the BMT exe will read, SHA-256 checked.

The mesh shell does not open ``models.huge`` as an archive yet (the pack backend's shell wiring is cut-2 slice 9), so a
slot row is given to the exe as a LOOSE record, the plan's input (b) (decision D1: "a loose .bin (an extracted slot)
through the same mesh probe"): the slot's bytes are read from ``models.huge`` at the offset ``models.idx`` states, checked
against the row's offset, size and SHA-256, and written once to ``<extract dir>/<entry>`` (``NNN_name.bin``, so the
document is named exactly as the pack entry would name it). Only the cover rows are written, never the pack. A zone row
is its ``.zmp`` in the application directory, every file the row pins (the zone's companions) re-hashed first, and the
pack pins (``models.idx``, ``models.huge``, ``models.txt``, ``entities.txt``) are checked once, since every zone reads the
pack.

Usage:
    python shadowkey_gate2_resolve.py --manifest <cut2-shadowkey-cover-manifest.json> --out <resolved.json>
                                      --extract-dir <dir> [--root <application dir>] [--roles cover,edge]
                                      [--kinds slot,zone] [--limit N] [--filter substring]

The root resolves as ``RealAssetPaths.Travels.ShadowkeyRoot`` does (``shadowkey_probe.resolve_root``: the
BETHESDA_TEST_DATA_ROOT variable, then the repository's Sample directory); ``--root`` overrides. The output (schema
``gate2-shadowkey-resolved/1``) lists one record per row with its resolution; an unresolved row names every check that
failed. Exit 1 when any row is unresolved. Standard library only (plus the probe's pack reader).
"""

import argparse
import hashlib
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import gate2_paths  # noqa: E402,F401  (path set-up: the probes in the repository's gate2 directory)
import shadowkey_probe as probe  # noqa: E402


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def check_file(root, name, pin):
    """None when ``root/name`` reproduces the pin, else the reason."""
    path = os.path.join(root, name)
    if not os.path.isfile(path):
        return 'absent: %s' % path
    data = probe.read(path)
    if len(data) != pin['size'] or sha256(data) != pin['sha256']:
        return 'SHA-256 mismatch: %s (%d bytes, %s; pinned %d, %s)' % (name, len(data), sha256(data)[:16], pin['size'], pin['sha256'][:16])
    return None


def resolve_slot(row, pack, pack_failures, extract_dir):
    tried = list(pack_failures)
    if not pack_failures:
        offset, size = pack['rows'][row['slot']]
        data = probe.slot_bytes(pack, row['slot'])
        if offset != row['offset']:
            tried.append('models.idx puts slot %d at %d, the row pins %d' % (row['slot'], offset, row['offset']))
        elif len(data) != row['size'] or sha256(data) != row['sha256']:
            tried.append('slot %d holds %d bytes (%s), the row pins %d (%s)' % (row['slot'], len(data), sha256(data)[:16], row['size'], row['sha256'][:16]))
        else:
            path = os.path.join(extract_dir, row['entry'])
            if not os.path.isfile(path) or probe.read(path) != data:
                os.makedirs(extract_dir, exist_ok=True)
                with open(path, 'wb') as f:
                    f.write(data)
            return {'status': 'resolved', 'step': 'models.huge slot %d (extracted)' % row['slot'], 'input': path,
                    'container': os.path.join(pack['root'], 'models.huge'), 'offset': offset, 'label': 'models.huge :: %s' % row['entry'],
                    'tried': tried}
    return {'status': 'unresolved', 'step': None, 'input': None, 'container': None, 'label': None, 'tried': tried}


def resolve_zone(row, root, pack_failures):
    tried = list(pack_failures)
    for name, pin in sorted(row['files'].items()):
        reason = check_file(root, name, pin)
        if reason:
            tried.append(reason)
    if tried:
        return {'status': 'unresolved', 'step': None, 'input': None, 'container': None, 'label': None, 'tried': tried}
    path = os.path.join(root, row['stem'] + '.zmp')
    return {'status': 'resolved', 'step': 'application directory', 'input': path, 'container': root, 'label': row['stem'] + '.zmp',
            'tried': tried}


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--manifest', required=True)
    parser.add_argument('--out', required=True)
    parser.add_argument('--extract-dir', required=True)
    parser.add_argument('--root')
    parser.add_argument('--roles', default='cover,edge')
    parser.add_argument('--kinds', default='slot,zone')
    parser.add_argument('--limit', type=int)
    parser.add_argument('--filter')
    args = parser.parse_args(argv)
    with open(args.manifest, encoding='utf-8') as f:
        manifest = json.load(f)
    root, how = probe.resolve_root(args.root)
    roles = {r.strip() for r in args.roles.split(',') if r.strip()}
    kinds = {k.strip() for k in args.kinds.split(',') if k.strip()}
    pack_failures = [reason for reason in (check_file(root, name, pin) for name, pin in sorted(manifest['pack'].items())) if reason]
    pack = None
    if not pack_failures:
        pack = probe.load_pack(root)
        pack['root'] = root
    rows = []
    if 'slot' in kinds:
        rows += [('slot', row) for row in manifest['slots'] if row['role'] in roles]
    if 'zone' in kinds:
        rows += [('zone', row) for row in manifest['zones'] if row['role'] in roles]
    if args.filter:
        rows = [(kind, row) for kind, row in rows if args.filter.lower() in json.dumps(row).lower()]
    if args.limit:
        rows = rows[:args.limit]
    samples = []
    counts = {'resolved': 0, 'unresolved': 0}
    for index, (kind, row) in enumerate(rows):
        if kind == 'slot':
            resolution = resolve_slot(row, pack, pack_failures, args.extract_dir)
            entry = row['entry']
            pins = {'models.huge': manifest['pack']['models.huge']}
        else:
            resolution = resolve_zone(row, root, pack_failures)
            entry = row['stem'] + '.zmp'
            pins = dict(row['files'])
        counts[resolution['status']] += 1
        samples.append({'id': row['name'], 'name': row['name'], 'kind': kind, 'key': row['cell'], 'role': row['role'], 'entry': entry,
                        'sha256': row['sha256'], 'size': row['size'], 'slot': row.get('slot'), 'stem': row.get('stem'),
                        'tags': row.get('tags'), 'edges': row.get('edges'), 'sourceFiles': pins, 'platform': None, 'game': None,
                        'resolution': resolution})
        print('[%d/%d] %s: %s (%s)' % (index + 1, len(rows), row['name'], resolution['status'],
                                       resolution['step'] or '; '.join(resolution['tried'])[:200]), flush=True)
    document = {'schema': 'gate2-shadowkey-resolved/1', 'reader': 'shadowkey', 'manifest': os.path.abspath(args.manifest), 'root': root,
                'rootResolvedBy': how, 'extractDir': os.path.abspath(args.extract_dir), 'roles': sorted(roles), 'kinds': sorted(kinds),
                'packFailures': pack_failures, 'counts': counts, 'samples': samples}
    os.makedirs(os.path.dirname(os.path.abspath(args.out)) or '.', exist_ok=True)
    with open(args.out, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(document, f, indent=1)
    print('resolved %d, unresolved %d (root %s via %s)' % (counts['resolved'], counts['unresolved'], root, how))
    return 0 if counts['unresolved'] == 0 else 1


if __name__ == '__main__':
    sys.exit(main())

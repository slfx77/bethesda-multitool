# SPDX-License-Identifier: 0BSD
"""Resolves the cut-2 Starfield ``.mesh`` cover manifest's files to the archive entry the BMT exe will read, SHA-256
checked.

For each file row the candidates are its primary source (``archive`` :: ``entry`` at directory index ``index``) and then
every ``alsoIn`` place; the first whose decoded bytes reproduce the row's size and SHA-256 wins, every other one is named.
Entries are read by directory index with the path at that index checked, through ``starfield_mesh_probe.py``'s own GNRL
BA2 reader (one entry at a time; nothing is extracted to disk: the exe reads the archive with ``--entry``).

Usage:
    python starfield_gate2_resolve.py --manifest <cut2-starfield-mesh-cover-manifest.json> --out <resolved.json>
                                      [--data <Starfield Data folder>] [--roles cover,edge] [--limit N] [--filter substring]

The Data folder resolves as ``RealAssetPaths.SteamGameDirectory("Starfield", "Data")`` finds it (every fixed drive's Steam
library; ``starfield_mesh_cover.resolve_data_dir``); ``--data`` overrides. The output (schema
``gate2-starfield-resolved/1``) lists one record per row. Exit 1 when any row is unresolved.
"""

import argparse
import hashlib
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import gate2_paths  # noqa: E402,F401  (path set-up: the probes in the repository's gate2 directory)
import starfield_mesh_probe as probe  # noqa: E402


class Archives:
    """Each archive's directory parsed once (the cover is a few archives)."""

    def __init__(self, data_dir):
        self.data_dir = data_dir
        self.open = {}

    def read(self, name, entry, index):
        """(bytes, None) or (None, reason)."""
        path = os.path.join(self.data_dir, name)
        if not os.path.isfile(path):
            return None, 'absent: %s' % path
        if name not in self.open:
            try:
                self.open[name] = probe.Ba2Archive(path)
            except (OSError, ValueError) as failure:
                return None, 'cannot open %s: %s' % (path, failure)
        archive = self.open[name]
        if index is None or not 0 <= index < len(archive.entries):
            return None, '%s: index %r is out of range' % (name, index)
        record = archive.entries[index]
        if record.path != entry:
            return None, '%s: index %d names %r, not %r' % (name, index, record.path, entry)
        try:
            with open(archive.path, 'rb') as handle:
                return archive.read(handle, record), None
        except (OSError, ValueError) as failure:
            return None, '%s :: %s: %s' % (name, entry, failure)


def resolve(row, archives):
    tried = []
    candidates = [('source', row['archive'], row['entry'], row['index'])]
    candidates += [('alsoIn', other['archive'], other['entry'], other['index']) for other in row.get('alsoIn') or []]
    for step, name, entry, index in candidates:
        data, reason = archives.read(name, entry, index)
        if data is None:
            tried.append(reason)
            continue
        digest = hashlib.sha256(data).hexdigest()
        if len(data) != row['size'] or digest != row['sha256']:
            tried.append('SHA-256 mismatch: %s :: %s (%d bytes, %s)' % (name, entry, len(data), digest[:16]))
            continue
        return {'status': 'resolved', 'step': step, 'input': os.path.join(archives.data_dir, name), 'archive': name, 'exeEntry': entry,
                'entryIndex': index, 'label': '%s :: %s #%d' % (name, entry, index), 'tried': tried}
    return {'status': 'unresolved', 'step': None, 'input': None, 'archive': None, 'exeEntry': None, 'entryIndex': None, 'label': None,
            'tried': tried}


def resolve_data_dir(explicit):
    if explicit:
        return explicit
    import starfield_mesh_cover
    return starfield_mesh_cover.resolve_data_dir(None)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--manifest', required=True)
    parser.add_argument('--out', required=True)
    parser.add_argument('--data')
    parser.add_argument('--roles', default='cover,edge')
    parser.add_argument('--limit', type=int)
    parser.add_argument('--filter')
    args = parser.parse_args(argv)
    with open(args.manifest, encoding='utf-8') as f:
        manifest = json.load(f)
    data_dir = resolve_data_dir(args.data)
    roles = {r.strip() for r in args.roles.split(',') if r.strip()}
    rows = [row for row in manifest['files'] if row['role'] in roles]
    if args.filter:
        rows = [row for row in rows if args.filter.lower() in json.dumps(row).lower()]
    if args.limit:
        rows = rows[:args.limit]
    archives = Archives(data_dir)
    samples = []
    counts = {'resolved': 0, 'unresolved': 0, 'bySteps': {}}
    for index, row in enumerate(rows):
        resolution = resolve(row, archives)
        counts[resolution['status']] += 1
        if resolution['step']:
            counts['bySteps'][resolution['step']] = counts['bySteps'].get(resolution['step'], 0) + 1
        samples.append({'id': row['name'], 'name': row['name'], 'kind': 'mesh', 'key': row['cell'], 'role': row['role'],
                        'entry': resolution['exeEntry'] or row['entry'], 'entryIndex': resolution['entryIndex'],
                        'archive': resolution['archive'], 'sha256': row['sha256'], 'size': row['size'], 'tags': row.get('tags'),
                        'primarySource': row['source'], 'platform': None, 'game': None, 'resolution': resolution})
        print('[%d/%d] %s: %s (%s)' % (index + 1, len(rows), row['name'], resolution['status'],
                                       resolution['step'] or '; '.join(resolution['tried'])[:200]), flush=True)
    document = {'schema': 'gate2-starfield-resolved/1', 'reader': 'starfield', 'manifest': os.path.abspath(args.manifest),
                'data': data_dir, 'roles': sorted(roles), 'counts': counts, 'samples': samples}
    os.makedirs(os.path.dirname(os.path.abspath(args.out)) or '.', exist_ok=True)
    with open(args.out, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(document, f, indent=1)
    print('resolved %d, unresolved %d, by step %r (Data %s)' % (counts['resolved'], counts['unresolved'], counts['bySteps'], data_dir))
    return 0 if counts['unresolved'] == 0 else 1


if __name__ == '__main__':
    sys.exit(main())

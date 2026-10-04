# SPDX-License-Identifier: 0BSD
"""Gate-1c cover resolution: every row of the cut-1c cover manifest to the container the BMT exe reads, SHA-256 checked.

Usage::

    python gate1c_resolve.py --manifest <cut1c-cover-manifest.json> --sample-root <Sample> --out <resolved.json>
                             [--roles design,proposed,...] [--limit N] [--filter substring] [--payload-dir <dir>]
                             [--steam-library <steamapps/common> ...]

Candidates are tried in manifest order (the primary source, then every ``alsoIn``), exactly as the test project's
``Cut1cFixtureResolver`` tries them: an archive candidate is addressed by DIRECTORY INDEX, never by name or id lookup
(ARCH3D.BSA repeats ids and last-wins path lookup reaches only one copy, plan decision D6), and the entry name at that
index must match (a ROB segment's type word too), so a reshuffled archive is rejected rather than silently resliced. An
LZSS entry's stored bytes are checked against the candidate's stored SHA-256 before they are expanded, and the payload
against the row's size and SHA-256. ``Sample/...`` sources resolve under the sample root (``BETHESDA_TEST_DATA_ROOT``
when set), ``<SteamLibrary>/<game>/<path>`` under every Steam library this machine has (or ``--steam-library``).

Per row the output records the container the exe reads (the resolved candidate), its kind, and the name the exe's archive
listing gives the entry (``exeEntry``): a numbered XnGine BSA lists the k-th LATER record of a repeated id as
``<id>~<k>`` (slice 8, D6), a named XnGine BSA keeps its directory name, a ROB lists a segment as ``NAME.3D``; a loose
file has no entry. A named entry or ROB segment whose name repeats EARLIER in the same container cannot be addressed
by path (last-wins), which ``exeEntryShadowed`` records so the gate can refuse the row instead of reading the other copy.
It also records what the oracles need: the plane-header size (10 for Battlespire, else 8), the object id the LEGACY
``classic mesh`` route parses the record with (the numbered id for ARCH3D, the directory or segment index for an XnGine
BSA or ROB entry, 0 for a loose file), the ROB stem whose map palette a Redguard segment takes, and the data roots the
texture oracle searches (the container's own folder; the readers' companion locations reach ARENA2, 3dart and its
parent, fxart and GAMEDATA from there). With ``--payload-dir`` every resolved payload is written there (a few KiB to
769 KB each; never a whole archive), named in the output.

Shares no code with BMT's C# readers. Standard library only.
"""

import argparse
import hashlib
import json
import os
import string
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from xngine_probe import lzss_expand  # noqa: E402

ROLES = ('design', 'proposed', 'alternate', 'declined-control', 'edge-control')
PRODUCIBLE_ROLES = ('design', 'proposed', 'alternate', 'edge-control')
SAMPLE_PREFIX = 'Sample/'
STEAM_PREFIX = '<SteamLibrary>/'
NAMED_RECORD = 0x0100
NUMBERED_RECORD = 0x0200
ROB_SEGMENT_HEADER = 80
DUPLICATE_SEPARATOR = '~'
GAME_PLANE_HEADER = {'Battlespire': 10, 'Daggerfall': 8, 'Redguard': 8}


def sha256_hex(data):
    return hashlib.sha256(data).hexdigest()


def steam_library_roots(explicit=None):
    """Every Steam ``common`` folder to probe: the explicit ones, then each drive's usual library spellings."""
    roots = list(explicit or [])
    if os.name == 'nt':
        for letter in string.ascii_uppercase[2:]:
            drive = letter + ':\\'
            if not os.path.isdir(drive):
                continue
            for parts in (('SteamLibrary', 'steamapps', 'common'), ('SteamLibrary', 'SteamApps', 'common'),
                          ('Steam', 'steamapps', 'common'), ('Program Files (x86)', 'Steam', 'steamapps', 'common')):
                roots.append(os.path.join(drive, *parts))
    else:
        roots += [os.path.expanduser('~/.steam/steam/steamapps/common')]
    seen = []
    for root in roots:
        if root not in seen:
            seen.append(root)
    return seen


def locate(source, sample_root, steam_roots):
    """A manifest source string as an existing file on this machine, or None."""
    if source.startswith(SAMPLE_PREFIX):
        path = os.path.join(sample_root, *source[len(SAMPLE_PREFIX):].split('/'))
        return path if os.path.isfile(path) else None
    if source.startswith(STEAM_PREFIX):
        rest = source[len(STEAM_PREFIX):]
        for root in steam_roots:
            path = os.path.join(root, *rest.split('/'))
            if os.path.isfile(path):
                return path
    return None


class XnGineBsa:
    """An XnGine BSA's directory, read with seeks (the 4-byte head and the directory at the end of the file only): u16
    count + u16 record type at 0, payloads tiling from offset 4, the directory of 18-byte name records (12-byte name, u16
    flag where 0x0100 marks per-entry LZSS, i32 size) or 8-byte number records (u32 id, i32 size) at the end."""

    def __init__(self, path):
        self.path = path
        size = os.path.getsize(path)
        with open(path, 'rb') as handle:
            count, rtype = struct.unpack('<HH', handle.read(4))
            record = {NAMED_RECORD: 18, NUMBERED_RECORD: 8}.get(rtype)
            if not count or record is None:
                raise ValueError('%s: not an XnGine BSA (count %d, type 0x%04x)' % (path, count, rtype))
            directory = size - count * record
            if directory < 4:
                raise ValueError('%s: the directory does not fit' % path)
            handle.seek(directory)
            table = handle.read(count * record)
        self.numbered = rtype == NUMBERED_RECORD
        self.entries = []
        position = 4
        for index in range(count):
            raw = table[index * record:(index + 1) * record]
            if self.numbered:
                ident, length = struct.unpack_from('<Ii', raw, 0)
                name, compressed = str(ident), False
            else:
                name = raw[:12].split(b'\0', 1)[0].decode('ascii', 'replace')
                compressed = struct.unpack_from('<H', raw, 12)[0] == 0x0100
                length = struct.unpack_from('<i', raw, 14)[0]
            self.entries.append({'index': index, 'name': name, 'offset': position, 'size': length, 'compressed': compressed})
            position += length
        if position != directory:
            raise ValueError('%s: payloads end at %d, the directory starts at %d' % (path, position, directory))

    def stored(self, index):
        entry = self.entries[index]
        with open(self.path, 'rb') as handle:
            handle.seek(entry['offset'])
            return handle.read(entry['size'])

    def listed_name(self, index):
        """The exe's listing name (D6): the numbered id, or ``<id>~<k>`` for the k-th later record of a repeated id."""
        name = self.entries[index]['name']
        if not self.numbered:
            return name
        earlier = sum(1 for entry in self.entries[:index] if entry['name'] == name)
        return name if earlier == 0 else '%s%s%d' % (name, DUPLICATE_SEPARATOR, earlier)

    def shadowed(self, index):
        """True when a named entry's name repeats earlier in the directory (path lookup is last-wins); never for a
        numbered archive, whose repeats the D6 names separate."""
        if self.numbered:
            return False
        name = self.entries[index]['name'].upper()
        return any(entry['name'].upper() == name for entry in self.entries if entry['index'] != index)


class RedguardRob:
    """A Redguard .ROB walked with seeks: OARC (BE u32 4, u32 count), OARD (BE u32 length), then segments of an 80-byte
    header (u32 next = 80 + size at +0, 8-byte name at +4, u32 type at +12, u32 size at +76) and payload, then END."""

    def __init__(self, path):
        self.path = path
        size = os.path.getsize(path)
        with open(path, 'rb') as handle:
            head = handle.read(20)
            if head[0:4] != b'OARC' or head[12:16] != b'OARD' or struct.unpack_from('>I', head, 4)[0] != 4:
                raise ValueError('%s: not a ROB' % path)
            count = struct.unpack_from('<I', head, 8)[0]
            length = struct.unpack_from('>I', head, 16)[0]
            if 20 + length + 4 != size:
                raise ValueError('%s: OARD length does not tile the file' % path)
            self.segments = []
            position = 20
            for index in range(count):
                handle.seek(position)
                header = handle.read(ROB_SEGMENT_HEADER)
                step = struct.unpack_from('<I', header, 0)[0]
                name = header[4:12].split(b'\0', 1)[0].decode('ascii', 'replace')
                segment_type = struct.unpack_from('<I', header, 12)[0]
                segment_size = struct.unpack_from('<I', header, 76)[0]
                if step != ROB_SEGMENT_HEADER + segment_size:
                    raise ValueError('%s: segment %d next pointer %d is not 80 + %d' % (path, index, step, segment_size))
                self.segments.append({'index': index, 'name': name, 'type': segment_type,
                                      'offset': position + ROB_SEGMENT_HEADER, 'size': segment_size})
                position += step
            handle.seek(position)
            if position != 20 + length or handle.read(4) != b'END ':
                raise ValueError('%s: segments do not tile to END' % path)

    def payload(self, index):
        segment = self.segments[index]
        with open(self.path, 'rb') as handle:
            handle.seek(segment['offset'])
            return handle.read(segment['size'])

    def shadowed(self, index):
        name = self.segments[index]['name'].upper()
        return any(s['name'].upper() == name for s in self.segments if s['index'] != index)


_CONTAINERS = {}


def open_container(path, kind):
    key = (os.path.normcase(os.path.abspath(path)), kind)
    if key not in _CONTAINERS:
        _CONTAINERS[key] = RedguardRob(path) if kind == 'rob' else XnGineBsa(path)
    return _CONTAINERS[key]


def read_candidate(candidate, sample_root, steam_roots):
    """(payload bytes or None, label, facts) for one candidate. ``facts`` carries the located path, the exe entry name,
    whether that name is shadowed, the stored size and SHA-256 of an LZSS entry and a ROB segment's type."""
    label = '%s :: %s%s' % (candidate['source'], candidate['entry'], '' if candidate.get('index') is None else ' #%d' % candidate['index'])
    path = locate(candidate['source'], sample_root, steam_roots)
    if path is None:
        return None, 'absent: ' + label, None
    kind = candidate['container']
    facts = {'path': os.path.abspath(path), 'kind': kind, 'exeEntry': None, 'exeEntryShadowed': False,
             'storedSize': None, 'storedSha256': None, 'segmentType': None}
    if kind == 'loose':
        with open(path, 'rb') as handle:
            return handle.read(), label, facts
    index = candidate.get('index')
    if index is None:
        return None, 'no index on an archive candidate: ' + label, None
    try:
        container = open_container(path, kind)
    except (OSError, ValueError, struct.error) as failure:
        return None, 'unreadable container (%s): %s' % (failure, label), None
    if kind == 'rob':
        if index < 0 or index >= len(container.segments):
            return None, 'segment index out of range: ' + label, None
        segment = container.segments[index]
        if segment['name'] != candidate['entry']:
            return None, "segment %d names '%s', not '%s': %s" % (index, segment['name'], candidate['entry'], label), None
        if candidate.get('segmentType') is not None and segment['type'] != candidate['segmentType']:
            return None, 'segment %d has type %d, not %d: %s' % (index, segment['type'], candidate['segmentType'], label), None
        facts.update(exeEntry=segment['name'] + '.3D', exeEntryShadowed=container.shadowed(index), segmentType=segment['type'])
        return container.payload(index), label, facts
    if index < 0 or index >= len(container.entries):
        return None, 'index out of range: ' + label, None
    entry = container.entries[index]
    if entry['name'] != candidate['entry']:
        return None, "index %d names '%s', not '%s': %s" % (index, entry['name'], candidate['entry'], label), None
    stored = container.stored(index)
    facts.update(exeEntry=container.listed_name(index), exeEntryShadowed=container.shadowed(index))
    if not entry['compressed']:
        if candidate.get('storedSha256'):
            return None, 'the manifest pins stored bytes but the entry is not compressed: ' + label, None
        return stored, label, facts
    if not candidate.get('storedSha256'):
        return None, 'the entry is LZSS-compressed but the manifest pins no stored digest: ' + label, None
    if len(stored) != candidate.get('storedSize') or sha256_hex(stored) != candidate['storedSha256']:
        return None, 'stored SHA-256 mismatch: ' + label, None
    facts.update(storedSize=len(stored), storedSha256=sha256_hex(stored))
    return lzss_expand(stored), label, facts


def candidates(row):
    primary = {'source': row['source'], 'entry': row['entry'], 'index': row.get('index'), 'container': row['container'],
               'storedSize': row.get('storedSize'), 'storedSha256': row.get('storedSha256'), 'segmentType': row.get('segmentType')}
    return [primary] + list(row.get('alsoIn') or [])


def legacy_object_id(container, entry, index):
    """The object id the legacy ``classic mesh`` route parses a record with (Cut1cXnGineCover.LegacyObjectId): the
    numbered id, the directory or segment index, 0 for a loose file."""
    if container == 'arch3d-bsa':
        return int(entry)
    if container == 'loose':
        return 0
    return int(index)


def resolve_row(row, sample_root, steam_roots):
    """The resolution dict of one manifest row (see the module docstring)."""
    tried = []
    step = 'source'
    for candidate in candidates(row):
        payload, label, facts = read_candidate(candidate, sample_root, steam_roots)
        if payload is None:
            tried.append(label)
            step = 'alsoIn'
            continue
        if len(payload) != row['size'] or sha256_hex(payload) != row['sha256']:
            tried.append('payload SHA-256 mismatch: ' + label)
            step = 'alsoIn'
            continue
        game = row['game']
        stem = os.path.splitext(os.path.basename(facts['path']))[0] if candidate['container'] == 'rob' else None
        return {
            'status': 'resolved', 'step': step, 'label': label, 'container': facts['path'], 'containerKind': candidate['container'],
            'entry': candidate['entry'], 'index': candidate.get('index'), 'exeEntry': facts['exeEntry'],
            'exeEntryShadowed': facts['exeEntryShadowed'], 'storedSize': facts['storedSize'], 'storedSha256': facts['storedSha256'],
            'segmentType': facts['segmentType'], 'payloadSize': len(payload), 'payloadSha256': sha256_hex(payload),
            'planeHeader': GAME_PLANE_HEADER.get(game, 8),
            'legacyObjectId': legacy_object_id(candidate['container'], candidate['entry'], candidate.get('index')),
            'robStem': stem, 'dataRoots': [os.path.dirname(facts['path'])], 'tried': tried,
        }, payload
    return {'status': 'unresolved', 'tried': tried}, None


def safe_name(text):
    return ''.join(c if c.isalnum() or c in '-_.' else '_' for c in text)[:80]


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--manifest', required=True)
    parser.add_argument('--sample-root', required=True)
    parser.add_argument('--out', required=True)
    parser.add_argument('--roles', default=','.join(ROLES))
    parser.add_argument('--limit', type=int, default=0)
    parser.add_argument('--filter')
    parser.add_argument('--payload-dir')
    parser.add_argument('--steam-library', action='append')
    args = parser.parse_args(argv)
    with open(args.manifest, 'rb') as handle:
        manifest = json.loads(handle.read().decode('utf-8'))
    roles = [r.strip() for r in args.roles.split(',') if r.strip()]
    unknown = [r for r in roles if r not in ROLES]
    if unknown:
        raise SystemExit('unknown role(s): %s (known: %s)' % (', '.join(unknown), ', '.join(ROLES)))
    steam_roots = steam_library_roots(args.steam_library)
    rows = [f for f in manifest.get('files') or [] if f.get('role') in roles]
    if args.filter:
        rows = [f for f in rows if args.filter.lower() in json.dumps(f).lower()]
    if args.limit:
        rows = rows[:args.limit]
    if args.payload_dir:
        os.makedirs(args.payload_dir, exist_ok=True)
    samples = []
    for number, row in enumerate(rows):
        resolution, payload = resolve_row(row, args.sample_root, steam_roots)
        if payload is not None and args.payload_dir:
            path = os.path.join(args.payload_dir, '%04d_%s.bin' % (number + 1, safe_name(row['name'])))
            with open(path, 'wb') as handle:
                handle.write(payload)
            resolution['payload'] = os.path.abspath(path)
        samples.append({
            'id': row['name'], 'name': row['name'], 'key': row['population'], 'role': row['role'], 'game': row['game'],
            'population': row['population'], 'entry': row['entry'], 'index': row.get('index'), 'tag': row.get('tag'),
            'sha256': row['sha256'], 'size': row['size'], 'storedSha256': row.get('storedSha256'),
            'segmentType': row.get('segmentType'), 'controls': [c['name'] for c in row.get('controls') or []],
            'declined': row.get('declined'), 'producible': row['role'] in PRODUCIBLE_ROLES, 'resolution': resolution,
        })
        print('%-40s %s %s' % (row['name'], resolution['status'],
                               resolution.get('exeEntry') or resolution.get('label') or '; '.join(resolution.get('tried') or [])))
    document = {
        'schema': 'gate1c-resolved/1',
        'manifest': os.path.abspath(args.manifest),
        'sampleRoot': os.path.abspath(args.sample_root),
        'steamLibraries': steam_roots,
        'roles': roles,
        'counts': {'resolved': sum(1 for s in samples if s['resolution']['status'] == 'resolved'),
                   'unresolved': sum(1 for s in samples if s['resolution']['status'] != 'resolved')},
        'samples': samples,
    }
    os.makedirs(os.path.dirname(os.path.abspath(args.out)) or '.', exist_ok=True)
    with open(args.out, 'w', encoding='utf-8', newline='\n') as handle:
        json.dump(document, handle, indent=1)
    print('resolved %d, unresolved %d -> %s' % (document['counts']['resolved'], document['counts']['unresolved'], args.out))
    return 0


if __name__ == '__main__':
    sys.exit(main())

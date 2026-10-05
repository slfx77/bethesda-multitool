#!/usr/bin/env python3
"""nif_cover_k1.py -- the cut-2 slice K1 cover manifest: the 20.0.0.4 scene graphs and the .kf they bind.

PURPOSE
    Writes tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-cover-manifest.json, the rows the K1 Bucket-B
    oracles read (Cut2NifK1CoverOracleTests, Cut2NifK1KfBindingTests), in the cut-1a manifest shape (keys, then files
    with role, source, entry, SHA-256, size and alsoIn) so the C# fixture resolver reads it unchanged:

      cover / skeleton  every skeleton.nif and skeletonbeast.nif of Oblivion - Meshes.bsa that the probe walks at scope
                        cut2 (the 34 little-endian 20.0.0.4 user-11 BS-11 skeletons). 'cover' marks the smallest set whose
                        block types together reach every type the 34 use, found by exhaustive search (fewest files, then
                        fewest bytes, then the entry paths), so it is proved minimal; 'skeleton' every other one: all are
                        read.
      cover             triggers/collisionboxstatic.nif, the one 20.0.0.4 scene graph FNV and FO3 ship, byte-identical on
                        FNV PC, X360, PS3 and FO3 PC: the primary source is the FNV Steam Final build, the others alsoIn.
      kf                the pinned 20.0.0.4 .kf (--kf, default: creatures/deer/recoil.kf at user 11 and
                        characters/_male/idleanims/onfire.kf at user 10, both all-LINEAR unit-quaternion streams over the
                        eight .kf types whose every target the nearest ancestor 20.0.0.4 skeleton names), each with a
                        `skeleton` object pinning that ancestor's entry and SHA-256.
      declined-control  the two Oblivion skeletons outside the key (characters/_1stperson/skeleton.nif at 10.1.0.106,
                        creatures/boxtest/skeleton.nif at 10.2.0.0), with the probe's decline reason.

    Every row also lists its distinct block types and block count. A file whose bytes another source reproduces (the
    installed Steam Oblivion or Fallout New Vegas Data folder, the console and FO3 archives) gets that source in alsoIn;
    a source whose bytes differ is left out, never listed.

INDEPENDENCE
    Nothing here calls BethesdaMultitool. The BSA reader and the walk are tools/scripts/nif_feature_probe.py's (the
    independent probe, scope cut2); this script only selects files and writes JSON.

USAGE
    python nif_cover_k1.py --out <manifest.json> [--sample <Sample dir>] [--probe-dir <tools/scripts>]
        [--kf <entry> ...]
    Read-only over the archives; one process; prints the selection and the cover proof.
"""
import argparse
import hashlib
import itertools
import json
import os
import posixpath
import string
import sys

OBLIVION_MESHES = 'Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data/Oblivion - Meshes.bsa'
OBLIVION_STEAM = '<SteamLibrary>/Oblivion/Data/Oblivion - Meshes.bsa'
FNV_STEAM_FINAL = 'Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/Fallout - Meshes.bsa'
COLLISION_BOX = 'meshes/triggers/collisionboxstatic.nif'
COLLISION_ALSO_IN = (
    'Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/Fallout - Meshes.bsa',
    'Sample/Builds/Fallout - New Vegas (2010-9-5, PS3 - Final)/PS3_GAME/USRDIR/DATA/FALLOUT - MESHES.BSA',
    'Sample/Builds/Fallout 3 (2026-2-15, Steam - Final)/Data/Fallout - Meshes.bsa',
    '<SteamLibrary>/Fallout New Vegas/Data/Fallout - Meshes.bsa',
)
DEFAULT_KF = ('meshes/creatures/deer/recoil.kf', 'meshes/characters/_male/idleanims/onfire.kf')
SKELETON_NAMES = ('skeleton.nif', 'skeletonbeast.nif')


def steam_library_roots():
    roots = []
    for letter in string.ascii_uppercase:
        drive = letter + ':/'
        if not os.path.isdir(drive):
            continue
        for tail in ('SteamLibrary/steamapps/common', 'SteamLibrary/SteamApps/common', 'Steam/steamapps/common',
                     'Program Files (x86)/Steam/steamapps/common'):
            if os.path.isdir(drive + tail):
                roots.append(drive + tail)
    return roots


def locate(sample, libraries, source):
    if source.startswith('<SteamLibrary>/'):
        rest = source[len('<SteamLibrary>/'):]
        for lib in libraries:
            full = os.path.join(lib, rest)
            if os.path.isfile(full):
                return full
        return None
    if source.startswith('Sample/'):
        full = os.path.join(sample, source[len('Sample/'):])
        return full if os.path.isfile(full) else None
    return source if os.path.isfile(source) else None


class Archive:
    """One BSA opened with the probe's reader; entries by lower-cased forward-slash path."""

    def __init__(self, p, path):
        self.p = p
        self.idx = p.read_bsa_index(path)
        self.f = open(path, 'rb')
        self.by_path = {p.entry_path(e).lower(): e for e in self.idx['entries']}

    def read(self, entry):
        e = self.by_path.get(entry.lower())
        if e is None:
            return None
        data, err = self.p.read_entry_payload(self.f, self.idx['flags'], e)
        return None if err else data

    def close(self):
        self.f.close()


def probe(p, data):
    """(header, blocks, declined): the scope-cut2 walk of one file."""
    try:
        h = p.parse_header(data, 'cut2')
    except p.Decline as e:
        return p.partial_header(data), None, str(e)
    blocks, errors = p.walk(data, h, False, 'cut2')
    if errors:
        raise SystemExit('the cut2 walk reports errors: %s' % errors[:3])
    return h, blocks, None


def row(p, role, source, entry, data, h, also_in):
    types = sorted({h['typeNames'][i] for i in h['typeIndex']})
    return {'role': role, 'source': source, 'entry': entry, 'sha256': hashlib.sha256(data).hexdigest(),
            'identity': 'sha256', 'size': len(data), 'key': p.key_string(h), 'blockCount': h['blockCount'],
            'blockTypes': types, 'alsoIn': also_in}


def type_cover(candidates, limit=8):
    """The smallest set cover of every block type over candidates [(path, size, types)], by exhaustive search: the
    fewest files, then the fewest bytes, then the sorted entry paths. Returns (chosen, universe, size proved minimal);
    raises when no cover of at most `limit` files exists (the search would not be exhaustive in reasonable time)."""
    universe = sorted(set().union(*(set(t) for _, _, t in candidates)))
    bit = {t: 1 << k for k, t in enumerate(universe)}
    full = (1 << len(universe)) - 1
    masks = [(c, sum(bit[t] for t in set(c[2]))) for c in sorted(candidates, key=lambda c: c[0])]
    for n in range(1, min(limit, len(masks)) + 1):
        best = None
        for combo in itertools.combinations(masks, n):
            mask = 0
            for _, m in combo:
                mask |= m
            if mask != full:
                continue
            rank = (sum(c[1] for c, _ in combo), [c[0] for c, _ in combo])
            if best is None or rank < best[0]:
                best = (rank, [c for c, _ in combo])
        if best is not None:
            return best[1], set(universe)
    raise SystemExit('no type cover of at most %d files' % limit)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    ap.add_argument('--out', required=True)
    ap.add_argument('--sample', default=os.environ.get('BETHESDA_TEST_DATA_ROOT') or
                    os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Sample'))
    ap.add_argument('--probe-dir', default=os.path.dirname(os.path.abspath(__file__)))
    ap.add_argument('--kf', action='append', help='a pinned 20.0.0.4 .kf entry of Oblivion - Meshes.bsa (repeatable)')
    args = ap.parse_args(argv)
    sys.dont_write_bytecode = True
    sys.path.insert(0, args.probe_dir)
    import nif_feature_probe as p  # noqa: E402

    libraries = steam_library_roots()
    oblivion_path = os.path.join(args.sample, OBLIVION_MESHES)
    oblivion = Archive(p, oblivion_path)
    steam_path = locate(args.sample, libraries, OBLIVION_STEAM)
    steam = Archive(p, steam_path) if steam_path else None
    primary = 'Sample/' + OBLIVION_MESHES

    def also_in_oblivion(entry, data):
        if steam is None:
            return []
        other = steam.read(entry)
        return [{'source': OBLIVION_STEAM, 'entry': entry}] if other == data else []

    skeletons, declined = [], []
    for entry in sorted(oblivion.by_path):
        if posixpath.basename(entry) not in SKELETON_NAMES:
            continue
        data = oblivion.read(entry)
        h, blocks, reason = probe(p, data)
        if reason is not None:
            r = row(p, 'declined-control', primary, entry, data, h, also_in_oblivion(entry, data))
            r['declined'] = reason
            declined.append(r)
            continue
        skeletons.append(row(p, 'skeleton', primary, entry, data, h, also_in_oblivion(entry, data)))

    chosen, universe = type_cover([(r['entry'], r['size'], r['blockTypes']) for r in skeletons])
    cover_entries = {c[0] for c in chosen}
    for r in skeletons:
        if r['entry'] in cover_entries:
            r['role'] = 'cover'
    print('%d 20.0.0.4 skeletons over %d block types; smallest type cover (exhaustive): %d files' % (
        len(skeletons), len(universe), len(chosen)))
    for c in chosen:
        print('  cover %s (%d bytes, %d types)' % (c[0], c[1], len(c[2])))

    # The FNV/FO3 collisionboxstatic.nif: primary the FNV Steam Final build, alsoIn every copy with the same bytes.
    fnv = Archive(p, os.path.join(args.sample, FNV_STEAM_FINAL))
    box = fnv.read(COLLISION_BOX)
    fnv.close()
    h, blocks, reason = probe(p, box)
    if reason is not None:
        raise SystemExit('collisionboxstatic.nif is declined at scope cut2: %s' % reason)
    box_also = []
    for source in COLLISION_ALSO_IN:
        full = locate(args.sample, libraries, source)
        if full is None:
            continue
        other = Archive(p, full)
        if other.read(COLLISION_BOX) == box:
            box_also.append({'source': source, 'entry': COLLISION_BOX})
        other.close()
    box_row = row(p, 'cover', 'Sample/' + FNV_STEAM_FINAL, COLLISION_BOX, box, h, box_also)

    # The pinned .kf and their nearest ancestor skeletons.
    by_entry = {r['entry']: r for r in skeletons}
    kf_rows = []
    for entry in args.kf or DEFAULT_KF:
        data = oblivion.read(entry)
        if data is None:
            raise SystemExit('no %s in %s' % (entry, oblivion_path))
        h, blocks, reason = probe(p, data)
        if reason is not None:
            raise SystemExit('%s is declined at scope cut2: %s' % (entry, reason))
        folder = posixpath.dirname(entry)
        skeleton = None
        while folder:
            candidate = folder + '/skeleton.nif'
            if candidate in by_entry:
                skeleton = by_entry[candidate]
                break
            folder = posixpath.dirname(folder)
        if skeleton is None:
            raise SystemExit('%s has no 20.0.0.4 ancestor skeleton' % entry)
        r = row(p, 'kf', primary, entry, data, h, also_in_oblivion(entry, data))
        r['skeleton'] = {'entry': skeleton['entry'], 'sha256': skeleton['sha256']}
        kf_rows.append(r)

    oblivion.close()
    if steam is not None:
        steam.close()
    files = sorted(skeletons, key=lambda r: r['entry']) + [box_row] + kf_rows + declined
    keys = {}
    for r in files:
        keys.setdefault(r.pop('key'), []).append(r)
    manifest = {
        'tool': 'tools/scripts/nif_cover_k1.py',
        'manifestSchema': 2,
        'purpose': 'cut-2 slice K1: every Oblivion 20.0.0.4 skeleton (the type cover marked cover), the FNV/FO3 '
                   'collisionboxstatic.nif, the pinned 20.0.0.4 .kf with their skeletons, and the two Oblivion '
                   'skeletons outside the key as decline controls',
        'scope': 'cut2',
        'blockTypeUniverse': sorted(universe),
        'totals': {'files': len(files), 'keys': len(keys), 'bytes': sum(r['size'] for r in files),
                   'typeCover': len(chosen), 'typeCoverProvedMinimal': True},
        'keys': [{'key': k, 'files': v} for k, v in sorted(keys.items())],
    }
    with open(args.out, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(manifest, f, indent=1)
        f.write('\n')
    print('wrote %s: %d files, %d keys' % (args.out, len(files), len(keys)))
    return 0


if __name__ == '__main__':
    sys.exit(main())

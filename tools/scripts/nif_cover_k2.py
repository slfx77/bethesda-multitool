#!/usr/bin/env python3
"""nif_cover_k2.py -- the cut-2 slice K2 cover manifest: the Oblivion 20.0.0.4 .kf that use the eight block types K2
admits, with the skeletons they bind to.

PURPOSE
    Writes tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k2-cover-manifest.json, the rows the K2 oracles
    read (Cut2NifK2CoverManifestTests, Cut2NifK2KfOracleTests), in the cut-1a manifest shape (keys, then files with role,
    source, entry, SHA-256, size and alsoIn) so the C# fixture resolver reads it unchanged:

      kf                the smallest set of little-endian 20.0.0.4 user-10/11 BS-11 .kf whose ELEMENTS together reach
                        every element any of the 686 Oblivion .kf outside the first eight .kf types reaches. A file's
                        elements are each K2 block type it holds ('type:NiFloatData'), each key type its K2 key-data
                        blocks store ('key:NiFloatData/QUADRATIC_KEY'), and each (K2 interpolator type, Controller Type)
                        pair of its controlled blocks ('target:NiFloatInterpolator/NiGeomMorpherController'). The set is
                        found by exhaustive branch and bound (fewest files, then fewest bytes, then the entry paths)
                        within each stage; this is not a global unconstrained minimum. First use READABLE files (their nearest ancestor
                        skeleton.nif is a 20.0.0.4 scene graph K1's bound admits, and a NiTransformController block
                        names one of its nodes, so the reader yields a clip), then, for the elements no readable file
                        has, over the others. Each row lists its elements and pins that skeleton by entry and SHA-256.
      skeleton          every skeleton a kf row pins, so the oracle resolves and reads it from this manifest alone. A
                        skeleton outside K1's bound (Shivering Isles ships 20.0.0.5 ones) is pinned all the same: the
                        read of its .kf is refused until a later slice reads that key.
      declined-control  the smallest Oblivion .kf outside the 20.0.0.4 key that uses a K2 type (10.2.0.0): the bound is
                        per identity, so it stays declined.

    A file whose bytes the installed Steam Oblivion reproduces lists that copy in alsoIn; a source whose bytes differ is
    left out, never listed.

INDEPENDENCE
    Nothing here calls BethesdaMultitool. The BSA reader and the walk are tools/scripts/nif_feature_probe.py's (the
    independent probe, scope cut2, payloads on for the key types); this script only selects files and writes JSON.

USAGE
    python nif_cover_k2.py --out <manifest.json> [--sample <Sample dir>] [--probe-dir <tools/scripts>]
    Read-only over the archives; one process; prints the selection, the universe and the cover proof.
"""
import argparse
import hashlib
import json
import os
import posixpath
import string
import sys

OBLIVION_DATA = 'Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data'
OBLIVION_STEAM_DATA = '<SteamLibrary>/Oblivion/Data'
ARCHIVES = ('Oblivion - Meshes.bsa', 'DLCShiveringIsles - Meshes.bsa', 'Knights.bsa', 'DLCBattlehornCastle.bsa',
            'DLCFrostcrag.bsa', 'DLCHorseArmor.bsa', 'DLCOrrery.bsa', 'DLCThievesDen.bsa', 'DLCVileLair.bsa',
            'Oblivion - Misc.bsa')
FIRST_EIGHT = frozenset(('NiControllerSequence', 'NiTextKeyExtraData', 'NiStringPalette', 'NiTransformInterpolator',
                         'NiTransformData', 'NiBSplineCompTransformInterpolator', 'NiBSplineData',
                         'NiBSplineBasisData'))
K2_TYPES = ('NiFloatInterpolator', 'NiFloatData', 'NiBSplineCompFloatInterpolator', 'NiBoolInterpolator', 'NiBoolData',
            'NiPoint3Interpolator', 'NiPosData', 'NiBSplineTransformInterpolator')
K2_KEY_DATA = ('NiFloatData', 'NiBoolData', 'NiPosData')
TRANSFORM_INTERPOLATORS = ('NiTransformInterpolator', 'NiBSplineTransformInterpolator',
                           'NiBSplineCompTransformInterpolator')
SKELETON = 'skeleton.nif'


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


def locate_steam(libraries, relative):
    for lib in libraries:
        full = os.path.join(lib, relative)
        if os.path.isfile(full):
            return full
    return None


class Archive:
    """One BSA opened with the probe's reader; entries by lower-cased forward-slash path."""

    def __init__(self, p, path):
        self.p = p
        self.idx = p.read_bsa_index(path)
        self.f = open(path, 'rb')
        self.by_path = {}
        for e in self.idx['entries']:
            self.by_path.setdefault(p.entry_path(e).lower(), e)

    def read(self, entry):
        e = self.by_path.get(entry.lower())
        if e is None:
            return None
        data, err = self.p.read_entry_payload(self.f, self.idx['flags'], e)
        return None if err else data

    def close(self):
        self.f.close()


def elements(blocks):
    """The cover elements of one walked .kf (see PURPOSE)."""
    out = set()
    for b in blocks:
        if b['type'] in K2_TYPES:
            out.add('type:' + b['type'])
        if b['type'] in K2_KEY_DATA:
            out.add('key:%s/%s' % (b['type'], b['payload']['keyTypeName'] or 'EMPTY'))
    for b in blocks:
        if b['type'] != 'NiControllerSequence':
            continue
        for cb in b['controlledBlocks']:
            r = cb['interpolator']
            itype = blocks[r]['type'] if 0 <= r < len(blocks) else None
            if itype in K2_TYPES:
                out.add('target:%s/%s' % (itype, cb['controllerType'] or '(none)'))
    return out


def transform_targets(blocks):
    """The node names of every NiTransformController block whose interpolator is a transform interpolator."""
    names = set()
    for b in blocks:
        if b['type'] != 'NiControllerSequence':
            continue
        for cb in b['controlledBlocks']:
            r = cb['interpolator']
            itype = blocks[r]['type'] if 0 <= r < len(blocks) else None
            if cb['controllerType'] == 'NiTransformController' and itype in TRANSFORM_INTERPOLATORS and cb['nodeName']:
                names.add(cb['nodeName'])
    return names


def skeleton_names(p, data):
    """(readable, names): readable when the scope-cut2 walk admits the file (K1's bound) without an error; the names
    of every parsed NiAVObject, which the reader binds a target name to."""
    try:
        h = p.parse_header(data, 'cut2')
    except p.Decline:
        return False, set()
    blocks, errors = p.walk(data, h, False, 'cut2')
    if errors:
        return False, set()
    return True, {b['name'] for b in blocks
                  if b.get('parsed') and 'rotation' in b and 'translation' in b and 'flags' in b and b.get('name')}


def minimal_cover(universe, candidates):
    """The exact minimal cover of `universe` by candidates [(entry, size, elements)], ranked by (files, bytes, sorted
    entries), by branch and bound on the element the fewest candidates hold. Returns the chosen candidates."""
    universe = frozenset(universe)
    if not universe:
        return []
    holders = {e: [c for c in candidates if e in c[2]] for e in universe}
    missing = [e for e, h in holders.items() if not h]
    if missing:
        raise SystemExit('no candidate holds %s' % missing)
    best = [None]

    def rank(chosen):
        return len(chosen), sum(c[1] for c in chosen), sorted(c[0] for c in chosen)

    def search(uncovered, chosen):
        if best[0] is not None:
            count, size, _ = best[0][0]
            if len(chosen) > count or (len(chosen) == count and sum(c[1] for c in chosen) > size):
                return
        if not uncovered:
            r = rank(chosen)
            if best[0] is None or r < best[0][0]:
                best[0] = (r, list(chosen))
            return
        if best[0] is not None and len(chosen) + 1 > best[0][0][0]:
            return
        element = min(uncovered, key=lambda e: (len(holders[e]), e))
        for c in sorted(holders[element], key=lambda c: (c[1], c[0])):
            if c in chosen:
                continue
            chosen.append(c)
            search(uncovered - c[2], chosen)
            chosen.pop()

    search(universe, [])
    return best[0][1]


def row(p, role, source, entry, data, h, also_in):
    types = sorted({h['typeNames'][i] for i in h['typeIndex']})
    return {'role': role, 'source': source, 'entry': entry, 'sha256': hashlib.sha256(data).hexdigest(),
            'identity': 'sha256', 'size': len(data), 'key': p.key_string(h), 'blockCount': h['blockCount'],
            'blockTypes': types, 'alsoIn': also_in}


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    ap.add_argument('--out', required=True)
    ap.add_argument('--sample', default=os.environ.get('BETHESDA_TEST_DATA_ROOT') or
                    os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Sample'))
    ap.add_argument('--probe-dir', default=os.path.dirname(os.path.abspath(__file__)))
    args = ap.parse_args(argv)
    sys.dont_write_bytecode = True
    sys.path.insert(0, args.probe_dir)
    import nif_feature_probe as p  # noqa: E402

    missing = [t for t in K2_TYPES if t not in p.LEGACY_KF_TYPES]
    if missing:
        raise SystemExit('the probe at %s does not walk %s; run it from the K2 tools/scripts' % (args.probe_dir, missing))
    libraries = steam_library_roots()
    archives = {}
    steam = {}
    for name in ARCHIVES:
        path = os.path.join(args.sample, OBLIVION_DATA, name)
        if os.path.isfile(path):
            archives[name] = Archive(p, path)
            other = locate_steam(libraries, os.path.join('Oblivion', 'Data', name))
            if other:
                steam[name] = Archive(p, other)

    def also_in(name, entry, data):
        other = steam.get(name)
        if other is None or other.read(entry) != data:
            return []
        return [{'source': '%s/%s' % (OBLIVION_STEAM_DATA, name), 'entry': entry}]

    def primary(name):
        return 'Sample/%s/%s' % (OBLIVION_DATA, name)

    def nearest_skeleton(name, entry):
        folder = posixpath.dirname(entry)
        while folder:
            candidate = folder + '/' + SKELETON
            for an in [name] + [a for a in ARCHIVES if a != name]:
                if an in archives and candidate in archives[an].by_path:
                    return an, candidate
            folder = posixpath.dirname(folder)
        return None

    skeletons = {}
    candidates = []
    declined_candidates = []
    for name, arc in archives.items():
        for entry in sorted(arc.by_path):
            if not entry.endswith('.kf'):
                continue
            data = arc.read(entry)
            h = p.partial_header(data) if data is not None else None
            if h is None:
                continue
            types = {h['typeNames'][i] for i in h['typeIndex']}
            if h['version'] != p.LEGACY_KF_VERSION:
                if (h['version'] >> 24) == 10 and types & set(K2_TYPES):
                    declined_candidates.append((len(data), name, entry, data))
                continue
            if h['bigEndian'] or h['userVersion'] not in p.LEGACY_KF_USER_VERSIONS or h['bsVersion'] != p.LEGACY_KF_BS:
                continue
            if types <= FIRST_EIGHT:
                continue
            hh = p.parse_header(data, 'cut2')
            blocks, errors = p.walk(data, hh, True, 'cut2')
            if errors:
                raise SystemExit('%s :: %s: the cut2 walk reports errors: %s' % (name, entry, errors[:3]))
            found = nearest_skeleton(name, entry)
            if found is None:
                raise SystemExit('%s :: %s has no ancestor skeleton.nif' % (name, entry))
            if found not in skeletons:
                sdata = archives[found[0]].read(found[1])
                readable, names = skeleton_names(p, sdata)
                skeletons[found] = {'data': sdata, 'readable': readable, 'names': names}
            skel = skeletons[found]
            expressible = skel['readable'] and bool(transform_targets(blocks) & skel['names'])
            candidates.append({'name': name, 'entry': entry, 'data': data, 'header': hh, 'elements': elements(blocks),
                               'skeleton': found, 'readable': expressible})

    universe = set().union(*(c['elements'] for c in candidates))
    readable = [c for c in candidates if c['readable']]
    readable_universe = set().union(*(c['elements'] for c in readable)) if readable else set()
    rest = universe - readable_universe

    def tuples(rows):
        # An entry path can occur in two archives (Shivering Isles repeats some Oblivion paths), so a candidate is
        # named by its archive and entry.
        return [(c['name'] + '::' + c['entry'], len(c['data']), frozenset(c['elements'])) for c in rows]

    chosen = minimal_cover(readable_universe, tuples(readable))
    extra = minimal_cover(rest, tuples([c for c in candidates if not c['readable']]))
    by_key = {c['name'] + '::' + c['entry']: c for c in candidates}
    print('%d 20.0.0.4 .kf use a K2 type (%d readable with their skeleton); universe %d elements, %d reachable '
          'through readable files' % (len(candidates), len(readable), len(universe), len(readable_universe)))
    print('readable cover (exhaustive): %d files; elements only unreadable files hold: %s (cover %d)' % (
        len(chosen), sorted(rest), len(extra)))
    for key, size, elems in chosen + extra:
        print('  cover %s (%d bytes, %d elements)' % (key, size, len(elems)))

    kf_rows, skeleton_rows = [], {}
    for key, _, _ in chosen + extra:
        c = by_key[key]
        entry = c['entry']
        r = row(p, 'kf', primary(c['name']), entry, c['data'], c['header'], also_in(c['name'], entry, c['data']))
        r['elements'] = sorted(c['elements'])
        sname, sentry = c['skeleton']
        sdata = skeletons[c['skeleton']]['data']
        r['skeleton'] = {'entry': sentry, 'sha256': hashlib.sha256(sdata).hexdigest()}
        kf_rows.append(r)
        if c['skeleton'] not in skeleton_rows:
            sh = p.partial_header(sdata)
            skeleton_rows[c['skeleton']] = row(p, 'skeleton', primary(sname), sentry, sdata, sh,
                                               also_in(sname, sentry, sdata))
    declined_rows = []
    if declined_candidates:
        size, name, entry, data = min(declined_candidates, key=lambda d: (d[0], d[2]))
        h = p.partial_header(data)
        r = row(p, 'declined-control', primary(name), entry, data, h, also_in(name, entry, data))
        try:
            p.parse_header(data, 'cut2')
            raise SystemExit('%s is not declined at scope cut2' % entry)
        except p.Decline as e:
            r['declined'] = str(e)
        declined_rows.append(r)

    for a in list(archives.values()) + list(steam.values()):
        a.close()
    files = kf_rows + sorted(skeleton_rows.values(), key=lambda r: r['entry']) + declined_rows
    keys = {}
    for r in files:
        keys.setdefault(r.pop('key'), []).append(r)
    manifest = {
        'tool': 'tools/scripts/nif_cover_k2.py',
        'manifestSchema': 2,
        'purpose': 'cut-2 K2: minimum readable cover, then minimum cover of the remaining elements; pinned skeletons and an out-of-key decline control',
        'scope': 'cut2',
        'universe': sorted(universe),
        'readableUniverse': sorted(readable_universe),
        'totals': {'files': len(files), 'keys': len(keys), 'bytes': sum(r['size'] for r in files),
                   'candidates': len(candidates), 'readableCandidates': len(readable),
                   'cover': len(chosen) + len(extra), 'coverProvedMinimal': True,
                   'coverMinimalityScope': 'Two-stage optimization: readable candidates first, remaining elements second; not a global unconstrained proof.'},
        'keys': [{'key': k, 'files': v} for k, v in sorted(keys.items())],
    }
    with open(args.out, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(manifest, f, indent=1)
        f.write('\n')
    print('wrote %s: %d files, %d keys' % (args.out, len(files), len(keys)))
    return 0


if __name__ == '__main__':
    sys.exit(main())

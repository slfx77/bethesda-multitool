# SPDX-License-Identifier: 0BSD
"""Hops B, C and E on XnGine artifacts: gate 1a's hops, with the image comparisons an inspection dump cannot feed.

``mesh dump`` reads with the inspection purpose, and the XnGine readers build no image payload under it (plan decision
D9): a dump image carries its Original record bytes (``TEXTURE.nnn`` or ``BSI``) and descriptor, never the PNG the GLB
and the package embed. Gate 1a's image checks decode the dump's payload, so they cannot run unchanged here; everything
else does:

* Hop B is gate 1a's ``hop_b.run`` over an AUGMENTED copy of the dump whose every image carries, as its standard payload,
  an RGB PNG built here from the INDEPENDENT texture oracle (the record's frame-0 indices through the expansion of the
  palette's original bytes, ``texture_probe``). Gate 1a's own image check then compares every GLB PNG with that
  expectation within 1/255, and its controls run unchanged. Its BC1-endpoint control has nothing to act on (no XnGine
  image is block-compressed) and is recorded under ``controlsOutOfScope`` instead; the XnGine control (one palette
  index changed in a copy of the GLB PNG) exercises the same image check. Two XnGine checks are added: no primitive is
  empty in the dump or the GLB (plan D5 keeps every primitive drawable), and a ``.3DC`` clip's GLB sampler input ends at
  N/15 (the derived final key, plan section 4).
* Hop C is gate 1a's hop C (package version, declarations, streams, the version-8-to-17 records, the face-flip and
  record controls) with its image check replaced: every packed image is packed as the dump image's form says
  (``StandardPayload``, or ``Derivation`` for a frame-0 derivation) and decodes, with zlib alone, to the oracle's indices
  and palette; control: one byte of the first packed PNG's IDAT changed in a copy of the package.
* Hop E is gate 1a's hop E geometry comparison (and its UV-swap control) with its image check replaced: both writers
  copy the reader's PNG byte for byte (the GLB writer's ``png-copy`` recipe, the Blender writer's StandardPayload
  packing), so every GLB-bound PNG must be byte-identical to the package image of the same dump image; control: one
  byte of the first packed PNG changed in a copy of the package.

Nothing here imports or runs writer code.
"""

import base64
import io
import json
import os
import traceback
import zipfile

import numpy as np

import gate1c_common as common
import hop_a4x
from gate1a_common import HopResult, Mismatch, OracleError, f32, sha256_bytes

CONTROL_BC1 = 'swapped BC1 endpoints re-encoded into a copy of the GLB PNG'
CONTROL_GLB_INDEX = 'one palette index changed in a copy of the GLB PNG'
CONTROL_PACKED_IDAT = "one byte of the first packed PNG's IDAT changed in a copy of the package"
CONTROL_PACKED_BYTES = 'one byte of the first packed PNG changed in a copy of the package'
CHECK_EMPTY = 'XnGine: no empty primitive in the dump or the GLB'
CHECK_CLIP_END = 'XnGine: a .3DC clip ends at N/15 in the GLB'
CHECK_C_IMAGES = 'XnGine images: packing form and the zlib decode of every packed PNG against the oracle'
CHECK_E_IMAGES = 'XnGine images: every GLB PNG byte-identical to the package image of the same dump image'
B_CONTROLS_ADDED = (CONTROL_GLB_INDEX,)
C_CONTROLS_ADDED = (CONTROL_PACKED_IDAT,)
E_CONTROLS_ADDED = (CONTROL_PACKED_BYTES,)


# --------------------------------------------------------------------------- the augmented dump (hop B)

def expected_png(image, palette):
    """An RGB PNG of the oracle's frame 0 through the palette expansion (Pillow writes it; nothing of BMT's)."""
    from PIL import Image
    import texture_probe  # noqa: F401 - the rows came from it
    plte = np.frombuffer(palette['plte'], dtype=np.uint8).reshape(-1, 3)
    indices = np.frombuffer(image['frame0'], dtype=np.uint8)
    rgb = plte[indices].reshape(image['height'], image['width'], 3)
    buffer = io.BytesIO()
    Image.fromarray(rgb, 'RGB').save(buffer, format='PNG')
    return buffer.getvalue()


def frame0_indices(oracle, image):
    """The decoded frame-0 indices of one oracle image row, decoded again here from the companion (the A4x rows keep
    only their digest); each companion file is parsed once per sample."""
    import texture_probe
    cache = oracle._cache.setdefault('companions', {})
    if image['container'] == 'TEXTURE.nnn':
        if image['path'] not in cache:
            with open(image['path'], 'rb') as handle:
                data = handle.read()
            cache[image['path']] = texture_probe.df_texture_parse(data, os.path.basename(image['path']), decode_pixels=True,
                                                                  refuse_malformed=False)
        frames = cache[image['path']]['records'][image['record']]['frames']
    else:
        key = (image['path'], image['companion'])
        if key not in cache:
            with open(image['path'], 'rb') as handle:
                archive = handle.read()
            _, by_stem = texture_probe.bsi_archive_entries(archive)
            entry = by_stem[image['companion'].upper()[:-4]]
            cache[key] = texture_probe.bsi_parse(texture_probe.bsi_entry_bytes(archive, entry), image['companion'])
        frames = cache[key]['images'][0]['frames']
    if common.sha256_hex(frames[0]) != image['frame0_sha256']:
        raise OracleError('the second decode of %s disagrees with the oracle row' % image['material'])
    return frames[0]


def augmented_dump(sample, oracle, work_dir):
    """A copy of the dump whose images carry the oracle's expectation as their standard payload; returns (path, notes).
    An image whose Original digest differs from the oracle's row is left without one, so hop B's image check reports it
    as an expectation it cannot build (a FAIL), never a silent pass."""
    envelope = common.load_json(sample['dump'])
    images = envelope['document'].get('images') or []
    notes = []
    if not images:
        return sample['dump'], notes
    rows = oracle.texture_rows()
    for index, image in enumerate(images):
        source = image.get('source') or {}
        if index >= len(rows['images']):
            notes.append({'image': index, 'note': 'the oracle has no row for it'})
            continue
        row = rows['images'][index]
        if (source.get('original') or {}).get('sha256') != row['original']['sha256']:
            notes.append({'image': index, 'note': 'Original digest differs from the oracle; no expectation attached'})
            continue
        row = dict(row, frame0=frame0_indices(oracle, row))
        png = expected_png(row, rows['palettes'][row['palette']])
        descriptor = dict(source.get('descriptor') or {})
        descriptor.update({'channels': 'Rgb', 'pixelFormatNamespace': 'png', 'pixelFormatCode': 'rgb8', 'bitsPerPixel': 24})
        source['standardPayload'] = {
            'payload': {'container': 'png', 'byteLength': len(png), 'sha256': sha256_bytes(png),
                        'content': base64.b64encode(png).decode('ascii')},
            'descriptor': descriptor, 'note': 'gate-1c oracle expectation (texture_probe frame 0 through the palette expansion)',
            'evidence': 'independent of the reader'}
        notes.append({'image': index, 'expectationSha256': sha256_bytes(png), 'name': image.get('name')})
    os.makedirs(work_dir, exist_ok=True)
    path = os.path.join(work_dir, 'dump-with-oracle-expectations.json')
    with open(path, 'w', encoding='utf-8') as handle:
        json.dump(envelope, handle)
    return path, notes


# --------------------------------------------------------------------------- hop B

def empty_primitive_findings(xdump, glb):
    findings = []
    for prim in xdump.primitives():
        if prim.vertex_count == 0 or len(prim.indices) < 3:
            findings.append('dump primitive %s: %d vertices, %d indices' % (prim.name, prim.vertex_count, len(prim.indices)))
    for gi, mesh in enumerate(glb.json.get('meshes', [])):
        for pi, primitive in enumerate(mesh.get('primitives', [])):
            count = glb.json['accessors'][primitive['attributes']['POSITION']]['count']
            indices = glb.json['accessors'][primitive['indices']]['count'] if 'indices' in primitive else 0
            if count == 0 or indices < 3:
                findings.append('GLB mesh %d primitive %d: %d positions, %d indices' % (gi, pi, count, indices))
    return findings


def clip_end_findings(glb, frames):
    """The GLB clip's end: the largest sampler input of the animation must be N/15 in float32 (the derived final key);
    one animation exactly. Returns (findings, end)."""
    animations = glb.json.get('animations') or []
    if frames < 2:
        return (['a single-frame stack carries %d GLB animation(s)' % len(animations)] if animations else []), None
    if len(animations) != 1:
        return ['%d GLB animations, expected the one pose clip' % len(animations)], None
    end = None
    for sampler in animations[0].get('samplers') or []:
        times = glb.accessor(sampler['input']).reshape(-1)
        if len(times):
            end = float(times.max()) if end is None else max(end, float(times.max()))
    expected = f32(np.float32(frames) / np.float32(common.CLIP_RATE))
    if end is None:
        return ['the GLB animation has no keyed sampler'], None
    if end != expected:
        return ['the GLB clip ends at %r, expected N/15 = %r' % (end, expected)], end
    return [], end


def glb_index_control(sample, glb_bytes, augmented_path, work_dir):
    """The XnGine hop-B control: pixel 0 of the first bound GLB PNG repainted with another palette entry's color in a
    copy of the GLB; gate 1a's image check must report it against the augmented dump."""
    import hop_b
    from dump_reader import Dump
    from glb_reader import Glb
    control = {'name': CONTROL_GLB_INDEX, 'detected': None, 'detail': None, 'firstMismatch': None}
    glb = Glb(glb_bytes)
    dump = Dump(augmented_path)
    pairing = hop_b.GlbDumpPairing(glb, dump)
    target = None
    for gi, gmat in enumerate(glb.json.get('materials', [])):
        binding = (gmat.get('pbrMetallicRoughness') or {}).get('baseColorTexture')
        if binding is not None:
            target = glb.texture_image(binding['index'])[0]
            break
    if target is None:
        control['detail'] = 'not applicable: no textured material'
        return control
    from PIL import Image
    png, _ = glb.image_bytes(target)
    with Image.open(io.BytesIO(png)) as im:
        im.load()
        palette = im.getpalette() if im.mode == 'P' else None
        rgba = np.array(im.convert('RGBA'), dtype=np.uint8)
    mutated = rgba.copy()
    replacement = None
    if palette:
        colors = np.array(palette, dtype=np.int16).reshape(-1, 3)
        current = rgba[0, 0, :3].astype(np.int16)
        for color in colors:
            if np.abs(color - current).max() > 1:
                replacement = color.astype(np.uint8)
                break
    if replacement is None:
        replacement = (rgba[0, 0, :3].astype(np.int16) + 64).clip(0, 255).astype(np.uint8)
    mutated[0, 0, :3] = replacement
    mutated_glb, spliced = hop_b.mutate_image_png(glb_bytes, target, rgba, mutated)
    os.makedirs(work_dir, exist_ok=True)
    path = os.path.join(work_dir, 'control-glb-palette-index.glb')
    with open(path, 'wb') as handle:
        handle.write(mutated_glb)
    probe = HopResult('B-control', sample['id'])
    hop_b.check_images(probe, Glb(mutated_glb), dump, pairing)
    failed = probe.checks[-1].passed is False
    control['detected'] = failed
    control['detail'] = 'pixel (0, 0) of GLB image %d repainted %r -> %r (%d pixel spliced, %s): %s' % (
        target, rgba[0, 0, :3].tolist(), replacement.tolist(), spliced, path, 'mismatch reported' if failed else 'NOT detected')
    control['firstMismatch'] = probe.checks[-1].mismatches[0].to_dict() if probe.checks[-1].mismatches else None
    return control


def run_b(sample, oracle, validator, work_dir):
    """Hop B (see the module docstring): gate 1a's hop B over the augmented dump, its out-of-scope BC1 control moved
    aside, plus the XnGine checks and control. Returns the hop dict (gate 1a's ``to_dict`` shape)."""
    import hop_b
    from glb_reader import Glb
    augmented, notes = augmented_dump(sample, oracle, work_dir)
    entry = hop_b.run(dict(sample, dump=augmented), validator, work_dir).to_dict()
    entry['augmentedDump'] = {'path': augmented, 'images': notes}
    out_of_scope = [c for c in entry['controls'] if c['name'] == CONTROL_BC1]
    entry['controls'] = [c for c in entry['controls'] if c['name'] != CONTROL_BC1]
    entry['controlsOutOfScope'] = [{'name': c['name'], 'reason': 'no XnGine image is block-compressed (palettized TEXTURE '
                                    'records and BSI images), so the BC1 mutation has nothing to act on; "%s" exercises the '
                                    'same image comparison' % CONTROL_GLB_INDEX, 'reported': c} for c in out_of_scope]
    extra = HopResult('B', sample['id'])
    try:
        with open(sample['glb'], 'rb') as handle:
            glb_bytes = handle.read()
        glb = Glb(glb_bytes)
        xdump = common.XDump(sample['dump'])
        check = extra.check(CHECK_EMPTY)
        findings = empty_primitive_findings(xdump, glb)
        if findings:
            check.fail(Mismatch('primitives', 'empty', findings[0]))
        else:
            check.ok('%d dump primitive(s), every one drawn' % len(xdump.primitives()))
        check = extra.check(CHECK_CLIP_END)
        if oracle.is_stack:
            findings, end = clip_end_findings(glb, oracle.stack_probe()['frame_count'])
            check.data['end'] = end
            if findings:
                check.fail(Mismatch('animations', 'value', findings[0]))
            else:
                check.ok('ends at %r' % end)
        else:
            check.skip('a static mesh has no clip')
        extra.controls.append(glb_index_control(sample, glb_bytes, augmented, os.path.join(work_dir, 'xngine-controls')))
    except OracleError as failure:
        extra.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        extra.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        extra.traceback = traceback.format_exc()
    return merge(entry, extra.to_dict())


def merge(entry, extra):
    """gate 1a's hop dict with the XnGine checks and controls appended; the verdicts recomputed over both."""
    entry['checks'] = list(entry['checks']) + extra['checks']
    entry['controls'] = list(entry['controls']) + extra['controls']
    if extra.get('error'):
        entry['error'] = (entry.get('error') + '; ' if entry.get('error') else '') + extra['error']
        entry['traceback'] = entry.get('traceback') or extra.get('traceback')
    entry['passed'] = not entry.get('error') and all(c['status'] != 'fail' for c in entry['checks'])
    entry['oracleValid'] = all(c.get('detected') is not False for c in entry['controls'])
    return entry


# --------------------------------------------------------------------------- hop C

def packed_image_findings(package, xdump, rows):
    findings = []
    images = xdump.document.get('images') or []
    manifest_rows = package.manifest.get('images') or []
    if len(manifest_rows) != len(images):
        return ['package %d image rows, dump %d' % (len(manifest_rows), len(images))], 0
    compared = 0
    for i, (row, image) in enumerate(zip(manifest_rows, images)):
        source = image.get('source') or {}
        expected_packing = 'Derivation' if source.get('derivation') is not None else 'StandardPayload'
        if row.get('packing') != expected_packing:
            findings.append('image %d packed as %r, the dump form says %r' % (i, row.get('packing'), expected_packing))
            continue
        data = package.image_payload(row)
        if data is None or i >= len(rows['images']):
            findings.append('image %d: no packed bytes or no oracle row' % i)
            continue
        compared += 1
        oracle_row = rows['images'][i]
        for finding in hop_a4x.png_findings(data, oracle_row, rows['palettes'][oracle_row['palette']]):
            findings.append('image %d (%s): %s' % (i, image.get('name'), finding))
    return findings, compared


def package_mutation(source_path, target_path, mutate_png):
    """A copy of the package whose first packed image entry is rewritten by ``mutate_png(bytes)``; returns the entry
    name or None. The manifest's stated SHA-256 of that row is updated too, so only the content changes."""
    import package_reader
    package = package_reader.Package(source_path)
    rows = package.manifest.get('images') or []
    path = next((row.get('path') for row in rows if row.get('path')), None)
    package.close()
    if path is None:
        return None
    replaced = {}

    def mutate(name, data):
        if name == path:
            replaced['new'] = mutate_png(data)
            return replaced['new']
        return data

    package_reader.mutate_package(source_path, target_path, mutate)
    manifest = None
    with zipfile.ZipFile(target_path) as archive:
        manifest = json.loads(archive.read('manifest.json').decode('utf-8'))
        entries = [(info, archive.read(info.filename)) for info in archive.infolist()]
    for row in manifest.get('images') or []:
        if row.get('path') == path:
            row['sha256'] = sha256_bytes(replaced['new'])
            row['byteLength'] = len(replaced['new'])
    with zipfile.ZipFile(target_path, 'w', compression=zipfile.ZIP_STORED) as archive:
        for info, data in entries:
            if info.filename == 'manifest.json':
                data = json.dumps(manifest).encode('utf-8')
            archive.writestr(zipfile.ZipInfo(info.filename, date_time=info.date_time), data)
    return path


def flip_idat_byte(png):
    """The PNG with the first IDAT payload byte's low bit flipped and that chunk's CRC rewritten (still a PNG
    container; its inflate either fails or yields other indices)."""
    import struct
    import zlib
    position = 8
    data = bytearray(png)
    while position + 8 <= len(data):
        length = struct.unpack_from('>I', data, position)[0]
        tag = bytes(data[position + 4:position + 8])
        if tag == b'IDAT' and length > 2:
            data[position + 8 + 2] ^= 0x01
            crc = zlib.crc32(bytes(data[position + 4:position + 8 + length])) & 0xFFFFFFFF
            struct.pack_into('>I', data, position + 8 + length, crc)
            return bytes(data)
        position += 12 + length
    data[-1] ^= 0x01
    return bytes(data)


def packed_idat_control(sample, xdump, rows, pristine_findings, compared, work_dir):
    """Hop C's XnGine control: the first packed PNG's first IDAT byte flipped in a copy of the package; the image check
    must report it where it passed on the pristine package."""
    import package_reader
    control = {'name': CONTROL_PACKED_IDAT, 'detected': None, 'detail': None, 'firstMismatch': None}
    if compared == 0:
        control['detail'] = 'not applicable: no packed image'
    elif pristine_findings:
        control['detected'] = False
        control['detail'] = 'the pristine image check already fails, so the change cannot be judged'
    else:
        os.makedirs(work_dir, exist_ok=True)
        mutated_path = os.path.join(work_dir, 'control-packed-idat.zip')
        entry = package_mutation(sample['package'], mutated_path, flip_idat_byte)
        mutated = package_reader.Package(mutated_path)
        found, _ = packed_image_findings(mutated, xdump, rows)
        mutated.close()
        control['detected'] = bool(found)
        control['detail'] = 'first IDAT byte of %s flipped: %s' % (entry, found[0] if found else 'NOT detected')
        control['firstMismatch'] = {'where': entry, 'kind': 'pixels', 'detail': found[0]} if found else None
    return control


def packed_bytes_control(sample, xdump, pristine_findings, compared, work_dir):
    """Hop E's XnGine control: one byte of the first packed PNG changed in a copy of the package; the writer-versus-writer
    image check must report it where it passed on the pristine package."""
    import package_reader
    control = {'name': CONTROL_PACKED_BYTES, 'detected': None, 'detail': None, 'firstMismatch': None}
    if compared == 0:
        control['detail'] = 'not applicable: no GLB-bound image'
    elif pristine_findings:
        control['detected'] = False
        control['detail'] = 'the pristine image check already fails, so the change cannot be judged'
    else:
        os.makedirs(work_dir, exist_ok=True)
        mutated_path = os.path.join(work_dir, 'control-packed-byte.zip')
        entry = package_mutation(sample['package'], mutated_path, flip_idat_byte)
        mutated = package_reader.Package(mutated_path)
        found, _ = writer_image_findings(sample['glb'], mutated, xdump)
        mutated.close()
        control['detected'] = bool(found)
        control['detail'] = 'one byte of %s changed: %s' % (entry, found[0] if found else 'NOT detected')
        control['firstMismatch'] = {'where': entry, 'kind': 'bytes', 'detail': found[0]} if found else None
    return control


def run_c(sample, oracle, work_dir):
    import hop_c
    import package_records
    import package_reader
    import package_versions
    import package_clearcoat
    from dump_reader import Dump
    result = HopResult('C', sample['id'])
    try:
        if not sample.get('package') or not sample.get('dump'):
            result.check('package versus dump').skip('package or dump not supplied')
            return result.to_dict()
        package = package_reader.Package(sample['package'])
        dump = Dump(sample['dump'])
        xdump = common.XDump(sample['dump'])
        package_records.check_package_version(result, package)
        hop_c.compare_declarations(result, package, dump)
        hop_c.compare_streams(result, package, dump)
        rows = oracle.texture_rows()
        check = result.check(CHECK_C_IMAGES)
        findings, compared = packed_image_findings(package, xdump, rows)
        check.data['compared'] = compared
        if findings:
            check.fail(Mismatch('images', 'value', findings[0]))
        elif compared == 0:
            check.skip('no packed image')
        else:
            check.ok('%d packed PNGs decode to the oracle indices and palettes' % compared)
        records = package.construction_version >= package_versions.FIRST_RECORD_VERSION
        if records:
            package_records.check_static_records(result, package, dump)
        clearcoat = package_clearcoat.applicable(package, dump)
        if clearcoat:
            package_clearcoat.check(result, package, dump)
        package.close()
        os.makedirs(work_dir, exist_ok=True)
        control = {'name': 'one face index flipped in a copy of the package', 'detected': None, 'detail': None, 'firstMismatch': None}
        mutated_path = os.path.join(work_dir, 'control-face-flipped.zip')
        path = hop_c.flip_first_face(sample['package'], mutated_path)
        if path is None:
            control['detail'] = 'not applicable: no primitive in the package carries a triangle'
        else:
            probe = HopResult('C-control', sample['id'])
            mutated = package_reader.Package(mutated_path)
            hop_c.compare_streams(probe, mutated, dump)
            mutated.close()
            failed = probe.checks[-1].passed is False
            control['detected'] = failed
            control['detail'] = 'corners 2 and 3 of triangle 0 exchanged in %s: %s' % (path, 'mismatch reported' if failed else 'NOT detected')
            control['firstMismatch'] = probe.checks[-1].mismatches[0].to_dict() if probe.checks[-1].mismatches else None
        result.controls.append(control)
        if records:
            for name in package_records.STATIC_CONTROL_ORDER:
                result.controls.append(package_records.run_static_control(name, sample['id'], sample['package'], dump, result, work_dir))
        if clearcoat:
            for name in package_clearcoat.CONTROL_ORDER:
                result.controls.append(package_clearcoat.run_control(name, sample['id'], sample['package'], dump, result, work_dir))
        result.controls.append(packed_idat_control(sample, xdump, rows, findings, compared, work_dir))
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result.to_dict()


# --------------------------------------------------------------------------- hop E

def writer_image_findings(glb_path, package, xdump):
    findings = []
    glb_pngs = hop_a4x.glb_images(glb_path, xdump)
    rows = package.manifest.get('images') or []
    compared = 0
    for image_index, png in sorted(glb_pngs.items()):
        if image_index >= len(rows):
            findings.append('GLB binds dump image %d, the package has %d image rows' % (image_index, len(rows)))
            continue
        packed = package.image_payload(rows[image_index])
        compared += 1
        if packed != png:
            findings.append('image %d: GLB PNG %s (%d B), package %s (%d B)' % (
                image_index, sha256_bytes(png)[:16], len(png), sha256_bytes(packed or b'')[:16], len(packed or b'')))
    return findings, compared


def run_e(sample, oracle, work_dir):
    import hop_e
    import package_reader
    from glb_reader import Glb
    result = HopResult('E', sample['id'])
    try:
        if not sample.get('package') or not sample.get('glb') or not sample.get('dump'):
            result.check('GLB versus package').skip('GLB, package or dump not supplied')
            return result.to_dict()
        glb = Glb.from_path(sample['glb'])
        package = package_reader.Package(sample['package'])
        xdump = common.XDump(sample['dump'])
        pairing = hop_e.GlbPackagePairing(glb, package)
        hop_e.compare_geometry(result, glb, package, pairing)
        check = result.check(CHECK_E_IMAGES)
        findings, compared = writer_image_findings(sample['glb'], package, xdump)
        package.close()
        check.data['compared'] = compared
        if findings:
            check.fail(Mismatch('images', 'bytes', findings[0]))
        elif compared == 0:
            check.skip('no GLB-bound image')
        else:
            check.ok('%d GLB PNGs byte-identical to the packed images' % compared)
        os.makedirs(work_dir, exist_ok=True)
        mutated_path = os.path.join(work_dir, 'control-uv-swapped.zip')
        swapped = hop_e.swap_one_uv(sample['package'], mutated_path)
        control = {'name': 'one UV swapped in a copy of the package only', 'detected': None, 'detail': None, 'firstMismatch': None}
        if swapped is None:
            control['detail'] = 'not applicable: every vertex of every UV stream has u == v, so an exchange changes nothing'
        else:
            path, vertex = swapped
            mutated = package_reader.Package(mutated_path)
            probe = HopResult('E-control', sample['id'])
            hop_e.compare_geometry(probe, glb, mutated, hop_e.GlbPackagePairing(glb, mutated))
            mutated.close()
            failed = probe.checks[-1].passed is False
            control['detected'] = failed
            control['detail'] = 'u and v exchanged on vertex %d of %s: %s' % (vertex, path, 'mismatch reported' if failed else 'NOT detected')
            control['firstMismatch'] = probe.checks[-1].mismatches[0].to_dict() if probe.checks[-1].mismatches else None
        result.controls.append(control)
        result.controls.append(packed_bytes_control(sample, xdump, findings, compared, work_dir))
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result.to_dict()

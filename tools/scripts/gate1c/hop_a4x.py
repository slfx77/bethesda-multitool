# SPDX-License-Identifier: 0BSD
"""Hop A4x: the reader's images, palettes and materials against the independent texture oracle ``texture_probe``, and
the PNG payloads both writers embed against a decode of the source record.

The oracle resolves every primitive key on its own (``texture_probe.a4x_rows`` for a static ``.3D``; for a ``.3DC`` the
plan-D3 rule: sets 000 and 001 solid through the Redguard palette rule, every other key untextured): the companion and
the record or BSI image, the exact Original byte range and its SHA-256, the frame-0 indices decoded from the record, the
palette rule and the expansion of the palette's ORIGINAL bytes (a 776-byte .COL copied as 8-bit RGB, a Battlespire HICL
entry t = word t >> 1 shifted right one bit, read x555 and bit-replicated, a CMAP without an HICL widened by bit
replication), the solid colors. Compared, as ``Cut1cXnGineTextureOracleTests.Compare`` compares the in-process
document, against the exact dump (an inspection read: plan decision D9 keeps every Original and descriptor and builds
no payload, so the dump carries no PNG):

1. images: name, container, Original digest and range, size, palette binding, frame-0 derivation form, no payload;
2. palettes: original digest, encoding, the expanded entries against the oracle's expansion, the tables, no transparent
   index;
3. materials: name, image binding or base color (a solid color through the sRGB transfer function), the
   ``bmt.xngine.material`` row's resolution; the oracle must resolve every key (none missing on the cover);
4. payloads: every PNG the GLB binds and every image the Blender package packs is an 8-bit colour-type-3 PNG whose
   indices, decoded with zlib alone (``texture_probe.png_indexed_decode``, never Pillow or BMT's encoder), are the
   record's frame-0 indices and whose PLTE is the palette's expansion, with no tRNS and the descriptor's size.

Control: one palette index changed in a copy of the package's first PNG (re-encoded here) must fail check 4.
"""

import json
import struct
import traceback
import zlib

import gate1c_common as common
import texture_probe
from gate1a_common import HopResult, Mismatch, OracleError, f32

CONTROL_INDEX = "one palette index changed in a copy of the package's first PNG"
CONTROL_ORDER = (CONTROL_INDEX,)
CHECK_IMAGES = 'images: Original, range, size, palette binding and form against the oracle'
CHECK_PALETTES = 'palettes: original digest, encoding, expanded entries and tables against the oracle'
CHECK_MATERIALS = 'materials: names, bindings, base colors and resolution rows against the oracle'
CHECK_PAYLOADS = 'PNG payloads in the GLB and the package decode to the record indices and the palette expansion'


def palette_rgb(palette):
    """The dump palette's expanded RGB bytes (entries as {r, g, b, a} objects or [r, g, b, a] lists)."""
    out = bytearray()
    for entry in palette.get('entries') or []:
        if isinstance(entry, dict):
            out += bytes((int(entry.get('r', entry.get('R'))), int(entry.get('g', entry.get('G'))), int(entry.get('b', entry.get('B')))))
        else:
            out += bytes(int(v) for v in entry[:3])
    return bytes(out)


def compare_palettes(xdump, rows):
    diffs = []
    expected = rows['palettes']
    if len(xdump.palettes) != len(expected):
        diffs.append('palettes: dump %d, oracle %d' % (len(xdump.palettes), len(expected)))
    for i, (palette, theirs) in enumerate(zip(xdump.palettes, expected)):
        if palette.get('originalSha256') != theirs['sha256']:
            diffs.append('palette %d original digest: dump %r, oracle %r' % (i, palette.get('originalSha256'), theirs['sha256']))
        encoding = {'rgb8': 'Rgb8', 'x555': 'X555', 'vga6': 'Vga6'}[theirs['encoding']]
        if palette.get('encoding') != encoding:
            diffs.append('palette %d encoding: dump %r, oracle %r' % (i, palette.get('encoding'), encoding))
        if common.sha256_hex(palette_rgb(palette)) != theirs['plte_sha256']:
            diffs.append("palette %d: the expanded entries differ from the oracle's expansion of the original bytes" % i)
        if palette.get('transparentIndices'):
            diffs.append('palette %d declares transparent indices %r' % (i, palette.get('transparentIndices')[:4]))
        tables = palette.get('auxiliaryTables') or []
        expected_tables = [(t['name'], t['sha256']) for t in theirs['tables']]
        if [(t.get('name'), t.get('sha256')) for t in tables] != expected_tables:
            diffs.append('palette %d tables: dump %r, oracle %r' % (i, [(t.get('name'), t.get('sha256')) for t in tables], expected_tables))
    return diffs


def compare_images(xdump, rows):
    diffs = []
    images = xdump.document.get('images') or []
    expected = rows['images']
    if len(images) != len(expected):
        diffs.append('images: dump %d, oracle %d' % (len(images), len(expected)))
    samplers = xdump.document.get('samplers') or []
    if (len(samplers) != 0) if not images else (len(samplers) != 1):
        diffs.append('samplers: %d for %d image(s)' % (len(samplers), len(images)))
    for i, (image, theirs) in enumerate(zip(images, expected)):
        source = image.get('source')
        if source is None:
            diffs.append('image %d has no source form' % i)
            continue
        original = source.get('original') or {}
        location = source.get('location') or {}
        descriptor = source.get('descriptor') or {}
        pairs = (('name', image.get('name'), theirs['material']), ('container', source.get('container'), theirs['container']),
                 ('Original digest', original.get('sha256'), theirs['original']['sha256']),
                 ('Original range', (location.get('byteOffset'), location.get('byteLength')),
                  (theirs['original']['offset'], theirs['original']['length'])),
                 ('size', (descriptor.get('width'), descriptor.get('height')), (theirs['width'], theirs['height'])),
                 ('palette', source.get('paletteIndex'), theirs['palette']),
                 ('frame-0 derivation', source.get('derivation') is not None, theirs['frame0_derivation']),
                 ('inspection payload (D9: none)', source.get('standardPayload') is not None or
                  ((source.get('derivation') or {}).get('payload') is not None), False))
        for label, mine, oracle in pairs:
            if mine != oracle:
                diffs.append('image %d %s: dump %r, oracle %r' % (i, label, mine, oracle))
    return diffs


def compare_materials(xdump, rows):
    diffs = []
    materials = xdump.document.get('materials') or []
    resolutions = rows['resolutions']
    if len(materials) != len(resolutions):
        diffs.append('materials: dump %d, oracle %d' % (len(materials), len(resolutions)))
    missing = [r for r in resolutions if r['kind'] == 'missing']
    if missing:
        diffs.append('the oracle resolved %d key(s) to nothing (%s): the comparison would be vacuous there' % (
            len(missing), '; '.join('%s: %s' % (r['material'], r.get('reason')) for r in missing[:3])))
    for i, (material, theirs) in enumerate(zip(materials, resolutions)):
        kind = theirs['kind']
        texture = material.get('texture')
        base = [f32(v) for v in material.get('baseColor') or []]
        if material.get('name') != theirs['material']:
            diffs.append('material %d name: dump %r, oracle %r' % (i, material.get('name'), theirs['material']))
        if kind == 'image':
            if (texture or {}).get('imageIndex') != theirs['image'] or base != [1.0, 1.0, 1.0, 1.0]:
                diffs.append('material %d image binding: dump %r / %r, oracle image %r' % (i, texture, base, theirs['image']))
        elif kind == 'solid':
            expected = [common.srgb_to_linear(v) for v in theirs['rgb8']] + [1.0]
            if texture is not None or len(base) != 4 or not all(within_one_ulp(a, b) for a, b in zip(base, expected)):
                diffs.append('material %d solid: dump %r, oracle %r from %r' % (i, base, expected, theirs['rgb8']))
        elif texture is not None or base != [1.0, 1.0, 1.0, 1.0]:
            diffs.append('material %d: a placeholder was expected (%s), the dump binds %r / %r' % (i, theirs.get('reason'), texture, base))
        row = xdump.rows(common.MATERIAL_KIND, 'Material', i)
        resolution = json.loads(row[0]['payloadJson']).get('resolution') if len(row) == 1 else None
        expected_resolution = {'image': 'Image', 'solid': 'Solid', 'untextured': 'Untextured'}.get(kind, 'Missing')
        if resolution != expected_resolution:
            diffs.append('material %d row resolution: dump %r, oracle %r' % (i, resolution, expected_resolution))
    return diffs


def within_one_ulp(a, b):
    """Equal float32 values, or one unit apart: the solid base color goes through pow, which no library rounds
    identically (Math.Pow and the C runtime's pow may differ in the last double bit before the float32 rounding)."""
    import numpy as np
    x, y = np.float32(a), np.float32(b)
    if x == y:
        return True
    return abs(int(np.array(x).view(np.int32)) - int(np.array(y).view(np.int32))) <= 1


def png_findings(png, image, palette):
    """Every way one PNG payload differs from the oracle's image and palette rows (empty when it agrees)."""
    try:
        decoded = texture_probe.png_indexed_decode(png)
    except Exception as failure:  # noqa: BLE001 - a PNG the zlib decoder refuses is a finding, not a crash
        return ['not an 8-bit indexed PNG the zlib decoder reads: %s' % failure]
    out = []
    if decoded['indices_sha256'] != image['frame0_sha256']:
        out.append('indices differ from the record frame 0')
    if decoded['plte_sha256'] != palette['plte_sha256']:
        out.append('PLTE differs from the palette expansion')
    if decoded['trns']:
        out.append('a tRNS chunk is written though no transparent index is declared')
    if (decoded['width'], decoded['height']) != (image['width'], image['height']):
        out.append('size %dx%d, the record is %dx%d' % (decoded['width'], decoded['height'], image['width'], image['height']))
    return out


def glb_images(glb_path, xdump):
    """{dump image index: GLB PNG bytes} through the material bindings (GLB material i is dump material i by name)."""
    import glb_reader
    glb = glb_reader.Glb.from_path(glb_path)
    out = {}
    materials = xdump.document.get('materials') or []
    for gi, gmat in enumerate(glb.json.get('materials', [])):
        binding = (gmat.get('pbrMetallicRoughness') or {}).get('baseColorTexture')
        dmat = next((m for m in materials if m.get('name') == gmat.get('name')), None)
        if binding is None or dmat is None or dmat.get('texture') is None:
            continue
        source_index, _ = glb.texture_image(binding['index'])
        png, _ = glb.image_bytes(source_index)
        out[dmat['texture']['imageIndex']] = png
    return out


def package_images(package_path):
    """{package image row index: packed bytes}, each row's stated SHA-256 checked by gate 1a's package reader."""
    import package_reader
    package = package_reader.Package(package_path)
    try:
        return {i: package.image_payload(row) for i, row in enumerate(package.manifest.get('images') or [])
                if row.get('path') is not None}
    finally:
        package.close()


def compare_payloads(sample, xdump, rows, package_override=None):
    diffs = []
    images = rows['images']
    palettes = rows['palettes']
    compared = 0
    sources = []
    if sample.get('glb'):
        sources.append(('GLB', glb_images(sample['glb'], xdump)))
    if package_override is not None:
        sources.append(('package', package_override))
    elif sample.get('package'):
        sources.append(('package', package_images(sample['package'])))
    for label, found in sources:
        for i, image in enumerate(images):
            png = found.get(i)
            if png is None:
                diffs.append('%s carries no PNG for image %d (%s)' % (label, i, image['material']))
                continue
            compared += 1
            for finding in png_findings(png, image, palettes[image['palette']]):
                diffs.append('%s image %d (%s): %s' % (label, i, image['material'], finding))
    return diffs, compared


def encode_indexed_png(width, height, indices, plte):
    """A minimal 8-bit colour-type-3 PNG (filter 0 rows, zlib), written here for the control only."""
    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xFFFFFFFF)
    rows = b''.join(b'\x00' + indices[y * width:(y + 1) * width] for y in range(height))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 3, 0, 0, 0)) +
            chunk(b'PLTE', plte) + chunk(b'IDAT', zlib.compress(rows)) + chunk(b'IEND', b''))


def index_control(sample, xdump, rows, pristine_payload_diffs):
    control = {'name': CONTROL_INDEX, 'detected': None, 'detail': None, 'firstMismatch': None}
    if not rows['images'] or not sample.get('package'):
        control['detail'] = 'not applicable: no image, or no package'
        return control
    if pristine_payload_diffs:
        control['detected'] = False
        control['detail'] = 'the pristine payload check already fails, so the change cannot be judged'
        return control
    packed = package_images(sample['package'])
    if 0 not in packed:
        control['detail'] = 'not applicable: the package packs no first image'
        return control
    decoded = texture_probe.png_indexed_decode(packed[0])
    indices = bytearray(decoded['indices'])
    entries = len(decoded['plte']) // 3
    indices[0] = (indices[0] + 1) % entries
    doctored = dict(packed)
    doctored[0] = encode_indexed_png(decoded['width'], decoded['height'], bytes(indices), decoded['plte'])
    found, _ = compare_payloads(dict(sample, glb=None), xdump, rows, package_override=doctored)
    hits = [d for d in found if 'image 0' in d and 'indices' in d]
    control['detected'] = bool(hits)
    control['detail'] = 'index 0 of image 0 changed %d -> %d: %s' % (decoded['indices'][0], indices[0], hits[0] if hits else 'NOT detected')
    control['firstMismatch'] = {'where': 'package image 0', 'kind': 'pixels', 'detail': hits[0]} if hits else None
    return control


def run(sample, oracle, work_dir=None):
    result = HopResult('A4x', sample['id'])
    try:
        if not sample.get('dump'):
            result.check(CHECK_IMAGES).skip('no dump artifact')
            return result
        xdump = common.XDump(sample['dump'])
        rows = oracle.texture_rows()
        payload_diffs, compared = compare_payloads(sample, xdump, rows)
        for name, diffs in ((CHECK_IMAGES, compare_images(xdump, rows)), (CHECK_PALETTES, compare_palettes(xdump, rows)),
                            (CHECK_MATERIALS, compare_materials(xdump, rows)), (CHECK_PAYLOADS, payload_diffs)):
            check = result.check(name)
            check.data['differences'] = diffs[:40]
            if diffs:
                check.fail(Mismatch(name.split(':')[0], 'value', diffs[0]))
            elif name == CHECK_PAYLOADS and not rows['images']:
                check.skip('no image: the keys resolve to solid colors or stay untextured')
            elif name == CHECK_PAYLOADS and compared == 0:
                check.skip('no GLB and no package to decode (a partial sample)')
            else:
                check.ok('%d images, %d palettes, %d materials%s' % (len(rows['images']), len(rows['palettes']), len(rows['resolutions']),
                                                                   ', %d payloads decoded' % compared if name == CHECK_PAYLOADS else ''))
        result.controls.append(index_control(sample, xdump, rows, payload_diffs))
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result

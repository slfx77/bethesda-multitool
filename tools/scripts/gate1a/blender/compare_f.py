# SPDX-License-Identifier: 0BSD
"""Hop F: render probes on Blender 5.1 and the transmission route in Blender's glTF importer.

Probes (inputs from ``probe_builders``, samples from ``inside_blender/probe_render.py``, both run by the driver):

* Blend pairs. The 11 FNV pairs over five known background colors, six source colors and alphas per pair, each through
  three copies of the source texture (a PNG, an uncompressed BGRA8 DDS and a solid-block BC3 DDS; the corpus ships DDS).
  The measured value of a cell is its rendered scene-linear color encoded with the sRGB curve (the Standard view
  transform), compared per channel with an analytic result within 1/255, the texel being the cell's own ``sourceBytes``.
  Two analytic models are computed for every cell and both are reported (per pair, and per container in the table):
    ``display``: Gamebryo's framebuffer blend, out = sf * Cs + df * Cd on display-encoded values, clamped (the source
                 renderer's result, which design section 6.1 bounds at 1/255);
    ``linear``:  the importer's drawn graph, E + clamp(T) * Cd with E and T from ``import_rules`` over linear values
                 (a Transparent BSDF plus an Emission, which Blender composites in scene-linear space), then encoded.
  The gate holds the ``--blend-model`` reference (default ``display``); the other is a diagnostic that names which
  space Blender actually blended in. The sample colors are chosen so the two models differ by more than 1/255 on most
  pairs, so the probe can tell them apart. Control: every pair's source and destination factors exchanged in a package
  copy (E and T swapped), judged against the unswapped expectation.
* Texel rule (``check_texels``, on the blend-pair probe's OPAQUE cells). Unlit opaque cells (no blend, no alpha test, so
  the importer never links the texture's Alpha output) sample every source texel, alpha below 255 included, through each
  container. Every cell must show its STRAIGHT texel within 1/255: the importer loads every image not declared
  premultiplied as CHANNEL_PACKED (display-blend design 4.1). Two premultiplied hypotheses are reported beside it, so the
  receipt names the rule Blender applied: ``cycles-premultiplied`` (STRAIGHT in Cycles, floor(c * a / 255), measured on
  the 2026-09-25 render) and ``eevee-premultiplied`` (STRAIGHT in EEVEE, the decoded color times alpha, recalled). The
  check also fails when a partial-alpha cell cannot tell the hypotheses apart (a probe-design guard), so a passing
  render has excluded premultiplication on every container. The alpha-255 cells agree under every hypothesis.
* Asymmetric color ramp. Sixteen asymmetric texels times eight vertex colors, eight-bit and float storage, unlit: the
  expectation is the gamma-space product tex * vc (RE-11, design section 6.3). Control: the vertex colors declared Linear
  in a package copy (the gamma-space step omitted), which must miss the expectation by more than 1/255 somewhere.
* DDS orientation. One asymmetric 16 x 16 pattern as a PNG, an uncompressed DDS and a BC1 DDS, each on its own quad. The
  gate is the render: every 4 x 4 block must show the authored color at its authored place. The image buffers Blender
  loaded are also read back and each is classified ``same`` / ``flipped`` relative to the authored rows (a diagnostic:
  design section 6.4 decides from it whether ``V_FLIP_CONTAINERS`` needs ``dds``). Control: both DDS images stored
  upside down in a package copy.
* Transmission route (R22). ``readback.py --import-glb`` on the synthetic transmission GLB must pass its
  ``--expect-*`` assertions (Transmission Weight 1, IOR 1.0, roughness 0, metallic 0, base-color and emission images).
  readback.py only asks that SOME image feeds each socket, so the bindings are also judged here by identity
  (``check_bindings``): the one image upstream of Base Color must hold the bytes of the GLB's baseColorTexture (T), the
  one upstream of Emission Color the bytes of its emissiveTexture (E), compared by packed SHA-256; a vertex-color node
  must feed Base Color (T = baseColor x COLOR_0) and must NOT feed Emission Color (glTF's COLOR_0 never multiplies
  emission); and the mesh must carry the color attribute. Controls: the same GLB with KHR_materials_transmission
  stripped must FAIL the assertions and read back opaque (``--expect-opaque``, re-evaluated here with readback.py's own
  ``check_expectations``); and the same GLB with E and T exchanged (``controls.swap_transmission_terms``) must fail the
  identity check at BOTH sockets (design row F: "E and T swapped (both blend checks)").

A control is detected only where the pristine probe passed (a pristine failure at the same element masks it; masking is
reported, never counted as a detection).
"""

import io
import json
import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

from gate1a_common import HopResult, Mismatch  # noqa: E402
import import_rules as rules  # noqa: E402
import probe_builders as builders  # noqa: E402

TOLERANCE = 1.0 / 255.0
EPSILON = 1e-6
PROBE_SCHEMA = 'gate1a-blender-probe/1'


def encode(x):
    return rules.srgb_encode(min(1.0, max(0.0, float(x))))


def decode(x):
    return rules.srgb_decode(x)


FACTOR_VALUE = {  # the NIF AlphaFunction on display-encoded values (design section 6.2)
    'ONE': lambda cs, a: [1.0, 1.0, 1.0],
    'ZERO': lambda cs, a: [0.0, 0.0, 0.0],
    'SRC_COLOR': lambda cs, a: list(cs),
    'INV_SRC_COLOR': lambda cs, a: [1.0 - c for c in cs],
    'SRC_ALPHA': lambda cs, a: [a, a, a],
    'INV_SRC_ALPHA': lambda cs, a: [1.0 - a] * 3,
}


def display_model(sf, df, cs_display, a, cd_display):
    """Gamebryo's framebuffer blend on display-encoded values, clamped to [0, 1]."""
    s, d = FACTOR_VALUE[sf](cs_display, a), FACTOR_VALUE[df](cs_display, a)
    return [min(1.0, max(0.0, cs_display[c] * s[c] + cd_display[c] * d[c])) for c in range(3)]


def linear_model(sf, df, cs_display, a, cd_display):
    """The importer's drawn graph E + clamp(T) * Cd in scene-linear space, displayed through the sRGB curve."""
    emission, transmission = rules.material_blend({'renderState': {'blend': builders.blend_state(sf, df)}})
    out = rules.unlit_blend_linear(emission, transmission, [decode(c) for c in cs_display], a, [decode(c) for c in cd_display])
    return [encode(v) for v in out]


MODELS = {'display': display_model, 'linear': linear_model}


def load_probe(path):
    with open(path, 'r', encoding='utf-8') as f:
        result = json.load(f)
    if result.get('schema') != PROBE_SCHEMA:
        raise ValueError('probe result schema %r' % result.get('schema'))
    return result


def measured_display(sample):
    return [encode(v) for v in sample['linear'][:3]]


def png_cross_check(result, spec):
    """Largest difference between Blender's own 8-bit display PNG and the encoded EXR samples (a diagnostic)."""
    path = result.get('png')
    if not path or not os.path.isfile(path):
        return None
    from PIL import Image
    image = np.asarray(Image.open(path).convert('RGB'), dtype=np.float64) / 255.0
    worst = 0.0
    for sample in result.get('samples') or []:
        x, y = sample['pixel']
        if 0 <= y < image.shape[0] and 0 <= x < image.shape[1]:
            worst = max(worst, max(abs(image[y, x, c] - measured_display(sample)[c]) for c in range(3)))
    return worst


def _samples(result):
    return {sample['id']: sample for sample in result.get('samples') or []}


# --------------------------------------------------------------------------------------------------------------------
# Blend pairs
# --------------------------------------------------------------------------------------------------------------------


def blend_cells(spec):
    """(id, cell) of the blend-pair cells; the probe's opaque texel-rule cells (``kind`` 'opaque') are not blend cells.
    A spec written before the texel cells existed has no ``kind``: every cell is then a blend cell."""
    return [(cell_id, cell) for cell_id, cell in spec['cells'].items() if cell.get('kind', 'blend') == 'blend']


def blend_errors(spec, result, swap_expectation=False):
    """Per pair: per model, the worst per-channel error over its cells (and per texture container), plus per-cell
    details."""
    samples = _samples(result)
    pairs = {}
    for cell_id, cell in blend_cells(spec):
        sample = samples.get(cell_id)
        pair = pairs.setdefault(cell['pairIndex'], {'pair': cell['pair'], 'fnvFiles': cell['fnvFiles'], 'cells': [],
                                                    'missing': 0, 'worst': {m: 0.0 for m in MODELS},
                                                    'worstByContainer': {}})
        if sample is None:
            pair['missing'] += 1
            continue
        sf, df = cell['sourceFactor'], cell['destinationFactor']
        if swap_expectation:
            sf, df = df, sf
        cs = [b / 255.0 for b in cell['sourceBytes'][:3]]
        a = cell['sourceBytes'][3] / 255.0
        cd = [b / 255.0 for b in cell['backgroundBytes']]
        measured = measured_display(sample)
        container = cell.get('container', 'png')
        entry = {'id': cell_id, 'container': container, 'measured': measured, 'spread': sample.get('spread')}
        by_container = pair['worstByContainer'].setdefault(container, {m: 0.0 for m in MODELS})
        for name, model in MODELS.items():
            expected = model(sf, df, cs, a, cd)
            error = max(abs(measured[c] - expected[c]) for c in range(3))
            entry[name] = {'expected': expected, 'error': error}
            pair['worst'][name] = max(pair['worst'][name], error)
            by_container[name] = max(by_container[name], error)
        pair['cells'].append(entry)
    return pairs


def classify(worst):
    fits = [name for name, error in worst.items() if error <= TOLERANCE + EPSILON]
    return 'both' if len(fits) == 2 else (fits[0] if fits else 'neither')


def check_blend(result_obj, spec, probe, reference):
    check = result_obj.check('blend pairs: rendered cells within 1/255 of the %s model (11 FNV pairs)' % reference)
    pairs = blend_errors(spec, probe)
    table = []
    for index in sorted(pairs):
        pair = pairs[index]
        verdict = pair['worst'][reference] <= TOLERANCE + EPSILON and not pair['missing']
        worst_cell = max(pair['cells'], key=lambda c: c[reference]['error']) if pair['cells'] else None
        row = {'pair': pair['pair'], 'fnvFiles': pair['fnvFiles'], 'passed': verdict,
               'worstDisplay255': round(pair['worst']['display'] * 255.0, 3), 'worstLinear255': round(pair['worst']['linear'] * 255.0, 3),
               'fitsModel': classify(pair['worst']), 'missingSamples': pair['missing'],
               'worstByContainer255': {container: {name: round(error * 255.0, 3) for name, error in worst.items()}
                                       for container, worst in sorted(pair['worstByContainer'].items())}}
        if worst_cell is not None:
            row['worstCell'] = {'id': worst_cell['id'], 'measured255': [round(v * 255.0, 2) for v in worst_cell['measured']],
                                'expected255': [round(v * 255.0, 2) for v in worst_cell[reference]['expected']]}
        table.append(row)
        if not verdict:
            check.fail(Mismatch('pair %s' % pair['pair'], 'tolerance' if not pair['missing'] else 'presence',
                                '%s model: worst %.2f/255 at %s (measured %s, expected %s); display model %.2f/255, linear model '
                                '%.2f/255; %d sample(s) missing' % (reference, pair['worst'][reference] * 255.0,
                                                                   (worst_cell or {}).get('id'), row.get('worstCell', {}).get('measured255'),
                                                                   row.get('worstCell', {}).get('expected255'),
                                                                   pair['worst']['display'] * 255.0, pair['worst']['linear'] * 255.0,
                                                                   pair['missing'])))
    check.data['pairs'] = table
    check.data['reference'] = reference
    fits = {row['pair']: row['fitsModel'] for row in table}
    check.data['blenderBlendedIn'] = ('display space' if all(v in ('display', 'both') for v in fits.values()) else
                                      'linear space' if all(v in ('linear', 'both') for v in fits.values()) else 'mixed or neither')
    check.ok('%d pairs within 1/255 of the %s model' % (len(table), reference))
    return pairs


def blend_control(spec, pristine_pairs, control_probe, reference):
    """(detected, detail, per-model verdicts). Under each model a pair is applicable when its pristine cells passed that
    model and the swap changes that model's expectation by more than 1/255; it is detected when the control cells miss
    the UNSWAPPED expectation by more than 1/255. The reference model decides; when every pair the swap changes is
    masked under the reference (the pristine render misses it), the other model decides and the detail says so."""
    control_pairs = blend_errors(spec, control_probe)
    swap_change = {}
    for _cell_id, cell in blend_cells(spec):
        cs = [b / 255.0 for b in cell['sourceBytes'][:3]]
        a = cell['sourceBytes'][3] / 255.0
        cd = [b / 255.0 for b in cell['backgroundBytes']]
        for name, model in MODELS.items():
            straight = model(cell['sourceFactor'], cell['destinationFactor'], cs, a, cd)
            swapped = model(cell['destinationFactor'], cell['sourceFactor'], cs, a, cd)
            key = (cell['pairIndex'], name)
            swap_change[key] = max(swap_change.get(key, 0.0), max(abs(straight[c] - swapped[c]) for c in range(3)))
    per_model = {}
    for model in MODELS:
        verdicts = []
        for index in sorted(pristine_pairs):
            pair = pristine_pairs[index]
            if swap_change[(index, model)] <= TOLERANCE + EPSILON:
                verdicts.append({'pair': pair['pair'], 'verdict': 'not applicable (the swap leaves the expectation unchanged)'})
            elif pair['worst'][model] > TOLERANCE + EPSILON or pair['missing']:
                verdicts.append({'pair': pair['pair'], 'verdict': 'masked (the pristine pair misses this model)'})
            else:
                detected = control_pairs[index]['worst'][model] > TOLERANCE + EPSILON
                verdicts.append({'pair': pair['pair'], 'verdict': 'detected' if detected else 'NOT DETECTED',
                                 'controlWorst255': round(control_pairs[index]['worst'][model] * 255.0, 3)})
        applicable = [v for v in verdicts if v['verdict'] in ('detected', 'NOT DETECTED')]
        per_model[model] = {'verdicts': verdicts, 'applicable': len(applicable),
                            'masked': sum(1 for v in verdicts if v['verdict'].startswith('masked')),
                            'missed': [v['pair'] for v in applicable if v['verdict'] == 'NOT DETECTED']}

    def describe(model):
        entry = per_model[model]
        return '%s model: %d of %d applicable pair(s) detected, %d masked' % (
            model, entry['applicable'] - len(entry['missed']), entry['applicable'], entry['masked'])

    other = next(m for m in MODELS if m != reference)
    for model in (reference, other):
        entry = per_model[model]
        if not entry['applicable']:
            continue
        note = '' if model == reference else ' (decided by the %s model: the %s reference is masked on every pair the swap changes)' % (model, reference)
        if entry['missed']:
            return False, 'E/T swap NOT detected on %s%s; %s; %s' % (', '.join(entry['missed']), note, describe(reference), describe(other)), per_model
        return True, 'E/T swap detected%s; %s; %s' % (note, describe(reference), describe(other)), per_model
    return None, 'masked under both models: no pair both passed pristine and changes under the swap; %s; %s' % (describe(reference), describe(other)), per_model


# --------------------------------------------------------------------------------------------------------------------
# Texel rule (the blend-pair probe's opaque cells)
# --------------------------------------------------------------------------------------------------------------------

TEXEL_MODELS = ('straight', 'cycles-premultiplied', 'eevee-premultiplied')
# A partial-alpha cell discriminates only when every wrong hypothesis sits this far from the straight texel.
TEXEL_SEPARATION = 2.0 / 255.0


def texel_model(name, source_bytes):
    """The display-referred RGB an unlit opaque cell shows for its 8-bit texel under one hypothesis:
    ``straight``: the authored byte (CHANNEL_PACKED in either engine; also what the source renderer samples);
    ``cycles-premultiplied``: Blender's default STRAIGHT in Cycles with the Alpha output unlinked, floor(c * a / 255) in
    byte space (measured on the 2026-09-25 render, display-blend design section 1);
    ``eevee-premultiplied``: STRAIGHT in EEVEE with the Alpha output unlinked, the decoded linear color times alpha
    (``color_alpha_premultiply``; recalled, not yet rendered)."""
    color, alpha = [int(v) for v in source_bytes[:3]], int(source_bytes[3])
    if name == 'straight':
        return [v / 255.0 for v in color]
    if name == 'cycles-premultiplied':
        return [((v * alpha) // 255) / 255.0 for v in color]
    if name == 'eevee-premultiplied':
        return [encode(decode(v / 255.0) * (alpha / 255.0)) for v in color]
    raise ValueError('unknown texel model %r' % (name,))


def texel_separation(source_bytes):
    """The smallest distance (per-channel maximum, display units) between the straight texel and each premultiplied
    hypothesis; zero for an opaque or black texel, where every hypothesis agrees."""
    straight = texel_model('straight', source_bytes)
    return min(max(abs(straight[c] - texel_model(name, source_bytes)[c]) for c in range(3)) for name in TEXEL_MODELS[1:])


def texel_errors(spec, probe):
    """Per container: per hypothesis, the worst per-channel error over the opaque cells, plus per-cell details."""
    samples = _samples(probe)
    containers = {}
    for cell_id, cell in spec['cells'].items():
        if cell.get('kind') != 'opaque':
            continue
        entry = containers.setdefault(cell['container'], {'cells': [], 'missing': 0, 'worst': {m: 0.0 for m in TEXEL_MODELS},
                                                          'discriminating': 0})
        sample = samples.get(cell_id)
        if sample is None:
            entry['missing'] += 1
            continue
        measured = measured_display(sample)
        row = {'id': cell_id, 'sourceBytes': cell['sourceBytes'], 'measured': measured,
               'separation': texel_separation(cell['sourceBytes'])}
        for name in TEXEL_MODELS:
            expected = texel_model(name, cell['sourceBytes'])
            error = max(abs(measured[c] - expected[c]) for c in range(3))
            row[name] = {'expected': expected, 'error': error}
            entry['worst'][name] = max(entry['worst'][name], error)
        if cell['sourceBytes'][3] < 255 and max(cell['sourceBytes'][:3]) > 0:
            entry['discriminating'] += 1
        entry['cells'].append(row)
    return containers


def check_texels(result_obj, spec, probe):
    """The texel rule on the blend-pair probe's opaque cells (see the module docstring). Returns the per-container
    table, or None for a spec without opaque cells (a probe built before they existed)."""
    if not any(cell.get('kind') == 'opaque' for cell in spec['cells'].values()):
        return None
    check = result_obj.check('texel rule: every opaque cell shows its straight texel within 1/255 (PNG, DDS BGRA8, DDS BC3)')
    containers = texel_errors(spec, probe)
    table = {}
    for container, entry in sorted(containers.items()):
        if entry['missing']:
            check.fail(Mismatch('texels %s' % container, 'presence', '%d opaque sample(s) missing' % entry['missing']))
        if not entry['discriminating']:
            check.fail(Mismatch('texels %s' % container, 'probe', 'no opaque cell has a partial alpha and a nonzero color, '
                                'so no premultiplication could show'))
        for row in entry['cells']:
            partial = row['sourceBytes'][3] < 255 and max(row['sourceBytes'][:3]) > 0
            if partial and row['separation'] <= TEXEL_SEPARATION:
                check.fail(Mismatch(row['id'], 'probe', 'the premultiplied hypotheses sit within %.2f/255 of the straight '
                                    'texel %s, so this cell cannot discriminate' % (row['separation'] * 255.0, row['sourceBytes'])))
            if row['straight']['error'] > TOLERANCE + EPSILON:
                check.fail(Mismatch(row['id'], 'tolerance', 'measured %s, straight texel %s (%.2f/255); cycles-premultiplied '
                                    '%.2f/255, eevee-premultiplied %.2f/255' % (
                                        [round(v * 255.0, 2) for v in row['measured']], row['sourceBytes'][:3],
                                        row['straight']['error'] * 255.0, row['cycles-premultiplied']['error'] * 255.0,
                                        row['eevee-premultiplied']['error'] * 255.0)))
        fits = [name for name in TEXEL_MODELS if entry['worst'][name] <= TOLERANCE + EPSILON]
        table[container] = {'worst255': {name: round(error * 255.0, 3) for name, error in entry['worst'].items()},
                            'texelRule': ' and '.join(fits) if fits else 'neither', 'cells': len(entry['cells']),
                            'discriminatingCells': entry['discriminating'], 'missingSamples': entry['missing']}
    check.data['containers'] = table
    check.data['engine'] = (probe.get('settings') or {}).get('engine') or probe.get('engine')
    check.ok('%d containers show straight texels on every opaque cell' % len(table))
    return table


# --------------------------------------------------------------------------------------------------------------------
# Color ramp
# --------------------------------------------------------------------------------------------------------------------


def ramp_errors(spec, probe):
    samples = _samples(probe)
    cells = {}
    for cell_id, cell in spec['cells'].items():
        sample = samples.get(cell_id)
        tex = [b / 255.0 for b in cell['texelBytes'][:3]]
        vc = [b / 255.0 for b in cell['vertexColorBytes']]
        gamma = [tex[c] * vc[c] for c in range(3)]
        linear = [encode(decode(tex[c]) * vc[c]) for c in range(3)]
        if sample is None:
            cells[cell_id] = {'missing': True}
            continue
        measured = measured_display(sample)
        cells[cell_id] = {'storage': cell['storage'], 'measured': measured, 'gamma': gamma, 'linear': linear,
                          'gammaError': max(abs(measured[c] - gamma[c]) for c in range(3)),
                          'linearError': max(abs(measured[c] - linear[c]) for c in range(3))}
    return cells


def check_ramp(result_obj, spec, probe):
    check = result_obj.check('asymmetric color ramp: tex * vc in gamma space within 1/255 (eight-bit and float storage)')
    cells = ramp_errors(spec, probe)
    worst = {}
    for cell_id, cell in cells.items():
        if cell.get('missing'):
            check.fail(Mismatch(cell_id, 'presence', 'no sample'))
            continue
        storage = cell['storage']
        if cell['gammaError'] > worst.get(storage, (-1.0, None))[0]:
            worst[storage] = (cell['gammaError'], cell_id)
        if cell['gammaError'] > TOLERANCE + EPSILON:
            check.fail(Mismatch(cell_id, 'tolerance', 'measured %s, expected %s (%.2f/255); the linear-space product is %s (%.2f/255)'
                                % ([round(v * 255, 2) for v in cell['measured']], [round(v * 255, 2) for v in cell['gamma']],
                                   cell['gammaError'] * 255, [round(v * 255, 2) for v in cell['linear']], cell['linearError'] * 255)))
    check.data['worst255'] = {storage: round(error * 255.0, 3) for storage, (error, _) in worst.items()}
    check.data['cells'] = len(cells)
    check.ok('%d cells within 1/255 of tex * vc' % len(cells))
    return cells


def ramp_control(pristine_cells, control_probe, spec):
    control = ramp_errors(spec, control_probe)
    applicable = [cid for cid, c in pristine_cells.items() if not c.get('missing') and c['gammaError'] <= TOLERANCE + EPSILON]
    if not applicable:
        return None, 'masked: no pristine ramp cell is within 1/255'
    hits = [cid for cid in applicable if not control[cid].get('missing') and control[cid]['gammaError'] > TOLERANCE + EPSILON]
    if hits:
        worst = max(hits, key=lambda cid: control[cid]['gammaError'])
        return True, 'the Linear declaration misses tex * vc on %d of %d cells (worst %.2f/255 at %s; it matches the linear-space product within %.2f/255)' % (
            len(hits), len(applicable), control[worst]['gammaError'] * 255, worst, control[worst]['linearError'] * 255)
    return False, 'NOT detected: every control cell stays within 1/255 of the gamma-space product'


# --------------------------------------------------------------------------------------------------------------------
# DDS orientation
# --------------------------------------------------------------------------------------------------------------------


def orientation_render(spec, probe):
    samples = _samples(probe)
    by_kind = {}
    for cell_id, cell in spec['cells'].items():
        entry = by_kind.setdefault(cell['kind'], {'worst': 0.0, 'failures': [], 'missing': 0})
        sample = samples.get(cell_id)
        if sample is None:
            entry['missing'] += 1
            continue
        measured = measured_display(sample)
        expected = [b / 255.0 for b in cell['expectedBytes']]
        error = max(abs(measured[c] - expected[c]) for c in range(3))
        entry['worst'] = max(entry['worst'], error)
        if error > TOLERANCE + EPSILON:
            entry['failures'].append({'id': cell_id, 'measured255': [round(v * 255, 1) for v in measured], 'expected255': cell['expectedBytes']})
    return by_kind


def orientation_pixels(spec, probe):
    """Per image kind: 'same' / 'flipped' / 'neither' relative to the authored rows, from the buffers Blender loaded."""
    pattern = np.asarray(builders.orientation_pattern(), dtype=np.int64)
    kinds = {image['index']: image['kind'] for image in spec.get('images') or []}
    out = {}
    for image in probe.get('images') or []:
        kind = kinds.get(image.get('index'))
        if kind is None:
            continue
        pixels = image.get('pixels')
        width, height = image.get('size') or [0, 0]
        if pixels is None or width * height == 0:
            out[kind] = {'orientation': 'unreadable', 'size': [width, height]}
            continue
        channels = len(pixels) // (width * height)
        buffer = np.rint(np.asarray(pixels, dtype=np.float64).reshape(height, width, channels) * 255.0).astype(np.int64)
        topdown = buffer[::-1, :, :3]  # Blender's pixel rows run bottom to top
        if topdown.shape != pattern[:, :, :3].shape:
            out[kind] = {'orientation': 'neither', 'size': [width, height], 'detail': 'size differs from the 16 x 16 pattern'}
        elif np.array_equal(topdown, pattern[:, :, :3]):
            out[kind] = {'orientation': 'same'}
        elif np.array_equal(topdown, pattern[::-1, :, :3]):
            out[kind] = {'orientation': 'flipped'}
        else:
            out[kind] = {'orientation': 'neither', 'maxDifference': int(np.abs(topdown - pattern[:, :, :3]).max())}
    return out


def check_orientation(result_obj, spec, probe):
    check = result_obj.check('DDS orientation: every block renders at its authored place (PNG, DDS BGRA8, DDS BC1)')
    by_kind = orientation_render(spec, probe)
    for kind, entry in sorted(by_kind.items()):
        if entry['missing']:
            check.fail(Mismatch(kind, 'presence', '%d block sample(s) missing' % entry['missing']))
        if entry['failures']:
            first = entry['failures'][0]
            check.fail(Mismatch(kind, 'orientation', '%d of 16 blocks differ; first %s measured %s expected %s'
                                % (len(entry['failures']), first['id'], first['measured255'], first['expected255'])))
    check.data['renderWorst255'] = {kind: round(entry['worst'] * 255.0, 3) for kind, entry in by_kind.items()}
    pixels = orientation_pixels(spec, probe)
    check.data['loadedBufferOrientation'] = pixels
    dds_flipped = [kind for kind, value in pixels.items() if kind != 'png' and value.get('orientation') == 'flipped']
    check.data['designQuestion'] = ('DDS buffers load flipped relative to PNG (%s): V_FLIP_CONTAINERS would need dds' % ', '.join(dds_flipped)
                                    if dds_flipped else 'DDS buffers load with the PNG orientation: V_FLIP_CONTAINERS stays empty'
                                    if pixels and all(v.get('orientation') == 'same' for v in pixels.values()) else
                                    'buffer orientation not established (%s)' % pixels)
    check.ok('all 48 blocks at their authored place')
    return by_kind


def orientation_control(pristine_by_kind, control_probe, spec):
    control = orientation_render(spec, control_probe)
    verdicts = {}
    for kind in ('dds-bgra8', 'dds-bc1'):
        pristine = pristine_by_kind.get(kind) or {}
        if pristine.get('failures') or pristine.get('missing') or not pristine:
            verdicts[kind] = 'masked (the pristine %s quad already fails)' % kind
        else:
            verdicts[kind] = 'detected' if control.get(kind, {}).get('failures') else 'NOT DETECTED'
    applicable = [k for k, v in verdicts.items() if v in ('detected', 'NOT DETECTED')]
    if not applicable:
        return None, 'masked: %s' % verdicts, verdicts
    missed = [k for k in applicable if verdicts[k] == 'NOT DETECTED']
    if missed:
        return False, 'flipped image NOT detected on %s' % ', '.join(missed), verdicts
    if (control.get('png') or {}).get('failures'):
        return False, 'the control changed the PNG quad as well, which it must not', verdicts
    return True, 'flipped DDS detected on %s' % ', '.join(applicable), verdicts


# --------------------------------------------------------------------------------------------------------------------
# Transmission route
# --------------------------------------------------------------------------------------------------------------------


def readback_module(shared_root):
    """Shared tools/blender/readback.py as a module (its top level imports the standard library only)."""
    import importlib.util
    path = os.path.join(shared_root, 'tools', 'blender', 'readback.py')
    spec = importlib.util.spec_from_file_location('shared_readback_offline', path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def evaluate_expectations(readback, dump, expectation_args):
    args = readback.parse_arguments(list(expectation_args) + ['--out', 'unused.json'])
    return readback.check_expectations(dump, args)


def principled_values(dump, material_name):
    for material in dump.get('materials') or []:
        if material.get('name') != material_name:
            continue
        for node in (material.get('node_tree') or {}).get('nodes') or []:
            if node.get('type') == 'ShaderNodeBsdfPrincipled':
                principled = node.get('principled') or {}
                return {key: principled.get(key) for key in ('Transmission Weight', 'IOR', 'Roughness', 'Metallic', 'Emission Strength')}
    return None


def _material_entry(dump, name):
    return next((m for m in dump.get('materials') or [] if m.get('name') == name), None)


def upstream_nodes(material_entry, node_name, socket_identifier, depth=8):
    """Every node feeding ``socket_identifier`` of ``node_name`` through the material's links, at most ``depth`` links
    back (the same search bound as readback.py's ``_upstream_image``)."""
    tree = (material_entry or {}).get('node_tree') or {}
    nodes = {node['name']: node for node in tree.get('nodes') or []}
    incoming = {}
    for link in tree.get('links') or []:
        incoming.setdefault(link['to_node'], []).append(link)
    frontier = [(link['from_node'], 1) for link in incoming.get(node_name, []) if link['to_socket'] == socket_identifier]
    seen, found = set(), []
    while frontier:
        name, level = frontier.pop(0)
        if name in seen or level > depth:
            continue
        seen.add(name)
        if name in nodes:
            found.append(nodes[name])
        frontier.extend((link['from_node'], level + 1) for link in incoming.get(name, []))
    return found


VERTEX_COLOR_NODES = ('ShaderNodeVertexColor', 'ShaderNodeAttribute')


def binding_mismatches(dump, bindings):
    """[(where, detail)] where the route's material binds other images than the GLB declares, or routes the vertex
    color elsewhere than into Base Color. ``bindings`` comes from ``probe_builders.transmission_bindings``."""
    out = []
    material = _material_entry(dump, bindings['material'])
    if material is None:
        return [('bindings/material', 'material %r is absent' % bindings['material'])]
    principled = next((n for n in ((material.get('node_tree') or {}).get('nodes') or []) if n.get('type') == 'ShaderNodeBsdfPrincipled'), None)
    if principled is None:
        return [('bindings/material', 'material %r has no Principled BSDF' % bindings['material'])]
    images = {image['name']: image for image in dump.get('images') or []}
    for socket, sha_key, name_key in (('Base Color', 'baseColorImageSha256', 'baseColorImage'),
                                      ('Emission Color', 'emissionImageSha256', 'emissionImage')):
        upstream = upstream_nodes(material, principled['name'], socket)
        bound = [node.get('image') for node in upstream if node.get('type') == 'ShaderNodeTexImage' and node.get('image')]
        shas = [(images.get(name) or {}).get('packed_sha256') for name in bound]
        expected = bindings.get(sha_key)
        if expected is not None and shas != [expected]:
            out.append(('bindings/%s/image' % socket, 'fed by %s (packed SHA-256 %s), expected exactly the image with SHA-256 %s (%s)'
                        % (bound, [s[:12] if s else s for s in shas], expected[:12], bindings.get(name_key))))
        vertex_color = any(node.get('type') in VERTEX_COLOR_NODES for node in upstream)
        wanted = bool(bindings.get('baseColorVertexColor')) if socket == 'Base Color' else False
        if vertex_color != wanted:
            out.append(('bindings/%s/vertex color' % socket, 'a vertex-color node %s upstream, expected %s'
                        % ('is' if vertex_color else 'is not', 'one' if wanted else 'none')))
    if bindings.get('baseColorVertexColor'):
        meshes = [mesh for mesh in dump.get('meshes') or [] if bindings['material'] in (mesh.get('materials') or [])]
        if not meshes or any(not mesh.get('color_attributes') for mesh in meshes):
            out.append(('bindings/mesh color attribute', 'the mesh drawing %r carries no color attribute' % bindings['material']))
    return out


def check_transmission(result_obj, receipt, dump_path, readback, expectation_args, bindings=None):
    check = result_obj.check('transmission route: readback.py --import-glb asserts weight 1, IOR 1.0, roughness 0, metallic 0 and both bindings; '
                             'the bound images are T and E by SHA-256 and COLOR_0 feeds Base Color only')
    run = (receipt or {}).get('run') or {}
    dump = None
    if dump_path and os.path.isfile(dump_path):
        with open(dump_path, 'r', encoding='utf-8') as f:
            dump = json.load(f)
    if run.get('outcome') != 'ok':
        check.fail(Mismatch('readback', 'launch', '%s (exit %s); readback exits 3 when an --expect-* assertion fails: %s'
                            % (run.get('outcome'), run.get('exitCode'), ((dump or {}).get('expectations') or {}).get('failures'))))
    if dump is None:
        check.fail(Mismatch('readback', 'presence', 'no dump'))
        return None
    failures = evaluate_expectations(readback, dump, expectation_args)
    for failure in failures:
        check.fail(Mismatch('expectation', 'value', failure))
    stated = dump.get('expectations') or {}
    if not stated.get('checked'):
        check.fail(Mismatch('readback/expectations', 'value', 'readback did not check the expectations'))
    check.data['principled'] = principled_values(dump, builders.TRANSMISSION_MATERIAL)
    check.data['readbackFailures'] = stated.get('failures')
    if bindings is not None:
        mismatches = binding_mismatches(dump, bindings)
        for where, detail in mismatches:
            check.fail(Mismatch(where, 'binding', detail))
        check.data['bindings'] = {'expected': bindings, 'mismatches': [{'where': w, 'detail': d} for w, d in mismatches]}
    check.ok('all expectations held; T, E and COLOR_0 bound where the GLB declares them')
    return dump


def transmission_control(pristine_passed, receipt, dump_path, readback, expectation_args):
    if not pristine_passed:
        return None, 'masked: the pristine transmission GLB already fails its expectations'
    run = (receipt or {}).get('run') or {}
    if not dump_path or not os.path.isfile(dump_path):
        return False, 'NOT detected: the stripped copy produced no dump (%s, exit %s)' % (run.get('outcome'), run.get('exitCode'))
    with open(dump_path, 'r', encoding='utf-8') as f:
        dump = json.load(f)
    failures = evaluate_expectations(readback, dump, expectation_args)
    opaque = evaluate_expectations(readback, dump, ['--expect-material', builders.TRANSMISSION_MATERIAL, '--expect-opaque'])
    values = principled_values(dump, builders.TRANSMISSION_MATERIAL)
    if not failures:
        return False, 'NOT detected: the stripped copy still passes the transmission expectations (%s)' % values
    if run.get('exitCode') != 3:
        return False, 'the expectations fail offline but readback exited %s, not 3' % run.get('exitCode')
    if opaque:
        return False, 'detected, but the stripped copy does not read back opaque: %s' % opaque
    return True, 'stripped copy fails the transmission expectations (%s) and reads back opaque (weight %r)' % (
        failures[0], (values or {}).get('Transmission Weight'))


def transmission_swap_control(pristine_passed, receipt, dump_path, bindings):
    """E and T exchanged in a GLB copy: detected when the identity check fails at BOTH sockets against the pristine
    bindings. Masked (None) when the pristine route already failed; None (never exercised) when the copy produced no
    usable dump or readback failed its value expectations (the exchange changes no value it asserts)."""
    if not pristine_passed:
        return None, 'masked: the pristine transmission GLB already fails the route'
    run = (receipt or {}).get('run') or {}
    if run.get('outcome') != 'ok' or not dump_path or not os.path.isfile(dump_path):
        return None, 'NEVER EXERCISED: the E/T-swapped copy did not read back cleanly (%s, exit %s)' % (run.get('outcome'), run.get('exitCode'))
    with open(dump_path, 'r', encoding='utf-8') as f:
        dump = json.load(f)
    wheres = {where for where, _ in binding_mismatches(dump, bindings)}
    hit = {'bindings/Base Color/image', 'bindings/Emission Color/image'}
    if hit <= wheres:
        return True, 'E/T swap detected: Base Color and Emission Color each bind the other image'
    return False, 'NOT detected: the E/T-swapped copy binds %s' % (sorted(wheres & hit) or 'the pristine images')

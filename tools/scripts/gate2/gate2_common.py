# SPDX-License-Identifier: 0BSD
"""Gate 2 driver core: the per-sample loop, hop S (the gate scope) and the receipts, shared by the two cut-2 readers.

Gate 2 has gate 1a's shape per reader (design ``docs/design/model-document-design-20260923.md`` sections 7.2 and 8; the
reader plans ``docs/design/cut2-shadowkey-reader-plan-20260928.md`` section 8 and
``docs/design/cut2-starfield-mesh-reader-plan-20260928.md`` section 7), as revised by
``docs/design/bmt-shared-foundation-remainder-20261005.md``. Six hops run on every sample of a
``gate1a-artifacts/1`` manifest the reader's production driver wrote:

  A  source to document, the reader's own independent oracle: the source bytes decoded again by the cover tool's decoder
     (``shadowkey_cover.py`` / ``starfield_mesh_cover.py`` through their probes), compared field by field (A1), census by
     census (A2) and array by array (A3) with ``mesh dump`` and the coverage of ``mesh fidelity``, and the runtime decode
     compared with the checked-in cover expectations. The reader module supplies it (``shadowkey_hop_a``,
     ``starfield_hop_a``).
  B  default selected drawable content, using source-and-invocation-derived membership.
  L  the separate All-layer GLB, including alternative scenes and their dependencies.
  C, E  gate 1a's source package and image comparisons (``hop_c``, ``hop_e``).
  S  source-derived, exact-target GLB omission allowances; package source loss is refused. A report cannot choose its
     own selection or authorize omissions. Saved Blender verification is required separately; this intermediate gate
     always reports finalExportAccepted=false, even if all its artifact checks pass.

Verdicts and the control policy are gate 1a's: ``passed`` per hop speaks for the artifact, ``oracleValid`` for the
oracle's controls; a control no sample reached is exercised synthetically through the same mutation, checks and verdict
(``run_gate1a.summarize``, run here with this gate's hop tuple, and ``run_gate1a.synthetic_exercise_detected``), and a
control neither reached nor detected synthetically fails the gate (NEVER EXERCISED). Receipts are gate 1a's format
(``receipt.json``, ``receipt.md``, ``samples/NNNN_<id>/result.json``), schema ``gate2-receipt/2``. Historical receipts
remain unchanged. Refusals apply only to the command that produced them; mixed failure/refusal stays incomplete.

Standard library plus numpy (Pillow through gate 1a's image check). Nothing here imports or executes writer or reader
code; the artifacts are parsed from bytes.
"""

import argparse
import copy
import datetime
import glob
import json
import os
import subprocess
import traceback

import gate2_paths  # noqa: E402  (sets the import paths: this directory, gate 1a, the repository's gate2)

HERE = gate2_paths.HERE
GATE1A = gate2_paths.GATE1A
GATE2_ORIGINALS = gate2_paths.GATE2_ORIGINALS
REPOSITORY = gate2_paths.REPOSITORY

import hop_b  # noqa: E402
import hop_c  # noqa: E402
import hop_e  # noqa: E402
import run_gate1a  # noqa: E402
import target_scope  # noqa: E402
import target_animation  # noqa: E402
from gate1a_common import HopResult, Mismatch, OracleError, json_loads, load_json, sha256_bytes, sha256_file, tool_versions  # noqa: E402
from package_reader import Package, mutate_package  # noqa: E402

GATE2_HOPS = ('A', 'B', 'L', 'C', 'E', 'S')
RECEIPT_SCHEMA = 'gate2-receipt/2'
HOP_LEGEND = ('Hop A is the reader\'s own independent oracle (source bytes decoded again by the cover tool\'s decoder, '
              'against mesh dump and the fidelity coverage: A1 fields, A2 coverage, A3 geometry, plus the checked-in '
              'expectations reproduced); B validates the default GLB and L the additional all-layer GLB; '
              'C and E validate the source package. S derives GLB omissions from source and invocation and refuses '
              'dropped source data in Blender. Final saved-file Blender verification is a separate required gate.')
MISMATCH_LIMIT = 400


# --------------------------------------------------------------------------------------------------------------------
# Small helpers
# --------------------------------------------------------------------------------------------------------------------

def normalized(value):
    """A JSON-comparable copy: tuples become lists, numpy scalars Python numbers."""
    return json.loads(json.dumps(value, default=_json_default))


def _json_default(value):
    try:
        import numpy as np
        if isinstance(value, np.generic):
            return value.item()
        if isinstance(value, np.ndarray):
            return value.tolist()
    except ImportError:  # pragma: no cover
        pass
    if isinstance(value, (bytes, bytearray)):
        return sha256_bytes(bytes(value))
    raise TypeError('not JSON serializable: %r' % type(value))


def short(value, limit=240):
    text = json.dumps(value, default=_json_default) if not isinstance(value, str) else repr(value)
    return text if len(text) <= limit else text[:limit] + '...'


def safe_name(text, limit=120):
    return ''.join(c if c.isalnum() or c in '-_.' else '_' for c in str(text))[:limit]


def payload(row):
    """A native row's payloadJson parsed (keeping a -0 token as -0.0), or None."""
    text = row.get('payloadJson') if row else None
    return json_loads(text) if text else None


def native_rows(document, kind):
    return [row for row in document.get('nativeStates') or [] if row.get('kind') == kind]


def as_float32(values):
    """A contiguous float32 array of ``values``: a float32 array as it is, anything else through binary64 (a JSON number
    printed from a float32 recovers its bits, and a -0 token kept by ``json_loads`` keeps its sign)."""
    import numpy as np
    array = np.asarray(values)
    if array.dtype == np.float32:
        return np.ascontiguousarray(array)
    return np.ascontiguousarray(np.asarray(values, dtype=np.float64).astype(np.float32))


class Recorder:
    """Every mismatch of one check, bounded, so a control is judged at its own label (``control_verdict``) even when the
    pristine check already fails elsewhere. A check with no mismatch reads pass."""

    def __init__(self, check, limit=MISMATCH_LIMIT):
        self.check = check
        self.limit = limit
        self.count = 0
        self.compared = 0

    def fail(self, where, kind, detail):
        self.count += 1
        if len(self.check.mismatches) < self.limit:
            self.check.fail(Mismatch(where, kind, detail))
        else:
            self.check.passed = False
        return False

    def equal(self, where, actual, expected, kind='value'):
        self.compared += 1
        if normalized(actual) != normalized(expected):
            return self.fail(where, kind, 'reader %s, oracle %s' % (short(actual), short(expected)))
        return True

    def floats(self, where, actual, expected):
        """Bit-for-bit float32 equality (signed zero distinguished), first differing element named."""
        import numpy as np
        self.compared += 1
        a = as_float32(actual)
        e = as_float32(expected)
        if a.shape != e.shape:
            return self.fail(where, 'shape', 'reader %s, oracle %s' % (list(a.shape), list(e.shape)))
        differs = a.view(np.uint32) != e.view(np.uint32)
        if differs.any():
            index = tuple(int(i) for i in np.argwhere(differs)[0])
            return self.fail(where, 'value', 'first difference at %s: reader %r (0x%08x), oracle %r (0x%08x); %d of %d differ'
                             % (list(index), float(a[index]), int(a.view(np.uint32)[index]), float(e[index]),
                                int(e.view(np.uint32)[index]), int(differs.sum()), int(differs.size)))
        return True

    def ints(self, where, actual, expected):
        import numpy as np
        self.compared += 1
        a = np.asarray(actual, dtype=np.int64)
        e = np.asarray(expected, dtype=np.int64)
        if a.shape != e.shape:
            return self.fail(where, 'shape', 'reader %s, oracle %s' % (list(a.shape), list(e.shape)))
        differs = a != e
        if differs.any():
            index = tuple(int(i) for i in np.argwhere(differs)[0])
            return self.fail(where, 'value', 'first difference at %s: reader %d, oracle %d; %d of %d differ'
                             % (list(index), int(a[index]), int(e[index]), int(differs.sum()), int(differs.size)))
        return True

    def done(self, detail):
        self.check.data['comparisons'] = self.compared
        self.check.data['mismatchCount'] = self.count
        self.check.data['mismatchWhere'] = [m.where for m in self.check.mismatches][:60]
        if self.count:
            self.check.detail = '%d mismatch(es) over %d comparisons; %s' % (self.count, self.compared, detail)
        else:
            self.check.ok('%d comparisons; %s' % (self.compared, detail))
        return self.check


def control_record(name, where):
    return {'name': name, 'detected': None, 'detail': None, 'firstMismatch': None, 'expectedMismatchWhere': where}


def control_verdict(control, probe_check, pristine_check, where, kind=None):
    """Judges one control on its own label: detected when the probe check (the same comparison run on the mutated copy
    or under the mutated rule) reports a mismatch exactly at ``where`` (of ``kind`` when given) and the pristine check
    did not already fail there; not applicable (masked, the masking mismatch named) when the pristine check already fails
    at ``where``; NOT detected otherwise. A detection at another label never counts."""
    control['expectedMismatchWhere'] = where
    pristine = {m.where: m for m in (pristine_check.mismatches if pristine_check is not None else [])}
    if where in pristine:
        control['detected'] = None
        control['detail'] = (control.get('detail') or '') + '; not applicable: the pristine check already fails at %s (%s)' % (
            where, pristine[where].detail)
        return control
    hits = [m for m in probe_check.mismatches if m.where == where and (kind is None or m.kind == kind)]
    if hits:
        control['detected'] = True
        control['firstMismatch'] = hits[0].to_dict()
        control['detail'] = (control.get('detail') or '') + ': mismatch reported at %s' % where
    else:
        control['detected'] = False
        control['firstMismatch'] = probe_check.mismatches[0].to_dict() if probe_check.mismatches else None
        control['detail'] = (control.get('detail') or '') + ': NOT detected at %s%s' % (
            where, ' (the probe reported %s instead)' % probe_check.mismatches[0].where if probe_check.mismatches else '')
    return control


def write_bytes(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'wb') as f:
        f.write(data)
    return path


def write_json(path, document):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(document, f, indent=1, default=_json_default)
    return path


def read_bytes(path):
    with open(path, 'rb') as f:
        return f.read()


# --------------------------------------------------------------------------------------------------------------------
# The fidelity report and its coverage census
# --------------------------------------------------------------------------------------------------------------------

def fidelity_document(sample):
    """The ``mesh fidelity --format glb --json`` document of a sample and the path read: the fidelity artifact, or on a
    sample the manifest declares partial its raw standard output (a refused writer still reports the reader's census).
    Returns (document or None, path or None, note)."""
    path = sample.get('fidelity')
    if path and os.path.isfile(path):
        return load_json(path), path, 'fidelity artifact'
    raw = ((sample.get('logs') or {}).get('fidelity') or {}).get('stdout')
    if raw and os.path.isfile(raw) and os.path.getsize(raw) > 0:
        try:
            return load_json(raw), raw, 'raw mesh fidelity output of a command that exited %r' % (sample.get('exitCodes') or {}).get('fidelity')
        except (ValueError, UnicodeDecodeError):
            return None, raw, 'the raw mesh fidelity output is not JSON'
    return None, None, 'no fidelity report'


def coverage_census(document):
    """(elements, classifications, totals) of the info document's verbose coverage: element identities in order,
    [(identity, kind, reason)] in order, and the totals object; (None, None, None) when the document carries none."""
    coverage = (document or {}).get('coverage')
    if not isinstance(coverage, dict) or coverage.get('classifications') is None:
        return None, None, None
    elements = [e.get('identity') for e in coverage.get('elements') or []]
    classifications = [(c.get('elementIdentity'), c.get('kind'), c.get('reason')) for c in coverage.get('classifications') or []]
    totals = {k: coverage.get(k) for k in ('total', 'typed', 'nativeOnly', 'dropped')}
    return elements, classifications, totals


def compare_coverage(recorder, document, expected):
    """A2 on one census: ``expected`` is [(identity, kind)] in order; the classifications must equal it (identity and
    kind, in order), the independent element list must name the same identities, every NativeOnly element must carry a
    reason, no element may be Dropped, and the totals must agree."""
    elements, classifications, totals = coverage_census(document)
    if classifications is None:
        recorder.fail('coverage/presence', 'presence', 'the fidelity report carries no coverage census')
        return
    actual = [[identity, kind] for identity, kind, _ in classifications]
    wanted = [[identity, kind] for identity, kind in expected]
    if actual != wanted:
        first = next((i for i in range(min(len(actual), len(wanted))) if actual[i] != wanted[i]), min(len(actual), len(wanted)))
        recorder.fail('coverage/classifications', 'value', 'first difference at element %d: reader %s, oracle %s (%d against %d elements)'
                      % (first, short(actual[first] if first < len(actual) else None), short(wanted[first] if first < len(wanted) else None),
                         len(actual), len(wanted)))
    else:
        recorder.compared += 1
    recorder.equal('coverage/elements', elements, [identity for identity, _ in expected])
    missing_reasons = [identity for identity, kind, reason in classifications if kind != 'Typed' and not reason]
    recorder.equal('coverage/reasons', missing_reasons, [])
    dropped = [identity for identity, kind, _ in classifications if kind == 'Dropped']
    recorder.equal('coverage/dropped', dropped, [])
    recorder.equal('coverage/totals', totals, {'total': len(wanted), 'typed': sum(1 for _, k in wanted if k == 'Typed'),
                                                'nativeOnly': sum(1 for _, k in wanted if k == 'NativeOnly'), 'dropped': 0})


def remove_first_census_element(document):
    """A copy of the info document with the census's first element removed from both lists (the A2 control); the totals
    are left as they were, so only the list comparisons can see the removal."""
    mutated = copy.deepcopy(document)
    coverage = mutated.get('coverage') or {}
    removed = None
    if coverage.get('classifications'):
        removed = coverage['classifications'].pop(0).get('elementIdentity')
    if coverage.get('elements'):
        coverage['elements'].pop(0)
    return mutated, removed


CONTROL_CENSUS = 'A2: the first census element removed in a copy of the fidelity report'


def run_census_control(sample_id, document, expected, pristine_check, work_dir):
    """The A2 control, shared by both readers and their synthetic exercises: the same ``compare_coverage`` on a copy of
    the report without its first census element must report at ``coverage/classifications``."""
    control = control_record(CONTROL_CENSUS, 'coverage/classifications')
    if not document or not expected:
        control['detail'] = 'not applicable: no census to remove an element from'
        return control
    mutated, removed = remove_first_census_element(document)
    path = write_json(os.path.join(work_dir, 'control-census-element.json'), mutated)
    probe = HopResult('A-control', sample_id)
    recorder = Recorder(probe.check('A2 coverage (control)'))
    compare_coverage(recorder, mutated, expected)
    control['detail'] = 'element %r removed in %s' % (removed, path)
    control['files'] = {'fidelity': path, 'fidelitySha256': sha256_file(path)}
    return control_verdict(control, probe.checks[-1], pristine_check, 'coverage/classifications', 'value')


# --------------------------------------------------------------------------------------------------------------------
# Hop S: the gate scope
# --------------------------------------------------------------------------------------------------------------------

def row_target(row):
    target = row.get('target') or {}
    return (target.get('kind'), target.get('index'), target.get('primitiveIndex'))


def check_scope_rows(recorder, rows, allowance, label):
    """Every Dropped row of ``rows`` must be admitted by ``allowance(row)``, which returns None (admitted) or the reason it
    is outside the scope; a disallowed row is a mismatch at ``<label>/Dropped/<reasonCode>``. Degraded and other rows are
    counted, not gated (design section 8 gates Dropped; gate 1a's Degraded rows stand)."""
    counts = {}
    degraded = {}
    for row in rows:
        outcome = row.get('outcome')
        code = row.get('reasonCode')
        if outcome == 'Degraded':
            degraded[code] = degraded.get(code, 0) + 1
        if outcome != 'Dropped':
            continue
        counts[code] = counts.get(code, 0) + 1
        refusal = allowance(row)
        recorder.compared += 1
        if refusal is not None:
            recorder.fail('%s/Dropped/%s' % (label, code), 'scope', '%s on %s (feature %s): %s' % (
                code, short(row.get('target')), row.get('featureId'), refusal))
    recorder.check.data.setdefault('dropped', {})[label] = counts
    recorder.check.data.setdefault('degraded', {})[label] = degraded


def faces_row(target):
    """The injected control row: a Faces-Dropped row (the GLB writer's polygon-topology omission) on ``target``."""
    return {'target': dict(target, morphTargetIndex=None), 'featureId': 'geometry/source-faces', 'outcome': 'Dropped',
            'reasonCode': 'geometry.source-polygon-topology-omitted',
            'description': 'gate-2 control: an injected Faces-Dropped row the scope must refuse', 'bounds': None, 'isPending': False}


CONTROL_SCOPE_GLB = 'a Faces-Dropped row on a target outside the scope injected in a copy of the GLB fidelity report'
CONTROL_SCOPE_PACKAGE = 'a Faces-Dropped row on a target outside the scope injected in a copy of the package manifest'
FACES_WHERE = 'Dropped/geometry.source-polygon-topology-omitted'


def scope_glb(result, sample, scope, work_dir):
    """Hop S, GLB half: the check and its control (a Faces-Dropped row injected on the scope's control target)."""
    check = result.check('scope (GLB): every Dropped row of the GLB fidelity report has a reason the gate scope allows')
    control = control_record(CONTROL_SCOPE_GLB, 'glb/' + FACES_WHERE)
    if not sample.get('fidelity'):
        check.skip('no GLB fidelity report (no GLB written)')
        control['detail'] = 'not applicable: no GLB fidelity report'
        result.controls.append(control)
        return
    rows, _, document = hop_b.load_fidelity_rows(sample['fidelity'])
    derived = target_scope.GlbScope(scope.document, sample.get('layerSelection', 'Default'))
    allowance = lambda row: derived.allow(row, scope.allow)
    recorder = Recorder(check)
    check_scope_rows(recorder, rows, allowance, 'glb')
    recorder.done('%d rows, %d Dropped' % (len(rows), sum(check.data['dropped']['glb'].values())))
    # An out-of-domain identity is independently outside every possible source-face allowance.
    target = {'kind': 'Primitive', 'index': len(scope.document.get('meshes') or []), 'primitiveIndex': 0}
    mutated = copy.deepcopy(document)
    for writer in mutated.get('writers') or []:
        if writer.get('format') == 'glb':
            writer['fidelity']['rows'] = list(writer['fidelity'].get('rows') or []) + [faces_row(target)]
    path = write_json(os.path.join(work_dir, 'control-scope-faces.json'), mutated)
    probe = HopResult('S-control', result.sample_id)
    probe_recorder = Recorder(probe.check('scope (GLB, control)'))
    probe_rows, _, _ = hop_b.load_fidelity_rows(path)
    check_scope_rows(probe_recorder, probe_rows, allowance, 'glb')
    control['detail'] = 'Faces-Dropped row on %s injected in %s' % (short(target), path)
    control['files'] = {'fidelity': path, 'fidelitySha256': sha256_file(path)}
    result.controls.append(control_verdict(control, probe.checks[-1], check, 'glb/' + FACES_WHERE, 'scope'))


def scope_package(result, sample, scope, work_dir):
    """Hop S, package half: the manifest's ``fidelity`` rows (the Blender writer's), the same rule and control."""
    check = result.check('scope (Blender): every Dropped row of the package manifest has a reason the gate scope allows')
    control = control_record(CONTROL_SCOPE_PACKAGE, 'package/' + FACES_WHERE)
    if not sample.get('package'):
        check.skip('no package')
        control['detail'] = 'not applicable: no package'
        result.controls.append(control)
        return
    package = Package(sample['package'])
    rows = list(package.manifest.get('fidelity') or [])
    package.close()
    recorder = Recorder(check)
    check_scope_rows(recorder, rows, target_scope.package_drop, 'package')
    recorder.done('%d rows, %d Dropped' % (len(rows), sum(check.data['dropped']['package'].values())))
    target = scope.control_target()
    if target is None:
        control['detail'] = 'not applicable: the dump has no target outside the scope of a Faces-Dropped row'
        result.controls.append(control)
        return
    path = os.path.join(work_dir, 'control-scope-faces.zip')
    os.makedirs(work_dir, exist_ok=True)

    def mutate(name, data):
        if name != 'manifest.json':
            return data
        manifest = json_loads(data.decode('utf-8'))
        manifest['fidelity'] = list(manifest.get('fidelity') or []) + [faces_row(target)]
        return json.dumps(manifest).encode('utf-8')

    mutate_package(sample['package'], path, mutate)
    mutated = Package(path)
    probe_rows = list(mutated.manifest.get('fidelity') or [])
    mutated.close()
    probe = HopResult('S-control', result.sample_id)
    probe_recorder = Recorder(probe.check('scope (Blender, control)'))
    check_scope_rows(probe_recorder, probe_rows, target_scope.package_drop, 'package')
    control['detail'] = 'Faces-Dropped row on %s injected in %s' % (short(target), path)
    control['files'] = {'package': path, 'packageSha256': sha256_file(path)}
    result.controls.append(control_verdict(control, probe.checks[-1], check, 'package/' + FACES_WHERE, 'scope'))


def run_scope(sample, reader, work_dir):
    """Hop S over one sample: needs the dump (the scope is judged on the document's own targets)."""
    result = HopResult('S', sample['id'])
    try:
        if not sample.get('dump'):
            result.check('scope inputs').skip('no dump: the scope is judged on the document\'s targets')
            return result
        document = load_json(sample['dump'])['document']
        scope = reader.Scope(document)
        result.check('scope rules').ok(scope.describe())
        os.makedirs(work_dir, exist_ok=True)
        scope_glb(result, sample, scope, work_dir)
        if sample.get('glbAll') or sample.get('fidelityAll'):
            scope_glb(result, all_layer_sample(sample), scope, os.path.join(work_dir, 'all-layers'))
        scope_package(result, sample, scope, work_dir)
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result


def scope_synthetic_exercise(reader, control_name, work_dir):
    """The two hop-S controls on the reader's synthetic set (its hand-built dump) with a report and a package that carry
    only the rows the scope allows: the SAME ``check_scope_rows``, the SAME injection and the SAME verdict; detected only
    when the untouched rows pass."""
    if control_name not in (CONTROL_SCOPE_GLB, CONTROL_SCOPE_PACKAGE):
        return None
    work_dir = work_dir or os.path.join(os.getcwd(), 'gate2-synthetic-scope')
    os.makedirs(work_dir, exist_ok=True)
    document = reader.synthetic_scope_document(work_dir)
    scope = reader.Scope(document)
    rows = scope.allowed_rows() if control_name == CONTROL_SCOPE_GLB else []
    dump_path = write_json(os.path.join(work_dir, 'dump.json'), {'schemaVersion': 1, 'document': document})
    fidelity_path = write_json(os.path.join(work_dir, 'fidelity.json'), {'writers': [{'format': 'glb', 'failure': None, 'fidelity': {'rows': rows}}]})
    package_path = os.path.join(work_dir, 'package.zip')
    import zipfile
    with zipfile.ZipFile(package_path, 'w', compression=zipfile.ZIP_STORED) as package:
        package.writestr('manifest.json', json.dumps({'packageVersion': 3, 'name': 'synthetic', 'meshes': [], 'materials': [],
                                                      'images': [], 'fidelity': rows}))
    sample = {'id': 'synthetic', 'dump': dump_path, 'fidelity': fidelity_path, 'package': package_path}
    result = HopResult('S-synthetic', 'synthetic')
    if control_name == CONTROL_SCOPE_GLB:
        scope_glb(result, sample, scope, work_dir)
    else:
        scope_package(result, sample, scope, work_dir)
    control = result.controls[-1]
    pristine = [c for c in result.checks]
    pristine_passed = all(c.passed is True for c in pristine)
    return {'control': control_name, 'detected': control.get('detected') is True and pristine_passed,
            'verdict': control.get('detected'), 'pristinePassed': pristine_passed,
            'detail': '%s (synthetic set; %d allowed rows)' % (control.get('detail'), len(rows)),
            'expectedMismatchWhere': control.get('expectedMismatchWhere'),
            'artifactSha256': {'dump': sha256_file(dump_path), 'fidelity': sha256_file(fidelity_path), 'package': sha256_file(package_path)},
            'firstMismatch': control.get('firstMismatch'),
            'pristineChecks': [{'name': c.name, 'status': c.to_dict()['status'], 'detail': c.detail,
                                'firstMismatch': c.mismatches[0].to_dict() if c.mismatches else None} for c in pristine],
            'workDir': work_dir}


# --------------------------------------------------------------------------------------------------------------------
# Gate-level policy (gate 1a's functions, this gate's hops)
# --------------------------------------------------------------------------------------------------------------------

def summarize(receipts, synthetic_exercise):
    """``run_gate1a.summarize`` over this gate's hops: the SAME function (its hop tuple is a module global, set for the
    call and restored), so the per-hop counts, the control counts and the NEVER EXERCISED guard are gate 1a's."""
    saved = run_gate1a.HOPS
    run_gate1a.HOPS = GATE2_HOPS
    try:
        return run_gate1a.summarize(receipts, synthetic_exercise)
    finally:
        run_gate1a.HOPS = saved


def synthetic_dispatcher(reader, work_root):
    """The synthetic exercise of every hop for a control no sample reached: hop A and S on the reader's synthetic sets,
    hop B's accessor, MASK and group controls on ``gate1a_synthetic`` (``hop_b.synthetic_control_exercise``) and its image
    controls on the textured set of ``gate2_hop_b_images``, hop C's record controls on ``gate1a_synthetic``'s versioned
    sets (``hop_c.synthetic_control_exercise``), hop C's face flip and hop E's UV swap through ``hop_c.run`` and
    ``hop_e.run`` on ``gate1a_synthetic``'s sets (``gate2_hop_ce_synthetic``); None for a name no hop knows."""
    import gate2_hop_b_images
    import gate2_hop_ce_synthetic

    def exercise(hop, name):
        work = run_gate1a.synthetic_work_dir(work_root, hop, name) if work_root else None
        if hop == 'A':
            return reader.synthetic_control_exercise(name, work)
        if hop == 'S':
            return scope_synthetic_exercise(reader, name, work)
        if hop in ('B', 'L'):
            if name in target_animation.CONTROLS:
                return target_animation.synthetic_control_exercise(name, work)
            if name in hop_b.SYNTHETIC_CONTROLS:
                return hop_b.synthetic_control_exercise(name, work_dir=work)
            return gate2_hop_b_images.synthetic_control_exercise(name, work_dir=work)
        if hop == 'C':
            exercise_c = hop_c.synthetic_control_exercise(name, work_dir=work)
            return exercise_c if exercise_c is not None else gate2_hop_ce_synthetic.synthetic_control_exercise('C', name, work)
        if hop == 'E':
            return gate2_hop_ce_synthetic.synthetic_control_exercise('E', name, work)
        return None
    return exercise


def oracle_identity():
    """SHA-256 of every gate-2 and gate-1a script the run imports, plus the git HEAD when one is reachable."""
    def scripts(directory):
        return {os.path.basename(p): sha256_file(p) for p in sorted(glob.glob(os.path.join(directory, '*.py')))}
    identity = {'gate2': scripts(HERE), 'gate1a': scripts(GATE1A)}
    if os.path.normcase(os.path.abspath(GATE2_ORIGINALS)) != os.path.normcase(HERE):
        identity['gate2Originals'] = scripts(GATE2_ORIGINALS)
    head = None
    try:
        completed = subprocess.run(['git', 'rev-parse', 'HEAD'], capture_output=True, text=True, cwd=HERE, timeout=30)
        head = completed.stdout.strip() if completed.returncode == 0 and completed.stdout.strip() else None
    except (OSError, subprocess.TimeoutExpired):
        head = None
    identity['gitHead'] = head
    return identity


def markdown(receipt, title):
    text = run_gate1a.markdown(receipt)
    lines = text.split('\n')
    lines[0] = '# %s' % title
    lines.insert(2, HOP_LEGEND + ' Reader: %s.' % receipt.get('gate', {}).get('reader'))
    lines.insert(3, '')
    return '\n'.join(lines)


# --------------------------------------------------------------------------------------------------------------------
# The driver
# --------------------------------------------------------------------------------------------------------------------

def run_hop(hop, sample_id, runner):
    """One hop's to_dict, or the error entry when the hop escaped its own guard (the driver's second guard)."""
    try:
        return runner().to_dict()
    except Exception as failure:  # noqa: BLE001 - never lose the samples already run
        return run_gate1a.hop_error_entry(hop, sample_id, 'driver caught %s: %s' % (type(failure).__name__, failure),
                                          traceback.format_exc())


def hop_a_entry(sample, reader, context, work):
    """Hop A with gate 1a's partial rule: no dump on a sample the manifest declares partial (and no memory refusal) is
    not applicable; no dump otherwise is a producing failure (an error)."""
    if sample.get('dump'):
        return run_hop('A', sample['id'], lambda: reader.run_hop_a(sample, context, os.path.join(work, 'hop-a')))
    if artifact_declined(sample, 'dump'):
        return run_gate1a.hop_not_applicable_entry('A', sample['id'], 'source versus document',
                                                   'no dump artifact (sample declared partial by the manifest)')
    return run_gate1a.hop_error_entry('A', sample['id'], 'no dump artifact')


def hop_b_entry(sample, validator, work):
    """Hop B exactly as ``run_gate1a.main`` runs it, the partial rule and the refusal evidence included."""
    if sample.get('glb'):
        return run_hop('B', sample['id'], lambda: run_target_glb(sample, validator, os.path.join(work, 'hop-b')))
    if artifact_declined(sample, 'glb'):
        entry = run_gate1a.hop_not_applicable_entry('B', sample['id'], 'GLB versus dump', 'no GLB artifact (sample declared partial by the manifest)')
        if sample.get('dump'):
            run_gate1a.record_refusal_evidence(entry, sample['dump'], sample.get('partialReasons'))
        return entry
    return run_gate1a.hop_error_entry('B', sample['id'], 'no GLB artifact')


def all_layer_sample(sample):
    """Bind the additional artifact to an explicit All invocation, independent of its report."""
    return dict(sample, glb=sample.get('glbAll'), fidelity=sample.get('fidelityAll'), layerSelection='All')


def run_target_glb(sample, validator, work):
    result = hop_b.run(sample, validator, work)
    animation = target_animation.run(sample, os.path.join(work, 'animation'))
    result.checks.extend(animation.checks)
    result.controls.extend(animation.controls)
    if animation.error:
        result.error = '; '.join(error for error in (result.error, animation.error) if error)
        result.traceback = animation.traceback or result.traceback
    return result


def artifact_declined(sample, artifact):
    """A refusal of one command cannot excuse another command's missing output."""
    command = {'glb': 'convert', 'glbAll': 'convertAll', 'dump': 'dump', 'package': 'package',
               'fidelity': 'fidelity', 'fidelityAll': 'fidelityAll'}[artifact]
    return (not sample.get('memoryRefused') and bool(sample.get('partial')) and
            any(str(reason).startswith(command + ': ') for reason in sample.get('partialReasons') or []))


def hop_l_entry(sample, validator, work):
    if not sample.get('glbAll'):
        # A refused Default writer is still recorded, but a successful Default GLB can never
        # waive a missing alternative-layer artifact merely by setting the partial flag.
        if not sample.get('glb') and artifact_declined(sample, 'glbAll'):
            return run_gate1a.hop_not_applicable_entry('L', sample['id'], 'all-layer GLB', 'no GLB written')
        return run_gate1a.hop_error_entry('L', sample['id'], 'required all-layer GLB artifact is missing')
    entry = run_hop('L', sample['id'], lambda: run_target_glb(all_layer_sample(sample), validator, os.path.join(work, 'hop-l')))
    entry['hop'] = 'L'
    return entry


def run_sample(index, sample, reader, context, validator, out_dir):
    sample_id = sample.get('id') or ('%s :: %s' % (sample.get('key'), sample.get('entry')))
    sample['id'] = sample_id
    sample['layerSelection'] = 'Default'
    work = os.path.join(out_dir, 'samples', '%04d_%s' % (index, safe_name(sample_id)))
    inputs = {}
    for key in ('glb', 'glbAll', 'package', 'dump', 'fidelity', 'fidelityAll'):
        path = sample.get(key)
        if path and os.path.isfile(path):
            inputs[key] = {'path': path, 'sha256': sha256_file(path), 'bytes': os.path.getsize(path)}
        else:
            inputs[key] = {'path': path, 'sha256': None, 'missing': True}
            sample[key] = None
    hops = {
        'A': hop_a_entry(sample, reader, context, work),
        'B': hop_b_entry(sample, validator, work),
        'L': hop_l_entry(sample, validator, work),
        'C': run_hop('C', sample_id, lambda: hop_c.run(dict(sample, partial=artifact_declined(sample, 'package')), os.path.join(work, 'hop-c'))),
        'E': run_hop('E', sample_id, lambda: hop_e.run(sample, os.path.join(work, 'hop-e'))),
        'S': run_hop('S', sample_id, lambda: run_scope(sample, reader, os.path.join(work, 'hop-s'))),
    }
    missing = [k for k, v in inputs.items() if v.get('missing')]
    fields = ('id', 'key', 'role', 'source', 'entry', 'sha256', 'platform', 'game', 'exitCodes', 'reader', 'kind', 'name')
    entry = {'sample': {k: sample.get(k) for k in fields}, 'inputs': inputs, 'hops': hops, 'missingArtifacts': missing,
             'partial': bool(sample.get('partial')), 'memoryRefused': list(sample.get('memoryRefused') or []),
             'complete': not missing or (not sample.get('glb') and all(artifact_declined(sample, key) for key in missing))}
    try:
        os.makedirs(work, exist_ok=True)
        write_json(os.path.join(work, 'result.json'), entry)
    except OSError as failure:
        print('    (result.json not written: %s)' % failure, flush=True)
    return entry, work


def print_sample(index, total, entry):
    print('[%d/%d] %s' % (index + 1, total, entry['sample']['id']), flush=True)
    for hop in entry['hops'].values():
        print('    hop %s: %s%s' % (hop['hop'], run_gate1a.hop_status(hop), (' (' + hop['error'] + ')') if hop.get('error') else ''), flush=True)
        for check in hop['checks']:
            if check['status'] == 'fail':
                print('      x %s: %s' % (check['name'], check['firstMismatch']['detail'] if check['firstMismatch'] else ''), flush=True)
        for control in hop['controls']:
            print('      control %s: %s' % (control['name'], run_gate1a.control_state(control)), flush=True)
    if entry['missingArtifacts']:
        print('    missing artifacts: %s%s' % (', '.join(entry['missingArtifacts']),
              ' (INCOMPLETE: the memory gate of the exe refused %s)' % ', '.join(entry['memoryRefused']) if entry['memoryRefused']
              else ' (sample marked partial)' if entry['partial'] else ' (INCOMPLETE: the producing command failed)'), flush=True)


def main(reader, argv=None):
    """The gate-2 driver for one reader module (``shadowkey_hop_a`` or ``starfield_hop_a``)."""
    parser = argparse.ArgumentParser(description=reader.__doc__.split('\n')[0] if reader.__doc__ else None)
    parser.add_argument('manifest', help='the artifacts.json the reader\'s production driver wrote (gate1a-artifacts/1)')
    parser.add_argument('--out', required=True)
    parser.add_argument('--validator')
    parser.add_argument('--shared')
    parser.add_argument('--limit', type=int)
    parser.add_argument('--filter')
    reader.add_arguments(parser)
    args = parser.parse_args(argv)

    manifest = load_json(args.manifest)
    all_samples = manifest.get('samples') or []
    samples = all_samples
    if args.filter:
        samples = [s for s in samples if args.filter.lower() in json.dumps(s).lower()]
    if args.limit:
        samples = samples[:args.limit]
    shared_root = run_gate1a.find_shared_root(args.shared)
    validator, located = run_gate1a.locate_validator(args.validator, shared_root)
    os.makedirs(args.out, exist_ok=True)
    context = reader.load_context(args, manifest)
    started = datetime.datetime.now(datetime.timezone.utc).isoformat()
    receipts = []
    for index, sample in enumerate(samples):
        entry, _ = run_sample(index, sample, reader, context, validator, args.out)
        receipts.append(entry)
        print_sample(index, len(samples), entry)
    summary = summarize(receipts, synthetic_dispatcher(reader, os.path.join(args.out, 'synthetic')))
    for key, counts in summary['controls'].items():
        if counts.get('neverReachedByCorpus'):
            print('control %s: %s' % (key, run_gate1a.control_status(counts)), flush=True)
            print('    ' + run_gate1a.synthetic_exercise_line(counts), flush=True)
    tools = tool_versions()
    tools['validator'] = {'path': validator, 'banner': None, 'located': located, 'sha256': None}
    try:
        tools['validator']['banner'] = run_gate1a.validator_banner(validator)
    except (OSError, subprocess.SubprocessError) as failure:
        tools['validator']['bannerError'] = str(failure)
    try:
        tools['validator']['sha256'] = sha256_file(validator)
    except OSError as failure:
        tools['validator']['sha256Error'] = str(failure)
    try:
        tools['oracle'] = oracle_identity()
    except OSError as failure:
        tools['oracle'] = {'error': str(failure)}
    receipt = {
        'schema': RECEIPT_SCHEMA,
        'acceptance': {'scope': 'source-package-and-target-glb', 'finalExportAccepted': False,
                       'savedBlenderVerification': 'required-separate-reopened-file-receipt'},
        'gate': {'gate': 2, 'contract': target_scope.CONTRACT, 'reader': reader.READER, 'hops': list(GATE2_HOPS), 'context': context.describe()},
        'started': started,
        'finished': datetime.datetime.now(datetime.timezone.utc).isoformat(),
        'manifest': {'path': os.path.abspath(args.manifest), 'sha256': sha256_file(args.manifest), 'samples': len(samples),
                     'samplesInManifest': len(all_samples), 'limit': args.limit, 'filter': args.filter,
                     'subset': len(samples) != len(all_samples)},
        'tools': tools,
        'summary': summary,
        'samples': receipts,
    }
    write_json(os.path.join(args.out, 'receipt.json'), receipt)
    with open(os.path.join(args.out, 'receipt.md'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(markdown(receipt, reader.RECEIPT_TITLE))
    print('receipt: %s' % os.path.join(args.out, 'receipt.json'))
    return 0 if summary['allPassed'] else 1

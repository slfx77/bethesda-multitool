# SPDX-License-Identifier: 0BSD
"""Hop G2: the cut-1c gate scope (plan section 8, row 11; the SA3 ruling), the source point domains (SA6) and the
reader selection.

The Dropped rows both writers report are enumerated against ``g2_scope.json``: a Dropped row passes only when (1) the
item's source format is an XnGine one, (2) its reason code is one the table allows, (3) its feature id and target kind
are the ones that reason belongs to, (4) its scope rule holds on THIS item's dump (``primitive-has-faces``: the target
primitive carries Faces; ``primitive-has-point-indices``: it carries PointIndices; ``primitive-attribute-named``: the
attribute the feature id names exists, is ``xngine.uv16`` or ``xngine.plane`` and is not the primary color;
``document-has-native-states``: the document carries native rows; ``palette-index-in-range``: the palette exists) and
(5) every reader-evidence hop the table names for the format (A6/A7, A3x, A2, A4x) PASSED with a valid oracle on the
same sample. Any other Dropped row fails, an allowed reason on another format fails, and every Dropped row stays listed
in the receipt with its verdict: nothing is exempted wholesale. The GLB rows are ``mesh fidelity --format glb --json``'s
(hop B checks they equal the GLB's carrier); the Blender rows are the ones the package manifest carries.

Point domains (SA6): every primitive of the mesh carries one non-empty ``sourceDomainId``, built from the mesh's point
list identity and nothing else: ``xngine.points:<container kind>:<container file>#<directory index>:<entry name>@<point
list offset>`` for an archive entry, ``xngine.points:<source>:<path>@<offset>`` for a loose file (the source id is the
run's, so only the path and offset are pinned), the offset being the header's point list (a ``.3DC``'s frame-0 point
block). Across samples (``cross_sample``), two occurrences whose payloads are byte-equal must still get distinct ids.

``mesh info`` (SA6): the ``vertices`` it prints equal the source point count (one domain counted once, not once per
texture-key primitive).

Controls: an injected Dropped row with a foreign reason; the item's rows with a Faces-Dropped row on an item of another
source format (``bmt.nif``); one primitive's id replaced by a size-derived id; the info vertex count replaced by the
per-primitive sum (the pre-SA6 rule: 240 for 44005's 48 points); and, at gate level, ids derived from the payload alone,
which collide on a byte-equal pair.
"""

import copy
import os
import traceback

import gate1c_common as common
from gate1a_common import HopResult, Mismatch, OracleError

SCOPE_PATH = os.path.join(common.HERE, 'g2_scope.json')
CONTROL_FOREIGN = 'a Dropped row with a reason outside the enumeration injected into a copy of the GLB rows'
CONTROL_NIF = 'a Faces-Dropped row on an item of another source format (bmt.nif) in a copy'
CONTROL_DOMAIN = "one primitive's point domain replaced by a size-derived id in a copy of the dump"
CONTROL_VERTICES = 'mesh info vertices replaced by the per-primitive sum in a copy'
CONTROL_CROSS = 'point domains derived from the payload alone, which collide on a byte-equal pair'
CONTROL_ORDER = (CONTROL_FOREIGN, CONTROL_NIF, CONTROL_DOMAIN, CONTROL_VERTICES)
CHECK_GLB = 'G2: every GLB writer Dropped row is an enumerated XnGine reason in scope with its evidence passed'
CHECK_BLEND = 'G2: every Blender writer Dropped row is an enumerated XnGine reason in scope with its evidence passed'
CHECK_DOMAIN = 'source point domain: one id per mesh, named by the point list identity'
CHECK_VERTICES = 'mesh info vertices equal the source point count'
CHECK_FORMAT = 'reader selection: the inspection JSON names the expected format'
FOREIGN_REASON = 'geometry.source-purpose-omitted'


def load_scope(path=SCOPE_PATH):
    scope = common.load_json(path)
    if scope.get('schema') != 'gate1c-g2-scope/1':
        raise OracleError('g2_scope.json schema %r' % scope.get('schema'))
    return scope


def glb_rows(fidelity_path):
    document = common.load_json(fidelity_path)
    for writer in document.get('writers') or []:
        if writer.get('format') == 'glb':
            if writer.get('failure'):
                raise OracleError('the glb writer failed in the fidelity JSON: %s' % writer['failure'])
            return list(((writer.get('fidelity') or {}).get('rows')) or [])
    raise OracleError('the fidelity JSON has no glb writer entry')


def blend_rows(package_path):
    import package_reader
    package = package_reader.Package(package_path)
    try:
        return list(package.manifest.get('fidelity') or [])
    finally:
        package.close()


def primitive_at(xdump, target):
    meshes = xdump.meshes
    mesh, primitive = target.get('index'), target.get('primitiveIndex')
    if mesh is None or primitive is None or not (0 <= mesh < len(meshes)) or not (0 <= primitive < len(meshes[mesh]['primitives'])):
        return None
    return meshes[mesh]['primitives'][primitive]


def scope_holds(rule, row, xdump):
    """(holds, why) for one rule's scope on this item's dump."""
    target = row.get('target') or {}
    scope = rule['scope']
    if scope in ('primitive-has-faces', 'primitive-has-point-indices', 'primitive-attribute-named'):
        prim = primitive_at(xdump, target)
        if prim is None:
            return False, 'the target names no primitive of the dump'
        if scope == 'primitive-has-faces':
            return prim.faces is not None, 'the primitive carries no Faces'
        if scope == 'primitive-has-point-indices':
            return prim.point_indices is not None, 'the primitive carries no PointIndices'
        suffix = row.get('featureId', '')[len(rule['featureIdPrefix']):]
        if not suffix.isdigit() or int(suffix) >= len(prim.attributes):
            return False, 'the feature id names no attribute of the primitive'
        ordinal = int(suffix)
        if prim.attributes[ordinal]['name'] not in rule['attributeNames']:
            return False, 'attribute %d is %r, not one the table allows' % (ordinal, prim.attributes[ordinal]['name'])
        if prim.primary_color_attribute_index == ordinal:
            return False, 'attribute %d is the primary color' % ordinal
        return True, None
    if scope == 'document-has-native-states':
        return bool(xdump.native), 'the document carries no native row'
    if scope == 'palette-index-in-range':
        index = target.get('index')
        return index is not None and 0 <= index < len(xdump.palettes), 'the target names no palette of the dump'
    return False, 'unknown scope rule %r' % scope


def judge(rows, xdump, scope, evidence):
    """Every Dropped row with its verdict: a list of dicts (target, featureId, reasonCode, allowed, why, rule evidence)."""
    verdicts = []
    rules = scope['allowed']
    for row in rows:
        if row.get('outcome') != 'Dropped':
            continue
        verdict = {'target': row.get('target'), 'featureId': row.get('featureId'), 'reasonCode': row.get('reasonCode'),
                   'allowed': False, 'why': None, 'evidence': None}
        verdicts.append(verdict)
        if xdump.source_format not in scope['sourceFormats']:
            verdict['why'] = 'source format %r is not an XnGine format; the G2 scope exempts nothing there' % xdump.source_format
            continue
        rule = next((r for r in rules if r['reasonCode'] == row.get('reasonCode')), None)
        if rule is None:
            verdict['why'] = 'reason %r is not in the enumeration' % row.get('reasonCode')
            continue
        feature = row.get('featureId') or ''
        feature_ok = feature == rule.get('featureId') if 'featureId' in rule else feature.startswith(rule['featureIdPrefix'])
        if not feature_ok or (row.get('target') or {}).get('kind') != rule['targetKind']:
            verdict['why'] = 'feature %r on a %r target is not the scope of %s' % (feature, (row.get('target') or {}).get('kind'), rule['reasonCode'])
            continue
        holds, why = scope_holds(rule, row, xdump)
        if not holds:
            verdict['why'] = why
            continue
        needed = rule['evidence'].get(xdump.source_format) or []
        status = {hop: evidence.get(hop) for hop in needed}
        verdict['evidence'] = status
        failed = [hop for hop, state in status.items() if state != 'passed']
        if failed:
            verdict['why'] = 'the reader evidence %s did not pass (%s)' % (', '.join(failed), ', '.join('%s %s' % (h, status[h]) for h in failed))
            continue
        verdict['allowed'] = True
    return verdicts


def record_judgement(result, name, verdicts):
    check = result.check(name)
    check.data['dropped'] = verdicts
    refused = [v for v in verdicts if not v['allowed']]
    if refused:
        first = refused[0]
        check.fail(Mismatch(first['featureId'] or '?', 'dropped', '%s on %r: %s' % (first['reasonCode'], first['target'], first['why'])))
    else:
        check.ok('%d Dropped row(s), every one enumerated, in scope and backed by passed evidence' % len(verdicts))
    return refused


def point_list_offset(oracle):
    if oracle.is_stack:
        return oracle.stack_probe()['table'][0][0]
    return oracle.static_probe()['header']['point_list_offset']


def expected_domain(sample, oracle):
    """(exact id or None, suffix) the reader must declare for this sample's mesh (see the module docstring)."""
    offset = point_list_offset(oracle)
    kind = sample.get('containerKind')
    if kind in common.CONTAINER_KIND_NAMES:
        return 'xngine.points:%s:%s#%d:%s@%d' % (common.CONTAINER_KIND_NAMES[kind], os.path.basename(sample['source']),
                                                 int(sample['index']), sample['entry'], offset), None
    return None, ':%s@%d' % (os.path.basename(sample.get('source') or sample.get('entry') or ''), offset)


def domain_findings(xdump, sample, oracle):
    findings = []
    ids = []
    for prim in xdump.primitives():
        domain = (prim.raw.get('pointIndices') or {}).get('sourceDomainId')
        if not domain:
            findings.append('primitive %s carries no sourceDomainId' % prim.name)
        ids.append(domain)
    if len(set(ids)) > 1:
        findings.append('the mesh carries %d distinct point domains: %r' % (len(set(ids)), sorted(set(i or '' for i in ids))[:3]))
    exact, suffix = expected_domain(sample, oracle)
    for domain in set(ids):
        if not domain:
            continue
        if exact is not None and domain != exact:
            findings.append('point domain %r, the point list identity is %r' % (domain, exact))
        if exact is None and (not domain.startswith('xngine.points:') or not domain.upper().endswith(suffix.upper())):
            findings.append('point domain %r does not name the loose file and point list offset (%s)' % (domain, suffix))
    return findings, (ids[0] if ids else None)


def vertex_findings(info, oracle):
    if info is None:
        return ['no mesh info JSON']
    expected = oracle.stack_probe()['point_count'] if oracle.is_stack else oracle.static_probe()['header']['point_count']
    if info.get('vertices') != expected:
        return ['mesh info prints %r vertices, the source point count is %d' % (info.get('vertices'), expected)]
    return []


def format_findings(info, fidelity, oracle):
    expected = common.STACK_FORMAT if oracle.is_stack else common.XNGINE_FORMAT
    findings = []
    for label, document in (('mesh info', info), ('mesh fidelity', fidelity)):
        if document is None:
            findings.append('no %s JSON' % label)
        elif document.get('format') != expected or document.get('status') != 'Completed':
            findings.append('%s: format %r, status %r, expected %s Completed' % (label, document.get('format'), document.get('status'), expected))
    return findings


def run(sample, oracle, evidence, scope=None, work_dir=None):
    """Hop G2 over one sample; ``evidence`` maps a hop name to 'passed', 'failed', 'invalid' or 'absent'."""
    result = HopResult('G2', sample['id'])
    try:
        scope = scope or load_scope()
        if not sample.get('dump'):
            result.check(CHECK_GLB).skip('no dump artifact')
            return result
        xdump = common.XDump(sample['dump'])
        glb = glb_rows(sample['fidelity']) if sample.get('fidelity') else None
        blend = blend_rows(sample['package']) if sample.get('package') else None
        verdicts_glb = judge(glb, xdump, scope, evidence) if glb is not None else None
        verdicts_blend = judge(blend, xdump, scope, evidence) if blend is not None else None
        if verdicts_glb is None:
            result.check(CHECK_GLB).skip('no fidelity JSON')
        else:
            record_judgement(result, CHECK_GLB, verdicts_glb)
        if verdicts_blend is None:
            result.check(CHECK_BLEND).skip('no package')
        else:
            record_judgement(result, CHECK_BLEND, verdicts_blend)
        findings, domain = domain_findings(xdump, sample, oracle)
        record(result, CHECK_DOMAIN, findings, 'pointIndices', domain).data['sourceDomainId'] = domain
        info = common.load_json(sample['info']) if sample.get('info') else None
        fidelity = common.load_json(sample['fidelity']) if sample.get('fidelity') else None
        record(result, CHECK_VERTICES, vertex_findings(info, oracle), 'vertices', info and '%s' % info.get('vertices'))
        record(result, CHECK_FORMAT, format_findings(info, fidelity, oracle), 'format', info and info.get('format'))
        result.controls += controls(sample, oracle, xdump, glb, scope, evidence, verdicts_glb, info)
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result


def record(result, name, findings, where, detail):
    """One check failing with its first finding, else passing with ``detail``; returns the check."""
    return common.verdict(result.check(name), findings, where, detail)


def controls(sample, oracle, xdump, glb, scope, evidence, verdicts_glb, info):
    out = []
    control = {'name': CONTROL_FOREIGN, 'detected': None, 'detail': None, 'firstMismatch': None}
    if glb is None:
        control['detail'] = 'not applicable: no GLB rows'
    elif any(not v['allowed'] for v in verdicts_glb):
        control['detected'] = False
        control['detail'] = 'the pristine GLB rows already fail the scope, so the injection cannot be judged'
    else:
        doctored = glb + [{'target': {'kind': 'Primitive', 'index': 0, 'primitiveIndex': 0}, 'featureId': 'geometry/source-purpose',
                           'outcome': 'Dropped', 'reasonCode': FOREIGN_REASON, 'description': 'injected by the control'}]
        refused = [v for v in judge(doctored, xdump, scope, evidence) if not v['allowed']]
        control['detected'] = any(v['reasonCode'] == FOREIGN_REASON for v in refused)
        control['detail'] = '%s injected on primitive (0, 0): %s' % (FOREIGN_REASON, refused[0]['why'] if refused else 'NOT detected')
    out.append(control)
    control = {'name': CONTROL_NIF, 'detected': None, 'detail': None, 'firstMismatch': None}
    if glb is None:
        control['detail'] = 'not applicable: no GLB rows'
    else:
        nif = copy.copy(xdump)
        nif.source_format = 'bmt.nif'
        faces = [r for r in glb if r.get('reasonCode') == 'geometry.source-polygon-topology-omitted']
        doctored = list(glb) if faces else glb + [{'target': {'kind': 'Primitive', 'index': 0, 'primitiveIndex': 0},
                                                   'featureId': 'geometry/source-faces', 'outcome': 'Dropped',
                                                   'reasonCode': 'geometry.source-polygon-topology-omitted'}]
        refused = [v for v in judge(doctored, nif, scope, evidence) if not v['allowed'] and v['featureId'] == 'geometry/source-faces']
        control['detected'] = bool(refused)
        control['detail'] = 'the Faces-Dropped row on a bmt.nif item: %s' % (refused[0]['why'] if refused else 'NOT detected')
    out.append(control)
    control = {'name': CONTROL_DOMAIN, 'detected': None, 'detail': None, 'firstMismatch': None}
    pristine, _ = domain_findings(xdump, sample, oracle)
    if pristine:
        control['detected'] = False
        control['detail'] = 'the pristine point domains already fail, so the replacement cannot be judged'
    else:
        envelope = common.load_json(sample['dump'])
        meshes = envelope['document']['meshes']
        primitive = meshes[0]['primitives'][-1]
        primitive['pointIndices']['sourceDomainId'] = 'xngine.points:size:%d' % primitive['pointIndices']['pointCount']
        doctored = common.XDump(envelope=envelope)
        found, _ = domain_findings(doctored, sample, oracle)
        control['detected'] = bool(found)
        control['detail'] = 'the last primitive renamed %r: %s' % (primitive['pointIndices']['sourceDomainId'], found[0] if found else 'NOT detected')
    out.append(control)
    control = {'name': CONTROL_VERTICES, 'detected': None, 'detail': None, 'firstMismatch': None}
    primitives = xdump.primitives()
    if info is None:
        control['detail'] = 'not applicable: no mesh info JSON'
    elif len(primitives) < 2:
        control['detail'] = 'not applicable: one primitive, so the per-primitive sum equals the point count'
    elif vertex_findings(info, oracle):
        control['detected'] = False
        control['detail'] = 'the pristine vertex count already fails, so the replacement cannot be judged'
    else:
        doctored = dict(info, vertices=sum(int(p.point_indices['pointCount']) for p in primitives))
        found = vertex_findings(doctored, oracle)
        control['detected'] = bool(found)
        control['detail'] = 'vertices %d -> %d (%d primitives): %s' % (info['vertices'], doctored['vertices'], len(primitives),
                                                                     found[0] if found else 'NOT detected')
    out.append(control)
    return out


def collisions(domains):
    """Pairs of occurrences with byte-equal payloads that share one point domain, over {sample id: (payload sha256,
    domain id)}; returns (findings, pairs examined)."""
    by_payload = {}
    for sample_id, (digest, domain) in domains.items():
        if digest and domain:
            by_payload.setdefault(digest, []).append((sample_id, domain))
    pairs = 0
    findings = []
    for members in by_payload.values():
        for i in range(len(members)):
            for j in range(i + 1, len(members)):
                pairs += 1
                if members[i][1] == members[j][1]:
                    findings.append('%s and %s (byte-equal payloads) share the point domain %r' % (members[i][0], members[j][0], members[i][1]))
    return findings, pairs


def cross_sample(domains):
    """The gate-level domain check over {sample id: (payload sha256, domain id)}: occurrences whose payloads are
    byte-equal must have distinct ids. Returns (findings, pairs examined, the control dict): the control derives every
    id from the payload alone (what a size- or content-derived id would do) and must see the collision."""
    findings, pairs = collisions(domains)
    control = {'name': CONTROL_CROSS, 'detected': None, 'detail': None}
    if pairs == 0:
        control['detail'] = 'not applicable: no byte-equal pair among the produced samples'
    elif findings:
        control['detected'] = False
        control['detail'] = 'the pristine ids already collide, so the control cannot be judged'
    else:
        doctored = {sample_id: (digest, 'xngine.points:content:%s' % digest) for sample_id, (digest, _) in domains.items()}
        found, _ = collisions(doctored)
        control['detected'] = bool(found)
        control['detail'] = 'ids derived from the payload alone: %s' % (found[0] if found else 'NOT detected')
    return findings, pairs, control


def cross_sample_synthetic():
    """The gate-level control exercised on two hand-built occurrences of one payload (when no corpus pair exists): the
    container-derived ids differ; ids derived from the payload alone collide and must be reported."""
    domains = {'synthetic #1': ('aa', 'xngine.points:NumberedXnGineBsa:ARCH3D.BSA#1:5090@64'),
               'synthetic #2': ('aa', 'xngine.points:NumberedXnGineBsa:ARCH3D.BSA#2:5090@64')}
    findings, pairs, control = cross_sample(domains)
    pristine_passed = not findings and pairs == 1
    return {'detected': bool(control.get('detected')) and pristine_passed, 'verdict': control.get('detected'),
            'pristinePassed': pristine_passed, 'detail': control.get('detail'), 'expectedMismatchWhere': 'point domains',
            'artifactSha256': {}, 'pristineChecks': [{'name': 'distinct ids on the pristine pair', 'status': 'pass' if pristine_passed else 'fail'}]}

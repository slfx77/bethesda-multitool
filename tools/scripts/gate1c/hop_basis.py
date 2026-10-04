# SPDX-License-Identifier: 0BSD
"""Hop basis: the synthetic Y-DOWN record (``gate1c_synthetic.basis_record``) through the reader and both writers.

XnGine stores Y down. The record is a square pyramid whose apex sits at native Y = -2048, UP in the game, pushed toward
+X, with every face stored so its native Newell normal points outward (as retail planes are). The reader declares up +Y,
forward +Z, right-handed and normalized (plan section 6.4: it negated Y and reversed every face's corners), so:

1. the dump declares that basis, and in the dump's own positions the apex is the highest vertex, at +X;
2. the GLB, in WORLD space (every node transform from the scene roots applied, the writer's unit scale included), puts
   the apex highest and at +X, and every triangle is counter-clockwise seen from outside (its (b - a) x (c - a) normal
   points away from the mesh centroid), which is glTF's front face;
3. the Blender package's position streams do the same in source units under the same index streams, and its manifest
   declares the reader's basis (the importer's +90 degree turn about X is Blender's, applied on the root).

Control: the reader's negation omitted, in a copy of the GLB (every POSITION y negated back): the apex then lies lowest
and every triangle faces inward, so check 2 must fail on the copy.
"""

import json
import os
import struct
import traceback

import numpy as np

import gate1c_common as common
from gate1a_common import HopResult, OracleError

CONTROL_NEGATION = "the reader's Y negation omitted in a copy of the GLB"
CONTROL_ORDER = (CONTROL_NEGATION,)
CHECK_DUMP = 'basis: the dump declares up +Y, forward +Z, right-handed, normalized; its apex is highest and at +X'
CHECK_GLB = 'basis: the GLB in world space puts the apex highest and at +X, every triangle counter-clockwise from outside'
CHECK_PACKAGE = 'basis: the package declares the basis and its streams put the apex highest, every triangle outward'


def geometry_findings(meshes, label):
    """``meshes``: a list of (positions (n, 3) float64, triangle index list). The apex test and the winding test."""
    findings = []
    positions = np.concatenate([m[0] for m in meshes]) if meshes else np.zeros((0, 3))
    if len(positions) == 0:
        return ['%s: no vertex' % label]
    centroid = positions.mean(axis=0)
    top = positions[np.argmax(positions[:, 1])]
    bottom_y = positions[:, 1].min()
    extent = positions.max(axis=0) - positions.min(axis=0)
    if not top[1] > bottom_y or not top[0] > 0.1 * extent[0] or abs(top[2]) > 1e-6 * max(1.0, extent[2]):
        findings.append('%s: the highest vertex is %r (y range %r..%r); the apex must be highest and at +X, z 0' % (
            label, top.tolist(), float(bottom_y), float(top[1])))
    inward = 0
    triangles = 0
    for points, indices in meshes:
        for t in range(0, len(indices) - 2, 3):
            a, b, c = (points[i] for i in indices[t:t + 3])
            normal = np.cross(b - a, c - a)
            if not np.any(normal):
                continue
            triangles += 1
            if np.dot(normal, (a + b + c) / 3.0 - centroid) <= 0:
                inward += 1
    if triangles == 0:
        findings.append('%s: no triangle with area' % label)
    elif inward:
        findings.append('%s: %d of %d triangles face inward (clockwise seen from outside)' % (label, inward, triangles))
    return findings


def dump_meshes(xdump):
    return [(np.asarray(p.positions, dtype=np.float64), [int(i) for i in p.indices]) for p in xdump.primitives()]


def glb_world_meshes(glb):
    """Every mesh primitive's POSITION in world space and its indices, walking the default scene's node tree."""
    out = []

    def matrix(index):
        return np.array(glb.node_matrix(index), dtype=np.float64).reshape(4, 4).T

    def walk(index, parent):
        world = parent @ matrix(index)
        node = glb.json['nodes'][index]
        if 'mesh' in node:
            for primitive in glb.json['meshes'][node['mesh']]['primitives']:
                points = glb.accessor(primitive['attributes']['POSITION']).astype(np.float64)
                points = (np.c_[points, np.ones(len(points))] @ world.T)[:, :3]
                indices = [int(i) for i in glb.accessor(primitive['indices']).reshape(-1)] if 'indices' in primitive else list(range(len(points)))
                out.append((points, indices))
        for child in node.get('children', []):
            walk(child, world)

    for root in glb.scene_roots():
        walk(root, np.eye(4))
    return out


def package_meshes(package):
    out = []
    for _, _, _, primitive in package.primitives():
        positions = package.stream(primitive['position']).astype(np.float64)
        indices = [int(i) for i in package.stream(primitive['indices']).reshape(-1)]
        out.append((positions, indices))
    return out


def declared_basis_findings(basis, label):
    basis = basis or {}
    if [float(v) for v in basis.get('up') or []] != [0.0, 1.0, 0.0] or [float(v) for v in basis.get('forward') or []] != [0.0, 0.0, 1.0] \
            or basis.get('handedness') != 'RightHanded' or basis.get('normalizedByReader') is not True:
        return ['%s basis %r, expected up +Y, forward +Z, RightHanded, normalized by the reader' % (
            label, {k: basis.get(k) for k in ('up', 'forward', 'handedness', 'normalizedByReader')})]
    return []


def negate_glb_y(glb_bytes):
    """A copy of the GLB with every POSITION accessor's y negated in the BIN chunk (the reader's negation undone)."""
    import hop_b
    from glb_reader import Glb
    glb = Glb(glb_bytes)
    data = bytearray(glb.bin)
    for mesh in glb.json.get('meshes', []):
        for primitive in mesh['primitives']:
            accessor = glb.json['accessors'][primitive['attributes']['POSITION']]
            view = glb.json['bufferViews'][accessor['bufferView']]
            stride = view.get('byteStride') or 12
            start = view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
            for i in range(accessor['count']):
                at = start + i * stride + 4
                struct.pack_into('<f', data, at, -struct.unpack_from('<f', data, at)[0])
    document = json.loads(glb.json_bytes.decode('utf-8'))
    return hop_b.rebuild_glb(document, bytes(data))


def run(sample, work_dir=None):
    from glb_reader import Glb
    import package_reader
    result = HopResult('basis', sample['id'])
    try:
        if not sample.get('dump'):
            result.check(CHECK_DUMP).skip('no dump artifact')
            return result
        xdump = common.XDump(sample['dump'])
        findings = declared_basis_findings(xdump.document.get('sourceBasis'), 'dump') + geometry_findings(dump_meshes(xdump), 'dump')
        common.verdict(result.check(CHECK_DUMP), findings, 'dump')
        glb_bytes = None
        if sample.get('glb'):
            with open(sample['glb'], 'rb') as handle:
                glb_bytes = handle.read()
            common.verdict(result.check(CHECK_GLB), geometry_findings(glb_world_meshes(Glb(glb_bytes)), 'GLB'), 'GLB')
        else:
            result.check(CHECK_GLB).skip('no GLB artifact')
        if sample.get('package'):
            package = package_reader.Package(sample['package'])
            findings = declared_basis_findings(package.manifest.get('basis'), 'package') + geometry_findings(package_meshes(package), 'package')
            root = package.manifest.get('root')
            package.close()
            common.verdict(result.check(CHECK_PACKAGE), findings, 'package').data['root'] = root
        else:
            result.check(CHECK_PACKAGE).skip('no package artifact')
        control = {'name': CONTROL_NEGATION, 'detected': None, 'detail': None, 'firstMismatch': None}
        pristine = next(c for c in result.checks if c.name == CHECK_GLB)
        if glb_bytes is None:
            control['detail'] = 'not applicable: no GLB'
        elif pristine.passed is not True:
            control['detected'] = False
            control['detail'] = 'the pristine GLB check already fails, so the omission cannot be judged'
        else:
            mutated = negate_glb_y(glb_bytes)
            if work_dir:
                os.makedirs(work_dir, exist_ok=True)
                with open(os.path.join(work_dir, 'control-y-not-negated.glb'), 'wb') as handle:
                    handle.write(mutated)
            found = geometry_findings(glb_world_meshes(Glb(mutated)), 'GLB')
            control['detected'] = bool(found)
            control['detail'] = 'every POSITION y negated back: %s' % (found[0] if found else 'NOT detected')
            control['firstMismatch'] = {'where': 'GLB', 'kind': 'value', 'detail': found[0]} if found else None
        result.controls.append(control)
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result

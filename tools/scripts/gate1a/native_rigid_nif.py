# SPDX-License-Identifier: 0BSD
"""The NIF side of the native rigid oracle: the source bytes, read again and SHA-256 checked, walked by the independent
probe (``tools/scripts/nif_feature_probe.py``, hand-transcribed from nif.xml, which imports nothing from BMT), and the
document's node identities verified against that walk.

What is taken from the probe: every block's type, offset and size (from the header's Block Size array at 20.2.0.7;
measured at 20.0.0.4), and per NiAVObject its name, flags, translation, Matrix33 and scale exactly as stored (raw
float32 values, file order ``R[r][c] = file[3r + c]``), its children, collision object and, for geometry, its data and
skin-instance links; per NiSkinInstance its data, skeleton root and bone list; per NiSkinData its overall transform
and every bone's transform. The vertex and normal arrays are read by this module from the NiGeometryData prefix
(nif.xml NiGeometryData at 20.2.0.7: Group ID i32, Num Vertices u16, Keep Flags u8, Compress Flags u8, Has Vertices
u8, Vertices, BS Data Flags u16, Has Normals u8, Normals), at the offset the probe's size-table walk found, and the
counts are cross-checked against the probe's own parse of the same block.

The document is the reader's; only its claimed correspondence is used, and it is verified, never trusted: each
``bmt.nif.block`` native state names a block index and the document nodes that are its occurrences. Each claim must
agree with the walk on the block's type, offset and name, every document parent edge must be a child edge of the
walked file, every document root must be a footer root, and no document node may be claimed twice. A node whose
claim fails is reported, and nothing composed through it is proved.
"""

import hashlib
import os
import struct
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPTS = os.path.dirname(HERE)
if SCRIPTS not in sys.path:
    sys.path.insert(0, SCRIPTS)

import gate1a_resolve  # noqa: E402
import nif_feature_probe as probe  # noqa: E402
from gate1a_common import OracleError, json_loads  # noqa: E402
from native_rigid import Xf  # noqa: E402

SCOPE = 'cut2'
NULL_REF = probe.NULL_REF
GEOMETRY_DATA_TYPES = ('NiTriShapeData', 'NiTriStripsData')
SKIN_INSTANCE_TYPES = ('NiSkinInstance', 'BSDismemberSkinInstance')
BLEND_COLLISION_TYPES = ('bhkBlendCollisionObject',)
FLAG_WORLD_IS_PARENT = 0x200  # RE-29 answer 3: FNV and FO3 copy the parent's world and ignore the local
FO3_FNV_VERSION = 0x14020007  # 20.2.0.7; Oblivion's 20.0.0.4/20.0.0.5 UpdateWorldData has no 0x200 branch (RE-29 Q2b)


def read_source_bytes(sample):
    """(bytes, label): the sample's source entry read again from its container (``source`` a .bsa, a loose
    directory or a file) and checked against the manifest's SHA-256 pin. Raises OracleError when no candidate
    reproduces the pin."""
    source, entry, pin = sample.get('source'), sample.get('entry'), sample.get('sha256')
    if not source or not pin:
        raise OracleError('the sample names no source container or SHA-256 pin')
    if os.path.isfile(source) and not source.lower().endswith('.bsa'):
        with open(source, 'rb') as stream:
            data = stream.read()
        if hashlib.sha256(data).hexdigest() != pin:
            raise OracleError('the loose source %s does not reproduce the pinned SHA-256' % source)
        return data, source
    if not entry:
        raise OracleError('the sample names a container but no entry')
    candidates = [entry]
    if not entry.replace('\\', '/').lower().startswith('meshes/'):
        candidates.append(gate1a_resolve.data_relative(entry))
    archives = gate1a_resolve.Archives()
    tried = []
    try:
        for candidate in candidates:
            data, container, _kind, _exe = gate1a_resolve.read_candidate(archives, source, candidate)
            if data is None:
                tried.append(str(container))
                continue
            if hashlib.sha256(data).hexdigest() != pin:
                tried.append('SHA-256 mismatch: %s :: %s' % (source, candidate))
                continue
            return data, '%s :: %s' % (source, candidate)
    finally:
        archives.close()
    raise OracleError('no candidate reproduces the pinned source bytes: %s' % '; '.join(tried))


class NifScene:
    """The probe's walk of one file, with the footer roots, parents and the per-block values the oracle needs."""

    def __init__(self, data):
        try:
            self._parse(data)
        except (struct.error, IndexError, KeyError, ValueError) as failure:
            raise OracleError('the source bytes do not walk: %s: %s' % (type(failure).__name__, failure)) from None

    def _parse(self, data):
        try:
            header = probe.parse_header(data, scope=SCOPE)
        except probe.Decline as decline:
            raise OracleError('the independent probe declines this file: %s' % decline) from None
        blocks, errors = probe.walk(data, header, scope=SCOPE)
        if errors:
            raise OracleError('the independent walk reports %d error(s): %s' % (len(errors), '; '.join(errors[:3])))
        self.data = data
        self.header = header
        self.key = probe.key_string(header)
        self.big_endian = bool(header['bigEndian'])
        self.endian = '>' if self.big_endian else '<'
        self.blocks = blocks
        last = blocks[-1] if blocks else None
        position = (last['offset'] + last['size']) if last else header['dataStart']
        count = struct.unpack_from(self.endian + 'I', data, position)[0]
        raw_roots = struct.unpack_from(self.endian + 'I' * count, data, position + 4)
        self.roots = [r for r in raw_roots if r != NULL_REF]
        self.av = {b['i']: b for b in blocks if b.get('parsed') and 'translation' in b and 'rotation' in b}
        self.parents = {}
        for index, block in self.av.items():
            for child in block.get('children') or []:
                if child is not None and child >= 0:
                    self.parents.setdefault(child, []).append(index)

    def local(self, index):
        block = self.av[index]
        return Xf(np.asarray(block['rotation'], dtype=np.float32).reshape(3, 3), block['translation'], block['scale'])

    def flags(self, index):
        return int(self.av[index].get('flags') or 0)

    def collision_type(self, index):
        ref = self.av[index].get('collision')
        if ref is None or ref < 0:
            return None
        return self.blocks[ref]['type']

    def geometry_arrays(self, data_index):
        """(vertices float32 (n, 3) or None, normals float32 (n, 3) or None, n) read from a NiTriShapeData or
        NiTriStripsData block's prefix, cross-checked against the probe's parse. None when the block is not one."""
        block = self.blocks[data_index]
        if block['type'] not in GEOMETRY_DATA_TYPES or not block.get('parsed'):
            return None
        e = self.endian
        position = block['offset'] + 4
        count = struct.unpack_from(e + 'H', self.data, position)[0]
        position += 4
        has_vertices = self.data[position]
        position += 1
        if count != block.get('numVertices') or has_vertices != block.get('hasVertices'):
            raise OracleError('block %d: the prefix read (%d vertices, has %d) disagrees with the probe (%r, %r)'
                              % (data_index, count, has_vertices, block.get('numVertices'), block.get('hasVertices')))
        vertices = None
        if has_vertices:
            vertices = np.frombuffer(self.data, dtype=np.dtype(e + 'f4'), count=3 * count, offset=position).reshape(count, 3).astype(np.float32)
            position += 12 * count
        position += 2
        has_normals = self.data[position]
        position += 1
        if has_normals != block.get('hasNormals'):
            raise OracleError('block %d: the normal flag read (%d) disagrees with the probe (%r)' % (data_index, has_normals, block.get('hasNormals')))
        normals = None
        if has_normals:
            normals = np.frombuffer(self.data, dtype=np.dtype(e + 'f4'), count=3 * count, offset=position).reshape(count, 3).astype(np.float32)
        return vertices, normals, count

    def skin(self, instance_index):
        """The skin instance's data link, skeleton root, bones and NiSkinData transforms, or None."""
        instance = self.blocks[instance_index]
        if instance['type'] not in SKIN_INSTANCE_TYPES or not instance.get('parsed'):
            return None
        data_index = instance.get('data')
        if data_index is None or data_index < 0 or self.blocks[data_index]['type'] != 'NiSkinData':
            return None
        skin_data = self.blocks[data_index]
        overall = skin_data['skinTransform']
        bones = [Xf(np.asarray(b['rotation'], dtype=np.float32).reshape(3, 3), b['translation'], b['scale'])
                 for b in skin_data['bones']]
        return {'instance': instance_index, 'data': data_index, 'skeletonRoot': instance.get('skeletonRoot'),
                'bones': list(instance.get('bones') or []),
                'overall': Xf(np.asarray(overall['rotation'], dtype=np.float32).reshape(3, 3), overall['translation'], overall['scale']),
                'boneTransforms': bones}


def native_payloads(document, kind):
    for state in document.get('nativeStates') or []:
        if state.get('kind') == kind:
            yield state.get('target') or {}, json_loads(state['payloadJson'])


class Correspondence:
    """The verified document-node-to-block claims. ``block[node]`` holds a verified claim; ``problems`` lists every
    claim that failed (node index or None, text)."""

    def __init__(self, document, scene):
        self.block = {}
        self.problems = []
        nodes = document.get('nodes') or []
        self.parents = [-1] * len(nodes)
        for parent, node in enumerate(nodes):
            for child in node.get('children') or []:
                self.parents[child] = parent
        claims = {}
        for _target, payload in native_payloads(document, 'bmt.nif.block'):
            node = payload.get('node')
            if not node:
                continue
            index = payload.get('index')
            if index not in scene.av:
                self.problems.append((None, 'block %r is claimed as a node but the walk has no NiAVObject there' % index))
                continue
            walked = scene.blocks[index]
            if payload.get('type') != walked['type'] or payload.get('offset') != walked['offset']:
                self.problems.append((None, 'block %d: claimed %r at %r, walked %r at %r' % (
                    index, payload.get('type'), payload.get('offset'), walked['type'], walked['offset'])))
                continue
            claimed_name = (payload.get('name') or {}).get('text') if isinstance(payload.get('name'), dict) else None
            if claimed_name is not None and walked.get('name') is not None and claimed_name != walked.get('name'):
                self.problems.append((None, 'block %d: claimed name %r, walked %r' % (index, claimed_name, walked.get('name'))))
                continue
            for occurrence in node.get('occurrences') or []:
                if type(occurrence) is not int or not 0 <= occurrence < len(nodes):
                    self.problems.append((None, 'block %d claims node %r outside the document' % (index, occurrence)))
                elif occurrence in claims:
                    self.problems.append((occurrence, 'node %d is claimed by blocks %d and %d' % (occurrence, claims[occurrence], index)))
                else:
                    claims[occurrence] = index
        roots = set(scene.roots)
        for node_index in range(len(nodes)):
            block = claims.get(node_index)
            if block is None:
                self.problems.append((node_index, 'node %d is claimed by no NiAVObject' % node_index))
                continue
            parent = self.parents[node_index]
            if parent < 0:
                if block not in roots:
                    self.problems.append((node_index, 'node %d is a document root but block %d is not a footer root %r'
                                          % (node_index, block, sorted(roots))))
                    continue
            else:
                parent_block = claims.get(parent)
                if parent_block is None or block not in (scene.av[parent_block].get('children') or []):
                    self.problems.append((node_index, 'node %d (block %d) is not a walked child of its document parent %d (block %r)'
                                          % (node_index, block, parent, parent_block)))
                    continue
            self.block[node_index] = block
        reachable = set()
        stack = list(scene.roots)
        while stack:
            index = stack.pop()
            if index in reachable or index not in scene.av:
                continue
            reachable.add(index)
            stack.extend(c for c in scene.av[index].get('children') or [] if c is not None and c >= 0)
        self.unclaimed_reachable = sorted(reachable - set(self.block.values()))


class StructuralCorrespondence:
    """For a document whose nodes come from a resolved skeleton file (a .kf's ``bmt.nif.animation.skeleton`` state),
    which carries no per-block node claims: the document forest walked depth first from its scene roots against the
    skeleton's forest walked depth first from its footer roots, children in stored order (null links skipped). Every
    pair must agree on the name and the child count; nothing is matched by name alone."""

    def __init__(self, document, scene):
        self.block = {}
        self.problems = []
        nodes = document.get('nodes') or []
        self.parents = [-1] * len(nodes)
        for parent, node in enumerate(nodes):
            for child in node.get('children') or []:
                self.parents[child] = parent
        roots = []
        for scene_entry in document.get('scenes') or []:
            for root in scene_entry.get('rootNodeIndices') or []:
                if root not in roots:
                    roots.append(root)
        if len(roots) != len(scene.roots):
            self.problems.append((None, 'document roots %r, footer roots %r' % (roots, scene.roots)))
        stack = list(zip(roots, scene.roots))
        while stack:
            node_index, block = stack.pop()
            walked = scene.av.get(block)
            if walked is None:
                self.problems.append((node_index, 'node %d pairs with block %d, which is not an NiAVObject' % (node_index, block)))
                continue
            if (walked.get('name') or '') != (nodes[node_index].get('name') or ''):  # an unnamed block (no string) reads as ''
                self.problems.append((node_index, 'node %d is named %r, its structural block %d %r'
                                      % (node_index, nodes[node_index].get('name'), block, walked.get('name'))))
                continue
            doc_children = list(nodes[node_index].get('children') or [])
            block_children = [c for c in walked.get('children') or [] if c is not None and c >= 0]
            if len(doc_children) != len(block_children):
                self.problems.append((node_index, 'node %d has %d children, block %d has %d'
                                      % (node_index, len(doc_children), block, len(block_children))))
                continue
            self.block[node_index] = block
            stack.extend(zip(doc_children, block_children))
        for node_index in range(len(nodes)):
            if node_index not in self.block and not any(n == node_index for n, _t in self.problems):
                self.problems.append((node_index, 'node %d was not reached by the structural walk' % node_index))
        self.unclaimed_reachable = []


def skeleton_source(document):
    """(container, entry, sha256) of the skeleton a .kf document's nodes come from, or None."""
    for _target, payload in native_payloads(document, 'bmt.nif.animation.skeleton'):
        if payload.get('path') and payload.get('sha256') and payload.get('provenance'):
            return payload['provenance'], payload['path'], payload['sha256']
    return None


def has_node_claims(document):
    return any(payload.get('node') for _target, payload in native_payloads(document, 'bmt.nif.block'))


def skin_claims(document):
    """Document skin index -> the reader's ``bmt.nif.skin`` payload (instance, data, joint blocks, skeleton root)."""
    out = {}
    for target, payload in native_payloads(document, 'bmt.nif.skin'):
        if target.get('kind') == 'Skin' and type(target.get('index')) is int:
            out[target['index']] = payload
    return out

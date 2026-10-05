# SPDX-License-Identifier: 0BSD
"""Source-derived drawable omissions for the target-aware export contract, version 2.

The invocation selects the layer mode. A writer report supplies neither the selection nor the
resource closure. This module never imports a writer or reads its fidelity descriptions.
"""

from writer_rules import layer_plan, ordinary_role

CONTRACT = 'model-export-targets/2'


def render_purpose(purpose):
    """The schema's absent legacy purpose and explicit Render both denote drawable geometry."""
    if purpose not in (None, 'Render', 'Collision', 'Shadow', 'Occluder', 'Helper', 'NoDraw'):
        raise ValueError('unknown source primitive purpose %r' % purpose)
    return purpose in (None, 'Render')


def identity(row):
    target = row.get('target') or {}
    return (row.get('reasonCode'), row.get('featureId'), target.get('kind'), target.get('index'),
            target.get('primitiveIndex'), target.get('morphTargetIndex'))


class GlbScope:
    """Derive exact omitted identities from source graph membership and resource references."""

    def __init__(self, document, mode='Default'):
        self.document = document
        self.mode = mode
        self.expected = set()
        nodes = document.get('nodes') or []
        meshes = document.get('meshes') or []
        materials = document.get('materials') or []
        images = document.get('images') or []
        for node in nodes:
            if node.get('role') not in (None, 'Transform', 'Joint', 'Helper', 'Marker', 'Collision', 'NoDraw'):
                raise ValueError('unknown source node role %r' % node.get('role'))
            if node.get('meshIndex') is not None:
                self.require_index(node['meshIndex'], meshes, 'node mesh')
        plan = layer_plan(nodes, document.get('scenes') or [], document.get('skins') or [],
                          document.get('layerSets') or [],
                          [any(render_purpose(p.get('purpose')) for p in mesh.get('primitives') or [])
                           for mesh in meshes], mode)
        self.plan = plan
        used_meshes = {node['meshIndex'] for i, node in enumerate(nodes) if plan['drawsMesh'][i]}
        used_materials = set()
        used_images = set()
        for i, node in enumerate(nodes):
            if node.get('meshIndex') is None or plan['drawsMesh'][i]:
                continue
            if not ordinary_role(node.get('role')):
                self.add('node-role-suppressed', 'node-role', 'Node', i)
            elif not plan['reachable'][i] or not plan['keepMesh'][i]:
                self.add('node-layer-hidden', 'node-mesh', 'Node', i)
            else:
                self.add('node-without-render-primitives', 'node-mesh', 'Node', i)
        for m, mesh in enumerate(meshes):
            if m not in used_meshes:
                self.add('mesh-unused', 'mesh', 'Mesh', m)
            for p, primitive in enumerate(mesh.get('primitives') or []):
                if not render_purpose(primitive.get('purpose')):
                    self.add('primitive-purpose-suppressed', 'primitive-purpose', 'Primitive', m, p)
                elif m not in used_meshes:
                    self.add('primitive-unused', 'primitive', 'Primitive', m, p)
                elif primitive.get('materialIndex') is not None:
                    material = primitive['materialIndex']
                    self.require_index(material, materials, 'primitive material')
                    used_materials.add(material)
        for m, material in enumerate(materials):
            if m not in used_materials:
                self.add('material-unused', 'material', 'Material', m)
                continue
            # Include source-program dependencies as well as ordinary bindings. A source program
            # needing a narrower dependency set must gain its own independently proved projection;
            # a writer's omission row cannot establish that projection.
            for index in self.image_references(material):
                self.require_index(index, images, 'material image')
                used_images.add(index)
        for i in range(len(images)):
            if i not in used_images:
                self.add('image-unsampled', 'image', 'Image', i)
        self.used_meshes = used_meshes
        self.used_materials = used_materials
        self.used_images = used_images

    @staticmethod
    def require_index(index, domain, label):
        if type(index) is not int or not 0 <= index < len(domain):
            raise ValueError('%s index %r is outside the source domain' % (label, index))

    @classmethod
    def image_references(cls, value):
        if isinstance(value, dict):
            for key, child in value.items():
                if key == 'imageIndex' and child is not None:
                    yield child
                else:
                    yield from cls.image_references(child)
        elif isinstance(value, list):
            for child in value:
                yield from cls.image_references(child)

    def add(self, reason, feature, kind, index, primitive=None):
        self.expected.add(('draw.' + reason, 'draw/' + feature, kind, index, primitive, None))

    def allow(self, row, legacy):
        """Allow a drawable omission only at its exact independently derived identity."""
        code = str(row.get('reasonCode') or '')
        if code.startswith('draw.') and code != 'draw.exclusive-layer-morph-omitted':
            return None if identity(row) in self.expected else 'not an omission derived from source and invocation'
        target = row.get('target') or {}
        kind, index, primitive = target.get('kind'), target.get('index'), target.get('primitiveIndex')
        if target.get('morphTargetIndex') is not None:
            return 'a whole-source omission cannot target a morph ordinal'
        if code == 'source.opaque-payloads-omitted':
            if kind != 'Document' or index is not None or primitive is not None or row.get('featureId') != 'source/opaque-metadata':
                return 'opaque metadata requires the exact source-document identity'
            return legacy(row)
        if code == 'source.palette-provenance-omitted':
            if kind != 'Palette' or primitive is not None or row.get('featureId') != 'source/palette':
                return 'palette metadata requires an exact source-palette identity'
            try:
                self.require_index(index, self.document.get('palettes') or [], 'palette')
            except ValueError as error:
                return str(error)
            return legacy(row)
        if kind == 'Primitive':
            try:
                meshes = self.document.get('meshes') or []
                self.require_index(index, meshes, 'mesh')
                primitives = meshes[index].get('primitives') or []
                self.require_index(primitive, primitives, 'primitive')
                source = primitives[primitive]
            except ValueError as error:
                return str(error)
            if code == 'geometry.source-polygon-topology-omitted':
                return None if source.get('faces') is not None and row.get('featureId') == 'geometry/source-faces' else 'no source Faces at this target'
            if code == 'geometry.source-point-domain-omitted':
                return None if source.get('pointIndices') is not None and row.get('featureId') == 'geometry/source-points' else 'no source point domain at this target'
            if code == 'geometry.source-attribute-storage-omitted':
                prefix = 'geometry/source-attributes/'
                feature = str(row.get('featureId') or '')
                ordinal = feature[len(prefix):] if feature.startswith(prefix) else ''
                if not ordinal.isdigit() or str(int(ordinal)) != ordinal:
                    return 'no canonical source attribute identity'
                try:
                    self.require_index(int(ordinal), source.get('attributes') or [], 'attribute')
                except ValueError as error:
                    return str(error)
                return legacy(row)
        if code == 'draw.exclusive-layer-morph-omitted':
            # All-layer output must retain alternatives and their tracks. Default-mode historical
            # track allowances remain bounded by the reader oracle until the track identity check
            # below is satisfied; a free-text node number is never authority.
            if self.mode != 'Default' or kind != 'Animation' or primitive is not None:
                return 'exclusive track omission outside a default GLB animation'
            try:
                animations = self.document.get('animations') or []
                self.require_index(index, animations, 'animation')
                feature = str(row.get('featureId') or '').split('/')
                key = {'morph-targets': 'morphTracks', 'morph-target-tracks': 'morphTargetTracks'}.get(feature[1])
                if len(feature) != 3 or feature[0] != 'draw' or key is None:
                    return 'no source morph track identity'
                tracks = animations[index].get(key) or []
                track = int(feature[2])
                if str(track) != feature[2]:
                    return 'the source morph track ordinal is not canonical'
                self.require_index(track, tracks, 'morph track')
                node = tracks[track]['nodeIndex']
                self.require_index(node, self.plan['drawsMesh'], 'morph node')
                if self.plan['drawsMesh'][node]:
                    return 'the morph target is selected'
                nodes = self.document.get('nodes') or []
                source_node = nodes[node]
                mesh = source_node.get('meshIndex')
                meshes = self.document.get('meshes') or []
                if not ordinary_role(source_node.get('role')) or mesh is None:
                    return 'the morph target has no ordinary source mesh'
                self.require_index(mesh, meshes, 'morph mesh')
                if not any(render_purpose(p.get('purpose')) for p in meshes[mesh].get('primitives') or []):
                    return 'the source morph mesh has no Render primitive'
                parents = {child: parent for parent, item in enumerate(nodes) for child in item.get('children') or []}
                root = node
                while root in parents:
                    root = parents[root]
                scene_roots = {r for scene in self.document.get('scenes') or [] for r in scene.get('rootNodeIndices') or []}
                if root not in scene_roots:
                    return 'the morph target is outside every source scene'
                declared = [layer for layer in self.document.get('layerSets') or [] if node in (layer.get('members') or [])]
                if not declared or any(not layer.get('exclusiveGroup') or layer.get('defaultOn') for layer in declared):
                    return 'the source track is not in an unselected exclusive layer'
                for layer in declared:
                    if not any(other.get('exclusiveGroup') == layer['exclusiveGroup'] and other.get('defaultOn')
                               for other in self.document.get('layerSets') or []):
                        return 'the omitted track has no selected exclusive alternative'
                return None
            except (ValueError, IndexError, KeyError, TypeError) as error:
                return 'invalid source morph identity: %s' % error
        return legacy(row)


def package_drop(row):
    """The exact-source Blender contract cannot be waived by a package fidelity row."""
    return 'exact ModelDocument source retention is required in the saved Blender file'

# SPDX-License-Identifier: 0BSD
"""The Blender importer's DECLARED conversions, restated for the hop-D and hop-F oracles.

Every function names the ``shared/Multitool.Shared/src/Slfx77.Multitool.Media.Blender/Python/import_model.py`` lines
(Shared 66bf702; the file is unchanged at a5f9e1b) it restates. Nothing here imports or executes the importer: the
oracle reads the package with ``package_reader`` and the .blend through ``tools/blender/readback.py``'s dump.

Independence, said plainly: these rules are restated FROM the importer, so an error the importer and this module
share is invisible to hop D, which then proves that Blender stores exactly what the rules produce (storage, round
trip, packing), not that the rules are right. What pins the rules from OUTSIDE the importer:
* the self-check's design vectors, typed from the design text and checked against this module (section 6.2: stencil
  Both / Clockwise culling and winding, NIF triangles exact, UV maps exact up to 8, relative morphs added in float32 as
  absolute shape keys; section 6.3: BYTE_COLOR keeps the source bytes, FLOAT_COLOR the raw floats; section 6.4:
  ``mt_source_normal``), and the E/T terms of the 11 pairs worked out by hand from out = sf * S + df * Cd;
* hop F's renders (a wrong V flip fails the orientation probe, a wrong color space the ramp, a wrong E/T graph the
  blend pairs) and hop E (writer versus writer, consistency).
Welding order, degenerate-face omission and loop order have no outside anchor beyond the exact dump's face arrays.
``selfcheck_blender_harness.py`` also loads the importer's pure functions under a stub ``bpy`` (no Blender) and compares
them with this module on hand tables and on every real package; a disagreement there is a finding to adjudicate
against the design (either side may be wrong), never presumed an oracle bug.
"""

import math

import numpy as np

F32 = np.dtype('<f4')
COLOR_ROLES = ("BaseColor", "Glow", "Detail", "Dark", "Decal", "LightMap", "SpecularColor", "Environment")
UV_LAYER_LIMIT = 8  # import_model.py line 138
VERTEX_COLOR_LAYER = 'Color'  # line 165
SOURCE_NORMAL_ATTRIBUTE = 'mt_source_normal'  # line 166
SOURCE_TANGENT_ATTRIBUTE = 'mt_source_tangent'  # line 167
BLEND_SIGNS = {'Add': (1.0, 1.0), 'Subtract': (1.0, -1.0), 'ReverseSubtract': (-1.0, 1.0)}  # line 1526
COLOR_ENCODINGS = ('UnsignedByteNormalized', 'UnsignedShortNormalized', 'FloatingPoint')  # line 1525


def enum(value, allowed, default=None):
    """import_model._enum (lines 486-496): case-insensitive name match ignoring '_' and '-'; None when unknown."""
    if value is None:
        return default
    text = str(value).replace('_', '').replace('-', '').lower()
    for candidate in allowed:
        if candidate.lower() == text:
            return candidate
    return None


def clip_name(text, limit=63):
    """import_model._clip_name (lines 2691-2696)."""
    encoded = text.encode('utf-8')
    if len(encoded) <= limit:
        return text
    return encoded[:limit].decode('utf-8', errors='ignore')


# --------------------------------------------------------------------------------------------------------------------
# Materials: variant keys, culling, color space
# --------------------------------------------------------------------------------------------------------------------


def vertex_color_key(primitive):
    """import_model._vertex_color_key (lines 1529-1544): (domain, storage); linear only for a declared Linear space."""
    encoding = enum(primitive.get('colorEncoding'), COLOR_ENCODINGS)
    space = enum(primitive.get('colorSpace'), ('Unknown', 'Srgb', 'Linear'), 'Unknown')
    return ('linear' if space == 'Linear' else 'gamma', 'byte' if encoding == 'UnsignedByteNormalized' else 'float')


def material_variant_keys(manifest):
    """import_model._material_variant_keys (lines 1547-1563): per material, the keys in first-use order."""
    materials = manifest.get('materials') or []
    keys = [[] for _ in materials]
    for mesh in manifest.get('meshes') or []:
        for primitive in mesh.get('primitives') or []:
            index = primitive.get('material')
            if index is None:
                continue
            key = vertex_color_key(primitive)
            if key not in keys[int(index)]:
                keys[int(index)].append(key)
    return [entry if entry else [('gamma', 'float')] for entry in keys]


def culling(entry):
    """import_model._culling (lines 1566-1592): (use_backface_culling, reverse_winding, label)."""
    state = entry.get('renderState') or {}
    front_clockwise = enum(state.get('frontFace'), ('CounterClockwise', 'Clockwise'), 'CounterClockwise') == 'Clockwise'
    if state.get('cull') is not None:
        mode = enum(state.get('cull'), ('None', 'Front', 'Back', 'FrontAndBack'))
        if mode == 'None':
            return False, False, 'none'
        if mode == 'FrontAndBack':
            return True, False, 'frontAndBack'
        reverse = (mode == 'Front') != front_clockwise
        return True, reverse, 'cull%s%s' % (mode, '-reversed' if reverse else '')
    stencil = state.get('stencil')
    if stencil is not None:
        draw = enum(stencil.get('drawMode'), ('CounterClockwise', 'Clockwise', 'Both'))
        if draw == 'Both':
            return False, False, 'stencilBoth'
        return True, draw == 'Clockwise', 'stencil%s' % draw
    if bool(entry.get('doubleSided', False)):
        return False, False, 'doubleSided'
    return True, False, 'singleSided'


def lighting_model(entry):
    """import_model._apply_lighting_model (lines 1894-1906), the design's one document-level lighting row (section
    6.1): the source declaration's lightingModel when the source names one, else the portable one; Lambert by default."""
    source = entry.get('source')
    declared = (source or {}).get('lightingModel', entry.get('lightingModel'))
    return declared if declared is not None else 'Lambert'


def has_depth_bias(entry):
    """import_model._has_depth_bias (lines 1595-1600): a nonzero constant or slope bias (the design's depth-bias row)."""
    depth = (entry.get('renderState') or {}).get('depth')
    if depth is None:
        return False
    return float(depth.get('constantBias') or 0.0) != 0.0 or float(depth.get('slopeBias') or 0.0) != 0.0


def node_has_shear(local_row_major):
    """import_model._has_shear (lines 3339-3346) on the manifest's row-major localMatrix: two axes of the linear part not
    orthogonal (relative 1e-6). Design section 6.2: shear goes through the children's matrix_parent_inverse."""
    m = np.asarray([float(v) for v in local_row_major], dtype=np.float64).reshape(4, 4)
    axes = m[:3, :3]  # row i of the row-vector matrix is Blender's column i
    for first, second in ((0, 1), (0, 2), (1, 2)):
        scale = math.sqrt(float(axes[first] @ axes[first]) * float(axes[second] @ axes[second]))
        if scale > 0.0 and abs(float(axes[first] @ axes[second])) > 1e-6 * scale:
            return True
    return False


def billboard_offset(node):
    """import_model._billboard_offset (lines 3394-3403): (pivot, anchor) when a typed billboard declares a nonzero one."""
    billboard = node.get('billboard')
    if billboard is None:
        return None
    pivot = vector(billboard.get('pivot'), 3, (0.0, 0.0, 0.0))
    anchor = vector(billboard.get('anchor'), 3, (0.0, 0.0, 0.0))
    if not any(pivot) and not any(anchor):
        return None
    return pivot, anchor


def vector(value, count, default):
    """import_model._vec (lines 498-515): a list, or an x/y/z/w object; ``default`` when absent."""
    if value is None:
        return tuple(float(v) for v in default)
    if isinstance(value, dict):
        lowered = {str(key).lower(): component for key, component in value.items()}
        return tuple(float(lowered[key]) for key in ('x', 'y', 'z', 'w')[:count])
    return tuple(float(v) for v in value)


def image_color_space(entry):
    """import_model._image_color_space (lines 683-702): 'sRGB' or 'Non-Color' (None for an unknown declaration)."""
    declared = entry.get('colorSpace')
    if declared is not None:
        text = str(declared).replace('-', '').replace('_', '').replace(' ', '').lower()
        if text in ('srgb', 'mixed'):
            return 'sRGB'
        if text == 'noncolor':
            return 'Non-Color'
        return None
    descriptor = entry.get('payloadDescriptor') or entry.get('descriptor') or {}
    if str(descriptor.get('colorSpace') or '').lower() == 'linear':
        return 'Non-Color'
    return 'sRGB'


def image_alpha_mode(entry):
    """import_model._image_alpha_mode (Shared bethesda/gap-straight-texels-v1 on 48d744a, lines 759-777; applied by
    _load_images line 817): PREMUL when the payload descriptor (else the source descriptor) declares premultiplied
    alpha, otherwise CHANNEL_PACKED, for color and Non-Color images alike. Never Blender's default STRAIGHT, which hands
    a Color output whose Alpha output is unlinked premultiplied (Cycles floor(c * a / 255) on the 8-bit texel, the
    2026-09-25 hop F render); the source samples the stored texel as is, which is straight color unless the image is
    declared premultiplied (display-blend design section 4.1)."""
    descriptor = entry.get('payloadDescriptor') or entry.get('descriptor') or {}
    if str(descriptor.get('alphaMeaning') or '').lower() == 'premultiplied':
        return 'PREMUL'
    return 'CHANNEL_PACKED'


# --------------------------------------------------------------------------------------------------------------------
# Blend compilation (the drawn E + clamp(T) * Cd graph)
# --------------------------------------------------------------------------------------------------------------------


def blend_term(term):
    """import_model._blend_term (lines 1366-1371): (constant4, scale4, input)."""
    constant = tuple(float(v) for v in (term.get('constant') or (0.0, 0.0, 0.0, 0.0)))
    scale = tuple(float(v) for v in (term.get('scale') or (0.0, 0.0, 0.0, 0.0)))
    selector = enum(term.get('input'), ('Zero', 'SourceColor', 'DestinationColor', 'SourceAlpha', 'DestinationAlpha',
                                        'SourceAlphaSaturate'), 'Zero')
    return constant, scale, selector


def blend_component(equation, component):
    """import_model._blend_component (lines 1603-1643): (status, E terms, T terms) with terms [c, S, Sa, S*S, S*Sa]."""
    operation = enum(equation.get('operation'), ('Add', 'Subtract', 'ReverseSubtract', 'Min', 'Max'), 'Add')
    if operation not in BLEND_SIGNS:
        return 'NonAffine', None, None
    source_sign, destination_sign = BLEND_SIGNS[operation]
    s_constant, s_scale, s_input = blend_term(equation.get('sourceFactor') or {})
    d_constant, d_scale, d_input = blend_term(equation.get('destinationFactor') or {})
    emission = [0.0, source_sign * s_constant[component], 0.0, 0.0, 0.0]
    transmission = [destination_sign * d_constant[component], 0.0, 0.0, 0.0, 0.0]
    if s_scale[component] != 0.0:
        value = source_sign * s_scale[component]
        if s_input == 'SourceColor':
            emission[3] += value
        elif s_input == 'SourceAlpha':
            emission[4] += value
        elif s_input == 'DestinationColor':
            transmission[1] += value
        elif s_input == 'SourceAlphaSaturate' and component == 3:
            emission[1] += value
        elif s_input != 'Zero':
            return 'DestinationAlpha', None, None
    if d_scale[component] != 0.0:
        value = destination_sign * d_scale[component]
        if d_input == 'SourceColor':
            transmission[1] += value
        elif d_input == 'SourceAlpha':
            transmission[2] += value
        elif d_input == 'DestinationColor':
            return 'NonAffine', None, None
        elif d_input == 'SourceAlphaSaturate' and component == 3:
            transmission[0] += value
        elif d_input != 'Zero':
            return 'DestinationAlpha', None, None
    return 'Affine', emission, transmission


def compile_blend_state(blend):
    """import_model._compile_blend_state (lines 1646-1660)."""
    worst = 'Affine'
    emission, transmission = [], []
    for component in range(4):
        equation = blend.get('alphaEquation' if component == 3 else 'colorEquation') or {}
        status, e, t = blend_component(equation, component)
        if status == 'NonAffine':
            worst = 'NonAffine'
        elif status == 'DestinationAlpha' and worst != 'NonAffine':
            worst = 'DestinationAlpha'
        emission.append(e)
        transmission.append(t)
    return worst, emission, transmission


def material_blend(entry):
    """import_model._material_blend (lines 2179-2203): (E terms, T terms) or (None, None) for an undrawn blend."""
    state = entry.get('renderState') or {}
    alpha_mode = enum(entry.get('alphaMode'), ('Opaque', 'Mask', 'Blend', 'Additive'), 'Opaque')
    blend = state.get('blend')
    if blend is not None and not bool(blend.get('enabled', True)):
        return None, None
    if blend is not None:
        klass, emission, transmission = compile_blend_state(blend)
        if klass == 'Affine':
            return emission, transmission
    if alpha_mode == 'Blend':
        return [[0.0, 0.0, 0.0, 0.0, 1.0]] * 4, [[1.0, 0.0, -1.0, 0.0, 0.0]] * 4
    if alpha_mode == 'Additive':
        return [[0.0, 0.0, 0.0, 0.0, 1.0]] * 4, [[1.0, 0.0, 0.0, 0.0, 0.0]] * 4
    return None, None


def poly(terms, s_rgb, s_a):
    """import_model._poly_rgb (lines 2036-2048) on constants: c0 + c1*S + c2*Sa + c3*S*S + c4*S*Sa per channel."""
    out = []
    for channel in range(3):
        c0, c1, c2, c3, c4 = terms[channel]
        s = s_rgb[channel]
        out.append(c0 + c1 * s + c2 * s_a + c3 * s * s + c4 * s * s_a)
    return out


def unlit_blend_linear(emission_terms, transmission_terms, s_rgb_linear, s_a, d_rgb_linear):
    """The drawn value of an UNLIT blended surface (import_model._blend_closure lines 2061-2095, unlit route):
    E = max(poly(E, S, Sa), 0), T = clamp(poly(T, S, Sa), 0, 1), out = E + T * Cd, all in Blender's linear space."""
    e = [max(v, 0.0) for v in poly(emission_terms, s_rgb_linear, s_a)]
    t = [min(1.0, max(0.0, v)) for v in poly(transmission_terms, s_rgb_linear, s_a)]
    return [e[c] + t[c] * d_rgb_linear[c] for c in range(3)]


def srgb_encode(x):
    """import_model._srgb_encode_value (lines 1697-1700): linear to sRGB-encoded, clamped below at 0."""
    x = max(float(x), 0.0)
    return 12.92 * x if x < 0.0031308 else 1.055 * math.pow(x, 1.0 / 2.4) - 0.055


def srgb_decode(x):
    """import_model._srgb_decode_value (lines 1703-1706)."""
    x = max(float(x), 0.0)
    return x / 12.92 if x < 0.04045 else math.pow((x + 0.055) / 1.055, 2.4)


# --------------------------------------------------------------------------------------------------------------------
# Geometry: topology, welding, degenerate faces, per-element streams
# --------------------------------------------------------------------------------------------------------------------


def reversed_corner_order(sizes):
    """import_model._reversed_corner_order (lines 2374-2380): reverse each face, keeping its first corner."""
    sizes = np.asarray(sizes, dtype=np.int64)
    total = int(sizes.sum())
    start = np.repeat(np.cumsum(sizes) - sizes, sizes)
    size = np.repeat(sizes, sizes)
    offset = np.arange(total, dtype=np.int64) - start
    return start + (size - offset) % size


def faces_without_repeated_vertices(sizes, blender_corners):
    """import_model._faces_without_repeated_vertices (lines 2425-2445): faces whose corners are distinct vertices."""
    face_count = len(sizes)
    if face_count == 0:
        return np.ones(0, dtype=bool)
    if int(np.min(sizes)) == 3 and int(np.max(sizes)) == 3:
        tri = np.asarray(blender_corners).reshape(-1, 3)
        return (tri[:, 0] != tri[:, 1]) & (tri[:, 1] != tri[:, 2]) & (tri[:, 0] != tri[:, 2])
    keep = np.ones(face_count, dtype=bool)
    start = 0
    for face, size in enumerate(np.asarray(sizes).tolist()):
        block = np.asarray(blender_corners[start:start + size]).tolist()
        if len(set(block)) != size:
            keep[face] = False
        start += size
    return keep


def attribute_layout(component_type, components, normalized):
    """import_model._attribute_layout (lines 2324-2341): (Blender data type, RNA property) or None."""
    if component_type == 'Float32':
        return {1: ('FLOAT', 'value'), 2: ('FLOAT2', 'vector'), 3: ('FLOAT_VECTOR', 'vector'),
                4: ('FLOAT_COLOR', 'color')}.get(components)
    if component_type == 'Int32':
        return {1: ('INT', 'value'), 2: ('INT32_2D', 'value')}.get(components)
    if component_type == 'Int8' and components == 1:
        return 'INT8', 'value'
    if component_type == 'UInt8' and components == 4 and normalized:
        return 'BYTE_COLOR', 'color_srgb'
    if component_type in ('UInt8', 'Int16', 'UInt16') and components == 1:
        return 'INT', 'value'
    return None


class PrimitivePlan:
    """What the importer builds for one primitive, from a source that yields its streams (package or dump).

    ``source`` needs: vertex_count, positions(), normals(), colors(), uvs() (list), tangents() (or None), indices(),
    faces() ((sizes, corners) or None), points() ((point of vertex, point count) or None), attributes() (list of
    (declaration dict, tuples array)), morphs() (list of (name, form, values array)).
    """

    def __init__(self, source, reverse, label):
        self.label = label
        n = source.vertex_count
        self.vertex_count = n
        self.positions = np.ascontiguousarray(source.positions(), dtype=F32).reshape(n, 3)
        faces = source.faces()
        if faces is not None:  # import_model._read_topology lines 2385-2397
            sizes, source_corners = (np.asarray(faces[0], dtype=np.int64).reshape(-1),
                                     np.asarray(faces[1], dtype=np.int64).reshape(-1))
            self.from_faces = True
        else:
            source_corners = np.asarray(source.indices(), dtype=np.int64).reshape(-1)
            sizes = np.full(len(source_corners) // 3, 3, dtype=np.int64)
            self.from_faces = False
        corner_order = reversed_corner_order(sizes) if reverse else np.arange(len(source_corners), dtype=np.int64)
        corners = source_corners[corner_order]
        points = source.points()
        if points is None:  # import_model._weld lines 2410-2413
            vertex_to_blender = np.arange(n, dtype=np.int64)
            representatives = vertex_to_blender
            used = None
            welded = False
            point_count = None
        else:
            point_of_vertex, point_count = points
            used, first, inverse = np.unique(np.asarray(point_of_vertex, dtype=np.int64).reshape(-1), return_index=True,
                                             return_inverse=True)
            vertex_to_blender = inverse.astype(np.int64).reshape(-1)
            representatives = first.astype(np.int64)
            welded = True
        self.source_face_count = len(sizes)
        self.source_corner_count = len(corners)
        keep = faces_without_repeated_vertices(sizes, vertex_to_blender[corners])
        self.degenerate = int(len(keep) - int(keep.sum()))
        self.kept_faces = None
        if self.degenerate:  # lines 2437-2446
            corner_keep = np.repeat(keep, sizes)
            sizes = sizes[keep]
            corners = corners[corner_keep]
            corner_order = corner_order[corner_keep]
            self.kept_faces = np.nonzero(keep)[0]
        self.sizes = sizes.astype(np.int64)
        self.corners = corners
        self.corner_order = corner_order
        self.vertex_to_blender = vertex_to_blender
        self.representatives = representatives
        self.used_points = used
        self.point_count = point_count
        self.welded = welded
        self.reverse = bool(reverse)
        self.blender_vertex_count = len(representatives)
        self.source = source

    # -- the arrays the importer writes (lines 2592-2672) --

    def blender_positions(self):
        return np.ascontiguousarray(self.positions[self.representatives], dtype=F32)

    def loop_vertex_indices(self):
        return self.vertex_to_blender[self.corners].astype(np.int64)

    def loop_starts(self):
        return (np.cumsum(self.sizes) - self.sizes).astype(np.int64)

    def uv_maps(self):
        """[(name, per-corner (u, 1 - v) float32)] per _write_uv_sets (lines 2461-2475)."""
        out = []
        for set_index, values in enumerate(self.source.uvs()):
            corner = np.ascontiguousarray(np.asarray(values, dtype=F32).reshape(-1, 2)[self.corners], dtype=F32)
            corner[:, 1] = np.float32(1.0) - corner[:, 1]
            out.append(('uv%d' % set_index, corner))
        return out

    def color(self, encoding):
        """(data type, domain, values) of the Color attribute (_write_colors lines 2478-2490)."""
        colors = np.asarray(self.source.colors(), dtype=F32).reshape(-1, 4)
        byte = encoding == 'UnsignedByteNormalized'
        values = colors[self.corners] if self.welded else colors
        return ('BYTE_COLOR' if byte else 'FLOAT_COLOR', 'CORNER' if self.welded else 'POINT', np.ascontiguousarray(values, dtype=F32))

    def source_normals(self):
        """mt_source_normal per corner (_write_normals lines 2493-2505)."""
        normals = np.asarray(self.source.normals(), dtype=F32).reshape(-1, 3)
        return np.ascontiguousarray(normals[self.corners], dtype=F32)

    def tangent(self):
        """(domain, values) of mt_source_tangent, or None (_write_tangents lines 2508-2516)."""
        tangents = self.source.tangents()
        if tangents is None:
            return None
        tangents = np.asarray(tangents, dtype=F32).reshape(-1, 4)
        values = tangents[self.corners] if self.welded else tangents
        return ('CORNER' if self.welded else 'POINT', np.ascontiguousarray(values, dtype=F32))

    def attribute_elements(self, domain, values):
        """(Blender domain, per-element values) per _attribute_elements (lines 2519-2540), or raise ValueError."""
        count = len(values)
        if domain == 'Vertex':
            expected = self.vertex_count
            result = ('CORNER', values[self.corners]) if self.welded else ('POINT', values)
        elif domain == 'Point':
            if self.used_points is None:
                raise ValueError('a Point attribute without point indices')
            expected = self.point_count
            result = ('POINT', values[self.used_points])
        elif domain == 'Face':
            expected = self.source_face_count
            result = ('FACE', values if self.kept_faces is None else values[self.kept_faces])
        else:
            expected = self.source_corner_count
            result = ('CORNER', values[self.corner_order])
        if count != expected:
            raise ValueError('a %s attribute has %d tuples; %d are required' % (domain, count, expected))
        return result

    def attributes(self):
        """Per declared attribute: dict with name, data type, domain and the expected element values (None when the
        admission leaves the stream unrepresented), per _write_attributes (lines 2543-2579)."""
        out = []
        for index, (declared, tuples) in enumerate(self.source.attributes()):
            component_type = declared.get('componentType')
            components = int(declared.get('components') or 0)
            normalized = bool(declared.get('normalized', False))
            domain = enum(declared.get('domain'), ('Vertex', 'Point', 'Face', 'FaceCorner'))
            layout = attribute_layout(component_type, components, normalized)
            row = {'index': index, 'name': declared.get('name'), 'domain': domain, 'layout': layout}
            if layout is None:
                row['elements'] = None
                out.append(row)
                continue
            blender_domain, elements = self.attribute_elements(domain, np.asarray(tuples))
            data_type = layout[0]
            if data_type in ('FLOAT', 'FLOAT2', 'FLOAT_VECTOR', 'FLOAT_COLOR'):
                values = np.ascontiguousarray(elements, dtype=F32)
            elif data_type == 'BYTE_COLOR':
                values = np.ascontiguousarray(elements).astype(np.int64)  # the stored bytes
            else:
                values = np.ascontiguousarray(elements).astype(np.int64)
            row.update(dataType=data_type, blenderDomain=blender_domain, elements=values,
                       names=('mt_attr_%s' % declared.get('name'), 'mt_attr_%04d' % index))
            out.append(row)
        return out

    def shape_keys(self):
        """[(clipped name, form, float32 Blender-vertex coordinates)] per _apply_shape_keys (lines 3252-3305)."""
        out = []
        for target_index, (name, form, values) in enumerate(self.source.morphs()):
            values = np.asarray(values, dtype=F32).reshape(-1, 3)
            if form == 'relative':
                coordinates = np.add(self.positions, values, dtype=F32)
            else:
                coordinates = values
            reduced = coordinates[self.representatives]
            if self.welded and not np.array_equal(reduced[self.vertex_to_blender], coordinates):
                raise ValueError('morph %d disagrees across welded vertices' % target_index)
            out.append((clip_name(str(name or ('morph_%04d' % target_index))), form, np.ascontiguousarray(reduced, dtype=F32)))
        return out


class PackagePrimitiveSource:
    """PrimitivePlan source over a package primitive (``package_reader.Package``)."""

    def __init__(self, package, primitive):
        self.package = package
        self.primitive = primitive
        self.vertex_count = int(primitive.get('vertexCount'))

    def _stream(self, manifest):
        return self.package.stream(manifest)

    def positions(self):
        return self._stream(self.primitive['position'])

    def normals(self):
        return self._stream(self.primitive['normal'])

    def colors(self):
        return self._stream(self.primitive['color'])

    def uvs(self):
        return [self._stream(stream) for stream in self.primitive.get('uv') or []]

    def tangents(self):
        stream = self.primitive.get('tangent')
        return self._stream(stream) if stream is not None else None

    def indices(self):
        return self._stream(self.primitive['indices']).reshape(-1)

    def faces(self):
        faces = self.primitive.get('faces')
        if faces is None:
            return None
        return self._stream(faces['sizes']).reshape(-1), self._stream(faces['corners']).reshape(-1)

    def points(self):
        points = self.primitive.get('points')
        if points is None:
            return None
        return self._stream(points['indices']).reshape(-1), int(points.get('pointCount'))

    def attributes(self):
        return [(declared, self._stream(declared['stream'])) for declared in self.primitive.get('attributes') or []]

    def morphs(self):
        out = []
        for target in self.primitive.get('morphs') or []:
            form = str(target.get('form'))
            stream = target.get('absolutePositions') if form == 'absolute' else target.get('positionDeltas')
            out.append((target.get('name'), form, self._stream(stream)))
        return out


class DumpPrimitiveSource:
    """PrimitivePlan source over the exact dump's primitive (``dump_reader.DumpPrimitive``); ``color_stream`` is hop C's
    expected package color stream for it (legacy colors, or the primary attribute's normalized samples)."""

    def __init__(self, primitive, color_stream):
        self.primitive = primitive
        self.vertex_count = primitive.vertex_count
        self._colors = color_stream

    def positions(self):
        return self.primitive.positions

    def normals(self):
        return self.primitive.normals

    def colors(self):
        return self._colors

    def uvs(self):
        return [self.primitive.uv0] + list(self.primitive.additional_uvs)

    def tangents(self):
        return self.primitive.tangents

    def indices(self):
        return self.primitive.indices

    def faces(self):
        faces = self.primitive.faces
        if faces is None:
            return None
        return faces['faceSizes'], faces['cornerIndices']

    def points(self):
        points = self.primitive.point_indices
        if points is None:
            return None
        return points['values'], int(points['pointCount'])

    def attributes(self):
        out = []
        for index, stream in enumerate(self.primitive.attributes):
            declared = {'name': stream['name'], 'componentType': stream['componentType'], 'components': stream['components'],
                        'normalized': stream['normalized'], 'domain': stream['domain']}
            out.append((declared, self.primitive.attribute_tuples(index)))
        return out

    def morphs(self):
        out = []
        for target in self.primitive.morph_targets:
            if target.get('absolutePositions') is not None:
                out.append((target['name'], 'absolute', target['absolutePositions']))
            else:
                out.append((target['name'], 'relative', target['positionDeltas']))
        return out

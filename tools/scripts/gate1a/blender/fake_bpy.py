# SPDX-License-Identifier: 0BSD
"""A recording stand-in for the part of ``bpy`` the self-check needs; FOR THE SELF-CHECK ONLY, never for a gate verdict.

With it, ``fake_blender.py`` runs the REAL Shared scripts without Blender:

* ``tools/blender/readback.py``: ``main()`` runs unchanged against this module (its whole dump, its ``--expect-*``
  checks, its exit codes), reading the data a fake import saved;
* ``import_model.py``: its pure functions and its geometry, image, shape-key, root, object-hierarchy, native-state and
  scene-metadata builders (``_make_root``, ``_load_images``, ``_make_meshes`` / ``_build_primitive_mesh``,
  ``_make_objects`` (with the billboard anchor constraint), ``_make_cameras``, ``_apply_billboards``,
  ``_apply_reflected_faces`` (its geometry node group recorded through ``NodeGroup``, never evaluated),
  ``_apply_shape_keys``, ``_attach_native_states``, ``_apply_scene_settings``, ``_apply_document_metadata``,
  ``_make_animations`` (slotted actions, F-curves, NLA tracks and the visibility construction), ``_summary``) run
  against these mocks, with a float32 ``mathutils`` stand-in (``Matrix``, ``Vector``, ``Quaternion``), a recording
  ``Object.constraints``, recorded drivers (``IDBlock.driver_add``), actions and camera datablocks; and
  ``_build_material`` itself for every material whose source declares transmission, against the shader node model
  (``ShaderNodeTree``: node types, socket identifiers, names, Float32 defaults and links as Blender lays them out,
  RECALLED, not measured), so the importer's own graph (its surface chains, sampler and sRGB groups, Principled closure
  and output) is what hop D's version-11 comparison reads; the other material graphs, armature bones and skin weights
  are emulated in ``fake_blender``. A constraint, driver, action or node is recorded, never evaluated: the fake has no
  dependency graph, so a driven or animated property keeps the value the importer stored (``Scene.frame_set`` writes
  nothing back), ``FCurve.evaluate`` is the harness's own restatement of Blender's arithmetic, so the evaluation hop D
  compares is the fake's by construction, and no shader node computes anything here.

So the hop-D comparison is checked against the importer's own geometry code and readback's own dump layout, not
against a second copy of the harness's rules. The mocks store what the scripts write (``foreach_set``, custom
properties) and return it (``foreach_get``, iteration). Blender behaviour the scripts rely on is reproduced where it
matters to the comparison: a polygon's ``loop_total`` derives from the loop starts, new datablocks and attributes take
unique names, ``color_srgb`` on eight-bit storage stores bytes, custom normals come back normalized, a new shape key
starts from the current coordinates, and a packed image holds its file's bytes.
"""

import array
import os
import pickle
import sys
import types

import numpy as np

VERSION = (5, 1, 0)
VERSION_STRING = '5.1.0 (fake)'
FAKE_BLEND_MAGIC = b'GATE1A-FAKE-BLEND\n'


def _identity():
    return [[1.0 if r == c else 0.0 for c in range(4)] for r in range(4)]


# --------------------------------------------------------------------------------------------------------------------
# mathutils, in float32 like Blender's (enough for import_model's node code; never used for a verdict)
# --------------------------------------------------------------------------------------------------------------------


def _values(value):
    if isinstance(value, Vector):
        return value._v
    return np.asarray([float(x) for x in value], dtype=np.float32)


class Vector:
    def __init__(self, values=(0.0, 0.0, 0.0)):
        self._v = np.asarray([float(x) for x in values], dtype=np.float32)

    def __iter__(self):
        return (float(x) for x in self._v)

    def __len__(self):
        return len(self._v)

    def __getitem__(self, index):
        return float(self._v[index])

    def __neg__(self):
        return Vector(-self._v)

    def __add__(self, other):
        return Vector(self._v + _values(other))

    def __sub__(self, other):
        return Vector(self._v - _values(other))

    @property
    def length_squared(self):
        return float(np.dot(self._v, self._v))

    @property
    def length(self):
        return float(np.sqrt(np.dot(self._v, self._v)))

    def normalize(self):
        """In place, as mathutils (import_model._axis classifies typed billboard directions with it)."""
        length = self.length
        if length > 0.0:
            self._v = (self._v / np.float32(length)).astype(np.float32)

    def dot(self, other):
        return float(np.dot(self._v, _values(other)))


class Quaternion:
    def __init__(self, values=(1.0, 0.0, 0.0, 0.0)):
        self._q = np.asarray([float(x) for x in values], dtype=np.float32)  # (w, x, y, z)

    def __iter__(self):
        return (float(x) for x in self._q)

    def to_matrix(self):
        w, x, y, z = (self._q.astype(np.float64) / max(np.linalg.norm(self._q.astype(np.float64)), 1e-30)).tolist()
        return Matrix(((1 - 2 * (y * y + z * z), 2 * (x * y - w * z), 2 * (x * z + w * y)),
                       (2 * (x * y + w * z), 1 - 2 * (x * x + z * z), 2 * (y * z - w * x)),
                       (2 * (x * z - w * y), 2 * (y * z + w * x), 1 - 2 * (x * x + y * y))))


def _quaternion_from_matrix(m):
    m = np.asarray(m, dtype=np.float64)
    trace = m[0, 0] + m[1, 1] + m[2, 2]
    if trace > 0:
        s = 0.5 / np.sqrt(trace + 1.0)
        q = (0.25 / s, (m[2, 1] - m[1, 2]) * s, (m[0, 2] - m[2, 0]) * s, (m[1, 0] - m[0, 1]) * s)
    elif m[0, 0] > m[1, 1] and m[0, 0] > m[2, 2]:
        s = 2.0 * np.sqrt(1.0 + m[0, 0] - m[1, 1] - m[2, 2])
        q = ((m[2, 1] - m[1, 2]) / s, 0.25 * s, (m[0, 1] + m[1, 0]) / s, (m[0, 2] + m[2, 0]) / s)
    elif m[1, 1] > m[2, 2]:
        s = 2.0 * np.sqrt(1.0 + m[1, 1] - m[0, 0] - m[2, 2])
        q = ((m[0, 2] - m[2, 0]) / s, (m[0, 1] + m[1, 0]) / s, 0.25 * s, (m[1, 2] + m[2, 1]) / s)
    else:
        s = 2.0 * np.sqrt(1.0 + m[2, 2] - m[0, 0] - m[1, 1])
        q = ((m[1, 0] - m[0, 1]) / s, (m[0, 2] + m[2, 0]) / s, (m[1, 2] + m[2, 1]) / s, 0.25 * s)
    q = np.asarray(q)
    return Quaternion(q / max(np.linalg.norm(q), 1e-30))


class Matrix:
    def __init__(self, rows=None):
        rows = np.eye(4) if rows is None else rows
        self._m = np.asarray([[float(x) for x in row] for row in rows], dtype=np.float32)

    @classmethod
    def Identity(cls, size):
        return cls(np.eye(size))

    @classmethod
    def Translation(cls, vector):
        m = np.eye(4)
        m[:3, 3] = list(vector)
        return cls(m)

    @classmethod
    def LocRotScale(cls, translation, rotation, scale):
        m = np.eye(4)
        m[:3, :3] = rotation.to_matrix()._m.astype(np.float64) @ np.diag(list(scale))
        m[:3, 3] = list(translation)
        return cls(m)

    def __getitem__(self, row):
        return self._m[row]

    def __len__(self):
        return len(self._m)

    def __iter__(self):
        return iter(self._m)

    def __matmul__(self, other):
        if isinstance(other, Matrix):
            return Matrix((self._m.astype(np.float64) @ other._m.astype(np.float64)))
        v = _values(other).astype(np.float64)
        if self._m.shape == (4, 4) and len(v) == 3:
            return Vector((self._m.astype(np.float64) @ np.append(v, 1.0))[:3])
        return Vector(self._m.astype(np.float64) @ v)

    def inverted(self):
        m = self._m.astype(np.float64)
        if abs(np.linalg.det(m)) < 1e-30:
            raise ValueError('matrix does not have an inverse')
        return Matrix(np.linalg.inv(m))

    def copy(self):
        return Matrix(self._m)

    def inverted_safe(self):
        try:
            return self.inverted()
        except ValueError:
            return Matrix.Identity(len(self._m))

    def to_3x3(self):
        return Matrix(self._m[:3, :3])

    @property
    def translation(self):
        return Vector(self._m[:3, 3])

    def decompose(self):
        linear = self._m[:3, :3].astype(np.float64)
        size = np.linalg.norm(linear, axis=0)
        if np.linalg.det(linear) < 0:
            size = -size
        rotation = linear / np.where(size == 0, 1.0, size)
        return Vector(self._m[:3, 3]), _quaternion_from_matrix(rotation), Vector(size)


class CollectionObjects:
    """``scene.collection.objects``: ``link`` records the names (objects live in bpy.data.objects)."""

    def __init__(self):
        self.names = []

    def link(self, obj):
        self.names.append(obj.name)


class DriverTarget:
    """One driver variable target: Blender's default id type is OBJECT."""

    def __init__(self):
        self.id = None
        self.id_type = 'OBJECT'
        self.data_path = ''
        self.transform_type = 'LOC_X'
        self.transform_space = 'WORLD_SPACE'


class DriverVariable:
    """One driver variable (``driver.variables.new()``), a SINGLE_PROP until the importer retypes it; as in Blender, the
    two-object types (LOC_DIFF, ROTATION_DIFF) expose two targets and every other type one."""

    def __init__(self):
        self.name = 'var'
        self.type = 'SINGLE_PROP'
        self._targets = [DriverTarget(), DriverTarget()]
        self.is_name_valid = True

    @property
    def targets(self):
        return self._targets[:2] if self.type in ('LOC_DIFF', 'ROTATION_DIFF') else self._targets[:1]


class DriverVariables(list):
    def new(self):
        variable = DriverVariable()
        self.append(variable)
        return variable


class Driver:
    """A recorded driver. The fake evaluates nothing, so ``is_valid`` stays True and the driven property keeps the value
    the importer stored: every evaluated-visibility statement is established only by a real Blender run."""

    def __init__(self):
        self.type = 'SCRIPTED'
        self.expression = ''
        self.variables = DriverVariables()
        self.is_valid = True


class DriverFCurve:
    """The F-curve ``driver_add`` returns for a scalar property (array index 0)."""

    def __init__(self, data_path, index):
        self.data_path = data_path
        self.array_index = max(0, int(index))
        self.driver = Driver()


def _rna_property(identifier, kind):
    return types.SimpleNamespace(identifier=identifier, type=kind, is_enum_flag=False, array_length=0)


class KeyframePoint:
    """One key of a fake F-curve: its interpolation and handle types (``co`` and the handles live in the owner's
    arrays, as ``foreach_set`` writes them)."""

    def __init__(self, owner, index):
        object.__setattr__(self, '_owner', owner)
        object.__setattr__(self, '_index', index)

    def __getattr__(self, name):
        if name in ('interpolation', 'handle_left_type', 'handle_right_type'):
            return self._owner.modes[name][self._index]
        if name in ('co', 'handle_left', 'handle_right'):
            return tuple(float(v) for v in self._owner.fields[name][2 * self._index:2 * self._index + 2])
        raise AttributeError(name)

    def __setattr__(self, name, value):
        if name not in ('interpolation', 'handle_left_type', 'handle_right_type'):
            raise AttributeError('the fake keyframe point stores %s through foreach_set' % name)
        self._owner.modes[name][self._index] = value


class KeyframePoints:
    """FCurve.keyframe_points: ``add`` appends keys at (0, 0) with Blender's defaults (BEZIER, AUTO_CLAMPED handles);
    ``foreach_set`` / ``foreach_get`` store and return Float32 coordinates and handles."""

    def __init__(self):
        self.count = 0
        self.fields = {name: np.zeros(0, dtype=np.float32) for name in ('co', 'handle_left', 'handle_right')}
        self.modes = {'interpolation': [], 'handle_left_type': [], 'handle_right_type': []}

    def add(self, count=1):
        self.count += int(count)
        for name in self.fields:
            self.fields[name] = np.concatenate([self.fields[name], np.zeros(2 * int(count), dtype=np.float32)])
        self.modes['interpolation'] += ['BEZIER'] * int(count)
        self.modes['handle_left_type'] += ['AUTO_CLAMPED'] * int(count)
        self.modes['handle_right_type'] += ['AUTO_CLAMPED'] * int(count)

    def foreach_set(self, name, values):
        values = np.asarray(values, dtype=np.float32).reshape(-1)
        if values.size != 2 * self.count:
            raise RuntimeError('foreach_set %s: %d values for %d keys' % (name, values.size, self.count))
        self.fields[name] = values.copy()

    def foreach_get(self, name, buffer):
        _fill(buffer, self.fields[name])

    def __len__(self):
        return self.count

    def __iter__(self):
        return (KeyframePoint(self, index) for index in range(self.count))


class FCurve:
    """A keyframe F-curve. ``evaluate`` runs the harness's restatement of Blender's arithmetic
    (``blender_fcurve.evaluate``) on the stored keys, so hop D's evaluation check passes in the fake BY CONSTRUCTION
    and certifies nothing about Blender's own evaluation; only a real Blender run does."""

    def __init__(self, data_path, index=0):
        self.data_path = data_path
        self.array_index = int(index)
        self.extrapolation = 'CONSTANT'
        self.mute = False
        self.group = None
        self.keyframe_points = KeyframePoints()

    def evaluate(self, frame):
        import blender_fcurve
        points = self.keyframe_points.fields['co'].reshape(-1, 2).astype(np.float32)
        modes = list(self.keyframe_points.modes['interpolation'])
        cubic = 'BEZIER' in modes[:-1]
        curve = {'points': points, 'modes': modes,
                 'left': self.keyframe_points.fields['handle_left'].reshape(-1, 2) if cubic else None,
                 'right': self.keyframe_points.fields['handle_right'].reshape(-1, 2) if cubic else None}
        return blender_fcurve.evaluate(curve, frame)[0]


class FCurves(list):
    def new(self, data_path, index=0, action_group=''):
        curve = FCurve(data_path, index)
        self.append(curve)
        return curve


class Channelbag:
    def __init__(self, slot):
        self.slot = slot
        self.fcurves = FCurves()


class KeyframeStrip:
    """An action layer's KEYFRAME strip; readback.py's ``_rna_scalars`` lists none of its settings here."""

    bl_rna = types.SimpleNamespace(properties=[])

    def __init__(self):
        self.type = 'KEYFRAME'
        self.channelbags = []

    def channelbag(self, slot, ensure=False):
        found = next((bag for bag in self.channelbags if bag.slot is slot), None)
        if found is None and ensure:
            found = Channelbag(slot)
            self.channelbags.append(found)
        return found


class LayerStrips(list):
    def new(self, type='KEYFRAME'):  # noqa: A002 - Blender's keyword
        strip = KeyframeStrip()
        self.append(strip)
        return strip


class ActionLayer:
    bl_rna = types.SimpleNamespace(properties=[_rna_property('name', 'STRING')])

    def __init__(self, name):
        self.name = name
        self.strips = LayerStrips()


class ActionLayers(list):
    def new(self, name='Layer'):
        layer = ActionLayer(name)
        self.append(layer)
        return layer


# Blender's two-letter ID codes, the prefix of a slot identifier.
SLOT_ID_CODES = {'OBJECT': 'OB', 'KEY': 'KE', 'NODETREE': 'NT', 'MATERIAL': 'MA', 'MESH': 'ME', 'CAMERA': 'CA'}


class ActionSlot:
    def __init__(self, id_type, name):
        self.target_id_type = id_type
        self.name = name
        self.identifier = SLOT_ID_CODES.get(id_type, 'ID') + name


class ActionSlots(list):
    def new(self, id_type='OBJECT', name='Slot'):
        slot = ActionSlot(id_type, name)
        self.append(slot)
        return slot


class NlaStrip:
    """One NLA strip; its frame fields are Float32, as Blender stores them."""

    FLOAT_FIELDS = ('action_frame_start', 'action_frame_end', 'frame_start', 'frame_end')
    bl_rna = types.SimpleNamespace(properties=[_rna_property(field, 'FLOAT') for field in FLOAT_FIELDS]
                                   + [_rna_property('extrapolation', 'ENUM'), _rna_property('blend_type', 'ENUM'),
                                      _rna_property('mute', 'BOOLEAN'), _rna_property('name', 'STRING')])

    def __init__(self, name, start, action):
        self.name = name
        self.action = action
        self.action_slot = None
        self.action_frame_start = 0.0
        self.action_frame_end = 1.0
        self.frame_start = start
        self.frame_end = float(start) + 1.0
        self.extrapolation = 'HOLD'
        self.blend_type = 'REPLACE'
        self.mute = False

    def __setattr__(self, name, value):
        if name in NlaStrip.FLOAT_FIELDS:
            value = float(np.float32(value))
        object.__setattr__(self, name, value)


class NlaStrips(list):
    def new(self, name, start, action):
        strip = NlaStrip(name, start, action)
        self.append(strip)
        return strip


class NlaTrack:
    def __init__(self):
        self.name = 'NlaTrack'
        self.mute = False
        self.is_solo = False
        self.strips = NlaStrips()


class NlaTracks(list):
    def new(self, prev=None):
        track = NlaTrack()
        self.append(track)
        return track


class AnimData:
    """``id.animation_data``: drivers, the active action and slot, and NLA tracks; the scalar settings readback.py's
    ``_rna_scalars`` lists are Blender's defaults. Nothing is evaluated."""

    bl_rna = types.SimpleNamespace(properties=[_rna_property('action_blend_type', 'ENUM'),
                                               _rna_property('action_extrapolation', 'ENUM'),
                                               _rna_property('action_influence', 'FLOAT'),
                                               _rna_property('use_nla', 'BOOLEAN'),
                                               _rna_property('use_tweak_mode', 'BOOLEAN')])

    def __init__(self):
        self.action = None
        self.action_slot = None
        self.nla_tracks = NlaTracks()
        self.drivers = []
        self.action_blend_type = 'REPLACE'
        self.action_extrapolation = 'HOLD'
        self.action_influence = 1.0
        self.use_nla = True
        self.use_tweak_mode = False


class IDBlock:
    """Attributes plus ID properties (``block[name]``), as a Blender ID."""

    def __init__(self, **attributes):
        self._props = {}
        self.use_fake_user = False
        self.animation_data = None  # created by driver_add or animation_data_create
        self.__dict__.update(attributes)

    def animation_data_create(self):
        if self.animation_data is None:
            self.animation_data = AnimData()
        return self.animation_data

    def driver_add(self, path, index=-1):
        """Record a driver on this ID (the visibility construction's ``_animation_driver``); never evaluated."""
        if self.animation_data is None:
            self.animation_data = AnimData()
        curve = DriverFCurve(path, index)
        self.animation_data.drivers.append(curve)
        return curve

    def as_pointer(self):
        return id(self)

    def __getitem__(self, key):
        return self._props[key]

    def __setitem__(self, key, value):
        # Blender stores an ID property's value, not the Python object: a str subclass (import_model's RawJson)
        # becomes a plain string, a tuple a list.
        if isinstance(value, str):
            value = str(value)
        self._props[key] = list(value) if isinstance(value, tuple) else value

    def __contains__(self, key):
        return key in self._props

    def keys(self):
        return list(self._props.keys())

    def get(self, key, default=None):
        return self._props.get(key, default)


class Action(IDBlock):
    """A slotted action: slots, layers, a Float32 frame range."""

    def __init__(self, name):
        super().__init__(name=name, use_frame_range=False, frame_start=0.0, frame_end=1.0)
        self.slots = ActionSlots()
        self.layers = ActionLayers()

    def __setattr__(self, name, value):
        if name in ('frame_start', 'frame_end'):
            value = float(np.float32(value))
        object.__setattr__(self, name, value)

    @property
    def frame_range(self):
        return (self.frame_start, self.frame_end)


def _fill(buffer, values):
    values = np.asarray(values).reshape(-1)
    if isinstance(buffer, array.array):
        if len(buffer) != len(values):
            raise RuntimeError('foreach_get buffer holds %d values, %d are needed' % (len(buffer), len(values)))
        cast = float if buffer.typecode in 'fd' else int
        buffer[:] = array.array(buffer.typecode, (cast(v) for v in values.tolist()))
    else:
        buffer[...] = values.reshape(buffer.shape)


class Element:
    def __init__(self, owner, index):
        object.__setattr__(self, '_owner', owner)
        object.__setattr__(self, '_index', index)

    def __getattr__(self, name):
        values = self._owner.field(name)
        width = self._owner.width(name)
        if width == 1:
            value = values[self._index]
            return bool(value) if values.dtype == bool else value.item()
        return tuple(values[self._index * width:(self._index + 1) * width].tolist())


class Elements:
    """A bpy_prop_collection of elements with typed fields (``foreach_set`` / ``foreach_get`` / iteration)."""

    WIDTHS = {'co': 3, 'vector': None, 'color': 4, 'color_srgb': 4, 'uv': 2}

    def __init__(self, count=0, defaults=None, widths=None):
        self.count = count
        self.fields = {}
        self.defaults = defaults or {}
        self.widths = widths or {}

    def add(self, count):
        self.count += count

    def __len__(self):
        return self.count

    def __iter__(self):
        return (Element(self, i) for i in range(self.count))

    def width(self, name):
        if name in self.widths:
            return self.widths[name]
        if name in self.fields and self.count:
            return max(1, len(self.fields[name]) // self.count)
        return 1

    def foreach_set(self, name, values):
        data = np.array(values).reshape(-1).copy()
        self.fields[name] = data
        if self.count and name not in self.widths:
            self.widths[name] = max(1, len(data) // self.count)

    def field(self, name):
        if name in self.fields:
            return self.fields[name]
        if name in self.defaults:
            return self.defaults[name](self)
        raise KeyError('field %s was never written' % name)

    def foreach_get(self, name, buffer):
        _fill(buffer, self.field(name))


class Attribute:
    def __init__(self, name, data_type, domain, count, internal=False):
        self.name = name
        self.data_type = data_type
        self.domain = domain
        self.is_internal = internal
        self.is_required = False
        width = {'FLOAT_VECTOR': 3, 'FLOAT_COLOR': 4, 'BYTE_COLOR': 4, 'FLOAT2': 2, 'INT32_2D': 2}.get(data_type, 1)
        self.data = Elements(count, widths={'vector': width, 'color': width, 'color_srgb': width, 'value': width})
        self._bytes = None

    def store_color_srgb(self):
        """Eight-bit storage: the written floats become bytes (round half up, clamped) and read back as byte / 255."""
        if self.data_type == 'BYTE_COLOR' and 'color_srgb' in self.data.fields:
            values = self.data.fields['color_srgb'].astype(np.float64)
            stored = np.clip(np.floor(values * 255.0 + 0.5), 0, 255)
            self.data.fields['color_srgb'] = (stored.astype(np.float32) / np.float32(255.0)).astype(np.float32)


class AttributeGroup:
    def __init__(self, mesh):
        self.mesh = mesh
        self.items = []

    def domain_size(self, domain):
        return {'POINT': len(self.mesh.vertices), 'CORNER': len(self.mesh.loops), 'FACE': len(self.mesh.polygons),
                'EDGE': len(self.mesh.edges)}[domain]

    def new(self, name, data_type, domain):
        existing = {a.name for a in self.items}
        unique = name
        counter = 1
        while unique in existing:
            unique = '%s.%03d' % (name, counter)
            counter += 1
        attribute = Attribute(unique, data_type, domain, self.domain_size(domain))
        self.items.append(attribute)
        if unique == 'custom_normal' and data_type == 'FLOAT_VECTOR' and domain == 'CORNER':
            # Blender 5's own custom-normal storage (import_model.py writes it since Shared da616d4).
            self.mesh.has_custom_normals = True
        return attribute

    def remove(self, attribute):
        self.items.remove(attribute)

    def get(self, name):
        return next((a for a in self.items if a.name == name), None)

    def __iter__(self):
        return iter(list(self.items))

    def __len__(self):
        return len(self.items)


class ColorAttributes:
    def __init__(self, mesh):
        self.mesh = mesh
        self.active_color = None
        self.render_color_index = -1
        self.bl_rna = types.SimpleNamespace(properties={'active_color_index': None, 'render_color_index': None})

    def _colors(self):
        return [a for a in self.mesh.attributes.items if a.data_type in ('BYTE_COLOR', 'FLOAT_COLOR') and a.domain in ('POINT', 'CORNER')]

    def new(self, name, data_type, domain):
        attribute = self.mesh.attributes.new(name, data_type, domain)
        if self.active_color is None:
            self.active_color = attribute
            self.render_color_index = len(self._colors()) - 1
        return attribute

    def __iter__(self):
        return iter(self._colors())

    def __len__(self):
        return len(self._colors())

    @property
    def active_color_index(self):
        colors = self._colors()
        return colors.index(self.active_color) if self.active_color in colors else -1

    @active_color_index.setter
    def active_color_index(self, index):
        self.active_color = self._colors()[index]


class UVLayer:
    def __init__(self, name, attribute, active):
        self.name = name
        self.uv = attribute.data
        self.active = active
        self.active_render = active


class UVLayers:
    def __init__(self, mesh):
        self.mesh = mesh
        self.items = []

    def new(self, name='UVMap', do_init=True):
        attribute = self.mesh.attributes.new(name, 'FLOAT2', 'CORNER')
        layer = UVLayer(attribute.name, attribute, not self.items)
        self.items.append(layer)
        return layer

    def __iter__(self):
        return iter(list(self.items))

    def __len__(self):
        return len(self.items)


def _loop_totals(polygons):
    mesh = polygons.mesh
    starts = polygons.fields.get('loop_start')
    if starts is None:
        return np.zeros(len(polygons), dtype=np.int64)
    ends = np.append(starts[1:], len(mesh.loops))
    return (ends - starts).astype(np.int64)


def _all_false(elements):
    return np.zeros(len(elements), dtype=bool)


def _all_zero(elements):
    return np.zeros(len(elements), dtype=np.int64)


class Polygons(Elements):
    def __init__(self, mesh):
        super().__init__(0, defaults={'loop_total': _loop_totals, 'use_smooth': _all_false, 'material_index': _all_zero})
        self.mesh = mesh


class ShapeKeyBlock:
    def __init__(self, name, data, relative):
        self.name = name
        self.data = data
        self.relative_key = relative or self
        self.value = 0.0
        self.mute = False
        self.slider_min = 0.0
        self.slider_max = 1.0
        self.vertex_group = ''
        self.interpolation = 'KEY_LINEAR'

    def path_from_id(self, prop):
        """As Blender: the block name quoted with BLI_str_escape (backslash and double quote escaped)."""
        escaped = self.name.replace(chr(92), chr(92) * 2).replace('"', chr(92) + '"')
        return 'key_blocks["%s"].%s' % (escaped, prop)


class Key(IDBlock):
    """A shape-key datablock, named as Blender names them (Key, Key.001, ...) within one fake process."""

    created = 0

    def __init__(self):
        name = 'Key' if Key.created == 0 else 'Key.%03d' % Key.created
        Key.created += 1
        super().__init__(name=name, key_blocks=[], use_relative=True, reference_key=None, eval_time=0.0)


class Mesh(IDBlock):
    def __init__(self, name):
        super().__init__(name=name, users=1, vertices=Elements(widths={'co': 3}), loops=Elements(),
                         edges=Elements(), materials=[], shape_keys=None, has_custom_normals=False)
        self.polygons = Polygons(self)
        self.attributes = AttributeGroup(self)
        self.color_attributes = ColorAttributes(self)
        self.uv_layers = UVLayers(self)
        self._custom = None

    def update(self, calc_edges=False):
        for attribute in self.attributes.items:
            attribute.store_color_srgb()

    def normals_split_custom_set(self, corner):
        corner = np.asarray(corner, dtype=np.float64).reshape(-1, 3)
        length = np.linalg.norm(corner, axis=1, keepdims=True)
        normalized = np.where(length > 0, corner / np.where(length > 0, length, 1.0), np.array([[0.0, 0.0, 1.0]]))
        self._custom = normalized.astype(np.float32)
        self.has_custom_normals = True

    @property
    def corner_normals(self):
        values = self._custom
        attribute = self.attributes.get('custom_normal')
        if values is None and attribute is not None and attribute.domain == 'CORNER':
            corner = attribute.data.fields['vector'].astype(np.float64).reshape(-1, 3)
            length = np.linalg.norm(corner, axis=1, keepdims=True)
            values = np.where(length > 0, corner / np.where(length > 0, length, 1.0), np.array([[0.0, 0.0, 1.0]])).astype(np.float32)
        if values is None:
            values = np.tile(np.float32([0, 0, 1]), (len(self.loops), 1))
        collection = Elements(len(self.loops), widths={'vector': 3})
        collection.fields['vector'] = np.asarray(values, dtype=np.float32).reshape(-1)
        return collection

    def shape_key_add(self, name='Key', from_mix=True):
        if self.shape_keys is None:
            self.shape_keys = Key()
        key = self.shape_keys
        existing = {block.name for block in key.key_blocks}
        unique, counter = name, 1
        while unique in existing:
            unique = '%s.%03d' % (name, counter)
            counter += 1
        data = Elements(len(self.vertices), widths={'co': 3})
        data.fields['co'] = np.array(self.vertices.field('co'), dtype=np.float32)
        block = ShapeKeyBlock(unique, data, key.reference_key)
        key.key_blocks.append(block)
        if key.reference_key is None:
            key.reference_key = block
            block.relative_key = block
        return block


class Material(IDBlock):
    def __init__(self, name):
        super().__init__(name=name, surface_render_method='DITHERED', use_backface_culling=False,
                         use_backface_culling_shadow=False, use_transparent_shadow=False, pass_index=0,
                         diffuse_color=[0.8, 0.8, 0.8, 1.0], node_tree=None)
        self._use_nodes = False

    @property
    def use_nodes(self):
        return self._use_nodes

    @use_nodes.setter
    def use_nodes(self, value):
        """Enabling nodes gives a material Blender's default tree (a Principled BSDF into a Material Output) when it has
        none; import_model._build_material removes every node and builds its own graph."""
        self._use_nodes = bool(value)
        if self._use_nodes and self.node_tree is None:
            tree = ShaderNodeTree('Shader Nodetree')
            principled = tree.nodes.new('ShaderNodeBsdfPrincipled')
            output = tree.nodes.new('ShaderNodeOutputMaterial')
            tree.links.new(principled.outputs['BSDF'], output.inputs['Surface'])
            self.node_tree = tree


FLT_MAX = float(np.finfo(np.float32).max)


class Camera(IDBlock):
    """bpy.types.Camera as import_model._make_cameras writes it: the projection fields stored in Float32, as Blender's
    RNA stores them, behind the hard ranges ``_camera_scalar`` reads (``bl_rna.properties[name].hard_min/hard_max``).
    The ranges are Blender's RNA definitions as recalled (lens and sensor at least 1, clip planes at least 1e-6, the
    orthographic scale positive), NOT measured here. readback.py dumps no camera datablock, so nothing stored here
    reaches a hop D comparison: the lens fields are established only by a real Blender run with a dump that has them."""

    FLOAT_FIELDS = ('lens', 'sensor_height', 'sensor_width', 'ortho_scale', 'clip_start', 'clip_end')
    bl_rna = types.SimpleNamespace(properties={
        'lens': types.SimpleNamespace(hard_min=1.0, hard_max=FLT_MAX),
        'sensor_height': types.SimpleNamespace(hard_min=1.0, hard_max=FLT_MAX),
        'sensor_width': types.SimpleNamespace(hard_min=1.0, hard_max=FLT_MAX),
        'ortho_scale': types.SimpleNamespace(hard_min=float(np.finfo(np.float32).tiny), hard_max=FLT_MAX),
        'clip_start': types.SimpleNamespace(hard_min=1e-6, hard_max=FLT_MAX),
        'clip_end': types.SimpleNamespace(hard_min=1e-6, hard_max=FLT_MAX)})

    def __init__(self, name):
        super().__init__(name=name, type='PERSP', sensor_fit='AUTO', lens=50.0, sensor_height=24.0, sensor_width=36.0,
                         ortho_scale=6.0, clip_start=0.1, clip_end=1000.0, users=0)

    def __setattr__(self, name, value):
        if name in Camera.FLOAT_FIELDS:
            value = float(np.float32(value))
        object.__setattr__(self, name, value)


class Image(IDBlock):
    def __init__(self, name, path=None, data=None):
        super().__init__(name=name, source='FILE', file_format='PNG', filepath_raw=path or '', packed_file=None,
                         colorspace_settings=types.SimpleNamespace(name='sRGB'), alpha_mode='STRAIGHT', size=[0, 0],
                         channels=4, depth=32, is_float=False)
        self._data = data
        if data is not None:
            self.file_format, self.size = _image_format(data)

    @property
    def pixels(self):
        return _PixelBuffer(self.size[0] * self.size[1] * 4)

    def pack(self):
        if self._data is None:
            raise RuntimeError('image %s has no file data to pack' % self.name)
        self.packed_file = types.SimpleNamespace(size=len(self._data), data=bytes(self._data))


class _PixelBuffer:
    """Image.pixels as far as the fake can know it: Blender's float RGBA buffer LENGTH from the header dimensions.

    The fake decodes no pixels, so any value read raises instead of inventing data.
    """

    def __init__(self, length):
        self._length = length

    def __len__(self):
        return self._length

    def __getitem__(self, index):
        raise NotImplementedError('the fake decodes no pixel values')

    def foreach_get(self, target):
        raise NotImplementedError('the fake decodes no pixel values')


def _image_format(data):
    """(file_format, [width, height]) as Blender would report it; DDX and unknown data load with no size."""
    if data[:8] == b'\x89PNG\r\n\x1a\n':
        import struct
        width, height = struct.unpack('>II', data[16:24])
        return 'PNG', [width, height]
    if data[:4] == b'DDS ':
        import struct
        height, width = struct.unpack('<II', data[12:20])
        return 'DDS', [width, height]
    return 'PNG', [0, 0]


class GroupSocket:
    """One socket of a geometry node group's interface; Blender numbers their identifiers Socket_0, Socket_1, ..."""

    def __init__(self, name, in_out, socket_type, identifier):
        self.name, self.in_out, self.socket_type, self.identifier = name, in_out, socket_type, identifier


class GroupInterface:
    def __init__(self):
        self.items = []

    def new_socket(self, name, in_out='INPUT', socket_type='NodeSocketFloat'):
        socket = GroupSocket(name, in_out, socket_type, 'Socket_%d' % len(self.items))
        self.items.append(socket)
        return socket


class GeometrySockets:
    """A geometry node's inputs or outputs: any name is created on first use (the fake records links, evaluates none)."""

    def __init__(self, node):
        self.node = node
        self.items = {}

    def __getitem__(self, name):
        return self.items.setdefault(name, types.SimpleNamespace(node=self.node, name=name, identifier=name))


class CaptureItems(list):
    def new(self, socket_type, name):
        item = types.SimpleNamespace(socket_type=socket_type, name=name)
        self.append(item)
        return item


class GeometryNode:
    """A node of a geometry node group: its type, inputs and outputs by name, and whatever settings the importer
    assigns (domain, mode, capture items)."""

    def __init__(self, kind):
        self.bl_idname = kind
        self.name = kind
        self.inputs = GeometrySockets(self)
        self.outputs = GeometrySockets(self)
        self.capture_items = CaptureItems()


class GeometryNodes(list):
    def new(self, kind):
        node = GeometryNode(kind)
        self.append(node)
        return node


class GeometryLinks(list):
    def new(self, output, input_socket):
        link = types.SimpleNamespace(from_socket=output, to_socket=input_socket)
        self.append(link)
        return link


class NodeGroup(IDBlock):
    """bpy.data.node_groups.new(name, type) for a GeometryNodeTree: the importer's reflected-face graph, recorded only.
    readback.py dumps ShaderNodeTree groups alone (``ShaderNodeTree`` below), so nothing here reaches a hop D comparison
    but the modifier naming it."""

    def __init__(self, name, kind='GeometryNodeTree'):
        super().__init__(name=name, bl_idname=kind, interface=GroupInterface(), nodes=GeometryNodes(), links=GeometryLinks())


# --------------------------------------------------------------------------------------------------------------------
# Shader node trees: what import_model._build_material and its graph helpers (_Graph, _sample_binding,
# _wrap_sampler_group, _channel_function_group, _new_rgba_mix, _principled_closure) call; recorded, never evaluated
# --------------------------------------------------------------------------------------------------------------------

class NodeSocket:
    """bpy.types.NodeSocket, for import_model._is_socket (``ShaderSocket`` is one)."""


_INTERFACE_SOCKET_TYPES = {'NodeSocketFloat': 'VALUE', 'NodeSocketVector': 'VECTOR', 'NodeSocketColor': 'RGBA',
                           'NodeSocketShader': 'SHADER'}
_SOCKET_DEFAULTS = {'VALUE': 0.0, 'VECTOR': (0.0, 0.0, 0.0), 'RGBA': (0.0, 0.0, 0.0, 1.0)}
_MIX_ANY = ('FLOAT', 'VECTOR', 'RGBA')

# bl_idname -> (inputs [(identifier, name, type, default, data types or None)], outputs [(identifier, name, type, data
# types or None)]): Blender 5.x's socket layout as RECALLED (identifiers as Blender names them: a repeated name takes
# _001, _002, a Mix socket its data type), not measured here. ``data types`` lists the Mix data types a socket is enabled
# for (``_enabled_socket`` picks the enabled one). Only what the importer's material code reaches is modeled; any other
# node type raises, so a package that needs one fails in the fake rather than passing on an invented node.
_P = (0.8, 0.8, 0.8, 1.0)
_W = (1.0, 1.0, 1.0, 1.0)
SHADER_NODE_SOCKETS = {
    'ShaderNodeTexImage': ([('Vector', 'Vector', 'VECTOR', None, None)],
                           [('Color', 'Color', 'RGBA', None), ('Alpha', 'Alpha', 'VALUE', None)]),
    'ShaderNodeUVMap': ([], [('UV', 'UV', 'VECTOR', None)]),
    'ShaderNodeAttribute': ([], [('Color', 'Color', 'RGBA', None), ('Vector', 'Vector', 'VECTOR', None),
                                 ('Fac', 'Fac', 'VALUE', None), ('Alpha', 'Alpha', 'VALUE', None)]),
    'ShaderNodeMapping': ([('Vector', 'Vector', 'VECTOR', None, None), ('Location', 'Location', 'VECTOR', None, None),
                           ('Rotation', 'Rotation', 'VECTOR', None, None), ('Scale', 'Scale', 'VECTOR', (1.0, 1.0, 1.0), None)],
                          [('Vector', 'Vector', 'VECTOR', None)]),
    'ShaderNodeMath': ([('Value', 'Value', 'VALUE', 0.5, None), ('Value_001', 'Value', 'VALUE', 0.5, None),
                        ('Value_002', 'Value', 'VALUE', 0.5, None)], [('Value', 'Value', 'VALUE', None)]),
    'ShaderNodeVectorMath': ([('Vector', 'Vector', 'VECTOR', None, None), ('Vector_001', 'Vector', 'VECTOR', None, None),
                              ('Vector_002', 'Vector', 'VECTOR', None, None), ('Scale', 'Scale', 'VALUE', 1.0, None)],
                             [('Vector', 'Vector', 'VECTOR', None), ('Value', 'Value', 'VALUE', None)]),
    'ShaderNodeSeparateXYZ': ([('Vector', 'Vector', 'VECTOR', None, None)],
                              [('X', 'X', 'VALUE', None), ('Y', 'Y', 'VALUE', None), ('Z', 'Z', 'VALUE', None)]),
    'ShaderNodeCombineXYZ': ([('X', 'X', 'VALUE', None, None), ('Y', 'Y', 'VALUE', None, None), ('Z', 'Z', 'VALUE', None, None)],
                             [('Vector', 'Vector', 'VECTOR', None)]),
    'ShaderNodeClamp': ([('Value', 'Value', 'VALUE', 1.0, None), ('Min', 'Min', 'VALUE', 0.0, None),
                         ('Max', 'Max', 'VALUE', 1.0, None)], [('Result', 'Result', 'VALUE', None)]),
    'ShaderNodeMix': ([('Factor_Float', 'Factor', 'VALUE', 0.5, _MIX_ANY), ('Factor_Vector', 'Factor', 'VECTOR', (0.5, 0.5, 0.5), ()),
                       ('A_Float', 'A', 'VALUE', 0.0, ('FLOAT',)), ('B_Float', 'B', 'VALUE', 0.0, ('FLOAT',)),
                       ('A_Vector', 'A', 'VECTOR', None, ('VECTOR',)), ('B_Vector', 'B', 'VECTOR', None, ('VECTOR',)),
                       ('A_Color', 'A', 'RGBA', (0.5, 0.5, 0.5, 1.0), ('RGBA',)), ('B_Color', 'B', 'RGBA', (0.5, 0.5, 0.5, 1.0), ('RGBA',))],
                      [('Result_Float', 'Result', 'VALUE', ('FLOAT',)), ('Result_Vector', 'Result', 'VECTOR', ('VECTOR',)),
                       ('Result_Color', 'Result', 'RGBA', ('RGBA',))]),
    'ShaderNodeValue': ([], [('Value', 'Value', 'VALUE', None)]),
    'ShaderNodeVertexColor': ([], [('Color', 'Color', 'RGBA', None), ('Alpha', 'Alpha', 'VALUE', None)]),
    'ShaderNodeBsdfPrincipled': ([(name, name, kind, default, None) for name, kind, default in (
        ('Base Color', 'RGBA', _P), ('Metallic', 'VALUE', 0.0), ('Roughness', 'VALUE', 0.5), ('IOR', 'VALUE', 1.5),
        ('Alpha', 'VALUE', 1.0), ('Normal', 'VECTOR', None), ('Weight', 'VALUE', 0.0), ('Diffuse Roughness', 'VALUE', 0.0),
        ('Subsurface Weight', 'VALUE', 0.0), ('Subsurface Radius', 'VECTOR', (1.0, 0.2, 0.1)), ('Subsurface Scale', 'VALUE', 0.05),
        ('Subsurface IOR', 'VALUE', 1.4), ('Subsurface Anisotropy', 'VALUE', 0.0), ('Specular IOR Level', 'VALUE', 0.5),
        ('Specular Tint', 'RGBA', _W), ('Anisotropic', 'VALUE', 0.0), ('Anisotropic Rotation', 'VALUE', 0.0),
        ('Tangent', 'VECTOR', None), ('Transmission Weight', 'VALUE', 0.0), ('Coat Weight', 'VALUE', 0.0),
        ('Coat Roughness', 'VALUE', 0.03), ('Coat IOR', 'VALUE', 1.5), ('Coat Tint', 'RGBA', _W), ('Coat Normal', 'VECTOR', None),
        ('Sheen Weight', 'VALUE', 0.0), ('Sheen Roughness', 'VALUE', 0.5), ('Sheen Tint', 'RGBA', _W),
        ('Emission Color', 'RGBA', _W), ('Emission Strength', 'VALUE', 0.0), ('Thin Film Thickness', 'VALUE', 0.0),
        ('Thin Film IOR', 'VALUE', 1.33))], [('BSDF', 'BSDF', 'SHADER', None)]),
    'ShaderNodeEmission': ([('Color', 'Color', 'RGBA', _W, None), ('Strength', 'Strength', 'VALUE', 1.0, None),
                            ('Weight', 'Weight', 'VALUE', 0.0, None)], [('Emission', 'Emission', 'SHADER', None)]),
    'ShaderNodeBsdfTransparent': ([('Color', 'Color', 'RGBA', _W, None), ('Weight', 'Weight', 'VALUE', 0.0, None)],
                                  [('BSDF', 'BSDF', 'SHADER', None)]),
    'ShaderNodeMixShader': ([('Fac', 'Fac', 'VALUE', 0.5, None), ('Shader', 'Shader', 'SHADER', None, None),
                             ('Shader_001', 'Shader', 'SHADER', None, None)], [('Shader', 'Shader', 'SHADER', None)]),
    'ShaderNodeAddShader': ([('Shader', 'Shader', 'SHADER', None, None), ('Shader_001', 'Shader', 'SHADER', None, None)],
                            [('Shader', 'Shader', 'SHADER', None)]),
    'ShaderNodeOutputMaterial': ([('Surface', 'Surface', 'SHADER', None, None), ('Volume', 'Volume', 'SHADER', None, None),
                                  ('Displacement', 'Displacement', 'VECTOR', None, None),
                                  ('Thickness', 'Thickness', 'VALUE', 0.0, None)], []),
}
# The settings readback.py dumps or the importer assigns, at Blender's defaults.
SHADER_NODE_SETTINGS = {
    'ShaderNodeTexImage': {'image': None, 'interpolation': 'Linear', 'extension': 'REPEAT', 'projection': 'FLAT'},
    'ShaderNodeUVMap': {'uv_map': '', 'from_instancer': False},
    'ShaderNodeAttribute': {'attribute_name': '', 'attribute_type': 'GEOMETRY'},
    'ShaderNodeMapping': {'vector_type': 'POINT'},
    'ShaderNodeMath': {'operation': 'ADD', 'use_clamp': False},
    'ShaderNodeVectorMath': {'operation': 'ADD'},
    'ShaderNodeClamp': {'clamp_type': 'MINMAX'},
    'ShaderNodeMix': {'data_type': 'FLOAT', 'blend_type': 'MIX', 'clamp_factor': True, 'clamp_result': False,
                      'factor_mode': 'UNIFORM'},
    'ShaderNodeVertexColor': {'layer_name': ''},
    'ShaderNodeOutputMaterial': {'target': 'ALL', 'is_active_output': True},
}
SHADER_NODE_NAMES = {'ShaderNodeTexImage': 'Image Texture', 'ShaderNodeUVMap': 'UV Map', 'ShaderNodeAttribute': 'Attribute',
                     'ShaderNodeMapping': 'Mapping', 'ShaderNodeMath': 'Math', 'ShaderNodeVectorMath': 'Vector Math',
                     'ShaderNodeSeparateXYZ': 'Separate XYZ', 'ShaderNodeCombineXYZ': 'Combine XYZ', 'ShaderNodeClamp': 'Clamp',
                     'ShaderNodeMix': 'Mix', 'ShaderNodeValue': 'Value', 'ShaderNodeVertexColor': 'Color Attribute',
                     'ShaderNodeBsdfPrincipled': 'Principled BSDF', 'ShaderNodeEmission': 'Emission',
                     'ShaderNodeBsdfTransparent': 'Transparent BSDF', 'ShaderNodeMixShader': 'Mix Shader',
                     'ShaderNodeAddShader': 'Add Shader', 'ShaderNodeOutputMaterial': 'Material Output',
                     'ShaderNodeGroup': 'Group', 'NodeGroupInput': 'Group Input', 'NodeGroupOutput': 'Group Output'}


def _socket_value(kind, value):
    """A socket default as Blender's RNA stores it: Float32 components, a vector of 3 and a color of 4 (a sequence of
    another length is refused, as Blender refuses it)."""
    if kind == 'VALUE':
        return float(np.float32(value))
    count = 3 if kind == 'VECTOR' else 4
    components = [float(np.float32(component)) for component in value]
    if len(components) != count:
        raise ValueError('a %s socket takes %d components, not %d' % (kind, count, len(components)))
    return components


class ShaderSocket(NodeSocket):
    """One node socket (a ``bpy.types.NodeSocket``, so import_model._is_socket recognizes it): identifier, name, type, a
    Float32 default (none on a SHADER socket, as in Blender), the linked flag the tree's links maintain, and ``enabled``
    following the Mix node's data type where Blender switches sockets."""

    def __init__(self, node, identifier, name, kind, default=None, is_output=False, data_types=None):
        self.node = node
        self.identifier = identifier
        self.name = name
        self.type = kind
        self.is_output = is_output
        self.is_linked = False
        self.data_types = data_types
        if kind != 'SHADER':
            self._default = _socket_value(kind, _SOCKET_DEFAULTS[kind] if default is None else default)

    @property
    def enabled(self):
        return self.data_types is None or getattr(self.node, 'data_type', None) in self.data_types

    @property
    def default_value(self):
        if self.type == 'SHADER':
            raise AttributeError('a shader socket has no default_value')
        return self._default

    @default_value.setter
    def default_value(self, value):
        if self.type == 'SHADER':
            raise AttributeError('a shader socket has no default_value')
        self._default = _socket_value(self.type, value)

    def path_from_id(self, prop='default_value'):
        sockets = list(self.node.outputs if self.is_output else self.node.inputs)
        position = next(index for index, socket in enumerate(sockets) if socket is self)
        return 'nodes["%s"].%s[%d].%s' % (self.node.name, 'outputs' if self.is_output else 'inputs', position, prop)


class ShaderSockets(list):
    """node.inputs / node.outputs: by position, or by name (the first socket of that name, as Blender looks one up), then
    by identifier."""

    def __getitem__(self, key):
        if isinstance(key, str):
            found = self.get(key)
            if found is None:
                raise KeyError('no socket %r' % (key,))
            return found
        return list.__getitem__(self, key)

    def get(self, key, default=None):
        for socket in self:
            if socket.name == key:
                return socket
        for socket in self:
            if socket.identifier == key:
                return socket
        return default


class ShaderNode:
    """One shader node: bl_idname, name, label, mute, location, the sockets Blender gives the type
    (``SHADER_NODE_SOCKETS``; a group node's come from its tree's interface when ``node_tree`` is set, a group input's or
    output's from its own tree's interface), the settings of ``SHADER_NODE_SETTINGS`` and custom properties
    (``node[name]``, which readback.py does not dump)."""

    def __init__(self, tree, kind):
        if kind not in SHADER_NODE_SOCKETS and kind not in ('ShaderNodeGroup', 'NodeGroupInput', 'NodeGroupOutput'):
            raise RuntimeError('fake_bpy has no shader node model for %s; a package that needs it fails in the fake' % kind)
        self._props = {}
        self.tree = tree
        self.bl_idname = kind
        self.name = SHADER_NODE_NAMES.get(kind, kind)
        self.label = ''
        self.mute = False
        self.location = (0.0, 0.0)
        self.__dict__['_node_tree'] = None
        for key, value in SHADER_NODE_SETTINGS.get(kind, {}).items():
            setattr(self, key, value)
        self.inputs, self.outputs = ShaderSockets(), ShaderSockets()
        if kind == 'NodeGroupInput':
            self.outputs.extend(self._interface_sockets(tree.interface, 'INPUT', True))
        elif kind == 'NodeGroupOutput':
            self.inputs.extend(self._interface_sockets(tree.interface, 'OUTPUT', False))
        elif kind in SHADER_NODE_SOCKETS:
            inputs, outputs = SHADER_NODE_SOCKETS[kind]
            self.inputs.extend(ShaderSocket(self, identifier, name, socket_kind, default, False, data_types)
                               for identifier, name, socket_kind, default, data_types in inputs)
            self.outputs.extend(ShaderSocket(self, identifier, name, socket_kind, None, True, data_types)
                                for identifier, name, socket_kind, data_types in outputs)

    def _interface_sockets(self, interface, in_out, is_output):
        return [ShaderSocket(self, item.identifier, item.name, _INTERFACE_SOCKET_TYPES.get(item.socket_type, 'VALUE'), None,
                             is_output) for item in interface.items if item.in_out == in_out]

    @property
    def node_tree(self):
        return self.__dict__.get('_node_tree')

    @node_tree.setter
    def node_tree(self, tree):
        """A group node takes its sockets from the group's interface, as Blender rebuilds them."""
        if self.bl_idname != 'ShaderNodeGroup':
            raise AttributeError('only a group node has a node_tree')
        self.__dict__['_node_tree'] = tree
        self.inputs = ShaderSockets(self._interface_sockets(tree.interface, 'INPUT', False) if tree is not None else [])
        self.outputs = ShaderSockets(self._interface_sockets(tree.interface, 'OUTPUT', True) if tree is not None else [])

    def __setitem__(self, key, value):
        self._props[key] = value

    def __getitem__(self, key):
        return self._props[key]

    def __contains__(self, key):
        return key in self._props

    def get(self, key, default=None):
        return self._props.get(key, default)

    def keys(self):
        return list(self._props)


class ShaderNodes(list):
    """tree.nodes: ``new(type)`` with Blender's unique default names, ``remove`` (dropping the node's links), ``clear``."""

    def __init__(self, tree):
        super().__init__()
        self.tree = tree

    def new(self, kind):
        node = ShaderNode(self.tree, kind)
        taken = {existing.name for existing in self}
        base, counter = node.name, 1
        while node.name in taken:
            node.name = '%s.%03d' % (base, counter)
            counter += 1
        self.append(node)
        return node

    def remove(self, node):
        for link in [link for link in self.tree.links if link.from_node is node or link.to_node is node]:
            self.tree.links.remove(link)
        index = next(position for position, existing in enumerate(self) if existing is node)
        del self[index]

    def clear(self):
        for node in list(self):
            self.remove(node)

    def get(self, name, default=None):
        return next((node for node in self if node.name == name), default)


class ShaderLink:
    def __init__(self, from_socket, to_socket):
        self.from_node, self.from_socket = from_socket.node, from_socket
        self.to_node, self.to_socket = to_socket.node, to_socket
        self.is_valid = True
        self.is_muted = False


class ShaderLinks(list):
    """tree.links: ``new(output, input)`` links an output to an input of the same tree, replacing the input's existing
    link (a shader input takes one), and keeps both sockets' ``is_linked``."""

    def __init__(self, tree):
        super().__init__()
        self.tree = tree

    def new(self, output, input_socket, verify_limits=True):
        if (not isinstance(output, ShaderSocket) or not isinstance(input_socket, ShaderSocket) or not output.is_output
                or input_socket.is_output or output.node.tree is not self.tree or input_socket.node.tree is not self.tree):
            raise RuntimeError('links.new takes an output and an input socket of nodes in this tree')
        for link in [link for link in self if link.to_socket is input_socket]:
            self.remove(link)
        link = ShaderLink(output, input_socket)
        self.append(link)
        output.is_linked = input_socket.is_linked = True
        return link

    def remove(self, link):
        index = next(position for position, existing in enumerate(self) if existing is link)
        del self[index]
        link.to_socket.is_linked = any(other.to_socket is link.to_socket for other in self)
        link.from_socket.is_linked = any(other.from_socket is link.from_socket for other in self)


class ShaderNodeTree(IDBlock):
    """A ShaderNodeTree: a material's node tree (``Material.use_nodes``) or a node group
    (``bpy.data.node_groups.new(name, 'ShaderNodeTree')``, with its ``interface``), which readback.py dumps."""

    def __init__(self, name):
        super().__init__(name=name, bl_idname='ShaderNodeTree', interface=GroupInterface())
        self.nodes = ShaderNodes(self)
        self.links = ShaderLinks(self)

    def get_output_node(self, target):
        return next((node for node in self.nodes if node.bl_idname == 'ShaderNodeOutputMaterial'
                     and node.target in ('ALL', target) and node.is_active_output), None)


def _new_node_group(name, kind='ShaderNodeTree'):
    """bpy.data.node_groups.new(name, type): a shader group the importer builds its sampler and sRGB groups in, or the
    recorded geometry group of the reflected-face construction."""
    return ShaderNodeTree(name) if kind == 'ShaderNodeTree' else NodeGroup(name, kind)


class Modifier:
    """One object modifier: name, type, display flags, the node group of a NODES modifier and its input values
    (``modifier[socket identifier]``). ``driver_add`` records the driver on the owning object, at the modifier-relative
    path Blender gives it (``modifiers["<name>"]<path>``)."""

    def __init__(self, owner, name, kind):
        self.owner = owner
        self.name = name
        self.type = kind
        self.show_viewport = True
        self.show_render = True
        self.object = None
        self.node_group = None
        self._inputs = {}

    def __setitem__(self, key, value):
        self._inputs[key] = value

    def __getitem__(self, key):
        return self._inputs[key]

    def driver_add(self, path, index=-1):
        escaped = self.name.replace(chr(92), chr(92) * 2).replace('"', chr(92) + '"')
        return self.owner.driver_add('modifiers["%s"]%s' % (escaped, path), index)


class Modifiers(list):
    """Object.modifiers: ``new(name, type)`` appends a modifier, as import_model's depth bias and reflected faces call it."""

    def __init__(self, owner=None):
        super().__init__()
        self.owner = owner

    def new(self, name, type):  # noqa: A002 - Blender's keyword
        modifier = Modifier(self.owner, name, type)
        self.append(modifier)
        return modifier


class Constraint:
    """One object constraint: name, type, mute, influence and target, plus whatever settings the importer assigns
    (readback.py dumps the settings it lists when present)."""

    def __init__(self, kind):
        self.type, self.name, self.mute, self.influence, self.target, self.space_object = kind, kind.title(), False, 1.0, None, None


class Constraints(list):
    """Object.constraints: ``new(type)`` appends a constraint, as import_model's billboard and anchor code call it."""

    def new(self, kind):
        constraint = Constraint(kind)
        self.append(constraint)
        return constraint


class Components(list):
    """A stored float vector with Blender's x / y / z component attributes (Object.location and scale; the typed facing
    helpers set ``location.z`` and ``scale[axis]``)."""

    x = property(lambda self: self[0], lambda self, value: self.__setitem__(0, float(value)))
    y = property(lambda self: self[1], lambda self, value: self.__setitem__(1, float(value)))
    z = property(lambda self: self[2], lambda self, value: self.__setitem__(2, float(value)))


class Object(IDBlock):
    def __init__(self, name, data=None, kind=None):
        default_kind = 'MESH' if isinstance(data, Mesh) else ('CAMERA' if isinstance(data, Camera) else 'EMPTY')
        super().__init__(name=name, data=data, type=kind or default_kind, parent=None,
                         parent_type='OBJECT', parent_bone='', matrix_local=_identity(), matrix_parent_inverse=_identity(),
                         matrix_world=_identity(), rotation_mode='QUATERNION',
                         hide_viewport=False, hide_render=False, hide_select=False,
                         empty_display_type='PLAIN_AXES', users_collection=[], constraints=Constraints(),
                         vertex_groups=[])
        self.modifiers = Modifiers(self)
        self.location = (0.0, 0.0, 0.0)
        self.scale = (1.0, 1.0, 1.0)

    @property
    def location(self):
        return self.__dict__['_location']

    @location.setter
    def location(self, value):
        self.__dict__['_location'] = Components(float(component) for component in value)

    @property
    def scale(self):
        return self.__dict__['_scale']

    @scale.setter
    def scale(self, value):
        self.__dict__['_scale'] = Components(float(component) for component in value)

    @property
    def material_slots(self):
        materials = self.data.materials if isinstance(self.data, Mesh) else []
        return [types.SimpleNamespace(material=m) for m in materials]

    def shape_key_add(self, name='Key', from_mix=True):
        return self.data.shape_key_add(name=name, from_mix=from_mix)

    def evaluated_get(self, depsgraph):
        """The fake has no dependency graph: an object's evaluated state IS its stored state.

        So import_model's evaluated-output certifications (root precision, bind projections, rest channels) pass in
        the fake by construction and certify nothing about Blender's evaluation; only real Blender runs do.
        """
        if not isinstance(depsgraph, Depsgraph):
            raise TypeError('evaluated_get requires the context dependency graph')
        return self


class Depsgraph:
    """bpy.context.evaluated_depsgraph_get(): an opaque token; the fake evaluates nothing (see Object.evaluated_get)."""


class ViewLayer:
    """bpy.context.view_layer: ``update()`` is a no-op (no dependency graph); ``objects.active`` is stored only."""

    def __init__(self):
        self.objects = types.SimpleNamespace(active=None)
        self.updates = 0

    def update(self):
        self.updates += 1


class NamedCollection:
    """bpy.data.<kind>: iteration, ``new`` with unique names, ``get``, ``remove``."""

    def __init__(self, factory=None):
        self.items = []
        self.factory = factory

    def unique(self, name):
        existing = {item.name for item in self.items}
        unique, counter = name, 1
        while unique in existing:
            unique = '%s.%03d' % (name, counter)
            counter += 1
        return unique

    def new(self, name, *args, **kwargs):
        item = self.factory(self.unique(name), *args, **kwargs)
        self.items.append(item)
        return item

    def link(self, item):
        item.name = self.unique(item.name)
        self.items.append(item)
        return item

    def get(self, name):
        return next((item for item in self.items if item.name == name), None)

    def remove(self, item, do_unlink=True):
        self.items.remove(item)

    def __iter__(self):
        return iter(list(self.items))

    def __len__(self):
        return len(self.items)


class Images(NamedCollection):
    def load(self, filepath, check_existing=False):
        with open(filepath, 'rb') as f:
            data = f.read()
        return self.link(Image(os.path.basename(filepath), filepath, data))


class LayerCollection:
    def __init__(self, name):
        self.name = name
        self.exclude = False
        self.hide_viewport = False
        self.holdout = False
        self.indirect_only = False
        self.is_visible = True
        self.children = []


class Scene(IDBlock):
    def __init__(self, name='Scene'):
        super().__init__(name=name,
                         unit_settings=types.SimpleNamespace(system='METRIC', scale_length=1.0, length_unit='METERS',
                                                             system_rotation='DEGREES', mass_unit='KILOGRAMS',
                                                             time_unit='SECONDS', temperature_unit='KELVIN'),
                         view_settings=types.SimpleNamespace(view_transform='AgX', look='None', exposure=0.0, gamma=1.0),
                         display_settings=types.SimpleNamespace(display_device='sRGB'), frame_start=1, frame_end=250,
                         frame_current=1, render=types.SimpleNamespace(fps=24, fps_base=1.0), timeline_markers=[],
                         collection=types.SimpleNamespace(name='Scene Collection', objects=CollectionObjects(), children=[]),
                         view_layers=[types.SimpleNamespace(layer_collection=LayerCollection('Scene Collection'))])
        self._data = None

    def frame_set(self, frame, subframe=0.0):
        """Set the current frame and evaluate NOTHING. In Blender, frame_set evaluates the active actions and drivers
        at that frame; whether those values reach the datablocks the importer then saves is what hop D's two-candidate
        visibility comparison leaves open, and only a real Blender run shows it. The fake keeps what the importer
        stored (the hop D self-check's animated package starts its first clip at the authored rest wherever hop D's
        static checks expect the first clip's frame-0 pose, so the two coincide there)."""
        self.frame_current = int(frame)

    @property
    def objects(self):
        return list(self._data.objects) if self._data is not None else []


def _new_object(name, data=None, kind=None):
    return Object(name, data, kind)


class Text(IDBlock):
    """Persistent UTF-8-compatible Text observations; no editor or Blender allocation is simulated."""

    def __init__(self, name):
        super().__init__(name=name)
        self._body = ''

    def write(self, text):
        self._body += text

    def clear(self):
        self._body = ''

    def as_string(self):
        return self._body

    @property
    def lines(self):
        return [types.SimpleNamespace(body=line) for line in self._body.split('\n')]


class Data:
    """bpy.data."""

    def __init__(self):
        self.objects = NamedCollection(_new_object)
        self.meshes = NamedCollection(Mesh)
        self.materials = NamedCollection(Material)
        self.images = Images(Image)
        self.node_groups = NamedCollection(_new_node_group)
        self.actions = NamedCollection(Action)
        self.cameras = NamedCollection(Camera)
        self.collections = NamedCollection()
        self.texts = NamedCollection(Text)
        self.scenes = NamedCollection(Scene)
        scene = self.scenes.new('Scene')
        scene._data = self
        self.filepath = ''

    @property
    def scene(self):
        return self.scenes.items[0]

    @property
    def shape_keys(self):
        """bpy.data.shape_keys: every mesh's Key block, its ``user`` the mesh."""
        keys = []
        for mesh in self.meshes:
            if mesh.shape_keys is not None:
                mesh.shape_keys.user = mesh
                keys.append(mesh.shape_keys)
        return keys


class Ops:
    """bpy.ops with the calls the scripts make: open/save a fake .blend, factory settings, and the glTF importer."""

    def __init__(self, module, gltf_importer=None):
        self._module = module
        self.wm = types.SimpleNamespace(open_mainfile=self._open, read_factory_settings=self._factory,
                                        save_as_mainfile=self._save)
        self.import_scene = types.SimpleNamespace(gltf=lambda filepath, **kwargs: gltf_importer(self._module, filepath))
        self.object = types.SimpleNamespace(select_all=lambda **kwargs: {'FINISHED'}, delete=lambda **kwargs: {'FINISHED'})

    def _open(self, filepath, load_ui=False):
        self._module.data = load_fake_blend(filepath)
        self._module.data.filepath = filepath
        self._module.context.scene = self._module.data.scene
        return {'FINISHED'}

    def _factory(self, use_empty=True):
        self._module.data = Data()
        self._module.context.scene = self._module.data.scene
        return {'FINISHED'}

    def _save(self, filepath, compress=True, check_existing=False, copy=False):
        save_fake_blend(self._module.data, filepath)
        return {'FINISHED'}


def save_fake_blend(data, path):
    with open(path, 'wb') as f:
        f.write(FAKE_BLEND_MAGIC)
        pickle.dump(data, f, protocol=pickle.HIGHEST_PROTOCOL)


def load_fake_blend(path):
    with open(path, 'rb') as f:
        if f.read(len(FAKE_BLEND_MAGIC)) != FAKE_BLEND_MAGIC:
            raise RuntimeError('%s is not a fake .blend written by fake_blender.py' % path)
        data = pickle.load(f)
    data.scene._data = data
    return data


def install(gltf_importer=None):
    """Create the fake ``bpy``, ``mathutils`` and ``addon_utils`` modules in sys.modules and return ``bpy``."""
    bpy = types.ModuleType('bpy')
    bpy.app = types.SimpleNamespace(version=VERSION, version_string=VERSION_STRING)
    bpy.types = types.SimpleNamespace(NodeSocket=NodeSocket, Bone=None)
    bpy.data = Data()
    depsgraph = Depsgraph()
    bpy.context = types.SimpleNamespace(scene=bpy.data.scene, view_layer=ViewLayer(),
                                        evaluated_depsgraph_get=lambda: depsgraph)
    bpy.ops = Ops(bpy, gltf_importer)
    mathutils = types.ModuleType('mathutils')
    mathutils.Matrix, mathutils.Quaternion, mathutils.Vector = Matrix, Quaternion, Vector
    addon_utils = types.ModuleType('addon_utils')
    addon_utils.enable = lambda name, default_set=False: types.SimpleNamespace(__name__=name)
    sys.modules['bpy'] = bpy
    sys.modules['mathutils'] = mathutils
    sys.modules['addon_utils'] = addon_utils
    return bpy


def load_module(path, name):
    """Execute a Shared script as a module under the installed fake modules (its top level runs; main does not)."""
    import importlib.util
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module

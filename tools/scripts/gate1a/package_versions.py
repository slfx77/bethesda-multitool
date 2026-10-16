# SPDX-License-Identifier: 0BSD
"""The Blender package manifest across versions 2 to 18 as this harness reads it: which versions the reader admits,
which top-level members it knows, which record each version from 8 on adds, what a package of a version must and must
not carry, and the shape rules of the records that have no counterpart in the exact dump.

Read, never imported or executed, from Shared canonical main 78c4ef42 (Media.Blender): the version constants and their
doc comments (``Package/BlenderPackageManifest.cs`` lines 63-134), the builder's version choice
(``Package/BlenderPackageManifestBuilder.cs`` lines 136-187: one if / else-if ladder whose HIGHEST satisfied rung names
the version, so a version-N package carries rung N's record, may carry a lower rung's and never a higher rung's), the
record types (``BlenderPackageNodeManifest``, ``BlenderPackageSkinManifest``, ``BlendArmatureStaticBounds``,
``BlendRootPrecision``, ``BlendArmatureRestChannels``, ``BlendNativeHierarchyLayout``, ``BlendGranny2RestMetadata``) and
the importer's admission (``Python/import_model.py``: ``_check_manifest``, ``_evaluation_version``,
``_animation_native_layout``, ``_animation_hierarchy_bounds``, ``_armature_static_bounds``,
``_armature_static_palette``, ``_armature_static_root``, ``_armature_static_channel``). The survey the rules follow is
``TestOutput/gate-harness-manifest-20261003/SHARED-MANIFEST.md``. Every rule is restated here in this harness's own
terms, so the oracle can disagree with the writer.

Version 18 is an orthogonal clearcoat wrapper: constructionVersion names its unchanged
2-to-17 protocol. Both the outer version and that protocol are retained; v18 does not
imply v17 hierarchy records. The additions are restated from pinned Shared 1d2b9f18
(BlenderPackageManifest, its builder and material mapper, BlendClearcoat).

Two kinds of trouble stay apart, as the gate policy wants:

* ``admit`` raises ``OracleError`` for what the READER cannot read: a version outside 2 to 18, or a top-level member it
  does not know (a later revision must fail loudly, never pass with a member silently ignored).
* ``version_problems`` returns the ARTIFACT's problems as mismatches, which hop C reports as a FAIL of the sample: a
  record the version requires and the package lacks, a record above the version, an evaluation layout or a spelling
  the writer never produces, a nonfinite number. Versions 2 to 7 keep the reader's own admission
  (``package_reader`` raises for them exactly as before); for them only the records of versions 8 to 17 are refused
  here, which no writer of those versions could emit.
"""

import math

import package_clearcoat
import struct

import numpy as np

from gate1a_common import Mismatch, OracleError

FIRST_VERSION = 2
LAST_VERSION = 18
# The first version whose record this harness compares with the dump (package_records); versions 2 to 7 are read as
# before.
FIRST_RECORD_VERSION = 8

VERSION_NAMES = {
    2: 'static',
    3: 'bind projection',
    4: 'numeric animation',
    5: 'retained facing declarations',
    6: 'typed facing',
    7: 'reflected faces',
    8: 'palette native states',
    9: 'hidden rest visibility',
    10: 'cameras',
    11: 'source transmission',
    12: 'animation source metadata',
    13: 'explicit native hierarchy layout',
    14: 'static armature bounds',
    15: 'normal transport',
    16: 'measured root',
    17: 'measured rest channels',
    18: 'independent clearcoat with explicit prior construction protocol',
}

# Every member of manifest.json: the manifest record's positional members and its four init-only members
# (BlenderPackageManifest.cs lines 38-61 and 122-134).
TOP_LEVEL_MEMBERS = frozenset((
    'packageVersion', 'name', 'sourceFormat', 'sourceIdentity', 'units', 'basis', 'root', 'layerSelection',
    'defaultScene', 'scenes', 'nodes', 'meshes', 'materials', 'images', 'samplers', 'skins', 'layerSets',
    'nativeStates', 'animationCount', 'fidelity', 'extras', 'animations', 'animationSources', 'reflectedFaces',
    'cameras', 'evaluationVersion', 'constructionVersion', 'sourceSnapshotSchemaVersion', 'sourceSnapshotPath',
))

# The record each version from 8 on adds: (family, version, where a required-record mismatch is reported, what it is).
FAMILIES = (
    ('palette', 8, 'nativeStates', 'a nativeStates row whose target kind is Palette'),
    ('visibility', 9, 'nodes/visible', 'a node whose rest visibility is written false'),
    ('cameras', 10, 'cameras', 'the cameras[] table (and nodes[].camera attachments)'),
    ('transmission', 11, 'materials/source/transmission', 'a material source transmissionFactor or a Transmission source layer'),
    ('sources', 12, 'animationSources', 'animationSources[] (one record per original clip)'),
    ('layout', 13, 'nodes/directMatrix', 'nodes[].directMatrix (and nodes[].granny2Transform)'),
    ('bounds', 14, 'skins/staticBounds', 'skins[].staticBounds'),
    ('normals', 15, 'meshes/primitives/normalInfluences', 'meshes[].primitives[].normalInfluences'),
    ('root', 16, 'skins/staticBounds/evaluatedRoot', 'skins[].staticBounds.evaluatedRoot'),
    ('channels', 17, 'skins/staticBounds/restChannels', 'skins[].staticBounds.restChannels'),
)
FAMILY_VERSION = {family: version for family, version, _, _ in FAMILIES}
FAMILY_WHERE = {family: where for family, _, where, _ in FAMILIES}
FAMILY_TEXT = {family: text for family, _, _, text in FAMILIES}
VERSION_FAMILY = {version: family for family, version, _, _ in FAMILIES}

# The thirteen SceneElementKind names a target may carry (Core SceneElementKind.cs; Camera and Palette are the last).
ELEMENT_KINDS = ('Document', 'Scene', 'Node', 'Mesh', 'Primitive', 'Material', 'Image', 'Sampler', 'Skin', 'Animation',
                 'MorphTarget', 'Palette', 'Camera')
REFLECTION_RULES = ('AuthoredFront', 'DrawnWinding')
# The only non-Standard world composition a node may name (Core SceneWorldComposition.cs); Standard is never written.
WORLD_COMPOSITIONS = ('Granny1Pc53',)

# The native hierarchy evidence version 13 requires: one row per node (BlendNativeHierarchyLayout.RequireFidelity, the
# importer's _animation_hierarchy_bounds).
HIERARCHY_FEATURE = 'transform/world-composition'
HIERARCHY_REASON = 'node-world-composition-bounded'
HIERARCHY_UNIT = 'matrix-component'

# skins[].staticBounds members (BlendArmatureStaticBounds' serialized properties; evaluatedRoot from version 16,
# restChannels at 17).
BOUND_MEMBERS = ('skinIndex', 'optionScale', 'jointNodeIndices', 'restMinimum', 'restMaximum', 'helperMinimum',
                 'helperMaximum')
MAXIMUM_JOINTS = 65536
# A measured root lane may differ from the package root by max(1, largest root magnitude) * 1e-6, raised to the next
# double; an identity root, and the four lanes of the last column, allow no difference (BlendRootPrecision.Context).
ROOT_NORMALIZED_ERROR = 1e-6
F32_MAX = float(np.finfo(np.float32).max)

GRANNY2_MEMBERS = frozenset(('version', 'policy', 'execution', 'matrixConvention', 'scalarEncoding', 'components',
                             'precision', 'frameBits'))
GRANNY2_CONSTANTS = (('version', 1), ('policy', 'GRANNY2_2_4_0_10_NATIVE_FRAME'), ('execution', 'sourceMetadataOnly'),
                     ('matrixConvention', 'RowVector'), ('scalarEncoding', 'Float32Int32Bits'))


def version_label(version):
    return '%d (%s)' % (version, VERSION_NAMES.get(version, 'unknown'))


# ------------------------------------------------------------------------------------------------------- admission
def admit(manifest):
    """The package version, or OracleError when the reader cannot read the manifest at all: a version outside 2 to 18
    (an integer JSON number, never a bool), or a top-level member this reader does not know."""
    if not isinstance(manifest, dict):
        raise OracleError('manifest.json is not a JSON object')
    version = manifest.get('packageVersion')
    if isinstance(version, bool) or not isinstance(version, int) or not FIRST_VERSION <= version <= LAST_VERSION:
        raise OracleError('package version %r; the reader knows 2 to 18' % (version,))
    unknown = sorted(str(key) for key in manifest if key not in TOP_LEVEL_MEMBERS)
    if unknown:
        raise OracleError('manifest member(s) %s unknown to the reader (package version %d): a later package revision '
                          'needs a reader that knows it, never one that ignores the member' % (', '.join(unknown), version))
    # This orthogonal retention declaration does not change the native package version.
    # Historical packages omit BOTH fields. A partial/null/unknown declaration is never legacy.
    snapshot_declaration(manifest)
    construction_version(manifest)
    return version


def construction_version(manifest):
    """V18 wraps exactly one existing protocol; an unknown wrapper is never a hierarchy version."""
    version = manifest.get('packageVersion')
    construction = manifest.get('constructionVersion')
    if version == 18 and type(version) is int:
        if type(construction) is not int or not FIRST_VERSION <= construction <= 17:
            raise OracleError('package version 18 requires constructionVersion integer 2 to 17, not %r' % (construction,))
        return construction
    if 'constructionVersion' in manifest:
        raise OracleError('constructionVersion is only written on package version 18')
    return version


def snapshot_declaration(manifest, required=False):
    """Known original-document carrier declaration, or None only for a genuinely absent legacy pair."""
    present = ('sourceSnapshotSchemaVersion' in manifest, 'sourceSnapshotPath' in manifest)
    if not any(present) and not required:
        return None
    if (not all(present) or type(manifest.get('sourceSnapshotSchemaVersion')) is not int
            or manifest['sourceSnapshotSchemaVersion'] != 1
            or manifest.get('sourceSnapshotPath') != 'source/model-document.json'):
        raise OracleError('original source snapshot requires schema 1 and path source/model-document.json')
    return manifest['sourceSnapshotPath']


# --------------------------------------------------------------------------------------------------------- helpers
def is_int(value):
    """An exact JSON integer (a bool is not one)."""
    return isinstance(value, int) and not isinstance(value, bool)


def is_number(value):
    return isinstance(value, (int, float)) and not isinstance(value, bool)


def finite(value):
    return is_number(value) and math.isfinite(value)


def objects(value):
    """(index, member) for every object member of a JSON list; a list that is not one yields nothing."""
    if not isinstance(value, list):
        return []
    return [(index, item) for index, item in enumerate(value) if isinstance(item, dict)]


def member(value, key):
    """value[key] when value is an object, else None."""
    return value.get(key) if isinstance(value, dict) else None


def float32_exact(value):
    """A finite number inside Float32 range whose double is exactly a Float32 value."""
    return finite(value) and abs(value) <= F32_MAX and float(np.float32(value)) == float(value)


def int32_bits(value):
    """The signed 32-bit pattern of value rounded to Float32 (C# BitConverter.SingleToInt32Bits)."""
    return struct.unpack('<i', struct.pack('<f', float(np.float32(value))))[0]


def float32_image(low, high):
    """(smallest Float32 >= low, largest Float32 <= high): the lane contains a stored Float32 when the first is not above
    the second."""
    first = np.float32(low)
    if float(first) < low:
        first = np.nextafter(first, np.float32(np.inf))
    last = np.float32(high)
    if float(last) > high:
        last = np.nextafter(last, np.float32(-np.inf))
    return float(first), float(last)


def nodes_of(manifest):
    nodes = manifest.get('nodes')
    return nodes if isinstance(nodes, list) else []


def skins_of(manifest):
    skins = manifest.get('skins')
    return skins if isinstance(skins, list) else []


def primitives_of(manifest):
    """(mesh index, primitive index, primitive) for every primitive object."""
    out = []
    for mesh_index, mesh in objects(manifest.get('meshes')):
        for primitive_index, primitive in objects(mesh.get('primitives')):
            out.append((mesh_index, primitive_index, primitive))
    return out


def transmission_places(material, material_index):
    """Where a material source declares transmission: a non-null source transmissionFactor or a Transmission layer."""
    places = []
    source = member(material, 'source')
    if not isinstance(source, dict):
        return places
    if source.get('transmissionFactor') is not None:
        places.append('materials/%d/source/transmissionFactor' % material_index)
    for layer_index, layer in objects(source.get('layers')):
        if layer.get('role') == 'Transmission':
            places.append('materials/%d/source/layers/%d' % (material_index, layer_index))
    return places


# ------------------------------------------------------------------------------------------------------ footprints
def footprints(manifest):
    """{family: [place, ...]}: every place a version-8-to-17 record (or its member) appears in the manifest. A member
    counts whatever its value: a member above the package's version is refused even when it holds a default."""
    found = {family: [] for family, _, _, _ in FAMILIES}
    for index, row in objects(manifest.get('nativeStates')):
        if member(row.get('target'), 'kind') == 'Palette':
            found['palette'].append('nativeStates/%d' % index)
    if 'cameras' in manifest:
        found['cameras'].append('cameras')
    for index, node in objects(manifest.get('nodes')):
        if 'visible' in node:
            found['visibility'].append('nodes/%d/visible' % index)
        if 'camera' in node:
            found['cameras'].append('nodes/%d/camera' % index)
        for key in ('directMatrix', 'granny2Transform'):
            if key in node:
                found['layout'].append('nodes/%d/%s' % (index, key))
    for index, material in objects(manifest.get('materials')):
        found['transmission'] += transmission_places(material, index)
    if 'animationSources' in manifest:
        found['sources'].append('animationSources')
    for index, skin in objects(manifest.get('skins')):
        if 'staticBounds' in skin:
            found['bounds'].append('skins/%d/staticBounds' % index)
            bounds = skin['staticBounds']
            if isinstance(bounds, dict):
                if 'evaluatedRoot' in bounds:
                    found['root'].append('skins/%d/staticBounds/evaluatedRoot' % index)
                if 'restChannels' in bounds:
                    found['channels'].append('skins/%d/staticBounds/restChannels' % index)
    for mesh_index, primitive_index, primitive in primitives_of(manifest):
        if 'normalInfluences' in primitive:
            found['normals'].append('meshes/%d/primitives/%d/normalInfluences' % (mesh_index, primitive_index))
    return found


def summary(manifest):
    """{family: count of places} for the receipt."""
    return {family: len(places) for family, places in footprints(manifest).items()}


# ------------------------------------------------------------------------------------------------- version problems
def version_problems(manifest, version):
    """The manifest-only problems of a package of ``version`` (a list of Mismatch, empty when the manifest holds what
    its version requires and nothing above it). Versions 2 to 7: only records of versions 8 to 17 are refused."""
    problems = package_clearcoat.version_problems(manifest, version)
    version = construction_version(manifest)
    found = footprints(manifest)
    for family, minimum, _, text in FAMILIES:
        if version < minimum and found[family]:
            places = found[family]
            problems.append(Mismatch(places[0], 'forbidden', '%s requires package version %d or later; the package is version %d '
                                     '(%d place(s): %s)' % (text, minimum, version, len(places), ', '.join(places[:4]))))
    if version < FIRST_RECORD_VERSION:
        return problems + (nonfinite_problems(manifest) if manifest.get('packageVersion') == 18 else [])
    problems += required_problems(manifest, version, found)
    problems += evaluation_problems(manifest, version)
    problems += spelling_problems(manifest)
    problems += nonfinite_problems(manifest)
    return problems


def required_problems(manifest, version, found):
    """The records a version-8-to-17 package must carry: its own rung's record, and from 12 on the records of the rungs
    a higher version builds on (13 keeps 12's sources whenever a clip exists; 14 to 17 imply 13's explicit layout; 16 and
    17 keep 14's bounds; 17 keeps 16's root)."""
    out = []

    def need(family, present, detail):
        if not present:
            out.append(Mismatch(FAMILY_WHERE[family], 'required', 'version %d requires %s; %s' % (version, FAMILY_TEXT[family], detail)))

    nodes = [node for _, node in objects(manifest.get('nodes'))]
    skins = skins_of(manifest)
    bounded = [skin.get('staticBounds') for _, skin in objects(skins) if isinstance(skin.get('staticBounds'), dict)]
    if version == 8:
        need('palette', found['palette'], 'the package has none')
    if version == 9:
        need('visibility', any(node.get('visible') is False for node in nodes), 'no node is written hidden')
    if version == 10:
        need('cameras', isinstance(manifest.get('cameras'), list) and bool(manifest['cameras']), 'the package declares no camera')
    if version == 11:
        need('transmission', found['transmission'], 'no material source declares it')
    if version >= 12:
        count = manifest.get('animationCount')
        sources = manifest.get('animationSources')
        if not is_int(count) or count < 0:
            out.append(Mismatch('animationCount', 'required', 'version %d requires an integer animationCount, not %r' % (version, count)))
        elif count == 0:
            if version == 12:
                out.append(Mismatch('animationCount', 'required', 'version 12 is the rung of a document with clips; animationCount is 0'))
            elif 'animationSources' in manifest or manifest.get('animations'):
                out.append(Mismatch('animationSources', 'forbidden', 'animationCount 0: a static version %d package carries no '
                                    'animation source and no executable clip' % version))
        else:
            need('sources', isinstance(sources, list) and len(sources) == count,
                 'animationCount %d but %s' % (count, 'no animationSources' if sources is None else '%d source record(s)' % len(sources)
                                                if isinstance(sources, list) else 'animationSources is %r' % type(sources).__name__))
    if version >= 13:
        need('layout', any(node.get('directMatrix') is True for node in nodes), 'no node is written directMatrix true')
    if version >= 14:
        need('bounds', bool(skins) and len(bounded) == len(skins),
             '%d of %d skin(s) carry an object staticBounds (at least one skin is required)' % (len(bounded), len(skins)))
    if version == 15:
        need('normals', found['normals'], 'no primitive declares normal influences')
    if version >= 16:
        rooted = [bounds for bounds in bounded if 'evaluatedRoot' in bounds]
        need('root', bool(bounded) and len(rooted) == len(skins), '%d of %d skin(s) carry one' % (len(rooted), len(skins)))
    if version == 17:
        channelled = [bounds for bounds in bounded if 'restChannels' in bounds]
        need('channels', bool(bounded) and len(channelled) == len(skins), '%d of %d skin(s) carry them' % (len(channelled), len(skins)))
    return out


def evaluation_problems(manifest, version):
    """evaluationVersion (the stream layout: 2 static, 3 bind projection, 4 numeric animation or native hierarchy) is
    required from version 5 on; 13 to 17 require 4; executable clips require 4; 3 is exactly the layout of a bind
    projection; a bind projection never sits beside static bounds; a reflectedFaces declaration names a known rule."""
    out = []
    evaluation = manifest.get('evaluationVersion')
    skins = [skin for _, skin in objects(manifest.get('skins'))]
    projected = [index for index, skin in objects(manifest.get('skins')) if skin.get('bindProjection') is not None]
    if not is_int(evaluation) or evaluation not in (2, 3, 4):
        out.append(Mismatch('evaluationVersion', 'required', 'package version %d names its stream layout in evaluationVersion '
                            '2, 3 or 4; the manifest has %r' % (version, evaluation)))
    else:
        if version >= 13 and evaluation != 4:
            out.append(Mismatch('evaluationVersion', 'value', 'version %d (explicit native layout) requires evaluationVersion 4, '
                                'not %d' % (version, evaluation)))
        if manifest.get('animations') and evaluation != 4:
            out.append(Mismatch('evaluationVersion', 'value', 'executable clips require evaluationVersion 4, not %d' % evaluation))
        if bool(projected) != (evaluation == 3):
            out.append(Mismatch('evaluationVersion', 'value', 'evaluationVersion 3 is exactly the layout of a bind projection: '
                                '%d of %d skin(s) carry one and evaluationVersion is %d' % (len(projected), len(skins), evaluation)))
    if version >= 14 and projected:
        out.append(Mismatch('skins/%d/bindProjection' % projected[0], 'forbidden', 'static armature bounds exclude a bind projection'))
    reflected = manifest.get('reflectedFaces')
    if reflected is not None and member(reflected, 'rule') not in REFLECTION_RULES:
        out.append(Mismatch('reflectedFaces', 'value', 'a reflectedFaces declaration names rule AuthoredFront or DrawnWinding, '
                            'not %r' % (reflected,)))
    return out


def spelling_problems(manifest):
    """Spellings the writer never produces: a written visible other than false, directMatrix other than true, a
    worldComposition other than Granny1Pc53 (Standard is omitted), a node camera that is not a nonnegative integer, an
    empty cameras / animationSources / animations list (each is omitted when empty), a source record without
    outputAnimationIndex (written even when null), a target kind outside SceneElementKind."""
    out = []
    for index, node in objects(manifest.get('nodes')):
        if 'visible' in node and node['visible'] is not False:
            out.append(Mismatch('nodes/%d/visible' % index, 'spelling', 'the writer writes visible only as false (visible is '
                                'the default and is omitted); found %r' % (node['visible'],)))
        if 'directMatrix' in node and node['directMatrix'] is not True:
            out.append(Mismatch('nodes/%d/directMatrix' % index, 'spelling', 'the writer writes directMatrix only as true; '
                                'found %r' % (node['directMatrix'],)))
        if 'worldComposition' in node and node['worldComposition'] not in WORLD_COMPOSITIONS:
            out.append(Mismatch('nodes/%d/worldComposition' % index, 'spelling', 'a written worldComposition names a non-Standard '
                                'policy (%s); found %r' % (', '.join(WORLD_COMPOSITIONS), node['worldComposition'])))
        if 'camera' in node and (not is_int(node['camera']) or node['camera'] < 0):
            out.append(Mismatch('nodes/%d/camera' % index, 'spelling', 'a node camera is a nonnegative camera index; found %r'
                                % (node['camera'],)))
    for key in ('cameras', 'animationSources', 'animations'):
        if key in manifest and (not isinstance(manifest[key], list) or not manifest[key]):
            out.append(Mismatch(key, 'spelling', 'the writer omits %s when it has no entry; found %r' % (key, manifest[key])))
    for index, source in objects(manifest.get('animationSources')):
        if 'outputAnimationIndex' not in source:
            out.append(Mismatch('animationSources/%d' % index, 'spelling', 'outputAnimationIndex is always written (null for a '
                                'clip without an executable output); it is absent'))
    for collection in ('nativeStates', 'fidelity'):
        for index, row in objects(manifest.get(collection)):
            kind = member(row.get('target'), 'kind')
            if kind not in ELEMENT_KINDS:
                out.append(Mismatch('%s/%d/target' % (collection, index), 'spelling', 'target kind %r is not a SceneElementKind '
                                    'name' % (kind,)))
                break
    return out


def nonfinite_problems(manifest, limit=4):
    """Every manifest number is finite: the writer refuses a nonfinite value (its number converters), so a NaN or an
    infinity (which Python's json reader accepts as NaN / Infinity tokens) marks a file no writer produced."""
    out = []
    stack = [('$', manifest)]
    while stack and len(out) < limit:
        path, value = stack.pop()
        if isinstance(value, dict):
            for key, item in value.items():
                stack.append(('%s/%s' % (path, key), item))
        elif isinstance(value, list):
            for index, item in enumerate(value):
                stack.append(('%s/%d' % (path, index), item))
        elif isinstance(value, float) and not math.isfinite(value):
            out.append(Mismatch(path[2:] or '$', 'number', 'a nonfinite number %r; the writer refuses nonfinite values' % value))
    return out


# ------------------------------------------------------------------------- shape rules (records without a dump twin)
def hierarchy_row_problems(manifest):
    """Version 13's hierarchy evidence: exactly one transform/world-composition row per node, each targeting that Node
    alone, not pending, Approximated with reason node-world-composition-bounded, bounds in matrix-component units with
    finite 0 <= observedError <= maximumError. Returns (problems, row count). The bounds are the writer's measurement;
    no dump field restates them, so they are shape-checked, not compared."""
    out = []
    nodes = nodes_of(manifest)
    seen = {}
    rows = [(index, row) for index, row in objects(manifest.get('fidelity')) if row.get('featureId') == HIERARCHY_FEATURE]
    for index, row in rows:
        where = 'fidelity/%d (%s)' % (index, HIERARCHY_FEATURE)
        target = row.get('target') if isinstance(row.get('target'), dict) else {}
        node = target.get('index')
        if (target.get('kind') != 'Node' or not is_int(node) or not 0 <= node < len(nodes)
                or target.get('primitiveIndex') is not None or target.get('morphTargetIndex') is not None):
            out.append(Mismatch(where, 'target', 'a hierarchy row targets one existing Node and nothing below it; target %r' % (target,)))
            continue
        if node in seen:
            out.append(Mismatch(where, 'duplicate', 'node %d already has hierarchy row %d' % (node, seen[node])))
            continue
        seen[node] = index
        if row.get('pending') or row.get('outcome') != 'Approximated' or row.get('reasonCode') != HIERARCHY_REASON \
                or row.get('boundsUnit') != HIERARCHY_UNIT:
            out.append(Mismatch(where, 'outcome', 'a hierarchy row is a settled Approximated %s row in %s units; got pending %r, '
                                'outcome %r, reason %r, unit %r' % (HIERARCHY_REASON, HIERARCHY_UNIT, row.get('pending'),
                                                                   row.get('outcome'), row.get('reasonCode'), row.get('boundsUnit'))))
            continue
        maximum, observed = row.get('maximumError'), row.get('observedError')
        if not (finite(maximum) and finite(observed) and 0 <= observed <= maximum):
            out.append(Mismatch(where, 'bounds', 'a hierarchy bound needs finite 0 <= observedError <= maximumError; got %r and %r'
                                % (observed, maximum)))
    missing = [index for index in range(len(nodes)) if index not in seen]
    if missing:
        out.append(Mismatch('fidelity (%s)' % HIERARCHY_FEATURE, 'rows', 'no hierarchy row for node(s) %s of %d' % (missing[:8], len(nodes))))
    return out, len(rows)


def granny2_problems(value, where):
    """The source-only Granny 2 rest frame object: exactly its eight members, the constant declarations, components a
    3-bit mask, precision Pc24 or Pc53, frameBits sixteen int32 encodings of finite Float32 values."""
    if not isinstance(value, dict) or set(value) != GRANNY2_MEMBERS:
        return [Mismatch(where, 'shape', 'granny2Transform has exactly the members %s; got %r'
                         % (sorted(GRANNY2_MEMBERS), sorted(value) if isinstance(value, dict) else value))]
    for key, expected in GRANNY2_CONSTANTS:
        if value.get(key) != expected or (key == 'version' and not is_int(value.get(key))):
            return [Mismatch(where + '/' + key, 'shape', 'expected %r, got %r' % (expected, value.get(key)))]
    if not is_int(value['components']) or not 0 <= value['components'] <= 7:
        return [Mismatch(where + '/components', 'shape', 'a 3-bit component mask, not %r' % (value['components'],))]
    if value['precision'] not in ('Pc24', 'Pc53'):
        return [Mismatch(where + '/precision', 'shape', 'Pc24 or Pc53, not %r' % (value['precision'],))]
    bits = value['frameBits']
    if not isinstance(bits, list) or len(bits) != 16 or any(not is_int(b) or not -(2 ** 31) <= b < 2 ** 31 or (b & 0x7f800000) == 0x7f800000
                                                         for b in bits):
        return [Mismatch(where + '/frameBits', 'shape', 'sixteen int32 encodings of finite Float32 values, not %r' % (bits,))]
    return []


def static_bound_problems(manifest, version):
    """Version 14 to 17 skins[].staticBounds, shape and package consistency (the bound values are a Blender readback the
    dump cannot restate): exactly its members, skinIndex the skin's position, optionScale equal to root.optionScale and
    positive, jointNodeIndices equal to the skin's joints (1 to 65,536 unique existing nodes), and four palettes of one
    sixteen-lane row per joint whose lanes are finite, ordered, inside Float32 range, exactly affine at the border (lanes
    3, 7, 11 are [0, 0] and lane 15 is [1, 1]) and contain at least one Float32 value. Returns the problems."""
    out = []
    nodes = nodes_of(manifest)
    root = manifest.get('root') if isinstance(manifest.get('root'), dict) else {}
    allowed = set(BOUND_MEMBERS) | {'evaluatedRoot', 'restChannels'}
    for skin_index, skin in objects(manifest.get('skins')):
        bounds = skin.get('staticBounds')
        if bounds is None:
            continue
        where = 'skins/%d/staticBounds' % skin_index
        if not isinstance(bounds, dict):
            out.append(Mismatch(where, 'shape', 'staticBounds is an object, not %r' % type(bounds).__name__))
            continue
        unknown = sorted(set(bounds) - allowed)
        missing = [key for key in BOUND_MEMBERS if key not in bounds]
        if unknown or missing:
            out.append(Mismatch(where, 'shape', 'unknown member(s) %s, missing member(s) %s' % (unknown, missing)))
            continue
        if not is_int(bounds['skinIndex']) or bounds['skinIndex'] != skin_index:
            out.append(Mismatch(where + '/skinIndex', 'value', 'skinIndex %r on skin %d' % (bounds['skinIndex'], skin_index)))
        scale = bounds['optionScale']
        if not finite(scale) or scale <= 0 or scale != root.get('optionScale'):
            out.append(Mismatch(where + '/optionScale', 'value', 'optionScale %r; the package root.optionScale is %r (the bounds '
                                'are measured at the package scale, which is positive)' % (scale, root.get('optionScale'))))
        joints = skin.get('joints')
        claimed = bounds['jointNodeIndices']
        if not isinstance(claimed, list) or claimed != joints or any(not is_int(j) for j in claimed):
            out.append(Mismatch(where + '/jointNodeIndices', 'consistency', 'jointNodeIndices %r differ from skins[%d].joints %r'
                                % (claimed if not isinstance(claimed, list) else claimed[:8], skin_index, joints[:8] if isinstance(joints, list) else joints)))
            continue
        if not 1 <= len(claimed) <= MAXIMUM_JOINTS or len(set(claimed)) != len(claimed) or any(not 0 <= j < len(nodes) for j in claimed):
            out.append(Mismatch(where + '/jointNodeIndices', 'range', '1 to 65,536 unique existing node indices (%d nodes), got %r'
                                % (len(nodes), claimed[:8])))
            continue
        for low, high in (('restMinimum', 'restMaximum'), ('helperMinimum', 'helperMaximum')):
            out += palette_problems(where, bounds, low, high, len(claimed))
    return out


def palette_problems(where, bounds, low_name, high_name, count):
    lows, highs = bounds.get(low_name), bounds.get(high_name)
    if not isinstance(lows, list) or not isinstance(highs, list) or len(lows) != count or len(highs) != count:
        return [Mismatch('%s/%s' % (where, low_name), 'count', '%s and %s hold one row per joint (%d), got %r and %r rows'
                         % (low_name, high_name, count, len(lows) if isinstance(lows, list) else lows,
                            len(highs) if isinstance(highs, list) else highs))]
    for joint, (low_row, high_row) in enumerate(zip(lows, highs)):
        lane_where = '%s/%s/%d' % (where, low_name, joint)
        if not isinstance(low_row, list) or not isinstance(high_row, list) or len(low_row) != 16 or len(high_row) != 16:
            return [Mismatch(lane_where, 'shape', 'a bound row has sixteen lanes')]
        for lane, (low, high) in enumerate(zip(low_row, high_row)):
            if not finite(low) or not finite(high):
                return [Mismatch(lane_where, 'number', 'lane %d: endpoints %r and %r are not finite numbers' % (lane, low, high))]
            if not -F32_MAX <= low <= high <= F32_MAX:
                return [Mismatch(lane_where, 'order', 'lane %d: [%r, %r] is not an ordered interval inside Float32 range' % (lane, low, high))]
            if lane % 4 == 3:
                border = 1.0 if lane == 15 else 0.0
                if low != border or high != border:
                    return [Mismatch(lane_where, 'border', 'lane %d is the affine border, exactly [%r, %r]; got [%r, %r]'
                                     % (lane, border, border, low, high))]
            first, last = float32_image(low, high)
            if first > last:
                return [Mismatch(lane_where, 'image', 'lane %d: [%r, %r] contains no Float32 value' % (lane, low, high))]
    return []


def root_allowance(matrix):
    """(identity, allowance) of a package root.matrix: the exact identity allows no lane difference; any other root
    allows max(1, its largest magnitude) * 1e-6, raised to the next double."""
    identity = all(float(value) == (1.0 if lane % 5 == 0 else 0.0) for lane, value in enumerate(matrix))
    if identity:
        return True, 0.0
    magnitude = max([1.0] + [abs(float(value)) for value in matrix])
    return False, float(np.nextafter(magnitude * ROOT_NORMALIZED_ERROR, np.inf))


def evaluated_root_problems(manifest):
    """Version 16 and 17 skins[].staticBounds.evaluatedRoot: sixteen finite numbers that are exactly Float32 values, an
    exact affine last column (0, 0, 0, 1), identical bits on every skin, and every lane within the root allowance of the
    package root.matrix (none in the last column). Returns (problems, skins checked). The lanes are Blender's measured
    output root; the dump holds no counterpart, so this is a shape rule held against the package root."""
    out = []
    root = manifest.get('root') if isinstance(manifest.get('root'), dict) else {}
    matrix = root.get('matrix')
    if not isinstance(matrix, list) or len(matrix) != 16 or not all(finite(value) for value in matrix):
        return [Mismatch('root/matrix', 'shape', 'root.matrix is sixteen finite numbers, not %r' % (matrix,))], 0
    identity, allowance = root_allowance(matrix)
    first_bits = None
    checked = 0
    for skin_index, skin in objects(manifest.get('skins')):
        bounds = skin.get('staticBounds')
        if not isinstance(bounds, dict) or 'evaluatedRoot' not in bounds:
            continue
        checked += 1
        where = 'skins/%d/staticBounds/evaluatedRoot' % skin_index
        values = bounds['evaluatedRoot']
        if not isinstance(values, list) or len(values) != 16:
            out.append(Mismatch(where, 'shape', 'sixteen lanes, not %r' % (values,)))
            continue
        inexact = [lane for lane, value in enumerate(values) if not float32_exact(value)]
        if inexact:
            out.append(Mismatch(where, 'float32', 'lane %d (%r) is not a finite exact Float32 value' % (inexact[0], values[inexact[0]])))
            continue
        border = [lane for lane in (3, 7, 11, 15) if float(values[lane]) != (1.0 if lane == 15 else 0.0)]
        if border:
            out.append(Mismatch(where, 'border', 'lane %d is %r; the last column of a measured root is exactly (0, 0, 0, 1)'
                                % (border[0], values[border[0]])))
            continue
        bits = np.asarray(values, dtype='<f4').tobytes()
        if first_bits is None:
            first_bits = bits
        elif bits != first_bits:
            out.append(Mismatch(where, 'identical', 'every skin carries the same measured root bits; this one differs from the first'))
            continue
        for lane, value in enumerate(values):
            allow = 0.0 if lane % 4 == 3 else allowance
            if abs(float(value) - float(matrix[lane])) > allow:
                out.append(Mismatch(where, 'allowance', 'lane %d: %r is %r from the package root %r; the allowance is %r (%s root)'
                                    % (lane, value, abs(float(value) - float(matrix[lane])), matrix[lane], allow,
                                       'identity' if identity else 'non-identity')))
                break
    return out, checked


def rest_channel_problems(manifest):
    """Version 17 skins[].staticBounds.restChannels: one sixteen-lane row per joint, every lane a finite exact Float32
    value (no affine border is imposed: these are measured pose channels). Returns (problems, rows checked)."""
    out = []
    rows = 0
    for skin_index, skin in objects(manifest.get('skins')):
        bounds = skin.get('staticBounds')
        if not isinstance(bounds, dict) or 'restChannels' not in bounds:
            continue
        where = 'skins/%d/staticBounds/restChannels' % skin_index
        channels = bounds['restChannels']
        joints = skin.get('joints') if isinstance(skin.get('joints'), list) else []
        if not isinstance(channels, list) or len(channels) != len(joints):
            out.append(Mismatch(where, 'count', 'one channel row per joint (%d), got %r' % (len(joints), len(channels) if isinstance(channels, list) else channels)))
            continue
        for joint, row in enumerate(channels):
            rows += 1
            if not isinstance(row, list) or len(row) != 16:
                out.append(Mismatch('%s/%d' % (where, joint), 'shape', 'sixteen lanes, not %r' % (row,)))
                break
            inexact = [lane for lane, value in enumerate(row) if not float32_exact(value)]
            if inexact:
                out.append(Mismatch('%s/%d' % (where, joint), 'float32', 'lane %d (%r) is not a finite exact Float32 value'
                                    % (inexact[0], row[inexact[0]])))
                break
    return out, rows

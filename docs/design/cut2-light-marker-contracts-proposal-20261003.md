# Proposed Shared contracts: SceneLight and SceneMarker (cut 2)

Status: proposal for the foundation's review, 2026-10-03, written to be pasted into a mailbox ask. Nothing in Shared is
edited. Raised by bethesda for row 15 of `docs/design/model-document-design-20260923.md:757` ("Cut-2 Shared additions
(cameras, lights, markers, SceneRendererAdmission)", owners foundation and bethesda). Evidence: `cut2-lights-census-20261003.md` and `cut2-markers-census-20261003.md` in docs/design (FNV + FO3 corpus,
96,694 census records, 59,860 distinct files walked) and their `TestOutput/cut2-lights-markers-20261003/measure/` (local receipts, gitignored) receipts. Shared facts are read at canonical
Shared `78c4ef42` (`shared/Multitool.Shared`).

## 0. Summary for the mailbox

- **SA-L1 SceneLight**: an indexed light table `ModelDocument.Lights` plus `SceneNode.LightIndex`, modelled on
  `SceneCamera` (definition placed by nodes, local -Z emission axis, exact source values, writers convert). Kinds
  Ambient, Directional, Point, Spot; color + intensity (Gamebryo diffuse x dimmer) kept unnormalized; optional ambient
  and specular components; a falloff record (fixed-function c/l/q, inverse square, radius window, none) with range and
  provenance; optional spot cone; enabled flag; optional scope. New property kinds for light color, ambient color,
  intensity, range and spot angles, and an optional output clamp on property tracks (the engine clamps light-color
  animation to [0, 1]). GLB lowers to KHR_lights_punctual plus a reserved `multitoolLight` extras object; Blender to
  native lights.
- **SA-L2 SceneMarker**: an indexed marker table `ModelDocument.Markers` plus `SceneNode.MarkerIndices`. A marker is a
  typed, non-rendering, positioned source entity: kind (namespaced string, never dispatched on), role (portable enum),
  shape (point, box, sphere, point set, polyline), local transform relative to its node, typed parameters JSON with a
  version, provenance. GLB lowers each attachment to a child node with a reserved `multitoolMarker` extras object
  (Metadata); Blender to an empty with custom properties (Metadata).
- Both are additive: new collections default to empty, new node members default to null, no existing writer row
  changes. The retail need is real for both: 311 NIF lights and 50 light controllers; 460 furniture markers, 189 bound
  boxes, 196 decal point sets, 8,934 culling volumes, 1,414 addon nodes, 1,564 parent-attach directives and 20+ engine
  node names (EditorMarker 1,020 files, ProjectileNode 788, ##SightingNode 341); plus Shadowkey's triggers, paths and
  spawn points, which wait for "the cut-2 marker contract" (`docs/design/cut2-shadowkey-reader-plan-20260928.md:428`).

## 1. What Shared has now (Read at `78c4ef42`)

- No light or marker contract: `grep` for `KHR_lights`, `SceneLight` (only `SceneLightingModel`, a material enum),
  `Marker` (only `SceneNodeRole.Marker` and the 2D map hit kind), `Socket`, `ExtraData`, `Attach` (only lifetime and
  composition helpers) finds nothing else in `src`.
- `SceneNodeRole.Marker` exists (`Core/Models/SceneNodeRole.cs:15-16`) and is used by no reader or test; the GLB writer
  suppresses a Marker node's own mesh (`Media/Models/ModelGltfDrawSelection.cs:264-277`) and writes no role; the Blender
  importer stores `mt_role` and node extras as `mt_extras` (`Media.Blender/Python/import_model.py:4369-4381`).
- The camera pattern to copy: `SceneCamera` (name, one lens, extras; "looks along local negative Z with local positive Y
  up. A node attachment supplies its exact transform and identity", `Core/Models/SceneCamera.cs:5-41`),
  `ModelDocument.Cameras` (`ModelDocument.cs:81, 104, 176`), `SceneNode.CameraIndex` (`SceneNode.cs:129-130`),
  `SceneElementKind.Camera` (`SceneElementKind.cs:42-43`), `SceneCameraValidation` called from
  `SceneValidation.ValidateStructure` (`SceneValidation.cs:109, 208`), GLB rows in `Media/Models/ModelGltfCameras.cs`
  (lens and binding rows, unit conversion applied once), Blender rows and native carriers in
  `Media.Blender/BlendCameraProjection.cs`, package version 10 (`BlenderPackageManifest.cs:91`; current top 17).
- Property tracks: `ScenePropertyKind` has material, layer and node-visibility members only (`ScenePropertyKind.cs`),
  `ScenePropertyTarget(kind, index, layerIndex)` (`ScenePropertyTarget.cs`), curves are `SceneCurve`.
- The vendored SharpGLTF writes KHR_lights_punctual (`third_party/SharpGLTF/upstream/src/SharpGLTF.Core/Schema2/PunctualLight.cs`),
  but `PunctualLight.Color` clamps silently to [0, 1] and `Intensity` to its minimum (`PunctualLight.cs:117-131`,
  `_Extensions.Nullables.cs:51-59`): the writer must classify before it hands values over.

## 2. SA-L1: SceneLight

### 2.1 Types (Core/Models, one file each, 0BSD, all public, all additive)

```csharp
public enum SceneLightKind { Ambient, Directional, Point, Spot }

public enum SceneLightFalloffModel
{
    None,            // no distance attenuation (a Point/Spot light whose intensity is constant with distance)
    FixedFunction,   // intensity / (Constant + Linear d + Quadratic d^2), d in source units (Gamebryo, D3D9-era formats)
    InverseSquare,   // intensity / d^2 (physical), optional Range cutoff hint
    RadiusWindow     // intensity * max(0, 1 - (d / Range)^WindowExponent), zero beyond Range
}

public sealed record SceneLightFalloff(
    SceneLightFalloffModel Model,
    double Constant = 0, double Linear = 0, double Quadratic = 0,   // FixedFunction only
    double? Range = null,                                            // source units; null = not authored (infinite)
    double? WindowExponent = null,                                   // RadiusWindow only
    SceneValueProvenance Provenance = SceneValueProvenance.Unknown,
    string? Evidence = null);

public sealed record SceneSpotCone(
    double OuterHalfAngleRadians,          // (0, pi]
    double? InnerHalfAngleRadians = null,  // [0, outer]; null = not authored
    double? Exponent = null,               // >= 0; null = not authored
    SceneValueProvenance AngleProvenance = SceneValueProvenance.Unknown,
    string? Evidence = null);

public sealed class SceneLight
{
    public SceneLight(string name, SceneLightKind kind, Vector3 color, double intensity,
        SceneLightFalloff? falloff = null, SceneSpotCone? spot = null,
        Vector3? ambientColor = null, Vector3? specularColor = null,
        bool enabled = true, IEnumerable<int>? scopeNodeIndices = null,
        SceneColorSpace colorSpace = SceneColorSpace.Unknown, string? extrasJson = null);

    public string Name { get; }                        // label only; table index is identity
    public SceneLightKind Kind { get; }
    public Vector3 Color { get; }                      // emitted color: Gamebryo diffuse (Point/Spot/Directional) or ambient (Ambient); exact floats, may be < 0 or > 1
    public double Intensity { get; }                   // unnormalized scalar (Gamebryo dimmer); finite, may be > 1 or < 0
    public SceneLightFalloff? Falloff { get; }         // Point and Spot only
    public SceneSpotCone? Spot { get; }                // Spot only
    public Vector3? AmbientColor { get; }              // ambient contribution of a non-ambient light; null = not authored
    public Vector3? SpecularColor { get; }             // separate specular color; null = same as Color / not authored
    public bool Enabled { get; }                       // source switch (Gamebryo NiDynamicEffect switch state)
    public IReadOnlyList<int>? ScopeNodeIndices { get; } // affected subtrees; null = unscoped (all geometry)
    public SceneColorSpace ColorSpace { get; }         // declared space of Color/AmbientColor/SpecularColor
    public string? ExtrasJson { get; }
}

public sealed record SceneLightUnits(               // optional ModelDocument.LightUnits; null = Unknown
    double CandelaPerIntensityUnit,                 // Point/Spot: candela for Color x Intensity = 1 at 1 output meter
    double LuxPerIntensityUnit,                     // Directional
    SceneValueProvenance Provenance, string? Evidence);
```

Members added to existing types:
- `ModelDocument`: constructor parameter `IEnumerable<SceneLight>? lights = null`, property
  `IReadOnlyList<SceneLight> Lights`; init property `SceneLightUnits? LightUnits`.
- `SceneNode`: optional constructor parameter or init property `int? LightIndex` ("the light emits along local -Z, +Y
  up", same wording as cameras), on all three constructors as `cameraIndex` is.
- `SceneElementKind.Light` (appended after `Camera`).
- `ScenePropertyKind` (appended): `LightColor` (width 3), `LightAmbientColor` (3), `LightSpecularColor` (3),
  `LightIntensity` (1), `LightRange` (1), `LightSpotOuterAngle` (1), `LightSpotInnerAngle` (1), `LightEnabled` (1, step,
  values 0 or 1). `ScenePropertyTarget.Index` is the light index for these kinds.
- `ScenePropertyTrack`: init property `SceneValueClamp? OutputClamp` with `record SceneValueClamp(double Minimum, double
  Maximum, SceneValueProvenance Provenance, string? Evidence)`, applied per component after sampling and before the value
  is used. Reason: the engine clamps NiLightColorController output to [0, 1] (PC 0xA4D240, X360 [0004:00B6CC30]) and the
  design forbids readers from clamping keys (`model-document-design-20260923.md:150`, "no clamped colors").

### 2.2 Validation (`SceneLightValidation`, internal, called from `ValidateStructure` beside `SceneCameraValidation`)

- `Color`, `Intensity`, `AmbientColor`, `SpecularColor` finite. Negative values are legal (negative lights) and are a
  writer concern.
- Ambient: `Falloff`, `Spot`, `AmbientColor` null. Directional: `Falloff`, `Spot` null. Point: `Spot` null. Spot: `Spot`
  required.
- Falloff: FixedFunction needs finite `Constant, Linear, Quadratic >= 0` with a positive sum, the others zero for other
  models; `Range` finite and > 0 when present; RadiusWindow needs `Range` and `WindowExponent > 0`; InverseSquare and
  None take no coefficients.
- Spot: outer in (0, pi], inner in [0, outer] when present, exponent finite and >= 0 when present.
- `ScopeNodeIndices` in range, no duplicates. `SceneNode.LightIndex` in range. Unplaced lights are legal (as cameras).
- Property tracks on lights: index in range; width as listed; spot angles only on Spot lights; `LightRange` only where
  `Falloff.Range` exists; `LightEnabled` keys are 0 or 1 with step interpolation; at most one driver per (light,
  property) per clip; `OutputClamp` finite with `Minimum <= Maximum`.
- Budget: a `MaximumLights` row limit (suggest 65,536, as layer sets) enforced by `ModelDocument`'s copy.

### 2.3 GLB lowering (`Media/Models/ModelGltfLights.cs`, rows like `ModelGltfCameras`)

The emission axis is local -Z for both the document and KHR, so the node transform passes unchanged. The coordinate
factor f (output meters per source unit, the actual stored root scale) is applied once: `Range x f`; FixedFunction
coefficients `Linear / f`, `Quadratic / f^2` (metadata); an InverseSquare or FixedFunction(0, 0, q) intensity in candela
scales by `f^2`. Exact source values go to the reserved `extras.multitoolLight` object on the KHR light
(`{version, index, kind, color, intensity, falloff, spot, ambientColor, specularColor, enabled, scope, colorSpace,
units}`, all floats as written), and lights without a KHR carrier go to root `extras.multitoolLights`.

| feature (target) | outcome | reason code | rule |
|---|---|---|---|
| declaration (Light i) | Metadata | `light.source-retained` | every field exact in `multitoolLight` / `multitoolLights` |
| kind (Light i) | Exact | `light.kind-mapped` | Point -> point, Spot -> spot, Directional -> directional |
| kind (Light i) | Degraded | `light.ambient-no-carrier` | Ambient: no KHR type; metadata only |
| color/intensity (Light i) | Converted | `light.color-intensity-split` | every component of Color in [0, 1] (267 of the 271 retail lights): KHR color = Color, intensity = Intensity x scale, so color and intensity tracks stay independent; a static Color with a component above 1: color = Color / m, intensity = Intensity x m x scale (m = max component); bound: binary64 rounding (ulp). An animated Color above 1 needs joint resampling: Approximated |
| color (Light i) | Approximated or Degraded | `light.negative-color-clamped` | a negative component is set to 0; bound = max negative component x abs(Intensity) in color units; Degraded above the declared limit |
| intensity (Light i) | Degraded | `light.negative-intensity-unrepresentable` | Color x Intensity with every component <= 0 |
| photometric scale (Document) | Converted / Degraded | `light.photometric-scale-declared` / `light.photometric-scale-unknown` | `LightUnits` present / absent (absent uses 1 candela per unit and says so) |
| falloff (Light i) | Converted | `light.falloff-inverse-square` | InverseSquare, or FixedFunction(0, 0, q > 0): intensity / q, x f^2 |
| falloff (Light i) | Degraded | `light.falloff-not-inverse-square` | None, FixedFunction with c or l > 0, RadiusWindow: KHR attenuates as 1/d^2 only; no finite bound exists (the ratio is unbounded as d -> 0 or d -> infinity) |
| range (Light i) | Converted | `light.range-converted` | KHR `range = Range x f`; omitted when null (infinite) |
| spot cone (Light i) | Converted / Degraded | `light.spot-cone` / `light.spot-cone-unrepresentable` | outer <= pi/2 maps directly, inner defaults to 0; outer > pi/2 Degraded |
| spot falloff (Light i) | Exact / Approximated / Degraded | `light.spot-exponent` | KHR's angular law is t^2 with t the cosine interpolation; source exponent e = 2 is Exact (assuming the D3D9 law t^e for Gamebryo), else bound max over t in [0, 1] of abs(t^e - t^2) (0.25 at e = 1) |
| ambient term (Light i) | Exact / Degraded | `light.ambient-term` | null or zero is Exact; non-zero has no KHR carrier |
| specular (Light i) | Exact / Degraded | `light.specular-color` | null or equal to Color is Exact (one KHR color drives both); different is Degraded |
| enabled (Node n) | Dropped | `light.disabled-attachment-omitted` | a disabled light's node attachment is omitted; the definition stays |
| scope (Light i) | Degraded | `light.scope-unrepresentable` | non-null scope: KHR lights are unscoped |
| binding (Node n) | Exact | `light.indexed-placement-retained` | node keeps `KHR_lights_punctual.light` |
| color track (Animation a) | Converted / Approximated | `light.color-pointer` | KHR_animation_pointer `/extensions/KHR_lights_punctual/lights/i/color`, curve conversion as material colors; keys outside [0, 1] after `OutputClamp`: Approximated, bound = largest excess |
| intensity track (Animation a) | Converted | `light.intensity-pointer` | pointer `/.../intensity`, values x scale (x m when the static color was split), x f^2 where the falloff is inverse square |
| range, spot-angle tracks | Converted | `light.range-pointer`, `light.spot-pointer` | pointers on `range`, `spot.outerConeAngle`, `spot.innerConeAngle` |

Guard: never pass an out-of-range color or intensity to `PunctualLight` (it clamps silently); classify first.

### 2.4 Blender lowering (`Media.Blender/BlendLights.cs`, package version 18, `lights[]` + node `light`)

The package keeps the exact source record (`mt_light` custom property on the light data, as `mt_camera`) and a native
carrier; Blender 5.1's own glTF importer is the reference for unit conversions (`io_scene_gltf2/blender/imp/light.py`:
W = cd / 683 x 4 pi, sun W/m^2 = lux / 683, `spot_size = 2 x outer`, `spot_blend = 1 - inner / outer`).

| feature | outcome | reason code | rule |
|---|---|---|---|
| declaration | Metadata | `light-declaration` | exact record in package and `mt_light` |
| Point / Spot / Directional | Converted | `light-native` | POINT / SPOT / SUN data block instanced under the node controller (local -Z, as cameras); energy from the same split and declared scale |
| Ambient | Degraded | `light-ambient-world-only` | no ambient light type; World color is scene-global; record kept |
| falloff | Degraded | `light-falloff-not-inverse-square` | EEVEE/Cycles point lights are inverse square; `use_custom_distance` + `cutoff_distance` carry `Range` (EEVEE). Assumed, unverified: a Cycles light node tree with Light Falloff can reproduce FixedFunction exactly; if certified, Converted in Cycles |
| spot blend | Approximated | `light-spot-blend` | `spot_blend` is Blender's smoothstep, not t^e; bound from a sampled comparison |
| disabled | Exact | `light-disabled-hidden` | `hide_render` and `hide_viewport` on the light object |
| scope | Converted (Assumed) / Degraded | `light-scope-linking` | Blender light linking (receiver collection) where supported |
| color / intensity tracks | Exact / Converted | `light-color-fcurve`, `light-energy-fcurve` | F-curves on `color` and `energy`; `OutputClamp` becomes a Limits F-curve modifier (Exact) |

### 2.5 Dump schema additions (`Core/Models/Inspection/Dump/ModelDumpJsonContext.cs`)

`ModelDumpListJsonConverter<SceneLight>`, `[JsonSerializable]` for `SceneLight`, `SceneLightKind`,
`SceneLightFalloff`, `SceneLightFalloffModel`, `SceneSpotCone`, `SceneLightUnits`, `SceneValueClamp`,
`IReadOnlyList<SceneLight>`; `ModelDocument.Lights` and `LightUnits`, `SceneNode.LightIndex`,
`ScenePropertyTrack.OutputClamp` written by `ModelDocumentJsonWriter`. Enums as strings (the context's
`UseStringEnumConverter`). New members only; the foundation decides whether `schemaVersion` stays 1.

### 2.6 What BMT's NIF reader maps (from cut2-lights-census-20261003.md)

| NIF construct (FNV/FO3 count) | SceneLight / track | provenance |
|---|---|---|
| NiPointLight (271) | Kind Point; Color = Diffuse Color; Intensity = Dimmer; AmbientColor = Ambient Color; SpecularColor = Specular Color (equal to Diffuse on 271/271); Falloff FixedFunction(c, l, q) Authored, Range null, evidence "no radius in the NIF; LIGH records and 3D menus supply it at run time and overwrite the specular color with it"; Enabled = Switch State; Scope = Affected Nodes (empty on 271/271) | Authored; LoadBinary order Read on PC and X360 |
| NiAmbientLight (40) | Kind Ambient; Color = Ambient Color; Intensity = Dimmer; diffuse/specular (zero on 40/40) stay in `bmt.nif.block` | Authored |
| NiDirectionalLight, NiSpotLight (0 retail) | Kinds Directional, Spot; the light node gets the +X -> -Z child rotation R_y(-90 deg) (the camera census's G); Spot angles from degrees (nif.xml 246, 12282) | direction ReverseEngineered (X360 `UpdateWorldData`, `NiMatrix3::GetCol`); half-angle and exponent law Assumed |
| node | the light's own SceneNode keeps Role Helper and gains `LightIndex` | |
| NiLightColorController (43, all DIFFUSE) | `LightColor` track (`LightAmbientColor` when Target Color = AMBIENT) with OutputClamp [0, 1] ReverseEngineered; "the other color is set to black" recorded in native state | engine Read on PC and X360 |
| NiLightDimmerController (7) | `LightIntensity` track, no clamp | engine Read |
| BMT scene reader (placed LIGH references) | replaces Color, Intensity, Range (radius), falloff RadiusWindow(Range, 2) and negative color from the LIGH record and INI with provenance ReverseEngineered; keeps the NIF values in native state | X360 `TESObjectLIGH::GenDynamic`, `ShadowSceneLight::GetLuminanceAtPoint` |

Coverage: the light blocks move from NativeOnly "later-cut(2): cameras and lights" (`NifModelCoverage.cs:158, 373-375`)
to Typed, and the two controllers likewise (`NifModelAnimationCoverage.cs:177-180`).

## 3. SA-L2: SceneMarker

### 3.1 Types (Core/Models, one file each, 0BSD)

```csharp
public enum SceneMarkerRole
{
    AttachPoint,     // something is attached to, emitted from or aimed through this frame
    Interaction,     // an actor interaction position (furniture, entry point)
    Volume,          // a bounds or trigger volume
    CullingVolume,   // a visibility culling volume
    PointSet,        // oriented sample points (decal placement)
    Path,            // ordered points
    Spawn,           // a spawn point
    EditorOnly,      // content the game removes or never shows
    StateSwitch,     // a node the engine shows or hides by object state
    Annotation       // another typed source fact tied to a place
}

public enum SceneMarkerShapeKind { Point, Box, Sphere, Points, Polyline }

public sealed record SceneMarkerShape(
    SceneMarkerShapeKind Kind,
    Vector3 Center = default,                       // Box, Sphere
    Vector3 HalfExtents = default,                  // Box (axis-aligned in the marker frame)
    float Radius = 0,                               // Sphere
    IReadOnlyList<Vector3>? Points = null,          // Points, Polyline
    IReadOnlyList<Vector3>? Normals = null,         // Points: same length as Points, or null
    bool Closed = false);                           // Polyline

public sealed class SceneMarker
{
    public SceneMarker(string name, string kind, SceneMarkerRole role, SceneMarkerShape shape,
        Matrix4x4 localTransform, string? parametersJson = null, int parametersVersion = 0,
        SceneValueProvenance semanticsProvenance = SceneValueProvenance.Unknown, string? evidence = null,
        string? extrasJson = null);

    public string Name { get; }                  // label; table index is identity
    public string Kind { get; }                  // bounded namespaced machine kind, e.g. bmt.nif.furniture-position
    public SceneMarkerRole Role { get; }
    public SceneMarkerShape Shape { get; }       // in the marker frame
    public Matrix4x4 LocalTransform { get; }     // row-vector, relative to the attaching node; exact source floats
    public string? ParametersJson { get; }       // object-shaped typed parameters of this Kind
    public int ParametersVersion { get; }
    public SceneValueProvenance SemanticsProvenance { get; }
    public string? Evidence { get; }
    public string? ExtrasJson { get; }
}
```

Members added: `ModelDocument.Markers` (constructor parameter + property), `SceneNode.MarkerIndices`
(`IReadOnlyList<int>?`, ordered), `SceneElementKind.Marker`. `SceneNodeRole.Marker` stays for a node that is itself
nothing but a marker (a named attach node with no geometry); the marker record carries the semantics.

Rule carried over from native state (`SceneNativeState.cs:5`): writers use Role and Shape and never dispatch on
`Kind`; Kind and parameters are retained exactly and explained to people.

### 3.2 Validation (`SceneMarkerValidation`)

- `Kind` uses the native-state grammar (<= 256 chars, contains '.', ASCII letters, digits, '.', '_', '-', no leading,
  trailing or doubled dots). `Role` and `Shape.Kind` defined.
- Shape: Point carries nothing else; Box needs finite Center and HalfExtents >= 0; Sphere finite Center and Radius >= 0;
  Points needs a non-empty finite list and Normals null or of equal length and finite (unit length is not required:
  exact values); Polyline needs >= 2 finite points.
- `LocalTransform` finite with a last column (0, 0, 0, 1). `ParametersJson` an object within the native-state text
  budget; `ParametersVersion >= 0`.
- `SceneNode.MarkerIndices` in range, no duplicate per node. Unattached markers are legal (document-level directives).
- Budget: `MaximumMarkers` (suggest 65,536) and an aggregate point budget (suggest 16 M points).

### 3.3 GLB lowering (`Media/Models/ModelGltfMarkers.cs`)

Each (node, marker) attachment becomes a new child node of the node's output node, named after the marker, with the
marker's local transform (TRS when the matrix decomposes exactly under the existing rule, else `matrix`) and
`extras.multitoolMarker = {version: 1, index, kind, role, shape, parameters, parametersVersion, provenance, evidence,
extras}` (floats exact). A marker with an identity transform and Point shape may instead be written into the node's own
extras as `multitoolMarkers[]` to avoid an extra node (foundation's choice). Unattached markers go to root
`extras.multitoolMarkers`. The unit factor scales positions, extents, radii and point coordinates once (Converted, as
the node coordinates).

| feature | outcome | reason code |
|---|---|---|
| declaration (Marker i) | Metadata | `marker.retained-as-extras` |
| placement (Node n) | Exact / Converted | `marker.placement` (Converted under a unit factor) |
| shape (Marker i) | Metadata | `marker.shape-metadata` (not drawn) |
| unattached (Marker i) | Metadata | `marker.unattached-root-extras` |
| EditorOnly role with geometry nodes | handled by the layer path | the geometry stays in a default-off `SceneLayerSet`, not dropped |

`KHR_xmp_json_ld` is not used: it is asset metadata ("no normative effect on the glTF asset appearance and
rendering", JSON-LD packets with an `@context`) built for attribution and licensing.

### 3.4 Blender lowering (package version 18, `markers[]` + node `markers`)

Each attachment becomes an Empty parented to the node's controller (as cameras use `record.attach` and
`child_inverse`), display type by shape (PLAIN_AXES or ARROWS for Point, CUBE scaled to HalfExtents around Center for
Box, SPHERE for Sphere), custom properties `mt_marker_index` and `mt_marker` (JSON); a Points shape becomes one ARROWS
empty per point oriented along its normal under one parent empty; a Polyline becomes a curve object (poly spline).

| feature | outcome | reason code |
|---|---|---|
| declaration | Metadata | `marker-declaration` |
| placement | Exact | `marker-empty` |
| shape display | Metadata | `marker-shape-display` |

### 3.5 Dump schema additions

`ModelDumpListJsonConverter<SceneMarker>`, `[JsonSerializable]` for `SceneMarker`, `SceneMarkerRole`,
`SceneMarkerShape`, `SceneMarkerShapeKind`, `IReadOnlyList<SceneMarker>`; `ModelDocument.Markers`,
`SceneNode.MarkerIndices`; the shape writes its `kind` and only the members that kind uses.

### 3.6 What BMT's NIF reader maps (from cut2-markers-census-20261003.md)

| NIF construct (FNV/FO3 count) | SceneMarker | provenance |
|---|---|---|
| BSFurnitureMarker "FRN" (460 files, 939 positions) | one marker per position on the owner (root) node: Kind `bmt.nif.furniture-position`, Role Interaction, Point, LocalTransform = translation Offset then rotation Orientation / 1000 rad about the source up axis (+Z); parameters {markerId: Ref 1, ref2: Ref 2, orientationRaw, markerClass: sleep / sit / other} | Offset, Orientation, refs Authored; milliradian unit Read (PC 0xC545D0/0xC54550); sleep/sit classes Read (X360 TESFurniture) |
| BSBound "BBX" (189) | Kind `bmt.nif.bound`, Role Volume, Box(Center, HalfExtents = Dimensions) on the owner node | half-extent rule Read (X360 GetBoundMin/Max) |
| BSMultiBound + AABB / Sphere (8,932 / 2) | Kind `bmt.nif.multibound`, Role CullingVolume, Box(Position, HalfExtents = Extent) or Sphere on the BSMultiBoundNode | half-extent rule Read (QMultiBoundRadius) |
| BSDecalPlacementVectorExtraData "DVPG" (196; 1 or 3 blocks of 7) | one marker per vector block: Kind `bmt.nif.decal-vectors`, Role PointSet, Points + Normals exact | Authored; consumer Read (blood decals on weapons) |
| BSValueNode (1,414 in 401 files) | node keeps its type; marker Kind `bmt.nif.addon-node`, Role AttachPoint, Point, identity, parameters {addonIndex: Value, flags} | Value = addon index Assumed (646/699 name match, consumer names Read) |
| engine-looked-up node names: ProjectileNode, ##ProjectileNode, ##SightingNode, ##NifRound, AttachLight, AttachSound, BlastRadiusNode, LaserSight, Weapon, Backpack, Camera1st, Camera3rd, ModelSwapNode, ##LightOn, ##LightOff, pipboyon, pipboyoff | marker on that node, Point, identity; Kind `bmt.nif.engine-node`, Role AttachPoint (StateSwitch for ##LightOn/Off and pipboyon/off), parameters {name, consumer} | consumer functions Read (X360 FixedStrings and literal cross-references); matching is case-insensitive in the reader (36 case-only variants in the corpus) |
| EditorMarker / EditorMarker:N (1,020 files; BSXFlags bit 5 set in every one) | Kind `bmt.nif.editor-marker`, Role EditorOnly on the EditorMarker node; its geometry stays geometry in a default-off layer set `bmt.editor` | removal rule Read (RemoveEditorMarkers from Model::InitModel) |
| NiStringExtraData "Prn" (1,564) | Kind `bmt.nif.parent-attach`, Role AttachPoint, Point on the root, parameters {parentNodeName} (a node of another model) | consumer Read (BipedAnim::AttachToParent) |
| UPB, NiStringED00N, SkeletonID, HeadTrack, BSWArray, NiBinaryExtraData, BSXFlags | no marker; native state, with the extra-data rows targeting their owner node instead of the document (a reader change: today `NifModelNativeState.cs:485-502` targets the document) | |
| NiTextKeyExtraData | not a marker: `SceneAnimationEvent` (cut 1b) | |

Coverage: BSFurnitureMarker leaves "markers (later-cut 2)", BSBound, BSDecalPlacementVectorExtraData and the
multibounds leave "other extra data" / "multibound culling data" (`NifModelCoverage.cs:161-167`) and become Typed.

## 4. Questions for the foundation

1. Photometric scale: a document-level `SceneLightUnits` (proposed) or a writer option? Either way the default must be
   reported, never silent.
2. Light property tracks need KHR_animation_pointer in the GLB writer; is the pointer path that SA4 adds for materials
   reusable for `/extensions/KHR_lights_punctual/lights/i/...`?
3. Markers as child nodes (proposed) or as extras on the attaching node only? Child nodes keep transforms visible to
   every glTF tool; extras keep node counts equal to the source.
4. Package version: one bump (18) for lights and markers together, or two?
5. `ScenePropertyTrack.OutputClamp`: acceptable as a general track member (it also fits material colors), or should
   it be a light-only property-kind rule?

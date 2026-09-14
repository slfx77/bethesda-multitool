# Material preparation candidate

This isolated candidate starts from BMT validation checkpoint
`fb75e345c16d10aeac751966ead9ac4c35cf5aa1`, with Shared pinned to
`2d498be3aac356795a983f34088bfddfd93686f8`. It has **not been compiled or run**.
It does not complete M2.1 or change the measured SpeedTree result of **0 carried,
10 declined**. Corpus geometry assertions remain in place; node and skin
correspondence checks are strengthened for the skin-placement correction below.

`NifMaterialPreparation` owns the policy extracted from the 534-line
`GlbWriter.GetOrCreateMaterial`: source precedence, tint and alpha preparation,
normal/gloss packing, environment-mask and height heuristics, static Starfield
ORM, BGSM and inline emission, authored sky and water routes. Its prepared result
holds encoded images, factors, addressing, diagnostic names and viewer metadata.
The 35-field material key and the position of its cache lookup are preserved:
source preparation and CE2 ORM resolution precede lookup; secondary packing and
PNG encoding occur only after a miss. The legacy writer translates the result to
SharpGLTF. The normalized adapter translates the same result to `SceneMaterial`.

Eligible normal, metallic-roughness, specular and occlusion channels now cross the
normalized boundary with their factors. All image samplers retain explicit
linear minification/magnification and the resolved U/V addressing. Material reuse
uses the existing key; images use prepared occurrence identity, so equal names
cannot alias different content. An ORM image can back both metallic-roughness and
occlusion. Newly admitted normal-mapped geometry reuses the native tangent builder
and basis conversion. Vertex colors use the native material-dependent projection.

The pinned shared contract has no emissive/HDR, IOR, transmission or clearcoat
fields. Those outputs retain the native writer, as do viewer extensions and
unsupported CE2 glass composition. Existing source declines remain for separate
specular/gradient/glow/cube/classic maps, external emittance, decals, falloff,
effect tint, authored Oblivion shader inputs and carried Starfield color/alpha
state. Existing vegetation billboard, wind, LOD and far-LOD declines also remain.
No placeholder channel or exception catch disguises unsupported or malformed
input. The legacy writer retains its existing approximations; this extraction is
not a claim of engine rendering parity for those approximations.

`NifMaterialPreparationTests` supplies independent pixel and factor expectations
before comparing native and shared encoded artifacts. Cases cover normal/gloss
and height packing, alpha cutoff, sampler flags, missing-normal defaults, cache
reuse, equal image names, drawable CE2 ORM and its missing-image fallback, HDR
and inline glow, inactive external BGSM precedence, unlit routing, water optics,
resolver failures and an exact float-domain opacity threshold. A swapped-UV
fixture checks the generated tangent's direction and negative handedness after
basis conversion; a tinted surface checks that baked color replaces raw vertex
modulation without modifying source bytes. These 16 cases remain unrun. The synthetic ORM
database helper gains an optional diffuse slot, so its drawable tests actually
reach material construction. The older no-draw fixture remains unchanged.

The two source-text tests for ORM channel routing and float cutoff are replaced
by encoded-output fixture checks. The former blanket normal-map decline test
now verifies the still unsupported separate specular map; normal maps receive
positive pixel/factor assertions. Existing packer and corpus tests are retained.

The neutral skin-placement correction continues from candidate checkpoint
`59c63252d1d983f919d1d01bfc30b205965fc0a9`. The production scene builder can emit a
skinned part without `NodeIndex`. The legacy GLB writer places each such part
through its joint palette and inverse binds, independently of an optional mesh
owner. The adapter now preserves the complete original node prefix, including
node indices, labels, transforms and original parent-child edges, then appends
one identity-transform placement per drawable skinned occurrence as a root child.
Each placement keeps its own mesh, palette and inverse binds. It records the
original unfiltered mesh-part ordinal, with optional original node and geometry
block references, so repeated labels and repeated part objects remain distinct.
Rigid parts keep their original owning-node grouping and cannot share a mesh
with skinned parts. Winding normalization uses an owned geometry clone, preserving
source objects and arrays. All authored influences remain available to the
shared pose evaluator and exporter.

`NifNeutralSkinPlacementTests` adds **11 synthetic cases, all unrun**. They cover
anonymous builder-shaped skins, explicit owner transforms without applying them
twice, hierarchical noncommuting scale/rotation/translation order, different
joint palettes and inverse binds on one owner, mixed rigid and
skinned geometry, repeated names and object references, filtered occurrence
ordinals, a fifth influence, rigid winding and source-buffer preservation, and
invalid owner references. The transform cases use independently derived world
positions and inspect actual native and shared GLB output. The corpus test keeps
its triangle-count and normal assertions and additionally requires the exact
original node prefix and child edges, one separate placement per drawable skin
occurrence, independent meshes and skins, exact palettes and converted inverse
binds, and matching provenance. The real-corpus class uses the required sequential
integration collection so large private-asset parses cannot run in parallel.

The [scoped source review](complexity/neutral-skin-placement-v1.json) records file
and callable hashes, complexity bounds, external costs and validation limits.
C# syntax parsing and `git diff --check` passed; compilation, synthetic execution
and private-corpus checks remain pending. Animated-pose behavior and private
skinned-model acceptance remain open. Production dispatch still uses the
legacy writer. This correction does not enable a shared renderer or replace the
legacy export route before parity checks pass.

Before adoption, build through the pinned bounded wrapper and run the material,
NIF adapter, water/sky/emission/alpha/ORM and affected export suites. Then run the
opt-in private NIF and SpeedTree corpus checks and existing visual comparisons.
Syntax parsing and source comparisons can detect extraction mistakes but do not
establish compilation, image parity, memory bounds or corpus acceptance.

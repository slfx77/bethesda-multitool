# Material preparation candidate

This isolated candidate starts from BMT validation checkpoint
`fb75e345c16d10aeac751966ead9ac4c35cf5aa1`, with Shared pinned to
`2d498be3aac356795a983f34088bfddfd93686f8`. It has **not been compiled or run**.
It does not complete M2.1 or change the measured SpeedTree result of **0 carried,
10 declined**. The existing corpus assertion remains unchanged.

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

Before adoption, build through the pinned bounded wrapper and run the material,
NIF adapter, water/sky/emission/alpha/ORM and affected export suites. Then run the
opt-in private NIF and SpeedTree corpus checks and existing visual comparisons.
Syntax parsing and source comparisons can detect extraction mistakes but do not
establish compilation, image parity, memory bounds or corpus acceptance.

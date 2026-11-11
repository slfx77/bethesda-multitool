# Fallout 4 BSLightingShader materials (FO4-MATERIALS, 2026-10-29)

How Fallout4.exe binds a BSLightingShaderProperty to its .bgsm material file, which of the two wins for every field,
and the pixel math the shipped shaders apply. BMT implements the precedence once
(`Core/Formats/Nif/Materials/Fallout4MaterialPrecedence.cs`: the renderer's NifGeometryExtractor resolves through it,
and the model reader's NifFallout4ShaderMaterial shares its helpers) and the light in one HLSL include
(`Gpu/Shaders/Include/fo4_lighting.hlsli`).

## Sources and labels

- **1.10.155**: the 2019 symbol exe `Sample/DebugSymbols/Fallout 4 (PC)/Fallout4.exe` with `Fallout4.pdb` (image base
  0x140000000, COFF 0x5dac778e). Addresses without a build tag are this build.
- **1.11.240**: the Steam exe. The material path transfers by RTTI slot and call graph (C8): material LoadBinary
  0x142826a10 -> 0x1421ce880 (25 of 25 keys), property LoadBinary 0x1427cc380 -> 0x142178bf0, the same 34-pair
  SetupShaderFlags list (0x14216af90), ApplyMaterialData 0x1421715e0 with the same callees in the same order.
- **Pixel math**: `Fallout4 - Shaders.ba2` > `ShadersFX\Shaders011.fxp` (12,844,936 bytes, SHA-256 13569a49...): group 5
  Lighting (forward), 8 DFPrePass (G-buffer), 9 DFLight, 10 DFComposite (C17: the twelve BSShader::Load calls run in
  constructor order on one stream; only group 5 fits the lighting ID rules, 18 of 18 PS).
- Evidence: an investigator and an independent verifier (capstone, unicorn, its own fxp walk and pixel model; REA was
  not used), then a design and a design review. The binding verdict is the verifier's pass 2 (`verify/VERDICT.md`, per
  claim): 26 of the 33 claims CONFIRMED (C12 wider than claimed, C28 for the arithmetic only), 5 PARTIAL (C3, C5, C10,
  C18, C19), 1 UNVERIFIED (C9, claimed Inferred), 1 Open (C33), 0 refuted (one investigator gap claim, "emission is
  scene-lit", is refuted). The journal summary's "23 CONFIRMED, 7 PARTIAL or UNVERIFIED" does not match its own claim
  headings. Rules below rest on CONFIRMED claims or on the parts of a PARTIAL claim the verifier confirmed or corrected
  (each says which); the rest of a PARTIAL claim, and C9, are stated approximations (SA) or Open (O).
- Labels: Read, Emulated, Measured, Inferred, Assumed, Open.

## Rules (BS 130 BSLightingShaderProperty; Fallout 76 and Starfield keep their own routes)

**R1, binding (C1, C2; Read).** LoadAndApplyMaterialData 0x1427c4480 applies a material only for a non-empty Name
(BSMaterialDB::Demand 0x141c9cfc0 returns 7 for an empty one). BSResource::PrepareName 0x141b7cd30 with the prefix
`materials\` (0x142c4c350): when the Name's first character equals the prefix's ignoring ASCII case, a Name starting
with the whole prefix is kept and any other gets the prefix prepended (no search: `Metal\X.bgsm` becomes
`materials\Metal\X.bgsm`, `materials/x.bgsm` becomes `materials\materials/x.bgsm`); otherwise the first segment that a
`/` or `\` precedes, that equals `materials` ignoring case and that a `/` or `\` follows starts the path; otherwise the
prefix is prepended. No extension test. Measured: 77,097 of 77,766 named retail lighting shapes resolve; the near miss
"prefix only" resolves 40,148; BMT's NifTexturePathUtility.Normalize agrees with the rule on 77,766 of 77,766 (design
D1), and no retail Name lacks a .bgsm/.bgem extension.

**R2, texture set (C4, C13 to C15, K3; Read and Emulated).** ApplyMaterialData installs a FRESH default-constructed
material (SetMaterial 0x1427bc550) whose texture set IS the .bgsm's (mat+0x78 = bsd+0x1d0, 0x1427be680). String i lands
in engine slot [0, 1, 7, 3, 4, 2, 6, 5, 8][i] (emulated on 6,616 of 6,616 files; the identity map misplaces `_s` on
6,236). Roles: 0 diffuse, 1 normal, 2 glow, 3 lookup (bound only under GRADIENT_REMAP, technique bit 26), 4 environment
cube (Envmap 0x1428279a0; the mask +0xc8 is never loaded from the set), 7 smooth/spec `_s`. No block slot survives (BMT
kept a block path in an empty .bgsm slot on 308 shapes, design D2). Empty slots (GetTexturePath 0x1427bd2e0,
CreateDefaultTextures 0x141d21b80): 1, 2 and 7 the NormalMap default 0xffff8080; 0 and 3 the 0xffff0080 texture; slot
7's NormalMap default is then replaced by White (0x14282c067); an empty slot 4 under environment mapping takes
`Textures\Shared\Cubemaps\EyeCubeMap.dds` (Initialize 0x1427d5a54; 736 shapes, design D5), never
mipblur_defaultoutside1.dds.

**R3, alpha (C6, C24, K2; Read).** With the .bgsm's blend or test on, SetupAlphaProperty 0x1427c43b0 creates the
NiAlphaProperty when absent (constructor 0x1401d11b0: flags 0xEC, threshold 0, function ALWAYS) and writes source x 2
into bits 1 to 4 (and 0xffe1), destination << 5 into bits 5 to 8 (and 0xfe1f; nothing of 0xEC survives), the blend bit
0, the test bit 9, the threshold (file byte 41) and the editor bit 15; bits 10 to 12 (the function) are never written.
With neither on, a non-blending property is removed and a blending one kept as stored (0 retail cases; its own test, when
enabled, still follows the shaders' t below). Both of BMT's routes decide removal on the property's stored blend bit 0.
Stated difference for undefined AlphaFunction factors (above 10; 0 retail, the largest stored factor is 7): the renderer
carries the raw bits and codes (with the file's blend or test on, the file's blend bit and codes), while the model reader
types no blend equation from an undefined factor (a kept property then has no blend in the document, and with the file's
blend or test on the property's own blend, or none, is left). Measured: 8,087 created,
357 removed, 835 modified. The engine shifts the u32 factors unmasked; BgsmMaterial masks them with 15, equal on retail
(largest stored factor 7). Every shader discards a < t, t = f32(f32(ref x 0x3B808081) + 0x3B80802C), plus
f32(0x3B808081) when ref == 4 (0x142865d15..0x142865d35; ref 4 gives 0x3CC0C0AC, so byte 6 first passes; ref 128
gives 0x3F018181, byte 129), whatever the stored function. ⚠ Carry t as a float: GEQUAL against ref / 255 passes byte
ref, which the engine rejects.

**R4, opacity (the verifier-confirmed part of the PARTIAL claim C3; Read).** The .bgsm's Alpha (file byte 28) REPLACES the block's (vtable +0x190 stores mat+0x80).

**R5, flags (the verifier-corrected part of the PARTIAL claim C5; Read in both builds).** SetupShaderFlags 0x1427be070:
Specular (bit 0) = the spec enable (bsd+8, 0x1427be3c4); Environment_Mapping (bit 7) = file byte 57 (bsd+0x17a,
0x1427be15f) AND bsd+0x14a == 0 (0x1427be168; no file byte writes bsd+0x14a, its constructor value 0 is Inferred);
Decal and Dynamic_Decal (bits 26, 27) = file byte 47 (bsd+0x91); Double_Sided (flags2 bit 4) = file byte 48 (bsd+0x99,
0x1427be3af). Each REPLACES the block's bit. Measured: 28,152 shapes gain specular (the block bit is off, the .bgsm on),
84 lose two-sided that an OR keeps.

**R6, scalars (the verifier-confirmed part of the PARTIAL claim C3, whose correction 1 is the rolloff's 0.0; C7, C22,
K1, K4; Read).** SetupDataLightingShader 0x1427bea11..0x1427bea50 copies smoothness and
strength as stored, rim power and backlight unconditionally, and the rolloff only when the subsurface byte is set
(bsd+0xa8), else 0.0 (6,183 files store a rolloff with the byte clear). The pre-pass constant 1 (0x1428660a7) =
(smoothness, Specular ? strength : 0, backlight, rolloff); under the block's LOD_Landscape (flags2 bit 1, technique bit
9) x and y are 0.22 and 0.06. Without a material: the block's Smoothness, Specular Strength under its Specular bit,
Backlight Power only when Rimlight Power is float32 max (C7: the block layout), and its Subsurface Rolloff. The specular
COLOR is never used (constants 4 and 25 are read by 0 of 18 lighting shaders, C21).

**R7, surface (C25, C26; Read, DFPrePass PS 0x2 and 0x2002).** albedo = diffuse x vertex color (PS 0x3); s =
sat(smoothness x `_s.G`), mask = sat(scale x `_s.R`) (UNORM targets: Inferred). BC5: x = R*2-1, y = G*2-1, z =
sqrt(1 - min(x^2 + y^2, 1)); on a back face only z is negated (`movc r2.z, v6.x, z, -z`), so T and B are NOT flipped;
no bump scale. Model-space maps (PS 0x2002): (R, B, front ? G : -G) x 2 - 1.

**R8, one directional light (C27; Read, DFLight PS 0x201, the dry else branch).** NL = N.L, NV = N.V, c = min(max(NL,
0), 1), r = 1 - s; Oren-Nayar A = 1 - 0.5 r^2/(r^2 + 0.57), B = 0.45 r^2/(r^2 + 0.09), diffuse = max(NL, 0) (A + B
max((V - N NV).(L - N NL), 0) sqrt(sat((1 - NV^2)(1 - NL^2))) / max(NL, NV)) (the projections UNNORMALIZED). Specular:
n = 2^(10 s + 1), H = normalize(V + L), D = (n + 2) 0.159155 nh^n, G = vh >= 2 nh m ? 2 nh (nv == m ? 1 : c / nv) / vh
: 1 / nv with m = min(c, sat(NV)), F = min((1 - (1-vh)^5) 0.2 + (1-vh)^5, 1), spec = min(D G F / 4, 15) mask 3.141593 c
Lc. acc = Lc (diffuse + back) + Lc albedo backlight sat(-NL) + Lc albedo max(sat((rolloff + NL)/(rolloff + 1)) - c, 0),
back = (1 - sat(NV))^0.01 sat(V.(-L)) c r. The buffer stores acc / 3 and the composite multiplies by 3.

**R9, composite (C28; Read, DFComposite PS 0x8 / 0x28).** color = albedo x sum(acc) + sum(spec) + emission + env.

**R10, environment (C14, C22, C28; Read).** Only under Environment_Mapping: env = cube(reflect(-V, N), lod 6(1 - s) +
z / 512) x 3 mask min(1, sqrt(sat(s - 0.3))) envScale x sum(acc), envScale = file byte 58 (its copy to mat+0xd0 is
Inferred, SA-16). No Fresnel or geometry term; the mask is the G-buffer mask; s <= 0.3 reflects nothing (183 shapes,
design D7).

**R11, grayscale (C13, C16, K8).** String 3 is the lookup texture (engine slot 3), never the cube: BgsmMaterial's
non-gradient Fallout 4 map is 0x0000000F7F24F610 (string 3 read and discarded). Retail: ConcreteRoadHW01.BGSM, 183
shapes (design D8). BMT keeps its gradient gate (file byte 62) for the palette lookup (Inferred).

## BMT

- `Fallout4MaterialName.Prepare` (R1); `Fallout4MaterialPrecedence.Resolve` / `ResolveAlpha` / `AlphaTestThreshold`
  (R2 to R6, R10, R11) over `Fallout4LightingBlockFacts` (NifShaderTexturePropertyReader.ReadFallout4LightingBlock, the
  block's OWN inline set and raw Name, read before the empty-slot test) and a version-2 lighting `BgsmMaterial`
  (`Fallout4TextureStrings`, `StoredEnvironmentEnabled/Scale`, `StoredEditorAlphaReference`, `StoredBackLightPower`,
  `StoredSubsurfaceLighting/Rolloff`, `StoredRimLighting/Power`, `StoredFresnelPower`).
- Renderer: NifGeometryExtractor takes the resolved surface for every BS 130 lighting shape when a texture resolver is
  present (resolver-less callers keep the earlier route); `RenderableSubmesh.Fallout4Material`; the D3D12 decoder binds
  slot 7 and carries constant 1 (`DecodedSubmesh12.Fallout4Lighting`, decoded mesh cache v105) and the float t under
  GEQUAL; `CachedSubmesh12` texture-state bit 23, `vSpecular` = constant 1, `vEnvMap.y` = envScale, no bump scale. The
  submesh itself carries the test's exact 8-bit form, GREATER against the largest byte the shaders discard
  (`AlphaTestGreaterThreshold`: ref 4 gives 5, ref 128 gives 128), so the byte consumers (the CPU rasterizer, the alpha
  classifier, the native GLB writer's cutoff) keep the engine's set of stored bytes, except the GLB writer at ref 255
  (SA-13).
- Shader: the uber `main` of reference.frag.hlsl, under bit 23: R7's decode, BMT's ambient and placed lights with the
  sun removed, `Fo4DirectionalLight` for the sun, `lit = albedo (ambient + acc) + spec`, R10's environment, BMT's
  emission, fog and firefly bound. The opt-in modern standard specialization fails closed on bit 23
  (ModernStandardOpaqueShaderPolicy), so the opt-in never changes a Fallout 4 pixel.
- Model reader (GLB, Blender): PrepareName binding, Double_Sided replaced, R3's alpha (GreaterEqual against t, created,
  edited or removed, or a blending property kept with its own enable bit and raw reference, its test compared
  GreaterEqual against t of that reference; Fallout 76 files keep their route), the EyeCubeMap default, rules under the Read prefix. A lighting
  shader with no applied material file keeps its NiAlphaProperty, its test compared GreaterEqual against t as well
  (C24 holds whatever the stored function), so the model reader and the renderer agree on block-only lighting shaders
  and on version-2 lighting files, except for undefined AlphaFunction factors (R3; 0 retail). A lighting file that is not version 2 is not: the renderer treats it as no file (the
  block's alpha, GREATER against `AlphaTestGreaterThreshold`), the model reader applies the file's alpha with Greater
  T/255 (how many retail lighting files are not version 2 was not measured). The light equation has no Shared carrier (request S-2), and model-space normals stay omitted (request S-1).

## Stated approximations

- SA-1: only bits 0, 7, 26, 27 and flags2 bit 4 come from the .bgsm; every other bit stays the block's (27 more
  material-written bits are unlisted, O-9).
- SA-2: blended draws take the deferred math; the game draws them forward (group 5: Lambert, emission inside the light).
- SA-3: PS 0x2/0x3 for every lighting draw (other technique bits Open).
- SA-4: the 0xffff0080 default diffuse draws as BMT's white fallback (format channel order unread; 11 shapes).
- SA-5: an empty normal slot draws the geometric normal (the engine's (0x80, 0x80) decodes to (0.0039, 0.0039,
  0.99998)), negated on a back face.
- SA-6: the block's rolloff without a material is taken as stored.
- SA-7: forward, the sun only through the read light; placed lights stay Lambert with no specular; BMT's ambient and
  shadows; the environment multiplies BMT's ambient + the sun's acc.
- SA-8: BMT's BGSM emission add and color pipeline (the engine writes pow(emit x mult, 2.2) into a linear target).
- SA-9: no G-buffer quantization: s and mask saturate as UNORM (Inferred); albedo, the spheremap normal, backlight and
  the rolloff x 0.01 store are not quantized.
- SA-10: the view-z clamp of the pre-pass normal is not applied.
- SA-11: BMT normalizes T and B; the engine normalizes the tangent-to-view rows (equal for an orthonormal basis).
- SA-12: dry: the wetness lerps and the hair branch are not modeled.
- SA-13: the test is GEQUAL against t; the engine's `a - t < 0` discard keeps the same set (a residual difference can
  only come from a flushed denormal in the subtraction, Inferred). The native GLB writer's cutoff is (T' + 1) / 255 for
  the byte form T' (exact on stored bytes; a filtered alpha between two bytes is compared against that cutoff, at most
  6e-8 above t over every reference, and at ref 255, where no byte passes, the packer's clamp leaves a cutoff of 1.0
  that keeps alpha 1.0).
- SA-14: the environment lod uses the radial view distance where the engine uses view z (equal on the view axis).
- SA-15: the firefly bound `min(lit, 1)` stays (3 of 32 pinned texels exceed 1).
- SA-16: the envScale copy from file byte 58 to mat+0xd0 is Inferred.
- SA-17: the sun color is uSunColorLighting.rgb x the shadow, without uSunDirIntensity.w (which BMT's FNV highlight
  multiplied).
- SA-18: that the block path (no material) reaches LoadBaseTextures, so its empty `_s` is White too, is Inferred
  (1,697 shapes carry the Specular bit and no slot-7 path).
- SA-19: two guarded divisions in the light (max(NL, NV) and G's vh and nv) avoid a NaN at exactly zero.
- SA-20: a BS 130 lighting shape whose Name resolves to a .bgem keeps BMT's earlier effect route (0 retail shapes).

## Open

- O-1 the geometry and material technique bits (C19) and the shadowed light permutations; O-2 DeferredLightsImpl (the
  ambient pass, the render-target formats); O-3 the default diffuse's channel order; O-4 the tile byte's U/V order (BMT
  reads bit 0 as U; 64 resolved shapes carry 1 or 2); O-5 model-space normals in the renderer; O-6 the Eye material from
  the block's bit 17 (2 shapes); O-7 the emission gate beyond C22 and C10's black default; O-8 C9's indirect caller; O-9
  the other 27 material-written flag bits.

## Tests

- Default suite: Fallout4MaterialPrecedenceTests (every rule with its near miss), BgsmMaterialTests (the grayscale
  alias, the light-pass fields), ModernStandardOpaqueShaderPolicyTests (bit 23 fails closed), ReferenceSubmeshDecoder12Tests
  (the smooth/spec map, constant 1 and the float t), ReferenceDecodedMeshDiskCache12Tests (v105 round trip),
  NifK6MaterialTests (GreaterEqual t with and without a material file, Double_Sided replaced, a removed property, a
  kept blending property tested at t of reference 4, one kept on its stored blend bit with an undefined factor),
  Fallout4LightingShaderSourceContractTests.
- RUN_GPU_TESTS: Fallout4LightingWarpTests runs fo4_lighting.hlsli on WARP against the verifier's model (32 retail rows,
  4 synthetic rows for the back light, the rolloff wrap and the backscatter, 6 environment rows).
- RUN_BUCKET_B: Fallout4MaterialPrecedenceRetailTests (meshes A and B, treeblasted01, hwsinglestr01, rwbridgerive01) and
  Fallout4MaterialPrecedenceCensusRetailTests (95,826 lighting shapes; every count above).

## Integration acceptance — November 11, 2026

The 37-path candidate over `bfc64c8165b14703ae83bfef8f84c09d12103aff`, using
Shared `1733868e9acce5af76b8e813e53f2ebd9c292db7`, passed one locked Fast
portable/test build (30 warnings, zero errors; 3m13.38s) and one Windows build
(47 warnings, zero errors; 5m01.49s). The 374-case focused selection passed
372 cases; only the two explicitly disabled, unrelated Starfield retail cases
were skipped. The five selected original Fallout 4 material cases and all three
windowless WARP cases passed without skips. The retained ClassicSpecularLodTests
assertion was corrected to allow only the already-authored Skyrim skin tint;
no FNV lighting behavior changed. The full material census was not rerun.

Two original meshes were captured from the installed Meshes BA2 with the same
native CLI, camera and 1920×1920 size before and after integration:

- `meshes/architecture/buildings/bldgbrick2story1x2coma.nif`: the metal roof gains
  distinct seam highlights and panel shading; geometry and framing remain stable.
- `meshes/architecture/buildings/housekit/housekgrndaddondeckkroofcor01.nif`:
  the roof is darker and less washed out, retaining its cracks and weathered patch.

Both after commands exited zero. These are native reference-pipeline material
renders at time zero, not GUI acceptance, game-frame equivalence, or independently
saved GLB/Blender evidence. The stated approximations and open items above remain.
Original images, source hashes and exact commands are retained in
`TestOutput/resume-fo4-materials-20261111/{before,after}/command-receipt.json`.
No game payload or render is committed to source control. The two inherited
working-tree paths remain unchanged.

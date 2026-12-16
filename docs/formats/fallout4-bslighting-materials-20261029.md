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

**R10, environment (C14, C22, C28; Read).** Only under Environment_Mapping: env = cube(V - 2 (N.V) N, lod 6(1 - s) +
z / 512) x 3 mask min(1, sqrt(sat(s - 0.3))) envScale x sum(acc), envScale = file byte 58 (its copy to mat+0xd0 is
Inferred, SA-16). No Fresnel or geometry term; the mask is the G-buffer mask; s <= 0.3 reflects nothing (183 shapes,
design D7). The direction is the opposite of the mirrored one (corrected December 15, 2026; until then this rule said
reflect(-V, N), with V toward the eye). Three places of Shaders011.fxp agree: DFComposite PS 0x28, the forward Lighting PS
0x101 and the effect programs with a cube; so do Fallout 76's effect programs. Run on 16,384 made-up pixels, the game's
composite and this rule differ by at most 0.00007, and by 2.98 with the mirrored direction (tools/validation/shader_compare). The cube files are painted for it:
in all seven outdoor and metal cubes measured, the -Z face is the bright sky and the +Z face the dark ground.
BMT reads a smaller level where the cube shrinks on screen; the game reads the level of the rule and smooths over its frames.

**R11, grayscale (C13, C16, K8).** String 3 is the lookup texture (engine slot 3), never the cube: BgsmMaterial's
non-gradient Fallout 4 map is 0x0000000F7F24F610 (string 3 read and discarded). Retail: ConcreteRoadHW01.BGSM, 183
shapes (design D8). BMT keeps its gradient gate (file byte 62) for the palette lookup (Inferred).

**R19, body color (read December 15, 2026, 1.10.155; Read).** The game ships one body texture per sex and race and colors
it for each actor. A surface takes the SkinTint material (feature 5) when its .bgsm sets SkinTint and none of the kinds
tested before it (0x1427be720: eye bit 17, environment mapping bit 7, glow map bit 38, Facegen bit 10, then SkinTint
bit 21, hair, multi-layer); without a .bgsm the block's stored shader type decides (LoadBinary 0x1427cc380). The bytes sit
28 (Facegen) and 27 (SkinTint) before the end of a version-2 file. BSFaceGenUtils::DoUpdateBodyTint 0x1406936e0 writes
the actor's color to material +0xc0 of every feature-5 shape of the actor. TESNPC::CalculateBodyTintColor 0x1405b58d0
gives, for an actor with a baked face, the four QNAM floats of its NPC_ record, which TESNPC::Load 0x1405b0158 multiplied
by 255 and truncated to bytes (none stored: 0, so the weight is 0 and the texture stays as it is); for any other actor the
tint entry of the template slot type 0xC. The G-buffer program DFPrePass PS 0x1040002 works per channel in gamma 2.2 with
the texture s and the stored color t: t < 0.5 gives 2 s t + s^2 (1 - 2 t), else sqrt(s) (2 t - 1) + 2 s (1 - t); the
result goes back to linear and is mixed with the texture by the color's alpha. BMT: `BgsmMaterial.StoredSkinTint`,
`Fallout4ResolvedLightingMaterial.IsSkinTinted`, `NpcAppearance.Fallout4BodyTint`, `Fallout4ActorSkinTint` and, in the
shader, `Fo4SkinTint` under bit 22 without bit 20, with the color in the EffectFalloff lane. Fallout 76 stores the same four
QNAM floats on every person and the SkinTint byte 8 before the end of its .bgsm (a terrain file's tail is longer); its
body textures are as untinted as Fallout 4's, and its skin programs (`shaders012.fxp`, DFPrePass, e.g. the 416th) hold the
same formula step for step (Read). Not covered: the tint-entry route (BMT draws only actors with a baked face), and the
CPU sprite and GLB routes, which keep the plain texture.

**R21, the directions of a normal map (read December 16, 2026, `Shaders011.fxp`; Read).** Every vertex program hands the
pixel program three rows: the vector made of POSITION.w, NORMAL.w and BINORMAL.w first, BINORMAL.xyz second, NORMAL.xyz
third (e.g. DFPrePass VS 0x1A), and the pixel program multiplies them by the decoded map's x, y and z (PS 0x2). So red
goes with the vector that BSVertexData stores in three pieces and green with the one stored whole, although nif.xml calls
the first the bitangent and the second the tangent. The files agree (400 random models a game, measured against the
texture coordinates): the first runs along U for 98.6% of the vertices of Fallout 4 and 97.9% of Fallout 76, the second
along V for 96.6% of both. The two arrays of NiTriShapeData follow the same order in Fallout 3, New Vegas and Skyrim
(98.6, 98.4 and 97.8% for the second array along U), and Skyrim Special Edition follows Fallout 4. BMT:
`RenderableSubmesh.Tangents` is the direction along U and `Bitangents` the one along V, for every game. Until December 16
the ordinary readers took the names literally, so a bump lit from above looked lit from the side in all of these games.

**R20, hair (read December 15, 2026, 1.10.155 and `Shaders011.fxp`; Read).** Shader flag 18 (Hair, 42 bytes before the
end of a version-2 file) puts bit 0x20000 on the G-buffer technique (GetRenderPasses 0x1427cd780). Such a surface has no
smoothness and no mask: its third target holds the direction of the strands instead, from the texture in slot 2 (`_f.dds`;
the engine's flat normal without one) through the tangent frame to view space, with the class mark 1/255. That target is
R8G8B8A8_UNORM (BSShaderRenderTargets::Create 0x142896670, target 30, bound by DrawWorld::MainRenderSetup), so a negative
view axis is stored as 0. The albedo's alpha holds the gray texel the palette color came from, 0 without a palette. The
light (DFLight PS 0x201, class branch), with T the stored direction, a = T.L, b = T.V:
strand(shift, p) = max(s b + sqrt(1 - b^2) sqrt(1 - s^2), 0)^p with s = -a cos(shift) - sqrt(1 - a^2) sin(shift);
diffuse = min(gray, sat(1.2 strand(-0.40, 160) + max(NL, 0))), added highlight = 0.02 strand(0.36, 125) sat(NL) in the
light's color; the backscatter and back light of R8 stay, with roughness 1 - T.x and the gray texel as back light. The six
numbers are `[HairLighting]` of Fallout4_Default.ini, equal to the program's defaults. Only three shipped materials name a
strand texture (the long, the short and the wig hair with a cutout), in their glow slot.
Fallout 76 (`shaders012.fxp`, programs 0288 and 0332 for the surface, 0002 for the light; Read) keeps smoothness and
highlight and adds the strand light: the texture (inline slot 11, .bgsm string 8; hair mark CRC 1264105798 or the byte 23
before the end) holds x and y of the direction and a mask in blue, z is -1, and the direction is turned away from the eye.
Where the sun arrives, light += mask 0.89 strand(1.2, 98), and the ordinary highlight is scaled by 1 - mask. The numbers are
those of the shipped Fallout76.ini. BMT: `BgsmMaterial.StoredHair` and `StrandMap`, `RenderableSubmesh.HasHairLight` and
`HairStrandTexturePath`, `HairStrand` / `Fo4HairDiffuse` / `Fo4HairHighlight` / `Fo76HairDiffuse` in the include, EffectTint.w
-1 and the texture in EffectFalloff.w. A surface that also emits or fades by the view angle keeps the ordinary light.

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
- SA-4: since `ca0876149` an empty resolved slot 0 binds the engine's DefaultTexture_DiffuseMap (R12 to R15: 0xffff0080
  read as RGBA, linear (0.501961, 0, 1), a violet; BMT's code Read, R18): bytes (188, 0, 255, 255) on the native D3D12
  path, the GPU sprite path and the CPU sprite path, which upload sRGB textures as UNORM and never decode them, and
  linear (128/255, 0, 1) in the native GLB writer's base color factor and the model reader's (GLB, Blender), which are
  linear factors (R15). A slot that names a file no archive holds is not empty: it keeps BMT's missing-texture fallback
  (white on the native path). It concerns 56 lighting shapes over the 8 archives (R16). What stays approximate: 188
  stands for the game's linear 0.501961 only in a pipeline that never decodes (R15: Emulated, Inferred as a statement
  about such a pipeline); BMT binds the default on every shape whose resolved slot 0 is empty, also where the game's
  draw is Open (the 14 shapes whose .bgsm fails to load, the refraction planes, whether a pow-tint program applies;
  O-3), and never for a missing file, where the game binds it only if the load yields null (733 shapes, Open); callers
  without a texture resolver do not resolve the Fallout 4 surface (R18) and keep their earlier route. The 11
  base-archive shapes this item once counted are the power-armor decal blanks (Alpha 0.0, blended, Decal; R17): they
  carry the violet with their material Alpha 0.0, and every BMT path multiplies a blended draw's output alpha by the
  material alpha, so BMT draws them at alpha 0, as the game very likely does (R17, two links Inferred); `ca0876149`
  changed nothing in that alpha handling.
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
- SA-12: dry: the wetness lerps are not modeled. Hair (R20): BMT adds lights as encoded values, so the gray texel caps
  the encoded light, and the strand terms, which are linear amounts, are added in linear light and encoded back.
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
  ambient pass, the render-target formats); O-3 the default diffuse: its format and binding are Read and its channel
  order Read and Emulated (R12 to R14), and its census Measured (R16); still open are whether the block route reaches
  LoadBaseTextures (SA-18, Inferred), the two Inferred links of the decal blanks' alpha 0 (that the slot SetupGeometry
  writes into cb2[2].z is the fAlpha the .bgsm's Alpha replaced, and that a blended decal draws through the forward
  programs, R17), whether a shape whose .bgsm fails to load is drawn (14 shapes, 2 placed), whether the refraction
  technique samples slot 0 (11 shapes), whether a missing texture file yields null (733 shapes), whether a pow-tint
  DFPrePass program applies to an empty-diffuse shape, the middle of the abSRGB chain (R15), and any in-game observation
  of these shapes; O-4 the tile byte's U/V order (BMT reads bit 0 as U; 64 resolved shapes carry 1 or 2); O-5
  model-space normals in the renderer; O-6 the Eye material from the block's bit 17 (2 shapes); O-7 the emission gate
  beyond C22 and C10's black default; O-8 C9's indirect caller; O-9 the other 27 material-written flag bits.

## Tests

- Default suite: Fallout4MaterialPrecedenceTests (every rule with its near miss), BgsmMaterialTests (the grayscale
  alias, the light-pass fields), ModernStandardOpaqueShaderPolicyTests (bit 23 fails closed), ReferenceSubmeshDecoder12Tests
  (the smooth/spec map, constant 1 and the float t), ReferenceDecodedMeshDiskCache12Tests (v105 round trip),
  NifK6MaterialTests (GreaterEqual t with and without a material file, Double_Sided replaced, a removed property, a
  kept blending property tested at t of reference 4, one kept on its stored blend bit with an undefined factor),
  Fallout4LightingShaderSourceContractTests (R20's place in the shader), Fallout4ActorSkinTintTests (R19).
- RUN_GPU_TESTS: Fallout4LightingWarpTests runs fo4_lighting.hlsli on WARP against the verifier's model (32 retail rows,
  4 synthetic rows for the back light, the rolloff wrap and the backscatter, 6 environment rows) and R19's body color
  against a float64 model of its program (8 rows), and R20's strand light against its closed form (5 rows).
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

## Default textures and the empty diffuse slot (R12 to R18, read November 11, 2026)

FO4-DEFAULT-DIFFUSE: what Fallout4.exe binds for an empty diffuse slot, and which shapes have one. An investigator and
an independent verifier, each with their own scripts (capstone, unicorn, an fxp walk through D3DDisassemble, BA2,
NIF/BGSM and record walkers), over the 1.10.155 symbol exe, the shipped 1.11 exe, Shaders011.fxp, 8 mesh archives
(Meshes, MeshesExtra and the 6 DLC Main archives) and the 7 masters. Evidence:
`TestOutput/re-wave-20261029-newgen/FO4-DEFAULT-DIFFUSE/` (`re/`, `verify/VERDICT.md`). Where the two differ, the
verifier's correction is what is written here. Its verdict: rows a1 to a5, b1, c1, c2 and d settled (R12 to R14, R16's
counts, R17's identity of the 11 shapes, R18); b2, c3 and c4 settled in part (R15's tint programs and sRGB chain, R17's
alpha chain, the visibility in R16). Addresses are 1.10.155 unless tagged 1.11.

**R12, the default textures (a1, a5; Read).** CreateDefaultTextures 0x141d21b80 (1.11: 0x14182c5b0, the same calls,
arguments and members plus one added trailing argument at [rsp+0x48], not identified) creates ten textures on
BSGraphics::State (gState 0x146541ef0; 1.11 0x143d871a0) through CreateTextureFromBuffer 0x141d0ee20 (1.11 0x14181bcb0;
PDB parameters auiWidth, auiHeight, apData, abSRGB, abSupportUnorderedAccess, aeUsage, aeFormat, abMipMaps). Every call
passes abSRGB 0, UAV 0, usage 0, format 0x1c and abMipMaps 0. Each `DefaultTexture_*` name string is passed at the
creation of the object stored at its member, so the code ties each name to its offset (the investigator's PDB member
names, such as pDefaultTextureDiffuseMap, agree; the verifier did not re-read them). In creation order:

| # | Texture | gState member | Size | Stored value |
| --- | --- | --- | --- | --- |
| 1 | WhiteNoiseMapSmall | +0x100 | 8 x 8 | an 8 x 8 Bayer order, raw values 0..63 (not scaled to 0..255), each byte in all four channels |
| 2 | WhiteNoiseMap | +0xf8 | 128 x 128 | BSRandom bytes, each in all four channels (investigator only) |
| 3 | NormalMap | +0x108 | 1 x 1 | 0xffff8080 |
| 4 | DiffuseMap | +0x110 | 1 x 1 | 0xffff0080 (memory 80 00 FF FF) |
| 5 | Black | +0xb8 | 1 x 1 | 0xff000000 |
| 6 | White | +0xc0 | 1 x 1 | 0xffffffff |
| 7 | Grey | +0xc8 | 1 x 1 | 0x80808080 |
| 8 | FaceDetailMap | +0xe0 | 1 x 1 | 0x40404040 |
| 9 | SplineMap | +0x118 | 1 x 1 | 0xff808080 |
| 10 | DissolvePattern | +0x120 | 4 x 4 | a 4 x 4 Bayer order x 17, each byte in all four channels |

Then HeightMap (+0xd0) and TexEffectMap (+0xf0) take Black. In 1.10.155 the DiffuseMap member has 23 references and
NormalMap 60 (the investigator's equal 1.11 counts were not re-counted). Near miss: the NormalMap, DiffuseMap, Grey,
FaceDetailMap and SplineMap values are unique only as their store instruction `C7 01 imm32` (once in each exe; Black and
White are stored in many places); the raw value 0xffff0080 occurs 7 times in the 1.10 code and 6 times in 1.11, so a
value search does not find the default.

**R13, format and texel (a2 to a4; Read and Emulated).** CreateTextureFromBuffer copies the format into
D3D11_TEXTURE2D_DESC.Format as is, so 28 is the DXGI number, R8G8B8A8_UNORM (29 is its _SRGB, 87 B8G8R8A8_UNORM).
MipLevels = (abMipMaps == 0) (`sete`, 0x141d0ee88): 1 mip. DirectX::MakeSRGB runs only when abSRGB is set (0x141d0ee9c;
1.11 0x14181bd77), and the view takes the same format with ViewDimension 4 (0x141d0efbc..0x141d0efc6); MakeSRGB emulated
maps 28 to 29, 87 to 91 and 71 to 72. So neither the texture nor its view is sRGB. The texel is written by
`mov dword [rcx], 0xffff0080` (0x141d22124) into a 4-byte buffer: memory 80 00 FF FF, sampled (0.501961, 0, 1, 1), a
violet. Control (Emulated): PS 0x3 samples the normal as t1.zwxy into (R, G), then R*2-1, G*2-1 and z = sqrt(1 -
min(x^2 + y^2, 1)); read the same way, the NormalMap default 0xffff8080 gives (0.003922, 0.003922, 0.999985), SA-5's
flat normal. The BGRA reading gives a diffuse of (1, 0, 0.502, 1) and a normal of (1, 0.0039, 0), and fails the control.
Black and White read alike in both orders and cannot test the order.

**R14, binding (b1; Read).** R2's GetTexturePath 0x1427bd2e0 is BSShaderTextureSet::GetTexture(aiType, aspTexture,
abSRGB) (vtable +0x158, by RTTI; 1.11 0x14216a1e0, the entry at vtable 0x1424af090 + 0x158): an empty path binds +0x110
(DiffuseMap) when abSRGB is set, else +0x108 (NormalMap) (`cmovne`, 0x1427bd357..0x1427bd368). The flag picks, not the
slot number: LoadBaseTextures (0x14282bfe0; the 0x14282c0b0 variant goes through BSTextureSet::GetTexture 0x1427bcd90,
which falls back to it) passes abSRGB = 1 for slots 0 and 3 and 0 for slots 1, 2 and 7 (0x14282bffc, 0x14282c056), then
swaps a slot-7 NormalMap default for White (0x14282c067). Envmap, Eye, Glowmap, Parallax, ParallaxOcc, Dismemberment and
MultiLayerParallax call LoadBaseTextures, Face has an inline copy (slot 0 with abSRGB 1, 0x1428295fc), and no flag test
intervenes: an empty slot 0 binds DiffuseMap in every lighting class, on the material-file route and, by both reports'
verdict (b1), the block route (no caller from the block route into LoadBaseTextures is traced here; SA-18's Inferred
link stands). The material constructor 0x1428259f0 already puts DiffuseMap in slot 0 (mat+0x48, 0x142825a23), and
LoadTextureSet uses it as the 'slot 0 not loaded yet' sentinel (it loads the set only when mat+0x48 is the default or
null, 0x1428265a7). BSShaderManager::GetTexture 0x1427d61e0 gives a load that yields null the same default by abSRGB, or
+0xd8 under the cube flag (0x1427d6315..0x1427d632f). A failed BSMaterialDB::Demand skips ApplyMaterialData
(0x1427c44fe), so the block's set is kept. An empty slot 4 takes +0xd8 (ReflectionCubeMap; the member name is the
investigator's; that it holds R2's EyeCubeMap.dds was not read here) in both builds: 1.10.155 does it in
BSLightingShaderMaterialEnvmap::OnLoadTextureSet (0x142827a08 compares slot 4 with DiffuseMap, 0x142827a12 stores
+0xd8), 1.11 inside GetTexture, so it is not new in 1.11. Near miss: 'the slot number picks the default' is refuted by
slot 3. BMT's slot mapping (Fallout4MaterialPrecedence.cs 283 to 289) gives the same result for slots 0 to 3 and 7.

**R15, pixel side (b2; Read, one link Inferred).** DFPrePass PS 0x3 stores o0.xyz = t0.rgb x COLOR0.rgb x k, k =
(cb2[4].w == -1) ? 1 : 1 - cb2[4].w x cb12[30].x (k = 1 dry), with no pow, log or exp; o0.w is a constant. Real diffuse
files are sRGB-decoded: GetTexture passes abSRGB to Demand, and BSGraphics::CreateTexture calls BSGraphics::MakeSRGB
0x141d36850 under abForceSRGB (0x141d36f84). Both ends are Read; the middle (Demand to ArgsType::QIsSRGB to
CreateStreamingDDSTexture) is Inferred from PDB names. So the default enters the albedo as linear 0.501961, which an
sRGB file byte of 188 matches, not 128. ⚠ Carry (0.501961, 0, 1), alpha 1, in a linear pipeline; in a pipeline that
uploads sRGB textures as UNORM and never decodes them, carry bytes (188, 0, 255) (Emulated; Inferred as a statement
about such a pipeline). Emulated albedo: ChurchMainATowerA01:6 gives (0.501961, 0, 1); the EditorMarker shape of
NeuronBridge01NoCollision, vertex color (255, 127, 0), gives (0.501961, 0, 0). Group 8 census (Measured by the
verifier's one program; the investigator's 446 programs sampling t0 and 24 holding log or exp do not reproduce; the 24
recurs only as the pow-tint subset): 470 pixel programs, 469 sample t0, 180 hold log or exp: 122 gradient-remap programs
(technique bit 0x4000000; t0.R^(1/2.2) as the palette coordinate), 24 non-gradient programs with a pow-based tint of t0
toward cb2[2].rgb by cb2[2].w (0x1040002 and 0x40040002 among them) and 34 elsewhere. None is PS 0x2 or 0x3; whether a
tint technique applies to an empty-diffuse shape is Open.

**R16, the census (c1, c4; Measured by one program each, both readers agree).** Over Meshes, MeshesExtra and the 6 DLC
Main archives: 226,009 NIFs and 1,180,038 BS 130 lighting shapes; the base archive alone gives R1's 95,826 shapes,
77,766 named and 77,097 resolved, every resolved Name a version-2 BGSM. 56 shapes have an empty resolved slot 0
(Creation Club archives were not scanned):

| Route | Shapes | Archives |
| --- | --- | --- |
| .bgsm resolved, string 0 empty | 14 | 11 base, 3 DLCRobot |
| Block, empty slot-0 string | 28 | 12 base, 16 NukaWorld |
| Block, no texture set | 14 | 10 base, 4 MeshesExtra |

| Kind | Shapes | Records and facts |
| --- | --- | --- |
| Power-armor decal blanks | 14 | R17 |
| Explosion refraction planes | 11 (7 base, 4 NukaWorld) | 11 Fallout4.esm EXPL, plus 2 DLCRobot and 9 NukaWorld; slot 1 DarkSwirlsInvertTile_n; flags1 0x80418001 (Refraction, Fire_Refraction); vertex colors 0..255 |
| Editor helpers | 3 | MarkerStingwingAmbush01 (FURN StingwingWallInvAmbush01, 23 references: 21 in Fallout4.esm, 2 in DLCNukaWorld); MarkerBloodbugCeiling1 (FURN BloodBugCeilingInvAmbush01, 9 references); the EditorMarker shape of NeuronBridge01NoCollision (ACTI, 0 references) |
| Unused quads | 2 | Bld02CornerMetalCom01 and Bld04EndBrickCom01 (4 vertices, 2 triangles), named by no record |
| Test Pip-Boy on the Nuka-World animatronic | 11 | ARMA DLC04AnimatronicNakedTorso; not hidden |
| Load-screen body | 1 | BaseMaleBody:0 in STAT LS_DLC04PowerNuka (a load screen, 0 placed references); a candidate to show the default, visibility Open |
| Unresolved material file, no texture set | 14 | an absolute `C:\Projects\...` .BGSM Name that ships nowhere: BldStreaks01.BGSM (only BldStreaks01.BGEM ships; ChurchMainATowerA01:6, STAT OLDChurchMainATowerA01 with 1 reference, and a precombined copy), BrickWhite01R.BGSM (OldStateHouse Roof001:11, STAT with 3 references, SCOL OldStatehouseLS and 3 precombined copies), BldDustDecal01AlphaDecal.BGSM (5 floor-dust shapes) and SWCobbleStone.BGSM (2 sidewalks), the last 7 named by no record |

Near miss: '11 shapes in all' (SA-4 before this read): 11 is only the base archive's .bgsm route; the DLC archives add 3
and the block route 42. Where the default can show (no in-game observation): if drawn, the 14 unresolved-material shapes
are opaque violet x vertex color (the skip of ApplyMaterialData is Read, the draw Inferred; 2 of them are placed: the
Old North Church tower streaks and the Old State House roof patch); the visibility of the animatronic Pip-Boy and the
load-screen body is Open; whether the refraction technique samples slot 0 is Open. A further 733 shapes name a diffuse
file found in no texture archive (temp_v1_d.dds 185, gray.dds 159; Measured by the investigator only): they show the
default only if BSTextureDB::Demand yields null for a missing file (Open; R14's null-load rule then applies).

**R17, the 11 shapes are power-armor decal blanks (c2, c3; Measured, the alpha chain Read with two links Inferred).**
The 11 base-archive .bgsm shapes are PA_T45, PA_T51, PA_T60 and PA_X1 Body, T60 LArm, T60 LArm_1st and 5 load-screen
copies, each on `T60BodyDecal_Blank.BGSM` or `T60LarmDecal_Blank.BGSM`. The file: all nine strings empty, Alpha 0.0,
blend on with SRC_ALPHA / INV_SRC_ALPHA (factors 6 and 7), test off, threshold 128, Decal on. The block: flags1
0x8c4002xx (Decal, Dynamic_Decal), Alpha 0, NiAlphaProperty 0x10ED with threshold 128 (rewritten by R3), no vertex
colors. OMOD records PA_T45_Torso, PA_T51_Torso, PA_T60_Torso, PA_T60_LArm and PA_X01_Torso and the 3 load-screen STATs
Armor03PowerArmor06T51, Armor03PowerArmor07T60 and FactionBoS0401 name the base NIFs; ARMA records name only the
DLCRobot copies (R16's 3); no record names either `_1st` NIF by path; 19 MSWP records swap a painted decal in (12 name
the body blank, 14 the arm blank, 7 both). The alpha chain, Read: CreatePixelShaderFromStream copies each fxp entry's
32-byte constant table to object+0x58 (0x141d10d9e); all 18 group-5 pixel programs have table byte 6 = 8 (their size
bytes 08 and 0x26 match CB1[8] and CB2[38]); SetupGeometry writes [rdi+0x28] (times [[rdi+0x48]+0x13c] under the pass
flag) into dword 8 plus 2, cb2[2].z (0x14289df41..0x14289df6a); all 18 output o0.w = cb2[2].z (Lighting PS 0x1 among
them). Inferred: (1) that rdi+0x28 is the property's fAlpha, which R4's .bgsm Alpha replaced; (2) that a blended decal
draws through the forward group 5 (the rival, a deferred decal: all 470 group-8 programs have table byte 6 = 0xff and
288 output alpha cb2[0].z, a different constant). So, unswapped, the blanks very likely output alpha 0 and are invisible
(Inferred; not observed in game); if the mapping failed, every unpainted T-45, T-51, T-60 and X-01 torso and T-60 arm
would draw a blended violet decal.

**R18, BMT (d; Read): white at `0c1ad9c3e`, the engine default since `ca0876149`.** At `0c1ad9c3e` BMT bound white for
an empty slot 0 (GpuTextureCache12's WhitePixel on the native D3D12 path, white on the CPU sprite path for the
blended and vertex-colored untextured submeshes, a white base color factor in the model reader), and nothing outside
Fallout4MaterialPrecedence.cs read its EngineDefaults. Since `ca0876149` (Read at `614dc36d2`; none of its files has
changed since): Fallout4MaterialPrecedence holds the default once, `DefaultDiffuseLinear` (128/255, 0, 1) for linear
consumers and `DefaultDiffusePreviewPixel()`, RGBA bytes (188, 0, 255, 255), for BMT's preview pipelines, which upload
sRGB textures as UNORM (DdsGpuTexturePayloadParser; the GPU sprite views are R8G8B8A8_UNORM) and never decode them
(reference.frag.hlsl's bit-23 albedo is sample.rgb x vertexRgb), as R15 prescribes for each; the texel's alpha is 1
and the material's opacity stays separate. `Fallout4ResolvedLightingMaterial.UsesDefaultDiffuse` holds only when
`Slot(0)` is null or empty and `EngineDefaults[0]` is Diffuse, so a slot that names a file no archive holds is not the
default and keeps BMT's missing-texture fallback (GpuTextureCache12's WhitePixel on the native path). The native path
(ReferenceMeshCache12.UploadDecodedMesh, its empty-path branch) binds a pinned 1 x 1 synthetic texture of the
preview pixel under `DefaultDiffusePreviewKey` whenever a submesh carries the decoded `Fallout4Lighting` marker
(present only for a BS 130 lighting surface resolved through the precedence), ahead of the legacy NiMaterialProperty
diffuse and WhitePixel branches; the decoded mesh cache keeps its version, since its payload already holds the marker
and the path. GpuSpriteRenderer12.SubmitRenderCore binds a renderer-owned 1 x 1 default texture and
NifSpriteRenderer.CollectTriangles a static one for a submesh with `UsesDefaultDiffuse` and an empty
`DiffuseTexturePath`, with or without UVs, so neither skips it as untextured any more. The native GLB writer's factor
(`NpcGlbTintColorEncoder.BuildBaseColor`, through NifMaterialPreparation) is (`DefaultDiffuseLinear`, the material
alpha clamped to [0, 1]) when no diffuse image was prepared and the path is empty, ahead of the tint branch. The model
reader (`NifFallout4ShaderMaterial.ApplyLighting` with its own `UsesDefaultDiffuse`: a non-effect version-2 .bgsm
decides by its string 0, else no texture set, or a BSShaderTextureSet whose first string is empty or whitespace)
writes the base color (`DefaultDiffuseLinear`, the material file's Alpha, else the block's; opacity 1 when not
finite), and its `baseColorRule` fact names DefaultTexture_DiffuseMap. AssetModelThumbnailPersistence.Identity
appends `Fallout4DefaultDiffuseTileRule` (`fallout4-default-diffuse/v1`) to the Fallout 4 tile marker, so stored
Fallout 4 model tiles rebuild once and other games keep theirs. No path changed its alpha handling: a blended draw's
alpha is the texel's times the material alpha (`outAlpha` in reference.frag.hlsl and in the GPU sprite's
skin.frag.hlsl, the CPU rasterizer's ComputeBlendedOpacity), so the decal blanks, Alpha 0.0, draw at alpha 0. Tests:
Fallout4DefaultDiffuseTests (default suite); under RUN_BUCKET_B, Fallout4MaterialPrecedenceRetailTests'
EmptyPowerArmorDecalKeepsZeroOpacity (the blank takes the default and keeps Alpha 0.0, SRC_ALPHA / INV_SRC_ALPHA) and
EmptyChurchBlockTakesDefaultRatherThanNamedImageFailure (ChurchMainATowerA01's BldStreaks01 shape, whose .bgsm fails
to load, takes the default; it pins the binding, not whether the game submits the shape); under RUN_GPU_TESTS,
GpuSpritePipelineIntegrationTests (the bound bytes (188, 0, 255) with and without UVs, a named-texture control,
material opacity 0, 0.5 and 1). The integrator's acceptance
(docs/complexity/fo4-default-diffuse-callable-cost-20261113.json and its working-state record of November 13): the
1920 x 1920 native capture of ChurchMainATowerA01 before and after is byte-identical (SHA-256 13569db4...), so no
visual benefit is claimed; a saved Blender file of that model (Shared `ba2b346c`) carries linear [128/255, 0, 1] on
the connected color path of ChurchMainATowerA01:6 (BldStreaks01.BGSM), and its GLB at Shared `715bdc57` saves within
the 512 MiB image budget and passes the Khronos validator (0 errors, 0 warnings, 2 infos); full material, render and
game fidelity stay open. SA-4 and O-3 state what remains.

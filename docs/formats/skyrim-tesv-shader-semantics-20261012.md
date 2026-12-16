# Skyrim LE shader semantics, read from TESV.exe (2026-10-12)

**Sources.**
- **Code:** `Sample/DebugSymbols/The Elder Scrolls V - Skyrim (PC)/TESV.exe` (COFF 0x51E657AD) with `TESV.map` of the same timestamp. The bsshader code is mostly unoptimized, so `GetFlag` calls (0x0048B3F0: ((u64 at property +0x20) >> n) & 1, SLSF1 in the low dword, SLSF2 in the high) can be cross-referenced call by call.
- **Shaders:** the retail `Skyrim - Shaders.bsa`: lighting pixel shaders `shadersfx/lighting/059/p<technique>.fxp` (120 packages, 8,652 shaders), vertex and effect shaders in `shaders001.fxp`, decoded as D3D9 SM3 with their constant tables.
- **Investigator:** `TestOutput/skyrim-shader-re-20261012/` (`REPORT.md`; `scripts/tlib.py`, `s01..s16`, `s20..s25`, `s30` (unicorn emulation of TESV.exe functions); `out/flag_xref.txt`, `out/lighting_ps_census.txt`, `out/emulation.json`, `out/measure_*.json`, decoded shaders under `out/shaders/`).
- **Independent verifier:** `TestOutput/skyrim-shader-re-verify-20261012/` (its own PE loader, map parser, capstone call-site scanner `vlib.py`, unicorn harness `vemux86.py`, BSA reader, D3D9 decoder `vd3d9.py`, a numeric SM3 interpreter that probed every shader `vemu.py`, and a NIF 20.2.0.7 walker checking every block against the header's size table `vnif.py`; per-drawable rows `out/v14_rows_*_all.jsonl`, the shipped pixel-shader table `out/v05_lighting_ps_rows.json`). It never opened the investigator's scripts or outputs. Binding where they disagree.
- **Implementation:** cut-2 packages K4 (`TestOutput/cut2-k4-skyrim-le-reader-20261012/`) and K4b (`TestOutput/cut2-k4b-skyrim-shader-semantics-20261012/`, `NOTES.md`, receipts), cycle 11.
- **Labels.** [READ] disassembly or shader bytecode read by hand; [EMULATED] the function run under unicorn, or the shader run on the SM3 interpreter; [MEASURED] the five LE mesh archives (32,286 files, 0 errors; every placed NiTriShape, NiTriStrips or BSSegmentedTriShape with a data block: 82,563 lighting and 6,304 effect drawables); [INFERRED] rests on a stated assumption.
- ⚠ **The retail Steam TESV.exe is a different build** (COFF 0x51437CE5) whose `.text` is SteamStub-encrypted (entropy 8.0000, a `.bind` section holds the entry point): 0 of 3,773 code windows from the symbol build appear in it (control: 170 of 480 `.rdata` windows do). Its technique fallback, cull and clamp tables are byte-identical and all 110 constant/sampler name strings are present, so it is INFERRED to behave the same; matching tables do not prove matching code.

**Verdict.** Every rule of K4's nif.xml mapping was checked against the engine: most confirmed, several corrected, all moved from Assumed to read. The verifier confirmed every item, corrected one count (Glossiness <= 0 is on 421 drawables, not 0) and qualified two claims (Soft_Lighting's slot 2 on "any type", and the vertex-alpha exception's key).

## 1. Loaders and technique selection [READ, EMULATED]

- **Lighting loader** `BSLightingShaderProperty::LoadBinary` 0x00E309A0: a u32 Shader Type into `CreateOnScrapHeap` 0x00E42DF0 (jump table 0x00E43128: 0 Base, 1 Envmap, 2 Glowmap, 3 Parallax, 4 Facegen, 5 FacegenTint, 6 HairTint, 7 ParallaxOcc, 8 Landscape, 9 LODLandscape, 10 Snow, 11 MLP, 14 Snow, 16 Eye, 18 LODLandscape, 19 Landscape; 12, 13, 15, 17 null). `BSShaderProperty::LoadBinary` 0x00E1DA60 reads the u64 flags into property +0x20, the UV offset into material +8 and the scale into material +0x18. The material tail (0x00E43D90): +0x4C clamp, +0x54 Alpha, +0x58 refraction, +0x5C gloss, +0x30 specular color, +0x60 specular strength, +0x64 Lighting Effect 1, +0x68 Lighting Effect 2. The constructor (0x00E30D50) allocates a BLACK emit color (a copy of `NiColor::BLACK`, 0x017429D4), sets the emissive multiple to 1.0 and sets Own_Emit, ZBuffer_Test and ZBuffer_Write; LoadBinary then overwrites the whole flag word. `LinkObject` 0x00E30A80 links the texture set to material +0x50 and loads it only when Multiple_Textures is clear (0x00E30B17).
- **Effect loader** `BSEffectShaderProperty::LoadBinary` 0x00E47010: flags and UV, the source texture (+0x60), misc byte 0 -> +0x68 (clamp) and byte 1 -> +0x69 (influence) only when non-zero (0x00E470A9; bytes 2 and 3 never read), falloff (+0x30), base color (+0x40), scale (+0x5C), soft depth (+0x58), greyscale texture (+0x64). Defaults (0x00E68650): WHITE base, scale 1, depth 100, clamp 3, influence 0xFF.
- **MakeValidForRendering** 0x00E31260: Glossiness <= 0 becomes 1.0, gated on SLSF1 0 Specular (`GetFlag(0)` at 0x00E313B5, the store at 0x00E31406) [verifier]; Tree_Anim without Vertex_Colors is cleared; Eye_Environment_Mapping on a geometry with no skin instance is cleared (0x00E3146A..0x00E314BD); Specular is cleared when Specular Color x Strength is black (0x00E314C2..0x00E314F9); Localmap_Hide_Secret swaps the diffuse for the hide-secret map. It also compares SLSF2 5 with the data's colors (0x00E31269..0x00E312A7; outcome not traced; flag and data agree on 55,084 of 55,084 retail drawables).
- **DetermineBaseTechnique** 0x00E315D0 (emulated for every bit; names from `GetTechniqueName` 0x00E5C2B0): feature bits Vc 0x1 <- SLSF2 5; Sk 0x2 <- SLSF1 1; Msn 0x4 <- SLSF1 12; Pt 0x8 <- SLSF2 8 (a packed-tangent vertex format, vertex shader only); Spc 0x400 <- SLSF1 0 or SLSF2 9; Sss 0x800, Rim 0x1000, Bk 0x2000 <- SLSF2 25, 26, 27; Projuv 0x10000 <- SLSF1 23; aniso 0x20000 <- SLSF2 21. The unique feature in bits 21..26 (a later rule overrides an earlier one): Env <- SLSF1 7; Glow <- SLSF2 6; Parallax <- SLSF1 11 (only without bit 28); Facegen <- SLSF1 10; FacegenRGBTint <- SLSF1 21; Hair <- SLSF1 18; POM <- SLSF1 28; MTLand <- SLSF1 14; MTLandLODBlend <- SLSF2 14; LODLandNoise <- SLSF2 1; MLP <- SLSF2 24; Tree <- SLSF2 29; LODObj <- SLSF2 2; LODObjHD <- SLSF2 31; MultiIndexSnow <- SLSF2 9 with SLSF1 23; Eye <- SLSF1 17. No other flag bit contributes.
- **GetPixelShaderID** 0x00E641D0 forces Vc on (every shipped lighting pixel shader is a Vc variant), clears Pt, and clears Sk unless Msn.
- **FindLoadedTechniqueID** 0x00E59FA0 [CORRECTED by the verifier]: tries the technique with each of the ten masks of the table at 0x01484EEC (0x800, 0x1000, 0x2000, 0x3800, 0x20000, 0x400, 0x40000, 0x40400, 0x3C00, 0x23C00) stripped INDEPENDENTLY from the original, then strips the unique feature (never 14) and repeats; both the vertex-shader and the pixel-shader maps must hit. Retail: Sss is stripped on 7 type-11 Windhelm ice walls (0x01603C01 -> 0x01603401), Rim on 3 type-3 test meshes (0x00601401 -> 0x00600401), and the 12 retail POM drawables fall back to the plain technique because no ParallaxOcc pixel shader ships (no `pe00001.fxp`).

## 2. Lighting shader rules

| # | Rule | Verdict | Evidence |
|---|---|---|---|
| 1 | Specular | Color and Strength apply only under the Spc bit (SLSF1 0 or SLSF2 9, 0 retail); pow(sat(N.H), Glossiness) x DirLightColor x mask x (Color x Strength) x the specular LOD fade, added after the vertex-color multiply; mask = the normal map's alpha in tangent space, slot 7's red in model space; Glossiness does nothing without Spc | READ, EMULATED, MEASURED: 291 retail specular shaders with black Color x Strength are cleared; Glossiness <= 0 on 421 drawables (all exactly 0.0; 6 with Specular set, all black, so no pixel changes) [verifier; the investigator wrote 0] |
| 2 | Emission | Own_Emit gates only the STORE of the stored color (0x00E30A20..0x00E30A3A; the stream is read anyway), so without it the constructor's black stays; EmitColor = color x Emissive Multiple (`GetEmitColor` 0x00E5CCB0), uploaded every draw as pixel constant 7 (0x00E5BDC0 from SetupGeometry 0x00E5AE79) and ADDED TO THE LIGHT SUM, which then multiplies the diffuse texture and the vertex color; under Glow, EmitColor x glow.rgb into the same sum; External_Emittance swaps in the reference's color at run time | READ; census of 8,652 pixel shaders: one EmitColor read each, an `add` in 7,852 and the glow `mad` in 800; a separate additive emissive fits 0 of 8,652 (verifier probes: the emission scales 0.5:0.5 with the diffuse texel and VC.rgb in 7,011 shaders; 276 Projuv/MTLand variants scale with VC only; 885 Facegen/LOD scale with VC and nonlinearly with diffuse; 480 Hair with diffuse and with VC only through VC.g) |
| 3 | Culling | batch sublist = alpha-test bit OR ((flags64 >> 35) & 2); sublists 2 and 3 draw with D3DCULL_NONE (`RenderBatches` 0x00E6DDD0; `SetCullMode` 0x00E9F0A0 over the table 0x015FC944 = (2, 2, 3, 1, 1)), the decal and blended lists the same; default CW. Exception: SLSF2 22 No_Transparency_Multisampling forces sublist 4 (CW); 0 retail co-occurrences | READ, MEASURED |
| 4 | Depth | SLSF1 31 ZBuffer_Test and SLSF2 0 ZBuffer_Write; default compare LESSEQUAL (`SetDefaultRenderStates` 0x00783440, `SetZFunc(3)`); Decal and Dynamic_Decal drop the Z write and add a depth bias (the batch renderer's decal block 0x00E6EF74..0x00E6EFE3 is BSShaderProperty-generic) | READ |
| 5 | Vertex colors | the Vc bit from SLSF2 5; without it the vertex shader writes COLOR = 1 (VS 0x0 `mov o5, c8.x`, VS 0x1 `mov o5, v5`); the pixel shader multiplies lit diffuse by VC.rgb (not specular, not environment). Hair uses only VC.g, as the tint weight; Tree uses VC.a as the flutter weight; effect shaders force SLSF2 5 on whenever the data has colors (`SetupGeometry` 0x00E47590) | READ, census, MEASURED: flag <=> color data 55,084 of 55,084 |
| 6 | Vertex alpha | ⛔ TESV.exe NEVER reads SLSF1 3 Vertex_Alpha (184 GetFlag call sites enumerated, no 3; no 64-bit shift helper with count 3; a byte/word/dword inline sweep of all 142,534 functions finds 93 bit-3 candidates, all Havok, GFx, database or terrain bitfields; only `BSShaderData::SetupShaderFlags` 0x00E669AA sets it). Every lighting pixel shader multiplies oC0.w by VC.w except the Tree (480), LODObj (4), LODObjHD (4) and MTLand (80) families. So vertex alpha is opacity whenever Vc is on and the LOADED unique feature is not Tree, LODObj, LODObjHD or MTLand [CORRECTED by the verifier: keyed on the loaded technique, not the flags: Tree_Anim with Eye_Env selects Eye, with MultiIndexSnow selects MultiIndexSnow; Landscape with No_LOD_Land_Blend selects MTLandLODBlend, which does multiply VC.w] | READ, EMULATED: a ratio probe over all 8,652 pixel shaders under both bool settings gives 8,084 exact 2:1 and 568 independent; MEASURED: of the 7,485 colored drawables with VC.a < 1 and blend or test, K4's flag rule and the engine agree on 7,296 and differ on exactly 189 Tree_Anim drawables (189 of 195 Tree_Anim have Vertex_Alpha, VC.a < 1 and blend or test; K4 used their vertex alpha, the engine does not); the opposite case (Vertex_Alpha clear, VC.a < 1, blend or test) is 0; "always" fails 568 shaders, "never" 8,084 |
| 7 | UV transform | TexcoordOffset = (offset.u, offset.v, scale.u, scale.v) (`MaterialSetupConstantTextureTransform` 0x00E5BB20, VS constant 5); every read uses .zw as the multiplier and .xy as the addend (510 `mad oT, uv, c4.zw, c4.xy`, 34 on a computed coordinate, 64 one-dimensional forms) over 608 vertex shaders; one transformed UV feeds every UV-sampled texture; the environment cube uses the reflection vector | READ, census |
| 8 | Slot roles | the table below; four corrections to K4: (a) a type-1 shader with no slot 5 uses the normal map's alpha as its environment mask (3,974 retail); (b) slot 2 is the soft-lighting map whenever Sss survives the fallback, on any Shader Type the shipped variants allow (3,688 retail; the verifier qualifies "any type": Parallax, POM, MTLand, LOD and MultiIndexSnow ship no Sss variant); (c) type 7 POM never renders as POM; (d) a model-space normal decodes as (x, y, z) = (R, B, G) x 2 - 1 (`p405`: `mad r1.xyz, r2.xzyw, 2, -1`; all 1,044 Msn pixel shaders read (x, z, y), the 7,408 tangent-space ones (x, y, z)) | READ, EMULATED, MEASURED |
| 9 | Tints | Hair (`pc00001`): lit diffuse x lerp(1, HairTint, VC.g), no VC.rgb multiply (`add r1, -1, TintColor; mad r1, v4.y, r1, 1`; VC.r and VC.b inert in all 480 Hair shaders). Skin (`pa00001`): per channel d^2 + 2 d T (1 - d), then x (1.01171875, 0.99609375, 1.01171875) (fits 560 of 560 FacegenRGBTint shaders, the rival d x T 0); at T = 0.5 the overlay returns d but the scale still applies, so NO tint leaves the diffuse unchanged [verifier wording] | READ, EMULATED, MEASURED: hair with VC.g < 1 on 1,061 of 11,115 (all gray, 1,047 with blend or test); 0 of 1,639 retail skin tints are 0.5 (81 distinct) |
| 10 | Material alpha | MaterialData.z = Alpha x fade (`GetRenderPasses` 0x00E31F96..0x00E32035); out.a = diffuse.a x MaterialData.z (x VC.w per row 6) | READ |
| 11 | Sampler | `MaterialSetupTexture` 0x00E5C060 applies the material's +0x4C clamp to every material texture; address tables U = (3, 3, 1, 1), V = (3, 1, 3, 1), identical to BMT's `NifModelRenderStateMapping.Clamp` | READ |
| 12 | Environment term | EnvmapData = (scale, mask present ? 1 : 0) (`SetupMaterial` 0x00E5A74B..0x00E5A7A9); env = cube x mask x scale x the envmap LOD fade x (ambient + EmitColor + direct light), added after the VC multiply, not tinted by base color or VC; `lrp r0.w, c7.y, r1.x, r2.w` picks the mask (slot 5 red) or the normal map's alpha. The fallback covers Envmap, Eye and MLP (for MLP the mask is slot 5 -> +0x78) [verifier] | READ, EMULATED: a probe over all 2,480 EnvmapData shaders (Envmap 1,440, Eye 240, MLP 800): y = 0 leaves the mask inert and uses the normal alpha, y = 1 uses the mask |

**Slot table** (`SetupMaterial` 0x00E5A630, jump table 0x00E5AC90; `LoadTextureSet` per class):

| Slot | Material field | Engine texture | When |
|---|---|---|---|
| 0 | +0x3C | Diffuse | always |
| 1 | +0x40 | Normal | always |
| 2 | +0x44 | SubSurface (9) | Sss or Rim survives, any type (0x00E5ABC4..0x00E5AC28) |
| 2 | +0x70 | Glow (6) | Glowmap, type 2 |
| 2 | +0x78 | SubSurface (9) | Facegen |
| 3 | +0x70 | Height (3) | Parallax, type 3 |
| 3 | +0x74 | Facegen1 detail (8) | Facegen |
| 4 | +0x70 (Env, Eye), +0x74 (MLP) | Env (4) | Envmap, Eye or MLP |
| 5 | the next field | EnvMask (5) | the same; empty -> the default normal map is bound, EnvmapData.y = 0 and the shader uses the normal alpha (an empty slot loads as a NULL fixed string, 0x00C2EE20; `GetTexture` 0x00E5D600 skips it; 0x00E5C1B0 binds the default) |
| 6 | +0x70 | Facegen0 tint (7) or MLP (14) | Facegen or MLP |
| 7 | +0x48 | Specular (2) | Spc with Msn, or Msnspu 0x100000 (no NIF flag sets it) [verifier] |
| 7 | +0x48 | BackLightMask (15) | Bk |

## 3. Effect shader rules [READ, EMULATED, MEASURED]

- **Base color:** without the palette, (r s, g s, b s, a) x VC x texture (s = Base Color Scale). Palette color is active only with the flag AND a non-null greyscale texture (`DetermineTechniqueID` 0x00E47CE0): rgb = palette(u = source.g, v = BaseColor.r x VC.r) x scale, BaseColor g and b unused (134 retail shaders have g or b != r); `SetupMaterial` 0x00E697BD uploads BaseColor raw and moves the scale to BaseColorScale. Palette alpha: a = palette(u = source.a, v = BaseColor.a x VC.a x falloff x property alpha).a. Retail: 2,022 palette color and 1,988 palette alpha; 18 flags without a texture (1 color, 17 alpha) render the plain path; 1,266 palette shaders have VC.r != 1. Plain palette pixel shaders: color 52 of 52, alpha 52 of 52, a swapped-channel rival 0 of 52.
- **Lighting:** lit needs SLSF2 30 Effect_Lighting AND the INI bLightingEnabled (0x015FBD88, initially 1): color x lerp(1, directional + 4 point lights, influence); unlit: color x lerp(1, external emittance or white, influence); influence = misc byte 1 / 255 (0x00E6A930).
- **Falloff** (the Fo bit 0x210 only from SLSF1 6, 0x00E47D55 / 0x00E47F8A): t = sat((abs(N.V) - start) / (stop - start)); weight = t^2 (3 - 2t), a SMOOTHSTEP (vertex shader 0x292; all 52 effect vertex shaders reading FalloffData are smoothstep, a linear ramp fits 0 of 52); it multiplies the source texture's alpha only; a zero span is a step (0 of 2,414 retail).
- **Weapon_Blood** (`GetFlag(0x31)` at 0x00E47DF9) selects the Blood technique 0x8000, visible: all 239 retail drawables resolve to shipped Blood shaders (0x9082 x147, 0x9083 x92), source ZERO and destination SRCCOLOR; it rebuilds color and alpha from an alpha ramp against AlphaTestRef, fFalloffThreshold and fAlphaToRGBScale (described, not transcribed).
- **Inferred** [verifier]: 8 effect drawables of `meshes/actors/spriggan/sprigganfxtestunified.nif` request 0x280292, whose pixel shader does not ship, so `SetupTechnique` 0x00E691D0 would skip the pass; the other 6,296 resolve to a shipped pair.

## 4. Annotations and inert flags [READ, census]

- **Lighting Effect 1 and 2** (uploaded by 0x00E5B5D0; setters `SetSubSurfaceLightRolloff` +0x64 and `SetRimLightPower` +0x68): Soft_Lighting reads LE1 (2,640 Sss-only shaders read .x only), Rim_Lighting reads LE2 as its `pow` exponent (1,440 Rim/RimBk shaders read .y only), SssRim reads both, Back_Lighting reads neither and samples the slot-7 mask (800 Bk-only shaders). ⛔ K4's "Rim = LE1, Back = LE2" fails.
- **Inert on retail:** Sparkle (type 14) needs MultiIndexSnow with Projected_UV (0 retail); the POM parameters (no POM shader ships); EnvMap_Light_Fade has no reader at all (only the setter 0x00E66AFF; set on 69,614 retail drawables); Temp_Refraction is a run-time flag (`SetRefractionRecurse`; readers in the depth pass, AcceptsEffectData, the effect pass list and inline tests in `GetRenderPasses_ShadowMapOrMask`, 0x00E339FD `and 0xc008004`, 0x00E33DE2 `and 0x8004`; 0 retail); Pt (SLSF2 8, nif.xml's "Character_Lighting") is a vertex format cleared by GetPixelShaderID (0 retail); Multiple_Textures makes `LinkObject` skip the texture set entirely (0 retail); lighting Weapon_Blood is a run-time blood-decal marker (0 retail). ⚠ Inline flag tests do exist in bsshader code (`GetRenderPasses_ShadowMapOrMask` tests SLSF1 bits 2, 15, 26 and 27), so "GetFlag is never inlined" is not absolute; the byte-granular sweep still finds nothing for bit 3 or bit 47.
- **Type 11 MLP** has five floats (thickness, refraction scale, inner texture scale u and v, environment strength); the fifth is read only when a stream field at +4 exceeds 0x4A (INFERRED: the BS version, 83 here). Type 16's eye centers go to the vertex constants Left/RightEyeCenter.
- **BSLODTriShape:** the three sizes are consecutive triangle counts (sizes at +0xB8). Level L (1..3) draws the first size[0] + ... + size[L - 1] triangles from index 0 (0x00C57E90); level 0x80 | k draws size[k] alone from index 3 x (the sum before k) (0x00C57E20), the crossfade pass ((byte & 0xF) | 0x80, 0x00C57DE0, used at 0x00E3323A). The default level is 3, the whole list (`GetRenderPasses` 0x00E31B41). Distance matters only through the BSFadeNode mesh LOD (0x00E1D2FE): distance > d1 gives level 1, d2 < distance <= d1 level 2, else 3 (INI fMeshLODLevel1/2Fade). Retail: the size sum equals Num Triangles on 2,458 of 2,458 (a consistency check only; the code read settles the semantics), and 1,719 have size[0] = 0 and draw nothing at level 1.

## 5. Retail controls

| Control | Investigator | Verifier |
|---|---|---|
| VC flag <=> color data | 55,084 / 55,084 | the same |
| Vertex_Alpha on colored drawables | 10,255, all VC.a < 1 | 10,255 (18 more set it with no colors) |
| Vertex_Alpha clear, VC.a < 1, blend or test | 0 | 0 |
| Vertex_Alpha clear, VC.a < 1, no blend or test | 811 (all .bto) | 811 |
| Tree_Anim + Vertex_Alpha + VC.a < 1 + blend or test | 189 of 195 | 189 of 195 |
| Hair with VC.g < 1 | 1,061 of 11,115 | the same |
| Skin tint exactly 0.5 | 0 of 1,639 | the same |
| Type 1 env with no slot 5 | 3,974 of 6,574 | the same |
| Soft_Lighting with slot 2 filled | 3,688 | the same |
| Specular with black Color x Strength | 291 | 291 |
| Glossiness <= 0 | 0 | **421** |
| Effect palette color / alpha | 2,022 / 1,988 | the same |
| Effect Weapon_Blood | 239 | 239 |
| Falloff start == stop | 0 of 2,414 | the same |
| BSLODTriShape sum == Num Triangles | 2,458 / 2,458 | the same |

## 6. What BMT does

Landed with cut-2 K4 and K4b (cycle 11): the Skyrim LE key (20.2.0.7, user 12, BS 83) reads through the full model reader, and its materials follow sections 1 to 4 (`NifSkyrimShaderTechnique`, `NifSkyrimShaderMaterial`; every rule moves from the material's `assumptions` to a `reverseEngineered` list citing its address).

- **Technique:** MakeValidForRendering, DetermineBaseTechnique, GetPixelShaderID and FindLoadedTechniqueID over the 120 shipped lighting pixel-shader packages (the verifier's census). ⚠ The vertex-shader map is NOT modeled (its id list was never extracted); against the verifier's aggregates the model differs on one drawable (an Eye_Environment_Mapping shader on an unskinned geometry in HearthFires' `byohhousetrophyelk01.nif`, which MakeValidForRendering clears first). The geometry facts the selection needs join the material key only where they matter (`|skyrim-eye-unskinned`, `|skyrim-effect-colors`).
- **Exact carriers:** vertex alpha by the loaded technique; vertex colors (effect shaders from the data); specular under Spc with Glossiness <= 0 -> 1.0 under SLSF1 Specular; the environment mask layer (slot 5 red, or the slot-1 normal map's alpha with swizzle (A, A, A, A)); the slot roles; BSLODTriShape read whole (level 3), with its sizes, levels and crossfade ranges as the primitive's native `lod` fact and a `bmt.nif.lod-shape` diagnostic.
- **`approximated` rows** (the reason holds the engine's formula): "Emission" (Shared's emission is additive and cannot be multiplied by the base color), "Hair Tint Color" (with vertex colors and a non-white tint), "Falloff curve" (Shared's `SceneViewAngleOpacity` is linear).
- **`uncarried` rows:** "Skin Tint Color" (the overlay), "Environment term" (its lighting), "Greyscale_To_PaletteColor" and "Greyscale_To_PaletteAlpha", effect "SLSF2 Weapon_Blood", "SLSF1 Localmap_Hide_Secret", the Soft (LE1), Rim (LE2) and Back annotations when their bits survive the fallback; model-space normal maps are omitted with the (R, B, G) decode in the reason (Shared has no normal-space declaration).
- **Retail pins** (`Cut2NifK4RetailTests`, the reader's population, which adds the BSLODTriShape drawables): Tree 280 (135 of the reports' 189 draw and 54 hold no triangle; the reader adds 145 BSLODTriShape), environment mask 3,990 (one of the reports' 3,974 has an empty slot 4; the reader adds 17 BSLODTriShape), soft-light slot 3,799, Blood 239, Glossiness <= 0 437 (none declared under K4b), over 32,286 files with 16 refused (non-finite data).
- **Skyrim SE** (cut-2 K5, cycle 11): the BS 100 shader layout is the BS 83 one, so K5 applies every rule above unchanged but records each as Assumed ("Skyrim SE, carried over from TESV.exe (SkyrimSE.exe not read ...)"), one `bmt.nif.skyrim-se-shader-assumed` diagnostic per shader block. SkyrimSE.exe has not been read.

## 7. Open

The vertex-shader map of FindLoadedTechniqueID (the 220 lighting vertex-shader ids in `shaders001.fxp`); MakeValidForRendering's Vertex_Colors-against-data comparison; the NIF tangent/bitangent mapping to the vertex declaration (`CreateVertexDecls` 0x00E58B00; the files settle the order: the array along U goes with a normal map's red, fallout4-bslighting-materials-20261029.md R21); the Blood formula in full; the effect DetermineTechniqueID (the 8 spriggan drawables); whether the retail build's code matches the symbol build's; every rule at the SE key (SkyrimSE.exe). Shared carriers that would make the approximated and uncarried rows exact: a view-angle opacity curve (smoothstep), emission in the light sum, normal-map space, a vertex-channel-weighted tint, an overlay tint, an environment term with its lighting rule, LOD index ranges.

## 8. Original NPC composition and the native skin route (2026-10-24)

These rules are read from the timestamp-matched symbol executable above, not inferred from a
successful render or asserted as retail-version/Skyrim SE equivalence. The bounded actor path
uses the selected original plugin/FormID, its sex-specific RACE skeleton, actual ARMA model and
TXST owners, and baked NPC FaceGen NIF. It does not regenerate the face from a base-head TRI.

- **Effective sex:** `TESObjectARMA::GetBipedTESModel` `004E4DC0` and `GetBipedModel` `004E4E00`
  fall back from an empty female model to the authored male model only. `AddToBiped` `004E4BF0`
  selects the corresponding effective-sex material too. An absent male model does not borrow female.
- **Weight endpoints:** `BipedAnim::LoadBipedParts` `0049C8E0` loads the authored `_0`/`_1` pair.
  Exact normalized 0 clones the lower source (`0049D5B4`); exact 1 clones the upper
  (`0049D5E4`). Interior weights call `BSBodyMorph::CreateBody` `00C89DF0` with `1-weight`.
  BMT prepares the two exact endpoints and requires the companion; interior interpolation remains refused.
- **Partitions:** `SetBipedPart` `0049BFE0` establishes the occupied model per biped slot using
  the effective-sex ARMA priorities/model count. `HideShowSkinParts` `0049EB30` maps 130–161
  and 230–261 to 30–61. Only occupied models are loaded; their own-slot shortcut already has
  the selected model identity. Visibility follows the occupied model's case-insensitive path identity,
  not subtraction of an ARMO mask from an entire skin mesh. BMT preserves original triangle order
  and winding and requires the partition groups to cover the source mesh exactly. The existing
  FO3/FNV gore policy remains the default outside this original-LE actor extraction.
- **Shield:** `AttachToParent` `00499710` first requires authored `Prn` metadata, then selects
  the literal `Shield` node for the shield ARMO branch (`004998F9`). `NiNode::AttachChild`
  `00C2AB40` changes the parent without rewriting local TRS; ordinary world propagation
  `00C31950` composes local and parent rotation, translation and scale. BMT retains source-local
  vertices and a live attachment node. It adds no guessed forearm offset or compensating scale;
  the alternate parent-transform flag `0x200` remains refused. `NiAVObject::LoadBinary`
  `00C2B852–00C2B864` reads these four serialized flag bytes directly into runtime `+0x98`,
  which `00C3195E` tests; this is not an inferred friendly flag name.
- **Body tint:** `TESNPC::Load` `005E7421–005E74F3` truncates QNAM float ×255 into stored RGB
  bytes. `CalculateBodyTintColor` `005F16E0`, called without tint regeneration by the biped
  material path, extracts those bytes with stored Float32 `1/255` (`005F1A30`). Fixed Lydia's
  original QNAM bytes `d0ce4e3fcfcd4d3fcecc4c3f` give 206/205/204. This is distinct from hair tint.
- **Textures and shader:** `DoAdjustSkinComplexion` `004A15D0` applies the selected biped TXST
  only to Facegen/FacegenRGBTint shader shapes, converting flag10 to flag21 when required.
  `BGSTextureSet::GetTextureFilename` `0056B380` maps shader slots to TX file slots
  `[00,01,03,04,05,02,06,07]`. Lydia's `3EDE7`/`3EDE9` have diffuse TX00, model-space normal TX01,
  skin/SSS TX03 and specular TX07, DNAM `6`. BMT's typed native material carries these separately
  from generic tint and FO4 specular semantics. It uses the section-2 skin overlay and model-space
  `(R,B,G)` normal decode, plus the recovered directional soft-light and specular terms. The local
  shader/PSO route uses the existing consumer-owned compilation/pipeline lifetime; Shared is unchanged.

The actor source/synthetic/native qualification gates are separate from the engine reads. Original
Lydia is selected by NPC `000A2C8E` (`HousecarlWhiterun`) in the pinned installed original master;
a voice type or FUZ filename is not actor identity. Generic Skyrim `ActorInspector`, original-Skyrim
speech/clock binding, interior-weight interpolation and other unprepared material/attachment profiles
are not enabled by this native viewer path. The generic Shared model exporter still has the earlier
carrier limitations; this local native route does not establish whole-game rendering parity.


## 9. Direct-NPC template groups (2026-10-24) [READ]

This section is a static read of the original-Skyrim symbol build, not a Fallout
inheritance rule transferred to Skyrim. Its exact inputs are:

- `Sample/DebugSymbols/The Elder Scrolls V - Skyrim (PC)/TESV.exe`: 20,807,680 bytes,
  SHA-256 `311e71737b597ddc02a8d26d83bb5b0b2896c9041a69f580e1b4de875c4bb8bd`;
  PE machine `0x014C`, image base `0x00400000`, COFF timestamp `0x51E657AD`.
- The adjacent `TESV.map`: 41,662,359 bytes,
  SHA-256 `fed7f0b964ea752fe677f4c413c37c97b5cad21541755c69c701a66423b288b2`.

The map names `TESNPC::CopyFromTemplateForm(TESActorBase*)` at `0x005EAC70`.
The complete function ends at `0x005EB5B9` (RVA `0x001EAC70`, file offset
`0x001EA070`, 2,378 bytes; range SHA-256
`59defe56f4d127695a10d1779968a0909e7a0ce4431542855f602d391300bab4`).
Addresses below are virtual addresses in this exact image; all offsets are hexadecimal.
The method's receiver is the `TESActorBaseData` component at `NPC + 0x20`.

### Dispatch and parent order

`GetTemplateUseFlag` at `0x00470F10..0x00470F53` computes `1 << index` and tests
that bit against the U16 at component `+0x16`. Thus index 1 means Use Stats
`0x0002`, and index 8 means Use Inventory `0x0100`; the argument is not a mask.
If both the stored template and explicit argument are null, `CopyFromTemplateForm`
returns before processing the flags (`0x005EAC7C..0x005EAC8B`).

For a concrete parent, `0x005EACF2..0x005EAD25` checks its stored template and
`QCopiedTemplate()` (internal bit 15), and calls the parent's virtual
`CopyFromTemplateForm` before the child's group copies. Completion sets that copied
bit at `0x005EB5AC..0x005EB5B1`. This supports resolving each proved group through
a direct NPC chain to the first actor that does not request that group.
The engine also has explicit-actor, leveled-template and default-NPC dispatch
(`0x005EACAF..0x005EACF0`); an inspection tool's refusal of those unimplemented
branches is not a claim that the engine refuses them. The read does not establish
a safe engine policy for malformed cycles.

### Use Inventory: replacement, including empty outfits

The branch `0x005EAD8C..0x005EADF7` tests index 8. It calls
`TESContainer::CopyComponent` at `0x00473EA0..0x00473FA4`, which calls
`FreeObjectList` (`0x00473B30..0x00473BD3`) before cloning the parent's entries.
It replaces the child's container; it does not merge leftover child CNTO items.
`ContainerObject::Copy` (`0x004739C0..0x00473A63`) preserves count and item, and
copies nondefault extra data through `ContainerItemExtra::Copy`
(`0x00410D90..0x00410DC2`, three U32 stores). The copy builds its runtime pointer
array in reverse source-array order. Authored file/display order is therefore a
separate inspection contract, not a proved engine draw or random-selection order.

The same branch unconditionally copies both outfit pointers and the geared count:

| Source accessor/field | Read | Destination in NPC |
|---|---|---|
| `QDefaultOutfit`, `0x009C47C0..0x009C47D3` | NPC `+0x13C` | component `+0x11C` = NPC `+0x13C` (DOFT) |
| `QSleepOutfit`, `0x004B7470..0x004B7483` | NPC `+0x140` | component `+0x120` = NPC `+0x140` (SOFT) |
| `QGearedUpWeapons`, `0x005EA890..0x005EA8A3` | byte at NPC `+0x151` | component `+0x131` = NPC `+0x151` |

Zero outfit pointers and an empty source container clear the corresponding child
values. There is no local-outfit fallback in this branch. These copies do not prove
runtime equipment scoring, equip conflicts or game RNG; a labelled BMT seeded
preview remains its own tool policy.

### Use Stats: exact copied fields and limits

The branch `0x005EB15F..0x005EB2F7` tests index 1 and copies:

- Class (CNAM), stored level, Matches-PC-Level (`ACBS` flag `0x80`), calculation
  minimum/maximum, speed multiplier, signed stamina/magicka/health offsets.
- Both 18-byte skill arrays, via the copies at `0x005EB240..0x005EB278`, from
  NPC `+0xE0` and `+0xF2`. Their identity is independently tied to the DNAM loader
  `0x005E718C`, `NPC_DATA::operator=(NPC_DATA_PERSIST)` at `0x005E55A0`, and
  `GetActorValue`'s skill-index path at `0x005EE0CD..0x005EE11D`. The latter adds
  the offset array only when AutoCalc is false.
- AutoCalc: after copying Matches-PC-Level, `0x005EB27B..0x005EB2C8` sets
  `AutoCalc = MatchesPCLevel ? true : parent.IsAutoCalc()`. The TESNPC primary
  vtable at `0x013C15DC` has slots `+0xF0`/`+0xF4` pointing to
  `IsAutoCalc` (`0x005DE310`) and `SetAutoCalc` (`0x005DE360`), which read/write
  ACBS flag `0x10`.
- Bleedout-override flag `0x40000` and its stored U16 value, through
  `0x005EB2CA..0x005EB2F7`; accessors are `0x005EB680`/`0x005EB6A0` and
  `0x005EB6D0`/`0x005EB6F0`.

This branch does **not** copy DNAM's U16 health/magicka/stamina tail. Inherited
ACBS offsets and skill inputs must not be presented as computed runtime HMS.
The bounded read does not establish level scaling, auto-calculation formulas,
other template groups, LVLN spawn selection, default-NPC reconstruction, SSE
behavior or equivalence to the different SteamStub-encrypted retail image.
Product implementation and application acceptance remain separate from this read.

## 10. Original body-weight interpolation (2026-10-25) [READ]

The exact EXE and map are the section-9 inputs. This extends section 8's endpoint
read; it does not establish equivalence to the separately encrypted retail image
or to Skyrim Special Edition. The immediate application failure was original
Addvar, NPC `00013255`, whose weight 75 required five intermediate ARMA pairs.
That failure occurred before native speech playback, not in the audio decoder.

| Stage | Exact symbol-build read | Result |
|---|---|---|
| Pair order | `LoadBipedParts`, `0049D49B–0049D55C` | Primary `_0`, companion `_1`, including an authored path ending in `_1` |
| Actor weight | `0049D215–0049D23A`; constant `01383A60` | Divide by 100.0, then store normalized weight as float32 |
| Interpolation argument | `0049D610–0049D63A` | `CreateBody(_0, _1, float32(1 - normalizedWeight))` |
| Ownership | `CreateBody`, `00C89DF0`; `InterpGeometry`, `00C89E50` | Clone primary object and geometry data before mutation; retain primary geometry/material/skin state |
| Object pairing | `InterpObject`, `00C8A670` | Pair children by their ordinal slots, not geometry names |
| Unskinned positions | `00C89F90` | One ascending pass over primary positions and corresponding companion positions |
| Unpacked skin positions | `00C8A1A0`, especially `00C8A31D–00C8A38D` | Pair partition vertex maps in their stored order and write the primary position buffer in place |
| Packed branch | `00C8A160` | Returns success without applying this morph in this exact executable |

The unpacked calculation is `p = float32(float32(p * t) + float32(q * (1 - t)))`
per coordinate, with the companion factor also stored as float32. Vector helpers
`0043D790` and `0043D730` perform separate products and additions. At weight 75,
the factors are .25 and .75. These routines change positions; they do not blend
normals, tangents, UVs or skin weights.

The primary position is read from the same buffer that receives each result.
Consequently, a primary vertex repeated in subsequent partition maps is morphed
again, using the already changed position and that map entry's companion vertex.
Deduplicating indices or always reading an untouched primary copy changes the
observed engine operation. The skin routine uses the minimum partition count and
a 32-bit partition mask; the full-body caller supplies all bits. Application
validation must independently reject malformed or unrepresentable pairs rather
than infer additional engine behavior from those loop limits.

This is source-level engine evidence. The implementation candidate, synthetic
arithmetic/ownership cases, original Addvar preparation and actual rendered
playback are separate gates; no runtime acceptance is claimed by this section.

## 11. SSE static interior-weight interpolation (2026-11-14) [READ]

This is a bounded static read of the original installed
`E:\SteamLibrary\steamapps\common\Skyrim Special Edition\SkyrimSE.exe`,
37,910,440 bytes, SHA-256
`846efccf0c1374d71f892907f46549560f2fcb0a75cb87a3eed438baa0f1402f`.
Addresses below are virtual addresses in that exact x64 image. Routine roles
are inferred from the retained instructions; they are not recovered SSE symbols.

The retained evidence is under `TestOutput/sse-interior-weight-20261114/`:
`noanalysis-prepared-r3/inspection.txt` and `windows.json` contain the original
wrapper, geometry dispatch and partition arithmetic; the r4 `ghidra.stdout.log`
locates the direct caller and chained unwind entries; the r5 `ghidra.stdout.log`
contains the complete `140FEADA0..140FEAEA4` walk and
`140218E50..140219E12` caller. The latter span endpoints are exclusive.
Ghidra pseudocode remains provisional; the original-byte assembly is the basis
for the arithmetic and ownership conclusions.

| Stage | Exact SSE read | Result |
|---|---|---|
| Authored weight | `14021961A`; constant `141B5BDD0`, bytes `0A D7 23 3C` | Float32 multiply by `0.01f` on the ordinary authored-weight path |
| Primary factor | `14021993B..14021994F`; constant `141B5BE28`, bytes `00 00 80 3F` | Subtract normalized weight from `1.0f`, then pass that factor to `140FEA110` |
| Object ownership | `140FEA110`; geometry dispatch `140FEA1D0` | Clone the primary object before the walk; prepare its skin/partition state before interpolation |
| Object pairing | `140FEADA0..140FEAEA4` | Pair raw child slots by ordinal over the common child-count prefix; recurse without name matching or flattening to drawable shapes |
| Partition interpolation | `140FEA5D0..140FEA94D`, especially `140FEA810..140FEA85C` | Read both endpoint buffers, blend XYZ, and store into separate primary-initialized scratch storage |

The SSE weight calculation is `w = float32(rawWeight * 0.01f)`, followed by
`t = float32(1.0f - w)`. The partition routine computes its companion factor as
`u = float32(1.0f - t)`. Each output coordinate uses separate float32 products
and addition: `out = float32(float32(primary * t) + float32(companion * u))`.
The instructions are `MULSS`/`SUBSS` for factors and `MULPS`/`ADDPS` for the
partition arithmetic. Replacing the multiply with division by 100, using double
intermediates, or fusing the multiply/add changes the observed arithmetic.
The caller also has endpoint and runtime-override branches; this admission
concerns finite authored interior weights, not those additional runtime policies.

The partition loop uses the common partition-count prefix, a 32-bit mask
(`FFFFFFFF` at the geometry caller), and each primary vertex map in stored order.
Both position reads remain in the endpoint buffers while the three XYZ stores
target scratch storage. A repeated primary map index therefore receives the
last reached entry's blend from the original endpoints. It does **not** blend
again from the previous scratch result, unlike section 10's LE in-place
recurrence. The scratch copy retains primary bytes outside those XYZ stores;
the result is then published to the common primary partition buffers.

The implementation candidate admits matching static partition layouts and equal,
nonzero paired partition counts only. Equal counts are a representation safeguard
for one shared output position array, not an engine rule inferred from its
common-prefix loop. Dynamic geometry, incompatible descriptors/strides or maps,
and general animation remain outside this admission. This read establishes
neither GPU pixel agreement nor general export or rendering equivalence;
implementation tests, actual actor preparation, and rendered acceptance are
separate gates.

## 12. SSE frozen-input neutral playback (2026-11-15) [READ]

This extends the exact image identity in section 11 only to fresh, unsynchronized
neutral generator playback with frozen actor inputs. It does not model restored
control counters, queued transitions, external AI responses or gameplay state.
The existing 16-file source identity gate and selected sword/shield or male
dagger/empty-hand contexts remain required.

The original clock at `140BF61F0` rounds each scalar subtraction, addition,
multiplication and division to Float32. For unit speed, cropped length is
`float32(float32(duration - cropEnd) - cropStart)` and relative time is
`float32(float32(localTime - cropStart) + delta)`. The exact endpoint is retained;
a single update crossing one cycle wraps, while two or more cycles clamp with
fresh counters zero and maximum cycles two. A quotient outside signed Int32 is
not admitted. This differs from the existing TESV extended-intermediate clock;
changing that older profile would be a regression.

The clip constructor `140AE7560` clears control `+88` and runtime bytes `+104/+105`.
Activation `140AE7B20` creates a fresh control through `140BF5CA0`, passing maximum
cycles two; the latter zeros its counters. Mode-one dispatch at `140AEA1B0`
reaches that control's future-time function, and `140AE8210` writes the returned
time directly. Speed/start helpers `140AEA5C0/140AEA620` yield one/zero for the
admitted authored fields. The reset tail's zero/one-trigger branch only returns;
no reused-control counter reset is inferred.

The three exact selected graphs contain 365 distinct own/wildcard transition
records across the admitted contexts. Their special-event slots are disabled,
selected listeners are empty, and no transition has a negative event ID,
enabled interval or end-abut flag. Original state update `140AF2690`, listener
walk `140AF3EF0`, event dispatch `140AF7A40/140AF7A90` and transition filtering
`140AF56F0` bound this fresh preparation. The `IdleStop` startup notification is
not omitted: its one matching selected wildcard targets the current state 13,
with flags `0x0900`; `140AF5824` rejects it because self-transition bit `0x0200`
is absent. The direct update helper `140AF8CC0` returns false. Pending or restored
transition state and changed synchronized input variables remain outside scope.

The original idle leaf emits `PickNewIdle` two seconds before its
`9.133333206176758f` duration. In idle graph SHA-256
`e431ca25c7f781494a24baa11b5177e1d9a32c1754324e0f6e2896a27c98d3a9`,
clip `2:4000` points to trigger array `2:4320`, whose sole item at `2:4352`
has time `-2`, local event ID `2`, null payload, relative-end true, and
acyclic/annotation false. The graph's string table identifies event 2 as
`PickNewIdle`. None of the 365 selected transition records matches that event
(local IDs 410, 85 and 2 in the master, MT and idle graphs respectively).

SSE has its own synchronous-handler evidence. RTTI identifies
`PickNewIdleHandler` at vtable `141938358`; slot 1 is the complete
`1407CE130..1407CE14E` routine. It loads `Actor+F8`, calls only `1406F1280`
with a true byte, and returns true. That leaf, ending at `1406F12A1`, loads
process member `+10`, then sets byte `+455` if `+456` is zero, otherwise
clears `+456`. It makes no calls and accesses no clip control. Getter
`1406F12B0..1406F12C2` reads `+455`; callers at `14048E76E` and `140732D8F`
use that value to gate later work. These are process request flags, not
an immediate clock reset or a newly selected idle. Their eventual consumers
are not simulated. Field ownership is independently corroborated by
[CommonLibSSE-NG Actor](https://github.com/CharmedBaryon/CommonLibSSE-NG/blob/b93280e832f263dbef44e44cbe2936622a02f91a/include/RE/A/Actor.h),
[AIProcess](https://github.com/CharmedBaryon/CommonLibSSE-NG/blob/b93280e832f263dbef44e44cbe2936622a02f91a/include/RE/A/AIProcess.h)
and [HighProcessData](https://github.com/CharmedBaryon/CommonLibSSE-NG/blob/b93280e832f263dbef44e44cbe2936622a02f91a/include/RE/H/HighProcessData.h);
the latter leaves both flags unnamed. Those community declarations corroborate
the original instructions; they do not replace them or prove future AI behavior.

Clip vtable slot 6 points to `140AD2150`, exactly `RET 0`. The corresponding
machine slot `140AF2940` reads the event ID and forwards to the independently
inspected `140AF7A40` selected-transition dispatcher. This establishes the slot
role through its callee behavior; no upstream virtual caller is claimed from
this bounded read. Together with the complete selected-state gate, these facts
admit continuation past the event only while actor inputs and AI responses stay
frozen. The original SSE graph, both independently identified male/female idle
animations, clip/array addresses, duration and complete trigger tuple must all
match. Unknown or altered events retain their finite stop boundary. The earlier
pre-event acceptance remains valid; this extension does not borrow TESV's proof.

All active leaves retain their own clocks, including cropped body-adjustment
clips; no absolute-time modulo or implicit frame subdivision is introduced.
Rejected or canceled updates leave every clock and the published sample unchanged.

Original bytes and bounded assembly are retained in
`TestOutput/sse-idle-continuation-20261114/clock-native-r1.txt` through `r7.txt`,
`activation-and-event-leaves.txt` and `state-update-false-leaf.json`.
`selected-transition-fields.json` and `selected-machine-fields.json` bind the
selected records to actual graph hashes. `idle-trigger-source-witness.json`,
`pick-idle-handler-candidates.json`, `pick-idle-handler-leaf-window.txt` and
`pick-idle-flag-consumers.txt` retain the event extension's source and instruction
bindings. Embedded record layout references are
pinned to serde-hkx `3f53c0596dd916c964d7efe71fb514cc74430a51`; native instructions
independently establish the accessed event, destination, flag and stride fields.
The initial truncated activation pseudocode in r1 is excluded; r2's complete
original assembly replaces it. These are static instruction and source-data
findings, not observed game motion or pixel agreement. Compilation, owned-source
playback tests, native captures and independent animated-output fidelity remain
separate qualification gates.

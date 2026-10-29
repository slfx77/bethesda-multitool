# Fallout 3 identity: the New Vegas rules BMT applies to Fallout 3, read in Fallout3.exe

Date: 2026-10-28 (read and verified), 2026-10-29 (BMT package). Lane FO3-IDENTITY of the 2026-10-28 RE wave.

## Sources and labels

- Fallout 3: `Fallout3_PC.exe` 1.7.0.4, 16,855,040 bytes, SHA-256
  `C3F97C2255FA041A851C17CF372D69AAADD8694E2DC4230BA556001BBFBD2F3E`, plain x86 PE, base 0x400000. It is the
  `Fallout3.exe` of the Steam build `Sample/Builds/Fallout 3 (2026-2-15, Steam - Final)` byte for byte, and the image
  `tools/extract_fo3_condition_functions.py` is pinned to. Every FO3 address below is in this image.
- New Vegas: the decrypted FNV PC 1.4 runtime image (flat, base 0x400000). Every FNV address is in it.
- Masters: the Fallout 3 build's `Fallout3.esm` (the installed `Fallout 3 goty` master is the same file, SHA-256
  `d9fb0a33...0d06`) and the 2022 New Vegas Steam build's `FalloutNV.esm` (not the installed New Vegas master, a
  different file).
- An investigator read each routine, an independent verifier matched every routine by its own signature and re-read or
  emulated it, and a design review re-walked the command tables with its own reader. Labels: Read (traced at the
  address), Emulated (run under unicorn, with counts), Measured (counted over retail data), Inferred, Open. Claim ids
  C1 to C14 are the verifier's; D-1 to D-7 the designer's measurements.

## What Fallout 3 shares with New Vegas (verifier CONFIRMED)

| id | rule | FO3 | FNV | label |
|---|---|---|---|---|
| C1 | ImageSpaceEffectHDR::UpdateParams writes TimingData = (0, 0, clamp(15 dt, 0, 1), 0) and HDRParam = (0, 0, EyeAdaptSpeed, UpperLumClamp); the exponent is in ISHDRADAPT, k = speed^z, out = lrp(1 - k, AvgLum, Src0). The 42 ISHDR*/ISBPBLUR* programs are byte-identical between the two shader packages | 0xBBD210 (vtable 0x1017678 slot 7; SSE clamp 0xBBD2BB-0xBBD2DE) | 0xBAE560 (x87 clamp) | Read |
| C2 | dt is timer slot 1, the frame seconds, or 0.0 while a predicate holds | writer 0x9B0B30, callback 0x9B2320, predicate 0x8FB8B0 | 0x86A480, predicate 0x702360 | Read (the predicate's meaning Open) |
| C3 | ADAPT binds Src0 = this frame's last downsample level and AvgLum = the persistent target, which the output replaces; no target = LUMCLAMP copies the current luminance. A dt = 0 frame gives k = 1: adapted = current | 0xBBCE17-0xBBCFFF, target 0x1320550 | 0xBAE121-0xBAE249, target 0x12005A4 | Read |
| C4 | INI defaults fEyeAdaptSpeed:BlurShaderHDR 0.7, ...Interior 0.5 | 0x1104BA0, 0x1104C18 | 0xF40844, 0xF40A24 | Read |
| C5 | ImageSpaceEffectHDR::Render: the same call and push sequence (182 vs 182 events), callees paired one to one, the same vtable slots and pass constants | 0xBBC8E0 | 0xBADB90 | Read at the call level; callee bodies Inferred |
| C6 | SkyShaderProperty::GetRenderPasses: type 1 -> pass 0x2D2, 7 -> 0x23A, 5 -> 0x23B, 3 -> 0x23D/0x23E by a flag, 2 and 4 -> 0x239, else 0x23C; with the second flag clear type 0 adds 0x2D3, 3 adds 0x2D4, 4 adds 0x2D5 | vtable 0x1016040 slot 40 = 0xBA9230 | 0x10B8CE0 slot 40 = 0xBAE7B0 | Read (the accumulator's order and the type-to-object map read by neither party) |
| C7 | LIP ApplyToNode: q = float(-s) x 1/30f for s < 0, r = min(0.2f, q), a transition (r, 0, 1, 1, 1, 0), one 1/30 s keyframe a row, the tail; Scatter refuses more than 1,000,000 frames and multiplies modifiers 14/15/16 by the three fDialogueHead* settings; GetStartingDelay is the float product | ApplyToNode 0x62CFB0, Scatter 0x62D510, GetStartingDelay 0x7DE020 | 0x4D5930, 0x4D5570, 0x4D5A90 | Read; GetStartingDelay Emulated (0 differences over 200,000 leads) |
| C8 | actors start speech at x87 fld q, fadd fSpeechDelay, fmul 1000, fstp float, truncate (Actor, Character, Creature and PlayerCharacter, vtable +0x284); fSpeechDelay's exe default is 0.0 | 0x7F4FE0, site 0x7F55F7 | 0x8A20D0, site 0x8A29DA | Read (the x87 precision under D3D9 Open) |
| C9 | speech head settings fDialogueHead{Pitch,Roll,Yaw}Exaggeration:Audio default 2.0 each, read only by Scatter; GetModifierValuesAsRotation maps +FLT_MAX to 0, clamps modifiers 16/15/14 to [-pi/2, pi/2] in double and calls FromEulerAnglesXYZ with half angles -x/2, y/2, -z/2 | settings 0x10FFD48/54/60, 0x5EBC80, 0xC8A8F0 | 0x64A100, 0xA6E1F0 | Read; FromEuler Emulated (FO3 = FNV on 2,000 of 2,000) |
| C10 | DoLookAtIK composes the head rotation as P x S | 0x9E3DF0 (inline 0x9E3E46-0x9E3F5E) | 0xC66320 | Read; Emulated (2,000 of 2,000 bit-identical) |
| C11 | head target: the IK part list holds the BPTD slots with part flag 2, built AddHead and walked head first, so the first visited part with flag 0x20 wins: the HIGHEST slot carrying both. Default BPTD 0x1D | builder 0x58ED20, walk 0x7D4190-0x7D42F7, InitLookIK 0x9E49F0 | builder 0x5E5320 + AddHead 0x5AE3D0 | Read (which BPTD reaches the builder, and BPND +4 = part +0x60, Inferred) |

What follows (C3): a dt = 0 frame snaps the adapted luminance to the current one in BOTH games, so that mechanism cannot
explain a Fallout 3-only snap (the owner's 2026-08-10 report stays a GUI check, Open).

## PARTIAL claims: what holds and what does not

- C12 (rotation keys): Fallout 3's LINEAR chain is New Vegas's rule in operation order and constants. GenInterp
  0xCD25C0, Slerp 0xC8B380 (Blow's counter-warped nlerp, ATTEN 0.8227969, SLOPE 0.5854922, FastNormalize A 0x3F82BE63
  and F 0xBF0852F1, equal to FNV's), FillDerivedVals 0xCD23E0 (the chain flip when the dot is below 0, then the W clamp;
  `comiss 0, d; jbe` at 0xCD2470, so a zero or NaN dot never flips: read by the investigator, re-read by the stager with
  capstone), StoreSingleValue inline in NiBlendTransformInterpolator::Update 0xCED430 (vtable 0x1028D48 slot 35:
  s = ((xx + ww) + yy) + zz, L = float(sqrt(double s)), multiplied by 1/L). Fallout 3's SSE equals the binary32 model
  exactly: 289/289 and 217/217 samples on two LINEAR sets of 1hmattackspin.kf, 261/261 synthetic, normalize
  2,000/2,000 (Emulated). CONST is Inferred (the fill slot 0 is the same 0xCD23E0 and StoreSingleValue is shared).
  NOT a fact: FNV bit for bit. The FNV binary's x87 chain matches only at precision 24 (at 53 and 64 bits 271/289,
  198/217, 56/261, 1,791/2,000); both CRTs set 53-bit at startup (FO3 0xD7A9DE, FNV 0xED24B2); whether D3D9 drops it is
  Open. The TBC and Bez fills (0xCD2B10, 0xCD6110) and Squad 0xC8B580 are located, not emulated; Log, Exp and
  Intermediate are not located. NiTransformInterpolator::Update 0xCE8E60 (vtable 0x10285B4 slot 35) makes three direct
  calls, 0xCD15A0, 0xCD25C0 (the rotation GenInterp) and 0xCD0950, in that order (re-read by the stager); that the first
  and last are the position and float GenInterp is the investigator's reading.
- C13 (the script command table): Fallout 3's game array (file offset 0xD09D88, VA 0x110B388) holds 568 commands
  0x1000-0x1237 plus a sentinel, 237 with a condition callback. Over that prefix 0 name, 0 short-name, 0 reference-flag
  and 0 parameter-type differences against BMT's New Vegas table and the FNV 1.4 binary's 640-command array. Parameter
  counts: against BMT's New Vegas table (the X360 final's) five differ, EnableFastTravel 0x1111, AddPerk 0x1176,
  SetGlobalTimeMultiplier 0x1186, RemovePerk 0x11A8 and HasPerk 0x11C1, each one parameter in Fallout 3 and two in BMT;
  the FNV 1.4 binary adds IsLimbGone 0x118E (two) and gives EnableFastTravel three. Three condition callbacks exist in
  New Vegas only: 0x11A4 GetObjectiveCompleted, 0x11A5 GetObjectiveDisplayed and 0x11CE IsPlayerTagSkill. New Vegas
  adds 72 opcodes 0x1238-0x127F (BMT's X360-final table holds 56, to 0x126F).

## The console command array (D-4)

Fallout 3's console commands sit in a second 0x28-byte array at file offset 0xD0F670 (VA 0x1110C70): 204 rows 0x0100-0x01CB plus a
terminal row 0x01CC named " " with zero storage at +0x0C..+0x24, no condition callback, raw parameter types
{0, 1, 2, 4, 5, 6, 8, 14, 27}. Against BMT's New Vegas table: 0x0100-0x0137 are identical (56 of 56); Fallout 3 0x0138
is SetCameraFOV ("FOV", two optional floats), which New Vegas moved to game opcode 0x1246; Fallout 3's 0x0139..0x01CB
are New Vegas's 0x0138..0x01CA in name, short name, reference flag and parameters (147 of 147; at the same opcode 0 of
147). Read twice: by the designer (with the extractor's validated row reader) and by the design review (its own PE
mapper and row reader). That the engine's console compiler reads this array is Inferred from its structure. The
generator re-checks every one of these facts at each regeneration.

## Retail measurements

- D-1: Fallout3.esm's 48 IMGS hold EyeAdaptSpeed 0.0 (TranquilityLaneImageSpace 00024BE8) to 1.0 (CaveInteriorIM01
  00036FBF, GrantTest 0001D52C); FalloutNV.esm's 67 hold 0.0 to 8.0 (UltraLuxeKitchen 0011DD83 8.0, UltraLuxeCasino
  0011C7E5 5.0, AtomicWranglerImageSpace 0011D1DD 2.0).
- D-2: DefaultImageSpaceInterior 0x160 (152-byte DNAM) and DefaultImageSpaceExterior 0x161 (132-byte DNAM) are
  byte-identical in the two masters. The exterior tint is 154/255, 137/255 and 99/255 exactly.
- D-3: both masters override fSpeechDelay to 0.17f.
- D-5: at d = 0.17f the float32 form trunc(float32(float32(q + d) x 1000f)) and the x87 form
  trunc(float32(((double)q + (double)d) x 1000.0)) agree on every lead 0..37 (the corpus's signed starting frames run
  -37..23): q + d needs at most 28 significant bits and the product at most 38, so the x87 form is exact at 53 and 64
  bits. They first differ at lead 960 (32,169 against 32,170 ms; also 966 and 975 below 1,000). At d = 0 they agree on
  all 200,000 leads.
- D-6 and the design review: no SCPT, and no embedded SCTX of INFO, QUST, PACK, TERM or PERK, in Fallout3.esm or its
  five DLC masters names a console command whose opcode moves or an FNV-only command. FalloutNV.esm names one
  (ResetAllTerminals 0011EB48, no SCDA site).
- C13 sites (the verifier's raw walk): every Fallout 3 SCDA site of a differing command stores one parameter;
  FalloutNV.esm stores EnableFastTravel with 2 parameters at 4 sites and 3 at 6, and AddPerk with 2 at 1; Fallout 3 SCDA
  holds 0 candidate sites of an FNV-only opcode, New Vegas 914. Fallout3.esm's 51,250 CTDA never use 0x01A4, 0x01A5 or
  0x01CE; FalloutNV.esm's 67,498 use the first 1,050 times and the second 792 times.
- D-7: Direct3DCreate9 is not in Fallout3_PC.exe's import table (d3d9.dll is imported for D3DPERF_SetOptions only; the
  name is resolved at run time).

## What BMT does

- HDR (R1): Fallout 3 stays on `GpuTonemapMode.EngineFo3Fnv` with New Vegas's ADAPT easing (`AdaptFactor =
  speed^clamp(15 dt, 0, 1)`), the family defaults (Fallout 3's own records, D-2) and the same render sequence. Stated:
  BMT clamps the speed to [0.01, 0.999] and the shader saturates k, where the engine passes the speed unclamped and lrp
  extrapolates (FO3 CaveInteriorIM01 and GrantTest 1.0, TranquilityLane 0.0; New Vegas's 8.0, 5.0 and 2.0 interiors);
  BMT never zeroes dt for the engine's predicate.
- Sky (R2): Fallout 3 stays on the staged New Vegas route; the pass ids are read identical, their order is New Vegas's
  reading (Inferred for Fallout 3).
- Scripts (R3): `ScriptFunctionTables.For(Fallout3)` takes `Fallout3ScriptFunctionTable` (772 rows, generated); the
  CTDA map stays `Fallout3ConditionFunctionTable`. SCPT, TERM, INFO and PACK scripts of a Fallout 3 record decode with
  it (the inline INFO and PACK result scripts and every inline byte-order walk take the record's game since this
  package); FNV-only opcodes decode as unknown; the five commands New Vegas gave a second parameter declare one;
  console opcodes from 0x0138 take Fallout 3's names. Stated limitations: the ESM source-coverage diagnostic
  (EsmScriptSourceCoverageAnalyzer, no game in scope) and runtime script blocks (New Vegas dumps) keep the New Vegas
  table, and ScriptComparer's name map stays New Vegas's (names only; every Fallout 3 name is in it). That no retail
  Fallout 3 decompile changes is Inferred, not measured: it is derived from C13's site scan (no FNV-only opcode site in
  Fallout 3 SCDA, every site of a differing command storing one parameter) and from D-6's SCTX name scans; no scan
  looked for console opcodes 0x0138-0x01CC in SCDA, so a block whose bytecode uses one without its source naming it is
  not covered. Fallout3ScriptCommandTableRetailTests.Fallout3Masters_DecompileIdenticallyUnderEitherTable (SCPT, INFO,
  PACK and TERM, the six masters) measures it once it has run.
- LIP (R4): Fallout 3's flags-1 grids keep `LipSpeechSchedule.Create`; its float32 millisecond product equals the
  engine at precision 24 and, at 0.17f, at 53 and 64 bits on every retail lead. Stated: BMT's 64 MiB expanded bound
  admits fewer frames (about 508,000) than the engine's 1,000,000.
- Animation (R5): the RE-17 LINEAR/CONST rule BMT applies to 20.2.0.7 rotation keys is Fallout 3's own at key times;
  between keys Shared's sampler computes in double (not Fallout 3's binary32 chain bit for bit).
- Head motion (R6): Fallout 3 has New Vegas's head path end to end (C7, C9, C10, C11), but BMT keeps it facial-only;
  the Fallout 3 route and the slot-order correction (C11: the highest slot, where BMT's New Vegas route takes the
  lowest; equal on vanilla, whose BPTD 0x1D has only Head with flags 0x22) are requests to the foundation.

## Open

- O-1 the shader accumulator's order of the sky pass ids and the type-to-object map (C6).
- O-2 the HDR Render callee bodies (C5) and the setters of the ADAPT reset flag 0x132054D (FNV 0x12005A1, C14).
- O-3 what 0x8FB8B0 (FNV 0x702360) means (C2): its object [0x1239CA4] is created in 0x907750 beside an XInputGetState
  call; 41 callers.
- O-4 the x87 precision under D3D9 (C8, C12): it moves no retail speech start (D-5) and only last bits of New Vegas's
  rotations.
- O-5 Fallout 3's TBC and Bez rotation fills, Squad, Log, Exp and Intermediate (C12); GenInterp past the last key.
- O-6 where hdr[0] comes from (the IMGS value as stored, or substituted): the gate of the owner call on BMT's speed
  clamp.
- O-7 the owner's Fallout 3 snapping report (a GUI check at HEAD, Fallout 3 and New Vegas, the same camera turn).
- Outside this lane: BMT's New Vegas command table is the X360 final's; the PC 1.4 binary differs (EnableFastTravel
  three parameters, IsLimbGone two; 206 console rows, 640 game commands).

## Evidence

TestOutput/re-wave-20261028/FO3-IDENTITY: re/REPORT.txt (investigator), verify/VERDICT.md (verifier), design/DESIGN.md
and its measurements, review/design/REVIEW.md and findings.json (design review, with d4check.py), and the package's
PACKAGE.md and stage/ re-checks (capstone re-reads, the generated table's cross-check against BMT's New Vegas table).

# Oblivion grass (TESObjectLAND area parameters, CreateGrass, AddGrass, GRASS2020)

2026-10-28. Read and emulated by an investigator, then checked claim by claim by an independent verifier whose unicorn
rig ran Oblivion.exe's own grass code over Oblivion.esm's LAND: of 19 claims 14 CONFIRMED and 5 PARTIAL (C7, C12, C14,
C17, C19), none REFUTED, with four binding corrections (K1 to K4). A design and a design review followed; the staged
package's Python mirror of the C# reproduces the executable's instance lists on the three pinned Tamriel cells, all
10,592 rows bit for bit. Claim ids below are the verifier's (C-n, K-n); X-n are reads the verifier did not score.
Evidence: TestOutput/re-wave-20261028/OB-GRASS/ (re/REPORT.txt, verify/VERDICT.md, design/DESIGN.md, review/design/,
package/evidence/).

Build read: the Steam Oblivion.exe 1.2.0416 (2022-6-18 build, image base 0x00400000, SHA-256 a8f313845c15...). Shader:
Data/Shaders/shaderpackage019.sdp, GRASS2020.vso at file offset 0x47B54 (listing:
tools/GhidraProject/oblivion_grass_shaderpackage019_disassembled.txt). Master: Oblivion.esm SHA-256 a26e21ea8c3041f8...
(the installed copy and the build's are the same file).

Labels: Read (an address or byte traced), Emulated (run, with counts), Measured (counted over data), Inferred
(consistent, not traced), Assumed (a choice), Open (unresolved).

## 1. The settings

The image holds the [Grass] values (C1, CONFIRMED): iMaxGrassTypesPerTexure 2 (0x00B08B5C), iGrassDensityEvalSize 2
(0x00B08B64; any value but 1, 2, 4 and 8 is forced to 2 at 0x004C06CD..0x004C06EB), fTexturePctThreshold 0x3E99999A =
0.3 (0x00B08B6C; its only reader is 0x004C0689, clamped below 0 to 0 and above 1 to the qword 0.9 at 0x00A45EB8),
fGrassStartFadeDistance 2000 (0x00B09B10), fGrassEndDistance 3000 (0x00B09B18), iMinGrassSize 80 (0x00B09B20). No
fGrassFadeRange exists, and Oblivion_default.ini has no fTexturePctThreshold (that 0.3 survives at run time is Inferred:
a user INI could set it).

## 2. Area parameters (0x004C0640, once per LAND at attach)

Per quadrant the eval cells are centered at quadrant columns and rows 2, 6, 10 and 14 (x outer, then y). Each cell's
list (C2, C3, CONFIRMED):

1. The base texture first. Its weight at a vertex is 1 - f32(the sum of the eight layer opacities) (0x004BF160).
2. Then each layer slot whose texture resolved and one of whose nine vertices around the center has an opacity above
   (double)0.1f (the qword 0x00A2FC80), its weight that opacity.
3. Each texture walks its GNAM grasses in record order: a GNAM that names no GRAS with DATA is skipped and not counted
   (Inferred from TESLandTexture::InitItem; none in Oblivion.esm); the loop stops when more than iMaxGrassTypesPerTexure
   were taken (`jg` at 0x004C079F and 0x004C0C04, so three) or at 16 parameters.
4. A parameter's 3 x 3 grid holds the GRAS DATA density / 100 where the vertex's weight exceeds the threshold
   (0x004C08C6), else 0. The grid is cleared when the mean of its nine values, summed in float, is below the threshold
   (0x004C0A96..0x004C0AE0, layers 0x004C0F43). A cleared parameter is still appended: it counts.

Consequence (Emulated, exact float arithmetic): nine 0.3f summed in float are 2.6999998, whose mean 0.29999998 is below
f32(0.3), so a GRAS of density 30 never grows either. 39 of Oblivion.esm's 108 GRAS have density 30 or less (35 below
30, 4 at 30; Measured), and none of them grows anywhere. On Tamriel (0, 0) the parameter lists hold 43 parameters of the
density-30 GRAS, all cleared, and the executable's own list there places none of them (Emulated in the verifier's rig).

## 3. CreateGrass (0x004EA8A0, per eval cell and parameter)

Count and density (C4): count = FISTP(512 / posRange) under control word | 0xC00 (truncation), & 0xFFFF (a quotient
FISTP cannot store gives the integer indefinite, whose low 16 bits are 0). When minCount = 512 idiv iMinGrassSize = 6 is
smaller, every density of the parameter is divided IN PLACE by f32(6 / count), which RAISES it, and the count becomes 6:
a second build of the same cell places more (density creep; the binary: 3,484 / 3,978 / 3,467 against 3,396 / 3,793 /
3,403).

Candidates (C5, C8, C9): (c0 outer, c1 inner), g = f32(c x f32(3 / count)), index = FISTP(g) under the ambient control
word (round to nearest even: Inferred; every position reproduces under it), f = f32(g - index), which may be negative.
d00 is the grid at 3 b1 + b0; the next column only when fx > 0.01 (the qword 0x00A3D8E8), the diagonal only when both
fractions exceed 0.01, the next row only when fy > 0.01, an index of 2 using itself;
density = f32((fx dXY + (1 - fx) dY) fy + (dX fx + d00 (1 - fx)) (1 - fy)). chance = trunc(density x 32768): 0 skips
with no draw, else a draw at least the chance rejects. x = f32(u x posRange + f32(origin + c0 x spacing)) and y likewise
(product in double), u = f32(2r / 32767 - 1) from ONE draw, origin = the center vertex (0x004C0530) - 256, spacing =
f32(512 / count); x and y floored (`__ftol2` then -1 on a negative remainder).

The stream (C6, CONFIRMED; C7 PARTIAL): MSVC rand (state x 214013 + 2531011, then >> 16 & 0x7FFF) on the per-thread
data, seeded with the time on first use, and reseeded by AddGrass for every placed instance.

Terrain (C10, C11, C13; K1, K2): the height is TES's (0x00440590 writes -2048 first, then 0x004C5B50 -> 0x004C3030 ->
0x004C44C0): the plane of 0x004C3030's triangle. That query (Read at 0x004C3030..0x004C34A8):

- bounds inclusive: from the cell origin to f32(origin + 4096); x = origin + 4096 is in (quadrant 1, square 15,
  fx 128), 4096.5 is out (K2);
- a LATTICE LINE goes to the PREVIOUS quadrant and square: index = trunc(v / size), less one when trunc(v) is a
  non-zero multiple of the size (quadrant 2048 mask 0x7FF, square 128 mask 0x7F). Local 768 is square 5 with fx 128 and
  768.4375 square 5 with fx 128.4375 (K1);
- even square (col + row even): SW-NE diagonal, apex v01 when fx <= fy else v10; odd: SE-NW, apex v00 when fx + fy <=
  128 (the sum unrounded) else v11. The strip at 0x00B08BA8 holds the same 512 triangles;
- the key vertex: when the truncated world x and y are both multiples of 128, the lattice vertex
  (trunc(ly) / 128) x 17 + trunc(lx) / 128 over the quadrant-local values (K4: the triangle's NE-side corner);
  otherwise the nearest of (apex, diag0, diag1) by f32(sqrt(f32(dx^2 + dy^2))), strict < (the distance form read at
  0x004C3446..0x004C3471).

A position outside the asking cell's land asks TES, which answers from the cell under (int)x >> 12, (int)y >> 12 (the
west or south neighbor). Then, in order: the water gate (the six cases of the jump table at 0x004EB0C4) on the plane
height; z = floor(height) (0x004EADD5..0x004EAE05); the normal = the key vertex's stored VNML ALWAYS (C12: the
interpolating branch at 0x004C3666 is never reached, 0 of 10,965 queries); with fit to slope (GRAS flags bit 2) and no
vertex lighting (bit 0) it becomes normalize3(2n); the slope gate cos(maxSlope) <= n.z <= cos(minSlope), each bound
f32(cos(f32(byte x 0.01745329238474369))) (0x004EA8DB..0x004EA93C, gate 0x004EAEE5..0x004EAF0B).

Packing and color (C14, PARTIAL; the confirmed part): min(f32(n x 0.5 + 0.5), 0.97) is added to the floored x, y and z
(0x004EAF11..0x004EAFA4). The dimmer is f32(0.31 R + 0.37 G + 0.32 B) of the key vertex's VCLR on the own land
(0x004C4B70 -> 0x004C2000), else of TES's color 0x004407A0 -> 0x004C4790 at the PACKED position, which takes
0x004C3030's triangle (K1) with fractions f32(f32(fmod(world, 128)) x 0.0078125), negative for negative coordinates.

## 4. AddGrass (0x007C4F50)

C15, CONFIRMED: per instance srand((int)floor(x) << 16 | (int)floor(y) & 0xFFFF) over the packed position (0x007C2990);
r1 gives t = f32(r1 / 65534 - 1) and v = f32((cr x 0.5 x t + (1 - cr)) x dimmer), 0.99 when at least 1, 0 below 0; r2
gives u = f32((r2 / 32767) x 2 - 1); W = f32(floor(f32(hr x u x 100)) + v). The instance record is (x, y, z, W)
(0x00812510).

## 5. GRASS2020.vso (C16, CONFIRMED; C17 PARTIAL)

- normal = 2 (frac(xyz) - 0.5); color = frac(W) x vertex color x saturate(N.L) x DiffuseColor x AddlParams.x;
- yaw: c = 2 (frac((x + y) x c3.w) - 0.5), s = +sqrt(1 - c^2), about Z (local x to (c vx - s vy, s vx + c vy)). c3.w is
  the float bits 0x3D70F0F1 = f32(1/17) (Read in the .sdp bytes at GRASS2020 + 532); the listing prints it 0.0588235,
  whose own float 0x3D70F0E9 is a near miss (Measured here: c 0.41174698 against 0.41176605 at P (100.5, 200.5));
- scale 1 + 0.01 W x ScaleMask (c2); the translation is the packed position itself;
- input frame: the shader reads the record from c20 (InstanceData). C15 covers the record handed to 0x00812510 and C16
  the shader over c20; the upload between them is unread (0x007C4B50, the geometry chunk, and 0x008126D0 were stubbed
  in the rig), so that c20 carries the record unchanged, in absolute world x and y, is Inferred (SA-13). The decoded
  normal frac(P) is the same under any integer rebase; the yaw is not (an offset K with K mod 17 != 0 turns every
  blade: 4096 = 240 x 17 + 16, so even a rebase by whole cells would);
- fade: c5 = (0, 0, 2000, 1000), filled by the CPU (0x004EBDA0 -> 0x007C2960 -> 0x00B43330, copied to c5 by
  0x007E8E10); d = rcp(rsq(dp4(clip, clip))), the four-component clip length; oT5.w = saturate((d - c5.x) / c5.y) x
  (1 - saturate((d - c5.z) / c5.w)). d is about sqrt(2) x depth at screen center. The factor 1 of rcp(0) for d > 0 is
  Inferred from vs_2_0 semantics.

The nrm/crs frame exists only in GRASS2022, 2023, 2026, 2027, 2030, 2031, 2034, 2035, 2037, 2039, 2041 and 2043; which
GRAS flag selects such a permutation is Open.

## 6. What BMT implements

Tes4GrassRandom (the stream), Tes4GrassLand (the LAND as 0x004C7090 loads it, the triangle, plane and color queries),
Tes4GrassPlacementRules (sections 2 to 4, pure functions), Tes4GrassPlacementBuilder (the placements: the yaw and scale
composed on the CPU from section 5's rules, the record in the world matrix's w-lanes: M14..M34 the decoded normal,
M44 frac(W)), GrassPlacementBuilder.Build's Oblivion dispatch, WorldRenderCache.ExteriorCellsByGrid (the neighbor
LAND), GrassInstancePayload (the renderer's billboard and animated matrices keep the record),
reference_grass_oblivion.vert.hlsl (the record, the dimmer, d).

GrassInstancePayload.CarryFrom is not gated on the game: the renderer applies it to every billboard, rigid-node and
physics-lite matrix it derives from a placement. An affine placement is unchanged by it (its lanes are (0, 0, 0, 1),
which every such derived matrix also yields). FO3/FNV grass also carries a w-lane record
(GrassPlacementBuilder.ComposeFnvWorldMatrix: min(N, 0.94) in M14..M34, the baked light in M44) that
reference_grass_fnv.vert.hlsl reads as world[3], so FO3/FNV grass that is physics-lite or rigid-node animated
(ApplyPhysicsLiteSway and ApplyRigidNodeAnimation run on instanced copies too), or billboarded on the per-draw route,
now reads its own record where it read a rotated normal and M44 + t.N (or (0, 0, 0, 1)) before: the same lane
corruption, repaired. Whether any FO3/FNV GRAS model carries physics-lite or rigid-node animation is not measured.

Stated approximations:

- SA-1. Each cell's stream starts at 0x12345678 (the verified rig's state); retail continues a time-seeded stream in a
  camera-driven order (C7). Only the draws before a cell's first placing parameter depend on it.
- SA-2. Every eval cell is built once: no camera gates (C18) and no creep across rebuilds.
- SA-3. 53-bit intermediates (control word 0x027F, the rig's). Under a 24-bit word dimmer and W bits change, never a
  position (634 / 596 / 1,364 dimmers on the three cells).
- SA-4. The density index rounds to nearest even (Inferred).
- SA-5. A candidate on a cell BMT holds no terrain for, or with no neighbor index, is dropped and counted; the engine
  stands it at -2048 with normal (0, 0, 1). 0 on the pinned cells.
- SA-6. d drops the engine's near-plane term (z_c about w - n, n unread), and its x and y follow the viewer's field of
  view and aspect.
- SA-7. The water height is BMT's route (WorldWaterCatalog.ResolveGrassWaterHeight's Oblivion arm). 0x004CACE0 is read
  by the investigator alone as XCLW when CELL DATA bit 1 is set, else -FLT_MAX (X2); BMT passes none for a dry cell, so
  the six below-water GRAS (types 2 and 3) grow on dry land in BMT. The gate subtracts the amount in float, the engine
  in the x87's precision; they differ only when water - amount is not a float.
- SA-8. ScaleMask (1, 1, 1) with the uniform-scale flag, else (0, 0, 1) (the c2 fill is unread).
- SA-9. With fit to slope the up axis is the decoded normal UNNORMALIZED, as GRASS2022 uses it (designer-read, not
  verified: about 6% shorter on flat ground), and the in-plane axes are BMT's tangent frame about it turned by the yaw
  (GRASS2022's own tangent build is not decoded). 89 of 108 GRAS set bit 2 (88 without bit 0).
- SA-10. BMT's wind, AddlParams.x = 1, per-pixel fog, the horizontal hard cull at 3000 and the lighting-off arm.
- SA-11. The CPU yaw is exact float; the GPU's rsq and rcp are not reproduced.
- SA-12. The LAND loader rules (X1, the investigator's read of 0x004C7090): z = round(the VHGT sum) x 8 (0 of 30,789
  retail VHGT offsets are non-integral, so BMT's heights are the engine's), VNML / 127 normalized, VCLR / 255 (white
  without), an ATXT index clamped to 7, an opacity above 1 divided by 100 (18 of 17,091,897 retail entries), 0 or less
  stored as 0. A cell drawing CreateLandscape's plane is read as that land: normals (0, 0, 1), its VCLR and layers kept
  (Inferred; no Tamriel LAND lacks VHGT).
- SA-13. The yaw (and the translation) take the AddGrass record unchanged as GRASS2020's c20, in absolute world x and y
  (Inferred: C15 reads the record handed to 0x00812510 and C16 the shader over c20; the upload path from one to the
  other is unread, O-10). Only the yaw depends on it: an offset K with K mod 17 != 0 would turn every blade, while the
  normal decode frac(P) survives any integer rebase.

Open: O-1 the thread running grass and the other rand callers; O-2 0x004CACE0 (a bounded verifier pass would settle it
and remove SA-7); O-3 grass on remap-culled quadrants (0x004C5640 builds the parameters before the cull, designer-read);
O-4 the nrm-permutation flag, GRASS2022's tangent build and the ScaleMask fill; O-5 the ambient FPU control word (D3D9
FPU_PRESERVE); O-6 0x00B36090 and 0x004EBDA0's seventh argument; O-7 the engine's near distance; O-8 TES4 grass wind;
O-9 the threshold-0 near miss: the implemented rule gives 7,717 / 9,694 / 6,958 instances and 29 / 20 / 36 all-zero
parameters on the three cells, the verifier's rig reported 7,717 / 9,686 / 6,981 and 29 / 26 / 36 (the 0.3 lists agree
exactly, so the gap lies in a threshold-0 path or the two rigs' LAND builders); O-10 the upload path from the
AddGrass record (0x00812510) to GRASS2020's c20 (0x007C4B50 and 0x008126D0 were stubbed in the rig), which SA-13 infers
to be a plain copy in world coordinates.

## 7. Pins

Tes4GrassPlacementRetailTests (Bucket B), Tamriel at water 0.0, S0 0x12345678, every eval cell built:

| cell | instances | params | all-zero | rand calls | slope rejected | outside own land | SHA-256 (x, y, z, W, dimmer) |
|---|---|---|---|---|---|---|---|
| (0, 0) | 3,396 | 505 | 351 | 17,826 | 160 | 84 | 865043a86da703f8... |
| (16, -17) | 3,793 | 543 | 392 | 19,929 | 213 | 66 | eb937841bb8852a4... |
| (-41, -7) | 3,403 | 549 | 362 | 17,372 | 0 | 70 | 8d8aa08e761aa9c7... |

The digest is over the executable's own lists (the verifier's emulation); the investigator's model misses row 1169 of
(-41, -7), which only the K1 lattice rule gives (dimmer 0.8228401, W -10.498637). Tes4GrassPlacementRulesTests pins each
rule on synthetic LAND with its near miss.

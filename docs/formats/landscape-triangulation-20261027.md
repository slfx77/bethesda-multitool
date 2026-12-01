# Land triangulation (TESObjectLAND): Fallout 3, New Vegas, Skyrim, Oblivion

2026-10-27. Read and emulated by two investigators, then checked claim by claim by an independent verifier: of 19
evidence claims 13 CONFIRMED and 6 PARTIAL, of 24 integration claims 20 CONFIRMED, 3 PARTIAL and 1 UNVERIFIED, none
REFUTED; the verifier added 7 claims (V-1 to V-7), each with its evidence label and no verdict. The design added
Skyrim's grass normal (d01, Read) and a re-decode of Oblivion's strip (d02, Measured); the design review re-read d01 and
emulated CreateGrass's call sequence (it holds off the 128-unit lattice, with the exception in section 2) and
re-measured d02. Claim ids below are the verifier's (ev-N evidence, int-N integration, V-N added). Package and receipts:
TestOutput/terrain-checkerboard-20261026/ (re-evidence/, integration/, verify/VERDICT.txt, DESIGN.md, design-evidence/,
review/design/, staging/).

Builds read: Skyrim LE (the TESV.map image, FileVersion 1.1.21.0, COFF 2013-07-17, and the shipped 1.9.32 runtime),
Skyrim SE (its list builder only), Oblivion PC 1.2.0416, Fallout 3 PC 2021, New Vegas PC 1.4 (runtime rebuild) and New
Vegas X360 2010-8-22 MemDebug (PDB names).

## 1. The drawn mesh

A LAND draws as four quadrants of 17 x 17 vertices, vertex n = 17 row + col, row 0 the south edge, col 0 the west edge.
Square (c, r) of a quadrant has corners v00 = 17r + c, v10 = v00 + 1, v01 = v00 + 17, v11 = v00 + 18. It is drawn with
the v00-v11 diagonal (south-west to north-east) when c + r is even and the v10-v01 diagonal when odd, every triangle
counterclockwise from +Z (ev-5, CONFIRMED, Read and Emulated).

- Skyrim builds the 512-triangle list once (InitSDM 0x0050F1A6..0x0050F49B in the TESV.map image, parity
  0x0050F20E..0x0050F21E) and CreateGeometry copies it into every quadrant's NiTriShapeData (0x00508D9F..0x00508DAE).
  The shipped 1.9.32 builds the same 1,536 indices byte for byte (ev-1, CONFIRMED). Skyrim SE's builder makes the same
  list (0x1402B3F03); that SE's drawn shapes take it is not traced (ev-4, PARTIAL).
- Oblivion stores a 1,021-index strip at 0x00B08BA8 (file offset 0x7077A8 in 1.2.0416) that MakeLandTriStrips 0x004BFF00
  copies into every quadrant: 512 drawn triangles, 507 degenerate, all 512 counterclockwise with strip parity (without
  the odd swap 273) (ev-2, CONFIRMED). Fallout 3 (0x01108990) and New Vegas (0x0118AE90) copy the same bytes; New Vegas
  X360 holds them big-endian (pTriStripListBLOCK 0x8322B1B0) (ev-3, CONFIRMED).

One list or strip serves every quadrant, and a quadrant (16 squares) and a cell (32) are even, so the parity is the same
counted per quadrant, per cell or over the world, and the pattern is seamless across cells.

Controls, each scored on 256 squares: the opposite parity 0; the fixed SE-NW and SW-NE diagonals and the column and row
stripes 128; a parity flip on quadrants 1 and 2 would score 0 there and the emulation scores 256 on all four quadrants.
Reading the vertex grid reflected or transposed changes nothing (V-4: Inferred, checked by the per-quadrant scores).

## 2. The height query and Skyrim's grass

GetCoordData picks the drawn triangle and the height is that triangle's plane: emulated in the Skyrim map image (18,426
of 18,426 discriminating samples), the Skyrim 1.9.32 runtime (6,144), Oblivion (6,126), Fallout 3 (6,141) and New Vegas
(6,135), read in New Vegas X360; the opposite parity scores 0, the fixed diagonals about half, bilinear interpolation 0
(ev-6, CONFIRMED). A v00-v11 square takes v01 when fy >= fx, else v10; a v10-v01 square takes v00 when fx + fy <= 128,
else v11, the same choices as BMT's `TerrainSurfaceTopology.TrySampleTriangle`. In Skyrim the query serves grass, COC
placement, footsteps and TES::GetLandHeight (ev-7, CONFIRMED, read in the TESV.map image).

GetCoordData truncates the coordinate and, when it is a non-zero multiple of 128 (2,048 for the quadrant), drops the
index by one: an interior grid line and the one-unit band after it belong to the square before (ev-15, CONFIRMED in five
builds). Heights agree on the line itself, where both squares hold the shared edge; inside the band the engine
extrapolates the previous square's plane by at most one unit, and the face normal can differ on the line and in the
band.

Skyrim's grass, read in the TESV.map image (the shipped 1.9.32's grass path is not read; Inferred to match). CreateGrass
(0x0048E970) calls GetCoordData (flags 5, 0x0048ED4B) and then GetLandData (0x0050D0E0, at 0x0048ED7A). The height is
the chosen triangle's plane (ev-7). GetLandData returns two normals: the first a stored vertex normal
(TESObjectLAND::GetNormal; its weights are fmodf of a vertex position and so 0: it is not an interpolation), the second
the triangle's unit face normal (NiPoint3::UnitCross of two edge vectors, 0x0050D823..0x0050D8CE). CreateGrass copies
the second over the first (0x0048EF35..0x0048EF42) and passes the blade when cos(maxSlope) <= n.z <= cos(minSlope)
(0x0048EF47..0x0048EF69); fit to slope copies the same normal (0x0048F14D..0x0048F166; the rotation built from it is
unread). Read by the designer (d01) and checked by the design review with its own listings and an emulation of the exact
call sequence on two synthetic LANDs: off the lattice the gate's normal is the up-facing checkerboard face normal on
4,096 of 4,096 samples (it equals the fixed-diagonal normal on only 2,054 of them, the opposite phase's on 11, a stored
vertex normal on none). All 27 Skyrim.esm GRAS set fit to slope (flags 0x06).

Exception, Read and Emulated in the TESV.map image, in play Open: GetLandData has a vertex branch
(0x0050D39B..0x0050D3D7) that returns the stored vertex normal in BOTH outputs and skips the face normal. Its test
compares a local that the no-op default constructor leaves uninitialized (0x0050D358) with the vertex position; in
CreateGrass's call sequence that local is the stack slot GetCoordData writes only off the lattice (0x0050B91D), so for a
candidate whose truncated world X and Y are both multiples of 128 the gate takes the vertex normal or the face normal
depending on stack bytes an earlier call left (emulated on the 8 exact-vertex queries: zero stale bytes gave the vertex
normal, non-zero ones the face normal). The map image looks unoptimized (trivial constructors called out of line), so
the shipped build may differ here. Under the binary16 block quantization the share of such candidates grows with the
distance from the 12-cell block origin: about 2% over a block (Inferred), 780 of 24,046 modeled placements (3.2%) in the
nine Falkreath cells of SkyrimGrassCheckerboardRetailTests (staging/s04, a model of BMT's scatter, not the engine).

Grid lines: TrySampleTriangle gives an interior grid line and the band after it to the square after the line unless its
caller asks for GetCoordData's square (TerrainGridLineOwner.PreviousSquare). Skyrim's grass asks since `10c508b2f`
(SK-GRASS-GRIDLINE), so there its slope gate and fit to slope read the previous square's face normal, as CreateGrass
does, and in the band a blade stands on that square's plane, extrapolated; until then it took the next square's (SA-3,
which now covers the walk and the Fallout 3 and New Vegas grass). The height agrees on the line. Skyrim's binary16 grass
positions
sit on grid lines often: a quarter of the values on an axis where they step by 32 units, about 14% an axis over a
12-cell block (Inferred). In the same nine cells a model of BMT's scatter (staging/s09, an estimate, not the engine)
puts 8,077 of its 24,046 placements (33.6%) on an interior grid line and none inside the band (the positions there are
whole units); 5,951 of them (24.7% of all) take a face normal other than GetCoordData's (p50 3.6, p99 34 degrees apart),
and 256 of its 25,442 candidates pass the slope gate under one rule only (131 BMT's, 125 the engine's). New Vegas's
floored integer positions sit on a line about 1 in 128 an axis (Inferred). Since `10c508b2f`
SkyrimGrassCheckerboardRetailTests samples the previous square and requires at least 100 fitted blades on the installed
Skyrim.esm that take it on a grid line, a guard far below the model's 5,951.

## 3. Collision (not the drawn surface; Open)

The land's Havok collision is a sampled heightfield of 17 x 17 per quadrant whose triangles are v00-v11 in EVERY square,
in all four games: emulated with each game's own constructors (256 of 256 squares, 1,536 of 1,536 vertices at the data
height), the ray casts not re-run (ev-8, ev-10, ev-11, ev-12, PARTIAL). It therefore equals the drawn surface on the
even squares only (ev-13, CONFIRMED). The shipped Skyrim 1.9.32 carries the same collision code (ev-9, CONFIRMED).
Skyrim's heightfield sits at base - HK2NI(0.0125), about 0.875 units below the drawn surface, quantized to u16 by
truncation (ev-14, CONFIRMED as labeled: Read; the HK2NI factor Assumed; whether the convex radius restores the contact
height Inferred).

## 4. Other readers of the land lists

Oblivion and New Vegas also build a 0xC00-byte checkerboard triangle list; its one reader is a vertex-normal rebuild on
the save path (V-1, Read; the save-path name by analogy with the New Vegas X360 PDB Inferred). Fallout 3 and New Vegas
also read the drawn strip in BGSAutoWater::GatherLineSegments, an authoring tool (V-2, Read; the PC identity Inferred).

## 5. Retail census (each master parsed alone)

Not planar (h00 + h11 - h10 - h01 != 0): Skyrim.esm 54.10% of 15,779,840 squares, Oblivion.esm 41.86% of 31,527,936
(including 28 LANDs in CELLs without XCLC, V-5), FalloutNV.esm 65.39%, Fallout3.esm 71.89%; even and odd squares agree
to 3 to 4 digits (ev-16, CONFIRMED). A drawing that takes the wrong phase or a fixed diagonal moves the even (or odd)
half; at a square's center the two diagonals differ by half of h00 + h11 - h10 - h01. Over the even squares that move:
Skyrim.esm p50 4, p90 20, p99 88, p99.9 236, max 1,016 units; Oblivion.esm (gridded) p50 4, p90 12, p99 40, p99.9 104,
max 1,016 (int-18, CONFIRMED). Tamriel: Skyrim 3,501,439 such squares summing to 31,459,640 units, max 948; Oblivion
4,866,412 summing to 33,563,196, max 508 (int-17, int-23; TerrainCheckerboardRetailTests). The odd squares, where
collision leaves the drawn surface, were not measured separately; by ev-16 their statistics are similar.

## 6. BMT

`TerrainSurfaceTopology.ForGame` returns the checkerboard for all four games (Fallout 4, Fallout 76 and Starfield are
unread and keep the fixed diagonal). Morrowind, read on 2026-12-01, splits by the same parity, drawn one 512-unit
texture square at a time (`MorrowindTextureSquares`; reference/morrowind-engine.md, "Morrowind land texture
blending"). `TerrainSurfaceTopology.ForRenderCache` hands it to the 3D renderer
(`TerrainRenderer12`: drawing, shadows, reflections, scene captures, the 2D map's rendered-models depth pre-pass, the
World tab export, both profilers) and to picking (`TerrainRaycaster`) from the render cache's game. The windowless
`render world-terrain` and `render world` captures pass `ForGame` of their game and so draw every game as the live view
does (before 2026-10-27 they drew the fixed diagonal in every game). Skyrim's grass profile samples the checkerboard
plane and face normal, on an interior grid line and the one-unit band after it the previous square's, as GetCoordData
gives it (since `10c508b2f`). Pinned by TerrainSurfaceTopologyTests, TerrainMeshBuilderTests, TerrainRaycasterTests,
GrassPlacementBuilderTests and, on retail data, TerrainCheckerboardRetailTests, OblivionLandStripRetailTests and
SkyrimGrassCheckerboardRetailTests. BMT does not model collision.

Stated approximations:

| Id | What BMT does | Engine |
|---|---|---|
| SA-1 | The walk and the orthographic focus stand on the bilinear surface in every game (owner call OC-1: a follow-up moves them to the drawn surface in all four) | the player stands on the collision heightfield (section 3; that the character controller collides with it Inferred); the height query uses the drawn triangle. At a square's center bilinear lies a quarter of the twist from either diagonal: Tamriel Skyrim p99 24, max 474 units; Oblivion p99 10, max 254 (int-9) |
| SA-2 | The 2D textured layer (VCLR tint, layer weights, hillshade gray) and the hi-res shoreline mask interpolate bilinearly inside a square in every game (owner call OC-3: a later 2D package follows the 3D triangles in all four) | per-vertex attributes interpolate over the drawn triangles (ev-19; the GPU step Inferred); half the diagonal difference of VCLR: p99 about 24 (Skyrim) and 31 (Oblivion) of 255 |
| SA-3 | TrySampleTriangle floors by default: an interior grid line and the one-unit band after it belong to the next square for the walk (TerrainHeightSampler) and the Fallout 3 and New Vegas grass (owner call OC-4: later, after measuring the New Vegas grass re-pins); Skyrim's grass takes the previous square since `10c508b2f` | the previous square (section 2). Heights agree on the line and can differ in the band; whether the Fallout 3 and New Vegas CreateGrass slope reads that triangle's face normal is unread |
| SA-4 | Skyrim grass always takes the face normal | on the 128-unit lattice a stale-stack compare may hand the gate and fit to slope the stored vertex normal (section 2) |
| SA-5 | Oblivion's grass samples bilinearly | its CreateGrass is unread; leads: the grass builder 0x004C0640 Attach3D calls (0x004C578E), the string "TESTerrainLODManager::CreateGrass - NULL land" referenced at 0x004EA950 |
| SA-6 | Skyrim SE draws as LE | its list is identical; its use in drawing not traced (ev-4) |
| SA-7 | No terrain LOD | the engines' LOD terrain is prebuilt meshes beyond the loaded grid; their triangulation unread (ev-17, PARTIAL) |
| SA-8 | Oblivion, Fallout 3 and Skyrim on Xbox 360 take their PC game's rule | unread; New Vegas X360 holds the PC strip big-endian |
| SA-9 | The grass fit-to-slope rotation is BMT's own basis over the same face normal | Skyrim builds its own rotation from that normal (0x0048F14D..0x0048F166), unread |
| SA-10 | The New Vegas dump terrain GLB writes v00-v11 in every square | the checkerboard (int-7); New Vegas output, outside this change |

Open: the ray casts against the four heightfields; Skyrim SE's drawing use of its list; Fallout 3 and New Vegas
CellMopp::Make's quaternion order; the drawn-own, above-water and layer-opacity figures (int-17, int-19, int-20); the
LOD triangulation; Oblivion grass's height and normal source.

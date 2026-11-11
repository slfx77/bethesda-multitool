# Redguard scape shading, flat light, haze and walk, read from RG.EXE (B6, 2026-10-10)

**Sources.** RG.EXE (4,241,144 bytes, sha256 `43450fb0...255097`), the DOS/4GW LE executable, read with two independent loaders that map its four objects and apply all 51,570 fixups: the investigator's `scripts/le.py` (`TestOutput/rg-exe-b6-re-20261010/`) and the verifier's own `scripts/lx.py` with its own unicorn harness (`TestOutput/rg-exe-b6-re-20261010-verify/`), which shares no code with the investigation. Listings come from capstone and emulation from unicorn; Ghidra and RG.EXE's debug-variable table (1,141 named globals) were used only to locate code. No FPU code is involved. Units are world units (256 native units each); RG.EXE's frame is +X right, +Y down, +Z forward. Where the investigator and the verifier disagree, the verifier wins, and every correction is marked below.

**Labels.** read-from-code (with an address), emulated, measured, inferred.

**Companions.** The scape geometry (vertex window, diagonal, flag, UVs, scatter gate) and the MPSF flat size, anchor and facing are in `docs/formats/redguard-rg-exe-flats-and-scape-20261006.md` (RG-F1 to RG-F3); RG.EXE's display chirality and placement are in `docs/formats/xngine-display-chirality-20261006.md` (RG-C1).

## 1. Scape shading (settled)

- **Polygons** [read-from-code]. A flagged quad is the triangles (a, d, c) and (a, c, b) on its (cx, cz)-(cx+1, cz+1) diagonal and an unflagged quad one planar polygon (a, d, c, b), a = (cx, cz), b = (cx+1, cz), c = (cx+1, cz+1), d = (cx, cz+1); the flag is the stored bit ORed with the loader's nonplanar rule (RG-F2).
- **One shade per polygon** [read-from-code]. Triangle A and the planar quad at 0x35FC2F..0x35FCDF, triangle B at 0x35FD30..0x35FDE0: the normal is n = (P1 - P0) x (P2 - P1) of the polygon's first three window corners, stored at polygon +0x58/+0x5C/+0x60; a polygon with n.P0 >= 0 is culled (0x35FCEA..0x35FD0A).
  - The engine keeps the high dword of products of edges shifted left 4: the world-unit cross product / 256 in view space. In world units (256 per cell, Y down) n.y is -65,536 for every cell and a steeper cell has a longer normal; nothing normalizes it.
  - There is no per-vertex shading: every pixel of a polygon takes one row.
- **Light list** [read-from-code]. 0x35F74A (called at 0x35F735) copies only type-8 lights (the test at 0x35F769) from the table at 0x32AA60, rotates each by the orthonormal camera matrix 0x127E00 and negates its brightness (0x35F78C); polygon +0x1C keeps the list (0x35FD17). So only the sun reaches the terrain: no point light, no MPSL light.
- **Sun and ambient** [read-from-code]. RenderMapList adds the `world_sun` light every frame when its brightness is positive (0xAFAC6..0xAFB20), after NewScene and before the scape's light list is built; the frame setup stores `[0x32B041] = world_ambient << 8` (0xAF8B4..0xAF8BC).
  - The light is keyed by the **WORLD.INI world, not by the WLD**. ⚠ Correction (verifier): ISLAND.WLD serves worlds 1, 27, 28 **and 30** (EXTPALAC's world), under three different lights.
- **Row selection** [read-from-code]. SYSTEM.INI `detail=8` selects the span table 0x326FF5 (through 0x353898); the scape uses entry 4, 0x353DA0, which calls 0x3647C2: row = shaderPtr + ambient; the directional handler 0x364EC6 takes dot = L.n (32-bit `imul`) and, when dot < 0, adds `((dot x -b) >> 15) & ~0xFF`. A row reaching shaderPtr + 0x3F00 draws unshaded through the rasterizer 0x36C060 (raw texels); otherwise 0x36C440 remaps every texel through that row (the row pointer patched once per span at 0x36C4C8, the remap `mov cl,[eax]` at 0x36C533).
- **Closed form** (world units): `row = world_ambient + floor(-(sun . n) x brightness / 2^31)` when sun . n < 0, else `world_ambient`; a row of 63 or more draws the raw texel.
  - Flat ground: ISLAND world 1 = 36 + 25 = **61** (the term is 25.63, so rounding would give 62); world 28 = 22 + 4 = **26**; world 27 = **23**; HIDEOUT world 17 = 51, world 0 = 26; NECRISLE world 6 = 28 (term 10.99).
  - ⚠ Correction (verifier): the engine's row can differ from the closed form by **+/-1 with the camera view** (the view-space fixed point): NECRISLE's flat ground drew 2,920 polygons on row 28 and 881 on row 29. "Within one row" is the honest claim for a sloped polygon; flat ground lands exactly on the closed form in every other world.
- ⚠⚠ **The wrap** (correction, verifier) [read-from-code, emulated, measured]. The product `imul eax,[esi+0x10]` at 0x364EE1 is 32-bit. When -(sun . n) x brightness reaches **2^39** in world units it wraps, the engine picks a negative row and **reads memory below the SHADE table**: 131 sampled HIDEOUT world 17 polygons got rows -116 to -200, every one reproduced by the engine arithmetic. Over every cell, **107 polygons wrap on ISLAND world 1 and 107 on HIDEOUT world 17, and none anywhere else**, all on the cx = 0 border wall but one at (4, 0) (`v1b_wrap_census.json`). The wall's normal is (450,560, -65,536, 0); under world 1 its 32-bit product is -975,287,296 and its row -81, where the unwrapped closed form gives 36 + 395 = 431.
- **SHADE tables** [measured]. 16,384 bytes, 64 rows of 256 palette indices; row r keeps about r / 63 of the palette's luma (SHADE.000 through island.col: rows 32, 48 and 62 keep 0.507, 0.752 and 0.996); row 63 is the identity on 254 of 256 entries, and the engine never reads it for a scape polygon. The file is `SHADE.nnn`, nnn the world's `world_shade` in three digits (0 -> SHADE.000, 001 -> SHADE.001, 28 -> SHADE.028); RG.EXE holds `shade.000` and `HAZE.000` beside a `%03d` format (0x383234, 0x3EE380..0x3EE389) [inferred: the formatting code was not traced].
- **Retail lights** [measured]. All 29 worlds declare `world_ambient`, `world_sun` and `world_shade`: ambient 7 to 36, brightness 6 to 36, the sun (-63000, 30000, -10000) on 25 worlds, (-63000, 10000, -10000) on worlds 0, 28 and 30 and (63000, 30000, 10000) on world 13.

## 2. Haze (settled, not drawn by BMT)

- [read-from-code] The haze starts at `back_plane - haze_depth` = 3,032 (0xAD753, 0xAF840); `HAZE.nnn` (`world_haze`) is loaded with hazePtr = table + 0x3F00; 0x35A13C patches 21 bytes per world unit and K1 = 2^32 / 3,032 and installs the post-pass 0x35CF40 in [0x129E58]; process_scene calls it after every span (0x353F94).
- ⚠ Corrections (verifier) [emulated]: the depth is **view-space z, not distance**; within a span z is interpolated **linearly in screen space** between the first hazed pixel (forced to exactly 3,032, row 63) and one pixel past the end, not perspective-correct (exact replica 77,037 of 77,038 gradient pixels; per-pixel view z 48,897 of 86,584 exact; on realistic spans 1,205 of 1,425 exact and 1,415 within one row); haze applies exactly beyond view z 3,032 (354,893 of 354,894 pixels); 25 pixels overshoot to rows 64 and 65, past the table; the post-pass runs for **every** span of process_scene, not only the terrain.
- The fog color differs per world: HAZE.001 fades to 2.02x the palette's mean luma, HAZE.002 to .005 and .017 to near black (3, 3, 14), .006 to grey, .010 to dark blue, .028 to orange; HAZE.000's row 63 is the identity on only 240 of 256 entries [measured].
- A flat is hazed once, by its center depth (row = hazePtr - (z - 3,032) x 21, 0x34E0B3..0x34E11A; 600 of 600 emulated).

## 3. Flats: tint and light (settled)

- **Tint** [read-from-code]. The directory +0xA word indexes tintPtr[] at 0x32B051 (0x34D838..0x34D843), whose four slots are zero; the only writer is the debug console's `set` command (variable table 0x3A6C09, command table 0x3A4950). The dispatcher 0x34E010 picks the tint rasterizer 0x367420 only for a non-zero tint, so **no retail flat is tinted**.
- **Light** [read-from-code, emulated, measured]. The light start is shaderPtr + ambient + bits 16..23 of the submit base (0 for MPSF); a point light inside its radius adds `(isqrt(d^2) << 16) b / d^2`; a type-8 (sun) light adds `b << 8` and then `jl 0x34E054` (at 0x34E0E9) re-tests the **same** slot, repeating until the row saturates, so the flat draws unshaded through 0x366F20. Both MPSF submitters add the sun after NewScene; map lights are added as type 0. All 29 retail worlds have a sun (brightness 6 to 36), so **every retail flat is full-bright** (and then hazed once).
- **Controls** [emulated]: the whole flat light path, the read rule 600 of 600; "each light added once" 425 (37 of the 212 sun trials); "sun ignored" 388 (0 of 212).

## 4. Flat row order (settled)

- [read-from-code, verifier] The dispatcher 0x34E010 returns without drawing, so the first visible run is never drawn; corner 0 at (-w/2, -h/2) is the texture origin; V is column 1 of the pitch-only flat matrix (0x34DED7..0x34DF01), pointing screen-down at zero pitch.
- [emulated, investigator only; the verifier did not re-emulate] texel `[(v << 8) + u]` (0x366F85): v runs down (240 of 240 row transitions, 0 reversed), u left to right (266 of 266); a v-up reading scores 0 of 240; the top screen row stays empty (8 of 8), as in FALL.EXE.

## 5. Walk (settled; BMT walks with it since 2026-10-10)

- **Body** [read-from-code, emulated]. OpenRAIObject copies the MPSZ row RAHD +137 names (0x91BC6) and calls BuildSphereObject (0x24490) with the RAEX +0x12 scale. On CYRUS's real row (48 x 128 x 49): two active spheres of radius 24 at y -42 and -12, from an origin 62 above the feet; the gap above the feet is `post_collide_height` = 50. ⚠ Correction (verifier): the entry beyond the count sits at **y 548**, not +38 (0x66E64..0x66E6C stores `standing_height` shifted left 8, -512).
- **Floor** [read-from-code]. SurfaceUnder passes 50 (0x82234) to FUN_00026C73. ⚠ Correction (verifier): the **terrain** floor search has **no upper bound**: ground more than 50 above the feet is still accepted and the actor's origin set onto it, so "climb at most 50" is read only for mesh faces (a vertical segment 50 above to 50 below, 0x26E2A -> 0x34FF60; classes 4 and 2 only).
- **Slopes** [read-from-code, emulated]. FUN_000272E0 classifies the 256-scale normal: floor, slide (only with attribute bit 1, 0x26DB7; CYRUS's RAAT byte 1 is 15), wall, ceiling; a terrain point takes its own triangle's normal (0x34792C). ⚠ Correction (verifier): the normal is rounded half up at 0x347950, so the boundaries are **51.18 and 80.67 degrees** (cos >= 160.5/256 and >= 41.5/256), not 51.0 and 80.6. On 9,000 retail ISLAND points the corrected thresholds score 9,000; 51.03/80.56 scores 8,998; near misses 45 degrees 8,691, 60 degrees 8,375, per-cell averaged normal 8,733, other diagonal 8,640.
- **Partners** [read-from-code, measured]. BuildPreCollide (0x239B9) collides with MPSO statics (static +0x41 bit 1 skips, bit 0 a sphere set; the byte is ROB segment header byte 17 [inferred from the census]), MPOB single-mesh objects (unless `attr_no_collide`), other actors and ropes, and builds **no terrain entry**: the terrain is only a floor, never a wall. The 4,161 retail statics: 3,883 by faces, 104 by spheres, 174 never (byte 17 values 0: 3,865, 4: 17, 8: 1, 1: 104, 2: 174). Wall response: FUN_000284F8 (slide_range).
- **Camera** [read-from-code]. INI target and position offsets -14,000 native (116.7 above the feet), camera_distance 250; FUN_00021C74 can substitute attribute values (byte - 127) x 500 (CYRUS: 105 above the feet). Which camera mode uses which was not traced.
- **What BMT walks** (landed 2026-10-10 and 2026-10-11, packages `TestOutput/classic-walk-metrics-20261010/` and `TestOutput/redguard-collision-composition-20261010/`; `RedguardWalkMotion`). Every Redguard world document (Explore > Maps, `render classic-world`) carries motion options and a walk body in native units at a unit scale of 256 and no full collision; a map with a terrain also declares RG.EXE's terrain as its ground collision (plan item B13: `RedguardTerrainCollision` over the scene reader's `scene.terrain` set), so the world presenter walks the terrain only as a floor and the meshes with Cyrus's body:
  - **Eye** 116.6875 above the feet (29,872 native units): the camera TARGET, Cyrus's origin 62 above his feet plus SYSTEM.INI's `target_offset_y=-14000` native units (54.6875, Y down). Redguard is played from behind Cyrus, so the origin (62, his waist) is not an eye; the target is where the game looks from, and the Shared contract only needs the body and the options to agree on it. The start pose stands that eye above the start (or above RG.EXE's terrain ground there when it is higher), as before with the World tab's 128.
  - **Body**: radius 24 (both spheres), a step of 50 (the gap below the lower sphere, post_collide_height), the body's top at 128 (11.3125 above the eye, also the eye's clearance below a ceiling), a 0.05 retreat; a floor more than 50 below the feet starts a fall. One vertical cylinder stands in for the two spheres.
  - **Collision** (B13, Shared's collision composition): the presenter leaves the terrain's nodes out of its geometry collision and composes the two. The floor is the higher of RG.EXE's terrain ground and a mesh face within the 50-unit step, the terrain at any height (its floor search has no upper bound, so a walker below the terrain is lifted onto it); walls and ceilings are the statics' and objects' alone (the flats are billboards, which the presenter leaves out), so the terrain never stops the walker, as it never stops Cyrus. Measured on ISLAND (`scripts/rg_island_*.py` of both packages, independent readers; `RedguardWalkRetailTests`): the shown geometry holds about 263,815 triangles (the presenter's budget is 2,000,000), 130,050 of them the terrain the ground collision covers; under the start only the terrain is a floor, at 680, RG.EXE's ground; a step toward world -z meets the static MKBLG6 61 units on and stops 37 on, where the terrain-only collision walked through it; and a 140-unit move up a 66-degree terrain slope in cell (102, 81), about 1,950 units from any mesh, which the walk-metrics package's geometry walk stopped after 4.65 units, now goes the whole way and stands the walker on the slope 300.8 units higher.
  - **Still approximate**: the presenter stands on mesh faces up to 60 degrees (RG.EXE on 51.18, sliding Cyrus down to 80.67) and on terrain at any slope, where RG.EXE slides Cyrus down its 51.18 to 80.67 degree slopes (class 2) and classifies steeper terrain as class 1, whose CollideUnder was not traced. Statics RG.EXE never collides with (174, segment byte 17 bit 1) and those it tests by spheres (104) collide by their faces here.
  - **Not read**, so the Shared defaults apply, read as world units: walking 100 a second (Cyrus's animations move him), the jump 700 a second and gravity 1,500 a second squared (SYSTEM.INI's `jump_height=80` and `jump_time=6` are not traced to units); swimming (swim_depth 40) is not modeled.

## 6. Timer (settled)

- [read-from-code, emulated] Per frame the timer gains `(speed_divisor x 0x41) >> 8` at 0xA33F0, plus 1 at 0x34C334 (gated by [0x126B08], set by XnGine init 0x34C10E); speed_divisor = 3,072 / fps, smoothed, clamped 6 to 300; fps counted per 18 BIOS ticks; the ISR installer 0x5E3B8 has no references. Emulated 783.8 to 826.0 units per second at 6 to 70 fps (799.6 at 12 fps).
- Periods: 71 -> 0.086 to 0.091 s per frame; 114 -> 0.138 to 0.145 s; the eight animated TEXTURE.302 water records (0, 5, 6, 7, 30, 31, 32, 52; 8 frames, period 142) -> 0.172 to 0.181 s per frame. [inferred, unsettled] the periods look authored in milliseconds (floor(k x 1000 / 70)).

## 7. Other questions (settled)

- The tile header is copied into one buffer, 0x128569 (0x34F0B2), so its +4/+6 words are the **last loaded tile's** (all 16 retail tiles carry 0 and 302, so nothing differs) [read-from-code, measured].
- 0xB006C draws actors with `attr_collide` bit 2 lower on liquid surface types (2, 3, 4 by depth / 4 up to 64; 1, 5, 0xB by 64), plus a player-only branch adding [0x3AA345]; 274 of the 3,147 MPOB placements carry the bit (264 type 1, 10 type 257) [read-from-code, measured].
- The draw-mode byte [0x126AA8] is written only with 12 (0xAF747, 0xAF874); modes 0, 4 and 8, `flatAxis` and the tint slots are console-only [read-from-code].

## 8. What BMT draws (landed 2026-10-10)

- **World view terrain** (Explore > Maps 3D, `render classic-world`): shaded under the **document's own WORLD.INI world** (`RedguardWorldTerrainLight`): a map's entry under its first registering world, the default (ISLAND: world 1 of 1, 27 and 28), each other world's child entry under its own; an unregistered map (HIDEOUT) keeps the raw texels, having no world. Each document is its own model key.
  - Per triangle (BMT draws two per cell; a planar polygon's two triangles share its normal, so every pixel takes its polygon's row): the closed form above, in 64-bit (Int128) arithmetic (`RedguardScapeShading`).
  - **Exact draw**: one texture variant per distinct (TEXTURE.302 record, row) the triangles use: the record's frame 0 remapped through the SHADE row (the raw texels at row 63 or more), written as an indexed PNG over the **world's** palette (SHADE indexes its own world's palette: world 28 draws through sunset.COL, not the plan world's island.COL); one **unlit** material per variant; the texel 1..63 window, the UVs, the positions and the winding are the unshaded terrain's, unchanged (`RedguardSceneTerrainShading`).
  - **Wrap choice**: the 214 retail polygons whose product wraps (107 on ISLAND world 1, 107 on HIDEOUT world 17) draw **unshaded**, the value the product has without the wrap; the engine reads unknown memory below its table there. The terrain's native row and scene note count them.
  - Variants and polygons, measured over every cell (`TestOutput/redguard-lit-terrain-20261010/scripts/census.py`):

    | Document | World | Polygons | Facing sun | Wrapped | Unshaded | Flat row | Variants |
    |---|---|---|---|---|---|---|---|
    | ISLAND | 1 | 74,847 | 72,085 | 107 | 8,428 | 61 | 980 |
    | ISLAND | 27 | 74,847 | 72,085 | 0 | 320 | 23 | 1,181 |
    | ISLAND | 28 | 74,847 | 68,739 | 0 | 1,312 | 26 | 1,279 |
    | EXTPALAC | 30 | 74,847 | 68,739 | 0 | 1,312 | 26 | 1,279 |
    | NECRISLE | 6 | 67,303 | 66,931 | 0 | 271 | 28 | 337 |
    | START | 0 | 65,506 | 65,495 | 0 | 212 | 26 | 7 |
    | HIDEINT | 17 | 65,506 | 65,500 | 107 | 212 | 51 | 8 |

    The facing, wrapped and unshaded counts equal the verifier's census (`v1b_wrap_census.json`: unshaded = its "saturate" plus "wrap").
- **Flats**: full-bright (unlit) in **every** read, so the GLB and the world view agree (`RedguardSceneFlats.FullBright`).
- **Exports**: since `1ff9b2dd2`, `scene convert` (default `--light game`) shades the terrain under the map's plan world
  by the per-(record, row) variants, without haze and with Nearest samplers; a map no WORLD.INI world registers stays
  raw with a row (docs/formats/classic-export-light-20261111.md). `--light none`, `classic level export` and any other
  conversion keep the raw texels (one lit material per record, as before). The world view's terrain light on any read
  but a Preview read is still refused.
- **Not drawn**: the haze (view dependent; the faithful view has no fog); frames past frame 0 of the animated records; the statics' and objects' light (RG.EXE's model lighting was not traced, so they keep today's lit materials); the legacy viewer paths (`RedguardLevelLoader`, `classic level export`), whose builder still averages the two triangles' normals per cell for display, which the game never does.

## 9. Controls

| Control | Result | Rejects | Why weaker checks fail |
|---|---|---|---|
| Whole scape entry emulated, 29,058 polygons, six configurations (verifier) | closed form 27,778 exact, 28,926 within one row; the handler on the engine's own normals 29,057 (1 #DE) | normalized Lambert 23,491, round instead of floor 11,964, one normal per quad 21,023, sun Y flipped 3,460, physical Lambert 2,882, unlit (BMT before) 2,497 | flat ground cannot separate a normalized from an unnormalized normal |
| Flat ground rows | floor on every world (0 of 2,174 round on world 1) | rounding | sloped polygons are within one row under both |
| Split cells, 14,144 polygons | per triangle 13,724 | one normal per quad 6,969 | planar quads agree under both |
| Wrap census, every cell | 107 + 107, nowhere else | "no wrap" (the 131 sampled HIDEOUT rows -116 to -200) | a camera sample sees only the visible wall |
| Flat light, 600 trials | read rule 600 | each light once 425, sun ignored 388 | trials without a sun agree under all three |
| Haze, 354,894 pixels | hazed iff view z > 3,032 (354,893); screen-linear replica 77,037 of 77,038 | per-pixel perspective-correct view z 48,897 of 86,584 | constant spans (285 of 285) agree under both |
| Slopes, 9,000 retail ISLAND points | corrected 51.18/80.67 degrees 9,000 | 51.03/80.56 8,998, 45 degrees 8,691, 60 degrees 8,375, averaged normal 8,733 | most points lie far from any boundary |

## 10. Open

1. Per-pixel haze was not emulated end to end inside the scape rasterizer, and model polygons' +0x64/+0x68 validity for the haze post-pass is unchecked.
2. 0x3647C2's `idiv` faulted once (#DE when [+0x64] is 2) in 1 of 29,058 emulated polygons.
3. Model (mesh) lighting: statics and objects keep BMT's lit material.
4. Which camera mode uses the attribute offsets rather than the INI ones (BMT's walk eye takes the INI target); where RAHD +141 is used; the face query 0x34FF60; CollideUnder on class-1 (wall) terrain; Cyrus's slide down 51.18 to 80.67 degree slopes, which the composed walk (B13, landed 2026-10-11) does not model: it stands on them.
5. No retail control discriminates the 50-unit step; the "periods authored in milliseconds" reading.

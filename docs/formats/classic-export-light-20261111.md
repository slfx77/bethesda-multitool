# Classic lit exports: the game's light in Arena, Battlespire, Redguard and Shadowkey model files, stage 1 (2026-11-11)

**Sources.**
- **Design:** `TestOutput/owner-followups-20261111/LIT-EXPORT/design/DESIGN.md` (owner card "Light in the classic games:
  four choices", October 28, choice 4), revised after the review in `LIT-EXPORT/review/design/` (13 findings, all
  applied; DESIGN.md section 12). This document states only what stage 1 of that design does as staged.
- **Implementation:** package `TestOutput/owner-followups-20261111/LIT-EXPORT/package/` (PACKAGE.md, STAGING-LOG.md,
  slices S1 to S6). Code: `Core/Modeling/Scene/ClassicExportLight.cs` (the lowering, the choice and the light row), the
  Arena, Battlespire, Redguard and Shadowkey readers, `BethesdaSceneWorkflow`, `BethesdaModelWorkflow` and the `scene`
  and `mesh` commands.
- **Engine facts** come from the committed documents and are not restated here: Arena `arena-light-and-walk-20261010.md`
  and `reference/arena.md`; Battlespire `battlespire-bsi-lighting-20261008.md`; Redguard
  `redguard-rg-exe-scape-shading-20261010.md`; Shadowkey `shadowkey-6r51-zone-textures-20261026.md`; the program form
  `shared/Multitool.Shared/docs/palette-light-tables.md`.
- **Labels:** [Read] read in code or a committed document; [Measured] counted over retail data; [Inferred] reasoning
  beyond those; [Assumed] a stated choice; [Open] not settled. Nothing in this document was measured for it: the retail
  figures it cites are the committed ones, and the stage 1 retail tests that print new counts had not run when it was
  written.

**Verdict.** A GLB or Blender file written by `scene convert` from an Arena, Battlespire or Redguard scene, or by `mesh
convert` from a Shadowkey zone, carries the game's light baked into its textures by default (`--light game`), at one
reference state that the export names, and the plain unlit colors on request (`--light none`). In an ordinary Arena
interior the default look (a) equals the unlit colors and shows no torch (NORMAL.LGT row 0 is the identity; FOG.LGT row
0 in a fog interior), pending D1 (section 6). Only those two routes change. The other export commands of the same games stay unlit and carry no light row: `classic level export` (Arena
MIF or RMD, Battlespire BS6, Redguard RGM, all through `XnGineMeshGlbExporter`), `classic mesh export`, and `mesh
convert` of a single Battlespire .3D or Redguard .3DC (the model registry has no lit reader for them) [Read:
`ClassicCommand.cs` level and mesh export, `BethesdaModelRegistration.CreateReaders`]; see O13. BMT lowers the light inside each game's reader, before either writer sees the document,
because Shared's GLB and Blender writers do not read a palette light program and would silently write it in its default
palette [Read: no `PaletteLight` reference in `Slfx77.Multitool.Media` or `.Media.Blender` at the pinned commit]. Both
writers therefore receive the same lit document; neither output is made from the other. What depends on the camera
(Arena's lantern and eye range, Battlespire's and Redguard's haze, Battlespire under water, Shadowkey's view depth, grid
bonus and fog) cannot live in a fixed file and is dropped and named (A1). Live light in Blender is stage 3 and needs
Shared requests R1 and R5, which do not exist.

| Game | Reader | Stage 1 export (`--light game`) | Reference state | Exact? |
|---|---|---|---|---|
| Arena | `ArenaMifSceneModelReader`, `ArenaRmdSceneModelReader` (`scene convert`) | one-level interiors: Shared's `ScenePaletteLightBake` at `Static`, D1 look (a); exterior files, wilderness chunks and maps of several levels: raw, with a not-applied row | `interior` (NORMAL.LGT) or `fog-interior` (FOG.LGT) | look (a): exact to the program by proof, not to the game (A9) |
| Battlespire | `Bs6SceneModelReader` (`scene convert`) | BMT's per-(texture, ramp, row) variants under the level's own LEVELS.TXT line, texel 0 keyed, Nearest | `default`: not under water, no haze, no player light | lit planes and flats without a proved bound (A3) |
| Redguard | `RedguardSceneModelReader` (`scene convert`) | BMT's per-(record, row) terrain variants under the plan world, Nearest; unregistered map raw with a row | `default` under one WORLD.INI world, no haze | exact but the wrapped polygons |
| Shadowkey | `ShadowkeyZoneModelReader` (`mesh convert`) | unchanged: the per-triangle light-row stand-in | zero view distance, no fog, no player light | as committed |

## 1. How the choice reaches each reader

- **Command line** [Read]: `scene convert` and `mesh convert` take `--light game|none` (help name `game|none`, default
  `game`, the values accepted only from that list; descriptions through `CliText`,
  `Cli_SceneCommand_CreateLightOption_Description_Help` for the Arena, Battlespire and Redguard scenes and
  `Cli_MeshCommand_CreateLightOption_Description_Help` for the Shadowkey zone, the only lit format under `mesh convert`;
  every other model format, a Battlespire .3D or a Redguard .3DC included, ignores it). `scene info`, `mesh info`, `mesh validate`, `mesh fidelity`, `mesh dump`, `mesh package` and
  `mesh census` take no `--light`. A direct call with another value is refused before the input is opened ("--light
  takes game or none.", exit 2).
- **Workflows** [Read]: `BethesdaSceneWorkflow.ConvertAsync` and `BethesdaModelWorkflow.ConvertAsync` gain a trailing
  `bool gameLight = true` and put the app option `bmt.light` = `game` or `none` on every conversion read
  (`BethesdaModelWorkflow.WithExportLight`). The fidelity and package requests, and a dump with `--purpose conversion`,
  carry `game` (they describe what a conversion writes). Inspection and validation requests carry no option.
- **Readers** [Read]: each lit reader reads `ClassicExportLight.ModeOf(context.AppOptions)`. No option means the read is
  not an export, and the read is exactly the one before this package: the Assets tiles, the world views and every
  inspection are unchanged. An unknown value throws ArgumentException. Battlespire and Redguard light only a
  non-Inspection read with `game`; the world view's own Redguard and Battlespire readers (made with a light) ignore the
  option.
- **The unlit row** [Read]: on `none` the conversion registry wraps the five lit formats (`bmt.arena.mif`,
  `bmt.arena.rmd`, `bmt.battlespire.bs6`, `bmt.redguard.rgm`, `bmt.shadowkey.zone`; `WithUnlitExportRow`) and puts the
  row `material.palette-light-not-applied` "unlit export requested" first. On `game` the reader already carries its
  first row and the wrapper adds none.
- **GUI** [Read]: no BMT GUI route exports a classic model or scene (App/ never calls either workflow, the model convert
  operation or a model writer), so the design's "Game light" checkbox has no dialog to live in and was not added. When
  such an export appears it takes the checkbox, checked meaning `game`.

## 2. What each export bakes

### 2.1 Arena

- **Route** [Read]: `ArenaSceneExport.For(appOptions)` returns an export for `game`. The shared read takes its
  `ArenaSceneLightRequest`, whose publisher keeps the environment privately (nothing reaches a world view's registry).
  `ArenaSceneExport.Lower` then rebuilds every Arena program through the world view's own builder
  (`ArenaScenePaletteLight.Program`), checks the rebuilt world-view program's digest against the read's (an
  InvalidOperationException otherwise), rebuilds it with the export's choices and hands the document to
  `ClassicExportLight.Lower`, which calls Shared's `ScenePaletteLightBake.Bake` at `ScenePaletteLightBakeMoment.Static`
  with split budget 9.
- **The export's choices** [Read]: wall rows (walls, doors, platform sides, storeys, plates, diagonals, pit walls) are
  Perspective instead of ScreenLinear, so the bake splits them exactly along integer-row iso-lines (A4); floors stay
  Pixel rows (the bake's centroid row, A3). Caps stay raw; water and lava keep the world view's row.
- **D1, the dungeon look** [Assumed, pending the owner]: one line, `ArenaScenePaletteLight.ExportDungeonLook`, set to
  look (a) `NearPlayer`, the design's recommendation. Every shaded face (walls, pit walls, floors and ceilings, shaded
  flats) takes the row the player's light gives at distance 0 (`LanternRow`), which is row 0 for both the 320 and the 640
  radius; both octagonal terms are a minimum over lights and never below 0, so the level lights cannot draw below it and
  the row is one Constant row 0, exact by proof [Inferred from the Read row functions]. With NORMAL.LGT, whose row 0 is
  the identity [Read: arena-light-and-walk-20261010.md 1.1], an ordinary interior therefore shows its raw texels; a fog
  interior shows FOG.LGT row 0. So look (a) equals the unlit colors in an ordinary interior and shows no torch; only
  looks (b) and (c) show the level's lights. Look (a) is not the game's own near-player picture either: ACD.EXE's near
  walk draws a wall within 500 of the eye as a checkerboard of rows acc >> 8 and (acc + 0x140) >> 8, rows 0 and 1 at
  distance 0 [Read: arena-light-and-walk-20261010.md, "Near walk"], and the export bakes row 0 alone (the world view
  does not draw the checkerboard either). Its Exact is exact to the program, not to the game. Looks (b) `LevelLightsOnly` (the level's lights only; every face they do not reach is the
  one color 0x70, all 0x64 in a fog interior) and (c) `LanternAtStart` (the player's light of both passes fixed at MHDR
  start point 0, which ACD.EXE copies untested, `reference/arena.md`) are built and tested; a read of another level than
  the starting level falls back from (c) to (b) and the row says so. A parsed MIF always holds four start points
  (`ArenaMifFile.StartPointCount`, unused slots (0, 0)), so a header whose slots are unused puts the lantern at (0, 0),
  as ACD.EXE's untested copy of slot 0 does, and the row names that point.
- **Not lit** [Read]: an exterior read as a file has no location and so no sky moment ("no sky moment for a file without
  its location"); a wilderness chunk (RMD) likewise; a map of several levels, because the shared read refuses one palette
  light document over several levels (its reason is the row's); a failed lit pass. Each is returned raw with the
  not-applied row first. Exteriors with a moment (a Maps entry: a generated city or its wilderness window) would bake at
  the location's sky moment, the player's light dropped, but no stage 1 export route reads a Maps entry.
- **What else the file carries** [Read]: the lowered document keeps the read's programmed source materials, their base
  images and the legacy-PNG copies they bind (`ArenaSceneLightCost.LegacyImages`), none of them used by a baked
  primitive (`ClassicExportLight.Lower` keeps every original index). Shared's GLB builder writes every image and every
  material of the document, referenced or not (`SceneGltfBuilder.cs` lines 333-345; `ModelGltfResources.Compact` drops
  only images no material binds), and the Blender writer keeps unused materials with fake users (`BlendAdmission.cs`
  line 506), so each Arena file, GLB or .blend, also lists the unlit default-palette materials beside the baked
  variants: every texture appears twice in the material list. Under look
  (a) in an ordinary interior (NORMAL.LGT row 0 is the identity) each texture becomes three images with identical
  pixels (the base image, its legacy copy and the row-0 variant); in a fog interior the variant holds FOG.LGT row 0.
  Shared reuses a byte-identical PNG payload in memory (`SceneGltfImagePayloads.CopyOrReuse`); whether the written
  buffer then holds such bytes once is not established. The size this adds per file is Open: not measured.
- **Row description** [Read], for example: "Arena interior, NORMAL.LGT, D1 look (a): every face as the player's light
  draws it when the player stands at it (row 0 for walls, 0 for floors, ceilings and flats); no frame of the game shows
  the whole level so; not drawn: ACD.EXE's checkerboard of rows 0 and 1 on walls within 500 of the eye, so Exact means
  exact to this program, not to the game".

### 2.2 Battlespire

- **Route** [Read]: the registered reader (made without a light) finds the level's own LEVELS.TXT line: the companion
  `LEVELS.TXT` beside the level, the first `BattlespireLevelRow` whose stem equals the level's
  (`BattlespireWorldIds.Stem`), its light from `BattlespireWorldSource.LightOf(row)`. It reads lit with the existing
  variants (recipe `bmt.battlespire.light-row/1`, the world view's variant route, not the program route; the bake is not
  called) and puts the row first.
- **Export differences from the world view's variants** [Read]: on color-keyed textures (BHDR +8 bit 0) and on every
  flat, texel 0 is transparent, as the program draws it (re-encoded through `ScenePaletteIndexImage`, indices kept, tRNS
  alpha 0 at index 0, the material Mask at 0.5); every lit variant samples Nearest. An unkeyed variant is byte-identical
  to the world view's. The world view's own read is unchanged (automatic sampling, texel 0 opaque on the variant route).
- **Reference state** [Read]: `default`, described as "Battlespire <STEM>, <LEVELS.TXT line>, A <ambient>, not under
  water". Dropped and named: the line's haze ("post ChannelTables"), the under-water state (A 6,144, HAZE.666, far 1,024,
  start 8) and the player light (I 40, r 384; owner call O3).
- **Not lit** [Read]: no LEVELS.TXT line names the level (L4_OLD): "no LEVELS.TXT line names this level"; no single
  LEVELS.TXT answers beside the level, or it does not read: the same reason with the cause in parentheses. A loose .BS6
  outside the install with no `--data-root` therefore exports unlit.
- **A limit the world view does not share** [Read]: the world view leaves a later level of a name a line already names
  (`BattlespireWorldLevelSummary.Repeat` above 0: a second same-named entry in BS6.BSA, or a loose level shadowed by
  the archive's) unlit, because LEVELS.TXT does not reach it (`BattlespireWorldSource.LineOf`). The export matches the
  line on the level's stem alone and cannot tell whether its occurrence is the first of its name, so it lights such a
  level under the first level's line, where the world view draws it unlit. No retail install has a repeated name
  (`BattlespireWorldLevelSummary`), and no test covers the case.
- **Counts** [Read]: triangles, per placement and per drawn flat. Exact: planes no light registers on, and planes at
  0x3F00. Without a proved bound: planes lights register on (the per-pixel light at the centroid, A3) and every drawn
  flat (`Bs6ScenePaletteLight.DrawnNote`: flats are exact only if the FLAT submit's zero reaches +0x48, not traced).
  Approximated is always 0. The row's observed difference is 0 and says it is not a measurement.

### 2.3 Redguard

- **World** [Read]: a map read as a file bakes under its plan world, the first WORLD.INI world that registers it (ISLAND
  under world 1); a reader made for a Maps entry (`RedguardWorldTerrainLight.ExportReader`,
  `RedguardSceneModelReader.ForExport`) bakes under that entry's world; a map no world of a read WORLD.INI registers
  (HIDEOUT) stays raw with "no WORLD.INI world registers this map". When WORLD.INI is absent beside the map (a loose map
  with no `--data-root`) or the plan parser refuses it, whether a world registers the map is unknown: the map stays raw
  with "WORLD.INI could not be read, so no world's light is known for this map", followed by the registry's status and
  reason in parentheses. The row names the world number, the SHADE file and the palette, for
  example "Redguard ISLAND under WORLD.INI world 28 (the world of this entry, ...), SHADE.028, sunset.COL". No stage 1
  command reads a Maps entry, so from the command line only the plan world is reachable (A8).
- **Route** [Read]: the terrain is read under that world by the existing per-(record, row) variant route (never a
  program, never the bake); `RedguardSceneTerrainShading.Export` rebuilds the terrain's samplers Nearest (wrap kept) and
  makes the row. The Preview-only gate for the world view's terrain light is unchanged: the export's world is a separate
  field of the reader, set only by `ForExport` or computed from the plan on an export read.
- **Reference state** [Read]: `default`, the haze dropped and named ("post IndexRemapByPointer", the world's HAZE.nnn by
  view depth from 3,032 to 3,800 world units). Flats, statics and objects are not shaded in any read.
- **Counts** [Read]: every terrain triangle exact but those of polygons whose 32-bit shade product wraps (the stated
  wrap choice: RG.EXE reads memory below its SHADE table there), counted without a proved bound with observed difference
  0, not a measurement. ISLAND under world 1 is therefore Degraded (107 wrapped polygons, committed), worlds 27 and 28
  Exact.
- **Not lit, two reasons the design does not list** [Read]: a map that places no terrain (the terrain is the only part
  whose game light BMT reads), and a world whose light does not resolve (pointing at the
  `bmt.redguard.rgm.terrain-shade-unavailable` diagnostic).

### 2.4 Shadowkey

- `game` [Read]: no change; the zone reader's per-triangle light-row variants at zero view distance are the static state
  (design 2.4), and its existing diagnostics state it (`light-per-triangle`, `view-terms-not-drawn`). No baked row is
  added on `game`, so the default Shadowkey export stays byte-identical to the read before this package.
- `none` [Read]: the base images (`<stem>.ztxNN`, the indices through the zone's .pal, opaque, unlit, single-sided), one
  material per drawn texture, no light-row variant; the terrain native row loses its variant list and gains an
  `unlitExport` object; one `view-terms-not-drawn` row says the terrain is the unlit export. 6r51.app never opens the
  .pal (every texel draws through a .zlu row), so the unlit colors are BMT's, not the game's [Read: shadowkey.md].
- Stage 2 moves the zone to the bake with Perspective rows (smooth light across a triangle); not staged.

## 3. The light row (the design's fidelity rows, 5.5)

- **Where** [Read]: the document's FIRST `SceneDiagnostic`, which the convert report shows (it inspects the first 16
  source diagnostics). The design wants the record in each writer's fidelity report and in the GLB's `multitoolFidelity`
  carrier; writers build their rows themselves and take none from a reader, which is Shared request R2 (Stage B, not
  available). So the written GLB and .blend carry no light record in stage 1; no extras key was invented. Which exports
  get the row: every Arena, Battlespire and Redguard `scene convert` export and every `--light none` export. A
  Shadowkey zone on `game` (the default) gets no light row: its read is the read before this package, whose own rows
  (`light-per-triangle`, `view-terms-not-drawn`) describe the static state it bakes.
- **Lit** [Read]: code `material.palette-light-baked`. Text: "The game's light is baked into the textures in state
  <id> (<description>), at the static moment (no camera); lit materials sample Nearest. Dropped: <names>. Triangles: <n>
  exact, <n> approximated (largest proved difference <d> of 255), <n> without a proved bound (largest observed
  difference <d> of 255: observed, not a bound). Outcome Exact|Degraded." Severity Information when every triangle is
  exact, else Warning.
- **Not lit** [Read]: code `material.palette-light-not-applied`, text "The game's light is not applied: <reason>.";
  Information for "unlit export requested", Warning for a document that could not be lit ("no LEVELS.TXT line names
  this level", "no WORLD.INI world registers this map", "WORLD.INI could not be read, so no world's light is known for
  this map (...)", "no sky moment for a file without its location", or a reader's own).
- **Dropped** [Read]: the row names a stage only when a program's terms read it: an eye-attached light or an eye range
  counts only in a light set some term of the program names. Under Arena's look (a) every shaded program is one
  Constant row with no light term, so the row says "Dropped: nothing"; under (b) it names the eye range and the
  eye-attached lights, under (c) (the player's light fixed at the start point) the eye range.
- **Arena** additionally keeps the bake's own `scene.palette-light.bake.*` rows, last, as the bake writes them (its
  `static-dropped` row lists the environment's eye-attached light sets whether or not a program reads them). The world
  view's drawn note (`bmt.arena.palette-light`) is removed from an export, and the `bmt.arena.palette-light` native row
  gains an `export` field saying it describes the read's programs, which the file does not hold.

| Game, case | Row | Outcome |
|---|---|---|
| Arena one-level interior, look (a) | baked | Exact to the program (Constant row 0), not to the game: the near-wall checkerboard is not drawn (A9) [Inferred from the proof above; pinned synthetically] |
| Arena look (b) or (c) | baked | Degraded (floors are Pixel rows, A3) |
| Arena exterior file, RMD chunk, several levels | not-applied | Warning |
| Battlespire level with a LEVELS.TXT line | baked | Degraded whenever a light registers or a flat is drawn (A3) |
| Battlespire L4_OLD | not-applied | Warning |
| Redguard ISLAND, plan world 1 | baked | Degraded (wrapped polygons) |
| Redguard map in world 27 or 28 (entry reader) | baked | Exact |
| Redguard HIDEOUT | not-applied | Warning |
| Redguard map without a readable WORLD.INI | not-applied, with the registry's status | Warning |
| Shadowkey zone, `game` | none (the reader's own rows) | as committed |
| any of the five, `none` | not-applied, "unlit export requested" | Information |

## 4. Stated approximations (stage 1)

The design's labels are kept. A5 (Blender node evaluation) belongs to stage 3 and does not apply.

- **A1.** One reference state per file; the Eye terms are dropped and named in the row: Arena's lantern and eye range,
  Battlespire's haze and under-water state, Redguard's haze. Shadowkey's view depth, grid bonus and fog are dropped by
  its existing stand-in and named in its own rows.
- **A2.** Arena: the 2,048 eye range is not applied in a static bake; every level light counts.
- **A3.** Per-pixel rows baked per triangle at the centroid: Arena floors under looks (b) and (c) (the bake's centroid,
  observed differences), Battlespire's lit planes (BMT's per-face rule, centroid-checked: L1 14,641 plane placements, 0
  differ, committed). The game is neither: GAME.EXE samples every 8 pixels, ACD.EXE's floors use nine knots.
- **A4.** Arena wall rows baked in their object-space linear (Perspective) form, where the game interpolates in screen
  space. Under look (a) every wall is one Constant row and A4 has no effect.
- **A9** (new label, staging). Arena look (a): ACD.EXE's near walk draws a wall within 500 of the eye as a checkerboard
  of rows acc >> 8 and (acc + 0x140) >> 8, rows 0 and 1 at distance 0; the export bakes a uniform row 0. Not drawn, as
  in the world view (its Approximations name it). The row's "Outcome Exact" for look (a) is exact to the program, not to
  the game, and the tests cannot see the difference: the evaluator they compare against leaves the dither out too.
- **A6.** Battlespire: HTBL-less textures inherit the previous ramp in BMT's first-use order (unchanged); solid color
  planes keep their read color.
- **A7.** A viewer that tone maps shifts the baked colors; the file states unlit display colors. Lit materials declare
  Nearest; a viewer that ignores the sampler blends neighboring colors.
- **Arena file size** (no design label): an Arena GLB or Blender package also carries the read's unreferenced
  programmed materials, their base images and legacy copies (2.1), so a viewer's material list shows default-palette
  materials no primitive draws, and under look (a) each texture becomes three images with identical pixels. Nothing is
  drawn differently; the added size is Open.
- **A8.** Redguard: one world per file. From the command line a map bakes under its plan world only; another world needs
  an export route for Maps entries (none in stage 1).

## 5. Open

The design's labels are kept; O1, O4 and O7 concern the Blender node graph (stage 3) and are not affected by stage 1.

- **O2.** Arena: variant counts per interior and the share of faces the level lights reach under look (b).
  `ArenaExportLightRetailTests`' census (explicit, Tool trait) prints them per retail interior level; it asserts only
  the committed 550 maps and 726 levels.
- **O3.** The split count on Arena walls under looks (b) and (c) (the same census prints a rows histogram per level);
  Shadowkey's is stage 2.
- **O5.** Arena city exteriors at night (lamps and water rows are State): only the default moment is designed, and no
  stage 1 route exports a Maps entry.
- **O6.** The rows the lantern gives at distance 0: settled by the staged code as row 0 for both radii
  (`LanternRow`, evaluated in `ArenaExportLightTests`); kept open until the owner sees look (a) beside the measured
  share (D1).

Opened by staging (new labels):

- **O8.** Arena maps of several levels export unlit: lighting them needs a per-level read and a composed document.
- **O9.** The light record is not in the GLB or the .blend (Shared R2).
- **O10.** Battlespire flats are counted without a proved bound until the FLAT submit's zero at +0x48 is traced; the
  observed differences of Battlespire and Redguard rows are reported as 0 and are not measurements.
- **O11.** No export route for an Arena or Redguard Maps entry (Arena exteriors at their sky moment, Redguard's other
  worlds); the readers accept one (`ArenaSceneExport` with a moment, `RedguardWorldTerrainLight.ExportReader`).
- **O12.** The GUI "Game light" checkbox waits for a GUI classic export.
- **O13.** Export routes that stay unlit and carry no light row, with no `--light` option: `classic level export`
  (Arena MIF or RMD through `ArenaLevelCommandSupport.Export`, Battlespire BS6 and Redguard RGM through
  `XnGineMeshGlbExporter.WriteScene`), `classic mesh export`, and `mesh convert` of a single Battlespire .3D or Redguard
  .3DC (`XnGineModelReader`, `Redguard3DcModelReader`: no lit reader in the model registry). Their output is the raw
  texels, as before this package.

## 6. Owner decisions (design section 10)

- **D1** Arena dungeons: stage 1 ships look (a), the recommendation, from one line; (b) and (c) are built and tested.
  Look (a) equals the unlit colors in an ordinary interior (NORMAL.LGT row 0 is the identity; FOG.LGT row 0 in a fog
  interior) and shows no torch: only looks (b) and (c) show the level's lights.
- **D2** Lit by default, unlit on request: applied (`--light game` default, `--light none`).
- **D3** Blender live light: stage 3; until then Blender files carry the same baked pixels as the GLB.
- **D4** Several moments in one GLB (`KHR_materials_variants`, R6): not staged; one state per file.
- **D5** Per-face or per-texel light for per-pixel rows: per face (A3).

# Backlog — The Elder Scrolls Adventures: Redguard (1998)

Created 2026-08-31 by the classic-backlog program (plan: `~/.claude/plans/i-d-like-to-begin-tingly-cat.md`).
Fourth TES-series vertical. Port sources: RGUnity/redguard-file-exporter (MIT verified, by UESP's
Daveh — .3D/.3DC/ROB/TEXBSI/WLD; SKIP its bundled LGPL DevIL) and redguard-unity **2023-2024 tags**
(MIT pure-C# parsers — current master P/Invokes a closed-source native `rgpre` lib, do not use).
redguard-mod-manager has NO license — RGM/RTX layout facts only, clean-room the code. Steam data
root: `E:\...\The Elder Scrolls Adventures Redguard\Redguard`; movies (.SMK) + all music (Redbook)
live only inside the CUE/BIN CD image.

## Open (research-recommended build order)

- [ ] Scape and flat follow-ups. The WLD layout and layer meanings are settled (RedguardWldFile, read off
      RG.EXE 2026-09-08: a 144-byte header, four tiles of 4 x 16,384-byte quarters assembled into four
      256 x 256 layers), and so are the engine's quad diagonal, flag rule, ground height, per-cell UVs, scatter
      gate and MPSF flat size, anchor and facing (RG-F1 to RG-F3, 2026-10-06,
      docs/formats/redguard-rg-exe-flats-and-scape-20261006.md), and RG.EXE's display chirality and MPOB and
      MPSO placement (RG-C1, 2026-10-06, docs/formats/xngine-display-chirality-20261006.md).
      ⛔ The 2026-09-05/06 "eight 128 x 256 layers from a 32-byte header" notes were nine rows and 22 bytes off
      (RedguardWldFile's remarks) and are SUPERSEDED; do not re-derive them or their layer-pairing statistics.
      File-level facts from them that still hold, re-measured 2026-10-07 under the real layout
      (TestOutput/xngine-chirality-docs-20261006/receipts/wld_file_facts.json): the whole 144-byte header (the
      old notes' 32 bytes plus 112 zeros), the level table, the four tile headers and the 16-byte `TULO`
      trailer (dwords 0x43C028, -1, 0x43735, uninterpreted) are byte-identical in all four files, so the
      worlds differ only in their layers; header dword 7 (+28) is 263,416, the length of everything before
      the trailer; and ISLAND.WLD and EXTPALAC.WLD differ by exactly two bytes, so the four files are three
      worlds plus a near-duplicate. ⛔ The old notes put those two bytes in "layer 7" and quoted the second one
      both as 247 and as 0xA7: both are in the SURFACE layer (layer 2) at diagonally adjacent cells
      (cellX 144, cellZ 135) and (cellX 143, cellZ 136), record 4 -> record 3 and record 4 -> 0xA7 (167:
      record 39, two quarter turns). ⛔ Their "263,432 = 256 x 256 x 4 is REFUTED" was wrong too: the file does hold four 256 x 256
      layers, plus its header, tables and tile headers.
      B6 (2026-10-10, docs/formats/redguard-rg-exe-scape-shading-20261010.md) settled the scape shading, the
      haze, the flat tint and light, the flat row order, the walk, the timer rate, the tile header's +4 word (the
      last loaded tile's), the MPOB Y alternative (a sinking offset on liquid for actors with attr_collide bit 2)
      and the draw modes (console-only). Open: the `.3DC` int16 delta expansion (it cannot change chirality);
      whether the map screen's blit target is the presented page; and B6's own leftovers (all but the walk not drawn yet):
      - the haze (per pixel by view-space z, 3,032 to 3,800 world units, linear within a span, through each
        world's HAZE.nnn; flats once by center depth): view dependent, the faithful view has no fog;
      - the statics' and objects' light (RG.EXE's model lighting was not traced; they keep lit materials);
      - the walk, LANDED 2026-10-10 (`TestOutput/classic-walk-metrics-20261010`, `RedguardWalkMotion`, the B6 doc's
        section 5): the eye at the camera target, 116.6875 above the feet (Cyrus's origin 62 plus SYSTEM.INI's
        target_offset_y), Cyrus's 24-unit radius from the 50-unit step to 128 above the feet, a floor more than 50 below
        a fall, and no full collision on any map; and the terrain only as a floor, LANDED 2026-10-10 (B13,
        `TestOutput/redguard-collision-composition-20261010`): a map with a terrain declares RG.EXE's terrain as its
        ground collision over `scene.terrain`, so the presenter leaves the terrain out of its geometry collision and
        walks the statics and objects with that body over RG.EXE's ground (the higher of the terrain, at any height, and
        a mesh within the step; ISLAND: the 130,050 terrain triangles covered; the start seats on the terrain at 680;
        MKBLG6 stops a walker 37 on; a 66-degree slope that walled the B6 walk after 4.65 units is now climbed). Open:
        slides 51.18 to 80.67 degrees (attribute bit 1; the composed walk stands on such terrain and on mesh faces up to
        60) and CollideUnder on class-1 terrain; the statics tested by spheres (104) or never (174); actors and ropes;
        swimming (swim_depth 40); the speeds, gravity and jump (not read; the Shared defaults as world units); which
        camera mode takes the attribute offsets (CYRUS: 105 above the feet);
      - animated textures (frame = timer / period at about 800 units per second; water records 0.17 to 0.18 s
        per frame), and the legacy builder's per-cell averaged normals (`RedguardTerrainMeshBuilder`, used by
        `classic level export` and the legacy pane), which the game never uses.
      Verify open: per-pixel haze was not emulated end to end; one #DE in 0x3647C2 (1 of 29,058 polygons); which
      camera mode takes the attribute offsets; RAHD +141; the face query 0x34FF60.
- [ ] Redguard demo (staged 2026-10-14) follow-ups after `a36952e2` (which reads the text
      database SYSTEM.INI's rtx_filename names, skips InstallShield's invalid placeholders in `_USER1.CAB` and
      refuses a 3dfx-tagged .3DC with the 3dfx reason): the demo is not detected as an install until
      `GameProfiles.cs`'s Redguard marker accepts `ENGLISH.RTX|ENGDEMO.RTX` (one line; the comment and the doc
      mentions in `ClassicModelInstall.cs` and `RedguardWorldDocumentSource.cs` with it), and `classic text <dir>`
      still opens ENGLISH.RTX (`RunText` should take `RedguardSystemIni.TextDatabaseName`). The Smacker routing does
      not reach the demo either (O-h of `TestOutput/smacker-presentation-20261016/`): it ships no SMK, and its one
      game executable, the 3dfx Rgfx.exe, forces SMACKYNOTHING (0x3FE040) and draws its own stretch and lines, so
      recognizing the demo goes with a decision on Rgfx.exe's look.
- Owner decision, October 16 at 11:43 PM Chicago: missing SYSTEM.INI uses line
  doubling (already implemented); posters use 256 MiB plus bounded flat-frame
  skipping (implementation and output review pending). This supersedes the owner
  default, ceiling and frame-selection questions below. Retail scanline brightness
  and visual acceptance remain separate. Preserve explicit INI
  scanline settings. See `docs/design/bmt-owner-feedback-20261016.md`.
- [ ] Movie follow-ups (`643caa04`; docs/formats/smacker-presentation-20261016.md section 7): the default when no
      SYSTEM.INI is found is RG.EXE's missing-key 0 (`RedguardSystemIni.SmkInterlaceWithoutSystemIni`, one constant;
      the retail installer and the launchers default to 1: owner call); Rgfx.exe's 3dfx look (Disc 1 only: a 2x
      hardware stretch and alpha-220 lines in palette entry 0's color, read and inferred, Glide not emulated); the
      subtitles (MENU.INI movie#_text, drawn into the back buffer after the movie copy); the gallery tile's caption
      and tooltip do not name the mode (the preview's status line does). Posters: Intro, Scene10 and Scene7 are
      larger than the 64 MiB poster ceiling and keep their glyph; raising it (256 MiB admits them, with the
      persistent thumbnail key following it; 512 MiB every corpus movie), Scene7's all-black frame-15 poster and the
      retail install's dimmer, banded black-line posters wait for the owner
      (`TestOutput/redguard-smk-posters-20261016/REPORT.txt`, Q1 to Q3).

## Done

- **Movies shown as RG.EXE shows them (2026-10-16, `643caa04`).** The eleven Disc 2 movies (640x240, header flag
  0x2, which is Y-INTERLACED: the flag names were swapped until then) are shown by the install's SYSTEM.INI
  [screen] SMK_interlace, read exactly as RG.EXE's 0x5D9FB reads it (`RedguardSystemIni.ReadInteger`, equal to
  RG.EXE's own code under emulation on 50 of 50 files): the retail install (Disc 1's extracted SYSTEM.INI, 1) draws
  black lines between the stored rows, the Steam install (0) every row twice, and the Play disc with no install in
  reach takes RG.EXE's missing-key 0 (line-doubled), said wherever the decision is shown. A movie's install comes
  from where it is (the install holding it; the Play disc by REDGUARD.EXE's own Intro.SMK probe plus
  FindRedguard.exe, then the nearest Redguard install beside it), never from its name. Bucket B
  (`SmackerPresentationRetailTests`): frame 20 of all eleven movies hashed against RG.EXE's own emulated buffers.
  Doc `docs/formats/smacker-presentation-20261016.md`; package `TestOutput/smacker-presentation-20261016/`.

- **World view terrain shaded and flats full-bright, as RG.EXE draws them (B6, 2026-10-10).** RG.EXE shades
  the scape one SHADE row per polygon: `world_ambient + floor(-(sun . n) x brightness / 2^31)` when the
  polygon faces the WORLD.INI world's sun, n its unnormalized right-hand normal in world units, the raw texel
  at row 63 or more (0x364EC6, 0x36C440, 0x36C060; verified 27,778 of 29,058 emulated polygons exact, 28,926
  within one row). The light is keyed by the WORLD.INI world, not the WLD. Explore > Maps and
  `render classic-world` draw each Redguard document's terrain under its own world (a map's entry under its
  first registering world, the default), as one unlit texture variant per (record, row) through the world's
  SHADE.nnn and palette (ISLAND world 1: 980 variants, flat ground row 61; world 28: 1,279, row 26), and every
  flat unlit in every read (a sun saturates a flat's light: 600 of 600 emulated). ⚠ RG.EXE's 32-bit product
  wraps for 107 polygons on ISLAND world 1 and 107 on HIDEOUT world 17 (the cx = 0 border wall and one at
  (4, 0)), where it reads memory below the SHADE table: BMT draws those unshaded, the unwrapped value.
  ⛔ The terrain's two triangles are shaded one by one: one averaged normal per quad (the legacy builder's
  display normal) scores 6,969 of 14,144 split polygons against 13,724. Conversions keep the raw texels.
  Code: `RedguardScapeShading`, `RedguardScapeLight`, `RedguardShadeTable`, `RedguardScapeShadeCensus`,
  `RedguardSceneTerrainShading`, `RedguardWorldTerrainLight`; staging `TestOutput/redguard-lit-terrain-20261010/`.

- **Assets pane single-mesh previews textured, ROB export textured, `.3DC` admitted (2026-10-09).**
  A `.ROB` segment is parsed through its archive at its index (what `classic mesh export` reads) and
  textured through `RedguardTextureResolver` in its MAP's palette (`RedguardLevelLoader.ResolveArchivePalette`:
  the archive stem is the map stem, so ISLAND.ROB takes world 1's `island.COL`); a loose `3dart\*.3D` takes
  the STANDALONE rule (`ResolveStandalonePalette`: the first WORLD.INI world naming a palette that exists,
  world 0's `sunset.COL` on retail, else `art_pal.col`). Which palette RG.EXE uses outside a map is NOT
  established, so the loader knows no game-wide default; every choice states its clause and the pane shows it
  as a SourceNote (`palette island.COL, the palette WORLD.INI world 1 declares (the world registering ISLAND)`).
  The private map rule is now the internal, documented `ResolvePalette`, and `OpenTextures` is the one way a
  resolver is built, so `classic level export`, `classic mesh export` and both GUI panes decode one way.
  ⛔ `classic mesh export` on a ROB segment wrote every mesh BARE with "untextured: Redguard's textures live
  in the undecoded TEXTURE.### / TEXBSI art" until 2026-10-09, a reason stale since the resolver landed on
  2026-09-08. Pinned on ISLAND.ROB `GSWORD3A`: 15 quads + 10 triangles over TEXTURE.500 records 21 to 25, five
  resolutions, all from the software art. A `.3DC` is admitted to the pane in its keyframe pose through the
  tiling gate (`RedguardMeshLibrary.TryParseLoose`), untextured (UVs undecoded), with
  `Redguard3DcFile.KeyframePoseNote` shown by the pane and printed by the CLI's export, so neither claims a
  textured `.3DC`. ⚠ Not textured "approximately" with reference UVs as the LEVEL pane draws a placeholder
  `.3DC`: the single-mesh CLI export is untextured, and the pane follows the export.

- **RG.EXE display chirality and placement (RG-C1, 2026-10-06): SETTLED.** RG.EXE displays its native
  frame (+X right, +Y down, +Z into the screen) RIGHT-HANDED: positive view and projector scales at every
  caller, rows drawn and presented in order, the composite native-to-screen determinant positive on 233/233
  emulated trials, and the engine's own face path drawing 60/60 front faces through the true projector and
  0/60 through an x- or y-mirrored one. The one inferred link is the display's top-left origin, backed by
  MAPMAP.GXA and rgmap.gxa decoding upright through the same row table and present path.
  ⛔ So every Redguard document BMT wrote before the fix was the game's MIRROR IMAGE: standalone `.3D` and
  `.3DC` through the shared reader's (X, -Y, Z), the legacy exports, and the staged S2 scene, which was
  exactly F w (F = diag(1, -1, 1)) on all 27 maps. Fixed the same day by one rule for every XnGine game:
  the half turn Q = diag(1, -1, -1) in the reader (faces in stored corner order) and in every scene
  (placements Q M Q). ⚑ The in-game map screen (`FUN_000690C6`) draws +X right and +Z up: the ISLAND land
  correlates 0.554 with the drawn island unfitted, best proper 0.639, best mirrored 0.423 and 0.435.
  Placement, read and emulated: MPOB is Ry(-y) Rx(-x) Rz(-z) with 11-bit angles (`FUN_00082FC2`, 3,147/3,147)
  placed at 256 (pos >> 8); MPSO is world = M n + 256 P with the nine words row-major and untransposed
  (memcpy 0x92CDA..0x92CEE). docs/formats/xngine-display-chirality-20261006.md.

- **`.3DC` animated meshes (2026-09-06): SOLVED and SHIPPED, retail-verified — 147/147 tile
  exactly.** `Core/Formats/Redguard/Redguard3dcFile` + a `classic mesh info|export` route that runs
  BEFORE the loose `.3D` path. Original RE: the MIT reference could not solve this and says so in
  its own comments ("Some old 3DC files have a different vertex start offset for some unknown
  reason"), so nothing is ported.
  ⚑ **A `.3DC` is an ordinary XnGine mesh whose GEOMETRY IS A STACK OF POSES.** The 64-byte header
  and the plane list are byte-for-byte Daggerfall’s — which is exactly the trap: a `.3DC` parses
  as a `.3D` with NO error and returns the wrong points, because the header’s point/normal/
  plane-data offsets at +48/+52/+24 are **frame 1’s**, not the mesh’s. (Pinned by a retail test
  that asserts the two readings DISAGREE and that the `.3D` reading equals frame 1.)
  - Header +20 → the frame block (64 on 147/147, i.e. straight after the header). Its dword 0 is
    the frame table’s own offset (88 on 147/147); its **dword 2 is the length of one unaccounted
    region** — which is all the reference’s `endFaceData + u3` rule ever was. That rule works only
    when the region happens to sit between the face list and the frames; when it sits at EOF
    instead the rule lands mid-pose. That is the whole of the "unknown reason".
  - Frame table: `nframes` records of **3 dwords (110 files) or 4 (37)** —
    `(vertexOffset, normalOffset, planeDataOffset[, unknown])`.
  - Frame 0 is a KEYFRAME of int32 triples. Later frames are int32 poses again (the same 37) or
    **int16 deltas ADDED TO THE KEYFRAME** (110). ⚠ Not accumulated frame-to-frame: measured on all
    91 files with ≥10 frames, accumulating makes the mesh drift in every one. Narrow files also
    halve the other two blocks (normals `nfaces*4`, plane data `nfaces*12`).
  - ⚑ The record width PREDICTS the frame width on 147/147 (4 dwords ⇒ int32 poses). It only picks
    which reading to try first; the tiling is what accepts one.
  ⛔ **Do NOT gate acceptance on the header Radius.** It reproduces as max-distance-from-origin on
  all **52/52** static `.3D` controls (the rival bbox-diagonal reading gets 3/52, so the control
  does discriminate *there*) — but a `.3DC` holds up to 228 poses, so "some frame matches within
  2%" happens by chance, and it accepts only 26/147 on the correct frame 0. **Acceptance is EXACT
  TILING**: header + frame block + face list + every frame’s three blocks must cover the file with
  no overlap, leaving only the one declared region. 147/147 satisfy it; 1 file has no gap at all
  and the other 146 match the declared length exactly.
  ⛔ Also refuted along the way, do not re-chase: a plain-int32-triple window satisfying the radius
  exists NOWHERE in the file for 98/147 (the poses are there, the oracle is just too weak), and a
  ±400-vertex sweep around the reference’s base solves only 34/147.
  Normals are COMPUTED (Newell, scaled to the format’s 256 = 1.0) — a `.3DC` stores no normal list
  a `.3D` reader could use; the narrow files give each plane four bytes per frame, not twelve.
  Open: what the 4th frame-record dword holds, and what occupies the unaccounted region.

- **fxart TEXBSI 3dfx textures (2026-09-05): SHIPPED — and reachable at last.**
  `Core/Formats/Redguard/RedguardTexBsiFile` + a `sprite` arm (TEXBSI.### resolves to
  `--game redguard` by name, like Daggerfall's TEXTURE.nnn). Ported from the MIT exporter's
  `RedguardTexBsiFile.{h,cpp}`, credited.
  ⚠⚠ **Getting to the data was the hard part: Redguard Disc 1 is an InstallShield 5 CD.** The ISO
  tree is just `DATA1.CAB` (307 MB) + drivers, so `fxart` needed the cabinet reader (see below).
  Format — the house IFF style yet again: a file is IMAGES until a **nine-NUL name terminates it**;
  each image = 9-byte NUL-padded name + **LE u32** body size + subrecords (4-char tag + **BE u32**
  length) ending `"END "`. Exactly two shapes: `BSIF BHDR DATA END` (5,546 stills, no palette of
  their own) and `IFHD BHDR CMAP DATA END` (56 with a 6-bit VGA palette, 55 of them animated).
  `BHDR` (26 B): u16 x@0, y@2, width@4, height@6, …, **frameCount@14** (NOT @16 — that is an
  unknown word, and using it walks pixels as offsets). A still's DATA is exactly width x height.
  An animated DATA opens with **height x frameCount LE u32 ROW offsets** relative to the payload,
  each row `width` bytes — frames share rows, which is the compression.
  **415/415 files tile exactly: 5,602 images, 1,132 distinct sizes from 1x1 to 256x256, and all
  32,135 animated rows land inside their payload.**
  ⚠ Two REFERENCE BUGS, both measured: it reads the row table with
  `fread(data, 1, height * frameCount)` into a dword vector — a quarter of the bytes; and it takes
  the row-table path for every IFHD image, but TEXBSI.357's fourth image is IFHD with frameCount 1
  and a plain width x height DATA. This reader reads `height * frameCount * 4` and dispatches on
  the frame count.

- **InstallShield 5 cabinet reader (2026-09-05): SHIPPED.** `Core/Formats/InstallShield/
  InstallShieldCabinet` + `InstallShieldBackend` in the probe chain (step 3c, magic `ISc(`),
  ported from twogood/unshield (MIT), credited. Redguard Disc 1's `DATA1.CAB` lists **1,666**
  entries and extracts **1,664 files / 481 MB** — the whole install, including the 415 `fxart`
  TEXBSI sets the Steam release omits. **Oracle-verified**: WORLD.INI, ENGLISH.RTX (184 MB),
  maps/ISLAND.RGM, 3dart/BELLTOWR.ROB and sound/MAIN.SFX all extract BYTE-IDENTICAL to the same
  files in the Steam install. Extracted tree: `Sample/Builds/The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)/Disc 1 (Install)/extracted/`.

- **CD image pipeline (2026-09-05): SHIPPED.** `Core/Formats/DiscImage/` (ported from NeversoftMultitool,
  MIT, commit 314bc9e0 — CUE/BIN raw-2352 + ISO9660 + CD-DA, credited) behind the `archive` seam:
  `archive list|extract|info|find|inspect` work on `.cue`, raw `.bin` and `.iso`; Redbook tracks
  list as `audio/trackNN.wav` and extract as 44.1 kHz stereo WAV. Discs staged as CUE/BIN under
  `the Redguard and Battlespire disc builds under `Sample/Builds/``.
  ⚠⚠ **Redguard Disc 1 is an INSTALLSHIELD CD**: its ISO9660 tree is `DATA1.CAB` (307,051,378 B,
  magic `ISc(`, version 0x01000004 = InstallShield 5) + `DATA.TAG` + Voodoo drivers + `SETUP.EXE`.
  The game tree — and the 3dfx `fxart` — is INSIDE the cabinet, which is why the byte-scan found
  415 `TEXBSI` strings but the ISO listing has none. Extracted ISO tree: `Sample/Builds/
  Redguard_Disc1_iso/`. Disc 2 = 11 `.SMK` + Redbook tracks 2-7 (SIX, not seven); Battlespire's
  disc = data + tracks 2-8 (SEVEN, not eight). Retail-pinned.
- **`3dart\TEXTURE.###` software textures (2026-09-05): NO CODE NEEDED — it is Daggerfall's TEXTURE
  container** (26-byte header + 20-byte record directory + image data), and the existing
  `DaggerfallTextureFile` parses **415 of the 418** retail files (retail-pinned).
  ⚑ The three it refuses are **TEXTURE.215/217/436 — the same three malformed archives Daggerfall
  ships and the reference also refuses.** Engine lineage, not a reader defect; pinned by name. `sprite render -g
  daggerfall` renders them; MPSF's `archive*128+record` flat packing is that convention too.
  ⚠ An earlier note here said "original RE required" — wrong; nobody had tried the Daggerfall
  reader. TEXTURE.000/001 are the 128-record solid-colour/palette tables.

- **ENGLISH.RTX text + speech database (2026-09-05): SHIPPED, retail-verified.**
  `Core/Formats/Redguard/RedguardRtxFile` (index-driven; never holds the 184 MB) +
  `RedguardTextRecordSource` (`RTXT` domain 0x33, 4,866 records, tag hashed via `ClassicNameHash`)
  + `classic text` arm + `audio decode|info` arms (`-e <tag>`, `--all` → `rtx_NNNN_tag.wav`).
  House IFF again with an index bolted on: records `tag + BE u32 len + payload` tile [0, "END ")
  with ZERO gaps (4,866 records); then `count × (tag, LE payloadOffset, LE length)` in NO
  meaningful order; then `RNAV + LE indexOffset + LE count` — `indexOffset + 12·count + 12 ==
  fileLength` exactly. Payload = BE u16 kind (0x0001 voiced / 0x0000 text) + LE u32 textLen + the
  on-screen line + [27-byte PCM header shared with MAIN.SFX (`RedguardPcmHeader`) + samples];
  `6 + textLen + 27 + pcmLen == recordLen` on every voiced record. **The "names" ARE the game's
  text** ("GET BACK IN YOUR JAR, YOU FILTHY LITTLE THING."). 3,933 voiced (275 min), 933 text-only;
  4,159 of the 4,168 distinct RASC `07 cccc` script labels resolve to RTX tags.
  ⚠ **Speech is 8-bit unsigned at 11,025 Hz for 3,901 of 3,933 lines** (32 are 16-bit, 37 at
  22,050) — the reverse of the earlier note here that guessed 16-bit/22,050 from MAIN.SFX's
  first record. The per-record depth flag decides; never assume from a sibling file.
  ⚠ Tags contain `#`, `?`, `$` — invalid in Windows file names, hence `rtx_NNNN_tag.wav`.

- **WLD exterior terrain: layout, meanings and engine rules SETTLED.** `Core/Formats/Redguard/RedguardWldFile`
  (read off RG.EXE 2026-09-08) + `classic map info|export` (`<stem>_height`, `<stem>_surface[_index]`, and
  `<stem>_scatter` only when layer 1 holds anything, never on retail). All 4 files are exactly 263,432 B.
  ⚠ The MIT exporter does NOT read WLD (an earlier note here said it did). RG-F2 (2026-10-06, capstone + unicorn):
  every quad is drawn and walked on its (cx, cz)-(cx+1, cz+1) diagonal (FUN_003600E5, FUN_00351128); the
  loader ORs bit 7 into every nonplanar cell and never clears it (0x34FD63), so the stored bit is NOT stale;
  the ground is the plane of that triangle, not a bilinear patch (up to 344 units apart); each cell shows
  texels 1..63 of its 64 x 64 record, turned exactly as RedguardTerrainMeshBuilder turns it; scatter flats
  draw only when the tile header's u16 at +4 exceeds 1 (0 on all 16 retail tiles).
  ⚑ Owner ruling 2026-10-07: RedguardTerrainMeshBuilder itself now applies the 1..63 texel span and RG.EXE's
  winding, (a, d, c) and (a, c, b) with the right-hand normal up, read from FUN_003600E5's window triangles
  (i, i+0x180, i+0x18C) and (i, i+0x18C, i+0xC), where 0xC is cx + 1 and 0x180 is cz + 1. The S2 scene reader's
  copies of both rules were dropped in the same change, so S2's terrain is byte-identical.
  The GUI's 3D pane and the `classic level export --png` preview back-face cull the terrain, and before the change
  they culled its upper side; the GLB's materials are double-sided, and it gains the span and the winding.
  RE re-check and staging: TestOutput/redguard-terrain-builder-20261007/.
  ⛔ This entry first recorded (2026-09-05) a 32-byte header and eight 128 x 256 layers; that reading was
  nine rows and 22 bytes off and is superseded (see the open scape item).

- **RGM map databases → records (2026-09-05): SHIPPED, retail-verified.** `Core/Formats/Redguard/
  RedguardRgmFile` + `Core/Formats/Classic/RedguardMapRecordSource` (`RMAP` domain 0x31, `ROBJ`
  domain 0x32) + `ClassicNameHash`. `stats <root>` = 29 RWLD + 27 RMAP + 1,664 ROBJ;
  `show BELLTOWR_BELL` gives label, script size, first placement (2080, -750, 2292), mesh BELL
  resolved in BELLTOWR.ROB. Full measured spec: `docs/research/redguard_rgm_format.md` — 23 chunks,
  every one tiling 27/27, purposes from RG.EXE's own log strings and SOUP386.DEF.
  Retail pins: 1,664 objects (the same 24 engine objects open every table), 3,147 placements
  (1,552 with a mesh — **100% resolve in the map's own ROB**, as do all 4,161 MPSO statics and all
  29 rope links), 1,925 lights, 956 flats, 215 markers, 108 nav graphs / 4,323 nodes / 93,780
  routes with **route cost == ⌊3-D distance⌋ on every route**, 1,107 animation-mesh entries,
  8 collision spheres. Every FormID unique across the 1,720 Redguard records.
  ⚑ **Map identity is a NAME HASH** (`ClassicNameHash`, FNV-1a, case-folded): WORLD.INI registers
  ISLAND three times and HIDEOUT never, so the world index cannot key a map; collisions throw
  rather than renumber, and the retail test pins uniqueness.
  ⚠ Exits are MPOB type-2 `ENT*/EXT*` markers, NOT RAEX (which is the actor combat side table).
  ⚠ MPMK is TWO arrays (12n positions + n flags), not 13-byte records. ⚠ RAHD records start at
  +8; a +4 frame shifts every field name by 4. Open, parsed as spans only: RASC opcodes, RAAT/
  RAEX semantics, RAGR command kinds.
  ⚑ MPOB and MPSO placement are READ FROM RG.EXE (RG-C1, 2026-10-06; they were open, the MPOB rotation unit
  "2048/turn by analogy, unproven in-file"): MPOB angles are masked to 11 bits (2,048 per turn) and built as
  M = Ry(-y) Rx(-x) Rz(-z) (`FUN_00082FC2`, 3,147/3,147 emulated), placed at 256 (pos >> 8); MPSO's nine
  words are row-major and drawn as world = M n + 256 P. ⚑ MPSF flats (RG-F1, 2026-10-06): RG.EXE draws each
  at (256 + the TEXTURE record header's i16 at +0x18) & 0xFFFF native units per texel on both axes, centered
  on the position, as a camera-plane billboard locked about the vertical; the FLAT chunk is loaded but never
  consulted (its lookup FUN_00010AC8 is unreferenced).

- **MAIN.SFX effect bank (2026-09-05): SHIPPED, retail-verified.** `Core/Formats/Redguard/RedguardSfxFile`
  + `audio decode|info` arms (`-e` is a 0-based INDEX — the bank stores no names; `--all` writes
  `sfx_NNN.wav`). Original RE; the MIT exporter has no reader. Same IFF house style as ROB/GXA:
  `FXHD` (32-char banner `"Conveted by SoupFX"` — the game's own typo — + LE **u32** count 118)
  + `FXDT` + `"END "`; 8+36+8+4,514,715+4 == 4,514,771 exactly. Records are a **27-byte header
  with the length at the UNALIGNED +22** (a sweep of every header size 12..48 x every length offset
  yields exactly ONE tiling) + samples; rate LE u32 @8 (11,025 or 22,050).
  ⚑ **Depth is PER RECORD, dword @4: 0 = 8-bit unsigned, 1 = 16-bit signed LE.** 105 x 16-bit,
  13 x 8-bit. Caught by 5 records having an ODD byte length — impossible for 16-bit — and confirmed
  three ways: all 5 are @4=0, their silence byte is 0x80 (means 125-136), and dword @0 is 0 exactly
  for the 13. Smoothness (mean |delta| / range) decides each: 4.3% vs 42.5% on record 0 as 16 vs 8.
  Both depths are already WAV's own conventions, so samples go into the WAV verbatim.
  ⚠ An earlier note here said "16-bit signed" for the whole bank — measured on record 0 only. The
  retail test now pins the split by count, parity, silence byte and format word.

- **GXA images (2026-09-04): SHIPPED, retail-verified, visually confirmed.**
  `Core/Formats/Redguard/RedguardGxaFile` + a `sprite` arm, so `sprite render|info` handles them and
  `--game redguard|rg` is selectable. **Original RE — the MIT exporter has no GXA reader.**
  IFF-style and mixed-endian like ROB: 4-char tag + **BIG-endian u32 length** + payload, always
  `BMHD`, `BPAL`, `BBMP`, then a 4-byte `"END "` (63 of 65 files; 2 have no terminator).
  - `BMHD` (34 B): a 32-char ASCII banner, always `"GXlib image conversion"`, then a **little-endian
    u16 image count**.
  - `BPAL` (768 B): 256 x RGB, components top out at **63 on every file** -> 6-bit VGA, so it goes
    through the shared `Palette.FromVga6Bit`. No new palette code.
  - `BBMP`: that many frames back to back, each an 18-byte header (u16 form, u16 width, u16 height,
    then 12 bytes zero except a form byte at +10) followed by width x height 8-bit indices.
  **65 retail files; 60 tile exactly for 320 frames** — 640x480 location art down to 15x15 icons.
  CATACOMB.GXA renders as the Stros M'Kai parchment map, compass rose and coastline legible.
  ⚠ Two files (GXICONS, gui) write BBMP's BE length as the ABSOLUTE offset of `"END "` (fileLength - 4)
  rather than a payload length — accepted exactly, nothing looser; gui is then fully raw.
  ⚠ The other 5 (GXICONS, INVBACK, INVMASK, pickblob, snuff) declare frames whose pixels do not
  fit their dimensions — a **compressed frame form**, flagged by the header's +10 byte being
  non-zero. The reader reports those as `CompressedFrames` instead of walking into the next frame's
  bytes and emitting garbage for everything after. Decoding that form is the remaining GXA work.
  ⚑ Frame sizes VARY within a file (GXICONS), so the walk must step by each frame's own dimensions
  rather than a single stride.

- **ROB per-map object archives (2026-09-04): SHIPPED, retail-verified.**
  `Core/Formats/Redguard/RedguardRobParser` + `RedguardRobMeshArchive` +
  `Core/Formats/Archives/RedguardRobBackend` behind the `IArchiveBackend` seam, so the whole
  `archive` group works on a `.ROB` for free, and `classic mesh info/export` routes through it.
  Structure ported from `3DFileTest/Common/RedguardRobFile.{h,cpp}` (MIT).
  **Chunked and mixed-endian — the plan's "LE values, BE chunk lengths" note is literally true:**
  `"OARC"` + BE u32 length 4 + LE u32 segment count + `"OARD"` + BE u32 body length, then the
  segments, then a 4-byte `"END "` terminator. Header + OARD body + 4 == file length on **41/41**.
  Each segment is an 80-byte header (`OffsetNextSegment`, 8-byte NUL-padded name, type word 0 or
  512, fifteen unidentified dwords, `Size` last) followed immediately by its payload;
  `OffsetNextSegment == 80 + Size` on every one of the 5,870 segments, so the reference's
  sequential walk and the pointer walk are the same walk.
  Retail census: 5,870 segments, 1,203 empty placeholders that still carry names, names unique
  within an archive, 3,850 of them filling the 8-byte field with no terminator (the type word's
  zero low byte ends them). **All 4,667 non-empty payloads are plain uncompressed `.3D` meshes**
  and all 4,667 parse — 245,535 planes — with Redguard's 8-byte plane header.
  ⚠ **Nothing in a ROB is compressed.** `GR_COMP` is a mesh name that happens to lead 39 of the 41
  archives; an earlier note here read it as a compression marker and a still earlier one read the
  dword at +16 as an ID rather than the OARD chunk length. Both were wrong.
  ⚑ **A `v2.6` version tag does NOT mean the unsolved `.3DC` layout** — 217 ROB payloads carry it
  and every one reproduces its planes' stored normals from `OffsetVertexCoors`, which is exactly
  what a `.3DC` does not do. Whatever distinguishes a `.3DC` is not the version tag.
  ⚠ ROB is deliberately NOT in the profile's `ClassicArchiveGlobs`: segment names are unique only
  within an archive (`GR_COMP` appears in 39), so mounting all 41 into one layered VFS would
  collide. It is a mesh-pipeline container, not a general-purpose archive.

- WORLD.INI master registry (2026-09-04): `Core/Formats/Redguard/RedguardWorldIni` +
  `RedguardRecordSource` (`RWLD`, domain 0x30) + the `ClassicGameAnalyzer` Redguard arm.
  **Retail-verified: `stats <root>` = 29 RWLD records; `show ISLAND` gives its map/terrain/palette/
  sky with presence flags, its Redbook track and all 70-key registry data.** Measured shape:
  18,913 bytes, 672 CRLF lines, pure ASCII, one `[world]` section, 4 loose keys, 70 indexed keys.

- `.3D` meshes (2026-09-04): all 52 read correctly through the shared XnGine reader once the
  layout is resolved by owning game; `classic mesh info` reports sane geometry.
- COL palettes (2026-09-04): **no code needed.** All 18 `.COL` files under `3dart/` are the same
  776-byte, magic-`0xB123`, version-0, 8-bit form the shared `Palette` reader already loads for
  Arena and Daggerfall. Pinned by a Bucket-B test rather than reimplemented. (`art_pal.col` shares
  Daggerfall's filename outright.)

- ⚠⚠ **`3dart` is the SOFTWARE renderer's art; `fxart` is the 3dfx (Voodoo) one** (USER, 2026-09-04).
  The Steam build runs software, so it ships `3dart` and no `fxart` at all. The UESP "TEXBSI File
  Format" page documents the **fxart** files, which is why its 9-byte-name / BSIF / IFHD / BHDR
  layout does not parse against `3dart\TEXTURE.###` — they are different formats for different
  renderers, not a broken reader.
- `3dart\TEXTURE.###` measured shape so far: u16 LE count at offset 0, then a name field, then
  variable-size image structures (so no fixed stride). ⚠ **TEXTURE.000 is atypical** — it is a
  "Solid Colors A" table of 128 x 20-byte records (26 + 128*20 = 2,586 bytes exactly) and must not
  be used to generalise the format; a fixed-stride rule fitted only 126 of 418 files.

- ⚠⚠ **Original media (supplied 2026-09-04, redump CUE/BIN, now the Redguard/Battlespire disc builds under `Sample/Builds/`) is where the
  3dfx art and the music live.** Byte-scan of the data tracks:
  **Disc 1 (Install, 373 MB)** = the game tree — 415 `TEXBSI`, 417 `TEXTURE.`, plus `fxart`/`3dart`,
  `WORLD.INI`, `.RGM`, `.ROB`, `.3DC`. **Disc 2 (Play, Track 1 550 MB)** = movies only — 11 `.SMK`
  (Smacker, RAD Game Tools) and NONE of the game-data strings; its Tracks 2-8 are the Redbook audio.
  So TEXBSI work needs Disc 1 and the movie/music work needs Disc 2.
  ⚠ An earlier note here said TEXBSI was unreachable — that was measured against the STEAM
  `REDGUARD.bin` only, and is wrong for the original media.

- ⚠⚠ **Redguard meshes use Daggerfall's 8-BYTE plane header, not Battlespire's 10** — measured
  2026-09-04 across all 199 (52 `.3D` v2.7, 120 `.3DC` v2.6, 27 `.3DC` v2.7): every one tiles at 8
  bytes and NOT ONE tiles at 10, 12, 14 or 16. The `v2.7` tag is shared with Battlespire and means
  nothing; the layout follows the SOURCE GAME. `classic mesh` therefore resolves the layout by
  walking up to the owning install (`ClassicGameLocator.DetectRootForFile`) rather than trusting the
  `.3D` extension, which previously sent every loose `.3D` down the Battlespire path and made
  Redguard meshes fail outright.

## Known traps

- ⚠⚠ **WORLD.INI indices are NOT contiguous** — 9, 10 and 16 are absent and 99 exists, so a reader
  must key by the bracket value and never by position.
- ⚠⚠ **131 of the 232 file-valued entries are NOT SHIPPED, and the split is by KIND:** every
  `.GXA` (36), `.RGM` (29), `.COL` (29) and `.WLD` (7) reference resolves, while every `.NOO` node
  map (119) and `.BSI` sprite (12) is absent — from the install tree AND from the `.ROB` archives.
  Treat a node-map or sky-sprite reference as a name only, never as a file to open. (`.BSI` is
  Battlespire's image extension — engine lineage showing through.)
- `world_node_mapN` runs to 32, so the keys must sort NUMERICALLY; an ordinal sort puts 10 before 2.
- Only the 7 outdoor worlds declare `world_world` (terrain) and `world_sky`; the other 22 are
  interiors and must answer null rather than throw.
- ROB is SOLVED (see Done). Its one live trap: `GR_COMP` is a mesh NAME, not a compression
  marker — nothing inside a ROB is compressed.

## Documented-unknown (park unless USER asks)

- maps/*.PVO (likely precomputed visibility) — no documentation anywhere.
- REDGUARD.SWG / redguard.swx / sound/STATE.RST saves — black boxes.
- WORLD.INI references maps/*.noo files absent from the HDD install (CD-only or vestigial).

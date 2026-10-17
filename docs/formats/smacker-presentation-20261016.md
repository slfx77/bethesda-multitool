# Smacker movies as Redguard and Battlespire show them, read from RG.EXE and GAME.EXE (2026-10-16)

**Sources.**
- **Investigator:** `TestOutput/smacker-interlace-re-20261015/REPORT.txt` (its scripts, listings and census under
  `scripts/` and `out/`).
- **Binding verifier:** `TestOutput/smacker-interlace-re-20261015-verify/VERDICT.txt`: its own LE loader, unicorn
  harness and ffmpeg 9.0.2 oracle; the investigator's scripts were never opened. Every claim is confirmed (some refined,
  strengthened or extended) except V-11, JUMP.SMK's colors, which is CORRECTED, and one corrected detail in V-12
  (Battlespire's present). Its section 2 is the rule set below.
- **Implementation:** `643caa04`, package `TestOutput/smacker-presentation-20261016/` (NOTES section 3: the deviations
  D1 to D13; section 7: the open items O-a to O-h; section 9: the review fixes R0 to R8).
- **Labels** (the reports'): Read, from the executable's code; Emulated, the executable's own code under unicorn;
  Measured, counted on files; Inferred. Addresses are linear addresses in the LE image as the objects load (RG.EXE's
  objects at 0x10000, 0x120000, 0x370000 and 0x4C0000); Battlespire addresses are the Steam GAME.EXE's, the CD build's
  in parentheses.

**Verdict.** Smacker header flag 0x2 is Y-INTERLACED and 0x4 Y-DOUBLED (BMT had the two names swapped). A player can
force either mode through its SmackOpen flags, and each game does something of its own: Redguard's RG.EXE ignores the
header and shows every movie black-line interlaced when SYSTEM.INI [screen] SMK_interlace is non-zero and line-doubled
when it is zero; Battlespire's GAME.EXE line-doubles both Y flags (chop2 by its own row copy) and shows a movie without
one as stored. Any other source follows RAD's header meaning. The per-game row-layout rule matches the four measured 640x240 populations
in section 5. Battlespire's color-fidelity exceptions, including JUMP.SMK, remain open (sections 4 and 7).

## 1. The movies [MEASURED]

| Game | Movies | Stored | Header Y bits | Frames |
|---|---|---|---|---|
| Redguard (Disc 2, the Play disc; the Steam REDGUARD.bin) | A_ruins1, A_ruins2, B_ruins1, B_ruins2, C_ruins1, C_ruins2, Intro, SCENE3, Scene10, Scene7, WIN | 640x240 | 0x2 | 26,028 in all |
| Battlespire (the CD's videos folder; the Steam Battlespire.bin) | chop2 | 640x240 | 0x2 | 80 |
| | female, male | 640x240 | 0x4 | 1,791 each |
| | story | 640x240 | 0x4 | 2,371 |
| | ANCHORS | 640x480 | 0 | 101 |
| | JUMP | 640x480 | 0 | 46 |

The Steam CD images hold every one of the 17 movies as a contiguous extent equal to the retail file over the whole file
(verifier V-1). RG.EXE and the 3dfx Rgfx.exe link Smacker 3.2b, both GAME.EXE builds Smacker 3.0k.

## 2. The Y bits in RAD's library [READ, EMULATED]

SmackOpen's Y block is the same instruction sequence in all four executables (RG.EXE 0xCDE04..0xCDF57; GAME.EXE Steam
0x861A1..0x862F4, CD 0x85531..0x85684; Rgfx.exe 0xF4F84..0xF50D7; verifier V-4):

- The stored open flags are `flags & 0xFFC01FFF`: the track bits and the Y bits 0x300000 are cleared.
- `flags & 0x300000`: 0x100000 sets the header's Y bits to 2, 0x200000 sets them to 4, 0x300000 clears them, 0 leaves
  the file's own.
- Then the header's Y bits: 2 sets private flag 0x10, 4 sets 0x20, 0 or 6 neither, and either private flag doubles
  `Smack->Height`. A header value of 6 gets no Y mode and no doubling (no retail file has 6).
- SmackToBuffer (0xCC0A2..0xCC0E5, verifier V-5): under 0x10 it writes Height / 2 rows at twice the pitch, so every
  other buffer row and never the odd ones; under 0x20 it writes Height / 2 rows through the doubled block writers
  (0x112C60..0x112CC4), each block row twice on consecutive buffer rows.
- Emulated with a write hook (A_ruins1 and Intro, frames 0 to 2; verifier V-6): open flags 0x1FE040 write 240 rows,
  all even; 0x2FE040 480 contiguous rows; the control 0x0FE040 (no Y override) 240 even rows; 0x3FE040 240 contiguous
  rows 0 to 239.

So header bit 1 (0x2) is Y-interlaced and bit 2 (0x4) Y-doubled, the names MultimediaWiki's Smacker header page gives
too; BMT's `SmackerFile` had `FlagYDoubled = 2` and `FlagYInterlaced = 4` (verifier V-15).

## 3. Redguard: RG.EXE [READ, EMULATED, MEASURED]

- **The setting.** The Smacker init 0xA2901 reads SYSTEM.INI [screen] SMK_interlace through the INI integer reader
  0x5D9FB into the word [0x3AADCE] (0xA29B0..0xA29C4). The movie open 0xA2EBB tests that word (0xA2EDB): non-zero passes
  SmackOpen 0x1FE040 (Y-interlaced), zero 0x2FE040 (Y-doubled). SmackOpen 0xCD730 has exactly these two callers, so the
  file's own flag never matters (verifier V-2).
- **The reader** (emulated with only the game's file layer stubbed; verifier V-3): the section and the key compare
  ASCII case-insensitively (0xB5179), and a later [screen] section is searched too (0x8583C); `true`, `yes` and `on`
  read 1, `false`, `no` and `off` 0 (0x5DC70), anything else C `atoi` (0xB7F1E); a missing section, key or value reads
  0 (0x5DA32, 0x5DAF1, 0x5DAA4). Only the low 16 bits count (the word store 0xA29C4 and the word compare 0xA2EDB), so
  65536 plays line-doubled. A missing SYSTEM.INI is not a handled case: 0x853EB returns 0 and 0x85722 then walks a null
  image (the emulation faults), so "default 0" describes an absent key or section in an existing file (Inferred).
- **The lines between.** Before playback the player clears its 640x480 movie buffer to palette index 0 (0xA2B79
  `xor ebx, ebx`, 0xA2B81 `call 0x3433F9`, all 307,200 bytes, after forcing the 640x480 mode at 0xA2B5E..0xA2B74), and
  nothing in the movie loop writes that buffer but the decoder: prefilled with 0xEE, every odd row is still 0xEE after
  every frame of all 26,028 frames (verifier V-7). Palette entry 0 is (0,0,0) on 26,028 of 26,028 frames (V-8), so the
  lines are black. Subtitles go to the back buffer after the movie copy (0x345208), never into the movie buffer.
- **Census** (V-9): under 0x1FE040 the even rows equal ffmpeg's on 26,028 frames and the odd rows stay untouched on
  26,028; under 0x2FE040 the even and the odd rows equal ffmpeg's on 26,028.
- **Screen** (V-12): movies play in a 640x480 8-bit mode (SetScreenRes(1) when the configured resolution is not 1),
  presented 1:1 with no scaling, so on a 4:3 screen each stored pixel covers 1 x 2 screen pixels. RG.EXE forces a Y mode
  on any file: JUMP.SMK (640x480, flag 0) would open as 960 rows under either flag word (V-4); every Redguard movie is
  640x240.
- **What ships** (V-13, Measured): Disc 1's extracted SYSTEM.INI says smk_interlace=1, the 1998 demo's 1, the Steam
  depot's 0. The depot value is reproduced from Steam's depot manifest: of 2,129,920 candidate files exactly one
  matches its SHA-1, with smk_interlace=0, and the live install's user changed only resolution and dialog_print_text.
  The launchers (REDGUARD.EXE, retail, Steam and demo) read the key through GetPrivateProfileIntA with a default of 1,
  but Steam's batch file runs RG.EXE in DOSBox directly. The in-game MOVIE INTERLACE option (MENU.INI [page5]) stores
  the word and writes it to SYSTEM.INI.
- **Rgfx.exe** (the 3dfx build, Disc 1 only; Steam does not ship it): SmackOpen with 0x3FE040 unconditionally
  (0xB588B), a 2x vertical hardware stretch and, with SMK_interlace non-zero, lines of alpha 220 in palette entry 0's
  color over every odd screen row (Read and Inferred: Glide is not emulated; open item O2).

## 4. Battlespire: GAME.EXE [READ, EMULATED]

- Two players: 0x1EB53 (CD 0x1E6DA) plays female, male, jump, story and anchors; 0x1ED0A (CD 0x1E891) plays chop2 only.
  Both open with SmackOpen(path, 0xFE000, -1), which forces no Y mode, and decode to a 640x480 buffer of 1,280-byte rows
  in SMACKBUFFER555 (V-2, V-9). Neither GAME.EXE holds the string "interlace": there is no option.
- chop2 (header 0x2) is decoded interlaced; after every SmackDoFrame the chop2 player's row copy 0x117AD (CD 0x115DA;
  its one caller 0x1EE37, CD 0x1E9BE) copies row 2k onto row 2k + 1 for k = 0 to 239, so it shows line-doubled. Header
  0x4 (female, male, story) is doubled by Smacker's own writers. Header 0 (JUMP, ANCHORS, stored at 640x480) shows as
  stored (V-10).
- Census, Steam and CD identical (V-9): chop2 with the row copy, even and odd rows equal ffmpeg's on 80 of 80 frames
  (without it the odd rows stay untouched on 80 of 80: the control); female 1,791, male 1,791 and story 2,371, even and
  odd rows equal ffmpeg's on every frame; ANCHORS 101 of 101.
- Colors (V-11, V-12): the present (0x69CBD) translates every 16-bit pixel through the table at [0xF22D8], and
  JUMP.SMK, which changes palette on frames 0, 8, 16, 24, 32 and 40, keeps colors converted with an EARLIER palette in
  the blocks Smacker skips: the game's buffer equals ffmpeg's frame through the current palette on only 8 of 46 frames
  (up to 72,214 pixels, 23.5%, differ on frame 32). Every pixel equals ffmpeg's index through the current or an earlier
  palette on 46 of 46, so the decoded indices agree; the geometry is unaffected.

## 5. The near misses [EMULATED]

Scored against the game's own 640x480 buffer on every frame (verifier V-14; exact frames, then the share of pixels):

| Population (frames) | Always line-double | Always index-0 interlace | Follow the header flag | Per game |
|---|---|---|---|---|
| RG.EXE, SMK_interlace != 0 (26,028) | 36, 0.5171 | 26,028, 1.0000 | 26,028, 1.0000 | 26,028, 1.0000 |
| RG.EXE, SMK_interlace == 0 (26,028) | 26,028, 1.0000 | 36, 0.5171 | 36, 0.5171 | 26,028, 1.0000 |
| GAME.EXE, chop2, flag 2 (80) | 80, 1.0000 | 0, 0.5064 | 0, 0.5064 | 80, 1.0000 |
| GAME.EXE, female, male and story, flag 4 (5,953) | 5,953, 1.0000 | 89, 0.5235 | 5,953, 1.0000 | 5,953, 1.0000 |

The stored 640x240 ("as stored") has 240 rows against 480 and no exact frame in any population. The 36 exact frames of
the wrong Redguard rule are the 36 all-black frames (Scene7 19, WIN 17); the 89 are the frames whose 555 output is all
black. Only the per-game rule reproduces every frame in these four tabulated populations; this does not
include JUMP.SMK's palette-history exception or establish BMT's final displayed-color fidelity.

## 6. What BMT does (`643caa04`)

- `SmackerFile` (`Core/Formats/Smacker`): `FlagYInterlaced` = 2 and `FlagYDoubled` = 4 (swapped back), `YFlagsMask` and
  `YFlags`; `IsYInterlaced` and `IsYDoubled` test the exact Y value (6 is neither); `DisplayHeight` doubles only for
  exactly 2 or 4 (the library's height with no override); `ReadFlags` reads the header's flags without the trees.
- `SmackerPresentation` (`Core/Formats/Smacker`, the format tier) is THE resolver. `SmackerDisplayMode` is `AsStored`,
  `LineDoubled` or `BlackLineInterlaced`; `Resolve(playback, headerFlags)` applies the player (Redguard by its
  SMK_interlace word alone, Battlespire line-doubled for Y bits 2 and 4 and as stored otherwise, any other player the
  header's meaning); `ExpandRows` is the one row expansion (palette index 0 on an interlaced line) that the browser's
  player, the gallery's poster and `video export` share.
- `SmackerPlayback` carries the player (`SmackerPlayer`: `Format`, `Redguard`, `Battlespire`), how it was chosen and,
  for Redguard, the SYSTEM.INI path, the 32-bit value, the 16-bit word and a read failure, as plain values.
- `SmackerPlaybackRouting` (`Core/Formats/Classic`, the dispatch tier, because it reads the Redguard adapter) is the one
  rule that finds a movie's game and install, the first step that answers deciding: (1) the game the browse source
  declares; (2) the install holding the movie (`ClassicGameLocator.DetectRootForFile`, from the movie or from the archive
  or image an entry comes from, its folder and four above); (3) the disc by its own contents: an archive or image whose
  entries hold a game's install at their root or in one top-level folder (the Battlespire CD's `batspire`), or
  Redguard's Play disc, known by Intro.SMK (the file REDGUARD.EXE probes for "the Redguard Play CD", `%c:\Intro.SMK`)
  together with the disc's own FindRedguard.exe; (4) a bounded search beside it (`SearchDepth`, 2 folder levels below
  the movie's folder, then below its parent; at most `SearchLimit`, 64 folders): for the Play disc only a Redguard
  install, for a movie whose place names no game an install only when every install it reached is of one game. Never
  by file name: both games play movies named intro, win, story, male and female.
- `RedguardSystemIni.ReadInteger` reproduces RG.EXE's 0x5D9FB (its 0x853EB rewrite, the section search at any `[`,
  the token readers, 0x5DC70's keywords, 0xB7F1E's atoi) and equals RG.EXE's own code under emulation on 50 of 50
  files; `ReadSmkInterlace` reads an install's SYSTEM.INI. With none found, `SmkInterlaceWithoutSystemIni` = 0 (RG.EXE's
  missing-key value) stands in, and every place that shows the decision says "not found: RG.EXE missing-key default 0";
  a file that cannot be read takes the same 0 with its reason (D7).
- GUI: Explore > Assets plays a Smacker movie as its player shows it (the routing runs on the worker), and the preview's
  status line names the mode, the player and the SYSTEM.INI (`SmackerPresentation.StatusLabel` through
  `FlicPreviewPreparation.PresentationStatus`). The gallery's poster is drawn the same way under the recipe
  `bmt-video-poster/v4`, whose identity carries the resolved mode, the player and, for Redguard, the word and the
  SYSTEM.INI path.
- CLI: `video info` prints the stored size, the header Y flag, the displayed size, the display mode, the player and how
  it was chosen, the SYSTEM.INI (or "not found: RG.EXE missing-key default 0") and what decided; `video export` writes
  the display frames (a 640x240 movie as 640x480 PNGs; `--layout stored` writes the stored rows, what an ffmpeg
  comparison reads); `--player auto|format|arena|redguard|battlespire` (arena is refused for a Smacker movie, redguard
  and battlespire for a FLIC, with exit 1 and the reason).
- On the corpus: retail Disc 2's eleven movies are the Play disc and read Disc 1's extracted SYSTEM.INI (1, black
  lines); the Steam REDGUARD.bin lies in its install (0, line-doubled); the six Battlespire CD videos find the batspire
  install beside them (chop2, female, male and story line-doubled; ANCHORS and JUMP as stored); the stored Play disc
  image alone is the Play disc with no install in reach (the missing-key default, line-doubled); the stored
  Battlespire CD image holds its install in its folder batspire.

## 7. Assumed and open

October 16, 11:43 PM Chicago owner decisions settle O-a and the poster ceiling/frame-selection questions
below: retain line doubling when SYSTEM.INI is absent; use a 256 MiB poster ceiling
with bounded flat-frame skipping. O-a's policy is settled and already matches BMT;
the higher poster/cache-key limits and later-frame selection remain to implement.
Explicit install settings retain their selected mode; retail scanline brightness and visual acceptance remain separate. The historical engine
missing-key and missing-file findings remain distinct. See
[the full owner feedback](../design/bmt-owner-feedback-20261016.md).

- D1: a source that names no game takes RAD's meaning (2 black-line interlaced, 4 line-doubled, 0 or 6 as stored): with
  no Y override SmackOpen gives header 2 the interlaced write pattern, and index 0 is the one well-defined value for the
  rows it skips, the one RG.EXE's cleared buffer leaves there.
- D2: Battlespire is decided by the header's Y bits, where GAME.EXE picks its chop2 player by MOVIE (0x1ED0A plays chop2
  only); the rule reproduces all six shipped movies, and no shipped flag-2 movie plays through the other player.
- D3: the Redguard player doubles the height of a flag-0 movie too (RG.EXE forces a mode on every movie); no Redguard
  movie is flag 0.
- D6: the global 0x3A9E68 the INI rewrite tests after `,` and `(` is taken as 0: only MENU.INI and KEYS.INI reads set
  it, and they clear it again (values opening with `(` or `,` would change otherwise; none ships; O-g).
- D7: a SYSTEM.INI that exists but cannot be read takes the missing default with its reason; RG.EXE has no such path.
- Open: O-a, the default when no SYSTEM.INI is found (one constant; the retail installer and the launchers default to
  1, the Steam depot ships 0: owner call); O-b, Battlespire's 555 colors through [0xF22D8] and JUMP.SMK's stale-palette
  blocks (a persistent 16-bit canvas updated only by the written blocks); O-c, Rgfx.exe's 3dfx look; O-d, the subtitles
  (MENU.INI movie#_text, drawn into the back buffer after the copy); O-e, the gallery tile's caption and tooltip do not
  name the mode (the preview's status line does); O-h, the 1998-11-25 demo is not reachable by the routing (its text
  database is ENGDEMO.RTX; it ships no SMK, and its game executable is Rgfx.exe); neither game sets SMACKNOSKIP (0x400),
  so a slow machine may skip frames (verifier O6).
- Posters: three Redguard movies are larger than the gallery's 64 MiB poster ceiling
  (`VideoPosterProducer.MaximumSourceBytes`) and keep their glyph: Intro (184,615,680 B), Scene10 (104,705,776 B) and
  Scene7 (85,759,260 B). Raising the ceiling (256 MiB admits them; 512 MiB every corpus movie), Scene7's all-black
  frame-15 poster and the dimmer, banded black-line posters of the retail install are open owner questions
  (`TestOutput/redguard-smk-posters-20261016/REPORT.txt`, Q1 to Q3).

## 8. Tests

Synthetic: `SmackerPresentationTests` (every player against every header value; the Redguard words 2, -1, 65536 and
65537; the four retail populations under the per-game rule and three production rivals), `SmackerPlaybackRoutingTests`
(real temporary folders and PKZIP archives standing for the disc images), `RedguardSystemIniSmkInterlaceTests` (54
SYSTEM.INI texts, each expected value RG.EXE's own code's result on the same bytes),
`SmackerPresentationSourceRoutingTests` (the browser's player and the poster on a retail-shaped folder),
`VideoCommandSmackerTests` and `SmackerDecodedMediaDecoderTests`. Bucket B: `SmackerPresentationRetailTests` (retail
Disc 2's eleven route to Disc 1's SYSTEM.INI at 1; every odd row of all 41 A_ruins1 frames is index 0; frame 20 of all
eleven movies, the 640x480 display index plane hashed against RG.EXE's own emulated buffers; the Steam install at 0;
Battlespire's six; the stored discs alone), `SmackerRetailCorpusTests`, `SmackerDecodedMediaDecoderRetailTests` and
`VideoPosterRetailTests`. The cycle 19 chain records these bounded groups (`TestOutput/bmt-cycle19-20261016/`): Smacker 183
succeeded, Redguard 218 succeeded, asset browse 795 succeeded, CLI 997 succeeded and 3 skipped; 0 failed.
These are existing receipts, not a new run or independent owner visual approval.

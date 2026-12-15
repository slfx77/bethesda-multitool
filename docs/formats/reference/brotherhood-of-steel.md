# Fallout: Brotherhood of Steel

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that opened the group "Archive commands"

```text
#   Brotherhood of Steel .CLP clumps (S8, `BosClumpBackend`; PS2 and Xbox): the CLMP magic and the slot table's CRC-32
#   (BoS block below) gate the probe; entries are the known asset name or `#XXXXXXXX` (a repeated tag's second
#   section `~1`; quote a `#` name in PowerShell and POSIX shells); `mesh info|convert --entry '#TAG'` reads a type-1
#   section. ⚠ A .clp inside a mounted disc image does not expand in the GUI tree (archive-backed leaves are refused).
```

## Notes that followed `sprite info` in the command list

```text
#   Brotherhood of Steel .CLP (PS2; the Xbox's 3,686 P8 sections too since BOS-CLUMP-ASSETS, below):
#     `sprite render <FALLOUTBOS.iso> -e DATA/HUD.CLP -o <dir>`
#     decodes every .tex section in a clump through the GS layout — CLUT 16x16 PSMCT32 CSM1,
#     pixels PSMT8 stored as PSMCT32 — labelled by the asset name the executable hashes
#     (bos_logo, 2202_desert_eagle) or tag_XXXXXXXX for the ~95% with no string name. HUD 130,
#     INV_SWAP 27, SFX 25, GLOBAL 140, ARMOR 92; 2,983 across the disc: 2,876 exact plus 107 whose
#     1,616-byte section carries a 64/96/224-byte zero pad after the declared payload (the unused rows
#     of one 8 x 8 PSMCT32 block; the game DMAs exactly +6 qwords, D2_QWC at 0x00138F38, so BosTexture
#     accepts a zero pad of whole qwords up to 224 and walks the declared bytes). ⚠ Near miss: a looser
#     rule also admits the two image-less SFX.CLP placeholders (1,472 zero bytes) and the clump render throws.
#     ⚠ A streamed <level>_T.CLP holds texture PACKS, not single textures, and yields nothing.
#     ⚑⚑ ALPHA FOLLOWS THE TFX AND THE BINDING MESH (OBJ-ALPHA investigator + verifier 2026-10-12, landed
#     `140bba4a`; docs/formats/bos-texture-alpha-20261012.md; BosObjectAlpha). TFX-0 sections
#     (352: HUD, inventory, SFX sprites, water; the sprite path's TEST GREATER 1) keep the GS convention: 0x80 opaque,
#     a*255/128, 0/255 on the 2 all-0 sections. Every object and actor texture is TFX 3 (2,631; HIGHLIGHT2, As = At)
#     drawn under TEST 0x507F5 = LESS 0x7F, so its alpha is TRANSPARENCY: At <= 1 opaque, 0x7F and up a hole, 1 - At/128
#     between. Exported alone it takes BosObjectAlphaTable's binding by tag: the 9 textures bound only to additive 0x48
#     meshes are normal (At/128), the 53 others bound to no 0x01 mesh opaque apart from holes (measured from the 55 DDFs
#     without the class-3 records the fix-up skips). ⛔ The old 0/255 "coverage flag" mapping was right only because the
#     2,242 all-1 TFX-3 sections hold nothing but 1 (they still export opaque); its scaled branch made an opaque body
#     (At 1) about 1% visible and a hole solid: 356 of the 389 graded TFX-3 sections export differently now. The Xbox
#     stores object palettes as a' = (256 - 2a) & 0xFF (2a on the 9 additive textures), read back before the rule.
#     ⚠ Icons that look DOUBLED are authored variant pairs, not a swizzle fault: no decoded
#     image has an exact vertical period, and every texture uploads at least w*h pixel bytes.
#     ⚠ `loading.tex`'s mirrored plates are likewise the stored pixel order, not the decode —
#     the same decoder renders bos_logo and the PS2 legal screen unmirrored and legible.
```

## Notes that followed `audio info` in the command list

```text
#   Brotherhood of Steel _S.CLP: `audio decode <FALLOUTBOS.iso> -e DATA/C1/BAR/BAR_S.CLP -o <dir>`
#   writes every sound as NNN_name.wav, 16-bit mono, AT THE RATE ITS OWN VAGp HEADER DECLARES
#   (big-endian +0x10 — see the BOS block above for the census; no constant is right). BAR_S gives
#   34 files, "16000 Hz x12, 18000 Hz x17, 22050 Hz x5". ⚠⚠ The export STOPS AT THE SPU2 END
#   MARKER: decoding that block appends 28 samples of a constant +28,672 (a click) to every sound,
#   and no peak/RMS/clipping/frames-%-28 check can see it. Frame counts come out as exact multiples
#   of 28. `audio info` prints the census with each sound's SPU2 pitch ((rate << 12) / 48000, the
#   engine's own formula at 0x0019AA18). ⚠ A .CLP that is not a resident bank reports the clump
#   parser's reason, never falls through to the VOC reader.
#   Xbox clump sounds in Explore > Assets (CLASSIC-AUDIO-PLAY, measured 2026-12-14): 230 Xbox .clp open (movies.clp
#   is empty), 21,905 sections, 3,521 of them RIFF WAVE (3,508 nameless, 12 .vag, 1 .vag~1; the PS2 clumps hold none).
#   Every clump section's head is sniffed whatever its name. 3,518 have the header the Xbox loader reads at fixed
#   offsets (BosXboxSound.IsCanonicalHead: a 16-byte PCM fmt at 12, 16 bits, data at 36) and play as the section
#   itself, byte for byte. ⚠ The 3 Pro Tools leftovers (`bext` first), which the game plays as silence, are listed as
#   Audio and NOT offered, though their fmt is PCM. ⚠ 10 sections above 30,000 Hz play at their stored rate; the
#   game's loader halves the rate and averages adjacent samples (BosXboxSound remarks; the loop itself is not
#   traced), which keeps pitch and length and loses treble.
```

## Clump textures and object meshes in Explore > Assets (`BosClumpMeshPreview`, `BosMeshTextureIndex`)

Measured 2026-12-15 on both discs; scripts and outputs in `TestOutput/matrix-plan-20261116/BOS-CLUMP-ASSETS/oracle`.
A clump opened by itself lists its textures as pictures and its object meshes as models; a clump inside a mounted disc
image still does not expand.

- No section states its type. The first 16,384 bytes and the section's length tell them: PS2 2,983 textures and 2,356
  meshes, Xbox 3,686 and 2,358, the sets the whole-section readers take, and no section is claimed twice. 176 PS2 and
  178 Xbox textures and two meshes a disc have a name; the rest list as `#XXXXXXXX`.
- A mesh names no texture: a `.DDF` record does (spec 15.1). Read every `.DDF` beside the clump, then `ALL.DDF` in the
  folders above; the texture is in the same clump, else in another clump of that folder. PS2: 2,041 in the same clump,
  1 missing, 314 named by no record. Xbox: 1,897 in the same, 146 in a neighbor, 1 missing, 314 named by none.
- ⚠ The level's class-3 rule (skip a record whose `+0xC0` is not 0) is for placed objects. Here every class-3 record
  counts: the inventory items name the 92 meshes of ARMOR.CLP.
- ⛔ The 314, mostly the loose pieces of class 12, "Debris set", are drawn white with a note that says so. Where the game
  takes their texture from was searched for in the PS2 program and not found: do not guess one by name or neighbor.
- ⚠ An Xbox texture's alpha depends on its flags. Bit 0x10 clear with 0x40 set (350, the PS2's TFX 0): screen art, alpha
  as stored. Bit 0x40 clear: `(256 - 2a) & 0xFF`, the transparency stored inverted. Both bits (47 sections, exactly the 9
  additive tags): `2a`. The rule gives the PS2 twin's stored alphas on 776 of the 778 tags that can be compared; neither
  form fits the other two. Shown as stored, an object texture's half tones would be reversed.
- AA8AD01D and 82CDCEB6 store an alpha of 0 everywhere and their PS2 twins 128, a hole everywhere: a blank picture is
  right for them.

## Clump sounds with no RIFF header: the PS2 disc (`BosPs2Sound`)

Measured 2026-12-15 over the 227 PS2 clumps (21,092 sections); scripts and outputs in
`TestOutput/matrix-plan-20261116/BOS-PS2-AUDIO/oracle`. `audio decode <clump> --all -o <dir>` writes them, `-e <name>`
one, and Explore > Assets plays them. 6,859 sections are sounds:

- 3,521 `VAGp` files: the 3,430 of the `_S` banks, 33 in SFX.CLP, 58 in the characters' and menu clumps.
- 3,338 headerless SPU2 ADPCM streams, the `.va1` files: SFX.CLP 2,925, VA1.CLP 407, MOVIES.CLP 6. 124 are stereo.
- ⚠ A stream states neither rate nor channels. The sound module (`0MOD/HELLO.IRX`, symbols kept) plays three slots:
  pitch 0x1000 (48,000 Hz) in slot 0, 0x7FE (23,976.5625 Hz) in slots 1 and 2; slots 0 and 2 are stereo, slot 1 mono.
  The level scripts put all 56 stereo streams they name in slot 0 and all 406 mono ones in slot 1, so stereo means
  48,000 Hz. Streams no script names follow the same rule by inference.
- A stereo stream alternates 1,024 bytes a side. ⚠ The FIRST 1,024 bytes are the RIGHT side.
- Channels are told by the encoder's marks: a mono stream has one block of flag 7 (or 3, a loop), a stereo stream two,
  exactly 1,024 bytes apart; no section fits neither. Flag 7's block is not audio, flag 3's is. ⚠ The module overwrites
  the flag bytes as it streams, so on the console a mark stops nothing: the script's loop argument does.
- ⚠ Telling a nameless stream from other data needs its first 16,384 bytes (every block a valid filter, shift and flag,
  after a zero block): no section of the Xbox disc passes, and shorter heads take up to 2,239. One PS2 voice bank
  passes (`lab_bossa.vat`), so a `.vat` name is refused. A voice bank's lines are listed one by one: see Voice lines.
- FFmpeg's `adpcm_psx` gives the same samples within 63 of 32,768. ⚠ Hand it a `VAGp` header of version 0x20: with
  version 4 and an empty header it reads two channels.
- 462 of the names come from the level scripts' `startStream(name, slot, loop)`. The Xbox disc uses the same names.

## Clump sounds with no RIFF header: the Xbox disc (`BosXboxStream`)

Measured 2026-12-15 over the 21,905 sections of the Xbox disc's 230 clumps (scripts in the same folder; `default.xbe`
read with capstone). Assets and `audio` read them as they do the PS2 ones.

- 3,328 streams: SFX.CLP 2,918 and VA1.CLP 410. Headerless Xbox IMA ADPCM, 36 bytes a channel a block for 64 samples.
  3,217 are mono, 111 stereo. Whole files: no stream holds a bad block header anywhere.
- ⚠ Mono plays at 24,000 Hz, NOT at the 22,050 its slot is created with. `0x81C20` creates slot 0 at 48,000 Hz stereo,
  slot 1 at 22,050 mono and slot 2 at 22,050 stereo, then calls SetPitch with 0, -4,096 and -4,096. That replaces the
  pitch the rate gave (4,096 x log2(rate / 48,000), `0xBD6F1`), so slots 1 and 2 play an octave below 48,000. The same
  406 mono streams of the two discs agree in length at 24,000 (median difference 7 ms, trailing silence left out) and
  not at 22,050 (258 ms).
- Channels are told by the block headers in the first 16,384 bytes (a step index of at most 88, then a zero byte): every
  stream fits exactly one of the mono and stereo readings. ⚠ 4,096 bytes are too few: three streams with quiet openings
  fit both for longer, `fallout_trailer_final.va1` for 8,820 bytes and `#F658F934` for 12,168. ⚠ 107 sections
  of zeros and small numbers fit both and are no sounds. Five voice banks fit too (`bar.vat`, `carb_1a.vat`,
  `carb_1b.vat`, `mill_1.vat`, `lab_bossa.vat`) and are refused by name.
- The left side is first, as in any Xbox ADPCM. ⚠ The PS2 disc's streams are the other way round: checked on
  `amb_lab1_pl2.va1`, whose two copies agree at 0.9999 left to left and at 0.55 crossed.
- The game plays the whole section, rounded down to 72 bytes (`0x812F0`), trailing silence included. Nothing in the
  stream says whether it loops: the level script does, so `audio info` reports "not stated in the stream".
- FFmpeg's `adpcm_ima_xbox` and Shared's `XboxImaAdpcm` give the same samples.

## Voice lines, both discs (`BosVoiceBank`, `BosVoiceLineSound`)

Measured 2026-12-15 over both discs; scripts and outputs in `TestOutput/matrix-plan-20261116/BOS-VOICE-LINES/oracle`.

- A level's spoken lines are one `.vat` section of `<level>_T.CLP`. ⚠ Its directory is NOT in that file: it is a section
  of `<level>.CLP` beside it, 68-byte records (a 64-byte name, a u32 offset) whose last, nameless record holds the
  `.vat` section's exact length. A line ends where the next one starts. 26 levels of each disc have a bank.
- The clump lists them as `voices/<name>` when the file beside it is there (`BosClumpBackend`); a clump opened alone,
  or inside a disc image, lists the `.vat` section only. A repeated name (268 on the PS2 disc, 256 on the Xbox one)
  becomes `name~1.vag`; its bytes are always the same as the first's.
- PS2: 1,118 entries, 633 `.vag` and 485 `.anm` (the speaker's face). 19 `.vag` are empty. 611 are bare SPU2 ADPCM up to
  one flag 7 block, mono at 23,976.5625 Hz. `Ruby_24a.vag` (three copies) is not: its first block's flag byte is
  0x90, which the format lacks, and no Xbox reading fits. It is refused.
- Xbox: 1,106 entries, 627 `.vag` and 479 `.anm`. 25 `.vag` are empty. 583 are bare mono Xbox ADPCM at 24,000 Hz; 19
  (`gpsycho_idle_04b.vag`, `gpsycho_death_05xd.vag`) are RIFF WAVE in that codec at 22,050 Hz and are read by their
  header. How the game plays those two was not read.
- ⚠ Test the PS2 form first (valid blocks up to a flag 7). No Xbox line passes it, but 14 PS2 lines pass as Xbox blocks.
- The two discs confirm the rates: 311 lines they share end within 9 ms of each other (median) at 23,976.5625 and 24,000
  Hz, and 905 ms apart at 22,050.

## Notes that followed `classic map` in the command list

```text
classic map export <BoS install|disc image|level .DDF/.CLP> [-e <level>] -o <dir>  # Brotherhood of Steel (`ad9256013`): -e a level identity (bos/level/data/c1/bar), directory code or long name, ignoring case (a level file names its own); --colors textures (default)|lighting|height|automap|all writes <code>_top/_lighting/_height/_automap.png (the ladder level the map's tiles render, the height ramp's range printed; the automap at its 0.12 grid, north up); --scale = pixels per 16 world units, a power of two from the ladder's coarsest level to 64 (4 a unit), automatic within 4,096 pixels; REFUSED by name: a scale the ladder lacks (the range named), an existing output (before any is written), --colors diagnostic or stored, --location, --weather, --thin-walls off; each PNG STAGED (a canceled or failed picture leaves no partial PNG, earlier ones stay); any other input and a Daggerfall --world-entry refuse lighting, height and all (BosMapCommandSupport, BosMapExportCommandTests)
#   --height-colors gray|amber|green|blue|red|colorful (`11a8afb39`, with height or all): gray keeps <code>_height.png,
#   another look writes <code>_height-<look>.png
```

## Notes that followed "A CONSOLE DISC IS AN INSTALL" (the `stats <FALLOUTBOS.iso>` paragraph, now in archives-and-disc-images.md)

```text
#   Yields 6,230 records: BOSD (2,243 master object definitions from DATA\ALL.DDF) + BOSL (54
#   levels with a per-class census) + BOST (3,933 dialogue/UI strings). ⚑ **The `.SDB` beside a level is the NAME TABLE for its
#   `.DDF`** — 7,383/7,383 of a level's strings name one of its records, and the union of all 56
#   databases names 42,350 of the 43,006 (98.5%). The record's leading dword is a CLASS that
#   predicts its size: 0 Actor, 1 World object, 2 Weapon, 3 Inventory item, 4 Throwable,
#   5 Particle emitter, 6 Effect, 8 Level, 9 AI behaviour, 10 Light, 11 Beam effect, 12 Debris
#   set, 13 Trap (7 unused). Those names are READ OFF THE SDB, not guessed — type 9 holds
#   "RangedBasic"/"DuckAndCover", type 0 the player characters Cyrus/Cain/Nadia.
#   ⚑ The payload ECHOES its directory key at +4 on 43,006/43,006 and the reader ENFORCES it.
#   ⚠ A per-level .DDF is 99% byte-identical to the master (40,365/40,763), so only the 2,243
#   master definitions are emitted; the 398 that differ are counted as `OverridesMaster`.
#   ⚠ Names come from the SIBLING database first — 63 hashes carry DIFFERENT text in different
#   databases and are left UNNAMED rather than resolved arbitrarily (1,524 of 2,243 named).
#   ⚑ The 3,933 SDB strings that name NO record are the game's DIALOGUE and UI prose.
#   ⚑⚑ **AUDIO: `_S.CLP` is a bank of complete Sony `.vag` files** (`BosSoundBank`) — a RESIDENT
#   (256-byte page) clump whose every section is a 48-byte `VAGp` header plus PS2 ADPCM blocks
#   (byte0 = shift|filter<<4, byte1 = flag, bytes 2-15 = 28 packed 4-bit samples). Measured over
#   all 55 banks: 3,430 sections, `VAGp` magic 3,430/3,430, `size == 48 +` the header's BIG-endian
#   data length at `+0xC` 3,430/3,430, and the clump's `+16 ==` populated slots 55/55.
#   ⚑⚑ **THE SAMPLE RATE IS IN EACH SOUND'S HEADER — BE u32 at `+0x10` — AND THE GAME READS IT**:
#   `0x0019AA18` byte-swaps it and returns `(rate << 12) / 48000`, the SPU2 pitch sent as
#   `sceSdSetParam(voice | SD_VP_PITCH)`. ⛔ NO CONSTANT IS RIGHT and the old "22,050 and 11,025
#   both fit the durations, so the reader states it as an ASSUMPTION" is REFUTED: 16,000 Hz
#   x1,466 · 18,000 x1,250 · 22,050 x567 · 14,000 x57 · 12,000 x28 · 24,000 x18 · 22,000 x11 ·
#   a tail to 1,000-32,000 (20 distinct rates), and ONE BANK MIXES THEM (BAR_S 18k x17 / 16k x12
#   / 22.05k x5). 22,050 would be right for 16.5% of the sounds and 11,025 for none.
#   ⚑ Confirmed independently by `SLUS_205.39`: 32 `.vag` path strings plus "Couldn't allocate
#   aligned VAG body copy." (the body upload at `0x0019A870`, from `+0x30`). ⚑ And by a THIRD
#   implementation: ffmpeg's PS2-VAG demuxer reads the same rate off the same field, and its
#   `adpcm_psx` decode peaks within 6 LSB of ours (oracle only — no source read, nothing ported).
#   ⛔ The earlier reading — a flat 16-byte block run from `+4096`, sounds split on terminator
#   pairs — is SUPERSEDED. It found a sound only where a block flagged 1 followed IMMEDIATELY by
#   one flagged 7 closed it (54/55 banks; GLOBAL_S's 7 version-32 loopers are the exception; ⚠
#   either flag ALONE fails — flag-7 alone 15/55, flag-1 alone 2/55), it never saw the headers,
#   and it had to leave the rate open. Keep the 1/7 pair as a sanity check, never as the locator;
#   the header walk is exact on 55/55.
#   ⚠⚠ **THE LAST BLOCK IS A MARKER, NOT AUDIO** (measured 2026-09-07): 3,423 of the 3,430 sounds
#   close with the byte-identical block `00 07 77 77 ... 77`, and the dummy nibble 7 at shift 0 with
#   no filter decodes to 28 samples of a CONSTANT +28,672 — 87% of full scale, a CLICK on the tail
#   of every export. Flag 7 appears nowhere but the last block (0 of 1,875,914) and the dummy block
#   appears nowhere but last, so stopping at it is EXACT, not a heuristic. On a short sound the
#   click was the loudest thing in the file: FS_Linoleum_1's peak fell 28,672 -> 24,383 and its RMS
#   4,306 -> 3,033 when it stopped being decoded. ⚠⚠ Peak/RMS/zero-crossing stats and a
#   "frames % 28 == 0" check CANNOT see this — the marker is itself a whole block. The 7 sounds
#   without it are GLOBAL_S's version-32 loopers (flag 3). ⚠ Every sound's FIRST block is sixteen
#   zero bytes (3,430/3,430) — the init block; it IS audio (28 samples of silence) and is kept.
#   ⚠⚠ The block-shape test ("are the 16-byte blocks VAG-shaped") CANNOT discriminate — it scores
#   99.5% on a sound bank AND 96.4% on a texture section, and was used once to publish a WRONG
#   refutation. What settles it is the zero-rate per byte position mod 16: position 1 is zero on
#   0.92-0.99 of blocks while every other position sits near 0.09 (a u16 array would make ALL odd
#   positions zero-heavy).
#   ⚑⚑ **The `.CLP` CONTAINER IS SOLVED AND ALL 227 SHIPPED CLUMPS PARSE — every family, not just
#   `_T`** (`Core/Formats/BrotherhoodOfSteel/BosClumpFile`, RE'd off the game's two loaders:
#   `0x0013F4A0` streaming, `0x0013F750` resident). LE. Header, 0x18 B: magic `CLMP` (the bytes
#   are `50 4D 4C 43` — CLMP only read LITTLE-endian) · `+4` zero · `+8` PAGE COUNT · `+12` the
#   **CRC-32 OF THE HASH-TABLE BYTES** (zlib CRC: poly 0xEDB88320 reflected, init -1, final
#   complement, built at run time by `0x0013F1F8`, taken by `0x0013F280`) · `+16` the entry count
#   `n` · `+24` an ASCII string table the game never reads. The HASH TABLE starts at
#   **`pageCount x pageLength`** and holds `1 << (1 + floor(log2(n + n/2)))` slots of **20** bytes
#   `(u32 tag, u32 startPage, u32 0 [runtime pointer], u32 size, u32 0)`; everything after it to
#   the 2048-aligned EOF is padding. Lookup: `idx = h & (slots-1)`, then `BosAssetHash.Rehash` for
#   at most 60 probes. Section offset = `startPage * pageLength`.
#   ⚠⚠ **THE PAGE UNIT IS THE LOADER'S, NOT THE FAMILY NAME'S**: 4096 B for the streaming loader
#   (the 54 `<lvl>_T.clp` plus the six CLUMP.DIR clumps va1/sfx/hud/movies/armor/sound), 256 B for
#   the resident one — 54 `<lvl>.clp`, 55 `<lvl>_S.clp`, 43 `pc\<char>\*.clp` and 15 more under
#   `DATA\` (global, global_s, inventry, inv_swap and the six character pairs).
#   ⚑ **The CRC DISCRIMINATES**: exactly one unit reproduces `+12` on each of the 227 clumps — 60
#   at 4096, 167 at 256 — never both, never neither. Gates, each **227/227**: populated slots ==
#   `+16`; and sorted by start page the sections form an UNBROKEN PAGE CHAIN from page 1 ending
#   EXACTLY at pageCount. (Re-measured independently 2026-09-07 straight off the ISO.)
#   ⛔⛔ **Three readings recorded HERE until 2026-09-07 were WRONG**, corrected above: (1) "the
#   last 2048 B are the SECTION TABLE" — the table is at `pageCount x unit` and is `slots x 20` B
#   (BAR_T's is 160 B); it merely ENDS inside the final sector on 196 of 227 (it STARTS inside on
#   only 80), which is why the reading looked settled. (2) "`+12` is a hash" — it is the CRC-32 of
#   the table, 227/227. (3) "`BAR.CLP`/`BAR_S.CLP` do not satisfy the size relation, so `+8` means
#   something else for those families and they are rejected" — same field, 256-byte pages; both
#   parse cleanly. ⛔ `len == pages*4096 + 2048` is NOT a family test either: it holds on 55 of
#   227 — the 54 `_T` **and SOUND.CLP** — and separates nothing. Use the CRC. Two further refuted
#   readings: field 2 as a "kind" (fits 50/50 — it is the START PAGE), and "sections tile in TAG
#   order" (summing page-aligned sizes is ORDER-INDEPENDENT, so that test could not show order at
#   all; 28/50).
#   ⚑ In a `_T` clump exactly ONE section is nothing but known `.SDB` hashes — the NAME TABLE,
#   54/54, 8,010 entries (`BosClumpFile.TryFindNameTable`). ⚠ Its PAGE VARIES: the four `WARE_*`
#   levels carry theirs LAST, so SEARCH the sections, never a fixed offset.
#   ⚠⚠ The string table has NO count and NO empty terminator: BAR_T follows its two paths with
#   `9B 8C 9D 8E 9F` then a UTF-16 `KERNEL32.dll`, which a naive ASCII walk reports as eleven
#   single-letter strings. The walk stops at the first non-printable byte — a heuristic bound.
#   ⚠ Section CONTENTS are typed by the `.DDF` field that references them (`0x00140548`: 1 mesh
#   `.vif`, 2 texture `.tex`, 3 sound `.vag`, 4 `.anm`, 5 level `.lmp`, 8 font `.fnt`) or by a
#   content probe (`BosTexture.IsTexture`, `BosSoundBank`; meshes `BosPs2Mesh`/`BosXboxMesh` since S8);
#   the animation (.anm, type 4) sections decode since S9c (`BosAnimation`, spec 15.5).
#   ⚠ `archive list` prints only the first 100 of the disc's 352 files — NEVER use it for a
#   census (that error made every figure in an earlier BOS count wrong).
#   ⚑ BoS LEVELS (plan docs/design/bos-level-implementation-plan-20261007.md; spec docs/formats/bos-level-worlds.md; CLEAN ROOM:
#     never open bgda-explorer). S0 + S1 landed 2026-10-11: BosClumpFile.TryOpen(stream, name) reads the header, the slot table and
#     page 0 only (a _T clump reaches 37 MB) and ReadSection(stream, section) one section; BosLevelLocator finds
#     <root>/<chap>/<code>/<code>.DDF ignoring case with exactly one class-8 record (BosLevelRecord); the console from CONTENT
#     (BosWorldFile.TryDetectPlatform), never the extension; the long name by BOTH hashes (BosLevelLongName; ⛔ the directory code
#     alone verifies only 9/54 PS2 and 14/53 Xbox, not the plan's 15), the pack by <long>.tex, else by the world's cell table.
#     PS2 54 levels load, Xbox 53 (LAB_2b: "the Xbox disc ships no world"); ALL.DDF is the master table (85 level records), not a
#     level. BosWorldFile validates every offset; the region census is clean on all 54 + 53 worlds (spec 3.2 order).
#     RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build() resolves the PS2 tree.
#     S2 landed: BosVifStream (VIF1 walk), BosVifBatch (the VU double buffer read BY ADDRESS: a batch's input below 0x80, its
#     UVs at 0x81 + NREG x slot after its MSCAL), BosStripAssembler (spec 6.4 slot replay; counts undefined slots, never
#     throws), BosElementPlacement (rule 5.1): 64,919 PS2 batches all fill, 80,212/80,213 elements in their box (BAR 22 the
#     misfit). ⚠ Retail cannot tell copy-then-place or both-sources-first from their rivals; only the synthetic tests pin them.
#     S3 landed: BosWorldTexturePack (a chunk per cell, K at +0, descriptors 0x40/+0x10 PS2, 0x38/+0x08 Xbox, an element's
#     own +0x34 cell and +0x30 offset) + BosWorldTextureCodec; ⚠ a palette block stores 18 first-index but 17 largest-code
#     entries (spec 9.5 corrected); every PS2 (79,449) and Xbox (76,342) descriptor decodes.
#     S4 landed (`6bda3bbb`): the PS2 scene reader `bmt.bos.level` (Core/Modeling/Scene/BrotherhoodOfSteel/): `scene info|convert`
#     on a loose .DDF (clumps beside it, up to two directories above, then --data-root), a directory batch, or a PS2 .iso/.chd
#     with --entry DATA/C1/BAR/BAR.DDF (`--all` refused on a disc image). One node per drawn element at [R | R p / 4], triangles
#     faced by the stored normals, everything double-sided (mirrored elements keep det -1), water at pz / 4, positions as
#     scene.markers, light names native. BAR 425 elements / 90,404 triangles; all 54 levels compose (largest LAB_2B 3,274).
#     ⚠ A scene directory batch names outputs that share a stem by their whole file name (BAR.DDF.glb beside BAR.CLP): the
#     model planner refuses a WHOLE batch on one output collision. ⚑ All 54 retail levels convert to GLB since BMT 4964e49b
#     (Shared 799ea467) and pass the Khronos validator with 0 errors/0 warnings: one node, mesh, material and image per element
#     (BAR 3,711 fidelity rows) overflowed Shared's 4 MiB carrier until Shared grouped repeated element rows (schemaVersion 3,
#     its docs/glb-fidelity-summary.md), hashes included. Explicit tool: BosLevelSceneGlbTool -> TestOutput/bos-level-glb.
#     S5 landed (`cc27e9a8`): the Xbox branch (BosXboxWorldMesh: 16-byte record and vertices, one strip over
#     the whole index count minus stitches; UVs through the power-of-two texture, spec 7.4; the P8 water texture with its
#     stored alpha; GLOBAL_X/INV_SWAP in a second load pass): 53 Xbox levels compose, LAB_2b refused; an XDVDFS image (.iso,
#     .xiso, .chd) is a scene container by its own descriptor. ⚑ The Xbox loader's 1.3 saturation boost IS drawn
#     (`9acda8df`, bmt.bos.level.xbox-saturation/2; read and emulated, both loops equal
#     BosXboxTexture.BoostPaletteEntry on all 16,777,216 colors): every palette entry boosted BEFORE the vertex color and
#     the alpha rule, never a lit palette; the rows keep the stored colors; the display gamma ramp is a display transform
#     of the picture since BOS-XBOX-LIGHT (below), never of a palette. The scene declares RightHanded (V-HAND basis; no
#     coordinate change).
#     S8 (`4b903a64`): `.CLP` is an archive family (above); bmt.bos.mesh.ps2 (BosPs2Mesh: 2,356 sections,
#     the weight walk exact at n + 2 on 10,209 batches, shell normals iff flag 0x20) and bmt.bos.mesh.xbox (BosXboxMesh
#     corrected to spec 15.3: N segments, the T table at +0xAC, two batches; ⛔ no LOD rows). Positions / 16 on BOTH
#     consoles (the Xbox stores the PS2 twin's integers, 305,257/305,257). ⚠ On retail the old one-strip reading drew the
#     same triangles: only the synthetic tests separate them. The legacy BosXboxMeshGlbExporter is retired
#     (`6eec3677`): one decode path, `mesh convert --entry` through bmt.bos.mesh.xbox and Shared's writers.
#     S9 (`2250650b`): placed objects (classes 1, 2, 3, 13; 7,799 PS2 / 7,701 Xbox) at world = p + s Rz(2 pi
#     (a + 0x4000) / 65536) (v / 16) (V-OBJ), one document per (mesh, texture) pair, default-visible submeshes only, +0x30 = 0
#     skipped; containment 7,755 (rival unit / 4: 3,298, and only z discriminates it); the yaw sign by vertex coincidence
#     53,153 vs the flip's 36,340. S9b (`2891ea57`): actors (class 0; 2,568 / 2,501) in their BIND
#     POSE, the stored skinned vertices / 16 with identity bones, which is what the engine draws with no active animation
#     channel (0x0012A6E8 falls back to the 64 identity bones 0x0012A7E8 builds); facing open space beats the sign flip
#     1,217 to 680 (⛔ floor contact cannot see the yaw, 229 vs 191). S9c (below) poses them at frame 0 of
#     their rest animation and draws their first weapon; the scale jitter (1,665 PS2 actors) is not applied.
#     ⚑ Alpha READ (V-ALPHA + OBJ-ALPHA; docs/formats/bos-texture-alpha-20261012.md): world cutouts (flag 0x400) keep
#     (At x Af) >> 7 < 0x2F (LOW alpha solid; the dirty-room GEQUAL is wrong), plain surfaces DARKEN by As, flag 0x10
#     weights an additive env map; Af = the record's +0xD3 unless the start script's setGlobalAmbient overrides it
#     (DCKS_1/2/3, MILL_2: 0x80); object alpha is transparency (LESS 0x7F).
#     S7 (`9034168e`): the ground patches are the scene.collision layer: one node per drawable record
#     placing its patch's TERRACED mesh (each sample a flat square over its cell [4i, 4i + 4), as the point query 0x001A92A8
#     reads it: floor(u x 0.25); equal neighbors merged; one primitive per sample class) by the record's exact inverse frame;
#     the highest-match choice in native rows; BosGroundQuery is the read query. ⚠⚠ It rounds every float32 result TOWARD
#     ZERO (the EE FPU): spec 14.4's 17,774 reproduces only to nearest, the engine's arithmetic gives 17,873, and the stored z
#     side with it 80 to 1 where the two split. ⛔ An interpolated height field fits WORSE (17,355) and prefers the wrong
#     center; ⛔ the placement z cannot separate the 4i center (1,323 vs 1,187): the read does. ⚠ A world view draws
#     default-off sets: hide scene.collision there. Turned on in a 3D view (Layers), it draws class-colored outlines (MASK
#     over one 16 x 16 border image per class, one outline per sample cell) with a view-depth offset of 2 units plus 0.1%
#     of the view distance toward the viewer (`bmt.bos.level.ground/2`; census B0a: C 0.492, S 0.158, rule P2; DESIGN-v2
#     8.2). ⚠ `scene convert --include collision` writes the same materials, but no writer executes the offset (Degraded:
#     GLB `material.view-depth-offset-unrepresented`, Blender `view-depth-offset-unrepresented`), a Blender package keeps
#     the MASK, and a GLB writes the outlines OPAQUE, the solid class color (`material.alpha-undeclared`: Shared reads the
#     undeclared blend and alpha test as disabled). S6 (`4510fffe`) previewed a level .DDF/.CLP in Explore > Assets; it is
#     RETIRED (assets preview rework B2, TestOutput/assets-preview-rework-20261016/DESIGN-v2.txt): a level file (PS2 folder
#     or disc image, Xbox tree or XISO) shows a card whose Open in Map Viewer (Ctrl+Shift+M, the gallery menu) opens the
#     level's 3D scene in Explore > Maps (its map when the scene fails), disabled with the catalog's reason where there is
#     no map (Xbox LAB_2b). The native document preview is Shadowkey's alone; an adoption's diagnostics go to the log.
#     S10 (`b7014957`, BosWorldAlpha + BosLevelAmbient): cutouts MASK 0.5 over a coverage tRNS
#     keeping (At x Af) >> 7 < 0x2F; plain palettes darkened c + floor(-c As / 128) per level (exact: no descriptor,
#     palette block or pack is shared across classes or levels); flag 0x10 keeps its base and splits its 1,707 post-FLUSH
#     darkening batches into '/darkened' primitives (156 elements). Af = record +0xD3 overridden by a first-visit
#     start-script table keyed by the RECORD KEY (the long name's name hash, never the directory code), 16 levels,
#     reconciled with V-LIGHT; the Xbox reads a = (a' + 1) >> 1 back (Assumed). ⚠ Plain images declare Opaque, not
#     Auxiliary: Shared refuses an Auxiliary image in both lowerings, so the reader lowers the alpha itself.
#     Object alpha (`140bba4a`, BosObjectAlpha): per (mesh, texture) document by the mesh's
#     ALPHA_1 class, its batches' PRIM (0x11C = blending off: apple, hardwood, Chain-Link Gate) and the texture's UPLOADED
#     texels: 0x01 OPAQUE / MASK / BLEND over 1 - At/128, 0x09 and 0x29 opaque apart from holes, 0x48 ADDITIVE over
#     At/128 (`ad9256013`, rule object-alpha/2: Shared's SRC_ALPHA / ONE, no depth write; the game's 44 depth-writing
#     Glowing Radscorpion placements are the one depth deviation (524 placements on each disc, 480 without a depth
#     write: BosLevelSceneAdditiveRetailTests); the sum runs in linear light, the GS adds display codes; ⚠ the objects
#     are lit (unlit false), so a GLB takes Shared's brightness-alpha BLEND fallback, material/alpha Degraded
#     material.blend-rendering-unverified (Read in ModelGltfBlendPreparation at the unchanged Shared pin; no test pins
#     the GLB route), until Shared request S-1 lands); PS2 185 of 1,496 documents no longer opaque; the Xbox class and
#     blending from BosObjectAlphaTable (flags & 0x18 misses 12 tags), now for the rows' bands only (the Xbox draws its
#     own object alpha since BOS-XBOX-LIGHT, below); record +0x08 bit 4 (no depth write) is counted, not drawn.
#     S11 (`abfa8d6c`; V-LIGHT investigator + verifier, docs/formats/bos-vertex-lighting-20261013.md):
#     the world vertex color Cf = min(255, B + A + floor(sum C att)), att = clamp(1 - d^2 / r^2, 0, 1), bit-exact (VU1
#     toward zero); B = BosLevelAmbient's start state, A = record +0xC0..+0xC2. ⚠ The FIRST THREE lights the grid lists,
#     not the nearest (a hoisted sort key; 3 retail elements list four); lights from the placement walk (class 10,
#     class-6 effect children) plus LAB_4's start-up hides and DCKS_1's start light. ⛔ COLOR_0 cannot carry Cf (linear,
#     capped at 1.0; 18.24% of PS2 pool vertices exceed 0x80), so it is BAKED: palettes exactly on 70,972 of 80,213 PS2
#     elements, truecolor texel-center PNGs on the 9,241 varying ones (approximated); GLBs about 3.5% larger (estimated).
#     The Xbox drew the PS2 rule until BOS-XBOX-LIGHT (below), which draws its own chain.
#     Units (`9acda8df`): the BoS world unit is an Assumed INCH (0.0254 m; the drawn sizes fit
#     people only at the inch, 10 of 10 size checks and 3 of 3 speeds; the gravity 32.1522 ft/s^2 x 24 is 1 g only at
#     the half inch); every BoS GLB is in meters.
#     Automap (`ce0a9b7c`; BosAutomap + BosAutomapPlacement + BosLevelWorldMapBuilder; V-PSMT4 investigator + verifier
#     2026-10-13): world +0x6C. PS2: flags 0x2450, a 16-word CLUT (index i = word i), texels routed on the second
#     BITBLTBUF DPSM: 0x14 one low-nibble-first stream (10 levels, no row padding), 0 the PSMT4 pages' memory image (44,
#     closed form, one or two IMAGE packets); Xbox P8 (alpha read as a' / 2, assumed). Explore > Maps shows it as one 2D
#     layer (fully revealed, north up, placed by spec 13.4: 112/112 Player1 starts on drawn texels) beside the textured
#     top view bos.top (`ad9256013`; the scene document the 3D view draws, up-facing fronts, scene.collision hidden;
#     visible by default; BAR's world keeps 37,019 PS2 / 37,018 Xbox of its 90,404 triangles after the document's
#     float32 placement), bos.lighting (S11 Cf alone, 0x80 = code 128, world elements only, cutout holes filled) and
#     bos.height (the highest drawn surface, a gray ramp per level; BAR's world alone spans -2 to 134.75 on PS2; the
#     ground tables' walkable height is another layer, not drawn: they agree within 0.5 on 8% to 49% of texels), one
#     exclusive group bos.raster, streamed through TopDownTileSource at 4 px a unit with the reduction bounded at 2
#     steps (TopDownBuildOptions.MaximumReductionSteps; a coarser level is a 4 x 4 box of its base level), with the
#     starts as markers, the placed objects (bos.objects) and actors (bos.actors) as markers sharing their 3D instances'
#     ids; actors and their held weapons stay out of the top view (owner call O-4). ⚠ The automap traces the GROUND
#     PATCHES, not the drawn top (chamfer BAR 0.53 vs 2.79): register a layer against the ground, never pin an exact
#     overlay (the 13.4 center leaves up to 6 texels, LAB_3B). docs/formats/bos-map-layers-20261028.md. Bucket B:
#     BosLevelWorldAutomapRetailTests, BosLevelWorldTopViewRetailTests, BosLevelSceneAdditiveRetailTests.
#     ⚑ Height looks (`11a8afb39`, owner 10-28): bos.height colors its 8-bit ramp code by TopDownHeightLook: gray (the
#     default, the World tab's White, byte for byte the former picture), amber, green, blue, red, colorful, each
#     HeightmapColorScheme.Shade as the World tab tints, BEFORE the 2 x 2 reductions (a reduced pixel is never a look of
#     a reduced gray). Maps: a "Height colors" dropdown in Settings for a BoS map (ClassicWorldMapPane is the host's
#     IWorldViewerPanelProvider); a choice reaches TopDownTileSource.SetHeightLook (generation moves, StatusChanged),
#     shows the layer and lasts the app's run. CLI --height-colors (with --colors height or all) writes
#     <code>_height-<look>.png; gray keeps _height.png. Redguard and Daggerfall wilderness heights stay gray. Bucket B:
#     BosLevelWorldTopViewRetailTests.Bar_HeightLooks_ShadeTheGrayCodes reads PS2 BAR's level-0 window at the fixed
#     pixel (2628, 7516) (the ladder's center is uniformly code 249): mixed codes, transparency, the wrong reduction
#     order fails. Qualified by the foundation (2026-11-11) with the focused cases and that original BAR case; not yet
#     checked in the GUI.
#     S9c (`1d94cbb8`; .anm and Xbox-hardpoint RE, each investigator + verifier,
#     docs/formats/bos-actor-animation-20261013.md, spec 15.5): actors rest at frame 0 of their rest animation and hold
#     every weapon they spawn on BOTH consoles (up to three; the 24 dual-wielders per console add a left-hand weapon)
#     (BosAnimation, BosAnimationSampler, BosSkeletonPose, BosActorAnimationSets, BosActorRestAnimation; BosMeshPose
#     skins the S8 builder's emitted vertices; BosMeshHardpoint: object x M_bone x H,
#     H's COLUMNS X|Y|Z|T, settled on data 7 of 7). ⚑ Hardpoint tables hold 32 entries on BOTH consoles; the Xbox
#     locator is +0xA5 (x 16; +0xA4 is the variant table, +0xA6 is never read), the selector the weapon mesh's +0x13
#     (signed) on both; the 32-entry tables are byte-identical across the consoles (598 of 598).
#     ⚠⚠ The actor record's sets are walked in the FILE layout: set 0's slot 0 at +0x21C, the next set 0x118 + 16c later;
#     the memory stride 0x11C read off the file ends at the record end on only 221 of 376, and S9b's +0x218 is the stance
#     word (0 of 376 parse). ⚠ An .anm's tables are read THROUGH its header pointers (+0x08 the pose, quaternions w FIRST;
#     +0x0C the offsets, folded last: M = N T(o); +0x10 a depth STACK, not parent indices). ⚠ The toward-zero float32
#     rounding is a MODEL (every self-consistent model reproduces its own emulation): double here, within 1 LSB.
#     Retail: 2,568 PS2 and 2,501 Xbox actors posed; weapons drawn 1,047 PS2 and 1,045 Xbox (the 1,023 / 1,021 stance
#     weapons, each Xbox one matching its PS2 twin, and 24 left hands), the 5 empty CRB_2 hardpoints diagnosed on both.
#     ⚑ Read 2026-10-14 (bos-weapons-re-20261014 + verify; `acd67880`): every spawned weapon
#     is the actor's child, drawn right after it with its owner's pose and matrix; the weapon record's scale never
#     reaches a held weapon (actor-weapon/3); the rest timing is read (actor-pose-assumed/2). ⛔ The arm pose the owner
#     reported on Ruby (2026-10-14) is the reading the .anm RE rejected: BMT draws the game's pose
#     (bos-ruby-arm-re-20261014 + verify); a stretched dual-pistol raider was the investigators' Python render, not BMT.
#     World adapter (`2e4c5836`; walk RE investigator + verifier,
#     docs/formats/bos-player-walk-20261013.md, spec 12.1): every level of either disc in Explore > Maps and `render
#     classic-world` (Core/Worlds/BrotherhoodOfSteel/BosLevelWorld*; the PS2 build folder, the Xbox extracted folder or
#     either disc image, which Explore now opens with its game profile); 54 levels per disc (Xbox LAB_2b listed with its
#     reason), long names from <code>.SDB; the scene is the bmt.bos.level document, opening at the Player1 with "default"
#     (spec 14.4), feet on the floor search at 22.68 (the spawn re-snap 0x00143EE4). ⚑ The walk is the ENGINE's:
#     WorldSceneDocument.Collision = BosLevelWorldCollision, the radius floor search 0x001A98A0 (BosGroundFloorSearch: a
#     sample's CORNER strictly within r, bits 0/1 skipped, the patch +0x12 early-out KEPT, at most 63 records) and the
#     swept circle 0x001A9F38 (BosGroundSweep: bit 0 always, h >= floor(feet) + 12, NO dz term) plus the floor-rise stop;
#     no drawn geometry, no ceiling; Nadia (the engine's fallback): eye 49.5, 180/s, gravity 771.6528, jump 300. ⛔ The
#     point query 0x001A92A8 is never an actor's ground, and 0x001A9C20 is no movement test (an item scatter). ⚠ A single
#     shipped sweep with a walking frame's gravity dz blocks a rise of 11 that the game climbs (its body hovers 0.2 to
#     0.4 up): test 12 from the floor under the feet. scene.collision is off by default (ClassicWorldAdapter.HiddenLayerSets,
#     also in `render classic-world`); the 2D view's layers are above. ⚠ Placements are Marker-role
#     nodes: the world path lowers node roles in Shared (canonical 1a53a35d, pinned by `748731f4`), so every level opens
#     in Explore > Maps and `render classic-world`. Since Shared packs scene texture staging into shared 64 MiB
#     upload pages (canonical 1d2b9f18, pinned by `b5b9cdc1`; before, each texture had its own upload buffer, 64 KiB
#     aligned), 52 of 54 levels render per console (46 before: MILL_3, DCKS_1, DCKS_3, LAB_1B, LAB_2A and LAB_3A now
#     open; of the 46, 38 are byte-identical and 8 within capture noise). ⚠ LAB_1 still exceeds the 512 MiB texture
#     budget on both consoles (predicted 543.8 MiB: 233 MiB of staging peak beside 310 MiB of textures, so only
#     bounded staging or a larger budget admits it) and PS2 LAB_2B the separate scene buffer budget (Xbox LAB_2b has
#     no world).
#     ⚑ Per-object instances (`ad9256013`, docs/formats/bos-level-instances-20261028.md): the scene places one
#     WorldSceneInstance per part the scene reader reads (BosLevelSceneModelReader.ReadParts; Read is Compose over the
#     same parts, one decode path for scene info/convert), in its composition order: the world (0x40.., <level>#world),
#     every placed object (0x02 | placement index) and actor (0x03 | index), every drawn held weapon (0x04 | slot << 16
#     | actor index; 1,047 PS2 / 1,045 Xbox) at the composition's transforms
#     (<level>#object/<#MESH[/#TEXTURE][@#ANIM]>), the ground (0x40..01, <level>#ground, its scene.collision set). A 3D
#     click inspects one (BosLevelWorldElementTable: class, record, mesh and texture homes, alpha, pose, weapons with
#     hardpoints; the 5 CRB_2 empty-hardpoint weapons get no instance and no marker, owner call O-7, and are listed with
#     the reason); the bare level key still composes the level (a fresh read). The 2D map's bos.objects and bos.actors
#     markers carry the SAME ids, decided by the placed-object pass's own record checks (BosLevelSceneObjects.Precheck;
#     R14: exactly the placed outcomes on retail, PS2 7,799 + 2,568, Xbox 7,701 + 2,501); actors and held weapons are
#     out of the top view (O-4). ⚠ A scene load now reads the level's parts (a Preview read) before it builds the scene,
#     so a level the reader refuses fails the scene load (none on retail); the presenter's model loads hit that cache.
#     Bucket B: BosLevelWorldInstancesRetailTests.
#     ⚑ Frame clear READ (spec 17.4): both consoles clear to black every frame, not the viewer's 0.04 gray (PS2
#     0x0018C3D0, Xbox 0x00090070): BosLevelClearBackground (1 x 1, no clock; seeds a pane's sky counter at 0 if
#     shown before any Redguard world, so that pane's first sky opens one drift step before its capture frame).
#     ⚑ BOS-XBOX-LIGHT (2026-11-30; decided by rule on 2026-11-23: the Xbox level scene draws the Xbox's own lighting
#     and blending; the PS2 build draws exactly as before, the control). (1) World vertex light (BosXboxWorldLighting,
#     rule bmt.bos.level.xbox-lighting/2; builder 0x00074DE0, world.xvu): the four NEAREST listed lights by the element
#     box's center, no A, V = B / 256 + sum C / 255 x clamp(1 - d^2 / r^2, 0, 1) x max(0, N.L) with the stored
#     NORMSHORT3 normal, carried as the PS2-scale byte 256 V so the bake and the alpha rules read it as a Cf; float32 to
#     nearest Assumed (xbox-lighting-precision/1). Measured (BOS-XBOX-LIGHT tools/m04_xbox_light_chain.py, a float64
#     mirror whose PS2-rule control reproduces S11's Xbox census on 53 of 53 levels): 986 lights constructed, 977 kept,
#     13 kept with an alpha (LAB_1 8, LAB_1b 4, RINS_2 1); 12,301 elements list a light, 3 list four and none more, so
#     on retail the four nearest are every listed light (only the synthetic tests separate nearest from listed); the
#     chain lights 690,127 of 15,445,840 pool vertices (the PS2 rule 1,343,216) and leaves 68,882 elements of one color
#     (67,849); a light changes the vertex alpha on 2,432 vertices (3,973), none on DCKS_3, so S10's Xbox DCKS_3
#     figures hold. GLB: 31 palette bakes become truecolor and 1,064 truecolor bakes palette, about -8 MB at S11's mean
#     truecolor cost (an estimate, no GLB run). (2) Objects and actors (rule bmt.bos.level.object-xbox-alpha/2,
#     default.xbe 0x00077EA0): a mesh whose +0x10 carries 0x88 draws ADDITIVE over min(255, 2 a') of the stored
#     alpha, no depth write; a mesh with 0x10 and without 0x88 (reflect.xpu, the 110 environment-class tags) OPAQUE
#     with no alpha test until reflect.xpu's alpha output is read (Unverified); every other mesh MASK under ALPHA_REF
#     0x40 GREATER (a' 33 and up kept, 32 discarded), or OPAQUE when no uploaded texel is discarded; no Xbox object
#     blends. Measured (tools/m02, m03, m05): 85 of 648 mesh tags carry 0x88, all through 0x08; 2,232 placements in 52
#     levels draw additive (2,160 on a record with +0x08 bit 4); 266 of 866 textures hold a discarded texel; 88 of 542
#     record pairs change mode against the PS2 look (Corona_19_IntDiner AB6318E2 ADDITIVE to MASK, FOG_smoke AB5864F1
#     BLEND to ADDITIVE, every 0x29 OPAQUE to ADDITIVE, 16 0x09 MASK to OPAQUE); all 105 0x09 pairs draw OPAQUE, 29 of
#     them holding a texel the 0x40 test would cut. (3) Display gamma (BosXboxDisplayGamma, rule
#     bmt.bos.level.xbox-display-gamma/1): trunc(255 x (v/255)^1.44 + 0.5) on every display byte of the finished
#     picture, after every blend and reduction, exactly once,
#     never on a stored color (m01: the same 256 bytes in float32 or float64): the 2D textured top view
#     (TopDownTileSource's display ramp) and its classic map export PNG; the lighting and height layers and every GLB
#     stay unramped. ⚠ The 3D view and `render classic-world` captures are not ramped until Shared draws a scene's
#     display ramp (requested by BOS-XBOX-LIGHT). Bucket B: BosLevelSceneLightingRetailTests,
#     BosLevelSceneObjectAlphaRetailTests, BosLevelSceneAdditiveRetailTests.
#     Next: LAB_1's texture budget (owner call) and PS2 LAB_2B's scene buffer budget (measure first), the
#     environment reflection, the Xbox display gamma ramp in the 3D view and its captures (Shared).
```

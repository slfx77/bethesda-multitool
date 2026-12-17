# Video: FLIC, VID, Smacker, Bink and the Assets player

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `video export` in the command list

```text
#   Arena .FLC/.CEL (Autodesk FLIC, magic 0xAF12). A FLIC stores header+1 frame blocks — the
#   extra one loops back to frame 0 and is dropped, so decoded count == declared count.
#   ⚠ A DELTA_FLC word with bit 15 set and bit 14 clear sets the CURRENT row's last pixel and does NOT advance the
#   row (Delta-V D.EXE 18D1:0989, read + emulated; `1a982032`): advancing it pushed QT-BOTN.CEL's lines past its
#   canvas. Only QT-BOTN.CEL uses the word (6 times) among the 515 corpus FLICs.
#   PLAYBACK (`6fb283be`): a FLIC draws as the player of the game its source declares (FlicPlaybackRouting;
#   --player auto|format|arena on `video info` and `video export`). Arena's ACD.EXE fills a DELTA_FLC repeat pair
#   through 0000:77CE (A.EXE v1.06 and v1.04 the same bytes): from canvas offset o = y*w + x, odd o -> a, then
#   (2n-1)>>2 dwords of a b a b, then (2n-1)&3 bytes of a; even o -> n>>1 dwords, then 2n&3 bytes of a. Only a
#   source's ROOT entries take it: the CD's DEMOS\NCAA2 and DEMOS\DELTAV are other games' players (59 of their 71
#   FLICs would change; owner 2026-10-14: those demos are out of scope). Arena's 20: 13 files, 609 of 1,061 frames,
#   1,274 pixels. Daggerfall's and Battlespire's players fill a pair right. The strict route checks the loop-back
#   block on a FORMAT canvas decoded alongside: 8 of the 20 keep wrongly filled pixels through theirs and would be
#   refused on the player's canvas.
#   A COLOR_256 chunk is a PACKET RUN (u16 count; per packet a skip, a count (0 = 256) and that many RGB triplets) over
#   the RUNNING palette; the NCAA and Delta-V demos write partial ones (`34b62c36`). Chunk sizes round up
#   to even and the pad byte is NOT zero (size == even(6 + consumed) on 18,028/18,028 corpus chunks), so trailing bytes
#   are skipped, never checked. The strict media route declines a first palette that leaves entries unwritten (none
#   ships); both routes decode all 515 corpus FLICs identically.
#   The format's other picture chunks decode on both routes (`cf6c292e`): COLOR_64
#   (6-bit packets, promoted into the running palette), DELTA_FLI (a skip before every packet, as ACD.EXE and D.EXE
#   read it), BLACK and FLI_COPY. None ships (the 515 corpus and 48 Daggerfall demo FLICs carry types 4, 7, 15 and 18
#   only); any other type is passed over and named by `video info` and `video export`. ⚠ FALL.EXE and GAME.EXE read
#   DELTA_FLI with ONE skip per line; ACD.EXE's BLACK clears another buffer and it ends a frame on an unknown type.
#   Not reproduced: no shipped FLIC reaches them.
#   Daggerfall .VID: 17 movies, 320x200 (DAG2.VID is 256x200), 4,661 frames total. Frames paint
#   onto ONE persistent canvas; a full frame's run carries a value byte, an incremental frame's
#   run instead SKIPS pixels. Interleaved audio is 11,025 Hz 8-bit unsigned mono and exports as
#   <name>.wav beside the PNGs. ⚠ A VID frame shows for (header delay + its own delay) x 185 samples at
#   11,025 Hz (16.78 ms a unit): the audio blocks before frame k hold exactly that span on 4,470 of 4,661
#   frames (P58, MEASURED; FALL.EXE's player not read). ⛔ NOT milliseconds: the retired legacy clip read
#   them so and ran 16.8 to 35.5 times too fast. `video info` still reports a VID's frame rate as frames
#   over the audio's length.
#   Smacker .SMK (`643caa04`; docs/formats/smacker-presentation-20261016.md): header flag 0x2 is Y-INTERLACED and 0x4
#   Y-DOUBLED (⛔ the names were swapped until 2026-10-16); SmackOpen doubles the height only for Y bits exactly 2
#   or 4. A movie shows as its game's player shows it (SmackerPresentation; SmackerPlaybackRouting finds the game
#   from where the movie is, never from its name; `--player auto|format|redguard|battlespire`). RG.EXE ignores the
#   header and reads SYSTEM.INI [screen] SMK_interlace as its 0x5D9FB does (low 16 bits): non-zero = black lines
#   (stored row r on line 2r, line 2r+1 palette index 0), zero = every row twice. Retail Disc 1 and the demo ship 1,
#   the Steam depot 0; a missing key or section reads 0, and BMT takes that 0 when no SYSTEM.INI is found (RG.EXE
#   has no path for a missing file; owner call: the launcher's default is 1). Battlespire's GAME.EXE line-doubles
#   header 2 (chop2: its row copy 0x117AD) and 4 and shows header 0 (JUMP, ANCHORS, 640x480) as stored; any other
#   source follows the header. `video export` writes the presented frames (a 640x240 movie as 640x480; `--layout
#   stored` the stored rows) and `video info` prints both sizes, the mode and what decided it.
#   GUI (P58, P58b, P58c): Explore > Assets plays FLC/CEL, VID, SMK, BIK (and Van Buren's Bink .mve) and
#   Interplay MVE on Shared's native video surface through ONE strict decoder per format (Core/Media/Video/);
#   a decline is stated in the preview status, never played another way. Gallery posters come from the same
#   decoder (recipe bmt-video-poster/v6, which carries the FLIC playback, a Smacker movie's resolved mode, player
#   and SYSTEM.INI, as the preview's status line states them, and the bounded near-black search), and each tile's
#   description is cached beside its poster, so a cache hit opens no movie. A Bink movie plays with its first sound
#   track: FFmpeg decodes both codings (binkaudio_rdft: Morrowind's older movies and Tactics; binkaudio_dct: all
#   later ones) to within one step of the games' own library (bink2w64.dll, measured 2026-12-16), and
#   Core/Formats/Audio/BinkSoundtrack.cs cuts its whole blocks (1,920 samples a channel, 960 at 22,050 Hz) to the size
#   the packets declare. Only Skyrim Special Edition's logo has two tracks, byte for byte equal.
#   ⚠ A movie over 256 MiB (VideoPosterProducer.MaximumSourceBytes, the owner's ceiling since v5) gets no
#   poster and its tile says why: the Fallout 3 (330,884,112 B) and New Vegas (353,301,852 B) intros, and 12 of the 78
#   Bink 2 movies (.bk2, the next section).
```

## Bink 2 movies (Fallout 4, Fallout 76, Starfield, Oblivion Remastered)

Measured 2026-12-16 on the installed games' 78 loose `.bk2` files. The format itself: `docs/formats/bink2.md`, our own
reading of the games' `bink2w64.dll`. ⛔ CLEAN ROOM: never open FFmpeg's, NihAV's or another tool's Bink 2 source.

| Game | Movies | Version | Pictures |
| --- | --- | --- | --- |
| Fallout 4 | 14 | `KB2g` | 1920 x 1080 |
| Fallout 76 | 4 | `KB2g` 1 (BGSLogo4k), `KB2j` 3 | 1920 x 1080, one 3840 x 2160 |
| Starfield | 36 | `KB2j` | 1920 x 1080, 2560 x 1440, one 3840 x 2160 |
| Oblivion Remastered | 24 | `KB2n` | 1280 x 720, 2560 x 1440, 3360 x 1440, 3440 x 1440 |

- `Core/Formats/Bink2` decodes every one of the 90,552 pictures to the bytes the library gives (Y, Cr and Cb, compared
  by SHA-256). `Bink2MoviesRetailTests` repeats 24 to 65 pictures of each movie.
- Most movies have ONE key frame, the first (Starfield's visions 38 to 73), so a seek replays from there.
- ⚠ Sound: 48,000 Hz stereo, in 21 of the 78. FFmpeg decodes it from an audio-only movie that `Bink2AudioDecoder`
  writes: at most one step of 65,536 from the library's on the tracks of Fallout 4, Fallout 76 and Starfield. ⛔ NEVER
  hand FFmpeg the sound of a movie whose header flag `0x40000` is set (all 24 `KB2n`): the library reads it with another
  decoder, and FFmpeg makes loud noise of it. Its four tracks repeat one silent block, so they are silence here.
- Track ids: Fallout 4 has 1 to 5 (GameIntro_V3_B also 0), Fallout 76's Intro and Starfield's EndingVision 1 to 5 and 8,
  a lone track 0. Fallout 4 starts its first movie with id 1. BMT plays id 1, else the first track, and names the rest
  by number: which language each is was not read.
- `video info|export` and `audio info|decode` read a loose `.bk2` from disk as they need it (the largest has
  812,881,948 bytes). `audio decode` writes `<movie>.wav`, or one `<movie>.track<id>.wav` a track.
- `Bink2MovieExport` makes the MP4 of Explore > Assets: the pictures go to FFmpeg's standard input as they are decoded
  (as files, Fallout 76's MainMenuLoop would fill 208 GB). FFmpeg never gets the movie itself.
- Speed, measured with `video export` on the owner's PC: about 170 pictures a second at 2560 x 1440 and 100 at
  3840 x 2160, above every movie's own rate (at most 60). The player holds the whole file in memory.

## MPEG-2 video streams (Brotherhood of Steel, PlayStation 2)

Measured 2026-12-15 over the 2003-10-1 disc's `DATA/MOVIES.CLP` (1,101,510,656 B, 104 sections); scripts and outputs in
`TestOutput/matrix-plan-20261116/BOS-PS2-MOVIES/oracle`. `SLUS_205.39` links Sony's `PsIIlibmpeg` and `PsIIlibipu`.

- 59 sections are bare MPEG-2 video elementary streams (ISO/IEC 13818-2), with no container, sound or timestamps:
  `.m2v` a menu loop or a movie's opening piece, `.smg` the rest of that movie. 39,240 pictures, each stored 640 x 448
  with aspect code 2 (4:3), 4:2:0. ⚠ The rate differs by movie: 30000/1001 on 50 streams, 30/1 on 9.
- ⚠ A `.smg` starts about two seconds INTO its movie: the piece of the same name (58 to 91 pictures) comes before it. A
  piece's last picture is the movie's first one or its neighbor (mean gray difference 0.17 to 1.7 on 13 of 16 pairs,
  where the piece's own first picture is 3.8 to 108 away; the other three, 6.2 to 10.2, do not settle it).
- A long movie is a run of complete streams, each closed by a sequence end code: 628 in all. Every one opens with a
  closed group, so a decoder can start at any of them. Zero padding follows the last end code.
- `Mpeg2VideoFile` indexes a stream by its start codes and refuses what no measured stream does: a change of size,
  aspect or rate, chroma other than 4:2:0, a field picture, a repeated field, an open first group. A frame's time is its
  index over the header's rate.
- FFmpeg decodes (`Mpeg2FrameReader`, one process per run of frames, read through pipes); without FFmpeg the movie is
  declined with the sentence every FFmpeg-backed feature states. ⚠ `-fps_mode passthrough` matters: FFmpeg's own
  pacing may repeat or drop a picture.
- Color: BT.601 at studio range, chroma repeated over 2 x 2 pixels. 1,605 of the 1,811 sequence headers have a display
  extension and all of those declare that matrix (`matrix_coefficients` 5); the other 206 declare none. Unverified: the
  console's own rounding. The picture is shown at 640 x 480. 11 extensions name a 720 x 480 display around the same
  picture; that is not applied.
- 58 of the 59 have a name (`BosKnownAssetNames`, MOVIES.CLP's paragraph). Tag 4A0E867B has none: the Assets tree lists
  it as a movie because a clump's nameless sections are asked for their first bytes.
- The sound is a separate `.va1` section, six in MOVIES.CLP and eight in SFX.CLP: a stereo stream at 48,000 Hz
  (`BosPs2Sound`; `brotherhood-of-steel.md`, Clump sounds). The program pairs piece, movie, piece table and sound in a
  table at file offset 0xDED48 of `SLUS_205.39` (17 records of four 64-byte names), and calls for the logo's sound
  (`ip`, `iplogo.va1`) at 0x16D944; `BosMovieSound` holds those 16 pairs. The `.bin` sections are the piece tables:
  72-byte records of a 68-byte piece name and a size.
- ⚠ The sound starts with the PIECE: the program calls `startStream` for it, then `playMovie` for the piece (0x160248 to
  0x1602A0). A `.smg` opened by itself therefore starts as far into the sound as its piece lasts (1.93 to 3.04 s), and
  the sound stops with the picture (0x16043C). Unknown: how far the console parts the two, since both calls only queue
  a disc read. Player, MP4 export, `video info` and `video export` take the sound from the movie's own source, then
  from the SFX.CLP beside its clump; without it the movie plays silent and its track says which file is missing.
- 32 of the 59 have a sound. The program does not mention `bostrailer.smg`, `intro.smg` or `mainmenu.smg`, and the menu
  pieces have no `.smg`: these stay silent.
- A `.clp` inside a disc image does not expand in the Assets tree; open the game folder or the `.clp`.
  `video info` and `video export` take `MOVIES.CLP -e <name>`.

## AVI files (Daggerfall's CD trailers)

Measured 2026-12-17; scripts and outputs in `TestOutput/matrix-plan-20261116/AVI-MOVIES/oracle`. Made for Video for
Windows and played by the CD's media player, not by the game.

| CD | File | Video | Rate | Frames | Pictures | Keys | 8-bit PCM sound |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1.0 (1996-9-6) | `DEMOS\SKYNET.AVI` | Indeo 3, 320 x 200 | 1000/57 | 1,646 | 1,646 | 1,646 | stereo, 22,050 Hz |
| 1997-6-26 | `DEMOS\DAGGER.AVI` | Indeo 3, 320 x 200 | 1000000/83333 | 859 | 859 | 123 | stereo, 44,100 Hz |
| 1997-6-26 | `DEMOS\SKYNET.AVI` | Indeo 3, 320 x 200 | 1000/57 | 1,612 | 1,612 | 231 | stereo, 22,050 Hz |
| 1997-6-26 | `DEMOS\xcar.avi` | Cinepak, 320 x 240 | 15/1 | 657 | 635 | 635 | mono, 22,050 Hz |

- Indeo 3 is `IV32` and Cinepak `cvid` in the bitmap header. `AviFile` indexes the file by the public RIFF AVI
  layout: the first `vids` and `auds` streams of `hdrl`, the chunks of `movi` (inside its `rec ` lists too), and key
  flags from `idx1` when its video entries match the chunks one for one. ⚠ The 1.0 CD's file has a third stream
  (`txts`, `02db`) whose 1,646 index entries do not point at their chunks.
- ⚠ A video chunk of no bytes is a frame that repeats the picture before it. `xcar.avi` has 22: frames 1 to 14 hold
  its first picture, 649 to 656 its last. FFmpeg drops them under `-fps_mode passthrough` (635 pictures) and fills
  some under `cfr` (649), so the frame-to-picture map is BMT's, not FFmpeg's.
- FFmpeg decodes the pictures (`FfmpegPictureReader`, shared with MPEG-2): a jump hands it the stored header list and
  the video chunks from the key picture before the wanted one, with the sizes made to fit and no index. That file
  decodes to the same pictures as the whole file at every key picture tried (four a trailer, `segments.py`). Pixels
  are FFmpeg's `rgba`; Unverified: Indeo 3's color conversion under Video for Windows.
- The sound is the `01wb` chunks joined, played as stored. Where it outlasts the pictures (the 1.0 CD's `SKYNET.AVI`,
  97.97 s against 93.82 s) the last picture stays.
- A CD opened in Explore lists `DEMOS` beside the game's files: an extra loose folder found beside `DAGGER` when that
  folder holds `FALL.EXE`, as Battlespire's CD lists `videos` beside `batspire`. ⚠ A quest page proves a missing QRC
  or QBN only by observing every layer whole: a prefixed loose folder is observed, any other prefixed layer is opaque
  (without that rule five CD quest pages lost their proof). `video info` and `video export` read the trailers too;
  export also writes the sound as a WAV file.

## MP4 files (Oblivion Remastered)

Measured 2026-12-17; scripts and outputs in `TestOutput/matrix-plan-20261116/MP4-MOVIE/oracle`. The remaster's
`OblivionRemastered\Content\Movies\ShaderLoadingScreen.mp4` (18,983,089 bytes) is the only MP4 file in the builds.

| Track | Codec | Size or rate | Time scale | Samples | Edit |
| --- | --- | --- | --- | --- | --- |
| Video | H.264 High (`avc1`) | 1920 x 1080 | 10,240 | 607, 606 shown; keys 0, 250, 500 | 60,700 ms from 2,048 |
| Sound | AAC LC (`mp4a`), stereo | 44,100 Hz | 44,100 | 2,606 frames | 60,488 ms from 0 |

- Every picture is black and every sound sample zero: a still screen with silence.
- A picture shows from its composition time until the next one's; the edit sets where the movie starts and ends.
  ⚠ The rate is not constant: the pictures are 1,024 units (a tenth of a second) apart but for two steps of 2,048 at
  the end, so picture 604 shows for 0.2 s and the 607th (at 624,640) starts after the edit ends (623,616). 606 show,
  as in FFmpeg's own reading; its pts run 604, 606.
- `Mp4File` reads the movie box (a fragmented file, `moof`, is refused): the sample tables, display order from the
  composition offsets and the key pictures. A key picture is a sync sample whose group is closed: every picture
  decoded before it shows before it, every one after it after. ⚠ A sync sample of an open group is no start for a jump.
- FFmpeg decodes the pictures (`FfmpegPictureReader`, as for MPEG-2 and AVI) from the H.264 stream the index cuts
  out: `avcC`'s parameter sets, then each unit from the key picture on after a start code. The reorder depth is two
  (B pictures), so the first picture shows at 2,048, two picture durations in.
- The sound goes to FFmpeg as ADTS frames and comes back as 16-bit PCM, cut as the edit and the tables say: 2,667,520
  sample frames. ⚠ The edit's 60,488 ms come to 2,667,520.8 sample frames, more than the media holds, so the cut stops
  at the media's end; FFmpeg's own decode keeps 1,024 more (silent) frames, the last AAC frame, whose stored duration
  is 0.
- `video info` and `video export` read it too; export also writes the sound as a WAV file.

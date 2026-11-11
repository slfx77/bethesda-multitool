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
#   decoder (recipe bmt-video-poster/v5, which carries the FLIC playback, a Smacker movie's resolved mode, player
#   and SYSTEM.INI, as the preview's status line states them, and the bounded near-black search), and each tile's
#   description is cached beside its poster, so a cache hit opens no movie. Bink plays video only (no Bink audio
#   decoder). ⚠ A movie over 256 MiB (VideoPosterProducer.MaximumSourceBytes, the owner's ceiling since v5) gets no
#   poster and its tile says why: the Fallout 3 (330,884,112 B) and New Vegas (353,301,852 B) intros. A Bink 2 movie
#   (.bk2: Fallout 4 14, Starfield 36) is declined unread, "no Bink 2 decoder", on the tile and in the pane
#   (thumbnails wave 1, 2026-10-21).
```

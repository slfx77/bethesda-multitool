# Daggerfall music: HMI, General MIDI and FM renders

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `audio info` in the command list

```text
#   Daggerfall MIDI.BSA (131 songs) and DAGGER\TEST.HMI: HMI-MIDISONG061595, decoded strictly as FALL.EXE plays it
#   and converted ENGINE-FAITHFULLY (owner ruling 2026-10-13; `28d0e9a8`; docs/formats/daggerfall-hmi-20261013.md).
#   `audio decode` (loose, -e NAME.HMI, --all) writes <stem>.mid, FORMAT 0, holding exactly what FALL.EXE's player hands
#   the driver (HmiPlayer; the straight play EMULATED message for message on 131/131 songs): division 60 at 500,000
#   us/quarter (1:1 ticks); a note-on carries a VLQ DURATION, released at T + D + 1 as velocity 0, before the tick's
#   events; consumed controllers and the FE 10..16 that play as text. ⚑⚑ LOOPS (S1, 2026-10-21, package
#   TestOutput/music-s1-hmi-loop-20261021; owner decisions D2 and D3: the .mid once, C6's choice B): `--loop` takes
#   XMIDI's vocabulary (XmidiLoopExport.Parse, then HmiLoopExport.From). Default ONCE: the intro and one pass, ending at
#   the FE 15 after the stop's releases (100 notes in 42 songs, the notes the jump's CC 108 cuts; the stop is the game's
#   own when the music changes, sub_697e3 -> sub_a2857 -> sub_ac0ed); the tail a looping song never reaches is gone
#   (SUNNYDAY ends at 5,789, not 1,199,310; OVERSNOW at 9,849, not 31,002). passes:K (1..1000): K - 1 jumps as READ from
#   FALL.EXE (sub_b1437/sub_b1521/sub_abe82: every track in index order, CC 108 on its channel, then its branch point's
#   restore pairs, each stored in the group's state array; ⚠ a restored CC 7 goes out with the PAIR'S INDEX as its
#   controller number, 0xAC098, none shipped; the tracks below the FE 15's resume ONE TICK LATE, read from the tick
#   routine sub_a07f7 and MEASURED on capture E's DRO, 58 songs), and ⚑ EMULATED by V-JUMP (2026-10-22,
#   TestOutput/re-batch-20261022/loop-jump: REPORT-from-journal.md, and VERDICT-from-journal.json from an independent
#   harness): FALL.EXE 1.07's player, its loop counters as stored, sends exactly the messages of S1's Python mirror of
#   HmiPlayer (hmi_s1_mirror.py; the C# was not run there, and its tests pin it to the mirror, every song's passes:2
#   file included) on 130/130 looping songs through three jumps (1,038,095) and ten (its passes 3..10 repeat pass 2),
#   the once/passes:2/passes:3 plays and the once and passes:2 .mid files too; six rival readings rejected (no seam 58,
#   no cut 45, no restore 103 songs, the other three on synthetic songs). Scope: A001 (A000's channel table; 12 songs on
#   A002), master 127 (LOOPVEC also 100), a fresh driver; no other device type and not master 128 (only a restored CC 7
#   reads it). The 1.0 CD's 161 sound functions are instruction-identical (masked), NOT emulated. The song text and the
#   CLI say "jump rules verified against FALL.EXE 1.07 by emulation". stream: the stored events straight through with
#   loopStart/loopEnd, byte for byte the pre-S1 file (for FE 13/15 the engine at counter 0; FE 11/16 the engine would
#   take). ⚠ markers is XMIDI-only: refused for an HMI song before anything is written. FOLK3 (no loop) plays to its end
#   in every mode; passes:K on it says the count does not apply. A counter reset to 1..254 plays once as forever, to 0
#   falls through (once plays to the end). Refused (none shipped), each naming what FALL.EXE would do: in once and
#   passes an unlinked loop counter and an FE 11/13/16 or other FE 15 reached; in passes also a counted counter, a
#   missing or off-tick branch point, CC 103/104, a zero-length loop, a restore of 0x6A, CC 103/108/119, an untracked
#   controller or a byte >= 0x80, and a track muted or ended at a jump. Every play is bounded as XMIDI's (1,000,000
#   messages, 32 MiB, 1,000,000 events), the refusal naming the bound and the most passes that fit (DUNGEON.HMI: 90).
#   ⚑ HmiPlayback.Messages opens with the INIT PHASE (HmiPlayer.InitPhase, tick 0): the 45-message driver reset
#   FALL.EXE's music start sends (Bc 7B 00, Bc 07 00, Bc 79 00 channel by channel, all but 9); renders consume it, the
#   .mid omits it (C6's reset choice A). Assumed (HmiPlayer.InitAssumption): the first song after the music starts. ⚠ A
#   track message is keyed by its event's PLAY ORDER (HmiPlayedMessage.Order = its index in HmiPlayback.PlayedEvents),
#   not by (track, event): a passes play replays an event. ⚠⚠ Channel groups play on the OUTPUT channel they claim in
#   play order (first free driver entry; entry 9 is the drums'), NOT the header's: 113 of 131 songs move. One CC 121 per
#   claim. ⚠⚠ CC 7 IS sent on channel 9 (the engine's skip tests the drum ENTRY's channel field, which is -1) AND drum
#   velocities are scaled by it (v x vol / 127, truncating: 7,777 of 15,279 change straight through; a fresh driver's
#   drum volume is 0, so 09.HMI's first kick goes out at velocity 0, Assumed: first song after driver init).
#   Master volume 127 (the music init) by default; ⚑ a loaded save applies 128 (S2b, HmiPlayer.LoadedSaveMasterVolume,
#   `--master-volume 128`): the player sends the engine's data bytes of 128 (2,236 once through over MIDI.BSA: 1,952
#   CC 7, 284 drum notes), the General MIDI render's device stage drops them, and the .mid writer REFUSES 128. --device
#   is
#   the HMISET.CFG driver type (A000 default): a listed A000 plays on A000/A001/A008, A002 on A002/A009, else exact
#   (TEST.HMI drops its FM-only tracks 2 and 11); `--all` skips and names a song none of whose tracks plays on the
#   device and converts the rest, and says the passes label once. `audio info` prints the song table (Drums (stored
#   stream), Loop, Loop end with the FE 15's track, counter and seam, Once through, Length) and the track table (with
#   each track's output channel). ⚠ +0xF4 is a run-time table, not a zero terminator. ⚠ An FE event sets the running
#   status, so a data byte after one is refused. ⛔ CC 108 in a stream makes FALL.EXE lose sync (0xA7B6A does not
#   advance): refused, with CC 106/107.
#   ⚑⚑ GENERAL MIDI RENDERS (S2, 2026-10-21, package TestOutput/music-s2-gm-renderer-20261021; owner decisions D1, D3):
#   `audio decode <HMI> --render gm` writes <stem>.gm.wav and <stem>.render.json (bmt-music-render/1, source-generated
#   JSON, LF) beside the .mid; --float = 32-bit float; once by default or passes:K; stream and markers REFUSED for a render
#   (when the first HMI song is met, before its .mid); Ctrl+C exits 130, no .partial left; an FM song renders on GM only
#   when asked, labeled "not the game's device for this song". GmRenderer (Core/Media/Music) with MeltySynth 2.4.1
#   (MIT): the playback's messages in the .mid's merge order, the Init phase first; tick t at frame round(t x 367.5)
#   half up, effective at the next 64-frame block; 256 voices, reverb + chorus, ONE master volume 0.29783106 (0.5 less
#   4.5 dB, C3-B, matched once to capture D on a 64-voice MeltySynth render of OVSN_127.MID), never normalized; tail to
#   0.5 s below -90 dBFS or 10 s. The GM DEVICE STAGE drops a channel message with a data byte >= 0x80 (DOSBox-X's MIDI
#   parser does). Bank: GeneralUser GS 2.0.3 BETA (32,319,396 B, SHA-256 9575028c...; its README says version 2.0.3,
#   2026-02-22) is COMMITTED at data/GeneralUser-GS/ with its LICENSE.txt and README.md (owner decision 2026-10-22,
#   package TestOutput/music-s2-bank-committed-20261022: License v2.0 allows it; the author's sample-provenance note is
#   in THIRD_PARTY_LICENSES), byte for byte (.gitattributes: /data/GeneralUser-GS/** -text), COPIED beside the exe into
#   GeneralUser-GS/ by each INNER build and added by the publish (GeneralUserGsDirectory, default data/GeneralUser-GS/;
#   a plain copy, never a hard link into the tracked file), SHA-256 pinned, NEVER downloaded; *.sf2 stays ignored but
#   for that file (a negation in .gitignore); a publish that finds no bank (a broken checkout) warns BMTGM001; a bank
#   missing beside the exe = a named refusal; GeneralMidiRenderRetailTests FAILS without it; every CI checkout carries
#   it (a plain blob, no LFS: 32 MB is under GitHub's 50 MB warning). ⚠ MeltySynth ignores SoundFont
#   modulators, NRPN (GDAY___D, GDUNGN4), CC 70 and SysEx, and keeps both voices of a key struck again while held
#   (FluidSynth releases the first; 118 of 102,608 note-ons in 30 songs): counted per render, with the voice limit.
#   Device classes (DaggerfallSongDevices; FALL.EXE 1.07 table A 0x1876AC, 1.0 CD 0x177570: slots 0-60 GM, 61-121 FM;
#   table B and 8 code pairs inferred): 71 GM, 59 FM; 21.HMI and TEST.HMI unclassified, rendered on GM and labeled.
#   GUI: Assets plays a GM or unclassified song's render (converted-PCM route; the status line names class, the synth
#   at its fixed -4.5 dB, bank, the game's master volume, span, peak, the player's volume, "not normalized") and an FM
#   song's FM render (FM PLAYBACK below); a non-FM song exports .mid or WAV + receipt with a whole loop count up to
#   HmiMusicExport.MostPasses; DMUS records get the same Play. Bucket-B GeneralMidiRenderRetailTests GATES OVERSNOW per
#   section within 1.3 dB of capture D
#   (127) and of capture C (128) on intro to bassoon, C's strings80 and song80 PINNED to their first measurement (-2.54
#   and -1.52 dB: the strings silent in both, 62-125 Hz -60.5 dB captured, -60.1 rendered; the rest is the two synths'
#   250-1,000 Hz balance, not the engine's), its 80 s within 0.25 dB of D (V-GM1), and passes 2 to 4 of a passes:4
#   render within 1.3 dB of D's own (V-LOOP-GM); ONE song reaches the 256-voice limit, GDNGN11 (its sustain pedal holds
#   161 notes; the next peaks at 154); the run of 2026-10-22 measured capture D sections -0.53 to +0.32 dB (song80
#   +0.015 dB), capture C -2.54 to +0.41 dB, passes 2 to 4 -0.53 to +0.59 dB.
#   ⚑⚑ FM CORE (S3 + S4, 2026-10-22, package TestOutput/music-s3s4-fm-core-20261022), WIRED since 2026-10-24 (FM
#   PLAYBACK below). Core/Media/Opl/Ymfm = a C# port of ymfm 81aec25's
#   YM3812 (BSD-3, Aaron Giles; each file keeps the notice and lists its changes): Ym3812 Reset/Write/ReadStatus/
#   SampleRate/Generate(Span<short>), one mono sample per 72 input clocks, ymfm's rshift 1, clip 32,767 and YM3014
#   round trip; a write lands at the NEXT sample. ⚠ 3,579,545 / 72 = 49,715.903 Hz: SampleRate returns ymfm's
#   TRUNCATED 49,715, 18 ppm off, so pace and resample with clock / 72.0, never with that integer. ⚠ Rhythm-mode OUTPUT
#   is REFUSED at the next sample (0xBD bit 5; NotSupportedException), its key-on bookkeeping and noise LFSR kept; the
#   OPN/OPM/OPLL/OPQ/OPL3 paths are not ported. Literal tables pinned by SHA-256 (FmTablesTests); 24 checks carried
#   from the prototype (15 rules, each with its near miss, and 9 goldens rendered by an independent ymfm model, their
#   xorshift32 streams pinned first).
#   Core/Media/Music: HmiOpl2Driver = BMT's ORIGINAL model of fmmidi.com (HMIMDRV.386 entry A002; rules D1-D14 = the
#   verified report's 1.1-1.13, TestOutput/re-batch-20261022/fm-driver-rules): HmiPlayback.Messages in (sorted by tick,
#   phase, order, sub; the Init phase to Boot, ONCE per driver), OplWrite(tick, index in tick, register, value, cause,
#   voice) out (boot writes at tick -1), HmiOpl2DriverLog counting every rule capture E never checked by name (A1 first
#   song [Assumed], A2 read and not validated, A3 ignored). The tables, initial state and banks come from the INSTALL,
#   never the repo: HmiDriverImage (container walk, SHA-256 a64e69c5...; the LAST A002 entry, an [Assumed] loader rule),
#   AdlibBank (MELODIC 7638fe6d..., DRUM b37a3d9c...; fn4's in-place conversion, UNMASKED, records 0-124; ⚠ 125/126
#   stay RAW, 127 is the file's 128th record); HmiOpl2DriverInstall.Load refuses a missing DAGGER, a missing file and
#   two case variants of one name.
#   ⚠ D7 kill slots 16-21 share bytes with voices 0-5's F-low shadow: LAST WRITER WINS. ⚠ CC 121 on channel c <= 8 sets
#   VOICE c's velocity to 127. ⚠ The drum modulator follows channel 9's MELODIC program; drum pitch = DRUM.BNK name
#   byte 2. ⚠ Bend flags are never cleared (steal order); the up-bend recomputes d from the new base. ⚠ V > 64 is
#   refused (the note-on and CC 7 TL forms differ there; no data byte <= 128 reaches it).
#   OplWriteTiming = the game's timer lattice: divisor 0x1234DC / 140 = 8,522, 16.16 step 56,173, song tick n at timer
#   tick ceil((65,536 n - a0) / 56,173), write k at + k w; a0 17,096 and w 33.47 us (25-38 us admitted) are capture E's
#   [Measured]; the 140 Hz registrant and w on hardware [Open]. ⚠ 213 writes fit one timer period: from 215 in one tick
#   the last writes land after the next serviced tick's first and the times go BACKWARD; what the game does there is
#   [Open] (fn0's busy discard, report 1.12?), so nothing serializes them: MeasureOverruns finds the pairs (FMOVER_S
#   none; 15FM, 29FM, FGOOD, FM_SUNNY of the 59 FM songs; 10 of the 131 songs on A002), and the FM render refuses
#   these and more (FM PLAYBACK below).
#   Bucket-B HmiOpl2DriverRetailTests pin FMOVER_S's 157,536 raw writes (passes:5; master 127 = master 128) at
#   e18feda3... and once (31,524) at ac817f28..., and all 59 FM-class songs once (message and write counts and SHA-256,
#   overrun pairs, largest burst; the emulated driver's census agrees on 59 of 59), recomputed from the validated
#   prototype.
#   ⚑⚑ FM PLAYBACK (2026-10-24, `3c64ae032`; docs/formats/daggerfall-hmi-20261013.md, OPL2 playback and export):
#   `audio decode --render auto|fm|gm|none` (none, the default, writes the .mid only; --float, --master-volume and
#   --loop passes:K apply to both renders). auto plays each song on its DaggerfallSongDevices class (FM on A002; GM and
#   unclassified songs on General MIDI); fm forces A002; an explicit --device is kept, and FM on any other device
#   (A009/OPL3 included) is refused, never substituted. FM writes <stem>.fm.wav and <stem>.render.json
#   (bmt-fm-render/1) beside the A002 .mid (none at master 128). FmRenderer: HmiOpl2Driver's writes paced on
#   OplWriteTiming.CaptureE (writes at or before time 0 before the first chip sample, later ones at the next chip
#   sample, at least one apart), the chip's own level 1.0 (no DOSBox gain, never normalized), dual mono; 44,100 Hz
#   through a 64-tap Blackman-windowed sinc (unity DC, the lower Nyquist cutoff) fed at the EXACT 3,579,545 / 72, or
#   `--rate native` (FM only) = the chip samples labeled 49,716 Hz. HMIMDRV.386, MELODIC.BNK and DRUM.BNK come ONLY from
#   the input's own install (HmiOpl2DriverInstall.LoadForSource: the source's folder, out of ARENA2, then DAGGER or
#   DF\DAGGER), checked against the SHA-256 allowlists; missing or unrecognized data refuses FM by name, never a General
#   MIDI fallback. ⚠ A song whose driver writes more than 213 in one tick (WritesPerTimerPeriod) or overlaps the next
#   tick is REFUSED ("busy-driver behavior is unproved"; a batch names and skips it): by the census
#   HmiOpl2DriverRetailTests pins (once, master 127; derived, not run) 11 of the 59 FM-class songs (12FM, 15FM, 17FM,
#   29FM, FBAD, FDAY___D, FEERIE, FGOOD, FM_SUNNY, FNEUT, FSNOW__B). GUI: Assets and DMUS records play an FM song
#   through the same render (once, master 127, 44.1 kHz; a preview whose span plus the 10 s tail allowance passes 15
#   minutes is refused) and export its A002 .mid or WAV + receipt with a loop count. Open: listening and V2/V3 audio
#   acceptance, real-hardware timing, OPL3, rhythm output.
```

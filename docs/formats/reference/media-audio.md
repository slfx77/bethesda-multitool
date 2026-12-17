# Audio commands (general), RIFF/WAVE

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `audio info` in the command list

```text
#   RIFF/WAVE (Battlespire SPIRE.SND by NUMBER, a loose .WAV): `audio decode` passes it through (RIFF length
#   corrected); `audio info` prints format, data bytes, frames, duration, chunks and declared vs present RIFF length.
#   ⚠ The duration is the DATA chunk's (345 of SPIRE.SND's 370 entries carry LIST after it), not the file less 44.
#   Explore > Assets opens a classic SOUND BANK as an archive and plays its entries: SPIRE.SND (battlespire.md),
#   DAGGER.SND (daggerfall.md), MAIN.SFX (redguard.md), and a Starfield .bnk that embeds media (starfield.md). A
#   nameless RIFF WAVE in any BSA plays when it is PCM.

#   ⚠ A single-file `audio decode` whose WAV would land on its own input (-o naming the input's folder; full paths
#     compared, case ignored on Windows) is refused with exit 1 before anything is written: the conversion would replace
#     the original ADPCM or AIFF file.
```

## Oblivion PSP music

The six PSP prototypes store ATRAC3 tracks under `PSP_GAME/USRDIR/DATA/MUSIC`, including the April 2007 build's BATTLE, DUNGEON, EXPLORE, PUBLIC and SPECIAL subfolders. Each music file uses a RIFF/WAVE container with format tag `0x0270`. The name ends in `.RWS`, an extension also used by RenderWare asset streams.

Select a music track in Explore > Assets to play it, or run `audio decode "<path to MUSTITLE.RWS>" -o "<output directory>"` to write a 16-bit PCM WAV. Both require a discoverable FFmpeg executable. The application reports a missing FFmpeg installation when opening a track. On the 2006-11-21 title track the WAVE fact chunk specifies 110.942 seconds. FFmpeg 9.1 emitted 4,893,696 stereo frames at 44,100 Hz, or 110.968 seconds.

`audio info` reads a track without FFmpeg (PSP-AT3-INFO, 2026-12-17): its block (all 62 tracks: 384 bytes of 1,024
stereo frames at 44,100 Hz, 132.3 kbit/s), the fact chunk's frames beside the frames the blocks decode to (the title
track's 4,779 blocks decode to 4,893,696 frames; its fact states 4,892,544), the fact chunk's second number and the
`smpl` loops. 54 tracks loop, each once, forward, from the fact's second number to the frame before that number plus the
fact's frames: the whole stated sound. The 8 that do not are SPELLLNK and SPELLPEN of the four builds from 2006-11-21
to 2007-2-1 (second number 1,024).
OblivionPspRwsMusicRetailTests checks all 62 against an independent Python reader
(TestOutput/matrix-plan-20261116/PSP-AT3-INFO/oracle/at3.py).

## Oblivion's effects and music on PC

Oblivion's Steam build (OB-STEAM-SOUNDS, 2026-12-17) stores 2,093 sound effects as `.wav` in six archives (Oblivion -
Sounds.bsa 1,533, DLCShiveringIsles - Sounds.bsa 499, Knights.bsa 39, DLCFrostcrag.bsa 10, DLCHorseArmor.bsa and
DLCOrrery.bsa 6 each), every one 16-bit PCM with one data chunk of whole frames, at 8,000 to 44,100 Hz, mono or
stereo; its music is 28 loose `.mp3` tracks under Data\Music, all 44,100 Hz stereo. Explore > Assets hands each effect
and each track to the player as its stored bytes, which the player reads itself (a `.wav` with an extension is not
rebuilt; only the content-named RIFF members of other games are). OblivionSteamSoundsRetailTests checks every effect's
stored bytes, format and PCM and every track's bytes against an independent Python read
(TestOutput/matrix-plan-20261116/OB-STEAM-SOUNDS/oracle/sounds.py; FFmpeg decoded the 28 tracks without an error).

## Skyrim XWMA music and FUZ voice lines in Explore > Assets

Skyrim's music (`.xwm`) and voice lines (`.fuz`) are RIFF/XWMA, WMA v2 packets with a `dpds` table of decoded
positions. A FUZ is "FUZE", version 1, the LIP length L, L LIP bytes, then the RIFF stream (`FuzReader`). Explore >
Assets lists both as sound, plays them, and exports them through FFmpeg in the chosen audio format (`AssetAudioSource`,
`AssetExtractionMedia`), as it does the Xbox 360 XMA effects; a voice line's LIP bytes are written beside its sound as
`<name>.lip`. A preview reads at most 64 MiB of `.xwm`, a `.fuz` at most `FuzReader.MaximumEncodedBytes`, and refuses a
decode whose `dpds` positions declare more than 256 MiB of PCM before FFmpeg starts. A FUZ whose stream is not XWMA, or
whose container does not tile exactly, does not play and does not export. The decoded length must equal the last `dpds`
position, for previews and exports alike, less only the part of a WMA frame after the last whole one: FFmpeg's decode
ends at the last whole frame, 2,048 samples from 22,051 to 48,000 Hz (`XwmaFile.WholeFramePcmBytes`; elsewhere the
stored length stands). The later Creation Engine games' `.xwm` and `.fuz` take the same route; none of them was
measured.

Measured 2026-12-09 on the Xbox 360 release (2011-9-27) and the Steam release (2026-6-16): the members compared are
byte-identical across the two (`music\explore\snow\palette\day\a\mus_palette_snowy_day_a_01.xwm`, 32,000 Hz
stereo, 929,792 frames; `sound\voice\skyrim.esm\maleslycynical\mq101__000bd157_1.fuz`, 10,030 LIP bytes, 44,100 Hz
mono, 266,240 frames). 70 of the 159 MQ101 voice lines in the Xbox 360 Voices.bsa carry LIP bytes, and every one of the
159 plays (`SkyrimXwmaAssetAudioRetailTests`). 157 end on a whole frame and decode to their stored length; two
(`mq101__00026330_1.fuz`, `mq101__000cd670_1.fuz`) end 512 samples into a frame and decode 512 samples short with
FFmpeg 9.1, whose ffprobe gives the stored length (84,480 samples for the first, decoded 83,968). The game's own decoder
was not read. The largest `.xwm` in the Xbox 360 Sounds.bsa is 3.1 MB.

## Repacked Xbox 360 voices: Vorbis quality 2, the PC release's setting

`repack` writes each Xbox 360 New Vegas voice line (XMA2) as Ogg Vorbis with FFmpeg's libvorbis at `-q:a 2`
(`XmaOggConverter`), keeping the line's sample rate and channels. That is what the PC release ships (measured 2026-12-15
over the installed `Fallout - Voices1.bsa`): all 52,896 `.ogg` lines carry the vendor string
`Xiph.Org libVorbis I 20070622` and, per sample rate and channel count, one nominal bitrate and one setup header.
Encoding noise at thirteen quality settings from 0 to 10, the nominal bitrate equals the PC file's at quality 2 only, for
each of the nine rate and channel pairs in that archive and the DLC archives (24,000 Hz mono: 35,333 bit/s; 1.9 gives
34,836 and 2.1 gives 35,789). The setup header alone does not settle it: at 24,000 Hz it is the same from quality 1 to 4.
All 52,647 lines of the Xbox 360 Voices1.bsa pair by path with a PC line of the same sample rate and channels (51,300 at
24,000 Hz mono). A repacked line is encoded from the decoded Xbox 360 sound, so equal settings do not mean equal
samples.

Of those 52,647 lines, 717 end in an XMA packet without a frame (frame count 0, first frame 0x7FFF). FFmpeg 9.1's decoder
moves its clock on for it, and the last Ogg page then states 4,672 samples more than the line has (0.19 seconds at 24,000
Hz). `XmaOggConverter` takes the time from the sample count (`asetpts=N/SR/TB`): the stated length is then the XMA2
header's and the PC line's, and the Vorbis packets are the same as without it. Two lines (`genericrobot_hit_00080dde_1`
and `genericrobot_hit_00080ddf_1`) hold no sound at all; FFmpeg writes them without an end-of-stream page, the PC release
with one.

## New Vegas PS3 voices and effects: IMA ADPCM

Every sound in the Fallout: New Vegas PlayStation 3 archives is RIFF/WAVE in Microsoft IMA ADPCM, format tag `0x0011`
(`ImaAdpcmWave`): the voice lines are named `.adp` (FALLOUT - VOICES1.BSA to VOICES4.BSA) and the effects `.wav`
(FALLOUT - SOUND.BSA). Explore > Assets lists both as sound and decodes them through FFmpeg to 16-bit PCM for the player
and for export; the Dialogue tab's voice index takes `.adp`; `audio decode` writes them as PCM WAV (an archive batch
keeps the member folders, since voice types repeat file names) and `audio info` reports the layout. Without FFmpeg,
Explore hands the stored bytes to the platform player. The 154 loose MP3 music tracks under `MUSIC` and the 96 radio
songs in FALLOUT - SOUND.BSA pass through as on PC.

Measured 2026-12-14 over the whole disc (2010-9-5): 59,337 sounds, 52,920 voice lines and 6,417 effects, every one
4-bit with a 20-byte `fmt ` chunk (extra size 2, then the frames per block), a `fact` chunk and one `data` chunk. A
block is 256, 512, 1,024 or 2,048 bytes and decodes to (block - 4 x channels) x 2 / channels + 1 frames (505, 1,017 or
2,041). Voice lines: 52,306 mono and 614 stereo, all 48,000 Hz. Effects: 5,311 mono and 1,106 stereo, 8,000 to
48,000 Hz. FALLOUT - VOICES4.BSA's 274 voice lines and their lip files are byte-identical copies of FALLOUT -
VOICES1.BSA's, so the data folder holds 52,646 distinct voice paths. FFmpeg (`adpcm_ima_wav`) decodes the last block as
far as its whole 4-byte words go, 0 to 7 frames past the `fact` count on this disc; the decode is cut to the `fact`
count. 315 effects (282 of them loops) carry one more block after the RIFF's declared length: it lies outside the
chunks and is not decoded. On every 250th sound in path order (242 files) FFmpeg's samples equal those of an
independent decoder built on the standard IMA ADPCM step and index tables. The PS3 game's own decoder was not read.

## XMA in the New Vegas memory dumps (2026-12-14, DUMP-XMA)

The 50 dumps under Sample/MemoryDumps hold 3,437 RIFF/WAVE XMA streams (1,013 XMA1, fmt tag 0x0165; 2,424 XMA2, 0x0166),
counted by a Python walk written without the app's code (TestOutput/matrix-plan-20261116/DUMP-XMA/oracle). Every dump
holds 20 to 22 XMA1 streams; the XMA2 count follows what was playing (0 to 342). An XMA1 fmt is not a WAVEFORMATEX: it
lists its streams from +12, 20 bytes each (rate at +4, channels at +17). ⚠ An XMA1 stream keeps its `seek` chunk AFTER
the audio: a carve that ends at the data chunk loses it, the RIFF size then runs past the bytes, and Explore refuses the
file. Until December 15, 2026 no XMA1 stream of any dump played for that reason; `XmaParser` now takes the RIFF size
when the whole RIFF is in the parse window and no other file's signature lies inside it. ⚠ 116 streams run past the end
of their memory region into addresses the dump does not hold. Read a stream by virtual address with zeros for the
missing bytes, as `CarveExtractor` does: the next file bytes belong to other memory. Explore > Assets lists each stream
under Recovered (Files or Partial files, then Audio) as its raw carved bytes and plays it through FFmpeg with -xerror:
1,844 play (1,002 XMA1, 842 XMA2; five of them with missing bytes), 1,521 stop at a bad packet, and 63 XMA2 streams have
no data chunk (the memory after their fmt chunk holds something else). Nine more decode but are refused as damaged:
eight XMA1 streams hold zeros where the `seek` chunk was, and one XMA2 data chunk declares 1.1 GB. ⚠ The streams are not
copies of the final build's files: apart from two one-packet streams, no 2,048-byte packet equals one of the Xbox 360
final's Fallout - Sound.bsa, Fallout - Voices1.bsa or Music files, even with the four packet header bytes left out, so
no shipped file says whether a failing stream is damaged. A carve with conversion on (the CLI root command's default,
the Batch tab's Convert box) converts to WAV, through FFmpeg without -xerror, every stream the parser rates under half
usable (130 of 191 in Fallout_Release_Beta.xex2.dmp; the rating counts runs of 0x00 and 0xFF bytes, not decode errors)
and writes the rest as .xma, repaired (XMA1 to XMA2, a seek table). ⚠ Before December 15, 2026 every file converted
while carving (XMA to WAV, DDX to DDS, a NIF's conversion) left its name reservation behind as an empty file in the
format's own folder (130 empty .xma in that carve); CarveWriter now deletes the reservation when it is still empty.
Tests: DumpXmaAudioRetailTests (opt-in: every dump through Explore's route, the full analysis against the light one, a
real carve) and CarveWriterReservationTests (default suite).

## Starfield: Wwise `.wem`

Every Starfield sound is a Wwise file: PCM, or Vorbis with its headers cut down. `audio info`, `audio decode` and the
Assets pane read both; Vorbis needs FFmpeg and the Starfield.exe above the input, which holds the codebooks. The layout
and the counts are in `starfield.md`, "Starfield's sounds".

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

#   ⚠ A single-file `audio decode` whose WAV would land on its own input (-o naming the input's folder; full paths
#     compared, case ignored on Windows) is refused with exit 1 before anything is written: the conversion would replace
#     the original ADPCM or AIFF file.
```

## Oblivion PSP music

The six PSP prototypes store ATRAC3 tracks under `PSP_GAME/USRDIR/DATA/MUSIC`, including the April 2007 build's BATTLE, DUNGEON, EXPLORE, PUBLIC and SPECIAL subfolders. Each music file uses a RIFF/WAVE container with format tag `0x0270`. The name ends in `.RWS`, an extension also used by RenderWare asset streams.

Select a music track in Explore > Assets to play it, or run `audio decode "<path to MUSTITLE.RWS>" -o "<output directory>"` to write a 16-bit PCM WAV. Both require a discoverable FFmpeg executable. The application reports a missing FFmpeg installation when opening a track. On the 2006-11-21 title track the WAVE fact chunk specifies 110.942 seconds. FFmpeg 9.1 emitted 4,893,696 stereo frames at 44,100 Hz, or 110.968 seconds.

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

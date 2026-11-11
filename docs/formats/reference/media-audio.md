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

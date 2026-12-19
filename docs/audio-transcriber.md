# Audio Transcriber

The **Bethesda Audio Transcriber** is a standalone WinUI 3 application for browsing and transcribing Fallout: New Vegas voice files. It is provided as a precompiled download in [Releases](https://github.com/slfx77/bethesda-multitool/releases).

## What it does

- Loads WAV, Ogg Vorbis and XMA voice files from Bethesda BSA and BA2 archives
- Plays back voice lines with an integrated audio player
- Transcribes speech to text using [Whisper.net](https://github.com/sandrohanea/whisper.net) (OpenAI Whisper, runs locally), one line at a time or as a multi-threaded batch run with live progress
- Cross-references voice files against the ESM to display speaker names, quest context, and existing subtitle text
- Offers a review pass over Whisper output — Approve, Reject (revert to the ESM subtitle), or Dismiss each line, with suspected-typo flags loaded from a `.fnvreview.json` sidecar
- Exports finished transcriptions to CSV or to a plain-text report grouped by quest and speaker
- Saves transcription projects for incremental work across sessions

## Getting started

1. Download the ZIP from [Releases](https://github.com/slfx77/bethesda-multitool/releases) and extract it
2. Launch `BethesdaAudioTranscriber/win-x64/BethesdaAudioTranscriber.exe`
3. Point it at a Fallout: New Vegas `Data` directory containing voice BSA files (e.g., `Fallout - Voices1.bsa`)
4. The app parses all voice archives, cross-references with `FalloutNV.esm` if present, and presents a browsable playlist

## Transcription

- The app never downloads anything. By default it loads whisper.cpp's `ggml-base.en.bin` (147,964,211 bytes, from the Hugging Face repository `ggerganov/whisper.cpp`) from `%LocalAppData%\BethesdaAudioTranscriber\models\`; put the file there, or use **Choose model file** in the Voice Files view to load another GGML model file. The choice is kept across runs
- A file named `ggml-base.en.bin` must be the published file: one whose size or SHA-256 (`a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002`) differs is refused, and nothing is loaded in its place. A model file with another name is identified by its own SHA-256
- Each Whisper transcription records the model's file name, SHA-256 and size, never its location on disk; transcripts and CSV/text exports carry no local model path
- Audio is resampled to 16kHz mono before transcription
- Transcriptions persist across sessions as `.fnvtranscript.json`, saved outside the game: nothing is ever written into the Data directory. By default they go under `%LOCALAPPDATA%\BethesdaAudioTranscriber\Transcripts\`, mirroring the Data directory's full path (drive letter first). A file that an earlier version left in a Data directory is still read, and is never changed or deleted — move it to the new location to keep using it
- Voice files with existing ESM subtitles (NAM1) are shown alongside Whisper transcriptions for comparison

## Requirements

- Windows 10 (build 17763+) or later
- The self-contained build includes .NET and Whisper. Whisper requires the Microsoft Visual C++ v14 Redistributable for x64. [Microsoft downloads](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/)
- FFmpeg decodes Xbox 360 `.xma` and PC Ogg Vorbis voices before playback or transcription. Put `ffmpeg.exe` on PATH or in `C:\ffmpeg\bin\`. WAV playback works without FFmpeg. [FFmpeg](https://www.ffmpeg.org/download.html)
- A Whisper GGML model file on this computer: `ggml-base.en.bin` in `%LocalAppData%\BethesdaAudioTranscriber\models\`, or another model file chosen in the app

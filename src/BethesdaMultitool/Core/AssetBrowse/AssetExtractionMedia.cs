using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Core.Formats.Xma;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Media.Music;
using MeltySynth;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Writes the audio and video outputs of an extraction: MIDI or rendered sequences, encoded sound, and MP4 or GIF clips.</summary>
internal static class AssetExtractionMedia
{
    private static async Task EncodeAsync(string arguments, string destination, CancellationToken token)
    {
        var result = await FfmpegRunner.RunToFileAsync($"-nostdin -hide_banner -loglevel error -y {arguments} {FfmpegRunner.OutputToken}",
            destination, cancellationToken: token);
        token.ThrowIfCancellationRequested();
        if (!result.Success) throw new InvalidDataException(result.ErrorMessage);
    }

    internal static async Task WriteAudioAsync(AssetBrowseSession session, AssetNode node, AssetExtractionOptions options,
        byte[] data, string temp, string output, string stem, CancellationToken token)
    {
        var format = options.Audio!;
        async Task SaveAudio(string source, string name)
        {
            var codec = format switch { "wav" => "pcm_s16le", "mp3" => "libmp3lame", "flac" => "flac",
                _ => throw new NotSupportedException(format) };
            await EncodeAsync($"-i {FfmpegRunner.Quote(source)} -vn -c:a {codec} -f {format}",
                Path.Combine(output, name + "." + format), token);
        }

        async Task SaveSequence(byte[] midi, string name)
        {
            if (options.Midi)
            {
                await File.WriteAllBytesAsync(Path.Combine(output, name + ".mid"), midi, token);
                return;
            }
            var wave = Path.Combine(temp, "render.wav");
            RenderMidi(midi, wave, token);
            if (format == "wav") File.Move(wave, Path.Combine(output, name + ".wav"));
            else await SaveAudio(wave, name);
        }

        if (AssetMusicSource.IsSong(node))
        {
            var song = AssetMusicSource.Read(session.FileSystem, node.VirtualPath, token);
            if (options.Midi)
            {
                var device = song.Device.Class == DaggerfallSongDeviceClass.Fm ? (ushort)HmiDriverImage.FmDeviceId : HmiFile.DefaultDevice;
                await SaveSequence(song.Source.Song.ToStandardMidi(device, HmiPlayer.DefaultMasterVolume, HmiLoopExport.Once), stem);
                return;
            }
            data = AssetMusicSource.RenderPlaybackPreview(song, ShippedGmRenderer.Get, token).Audio.Riff;
        }
        else if (XmidiFile.IsXmidi(data))
        {
            var music = XmidiFile.Parse(data, node.Name);
            for (var index = 0; index < music.Sequences.Count; index++)
            {
                var name = music.Sequences.Count == 1 ? stem : $"{stem}_{index + 1:D2}";
                if (options.Midi)
                {
                    await SaveSequence(music.ToStandardMidi(index), name);
                    continue;
                }

                // The render the pane plays.
                var wave = Path.Combine(temp, "song.wav");
                var render = XmidiMusicPreview.Render(music, index, ShippedGmRenderer.Get(), token);
                await File.WriteAllBytesAsync(wave, render.Riff, token);
                await SaveAudio(wave, name);
            }

            return;
        }
        else if (data.AsSpan().StartsWith("MThd"u8))
        {
            await SaveSequence(data, stem);
            return;
        }
        else if (node.Name.EndsWith(".xma", StringComparison.OrdinalIgnoreCase))
        {
            var result = await XmaWavConverter.ConvertAsync(data, token);
            data = result.OutputData ?? throw new InvalidDataException(result.Notes);
        }
        else if (AssetAudioSource.IsXwma(node.Name) || AssetAudioSource.IsFuz(node.Name))
        {
            // Unlike the preview, an export reads the whole member: only the decoded length is bounded, and a FUZ
            // keeps FuzReader's own size bound. A voice line's lip data is written beside its sound, as the loose
            // .lip the game's voice files are made from.
            var stream = AssetAudioSource.TryReadXwmaStream(data, token, out var lip)
                         ?? throw new InvalidDataException($"{node.Name} holds no complete XWMA audio stream.");
            data = await XwmaFile.DecodeAsync(stream, token);
            if (lip is not null)
            {
                await File.WriteAllBytesAsync(Path.Combine(output, stem + ".lip"), lip, token);
            }
        }
        else if (await AssetAudioSource.LoadAsync(session, node, token) is { } playable) data = playable.Riff;
        var input = Path.Combine(temp, "sound");
        await File.WriteAllBytesAsync(input, data, token);
        await SaveAudio(input, stem);
    }

    private static void RenderMidi(byte[] bytes, string path, CancellationToken token)
    {
        const int sampleRate = 44100;
        var midi = new MidiFile(new MemoryStream(bytes, writable: false));
        using var bank = GeneralMidiBank.LoadShipped().OpenRead();
        var sequencer = new MidiFileSequencer(new Synthesizer(new SoundFont(bank), sampleRate));
        sequencer.Play(midi, false);
        var frames = checked((long)Math.Ceiling((midi.Length.TotalSeconds + 1) * sampleRate));
        var payload = checked((uint)(frames * 4));
        var header = WavWriter.BuildPcm([], sampleRate, 16, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), checked(payload + 36));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), payload);
        using var file = File.Create(path);
        file.Write(header);
        var samples = new short[8192];
        while (frames > 0)
        {
            token.ThrowIfCancellationRequested();
            var count = (int)Math.Min(frames, samples.Length / 2);
            var buffer = samples.AsSpan(0, count * 2);
            sequencer.RenderInterleavedInt16(buffer);
            file.Write(MemoryMarshal.AsBytes(buffer));
            frames -= count;
        }
    }

    internal static async Task WriteVideoAsync(AssetBrowseSession session, AssetNode node, AssetExtractionOptions options, string? physical,
        string temp, string output, string stem, CancellationToken token)
    {
        var ext = Path.GetExtension(node.Name).ToLowerInvariant();
        var dosMovie = ext is ".vid" or ".flc" or ".fli" or ".cel";
        var gif = dosMovie && options.DosGif;
        var trim = options.TrimPath == node.VirtualPath;
        var start = trim ? options.Start : 0;
        var end = trim ? options.End : null;
        if (start < 0 || end <= start) throw new InvalidDataException("The clip end must follow its start.");
        if (ext == ".mp4" && !trim)
        {
            // An MP4 file is already what the export writes: it is copied as stored, never encoded a second time.
            await using var copy = File.Create(Path.Combine(output, stem + ".mp4"));
            await AssetSelectionExtraction.CopySelectedAsync(session.FileSystem, node, copy, token, physical);
            return;
        }

        if (ext == ".bk2")
        {
            // FFmpeg has no Bink 2 decoder, and can turn such a movie's sound into noise: it never gets the file.
            using Stream file = physical is null
                ? new MemoryStream(AssetSelectionExtraction.ReadSelected(session.FileSystem, node), writable: false)
                : File.OpenRead(physical);
            await Bink2MovieExport.WriteMp4Async(Bink2File.Parse(file, node.Name), start, end, temp,
                Path.Combine(output, stem + ".mp4"), token);
            return;
        }

        string input;
        var finalDelay = 0;
        if (dosMovie && ClassicDecodedMediaDecoders.IsMovieName(node.Name))
        {
            var data = AssetSelectionExtraction.ReadSelected(session.FileSystem, node);
            var playback = FlicPlaybackRouting.Select(session.Profile?.Game, node.VirtualPath);
            (input, finalDelay) = await PrepareClassicMovieAsync(node, data, temp, gif, playback, start, end, token);
        }
        else
        {
            if (physical is null)
            {
                physical = Path.Combine(temp, "movie" + ext);
                await using var file = File.Create(physical);
                await AssetSelectionExtraction.CopySelectedAsync(session.FileSystem, node, file, token);
            }
            input = "-i " + FfmpegRunner.Quote(physical);
            if (BosMovieSoundSource.TryLoad(session.FileSystem, node.VirtualPath, token) is
                { UnavailableReason: null } sound)
            {
                var movie = Mpeg2VideoFile.Parse(await File.ReadAllBytesAsync(physical, token), node.Name, token);
                var wave = Path.Combine(temp, "movie-sound.wav");
                await File.WriteAllBytesAsync(wave, sound.ToWave(movie), token);
                input += " -i " + FfmpegRunner.Quote(wave);
            }

            if (start > 0) input += " -ss " + Seconds(start);
            if (end is { } stop) input += " -t " + Seconds(stop - start);
        }
        var encoding = gif ? $"-an -loop 0 -final_delay {finalDelay} -f gif" :
            "-vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -c:v libx264 -bf 0 -pix_fmt yuv420p -c:a aac -movflags +faststart -f mp4";
        await EncodeAsync(input + " -fps_mode vfr " + encoding, Path.Combine(output, stem + (gif ? ".gif" : ".mp4")), token);
    }

    private static string Seconds(double value) => value.ToString("0.#########", CultureInfo.InvariantCulture);

    private static async Task<(string Input, int FinalDelay)> PrepareClassicMovieAsync(AssetNode node, byte[] data,
        string temp, bool gif, FlicPlayback playback, double start, double? end, CancellationToken token)
    {
        await using var movie = ClassicDecodedMediaDecoders.Open(data, node.Name, node.VirtualPath, playback, null, token);
        var list = Path.Combine(temp, "frames.txt");
        var lastDuration = 0.0;
        using (var timeline = File.CreateText(list))
        {
            string? last = null;
            int index = 0;
            while (await movie.ReadVideoAsync(token) is { } frame)
            {
                var begin = frame.Timestamp.TotalSeconds;
                if (end is { } stop && begin >= stop) break;
                var duration = Math.Min(begin + frame.Duration.TotalSeconds, end ?? double.MaxValue) - Math.Max(begin, start);
                if (duration <= 0) continue;
                if (last is not null) timeline.WriteLine("duration " + Seconds(lastDuration));
                lastDuration = duration;
                last = $"frame{index++:D6}.png";
                PngWriter.SaveRgba(frame.Image.Pixels.ToArray(), frame.Image.Width, frame.Image.Height, Path.Combine(temp, last));
                timeline.WriteLine($"file '{last}'");
                timeline.WriteLine("option framerate 1000");
            }
            if (last is null) throw new InvalidDataException("The selected range contains no display frames.");
            // A concat image has a one-tick packet duration. Place a terminal copy at the final visible tick
            // so that an MP4 player holds the last picture until the end of the requested interval.
            if (!gif && lastDuration > 0.001)
            {
                timeline.WriteLine("duration " + Seconds(lastDuration - 0.001));
                timeline.WriteLine($"file '{last}'");
                timeline.WriteLine("option framerate 1000");
            }
        }
        var inputs = "-f concat -safe 0 -i " + FfmpegRunner.Quote(list);
        var finalDelay = Math.Max(1, (int)Math.Round(lastDuration * 100));
        var format = movie.Description.Tracks.FirstOrDefault(t => t.Id == movie.Selection.AudioTrackId)?.Audio;
        if (gif || format is null) return (inputs, finalDelay);
        var pcm = Path.Combine(temp, "audio.f32");
        using (var stream = File.Create(pcm))
        {
            var samples = new float[4096 * format.Channels];
            while (await movie.ReadAudioAsync(samples, token) is { FrameCount: > 0 } read)
                stream.Write(MemoryMarshal.AsBytes(samples.AsSpan(0, read.FrameCount * format.Channels)));
        }
        var sound = $" -f f32le -ar {format.SampleRate} -ac {format.Channels}";
        if (start > 0) sound += " -ss " + Seconds(start);
        if (end is { } audioEnd) sound += " -t " + Seconds(audioEnd - start);
        return (inputs + sound + " -i " + FfmpegRunner.Quote(pcm), finalDelay);
    }
}

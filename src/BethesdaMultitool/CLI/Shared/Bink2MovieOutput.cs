using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Media.Music;
using Slfx77.Multitool.Core.Operations;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>What the <c>video</c> and <c>audio</c> commands print and write for a Bink 2 movie.</summary>
internal static class Bink2MovieOutput
{
    /// <summary>Prints a movie's geometry, rate, duration and sound tracks.</summary>
    /// <param name="movie">The parsed movie.</param>
    internal static void Show(Bink2File movie)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(movie.Name));
        var keyFrames = Enumerable.Range(0, movie.FrameCount).Count(movie.IsKeyFrame);
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Container", string.Create(culture, $"{movie.Magic} (flags 0x{movie.Flags:X8})"));
        table.AddRow("Size", string.Create(culture, $"{movie.Width}x{movie.Height}"));
        table.AddRow("Frames", string.Create(culture, $"{movie.FrameCount:N0} ({keyFrames:N0} key frame(s))"));
        table.AddRow("Frame rate", string.Create(culture,
            $"{movie.FramesPerSecond:F3} fps ({movie.FrameRateDividend}/{movie.FrameRateDivisor})"));
        table.AddRow("Duration", string.Create(culture, $"{movie.DurationSeconds:F2} s"));
        table.AddRow("Largest frame", string.Create(culture, $"{movie.LargestFrameSize:N0} bytes"));
        if (movie.SoundTracks.Count == 0)
        {
            table.AddRow("Audio", "none");
        }

        var playing = Bink2AudioDecoder.DefaultTrack(movie);
        for (var index = 0; index < movie.SoundTracks.Count; index++)
        {
            table.AddRow(string.Create(culture, $"Audio track {movie.SoundTracks[index].Id}"),
                Markup.Escape(Describe(movie, index) + (index == playing ? "; plays with the movie" : string.Empty)));
        }

        AnsiConsole.Write(table);
    }

    /// <summary>Prints a movie's sound tracks, one line each.</summary>
    /// <param name="movie">The parsed movie.</param>
    internal static void ShowSound(Bink2File movie)
    {
        if (movie.SoundTracks.Count == 0)
        {
            AnsiConsole.MarkupLine("[bold]{0}[/]: Bink 2 {1}, no audio tracks", Markup.Escape(movie.Name), movie.Magic);
        }

        for (var index = 0; index < movie.SoundTracks.Count; index++)
        {
            AnsiConsole.MarkupLine("[bold]{0}[/]: Bink 2 {1}, audio track {2}, {3}", Markup.Escape(movie.Name),
                movie.Magic, movie.SoundTracks[index].Id, Markup.Escape(Describe(movie, index)));
        }
    }

    /// <summary>Writes pictures of a movie as PNG files.</summary>
    /// <param name="movie">The parsed movie.</param>
    /// <param name="outputDirectory">The folder to write to, created when missing.</param>
    /// <param name="every">Write every Nth picture of the range.</param>
    /// <param name="start">The first picture.</param>
    /// <param name="end">The last picture, inclusive, or -1 for the end.</param>
    internal static void ExportPictures(Bink2File movie, string outputDirectory, int every, int start, int end)
    {
        var last = end < 0 ? movie.FrameCount - 1 : Math.Min(end, movie.FrameCount - 1);
        var written = 0;
        var first = start > last ? start : movie.FindKeyFrame(start);
        Directory.CreateDirectory(outputDirectory);
        var decoder = new Bink2PictureDecoder(movie.Format);
        var stem = Path.GetFileNameWithoutExtension(movie.Name);
        var coded = Array.Empty<byte>();
        var rgba = new byte[movie.Width * movie.Height * 4];

        // A picture is coded against the one before it, so the range starts at the key frame before it.
        for (var frame = first; frame <= last; frame++)
        {
            decoder.Decode(movie.ReadPicture(frame, ref coded), movie.IsKeyFrame(frame), CancellationToken.None);
            if (frame < start || (frame - start) % every != 0)
            {
                continue;
            }

            Bink2ColorConverter.ToRgba(decoder, rgba);
            PngWriter.SaveRgba(rgba, movie.Width, movie.Height, Path.Combine(outputDirectory,
                string.Create(CultureInfo.InvariantCulture, $"{stem}_f{frame:D5}.png")));
            written++;
        }

        AnsiConsole.MarkupLine("[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]{3}x{4}, {5:F2}s total[/]",
            written, movie.FrameCount, Markup.Escape(outputDirectory), movie.Width, movie.Height,
            movie.DurationSeconds);
    }

    /// <summary>Writes a movie's sound as 16-bit WAV: one file, or one a track with its id in the name.</summary>
    /// <param name="movie">The parsed movie.</param>
    /// <param name="input">The file it came from, which no WAV may replace.</param>
    /// <param name="path">The WAV of a movie with one track.</param>
    /// <param name="cancellationToken">Cancels decoding and writing.</param>
    /// <returns>The files written.</returns>
    /// <exception cref="NotSupportedException">The movie has no sound, or a track this build cannot decode.</exception>
    internal static async Task<IReadOnlyList<string>> ExportSoundAsync(Bink2File movie, string input, string path,
        CancellationToken cancellationToken)
    {
        if (movie.SoundTracks.Count == 0)
        {
            throw new NotSupportedException($"{movie.Name} has no audio track.");
        }

        var written = new List<string>();
        for (var index = 0; index < movie.SoundTracks.Count; index++)
        {
            var track = movie.SoundTracks[index];
            var sound = Bink2AudioDecoder.Inspect(movie, index, cancellationToken);
            var pcm = await Bink2AudioDecoder.DecodePcmAsync(movie, sound, cancellationToken);
            var target = movie.SoundTracks.Count == 1
                ? path
                : Path.Combine(Path.GetDirectoryName(path)!, string.Create(CultureInfo.InvariantCulture,
                    $"{Path.GetFileNameWithoutExtension(path)}.track{track.Id}.wav"));
            HmiMusicExport.RefuseInputReplacement(Path.GetFullPath(input), target);
            var wave = WavWriter.BuildPcm(pcm, track.SampleRate, 16, track.Channels);
            await StagedStreamExport.WriteGeneratedAsync(target,
                (stream, token) => stream.WriteAsync(wave, token).AsTask(), overwrite: true,
                cancellationToken: cancellationToken);
            written.Add(target);
        }

        return written;
    }

    /// <summary>One sound track in words: rate, channels, length, and silence or why it is not decoded.</summary>
    private static string Describe(Bink2File movie, int index)
    {
        var track = movie.SoundTracks[index];
        var sound = Bink2AudioDecoder.Inspect(movie, index, CancellationToken.None);
        var layout = string.Create(CultureInfo.InvariantCulture,
            $"{track.SampleRate} Hz, {(track.Channels == 2 ? "stereo" : "mono")}");
        if (sound.UnsupportedReason is { } reason)
        {
            return layout + ". " + reason;
        }

        var seconds = sound.PcmBytes / (double)(sizeof(short) * track.Channels * track.SampleRate);
        return string.Create(CultureInfo.InvariantCulture, $"{layout}, {seconds:F2} s")
               + (sound.IsSilent ? ", silent throughout" : string.Empty);
    }
}

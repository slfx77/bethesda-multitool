using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Avi;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>What the <c>video</c> command prints and writes for an AVI file.</summary>
internal static class AviMovieOutput
{
    /// <summary>Prints a file's geometry, codec, frames, rate, duration and sound.</summary>
    /// <param name="movie">The indexed file.</param>
    internal static void Show(AviFile movie)
    {
        ArgumentNullException.ThrowIfNull(movie);
        var culture = CultureInfo.InvariantCulture;
        var video = movie.Video;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(movie.Name));
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Container", "AVI (RIFF)");
        table.AddRow("Video codec", Markup.Escape(video.Compression + " (decoded by FFmpeg)"));
        table.AddRow("Size", string.Create(culture, $"{video.Width}x{video.Height}"));
        table.AddRow("Frames", string.Create(culture,
            $"{movie.FrameCount:N0}; {movie.RepeatedFrameCount:N0} repeat the picture before them"));
        table.AddRow("Key pictures", string.Create(culture, $"{movie.KeyPictureCount:N0} of {movie.PictureCount:N0}") +
            (movie.KeysFromIndex ? string.Empty : " (the index does not match: only the first counts)"));
        table.AddRow("Frame rate", string.Create(culture,
            $"{(double)video.Rate / video.Scale:F3} fps ({video.Rate}/{video.Scale})"));
        table.AddRow("Duration", string.Create(culture, $"{movie.DurationSeconds:F2} s"));
        table.AddRow("Audio", Markup.Escape(DescribeSound(movie)));
        AnsiConsole.Write(table);
    }

    /// <summary>Writes frames as PNG files and the PCM sound as a WAV file beside them.</summary>
    /// <param name="movie">The indexed file.</param>
    /// <param name="outputDirectory">The folder to write to, created when missing.</param>
    /// <param name="every">Write every Nth frame of the range.</param>
    /// <param name="start">The first frame.</param>
    /// <param name="end">The last frame, inclusive, or -1 for the end.</param>
    /// <exception cref="NotSupportedException">FFmpeg is not installed.</exception>
    internal static void Export(AviFile movie, string outputDirectory, int every, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(movie);
        using var decoder = new AviVideoDecoder(movie);
        Directory.CreateDirectory(outputDirectory);
        var stem = Path.GetFileNameWithoutExtension(movie.Name);
        var last = end < 0 ? movie.FrameCount - 1 : Math.Min(end, movie.FrameCount - 1);
        var written = 0;
        for (var frame = start; frame <= last; frame += every)
        {
            var rgba = decoder.DecodeFrameRgba(frame, CancellationToken.None);
            PngWriter.SaveRgba(rgba.ToArray(), movie.Video.Width, movie.Video.Height, Path.Combine(outputDirectory,
                string.Create(CultureInfo.InvariantCulture, $"{stem}_f{frame:D5}.png")));
            written++;
        }

        var wrote = string.Empty;
        if (movie.Sound is { UnavailableReason: null } sound)
        {
            WavWriter.SavePcm(movie.ReadSoundBytes(), sound.SampleRate, sound.BitsPerSample, sound.Channels,
                Path.Combine(outputDirectory, stem + ".wav"));
            wrote = $" [grey]+ {Markup.Escape(stem)}.wav[/]";
        }
        else if (movie.Sound is { UnavailableReason: { } reason })
        {
            wrote = $" [yellow]{Markup.Escape(reason)}[/]";
        }

        AnsiConsole.MarkupLine("[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]{3}x{4}, {5:F2}s total[/]{6}",
            written, movie.FrameCount, Markup.Escape(outputDirectory), movie.Video.Width, movie.Video.Height,
            movie.DurationSeconds, wrote);
    }

    /// <summary>One line on the sound stream.</summary>
    private static string DescribeSound(AviFile movie) => movie.Sound switch
    {
        null => "none",
        { UnavailableReason: { } reason } => "not played: " + reason,
        { } sound => string.Create(CultureInfo.InvariantCulture,
            $"PCM, {sound.BitsPerSample}-bit, {(sound.Channels == 2 ? "stereo" : "mono")}, {sound.SampleRate:N0} Hz, " +
            $"{sound.DurationSeconds:F2} s")
    };
}

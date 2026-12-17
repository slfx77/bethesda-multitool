using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Mp4;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>What the <c>video</c> command prints and writes for an MP4 file.</summary>
internal static class Mp4MovieOutput
{
    /// <summary>Prints a file's geometry, codec, pictures, key pictures, rate, duration and sound.</summary>
    /// <param name="movie">The indexed file.</param>
    internal static void Show(Mp4File movie)
    {
        ArgumentNullException.ThrowIfNull(movie);
        var culture = CultureInfo.InvariantCulture;
        var video = movie.Video;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(movie.Name));
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Container", "MP4 (ISO base media file)");
        table.AddRow("Video codec", Markup.Escape("H.264 (" + video.Codec + ", decoded by FFmpeg)"));
        table.AddRow("Size", string.Create(culture, $"{video.Width}x{video.Height}"));
        table.AddRow("Frames", string.Create(culture, $"{movie.PictureCount:N0}"));
        table.AddRow("Key pictures", string.Create(culture, $"{movie.KeyPictureCount:N0} of {movie.PictureCount:N0}"));
        table.AddRow("Frame rate", movie.PictureDuration is { } duration
            ? string.Create(culture, $"{(double)video.Timescale / duration:F3} fps ({video.Timescale}/{duration})")
            : "variable: each picture shows until the next one's time");
        table.AddRow("Duration", string.Create(culture, $"{movie.DurationSeconds:F2} s"));
        table.AddRow("Audio", Markup.Escape(DescribeSound(movie)));
        AnsiConsole.Write(table);
    }

    /// <summary>Writes frames as PNG files and the sound as a WAV file beside them.</summary>
    /// <param name="movie">The indexed file.</param>
    /// <param name="outputDirectory">The folder to write to, created when missing.</param>
    /// <param name="every">Write every Nth frame of the range.</param>
    /// <param name="start">The first frame.</param>
    /// <param name="end">The last frame, inclusive, or -1 for the end.</param>
    /// <exception cref="NotSupportedException">FFmpeg is not installed.</exception>
    internal static void Export(Mp4File movie, string outputDirectory, int every, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(movie);
        using var decoder = new Mp4VideoDecoder(movie);
        Directory.CreateDirectory(outputDirectory);
        var stem = Path.GetFileNameWithoutExtension(movie.Name);
        var last = end < 0 ? movie.PictureCount - 1 : Math.Min(end, movie.PictureCount - 1);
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
            var pcm = Mp4Soundtrack.DecodePcmAsync(movie, CancellationToken.None).GetAwaiter().GetResult();
            WavWriter.SavePcm(pcm, sound.SampleRate, 16, sound.Channels, Path.Combine(outputDirectory, stem + ".wav"));
            wrote = $" [grey]+ {Markup.Escape(stem)}.wav[/]";
        }
        else if (movie.Sound is { UnavailableReason: { } reason })
        {
            wrote = $" [yellow]{Markup.Escape(reason)}[/]";
        }

        AnsiConsole.MarkupLine("[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]{3}x{4}, {5:F2}s total[/]{6}",
            written, movie.PictureCount, Markup.Escape(outputDirectory), movie.Video.Width, movie.Video.Height,
            movie.DurationSeconds, wrote);
    }

    /// <summary>One line on the sound track.</summary>
    private static string DescribeSound(Mp4File movie) => movie.Sound switch
    {
        null => "none",
        { UnavailableReason: { } reason } => "not played: " + reason,
        { } sound => string.Create(CultureInfo.InvariantCulture,
            $"AAC LC (decoded by FFmpeg), {(sound.Channels == 2 ? "stereo" : "mono")}, {sound.SampleRate:N0} Hz, " +
            $"{sound.DurationSeconds:F2} s")
    };
}

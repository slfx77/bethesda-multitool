using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Encodes a Bink 2 movie to MP4: its pictures go to FFmpeg as they are decoded, its sound as a WAV.</summary>
/// <remarks>
///     FFmpeg cannot read the movie itself, and the pictures of one movie would fill up to 208 GB as files.
///     The MP4 states BT.709, which a player assumes for movies of this size anyway.
/// </remarks>
internal static class Bink2MovieExport
{
    private const double RoundingTolerance = 1e-6;

    /// <summary>Writes the movie, or the part of it from the picture shown at <paramref name="start" />.</summary>
    /// <param name="movie">The parsed movie; it must stay readable until this returns.</param>
    /// <param name="start">Where the part starts, in seconds.</param>
    /// <param name="end">Where the part ends, in seconds, or null for the movie's end.</param>
    /// <param name="temporary">A folder for the sound, which the caller removes.</param>
    /// <param name="destination">The MP4 to write.</param>
    /// <param name="cancellationToken">Cancels between pictures and ends FFmpeg.</param>
    /// <exception cref="InvalidDataException">The movie is damaged, the part is empty, or FFmpeg failed.</exception>
    /// <exception cref="NotSupportedException">The movie's sound is of a kind this build does not decode.</exception>
    internal static async Task WriteMp4Async(Bink2File movie, double start, double? end, string temporary,
        string destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movie);
        var rate = movie.FramesPerSecond;
        var first = (int)Math.Min((start * rate) + RoundingTolerance, movie.FrameCount);
        var last = end is { } stop
            ? (int)Math.Min(Math.Ceiling((stop * rate) - RoundingTolerance), movie.FrameCount)
            : movie.FrameCount;
        if (first >= last)
        {
            throw new InvalidDataException("The selected range contains no display frames.");
        }

        var culture = CultureInfo.InvariantCulture;
        var arguments = "-hide_banner -loglevel error -y -f rawvideo -pixel_format rgba ";
        arguments += string.Create(culture, $"-video_size {movie.Width}x{movie.Height} ");
        arguments += string.Create(culture,
            $"-framerate {movie.FrameRateDividend}/{movie.FrameRateDivisor} -i pipe:0 ");
        var track = Bink2AudioDecoder.DefaultTrack(movie);
        if (track >= 0)
        {
            var header = movie.SoundTracks[track];
            var sound = Bink2AudioDecoder.Inspect(movie, track, cancellationToken);
            var pcm = await Bink2AudioDecoder.DecodePcmAsync(movie, sound, cancellationToken).ConfigureAwait(false);
            var wave = Path.Combine(temporary, "movie-sound.wav");
            await File.WriteAllBytesAsync(wave, WavWriter.BuildPcm(pcm, header.SampleRate, 16, header.Channels),
                cancellationToken).ConfigureAwait(false);
            arguments += string.Create(culture, $"-ss {first / rate:0.######} -i {FfmpegRunner.Quote(wave)} ");
        }

        if (end is not null)
        {
            arguments += string.Create(culture, $"-t {(last - first) / rate:0.######} ");
        }

        arguments += "-vf pad=ceil(iw/2)*2:ceil(ih/2)*2,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p "
                     + "-colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv "
                     + $"-c:v libx264 -bf 0 -c:a aac -movflags +faststart -f mp4 {FfmpegRunner.OutputToken}";
        var result = await FfmpegRunner.RunToFileAsync(arguments, destination,
            writeInput: (input, token) => WritePicturesAsync(movie, first, last, input, token),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!result.Success)
        {
            throw new InvalidDataException(result.ErrorMessage);
        }
    }

    /// <summary>Decodes from the key frame before the part and writes the part's pictures as RGBA.</summary>
    private static async Task WritePicturesAsync(Bink2File movie, int first, int last, Stream output,
        CancellationToken cancellationToken)
    {
        var decoder = new Bink2PictureDecoder(movie.Format);
        var coded = Array.Empty<byte>();
        var rgba = new byte[movie.Width * movie.Height * 4];
        for (var frame = movie.FindKeyFrame(first); frame < last; frame++)
        {
            decoder.Decode(movie.ReadPicture(frame, ref coded), movie.IsKeyFrame(frame), cancellationToken);
            if (frame >= first)
            {
                Bink2ColorConverter.ToRgba(decoder, rgba);
                await output.WriteAsync(rgba, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}

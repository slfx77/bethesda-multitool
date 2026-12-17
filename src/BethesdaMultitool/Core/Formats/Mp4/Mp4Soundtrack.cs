using System.Diagnostics;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Mp4;

/// <summary>Decodes an MP4 file's AAC sound through FFmpeg, as 16-bit PCM cut to the sound's presentation.</summary>
/// <remarks>
///     FFmpeg gets the frames as ADTS (<see cref="Mp4File.ReadSoundAdts" />) and returns 1,024 sample frames for each;
///     the samples the edit skips at the start and those past the presentation's end are dropped here. The remaster's
///     movie keeps 2,667,520 of the 2,668,544 decoded sample frames, and every one of them is zero: its sound is
///     silent.
/// </remarks>
internal static class Mp4Soundtrack
{
    /// <summary>The sound's PCM: interleaved signed 16-bit little-endian samples.</summary>
    /// <param name="file">The indexed file.</param>
    /// <param name="cancellationToken">Cancels the decoding.</param>
    /// <returns>A new array of <see cref="Mp4Sound.SampleFrames" /> sample frames.</returns>
    /// <exception cref="InvalidOperationException">The file has no sound track that plays.</exception>
    /// <exception cref="InvalidDataException">
    ///     FFmpeg is missing or fails, or returns fewer samples than the presentation needs.
    /// </exception>
    internal static async Task<byte[]> DecodePcmAsync(Mp4File file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        var sound = file.Sound is { UnavailableReason: null } playable
            ? playable
            : throw new InvalidOperationException($"'{file.Name}' has no sound track that plays.");
        var frameBytes = sizeof(short) * sound.Channels;
        var decoded = (long)sound.FrameCount * 1024 * frameBytes;
        if (decoded > Array.MaxLength)
        {
            throw new InvalidDataException($"The sound of '{file.Name}' is too long to decode.");
        }

        var ffmpeg = FfmpegLocator.FfmpegPath ?? throw new InvalidDataException(FfmpegRunner.MissingFfmpegMessage);
        var command = new ProcessStartInfo(ffmpeg)
        {
            Arguments =
                "-hide_banner -loglevel error -xerror -f aac -i pipe:0 -map 0:a:0 -c:a pcm_s16le -f s16le pipe:1"
        };
        var result = await FfmpegPipeRunner.RunAsync(command, file.ReadSoundAdts(), cancellationToken,
            maximumOutputBytes: (int)decoded).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!result.Success)
        {
            throw new InvalidDataException($"The sound of '{file.Name}' did not decode: {result.Error}");
        }

        var start = sound.SkipFrames * frameBytes;
        var length = sound.SampleFrames * frameBytes;
        if (result.Output.Length % frameBytes != 0 || start + length > result.Output.Length)
        {
            throw new InvalidDataException(
                $"FFmpeg returned {result.Output.Length:N0} bytes of the sound of '{file.Name}', short of its " +
                $"{start + length:N0}.");
        }

        return result.Output.AsSpan((int)start, (int)length).ToArray();
    }
}

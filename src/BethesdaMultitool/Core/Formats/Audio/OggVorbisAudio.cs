using System.Diagnostics;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>Reads Vorbis stream metadata and exports PCM at the original channel count and sample rate.</summary>
internal static class OggVorbisAudio
{
    internal static bool HasOggHeader(ReadOnlySpan<byte> data) => data.StartsWith("OggS"u8);

    internal static OggVorbisContainerInfo Read(byte[] data, CancellationToken cancellationToken = default) =>
        OggVorbisContainerReader.Read(data, cancellationToken: cancellationToken) ??
        throw new InvalidDataException("Expected a complete single-stream Ogg Vorbis file.");

    internal static async Task<byte[]> DecodeAsync(byte[] data, CancellationToken cancellationToken)
    {
        var info = Read(data, cancellationToken);
        var bytesPerFrame = sizeof(short) * info.Channels;
        if (info.SampleFrames > (Array.MaxLength - WavWriter.HeaderLength) / bytesPerFrame ||
            info.SampleRate > int.MaxValue / bytesPerFrame)
        {
            throw new InvalidDataException("The declared Vorbis stream exceeds the supported PCM WAV size or rate.");
        }

        var ffmpeg = FfmpegLocator.FfmpegPath ?? throw new InvalidDataException(FfmpegRunner.MissingFfmpegMessage);
        var command = new ProcessStartInfo(ffmpeg)
        {
            Arguments = "-hide_banner -loglevel error -xerror -f ogg -i pipe:0 -map 0:a:0 -c:a pcm_s16le -f s16le pipe:1"
        };
        var result = await FfmpegPipeRunner.RunAsync(command, data, cancellationToken,
            maximumOutputBytes: (int)info.SampleFrames * bytesPerFrame).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!result.Success)
        {
            throw new InvalidDataException($"Ogg Vorbis decode failed: {result.Error}");
        }
        if (result.Output.Length == 0 || result.Output.Length % bytesPerFrame != 0)
        {
            throw new InvalidDataException("FFmpeg returned incomplete Vorbis PCM frames.");
        }
        return WavWriter.BuildPcm(result.Output, info.SampleRate, 16, info.Channels);
    }
}

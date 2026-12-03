using System.Buffers.Binary;
using System.Diagnostics;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>Reads RIFF/WAVE ATRAC3, including the Oblivion PSP music stored with an .rws extension.</summary>
internal static class Atrac3Wave
{
    internal const string MissingFfmpegMessage = FfmpegRunner.MissingFfmpegMessage;
    internal static bool IsDecoderAvailable => FfmpegLocator.IsAvailable;

    /// <summary>Identifies an ATRAC3 fmt tag in a full file or a browser's bounded prefix.</summary>
    internal static bool IsAtrac3(ReadOnlySpan<byte> bytes) => TryRead(bytes, prefixOnly: true, out _);

    /// <summary>Decodes to canonical signed 16-bit PCM WAVE with the user-installed FFmpeg.</summary>
    internal static Task<byte[]> DecodeAsync(byte[] bytes, CancellationToken token = default) =>
        DecodeAsync(bytes, FfmpegLocator.FfmpegPath, token);

    internal static async Task<byte[]> DecodeAsync(byte[] bytes, string? ffmpegPath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!TryRead(bytes, prefixOnly: false, out var layout))
        {
            throw new InvalidDataException("Incomplete or invalid ATRAC3 RIFF/WAVE audio.");
        }
        if (ffmpegPath is null)
        {
            throw new InvalidDataException(MissingFfmpegMessage);
        }

        // Returning raw PCM through the pipe lets WavWriter record the actual decoded length.
        var command = new ProcessStartInfo(ffmpegPath)
        {
            Arguments = "-hide_banner -loglevel error -xerror -f wav -i pipe:0 -map 0:a:0 -c:a pcm_s16le -f s16le pipe:1"
        };
        var result = await FfmpegPipeRunner.RunAsync(command, bytes.AsMemory(0, layout.RiffLength), token,
                maximumOutputBytes: layout.MaximumPcmBytes)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!result.Success)
        {
            throw new InvalidDataException($"ATRAC3 decode failed: {result.Error}");
        }
        if (result.Output.Length == 0 || result.Output.Length % (2 * layout.Channels) != 0)
        {
            throw new InvalidDataException("FFmpeg produced an invalid ATRAC3 PCM frame count.");
        }
        return WavWriter.BuildPcm(result.Output, layout.SampleRate, 16, layout.Channels);
    }

    private static bool TryRead(ReadOnlySpan<byte> bytes, bool prefixOnly, out Layout layout)
    {
        layout = default;
        if (!RiffWaveFile.IsRiffWave(bytes))
        {
            return false;
        }
        var end = 8L + BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (!prefixOnly && end > bytes.Length)
        {
            return false;
        }

        var channels = 0;
        var rate = 0;
        var blockAlign = 0;
        long dataSize = -1;
        long offset = 12;
        while (offset + 8 <= end && offset + 8 <= bytes.Length)
        {
            var chunk = bytes[(int)offset..];
            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            var next = offset + 8 + size + (size & 1);
            if (next > end)
            {
                return false;
            }
            if (chunk.StartsWith("fmt "u8))
            {
                if (channels != 0 || size < 16 || chunk.Length < 10 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(chunk[8..]) != 0x0270)
                {
                    return false;
                }
                if (prefixOnly)
                {
                    return true;
                }
                channels = BinaryPrimitives.ReadUInt16LittleEndian(chunk[10..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(chunk[12..]);
                blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(chunk[20..]);
                if (channels is < 1 or > 8 || rate <= 0 || (long)rate * channels * 2 > int.MaxValue || blockAlign == 0)
                {
                    return false;
                }
            }
            else if (chunk.StartsWith("data"u8))
            {
                if (dataSize >= 0)
                {
                    return false;
                }
                dataSize = size;
            }
            offset = next;
        }
        if (prefixOnly || offset != end || channels == 0 || dataSize <= 0 || dataSize % blockAlign != 0)
        {
            return false;
        }

        // One ATRAC3 block decodes to at most 1024 sample frames.
        var maximumPcmBytes = dataSize / blockAlign * 1024 * channels * 2;
        if (maximumPcmBytes > Array.MaxLength - WavWriter.HeaderLength)
        {
            return false;
        }
        layout = new Layout((int)end, rate, channels, (int)maximumPcmBytes);
        return true;
    }

    private readonly record struct Layout(int RiffLength, int SampleRate, int Channels, int MaximumPcmBytes);
}

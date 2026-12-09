using System.Buffers.Binary;
using System.Diagnostics;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     RIFF/XWMA audio (WMA v2 or WMA Pro packets), including Skyrim's Xbox 360 music. FFmpeg decodes the packets; the
///     dpds table's last position, counted at the stored sample depth, fixes the PCM16 length the decode must give.
/// </summary>
internal static class XwmaFile
{
    internal static bool HasSignature(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("XWMA"u8);

    internal static async Task<byte[]> DecodeAsync(byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (channels, rate, decodedBytes) = ReadLayout(bytes);
        var executable = FfmpegLocator.FfmpegPath ?? throw new InvalidDataException(FfmpegRunner.MissingFfmpegMessage);
        var command = new ProcessStartInfo(executable)
        {
            Arguments = "-hide_banner -loglevel error -xerror -f xwma -i pipe:0 -map 0:a:0 -c:a pcm_s16le -f s16le pipe:1"
        };
        var result = await FfmpegPipeRunner.RunAsync(command, bytes, token,
                maximumOutputBytes: decodedBytes ?? Array.MaxLength - WavWriter.HeaderLength)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!result.Success)
        {
            throw new InvalidDataException($"XWMA decode failed: {result.Error}");
        }

        if (result.Output.Length == 0 || result.Output.Length % (channels * 2) != 0 ||
            (decodedBytes.HasValue && result.Output.Length != decodedBytes.Value))
        {
            throw new InvalidDataException("XWMA PCM length differs from its decoded packet positions.");
        }

        return WavWriter.BuildPcm(result.Output, rate, 16, channels);
    }

    internal static (int Channels, int Rate, int? DecodedBytes) ReadLayout(ReadOnlySpan<byte> bytes)
    {
        if (!HasSignature(bytes) || BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) != bytes.Length - 8)
        {
            throw new InvalidDataException("Incomplete XWMA RIFF envelope.");
        }

        ReadOnlySpan<byte> format = default;
        ReadOnlySpan<byte> positions = default;
        var dataBytes = 0;
        for (var offset = 12; offset < bytes.Length;)
        {
            var chunk = bytes[offset..];
            if (chunk.Length < 8)
            {
                throw new InvalidDataException("Incomplete XWMA chunk header.");
            }

            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            var extent = 8L + size + (size & 1);
            if (extent > chunk.Length)
            {
                throw new InvalidDataException("Incomplete XWMA chunk payload.");
            }

            var value = chunk.Slice(8, (int)size);
            if (chunk.StartsWith("fmt "u8))
            {
                if (!format.IsEmpty || size < 16)
                {
                    throw new InvalidDataException("Invalid XWMA format descriptor.");
                }

                format = value;
            }
            else if (chunk.StartsWith("dpds"u8))
            {
                if (!positions.IsEmpty || size == 0 || size % 4 != 0)
                {
                    throw new InvalidDataException("Invalid XWMA decoded packet positions.");
                }

                positions = value;
            }
            else if (chunk.StartsWith("data"u8))
            {
                if (dataBytes != 0 || size == 0)
                {
                    throw new InvalidDataException("Missing or duplicate XWMA audio packets.");
                }

                dataBytes = (int)size;
            }
            offset += (int)extent;
        }

        if (format.IsEmpty || dataBytes == 0 ||
            BinaryPrimitives.ReadUInt16LittleEndian(format) is not (0x0161 or 0x0162))
        {
            throw new InvalidDataException("Missing or unsupported XWMA audio format or packet data.");
        }

        var channels = BinaryPrimitives.ReadUInt16LittleEndian(format[2..]);
        var rate = BinaryPrimitives.ReadInt32LittleEndian(format[4..]);
        var align = BinaryPrimitives.ReadUInt16LittleEndian(format[12..]);
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(format[14..]);
        if (channels is 0 or > 8 || rate <= 0 || (long)rate * channels * 2 > int.MaxValue || align == 0 ||
            bits is 0 or > 32 || bits % 8 != 0)
        {
            throw new InvalidDataException("Invalid XWMA sample or packet layout.");
        }

        if (positions.IsEmpty)
        {
            return (channels, rate, null);
        }

        if ((dataBytes + (long)align - 1) / align != positions.Length / 4)
        {
            throw new InvalidDataException("XWMA packet count differs from its decoded packet positions.");
        }

        // The stored positions count bytes at the declared sample depth. The output always uses PCM16.
        var frameBytes = channels * (bits / 8);
        uint previous = 0;
        for (var offset = 0; offset < positions.Length; offset += 4)
        {
            var position = BinaryPrimitives.ReadUInt32LittleEndian(positions[offset..]);
            if (position < previous || position % frameBytes != 0)
            {
                throw new InvalidDataException("Invalid XWMA decoded packet position.");
            }

            previous = position;
        }
        var pcmBytes = (long)previous / frameBytes * channels * 2;
        if (pcmBytes == 0 || pcmBytes > Array.MaxLength - WavWriter.HeaderLength)
        {
            throw new InvalidDataException("XWMA decoded length is empty or too large.");
        }

        return (channels, rate, (int)pcmBytes);
    }
}

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>Reads RIFF/WAVE ATRAC3, including the Oblivion PSP music stored with an .rws extension.</summary>
internal static class Atrac3Wave
{
    internal const string MissingFfmpegMessage = FfmpegRunner.MissingFfmpegMessage;
    internal static bool IsDecoderAvailable => FfmpegLocator.IsAvailable;

    /// <summary>
    ///     Reads what <c>audio info</c> reports of an ATRAC3 RIFF/WAVE without decoding it: the format and blocks, the
    ///     fact chunk's two numbers and the <c>smpl</c> loops. The whole file must be present, as for a decode.
    /// </summary>
    internal static Info Read(ReadOnlySpan<byte> bytes, string name)
    {
        if (!TryRead(bytes, prefixOnly: false, out var layout))
        {
            throw new InvalidDataException($"'{name}' is an incomplete or invalid ATRAC3 RIFF/WAVE.");
        }

        return new Info(layout.SampleRate, layout.Channels, layout.BlockAlign, layout.DataLength, layout.FactFrames,
            layout.FactOffset, layout.Loops, bytes.Length - layout.RiffLength);
    }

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
        long? factFrames = null;
        long? factOffset = null;
        var loops = ImmutableArray<Loop>.Empty;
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
            else if (chunk.StartsWith("fact"u8) && size >= 4 && chunk.Length >= 12)
            {
                factFrames = BinaryPrimitives.ReadUInt32LittleEndian(chunk[8..]);
                if (size >= 8 && chunk.Length >= 16)
                {
                    factOffset = BinaryPrimitives.ReadUInt32LittleEndian(chunk[12..]);
                }
            }
            else if (chunk.StartsWith("smpl"u8) && chunk.Length >= 8 + size)
            {
                loops = ReadLoops(chunk.Slice(8, (int)size));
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
        layout = new Layout((int)end, rate, channels, (int)maximumPcmBytes, blockAlign, dataSize, factFrames,
            factOffset, loops);
        return true;
    }

    /// <summary>The loops of a <c>smpl</c> body: a 36-byte header (loop count at 28), then 24 bytes a loop.</summary>
    private static ImmutableArray<Loop> ReadLoops(ReadOnlySpan<byte> body)
    {
        if (body.Length < 36)
        {
            return [];
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(body[28..]);
        if (count > (body.Length - 36) / 24)
        {
            return [];
        }

        var loops = ImmutableArray.CreateBuilder<Loop>((int)count);
        for (var i = 0; i < (int)count; i++)
        {
            var loop = body[(36 + 24 * i)..];
            loops.Add(new Loop(BinaryPrimitives.ReadUInt32LittleEndian(loop[4..]),
                BinaryPrimitives.ReadUInt32LittleEndian(loop[8..]),
                BinaryPrimitives.ReadUInt32LittleEndian(loop[12..])));
        }

        return loops.MoveToImmutable();
    }

    private readonly record struct Layout(int RiffLength, int SampleRate, int Channels, int MaximumPcmBytes,
        int BlockAlign, long DataLength, long? FactFrames, long? FactOffset, ImmutableArray<Loop> Loops);

    /// <summary>An ATRAC3 RIFF/WAVE as <see cref="Read" /> finds it.</summary>
    /// <param name="SampleRate">The fmt chunk's sample rate.</param>
    /// <param name="Channels">The fmt chunk's channel count.</param>
    /// <param name="BlockAlign">The bytes of one coded block, every channel's.</param>
    /// <param name="DataLength">The data chunk's bytes, whole blocks.</param>
    /// <param name="FactFrames">The fact chunk's first number, the frames it states; null with no fact chunk.</param>
    /// <param name="FactOffset">
    ///     The fact chunk's second number, or null. In all 54 Oblivion PSP tracks that loop, the loop starts on this
    ///     frame and ends FactFrames later, less one.
    /// </param>
    /// <param name="Loops">The <c>smpl</c> chunk's loops, in stored order.</param>
    /// <param name="TrailingBytes">Bytes after the RIFF's declared end, which no decode reads.</param>
    internal sealed record Info(int SampleRate, int Channels, int BlockAlign, long DataLength, long? FactFrames,
        long? FactOffset, ImmutableArray<Loop> Loops, long TrailingBytes)
    {
        /// <summary>The frames one block decodes to (FFmpeg gave 4,779 x 1,024 for the 2006-11-21 title).</summary>
        public const int FramesPerBlock = 1024;

        /// <summary>The whole blocks of the data chunk.</summary>
        public long Blocks => DataLength / BlockAlign;

        /// <summary>The frames the blocks decode to.</summary>
        public long DecodedFrames => Blocks * FramesPerBlock;

        /// <summary>The fact chunk's frames, else the blocks'.</summary>
        public long Frames => FactFrames ?? DecodedFrames;

        /// <summary>The duration of <see cref="Frames" />.</summary>
        public double DurationSeconds => (double)Frames / SampleRate;

        /// <summary>The coded rate: one block every 1,024 frames.</summary>
        public double KilobitsPerSecond => BlockAlign * 8.0 * SampleRate / FramesPerBlock / 1000;
    }

    /// <summary>A <c>smpl</c> loop: its type (0 forward) and its first and last frame.</summary>
    internal readonly record struct Loop(uint Type, uint Start, uint End);
}

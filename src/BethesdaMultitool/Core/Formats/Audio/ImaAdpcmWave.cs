using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     RIFF/WAVE in Microsoft IMA ADPCM (format tag 0x0011): every sound of the Fallout: New Vegas PlayStation 3
///     release, its voice lines (<c>.adp</c>) and its effects (<c>.wav</c>). FFmpeg decodes the blocks; the
///     <c>fact</c> chunk's frame count ends the sound.
///     <para>
///         Measured December 14, 2026 over the PS3 retail disc's FALLOUT - VOICES1.BSA to VOICES4.BSA and FALLOUT -
///         SOUND.BSA: 59,337 sounds (52,920 voice lines, 6,417 effects), every one format 0x0011 at 4 bits with a 20-byte
///         <c>fmt </c> chunk (an extra size of 2, then the frames per block), then <c>fact</c> and <c>data</c>. A block is
///         256, 512, 1,024 or 2,048 bytes and holds (block - 4 x channels) x 2 / channels + 1 frames (505, 1,017 or
///         2,041): per channel a 4-byte header (the first sample, the step index, a reserved byte), then 4-byte words of
///         eight 4-bit codes, channel by channel. Mono and stereo, 8,000 to 48,000 Hz.
///     </para>
///     <para>
///         FFmpeg decodes the last block as far as its whole words go, so it gives 0 to 7 frames more than the
///         <c>fact</c> count on this disc (the codes left in the last word); the sound is cut to the <c>fact</c> count,
///         which is never more than FFmpeg's frames there. 315 effects (282 of them loops) carry one more block after the
///         RIFF's declared end: it is outside the file's chunks and is not decoded. On every 250th sound in path order
///         (242) FFmpeg's samples equal an independent decoder's (the standard IMA ADPCM step and index tables), sample
///         for sample. How the PS3 game decodes them was not read.
///     </para>
/// </summary>
internal static class ImaAdpcmWave
{
    /// <summary>Bits per code; the only depth this reader takes (the only one the PS3 disc holds).</summary>
    private const int BitsPerCode = 4;

    /// <summary>Whether FFmpeg can be found, looking again when it was not found before.</summary>
    internal static bool IsDecoderAvailable => (FfmpegLocator.FfmpegPath ?? FfmpegLocator.Rescan()) is not null;

    /// <summary>True when the bytes are RIFF/WAVE whose first <c>fmt </c> chunk declares IMA ADPCM.</summary>
    internal static bool IsImaAdpcm(ReadOnlySpan<byte> bytes) => RiffWaveFile.IsImaAdpcm(bytes);

    /// <summary>
    ///     Reads the chunks inside the RIFF's declared length: one <c>fmt </c> chunk in IMA ADPCM at 4 bits whose
    ///     frames per block follow from its block size, an optional <c>fact</c> chunk, one <c>data</c> chunk, and a walk
    ///     that ends exactly at the declared length. Bytes after that length are counted, never read.
    /// </summary>
    /// <exception cref="InvalidDataException">The bytes are not such a file; the message says why.</exception>
    internal static Layout Read(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!RiffWaveFile.IsRiffWave(bytes))
        {
            throw new InvalidDataException($"'{name}' is not a RIFF/WAVE file.");
        }

        var end = 8L + BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (end > bytes.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' declares {end:N0} RIFF bytes and holds {bytes.Length:N0}."));
        }

        Format? format = null;
        long? fact = null;
        var (dataOffset, dataLength) = (-1L, 0L);
        var position = 12L;
        while (position < end)
        {
            if (position + 8 > end)
            {
                throw new InvalidDataException($"'{name}' ends inside a chunk header.");
            }

            var chunk = bytes[(int)position..];
            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            var next = position + 8 + size + (size & 1);
            if (position + 8 + size > end)
            {
                throw new InvalidDataException($"'{name}' has a chunk that runs past the RIFF's end.");
            }

            if (chunk.StartsWith("fmt "u8) && format is null)
            {
                format = ReadFormat(chunk.Slice(8, (int)size), name);
            }
            else if (chunk.StartsWith("fact"u8) && fact is null && size >= 4)
            {
                fact = BinaryPrimitives.ReadUInt32LittleEndian(chunk[8..]);
            }
            else if (chunk.StartsWith("data"u8))
            {
                if (dataOffset >= 0)
                {
                    throw new InvalidDataException($"'{name}' has two data chunks.");
                }

                (dataOffset, dataLength) = (position + 8, size);
            }

            // A pad byte may sit past the declared end only after the last chunk.
            position = Math.Min(next, end);
        }

        if (format is not { } stated)
        {
            throw new InvalidDataException($"'{name}' has no fmt chunk.");
        }

        if (dataOffset < 0 || dataLength == 0)
        {
            throw new InvalidDataException($"'{name}' has no audio data.");
        }

        var rest = (int)(dataLength % stated.BlockAlign);
        if (rest != 0 && rest < 4 * stated.Channels)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' ends {rest} byte(s) into a block, short of its {4 * stated.Channels}-byte header."));
        }

        var layout = new Layout(stated.SampleRate, stated.Channels, stated.BlockAlign, stated.FramesPerBlock,
            (int)dataOffset, (int)dataLength, fact, (int)end, bytes.Length - (int)end);
        if (layout.DecodedFrames * layout.Channels * 2 > Array.MaxLength - WavWriter.HeaderLength)
        {
            throw new InvalidDataException($"'{name}' decodes to more samples than one array holds.");
        }

        return layout;
    }

    /// <summary>
    ///     Decodes to canonical 16-bit PCM WAVE with the user-installed FFmpeg. With <paramref name="maximumPcmBytes" />,
    ///     a file whose blocks decode to more is refused before FFmpeg starts, and FFmpeg is looked for again when none
    ///     was found, as the XWMA preview does.
    /// </summary>
    internal static Task<byte[]> DecodeAsync(byte[] bytes, CancellationToken token, int? maximumPcmBytes = null) =>
        DecodeAsync(bytes, () => FfmpegLocator.FfmpegPath ?? (maximumPcmBytes.HasValue ? FfmpegLocator.Rescan() : null),
            maximumPcmBytes, token);

    /// <summary>Decodes with the FFmpeg at <paramref name="ffmpegPath" />; null reports FFmpeg as missing.</summary>
    internal static Task<byte[]> DecodeAsync(byte[] bytes, string? ffmpegPath, CancellationToken token) =>
        DecodeAsync(bytes, () => ffmpegPath, null, token);

    private static async Task<byte[]> DecodeAsync(byte[] bytes, Func<string?> locate, int? maximumPcmBytes,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        var layout = Read(bytes, "IMA ADPCM audio");
        var decodedBytes = (int)(layout.DecodedFrames * layout.Channels * 2);
        if (maximumPcmBytes is { } limit && decodedBytes > limit)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The decoded IMA ADPCM audio ({decodedBytes} bytes) exceeds the {limit}-byte limit."));
        }

        var executable = locate() ?? throw new InvalidDataException(FfmpegRunner.MissingFfmpegMessage);
        var command = new ProcessStartInfo(executable)
        {
            Arguments = "-hide_banner -loglevel error -xerror -f wav -i pipe:0 -map 0:a:0 -c:a pcm_s16le -f s16le pipe:1"
        };
        var result = await FfmpegPipeRunner.RunAsync(command, bytes.AsMemory(0, layout.RiffLength), token,
                maximumOutputBytes: decodedBytes)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!result.Success)
        {
            throw new InvalidDataException($"IMA ADPCM decode failed: {result.Error}");
        }

        if (result.Output.Length != decodedBytes)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"FFmpeg gave {result.Output.Length} PCM bytes where the blocks hold {decodedBytes}."));
        }

        return WavWriter.BuildPcm(result.Output.AsSpan(0, (int)(layout.Frames * layout.Channels * 2)),
            layout.SampleRate, 16, layout.Channels);
    }

    /// <summary>
    ///     The <c>fmt </c> fields this reader takes: format 0x0011 at 4 bits, 1 to 8 channels, a rate, and a block whose
    ///     size after the channel headers is whole 4-byte words for every channel and whose stated frames per block are
    ///     the header's sample plus eight a word.
    /// </summary>
    private static Format ReadFormat(ReadOnlySpan<byte> chunk, string name)
    {
        if (chunk.Length < 20)
        {
            throw new InvalidDataException($"'{name}' has a fmt chunk too short for IMA ADPCM.");
        }

        var tag = BinaryPrimitives.ReadUInt16LittleEndian(chunk);
        var channels = (int)BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..]);
        var rate = BinaryPrimitives.ReadInt32LittleEndian(chunk[4..]);
        var blockAlign = (int)BinaryPrimitives.ReadUInt16LittleEndian(chunk[12..]);
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(chunk[14..]);
        var extra = BinaryPrimitives.ReadUInt16LittleEndian(chunk[16..]);
        var framesPerBlock = (int)BinaryPrimitives.ReadUInt16LittleEndian(chunk[18..]);
        if (tag != RiffWaveFile.ImaAdpcmFormatTag || bits != BitsPerCode || extra < 2)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' declares format 0x{tag:X4} at {bits} bits; only IMA ADPCM (0x0011) at " +
                $"{BitsPerCode} bits decodes here."));
        }

        var words = blockAlign - 4 * channels;
        if (channels is < 1 or > 8 || rate <= 0 || words <= 0 || words % (4 * channels) != 0 ||
            framesPerBlock != words / (4 * channels) * 8 + 1)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' states {channels} channel(s) at {rate} Hz in {blockAlign}-byte blocks of " +
                $"{framesPerBlock} frames, which IMA ADPCM cannot hold."));
        }

        return new Format(rate, channels, blockAlign, framesPerBlock);
    }

    /// <summary>What a file's chunks state, for the decoder and for <c>audio info</c>.</summary>
    /// <param name="SampleRate">Frames a second.</param>
    /// <param name="Channels">Channels, interleaved in the decoded PCM.</param>
    /// <param name="BlockAlign">Bytes a block.</param>
    /// <param name="FramesPerBlock">Frames a whole block decodes to.</param>
    /// <param name="DataOffset">Where the data chunk's bytes begin.</param>
    /// <param name="DataLength">The data chunk's bytes.</param>
    /// <param name="FactFrames">The <c>fact</c> chunk's frame count, or null without one.</param>
    /// <param name="RiffLength">The bytes the RIFF declares, its 8-byte header included: what the decoder reads.</param>
    /// <param name="TrailingBytes">Bytes after the RIFF's declared end, never decoded.</param>
    internal sealed record Layout(
        int SampleRate,
        int Channels,
        int BlockAlign,
        int FramesPerBlock,
        int DataOffset,
        int DataLength,
        long? FactFrames,
        int RiffLength,
        int TrailingBytes)
    {
        /// <summary>The data chunk's whole blocks.</summary>
        public int WholeBlocks => DataLength / BlockAlign;

        /// <summary>The bytes of the last block when the data ends inside one; 0 when it ends on a block boundary.</summary>
        public int PartialBlockBytes => DataLength % BlockAlign;

        /// <summary>
        ///     The frames FFmpeg decodes: every whole block's, then the last block's header sample and eight for each of
        ///     its whole words.
        /// </summary>
        public long DecodedFrames => (long)WholeBlocks * FramesPerBlock +
                                     (PartialBlockBytes == 0
                                         ? 0
                                         : 1 + (PartialBlockBytes - 4 * Channels) / (4 * Channels) * 8);

        /// <summary>The sound's frames: the <c>fact</c> count when it is at most the decoded frames, else those.</summary>
        public long Frames => FactFrames is { } fact && fact <= DecodedFrames ? fact : DecodedFrames;

        /// <summary>Seconds of sound.</summary>
        public double DurationSeconds => (double)Frames / SampleRate;
    }

    private readonly record struct Format(int SampleRate, int Channels, int BlockAlign, int FramesPerBlock);
}

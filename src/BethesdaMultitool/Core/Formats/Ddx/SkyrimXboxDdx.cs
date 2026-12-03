// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using DDXConv;
using DDXConv.Compression;

namespace BethesdaMultitool.Core.Formats.Ddx;

/// <summary>Version-five 3XDO stores one GPU allocation or splits the mip chain, base and optional larger level.</summary>
internal static class SkyrimXboxDdx
{
    private const int HeaderBytes = 0x4C;
    private const int SurfaceHeaderBytes = 0x34;
    private const int SurfacePrefixBytes = 0x1C;

    private readonly record struct StreamPart(int StoredAt, int StoredBytes, int OutputAt, int OutputBytes);

    internal static bool IsVersionFive(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 8 && bytes.StartsWith("3XDO"u8) && BinaryPrimitives.ReadUInt16BigEndian(bytes[6..]) == 5;

    /// <summary>Carves the complete encoded texture from the beginning of the supplied bytes without inflating.</summary>
    internal static bool TryReadLayout(ReadOnlySpan<byte> bytes, out SkyrimXboxDdxLayout layout)
    {
        layout = default;
        if (!IsVersionFive(bytes)) return false;
        try
        {
            layout = ReadLayout(bytes, out _, out _, out _, out _);
            return true;
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException)
        {
            return false;
        }
    }

    private static SkyrimXboxDdxLayout ReadLayout(ReadOnlySpan<byte> bytes, out OblivionXboxFetch outputFetch,
        out StreamPart mipStream, out StreamPart baseStream, out StreamPart largerStream)
    {
        if (bytes.Length < HeaderBytes || !IsVersionFive(bytes))
            throw new InvalidDataException("Incomplete version-five Xbox 3XDO header.");
        var fetch = ReadFetch(bytes.Slice(0x24, 24));
        if (fetch.Levels < 2)
            throw new NotSupportedException("Unsupported version-five Xbox 3XDO texture surface.");

        var total = Word(bytes, 0x3C);
        var first = Word(bytes, 0x40);
        var second = Word(bytes, 0x44);
        var third = Word(bytes, 0x48);
        var stored = HeaderBytes + (long)first + second + third + (third == 0 ? 0 : SurfaceHeaderBytes);
        if (stored > bytes.Length || first == 0 || total == 0 ||
            total > OblivionXboxTextureContainer.MaximumOutputBytes || (third != 0 && second == 0))
            throw new InvalidDataException("Invalid version-five Xbox 3XDO texture bounds.");

        int secondAt = HeaderBytes + (int)first;
        int thirdHeaderAt = secondAt + (int)second;
        int largeSize = 0;
        outputFetch = fetch;
        if (third != 0)
        {
            var header = bytes.Slice(thirdHeaderAt, SurfaceHeaderBytes);
            if (!header[..SurfacePrefixBytes].SequenceEqual(bytes.Slice(8, SurfacePrefixBytes)))
                throw new InvalidDataException("Version-five Xbox 3XDO extra surface header disagrees with the first.");
            var large = ReadFetch(header[SurfacePrefixBytes..]);
            if (large.Levels != 1 || large.MipAddress != 0 || large.Format != fetch.Format ||
                large.Width != 2 * fetch.Width || large.Height != 2 * fetch.Height)
                throw new InvalidDataException("Version-five Xbox 3XDO extra surface does not precede the mip chain.");
            largeSize = checked((int)OblivionXboxTextureContainer.BaseSurfaceBytes(large));
            outputFetch = large with { MaxMip = fetch.MaxMip + 1, MipAddress = largeSize / 4096 };
        }

        var baseSize = fetch.MipAddress * 4096;
        if (second == 0 && fetch.Format != 0x12)
            throw new NotSupportedException("Unsupported single-stream version-five Xbox 3XDO format.");
        if ((second != 0 && (baseSize != OblivionXboxTextureContainer.BaseSurfaceBytes(fetch) ||
                             baseSize + largeSize >= total)) ||
            !OblivionXboxTextureContainer.FitsAllocation(outputFetch, (int)total))
            throw new InvalidDataException("Invalid version-five Xbox 3XDO mip allocation.");

        int firstSize = second == 0 ? (int)total : checked((int)(total - largeSize - baseSize));
        // A single stream already has GPU order. Split chains store small mips first and the largest level last.
        mipStream = new StreamPart(HeaderBytes, (int)first, second == 0 ? 0 : largeSize + (int)baseSize, firstSize);
        baseStream = second == 0 ? default : new StreamPart(secondAt, (int)second, largeSize, (int)baseSize);
        largerStream = third == 0 ? default : new StreamPart(thirdHeaderAt + SurfaceHeaderBytes, (int)third, 0, largeSize);
        CheckStream(bytes, mipStream);
        CheckStream(bytes, baseStream);
        CheckStream(bytes, largerStream);
        int count = 1;
        if (third != 0)
        {
            count = 3;
        }
        else if (second != 0)
        {
            count = 2;
        }

        return new SkyrimXboxDdxLayout(outputFetch.Width, outputFetch.Height, outputFetch.Levels,
            outputFetch.Format | (outputFetch.Endian << 6), (int)stored, count, (int)total, (int)first);
    }

    internal static byte[] Rebuild(byte[] bytes, DecodeDiagnostics? diagnostics)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var layout = ReadLayout(bytes, out var fetch, out var mips, out var originalBase, out var larger);
        if (layout.StoredLength != bytes.Length)
            throw new InvalidDataException("Version-five Xbox 3XDO texture contains trailing bytes.");
        var gpu = new byte[layout.TotalBytes];
        Inflate(bytes, mips, gpu);
        Inflate(bytes, originalBase, gpu);
        Inflate(bytes, larger, gpu);
        if (!OblivionXboxTextureContainer.TryRebuildSurface(gpu, fetch, 0, out var dds, out var refusal))
            throw new InvalidDataException(refusal);

        if (diagnostics is not null)
        {
            // The checked Xenos untile visits each destination block once and throws on an invalid source address.
            // Publish those completed writes through DDXConv's per-block coverage interface.
            var blocks = (dds.Length - 128) / (fetch.Format == 0x12 ? 8 : 16);
            Span<byte> writes = stackalloc byte[256];
            writes.Fill(1);
            while (blocks > 0)
            {
                var count = Math.Min(writes.Length, blocks);
                diagnostics.RecordSurfaceCoverage(writes[..count]);
                blocks -= count;
            }
        }
        return dds;
    }

    private static uint Word(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);

    private static OblivionXboxFetch ReadFetch(ReadOnlySpan<byte> words)
    {
        var fetch = OblivionXboxFetch.Read(words);
        // A BC macro tile spans 32 four-texel blocks. Pitch is stored in units of 32 texels.
        var pitchUnits = (uint)((fetch.Width + 127) / 128 * 4);
        if (fetch is not { Type: 2, Dimension: 1, PackedMips: true, Tiled: true, Endian: 1 } ||
            Word(words, 0) != (0x80000002u | (pitchUnits << 22)) || Word(words, 12) != 0xD10 ||
            Word(words, 4) is not (0x52 or 0x53 or 0x54) || (Word(words, 8) >> 26) != 0 ||
            (Word(words, 16) & 0x3Cu) != 0)
            throw new NotSupportedException("Unsupported version-five Xbox 3XDO texture surface.");
        return fetch;
    }

    private static void CheckStream(ReadOnlySpan<byte> source, StreamPart part)
    {
        if (part.StoredBytes != 0 &&
            !DdxFormat.IsCompleteXMemStream(source.Slice(part.StoredAt, part.StoredBytes), part.OutputBytes))
            throw new InvalidDataException("Incomplete version-five Xbox 3XDO compressed surface.");
    }

    private static void Inflate(byte[] source, StreamPart part, byte[] output)
    {
        if (part.StoredBytes == 0) return;
        using var decoder = new LzxDecompressor();
        var read = part.StoredBytes;
        var written = part.OutputBytes;
        if (decoder.Decompress(source, part.StoredAt, ref read, output, part.OutputAt, ref written) != 0 ||
            read != part.StoredBytes || written != part.OutputBytes)
            throw new InvalidDataException("Version-five Xbox 3XDO stream did not decode exactly.");
    }
}

/// <summary>Validated Skyrim v5 dimensions, GPU format, encoded extent and XMem sizes.</summary>
internal readonly record struct SkyrimXboxDdxLayout(int Width, int Height, int Levels, int FormatByte,
    int StoredLength, int StreamCount, int TotalBytes, int FirstCompressedBytes);

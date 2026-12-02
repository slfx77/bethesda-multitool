// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using DDXConv;
using DDXConv.Compression;

namespace BethesdaMultitool.Core.Formats.Ddx;

/// <summary>Two-stream version-five 3XDO with the packed Xenos mip chain stored before its base surface.</summary>
internal static class SkyrimXboxDdx
{
    private const int HeaderBytes = 0x4C;

    internal static bool IsVersionFive(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 8 && bytes.StartsWith("3XDO"u8) && BinaryPrimitives.ReadUInt16BigEndian(bytes[6..]) == 5;

    internal static byte[] Rebuild(byte[] bytes, DecodeDiagnostics? diagnostics)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length < HeaderBytes || !IsVersionFive(bytes))
            throw new InvalidDataException("Incomplete version-five Xbox 3XDO header.");
        var fetch = OblivionXboxFetch.Read(bytes.AsSpan(0x24, 24));
        if (fetch is not { Type: 2, Dimension: 1, PackedMips: true, Tiled: true, Endian: 1, Format: 0x12 or 0x13 } ||
            Word(bytes, 0x28) is not (0x52 or 0x53) || (Word(bytes, 0x2C) >> 26) != 0 ||
            (Word(bytes, 0x34) & 0x3Cu) != 0 || fetch.Levels < 2)
            throw new NotSupportedException("Unsupported version-five Xbox 3XDO texture surface.");

        var total = Word(bytes, 0x3C);
        var compressedMips = Word(bytes, 0x40);
        var compressedBase = Word(bytes, 0x44);
        var baseSize = fetch.MipAddress * 4096;
        if (Word(bytes, 0x48) != 0 || compressedMips == 0 || compressedBase == 0 ||
            HeaderBytes + (long)compressedMips + compressedBase != bytes.Length ||
            total > OblivionXboxTextureContainer.MaximumOutputBytes || baseSize <= 0 || baseSize >= total)
            throw new InvalidDataException("Invalid version-five Xbox 3XDO texture bounds.");

        var baseAt = checked(HeaderBytes + (int)compressedMips);
        var mipSize = (int)(total - baseSize);
        if (!DdxFormat.IsCompleteXMemStream(bytes.AsSpan(HeaderBytes, (int)compressedMips), mipSize) ||
            !DdxFormat.IsCompleteXMemStream(bytes.AsSpan(baseAt), (int)baseSize))
            throw new InvalidDataException("Incomplete version-five Xbox 3XDO compressed surface.");

        var gpu = new byte[(int)total];
        Inflate(bytes, HeaderBytes, (int)compressedMips, gpu, (int)baseSize, mipSize);
        Inflate(bytes, baseAt, (int)compressedBase, gpu, 0, (int)baseSize);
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

    private static void Inflate(byte[] source, int offset, int count, byte[] output, int destination, int length)
    {
        using var decoder = new LzxDecompressor();
        var read = count;
        var written = length;
        if (decoder.Decompress(source, offset, ref read, output, destination, ref written) != 0 ||
            read != count || written != length)
            throw new InvalidDataException("Version-five Xbox 3XDO stream did not decode exactly.");
    }
}

// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using DDXConv;

namespace BethesdaMultitool.Core.Formats.Ddx;

/// <summary>Skyrim's one-stream version-five compact BC textures. DDXConv reconstructs their tiled surfaces.</summary>
internal static class SkyrimXboxCompactDdx
{
    private const int PreviousHeaderBytes = 0x44;
    private const int HeaderBytes = 0x4C;

    internal static bool IsVersionFive(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 8 && bytes.StartsWith("3XDR"u8) && BinaryPrimitives.ReadUInt16BigEndian(bytes[6..]) == 5;

    /// <summary>Bounds the complete compact member within a buffer which may contain neighboring data.</summary>
    internal static bool TryReadLayout(ReadOnlySpan<byte> bytes, out SkyrimXboxDdxLayout layout) =>
        TryReadLayout(bytes, out layout, out _);

    private static bool TryReadLayout(ReadOnlySpan<byte> bytes, out SkyrimXboxDdxLayout layout, out bool unsupported)
    {
        layout = default;
        unsupported = false;
        if (bytes.Length < HeaderBytes || !IsVersionFive(bytes)) return false;

        var fetch = OblivionXboxFetch.Read(bytes.Slice(0x24, 24));
        var format = BinaryPrimitives.ReadUInt32BigEndian(bytes[0x28..]);
        // Both compact edges use one 128-texel macro-tile pitch. The scatter assumes this addressing.
        if (BinaryPrimitives.ReadUInt32BigEndian(bytes[0x24..]) != 0x81000002 ||
            !fetch.PackedMips || fetch.Dimension != 1 ||
            format is not (0x52 or 0x53 or 0x54) || fetch.Width != fetch.Height ||
            (fetch.Width, fetch.Levels) is not ((32, 6) or (64, 7)) ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[0x2C..]) >> 26 != 0 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[0x30..]) != 0xD10 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[0x34..]) != (uint)(fetch.MaxMip << 6))
        {
            unsupported = true;
            return false;
        }

        // One 32-block-square GPU slot per large level and one shared by the 16..1 packed tail.
        // The stored rectangle stream covers 256 blocks at 64, 64 at 32, and 32 for the tail (including padding).
        var blockBytes = format == 0x52 ? 8 : 16;
        var advance = 32 * 32 * blockBytes;
        var total = (fetch.Width == 32 ? 2 : 3) * advance;
        var compact = ((fetch.Width == 64 ? 256 : 0) + 64 + 32) * blockBytes;
        var stored = BinaryPrimitives.ReadUInt32BigEndian(bytes[0x40..]);
        if (fetch.MipAddress != advance >> 12 || BinaryPrimitives.ReadUInt32BigEndian(bytes[0x3C..]) != total ||
            BinaryPrimitives.ReadUInt64BigEndian(bytes[0x44..]) != 0 ||
            stored <= 10 || stored > bytes.Length - HeaderBytes)
            return false;

        // Every original is one terminal XMem frame: FF, BE16 output count, BE16 packed count, LZX bytes, five zeros.
        var stream = bytes.Slice(HeaderBytes, (int)stored);
        if (stream[0] != 0xFF || BinaryPrimitives.ReadUInt16BigEndian(stream[1..]) != compact ||
            BinaryPrimitives.ReadUInt16BigEndian(stream[3..]) + 10 != stored ||
            stream[^5..].IndexOfAnyExcept((byte)0) >= 0)
            return false;

        layout = new SkyrimXboxDdxLayout(fetch.Width, fetch.Height, fetch.Levels, (int)format,
            HeaderBytes + (int)stored, 1, total, (int)stored);
        return true;
    }

    /// <summary>Adapts the stream directory for DDXConv's compact scatter, packed mip tails and BC swap.</summary>
    internal static byte[] Rebuild(byte[] bytes, DecodeDiagnostics? diagnostics)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (!TryReadLayout(bytes, out var layout, out var unsupported))
        {
            if (unsupported) throw new NotSupportedException("Unsupported version-five Xbox 3XDR texture surface.");
            throw new InvalidDataException("Invalid version-five Xbox 3XDR stream directory or XMem frame.");
        }
        if (layout.StoredLength != bytes.Length)
            throw new InvalidDataException("Trailing bytes after the version-five Xbox 3XDR stream.");

        var input = new byte[PreviousHeaderBytes + layout.FirstCompressedBytes];
        bytes.AsSpan(0, PreviousHeaderBytes).CopyTo(input);
        bytes.AsSpan(HeaderBytes).CopyTo(input.AsSpan(PreviousHeaderBytes));
        diagnostics ??= new DecodeDiagnostics();
        var dds = new DdxParser().ConvertDdxToDds(input, new ConversionOptions { Diagnostics = diagnostics });
        if (diagnostics.ThreeXdrRoute != DdxXdrRoute.EngineChain || !diagnostics.IsLossless ||
            diagnostics.PaddedBytes != 0 || diagnostics.TruncatedReads != 0 ||
            diagnostics.FullAtlasFallbacks != 0 || diagnostics.FilledMipTailBlocks != 0)
            throw new InvalidDataException("Incomplete version-five Xbox 3XDR mip chain. " +
                                           diagnostics.ThreeXdrRefusal);
        return dds;
    }
}

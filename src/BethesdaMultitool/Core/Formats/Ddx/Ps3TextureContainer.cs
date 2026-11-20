using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;

namespace BethesdaMultitool.Core.Formats.Ddx;

/// <summary>
///     The texture container of Fallout: New Vegas on PlayStation 3 (mark <c>3PZO</c>, every <c>.ddx</c> entry of the
///     2010-9-5 final's two texture archives, 19,593 entries): a PC DDS file with a big-endian header and its mip chain
///     in one or two zlib streams. This reader rebuilds the PC DDS file: <c>DDS </c>, the 124-byte header with each of
///     its 31 words byte-swapped, then stream 1 and stream 0 (or the one stream).
///     <para>
///         The layout, as two independent readers measured it over the whole population (PS3-3PZO re/REPORT.md and
///         verify/VERIFY.md, November 19 and 20, 2026): bytes 0 to 3 the mark; bytes 4 to 6 equal bytes 4 to 6 of the
///         Xbox 360 DDX of the same path (their meaning is not known); byte 7 is 4; at 8 the DDS magic as a big-endian
///         word; at 12 the DDS header, every word big-endian (the FourCC too); at 136 (0x88) a big-endian split, stream
///         0's compressed length, or 0 for one stream; from 140 (0x8C) the zlib streams. With two streams, stream 0
///         holds mip levels 1 and smaller and stream 1 the top level; one stream holds the whole chain, largest first.
///         The inflated data is the PC payload byte for byte: little-endian blocks, no swizzle, no tiling. The rebuild
///         equals the PC build's file on 19,588 of the 19,590 textures with a PC twin; the 2 others are different
///         pictures the PS3 shipped (their headers and mips 1 and smaller still equal PC's).
///     </para>
///     <para>
///         Guards: the inflated size of each stream equals what the header implies (with two streams, stream 1 exactly
///         the top level); each stream's Adler-32 trailer sits at the last byte its window gives it, so the split
///         agrees with the real stream boundary and nothing follows the last stream; a mip count of 0 (no MIPMAPCOUNT
///         flag, one level: 1,842 entries) is one level; the declared payload is at most 1,032 times the stream bytes
///         plus 1,024 (deflate's largest ratio is 1,032 to 1; the build's largest is 649.7), so a small hostile file
///         costs no large allocation; the formats are the five the build uses (DXT1, DXT3, DXT5, and
///         RGB of 24 or 32 bits); no cube map or volume (none ships). The output is bounded by
///         <see cref="MaximumOutputBytes" />, 64 MiB, checked from the header before anything is inflated: the largest
///         output in the build is 11,184,976 bytes (<c>caravanmoney_d</c> and <c>_n</c>, 4096 x 2048 DXT5 and DXT3, 13
///         levels), and a 4096 x 4096 DXT5 chain (22,369,776 bytes) would fit too. Anything else is refused with a
///         one-sentence reason, never an exception: <see cref="TryRebuild" /> returns false and <see cref="Rebuild" />
///         throws only <see cref="InvalidDataException" /> carrying that sentence, for the converters whose failure
///         policy catches it.
///     </para>
/// </summary>
internal static class Ps3TextureContainer
{
    /// <summary>The mark the container opens with.</summary>
    public const string Magic = "3PZO";

    /// <summary>The rebuild rule's version, named in every identity that stores a rebuilt texture's pixels.</summary>
    public const string RebuildVersion = "bmt-3pzo-rebuild/v1";

    /// <summary>
    ///     The fixed part before the first zlib stream: mark, tag, DDS magic, the 124-byte header and the split.
    /// </summary>
    public const int HeaderBytes = 0x8C;

    /// <summary>The largest DDS file a rebuild writes, magic and header included (64 MiB).</summary>
    public const long MaximumOutputBytes = 64L * 1024 * 1024;

    /// <summary>The largest width or height a rebuild accepts.</summary>
    public const int MaximumEdge = 16384;

    private const int VersionOffset = 7;
    private const byte KnownVersion = 4;
    private const int DdsMagicOffset = 8;
    private const uint DdsMagicWord = 0x20534444;
    private const int DdsHeaderOffset = 12;
    private const int SplitOffset = 0x88;
    private const int DdsFileHeaderBytes = 128;
    private const int MaximumLevels = 32;

    // Deflate's largest expansion is 1,032 to 1 (RFC 1951: a run of maximal 258-byte matches, about two bits each);
    // the build's largest payload-to-stream ratio is 649.7 (PS3-3PZO fix pass, tools/mirror_reader_fix.txt).
    private const long MaximumInflateRatio = 1032;

    // DDS_HEADER and DDS_PIXELFORMAT fields (Microsoft's DDS programming guide), as word indexes after the magic.
    private const int SizeWord = 0;
    private const int FlagsWord = 1;
    private const int HeightWord = 2;
    private const int WidthWord = 3;
    private const int MipCountWord = 6;
    private const int PixelFormatSizeWord = 18;
    private const int PixelFormatFlagsWord = 19;
    private const int FourCcWord = 20;
    private const int BitCountWord = 21;
    private const int Caps2Word = 27;
    private const uint FlagMipMapCount = 0x20000;
    private const uint FlagDepth = 0x800000;
    private const uint PixelFormatFourCc = 0x4;
    private const uint PixelFormatRgb = 0x40;
    private const uint Caps2CubeMap = 0x200;
    private const uint Caps2Volume = 0x200000;
    private const uint FourCcDxt1 = 0x31545844;
    private const uint FourCcDxt3 = 0x33545844;
    private const uint FourCcDxt5 = 0x35545844;

    /// <summary>Whether the bytes open with the container's mark; nothing else is read.</summary>
    /// <param name="bytes">The leading bytes of a file or entry.</param>
    /// <returns>True for <c>3PZO</c>.</returns>
    public static bool IsContainer(ReadOnlySpan<byte> bytes) => bytes.StartsWith("3PZO"u8);

    /// <summary>Whether a file on disk opens with the container's mark: its first four bytes only.</summary>
    /// <param name="path">The file.</param>
    /// <returns>True for <c>3PZO</c>.</returns>
    /// <exception cref="IOException">The file cannot be read; the callers' failure policies catch it.</exception>
    public static bool IsContainerFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Span<byte> head = stackalloc byte[4];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
        return stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && IsContainer(head);
    }

    /// <summary>The texture's size from its big-endian header, without inflating anything.</summary>
    /// <param name="bytes">The container's leading bytes (at least <see cref="HeaderBytes" />).</param>
    /// <param name="width">The top level's width.</param>
    /// <param name="height">The top level's height.</param>
    /// <returns>False when the bytes are not a container, too short, or state a size outside 1 to 16384.</returns>
    public static bool TryReadSize(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (!IsContainer(bytes) || bytes.Length < HeaderBytes)
        {
            return false;
        }

        var w = Word(bytes, WidthWord);
        var h = Word(bytes, HeightWord);
        if (w is 0 or > MaximumEdge || h is 0 or > MaximumEdge)
        {
            return false;
        }

        width = (int)w;
        height = (int)h;
        return true;
    }

    /// <summary>Rebuilds the PC DDS file, or throws the refusal for a converter's failure policy.</summary>
    /// <param name="container">The whole container.</param>
    /// <returns>The DDS file.</returns>
    /// <exception cref="InvalidDataException">The container was refused; the message is the reason.</exception>
    public static byte[] Rebuild(byte[] container)
    {
        return TryRebuild(container, out var dds, out var refusal) ? dds : throw new InvalidDataException(refusal);
    }

    /// <summary>Rebuilds the PC DDS file from a whole container.</summary>
    /// <param name="container">The whole container (entry or file).</param>
    /// <param name="dds">The DDS file: magic, little-endian header, top level first.</param>
    /// <param name="refusal">Why nothing was rebuilt, one sentence a log can carry.</param>
    /// <returns>True when rebuilt.</returns>
    public static bool TryRebuild(byte[] container, [NotNullWhen(true)] out byte[]? dds,
        [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(container);
        dds = null;
        if (!TryReadLayout(container, out var layout, out refusal))
        {
            return false;
        }

        var output = new byte[DdsFileHeaderBytes + layout.PayloadBytes];
        for (var word = 0; word < DdsFileHeaderBytes / 4; word++)
        {
            var value = BinaryPrimitives.ReadUInt32BigEndian(container.AsSpan(DdsMagicOffset + (word * 4)));
            BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(word * 4), value);
        }

        var streams = container.Length - HeaderBytes;
        if (layout.Split == 0)
        {
            refusal = Inflate(container, HeaderBytes, streams, output.AsSpan(DdsFileHeaderBytes), "The one stream");
        }
        else
        {
            // Stream 1 (after the split) is the top level and comes first in the file; stream 0 holds the rest.
            refusal = Inflate(container, HeaderBytes + layout.Split, streams - layout.Split,
                output.AsSpan(DdsFileHeaderBytes, layout.TopLevelBytes), "Stream 1");
            refusal ??= Inflate(container, HeaderBytes, layout.Split,
                output.AsSpan(DdsFileHeaderBytes + layout.TopLevelBytes), "Stream 0");
        }

        if (refusal is not null)
        {
            return false;
        }

        dds = output;
        return true;
    }

    /// <summary>Reads and checks everything the header states, before anything is inflated.</summary>
    private static bool TryReadLayout(byte[] container, out Layout layout, [NotNullWhen(false)] out string? refusal)
    {
        layout = default;
        if (!IsContainer(container))
        {
            refusal = "The bytes do not open with the 3PZO mark.";
            return false;
        }

        if (container.Length < HeaderBytes + 6)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The 3PZO container is {container.Length} bytes, shorter than its 140-byte header and one stream.");
            return false;
        }

        if (container[VersionOffset] != KnownVersion)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The 3PZO version byte is {container[VersionOffset]}; only 4 is known.");
            return false;
        }

        var span = container.AsSpan();
        if (BinaryPrimitives.ReadUInt32BigEndian(span[DdsMagicOffset..]) != DdsMagicWord ||
            Word(span, SizeWord) != 124 || Word(span, PixelFormatSizeWord) != 32)
        {
            refusal = "The 3PZO container does not hold a big-endian DDS header.";
            return false;
        }

        var flags = Word(span, FlagsWord);
        if ((Word(span, Caps2Word) & (Caps2CubeMap | Caps2Volume)) != 0 || (flags & FlagDepth) != 0)
        {
            refusal = "The 3PZO texture is a cube map or a volume, which the PS3 build does not ship.";
            return false;
        }

        if (!TryUnitSize(span, out var blockBytes, out var bytesPerPixel))
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The 3PZO pixel format (flags 0x{Word(span, PixelFormatFlagsWord):X}, FourCC 0x" +
                $"{Word(span, FourCcWord):X8}, {Word(span, BitCountWord)} bits) is not DXT1, DXT3, DXT5 " +
                $"or 24 or 32-bit RGB.");
            return false;
        }

        var width = Word(span, WidthWord);
        var height = Word(span, HeightWord);
        if (width is 0 or > MaximumEdge || height is 0 or > MaximumEdge)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The 3PZO texture is {width} x {height}, outside 1 to {MaximumEdge}.");
            return false;
        }

        var mips = Word(span, MipCountWord);
        var levels = (flags & FlagMipMapCount) != 0 && mips > 0 ? mips : 1;
        if (levels > MaximumLevels)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The 3PZO header declares {levels} mip levels; at most {MaximumLevels} are read.");
            return false;
        }

        long payload = 0;
        long top = 0;
        for (var level = 0; level < (int)levels; level++)
        {
            long w = Math.Max(1u, width >> level);
            long h = Math.Max(1u, height >> level);
            var size = blockBytes > 0
                ? Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * blockBytes
                : w * h * bytesPerPixel;
            if (level == 0)
            {
                top = size;
            }

            payload += size;
        }

        if (DdsFileHeaderBytes + payload > MaximumOutputBytes)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The 3PZO header implies a {DdsFileHeaderBytes + payload}-byte DDS, over the " +
                $"{MaximumOutputBytes}-byte bound.");
            return false;
        }

        var streams = container.Length - HeaderBytes;
        if (payload > (MaximumInflateRatio * streams) + 1024)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The 3PZO header declares {payload} bytes, more than its {streams} bytes of streams can inflate to.");
            return false;
        }

        var split = BinaryPrimitives.ReadUInt32BigEndian(span[SplitOffset..]);
        if (split != 0 && (split < 6 || split > streams - 6))
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The 3PZO split {split} does not leave two streams in the {streams} bytes after the header.");
            return false;
        }

        if (split != 0 && levels == 1)
        {
            refusal = "The 3PZO container has two streams but its header declares one level.";
            return false;
        }

        layout = new Layout((int)split, (int)payload, (int)top);
        refusal = null;
        return true;
    }

    /// <summary>
    ///     The block size of a DXT FourCC, or the bytes per pixel of 24 or 32-bit RGB; false for anything else.
    /// </summary>
    private static bool TryUnitSize(ReadOnlySpan<byte> span, out int blockBytes, out int bytesPerPixel)
    {
        blockBytes = 0;
        bytesPerPixel = 0;
        var pixelFlags = Word(span, PixelFormatFlagsWord);
        if ((pixelFlags & PixelFormatFourCc) != 0)
        {
            blockBytes = Word(span, FourCcWord) switch
            {
                FourCcDxt1 => 8,
                FourCcDxt3 or FourCcDxt5 => 16,
                _ => 0
            };
            return blockBytes > 0;
        }

        var bits = Word(span, BitCountWord);
        if ((pixelFlags & PixelFormatRgb) != 0 && bits is 24 or 32)
        {
            bytesPerPixel = (int)bits / 8;
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Inflates one zlib stream from its window into exactly the destination: refused when it holds fewer or more
    ///     bytes, is not zlib, or does not end at the window's last byte (its Adler-32 trailer is checked there,
    ///     because the inflater stops at the end of the deflate data and says nothing of what follows).
    /// </summary>
    /// <returns>
    ///     Null when the stream fills the destination exactly and ends where its window ends; else the reason.
    /// </returns>
    private static string? Inflate(byte[] source, int offset, int length, Span<byte> destination, string name)
    {
        int read;
        int beyond;
        try
        {
            using var window = new MemoryStream(source, offset, length, writable: false);
            using var zlib = new ZLibStream(window, CompressionMode.Decompress);
            read = zlib.ReadAtLeast(destination, destination.Length, throwOnEndOfStream: false);
            Span<byte> probe = stackalloc byte[1];
            beyond = read == destination.Length ? zlib.Read(probe) : 0;
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException)
        {
            // InvalidDataException for damaged deflate data; an IOException kind for an inflater return code .NET
            // does not map (a zlib header with the preset-dictionary bit, 78 20 or 78 BB, needs a dictionary).
            return string.Create(CultureInfo.InvariantCulture,
                $"{name} of the 3PZO container is not a whole zlib stream ({failure.Message}).");
        }

        if (read != destination.Length || beyond != 0)
        {
            var found = beyond != 0 ? "more than " + destination.Length.ToString(CultureInfo.InvariantCulture)
                : read.ToString(CultureInfo.InvariantCulture);
            return string.Create(CultureInfo.InvariantCulture,
                $"{name} of the 3PZO container inflates to {found} bytes where the header implies " +
                $"{destination.Length}.");
        }

        var trailer = BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(offset + length - 4, 4));
        var checksum = Adler32(destination);
        if (trailer != checksum)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{name} of the 3PZO container does not end where its window ends (trailer 0x{trailer:X8}, " +
                $"Adler-32 0x{checksum:X8}).");
        }

        return null;
    }

    /// <summary>
    ///     Adler-32 (RFC 1950, section 9), the checksum a zlib stream carries big-endian in its last four bytes.
    /// </summary>
    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        const uint Modulus = 65521;

        // 5,552 is the longest run that cannot overflow a 32-bit accumulator, so the divisions happen once per run.
        const int Run = 5552;
        uint a = 1;
        uint b = 0;
        while (!data.IsEmpty)
        {
            var take = Math.Min(data.Length, Run);
            foreach (var value in data[..take])
            {
                a += value;
                b += a;
            }

            a %= Modulus;
            b %= Modulus;
            data = data[take..];
        }

        return (b << 16) | a;
    }

    /// <summary>One big-endian word of the DDS header, by its index after the magic.</summary>
    private static uint Word(ReadOnlySpan<byte> bytes, int index) =>
        BinaryPrimitives.ReadUInt32BigEndian(bytes[(DdsHeaderOffset + (index * 4))..]);

    /// <summary>What the header states: the split (0 for one stream), the payload's size and the top level's.</summary>
    private readonly record struct Layout(int Split, int PayloadBytes, int TopLevelBytes);
}

using System.Text;

namespace BethesdaMultitool.Core.Formats.Bsa.Ba2;

/// <summary>
///     The hash a BA2 GNRL record stores for its directory and file stem, and a Fallout 76 BSResourceID names a mesh by:
///     CRC-32 with the reflected polynomial 0xEDB88320, initial value 0 and NO final complement, over the path with
///     <c>/</c> read as <c>\</c> and the ASCII letters lowercased (FO76-OBJLOD claim B4, Measured: 65,478 of 65,478
///     <c>SeventySix - Meshes.ba2</c> records and 15,655 of 15,655 resource IDs; the zlib CRC-32, initial 0xFFFFFFFF with
///     a final complement, matches 0). <c>meshes\lod\landscape\trees\chargen</c> hashes to 787,631,339 and
///     <c>treemaplepw01or_lod_1</c> to 494,906,954.
/// </summary>
/// <remarks>
///     Text above U+007F is hashed as its UTF-8 bytes, as BMT's BA2 reader decodes names (Assumed; no retail path has
///     one). The same variant exists privately as <c>StarfieldMaterialDatabase.Crc32Lower</c>; folding the two is a
///     follow-up outside this package. The archive census resolves stored record IDs directly. Model companions may
///     index the winning VFS mesh names with this measured hash; collisions remain ambiguous, and bytes still open
///     through the exact retained source occurrence rather than an invented path.
/// </remarks>
internal static class Ba2PathHash
{
    private static readonly char[] Separators = ['\\', '/'];
    private static readonly uint[] Table = BuildTable();

    /// <summary>Hashes a directory or file stem as the archive does.</summary>
    /// <param name="text">The directory (no trailing separator) or the file name without its extension.</param>
    /// <returns>The CRC-32, initial 0, no final complement.</returns>
    public static uint Compute(ReadOnlySpan<char> text)
    {
        var crc = 0u;
        Span<byte> encoded = stackalloc byte[4];
        foreach (var rune in text.EnumerateRunes())
        {
            var value = rune.Value;
            if (value <= 0x7F)
            {
                var folded = value switch
                {
                    '/' => '\\',
                    >= 'A' and <= 'Z' => value + ('a' - 'A'),
                    _ => value
                };
                crc = Step(crc, (byte)folded);
                continue;
            }

            // An unpaired surrogate enumerates as U+FFFD, as Encoding.UTF8 decodes the name table it came from.
            var written = rune.EncodeToUtf8(encoded);
            for (var i = 0; i < written; i++)
            {
                crc = Step(crc, encoded[i]);
            }
        }

        return crc;
    }

    /// <summary>
    ///     Splits a virtual path into the three values a GNRL record stores: the directory hash, the stem hash and the
    ///     extension (without the dot), as BMT's BA2 reader stores names (<c>meshes\lod\x.nif</c>).
    /// </summary>
    /// <param name="path">A virtual path with a directory, a stem and an extension.</param>
    /// <param name="directoryHash">The directory's hash.</param>
    /// <param name="fileHash">The stem's hash.</param>
    /// <param name="extension">The extension text.</param>
    /// <returns>False when the path has no directory or no extension.</returns>
    public static bool TrySplit(string path, out uint directoryHash, out uint fileHash, out string extension)
    {
        directoryHash = 0;
        fileHash = 0;
        extension = string.Empty;
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var separator = path.LastIndexOfAny(Separators);
        var dot = path.LastIndexOf('.');
        if (separator <= 0 || dot <= separator + 1 || dot == path.Length - 1)
        {
            return false;
        }

        directoryHash = Compute(path.AsSpan(0, separator));
        fileHash = Compute(path.AsSpan(separator + 1, dot - separator - 1));
        extension = path[(dot + 1)..];
        return true;
    }

    private static uint Step(uint crc, byte value)
    {
        return (crc >> 8) ^ Table[(crc ^ value) & 0xFF];
    }

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (var n = 0u; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}

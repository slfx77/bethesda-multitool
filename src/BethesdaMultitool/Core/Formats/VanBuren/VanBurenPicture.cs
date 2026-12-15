using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     The pictures of the Van Buren prototype's <c>.grp</c> archives: ordinary TGA and BMP files. Their authored
///     names come from <c>resource.rht</c>, which says a member is a picture and not of which kind
///     (<see cref="VanBurenResourceNames" /> asks here); an archive without that file lists them by their position and
///     first letters (<c>00012.BIN</c>, <c>00031.BMF</c>), and this class then answers by name and content together
///     under which name <see cref="StandardImageDecoder" /> reads one.
///     <para>
///         ⚑ The test takes exactly the 1,653 members that <c>resource.rht</c> types as textures (1,614 TGA, 85 of
///         them run-length coded, and 39 BMP) and none of the other 5,391 (December 15, 2026, by a reader outside the
///         app). Three of the TGAs open with an image ID field (<c>Critters</c> 267 and 1503, <c>Effects</c> 79), and
///         one (<c>Critters</c> 580) has a color-map length without a color map: the header's first dword is no
///         format id.
///     </para>
///     <para>
///         ⚑ A TGA states which row comes first: descriptor bit 5 clear, the bottom one. 1,556 of the 1,614 are
///         stored so, and drawn top row first they are upside down (the police car's door badge). The
///         decoder follows the bit.
///     </para>
/// </summary>
internal static class VanBurenPicture
{
    /// <summary>The bytes <see cref="ExtensionOf" /> needs of a member.</summary>
    public const int HeadLength = 18;

    /// <summary>The digits of a listed member's position.</summary>
    private const int PositionDigits = 5;

    /// <summary>The position a listed member's name opens with (<c>00012.BIN</c> is 12).</summary>
    /// <param name="name">A file name or a path.</param>
    /// <param name="position">The position in the archive's directory.</param>
    /// <returns>Whether the name is five digits and an extension.</returns>
    public static bool TryPosition(string name, out int position)
    {
        ArgumentNullException.ThrowIfNull(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        position = 0;
        return stem.Length == PositionDigits &&
               int.TryParse(stem, NumberStyles.None, CultureInfo.InvariantCulture, out position);
    }

    /// <summary>
    ///     Whether a name is one the container gives a picture: five digits, then <c>.BIN</c> or an extension that
    ///     opens with <c>BM</c>.
    /// </summary>
    /// <param name="name">A file name or a path.</param>
    /// <returns>Whether the head is worth reading.</returns>
    public static bool IsListedName(string name)
    {
        var extension = Path.GetExtension(name);
        return TryPosition(name, out _) &&
               (extension.Equals(".bin", StringComparison.OrdinalIgnoreCase) ||
                extension.StartsWith(".bm", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The name a still-image decoder knows a listed member by, or null when it is no picture.</summary>
    /// <param name="head">The member's first <see cref="HeadLength" /> bytes or more.</param>
    /// <param name="size">The member's whole length.</param>
    /// <param name="name">Its listed name.</param>
    /// <returns>The name with <c>.tga</c> or <c>.bmp</c> for its extension, or null.</returns>
    public static string? StandardName(ReadOnlySpan<byte> head, long size, string name)
    {
        return IsListedName(name) && ExtensionOf(head, size) is { } extension
            ? Path.ChangeExtension(name, extension)
            : null;
    }

    /// <summary>The extension of the still image a member holds, by its header alone, or null for none.</summary>
    /// <param name="head">The member's first <see cref="HeadLength" /> bytes or more.</param>
    /// <param name="size">The member's whole length.</param>
    /// <returns><c>.tga</c>, <c>.bmp</c> or null.</returns>
    public static string? ExtensionOf(ReadOnlySpan<byte> head, long size)
    {
        if (head.Length < HeadLength)
        {
            return null;
        }

        if (head.StartsWith("BM"u8))
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(head[2..]) == size ? ".bmp" : null;
        }

        return IsTga(head, size) ? ".tga" : null;
    }

    /// <summary>
    ///     A true-color TGA of 24 or 32 bits, stored plain or run-length coded, with no color map, no origin offset and
    ///     its rows left to right; a plain one's pixels must fit the member.
    /// </summary>
    private static bool IsTga(ReadOnlySpan<byte> head, long size)
    {
        var width = BinaryPrimitives.ReadUInt16LittleEndian(head[12..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(head[14..]);
        if (head[1] != 0 || head[2] is not (2 or 10) || head[8..12].ContainsAnyExcept((byte)0) ||
            head[16] is not (24 or 32) || (head[17] & 0xD0) != 0 || width == 0 || height == 0)
        {
            return false;
        }

        return head[2] == 10 || HeadLength + head[0] + (long)width * height * (head[16] / 8) <= size;
    }
}

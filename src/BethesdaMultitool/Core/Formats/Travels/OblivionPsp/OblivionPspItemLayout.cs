namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The block layout of an Oblivion PSP <c>rwID_ITEMS</c> table, both families (<see cref="OblivionPspItemFamily" />).
///     Every number is LITTLE-endian (the PSP is little-endian, unlike the big-endian J2ME titles of the same family).
/// </summary>
/// <remarks>
///     <para>
///         Measured (the item layout study of 2026-11-17, exact tiling and the pointer set on every item table of the five
///         builds that have one; docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons"): an 8-byte
///         type header (a u16 count, two unwritten bytes 0xCD, the array pointer whose pair names block offset 8), the
///         record array from block offset 8, then the pool of C strings to the block's end.
///     </para>
///     <code>
///     R212   R176   size  field
///     +0x00  +0x00  36    name      (u32 hash, then a 32-byte buffer)
///     +0x24  +0x24  36    class
///     +0x48  +0x48  36    category
///     +0x6C  +0x6C  4     asset     (pointer to a C string)
///     +0x70  +0x70  36    icon
///     +0x94  -      36    element
///     +0xB8  +0x94  5x2   n1 to n5  (u16 each)
///     +0xC2  +0x9E  2     two unwritten bytes (0xCD measured)
///     +0xC4  +0xA0  4     rule1     (pointer)
///     +0xC8  +0xA4  4     rule2     (pointer)
///     +0xCC  +0xA8  4     rule3     (pointer)
///     +0xD0  +0xAC  4     tail      (u32)
///     </code>
///     <para>
///         The family markers: record 0's rule1 sits at block offset 0xCC in a 212-byte array and at 0xA8 in a 176-byte one.
///         Measured: 0xA8 lies inside record 0's element buffer in R212 and 0xCC inside record 1's name buffer in R176, so
///         neither holds a pointer in the other family.
///     </para>
/// </remarks>
internal static class OblivionPspItemLayout
{
    /// <summary>The type word of every item table.</summary>
    public const uint TypeWord = 0x1101;

    /// <summary>The type header's length.</summary>
    public const int TypeHeaderLength = 8;

    /// <summary>The block offset of the u16 record count.</summary>
    public const int CountOffset = 0;

    /// <summary>The block offset of the two unwritten bytes of the type header (0xCD measured).</summary>
    public const int HeaderFillOffset = 2;

    /// <summary>The block offset of the array pointer; its pair names <see cref="ArrayStart" />.</summary>
    public const int ArrayPointerOffset = 4;

    /// <summary>The block offset of record 0.</summary>
    public const int ArrayStart = 8;

    /// <summary>The block offset of record 0's rule1 in a 212-byte array (the R212 marker pair).</summary>
    public const int R212MarkerField = 0xCC;

    /// <summary>The block offset of record 0's rule1 in a 176-byte array (the R176 marker pair).</summary>
    public const int R176MarkerField = 0xA8;

    /// <summary>The record offset of the item's name.</summary>
    public const int NameOffset = 0x00;

    /// <summary>The record offset of the class name.</summary>
    public const int ClassOffset = 0x24;

    /// <summary>The record offset of the category name.</summary>
    public const int CategoryOffset = 0x48;

    /// <summary>The record offset of the asset string's pointer.</summary>
    public const int AssetOffset = 0x6C;

    /// <summary>The record offset of the icon name.</summary>
    public const int IconOffset = 0x70;

    /// <summary>A hashed name's length: a u32 and a 32-byte buffer.</summary>
    public const int HashedNameLength = 36;

    /// <summary>The length of the two unwritten bytes after the five numbers.</summary>
    public const int FillLength = 2;

    private const int R212Size = 212;
    private const int R176Size = 176;

    private static readonly int[] R212PointerFields = [AssetOffset, 0xC4, 0xC8, 0xCC];
    private static readonly int[] R176PointerFields = [AssetOffset, 0xA0, 0xA4, 0xA8];

    /// <summary>The record size of a family: 212 or 176 bytes.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The size in bytes.</returns>
    public static int RecordSize(OblivionPspItemFamily family)
    {
        return family switch
        {
            OblivionPspItemFamily.R212 => R212Size,
            OblivionPspItemFamily.R176 => R176Size,
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown item family.")
        };
    }

    /// <summary>The record offset of the element name: +0x94 in R212; R176 has none.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The offset, or null.</returns>
    public static int? ElementOffset(OblivionPspItemFamily family)
    {
        return family switch
        {
            OblivionPspItemFamily.R212 => 0x94,
            OblivionPspItemFamily.R176 => null,
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown item family.")
        };
    }

    /// <summary>The record offset of n1, the first of the five u16 numbers: +0xB8 or +0x94.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The offset.</returns>
    public static int NumbersOffset(OblivionPspItemFamily family)
    {
        return family switch
        {
            OblivionPspItemFamily.R212 => 0xB8,
            OblivionPspItemFamily.R176 => 0x94,
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown item family.")
        };
    }

    /// <summary>The record offset of the two unwritten bytes after the numbers: +0xC2 or +0x9E.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The offset.</returns>
    public static int FillOffset(OblivionPspItemFamily family)
    {
        return NumbersOffset(family) + 5 * sizeof(ushort);
    }

    /// <summary>The record offset of rule1, rule2 or rule3: +0xC4, +0xC8, +0xCC (R212) or +0xA0, +0xA4, +0xA8 (R176).</summary>
    /// <param name="family">The family.</param>
    /// <param name="rule">1, 2 or 3.</param>
    /// <returns>The offset.</returns>
    public static int RuleOffset(OblivionPspItemFamily family, int rule)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rule, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rule, 3);
        return PointerFields(family)[rule];
    }

    /// <summary>The record offset of the u32 tail word: +0xD0 or +0xAC.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The offset.</returns>
    public static int TailOffset(OblivionPspItemFamily family)
    {
        return RuleOffset(family, 3) + sizeof(uint);
    }

    /// <summary>The record offsets of the four pointer fields, in rising order: the asset, then rule1 to rule3.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The offsets.</returns>
    public static ReadOnlySpan<int> PointerFields(OblivionPspItemFamily family)
    {
        return family switch
        {
            OblivionPspItemFamily.R212 => R212PointerFields,
            OblivionPspItemFamily.R176 => R176PointerFields,
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown item family.")
        };
    }
}

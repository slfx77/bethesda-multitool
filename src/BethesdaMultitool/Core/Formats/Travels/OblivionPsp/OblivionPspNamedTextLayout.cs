namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The block layout of the Oblivion PSP <c>rwID_RULES</c> and <c>rwID_ICONS</c> tables: the same 40-byte record under
///     two type words. Every number is LITTLE-endian (the PSP is little-endian, unlike the big-endian J2ME titles of the
///     same family).
/// </summary>
/// <remarks>
///     Measured (the item layout study of 2026-11-17, exact tiling and the pointer set on every rule and icon table of the
///     five builds that have them; docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons"): the
///     item table's 8-byte type header (a u16 count, two unwritten bytes 0xCD, the array pointer whose pair names block
///     offset 8), the record array from block offset 8, the pool of C strings to the block's end. A record is a hashed name
///     (+0x00, a u32 and a 32-byte buffer) and one pointer (+0x24): a rule's text or an icon's picture name. The two
///     layouts are equal; only the type word tells them apart.
/// </remarks>
internal static class OblivionPspNamedTextLayout
{
    /// <summary>The type word of every rule table.</summary>
    public const uint RulesTypeWord = 0x1104;

    /// <summary>The type word of every icon table.</summary>
    public const uint IconsTypeWord = 0x1400;

    /// <summary>The type header's length (the same 8-byte header as the item table's).</summary>
    public const int TypeHeaderLength = 8;

    /// <summary>The block offset of the u16 record count.</summary>
    public const int CountOffset = 0;

    /// <summary>The block offset of the type header's two unwritten bytes.</summary>
    public const int HeaderFillOffset = 2;

    /// <summary>The block offset of the array pointer.</summary>
    public const int ArrayPointerOffset = 4;

    /// <summary>The block offset of record 0.</summary>
    public const int ArrayStart = 8;

    /// <summary>The record size.</summary>
    public const int RecordSize = 40;

    /// <summary>The record offset of the hashed name.</summary>
    public const int NameOffset = 0x00;

    /// <summary>The record offset of the one pointer field: the text (rules) or the picture name (icons).</summary>
    public const int TextOffset = 0x24;
}

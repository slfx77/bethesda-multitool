namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The measured layout of the Oblivion PSP member <c>journaldata.xml</c> (2007-4-27; no other build holds it) and the
///     bounds of its reader (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons", the journal
///     bullet). Names are compared ordinally. A plain-text ASCII member: it holds no binary number, so the PSP's
///     little-endian order (unlike the big-endian J2ME titles) does not apply to it.
/// </summary>
/// <remarks>
///     Measured on the retail member: a root <see cref="RootElement" /> with no attribute; 95 <see cref="EntryElement" />
///     entries with no attribute; each entry five empty child elements, always in the order of
///     <see cref="FieldElements" />, each with exactly one attribute, whose name is the element's
///     <see cref="ValueAttributes" /> entry; every value letters, digits and underscores, at most 30 characters.
/// </remarks>
internal static class OblivionPspJournalLayout
{
    /// <summary>The member's name in the pack, compared ordinally.</summary>
    public const string MemberName = "journaldata.xml";

    /// <summary>The root element.</summary>
    public const string RootElement = "JOURNALDATA";

    /// <summary>The element of one entry.</summary>
    public const string EntryElement = "JOURNALITEM";

    /// <summary>The field that names the entry.</summary>
    public const string NameElement = "ITEMNAME";

    /// <summary>The field that holds the description name.</summary>
    public const string DescriptionElement = "ITEMDESC";

    /// <summary>The field that holds the icon texture name.</summary>
    public const string IconElement = "ICONTEX";

    /// <summary>The field the measured member calls TYPE.</summary>
    public const string TypeElement = "TYPE";

    /// <summary>The field the measured member calls STYLE.</summary>
    public const string StyleElement = "STYLE";

    /// <summary>The value attribute of <see cref="NameElement" />.</summary>
    public const string NameAttribute = "name";

    /// <summary>The value attribute of <see cref="DescriptionElement" />.</summary>
    public const string DescriptionAttribute = "string";

    /// <summary>The value attribute of <see cref="IconElement" />.</summary>
    public const string IconAttribute = "texture";

    /// <summary>The value attribute of <see cref="TypeElement" /> and of <see cref="StyleElement" />.</summary>
    public const string TypeAttribute = "type";

    /// <summary>The most bytes the reader takes, checked on the archive record's own size before any read.</summary>
    public const int MaximumMemberBytes = 1_048_576;

    /// <summary>The most entries the reader takes.</summary>
    public const int MaximumEntries = 4_096;

    /// <summary>The longest value the reader takes, in characters.</summary>
    public const int MaximumValueLength = 31;

    /// <summary>The five fields of an entry, in the one order the measured member holds them.</summary>
    public static IReadOnlyList<string> FieldElements { get; } =
        [NameElement, DescriptionElement, IconElement, TypeElement, StyleElement];

    /// <summary>The value attribute of each field of <see cref="FieldElements" />, in the same order.</summary>
    public static IReadOnlyList<string> ValueAttributes { get; } =
        [NameAttribute, DescriptionAttribute, IconAttribute, TypeAttribute, TypeAttribute];
}

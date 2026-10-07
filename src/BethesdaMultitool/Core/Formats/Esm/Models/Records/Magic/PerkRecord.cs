namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;

/// <summary>
///     Parsed Perk record.
///     Aggregates data from PERK main record header, DATA, DESC, PRKE chains.
/// </summary>
public record PerkRecord : IReflectedEsmModel
{
    /// <summary>FormID of the perk record.</summary>
    public uint FormId { get; init; }

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>Display name.</summary>
    public string? FullName { get; init; }

    /// <summary>Perk description (DESC subrecord).</summary>
    public string? Description { get; init; }

    // DATA subrecord
    /// <summary>Is this a trait (1) or regular perk (0).</summary>
    public byte Trait { get; init; }

    /// <summary>Minimum level to take this perk.</summary>
    public byte MinLevel { get; init; }

    /// <summary>Number of ranks available.</summary>
    public byte Ranks { get; init; }

    /// <summary>
    ///     Raw Playable byte from DATA offset 3. This is independent of the optional Hidden byte.
    /// </summary>
    public byte Playable { get; init; }

    /// <summary>
    ///     Raw optional fifth byte of the PERK DATA subrecord. A null value preserves the
    ///     legacy four-byte DATA shape; a non-null value preserves the fifth byte exactly.
    /// </summary>
    public byte? Hidden { get; init; } = 0;

    /// <summary>Icon file path (ICON/MICO subrecord).</summary>
    public string? IconPath { get; init; }

    /// <summary>Perk entries (PRKE/PRKC/EPFT chains).</summary>
    public List<PerkEntry> Entries { get; init; } = [];

    /// <summary>Perk conditions (skill/stat requirements, perk prerequisites).</summary>
    public List<PerkCondition> Conditions { get; init; } = [];

    /// <summary>Partial-capture or traversal limitations from the runtime lists.</summary>
    public List<string> RuntimeRecoveryIssues { get; init; } = [];

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }

    /// <summary>Whether this is a trait rather than a perk.</summary>
    public bool IsTrait => Trait != 0;

    /// <summary>Whether the raw Playable byte is non-zero; this does not derive from Hidden.</summary>
    public bool IsPlayable => Playable != 0;

    /// <summary>Whether the optional Hidden DATA byte is present and non-zero.</summary>
    public bool IsHidden => Hidden is > 0;
}

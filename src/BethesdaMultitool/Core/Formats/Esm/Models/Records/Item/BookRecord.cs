namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;

/// <summary>
///     Parsed Book record.
///     Contains text content similar to notes.
/// </summary>
public record BookRecord : IReflectedEsmModel
{
    /// <summary>FormID of the book record.</summary>
    public uint FormId { get; init; }

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>Display name.</summary>
    public string? FullName { get; init; }

    /// <summary>Explicit attached script FormID from the stored SCRI subrecord.</summary>
    public uint? ScriptFormId { get; init; }

    /// <summary>Book text content (DESC subrecord).</summary>
    public string? Text { get; init; }

    /// <summary>Value in caps.</summary>
    public int Value { get; init; }

    /// <summary>Weight.</summary>
    public float Weight { get; init; }

    /// <summary>Book flags (teaches skill, etc.).</summary>
    public byte Flags { get; init; }

    /// <summary>Skill taught by this book (if any).</summary>
    public byte SkillTaught { get; init; }

    /// <summary>Model path.</summary>
    public string? ModelPath { get; init; }

    /// <summary>Object bounds (OBND subrecord).</summary>
    public ObjectBounds? Bounds { get; init; }

    /// <summary>Inventory image path from ICON subrecord.</summary>
    public string? IconPath { get; init; }

    /// <summary>Message icon path from MICO subrecord.</summary>
    public string? MessageIconPath { get; init; }

    /// <summary>Texture hash data from MODT subrecord (opaque bytes — engine validates).</summary>
    public byte[]? TextureHashData { get; init; }

    /// <summary>FormID of enchantment applied to this book (runtime pointer follow).</summary>
    public uint? EnchantmentFormId { get; init; }

    /// <summary>Enchantment charge amount.</summary>
    public ushort EnchantmentAmount { get; init; }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }

    /// <summary>Whether this book teaches a skill.</summary>
    public bool TeachesSkill => (Flags & 0x01) != 0;
}

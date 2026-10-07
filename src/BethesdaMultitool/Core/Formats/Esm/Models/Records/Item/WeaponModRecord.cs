namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;

/// <summary>
///     Parsed Weapon Mod (IMOD) record.
///     FNV-specific record type for weapon modifications.
/// </summary>
public record WeaponModRecord : IReflectedEsmModel
{
    public uint FormId { get; init; }
    public string? EditorId { get; init; }
    public string? FullName { get; init; }
    public string? Description { get; init; }

    /// <summary>Model path from MODL subrecord.</summary>
    public string? ModelPath { get; init; }

    /// <summary>Icon path from ICON subrecord.</summary>
    public string? Icon { get; init; }

    /// <summary>Value in caps from DATA.</summary>
    public int Value { get; init; }

    /// <summary>Weight from DATA.</summary>
    public float Weight { get; init; }

    public long Offset { get; init; }
    public bool IsBigEndian { get; init; }
}

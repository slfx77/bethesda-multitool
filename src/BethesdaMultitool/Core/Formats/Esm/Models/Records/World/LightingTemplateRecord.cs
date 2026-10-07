namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

/// <summary>
///     Lighting Template (LGTM) record.
///     Defines interior cell lighting properties (ambient, directional, fog colors/distances).
/// </summary>
public record LightingTemplateRecord : IReflectedEsmModel
{
    /// <summary>FormID of the lighting template record.</summary>
    public uint FormId { get; init; }

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>
    ///     Lighting data fields from the schema-parsed DATA subrecord (40 bytes in FO3/FNV,
    ///     92 bytes in Skyrim).
    /// </summary>
    public Dictionary<string, object?>? LightingData { get; init; }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }
}

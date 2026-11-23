namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Authored Fallout 4 CLFM hair color; a palette coordinate is never a packed HCLR tint.</summary>
/// <param name="FormId">Selected color record identity.</param>
/// <param name="EditorId">Original color record name.</param>
/// <param name="PackedColor">Stored color bytes when FNAM does not select a remapping index.</param>
/// <param name="RemappingIndex">Stored finite palette coordinate when FNAM selects a remapping index.</param>
/// <param name="UsesExtendedLookup">Whether FNAM selects the extended lookup texture.</param>
public sealed record Fallout4HairColorSource(uint FormId, string? EditorId, uint? PackedColor,
    float? RemappingIndex, bool UsesExtendedLookup);

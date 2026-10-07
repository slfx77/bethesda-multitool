namespace BethesdaMultitool.Core.Formats.Esm.Models;

/// <summary>
///     Editor ID (EDID) record.
/// </summary>
public record EdidRecord(string Name, long Offset) : IReflectedEsmModel;

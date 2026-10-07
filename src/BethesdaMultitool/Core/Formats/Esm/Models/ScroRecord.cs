namespace BethesdaMultitool.Core.Formats.Esm.Models;

/// <summary>
///     Script Object Reference (SCRO) record.
/// </summary>
public record ScroRecord(uint FormId, long Offset) : IReflectedEsmModel;

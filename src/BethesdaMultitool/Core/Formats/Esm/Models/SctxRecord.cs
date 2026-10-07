namespace BethesdaMultitool.Core.Formats.Esm.Models;

/// <summary>
///     Script Source Text (SCTX) record.
/// </summary>
public record SctxRecord(string Text, long Offset, int Length) : IReflectedEsmModel;

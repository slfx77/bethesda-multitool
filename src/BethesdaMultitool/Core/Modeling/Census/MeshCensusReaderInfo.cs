namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>One registered reader as the census document lists it (plan section 2, <c>readers[]</c>).</summary>
/// <param name="FormatId">The reader's format id.</param>
/// <param name="DisplayName">The catalog display name, or null when the reader declares no metadata.</param>
/// <param name="Variants">The catalog variants, in catalog order.</param>
internal sealed record MeshCensusReaderInfo(string FormatId, string? DisplayName, IReadOnlyList<string> Variants);

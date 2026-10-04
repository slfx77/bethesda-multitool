namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>The outcome of <see cref="MeshCensusOracleComparison.CompareTags" /> for one file.</summary>
/// <param name="Missing">Oracle tags the census lacks (compared families only).</param>
/// <param name="Extra">Census tags the oracle lacks (compared families only).</param>
/// <param name="Compared">Oracle tags compared.</param>
/// <param name="SkippedAbsent">Oracle tags skipped because the reader's vocabulary lists their family as absent.</param>
/// <param name="SkippedUndecidable">Oracle tags skipped because the census marked their family undecidable.</param>
internal sealed record MeshCensusTagComparison(
    IReadOnlyList<string> Missing,
    IReadOnlyList<string> Extra,
    int Compared,
    int SkippedAbsent,
    int SkippedUndecidable)
{
    /// <summary>True when no compared tag differs.</summary>
    public bool Agrees => Missing.Count == 0 && Extra.Count == 0;

    /// <summary>The differences, for an assertion message.</summary>
    /// <returns>One line per missing and extra tag.</returns>
    public string Describe()
    {
        return string.Join("\n", Missing.Select(static tag => "missing " + tag)
            .Concat(Extra.Select(static tag => "extra " + tag)));
    }
}

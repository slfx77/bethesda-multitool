namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>One key's counters (plan sections 2 and 7.1, <c>keys[]</c>); every count is of distinct files (SHA-256).</summary>
/// <param name="Key">The version key.</param>
/// <param name="Reader">The reader that recognized the key's files.</param>
/// <param name="Files">The distinct files of the key.</param>
/// <param name="Supported">The distinct files read.</param>
/// <param name="Declined">The distinct files a reader declined.</param>
/// <param name="Failed">The distinct files whose read failed, was not attempted or was canceled.</param>
/// <param name="BlockTypes">Per block type, the distinct files carrying it.</param>
/// <param name="Tags">Per tag, the distinct files carrying it.</param>
internal sealed record MeshCensusKeyAggregate(
    string Key,
    string? Reader,
    int Files,
    int Supported,
    int Declined,
    int Failed,
    IReadOnlyDictionary<string, int> BlockTypes,
    IReadOnlyDictionary<string, int> Tags);

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>The result of one cover selection (plan section 7.2).</summary>
/// <param name="Universe">Every item the candidates carry, ordinal order.</param>
/// <param name="Candidates">The distinct candidate files (one per SHA-256).</param>
/// <param name="DistinctItemSets">The candidate groups after files with identical item sets collapsed.</param>
/// <param name="Greedy">The greedy picks, in pick order.</param>
/// <param name="Chosen">The picks reverse-delete pruning kept, in pick order.</param>
/// <param name="Uncovered">Universe items the chosen files do not cover (empty unless the candidates cannot cover them).</param>
internal sealed record MeshCensusCoverSelection(
    IReadOnlyList<string> Universe,
    int Candidates,
    int DistinctItemSets,
    IReadOnlyList<MeshCensusCoverCandidate> Greedy,
    IReadOnlyList<MeshCensusCoverCandidate> Chosen,
    IReadOnlyList<string> Uncovered);

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>One key's cover (plan section 2, <c>cover.keys[]</c>).</summary>
/// <param name="Key">The version key.</param>
/// <param name="BlockTypeItems">The key's <c>type:</c> items.</param>
/// <param name="TagItems">The key's <c>tag:</c> items.</param>
/// <param name="Candidates">The distinct Supported files of the key.</param>
/// <param name="DistinctItemSets">The candidate groups after identical item sets collapsed.</param>
/// <param name="Greedy">The greedy pick count.</param>
/// <param name="Pruned">The pick count after reverse-delete pruning.</param>
/// <param name="Uncovered">Items no chosen file covers.</param>
/// <param name="Files">The chosen files (or the declined control).</param>
internal sealed record MeshCensusCoverKey(
    string Key,
    int BlockTypeItems,
    int TagItems,
    int Candidates,
    int DistinctItemSets,
    int Greedy,
    int Pruned,
    IReadOnlyList<string> Uncovered,
    IReadOnlyList<MeshCensusCoverFile> Files)
{
    /// <summary>The key's item count.</summary>
    public int TotalItems => BlockTypeItems + TagItems;
}

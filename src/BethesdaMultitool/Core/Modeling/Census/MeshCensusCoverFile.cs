namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>One file of a key's cover (plan section 2, <c>cover.keys[].files[]</c>).</summary>
/// <param name="Role"><see cref="CoverRole" /> or <see cref="DeclinedControlRole" />.</param>
/// <param name="Sha256">The file's SHA-256.</param>
/// <param name="Size">The file's byte length.</param>
/// <param name="Entry">The entry of the occurrence the cover names (the first the census saw).</param>
/// <param name="Input">The index of that occurrence's command-line input.</param>
/// <param name="ItemCount">The file's item count (0 for a declined control).</param>
/// <param name="AlsoIn">Every other occurrence of the same bytes, as (input, entry).</param>
internal sealed record MeshCensusCoverFile(
    string Role,
    string Sha256,
    long Size,
    string Entry,
    int Input,
    int ItemCount,
    IReadOnlyList<(int Input, string Entry)> AlsoIn)
{
    /// <summary>A file of the greedy-plus-pruning cover.</summary>
    public const string CoverRole = "cover";

    /// <summary>The stand-in of a key whose every file a reader declined (the cover tool's rule 6).</summary>
    public const string DeclinedControlRole = "declined-control";
}

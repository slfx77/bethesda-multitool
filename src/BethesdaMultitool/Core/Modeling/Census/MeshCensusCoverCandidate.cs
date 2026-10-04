namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     One file the cover selector may choose (plan section 7.2): its identity (the SHA-256), its byte length and its
///     items (<c>type:&lt;block type&gt;</c> and <c>tag:&lt;tag&gt;</c>, every distinct string one item).
/// </summary>
/// <param name="Sha256">The lowercase SHA-256, the identity and the last tie-break.</param>
/// <param name="Size">The byte length, the second tie-break and the pruning order.</param>
/// <param name="Items">The file's items.</param>
internal sealed record MeshCensusCoverCandidate(string Sha256, long Size, IReadOnlyList<string> Items);

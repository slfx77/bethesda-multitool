namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     One mesh lookup a composition made outside its source plan's read receipts, recorded while a
///     <see cref="MeshArchiveObservationScope" /> is open on the calling flow: a path probe (the creature planner probes
///     for an idle animation before reading one) or a bounded read (the head-shape proof reads the head NIF and its TRI
///     through the conversion resolver). Every other mesh read leaves an AssetSelectionReceipt with the SHA-256 of its
///     bytes; together the two state everything a composition looked up in its mesh sources.
/// </summary>
/// <param name="Kind">The lookup.</param>
/// <param name="RequestedPath">The normalized virtual path (lowercase, backslashes) the set looked up.</param>
/// <param name="MaximumBytes">The bounded read's byte limit; zero for a path probe.</param>
/// <param name="Outcome">What the lookup found.</param>
/// <param name="PayloadSha256">Lowercase hexadecimal SHA-256 of the bytes a bounded read returned; otherwise null.</param>
/// <param name="Failure">The type name of the exception a failed bounded read threw; otherwise null.</param>
internal sealed record MeshArchiveObservation(
    MeshArchiveObservationKind Kind,
    string RequestedPath,
    int MaximumBytes,
    MeshArchiveObservationOutcome Outcome,
    string? PayloadSha256 = null,
    string? Failure = null);

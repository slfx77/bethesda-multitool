namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     One lookup an actor tile's composition made in its asset sources and what it found, stated by content: a read by
///     the SHA-256 of the bytes it returned, a miss or a probe by its outcome. Paths compare without case, as the archive
///     and loose-file lookups do.
/// </summary>
/// <param name="Kind">Which lookup.</param>
/// <param name="RequestedPath">The data-relative path as the lookup was asked.</param>
/// <param name="MaximumBytes">A bounded read's byte limit (it decides whether an oversize file fails); zero otherwise.</param>
/// <param name="Outcome">What the lookup found.</param>
/// <param name="PayloadSha256">Lowercase hexadecimal SHA-256 of the bytes read; null unless the outcome is Read.</param>
internal sealed record ActorTileDependency(
    ActorTileDependencyKind Kind,
    string RequestedPath,
    int MaximumBytes,
    ActorTileDependencyOutcome Outcome,
    string? PayloadSha256)
{
    /// <summary>
    ///     Whether <paramref name="observed" /> is the same lookup with the same result now. An Unavailable outcome on
    ///     either side never matches.
    /// </summary>
    /// <param name="observed">The lookup repeated against the current sources.</param>
    /// <returns>True only when the kind, path, limit, outcome and content hash all agree.</returns>
    internal bool Matches(ActorTileDependency observed)
    {
        ArgumentNullException.ThrowIfNull(observed);
        return Outcome != ActorTileDependencyOutcome.Unavailable &&
               Kind == observed.Kind &&
               MaximumBytes == observed.MaximumBytes &&
               Outcome == observed.Outcome &&
               string.Equals(RequestedPath, observed.RequestedPath, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(PayloadSha256, observed.PayloadSha256, StringComparison.Ordinal);
    }
}

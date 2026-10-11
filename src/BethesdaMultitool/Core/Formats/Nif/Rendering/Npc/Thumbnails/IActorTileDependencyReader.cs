namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Repeats a stated actor tile dependency against the sources of the current open, so a stored tile is served only
///     when every input it was composed from is unchanged (plan slice A4).
/// </summary>
internal interface IActorTileDependencyReader
{
    /// <summary>Repeats the lookup a dependency describes and reports what it finds now.</summary>
    /// <param name="dependency">A stated dependency.</param>
    /// <param name="cancellationToken">Observed before the lookup.</param>
    /// <returns>
    ///     The same lookup (kind, path and limit) with its current outcome and content hash, or with the Unavailable outcome
    ///     when it cannot be observed cleanly.
    /// </returns>
    ActorTileDependency Observe(ActorTileDependency dependency, CancellationToken cancellationToken);
}

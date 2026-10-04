namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The read context and selection options of one census run (plan section 1): the sibling <c>mesh</c> commands'
///     <c>--game</c>, <c>--platform</c>, <c>--skeleton</c> and <c>--data-root</c>, passed through
///     <see cref="BethesdaModelWorkflow.CreateAppOptions" /> unchanged, and the archive selection (<c>--entry</c>,
///     <c>--all</c>). None of them switches census code: they name the files and facts the readers read.
/// </summary>
/// <param name="Game">The game whose units apply (<c>--game</c>), or null.</param>
/// <param name="Platform">
///     The console a big-endian NIF was shipped for (<c>--platform</c>, <c>x360</c> or <c>ps3</c>), or null. It is also
///     the only source of the <c>speccompanion=1</c> tag's platform: the census infers no platform from a path.
/// </param>
/// <param name="Skeleton">The skeleton file every <c>.kf</c> binds to (<c>--skeleton</c>), or null.</param>
/// <param name="DataRoots">The Data folders textures resolve from (<c>--data-root</c>), earlier first; empty infers one.</param>
/// <param name="All">Whether every entry of an archive input is read (<c>--all</c>).</param>
/// <param name="Entries">The archive entries to read (<c>--entry</c>, repeatable); valid with exactly one archive input.</param>
internal sealed record MeshCensusOptions(
    string? Game,
    string? Platform,
    string? Skeleton,
    IReadOnlyList<string> DataRoots,
    bool All,
    IReadOnlyList<string> Entries)
{
    /// <summary>No game, platform, skeleton, data root or archive selection.</summary>
    public static MeshCensusOptions Default { get; } = new(null, null, null, [], false, []);
}

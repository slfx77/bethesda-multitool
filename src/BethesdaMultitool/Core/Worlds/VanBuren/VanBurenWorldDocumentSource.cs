using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     Van Buren's world adapter: an install's levels as 2D maps. The build is a 3D game and its scenes are read, but
///     no 3D view is offered yet.
/// </summary>
internal sealed class VanBurenWorldDocumentSource : IClassicWorldDocumentSource
{
    private VanBurenWorldDocumentSource(VanBurenWorldSource source)
    {
        Source = source;
    }

    /// <summary>The levels.</summary>
    internal VanBurenWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>Opens the adapter over an install.</summary>
    /// <param name="root">The install folder.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The adapter.</returns>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static VanBurenWorldDocumentSource Open(string root, long generation)
    {
        return new VanBurenWorldDocumentSource(VanBurenWorldSource.Open(root, generation));
    }

    /// <summary>
    ///     No browsed file opens a level: an install shows its archives as files, and a level is several members of
    ///     one.
    /// </summary>
    /// <param name="assetPath">The browsed path.</param>
    /// <returns>Null.</returns>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        return null;
    }

    /// <inheritdoc />
    public ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        return Source.LoadCatalogAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var map = await Source.LoadMapAsync(entry, cancellationToken).ConfigureAwait(false);
        return map is null ? null : VanBurenWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Source.Validate(entry);
        return ValueTask.FromResult<WorldScenePresentation?>(null);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     The world source Explore &gt; Maps hands the Shared <c>WorldViewerHost</c> for a classic install: the registered
///     adapter of the install's game (<see cref="ClassicWorldAdapters" />), opened on first use, with the game's
///     <see cref="GameProfile.WorldDimensions" /> enforced.
/// </summary>
/// <remarks>
///     <para>
///         <b>Opened on first use.</b> Creating the source reads nothing; the adapter opens on the first load (normally the
///         catalog, which the host runs on the thread pool), so a missing directory or an unreadable install surfaces as a
///         failed load in the host's status line instead of an exception in the pane, and a load after such a failure tries
///         again.
///     </para>
///     <para>
///         <b>Generation.</b> Fixed for the source's lifetime; the adapter is opened with it, so every catalog, entry and
///         document carries it. A host that reopens the install creates a new source with a new generation, which turns every
///         entry and document of the old one stale (Shared <see cref="IWorldCatalogSource" /> rules).
///     </para>
///     <para>
///         <b>Dimensions.</b> A two-dimensional game's catalog may not offer a 3D view: a catalog that does is refused with
///         <see cref="InvalidDataException" /> naming the first such entry, so an adapter bug shows in the status line instead
///         of a 2D/3D switch that leads nowhere. <see cref="OffersScenes" /> tells the host whether to create a 3D presenter.
///     </para>
///     <para>
///         <b>Palette lights.</b> The adapter opens attached to <see cref="PaletteLights" /> under the source's generation
///         (<see cref="ClassicWorldAdapter.Open" />), so a source whose scenes carry Shared palette light programs (a
///         Redguard world's terrain) registers each program's environment there while its models load. Explore &gt; Maps
///         passes its pane-wide registry, which its presenter's draw route factory resolves through; any other owner gets
///         a registry of the source's own, which a capture resolves through.
///     </para>
///     <para>
///         <b>Disposal.</b> Disposes the adapter once, waiting for a load in progress to observe its cancellation; later
///         loads throw <see cref="ObjectDisposedException" />, which the host reports as a stale load. Once the adapter is
///         released, the generation's palette light environments stop resolving
///         (<see cref="ClassicPaletteLightRegistry.Retire" />).
///     </para>
/// </remarks>
internal sealed class ClassicWorldSource : IWorldDocumentSource, IClassicWorldThumbnailIdentitySource, IAsyncDisposable
{
    private readonly ClassicWorldAdapter _adapter;
    private readonly Lock _sync = new();
    private bool _disposed;
    private Task? _disposal;
    private IClassicWorldDocumentSource? _inner;

    /// <summary>Pairs an install with its game's adapter; reads nothing.</summary>
    /// <param name="profile">The install's game profile.</param>
    /// <param name="adapter">The adapter registered for that game.</param>
    /// <param name="installRoot">The install root the classic locator detected.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <param name="paletteLights">The registry the adapter's palette light environments go to, or null for a new one.</param>
    /// <exception cref="ArgumentNullException">The profile or adapter is null.</exception>
    /// <exception cref="ArgumentException">The install root is blank, or the adapter serves another game.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The generation is negative.</exception>
    internal ClassicWorldSource(GameProfile profile, ClassicWorldAdapter adapter, string installRoot, long generation,
        ClassicPaletteLightRegistry? paletteLights = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        if (adapter.Game != profile.Game)
        {
            throw new ArgumentException("The world adapter serves " + adapter.Game + ", not " + profile.Game + ".",
                nameof(adapter));
        }

        Profile = profile;
        _adapter = adapter;
        InstallRoot = installRoot;
        CurrentGeneration = generation;
        PaletteLights = paletteLights ?? new ClassicPaletteLightRegistry();
    }

    /// <summary>
    ///     The registry this source's palette light environments go to and a draw route factory resolves through (see the
    ///     type remarks).
    /// </summary>
    public ClassicPaletteLightRegistry PaletteLights { get; }

    /// <summary>The install's game profile.</summary>
    public GameProfile Profile { get; }

    /// <summary>The install root the adapter opens.</summary>
    public string InstallRoot { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>Whether the game's worlds may offer 3D views, so the host needs a 3D presenter.</summary>
    public bool OffersScenes => Profile.WorldDimensions == WorldDimensions.ThreeDimensional;

    /// <summary>
    ///     The layer sets the source's scenes open with turned off (<see cref="ClassicWorldAdapter.HiddenLayerSets" />):
    ///     the 3D presenter is told to turn them off when the source is shown, and a capture turns them off as well. Under
    ///     Stormhold's or Dawnstar's game depth scale (<see cref="TrySetTravelsGameLens" />) the floor and ceiling stay
    ///     on (design d20 3.7): they are lens doors, shut at the game's spots, where the game's own background shows, and
    ///     opening as the view eases away from them.
    /// </summary>
    public IReadOnlyList<string> HiddenLayerSets => _adapter.HiddenLayerSets;

    /// <inheritdoc />
    /// <exception cref="InvalidDataException">A two-dimensional game's catalog offers a 3D view.</exception>
    public async ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var catalog = await Inner().LoadCatalogAsync(cancellationToken).ConfigureAwait(false);
        if (!OffersScenes && catalog.Entries.FirstOrDefault(static candidate => candidate.HasScene3D) is { } entry)
        {
            throw new InvalidDataException("The " + Profile.Game + " world adapter offers a 3D view of '" + entry.Id +
                                           "', but " + Profile.Game +
                                           " is a two-dimensional game (GameProfile.WorldDimensions).");
        }

        return catalog;
    }

    /// <inheritdoc />
    public ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Inner().LoadMapAsync(entry, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Inner().LoadSceneAsync(entry, cancellationToken);
    }

    /// <summary>
    ///     The scene a catalog thumbnail frames its capture by: the adapter's framing scene when it offers one
    ///     (<see cref="IClassicWorldSceneFramingSource" />, which reads less than the full scene), else the full scene.
    /// </summary>
    /// <param name="entry">An entry of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene presentation, or null when the entry offers none.</returns>
    public ValueTask<WorldScenePresentation?> LoadSceneFramingAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var inner = Inner();
        return inner is IClassicWorldSceneFramingSource framing
            ? framing.LoadSceneFramingAsync(entry, cancellationToken)
            : inner.LoadSceneAsync(entry, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<ThumbnailCacheKey?> GetThumbnailKeyAsync(WorldEntry entry,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        token.ThrowIfCancellationRequested();
        var inner = Inner();
        return inner is IClassicWorldThumbnailIdentitySource thumbnails
            ? thumbnails.GetThumbnailKeyAsync(entry, token)
            : ValueTask.FromResult<ThumbnailCacheKey?>(null);
    }

    /// <summary>
    ///     Whether every entry <see cref="EntryForAsset" /> names for a leaf of a directory install is listed by the
    ///     catalog (<see cref="ClassicWorldAdapter.AssetEntriesAreExact" />), so a file may count as a map before the catalog
    ///     loads.
    /// </summary>
    public bool AssetEntriesAreExact => _adapter.AssetEntriesAreExact;

    /// <summary>The catalog entry a browsed asset opens (an Arena .MIF or .RMD opens its map), or null.</summary>
    /// <param name="assetPath">The asset's virtual path.</param>
    /// <param name="layerSource">The layer that supplies the asset (an Assets tree leaf's source label), or null.</param>
    /// <returns>The entry identity, which the loaded catalog may or may not hold.</returns>
    public string? EntryForAsset(string assetPath, string? layerSource = null)
    {
        return _adapter.EntryForAsset(assetPath, layerSource);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            _disposed = true;
            if (_disposal is null || _disposal.IsFaulted || _disposal.IsCanceled)
                _disposal = DisposeCoreAsync();
            return new ValueTask(_disposal);
        }
    }

    private async Task DisposeCoreAsync()
    {
        await Task.Yield(); // Publish the attempt before invoking the adapter.
        if (_inner is { } inner)
        {
            await inner.DisposeAsync().ConfigureAwait(false);
            lock (_sync) _inner = null; // Keep the same failed original reachable for the next explicit retry.
        }

        // Only after the adapter released: a failed release keeps the environments for the retry's documents.
        PaletteLights.Retire(CurrentGeneration);
    }

    /// <summary>
    ///     Sets the strength of Stormhold's or Dawnstar's game depth scale (<see cref="Travels.TravelsGameLens" />) before
    ///     the first scene loads; opens the adapter.
    /// </summary>
    /// <param name="strength">0 for none; above 0 and at most 1 otherwise.</param>
    /// <returns>False when the install is not a Stormhold or Dawnstar install, which has no such scale.</returns>
    internal bool TrySetTravelsGameLens(double strength)
    {
        if (Inner() is not Travels.TravelsWorldDocumentSource travels)
        {
            return false;
        }

        travels.Source.GameLens = strength;
        return true;
    }

    /// <summary>
    ///     The strength of Stormhold's or Dawnstar's game depth scale (<see cref="TrySetTravelsGameLens" />), read from the
    ///     adapter: 0 for none, for any other game and while the adapter is not open. Never opens the adapter.
    /// </summary>
    internal double TravelsGameLens
    {
        get
        {
            lock (_sync)
            {
                return _inner is Travels.TravelsWorldDocumentSource travels ? travels.Source.GameLens : 0;
            }
        }
    }

    /// <summary>
    ///     The snapshot of a Stormhold or Dawnstar map entry's scene (<see cref="Travels.TravelsSceneSnapshot" />,
    ///     design d20 D28), once that scene has loaded; false for another game, another entry kind, a scene not loaded
    ///     yet or a source already disposed. Never opens the adapter.
    /// </summary>
    /// <param name="entryId">The entry's identity, such as <c>travels/dungeon/2</c>.</param>
    /// <param name="snapshot">The snapshot, or null.</param>
    /// <returns>Whether there is one.</returns>
    /// <exception cref="ArgumentNullException">The entry's identity is null.</exception>
    internal bool TryGetTravelsSnapshot(string entryId,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Travels.TravelsSceneSnapshot? snapshot)
    {
        snapshot = null;
        if (!Travels.TravelsWorldIds.TryParseMap(entryId, out var mapId))
        {
            return false;
        }

        // Never opens the adapter: a scene that loaded opened it already.
        IClassicWorldDocumentSource? inner;
        lock (_sync)
        {
            if (_disposed)
            {
                return false;
            }

            inner = _inner;
        }

        return inner is Travels.TravelsWorldDocumentSource travels &&
               travels.Source.TryGetSnapshot(mapId, out snapshot);
    }

    /// <summary>The opened adapter, opening it on first use; a failed open is tried again by the next load.</summary>
    private IClassicWorldDocumentSource Inner()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _inner ??= _adapter.Open(InstallRoot, CurrentGeneration, PaletteLights);
        }
    }
}

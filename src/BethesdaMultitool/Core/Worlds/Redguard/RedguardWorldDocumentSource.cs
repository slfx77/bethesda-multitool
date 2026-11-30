using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     The Redguard world source as the Shared world viewer host loads it (slice S6): <see cref="RedguardWorldSource" />'s
///     catalog, and each entry's map and scene wrapped in their presentations with the Redguard inspection text
///     (<see cref="RedguardWorldInspection" />). Registered for Redguard in <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />, and the geometry loaded later through the
///     scene's content provider. The map presentation names its materialized marker bridge explicitly, so its descriptions
///     and the host's selection use one numbering; the scene presentation names no bridge. The wrapped source reads
///     nothing until the catalog loads, and <see cref="Open" /> only checks that the directory exists. Attached to a
///     palette light registry (<see cref="AttachPaletteLights" />), the wrapped source draws its terrains by palette light
///     programs and the Inspection says the haze is drawn.
/// </remarks>
internal sealed class RedguardWorldDocumentSource : IClassicWorldDocumentSource, IClassicPaletteLightSource
{
    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private RedguardWorldDocumentSource(RedguardWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped Redguard world source.</summary>
    internal RedguardWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>Opens the source over a Redguard data directory (the install root the classic locator detects).</summary>
    /// <param name="dataRoot">
    ///     The directory holding WORLD.INI and the text database (ENGLISH.RTX, or the 1998 demo's ENGDEMO.RTX).
    /// </param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static RedguardWorldDocumentSource Open(string dataRoot, long generation)
    {
        return new RedguardWorldDocumentSource(RedguardWorldSource.Open(dataRoot, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed Redguard file opens: a <c>.RGM</c> its map (<c>redguard/map/STEM</c>); null for any
    ///     other file. A WLD opens nothing: a terrain is drawn under the maps whose plan names it (ISLAND.WLD under ISLAND and
    ///     EXTPALAC), and EXTPALAC.WLD under none.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var name = assetPath[(assetPath.LastIndexOfAny(PathSeparators) + 1)..];
        var extension = Path.GetExtension(name);
        if (name.Length == extension.Length ||
            !extension.Equals(RedguardWorldInstall.MapExtension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return RedguardWorldIds.Map(Path.GetFileNameWithoutExtension(name));
    }

    /// <inheritdoc />
    public void AttachPaletteLights(Action<ScenePaletteLightEnvironment> publish)
    {
        Source.AttachPaletteLights(publish);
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
        return map is null ? null : RedguardWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var scene = await Source.LoadSceneAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null
            ? null
            : RedguardWorldInspection.ScenePresentation(entry, scene, Source.DrawsPaletteLights);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The Arena world source as the Shared world viewer host loads it (slice S5): <see cref="ArenaWorldSource" />'s
///     catalog, and each entry's map and scene wrapped in their presentations with the Arena inspection text
///     (<see cref="ArenaWorldInspection" />). Registered for Arena in <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     <para>
///         Everything else is the wrapped source's: one decode path (the library, the generator, the scene readers), loads one
///         at a time on the thread pool, cancellation, stale and foreign entries refused with <see cref="ArgumentException" />,
///         and the geometry loaded later through the scene's content provider. The map presentation names its materialized
///         marker bridge explicitly (the one the host would build from the domain the map builder sized), so its descriptions
///         and the host's selection use one numbering. The scene presentation names no bridge: the shared default presenter
///         numbers the scene's placements in its own domain.
///     </para>
///     <para>
///         The wrapped source reads nothing until the catalog loads, and <see cref="Open" /> only checks that the directory,
///         or the disc image that holds it (the Arena CD, which Explore opens as the install), exists.
///     </para>
///     <para>
///         Attached to a palette light registry (<see cref="AttachPaletteLights" />, Explore &gt; Maps and the capture), the
///         wrapped source draws ACD.EXE's light through Shared palette light programs (palette light adoption 7.2).
///     </para>
/// </remarks>
internal sealed class ArenaWorldDocumentSource : IClassicWorldDocumentSource, IClassicPaletteLightSource
{
    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private ArenaWorldDocumentSource(ArenaWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped Arena world source.</summary>
    internal ArenaWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>
    ///     Opens the source over an ARENA data directory (the install root the classic locator detects), or over the disc
    ///     image whose root holds it (the install Explore detects in one file).
    /// </summary>
    /// <param name="dataRoot">The directory holding GLOBAL.BSA and TEMPLATE.DAT, or the image.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">Neither a directory nor a file exists at the data root.</exception>
    public static ArenaWorldDocumentSource Open(string dataRoot, long generation)
    {
        return new ArenaWorldDocumentSource(ArenaWorldSource.Open(dataRoot, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed Arena file opens: a .MIF its map (<c>arena/mif/NAME.MIF</c>, its starting level), a
    ///     .RMD its wilderness chunk (<c>arena/rmd/NAME.RMD</c>); null for any other file. Loose and archived copies share
    ///     the name, as the catalog lists them once.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var name = assetPath[(assetPath.LastIndexOfAny(PathSeparators) + 1)..];
        var extension = Path.GetExtension(name);
        if (name.Length == extension.Length)
        {
            return null;
        }

        if (extension.Equals(".MIF", StringComparison.OrdinalIgnoreCase))
        {
            return ArenaWorldIds.Mif(name);
        }

        return extension.Equals(".RMD", StringComparison.OrdinalIgnoreCase) ? ArenaWorldIds.Rmd(name) : null;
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
        return map is null ? null : ArenaWorldInspection.MapPresentation(entry, map.Document);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var scene = await Source.LoadSceneResultAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null ? null : ArenaWorldInspection.ScenePresentation(entry, scene);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

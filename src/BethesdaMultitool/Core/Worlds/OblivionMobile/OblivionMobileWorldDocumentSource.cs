using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>
///     The Oblivion mobile world source as the Shared world viewer host loads it (slice S6, 2D only):
///     <see cref="OblivionMobileWorldSource" />'s catalog, and each entry's map wrapped in its presentation with the
///     Oblivion mobile inspection text (<see cref="OblivionMobileWorldInspection" />). Registered for
///     <c>BethesdaGame.OblivionMobile</c> in <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />. The map presentation names its materialized
///     marker bridge explicitly, so its descriptions and the host's selection use one numbering. A scene request checks its
///     entry and returns null: the game's profile is two-dimensional and no entry offers a 3D view. The wrapped source reads
///     nothing until the catalog loads, and <see cref="Open" /> only checks that the path exists.
/// </remarks>
internal sealed class OblivionMobileWorldDocumentSource : IClassicWorldDocumentSource
{
    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private OblivionMobileWorldDocumentSource(OblivionMobileWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped Oblivion mobile world source.</summary>
    internal OblivionMobileWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>
    ///     Opens the source over an Oblivion mobile install, the path the classic locator detected: the MIDlet JAR itself (a
    ///     JAR carrying <c>eso.ver</c>, <c>startup.scr</c> and one base text table (<c>lang_0.txt</c>, <c>lang_0.dat</c> or
    ///     <c>lang.dat</c>), Explore's
    ///     <c>AssetBrowseSession.TryOpenGameArchive</c>), or the directory it was unpacked into
    ///     (<c>AssetBrowseSession.TryOpenGameRoot</c>). <c>ClassicWorldMapPane</c> hands either through as the session's
    ///     <c>SourcePath</c>.
    /// </summary>
    /// <param name="root">The JAR or the directory.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static OblivionMobileWorldDocumentSource Open(string root, long generation)
    {
        return new OblivionMobileWorldDocumentSource(OblivionMobileWorldSource.Open(root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed Oblivion mobile file opens: a <c>.jtm</c> tile map its level
    ///     (<c>oblivion-mobile/level/STEM</c>); null for any other file. An atlas (<c>.cml</c>) or a script (<c>.scr</c>)
    ///     opens nothing: one atlas draws several levels (retail: <c>l01_1.cml</c> draws l01_1 and l04_1) and one script may
    ///     load several.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var name = assetPath[(assetPath.LastIndexOfAny(PathSeparators) + 1)..];
        var extension = Path.GetExtension(name);
        var stem = name[..^extension.Length];
        if (string.IsNullOrWhiteSpace(stem) ||
            !extension.Equals(OblivionMobileWorldCatalogBuilder.TileMapExtension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return OblivionMobileWorldIds.Level(stem);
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
        return map is null ? null : OblivionMobileWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        Source.CheckSceneEntry(entry);
        return ValueTask.FromResult<WorldScenePresentation?>(null);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

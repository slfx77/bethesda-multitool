using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The Stormhold and Dawnstar world source as the Shared world viewer host loads it:
///     <see cref="TravelsWorldSource" />'s catalog, the layout map every entry opens and each map's 3D scene, each
///     wrapped in its presentation with the inspection text (<see cref="TravelsWorldInspection" />). Registered for
///     <c>BethesdaGame.Stormhold</c> and <c>BethesdaGame.Dawnstar</c> in <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />. The map presentation names its
///     materialized marker bridge explicitly, so its descriptions and the host's selection use one numbering. A scene
///     request returns null for an entry that offers no 3D view (the layout, or every map of an install whose view
///     pictures do not read). The wrapped source reads nothing until the catalog loads, and opening only checks that
///     the path exists. Attached to the pane's or the capture's palette light registry
///     (<see cref="AttachPaletteLights" />), the wrapped source builds its models with the fog (D9), and the scenes
///     open with the plain copy turned off (<see cref="HiddenLayerSets" />).
/// </remarks>
internal sealed class TravelsWorldDocumentSource : IClassicWorldDocumentSource, IClassicPaletteLightSource
{
    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private TravelsWorldDocumentSource(TravelsWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped world source.</summary>
    internal TravelsWorldSource Source { get; }

    /// <summary>
    ///     The layer set a Stormhold or Dawnstar scene opens with turned off: the plain copy of every picture
    ///     (<see cref="TravelsSceneFog.PlainSet" />), so the fog shows (D9).
    /// </summary>
    public static IReadOnlyList<string> HiddenLayerSets { get; } = [TravelsSceneFog.PlainSet];

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>
    ///     Opens the source over a Stormhold install, the path the classic locator detected: the MIDlet JAR itself (a
    ///     JAR carrying <c>ESGame.class</c>, <c>charin.dat</c> and <c>monsterfilenamesin.dat</c>, Explore's
    ///     <c>AssetBrowseSession.TryOpenGameArchive</c>), or the directory it was unpacked into
    ///     (<c>AssetBrowseSession.TryOpenGameRoot</c>). <c>ClassicWorldMapPane</c> hands either through as the
    ///     session's <c>SourcePath</c>.
    /// </summary>
    /// <param name="root">The JAR or the directory.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static TravelsWorldDocumentSource OpenStormhold(string root, long generation)
    {
        return new TravelsWorldDocumentSource(TravelsWorldSource.Open(TravelsWorldGame.Stormhold, root, generation));
    }

    /// <summary>
    ///     Opens the source over a Dawnstar install: the MIDlet JAR (carrying <c>ESGame.class</c>, <c>datfiles.lmp</c>
    ///     and <c>imgfiles.lmp</c>) or the directory it was unpacked into.
    /// </summary>
    /// <param name="root">The JAR or the directory.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static TravelsWorldDocumentSource OpenDawnstar(string root, long generation)
    {
        return new TravelsWorldDocumentSource(TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed file opens: <c>geomin.dat</c> (the map graph) and <c>dungnamesin.dat</c>
    ///     (Stormhold's map names) the layout (<c>travels/dungeons</c>), whatever their case or folder (an unpacked
    ///     Dawnstar mounts <c>datfiles.lmp</c>'s members under it); null for any other file, the lump itself included,
    ///     which holds every table.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var name = assetPath[(assetPath.LastIndexOfAny(PathSeparators) + 1)..];
        return name.Equals(TravelsRecordSynthesizer.DungeonFile, StringComparison.OrdinalIgnoreCase) ||
               name.Equals(TravelsRecordSynthesizer.DungeonNameFile, StringComparison.OrdinalIgnoreCase)
            ? TravelsWorldIds.Layout
            : null;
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
        return map is null ? null : TravelsWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var scene = await Source.LoadSceneResultAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null ? null : TravelsWorldInspection.ScenePresentation(entry, scene);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

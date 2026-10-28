using BethesdaMultitool.Core.Modeling;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     The Battlespire world source as the Shared world viewer host loads it (slice S6):
///     <see cref="BattlespireWorldSource" />'s catalog, and each entry's map and scene wrapped in their presentations with the
///     Battlespire inspection text (<see cref="BattlespireWorldInspection" />). Registered for Battlespire in
///     <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation, stale
///     and foreign entries refused with <see cref="ArgumentException" />, and the geometry loaded later through the scene's
///     content provider. The map presentation names its materialized marker bridge explicitly, so its descriptions and the
///     host's selection use one numbering; the scene presentation names no bridge. The wrapped source reads nothing until the
///     catalog loads, and <see cref="Open" /> only checks that the directory exists.
/// </remarks>
internal sealed class BattlespireWorldDocumentSource : IClassicWorldDocumentSource, IClassicPaletteLightSource
{
    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private BattlespireWorldDocumentSource(BattlespireWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped Battlespire world source.</summary>
    internal BattlespireWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>Opens the source over a Battlespire install (the install root the classic locator detects).</summary>
    /// <param name="root">The directory holding GAMEDATA (or GAMEDATA itself).</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static BattlespireWorldDocumentSource Open(string root, long generation)
    {
        return new BattlespireWorldDocumentSource(BattlespireWorldSource.Open(root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed Battlespire file opens: a <c>.BS6</c> level (a BS6.BSA entry or a loose file) its
    ///     level (<c>battlespire/level/STEM</c>, the first level of that name); null for any other file. <c>3D.BS6</c> is the
    ///     second mesh archive, a BSA despite its extension, and opens nothing; so does <c>BS6.BSA</c> itself.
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
            !extension.Equals(BattlespireWorldInstall.LevelExtension, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(ClassicModelCompanions.SecondMeshArchiveName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(name);
        return string.IsNullOrWhiteSpace(stem) ? null : BattlespireWorldIds.Level(stem);
    }

    /// <summary>
    ///     Attaches the world view's palette light registry: the wrapped source then draws its lit models by palette light
    ///     programs and publishes each environment (<see cref="BattlespireWorldSource.AttachPaletteLights" />).
    /// </summary>
    /// <param name="publish">Registers one environment; thread-safe.</param>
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
        return map is null ? null : BattlespireWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var scene = await Source.LoadSceneAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null
            ? null
            : BattlespireWorldInspection.ScenePresentation(entry, scene, Source.DrawsPaletteLights);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

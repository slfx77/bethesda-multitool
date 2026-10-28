using System.Collections.Frozen;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     The Shadowkey world source as the Shared world viewer host loads it (slice S6): <see cref="ShadowkeyWorldSource" />'s
///     catalog, and each entry's map and scene wrapped in their presentations with the Shadowkey inspection text
///     (<see cref="ShadowkeyWorldInspection" />). Registered for Shadowkey in <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />, and the geometry loaded later through the
///     scene's content provider. The map presentation names its materialized marker bridge explicitly, so its descriptions
///     and the host's selection use one numbering; the scene presentation names no bridge. The wrapped source reads
///     nothing until the catalog loads, and <see cref="Open" /> only checks that the directory exists. Attached to the
///     pane's or the capture's palette light registry (<see cref="AttachPaletteLights" />), the wrapped source draws its
///     zones' terrain by palette light program (palette light adoption 7.3).
/// </remarks>
internal sealed class ShadowkeyWorldDocumentSource : IClassicWorldDocumentSource, IClassicPaletteLightSource
{
    /// <summary>
    ///     The file families that belong to one zone and to nothing else in the install (21 of each on retail, one
    ///     <c>.sta</c>), so a browsed one opens its zone.
    /// </summary>
    private static readonly FrozenSet<string> ZoneExtensions = new[]
    {
        ".zmp", ".zcp", ".zsk", ".ztx", ".zlu", ".zfg", ".ent", ".sta", ".sur", ".zon", ".pth", ".stn", ".pal"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private ShadowkeyWorldDocumentSource(ShadowkeyWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped Shadowkey world source.</summary>
    internal ShadowkeyWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>
    ///     Opens the source over a Shadowkey application directory (the install root the classic locator detects, the
    ///     directory holding <c>6R51.APP</c>, <c>azra.zon</c> and <c>StringTable.eng</c>).
    /// </summary>
    /// <param name="root">The application directory.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static ShadowkeyWorldDocumentSource Open(string root, long generation)
    {
        return new ShadowkeyWorldDocumentSource(ShadowkeyWorldSource.Open(root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed Shadowkey file opens: a zone file (<c>.zmp .zcp .zsk .ztx .zlu .zfg .ent .sta .sur
    ///     .zon .pth .stn .pal</c>) its zone (<c>shadowkey/zone/STEM</c>); null for any other file, such as a zone's model,
    ///     sprite or sound list, its script, or a global pack.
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
        if (string.IsNullOrWhiteSpace(stem) || !ZoneExtensions.Contains(extension))
        {
            return null;
        }

        return ShadowkeyWorldIds.Zone(stem);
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
        return map is null ? null : ShadowkeyWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var scene = await Source.LoadSceneAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null
            ? null
            : ShadowkeyWorldInspection.ScenePresentation(entry, scene, Source.DrawsPaletteLights);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

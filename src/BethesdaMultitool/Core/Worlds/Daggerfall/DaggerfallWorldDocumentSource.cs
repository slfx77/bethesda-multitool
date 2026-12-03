using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall world source as the Shared world viewer host loads it (slice S6): <see cref="DaggerfallWorldSource" />'s
///     catalog, and each entry's map and scene (the world map, an exterior's, a dungeon's or a wilderness's) wrapped in their
///     presentations with the Daggerfall inspection text (<see cref="DaggerfallWorldInspection" />,
///     <see cref="DaggerfallExteriorInspection" />, <see cref="DaggerfallWildernessInspection" />).
///     Registered for Daggerfall in <see cref="ClassicWorldAdapters" />, with <see cref="HiddenLayerSets" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />, and the dungeon geometry loaded later through
///     the scene's content provider. The map presentations name their materialized marker bridge explicitly, so their
///     descriptions and the host's selection use one numbering; the scene presentation names no bridge. The wrapped source
///     reads nothing until the catalog loads, and <see cref="Open" /> only checks that the directory exists.
/// </remarks>
internal sealed class DaggerfallWorldDocumentSource : IClassicWorldDocumentSource
{
    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    /// <summary>The prefixes of MAPS.BSA's four per-region entries, each followed by the region's three digits.</summary>
    private static readonly string[] RegionEntryPrefixes = ["MAPNAMES.", "MAPTABLE.", "MAPPITEM.", "MAPDITEM."];

    /// <summary>The files the world map is drawn from.</summary>
    private static readonly string[] WorldFiles =
    [
        DaggerfallWorldInstall.MapsArchiveName, DaggerfallWorldInstall.WoodsFileName,
        DaggerfallWorldInstall.ClimateFileName, DaggerfallWorldInstall.PoliticFileName
    ];

    private DaggerfallWorldDocumentSource(DaggerfallWorldSource source)
    {
        Source = source;
    }

    /// <summary>
    ///     The layer sets a Daggerfall scene opens with turned off: the dungeon scene reader's editor layer,
    ///     <c>scene.editor</c> (<see cref="DaggerfallDungeonSceneBuilder.EditorLayerSet" />), which holds the models FALL.EXE
    ///     never loads or deletes off the grid origin (owner ruling 2026-10-14). The world view draws default-off sets, so it
    ///     is turned off here, and the viewer's Layers settings turn it on; an exterior's scene declares the set empty.
    /// </summary>
    public static IReadOnlyList<string> HiddenLayerSets { get; } = [DaggerfallDungeonSceneBuilder.EditorLayerSet];

    /// <summary>The wrapped Daggerfall world source.</summary>
    internal DaggerfallWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>Opens the source over a Daggerfall install (the install root the classic locator detects).</summary>
    /// <param name="installRoot">The directory holding ARENA2, or ARENA2 itself.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static DaggerfallWorldDocumentSource Open(string installRoot, long generation)
    {
        return new DaggerfallWorldDocumentSource(DaggerfallWorldSource.Open(installRoot, generation));
    }

    /// <summary>
    ///     <see cref="EntryForAsset" /> with the leaf's layer read, decided without a read: a region table (MAPNAMES,
    ///     MAPTABLE, MAPPITEM or MAPDITEM and three digits) opens its region only as a MAPS.BSA entry, that is when its
    ///     layer is the MAPS.BSA archive (a retail install lists the archive's members by bare name, the archive's path
    ///     their source) or its path has a MAPS.BSA segment before the name; served by any other layer (the loose MAP*.058
    ///     tables of the 1995 demos) it opens nothing (DF-MAPTABLE-LOOSE, 2026-11-29: mapping them named an entry the
    ///     catalog then lacked, which ClassicWorldAssetEntryRetailTests refuses). Since DF95-REGION-TABLES those
    ///     tables are read (<see cref="Daggerfall1995RegionTables" />) and the 1995 catalog lists their region with no
    ///     view, so a loose table still opens nothing: whether it should name that region is an open question for the
    ///     review page. An unknown layer, and every other file, map as <see cref="EntryForAsset" /> maps them.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <param name="layerSource">The layer that supplies the asset (an Assets tree leaf's Source), or null.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForLayeredAsset(string assetPath, string? layerSource)
    {
        var entry = EntryForAsset(assetPath);
        if (entry is null || entry == DaggerfallWorldIds.World || layerSource is null)
        {
            return entry;
        }

        var segments = assetPath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        var layerName = layerSource.TrimEnd(PathSeparators);
        layerName = layerName[(layerName.LastIndexOfAny(PathSeparators) + 1)..];
        var inMapsArchive =
            (segments.Length >= 2 &&
             segments[^2].Equals(DaggerfallWorldInstall.MapsArchiveName, StringComparison.OrdinalIgnoreCase)) ||
            layerName.Equals(DaggerfallWorldInstall.MapsArchiveName, StringComparison.OrdinalIgnoreCase);
        return inMapsArchive ? entry : null;
    }

    /// <summary>
    ///     The catalog entry a browsed Daggerfall file opens: MAPS.BSA, WOODS.WLD, CLIMATE.PAK or POLITIC.PAK the world map
    ///     (<c>daggerfall/world</c>); one of MAPS.BSA's region entries (<c>MAPNAMES.017</c>, <c>MAPTABLE.017</c>,
    ///     <c>MAPPITEM.017</c>, <c>MAPDITEM.017</c>) its region (<c>daggerfall/region/17</c>); null for any other file. An RDB
    ///     or RMB block opens nothing: one block serves many dungeons or exteriors.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var name = assetPath[(assetPath.LastIndexOfAny(PathSeparators) + 1)..];
        if (WorldFiles.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return DaggerfallWorldIds.World;
        }

        foreach (var prefix in RegionEntryPrefixes)
        {
            if (name.Length == prefix.Length + 3 && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                    out var region) && region < DaggerfallMapsFile.RegionCount)
            {
                return DaggerfallWorldIds.Region(region);
            }
        }

        return null;
    }

    /// <inheritdoc />
    public ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        return Source.LoadCatalogAsync(cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        return Source.LoadMapAsync(entry, cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Source.TryGetTarget(entry.Id, out var target) &&
            target.Document is { Kind: DaggerfallWorldDocumentKind.Exterior })
        {
            var exterior = await Source.LoadExteriorSceneAsync(entry, cancellationToken).ConfigureAwait(false);
            return exterior is null ? null : DaggerfallWorldInspection.ScenePresentation(entry, exterior);
        }

        if (target?.Document is { Kind: DaggerfallWorldDocumentKind.Wilderness })
        {
            var wilderness = await Source.LoadWildernessSceneAsync(entry, cancellationToken).ConfigureAwait(false);
            return wilderness is null ? null : DaggerfallWorldInspection.ScenePresentation(entry, wilderness);
        }

        var scene = await Source.LoadSceneAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null ? null : DaggerfallWorldInspection.ScenePresentation(entry, scene);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>What a Daggerfall world document is.</summary>
internal enum DaggerfallWorldDocumentKind
{
    /// <summary>The Iliac Bay world map (2D only).</summary>
    World,

    /// <summary>One location's dungeon (2D and 3D).</summary>
    Dungeon,

    /// <summary>One location's exterior, its RMB block grid (2D and 3D).</summary>
    Exterior,

    /// <summary>
    ///     One location's wilderness: the 2 x 2 block of map pixels FALL.EXE keeps resident on arrival, the town stamped in
    ///     (2D and 3D).
    /// </summary>
    Wilderness
}

/// <summary>
///     One document the Daggerfall world source builds: the world map, or one location's dungeon, exterior or wilderness.
/// </summary>
/// <param name="Id">The document identity (<see cref="DaggerfallWorldIds" />).</param>
/// <param name="Kind">What it is.</param>
/// <param name="Region">The location's region index, or -1 for the world map.</param>
/// <param name="LocationIndex">The location's index in its region's MAPNAMES table, or -1 for the world map.</param>
/// <param name="Label">The display label.</param>
internal sealed record DaggerfallWorldDocument(
    string Id,
    DaggerfallWorldDocumentKind Kind,
    int Region,
    int LocationIndex,
    string Label)
{
    /// <summary>The world map document.</summary>
    public static DaggerfallWorldDocument World { get; } = new(DaggerfallWorldIds.World,
        DaggerfallWorldDocumentKind.World, -1, -1, "Iliac Bay");

    /// <summary>
    ///     The model key of a dungeon's composed geometry: its document identity (an exterior's scene keys each block by its
    ///     entry name instead, <see cref="DaggerfallWorldIds.BlockModel" />).
    /// </summary>
    public string ModelKey => Id;

    /// <summary>The dungeon document of a location.</summary>
    /// <param name="region">The location's region.</param>
    /// <param name="location">The location, which has a dungeon.</param>
    /// <returns>The document.</returns>
    public static DaggerfallWorldDocument ForDungeon(DaggerfallRegion region, DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(location);
        return new DaggerfallWorldDocument(DaggerfallWorldIds.Dungeon(region.Index, location.Index),
            DaggerfallWorldDocumentKind.Dungeon, region.Index, location.Index, location.Name + " (dungeon)");
    }

    /// <summary>The exterior document of a location.</summary>
    /// <param name="region">The location's region.</param>
    /// <param name="location">The location, whose exterior grid is not empty.</param>
    /// <returns>The document.</returns>
    public static DaggerfallWorldDocument ForExterior(DaggerfallRegion region, DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(location);
        return new DaggerfallWorldDocument(DaggerfallWorldIds.Exterior(region.Index, location.Index),
            DaggerfallWorldDocumentKind.Exterior, region.Index, location.Index, location.Name + " (exterior)");
    }

    /// <summary>The wilderness document of a location.</summary>
    /// <param name="region">The location's region.</param>
    /// <param name="location">The location.</param>
    /// <returns>The document.</returns>
    public static DaggerfallWorldDocument ForWilderness(DaggerfallRegion region, DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(location);
        return new DaggerfallWorldDocument(DaggerfallWorldIds.Wilderness(region.Index, location.Index),
            DaggerfallWorldDocumentKind.Wilderness, region.Index, location.Index, location.Name + " (wilderness)");
    }
}

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity.</param>
/// <param name="Document">The document the entry opens, or null for a listing.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record DaggerfallWorldTarget(string EntryId, DaggerfallWorldDocument? Document,
    string? UnavailableReason);

/// <summary>A built Daggerfall world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Documents">Every document an entry opens, by document identity.</param>
/// <param name="Maps">The install's MAPS.BSA as the catalog read it.</param>
/// <param name="Blocks">BLOCKS.BSA's directory as the catalog read it, or null.</param>
/// <param name="BlocksReason">Why <paramref name="Blocks" /> is null, or null.</param>
internal sealed record DaggerfallWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, DaggerfallWorldTarget> Targets,
    IReadOnlyDictionary<string, DaggerfallWorldDocument> Documents,
    DaggerfallMapsFile Maps,
    DaggerfallRmbBlockDirectory? Blocks = null,
    string? BlocksReason = null)
{
    /// <summary>A location's exterior layout, resolved against <see cref="Blocks" /> (see <see cref="DaggerfallExteriorLayout" />).</summary>
    /// <param name="location">The location.</param>
    /// <returns>The layout.</returns>
    public DaggerfallExteriorLayout Exterior(DaggerfallLocation location)
    {
        return DaggerfallExteriorLayout.Create(location, Blocks, BlocksReason);
    }

    /// <summary>A region of MAPS.BSA.</summary>
    /// <param name="region">The region index.</param>
    /// <returns>The region.</returns>
    public DaggerfallRegion Region(int region)
    {
        return Maps.Regions[region];
    }

    /// <summary>A location of MAPS.BSA.</summary>
    /// <param name="region">The region index.</param>
    /// <param name="index">The location's MAPNAMES index.</param>
    /// <returns>The location, or null when MAPS.BSA holds none there.</returns>
    public DaggerfallLocation? Location(int region, int index)
    {
        return region >= 0 && region < Maps.Regions.Count && index >= 0 &&
               index < Maps.Regions[region].Locations.Count
            ? Maps.Regions[region].Locations[index]
            : null;
    }
}

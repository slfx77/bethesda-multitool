using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     Builds the Daggerfall world catalog from MAPS.BSA (<see cref="DaggerfallMapsFile" />) and BLOCKS.BSA's directory
///     (<see cref="DaggerfallRmbBlockDirectory" />): the Iliac Bay world map, the 62 regions, each region's locations as its
///     children, and each location's exterior, dungeon and wilderness as the location's children.
/// </summary>
/// <remarks>
///     <para>
///         <b>Groups and entries.</b> "World map" holds <c>daggerfall/world</c>, the world map (WOODS.WLD, CLIMATE.PAK and
///         POLITIC.PAK rasters, one marker per location). "Regions" holds the 62 regions in index order (the 17 the archive
///         authors empty included), each opening the world map framed on its locations (the whole map when it has none);
///         each region's locations follow as its children in MAPNAMES order, each opening the world map framed on its map
///         pixel, kind exterior, its detail naming its type and DLOC FormID; every location has its exterior as its first
///         child, and a location with a dungeon (MAPDITEM's record whose exterior id is the location's, the first of a
///         repeated id, as <see cref="DaggerfallMapsFile" /> attaches it) has that dungeon as its next child, kind interior,
///         with both views.
///     </para>
///     <para>
///         <b>Exteriors.</b> The child <c>daggerfall/location/R/I/exterior</c>, label "Exterior", kind exterior, opens the
///         location's RMB block grid in 2D and 3D in its own frame (<see cref="DaggerfallExteriorFrame" />), named and laid
///         out by the rule RE-30 read from FALL.EXE (<see cref="DaggerfallExteriorLayout" />). Its detail opens with the
///         location's name (<see cref="ExteriorDetail" />), as the dungeon's opens with the dungeon's: the catalog search
///         matches an entry's label or detail and keeps a match's children hidden unless they match, so without the name a
///         search for "Daggerfall" finds the city and its dungeon but not its exterior. It is a child, as the dungeon
///         is, rather than a view of the location entry: it is its own document in its own frame (block units from the
///         location's origin), while the location entry keeps opening the world map framed on its pixel, so the two answer
///         where the location is and what it holds separately. The names come from MAPS.BSA alone and each is resolved by
///         a dictionary lookup in BLOCKS.BSA's directory (no block is read for the catalog). An exterior is listed with no
///         view, and its reason, when the record header's grid is empty (the two retail taverns 36:61 and 37:270, whose
///         header width is 0, so FALL.EXE loads no block), when the grid is larger than the 64-slot block tables, when
///         BLOCKS.BSA's directory is not available, or when none of its names resolves; a single unresolved slot (never on
///         retail) is drawn and described as not found when the exterior loads. Retail: 15,251 exteriors, 15,249 with
///         both views, 45,425 of 45,425 slots resolving (receipt <c>exterior_census.json</c>).
///     </para>
///     <para>
///         <b>Availability.</b> Decided from the dungeon record alone, never by reading a block: a dungeon whose record uses
///         no slot is listed with no view (<see cref="DaggerfallDungeonSceneModelProbe.EmptyReason" />), and one whose slot
///         names a block family outside <see cref="DaggerfallDungeonBlockName.Letters" /> is listed with no view (the scene
///         reader refuses such a record). A block that BLOCKS.BSA does not hold surfaces when the dungeon loads: its slot is
///         drawn and described as unresolved, and the scene reader declines a dungeon that places nothing.
///     </para>
///     <para>
///         <b>Wildernesses</b> (owner decision O-W3 S1, 2026-10-27). Every location has, after its exterior and its dungeon,
///         the child <c>daggerfall/location/R/I/wilderness</c>, label "Wilderness", kind wilderness, with both views in its
///         own frame (<see cref="DaggerfallWildernessFrame" />): the 2 x 2 block of map pixels FALL.EXE keeps resident when
///         the player arrives at the location by fast travel, its terrain built as FALL.EXE builds it, the location's
///         plateau flattened and its town stamped in (<see cref="DaggerfallWildernessLevel" />). Its detail opens with the
///         location's name (<see cref="WildernessDetail" />), so a search for the name finds it. Listed with no view, and
///         the reason, when the install holds no WOODS.WLD or no REGFLAT.BIN (checked by name; no raster is read for the
///         catalog). No entry exists for a block that holds no location (opening any world-map pixel needs a Shared
///         change, owner call S3). Retail: 15,251 wildernesses, the catalog 50,048 entries.
///     </para>
///     <para>
///         <b>The 1995 demos</b> (DF95-REGION-TABLES). An install with no MAPS.BSA whose loose region tables read
///         (<see cref="Daggerfall1995RegionTables" />) gets <see cref="BuildDemoRegionTables" />: the world map with no
///         place, its region with no view (its places sit on the map-pixel world the tables were authored on), each
///         exterior as the region's child with no view (no 1995 exterior is drawn), and under the exterior holding it
///         the dungeon with both views, built by the retail dungeon pipeline from the loose RDB files.
///     </para>
/// </remarks>
internal static class DaggerfallWorldCatalogBuilder
{
    /// <summary>The label of the world map group.</summary>
    public const string WorldGroupLabel = "World map";

    /// <summary>The label of the regions group.</summary>
    public const string RegionsGroupLabel = "Regions";

    /// <summary>The world map entry's label.</summary>
    public const string WorldLabel = "Iliac Bay";

    /// <summary>A dungeon entry's label.</summary>
    public const string DungeonLabel = "Dungeon";

    /// <summary>An exterior entry's label.</summary>
    public const string ExteriorLabel = "Exterior";

    /// <summary>A wilderness entry's label.</summary>
    public const string WildernessLabel = "Wilderness";

    /// <summary>Why BLOCKS.BSA's directory is missing when the caller gives no reason.</summary>
    public const string NoBlocksReason = "the install holds no BLOCKS.BSA";

    /// <summary>Block units a dungeon entry's default frame extends beyond its blocks (the CLI plan render's margin).</summary>
    public const double DungeonFramePadding = 128;

    /// <summary>Builds the catalog.</summary>
    /// <param name="maps">The install's MAPS.BSA.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="blocks">BLOCKS.BSA's directory, or null when it is not available.</param>
    /// <param name="blocksReason">Why <paramref name="blocks" /> is null (null says the install holds none).</param>
    /// <param name="cancellationToken">Cancels between regions.</param>
    /// <returns>The catalog and its targets.</returns>
    public static DaggerfallWorldCatalogResult Build(DaggerfallMapsFile maps, long generation,
        DaggerfallRmbBlockDirectory? blocks, string? blocksReason, CancellationToken cancellationToken)
    {
        return Build(maps, generation, blocks, blocksReason, null, cancellationToken);
    }

    /// <summary>Builds the catalog, every wilderness listed with no view when a reason is given.</summary>
    /// <param name="maps">The install's MAPS.BSA.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="blocks">BLOCKS.BSA's directory, or null when it is not available.</param>
    /// <param name="blocksReason">Why <paramref name="blocks" /> is null (null says the install holds none).</param>
    /// <param name="wildernessReason">
    ///     Why the install cannot build a wilderness (it holds no WOODS.WLD or no REGFLAT.BIN), or null.
    /// </param>
    /// <param name="cancellationToken">Cancels between regions.</param>
    /// <returns>The catalog and its targets.</returns>
    public static DaggerfallWorldCatalogResult Build(DaggerfallMapsFile maps, long generation,
        DaggerfallRmbBlockDirectory? blocks, string? blocksReason, string? wildernessReason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(maps);
        var builder = new Builder(generation, blocks, blocks is null ? blocksReason ?? NoBlocksReason : null,
            wildernessReason);
        builder.AddWorld(maps);
        foreach (var region in maps.Regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            builder.AddRegion(region);
        }

        return new DaggerfallWorldCatalogResult(new WorldCatalog(generation, builder.Groups, builder.Entries),
            builder.Targets, builder.Documents, maps, blocks, builder.BlocksReason);
    }

    /// <summary>
    ///     The catalog of an install that ships no MAPS.BSA and whose loose region tables are absent or do not read
    ///     (decision D2 of DF-DEMO-DETECT; a 1995 demo whose tables read takes <see cref="BuildDemoRegionTables" />):
    ///     the world map entry alone, its detail saying why it holds no region and no place; no region, location,
    ///     exterior, dungeon or wilderness entry.
    /// </summary>
    /// <param name="generation">The source generation the entry carries.</param>
    /// <param name="mapsReason">Why there is no place (no MAPS.BSA, and what the install holds instead).</param>
    /// <returns>The catalog and its target, over <see cref="DaggerfallMapsFile.None" />.</returns>
    public static DaggerfallWorldCatalogResult BuildWithoutMaps(long generation, string mapsReason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapsReason);
        var groups = new List<WorldCatalogGroup> { new(DaggerfallWorldIds.WorldGroup, WorldGroupLabel) };
        var world = DaggerfallWorldDocument.World;
        var entry = new WorldEntry(DaggerfallWorldIds.World, WorldLabel, WorldEntryKind.Wilderness,
            DaggerfallWorldIds.WorldGroup, WorldCapabilities.Map2D, generation)
        {
            Detail = "CLIMATE.PAK, POLITIC.PAK: no regions or places, " + mapsReason,
            ContentCount = 0,
            Coordinates = DaggerfallWorldFrame.WorldCoordinates
        };
        var targets = new Dictionary<string, DaggerfallWorldTarget>(StringComparer.Ordinal)
        {
            [entry.Id] = new DaggerfallWorldTarget(entry.Id, world, null)
        };
        var documents = new Dictionary<string, DaggerfallWorldDocument>(StringComparer.Ordinal) { [world.Id] = world };
        return new DaggerfallWorldCatalogResult(new WorldCatalog(generation, groups, [entry]), targets, documents,
            DaggerfallMapsFile.None, null, NoBlocksReason);
    }

    /// <summary>
    ///     The catalog of a 1995 demo whose loose region tables read (DF95-REGION-TABLES; see the type remarks).
    ///     Groups: World map and Regions. Entries in order: the world map (no place on it;
    ///     <paramref name="mapsReason" /> says why); the region, <c>daggerfall/region/R</c>, with no view; each
    ///     exterior in MAPTABLE order,
    ///     <c>daggerfall/location/R/I</c>, labeled by its name or "Location" and its id, kind exterior, the region's
    ///     child, with no view (its RMB blocks do not ship, or BMT does not draw a 1995 exterior), no world-map pixel;
    ///     and under the exterior holding it (<see cref="Daggerfall1995RegionTables.DungeonUnder" />) the dungeon,
    ///     <c>daggerfall/location/R/I/dungeon</c>, with both views unless it uses no block or
    ///     <see cref="DaggerfallDungeonRecord.TryFromDemo1995" /> refuses it. A dungeon naming no exterior is counted
    ///     in the region's detail and not listed. No wilderness: no WOODS.WLD ships.
    /// </summary>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="tables">The region tables.</param>
    /// <param name="mapsReason">Why the world map holds no place (no MAPS.BSA, and the authored world).</param>
    /// <param name="blockShips">Whether the install holds a block of a given name.</param>
    /// <returns>The catalog and its targets, over <see cref="DaggerfallMapsFile.None" />.</returns>
    public static DaggerfallWorldCatalogResult BuildDemoRegionTables(long generation, Daggerfall1995RegionTables tables,
        string mapsReason, Func<string, bool> blockShips)
    {
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapsReason);
        ArgumentNullException.ThrowIfNull(blockShips);
        var culture = CultureInfo.InvariantCulture;
        var region = tables.Config.Region;
        var groups = new List<WorldCatalogGroup>
        {
            new(DaggerfallWorldIds.WorldGroup, WorldGroupLabel),
            new(DaggerfallWorldIds.RegionsGroup, RegionsGroupLabel)
        };
        var entries = new List<WorldEntry>();
        var targets = new Dictionary<string, DaggerfallWorldTarget>(StringComparer.Ordinal);
        var documents = new Dictionary<string, DaggerfallWorldDocument>(StringComparer.Ordinal);
        var world = DaggerfallWorldDocument.World;
        documents.Add(world.Id, world);
        Add(new WorldEntry(DaggerfallWorldIds.World, WorldLabel, WorldEntryKind.Wilderness,
            DaggerfallWorldIds.WorldGroup, WorldCapabilities.Map2D, generation)
        {
            Detail = "CLIMATE.PAK, POLITIC.PAK: no place on this map, " + mapsReason,
            ContentCount = 0,
            Coordinates = DaggerfallWorldFrame.WorldCoordinates
        }, world, null);

        var regionId = DaggerfallWorldIds.Region(region);
        var regionReason = DemoRegionReason(tables);
        Add(new WorldEntry(regionId, string.Create(culture, $"Region {region}"), WorldEntryKind.Zone,
            DaggerfallWorldIds.RegionsGroup, WorldCapabilities.None, generation)
        {
            Detail = DemoRegionDetail(tables),
            ContentCount = tables.Exteriors.Count,
            UnavailableReason = regionReason
        }, null, regionReason);

        foreach (var exterior in tables.Exteriors)
        {
            var locationId = DaggerfallWorldIds.Location(region, exterior.TableIndex);
            var label = DemoLocationLabel(exterior);
            var reason = DemoExteriorReason(exterior, blockShips);
            Add(new WorldEntry(locationId, label, WorldEntryKind.Exterior, DaggerfallWorldIds.RegionsGroup,
                WorldCapabilities.None, generation)
            {
                ParentId = regionId,
                Detail = DemoLocationDetail(region, exterior, label),
                ContentCount = exterior.Header.Width * exterior.Header.Height,
                UnavailableReason = reason
            }, null, reason);
            if (tables.DungeonUnder(exterior.TableIndex) is { } dungeon)
            {
                AddDemoDungeon(region, exterior.TableIndex, locationId, tables, dungeon);
            }
        }

        return new DaggerfallWorldCatalogResult(new WorldCatalog(generation, groups, entries), targets, documents,
            DaggerfallMapsFile.None, null, NoBlocksReason);

        void Add(WorldEntry entry, DaggerfallWorldDocument? document, string? reason)
        {
            entries.Add(entry);
            targets.Add(entry.Id, new DaggerfallWorldTarget(entry.Id, document, reason));
        }

        void AddDemoDungeon(int regionIndex, int tableIndex, string parentId, Daggerfall1995RegionTables source,
            Daggerfall1995Dungeon dungeon)
        {
            var id = DaggerfallWorldIds.Dungeon(regionIndex, tableIndex);
            var detail = DemoDungeonDetail(source, dungeon);
            string? reason = dungeon.Blocks.Count == 0 ? DaggerfallDungeonSceneModelProbe.EmptyReason : null;
            DaggerfallDungeonRecord? record = null;
            if (reason is null && !DaggerfallDungeonRecord.TryFromDemo1995(dungeon, out record, out var refusal))
            {
                reason = refusal + ", so the dungeon scene reader cannot place it";
            }

            if (reason is not null || record is null)
            {
                Add(new WorldEntry(id, DungeonLabel, WorldEntryKind.Interior, DaggerfallWorldIds.RegionsGroup,
                    WorldCapabilities.None, generation)
                {
                    ParentId = parentId,
                    Detail = detail,
                    UnavailableReason = reason
                }, null, reason);
                return;
            }

            var document = new DaggerfallWorldDocument(id, DaggerfallWorldDocumentKind.Dungeon, regionIndex, tableIndex,
                Daggerfall1995RegionTables.DungeonName + " (dungeon)");
            documents.Add(document.Id, document);
            var cells = DaggerfallWorldFrame.BlocksBounds(record.Blocks.Select(static block => ((int)block.X,
                (int)block.Z)));
            MapRectangle? frame = cells is { } box
                ? new MapRectangle(box.X - DungeonFramePadding, box.Y - DungeonFramePadding,
                    box.Width + 2 * DungeonFramePadding, box.Height + 2 * DungeonFramePadding)
                : null;
            Add(new WorldEntry(id, DungeonLabel, WorldEntryKind.Interior, DaggerfallWorldIds.RegionsGroup,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                ParentId = parentId,
                Detail = detail,
                ContentCount = record.Blocks.Count,
                Coordinates = DaggerfallWorldFrame.DungeonCoordinates(document.Id),
                DefaultFrame = frame
            }, document, null);
        }
    }

    /// <summary>
    ///     A 1995 region's no-view reason: its places sit on the map-pixel world the tables were authored on
    ///     (<see cref="Daggerfall1995RegionTables.AuthoredWorld" />), not on the install's world map.
    /// </summary>
    /// <param name="tables">The region tables.</param>
    /// <returns>The reason.</returns>
    public static string DemoRegionReason(Daggerfall1995RegionTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var count = tables.Exteriors.Count;
        var places = count == 1 ? "its 1 location sits" : string.Create(CultureInfo.InvariantCulture,
            $"its {count} locations sit");
        return tables.AuthoredWorld is { } world
            ? string.Create(CultureInfo.InvariantCulture,
                $"{places} on the {world.Width} x {world.Height} map-pixel world the tables were authored on, not on " +
                $"this install's world map")
            : places + " on a world their MAPINDEX keys do not size, not on this install's world map";
    }

    /// <summary>
    ///     A 1995 exterior's no-view reason: none of its RMB blocks ships (one named, or the count, the distinct names
    ///     sorted and four of them shown), or, when one does, that BMT does not draw a 1995 exterior (its layout, block
    ///     (r, c) at X + 4,096 c and Z + 4,096 r, is not built).
    /// </summary>
    /// <param name="exterior">The exterior.</param>
    /// <param name="blockShips">Whether the install holds a block of a given name.</param>
    /// <returns>The reason.</returns>
    public static string DemoExteriorReason(Daggerfall1995Exterior exterior, Func<string, bool> blockShips)
    {
        ArgumentNullException.ThrowIfNull(exterior);
        ArgumentNullException.ThrowIfNull(blockShips);
        var culture = CultureInfo.InvariantCulture;
        var names = exterior.RmbBlocks.Where(static block => block.Name is not null).Select(static block => block.Name!)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        if (names.Any(blockShips))
        {
            return "BMT does not draw a 1995 exterior";
        }

        if (names.Count == 0)
        {
            var first = exterior.RmbBlocks.Select(static block => block.Reason)
                .FirstOrDefault(static why => why is not null);
            return string.Create(culture,
                $"none of its {exterior.RmbBlocks.Count} RMB block slots names a block ({first ?? "an empty grid"})");
        }

        if (exterior.RmbBlocks.Count == 1)
        {
            return "its RMB block " + names[0] + " is not in this install";
        }

        var shown = string.Join(", ", names.Take(4)) + (names.Count > 4 ? ", ..." : string.Empty);
        return string.Create(culture,
            $"none of its {exterior.RmbBlocks.Count} RMB blocks is in this install ({names.Count} distinct: {shown})");
    }

    /// <summary>A 1995 location's label: its stored name, or "Location" and its location id.</summary>
    /// <param name="exterior">The exterior.</param>
    /// <returns>The label.</returns>
    public static string DemoLocationLabel(Daggerfall1995Exterior exterior)
    {
        ArgumentNullException.ThrowIfNull(exterior);
        var name = exterior.Header.Name;
        return name.Length > 0
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"Location {exterior.Header.LocationId}");
    }

    /// <summary>
    ///     A 1995 region's detail: its locations and dungeons, its DREG FormID (a region below 62, as the records hold
    ///     it), and the map mode its Z.CFG sets.
    /// </summary>
    private static string DemoRegionDetail(Daggerfall1995RegionTables tables)
    {
        var culture = CultureInfo.InvariantCulture;
        var region = tables.Config.Region;
        var record = region < DaggerfallMapsFile.RegionCount
            ? ", DREG " + DaggerfallWorldLegend.Hex(DaggerfallWorldLegend.RegionFormId(region))
            : string.Empty;
        var withDungeon = tables.Exteriors.Count(exterior => tables.DungeonUnder(exterior.TableIndex) is not null);
        var mode = tables.Config.MapFile switch
        {
            'd' => string.Create(culture, $"Z.CFG mapfile d: FALL.EXE reads {tables.MapDItemName} only"),
            null => string.Create(culture,
                $"Z.CFG names no mapfile: FALL.EXE reads {tables.MapIndexName}, {tables.MapTableName} and " +
                $"{tables.MapPItemName}"),
            { } other => string.Create(culture, $"Z.CFG mapfile {other}: its mode was not read")
        };
        var orphans = tables.OrphanDungeons().Count;
        var orphanText = orphans == 0
            ? string.Empty
            : string.Create(culture, $"; {orphans} {tables.MapDItemName} dungeon(s) name no location of it");
        return string.Create(culture,
            $"{tables.MapTableName}: {tables.Exteriors.Count} locations, {withDungeon} with a dungeon{record}; " +
            $"{mode}{orphanText}");
    }

    /// <summary>A 1995 location's detail: its label, type, block grid, location id and DLOC FormID.</summary>
    private static string DemoLocationDetail(int region, Daggerfall1995Exterior exterior, string label)
    {
        var culture = CultureInfo.InvariantCulture;
        var record = region < DaggerfallMapsFile.RegionCount
            ? ", DLOC " + DaggerfallWorldLegend.Hex(DaggerfallWorldLegend.FormId(region, exterior.TableIndex))
            : string.Empty;
        return string.Create(culture,
            $"{label}: type {exterior.Table.LocationType}, {exterior.Header.Width} x {exterior.Header.Height} RMB " +
            $"blocks, location id {exterior.Header.LocationId}{record}");
    }

    /// <summary>A 1995 dungeon's detail: FALL.EXE's name, its blocks, its start block and the stored name.</summary>
    private static string DemoDungeonDetail(Daggerfall1995RegionTables tables, Daggerfall1995Dungeon dungeon)
    {
        var culture = CultureInfo.InvariantCulture;
        var start = dungeon.Blocks.Where(static block => block.StartFlag).Select(static block => block.Name.Name)
            .FirstOrDefault(static name => name is not null);
        var startText = start is null ? string.Empty : ", start " + start;
        var stored = dungeon.Header.Name;
        var storedText = stored.Length == 0
            ? tables.MapDItemName + " stores no name"
            : tables.MapDItemName + " stores the name " + stored;
        return string.Create(culture,
            $"{Daggerfall1995RegionTables.DungeonName}: {dungeon.Blocks.Count} RDB blocks{startText}; FALL.EXE names " +
            $"it, {storedText}");
    }

    /// <summary>Why a location's exterior opens nothing, or null when it offers both views (see the type remarks).</summary>
    /// <param name="layout">The location's layout, resolved against BLOCKS.BSA's directory.</param>
    /// <returns>The reason, or null.</returns>
    public static string? ExteriorReason(DaggerfallExteriorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.EmptyReason is { } empty)
        {
            return empty;
        }

        if (layout.ResolvedCount > 0)
        {
            return null;
        }

        var reasons = layout.Slots.Take(4).Select(static slot => (slot.Name ?? "(no name)") + ": " + slot.Reason);
        return string.Create(CultureInfo.InvariantCulture,
            $"none of the {layout.Slots.Count} block name(s) resolves in BLOCKS.BSA ({string.Join("; ", reasons)})");
    }

    /// <summary>
    ///     An exterior entry's detail: the location's name, then its grid, its distinct blocks and the slots that do not
    ///     resolve ("Daggerfall: 8 x 8 RMB blocks, 45 distinct"), so a search for the location's name finds the exterior.
    /// </summary>
    /// <param name="location">The location.</param>
    /// <param name="layout">The location's layout.</param>
    /// <returns>The detail.</returns>
    public static string ExteriorDetail(DaggerfallLocation location, DaggerfallExteriorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.EmptyReason is not null)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{location.Name}: {layout.Width} x {layout.Height} RMB blocks (record header bytes 103 and 104)");
        }

        var missing = layout.Slots.Count - layout.ResolvedCount;
        var unresolved = missing == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $", {missing} not in BLOCKS.BSA");
        return string.Create(CultureInfo.InvariantCulture,
            $"{location.Name}: {layout.Width} x {layout.Height} RMB blocks, {layout.DistinctEntries} distinct{unresolved}");
    }

    /// <summary>
    ///     A wilderness entry's detail: the location's name, then the map pixels of its resident block
    ///     ("Holham: map pixels (126, 184) to (127, 185) as FALL.EXE keeps them on arrival").
    /// </summary>
    /// <param name="location">The location.</param>
    /// <returns>The detail.</returns>
    public static string WildernessDetail(DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        var column = location.MapPixelX & ~1;
        var row = location.MapPixelY & ~1;
        return string.Create(CultureInfo.InvariantCulture,
            $"{location.Name}: map pixels ({column}, {row}) to ({column + 1}, {row + 1}) as FALL.EXE keeps them on arrival");
    }

    /// <summary>
    ///     Why a dungeon record opens nothing, or null when it offers both views (see the type remarks).
    /// </summary>
    /// <param name="dungeon">The dungeon record.</param>
    /// <returns>The reason, or null.</returns>
    public static string? DungeonReason(DaggerfallDungeon dungeon)
    {
        ArgumentNullException.ThrowIfNull(dungeon);
        if (dungeon.Blocks.Count == 0)
        {
            return DaggerfallDungeonSceneModelProbe.EmptyReason;
        }

        for (var slot = 0; slot < dungeon.Blocks.Count; slot++)
        {
            var family = dungeon.Blocks[slot].BlockIndex;
            if (family >= DaggerfallDungeonBlockName.Letters.Length)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"slot {slot} names block family {family}, outside the {DaggerfallDungeonBlockName.Letters.Length} letters {DaggerfallDungeonBlockName.Letters}, so the scene reader refuses the record");
            }
        }

        return null;
    }

    /// <summary>The name of the block a dungeon's start slot uses, or null when no slot carries the start flag.</summary>
    /// <param name="dungeon">The dungeon record.</param>
    /// <returns>The block name, or null.</returns>
    public static string? StartBlockName(DaggerfallDungeon dungeon)
    {
        ArgumentNullException.ThrowIfNull(dungeon);
        foreach (var block in dungeon.Blocks)
        {
            if (block.IsStartingBlock)
            {
                return DaggerfallDungeonBlockName.Resolve(block);
            }
        }

        return null;
    }

    /// <summary>The catalog under construction.</summary>
    private sealed class Builder(long generation, DaggerfallRmbBlockDirectory? blocks, string? blocksReason,
        string? wildernessReason)
    {
        public string? BlocksReason { get; } = blocksReason;

        public List<WorldCatalogGroup> Groups { get; } = [];

        public List<WorldEntry> Entries { get; } = [];

        public Dictionary<string, DaggerfallWorldTarget> Targets { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, DaggerfallWorldDocument> Documents { get; } = new(StringComparer.Ordinal);

        public void AddWorld(DaggerfallMapsFile maps)
        {
            Groups.Add(new WorldCatalogGroup(DaggerfallWorldIds.WorldGroup, WorldGroupLabel));
            Groups.Add(new WorldCatalogGroup(DaggerfallWorldIds.RegionsGroup, RegionsGroupLabel));
            var world = DaggerfallWorldDocument.World;
            Documents.Add(world.Id, world);
            var locations = maps.LocationCount;
            var dungeons = maps.Locations.Count(static location => location.Dungeon is not null);
            Add(new WorldEntry(DaggerfallWorldIds.World, WorldLabel, WorldEntryKind.Wilderness,
                DaggerfallWorldIds.WorldGroup, WorldCapabilities.Map2D, generation)
            {
                Detail = string.Create(CultureInfo.InvariantCulture,
                    $"MAPS.BSA, WOODS.WLD, CLIMATE.PAK, POLITIC.PAK: {maps.Regions.Count} regions, {locations} locations, {dungeons} with a dungeon"),
                ContentCount = locations,
                Coordinates = DaggerfallWorldFrame.WorldCoordinates
            }, world, null);
        }

        public void AddRegion(DaggerfallRegion region)
        {
            var regionId = DaggerfallWorldIds.Region(region.Index);
            var world = DaggerfallWorldDocument.World;
            var dungeons = region.Locations.Count(static location => location.Dungeon is not null);
            var detail = region.Locations.Count == 0
                ? string.Create(CultureInfo.InvariantCulture,
                    $"region {region.Index}, authored empty in MAPS.BSA, DREG {DaggerfallWorldLegend.Hex(DaggerfallWorldLegend.RegionFormId(region.Index))}")
                : string.Create(CultureInfo.InvariantCulture,
                    $"region {region.Index}, {region.Locations.Count} locations, {dungeons} with a dungeon, DREG {DaggerfallWorldLegend.Hex(DaggerfallWorldLegend.RegionFormId(region.Index))}");
            Add(new WorldEntry(regionId, region.Name, WorldEntryKind.Zone, DaggerfallWorldIds.RegionsGroup,
                WorldCapabilities.Map2D, generation)
            {
                Detail = detail,
                ContentCount = region.Locations.Count,
                Coordinates = DaggerfallWorldFrame.WorldCoordinates,
                DefaultFrame = DaggerfallWorldFrame.RegionFrame(region)
            }, world, null);
            foreach (var location in region.Locations)
            {
                AddLocation(region, location, regionId);
            }
        }

        private void AddLocation(DaggerfallRegion region, DaggerfallLocation location, string regionId)
        {
            var locationId = DaggerfallWorldIds.Location(region.Index, location.Index);
            Add(new WorldEntry(locationId, location.Name, WorldEntryKind.Exterior, DaggerfallWorldIds.RegionsGroup,
                WorldCapabilities.Map2D, generation)
            {
                ParentId = regionId,
                Detail = string.Create(CultureInfo.InvariantCulture,
                    $"{DaggerfallWorldLegend.TypeLabel(location.LocationType)}, DLOC {DaggerfallWorldLegend.Hex(DaggerfallWorldLegend.FormId(region.Index, location.Index))}"),
                GridCell = new MapGridCell(location.MapPixelX, location.MapPixelY),
                Coordinates = DaggerfallWorldFrame.WorldCoordinates,
                DefaultFrame = DaggerfallWorldFrame.LocationFrame(location)
            }, DaggerfallWorldDocument.World, null);
            AddExterior(region, location, locationId);
            if (location.Dungeon is { } dungeon)
            {
                AddDungeon(region, location, dungeon, locationId);
            }

            AddWilderness(region, location, locationId);
        }

        private void AddWilderness(DaggerfallRegion region, DaggerfallLocation location, string locationId)
        {
            var document = DaggerfallWorldDocument.ForWilderness(region, location);
            var detail = WildernessDetail(location);
            if (wildernessReason is { } reason)
            {
                Add(new WorldEntry(document.Id, WildernessLabel, WorldEntryKind.Wilderness, DaggerfallWorldIds.RegionsGroup,
                    WorldCapabilities.None, generation)
                {
                    ParentId = locationId,
                    Detail = detail,
                    UnavailableReason = reason
                }, null, reason);
                return;
            }

            Documents.Add(document.Id, document);
            Add(new WorldEntry(document.Id, WildernessLabel, WorldEntryKind.Wilderness, DaggerfallWorldIds.RegionsGroup,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                ParentId = locationId,
                Detail = detail,
                ContentCount = DaggerfallTerrainMaps.Slots,
                Coordinates = DaggerfallWildernessFrame.Coordinates(document.Id),
                DefaultFrame = DaggerfallWildernessFrame.BlockBounds
            }, document, null);
        }

        private void AddExterior(DaggerfallRegion region, DaggerfallLocation location, string locationId)
        {
            var layout = DaggerfallExteriorLayout.Create(location, blocks, BlocksReason);
            var id = DaggerfallWorldIds.Exterior(region.Index, location.Index);
            var detail = ExteriorDetail(location, layout);
            if (ExteriorReason(layout) is { } reason)
            {
                Add(new WorldEntry(id, ExteriorLabel, WorldEntryKind.Exterior, DaggerfallWorldIds.RegionsGroup,
                    WorldCapabilities.None, generation)
                {
                    ParentId = locationId,
                    Detail = detail,
                    UnavailableReason = reason
                }, null, reason);
                return;
            }

            var document = DaggerfallWorldDocument.ForExterior(region, location);
            Documents.Add(document.Id, document);
            Add(new WorldEntry(id, ExteriorLabel, WorldEntryKind.Exterior, DaggerfallWorldIds.RegionsGroup,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                ParentId = locationId,
                Detail = detail,
                ContentCount = layout.Slots.Count,
                Coordinates = DaggerfallExteriorFrame.Coordinates(document.Id),
                DefaultFrame = DaggerfallExteriorMapBuilder.DefaultFrame(layout)
            }, document, null);
        }

        private void AddDungeon(DaggerfallRegion region, DaggerfallLocation location, DaggerfallDungeon dungeon,
            string locationId)
        {
            var document = DaggerfallWorldDocument.ForDungeon(region, location);
            var detail = DungeonDetail(location, dungeon);
            if (DungeonReason(dungeon) is { } reason)
            {
                Add(new WorldEntry(document.Id, DungeonLabel, WorldEntryKind.Interior, DaggerfallWorldIds.RegionsGroup,
                    WorldCapabilities.None, generation)
                {
                    ParentId = locationId,
                    Detail = detail,
                    UnavailableReason = reason
                }, null, reason);
                return;
            }

            Documents.Add(document.Id, document);
            var blocks = DaggerfallWorldFrame.BlocksBounds(dungeon.Blocks.Select(static block => ((int)block.X,
                (int)block.Z)));
            MapRectangle? frame = blocks is { } box
                ? new MapRectangle(box.X - DungeonFramePadding, box.Y - DungeonFramePadding,
                    box.Width + 2 * DungeonFramePadding, box.Height + 2 * DungeonFramePadding)
                : null;
            Add(new WorldEntry(document.Id, DungeonLabel, WorldEntryKind.Interior, DaggerfallWorldIds.RegionsGroup,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                ParentId = locationId,
                Detail = detail,
                ContentCount = dungeon.Blocks.Count,
                Coordinates = DaggerfallWorldFrame.DungeonCoordinates(document.Id),
                DefaultFrame = frame
            }, document, null);
        }

        /// <summary>The dungeon's own name, its type, its block count and its start block.</summary>
        private static string DungeonDetail(DaggerfallLocation location, DaggerfallDungeon dungeon)
        {
            var name = dungeon.Name.Length > 0 ? dungeon.Name : location.Name;
            var start = StartBlockName(dungeon) is { } block ? ", start " + block : string.Empty;
            return string.Create(CultureInfo.InvariantCulture,
                $"{name}: {DaggerfallWorldLegend.DungeonTypeLabel(location.DungeonType)}, {dungeon.Blocks.Count} RDB blocks{start}");
        }

        private void Add(WorldEntry entry, DaggerfallWorldDocument? document, string? reason)
        {
            Entries.Add(entry);
            Targets.Add(entry.Id, new DaggerfallWorldTarget(entry.Id, document, reason));
        }
    }
}

using System.Globalization;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity.</param>
/// <param name="Map">The map the entry opens, or null for a map that does not read.</param>
/// <param name="Elevation">The elevation it opens, or -1.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record FalloutWorldTarget(
    string EntryId,
    FalloutWorldMapSummary? Map,
    int Elevation,
    string? UnavailableReason);

/// <summary>A built Fallout world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Maps">Every map, in natural stem order.</param>
/// <param name="Table">The game's map table.</param>
internal sealed record FalloutWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, FalloutWorldTarget> Targets,
    IReadOnlyList<FalloutWorldMapSummary> Maps,
    FalloutWorldMapTable Table);

/// <summary>
///     Builds the Fallout 1 or Fallout 2 world catalog: every map the install resolves, grouped by the area the game's map
///     table gives it, each map's stored elevations as its children.
/// </summary>
/// <remarks>
///     <para>
///         <b>Groups.</b> One root group per area <see cref="FalloutWorldMapTable" /> names (Fallout 1: the <c>MAP.MSG</c>
///         automap name, such as Necropolis; Fallout 2: the <c>CITY.TXT</c> area whose entrances name the map, such as
///         Arroyo), ordered by the lowest map index each holds, so the groups follow the game's own table; then "Other maps"
///         for the maps the table does not place in an area (Fallout 1: the six it does not name and HUBMIS1, which it names
///         without an automap name; Fallout 2: the nine MAPS.TXT does not name). Within a group, maps follow the table's
///         index, the unindexed ones natural stem order.
///     </para>
///     <para>
///         <b>Map entries.</b> Identity <c>fallout/map/STEM</c>; label Fallout 2's <c>lookup_name</c>, else the header's
///         name without its extension; kind Other (no interior or exterior flag is read); Map2D only (both games are
///         two-dimensional). The entry opens the default elevation (<see cref="FalloutWorldMapSummary.DefaultElevation" />);
///         a map storing more than one elevation lists each as a child (kind Level, "Elevation N" and the elevation's
///         automap name; detail "floor tiles N, roof tiles N" and whether the header starts the player there), which is the
///         elevation picker, and counts them (<c>ContentCount</c>). The detail names the file, the layer it comes from, its
///         index in the table, any further areas naming it, its elevations and the one it opens. A map that does not read
///         is listed with no view and the reader's reason.
///     </para>
///     <para>
///         <b>Framing.</b> An entry frames its elevation's tiles (<see cref="FalloutWorldFrame.TileExtent" />) widened by
///         <see cref="FrameMargin" />; an elevation with no tile frames the document's bounds.
///     </para>
/// </remarks>
internal static class FalloutWorldCatalogBuilder
{
    /// <summary>The label of the group of maps no area holds.</summary>
    public const string OtherGroupLabel = "Other maps";

    /// <summary>Pixels added around a tile extent when an entry opens: half a tile's width.</summary>
    public const double FrameMargin = 40;

    /// <summary>Builds the catalog.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between maps.</param>
    /// <returns>The catalog and its targets.</returns>
    /// <exception cref="InvalidDataException">The install resolves no map.</exception>
    public static FalloutWorldCatalogResult Build(FalloutWorldInstall install, long generation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var table = FalloutWorldMapTable.Read(install.Game, install.Read);
        var files = install.ListMaps(cancellationToken);
        if (files.Count == 0)
        {
            throw new InvalidDataException("The " + install.Game + " install at " + install.Root +
                                           " resolves no MAPS\\*.MAP file through its archives or loose data.");
        }

        var maps = new List<FalloutWorldMapSummary>(files.Count);
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            maps.Add(FalloutWorldMapSummary.Read(file, install.Read(file.Path), table.Find(file.Stem)));
        }

        var grouped = maps.GroupBy(static map => map.Name?.Area is { } area ? FalloutWorldIds.AreaGroup(area) : null)
            .Select(static group => (Id: group.Key, Maps: group.OrderBy(static map => map.Name?.Index ?? int.MaxValue)
                .ThenBy(static map => map.File.Stem, NaturalStringComparer.OrdinalIgnoreCase).ToList()))
            .OrderBy(static group => group.Id is null ? 1 : 0)
            .ThenBy(static group => group.Maps[0].Name?.Index ?? int.MaxValue)
            .ToList();

        var groups = new List<WorldCatalogGroup>(grouped.Count);
        var entries = new List<WorldEntry>(maps.Count * 2);
        var targets = new Dictionary<string, FalloutWorldTarget>(StringComparer.Ordinal);
        foreach (var (id, members) in grouped)
        {
            var groupId = id ?? FalloutWorldIds.OtherGroup;
            var label = id is not null && members[0].Name?.Area is { } area ? area : OtherGroupLabel;
            groups.Add(new WorldCatalogGroup(groupId, label));
            foreach (var map in members)
            {
                AddMap(map, groupId, table, generation, entries, targets);
            }
        }

        return new FalloutWorldCatalogResult(new WorldCatalog(generation, groups, entries), targets,
            maps.AsReadOnly(), table);
    }

    /// <summary>The detail text of a map (see the type remarks).</summary>
    /// <param name="map">The map.</param>
    /// <param name="table">The game's map table.</param>
    /// <returns>The detail.</returns>
    public static string Detail(FalloutWorldMapSummary map, FalloutWorldMapTable table)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(table);
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>(6) { EnginePath.FileName(map.File.Path), map.File.Source };
        if (map.Name is { } name)
        {
            parts.Add(string.Create(culture, $"map {name.Index} in {table.Source}"));
            if (name.Areas.Count > 1)
            {
                parts.Add("also named by " + string.Join(", ", name.Areas.Skip(1)));
            }
        }

        if (map.IsReadable)
        {
            parts.Add("elevations " + string.Join(", ",
                map.Elevations.Select(static elevation => elevation.Index.ToString(CultureInfo.InvariantCulture))));
            parts.Add(string.Create(culture, $"opens elevation {map.DefaultElevation}"));
        }

        return string.Join(", ", parts);
    }

    /// <summary>The label of an elevation entry: "Elevation N", and the automap name when MAP.MSG gives one.</summary>
    /// <param name="map">The map.</param>
    /// <param name="elevation">The elevation number.</param>
    /// <returns>The label.</returns>
    public static string ElevationLabel(FalloutWorldMapSummary map, int elevation)
    {
        ArgumentNullException.ThrowIfNull(map);
        var label = string.Create(CultureInfo.InvariantCulture, $"Elevation {elevation}");
        return map.Name?.ElevationName(elevation) is { } name ? label + ": " + name : label;
    }

    /// <summary>The rectangle an elevation's entry frames on open, or null for one with no tile.</summary>
    /// <param name="elevation">The elevation's summary.</param>
    /// <returns>The rectangle, or null.</returns>
    public static MapRectangle? Frame(FalloutWorldElevationSummary? elevation)
    {
        if (elevation?.TileExtent is not { } extent)
        {
            return null;
        }

        return new MapRectangle(extent.X - FrameMargin, extent.Y - FrameMargin, extent.Width + 2 * FrameMargin,
            extent.Height + 2 * FrameMargin);
    }

    private static void AddMap(FalloutWorldMapSummary map, string groupId, FalloutWorldMapTable table,
        long generation, List<WorldEntry> entries, Dictionary<string, FalloutWorldTarget> targets)
    {
        var entryId = FalloutWorldIds.Map(map.File.Stem);
        if (!map.IsReadable)
        {
            entries.Add(new WorldEntry(entryId, map.Label, WorldEntryKind.Other, groupId, WorldCapabilities.None,
                generation)
            {
                Detail = Detail(map, table),
                UnavailableReason = map.Refusal
            });
            targets.Add(entryId, new FalloutWorldTarget(entryId, null, -1, map.Refusal));
            return;
        }

        var coordinates = FalloutWorldFrame.Coordinates(map.File.Stem);
        entries.Add(new WorldEntry(entryId, map.Label, WorldEntryKind.Other, groupId, WorldCapabilities.Map2D,
            generation)
        {
            Detail = Detail(map, table),
            ContentCount = map.Elevations.Count > 1 ? map.Elevations.Count : null,
            Coordinates = coordinates,
            DefaultFrame = Frame(map.Elevation(map.DefaultElevation))
        });
        targets.Add(entryId, new FalloutWorldTarget(entryId, map, map.DefaultElevation, null));
        if (map.Elevations.Count < 2)
        {
            return;
        }

        foreach (var elevation in map.Elevations)
        {
            var childId = FalloutWorldIds.Elevation(map.File.Stem, elevation.Index);
            var detail = string.Create(CultureInfo.InvariantCulture,
                $"floor tiles {elevation.FloorTiles}, roof tiles {elevation.RoofTiles}");
            if (map.PlayerElevation == (uint)elevation.Index)
            {
                detail += ", the player starts here";
            }

            entries.Add(new WorldEntry(childId, ElevationLabel(map, elevation.Index), WorldEntryKind.Level, groupId,
                WorldCapabilities.Map2D, generation)
            {
                ParentId = entryId,
                Detail = detail,
                Coordinates = coordinates,
                DefaultFrame = Frame(elevation)
            });
            targets.Add(childId, new FalloutWorldTarget(childId, map, elevation.Index, null));
        }
    }
}

using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>A built Arena world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Documents">Every document an entry opens, by document identity.</param>
/// <param name="Maps">Every map file, in name order, as the catalog summarized it.</param>
/// <param name="Chunks">The wilderness chunk files listed.</param>
/// <param name="DoorCensus">Per city with a wilderness, its wilderness dungeon doors (empty without the generator).</param>
/// <param name="WindowCensus">Per city with a wilderness, its listed wilderness windows (empty without the generator).</param>
internal sealed record ArenaWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, ArenaWorldTarget> Targets,
    IReadOnlyDictionary<string, ArenaWorldDocument> Documents,
    IReadOnlyList<ArenaWorldMifSummary> Maps,
    IReadOnlyList<ArenaDataFile> Chunks,
    IReadOnlyList<ArenaWorldDoorCensus> DoorCensus,
    IReadOnlyList<ArenaWorldWindowCensus> WindowCensus);

/// <summary>
///     Builds the Arena world catalog: the map files by family (<see cref="ArenaWorldFamilies" />), each map's levels as
///     children when it has several, the wilderness chunks, and a "World map" group with one subgroup per CITYDATA province.
/// </summary>
/// <remarks>
///     <para>
///         Map files: every <c>.MIF</c> and <c>.RMD</c> the library lists (loose files shadowing GLOBAL.BSA entries, the game's
///         precedence; <see cref="ArenaLevelLibrary.ListFiles" />). A map is summarized by the scene reader's structure walk
///         (<see cref="ArenaWorldMifSummary" />), which decodes no plane; one the walk refuses is listed with no view and the
///         walk's reason as its detail. A map's entry opens its starting level (clamped), an interior when that level names
///         its own .INF and an exterior otherwise (WILD.MIF and the chunks are wilderness); a map with several levels lists
///         each level as a child.
///     </para>
///     <para>
///         World map: per province, in CITYDATA slot order, every named city (locals 0 to 31; the Imperial City alone in its
///         province) with its wilderness window as a child (not for the Imperial City, whose generation builds no wilderness
///         grid), the two named main-quest dungeons linked to the numeric map the generator names for them
///         (<see cref="ArenaWorldGenerator.DungeonMifName" />, opening that map's starting level, with its levels as children),
///         and the fourteen random dungeons (locals 34 to 47), each generated as the game generates it
///         (<see cref="ArenaRandomDungeonGenerator" />) and opening its level 0, with its levels as children when it has
///         several, the form a multi-level map takes. A random dungeon needs only CITYDATA.00 and RANDOM1.MIF (the loose
///         file, else the GLOBAL.BSA entry, as the game opens it), not the executable; without either it is listed with no
///         view and the reason. Without a generator (no measured
///         ACD.EXE or A.EXE) the cities and main-quest dungeons are still listed from CITYDATA.00, each with no view and the
///         generator's own refusal as its reason.
///     </para>
///     <para>
///         Wilderness windows: the player walks a 64 x 64 chunk grid, and the game holds the 2 x 2 chunk window around the
///         player (217B:0434). Each city's wilderness entry opens the window at (31, 31), the one the game opens outside the
///         city, which holds only the city's four quarters; its first children are the windows holding the city's
///         <see cref="ArenaWildernessWindowPlanner.NearestTaverns" /> nearest taverns,
///         <see cref="ArenaWildernessWindowPlanner.NearestTemples" /> nearest temples and
///         <see cref="ListedWildernessDungeons" /> nearest dungeon doors, one entry per distinct window
///         (<see cref="ArenaWildernessWindowPlanner" />, <see cref="ArenaWorldWildernessWindows" />), each labeled with the
///         tavern and temple names and the dungeon doors it shows and opening that window, generated as the game generates
///         it only when opened. Retail: 1,886 windows around the 256 cities (5 to 8 each, within 8 chunks of the city, no
///         edge window), chosen from 297,678 taverns, 255,358 temples and 56,241 dungeon doors; each city's numbers are its
///         <see cref="ArenaWorldWindowCensus" />.
///     </para>
///     <para>
///         Wilderness dungeons: a city's wilderness grid holds 173 to 254 dungeon doors (56,241 around the 256 cities), far
///         too many to list. Each city's wilderness entry states its census (<see cref="ArenaWorldDoorCensus" />: the doors,
///         and the edge doors entered with a window corner of -1) and lists, as its children after the windows, the
///         dungeons behind the <see cref="ListedWildernessDungeons" /> doors nearest the city (by the distance from the
///         door's voxel to the center of the city's four quarters, ties broken by grid row, column and voxel) and behind
///         every other door a listed window shows (<see cref="ArenaWildernessWindowPlanner.ListedDungeonDoors" />), nearest
///         first, each opening its dungeon's level 0 with its levels as children. A map marker cannot open a document, so
///         this is how a window's dungeon door reaches its dungeon: the door's marker names the dungeon, and its entry sits
///         beside the window (1,059 retail doors: the 1,024 nearest four and 35 more). An edge door is 31 chunks out, never
///         among them, and is reported in the census only.
///     </para>
/// </remarks>
internal static class ArenaWorldCatalogBuilder
{
    /// <summary>What a wilderness entry opens.</summary>
    public const string WildernessDetail =
        "the 2 x 2 chunk window at (31, 31), the one the game opens when the player walks out of the city (217B:0122)";

    /// <summary>The wilderness dungeon doors listed per city, the nearest (see the type remarks).</summary>
    public const int ListedWildernessDungeons = ArenaWildernessWindowPlanner.NearestDungeonDoors;

    /// <summary>Builds the catalog.</summary>
    /// <param name="library">The install's files.</param>
    /// <param name="world">The generator, or null when it is unavailable.</param>
    /// <param name="worldReason">Why the generator is unavailable, when it is.</param>
    /// <param name="cityData">CITYDATA.00 for the locations when the generator is unavailable, or null.</param>
    /// <param name="randomDungeonReason">
    ///     Why random dungeons cannot be generated (no readable RANDOM1.MIF, loose or in GLOBAL.BSA,
    ///     <see cref="ArenaRandomDungeonChunks.TryRead" />), or null when they can.
    /// </param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between files.</param>
    /// <returns>The catalog and its targets.</returns>
    public static ArenaWorldCatalogResult Build(ArenaLevelLibrary library, ArenaWorldGenerator? world,
        string? worldReason, ArenaCityDataFile? cityData, string? randomDungeonReason, long generation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);
        var buildings = world is null
            ? null
            : new ArenaWildernessBuildingFinder(world.Cities, name => library.ReadFile(name, out _), library.ResolveInf);
        var builder = new Builder(generation, buildings);
        var maps = ReadMaps(library, cancellationToken);
        var chunks = library.ListFiles(".RMD");
        builder.AddMapFiles(maps, chunks);
        var locations = world?.Cities.CityData ?? cityData;
        if (locations is not null)
        {
            var mapsByName = new Dictionary<string, ArenaWorldMifSummary>(StringComparer.OrdinalIgnoreCase);
            foreach (var map in maps)
            {
                mapsByName.TryAdd(map.FileName, map);
            }

            builder.AddWorld(locations, world, worldReason ?? "the city generator is unavailable", randomDungeonReason,
                mapsByName, cancellationToken);
        }

        return new ArenaWorldCatalogResult(new WorldCatalog(generation, builder.Groups, builder.Entries),
            builder.Targets, builder.Documents, maps, chunks, builder.DoorCensus, builder.WindowCensus);
    }

    /// <summary>Summarizes every map file, in the library's name order.</summary>
    private static List<ArenaWorldMifSummary> ReadMaps(ArenaLevelLibrary library, CancellationToken cancellationToken)
    {
        var maps = new List<ArenaWorldMifSummary>();
        foreach (var file in library.ListFiles(".MIF"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[]? bytes;
            string? reason = null;
            try
            {
                bytes = library.ReadFile(file.Name, out _);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                bytes = null;
                reason = "the file could not be read: " + error.Message;
            }

            maps.Add(ArenaWorldMifSummary.Read(file.Name, file.Residency, bytes, reason));
        }

        return maps;
    }

    /// <summary>The catalog under construction.</summary>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="buildings">The wilderness tavern and temple finder, or null without the generator.</param>
    private sealed class Builder(long generation, ArenaWildernessBuildingFinder? buildings)
    {
        private readonly HashSet<string> _groupIds = new(StringComparer.Ordinal);

        public List<WorldCatalogGroup> Groups { get; } = [];

        public List<WorldEntry> Entries { get; } = [];

        public Dictionary<string, ArenaWorldTarget> Targets { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, ArenaWorldDocument> Documents { get; } = new(StringComparer.Ordinal);

        public List<ArenaWorldDoorCensus> DoorCensus { get; } = [];

        public List<ArenaWorldWindowCensus> WindowCensus { get; } = [];

        /// <summary>The map-file groups and their entries.</summary>
        public void AddMapFiles(IReadOnlyList<ArenaWorldMifSummary> maps, IReadOnlyList<ArenaDataFile> chunks)
        {
            var byGroup = new Dictionary<string, List<ArenaWorldMifSummary>>(StringComparer.Ordinal);
            foreach (var map in maps)
            {
                var groupId = ArenaWorldFamilies.GroupOf(map.FileName);
                if (!byGroup.TryGetValue(groupId, out var list))
                {
                    list = [];
                    byGroup.Add(groupId, list);
                }

                list.Add(map);
            }

            var used = new HashSet<string>(byGroup.Keys, StringComparer.Ordinal);
            if (chunks.Count > 0)
            {
                used.Add(ArenaWorldFamilies.WildernessGroup);
            }

            var definitions = ArenaWorldFamilies.MapGroups.ToDictionary(static group => group.Id, StringComparer.Ordinal);
            var needed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in used)
            {
                // A group needs every ancestor; stop at the root or at a group already marked.
                string? current = id;
                while (current is not null && needed.Add(current))
                {
                    current = definitions.TryGetValue(current, out var definition) ? definition.ParentId : null;
                }
            }

            foreach (var definition in ArenaWorldFamilies.MapGroups)
            {
                if (needed.Contains(definition.Id))
                {
                    AddGroup(new WorldCatalogGroup(definition.Id, definition.Label, definition.ParentId));
                }
            }

            foreach (var definition in ArenaWorldFamilies.MapGroups)
            {
                if (byGroup.TryGetValue(definition.Id, out var list))
                {
                    foreach (var map in list.OrderBy(static map => Path.GetFileNameWithoutExtension(map.FileName),
                                 NaturalStringComparer.OrdinalIgnoreCase))
                    {
                        AddMap(definition.Id, map);
                    }
                }

                if (string.Equals(definition.Id, ArenaWorldFamilies.WildernessGroup, StringComparison.Ordinal))
                {
                    foreach (var chunk in chunks.OrderBy(static chunk => Path.GetFileNameWithoutExtension(chunk.Name),
                                 NaturalStringComparer.OrdinalIgnoreCase))
                    {
                        AddChunk(chunk);
                    }
                }
            }
        }

        /// <summary>The World map group: one subgroup per province with its locations.</summary>
        public void AddWorld(ArenaCityDataFile cityData, ArenaWorldGenerator? world, string worldReason,
            string? randomDungeonReason, IReadOnlyDictionary<string, ArenaWorldMifSummary> mapsByName,
            CancellationToken cancellationToken)
        {
            var rootAdded = false;
            foreach (var province in cityData.Provinces)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var groupId = ArenaWorldIds.ProvinceGroup(province.Index);
                var imperial = province.Index == ArenaCityTemplate.ImperialProvince;
                var groupAdded = false;
                foreach (var slot in province.Locations)
                {
                    var isCity = slot.Kind is ArenaLocationKind.CityState or ArenaLocationKind.Town
                        or ArenaLocationKind.Village;
                    var isMainQuest = slot.Kind is ArenaLocationKind.StaffDungeon or ArenaLocationKind.StaffMapDungeon;
                    var listed = imperial
                        ? slot.Slot == 0 && slot.IsNamed
                        : slot.Kind == ArenaLocationKind.RandomDungeon || ((isCity || isMainQuest) && slot.IsNamed);
                    if (!listed)
                    {
                        continue;
                    }

                    if (!rootAdded)
                    {
                        AddGroup(new WorldCatalogGroup(ArenaWorldIds.WorldGroup, "World map"));
                        rootAdded = true;
                    }

                    if (!groupAdded)
                    {
                        var label = string.IsNullOrWhiteSpace(province.Name)
                            ? string.Create(CultureInfo.InvariantCulture, $"Province {province.Index}")
                            : province.Name;
                        AddGroup(new WorldCatalogGroup(groupId, label, ArenaWorldIds.WorldGroup));
                        groupAdded = true;
                    }

                    if (isCity)
                    {
                        AddCity(groupId, province.Index, slot, imperial, world, worldReason, randomDungeonReason);
                    }
                    else if (isMainQuest)
                    {
                        AddMainQuestDungeon(groupId, province.Index, slot, world, worldReason, mapsByName);
                    }
                    else
                    {
                        AddRandomDungeon(groupId, province.Index, slot, randomDungeonReason);
                    }
                }
            }
        }

        private void AddMap(string groupId, ArenaWorldMifSummary map)
        {
            var entryId = ArenaWorldIds.Mif(map.FileName);
            var stem = Path.GetFileNameWithoutExtension(map.FileName).ToUpperInvariant();
            if (!map.IsReadable)
            {
                var reason = map.Refusal ?? "the map holds no level";
                AddEntry(new WorldEntry(entryId, stem, WorldEntryKind.Other, groupId, WorldCapabilities.None, generation)
                {
                    Detail = map.FileName, UnavailableReason = reason
                }, null, reason);
                return;
            }

            var documents = Levels(map);
            var preview = documents[map.PreviewLevel];
            var kind = WorldEntryKind.Exterior;
            if (string.Equals(groupId, ArenaWorldFamilies.WildernessGroup, StringComparison.Ordinal))
            {
                kind = WorldEntryKind.Wilderness;
            }
            else if (map.Levels[map.PreviewLevel].IsInterior)
            {
                kind = WorldEntryKind.Interior;
            }
            var info = map.Levels[map.PreviewLevel].Info;
            var detail = map.FileName.ToUpperInvariant() + " (" + Residency(map.Residency) + ")";
            AddEntry(new WorldEntry(entryId, ArenaWorldLabels.WithLevels(stem, map.Levels.Count), kind, groupId,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                Detail = string.IsNullOrWhiteSpace(info) ? detail : detail + ", " + info,
                Coordinates = ArenaWorldFrame.Coordinates(preview.Id)
            }, preview, null);
            if (map.Levels.Count > 1)
            {
                foreach (var level in map.Levels)
                {
                    var document = documents[level.Index];
                    AddLevel(document.Id, entryId, groupId, level, document);
                }
            }
        }

        private void AddChunk(ArenaDataFile chunk)
        {
            var document = ArenaWorldDocument.ForRmd(chunk.Name);
            Documents[document.Id] = document;
            AddEntry(new WorldEntry(document.Id, document.Label, WorldEntryKind.Wilderness,
                ArenaWorldFamilies.WildernessGroup, WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                Detail = chunk.Name.ToUpperInvariant() + " (" + Residency(chunk.Residency) + ")",
                Coordinates = ArenaWorldFrame.Coordinates(document.Id)
            }, document, null);
        }

        private void AddCity(string groupId, int province, ArenaLocation slot, bool imperial, ArenaWorldGenerator? world,
            string worldReason, string? randomDungeonReason)
        {
            var entryId = ArenaWorldIds.Location(province, slot.Slot);
            var detail = KindLabel(slot.Kind) + (imperial ? " (the Imperial City)" : string.Empty);
            if (world is null)
            {
                var reason = "the city generator is unavailable: " + worldReason;
                AddEntry(new WorldEntry(entryId, slot.Name, WorldEntryKind.Exterior, groupId, WorldCapabilities.None,
                    generation)
                {
                    Detail = detail, UnavailableReason = reason
                }, null, reason);
                return;
            }

            var city = ArenaWorldDocument.ForCity(province, slot.Slot, slot.Name);
            Documents[city.Id] = city;
            AddEntry(new WorldEntry(entryId, slot.Name, WorldEntryKind.Exterior, groupId,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                Detail = detail,
                Coordinates = ArenaWorldFrame.Coordinates(city.Id)
            }, city, null);
            if (imperial)
            {
                return;
            }

            var wilderness = ArenaWorldDocument.ForWilderness(province, slot.Slot, slot.Name + " wilderness");
            Documents[wilderness.Id] = wilderness;
            var wildernessId = ArenaWorldIds.LocationWilderness(province, slot.Slot);
            var doors = FindDoors(world, province, slot.Slot, out var doorsReason);
            var found = FindBuildings(buildings, province, slot.Slot, out var buildingsReason);
            var sites = new List<ArenaWildernessSite>();
            if (found is not null)
            {
                sites.AddRange(found.Sites);
            }

            if (doors is not null)
            {
                sites.AddRange(doors.Doors.Select(ArenaWildernessSite.FromDungeonDoor));
            }

            var grid = found?.Grid;
            if (grid is null && doors is not null)
            {
                grid = ArenaWildernessGrid.Generate(doors.Record.WildernessSeed, world.Tables.WildernessLists);
            }

            List<ArenaWildernessWindowPick> windows = grid is null ? [] : ArenaWildernessWindowPlanner.Plan(grid, sites);
            var listed = ArenaWildernessWindowPlanner.ListedDungeonDoors(sites, windows, ListedWildernessDungeons);
            DoorCensus.Add(new ArenaWorldDoorCensus(province, slot.Slot, doors?.Doors.Count ?? 0, doors?.EdgeDoors ?? 0,
                listed.Count, doorsReason));
            WindowCensus.Add(new ArenaWorldWindowCensus(province, slot.Slot,
                found?.Sites.Count(static site => site.Kind == ArenaWildernessSiteKind.Tavern) ?? 0,
                found?.Sites.Count(static site => site.Kind == ArenaWildernessSiteKind.Temple) ?? 0, windows.Count,
                windows.Count(static window => window.IsEdge),
                windows.Count(static window => window.UndefinedReason is not null), buildingsReason));
            AddEntry(new WorldEntry(wildernessId, wilderness.Label, WorldEntryKind.Wilderness, groupId,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                ParentId = entryId,
                Detail = WildernessDetail + "; " + DoorsText(doors, doorsReason, listed.Count) + "; " +
                         WindowsText(found, buildingsReason, windows.Count),
                Coordinates = ArenaWorldFrame.Coordinates(wilderness.Id)
            }, wilderness, null);
            var owner = new ArenaWorldWindowCity(province, slot.Slot, slot.Name, groupId, wildernessId, generation);
            foreach (var window in ArenaWorldWildernessWindows.Entries(owner, windows, world.Tables.NamePools, Register))
            {
                AddEntry(window.Entry, window.Document, window.Entry.UnavailableReason);
            }

            if (doors is null)
            {
                return;
            }

            foreach (var door in listed)
            {
                AddWildernessDungeon(groupId, province, slot, wildernessId, doors, door.ToDungeonDoor(),
                    randomDungeonReason);
            }
        }

        /// <summary>The wilderness entry's dungeon door census: the doors, the edge doors and the doors listed.</summary>
        private static string DoorsText(ArenaWildernessDungeonDoors? doors, string? reason, int listed)
        {
            return doors is null
                ? "its wilderness dungeon doors could not be found: " + reason
                : string.Create(CultureInfo.InvariantCulture,
                    $"{doors.Doors.Count} wilderness dungeon doors in its grid, {doors.EdgeDoors} of them on the west or " +
                    $"north edge, entered with a window corner of -1 (the game's arithmetic; whether a player reaches " +
                    $"them is not established); {listed} listed, the {ListedWildernessDungeons} nearest the city and " +
                    $"every other one a listed window shows");
        }

        /// <summary>The wilderness entry's window census: the taverns and temples found and the windows listed.</summary>
        private static string WindowsText(ArenaWildernessBuildingSites? found, string? reason, int windows)
        {
            var sites = found is null
                ? "its wilderness taverns and temples could not be found: " + reason
                : string.Create(CultureInfo.InvariantCulture,
                    $"{found.Sites.Count} wilderness tavern and temple doors in its grid");
            return sites + string.Create(CultureInfo.InvariantCulture,
                $"; {windows} other windows listed, those holding the {ArenaWildernessWindowPlanner.NearestTaverns} " +
                $"nearest taverns, the {ArenaWildernessWindowPlanner.NearestTemples} nearest temples and the " +
                $"{ListedWildernessDungeons} nearest dungeon doors, each generated only when opened");
        }

        /// <summary>A city's wilderness dungeon doors, or null with the reason when they cannot be found.</summary>
        private static ArenaWildernessDungeonDoors? FindDoors(ArenaWorldGenerator world, int province, int local,
            out string? reason)
        {
            try
            {
                var doors = world.WildernessDungeons.Find(province, local);
                reason = null;
                return doors;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                reason = error.Message;
                return null;
            }
        }

        /// <summary>A city's wilderness taverns and temples, or null with the reason when they cannot be found.</summary>
        private static ArenaWildernessBuildingSites? FindBuildings(ArenaWildernessBuildingFinder? finder, int province,
            int local, out string? reason)
        {
            if (finder is null)
            {
                reason = "the city generator is unavailable";
                return null;
            }

            try
            {
                var found = finder.Find(province, local);
                reason = null;
                return found;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                reason = error.Message;
                return null;
            }
        }

        /// <summary>
        ///     A named random dungeon (locals 34 to 47), labeled by its place among the province's fourteen
        ///     (<see cref="ArenaWorldLabels.RandomDungeon" />): its entry opens level 0, its levels are children.
        /// </summary>
        private void AddRandomDungeon(string groupId, int province, ArenaLocation slot, string? unavailable)
        {
            var entryId = ArenaWorldIds.Location(province, slot.Slot);
            var label = ArenaWorldLabels.RandomDungeon(slot.Slot);
            var layout = ArenaRandomDungeonGenerator.Layout(ArenaDungeonSeed.Seed(slot.X, slot.Y, province),
                ArenaRandomDungeonKind.Named);
            var detail = "Random dungeon, " + DungeonDetail(layout);
            if (unavailable is not null)
            {
                AddEntry(new WorldEntry(entryId, label, WorldEntryKind.Interior, groupId, WorldCapabilities.None,
                    generation)
                {
                    Detail = detail, UnavailableReason = unavailable
                }, null, unavailable);
                return;
            }

            var stem = string.Create(CultureInfo.InvariantCulture, $"Random dungeon {province}:{slot.Slot}");
            var documents = new ArenaWorldDocument[layout.LevelCount];
            for (var level = 0; level < documents.Length; level++)
            {
                documents[level] = Register(ArenaWorldDocument.ForRandomDungeon(province, slot.Slot, level,
                    DungeonLabel(stem, layout, level)));
            }

            AddDungeon(DungeonRoot(entryId, label, groupId, null, detail, documents), documents,
                level => ArenaWorldIds.LocationLevel(province, slot.Slot, level));
        }

        /// <summary>The dungeon behind one wilderness door, a child of its city's wilderness entry.</summary>
        private void AddWildernessDungeon(string groupId, int province, ArenaLocation city, string wildernessId,
            ArenaWildernessDungeonDoors doors, ArenaWildernessDungeonDoor door, string? unavailable)
        {
            var entryId = ArenaWorldIds.LocationWildernessDungeon(province, city.Slot, door.ChunkX, door.ChunkY);
            var label = string.Create(CultureInfo.InvariantCulture,
                $"Wilderness dungeon (chunk {door.ChunkX}, {door.ChunkY})");
            var layout = ArenaRandomDungeonGenerator.Layout(door.Seed(doors.CityWord), ArenaRandomDungeonKind.Wilderness);
            var detail = string.Create(CultureInfo.InvariantCulture,
                             $"door at voxel ({door.LocalX}, {door.LocalY}) of grid chunk ({door.ChunkX}, {door.ChunkY}), " +
                             $"WILD block {door.Block}, entered from window ({door.WindowX}, {door.WindowY}); ") +
                         DungeonDetail(layout);
            if (unavailable is not null)
            {
                AddEntry(new WorldEntry(entryId, label, WorldEntryKind.Interior, groupId, WorldCapabilities.None,
                    generation)
                {
                    ParentId = wildernessId, Detail = detail, UnavailableReason = unavailable
                }, null, unavailable);
                return;
            }

            var stem = string.Create(CultureInfo.InvariantCulture,
                $"{city.Name} wilderness dungeon {door.WindowX},{door.WindowY}");
            var documents = new ArenaWorldDocument[layout.LevelCount];
            for (var level = 0; level < documents.Length; level++)
            {
                documents[level] = Register(ArenaWorldDocument.ForWildernessDungeon(province, city.Slot, door.WindowX,
                    door.WindowY, level, DungeonLabel(stem, layout, level)));
            }

            AddDungeon(DungeonRoot(entryId, label, groupId, wildernessId, detail, documents), documents,
                level => ArenaWorldIds.LocationWildernessDungeonLevel(province, city.Slot, door.ChunkX, door.ChunkY,
                    level));
        }

        /// <summary>A generated dungeon's entry: it opens level 0, and its label counts several levels.</summary>
        private WorldEntry DungeonRoot(string id, string label, string groupId, string? parentId, string detail,
            ArenaWorldDocument[] documents)
        {
            return new WorldEntry(id, ArenaWorldLabels.WithLevels(label, documents.Length), WorldEntryKind.Interior,
                groupId, WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                ParentId = parentId,
                Detail = detail,
                Coordinates = ArenaWorldFrame.Coordinates(documents[0].Id)
            };
        }

        /// <summary>A generated dungeon's entry, opening level 0, and its levels as children when it has several.</summary>
        private void AddDungeon(WorldEntry root, ArenaWorldDocument[] documents, Func<int, string> levelEntryId)
        {
            AddEntry(root, documents[0], null);
            if (documents.Length == 1)
            {
                return;
            }

            for (var level = 0; level < documents.Length; level++)
            {
                var document = documents[level];
                AddEntry(new WorldEntry(levelEntryId(level),
                    string.Create(CultureInfo.InvariantCulture, $"Level {level}"), WorldEntryKind.Level, root.GroupId,
                    WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
                {
                    ParentId = root.Id,
                    Detail = document.Label + ", " + ArenaRandomDungeonGenerator.InfName,
                    Coordinates = ArenaWorldFrame.Coordinates(document.Id)
                }, document, null);
            }
        }

        /// <summary>A generated document, registered once (two doors entered from one window open one dungeon).</summary>
        private ArenaWorldDocument Register(ArenaWorldDocument document)
        {
            if (Documents.TryGetValue(document.Id, out var existing))
            {
                return existing;
            }

            Documents.Add(document.Id, document);
            return document;
        }

        /// <summary>A generated level's label: the dungeon's, with <c>Lnn</c> when it has several levels.</summary>
        private static string DungeonLabel(string stem, ArenaRandomDungeonLayout layout, int level)
        {
            return layout.LevelCount == 1
                ? stem
                : stem + " L" + level.ToString("D2", CultureInfo.InvariantCulture);
        }

        /// <summary>A generated dungeon's seed, levels and size.</summary>
        private static string DungeonDetail(ArenaRandomDungeonLayout layout)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"seed 0x{layout.Seed:X8}, {layout.LevelCount} level(s) of {layout.Width} x {layout.Depth} voxels from " +
                $"{ArenaRandomDungeonChunks.FileName} chunks, textured through {ArenaRandomDungeonGenerator.InfName}");
        }

        private void AddMainQuestDungeon(string groupId, int province, ArenaLocation slot, ArenaWorldGenerator? world,
            string worldReason, IReadOnlyDictionary<string, ArenaWorldMifSummary> mapsByName)
        {
            var entryId = ArenaWorldIds.Location(province, slot.Slot);
            var kindLabel = KindLabel(slot.Kind);
            string? reason = null;
            ArenaWorldMifSummary? map = null;
            if (world is null)
            {
                reason = "the city generator, which names the dungeon's map, is unavailable: " + worldReason;
            }
            else
            {
                var mifName = world.DungeonMifName(new ArenaWorldLocation(province, slot.Slot, slot.Name, slot.Kind));
                if (!mapsByName.TryGetValue(mifName, out map))
                {
                    reason = "the game opens " + mifName.ToUpperInvariant() + ", which the install does not hold";
                }
                else if (!map.IsReadable)
                {
                    reason = map.FileName.ToUpperInvariant() + ": " + (map.Refusal ?? "the map holds no level");
                }
            }

            if (reason is not null || map is null)
            {
                reason ??= "no map is linked";
                AddEntry(new WorldEntry(entryId, slot.Name, WorldEntryKind.Interior, groupId, WorldCapabilities.None,
                    generation)
                {
                    Detail = kindLabel, UnavailableReason = reason
                }, null, reason);
                return;
            }

            var documents = Levels(map);
            var preview = documents[map.PreviewLevel];
            AddEntry(new WorldEntry(entryId, ArenaWorldLabels.WithLevels(slot.Name, map.Levels.Count),
                WorldEntryKind.Interior, groupId, WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                Detail = kindLabel + ", " + map.FileName.ToUpperInvariant(),
                Coordinates = ArenaWorldFrame.Coordinates(preview.Id)
            }, preview, null);
            if (map.Levels.Count > 1)
            {
                foreach (var level in map.Levels)
                {
                    AddLevel(ArenaWorldIds.LocationLevel(province, slot.Slot, level.Index), entryId, groupId, level,
                        documents[level.Index]);
                }
            }
        }

        /// <summary>
        ///     The documents of a readable map's levels, each registered once and labeled as the scene readers label it.
        /// </summary>
        private ArenaWorldDocument[] Levels(ArenaWorldMifSummary map)
        {
            var stem = Path.GetFileNameWithoutExtension(map.FileName).ToUpperInvariant();
            var documents = new ArenaWorldDocument[map.Levels.Count];
            foreach (var level in map.Levels)
            {
                var id = ArenaWorldIds.MifLevel(map.FileName, level.Index);
                if (!Documents.TryGetValue(id, out var document))
                {
                    var label = map.Levels.Count == 1
                        ? stem
                        : string.Create(CultureInfo.InvariantCulture, $"{stem}_L{level.Index:D2}");
                    document = ArenaWorldDocument.ForMifLevel(map.FileName, level.Index, label);
                    Documents.Add(id, document);
                }

                documents[level.Index] = document;
            }

            return documents;
        }

        private void AddLevel(string entryId, string parentId, string groupId, ArenaWorldMifLevelSummary level,
            ArenaWorldDocument document)
        {
            var label = string.IsNullOrWhiteSpace(level.Name)
                ? string.Create(CultureInfo.InvariantCulture, $"Level {level.Index}")
                : level.Name.Trim();
            AddEntry(new WorldEntry(entryId, label, WorldEntryKind.Level, groupId,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                ParentId = parentId,
                Detail = document.Label + (string.IsNullOrWhiteSpace(level.Info) ? string.Empty : ", " + level.Info),
                Coordinates = ArenaWorldFrame.Coordinates(document.Id)
            }, document, null);
        }

        private void AddGroup(WorldCatalogGroup group)
        {
            if (_groupIds.Add(group.Id))
            {
                Groups.Add(group);
            }
        }

        private void AddEntry(WorldEntry entry, ArenaWorldDocument? document, string? reason)
        {
            Entries.Add(entry);
            Targets.Add(entry.Id, new ArenaWorldTarget(entry.Id, document, reason));
        }

        /// <summary>The display label of a residency.</summary>
        private static string Residency(ArenaDataFileResidency residency)
        {
            return residency switch
            {
                ArenaDataFileResidency.Loose => "loose",
                ArenaDataFileResidency.Archive => ArenaLevelLibrary.GlobalArchiveName,
                _ => "loose, shadowing " + ArenaLevelLibrary.GlobalArchiveName
            };
        }

        /// <summary>The display label of a location kind.</summary>
        private static string KindLabel(ArenaLocationKind kind)
        {
            return kind switch
            {
                ArenaLocationKind.CityState => "City-state",
                ArenaLocationKind.Town => "Town",
                ArenaLocationKind.Village => "Village",
                ArenaLocationKind.StaffDungeon => "Main quest dungeon (staff piece)",
                ArenaLocationKind.StaffMapDungeon => "Main quest dungeon (map to the staff piece)",
                _ => "Random dungeon"
            };
        }
    }
}

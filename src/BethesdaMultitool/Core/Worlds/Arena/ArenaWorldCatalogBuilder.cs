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
internal sealed record ArenaWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, ArenaWorldTarget> Targets,
    IReadOnlyDictionary<string, ArenaWorldDocument> Documents,
    IReadOnlyList<ArenaWorldMifSummary> Maps,
    IReadOnlyList<ArenaDataFile> Chunks);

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
///         and the fourteen random-dungeon slots (locals 34 to 47) listed with no view and the reason. Without a generator
///         (no measured ACD.EXE or A.EXE) the locations are still listed from CITYDATA.00, each with no view and the
///         generator's own refusal as its reason.
///     </para>
/// </remarks>
internal static class ArenaWorldCatalogBuilder
{
    /// <summary>Why a random dungeon slot opens nothing.</summary>
    public const string RandomDungeonReason =
        "a random dungeon: the game names it and builds it during play, and random dungeon generation is not " +
        "implemented, so no map is linked";

    /// <summary>What a wilderness entry opens.</summary>
    public const string WildernessDetail =
        "the 2 x 2 chunk window at (31, 31), the one the game opens when the player walks out of the city (217B:0122)";

    /// <summary>Builds the catalog.</summary>
    /// <param name="library">The install's files.</param>
    /// <param name="world">The generator, or null when it is unavailable.</param>
    /// <param name="worldReason">Why the generator is unavailable, when it is.</param>
    /// <param name="cityData">CITYDATA.00 for the locations when the generator is unavailable, or null.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between files.</param>
    /// <returns>The catalog and its targets.</returns>
    public static ArenaWorldCatalogResult Build(ArenaLevelLibrary library, ArenaWorldGenerator? world,
        string? worldReason, ArenaCityDataFile? cityData, long generation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);
        var builder = new Builder(generation);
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

            builder.AddWorld(locations, world, worldReason ?? "the city generator is unavailable", mapsByName,
                cancellationToken);
        }

        return new ArenaWorldCatalogResult(new WorldCatalog(generation, builder.Groups, builder.Entries),
            builder.Targets, builder.Documents, maps, chunks);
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
    private sealed class Builder(long generation)
    {
        private readonly HashSet<string> _groupIds = new(StringComparer.Ordinal);

        public List<WorldCatalogGroup> Groups { get; } = [];

        public List<WorldEntry> Entries { get; } = [];

        public Dictionary<string, ArenaWorldTarget> Targets { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, ArenaWorldDocument> Documents { get; } = new(StringComparer.Ordinal);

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
            IReadOnlyDictionary<string, ArenaWorldMifSummary> mapsByName, CancellationToken cancellationToken)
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
                        AddCity(groupId, province.Index, slot, imperial, world is null ? worldReason : null);
                    }
                    else if (isMainQuest)
                    {
                        AddMainQuestDungeon(groupId, province.Index, slot, world, worldReason, mapsByName);
                    }
                    else
                    {
                        AddEntry(new WorldEntry(ArenaWorldIds.Location(province.Index, slot.Slot),
                                string.Create(CultureInfo.InvariantCulture, $"Random dungeon (slot {slot.Slot})"),
                                WorldEntryKind.Interior, groupId, WorldCapabilities.None, generation)
                            {
                                UnavailableReason = RandomDungeonReason
                            },
                            null, RandomDungeonReason);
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
            AddEntry(new WorldEntry(entryId, stem, kind, groupId, WorldCapabilities.Map2D | WorldCapabilities.Scene3D,
                generation)
            {
                Detail = string.IsNullOrWhiteSpace(info) ? detail : detail + ", " + info,
                ContentCount = map.Levels.Count > 1 ? map.Levels.Count : null,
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

        private void AddCity(string groupId, int province, ArenaLocation slot, bool imperial, string? unavailable)
        {
            var entryId = ArenaWorldIds.Location(province, slot.Slot);
            var detail = KindLabel(slot.Kind) + (imperial ? " (the Imperial City)" : string.Empty);
            if (unavailable is not null)
            {
                var reason = "the city generator is unavailable: " + unavailable;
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
            AddEntry(new WorldEntry(ArenaWorldIds.LocationWilderness(province, slot.Slot), wilderness.Label,
                WorldEntryKind.Wilderness, groupId, WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                ParentId = entryId,
                Detail = WildernessDetail,
                Coordinates = ArenaWorldFrame.Coordinates(wilderness.Id)
            }, wilderness, null);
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
            AddEntry(new WorldEntry(entryId, slot.Name, WorldEntryKind.Interior, groupId,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
            {
                Detail = kindLabel + ", " + map.FileName.ToUpperInvariant(),
                ContentCount = map.Levels.Count > 1 ? map.Levels.Count : null,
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

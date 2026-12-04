using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     Builds the Redguard world catalog: one entry per <c>maps\*.RGM</c>, and per WORLD.INI world either a child of the
///     map it names (when several worlds name one map) or a listing that opens nothing (when its map is missing).
/// </summary>
/// <remarks>
///     <para>
///         <b>Maps.</b> Identity is the upper-case stem (<see cref="RedguardWorldIds" />). Order: the maps WORLD.INI
///         registers, by their first world's index (so the game's <c>start_world</c>, world 0 on retail, opens first), then
///         the maps no world registers, by name. A map's entry opens it under its first registering world, the world the
///         scene reader's companion plan takes; its detail names the file, the worlds that register it (or that none
///         does), the plan's terrain and the map's RMAP FormID (<see cref="RedguardMapRecordSource.MapFormId" />, the record
///         Explore's records list shows). A map whose plan places a terrain the install holds is an exterior, any other an
///         interior; a map <see cref="RedguardRgmFile" /> refuses is listed with no view and the refusal; a map the scene
///         reader would place nothing for (or too much) offers its 2D view only and says why in its detail.
///     </para>
///     <para>
///         <b>Worlds.</b> A map that several worlds register (retail: ISLAND by 1, 27 and 28, the day, night and sunset
///         worlds; BRENNANS by 29 and 99) lists each world as a child entry opening the map under that world: its own
///         palette for the 2D surface, its own MPSL light list, and WORLD.INI's start marker when it is the start world. A
///         map one world registers names it in its detail instead. A world whose <c>world_map</c> names a file the install
///         lacks, or which declares none, is listed after the maps with no view and the reason (none on retail). Each world
///         names its RWLD FormID, the record Explore's records list shows.
///     </para>
/// </remarks>
internal static class RedguardWorldCatalogBuilder
{
    /// <summary>The label of the one root group.</summary>
    public const string MapsGroupLabel = "Maps";

    /// <summary>Builds the catalog.</summary>
    /// <param name="install">The install.</param>
    /// <param name="registry">The install's WORLD.INI.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between maps.</param>
    /// <returns>The catalog and its targets.</returns>
    public static RedguardWorldCatalogResult Build(RedguardWorldInstall install, RedguardWorldRegistry registry,
        long generation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(registry);
        var registrations = new Dictionary<string, List<RedguardWorld>>(StringComparer.Ordinal);
        foreach (var world in registry.Worlds)
        {
            if (MapStem(world) is { } stem)
            {
                if (!registrations.TryGetValue(stem, out var list))
                {
                    list = [];
                    registrations.Add(stem, list);
                }

                list.Add(world);
            }
        }

        var maps = new Dictionary<string, RedguardWorldMapSummary>(StringComparer.Ordinal);
        foreach (var file in install.ListMaps())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var worlds = registrations.TryGetValue(file.Stem, out var named) ? named : [];
            maps.Add(file.Stem, RedguardWorldMapSummary.Read(install, file, registry, worlds, cancellationToken));
        }

        var builder = new Builder(generation, registry);
        builder.AddGroup();
        foreach (var map in maps.Values
                     .Where(map => registrations.ContainsKey(map.Stem))
                     .OrderBy(map => registrations[map.Stem][0].Index))
        {
            builder.AddMap(map);
        }

        foreach (var map in maps.Values
                     .Where(map => !registrations.ContainsKey(map.Stem))
                     .OrderBy(static map => map.Stem, NaturalStringComparer.OrdinalIgnoreCase))
        {
            builder.AddMap(map);
        }

        foreach (var world in registry.Worlds)
        {
            if (MapStem(world) is not { } stem || !maps.ContainsKey(stem))
            {
                builder.AddOrphan(world);
            }
        }

        return new RedguardWorldCatalogResult(new WorldCatalog(generation, builder.Groups, builder.Entries),
            builder.Targets, builder.Documents, maps, registry);
    }

    /// <summary>The upper-case stem of the map a world names, or null when it names none or names no <c>.RGM</c>.</summary>
    /// <param name="world">The world.</param>
    /// <returns>The stem, or null.</returns>
    public static string? MapStem(RedguardWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.MapPath is not { } path)
        {
            return null;
        }

        var name = RedguardWorldInstall.Basename(path);
        return name.Length > RedguardWorldInstall.MapExtension.Length &&
               Path.GetExtension(name).Equals(RedguardWorldInstall.MapExtension, StringComparison.OrdinalIgnoreCase)
            ? RedguardWorldIds.Stem(name)
            : null;
    }

    /// <summary>The catalog under construction.</summary>
    private sealed class Builder(long generation, RedguardWorldRegistry registry)
    {
        public List<WorldCatalogGroup> Groups { get; } = [];

        public List<WorldEntry> Entries { get; } = [];

        public Dictionary<string, RedguardWorldTarget> Targets { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, RedguardWorldDocument> Documents { get; } = new(StringComparer.Ordinal);

        public void AddGroup()
        {
            Groups.Add(new WorldCatalogGroup(RedguardWorldIds.MapsGroup, MapsGroupLabel));
        }

        public void AddMap(RedguardWorldMapSummary map)
        {
            var entryId = RedguardWorldIds.Map(map.Stem);
            if (!map.IsReadable)
            {
                var reason = map.Refusal ?? "the map does not read";
                Add(new WorldEntry(entryId, map.Stem, WorldEntryKind.Other, RedguardWorldIds.MapsGroup,
                    WorldCapabilities.None, generation)
                {
                    Detail = MapPath(map), UnavailableReason = reason
                }, null, reason);
                return;
            }

            var document = RedguardWorldDocument.ForMap(map);
            Documents.TryAdd(document.Id, document);
            var capabilities = WorldCapabilities.Map2D |
                               (map.HasScene ? WorldCapabilities.Scene3D : WorldCapabilities.None);
            var kind = map.HasTerrain ? WorldEntryKind.Exterior : WorldEntryKind.Interior;
            var coordinates = RedguardWorldFrame.Coordinates(map.Stem);
            Add(new WorldEntry(entryId, map.Stem, kind, RedguardWorldIds.MapsGroup, capabilities, generation)
            {
                Detail = MapDetail(map),
                ContentCount = map.Placements,
                Coordinates = coordinates,
                DefaultFrame = map.Content
            }, document, null);
            if (map.Registrations.Count < 2)
            {
                return;
            }

            foreach (var world in map.Registrations)
            {
                var child = RedguardWorldDocument.ForWorld(map, world.Index);
                Documents.TryAdd(child.Id, child);
                Add(new WorldEntry(RedguardWorldIds.World(world.Index), WorldLabel(world.Index), kind,
                    RedguardWorldIds.MapsGroup, capabilities, generation)
                {
                    ParentId = entryId,
                    Detail = WorldDetail(world, map),
                    ContentCount = map.Placements,
                    Coordinates = coordinates,
                    DefaultFrame = map.Content
                }, child, null);
            }
        }

        /// <summary>Why a WORLD.INI world opens nothing: it declares no map, names a non-RGM file, or one not installed.</summary>
        private static string OrphanReason(RedguardWorld world)
        {
            if (world.MapPath is not { } path)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"WORLD.INI world {world.Index} declares no map (world_map)");
            }

            return MapStem(world) is null
                ? string.Create(CultureInfo.InvariantCulture,
                    $"WORLD.INI world {world.Index} names {path}, which is not an RGM map")
                : string.Create(CultureInfo.InvariantCulture,
                    $"WORLD.INI world {world.Index} names {path}, which the install does not hold");
        }

        public void AddOrphan(RedguardWorld world)
        {
            var reason = OrphanReason(world);
            Add(new WorldEntry(RedguardWorldIds.World(world.Index), WorldLabel(world.Index), WorldEntryKind.Other,
                RedguardWorldIds.MapsGroup, WorldCapabilities.None, generation)
            {
                Detail = WorldRecord(world.Index), UnavailableReason = reason
            }, null, reason);
        }

        private void Add(WorldEntry entry, RedguardWorldDocument? document, string? reason)
        {
            Entries.Add(entry);
            Targets.Add(entry.Id, new RedguardWorldTarget(entry.Id, document, reason));
        }

        private static string MapPath(RedguardWorldMapSummary map)
        {
            return RedguardWorldInstall.MapsDirectoryName + "\\" + map.File.FileName;
        }

        /// <summary>The map's file, its registrations, its terrain, its RMAP FormID and, when 2D only, why.</summary>
        private string MapDetail(RedguardWorldMapSummary map)
        {
            var parts = new List<string>(5) { MapPath(map) };
            if (map.Registrations.Count == 0)
            {
                parts.Add(registry.Reason is null
                    ? "unregistered (no WORLD.INI world names it)"
                    : "unregistered (" + registry.Reason + ")");
            }
            else if (map.Registrations.Count == 1)
            {
                var index = map.Registrations[0].Index;
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"world {index} ({WorldRecord(index)})"));
            }
            else
            {
                parts.Add("worlds " + string.Join(", ",
                    map.Registrations.Select(static world => world.Index.ToString(CultureInfo.InvariantCulture))));
            }

            if (map.TerrainPath is { } terrain)
            {
                parts.Add("terrain " + Path.GetFileName(terrain));
            }

            if (map.FxArtDirectory is not null)
            {
                parts.Add("3dfx FXART/" + map.Plan.ArchiveName);
            }
            parts.Add(string.Create(CultureInfo.InvariantCulture,
                $"{RedguardMapRecordSource.MapRecordType} 0x{RedguardMapRecordSource.MapFormId(map.Stem):X8}"));
            if (map.SceneReason is { } reason)
            {
                parts.Add("no 3D: " + reason);
            }

            return string.Join(", ", parts);
        }

        /// <summary>A world's palette, sky and track, its RWLD FormID and, off the plan world, the 3D palette caveat.</summary>
        private static string WorldDetail(RedguardWorld world, RedguardWorldMapSummary map)
        {
            var parts = new List<string>(5);
            if (world.PalettePath is { } palette)
            {
                parts.Add("palette " + RedguardWorldInstall.Basename(palette));
            }

            if (world.SkyPath is { } sky)
            {
                parts.Add("sky " + RedguardWorldInstall.Basename(sky));
            }

            if (world.RedbookTrack is { } track)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"Redbook track {track}"));
            }

            parts.Add(WorldRecord(world.Index));
            var drawn = map.Plan.PaletteCandidates.Count > 0 ? map.Plan.PaletteCandidates[0] : null;
            if (map.FxArtDirectory is null && world.Index != map.PlanWorld && drawn is not null && (world.PalettePath is not { } own ||
                    !RedguardWorldInstall.Basename(own).Equals(drawn, StringComparison.OrdinalIgnoreCase)))
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture,
                    $"3D drawn through world {map.PlanWorld}'s {drawn} (the scene reader takes a map's first registration)"));
            }

            return string.Join(", ", parts);
        }

        private static string WorldLabel(int index)
        {
            return string.Create(CultureInfo.InvariantCulture, $"World {index}");
        }

        /// <summary>The world's RWLD record FormID, when its index fits the classic FormID scheme.</summary>
        private static string WorldRecord(int index)
        {
            return index is >= 0 and <= (int)ClassicFormIdScheme.MaxIndex
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{RedguardRecordSource.WorldRecordType} 0x{ClassicFormIdScheme.Compose(RedguardRecordSource.WorldDomain, (uint)index):X8}")
                : RedguardRecordSource.WorldRecordType + " none (index outside the FormID scheme)";
        }
    }
}

using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity, also the zone's frame and model identity.</param>
/// <param name="Zone">The zone the entry opens, or null.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record OblivionPspWorldTarget(string EntryId, OblivionPspWorldZone? Zone, string? UnavailableReason);

/// <summary>One <c>ZoneTrigger</c> of the pack and where it lands.</summary>
/// <param name="FromKey">The key of the zone holding the trigger.</param>
/// <param name="EntityOrdinal">The trigger entity's ordinal in that zone's entry.</param>
/// <param name="TargetZone">The zone name the trigger gives, or null.</param>
/// <param name="Entrance">The entrance tag the trigger gives, or null.</param>
/// <param name="ResolvedKey">The key of the zone entry the name matches (ignoring case), or null.</param>
/// <param name="ExactCase">Whether the name matches the entry name exactly, case included.</param>
/// <param name="EntranceFound">Whether the target zone holds a <c>CPlayerSpawner</c> named by the tag.</param>
internal sealed record OblivionPspWorldLink(
    string FromKey,
    int EntityOrdinal,
    string? TargetZone,
    string? Entrance,
    string? ResolvedKey,
    bool ExactCase,
    bool EntranceFound);

/// <summary>A built Oblivion PSP world catalog with what each entry opens and the pack-wide joins.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Zones">Every zone, by key.</param>
/// <param name="Links">Every <c>ZoneTrigger</c> of every zone, in zone and stored order.</param>
/// <param name="RasterOwners">
///     For every raster name, the entry names of the zones whose own dictionaries hold it; names compare as the game
///     compares them (<see cref="OblivionPspTextureNameComparer" />).
/// </param>
/// <param name="Persistent">
///     The pack's persistent dictionaries (<see cref="OblivionPspPersistentDictionaries" />), read once before the zones:
///     the tail of every zone's texture chain, or why there is none.
/// </param>
internal sealed record OblivionPspWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, OblivionPspWorldTarget> Targets,
    IReadOnlyDictionary<string, OblivionPspWorldZone> Zones,
    IReadOnlyList<OblivionPspWorldLink> Links,
    IReadOnlyDictionary<string, IReadOnlyList<string>> RasterOwners,
    OblivionPspPersistentDictionaries Persistent)
{
    /// <summary>The other zone entries whose own dictionaries hold a raster name, in ordinal order.</summary>
    /// <param name="name">The raster name.</param>
    /// <param name="exceptEntry">The asking zone's entry name, left out.</param>
    /// <returns>The entry names, possibly empty.</returns>
    public IReadOnlyList<string> Elsewhere(string name, string exceptEntry)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(exceptEntry);
        return RasterOwners.TryGetValue(name, out var owners)
            ? owners.Where(owner => !string.Equals(owner, exceptEntry, StringComparison.Ordinal)).ToArray()
            : [];
    }

    /// <summary>The link a trigger entity of a zone forms, or null.</summary>
    /// <param name="zoneKey">The zone's key.</param>
    /// <param name="entityOrdinal">The trigger's entity ordinal.</param>
    /// <returns>The link, or null.</returns>
    public OblivionPspWorldLink? LinkOf(string zoneKey, int entityOrdinal)
    {
        return Links.FirstOrDefault(link =>
            link.EntityOrdinal == entityOrdinal && string.Equals(link.FromKey, zoneKey, StringComparison.Ordinal));
    }

    /// <summary>The links that land on an entrance of a zone.</summary>
    /// <param name="zoneKey">The zone's key.</param>
    /// <param name="entrance">The entrance tag.</param>
    /// <returns>The links, in zone and stored order.</returns>
    public IEnumerable<OblivionPspWorldLink> LinksInto(string zoneKey, string entrance)
    {
        return Links.Where(link => link.EntranceFound &&
                                   string.Equals(link.ResolvedKey, zoneKey, StringComparison.Ordinal) &&
                                   string.Equals(link.Entrance, entrance, StringComparison.Ordinal));
    }
}

/// <summary>
///     Builds the Oblivion PSP world catalog of one install: every pack entry whose class registry declares a <c>CZone</c>
///     is a zone (2, 61, 71, 72, 72 and 3 in the six dated builds: 281), grouped under the build by the area its world's
///     authoring path names.
/// </summary>
/// <remarks>
///     <para>
///         <b>Reading.</b> Each pack entry's opening chunk is read first; only an entry whose registry declares a
///         <c>CZone</c> is read whole (<see cref="OblivionPspWorldZone.Read" />), one at a time, so the catalog holds one
///         entry's bytes at once (the largest retail zone entry is about 6 MB).
///     </para>
///     <para>
///         <b>Persistent streams.</b> Before the zones, the pack's persistent streams are read once
///         (<see cref="OblivionPspPersistentDictionaries.Read" />) when the table recognizes the pack by its directory
///         (<see cref="OblivionPspPersistentStreamTable" />, every corpus pack: 2006-6-9 about 1.3 MB more read,
///         2006-11-21 6.5 MB, 2007-1-11, 2007-1-31 and 2007-2-1 11.2 MB each, 2007-4-27 8.1 MB, one entry at a time); their
///         dictionaries are kept for the source's life (0.6 MB, 1.9 MB, 3.2 MB each and 3.0 MB) as the tail of every zone's
///         texture chain (<see cref="OblivionPspTextureChain" />). A pack outside the table reads none.
///     </para>
///     <para>
///         <b>Entries.</b> Identity <c>oblivion-psp/zone/NAME</c> (<see cref="OblivionPspWorldIds" />), label the entry name,
///         kind Zone, group the area (<c>oblivion-psp.area/AREA</c>, nested under the build group labeled by the install's
///         directory name). The detail names the pack entry, the render world's sectors, triangles, vertices and kind, where
///         the collision comes from, how the textures resolve (the entry's own, the persistent streams by the stream that
///         binds them, the loose dictionary, and the rest: in a complete chain "in no live dictionary", untextured as the
///         game draws them, else "unresolved"), the exits and the entrances, the <c>CZone</c>'s own zone name when it
///         differs, and the entry's <c>OPAK</c> record (the FormID Explore's records list shows,
///         <see cref="OblivionPspRecordSource" />). A zone that does not read opens nothing and says why.
///     </para>
///     <para>
///         <b>Joins.</b> Each <c>ZoneTrigger</c>'s zone name is matched to a zone entry ignoring case (2007-1-31: 127 exact,
///         5 by case, 1 naming nothing) and its entrance tag to a <c>CPlayerSpawner</c> name there (126 of 133); every
///         raster name is indexed by the zones whose own dictionaries hold it, so a name the chain leaves unbound can say
///         which zones hold it without being taken from there. Only zone entries are indexed: those are the holders the
///         game has released and purged when another zone loads. Each zone's transition dictionaries are the entries
///         ZoneTXD would load on a change into it (<see cref="ZoneTxdTransitions" />,
///         <see cref="OblivionPspWorldZone.ZoneTxdTransitions" />): 2006-6-9 1_1_Prison one, 1_2_Crypt two.
///     </para>
///     <para>
///         <b>Light layout.</b> The <c>CBaseLight</c> command layout belongs to the executable, which the adapter does not
///         read, so it is decided ONCE for the pack from every zone entry's light entities
///         (<see cref="OblivionPspLight.PackLayout" />, Assumed) and set on every zone
///         (<see cref="OblivionPspWorldZone.LightLayout" />): a zone without lights still carries its build's layout, and
///         one zone's lights never decide another's reading. Retail: 2007-4-27's 6 zone lights carry the six-command set,
///         every other build's lights the four-command one.
///     </para>
/// </remarks>
internal static class OblivionPspWorldCatalogBuilder
{
    /// <summary>The label of a zone whose area could not be read.</summary>
    public const string NoAreaLabel = "(area not read)";

    /// <summary>
    ///     The most bytes an opening class registry may hold: what a 64 KiB scene probe prefix holds after its 12-byte chunk
    ///     header (65,524; retail registries are under 1 KiB), so the catalog and the scene reader's probe
    ///     (<see cref="DeclaresZone" />) apply one rule with one bound (psp-zone-export, design review R-8).
    /// </summary>
    public const int MaximumRegistryBytes = ModelSourceCandidate.MaximumProbeBytes - HeadLength;

    /// <summary>The bytes of the opening chunk header.</summary>
    private const int HeadLength = OblivionPspResourceReader.ChunkHeaderLength;

    /// <summary>Builds the catalog.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="table">The builds whose persistent stream lists are read (see the type remarks).</param>
    /// <param name="cancellationToken">Observed between entries.</param>
    /// <returns>The catalog and its joins.</returns>
    public static OblivionPspWorldCatalogResult Build(OblivionPspWorldInstall install, long generation,
        OblivionPspPersistentStreamTable table, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(table);
        var persistent = OblivionPspPersistentDictionaries.Read(install, table, cancellationToken);
        var playerPlacement = OblivionPspPlayerPlacement.SupportsBuild(persistent.List?.Build)
            ? OblivionPspPlayerPlacement.Read(install, cancellationToken)
            : null;
        var zones = new Dictionary<string, OblivionPspWorldZone>(StringComparer.Ordinal);
        foreach (var entry in install.Archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsZone(install, entry))
            {
                zones.TryAdd(OblivionPspWorldIds.Key(entry.Name), OblivionPspWorldZone.Read(install, entry, persistent,
                    cancellationToken, playerPlacement));
            }
        }

        var lightLayout = OblivionPspLight.PackLayout(zones.Values.SelectMany(static zone => zone.Entities));
        var entryNames = install.Archive.Entries.Select(static entry => entry.Name).ToArray();
        var zoneNames = zones.Values.Select(static zone => zone.EntryName).ToArray();
        foreach (var zone in zones.Values)
        {
            zone.LightLayout = lightLayout;
            zone.ZoneTxdTransitions = ZoneTxdTransitions(entryNames, zone.EntryName, zoneNames);
        }

        var links = Links(zones);
        var owners = RasterOwners(zones.Values);
        var groups = new List<WorldCatalogGroup> { new(OblivionPspWorldIds.BuildGroup, install.BuildLabel) };
        var areaLabels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var zone in zones.Values)
        {
            areaLabels.TryAdd(OblivionPspWorldIds.AreaGroup(zone.Area), zone.Area ?? NoAreaLabel);
        }

        foreach (var (id, label) in areaLabels.OrderBy(static pair => pair.Value, NaturalStringComparer.OrdinalIgnoreCase))
        {
            groups.Add(new WorldCatalogGroup(id, label, OblivionPspWorldIds.BuildGroup));
        }

        var entries = new List<WorldEntry>(zones.Count);
        var targets = new Dictionary<string, OblivionPspWorldTarget>(StringComparer.Ordinal);
        foreach (var zone in zones.Values
                     .OrderBy(static zone => zone.Area ?? NoAreaLabel, NaturalStringComparer.OrdinalIgnoreCase)
                     .ThenBy(static zone => zone.EntryName, NaturalStringComparer.OrdinalIgnoreCase)
                     .ThenBy(static zone => zone.Key, StringComparer.Ordinal))
        {
            var entry = Entry(zone, links, generation);
            entries.Add(entry);
            targets.Add(entry.Id, new OblivionPspWorldTarget(entry.Id, zone.HasView ? zone : null, entry.UnavailableReason));
        }

        return new OblivionPspWorldCatalogResult(new WorldCatalog(generation, groups, entries), targets, zones, links,
            owners, persistent);
    }

    /// <summary>The entry of one zone (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="links">Every link of the pack.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The entry.</returns>
    public static WorldEntry Entry(OblivionPspWorldZone zone, IReadOnlyList<OblivionPspWorldLink> links,
        long generation)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(links);
        var id = OblivionPspWorldIds.Zone(zone.EntryName);
        var group = OblivionPspWorldIds.AreaGroup(zone.Area);
        var detail = Detail(zone, links);
        if (!zone.HasView || zone.World is not { } world)
        {
            return new WorldEntry(id, zone.EntryName, WorldEntryKind.Zone, group, WorldCapabilities.None, generation)
            {
                Detail = detail,
                UnavailableReason = zone.Refusal ?? "the zone's world does not read"
            };
        }

        return new WorldEntry(id, zone.EntryName, WorldEntryKind.Zone, group,
            WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
        {
            Detail = detail,
            ContentCount = zone.PlacedEntities,
            Coordinates = OblivionPspWorldFrame.Coordinates(id),
            DefaultFrame = OblivionPspWorldFrame.Footprint(world.Inf, world.Sup)
        };
    }

    /// <summary>The detail text of a zone (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="links">Every link of the pack.</param>
    /// <returns>The detail.</returns>
    public static string Detail(OblivionPspWorldZone zone, IReadOnlyList<OblivionPspWorldLink> links)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(links);
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>(8)
        {
            string.Create(culture, $"{OblivionPspWorldInstall.PackFileName} entry {zone.Entry.Index}")
        };
        if (zone.World is { } world)
        {
            parts.Add("world: " + world.Describe());
            parts.Add("collision: " + CollisionText(zone));
        }

        if (zone.Textures is { } textures && textures.References > 0)
        {
            parts.Add(TextureText(zone, textures));
        }

        var exits = links.Where(link => string.Equals(link.FromKey, zone.Key, StringComparison.Ordinal))
            .Select(static link => link.Entrance is { Length: > 0 } entrance
                ? (link.TargetZone ?? "?") + " (" + entrance + ")"
                : link.TargetZone ?? "?")
            .ToArray();
        if (exits.Length > 0)
        {
            parts.Add("exits: " + string.Join(", ", exits));
        }

        if (zone.Entrances.Count > 0)
        {
            parts.Add("entrances: " + string.Join(", ",
                zone.Entrances.Select(static name => name.Length == 0 ? "(unnamed)" : name)));
        }

        if (zone.ZoneName is { Length: > 0 } name &&
            !string.Equals(name, zone.EntryName, StringComparison.OrdinalIgnoreCase))
        {
            parts.Add("CZone names it " + name);
        }

        var formId = ClassicFormIdScheme.Compose(OblivionPspRecordSource.Domain, ClassicNameHash.Of(zone.EntryName, 24));
        parts.Add(string.Create(culture, $"{OblivionPspRecordSource.PackEntryRecordType} 0x{formId:X8}"));
        return string.Join("; ", parts);
    }

    /// <summary>
    ///     The transition dictionaries a pack holds for a zone, in entry order: every entry name that ends, ignoring case,
    ///     with "-", the zone's name and ".txd", and whose part before that suffix is empty or names a zone entry, the zone
    ///     itself included, ignoring case. That is ZoneTXD's own name, '%s-%s.txd' of the old and the new zone's names
    ///     (2006-6-9 0x9B29C, re-13), so a name that merely ends with the suffix is not one.
    /// </summary>
    /// <param name="entryNames">The pack's entry names, in entry order.</param>
    /// <param name="zone">The zone's entry name.</param>
    /// <param name="zones">Every zone entry's name.</param>
    /// <returns>The transitions, possibly empty.</returns>
    public static IReadOnlyList<OblivionPspZoneTxdTransition> ZoneTxdTransitions(IEnumerable<string> entryNames,
        string zone, IReadOnlyCollection<string> zones)
    {
        ArgumentNullException.ThrowIfNull(entryNames);
        ArgumentException.ThrowIfNullOrWhiteSpace(zone);
        ArgumentNullException.ThrowIfNull(zones);
        var suffix = "-" + zone + OblivionPspWorldInstall.DictionaryExtension;
        var transitions = new List<OblivionPspZoneTxdTransition>();
        foreach (var name in entryNames)
        {
            if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var from = name[..^suffix.Length];
            if (from.Length == 0 || zones.Contains(from, StringComparer.OrdinalIgnoreCase))
            {
                transitions.Add(new OblivionPspZoneTxdTransition(from, name));
            }
        }

        return transitions.AsReadOnly();
    }

    /// <summary>
    ///     The zone rule on an entry's first bytes, shared by the catalog and the scene reader's probe: the first chunk is a
    ///     <c>0x071C</c> class registry of at most <see cref="MaximumRegistryBytes" /> whose body the bytes hold whole, read
    ///     strictly (<see cref="OblivionPspEntryContent.TryReadRegistry" />), declaring at least one <c>CZone</c>. Measured
    ///     on retail: 281 of the 690 pack entries (2 / 61 / 71 / 72 / 72 / 3), none missed and none false (psp-zone-export
    ///     ei-4); the near misses "first chunk 0x071C" and "any registry" claim 553.
    /// </summary>
    /// <param name="head">The entry's first bytes (the whole entry, or a probe's 64 KiB prefix).</param>
    /// <param name="registryLength">The registry chunk's length, header included, when the rule holds; else 0.</param>
    /// <returns>Whether the entry is a zone.</returns>
    internal static bool DeclaresZone(ReadOnlySpan<byte> head, out int registryLength)
    {
        registryLength = 0;
        if (head.Length < HeadLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(head) != OblivionPspResourceReader.ClassRegistryChunk)
        {
            return false;
        }

        var size = OblivionPspResourceReader.ReadChunkSize(head, 0);
        if (size < 0 || size > MaximumRegistryBytes || size > head.Length - HeadLength)
        {
            return false;
        }

        var registry = OblivionPspEntryContent.TryReadRegistry(head[..(HeadLength + size)], out _);
        if (registry is null || registry.Count(OblivionPspWorldZone.ZoneClass) <= 0)
        {
            return false;
        }

        registryLength = HeadLength + size;
        return true;
    }

    /// <summary>Whether an entry opens on a class registry declaring a <c>CZone</c> (<see cref="DeclaresZone" />).</summary>
    private static bool IsZone(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry)
    {
        if (entry.Size < HeadLength)
        {
            return false;
        }

        var head = install.ReadHead(entry, HeadLength);
        var size = OblivionPspResourceReader.ReadChunkSize(head, 0);
        if (BinaryPrimitives.ReadUInt32LittleEndian(head) != OblivionPspResourceReader.ClassRegistryChunk || size < 0 ||
            size > MaximumRegistryBytes)
        {
            return false;
        }

        return DeclaresZone(install.ReadHead(entry, HeadLength + (long)size), out _);
    }

    private static string CollisionText(OblivionPspWorldZone zone)
    {
        return zone.Collision switch
        {
            OblivionPspCollisionSource.Separate when zone.CollisionWorld is { } collision => string.Create(
                CultureInfo.InvariantCulture, $"a separate world of {collision.Triangles:N0} triangles (not walked yet)"),
            OblivionPspCollisionSource.Separate => "a separate world that does not read: " + zone.CollisionProblem,
            OblivionPspCollisionSource.RenderWorld => "the render world (CZoneCollision attaches it)",
            _ => "the render world (no CZoneCollision world is attached)"
        };
    }

    private static string TextureText(OblivionPspWorldZone zone, OblivionPspWorldTextureCensus textures)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = string.Create(culture, $"textures: {textures.InEntry} of {textures.References} in the entry");
        if (textures.InPersistent > 0)
        {
            var holders = zone.TextureChain.PersistentStreams
                .Where(stream => textures.PersistentCounts.ContainsKey(stream))
                .Select(stream => string.Create(culture, $"{stream} {textures.PersistentCounts[stream]}"));
            text += string.Create(culture, $", {textures.InPersistent} in persistent streams (") +
                    string.Join(", ", holders) + ")";
        }

        if (textures.InLooseDictionary > 0 && zone.LooseDictionary is { } loose)
        {
            text += string.Create(culture, $", {textures.InLooseDictionary} in {loose.Name}");
        }

        if (textures.MissingReferences > 0)
        {
            text += zone.TextureChain.IsComplete
                ? string.Create(culture,
                      $", {textures.MissingReferences} in no live dictionary ({textures.MissingNames.Count} names; ") +
                  "untextured, as the game draws them)"
                : string.Create(culture,
                    $", {textures.MissingReferences} unresolved ({textures.MissingNames.Count} names; drawn untextured)");
        }

        // A read chain that is not complete says what does not read (the zone's own dictionaries and the persistent
        // streams); an unrecognized pack keeps the zone's own dictionary problem, as before.
        var problem = zone.TextureChain is { IsRead: true, IsComplete: false }
            ? zone.TextureChain.Reason
            : zone.DictionaryProblem;
        return problem is null ? text : text + " (" + problem + ")";
    }

    private static List<OblivionPspWorldLink> Links(Dictionary<string, OblivionPspWorldZone> zones)
    {
        var links = new List<OblivionPspWorldLink>();
        foreach (var zone in zones.Values.OrderBy(static zone => zone.Entry.Index))
        {
            foreach (var exit in zone.Exits)
            {
                OblivionPspWorldZone? target = null;
                if (!string.IsNullOrWhiteSpace(exit.TargetZone))
                {
                    zones.TryGetValue(OblivionPspWorldIds.Key(exit.TargetZone), out target);
                }

                var exact = target is not null && string.Equals(target.EntryName, exit.TargetZone, StringComparison.Ordinal);
                var found = target is not null && exit.Entrance is not null &&
                            target.Entrances.Contains(exit.Entrance, StringComparer.Ordinal);
                links.Add(new OblivionPspWorldLink(zone.Key, exit.EntityOrdinal, exit.TargetZone, exit.Entrance, target?.Key,
                    exact, found));
            }
        }

        return links;
    }

    private static Dictionary<string, IReadOnlyList<string>> RasterOwners(IEnumerable<OblivionPspWorldZone> zones)
    {
        var owners = new Dictionary<string, List<string>>(OblivionPspTextureNameComparer.Instance);
        foreach (var zone in zones)
        {
            foreach (var name in zone.RasterNames)
            {
                if (!owners.TryGetValue(name, out var list))
                {
                    list = [];
                    owners.Add(name, list);
                }

                list.Add(zone.EntryName);
            }
        }

        return owners.ToDictionary(static pair => pair.Key,
            static pair => (IReadOnlyList<string>)pair.Value.Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).ToArray(),
            OblivionPspTextureNameComparer.Instance);
    }
}

using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity, also the zone's document, frame and model identity.</param>
/// <param name="Zone">The zone the entry opens, or null for a listing.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record ShadowkeyWorldTarget(string EntryId, ShadowkeyWorldZone? Zone, string? UnavailableReason);

/// <summary>A built Shadowkey world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Zones">Every zone, by key (lower-case stem).</param>
/// <param name="Entities">The install's <c>entities.txt</c>, or null when it has none or it does not read.</param>
/// <param name="EntitiesReason">Why there is no entity table, or null.</param>
internal sealed record ShadowkeyWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, ShadowkeyWorldTarget> Targets,
    IReadOnlyDictionary<string, ShadowkeyWorldZone> Zones,
    ShadowkeyEntityTable? Entities,
    string? EntitiesReason);

/// <summary>
///     Builds the Shadowkey world catalog: one entry per zone (a stem with a <c>.zmp</c> or a <c>.zon</c> in the application
///     directory), under one root group.
/// </summary>
/// <remarks>
///     <para>
///         <b>Order.</b> By stem, in natural order (crypt1, crypt2, crypt3). No order of the game's is read: each zone's
///         Simkin script calls <c>SetZone(n, xp)</c> with an n that is not a permutation of the zones (raiders and lakvan
///         both pass 10, and 14 is unused), the scripts are not parsed, and no zone table exists in the data.
///     </para>
///     <para>
///         <b>Entries.</b> Identity <c>shadowkey/zone/STEM</c> (<see cref="ShadowkeyWorldIds" />); label the zone name the
///         <c>.zmp</c> header carries (the game's own data, equal to the stem case-insensitively on all 21 retail zones),
///         else the stem; kind Zone. The detail names the grid file, the placement, trigger and surface counts, the meshes
///         the zone's model list loads and the sprites its sprite list names, the zone's <c>SZON</c> FormID (the record
///         Explore's records list shows, <see cref="ShadowkeyRecordSource.ZoneFormId" />), any file that does not read and,
///         when the zone offers a map only, why it has no 3D view. Every entry with a view carries the zone's frame
///         (<see cref="ShadowkeyWorldFrame.Coordinates" />) and frames its open cells on open; an entry without one says why
///         (<see cref="ShadowkeyWorldZone.Refusal" />).
///     </para>
/// </remarks>
internal static class ShadowkeyWorldCatalogBuilder
{
    /// <summary>The label of the one root group.</summary>
    public const string ZonesGroupLabel = "Zones";

    /// <summary>Builds the catalog.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between zones.</param>
    /// <returns>The catalog and its targets.</returns>
    public static ShadowkeyWorldCatalogResult Build(ShadowkeyWorldInstall install, long generation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var (entities, entitiesReason) = ReadEntities(install);
        var zones = new Dictionary<string, ShadowkeyWorldZone>(StringComparer.Ordinal);
        foreach (var file in install.ListZones())
        {
            cancellationToken.ThrowIfCancellationRequested();
            zones.Add(file.Key, ShadowkeyWorldZone.Read(install, file, entities, cancellationToken));
        }

        var groups = new List<WorldCatalogGroup> { new(ShadowkeyWorldIds.ZonesGroup, ZonesGroupLabel) };
        var entries = new List<WorldEntry>(zones.Count);
        var targets = new Dictionary<string, ShadowkeyWorldTarget>(StringComparer.Ordinal);
        foreach (var zone in zones.Values.OrderBy(static zone => zone.Stem, NaturalStringComparer.OrdinalIgnoreCase)
                     .ThenBy(static zone => zone.Key, StringComparer.Ordinal))
        {
            var entry = Entry(zone, generation);
            entries.Add(entry);
            targets.Add(entry.Id,
                new ShadowkeyWorldTarget(entry.Id, zone.HasMap ? zone : null, entry.UnavailableReason));
        }

        return new ShadowkeyWorldCatalogResult(new WorldCatalog(generation, groups, entries), targets, zones, entities,
            entitiesReason);
    }

    /// <summary>The entry of one zone (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The entry.</returns>
    public static WorldEntry Entry(ShadowkeyWorldZone zone, long generation)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var id = ShadowkeyWorldIds.Zone(zone.Key);
        if (!zone.HasMap || zone.Map is not { } map)
        {
            var reason = zone.Refusal ?? "the zone grid does not read";
            return new WorldEntry(id, zone.Label, WorldEntryKind.Zone, ShadowkeyWorldIds.ZonesGroup,
                WorldCapabilities.None, generation)
            {
                Detail = Detail(zone),
                UnavailableReason = reason
            };
        }

        var capabilities = WorldCapabilities.Map2D | (zone.HasScene ? WorldCapabilities.Scene3D : WorldCapabilities.None);
        return new WorldEntry(id, zone.Label, WorldEntryKind.Zone, ShadowkeyWorldIds.ZonesGroup, capabilities,
            generation)
        {
            Detail = Detail(zone),
            ContentCount = zone.Placements.Count,
            Coordinates = ShadowkeyWorldFrame.Coordinates(zone.Key),
            DefaultFrame = zone.OpenFrame ?? ShadowkeyWorldFrame.ZoneBounds(map.Width, map.Height)
        };
    }

    /// <summary>The detail text of a zone (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The detail.</returns>
    public static string Detail(ShadowkeyWorldZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>(9) { zone.GridFileName ?? zone.Stem + ShadowkeyWorldInstall.TriggerExtension };
        if (zone.HasMap && zone.Map is { } map)
        {
            parts.Add(string.Create(culture, $"{map.Width} x {map.Height} tiles"));
            if (zone.HasPlacements)
            {
                parts.Add(string.Create(culture, $"placements {zone.Placements.Count}"));
            }

            parts.Add(string.Create(culture, $"triggers {zone.Triggers.Count}"));
            if (zone.Surfaces is { } surfaces)
            {
                parts.Add(string.Create(culture, $"surfaces {surfaces}"));
            }

            if (zone.Meshes is { } meshes)
            {
                parts.Add(string.Create(culture, $"meshes {meshes}"));
            }

            if (zone.Sprites is { } sprites)
            {
                parts.Add(string.Create(culture, $"sprites {sprites}"));
            }
        }

        parts.Add(string.Create(culture,
            $"{ShadowkeyRecordSource.ZoneRecordType} 0x{ShadowkeyRecordSource.ZoneFormId(zone.Stem):X8}"));
        if (zone.Unreadable.Count > 0)
        {
            parts.Add("does not read: " + string.Join("; ", zone.Unreadable));
        }

        if (zone.HasMap && zone.SceneReason is { } reason)
        {
            parts.Add("no 3D: " + reason);
        }

        return string.Join(", ", parts);
    }

    /// <summary>The install's <c>entities.txt</c>, or why there is none.</summary>
    private static (ShadowkeyEntityTable? Table, string? Reason) ReadEntities(ShadowkeyWorldInstall install)
    {
        if (install.Find(ShadowkeyWorldInstall.EntitiesFileName) is not { } path)
        {
            return (null, "the install holds no " + ShadowkeyWorldInstall.EntitiesFileName);
        }

        try
        {
            return (ShadowkeyTextTables.ParseEntities(File.ReadAllBytes(path), ShadowkeyWorldInstall.EntitiesFileName),
                null);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return (null, error.Message);
        }
    }
}

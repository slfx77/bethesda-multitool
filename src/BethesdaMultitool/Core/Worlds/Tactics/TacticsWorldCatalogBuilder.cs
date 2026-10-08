using System.Globalization;
using BethesdaMultitool.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>What the catalog read of a mission copy that parses.</summary>
/// <param name="Version">The container's two version characters (<c>68</c> or <c>69</c> on retail).</param>
/// <param name="WorldSize">The inflated world's size in bytes.</param>
/// <param name="Teams">The <c>&lt;mph&gt;</c> roster's team count (<see cref="TacticsMissionFile.Teams" />).</param>
/// <param name="RegionsX">Regions along x.</param>
/// <param name="RegionsZ">Regions along z.</param>
/// <param name="Tiles">Placed tile instances.</param>
/// <param name="PlacedEntities">Entities that carry a <c>frame</c>.</param>
internal sealed record TacticsWorldMissionSummary(
    string Version,
    int WorldSize,
    int Teams,
    int RegionsX,
    int RegionsZ,
    int Tiles,
    int PlacedEntities);

/// <summary>One catalog entry's mission copy, what the catalog read of it, and how it relates to the other copies of its path.</summary>
/// <param name="EntryId">The entry identity, also the document's and the frame's.</param>
/// <param name="ParentId">The identity of the copy the game loads, for a shadowed copy; null for that copy itself.</param>
/// <param name="GroupId">The catalog group.</param>
/// <param name="Label">The display label.</param>
/// <param name="File">The copy.</param>
/// <param name="Summary">What a parse found, or null when the copy does not parse.</param>
/// <param name="Version">The container version when the container parsed, else null.</param>
/// <param name="Refusal">Why the copy opens nothing, or null.</param>
/// <param name="Relation">How the copy relates to the other copies of its path, or empty.</param>
internal sealed record TacticsWorldMission(
    string EntryId,
    string? ParentId,
    string GroupId,
    string Label,
    TacticsWorldMissionFile File,
    TacticsWorldMissionSummary? Summary,
    string? Version,
    string? Refusal,
    string Relation);

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity.</param>
/// <param name="Mission">The mission copy the entry opens, or null for a listing.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record TacticsWorldTarget(string EntryId, TacticsWorldMission? Mission, string? UnavailableReason);

/// <summary>A built Fallout Tactics world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
internal sealed record TacticsWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, TacticsWorldTarget> Targets);

/// <summary>
///     Builds the Fallout Tactics world catalog: one entry per mission copy in the install's mount (128 on retail), grouped
///     by where the copy lives.
/// </summary>
/// <remarks>
///     <para>
///         <b>Groups</b>, by the copy's virtual path: campaign missions (<c>campaigns/missions/core</c>), special encounters
///         (<c>campaigns/missions/special</c>), random missions (<c>campaigns/missions/random</c>), tutorials
///         (<c>campaigns/missions/tutorials</c>), multiplayer maps (<c>missions</c>, one subgroup per mode directory such as
///         <c>CTF</c>), the editor's example (<c>editor</c>), any other path, and the archives the mount cannot open. Saves
///         (<c>core/user/save/*.sav</c>) are not missions and are not listed.
///     </para>
///     <para>
///         <b>Order.</b> Natural order of the file names within a group (bunker01 .. bunker05, then mission01 .. mission26).
///         No game order is read: the campaign's own <c>campaigns/bos.cam</c> (a <c>&lt;campaign&gt;</c> v19) is not
///         decoded, and the mission list it carries is not in number order either (a byte scan of the retail file finds
///         mission08's path after mission25's), so it is not a play order this adapter could claim.
///     </para>
///     <para>
///         <b>Copies.</b> The copy the game loads (the mount's lowest layer holding the path) is the entry
///         <c>tactics/mission/PATH</c>; a copy it shadows is listed beneath it as a child entry
///         (<c>tactics/mission/PATH@ARCHIVE</c>), so all 128 shipped files are reachable while the tree shows the 116 paths
///         the game sees. Every copy is read and parsed once, by <see cref="TacticsMissionFile" /> (the zlib container, its
///         declared size and Adler-32 trailer, the <c>&lt;mph&gt;</c> roster, wide names included) and
///         <see cref="TacticsMissionWorld" /> (the whole world walked to its last byte); nothing is kept but the summary.
///     </para>
///     <para>
///         <b>Entries.</b> Label: the file name without its extension, as the layer spells it (a shadowed copy adds where it
///         lives). Kind Mission. Detail: the source (archive and entry, or the loose path under the install root), the
///         container version, the file size, the roster's team count, the region grid, the tile and placed-entity counts,
///         and the shadowing. A copy that parses offers a map (never a 3D view) with its frame
///         (<see cref="TacticsWorldFrame.Coordinates" />) and counts its placed entities; one that does not opens nothing and
///         says why, with the reader's own message.
///     </para>
/// </remarks>
internal static class TacticsWorldCatalogBuilder
{
    /// <summary>The multiplayer maps' directory, with its trailing slash.</summary>
    public const string MultiplayerPrefix = "missions/";

    /// <summary>The editor's directory, with its trailing slash.</summary>
    public const string EditorPrefix = "editor/";

    /// <summary>The multiplayer group's label.</summary>
    public const string MultiplayerLabel = "Multiplayer maps (missions)";

    /// <summary>The editor group's label.</summary>
    public const string EditorLabel = "Editor example (editor)";

    /// <summary>The label of the group of missions elsewhere.</summary>
    public const string OtherLabel = "Other missions";

    /// <summary>The label of the group of archives that do not open.</summary>
    public const string UnreadableLabel = "Archives that do not open";

    /// <summary>The path prefixes of the fixed groups, in group order (multiplayer and the rest are matched after).</summary>
    private static readonly (string Prefix, string GroupId, string Label)[] PathGroups =
    [
        ("campaigns/missions/core/", TacticsWorldIds.CampaignGroup, "Campaign missions (campaigns/missions/core)"),
        ("campaigns/missions/special/", TacticsWorldIds.SpecialGroup, "Special encounters (campaigns/missions/special)"),
        ("campaigns/missions/random/", TacticsWorldIds.RandomGroup, "Random missions (campaigns/missions/random)"),
        ("campaigns/missions/tutorials/", TacticsWorldIds.TutorialsGroup, "Tutorials (campaigns/missions/tutorials)")
    ];

    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    /// <summary>Builds the catalog.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between missions.</param>
    /// <returns>The catalog and its targets.</returns>
    public static TacticsWorldCatalogResult Build(TacticsWorldInstall install, long generation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var listing = install.List(cancellationToken);
        var missions = new List<TacticsWorldMission>(listing.Missions.Count);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var copies in listing.Missions.GroupBy(static file => TacticsWorldIds.Key(file.Path), StringComparer.Ordinal)
                     .Select(static group => group.OrderBy(static file => file.LayerIndex)
                         .ThenBy(static file => file.Path, StringComparer.Ordinal).ToList())
                     .OrderBy(static group => GroupRank(group[0].Path))
                     .ThenBy(static group => group[0].Path.Replace('\\', '/'), NaturalStringComparer.OrdinalIgnoreCase)
                     .ThenBy(static group => TacticsWorldIds.Key(group[0].Path), StringComparer.Ordinal))
        {
            var winner = copies[0];
            var winnerId = TacticsWorldIds.Mission(winner.Path);
            used.Add(winnerId);
            var groupId = GroupOf(winner.Path).GroupId;
            var shadowed = copies.Skip(1).ToList();
            var relation = ShadowRelation(shadowed.Select(static file => file.LayerKey).ToList());
            cancellationToken.ThrowIfCancellationRequested();
            missions.Add(Read(install, winner, winnerId, null, groupId, Stem(winner.Path), relation));
            foreach (var copy in shadowed)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = UniqueId(used, TacticsWorldIds.ShadowedCopy(copy.Path, copy.LayerKey));
                missions.Add(Read(install, copy, id, winnerId, groupId,
                    Stem(copy.Path) + " (" + copy.LayerKey + " copy, shadowed)",
                    "shadowed by " + winner.Source + ", which the game loads"));
            }
        }

        var groups = Groups(missions, listing.UnreadableArchives.Count > 0);
        var entries = new List<WorldEntry>(missions.Count + listing.UnreadableArchives.Count);
        var targets = new Dictionary<string, TacticsWorldTarget>(StringComparer.Ordinal);
        foreach (var mission in missions)
        {
            var entry = Entry(mission, generation);
            entries.Add(entry);
            targets.Add(entry.Id,
                new TacticsWorldTarget(entry.Id, mission.Summary is null ? null : mission, entry.UnavailableReason));
        }

        foreach (var archive in listing.UnreadableArchives)
        {
            var id = UniqueId(used, TacticsWorldIds.Archive(archive.ArchiveName));
            var entry = new WorldEntry(id, archive.ArchiveName, WorldEntryKind.Other, TacticsWorldIds.UnreadableGroup,
                WorldCapabilities.None, generation)
            {
                Detail = archive.ArchiveName,
                UnavailableReason = archive.Reason
            };
            entries.Add(entry);
            targets.Add(id, new TacticsWorldTarget(id, null, archive.Reason));
        }

        return new TacticsWorldCatalogResult(new WorldCatalog(generation, groups, entries), targets);
    }

    /// <summary>The entry of one mission copy (see the type remarks).</summary>
    /// <param name="mission">The copy.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The entry.</returns>
    public static WorldEntry Entry(TacticsWorldMission mission, long generation)
    {
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.Summary is not { } summary)
        {
            return new WorldEntry(mission.EntryId, mission.Label, WorldEntryKind.Mission, mission.GroupId,
                WorldCapabilities.None, generation)
            {
                ParentId = mission.ParentId,
                Detail = Detail(mission),
                UnavailableReason = mission.Refusal ?? "the mission does not read"
            };
        }

        return new WorldEntry(mission.EntryId, mission.Label, WorldEntryKind.Mission, mission.GroupId,
            WorldCapabilities.Map2D, generation)
        {
            ParentId = mission.ParentId,
            Detail = Detail(mission),
            ContentCount = summary.PlacedEntities,
            Coordinates = TacticsWorldFrame.Coordinates(mission.EntryId)
        };
    }

    /// <summary>The detail text of a mission copy (see the type remarks).</summary>
    /// <param name="mission">The copy.</param>
    /// <returns>The detail.</returns>
    public static string Detail(TacticsWorldMission mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>(8) { mission.File.Source };
        if (mission.Version is { } version)
        {
            parts.Add("v" + version);
        }

        parts.Add(string.Create(culture, $"{mission.File.Size:N0} bytes"));
        if (mission.Summary is { } summary)
        {
            parts.Add(string.Create(culture, $"teams {summary.Teams}"));
            parts.Add(string.Create(culture, $"regions {summary.RegionsX} x {summary.RegionsZ}"));
            parts.Add(string.Create(culture, $"tiles {summary.Tiles:N0}"));
            parts.Add(string.Create(culture, $"placed entities {summary.PlacedEntities:N0}"));
        }

        if (mission.Relation.Length > 0)
        {
            parts.Add(mission.Relation);
        }

        return string.Join(", ", parts);
    }

    /// <summary>The group a mission path belongs to, and its multiplayer mode directory as spelled, if any.</summary>
    /// <param name="path">The virtual path.</param>
    /// <returns>The group identity and the mode.</returns>
    public static (string GroupId, string? Mode) GroupOf(string path)
    {
        var key = TacticsWorldIds.Key(path);
        var fixedGroup = Array.FindIndex(PathGroups, group => key.StartsWith(group.Prefix, StringComparison.Ordinal));
        if (fixedGroup >= 0)
        {
            return (PathGroups[fixedGroup].GroupId, null);
        }

        if (key.StartsWith(MultiplayerPrefix, StringComparison.Ordinal))
        {
            var rest = path.Replace('\\', '/').TrimStart('/')[MultiplayerPrefix.Length..];
            var slash = rest.IndexOf('/', StringComparison.Ordinal);
            return slash > 0
                ? (TacticsWorldIds.MultiplayerMode(rest[..slash]), rest[..slash])
                : (TacticsWorldIds.MultiplayerGroup, null);
        }

        return key.StartsWith(EditorPrefix, StringComparison.Ordinal)
            ? (TacticsWorldIds.EditorGroup, null)
            : (TacticsWorldIds.OtherGroup, null);
    }

    /// <summary>Reads and parses one copy, keeping only its summary.</summary>
    private static TacticsWorldMission Read(TacticsWorldInstall install, TacticsWorldMissionFile file, string id,
        string? parentId, string groupId, string label, string relation)
    {
        var bytes = install.Read(file);
        if (bytes is null)
        {
            return new TacticsWorldMission(id, parentId, groupId, label, file, null, null,
                file.Source + " does not read from its " + (file.ArchiveName is null ? "directory" : "archive"),
                relation);
        }

        try
        {
            if (!TacticsMissionFile.TryParse(bytes, file.Source, out var mission, out var error))
            {
                return new TacticsWorldMission(id, parentId, groupId, label, file, null, null, error, relation);
            }

            if (!TacticsMissionWorld.TryParse(mission, out var world, out error))
            {
                return new TacticsWorldMission(id, parentId, groupId, label, file, null, mission.Version, error,
                    relation);
            }

            var summary = new TacticsWorldMissionSummary(mission.Version, mission.World.Length, mission.Teams.Count,
                world.RegionsX, world.RegionsZ, world.Instances.Count, world.PlacedEntities.Count());
            return new TacticsWorldMission(id, parentId, groupId, label, file, summary, mission.Version, null, relation);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
        {
            return new TacticsWorldMission(id, parentId, groupId, label, file, null, null,
                file.Source + ": " + error.Message, relation);
        }
    }

    /// <summary>The groups the entries use, in group order; multiplayer's subgroups follow it in natural order.</summary>
    private static List<WorldCatalogGroup> Groups(List<TacticsWorldMission> missions, bool unreadable)
    {
        var present = missions.Select(static mission => mission.GroupId).ToHashSet(StringComparer.Ordinal);
        var groups = PathGroups.Where(group => present.Contains(group.GroupId))
            .Select(static group => new WorldCatalogGroup(group.GroupId, group.Label)).ToList();
        var modes = missions.Select(static mission => GroupOf(mission.File.Path))
            .Where(static group => group.Mode is not null)
            .GroupBy(static group => group.GroupId, StringComparer.Ordinal)
            .Select(static group => group.First())
            .OrderBy(static group => group.Mode, NaturalStringComparer.OrdinalIgnoreCase)
            .ToList();
        if (modes.Count > 0 || present.Contains(TacticsWorldIds.MultiplayerGroup))
        {
            groups.Add(new WorldCatalogGroup(TacticsWorldIds.MultiplayerGroup, MultiplayerLabel));
            groups.AddRange(modes.Select(static mode =>
                new WorldCatalogGroup(mode.GroupId, mode.Mode ?? mode.GroupId, TacticsWorldIds.MultiplayerGroup)));
        }

        if (present.Contains(TacticsWorldIds.EditorGroup))
        {
            groups.Add(new WorldCatalogGroup(TacticsWorldIds.EditorGroup, EditorLabel));
        }

        if (present.Contains(TacticsWorldIds.OtherGroup))
        {
            groups.Add(new WorldCatalogGroup(TacticsWorldIds.OtherGroup, OtherLabel));
        }

        if (unreadable)
        {
            groups.Add(new WorldCatalogGroup(TacticsWorldIds.UnreadableGroup, UnreadableLabel));
        }

        return groups;
    }

    /// <summary>The rank of a path's group in the catalog's group order.</summary>
    private static int GroupRank(string path)
    {
        var groupId = GroupOf(path).GroupId;
        var rank = Array.FindIndex(PathGroups, group => string.Equals(group.GroupId, groupId, StringComparison.Ordinal));
        if (rank >= 0)
        {
            return rank;
        }

        if (groupId.StartsWith(TacticsWorldIds.MultiplayerGroup, StringComparison.Ordinal))
        {
            return PathGroups.Length;
        }

        return string.Equals(groupId, TacticsWorldIds.EditorGroup, StringComparison.Ordinal)
            ? PathGroups.Length + 1
            : PathGroups.Length + 2;
    }

    /// <summary>The file name of a virtual path without its extension, as spelled.</summary>
    private static string Stem(string path)
    {
        var name = path[(path.LastIndexOfAny(PathSeparators) + 1)..];
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    /// <summary>An identity not used yet: the candidate, else the candidate with the first free <c>#n</c> suffix.</summary>
    private static string UniqueId(HashSet<string> used, string candidate)
    {
        var id = candidate;
        var suffix = 2;
        while (!used.Add(id))
        {
            id = string.Create(CultureInfo.InvariantCulture, $"{candidate}#{suffix}");
            suffix++;
        }

        return id;
    }

    /// <summary>
    ///     What a loaded mission says about the copies it shadows: nothing when there are none, else the layers it is
    ///     loaded in place of.
    /// </summary>
    private static string ShadowRelation(List<string> shadowedLayers)
    {
        if (shadowedLayers.Count == 0)
        {
            return string.Empty;
        }

        var noun = shadowedLayers.Count == 1 ? " copy" : " copies";
        return "loaded in place of the " + string.Join(" and ", shadowedLayers) + noun;
    }
}

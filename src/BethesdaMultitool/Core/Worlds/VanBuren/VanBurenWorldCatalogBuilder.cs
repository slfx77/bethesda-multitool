using System.Globalization;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>The catalog and what each of its entries opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Levels">Each readable level by its entry id.</param>
internal sealed record VanBurenWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, VanBurenWorldLevelFile> Levels);

/// <summary>Lists a Van Buren install's levels.</summary>
internal static class VanBurenWorldCatalogBuilder
{
    /// <summary>The label of <see cref="VanBurenWorldIds.LevelGroup" />.</summary>
    public const string LevelLabel = "Levels";

    /// <summary>The label of <see cref="VanBurenWorldIds.TestGroup" />.</summary>
    public const string TestLabel = "Test levels";

    /// <summary>The label of <see cref="VanBurenWorldIds.SceneGroup" />.</summary>
    public const string SceneLabel = "Scenes that no map uses";

    /// <summary>Builds the catalog; only the map files are read.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The catalog and its levels.</returns>
    public static VanBurenWorldCatalogResult Build(VanBurenWorldInstall install, long generation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var entries = new List<WorldEntry>();
        var levels = new Dictionary<string, VanBurenWorldLevelFile>(StringComparer.Ordinal);
        foreach (var level in install.List(cancellationToken)
                     .OrderBy(static level => level.MapName ?? level.Stem, NaturalStringComparer.OrdinalIgnoreCase))
        {
            var entry = Entry(level, generation);
            entries.Add(entry);
            if (entry.Capabilities != WorldCapabilities.None)
            {
                levels.Add(entry.Id, level);
            }
        }

        var groups = new (string Id, string Label)[]
            {
                (VanBurenWorldIds.LevelGroup, LevelLabel), (VanBurenWorldIds.TestGroup, TestLabel),
                (VanBurenWorldIds.SceneGroup, SceneLabel)
            }
            .Where(group => entries.Exists(entry => entry.GroupId == group.Id))
            .Select(static group => new WorldCatalogGroup(group.Id, group.Label)).ToList();
        return new VanBurenWorldCatalogResult(new WorldCatalog(generation, groups, entries), levels);
    }

    /// <summary>One level's entry.</summary>
    /// <param name="level">The level.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The entry.</returns>
    public static WorldEntry Entry(VanBurenWorldLevelFile level, long generation)
    {
        ArgumentNullException.ThrowIfNull(level);
        var id = VanBurenWorldIds.Level(level.Stem);
        var kind = level.Refusal is null ? WorldEntryKind.Level : WorldEntryKind.Other;
        return new WorldEntry(id, Label(level.Stem), kind, GroupOf(level), Views(level), generation)
        {
            Detail = Detail(level),
            ContentCount = level.Refusal is null ? level.Placements : null,
            UnavailableReason = level.Refusal,
            Coordinates = level.Refusal is null ? VanBurenWorldFrame.Coordinates(id) : null
        };
    }

    /// <summary>A level's name as the list shows it: the stored one with spaces.</summary>
    /// <param name="stem">The stored name.</param>
    /// <returns>The label.</returns>
    public static string Label(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return stem.Replace('_', ' ');
    }

    /// <summary>What the list says beside a level.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The text.</returns>
    public static string Detail(VanBurenWorldLevelFile level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var parts = new List<string>(4);
        if (level.Map is { } map)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{map.Group}.grp, {level.MapName}"));
            parts.Add(level.Placements == 1
                ? "1 placed object"
                : string.Create(CultureInfo.InvariantCulture, $"{level.Placements:N0} placed objects"));
        }
        else if (level.Scene is { } scene)
        {
            parts.Add(scene.Group + ".grp");
        }

        if (level.Refusal is null && level.Scene is null)
        {
            parts.Add("no scene in this build: markers only");
        }

        return string.Join("; ", parts);
    }

    /// <summary>A level has a map, and with a scene a 3D view too; one whose map does not read has neither.</summary>
    private static WorldCapabilities Views(VanBurenWorldLevelFile level)
    {
        if (level.Refusal is not null)
        {
            return WorldCapabilities.None;
        }

        return level.Scene is null ? WorldCapabilities.Map2D : WorldCapabilities.Map2D | WorldCapabilities.Scene3D;
    }

    private static string GroupOf(VanBurenWorldLevelFile level)
    {
        if (level.MapName is not { } name)
        {
            return VanBurenWorldIds.SceneGroup;
        }

        return name.StartsWith(VanBurenWorldInstall.TestPrefix, StringComparison.OrdinalIgnoreCase)
            ? VanBurenWorldIds.TestGroup
            : VanBurenWorldIds.LevelGroup;
    }
}

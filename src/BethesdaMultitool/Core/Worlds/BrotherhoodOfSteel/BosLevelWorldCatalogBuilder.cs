using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity, also the level's document, frame and model identity.</param>
/// <param name="Level">The level the entry opens, or null when it shows no scene.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record BosLevelWorldTarget(string EntryId, BosLevelWorldSummary? Level, string? UnavailableReason);

/// <summary>A built Brotherhood of Steel world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Levels">Every listed level, by identity.</param>
internal sealed record BosLevelWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, BosLevelWorldTarget> Targets,
    IReadOnlyDictionary<string, BosLevelWorldSummary> Levels);

/// <summary>
///     Builds the Brotherhood of Steel world catalog: one entry per level directory the S1 locator finds
///     (<c>&lt;root&gt;/&lt;chapter&gt;/&lt;code&gt;/&lt;code&gt;.DDF</c>, <see cref="BosLevelLocator" />), grouped by chapter
///     directory.
/// </summary>
/// <remarks>
///     <para>
///         <b>Census.</b> Measured 2026-10-13 (independent Python walks of both trees): the PS2 build lists 54 levels (C1 21,
///         C2 10, C3 22, T 1); the Xbox <c>extracted</c> tree lists the same 54 directories. Every level of both discs has a
///         string database naming its record and a level clump; every PS2 level's world is a section of its level clump,
///         and on the Xbox every level's but LAB_2b's (spec 1.2: the Xbox disc ships no world for it).
///     </para>
///     <para>
///         <b>Xbox LAB_2b is LISTED, not omitted</b>, with the reason it opens nothing: its directory, level file, string
///         database and clumps are on the disc and the level names itself, so leaving it out would hide a real directory
///         the Assets pane shows. On a loose tree the catalog reads the reason from the level clump's table; on a disc image
///         the clump would have to be read whole for it, so the entry offers a scene and the scene's load refuses it with the
///         scene reader's reason (see <see cref="BosLevelWorldSummary" />).
///     </para>
///     <para>
///         <b>Entries.</b> Identity <see cref="BosLevelWorldIds.Level" />; label the long name and directory code
///         (<see cref="BosLevelWorldSummary.Label" />: <c>CRATER_1 (CRTR_1)</c>, <c>BAR</c>); kind Level; one group per
///         chapter directory in the locator's order, labeled <c>Chapter 1 (C1)</c> for a <c>C&lt;n&gt;</c> directory and by its
///         name otherwise (<c>T</c>). Views: every level that can show a scene also offers a 2D map, the game's own automap
///         (world header <c>+0x6C</c>, present on every retail world of both discs: PS2 10 direct PSMT4 and 44 as PSMT4 page
///         images, Xbox 53 P8; <see cref="BosLevelWorldMapBuilder" />), so both views read the same world and a level the
///         catalog refuses offers neither. On a disc image the automap, like the world, is checked when the level opens:
///         Xbox LAB_2b's map load is refused with the scene's reason. The detail names the level file, where the long name
///         came from and, on a disc image, that the world is checked when the level opens.
///     </para>
/// </remarks>
internal static class BosLevelWorldCatalogBuilder
{
    /// <summary>Builds the catalog.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between levels.</param>
    /// <returns>The catalog and its targets.</returns>
    public static BosLevelWorldCatalogResult Build(BosLevelWorldInstall install, long generation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var groups = new List<WorldCatalogGroup>();
        var groupIds = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<WorldEntry>(install.Levels.Count);
        var targets = new Dictionary<string, BosLevelWorldTarget>(StringComparer.Ordinal);
        var levels = new Dictionary<string, BosLevelWorldSummary>(StringComparer.Ordinal);
        foreach (var directory in install.Levels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var summary = BosLevelWorldSummary.Read(install, directory, cancellationToken);
            if (!levels.TryAdd(summary.Id, summary))
            {
                // Two directories that differ only in case: the first in the locator's order is the level.
                continue;
            }

            var groupId = BosLevelWorldIds.ChapterGroup(directory);
            if (groupIds.Add(groupId))
            {
                groups.Add(new WorldCatalogGroup(groupId, ChapterLabel(directory.Chapter)));
            }

            var entry = Entry(summary, install.IsDiscImage, generation);
            entries.Add(entry);
            targets.Add(entry.Id, new BosLevelWorldTarget(entry.Id, summary.HasScene ? summary : null,
                entry.UnavailableReason));
        }

        return new BosLevelWorldCatalogResult(new WorldCatalog(generation, groups, entries), targets, levels);
    }

    /// <summary>The entry of one level (see the type remarks).</summary>
    /// <param name="summary">The level.</param>
    /// <param name="discImage">Whether the install is a disc image.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The entry.</returns>
    public static WorldEntry Entry(BosLevelWorldSummary summary, bool discImage, long generation)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var groupId = BosLevelWorldIds.ChapterGroup(summary.Directory);
        var detail = Detail(summary, discImage);
        if (summary.Refusal is { } refusal)
        {
            return new WorldEntry(summary.Id, summary.Label, WorldEntryKind.Level, groupId, WorldCapabilities.None,
                generation)
            {
                Detail = detail,
                UnavailableReason = refusal
            };
        }

        return new WorldEntry(summary.Id, summary.Label, WorldEntryKind.Level, groupId,
            WorldCapabilities.Map2D | WorldCapabilities.Scene3D, generation)
        {
            Detail = detail,
            Coordinates = BosLevelWorldFrame.Coordinates(summary.Id)
        };
    }

    /// <summary>The detail text of a level (see the type remarks).</summary>
    /// <param name="summary">The level.</param>
    /// <param name="discImage">Whether the install is a disc image.</param>
    /// <returns>The detail.</returns>
    public static string Detail(BosLevelWorldSummary summary, bool discImage)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var parts = new List<string>(4) { summary.Directory.DataFilePath };
        if (summary.LongName is not null && summary.StringDatabasePath is { } database)
        {
            parts.Add("long name from " + Path.GetFileName(database) + " (its name hash is the level record's key)");
        }
        else if (summary.RecordKey is { } key)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture,
                $"level record 0x{key:X8}, named by no string of the level's database"));
        }

        if (summary.HasScene && discImage)
        {
            parts.Add("its world is checked when the level opens (a disc image's clumps are read whole)");
        }

        return string.Join(", ", parts);
    }

    /// <summary>A chapter group's label: <c>Chapter 1 (C1)</c> for a <c>C&lt;n&gt;</c> directory, else its name in upper case.</summary>
    /// <param name="chapter">The chapter directory as the tree spells it.</param>
    /// <returns>The label.</returns>
    public static string ChapterLabel(string chapter)
    {
        ArgumentNullException.ThrowIfNull(chapter);
        var upper = chapter.ToUpperInvariant();
        return upper.Length > 1 && upper[0] == 'C' &&
               int.TryParse(upper.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? string.Create(CultureInfo.InvariantCulture, $"Chapter {number} ({upper})")
            : upper;
    }
}

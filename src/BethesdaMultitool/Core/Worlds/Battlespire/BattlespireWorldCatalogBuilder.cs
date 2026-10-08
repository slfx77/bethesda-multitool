using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     Builds the Battlespire world catalog: every level of <c>GAMEDATA\BS6.BSA</c> and every loose <c>GAMEDATA\*.BS6</c>
///     level, grouped and ordered by the game's own level table, LEVELS.TXT.
/// </summary>
/// <remarks>
///     <para>
///         <b>Levels.</b> A level is a BS6.BSA entry or a loose <c>.BS6</c> that opens with the GNRL chunk tag (the scene
///         reader's content test) and that <see cref="Bs6File" /> reads. Identity is the upper-case stem
///         (<see cref="BattlespireWorldIds" />); a later level of a name already taken (BS6.BSA first, in directory order,
///         then the loose files by name) gets <c>~k</c> and says that GAME.EXE's choice between them is not established
///         (no retail install has one). Each level offers its 2D map, and its 3D view unless the scene reader would decline
///         it (<see cref="BattlespireWorldLevelSummary.SceneReason" />, which the detail then gives). Retail: the 45 levels
///         of BS6.BSA and the loose DMKA, DMOG and DMZR, all with both views.
///     </para>
///     <para>
///         <b>Entries that are not levels.</b> A BS6.BSA entry that does not open with GNRL is no level and is not listed
///         (retail: <c>ADR.TXT</c>, eight bytes of text). One that opens with GNRL but does not read is listed with no view
///         and the parser's refusal (retail: <c>C</c>, whose 36,894 bytes splice a second level into the first one's light
///         list, which the scene reader's probe also declines), so the catalog accounts for every level-shaped entry the
///         game ships; a BS6.BSA that does not open is listed the same way.
///     </para>
///     <para>
///         <b>Order and groups.</b> The first group lists the levels LEVELS.TXT names, in the order of each level's first
///         line (retail: Lv1 The Weir Gate, Lv2 Caitiff, ... Lv7 Mehrunes Dagon, then the deathmatch and capture-the-flag
///         levels), labeled with the line's code and name. A level LEVELS.TXT names on two or more lines (retail: DMKK,
///         Cf1 foggy and night) is labeled with its stem and lists each line as a child, which opens the same map and scene:
///         the lines differ only in fog, haze and ambient light, which the viewer does not draw. A line naming a level the
///         install lacks is listed with no view (none on retail). The second group lists every other level by natural name
///         order, then the entries that do not read. Each level's detail names its source (and, for a BS6.BSA entry, its
///         BLVL FormID, the record Explore's records list shows), its LEVELS.TXT line and settings, and its row counts.
///     </para>
/// </remarks>
internal static class BattlespireWorldCatalogBuilder
{
    /// <summary>The label of the group of the levels LEVELS.TXT names.</summary>
    public const string TableGroupLabel = "Game levels (LEVELS.TXT)";

    /// <summary>The label of the second group when the first exists.</summary>
    public const string OtherGroupLabel = "Other levels";

    /// <summary>The label of the second group when the install has no level table.</summary>
    public const string LevelsGroupLabel = "Levels";

    /// <summary>Builds the catalog.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between levels.</param>
    /// <returns>The catalog and its targets.</returns>
    public static BattlespireWorldCatalogResult Build(BattlespireWorldInstall install, long generation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var table = install.ReadLevelTable();
        var levels = new LevelList();
        ReadArchive(install, levels, cancellationToken);
        ReadLoose(install, levels, cancellationToken);

        var builder = new Builder(generation, table);
        var hasTable = table.Rows.Count > 0;
        if (hasTable)
        {
            builder.AddGroup(BattlespireWorldIds.TableGroup, TableGroupLabel);
        }

        builder.AddGroup(BattlespireWorldIds.OtherGroup, hasTable ? OtherGroupLabel : LevelsGroupLabel);
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lines in table.Rows.GroupBy(static row => row.Stem, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = lines.ToList();
            if (levels.First(lines.Key) is { } level)
            {
                named.Add(level.DocumentId);
                builder.AddTableLevel(level, rows);
            }
            else
            {
                foreach (var row in rows)
                {
                    builder.AddMissingRow(row);
                }
            }
        }

        foreach (var level in levels.Levels
                     .Where(level => !named.Contains(level.DocumentId))
                     .OrderBy(static level => level.FileName, NaturalStringComparer.OrdinalIgnoreCase)
                     .ThenBy(static level => level.Repeat))
        {
            builder.AddOtherLevel(level);
        }

        foreach (var entry in levels.Unreadable)
        {
            builder.AddUnreadable(entry);
        }

        return new BattlespireWorldCatalogResult(new WorldCatalog(generation, builder.Groups, builder.Entries),
            builder.Targets, levels.Levels.ToDictionary(static level => level.DocumentId, StringComparer.Ordinal),
            table);
    }

    /// <summary>The BLVL record FormID of a BS6.BSA entry, as Explore's records list composes it.</summary>
    /// <param name="archiveIndex">The entry's position in the BS6.BSA directory.</param>
    /// <returns>The record type and FormID, such as <c>BLVL 0x2200001F</c>.</returns>
    public static string LevelRecord(int archiveIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(archiveIndex);
        return string.Create(CultureInfo.InvariantCulture,
            $"{BattlespireRecordSource.LevelRecordType} 0x{ClassicFormIdScheme.Compose(BattlespireRecordSource.LevelDomain, (uint)archiveIndex):X8}");
    }

    /// <summary>Reads every entry of BS6.BSA (see the type remarks).</summary>
    private static void ReadArchive(BattlespireWorldInstall install, LevelList levels,
        CancellationToken cancellationToken)
    {
        if (install.LevelArchivePath is not { } path)
        {
            return;
        }

        ArchiveReader archive;
        try
        {
            archive = ArchiveReader.Open(path);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException
                                          or UnauthorizedAccessException)
        {
            levels.AddUnreadable(new UnreadableEntry(BattlespireWorldIds.Archive,
                BattlespireWorldInstall.LevelArchiveName,
                BattlespireWorldInstall.GameDataDirectoryName + "\\" + BattlespireWorldInstall.LevelArchiveName,
                BattlespireWorldInstall.LevelArchiveName + " does not open: " + error.Message));
            return;
        }

        using (archive)
        {
            var entries = archive.ListFiles();
            for (var index = 0; index < entries.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = entries[index];
                var detail = string.Create(CultureInfo.InvariantCulture,
                    $"{BattlespireWorldInstall.LevelArchiveName} entry {index}");
                byte[] bytes;
                try
                {
                    bytes = archive.ExtractBounded(entry, Bs6SceneFormat.MaximumSourceBytes);
                }
                catch (Exception error) when (error is IOException or InvalidDataException)
                {
                    levels.AddUnreadable(new UnreadableEntry(BattlespireWorldIds.ArchiveEntry(index), entry.Name, detail,
                        detail + " does not extract: " + error.Message));
                    continue;
                }

                if (!BattlespireWorldInstall.OpensWithLevelTag(bytes))
                {
                    continue;
                }

                levels.Add(entry.Name, BattlespireLevelOrigin.Archive, index, bytes,
                    new UnreadableEntry(BattlespireWorldIds.ArchiveEntry(index), entry.Name, detail, string.Empty));
            }
        }
    }

    /// <summary>Reads every loose level of GAMEDATA, by name.</summary>
    private static void ReadLoose(BattlespireWorldInstall install, LevelList levels,
        CancellationToken cancellationToken)
    {
        foreach (var path in install.ListLooseLevels())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path);
            var listing = new UnreadableEntry(BattlespireWorldIds.LooseEntry(name), name,
                BattlespireWorldInstall.GameDataDirectoryName + "\\" + name, string.Empty);
            byte[] bytes;
            try
            {
                bytes = BattlespireWorldInstall.ReadLooseLevel(path);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                levels.AddUnreadable(listing with { Reason = name + " does not read: " + error.Message });
                continue;
            }

            levels.Add(name, BattlespireLevelOrigin.Loose, -1, bytes, listing);
        }
    }

    /// <summary>An entry listed with no view: a level-shaped entry that does not read, or a BS6.BSA that does not open.</summary>
    /// <param name="EntryId">The entry identity.</param>
    /// <param name="Label">The entry's name.</param>
    /// <param name="Detail">Where it is.</param>
    /// <param name="Reason">Why it opens nothing.</param>
    private sealed record UnreadableEntry(string EntryId, string Label, string Detail, string Reason);

    /// <summary>The levels read so far, with their identities, and the entries that do not read.</summary>
    private sealed class LevelList
    {
        private readonly Dictionary<string, BattlespireWorldLevelSummary> _first = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _repeats = new(StringComparer.Ordinal);

        public List<BattlespireWorldLevelSummary> Levels { get; } = [];

        public List<UnreadableEntry> Unreadable { get; } = [];

        /// <summary>The first level of a stem, or null.</summary>
        public BattlespireWorldLevelSummary? First(string stem)
        {
            return _first.GetValueOrDefault(stem);
        }

        /// <summary>Reads one level-shaped entry; one <see cref="Bs6File" /> refuses is listed with the refusal.</summary>
        public void Add(string fileName, BattlespireLevelOrigin origin, int archiveIndex, byte[] bytes,
            UnreadableEntry listing)
        {
            var stem = Path.GetFileNameWithoutExtension(fileName).ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(stem))
            {
                Unreadable.Add(listing with { Reason = listing.Detail + " has no name to list it by" });
                return;
            }

            var repeat = _repeats.GetValueOrDefault(stem);
            BattlespireWorldLevelSummary level;
            try
            {
                level = BattlespireWorldLevelSummary.Read(BattlespireWorldIds.Level(stem, repeat), fileName, origin,
                    archiveIndex, repeat, bytes);
            }
            catch (InvalidDataException error)
            {
                Unreadable.Add(listing with { Reason = listing.Detail + " does not read as a level: " + error.Message });
                return;
            }

            _repeats[stem] = repeat + 1;
            _first.TryAdd(stem, level);
            Levels.Add(level);
        }

        public void AddUnreadable(UnreadableEntry entry)
        {
            Unreadable.Add(entry);
        }
    }

    /// <summary>The catalog under construction.</summary>
    private sealed class Builder(long generation, BattlespireLevelTable table)
    {
        public List<WorldCatalogGroup> Groups { get; } = [];

        public List<WorldEntry> Entries { get; } = [];

        public Dictionary<string, BattlespireWorldTarget> Targets { get; } = new(StringComparer.Ordinal);

        public void AddGroup(string id, string label)
        {
            Groups.Add(new WorldCatalogGroup(id, label));
        }

        /// <summary>A level LEVELS.TXT names: on one line, labeled by it; on several, by its stem with a child per line.</summary>
        public void AddTableLevel(BattlespireWorldLevelSummary level, List<BattlespireLevelRow> rows)
        {
            if (rows.Count == 1)
            {
                Add(LevelEntry(level, rows[0].Label, BattlespireWorldIds.TableGroup, LevelDetail(level, rows)),
                    level, rows[0]);
                return;
            }

            var parent = LevelEntry(level, level.Stem, BattlespireWorldIds.TableGroup, LevelDetail(level, rows));
            Add(parent, level, null);
            foreach (var row in rows)
            {
                Add(new WorldEntry(BattlespireWorldIds.Row(row.Line), row.Label, WorldEntryKind.Level,
                    BattlespireWorldIds.TableGroup, Capabilities(level), generation)
                {
                    ParentId = parent.Id,
                    Detail = RowDetail(row) + "; opens " + level.FileName,
                    ContentCount = parent.ContentCount,
                    Coordinates = parent.Coordinates,
                    DefaultFrame = parent.DefaultFrame
                }, level, row);
            }
        }

        public void AddMissingRow(BattlespireLevelRow row)
        {
            var reason = string.Create(CultureInfo.InvariantCulture,
                $"{BattlespireLevelTable.FileName} line {row.Line} names {row.FileName}, which the install does not hold");
            Add(new WorldEntry(BattlespireWorldIds.Row(row.Line), row.Label, WorldEntryKind.Other,
                BattlespireWorldIds.TableGroup, WorldCapabilities.None, generation)
            {
                Detail = RowDetail(row), UnavailableReason = reason
            }, null, row);
        }

        public void AddOtherLevel(BattlespireWorldLevelSummary level)
        {
            Add(LevelEntry(level, level.Repeat == 0 ? level.Stem : DisplayName(level), BattlespireWorldIds.OtherGroup,
                LevelDetail(level, [])), level, null);
        }

        public void AddUnreadable(UnreadableEntry entry)
        {
            Add(new WorldEntry(entry.EntryId, entry.Label, WorldEntryKind.Other, BattlespireWorldIds.OtherGroup,
                WorldCapabilities.None, generation)
            {
                Detail = entry.Detail, UnavailableReason = entry.Reason
            }, null, null, entry.Reason);
        }

        private WorldEntry LevelEntry(BattlespireWorldLevelSummary level, string label, string group, string detail)
        {
            return new WorldEntry(level.DocumentId, label, WorldEntryKind.Level, group, Capabilities(level),
                generation)
            {
                Detail = detail,
                ContentCount = level.Placements + level.Flats,
                Coordinates = BattlespireWorldFrame.Coordinates(level.DocumentId),
                DefaultFrame = level.Content
            };
        }

        private void Add(WorldEntry entry, BattlespireWorldLevelSummary? level, BattlespireLevelRow? row,
            string? reason = null)
        {
            Entries.Add(entry);
            Targets.Add(entry.Id, new BattlespireWorldTarget(entry.Id, level, row, reason));
        }

        private static WorldCapabilities Capabilities(BattlespireWorldLevelSummary level)
        {
            return WorldCapabilities.Map2D | (level.HasScene ? WorldCapabilities.Scene3D : WorldCapabilities.None);
        }

        /// <summary>A second level of a taken name: its stem and where it comes from.</summary>
        private static string DisplayName(BattlespireWorldLevelSummary level)
        {
            return level.Origin == BattlespireLevelOrigin.Loose
                ? level.Stem + " (loose)"
                : string.Create(CultureInfo.InvariantCulture, $"{level.Stem} (entry {level.ArchiveIndex})");
        }

        /// <summary>The level's source, its LEVELS.TXT lines, its counts and, when 2D only, why.</summary>
        private string LevelDetail(BattlespireWorldLevelSummary level, List<BattlespireLevelRow> rows)
        {
            var culture = CultureInfo.InvariantCulture;
            var parts = new List<string>(6)
            {
                level.Origin == BattlespireLevelOrigin.Archive
                    ? string.Create(culture,
                        $"{level.FileName} in {BattlespireWorldInstall.LevelArchiveName} (entry {level.ArchiveIndex}, {LevelRecord(level.ArchiveIndex)})")
                    : level.DescribeSource()
            };
            if (rows.Count == 1)
            {
                parts.Add(RowDetail(rows[0]));
            }
            else if (rows.Count > 1)
            {
                parts.Add(BattlespireLevelTable.FileName + " lines " +
                          string.Join(", ", rows.Select(row => row.Line.ToString(culture))));
            }
            else if (table.Rows.Count > 0)
            {
                parts.Add("not in " + BattlespireLevelTable.FileName);
            }

            parts.Add(string.Create(culture,
                $"{level.Placements} OBJD, {level.Lights} LITD, {level.Flats} FLAD ({level.DrawnFlats} drawn, {level.Markers} markers)"));
            if (level.Repeat > 0)
            {
                parts.Add("a later level of this name (which one GAME.EXE loads is not established)");
            }

            if (level.SceneReason is { } reason)
            {
                parts.Add("no 3D: " + reason);
            }

            return string.Join(", ", parts);
        }

        /// <summary>A LEVELS.TXT line: its number, code and the settings GAME.EXE reads.</summary>
        private static string RowDetail(BattlespireLevelRow row)
        {
            var settings = row.DescribeSettings();
            var suffix = settings.Length > 0 ? ": " + settings : string.Empty;
            return string.Create(CultureInfo.InvariantCulture,
                $"{BattlespireLevelTable.FileName} line {row.Line} ({row.Code}{suffix})");
        }
    }
}

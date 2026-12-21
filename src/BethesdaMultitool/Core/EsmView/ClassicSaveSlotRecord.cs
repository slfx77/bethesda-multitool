using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Oblivion;
using BethesdaMultitool.Core.Formats.SaveGame.Psp;
using BethesdaMultitool.Core.Formats.SaveGame.Starfield;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     A saved-game row in the Explore record tree. Selecting the row reads its current file. It is no plugin record
///     and derives from none: the tree names a row by its public FormId, EditorId and FullName, read by name.
/// </summary>
internal sealed record ClassicSaveSlotRecord(BethesdaGame Game, string SavePath)
{
    // In Skyrim and Fallout 4, 0x7C is also a load-order slot; a save row could share an identifier with a record
    // only with 125 or more full plugins loaded, and the navigation index keeps the first entry it meets.
    private const byte SaveDomain = 0x7C;

    /// <summary>The row's identifier, unique among the listed saves.</summary>
    public uint FormId { get; init; }

    /// <summary>
    ///     The save's path relative to the folder searched (the install; for Skyrim and Fallout 4 the Saves folder),
    ///     with forward slashes.
    /// </summary>
    public string? EditorId { get; init; }

    /// <summary>
    ///     The save's path relative to the folder searched (the install; for Skyrim and Fallout 4 the Saves folder),
    ///     with forward slashes: the row's name.
    /// </summary>
    public string? FullName { get; init; }

    /// <summary>
    ///     The install the row was listed from. A J2ME game's saves read the game's own names from it. It takes no part
    ///     in <see cref="MatchesSelection" />.
    /// </summary>
    public string? InstallRoot { get; init; }

    /// <summary>Tree filtering can create a new row for the same game and physical save.</summary>
    internal bool MatchesSelection(ClassicSaveSlotRecord? selected) =>
        selected is not null && selected.Game == Game && string.Equals(SavePath, selected.SavePath,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    internal static List<ClassicSaveSlotRecord> Find(BethesdaGame game, string installRoot)
    {
        // A J2ME source may be a JAR with neighboring saves or a selected save file.
        var isTravels = game is BethesdaGame.Stormhold or BethesdaGame.Dawnstar or BethesdaGame.OblivionMobile;
        var direct = game switch
        {
            BethesdaGame.OblivionMobile => ClassicOblivionMobileSaveFields.TryDescribeFreeJ2meSaveFile(installRoot)?.PrimaryPath,
            BethesdaGame.Stormhold or BethesdaGame.Dawnstar =>
                ClassicTravelsSaveFields.TryDescribeFreeJ2meSaveFile(installRoot)?.PrimaryPath,
            BethesdaGame.Oblivion when OblivionSaveFile.Probe(installRoot) != OblivionSaveFile.SaveKind.Unknown =>
                Path.GetFullPath(installRoot),
            BethesdaGame.Starfield when StarfieldSaveFile.Probe(installRoot) => Path.GetFullPath(installRoot),
            BethesdaGame.OblivionPsp => OblivionPspSaveFile.FindPayload(installRoot),
            BethesdaGame.Shadowkey when ShadowkeySaveArchive.IsSave(installRoot) => Path.GetFullPath(installRoot),
            _ => null
        };
        if (direct is { } savePath)
        {
            var name = Path.GetFileName(savePath);
            return [new ClassicSaveSlotRecord(game, savePath)
            {
                FormId = TacticsRecordIds.Assign(SaveDomain, [name]).Ids[name],
                FullName = name,
                EditorId = name
            }];
        }

        if (File.Exists(installRoot) && !isTravels)
        {
            return [];
        }

        var relativeTo = isTravels && File.Exists(installRoot)
            ? Path.GetDirectoryName(Path.GetFullPath(installRoot))!
            : installRoot;
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var path in ClassicSaveDetails.EnumeratePaths(game, installRoot))
            {
                var relative = Path.GetRelativePath(relativeTo, path).Replace('\\', '/');
                paths.TryAdd(relative, path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // An unavailable save directory does not prevent the Records tree from opening.
            Diagnostics.Logger.Instance.Warn("Could not finish listing saves in {0}: {1}", installRoot, error.Message);
        }

        var ids = TacticsRecordIds.Assign(SaveDomain, paths.Keys);
        return paths.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new ClassicSaveSlotRecord(game, entry.Value)
            {
                FormId = ids.Ids[entry.Key],
                FullName = entry.Key,
                EditorId = entry.Key,
                InstallRoot = installRoot
            }).ToList();
    }

    internal List<EsmPropertyEntry>? ReadRows(Func<string, string> localize)
    {
        var details = Game == BethesdaGame.Oblivion
            ? OblivionSaveReport.DescribeForRecords(SavePath)
            : ClassicSaveDetails.TryRead(SavePath, InstallRoot);
        return details is not null && details.Game == Game ? ToRows(details.Fields, localize) : null;
    }

    /// <summary>Large sections use the property panel's collapsed lists. Every entry remains reachable.</summary>
    internal static List<EsmPropertyEntry> ToRows(IReadOnlyList<ClassicSaveField> fields, Func<string, string> localize)
    {
        const int pageSize = 100;
        var rows = new List<EsmPropertyEntry>();
        foreach (var section in fields.GroupBy(field => field.Section))
        {
            var title = ClassicSaveDetails.DisplayLabel(section.Key, localize);
            var values = section.Select(field => new EsmPropertyEntry
            {
                Category = title,
                Name = ClassicSaveDetails.DisplayFieldName(field, localize),
                Value = field.Value
            }).ToList();
            if (values.Count <= 24)
            {
                rows.AddRange(values);
                continue;
            }

            for (var start = 0; start < values.Count; start += pageSize)
            {
                var count = Math.Min(pageSize, values.Count - start);
                rows.Add(new EsmPropertyEntry
                {
                    Category = title,
                    Name = values.Count <= pageSize ? title : $"{start + 1}–{start + count}",
                    IsExpandable = true,
                    SubItems = values.GetRange(start, count)
                });
            }
        }

        return rows;
    }
}

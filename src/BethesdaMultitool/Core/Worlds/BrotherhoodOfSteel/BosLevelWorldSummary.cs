using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     What the catalog knows of one Brotherhood of Steel level before it opens (<see cref="BosLevelWorldSummary.Read" />):
///     its directory, its record key, its long name, its level clump and whether the level can show a scene.
/// </summary>
/// <remarks>
///     <para>
///         <b>Read</b>, in order, each step refusing the level with its reason: the level file (bounded,
///         <see cref="BosLevelWorldInstall.MaximumDataFileBytes" />) holding exactly one level record
///         (<see cref="BosLevelLocator.TryReadLevelRecord" />: ALL.DDF, the 85-record master table, is not a level, and its
///         directory is no level directory either); the level clump <c>&lt;code&gt;.CLP</c> beside it; a nonempty world slot
///         (slot 0); and, on a loose tree only, the world tag as a section of the level clump, whose header and table alone
///         are read (the Assets preview's content gate; the Xbox disc's LAB_2b fails it, spec 1.2). A disc image's clump would
///         have to be read whole, 1.0 to 5.8 MB a level, so there the world is checked when the level opens and a level
///         without one is refused then, with the scene reader's own reason.
///     </para>
///     <para>
///         <b>Long name</b> (spec 1.5 and 1.6). The level's own string database, <c>&lt;code&gt;.SDB</c> beside the level
///         file, holds the record's name: the entry whose stored key is the record's key AND whose string name-hashes to it
///         (<see cref="BosNameHash" />, the hash the engine looks the record up by), so a display string filed under the key
///         is never taken. Measured 2026-10-13 (independent Python walks of both trees): the database names the record on 54
///         of 54 PS2 levels and 54 of 54 Xbox levels (LAB_2b included), and the name equals the S1 locator's two-hash long
///         name (<see cref="BosLevelLongName" />, which needs the 37 MB <c>_T</c> clump) on all 54 PS2 levels and on the 53
///         Xbox levels where that resolves. A level with no such entry is labeled by its directory code.
///     </para>
/// </remarks>
internal sealed record BosLevelWorldSummary
{
    /// <summary>The level's identity (<see cref="BosLevelWorldIds.Level" />).</summary>
    public required string Id { get; init; }

    /// <summary>Where the level lives.</summary>
    public required BosLevelDirectory Directory { get; init; }

    /// <summary>The level record's key, or null when the level file does not read as one level.</summary>
    public uint? RecordKey { get; init; }

    /// <summary>The long name the level's string database names, or null.</summary>
    public string? LongName { get; init; }

    /// <summary>The string database's tree path, or null when the level has none.</summary>
    public string? StringDatabasePath { get; init; }

    /// <summary>The level clump's tree path, or null when the level has none.</summary>
    public string? LevelClumpPath { get; init; }

    /// <summary>The world slot's tag, or 0.</summary>
    public uint WorldTag { get; init; }

    /// <summary>Whether the world tag was found in the level clump's table (a loose tree), rather than left to the open.</summary>
    public bool WorldChecked { get; init; }

    /// <summary>Why the level shows no scene, or null when it shows one.</summary>
    public string? Refusal { get; init; }

    /// <summary>Whether the level can show a scene.</summary>
    public bool HasScene => Refusal is null;

    /// <summary>
    ///     The catalog label: the long name and the directory code, <c>CRATER_1 (CRTR_1)</c>; the long name alone when the two
    ///     differ only in case (<c>BAR</c>, <c>t_gaz</c>); the code when no long name is known.
    /// </summary>
    public string Label
    {
        get
        {
            if (LongName is not { } longName)
            {
                return Directory.Code;
            }

            return longName.Equals(Directory.Code, StringComparison.OrdinalIgnoreCase)
                ? longName
                : longName + " (" + Directory.Code + ")";
        }
    }

    /// <summary>Reads what the catalog needs of a level (see the type remarks).</summary>
    /// <param name="install">The install.</param>
    /// <param name="level">The level directory.</param>
    /// <param name="cancellationToken">Checked between reads.</param>
    /// <returns>The summary.</returns>
    public static BosLevelWorldSummary Read(BosLevelWorldInstall install, BosLevelDirectory level,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(level);
        var culture = CultureInfo.InvariantCulture;
        var id = BosLevelWorldIds.Level(level);
        var fileName = Path.GetFileName(level.DataFilePath);
        var dataFile = install.ReadBounded(level.DataFilePath, BosLevelWorldInstall.MaximumDataFileBytes, out var reason);
        if (dataFile is null)
        {
            return new BosLevelWorldSummary { Id = id, Directory = level, Refusal = reason };
        }

        if (!BosLevelLocator.TryReadLevelRecord(dataFile, fileName, out var record, out reason))
        {
            return new BosLevelWorldSummary { Id = id, Directory = level, Refusal = reason };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (longName, databasePath) = ReadLongName(install, level, record.Key);
        var clumpName = level.Code + ".clp";
        var clumpPath = install.Sibling(level, clumpName);
        var worldTag = record.Slots[BosLevelRecord.WorldSlot].Tag;
        var summary = new BosLevelWorldSummary
        {
            Id = id, Directory = level, RecordKey = record.Key, LongName = longName,
            StringDatabasePath = databasePath, LevelClumpPath = clumpPath, WorldTag = worldTag
        };
        if (clumpPath is null)
        {
            return summary with
            {
                Refusal = string.Create(culture,
                    $"{level.Code}.CLP: not found beside {fileName}; the level's world is a section of its own clump")
            };
        }

        if (worldTag == 0)
        {
            return summary with
            {
                Refusal = string.Create(culture, $"{fileName}: the level record's world slot (slot 0) is empty")
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (install.IsDiscImage)
        {
            return summary;
        }

        var clumpFile = Path.GetFileName(clumpPath);
        using var stream = install.TryOpenSeekable(clumpPath);
        if (stream is null)
        {
            return summary with { Refusal = clumpFile + ": listed beside the level file but does not open" };
        }

        BosClumpFile clump;
        try
        {
            if (!BosClumpFile.TryOpen(stream, clumpFile, out clump, out var error))
            {
                return summary with { Refusal = error };
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return summary with { Refusal = clumpFile + ": " + failure.Message };
        }

        return clump.TryFind(worldTag, out _)
            ? summary with { WorldChecked = true }
            : summary with
            {
                WorldChecked = true,
                Refusal = string.Create(culture,
                    $"{fileName}: the level record's world (slot 0, tag 0x{worldTag:X8}) is not a section of " +
                    $"{clumpFile}, so the level has no world to draw")
            };
    }

    /// <summary>The record's name from the level's string database (see the type remarks), and the database's path.</summary>
    private static (string? LongName, string? DatabasePath) ReadLongName(BosLevelWorldInstall install,
        BosLevelDirectory level, uint key)
    {
        if (install.Sibling(level, level.Code + ".sdb") is not { } path)
        {
            return (null, null);
        }

        var bytes = install.ReadBounded(path, BosLevelWorldInstall.MaximumStringDatabaseBytes, out _);
        if (bytes is null || !BosStringDatabase.TryParse(bytes, Path.GetFileName(path), out var database, out _))
        {
            return (null, path);
        }

        foreach (var entry in database.Entries)
        {
            if (entry.Hash == key && BosNameHash.Names(entry.Value, key))
            {
                return (entry.Value, path);
            }
        }

        return (null, path);
    }
}

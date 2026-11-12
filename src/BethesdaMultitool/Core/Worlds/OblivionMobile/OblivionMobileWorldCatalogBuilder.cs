using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity, also the level's document and frame identity.</param>
/// <param name="Level">The level the entry opens, or null for a listing.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record OblivionMobileWorldTarget(string EntryId, OblivionMobileWorldLevel? Level, string? UnavailableReason);

/// <summary>A built Oblivion mobile world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Levels">Every level, by key (lower-case stem).</param>
/// <param name="UnreadableScripts">The scripts that do not read, in name order (none on retail).</param>
internal sealed record OblivionMobileWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, OblivionMobileWorldTarget> Targets,
    IReadOnlyDictionary<string, OblivionMobileWorldLevel> Levels,
    IReadOnlyList<string> UnreadableScripts);

/// <summary>
///     Builds the Oblivion mobile world catalog: one entry per <c>.jtm</c> tile map in the install, under one root group,
///     2D only.
/// </summary>
/// <remarks>
///     <para>
///         <b>Reading.</b> Every <c>.scr</c> script is read first (<see cref="OblivionMobileScript" />), because the pairing
///         a level's tile art needs is in the scripts, not the level (<see cref="OblivionMobileAtlasPairing" />, the index the
///         record source and the classic 2D pane use); then every <c>.jtm</c> (<see cref="OblivionMobileTileMap" />) and the
///         atlas each is paired with (<see cref="OblivionMobileAtlas" />), each atlas once. A script that does not read is
///         skipped and named in the reason of any level left without an atlas. All of it is BIG-endian.
///     </para>
///     <para>
///         <b>Order.</b> By stem, in natural order (l01_1, l01_r, l02_1 and on to l14_1; the China 2007-9-10 build's
///         end_1 sorts first). The game stores no level order: a
///         level is entered when a script's <c>LOADMAP</c> runs, and a walk of the <c>LOADSCR</c> chain from
///         <c>startup.scr</c> reaches l03_1 before l02_1 and interleaves the shared rooms (l13_clrl, l14_1, l06_a, l06_b)
///         with the story levels. The stems number the twelve story levels the game's own help text counts ("12 levels that
///         follow along the storyline", <c>lang_0.txt</c> id 574), so stem order is their story order.
///     </para>
///     <para>
///         <b>Entries.</b> Identity <c>oblivion-mobile/level/STEM</c> (<see cref="OblivionMobileWorldIds" />); kind Level;
///         Map2D only (Oblivion mobile is a two-dimensional game: no entry ever offers a 3D view). The label is the stem: no
///         string of the game names a level (the <c>lang_N.txt</c> tables hold menus, items, help and dialogue; place names
///         occur only inside dialogue and two travel choices, "To Bruma" and "To Imperial City"). The detail names the
///         <c>.jtm</c>, its size in cells and its layer count, the atlas it draws with, its live object tiles and half-cell
///         blockers, the scripts that load it, its <c>OMAP</c> FormID (the record Explore's records list shows), the tiles
///         it places in stored sheet colors when there are any (below) and, for a level without tile art, why.
///         <c>ContentCount</c> is the live object tiles; <c>DefaultFrame</c> the grid's diamond box. A level whose
///         <c>.jtm</c> does not read is listed with its reason (<c>UnavailableReason</c>).
///     </para>
///     <para>
///         <b>Stored sheet colors.</b> The China 2007-9-10 image loader applies an atlas entry's palette pairs (find RGB,
///         replace RGB) to its sheet's PNG palette before cutting tiles; this app does not apply them and draws those tiles
///         in the sheet's stored colors. The detail says so only for a level that places such a tile, and counts them over
///         every tile layer: "tiles in stored sheet colors N (P palette pairs not applied)". No English or China 2007-9-20
///         atlas carries a pair.
///     </para>
/// </remarks>
internal static class OblivionMobileWorldCatalogBuilder
{
    /// <summary>The label of the one root group.</summary>
    public const string LevelsGroupLabel = "Levels";

    /// <summary>The tile map extension.</summary>
    public const string TileMapExtension = ".jtm";

    /// <summary>The script extension.</summary>
    public const string ScriptExtension = ".scr";

    /// <summary>Builds the catalog.</summary>
    /// <param name="install">The install.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="cancellationToken">Cancels between files.</param>
    /// <returns>The catalog and its targets.</returns>
    public static OblivionMobileWorldCatalogResult Build(OblivionMobileWorldInstall install, long generation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var scripts = new List<OblivionMobileScript>();
        var unreadable = new List<string>();
        foreach (var name in install.Names(ScriptExtension))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryReadScript(install, name) is { } script)
            {
                scripts.Add(script);
            }
            else
            {
                unreadable.Add(name);
            }
        }

        var pairing = OblivionMobileAtlasPairing.Build(scripts);
        var loadedBy = LoadedBy(scripts);
        var atlases = new Dictionary<string, (OblivionMobileAtlas? Atlas, string? Reason)>(StringComparer.OrdinalIgnoreCase);
        var levels = new Dictionary<string, OblivionMobileWorldLevel>(StringComparer.Ordinal);
        foreach (var name in install.Names(TileMapExtension))
        {
            cancellationToken.ThrowIfCancellationRequested();
            // The install's names are unique ignoring case, so two levels share a key only through an exotic casing; the
            // first in name order keeps it.
            var level = ReadLevel(install, name, Path.GetFileNameWithoutExtension(name), pairing, loadedBy, atlases,
                unreadable);
            levels.TryAdd(level.Key, level);
        }

        var groups = new List<WorldCatalogGroup> { new(OblivionMobileWorldIds.LevelsGroup, LevelsGroupLabel) };
        var entries = new List<WorldEntry>(levels.Count);
        var targets = new Dictionary<string, OblivionMobileWorldTarget>(StringComparer.Ordinal);
        foreach (var level in levels.Values.OrderBy(static level => level.Stem, NaturalStringComparer.OrdinalIgnoreCase)
                     .ThenBy(static level => level.Key, StringComparer.Ordinal))
        {
            var entry = Entry(level, generation);
            entries.Add(entry);
            targets.Add(entry.Id,
                new OblivionMobileWorldTarget(entry.Id, level.HasMap ? level : null, entry.UnavailableReason));
        }

        return new OblivionMobileWorldCatalogResult(new WorldCatalog(generation, groups, entries), targets, levels,
            unreadable);
    }

    /// <summary>The entry of one level (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The entry.</returns>
    public static WorldEntry Entry(OblivionMobileWorldLevel level, long generation)
    {
        ArgumentNullException.ThrowIfNull(level);
        var id = OblivionMobileWorldIds.Level(level.Key);
        if (level.Map is not { } map)
        {
            return new WorldEntry(id, level.Stem, WorldEntryKind.Level, OblivionMobileWorldIds.LevelsGroup,
                WorldCapabilities.None, generation)
            {
                Detail = Detail(level),
                UnavailableReason = level.Refusal
            };
        }

        return new WorldEntry(id, level.Stem, WorldEntryKind.Level, OblivionMobileWorldIds.LevelsGroup,
            WorldCapabilities.Map2D, generation)
        {
            Detail = Detail(level),
            ContentCount = level.LiveTiles,
            Coordinates = OblivionMobileWorldFrame.Coordinates(level.Key),
            DefaultFrame = OblivionMobileWorldFrame.GridBounds(map.Width, map.Height)
        };
    }

    /// <summary>The detail text of a level (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <returns>The detail.</returns>
    public static string Detail(OblivionMobileWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>(8) { level.FileName };
        if (level.Map is { } map)
        {
            parts.Add(string.Create(culture, $"{map.Width} x {map.Height} cells, {map.LayerCount} layers"));
            if (level.Atlas is not null)
            {
                parts.Add("atlas " + level.AtlasName);
            }

            parts.Add(string.Create(culture, $"live object tiles {level.LiveTiles}"));
            parts.Add(string.Create(culture, $"half-cell blockers {level.HalfBlockers}"));
            if (level.LoadedBy.Count > 0)
            {
                parts.Add("loaded by " + string.Join(" ", level.LoadedBy));
            }
        }

        parts.Add(string.Create(culture, $"{OblivionMobileRecordSource.TileMapRecordType} 0x{level.FormId:X8}"));
        if (level.Map is { } drawn && level.Atlas is { PairedTileIds.Count: > 0 } recolored)
        {
            var stored = StoredColorTiles(drawn, recolored.PairedTileIds);
            if (stored > 0)
            {
                parts.Add(string.Create(culture,
                    $"tiles in stored sheet colors {stored} ({recolored.PairCount} palette pairs not applied)"));
            }
        }

        if (level.HasMap && level.ArtReason is { } reason)
        {
            parts.Add("no tile art: " + reason);
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    ///     The placed tiles of every tile layer whose id the atlas cuts from an entry with palette pairs: the tiles the
    ///     China 2007-9-10 engine draws through the entry's palette pairs (all recolored on the five retail levels) and
    ///     this app draws in the sheet's stored colors.
    /// </summary>
    private static int StoredColorTiles(OblivionMobileTileMap map, IReadOnlySet<byte> pairedTileIds)
    {
        var count = 0;
        foreach (var layer in map.TileLayers)
        {
            foreach (var id in layer)
            {
                if (id != 0 && pairedTileIds.Contains(id))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>Reads one level (see <see cref="OblivionMobileWorldLevel" />).</summary>
    private static OblivionMobileWorldLevel ReadLevel(OblivionMobileWorldInstall install, string name, string stem,
        Dictionary<string, SortedSet<string>> pairing, Dictionary<string, List<string>> loadedBy,
        Dictionary<string, (OblivionMobileAtlas? Atlas, string? Reason)> atlases, List<string> unreadableScripts)
    {
        var users = loadedBy.TryGetValue(name, out var found) ? found : [];
        var bytes = install.Read(name);
        if (bytes is null)
        {
            return new OblivionMobileWorldLevel(stem, name, null,
                name + " does not read (absent, not extractable, or larger than " +
                OblivionMobileWorldInstall.MaximumFileBytes.ToString(CultureInfo.InvariantCulture) + " bytes)",
                null, null, null, users);
        }

        OblivionMobileTileMap map;
        try
        {
            map = OblivionMobileTileMap.Parse(bytes, name);
        }
        catch (InvalidDataException error)
        {
            return new OblivionMobileWorldLevel(stem, name, null,
                "does not read as an Oblivion mobile tile map: " + error.Message, null, null, null, users);
        }

        if (!pairing.TryGetValue(name, out var paired) || paired.Count == 0)
        {
            var reason = "no script loads " + name + ", so its atlas is unknown (a .jtm never names its atlas)";
            if (unreadableScripts.Count > 0)
            {
                reason += "; scripts that do not read: " + string.Join(", ", unreadableScripts);
            }

            return new OblivionMobileWorldLevel(stem, name, map, null, null, null, reason, users);
        }

        if (paired.Count > 1)
        {
            return new OblivionMobileWorldLevel(stem, name, map, null, null, null,
                "the scripts pair " + name + " with more than one atlas (" + string.Join(", ", paired) + ")", users);
        }

        var atlasName = paired.First();
        if (!atlases.TryGetValue(atlasName, out var atlas))
        {
            atlas = ReadAtlas(install, atlasName);
            atlases.Add(atlasName, atlas);
        }

        return new OblivionMobileWorldLevel(stem, name, map, null, atlasName, atlas.Atlas, atlas.Reason, users);
    }

    /// <summary>Reads an atlas, or says why it does not read.</summary>
    private static (OblivionMobileAtlas? Atlas, string? Reason) ReadAtlas(OblivionMobileWorldInstall install,
        string atlasName)
    {
        if (!install.Contains(atlasName))
        {
            return (null, "the install lacks " + atlasName + ", the atlas the scripts pair it with");
        }

        if (install.Read(atlasName) is not { } bytes)
        {
            return (null, atlasName + " does not read (not extractable, or larger than " +
                          OblivionMobileWorldInstall.MaximumFileBytes.ToString(CultureInfo.InvariantCulture) +
                          " bytes)");
        }

        try
        {
            return (OblivionMobileAtlas.Parse(bytes, atlasName), null);
        }
        catch (InvalidDataException error)
        {
            return (null, atlasName + " does not read as an Oblivion mobile atlas: " + error.Message);
        }
    }

    /// <summary>Reads a script, or returns null when it does not read.</summary>
    private static OblivionMobileScript? TryReadScript(OblivionMobileWorldInstall install, string name)
    {
        if (install.Read(name) is not { } bytes)
        {
            return null;
        }

        try
        {
            return OblivionMobileScript.Parse(bytes, name);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The scripts that load each tile map (by its bare name, ignoring case), in script name order.</summary>
    private static Dictionary<string, List<string>> LoadedBy(List<OblivionMobileScript> scripts)
    {
        var index = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var script in scripts)
        {
            foreach (var tileMap in script.Maps.Select(static reference =>
                         OblivionMobileAtlasPairing.FileNameOf(reference.TileMap)))
            {
                if (!index.TryGetValue(tileMap, out var users))
                {
                    users = [];
                    index[tileMap] = users;
                }

                if (!users.Contains(script.Name, StringComparer.OrdinalIgnoreCase))
                {
                    users.Add(script.Name);
                }
            }
        }

        return index;
    }
}

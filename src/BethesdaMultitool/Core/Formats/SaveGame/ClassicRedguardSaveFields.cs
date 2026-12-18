using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     The fields of a Redguard save (<see cref="RedguardSaveGame" />) for the CLI's <c>save decode</c> and
///     <c>save report</c> and Explore's save slots. The names come from the install the save sits in, read as RG.EXE
///     reads them: the world's map from <c>WORLD.INI</c>, a flag's name from its line of <c>SOUP386.DEF</c>'s
///     <c>[flags]</c> section (<see cref="RedguardScriptNames.Flags" />), an item's name from its
///     <c>ITEM.INI</c> <c>name[x]</c> label in the text database; a saved object is named by its map's placement
///     (<see cref="ObjectFields" />); the map state is summed up by <see cref="MapFields" />. A save outside an
///     install shows numbers. Its two pictures are drawn in the palette <c>WORLD.INI</c> names for the save's world.
/// </summary>
internal static class ClassicRedguardSaveFields
{
    /// <summary>The folder RG.EXE keeps its slots in, under the data root.</summary>
    public const string SaveFolderName = "SAVEGAME";

    /// <summary>
    ///     The saves of a Redguard install: <c>SAVEGAME\SAVEGAME.nnn\SAVEGAME.SAV</c> for every slot folder RG.EXE can
    ///     name (0x9B7AE formats the slot as three digits, 000 to 999), in slot order.
    /// </summary>
    /// <param name="installRoot">The data root (holding <c>WORLD.INI</c>) or a folder that resolves to one.</param>
    /// <returns>The save files.</returns>
    public static IEnumerable<string> EnumeratePaths(string installRoot)
    {
        if (!Directory.Exists(installRoot))
        {
            return [];
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installRoot));
        var resolution = GameSourceResolver.ResolveFolder(root, CancellationToken.None);
        if (resolution.InstallRoot is { } resolved)
        {
            if (resolution.Game != BethesdaGame.Redguard)
            {
                return [];
            }

            root = resolved;
        }

        if (HostPath.TryResolveExisting(root, SaveFolderName) is not { } folder || !Directory.Exists(folder))
        {
            return [];
        }

        var saves = new SortedDictionary<int, string>();
        foreach (var slot in Directory.EnumerateDirectories(folder))
        {
            var name = Path.GetFileName(slot);
            if (name.Length == 12 && name.StartsWith("SAVEGAME.", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(name.AsSpan(9), NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
                HostPath.TryResolveExisting(slot, RedguardSaveGame.FileName) is { } save && File.Exists(save))
            {
                saves.TryAdd(number, save);
            }
        }

        return saves.Values;
    }

    /// <summary>The fields of a Redguard save file or slot folder, or null when it is not one.</summary>
    /// <param name="path">A <c>SAVEGAME.SAV</c> or the slot folder holding it.</param>
    /// <returns>The fields, or null.</returns>
    /// <exception cref="InvalidDataException">The file begins as a Redguard save but breaks the format.</exception>
    public static ClassicSaveDetails? TryRead(string path)
    {
        if (Directory.Exists(path))
        {
            path = HostPath.TryResolveExisting(path, RedguardSaveGame.FileName) ?? string.Empty;
        }

        if (!File.Exists(path))
        {
            return null;
        }

        path = Path.GetFullPath(path);
        byte[] bytes;
        using (var stream = File.OpenRead(path))
        {
            Span<byte> prefix = stackalloc byte[4];
            if (stream.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false) < prefix.Length ||
                !RedguardSaveGame.HasSignature(prefix))
            {
                return null;
            }

            bytes = new byte[checked((int)stream.Length)];
            stream.Position = 0;
            stream.ReadExactly(bytes);
        }

        var save = RedguardSaveGame.Parse(bytes, Path.GetFileName(path));
        var dataRoot = DataRootOf(path);
        var fields = Fields(save, dataRoot);
        var (picture, screen) = Pictures(save, dataRoot, fields);
        return new ClassicSaveDetails(BethesdaGame.Redguard, path, fields) { Picture = picture, Screen = screen };
    }

    /// <summary>The fields of a read save, named through the install at <paramref name="dataRoot" />.</summary>
    /// <param name="save">The save.</param>
    /// <param name="dataRoot">The data root holding WORLD.INI, or null.</param>
    /// <returns>The fields.</returns>
    internal static List<ClassicSaveField> Fields(RedguardSaveGame save, string? dataRoot)
    {
        var fields = new List<ClassicSaveField>
        {
            new("Save", "Name", save.Name),
            new("Save", "Game version", save.Version),
            new("Save", "Map version",
                FormattableString.Invariant($"{save.MapVersionMajor}.{save.MapVersionMinor}")),
            new("Location", "World", Number(save.World))
        };

        if (dataRoot is not null && WorldOf(dataRoot, save.World)?.MapPath is { } map)
        {
            fields.Add(new("Location", "Map", map));
        }

        if (save.Objects?.FirstOrDefault(static item => item.Id == RedguardSaveObject.PlayerId) is { } player)
        {
            fields.Add(new("Location", "Player", Place(player)));
        }

        if (save.Items is { } items)
        {
            var labels = dataRoot is null ? null : ItemLabels(dataRoot);
            using var names = dataRoot is null ? null : ItemNames.Open(dataRoot);
            string NameOf(int index)
            {
                var label = labels?.GetValueOrDefault(index);
                return (label is null ? null : names?.Find(label)) ?? label ??
                       string.Create(CultureInfo.InvariantCulture, $"Item {index}");
            }

            foreach (var item in items.Where(static item => item.PlayerTotal != 0))
            {
                fields.Add(new("Inventory", NameOf(item.Index), Number(item.PlayerTotal), IsSourceName: true));
            }

            if (save.SelectedItem is { } selected && selected >= 0)
            {
                fields.Add(new("Inventory", "Selected item", NameOf(selected)));
            }
        }

        if (save.FlagValues.Count > 0)
        {
            var flagNames = dataRoot is null ? null : FlagNames(dataRoot);
            for (var i = 0; i < save.FlagValues.Count; i++)
            {
                if (save.FlagValues[i] == 0)
                {
                    continue;
                }

                var name = flagNames is not null && i < flagNames.Count
                    ? flagNames[i]
                    : string.Create(CultureInfo.InvariantCulture, $"Flag {i}");
                fields.Add(new("Global flags", name, Number(save.FlagValues[i]), IsSourceName: true));
            }
        }

        IReadOnlyList<RedguardRgmPlacement>? placements = null;
        if (save.Objects is { } objects)
        {
            placements = dataRoot is null ? null : PlacementsOf(dataRoot, save.World, fields);
            fields.AddRange(ObjectFields(objects, placements));
        }

        fields.AddRange(MapFields(save.Map, save.Objects, placements));
        return fields;
    }

    /// <summary>
    ///     A row for every saved object but the player, in the save's order: where it is and its heading. An object is
    ///     named by the one <c>MPOB</c> placement of the save's map whose position is where it started (<c>+0xBE</c>):
    ///     BMT's rule, not RG.EXE's, which finds a map object by its slot (0x9E145). In both Steam saves 26 of the 29
    ///     objects start at exactly one placement, each with that placement's rotation as its start angles, where the
    ///     triples one word before or after match none (RG-SAVE-OBJECTS). The second player object is named as
    ///     OpenPlayer opens it; any other object is "Object" and its id.
    /// </summary>
    /// <param name="objects">The save's objects.</param>
    /// <param name="placements">The map's placements, or null.</param>
    /// <returns>The rows.</returns>
    internal static IEnumerable<ClassicSaveField> ObjectFields(IReadOnlyList<RedguardSaveObject> objects,
        IReadOnlyList<RedguardRgmPlacement>? placements)
    {
        var byStart = ByStart(placements);
        foreach (var item in objects.Where(static item => item.Id != RedguardSaveObject.PlayerId))
        {
            yield return new("Objects", ObjectName(item, byStart), Place(item), IsSourceName: true);
        }
    }

    /// <summary>
    ///     The map state's rows (<see cref="RedguardSaveMap" />): the current camera view by its SYSTEM.INI name and
    ///     the object it follows, named as the saved objects are; the running shell scripts by name; how many map
    ///     grids, code objects, ropes and families are saved. A part the save does not hold, and a rope or family
    ///     count of none, has no row.
    /// </summary>
    /// <param name="map">The save's map state.</param>
    /// <param name="objects">The save's objects, or null.</param>
    /// <param name="placements">The map's placements, or null.</param>
    /// <returns>The rows.</returns>
    internal static IEnumerable<ClassicSaveField> MapFields(RedguardSaveMap map,
        IReadOnlyList<RedguardSaveObject>? objects, IReadOnlyList<RedguardRgmPlacement>? placements)
    {
        const string section = "Map state";
        if (map is { CameraTargets: not null, CurrentCamera: { } current })
        {
            yield return new(section, "Camera view",
                current >= 0 && current < RedguardSaveMap.CameraViews.Count &&
                RedguardSaveMap.CameraViews[current] is { } view
                    ? string.Create(CultureInfo.InvariantCulture, $"{view} (camera {current})")
                    : string.Create(CultureInfo.InvariantCulture, $"Camera {current}"));
        }

        if (map.CurrentCameraTarget is { } target && target != RedguardSaveMap.NoObject)
        {
            yield return new(section, "Camera target", TargetName(target, objects, ByStart(placements)));
        }

        if (map.Shells is { Count: > 0 } shells)
        {
            yield return new(section, "Shell scripts", string.Join(", ", shells.Select(static shell => shell.Name)));
        }

        if (map.GridsInUse is { } grids and > 0)
        {
            yield return new(section, "Map grids", Number(grids));
        }

        if (map.CodeObjects is { Count: > 0 } codes)
        {
            yield return new(section, "Code objects", Number(codes.Count));
        }

        if (map.Ropes is { } ropes and > 0)
        {
            yield return new(section, "Ropes", Number(ropes));
        }

        if (map.FamilyObjects?.Count(static id => id != RedguardSaveMap.NoObject) is { } families and > 0)
        {
            yield return new(section, "Families", Number(families));
        }
    }

    /// <summary>
    ///     An object id of the map state (0x9E285's: -2 the player, -3 the second player object, otherwise a saved
    ///     object's id) by the name its saved object has, or "Object" and the id when the save holds no such object.
    /// </summary>
    private static string TargetName(int id, IReadOnlyList<RedguardSaveObject>? objects,
        Dictionary<RedguardRgmVector, List<RedguardRgmPlacement>>? byStart)
    {
        if (id == RedguardSaveObject.PlayerId)
        {
            return RedguardSaveObject.PlayerName;
        }

        return objects?.FirstOrDefault(item => item.Id == id) is { } item
            ? ObjectName(item, byStart)
            : string.Create(CultureInfo.InvariantCulture, $"Object {id}");
    }

    private static Dictionary<RedguardRgmVector, List<RedguardRgmPlacement>>? ByStart(
        IReadOnlyList<RedguardRgmPlacement>? placements) =>
        placements?.GroupBy(static placement => placement.Position)
            .ToDictionary(static group => group.Key, static group => group.ToList());

    private static string ObjectName(RedguardSaveObject item,
        Dictionary<RedguardRgmVector, List<RedguardRgmPlacement>>? byStart)
    {
        if (item.Id == RedguardSaveObject.SecondPlayerId)
        {
            return RedguardSaveObject.SecondPlayerName;
        }

        return byStart?.GetValueOrDefault(item.Start) is [var placement]
            ? string.Create(CultureInfo.InvariantCulture, $"{placement.ObjectName} (MPOB row {placement.Index})")
            : string.Create(CultureInfo.InvariantCulture, $"Object {item.Id}");
    }

    /// <summary>Where an object is in world units and its heading in degrees, two decimals at most.</summary>
    private static string Place(RedguardSaveObject item) =>
        $"x {Units(item.Position.X)}, y {Units(item.Position.Y)}, z {Units(item.Position.Z)}, " +
        $"facing {Degrees(item.Angles.Y)}\u00B0";

    private static string Units(int stored)
    {
        var units = Math.Round(stored / (double)RedguardRgmFile.UnitsPerWorldUnit, 2, MidpointRounding.AwayFromZero);
        // A small negative position rounds to negative zero, which would print as "-0".
        return (units == 0 ? 0 : units).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string Degrees(int angle) =>
        Math.Round(angle * 360.0 / RedguardSaveObject.AnglesPerTurn, 2, MidpointRounding.AwayFromZero)
            .ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>
    ///     The <c>MPOB</c> placements of the map <c>WORLD.INI</c> names for the world; null, with a reader row when the
    ///     map is there but cannot be read, when there are none to read.
    /// </summary>
    private static IReadOnlyList<RedguardRgmPlacement>? PlacementsOf(string dataRoot, int world,
        List<ClassicSaveField> fields)
    {
        if (WorldOf(dataRoot, world)?.MapPath is not { } map ||
            HostPath.TryResolveExisting(dataRoot, map) is not { } file || !File.Exists(file))
        {
            return null;
        }

        try
        {
            return RedguardRgmFile.Parse(File.ReadAllBytes(file), Path.GetFileName(file)).Placements;
        }
        catch (InvalidDataException)
        {
            fields.Add(new("Reader", "Objects", map + " cannot be read, so the saved objects are not named."));
            return null;
        }
    }

    /// <summary>
    ///     The data root a save belongs to: the folder above its slot's <c>SAVEGAME</c> folder, when it holds
    ///     <c>WORLD.INI</c>.
    /// </summary>
    /// <param name="savePath">The save file.</param>
    /// <returns>The data root, or null.</returns>
    internal static string? DataRootOf(string savePath)
    {
        var slot = Path.GetDirectoryName(savePath);
        var folder = slot is null ? null : Path.GetDirectoryName(slot);
        var root = folder is null ? null : Path.GetDirectoryName(folder);
        return root is not null && HostPath.TryResolveExisting(root, RedguardWorldIni.FileName) is { } registry &&
               File.Exists(registry)
            ? root
            : null;
    }

    private static RedguardWorld? WorldOf(string dataRoot, int world)
    {
        var registry = HostPath.TryResolveExisting(dataRoot, RedguardWorldIni.FileName);
        return registry is null
            ? null
            : RedguardWorldIni.Parse(File.ReadAllText(registry, Encoding.Latin1)).Worlds
                .FirstOrDefault(entry => entry.Index == world);
    }

    /// <summary>
    ///     The save's thumbnail and screen as RG.EXE drew them: their indices under the palette <c>WORLD.INI</c> names
    ///     for the save's world (<c>world_palette[n]</c>), the palette live when the game saved, as the <c>.COL</c>
    ///     stores it (the game loads it shifted right 2 into the 6-bit DAC). Nulls, with a reader field, when the save
    ///     sits in no install or its world names no palette that can be read.
    /// </summary>
    private static (SaveScreenshot? Picture, SaveScreenshot? Screen) Pictures(RedguardSaveGame save,
        string? dataRoot, List<ClassicSaveField> fields)
    {
        if (save.Thumbnail is null && save.Screen is null)
        {
            return (null, null);
        }

        if (dataRoot is not null && WorldOf(dataRoot, save.World)?.PalettePath is { } declared &&
            HostPath.TryResolveExisting(dataRoot, declared) is { } file && File.Exists(file))
        {
            try
            {
                var palette = Palette.LoadDaggerfallCol(File.ReadAllBytes(file));
                return (
                    Draw(save.Thumbnail, RedguardSaveGame.ThumbnailWidth, RedguardSaveGame.ThumbnailHeight, palette),
                    Draw(save.Screen, RedguardSaveGame.ScreenWidth, RedguardSaveGame.ScreenHeight, palette));
            }
            catch (InvalidDataException)
            {
                fields.Add(new("Reader", "Picture",
                    string.Create(CultureInfo.InvariantCulture,
                        $"{declared}, the palette WORLD.INI names for world {save.World}, is not a .COL palette,") +
                    " so the save's pictures are not drawn."));
                return (null, null);
            }
        }

        fields.Add(new("Reader", "Picture", string.Create(CultureInfo.InvariantCulture,
            $"No WORLD.INI palette for world {save.World} beside the save, so the save's pictures are not drawn.")));
        return (null, null);
    }

    private static SaveScreenshot? Draw(byte[]? indices, int width, int height, Palette palette) =>
        indices is null ? null : SaveScreenshot.FromIndices(width, height, indices, width, palette);

    private static IReadOnlyList<string>? FlagNames(string dataRoot) =>
        HostPath.TryResolveExisting(dataRoot, @"soup386\SOUP386.DEF") is { } definitions && File.Exists(definitions)
            ? RedguardScriptNames.Parse(File.ReadAllText(definitions, Encoding.Latin1)).Flags
            : null;

    /// <summary>
    ///     Each item's <c>name[x]</c> label in <c>ITEM.INI</c>'s <c>[items]</c> section: RG.EXE packs the value's
    ///     first four characters into the item (0x5EA68..0x5EAC8) and looks the text up by them.
    /// </summary>
    private static Dictionary<int, string>? ItemLabels(string dataRoot)
    {
        if (HostPath.TryResolveExisting(dataRoot, "ITEM.INI") is not { } file || !File.Exists(file))
        {
            return null;
        }

        var labels = new Dictionary<int, string>();
        var inItems = false;
        foreach (var raw in File.ReadLines(file, Encoding.Latin1))
        {
            var line = raw.Split(';', 2)[0].Trim();
            if (line.StartsWith('['))
            {
                inItems = line.Equals("[items]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inItems && RedguardWorldIni.IndexedKey().Match(line) is { Success: true } match &&
                match.Groups[1].Value.Equals("name", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
                match.Groups[3].Value.Length >= 4)
            {
                labels[id] = match.Groups[3].Value[..4];
            }
        }

        return labels;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The install's text database, read one label at a time through its index.</summary>
    private sealed class ItemNames : IDisposable
    {
        private readonly string _name;
        private readonly FileStream _stream;

        private ItemNames(string name, FileStream stream)
        {
            _name = name;
            _stream = stream;
        }

        public void Dispose() => _stream.Dispose();

        public static ItemNames? Open(string dataRoot)
        {
            var name = RedguardSystemIni.TextDatabaseName(dataRoot);
            return HostPath.TryResolveExisting(dataRoot, name) is { } path && File.Exists(path)
                ? new ItemNames(name, new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                : null;
        }

        public string? Find(string label) =>
            RedguardRtxFile.ReadLine(_stream, _name, label)?.Entry.Text is { Length: > 0 } text ? text : null;
    }
}

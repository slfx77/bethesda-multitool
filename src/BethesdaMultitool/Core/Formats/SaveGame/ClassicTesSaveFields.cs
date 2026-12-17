using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Worlds.Daggerfall;

namespace BethesdaMultitool.Core.Formats.SaveGame;

internal static class ClassicTesSaveFields
{
    public static IEnumerable<string> EnumeratePaths(BethesdaGame game, string installRoot)
    {
        if (game is not (BethesdaGame.Arena or BethesdaGame.Daggerfall or BethesdaGame.Battlespire) ||
            !Directory.Exists(installRoot))
        {
            yield break;
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installRoot));
        var leaf = Path.GetFileName(root);
        if ((game == BethesdaGame.Daggerfall && leaf.Equals("ARENA2", StringComparison.OrdinalIgnoreCase)) ||
            (game == BethesdaGame.Battlespire && leaf.Equals("GAMEDATA", StringComparison.OrdinalIgnoreCase)))
        {
            root = Path.GetDirectoryName(root)!;
        }

        // Resolve original retail wrappers (e.g. DF/DAGGER) through the same layout table as Explore.
        var resolution = GameSourceResolver.ResolveFolder(root, CancellationToken.None);
        if (resolution.InstallRoot is { } resolved)
        {
            if (resolution.Game != game)
            {
                yield break;
            }

            root = resolved;
        }

        var count = game == BethesdaGame.Daggerfall ? 6 : 10;
        for (var slot = 0; slot < count; slot++)
        {
            // Arena's .64 working copy is outside the ten user slots. It can still be opened explicitly.
            var relative = game == BethesdaGame.Arena
                ? FormattableString.Invariant($"SAVEGAME.{slot:D2}")
                : Path.Combine(FormattableString.Invariant($"SAVE{slot}"), DaggerfallSaveSlot.TreeFileName);
            if (ExistingFile(root, relative) is { } path)
            {
                yield return path;
            }
        }
    }

    public static ClassicSaveDetails? TryRead(string path)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var name = Path.GetFileName(fullPath);
        var isDirectory = Directory.Exists(fullPath);
        var directory = isDirectory ? fullPath : Path.GetDirectoryName(fullPath);
        if (directory is null || (!isDirectory && !File.Exists(fullPath)))
        {
            return null;
        }

        if (!isDirectory && IsArenaComponent(name))
        {
            return ReadArena(directory, name);
        }

        if (!isDirectory && !IsTreeComponent(name))
        {
            return null;
        }

        var treePath = ExistingFile(directory, DaggerfallSaveSlot.TreeFileName);
        if (treePath is null)
        {
            var slotName = Path.GetFileName(directory);
            var isNumberedSlot = slotName.Length == 5 && slotName.StartsWith("SAVE", StringComparison.OrdinalIgnoreCase) &&
                                 char.IsAsciiDigit(slotName[4]);
            if ((isNumberedSlot && Path.GetDirectoryName(directory) is { } parent &&
                 ClassicGameLocator.DetectFromDirectory(parent)?.Game is BethesdaGame.Daggerfall or BethesdaGame.Battlespire) ||
                HostPath.FileExists(directory, BattlespireSaveSlot.NameFileName) ||
                (isNumberedSlot && HostPath.FileExists(directory, DaggerfallSaveSlot.NameFileName)) ||
                HostPath.FileExists(directory, DaggerfallSaveSlot.VarsFileName) ||
                (!isDirectory && name.Equals(DaggerfallSaveSlot.TreeFileName, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException($"Save slot '{directory}' is missing {DaggerfallSaveSlot.TreeFileName}.");
            }

            return null;
        }

        // Both games call their primary record SAVETREE.DAT. Their distinct version words select the
        // owner even when later records are corrupt; the complete slot reader then reports the real fault.
        Span<byte> header = stackalloc byte[sizeof(uint)];
        using (var file = File.OpenRead(treePath))
        {
            if (file.Length < header.Length)
            {
                throw new InvalidDataException($"Truncated save tree '{treePath}': missing version word.");
            }

            file.ReadExactly(header);
        }

        var version = BinaryPrimitives.ReadUInt32LittleEndian(header);
        return version switch
        {
            DaggerfallSaveTree.Version or DaggerfallSaveTree.FirstReleaseVersion or DaggerfallSaveTree.DemoVersion =>
                ReadDaggerfall(treePath, DaggerfallSaveSlot.Load(directory)),
            BattlespireSaveTree.ExpectedVersion => ReadBattlespire(treePath, BattlespireSaveSlot.Load(directory)),
            _ => throw new InvalidDataException($"Unsupported SAVETREE.DAT version 0x{version:X} in '{treePath}'.")
        };
    }

    private static bool IsArenaComponent(string name) =>
        name.Length == 11 && name[8] == '.' && char.IsAsciiDigit(name[9]) && char.IsAsciiDigit(name[10]) &&
        (name.StartsWith("SAVEGAME", StringComparison.OrdinalIgnoreCase) ||
         name.StartsWith("SAVEENGN", StringComparison.OrdinalIgnoreCase));

    private static string? ExistingFile(string directory, string name)
    {
        var path = HostPath.TryResolveExisting(directory, name);
        return File.Exists(path) ? path : null;
    }

    private static bool IsTreeComponent(string name) =>
        name.Equals(DaggerfallSaveSlot.TreeFileName, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(DaggerfallSaveSlot.VarsFileName, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(DaggerfallSaveSlot.NameFileName, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(BattlespireSaveSlot.NameFileName, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(DaggerfallSaveSlot.RumorFileName, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(DaggerfallSaveSlot.BiographyFileName, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(DaggerfallSaveSlot.ImageFileName, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(DaggerfallSaveSlot.MapSaveFileName, StringComparison.OrdinalIgnoreCase) ||
        (name.StartsWith("AT", StringComparison.OrdinalIgnoreCase) &&
         name.EndsWith(".AMF", StringComparison.OrdinalIgnoreCase));

    private static ClassicSaveDetails ReadArena(string directory, string name)
    {
        var suffix = Path.GetExtension(name);
        var game = ExistingFile(directory, "SAVEGAME" + suffix);
        var engine = ExistingFile(directory, "SAVEENGN" + suffix);
        if (game is null && engine is null)
        {
            throw new FileNotFoundException($"Arena save '{name}' was not found.", Path.Combine(directory, name));
        }

        var fields = new List<ClassicSaveField> { new("Save", "Slot", suffix[1..]) };
        SaveScreenshot? picture = null;
        if (game is not null)
        {
            // Named retail city slots can have no .MIF string; the anonymous content probe requires one.
            var save = ArenaSaveGame.Parse(File.ReadAllBytes(game), Path.GetFileName(game));
            if (save.LiveWidth > ArenaSaveGame.PlaneDimension || save.LiveDepth > ArenaSaveGame.PlaneDimension ||
                save.Palette6Bit.AsSpan().IndexOfAnyInRange((byte)64, byte.MaxValue) >= 0)
            {
                throw new InvalidDataException($"'{game}' has invalid Arena map dimensions or palette values.");
            }

            // The screen as the game saved it (its save menu over the view), through the palette stored beside it.
            picture = SaveScreenshot.FromIndices(ArenaSaveGame.ScreenshotWidth, ArenaSaveGame.ScreenshotHeight,
                save.Screenshot.Indices, ArenaSaveGame.ScreenshotWidth, save.PromotedPalette);

            fields.Add(new("Location", "Level", save.LevelName));
            if (save.MifName.EndsWith(".mif", StringComparison.OrdinalIgnoreCase))
            {
                fields.Add(new("Location", "Map", save.MifName));
            }
            fields.Add(new("Location", "Information file", save.InfName));
            fields.Add(new("Location", "Map dimensions", FormattableString.Invariant($"{save.LiveWidth} × {save.LiveDepth}")));
            fields.Add(new("Location", "Map levels", Number(save.MapHeader.DeclaredLevelCount)));
        }

        if (engine is not null)
        {
            var state = ArenaSaveEngine.Parse(File.ReadAllBytes(engine), Path.GetFileName(engine));
            fields.Add(new("Engine", "Populated records", Number(state.Records.Count(record => record.IsPopulated))));
        }

        return new ClassicSaveDetails(BethesdaGame.Arena, game ?? engine!, fields) { Picture = picture };
    }

    private static ClassicSaveDetails ReadDaggerfall(string path, DaggerfallSaveSlot slot)
    {
        var fields = new List<ClassicSaveField>();
        if (slot.SaveName is { } saveName)
        {
            fields.Add(new("Save", "Name", saveName));
        }

        if (slot.Tree.Character is { } player)
        {
            fields.Add(new("Character", "Name", player.Name));
            fields.Add(new("Character", "Race", player.RaceName));
            fields.Add(new("Character", "Class", player.Career.Name));
            fields.Add(new("Character", "Level", Number(player.Level)));
            fields.Add(new("Character", "Health", FormattableString.Invariant($"{player.CurrentHealth} / {player.MaxHealth}")));
            fields.Add(new("Character", "Gold", Number(player.Gold)));
            DaggerfallSaveCharacterFields.AddTo(fields, slot.Tree, slot.Vars);
        }

        var header = slot.Tree.Header;
        fields.Add(new("Location", "Environment", header.EnvironmentKind.ToString()));
        if (header.PlaceIndex != DaggerfallSavePlace.NoPlace && slot.Vars is { } placeVars &&
            PlaceName(path, placeVars.CurrentRegionIndex, header) is { } place)
        {
            fields.Add(new("Location", "Place", place));
        }

        fields.Add(new("Location", "Position (X, Y, Z)", FormattableString.Invariant($"{header.X}, {header.Y}, {header.Z}")));
        if (header.PlaceIndex != DaggerfallSavePlace.NoPlace)
        {
            fields.Add(new("Location", "Place index", Number(header.PlaceIndex)));
        }

        if (slot.Vars is { } vars)
        {
            fields.Add(new("Time", "Game clock", vars.GameTime.ToString()));
            fields.Add(new("Time", "Game minutes", Number(vars.GameTimeMinutes)));
            if (DaggerfallMapsFile.RegionNames.ElementAtOrDefault(vars.CurrentRegionIndex) is { } region)
            {
                fields.Add(new("Location", "Region", region));
            }

            fields.Add(new("Location", "Region index", Number(vars.CurrentRegionIndex)));
            if (vars.CurrentLocationId != ushort.MaxValue)
            {
                fields.Add(new("Location", "Location ID", Number(vars.CurrentLocationId)));
            }

            for (var i = 0; i < vars.GlobalQuestVars.Length; i++)
            {
                fields.Add(new("Global quest variables", Number(i), Number(vars.GlobalQuestVars.Span[i]), IsSourceName: true));
            }
        }

        if (slot.RumorFile is { } rumors)
        {
            foreach (var rumor in rumors.Rumors.Where(r => r.QuestName.Length > 0))
            {
                fields.Add(new("Rumor quest references", Number(rumor.Index),
                    FormattableString.Invariant($"{rumor.QuestName} (message {rumor.QuestMessageId})"), IsSourceName: true));
            }
        }

        var picture = DaggerfallPicture(slot, fields);
        return new ClassicSaveDetails(BethesdaGame.Daggerfall, path, fields) { Picture = picture };
    }

    /// <summary>
    ///     IMAGE.RAW as FALL.EXE's load screen shows it: blitted 80 x 50 onto LOAD00I0.IMG, which carries no palette,
    ///     under the palette the program loads at start (PAL.RAW, equal to ART_PAL.COL &gt;&gt; 2 on every entry), so
    ///     through ART_PAL.COL. Null, with a reader field, when the slot's parent holds no ARENA2 palette.
    /// </summary>
    private static SaveScreenshot? DaggerfallPicture(DaggerfallSaveSlot slot, List<ClassicSaveField> fields)
    {
        if (slot.Image is not { } image)
        {
            return null;
        }

        if (slot.TryLoadPalette() is { } palette)
        {
            return SaveScreenshot.FromIndices(image.Width, image.Height, image.Indices, image.Width, palette);
        }

        fields.Add(new("Reader", "Picture",
            @"No ARENA2\ART_PAL.COL beside the slot, so its picture is not drawn."));
        return null;
    }

    /// <summary>
    ///     The save's place named from MAPS.BSA of the install holding the slot (the slot's parent, where FALL.EXE
    ///     keeps its SAVEn folders beside ARENA2), or null when the parent is no install or its MAPS.BSA lacks the
    ///     place.
    /// </summary>
    private static string? PlaceName(string treePath, byte region, DaggerfallSaveTreeHeader header)
    {
        var install = Path.GetDirectoryName(Path.GetDirectoryName(treePath));
        var maps = install is null
            ? null
            : DaggerfallWorldInstall.TryLocateData(install)?.FindFile(DaggerfallWorldInstall.MapsArchiveName);
        return maps is null
            ? null
            : DaggerfallSavePlace.TryName(maps, region, header.PlaceIndex, header.EnvironmentKind);
    }

    private static ClassicSaveDetails ReadBattlespire(string path, BattlespireSaveSlot slot)
    {
        var fields = new List<ClassicSaveField>();
        if (slot.SaveName is { } saveName)
        {
            fields.Add(new("Save", "Name", saveName));
        }

        var playerRecord = slot.Tree.Player;
        var player = playerRecord?.AsCharacter() ?? slot.Vars?.Player;
        if (player is not null)
        {
            fields.Add(new("Character", "Name", player.Name));
            fields.Add(new("Character", "Race", player.RaceName ?? Number(player.Race)));
            fields.Add(new("Character", "Class", player.ClassName));
            fields.Add(new("Character", "Level", Number(player.Level)));
            fields.Add(new("Character", "Wounds", FormattableString.Invariant($"{player.Wounds} / {player.WoundsMax}")));
            fields.Add(new("Character", "Spell points", FormattableString.Invariant($"{player.SpellPoints} / {player.SpellPointsMax}")));
        }

        if (playerRecord is not null)
        {
            fields.Add(new("Location", "Position (X, Y, Z)",
                FormattableString.Invariant($"{playerRecord.X:R}, {playerRecord.Y:R}, {playerRecord.Z:R}")));
        }

        if (slot.Vars is { } vars)
        {
            fields.Add(new("Location", "Level", Number(vars.CurrentLevel)));
            fields.Add(new("Time", "Game timestamp", Number(vars.CurrentTimestamp)));
            foreach (var variable in vars.GlobalVariables.Records)
            {
                fields.Add(new("Global variables", variable.Name ?? $"0x{variable.Hash:X8}", Number(variable.Value),
                    IsSourceName: true));
            }

            foreach (var owner in vars.LocalVariables)
            {
                foreach (var variable in owner.Variables)
                {
                    var key = variable.Name ?? $"0x{variable.Hash:X8}";
                    fields.Add(new("Local variables", $"0x{owner.RecordId:X8} / {key}", Number(variable.Value),
                        IsSourceName: true));
                }
            }
        }

        // IMAGE.RAW holds its colors: 80 x 50 x555 words.
        var picture = slot.Image is { } image
            ? SaveScreenshot.FromRgba(BattlespireSaveImage.Width, BattlespireSaveImage.Height, image.ToRgba())
            : null;
        return new ClassicSaveDetails(BethesdaGame.Battlespire, path, fields) { Picture = picture };
    }

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}

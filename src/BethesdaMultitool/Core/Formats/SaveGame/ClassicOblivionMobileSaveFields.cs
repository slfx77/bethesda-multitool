using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     Read-only field lists for Oblivion mobile saves (<see cref="OblivionMobileSave" />), the MIDP record store
///     <c>ESO</c> as an emulator keeps it (<see cref="J2meRecordStoreFiles" />). Names come from the game's own install
///     when it is known (<see cref="OblivionMobileSaveNames" />); otherwise every number shows as stored.
/// </summary>
internal static class ClassicOblivionMobileSaveFields
{
    private const string SaveSection = "Save";
    private const string SettingsSection = "Settings";
    private const string CharacterSection = "Character";
    private const string AttributesSection = "Attributes";
    private const string InventorySection = "Inventory";
    private const string OtherSection = "Other stored values";

    // DateTimeOffset's range in Unix milliseconds (0001-01-01 to 9999-12-31 23:59:59.999 UTC).
    private const long MinUnixMilliseconds = -62_135_596_800_000;
    private const long MaxUnixMilliseconds = 253_402_300_799_999;

    private static readonly string[] Categories = ["weapon", "armor", "potion"];

    /// <summary>The save store of the FreeJ2ME-Plus folder beside the install.</summary>
    public static IEnumerable<string> EnumeratePaths(string installRoot)
    {
        if (TravelsSaveInstall.FindFreeJ2meSuiteFolder(BethesdaGame.OblivionMobile, installRoot) is not { } folder)
        {
            yield break;
        }

        foreach (var store in J2meRecordStoreFiles.ListFreeJ2mePlus(folder))
        {
            if (IsSaveStore(store))
            {
                yield return store.PrimaryPath;
            }
        }
    }

    /// <summary>Identifies a directly selected FreeJ2ME-Plus <c>ESO</c> index or one of its record files.</summary>
    internal static J2meRecordStoreInfo? TryDescribeFreeJ2meSaveFile(string path)
    {
        var extension = Path.GetExtension(path);
        if (!extension.Equals(J2meRecordStoreFiles.FreeJ2meExtension, StringComparison.OrdinalIgnoreCase) &&
            !(extension.Length > 1 &&
              int.TryParse(extension.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0))
        {
            return null;
        }

        return J2meRecordStoreFiles.TryDescribeFile(path) is { Container: J2meStoreContainer.FreeJ2mePlus } store &&
               IsSaveStore(store)
            ? store
            : null;
    }

    /// <summary>
    ///     The fields of an Oblivion mobile save: a FreeJ2ME-Plus <c>.rms</c> or record file of the store <c>ESO</c>, a
    ///     suite folder holding it, or a numbered record folder named <c>ESO</c>. Null for a path that holds no such store.
    /// </summary>
    /// <param name="path">The save.</param>
    /// <param name="installRoot">The game's install for its names, or null to look beside the store.</param>
    /// <exception cref="InvalidDataException">A save store the game would fail to load.</exception>
    public static ClassicSaveDetails? TryRead(string path, string? installRoot)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var store = Directory.Exists(fullPath)
            ? J2meRecordStoreFiles.ListFreeJ2mePlus(fullPath).FirstOrDefault(IsSaveStore) ??
              J2meRecordStoreFiles.TryDescribeNumberedFolder(fullPath)
            : J2meRecordStoreFiles.TryDescribeFile(fullPath);
        if (store is null || !IsSaveStore(store))
        {
            return null;
        }

        var save = OblivionMobileSave.Parse(J2meRecordStoreFiles.Load(store));
        var install = installRoot ?? TravelsSaveInstall.FindInstallBeside(store, BethesdaGame.OblivionMobile);
        var names = install is null
            ? OblivionMobileSaveNames.None
            : OblivionMobileSaveNames.TryLoad(install) ?? OblivionMobileSaveNames.None;
        return new ClassicSaveDetails(BethesdaGame.OblivionMobile, store.PrimaryPath, Fields(save, names));
    }

    /// <summary>
    ///     The build whose rules read the save: the install's, else the one the store's suite names (its FreeJ2ME-Plus
    ///     owner, else the suite folder it sits in).
    /// </summary>
    internal static OblivionMobileSaveBuild BuildOf(OblivionMobileSave save, OblivionMobileSaveNames names)
    {
        if (names.Build != OblivionMobileSaveBuild.Unknown)
        {
            return names.Build;
        }

        var store = save.Store;
        var byOwner = OblivionMobileSave.BuildOfSuite(store.Owner);
        return byOwner != OblivionMobileSaveBuild.Unknown || store.Container != J2meStoreContainer.FreeJ2mePlus
            ? byOwner
            : OblivionMobileSave.BuildOfSuite(Path.GetFileName(Path.GetDirectoryName(store.PrimaryPath)));
    }

    internal static List<ClassicSaveField> Fields(OblivionMobileSave save, OblivionMobileSaveNames names)
    {
        var build = BuildOf(save, names);
        var fields = new List<ClassicSaveField>();
        AddSave(fields, save, build);
        AddSettings(fields, save, build);
        if (save.Game is { } game)
        {
            AddCharacter(fields, game, build, names);
            AddInventory(fields, game, names);
            AddOtherGame(fields, game.Player);
        }

        foreach (var id in save.OtherRecordIds)
        {
            fields.Add(new(OtherSection, $"Record {Number(id)}", "stored, never read by the game", IsSourceName: true));
        }

        if (save.TrailingBytes > 0)
        {
            fields.Add(new(OtherSection, $"Record {Number(OblivionMobileSave.RecordId)}, trailing bytes",
                Number(save.TrailingBytes), IsSourceName: true));
        }

        return fields;
    }

    private static void AddSave(List<ClassicSaveField> fields, OblivionMobileSave save, OblivionMobileSaveBuild build)
    {
        var store = save.Store;
        fields.Add(new(SaveSection, "Store", store.Name));
        if (store.LastModified is { } time)
        {
            // The emulator's JSON is editable: a time outside the calendar shows as stored, not as a failed read.
            fields.Add(new(SaveSection, "Last modified",
                time is >= MinUnixMilliseconds and <= MaxUnixMilliseconds
                    ? DateTimeOffset.FromUnixTimeMilliseconds(time)
                        .ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)
                    : $"{Number(time)} ms since 1970 (outside the calendar)"));
        }

        fields.Add(new(SaveSection, "Container", store.Container == J2meStoreContainer.FreeJ2mePlus
            ? "FreeJ2ME-Plus record store"
            : "Numbered record files"));
        fields.Add(new(SaveSection, "Build", build switch
        {
            OblivionMobileSaveBuild.English => "English (2006-7-14, 2006-9-8)",
            OblivionMobileSaveBuild.China => "China (2007-9-10, 2007-9-20, 2007-12-4)",
            _ => "not known"
        }));
    }

    private static void AddSettings(List<ClassicSaveField> fields, OblivionMobileSave save, OblivionMobileSaveBuild build)
    {
        fields.Add(new(SettingsSection, "Quick Health key", KeyName(save.QuickHealthKey)));
        fields.Add(new(SettingsSection, "Quick Magicka key", KeyName(save.QuickMagickaKey)));
        fields.Add(new(SettingsSection, "Toggle Attack key", KeyName(save.ToggleAttackKey)));
        var stored = $"stored {Number(save.Sound)}";
        fields.Add(new(SettingsSection, "Sound", save.SoundOn(build) switch
        {
            true => $"on ({stored})",
            false => $"off ({stored})",
            null => $"{stored}: {OnOff(save.SoundOn(OblivionMobileSaveBuild.China) == true)} in a China build, " +
                    $"{OnOff(save.SoundOn(OblivionMobileSaveBuild.English) == true)} in an English build"
        }));
        fields.Add(new(SettingsSection, "Game in progress", save.GamePresent switch
        {
            OblivionMobileSave.GameFollows => "yes",
            0 => "no",
            _ => $"no (stored {Number(save.GamePresent)})"
        }));
    }

    private static void AddCharacter(
        List<ClassicSaveField> fields, OblivionMobileSaveGame game, OblivionMobileSaveBuild build,
        OblivionMobileSaveNames names)
    {
        var player = game.Player;
        var name = build switch
        {
            OblivionMobileSaveBuild.English => OblivionMobileSave.EnglishPlayerName,
            OblivionMobileSaveBuild.China => OblivionMobileSave.ChinaPlayerName,
            _ => $"{OblivionMobileSave.EnglishPlayerName} or {OblivionMobileSave.ChinaPlayerName}"
        };
        fields.Add(new(CharacterSection, "Name", $"{name} (not saved: the game names the player on load)"));
        fields.Add(new(CharacterSection, "Class", Named(names.ClassName(player.ClassRow), player.ClassRow)));
        fields.Add(new(CharacterSection, "Level", Number(player.Level)));
        fields.Add(new(CharacterSection, "Experience", Number(player.Experience)));
        fields.Add(new(CharacterSection, "Gold", Number(player.Gold)));
        fields.Add(new(CharacterSection, "Weapon", player.WeaponRow == 0
            ? "none"
            : Named(names.ItemName(0, player.WeaponRow), player.WeaponRow)));
        fields.Add(new(CharacterSection, "Health", "not saved (refilled on load)"));
        fields.Add(new(CharacterSection, "Magicka", "not saved (refilled on load)"));
        fields.Add(new(CharacterSection, "Level script", game.ScriptPath));
        fields.Add(new(CharacterSection, "Sprite set", player.SpriteSet));

        // The stats screen's order; it shows each of these at three times the stored value.
        fields.Add(new(AttributesSection, "Strength", Shown(player.Strength)));
        fields.Add(new(AttributesSection, "Intelligence", Shown(player.Intelligence)));
        fields.Add(new(AttributesSection, "Willpower", Shown(player.Willpower)));
        fields.Add(new(AttributesSection, "Agility", Shown(player.Agility)));
        fields.Add(new(AttributesSection, "Endurance", Shown(player.Endurance)));
        fields.Add(new(AttributesSection, "Personality", "not saved (0 after a load)"));
        fields.Add(new(AttributesSection, "Movement speed", Number(player.MovementSpeed)));
        fields.Add(new(AttributesSection, "Detection range", Number(player.DetectionRange)));
        fields.Add(new(AttributesSection, "Attack range", Number(player.AttackRange)));
        fields.Add(new(AttributesSection, "Team", Number(player.Team)));
    }

    private static void AddInventory(List<ClassicSaveField> fields, OblivionMobileSaveGame game, OblivionMobileSaveNames names)
    {
        if (!game.ItemsLoaded)
        {
            var held = game.Items.Length == game.StoredItemCount
                ? string.Empty
                : $", {Number(game.Items.Length)} entries stored";
            fields.Add(new(InventorySection, "Item count",
                $"{Number(game.StoredItemCount)}{held}: negative as the game reads it, so it loads no items"));
        }

        for (var index = 0; index < game.Items.Length; index++)
        {
            var item = game.Items[index];
            var category = item.Category < Categories.Length ? Categories[item.Category] : $"category {Number(item.Category)}";
            var where = $"{category} {Number(item.Row)}";
            var text = names.ItemName(item.Category, item.Row) is { } known ? $"{known} ({where})" : where;
            fields.Add(new(InventorySection, Number(index + 1), item.Equipped ? text + ", equipped" : text,
                IsSourceName: true));
        }
    }

    private static void AddOtherGame(List<ClassicSaveField> fields, OblivionMobileSavePlayer player)
    {
        fields.Add(new(OtherSection, "Actor slot plus one", Number(player.SlotPlusOne)));

        // The game writes a byte value widened to two bytes and reads back only the low byte.
        if (!OblivionMobileSavePlayer.HasSignFill(player.LevelWord))
        {
            fields.Add(new(OtherSection, "Level, both stored bytes", $"0x{player.LevelWord:X4}", IsSourceName: true));
        }

        if (!OblivionMobileSavePlayer.HasSignFill(player.WeaponWord))
        {
            fields.Add(new(OtherSection, "Weapon, both stored bytes", $"0x{player.WeaponWord:X4}", IsSourceName: true));
        }
    }

    /// <summary>
    ///     A binding as the game stores it: the handset's key code when that is 0 or more, else its game action code.
    ///     The digit, star and pound codes are the same on every handset and show as their keys.
    /// </summary>
    private static string KeyName(sbyte code) => code switch
    {
        >= (sbyte)'0' and <= (sbyte)'9' or (sbyte)'*' or (sbyte)'#' => $"{(char)code} ({Number(code)})",
        _ => $"code {Number(code)}"
    };

    private static bool IsSaveStore(J2meRecordStoreInfo store) =>
        string.Equals(store.Name, OblivionMobileSave.StoreName, StringComparison.Ordinal);

    private static string OnOff(bool on) => on ? "on" : "off";

    private static string Shown(short value) => $"{Number(value)} (shown as {Number(value * 3)})";

    private static string Named(string? name, int number) => name is null ? Number(number) : $"{name} ({Number(number)})";

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}

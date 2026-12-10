using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     Read-only field lists for Stormhold and Dawnstar saves, MIDP record stores as an
///     emulator keeps them (<see cref="J2meRecordStoreFiles" />). Names come from the game's own tables when its
///     install is known (<see cref="TravelsSaveNames" />); otherwise every number shows as stored.
/// </summary>
internal static class ClassicTravelsSaveFields
{
    private const string OtherSection = "Other stored values";

    // DateTimeOffset's range in Unix milliseconds (0001-01-01 to 9999-12-31 23:59:59.999 UTC).
    private const long MinUnixMilliseconds = -62_135_596_800_000;
    private const long MaxUnixMilliseconds = 253_402_300_799_999;

    private static readonly string[] Facings = ["north", "east", "south", "west"];

    /// <summary>
    ///     The equipment entries by index, which is the item table's slot column (<see cref="TravelsItem.Slot" />): the
    ///     column is a function of the item type, and the types in each slot name it.
    /// </summary>
    private static readonly string[] EquipmentSlots =
        ["Weapon", "Body armor", "Boots", "Gloves", "Helmet", "Shield", "Lock pick"];

    private static readonly string[] Attributes =
        ["Strength", "Intelligence", "Willpower", "Agility", "Speed", "Endurance", "Personality", "Luck"];

    private static readonly string[] Skills =
    [
        "Axe", "Alteration", "Blunt Weapon", "Conjuration", "Destruction", "Heavy Armor", "Illusion", "Light Armor",
        "Long Blade", "Perception", "Restoration", "Security", "Short Blade", "Speechcraft"
    ];

    private static readonly TravelsPersonSpec[] DawnstarPeople =
        TravelsObjectRules.Dawnstar.HubPeople.Concat(TravelsObjectRules.Dawnstar.Champions).OrderBy(person => person.Row)
            .ToArray();

    /// <summary>
    ///     The save stores of the FreeJ2ME-Plus folder beside the install, filtered by the game's own listing
    ///     (Stormhold lists every store of its suite, Dawnstar only its save stores).
    /// </summary>
    public static IEnumerable<string> EnumeratePaths(BethesdaGame game, string installRoot)
    {
        if (game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar) ||
            TravelsSaveInstall.FindFreeJ2meSuiteFolder(game, installRoot) is not { } folder)
        {
            yield break;
        }

        foreach (var store in J2meRecordStoreFiles.ListFreeJ2mePlus(folder))
        {
            if (J2meRecordStoreFiles.IsListedBy(game, store.Name))
            {
                yield return store.PrimaryPath;
            }
        }
    }

    /// <summary>Identifies a directly selected FreeJ2ME-Plus save index or one of its record files.</summary>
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
               store.Name.StartsWith(J2meRecordStoreFiles.SaveStorePrefix, StringComparison.Ordinal)
            ? store
            : null;
    }

    /// <summary>
    ///     The fields of a Travels save: a FreeJ2ME-Plus <c>.rms</c> or record file, a suite folder (the store the game
    ///     loads), or a numbered record folder. Null for a path that holds no save store.
    /// </summary>
    /// <param name="path">The save.</param>
    /// <param name="installRoot">The game's install for its names, or null to look beside the store.</param>
    /// <exception cref="InvalidDataException">A save store that is cut short or does not decode.</exception>
    public static ClassicSaveDetails? TryRead(string path, string? installRoot)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var store = Directory.Exists(fullPath)
            ? J2meRecordStoreFiles.TryResolveFolder(fullPath)
            : J2meRecordStoreFiles.TryDescribeFile(fullPath);
        if (store is null)
        {
            return null;
        }

        // Another MIDlet's store, or Dawnstar's first-run marker, is not a save: the chain stays silent. A store under
        // the save name is a save, so a short one is reported as a save cut short.
        var isSaveName = store.Name.StartsWith(J2meRecordStoreFiles.SaveStorePrefix, StringComparison.Ordinal);
        if (!isSaveName && !(store.Container == J2meStoreContainer.NumberedFolder && TravelsSaveGame.HasSaveShape(store)))
        {
            return null;
        }

        var save = TravelsSaveGame.Parse(J2meRecordStoreFiles.Load(store));
        var install = installRoot ?? TravelsSaveInstall.FindInstallBeside(store, save.Game);
        var names = install is null ? TravelsSaveNames.None : TravelsSaveNames.TryLoad(save.Game, install) ?? TravelsSaveNames.None;
        return new ClassicSaveDetails(save.Game, store.PrimaryPath, Fields(save, names));
    }

    internal static List<ClassicSaveField> Fields(TravelsSaveGame save, TravelsSaveNames names)
    {
        var fields = new List<ClassicSaveField>();
        AddSave(fields, save);
        AddCharacter(fields, save.Game, save.Character, names);
        AddPlace(fields, save.Game, save.Character, names);
        AddInventory(fields, save.Game, save.Character, names);
        AddObjects(fields, save, names);
        if (save.Camp is { } camp)
        {
            AddCamp(fields, camp);
        }

        if (save.Town is { } town)
        {
            if (save.Character.Dawnstar is { } progress)
            {
                AddDawnstarClues(fields, progress);
            }

            AddTown(fields, town);
        }

        AddOther(fields, save);
        return fields;
    }

    private static void AddSave(List<ClassicSaveField> fields, TravelsSaveGame save)
    {
        var store = save.Store;
        fields.Add(new("Save", "Store", store.Name));
        if (store.LastModified is { } time)
        {
            // The emulator's JSON is editable: a time outside the calendar shows as stored, not as a failed read.
            fields.Add(new("Save", "Last modified",
                time is >= MinUnixMilliseconds and <= MaxUnixMilliseconds
                    ? DateTimeOffset.FromUnixTimeMilliseconds(time)
                        .ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)
                    : $"{Number(time)} ms since 1970 (outside the calendar)"));
        }

        fields.Add(new("Save", "Container", store.Container == J2meStoreContainer.FreeJ2mePlus
            ? "FreeJ2ME-Plus record store"
            : "Numbered record files"));
        if (store.Container == J2meStoreContainer.FreeJ2mePlus &&
            Path.GetDirectoryName(store.PrimaryPath) is { Length: > 0 } folder)
        {
            var loads = J2meRecordStoreFiles.ChooseAsGame(J2meRecordStoreFiles.ListFreeJ2mePlus(folder), save.Game);
            if (loads is null || !string.Equals(loads.Name, store.Name, StringComparison.Ordinal))
            {
                fields.Add(new("Save", "Store the game loads", loads?.Name ?? "none (no store has a time above 0)"));
            }
        }
    }

    private static void AddCharacter(
        List<ClassicSaveField> fields,
        BethesdaGame game,
        TravelsSaveCharacter character,
        TravelsSaveNames names)
    {
        var stats = character.Stats;
        fields.Add(new("Character", "Name", character.Name));
        fields.Add(new("Character", "Race", Named(names.RaceNames, character.Race)));
        fields.Add(new("Character", "Class", Named(names.ClassNames, character.ClassIndex)));
        fields.Add(new("Character", "Level", Number(stats[0])));
        fields.Add(new("Character", "Level XP", $"{Number(stats[1])} / 10"));
        fields.Add(new("Character", "Health", Pair(stats[2], stats[3])));
        fields.Add(new("Character", "Magicka", Pair(stats[4], stats[5])));
        fields.Add(new("Character", "Fatigue", Pair(stats[6], stats[7])));
        fields.Add(new("Character", "Corruption", Number(stats[8])));
        fields.Add(new("Character", "Corruption progress", Number(stats[9])));
        fields.Add(new("Character", "Gift points", Number(character.GiftPoints)));
        if (character.Dawnstar is { } progress)
        {
            fields.Add(new("Character", "Gold", Number(progress.Gold)));
            fields.Add(new("Character", "Eligible attributes", EligibleAttributes(progress.EligibleAttributes)));
            fields.Add(new("Character", "Sanctuary armor bonus", Number(progress.SanctuaryArmorBonus)));
        }

        fields.Add(new("Character", "Ailments", Ailments(game, character)));
        fields.Add(new("Character", "Magicka multiplier", Number(character.MagickaMultiplier)));
        if (character.TargetSerial != 0)
        {
            fields.Add(new("Character", "Targeted monster serial", Number(character.TargetSerial)));
        }

        for (var i = 0; i < Attributes.Length; i++)
        {
            var increases = character.Attributes[2 * i + 1];
            var value = Number(character.Attributes[2 * i]);
            fields.Add(new("Attributes", Attributes[i], increases == 0 ? value : $"{value} (increases {Number(increases)})"));
        }

        for (var i = 0; i < Skills.Length; i++)
        {
            var at = TravelsSaveCharacter.ValuesPerSkill * i;
            var third = character.Skills[at + 2];
            var text = $"rank {Number(character.Skills[at])}, percentage {Number(character.Skills[at + 1])}";
            fields.Add(new("Skills", Skills[i], third == 0 ? text : $"{text}, third value {Number(third)}"));
        }

        var known = new List<string>();
        for (var bit = 0; bit < 32; bit++)
        {
            if ((character.SpellMask & (1 << bit)) != 0)
            {
                known.Add(Named(names.Spells, bit + 1));
            }
        }

        fields.Add(new("Spells", "Known spells", known.Count == 0 ? "none" : string.Join(", ", known)));
        fields.Add(new("Spells", "Readied spell",
            character.ReadiedSpell == 0 ? "none" : Named(names.Spells, character.ReadiedSpell)));
        if (game == BethesdaGame.Dawnstar)
        {
            for (var index = 0; index < character.SpellBytes.Length; index++)
            {
                var state = character.SpellBytes[index];
                if (state != 0)
                {
                    var description = state switch
                    {
                        > 0 => $"time left {Number(state)}",
                        -1 => "strike active",
                        -2 when character.TargetSerial != 0 => "active on target",
                        -4 when index == 23 => "Camp Magicka set",
                        _ => $"stored state {Number(state)}"
                    };
                    fields.Add(new("Spells", Named(names.Spells, index + 1), description, IsSourceName: true));
                }
            }
        }

        if (character.Dawnstar is { } dawnstar)
        {
            fields.Add(new("Spells", "Blizzard Rune", YesNo(dawnstar.BlizzardRune)));
            fields.Add(new("Spells", "Guardian Rune", YesNo(dawnstar.GuardianRune)));
            fields.Add(new("Spells", "Camp Ward", YesNo(dawnstar.CampWard)));
        }
    }

    private static string EligibleAttributes(byte flags)
    {
        var names = Attributes.Where((_, index) => (flags & (1 << index)) != 0);
        var joined = string.Join(", ", names);
        return joined.Length == 0 ? "none" : joined;
    }

    private static void AddDawnstarClues(List<ClassicSaveField> fields, DawnstarSaveProgress progress)
    {
        fields.Add(new("Clues", "Eustacia's rumor stage", Number(progress.RumorStage)));
        fields.Add(new("Clues", "Traitor state", $"0x{progress.TraitorState:X2}"));
        fields.Add(new("Clues", "Traitor", DawnstarPeople[DawnstarSaveTown.FirstChampion + progress.TraitorIndex].Name));
        fields.Add(new("Clues", "Traitor answers", Number(progress.TraitorAnswerCount)));
        fields.Add(new("Clues", "Ambushes over", YesNo(progress.AmbushesOver)));
        fields.Add(new("Clues", "Gehenoth roaming", YesNo(progress.GehenothRoaming)));
        fields.Add(new("Clues", "Clue flags", Convert.ToHexString(progress.ClueFlags.AsSpan())));
    }

    /// <summary>The set ailments by the game's names, each timed one with its time left.</summary>
    private static string Ailments(BethesdaGame game, TravelsSaveCharacter character)
    {
        var set = new List<string>();
        for (var bit = 0; bit < 8; bit++)
        {
            if ((character.Ailments & (1 << bit)) == 0)
            {
                continue;
            }

            var ailment = bit + 1;
            var name = TravelsColumnNames.AfflictionName(game, ailment) is { } known
                ? $"{known} ({Number(ailment)})"
                : Number(ailment);
            var timed = TravelsSaveCharacter.TimedAilments.IndexOf(ailment);
            set.Add(timed < 0 ? name : $"{name}, time left {Number(character.AilmentTimes[timed])}");
        }

        return set.Count == 0 ? "none" : string.Join("; ", set);
    }

    private static void AddPlace(
        List<ClassicSaveField> fields, BethesdaGame game, TravelsSaveCharacter character, TravelsSaveNames names)
    {
        fields.Add(new("Place", "Map", MapName(names, character.Place.Map)));
        if (game == BethesdaGame.Dawnstar && character.Place.Map is >= 1 and <= 37)
        {
            fields.Add(new("Place", "Map level", Number(TravelsObjectRules.Level(character.Place.Map))));
        }

        fields.Add(new("Place", "Cell", Cell(character.Place.X, character.Place.Y)));
        fields.Add(new("Place", "Facing", Facing(character.Place.Facing)));
        if (character.Remembered.Map > 0)
        {
            fields.Add(new("Place", "Return place",
                $"{MapName(names, character.Remembered.Map)}, {Cell(character.Remembered.X, character.Remembered.Y)}, " +
                Facing(character.Remembered.Facing)));
        }
    }

    private static void AddInventory(
        List<ClassicSaveField> fields, BethesdaGame game, TravelsSaveCharacter character, TravelsSaveNames names)
    {
        for (var slot = 0; slot < TravelsSaveCharacter.InventorySlots; slot++)
        {
            var item = character.InventoryItems[slot];
            var value = character.InventoryValues[slot];
            var inCount = slot < character.InventoryCount;
            if (!inCount && (game == BethesdaGame.Dawnstar || (item == 0 && value == 0)))
            {
                continue;
            }

            // The sign marks an equipped item; the serial (the high half) is an identity with no other meaning.
            var number = Math.Abs((int)item);
            var text = ItemName(names, number) + (item < 0 ? ", equipped" : string.Empty) +
                       ItemValue(names, number, (byte)(value & 0xFF));
            if (game == BethesdaGame.Dawnstar && (uint)value >> 16 != 0)
            {
                text += $", serial {Number((uint)value >> 16)}";
            }

            fields.Add(new("Inventory", Number(slot + 1), inCount ? text : text + " (past the stored count)",
                IsSourceName: true));
        }

        var slots = game == BethesdaGame.Dawnstar ? 6 : TravelsSaveCharacter.EquipmentSlots;
        for (var slot = 0; slot < slots; slot++)
        {
            var item = character.Equipment[slot];
            if (item != 0)
            {
                // The slot names are fixed labels (they localize); the item is the game's own name.
                fields.Add(slot < EquipmentSlots.Length
                    ? new ClassicSaveField("Equipment", EquipmentSlots[slot], ItemName(names, item))
                    : new ClassicSaveField("Equipment", $"Slot {Number(slot)}", ItemName(names, item), IsSourceName: true));
            }
        }
    }

    private static void AddObjects(List<ClassicSaveField> fields, TravelsSaveGame save, TravelsSaveNames names)
    {
        foreach (var map in save.Maps)
        {
            var where = MapName(names, (sbyte)map.Map);
            foreach (var monster in map.Monsters)
            {
                var other = monster.OpenBytes.Any(value => value != 0)
                    ? ", other bytes " + Convert.ToHexString(monster.OpenBytes.AsSpan())
                    : string.Empty;
                var state = monster.State == 0 ? string.Empty : $", state {Number(monster.State)} at time {Number(monster.Time)}";
                fields.Add(new("Monsters", where,
                    $"{Named(names.Monsters, monster.Type)}, {Cell(monster.X, monster.Y)}, health {Number(monster.HitPoints)}" +
                    state + other, IsSourceName: true));
            }

            foreach (var chest in map.Chests)
            {
                var state = chest.State switch
                {
                    0 => string.Empty,
                    1 => ", first chest",
                    2 => ", opened",
                    _ => $", state {Number(chest.State)}"
                };
                fields.Add(new("Chests", where,
                    $"{Cell(chest.X, chest.Y)}: {ItemName(names, chest.Item)}{ItemValue(names, chest.Item, chest.Value)}, " +
                    $"lock tier {Number(chest.LockTier)}, level {Number(chest.Level)}{state}", IsSourceName: true));
            }

            foreach (var bag in map.Bags)
            {
                var how = bag.Flags switch
                {
                    3 => ", dropped by the player",
                    1 when save.Game == BethesdaGame.Dawnstar => ", left after opening a chest or defeating a monster",
                    1 => ", left by a chest opened with a full inventory",
                    _ => $", flags 0x{bag.Flags:X2}"
                };
                fields.Add(new("Dropped items", where,
                    $"{Cell(bag.X, bag.Y)}: {ItemName(names, bag.Item)}{ItemValue(names, bag.Item, bag.Value)}{how}",
                    IsSourceName: true));
            }
        }
    }

    private static void AddCamp(List<ClassicSaveField> fields, TravelsSaveCamp camp)
    {
        for (var person = 0; person < TravelsSaveCamp.CampPeople; person++)
        {
            fields.Add(new("Camp", CampPerson(person), camp.Present[person] ? "in the camp" : "gone", IsSourceName: true));
        }

        fields.Add(new("Camp", "Warden visits", Number(camp.WardenVisits)));
        fields.Add(new("Camp", "Warden in the camp", camp.WardenInCamp ? "yes" : "no"));
    }

    private static void AddTown(List<ClassicSaveField> fields, DawnstarSaveTown town)
    {
        for (var person = 0; person < town.FirstGreetingPending.Length; person++)
        {
            var greeting = town.FirstGreetingPending[person] ? "first greeting pending" : "first greeting given";
            var name = DawnstarPeople[person].Name;
            fields.Add(new("Town", name, greeting, IsSourceName: true));
            if (person < DawnstarSaveTown.FirstChampion)
            {
                continue;
            }

            var champion = town.Champions[person - DawnstarSaveTown.FirstChampion];
            var threat = champion.ThreatenResult switch { 0 => "none", 1 => "succeeded", 2 => "failed", _ => Number(champion.ThreatenResult) };
            fields.Add(new("Champions", name,
                $"Attempts {Number(champion.Attempts)}, points {Number(champion.Points)}, " +
                $"Befriend used {YesNo(champion.BefriendUsed)}, Threaten {threat}", IsSourceName: true));
        }

        fields.Add(new("Town", "Death response pending", YesNo(town.DeathResponsePending)));
        fields.Add(new(OtherSection, "Item serial counter", Number(town.ItemSerialCounter)));
        fields.Add(new(OtherSection, "Monster serial counter", Number(town.MonsterSerialCounter)));
    }

    private static void AddStormholdOther(List<ClassicSaveField> fields, TravelsSaveCharacter character, TravelsSaveCamp camp)
    {
        fields.Add(new(OtherSection, "Item serial counter", Number(camp.ItemSerialCounter)));
        fields.Add(new(OtherSection, "Monster serial counter", Number(camp.MonsterSerialCounter)));
        fields.Add(new(OtherSection, "Warden visits announced", Number(character.WardenVisitsAnnounced)));
        for (var person = 0; person < TravelsSaveCamp.RowPeople; person++)
        {
            fields.Add(new(OtherSection, $"{CampPerson(person)}, number in text", Number(camp.ShownNumbers[person]),
                IsSourceName: true));
        }

        fields.Add(new(OtherSection, $"{CampPerson(4)}, number in text", Number(camp.Person4Number), IsSourceName: true));
        fields.Add(new(OtherSection, $"{CampPerson(5)}, number in text", Number(camp.Person5Number), IsSourceName: true));
        fields.Add(new(OtherSection, $"{CampPerson(5)}, notice", camp.Person5Notice ? "yes" : "no", IsSourceName: true));
    }

    private static void AddOther(List<ClassicSaveField> fields, TravelsSaveGame save)
    {
        var character = save.Character;
        if (save.Camp is { } camp)
        {
            AddStormholdOther(fields, character, camp);
        }

        // A timer whose ailment is no longer set is still stored; the set ones show under Ailments.
        for (var i = 0; i < TravelsSaveCharacter.TimedAilments.Length; i++)
        {
            var ailment = TravelsSaveCharacter.TimedAilments[i];
            if ((character.Ailments & (1 << (ailment - 1))) == 0 && character.AilmentTimes[i] != 0)
            {
                fields.Add(new(OtherSection, $"Ailment {Number(ailment)}, time left", Number(character.AilmentTimes[i]),
                    IsSourceName: true));
            }
        }

        // Record 1's offsets count from the end of the name (TravelsSaveOpenValue), so a field keeps its label in every save.
        foreach (var value in character.Open)
        {
            fields.Add(new(OtherSection, $"Record {Number(value.Record)}, byte {Number(value.Offset)} after the name",
                Number(value.Value), IsSourceName: true));
        }

        if (save.Camp is { } stormhold)
        {
            foreach (var value in stormhold.Open)
            {
                fields.Add(new(OtherSection, $"Record {Number(value.Record)}, byte {Number(value.Offset)}", Number(value.Value),
                    IsSourceName: true));
            }

            for (var spell = 0; spell < character.SpellBytes.Length; spell++)
            {
                if (character.SpellBytes[spell] != 0)
                {
                    fields.Add(new(OtherSection, $"Spell {Number(spell + 1)} byte", Number(character.SpellBytes[spell]),
                        IsSourceName: true));
                }
            }
        }

        foreach (var (record, bytes) in save.Trailing)
        {
            fields.Add(new(OtherSection, $"Record {Number(record)}, trailing bytes", Number(bytes), IsSourceName: true));
        }
    }

    /// <summary>Camp person 0 to 6 by the name the game's code gives that row, else by number.</summary>
    private static string CampPerson(int person)
    {
        if (person == TravelsSaveCamp.WardenRow)
        {
            return TravelsSaveCamp.WardenName;
        }

        foreach (var spec in TravelsObjectRules.Stormhold.HubPeople)
        {
            if (spec.Row == person)
            {
                return spec.Name;
            }
        }

        return $"Person {Number(person)}";
    }

    /// <summary>
    ///     An item's per-instance value by its type: a bonus on weapons and armor (types 1 to 10), the spell on a scroll
    ///     (type 12). The game reads it for no other type, so nothing shows for those; a plain number shows when the
    ///     type is not known (no tables, or an item they do not hold). Nothing for 0.
    /// </summary>
    private static string ItemValue(TravelsSaveNames names, int item, byte value)
    {
        if (value == 0)
        {
            return string.Empty;
        }

        if (!names.ItemTypes.TryGetValue(item, out var type))
        {
            return $", value {Number(value)}";
        }

        return type switch
        {
            >= 1 and <= 10 => $", +{Number(value)}",
            12 => $", spell {Named(names.Spells, value)}",
            _ => string.Empty
        };
    }

    private static string ItemName(TravelsSaveNames names, int item) => Named(names.Items, item);

    private static string MapName(TravelsSaveNames names, sbyte map) => Named(names.Maps, map);

    private static string Named(IReadOnlyDictionary<int, string> table, int id) =>
        table.TryGetValue(id, out var name) ? $"{name} ({Number(id)})" : Number(id);

    private static string Named(IReadOnlyList<string> table, int index) =>
        index >= 0 && index < table.Count ? $"{table[index]} ({Number(index)})" : Number(index);

    private static string Facing(sbyte facing) =>
        facing is >= 1 and <= 4 ? Facings[facing - 1] : Number(facing);

    private static string Cell(sbyte x, sbyte y) => $"{Number(x)}, {Number(y)}";

    private static string Pair(short value, short maximum) => $"{Number(value)} / {Number(maximum)}";

    private static string YesNo(bool value) => value ? "yes" : "no";

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}

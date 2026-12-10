using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Saves;

/// <summary>
///     The Stormhold save decode against <see cref="TravelsSaveFixture" />. Every expected value below is derived by
///     hand from the fixture's writes and the written layout (offsets counted from the record start; the name
///     "Åsa Nø" is 8 UTF bytes, so the fixed part starts at byte 10), never read back from the reader. Other stored
///     values name record 1's places from the end of the name: "byte 24 after the name" is record byte 34.
/// </summary>
public sealed class TravelsSaveGameTests
{
    [Fact]
    public void StormholdRecordOneDecodesEveryFieldAtItsOffset()
    {
        var save = TravelsSaveGame.Parse(Store(TravelsSaveFixture.StormholdRecords()));
        var character = save.Character;

        Assert.Equal(BethesdaGame.Stormhold, save.Game);
        Assert.Equal("Åsa Nø", character.Name);
        Assert.Equal((3, 2), ((int)character.ClassIndex, (int)character.Race));
        Assert.Equal(new short[] { 4, 120, 55, 60, 21, 30, 44, 50, 1, 7 }, character.Stats.ToArray());
        Assert.Equal(new short[] { 30, 0, 31, 0, 32, 2, 33, 0, 34, 0, 35, 0, 36, 0, 37, 0 }, character.Attributes.ToArray());
        Assert.Equal(5, character.MagickaMultiplier);
        Assert.Equal(new short[] { 1, 40, 0 }, character.Skills.Take(3).ToArray());
        Assert.Equal(new short[] { 14, 53, 9 }, character.Skills.Skip(39).ToArray());
        Assert.Equal(2, character.InventoryCount);
        Assert.Equal(new sbyte[] { -1, 2, 9, 0 }, character.InventoryItems.Take(4).ToArray());
        Assert.Equal(new[] { 3_997_699, 4_063_234, 1, 0 }, character.InventoryValues.Take(4).ToArray());
        Assert.Equal(new sbyte[] { 1, 0, 2, 0, 0, 0, 0 }, character.Equipment.ToArray());
        Assert.Equal((2, 2), (character.SpellMask, (int)character.ReadiedSpell));
        Assert.Equal((13, 1), ((int)character.GiftPoints, (int)character.WardenVisitsAnnounced));
        Assert.Equal(0x0C, character.Ailments);
        Assert.Equal(new short[] { 1028, 1285, 1542 }, character.AilmentTimes.ToArray());
        Assert.Equal(new TravelsSavePlace(3, 12, 7, 2), character.Place);
        Assert.Equal(new TravelsSavePlace(5, 4, 6, 4), character.Remembered);
        Assert.Equal(8, character.SpellBytes[1]);
        Assert.Equal(1, character.SpellBytes.Count(value => value != 0));
        Assert.Equal(77, character.TargetSerial);
        // Record 1's offsets count from the end of the name (10 bytes here): the specification's +24, +25, ...
        Assert.Equal(
            new (int, int, long)[]
            {
                (1, 24, 0x11), (1, 25, 0x01020304), (1, 63, 0x0B0B), (1, 65, 0x0C0C), (1, 286, 0x0303), (1, 297, 1),
                (1, 333, 0x0707), (1, 335, 1), (1, 336, 0), (1, 337, 1)
            },
            character.Open.Select(value => (value.Record, value.Offset, value.Value)).ToArray());
        Assert.Empty(save.Trailing);
    }

    [Fact]
    public void ObjectTablesLandOnTheirMapsAndTheCampRecordReadsInOrder()
    {
        var save = TravelsSaveGame.Parse(Store(TravelsSaveFixture.StormholdRecords()));

        Assert.Equal(37, save.Maps.Length);
        Assert.Equal(Enumerable.Range(1, 37), save.Maps.Select(map => map.Map));
        var monster = Assert.Single(save.Maps.SelectMany(map => map.Monsters));
        Assert.Single(save.Maps[2].Monsters); // record 3 is map 3
        Assert.Equal((77, 2, 18, 20, 21, 3, 0, 0L),
            ((int)monster.Serial, (int)monster.Type, (int)monster.HitPoints, (int)monster.X, (int)monster.Y,
                (int)monster.Map, (int)monster.State, monster.Time));
        Assert.Equal(new TravelsSaveChest(6, 9, 2, 2, 5, 2, 300, 3), Assert.Single(save.Maps[4].Chests)); // record 41
        Assert.Equal(new TravelsSaveBag(11, 4, 1, 301, 2, 3), Assert.Single(save.Maps[0].Bags)); // record 74: the camp
        Assert.Empty(save.Maps[0].Monsters);
        Assert.Empty(save.Maps[0].Chests);

        var camp = Assert.IsType<TravelsSaveCamp>(save.Camp);
        Assert.Equal((90, 80), ((int)camp.ItemSerialCounter, (int)camp.MonsterSerialCounter));
        Assert.Equal(new[] { true, true, false, true, true, true, false }, camp.Present.ToArray());
        Assert.Equal(new short[] { 10, 20, 30, 40 }, camp.ShownNumbers.ToArray());
        Assert.Equal((2, true, 250, 75, true),
            ((int)camp.WardenVisits, camp.WardenInCamp, (int)camp.Person4Number, (int)camp.Person5Number,
                camp.Person5Notice));
        Assert.Equal(
            new (int, long)[]
            {
                (11, 1), (12, 0), (13, 0), (14, 0), (15, 0), (16, 1), (17, 0), (18, 0x100), (20, 0x101), (22, 0x102),
                (24, 0x103), (34, 0x200), (36, 0x201), (38, 0x202), (40, 0x203), (42, 1), (43, 2), (44, 3), (45, 4),
                (46, 5), (47, 6), (48, 7), (49, 8)
            },
            camp.Open.Select(value => (value.Offset, value.Value)).ToArray());
        Assert.All(camp.Open, value => Assert.Equal(111, value.Record));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TheNameLengthGovernsEveryLaterOffset(int adjust)
    {
        // Control: a name length one byte off must not decode (one byte more reads the class's high byte as a NUL
        // and runs off the record's end; one byte less splits the two-byte ø).
        var records = TravelsSaveFixture.StormholdRecords(TravelsSaveFixture.StormholdCharacter(nameLengthAdjust: adjust));
        Assert.Throws<InvalidDataException>(() => TravelsSaveGame.Parse(Store(records)));
    }

    [Fact]
    public void TrailingBytesAreIgnoredAsTheGameDoesButReported()
    {
        var records = TravelsSaveFixture.StormholdRecords([.. TravelsSaveFixture.StormholdCharacter(), 0xAA, 0xBB]);
        records[41] = [.. records[41], 0xCC];

        var save = TravelsSaveGame.Parse(Store(records));

        Assert.Equal("Åsa Nø", save.Character.Name);
        Assert.Equal(77, save.Character.TargetSerial);
        Assert.Equal(new[] { (1, 2), (41, 1) }, save.Trailing.ToArray());
    }

    [Fact]
    public void AStoreCutShortFailsAsTheGamesLoadWould()
    {
        var missingLast = TravelsSaveFixture.StormholdRecords();
        missingLast.Remove(111);
        var error = Assert.Throws<InvalidDataException>(() => TravelsSaveGame.Parse(Store(missingLast)));
        Assert.Contains("cut short", error.Message, StringComparison.Ordinal);

        var shortCharacter = TravelsSaveFixture.StormholdCharacter();
        Assert.Throws<InvalidDataException>(() =>
            TravelsSaveGame.Parse(Store(TravelsSaveFixture.StormholdRecords(shortCharacter[..^1]))));

        var overcounted = TravelsSaveFixture.StormholdRecords();
        overcounted[3] = [0, 0, 0, 2, .. TravelsSaveFixture.Monster()]; // two monsters claimed, one stored
        Assert.Throws<InvalidDataException>(() => TravelsSaveGame.Parse(Store(overcounted)));
    }

    [Fact]
    public void TheLastRecordsLengthTellsTheGame()
    {
        var dawnstar = TravelsSaveFixture.DawnstarRecords();
        Assert.Equal(BethesdaGame.Dawnstar, TravelsSaveGame.Parse(Store(dawnstar)).Game);

        // Between the two lengths: Dawnstar's record with extra bytes.
        var longDawnstar = TravelsSaveFixture.DawnstarRecords(last: [.. TravelsSaveFixture.DawnstarTown(), 0x7E]);
        var dawnstarWithTrailing = TravelsSaveGame.Parse(Store(longDawnstar));
        Assert.Equal(BethesdaGame.Dawnstar, dawnstarWithTrailing.Game);
        Assert.Equal(new[] { (111, 1) }, dawnstarWithTrailing.Trailing.ToArray());

        // Longer than Stormhold's: Stormhold's record, its extra byte reported as the game ignores it.
        var longer = TravelsSaveFixture.StormholdRecords(last: [.. TravelsSaveFixture.StormholdCamp(), 0x7E]);
        var save = TravelsSaveGame.Parse(Store(longer));
        Assert.Equal(BethesdaGame.Stormhold, save.Game);
        Assert.Equal(new[] { (111, 1) }, save.Trailing.ToArray());

        var neither = TravelsSaveFixture.StormholdRecords(last: new byte[TravelsSaveGame.DawnstarLastRecordLength - 1]);
        var error = Assert.Throws<InvalidDataException>(() => TravelsSaveGame.Parse(Store(neither)));
        Assert.Contains("37 bytes", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DawnstarReadsTheDistinctCharacterAndTownFields()
    {
        var save = TravelsSaveGame.Parse(Store(TravelsSaveFixture.DawnstarRecords()));
        var progress = Assert.IsType<DawnstarSaveProgress>(save.Character.Dawnstar);
        var town = Assert.IsType<DawnstarSaveTown>(save.Town);
        Assert.Null(save.Camp);
        Assert.Empty(save.Trailing);
        Assert.Equal((0x11, 0x01020304, 4, 123, 0x38),
            ((int)progress.EligibleAttributes, progress.Gold, (int)progress.RumorStage,
                (int)progress.SanctuaryArmorBonus, (int)progress.TraitorState));
        Assert.Equal((2, 0, true, true),
            (progress.TraitorIndex, progress.TraitorAnswerCount, progress.AmbushesOver, progress.GehenothRoaming));
        Assert.Equal((true, false, true), (progress.BlizzardRune, progress.GuardianRune, progress.CampWard));
        Assert.Equal("800000000000000000000001", Convert.ToHexString(progress.ClueFlags.AsSpan()));
        Assert.Equal((123, 456, true), ((int)town.ItemSerialCounter, (int)town.MonsterSerialCounter, town.DeathResponsePending));
        Assert.Equal(new DawnstarSaveChampion(3, 11, true, 2), town.Champions[2]);
        Assert.Equal((3, 12, 7, 2),
            ((int)save.Character.Place.Map, (int)save.Character.Place.X, (int)save.Character.Place.Y, (int)save.Character.Place.Facing));

        var fields = ClassicTravelsSaveFields.Fields(save, Names());
        Assert.Equal("Chung", Value(fields, "Clues", "Traitor"));
        Assert.Equal("0x38", Value(fields, "Clues", "Traitor state"));
        Assert.Equal("Attempts 3, points 11, Befriend used yes, Threaten failed", Value(fields, "Champions", "Chung"));
        Assert.Equal(2, fields.Count(field => field.Section == "Inventory"));
        Assert.Equal("first greeting pending", Value(fields, "Town", "Weapon Peddler"));
    }

    [Fact]
    public void FieldsNameEveryNumberFromTheGamesTables()
    {
        var save = TravelsSaveGame.Parse(Store(TravelsSaveFixture.StormholdRecords(), J2meStoreContainer.NumberedFolder));
        var fields = ClassicTravelsSaveFields.Fields(save, Names());

        Assert.Equal("es_gamestate4711", Value(fields, "Save", "Store"));
        Assert.Equal("1970-01-01 00:00:01 UTC", Value(fields, "Save", "Last modified"));
        Assert.Equal("Numbered record files", Value(fields, "Save", "Container"));
        Assert.Equal("Åsa Nø", Value(fields, "Character", "Name"));
        Assert.Equal("Breton (2)", Value(fields, "Character", "Race"));
        Assert.Equal("Nightblade (3)", Value(fields, "Character", "Class"));
        Assert.Equal("120 / 10", Value(fields, "Character", "Level XP"));
        Assert.Equal("55 / 60", Value(fields, "Character", "Health"));
        Assert.Equal("Blind (3); Vampirism (4), time left 1028", Value(fields, "Character", "Ailments"));
        Assert.Equal("32 (increases 2)", Value(fields, "Attributes", "Willpower"));
        Assert.Equal("30", Value(fields, "Attributes", "Strength"));
        Assert.Equal("rank 1, percentage 40", Value(fields, "Skills", "Axe"));
        Assert.Equal("rank 14, percentage 53, third value 9", Value(fields, "Skills", "Speechcraft"));
        Assert.Equal("Shock (2)", Value(fields, "Spells", "Known spells"));
        Assert.Equal("Shock (2)", Value(fields, "Spells", "Readied spell"));
        Assert.Equal("Third Hall (3)", Value(fields, "Place", "Map"));
        Assert.Equal("12, 7", Value(fields, "Place", "Cell"));
        Assert.Equal("east", Value(fields, "Place", "Facing"));
        Assert.Equal("Fifth Hall (5), 4, 6, west", Value(fields, "Place", "Return place"));

        Assert.Equal("Miner Pick (1), equipped, +3", Value(fields, "Inventory", "1"));
        Assert.Equal("Scroll (2), spell Shock (2)", Value(fields, "Inventory", "2"));
        // A Gem's type (11) has no per-instance value in the game: its stored 1 shows nowhere.
        Assert.Equal("Gem (9) (past the stored count)", Value(fields, "Inventory", "3"));
        Assert.DoesNotContain(fields, field => field is { Section: "Inventory", Name: "4" });
        Assert.Equal("Miner Pick (1)", Value(fields, "Equipment", "Weapon"));
        Assert.Equal("Scroll (2)", Value(fields, "Equipment", "Boots"));
        Assert.Equal(2, fields.Count(field => field.Section == "Equipment"));

        Assert.Equal("Rat (2), 20, 21, health 18", Value(fields, "Monsters", "Third Hall (3)"));
        Assert.Equal("6, 9: Scroll (2), spell Frost (3), lock tier 2, level 5, opened",
            Value(fields, "Chests", "Fifth Hall (5)"));
        Assert.Equal("11, 4: Miner Pick (1), +2, dropped by the player", Value(fields, "Dropped items", "Dungeon Camp (1)"));

        Assert.Equal("in the camp", Value(fields, "Camp", "Arantamo"));
        Assert.Equal("gone", Value(fields, "Camp", "Favela Dralor"));
        Assert.Equal("in the camp", Value(fields, "Camp", "Helga"));
        Assert.Equal("gone", Value(fields, "Camp", "Varus"));
        Assert.Equal("yes", Value(fields, "Camp", "Warden in the camp"));

        Assert.Equal("90", Value(fields, "Other stored values", "Item serial counter"));
        Assert.Equal("40", Value(fields, "Other stored values", "Vander, number in text"));
        Assert.Equal("250", Value(fields, "Other stored values", "Beneca, number in text"));
        Assert.Equal("yes", Value(fields, "Other stored values", "Helga, notice"));
        Assert.Equal("1285", Value(fields, "Other stored values", "Ailment 5, time left"));
        Assert.Equal("1542", Value(fields, "Other stored values", "Ailment 7, time left"));
        Assert.DoesNotContain(fields, field => field.Name == "Ailment 4, time left"); // set: shown under Ailments
        Assert.Equal("17", Value(fields, "Other stored values", "Record 1, byte 24 after the name"));
        Assert.Equal("256", Value(fields, "Other stored values", "Record 111, byte 18"));
        Assert.Equal("8", Value(fields, "Other stored values", "Spell 2 byte"));

        // Rows named by the game's data or by place are not labels to translate; fixed labels are.
        Assert.All(fields.Where(field => field.Section is "Inventory" or "Monsters" or "Camp" && field.Name != "Warden visits"
                && field.Name != "Warden in the camp"),
            field => Assert.True(field.IsSourceName, field.Name));
        Assert.False(Assert.Single(fields, field => field.Name == "Race").IsSourceName);
        Assert.All(fields.Where(field => field.Section == "Equipment"), field => Assert.False(field.IsSourceName, field.Name));
        // The slot name goes through its ClassicSave_Field_ key, as the record view and the report show it.
        Assert.Equal("Arme", ClassicSaveDetails.DisplayFieldName(
            Assert.Single(fields, field => field is { Section: "Equipment", Name: "Weapon" }),
            key => key == "ClassicSave_Field_Weapon" ? "Arme" : key));
    }

    [Fact]
    public void WithoutTheGameEveryNumberShowsAsStored()
    {
        var save = TravelsSaveGame.Parse(Store(TravelsSaveFixture.StormholdRecords(), J2meStoreContainer.NumberedFolder));
        var fields = ClassicTravelsSaveFields.Fields(save, TravelsSaveNames.None);

        Assert.Equal("2", Value(fields, "Character", "Race"));
        Assert.Equal("3", Value(fields, "Place", "Map"));
        Assert.Equal("1, equipped, value 3", Value(fields, "Inventory", "1"));
        Assert.Equal("2, value 2", Value(fields, "Inventory", "2"));
        Assert.Equal("2, 20, 21, health 18", Value(fields, "Monsters", "3"));
        Assert.Equal("2", Value(fields, "Spells", "Known spells"));
        // The ailment names are the game's status-screen words the app already carries, not install data.
        Assert.Equal("Blind (3); Vampirism (4), time left 1028", Value(fields, "Character", "Ailments"));
    }

    [Fact]
    public void TryReadOpensAFreeJ2meStoreAndLeavesOtherStoresAlone()
    {
        using var temp = new BethesdaMultitool.Tests.Helpers.CliExeRunner.TempDirectory();
        var metadata = TravelsSaveFixture.WriteFreeJ2me(temp.Path, "save1", TravelsSaveFixture.StoreName, 1_000,
            TravelsSaveFixture.StormholdRecords());
        var other = TravelsSaveFixture.WriteFreeJ2me(temp.Path, "first", "elder_firsttime", 2_000,
            new Dictionary<int, byte[]> { [1] = [1] });

        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(metadata));
        Assert.Equal(BethesdaGame.Stormhold, details.Game);
        Assert.Equal(metadata, details.SourcePath);
        Assert.Equal("Åsa Nø", Value([.. details.Fields], "Character", "Name"));
        // The game loads the newest store, which is not this one: the row says which it loads.
        Assert.Equal("elder_firsttime", Value([.. details.Fields], "Save", "Store the game loads"));

        Assert.Null(ClassicSaveDetails.TryRead(other));

        // A store under the save name is a save, so one cut short is an error, never silence.
        var cut = TravelsSaveFixture.StormholdRecords();
        cut.Remove(111);
        var cutMetadata = TravelsSaveFixture.WriteFreeJ2me(Path.Combine(temp.Path, "cut"), "save2", "es_gamestate9", 3_000,
            cut);
        Assert.Throws<InvalidDataException>(() => ClassicSaveDetails.TryRead(cutMetadata));
    }

    [Theory]
    [InlineData(253_402_300_799_999L, "9999-12-31 23:59:59 UTC")]
    [InlineData(253_402_300_800_000L, "253402300800000 ms since 1970 (outside the calendar)")]
    [InlineData(-62_135_596_800_000L, "0001-01-01 00:00:00 UTC")]
    [InlineData(-62_135_596_800_001L, "-62135596800001 ms since 1970 (outside the calendar)")]
    [InlineData(long.MaxValue, "9223372036854775807 ms since 1970 (outside the calendar)")]
    public void ATimeOutsideTheCalendarShowsAsStoredAndTheSaveStillReads(long time, string expected)
    {
        using var temp = new BethesdaMultitool.Tests.Helpers.CliExeRunner.TempDirectory();
        var metadata = TravelsSaveFixture.WriteFreeJ2me(temp.Path, "save1", TravelsSaveFixture.StoreName, time,
            TravelsSaveFixture.StormholdRecords());

        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(metadata));
        Assert.Equal(expected, Value([.. details.Fields], "Save", "Last modified"));
        Assert.Equal("Åsa Nø", Value([.. details.Fields], "Character", "Name"));
    }

    [Fact]
    public void AStoreWhoseMetadataCannotBeOpenedIsSkippedNotFatal()
    {
        using var temp = new BethesdaMultitool.Tests.Helpers.CliExeRunner.TempDirectory();
        TravelsSaveFixture.WriteFreeJ2me(temp.Path, "good", TravelsSaveFixture.StoreName, 1_000,
            TravelsSaveFixture.StormholdRecords());
        var locked = TravelsSaveFixture.WriteFreeJ2me(temp.Path, "held", "es_gamestate77", 2_000,
            TravelsSaveFixture.StormholdRecords());

        // Held open with no sharing (Windows refuses the read; elsewhere the lock is advisory and both list).
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var names = J2meRecordStoreFiles.ListFreeJ2mePlus(temp.Path).Select(store => store.Name).ToArray();
            Assert.Contains(TravelsSaveFixture.StoreName, names);
            if (OperatingSystem.IsWindows())
            {
                Assert.DoesNotContain("es_gamestate77", names);
            }
        }
    }

    [Fact]
    public void TryReadOpensANumberedFolderOfAllRecords()
    {
        using var temp = new BethesdaMultitool.Tests.Helpers.CliExeRunner.TempDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(temp.Path, "export")).FullName;
        foreach (var (id, bytes) in TravelsSaveFixture.StormholdRecords())
        {
            File.WriteAllBytes(Path.Combine(folder, id.ToString(System.Globalization.CultureInfo.InvariantCulture)), bytes);
        }

        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(folder));
        Assert.Equal("Numbered record files", Value([.. details.Fields], "Save", "Container"));
        Assert.Equal("12, 7", Value([.. details.Fields], "Place", "Cell"));

        // Three numbered files are not a save's shape and not under a save name: not claimed.
        var small = Directory.CreateDirectory(Path.Combine(temp.Path, "small")).FullName;
        for (var id = 1; id <= 3; id++)
        {
            File.WriteAllBytes(Path.Combine(small, id.ToString(System.Globalization.CultureInfo.InvariantCulture)), [1]);
        }

        Assert.Null(ClassicSaveDetails.TryRead(small));
    }

    private static TravelsSaveNames Names() => new(
        ["Barbarian", "Battlemage", "Knight", "Nightblade"],
        ["Redguard", "Nord", "Breton"],
        new Dictionary<int, string> { [1] = "Miner Pick", [2] = "Scroll", [9] = "Gem" }.ToImmutableDictionary(),
        new Dictionary<int, sbyte> { [1] = 1, [2] = 12, [9] = 11 }.ToImmutableDictionary(),
        new Dictionary<int, string> { [1] = "Fire", [2] = "Shock", [3] = "Frost" }.ToImmutableDictionary(),
        new Dictionary<int, string> { [2] = "Rat" }.ToImmutableDictionary(),
        new Dictionary<int, string> { [1] = "Dungeon Camp", [3] = "Third Hall", [5] = "Fifth Hall" }.ToImmutableDictionary());

    private static string Value(List<ClassicSaveField> fields, string section, string name) =>
        Assert.Single(fields, field => field.Section == section && field.Name == name).Value;

    private static J2meRecordStore Store(
        Dictionary<int, byte[]> records,
        J2meStoreContainer container = J2meStoreContainer.FreeJ2mePlus) =>
        new(new J2meRecordStoreInfo(TravelsSaveFixture.StoreName, 1_000, "The Elder Scrolls", container,
                Path.Combine(Path.GetTempPath(), "no-such-folder", "save.rms"), [.. records.Keys.Order()]),
            records.ToImmutableDictionary());
}

using System.Collections.Immutable;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Saves;

/// <summary>
///     The Oblivion mobile save decode (record 1 of the store <c>ESO</c>). Every expected value below is derived by hand
///     from the bytes written here and the written layout (the actor record starts at 6 + n, n the script path's
///     length), never read back from the reader. <see cref="EmulatorHeader" /> is the one real record: what
///     FreeJ2ME-Plus 1.52 stored when the 2006-7-14 JAR's Custom Controls "Save Changes" ran before any game.
/// </summary>
public sealed class OblivionMobileSaveTests
{
    /// <summary>Measured: the record file FreeJ2ME-Plus wrote (keys '7', '9', '3', sound 0, no game).</summary>
    private static readonly byte[] EmulatorHeader = [0x37, 0x39, 0x33, 0x00, 0x00];

    private const string EnglishSuite = "Elder Scrolls";
    private const string ChinaSuite = "上古卷轴IV湮灭";

    [Fact]
    public void TheEmulatorsHeaderOnlyRecordReadsAsSettingsWithoutAGame()
    {
        var save = OblivionMobileSave.Parse(Store(new() { [1] = EmulatorHeader }));

        Assert.Equal((55, 57, 51), ((int)save.QuickHealthKey, (int)save.QuickMagickaKey, (int)save.ToggleAttackKey));
        Assert.Equal((0, 0), ((int)save.Sound, (int)save.GamePresent));
        Assert.Null(save.Game);
        Assert.Equal(0, save.TrailingBytes);

        var fields = ClassicOblivionMobileSaveFields.Fields(save, OblivionMobileSaveNames.None);
        Assert.Equal("English (2006-7-14, 2006-9-8)", Value(fields, "Save", "Build"));
        Assert.Equal("7 (55)", Value(fields, "Settings", "Quick Health key"));
        Assert.Equal("9 (57)", Value(fields, "Settings", "Quick Magicka key"));
        Assert.Equal("3 (51)", Value(fields, "Settings", "Toggle Attack key"));
        Assert.Equal("off (stored 0)", Value(fields, "Settings", "Sound"));
        Assert.Equal("no", Value(fields, "Settings", "Game in progress"));
        Assert.DoesNotContain(fields, field => field.Section is "Character" or "Attributes" or "Inventory");
    }

    [Fact]
    public void AFullRecordDecodesEveryFieldAtItsOffset()
    {
        var record = FullRecord();
        // 36 + n + m + 2k with n = 10, m = 10, k = 3.
        Assert.Equal(62, record.Length);

        var save = OblivionMobileSave.Parse(Store(new() { [1] = record }));
        var game = Assert.IsType<OblivionMobileSaveGame>(save.Game);
        var player = game.Player;

        Assert.Equal((35, 42, -6), ((int)save.QuickHealthKey, (int)save.QuickMagickaKey, (int)save.ToggleAttackKey));
        Assert.Equal((1, 1), ((int)save.Sound, (int)save.GamePresent));
        Assert.Equal("/l03_3.scr", game.ScriptPath);
        Assert.Equal((1, 4), ((int)player.SlotPlusOne, (int)player.ClassRow));
        Assert.Equal(0x012345, player.Experience);
        Assert.Equal(12, player.Level);
        Assert.Equal(new short[] { 45, 20, -2, 100, 300, 7 },
            new[] { player.Strength, player.Intelligence, player.Agility, player.MovementSpeed, player.Endurance, player.Willpower });
        Assert.Equal(3, player.WeaponRow);
        Assert.Equal((300, 150, 1), ((int)player.DetectionRange, (int)player.AttackRange, (int)player.Team));
        Assert.Equal(0xABCD, player.Gold);
        Assert.Equal("/oh_pc.cml", player.SpriteSet);
        Assert.True(game.ItemsLoaded);
        Assert.Equal(
            new[] { new OblivionMobileSaveItem(0x80, 3), new OblivionMobileSaveItem(0x81, 7), new OblivionMobileSaveItem(0x02, 1) },
            game.Items.ToArray());
        Assert.Equal((true, 0), (game.Items[0].Equipped, game.Items[0].Category));
        Assert.Equal((true, 1), (game.Items[1].Equipped, game.Items[1].Category));
        Assert.Equal((false, 2), (game.Items[2].Equipped, game.Items[2].Category));
        Assert.Equal(0, save.TrailingBytes);
        Assert.Empty(save.OtherRecordIds);
    }

    [Fact]
    public void FieldsShowStoredNumbersWithoutTheInstallAndNameWhatIsNotSaved()
    {
        var save = OblivionMobileSave.Parse(Store(new() { [1] = FullRecord() }));
        var fields = ClassicOblivionMobileSaveFields.Fields(save, OblivionMobileSaveNames.None);

        Assert.Equal("# (35)", Value(fields, "Settings", "Quick Health key"));
        Assert.Equal("* (42)", Value(fields, "Settings", "Quick Magicka key"));
        Assert.Equal("code -6", Value(fields, "Settings", "Toggle Attack key"));
        Assert.Equal("on (stored 1)", Value(fields, "Settings", "Sound"));
        Assert.Equal("yes", Value(fields, "Settings", "Game in progress"));
        Assert.Equal("Champion (not saved: the game names the player on load)", Value(fields, "Character", "Name"));
        Assert.Equal("4", Value(fields, "Character", "Class"));
        Assert.Equal("12", Value(fields, "Character", "Level"));
        Assert.Equal("74565", Value(fields, "Character", "Experience"));
        Assert.Equal("43981", Value(fields, "Character", "Gold"));
        Assert.Equal("3", Value(fields, "Character", "Weapon"));
        Assert.Equal("not saved (refilled on load)", Value(fields, "Character", "Health"));
        Assert.Equal("/l03_3.scr", Value(fields, "Character", "Level script"));
        Assert.Equal("/oh_pc.cml", Value(fields, "Character", "Sprite set"));
        Assert.Equal("45 (shown as 135)", Value(fields, "Attributes", "Strength"));
        Assert.Equal("-2 (shown as -6)", Value(fields, "Attributes", "Agility"));
        Assert.Equal("not saved (0 after a load)", Value(fields, "Attributes", "Personality"));
        Assert.Equal("100", Value(fields, "Attributes", "Movement speed"));
        Assert.Equal("300", Value(fields, "Attributes", "Detection range"));
        Assert.Equal("150", Value(fields, "Attributes", "Attack range"));
        Assert.Equal("1", Value(fields, "Attributes", "Team"));
        Assert.Equal("weapon 3, equipped", Value(fields, "Inventory", "1"));
        Assert.Equal("armor 7, equipped", Value(fields, "Inventory", "2"));
        Assert.Equal("potion 1", Value(fields, "Inventory", "3"));
        Assert.Equal("1", Value(fields, "Other stored values", "Actor slot plus one"));
        // Fixed labels go through their ClassicSave_Field_ key; inventory entries are numbers.
        Assert.All(fields.Where(field => field.Section == "Inventory"), field => Assert.True(field.IsSourceName));
        Assert.Equal("Vitesse", ClassicSaveDetails.DisplayFieldName(
            Assert.Single(fields, field => field.Name == "Movement speed"),
            key => key == "ClassicSave_Field_Movementspeed" ? "Vitesse" : key));
    }

    [Fact]
    public void TheInstallsTextNamesTheClassAndItsBuildDecidesTheSoundByte()
    {
        var save = OblivionMobileSave.Parse(Store(new() { [1] = FullRecord() }));
        // The install wins over the store's English suite name. Text id 8 + row names the class.
        var names = new OblivionMobileSaveNames(OblivionMobileSaveBuild.China, null, id => id == 12 ? "Archer" : null);
        var fields = ClassicOblivionMobileSaveFields.Fields(save, names);

        Assert.Equal("Archer (4)", Value(fields, "Character", "Class"));
        Assert.Equal("China (2007-9-10, 2007-9-20, 2007-12-4)", Value(fields, "Save", "Build"));
        Assert.Equal("off (stored 1)", Value(fields, "Settings", "Sound"));
        Assert.Equal("勇者 (not saved: the game names the player on load)", Value(fields, "Character", "Name"));
    }

    [Theory]
    [InlineData(ChinaSuite, 0, "on (stored 0)")]
    [InlineData("SGJZIVYM", 1, "off (stored 1)")]
    [InlineData(EnglishSuite, 1, "on (stored 1)")]
    [InlineData("Some Other Suite", 0, "stored 0: on in a China build, off in an English build")]
    [InlineData("Some Other Suite", 1, "stored 1: off in a China build, on in an English build")]
    public void WithoutTheInstallTheStoresSuiteNamesTheBuild(string owner, int sound, string expected)
    {
        var save = OblivionMobileSave.Parse(Store(new() { [1] = [0x37, 0x39, 0x33, (byte)sound, 0x00] }, owner));

        Assert.Equal(expected, Value(ClassicOblivionMobileSaveFields.Fields(save, OblivionMobileSaveNames.None), "Settings",
            "Sound"));
    }

    [Fact]
    public void AnItemCountTheGameReadsAsNegativeKeepsTheStoredEntriesAndSaysNoneLoad()
    {
        // Count 130 with only two entries after it: the game loads no items and reads nothing more.
        var record = Concat(Header(), PathBytes("/l03_3.scr"), Actor(), [0x82, 0x00, 0x05, 0x01, 0x02]);
        var save = OblivionMobileSave.Parse(Store(new() { [1] = record }));
        var game = Assert.IsType<OblivionMobileSaveGame>(save.Game);

        Assert.False(game.ItemsLoaded);
        Assert.Equal(130, game.StoredItemCount);
        Assert.Equal(new[] { new OblivionMobileSaveItem(0x00, 5), new OblivionMobileSaveItem(0x01, 2) }, game.Items.ToArray());
        Assert.Equal(0, save.TrailingBytes);
        Assert.Equal("130, 2 entries stored: negative as the game reads it, so it loads no items",
            Value(ClassicOblivionMobileSaveFields.Fields(save, OblivionMobileSaveNames.None), "Inventory", "Item count"));
    }

    [Fact]
    public void ALevelWordWithoutItsSignFillKeepsTheLowByteAndShowsBoth()
    {
        // Level bytes 00 FF: the loader keeps FF as a signed byte (-1); the game would have written FF FF.
        var actor = Actor();
        actor[5] = 0x00;
        actor[6] = 0xFF;
        var save = OblivionMobileSave.Parse(Store(new() { [1] = Concat(Header(), PathBytes("/l03_3.scr"), actor, [0]) }));

        Assert.Equal(-1, save.Game!.Player.Level);
        var fields = ClassicOblivionMobileSaveFields.Fields(save, OblivionMobileSaveNames.None);
        Assert.Equal("0x00FF", Value(fields, "Other stored values", "Level, both stored bytes"));
        Assert.DoesNotContain(fields, field => field.Name == "Weapon, both stored bytes");
    }

    [Fact]
    public void OnlyGameByteOneCarriesAGameAndExtraBytesAreReported()
    {
        var save = OblivionMobileSave.Parse(Store(new() { [1] = [0x37, 0x39, 0x33, 0x00, 0x02, 0xAA], [2] = [1] }));

        Assert.Null(save.Game);
        Assert.Equal(1, save.TrailingBytes);
        Assert.Equal(2, Assert.Single(save.OtherRecordIds));
        var fields = ClassicOblivionMobileSaveFields.Fields(save, OblivionMobileSaveNames.None);
        Assert.Equal("no (stored 2)", Value(fields, "Settings", "Game in progress"));
        Assert.Equal("1", Value(fields, "Other stored values", "Record 1, trailing bytes"));
        Assert.Equal("stored, never read by the game", Value(fields, "Other stored values", "Record 2"));

        var longer = OblivionMobileSave.Parse(Store(new() { [1] = Concat(FullRecord(), [0, 0]) }));
        Assert.Equal(2, longer.TrailingBytes);
    }

    [Fact]
    public void RecordsTheGameWouldFailToLoadAreRefused()
    {
        // No record 1.
        Assert.Throws<InvalidDataException>(() => OblivionMobileSave.Parse(Store(new() { [2] = EmulatorHeader })));
        // Shorter than the header.
        Assert.Throws<InvalidDataException>(() => OblivionMobileSave.Parse(Store(new() { [1] = [0x37, 0x39, 0x33, 0x00] })));
        // A script length of 128 is negative as the game reads it.
        Assert.Throws<InvalidDataException>(() =>
            OblivionMobileSave.Parse(Store(new() { [1] = Concat(Header(), [0x80], new byte[200]) })));
        // A sprite set length of 128 likewise.
        var actor = Actor();
        actor[28] = 0x80;
        Assert.Throws<InvalidDataException>(() =>
            OblivionMobileSave.Parse(Store(new() { [1] = Concat(Header(), PathBytes("/l03_3.scr"), actor, new byte[200]) })));
        // The actor cut short.
        Assert.Throws<InvalidDataException>(() =>
            OblivionMobileSave.Parse(Store(new() { [1] = Concat(Header(), PathBytes("/l03_3.scr"), Actor()[..20]) })));
        // Three items declared, one stored.
        Assert.Throws<InvalidDataException>(() =>
            OblivionMobileSave.Parse(Store(new() { [1] = Concat(Header(), PathBytes("/l03_3.scr"), Actor(), [3, 0x80, 3]) })));
    }

    [Fact]
    public void ANonAsciiPathByteShowsAsAnEscapeNotAGuessedCharacter()
    {
        var record = Concat(Header(), [3, (byte)'/', 0xC4, (byte)'a'], Actor(), [0]);

        Assert.Equal("/\\xC4a", OblivionMobileSave.Parse(Store(new() { [1] = record })).Game!.ScriptPath);
    }

    [Fact]
    public void TheSaveChainOpensTheIndexTheRecordFileAndTheSuiteFolder()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var suite = System.IO.Path.Combine(temp.Path, "save", "rms", EnglishSuite);
        var metadata = TravelsSaveFixture.WriteFreeJ2me(suite, "fa3a65bb03rvnp", OblivionMobileSave.StoreName,
            1_797_242_216_172, new Dictionary<int, byte[]> { [1] = FullRecord() }, EnglishSuite);
        var other = TravelsSaveFixture.WriteFreeJ2me(suite, "zz", "OPTIONS", 10,
            new Dictionary<int, byte[]> { [1] = EmulatorHeader }, EnglishSuite);

        foreach (var path in new[] { metadata, System.IO.Path.ChangeExtension(metadata, ".1"), suite })
        {
            var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(path));
            Assert.Equal(BethesdaGame.OblivionMobile, details.Game);
            Assert.Equal(metadata, details.SourcePath);
            Assert.Equal("ESO", Value([.. details.Fields], "Save", "Store"));
            Assert.Equal("2026-12-14 09:56:56 UTC", Value([.. details.Fields], "Save", "Last modified"));
            Assert.Equal("English (2006-7-14, 2006-9-8)", Value([.. details.Fields], "Save", "Build"));
        }

        // Another store of the suite is not a save, and a Stormhold save is still Stormhold's.
        Assert.Null(ClassicSaveDetails.TryRead(other));
        var stormhold = TravelsSaveFixture.WriteFreeJ2me(System.IO.Path.Combine(temp.Path, "hold"), "s",
            TravelsSaveFixture.StoreName, 5, TravelsSaveFixture.StormholdRecords());
        Assert.Equal(BethesdaGame.Stormhold, ClassicSaveDetails.TryRead(stormhold)!.Game);
    }

    [Fact]
    public void ANumberedFolderNamedEsoIsAStoreAndItsBuildIsNotKnown()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var folder = Directory.CreateDirectory(System.IO.Path.Combine(temp.Path, "ESO")).FullName;
        File.WriteAllBytes(System.IO.Path.Combine(folder, "1"), EmulatorHeader);
        var elsewhere = Directory.CreateDirectory(System.IO.Path.Combine(temp.Path, "notes")).FullName;
        File.WriteAllBytes(System.IO.Path.Combine(elsewhere, "1"), EmulatorHeader);

        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(folder));
        Assert.Equal("not known", Value([.. details.Fields], "Save", "Build"));
        Assert.Equal("Numbered record files", Value([.. details.Fields], "Save", "Container"));
        Assert.Null(ClassicSaveDetails.TryRead(elsewhere));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExploreOpensAnEsoIndexOrRecordFileAsOneSave(bool selectIndex)
    {
        using var temp = new CliExeRunner.TempDirectory();
        var metadata = TravelsSaveFixture.WriteFreeJ2me(temp.Path, "fa3a65bb03rvnp", OblivionMobileSave.StoreName, 10,
            new Dictionary<int, byte[]> { [1] = EmulatorHeader }, EnglishSuite);
        var selected = selectIndex ? metadata : System.IO.Path.ChangeExtension(metadata, ".1");
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(selected));
        var plan = ExploreSourcePlanner.Create(selected, token);
        Assert.Equal(selected, plan.AnalysisPath);
        Assert.Equal(temp.Path, plan.AssetPath);
        using var result = await ClassicGameAnalyzer.LoadAsync(plan.AnalysisPath!, token);
        Assert.Equal(BethesdaGame.OblivionMobile, result.Records.Game);
        var row = Assert.Single(ClassicSaveSlotRecord.Find(result.Records.Game, result.RawResult.FilePath));
        Assert.Equal(metadata, row.SavePath);
        Assert.NotEmpty(row.ReadRows(static label => label)!);
    }

    [Fact]
    public void AFolderInstallListsItsEsoStoreUnderItsSuiteFolder()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var install = Directory.CreateDirectory(System.IO.Path.Combine(temp.Path, "install")).FullName;
        var meta = Directory.CreateDirectory(System.IO.Path.Combine(install, "META-INF")).FullName;
        File.WriteAllText(System.IO.Path.Combine(meta, "MANIFEST.MF"),
            "Manifest-Version: 1.0\r\nMIDlet-Name: Elder Scrolls\r\nMIDlet-1: Elder Scrolls,/icon.png,blt.Main\r\n");
        var suite = System.IO.Path.Combine(install, "save", "rms", EnglishSuite);
        var save = TravelsSaveFixture.WriteFreeJ2me(suite, "a", OblivionMobileSave.StoreName, 10,
            new Dictionary<int, byte[]> { [1] = FullRecord() }, EnglishSuite);
        TravelsSaveFixture.WriteFreeJ2me(suite, "b", "OPTIONS", 20, new Dictionary<int, byte[]> { [1] = [1] }, EnglishSuite);

        Assert.Equal(new[] { save }, ClassicSaveDetails.EnumeratePaths(BethesdaGame.OblivionMobile, install));
        var row = Assert.Single(ClassicSaveSlotRecord.Find(BethesdaGame.OblivionMobile, install));
        Assert.Equal((save, install), (row.SavePath, row.InstallRoot));
        Assert.Equal("save/rms/Elder Scrolls/a.rms", row.FullName);
        // The install holds no startup.scr, so the numbers show as stored.
        Assert.Contains(row.ReadRows(static label => label)!, entry => entry.Value == "weapon 3, equipped");
    }

    /// <summary>Keys '#', '*' and code -6, sound 1, game 1.</summary>
    private static byte[] Header() => [0x23, 0x2A, 0xFA, 0x01, 0x01];

    private static byte[] PathBytes(string path) => [(byte)path.Length, .. path.Select(static c => (byte)c)];

    /// <summary>
    ///     The 29 fixed actor bytes plus "/oh_pc.cml": slot + 1 = 1, class 4, XP 0x012345, level 00 0C, Strength 45,
    ///     Intelligence 20, Agility -2, speed 100, Endurance 300, Willpower 7, weapon 00 03, detection 300, attack 150,
    ///     team 1, gold 0xABCD.
    /// </summary>
    private static byte[] Actor() =>
    [
        0x01, 0x04, 0x01, 0x23, 0x45, 0x00, 0x0C, 0x00, 0x2D, 0x00, 0x14, 0xFF, 0xFE, 0x00, 0x64, 0x01, 0x2C, 0x00, 0x07,
        0x00, 0x03, 0x01, 0x2C, 0x00, 0x96, 0x01, 0xAB, 0xCD, .. PathBytes("/oh_pc.cml")
    ];

    /// <summary>Three items: weapon 3 equipped, armor 7 equipped, potion 1.</summary>
    private static byte[] FullRecord() => Concat(Header(), PathBytes("/l03_3.scr"), Actor(), [0x03, 0x80, 0x03, 0x81, 0x07, 0x02, 0x01]);

    private static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    private static string Value(List<ClassicSaveField> fields, string section, string name) =>
        Assert.Single(fields, field => field.Section == section && field.Name == name).Value;

    private static J2meRecordStore Store(Dictionary<int, byte[]> records, string owner = EnglishSuite) =>
        new(new J2meRecordStoreInfo(OblivionMobileSave.StoreName, 1_000, owner, J2meStoreContainer.FreeJ2mePlus,
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-folder", "save.rms"), [.. records.Keys.Order()]),
            records.ToImmutableDictionary());
}

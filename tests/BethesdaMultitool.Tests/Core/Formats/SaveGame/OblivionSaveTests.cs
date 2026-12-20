using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Oblivion;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Formats.SaveGame.Unreal;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Localization;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.SaveGame.OblivionSaveBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>The invented saves of <see cref="OblivionSaveBuilder" />, read back.</summary>
public sealed class OblivionSaveTests
{
    private static readonly string[] Plugins = ["Oblivion.esm", "Knights.esp"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectingAnOblivionSaveShowsItsEditionAndRecordDetails(bool remastered)
    {
        using var file = new PluginSaveContentsTests.TempFile(remastered ? Remaster() : Original());
        var token = TestContext.Current.CancellationToken;

        var source = ExploreSourcePlanner.Create(file.Path, token);
        Assert.Equal(AnalysisFileType.ClassicGameData, source.AnalysisType);
        Assert.Equal(file.Path, source.AnalysisPath);
        var resolution = Assert.IsType<GameSourceResolution>(source.Resolution);
        Assert.Equal(GameSourceKind.Save, resolution.Kind);
        Assert.Equal(GameSourcePlatform.Unknown, resolution.Platform);
        Assert.Equal(remastered ? "OpenSource_Game_OblivionRemastered" : "OpenSource_Game_Oblivion",
            GameSourceText.GameKey(resolution));

        using var analysis = await ClassicGameAnalyzer.LoadAsync(source.AnalysisPath!, token);
        var row = Assert.Single(ClassicSaveSlotRecord.Find(analysis.Records.Game, analysis.RawResult.FilePath));
        var details = Assert.IsType<List<EsmPropertyEntry>>(row.ReadRows(static key => key));
        Assert.Contains(details, field => field is { Category: "Character", Name: "Name", Value: "Testa" });
        Assert.Contains(details, field => field is { Category: "Location", Name: "Grid", Value: "4, -3" });
        Assert.Contains(details, field => field is { Category: "Plugins", Name: "00", Value: "Oblivion.esm" });
    }

    [Fact]
    public void SaveDetectionLeavesPluginAndOtherUnrealSourcesOnTheirExistingRoutes()
    {
        using var unreal = new PluginSaveContentsTests.TempFile(Remaster("/Script/Other.OtherSave"));
        using var plugin = new PluginSaveContentsTests.TempFile("TES4\0\0\0\0\0\0\0\0"u8.ToArray());

        Assert.Equal(AnalysisFileType.Unknown, FileTypeDetector.Detect(unreal.Path));
        Assert.Equal(AnalysisFileType.EsmFile, FileTypeDetector.Detect(plugin.Path));
    }

    [Fact]
    public void OriginalSave_GivesItsHeader()
    {
        using var file = new PluginSaveContentsTests.TempFile(Original());

        var save = Assert.IsType<OblivionSaveFile>(OblivionSaveFile.TryRead(file.Path));

        var header = save.Header;
        Assert.Equal((12u, "Testa", 7, "Test Cave", 3.25f), (header.SaveNumber, header.PlayerName, header.Level, header.Place,
            header.Days));
        Assert.Equal(new TimeSpan(0, 1, 2, 3, 4), header.PlayedTime);
        Assert.Equal(new DateTime(2026, 5, 17, 10, 20, 30), header.SavedTime);
        Assert.Equal(Plugins, save.Plugins);
        var picture = save.ReadPicture()!;
        Assert.Equal((2, 1), (picture.Width, picture.Height));
        Assert.Equal([1, 2, 3, 4, 5, 6], picture.Rgb);
        Assert.Null(save.Remaster);
    }

    [Fact]
    public void Contents_GiveThePlaceTheVariablesAndTheDeaths()
    {
        var contents = Read(Original());

        Assert.Equal((World, 4, -3, 0u), (contents.World, contents.GridX, contents.GridY, contents.Cell));
        Assert.Equal(new Vector3(16500, -12000, 250), contents.Position);
        Assert.Equal([(0x35u, 433f), (0x36u, 7f), (0x37u, 27f)], contents.Variables);
        Assert.Equal([(Guard, (ushort)3)], contents.Deaths);
        Assert.Equal([World], contents.VisitedWorldspaces);
        Assert.Equal(
            [
                "NPC_", "ACHR", "QUST", "REFR", "REFR", "REFR", "ACRE",
                "REFR", "REFR", "REFR", "REFR", "REFR", "REFR", "ACHR", "ACHR", "ACHR"
            ],
            contents.Changes.Select(change => change.TypeName));
    }

    [Fact]
    public void MadeRecords_GiveTheirEffectsAndEnchantment()
    {
        var contents = Read(Original());

        Assert.Equal([(MadePotion, "ALCH", "Fizz", 0u), (MadeEnchantment, "ENCH", null, 0u), (MadeSword, "WEAP", "Needle", MadeEnchantment)],
            contents.MadeRecords.Select(made => (made.FormId, made.Type, made.Name, made.Enchantment)));
        Assert.Equal(new OblivionMadeEffect("REHE", 12, 0, 30, 8), Assert.Single(contents.MadeRecords[0].Effects));
        Assert.Equal(new OblivionMadeEffect("FIDG", 5, 10, 0, 8), Assert.Single(contents.MadeRecords[1].Effects));
        Assert.Empty(contents.MadeRecords[2].Effects);
    }

    [Theory]
    [InlineData(125, null)]
    [InlineData(127, 12.5f)]
    public void Player_IsReadToTheRecordsLastByte(int minorVersion, float? levelProgress)
    {
        var player = Assert.IsType<OblivionSavedPlayer>(Read(Original((byte)minorVersion)).ReadPlayer());

        Assert.True(player.IsWhole);
        Assert.Equal(levelProgress, player.LevelProgress);
        Assert.Equal((10f, -5f, -2f), (player.Magic[3], player.Script[4], player.Damage[12]));

        // The table holds a value for health that the game never uses; its own stands behind the tables.
        Assert.Equal([-20f, -21f, -22f], player.Damage[8..11]);
        Assert.Equal((31u, 9u, 2u, true), (player.SkillAdvances, player.Fame, player.Infamy, player.IsFemale));
        Assert.Equal(new TimeSpan(0, 1, 2, 3, 4), player.PlayedTime);
        Assert.Equal(Enumerable.Range(100, 34), player.Statistics);
        Assert.Equal((Birthsign, Race, Hair, Eyes), (player.Birthsign, player.Race, player.Hair, player.Eyes));
        Assert.Equal((0.75f, 0x00405A82u, "Testa"), (player.HairLength, player.HairColor, player.Name));
        Assert.Equal((-0.5f, 0.25f), (player.Face[0], player.Face[^1]));
        Assert.Equal([new OblivionActiveEffect(MadePotion, 1)], player.Effects);
        Assert.Equal(1.5f, player.SkillUse[0]);
        Assert.Equal([[5, 0, 0, 0, 0, 0, 0, 0], [1, 0, 0, 0, 0, 0, 0, 2]], player.AttributeUses);
        Assert.Equal([Topic], player.Topics);
        Assert.Equal([new OblivionJournalEntry(Quest, 10, 0), new OblivionJournalEntry(Quest, 20, 2)], player.Journal);
        Assert.Equal(["REHE", "FIDG"], player.KnownEffects);
        var made = Assert.IsType<OblivionCustomClass>(player.CustomClass);
        Assert.Equal(("Tester", "Tries things.", 2u), (made.Name, made.Description, made.Specialization));
        Assert.Equal([0u, 4u], made.Attributes);
        Assert.Equal([13u, 18u, 26u, 27u, 28u, 30u, 31u], made.Skills);
    }

    [Fact]
    public void Player_CarriesWhatTheSaveStates()
    {
        var actor = Read(Original()).ReadPlayer()!.Actor;

        Assert.Equal(new OblivionPlace(World, new Vector3(16500, -12000, 250), new Vector3(0, 0, 1.5f), 0), actor.Place);
        Assert.Equal([(0x3D, 40f), (0x47, 0f)], actor.Extras.Select(extra => ((int)extra.Kind, extra.Number)));
        Assert.Equal([((byte)0, 5f)], actor.Modifiers);
        Assert.Equal([(Sword, 2, 1), (MadePotion, 3, 0), (MadeSword, 1, 1)],
            actor.Items!.Select(item => (item.Record, item.Count, item.Stacks.Count)));
        Assert.Equal(
        [
            new OblivionExtra(OblivionExtra.Worn), new OblivionExtra(OblivionExtra.Health, Number: 80.5f),
            new OblivionExtra(OblivionExtra.Charge, Number: 33), new OblivionExtra(OblivionExtra.QuickKey, Number: 4),
            new OblivionExtra(OblivionExtra.Poison, Record: MadePotion)
        ], actor.Items![0].Stacks[0]);
    }

    [Fact]
    public void PlayerBase_GivesWhatNoSpellChanges()
    {
        var person = Read(Original()).ReadPlayerBase()!;

        Assert.Equal([40, 41, 42, 43, 44, 45, 46, 50], person.Attributes!);
        Assert.Equal((0x11u, (ushort)60, (ushort)150, (ushort)0, (short)7), person.General);
        Assert.Equal([(Guard, (sbyte)-1)], person.Factions!);
        Assert.Equal([Spell, MadeEnchantment], person.Spells!);
        Assert.Equal(("Testa", null as uint?), (person.Name, person.Health));
        Assert.Equal(Enumerable.Range(5, 21).Select(value => (byte)value), person.Skills!);
    }

    [Fact]
    public void Quest_GivesItsStagesWithTheirDates()
    {
        var contents = Read(Original());
        var change = contents.Changes.Single(change => change.FormId == Quest);

        var quest = OblivionSavedQuest.Read(contents.Open(change), change.Flags);

        Assert.Equal("completed", quest.State);
        Assert.Equal([(10, true, 2), (20, true, 1), (30, false, 0)], quest.Stages.Select(stage => ((int)stage.Index, stage.IsDone, stage.Entries.Count)));
        Assert.Equal([((byte)0, (ushort)239, (ushort)433), ((byte)1, (ushort)0, (ushort)0)], quest.Stages[0].Entries);
    }

    [Fact]
    public void Reference_GivesItemsExtrasAndScale()
    {
        var moved = Reference(MovedObject);

        Assert.Null(moved.Unread);
        Assert.Null(moved.Place);
        Assert.Equal((1.5f, Sword, 2), (moved.Scale, moved.Items![0].Record, moved.Items[0].Count));
        Assert.Equal(["Ownership", "Lock", "Script"], moved.Extras.Select(extra => extra.Name));
        Assert.Equal((Guard, Quest), (moved.Extras[0].Record, moved.Extras[2].Record));
    }

    [Fact]
    public void Flag11_MeansAnIdAsItIsAndPhysicsThatAreSkipped()
    {
        var inCell = Reference(RawCellObject);

        Assert.Equal(new OblivionPlace(Cave, null, null, 0), inCell.Place);
        Assert.Null(inCell.Unread);
    }

    [Fact]
    public void Reference_SaysWhatItCouldNotRead()
    {
        // What stands in front of an unknown kind of extra data is kept.
        var unknown = Reference(UnknownObject);
        Assert.Equal(new Vector3(1, 2, 3), unknown.Place!.Position);
        Assert.Equal("Unknown extra data F7.", unknown.Unread);
    }

    [Theory]
    [InlineData(Arrow, true)]
    [InlineData(FlyingArrow, false)]
    public void Arrow_SaysWhoShotItAndWhetherItHasHit(uint formId, bool hasHit)
    {
        var arrow = Reference(formId);

        Assert.Null(arrow.Unread);
        Assert.Equal((OblivionObjectKind.Arrow, World, Sword),
            (arrow.Place!.Kind, arrow.Place.WorldOrCell, arrow.Place.Base));
        Assert.Equal(new OblivionFlight(Guard, HasHit: hasHit), arrow.Flight);
    }

    [Theory]
    [InlineData(Ball, 0u)]
    [InlineData(Bolt, 1u)]
    [InlineData(Fog, 3u)]
    public void Spell_SaysWhoCastIt(uint formId, uint shape)
    {
        var spell = Reference(formId);

        Assert.Null(spell.Unread);
        Assert.Equal((OblivionObjectKind.Spell, (OblivionSpellShape)shape, 0u),
            (spell.Place!.Kind, spell.Place.Shape, spell.Place.Base));
        Assert.Equal(new OblivionFlight(Guard, Spell), spell.Flight);
    }

    [Fact]
    public void SpellWithoutCaster_IsItsPlaceAlone()
    {
        var spell = Reference(SpellWithoutCaster);

        Assert.Equal((null, null, OblivionObjectKind.Spell), (spell.Unread, spell.Flight, spell.Place!.Kind));
    }

    /// <summary>A package that is measured wrong leaves bytes over or runs past the record's end.</summary>
    [Theory]
    [InlineData(Fighter)]
    [InlineData(Talker)]
    public void Person_IsReadThroughThePackageTheGameMade(uint formId) => Assert.Null(Reference(formId).Unread);

    [Fact]
    public void PlayerState_IsNoPerson()
    {
        var contents = Read(Original());
        var state = contents.Changes.Single(change => change.FormId == PlayerState);
        var table = OblivionSaveReport.Generate(contents, new OblivionSaveNames(contents))["changed_forms.csv"];
        var rows = table.Split('\n', StringSplitOptions.TrimEntries);

        Assert.False(state.IsPlaced);
        Assert.Equal("", rows.Single(row => row.Contains("FEFFFFFF", StringComparison.Ordinal)).Split(',')[^1]);
        Assert.Equal(["Arrow that has hit", "Arrow in flight", "Spell (Ball)"], new[] { Arrow, FlyingArrow, SpellWithoutCaster }
            .Select(id => rows.Single(row => row.Contains($"{id:X8}", StringComparison.Ordinal)).Split(',')[^3]));
    }

    [Fact]
    public void Horse_SaysWhoRidesIt()
    {
        var contents = Read(Original());
        var change = contents.Changes.Single(change => change.FormId == Horse);

        Assert.NotNull(OblivionSavedReference.Read(contents.Open(change), change.Flags, isActor: true).Unread);
        Assert.Null(contents.ReadReference(change).Unread);
    }

    [Fact]
    public void Remaster_GivesWordsPictureAndLook()
    {
        using var file = new PluginSaveContentsTests.TempFile(Remaster());

        var save = Assert.IsType<OblivionSaveFile>(OblivionSaveFile.TryRead(file.Path));

        Assert.Equal(("KEY_NAME", 127), (save.Header.PlayerName, save.MinorVersion));
        Assert.Equal("Testa", save.Words(save.Header.PlayerName));
        Assert.Equal("LOC_TestCave", save.Words(save.Header.Place));
        Assert.Equal(2, save.Remaster!.BodyKind);
        Assert.Equal(
        [
            ("Parts", "Head", "SK_Head"), ("Face sliders", "NoseWidth", "0.25"), ("Face sliders", "JawHeight", "-1"),
            ("Hair colors", "Hair", "0.5 0.25 0 1")
        ], save.Remaster.Look);
        var picture = save.ReadPicture()!;
        Assert.Equal((8, 4, 8 * 4 * 3), (picture.Width, picture.Height, picture.Rgb.Length));

        // A red picture: the JPEG rounds it, and its channels keep their order.
        Assert.True(picture.Rgb[0] > 240 && picture.Rgb[1] < 20 && picture.Rgb[2] < 20);
        Assert.True(OblivionSaveContents.Read(save).ReadPlayer()!.IsWhole);
    }

    [Fact]
    public void Remaster_NamesWhatThePlayerMade()
    {
        var contents = Read(Remaster());

        var names = new OblivionSaveNames(contents);

        Assert.Equal("Fizz", names.Find(MadePotion));
        Assert.Equal("Needle", names.Find(MadeSword));
        Assert.Null(names.Find(Sword));
    }

    [Fact]
    public void AnotherGamesUnrealSave_IsNotClaimed()
    {
        using var file = new PluginSaveContentsTests.TempFile(Remaster("/Script/Other.OtherSave"));

        Assert.Null(OblivionSaveFile.TryRead(file.Path));
        Assert.Null(ClassicSaveDetails.TryRead(file.Path));
    }

    [Fact]
    public void Reports_NameRecordsByThePluginTheUserGives()
    {
        var contents = Read(Original());
        var resolver = new FormIdResolver([], new Dictionary<uint, string>
        {
            [Sword] = "Plain Sword",
            [Quest] = "A Test Quest",
            [Race] = "Test Folk"
        });
        var quests = QuestTexts((10, "It began."), (10, null), (20, "It ended."));

        var reports = OblivionSaveReport.Generate(contents, new OblivionSaveNames(contents, resolver, ["Oblivion.esm"], quests));

        Assert.Contains("0x00023F2A,Oblivion.esm,Plain Sword,2,,yes,80.5,,,33,,Fizz (0xFF000801),,4,", Lines("inventory.csv"));
        Assert.Contains("0xFF000803,,Needle,1,1,,,,,,Grand,,,,HaggleAmount", Lines("inventory.csv"));
        Assert.Contains("0x00010602,Oblivion.esm,A Test Quest,completed,10 20", Lines("quests.csv"));
        Assert.Contains("0x00010602,Oblivion.esm,A Test Quest,10,0,\"27 Last Seed, 3E433\",It began.", Lines("quest_log.csv"));
        Assert.Contains("0x00010602,Oblivion.esm,A Test Quest,20,2,\"28 Last Seed, 3E433\",It ended.", Lines("quest_log.csv"));
        Assert.Equal(["27 Last Seed, 3E433: A Test Quest", "It began.", "28 Last Seed, 3E433: A Test Quest", "It ended."],
            Lines("journal.txt"));
        Assert.Contains("Race,Test Folk (0x00000907)", Lines("character.csv"));
        Assert.Contains("Class,Tester", Lines("character.csv"));
        Assert.Contains("Specialization,Stealth", Lines("character.csv"));
        Assert.Contains("Favored attributes,Strength; Speed", Lines("character.csv"));
        Assert.Contains("Major skills,Athletics; Heavy Armor; Acrobatics; Light Armor; Marksman; Security; Sneak", Lines("character.csv"));
        Assert.Contains("Bounty,40", Lines("character.csv"));
        Assert.Contains("Hair color,#825A40", Lines("character.csv"));
        Assert.Contains("Agility,43,10,0,0", Lines("actor_values.csv"));
        Assert.Contains("Armorer,5,0,0,-2", Lines("actor_values.csv"));
        Assert.Contains("Health,,0,0,-20", Lines("actor_values.csv"));
        Assert.Contains("Armorer,5,1.5", Lines("skills.csv"));
        Assert.Contains("2,1,0,0,0,0,0,0,2", Lines("attribute_uses.csv"));
        Assert.Contains("Days in Prison,100", Lines("gameplay_stats.csv"));
        Assert.Contains("Horses Stolen,133", Lines("gameplay_stats.csv"));
        Assert.Contains("0xFF000801,ALCH,Fizz,,REHE 12 for 30 s", Lines("made_items.csv"));
        Assert.Contains("0xFF000803,WEAP,Needle,0xFF000802,", Lines("made_items.csv"));
        Assert.Contains("0x0001D15A,Oblivion.esm,,3", Lines("deaths.csv"));
        Assert.Contains("0xFF000801,,Fizz,2", Lines("active_effects.csv"));
        Assert.Contains("Save,Game date,\"27 Last Seed, 3E433\"", Lines("save_fields.csv"));
        Assert.Equal(17, Lines("changed_forms.csv").Length);
        Assert.DoesNotContain("look.csv", reports.Keys);

        string[] Lines(string name) => reports[name].Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void Journal_LeavesOutATextOfAnotherStage()
    {
        var contents = Read(Original());
        var names = new OblivionSaveNames(contents, null, ["Oblivion.esm"], QuestTexts((5, "Never reached."), (10, "It began.")));

        var reports = OblivionSaveReport.Generate(contents, names);

        Assert.Contains("10,0,\"27 Last Seed, 3E433\",", reports["quest_log.csv"]);
        Assert.DoesNotContain("Never reached.", reports["quest_log.csv"]);
        Assert.DoesNotContain("It began.", reports["quest_log.csv"]);
        Assert.DoesNotContain("journal.txt", reports.Keys);
    }

    [Fact]
    public void NegativeCounts_AreRefused()
    {
        byte[] map = [0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF];

        Assert.Throws<InvalidDataException>(() => new PluginSaveReader(map).List(-1, reader => reader.Byte()));
        Assert.Throws<InvalidDataException>(() =>
            new UnrealProperty("Map", "MapProperty", "StrProperty", map, 0, map.Length).ReadMap(reader => reader.Byte()));
    }

    [Fact]
    public void Fields_HaveATranslation()
    {
        var contents = Read(Original());
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        Assert.All(OblivionSaveReport.Describe(contents, new OblivionSaveNames(contents)).Fields, field =>
        {
            foreach (var label in field.IsSourceName ? new[] { field.Section } : [field.Section, field.Name])
            {
                var key = "ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit));
                Assert.NotEqual(key, catalog.GetString(key));
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CutSave_IsRefusedNotMisread(bool isRemaster)
    {
        var whole = isRemaster ? Remaster() : Original();
        for (var length = 16; length < whole.Length - (isRemaster ? 4 : 0); length += 7)
        {
            Assert.Throws<InvalidDataException>(() => Read(whole[..length]));
        }
    }

    [Theory]
    [InlineData(1, "1 Morning Star, 3E433")]
    [InlineData(59, "28 Sun's Dawn, 3E433")]
    [InlineData(60, "1 First Seed, 3E433")]
    [InlineData(239, "27 Last Seed, 3E433")]
    [InlineData(365, "31 Evening Star, 3E433")]
    [InlineData(366, "day 366, 3E433")]
    public void Calendar_CountsDaysFromTheYearsStart(int day, string date) =>
        Assert.Equal(date, OblivionCalendar.Describe(433, day));

    private static OblivionSavedReference Reference(uint formId)
    {
        var contents = Read(Original());
        return contents.ReadReference(contents.Changes.Single(change => change.FormId == formId));
    }

    /// <summary>What a plugin would say about the saves' quest: the stage and text of each journal entry.</summary>
    private static Dictionary<uint, PluginQuestTexts> QuestTexts(params (int Stage, string? Text)[] entries) => new()
    {
        [Quest] = new PluginQuestTexts(new Dictionary<(int, int), string>(), new Dictionary<uint, string>(),
            new Dictionary<uint, string>()) { Entries = entries }
    };

    private static OblivionSaveContents Read(byte[] bytes)
    {
        using var file = new PluginSaveContentsTests.TempFile(bytes);
        return OblivionSaveContents.Read(OblivionSaveFile.TryRead(file.Path)!);
    }
}

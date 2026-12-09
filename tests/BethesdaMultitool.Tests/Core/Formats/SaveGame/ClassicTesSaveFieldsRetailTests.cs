using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicTesSaveFieldsRetailTests
{
    [Fact]
    public void DaggerfallCorpusExposesPlayerPositionClockAndQuestData()
    {
        var root = Corpus("The Elder Scrolls II - Daggerfall (2026-8-31, Steam - Final)");
        var tree = Assert.Single(ClassicTesSaveFields.EnumeratePaths(BethesdaGame.Daggerfall, root));
        var slot = Path.GetDirectoryName(tree)!;
        Assert.Equal("SAVE0", Path.GetFileName(slot));
        var result = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(Path.Combine(slot, "SAVEVARS.DAT")));
        Assert.Equal(tree, result.SourcePath);
        Assert.Equal(BethesdaGame.Daggerfall, result.Game);
        Has(result, "Character", "Name", "Hans");
        Has(result, "Character", "Class", "Monk");
        Has(result, "Location", "Position (X, Y, Z)", "3591871, -256, 11188666");
        Has(result, "Location", "Location ID", "50049");
        Has(result, "Time", "Game clock", "22:03, 4 Morning Star 3E405");
        Assert.Equal(64, result.Fields.Count(f => f.Section == "Global quest variables"));
        Has(result, "Global quest variables", "63", "0");
        Assert.Contains(result.Fields, f => f.Section == "Rumor quest references" && f.Value == "_BRISIEN (message 1005)");
    }

    [Fact]
    public void BattlespireCorpusUsesItsOwnTreeAndVariables()
    {
        var root = Corpus("An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)");
        var tree = Assert.Single(ClassicTesSaveFields.EnumeratePaths(BethesdaGame.Battlespire, root));
        var result = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(Path.GetDirectoryName(tree)!));
        Assert.Equal(tree, result.SourcePath);
        Assert.Equal(BethesdaGame.Battlespire, result.Game);
        Has(result, "Save", "Name", "bd1");
        Has(result, "Character", "Name", "Biggus Dickus");
        Has(result, "Location", "Level", "1");
        Has(result, "Time", "Game timestamp", "1169900");
        var male = Assert.Single(result.Fields, f => f.Section == "Global variables" && f.Name == "PCMale");
        Assert.True(male.IsSourceName);
        Assert.Equal("1", male.Value);
        Has(result, "Global variables", "PCFemale", "0");
    }

    [Fact]
    public void ArenaSteamEnumeratesNumberedSlotsAndReadsTheEngineCompanion()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Steam Arena"));
        var paths = ClassicTesSaveFields.EnumeratePaths(BethesdaGame.Arena, root).ToArray();
        Assert.SkipWhen(paths.Length == 0, "The installed Arena has no user saves.");
        Assert.DoesNotContain(paths, p => Path.GetExtension(p) == ".64");
        var expected = Directory.GetFiles(root, "SAVEGAME.0?")
            .Where(p => Path.GetExtension(p).Length == 3 && char.IsAsciiDigit(Path.GetExtension(p)[2]))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.Equal(expected, paths);
        foreach (var path in paths)
        {
            var original = ArenaSaveGame.Parse(File.ReadAllBytes(path), Path.GetFileName(path));
            var result = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(path));
            Assert.Equal(BethesdaGame.Arena, result.Game);
            Has(result, "Location", "Level", original.LevelName);
            Has(result, "Location", "Information file", original.InfName);
            if (original.MifName.EndsWith(".mif", StringComparison.OrdinalIgnoreCase))
            {
                Has(result, "Location", "Map", original.MifName);
            }

            var engine = Path.Combine(root, "SAVEENGN" + Path.GetExtension(path));
            if (File.Exists(engine))
            {
                var companion = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(engine));
                Assert.Equal(path, companion.SourcePath);
                Assert.Contains(companion.Fields, f => f.Section == "Engine" && f.Name == "Populated records");
            }
        }
    }

    [Theory]
    [InlineData(BethesdaGame.Daggerfall, "The Elder Scrolls Daggerfall")]
    [InlineData(BethesdaGame.Battlespire, "An Elder Scrolls Legend Battlespire")]
    public void SteamSlotCanBeOpenedAsATreeOrDirectory(BethesdaGame game, string steamFolder)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SteamGameDirectory(steamFolder, string.Empty);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(steamFolder));
        var slot = game == BethesdaGame.Daggerfall
            ? RealAssetPaths.Classics.DaggerfallSaveSlot()
            : RealAssetPaths.Classics.BattlespireSaveSlot();
        Assert.SkipWhen(slot is null, "The installed game has no populated save slot.");
        var tree = Path.Combine(slot, DaggerfallSaveSlot.TreeFileName);
        Assert.Contains(tree, ClassicTesSaveFields.EnumeratePaths(game, root), StringComparer.OrdinalIgnoreCase);
        var result = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(tree));
        Assert.Equal(game, result.Game);
        Assert.Equal(result.SourcePath, Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(slot)).SourcePath);
        if (game == BethesdaGame.Daggerfall)
        {
            var original = DaggerfallSaveSlot.Load(slot);
            if (original.Tree.Character is { } character)
            {
                Has(result, "Character", "Name", character.Name);
            }
        }
        else
        {
            var original = BattlespireSaveSlot.Load(slot);
            if (original.Tree.Player?.AsCharacter() is { } character)
            {
                Has(result, "Character", "Name", character.Name);
            }
        }
    }

    [Fact]
    public void DaggerfallDemoTreeReportsItsUnsupportedVersion()
    {
        var root = Corpus("The Elder Scrolls II - Daggerfall (1996-10-21, PC - Demo)");
        var tree = Path.Combine(root, "Dag", "DAGDEMO", "SAVE0", "SAVETREE.DAT");
        Assert.SkipWhen(!File.Exists(tree), RealAssetPaths.SkipMessage("Daggerfall demo save"));
        var error = Assert.Throws<InvalidDataException>(() => ClassicSaveDetails.TryRead(tree));
        Assert.Contains("0x300", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BethesdaGame.Daggerfall, "The Elder Scrolls II - Daggerfall (2026-8-31, Steam - Final)")]
    [InlineData(BethesdaGame.Battlespire, "An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)")]
    public void TreeOnlySlotReadsDosCasingAndIgnoresDirectoriesNamedLikeOptionalFiles(BethesdaGame game, string build)
    {
        var original = Assert.Single(ClassicTesSaveFields.EnumeratePaths(game, Corpus(build)));
        var copy = Directory.CreateTempSubdirectory("classic-save-");
        try
        {
            File.Copy(original, Path.Combine(copy.FullName, "savetree.dat"));
            copy.CreateSubdirectory("IMAGE.RAW");
            copy.CreateSubdirectory("SAVEVARS.DAT");
            var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(copy.FullName));
            Assert.Equal(game, details.Game);
            Assert.Contains(details.Fields, f => f.Section == "Character" && f.Name == "Name");
            Assert.DoesNotContain(details.Fields, f => f.Section == "Time");
        }
        finally
        {
            copy.Delete(recursive: true);
        }
    }

    private static void Has(ClassicSaveDetails details, string section, string name, string value) =>
        Assert.Contains(details.Fields, f => f.Section == section && f.Name == name && f.Value == value);

    private static string Corpus(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Path.Combine("Builds", build));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        return root;
    }
}

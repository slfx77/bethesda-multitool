using System.IO.Compression;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Travels.Generation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Saves;

/// <summary>
///     Where a J2ME game's saves are found (FreeJ2ME-Plus's <c>save/rms/&lt;suite&gt;</c> beside the install) and how
///     the install names their numbers, on synthetic installs: a JAR and an unpacked folder carrying a manifest.
/// </summary>
public sealed class TravelsSaveInstallTests
{
    private const string Manifest = "Manifest-Version: 1.0\r\nMIDlet-Name: Suite Label\r\nMIDlet-1: Hold, /icon.png, ESGame\r\n";

    [Fact]
    public void AFolderInstallListsItsSuiteStoresByTheGamesOwnListing()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var install = WriteFolderInstall(temp.Path);
        var suite = Path.Combine(install, "save", "rms", "Hold");
        var save = TravelsSaveFixture.WriteFreeJ2me(suite, "a", "es_gamestate1", 10, TravelsSaveFixture.StormholdRecords());
        var other = TravelsSaveFixture.WriteFreeJ2me(suite, "b", "options", 20, new Dictionary<int, byte[]> { [1] = [1] });
        // A folder named by MIDlet-Name instead is not where the emulator keeps the stores.
        TravelsSaveFixture.WriteFreeJ2me(Path.Combine(install, "save", "rms", "Suite Label"), "c", "es_gamestate2", 30,
            TravelsSaveFixture.StormholdRecords());

        Assert.Equal(new[] { save, other }, ClassicSaveDetails.EnumeratePaths(BethesdaGame.Stormhold, install).Order());
        Assert.Equal(new[] { save }, ClassicTravelsSaveFields.EnumeratePaths(BethesdaGame.Dawnstar, install));
        // Dawnstar's saves are not listed in Explore until its reader lands.
        Assert.Empty(ClassicSaveDetails.EnumeratePaths(BethesdaGame.Dawnstar, install));
    }

    [Fact]
    public void AJarInstallListsTheStoresBesideItRelativeToItsFolder()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var jar = WriteJar(temp.Path, "game.jar");
        TravelsSaveFixture.WriteFreeJ2me(Path.Combine(temp.Path, "save", "rms", "Hold"), "a", "es_gamestate1", 10,
            TravelsSaveFixture.StormholdRecords());

        var rows = ClassicSaveSlotRecord.Find(BethesdaGame.Stormhold, jar);

        var row = Assert.Single(rows);
        Assert.Equal("save/rms/Hold/a.rms", row.FullName);
        Assert.Equal(jar, row.InstallRoot);
        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(row.SavePath, row.InstallRoot));
        Assert.Equal(BethesdaGame.Stormhold, details.Game);
    }

    [Fact]
    public void AnInstallWithoutAStoreFolderListsNothing()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var jar = WriteJar(temp.Path, "game.jar");
        Assert.Empty(ClassicSaveDetails.EnumeratePaths(BethesdaGame.Stormhold, jar));
        Assert.Empty(ClassicSaveSlotRecord.Find(BethesdaGame.Stormhold, jar));
    }

    [Fact]
    public void TheInstallsTablesNameTheItemsAndAMissingTableLeavesNumbers()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var install = WriteFolderInstall(temp.Path);
        File.WriteAllBytes(Path.Combine(install, TravelsObjectTestData.ItemFile), TravelsObjectTestData.Items());

        var names = Assert.IsType<TravelsSaveNames>(TravelsSaveNames.TryLoad(BethesdaGame.Stormhold, install));

        // TravelsObjectTestData writes items I1 to I6 with types 1, 11, 2, 11, 11, 3.
        Assert.Equal("I1", names.Items[1]);
        Assert.Equal("I6", names.Items[6]);
        Assert.Equal(new sbyte[] { 1, 11, 2, 11, 11, 3 }, Enumerable.Range(1, 6).Select(id => names.ItemTypes[id]).ToArray());
        Assert.Empty(names.ClassNames);
        Assert.Empty(names.Spells);
        Assert.Null(TravelsSaveNames.TryLoad(BethesdaGame.Stormhold, Path.Combine(temp.Path, "missing")));
    }

    private static string WriteFolderInstall(string root)
    {
        var install = Directory.CreateDirectory(Path.Combine(root, "install")).FullName;
        var meta = Directory.CreateDirectory(Path.Combine(install, "META-INF")).FullName;
        File.WriteAllText(Path.Combine(meta, "MANIFEST.MF"), Manifest);
        return install;
    }

    private static string WriteJar(string folder, string name)
    {
        var jar = Path.Combine(folder, name);
        using var archive = ZipFile.Open(jar, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(TravelsSaveInstall.ManifestPath, CompressionLevel.NoCompression);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(Manifest);
        return jar;
    }
}

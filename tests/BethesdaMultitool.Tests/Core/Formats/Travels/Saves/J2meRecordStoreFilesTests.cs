using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Saves;

public sealed class J2meRecordStoreFilesTests
{
    [Fact]
    public void FreeJ2meStoreListsItsRecordsAndReadsThemAsStored()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var metadata = TravelsSaveFixture.WriteFreeJ2me(temp.Path, "base1", "es_gamestate12", 1_796_827_841_106,
            new Dictionary<int, byte[]> { [1] = [1, 2], [2] = [], [3] = [9] });

        var info = Assert.IsType<J2meRecordStoreInfo>(J2meRecordStoreFiles.TryDescribeFile(metadata));
        Assert.Equal("es_gamestate12", info.Name);
        Assert.Equal(1_796_827_841_106, info.LastModified);
        Assert.Equal("The Elder Scrolls", info.Owner);
        Assert.Equal(new[] { 1, 2, 3 }, info.Ids.ToArray());

        // A record file names its store too.
        var fromRecord = Assert.IsType<J2meRecordStoreInfo>(
            J2meRecordStoreFiles.TryDescribeFile(Path.Combine(temp.Path, "base1.2")));
        Assert.Equal((info.Name, info.PrimaryPath), (fromRecord.Name, fromRecord.PrimaryPath));
        Assert.Equal(info.Ids.ToArray(), fromRecord.Ids.ToArray());
        var store = J2meRecordStoreFiles.Load(info);
        Assert.Equal(new byte[] { 1, 2 }, store.Records[1]);
        Assert.Empty(store.Records[2]);
        Assert.Equal(new byte[] { 9 }, store.Records[3]);
    }

    [Fact]
    public void MissingRecordFileIsAnErrorNotAShortStore()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var metadata = TravelsSaveFixture.WriteFreeJ2me(temp.Path, "b", "es_gamestate1", 5,
            new Dictionary<int, byte[]> { [1] = [1], [2] = [2] });
        File.Delete(Path.Combine(temp.Path, "b.2"));
        var info = J2meRecordStoreFiles.TryDescribeFile(metadata)!;
        var error = Assert.Throws<InvalidDataException>(() => J2meRecordStoreFiles.Load(info));
        Assert.Contains("record 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FilesThatAreNotStoresAreNotClaimed()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var notJson = Path.Combine(temp.Path, "x.rms");
        File.WriteAllText(notJson, "not json");
        var noName = Path.Combine(temp.Path, "y.rms");
        File.WriteAllText(noName, """{ "ids": [1] }""");
        var loose = Path.Combine(temp.Path, "notes.txt");
        File.WriteAllText(loose, "text");

        Assert.Null(J2meRecordStoreFiles.TryDescribeFile(notJson));
        Assert.Null(J2meRecordStoreFiles.TryDescribeFile(noName));
        Assert.Null(J2meRecordStoreFiles.TryDescribeFile(loose));
        Assert.Null(ClassicSaveDetails.TryRead(notJson));
        Assert.Null(ClassicSaveDetails.TryRead(loose));
    }

    [Fact]
    public void TheGameLoadsTheNewestStoreAboveZeroAndTheFirstByNameOnATie()
    {
        static J2meRecordStoreInfo Store(string name, long? time) =>
            new(name, time, null, J2meStoreContainer.FreeJ2mePlus, name + ".rms", [1]);

        J2meRecordStoreInfo[] stores =
            [Store("es_gamestate9", 9), Store("es_gamestate5", 5), Store("es_gamestate1", 9)];
        Assert.Equal("es_gamestate1", J2meRecordStoreFiles.ChooseAsGame(stores, BethesdaGame.Stormhold)!.Name);

        // Strictly above 0: a store at time 0 (or none) is never chosen.
        Assert.Null(J2meRecordStoreFiles.ChooseAsGame([Store("es_gamestate1", 0), Store("es_gamestate2", null)],
            BethesdaGame.Stormhold));
    }

    [Fact]
    public void DawnstarListsOnlySaveStoresAndStormholdListsEveryStore()
    {
        J2meRecordStoreInfo[] stores =
        [
            new("es_gamestate3", 10, null, J2meStoreContainer.FreeJ2mePlus, "a.rms", [1]),
            new("elder_firsttime", 20, null, J2meStoreContainer.FreeJ2mePlus, "b.rms", [1])
        ];

        Assert.Equal("es_gamestate3", J2meRecordStoreFiles.ChooseAsGame(stores, BethesdaGame.Dawnstar)!.Name);
        Assert.Equal("elder_firsttime", J2meRecordStoreFiles.ChooseAsGame(stores, BethesdaGame.Stormhold)!.Name);
    }

    [Fact]
    public void NumberedFolderNeedsIdsFromOneWithoutAGap()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(temp.Path, "store")).FullName;
        File.WriteAllBytes(Path.Combine(folder, "1"), [1]);
        File.WriteAllBytes(Path.Combine(folder, "2.bin"), [2]);
        var info = Assert.IsType<J2meRecordStoreInfo>(J2meRecordStoreFiles.TryDescribeNumberedFolder(folder));
        Assert.Equal(new[] { 1, 2 }, info.Ids.ToArray());
        Assert.Equal(new byte[] { 2 }, J2meRecordStoreFiles.Load(info).Records[2]);

        File.WriteAllBytes(Path.Combine(folder, "4"), [4]);
        Assert.Null(J2meRecordStoreFiles.TryDescribeNumberedFolder(folder));
        File.Delete(Path.Combine(folder, "4"));
        File.WriteAllBytes(Path.Combine(folder, "2"), [2]);
        Assert.Null(J2meRecordStoreFiles.TryDescribeNumberedFolder(folder)); // "2" and "2.bin": which is record 2?
    }

    [Fact]
    public void ModifiedUtf8DecodesJavasNulAndSurrogateHalves()
    {
        Assert.Equal("a\0b", JavaModifiedUtf8.Decode([0x61, 0xC0, 0x80, 0x62], "test"));
        Assert.Equal("\U0001F600", JavaModifiedUtf8.Decode([0xED, 0xA0, 0xBD, 0xED, 0xB8, 0x80], "test"));
        Assert.Equal("Åsa Nø", JavaModifiedUtf8.Decode(Encoding.UTF8.GetBytes("Åsa Nø"), "test"));
        Assert.Throws<InvalidDataException>(() => JavaModifiedUtf8.Decode([0xF0, 0x9F, 0x98, 0x80], "test"));
        Assert.Throws<InvalidDataException>(() => JavaModifiedUtf8.Decode([0xC3], "test"));
        Assert.Throws<InvalidDataException>(() => JavaModifiedUtf8.Decode([0xC3, 0x41], "test"));
    }

    [Fact]
    public void SuiteFolderIsTheFirstMidletsNameNotTheSuiteName()
    {
        var manifest = "Manifest-Version: 1.0\r\nMIDlet-Name: DawnStar by somebody\r\nMIDlet-1: DawnStar, icon.png, ESGame\r\n"u8;
        Assert.Equal("DawnStar", TravelsSaveInstall.ParseSuiteName(manifest));
        Assert.Equal("The Elder Scrolls",
            TravelsSaveInstall.ParseSuiteName("MIDlet-Name: The Elder\n  Scrolls\n"u8));
        Assert.Null(TravelsSaveInstall.ParseSuiteName("Manifest-Version: 1.0\n"u8));
    }
}

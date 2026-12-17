using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.SaveGame;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Synthetic vectors for <see cref="DaggerfallSavePlace" />: a save's place index read in MAPDITEM for a dungeon
///     and in MAPPITEM for the outside and a building, as FALL.EXE's save loader reads it, and the save fields that
///     show it. Each table's record at index 0 has a different name, so a save named from the wrong table shows.
/// </summary>
public sealed class DaggerfallSavePlaceTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("daggerfall-save-place-");

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Theory]
    [InlineData(DaggerfallSaveEnvironment.Outside, 0, "First Town")]
    [InlineData(DaggerfallSaveEnvironment.Building, 1, "Second Town")]
    [InlineData(DaggerfallSaveEnvironment.Dungeon, 0, "Old Crypt")]
    internal void NamesThePlaceInTheTableItsEnvironmentLoads(DaggerfallSaveEnvironment environment, int index,
        string expected)
    {
        Assert.Equal(expected, DaggerfallSavePlace.TryName(WriteMaps(), 17, index, environment));
    }

    [Theory]
    [InlineData(DaggerfallSaveEnvironment.Dungeon, 17, 1)]
    [InlineData(DaggerfallSaveEnvironment.Outside, 17, 2)]
    [InlineData(DaggerfallSaveEnvironment.Outside, 17, DaggerfallSavePlace.NoPlace)]
    [InlineData(DaggerfallSaveEnvironment.Outside, 18, 0)]
    [InlineData(DaggerfallSaveEnvironment.Dungeon, 18, 0)]
    [InlineData((DaggerfallSaveEnvironment)0, 17, 0)]
    [InlineData((DaggerfallSaveEnvironment)4, 17, 0)]
    internal void NamesNothingTheArchiveDoesNotHold(DaggerfallSaveEnvironment environment, int region, int index)
    {
        Assert.Null(DaggerfallSavePlace.TryName(WriteMaps(), region, index, environment));
    }

    [Fact]
    public void RefusesACompressedRegionEntry()
    {
        var maps = WriteMaps();
        var bytes = File.ReadAllBytes(maps);
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var directory = bytes.Length - 18 * count;
        for (var i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(directory + 18 * i + 12), 0x0100);
        }

        File.WriteAllBytes(maps, bytes);

        var error = Assert.Throws<InvalidDataException>(() =>
            DaggerfallSavePlace.TryName(maps, 17, 0, DaggerfallSaveEnvironment.Dungeon));
        Assert.Contains("MAPDITEM.017 is compressed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSaveFieldsNameThePlaceBeforeItsIndex()
    {
        WriteMaps();
        var slot = WriteSlot(_root.FullName, index: 0, environment: 3);

        var details = ClassicSaveDetails.TryRead(slot);

        Assert.NotNull(details);
        var rows = details.Fields.Where(static field => field.Section == "Location")
            .Select(static field => field.Name + "=" + field.Value).ToArray();
        Assert.Equal(["Environment=Dungeon", "Place=Old Crypt", "Position (X, Y, Z)=3591871, -256, 11188666",
            "Place index=0", "Region=Daggerfall", "Region index=17", "Location ID=50049"], rows);
    }

    [Fact]
    public void ASlotOutsideAnInstallKeepsOnlyTheIndex()
    {
        WriteMaps();
        var nested = WriteSlot(Path.Combine(_root.FullName, "SAVE3"), index: 1, environment: 1);

        var details = ClassicSaveDetails.TryRead(nested);

        Assert.NotNull(details);
        Assert.DoesNotContain(details.Fields, static field => field.Name == "Place");
        Assert.Contains(details.Fields, static field => field.Name == "Place index" && field.Value == "1");
    }

    private static string WriteSlot(string install, ushort index, byte environment)
    {
        var slot = Directory.CreateDirectory(Path.Combine(install, "SAVE0")).FullName;
        File.WriteAllBytes(Path.Combine(slot, "SAVETREE.DAT"), DaggerfallSaveTreeTests.File(
            [[.. DaggerfallSaveTreeTests.Root(0x04, 0x00012712), 0x00]], null, placeIndex: index,
            environment: environment));
        File.WriteAllBytes(Path.Combine(slot, "SAVEVARS.DAT"), DaggerfallSaveVarsTests.Vars());
        return slot;
    }

    /// <summary>
    ///     MAPS.BSA with region 17: two towns in MAPNAMES and MAPPITEM (the second record behind two doors) and one
    ///     dungeon in MAPDITEM, each record's header holding its own index at +0x1B as the game's do.
    /// </summary>
    private string WriteMaps()
    {
        var arena2 = Directory.CreateDirectory(Path.Combine(_root.FullName, "ARENA2")).FullName;
        string[] towns = ["First Town", "Second Town"];
        var names = new byte[4 + 32 * towns.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(names, (uint)towns.Length);
        for (var i = 0; i < towns.Length; i++)
        {
            Encoding.ASCII.GetBytes(towns[i]).CopyTo(names, 4 + 32 * i);
        }

        byte[][] records = [Record(0, 0, towns[0]), Record(1, 2, towns[1])];
        var places = new byte[4 * records.Length + records.Sum(static record => record.Length)];
        var at = 4 * records.Length;
        for (var i = 0; i < records.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(places.AsSpan(4 * i), (uint)(at - 4 * records.Length));
            records[i].CopyTo(places, at);
            at += records[i].Length;
        }

        var crypt = Record(0, 1, "Old Crypt");
        var dungeons = new byte[4 + 8 + crypt.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(dungeons, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dungeons.AsSpan(4 + 6), 50049);
        crypt.CopyTo(dungeons, 12);

        var path = Path.Combine(arena2, "MAPS.BSA");
        File.WriteAllBytes(path, DaggerfallMonsterScriptTests.Archive(("MAPNAMES.017", names),
            ("MAPTABLE.017", new byte[17 * towns.Length]), ("MAPPITEM.017", places), ("MAPDITEM.017", dungeons)));
        return path;
    }

    private static byte[] Record(ushort index, int doors, string name)
    {
        var record = new byte[4 + 6 * doors + 0x77];
        BinaryPrimitives.WriteUInt32LittleEndian(record, (uint)doors);
        var header = record.AsSpan(4 + 6 * doors);
        BinaryPrimitives.WriteUInt16LittleEndian(header[0x1B..], index);
        Encoding.ASCII.GetBytes(name).CopyTo(header[0x47..]);
        return record;
    }
}

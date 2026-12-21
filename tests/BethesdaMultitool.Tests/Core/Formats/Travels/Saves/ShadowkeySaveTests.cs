using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Saves;

public sealed class ShadowkeySaveTests
{
    [Fact]
    public async Task ASelectedSaveUsesTheNormalRecordsRouteAndReadsAssociatedTemplates()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var path = WriteSave(temp.Path);
        File.WriteAllText(Path.Combine(temp.Path, "entities.txt"), "301 0 4 sword.s\n89 1 2 guard.s\n");
        var token = TestContext.Current.CancellationToken;

        var plan = ExploreSourcePlanner.Create(path, token);
        Assert.Equal(AnalysisFileType.ClassicGameData, plan.AnalysisType);
        Assert.Equal(path, plan.AnalysisPath);
        var resolution = Assert.IsType<GameSourceResolution>(plan.Resolution);
        Assert.Equal(GameSourceKind.Save, resolution.Kind);
        Assert.Equal(GameSourcePlatform.NGage, resolution.Platform);
        using var analysis = await ClassicGameAnalyzer.LoadAsync(plan.AnalysisPath!, token);
        Assert.Equal(BethesdaGame.Shadowkey, analysis.Records.Game);
        var row = Assert.Single(ClassicSaveSlotRecord.Find(analysis.Records.Game, analysis.RawResult.FilePath));
        Assert.Equal(path, row.SavePath);
        Assert.Contains(row.ReadRows(static label => label)!, field => field.Name == "Name" && field.Value == "Ann");
        Assert.Equal(path, Assert.Single(ClassicSaveDetails.EnumeratePaths(BethesdaGame.Shadowkey, temp.Path)));

        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(path));
        Assert.Contains(details.Fields, field => field is { Section: "Quest state", Name: "saved_Guild", Value: "42" });
        Assert.Contains(details.Fields, field => field is
        {
            Section: "Inventory", Name: "Item 1", Value: @"Saved sword (weapon, template 301, script weapons\sword.s)"
        });
        Assert.Contains(details.Fields, field => field is { Section: "Quick slots", Name: "Equipped slot, bar 1" } &&
                                                field.Value.StartsWith("Slot 1: Saved sword", StringComparison.Ordinal));
        Assert.Contains(details.Fields, field => field is { Section: "azra.dat", Name: "Map size", Value: "8 × 8" });
        Assert.Contains(details.Fields, field => field is { Section: "azra.dat", Name: "Object 1" } &&
                                                field.Value.StartsWith("Guard (", StringComparison.Ordinal));
        Assert.Contains(details.Fields, field => field is { Section: "azra.dat", Name: "saved_Seen", Value: "13" });
    }

    /// <summary>
    ///     A load spawns each stored container entry and prepends it (Read: Container_read 0x10028be8; Emulated), so
    ///     the save details list the entries as a load restores them, last stored first. Stored order fails this test.
    /// </summary>
    [Fact]
    public void ContainerEntriesAreListedInTheOrderTheGameRestoresThem()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var path = WriteSave(temp.Path, [(302, 7, null), (303, 9, 0x4321)]);
        File.WriteAllText(Path.Combine(temp.Path, "entities.txt"), "301 0 4 sword.s\n89 1 2 guard.s\n");

        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(path));
        var entries = details.Fields.Where(static field => field.Section == "Inventory" &&
                                                           field.Name.StartsWith("Container entry", StringComparison.Ordinal))
            .Select(static field => (field.Name, field.Value)).ToList();
        (string Name, string Value)[] expected =
        [
            ("Container entry 1", "Template 303, stored value 9, extra value 17185"),
            ("Container entry 2", "Template 302, stored value 7")
        ];
        Assert.Equal(expected, entries);
    }

    [Fact]
    public void MissingTemplatesKeepReadablePlayerAndLevelHeaders()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var path = WriteSave(temp.Path);
        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(path));
        Assert.Contains(details.Fields, field => field is { Section: "Character", Name: "Name", Value: "Ann" });
        Assert.Contains(details.Fields, field => field is { Section: "Character", Name: "Current zone", Value: "azra" });
        Assert.Contains(details.Fields, field => field is { Section: "azra.dat", Name: "Map size", Value: "8 × 8" });
        Assert.Contains(details.Fields, field => field is { Section: "Character", Name: "Reader" } &&
                                                field.Value.Contains("301", StringComparison.Ordinal));
        Assert.Contains(details.Fields, field => field is { Section: "azra.dat", Name: "Reader" } &&
                                                field.Value.Contains("89", StringComparison.Ordinal));
        Assert.DoesNotContain(details.Fields, field => field.Section == "Inventory");
    }

    [Fact]
    public void TheDirectoryMustTileTheSaveAndTheCharacterMustReachItsExactEnd()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var path = WriteSave(temp.Path);
        var valid = File.ReadAllBytes(path);
        var offsetPosition = 8 + 2 + "character.dat\0".Length;
        var stored = BinaryPrimitives.ReadInt32LittleEndian(valid.AsSpan(offsetPosition));
        BinaryPrimitives.WriteInt32LittleEndian(valid.AsSpan(offsetPosition), stored + 4);
        File.WriteAllBytes(path, valid);
        Assert.False(ShadowkeySaveArchive.IsSave(path));
        Assert.Null(ClassicSaveDetails.TryRead(path));

        var templates = ShadowkeyTextTables.ParseEntities("301 0 4 sword.s\n", "entities.txt");
        var data = Player([]);
        Assert.Throws<InvalidDataException>(() => ShadowkeySaveState.ReadPlayer(data[..^1], templates));
        Assert.Throws<InvalidDataException>(() => ShadowkeySaveState.ReadPlayer([.. data, 0], templates));
    }

    private static string WriteSave(string root, (short Template, int Value, ushort? Extra)[]? containerEntries = null)
    {
        (string Name, byte[] Data)[] members = [("character.dat", Player(containerEntries ?? [])), ("azra.dat", Level())];
        var path = Path.Combine(root, "game01.sav");
        using var writer = new BinaryWriter(File.Create(path));
        var directoryEnd = 8 + members.Sum(member => 2 + member.Name.Length + 1 + 8);
        writer.Write(directoryEnd + members.Sum(member => member.Data.Length));
        writer.Write(members.Length);
        var offset = directoryEnd - 4;
        foreach (var member in members)
        {
            writer.Write((short)(member.Name.Length + 1));
            writer.Write(Encoding.ASCII.GetBytes(member.Name + '\0'));
            writer.Write(offset);
            writer.Write(member.Data.Length);
            offset += member.Data.Length;
        }

        foreach (var member in members) writer.Write(member.Data);
        return path;
    }

    private static byte[] Player((short Template, int Value, ushort? Extra)[] containerEntries) => Encode(writer =>
    {
        Text(writer, "Ann", Encoding.Unicode);
        Pad(writer, 1028 + 70);
        Text(writer, "azra", Encoding.Latin1);
        Pad(writer, 44 + 17);
        writer.Write(1);
        writer.Write(301);
        Pad(writer, 22 + 30);
        Entity(writer, "Saved sword", @"weapons\sword.s");
        Pad(writer, 3);
        writer.Write(containerEntries.Length);
        foreach (var (template, value, extra) in containerEntries)
        {
            writer.Write(template);
            writer.Write(value);
            writer.Write((byte)(extra is null ? 0 : 1));
            if (extra is { } stored)
            {
                writer.Write(stored);
            }
        }

        Pad(writer, 30);
        Entity(writer, "Player", "player.s");
        writer.Write((short)0);
        for (var i = 1; i < 10; i++) writer.Write((short)-1);
        writer.Write((short)0);
        writer.Write((short)-1);
        Pad(writer, 20);
        writer.Write(42);
        Pad(writer, 17 * 4 + 8 * 2);
    });

    private static byte[] Level() => Encode(writer =>
    {
        writer.Write(8);
        writer.Write(8);
        Pad(writer, 8 + 10);
        writer.Write((byte)1);
        Text(writer, "saved_Seen", Encoding.Unicode);
        Text(writer, "13", Encoding.Unicode);
        writer.Write((byte)255);
        Pad(writer, 28 + 2);
        writer.Write((byte)1);
        writer.Write((short)89);
        Pad(writer, 76 + 17);
        writer.Write(0);
        Pad(writer, 3);
        writer.Write(0);
        Pad(writer, 30);
        Entity(writer, "Guard", @"monsters\guard.s");
        Pad(writer, 2);
    });

    private static void Entity(BinaryWriter writer, string name, string script)
    {
        Pad(writer, 12);
        Text(writer, script, Encoding.Latin1);
        Pad(writer, 3);
        writer.Write(24);
        writer.Write(57);
        Pad(writer, 8);
        Text(writer, name, Encoding.Latin1);
        Pad(writer, 47);
        writer.Write((byte)255);
    }

    private static void Text(BinaryWriter writer, string value, Encoding encoding)
    {
        writer.Write((short)value.Length);
        writer.Write(encoding.GetBytes(value));
    }

    private static void Pad(BinaryWriter writer, int count) => writer.Write(new byte[count]);

    private static byte[] Encode(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        write(writer);
        return stream.ToArray();
    }
}

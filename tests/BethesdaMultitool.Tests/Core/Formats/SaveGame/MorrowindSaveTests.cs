using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>An invented save in the layout of <see cref="MorrowindSave" />.</summary>
public sealed class MorrowindSaveTests
{
    private const uint SaveType = 32;

    [Fact]
    public void Save_GivesThePersonThePlaceAndTheWornItems()
    {
        using var file = new TempFile(Save(SaveType));

        var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(file.Path));

        Assert.Equal(BethesdaGame.Morrowind, details.Game);
        string[] expected =
        [
            "Save/Name=Testa", "Save/Game date=427-08-16", "Save/Game time=13:15", "Location/Location=Test Hall",
            "Plugins/00=Morrowind.esm", "Character/Race=Nord", "Character/Sex=Female", "Character/Level=3",
            "Character/Head=b_n_test_head", "Character/Health=52.5 / 55", "Attributes/Strength=60 / 50",
            "Attributes/Luck=40 / 40", "Skills/Block=10 / 10", "Skills/Hand-to-Hand=36 / 35", "Location/Grid=-3, -8",
            "Location/Position (X, Y, Z)=100.00, 200.00, 300.00", "Inventory/test_sword=× 1, health 70, worn",
            "Inventory/test_coin=× 44", "Inventory/test_ring=× 1, charge 12.5, worn", "Global variables/testvar=2",
            "Global variables/leftover=not set", "Global variables/tiny=0", "Global variables/part=2.5",
            "Quests/A Test Quest=stage 50 (TT_Quest)", "Quests/TT_Untitled=stage 5", "Factions/Test Guild=rank 2, reputation 7",
            "Factions/Test Temple=rank 0, reputation 0, expelled", "Known topics/testing=2 answers", "Known topics/silence=0 answers",
            "Kills/test_rat=3", "Kills/test_crab=1"
        ];
        var fields = details.Fields.Select(field => $"{field.Section}/{field.Name}={field.Value}").ToArray();
        Assert.All(expected, field => Assert.Contains(field, fields));
        Assert.DoesNotContain(fields, field => field.StartsWith("Quests/A Quest Not Started", StringComparison.Ordinal));

        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        Assert.All(details.Fields, field =>
        {
            foreach (var label in field.IsSourceName ? new[] { field.Section } : [field.Section, field.Name])
            {
                var key = "ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit));
                Assert.NotEqual(key, catalog.GetString(key));
            }
        });
    }

    [Fact]
    public void Save_GivesItsPictureAndTheExploredMap()
    {
        using var file = new TempFile(Save(SaveType));
        var save = Assert.IsType<MorrowindSave>(MorrowindSave.TryRead(file.Path));

        var picture = save.ReadScreenshot()!;
        var map = save.ReadMap()!;

        Assert.Equal((128, 128), (picture.Width, picture.Height));
        Assert.Equal([3, 2, 1], picture.Rgb[..3]);
        Assert.Equal((2, 2), (map.Width, map.Height));
        Assert.Equal([1, 2, 3], map.Rgb[..3]);
    }

    [Fact]
    public void Save_GivesTheJournalAsPlainText()
    {
        using var file = new TempFile(Save(SaveType));

        Assert.Equal("16 Last Seed (Day 1)\nFirst entry.\n\n17 Last Seed (Day 2)\nSecond < entry.\n",
            MorrowindSave.TryRead(file.Path)!.ReadJournal());
    }

    [Fact]
    public void Plugin_IsNoSave()
    {
        using var file = new TempFile(Save(type: 0));

        Assert.Null(MorrowindSave.TryRead(file.Path));
        Assert.Null(ClassicSaveDetails.TryRead(file.Path));
    }

    [Fact]
    public void CutSave_IsRefused()
    {
        using var file = new TempFile(Save(SaveType)[..^10]);

        Assert.Throws<InvalidDataException>(() => MorrowindSave.TryRead(file.Path));
    }

    private static byte[] Save(uint type)
    {
        var state = new float[66];
        (state[10], state[11], state[20], state[21], state[34], state[35]) = (52.5f, 55, 60, 50, 40, 40);
        var skills = Enumerable.Repeat(10, 54).ToArray();
        (skills[52], skills[53]) = (36, 35);
        return
        [
            .. Record("TES3", Part("HEDR", [.. Floats(1.3f), .. Ints((int)type), .. new byte[292]]),
                Part("MAST", Text("Morrowind.esm")), Part("DATA", new byte[8]),
                Part("GMDT", [.. Floats(52.5f, 55, 13.25f, 16, 7, 427), .. Fixed("Test Hall", 64), .. Floats(1), .. Fixed("Testa", 32)]),
                Part("SCRD", Ints(0xFF0000, 0xFF00, 0xFF, 0, 32)),
                Part("SCRS", [.. Enumerable.Repeat(new byte[] { 1, 2, 3, 0 }, 128 * 128).SelectMany(pixel => pixel)])),
            .. Record("GLOB", Part("NAME", Text("testvar")), Part("FNAM", "s"u8.ToArray()), Part("FLTV", Floats(2))),
            .. Record("GLOB", Part("NAME", Text("leftover")), Part("FNAM", "s"u8.ToArray()), Part("FLTV", "t le"u8.ToArray())),
            .. Record("GLOB", Part("NAME", Text("tiny")), Part("FNAM", "s"u8.ToArray()), Part("FLTV", Floats(-0.04f))),
            .. Record("GLOB", Part("NAME", Text("part")), Part("FNAM", "f"u8.ToArray()), Part("FLTV", Floats(2.5f))),
            .. Record("NPC_", Part("NAME", Text("player")), Part("FNAM", Text("Testa")), Part("RNAM", Text("Nord")),
                Part("CNAM", Text("NEWCLASSID_CHARGEN")), Part("BNAM", Text("b_n_test_head")),
                Part("KNAM", Text("b_n_test_hair")), Part("NPDT", [3, 0, .. new byte[50]]), Part("FLAG", Ints(9))),
            .. Record("NPCC", Part("NAME", Text("player00000000")), Part("NPDT", new byte[8]),
                Part("NPCO", [.. Ints(1), .. Fixed("test_sword", 32)]), Part("XIDX", Ints(0)), Part("XHLT", Ints(70)),
                Part("NPCO", [.. Ints(44), .. Fixed("test_coin", 32)]),
                Part("NPCO", [.. Ints(1), .. Fixed("test_ring", 32)]), Part("XCHG", Floats(12.5f)), Part("XHLT", Ints(0)),
                Part("WIDX", Ints(2, 0)), Part("WIDX", Ints(0, 0))),
            .. Record("REFR", Part("FRMR", Ints(1)), Part("NAME", Text("PlayerSaveGame")),
                Part("ACDT", Floats(state)), Part("CHRD", Ints(skills)), Part("DATA", Floats(100, 200, 300, 0, 0, 1))),
            .. Record("FMAP", Part("MAPH", Ints(2, 9)), Part("MAPD", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12])),
            .. Record("QUES", Part("NAME", Text("A Quest Not Started"))),
            .. Record("QUES", Part("NAME", Text("A Test Quest")), Part("DATA", Text("111")), Part("DATA", Text("222"))),
            .. Record("DIAL", Part("NAME", Text("TT_Quest")), Part("XIDX", Ints(50))),
            .. Record("INFO", Part("INAM", Text("111")), Part("ACDT", Text("player"))),
            .. Record("INFO", Part("INAM", Text("222")), Part("ACDT", Text("player"))),
            .. Record("DIAL", Part("NAME", Text("TT_Untitled")), Part("XIDX", Ints(5))),
            .. Record("DIAL", Part("NAME", Text("Testing")), Part("XIDX", Ints(0))),
            .. Record("INFO", Part("INAM", Text("333")), Part("ACDT", Text("test_person"))),
            .. Record("INFO", Part("INAM", Text("444")), Part("ACDT", Text("test_person"))),
            .. Record("KLST", Part("KNAM", Text("test_rat")), Part("CNAM", Ints(3)), Part("KNAM", Text("test_crab")),
                Part("CNAM", Ints(1)), Part("INTV", Ints(0))),
            .. Record("JOUR", Part("NAME", [.. Text("<FONT COLOR=\"9F0000\">16 Last Seed (Day 1)</FONT><BR>\r\nFirst entry.<P>\r\n" +
                "<FONT COLOR=\"9F0000\">17 Last Seed (Day 2)</FONT><BR>\r\nSecond < entry.<P>\r\n"), .. new byte[20]])),
            .. Record("PCDT", Part("DNAM", Text("testing")), Part("DNAM", Text("silence")), Part("ENAM", Ints(-3, -8)),
                Part("FNAM", [.. Ints(2, 7, 1), .. Fixed("Test Guild", 32)]), Part("FNAM", [.. Ints(0, 0, 3), .. Fixed("Test Temple", 32)]))
        ];
    }

    private static byte[] Record(string type, params byte[][] parts)
    {
        var data = parts.SelectMany(part => part).ToArray();
        return [.. Encoding.ASCII.GetBytes(type), .. Ints(data.Length, 0, 0), .. data];
    }

    private static byte[] Part(string name, byte[] data) =>
        [.. Encoding.ASCII.GetBytes(name), .. Ints(data.Length), .. data];

    private static byte[] Text(string value) => [.. Encoding.ASCII.GetBytes(value), 0];

    private static byte[] Fixed(string value, int length)
    {
        var text = new byte[length];
        Encoding.ASCII.GetBytes(value, text);
        return text;
    }

    private static byte[] Ints(params int[] values)
    {
        var bytes = new byte[values.Length * 4];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(index * 4), values[index]);
        }

        return bytes;
    }

    private static byte[] Floats(params float[] values) =>
        Ints([.. values.Select(BitConverter.SingleToInt32Bits)]);

    private sealed class TempFile : IDisposable
    {
        public TempFile(byte[] bytes)
        {
            Path = System.IO.Path.GetTempFileName();
            File.WriteAllBytes(Path, bytes);
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }
}

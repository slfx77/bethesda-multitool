using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The per-line inputs (<see cref="BattlespireEnvironmentSettings.From" />) for the seven single-player line shapes of the
///     retail LEVELS.TXT, written here as synthetic rows over synthetic levels holding the retail WATR values (the census of
///     docs/formats/battlespire-game-exe-sky-water-20261027.md section 6).
/// </summary>
public sealed class BattlespireEnvironmentSettingsTests
{
    /// <summary>The seven single-player lines, as the retail file holds them (tab-separated).</summary>
    private const string Lines =
        "l1.bs6\t\tLv1\t\t1336\tNNF\txxxx\t\t555\t1024\tnodes.l1\t1500\t4096\t80\tThe Weir Gate\r\n" +
        "l3.bs6\t\tLv2\t\t1024\tNNF\tsky1.bsi\t555\t4000\tnodes.l3\t1000\t2048\t55\tCaitiff\r\n" +
        "l2.bs6\t\tLv3\t\t1336\tNYF\tl2sky.bsi\t555\t4000\tnodes.l2\t1500\t2048\t80\tThe Soul Cairn\r\n" +
        "l4.bs6\t\tLv4\t\t1336\tNYF\txxxx\t\t555\t3500\tnodes.l4\t1500\t3072\t60\tShade Perilous\r\n" +
        "l5.bs6\t\tLv5\t\t2000\tNYC\tl5sky.bsi\t444\t31000\tnodes.l5\t2500\t6000\t60\tThe Chimera of Desolation\r\n" +
        "l6.bs6\t\tLv6\t\t1336\tNYF\tl6sky.bsi\t555\t3500\tnodes.l6\t1500\t3072\t60\tHavok Wellhead\r\n" +
        "l8.bs6\t\tLv7\t\t3500\tNNC\tsky1.bsi\t444\t31000\tnodes.l8\t2000\t6000\t100\tMehrunes Dagon\r\n";

    /// <summary>
    ///     ⚑ Each line's sky (stem, offset, S = 50 x far, the interface divisor 100), water (WATR, S_w = 50 x far), clear,
    ///     haze inputs and the under-water test's level: line 1 neither (the solid clear stays), line 2 SKY1 at -400 over
    ///     51,200, line 3 L2SKY at -600 over 66,800 with water at 303, line 4 water at 0 alone, line 5 L5SKY over 100,000 with
    ///     water at 91 and the gray clear, line 6 L6SKY with water at 354, line 7 SKY1 over 175,000 with no water (level
    ///     10,000). ⛔ Near misses: S from the under-water far 1024 (51,200 on every line) and a water level of 0 taken as
    ///     no water (line 4 has water at y 0).
    /// </summary>
    /// <param name="line">The LEVELS.TXT line.</param>
    /// <param name="watr">The level's WATR, or -1 for none.</param>
    /// <param name="stem">The sky stem, or null.</param>
    /// <param name="offset">The plane offset, or 0 for no sky.</param>
    /// <param name="size">S, or 0 for no sky.</param>
    /// <param name="water">The water level, or -1 for no water.</param>
    /// <param name="clear">The clear word.</param>
    /// <param name="haze">The haze table.</param>
    /// <param name="far">The far distance.</param>
    /// <param name="start">The start distance.</param>
    [Theory]
    [InlineData(1, 0, null, 0, 0, -1, 0x0421, 555, 1336, 824)]
    [InlineData(2, 0, "sky1", -400, 51_200, -1, 0x0421, 555, 1024, 512)]
    [InlineData(3, 303, "l2sky", -600, 66_800, 303, 0x0421, 555, 1336, 824)]
    [InlineData(4, 0, null, 0, 0, 0, 0x0421, 555, 1336, 824)]
    [InlineData(5, 91, "l5sky", -600, 100_000, 91, 0x3DEF, 444, 2000, 8)]
    [InlineData(6, 354, "l6sky", -600, 66_800, 354, 0x0421, 555, 1336, 824)]
    [InlineData(7, 0, "sky1", -600, 175_000, -1, 0x3DEF, 444, 3500, 8)]
    public void From_ReadsTheLineAndItsLevel(int line, int watr, string? stem, int offset, int size, int water,
        int clear, int haze, int far, int start)
    {
        var settings = BattlespireEnvironmentSettings.From(Row(line), Level(watr));

        Assert.Equal(line, settings.Line);
        Assert.Equal((ushort)clear, settings.ClearWord);
        Assert.Equal(new BattlespireHazeInputs(haze, far, start), settings.Haze);
        if (stem is null)
        {
            Assert.Null(settings.Sky);
        }
        else
        {
            var sky = Assert.IsType<BattlespireSkySettings>(settings.Sky);
            Assert.Equal(stem, sky.Stem);
            Assert.Equal(offset, sky.PlaneOffset);
            Assert.Equal((double)size, sky.Size);
            Assert.Equal(BattlespireSkySheet.InterfaceDivisor, sky.Divisor);
            if (far != BattlespireHaze.UnderWaterFar)
            {
                Assert.NotEqual(50.0 * BattlespireHaze.UnderWaterFar, sky.Size);
            }
        }

        if (water < 0)
        {
            Assert.Null(settings.Water);
            Assert.Equal(BattlespireWaterPlane.NoWater, settings.WaterLevel);
        }
        else
        {
            var plane = Assert.IsType<BattlespireWaterSettings>(settings.Water);
            Assert.Equal((water, 50.0 * far), (plane.Level, plane.Size));
            Assert.Equal(water, settings.WaterLevel);
        }

        Assert.Equal(line != 1, settings.HasEnvironment);
        Assert.Null(settings.SkyReason);
    }

    /// <summary>
    ///     ⚑ The 'Y' test is case-sensitive (<c>cmp byte ptr [eax + 0x12], 0x59</c> at 0x266A0): "NyF" turns no water on, and
    ///     an illegal sky name sets up no sky and says why. ⛔ Near miss: a case-folded test.
    /// </summary>
    [Fact]
    public void From_IsCaseSensitive_AndNamesAnIllegalSky()
    {
        var table = BattlespireLevelTable.Parse(
            "l2.bs6\t\tLv1\t\t1336\tN\tx\t\t555\t1024\r\n" +
            "l2.bs6\t\tLv2\t\t1336\tN\tx\t\t555\t1024\r\n" +
            "l2.bs6\t\tLv3\t\t1336\tNyF\tsky!.bsi\t555\t4000\r\n");

        var settings = BattlespireEnvironmentSettings.From(table.Rows[2], Level(303));

        Assert.Null(settings.Water);
        Assert.Null(settings.Sky);
        Assert.False(settings.HasEnvironment);
        Assert.Contains("TEXTURE FILE ERROR", settings.SkyReason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The Assumed water rules are named when a line reaches them (design review R-17): line 3 ('Y') over a level with no
    ///     WATR keeps the plane off at 10,000 and says so; over a level holding two WATR chunks it takes the last (303 after 7)
    ///     and says so; one WATR, or a line that turns no water on, gives no note. The renderer's summary carries the note.
    ///     ⛔ Near miss: the first WATR (7).
    /// </summary>
    [Fact]
    public void From_NamesTheAssumedWaterRules()
    {
        var none = BattlespireEnvironmentSettings.From(Row(3), Level(-1));
        var twice = BattlespireEnvironmentSettings.From(Row(3), Bs6File.Parse(TwoWaterChunks(), "TWICE.BS6"));
        var once = BattlespireEnvironmentSettings.From(Row(3), Level(303));
        var dry = BattlespireEnvironmentSettings.From(Row(1), Level(-1));

        Assert.Null(none.Water);
        Assert.Equal(BattlespireWaterPlane.NoWater, none.WaterLevel);
        Assert.Contains("the level holds no WATR, so the plane stays off at 10,000", none.WaterNote,
            StringComparison.Ordinal);
        Assert.Equal(303, twice.WaterLevel);
        Assert.NotEqual(7, twice.WaterLevel);
        Assert.Contains("the level holds 2 WATR chunks; the water is the last", twice.WaterNote, StringComparison.Ordinal);
        Assert.Null(once.WaterNote);
        Assert.Null(dry.WaterNote);
        var renderer = BattlespireEnvironmentRenderer.Create(none, BattlespireEnvironmentTestData.CodedSky(), null,
            BattlespireEnvironmentTestData.Parsed(BattlespireEnvironmentTestData.LineHazeBytes()), null, null, []);
        Assert.True(renderer.DrawsSky);
        Assert.Contains("; " + none.WaterNote, renderer.Summary(), StringComparison.Ordinal);
    }

    private static BattlespireLevelRow Row(int line)
    {
        return BattlespireLevelTable.Parse(Lines).Rows.Single(row => row.Line == line);
    }

    private static Bs6File Level(int watr)
    {
        var builder = new Bs6TestLevelBuilder { Water = watr < 0 ? null : watr };
        builder.AddMesh("block");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0));
        return Bs6File.Parse(builder.Build(), "LEVEL.BS6");
    }

    /// <summary>A GNRL holding two WATR chunks, 7 then 303.</summary>
    private static byte[] TwoWaterChunks()
    {
        byte[] body = [.. Chunk("WATR", 7), .. Chunk("WATR", 303)];
        var gnrl = new byte[8 + body.Length];
        Encoding.ASCII.GetBytes("GNRL", gnrl.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32LittleEndian(gnrl.AsSpan(4), (uint)body.Length);
        body.CopyTo(gnrl, 8);
        return gnrl;
    }

    /// <summary>A chunk holding one little-endian i32.</summary>
    private static byte[] Chunk(string tag, int value)
    {
        var chunk = new byte[12];
        Encoding.ASCII.GetBytes(tag, chunk.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), 4);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(8), value);
        return chunk;
    }
}

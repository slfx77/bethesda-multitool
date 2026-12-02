using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

/// <summary>
///     Morrowind's interior water and its land heights as Morrowind.exe loads them (<see cref="Tes3CellWater" />,
///     <see cref="Tes3LandDraft.DrawnHeights" />; morrowind-engine.md, "Morrowind exterior sea").
/// </summary>
public class Tes3CellWaterTests
{
    private const int IntvLevel = -40;
    private const float WhgtLevel = 2.5f;

    [Theory]
    [InlineData("INTV", "WHGT", WhgtLevel)]
    [InlineData("WHGT", "INTV", (float)IntvLevel)]
    public void TheCellParserTakesTheLaterOfIntvAndWhgt(string first, string second, float expected)
    {
        // Morrowind.esm stores an interior's level as INTV, an int32 the engine makes a float (0x4dd553); Tribunal and
        // later files store WHGT; Load 0x4dcbb0 reads both in file order. Near miss: WHGT alone, which left every
        // flooded Morrowind.esm interior (193 with the has-water flag) dry.
        var stream = new List<byte>();
        AppendSub(stream, "NAME", "Flooded Cave\0"u8.ToArray());
        AppendSub(stream, "DATA", CellHeader(0x03));
        AppendLevel(stream, first);
        AppendLevel(stream, second);
        var data = stream.ToArray();

        var draft = Tes3CellParser.Parse(data, data.Length, 0x10, 0);

        Assert.Equal(expected, draft.WaterHeight);
    }

    [Theory]
    [InlineData(0x03, 12f, 12f)] // a flooded interior: its own level
    [InlineData(0x03, null, 0f)] // no file stored a level: the engine's 0.0 (0x4db500)
    [InlineData(0x01, 12f, null)] // no has-water flag: 0x51ba20 culls the sea
    [InlineData(0x81, 12f, 0f)] // behaves like an exterior: has-water added by the loader, the sea at 0.0 (0x4e28b0)
    [InlineData(0x83, null, 0f)]
    [InlineData(0x02, 12f, null)] // an exterior: the worldspace's sea at -1, never a cell level
    public void AnInteriorsWaterIsWhereTheEnginePlacesIt(int storedFlags, float? recordLevel, float? expected)
    {
        // Near misses: "no level, no water" (the old rule) and an exterior's WHGT overriding the sea.
        var cell = new CellRecord
        {
            FormId = 0x10,
            Flags = unchecked((uint)Tes3CellWater.LoadedFlags(storedFlags)),
            WaterHeight = Tes3CellWater.StoredLevel(storedFlags, recordLevel)
        };

        Assert.Equal(expected, Tes3CellWater.InteriorLevel(cell));
    }

    [Fact]
    public void ALaterRecordWithoutALevelKeepsTheEarlierOne()
    {
        // A record that stores no level contributes none, so the cell merge (each field the later file stores wins)
        // keeps the earlier file's level, as Load leaves +0x90 untouched. A later behave-like-exterior record does
        // contribute 0.0: the engine always places that cell's sea at 0.0.
        Assert.Null(Tes3CellWater.StoredLevel(0x03, null));
        Assert.Equal(0f, Tes3CellWater.StoredLevel(0x83, null));
        Assert.Equal(0f, Tes3CellWater.StoredLevel(0x81, 30f));
    }

    [Theory]
    [InlineData(0x07u, 80f)] // the height flag: VHGT drawn
    [InlineData(0x06u, Tes3LandDraft.NoHeightsZ)] // VHGT stored, bit 0x01 clear: not read (0x4caf40)
    public void ALandDrawsItsHeightsOnlyUnderTheHeightFlag(uint dataFlags, float expected)
    {
        // Each block is reset to a template at -2048 (0x4cbdf0 from 0x4ca3c0) before VHGT is read, so a land whose
        // heights the engine skips draws flat ground there. Near miss: the stored VHGT whatever the flag.
        var land = Land(dataFlags, withHeights: true, withColors: false);
        var draft = Tes3LandParser.Parse(land, land.Length)!;

        var heights = draft.DrawnHeights();

        Assert.Equal(expected, heights[0, 0]);
        Assert.Equal(expected, heights[64, 64]);
    }

    [Fact]
    public void ALandWithoutVhgtIsFlatAtMinus2048()
    {
        // 104 LANDs of the masters (98 in Morrowind.esm, 6 in Bloodmoon.esm) store no VHGT; the engine still draws
        // them, flat, far under the sea. Near miss: no ground at all.
        var land = Land(0x04u, withHeights: false, withColors: false);
        var draft = Tes3LandParser.Parse(land, land.Length)!;

        var heights = draft.DrawnHeights();

        Assert.All(Flatten(heights), z => Assert.Equal(-2048f, z));
    }

    [Theory]
    [InlineData(0x07u, true)]
    [InlineData(0x05u, false)] // VCLR stored, bit 0x02 clear: not read (0x4caf40)
    public void ALandsColoursFollowTheColourFlag(uint dataFlags, bool colorsDrawn)
    {
        var land = Land(dataFlags, withHeights: true, withColors: true);
        var draft = Tes3LandParser.Parse(land, land.Length)!;

        var visual = Tes3RecordParser.BuildLandVisualData(draft, new Dictionary<int, uint>());

        // The record's visual data stays either way, so a plugin LAND still replaces the master's colours in a merge.
        Assert.NotNull(visual);
        Assert.Equal(colorsDrawn, visual.VertexColors is not null);
    }

    private static IEnumerable<float> Flatten(float[,] grid)
    {
        foreach (var z in grid)
        {
            yield return z;
        }
    }

    private static byte[] Land(uint dataFlags, bool withHeights, bool withColors)
    {
        var stream = new List<byte>();
        var grid = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(grid, -2);
        BinaryPrimitives.WriteInt32LittleEndian(grid.AsSpan(4), -10);
        AppendSub(stream, "INTV", grid);
        AppendSub(stream, "DATA", BitConverter.GetBytes(dataFlags));
        if (withHeights)
        {
            // Offset 10 and no deltas: every vertex at 10 x 8 = 80 units.
            var vhgt = new byte[4 + Tes3LandDraft.Size * Tes3LandDraft.Size + 3];
            BinaryPrimitives.WriteSingleLittleEndian(vhgt, 10f);
            AppendSub(stream, "VHGT", vhgt);
        }

        if (withColors)
        {
            AppendSub(stream, "VCLR", new byte[Tes3LandDraft.Size * Tes3LandDraft.Size * 3]);
        }

        return [.. stream];
    }

    private static void AppendLevel(List<byte> stream, string signature)
    {
        var payload = new byte[4];
        if (signature == "INTV")
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload, IntvLevel);
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(payload, WhgtLevel);
        }

        AppendSub(stream, signature, payload);
    }

    private static byte[] CellHeader(int flags)
    {
        var data = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(data, flags);
        return data;
    }

    private static void AppendSub(List<byte> stream, string signature, byte[] payload)
    {
        stream.AddRange(Encoding.ASCII.GetBytes(signature));
        var size = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)payload.Length);
        stream.AddRange(size);
        stream.AddRange(payload);
    }
}

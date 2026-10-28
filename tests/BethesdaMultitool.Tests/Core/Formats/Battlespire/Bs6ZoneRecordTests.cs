using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Worlds.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The door zone records of a level (Z-1 in docs/formats/battlespire-game-exe-sky-water-20261027.md): a STRU record of
///     kind 100 under an OBJD with a 30-byte RAWD (the sub-level's name in 18 bytes, the ambient code at +0x12, the water at
///     +0x16, the haze flag at +0x1A), read in file order.
/// </summary>
public sealed class Bs6ZoneRecordTests
{
    /// <summary>
    ///     ⚑ A kind-100 record under an OBJD reads its sub-level, its ambient code 4 (GAME.EXE's ambient 1,024), its water
    ///     5000 and its flag 0 (HAZE.555 and the clear 0x0421); a set flag selects HAZE.444 and 0x3DEF. ⛔ Near miss: reading
    ///     the record from FLAD STRUs only, which finds none of these and takes the FLAD's.
    /// </summary>
    [Fact]
    public void Find_ReadsAnObjdZoneRecord_NotAFladsStru()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("door");
        builder.AddObject(7, 0, (0, 0, 0), (0, 0, 0))
            .AddObjectWithStruct(42, 0, (10, 0, 10), (0, 0, 0), Bs6ZoneRecord.Kind,
                BattlespireEnvironmentTestData.ZonePayload("INTOMB", 4, 5000, 0))
            .AddObjectWithStruct(43, 0, (20, 0, 20), (0, 0, 0), Bs6ZoneRecord.Kind,
                BattlespireEnvironmentTestData.ZonePayload("INGRAY", 6, 10_000, 1))
            .AddFlatWithStruct(9, "start", (0, -40, 0), Bs6ZoneRecord.Kind,
                BattlespireEnvironmentTestData.ZonePayload("FLATZONE", 1, 1, 0));

        var records = Bs6ZoneRecord.Find(Bs6File.Parse(builder.Build(), "L5.BS6"));

        Assert.Equal(2, records.Count);
        var tomb = records[0];
        Assert.Equal((1, 42, "INTOMB", 4, 5000, 0, 30), (tomb.ObjectOrdinal, tomb.ObjectId, tomb.SubLevel,
            tomb.AmbientCode, tomb.WaterLevel, tomb.HazeFlag, tomb.PayloadLength));
        Assert.Equal(1024, tomb.Ambient);
        Assert.Equal((ushort)0x0421, tomb.ClearWord);
        Assert.Equal(555, tomb.Haze);
        var gray = records[1];
        Assert.Equal(("INGRAY", Bs6ZoneRecord.NoWater, 1536), (gray.SubLevel, gray.WaterLevel, gray.Ambient));
        Assert.Equal((ushort)0x3DEF, gray.ClearWord);
        Assert.Equal(444, gray.Haze);
        Assert.DoesNotContain(records, static zone => zone.SubLevel == "FLATZONE");
    }

    /// <summary>
    ///     ⚑ A kind-0x65 record (the start record) is no zone, and a 29-byte RAWD is refused (GAME.EXE's record needs 30); two
    ///     records keep their file order.
    /// </summary>
    [Fact]
    public void Find_TakesOnlyKind100WithThirtyBytes_InFileOrder()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("door");
        builder.AddObjectWithStruct(1, 0, (0, 0, 0), (0, 0, 0), 0x65, Bs6TestLevelBuilder.Value(0))
            .AddObjectWithStruct(2, 0, (0, 0, 0), (0, 0, 0), Bs6ZoneRecord.Kind,
                BattlespireEnvironmentTestData.ZonePayload("SHORT", 4, 5000, 0, length: 29))
            .AddObjectWithStruct(3, 0, (0, 0, 0), (0, 0, 0), Bs6ZoneRecord.Kind,
                BattlespireEnvironmentTestData.ZonePayload("SECOND", 4, 5000, 0))
            .AddObjectWithStruct(4, 0, (0, 0, 0), (0, 0, 0), Bs6ZoneRecord.Kind,
                BattlespireEnvironmentTestData.ZonePayload("", 5, 443, 0));

        var records = Bs6ZoneRecord.Find(Bs6File.Parse(builder.Build(), "L5.BS6"));

        Assert.Equal(new[] { ("SECOND", 2), ("", 3) },
            records.Select(static zone => (zone.SubLevel, zone.ObjectOrdinal)).ToArray());
        Assert.Equal(1280, records[1].Ambient);
    }
}

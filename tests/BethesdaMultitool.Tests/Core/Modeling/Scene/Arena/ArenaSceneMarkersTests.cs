using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The Arena markers row (<see cref="ArenaSceneMarkers" />) states the transition rule its scan applies, ACD.EXE's
///     automap rule (0000:3825), and lists by it a wall whose low byte is 0x40 or more.
/// </summary>
public sealed class ArenaSceneMarkersTests
{
    /// <summary>
    ///     The row's <c>transitionRule</c> names the wall id <c>map1 &amp; 0x3F</c>, the 1-based ids tested LEVELDOWN first,
    ///     its source 0000:3825 and open item O3 (near miss: the former text, the high byte minus 1, OpenTESArena's
    ///     reading). The map's one wall, 0x4343 (low byte 0x43, wall id 3: the fixture .INF's *LEVELUP slot 2 plus 1), is
    ///     its one marker, a level transition up with texture id 2, which the high-byte id (0x43 - 1 = 66, no slot) misses.
    /// </summary>
    [Fact]
    public void Row_StatesTheAutomapWallRule_AndListsAWallTheHighByteRuleMisses()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(1, 0, 0x4343);

        var document = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions()).Document;

        var row = ArenaMifSceneModelReaderTests.Row(document, ArenaSceneNativeState.MarkersKind);
        var rule = row["transitionRule"]!.GetValue<string>();
        Assert.Contains("whose wall id, map1 & 0x3F, equals the .INF's 1-based *LEVELDOWN id (slot + 1)", rule,
            StringComparison.Ordinal);
        Assert.Contains("else its *LEVELUP id, else one of its *MENU ids", rule, StringComparison.Ordinal);
        Assert.Contains("ACD.EXE's automap at 0000:3825", rule, StringComparison.Ordinal);
        Assert.Contains("low byte is 0x40 or more (open item O3) was not read", rule, StringComparison.Ordinal);
        Assert.DoesNotContain("high byte minus 1", rule, StringComparison.Ordinal);
        Assert.DoesNotContain("OpenTESArena", rule, StringComparison.Ordinal);
        var marker = Assert.Single(row["markers"]!.AsArray())!;
        Assert.Equal("levelUp", marker["kind"]!.GetValue<string>());
        Assert.Equal(0x4343, marker["voxel"]!.GetValue<int>());
        Assert.Equal(2, marker["textureId"]!.GetValue<int>());
    }
}

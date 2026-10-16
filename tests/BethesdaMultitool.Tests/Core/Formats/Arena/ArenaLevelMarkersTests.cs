using BethesdaMultitool.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The level transitions and menu walls <see cref="ArenaLevelMarkers.Transitions" /> finds, by ACD.EXE's automap rule
///     (0000:3825): a wall's id is its low six bits, matched against the .INF's 1-based ids, <c>*LEVELDOWN</c> first, then
///     <c>*LEVELUP</c>, then the <c>*MENU</c> ids. Near misses: the former high byte &amp; 0x7F id, which misses a wall whose
///     low byte is 0x40 or more (18 retail walls, all in BLANK.MIF level 0), and the former LEVELUP-first order.
/// </summary>
public sealed class ArenaLevelMarkersTests
{
    /// <summary>Slots: FLOOR 0, WALL 1, UP 2 (*LEVELUP, id 3), DOWN 3 (*LEVELDOWN, id 4), DOOR 4 (*MENU 6, id 5).</summary>
    private const string Inf =
        "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*LEVELUP\r\nUP.IMG\r\n*LEVELDOWN\r\nDOWN.IMG\r\n" +
        "*MENU 6\r\nDOOR.IMG\r\n";

    /// <summary>An .INF whose *LEVELUP and *LEVELDOWN both name slot 1 (id 2).</summary>
    private const string BothInf = "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\n*LEVELUP\r\n*LEVELDOWN\r\nSTAIR.IMG\r\n";

    /// <summary>
    ///     One row: the *LEVELUP wall 0x0303, the *LEVELDOWN wall 0x0404, the menu wall 0x0505, a plain wall 0x0202, and the
    ///     walls 0x4343 and 0x4545 whose low bytes 0x43 and 0x45 are ids 3 and 5: a level transition up and a menu wall,
    ///     which the high byte &amp; 0x7F rule (ids 66 and 68, no slot) does not find.
    /// </summary>
    [Fact]
    public void Transitions_MatchTheLowSixBitsAgainstTheOneBasedIds()
    {
        var textures = Textures(Inf);
        ushort[] map1 = [0x0303, 0x0404, 0x0505, 0x0202, 0x4343, 0x4545];
        var planes = new ArenaLevelPlanes(6, 1, new ushort[6], map1, []);

        var markers = ArenaLevelMarkers.Transitions(planes, textures, TestContext.Current.CancellationToken);

        Assert.Equal(5, markers.Count);
        Assert.Equal((ArenaVoxelMarkerKind.LevelUp, 0, 2), Key(markers[0]));
        Assert.Equal((ArenaVoxelMarkerKind.LevelDown, 1, 3), Key(markers[1]));
        Assert.Equal((ArenaVoxelMarkerKind.Menu, 2, 4), Key(markers[2]));
        Assert.Equal(6, markers[2].Index);
        Assert.Equal((ArenaVoxelMarkerKind.LevelUp, 4, 2), Key(markers[3]));
        Assert.Equal((ArenaVoxelMarkerKind.Menu, 5, 4), Key(markers[4]));
        Assert.Equal(0, HighByteRuleMatches(textures, 0x4343) + HighByteRuleMatches(textures, 0x4545));
        Assert.Equal(1, HighByteRuleMatches(textures, 0x0303));
    }

    /// <summary>
    ///     A wall whose id is both the *LEVELUP and the *LEVELDOWN id is a transition down, as 0000:3825 tests LEVELDOWN
    ///     first (near miss: LEVELUP first).
    /// </summary>
    [Fact]
    public void Transitions_TestLevelDownBeforeLevelUp()
    {
        var textures = Textures(BothInf);
        ushort[] map1 = [0x0202];
        var planes = new ArenaLevelPlanes(1, 1, new ushort[1], map1, []);

        var marker = Assert.Single(ArenaLevelMarkers.Transitions(planes, textures, TestContext.Current.CancellationToken));

        Assert.Equal(textures.LevelUpIndex, textures.LevelDownIndex);
        Assert.Equal(ArenaVoxelMarkerKind.LevelDown, marker.Kind);
    }

    private static (ArenaVoxelMarkerKind Kind, int Column, int TextureId) Key(ArenaVoxelMarker marker)
    {
        return (marker.Kind, marker.Column, marker.TextureId);
    }

    /// <summary>The near miss: how many of the transition and menu slots the former rule's id, (high byte &amp; 0x7F) - 1, names.</summary>
    private static int HighByteRuleMatches(ArenaInfVoxelTextures textures, ushort wall)
    {
        var id = ((wall & 0x7F00) >> 8) - 1;
        return (textures.LevelUpIndex == id ? 1 : 0) + (textures.LevelDownIndex == id ? 1 : 0) +
               (ArenaLevelMarkers.MenuId(textures, id) is null ? 0 : 1);
    }

    private static ArenaInfVoxelTextures Textures(string text)
    {
        return ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(text, "TEST.INF"));
    }
}

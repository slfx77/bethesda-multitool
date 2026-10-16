using BethesdaMultitool.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     ACD.EXE's automap colors (<see cref="ArenaAutomapColors" />): one row per rule of the interior and city reader
///     0000:303C and the wilderness reader 0000:3161, each with the near miss a rival reading gives (the verifier's rival
///     list, TestOutput/automap-colors-re-20261014-verify), which the rule must not give; the seen intensities and the band's
///     signed compare; the EMS frame's wrap; the wall id precedence; the bounds; and the index plane's orientation.
/// </summary>
/// <remarks>
///     The ids of every row: <c>*LEVELUP</c> 3, <c>*LEVELDOWN</c> 4, <c>*MENU</c> 0 = 5, 1 = 7, 5 = 9, 8 = 10, 9 = 11 and
///     ITEM 15 = 37 (the game's 1-based bytes). Rows give -1 for "nothing drawn".
/// </remarks>
public sealed class ArenaAutomapColorsTests
{
    private const int None = -1;

    /// <summary>The fixture's MENU table: 5, 7, unset x 3, 9, unset x 2, 10, 11, unset x 6.</summary>
    private static readonly byte[] MenuTable =
        [5, 7, 0xFF, 0xFF, 0xFF, 9, 0xFF, 0xFF, 10, 11, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    private static readonly ArenaAutomapIds Ids = ArenaAutomapIds.Create(3, 4, MenuTable, 37);

    /// <summary>The four bands: platforms, dry, wet and other chasms.</summary>
    private static readonly byte[] BandColors = [0xF4, 0xD4, 0xB4, 0x94];

    /// <summary>
    ///     The interior and city reader at full intensity (seen 0x15, frame 0xE000). Each row's rival is what the named near
    ///     miss draws; the game draws the expected color and never the rival.
    /// </summary>
    [Theory]
    [InlineData(0x0000, 0x0000, None, 0x35, "air over a floor: nothing (rival: the floor drawn as ground)")]
    [InlineData(0x0202, 0x0000, 0x35, None, "a solid wall: gray 0x35 (rival: nothing)")]
    [InlineData(0x0102, 0x0000, 0xF4, 0x35, "a raised platform: band 0xF4 (rival: a wall's gray)")]
    [InlineData(0x0102, 0x0D00, 0xF4, 0xB4, "a platform over a wet chasm keeps 0xF4 (rival: the chasm's color, 717 cells)")]
    [InlineData(0x0202, 0x0C00, 0xF4, 0xD4, "a solid wall over a dry chasm: 0xF4 (rival: the open dry chasm's 0xD4)")]
    [InlineData(0x0202, 0x0D00, 0xB4, 0x35, "a solid wall over a wet chasm: 0xB4 (rival: walls over chasms as walls, 6,422)")]
    [InlineData(0x0202, 0x0E00, 0x94, 0x35, "a solid wall over lava: 0x94 (rival: the wall's gray)")]
    [InlineData(0x0000, 0x0C00, 0xD4, 0xF4, "an open dry chasm: 0xD4 (rival: the wall-over-chasm 0xF4)")]
    [InlineData(0x0000, 0x0D00, 0xB4, 0x94, "an open wet chasm, stored 0x0D00 exactly: 0xB4 (rival: other chasm 0x94)")]
    [InlineData(0x0000, 0x0E00, 0x94, 0xB4, "lava: any other chasm word, 0x94 (rival: water's 0xB4)")]
    [InlineData(0x0000, 0x0D02, 0x94, 0xB4, "a chasm word with a low byte is not 0x0D00 exactly: 0x94 (rival: by id, 0xB4)")]
    [InlineData(0x0000, 0x0F00, 0x94, None, "FLOR id 0x0F is a chasm too: 0x94 (rival: only ids 0x0C..0x0E are chasms)")]
    [InlineData(0x0000, 0x0BFF, None, 0xD4, "the word below 0x0C00 is no chasm: nothing (rival: chasm by a high byte of 0x0B)")]
    [InlineData(0x9005, 0x0000, 0x35, None, "a transparent wall without bit 0x100: gray (rival: nothing)")]
    [InlineData(0x9105, 0x0000, None, 0x35, "a walk-through transparent wall: nothing (rival: drawn, 449 cells)")]
    [InlineData(0xA005, 0x0000, 0x35, None, "an edge without bit 0x100: gray (rival: edges only when blocking, 708)")]
    [InlineData(0xA105, 0x0000, 0x35, None, "an edge with bit 0x100: gray (rival: nothing)")]
    [InlineData(0xB005, 0x0000, 0x4A, 0x35, "a door: 0x4A (rival: a wall's gray)")]
    [InlineData(0xC005, 0x0000, None, 0x35, "type 0xC: nothing (rival: drawn as a wall)")]
    [InlineData(0xD005, 0x0000, None, 0x35, "a diagonal (type 0xD): nothing (rival: diagonals drawn, 1,684)")]
    [InlineData(0xE005, 0x0000, None, 0x35, "type 0xE: nothing (rival: drawn as a wall)")]
    [InlineData(0xF005, 0x0000, None, 0x35, "type 0xF: nothing (rival: drawn as a wall)")]
    [InlineData(0x8005, 0x0000, None, 0x35, "a flat over a floor: nothing (rival: drawn as a wall)")]
    [InlineData(0x8005, 0x0D00, 0xB4, None, "a flat over a wet chasm: the floor decides, 0xB4 (rival: nothing)")]
    [InlineData(0x0303, 0x0000, 0x95, 0x35, "the *LEVELUP wall (id 3): 0x95 (rival: gray)")]
    [InlineData(0x0404, 0x0000, 0x97, 0x35, "the *LEVELDOWN wall (id 4): 0x97 (rival: gray)")]
    [InlineData(0x0909, 0x0000, 0x4A, 0x35, "a *MENU wall (id 9): 0x4A (rival: gray)")]
    [InlineData(0x4949, 0x0000, 0x4A, 0x35, "a wall of low byte 0x49 is id 9, a menu wall (rival: the high byte & 0x7F, 18 walls)")]
    [InlineData(0x0303, 0x0D00, 0xB4, 0x95, "a *LEVELUP wall over a wet chasm takes the chasm's band (rival: 0x95)")]
    public void InteriorReader_DrawsEachRule_NotItsNearMiss(int map1, int floor, int expected, int rival,
        string rule)
    {
        var color = ToInt(ArenaAutomapColors.ColorAt(ArenaMapKind.Interior, (ushort)map1, (ushort)floor, Ids));

        Assert.Equal((rule, expected), (rule, color));
        Assert.NotEqual(rival, color);
        Assert.Equal(color, ToInt(ArenaAutomapColors.ColorAt(ArenaMapKind.City, (ushort)map1, (ushort)floor, Ids)));
    }

    /// <summary>
    ///     The wilderness reader (no fog). Each row's rival is the named near miss: the interior reader in the wilderness
    ///     (38,808 retail cells), every MENU wall red (196), or the road read by the FLOR high byte.
    /// </summary>
    [Theory]
    [InlineData(0x0707, 0x0000, 0x94, 0x30, "a wall whose id is MENU 1 (7): red 0x94 (rival: 0x30)")]
    [InlineData(0x0909, 0x0000, 0x94, 0x30, "MENU 5 (9): red 0x94 (rival: 0x30)")]
    [InlineData(0x0A0A, 0x0000, 0x94, 0x30, "MENU 8 (10): red 0x94 (rival: 0x30)")]
    [InlineData(0x0B0B, 0x0000, 0x94, 0x30, "MENU 9 (11): red 0x94 (rival: 0x30)")]
    [InlineData(0x0505, 0x0000, 0x30, 0x94, "MENU 0 (5) is no dungeon door: 0x30 (rival: every MENU wall red)")]
    [InlineData(0x0202, 0x0000, 0x30, 0x35, "a plain wall: 0x30 (rival: the interior reader's gray)")]
    [InlineData(0x0102, 0x0000, 0x30, 0xF4, "a raised platform: 0x30 (rival: the interior reader's 0xF4)")]
    [InlineData(0x8025, 0x0000, 0x94, None, "the ITEM 15 flat (37): red 0x94 (rival: the interior reader's nothing)")]
    [InlineData(0x8024, 0x0100, 0x30, None, "another flat: the floor decides, the road 0x30 (rival: nothing)")]
    [InlineData(0x0000, 0x0100, 0x30, None, "the road, stored 0x0100 exactly: 0x30 (rival: the interior reader's nothing)")]
    [InlineData(0x0000, 0x0101, None, 0x30, "a FLOR word of 0x0101 is not the road: nothing (rival: by the high byte)")]
    [InlineData(0x0000, 0x0D00, 0xB4, None, "water: 0xB4 (rival: nothing)")]
    [InlineData(0x0000, 0x0E00, 0xB4, 0x94, "every chasm is water here: 0xB4 (rival: the interior reader's 0x94)")]
    [InlineData(0x0000, 0x0C00, 0xB4, 0xD4, "a dry chasm word: 0xB4 (rival: the interior reader's 0xD4)")]
    [InlineData(0x9105, 0x0100, 0x30, None, "a walk-through wall over the road: the floor, 0x30 (rival: the interior reader)")]
    [InlineData(0xB005, 0x0000, None, 0x4A, "a door: the floor decides, nothing (rival: the interior reader's 0x4A)")]
    [InlineData(0x0000, 0x0000, None, 0x30, "a plain floor: nothing (rival: drawn as ground)")]
    public void WildernessReader_DrawsEachRule_NotItsNearMiss(int map1, int floor, int expected, int rival,
        string rule)
    {
        var color = ToInt(ArenaAutomapColors.ColorAt(ArenaMapKind.Wilderness, (ushort)map1, (ushort)floor, Ids));

        Assert.Equal((rule, expected), (rule, color));
        Assert.NotEqual(rival, color);
    }

    /// <summary>
    ///     The wilderness reader reads no seen byte: an unseen wall is still drawn (rival: the interior reader's "s = 0 draws
    ///     nothing"), where the interior reader draws nothing at all for an unseen cell.
    /// </summary>
    [Fact]
    public void Seen_IsReadByTheInteriorReaderOnly()
    {
        Assert.Equal((byte)0x30, ArenaAutomapColors.ColorAt(ArenaMapKind.Wilderness, 0x0202, 0, Ids, seen: 0));
        Assert.Null(ArenaAutomapColors.ColorAt(ArenaMapKind.Interior, 0x0202, 0, Ids, seen: 0));
        Assert.Null(ArenaAutomapColors.ColorAt(ArenaMapKind.City, 0x0000, 0x0D00, Ids, seen: 0));
    }

    /// <summary>
    ///     The game's three intensities (seen 0x15, 0x0E, 0x07): gray 0x35 / 0x38 / 0x3C, and each band its color minus
    ///     0x15 - s, as the investigator's color table lists (0xF4 / 0xED / 0xE6, 0xD4 / 0xCD / 0xC6, 0xB4 / 0xAD / 0xA6, 0x94
    ///     / 0x8D / 0x86); the door and the transitions do not dim.
    /// </summary>
    [Theory]
    [InlineData(0x15, 0x35, 0xF4, 0xD4, 0xB4, 0x94)]
    [InlineData(0x0E, 0x38, 0xED, 0xCD, 0xAD, 0x8D)]
    [InlineData(0x07, 0x3C, 0xE6, 0xC6, 0xA6, 0x86)]
    public void Intensities_DimGrayAndBands(int seen, int gray, int platform, int dry, int wet, int lava)
    {
        var s = (byte)seen;
        Assert.Equal((byte)gray, ArenaAutomapColors.InteriorColor(0x0202, 0, s, Ids));
        Assert.Equal((byte)platform, ArenaAutomapColors.InteriorColor(0x0102, 0, s, Ids));
        Assert.Equal((byte)dry, ArenaAutomapColors.InteriorColor(0, 0x0C00, s, Ids));
        Assert.Equal((byte)wet, ArenaAutomapColors.InteriorColor(0, 0x0D00, s, Ids));
        Assert.Equal((byte)lava, ArenaAutomapColors.InteriorColor(0, 0x0E00, s, Ids));
        Assert.Equal((byte)0x4A, ArenaAutomapColors.InteriorColor(0xB005, 0, s, Ids));
        Assert.Equal((byte)0x95, ArenaAutomapColors.InteriorColor(0x0303, 0, s, Ids));
    }

    /// <summary>
    ///     The band's test is the code's signed compare (verifier C3), not "while it stays in its 64-color block" (the near
    ///     miss <see cref="BlockBand" />): the two agree on the four band colors at every seen value from 1 to 0x20, so on
    ///     every value the game produces, and part at seen 0x60, where band 0xF4 is 0x3F and drawn (signed 63 is at least
    ///     -64) while the block reading draws nothing. A band below its block's base as a signed byte is not drawn (0x05 at
    ///     seen 1 gives 0xF1, -15, below 0).
    /// </summary>
    [Fact]
    public void Band_IsTheCodesSignedCompare()
    {
        foreach (var color in BandColors)
        {
            for (var seen = 1; seen <= 0x20; seen++)
            {
                Assert.Equal(BlockBand(color, (byte)seen), ArenaAutomapColors.Band(color, (byte)seen));
            }
        }

        Assert.Equal((byte)0x3F, ArenaAutomapColors.Band(0xF4, 0x60));
        Assert.Null(BlockBand(0xF4, 0x60));
        Assert.Null(ArenaAutomapColors.Band(0x05, 0x01));
        Assert.Equal((byte)0xF4, ArenaAutomapColors.Band(0xF4, ArenaAutomapColors.FullySeen));
    }

    /// <summary>
    ///     The chasm test is the game's 16-bit compare of the word as held (stored + EMS frame) against 0x0C00 + frame
    ///     (verifier C4): a stored 0x2000 wraps below the threshold at frame 0xE000 and draws nothing, but is a chasm at
    ///     frame 0xD000 (0x94); "stored &gt;= 0x0C00" would call it a chasm at both. Every retail word is at most 0x0E00.
    /// </summary>
    [Fact]
    public void ChasmTest_FollowsTheEmsFrame()
    {
        Assert.Null(ArenaAutomapColors.InteriorColor(0, 0x2000, ArenaAutomapColors.FullySeen, Ids, 0xE000));
        Assert.Equal((byte)0x94, ArenaAutomapColors.InteriorColor(0, 0x2000, ArenaAutomapColors.FullySeen, Ids, 0xD000));
        Assert.Equal((byte)0x94, ArenaAutomapColors.InteriorColor(0, 0x1FFF, ArenaAutomapColors.FullySeen, Ids, 0xE000));
        Assert.Null(ArenaAutomapColors.WildernessColor(0, 0x2000, Ids, 0xE000));
        Assert.Equal((byte)0xB4, ArenaAutomapColors.WildernessColor(0, 0x2000, Ids, 0xD000));
    }

    /// <summary>
    ///     A wall's id is tested against <c>*LEVELDOWN</c> first, then <c>*LEVELUP</c>, then the menus (0000:3825): with both
    ///     transition ids 3, the wall is 0x97 (rival order: 0x95); with LEVELUP also a menu id, 0x95 (rival: 0x4A).
    /// </summary>
    [Fact]
    public void WallColor_TestsLevelDownThenLevelUpThenMenus()
    {
        var bothThree = ArenaAutomapIds.Create(3, 3, MenuTable, 37);
        Span<byte> menus = stackalloc byte[ArenaAutomapIds.MenuCount];
        menus.Fill(ArenaAutomapIds.Unset);
        menus[2] = 3;
        var upIsMenu = ArenaAutomapIds.Create(3, 4, menus, 37);

        Assert.Equal(ArenaAutomapColors.LevelDownColor, ArenaAutomapColors.WallColor(0x0303, 0x15, bothThree));
        Assert.Equal(ArenaAutomapColors.LevelUpColor, ArenaAutomapColors.WallColor(0x0303, 0x15, upIsMenu));
        Assert.Equal((byte)0x35, ArenaAutomapColors.WallColor(0x0303, 0x15, ArenaAutomapIds.None));
    }

    /// <summary>
    ///     The ids are the .INF's 0-based slots plus 1 (DGROUP:A86A starts at 1): TEST.INF's *LEVELUP texture, slot 2, is id
    ///     3, so the wall 0x0303 is 0x95 and 0x0202 (WALL.IMG, slot 1) gray; unset ids are 0xFF; ITEM 15 comes from the
    ///     ITEM table. Near miss: the slot itself as the id would color 0x0202, not 0x0303.
    /// </summary>
    [Fact]
    public void Ids_AreTheSlotsPlusOne()
    {
        var inf = ArenaInfFile.ParseText(
            "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*LEVELUP\r\nUP.IMG\r\n*MENU 1\r\nDOOR.IMG\r\n\r\n" +
            "@FLATS\r\nTREE.IMG\r\n*ITEM 15\r\nDOOR.IMG\r\n", "TEST.INF");
        var ids = ArenaAutomapIds.FromInf(ArenaInfVoxelTextures.FromInf(inf), ArenaFlatItems.FromInf(inf));

        Assert.Equal(((byte)3, (byte)0xFF, (byte)4, (byte)1),
            (ids.LevelUp, ids.LevelDown, ids.Menu[1], ids.EntranceFlat));
        Assert.Equal(ArenaAutomapIds.Unset, ids.Menu[0]);
        Assert.Equal(ArenaAutomapColors.LevelUpColor, ArenaAutomapColors.WallColor(0x0303, 0x15, ids));
        Assert.Equal((byte)0x35, ArenaAutomapColors.WallColor(0x0202, 0x15, ids));
        Assert.Equal(ArenaAutomapColors.DoorColor, ArenaAutomapColors.WallColor(0x0404, 0x15, ids));
        Assert.Equal(ArenaAutomapColors.WildernessMarked,
            ArenaAutomapColors.WildernessColor(0x8001, 0, ids));
        Assert.Equal(Enumerable.Repeat(ArenaAutomapIds.Unset, 16), ArenaAutomapIds.None.Menu.ToArray());
    }

    /// <summary>Outside the level both readers draw nothing: a negative column or row, or one at the width or depth.</summary>
    [Fact]
    public void OutsideTheLevel_NothingIsDrawn()
    {
        ushort[] floor = [0x0000, 0x0000];
        ushort[] map1 = [0x0202, 0x0202];
        var planes = new ArenaLevelPlanes(2, 1, floor, map1, []);

        Assert.Equal((byte)0x35, ArenaAutomapColors.ColorAt(planes, ArenaMapKind.Interior, 1, 0, Ids));
        Assert.Null(ArenaAutomapColors.ColorAt(planes, ArenaMapKind.Interior, -1, 0, Ids));
        Assert.Null(ArenaAutomapColors.ColorAt(planes, ArenaMapKind.Interior, 2, 0, Ids));
        Assert.Null(ArenaAutomapColors.ColorAt(planes, ArenaMapKind.Wilderness, 0, 1, Ids));
        Assert.Null(ArenaAutomapColors.ColorAt(planes, ArenaMapKind.Wilderness, 0, -1, Ids));
    }

    /// <summary>
    ///     The index plane is laid out as the game draws it, column 0 (east) on the right: a 3 x 2 level whose column 0 holds
    ///     a door and column 2 a wall puts 0x4A at image column 2 and gray at column 0, row 1's air 0xFF (near miss: the
    ///     unmirrored plane would put the door at image column 0). The census counts each value.
    /// </summary>
    [Fact]
    public void IndexPlane_PutsColumnZeroOnTheRight()
    {
        ushort[] map1 = [0xB005, 0x0000, 0x0202, 0x0000, 0x0000, 0x0000];
        byte[] expected = [0x35, 0xFF, 0x4A, 0xFF, 0xFF, 0xFF];
        var planes = new ArenaLevelPlanes(3, 2, new ushort[6], map1, []);

        var plane = ArenaAutomapColors.IndexPlane(planes, ArenaMapKind.Interior, Ids);

        Assert.Equal(expected, plane);
        var census = ArenaAutomapColors.Census(plane);
        Assert.Equal((1, 1, 4), (census[0x35], census[0x4A], census[ArenaAutomapColors.Undrawn]));
    }

    private static int ToInt(byte? color)
    {
        return color ?? None;
    }

    /// <summary>The near miss: the band drawn while it stays in its color's 64-color block (the investigator's wording).</summary>
    private static byte? BlockBand(byte color, byte seen)
    {
        var value = unchecked((byte)(color - (byte)(ArenaAutomapColors.FullySeen - seen)));
        return (value & 0xC0) == (color & 0xC0) ? value : null;
    }
}

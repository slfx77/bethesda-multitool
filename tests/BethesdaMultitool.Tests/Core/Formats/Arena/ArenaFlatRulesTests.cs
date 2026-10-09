using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The flat rules read from ACD.EXE (<see cref="ArenaFlatRules" />, <see cref="ArenaFlatItems" />) on hand-checkable
///     values, each against the near miss the RE receipts refuted where one exists. The expected values are restated from
///     TestOutput/arena-flats-re-20261009/REPORT.md and its verifier, not computed by the code under test.
/// </summary>
public sealed class ArenaFlatRulesTests
{
    private static readonly int[] OnlyItem32 = [32];

    /// <summary>
    ///     The size factor: F bit 2 is x4, F bit 6 is x2 on a static .IMG only (the .DFA path never reads it), both
    ///     together x8 on an .IMG and x4 on a .DFA.
    /// </summary>
    [Theory]
    [InlineData(0x00, false, 1)]
    [InlineData(0x04, false, 4)]
    [InlineData(0x40, false, 2)]
    [InlineData(0x40, true, 1)]
    [InlineData(0x44, false, 8)]
    [InlineData(0x44, true, 4)]
    [InlineData(0x05, true, 4)]
    public void Scale_IsX4ForBit2AndX2ForBit6OnStaticImagesOnly(int flags, bool animated, int expected)
    {
        Assert.Equal(expected, ArenaFlatRules.Scale(flags, animated));
    }

    /// <summary>
    ///     The game stores each modifier as one byte and sign-extends Y (0000:D18E movsx): Y:-50 stays -50, Y:200 reads
    ///     -56, Y:300 reads 44; F:300 reads 44; S:3 reads 3; an absent modifier reads 0.
    /// </summary>
    [Fact]
    public void Modifiers_AreStoredAsOneByteAndYIsSignExtended()
    {
        Assert.Equal(-50, ArenaFlatRules.YOffset(Flat(y: -50)));
        Assert.Equal(-56, ArenaFlatRules.YOffset(Flat(y: 200)));
        Assert.Equal(44, ArenaFlatRules.YOffset(Flat(y: 300)));
        Assert.Equal(44, ArenaFlatRules.Flags(Flat(f: 300)));
        Assert.Equal(3, ArenaFlatRules.LightByte(Flat(s: 3)));
        Assert.Equal(0, ArenaFlatRules.YOffset(Flat()));
        Assert.Equal(0, ArenaFlatRules.Flags(null));
    }

    /// <summary>A *CEILING of 32 or less reads as 100 (0000:EF7A..EFA5); 33 and the retail 110..225 are kept.</summary>
    [Theory]
    [InlineData(0, 100)]
    [InlineData(20, 100)]
    [InlineData(32, 100)]
    [InlineData(33, 33)]
    [InlineData(135, 135)]
    public void CeilingHeight_ReadsThirtyTwoOrLessAsOneHundred(int declared, int expected)
    {
        Assert.Equal(expected, ArenaFlatRules.CeilingHeight(declared));
    }

    /// <summary>
    ///     The anchor is the voxel centre (column x 128 + 64, row x 128 + 64), its native y -base + Y, less the ceiling with
    ///     F bit 5: voxel (2, 3) on a block of top 13 with Y:-50 is (320, -63, 448), and with F bit 5 under a 100 ceiling
    ///     (320, -163, 448). The corner reading (column x 128) and the transposed one would move X or Z.
    /// </summary>
    [Fact]
    public void NativeAnchor_IsTheVoxelCentreAtTheBaseLessY()
    {
        Assert.Equal((320, -63, 448), ArenaFlatRules.NativeAnchor(2, 3, 13, -50, 0, 100));
        Assert.Equal((320, -163, 448), ArenaFlatRules.NativeAnchor(2, 3, 13, -50, ArenaFlatRules.CeilingFlag, 100));
        Assert.Equal((64, 20, 64), ArenaFlatRules.NativeAnchor(0, 0, 0, 20, 0, 100));
    }

    /// <summary>
    ///     An exterior to the day schedule is a city, the wilderness, or a map level with a MAP2 chunk; the day swap of the
    ///     lamps runs in an exterior that is not the wilderness.
    /// </summary>
    [Theory]
    [InlineData(ArenaMapKind.Interior, false, false, false)]
    [InlineData(ArenaMapKind.Interior, true, true, true)]
    [InlineData(ArenaMapKind.City, false, true, true)]
    [InlineData(ArenaMapKind.Wilderness, false, true, false)]
    internal void Exterior_AndTheLampSwap(ArenaMapKind kind, bool map2Chunk, bool exterior, bool swaps)
    {
        Assert.Equal(exterior, ArenaFlatRules.IsExterior(kind, map2Chunk));
        Assert.Equal(swaps, ArenaFlatRules.SwapsLampsByDay(kind, map2Chunk));
    }

    /// <summary>
    ///     The animation frame reads the counter's LOW byte (0000:D1F5): with 3 frames, counter 256 shows frame 0 where the
    ///     word model (256 mod 3) would show 1, and 0x1FF with 7 frames shows 255 mod 7 = 3 where the word model shows 0.
    /// </summary>
    [Theory]
    [InlineData(0, 4, 0)]
    [InlineData(5, 4, 1)]
    [InlineData(256, 3, 0)]
    [InlineData(0x1FF, 7, 3)]
    [InlineData(257, 5, 1)]
    public void AnimationFrame_DividesTheCountersLowByte(int counter, int frames, int expected)
    {
        Assert.Equal(expected, ArenaFlatRules.AnimationFrame(counter, frames));
    }

    /// <summary>The kind letter is the first character after the first '.': 'D' a .DFA, 'C' a .CFA, anything else an .IMG.</summary>
    [Theory]
    [InlineData("BRAZIER.DFA", 'D')]
    [InlineData("brazier.dfa", 'D')]
    [InlineData("RAT.CFA", 'C')]
    [InlineData("NOAK2.IMG", 'I')]
    [InlineData("BATTLEMG", '\0')]
    public void KindLetter_IsTheFirstCharacterOfTheExtension(string name, char expected)
    {
        Assert.Equal(expected, ArenaSceneFlatSprites.KindLetter(name));
    }

    /// <summary>
    ///     The ITEM table from an .INF: <c>*ITEM 32</c> before RAT.DFA (flat 1) sets ITEM[32] = 1; every other id stays
    ///     0xFF. An entity is a low byte among ITEM[32..81], unset slots included: 1 is one, 0 is not, and 0xFF is one while
    ///     any of ITEM[32..81] is unset but not once all fifty are set to other values.
    /// </summary>
    [Fact]
    public void Items_FollowTheIncludingUnsetScanOfTheGame()
    {
        var inf = ArenaInfFile.ParseText("@FLATS\r\nPLAIN.IMG\r\n*ITEM 32\r\nRAT.DFA\r\n", "T.INF");

        var items = ArenaFlatItems.FromInf(inf);

        Assert.Equal(1, items.Entries[32]);
        Assert.Equal(95, items.Entries.ToArray().Count(static entry => entry == ArenaFlatItems.Unset));
        Assert.True(items.IsEntityByte(1));
        Assert.False(items.IsEntityByte(0));
        Assert.True(items.IsEntityByte(0xFF));
        var full = Enumerable.Repeat(ArenaFlatItems.Unset, ArenaFlatItems.TableSize).ToArray();
        for (var id = ArenaFlatRules.EntityItemFirst; id <= ArenaFlatRules.EntityItemLast; id++)
        {
            full[id] = 7;
        }

        Assert.False(ArenaFlatItems.FromEntries(full).IsEntityByte(0xFF));
        Assert.True(ArenaFlatItems.FromEntries(full).IsEntityByte(7));
        Assert.Equal(OnlyItem32, items.IdsOf(1, ArenaFlatRules.EntityItemFirst, ArenaFlatRules.EntityItemLast));
    }

    /// <summary>
    ///     The declarations of a 3 x 2 level: a MAP1 flat, an entity (ITEM[32] = 1), a 0x0200 word (an entity hook), a
    ///     FLOR flat n = 3 on a raised platform (flat n - 1 = 2, on the block's top, 0 + 13), a FLOR flat n = 2 off a block
    ///     (flat n itself, at 0; its n - 1 = 1 IS ITEM[32], so the investigator's n - 1 reading would have made it an
    ///     entity), and a FLOR flat n = 1 off a block (deleted, n = ITEM[32]; its n - 1 = 0 is no item, so the n - 1 reading
    ///     would have drawn it).
    /// </summary>
    [Fact]
    public void Declarations_ReadMap1AndFlorAsTheGameDoes()
    {
        var inf = ArenaInfFile.ParseText("@FLATS\r\nPLAIN.IMG\r\n*ITEM 32\r\nRAT.DFA\r\nTHIRD.IMG\r\n", "T.INF");
        var items = ArenaFlatItems.FromInf(inf);
        var textures = ArenaInfVoxelTextures.FromInf(inf);
        // Row 0: MAP1 flat 2, MAP1 entity (flat 1), MAP1 hook. Row 1: platform 0x0801 with FLOR n = 3, FLOR n = 2 off a
        // block, FLOR n = 1 off a block (n = ITEM[32] = 1: deleted).
        ushort[] map1 = [0x8002, 0x8001, 0x8202, 0x0801, 0x0000, 0x0000];
        ushort[] floor = [0x0000, 0x0000, 0x0000, 0x0003, 0x0002, 0x0001];
        var planes = new ArenaLevelPlanes(3, 2, floor, map1, []);

        var declarations = ArenaFlatRules.Declarations(planes, items, ArenaMapKind.Interior, false, textures);

        Assert.Equal(6, declarations.Count);
        Assert.Equal((ArenaFlatSource.Map1, 0, 0, 2, ArenaFlatRole.Flat), Key(declarations[0]));
        Assert.Equal((ArenaFlatSource.Map1, 1, 0, 1, ArenaFlatRole.Entity), Key(declarations[1]));
        Assert.Equal((ArenaFlatSource.Map1, 2, 0, 2, ArenaFlatRole.EntityHook), Key(declarations[2]));
        Assert.Equal((ArenaFlatSource.Floor, 0, 1, 2, ArenaFlatRole.Flat), Key(declarations[3]));
        Assert.True(declarations[3].OnBlock);
        Assert.Equal(13, declarations[3].BaseHeight);
        Assert.Equal((ArenaFlatSource.Floor, 1, 1, 2, ArenaFlatRole.Flat), Key(declarations[4]));
        Assert.Equal(0, declarations[4].BaseHeight);
        Assert.Equal((ArenaFlatSource.Floor, 2, 1, 1, ArenaFlatRole.FloorDeleted), Key(declarations[5]));
    }

    /// <summary>
    ///     A FLOR flat on a solid wall (low byte equal to high byte) stands on the *CEILING height, and a night lamp 0x801D
    ///     is drawn as flat 30 in a city, but neither in an interior nor in the wilderness.
    /// </summary>
    [Fact]
    public void Declarations_StandOnAWallsCeilingAndSwapLampsInACity()
    {
        var inf = ArenaInfFile.ParseText("@FLOORS\r\n*CEILING 135\r\nFLOOR.IMG\r\n@FLATS\r\nA.IMG\r\n", "T.INF");
        var textures = ArenaInfVoxelTextures.FromInf(inf);
        ushort[] map1 = [0x0303, ArenaFlatRules.NightLampWord];
        ushort[] floor = [0x0001, 0x0000];
        var planes = new ArenaLevelPlanes(2, 1, floor, map1, []);

        var city = ArenaFlatRules.Declarations(planes, ArenaFlatItems.Empty, ArenaMapKind.City, false, textures);
        var interior = ArenaFlatRules.Declarations(planes, ArenaFlatItems.Empty, ArenaMapKind.Interior, false, textures);
        var wilderness =
            ArenaFlatRules.Declarations(planes, ArenaFlatItems.Empty, ArenaMapKind.Wilderness, false, textures);

        Assert.Equal(135, interior[0].BaseHeight);
        Assert.Equal(30, city[1].FlatIndex);
        Assert.True(city[1].LampSwapped);
        Assert.Equal(29, interior[1].FlatIndex);
        Assert.False(interior[1].LampSwapped);
        Assert.Equal(29, wilderness[1].FlatIndex);
    }

    private static (ArenaFlatSource, int, int, int, ArenaFlatRole) Key(ArenaFlatDeclaration declaration)
    {
        return (declaration.Source, declaration.Column, declaration.Row, declaration.FlatIndex, declaration.Role);
    }

    private static ArenaInfFlat Flat(int? f = null, int? s = null, int? y = null)
    {
        return new ArenaInfFlat { TextureName = "A.IMG", Properties = f, LightIntensity = s, YOffset = y };
    }
}

using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Ground = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneGroundFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The collision-depth census (<see cref="BosLevelSceneGroundDepthCensus" />; assets preview rework, design v2
///     sections 8.1 and 11.1, package B0a) on synthetic data: hand-built world and ground documents composed by the level's
///     own composition (<see cref="BosLevelSceneComposition" />), the reader's synthetic level with ground
///     (<see cref="BosLevelSceneGroundFixture" />), and the bin, percentile and rule arithmetic alone. Every expected value
///     is worked out by hand in the comments, on geometry chosen so that every height is exact in binary, never read back
///     from the code under test; each rule is checked against the rival reading it rules out.
/// </summary>
public sealed class BosLevelSceneGroundDepthCensusTests
{
    private const BosLevelSceneGroundClass Walkable = BosLevelSceneGroundClass.Walkable;

    private const BosLevelSceneGroundClass Obstruction = BosLevelSceneGroundClass.Obstruction;

    private const BosLevelSceneGroundClass FloorSearchSkip = BosLevelSceneGroundClass.FloorSearchSkip;

    /// <summary>
    ///     ⚑ Section 11.1's document: five terraces at z = 0, each one sample cell (local 0 to 4, center (2, 2)) placed by a
    ///     unit-frame record at (6, 6), (38, 6), (70, 6), (102, 6) and (134, 6), so centered at (8, 8), (40, 8), (72, 8),
    ///     (104, 8) and (136, 8); floor triangles under the first four at 0 (with a roof at 3 over it), 0.3f, -0.7f and 3,
    ///     nothing under the fifth; classes walkable, obstruction, walkable, floor-search skip, walkable. So d = 0 (bin
    ///     [-2^-10,2^-10]), 0.3f (bin (2^-10,0.5)), -0.7f (bin (-2,-0.5]), 3 (bin [2,8)) and none. C = 2 / 4 and S = 1 / 4
    ///     of the four measured; the 99th percentile by nearest rank of |d| below 0.5 is 0.3f (rank ceil(1.98) = 2 of 2) and
    ///     below 2 is 0.7f (rank ceil(2.97) = 3 of 3); P2, with p = min(2, 1) = 1.
    ///     ⛔ Control: a census that took the HIGHEST surface would give the first terrace the roof (d = 3): two rectangles in
    ///     [2,8) and none in the coplanar bin.
    /// </summary>
    [Fact]
    public void Measure_TakesTheNearestSurface_AndCountsEachClassInItsBin()
    {
        Part[] surfaces =
        [
            Floor("floor:0", 8, 8, 0), Floor("roof:3", 8, 8, 3), Floor("floor:0.3", 40, 8, 0.3f),
            Floor("floor:-0.7", 72, 8, -0.7f), Floor("floor:3", 104, 8, 3)
        ];
        Part[] records =
        [
            Placed(0, GroundRecord(6, 6, 0), Unit(Walkable)), Placed(1, GroundRecord(38, 6, 0), Unit(Obstruction)),
            Placed(2, GroundRecord(70, 6, 0), Unit(Walkable)), Placed(3, GroundRecord(102, 6, 0), Unit(FloorSearchSkip)),
            Placed(4, GroundRecord(134, 6, 0), Unit(Walkable))
        ];
        var document = Compose(surfaces, records);

        var measurement = BosLevelSceneGroundDepthCensus.Measure(document, TestContext.Current.CancellationToken);

        Assert.Equal(NodeIndex(document, BosLevelSceneGround.RootNodeName), measurement.Root);
        Assert.Equal(["ground:0", "ground:1", "ground:2", "ground:3", "ground:4"],
            measurement.Samples.Select(sample => document.Nodes[sample.Node].Name));
        Assert.Equal([Walkable, Obstruction, Walkable, FloorSearchSkip, Walkable],
            measurement.Samples.Select(static sample => sample.Class));
        Assert.Equal([(8d, 8d, 0d), (40d, 8d, 0d), (72d, 8d, 0d), (104d, 8d, 0d), (136d, 8d, 0d)],
            measurement.Samples.Select(static sample => (sample.X, sample.Y, sample.Z)));
        Assert.Equal([0d, (double)0.3f, (double)-0.7f, 3d, null],
            measurement.Samples.Select(static sample => sample.Depth));
        Assert.Equal("floor:0", document.Nodes[Assert.NotNull(measurement.Samples[0].SurfaceNode)].Name);
        Assert.Equal((5L, 0L), (measurement.SurfaceTriangles, measurement.VerticalTriangles));

        var summary = BosLevelSceneGroundDepthCensus.Summarize(measurement.Samples);

        Assert.Equal((5L, 4L, 1L), (summary.Rectangles, summary.Measured, summary.None));
        Assert.Equal([0L, 0L, 1L, 0L, 1L, 1L, 0L, 1L, 0L, 1L], summary.Totals);
        Assert.Equal([0L, 0L, 1L, 0L, 1L, 0L, 0L, 0L, 0L, 1L], summary.ByClass[(int)Walkable]);
        Assert.Equal([0L, 0L, 0L, 0L, 0L, 1L, 0L, 0L, 0L, 0L], summary.ByClass[(int)Obstruction]);
        Assert.Equal([0L, 0L, 0L, 0L, 0L, 0L, 0L, 1L, 0L, 0L], summary.ByClass[(int)FloorSearchSkip]);
        Assert.Equal((double)0.3f, summary.PercentileBelowHalf);
        Assert.Equal((double)0.7f, summary.PercentileBelowTwo);
        Assert.Equal(0.5, summary.CoplanarShare);
        Assert.Equal(0.25, summary.SpreadShare);
        Assert.Equal(BosLevelSceneGroundDepthRule.Spread, summary.Rule);
        Assert.Equal(1d, summary.Offset);
    }

    /// <summary>
    ///     ⚑ The record's frame, a tie listed either way round and the range. Record 0 is a quarter turn (cosine 0, sine
    ///     32767, flag bit 0 clear) at (300, 100), base 10: its frame A = [[0, -1], [1, 0]] is not its own transpose, and
    ///     maps local (u, v, h) to (300 - v, 100 + u, 10 + h), so its four obstruction quads (local centers (34, 4, 2),
    ///     (44, 2, 5), (58, 2, 0) and (68, 2, 3)) center at (296, 134, 12), (298, 144, 15), (298, 158, 10) and
    ///     (298, 168, 13). The first stands between floors at 11 and 13, equally near and listed lower first; the fourth
    ///     between floors at 14 and 12, listed higher first: the higher both times, d = +1. The second has a floor at 79,
    ///     exactly 64 above (inside the range, bin [8,64]) and placed by a quarter turn of its own node
    ///     (<see cref="Turned" />), one at -49.5 (64.5 below, outside) and a vertical wall through its center (no XY area:
    ///     counted, never searched). The third has floors only 64.5 above and 65 below: none. Record 1, unit frame at
    ///     (1500, 1000), centers at (1502, 1002, 0) under one large triangle (900, 900, 0), (2948, 900, 2),
    ///     (900, 2948, 0), the plane z = (x - 900) / 1024, so d = 602 / 1024 = 0.587890625; that triangle covers 33 x 33
    ///     grid cells, more than the two cells holding terraces, so it walks the occupied cells, while every floor walks its
    ///     few covered cells. C = 0 and S = 3 / 4 of the four measured; nothing below 0.5; the 99th percentile of |d| below
    ///     2 is 1 (rank 3 of 3); P2 with p = min(2, 1) = 1.
    ///     ⛔ Controls: a census that applied the frames transposed (x M11 + y M12 + z M13 + M41 for x) would center the
    ///     quads at (304, 66), (302, 56), (302, 42) and (302, 32), where no surface lies, and move the 79 floor to around
    ///     (298, 104), off the second; without the frame (origin added only) they would center at (334, 104), (344, 102),
    ///     (358, 102) and (368, 102); keeping the first of two equally near surfaces reads the first quad at d = -1,
    ///     keeping the last reads the fourth at d = -1, and keeping the lower reads both at d = -1 (bin (-2,-0.5]); without
    ///     the 64-unit cut the third would measure 64.5.
    /// </summary>
    [Fact]
    public void Measure_PlacesCentersByTheRecordFrame_TakesTheHigherOfATieInEitherOrder_AndKeepsTheRange()
    {
        var quarterTurn = GroundRecord(300, 100, 10, cosine: 0, sine: 32767);
        Part[] records =
        [
            Placed(0, quarterTurn, PatchMesh("patch:frame",
            [
                new Rectangle(Obstruction, 32, 0, 36, 8, 2), new Rectangle(Obstruction, 40, 0, 48, 4, 5),
                new Rectangle(Obstruction, 56, 0, 60, 4, 0), new Rectangle(Obstruction, 66, 0, 70, 4, 3)
            ])),
            Placed(1, GroundRecord(1500, 1000, 0), Unit(Walkable))
        ];
        Part[] surfaces =
        [
            Floor("floor:11", 296, 134, 11), Floor("floor:13", 296, 134, 13), Turned("floor:79", 298, 144, 79),
            Floor("floor:-49.5", 298, 144, -49.5f), Raw("wall", Corner(290, 144, 0), Corner(306, 144, 0),
                Corner(298, 144, 30)),
            Floor("floor:74.5", 298, 158, 74.5f), Floor("floor:-55", 298, 158, -55), Floor("floor:14", 298, 168, 14),
            Floor("floor:12", 298, 168, 12),
            Raw("slope", Corner(900, 900, 0), Corner(2948, 900, 2), Corner(900, 2948, 0))
        ];
        var document = Compose(surfaces, records);

        var measurement = BosLevelSceneGroundDepthCensus.Measure(document, TestContext.Current.CancellationToken);

        Assert.Equal([(296d, 134d, 12d), (298d, 144d, 15d), (298d, 158d, 10d), (298d, 168d, 13d), (1502d, 1002d, 0d)],
            measurement.Samples.Select(static sample => (sample.X, sample.Y, sample.Z)));
        Assert.Equal([1d, 64d, null, 1d, 0.587890625], measurement.Samples.Select(static sample => sample.Depth));
        Assert.Equal(["floor:13", "floor:79", null, "floor:14", "slope"], measurement.Samples.Select(sample =>
            sample.SurfaceNode is { } node ? document.Nodes[node].Name : null));
        Assert.Equal((9L, 1L), (measurement.SurfaceTriangles, measurement.VerticalTriangles));

        var summary = BosLevelSceneGroundDepthCensus.Summarize(measurement.Samples);

        Assert.Equal([0L, 0L, 0L, 0L, 0L, 0L, 3L, 0L, 1L, 1L], summary.Totals);
        Assert.Equal([0L, 0L, 0L, 0L, 0L, 0L, 1L, 0L, 0L, 0L], summary.ByClass[(int)Walkable]);
        Assert.Equal([0L, 0L, 0L, 0L, 0L, 0L, 2L, 0L, 1L, 1L], summary.ByClass[(int)Obstruction]);
        Assert.Null(summary.PercentileBelowHalf);
        Assert.Equal(1d, summary.PercentileBelowTwo);
        Assert.Equal(0d, summary.CoplanarShare);
        Assert.Equal(0.75, summary.SpreadShare);
        Assert.Equal(BosLevelSceneGroundDepthRule.Spread, summary.Rule);
        Assert.Equal(1d, summary.Offset);
    }

    /// <summary>
    ///     ⚑ On the reader's own synthetic level with ground (<see cref="BosLevelSceneGroundFixture" />): the nine drawn
    ///     rectangles of records 0, 1 and 2 (record 0 maps local (u, v, h) to (100 + u, 40 + v, 5 + h), record 1 the same,
    ///     record 2 mirrored to (200 + u, 60 - v, h)), in node, class and quad order, centered as the builder's quads put
    ///     them: the terraced patch's rectangles centered at local (2, 4, 0), (6, 4, 8), (10, 6, 16) walkable and
    ///     (10, 2, 16) obstruction, the flat patch's at (2, 2, 20). No world element, water or object lies over the ground
    ///     (the elements span x -66 to 26, the water y 200.4 to 320.4), so all nine have none and the rule has no share.
    ///     ⛔ Control: a census that counted the collision layer's own terraces as surfaces would measure record 1's
    ///     rectangle (102, 42, 25) 20 above record 0's height-5 terrace under it (d = -20).
    /// </summary>
    [Fact]
    public void Measure_OnTheReadersGroundFixture_PlacesEveryDrawnRectangle_AndMeasuresNoTerraceAgainstAnother()
    {
        var document = Read(Ground.Files()).Document;

        var measurement = BosLevelSceneGroundDepthCensus.Measure(document, TestContext.Current.CancellationToken);

        Assert.Equal(NodeIndex(document, BosLevelSceneGround.RootNodeName), measurement.Root);
        Assert.Equal(
        [
            ("ground:0", Walkable, 102d, 44d, 5d), ("ground:0", Walkable, 106d, 44d, 13d),
            ("ground:0", Walkable, 110d, 46d, 21d), ("ground:0", Obstruction, 110d, 42d, 21d),
            ("ground:1", Walkable, 102d, 42d, 25d), ("ground:2", Walkable, 202d, 56d, 0d),
            ("ground:2", Walkable, 206d, 56d, 8d), ("ground:2", Walkable, 210d, 54d, 16d),
            ("ground:2", Obstruction, 210d, 58d, 16d)
        ], measurement.Samples.Select(sample =>
            (document.Nodes[sample.Node].Name, sample.Class, sample.X, sample.Y, sample.Z)));
        Assert.All(measurement.Samples, static sample => Assert.Null(sample.Depth));

        var summary = BosLevelSceneGroundDepthCensus.Summarize(measurement.Samples);

        Assert.Equal([0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 9L], summary.Totals);
        Assert.Equal(7L, summary.ByClass[(int)Walkable][BosLevelSceneGroundDepthCensus.NoneBin]);
        Assert.Equal(2L, summary.ByClass[(int)Obstruction][BosLevelSceneGroundDepthCensus.NoneBin]);
        Assert.Null(summary.CoplanarShare);
        Assert.Null(summary.Rule);
        Assert.Null(summary.Offset);
    }

    /// <summary>
    ///     ⚑ A level without a drawn ground record has no collision root: nothing to measure, the surfaces still counted.
    /// </summary>
    [Fact]
    public void Measure_ADocumentWithoutACollisionRoot_MeasuresNoRectangle()
    {
        var document = Compose([Floor("floor:0", 8, 8, 0)], []);

        var measurement = BosLevelSceneGroundDepthCensus.Measure(document, TestContext.Current.CancellationToken);

        Assert.Null(measurement.Root);
        Assert.Empty(measurement.Samples);
        Assert.Equal(1L, measurement.SurfaceTriangles);
    }

    /// <summary>
    ///     ⚑ The census measures along +Z, the BoS level document's declared up, and needs exactly one collision root
    ///     whose primitives are the ground builder's quads of a known class.
    ///     ⛔ Each refused document differs from a measurable one in that one respect.
    /// </summary>
    [Fact]
    public void Measure_RefusesAnotherUpAxis_TwoCollisionRoots_AndPrimitivesThatAreNotTheGroundBuildersQuads()
    {
        var token = TestContext.Current.CancellationToken;
        var basis = BosLevelSceneUnits.Basis;
        var quad = Unit(Walkable);
        var renamed = new SceneMesh("floor",
            [new ScenePrimitive("floor", quad.Primitives[0].Vertices, quad.Primitives[0].Indices)]);
        var yUp = new SceneSourceBasis(Vector3.UnitY, Vector3.UnitZ, SceneHandedness.RightHanded);
        SceneNode[] collision =
        [
            new(BosLevelSceneGround.RootNodeName, Matrix4x4.Identity, [1]),
            new(BosLevelSceneGround.RecordName(0), Matrix4x4.Identity, meshIndex: 0)
        ];

        Assert.Single(BosLevelSceneGroundDepthCensus.Measure(Plain(collision, [quad], basis), token).Samples);
        Assert.Throws<NotSupportedException>(() =>
            BosLevelSceneGroundDepthCensus.Measure(Plain(collision, [quad], yUp), token));
        Assert.Throws<NotSupportedException>(() =>
            BosLevelSceneGroundDepthCensus.Measure(Plain(collision, [quad], null), token));
        Assert.Throws<InvalidDataException>(() => BosLevelSceneGroundDepthCensus.Measure(Plain(
        [
            new SceneNode("level", Matrix4x4.Identity, [1, 2]),
            new SceneNode(BosLevelSceneGround.RootNodeName, Matrix4x4.Identity),
            new SceneNode(BosLevelSceneGround.RootNodeName, Matrix4x4.Identity)
        ], [], basis), token));
        Assert.Throws<InvalidDataException>(() =>
            BosLevelSceneGroundDepthCensus.Measure(Plain(collision, [renamed], basis), token));
        Assert.Throws<InvalidDataException>(() => BosLevelSceneGroundDepthCensus.Measure(Plain(collision,
        [
            new SceneMesh("triangle", [new ScenePrimitive(BosLevelSceneGround.WalkableMaterialName,
                [Corner(0, 0, 0), Corner(4, 0, 0), Corner(0, 4, 0)], [0, 1, 2])])
        ], basis), token));
    }

    /// <summary>
    ///     ⚑ Each depth lands in the interval section 8.1 states, its bounds included or excluded as written:
    ///     (-inf,-8] (-8,-2] (-2,-0.5] (-0.5,-2^-10) [-2^-10,2^-10] (2^-10,0.5) [0.5,2) [2,8) [8,64].
    /// </summary>
    /// <param name="depth">The depth.</param>
    /// <param name="bin">Its bin.</param>
    [Theory]
    [InlineData(-64.0, 0)]
    [InlineData(-8.0, 0)]
    [InlineData(-7.75, 1)]
    [InlineData(-2.0, 1)]
    [InlineData(-1.75, 2)]
    [InlineData(-0.5, 2)]
    [InlineData(-0.25, 3)]
    [InlineData(-0.001, 3)]
    [InlineData(-0.0009765625, 4)]
    [InlineData(0.0, 4)]
    [InlineData(0.0009765625, 4)]
    [InlineData(0.001, 5)]
    [InlineData(0.25, 5)]
    [InlineData(0.5, 6)]
    [InlineData(1.75, 6)]
    [InlineData(2.0, 7)]
    [InlineData(7.75, 7)]
    [InlineData(8.0, 8)]
    [InlineData(64.0, 8)]
    public void Bin_PutsEachDepthInItsInterval(double depth, int bin)
    {
        Assert.Equal(bin, BosLevelSceneGroundDepthCensus.Bin(depth));
    }

    /// <summary>
    ///     ⚑ No depth is the tenth bin, none; a depth beyond the 64-unit range or not finite is refused; the labels follow
    ///     the bins.
    /// </summary>
    [Fact]
    public void Bin_PutsNoDepthInNone_AndRefusesADepthOutsideTheRange()
    {
        Assert.Equal(9, BosLevelSceneGroundDepthCensus.Bin(null));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosLevelSceneGroundDepthCensus.Bin(64.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosLevelSceneGroundDepthCensus.Bin(-64.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosLevelSceneGroundDepthCensus.Bin(double.NaN));
        Assert.Equal(["(-inf,-8]", "(-8,-2]", "(-2,-0.5]", "(-0.5,-2^-10)", "[-2^-10,2^-10]", "(2^-10,0.5)",
                "[0.5,2)", "[2,8)", "[8,64]", "none"],
            Enumerable.Range(0, BosLevelSceneGroundDepthCensus.BinCount)
                .Select(BosLevelSceneGroundDepthCensus.BinLabel));
    }

    /// <summary>
    ///     ⚑ The 99th percentile by nearest rank is the value of rank ceil(0.99 n): 198 of the values 1 to 200 (rank 198),
    ///     99 of 1 to 100 (rank 99), the only value of one, none of none.
    ///     ⛔ Controls: the maximum would be 200 and linear interpolation between ranks (a spreadsheet's PERCENTILE.INC)
    ///     198.01.
    /// </summary>
    [Fact]
    public void NearestRank_IsTheValueOfRankCeil99NOver100()
    {
        Assert.Equal(198d, BosLevelSceneGroundDepthCensus.NearestRank(
            Enumerable.Range(1, 200).Select(static value => (double)value).ToList(), 99));
        Assert.Equal(99d, BosLevelSceneGroundDepthCensus.NearestRank(
            Enumerable.Range(1, 100).Select(static value => (double)value).ToList(), 99));
        Assert.Equal(0.25, BosLevelSceneGroundDepthCensus.NearestRank([0.25], 99));
        Assert.Null(BosLevelSceneGroundDepthCensus.NearestRank([], 99));
    }

    /// <summary>
    ///     ⚑ The smallest power of two at least a value, exact: 0.3 gives 0.5, 0.7 gives 1, a power of two gives itself.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="power">Its power of two.</param>
    [Theory]
    [InlineData(0.3, 0.5)]
    [InlineData(0.5, 0.5)]
    [InlineData(0.7, 1.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(1.9, 2.0)]
    [InlineData(3.0, 4.0)]
    [InlineData(0.0009765625, 0.0009765625)]
    [InlineData(0.001, 0.001953125)]
    [InlineData(64.0, 64.0)]
    public void SmallestPowerOfTwoAtLeast_IsExact(double value, double power)
    {
        Assert.Equal(power, BosLevelSceneGroundDepthCensus.SmallestPowerOfTwoAtLeast(value));
    }

    /// <summary>⚑ Zero, a negative value and a value that is not finite have no smallest power of two.</summary>
    [Fact]
    public void SmallestPowerOfTwoAtLeast_RefusesAValueThatIsNotPositiveAndFinite()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BosLevelSceneGroundDepthCensus.SmallestPowerOfTwoAtLeast(0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BosLevelSceneGroundDepthCensus.SmallestPowerOfTwoAtLeast(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BosLevelSceneGroundDepthCensus.SmallestPowerOfTwoAtLeast(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BosLevelSceneGroundDepthCensus.SmallestPowerOfTwoAtLeast(double.PositiveInfinity));
    }

    /// <summary>
    ///     ⚑ Rule P1 at both of its bounds. 97 rectangles at d = 0.01 and one at 0.2 (|d| below 0.5), two at -0.6 (spread)
    ///     and two with none give C = 98 / 100 = 0.98 and S = 2 / 100 = 0.02, the ceiling included: P1. The 99th
    ///     percentile of |d| below 0.5 is rank ceil(97.02) = 98 of 98, 0.2, so p = max(1/8, 0.25) = 0.25; below 2 it is
    ///     rank 99 of 100, 0.6. Nine at 0.01 and one at 3 give C = 9 / 10 = 0.9 exactly, the floor included, and S = 0:
    ///     P1 again, the 99th percentile below 0.5 rank 9 of 9, 0.01, so p = max(1/8, 2^-6) = 1/8.
    ///     ⛔ Controls: over every measured |d| rather than those below 0.5, P1's percentile would be 0.6 and p = 1; a rule
    ///     that needed C above 0.9 would give the second P2, with p = min(2, 2^-6) = 0.015625.
    /// </summary>
    [Fact]
    public void Summarize_ChoosesP1_WhenAtLeast90PercentAreCoplanarAndAtMost2PercentSpread()
    {
        var summary = BosLevelSceneGroundDepthCensus.Summarize(
            Depths([.. Enumerable.Repeat<double?>(0.01, 97), 0.2, -0.6, -0.6, null, null]));
        var exactlyNinety = BosLevelSceneGroundDepthCensus.Summarize(
            Depths([.. Enumerable.Repeat<double?>(0.01, 9), 3]));

        Assert.Equal((102L, 100L, 2L), (summary.Rectangles, summary.Measured, summary.None));
        Assert.Equal([0L, 0L, 2L, 0L, 0L, 98L, 0L, 0L, 0L, 2L], summary.Totals);
        Assert.Equal(0.98, summary.CoplanarShare);
        Assert.Equal(0.02, summary.SpreadShare);
        Assert.Equal(0.2, summary.PercentileBelowHalf);
        Assert.Equal(0.6, summary.PercentileBelowTwo);
        Assert.Equal(BosLevelSceneGroundDepthRule.Coplanar, summary.Rule);
        Assert.Equal(0.25, summary.Offset);
        Assert.Equal(0.9, exactlyNinety.CoplanarShare);
        Assert.Equal(0d, exactlyNinety.SpreadShare);
        Assert.Equal(0.01, exactlyNinety.PercentileBelowHalf);
        Assert.Equal(BosLevelSceneGroundDepthRule.Coplanar, exactlyNinety.Rule);
        Assert.Equal(0.125, exactlyNinety.Offset);
    }

    /// <summary>
    ///     ⚑ Rule P1's floor and rule P2's edges: 50 at d = 0 and 50 at 0.01 both give P1 at p = 1/8 (the floor bounds
    ///     2^-6 = 0.015625 too); 97 at 0.01 and three at 0.6 give S = 0.03, past the ceiling, so P2 with p = min(2, 1) = 1;
    ///     ten at 1.9 give p = min(2, 2) = 2; four at 3 give P2 with nothing below 2 and no p; three with none give no
    ///     rule.
    /// </summary>
    [Fact]
    public void Summarize_AppliesTheRulesBoundsAndEdges()
    {
        var exact = BosLevelSceneGroundDepthCensus.Summarize(Depths([.. Enumerable.Repeat<double?>(0, 50)]));
        var near = BosLevelSceneGroundDepthCensus.Summarize(Depths([.. Enumerable.Repeat<double?>(0.01, 50)]));
        var spread = BosLevelSceneGroundDepthCensus.Summarize(
            Depths([.. Enumerable.Repeat<double?>(0.01, 97), 0.6, 0.6, 0.6]));
        var wide = BosLevelSceneGroundDepthCensus.Summarize(Depths([.. Enumerable.Repeat<double?>(1.9, 10)]));
        var far = BosLevelSceneGroundDepthCensus.Summarize(Depths([3, 3, 3, 3]));
        var none = BosLevelSceneGroundDepthCensus.Summarize(Depths([null, null, null]));

        Assert.Equal(BosLevelSceneGroundDepthRule.Coplanar, exact.Rule);
        Assert.Equal(0.125, exact.Offset);
        Assert.Equal(0d, exact.PercentileBelowHalf);
        Assert.Equal(BosLevelSceneGroundDepthRule.Coplanar, near.Rule);
        Assert.Equal(0.125, near.Offset);
        Assert.Equal(0.03, spread.SpreadShare);
        Assert.Equal(BosLevelSceneGroundDepthRule.Spread, spread.Rule);
        Assert.Equal(1d, spread.Offset);
        Assert.Equal(BosLevelSceneGroundDepthRule.Spread, wide.Rule);
        Assert.Equal(2d, wide.Offset);
        Assert.Equal(BosLevelSceneGroundDepthRule.Spread, far.Rule);
        Assert.Null(far.Offset);
        Assert.Null(far.PercentileBelowTwo);
        Assert.Null(none.Rule);
        Assert.Null(none.Offset);
        Assert.Null(none.SpreadShare);
        Assert.Equal(3L, none.None);
    }

    /// <summary>
    ///     A floor triangle with node-local corners (-8, -8), (8, -8) and (0, 8) at height 0, moved to (x, y, z): it holds
    ///     (x, y) strictly inside (at that y it spans x - 4 to x + 4).
    /// </summary>
    private static Part Floor(string name, float x, float y, float z)
    {
        return Raw(name, Corner(-8, -8, 0), Corner(8, -8, 0), Corner(0, 8, 0)) with
        {
            Transform = Matrix4x4.CreateTranslation(x, y, z)
        };
    }

    /// <summary>
    ///     A floor triangle off its node's origin, placed by a quarter turn: node-local corners (12, -8), (28, -8) and
    ///     (20, 8) at height 0 under the matrix with M11 = 0, M12 = 1, M21 = -1, M22 = 0 and the translation
    ///     (x, y - 20, z), which maps local (u, v, h) to (x - v, y - 20 + u, z + h): world corners (x + 8, y - 8),
    ///     (x + 8, y + 8) and (x - 8, y), holding (x, y) strictly inside (at that y it spans x - 8 to x + 8). Applied
    ///     transposed, the matrix would put local (20, 0) at (x, y - 40) instead.
    /// </summary>
    private static Part Turned(string name, float x, float y, float z)
    {
        return Raw(name, Corner(12, -8, 0), Corner(28, -8, 0), Corner(20, 8, 0)) with
        {
            Transform = new Matrix4x4(0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1, 0, x, y - 20, z, 1)
        };
    }

    /// <summary>One triangle at identity, its corners as given.</summary>
    private static Part Raw(string name, SceneVertex a, SceneVertex b, SceneVertex c)
    {
        return new Part(name, Matrix4x4.Identity, new SceneMesh(name, [new ScenePrimitive(name, [a, b, c], [0, 1, 2])]));
    }

    /// <summary>A record's node: <c>ground:&lt;index&gt;</c> placing a patch mesh by the record's frame.</summary>
    private static Part Placed(int index, BosGroundRecord record, SceneMesh mesh)
    {
        return new Part(BosLevelSceneGround.RecordName(index), BosLevelSceneGround.RecordMatrix(record), mesh);
    }

    /// <summary>A one-cell patch mesh of the given class: local 0 to 4 on both axes at height 0, centered at (2, 2).</summary>
    private static SceneMesh Unit(BosLevelSceneGroundClass sampleClass)
    {
        return PatchMesh("patch:" + sampleClass, [new Rectangle(sampleClass, 0, 0, 4, 4, 0)]);
    }

    /// <summary>
    ///     A patch mesh as the ground builder writes one: a primitive per class present, in class order, named by
    ///     <see cref="BosLevelSceneGround.MaterialName" />; per rectangle four corners and the triangles (0, 1, 2) and
    ///     (0, 2, 3).
    /// </summary>
    private static SceneMesh PatchMesh(string name, IReadOnlyList<Rectangle> rectangles)
    {
        var primitives = new List<ScenePrimitive>();
        for (var k = 0; k < BosLevelSceneGround.ClassCount; k++)
        {
            var sampleClass = (BosLevelSceneGroundClass)k;
            var vertices = new List<SceneVertex>();
            var indices = new List<int>();
            foreach (var rectangle in rectangles.Where(candidate => candidate.Class == sampleClass))
            {
                var first = vertices.Count;
                vertices.AddRange([
                    Corner(rectangle.U0, rectangle.V0, rectangle.Z), Corner(rectangle.U1, rectangle.V0, rectangle.Z),
                    Corner(rectangle.U1, rectangle.V1, rectangle.Z), Corner(rectangle.U0, rectangle.V1, rectangle.Z)
                ]);
                indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            }

            if (vertices.Count > 0)
            {
                primitives.Add(new ScenePrimitive(BosLevelSceneGround.MaterialName(sampleClass), vertices, indices));
            }
        }

        return new SceneMesh(name, primitives);
    }

    /// <summary>A ground record with the given origin, base and frame; its rectangle and patch are not read here.</summary>
    private static BosGroundRecord GroundRecord(short originX, short originY, short baseHeight, short cosine = 32767,
        short sine = 0, ushort flags = 0)
    {
        return new BosGroundRecord
        {
            Index = 0,
            X0 = originX,
            Y0 = originY,
            X1 = originX,
            Y1 = originY,
            Stamp = 0,
            PatchOffset = 0,
            Flags = flags,
            OriginX = originX,
            OriginY = originY,
            BaseHeight = baseHeight,
            Cosine = cosine,
            Sine = sine
        };
    }

    /// <summary>
    ///     The world document (root <c>level</c> over the surfaces) and, when there are records, the ground document (root
    ///     <c>collision</c> over the records), composed as the reader composes a level: the world first, the ground last,
    ///     both at identity.
    /// </summary>
    private static ModelDocument Compose(Part[] surfaces, Part[] records)
    {
        var world = Document(BosLevelSceneFormat.WorldFormatId, "level", surfaces);
        var ground = records.Length == 0
            ? null
            : Document(BosLevelSceneFormat.GroundFormatId, BosLevelSceneGround.RootNodeName, records);
        return BosLevelSceneComposition.Compose("synthetic", world, BosLevelSceneObjectsResult.Empty, ground,
            "synthetic", TestContext.Current.CancellationToken).Document;
    }

    /// <summary>One root node named <paramref name="root" /> over one node per part, each part with its own mesh.</summary>
    private static ModelDocument Document(string format, string root, Part[] parts)
    {
        var nodes = new List<SceneNode> { new(root, Matrix4x4.Identity, Enumerable.Range(1, parts.Length)) };
        nodes.AddRange(parts.Select(static (part, k) => new SceneNode(part.Name, part.Transform, meshIndex: k)));
        return new ModelDocument(format, root, [new SceneDefinition(root, [0])], nodes,
            parts.Select(static part => part.Mesh), units: BosLevelSceneUnits.Units, sourceBasis: BosLevelSceneUnits.Basis);
    }

    /// <summary>A document whose one scene roots node 0, as given, uncomposed.</summary>
    private static ModelDocument Plain(IReadOnlyList<SceneNode> nodes, IReadOnlyList<SceneMesh> meshes,
        SceneSourceBasis? basis)
    {
        return new ModelDocument("test", "test", [new SceneDefinition("test", [0])], nodes, meshes, sourceBasis: basis);
    }

    /// <summary>Walkable rectangles at the origin with the given depths, for the summary alone.</summary>
    private static List<BosLevelSceneGroundDepthSample> Depths(IEnumerable<double?> depths)
    {
        return depths.Select(static depth => new BosLevelSceneGroundDepthSample(0, Walkable, 0, 0, 0, depth, null))
            .ToList();
    }

    private static SceneVertex Corner(float x, float y, float z)
    {
        return new SceneVertex(new Vector3(x, y, z), Vector3.UnitZ, Vector4.One, Vector2.Zero);
    }

    /// <summary>A node of a synthetic document: its name, its local transform and the mesh it draws.</summary>
    private sealed record Part(string Name, Matrix4x4 Transform, SceneMesh Mesh);

    /// <summary>A terrace rectangle of a synthetic patch: its class, local corners and height.</summary>
    private sealed record Rectangle(BosLevelSceneGroundClass Class, float U0, float V0, float U1, float V1, float Z);
}

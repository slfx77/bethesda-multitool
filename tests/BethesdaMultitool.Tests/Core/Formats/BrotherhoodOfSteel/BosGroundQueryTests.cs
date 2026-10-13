using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosGroundFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The engine's ground point query (slice S7, <see cref="BosGroundQuery" />; SLUS_205.39 0x001A92A8) on a hand-built
///     world (<see cref="BosGroundFixture" /> over <see cref="BosWorldFixture" />): one 160-unit cell listing every record.
///     Each rule is checked against the rival reading it rules out, computed in the test from the stored numbers.
/// </summary>
/// <remarks>
///     <para>
///         Patches: P0 at (0, 0), 3 x 2: row 0 heights 0, 8, 16, row 1 heights 4, 12 and 24 with the obstruction bit; P1
///         at (0, 0), 1 x 1, height 20; P2 at (-2, 0), 2 x 1: the sample -17 (height -2: -17 &gt;&gt; 4) and 259 (height
///         16 with bits 0 and 1).
///     </para>
///     <para>
///         Records (rectangle; patch; flags; origin; base; cosine, sine): R0 (40, 40)-(52, 48); P0; 0; (40, 40); 100; unit.
///         R1 (40, 40)-(44, 44); P1; 0; (40, 40); 100; unit, overlapping R0's first cell. R2 (80, 52)-(92, 60); P0;
///         mirrored; (80, 60); 0. R3 (112, 20)-(120, 32); P0; 0; (120, 20); 0; a quarter turn (0, 32767). R4 like R1 but
///         disabled (flag bit 1), base 500. R5 like R1, base 900, but its rectangle (0, 0)-(1, 1) leaves the point out. R6
///         (130, 130)-(150, 150); P2; 0; (140, 140); 10.
///     </para>
/// </remarks>
public sealed class BosGroundQueryTests
{
    private static readonly Patch P0 = new(0, 0, 3, 2,
        [Sample(0), Sample(8), Sample(16), Sample(4), Sample(12), Sample(24, BosGroundQuery.ObstructionBit)]);

    private static readonly Patch P1 = new(0, 0, 1, 1, [Sample(20)]);

    private static readonly Patch P2 = new(-2, 0, 2, 1, [-17, 259]);

    private static readonly BosGroundFixture.Record[] Records =
    [
        new(40, 40, 52, 48, 0, 0, 40, 40, 100),
        new(40, 40, 44, 44, 1, 0, 40, 40, 100),
        new(80, 52, 92, 60, 0, BosGroundRecord.MirroredFlag, 80, 60, 0),
        new(112, 20, 120, 32, 0, 0, 120, 20, 0, 0, 32767),
        new(40, 40, 44, 44, 1, BosGroundRecord.DisabledFlag, 40, 40, 500),
        new(0, 0, 1, 1, 1, 0, 40, 40, 900),
        new(130, 130, 150, 150, 2, 0, 140, 140, 10)
    ];

    /// <summary>
    ///     ⚑ Where R0 (100) and R1 (120) overlap, the query answers the HIGHER, 120, whichever the cell list names first;
    ///     the disabled R4 and R5, whose rectangle leaves the point out, are not matched.
    ///     ⛔ Controls: the first-listed record answers 100 in one order and 120 in the other, the lowest match 100; R4
    ///     would answer 520 and R5 920 if the flag and the rectangle were not tested.
    /// </summary>
    [Fact]
    public void Highest_TakesTheHigherOfOverlappingRecords_InEitherListOrder()
    {
        var forward = World([0, 1, 2, 3, 4, 5, 6]);
        var backward = World([5, 4, 3, 2, 1, 0, 6]);

        Assert.Equal(new[] { new BosGroundMatch(0, 100), new BosGroundMatch(1, 120) },
            BosGroundQuery.Matches(forward, 41, 41));
        Assert.Equal(new[] { new BosGroundMatch(1, 120), new BosGroundMatch(0, 100) },
            BosGroundQuery.Matches(backward, 41, 41));
        Assert.Equal(120, BosGroundQuery.Highest(forward, 41, 41));
        Assert.Equal(120, BosGroundQuery.Highest(backward, 41, 41));

        // ⛔ The rival choices on the same matches.
        Assert.Equal(100, BosGroundQuery.Matches(forward, 41, 41)[0].Height);
        Assert.Equal(100, BosGroundQuery.Matches(forward, 41, 41).Min(static match => match.Height));

        // ⛔ The skipped records would answer higher.
        var ground = forward.Ground;
        Assert.Equal(520, Answer(ground.Records[4], ground, 41, 41));
        Assert.Equal(920, Answer(ground.Records[5], ground, 41, 41));
    }

    /// <summary>
    ///     ⚑ A sample holds over its whole cell [4 i, 4 i + 4): the query reads sample floor(u / 4). At x = 46.5 (u = 6.5)
    ///     R0 answers sample 1, 108; at (41.5, 45) (u = 1.5, v = 5) sample (0, 1), 104.
    ///     ⛔ Controls: cells centred at 4 i (the nearest sample, floor((u + 2) / 4)) answer 116 at x = 46.5; cells centred
    ///     at 4 i + 4 (floor((u - 2) / 4)) find no sample at (41.5, 45).
    /// </summary>
    [Fact]
    public void TheSampleCell_IsTheFloorOfTheLocalCoordinateOverFour()
    {
        var world = World([0, 1, 2, 3, 4, 5, 6]);
        var r0 = world.Ground.Records[0];

        Assert.Equal(108, BosGroundQuery.Highest(world, 46.5f, 41));
        Assert.Equal(104, BosGroundQuery.Highest(world, 41.5f, 45));

        Assert.Equal(116, Rival(r0, world.Ground, 46.5f, 41, 0));
        Assert.Equal(108, Rival(r0, world.Ground, 46.5f, 41, 2));
        Assert.Null(Rival(r0, world.Ground, 41.5f, 45, 4));
        Assert.Equal(104, Rival(r0, world.Ground, 41.5f, 45, 2));
    }

    /// <summary>
    ///     ⚑ R2's flag bit 0 mirrors its frame: v = dx sin - dy cos = -dy, so (89, 59) reads row 0 (16) and (89, 55) row
    ///     1, the obstruction sample, whose height still answers (24).
    ///     ⛔ Control: the unmirrored reading v = dy puts both points at a negative row, outside the patch.
    /// </summary>
    [Fact]
    public void AMirroredRecord_ReadsItsRowsAgainstY()
    {
        var world = World([0, 1, 2, 3, 4, 5, 6]);
        var r2 = world.Ground.Records[2];

        Assert.Equal(16, BosGroundQuery.Highest(world, 89, 59));
        Assert.Equal(24, BosGroundQuery.Highest(world, 89, 55));
        Assert.Equal((9f, 1f), Round(BosGroundQuery.Local(r2, 89, 59, BosGroundArithmetic.ToNearest)));

        // ⛔ The same record unmirrored, v = -dx sin + dy cos = dy, reads row -1 at both points.
        var unmirrored = With(r2, 0, r2.Cosine, r2.Sine);
        Assert.Null(Answer(unmirrored, world.Ground, 89, 59));
        Assert.Null(Answer(unmirrored, world.Ground, 89, 55));
    }

    /// <summary>
    ///     ⚑ R3 turns its frame a quarter (cosine 0, sine 32767): u = dy, v = -dx, so (117, 25) reads sample (1, 0), 8,
    ///     and (113, 30) sample (2, 1), 24.
    ///     ⛔ Control: read unturned (u = dx, v = dy), (117, 25) has u = -3, outside the patch.
    /// </summary>
    [Fact]
    public void ARotatedRecord_TurnsItsLocalFrame()
    {
        var world = World([0, 1, 2, 3, 4, 5, 6]);

        Assert.Equal(8, BosGroundQuery.Highest(world, 117, 25));
        Assert.Equal(24, BosGroundQuery.Highest(world, 113, 30));

        // ⛔ The same record unturned (cosine 32767, sine 0) has u = dx = -3 there: no sample.
        Assert.Null(Answer(With(world.Ground.Records[3], 0, 32767, 0), world.Ground, 117, 25));
    }

    /// <summary>
    ///     ⚑ The height is the s16 sample ARITHMETICALLY shifted right by 4, plus the base: P2's -17 answers -2 + 10 = 8 at
    ///     (133, 141) (u = -7, column -2 - X0 = 0), and its 259 (bits 0 and 1 set) answers 16 + 10 = 26 at (138, 141).
    ///     ⛔ Control: dividing -17 by 16 truncates to -1, which would answer 9.
    /// </summary>
    [Fact]
    public void TheHeight_IsTheSampleShiftedArithmeticallyPlusTheBase()
    {
        var world = World([0, 1, 2, 3, 4, 5, 6]);

        Assert.Equal(8, BosGroundQuery.Highest(world, 133, 141));
        Assert.Equal(26, BosGroundQuery.Highest(world, 138, 141));
        Assert.Equal(-2, BosGroundQuery.SampleHeight(-17));
        Assert.Equal(-1, -17 / 16);
    }

    /// <summary>
    ///     ⚑ A point outside the 1 x 1 grid (x 200) has no ground, and so has a point inside it that no record covers;
    ///     both answer null (the engine's 0.0) with no match.
    /// </summary>
    [Fact]
    public void OutsideTheGridOrEveryRecord_ThereIsNoGround()
    {
        var world = World([0, 1, 2, 3, 4, 5, 6]);

        Assert.Empty(BosGroundQuery.Matches(world, 200, 10));
        Assert.Null(BosGroundQuery.Highest(world, 200, 10));
        Assert.Empty(BosGroundQuery.Matches(world, 10, 10));
        Assert.Null(BosGroundQuery.Highest(world, 10, 10));
    }

    /// <summary>
    ///     ⚑ The EE FPU rounds toward zero: 32767 x the float 1 / 32767 (0x38000100) is 0.99999994, so at x = 48, exactly
    ///     on the edge of R0's samples 1 and 2, u = 7.9999995 and the query reads sample 1 (108). Rounded to nearest the
    ///     product is 1.0, u = 8 and the query reads sample 2 (116): the two arithmetics split exactly on such edges.
    /// </summary>
    [Fact]
    public void TowardZero_ReadsAPointOnASampleEdgeAsTheLowerSample()
    {
        var world = World([0, 1, 2, 3, 4, 5, 6]);

        Assert.Equal(0x38000100, BitConverter.SingleToInt32Bits(BosGroundQuery.TrigScale));
        Assert.Equal(0x3BCCCCCD, BitConverter.SingleToInt32Bits(BosGroundQuery.CellScale));
        Assert.Equal(108, BosGroundQuery.Highest(world, 48, 41));
        Assert.Equal(116, BosGroundQuery.Highest(world, 48, 41, BosGroundArithmetic.ToNearest));
        var (u, _) = BosGroundQuery.Local(world.Ground.Records[0], 48, 41, BosGroundArithmetic.TowardZero);
        Assert.Equal(BitConverter.Int32BitsToSingle(0x40FFFFFF), u);
        var (nearest, _) = BosGroundQuery.Local(world.Ground.Records[0], 48, 41, BosGroundArithmetic.ToNearest);
        Assert.Equal(8f, nearest);
    }

    /// <summary>Every record's patch resolves by its offset, and the flag constants are the spec's bits 0 and 1.</summary>
    [Fact]
    public void PatchAt_FindsEveryRecordsPatch()
    {
        var world = World([0, 1, 2, 3, 4, 5, 6]);

        Assert.All(world.Ground.Records,
            record => Assert.Equal(record.PatchOffset, world.Ground.PatchAt(record.PatchOffset).Offset));
        Assert.Equal(3, world.Ground.Patches.Count);
        Assert.Equal(((ushort)1, (ushort)2), (BosGroundRecord.MirroredFlag, BosGroundRecord.DisabledFlag));
    }

    /// <summary>The fixture world with the cell listing <paramref name="order" />.</summary>
    internal static BosWorldFile World(int[] order)
    {
        var appended = Append(BosWorldFixture.Build(BosPlatform.Ps2).Bytes,
            new Ground(0, 0, 1, 1, [P0, P1, P2], Records, [order]));
        return BosWorldFile.Parse(appended.Section, BosPlatform.Ps2, "ground");
    }

    /// <summary>What one record answers at a point with no flag or rectangle test (a control).</summary>
    private static int? Answer(BosGroundRecord record, BosWorldGround ground, float x, float y)
    {
        var patch = ground.PatchAt(record.PatchOffset);
        var (u, v) = BosGroundQuery.Local(record, x, y, BosGroundArithmetic.TowardZero);
        return BosGroundQuery.TrySample(patch, u, v, BosGroundArithmetic.TowardZero, out var column, out var row)
            ? BosGroundQuery.Height(record, patch, column, row)
            : null;
    }

    /// <summary>
    ///     The rival reading of one record: cells centred at 4 i + <paramref name="offset" />, sample floor((u - (offset -
    ///     2)) / 4) in double (offset 2 is the engine's own).
    /// </summary>
    private static int? Rival(BosGroundRecord record, BosWorldGround ground, float x, float y, int offset)
    {
        var patch = ground.PatchAt(record.PatchOffset);
        var (u, v) = BosGroundQuery.Local(record, x, y, BosGroundArithmetic.TowardZero);
        var column = (int)Math.Floor((u - (offset - 2.0)) / 4) - patch.X0;
        var row = (int)Math.Floor((v - (offset - 2.0)) / 4) - patch.Y0;
        return column >= 0 && column < patch.Width && row >= 0 && row < patch.Height
            ? BosGroundQuery.Height(record, patch, column, row)
            : null;
    }

    /// <summary>A copy of a record with other flags, cosine and sine (a control).</summary>
    private static BosGroundRecord With(BosGroundRecord record, ushort flags, short cosine, short sine)
    {
        return new BosGroundRecord
        {
            Index = record.Index,
            X0 = record.X0,
            Y0 = record.Y0,
            X1 = record.X1,
            Y1 = record.Y1,
            Stamp = record.Stamp,
            PatchOffset = record.PatchOffset,
            Flags = flags,
            OriginX = record.OriginX,
            OriginY = record.OriginY,
            BaseHeight = record.BaseHeight,
            Cosine = cosine,
            Sine = sine
        };
    }

    private static (float U, float V) Round((float U, float V) value)
    {
        return (MathF.Round(value.U, 3), MathF.Round(value.V, 3));
    }
}

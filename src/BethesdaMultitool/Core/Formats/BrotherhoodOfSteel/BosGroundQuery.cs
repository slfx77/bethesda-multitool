using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>How the point query rounds each float32 result (<see cref="BosGroundQuery" />).</summary>
internal enum BosGroundArithmetic
{
    /// <summary>
    ///     Every float32 product, sum and difference rounded toward zero: the PS2 EE FPU, which has no other rounding
    ///     mode (public hardware behavior, not read from the binary). The default: the stored placement z agree with it
    ///     where the two modes split (80 of 99 position placements against 1, slice S7).
    /// </summary>
    TowardZero = 0,

    /// <summary>
    ///     IEEE float32 rounding to nearest (C#'s own float arithmetic), the reading spec 14.4's 17,774 was measured with;
    ///     kept as the control's rival.
    /// </summary>
    ToNearest
}

/// <summary>One record the point query matched at a point and the height it answers there.</summary>
/// <param name="Record">The ground record's index.</param>
/// <param name="Height">(sample arithmetically shifted right by 4) + the record's base height, world units.</param>
internal readonly record struct BosGroundMatch(int Record, int Height);

/// <summary>
///     The engine's ground point query (docs/formats/bos-level-worlds.md section 12; SLUS_205.39 0x001A92A8, read from the
///     decompile and the disassembly, slice S7): the height a world point (x, y) stands on, the HIGHEST height any record
///     of the point's ground cell answers there.
/// </summary>
/// <remarks>
///     <para>
///         The query, every step a separate float32 instruction (mul.s, add.s, sub.s; no multiply-add), in this order:
///         ground cell column floor(x x 0.00625f) minus the grid origin x (header <c>+0x08</c>), row floor(y x 0.00625f)
///         minus origin y (<c>+0x0C</c>), with 0.00625f the float 0x3BCCCCCD; a point outside the columns x rows grid has
///         no ground. The cell's list (index row x columns + column) names the records to try, in list order. A record is
///         skipped when flag bit 1 is set or the point is outside its rectangle (x0 &lt;= x &lt;= x1 and y0 &lt;= y &lt;=
///         y1, inclusive float compares). Else dx = x - ox and dy = y - oy; c = cos x K and s = sin x K with K the float
///         0x38000100 (1 / 32767); flag bit 0 clear: v = (-dx) s + dy c, bit 0 set: v = dx s - dy c, and u = dx c + dy s.
///         The sample column is floor(u x 0.25) - X0 and the row floor(v x 0.25) - Y0, which must lie inside the patch's
///         width x height. The record answers (sample &gt;&gt; 4) + base: the s16 sample arithmetically shifted, so its low
///         four bits (bit 0 the obstruction flag, bit 1 the floor-search skip) never change the height and an obstruction
///         sample answers like any other. The engine keeps the strictly greater answer, starting from -1,000,000, and
///         returns it when it is at least -100,000; with no match it returns 0.0 (here: null).
///     </para>
///     <para>
///         A sample therefore applies over its whole cell [4 i, 4 i + 4) of the record's local frame, centred at
///         4 i + 2: the floor, not a rounding (the collision layer draws exactly that, <c>BosLevelSceneGround</c>).
///     </para>
///     <para>
///         Arithmetic: the EE FPU rounds toward zero (<see cref="BosGroundArithmetic.TowardZero" />, the default); with
///         an axis-aligned record its 32767 x K is then 0.99999994 instead of 1.0, so a point exactly on a positive sample
///         or cell boundary reads the lower sample. On the 33,645 retail PS2 placements the two modes answer differently
///         at 148, 145 of them on an integer x; of the 99 that are positions the stored z is within 0.5 of the
///         toward-zero answer on 80 and of the to-nearest answer on 1 (slice S7 scripts/census_rounding.py). The Xbox's
///         x87 arithmetic is not read; its ground tables are the PS2's (spec 18), so both consoles take this query.
///         Products are exact in double before the rounding; a sum or difference is rounded from its exact value (an
///         error-free two-sum), so the emulation is exact for every finite input.
///     </para>
/// </remarks>
internal static class BosGroundQuery
{
    /// <summary>World units per patch sample (spec 12).</summary>
    public const int SampleSize = 4;

    /// <summary>World units per ground cell (spec 3, header <c>+0x08</c>).</summary>
    public const int CellSize = 160;

    /// <summary>The engine's starting best height: every real answer is greater (a sample is at least -2,048 + base).</summary>
    public const int StartHeight = -1_000_000;

    /// <summary>The lowest best height the engine returns; below it the query answers 0.0 (no match).</summary>
    public const int LowestAnswer = -100_000;

    /// <summary>Bits of an s16 sample below its height (sample &gt;&gt; 4 is the height).</summary>
    public const int SampleFlagBits = 4;

    /// <summary>Sample bit 0: an obstruction (0x001A9C20 blocks a move within its radius; spec 12).</summary>
    public const int ObstructionBit = 1;

    /// <summary>Sample bit 1: skipped, with bit 0, by the radius floor search 0x001A98A0 (spec 12).</summary>
    public const int FloorSearchSkipBit = 2;

    /// <summary>The 0.00625f the query scales x and y by to find the ground cell (float bits 0x3BCCCCCD).</summary>
    public static float CellScale { get; } = BitConverter.Int32BitsToSingle(0x3BCCCCCD);

    /// <summary>The 1 / 32767 the query scales a record's cosine and sine by (float bits 0x38000100).</summary>
    public static float TrigScale { get; } = BitConverter.Int32BitsToSingle(0x38000100);

    /// <summary>The engine's answer at (x, y): the highest match, or null where nothing matches (the engine's 0.0).</summary>
    /// <param name="world">The world.</param>
    /// <param name="x">World x.</param>
    /// <param name="y">World y.</param>
    /// <param name="arithmetic">How each float32 result is rounded.</param>
    /// <returns>The height, or null.</returns>
    public static int? Highest(BosWorldFile world, float x, float y,
        BosGroundArithmetic arithmetic = BosGroundArithmetic.TowardZero)
    {
        return Highest(Matches(world, x, y, arithmetic));
    }

    /// <summary>The engine's choice among matches: the highest, or null for none (the engine's 0.0).</summary>
    /// <param name="matches">The matches at one point (<see cref="Matches" />).</param>
    /// <returns>The height, or null.</returns>
    public static int? Highest(IReadOnlyList<BosGroundMatch> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);
        int? best = null;
        foreach (var match in matches)
        {
            if (best is not { } known || match.Height > known)
            {
                best = match.Height;
            }
        }

        return best is { } height && height >= LowestAnswer ? height : null;
    }

    /// <summary>Every record of (x, y)'s ground cell that answers there, in the cell list's order.</summary>
    /// <param name="world">The world.</param>
    /// <param name="x">World x.</param>
    /// <param name="y">World y.</param>
    /// <param name="arithmetic">How each float32 result is rounded.</param>
    /// <returns>The matches; empty outside the grid or where no record answers.</returns>
    public static IReadOnlyList<BosGroundMatch> Matches(BosWorldFile world, float x, float y,
        BosGroundArithmetic arithmetic = BosGroundArithmetic.TowardZero)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!TryCell(world.Header, x, y, arithmetic, out var column, out var row))
        {
            return [];
        }

        var ground = world.Ground;
        var matches = new List<BosGroundMatch>();
        foreach (var index in ground.CellLists[row * world.Header.GroundColumns + column])
        {
            var record = ground.Records[index];
            if ((record.Flags & BosGroundRecord.DisabledFlag) != 0 || !(record.X0 <= x && record.Y0 <= y &&
                                                                        x <= record.X1 && y <= record.Y1))
            {
                continue;
            }

            var patch = ground.PatchAt(record.PatchOffset);
            var (u, v) = Local(record, x, y, arithmetic);
            if (TrySample(patch, u, v, arithmetic, out var sampleColumn, out var sampleRow))
            {
                matches.Add(new BosGroundMatch(record.Index, Height(record, patch, sampleColumn, sampleRow)));
            }
        }

        return matches;
    }

    /// <summary>The ground cell of (x, y): floor(x x 0.00625f) minus the grid origin, likewise y.</summary>
    /// <param name="header">The world header.</param>
    /// <param name="x">World x.</param>
    /// <param name="y">World y.</param>
    /// <param name="arithmetic">How the products are rounded.</param>
    /// <param name="column">The column inside the grid.</param>
    /// <param name="row">The row inside the grid.</param>
    /// <returns>False for a point outside the grid (or a non-finite coordinate).</returns>
    public static bool TryCell(BosWorldHeader header, float x, float y, BosGroundArithmetic arithmetic,
        out int column, out int row)
    {
        ArgumentNullException.ThrowIfNull(header);
        var c = Math.Floor((double)Multiply(x, CellScale, arithmetic)) - header.GroundOriginX;
        var r = Math.Floor((double)Multiply(y, CellScale, arithmetic)) - header.GroundOriginY;
        if (!(c >= 0 && c < header.GroundColumns && r >= 0 && r < header.GroundRows))
        {
            column = 0;
            row = 0;
            return false;
        }

        column = (int)c;
        row = (int)r;
        return true;
    }

    /// <summary>A world point in a record's local frame, (u, v), in the engine's operation order (see the remarks).</summary>
    /// <param name="record">The record.</param>
    /// <param name="x">World x.</param>
    /// <param name="y">World y.</param>
    /// <param name="arithmetic">How each result is rounded.</param>
    /// <returns>The local coordinates.</returns>
    public static (float U, float V) Local(BosGroundRecord record, float x, float y, BosGroundArithmetic arithmetic)
    {
        ArgumentNullException.ThrowIfNull(record);
        var dx = Subtract(x, record.OriginX, arithmetic);
        var dy = Subtract(y, record.OriginY, arithmetic);
        var c = Multiply(record.Cosine, TrigScale, arithmetic);
        var s = Multiply(record.Sine, TrigScale, arithmetic);
        var v = (record.Flags & BosGroundRecord.MirroredFlag) == 0
            ? Add(Multiply(-dx, s, arithmetic), Multiply(dy, c, arithmetic), arithmetic)
            : Subtract(Multiply(dx, s, arithmetic), Multiply(dy, c, arithmetic), arithmetic);
        var u = Add(Multiply(dx, c, arithmetic), Multiply(dy, s, arithmetic), arithmetic);
        return (u, v);
    }

    /// <summary>The sample a local point falls in: floor(u x 0.25) - X0, floor(v x 0.25) - Y0.</summary>
    /// <param name="patch">The patch.</param>
    /// <param name="u">Local u.</param>
    /// <param name="v">Local v.</param>
    /// <param name="arithmetic">How the products are rounded (x 0.25 is exact for every normal float).</param>
    /// <param name="column">The sample column.</param>
    /// <param name="row">The sample row.</param>
    /// <returns>False when the sample is outside the patch.</returns>
    public static bool TrySample(BosGroundPatch patch, float u, float v, BosGroundArithmetic arithmetic,
        out int column, out int row)
    {
        ArgumentNullException.ThrowIfNull(patch);
        var c = Math.Floor((double)Multiply(u, 0.25f, arithmetic)) - patch.X0;
        var r = Math.Floor((double)Multiply(v, 0.25f, arithmetic)) - patch.Y0;
        if (!(c >= 0 && c < patch.Width && r >= 0 && r < patch.Height))
        {
            column = 0;
            row = 0;
            return false;
        }

        column = (int)c;
        row = (int)r;
        return true;
    }

    /// <summary>The raw s16 sample at a column and row of a patch.</summary>
    /// <param name="patch">The patch.</param>
    /// <param name="column">The column, 0 to width - 1.</param>
    /// <param name="row">The row, 0 to height - 1.</param>
    /// <returns>The stored sample.</returns>
    public static short Sample(BosGroundPatch patch, int column, int row)
    {
        ArgumentNullException.ThrowIfNull(patch);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, patch.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, patch.Height);
        return BinaryPrimitives.ReadInt16LittleEndian(patch.Samples.Span[(2 * (row * patch.Width + column))..]);
    }

    /// <summary>The height a sample stands for without the record's base: the s16 arithmetically shifted right by 4.</summary>
    /// <param name="sample">The stored sample.</param>
    /// <returns>The height.</returns>
    public static int SampleHeight(short sample)
    {
        return sample >> SampleFlagBits;
    }

    /// <summary>The height a record answers at a sample: (sample &gt;&gt; 4) + base.</summary>
    /// <param name="record">The record.</param>
    /// <param name="patch">Its patch.</param>
    /// <param name="column">The sample column.</param>
    /// <param name="row">The sample row.</param>
    /// <returns>The height, world units.</returns>
    public static int Height(BosGroundRecord record, BosGroundPatch patch, int column, int row)
    {
        ArgumentNullException.ThrowIfNull(record);
        return SampleHeight(Sample(patch, column, row)) + record.BaseHeight;
    }

    /// <summary>a x b rounded as the arithmetic rounds (the double product of two floats is exact).</summary>
    private static float Multiply(float a, float b, BosGroundArithmetic arithmetic)
    {
        return arithmetic == BosGroundArithmetic.ToNearest ? a * b : TowardZero((double)a * b, 0d);
    }

    /// <summary>a + b rounded as the arithmetic rounds.</summary>
    private static float Add(float a, float b, BosGroundArithmetic arithmetic)
    {
        if (arithmetic == BosGroundArithmetic.ToNearest)
        {
            return a + b;
        }

        // Error-free two-sum: sum + error is exactly a + b.
        double x = a;
        double y = b;
        var sum = x + y;
        var virtualY = sum - x;
        var error = x - (sum - virtualY) + (y - virtualY);
        return TowardZero(sum, error);
    }

    /// <summary>a - b rounded as the arithmetic rounds.</summary>
    private static float Subtract(float a, float b, BosGroundArithmetic arithmetic)
    {
        return Add(a, -b, arithmetic);
    }

    /// <summary>
    ///     The float nearest zero among the floats not beyond the exact value <paramref name="high" /> +
    ///     <paramref name="low" /> (a double and the error-free remainder of the operation that produced it).
    /// </summary>
    private static float TowardZero(double high, double low)
    {
        var nearest = (float)high;
        var excess = (double)nearest - high - low;
        if (high > 0 || (high >= 0 && low > 0))
        {
            return excess > 0 ? MathF.BitDecrement(nearest) : nearest;
        }

        return excess < 0 ? MathF.BitIncrement(nearest) : nearest;
    }
}

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The engine's radius floor search (SLUS_205.39 0x001A98A0 with its record gather 0x001A9608; the walk reverse
///     engineering of 2026-10-13 and its independent verifier, TestOutput/bos-walk-re-20261013 and
///     TestOutput/bos-walk-re-verify-20261013): the height a body of a given radius stands on at a world column (x, y),
///     the HIGHEST walkable ground sample whose corner lies strictly within the radius, whatever the body's own height.
///     The player stands on it at <see cref="PlayerRadius" />, at spawn (the player constructor's re-snap, 0x00143EE4)
///     and after every physics substep (0x00181FA4); the point query (<see cref="BosGroundQuery" />, 0x001A92A8) is never
///     an actor's ground (its four callers are two script natives, a spawner and the sight line).
/// </summary>
/// <remarks>
///     <para>
///         <b>Gather</b> (0x001A9608, <see cref="Gather" />). The box x0..x1, y0..y1 maps to ground cells as the point
///         query maps a point (floor(x x 0.00625f) minus the grid origin), clamped to the grid. The cells are walked row by
///         row, each cell's list in stored order, and a record joins once when its flag bit 1 is clear and its rectangle
///         meets the box (x0 &lt;= box x1, y0 &lt;= box y1, box x0 &lt;= x1, box y0 &lt;= y1, inclusive float compares).
///         The routine stops when its count reaches its cap minus one: the floor search passes 64, so it keeps at most
///         <see cref="RecordLimit" /> records.
///     </para>
///     <para>
///         <b>Search</b> (<see cref="Floor" />). From best = -1,000,000, each gathered record in turn is skipped unless best
///         is below its patch's stored maximum (<c>+0x12</c>) plus its base. Else (x, y) is taken into the record's frame
///         (<see cref="BosGroundQuery.Local" />), u/4 and v/4 are its sample coordinates, and the sample rows
///         floor(v/4) - k .. floor(v/4) + k + 1, each with the columns floor(u/4) - k .. floor(u/4) + k + 1 (k = ceil(r/4)),
///         are scanned inside the patch. A sample counts when its bits 0 and 1 are clear (obstruction and skip), its height
///         (s &gt;&gt; 4) + base is strictly above best, and its CORNER (column, row) lies strictly within r/4 of
///         (u/4, v/4): (column - u/4)^2 + (row - v/4)^2 &lt; (r/4)^2. The record is left at the first sample that reaches
///         its stored maximum plus base. The answer is best, or none while it is still -1,000,000.
///     </para>
///     <para>
///         ⚠ The stored maximum is a gate, not a hint. 266 retail patches store a <c>+0x12</c> BELOW their highest sample
///         (never above), and 4,315 records point at them; at 266 targeted points the engine answers as the early-out does
///         (266 of 266) and not as a full scan (0 of 266; CRB_1A record 169: -2,000 against -1,880). A port keeps it.
///     </para>
///     <para>
///         Controls (the walk verifier, against the shipped code run in an R5900 interpreter): this reading agrees on 216 of
///         216 start values (the 54 PS2 default starts at radii 24, 22.68 and 5, plus the point query) and on 2,160 of 2,160
///         random points. The near misses on the same points: measuring to the sample's CENTRE agrees on 2,020, skipping bit
///         0 only on 2,158, skipping nothing on 1,721. The data cannot tell &lt;= from &lt;, or the 63-record limit from
///         none (2,160 each): those two are read, not measured.
///     </para>
///     <para>
///         Arithmetic: IEEE float32 rounding to nearest throughout (C#'s own), the interpreter's mode the controls were
///         measured in. The EE FPU rounds toward zero; the two modes agree on all 162 floor-search start values (54 starts
///         at three radii; the walk investigator), and the corner test is a strict &lt;, so a mode split needs a point within
///         a rounding step of a disc's edge. A coordinate further than <see cref="CoordinateLimit" /> from the origin
///         (where every s16 record rectangle is out of reach) or not finite has no ground.
///     </para>
/// </remarks>
internal static class BosGroundFloorSearch
{
    /// <summary>
    ///     The player's floor-search and sweep radius, 22.68 (float bits 0x41B570A4): record <c>+0x18</c> times the scale
    ///     <c>+0x88</c>, formed at 0x00143ED4..0x00143EFC, 0x001828A0..0x001828B0 and 0x00181FA4, the same float for all six
    ///     playable characters (Cyrus, Cain, Nadia, Patty, Rhombus and the Vault Dweller).
    /// </summary>
    public const float PlayerRadius = 22.68f;

    /// <summary>The records the floor search keeps at most (its gather cap 0x40, minus one).</summary>
    public const int RecordLimit = 63;

    /// <summary>The sample bits the floor search skips: bit 0 (obstruction) and bit 1 (skip).</summary>
    public const int SkippedBits = BosGroundQuery.ObstructionBit | BosGroundQuery.FloorSearchSkipBit;

    /// <summary>The largest radius the search accepts (the engine passes 5, 12, 22.68 and 24); it bounds the scan.</summary>
    public const float MaximumRadius = 256f;

    /// <summary>
    ///     The largest coordinate magnitude queried: record rectangles are s16, so no box further out can meet one, and
    ///     every sample index stays exact in float32.
    /// </summary>
    public const float CoordinateLimit = 1_048_576f;

    /// <summary>The engine's floor at (x, y) for a body of the given radius (see the type remarks).</summary>
    /// <param name="world">The world.</param>
    /// <param name="x">World x.</param>
    /// <param name="y">World y.</param>
    /// <param name="radius">The body's radius, world units (<see cref="PlayerRadius" /> for the player).</param>
    /// <returns>The height, world units, or null where no walkable sample qualifies (the engine's -1,000,000).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The radius is not finite, not positive or above the maximum.</exception>
    public static int? Floor(BosWorldFile world, float x, float y, float radius)
    {
        ArgumentNullException.ThrowIfNull(world);
        RequireRadius(radius);
        if (!InDomain(x) || !InDomain(y))
        {
            return null;
        }

        var quarter = radius * 0.25f;
        var quarterSquared = quarter * quarter;
        var reach = (int)MathF.Ceiling(quarter);
        var best = BosGroundQuery.StartHeight;
        foreach (var record in Gather(world, x - radius, y - radius, x + radius, y + radius, RecordLimit))
        {
            var patch = world.Ground.PatchAt(record.PatchOffset);
            if (best >= patch.Word12 + record.BaseHeight)
            {
                continue;
            }

            var (u, v) = BosGroundQuery.Local(record, x, y, BosGroundArithmetic.ToNearest);
            best = Scan(record, patch, u * 0.25f, v * 0.25f, reach, quarterSquared, best);
        }

        return best == BosGroundQuery.StartHeight ? null : best;
    }

    /// <summary>
    ///     The records whose rectangle meets a box, flag bit 1 clear, each once, in the order the engine's gather walks them
    ///     (see the type remarks), at most <paramref name="limit" />.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="x0">The box's lowest x.</param>
    /// <param name="y0">The box's lowest y.</param>
    /// <param name="x1">The box's highest x.</param>
    /// <param name="y1">The box's highest y.</param>
    /// <param name="limit">The records kept at most (the routine's cap minus one).</param>
    /// <returns>The records.</returns>
    public static IReadOnlyList<BosGroundRecord> Gather(BosWorldFile world, float x0, float y0, float x1, float y1,
        int limit)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var records = new List<BosGroundRecord>();
        if (!InDomain(x0) || !InDomain(y0) || !InDomain(x1) || !InDomain(y1))
        {
            return records;
        }

        var header = world.Header;
        var firstColumn = Math.Max(Cell(x0, header.GroundOriginX), 0L);
        var firstRow = Math.Max(Cell(y0, header.GroundOriginY), 0L);
        var lastColumn = Math.Min(Cell(x1, header.GroundOriginX), header.GroundColumns - 1L);
        var lastRow = Math.Min(Cell(y1, header.GroundOriginY), header.GroundRows - 1L);
        var seen = new HashSet<int>();
        for (var row = firstRow; row <= lastRow; row++)
        {
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                foreach (var index in world.Ground.CellLists[(int)(row * header.GroundColumns + column)])
                {
                    var record = world.Ground.Records[index];
                    if ((record.Flags & BosGroundRecord.DisabledFlag) != 0 ||
                        !(record.X0 <= x1 && record.Y0 <= y1 && x0 <= record.X1 && y0 <= record.Y1) ||
                        !seen.Add(index))
                    {
                        continue;
                    }

                    records.Add(record);
                    if (records.Count == limit)
                    {
                        return records;
                    }
                }
            }
        }

        return records;
    }

    /// <summary>Whether a coordinate is finite and within <see cref="CoordinateLimit" />.</summary>
    /// <param name="value">The coordinate.</param>
    /// <returns>True when it can be queried.</returns>
    internal static bool InDomain(float value)
    {
        return float.IsFinite(value) && MathF.Abs(value) <= CoordinateLimit;
    }

    /// <summary>Refuses a radius that is not finite, not positive or above <see cref="MaximumRadius" />.</summary>
    /// <param name="radius">The radius.</param>
    internal static void RequireRadius(float radius)
    {
        if (!float.IsFinite(radius) || radius <= 0 || radius > MaximumRadius)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), radius,
                "The radius must be finite, positive and no more than 256 world units.");
        }
    }

    /// <summary>The ground cell index of a coordinate before clamping: floor(value x 0.00625f) minus the grid origin.</summary>
    private static long Cell(float value, int origin)
    {
        return (long)MathF.Floor(value * BosGroundQuery.CellScale) - origin;
    }

    /// <summary>Scans one record's samples around (u/4, v/4) and returns the new best (see the type remarks).</summary>
    private static int Scan(BosGroundRecord record, BosGroundPatch patch, float uq, float vq, int reach,
        float quarterSquared, int best)
    {
        var stored = patch.Word12 + record.BaseHeight;
        var column0 = (long)MathF.Floor(uq);
        var row0 = (long)MathF.Floor(vq);
        var firstRow = Math.Max(row0 - reach, patch.Y0);
        var lastRow = Math.Min(row0 + reach + 1, patch.Y0 + (long)patch.Height - 1);
        var firstColumn = Math.Max(column0 - reach, patch.X0);
        var lastColumn = Math.Min(column0 + reach + 1, patch.X0 + (long)patch.Width - 1);
        for (var row = firstRow; row <= lastRow; row++)
        {
            var dv = row - vq;
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                var sample = BosGroundQuery.Sample(patch, (int)(column - patch.X0), (int)(row - patch.Y0));
                if ((sample & SkippedBits) != 0)
                {
                    continue;
                }

                var height = BosGroundQuery.SampleHeight(sample) + record.BaseHeight;
                var du = column - uq;
                if (height <= best || du * du + dv * dv >= quarterSquared)
                {
                    continue;
                }

                best = height;
                if (height >= stored)
                {
                    return best;
                }
            }
        }

        return best;
    }
}

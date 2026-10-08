namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>One placed block of a city plan.</summary>
/// <param name="Index">The plan cell, row-major over the plan's side.</param>
/// <param name="Row">The plane row of the block's top-left voxel.</param>
/// <param name="Column">The plane column of the block's top-left voxel.</param>
/// <param name="Type">The block type 0-6 (plan cell value - 2).</param>
/// <param name="Variation">The variation drawn (before a single-digit 0 is written as 1).</param>
/// <param name="Rotation">The rotation letter, a to d.</param>
/// <param name="Name">The block .MIF.</param>
internal sealed record ArenaCityBlock(int Index, int Row, int Column, int Type, int Variation, char Rotation, string Name);

/// <summary>A city's block plan: the cells (0 empty, 1 reserved, type + 2) and the block placed in each.</summary>
internal sealed record ArenaCityBlockPlan(int Dimension, IReadOnlyList<byte> Cells, IReadOnlyList<ArenaCityBlock?> Blocks);

/// <summary>
///     The block plan of a city and the names of its blocks, as 1194:0292 and 1194:03A2 draw them
///     (and as the building pass replays them, 1194:3EC3 with 1194:421C and 1194:4189).
/// </summary>
internal static class ArenaCityPlanner
{
    /// <summary>Bytes of the plan array (DGROUP:486B; 1194:3CD8 clears 0x24 of them).</summary>
    public const int MaxPlanCells = 36;

    /// <summary>The fixed placements, block types 0-5 once each (1194:0316..1194:0337).</summary>
    public const int FixedPlacements = 6;

    /// <summary>Voxels on a block's side.</summary>
    public const int BlockSize = 20;

    /// <summary>
    ///     Builds the plan (1194:3CD3, then 1194:02DA..1194:0368).
    ///     <list type="number">
    ///         <item>1194:3CD3 clears the 36-byte array and increments the cell of each reserved entry.</item>
    ///         <item>
    ///             Over the first side x side cells, every value but 1 becomes 0
    ///             (1194:02E9..1194:02F6), so a cell listed twice is NOT reserved.
    ///         </item>
    ///         <item>
    ///             Block types 0-5 are placed once each, in order (1194:0316..1194:0337), then one block
    ///             per cell still empty AFTER those six (1194:033A..1194:034A), each type drawn by
    ///             <see cref="PickBlockType" /> (1194:034E..1194:0368).
    ///         </item>
    ///         <item>
    ///             A placement (1194:04BE) redraws <c>Next() % cells</c> until it hits a cell below 1
    ///             and stores type + 2 there.
    ///         </item>
    ///     </list>
    /// </summary>
    /// <param name="dimension">The plan side (6 - city type).</param>
    /// <param name="reservedCells">
    ///     The reserved list; for the Imperial City's replay, the cells the plan array still holds
    ///     at 1 from the previous location (1194:3CD3 is skipped there).
    /// </param>
    /// <param name="thresholds">The block type thresholds.</param>
    /// <param name="random">The generator, seeded with the city seed.</param>
    /// <returns>The first side x side cells of the plan array.</returns>
    public static byte[] MakePlan(int dimension, IReadOnlyList<int> reservedCells,
        IReadOnlyList<ArenaBlockThreshold> thresholds, ArenaRandom random)
    {
        ArgumentNullException.ThrowIfNull(reservedCells);
        ArgumentNullException.ThrowIfNull(thresholds);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfLessThan(dimension, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dimension, 6);

        var cellCount = dimension * dimension;
        var plan = new byte[MaxPlanCells];
        foreach (var cell in reservedCells)
        {
            plan[cell]++;
        }

        for (var i = 0; i < cellCount; i++)
        {
            if (plan[i] != 1)
            {
                plan[i] = 0;
            }
        }

        for (var type = 0; type < FixedPlacements; type++)
        {
            Place(plan, cellCount, type, random);
        }

        var empty = 0;
        for (var i = 0; i < cellCount; i++)
        {
            if (plan[i] == 0)
            {
                empty++;
            }
        }

        for (var k = 0; k < empty; k++)
        {
            Place(plan, cellCount, PickBlockType(random.Next(), thresholds), random);
        }

        return plan.AsSpan(0, cellCount).ToArray();
    }

    /// <summary>
    ///     The block type of a draw: the first threshold the draw does not exceed (1194:0357
    ///     <c>cmp ax, [si]; jbe</c>, so a draw EQUAL to a threshold takes that entry).
    /// </summary>
    public static int PickBlockType(ushort draw, IReadOnlyList<ArenaBlockThreshold> thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        foreach (var entry in thresholds)
        {
            if (draw <= entry.Threshold)
            {
                return entry.BlockType;
            }
        }

        throw new InvalidDataException("The block threshold table does not end at 0xFFFF.");
    }

    /// <summary>
    ///     A block's name (1194:03A2..1194:03FA, cloned at 1194:4189..1194:41DE): the rotation
    ///     <c>'a' + (Next() &amp; 3)</c> is drawn FIRST, then the variation <c>Next() % variations[type]</c>.
    ///     The code writes the type's two-letter code over both templates, the variation's tens and
    ///     ones digits at +4/+5 of the two-digit template, the ones digit at +4 of the one-digit
    ///     template (a 0 there becomes 1, 1194:03E4..1194:03E9) and the rotation at +6 and +5; a
    ///     variation above 9 takes the two-digit template.
    /// </summary>
    public static (string Name, int Variation, char Rotation) NameBlock(int type, ArenaGenerationTables tables,
        ArenaRandom random)
    {
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(random);
        return NameBlock(type, tables.BlockCodes, tables.BlockVariations, tables.BlockTemplateTwoDigit,
            tables.BlockTemplateOneDigit, random);
    }

    /// <summary><see cref="NameBlock(int, ArenaGenerationTables, ArenaRandom)" /> over explicit tables.</summary>
    public static (string Name, int Variation, char Rotation) NameBlock(int type, IReadOnlyList<string> codes,
        IReadOnlyList<ushort> variations, string twoDigitTemplate, string oneDigitTemplate, ArenaRandom random)
    {
        ArgumentNullException.ThrowIfNull(codes);
        ArgumentNullException.ThrowIfNull(variations);
        ArgumentNullException.ThrowIfNull(twoDigitTemplate);
        ArgumentNullException.ThrowIfNull(oneDigitTemplate);
        ArgumentNullException.ThrowIfNull(random);

        var code = codes[type];
        var rotation = (char)('a' + (random.Next() & 3));
        var variation = random.Next() % variations[type];
        var tens = (char)('0' + variation / 10);
        var ones = (char)('0' + variation % 10);

        char[] name;
        if (variation > 9)
        {
            name = twoDigitTemplate.ToCharArray();
            name[4] = tens;
            name[5] = ones;
            name[6] = rotation;
        }
        else
        {
            name = oneDigitTemplate.ToCharArray();
            name[4] = ones == '0' ? '1' : ones;
            name[5] = rotation;
        }

        name[0] = code[0];
        name[1] = code[1];
        return (new string(name), variation, rotation);
    }

    /// <summary>
    ///     The whole plan of a city: <see cref="MakePlan" />, then one name per placed cell in cell
    ///     order (cells 0 and 1 draw nothing, 1194:03A2 <c>sub si, 2; jl</c>). Block (r, c) of the
    ///     plan sits at plane row <c>startRow + 20r</c>, column <c>startColumn + 20c</c>
    ///     (1194:036A..1194:039A advance the start word by 0x28 bytes per block and 0x1400 per row).
    /// </summary>
    public static ArenaCityBlockPlan Plan(ArenaCityTemplate template, IReadOnlyList<int> reservedCells,
        ArenaGenerationTables tables, ArenaRandom random)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(tables);
        var dimension = template.Dimension;
        var cells = MakePlan(dimension, reservedCells, tables.BlockThresholds, random);
        var blocks = new ArenaCityBlock?[cells.Length];
        for (var i = 0; i < cells.Length; i++)
        {
            if (cells[i] < 2)
            {
                continue;
            }

            var type = cells[i] - 2;
            var (name, variation, rotation) = NameBlock(type, tables, random);
            var row = template.StartRow + BlockSize * (i / dimension);
            var column = template.StartColumn + BlockSize * (i % dimension);
            blocks[i] = new ArenaCityBlock(i, row, column, type, variation, rotation, name);
        }

        return new ArenaCityBlockPlan(dimension, cells, blocks);
    }

    private static void Place(byte[] plan, int cellCount, int type, ArenaRandom random)
    {
        if (plan.AsSpan(0, cellCount).IndexOf((byte)0) < 0)
        {
            throw new InvalidOperationException("The plan has no empty cell left; the game would loop forever here.");
        }

        while (true)
        {
            var cell = random.Next() % cellCount;
            if (plan[cell] < 1)
            {
                plan[cell] = (byte)(type + 2);
                return;
            }
        }
    }
}

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosGroundFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic ground worlds for the floor search and the wall sweep: <see cref="BosGroundFixture" /> tables appended to
///     the S1 PS2 world (<see cref="BosWorldFixture" />), so no production writer produces any byte of them.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Band" /> (the walk verifier's synthetic band, as its sweep was run through the shipped code): grid
///         origin (-1, -1), 2 x 2 cells of 160, every cell listing record 0; record 0 covers (-40, -32) to (120, 32), origin
///         (0, 0), the unit frame (cosine 32767, sine 0), a base height; its patch starts at sample column -10 and row -8,
///         40 x 16 samples, so sample corners stand every 4 units from x -40 to 116 and y -32 to 28. Every sample from
///         column 10 on (its corner at x 40 and beyond) is the band, at a given height and flag bits; every other is
///         height 0.
///     </para>
///     <para>
///         <see cref="EarlyOut" />: two records over the same 8 x 4 rectangle at the origin, listed by cell 3 in order;
///         record 0's patch holds heights 5 and 9 (sample columns 0 and 1, row 0), record 1's one sample 8. The stored
///         maxima (<c>+0x12</c>) are written as given, so they may be BELOW the highest sample, as 266 retail patches store.
///     </para>
///     <para>
///         <see cref="Stack" />: 64 records over one 1 x 1 flat patch of height 0 at the origin, rectangle (0, 0) to (4, 4),
///         record i with base i, all listed by cell 3 in index order.
///     </para>
/// </remarks>
internal static class BosGroundBandFixture
{
    /// <summary>The band's first sample column: its corner stands at x = 40.</summary>
    public const int BandColumn = 10;

    /// <summary>The world x of the band's first corners.</summary>
    public const float BandX = 4 * BandColumn;

    /// <summary>The band world (see the type remarks).</summary>
    /// <param name="height">The band's height (sample &gt;&gt; 4).</param>
    /// <param name="flags">The band samples' flag bits.</param>
    /// <param name="baseHeight">The record's base height, added to every sample.</param>
    /// <returns>The parsed world.</returns>
    public static BosWorldFile Band(int height, int flags = 0, short baseHeight = 0)
    {
        const int x0 = -10;
        const int y0 = -8;
        const int width = 40;
        const int rows = 16;
        var samples = new short[width * rows];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < width; column++)
            {
                samples[row * width + column] = x0 + column >= BandColumn ? Sample(height, flags) : Sample(0);
            }
        }

        return Parse(new Ground(-1, -1, 2, 2, [new Patch(x0, y0, width, rows, samples)],
            [new Record(-40, -32, 120, 32, 0, 0, 0, 0, baseHeight)], [[0], [0], [0], [0]]), "band");
    }

    /// <summary>The early-out world (see the type remarks).</summary>
    /// <param name="firstMaximum">The stored maximum of record 0's patch (its samples are 5 and 9).</param>
    /// <param name="secondMaximum">The stored maximum of record 1's patch (its sample is 8).</param>
    /// <returns>The parsed world.</returns>
    public static BosWorldFile EarlyOut(short firstMaximum, short secondMaximum)
    {
        var appended = Append(BosWorldFixture.Build(BosPlatform.Ps2).Bytes, new Ground(-1, -1, 2, 2,
        [
            new Patch(0, 0, 2, 1, [Sample(5), Sample(9)]),
            new Patch(0, 0, 1, 1, [Sample(8)])
        ],
        [
            new Record(0, 0, 8, 4, 0, 0, 0, 0, 0),
            new Record(0, 0, 8, 4, 1, 0, 0, 0, 0)
        ], [[], [], [], [0, 1]]));
        BinaryPrimitives.WriteInt16LittleEndian(appended.Section.AsSpan(appended.PatchOffsets[0] + 0x12), firstMaximum);
        BinaryPrimitives.WriteInt16LittleEndian(appended.Section.AsSpan(appended.PatchOffsets[1] + 0x12), secondMaximum);
        return BosWorldFile.Parse(appended.Section, BosPlatform.Ps2, "early-out");
    }

    /// <summary>The stacked world (see the type remarks).</summary>
    /// <returns>The parsed world.</returns>
    public static BosWorldFile Stack()
    {
        var records = Enumerable.Range(0, 64).Select(static i => new Record(0, 0, 4, 4, 0, 0, 0, 0, (short)i)).ToArray();
        return Parse(new Ground(-1, -1, 2, 2, [new Patch(0, 0, 1, 1, [Sample(0)])], records,
            [[], [], [], Enumerable.Range(0, 64).ToArray()]), "stack");
    }

    /// <summary>
    ///     A world with one raised sample: grid and record as <see cref="Band" />'s but a 20 x 16 patch (corners from x -40
    ///     to 36), every sample height 0 except column 1, row 0 (its corner at (4, 0)) at <paramref name="height" />.
    /// </summary>
    /// <param name="height">The raised sample's height.</param>
    /// <returns>The parsed world.</returns>
    public static BosWorldFile Raised(int height)
    {
        const int x0 = -10;
        const int y0 = -8;
        const int width = 20;
        const int rows = 16;
        var samples = new short[width * rows];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < width; column++)
            {
                samples[row * width + column] = x0 + column == 1 && y0 + row == 0 ? Sample(height) : Sample(0);
            }
        }

        return Parse(new Ground(-1, -1, 2, 2, [new Patch(x0, y0, width, rows, samples)],
            [new Record(-40, -32, 40, 32, 0, 0, 0, 0, 0)], [[0], [0], [0], [0]]), "raised");
    }

    private static BosWorldFile Parse(Ground ground, string name)
    {
        return BosWorldFile.Parse(Append(BosWorldFixture.Build(BosPlatform.Ps2).Bytes, ground).Section,
            BosPlatform.Ps2, name);
    }
}

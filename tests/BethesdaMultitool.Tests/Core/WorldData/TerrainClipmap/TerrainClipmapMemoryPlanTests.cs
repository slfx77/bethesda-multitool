using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Resources;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The clipmap's memory as pure numbers (design r2 3.1, 5.6; addendum B1 to B3, B10; part B, C1 and C2; Ours).
///     Literals: design 5.6's tables (textures 30 / 42 / 108 / 390 / 1,542 MiB, list bounds 16,257 / 27,521 / 72,577 /
///     265,089 / 1,051,521 entries, 0.6 and 40.1 MiB of lists a frame), the tree's ring constants (4 MiB minimum, 8
///     uploads a frame, 3 generations held: <c>GpuTerrainStagingRing12</c> with the pinned Shared commit's 2 frames in
///     flight) and the hand arithmetic in each comment.
/// </summary>
public sealed class TerrainClipmapMemoryPlanTests
{
    private const long Mib = 1024L * 1024L;

    private static readonly int[] Widths = [1024, 2048, 4096, 8192, 16384];

    // Design 5.6, "GPU textures, K2" column.
    private static readonly long[] TextureMib = [30, 42, 108, 390, 1542];

    // Design 5.6, "List bound (entries)".
    private static readonly int[] ListEntries = [16257, 27521, 72577, 265089, 1051521];

    // Rows a band at each width: 57,856 / pitch (2,048, 4,096, 8,192, 16,384, 32,768).
    private static readonly int[] Rows = [28, 14, 7, 3, 1];

    // Halving 64 cells with the policy's floor 4 (addendum B10): 32, 16, 8, 4 cells.
    private static readonly int[] SteppedWidths = [8192, 4096, 2048, 1024];

    /// <summary>
    ///     Textures and lists per level-0 width are design 5.6's: e.g. 2,048: 3 x 2 x 2,048^2 = 25,165,824 + 3 levels
    ///     x 6,291,456 = 44,040,192 = 42 MiB; 128^2 + 2 x 4,096 + 2,945 = 27,521 entries. One list is 4 bytes an entry
    ///     (65,028 at 1,024), ten alive at once (5 passes x 2 frames): 650,280 bytes (0.6 MiB) and 42,060,840 (40.1
    ///     MiB). Near misses: level 1 counted at 2,048 (48 MiB); holes not subtracted at 1,024 (19,329 entries, e3's
    ///     printed bound).
    /// </summary>
    [Fact]
    public void TexturesAndLists_PerWidth_AreDesign56s()
    {
        for (var i = 0; i < Widths.Length; i++)
        {
            Assert.Equal(TextureMib[i] * Mib, TerrainClipmapMemoryPlan.LevelTextureBytes(Widths[i]));
            Assert.Equal(ListEntries[i], TerrainClipmapMemoryPlan.InstanceListEntries(Widths[i]));
            Assert.Equal(4L * ListEntries[i], TerrainClipmapMemoryPlan.InstanceListBytes(Widths[i]));
        }

        Assert.Equal(650_280, TerrainClipmapMemoryPlan.InstanceListSetBytes(1024));
        Assert.Equal(42_060_840, TerrainClipmapMemoryPlan.InstanceListSetBytes(16384));
    }

    /// <summary>
    ///     Bands fit the MINIMUM ring (addendum B3.2, B3.3; part B, C1): the band limit is 4,194,304 / (8 x 3) =
    ///     174,762; a plane's share (174,762 - 511) / 3 = 58,083, down to a multiple of 512: 57,856, so 28 rows at
    ///     1,024 texels (pitch 2,048), 14 at 2,048, 7 at 4,096, 3 at 8,192, 1 at 16,384 (pitch 32,768: never 0), 226 at
    ///     128 or 1 (pitch 256), 113 at 129 to 256 (pitch 512), 37 at 768. The largest reservation is 511 + 3 x
    ///     57,856 = 174,079 (128 texels at 226 rows, or 256 at 113). Near misses: one row more at 1,024 (511 + 3 x
    ///     59,392 = 178,687, past the limit); rows unpitched (129 texels would hold 224, not 113); the maximum ring's
    ///     limit (1,398,101, 227 rows at 1,024).
    /// </summary>
    [Fact]
    public void Bands_FitTheMinimumRing()
    {
        Assert.Equal(174_762, TerrainClipmapMemoryPlan.BandBytesLimit);
        Assert.Equal(Rows, Widths.Select(TerrainClipmapMemoryPlan.RowsPerBand).ToArray());
        Assert.Equal(226, TerrainClipmapMemoryPlan.RowsPerBand(128));
        Assert.Equal(226, TerrainClipmapMemoryPlan.RowsPerBand(1));
        Assert.Equal(113, TerrainClipmapMemoryPlan.RowsPerBand(129));
        Assert.Equal(37, TerrainClipmapMemoryPlan.RowsPerBand(768));
        Assert.Equal(512, TerrainClipmapMemoryPlan.RowPitchBytes(129));
        Assert.Equal(172_543, TerrainClipmapMemoryPlan.BandStagingBytes(1024, 28));
        Assert.Equal(178_687, TerrainClipmapMemoryPlan.BandStagingBytes(1024, 29));
        Assert.Equal(174_079, TerrainClipmapMemoryPlan.RingPlanningRequestBytes);
        Assert.Equal(174_079, TerrainClipmapMemoryPlan.BandStagingBytes(128, 226));
        Assert.Equal(174_079, TerrainClipmapMemoryPlan.BandStagingBytes(256, 113));
        Assert.Equal(1_398_101, TerrainClipmapMemoryPlan.RingBytesPerFrame);
        foreach (var width in Widths)
        {
            var rows = TerrainClipmapMemoryPlan.RowsPerBand(width);
            Assert.True(rows >= 1);
            Assert.True(TerrainClipmapMemoryPlan.BandStagingBytes(width, rows) <=
                        TerrainClipmapMemoryPlan.RingPlanningRequestBytes);
            Assert.True(TerrainClipmapMemoryPlan.BandStagingBytes(width, rows + 1) >
                        TerrainClipmapMemoryPlan.BandBytesLimit);
        }
    }

    /// <summary>
    ///     Part B, section 1 ("include the minimum staging ring in the initial floor bootstrap"): the ring planned
    ///     from the bootstrap's first request is exactly the minimum: 174,079 x 24 = 4,177,896, clamped up to
    ///     4,194,304. Near miss: a request sized from MaxCapacityBytes (33,554,432 / 24 -> request 1,396,735, ring
    ///     33,521,640: about 28 MiB more in the always-charged floor).
    /// </summary>
    [Fact]
    public void FloorRing_IsTheMinimumRing()
    {
        Assert.Equal(GpuTerrainStagingRing12.MinCapacityBytes,
            GpuTerrainStagingRing12.PlanCapacityBytes(TerrainClipmapMemoryPlan.RingPlanningRequestBytes));
        Assert.Equal(4_194_304, TerrainClipmapMemoryPlan.RingCapacityBytes);
        Assert.Equal(33_521_640, GpuTerrainStagingRing12.PlanCapacityBytes(1_396_735));
    }

    /// <summary>
    ///     Part B, C1: the floor is the game-width set plus the minimum ring. Appalachia (201 x 201 cells, one texture
    ///     set): textures 31,457,280 + quadrant map 402 x 402 x 4 = 646,416 + table 32 + lists 650,280 = 32,754,008,
    ///     plus the ring's 4,194,304 = 36,948,312. Near misses: a floor without the ring (32,754,008); the maximum ring
    ///     (66,275,648).
    /// </summary>
    [Fact]
    public void Floor_IsTheGameWidthSetAndTheRing()
    {
        Assert.Equal(646_416, TerrainClipmapMemoryPlan.QuadrantMapBytes(201, 201));
        Assert.Equal(32, TerrainClipmapMemoryPlan.TextureSetTableBytes(1));
        Assert.Equal(32_754_008, TerrainClipmapMemoryPlan.GameWidthSetBytes(201, 201, 1));
        Assert.Equal(36_948_312, TerrainClipmapMemoryPlan.FloorBytes(201, 201, 1));
        var withoutRing = TerrainClipmapMemoryPlan.GameWidthSetBytes(201, 201, 1);
        Assert.Equal(withoutRing + TerrainClipmapMemoryPlan.RingCapacityBytes,
            TerrainClipmapMemoryPlan.FloorBytes(201, 201, 1));
    }

    /// <summary>
    ///     Part B, C2: above the game's width both sets are counted, the kept game-width floor and the wider set. At
    ///     2,048: 36,948,312 + 44,040,192 + 27,521 x 40 (1,100,840) = 82,089,344; at 1,024 the total is the floor.
    ///     Near miss: a wider width that forgets the kept set (45,141,032 with no floor, or 49,335,336 with the ring
    ///     alone).
    /// </summary>
    [Fact]
    public void AboveTheGamesWidth_BothSetsAreCounted()
    {
        Assert.Equal(0, TerrainClipmapMemoryPlan.WiderSetBytes(1024));
        Assert.Equal(45_141_032, TerrainClipmapMemoryPlan.WiderSetBytes(2048));
        Assert.Equal(82_089_344, TerrainClipmapMemoryPlan.TotalBytes(2048, 201, 201, 1));
        Assert.Equal(TerrainClipmapMemoryPlan.FloorBytes(201, 201, 1), TerrainClipmapMemoryPlan.TotalBytes(1024, 201,
            201, 1));
    }

    /// <summary>
    ///     The Ground detail cells (addendum B10, C1): W0 / 256, so 1,024 is 4 cells and 16,384 is 64. The real
    ///     <c>FullDetailMemoryPolicy</c> with the plan's floor and step, starting at 64 cells and told each live frame
    ///     that the budget is unreachable, steps 32, 16, 8, 4 and stops; each value maps to the row's width exactly.
    ///     Near misses: a step of 2 cells (62 cells, no row width) or a floor of 1 (a fifth step).
    /// </summary>
    [Fact]
    public void GroundMemoryStep_HalvesToTheRowsWidths()
    {
        var policy = new FullDetailMemoryPolicy(64f, TerrainClipmapMemoryPlan.GroundMemoryMinimumCells,
            TerrainClipmapMemoryPlan.GroundMemoryStep);
        var widths = new List<int>();
        while (policy.Observe(VramPressureZone.Inert, VramPressureZone.Inert, policy.DemandRevision, true, true,
                   false))
        {
            widths.Add(TerrainClipmapMemoryPlan.Level0WidthFromCells(policy.EffectiveCells));
            Assert.True(widths.Count <= 4);
        }

        Assert.Equal(SteppedWidths, widths.ToArray());
        Assert.Equal(4f, TerrainClipmapMemoryPlan.CellsFromLevel0Width(1024));
        Assert.Equal(64f, TerrainClipmapMemoryPlan.CellsFromLevel0Width(16384));
        Assert.Equal(16384, TerrainClipmapMemoryPlan.Level0WidthFromCells(64f));
        Assert.Equal(1024, TerrainClipmapMemoryPlan.Level0WidthFromCells(5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapMemoryPlan.Level0WidthFromCells(3.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapMemoryPlan.Level0WidthFromCells(65f));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapMemoryPlan.LevelTextureBytes(3072));
    }
}

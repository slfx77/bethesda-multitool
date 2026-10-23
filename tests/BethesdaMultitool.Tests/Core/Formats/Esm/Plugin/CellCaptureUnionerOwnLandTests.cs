using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Cell;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin;

/// <summary>
///     A cell of a WRLD PNAM bit 0 child keeps its own LAND in <see cref="CellRecord.OwnLandHeightmap" /> and
///     <see cref="CellRecord.OwnLandVisualData" /> beside the parent's it draws
///     (TestOutput/pnam-parent-terrain-20261022). Repeated captures of one cell must union those too, or the
///     planner, seeing no own LAND, refuses the drawn parent's terrain and loses the cell's own.
/// </summary>
public class CellCaptureUnionerOwnLandTests
{
    private const uint CellId = 0x0010B901;
    private const uint ParentCellId = 0x00000C27;

    [Fact]
    public void Union_KeepsASecondaryCapturesOwnLandBesideThePrimarysDrawnTerrain()
    {
        // Near miss: `primary with { ... }` without the two lines keeps the primary's null OwnLand*.
        var drawn = Heightmap(9, ParentCellId);
        var own = Heightmap(7, CellId);
        var ownVisuals = new LandVisualData { SourceParentCellFormId = CellId };
        var first = new CellRecord { FormId = CellId, Heightmap = drawn };
        var second = first with { OwnLandHeightmap = own, OwnLandVisualData = ownVisuals };

        var merged = Assert.Single(CellCaptureUnioner.Union([first, second]).Cells);

        Assert.Same(drawn, merged.Heightmap);
        Assert.Same(own, merged.OwnLandHeightmap);
        Assert.Same(ownVisuals, merged.OwnLandVisualData);
    }

    [Fact]
    public void Union_PrefersThePrimarysOwnLand()
    {
        var primaryOwn = Heightmap(7, CellId);
        var first = new CellRecord { FormId = CellId, OwnLandHeightmap = primaryOwn };
        var second = first with { OwnLandHeightmap = Heightmap(8, CellId) };

        var merged = Assert.Single(CellCaptureUnioner.Union([first, second]).Cells);

        Assert.Same(primaryOwn, merged.OwnLandHeightmap);
    }

    [Fact]
    public void Union_TakesASecondaryCapturesLandHideFlags()
    {
        // XCLC byte 8 is record data the planner writes back (CellEncoder); a capture without it must not hide
        // another capture's.
        var first = new CellRecord { FormId = CellId };
        var second = first with { LandHideFlags = 0x05 };

        var merged = Assert.Single(CellCaptureUnioner.Union([first, second]).Cells);

        Assert.Equal((byte)0x05, merged.LandHideFlags);
    }

    private static LandHeightmap Heightmap(sbyte value, uint sourceParentCellFormId)
    {
        return new LandHeightmap
        {
            HeightOffset = 100f,
            HeightDeltas = Enumerable.Repeat(value, 33 * 33).ToArray(),
            SourceParentCellFormId = sourceParentCellFormId
        };
    }
}

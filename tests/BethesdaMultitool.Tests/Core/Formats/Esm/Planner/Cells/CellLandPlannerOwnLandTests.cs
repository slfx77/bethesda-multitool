using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Planner.Catalog;
using BethesdaMultitool.Core.Formats.Esm.Planner.Cells;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Planner.Cells;

/// <summary>
///     A Fallout 3, New Vegas or Skyrim child worldspace with WRLD PNAM bit 0 draws its parent's LAND, so the parse
///     sets the cell's own LAND aside in <see cref="CellRecord.OwnLandHeightmap" /> and
///     <see cref="CellRecord.OwnLandVisualData" /> and points <see cref="CellRecord.Heightmap" /> and
///     <see cref="CellRecord.LandVisualData" /> at the parent cell's (TestOutput/pnam-parent-terrain-20261022). A
///     LAND emitted for the cell must still be its own.
/// </summary>
public sealed class CellLandPlannerOwnLandTests
{
    private const uint ChildCellId = 0x0010B901;
    private const uint ParentCellId = 0x00000C27;

    [Fact]
    public void OwnLandSetAside_EmitsTheOwnHeightsAndVisualData()
    {
        var own = Heightmap(7, ChildCellId);
        var cell = Exterior() with
        {
            Heightmap = Heightmap(9, ParentCellId),
            LandVisualData = Visuals(2, ParentCellId),
            OwnLandHeightmap = own,
            OwnLandVisualData = Visuals(1, ChildCellId)
        };

        var result = CellLandPlanner.DecideAll([Entry(cell)]);

        var decision = Assert.Single(result.DecisionsByCellSourceFormId.Values);
        Assert.Same(own, decision.Heightmap);
        var visuals = decision.VisualData;
        Assert.NotNull(visuals);
        Assert.Equal(Enumerable.Repeat((byte)1, 33 * 33 * 3).ToArray(), visuals.VertexColors);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void OwnLandWithoutVisualData_EmitsNoneRatherThanTheParents()
    {
        // Near miss: falling back to LandVisualData would pick the parent's and drop it with a
        // land.visual-data-parent-mismatch warning, or (without the provenance check) emit the parent's layers.
        var own = Heightmap(7, ChildCellId);
        var cell = Exterior() with
        {
            Heightmap = Heightmap(9, ParentCellId),
            LandVisualData = Visuals(2, ParentCellId),
            OwnLandHeightmap = own
        };

        var result = CellLandPlanner.DecideAll([Entry(cell)]);

        var decision = Assert.Single(result.DecisionsByCellSourceFormId.Values);
        Assert.Same(own, decision.Heightmap);
        Assert.Null(decision.VisualData);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void LandlessCellDrawingTheParentsLand_EmitsNoLand()
    {
        // Control: with nothing set aside the cell has no LAND of its own; the parent's heights are refused by
        // their provenance stamp, as for a TES4 cell that borrows its parent's terrain.
        var cell = Exterior() with
        {
            Heightmap = Heightmap(9, ParentCellId),
            LandVisualData = Visuals(2, ParentCellId)
        };

        var result = CellLandPlanner.DecideAll([Entry(cell)]);

        Assert.Empty(result.DecisionsByCellSourceFormId);
        Assert.Equal("land.captured-heightmap-parent-mismatch", Assert.Single(result.Diagnostics).Code);
    }

    [Theory]
    [InlineData(LandHeightmapOrigin.EngineDefaultRemapped)]
    [InlineData(LandHeightmapOrigin.EngineDefaultNoLand)]
    [InlineData(LandHeightmapOrigin.EngineDefaultNoHeights)]
    internal void EngineFlatDefault_IsNeverEmittedAsTheCellsLand(LandHeightmapOrigin origin)
    {
        // Where a PNAM bit 0 child's source has no LAND, or a cell of a world that does not remap has no LAND or a
        // LAND without VHGT, the parse gives the cell CreateLandscape's flat grid, marked by its origin. The planner
        // plans no LAND from it and raises no provenance diagnostic: the grid is the engine's, not a captured LAND
        // whose source went wrong (near misses: emitting a LAND the master never had, or warning on every plane).
        var cell = Exterior() with
        {
            Heightmap = new LandHeightmap
            {
                HeightOffset = -256f, HeightDeltas = new sbyte[33 * 33], Origin = origin
            }
        };

        var result = CellLandPlanner.DecideAll([Entry(cell)]);

        Assert.Empty(result.DecisionsByCellSourceFormId);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void UnstampedRecordHeights_AreRefusedWithTheProvenanceDiagnostic()
    {
        // Control for the plane above: the same flat heights read from a LAND record but carrying no provenance stamp
        // are a captured LAND whose parent is unknown, refused with the diagnostic as before.
        var cell = Exterior() with
        {
            Heightmap = new LandHeightmap { HeightOffset = -256f, HeightDeltas = new sbyte[33 * 33] }
        };

        var result = CellLandPlanner.DecideAll([Entry(cell)]);

        Assert.Empty(result.DecisionsByCellSourceFormId);
        Assert.Equal("land.captured-heightmap-parent-mismatch", Assert.Single(result.Diagnostics).Code);
    }

    private static CellRecord Exterior()
    {
        return new CellRecord
        {
            FormId = ChildCellId,
            WorldspaceFormId = 0x000A0C2B,
            GridX = 3,
            GridY = -4
        };
    }

    private static CellCatalogEntry Entry(CellRecord cell)
    {
        return new CellCatalogEntry
        {
            CellFormId = cell.FormId,
            Source = SourceKind.DmpNew,
            DmpModel = cell
        };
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

    private static LandVisualData Visuals(byte color, uint sourceParentCellFormId)
    {
        return new LandVisualData
        {
            VertexColors = Enumerable.Repeat(color, 33 * 33 * 3).ToArray(),
            SourceParentCellFormId = sourceParentCellFormId
        };
    }
}

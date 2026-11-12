using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using BethesdaMultitool.Tests.Core.WorldData.ObjectLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The block-size to file-level map (FO76-TERRLOD T2, H2: node L draws BTD level log2(L) - 1; Inferred, Open, owner
///     call 8.4, SA-2) and the patch key built on it: 2 x 2 patches of 129 x 129 vertices a node, each L / 2 cells wide.
/// </summary>
public sealed class TerrainLodPatchKeyTests
{
    /// <summary>
    ///     L4, L8, L16 and L32 draw levels 1, 2, 3 and 4: spacing 64, 128, 256 and 512, patches of 2, 4, 8 and 16 cells.
    ///     Near miss: H1 itself (log2(L)) gives 2 for L4, failing this pin.
    /// </summary>
    [Theory]
    [InlineData(4, 1, 64, 2)]
    [InlineData(8, 2, 128, 4)]
    [InlineData(16, 3, 256, 8)]
    [InlineData(32, 4, 512, 16)]
    public void BtdLevelForNode_IsLog2LessOne(int nodeLevel, int btdLevel, int spacing, int cellsPerSide)
    {
        Assert.Equal(btdLevel, TerrainLodPatchKey.BtdLevelForNode(nodeLevel));
        var key = new TerrainLodPatchKey(btdLevel, 0, 0);
        Assert.Equal(spacing, key.Spacing);
        Assert.Equal(cellsPerSide, key.CellsPerSide);
        Assert.Equal(spacing, key.Grid(4096f).Spacing);
        Assert.Equal(nodeLevel, 2 * key.CellsPerSide);
    }

    /// <summary>
    ///     No node level ever maps above the file's coarsest level 4: L32 is 4, not H1's 5, a level the file does not
    ///     store. L64 (a node level the reader accepts) would need level 5 and throws, naming T2; so does anything that is
    ///     not a node level.
    /// </summary>
    [Fact]
    public void BtdLevelForNode_NeverPassesTheCoarsestStoredLevel()
    {
        Assert.Equal(4, TerrainLodPatchKey.BtdLevelForNode(32));
        Assert.Equal(TerrainLodPatchKey.CoarsestBtdLevel, TerrainLodPatchKey.BtdLevelForNode(32));
        Assert.Equal(4, TerrainLodPatchKey.CoarsestBtdLevel);
        for (var level = ObjectLodSettings.SmallestLevel; level <= 32; level *= 2)
        {
            Assert.InRange(TerrainLodPatchKey.BtdLevelForNode(level), TerrainLodPatchKey.FinestBtdLevel,
                TerrainLodPatchKey.CoarsestBtdLevel);
        }

        var tooCoarse = Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodPatchKey.BtdLevelForNode(64));
        Assert.Contains("T2", tooCoarse.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodPatchKey.BtdLevelForNode(512));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodPatchKey.BtdLevelForNode(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodPatchKey.BtdLevelForNode(12));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodPatchKey.BtdLevelForNode(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodPatchKey.BtdLevelForNode(-8));
    }

    /// <summary>
    ///     A node's patches are its 2 x 2 quarters, SW, SE, NW, NE, at the node's level map (near miss: one patch a node,
    ///     H1's layout, or the quarters in another order).
    /// </summary>
    [Fact]
    public void PatchesOf_GivesTheFourQuartersSouthWestFirst()
    {
        Assert.Equal(
        [
            new TerrainLodPatchKey(2, -190, -221), new TerrainLodPatchKey(2, -186, -221),
            new TerrainLodPatchKey(2, -190, -217), new TerrainLodPatchKey(2, -186, -217)
        ], TerrainLodPatchKey.PatchesOf(new ObjectLodBlockKey(8, -190, -221)));
        Assert.Equal(
        [
            new TerrainLodPatchKey(4, -190, -221), new TerrainLodPatchKey(4, -174, -221),
            new TerrainLodPatchKey(4, -190, -205), new TerrainLodPatchKey(4, -174, -205)
        ], TerrainLodPatchKey.PatchesOf(new ObjectLodBlockKey(32, -190, -221)));
        Assert.Equal(
        [
            new TerrainLodPatchKey(1, 6, 10), new TerrainLodPatchKey(1, 8, 10),
            new TerrainLodPatchKey(1, 6, 12), new TerrainLodPatchKey(1, 8, 12)
        ], TerrainLodPatchKey.PatchesOf(new ObjectLodBlockKey(4, 6, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainLodPatchKey.PatchesOf(new ObjectLodBlockKey(64, 0, 0)));
    }

    /// <summary>
    ///     The grid: origin (SwCellX x cs, SwCellY x cs), spacing cs / (128 &gt;&gt; level), 129 vertices; its last vertex
    ///     is the patch's NE corner, (SwCellX + CellsPerSide) x cs (near miss: spacing cs / 128 &lt;&lt; level, or 128
    ///     vertices, misses the corner).
    /// </summary>
    [Fact]
    public void Grid_SpansThePatchExactly()
    {
        var key = new TerrainLodPatchKey(3, 16, -8);
        var grid = key.Grid(4096f);
        Assert.Equal(new TerrainCellGrid(65_536f, -32_768f, 256f, 129), grid);
        Assert.Equal(TerrainLodPatchKey.GridSize, grid.GridSize);
        Assert.Equal(new Vector3(98_304f, 0f, 7f), grid.PositionOf(grid.VertexCount - 1, 7f));
        Assert.True(grid.IsExactlyReconstructible());

        var level1 = new TerrainLodPatchKey(1, -100, 100).Grid(4096f);
        Assert.Equal(new TerrainCellGrid(-409_600f, 409_600f, 64f, 129), level1);
        Assert.Equal(new Vector3(-401_408f, 417_792f, 0f), level1.PositionOf(level1.VertexCount - 1, 0f));
    }

    /// <summary>
    ///     The cache key (SwCellX, SwCellY x 8 + level) is distinct for every patch of every node of the Appalachia grid
    ///     ((-190, -221), 512 cells, levels 4 to 32): 65,536 + 16,384 + 4,096 + 1,024 = 87,040 patches, 87,040 keys. The
    ///     control: the naive key (SwCellX, SwCellY + level) collides on the same set (a level-1 patch two cells north of a
    ///     level-3 patch's SW cell, at the same X, gets the same naive key), so the test can tell the two apart.
    /// </summary>
    [Fact]
    public void CacheKey_IsDistinctOverTheAppalachiaGrid()
    {
        Assert.True(ObjectLodSettings.TryParse(ObjectLodTestFixtures.AppalachiaLod, out var settings, out var refusal),
            refusal);
        var patches = new HashSet<TerrainLodPatchKey>();
        var keys = new HashSet<(int X, int Y)>();
        var naive = new HashSet<(int X, int Y)>();
        for (var level = settings.MinLevel; level <= settings.MaxLevel; level *= 2)
        {
            for (var x = 0; x < settings.GridCells; x += level)
            {
                for (var y = 0; y < settings.GridCells; y += level)
                {
                    foreach (var patch in TerrainLodPatchKey.PatchesOf(
                                 new ObjectLodBlockKey(level, settings.SwX + x, settings.SwY + y)))
                    {
                        patches.Add(patch);
                        keys.Add(patch.CacheKey);
                        naive.Add((patch.SwCellX, patch.SwCellY + patch.BtdLevel));
                    }
                }
            }
        }

        Assert.Equal(87_040, patches.Count);
        Assert.Equal(patches.Count, keys.Count);
        Assert.True(naive.Count < patches.Count);
        Assert.Equal((-190, -221 * 8 + 1), new TerrainLodPatchKey(1, -190, -221).CacheKey);
    }
}

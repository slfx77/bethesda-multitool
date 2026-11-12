using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using BethesdaMultitool.Tests.Core.WorldData.ObjectLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The terrain LOD selection (FO76-TERRLOD T1: Fallout 4 1.10.155's <c>ShouldSplitTerrain</c> and
///     <c>ShouldLoadBlock</c> in float32, Read-FO4, Inferred for Fallout 76, SA-1) on a synthetic 64-cell <c>.lod</c> grid
///     at origin (0, 0) with levels 4 to 32, written by <see cref="ObjectLodTestFixtures.Lod" />. The float32 figures are
///     worked out by hand from the read operation order (fo4_should.txt:66-122).
/// </summary>
public sealed class TerrainLodSelectionTests
{
    /// <summary>The float32 split value of every L32 node: (0.75 x sqrt(65,536² + 65,536²))² rounded at each step.</summary>
    private const float L32SplitSquared = 4_831_837_696f;

    /// <summary>The float32 split value of every L8 node: (0.75 x sqrt(16,384² + 16,384²))² rounded at each step.</summary>
    private const float L8SplitSquared = 301_989_856f;

    private static readonly ObjectLodSettings Grid = ParseLod(ObjectLodTestFixtures.Lod(0, 0, 64, 4, 32));

    private static readonly TerrainLodExtent WholeGrid = new(0, 0, 63, 63);

    /// <summary>
    ///     A camera 75,000 units west of the L32 (0, 0) square (range² 5,624,999,936 in float32): the terrain rule keeps
    ///     L32, since its split distance is 0.75 x the half diagonal, 69,511 &lt; 75,000. Near miss: the object rule
    ///     (fBlockLevel2Distance 83,232 &gt; 75,000) splits the same node, and the object selection over the same grid does
    ///     not hold it.
    /// </summary>
    [Fact]
    public void Select_KeepsL32WhereTheObjectRuleSplits()
    {
        var camera = new Vector2(-75_000f, 65_536f);
        var range = ObjectLodSelection.RangeSquared(new ObjectLodBlockKey(32, 0, 0), camera, 4096f);
        Assert.Equal(5_624_999_936f, range);

        var result = TerrainLodSelection.Select(Grid, WholeGrid, camera, ObjectLodDistanceSettings.Default);
        Assert.Equal([new ObjectLodBlockKey(32, 0, 0), new ObjectLodBlockKey(32, 0, 32)], result.Selected);
        Assert.Equal(4, result.NodeVisits);
        Assert.Equal(2, result.CountAt(32));
        Assert.Equal(0, result.CountAt(16));

        Assert.False(TerrainLodSelection.ShouldSplitTerrain(new ObjectLodBlockKey(32, 0, 0), 4, range, 0.75f, 4096f));
        Assert.True(ObjectLodSelection.ShouldSplit(32, 4, range, ObjectLodDistanceSettings.Default, 1f));
        var objects = ObjectLodSelection.Select(Grid, EveryBlock(Grid), camera, ObjectLodDistanceSettings.Default);
        Assert.DoesNotContain(new ObjectLodBlockKey(32, 0, 0), objects.Selected);
        Assert.Contains(new ObjectLodBlockKey(16, 0, 0), objects.Selected);
    }

    /// <summary>
    ///     The split is strict at the float32 value: L32 at range² 4,831,837,696 does not split, one float32 step lower it
    ///     does. Near miss: a double model's split value is 4,831,838,208.000001, which splits at 4,831,837,696. The same at
    ///     L8 on the Appalachia origin (-190, -221): 301,989,856 against the double 301,989,888. The multiplier is read:
    ///     at 1.0 the split value is 2^33 and the same range splits.
    /// </summary>
    [Fact]
    public void ShouldSplitTerrain_IsStrictAtTheFloat32Value()
    {
        var l32 = new ObjectLodBlockKey(32, 0, 0);
        Assert.False(TerrainLodSelection.ShouldSplitTerrain(l32, 4, L32SplitSquared, 0.75f, 4096f));
        Assert.True(TerrainLodSelection.ShouldSplitTerrain(l32, 4, MathF.BitDecrement(L32SplitSquared), 0.75f, 4096f));
        var doubleL32 = 0.75 * Math.Sqrt(2.0 * 65_536.0 * 65_536.0);
        Assert.True(doubleL32 * doubleL32 > L32SplitSquared);
        Assert.True(TerrainLodSelection.ShouldSplitTerrain(l32, 4, L32SplitSquared, 1f, 4096f));

        var l8 = new ObjectLodBlockKey(8, -190, -221);
        Assert.False(TerrainLodSelection.ShouldSplitTerrain(l8, 4, L8SplitSquared, 0.75f, 4096f));
        Assert.True(TerrainLodSelection.ShouldSplitTerrain(l8, 4, MathF.BitDecrement(L8SplitSquared), 0.75f, 4096f));
        var doubleL8 = 0.75 * Math.Sqrt(2.0 * 16_384.0 * 16_384.0);
        Assert.True(doubleL8 * doubleL8 > L8SplitSquared);

        Assert.False(TerrainLodSelection.ShouldSplitTerrain(l32, 4, float.NaN, 0.75f, 4096f));
    }

    /// <summary>
    ///     The same strict edge through the walk: a camera 69,511.421875 units west of L32 (0, 0) gives range² exactly the
    ///     split value and keeps L32; one float32 step closer splits it into its four L16 children (none of which splits).
    ///     A custom multiplier of 1.0 in the distance settings splits at the exact edge too (the walk reads
    ///     fSplitDistanceMult, not a constant).
    /// </summary>
    [Fact]
    public void Select_SplitsOnlyBelowTheFloat32Edge()
    {
        var edge = new Vector2(-69_511.421875f, 65_536f);
        Assert.Equal(L32SplitSquared, ObjectLodSelection.RangeSquared(new ObjectLodBlockKey(32, 0, 0), edge, 4096f));
        var atEdge = TerrainLodSelection.Select(Grid, WholeGrid, edge, ObjectLodDistanceSettings.Default);
        Assert.Equal([new ObjectLodBlockKey(32, 0, 0), new ObjectLodBlockKey(32, 0, 32)], atEdge.Selected);

        var closer = TerrainLodSelection.Select(Grid, WholeGrid, new Vector2(MathF.BitIncrement(edge.X), edge.Y),
            ObjectLodDistanceSettings.Default);
        Assert.Equal(
        [
            new ObjectLodBlockKey(16, 0, 0), new ObjectLodBlockKey(16, 16, 0), new ObjectLodBlockKey(16, 0, 16),
            new ObjectLodBlockKey(16, 16, 16), new ObjectLodBlockKey(32, 0, 32)
        ], closer.Selected);
        Assert.Equal(8, closer.NodeVisits);

        var unitMultiplier = ObjectLodDistanceSettings.Default with { SplitDistanceMultiplier = 1f };
        var widened = TerrainLodSelection.Select(Grid, WholeGrid, edge, unitMultiplier);
        Assert.DoesNotContain(new ObjectLodBlockKey(32, 0, 0), widened.Selected);
        Assert.Contains(new ObjectLodBlockKey(16, 0, 0), widened.Selected);
    }

    /// <summary>
    ///     The minimum level never splits, even at range 0, while one level up splits there (near miss: no minimum-level
    ///     test). Through the walk, a camera inside the grid selects the minimum-level node under it and nothing finer.
    /// </summary>
    [Fact]
    public void Select_NeverSplitsTheMinimumLevel()
    {
        Assert.False(TerrainLodSelection.ShouldSplitTerrain(new ObjectLodBlockKey(4, 0, 0), 4, 0f, 0.75f, 4096f));
        Assert.True(TerrainLodSelection.ShouldSplitTerrain(new ObjectLodBlockKey(8, 0, 0), 4, 0f, 0.75f, 4096f));
        Assert.False(TerrainLodSelection.ShouldSplitTerrain(new ObjectLodBlockKey(8, 0, 0), 8, 0f, 0.75f, 4096f));

        var inside = TerrainLodSelection.Select(Grid, WholeGrid, new Vector2(100f, 100f),
            ObjectLodDistanceSettings.Default);
        Assert.Contains(new ObjectLodBlockKey(4, 0, 0), inside.Selected);
        Assert.DoesNotContain(inside.Selected, key => key.Level < 4);

        var minimumEight = ParseLod(ObjectLodTestFixtures.Lod(0, 0, 64, 8, 32));
        var atEight = TerrainLodSelection.Select(minimumEight, WholeGrid, new Vector2(100f, 100f),
            ObjectLodDistanceSettings.Default);
        Assert.Contains(new ObjectLodBlockKey(8, 0, 0), atEight.Selected);
        Assert.DoesNotContain(atEight.Selected, key => key.Level < 8);
    }

    /// <summary>
    ///     ShouldLoadBlock (shared with objects): a root 161,232 units away has range² = Max² and is dropped (strict &gt;);
    ///     one float32 step closer it loads and, far beyond its split distance, is selected unsplit.
    /// </summary>
    [Fact]
    public void Select_DropsAtTheMaximumDistance()
    {
        var far = TerrainLodSelection.Select(Grid, WholeGrid, new Vector2(-161_232f, 65_536f),
            ObjectLodDistanceSettings.Default);
        Assert.Empty(far.Selected);
        var near = TerrainLodSelection.Select(Grid, WholeGrid, new Vector2(MathF.BitIncrement(-161_232f), 65_536f),
            ObjectLodDistanceSettings.Default);
        Assert.Equal(new ObjectLodBlockKey(32, 0, 0), Assert.Single(near.Selected));
    }

    /// <summary>
    ///     A node is selected only when its square meets the extent (inclusive bounds): with the camera of the first test,
    ///     an extent ending at cell row 31 drops L32 (0, 32), one ending at row 32 keeps it (near miss: an exclusive upper
    ///     bound drops it), and an extent west of the grid selects nothing.
    /// </summary>
    [Fact]
    public void Select_KeepsOnlyNodesThatMeetTheExtent()
    {
        var camera = new Vector2(-75_000f, 65_536f);
        var d = ObjectLodDistanceSettings.Default;
        Assert.Equal([new ObjectLodBlockKey(32, 0, 0)],
            TerrainLodSelection.Select(Grid, new TerrainLodExtent(0, 0, 63, 31), camera, d).Selected);
        Assert.Equal([new ObjectLodBlockKey(32, 0, 0), new ObjectLodBlockKey(32, 0, 32)],
            TerrainLodSelection.Select(Grid, new TerrainLodExtent(0, 0, 63, 32), camera, d).Selected);
        Assert.Empty(TerrainLodSelection.Select(Grid, new TerrainLodExtent(-10, 0, -1, 63), camera, d).Selected);
        Assert.Equal([new ObjectLodBlockKey(32, 0, 0)],
            TerrainLodSelection.Select(Grid, new TerrainLodExtent(-5, -5, 0, 0), camera, d).Selected);
    }

    /// <summary>The extent's two tests at their inclusive edges (a cell, and a node square of L cells).</summary>
    [Fact]
    public void Extent_IsInclusiveOnBothEnds()
    {
        var extent = new TerrainLodExtent(-100, -100, 100, 100);
        Assert.True(extent.Contains(-100, 100));
        Assert.True(extent.Contains(100, -100));
        Assert.False(extent.Contains(101, 0));
        Assert.False(extent.Contains(0, -101));

        Assert.True(extent.Intersects(new ObjectLodBlockKey(4, 100, 100)));
        Assert.True(extent.Intersects(new ObjectLodBlockKey(4, -103, -103)));
        Assert.False(extent.Intersects(new ObjectLodBlockKey(4, -104, 0)));
        Assert.False(extent.Intersects(new ObjectLodBlockKey(32, 101, -110)));
        Assert.True(extent.Intersects(new ObjectLodBlockKey(32, -110, -131)));
        Assert.False(extent.Intersects(new ObjectLodBlockKey(32, -110, -132)));
        Assert.False(extent.Intersects(new ObjectLodBlockKey(32, -190, -110)));
    }

    /// <summary>
    ///     <see cref="TerrainLodExtent.FromBtd" /> takes the header's SW and NE cells as written: a header-only Fallout 76
    ///     BTD (version 6, cells (-2, -3) to (1, 4), no land textures or ground covers) gives (-2, -3, 1, 4), not the
    ///     cell counts (4 and 8).
    /// </summary>
    [Fact]
    public void Extent_FromBtdReadsTheHeaderCells()
    {
        using var btd = new BtdFile(HeaderOnlyBtd(-2, -3, 1, 4));
        Assert.Equal(new TerrainLodExtent(-2, -3, 1, 4), TerrainLodExtent.FromBtd(btd));
    }

    private static ObjectLodSettings ParseLod(byte[] bytes)
    {
        Assert.True(ObjectLodSettings.TryParse(bytes, out var settings, out var refusal), refusal);
        return settings;
    }

    private static HashSet<ObjectLodBlockKey> EveryBlock(ObjectLodSettings settings)
    {
        var keys = new HashSet<ObjectLodBlockKey>();
        for (var level = settings.MinLevel; level <= settings.MaxLevel; level *= 2)
        {
            for (var x = 0; x < settings.GridCells; x += level)
            {
                for (var y = 0; y < settings.GridCells; y += level)
                {
                    keys.Add(new ObjectLodBlockKey(level, settings.SwX + x, settings.SwY + y));
                }
            }
        }

        return keys;
    }

    /// <summary>
    ///     The BTD header as <c>BtdFile</c>'s constructor reads it (Read-3P): "BTDB", version, min and max height,
    ///     resolution X and Y, the four corner cells, the land texture count (0), the per-cell height range (8 bytes a
    ///     cell) and land texture map (32 bytes a cell), then the ground cover count (0). Nothing past it is read.
    /// </summary>
    private static byte[] HeaderOnlyBtd(int minX, int minY, int maxX, int maxY)
    {
        var cells = (maxX - minX + 1) * (maxY - minY + 1);
        var groundCoverCountOffset = 44 + cells * 8 + cells * 32;
        var bytes = new byte[groundCoverCountOffset + 4];
        "BTDB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 6);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), -700f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 1000f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), (uint)((maxX - minX + 1) * 128));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), (uint)((maxY - minY + 1) * 128));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), minX);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), minY);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32), maxX);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(36), maxY);
        return bytes;
    }
}

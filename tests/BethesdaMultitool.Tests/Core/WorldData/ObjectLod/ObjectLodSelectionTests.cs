using System.Numerics;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.ObjectLod;

/// <summary>
///     The object LOD selection (rule R7: Fallout 4 1.10.155's BGSTerrainNode predicates in float32, design review F5;
///     the walk Inferred, F6) and the full-reference footprint it hands off to (R8 and R9, review F1), on a synthetic
///     64-cell grid at origin (0, 0) with levels 4 to 32 and every block present.
/// </summary>
public sealed class ObjectLodSelectionTests
{
    private static readonly ObjectLodSettings Grid = new(0, 0, 64, 4, 32);

    /// <summary>
    ///     RefreshSettings squares the four distances in float32: L1² is 777,071,360 and Max² 25,995,757,568, not the exact
    ///     777,071,376 and 25,995,757,824 (the near miss a double model uses); L0² and L2² are exact.
    /// </summary>
    [Fact]
    public void DistanceSettings_SquareInFloat32()
    {
        var d = ObjectLodDistanceSettings.Default;
        Assert.Equal(205_520_896f, d.Level0Squared);
        Assert.Equal(777_071_360f, d.Level1Squared);
        Assert.Equal(6_927_565_824f, d.Level2Squared);
        Assert.Equal(25_995_757_568f, d.MaximumSquared);
        Assert.NotEqual(27_876.0 * 27_876.0, (double)d.Level1Squared);
        Assert.NotEqual(161_232.0 * 161_232.0, (double)d.MaximumSquared);
        Assert.Null(d.ThresholdSquaredFor(4));
        Assert.Null(d.ThresholdSquaredFor(64));
        Assert.Equal(0.75f, d.SplitDistanceMultiplier);
        Assert.Equal(25_000f, d.TreeLoadDistance);
    }

    /// <summary>
    ///     ShouldSplitObjects at L8: the camera 14,336 units east of the L8 (0, 0) square gives range² = L0² exactly and
    ///     does not split (strict &gt;), so the L8 block is selected; one float32 step closer splits it into its four L4
    ///     blocks. The camera is inside L8 (8, 0), which splits to L4 (8, 0).
    /// </summary>
    [Fact]
    public void Selection_SplitsAndLoadsAtTheReadThresholds()
    {
        var present = EveryBlock();
        var exact = Select(present, new Vector2(47104f, 16384f));
        Assert.Equal(205_520_896f, ObjectLodSelection.RangeSquared(new ObjectLodBlockKey(8, 0, 0),
            new Vector2(47104f, 16384f), 4096f));
        Assert.Contains(new ObjectLodBlockKey(8, 0, 0), exact.Selected);
        Assert.DoesNotContain(new ObjectLodBlockKey(4, 0, 0), exact.Selected);
        Assert.Contains(new ObjectLodBlockKey(4, 8, 0), exact.Selected);

        var closer = Select(present, new Vector2(MathF.BitDecrement(47104f), 16384f));
        Assert.DoesNotContain(new ObjectLodBlockKey(8, 0, 0), closer.Selected);
        Assert.Contains(new ObjectLodBlockKey(4, 0, 0), closer.Selected);
        Assert.Contains(new ObjectLodBlockKey(4, 4, 4), closer.Selected);

        // The visit order: roots i-major, children south-west, south-east, north-west, north-east.
        Assert.Equal(new ObjectLodBlockKey(8, 0, 0), exact.Selected[0]);
        Assert.Equal(new ObjectLodBlockKey(4, 8, 0), exact.Selected[1]);
        Assert.Equal(new ObjectLodBlockKey(4, 12, 0), exact.Selected[2]);
    }

    /// <summary>
    ///     Review F5's discriminating near miss at L16: range² = 777,071,360 does not split under the float32 rule
    ///     (777,071,360 &gt; 777,071,360 is false) and would split under a double model (777,071,376 &gt; 777,071,360).
    ///     And the L1 threshold at level 8 (the near miss the verifier scored at 5,567 of 6,000) splits where L0 does not.
    /// </summary>
    [Fact]
    public void Selection_ThresholdsAreTheFloat32Squares()
    {
        var d = ObjectLodDistanceSettings.Default;
        Assert.False(ObjectLodSelection.ShouldSplit(16, 4, 777_071_360f, d, 1f));
        Assert.True(27_876.0 * 27_876.0 > 777_071_360.0);
        Assert.True(ObjectLodSelection.ShouldSplit(16, 4, MathF.BitDecrement(777_071_360f), d, 1f));
        Assert.False(ObjectLodSelection.ShouldSplit(8, 4, 400_000_000f, d, 1f));
        Assert.True(d.Level1Squared > 400_000_000f);
        Assert.False(ObjectLodSelection.ShouldSplit(4, 4, 0f, d, 1f));
        Assert.True(ObjectLodSelection.ShouldSplit(8, 4, 100_000_000f, d, 1f));

        // The multiplier decides here: L0² 205,520,896 > 150,000,000 splits at m = 1, and 102,760,448 at m = 0.5 does
        // not (an implementation that ignores m splits in both).
        Assert.True(ObjectLodSelection.ShouldSplit(8, 4, 150_000_000f, d, 1f));
        Assert.False(ObjectLodSelection.ShouldSplit(8, 4, 150_000_000f, d, 0.5f));
    }

    /// <summary>
    ///     ShouldLoadBlock: a root 161,232 units away has range² = Max² and is dropped with its subtree (strict &gt;);
    ///     one float32 step closer it loads and, beyond L2, is selected unsplit.
    /// </summary>
    [Fact]
    public void Selection_DropsAtTheMaximumDistance()
    {
        var present = EveryBlock();
        var far = Select(present, new Vector2(-161_232f, 65_536f));
        Assert.Equal(25_995_757_568f, ObjectLodSelection.RangeSquared(new ObjectLodBlockKey(32, 0, 0),
            new Vector2(-161_232f, 65_536f), 4096f));
        Assert.Empty(far.Selected);
        var near = Select(present, new Vector2(MathF.BitIncrement(-161_232f), 65_536f));
        Assert.Equal(new ObjectLodBlockKey(32, 0, 0), Assert.Single(near.Selected));
    }

    /// <summary>
    ///     The minimum level never splits, even at range 0; and a level with no threshold (64) never splits. Review F9:
    ///     the level-64 case uses a grid whose minimum is 4, so only the missing threshold can stop the split (a rule that
    ///     gave level 64 a threshold would select its four L32 children instead).
    /// </summary>
    [Fact]
    public void Selection_EmptyLevelsNeverSplit()
    {
        var minimumEight = new ObjectLodSettings(0, 0, 64, 8, 32);
        var atEight = ObjectLodSelection.Select(minimumEight, EveryBlock(minimumEight), new Vector2(100f, 100f),
            ObjectLodDistanceSettings.Default);
        Assert.Contains(new ObjectLodBlockKey(8, 0, 0), atEight.Selected);
        Assert.DoesNotContain(atEight.Selected, key => key.Level < 8);

        var sixtyFour = new ObjectLodSettings(0, 0, 64, 4, 64);
        var keys = EveryBlock(sixtyFour);
        var inside = ObjectLodSelection.Select(sixtyFour, keys, new Vector2(100f, 100f), ObjectLodDistanceSettings.Default);
        Assert.Equal(new ObjectLodBlockKey(64, 0, 0), Assert.Single(inside.Selected));
        Assert.Equal(1, inside.NodeVisits);
    }

    /// <summary>
    ///     Review F1: the full references draw in a SQUARE (Chebyshev), so a LOD copy is suppressed in the square's
    ///     corners too. Near miss: the Euclidean test draws the corner copy (70,711 &gt; 65,536) beside the full tree.
    /// </summary>
    [Fact]
    public void Footprint_SuppressesInsideTheFullReferenceSquare()
    {
        var camera = new Vector2(0f, 0f);
        const float radius = 65_536f;
        var exact = ObjectLodFullReferenceFootprint.ExactReach(radius, 0f);
        Assert.Equal(66_048f, exact);

        var corner = new Vector2(50_000f, 50_000f);
        Assert.False(ObjectLodFullReferenceFootprint.DrawsLodCopy(corner, camera, exact));
        Assert.True(Vector2.Distance(corner, camera) > radius);

        var band = new Vector2(65_836f, 0f);
        Assert.False(ObjectLodFullReferenceFootprint.DrawsLodCopy(band, camera, exact));
        Assert.True(Vector2.Distance(band, camera) > radius);
        Assert.True(ObjectLodFullReferenceFootprint.DrawsLodCopy(new Vector2(66_100f, 0f), camera, exact));
        Assert.False(ObjectLodFullReferenceFootprint.DrawsLodCopy(new Vector2(66_048f, 0f), camera, exact));

        // The establishment cull keeps one cell more (the exit margin) when the frame does not refilter.
        var establishment = ObjectLodFullReferenceFootprint.EstablishmentReach(radius, 4096f, 0f, 0f);
        Assert.Equal(70_144f, establishment);
        Assert.False(ObjectLodFullReferenceFootprint.DrawsLodCopy(new Vector2(66_100f, 0f), camera, establishment));

        // A larger cull radius widens the square for that copy.
        Assert.False(ObjectLodFullReferenceFootprint.DrawsLodCopy(new Vector2(66_100f, 0f), camera,
            ObjectLodFullReferenceFootprint.ExactReach(radius, 1000f)));
    }

    /// <summary>R9: a merged block draws only when its whole square lies outside the kept square.</summary>
    [Fact]
    public void Footprint_MergedBlockDrawsOnlyWhollyOutside()
    {
        var camera = new Vector2(0f, 0f);
        var reach = ObjectLodFullReferenceFootprint.ExactReach(65_536f, 0f);
        var (inMin, inMax) = new ObjectLodBlockKey(4, 15, 15).Square(4096f);
        Assert.False(ObjectLodFullReferenceFootprint.IsSquareWhollyOutside(inMin, inMax, camera, reach));
        var (outMin, outMax) = new ObjectLodBlockKey(4, 17, 0).Square(4096f);
        Assert.True(ObjectLodFullReferenceFootprint.IsSquareWhollyOutside(outMin, outMax, camera, reach));
        var (straddleMin, straddleMax) = new ObjectLodBlockKey(4, 16, -2).Square(4096f);
        Assert.False(ObjectLodFullReferenceFootprint.IsSquareWhollyOutside(straddleMin, straddleMax, camera, reach));
    }

    private static ObjectLodSelectionResult Select(IReadOnlySet<ObjectLodBlockKey> present, Vector2 camera)
    {
        return ObjectLodSelection.Select(Grid, present, camera, ObjectLodDistanceSettings.Default);
    }

    private static HashSet<ObjectLodBlockKey> EveryBlock()
    {
        return EveryBlock(Grid);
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
}

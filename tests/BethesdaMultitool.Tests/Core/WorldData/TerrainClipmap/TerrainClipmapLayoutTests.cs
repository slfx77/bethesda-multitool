using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The grid layout of Fallout 76 (design r2 2.1 and 5.2; FO76-CLIPMAP verify/VERDICT.md row 8, Read + Emulated):
///     origins o_L = (sw rem F5) x 8 - 60 + {0, 4, 12, 28, 60}[L] and steps 8 / 16 / 32 / 64 / max(128, 8 F5) in
///     512-unit units, each center snapped to the NEAREST multiple. Synthetic values only: Appalachia's .lod
///     (-190, -221, 512, 4, 32) and resolution 25,728 as the design states them (5.5; EDGE <c>v8_btd.txt</c>), no file.
///     Literals: round one's <c>d1_clipmap_vectors.txt</c> (line 1 for the origins and steps, lines 4 to 8 and 23 to 27
///     for the centers and the floor-snap near misses); the ties by hand arithmetic (in the doc comment of that test).
/// </summary>
public sealed class TerrainClipmapLayoutTests
{
    /// <summary>Appalachia's BTD resolution on both axes (design r2 5.5).</summary>
    internal const int AppalachiaResolution = 25728;

    // d1 line 1: "origins x (512u) [-300, -296, -288, -272, -240]  y [-292, -288, -280, -264, -232]  steps [8, 16, 32,
    // 64, 256]".
    private static readonly int[] AppalachiaOriginsX = [-300, -296, -288, -272, -240];

    private static readonly int[] AppalachiaOriginsY = [-292, -288, -280, -264, -232];

    private static readonly int[] AppalachiaSteps = [8, 16, 32, 64, 256];

    // d1 lines 4 to 8 (camera at the center of cell (0, 0), world (2,048, 2,048)): "L0 centre (512u) (4, 4)", "L1 ...
    // (8, 0)", "L2 ... (0, 8)", "L3 ... (-16, -8)", "L4 ... (16, 24)".
    private static readonly int[] CellZeroCentersX = [4, 8, 0, -16, 16];

    private static readonly int[] CellZeroCentersY = [4, 0, 8, -8, 24];

    // d1 lines 23 to 27 (camera at the center of cell (-30, 20), world (-120,832, 83,968)): (-236, 164), (-232, 160),
    // (-224, 168), (-208, 184), (-240, 280).
    private static readonly int[] WestCentersX = [-236, -232, -224, -208, -240];

    private static readonly int[] WestCentersY = [164, 160, 168, 184, 280];

    /// <summary>
    ///     Appalachia's layout as design r2 5.5 states it: .lod (-190, -221, 512, 4, 32), resolution 25,728.
    /// </summary>
    /// <returns>The layout.</returns>
    internal static TerrainClipmapLayout Appalachia()
    {
        return new TerrainClipmapLayout(new ObjectLodSettings(-190, -221, 512, 4, 32), AppalachiaResolution,
            AppalachiaResolution);
    }

    /// <summary>
    ///     Appalachia's origins and steps (d1 line 1). Near misses: the remainder by the .lod's FOURTH field (4)
    ///     instead of the fifth gives o_0 = (-190 rem 4) x 8 - 60 = -2 x 8 - 60 = -76 (design r2 5.5), not -300; a
    ///     floor remainder (Python's %, -190 mod 32 = 2) gives 2 x 8 - 60 = -44; the level-4 step 8 F5 without the 128
    ///     floor is the same 256 here, so the F5 = 4 case of <see cref="FifthField_PowersOfTwo_AreTaken" /> catches it.
    /// </summary>
    [Fact]
    public void Appalachia_OriginsAndSteps_AreTheGames()
    {
        var layout = Appalachia();
        var originsX = Enumerable.Range(0, 5).Select(level => layout.Origin(level, TerrainClipmapAxis.X)).ToArray();
        var originsY = Enumerable.Range(0, 5).Select(level => layout.Origin(level, TerrainClipmapAxis.Y)).ToArray();
        var steps = Enumerable.Range(0, 5).Select(layout.Step).ToArray();

        Assert.Equal(AppalachiaOriginsX, originsX);
        Assert.Equal(AppalachiaOriginsY, originsY);
        Assert.Equal(AppalachiaSteps, steps);
    }

    /// <summary>
    ///     The centers of both cameras of design r2 5.5 (d1 lines 4 to 8 and 23 to 27). Near misses (d1's "floor-snap
    ///     centre" column): a floor snap gives level 1 (-8, 0) and level 4 (-240, -232) at cell (0, 0), level 1
    ///     (-248, 160) and level 4 (-240, 24) at cell (-30, 20); SwX and SwY swapped gives level 1 x from the y origin
    ///     -288: floor((4 + 288) / 16 + 0.5) = 18, 18 x 16 - 288 = 0, not 8 (by hand).
    /// </summary>
    [Fact]
    public void Snap_BothCameras_AreTheNearestMultiples()
    {
        var layout = Appalachia();

        Assert.Equal(CellZeroCentersX, Centers(layout, TerrainClipmapAxis.X, 2048.0));
        Assert.Equal(CellZeroCentersY, Centers(layout, TerrainClipmapAxis.Y, 2048.0));
        Assert.Equal(WestCentersX, Centers(layout, TerrainClipmapAxis.X, -120832.0));
        Assert.Equal(WestCentersY, Centers(layout, TerrainClipmapAxis.Y, 83968.0));
    }

    /// <summary>
    ///     A tie rounds UP (floor(d + 0.5), the game's 0.5 at 0x4109778). By hand, level 0 on X (origin -300, step 8):
    ///     camera -151,552 is -296 snap units, d = (-296 + 300) / 8 = 0.5, floor(1.0) = 1, center 8 - 300 = -292 (half
    ///     to even and half toward zero give -300); camera -155,648 is -304 units, d = -0.5, floor(0.0) = 0, center
    ///     -300 (half away from zero gives -308).
    /// </summary>
    [Fact]
    public void Snap_ATie_RoundsUp()
    {
        var layout = Appalachia();

        Assert.Equal(-292, layout.Snap(0, TerrainClipmapAxis.X, -151552.0));
        Assert.Equal(-300, layout.Snap(0, TerrainClipmapAxis.X, -155648.0));
    }

    /// <summary>
    ///     A fifth field that is not a positive power of two is refused (design r2 9.1). Near miss: a layout that takes
    ///     24 or 33 and snaps level 4 to a step of 192 or 264.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-32)]
    [InlineData(24)]
    [InlineData(33)]
    public void FifthField_NotAPositivePowerOfTwo_IsRefused(int fifth)
    {
        var settings = new ObjectLodSettings(-190, -221, 512, 4, fifth);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TerrainClipmapLayout(settings, AppalachiaResolution, AppalachiaResolution));
    }

    /// <summary>
    ///     A power of two is taken and sets level 4's step max(128, 8 F5) (by hand: F5 4 gives max(128, 32) = 128; 64
    ///     gives 512; 512 gives 4,096) and the origins through sw rem F5 (F5 4: -190 rem 4 = -2, o_4 = -2 x 8 - 60 + 60
    ///     = -16; -221 rem 4 = -1, o_4 = -8). Near miss: the step 8 F5 without its floor (32 at F5 4). 1,024 is above
    ///     BMT's bound (<see cref="TerrainClipmapLayout.LargestFifthField" />, the largest level the .lod reader
    ///     accepts) and is refused.
    /// </summary>
    [Fact]
    public void FifthField_PowersOfTwo_AreTaken()
    {
        Assert.Equal(128, Layout(4).Step(4));
        Assert.Equal(-16, Layout(4).Origin(4, TerrainClipmapAxis.X));
        Assert.Equal(-8, Layout(4).Origin(4, TerrainClipmapAxis.Y));
        Assert.Equal(512, Layout(64).Step(4));
        Assert.Equal(4096, Layout(512).Step(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => Layout(1024));
    }

    /// <summary>
    ///     A resolution that is not a positive multiple of 128 is refused (the BTD reader's own rule for Fallout 76
    ///     files, <c>BtdFile</c>'s constructor). Near miss: a layout that takes 25,700 and starts a window off a texel.
    /// </summary>
    [Theory]
    [InlineData(0, 25728)]
    [InlineData(25728, -128)]
    [InlineData(25700, 25728)]
    [InlineData(25728, 25664)]
    public void Resolution_NotAPositiveMultipleOf128_IsRefused(int resolutionX, int resolutionY)
    {
        var settings = new ObjectLodSettings(-190, -221, 512, 4, 32);

        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapLayout(settings, resolutionX, resolutionY));
    }

    /// <summary>
    ///     A level outside 0 to 4 and a camera that is not finite are refused (near miss: an index past the arrays).
    /// </summary>
    [Fact]
    public void Snap_ALevelOutOfRangeOrANonFiniteCamera_IsRefused()
    {
        var layout = Appalachia();

        Assert.Throws<ArgumentOutOfRangeException>(() => layout.Snap(5, TerrainClipmapAxis.X, 0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.Snap(-1, TerrainClipmapAxis.X, 0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.Snap(0, TerrainClipmapAxis.X, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.Snap(0, TerrainClipmapAxis.Y, double.PositiveInfinity));
    }

    private static int[] Centers(TerrainClipmapLayout layout, TerrainClipmapAxis axis, double camera)
    {
        return Enumerable.Range(0, 5).Select(level => layout.Snap(level, axis, camera)).ToArray();
    }

    private static TerrainClipmapLayout Layout(int fifth)
    {
        return new TerrainClipmapLayout(new ObjectLodSettings(-190, -221, 512, 4, fifth), AppalachiaResolution,
            AppalachiaResolution);
    }
}

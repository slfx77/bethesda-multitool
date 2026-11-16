using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     Which level clips the finer drawn level's window in its pixel program (FO76-GROUND-SEAMS D1, Ours):
///     <see cref="TerrainClipmapFrame.FinerClipLevel" /> links a level to its previous drawn level only where its ring
///     hole is not whole patches. Synthetic values only: Appalachia's .lod and resolution
///     (<see cref="TerrainClipmapLayoutTests.Appalachia" />) and the integrator's capture camera (-63,488, -268,288).
///     Every hole literal is the design's D1 table (its <c>holes_at_capture.py</c>), an oracle independent of the
///     member under test, and was recomputed for this package by a separate port of the frame. Near misses, each
///     caught by a named test: today's rule (the previous drawn level for every level), never link, link whenever a
///     level is hidden, link to level - 1, link whenever level 0 is wider than the game's, link only at level 4, a rule
///     keyed on one camera's snap, and any non-whole edge linking without the area check.
/// </summary>
public sealed class TerrainClipmapFinerClipTests
{
    private const double CaptureX = -63488;

    private const double CaptureY = -268288;

    private const TerrainClipmapAxis X = TerrainClipmapAxis.X;

    private const TerrainClipmapAxis Y = TerrainClipmapAxis.Y;

    /// <summary>The capture camera's five centers on X in snap units (design D1; VERIFY C1).</summary>
    private static readonly int[] CaptureCentersX = [-124, -120, -128, -144, -240];

    /// <summary>The capture camera's five centers on Y in snap units.</summary>
    private static readonly int[] CaptureCentersY = [-524, -528, -536, -520, -488];

    /// <summary>A refill's drawn centers: the capture camera's, level 1 one step (16 snap units) east.</summary>
    private static readonly int[] RefillCentersX = [-124, -104, -128, -144, -240];

    /// <summary>More cells for the game-width test ((100, 100) is past Appalachia's east edge).</summary>
    private static readonly (int X, int Y)[] GameWidthCells =
    [
        (0, 0),
        (-30, 20),
        (100, 100),
        (-120, -120)
    ];

    /// <summary>
    ///     At the game's width every hole is whole patches, so no level clips, at the capture camera and at four cell
    ///     centers. Near miss: today's rule (the previous drawn level), which returns 0, 1, 2 and 3 for levels 1 to 4.
    /// </summary>
    [Fact]
    public void GameWidth_NoLevelClips()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var capture = new TerrainClipmapFrame(layout, CaptureX, CaptureY);

        AssertCenters(capture, CaptureCentersX, CaptureCentersY);
        AssertHole(capture, 1, -18, 14, -14, 18);
        AssertNoLevelClips(capture);
        foreach (var (cellX, cellY) in GameWidthCells)
        {
            AssertNoLevelClips(TerrainClipmapFrame.AtCellCenter(layout, cellX, cellY));
        }
    }

    /// <summary>
    ///     A hidden level whose two drawn neighbors leave a whole hole: the level after it does not clip. Near misses:
    ///     link whenever a level is hidden; link whenever the finer level is not level - 1.
    /// </summary>
    /// <param name="hidden">The hidden mask (bit L for level L).</param>
    /// <param name="level">The level after the hidden one.</param>
    /// <param name="startX">Its hole's west edge, in its patches.</param>
    /// <param name="endX">Its hole's east edge.</param>
    /// <param name="startY">Its hole's south edge.</param>
    /// <param name="endY">Its hole's north edge.</param>
    [Theory]
    [InlineData(0b0010, 2, -7.0, 9.0, -5.0, 11.0)]
    [InlineData(0b0100, 3, -5.0, 11.0, -9.0, 7.0)]
    [InlineData(0b1000, 4, -1.0, 15.0, -11.0, 5.0)]
    public void ExactHolesOfHiddenLevels_DoNotClip(int hidden, int level, double startX, double endX, double startY,
        double endY)
    {
        var frame = CaptureFrame(CaptureCentersX, hidden);

        AssertHole(frame, level, startX, endX, startY, endY);
        AssertNoLevelClips(frame);
    }

    /// <summary>
    ///     Hidden levels whose drawn neighbors leave a fractional hole: the level after them clips its previous drawn
    ///     level, and no other level clips. Near misses: never link; link to level - 1 (level 4 with levels 2 and 3
    ///     hidden must return 1, not 3).
    /// </summary>
    /// <param name="hidden">The hidden mask (bit L for level L).</param>
    /// <param name="level">The level that clips.</param>
    /// <param name="finer">The finer level it clips.</param>
    /// <param name="startX">Its hole's west edge, in its patches.</param>
    /// <param name="endX">Its hole's east edge.</param>
    /// <param name="startY">Its hole's south edge.</param>
    /// <param name="endY">Its hole's north edge.</param>
    [Theory]
    [InlineData(0b0110, 3, 0, -1.5, 6.5, -4.5, 3.5)]
    [InlineData(0b1100, 4, 1, 3.5, 11.5, -6.5, 1.5)]
    [InlineData(0b1110, 4, 0, 5.25, 9.25, -4.25, -0.25)]
    public void FractionalHolesOfHiddenLevels_Clip(int hidden, int level, int finer, double startX, double endX,
        double startY, double endY)
    {
        var frame = CaptureFrame(CaptureCentersX, hidden);

        AssertHole(frame, level, startX, endX, startY, endY);
        AssertOnlyLevelClips(frame, level, finer);
    }

    /// <summary>
    ///     A wider level 0 at the capture camera: 2,048 texels leaves an exact hole (pair (0, 2)); 4,096 a fractional
    ///     one at level 3 (pair (0, 3)) and an exact one at level 4; 8,192 and 16,384 a fractional one at level 4 (at
    ///     16,384 the sides clipped to level 4's window are whole, the others not). Near misses: link whenever level 0
    ///     is wider than the game's (2,048); link only at level 4 (4,096).
    /// </summary>
    /// <param name="width">Level 0's width in texels.</param>
    /// <param name="level">The level whose hole is pinned.</param>
    /// <param name="finer">What that level returns (-1: no level clips).</param>
    /// <param name="startX">Its hole's west edge, in its patches.</param>
    /// <param name="endX">Its hole's east edge.</param>
    /// <param name="startY">Its hole's south edge.</param>
    /// <param name="endY">Its hole's north edge.</param>
    [Theory]
    [InlineData(2048, 2, -1, -15.0, 17.0, -13.0, 19.0)]
    [InlineData(4096, 3, 0, -13.5, 18.5, -16.5, 15.5)]
    [InlineData(8192, 4, 0, -8.75, 23.25, -18.25, 13.75)]
    [InlineData(16384, 4, 0, -24.75, 32.0, -32.0, 29.75)]
    public void WiderLevel0(int width, int level, int finer, double startX, double endX, double startY, double endY)
    {
        var frame = new TerrainClipmapFrame(TerrainClipmapLayoutTests.Appalachia(), CaptureX, CaptureY, width);

        AssertHole(frame, level, startX, endX, startY, endY);
        if (finer < 0)
        {
            AssertNoLevelClips(frame);
        }
        else
        {
            AssertOnlyLevelClips(frame, level, finer);
        }
    }

    /// <summary>
    ///     A level still refilling, drawn one step east of the camera's snap: its windows still nest and every hole is
    ///     whole; with level 2 hidden too, level 3's hole (pair (1, 3)) is whole; with levels 2 and 3 hidden, level 4
    ///     clips level 1 ([4.5, 12.5) x [-6.5, 1.5)). Near misses: a rule keyed on one camera's snap, or on level - 1.
    /// </summary>
    [Fact]
    public void RefillingLevel_FollowsTheDrawnList()
    {
        var refilling = CaptureFrame(RefillCentersX, 0);
        Assert.True(refilling.WindowsNest);
        AssertHole(refilling, 1, -26, 6, -14, 18);
        AssertNoLevelClips(refilling);

        var levelTwoHidden = CaptureFrame(RefillCentersX, 0b0100);
        Assert.True(levelTwoHidden.WindowsNest);
        AssertHole(levelTwoHidden, 3, -3, 13, -9, 7);
        AssertNoLevelClips(levelTwoHidden);

        var levelsTwoAndThreeHidden = CaptureFrame(RefillCentersX, 0b1100);
        Assert.True(levelsTwoAndThreeHidden.WindowsNest);
        AssertHole(levelsTwoAndThreeHidden, 4, 4.5, 12.5, -6.5, 1.5);
        AssertOnlyLevelClips(levelsTwoAndThreeHidden, 4, 1);
    }

    /// <summary>
    ///     An EMPTY hole: at a .lod fifth field of 512 (level 4's step 4,096 snap units) the camera at the center of
    ///     cell (-64, 0) with levels 1 to 3 hidden leaves level 0 clipped away by level 4's window, so level 4's hole
    ///     has zero area, at the fractional edges [61.25, 61.25) x [108.75, 108.75) (found by this package's port of
    ///     the frame). Near miss: any non-whole edge links, without the area check (it would return 0).
    /// </summary>
    [Fact]
    public void EmptyHole_DoesNotClip()
    {
        var layout = new TerrainClipmapLayout(new ObjectLodSettings(-190, -221, 512, 4, 512),
            TerrainClipmapLayoutTests.AppalachiaResolution, TerrainClipmapLayoutTests.AppalachiaResolution);
        var camera = TerrainClipmapFrame.AtCellCenter(layout, -64, 0);
        var frame = TerrainClipmapFrame.FromCenters(layout, Centers(camera, X), Centers(camera, Y), camera.CameraX,
            camera.CameraY, hiddenLevels: 0b1110);

        Assert.False(frame.WindowsNest);
        AssertHole(frame, 4, 61.25, 61.25, 108.75, 108.75);
        Assert.Equal(-1, frame.FinerClipLevel(4));
        AssertNoLevelClips(frame);
    }

    /// <summary>
    ///     Level 0 never clips; a level a wider level 0 does not draw returns -1; a level outside 0 to 4 is refused as
    ///     <see cref="TerrainClipmapFrame.Hole" /> refuses it.
    /// </summary>
    [Fact]
    public void NotDrawnLevel0AndOutOfRange()
    {
        var game = new TerrainClipmapFrame(TerrainClipmapLayoutTests.Appalachia(), CaptureX, CaptureY);
        var wide = new TerrainClipmapFrame(TerrainClipmapLayoutTests.Appalachia(), CaptureX, CaptureY, 4096);

        Assert.Equal(-1, game.FinerClipLevel(0));
        Assert.False(wide.IsDrawn(1));
        Assert.Equal(-1, wide.FinerClipLevel(1));
        Assert.Equal(-1, wide.FinerClipLevel(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => game.FinerClipLevel(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => game.FinerClipLevel(-1));
    }

    private static TerrainClipmapFrame CaptureFrame(int[] centersX, int hidden)
    {
        return TerrainClipmapFrame.FromCenters(TerrainClipmapLayoutTests.Appalachia(), centersX, CaptureCentersY,
            CaptureX, CaptureY, hiddenLevels: hidden);
    }

    private static int[] Centers(TerrainClipmapFrame frame, TerrainClipmapAxis axis)
    {
        var centers = new int[TerrainClipmapLayout.LevelCount];
        for (var level = 0; level < centers.Length; level++)
        {
            centers[level] = frame.Center(level, axis);
        }

        return centers;
    }

    private static void AssertCenters(TerrainClipmapFrame frame, int[] expectedX, int[] expectedY)
    {
        Assert.Equal(expectedX, Centers(frame, X));
        Assert.Equal(expectedY, Centers(frame, Y));
    }

    private static void AssertHole(TerrainClipmapFrame frame, int level, double startX, double endX, double startY,
        double endY)
    {
        var hole = frame.Hole(level);
        Assert.True(hole.HasValue, $"level {level} has no hole");
        Assert.Equal(new TerrainClipmapHole(startX, endX, startY, endY), hole.Value);
    }

    private static void AssertNoLevelClips(TerrainClipmapFrame frame)
    {
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            Assert.Equal(-1, frame.FinerClipLevel(level));
        }
    }

    private static void AssertOnlyLevelClips(TerrainClipmapFrame frame, int clipping, int finer)
    {
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            Assert.Equal(level == clipping ? finer : -1, frame.FinerClipLevel(level));
        }
    }
}

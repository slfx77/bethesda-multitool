using System.Numerics;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D map's zoom step (<see cref="WorldMapViewportMath.StepZoom" />,
///     <see cref="WorldMapViewportMath.PanForZoomAbout" />): one mouse-wheel notch and one press of the toolbar's
///     Zoom in or Zoom out take the same step, × or ÷ 1.15 within 0.001 and 50 screen pixels per world unit, and keep
///     the world point under the anchor in place (the pointer for the wheel, the canvas center for the buttons). The
///     buttons were added because the map zoomed by the wheel only, so a keyboard, screen-reader or UI Automation user
///     could not zoom (look 97, fo3x-maps, build 54).
/// </summary>
public sealed class WorldMapZoomStepTests
{
    [Fact]
    public void AStepInMultipliesTheZoomByOnePointOneFive()
    {
        Assert.Equal(1.15f, WorldMapViewportMath.StepZoom(1f, true));
        Assert.Equal(0.046f, WorldMapViewportMath.StepZoom(0.04f, true), 1e-7f);
    }

    [Fact]
    public void AStepOutDividesTheZoomByOnePointOneFive()
    {
        // 1 / 1.15 = 0.869565...
        Assert.Equal(0.8695652f, WorldMapViewportMath.StepZoom(1f, false), 1e-6f);
        Assert.Equal(0.2f, WorldMapViewportMath.StepZoom(WorldMapViewportMath.StepZoom(0.2f, true), false), 1e-6f);
    }

    [Theory]
    [InlineData(45f, true, 50f)] // 51.75 clamped to the largest zoom
    [InlineData(50f, true, 50f)]
    [InlineData(0.00105f, false, 0.001f)] // 0.000913 clamped to the smallest zoom
    [InlineData(0.001f, false, 0.001f)]
    public void AStepStopsAtTheZoomLimits(float zoom, bool zoomIn, float expected)
    {
        Assert.Equal(expected, WorldMapViewportMath.StepZoom(zoom, zoomIn));
    }

    [Theory]
    [InlineData(50f, false, true)]
    [InlineData(49.9f, true, true)]
    [InlineData(0.001f, true, false)]
    [InlineData(0.0011f, true, true)]
    public void AStepIsTakenOnlyWhileItStillChangesTheZoom(float zoom, bool canIn, bool canOut)
    {
        // StepZoomAbout returns without a pan, settle or redraw when the direction's answer is false; the buttons
        // themselves stay enabled at a limit, so keyboard focus stays on them.
        Assert.Equal(canIn, WorldMapViewportMath.CanZoomIn(zoom));
        Assert.Equal(canOut, WorldMapViewportMath.CanZoomOut(zoom));
    }

    [Fact]
    public void TheAnchorKeepsItsWorldPoint()
    {
        // Worked by hand: the anchor (400, 300) shows world (600, 500) at zoom 0.5 with pan (100, 50)
        // (screen = world x zoom + pan); at zoom 1 that world point is under the anchor when pan is (-200, -200).
        var pan = WorldMapViewportMath.PanForZoomAbout(new Vector2(400f, 300f), new Vector2(100f, 50f), 0.5f, 1f);

        Assert.Equal(new Vector2(-200f, -200f), pan);
    }

    [Fact]
    public void AButtonStepKeepsTheCanvasCentreOnTheSameWorldPoint()
    {
        var canvas = new Vector2(1600f, 900f);
        var pan = new Vector2(-37f, 412f);
        const float zoom = 0.004f;
        var newZoom = WorldMapViewportMath.StepZoom(zoom, true);
        var before = WorldMapViewportMath.GetCenterWorld(canvas, zoom, pan);

        var newPan = WorldMapViewportMath.PanForZoomAbout(canvas * 0.5f, pan, zoom, newZoom);
        var after = WorldMapViewportMath.GetCenterWorld(canvas, newZoom, newPan);

        // Tolerance in WORLD units at this zoom (about 209,000 units from the origin): 0.5 units is 0.002 px.
        Assert.Equal(before.X, after.X, 0.5f);
        Assert.Equal(before.Y, after.Y, 0.5f);
        // Near miss, so the check can fail: leaving the pan alone zooms about the canvas origin and moves the center.
        var unmoved = WorldMapViewportMath.GetCenterWorld(canvas, newZoom, pan);
        Assert.True(Math.Abs(unmoved.X - before.X) > 1000f, $"the unchanged pan kept the center at {unmoved}");
    }

    [Fact]
    public void AStepAtALimitLeavesThePanWhereItIs()
    {
        var pan = new Vector2(-1234.5f, 678.25f);
        var newZoom = WorldMapViewportMath.StepZoom(50f, true);

        var newPan = WorldMapViewportMath.PanForZoomAbout(new Vector2(800f, 450f), pan, 50f, newZoom);

        Assert.Equal(pan.X, newPan.X, 0.001f);
        Assert.Equal(pan.Y, newPan.Y, 0.001f);
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(-0.5f, 1f)]
    [InlineData(float.NaN, 1f)]
    [InlineData(0.5f, float.NaN)]
    public void ADegenerateZoomLeavesThePanUntouched(float oldZoom, float newZoom)
    {
        var pan = new Vector2(17f, -23f);

        Assert.Equal(pan, WorldMapViewportMath.PanForZoomAbout(new Vector2(400f, 300f), pan, oldZoom, newZoom));
    }
}

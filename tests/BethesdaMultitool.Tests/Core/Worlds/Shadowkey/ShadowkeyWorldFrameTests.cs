using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The one frame of a Shadowkey zone's map and scene (<see cref="ShadowkeyWorldFrame" />), pinned by hand: map (x, y) is
///     the document point (x, -y, 0) in mesh units, tile (c, r) covers map (256 c, -256 (r + 1), 256, 256), and the grid
///     numbers cells as the zone does.
/// </summary>
public sealed class ShadowkeyWorldFrameTests
{
    /// <summary>
    ///     The coordinate space maps map (640, -128) to the document point (640, 128, 0), where alpha's door placement
    ///     (raw 640, 128) stands, and back; the rival that keeps map y equal to document y would put it at (640, -128, 0).
    ///     The plane normal is +Z, the zone reader's up, so a scene over this frame is admitted with +Z up.
    /// </summary>
    [Fact]
    public void Coordinates_MapXMinusYOntoTheDocument_WithTheNormalUp()
    {
        var coordinates = ShadowkeyWorldFrame.Coordinates("Alpha");

        Assert.Equal("shadowkey/zone/alpha", coordinates.WorldId);
        Assert.Equal("shadowkey.mesh-unit", coordinates.Units);
        Assert.True(coordinates.TryToWorld(new MapPoint(640, -128), out var world));
        Assert.Equal(new Vector3(640, 128, 0), world);
        Assert.NotEqual(new Vector3(640, -128, 0), world);
        Assert.True(coordinates.TryFromWorld(new Vector3(640, 128, 64), out var back));
        Assert.Equal(new MapPoint(640, -128), back);
        Assert.Equal(new MapPoint(640, -128), ShadowkeyWorldFrame.FromRaw(640, 128));
        Assert.Equal(new MapPoint(640, -128), ShadowkeyWorldFrame.FromTile(2.5, 0.5));
        Assert.Equal(new Vector3(640, 128, 64), ShadowkeyWorldFrame.ToDocument(new MapPoint(640, -128), 64));
        var scene = new WorldSceneDocument(coordinates, ShadowkeyWorldFrame.WorldUp, ShadowkeyModelUnits.Units,
            new Bounds3(Vector3.Zero, Vector3.One));
        Assert.Equal(Vector3.UnitZ, scene.MapPlaneNormal);
        Assert.True(coordinates.HasSameFrame(ShadowkeyWorldFrame.Coordinates("alpha")));
    }

    /// <summary>
    ///     Tile (1, 2) covers map (256, -768, 256, 256); the zone 4 x 3 covers (0, -768, 1024, 768); a point a third into
    ///     tile (1, 2) lies in cell (1, 2) both for the frame and for the grid the map document carries, which labels it with
    ///     the zone's own numbers; the unflipped rival would call it row -3.
    /// </summary>
    [Fact]
    public void Cells_AreTheZonesOwn()
    {
        var point = new MapPoint(256 + 85, -(512 + 85));
        var grid = ShadowkeyWorldFrame.Grid();

        Assert.Equal(new MapRectangle(256, -768, 256, 256), ShadowkeyWorldFrame.CellBounds(1, 2));
        Assert.Equal(new MapRectangle(0, -768, 1024, 768), ShadowkeyWorldFrame.ZoneBounds(4, 3));
        Assert.True(ShadowkeyWorldFrame.TryGetCell(point, 4, 3, out var column, out var row));
        Assert.Equal((1, 2), (column, row));
        Assert.True(grid.InvertRows);
        Assert.True(grid.TryGetCell(point, out var cell));
        Assert.Equal(new MapGridCell(1, 2), cell);
        Assert.False(ShadowkeyWorldFrame.TryGetCell(new MapPoint(-1, -1), 4, 3, out _, out _));
        Assert.False(ShadowkeyWorldFrame.TryGetCell(new MapPoint(10, 10), 4, 3, out _, out _));
        Assert.False(ShadowkeyWorldFrame.TryGetCell(new MapPoint(1024, -10), 4, 3, out _, out _));
    }

    /// <summary>
    ///     A trigger is the cells the game tests (R15): grid height 8, stored (1, 2, 3, 5) is columns 1 and 2, rows 8 - 5 = 3
    ///     to 8 - 2 - 1 = 5, map (256, -1536, 512, 768), centered at (512, -1152). Review D-12: each single-change rival
    ///     is another rectangle (inclusive and flipped (256, -1792, 768, 1024); half-open and unflipped (256, -1280, 512,
    ///     768); the former inclusive and unflipped (256, -1536, 768, 1024)). A rectangle with X1 == X0 holds no cell and has
    ///     none; the center formula still places its dot.
    /// </summary>
    [Fact]
    public void Triggers_AreTheCellsTheGameTests()
    {
        var trigger = new ShadowkeyTriggerZone(1, 2, 3, 5, "door");
        var degenerate = new ShadowkeyTriggerZone(3, 0, 3, 2, string.Empty);

        var bounds = ShadowkeyWorldFrame.TriggerBounds(trigger, 8);

        Assert.Equal(new MapRectangle(256, -1536, 512, 768), bounds);
        Assert.NotEqual(new MapRectangle(256, -1792, 768, 1024), bounds);
        Assert.NotEqual(new MapRectangle(256, -1280, 512, 768), bounds);
        Assert.NotEqual(new MapRectangle(256, -1536, 768, 1024), bounds);
        Assert.Equal(new MapPoint(512, -1152), ShadowkeyWorldMarkers.TriggerCenter(trigger, 8));
        Assert.True(ShadowkeyWorldFrame.TryGetCell(new MapPoint(256 + 1, -(3 * 256) - 1), 4, 8, out var column, out var row));
        Assert.Equal((1, 3), (column, row));
        Assert.Null(ShadowkeyWorldFrame.TriggerBounds(degenerate, 8));
        Assert.Equal(new MapPoint(768, -1792), ShadowkeyWorldMarkers.TriggerCenter(degenerate, 8));
    }
}
